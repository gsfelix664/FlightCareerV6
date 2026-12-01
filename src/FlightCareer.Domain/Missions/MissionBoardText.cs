using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCareer.Domain.Missions
{
    public sealed record MissionBatchEntry(int Pax, double CargoLbs, double LuggageLbs, double RewardMoney, int Xp);

    public sealed record MissionBatchSummary(
        int Count,
        int TotalPax,
        double TotalCargoLbs,
        double TotalLuggageLbs,
        double TotalReward,
        int TotalXp,
        string Headline);

    /// <summary>
    /// Formatadores puros para exibição do quadro de missões e pré-despacho em lote.
    /// </summary>
    public static class MissionBoardText
    {
        public static string Wind(int? dirDeg, int? speedKt, int? gustKt)
        {
            if (speedKt is null)
                return "vento --";

            if (speedKt.Value <= 0)
                return "calmo";

            string dir = dirDeg.HasValue
                ? string.Create(CultureInfo.InvariantCulture, $"{dirDeg.Value:000}°")
                : "VRB";

            if (gustKt.HasValue && gustKt.Value > 0)
                return string.Create(CultureInfo.InvariantCulture, $"{dir}/{speedKt.Value}G{gustKt.Value} kt");

            return string.Create(CultureInfo.InvariantCulture, $"{dir}/{speedKt.Value} kt");
        }

        public static string GameTimeWindow(DateTime? careerClockUtc, double hours)
        {
            if (careerClockUtc is null || hours <= 0 || double.IsNaN(hours) || double.IsInfinity(hours))
                return string.Empty;

            DateTime start = careerClockUtc.Value;
            DateTime end = start.AddHours(hours);
            int dayDiff = (end.Date - start.Date).Days;
            string daySuffix = dayDiff > 0
                ? string.Create(CultureInfo.InvariantCulture, $" (+{dayDiff}d)")
                : string.Empty;

            return string.Create(
                CultureInfo.InvariantCulture,
                $"Saída {start:HH:mm} · chegada {end:HH:mm}{daySuffix} UTC (hora da carreira)");
        }

        public static MissionBatchSummary Batch(IEnumerable<MissionBatchEntry> entries)
        {
            int count = 0;
            int totalPax = 0;
            double totalCargoLbs = 0;
            double totalLuggageLbs = 0;
            double totalReward = 0;
            int totalXp = 0;

            if (entries != null)
            {
                foreach (var entry in entries)
                {
                    if (entry is null)
                        continue;

                    count++;
                    totalPax += entry.Pax;
                    totalCargoLbs += entry.CargoLbs;
                    totalLuggageLbs += entry.LuggageLbs;
                    totalReward += entry.RewardMoney;
                    totalXp += entry.Xp;
                }
            }

            string headline = count switch
            {
                0 => "Nenhum contrato adicionado",
                1 => "1 contrato",
                _ => string.Create(CultureInfo.InvariantCulture, $"{count} contratos")
            };

            return new MissionBatchSummary(count, totalPax, totalCargoLbs, totalLuggageLbs, totalReward, totalXp, headline);
        }
    }
}
