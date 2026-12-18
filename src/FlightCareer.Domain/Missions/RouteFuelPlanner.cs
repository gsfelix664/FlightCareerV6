using System;
using System.Collections.Generic;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

public sealed record RouteFuelLeg(string From, string To, double DistanceNm, bool RefuelForbiddenAtDeparture);

public sealed record RouteFuelLegResult(int Index, double LegFuelGal, double FuelAtDepartureGal, double FuelAtArrivalGal);

public sealed record RouteFuelPlan(
    double RouteNm,
    double RouteFuelGal,
    double ReserveGal,
    double FuelOnboardGal,
    IReadOnlyList<RouteFuelLegResult> Legs,
    int? FirstRefuelLegIndex,
    string? RefuelIcao,
    double RefuelGal,
    double RefuelCost,
    bool RefuelForbidden,
    double ExtraAtOriginGal,
    bool RouteExceedsTank);

/// <summary>
/// Planejamento puro de combustível da rota inteira com reserva, primeira parada de abastecimento e restrições de contrato.
/// </summary>
public static class RouteFuelPlanner
{
    private const double Epsilon = 1e-9;

    public static RouteFuelPlan Plan(
        IReadOnlyList<RouteFuelLeg> legs,
        double fuelOnboardGal,
        double tankGal,
        double gph,
        double cruiseKts,
        Func<string, double> pricePerGalAt)
    {
        double safeOnboard = Math.Max(0.0, fuelOnboardGal);
        double safeTank = Math.Max(0.0, tankGal);
        double safeGph = gph > 0 ? gph : MissionDispatchEstimator.DefaultFuelGph;
        double safeCruise = cruiseKts > 0 ? cruiseKts : MissionDispatchEstimator.DefaultCruiseKts;
        double reserveGal = safeGph * MissionDispatchEstimator.ReserveHours;

        if (legs == null || legs.Count == 0)
        {
            return new RouteFuelPlan(
                RouteNm: 0.0,
                RouteFuelGal: 0.0,
                ReserveGal: reserveGal,
                FuelOnboardGal: safeOnboard,
                Legs: Array.Empty<RouteFuelLegResult>(),
                FirstRefuelLegIndex: null,
                RefuelIcao: null,
                RefuelGal: 0.0,
                RefuelCost: 0.0,
                RefuelForbidden: false,
                ExtraAtOriginGal: 0.0,
                RouteExceedsTank: false);
        }

        var legFuels = new double[legs.Count];
        double routeNm = 0.0;
        double routeFuelGal = 0.0;

        for (int i = 0; i < legs.Count; i++)
        {
            double dist = Math.Max(0.0, legs[i].DistanceNm);
            double legFuel = (dist / safeCruise) * safeGph;
            legFuels[i] = legFuel;
            routeNm += dist;
            routeFuelGal += legFuel;
        }

        var results = new List<RouteFuelLegResult>(legs.Count);
        double currentFuel = safeOnboard;
        int? firstRefuelLegIndex = null;
        string? refuelIcao = null;
        double refuelGal = 0.0;
        double refuelCost = 0.0;
        bool refuelForbidden = false;
        double extraAtOriginGal = 0.0;
        bool routeExceedsTank = false;

        for (int k = 0; k < legs.Count; k++)
        {
            if (!firstRefuelLegIndex.HasValue && currentFuel + Epsilon < legFuels[k] + reserveGal)
            {
                firstRefuelLegIndex = k;
                refuelIcao = legs[k].From;

                double remainingFuel = 0.0;
                for (int j = k; j < legs.Count; j++)
                {
                    remainingFuel += legFuels[j];
                }

                double neededAtK = remainingFuel + reserveGal;
                double deficit = Math.Max(0.0, neededAtK - currentFuel);

                if (safeTank > 0)
                {
                    double maxAddable = Math.Max(0.0, safeTank - currentFuel);
                    refuelGal = Math.Min(deficit, maxAddable);
                    routeExceedsTank = (currentFuel + refuelGal) + Epsilon < neededAtK;
                }
                else
                {
                    refuelGal = deficit;
                    routeExceedsTank = false;
                }

                double price = Math.Max(0.0, pricePerGalAt?.Invoke(refuelIcao ?? string.Empty) ?? 0.0);
                refuelCost = refuelGal * price;
                refuelForbidden = legs[k].RefuelForbiddenAtDeparture;

                if (refuelForbidden)
                {
                    int nextAllowed = legs.Count;
                    for (int j = k + 1; j < legs.Count; j++)
                    {
                        if (!legs[j].RefuelForbiddenAtDeparture)
                        {
                            nextAllowed = j;
                            break;
                        }
                    }

                    int endLeg = nextAllowed - 1;
                    double neededFromOrigin = reserveGal;
                    for (int j = 0; j <= endLeg; j++)
                    {
                        neededFromOrigin += legFuels[j];
                    }

                    if (safeTank <= 0 || neededFromOrigin <= safeTank + Epsilon)
                    {
                        extraAtOriginGal = Math.Max(0.0, neededFromOrigin - safeOnboard);
                    }
                    else
                    {
                        extraAtOriginGal = 0.0;
                    }
                }

                currentFuel += refuelGal;
            }

            double departureFuel = currentFuel;
            double arrivalFuel = departureFuel - legFuels[k];
            results.Add(new RouteFuelLegResult(k, legFuels[k], departureFuel, arrivalFuel));
            currentFuel = arrivalFuel;
        }

        return new RouteFuelPlan(
            RouteNm: routeNm,
            RouteFuelGal: routeFuelGal,
            ReserveGal: reserveGal,
            FuelOnboardGal: safeOnboard,
            Legs: results,
            FirstRefuelLegIndex: firstRefuelLegIndex,
            RefuelIcao: refuelIcao,
            RefuelGal: refuelGal,
            RefuelCost: refuelCost,
            RefuelForbidden: refuelForbidden,
            ExtraAtOriginGal: extraAtOriginGal,
            RouteExceedsTank: routeExceedsTank);
    }

    /// <summary>
    /// Identifica se a decolagem da perna <paramref name="legIndex"/> ocorre no meio de um contrato multi-escala
    /// já a bordo na perna anterior que proíbe reabastecimento entre escalas (<c>RequireNoRefuel</c>).
    /// </summary>
    public static Mission? FindNoRefuelContractAtDeparture(IReadOnlyList<BriefingLegPlan> legPlans, int legIndex)
    {
        if (legPlans == null || legIndex < 1 || legIndex >= legPlans.Count)
        {
            return null;
        }

        var prevOnboard = legPlans[legIndex - 1].Onboard;
        var currOnboard = legPlans[legIndex].Onboard;
        if (prevOnboard.Count == 0 || currOnboard.Count == 0)
        {
            return null;
        }

        foreach (var m in currOnboard)
        {
            bool wasOnboardPrev = false;
            foreach (var prev in prevOnboard)
            {
                if (ReferenceEquals(prev, m) || (m.Id != Guid.Empty && prev.Id == m.Id))
                {
                    wasOnboardPrev = true;
                    break;
                }
            }

            if (!wasOnboardPrev)
            {
                continue;
            }

            var contract = MultiLegContract.ParseContract(m.ContractData);
            if (contract != null && contract.Stops != null && contract.Stops.Count > 0 && contract.RequireNoRefuel)
            {
                return m;
            }
        }

        return null;
    }
}
