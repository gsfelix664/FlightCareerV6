using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record AirportPoint(
        string Icao,
        double Latitude,
        double Longitude,
        int ElevationFt,
        int LongestRunwayFt,
        string? CsvType);

    public sealed record MutationContext(
        IReadOnlyList<AirportPoint> Airports,
        LandingSettings Landing);

    public sealed record RouteScenario(
        string? DivertIcao = null,
        double? DivertNm = null,
        bool OffField = false,
        double? StopMinutes = null,
        double? FuelAddedGallons = null)
    {
        public bool HasAny =>
            !string.IsNullOrWhiteSpace(DivertIcao) ||
            OffField ||
            StopMinutes.HasValue ||
            FuelAddedGallons.HasValue;
    }
}
