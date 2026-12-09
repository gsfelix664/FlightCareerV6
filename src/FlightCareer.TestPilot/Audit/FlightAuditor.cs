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
        private const double MoneyTolerance = 0.005;
        private const double HoursTolerance = 1e-7;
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
            checks.Add(CheckContratoPagoUmaVez(r));
            checks.Add(CheckContratoFalho(r));
            checks.Add(CheckXp(r));
            checks.Add(CheckHorimetroLogbook(r));
            checks.Add(CheckPousos(r));
            checks.Add(CheckPecasSaude(r));
            checks.Add(CheckPecasHoras(r));
            checks.Add(CheckPecasContagem(r));
            checks.Add(CheckPecasLimites(r));
            checks.Add(CheckCustoManutencao(r));
            checks.Add(CheckLocal(r));
            checks.Add(CheckCombustivelHangar(r));
            checks.Add(CheckCombustivelPago(r));
            checks.Add(CheckBlackbox(r));
            checks.Add(CheckDesfecho(r));
            checks.Add(CheckErrosApp(r));
            checks.Add(CheckAlertasErro(r));

            if (r.ExpectedOutcome == ExpectedOutcome.Perda)
            {
                checks.Add(CheckAcidente(r));
            }

            if (r.HasScenario)
            {
                AddChaosChecks(r, checks);
            }

            if (r.Route is { HasAny: true })
            {
                AddRouteChecks(r, checks);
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
            string lastStatus = r.StatusLog.Count > 0 ? r.StatusLog[^1].Status : "(sem status)";
            string observed = r.Finished && !r.Cancelled && r.Outcome != null
                ? "Finalizado"
                : r.Cancelled
                    ? "Cancelado"
                    : r.TotalLoss
                        ? "Perda total"
                        : "Não finalizado";

            if (r.ExpectedOutcome == ExpectedOutcome.Perda)
            {
                bool lossOk = r.TotalLoss && r.Outcome == null && !r.Cancelled;
                return lossOk
                    ? new AuditCheck("fim", AuditStatus.Ok, "Perda total", observed, lastStatus, AuditClass.Esperado)
                    : new AuditCheck("fim", AuditStatus.Falha, "Perda total", observed, $"Último status: {lastStatus}", AuditClass.Esperado);
            }

            bool ok = r.Finished && !r.Cancelled && r.Outcome != null;
            return ok
                ? new AuditCheck("fim", AuditStatus.Ok, "Voo finalizado com Outcome", observed, lastStatus, AuditClass.Esperado)
                : new AuditCheck("fim", AuditStatus.Falha, "Voo finalizado com Outcome", observed, $"Último status: {lastStatus}", AuditClass.Esperado);
        }

        private static AuditCheck CheckResultado(ReplayResult r)
        {
            if (r.ExpectedOutcome == ExpectedOutcome.Perda)
            {
                return r.Outcome == null
                    ? new AuditCheck("resultado", AuditStatus.Ok, "Outcome nulo", "Outcome nulo", string.Empty, AuditClass.Esperado)
                    : new AuditCheck("resultado", AuditStatus.Falha, "Outcome nulo", $"Outcome presente (Success={r.Outcome.Success})", r.Outcome.Message ?? string.Empty, AuditClass.Esperado);
            }

            if (r.ExpectedOutcome == ExpectedOutcome.Forcado)
            {
                if (r.Outcome == null)
                {
                    return new AuditCheck("resultado", AuditStatus.Falha, "Outcome.Success = false", "Outcome nulo", "Voo não gerou FlightOutcome.", AuditClass.Esperado);
                }

                return !r.Outcome.Success
                    ? new AuditCheck("resultado", AuditStatus.Ok, "Outcome.Success = false", "Success = false", r.Outcome.Message ?? string.Empty, AuditClass.Esperado)
                    : new AuditCheck("resultado", AuditStatus.Falha, "Outcome.Success = false", "Success = true", r.Outcome.Message ?? string.Empty, AuditClass.Esperado);
            }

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

            if (!double.IsFinite(r.Before.Balance) ||
                !double.IsFinite(r.After.Balance) ||
                r.After.Transactions.Any(t => !double.IsFinite(t.Amount)))
            {
                return new AuditCheck("saldo", AuditStatus.Falha, "Valores finitos", "Não finito", "Saldo ou lançamento não finito (NaN/Infinity).", AuditClass.Invariante);
            }

            double balanceDelta = r.After.Balance - r.Before.Balance;
            double txNet = r.After.Transactions.Sum(t => t.Type == TransactionType.Expense ? -t.Amount : t.Amount);
            double diff = Math.Abs(balanceDelta - txNet);

            string expected = txNet.ToString("F2", PtBr);
            string observed = balanceDelta.ToString("F2", PtBr);

            return diff < MoneyTolerance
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
            double virtualMin = ActiveGameMinutes(r);
            double diff = Math.Abs(flightMin - virtualMin);
            double tol = r.PausedSeconds > 0.0 ? 1.0 : Math.Max(1.0, virtualMin * 0.10);

            string expected = $"{virtualMin.ToString("F1", PtBr)} min (±{tol.ToString("F1", PtBr)})";
            string observed = $"{flightMin.ToString("F1", PtBr)} min";

            return diff <= tol
                ? new AuditCheck("duracao", AuditStatus.Ok, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} min", AuditClass.Esperado)
                : new AuditCheck("duracao", AuditStatus.Falha, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} min", AuditClass.Esperado);
        }

        /// <summary>
        /// Duração esperada no logbook: tempo de jogo do voo ativo (com SIMULATION RATE, sem pausas).
        /// Sem a soma do runner (resultados antigos), cai no relógio virtual menos as pausas.
        /// </summary>
        internal static double ActiveGameMinutes(ReplayResult r) =>
            r.SimFlightSeconds > 0.0
                ? r.SimFlightSeconds / 60.0
                : Math.Max(0.0, r.VirtualFlightSeconds - r.PausedSeconds) / 60.0;

        private static AuditCheck CheckMissaoFechada(ReplayResult r)
        {
            // Em cenário, só é invariante com entrega bem-sucedida: pouso fora de pista mantém os
            // contratos aceitos de propósito (docs/sistemas/voo-integridade.md › pouso forçado).
            // Entrega = pouso no destino do contrato; pouso em outro aeródromo mantém o contrato aceito
            // ("acompanha o avião", FlightService), como na missão sorteada do fuzz (--mission-pick aleatoria).
            string missionDest = r.Prepared?.MissionDestinationIcao ?? string.Empty;
            bool atMissionDest = missionDest.Length == 0
                || string.Equals(r.Outcome?.Destination, missionDest, StringComparison.OrdinalIgnoreCase);
            bool delivered = r.Finished && r.Outcome is { Success: true } && atMissionDest;
            AuditClass cls = (!r.HasScenario || delivered) ? AuditClass.Invariante : AuditClass.Esperado;

            if (r.After == null)
            {
                return new AuditCheck("missao_fechada", AuditStatus.Falha, "Missão removida ou !IsAccepted", "Snapshot nulo", string.Empty, cls);
            }

            // Pouso fora de pista no destino: entrega por terra só quando o contrato permite
            // (ContractLifecycle.CanCompleteOffFieldByGround); os dois desfechos são válidos.
            if (r.Finished && r.Outcome is { IsOffFieldLanding: true } && missionDest.Length > 0 && atMissionDest)
            {
                string offObs = !r.After.MissionExists ? "Removida (entregue por terra)" : r.After.MissionIsAccepted ? "Ainda aceita" : "Devolvida ao quadro (!IsAccepted)";
                return new AuditCheck("missao_fechada", AuditStatus.Ok, $"Pouso fora de pista com transporte até o destino {missionDest}", offObs, string.Empty, cls);
            }

            // Pouso em outro aeródromo, ou fora de pista com transporte até outro aeródromo: o contrato
            // continua aceito e acompanha o avião (FlightService).
            if (r.Finished && r.Outcome != null && !atMissionDest)
            {
                bool follows = r.After.MissionExists && r.After.MissionIsAccepted;
                string obs = follows ? "Ainda aceita" : (r.After.MissionExists ? "Devolvida ao quadro (!IsAccepted)" : "Removida");
                return new AuditCheck(
                    "missao_fechada",
                    follows ? AuditStatus.Ok : AuditStatus.Falha,
                    $"Pouso em {r.Outcome.Destination}, fora do destino {missionDest}: contrato continua aceito",
                    obs,
                    follows ? string.Empty : "Contrato fechado sem pouso no destino.",
                    cls);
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

        private static AuditCheck CheckContratoPagoUmaVez(ReplayResult r)
        {
            if (r.After == null)
            {
                return new AuditCheck("contrato_pago_uma_vez", AuditStatus.Aviso, "Sem pagamento duplicado nem missão ainda aceita após pagamento", "Sem snapshot final", "sem foto final", AuditClass.Invariante);
            }

            bool anyDuplicate = r.After.PaymentCountsForNewMissionTx.Any(kv => kv.Value > 1);
            string? preparedId = r.Prepared?.MissionId.ToString();
            bool newPaymentForPrepared = preparedId != null
                ? r.After.Transactions.Any(t =>
                    t.Type == TransactionType.Income &&
                    string.Equals(t.Category, "Missão", StringComparison.Ordinal) &&
                    string.Equals(t.RelatedMissionId, preparedId, StringComparison.OrdinalIgnoreCase)) ||
                  (r.After.PaymentCountsForNewMissionTx.TryGetValue(preparedId, out int preparedCount) && preparedCount > 0)
                : r.After.PaymentCountsForNewMissionTx.Values.Any(v => v > 0);

            bool paidAndStillAccepted = newPaymentForPrepared && r.After.MissionExists && r.After.MissionIsAccepted;
            int maxCount = Math.Max(
                r.After.MissionPaymentsInDb,
                r.After.PaymentCountsForNewMissionTx.Values.DefaultIfEmpty(0).Max());

            string observed = $"pagamentos da missão no banco: {maxCount}";
            if (anyDuplicate)
            {
                return new AuditCheck("contrato_pago_uma_vez", AuditStatus.Falha, "No máximo 1 pagamento por missão", observed, "Contrato com mais de 1 pagamento no banco.", AuditClass.Invariante);
            }

            if (paidAndStillAccepted)
            {
                return new AuditCheck("contrato_pago_uma_vez", AuditStatus.Falha, "Missão fechada ao pagar", observed, "Contrato recebeu pagamento mas continua aceito.", AuditClass.Invariante);
            }

            return new AuditCheck("contrato_pago_uma_vez", AuditStatus.Ok, "No máximo 1 pagamento e missão fechada ao pagar", observed, string.Empty, AuditClass.Invariante);
        }

        private static AuditCheck CheckContratoFalho(ReplayResult r)
        {
            bool isFailed = r.TotalLoss ||
                            r.Cancelled ||
                            r.Alerts.Any(a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase));

            if (!isFailed)
            {
                return new AuditCheck("contrato_falho", AuditStatus.Ok, "Contrato falho não paga nem avança escala", "não se aplica", string.Empty, AuditClass.Invariante);
            }

            if (r.After == null)
            {
                return new AuditCheck("contrato_falho", AuditStatus.Aviso, "Contrato falho não paga nem avança escala", "Sem snapshot final", "sem foto final", AuditClass.Invariante);
            }

            string? preparedId = r.Prepared?.MissionId.ToString();
            int newPayments = r.After.Transactions.Count(t =>
                t.Type == TransactionType.Income &&
                string.Equals(t.Category, "Missão", StringComparison.Ordinal) &&
                (preparedId == null
                    ? !string.IsNullOrWhiteSpace(t.RelatedMissionId)
                    : string.Equals(t.RelatedMissionId, preparedId, StringComparison.OrdinalIgnoreCase)));

            int stopsBefore = r.Before?.MissionCompletedStops ?? 0;
            int stopsAfter = r.After.MissionCompletedStops;
            string observed = $"pagamentos novos={newPayments}, missão existe={(r.After.MissionExists ? "Sim" : "Não")}, escalas {stopsBefore}→{stopsAfter}";

            bool fail = newPayments > 0 || !r.After.MissionExists || stopsAfter > stopsBefore;
            if (!fail)
            {
                return new AuditCheck("contrato_falho", AuditStatus.Ok, "0 pagamentos, missão preservada, sem avanço de escala", observed, string.Empty, AuditClass.Invariante);
            }

            var reasons = new List<string>();
            if (newPayments > 0) reasons.Add($"{newPayments} pagamento(s) novo(s)");
            if (!r.After.MissionExists) reasons.Add("missão removida");
            if (stopsAfter > stopsBefore) reasons.Add($"escala avançou ({stopsBefore}→{stopsAfter})");

            return new AuditCheck("contrato_falho", AuditStatus.Falha, "0 pagamentos, missão preservada, sem avanço de escala", observed, string.Join("; ", reasons), AuditClass.Invariante);
        }

        private static AuditCheck CheckXp(ReplayResult r)
        {
            AuditClass cls = (!r.HasScenario || r.Finished) ? AuditClass.Invariante : AuditClass.Esperado;

            if (r.ExpectedOutcome == ExpectedOutcome.Perda)
            {
                if (r.Before == null || r.After == null)
                {
                    return new AuditCheck("xp", AuditStatus.Falha, "ΔXP = 0 e ΔHoras > 0", "Dados ausentes", string.Empty, cls);
                }

                int lossDeltaXp = r.After.ExperiencePoints - r.Before.ExperiencePoints;
                double lossDeltaHours = r.After.TotalHours - r.Before.TotalHours;
                bool lossOk = lossDeltaXp == 0 && lossDeltaHours > 0.0;

                string lossExpected = "ΔXP = 0 e ΔHoras > 0";
                string lossObserved = $"+{lossDeltaXp} XP, ΔHoras = {lossDeltaHours.ToString("F4", PtBr)} h";

                return lossOk
                    ? new AuditCheck("xp", AuditStatus.Ok, lossExpected, lossObserved, string.Empty, cls)
                    : new AuditCheck("xp", AuditStatus.Falha, lossExpected, lossObserved, lossDeltaXp != 0 ? "XP mudou em perda total." : "TotalHours do piloto não subiu.", cls);
            }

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

        private static AuditCheck CheckHorimetroLogbook(ReplayResult r)
        {
            if (r.After == null)
            {
                return new AuditCheck("horimetro_logbook", AuditStatus.Aviso, "Δhorímetro = Δpiloto = Σ logbook", "Sem snapshot final", "sem foto final", AuditClass.Invariante);
            }

            if (r.Before == null)
            {
                return new AuditCheck("horimetro_logbook", AuditStatus.Falha, "Snapshots antes/depois disponíveis", "Before ausente", "Before não capturado.", AuditClass.Invariante);
            }

            if (!double.IsFinite(r.Before.AirframeHours) ||
                !double.IsFinite(r.After.AirframeHours) ||
                !double.IsFinite(r.Before.TotalHours) ||
                !double.IsFinite(r.After.TotalHours) ||
                r.After.Flights.Any(f => !double.IsFinite(f.DurationHours)))
            {
                return new AuditCheck("horimetro_logbook", AuditStatus.Falha, "Valores finitos", "Não finito", "AirframeHours, TotalHours ou DurationHours não finito.", AuditClass.Invariante);
            }

            double deltaAirframe = r.After.AirframeHours - r.Before.AirframeHours;
            double deltaTotalHours = r.After.TotalHours - r.Before.TotalHours;
            double sumH = r.After.Flights.Sum(f => f.DurationHours);

            if (!double.IsFinite(deltaAirframe) || !double.IsFinite(deltaTotalHours) || !double.IsFinite(sumH))
            {
                return new AuditCheck("horimetro_logbook", AuditStatus.Falha, "Valores finitos", "Não finito", "Diferença ou soma de horas não finita.", AuditClass.Invariante);
            }

            string observed = $"Δhorímetro={deltaAirframe.ToString("F6", PtBr)} h, Δpiloto={deltaTotalHours.ToString("F6", PtBr)} h, logbook={sumH.ToString("F6", PtBr)} h";

            if (r.After.Flights.Count == 0)
            {
                bool ok = Math.Abs(deltaAirframe) <= HoursTolerance && Math.Abs(deltaTotalHours) <= HoursTolerance;
                return ok
                    ? new AuditCheck("horimetro_logbook", AuditStatus.Ok, "0 h (0 voos novos)", observed, string.Empty, AuditClass.Invariante)
                    : new AuditCheck("horimetro_logbook", AuditStatus.Falha, "0 h (0 voos novos)", observed, "Horímetro ou horas do piloto mudaram sem voo novo no logbook.", AuditClass.Invariante);
            }

            if (r.TotalLoss)
            {
                bool ok = Math.Abs(deltaTotalHours - sumH) <= HoursTolerance;
                string expectedLoss = $"Δpiloto = {sumH.ToString("F6", PtBr)} h";
                return ok
                    ? new AuditCheck("horimetro_logbook", AuditStatus.Ok, expectedLoss, observed, "perda total: horímetro não exigido", AuditClass.Invariante)
                    : new AuditCheck("horimetro_logbook", AuditStatus.Falha, expectedLoss, observed, "TotalHours do piloto diverge da soma do logbook em perda total.", AuditClass.Invariante);
            }

            bool match = Math.Abs(deltaAirframe - sumH) <= HoursTolerance && Math.Abs(deltaTotalHours - sumH) <= HoursTolerance;
            string expected = $"Δhorímetro = Δpiloto = {sumH.ToString("F6", PtBr)} h";
            return match
                ? new AuditCheck("horimetro_logbook", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Invariante)
                : new AuditCheck("horimetro_logbook", AuditStatus.Falha, expected, observed, "Horímetro ou TotalHours diverge do tempo do logbook.", AuditClass.Invariante);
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

        private static AuditCheck CheckPecasLimites(ReplayResult r)
        {
            if (r.After == null)
            {
                return new AuditCheck("pecas_limites", AuditStatus.Aviso, "Saúde/condições em [0, 100] e contadores >= 0", "Sem snapshot final", "sem foto final", AuditClass.Invariante);
            }

            var afterViolations = CollectLimitViolations(r.After);
            if (afterViolations.Count == 0)
            {
                return new AuditCheck(
                    "pecas_limites",
                    AuditStatus.Ok,
                    "Saúde/condições em [0, 100] e contadores >= 0",
                    "OK",
                    $"{r.After.Parts.Count} peça(s), {r.After.Components.Count} componente(s)",
                    AuditClass.Invariante);
            }

            var beforeKeys = r.Before != null
                ? CollectLimitViolations(r.Before).Select(ExtractViolationKey).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            var newViolations = afterViolations
                .Where(v => !beforeKeys.Contains(ExtractViolationKey(v)))
                .ToList();

            if (newViolations.Count == 0)
            {
                return new AuditCheck(
                    "pecas_limites",
                    AuditStatus.Aviso,
                    "Saúde/condições em [0, 100] e contadores >= 0",
                    $"{afterViolations.Count} pré-existente(s)",
                    $"já estava no banco antes do voo: {string.Join("; ", afterViolations.Take(5))}",
                    AuditClass.Invariante);
            }

            return new AuditCheck(
                "pecas_limites",
                AuditStatus.Falha,
                "Saúde/condições em [0, 100] e contadores >= 0",
                $"{newViolations.Count} violação(ões)",
                string.Join("; ", newViolations.Take(5)),
                AuditClass.Invariante);
        }

        private static AuditCheck CheckCustoManutencao(ReplayResult r)
        {
            if (r.After?.MaintenanceCost == null)
            {
                return new AuditCheck("custo_manutencao", AuditStatus.Aviso, "Custos finitos >= 0", "não calculado", "não calculado", AuditClass.Invariante);
            }

            var mc = r.After.MaintenanceCost;
            string observed = $"peças R$ {mc.PartsTotal.ToString("F2", PtBr)} ({mc.PartItems} itens), componentes R$ {mc.ComponentsTotal.ToString("F2", PtBr)}";
            var afterViolations = CollectMaintenanceViolations(mc);

            if (afterViolations.Count == 0)
            {
                return new AuditCheck("custo_manutencao", AuditStatus.Ok, "Custos finitos >= 0", observed, string.Empty, AuditClass.Invariante);
            }

            var beforeKeys = r.Before?.MaintenanceCost != null
                ? CollectMaintenanceViolations(r.Before.MaintenanceCost).Select(ExtractViolationKey).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            var newViolations = afterViolations
                .Where(v => !beforeKeys.Contains(ExtractViolationKey(v)))
                .ToList();

            if (newViolations.Count == 0)
            {
                return new AuditCheck(
                    "custo_manutencao",
                    AuditStatus.Aviso,
                    "Custos finitos >= 0",
                    observed,
                    $"já estava no banco antes do voo: {string.Join("; ", afterViolations.Take(5))}",
                    AuditClass.Invariante);
            }

            return new AuditCheck(
                "custo_manutencao",
                AuditStatus.Falha,
                "Custos finitos >= 0",
                observed,
                string.Join("; ", newViolations.Take(5)),
                AuditClass.Invariante);
        }

        private static List<string> CollectLimitViolations(CareerSnapshot s)
        {
            var violations = new List<string>();

            foreach (var p in s.Parts.Values.OrderBy(x => x.PartId, StringComparer.Ordinal).ThenBy(x => x.EngineIndex))
            {
                if (!IsInHealthRange(p.Health))
                {
                    violations.Add($"peça {p.PartId}#{p.EngineIndex} Health={FormatViolationValue(p.Health)}");
                }
                if (p.KnownHealth.HasValue && !IsInHealthRange(p.KnownHealth.Value))
                {
                    violations.Add($"peça {p.PartId}#{p.EngineIndex} KnownHealth={FormatViolationValue(p.KnownHealth.Value)}");
                }
                if (!double.IsFinite(p.HoursSinceReplacement) || p.HoursSinceReplacement < 0.0)
                {
                    violations.Add($"peça {p.PartId}#{p.EngineIndex} HoursSinceReplacement={FormatViolationValue(p.HoursSinceReplacement)}");
                }
                if (p.CyclesSinceReplacement < 0)
                {
                    violations.Add($"peça {p.PartId}#{p.EngineIndex} CyclesSinceReplacement={p.CyclesSinceReplacement}");
                }
            }

            foreach (var c in s.Components.OrderBy(x => x.Kind))
            {
                if (!IsInHealthRange(c.Health))
                {
                    violations.Add($"componente {c.Kind} Health={FormatViolationValue(c.Health)}");
                }
                if (!double.IsFinite(c.HoursSinceOverhaul) || c.HoursSinceOverhaul < 0.0)
                {
                    violations.Add($"componente {c.Kind} HoursSinceOverhaul={FormatViolationValue(c.HoursSinceOverhaul)}");
                }
                if (c.CyclesSinceOverhaul < 0)
                {
                    violations.Add($"componente {c.Kind} CyclesSinceOverhaul={c.CyclesSinceOverhaul}");
                }
            }

            CheckConditionRange("Engine", s.Conditions.Engine, violations);
            CheckConditionRange("Tires", s.Conditions.Tires, violations);
            CheckConditionRange("Airframe", s.Conditions.Airframe, violations);
            CheckConditionRange("Avionics", s.Conditions.Avionics, violations);
            CheckConditionRange("Magnetos", s.Conditions.Magnetos, violations);
            CheckConditionRange("Oil", s.Conditions.Oil, violations);

            if (!double.IsFinite(s.AirframeHours) || s.AirframeHours < 0.0)
            {
                violations.Add($"aeronave AirframeHours={FormatViolationValue(s.AirframeHours)}");
            }
            if (!double.IsFinite(s.FuelAmount) || s.FuelAmount < 0.0)
            {
                violations.Add($"aeronave FuelAmount={FormatViolationValue(s.FuelAmount)}");
            }

            return violations;
        }

        private static List<string> CollectMaintenanceViolations(MaintenanceCostSnapshot mc)
        {
            var violations = new List<string>(mc.Invalid);
            if (!double.IsFinite(mc.PartsTotal) || mc.PartsTotal < 0.0)
            {
                violations.Add($"plano peças: total={FormatViolationValue(mc.PartsTotal)}");
            }
            if (!double.IsFinite(mc.ComponentsTotal) || mc.ComponentsTotal < 0.0)
            {
                violations.Add($"componentes: total={FormatViolationValue(mc.ComponentsTotal)}");
            }
            return violations;
        }

        private static void CheckConditionRange(string name, double value, List<string> violations)
        {
            if (!IsInHealthRange(value))
            {
                violations.Add($"condição {name}={FormatViolationValue(value)}");
            }
        }

        private static bool IsInHealthRange(double value) => double.IsFinite(value) && value >= 0.0 && value <= 100.0;

        private static string FormatViolationValue(double value) => value.ToString("G", CultureInfo.InvariantCulture);

        private static string ExtractViolationKey(string violation)
        {
            int eqIdx = violation.IndexOf('=');
            int colonIdx = violation.IndexOf(':');
            int cut = eqIdx >= 0 && colonIdx >= 0
                ? Math.Min(eqIdx, colonIdx)
                : Math.Max(eqIdx, colonIdx);
            return cut >= 0 ? violation[..cut] : violation;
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

            double esperado = Math.Max(0.0, r.FinalOnboardFuelGallons - r.UnpaidFuelGallons);
            double tol = Math.Max(1.0, esperado * 0.02);
            double diff = Math.Abs(r.After.FuelAmount - esperado);

            string expected = r.UnpaidFuelGallons > 0
                ? $"{esperado.ToString("F1", PtBr)} gal (a bordo {r.FinalOnboardFuelGallons.ToString("F1", PtBr)} − não pago {r.UnpaidFuelGallons.ToString("F1", PtBr)}) (±{tol.ToString("F1", PtBr)})"
                : $"{esperado.ToString("F1", PtBr)} gal (±{tol.ToString("F1", PtBr)})";
            string observed = $"{r.After.FuelAmount.ToString("F1", PtBr)} gal";

            return diff <= tol
                ? new AuditCheck("combustivel_hangar", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Esperado)
                : new AuditCheck("combustivel_hangar", AuditStatus.Falha, expected, observed, $"Diferença: {diff.ToString("F2", PtBr)} gal", AuditClass.Esperado);
        }

        private static AuditCheck CheckCombustivelPago(ReplayResult r)
        {
            if (r.Before == null || r.After == null)
            {
                return new AuditCheck(
                    "combustivel_pago",
                    AuditStatus.Aviso,
                    "Sem ganho > tolerância sem despesa Combustível",
                    "Sem snapshot",
                    "Before ou After ausente.",
                    AuditClass.Invariante);
            }

            double ganho = r.After.FuelAmount - r.Before.FuelAmount;
            double tol = Math.Max(1.0, 0.02 * r.Before.FuelAmount);
            bool hasFuelExpense = r.After.Transactions.Any(t =>
                t.Type == TransactionType.Expense &&
                string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase));

            string expected = $"ΔFuel ≤ {tol.ToString("F1", PtBr)} gal ou despesa Combustível";
            string observed = $"ΔFuel={(ganho >= 0 ? "+" : string.Empty)}{ganho.ToString("F1", PtBr)} gal, despesa={(hasFuelExpense ? "Sim" : "Não")}";

            if (ganho <= tol || hasFuelExpense)
            {
                return new AuditCheck("combustivel_pago", AuditStatus.Ok, expected, observed, string.Empty, AuditClass.Invariante);
            }

            return new AuditCheck(
                "combustivel_pago",
                AuditStatus.Falha,
                expected,
                observed,
                $"+{ganho.ToString("F1", PtBr)} gal sem cobrança",
                AuditClass.Invariante);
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

        private static AuditCheck CheckDesfecho(ReplayResult r)
        {
            string expectedStatus = r.ExpectedOutcome switch
            {
                ExpectedOutcome.Concluido => "VOO_CONCLUIDO",
                ExpectedOutcome.Forcado => "POUSO_FORCADO",
                ExpectedOutcome.Perda => "PERDA_TOTAL_DESTRUIDA",
                _ => "VOO_CONCLUIDO"
            };

            if (string.IsNullOrWhiteSpace(r.BlackboxPath) || !File.Exists(r.BlackboxPath))
            {
                return new AuditCheck("desfecho", AuditStatus.Falha, expectedStatus, "Blackbox ausente", r.BlackboxPath ?? "(nulo)", AuditClass.Esperado);
            }

            string? actual = OriginalBlackbox.ReadFinalStatus(r.BlackboxPath);
            string fileName = Path.GetFileName(r.BlackboxPath);
            if (string.IsNullOrWhiteSpace(actual))
            {
                return new AuditCheck("desfecho", AuditStatus.Falha, expectedStatus, "(sem status final)", fileName, AuditClass.Esperado);
            }

            string trimmed = actual.Trim();
            bool ok = string.Equals(trimmed, expectedStatus, StringComparison.OrdinalIgnoreCase);
            return new AuditCheck(
                "desfecho",
                ok ? AuditStatus.Ok : AuditStatus.Falha,
                expectedStatus,
                trimmed,
                fileName,
                AuditClass.Esperado);
        }

        private static AuditCheck CheckAcidente(ReplayResult r)
        {
            const string expectedDesc = "Condições <= 0,001, 1 voo (Revenue=0, XP=0), sem transação > 0, missão devolvida";
            if (r.CtdRecovery != null)
            {
                return new AuditCheck("acidente", AuditStatus.Aviso, expectedDesc, "não se aplica: CTD antes do acidente", string.Empty, AuditClass.Invariante);
            }

            if (r.After == null)
            {
                return new AuditCheck("acidente", AuditStatus.Falha, expectedDesc, "Snapshot nulo", "Snapshot After ausente.", AuditClass.Invariante);
            }

            var reasons = new List<string>();
            const double condTol = 0.001;
            var cond = r.After.Conditions;
            if (cond.Engine > condTol || cond.Tires > condTol || cond.Airframe > condTol || cond.Avionics > condTol)
            {
                reasons.Add($"Condições acima de 0,001 (Engine={cond.Engine:F3}, Tires={cond.Tires:F3}, Airframe={cond.Airframe:F3}, Avionics={cond.Avionics:F3})");
            }

            if (r.After.Flights.Count != 1)
            {
                reasons.Add($"Voos novos={r.After.Flights.Count} (esperado 1)");
            }
            else
            {
                var f = r.After.Flights[0];
                if (Math.Abs(f.Revenue) > 1e-9 || f.XP != 0)
                {
                    reasons.Add($"Voo gravado com Revenue={f.Revenue:F2}, XP={f.XP} (esperado 0)");
                }
            }

            var positiveTx = r.After.Transactions.Where(t => t.Amount > 0.0).ToList();
            if (positiveTx.Count > 0)
            {
                reasons.Add($"{positiveTx.Count} transação(ões) com valor > 0");
            }

            if (!r.After.MissionExists || r.After.MissionIsAccepted)
            {
                reasons.Add($"Missão Exists={r.After.MissionExists}, IsAccepted={r.After.MissionIsAccepted}");
            }

            string observed = $"Cond=({cond.Engine:F1},{cond.Tires:F1},{cond.Airframe:F1},{cond.Avionics:F1}), Voos={r.After.Flights.Count}, Tx>0={positiveTx.Count}, MissãoExiste={r.After.MissionExists}, Aceita={r.After.MissionIsAccepted}";
            return reasons.Count == 0
                ? new AuditCheck("acidente", AuditStatus.Ok, expectedDesc, observed, string.Empty, AuditClass.Invariante)
                : new AuditCheck("acidente", AuditStatus.Falha, expectedDesc, observed, string.Join("; ", reasons), AuditClass.Invariante);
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
                        double expectedMin = ActiveGameMinutes(r);
                        double diff = Math.Abs(flightMin - expectedMin);
                        bool durOk = hasFlight && diff <= 1.0;
                        // A pausa sozinha não muda o resultado; com outro caos, mutação ou perda total o
                        // sucesso depende deles, e só a duração descontada é conferida.
                        bool successRequired = !r.TotalLoss
                            && r.ActiveMutations.Count == 0
                            && r.ActiveChaos.All(c => c.Kind is ChaosKind.Pause or ChaosKind.Refinish);
                        bool ok = (success || !successRequired) && durOk;

                        checks.Add(new AuditCheck(
                            "cenario_pause",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            successRequired
                                ? $"Success=true e duração ≈ {expectedMin.ToString("F1", PtBr)} min (±1,0)"
                                : $"Duração ≈ {expectedMin.ToString("F1", PtBr)} min (±1,0)",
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
                        // Pane que deixa item inoperante, registrada antes do corte, bloqueia o reinício de propósito.
                        bool onlyGroundingDefect = !restartOk
                            && string.IsNullOrWhiteSpace(ctd.ExceptionMessage)
                            && ctd.RestartAlerts.Count > 0
                            && ctd.RestartAlerts.All(a => a.Contains("PANE EM ABERTO", StringComparison.Ordinal));
                        bool hangarFuelSane = r.Before != null && r.After != null
                            && r.After.FuelAmount >= 0.0
                            && r.After.FuelAmount <= r.Before.FuelAmount + 0.05;
                        var restartStatus = restartOk
                            ? AuditStatus.Ok
                            : (onlyFuelDivergence && hangarFuelSane) || onlyGroundingDefect ? AuditStatus.Aviso : AuditStatus.Falha;
                        if (restartStatus == AuditStatus.Aviso)
                        {
                            detail = onlyGroundingDefect
                                ? $"Reinício bloqueado por pane registrada antes do corte. {detail}"
                                : $"Só combustível divergente (hangar {r.Before!.FuelAmount:F1} → {r.After!.FuelAmount:F1} gal, consumo gravado antes do corte). {detail}";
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
                    case ChaosKind.Refinish:
                    {
                        if (!r.RefinishAttempted)
                        {
                            checks.Add(new AuditCheck(
                                "cenario_refinish",
                                AuditStatus.Aviso,
                                "2ª finalização idempotente (0 pagamentos/voos/horas extras)",
                                "não se aplica: voo sem finalização",
                                "não se aplica: voo sem finalização",
                                AuditClass.Invariante));
                            break;
                        }

                        if (r.After == null || r.AfterRefinish == null)
                        {
                            checks.Add(new AuditCheck(
                                "cenario_refinish",
                                AuditStatus.Falha,
                                "2ª finalização idempotente",
                                "Snapshot ausente",
                                "After ou AfterRefinish não capturado.",
                                AuditClass.Invariante));
                            break;
                        }

                        string? preparedId = r.Prepared?.MissionId.ToString();
                        int newPayments = r.AfterRefinish.Transactions.Count(t =>
                            t.Type == TransactionType.Income &&
                            string.Equals(t.Category, "Missão", StringComparison.Ordinal) &&
                            (preparedId == null || string.Equals(t.RelatedMissionId, preparedId, StringComparison.OrdinalIgnoreCase)));
                        int newFlights = r.AfterRefinish.Flights.Count;
                        double deltaBalance = r.AfterRefinish.Balance - r.After.Balance;
                        double deltaAirframe = r.AfterRefinish.AirframeHours - r.After.AirframeHours;
                        double deltaTotalHours = r.AfterRefinish.TotalHours - r.After.TotalHours;

                        bool ok = newPayments == 0 &&
                                  newFlights == 0 &&
                                  double.IsFinite(deltaBalance) && Math.Abs(deltaBalance) < MoneyTolerance &&
                                  double.IsFinite(deltaAirframe) && Math.Abs(deltaAirframe) <= 1e-9 &&
                                  double.IsFinite(deltaTotalHours) && Math.Abs(deltaTotalHours) <= 1e-9;

                        string observed = $"+{newPayments} pagamento(s), +{newFlights} voo(s), Δsaldo={deltaBalance.ToString("F2", PtBr)}, Δhorímetro={deltaAirframe.ToString("F6", PtBr)} h";
                        string detail = ok
                            ? (string.IsNullOrWhiteSpace(r.RefinishError) ? string.Empty : $"Exceção na 2ª chamada sem mudança no banco: {r.RefinishError}")
                            : (string.IsNullOrWhiteSpace(r.RefinishError)
                                ? $"2ª finalização alterou o banco (Δpiloto={deltaTotalHours.ToString("F6", PtBr)} h)."
                                : $"2ª finalização alterou o banco e lançou {r.RefinishError}.");

                        checks.Add(new AuditCheck(
                            "cenario_refinish",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            "+0 pagamento(s), +0 voo(s), Δsaldo=0,00, Δhorímetro=0,000000 h",
                            observed,
                            detail,
                            AuditClass.Invariante));
                        break;
                    }
                }
            }
        }

        private static void AddRouteChecks(ReplayResult r, List<AuditCheck> checks)
        {
            var route = r.Route;
            if (route == null) return;

            bool abortedBeforeFinish = r.CtdRecovery != null || r.TotalLoss || r.Cancelled;

            if (!string.IsNullOrWhiteSpace(route.DivertIcao))
            {
                if (abortedBeforeFinish)
                {
                    checks.Add(new AuditCheck(
                        "cenario_divert",
                        AuditStatus.Aviso,
                        $"Pouso desviado para {route.DivertIcao}",
                        "não se aplica: voo encerrado antes da finalização",
                        string.Empty,
                        AuditClass.Invariante));
                }
                else if (r.Outcome == null || r.After == null)
                {
                    checks.Add(new AuditCheck(
                        "cenario_divert",
                        AuditStatus.Falha,
                        $"Pouso desviado para {route.DivertIcao}",
                        "Outcome ou After ausente",
                        "Voo não finalizou com Outcome/snapshot.",
                        AuditClass.Invariante));
                }
                else
                {
                    string divertIcao = route.DivertIcao;
                    string missionDest = r.Prepared?.MissionDestinationIcao ?? string.Empty;
                    bool destOk = string.Equals(r.Outcome.Destination, divertIcao, StringComparison.OrdinalIgnoreCase);
                    bool onFieldOk = !r.Outcome.IsOffFieldLanding;
                    bool locOk = string.Equals(r.After.AircraftLocationIcao, divertIcao, StringComparison.OrdinalIgnoreCase);
                    bool sameAsMissionDest = !string.IsNullOrWhiteSpace(missionDest) &&
                                             string.Equals(divertIcao, missionDest, StringComparison.OrdinalIgnoreCase);

                    if (sameAsMissionDest)
                    {
                        bool basicOk = destOk && onFieldOk && locOk;
                        checks.Add(new AuditCheck(
                            "cenario_divert",
                            basicOk ? AuditStatus.Aviso : AuditStatus.Falha,
                            $"Destino={divertIcao}, !IsOffField, Avião={divertIcao}",
                            $"Dest={r.Outcome.Destination}, OffField={r.Outcome.IsOffFieldLanding}, Avião={r.After.AircraftLocationIcao}",
                            basicOk ? $"Desvio caiu no destino do contrato ({missionDest})." : "Desvio no destino do contrato com estado inconsistente.",
                            AuditClass.Invariante));
                    }
                    else
                    {
                        string? preparedId = r.Prepared?.MissionId.ToString();
                        bool hasMissionIncome = r.After.Transactions.Any(t =>
                            t.Type == TransactionType.Income &&
                            string.Equals(t.Category, "Missão", StringComparison.Ordinal) &&
                            (preparedId == null || string.Equals(t.RelatedMissionId, preparedId, StringComparison.OrdinalIgnoreCase)));
                        bool missionKept = r.After.MissionExists && r.After.MissionIsAccepted;
                        bool ok = destOk && onFieldOk && locOk && !hasMissionIncome && missionKept;

                        string observed = $"Dest={r.Outcome.Destination}, OffField={r.Outcome.IsOffFieldLanding}, Avião={r.After.AircraftLocationIcao}, ReceitaMissão={hasMissionIncome}, MissãoAceita={missionKept}";
                        checks.Add(new AuditCheck(
                            "cenario_divert",
                            ok ? AuditStatus.Ok : AuditStatus.Falha,
                            $"Dest={divertIcao}, !OffField, Avião={divertIcao}, sem receita Missão, contrato aceito",
                            observed,
                            ok ? string.Empty : "Desvio não preservou contrato/local/pagamento conforme esperado.",
                            AuditClass.Invariante));
                    }
                }
            }

            if (route.OffField)
            {
                if (abortedBeforeFinish)
                {
                    checks.Add(new AuditCheck(
                        "cenario_offfield",
                        AuditStatus.Aviso,
                        "IsOffFieldLanding=true",
                        "não se aplica: voo encerrado antes da finalização",
                        string.Empty,
                        AuditClass.Invariante));
                }
                else if (r.Outcome == null || r.After == null)
                {
                    checks.Add(new AuditCheck(
                        "cenario_offfield",
                        AuditStatus.Falha,
                        "IsOffFieldLanding=true",
                        "Outcome ou After ausente",
                        "Voo não finalizou com Outcome/snapshot.",
                        AuditClass.Invariante));
                }
                else
                {
                    bool offFieldOk = r.Outcome.IsOffFieldLanding;
                    string missionDest = r.Prepared?.MissionDestinationIcao ?? string.Empty;
                    bool atMissionDest = !string.IsNullOrWhiteSpace(missionDest) &&
                                         string.Equals(r.Outcome.Destination, missionDest, StringComparison.OrdinalIgnoreCase);
                    string? preparedId = r.Prepared?.MissionId.ToString();
                    bool hasMissionIncome = r.After.Transactions.Any(t =>
                        t.Type == TransactionType.Income &&
                        string.Equals(t.Category, "Missão", StringComparison.Ordinal) &&
                        (preparedId == null || string.Equals(t.RelatedMissionId, preparedId, StringComparison.OrdinalIgnoreCase)));

                    bool ok = offFieldOk && (atMissionDest || !hasMissionIncome);
                    string observed = $"OffField={r.Outcome.IsOffFieldLanding}, Dest={r.Outcome.Destination}, ReceitaMissão={hasMissionIncome}";
                    checks.Add(new AuditCheck(
                        "cenario_offfield",
                        ok ? AuditStatus.Ok : AuditStatus.Falha,
                        "IsOffFieldLanding=true e sem receita Missão se fora do destino",
                        observed,
                        ok ? string.Empty : "Pouso fora de campo não marcado ou pagou contrato fora do destino.",
                        AuditClass.Invariante));
                }
            }

            if (route.StopMinutes is > 0.0)
            {
                if (abortedBeforeFinish)
                {
                    checks.Add(new AuditCheck(
                        "cenario_stopgo",
                        AuditStatus.Aviso,
                        $"Finished com >= {Math.Floor(route.StopMinutes.Value):F0} min",
                        "não se aplica: voo encerrado antes da finalização",
                        string.Empty,
                        AuditClass.Invariante));
                }
                else
                {
                    int minMinutes = (int)Math.Floor(route.StopMinutes.Value);
                    bool finishedOk = r.Finished && r.Outcome != null;
                    bool flightsOk = r.After?.Flights.Count == 1;
                    int flightMin = r.Outcome?.FlightTimeMinutes ?? 0;
                    bool durOk = flightMin >= minMinutes;
                    bool ok = finishedOk && flightsOk && durOk;

                    checks.Add(new AuditCheck(
                        "cenario_stopgo",
                        ok ? AuditStatus.Ok : AuditStatus.Falha,
                        $"Finished=true, 1 voo novo, FlightTimeMinutes >= {minMinutes}",
                        $"Finished={r.Finished}, Voos={r.After?.Flights.Count ?? 0}, Tempo={flightMin} min",
                        ok ? string.Empty : "Parada sintética não preservou voo único ou duração mínima.",
                        AuditClass.Invariante));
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
