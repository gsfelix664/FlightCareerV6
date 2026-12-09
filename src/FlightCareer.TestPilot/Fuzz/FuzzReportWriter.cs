using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FlightCareer.TestPilot.Audit;

namespace FlightCareer.TestPilot.Fuzz
{
    public sealed record FuzzSummaryContext(
        int RequestedRuns,
        int CompletedRuns,
        int FailedCases,
        bool StoppedByCancel,
        bool StoppedByMaxFailures,
        int MasterSeed,
        IReadOnlyList<string> SeedNames,
        string DbPath,
        FuzzDbMode DbMode,
        double TotalWallSeconds,
        long WorkingSetBytes,
        IReadOnlyList<FuzzCaseRecord> Records);

    /// <summary>
    /// Grava o relatório consolidado do lote fuzz (<c>fuzz.csv</c> linha a linha e <c>resumo.md</c>).
    /// </summary>
    public static class FuzzReportWriter
    {
        public const string CsvHeader =
            "iteracao;semente_caso;voo;pernas;aviao;escolha_missao;missao;mutacoes;mutacoes_resolvidas;rota;caos;estado;" +
            "resultado;ok;aviso;falha;invariantes_quebradas;d_pneus_principais;d_pneu_bequilha;d_freios;d_direcao_bequilha;" +
            "minutos_virtuais;segundos_reais";

        public static string FormatCsvLine(FuzzCaseRecord r)
        {
            var c = r.Case;
            return string.Join(";",
                c.Iteracao.ToString(CultureInfo.InvariantCulture),
                c.SementeCaso.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(c.Voo),
                c.Pernas.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(r.AircraftUsed),
                EscapeCsv(c.EscolhaMissao),
                EscapeCsv(r.MissionLabel),
                EscapeCsv(c.Mutacoes),
                EscapeCsv(r.ActiveMutations),
                EscapeCsv(r.RouteDescriptions),
                EscapeCsv(c.Caos),
                EscapeCsv(c.Estado),
                EscapeCsv(r.OutcomeLabel),
                r.OkCount.ToString(CultureInfo.InvariantCulture),
                r.WarnCount.ToString(CultureInfo.InvariantCulture),
                r.FailCount.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(string.Join(",", r.BrokenInvariantIds)),
                FormatNullableDouble(r.DeltaMainTires),
                FormatNullableDouble(r.DeltaNoseTire),
                FormatNullableDouble(r.DeltaBrakes),
                FormatNullableDouble(r.DeltaNoseSteering),
                r.VirtualMinutes.ToString("F2", CultureInfo.InvariantCulture),
                r.WallSeconds.ToString("F2", CultureInfo.InvariantCulture));
        }

