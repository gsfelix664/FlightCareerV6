using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.Mutations;

namespace FlightCareer.TestPilot
{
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

            if (!string.Equals(args[0], "replay", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"Comando desconhecido: '{args[0]}'.");
                PrintUsage();
                return 2;
            }

            if (!TryParseReplayArgs(args.Skip(1).ToArray(), out var options, out var parseError))
            {
                Console.Error.WriteLine($"Erro nos argumentos: {parseError}");
                PrintUsage();
                return 2;
            }

            try
            {
                ReplayResult result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(options));
                string flightName = ResolveFlightName(options.InputPath);
                var checks = FlightAuditor.Audit(result);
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

        private static string ResolveFlightName(string inputPath)
        {
            string fileName = Path.GetFileName(inputPath);
            if (InputSuffixRegex.IsMatch(fileName))
            {
                return InputSuffixRegex.Replace(fileName, string.Empty);
            }
            return Path.GetFileNameWithoutExtension(fileName);
        }

        private static bool TryParseReplayArgs(string[] args, out ReplayOptions options, out string error)
        {
            options = new ReplayOptions();
            error = string.Empty;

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
                    case "--start":
                        if (!TryReadValue(args, ref i, "--start", out var start, out error)) return false;
                        options.Start = start;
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

            try
            {
                MutationSpec.Parse(options.Mutations);
                ChaosSpec.Parse(options.Chaos);
            }
            catch (ArgumentException ex)
            {
                error = ex.Message;
                return false;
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

        private static void PrintResult(ReplayResult result, IReadOnlyList<AuditCheck> checks)
        {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");

            Console.WriteLine("=== Piloto de Teste (replay) ===");
            Console.WriteLine($"Semente        : {result.Seed}");
            if (result.HasScenario)
            {
                string mutText = result.ActiveMutations.Count > 0 ? string.Join("; ", result.ActiveMutations) : "nenhuma";
                string chaosText = result.ActiveChaos.Count > 0 ? string.Join("; ", result.ActiveChaos.Select(c => c.LogEntry)) : "nenhum";
                Console.WriteLine($"Mutações       : {mutText}");
                Console.WriteLine($"Caos           : {chaosText}");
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

        private static void PrintUsage()
        {
            Console.WriteLine(
                "Uso:\n" +
                "  FlightCareer.TestPilot replay <input.jsonl.gz> [--rec <csv>]... [--db <banco>]\n" +
                "      [--pilot <nome|id>] [--aircraft <prefixo>] [--mission <subId>]\n" +
                "      [--start auto|<segundos>] [--seed <n>] [--out <pasta>] [--keep-db]\n" +
                "      [--mutate <lista>] [--chaos <lista>]");
        }
    }
}
