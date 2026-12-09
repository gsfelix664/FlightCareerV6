using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.TestPilot.Engine;

namespace FlightCareer.TestPilot.Audit
{
    public static class ReportWriter
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static void Write(string runDirectory, string flightName, ReplayResult r, IReadOnlyList<AuditCheck> checks)
        {
            if (string.IsNullOrWhiteSpace(runDirectory))
            {
                throw new ArgumentException("Diretório de saída não informado.", nameof(runDirectory));
            }
            ArgumentNullException.ThrowIfNull(r);
            ArgumentNullException.ThrowIfNull(checks);

            Directory.CreateDirectory(runDirectory);

            WriteCsv(Path.Combine(runDirectory, "relatorio.csv"), flightName, checks);
            WriteMarkdown(Path.Combine(runDirectory, "resumo.md"), flightName, r, checks);
        }

        private static void WriteCsv(string path, string flightName, IReadOnlyList<AuditCheck> checks)
        {
            var sb = new StringBuilder();
            sb.AppendLine("voo;verificacao;status;esperado;observado;detalhe;classe");

            foreach (var c in checks)
            {
                sb.Append(EscapeCsv(flightName)).Append(';')
                  .Append(EscapeCsv(c.Id)).Append(';')
                  .Append(EscapeCsv(StatusLabel(c.Status))).Append(';')
                  .Append(EscapeCsv(c.Expected)).Append(';')
                  .Append(EscapeCsv(c.Observed)).Append(';')
                  .Append(EscapeCsv(c.Detail)).Append(';')
                  .AppendLine(EscapeCsv(ClassLabel(c.Class)));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        private static void WriteMarkdown(string path, string flightName, ReplayResult r, IReadOnlyList<AuditCheck> checks)
        {
            if (r.Chain != null)
            {
                WriteChainMarkdown(path, flightName, r, checks);
                return;
            }

            int okCount = checks.Count(c => c.Status == AuditStatus.Ok);
            int warnCount = checks.Count(c => c.Status == AuditStatus.Aviso);
            int failCount = checks.Count(c => c.Status == AuditStatus.Falha);

            var brokenInvariants = checks
                .Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha)
                .ToList();
            var failures = checks.Where(c => c.Status == AuditStatus.Falha).ToList();
            var warnings = checks.Where(c => c.Status == AuditStatus.Aviso).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"# Resumo da auditoria — {flightName} ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
            sb.AppendLine();
            sb.AppendLine($"**Semente:** {r.Seed}");
            if (!string.IsNullOrWhiteSpace(r.LegSummary))
            {
                sb.AppendLine($"**Perna:** {r.LegSummary}");
            }
            sb.AppendLine($"**Desfecho esperado:** {OriginalBlackbox.FormatOutcome(r.ExpectedOutcome)} ({r.ExpectedOutcomeSource})");
            string mutText = r.ActiveMutations.Count > 0 ? string.Join("; ", r.ActiveMutations) : "nenhuma";
            string chaosText = r.ActiveChaos.Count > 0 ? string.Join("; ", r.ActiveChaos.Select(c => c.LogEntry)) : "nenhum";
            sb.AppendLine($"**Mutações:** {mutText}");
            sb.AppendLine($"**Caos:** {chaosText}");
            if (r.Route is { HasAny: true })
            {
                var routeParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(r.Route.DivertIcao)) routeParts.Add($"divert={r.Route.DivertIcao} ({r.Route.DivertNm:F1} NM)");
                if (r.Route.OffField) routeParts.Add("offfield");
                if (r.Route.StopMinutes.HasValue) routeParts.Add($"stopgo={r.Route.StopMinutes.Value:G} min");
                if (r.Route.FuelAddedGallons.HasValue) routeParts.Add($"groundfuel={r.Route.FuelAddedGallons.Value:G} gal");
                sb.AppendLine($"**Rota:** {string.Join("; ", routeParts)}");
            }
            sb.AppendLine($"**Contagem:** {okCount} OK · {warnCount} AVISO · {failCount} FALHA");
            sb.AppendLine();

            sb.AppendLine("## Invariantes quebradas");
            if (brokenInvariants.Count == 0)
            {
                sb.AppendLine("Nenhuma.");
            }
            else
            {
                foreach (var inv in brokenInvariants)
                {
                    string detail = string.IsNullOrWhiteSpace(inv.Detail) ? string.Empty : $" — {inv.Detail}";
                    sb.AppendLine($"- **{inv.Id}**: esperado `{inv.Expected}`, observado `{inv.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            if (r.ScenarioLog.Count > 0)
            {
                sb.AppendLine("## Log do cenário");
                foreach (var line in r.ScenarioLog)
                {
                    sb.AppendLine($"- {line}");
                }
                sb.AppendLine();
            }

            sb.AppendLine("## Falhas");
            if (failures.Count == 0)
            {
                sb.AppendLine("Nenhuma falha.");
            }
            else
            {
                foreach (var f in failures)
                {
                    string detail = string.IsNullOrWhiteSpace(f.Detail) ? string.Empty : $" — {f.Detail}";
                    sb.AppendLine($"- **{f.Id}**: esperado `{f.Expected}`, observado `{f.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("## Avisos");
            if (warnings.Count == 0)
            {
                sb.AppendLine("Nenhum aviso.");
            }
            else
            {
                foreach (var w in warnings)
                {
                    string detail = string.IsNullOrWhiteSpace(w.Detail) ? string.Empty : $" — {w.Detail}";
                    sb.AppendLine($"- **{w.Id}**: esperado `{w.Expected}`, observado `{w.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            AppendLegDetails(sb, r, headingPrefix: "## ");

            sb.AppendLine("## Verificações");
            sb.AppendLine("| Verificação | Status | Classe | Esperado | Observado | Detalhe |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var c in checks)
            {
                sb.Append("| ").Append(EscapeMd(c.Id))
                  .Append(" | ").Append(StatusLabel(c.Status))
                  .Append(" | ").Append(ClassLabel(c.Class))
                  .Append(" | ").Append(EscapeMd(c.Expected))
                  .Append(" | ").Append(EscapeMd(c.Observed))
                  .Append(" | ").Append(EscapeMd(c.Detail))
                  .AppendLine(" |");
            }
            sb.AppendLine();

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void WriteChainMarkdown(string path, string flightName, ReplayResult r, IReadOnlyList<AuditCheck> checks)
        {
            var chain = r.Chain!;
            int okCount = checks.Count(c => c.Status == AuditStatus.Ok);
            int warnCount = checks.Count(c => c.Status == AuditStatus.Aviso);
            int failCount = checks.Count(c => c.Status == AuditStatus.Falha);

            var brokenInvariants = checks
                .Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha)
                .ToList();
            var failures = checks.Where(c => c.Status == AuditStatus.Falha).ToList();
            var warnings = checks.Where(c => c.Status == AuditStatus.Aviso).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"# Resumo da auditoria (cadeia) — {flightName} ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
            sb.AppendLine();
            sb.AppendLine($"**Semente:** {r.Seed}");
            sb.AppendLine($"**Contagem:** {okCount} OK · {warnCount} AVISO · {failCount} FALHA");
            sb.AppendLine();

            sb.AppendLine("## Cadeia");
            string origin = r.Prepared?.OriginIcao ?? "?";
            sb.AppendLine($"- **Rota:** {origin} → {chain.IntermediateIcao} → {chain.FinalIcao}");
            sb.AppendLine($"- **Modo reabastecimento:** `{chain.RefuelMode}` (subida gravada: {chain.RecordedRiseGallons.ToString("F2", PtBr)} gal)");
            var fuelTx = chain.ChainAfter?.Transactions
                .FirstOrDefault(t => t.Type == TransactionType.Expense &&
                                     string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase));
            if (fuelTx != null)
            {
                double gal = r.NextLeg?.Before != null && r.After != null
                    ? Math.Round(r.NextLeg.Before.FuelAmount - r.After.FuelAmount, 2)
                    : 0.0;
                double pricePerGal = FuelPriceService.GetCurrentPrice(chain.FuelType, chain.AirportTierAtRefuel, fuelTx.Date);
                double mult = DifficultyEconomy.For(chain.Difficulty).CostMultiplier;
                string reqTime = chain.TruckRequestedUtc.HasValue ? $"{chain.TruckRequestedUtc.Value:HH:mm:ss}Z" : "-";
                sb.AppendLine($"- **Caminhão:** solicitado `{reqTime}`, {gal.ToString("F2", PtBr)} gal × R$ {pricePerGal.ToString("F2", PtBr)}/gal (mult {mult.ToString("F2", PtBr)}) = R$ {fuelTx.Amount.ToString("F2", PtBr)} (`{fuelTx.Description}`)");
            }
            else
            {
                string reqTime = chain.TruckRequestedUtc.HasValue ? $"{chain.TruckRequestedUtc.Value:HH:mm:ss}Z" : "não solicitado";
                sb.AppendLine($"- **Caminhão:** {reqTime} · sem despesa de combustível");
            }

            if (r.Before != null && chain.ChainAfter != null)
            {
                sb.AppendLine($"- **Saldo na cadeia:** R$ {r.Before.Balance.ToString("F2", PtBr)} → R$ {chain.ChainAfter.Balance.ToString("F2", PtBr)}");
                sb.AppendLine($"- **Voos gravados na cadeia:** {chain.ChainAfter.Flights.Count} ({string.Join(" + ", chain.ChainAfter.Flights.Select(f => $"{(f.DurationHours * 60.0).ToString("F1", PtBr)} min"))})");
            }
            sb.AppendLine();

            sb.AppendLine("## Invariantes quebradas");
            if (brokenInvariants.Count == 0)
            {
                sb.AppendLine("Nenhuma.");
            }
            else
            {
                foreach (var inv in brokenInvariants)
                {
                    string detail = string.IsNullOrWhiteSpace(inv.Detail) ? string.Empty : $" — {inv.Detail}";
                    sb.AppendLine($"- **{inv.Id}**: esperado `{inv.Expected}`, observado `{inv.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("## Falhas");
            if (failures.Count == 0)
            {
                sb.AppendLine("Nenhuma falha.");
            }
            else
            {
                foreach (var f in failures)
                {
                    string detail = string.IsNullOrWhiteSpace(f.Detail) ? string.Empty : $" — {f.Detail}";
                    sb.AppendLine($"- **{f.Id}**: esperado `{f.Expected}`, observado `{f.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("## Avisos");
            if (warnings.Count == 0)
            {
                sb.AppendLine("Nenhum aviso.");
            }
            else
            {
                foreach (var w in warnings)
                {
                    string detail = string.IsNullOrWhiteSpace(w.Detail) ? string.Empty : $" — {w.Detail}";
                    sb.AppendLine($"- **{w.Id}**: esperado `{w.Expected}`, observado `{w.Observed}`{detail}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("## Verificações");
            sb.AppendLine("| Verificação | Status | Classe | Esperado | Observado | Detalhe |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var c in checks)
            {
                sb.Append("| ").Append(EscapeMd(c.Id))
                  .Append(" | ").Append(StatusLabel(c.Status))
                  .Append(" | ").Append(ClassLabel(c.Class))
                  .Append(" | ").Append(EscapeMd(c.Expected))
                  .Append(" | ").Append(EscapeMd(c.Observed))
                  .Append(" | ").Append(EscapeMd(c.Detail))
                  .AppendLine(" |");
            }
            sb.AppendLine();

            sb.AppendLine("## Perna 1");
            if (!string.IsNullOrWhiteSpace(r.LegSummary)) sb.AppendLine($"**Janela:** {r.LegSummary}");
            sb.AppendLine($"**Desfecho esperado:** {OriginalBlackbox.FormatOutcome(r.ExpectedOutcome)} ({r.ExpectedOutcomeSource})");
            sb.AppendLine();
            AppendLegDetails(sb, r, headingPrefix: "### ");

            if (r.NextLeg != null)
            {
                sb.AppendLine("## Perna 2");
                if (!string.IsNullOrWhiteSpace(r.NextLeg.LegSummary)) sb.AppendLine($"**Janela:** {r.NextLeg.LegSummary}");
                sb.AppendLine($"**Desfecho esperado:** {OriginalBlackbox.FormatOutcome(r.NextLeg.ExpectedOutcome)} ({r.NextLeg.ExpectedOutcomeSource})");
                sb.AppendLine();
                AppendLegDetails(sb, r.NextLeg, headingPrefix: "### ");
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static void AppendLegDetails(StringBuilder sb, ReplayResult r, string headingPrefix)
        {
            sb.AppendLine($"{headingPrefix}Resultado");
            if (!r.Started)
            {
                sb.AppendLine($"- **Estado:** BLOQUEADO AO INICIAR ({r.StartBlockedReason})");
            }
            else if (r.Outcome != null)
            {
                sb.AppendLine($"- **Sucesso:** {r.Outcome.Success}");
                sb.AppendLine($"- **Destino:** {r.Outcome.Destination} (fora de campo: {r.Outcome.IsOffFieldLanding})");
                sb.AppendLine($"- **Receita:** R$ {r.Outcome.Revenue.ToString("F2", PtBr)}");
                sb.AppendLine($"- **XP:** {r.Outcome.XP}");
                sb.AppendLine($"- **Mensagem:** {r.Outcome.Message}");
            }
            else if (r.Cancelled)
            {
                sb.AppendLine("- **Estado:** CANCELADO antes da decolagem");
            }
            else if (r.TotalLoss)
            {
                sb.AppendLine("- **Estado:** PERDA TOTAL");
            }
            else
            {
                sb.AppendLine("- **Estado:** NÃO TERMINOU");
            }

            var vDuration = TimeSpan.FromSeconds(r.VirtualFlightSeconds);
            sb.AppendLine($"- **Duração virtual:** {vDuration:hh\\:mm\\:ss} ({(r.VirtualFlightSeconds / 60.0).ToString("F1", PtBr)} min)");
            if (r.PausedSeconds > 0.0)
            {
                sb.AppendLine($"- **Tempo em pausa:** {(r.PausedSeconds / 60.0).ToString("F1", PtBr)} min ({r.PausedSeconds:F0} s)");
            }
            if (r.CtdRecovery != null)
            {
                var ctd = r.CtdRecovery;
                sb.AppendLine($"- **CTD em {ctd.TriggerOffsetSeconds:G} s:** Restart={ctd.RestartSucceeded}, VoosNovos={ctd.NewFlightsCount}, MissãoExiste={ctd.MissionStillExists}, MissãoAceita={ctd.MissionStillAccepted}");
            }
            sb.AppendLine($"- **Tempo real:** {r.WallSeconds.ToString("F2", PtBr)} s ({r.EventsDelivered} eventos)");
            sb.AppendLine($"- **Combustível final a bordo:** {r.FinalOnboardFuelGallons.ToString("F1", PtBr)} gal");
            if (r.UnpaidFuelGallons > 0)
            {
                sb.AppendLine($"- **Combustível não pago (fora do Hangar):** {r.UnpaidFuelGallons.ToString("F1", PtBr)} gal");
            }
            if (r.Before != null && r.After != null)
            {
                sb.AppendLine($"- **Saldo (antes → depois):** R$ {r.Before.Balance.ToString("F2", PtBr)} → R$ {r.After.Balance.ToString("F2", PtBr)}");
                sb.AppendLine($"- **FuelAmount hangar (antes → depois):** {r.Before.FuelAmount.ToString("F1", PtBr)} → {r.After.FuelAmount.ToString("F1", PtBr)} gal");
                string txSummary = r.After.Transactions.Count == 0
                    ? "nenhuma"
                    : string.Join("; ", r.After.Transactions.Select(t => $"{t.Type} [{t.Category}] R$ {t.Amount.ToString("F2", PtBr)} ({t.Description})"));
                sb.AppendLine($"- **Transações novas ({r.After.Transactions.Count}):** {txSummary}");
            }
            sb.AppendLine($"- **Blackbox:** {r.BlackboxPath ?? "(nenhum gerado)"}");
            sb.AppendLine();

            sb.AppendLine($"{headingPrefix}Preparação");
            if (r.Prepared == null)
            {
                sb.AppendLine("Preparação não concluída.");
            }
            else
            {
                var p = r.Prepared;
                sb.AppendLine($"- **Piloto:** `{p.PilotId}`");
                sb.AppendLine($"- **Avião:** {p.AircraftPrefix} (`{p.AircraftId}`)");
                sb.AppendLine($"- **Origem:** {p.OriginIcao}");
                sb.AppendLine($"- **Destino esperado:** {p.ExpectedDestinationIcao}");
                sb.AppendLine($"- **Missão:** `[{(string.IsNullOrWhiteSpace(p.MissionSubId) ? "-" : p.MissionSubId)}]` {p.MissionTitle} (`{p.MissionId}`)");
                sb.AppendLine($"- **Cabe na trajetória:** {(p.MissionFitsTrack ? "Sim" : "Não")} ({p.MissionFitReason})");
                sb.AppendLine($"- **Início usado:** {p.StartUtc:yyyy-MM-dd HH:mm:ss}Z");
                sb.AppendLine($"- **Combustível inicial:** {p.StartFuelGallons.ToString("F1", PtBr)} gal");
                sb.AppendLine($"- **Ajustes ({p.Adjustments.Count}):**");
                if (p.Adjustments.Count == 0)
                {
                    sb.AppendLine("  - Nenhum ajuste.");
                }
                else
                {
                    foreach (var adj in p.Adjustments)
                    {
                        sb.AppendLine($"  - {adj}");
                    }
                }
            }
            sb.AppendLine();

            sb.AppendLine($"{headingPrefix}Alertas do addon");
            if (r.Alerts.Count == 0)
            {
                sb.AppendLine("Nenhum alerta.");
            }
            else
            {
                foreach (var alert in r.Alerts)
                {
                    sb.AppendLine($"- {alert}");
                }
            }
            sb.AppendLine();

            sb.AppendLine($"{headingPrefix}Status");
            if (r.StatusLog.Count == 0)
            {
                sb.AppendLine("Nenhum status registrado.");
            }
            else
            {
                foreach (var (utc, status) in r.StatusLog)
                {
                    sb.AppendLine($"- `{utc:HH:mm:ss}Z` {status}");
                }
            }
            sb.AppendLine();

            sb.AppendLine($"{headingPrefix}Marcadores do piloto");
            if (r.Marks.Count == 0)
            {
                sb.AppendLine("Nenhum marcador.");
            }
            else
            {
                foreach (var mark in r.Marks)
                {
                    sb.AppendLine($"- {mark}");
                }
            }
            sb.AppendLine();
        }

        private static string StatusLabel(AuditStatus status) => status switch
        {
            AuditStatus.Ok => "OK",
            AuditStatus.Aviso => "AVISO",
            AuditStatus.Falha => "FALHA",
            _ => status.ToString().ToUpperInvariant()
        };

        private static string ClassLabel(AuditClass cls) => cls switch
        {
            AuditClass.Invariante => "Invariante",
            AuditClass.Esperado => "Esperado",
            _ => cls.ToString()
        };

        private static string EscapeCsv(string? value)
        {
            string s = value ?? string.Empty;
            if (s.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0)
            {
                return $"\"{s.Replace("\"", "\"\"")}\"";
            }
            return s;
        }

        private static string EscapeMd(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("|", "\\|").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");
        }
    }
}
