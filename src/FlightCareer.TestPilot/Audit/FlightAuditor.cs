using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FlightCareer.Domain.Entities;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Scenarios.Chaos;

namespace FlightCareer.TestPilot.Audit
{
    public enum AuditStatus
    {
        Ok,
        Aviso,
        Falha
    }

    public enum AuditClass
    {
        Invariante,
        Esperado
    }

    public sealed record AuditCheck(
        string Id,
        AuditStatus Status,
        string Expected,
        string Observed,
        string Detail,
        AuditClass Class = AuditClass.Esperado);

    public static class FlightAuditor
    {
        private const double MoneyTolerance = 0.01;
        private const double HealthTolerance = 1e-6;
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static IReadOnlyList<AuditCheck> Audit(ReplayResult r)
        {
            ArgumentNullException.ThrowIfNull(r);

            var checks = new List<AuditCheck>
            {
                CheckInicio(r),
                CheckFim(r)
            };

            if (!r.Started)
            {
                return ApplyScenarioPolicy(r, checks);
            }

            checks.Add(CheckResultado(r));
            checks.Add(CheckInvalidacao(r));
            checks.Add(CheckSaldo(r));
            checks.Add(CheckVooGravado(r));
            checks.Add(CheckReceita(r));
            checks.Add(CheckDuracao(r));
            checks.Add(CheckMissaoFechada(r));
            checks.Add(CheckXp(r));
            checks.Add(CheckHorasAviao(r));
            checks.Add(CheckPousos(r));
            checks.Add(CheckPecasSaude(r));
            checks.Add(CheckPecasHoras(r));
            checks.Add(CheckPecasContagem(r));
            checks.Add(CheckLocal(r));
            checks.Add(CheckCombustivelHangar(r));
            checks.Add(CheckBlackbox(r));
            checks.Add(CheckErrosApp(r));
            checks.Add(CheckAlertasErro(r));

            if (r.HasScenario)
            {
                AddChaosChecks(r, checks);
            }

            return ApplyScenarioPolicy(r, checks);
        }

        private static IReadOnlyList<AuditCheck> ApplyScenarioPolicy(ReplayResult r, List<AuditCheck> checks)
        {
            if (!r.HasScenario)
            {
                return checks;
            }

            for (int i = 0; i < checks.Count; i++)
            {
                var c = checks[i];
                if (c.Class == AuditClass.Esperado && c.Status == AuditStatus.Falha)
                {
                    string detail = string.IsNullOrWhiteSpace(c.Detail)
                        ? "alterado pelo cenário"
                        : $"alterado pelo cenário ({c.Detail})";
                    checks[i] = c with { Status = AuditStatus.Aviso, Detail = detail };
                }
            }

            return checks;
        }

        private static AuditCheck CheckInicio(ReplayResult r)
        {
            return r.Started
                ? new AuditCheck("inicio", AuditStatus.Ok, "Monitoramento iniciado", "Iniciado", string.Empty, AuditClass.Esperado)
                : new AuditCheck(
                    "inicio",
                    AuditStatus.Falha,
                    "Monitoramento iniciado",
                    "Bloqueado",
                    r.StartBlockedReason ?? "StartMonitoring retornou false.",
                    AuditClass.Esperado);
        }

        private static AuditCheck CheckFim(ReplayResult r)
        {
            bool ok = r.Finished && !r.Cancelled && r.Outcome != null;
            string lastStatus = r.StatusLog.Count > 0 ? r.StatusLog[^1].Status : "(sem status)";
            string observed = r.Finished && !r.Cancelled && r.Outcome != null
                ? "Finalizado"
                : r.Cancelled
                    ? "Cancelado"
                    : r.TotalLoss
                        ? "Perda total"
                        : "Não finalizado";

            return ok
                ? new AuditCheck("fim", AuditStatus.Ok, "Voo finalizado com Outcome", observed, lastStatus, AuditClass.Esperado)
                : new AuditCheck("fim", AuditStatus.Falha, "Voo finalizado com Outcome", observed, $"Último status: {lastStatus}", AuditClass.Esperado);
        }

