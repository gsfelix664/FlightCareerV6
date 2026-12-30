using System;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Cálculo puro do valor segurado do casco e detecção de perda total da aeronave.
    /// Impede lucro com seguro acima do valor pago ou do valor de mercado atual.
    /// </summary>
    public static class InsuredHull
    {
        public static bool IsDestroyed(PilotAircraft? a)
        {
            if (a == null) return false;
            return a.LossHullValue != null || (a.EngineCondition <= 0.0 && a.AirframeCondition <= 0.0);
        }

        public static double CurrentValue(PilotAircraft? a, int? referenceYear = null)
        {
            if (a == null) return 0.0;
            if (a.AircraftType == null) return Math.Max(0.0, a.PurchasePricePaid);

            int year = AircraftValuation.ResolveYear(a);
            double marketValue = AircraftValuation.CalculateBaseMarketValue(
                a.AircraftType,
                a.EngineCondition,
                a.TiresCondition,
                a.AirframeCondition,
                a.AvionicsCondition,
                year,
                a.CurrentAirframeHours,
                referenceYear);

            return a.PurchasePricePaid > 0.0
                ? Math.Min(marketValue, a.PurchasePricePaid)
                : marketValue;
        }

        public static double Value(PilotAircraft? a, int? referenceYear = null)
        {
            if (a == null) return 0.0;
            if (a.LossHullValue.HasValue) return Math.Max(0.0, a.LossHullValue.Value);

            if (a.EngineCondition <= 0.0 && a.AirframeCondition <= 0.0)
            {
                double tableValue = a.AircraftType != null
                    ? AircraftValuation.TableValue(a.AircraftType, AircraftValuation.ResolveYear(a), referenceYear)
                    : 0.0;

                if (a.PurchasePricePaid > 0.0 && tableValue > 0.0)
                    return Math.Min(a.PurchasePricePaid, tableValue);

                if (a.PurchasePricePaid > 0.0)
                    return a.PurchasePricePaid;

                return tableValue;
            }

            return CurrentValue(a, referenceYear);
        }
    }
}
