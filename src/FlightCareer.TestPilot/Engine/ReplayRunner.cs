using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.Mutations;
using FlightCareer.TestPilot.Scenarios.State;
using FlightCareer.UI.Services;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Engine
{
    public static class ReplayRunner
    {
        private static readonly Regex InputSuffixRegex = new(@"-input\.jsonl(\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public sealed record ChainWindows(
            DateTime Start1Utc,
            DateTime SliceFromUtc,
            DateTime End1Utc,
            DateTime Start2Utc,
            DateTime Leg2SliceFromUtc,
            DateTime End2Utc,
            bool Leg2HasEngineCut);

        public static async Task<ReplayResult> RunAsync(ReplayOptions options, FlightTimeline? timeline = null)
        {
            ArgumentNullException.ThrowIfNull(options);

            var wall = Stopwatch.StartNew();
            var result = new ReplayResult
            {
                Seed = options.Seed
            };
            var logLines = new List<string>();

            ValidateOptions(options);
            var parsedMutations = MutationSpec.Parse(options.Mutations);
            var parsedChaos = ChaosSpec.Parse(options.Chaos);
            StateSpec.Parse(options.State);
            FlightPreparation.NormalizeMissionPick(options.MissionPick);
            string cutMode = NormalizeCut(options.Cut);
            string expectMode = OriginalBlackbox.NormalizeExpect(options.Expect);
            string refuelMode = NormalizeRefuel(options.Refuel);

            if (timeline == null)
            {
                if (string.IsNullOrWhiteSpace(options.InputPath) || !File.Exists(options.InputPath))
                {
                    throw new FileNotFoundException($"Arquivo de entrada não encontrado: {options.InputPath}", options.InputPath);
                }

                var inputLog = SimInputLogReader.Read(options.InputPath);
                var recPaths = ResolveRecPaths(options.InputPath, options.RecPaths);
                var frames = new List<SensorFrame>();
                foreach (var recPath in recPaths)
                {
                    frames.AddRange(SensorLogReader.ReadFrames(recPath));
                }

                logLines.Add($"Entrada: {options.InputPath} ({inputLog.Entries.Count} pacotes, {inputLog.SkippedLines} ignorados)");
                logLines.Add($"RECs ({recPaths.Count}): {(recPaths.Count == 0 ? "(nenhum)" : string.Join(", ", recPaths.Select(Path.GetFileName)))} ({frames.Count} frames)");
                timeline = FlightTimeline.Build(inputLog, frames);
            }

            if (timeline.Events.Count == 0)
            {
                throw new InvalidOperationException("A linha do tempo está vazia.");
            }

            ChainWindows? chainWindows = null;
            if (options.Legs == 2)
            {
                if (!TryResolveChainWindows(timeline, options.Start, out chainWindows, out string? winError))
                {
                    throw new ArgumentException(winError ?? $"a gravação não tem segunda perna depois de {options.Start}", nameof(options));
                }
            }

            string runDir = CreateRunDirectory(options.OutDir, options.UseOutDirDirectly);
            result.RunDirectory = runDir;

            string flightsLogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "flights");
            var beforeBlackboxes = SnapshotBlackboxes(flightsLogDir);

            string appErrorsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-errors.log");
            result.AppErrorsBytesBefore = File.Exists(appErrorsPath) ? new FileInfo(appErrorsPath).Length : 0L;

            bool ownsWorkDb = string.IsNullOrWhiteSpace(options.WorkDbConnectionString);
            string workDir = string.Empty;
            string workDbPath = string.Empty;
            string? originDbPath = null;
            WorkDbContextFactory dbFactory;

            if (ownsWorkDb)
            {
                string dbPath = ResolveDatabasePath(options.DbPath);
                originDbPath = dbPath;
                workDir = Path.Combine(
                    Path.GetTempPath(),
                    "FlightCareer-TestPilot",
                    $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..24]);

                workDbPath = await DatabaseCopy.CreateAsync(dbPath, workDir);
                dbFactory = new WorkDbContextFactory(workDbPath);
                logLines.Add($"Banco origem: {dbPath}");
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(options.DbPath))
                {
                    originDbPath = Path.GetFullPath(options.DbPath);
                }
                dbFactory = WorkDbContextFactory.FromConnectionString(options.WorkDbConnectionString!);
                logLines.Add("Banco de trabalho: em memória (fornecido pelo chamador)");
            }

            FlightPipeline? pipeline = null;
            try
            {
                if (options.Legs == 2)
                {
                    return await RunChainAsync(
                        options,
                        timeline,
                        chainWindows!,
                        refuelMode,
                        expectMode,
                        dbFactory,
                        originDbPath,
                        runDir,
                        flightsLogDir,
                        beforeBlackboxes,
                        appErrorsPath,
                        result,
                        logLines,
                        p => pipeline = p);
                }

                DateTime startUtc = ResolveStartUtc(options.Start, timeline);
                logLines.Add($"Início da reprodução: {startUtc:O} (opção --start {options.Start})");
                logLines.Add($"Semente: {options.Seed}");

                SimFuelState? preSliceFuel = null;
                SimWeightState? preSliceWeight = null;
                SimIntegrityState? preSliceIntegrity = null;
                SimFailureState? preSliceFailure = null;
                SensorFrame? preSliceFrame = null;
                SimTelemetry? unusedPreSliceTel = null;

                DateTime legWindowStartUtc;
                DateTime legWindowEndUtc;
                if (cutMode == "auto")
                {
                    var fullTimeline = timeline;
                    DateTime sliceFrom = FindLastTelUtcAtOrBefore(fullTimeline, startUtc) ?? fullTimeline.StartUtc;
                    DateTime? legEndUtc = fullTimeline.FindLegEndUtc(startUtc);
                    DateTime sliceTo = legEndUtc ?? fullTimeline.Events[^1].Utc;

                    for (int i = 0; i < fullTimeline.Events.Count && fullTimeline.Events[i].Utc < sliceFrom; i++)
                    {
                        UpdateLastStates(
                            fullTimeline.Events[i],
                            ref unusedPreSliceTel,
                            ref preSliceFuel,
                            ref preSliceWeight,
                            ref preSliceIntegrity,
                            ref preSliceFailure,
                            ref preSliceFrame);
                    }

                    timeline = fullTimeline.Slice(sliceFrom, sliceTo);
                    if (timeline.Events.Count == 0)
                    {
                        throw new InvalidOperationException($"Recorte da perna vazio para [{sliceFrom:O}, {sliceTo:O}].");
                    }

                    string cutDetail = legEndUtc.HasValue ? "fim após corte do motor" : "sem corte";
                    result.LegSummary = $"{sliceFrom:O} → {sliceTo:O} ({cutDetail})";
                    logLines.Add($"Perna: {result.LegSummary}");
                    legWindowStartUtc = sliceFrom;
                    legWindowEndUtc = sliceTo;
                }
                else
                {
                    legWindowStartUtc = FindLastTelUtcAtOrBefore(timeline, startUtc) ?? startUtc;
                    legWindowEndUtc = timeline.Events[^1].Utc;
                }

                string? effectiveBlackboxDir = !string.IsNullOrWhiteSpace(options.BlackboxDir)
                    ? Path.GetFullPath(options.BlackboxDir)
                    : ResolveDefaultBlackboxDir(originDbPath);
                var (expectedOutcome, expectedSource) = OriginalBlackbox.ResolveExpectedOutcome(
                    expectMode,
                    effectiveBlackboxDir,
                    legWindowStartUtc,
                    legWindowEndUtc,
                    TimeZoneInfo.Local);
                result.ExpectedOutcome = expectedOutcome;
                result.ExpectedOutcomeSource = expectedSource;
                logLines.Add($"Desfecho esperado: {OriginalBlackbox.FormatOutcome(expectedOutcome)} ({expectedSource})");

                // Extrai trajetória e destino da linha do tempo original antes de aplicar teleport/mutações
                var origLastTel = timeline.LastTelAtOrBefore(startUtc)
                    ?? throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {startUtc:O}.");
                int origFirstIdx = 0;
                while (origFirstIdx < timeline.Events.Count && timeline.Events[origFirstIdx].Utc < startUtc)
                {
                    origFirstIdx++;
                }
                var origTrack = ExtractTrack(timeline, origFirstIdx, startUtc, origLastTel);
                var origFinalGroundTel = timeline.FinalGroundTel();

                MutationContext? mutationContext = null;
                bool needsAirports = parsedMutations.Any(m => m.Kind is MutationKind.Divert or MutationKind.OffField);
                if (needsAirports && origFinalGroundTel.HasValue)
                {
                    mutationContext = await LoadMutationContextAsync(
                        dbFactory,
                        origFinalGroundTel.Value.Latitude,
                        origFinalGroundTel.Value.Longitude);
                }

                var scenarioRng = new SystemRandomSource(options.Seed);
                var mutationResult = TimelineMutator.Apply(timeline, parsedMutations, scenarioRng, mutationContext);
                result.Route = mutationResult.Route;
                var chaosPlan = ChaosInjector.Prepare(mutationResult.Timeline, parsedChaos, scenarioRng);
                var effectiveTimeline = chaosPlan.Timeline;
                result.EffectiveTimeline = effectiveTimeline;

                result.ScenarioLog.AddRange(mutationResult.ScenarioLog);
                result.ScenarioLog.AddRange(chaosPlan.ScenarioLog);
                result.ActiveMutations.AddRange(mutationResult.ActiveMutationDescriptions);
                result.ActiveChaos.AddRange(chaosPlan.ActiveChaos);

                foreach (var sLine in result.ScenarioLog)
                {
                    logLines.Add($"[CENÁRIO] {sLine}");
                }

                pipeline = new FlightPipeline(dbFactory, effectiveTimeline.StartUtc, options.Seed);

                SimTelemetry? lastTel = null;
                SimFuelState? lastFuel = preSliceFuel;
                SimWeightState? lastWeight = preSliceWeight;
                SimIntegrityState? lastIntegrity = preSliceIntegrity;
                SimFailureState? lastFailure = preSliceFailure;
                SensorFrame? lastFrame = preSliceFrame;

                int firstIdx = 0;
                while (firstIdx < effectiveTimeline.Events.Count && effectiveTimeline.Events[firstIdx].Utc < startUtc)
                {
                    var e = effectiveTimeline.Events[firstIdx];
                    UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                    firstIdx++;
                }

                if (!lastTel.HasValue)
                {
                    for (int i = firstIdx; i < effectiveTimeline.Events.Count && effectiveTimeline.Events[i].Utc == startUtc; i++)
                    {
                        UpdateLastStates(effectiveTimeline.Events[i], ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                    }
                    lastTel ??= effectiveTimeline.LastTelAtOrBefore(startUtc);
                }

                if (!lastTel.HasValue)
                {
                    throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {startUtc:O}.");
                }

                var initialTel = lastTel.Value;
                var initialFuel = lastFuel;
                var initialWeight = lastWeight;
                var initialIntegrity = lastIntegrity;
                var initialFailure = lastFailure;

                pipeline.Clock.AdvanceTo(startUtc);

                if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                if (lastFailure.HasValue) pipeline.Sim.InjectDebugFailure(lastFailure.Value);
                if (lastFrame != null) pipeline.Frames.InjectDebugFrame(lastFrame);
                pipeline.Sim.SetDebugData(lastTel.Value);

                var prep = await FlightPreparation.PrepareAsync(
                    pipeline.Factory,
                    pipeline.PartCatalog,
                    pipeline.Clock,
                    options,
                    startUtc,
                    initialTel,
                    initialWeight,
                    origFinalGroundTel,
                    origTrack);

                result.Prepared = prep.Summary;
                if (prep.StateLog != null)
                {
                    foreach (var stLine in prep.StateLog)
                    {
                        result.ScenarioLog.Add(stLine);
                        logLines.Add($"[CENÁRIO] {stLine}");
                    }
                }

                result.Before = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    partCatalog: pipeline.PartCatalog,
                    componentCatalog: pipeline.ComponentCatalog,
                    limitResolver: pipeline.LimitResolver);

                foreach (var adj in prep.Summary.Adjustments)
                {
                    logLines.Add($"[AJUSTE] {adj}");
                }

                DateTime? activeStartUtc = null;
                DateTime? activeEndUtc = null;
                DateTime? simAccUtc = null; // último instante somado ao tempo de jogo do voo ativo
                var finishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                pipeline.Monitor.OnAlert += (title, message, isCritical) =>
                {
                    string prefix = isCritical ? "[CRÍTICO]" : "[ALERTA]";
                    string line = $"{prefix} {title}: {message}";
                    result.Alerts.Add(line);
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z {line}");
                };

                pipeline.Monitor.OnStatusChanged += status =>
                {
                    var nowUtc = pipeline.Clock.UtcNow;
                    result.StatusLog.Add((nowUtc, status));
                    logLines.Add($"{nowUtc:HH:mm:ss}Z [STATUS] {status}");

                    if (!activeStartUtc.HasValue && string.Equals(status, "VOO ATIVO", StringComparison.OrdinalIgnoreCase))
                    {
                        activeStartUtc = nowUtc;
                    }
                };

                pipeline.Monitor.OnFlightFinished += outcome =>
                {
                    result.Finished = true;
                    result.Outcome = outcome;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [FIM] Success={outcome.Success}, Receita={outcome.Revenue:F2}, XP={outcome.XP}, Msg={outcome.Message}");
                    finishedTcs.TrySetResult(true);
                };

                pipeline.Monitor.OnMonitoringCancelled += () =>
                {
                    result.Cancelled = true;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CANCELADO] Monitoramento cancelado antes da decolagem.");
                    finishedTcs.TrySetResult(true);
                };

                pipeline.Monitor.OnTotalLoss += aircraft =>
                {
                    result.TotalLoss = true;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    string line = $"[PERDA TOTAL] Aeronave {aircraft.Prefix}";
                    result.Alerts.Add(line);
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z {line}");
                    finishedTcs.TrySetResult(true);
                };

                bool started = pipeline.Monitor.StartMonitoring(prep.Pilot, prep.Aircraft, new List<Mission> { prep.Mission });
                if (!started)
                {
                    result.Started = false;
                    result.StartBlockedReason = result.Alerts.LastOrDefault() ?? "StartMonitoring retornou false.";
                    logLines.Add($"[BLOQUEADO] {result.StartBlockedReason}");
                    return result;
                }

                result.Started = true;

                var clockShift = TimeSpan.Zero;
                int pauseIdx = 0;

                for (int i = firstIdx; i < effectiveTimeline.Events.Count; i++)
                {
                    if (finishedTcs.Task.IsCompleted) break;

                    var e = effectiveTimeline.Events[i];

                    if (chaosPlan.Ctd != null && e.Utc >= chaosPlan.Ctd.TriggerUtc)
                    {
                        DateTime ctdClockUtc = chaosPlan.Ctd.TriggerUtc + clockShift;
                        if (ctdClockUtc > pipeline.Clock.UtcNow)
                        {
                            pipeline.Clock.AdvanceTo(ctdClockUtc);
                        }

                        if (activeStartUtc.HasValue)
                        {
                            var end = activeEndUtc ?? pipeline.Clock.UtcNow;
                            result.VirtualFlightSeconds = Math.Max(0.0, (end - activeStartUtc.Value).TotalSeconds);
                        }

                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:CTD] Corte abrupto da stream sem StopMonitoring ({chaosPlan.Ctd.TimeOffsetSeconds:G}s)");
                        pipeline.DisposeAbruptly();
                        pipeline = null;

                        result.CtdRecovery = await RunCtdRecoveryAsync(
                            dbFactory,
                            startUtc,
                            options.Seed,
                            chaosPlan.Ctd.TimeOffsetSeconds,
                            prep,
                            result,
                            initialTel,
                            initialFuel,
                            initialWeight,
                            initialIntegrity,
                            initialFailure,
                            logLines);

                        result.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                        return result;
                    }

                    while (pauseIdx < chaosPlan.Pauses.Count && chaosPlan.Pauses[pauseIdx].TriggerUtc <= e.Utc)
                    {
                        var pause = chaosPlan.Pauses[pauseIdx++];
                        DateTime pauseStartClockUtc = pause.TriggerUtc + clockShift;
                        if (pauseStartClockUtc > pipeline.Clock.UtcNow)
                        {
                            pipeline.Clock.AdvanceTo(pauseStartClockUtc);
                        }

                        int durSec = Math.Max(1, (int)Math.Round(pause.SecondaryValue));
                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:PAUSA] Iniciando pausa de {durSec} s");
                        pipeline.Sim.InjectDebugPause(true);

                        for (int sec = 1; sec <= durSec && !finishedTcs.Task.IsCompleted; sec++)
                        {
                            pipeline.Clock.Advance(TimeSpan.FromSeconds(1));
                            if (activeStartUtc.HasValue && !activeEndUtc.HasValue)
                            {
                                result.PausedSeconds += 1.0;
                            }

                            if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                            if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                            if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                            if (lastFailure.HasValue) pipeline.Sim.InjectDebugFailure(lastFailure.Value);
                            if (lastFrame != null)
                            {
                                pipeline.Frames.InjectDebugFrame(new SensorFrame(lastFrame.Values, pipeline.Clock.UtcNow, lastFrame.SimulationRate));
                            }
                            if (lastTel.HasValue) pipeline.Sim.SetDebugData(lastTel.Value);
                            await Task.Yield();
                        }

                        pipeline.Sim.InjectDebugPause(false);
                        if (simAccUtc.HasValue) simAccUtc = pipeline.Clock.UtcNow; // pausa não conta no tempo de jogo
                        clockShift += TimeSpan.FromSeconds(durSec);
                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:PAUSA] Pausa encerrada (+{durSec} s)");
                    }

                    DateTime effectiveUtc = e.Utc + clockShift;
                    if (effectiveUtc > pipeline.Clock.UtcNow)
                    {
                        pipeline.Clock.AdvanceTo(effectiveUtc);
                    }
                    UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                    if (e.Input is { Kind: "tel" } && lastTel.HasValue && activeStartUtc.HasValue && !activeEndUtc.HasValue)
                    {
                        // Tempo de jogo como o FlightMonitor: intervalo entre pacotes de telemetria × SIMULATION RATE,
                        // com o salto limitado em 10 s (pausa do simulador sem telemetria não conta); slew e
                        // congelamentos não contam (motionPaused do monitor).
                        DateTime simNowUtc = pipeline.Clock.UtcNow;
                        bool motionFrozen = lastIntegrity is { } ig
                            && (ig.IsSlewActive > 0.5 || ig.IsAltitudeFreezeOn > 0.5 || ig.IsAttitudeFreezeOn > 0.5 || ig.IsLatitudeLongitudeFreezeOn > 0.5);
                        if (simAccUtc.HasValue && !motionFrozen)
                        {
                            result.SimFlightSeconds += SimTimeStep.ToSimSeconds((simNowUtc - simAccUtc.Value).TotalSeconds, lastTel.Value.SimulationRate);
                        }
                        simAccUtc = simNowUtc;
                    }

                    var dispatchedEvent = clockShift > TimeSpan.Zero && e.Frame != null
                        ? new TimelineEvent(effectiveUtc, null, new SensorFrame(e.Frame.Values, effectiveUtc, e.Frame.SimulationRate))
                        : e;

                    InputDispatcher.Dispatch(pipeline, dispatchedEvent, result);
                    result.EventsDelivered++;

                    if (e.Input is { Kind: "mark" })
                    {
                        logLines.Add($"{effectiveUtc:HH:mm:ss}Z [MARCA] {result.Marks[^1]}");
                    }

                    await Task.Yield();
                }

                if (chaosPlan.Ctd != null && result.CtdRecovery == null && !finishedTcs.Task.IsCompleted)
                {
                    if (activeStartUtc.HasValue)
                    {
                        var end = activeEndUtc ?? pipeline.Clock.UtcNow;
                        result.VirtualFlightSeconds = Math.Max(0.0, (end - activeStartUtc.Value).TotalSeconds);
                    }

                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:CTD] Corte abrupto no fim da linha do tempo sem StopMonitoring ({chaosPlan.Ctd.TimeOffsetSeconds:G}s)");
                    pipeline.DisposeAbruptly();
                    pipeline = null;

                    result.CtdRecovery = await RunCtdRecoveryAsync(
                        dbFactory,
                        startUtc,
                        options.Seed,
                        chaosPlan.Ctd.TimeOffsetSeconds,
                        prep,
                        result,
                        initialTel,
                        initialFuel,
                        initialWeight,
                        initialIntegrity,
                        initialFailure,
                        logLines);

                    result.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                    return result;
                }

                for (int sec = 1; sec <= 6 && !finishedTcs.Task.IsCompleted; sec++)
                {
                    pipeline.Clock.Advance(TimeSpan.FromSeconds(1));
                    if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                    if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                    if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                    if (lastTel.HasValue) pipeline.Sim.SetDebugData(lastTel.Value);
                    await Task.Yield();
                }

                if (!finishedTcs.Task.IsCompleted)
                {
                    var completed = await Task.WhenAny(finishedTcs.Task, Task.Delay(TimeSpan.FromSeconds(60)));
                    if (completed != finishedTcs.Task)
                    {
                        result.Finished = false;
                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [TIMEOUT] Voo não terminou em 60 s de relógio real.");
                    }
                }

                if (activeStartUtc.HasValue)
                {
                    var end = activeEndUtc ?? pipeline.Clock.UtcNow;
                    result.VirtualFlightSeconds = Math.Max(0.0, (end - activeStartUtc.Value).TotalSeconds);
                }

                if (lastTel.HasValue)
                {
                    double finalEx1 = lastWeight.HasValue ? lastWeight.Value.FuelTotalGallonsEx1 : 0.0;
                    result.FinalOnboardFuelGallons = SimLoadMath.TotalFuelGallons(
                        finalEx1,
                        lastTel.Value.FuelTotalGallons,
                        lastTel.Value.UnusableFuelGallons);
                }
                result.UnpaidFuelGallons = pipeline.Monitor.UnpaidFuelGallons;

                result.After = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    result.Before.TransactionIds,
                    result.Before.FlightIds,
                    pipeline.PartCatalog,
                    pipeline.ComponentCatalog,
                    pipeline.LimitResolver);

                if (chaosPlan.Refinish &&
                    result.Finished &&
                    result.Outcome != null &&
                    pipeline.FlightService.FinishCalls >= 1)
                {
                    result.RefinishAttempted = true;
                    try
                    {
                        await pipeline.FlightService.ReplayLastFinishAsync();
                    }
                    catch (Exception ex)
                    {
                        result.RefinishError = $"{ex.GetType().Name}: {ex.Message}";
                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:REFINISH] Exceção na 2ª finalização: {result.RefinishError}");
                    }

                    result.AfterRefinish = await CareerSnapshot.TakeAsync(
                        pipeline.Factory,
                        prep.Pilot.Id,
                        prep.Aircraft.Id,
                        prep.Mission.Id,
                        result.After.TransactionIds,
                        result.After.FlightIds,
                        pipeline.PartCatalog,
                        pipeline.ComponentCatalog,
                        pipeline.LimitResolver);

                    double dBalance = result.AfterRefinish.Balance - result.After.Balance;
                    double dAirframe = result.AfterRefinish.AirframeHours - result.After.AirframeHours;
                    int newTx = result.AfterRefinish.Transactions.Count;
                    int newFl = result.AfterRefinish.Flights.Count;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CAOS:REFINISH] 2ª finalização concluída: +{newTx} tx, +{newFl} voo(s), Δsaldo={dBalance:F2}, Δhorímetro={dAirframe:F6} h" +
                        (result.RefinishError != null ? $" (erro: {result.RefinishError})" : string.Empty));
                }

                result.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                return result;
            }
            finally
            {
                wall.Stop();
                result.WallSeconds = wall.Elapsed.TotalSeconds;

                pipeline?.Dispose();
                result.AppErrorsNewText = ReadAppErrorsDelta(appErrorsPath, result.AppErrorsBytesBefore, maxBytes: 4096);
                result.BlackboxPath ??= FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                if (ownsWorkDb)
                {
                    DatabaseCopy.Cleanup(workDir, workDbPath, options.KeepDb, runDir, line => logLines.Add(line));
                }

                try
                {
                    await File.WriteAllLinesAsync(Path.Combine(runDir, "execucao.log"), logLines, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ReplayRunner] Falha ao gravar execucao.log: {ex.Message}");
                }
            }
        }

        private static async Task<ReplayResult> RunChainAsync(
            ReplayOptions options,
            FlightTimeline fullTimeline,
            ChainWindows w,
            string refuelMode,
            string expectMode,
            WorkDbContextFactory dbFactory,
            string? originDbPath,
            string runDir,
            string flightsLogDir,
            Dictionary<string, DateTime> beforeBlackboxes1,
            string appErrorsPath,
            ReplayResult leg1,
            List<string> logLines,
            Action<FlightPipeline?> setPipeline)
        {
            logLines.Add($"Início da cadeia: {w.Start1Utc:O} (opção --start {options.Start}, --refuel {refuelMode})");
            logLines.Add($"Semente: {options.Seed}");

            SimFuelState? preSliceFuel = null;
            SimWeightState? preSliceWeight = null;
            SimIntegrityState? preSliceIntegrity = null;
            SimFailureState? preSliceFailure = null;
            SensorFrame? preSliceFrame = null;
            SimTelemetry? unusedPreSliceTel = null;

            for (int i = 0; i < fullTimeline.Events.Count && fullTimeline.Events[i].Utc < w.SliceFromUtc; i++)
            {
                UpdateLastStates(
                    fullTimeline.Events[i],
                    ref unusedPreSliceTel,
                    ref preSliceFuel,
                    ref preSliceWeight,
                    ref preSliceIntegrity,
                    ref preSliceFailure,
                    ref preSliceFrame);
            }

            var chainTimeline = fullTimeline.Slice(w.SliceFromUtc, w.End2Utc);
            if (chainTimeline.Events.Count == 0)
            {
                throw new InvalidOperationException($"Recorte da cadeia vazio para [{w.SliceFromUtc:O}, {w.End2Utc:O}].");
            }
            var leg1Slice = fullTimeline.Slice(w.SliceFromUtc, w.End1Utc);

            leg1.LegIndex = 1;
            leg1.EffectiveTimeline = chainTimeline;
            leg1.LegSummary = $"{w.SliceFromUtc:O} → {w.End1Utc:O} (fim após corte do motor)";

            var leg2 = new ReplayResult
            {
                LegIndex = 2,
                Seed = options.Seed,
                RunDirectory = runDir,
                AppErrorsBytesBefore = leg1.AppErrorsBytesBefore,
                LegSummary = $"{w.Leg2SliceFromUtc:O} → {w.End2Utc:O} ({(w.Leg2HasEngineCut ? "fim após corte do motor" : "sem corte")})"
            };
            leg1.NextLeg = leg2;

            string? effectiveBlackboxDir = !string.IsNullOrWhiteSpace(options.BlackboxDir)
                ? Path.GetFullPath(options.BlackboxDir)
                : ResolveDefaultBlackboxDir(originDbPath);

            var (exp1, expSrc1) = OriginalBlackbox.ResolveExpectedOutcome(
                "auto",
                effectiveBlackboxDir,
                w.SliceFromUtc,
                w.End1Utc,
                TimeZoneInfo.Local);
            leg1.ExpectedOutcome = exp1;
            leg1.ExpectedOutcomeSource = expSrc1;

            var (exp2, expSrc2) = OriginalBlackbox.ResolveExpectedOutcome(
                expectMode,
                effectiveBlackboxDir,
                w.Leg2SliceFromUtc,
                w.End2Utc,
                TimeZoneInfo.Local);
            leg2.ExpectedOutcome = exp2;
            leg2.ExpectedOutcomeSource = expSrc2;

            logLines.Add($"Perna 1: {leg1.LegSummary} | esperado={OriginalBlackbox.FormatOutcome(exp1)} ({expSrc1})");
            logLines.Add($"Perna 2: {leg2.LegSummary} | esperado={OriginalBlackbox.FormatOutcome(exp2)} ({expSrc2})");

            var origLastTel = chainTimeline.LastTelAtOrBefore(w.Start1Utc)
                ?? throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {w.Start1Utc:O}.");
            int firstIdx = 0;
            while (firstIdx < chainTimeline.Events.Count && chainTimeline.Events[firstIdx].Utc < w.Start1Utc)
            {
                firstIdx++;
            }

            var origTrack = ExtractTrack(chainTimeline, firstIdx, w.Start1Utc, origLastTel);
            var leg1FinalGroundTel = leg1Slice.FinalGroundTel();
            var leg2FinalGroundTel = chainTimeline.FinalGroundTel();

            var pipeline = new FlightPipeline(dbFactory, chainTimeline.StartUtc, options.Seed);
            setPipeline(pipeline);

            SimTelemetry? lastTel = null;
            SimFuelState? lastFuel = preSliceFuel;
            SimWeightState? lastWeight = preSliceWeight;
            SimIntegrityState? lastIntegrity = preSliceIntegrity;
            SimFailureState? lastFailure = preSliceFailure;
            SensorFrame? lastFrame = preSliceFrame;

            for (int i = 0; i < firstIdx; i++)
            {
                UpdateLastStates(chainTimeline.Events[i], ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
            }

            if (!lastTel.HasValue)
            {
                for (int i = firstIdx; i < chainTimeline.Events.Count && chainTimeline.Events[i].Utc == w.Start1Utc; i++)
                {
                    UpdateLastStates(chainTimeline.Events[i], ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                }
                lastTel ??= chainTimeline.LastTelAtOrBefore(w.Start1Utc);
            }

            if (!lastTel.HasValue)
            {
                throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {w.Start1Utc:O}.");
            }

            pipeline.Clock.AdvanceTo(w.Start1Utc);

            if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
            if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
            if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
            if (lastFailure.HasValue) pipeline.Sim.InjectDebugFailure(lastFailure.Value);
            if (lastFrame != null) pipeline.Frames.InjectDebugFrame(lastFrame);
            pipeline.Sim.SetDebugData(lastTel.Value);

            var prep = await FlightPreparation.PrepareAsync(
                pipeline.Factory,
                pipeline.PartCatalog,
                pipeline.Clock,
                options,
                w.Start1Utc,
                lastTel.Value,
                lastWeight,
                leg2FinalGroundTel,
                origTrack);

            string intermediateIcao = string.Empty;
            if (leg1FinalGroundTel.HasValue)
            {
                await using var airportCtx = await pipeline.Factory.CreateDbContextAsync();
                intermediateIcao = await FlightPreparation.FindNearestAirportIcaoAsync(
                    airportCtx,
                    leg1FinalGroundTel.Value.Latitude,
                    leg1FinalGroundTel.Value.Longitude) ?? string.Empty;
            }

            string finalIcao = prep.Summary.ExpectedDestinationIcao;
            string fuelType = prep.Aircraft.AircraftType?.FuelType ?? "AVGAS";
            var difficulty = prep.Pilot.Difficulty;
            int airportTierAtRefuel = 3;

            leg1.Prepared = prep.Summary with
            {
                ExpectedDestinationIcao = !string.IsNullOrWhiteSpace(intermediateIcao)
                    ? intermediateIcao
                    : prep.Summary.ExpectedDestinationIcao
            };

            if (prep.StateLog != null)
            {
                foreach (var stLine in prep.StateLog)
                {
                    leg1.ScenarioLog.Add(stLine);
                    logLines.Add($"[CENÁRIO] {stLine}");
                }
            }

            foreach (var adj in prep.Summary.Adjustments)
            {
                logLines.Add($"[AJUSTE] {adj}");
            }

            leg1.Before = await CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                partCatalog: pipeline.PartCatalog,
                componentCatalog: pipeline.ComponentCatalog,
                limitResolver: pipeline.LimitResolver);

            ReplayResult activeLeg = leg1;
            DateTime? activeStartUtc = null;
            DateTime? activeEndUtc = null;
            DateTime? simAccUtc = null;
            var legFinishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            pipeline.Monitor.OnAlert += (title, message, isCritical) =>
            {
                string prefix = isCritical ? "[CRÍTICO]" : "[ALERTA]";
                string line = $"{prefix} {title}: {message}";
                activeLeg.Alerts.Add(line);
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [P{activeLeg.LegIndex}] {line}");
            };

            pipeline.Monitor.OnStatusChanged += status =>
            {
                var nowUtc = pipeline.Clock.UtcNow;
                activeLeg.StatusLog.Add((nowUtc, status));
                logLines.Add($"{nowUtc:HH:mm:ss}Z [P{activeLeg.LegIndex}] [STATUS] {status}");

                if (!activeStartUtc.HasValue && string.Equals(status, "VOO ATIVO", StringComparison.OrdinalIgnoreCase))
                {
                    activeStartUtc = nowUtc;
                }
            };

            pipeline.Monitor.OnFlightFinished += outcome =>
            {
                activeLeg.Finished = true;
                activeLeg.Outcome = outcome;
                activeEndUtc ??= pipeline.Clock.UtcNow;
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [P{activeLeg.LegIndex}] [FIM] Success={outcome.Success}, Receita={outcome.Revenue:F2}, XP={outcome.XP}, Msg={outcome.Message}");
                legFinishedTcs.TrySetResult(true);
            };

            pipeline.Monitor.OnMonitoringCancelled += () =>
            {
                activeLeg.Cancelled = true;
                activeEndUtc ??= pipeline.Clock.UtcNow;
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [P{activeLeg.LegIndex}] [CANCELADO] Monitoramento cancelado antes da decolagem.");
                legFinishedTcs.TrySetResult(true);
            };

            pipeline.Monitor.OnTotalLoss += aircraft =>
            {
                activeLeg.TotalLoss = true;
                activeEndUtc ??= pipeline.Clock.UtcNow;
                string line = $"[PERDA TOTAL] Aeronave {aircraft.Prefix}";
                activeLeg.Alerts.Add(line);
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [P{activeLeg.LegIndex}] {line}");
                legFinishedTcs.TrySetResult(true);
            };

            bool started1 = pipeline.Monitor.StartMonitoring(prep.Pilot, prep.Aircraft, new List<Mission> { prep.Mission });
            if (!started1)
            {
                leg1.Started = false;
                leg1.StartBlockedReason = leg1.Alerts.LastOrDefault() ?? "StartMonitoring retornou false.";
                logLines.Add($"[BLOQUEADO] Perna 1: {leg1.StartBlockedReason}");
                leg1.After = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    leg1.Before.TransactionIds,
                    leg1.Before.FlightIds,
                    pipeline.PartCatalog,
                    pipeline.ComponentCatalog,
                    pipeline.LimitResolver);
                leg1.Chain = new ChainInfo(
                    refuelMode,
                    null,
                    0.0,
                    intermediateIcao,
                    finalIcao,
                    fuelType,
                    airportTierAtRefuel,
                    difficulty,
                    leg1.After);
                return leg1;
            }

            leg1.Started = true;

            int eventIdx = firstIdx;
            bool leg1CutoffAtStart2 = false;
            for (; eventIdx < chainTimeline.Events.Count && !legFinishedTcs.Task.IsCompleted; eventIdx++)
            {
                var e = chainTimeline.Events[eventIdx];
                if (e.Utc >= w.Start2Utc)
                {
                    leg1CutoffAtStart2 = true;
                    break;
                }

                if (e.Utc > pipeline.Clock.UtcNow)
                {
                    pipeline.Clock.AdvanceTo(e.Utc);
                }
                UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                if (e.Input is { Kind: "tel" } && lastTel.HasValue && activeStartUtc.HasValue && !activeEndUtc.HasValue)
                {
                    DateTime simNowUtc = pipeline.Clock.UtcNow;
                    bool motionFrozen = lastIntegrity is { } ig
                        && (ig.IsSlewActive > 0.5 || ig.IsAltitudeFreezeOn > 0.5 || ig.IsAttitudeFreezeOn > 0.5 || ig.IsLatitudeLongitudeFreezeOn > 0.5);
                    if (simAccUtc.HasValue && !motionFrozen)
                    {
                        leg1.SimFlightSeconds += SimTimeStep.ToSimSeconds((simNowUtc - simAccUtc.Value).TotalSeconds, lastTel.Value.SimulationRate);
                    }
                    simAccUtc = simNowUtc;
                }

                InputDispatcher.Dispatch(pipeline, e, leg1);
                leg1.EventsDelivered++;
                if (e.Input is { Kind: "mark" })
                {
                    logLines.Add($"{e.Utc:HH:mm:ss}Z [P1] [MARCA] {leg1.Marks[^1]}");
                }

                await Task.Yield();
            }

            if (activeStartUtc.HasValue)
            {
                var end1Actual = activeEndUtc ?? pipeline.Clock.UtcNow;
                leg1.VirtualFlightSeconds = Math.Max(0.0, (end1Actual - activeStartUtc.Value).TotalSeconds);
            }
            if (lastTel.HasValue)
            {
                double ex1 = lastWeight.HasValue ? lastWeight.Value.FuelTotalGallonsEx1 : 0.0;
                leg1.FinalOnboardFuelGallons = SimLoadMath.TotalFuelGallons(ex1, lastTel.Value.FuelTotalGallons, lastTel.Value.UnusableFuelGallons);
            }
            leg1.UnpaidFuelGallons = pipeline.Monitor.UnpaidFuelGallons;
            leg1.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes1);

            leg1.After = await CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                leg1.Before.TransactionIds,
                leg1.Before.FlightIds,
                pipeline.PartCatalog,
                pipeline.ComponentCatalog,
                pipeline.LimitResolver);

            if (string.IsNullOrWhiteSpace(intermediateIcao))
            {
                intermediateIcao = !string.IsNullOrWhiteSpace(leg1.Outcome?.Destination)
                    ? leg1.Outcome!.Destination
                    : leg1.After.PilotAirportIcao;
                if (leg1.Prepared != null && !string.IsNullOrWhiteSpace(intermediateIcao))
                {
                    leg1.Prepared = leg1.Prepared with { ExpectedDestinationIcao = intermediateIcao };
                }
            }

            {
                string tierIcao = !string.IsNullOrWhiteSpace(leg1.After.PilotAirportIcao)
                    ? leg1.After.PilotAirportIcao
                    : intermediateIcao;
                if (!string.IsNullOrWhiteSpace(tierIcao))
                {
                    await using var tierCtx = await pipeline.Factory.CreateDbContextAsync();
                    var tierAirport = await tierCtx.Airports.AsNoTracking().FirstOrDefaultAsync(a => a.ICAO == tierIcao);
                    if (tierAirport != null && tierAirport.Tier > 0)
                    {
                        airportTierAtRefuel = tierAirport.Tier;
                    }
                }
            }

            if (leg1CutoffAtStart2 || !leg1.Finished || leg1.TotalLoss || leg1.Cancelled)
            {
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CADEIA] Perna 1 não concluiu antes de Start2 ({w.Start2Utc:O}); perna 2 não iniciada.");
                leg1.Chain = new ChainInfo(
                    refuelMode,
                    null,
                    0.0,
                    intermediateIcao,
                    finalIcao,
                    fuelType,
                    airportTierAtRefuel,
                    difficulty,
                    leg1.After);
                return leg1;
            }

            // Analisa a janela entre o fim da perna 1 e start2 para localizar a primeira subida > 0,5 gal no solo
            int interLegStartIdx = eventIdx;
            double minFuel = lastTel.HasValue && double.IsFinite(lastTel.Value.FuelTotalGallons)
                ? lastTel.Value.FuelTotalGallons
                : 0.0;
            int lastAtMinTelIdx = -1;
            int riseEventIdx = -1;
            double maxFuelAfterRise = minFuel;

            for (int k = interLegStartIdx; k < chainTimeline.Events.Count && chainTimeline.Events[k].Utc <= w.Start2Utc; k++)
            {
                var ev = chainTimeline.Events[k];
                if (ev.Input is not { Kind: "tel" }) continue;
                var tel = ev.Input.As<SimTelemetry>();
                if (!tel.IsOnGround || !double.IsFinite(tel.FuelTotalGallons)) continue;

                if (riseEventIdx < 0)
                {
                    if (tel.FuelTotalGallons < minFuel)
                    {
                        minFuel = tel.FuelTotalGallons;
                    }

                    if ((tel.FuelTotalGallons - minFuel) > 0.5)
                    {
                        riseEventIdx = k;
                        maxFuelAfterRise = tel.FuelTotalGallons;
                    }
                    else if (tel.FuelTotalGallons <= minFuel + 0.05)
                    {
                        lastAtMinTelIdx = k;
                    }
                }
                else
                {
                    maxFuelAfterRise = Math.Max(maxFuelAfterRise, tel.FuelTotalGallons);
                }
            }

            double recordedRiseGallons = riseEventIdx >= 0 ? Math.Max(0.0, maxFuelAfterRise - minFuel) : 0.0;
            bool truckRequested = false;
            DateTime? truckRequestedUtc = null;

            void RequestFuelTruckNow(double currentGallons)
            {
                if (truckRequested || refuelMode != "truck") return;
                pipeline.Sim.InjectDebugPilotEvent("REQUEST_FUEL_KEY", 0, masked: false);
                truckRequested = true;
                truckRequestedUtc = pipeline.Clock.UtcNow;
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CADEIA] caminhão solicitado (combustível {currentGallons:F2} gal, subida gravada +{recordedRiseGallons:F2} gal)");
            }

            // Fase inter-pernas: entrega eventos com monitoramento desligado até start2
            for (; eventIdx < chainTimeline.Events.Count && chainTimeline.Events[eventIdx].Utc < w.Start2Utc; eventIdx++)
            {
                var e = chainTimeline.Events[eventIdx];
                if (e.Utc > pipeline.Clock.UtcNow)
                {
                    pipeline.Clock.AdvanceTo(e.Utc);
                }

                if (refuelMode == "truck" && riseEventIdx >= 0 && !truckRequested && lastAtMinTelIdx < 0 && eventIdx == riseEventIdx)
                {
                    RequestFuelTruckNow(lastTel?.FuelTotalGallons ?? minFuel);
                }

                UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                InputDispatcher.Dispatch(pipeline, e, leg1);
                leg1.EventsDelivered++;

                if (refuelMode == "truck" && riseEventIdx >= 0 && !truckRequested && eventIdx == lastAtMinTelIdx)
                {
                    RequestFuelTruckNow(lastTel?.FuelTotalGallons ?? minFuel);
                }

                await Task.Yield();
            }

            // Se a subida ocorreu exatamente em start2 (muito raro), garante solicitação antes de entregar esse pacote/iniciar
            if (refuelMode == "truck" && riseEventIdx >= 0 && !truckRequested && eventIdx == riseEventIdx)
            {
                if (chainTimeline.Events[eventIdx].Utc > pipeline.Clock.UtcNow)
                {
                    pipeline.Clock.AdvanceTo(chainTimeline.Events[eventIdx].Utc);
                }
                RequestFuelTruckNow(lastTel?.FuelTotalGallons ?? minFuel);
            }

            if (w.Start2Utc > pipeline.Clock.UtcNow)
            {
                pipeline.Clock.AdvanceTo(w.Start2Utc);
            }

            // Prepara início da Perna 2 em start2
            activeLeg = leg2;
            activeStartUtc = null;
            activeEndUtc = null;
            simAccUtc = null;
            legFinishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var beforeBlackboxes2 = SnapshotBlackboxes(flightsLogDir);

            leg2.Prepared = prep.Summary with
            {
                OriginIcao = !string.IsNullOrWhiteSpace(leg1.After.PilotAirportIcao) ? leg1.After.PilotAirportIcao : intermediateIcao,
                ExpectedDestinationIcao = finalIcao,
                StartUtc = w.Start2Utc,
                Adjustments = Array.Empty<string>()
            };

            bool started2;
            await using (var readCtx = await pipeline.Factory.CreateDbContextAsync())
            {
                var reloadedPilot = await readCtx.Pilots.AsNoTracking().FirstAsync(p => p.Id == prep.Pilot.Id);
                var reloadedAircraft = await readCtx.PilotAircrafts
                    .AsNoTracking()
                    .Include(a => a.AircraftType)
                    .FirstAsync(a => a.Id == prep.Aircraft.Id);
                var reloadedMission = await readCtx.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == prep.Mission.Id);
                var missions2 = reloadedMission != null ? new List<Mission> { reloadedMission } : new List<Mission>();

                started2 = pipeline.Monitor.StartMonitoring(reloadedPilot, reloadedAircraft, missions2);
            }

            // Captura Before da perna 2 logo após StartMonitoring (quando ForceComplete do caminhão já cobrou/gravou se estava armado)
            leg2.Before = await CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                partCatalog: pipeline.PartCatalog,
                componentCatalog: pipeline.ComponentCatalog,
                limitResolver: pipeline.LimitResolver);
            leg2.Prepared = leg2.Prepared with { StartFuelGallons = Math.Round(leg2.Before.FuelAmount, 1) };

            if (!started2)
            {
                leg2.Started = false;
                leg2.StartBlockedReason = leg2.Alerts.LastOrDefault() ?? "StartMonitoring retornou false.";
                logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CADEIA] Perna 2 bloqueada ao iniciar: {leg2.StartBlockedReason}");

                leg2.After = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    leg2.Before.TransactionIds,
                    leg2.Before.FlightIds,
                    pipeline.PartCatalog,
                    pipeline.ComponentCatalog,
                    pipeline.LimitResolver);

                var chainAfterBlocked = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    leg1.Before.TransactionIds,
                    leg1.Before.FlightIds,
                    pipeline.PartCatalog,
                    pipeline.ComponentCatalog,
                    pipeline.LimitResolver);

                leg1.Chain = new ChainInfo(
                    refuelMode,
                    truckRequestedUtc,
                    recordedRiseGallons,
                    intermediateIcao,
                    finalIcao,
                    fuelType,
                    airportTierAtRefuel,
                    difficulty,
                    chainAfterBlocked);
                return leg1;
            }

            leg2.Started = true;

            for (; eventIdx < chainTimeline.Events.Count && !legFinishedTcs.Task.IsCompleted; eventIdx++)
            {
                var e = chainTimeline.Events[eventIdx];
                if (e.Utc > pipeline.Clock.UtcNow)
                {
                    pipeline.Clock.AdvanceTo(e.Utc);
                }

                UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                if (e.Input is { Kind: "tel" } && lastTel.HasValue && activeStartUtc.HasValue && !activeEndUtc.HasValue)
                {
                    DateTime simNowUtc = pipeline.Clock.UtcNow;
                    bool motionFrozen = lastIntegrity is { } ig
                        && (ig.IsSlewActive > 0.5 || ig.IsAltitudeFreezeOn > 0.5 || ig.IsAttitudeFreezeOn > 0.5 || ig.IsLatitudeLongitudeFreezeOn > 0.5);
                    if (simAccUtc.HasValue && !motionFrozen)
                    {
                        leg2.SimFlightSeconds += SimTimeStep.ToSimSeconds((simNowUtc - simAccUtc.Value).TotalSeconds, lastTel.Value.SimulationRate);
                    }
                    simAccUtc = simNowUtc;
                }

                InputDispatcher.Dispatch(pipeline, e, leg2);
                leg2.EventsDelivered++;
                if (e.Input is { Kind: "mark" })
                {
                    logLines.Add($"{e.Utc:HH:mm:ss}Z [P2] [MARCA] {leg2.Marks[^1]}");
                }

                await Task.Yield();
            }

            for (int sec = 1; sec <= 6 && !legFinishedTcs.Task.IsCompleted; sec++)
            {
                pipeline.Clock.Advance(TimeSpan.FromSeconds(1));
                if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                if (lastTel.HasValue) pipeline.Sim.SetDebugData(lastTel.Value);
                await Task.Yield();
            }

            if (!legFinishedTcs.Task.IsCompleted)
            {
                var completed = await Task.WhenAny(legFinishedTcs.Task, Task.Delay(TimeSpan.FromSeconds(60)));
                if (completed != legFinishedTcs.Task)
                {
                    leg2.Finished = false;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [P2] [TIMEOUT] Voo não terminou em 60 s de relógio real.");
                }
            }

            if (activeStartUtc.HasValue)
            {
                var end2Actual = activeEndUtc ?? pipeline.Clock.UtcNow;
                leg2.VirtualFlightSeconds = Math.Max(0.0, (end2Actual - activeStartUtc.Value).TotalSeconds);
            }
            if (lastTel.HasValue)
            {
                double finalEx1 = lastWeight.HasValue ? lastWeight.Value.FuelTotalGallonsEx1 : 0.0;
                leg2.FinalOnboardFuelGallons = SimLoadMath.TotalFuelGallons(finalEx1, lastTel.Value.FuelTotalGallons, lastTel.Value.UnusableFuelGallons);
            }
            leg2.UnpaidFuelGallons = pipeline.Monitor.UnpaidFuelGallons;
            leg2.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes2);

            leg2.After = await CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                leg2.Before.TransactionIds,
                leg2.Before.FlightIds,
                pipeline.PartCatalog,
                pipeline.ComponentCatalog,
                pipeline.LimitResolver);

            var chainAfter = await CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                leg1.Before.TransactionIds,
                leg1.Before.FlightIds,
                pipeline.PartCatalog,
                pipeline.ComponentCatalog,
                pipeline.LimitResolver);

            leg1.Chain = new ChainInfo(
                refuelMode,
                truckRequestedUtc,
                recordedRiseGallons,
                intermediateIcao,
                finalIcao,
                fuelType,
                airportTierAtRefuel,
                difficulty,
                chainAfter);

            return leg1;
        }

        public static void ValidateOptions(ReplayOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (options.Legs is not (1 or 2))
            {
                throw new ArgumentException($"Valor inválido para --legs: '{options.Legs}'. Use 1 ou 2.", nameof(options));
            }

            NormalizeRefuel(options.Refuel);
            string cut = NormalizeCut(options.Cut);
            if (options.Legs == 2)
            {
                if (cut == "off")
                {
                    throw new ArgumentException("--legs 2 não aceita --cut off.", nameof(options));
                }
                if (!string.IsNullOrWhiteSpace(options.Mutations))
                {
                    throw new ArgumentException("--legs 2 não aceita --mutate.", nameof(options));
                }
                if (!string.IsNullOrWhiteSpace(options.Chaos))
                {
                    throw new ArgumentException("--legs 2 não aceita --chaos.", nameof(options));
                }
            }
        }

        public static string NormalizeRefuel(string? refuelOption)
        {
            if (string.IsNullOrWhiteSpace(refuelOption))
            {
                return "truck";
            }

            string norm = refuelOption.Trim().ToLowerInvariant();
            return norm switch
            {
                "truck" or "none" => norm,
                _ => throw new ArgumentException($"Valor inválido para --refuel: '{refuelOption}'. Use truck ou none.", nameof(refuelOption))
            };
        }

        public static bool TryResolveChainWindows(
            FlightTimeline fullTimeline,
            string startOption,
            out ChainWindows? windows,
            out string? error)
        {
            ArgumentNullException.ThrowIfNull(fullTimeline);
            windows = null;
            error = null;

            if (fullTimeline.Events.Count == 0)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            DateTime start1;
            try
            {
                start1 = ResolveStartUtc(startOption, fullTimeline);
            }
            catch (InvalidOperationException)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            DateTime? end1 = fullTimeline.FindLegEndUtc(start1);
            if (!end1.HasValue)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            DateTime lastUtc = fullTimeline.Events[^1].Utc;
            var rest = fullTimeline.Slice(end1.Value, lastUtc);
            if (rest.Events.Count == 0)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            DateTime start2;
            try
            {
                start2 = rest.FindAutoStartUtc();
            }
            catch (InvalidOperationException)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            bool seenGround = false;
            bool hasTakeoff = false;
            foreach (var e in rest.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!IsValidPosition(tel)) continue;

                if (tel.IsOnGround)
                {
                    seenGround = true;
                }
                else if (seenGround && e.Utc > end1.Value)
                {
                    hasTakeoff = true;
                    break;
                }
            }

            if (!hasTakeoff)
            {
                error = $"a gravação não tem segunda perna depois de {startOption}";
                return false;
            }

            DateTime? end2Opt = fullTimeline.FindLegEndUtc(start2);
            DateTime end2 = end2Opt ?? lastUtc;
            DateTime sliceFrom = FindLastTelUtcAtOrBefore(fullTimeline, start1) ?? fullTimeline.StartUtc;
            DateTime leg2SliceFrom = FindLastTelUtcAtOrBefore(fullTimeline, start2) ?? start2;

            windows = new ChainWindows(
                Start1Utc: start1,
                SliceFromUtc: sliceFrom,
                End1Utc: end1.Value,
                Start2Utc: start2,
                Leg2SliceFromUtc: leg2SliceFrom,
                End2Utc: end2,
                Leg2HasEngineCut: end2Opt.HasValue);
            return true;
        }

        private static async Task<CtdRecoveryInfo> RunCtdRecoveryAsync(
            WorkDbContextFactory dbFactory,
            DateTime startUtc,
            int seed,
            double triggerOffsetSeconds,
            PreparedFlightContext prep,
            ReplayResult result,
            SimTelemetry initialTel,
            SimFuelState? initialFuel,
            SimWeightState? initialWeight,
            SimIntegrityState? initialIntegrity,
            SimFailureState? initialFailure,
            List<string> logLines)
        {
            var restartAlerts = new List<string>();
            bool restartSucceeded = false;
            string? exceptionMsg = null;

            using var recoveryPipeline = new FlightPipeline(dbFactory, startUtc, seed);

            result.After = await CareerSnapshot.TakeAsync(
                recoveryPipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                result.Before!.TransactionIds,
                result.Before.FlightIds,
                recoveryPipeline.PartCatalog,
                recoveryPipeline.ComponentCatalog,
                recoveryPipeline.LimitResolver);

            if (initialTel.IsOnGround)
            {
                double finalEx1 = initialWeight.HasValue ? initialWeight.Value.FuelTotalGallonsEx1 : 0.0;
                result.FinalOnboardFuelGallons = SimLoadMath.TotalFuelGallons(
                    finalEx1,
                    initialTel.FuelTotalGallons,
                    initialTel.UnusableFuelGallons);
            }

            recoveryPipeline.Monitor.OnAlert += (title, message, isCritical) =>
            {
                string prefix = isCritical ? "[CRÍTICO]" : "[ALERTA]";
                string line = $"{prefix} {title}: {message}";
                restartAlerts.Add(line);
                logLines.Add($"[CTD-REINÍCIO] {line}");
            };

            try
            {
                if (initialFuel.HasValue) recoveryPipeline.Sim.InjectDebugFuel(initialFuel.Value);
                if (initialWeight.HasValue) recoveryPipeline.Sim.InjectDebugWeight(initialWeight.Value);
                if (initialIntegrity.HasValue) recoveryPipeline.Sim.InjectDebugIntegrity(initialIntegrity.Value);
                if (initialFailure.HasValue) recoveryPipeline.Sim.InjectDebugFailure(initialFailure.Value);
                recoveryPipeline.Sim.SetDebugData(initialTel);

                await using var readCtx = await recoveryPipeline.Factory.CreateDbContextAsync();
                var reloadedPilot = await readCtx.Pilots.AsNoTracking().FirstAsync(p => p.Id == prep.Pilot.Id);
                var reloadedAircraft = await readCtx.PilotAircrafts
                    .AsNoTracking()
                    .Include(a => a.AircraftType)
                    .FirstAsync(a => a.Id == prep.Aircraft.Id);
                var reloadedMission = await readCtx.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == prep.Mission.Id);

                var missions = reloadedMission != null ? new List<Mission> { reloadedMission } : new List<Mission>();
                restartSucceeded = recoveryPipeline.Monitor.StartMonitoring(reloadedPilot, reloadedAircraft, missions);
                logLines.Add($"[CTD-REINÍCIO] StartMonitoring={restartSucceeded}, VoosNovos={result.After.Flights.Count}, MissãoExiste={result.After.MissionExists}, MissãoAceita={result.After.MissionIsAccepted}");
            }
            catch (Exception ex)
            {
                exceptionMsg = ex.Message;
                logLines.Add($"[CTD-REINÍCIO] Exceção: {ex}");
            }

            return new CtdRecoveryInfo(
                TriggerOffsetSeconds: triggerOffsetSeconds,
                RestartSucceeded: restartSucceeded,
                RestartAlerts: restartAlerts,
                ExceptionMessage: exceptionMsg,
                MissionStillExists: result.After.MissionExists,
                MissionStillAccepted: result.After.MissionIsAccepted,
                NewFlightsCount: result.After.Flights.Count);
        }

        private static async Task<MutationContext> LoadMutationContextAsync(
            WorkDbContextFactory dbFactory,
            double centerLat,
            double centerLon)
        {
            const double boxDeg = 1.5;
            await using var ctx = await dbFactory.CreateDbContextAsync();
            var airports = await ctx.Airports
                .AsNoTracking()
                .Where(a => a.Latitude >= centerLat - boxDeg && a.Latitude <= centerLat + boxDeg &&
                            a.Longitude >= centerLon - boxDeg && a.Longitude <= centerLon + boxDeg)
                .OrderBy(a => a.ICAO)
                .Select(a => new AirportPoint(a.ICAO, a.Latitude, a.Longitude, a.ElevationFt, a.LongestRunwayFt, a.CsvType))
                .ToListAsync();

            return new MutationContext(airports, ComponentCatalog.LoadDefault().Landing);
        }

        private static List<(DateTime Utc, SimTelemetry Tel)> ExtractTrack(
            FlightTimeline timeline,
            int firstIdx,
            DateTime startUtc,
            SimTelemetry startTel)
        {
            var track = new List<(DateTime Utc, SimTelemetry Tel)>();
            if (IsValidPosition(startTel))
            {
                track.Add((startUtc, startTel));
            }

            for (int i = firstIdx; i < timeline.Events.Count; i++)
            {
                var e = timeline.Events[i];
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (IsValidPosition(tel))
                {
                    track.Add((e.Utc, tel));
                }
            }

            return track;
        }

        private static bool IsValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }

        private static string ReadAppErrorsDelta(string appErrorsPath, long bytesBefore, int maxBytes)
        {
            try
            {
                if (!File.Exists(appErrorsPath)) return string.Empty;

                using var fs = new FileStream(appErrorsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                long length = fs.Length;
                if (length == 0) return string.Empty;

                long offset = length >= bytesBefore ? bytesBefore : 0L;
                long delta = length - offset;
                if (delta <= 0) return string.Empty;

                int toRead = (int)Math.Min(delta, maxBytes);
                fs.Seek(offset, SeekOrigin.Begin);
                byte[] buffer = new byte[toRead];
                int totalRead = 0;
                while (totalRead < toRead)
                {
                    int n = fs.Read(buffer, totalRead, toRead - totalRead);
                    if (n <= 0) break;
                    totalRead += n;
                }

                return totalRead > 0 ? Encoding.UTF8.GetString(buffer, 0, totalRead) : string.Empty;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ReplayRunner] Falha ao ler delta de app-errors.log: {ex.Message}");
                return string.Empty;
            }
        }

        private static void UpdateLastStates(
            TimelineEvent e,
            ref SimTelemetry? lastTel,
            ref SimFuelState? lastFuel,
            ref SimWeightState? lastWeight,
            ref SimIntegrityState? lastIntegrity,
            ref SimFailureState? lastFailure,
            ref SensorFrame? lastFrame)
        {
            if (e.Frame != null)
            {
                lastFrame = e.Frame;
                return;
            }

            if (e.Input == null) return;

            switch (e.Input.Kind)
            {
                case "tel": lastTel = e.Input.As<SimTelemetry>(); break;
                case "fuel": lastFuel = e.Input.As<SimFuelState>(); break;
                case "weight": lastWeight = e.Input.As<SimWeightState>(); break;
                case "integrity": lastIntegrity = e.Input.As<SimIntegrityState>(); break;
                case "failure": lastFailure = e.Input.As<SimFailureState>(); break;
            }
        }

        public static string NormalizeCut(string? cutOption)
        {
            if (string.IsNullOrWhiteSpace(cutOption))
            {
                return "auto";
            }

            string norm = cutOption.Trim().ToLowerInvariant();
            return norm switch
            {
                "auto" or "off" => norm,
                _ => throw new ArgumentException($"Valor inválido para --cut: '{cutOption}'. Use auto ou off.", nameof(cutOption))
            };
        }

        public static DateTime? FindLastTelUtcAtOrBefore(FlightTimeline timeline, DateTime utc)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            DateTime target = utc.Kind switch
            {
                DateTimeKind.Utc => utc,
                DateTimeKind.Local => utc.ToUniversalTime(),
                _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
            };

            for (int i = timeline.Events.Count - 1; i >= 0; i--)
            {
                var e = timeline.Events[i];
                if (e.Utc <= target && e.Input is { Kind: "tel" })
                {
                    return e.Utc;
                }
            }

            return null;
        }

        public static string? ResolveDefaultBlackboxDir(string? dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
            {
                return null;
            }

            string? dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
            return string.IsNullOrWhiteSpace(dir) ? null : Path.Combine(dir, "logs", "flights");
        }

        public static DateTime ResolveStartUtc(string startOption, FlightTimeline timeline)
        {
            if (string.IsNullOrWhiteSpace(startOption) ||
                string.Equals(startOption.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            {
                return timeline.FindAutoStartUtc();
            }

            string normalized = startOption.Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
                !double.IsFinite(seconds) ||
                seconds < 0)
            {
                throw new ArgumentException($"Valor inválido para --start: '{startOption}'. Use 'auto' ou segundos >= 0.");
            }

            return timeline.StartUtc.AddSeconds(seconds);
        }

        public static List<string> ResolveRecPaths(string inputPath, IReadOnlyList<string> explicitRecPaths)
        {
            if (explicitRecPaths.Count > 0)
            {
                foreach (var p in explicitRecPaths)
                {
                    if (!File.Exists(p))
                    {
                        throw new FileNotFoundException($"Arquivo REC não encontrado: {p}", p);
                    }
                }
                return explicitRecPaths.ToList();
            }

            string fullInput = Path.GetFullPath(inputPath);
            string dir = Path.GetDirectoryName(fullInput) ?? ".";
            string fileName = Path.GetFileName(fullInput);

            if (!InputSuffixRegex.IsMatch(fileName))
            {
                return new List<string>();
            }

            string prefix = InputSuffixRegex.Replace(fileName, string.Empty);
            var found = new List<string>();

            string firstCsv = Path.Combine(dir, $"{prefix}.csv");
            if (File.Exists(firstCsv)) found.Add(firstCsv);

            var numbered = new List<(int Index, string Path)>();
            var partRegex = new Regex($"^{Regex.Escape(prefix)}-(\\d+)\\.csv$", RegexOptions.IgnoreCase);
            foreach (var candidate in Directory.EnumerateFiles(dir, $"{prefix}-*.csv"))
            {
                var m = partRegex.Match(Path.GetFileName(candidate));
                if (m.Success && int.TryParse(m.Groups[1].Value, out int n))
                {
                    numbered.Add((n, candidate));
                }
            }

            foreach (var item in numbered.OrderBy(x => x.Index))
            {
                found.Add(item.Path);
            }

            return found;
        }

        public static string ResolveDatabasePath(string? dbOption)
        {
            if (!string.IsNullOrWhiteSpace(dbOption))
            {
                string explicitPath = Path.GetFullPath(dbOption);
                if (!File.Exists(explicitPath))
                {
                    throw new FileNotFoundException($"Banco de dados não encontrado: {explicitPath}", explicitPath);
                }
                return explicitPath;
            }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string slnPath = Path.Combine(dir.FullName, "src", "FlightCareer.slnx");
                if (File.Exists(slnPath))
                {
                    string candidate = Path.Combine(dir.FullName, "src", "FlightCareer.UI", "bin", "Debug", "net10.0-windows", "flightcareer.db");
                    if (File.Exists(candidate)) return candidate;
                    throw new FileNotFoundException(
                        $"Banco padrão não encontrado em '{candidate}'. Informe --db <caminho do flightcareer.db>.",
                        candidate);
                }
                dir = dir.Parent;
            }

            throw new FileNotFoundException("Solução src/FlightCareer.slnx não encontrada para localizar o banco padrão. Informe --db <caminho>.");
        }

        private static string CreateRunDirectory(string? outOption, bool useOutDirDirectly)
        {
            if (useOutDirDirectly && !string.IsNullOrWhiteSpace(outOption))
            {
                string directDir = Path.GetFullPath(outOption);
                Directory.CreateDirectory(directDir);
                return directDir;
            }

            string baseOut = string.IsNullOrWhiteSpace(outOption)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "test-pilot")
                : Path.GetFullPath(outOption);

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string runDir = Path.Combine(baseOut, stamp);
            int suffix = 2;
            while (Directory.Exists(runDir))
            {
                runDir = Path.Combine(baseOut, $"{stamp}-{suffix++}");
            }

            Directory.CreateDirectory(runDir);
            return runDir;
        }

        private static Dictionary<string, DateTime> SnapshotBlackboxes(string flightsLogDir)
        {
            var dict = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(flightsLogDir)) return dict;

            foreach (var file in Directory.EnumerateFiles(flightsLogDir, "*.csv"))
            {
                dict[file] = File.GetLastWriteTimeUtc(file);
            }
            return dict;
        }

        private static string? FindUpdatedBlackbox(string flightsLogDir, Dictionary<string, DateTime> before)
        {
            if (!Directory.Exists(flightsLogDir)) return null;

            return Directory.EnumerateFiles(flightsLogDir, "*.csv")
                .Where(f => !before.TryGetValue(f, out var prev) || File.GetLastWriteTimeUtc(f) > prev)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
    }
}
