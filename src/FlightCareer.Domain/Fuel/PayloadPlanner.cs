using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FlightCareer.Domain.Fuel;

public enum PayloadStationKind { Pilot, Copilot, Passenger, Cargo, Ballast }

public sealed record PayloadStation(int Index, string Name);

public sealed record PayloadSuggestion(int Index, string DisplayName, PayloadStationKind Kind, int Lbs, string Note);

/// <summary>
/// Classifica as estações de peso reportadas pelo simulador e sugere como distribuir piloto, passageiros e carga.
/// </summary>
public static partial class PayloadPlanner
{
    public const int PersonLbs = 170;
    public const int CopilotCargoLimitLbs = 200;

    [GeneratedRegex(@"\bpod\b", RegexOptions.CultureInvariant)]
    private static partial Regex PodWordRegex();

    public static PayloadStationKind Classify(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return PayloadStationKind.Passenger;

        string norm = NormalizeForClassify(name);

        if (norm.Contains("lastro", StringComparison.Ordinal) || norm.Contains("ballast", StringComparison.Ordinal))
            return PayloadStationKind.Ballast;

        if (norm.Contains("copilot", StringComparison.Ordinal)
            || norm.Contains("copiloto", StringComparison.Ordinal)
            || norm.Contains("co pilot", StringComparison.Ordinal)
            || norm.Contains("first officer", StringComparison.Ordinal))
            return PayloadStationKind.Copilot;

        if (norm.Contains("pilot", StringComparison.Ordinal)
            || norm.Contains("piloto", StringComparison.Ordinal)
            || norm.Contains("captain", StringComparison.Ordinal)
            || norm.Contains("comandante", StringComparison.Ordinal))
            return PayloadStationKind.Pilot;

        if (norm.Contains("bag", StringComparison.Ordinal)
            || norm.Contains("carga", StringComparison.Ordinal)
            || norm.Contains("cargo", StringComparison.Ordinal)
            || norm.Contains("cauda", StringComparison.Ordinal)
            || norm.Contains("luggage", StringComparison.Ordinal)
            || norm.Contains("freight", StringComparison.Ordinal)
            || PodWordRegex().IsMatch(norm))
            return PayloadStationKind.Cargo;

        return PayloadStationKind.Passenger;
    }

    public static string DisplayName(string? name, int index)
    {
        if (string.IsNullOrWhiteSpace(name))
            return $"Espaço {index}";

        string trimmed = name.Trim();
        bool looksLikeKey = trimmed.Contains(':')
            || trimmed.Contains('_')
            || (!trimmed.Any(char.IsWhiteSpace) && trimmed.Contains('.'));

        if (!looksLikeKey)
            return trimmed;

        string part = trimmed;
        int lastColon = part.LastIndexOf(':');
        if (lastColon >= 0)
            part = part[(lastColon + 1)..];

        int lastDot = part.LastIndexOf('.');
        if (lastDot >= 0)
            part = part[(lastDot + 1)..];

        part = part.Replace('_', ' ').Trim();
        if (part.Length == 0)
            return $"Espaço {index}";

        string lower = part.ToLowerInvariant();
        return string.Concat(char.ToUpperInvariant(lower[0]), lower[1..]);
    }