        private static AuditCheck CheckResultado(ReplayResult r)
        {
            if (r.Outcome == null)
            {
                return new AuditCheck("resultado", AuditStatus.Falha, "Outcome.Success = true", "Outcome nulo", "Voo não gerou FlightOutcome.", AuditClass.Esperado);
            }

            return r.Outcome.Success
                ? new AuditCheck("resultado", AuditStatus.Ok, "Outcome.Success = true", "Success = true", r.Outcome.Message ?? string.Empty, AuditClass.Esperado)
                : new AuditCheck("resultado", AuditStatus.Falha, "Outcome.Success = true", "Success = false", r.Outcome.Message ?? string.Empty, AuditClass.Esperado);
        }

        private static AuditCheck CheckInvalidacao(ReplayResult r)
        {
            var invalidAlerts = r.Alerts
                .Where(a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return invalidAlerts.Count == 0
                ? new AuditCheck("invalidacao", AuditStatus.Ok, "Sem alerta VOO INVALIDADO", "Nenhum", string.Empty, AuditClass.Esperado)
                : new AuditCheck("invalidacao", AuditStatus.Falha, "Sem alerta VOO INVALIDADO", $"{invalidAlerts.Count} alerta(s)", string.Join(" | ", invalidAlerts), AuditClass.Esperado);
        }

        private static AuditCheck CheckSaldo(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("saldo", AuditStatus.Falha, "Snapshots antes/depois disponíveis", "Ausente", "Before ou After não capturado.", AuditClass.Invariante);
            }

            double balanceDelta = r.After.Balance - r.Before.Balance;
            double txNet = r.After.Transactions.Sum(t => t.Type == TransactionType.Expense ? -t.Amount : t.Amount);
            double diff = Math.Abs(balanceDelta - txNet);

            string expected = txNet.ToString("F2", PtBr);
            string observed = balanceDelta.ToString("F2", PtBr);

            return diff <= MoneyTolerance
                ? new AuditCheck("saldo", AuditStatus.Ok, expected, observed, $"{r.After.Transactions.Count} lançamento(s) novo(s)", AuditClass.Invariante)
                : new AuditCheck("saldo", AuditStatus.Falha, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} ({r.After.Transactions.Count} lançamento(s))", AuditClass.Invariante);
        }

        private static AuditCheck CheckVooGravado(ReplayResult r)
        {
            int count = r.After?.Flights.Count ?? 0;
            if (r.HasScenario)
            {
                bool ok = count is 0 or 1;
                return ok
                    ? new AuditCheck("voo_gravado", AuditStatus.Ok, "0 ou 1 linha nova em Flights", count.ToString(CultureInfo.InvariantCulture), string.Empty, AuditClass.Invariante)
                    : new AuditCheck("voo_gravado", AuditStatus.Falha, "0 ou 1 linha nova em Flights", count.ToString(CultureInfo.InvariantCulture), $"Foram gravados {count} voos novos.", AuditClass.Invariante);
            }

            return count == 1
                ? new AuditCheck("voo_gravado", AuditStatus.Ok, "1 linha nova em Flights", "1", string.Empty, AuditClass.Invariante)
                : new AuditCheck("voo_gravado", AuditStatus.Falha, "1 linha nova em Flights", count.ToString(CultureInfo.InvariantCulture), $"Foram gravados {count} voos novos.", AuditClass.Invariante);
        }

        private static AuditCheck CheckReceita(ReplayResult r)
        {
            if (r.Outcome == null || r.After == null || r.After.Flights.Count != 1)
            {
                return new AuditCheck("receita", AuditStatus.Aviso, "Flights.Revenue = Outcome.Revenue", "Indisponível", "Requer 1 voo gravado e Outcome.", AuditClass.Esperado);
            }

            double flightRevenue = r.After.Flights[0].Revenue;
            double outcomeRevenue = r.Outcome.Revenue;
            double diff = Math.Abs(flightRevenue - outcomeRevenue);

            string expected = outcomeRevenue.ToString("F2", PtBr);
            string observed = flightRevenue.ToString("F2", PtBr);

            return diff <= MoneyTolerance
                ? new AuditCheck("receita", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Esperado)
                : new AuditCheck("receita", AuditStatus.Aviso, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)}", AuditClass.Esperado);
        }

