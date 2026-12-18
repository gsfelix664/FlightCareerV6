using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Fuzz;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.Mutations;
using FlightCareer.TestPilot.Scenarios.State;

namespace FlightCareer.TestPilot
{
    public sealed class FuzzCliOptions
    {
        public int Runs { get; set; } = 100;
        public int Seed { get; set; } = 1;
        public List<string> FlightPaths { get; } = new();
        public string? DbPath { get; set; }
        public string? Pilot { get; set; }
        public string? OutDir { get; set; }
        public FuzzDbMode DbMode { get; set; } = FuzzDbMode.Memory;
        public int MaxFailures { get; set; }
        public bool KeepFailedDb { get; set; }
        public string? ReproPath { get; set; }
        public bool KeepDb { get; set; }
        public string? BlackboxDir { get; set; }
    }

    public static class Program
    {
        private static readonly Regex InputSuffixRegex = new(@"-input\.jsonl(\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
            {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            if (string.Equals(args[0], "replay", StringComparison.OrdinalIgnoreCase))
            {
                return RunReplayCommand(args.Skip(1).ToArray());
            }

            if (string.Equals(args[0], "fuzz", StringComparison.OrdinalIgnoreCase))
            {
                return RunFuzzCommand(args.Skip(1).ToArray());
            }

            Console.Error.WriteLine($"Comando desconhecido: '{args[0]}'.");
            PrintUsage();
            return 2;
        }

        private static int RunReplayCommand(string[] args)
        {
            if (!TryParseReplayArgs(args, out var options, out var parseError))
            {
                Console.Error.WriteLine($"Erro nos argumentos: {parseError}");
                PrintUsage();
                return 2;
            }

            try
            {
                ReplayResult result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(options));
                string flightName = ResolveFlightName(options.InputPath);
                var checks = result.Chain != null ? FlightAuditor.AuditChain(result) : FlightAuditor.Audit(result);
                ReportWriter.Write(result.RunDirectory, flightName, result, checks);
                PrintResult(result, checks);

                return checks.Any(c => c.Status == AuditStatus.Falha) ? 1 : 0;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or ArgumentException)
            {
                Console.Error.WriteLine($"Erro: {ex.Message}");
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Falha na execução do piloto de teste: {ex.Message}");
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static int RunFuzzCommand(string[] args)
        {
            if (!TryParseFuzzArgs(args, out var cli, out var parseError))
            {
                Console.Error.WriteLine($"Erro nos argumentos: {parseError}");
                PrintUsage();
                return 2;
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(cli.ReproPath))
                {
                    var (_, result, checks) = FuzzRunner.ReproduceAsync(
                        cli.ReproPath,
                        overrideDbPath: cli.DbPath,
                        overridePilot: cli.Pilot,
                        overrideOutDir: cli.OutDir,
                        keepDb: cli.KeepDb)
                        .GetAwaiter()
                        .GetResult();

                    PrintResult(result, checks);
                    return checks.Any(c => c.Status == AuditStatus.Falha) ? 1 : 0;
                }

                var paths = cli.FlightPaths.Count > 0
                    ? cli.FlightPaths
                    : new List<string> { SeedFlightLibrary.DefaultSensorLogsDirectory };

                var library = SeedFlightLibrary.LoadAsync(paths).GetAwaiter().GetResult();

                using var cts = new CancellationTokenSource();
                ConsoleCancelEventHandler cancelHandler = (_, e) =>
                {
                    e.Cancel = true;
                    cts.Cancel();
                    Console.WriteLine("Interrupção solicitada (Ctrl+C): finalizando iteração atual e gravando resumo...");
                };
                Console.CancelKeyPress += cancelHandler;

                FuzzRunSummary summary;
                try
                {
                    summary = FuzzRunner.RunAsync(new FuzzOptions
                    {
                        Runs = cli.Runs,
                        MasterSeed = cli.Seed,
                        Seeds = library,
                        DbPath = cli.DbPath,
                        Pilot = cli.Pilot,
                        OutDir = cli.OutDir,
                        DbMode = cli.DbMode,
                        MaxFailures = cli.MaxFailures,
                        KeepFailedDb = cli.KeepFailedDb,
                        BlackboxDir = cli.BlackboxDir,
                        CancellationToken = cts.Token
                    }).GetAwaiter().GetResult();
                }
                finally
                {
                    Console.CancelKeyPress -= cancelHandler;
                }

                double wsMb = summary.WorkingSetBytes / (1024.0 * 1024.0);
                Console.WriteLine("=== Piloto de Teste (fuzz) ===");
                Console.WriteLine($"Iterações      : {summary.CompletedRuns}/{summary.RequestedRuns} (falhas: {summary.FailedCases})");
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Tempo total    : {summary.TotalWallSeconds:F2} s"));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"WorkingSet64   : {wsMb:F1} MB ({summary.WorkingSetBytes} bytes)"));
                Console.WriteLine($"Pasta saída    : {summary.OutputDirectory}");

                return summary.ExitCode;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or ArgumentException)
            {
                Console.Error.WriteLine($"Erro: {ex.Message}");
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Falha no lote fuzz: {ex.Message}");
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static string ResolveFlightName(string inputPath)
        {
            string fileName = Path.GetFileName(inputPath);
            if (InputSuffixRegex.IsMatch(fileName))
            {
                return InputSuffixRegex.Replace(fileName, string.Empty);
            }
            return Path.GetFileNameWithoutExtension(fileName);
        }

        public static bool TryParseReplayArgs(string[] args, out ReplayOptions options, out string error)
        {
            options = new ReplayOptions();
            error = string.Empty;
            bool refuelExplicit = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--rec":
                        if (!TryReadValue(args, ref i, "--rec", out var rec, out error)) return false;
                        options.RecPaths.Add(rec);
                        break;
                    case "--db":
                        if (!TryReadValue(args, ref i, "--db", out var db, out error)) return false;
                        options.DbPath = db;
                        break;
                    case "--pilot":
                        if (!TryReadValue(args, ref i, "--pilot", out var pilot, out error)) return false;
                        options.Pilot = pilot;
                        break;
                    case "--aircraft":
                        if (!TryReadValue(args, ref i, "--aircraft", out var ac, out error)) return false;
                        options.Aircraft = ac;
                        break;
                    case "--mission":
                        if (!TryReadValue(args, ref i, "--mission", out var mission, out error)) return false;
                        options.Mission = mission;
                        break;
                    case "--mission-pick":
                        if (!TryReadValue(args, ref i, "--mission-pick", out var pick, out error)) return false;
                        options.MissionPick = pick;
                        break;
                    case "--start":
                        if (!TryReadValue(args, ref i, "--start", out var start, out error)) return false;
                        options.Start = start;
                        break;
                    case "--cut":
                        if (!TryReadValue(args, ref i, "--cut", out var cut, out error)) return false;
                        options.Cut = cut;
                        break;
                    case "--expect":
                        if (!TryReadValue(args, ref i, "--expect", out var expect, out error)) return false;
                        options.Expect = expect;
                        break;
                    case "--blackbox-dir":
                        if (!TryReadValue(args, ref i, "--blackbox-dir", out var bbDir, out error)) return false;
                        options.BlackboxDir = bbDir;
                        break;
                    case "--seed":
                        if (!TryReadValue(args, ref i, "--seed", out var seedRaw, out error)) return false;
                        if (!int.TryParse(seedRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
                        {
                            error = $"Semente inválida: '{seedRaw}'.";
                            return false;
                        }
                        options.Seed = seed;
                        break;
                    case "--out":
                        if (!TryReadValue(args, ref i, "--out", out var outDir, out error)) return false;
                        options.OutDir = outDir;
                        break;
                    case "--keep-db":
                        options.KeepDb = true;
                        break;
                    case "--mutate":
                        if (!TryReadValue(args, ref i, "--mutate", out var mut, out error)) return false;
                        options.Mutations = string.IsNullOrWhiteSpace(options.Mutations) ? mut : $"{options.Mutations};{mut}";
                        break;
                    case "--chaos":
                        if (!TryReadValue(args, ref i, "--chaos", out var chaos, out error)) return false;
                        options.Chaos = string.IsNullOrWhiteSpace(options.Chaos) ? chaos : $"{options.Chaos};{chaos}";
                        break;
                    case "--state":
                        if (!TryReadValue(args, ref i, "--state", out var state, out error)) return false;
                        options.State = string.IsNullOrWhiteSpace(options.State) ? state : $"{options.State};{state}";
                        break;
                    case "--legs":
                        if (!TryReadValue(args, ref i, "--legs", out var legsRaw, out error)) return false;
                        if (!int.TryParse(legsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int legs) || legs is not (1 or 2))
                        {
                            error = $"Valor inválido para --legs: '{legsRaw}'. Use 1 ou 2.";
                            return false;
                        }
                        options.Legs = legs;
                        break;
                    case "--refuel":
                        if (!TryReadValue(args, ref i, "--refuel", out var refuel, out error)) return false;
                        options.Refuel = refuel;
                        refuelExplicit = true;
                        break;
                    case "-h":
                    case "--help":
                        error = "Ajuda solicitada.";
                        return false;
                    default:
                        if (arg.StartsWith("-", StringComparison.Ordinal))
                        {
                            error = $"Opção desconhecida: '{arg}'.";
                            return false;
                        }
                        if (!string.IsNullOrEmpty(options.InputPath))
                        {
                            error = $"Argumento posicional inesperado: '{arg}'.";
                            return false;
                        }
                        options.InputPath = arg;
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(options.InputPath))
            {
                error = "Informe o caminho do arquivo <input.jsonl.gz>.";
                return false;
            }

            if (refuelExplicit && options.Legs != 2)
            {
                error = "--refuel só vale com --legs 2.";
                return false;
            }

            try
            {
                MutationSpec.Parse(options.Mutations);
                ChaosSpec.Parse(options.Chaos);
                StateSpec.Parse(options.State);
                options.MissionPick = FlightPreparation.NormalizeMissionPick(options.MissionPick);
                options.Cut = ReplayRunner.NormalizeCut(options.Cut);
                options.Expect = OriginalBlackbox.NormalizeExpect(options.Expect);
                options.Refuel = ReplayRunner.NormalizeRefuel(options.Refuel);
                ReplayRunner.ValidateOptions(options);
            }
            catch (ArgumentException ex)
            {
                error = ex.Message;
                return false;
            }

            return true;
        }

        public static bool TryParseFuzzArgs(string[] args, out FuzzCliOptions options, out string error)
        {
            options = new FuzzCliOptions();
            error = string.Empty;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--runs":
                        if (!TryReadValue(args, ref i, "--runs", out var runsRaw, out error)) return false;
                        if (!int.TryParse(runsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int runs) || runs < 1)
                        {
                            error = $"Valor inválido para --runs: '{runsRaw}'. Use inteiro >= 1.";
                            return false;
                        }
                        options.Runs = runs;
                        break;
                    case "--seed":
                        if (!TryReadValue(args, ref i, "--seed", out var seedRaw, out error)) return false;
                        if (!int.TryParse(seedRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
                        {
                            error = $"Semente inválida: '{seedRaw}'.";
                            return false;
                        }
                        options.Seed = seed;
                        break;
                    case "--flights":
                        if (!TryReadValue(args, ref i, "--flights", out var flightPath, out error)) return false;
                        options.FlightPaths.Add(flightPath);
                        break;
                    case "--db":
                        if (!TryReadValue(args, ref i, "--db", out var db, out error)) return false;
                        options.DbPath = db;
                        break;
                    case "--pilot":
                        if (!TryReadValue(args, ref i, "--pilot", out var pilot, out error)) return false;
                        options.Pilot = pilot;
                        break;
                    case "--out":
                        if (!TryReadValue(args, ref i, "--out", out var outDir, out error)) return false;
                        options.OutDir = outDir;
                        break;
                    case "--db-mode":
                        if (!TryReadValue(args, ref i, "--db-mode", out var modeRaw, out error)) return false;
                        switch (modeRaw.Trim().ToLowerInvariant())
                        {
                            case "memory": options.DbMode = FuzzDbMode.Memory; break;
                            case "file": options.DbMode = FuzzDbMode.File; break;
                            default:
                                error = $"Modo de banco inválido: '{modeRaw}'. Use 'memory' ou 'file'.";
                                return false;
                        }
                        break;
                    case "--max-failures":
                        if (!TryReadValue(args, ref i, "--max-failures", out var maxFailRaw, out error)) return false;
                        if (!int.TryParse(maxFailRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxFail) || maxFail < 0)
                        {
                            error = $"Valor inválido para --max-failures: '{maxFailRaw}'. Use inteiro >= 0.";
                            return false;
                        }
                        options.MaxFailures = maxFail;
                        break;
                    case "--keep-failed-db":
                        options.KeepFailedDb = true;
                        break;
                    case "--repro":
                        if (!TryReadValue(args, ref i, "--repro", out var repro, out error)) return false;
                        options.ReproPath = repro;
                        break;
                    case "--keep-db":
                        options.KeepDb = true;
                        break;
                    case "--blackbox-dir":
                        if (!TryReadValue(args, ref i, "--blackbox-dir", out var fuzzBbDir, out error)) return false;
                        options.BlackboxDir = fuzzBbDir;
                        break;
                    case "-h":
                    case "--help":
                        error = "Ajuda solicitada.";
                        return false;
                    default:
                        error = $"Opção desconhecida em fuzz: '{arg}'.";
                        return false;
                }
            }

            return true;
        }

        private static bool TryReadValue(string[] args, ref int index, string flag, out string value, out string error)
        {
            if (index + 1 >= args.Length)
            {
                value = string.Empty;
                error = $"Falta o valor para {flag}.";
                return false;
            }
            value = args[++index];
            error = string.Empty;
            return true;
        }

        public static void PrintResult(ReplayResult result, IReadOnlyList<AuditCheck> checks)
        {
            if (result.Chain != null)
            {
                PrintChainResult(result, checks);
                return;
            }

            var ptBr = CultureInfo.GetCultureInfo("pt-BR");

            Console.WriteLine("=== Piloto de Teste (replay) ===");
            Console.WriteLine($"Semente        : {result.Seed}");
            if (!string.IsNullOrWhiteSpace(result.LegSummary))
            {
                Console.WriteLine($"Perna: {result.LegSummary}");
            }
            Console.WriteLine($"Desfecho esperado: {OriginalBlackbox.FormatOutcome(result.ExpectedOutcome)} ({result.ExpectedOutcomeSource})");
            if (result.HasScenario)
            {
                string mutText = result.ActiveMutations.Count > 0 ? string.Join("; ", result.ActiveMutations) : "nenhuma";
                string chaosText = result.ActiveChaos.Count > 0 ? string.Join("; ", result.ActiveChaos.Select(c => c.LogEntry)) : "nenhum";
                var stateEntries = result.ScenarioLog.Where(s => s.StartsWith("estado:", StringComparison.OrdinalIgnoreCase)).ToList();
                Console.WriteLine($"Mutações       : {mutText}");
                Console.WriteLine($"Caos           : {chaosText}");
                if (stateEntries.Count > 0)
                {
                    Console.WriteLine($"Estado         : {string.Join("; ", stateEntries)}");
                }
            }
            if (result.Prepared != null)
            {
                var p = result.Prepared;
                Console.WriteLine($"Início usado   : {p.StartUtc:yyyy-MM-dd HH:mm:ss}Z");
                Console.WriteLine($"Avião          : {p.AircraftPrefix} ({p.OriginIcao} → esperado {p.ExpectedDestinationIcao}) | comb. inicial {p.StartFuelGallons.ToString("F1", ptBr)} gal");
                Console.WriteLine($"Missão         : [{(string.IsNullOrWhiteSpace(p.MissionSubId) ? "-" : p.MissionSubId)}] {p.MissionTitle}");
                Console.WriteLine($"Missão cabe    : {(p.MissionFitsTrack ? "Sim" : "Não")} ({p.MissionFitReason})");
                Console.WriteLine($"Ajustes ({p.Adjustments.Count}):");
                foreach (var adj in p.Adjustments)
                {
                    Console.WriteLine($"  - {adj}");
                }
            }

            Console.WriteLine($"Alertas ({result.Alerts.Count}, últimos 10):");
            foreach (var alert in result.Alerts.TakeLast(10))
            {
                Console.WriteLine($"  {alert}");
            }

            Console.WriteLine($"Status ({result.StatusLog.Count}):");
            foreach (var (utc, status) in result.StatusLog)
            {
                Console.WriteLine($"  {utc:HH:mm:ss}Z  {status}");
            }

            if (!result.Started)
            {
                Console.WriteLine($"Resultado      : BLOQUEADO AO INICIAR ({result.StartBlockedReason})");
            }
            else if (result.Outcome != null)
            {
                var o = result.Outcome;
                Console.WriteLine($"Resultado      : Success={o.Success} | Receita={o.Revenue.ToString("F2", ptBr)} | XP={o.XP} | {o.Message}");
            }
            else if (result.Cancelled)
            {
                Console.WriteLine("Resultado      : CANCELADO antes da decolagem");
            }
            else if (result.TotalLoss)
            {
                Console.WriteLine("Resultado      : PERDA TOTAL");
            }
            else
            {
                Console.WriteLine("Resultado      : NÃO TERMINOU (timeout ou fim antecipado da gravação)");
            }

            var vDuration = TimeSpan.FromSeconds(result.VirtualFlightSeconds);
            Console.WriteLine($"Duração virtual: {vDuration:hh\\:mm\\:ss} ({(result.VirtualFlightSeconds / 60.0).ToString("F1", ptBr)} min)");
            Console.WriteLine($"Tempo real     : {result.WallSeconds.ToString("F2", ptBr)} s ({result.EventsDelivered} eventos)");
            Console.WriteLine($"Blackbox       : {result.BlackboxPath ?? "(nenhum gerado)"}");

            int okCount = checks.Count(c => c.Status == AuditStatus.Ok);
            int warnCount = checks.Count(c => c.Status == AuditStatus.Aviso);
            int failCount = checks.Count(c => c.Status == AuditStatus.Falha);
            var brokenInvariants = checks.Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha).ToList();
            Console.WriteLine($"Auditoria      : {okCount} OK | {warnCount} AVISO | {failCount} FALHA (invariantes quebradas: {brokenInvariants.Count})");
            foreach (var f in checks.Where(c => c.Status == AuditStatus.Falha))
            {
                Console.WriteLine($"  [FALHA/{(f.Class == AuditClass.Invariante ? "INV" : "ESP")}] {f.Id}: esperado={f.Expected} | observado={f.Observed} ({f.Detail})");
            }
            foreach (var w in checks.Where(c => c.Status == AuditStatus.Aviso))
            {
                Console.WriteLine($"  [AVISO] {w.Id}: esperado={w.Expected} | observado={w.Observed} ({w.Detail})");
            }

            Console.WriteLine($"Pasta execução : {result.RunDirectory}");
        }

        private static void PrintChainResult(ReplayResult result, IReadOnlyList<AuditCheck> checks)
        {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var chain = result.Chain!;

            Console.WriteLine("=== Piloto de Teste (replay cadeia 2 pernas) ===");
            Console.WriteLine($"Semente        : {result.Seed}");
            Console.WriteLine($"Rota cadeia    : {result.Prepared?.OriginIcao ?? "?"} → {chain.IntermediateIcao} → {chain.FinalIcao} | --refuel {chain.RefuelMode}");
            if (result.Prepared != null)
            {
                var p = result.Prepared;
                Console.WriteLine($"Avião          : {p.AircraftPrefix} | comb. inicial {p.StartFuelGallons.ToString("F1", ptBr)} gal");
                Console.WriteLine($"Missão         : [{(string.IsNullOrWhiteSpace(p.MissionSubId) ? "-" : p.MissionSubId)}] {p.MissionTitle} ({p.OriginIcao} → {p.MissionDestinationIcao})");
                Console.WriteLine($"Ajustes ({p.Adjustments.Count}):");
                foreach (var adj in p.Adjustments)
                {
                    Console.WriteLine($"  - {adj}");
                }
            }

            var fuelTx = chain.ChainAfter?.Transactions
                .FirstOrDefault(t => t.Type == TransactionType.Expense &&
                                     string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase));
            if (fuelTx != null)
            {
                double gal = result.NextLeg?.Before != null && result.After != null
                    ? Math.Round(result.NextLeg.Before.FuelAmount - result.After.FuelAmount, 2)
                    : 0.0;
                double price = FuelPriceService.GetCurrentPrice(chain.FuelType, chain.AirportTierAtRefuel, fuelTx.Date);
                Console.WriteLine($"Caminhão       : {gal.ToString("F2", ptBr)} gal × R$ {price.ToString("F2", ptBr)} = R$ {fuelTx.Amount.ToString("F2", ptBr)} ({fuelTx.Description})");
            }
            else
            {
                Console.WriteLine($"Caminhão       : sem despesa (subida gravada {chain.RecordedRiseGallons.ToString("F2", ptBr)} gal)");
            }

            PrintLegSummaryLine("Perna 1", result, ptBr);
            if (result.NextLeg != null)
            {
                PrintLegSummaryLine("Perna 2", result.NextLeg, ptBr);
            }

            static string CountBlock(IEnumerable<AuditCheck> block)
            {
                var list = block.ToList();
                return $"{list.Count(c => c.Status == AuditStatus.Ok)} OK | {list.Count(c => c.Status == AuditStatus.Aviso)} AVISO | {list.Count(c => c.Status == AuditStatus.Falha)} FALHA";
            }

            Console.WriteLine($"Bloco p1       : {CountBlock(checks.Where(c => c.Id.StartsWith("p1.", StringComparison.Ordinal)))}");
            Console.WriteLine($"Bloco p2       : {CountBlock(checks.Where(c => c.Id.StartsWith("p2.", StringComparison.Ordinal)))}");
            Console.WriteLine($"Bloco cadeia   : {CountBlock(checks.Where(c => c.Id.StartsWith("cadeia_", StringComparison.Ordinal)))}");
            Console.WriteLine($"Auditoria total: {CountBlock(checks)}");

            foreach (var f in checks.Where(c => c.Status == AuditStatus.Falha))
            {
                Console.WriteLine($"  [FALHA/{(f.Class == AuditClass.Invariante ? "INV" : "ESP")}] {f.Id}: esperado={f.Expected} | observado={f.Observed} ({f.Detail})");
            }
            foreach (var w in checks.Where(c => c.Status == AuditStatus.Aviso))
            {
                Console.WriteLine($"  [AVISO] {w.Id}: esperado={w.Expected} | observado={w.Observed} ({w.Detail})");
            }

            Console.WriteLine($"Pasta execução : {result.RunDirectory}");
        }

        private static void PrintLegSummaryLine(string label, ReplayResult leg, CultureInfo ptBr)
        {
            string res = !leg.Started
                ? $"BLOQUEADO ({leg.StartBlockedReason})"
                : leg.Outcome != null
                    ? $"Success={leg.Outcome.Success} Dest={leg.Outcome.Destination} Receita={leg.Outcome.Revenue.ToString("F2", ptBr)} XP={leg.Outcome.XP}"
                    : leg.TotalLoss
                        ? "PERDA TOTAL"
                        : leg.Cancelled
                            ? "CANCELADO"
                            : "NÃO TERMINOU";
            Console.WriteLine($"{label,-15}: {leg.LegSummary} | {res}");
        }

        private static void PrintUsage()
        {
            Console.WriteLine(
                "Uso:\n" +
                "  FlightCareer.TestPilot replay <input.jsonl.gz> [--rec <csv>]... [--db <banco>]\n" +
                "      [--pilot <nome|id>] [--aircraft <prefixo>] [--mission <subId>]\n" +
                "      [--mission-pick melhor|aleatoria] [--start auto|<segundos>] [--cut auto|off]\n" +
                "      [--legs 1|2] [--refuel truck|none]\n" +
                "      [--expect auto|concluido|forcado|perda] [--blackbox-dir <pasta>] [--seed <n>]\n" +
                "      [--out <pasta>] [--keep-db] [--mutate <lista>] [--chaos <lista>] [--state <lista>]\n" +
                "  FlightCareer.TestPilot fuzz [--runs <n>] [--seed <n>] [--flights <caminho[@início]>]...\n" +
                "      [--db <banco>] [--blackbox-dir <pasta>] [--pilot <nome|id>] [--out <pasta>]\n" +
                "      [--db-mode memory|file] [--max-failures <n>] [--keep-failed-db] [--repro <caso.json>] [--keep-db]");
        }
    }
}
