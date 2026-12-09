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

        public static async Task<ReplayResult> RunAsync(ReplayOptions options, FlightTimeline? timeline = null)
        {
            ArgumentNullException.ThrowIfNull(options);

            var wall = Stopwatch.StartNew();
            var result = new ReplayResult
            {
                Seed = options.Seed
            };
            var logLines = new List<string>();

            var parsedMutations = MutationSpec.Parse(options.Mutations);
            var parsedChaos = ChaosSpec.Parse(options.Chaos);
            StateSpec.Parse(options.State);
            FlightPreparation.NormalizeMissionPick(options.MissionPick);
            string cutMode = NormalizeCut(options.Cut);
            string expectMode = OriginalBlackbox.NormalizeExpect(options.Expect);

            string runDir = CreateRunDirectory(options.OutDir, options.UseOutDirDirectly);
            result.RunDirectory = runDir;

            string flightsLogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "flights");
            var beforeBlackboxes = SnapshotBlackboxes(flightsLogDir);

            string appErrorsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-errors.log");
            result.AppErrorsBytesBefore = File.Exists(appErrorsPath) ? new FileInfo(appErrorsPath).Length : 0L;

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

                    string cutDetail = legEndUtc.HasValue ? $"corte do motor em {legEndUtc.Value:O}" : "sem corte";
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