        private static AuditCheck CheckDuracao(ReplayResult r)
        {
            if (r.After == null || r.After.Flights.Count != 1)
            {
                return new AuditCheck("duracao", AuditStatus.Falha, "Duração próxima do tempo virtual", "Sem voo gravado", "Flights novos != 1.", AuditClass.Esperado);
            }

            double flightMin = r.After.Flights[0].DurationHours * 60.0;
            double activeVirtualSec = Math.Max(0.0, r.VirtualFlightSeconds - r.PausedSeconds);
            double virtualMin = activeVirtualSec / 60.0;
            double diff = Math.Abs(flightMin - virtualMin);
            double tol = r.PausedSeconds > 0.0 ? 1.0 : Math.Max(1.0, virtualMin * 0.10);

            string expected = $"{virtualMin.ToString("F1", PtBr)} min (±{tol.ToString("F1", PtBr)})";
            string observed = $"{flightMin.ToString("F1", PtBr)} min";

            return diff <= tol
                ? new AuditCheck("duracao", AuditStatus.Ok, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} min", AuditClass.Esperado)
                : new AuditCheck("duracao", AuditStatus.Falha, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} min", AuditClass.Esperado);
        }

        private static AuditCheck CheckMissaoFechada(ReplayResult r)
        {
            // Em cenário, só é invariante com entrega bem-sucedida: pouso fora de pista mantém os
            // contratos aceitos de propósito (docs/sistemas/voo-integridade.md › pouso forçado).
            bool delivered = r.Finished && r.Outcome is { Success: true };
            AuditClass cls = (!r.HasScenario || delivered) ? AuditClass.Invariante : AuditClass.Esperado;

            if (r.After == null)
            {
                return new AuditCheck("missao_fechada", AuditStatus.Falha, "Missão removida ou !IsAccepted", "Snapshot nulo", string.Empty, cls);
            }

            bool closed = !r.After.MissionExists || !r.After.MissionIsAccepted;
            string observed = !r.After.MissionExists
                ? "Removida (concluída)"
                : r.After.MissionIsAccepted
                    ? "Ainda aceita"
                    : "Devolvida ao quadro (!IsAccepted)";

            return closed
                ? new AuditCheck("missao_fechada", AuditStatus.Ok, "Removida ou !IsAccepted", observed, string.Empty, cls)
                : new AuditCheck("missao_fechada", AuditStatus.Falha, "Removida ou !IsAccepted", observed, "A missão continuou marcada como aceita após o pouso.", cls);
        }

        private static AuditCheck CheckXp(ReplayResult r)
        {
            AuditClass cls = (!r.HasScenario || r.Finished) ? AuditClass.Invariante : AuditClass.Esperado;

            if (r.Before == null || r.After == null || r.Outcome == null)
            {
                return new AuditCheck("xp", AuditStatus.Falha, "Delta XP = Outcome.XP e TotalHours subiu", "Dados ausentes", string.Empty, cls);
            }

            int deltaXp = r.After.ExperiencePoints - r.Before.ExperiencePoints;
            double deltaHours = r.After.TotalHours - r.Before.TotalHours;
            bool ok = deltaXp == r.Outcome.XP && deltaHours > 0.0;

            string expected = $"+{r.Outcome.XP} XP e ΔHoras > 0";
            string observed = $"+{deltaXp} XP, ΔHoras = {deltaHours.ToString("F4", PtBr)} h";

            return ok
                ? new AuditCheck("xp", AuditStatus.Ok, expected, observed, string.Empty, cls)
                : new AuditCheck("xp", AuditStatus.Falha, expected, observed, deltaXp != r.Outcome.XP ? "XP gravado diverge do Outcome." : "TotalHours do piloto não subiu.", cls);
        }

        private static AuditCheck CheckHorasAviao(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("horas_aviao", AuditStatus.Falha, "AirframeHours subiu ≈ horas do voo", "Dados ausentes", string.Empty, AuditClass.Esperado);
            }

            double deltaAirframe = r.After.AirframeHours - r.Before.AirframeHours;
            double flightHours = r.After.Flights.Count == 1
                ? r.After.Flights[0].DurationHours
                : Math.Max(0.0, r.VirtualFlightSeconds - r.PausedSeconds) / 3600.0;

            double diff = Math.Abs(deltaAirframe - flightHours);
            double tol = Math.Max(1e-6, flightHours * 0.20);
            bool ok = deltaAirframe > 0.0 && diff <= tol;

