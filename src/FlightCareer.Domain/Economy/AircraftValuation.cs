using System;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Avaliação de valor de mercado base de aeronaves novas e usadas.
    /// Cálculo puro sem dependência de banco de dados ou estado volátil.
    /// </summary>
    public static class AircraftValuation
    {
        public static double TableValue(AircraftType? type, int year, int? referenceYear = null)
        {
            if (type == null || type.PurchasePrice <= 0.0) return 0.0;

            var rules = AircraftValuationRules.Default;
            int safeYear = year > 1900 ? year : rules.DefaultYearFor(type.Model);
            int refYear = referenceYear ?? DateTime.UtcNow.Year;
            double factor = rules.AgeFactor(type.Model, safeYear, refYear);

            return Math.Round(type.PurchasePrice * factor, 2);
        }

        public static int ResolveYear(PilotAircraft? aircraft)
        {
            if (aircraft != null && aircraft.YearOfManufacture > 1900)
                return aircraft.YearOfManufacture;

            return AircraftValuationRules.Default.DefaultYearFor(aircraft?.AircraftType?.Model);
        }

        public static double CalculateBaseMarketValue(
            AircraftType? type,
            double engineCond,
            double tiresCond,
            double airframeCond,
            double avionicsCond,
            int year,
            double airframeHours,
            int? referenceYear = null)
        {
            double tableValue = TableValue(type, year, referenceYear);
            if (tableValue <= 0.0) return 0.0;

            double cMotor = Math.Clamp(engineCond, 0.0, 100.0) / 100.0;
            double cAvionics = Math.Clamp(avionicsCond, 0.0, 100.0) / 100.0;
            double cEstrutura = ((Math.Clamp(airframeCond, 0.0, 100.0) + Math.Clamp(tiresCond, 0.0, 100.0)) / 2.0) / 100.0;

            double weightedCondition = (0.45 * cMotor) + (0.30 * cAvionics) + (0.25 * cEstrutura);
            double baseValue = tableValue * weightedCondition;

            // Bônus Overhaul Zero Hora
            if (engineCond >= 95.0)
            {
                baseValue *= 1.12; // +12%
            }

            // Penalidade AOG / Sucata
            if (engineCond < 25.0 || tiresCond < 25.0 || airframeCond < 25.0 || avionicsCond < 25.0)
            {
                baseValue *= 0.75; // -25%
            }

            return Math.Round(Math.Max(5000.0, baseValue), 2);
        }

        public static double InstantSaleNet(double marketValue)
        {
            if (marketValue <= 0.0) return 0.0;
            return Math.Round(marketValue * AircraftValuationRules.Default.InstantSaleRate, 2);
        }
    }
}
