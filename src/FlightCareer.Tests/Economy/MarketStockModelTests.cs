using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class MarketStockModelTests
    {
        private static List<string> LoadCsvModels()
        {
            string csvPath = Path.Combine(AppContext.BaseDirectory, "CSV", "aircrafts.csv");
            if (!File.Exists(csvPath))
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "FlightCareer.Infrastructure")))
                {
                    dir = dir.Parent;
                }

                csvPath = Path.Combine(dir!.FullName, "FlightCareer.Infrastructure", "CSV", "aircrafts.csv");
            }

            return File.ReadAllLines(csvPath)
                .Skip(1)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => l.Split(',')[0].Trim())
                .ToList();
        }

        [Fact]
        public void Catalogo_TodoModeloDoCsvEmUmGrupoSo()
        {
            var csvModels = LoadCsvModels();
            var rules = MarketStockRules.LoadDefault();

            Assert.Equal(46, csvModels.Count);

            var jsonModels = rules.Groups.SelectMany(g => g.Models).ToList();
            var duplicates = jsonModels
                .GroupBy(m => m, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            Assert.Empty(duplicates);
            Assert.Equal(csvModels.Count, jsonModels.Count);

            var csvSet = new HashSet<string>(csvModels, StringComparer.OrdinalIgnoreCase);
            var jsonSet = new HashSet<string>(jsonModels, StringComparer.OrdinalIgnoreCase);

            var missingInJson = csvModels.Where(m => !jsonSet.Contains(m)).ToList();
            var extraInJson = jsonModels.Where(m => !csvSet.Contains(m)).ToList();

            Assert.Empty(missingInJson);
            Assert.Empty(extraInJson);
        }

        [Fact]
        public void Fallback_IgualAoJson()
        {
            var fromJson = MarketStockRules.LoadDefault();
            var fallback = MarketStockRules.CreateFallback();

            Assert.Equal(fromJson.RulesVersion, fallback.RulesVersion);
            Assert.Equal(fromJson.MinCorrection, fallback.MinCorrection);
            Assert.Equal(fromJson.MaxCorrection, fallback.MaxCorrection);
            Assert.Equal(fromJson.DealFactors, fallback.DealFactors);
            Assert.Equal(fromJson.CheapRatio, fallback.CheapRatio);
            Assert.Equal(fromJson.FairRatio, fallback.FairRatio);
            Assert.Equal(fromJson.MinMarkup, fallback.MinMarkup);
            Assert.Equal(fromJson.MaxMarkup, fallback.MaxMarkup);
            Assert.Equal(fromJson.MinPriceRatio, fallback.MinPriceRatio);
            Assert.Equal(fromJson.StaleFactor, fallback.StaleFactor);

            Assert.Equal(fromJson.CategoryFallback.Count, fallback.CategoryFallback.Count);
            foreach (var kv in fromJson.CategoryFallback)
            {
                Assert.True(fallback.CategoryFallback.TryGetValue(kv.Key, out var fbVal));
                Assert.Equal(kv.Value, fbVal);
            }

            Assert.Equal(fromJson.Groups.Count, fallback.Groups.Count);
            for (int i = 0; i < fromJson.Groups.Count; i++)
            {
                var jg = fromJson.Groups[i];
                var fg = fallback.Groups[i];
                Assert.Equal(jg.Id, fg.Id);
                Assert.Equal(jg.TargetPerModel, fg.TargetPerModel);
                Assert.Equal(jg.SaleDays, fg.SaleDays);
                Assert.Equal(jg.AnnualHours, fg.AnnualHours);
                Assert.Equal(jg.MaxAirframeHours, fg.MaxAirframeHours);
                Assert.Equal(jg.HomeMinimum, fg.HomeMinimum);
                Assert.Equal(jg.Models, fg.Models);
            }
        }

        [Fact]
        public void Correcao_RespeitaLimites()
        {
            var rules = MarketStockRules.LoadDefault();
            Assert.True(rules.TryGetGroup("treino", out var treino));
            Assert.True(rules.TryGetGroup("executivo", out var executivo));

            Assert.Equal(2.0, MarketStockModel.StockCorrection(0, treino.TargetPerModel, rules));
            Assert.Equal(1.0, MarketStockModel.StockCorrection(3, executivo.TargetPerModel, rules));
            Assert.Equal(0.25, MarketStockModel.StockCorrection(20, treino.TargetPerModel, rules));

            var zeroTarget = new MarketStockGroup("zero", 0.0, 10.0, 100.0, 5000.0, Array.Empty<string>());
            Assert.Equal(0.0, MarketStockModel.ArrivalProbabilityPerHour(0, zeroTarget, rules));
        }

        [Fact]
        public void ModeloForaDaLista_UsaCategoria()
        {
            var rules = MarketStockRules.LoadDefault();

            Assert.Equal("executivo", rules.ResolveGroup("Jato Desconhecido XYZ", "Jato").Id);
            Assert.Equal("turboelice", rules.ResolveGroup("Turboélice XYZ", "Turboélice").Id);
            Assert.Equal("bimotor", rules.ResolveGroup("Bimotor XYZ", "Bimotor Pistão").Id);
            Assert.Equal("desempenho", rules.ResolveGroup("STOL XYZ", "STOL / Utilitário").Id);
            Assert.Equal("desempenho", rules.ResolveGroup("Monomotor XYZ", "Monomotor Pistão").Id);
            Assert.Equal("desempenho", rules.ResolveGroup("Desconhecido", "Categoria Inexistente").Id);
        }

        [Fact]
        public void Coerencia_AviaoNovoTemPoucasHoras()
        {
            var rules = MarketStockRules.LoadDefault();
            var rng = new SystemRandomSource(42);

            foreach (var group in rules.Groups)
            {
                for (int i = 0; i < 20; i++)
                {
                    var cond = MarketStockModel.GenerateCoherentCondition(2026, 2026, 500.0, group, rng);
                    Assert.Equal(20.0, cond.AirframeHours);
                    Assert.True(cond.TsmoHours <= 20.0);
                }
            }
        }

        [Fact]
        public void Coerencia_LimitesValidos()
        {
            var rules = MarketStockRules.LoadDefault();
            var rng = new SystemRandomSource(20261223);

            for (int i = 0; i < 10_000; i++)
            {
                var group = rules.Groups[i % rules.Groups.Count];
                double tbo = group.Id is "treino" or "desempenho" or "bimotor"
                    ? MarketStockModel.PistonTboHours
                    : MarketStockModel.TurbineTboHours;
                int year = 1940 + (int)(rng.NextDouble() * 87);

                var cond = MarketStockModel.GenerateCoherentCondition(year, 2026, tbo, group, rng);

                Assert.InRange(cond.AirframeHours, MarketStockModel.MinAirframeHours, group.MaxAirframeHours);
                Assert.InRange(cond.TsmoHours, 0.0, Math.Min(cond.AirframeHours, tbo));
                Assert.InRange(cond.EngineCondition, 0.0, 100.0);
                Assert.InRange(cond.AirframeCondition, 0.0, 100.0);
                Assert.InRange(cond.AvionicsCondition, 0.0, 100.0);
                Assert.InRange(cond.TiresCondition, 35.0, 100.0);

                Assert.Equal(Math.Round(cond.EngineCondition), cond.EngineCondition);
                Assert.Equal(Math.Round(cond.AirframeCondition), cond.AirframeCondition);
                Assert.Equal(Math.Round(cond.AvionicsCondition), cond.AvionicsCondition);
                Assert.Equal(Math.Round(cond.TiresCondition), cond.TiresCondition);
            }
        }

        [Fact]
        public void JsonInvalido_UsaFallback()
        {
            const string badJson = """
            {
              "rulesVersion": 0,
              "minCorrection": 3.0,
              "maxCorrection": 1.0,
              "dealFactors": { "cheap": -1, "fair": -2, "expensive": -3 },
              "cheapRatio": 0.5,
              "fairRatio": 1.2,
              "minMarkup": 2.0,
              "maxMarkup": 0.5,
              "minPriceRatio": -0.1,
              "staleFactor": 0,
              "groups": [
                {
                  "id": "treino",
                  "targetPerModel": -5,
                  "saleDays": 0,
                  "annualHours": -10,
                  "maxAirframeHours": 5,
                  "models": ["Cessna C152"]
                }
              ]
            }
            """;

            var fallback = MarketStockRules.CreateFallback();
            var parsed = MarketStockRules.LoadFromJson(badJson);

            Assert.Equal(fallback.RulesVersion, parsed.RulesVersion);
            Assert.Equal(fallback.MinCorrection, parsed.MinCorrection);
            Assert.Equal(fallback.MaxCorrection, parsed.MaxCorrection);
            Assert.Equal(fallback.DealFactors, parsed.DealFactors);
            Assert.Equal(fallback.CheapRatio, parsed.CheapRatio);
            Assert.Equal(fallback.FairRatio, parsed.FairRatio);
            Assert.Equal(fallback.MinMarkup, parsed.MinMarkup);
            Assert.Equal(fallback.MaxMarkup, parsed.MaxMarkup);
            Assert.Equal(fallback.MinPriceRatio, parsed.MinPriceRatio);
            Assert.Equal(fallback.StaleFactor, parsed.StaleFactor);

            Assert.True(parsed.TryGetGroup("treino", out var treino));
            Assert.True(fallback.TryGetGroup("treino", out var fbTreino));
            Assert.Equal(fbTreino.TargetPerModel, treino.TargetPerModel);
            Assert.Equal(fbTreino.SaleDays, treino.SaleDays);
            Assert.Equal(fbTreino.AnnualHours, treino.AnnualHours);
            Assert.Equal(fbTreino.MaxAirframeHours, treino.MaxAirframeHours);
        }

        [Fact]
        public void HomeMinimum_JsonAusenteOuNegativo_UsaFallback()
        {
            const string json = """
            {
              "rulesVersion": 2,
              "groups": [
                {
                  "id": "treino",
                  "targetPerModel": 7.5,
                  "saleDays": 4,
                  "annualHours": 300,
                  "maxAirframeHours": 15000,
                  "models": ["Cessna C152"]
                },
                {
                  "id": "raro",
                  "targetPerModel": 0.15,
                  "saleDays": 20,
                  "annualHours": 800,
                  "maxAirframeHours": 40000,
                  "models": ["ES30"]
                },
                {
                  "id": "desempenho",
                  "targetPerModel": 4.05,
                  "saleDays": 5,
                  "annualHours": 120,
                  "maxAirframeHours": 8000,
                  "homeMinimum": -1,
                  "models": ["Cirrus SR22"]
                },
                {
                  "id": "bimotor",
                  "targetPerModel": 4.5,
                  "saleDays": 6,
                  "annualHours": 150,
                  "maxAirframeHours": 12000,
                  "homeMinimum": 0,
                  "models": ["Diamond DA62"]
                },
                {
                  "id": "executivo",
                  "targetPerModel": 3,
                  "saleDays": 10,
                  "annualHours": 350,
                  "maxAirframeHours": 20000,
                  "homeMinimum": 2,
                  "models": ["Pilatus PC-24"]
                },
                {
                  "id": "custom_sem_campo",
                  "targetPerModel": 1,
                  "saleDays": 10,
                  "annualHours": 100,
                  "maxAirframeHours": 5000,
                  "models": ["Modelo A"]
                },
                {
                  "id": "custom_negativo",
                  "targetPerModel": 1,
                  "saleDays": 10,
                  "annualHours": 100,
                  "maxAirframeHours": 5000,
                  "homeMinimum": -2,
                  "models": ["Modelo B"]
                }
              ]
            }
            """;

            var parsed = MarketStockRules.LoadFromJson(json);

            Assert.True(parsed.TryGetGroup("treino", out var treino));
            Assert.Equal(1, treino.HomeMinimum);

            Assert.True(parsed.TryGetGroup("raro", out var raro));
            Assert.Equal(0, raro.HomeMinimum);

            Assert.True(parsed.TryGetGroup("desempenho", out var desempenho));
            Assert.Equal(1, desempenho.HomeMinimum);

            Assert.True(parsed.TryGetGroup("bimotor", out var bimotor));
            Assert.Equal(0, bimotor.HomeMinimum);

            Assert.True(parsed.TryGetGroup("executivo", out var executivo));
            Assert.Equal(2, executivo.HomeMinimum);

            Assert.True(parsed.TryGetGroup("custom_sem_campo", out var customSem));
            Assert.Equal(0, customSem.HomeMinimum);

            Assert.True(parsed.TryGetGroup("custom_negativo", out var customNeg));
            Assert.Equal(0, customNeg.HomeMinimum);
        }
    }
}
