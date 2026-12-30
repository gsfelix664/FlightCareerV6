using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Contagem pura de perdas totais recentes em janela de horas voadas e texto de agravo no prêmio.
    /// </summary>
    public static class AccidentHistory
    {
        public static int RecentLosses(IEnumerable<Flight>? flights, double windowFlightHours)
        {
            if (flights == null || windowFlightHours <= 0.0) return 0;

            var byDateDesc = flights
                .GroupBy(f => f.Date)
                .OrderByDescending(g => g.Key)
                .ToList();

            double hoursAfter = 0.0;
            int count = 0;

            foreach (var group in byDateDesc)
            {
                foreach (var flight in group)
                {
                    if (flight.IsTotalLoss && hoursAfter < windowFlightHours - 1e-9)
                    {
                        count++;
                    }
                }

                foreach (var flight in group)
                {
                    hoursAfter += Math.Max(0.0, flight.DurationHours);
                }
            }

            return count;
        }

        /// <summary>
        /// Acidentes que contam na franquia deste avião. Depois da perda total vale o número gravado na queda
        /// (adiar o acionamento não limpa o histórico); sem registro, desconta a própria queda da contagem.
        /// </summary>
        public static int PriorLosses(PilotAircraft? aircraft, int recentLosses)
        {
            int recent = Math.Max(0, recentLosses);
            if (!InsuredHull.IsDestroyed(aircraft)) return recent;
            return Math.Max(0, aircraft!.LossPriorAccidents ?? recent - 1);
        }

        public static string FormatSurchargeText(InsuranceRules rules, int recentLosses)
        {
            if (recentLosses <= 0) return string.Empty;

            double mult = InsurancePolicy.AccidentMultiplier(rules, recentLosses);
            if (mult <= 1.0) return string.Empty;

            int pct = (int)Math.Round((mult - 1.0) * 100.0);
            int points = (int)Math.Round(InsurancePolicy.AccidentDeductibleExtra(rules, recentLosses) * 100.0);
            string deductible = points > 0 ? $", +{points} pontos na franquia" : string.Empty;
            string noun = recentLosses == 1 ? "acidente" : "acidentes";
            return $"Histórico: {recentLosses} {noun} nas últimas {rules.AccidentWindowFlightHours:0.##} h voadas (+{pct} % no prêmio{deductible})";
        }
    }
}
