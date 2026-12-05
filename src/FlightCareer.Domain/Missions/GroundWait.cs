using System;
using System.Collections.Generic;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Cálculo da espera mínima no solo em escalas de contratos multi-perna (ex.: bate-volta)
    /// usando o relógio de carreira do piloto.
    /// </summary>
    public static class GroundWait
    {
        private const double ToleranceMinutes = 1e-6;

        /// <summary>
        /// Minutos de espera que faltam antes de decolar da escala atual; 0 se não se aplica.
        /// Aplica-se quando há contrato multi-perna com <c>MinGroundMinutes &gt; 0</c>,
        /// progresso com <c>CompletedStops &gt; 0</c> e <c>LastStopArrivalUtc</c> informado.
        /// </summary>
        public static int RemainingMinutes(MultiStopContractData? contract, MissionProgress? progress, DateTime careerClockUtc)
        {
            if (contract == null || contract.MinGroundMinutes <= 0 || contract.Stops == null || contract.Stops.Count == 0)
                return 0;

            if (progress == null || progress.CompletedStops <= 0 || !progress.LastStopArrivalUtc.HasValue)
                return 0;

            double elapsedMinutes = Math.Max(0.0, (careerClockUtc - progress.LastStopArrivalUtc.Value).TotalMinutes);
            double remaining = contract.MinGroundMinutes - elapsedMinutes;
            if (remaining <= ToleranceMinutes)
                return 0;

            return (int)Math.Ceiling(remaining - ToleranceMinutes);
        }

        /// <summary>
        /// Maior tempo de espera restante (em minutos) entre os contratos a bordo.
        /// </summary>
        public static int MaxRemainingMinutes(IEnumerable<Mission>? onboard, DateTime careerClockUtc)
        {
            var longest = LongestWait(onboard, careerClockUtc);
            return longest?.RemainingMinutes ?? 0;
        }

        /// <summary>
        /// Retorna a missão com maior espera restante no solo e os minutos faltantes, ou null se nenhuma exige espera.
        /// </summary>
        public static (Mission Mission, int RemainingMinutes)? LongestWait(IEnumerable<Mission>? onboard, DateTime careerClockUtc)
        {
            if (onboard == null) return null;

            Mission? bestMission = null;
            int maxMinutes = 0;

            foreach (var mission in onboard)
            {
                if (mission == null) continue;
                var contract = MultiLegContract.ParseContract(mission.ContractData);
                if (contract == null || contract.MinGroundMinutes <= 0) continue;

                var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
                int remaining = RemainingMinutes(contract, progress, careerClockUtc);
                if (remaining > maxMinutes)
                {
                    maxMinutes = remaining;
                    bestMission = mission;
                }
            }

            return bestMission != null ? (bestMission, maxMinutes) : null;
        }

        /// <summary>
        /// Rótulo curto da missão para exibição no banner de espera no solo do briefing.
        /// </summary>
        public static string FormatBriefingLabel(Mission? mission)
        {
            string title = mission?.Title?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(title))
                return "Espera no solo";

            int colonIdx = title.IndexOf(':');
            if (colonIdx > 0)
                return title[..colonIdx].Trim();

            return title;
        }
    }
}
