using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Ponto da curva de depreciação por idade da aeronave.</summary>
    public sealed record AgeCurvePoint(int Age, double Factor);

    /// <summary>Faixa de anos de produção de um modelo.</summary>
    public sealed record ProductionYearRange(int First, int? Last);

    /// <summary>
    /// Regras e tabela de valor de mercado por idade e modelo carregadas de aircraft_valuation.json.
    /// </summary>
    public sealed record AircraftValuationRules(
        IReadOnlyList<AgeCurvePoint> AgeCurve,
        double InstantSaleRate,
        int DefaultYear,
        int OutOfProductionDefaultYear,
        IReadOnlySet<string> OutOfProductionModels,
        IReadOnlyDictionary<string, ProductionYearRange> ProductionYears)
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<AircraftValuationRules> _default = new(() => LoadDefault());
        public static AircraftValuationRules Default => _default.Value;

        public int InstantSaleDiscountPercent => (int)Math.Round((1.0 - InstantSaleRate) * 100.0);

        public static AircraftValuationRules LoadDefault() => Load(null);

        public static AircraftValuationRules Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "aircraft_valuation.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "aircraft_valuation.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "aircraft_valuation.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "aircraft_valuation.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "aircraft_valuation.json")
                };

            foreach (var path in candidates)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        return LoadFromJson(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AircraftValuationRules] Falha ao ler '{path}': {ex.Message}");
                }
            }

            return CreateFallback();
        }

        public static AircraftValuationRules LoadFromJson(string json)
        {
            var dto = JsonSerializer.Deserialize<AircraftValuationRulesDto>(json, JsonOpts);
            if (dto == null) return CreateFallback();

            var fallback = CreateFallback();

            var curve = dto.AgeCurve is { Count: > 0 }
                ? dto.AgeCurve
                    .OrderBy(p => p.Age)
                    .Select(p => new AgeCurvePoint(p.Age, p.Factor))
                    .ToList()
                : fallback.AgeCurve;

            double instantSaleRate = dto.InstantSaleRate > 0.0 && dto.InstantSaleRate <= 1.0
                ? dto.InstantSaleRate
                : fallback.InstantSaleRate;

            int defaultYear = dto.DefaultYear > 1900 ? dto.DefaultYear : fallback.DefaultYear;
            int outOfProdDefaultYear = dto.OutOfProductionDefaultYear > 1900
                ? dto.OutOfProductionDefaultYear
                : fallback.OutOfProductionDefaultYear;

            IReadOnlySet<string> outOfProdModels = dto.OutOfProductionModels is { Count: > 0 }
                ? new HashSet<string>(
                    dto.OutOfProductionModels
                        .Where(m => !string.IsNullOrWhiteSpace(m))
                        .Select(m => m.Trim()),
                    StringComparer.OrdinalIgnoreCase)
                : fallback.OutOfProductionModels;

            IReadOnlyDictionary<string, ProductionYearRange> productionYears = dto.ProductionYears is { Count: > 0 }
                ? dto.ProductionYears
                    .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null && kv.Value.First > 1900)
                    .ToDictionary(
                        kv => kv.Key.Trim(),
                        kv => new ProductionYearRange(kv.Value.First, kv.Value.Last),
                        StringComparer.OrdinalIgnoreCase)
                : fallback.ProductionYears;

            if (productionYears.Count == 0)
            {
                productionYears = fallback.ProductionYears;
            }

            return new AircraftValuationRules(
                curve,
                instantSaleRate,
                defaultYear,
                outOfProdDefaultYear,
                outOfProdModels,
                productionYears);
        }

        public static AircraftValuationRules CreateFallback()
        {
            var curve = new List<AgeCurvePoint>
            {
                new(0, 1.00),
                new(1, 0.92),
                new(5, 0.77),
                new(10, 0.61),
                new(20, 0.47),
                new(30, 0.36),
                new(40, 0.28),
                new(50, 0.20)
            };

            var outOfProd = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Piper J-3 Cub",
                "CAP-4",
                "Cessna C152",
                "Cessna 188 AGTruck",
                "Cessna 207T Stationair",
                "Beechcraft Bonanza V35",
                "Piper PA28-236 Dakota",
                "Cessna 404 Titan",
                "DHC-6-300 Twin",
                "A310"
            };

            var productionYears = new Dictionary<string, ProductionYearRange>(StringComparer.OrdinalIgnoreCase)
            {
                ["A320neo"] = new(2016, null),
                ["A330-200"] = new(1998, null),
                ["A330-BelugaXL"] = new(2018, 2024),
                ["747-8i"] = new(2011, 2017),
                ["C172SP G1000"] = new(2005, null),
                ["C208B"] = new(1990, null),
                ["NXCub"] = new(2019, null),
                ["DHC-6-300 Twin"] = new(1969, 1988),
                ["Flight Design CT"] = new(1997, null),
                ["ES30"] = new(2024, null),
                ["PC-12 NGX"] = new(2020, null),
                ["Piper PA28-236 Dakota"] = new(1979, 1994),
                ["Robin DR400"] = new(1972, null),
                ["Beechcraft Bonanza"] = new(1968, null),
                ["Cessna C152"] = new(1977, 1985),
                ["Cessna Citation CJ4"] = new(2010, null),
                ["Beechcraft King Air"] = new(2009, null),
                ["Asobo TBM 930"] = new(2016, 2019),
                ["CAP-4"] = new(1940, 1948),
                ["C400 Corvalis"] = new(2008, 2013),
                ["737 Max 8"] = new(2017, null),
                ["A400M"] = new(2013, null),
                ["A321"] = new(1994, 2021),
                ["A310"] = new(1983, 1998),
                ["Beechcraft King Air C90GTx"] = new(2010, 2021),
                ["Boeing 747-400 Global Supertanker"] = new(1989, 2009),
                ["Boeing 747-400"] = new(1989, 2009),
                ["Airbus A321LR"] = new(2018, null),
                ["Airbus A330-300"] = new(1993, 2020),
                ["Beechcraft King Air 250"] = new(2011, 2020),
                ["Piper J-3 Cub"] = new(1938, 1947),
                ["Diamond DA40NG"] = new(2010, null),
                ["Diamond DA62"] = new(2015, null),
                ["Beechcraft Bonanza G36"] = new(2006, null),
                ["Cessna 188 AGTruck"] = new(1972, 1983),
                ["Cessna 404 Titan"] = new(1976, 1982),
                ["Cessna 408 SkyCourier"] = new(2022, null),
                ["Boeing 787-10 Dreamliner"] = new(2018, null),
                ["Cessna Citation Longitude"] = new(2019, null),
                ["Cirrus SR22"] = new(2001, null),
                ["Pilatus PC-24"] = new(2018, null),
                ["ATR 42-600"] = new(2012, null),
                ["ATR 72-600"] = new(2011, null),
                ["Beechcraft Bonanza V35"] = new(1966, 1982),
                ["Beechcraft Baron G58"] = new(2006, null),
                ["Cessna 207T Stationair"] = new(1969, 1984)
            };

            return new AircraftValuationRules(curve, 0.80, 2012, 1980, outOfProd, productionYears);
        }

        public (int First, int Last) ProductionRange(string? model, int currentYear)
        {
            int first = 1975;
            int last = currentYear;

            if (!string.IsNullOrWhiteSpace(model) &&
                ProductionYears.TryGetValue(model.Trim(), out var range))
            {
                first = range.First;
                last = range.Last.HasValue
                    ? Math.Min(range.Last.Value, currentYear)
                    : currentYear;
            }

            if (first > last)
            {
                first = last;
            }

            return (first, last);
        }

        public bool IsOutOfProduction(string? model)
        {
            return !string.IsNullOrWhiteSpace(model) && OutOfProductionModels.Contains(model.Trim());
        }

        public int DefaultYearFor(string? model)
        {
            return IsOutOfProduction(model) ? OutOfProductionDefaultYear : DefaultYear;
        }

        public double AgeFactor(string? model, int year, int referenceYear)
        {
            if (IsOutOfProduction(model))
                return 1.0;

            int age = referenceYear - year;
            if (age <= 0 || AgeCurve.Count == 0)
                return 1.0;

            if (age <= AgeCurve[0].Age)
                return AgeCurve[0].Factor;

            if (age >= AgeCurve[^1].Age)
                return AgeCurve[^1].Factor;

            for (int i = 0; i < AgeCurve.Count - 1; i++)
            {
                var p0 = AgeCurve[i];
                var p1 = AgeCurve[i + 1];
                if (age >= p0.Age && age <= p1.Age)
                {
                    if (p1.Age == p0.Age) return p0.Factor;
                    return p0.Factor + ((double)(age - p0.Age) / (p1.Age - p0.Age)) * (p1.Factor - p0.Factor);
                }
            }

            return AgeCurve[^1].Factor;
        }

        private sealed class AircraftValuationRulesDto
        {
            public List<AgeCurvePointDto>? AgeCurve { get; set; }
            public double InstantSaleRate { get; set; }
            public int DefaultYear { get; set; }
            public int OutOfProductionDefaultYear { get; set; }
            public List<string>? OutOfProductionModels { get; set; }
            public string? ProductionYearsSource { get; set; }
            public Dictionary<string, ProductionYearRangeDto>? ProductionYears { get; set; }
        }

        private sealed class AgeCurvePointDto
        {
            public int Age { get; set; }
            public double Factor { get; set; }
        }

        private sealed class ProductionYearRangeDto
        {
            public int First { get; set; }
            public int? Last { get; set; }
        }
    }
}
