using System;
using System.Collections.Generic;
using System.Linq;

namespace FlightCareer.Domain.Missions;

public sealed record RadarStop(string? Icao, double Lat, double Lon);

public sealed record RadarMissionInput(
    object Key,
    string? DestinationIcao,
    double DestLat,
    double DestLon,
    IReadOnlyList<RadarStop>? Stops,
    string? DestFlightCategory);

public sealed record RadarAirport(
    string Icao,
    double Lat,
    double Lon,
    int MissionCount,
    bool IsOrigin,
    string FlightCategory);

public sealed record LabelBox(
    int Index,
    double X,
    double Y,
    double Width,
    double Height,
    long Priority);

public sealed record RadarFrame(double North, double West, double South, double East);

/// <summary>
/// Regras puras do mapa radar do quadro de missões (agrupamento de aeródromos tocados e ocultação de rótulos sobrepostos).
/// </summary>
public static class MissionRadarLayout
{
    public const double FrameMarginFactor = 1.15;
    public const double FrameMinHalfSpanDeg = 0.25;

    public static RadarFrame FrameAroundOrigin(
        double originLat,
        double originLon,
        IReadOnlyList<RadarAirport>? airports)
    {
        double maxHalfLat = 0.0;
        double maxHalfLon = 0.0;

        if (airports != null)
        {
            foreach (var ap in airports)
            {
                if (ap == null || ap.IsOrigin) continue;

                double dLat = Math.Abs(ap.Lat - originLat);
                double dLon = ((ap.Lon - originLon + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
                double absLon = Math.Abs(dLon);

                if (dLat > maxHalfLat) maxHalfLat = dLat;
                if (absLon > maxHalfLon) maxHalfLon = absLon;
            }
        }

        double halfLat = Math.Max(FrameMinHalfSpanDeg, maxHalfLat * FrameMarginFactor);
        double halfLon = Math.Max(FrameMinHalfSpanDeg, maxHalfLon * FrameMarginFactor);

        double north = Math.Min(85.0, originLat + halfLat);
        double south = Math.Max(-85.0, originLat - halfLat);
        double west = originLon - halfLon;
        double east = originLon + halfLon;

        return new RadarFrame(north, west, south, east);
    }
    public static string NormalizeIcao(string? icao)
    {
        return string.IsNullOrWhiteSpace(icao)
            ? string.Empty
            : icao.Trim().ToUpperInvariant();
    }

    public static IReadOnlySet<string> AirportsOf(string? destinationIcao, IEnumerable<string?>? stopIcaos)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        string dest = NormalizeIcao(destinationIcao);
        if (dest.Length > 0)
            result.Add(dest);

        if (stopIcaos != null)
        {
            foreach (var raw in stopIcaos)
            {
                string stop = NormalizeIcao(raw);
                if (stop.Length > 0)
                    result.Add(stop);
            }
        }

        return result;
    }

    public static string WorstCategory(string? a, string? b)
    {
        int rankA = CategoryRank(a);
        int rankB = CategoryRank(b);
        int best = Math.Max(rankA, rankB);
        return best switch
        {
            4 => "LIFR",
            3 => "IFR",
            2 => "MVFR",
            1 => "VFR",
            _ => string.Empty
        };
    }

    public static IReadOnlyList<RadarAirport> Airports(IReadOnlyList<RadarMissionInput>? inputs, string? originIcao)
    {
        if (inputs == null || inputs.Count == 0)
            return Array.Empty<RadarAirport>();

        string normOrigin = NormalizeIcao(originIcao);
        var byIcao = new Dictionary<string, AirportAccumulator>(StringComparer.Ordinal);

        foreach (var input in inputs)
        {
            if (input == null) continue;

            var countedInMission = new HashSet<string>(StringComparer.Ordinal);

            string destIcao = NormalizeIcao(input.DestinationIcao);
            if (destIcao.Length > 0 && IsValidCoord(input.DestLat, input.DestLon))
            {
                if (!byIcao.TryGetValue(destIcao, out var acc))
                {
                    acc = new AirportAccumulator(destIcao, input.DestLat, input.DestLon);
                    byIcao[destIcao] = acc;
                }

                if (countedInMission.Add(destIcao))
                    acc.MissionCount++;

                acc.FlightCategory = WorstCategory(acc.FlightCategory, input.DestFlightCategory);
            }

            if (input.Stops != null)
            {
                foreach (var stop in input.Stops)
                {
                    if (stop == null) continue;
                    string stopIcao = NormalizeIcao(stop.Icao);
                    if (stopIcao.Length == 0 || !IsValidCoord(stop.Lat, stop.Lon))
                        continue;

                    if (!byIcao.TryGetValue(stopIcao, out var acc))
                    {
                        acc = new AirportAccumulator(stopIcao, stop.Lat, stop.Lon);
                        byIcao[stopIcao] = acc;
                    }

                    if (countedInMission.Add(stopIcao))
                        acc.MissionCount++;
                }
            }
        }

        if (byIcao.Count == 0)
            return Array.Empty<RadarAirport>();

        return byIcao.Values
            .OrderBy(a => a.Icao, StringComparer.Ordinal)
            .Select(a => new RadarAirport(
                a.Icao,
                a.Lat,
                a.Lon,
                a.MissionCount,
                normOrigin.Length > 0 && string.Equals(a.Icao, normOrigin, StringComparison.Ordinal),
                a.FlightCategory))
            .ToList();
    }

    public static long LabelPriority(bool isOrigin, bool isSelectedDestination, bool isFiltered, int missionCount)
    {
        return (isOrigin ? 3_000_000L : 0L)
             + (isSelectedDestination ? 2_000_000L : 0L)
             + (isFiltered ? 1_000_000L : 0L)
             + missionCount;
    }

    public static IReadOnlySet<int> VisibleLabels(IReadOnlyList<LabelBox>? boxes)
    {
        var visible = new HashSet<int>();
        if (boxes == null || boxes.Count == 0)
            return visible;

        var ordered = boxes
            .Where(b => b != null)
            .OrderByDescending(b => b.Priority)
            .ThenBy(b => b.Index)
            .ToList();

        var accepted = new List<LabelBox>(ordered.Count);
        foreach (var box in ordered)
        {
            bool collides = false;
            foreach (var existing in accepted)
            {
                double overlapW = Math.Min(existing.X + existing.Width, box.X + box.Width) - Math.Max(existing.X, box.X);
                double overlapH = Math.Min(existing.Y + existing.Height, box.Y + box.Height) - Math.Max(existing.Y, box.Y);
                if (overlapW > 0 && overlapH > 0)
                {
                    collides = true;
                    break;
                }
            }

            if (!collides)
            {
                accepted.Add(box);
                visible.Add(box.Index);
            }
        }

        return visible;
    }

    private static int CategoryRank(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return 0;
        return category.Trim().ToUpperInvariant() switch
        {
            "LIFR" => 4,
            "IFR" => 3,
            "MVFR" => 2,
            "VFR" => 1,
            _ => 0
        };
    }

    private static bool IsValidCoord(double lat, double lon) =>
        !double.IsNaN(lat) && !double.IsNaN(lon) &&
        !double.IsInfinity(lat) && !double.IsInfinity(lon) &&
        (lat != 0 || lon != 0);

    private sealed class AirportAccumulator
    {
        public AirportAccumulator(string icao, double lat, double lon)
        {
            Icao = icao;
            Lat = lat;
            Lon = lon;
        }

        public string Icao { get; }
        public double Lat { get; }
        public double Lon { get; }
        public int MissionCount { get; set; }
        public string FlightCategory { get; set; } = string.Empty;
    }
}
