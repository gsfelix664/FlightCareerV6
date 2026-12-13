using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Weather
{
    public readonly record struct GeoPoint(string Icao, double Latitude, double Longitude);

    public readonly record struct SearchBox(double LatMin, double LonMin, double LatMax, double LonMax)
    {
        public string ToQuery()
        {
            return string.Concat(
                FormatCoord(LatMin), ",",
                FormatCoord(LonMin), ",",
                FormatCoord(LatMax), ",",
                FormatCoord(LonMax));
        }

        private static string FormatCoord(double value)
        {
            double normalized = Math.Abs(value) < 1e-9 ? 0.0 : value;
            string formatted = normalized.ToString("0.###", CultureInfo.InvariantCulture);
            return formatted == "-0" ? "0" : formatted;
        }
    }

    public static class NearestStationSearch
    {
        public const double NearRadiusNm = 60;
        public const double MaxDistanceNm = 200;
        public const double MaxClusterSpanDeg = 4;
        public const int ApiResultLimit = 400;

        /// <summary>
        /// Agrupa aeródromos próximos: cada grupo tem amplitude de latitude e de longitude menor ou igual a MaxClusterSpanDeg.
        /// </summary>
        public static List<List<GeoPoint>> Cluster(IEnumerable<GeoPoint> airports)
        {
            var clusters = new List<List<GeoPoint>>();
            if (airports == null)
                return clusters;

            var ordered = airports
                .OrderBy(a => a.Icao ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(a => a.Latitude)
                .ThenBy(a => a.Longitude);

            foreach (var airport in ordered)
            {
                List<GeoPoint>? targetCluster = null;

                foreach (var existing in clusters)
                {
                    if (CanJoinCluster(existing, airport))
                    {
                        targetCluster = existing;
                        break;
                    }
                }

                if (targetCluster != null)
                    targetCluster.Add(airport);
                else
                    clusters.Add(new List<GeoPoint> { airport });
            }

            return clusters;
        }

        /// <summary>
        /// Gera caixas que contêm todo o círculo de radiusNm ao redor de cada aeródromo do grupo (1 caixa, ou 2 se cruzar ±180).
        /// </summary>
        public static List<SearchBox> BuildBoxes(IReadOnlyCollection<GeoPoint> cluster, double radiusNm)
        {
            var boxes = new List<SearchBox>();
            if (cluster == null || cluster.Count == 0)
                return boxes;

            double effectiveRadius = Math.Max(0.0, radiusNm);
            double latMargin = effectiveRadius / 60.0;

            double minLat = double.PositiveInfinity;
            double maxLat = double.NegativeInfinity;
            foreach (var point in cluster)
            {
                if (point.Latitude < minLat) minLat = point.Latitude;
                if (point.Latitude > maxLat) maxLat = point.Latitude;
            }

            double rawLatMin = Math.Max(-90.0, minLat - latMargin);
            double rawLatMax = Math.Min(90.0, maxLat + latMargin);
            double latMin = Math.Max(-90.0, Floor3(rawLatMin));
            double latMax = Math.Min(90.0, Ceil3(rawLatMax));

            double maxAbsLat = Math.Max(Math.Abs(latMin), Math.Abs(latMax));
            if (maxAbsLat >= 90.0)
            {
                boxes.Add(new SearchBox(latMin, -180.0, latMax, 180.0));
                return boxes;
            }

            double cosLat = Math.Cos(maxAbsLat * Math.PI / 180.0);
            if (cosLat <= 1e-9)
            {
                boxes.Add(new SearchBox(latMin, -180.0, latMax, 180.0));
                return boxes;
            }

            double lonMargin = latMargin / cosLat;
            var (lonStart, lonEnd) = MinimalLongitudeArc(cluster.Select(p => p.Longitude));

            double rawLonMin = lonStart - lonMargin;
            double rawLonMax = lonEnd + lonMargin;
            double lonMin = Floor3(rawLonMin);
            double lonMax = Ceil3(rawLonMax);

            if (rawLonMax - rawLonMin >= 360.0 || lonMax - lonMin >= 360.0)
            {
                boxes.Add(new SearchBox(latMin, -180.0, latMax, 180.0));
                return boxes;
            }

            if (lonMax > 180.0)
            {
                double eastMin = Math.Max(-180.0, lonMin);
                double westMax = Math.Min(180.0, Ceil3(rawLonMax - 360.0));
                if (eastMin < 180.0)
                    boxes.Add(new SearchBox(latMin, eastMin, latMax, 180.0));
                if (westMax > -180.0)
                    boxes.Add(new SearchBox(latMin, -180.0, latMax, westMax));
                return boxes;
            }

            if (lonMin < -180.0)
            {
                double eastMin = Math.Max(-180.0, Floor3(rawLonMin + 360.0));
                double westMax = Math.Min(180.0, lonMax);
                if (eastMin < 180.0)
                    boxes.Add(new SearchBox(latMin, eastMin, latMax, 180.0));
                if (westMax > -180.0)
                    boxes.Add(new SearchBox(latMin, -180.0, latMax, westMax));
                return boxes;
            }

            boxes.Add(new SearchBox(latMin, lonMin, latMax, lonMax));
            return boxes;
        }

        /// <summary>
        /// Encontra a estação mais próxima com distância menor ou igual a maxDistanceNm; retorna null se nenhuma couber.
        /// Desempata por ICAO em ordem ordinal.
        /// </summary>
        public static (GeoPoint Station, double DistanceNm)? FindNearest(
            GeoPoint airport,
            IEnumerable<GeoPoint> stations,
            double maxDistanceNm)
        {
            if (stations == null)
                return null;

            GeoPoint bestStation = default;
            double bestDistance = double.PositiveInfinity;
            bool found = false;

            foreach (var station in stations)
            {
                double distance = LocationUtils.CalculateDistance(
                    airport.Latitude,
                    airport.Longitude,
                    station.Latitude,
                    station.Longitude);

                if (double.IsNaN(distance) || distance > maxDistanceNm)
                    continue;

                if (!found
                    || distance < bestDistance
                    || (distance == bestDistance && string.Compare(station.Icao, bestStation.Icao, StringComparison.Ordinal) < 0))
                {
                    bestStation = station;
                    bestDistance = distance;
                    found = true;
                }
            }

            return found ? (bestStation, bestDistance) : null;
        }

        private static bool CanJoinCluster(List<GeoPoint> existing, GeoPoint candidate)
        {
            double minLat = candidate.Latitude;
            double maxLat = candidate.Latitude;
            foreach (var p in existing)
            {
                if (p.Latitude < minLat) minLat = p.Latitude;
                if (p.Latitude > maxLat) maxLat = p.Latitude;
            }

            if (maxLat - minLat > MaxClusterSpanDeg)
                return false;

            var (lonStart, lonEnd) = MinimalLongitudeArc(existing.Select(p => p.Longitude).Append(candidate.Longitude));
            return (lonEnd - lonStart) <= MaxClusterSpanDeg;
        }

        private static (double Start, double End) MinimalLongitudeArc(IEnumerable<double> longitudes)
        {
            var normalized = longitudes
                .Select(NormalizeLon360)
                .OrderBy(v => v)
                .ToList();

            if (normalized.Count == 0)
                return (0.0, 0.0);

            if (normalized.Count == 1)
            {
                double single = normalized[0] >= 180.0 ? normalized[0] - 360.0 : normalized[0];
                return (single, single);
            }

            double maxGap = 360.0 - normalized[^1] + normalized[0];
            double start360 = normalized[0];

            for (int i = 0; i < normalized.Count - 1; i++)
            {
                double gap = normalized[i + 1] - normalized[i];
                if (gap > maxGap)
                {
                    maxGap = gap;
                    start360 = normalized[i + 1];
                }
            }

            double span = 360.0 - maxGap;
            double start = start360 >= 180.0 ? start360 - 360.0 : start360;
            return (start, start + span);
        }

        private static double NormalizeLon360(double lon)
        {
            double normalized = ((lon % 360.0) + 360.0) % 360.0;
            return normalized >= 360.0 ? 0.0 : normalized;
        }

        private static double Floor3(double value) => Math.Floor(value * 1000.0) / 1000.0;

        private static double Ceil3(double value) => Math.Ceiling(value * 1000.0) / 1000.0;
    }
}