        public static void WriteSummary(string path, FuzzSummaryContext ctx)
        {
            ArgumentNullException.ThrowIfNull(ctx);

            var sb = new StringBuilder();
            sb.AppendLine($"# Resumo do lote fuzz ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
            sb.AppendLine();

            double avgWall = ctx.Records.Count > 0 ? ctx.Records.Average(r => r.WallSeconds) : 0.0;
            double maxWall = ctx.Records.Count > 0 ? ctx.Records.Max(r => r.WallSeconds) : 0.0;
            double workingSetMb = ctx.WorkingSetBytes / (1024.0 * 1024.0);

            sb.AppendLine($"- **Iterações:** {ctx.CompletedRuns} / {ctx.RequestedRuns} (falhas: {ctx.FailedCases})");
            if (ctx.StoppedByCancel)
            {
                sb.AppendLine("- **Parada antecipada:** Ctrl+C");
            }
            else if (ctx.StoppedByMaxFailures)
            {
                sb.AppendLine("- **Parada antecipada:** limite `--max-failures` atingido");
            }
            sb.AppendLine($"- **Semente mestre:** {ctx.MasterSeed}");
            sb.AppendLine($"- **Sementes de voo ({ctx.SeedNames.Count}):** {string.Join(", ", ctx.SeedNames)}");
            sb.AppendLine($"- **Banco:** `{ctx.DbPath}` (modo `{(ctx.DbMode == FuzzDbMode.Memory ? "memory" : "file")}`)");
            sb.AppendLine($"- **Tempo total:** {ctx.TotalWallSeconds:F2} s · **médio/iteração:** {avgWall:F2} s · **máximo:** {maxWall:F2} s");
            sb.AppendLine($"- **Memória do processo (`WorkingSet64`):** {workingSetMb.ToString("F1", CultureInfo.InvariantCulture)} MB ({ctx.WorkingSetBytes.ToString(CultureInfo.InvariantCulture)} bytes)");
            sb.AppendLine();

            // 1. Quebras de invariantes agrupadas (topo)
            sb.AppendLine("## Quebras de invariantes");
            var brokenGroups = ctx.Records
                .SelectMany(r => r.BrokenInvariantIds.Select(id => (Id: id, Record: r)))
                .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (brokenGroups.Count == 0)
            {
                sb.AppendLine("Nenhuma invariante quebrada.");
            }
            else
            {
                foreach (var g in brokenGroups)
                {
                    sb.AppendLine($"- **{g.Key}**: {g.Count()} ocorrência(s)");
                    foreach (var item in g.Take(3))
                    {
                        var r = item.Record;
                        sb.AppendLine($"  - `{r.CaseRelativeDir}`: `{r.Command}`");
                    }
                }
            }
            sb.AppendLine();

            // 2. Exceções agrupadas (topo)
            sb.AppendLine("## Exceções");
            var exGroups = ctx.Records
                .Where(r => !string.IsNullOrWhiteSpace(r.ExceptionType))
                .GroupBy(r => $"{r.ExceptionType}: {r.ExceptionFirstLine}", StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .ToList();

            if (exGroups.Count == 0)
            {
                sb.AppendLine("Nenhuma exceção capturada.");
            }
            else
            {
                foreach (var g in exGroups)
                {
                    sb.AppendLine($"- **{g.Key}**: {g.Count()} ocorrência(s)");
                    foreach (var r in g.Take(3))
                    {
                        sb.AppendLine($"  - `{r.CaseRelativeDir}`: `{r.Command}`");
                    }
                }
            }
            sb.AppendLine();

            // 3. Totais por resultado
            sb.AppendLine("## Totais por resultado");
            if (ctx.Records.Count == 0)
            {
                sb.AppendLine("Nenhuma iteração concluída.");
            }
            else
            {
                sb.AppendLine("| Resultado | Qtde | % |");
                sb.AppendLine("|---|---|---|");
                foreach (var g in ctx.Records.GroupBy(r => r.OutcomeLabel).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
                {
                    double pct = 100.0 * g.Count() / ctx.Records.Count;
                    sb.AppendLine($"| {g.Key} | {g.Count()} | {pct.ToString("F1", CultureInfo.InvariantCulture)}% |");
                }
            }
            sb.AppendLine();

            // 4. Top 10 avisos por id
            sb.AppendLine("## Avisos por verificação (top 10)");
            var warnGroups = ctx.Records
                .SelectMany(r => r.AllChecks.Where(c => c.Status == AuditStatus.Aviso))
                .GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .ToList();

            if (warnGroups.Count == 0)
            {
                sb.AppendLine("Nenhum aviso registrado.");
            }
            else
            {
                sb.AppendLine("| Verificação | Avisos |");
                sb.AppendLine("|---|---|");
                foreach (var g in warnGroups)
                {
                    sb.AppendLine($"| {g.Key} | {g.Count()} |");
                }
            }
            sb.AppendLine();

            // 5. Tabela de desgaste de solo
            sb.AppendLine("## Desgaste de solo (Before.Health − After.Health)");
            sb.AppendLine("| Grupo | Casos | `tires.main` (méd / máx) | `tires.nose` (méd / máx) | `brakes.pads_discs` (méd / máx) | `gear.nosewheel_steering` (méd / máx) |");
            sb.AppendLine("|---|---|---|---|---|---|");

            AppendGroundRow(sb, "geral", ctx.Records);
            foreach (var token in FuzzProfile.GroundMutationTokens)
            {
                var withToken = ctx.Records.Where(r => HasMutationToken(r.Case.Mutacoes, token)).ToList();
                var withoutToken = ctx.Records.Where(r => !HasMutationToken(r.Case.Mutacoes, token)).ToList();
                AppendGroundRow(sb, $"com {token}", withToken);
                AppendGroundRow(sb, $"sem {token}", withoutToken);
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void AppendGroundRow(StringBuilder sb, string label, IReadOnlyList<FuzzCaseRecord> rows)
        {
            sb.Append("| ").Append(label)
              .Append(" | ").Append(rows.Count)
              .Append(" | ").Append(FormatGroundMetric(rows, r => r.DeltaMainTires))
              .Append(" | ").Append(FormatGroundMetric(rows, r => r.DeltaNoseTire))
              .Append(" | ").Append(FormatGroundMetric(rows, r => r.DeltaBrakes))
              .Append(" | ").Append(FormatGroundMetric(rows, r => r.DeltaNoseSteering))
              .AppendLine(" |");
        }

        private static string FormatGroundMetric(IReadOnlyList<FuzzCaseRecord> rows, Func<FuzzCaseRecord, double?> selector)
        {
            var values = rows.Select(selector).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (values.Count == 0)
            {
                return "-";
            }

            double avg = values.Average();
            double max = values.Max();
            return string.Create(CultureInfo.InvariantCulture, $"{avg:F2} / {max:F2}");
        }

        private static bool HasMutationToken(string mutacoes, string token)
        {
            if (string.IsNullOrWhiteSpace(mutacoes))
            {
                return false;
            }

            foreach (var raw in mutacoes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int eqIdx = raw.IndexOf('=');
                string name = eqIdx >= 0 ? raw[..eqIdx].Trim() : raw;
                if (string.Equals(name, token, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string FormatNullableDouble(double? value) =>
            value.HasValue ? value.Value.ToString("F4", CultureInfo.InvariantCulture) : string.Empty;

        private static string EscapeCsv(string? value)
        {
            string s = value ?? string.Empty;
            if (s.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0)
            {
                return $"\"{s.Replace("\"", "\"\"")}\"";
            }
            return s;
        }
    }
}