    public static IReadOnlyList<PayloadSuggestion> Suggest(
        IReadOnlyList<PayloadStation> stations,
        int pax,
        double cargoLbs,
        int maxPax)
    {
        if (stations == null || stations.Count == 0)
            return Array.Empty<PayloadSuggestion>();

        int safePax = Math.Max(0, pax);
        int safeCargo = (int)Math.Round(Math.Max(0.0, cargoLbs), MidpointRounding.AwayFromZero);

        int n = stations.Count;
        var kinds = new PayloadStationKind[n];
        for (int i = 0; i < n; i++)
            kinds[i] = Classify(stations[i].Name);

        int pilotSlot = FindPilotSlot(kinds);
        if (pilotSlot < 0)
            return Array.Empty<PayloadSuggestion>();

        int? freeCopilot = null;
        var passengerIndices = new List<int>();
        var cargoIndices = new List<int>();

        for (int i = 0; i < n; i++)
        {
            if (i == pilotSlot) continue;
            switch (kinds[i])
            {
                case PayloadStationKind.Copilot:
                    freeCopilot ??= i;
                    break;
                case PayloadStationKind.Passenger:
                    passengerIndices.Add(i);
                    break;
                case PayloadStationKind.Cargo:
                    cargoIndices.Add(i);
                    break;
            }
        }

        if ((safePax > 0 || safeCargo > 0)
            && !freeCopilot.HasValue
            && passengerIndices.Count == 0
            && cargoIndices.Count == 0)
            return Array.Empty<PayloadSuggestion>();

        var hasPilot = new bool[n];
        var paxCount = new int[n];
        var cargoAssigned = new int[n];

        hasPilot[pilotSlot] = true;

        if (safePax > 0)
        {
            bool copilotIsSeat = freeCopilot.HasValue
                && (passengerIndices.Count == 0
                    || (passengerIndices.Count < maxPax && passengerIndices.Count + 1 >= maxPax));

            int seatCount = passengerIndices.Count + (copilotIsSeat ? 1 : 0);
            bool individual = maxPax > 0 && seatCount >= Math.Max(maxPax, safePax);

            if (individual)
            {
                var seats = new List<int>(seatCount);
                if (copilotIsSeat)
                    seats.Add(freeCopilot!.Value);
                seats.AddRange(passengerIndices);

                for (int k = 0; k < safePax; k++)
                    paxCount[seats[k]] += 1;
            }
            else if (passengerIndices.Count > 0)
            {
                DistributeEvenly(passengerIndices, safePax, paxCount);
            }
            else if (freeCopilot.HasValue)
            {
                paxCount[freeCopilot.Value] += safePax;
            }
            else if (cargoIndices.Count > 0)
            {
                DistributeEvenly(cargoIndices, safePax, paxCount);
            }
        }

        if (safeCargo > 0)
        {
            if (cargoIndices.Count > 0)
            {
                DistributeEvenly(cargoIndices, safeCargo, cargoAssigned);
            }
            else if (freeCopilot.HasValue && paxCount[freeCopilot.Value] == 0 && safeCargo <= CopilotCargoLimitLbs)
            {
                cargoAssigned[freeCopilot.Value] += safeCargo;
            }
            else if (passengerIndices.Count > 0)
            {
                var emptyPassengers = passengerIndices
                    .Where(i => paxCount[i] == 0 && cargoAssigned[i] == 0)
                    .ToList();

                DistributeEvenly(emptyPassengers.Count > 0 ? emptyPassengers : passengerIndices, safeCargo, cargoAssigned);
            }
            else if (freeCopilot.HasValue)
            {
                cargoAssigned[freeCopilot.Value] += safeCargo;
            }
        }

        var result = new List<PayloadSuggestion>(n);
        for (int i = 0; i < n; i++)
        {
            int lbs = (hasPilot[i] ? PersonLbs : 0) + (paxCount[i] * PersonLbs) + cargoAssigned[i];
            string note = BuildNote(hasPilot[i], paxCount[i], cargoAssigned[i], lbs);
            result.Add(new PayloadSuggestion(
                stations[i].Index,
                DisplayName(stations[i].Name, stations[i].Index),
                kinds[i],
                lbs,
                note));
        }

        return result;
    }

    private static string NormalizeForClassify(string name)
    {
        string decomposed = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(c is '_' or '.' ? ' ' : char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private static int FindPilotSlot(PayloadStationKind[] kinds)
    {
        int idx = Array.IndexOf(kinds, PayloadStationKind.Pilot);
        if (idx >= 0) return idx;
        idx = Array.IndexOf(kinds, PayloadStationKind.Copilot);
        if (idx >= 0) return idx;
        idx = Array.IndexOf(kinds, PayloadStationKind.Passenger);
        if (idx >= 0) return idx;
        return Array.IndexOf(kinds, PayloadStationKind.Cargo);
    }

    private static void DistributeEvenly(IReadOnlyList<int> targets, int amount, int[] destination)
    {
        int baseShare = amount / targets.Count;
        int remainder = amount % targets.Count;
        for (int j = 0; j < targets.Count; j++)
            destination[targets[j]] += baseShare + (j < remainder ? 1 : 0);
    }

    private static string BuildNote(bool hasPilot, int paxCount, int cargoLbs, int totalLbs)
    {
        if (totalLbs == 0)
            return string.Empty;

        var parts = new List<string>(3);
        if (hasPilot)
            parts.Add("piloto");
        if (paxCount == 1)
            parts.Add("1 passageiro");
        else if (paxCount > 1)
            parts.Add($"{paxCount} passageiros");
        if (cargoLbs > 0)
            parts.Add("carga");

        return string.Join(" + ", parts);
    }
}
