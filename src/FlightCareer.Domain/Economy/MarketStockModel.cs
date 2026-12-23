using System;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Estado coerente sorteado para um anúncio de aeronave usada no Mercado.</summary>
    public sealed record CoherentAircraftCondition(
        double AirframeHours,
        double TsmoHours,
        double EngineCondition,
        double AirframeCondition,
        double AvionicsCondition,
        double TiresCondition);

    /// <summary>
    /// Fórmulas puras de estoque por modelo, entradas, saídas, quedas de preço e coerência de estado do Mercado.
    /// </summary>
    public static class MarketStockModel
    {
        public const double MinAirframeHours = 20.0;
        public const int MaxAgeForHours = 30;
        public const double HoursUniformMin = 0.5;
        public const double HoursUniformMax = 1.5;

        public const double FirstPriceDropAgeHours = 72.0;
        public const int MaxPriceDrops = 3;
        public const double PriceDropCooldownHours = 24.0;
        public const double MinPriceDropPercent = 0.03;
        public const double MaxPriceDropPercent = 0.07;

        public const double PistonTboHours = 500.0;
        public const double TurbineTboHours = 900.0;

        public const double PlayerCheapSaleChance = 0.08;
        public const double PlayerFairSaleChance = 0.025;
        public const double PlayerExpensiveSaleChance = 0.003;
        public const double PlayerBrokerageNetFactor = 0.92;

        public static double StockCorrection(int activeNpcCount, double targetPerModel, MarketStockRules rules)
        {
            double denom = Math.Max(targetPerModel, 1.0);
            double raw = 1.0 + ((targetPerModel - activeNpcCount) / denom);
            return Math.Clamp(raw, rules.MinCorrection, rules.MaxCorrection);
        }

        public static double ArrivalProbabilityPerHour(int activeNpcCount, MarketStockGroup group, MarketStockRules rules)
        {
            if (group.TargetPerModel <= 0.0 || group.SaleDays <= 0.0)
                return 0.0;

            double correction = StockCorrection(activeNpcCount, group.TargetPerModel, rules);
            double ratePerHour = (group.TargetPerModel / (group.SaleDays * 24.0)) * correction;
            return 1.0 - Math.Exp(-ratePerHour);
        }

        public static double SaleProbabilityPerHour(
            double baseMarketValue,
            double askingPrice,
            MarketStockGroup group,
            MarketStockRules rules)
        {
            if (group.SaleDays <= 0.0)
                return 0.0;

            double asking = askingPrice > 0.0 ? askingPrice : 1.0;
            double dealRatio = baseMarketValue / asking;

            double factor = dealRatio >= rules.CheapRatio
                ? rules.DealFactors.Cheap
                : dealRatio >= rules.FairRatio
                    ? rules.DealFactors.Fair
                    : rules.DealFactors.Expensive;

            double ratePerHour = factor / (group.SaleDays * 24.0);
            return 1.0 - Math.Exp(-ratePerHour);
        }

        public static double ApplyPriceDrop(
            double currentAskingPrice,
            double baseMarketValue,
            double dropPercent,
            double minPriceRatio)
        {
            double floor = Math.Round(baseMarketValue * minPriceRatio, 2);
            if (currentAskingPrice <= floor)
                return currentAskingPrice;

            double dropped = Math.Round(currentAskingPrice * (1.0 - dropPercent), 2);
            return Math.Max(floor, dropped);
        }

        public static double StaleRemovalHours(MarketStockGroup group, MarketStockRules rules) =>
            group.SaleDays * 24.0 * rules.StaleFactor;

        public static int SampleInitialStockCount(double targetPerModel, IRandomSource random)
        {
            if (targetPerModel <= 0.0)
                return 0;

            int baseCount = (int)Math.Floor(targetPerModel);
            double fractional = targetPerModel - baseCount;
            return baseCount + (fractional > 0.0 && random.NextDouble() < fractional ? 1 : 0);
        }

        public static double SampleInitialBackdateHours(MarketStockGroup group, IRandomSource random) =>
            ClampUnit(random.NextDouble()) * group.SaleDays * 24.0;

        public static double SampleMarkupRatio(MarketStockRules rules, IRandomSource random) =>
            rules.MinMarkup + (ClampUnit(random.NextDouble()) * (rules.MaxMarkup - rules.MinMarkup));

        public static double SamplePriceDropPercent(IRandomSource random) =>
            MinPriceDropPercent + (ClampUnit(random.NextDouble()) * (MaxPriceDropPercent - MinPriceDropPercent));

        public static CoherentAircraftCondition GenerateCoherentCondition(
            int yearOfManufacture,
            int referenceYear,
            double tboHours,
            MarketStockGroup group,
            IRandomSource random)
        {
            int age = Math.Max(0, referenceYear - yearOfManufacture);
            double hoursFactor = Uniform(random, HoursUniformMin, HoursUniformMax);
            double rawHours = Math.Min(age, MaxAgeForHours) * group.AnnualHours * hoursFactor;
            double airframeHours = Math.Round(Math.Clamp(rawHours, MinAirframeHours, group.MaxAirframeHours), 0);

            double rawTsmo = Math.Round(Uniform(random, 0.0, 1.0) * tboHours, 1);
            double tsmoHours = Math.Min(airframeHours, Math.Min(tboHours, rawTsmo));

            double tboRatio = tboHours > 0.0 ? tsmoHours / tboHours : 0.0;
            double engine = Math.Clamp(Math.Round(100.0 - (30.0 * tboRatio) - Uniform(random, 0.0, 30.0)), 0.0, 100.0);
            double airframe = Math.Clamp(Math.Round(100.0 - (35.0 * (airframeHours / group.MaxAirframeHours)) - Uniform(random, 0.0, 15.0)), 0.0, 100.0);
            double avionics = Math.Clamp(Math.Round(100.0 - Math.Min(30, age) - Uniform(random, 0.0, 20.0)), 0.0, 100.0);
            double tires = Math.Clamp(Math.Round(Uniform(random, 35.0, 100.0)), 0.0, 100.0);

            return new CoherentAircraftCondition(airframeHours, tsmoHours, engine, airframe, avionics, tires);
        }

        private static double Uniform(IRandomSource random, double min, double max) =>
            min + (ClampUnit(random.NextDouble()) * (max - min));

        private static double ClampUnit(double sample)
        {
            if (double.IsNaN(sample) || sample <= 0.0) return 0.0;
            if (sample >= 1.0) return 1.0;
            return sample;
        }
    }
}
