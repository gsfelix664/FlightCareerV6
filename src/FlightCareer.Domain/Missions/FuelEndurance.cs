using System;

namespace FlightCareer.Domain.Missions;

public sealed record FuelEnduranceResult(
    double EnduranceHours,
    double RangeNm,
    double TankPercent,
    double LegFuelGal,
    double FuelCost,
    bool LegFitsWithReserve);

/// <summary>
/// Cálculo puro de autonomia, alcance, nível do tanque e custo do combustível gasto na perna selecionada.
/// </summary>
public static class FuelEndurance
{
    public static FuelEnduranceResult Compute(
        double fuelGal,
        double tankGal,
        double gph,
        double cruiseKts,
        double legNm,
        double pricePerGal)
    {
        double safeFuel = Math.Max(0.0, fuelGal);
        double safeTank = Math.Max(0.0, tankGal);
        double safeGph = gph > 0 ? gph : MissionDispatchEstimator.DefaultFuelGph;
        double safeCruise = cruiseKts > 0 ? cruiseKts : MissionDispatchEstimator.DefaultCruiseKts;
        double safeLegNm = Math.Max(0.0, legNm);
        double safePrice = Math.Max(0.0, pricePerGal);

        double enduranceHours = safeFuel / safeGph;
        double rangeNm = enduranceHours * safeCruise;
        double tankPercent = safeTank > 0 ? safeFuel / safeTank : 0.0;
        double legFuelGal = (safeLegNm / safeCruise) * safeGph;
        double fuelCost = legFuelGal * safePrice;
        bool legFitsWithReserve = safeFuel >= legFuelGal + (safeGph * MissionDispatchEstimator.ReserveHours);

        return new FuelEnduranceResult(
            enduranceHours,
            rangeNm,
            tankPercent,
            legFuelGal,
            fuelCost,
            legFitsWithReserve);
    }
}
