using System.Collections.Generic;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Missions
{
    public sealed record AirportLandingResolution(
        string Icao,
        double DistanceNm,
        double RadiusNm,
        bool IsOffField);

    /// <summary>
    /// Resolve em qual aeródromo um pouso ocorreu e se foi fora de pista,
    /// aplicando raio menor para aeródromos comuns/sem dados de pista e raio maior para grandes aeródromos.
    /// </summary>
    public static class AirportLandingResolver
    {
        public static double RadiusFor(int longestRunwayFt, LandingSettings? settings = null)
        {
            var s = settings ?? new LandingSettings();
            return longestRunwayFt >= s.LargeAirportRunwayFt
                ? s.LargeAirportRadiusNm
                : s.AirportRadiusNm;
        }

        public static AirportLandingResolution? Resolve(
            double latitude,
            double longitude,
            IReadOnlyList<AirportPosition>? candidates,
            LandingSettings? settings = null)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            var s = settings ?? new LandingSettings();
            AirportLandingResolution? nearestOverall = null;
            AirportLandingResolution? nearestContaining = null;

            for (int i = 0; i < candidates.Count; i++)
            {
                var airport = candidates[i];
                if (string.IsNullOrWhiteSpace(airport.Icao))
                {
                    continue;
                }

                double dist = LocationUtils.CalculateDistance(latitude, longitude, airport.Latitude, airport.Longitude);
                double radius = RadiusFor(airport.LongestRunwayFt, s);

                if (nearestOverall == null || dist < nearestOverall.DistanceNm)
                {
                    nearestOverall = new AirportLandingResolution(airport.Icao, dist, radius, IsOffField: true);
                }

                if (dist <= radius && (nearestContaining == null || dist < nearestContaining.DistanceNm))
                {
                    nearestContaining = new AirportLandingResolution(airport.Icao, dist, radius, IsOffField: false);
                }
            }

            return nearestContaining ?? nearestOverall;
        }
    }
}
