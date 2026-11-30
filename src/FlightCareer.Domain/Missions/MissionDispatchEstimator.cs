using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCareer.Domain.Missions;

public sealed record DispatchInput(
    double DistanceNm, double CruiseKts, double FuelGph, double FuelPricePerGallon,
    double PayloadLbs, double MaxPayloadLbs, int Passengers, int MaxPax,
    int RangeNm, int DestRunwayFt, int AircraftMinRunwayFt,
    bool IsOverweight, bool DangerousCargoWithPassengers,
    double Reward, double FeesTotal);

public sealed record DispatchEstimate(
    double TripHours, double TripFuelGal, double ReserveFuelGal, double TotalFuelGal,
    double FuelCost, double Fees, double NetBeforeMaintenance, int PayloadPercent,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Cálculos puros de estimativa de pré-despacho (combustível, custo, resultado e avisos) para o quadro.
/// </summary>
public static class MissionDispatchEstimator
{
    public const double ReserveHours = 0.75;
    public const double DefaultCruiseKts = 110.0;
    public const double DefaultFuelGph = 8.0;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static DispatchEstimate Estimate(DispatchInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        double cruise = input.CruiseKts > 0 ? input.CruiseKts : DefaultCruiseKts;
        double gph = input.FuelGph > 0 ? input.FuelGph : DefaultFuelGph;

        double tripHours = Math.Max(0.1, input.DistanceNm / cruise);
        double tripFuelGal = Math.Round(tripHours * gph, 1);
        double reserveFuelGal = Math.Round(gph * ReserveHours, 1);
        double totalFuelGal = Math.Round(tripFuelGal + reserveFuelGal, 1);

        double fuelCost = Math.Round(tripFuelGal * Math.Max(0.0, input.FuelPricePerGallon), 0);
        double fees = Math.Round(Math.Max(0.0, input.FeesTotal), 0);
        double netBeforeMaintenance = input.Reward - fuelCost - fees;

        int payloadPercent = input.MaxPayloadLbs > 0
            ? (int)Math.Round(input.PayloadLbs / input.MaxPayloadLbs * 100.0)
            : 0;

        var warnings = new List<string>();
        if (input.IsOverweight)
        {
            warnings.Add(string.Create(
                PtBr,
                $"Acima da capacidade da aeronave: {input.PayloadLbs:N0} de {input.MaxPayloadLbs:N0} lb, {input.Passengers} de {input.MaxPax} assentos"));
        }

        if (input.RangeNm > 0 && input.DistanceNm > input.RangeNm)
        {
            warnings.Add(string.Create(
                PtBr,
                $"Fora do alcance: {input.DistanceNm:N0} NM (alcance {input.RangeNm:N0} NM)"));
        }

        if (input.DestRunwayFt > 0 && input.AircraftMinRunwayFt > 0 && input.DestRunwayFt < input.AircraftMinRunwayFt)
        {
            warnings.Add(string.Create(
                PtBr,
                $"Pista do destino curta: {input.DestRunwayFt:N0} ft (a aeronave pede {input.AircraftMinRunwayFt:N0} ft)"));
        }

        if (input.DangerousCargoWithPassengers)
        {
            warnings.Add("Carga perigosa só em cargueiro: não pode levar passageiros");
        }

        return new DispatchEstimate(
            tripHours,
            tripFuelGal,
            reserveFuelGal,
            totalFuelGal,
            fuelCost,
            fees,
            netBeforeMaintenance,
            payloadPercent,
            warnings);
    }

    public static string ContractCode(Guid id) => "#" + id.ToString("N")[..8].ToUpperInvariant();

    public static string RunwayDisplay(int lengthFt, bool paved)
    {
        if (lengthFt <= 0)
            return "—";

        string formatted = string.Create(PtBr, $"{lengthFt:N0} ft");
        return paved ? formatted : $"{formatted} · sem pavimento";
    }

    public static string ElevationDisplay(int? elevationFt) =>
        elevationFt.HasValue ? string.Create(PtBr, $"{elevationFt.Value:N0} ft") : "—";
}