            string expected = $"{flightHours.ToString("F4", PtBr)} h (±20%)";
            string observed = $"{deltaAirframe.ToString("F4", PtBr)} h";

            return ok
                ? new AuditCheck("horas_aviao", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Esperado)
                : new AuditCheck("horas_aviao", AuditStatus.Falha, expected, observed, deltaAirframe <= 0.0 ? "AirframeHours não subiu." : $"Diferença de {diff.ToString("F4", PtBr)} h.", AuditClass.Esperado);
        }

        private static AuditCheck CheckPousos(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("pousos", AuditStatus.Falha, "LandingsCount subiu >= 1", "Dados ausentes", string.Empty, AuditClass.Esperado);
            }

            int delta = r.After.LandingsCount - r.Before.LandingsCount;
            return delta >= 1
                ? new AuditCheck("pousos", AuditStatus.Ok, ">= +1", $"+{delta} ({r.Before.LandingsCount} → {r.After.LandingsCount})", string.Empty, AuditClass.Esperado)
                : new AuditCheck("pousos", AuditStatus.Falha, ">= +1", $"+{delta} ({r.Before.LandingsCount} → {r.After.LandingsCount})", "Contagem de pousos não aumentou.", AuditClass.Esperado);
        }

        private static AuditCheck CheckPecasSaude(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("pecas_saude", AuditStatus.Falha, "Nenhuma peça com Health maior depois", "Dados ausentes", string.Empty, AuditClass.Invariante);
            }

            var increased = new List<string>();
            foreach (var (id, beforePart) in r.Before.Parts)
            {
                if (r.After.Parts.TryGetValue(id, out var afterPart) && afterPart.Health > beforePart.Health + HealthTolerance)
                {
                    increased.Add($"{beforePart.PartId}: {beforePart.Health.ToString("F2", PtBr)} → {afterPart.Health.ToString("F2", PtBr)}");
                }
            }

            return increased.Count == 0
                ? new AuditCheck("pecas_saude", AuditStatus.Ok, "Saúde não aumentou", "OK", $"{r.After.Parts.Count} peça(s) verificada(s)", AuditClass.Invariante)
                : new AuditCheck("pecas_saude", AuditStatus.Falha, "Saúde não aumentou", $"{increased.Count} peça(s) aumentou(aram)", string.Join("; ", increased.Take(5)), AuditClass.Invariante);
        }

        private static AuditCheck CheckPecasHoras(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("pecas_horas", AuditStatus.Falha, "Horas/ciclos não caíram e >= 1 hora subiu", "Dados ausentes", string.Empty, AuditClass.Esperado);
            }

            if (r.Before.Parts.Count == 0)
            {
                return new AuditCheck("pecas_horas", AuditStatus.Falha, "Peças provisionadas e horas incrementadas", "0 peças antes", "Nenhuma peça encontrada no banco.", AuditClass.Esperado);
            }

            var regressed = new List<string>();
            int hoursIncreased = 0;

            foreach (var (id, beforePart) in r.Before.Parts)
            {
                if (!r.After.Parts.TryGetValue(id, out var afterPart)) continue;

                if (afterPart.HoursSinceReplacement < beforePart.HoursSinceReplacement - HealthTolerance)
                {
                    regressed.Add($"{beforePart.PartId} horas {beforePart.HoursSinceReplacement:F3}→{afterPart.HoursSinceReplacement:F3}");
                }
                if (afterPart.CyclesSinceReplacement < beforePart.CyclesSinceReplacement)
                {
                    regressed.Add($"{beforePart.PartId} ciclos {beforePart.CyclesSinceReplacement}→{afterPart.CyclesSinceReplacement}");
                }
                if (afterPart.HoursSinceReplacement > beforePart.HoursSinceReplacement + HealthTolerance)
                {
                    hoursIncreased++;
                }
            }

            bool ok = regressed.Count == 0 && hoursIncreased > 0;
            string observed = $"{hoursIncreased} peça(s) com horas maiores, {regressed.Count} regressão(ões)";
            string detail = regressed.Count > 0
                ? string.Join("; ", regressed.Take(5))
                : hoursIncreased == 0 ? "Nenhuma peça acumulou horas de voo." : string.Empty;

            return ok
                ? new AuditCheck("pecas_horas", AuditStatus.Ok, "Sem regressão e >= 1 peça com +horas", observed, detail, AuditClass.Esperado)
                : new AuditCheck("pecas_horas", AuditStatus.Falha, "Sem regressão e >= 1 peça com +horas", observed, detail, AuditClass.Esperado);
        }

        private static AuditCheck CheckPecasContagem(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck("pecas_contagem", AuditStatus.Aviso, "Mesmo conjunto de Ids de peças", "Dados ausentes", string.Empty, AuditClass.Invariante);
            }

            bool same = r.Before.Parts.Count == r.After.Parts.Count &&
                        r.Before.Parts.Keys.All(r.After.Parts.ContainsKey);

            return same
                ? new AuditCheck("pecas_contagem", AuditStatus.Ok, $"{r.Before.Parts.Count} peças (mesmos Ids)", $"{r.After.Parts.Count} peças", string.Empty, AuditClass.Invariante)
                : new AuditCheck("pecas_contagem", AuditStatus.Aviso, $"{r.Before.Parts.Count} peças (mesmos Ids)", $"{r.After.Parts.Count} peças", "O conjunto de Ids de peças mudou durante o voo.", AuditClass.Invariante);
        }

        private static AuditCheck CheckLocal(ReplayResult r)
        {
            if (r.After == null)
            {
                return new AuditCheck("local", AuditStatus.Falha, "Piloto == Avião == Destino esperado", "Dados ausentes", string.Empty, AuditClass.Esperado);
            }

            string pilotIcao = r.After.PilotAirportIcao;
            string acIcao = r.After.AircraftLocationIcao;
            string expectedDest = r.Prepared?.ExpectedDestinationIcao ?? string.Empty;

            bool samePilotAircraft = string.Equals(pilotIcao, acIcao, StringComparison.OrdinalIgnoreCase);
            bool matchesExpected = string.Equals(pilotIcao, expectedDest, StringComparison.OrdinalIgnoreCase);

            string observed = $"Piloto={pilotIcao}, Avião={acIcao}";
            if (!samePilotAircraft)
            {
                return new AuditCheck("local", AuditStatus.Falha, expectedDest, observed, "Piloto e aeronave terminaram em aeroportos diferentes.", AuditClass.Esperado);
            }

            if (!matchesExpected)
            {
                return new AuditCheck("local", AuditStatus.Aviso, expectedDest, observed, $"Local final ({pilotIcao}) difere do destino esperado ({expectedDest}).", AuditClass.Esperado);
            }

            return new AuditCheck("local", AuditStatus.Ok, expectedDest, observed, string.Empty, AuditClass.Esperado);
        }

        private static AuditCheck CheckCombustivelHangar(ReplayResult r)
        {
            if (r.After == null)
            {
                return new AuditCheck("combustivel_hangar", AuditStatus.Falha, "FuelAmount ≈ combustível final a bordo", "Dados ausentes", string.Empty, AuditClass.Esperado);
            }

            double tol = Math.Max(1.0, r.FinalOnboardFuelGallons * 0.02);
            double diff = Math.Abs(r.After.FuelAmount - r.FinalOnboardFuelGallons);

            string expected = $"{r.FinalOnboardFuelGallons.ToString("F1", PtBr)} gal (±{tol.ToString("F1", PtBr)})";
            string observed = $"{r.After.FuelAmount.ToString("F1", PtBr)} gal";

            return diff <= tol
                ? new AuditCheck("combustivel_hangar", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Esperado)
                : new AuditCheck("combustivel_hangar", AuditStatus.Falha, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} gal", AuditClass.Esperado);
        }

        private static AuditCheck CheckBlackbox(ReplayResult r)
        {
            if (string.IsNullOrWhiteSpace(r.BlackboxPath) || !File.Exists(r.BlackboxPath))
            {
                return new AuditCheck("blackbox", AuditStatus.Falha, "Blackbox existe com > 10 linhas", "Não encontrado", r.BlackboxPath ?? "(nulo)", AuditClass.Invariante);
            }

            int lineCount = CountLinesShared(r.BlackboxPath);
            return lineCount > 10
                ? new AuditCheck("blackbox", AuditStatus.Ok, "> 10 linhas", $"{lineCount} linhas", Path.GetFileName(r.BlackboxPath), AuditClass.Invariante)
                : new AuditCheck("blackbox", AuditStatus.Falha, "> 10 linhas", $"{lineCount} linhas", Path.GetFileName(r.BlackboxPath), AuditClass.Invariante);
        }

        private static AuditCheck CheckErrosApp(ReplayResult r)
        {
            if (string.IsNullOrWhiteSpace(r.AppErrorsNewText))
            {
                return new AuditCheck("erros_app", AuditStatus.Ok, "Nenhuma linha nova em app-errors.log", "Vazio", string.Empty, AuditClass.Invariante);
            }

            var lines = r.AppErrorsNewText
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Take(5)
                .ToList();

            return new AuditCheck("erros_app", AuditStatus.Falha, "Nenhuma linha nova em app-errors.log", $"{lines.Count}+ linha(s) nova(s)", string.Join(" | ", lines), AuditClass.Invariante);
        }

        private static AuditCheck CheckAlertasErro(ReplayResult r)
        {
            var critical = r.Alerts
                .Where(a => a.StartsWith("[CRÍTICO]", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return critical.Count == 0
                ? new AuditCheck("alertas_erro", AuditStatus.Ok, "0 alertas [CRÍTICO]", "0", string.Empty, AuditClass.Invariante)
                : new AuditCheck("alertas_erro", AuditStatus.Aviso, "0 alertas [CRÍTICO]", $"{critical.Count}", string.Join(" | ", critical), AuditClass.Invariante);
        }

        private static void AddChaosChecks(ReplayResult r, List<AuditCheck> checks)
        {
            var seen = new HashSet<ChaosKind>();
            foreach (var chaos in r.ActiveChaos)
            {
                if (!seen.Add(chaos.Kind)) continue;

                switch (chaos.Kind)
                {
                    case ChaosKind.FuelZero:
                    {
                        bool ended = r.Finished || r.TotalLoss;
                        bool noAppErrors = string.IsNullOrWhiteSpace(r.AppErrorsNewText);
                        bool ok = ended && noAppErrors;
                        string obs = $"Finished={r.Finished}, TotalLoss={r.TotalLoss}, AppErrors={(noAppErrors ? "0" : "novo")}";
                        checks.Add(new AuditCheck(
                            "cenario_fuelzero",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            "Voo termina (Finished ou TotalLoss) sem erros",
                            obs,
                            ok ? string.Empty : "Voo não encerrou ou gerou erro em app-errors.log.",
                            AuditClass.Invariante));
                        break;
                    }
                    case ChaosKind.Teleport:
                    {
                        var inv = r.Alerts.Where(a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase)).ToList();
                        bool ok = inv.Count > 0;
                        checks.Add(new AuditCheck(
                            "cenario_teleport",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            "Alerta VOO INVALIDADO",
                            ok ? $"{inv.Count} alerta(s)" : "Nenhum alerta",
                            ok ? inv[0] : "Teletransporte não disparou alerta VOO INVALIDADO.",
                            AuditClass.Invariante));
                        break;
                    }
                    case ChaosKind.SlewAir:
                    {
                        var inv = r.Alerts.Where(a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase)).ToList();
                        bool ok = inv.Count > 0;
                        checks.Add(new AuditCheck(
                            "cenario_slewair",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            "Alerta VOO INVALIDADO",
                            ok ? $"{inv.Count} alerta(s)" : "Nenhum alerta",
                            ok ? inv[0] : "Slew no ar não disparou alerta VOO INVALIDADO.",
                            AuditClass.Invariante));
                        break;
                    }
                    case ChaosKind.Pause:
                    {
                        bool success = r.Finished && r.Outcome?.Success == true;
                        bool hasFlight = r.After?.Flights.Count == 1;
                        double flightMin = hasFlight ? r.After!.Flights[0].DurationHours * 60.0 : 0.0;
                        double expectedMin = Math.Max(0.0, (r.VirtualFlightSeconds - r.PausedSeconds) / 60.0);
                        double diff = Math.Abs(flightMin - expectedMin);
                        bool durOk = hasFlight && diff <= 1.0;
                        bool ok = success && durOk;

                        checks.Add(new AuditCheck(
                            "cenario_pause",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            $"Success=true e duração ≈ {expectedMin.ToString("F1", PtBr)} min (±1,0)",
                            $"Success={r.Outcome?.Success}, Flights={r.After?.Flights.Count ?? 0}, Dur={flightMin.ToString("F1", PtBr)} min",
                            ok ? $"Pausa={r.PausedSeconds:F0}s descontada (diff={diff:F2} min)" : "Pausa alterou sucesso ou duração além de ±1 min.",
                            AuditClass.Invariante));
                        break;
                    }
                    case ChaosKind.Ctd:
                    {
                        var ctd = r.CtdRecovery;
                        if (ctd == null)
                        {
                            checks.Add(new AuditCheck("cenario_ctd_voos", AuditStatus.Falha, "0 linhas novas em Flights", "Sem dados CTD", "CtdRecovery ausente.", AuditClass.Invariante));
                            checks.Add(new AuditCheck("cenario_ctd_missao", AuditStatus.Falha, "Missão existe e aceita", "Sem dados CTD", "CtdRecovery ausente.", AuditClass.Invariante));
                            checks.Add(new AuditCheck("cenario_ctd_reinicio", AuditStatus.Falha, "StartMonitoring=true sem exceção", "Sem dados CTD", "CtdRecovery ausente.", AuditClass.Invariante));
                            break;
                        }

                        checks.Add(new AuditCheck(
                            "cenario_ctd_voos",
                            ctd.NewFlightsCount == 0 ? AuditStatus.Ok : AuditStatus.Falha,
                            "0 linhas novas em Flights",
                            ctd.NewFlightsCount.ToString(CultureInfo.InvariantCulture),
                            ctd.NewFlightsCount == 0 ? string.Empty : "Voo parcial foi gravado antes do CTD.",
                            AuditClass.Invariante));

                        bool missionOk = ctd.MissionStillExists && ctd.MissionStillAccepted;
                        checks.Add(new AuditCheck(
                            "cenario_ctd_missao",
                            missionOk ? AuditStatus.Ok : AuditStatus.Falha,
                            "Missão existe e IsAccepted=true",
                            $"Exists={ctd.MissionStillExists}, IsAccepted={ctd.MissionStillAccepted}",
                            missionOk ? string.Empty : "Missão foi perdida ou fechada no CTD.",
                            AuditClass.Invariante));

                        bool restartOk = ctd.RestartSucceeded && string.IsNullOrWhiteSpace(ctd.ExceptionMessage);
                        string detail = !string.IsNullOrWhiteSpace(ctd.ExceptionMessage)
                            ? $"Exceção: {ctd.ExceptionMessage}"
                            : ctd.RestartAlerts.Count > 0
                                ? string.Join(" | ", ctd.RestartAlerts)
                                : string.Empty;
                        // O piloto de teste reinjeta o estado inicial do simulador, mas o app já gravou no
                        // hangar o combustível gasto até o corte: a divergência só de combustível é esperada
                        // se o hangar ficou entre 0 e o valor inicial (o piloto real acertaria no EFB).
                        bool onlyFuelDivergence = !restartOk
                            && string.IsNullOrWhiteSpace(ctd.ExceptionMessage)
                            && ctd.RestartAlerts.Count > 0
                            && ctd.RestartAlerts.All(a => a.Contains("COMBUSTÍVEL DIVERGENTE", StringComparison.Ordinal));
                        bool hangarFuelSane = r.Before != null && r.After != null
                            && r.After.FuelAmount >= 0.0
                            && r.After.FuelAmount <= r.Before.FuelAmount + 0.05;
                        var restartStatus = restartOk
                            ? AuditStatus.Ok
                            : onlyFuelDivergence && hangarFuelSane ? AuditStatus.Aviso : AuditStatus.Falha;
                        if (restartStatus == AuditStatus.Aviso)
                        {
                            detail = $"Só combustível divergente (hangar {r.Before!.FuelAmount:F1} → {r.After!.FuelAmount:F1} gal, consumo gravado antes do corte). {detail}";
                        }
                        checks.Add(new AuditCheck(
                            "cenario_ctd_reinicio",
                            restartStatus,
                            "StartMonitoring=true sem exceção",
                            $"Restart={ctd.RestartSucceeded}",
                            detail,
                            AuditClass.Invariante));
                        break;
                    }
                }
            }
        }

        private static int CountLinesShared(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            int count = 0;
            while (reader.ReadLine() != null)
            {
                count++;
            }
            return count;
        }
    }
}
