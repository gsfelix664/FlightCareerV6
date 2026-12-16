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

    /// <summary>
    /// Regras e tabela de valor de mercado por idade e modelo carregadas de aircraft_valuation.json.
    /// </summary>
    public sealed record AircraftValuationRules(
        IReadOnlyList<AgeCurvePoint> AgeCurve,
        double InstantSaleRate,
        int DefaultYear,
        int OutOfProductionDefaultYear,
        IReadOnlySet<string> OutOfProductionModels)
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

            return new AircraftValuationRules(
                curve,
                instantSaleRate,
                defaultYear,
                outOfProdDefaultYear,
                outOfProdModels);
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

            return new AircraftValuationRules(curve, 0.80, 2012, 1980, outOfProd);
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
        }

        private sealed class AgeCurvePointDto
        {
            public int Age { get; set; }
            public double Factor { get; set; }
        }
    }
}
