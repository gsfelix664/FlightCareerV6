using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Fuzz
{
    public enum FuzzDbMode
    {
        Memory,
        File
    }

    public sealed class FuzzOptions
    {
        public int Runs { get; set; } = 100;
        public int MasterSeed { get; set; } = 1;
        public SeedFlightLibrary? Seeds { get; set; }
        public string? DbPath { get; set; }
        public string? Pilot { get; set; }
        public string? OutDir { get; set; }
        public FuzzDbMode DbMode { get; set; } = FuzzDbMode.Memory;
        public int MaxFailures { get; set; }
        public bool KeepFailedDb { get; set; }
        public string? BlackboxDir { get; set; }
        public Func<ReplayResult, IEnumerable<AuditCheck>>? ExtraChecks { get; set; }
        public CancellationToken CancellationToken { get; set; }
        public Action<string>? ProgressWriter { get; set; }
    }

    public sealed class FuzzRunSummary
    {
        public string OutputDirectory { get; init; } = string.Empty;
        public int CompletedRuns { get; init; }
        public int RequestedRuns { get; init; }
        public int FailedCases { get; init; }
        public bool StoppedByCancel { get; init; }
        public bool StoppedByMaxFailures { get; init; }
        public double TotalWallSeconds { get; init; }
        public long WorkingSetBytes { get; init; }
        public IReadOnlyList<FuzzCaseRecord> Records { get; init; } = Array.Empty<FuzzCaseRecord>();
        public int ExitCode => FailedCases > 0 ? 1 : 0;
    }

    /// <summary>
    /// Executa o lote sequencial de fuzzing sobre clones em memória (ou arquivo), audita invariantes e exporta falhas.
    /// </summary>
    public static class FuzzRunner
    {
        private static readonly JsonSerializerOptions JsonWriteOptions = new()
        {
            WriteIndented = true
        };

        public static async Task<FuzzRunSummary> RunAsync(FuzzOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (options.Runs < 1)
            {
                throw new ArgumentException("O número de iterações (--runs) deve ser >= 1.", nameof(options));
            }
            if (options.MaxFailures < 0)
            {
                throw new ArgumentException("O limite --max-failures deve ser >= 0.", nameof(options));
            }
            if (options.Seeds == null || options.Seeds.Flights.Count == 0)
            {
                throw new ArgumentException("Nenhuma semente de voo informada.", nameof(options));
            }

            string dbPath = ReplayRunner.ResolveDatabasePath(options.DbPath);
            string outDir = CreateOutDirectory(options.OutDir);
            string casesDir = Path.Combine(outDir, "casos");
            Directory.CreateDirectory(casesDir);

            var totalWall = Stopwatch.StartNew();
            var records = new List<FuzzCaseRecord>(options.Runs);
            int failedCases = 0;
            bool stoppedByCancel = false;
            bool stoppedByMaxFailures = false;

            MemoryDatabaseMaster? master = await MemoryDatabaseMaster.LoadAsync(dbPath);
            IReadOnlyList<HangarAircraft> hangarAircraft;
            IReadOnlyList<string> knownModels;
            try
            {
                var factory = master.CreateFactory();
                hangarAircraft = await LoadHangarAircraftAsync(factory, options.Pilot);
                knownModels = await LoadKnownModelsAsync(factory);
                if (options.DbMode == FuzzDbMode.File)
                {
                    master.Dispose();
                    master = null;
                }

                string csvPath = Path.Combine(outDir, "fuzz.csv");
                await using var csvWriter = new StreamWriter(csvPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                await csvWriter.WriteLineAsync(FuzzReportWriter.CsvHeader);
                await csvWriter.FlushAsync();

                string? blackboxDir = !string.IsNullOrWhiteSpace(options.BlackboxDir)
                    ? Path.GetFullPath(options.BlackboxDir)
                    : ReplayRunner.ResolveDefaultBlackboxDir(dbPath);

                var resolvedSeeds = options.Seeds.Flights
                    .Select(s =>
                    {
                        string? title = s.AircraftTitle ?? SeedFlightLibrary.ExtractFirstTelTitle(s.Timeline);
                        string? model = s.AircraftModel ?? SeedFlightLibrary.ResolveModelFromTitle(title, knownModels);
                        string expect = s.Expect;
                        if (string.IsNullOrWhiteSpace(expect) || string.Equals(expect, "auto", StringComparison.OrdinalIgnoreCase))
                        {
                            DateTime startUtc = ReplayRunner.ResolveStartUtc(s.Start, s.Timeline);
                            DateTime sliceFrom = ReplayRunner.FindLastTelUtcAtOrBefore(s.Timeline, startUtc) ?? s.Timeline.StartUtc;
                            DateTime sliceTo = s.Timeline.FindLegEndUtc(startUtc) ?? s.Timeline.Events[^1].Utc;
                            var (expOutcome, _) = OriginalBlackbox.ResolveExpectedOutcome("auto", blackboxDir, sliceFrom, sliceTo, TimeZoneInfo.Local);
                            expect = OriginalBlackbox.FormatOutcome(expOutcome);
                        }

                        bool isChainable = ReplayRunner.TryResolveChainWindows(s.Timeline, s.Start, out var cw, out _);
                        string? chainExpect = s.ChainExpect;
                        if (isChainable && cw != null &&
                            (string.IsNullOrWhiteSpace(chainExpect) || string.Equals(chainExpect, "auto", StringComparison.OrdinalIgnoreCase)))
                        {
                            var (expChainOutcome, _) = OriginalBlackbox.ResolveExpectedOutcome("auto", blackboxDir, cw.Leg2SliceFromUtc, cw.End2Utc, TimeZoneInfo.Local);
                            chainExpect = OriginalBlackbox.FormatOutcome(expChainOutcome);
                        }

                        return s with
                        {
                            AircraftTitle = title,
                            AircraftModel = model,
                            Expect = expect,
                            IsChainable = isChainable,
                            ChainExpect = chainExpect
                        };
                    })
                    .ToList();

                for (int i = 0; i < options.Runs; i++)
                {
                    if (options.CancellationToken.IsCancellationRequested)
                    {
                        stoppedByCancel = true;
                        break;
                    }

                    var fuzzCase = FuzzCaseSampler.Sample(options.MasterSeed, i, resolvedSeeds, hangarAircraft);
                    string caseStart = string.IsNullOrWhiteSpace(fuzzCase.Inicio) ? "auto" : fuzzCase.Inicio;
                    var seedFlight = resolvedSeeds.First(s =>
                        string.Equals(s.InputPath, fuzzCase.ArquivoVoo, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(s.Start, caseStart, StringComparison.OrdinalIgnoreCase));

                    string caseFolderName = $"{i:D4}-{fuzzCase.SementeCaso}";
                    string caseDir = Path.Combine(casesDir, caseFolderName);
                    string caseRelativeDir = Path.Combine("casos", caseFolderName).Replace('\\', '/');
                    string command = BuildReproCommand(fuzzCase, dbPath, options.Pilot);

                    var iterWall = Stopwatch.StartNew();
                    MemoryDatabaseLease? lease = null;
                    ReplayResult? result = null;
                    IReadOnlyList<AuditCheck> checks = Array.Empty<AuditCheck>();
                    Exception? caughtEx = null;

                    try
                    {
                        if (options.DbMode == FuzzDbMode.Memory)
                        {
                            lease = master!.Clone();
                        }

                        int legs = fuzzCase.Pernas >= 2 ? 2 : 1;
                        var replayOpts = new ReplayOptions
                        {
                            InputPath = fuzzCase.ArquivoVoo,
                            DbPath = options.DbMode == FuzzDbMode.File ? dbPath : null,
                            WorkDbConnectionString = lease?.ConnectionString,
                            Pilot = options.Pilot,
                            Aircraft = fuzzCase.Aviao,
                            MissionPick = fuzzCase.EscolhaMissao,
                            Start = caseStart,
                            Expect = string.IsNullOrWhiteSpace(fuzzCase.Desfecho) ? "auto" : fuzzCase.Desfecho,
                            BlackboxDir = blackboxDir,
                            Seed = fuzzCase.SementeCaso,
                            OutDir = caseDir,
                            UseOutDirDirectly = true,
                            KeepDb = options.DbMode == FuzzDbMode.File && options.KeepFailedDb,
                            Mutations = string.IsNullOrWhiteSpace(fuzzCase.Mutacoes) ? null : fuzzCase.Mutacoes,
                            Chaos = string.IsNullOrWhiteSpace(fuzzCase.Caos) ? null : fuzzCase.Caos,
                            State = string.IsNullOrWhiteSpace(fuzzCase.Estado) ? null : fuzzCase.Estado,
                            Legs = legs,
                            Refuel = "truck"
                        };

                        result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(replayOpts, seedFlight.Timeline));
                        bool isChainResult = result.Chain != null;
                        var combined = (isChainResult ? FlightAuditor.AuditChain(result) : FlightAuditor.Audit(result)).ToList();
                        if (options.ExtraChecks != null)
                        {
                            combined.AddRange(options.ExtraChecks(result));
                        }
                        checks = isChainResult ? combined : ApplyFuzzPolicy(combined);
                    }
                    catch (Exception ex)
                    {
                        caughtEx = ex;
                    }
                    finally
                    {
                        iterWall.Stop();
                    }

                    bool hasFailureCheck = result?.Chain != null
                        ? checks.Any(c => c.Status == AuditStatus.Falha)
                        : checks.Any(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha);
                    bool isFailure = caughtEx != null || hasFailureCheck;

                    try
                    {
                        if (isFailure)
                        {
                            failedCases++;
                            Directory.CreateDirectory(caseDir);

                            if (result != null)
                            {
                                ReportWriter.Write(caseDir, fuzzCase.Voo, result, checks);
                                if (result.EffectiveTimeline != null)
                                {
                                    TimelineExporter.Export(Path.Combine(caseDir, "voo-efetivo-input.jsonl.gz"), result.EffectiveTimeline);
                                }
                                MoveBlackboxToCaseDir(result.BlackboxPath, caseDir);
                                MoveBlackboxToCaseDir(result.NextLeg?.BlackboxPath, caseDir);
                            }

                            if (options.KeepFailedDb && lease != null)
                            {
                                lease.SaveTo(Path.Combine(caseDir, "flightcareer.db"));
                            }

                            await ExportCaseJsonAsync(
                                Path.Combine(caseDir, "caso.json"),
                                fuzzCase,
                                dbPath,
                                options.Pilot,
                                command,
                                result,
                                checks,
                                caughtEx);
                        }
                        else
                        {
                            DeleteFileSafe(result?.BlackboxPath);
                            DeleteFileSafe(result?.NextLeg?.BlackboxPath);
                            DeleteDirectorySafe(caseDir);
                        }
                    }
                    finally
                    {
                        lease?.Dispose();
                    }

                    var record = BuildCaseRecord(
                        fuzzCase,
                        result,
                        checks,
                        caughtEx,
                        isFailure,
                        iterWall.Elapsed.TotalSeconds,
                        caseRelativeDir,
                        command);
                    records.Add(record);

                    await csvWriter.WriteLineAsync(FuzzReportWriter.FormatCsvLine(record));
                    await csvWriter.FlushAsync();

                    string progress = string.Create(
                        CultureInfo.InvariantCulture,
                        $"[{i + 1}/{options.Runs}] seed={fuzzCase.SementeCaso} {fuzzCase.Voo} {record.OutcomeLabel} {record.OkCount}/{record.WarnCount}/{record.FailCount} {record.WallSeconds:F2}s");
                    (options.ProgressWriter ?? Console.WriteLine)(progress);
                    if (options.ProgressWriter == null)
                    {
                        Console.Out.Flush();
                    }

                    if (options.MaxFailures > 0 && failedCases >= options.MaxFailures)
                    {
                        stoppedByMaxFailures = true;
                        break;
                    }
                }
            }
            finally
            {
                master?.Dispose();
            }

            totalWall.Stop();
            long workingSet = Process.GetCurrentProcess().WorkingSet64;

            var summaryContext = new FuzzSummaryContext(
                RequestedRuns: options.Runs,
                CompletedRuns: records.Count,
                FailedCases: failedCases,
                StoppedByCancel: stoppedByCancel,
                StoppedByMaxFailures: stoppedByMaxFailures,
                MasterSeed: options.MasterSeed,
                SeedNames: options.Seeds.Flights.Select(f => f.Name).ToList(),
                DbPath: dbPath,
                DbMode: options.DbMode,
                TotalWallSeconds: totalWall.Elapsed.TotalSeconds,
                WorkingSetBytes: workingSet,
                Records: records);

            FuzzReportWriter.WriteSummary(Path.Combine(outDir, "resumo.md"), summaryContext);

            return new FuzzRunSummary
            {
                OutputDirectory = outDir,
                CompletedRuns = records.Count,
                RequestedRuns = options.Runs,
                FailedCases = failedCases,
                StoppedByCancel = stoppedByCancel,
                StoppedByMaxFailures = stoppedByMaxFailures,
                TotalWallSeconds = totalWall.Elapsed.TotalSeconds,
                WorkingSetBytes = workingSet,
                Records = records
            };
        }

        public static async Task<(FuzzExportedCase Exported, ReplayResult Result, IReadOnlyList<AuditCheck> Checks)> ReproduceAsync(
            string casoJsonPath,
            string? overrideDbPath = null,
            string? overridePilot = null,
            string? overrideOutDir = null,
            bool keepDb = false,
            FlightTimeline? timeline = null)
        {
            if (string.IsNullOrWhiteSpace(casoJsonPath) || !File.Exists(casoJsonPath))
            {
                throw new FileNotFoundException($"Arquivo caso.json não encontrado: {casoJsonPath}", casoJsonPath);
            }

            string json = await File.ReadAllTextAsync(casoJsonPath, Encoding.UTF8);
            var exported = JsonSerializer.Deserialize<FuzzExportedCase>(json)
                ?? throw new InvalidOperationException($"Não foi possível desserializar '{casoJsonPath}'.");

            var c = exported.Caso;
            var opts = new ReplayOptions
            {
                InputPath = c.ArquivoVoo,
                DbPath = !string.IsNullOrWhiteSpace(overrideDbPath) ? overrideDbPath : exported.Db,
                Pilot = !string.IsNullOrWhiteSpace(overridePilot) ? overridePilot : exported.Pilot,
                Aircraft = c.Aviao,
                MissionPick = string.IsNullOrWhiteSpace(c.EscolhaMissao) ? "melhor" : c.EscolhaMissao,
                Start = string.IsNullOrWhiteSpace(c.Inicio) ? "auto" : c.Inicio,
                Expect = string.IsNullOrWhiteSpace(c.Desfecho) ? "auto" : c.Desfecho,
                Seed = c.SementeCaso,
                OutDir = overrideOutDir,
                KeepDb = keepDb,
                Mutations = string.IsNullOrWhiteSpace(c.Mutacoes) ? null : c.Mutacoes,
                Chaos = string.IsNullOrWhiteSpace(c.Caos) ? null : c.Caos,
                State = string.IsNullOrWhiteSpace(c.Estado) ? null : c.Estado,
                Legs = c.Pernas >= 2 ? 2 : 1,
                Refuel = "truck"
            };

            ReplayResult result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(opts, timeline));
            var checks = result.Chain != null
                ? FlightAuditor.AuditChain(result)
                : ApplyFuzzPolicy(FlightAuditor.Audit(result));
            string flightName = !string.IsNullOrWhiteSpace(c.Voo) ? c.Voo : Path.GetFileNameWithoutExtension(c.ArquivoVoo);
            ReportWriter.Write(result.RunDirectory, flightName, result, checks);

            return (exported, result, checks);
        }

        public static IReadOnlyList<AuditCheck> ApplyFuzzPolicy(IReadOnlyList<AuditCheck> checks)
        {
            var adjusted = new List<AuditCheck>(checks.Count);
            foreach (var c in checks)
            {
                if (c.Class == AuditClass.Esperado && c.Status == AuditStatus.Falha)
                {
                    string detail = string.IsNullOrWhiteSpace(c.Detail)
                        ? "alterado pelo cenário (fuzz)"
                        : c.Detail.StartsWith("alterado pelo cenário", StringComparison.OrdinalIgnoreCase)
                            ? c.Detail
                            : $"alterado pelo cenário ({c.Detail})";
                    adjusted.Add(c with { Status = AuditStatus.Aviso, Detail = detail });
                }
                else
                {
                    adjusted.Add(c);
                }
            }
            return adjusted;
        }

        public static string ClassifyOutcome(ReplayResult? r, Exception? ex)
        {
            if (ex != null) return "EXCECAO";
            if (r == null) return "NAO_TERMINOU";
            if (r.Chain != null && r.NextLeg != null && r.Started && r.Finished && !r.TotalLoss && !r.Cancelled)
            {
                r = r.NextLeg;
            }
            if (!r.Started) return "BLOQUEADO";
            if (r.CtdRecovery != null) return "CTD";
            if (r.TotalLoss) return "PERDA_TOTAL";
            if (r.Cancelled) return "CANCELADO";
            if (r.Alerts.Any(a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase))) return "INVALIDADO";
            if (r.Finished && r.Outcome != null)
            {
                return r.Outcome.Success ? "ENTREGUE" : "NAO_ENTREGUE";
            }
            return "NAO_TERMINOU";
        }

        public static string BuildReproCommand(FuzzCase c, string? dbPath, string? pilot)
        {
            ArgumentNullException.ThrowIfNull(c);

            var parts = new List<string>
            {
                "dotnet run --project src/FlightCareer.TestPilot -- replay",
                QuoteArg(c.ArquivoVoo),
                $"--seed {c.SementeCaso.ToString(CultureInfo.InvariantCulture)}"
            };

            if (!string.IsNullOrWhiteSpace(c.Aviao))
            {
                parts.Add($"--aircraft {QuoteArg(c.Aviao)}");
            }

            parts.Add($"--mission-pick {c.EscolhaMissao}");

            if (!string.IsNullOrWhiteSpace(c.Inicio) && !string.Equals(c.Inicio, "auto", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add($"--start {c.Inicio}");
            }
            if (!string.IsNullOrWhiteSpace(c.Desfecho) && !string.Equals(c.Desfecho, "auto", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add($"--expect {c.Desfecho}");
            }
            if (c.Pernas > 1)
            {
                parts.Add($"--legs {c.Pernas.ToString(CultureInfo.InvariantCulture)}");
            }

            if (!string.IsNullOrWhiteSpace(c.Mutacoes))
            {
                parts.Add($"--mutate {QuoteArg(c.Mutacoes)}");
            }
            if (!string.IsNullOrWhiteSpace(c.Caos))
            {
                parts.Add($"--chaos {QuoteArg(c.Caos)}");
            }
            if (!string.IsNullOrWhiteSpace(c.Estado))
            {
                parts.Add($"--state {QuoteArg(c.Estado)}");
            }
            if (!string.IsNullOrWhiteSpace(dbPath))
            {
                parts.Add($"--db {QuoteArg(dbPath)}");
            }
            if (!string.IsNullOrWhiteSpace(pilot))
            {
                parts.Add($"--pilot {QuoteArg(pilot)}");
            }

            return string.Join(" ", parts);
        }

        public static string[] SplitCommandLine(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return Array.Empty<string>();
            }

            var args = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < command.Length; i++)
            {
                char ch = command[i];
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }

                if (char.IsWhiteSpace(ch) && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        args.Add(current.ToString());
                        current.Clear();
                    }
                    continue;
                }

                current.Append(ch);
            }

            if (current.Length > 0)
            {
                args.Add(current.ToString());
            }

            return args.ToArray();
        }

        private static string QuoteArg(string value)
        {
            return $"\"{value.Replace("\"", "\\\"")}\"";
        }

        private static async Task<IReadOnlyList<HangarAircraft>> LoadHangarAircraftAsync(WorkDbContextFactory factory, string? pilotOption)
        {
            await using var ctx = await factory.CreateDbContextAsync();
            var pilot = await FlightPreparation.ResolvePilotAsync(ctx, pilotOption);
            return await ctx.PilotAircrafts
                .AsNoTracking()
                .Include(a => a.AircraftType)
                .Where(a => a.PilotId == pilot.Id)
                .OrderBy(a => a.Prefix)
                .Select(a => new HangarAircraft(a.Prefix, a.AircraftType != null ? a.AircraftType.Model : string.Empty))
                .ToListAsync();
        }

        private static async Task<IReadOnlyList<string>> LoadKnownModelsAsync(WorkDbContextFactory factory)
        {
            await using var ctx = await factory.CreateDbContextAsync();
            return await ctx.AircraftTypes
                .AsNoTracking()
                .OrderBy(t => t.Model)
                .Select(t => t.Model)
                .ToListAsync();
        }

        private static string CreateOutDirectory(string? outOption)
        {
            if (!string.IsNullOrWhiteSpace(outOption))
            {
                string explicitDir = Path.GetFullPath(outOption);
                Directory.CreateDirectory(explicitDir);
                return explicitDir;
            }

            string baseOut = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "test-pilot");
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string runDir = Path.Combine(baseOut, $"fuzz-{stamp}");
            int suffix = 2;
            while (Directory.Exists(runDir))
            {
                runDir = Path.Combine(baseOut, $"fuzz-{stamp}-{suffix++}");
            }

            Directory.CreateDirectory(runDir);
            return runDir;
        }

        private static FuzzCaseRecord BuildCaseRecord(
            FuzzCase c,
            ReplayResult? r,
            IReadOnlyList<AuditCheck> checks,
            Exception? ex,
            bool isFailure,
            double wallSeconds,
            string caseRelativeDir,
            string command)
        {
            string aircraftUsed = r?.Prepared?.AircraftPrefix ?? c.Aviao ?? "(auto)";
            string missionLabel = r?.Prepared != null
                ? r.Chain != null
                    ? $"[{(string.IsNullOrWhiteSpace(r.Prepared.MissionSubId) ? "-" : r.Prepared.MissionSubId)}] {r.Prepared.OriginIcao}->{r.Chain.IntermediateIcao}->{r.Chain.FinalIcao}"
                    : $"[{(string.IsNullOrWhiteSpace(r.Prepared.MissionSubId) ? "-" : r.Prepared.MissionSubId)}] {r.Prepared.OriginIcao}->{r.Prepared.ExpectedDestinationIcao}"
                : string.Empty;
            string activeMutations = r != null && r.ActiveMutations.Count > 0
                ? string.Join("; ", r.ActiveMutations)
                : string.Empty;
            string routeDescriptions = r != null && r.ActiveMutations.Count > 0
                ? string.Join("; ", r.ActiveMutations.Where(IsRouteDescription))
                : string.Empty;

            var broken = (r?.Chain != null
                    ? checks.Where(chk => chk.Status == AuditStatus.Falha)
                    : checks.Where(chk => chk.Class == AuditClass.Invariante && chk.Status == AuditStatus.Falha))
                .Select(chk => chk.Id)
                .ToList();

            string? exFirstLine = ex == null
                ? null
                : ex.Message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ex.Message;

            double virtualSeconds = (r?.VirtualFlightSeconds ?? 0.0) + (r?.NextLeg?.VirtualFlightSeconds ?? 0.0);

            return new FuzzCaseRecord(
                Case: c,
                AircraftUsed: aircraftUsed,
                MissionLabel: missionLabel,
                ActiveMutations: activeMutations,
                OutcomeLabel: ClassifyOutcome(r, ex),
                OkCount: checks.Count(chk => chk.Status == AuditStatus.Ok),
                WarnCount: checks.Count(chk => chk.Status == AuditStatus.Aviso),
                FailCount: checks.Count(chk => chk.Status == AuditStatus.Falha),
                BrokenInvariantIds: broken,
                AllChecks: checks,
                DeltaMainTires: ComputePartHealthDelta(r, "tires.main"),
                DeltaNoseTire: ComputePartHealthDelta(r, "tires.nose"),
                DeltaBrakes: ComputePartHealthDelta(r, "brakes.pads_discs"),
                DeltaNoseSteering: ComputePartHealthDelta(r, "gear.nosewheel_steering"),
                VirtualMinutes: virtualSeconds / 60.0,
                WallSeconds: wallSeconds,
                IsFailure: isFailure,
                CaseRelativeDir: caseRelativeDir,
                Command: command,
                ExceptionType: ex?.GetType().Name,
                ExceptionFirstLine: exFirstLine,
                RouteDescriptions: routeDescriptions);
        }

        private static bool IsRouteDescription(string description)
        {
            return description.StartsWith("divert=", StringComparison.OrdinalIgnoreCase) ||
                   description.StartsWith("offfield", StringComparison.OrdinalIgnoreCase) ||
                   description.StartsWith("stopgo=", StringComparison.OrdinalIgnoreCase) ||
                   description.StartsWith("groundfuel=", StringComparison.OrdinalIgnoreCase);
        }

        private static double? ComputePartHealthDelta(ReplayResult? r, string partId)
        {
            var afterSnap = r?.Chain?.ChainAfter ?? r?.NextLeg?.After ?? r?.After;
            if (r?.Before == null || afterSnap == null)
            {
                return null;
            }

            double sum = 0.0;
            bool found = false;
            foreach (var (id, beforePart) in r.Before.Parts)
            {
                if (!string.Equals(beforePart.PartId, partId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (afterSnap.Parts.TryGetValue(id, out var afterPart))
                {
                    sum += beforePart.Health - afterPart.Health;
                    found = true;
                }
            }

            return found ? sum : null;
        }

        private static async Task ExportCaseJsonAsync(
            string path,
            FuzzCase c,
            string dbPath,
            string? pilot,
            string command,
            ReplayResult? r,
            IReadOnlyList<AuditCheck> checks,
            Exception? ex)
        {
            FuzzExportedResult? exportedResult = r == null
                ? null
                : new FuzzExportedResult(
                    Rotulo: ClassifyOutcome(r, ex),
                    Started: r.Started,
                    Finished: r.Finished,
                    Cancelled: r.Cancelled,
                    TotalLoss: r.TotalLoss,
                    Outcome: r.Outcome == null
                        ? null
                        : new FuzzExportedOutcome(r.Outcome.Success, r.Outcome.Revenue, r.Outcome.XP, r.Outcome.Message ?? string.Empty),
                    Missao: r.Prepared?.MissionTitle,
                    MissaoSubId: r.Prepared?.MissionSubId,
                    AviaoUsado: r.Prepared?.AircraftPrefix,
                    MinutosVirtuais: Math.Round(r.VirtualFlightSeconds / 60.0, 3));

            var exportedChecks = checks
                .Select(chk => new FuzzExportedCheck(
                    Id: chk.Id,
                    Status: chk.Status.ToString().ToUpperInvariant(),
                    Classe: chk.Class.ToString(),
                    Esperado: chk.Expected,
                    Observado: chk.Observed,
                    Detalhe: chk.Detail))
                .ToList();

            FuzzExportedException? exportedEx = ex == null
                ? null
                : new FuzzExportedException(ex.GetType().FullName ?? ex.GetType().Name, ex.Message, ex.ToString());

            var payload = new FuzzExportedCase(
                Caso: c,
                Db: dbPath,
                Pilot: pilot,
                Comando: command,
                Resultado: exportedResult,
                Checks: exportedChecks,
                Excecao: exportedEx);

            string json = JsonSerializer.Serialize(payload, JsonWriteOptions);
            await File.WriteAllTextAsync(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void MoveBlackboxToCaseDir(string? blackboxPath, string caseDir)
        {
            if (string.IsNullOrWhiteSpace(blackboxPath) || !File.Exists(blackboxPath))
            {
                return;
            }

            try
            {
                string dest = Path.Combine(caseDir, Path.GetFileName(blackboxPath));
                File.Move(blackboxPath, dest, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FuzzRunner] Falha ao mover blackbox '{blackboxPath}': {ex.Message}");
            }
        }

        private static void DeleteFileSafe(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FuzzRunner] Falha ao apagar arquivo '{path}': {ex.Message}");
            }
        }

        private static void DeleteDirectorySafe(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FuzzRunner] Falha ao apagar pasta '{dir}': {ex.Message}");
            }
        }
    }
}
