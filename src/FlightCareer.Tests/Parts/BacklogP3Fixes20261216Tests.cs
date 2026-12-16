using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Xp;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>Correções do backlog P3 de 2026-12-16: B-21, B-33 e B-38.</summary>
    public class BacklogP3Fixes20261216Tests
    {
        private static readonly PartCatalog Parts = PartCatalog.LoadDefault();
        private static readonly WearRuleCatalog Rules = WearRuleCatalog.LoadDefault();

        private static AircraftPart Part(string id, double health, int engine = 0) =>
            new() { Id = Guid.NewGuid(), PartId = id, EngineIndex = engine, Health = health };

        [Fact]
        public void B21_AgregadoNaoDependeDaOrdemDasPecas()
        {
            var rnd = new Random(21);
            for (int caso = 0; caso < 20_000; caso++)
            {
                var parts = Enumerable.Range(0, 8)
                    .Select(_ => new AircraftPart { Id = Guid.NewGuid(), PartId = "x", Health = Math.Round(80 + rnd.NextDouble() * 15, 1) })
                    .ToList();
                double expected = PartComponentBridge.AggregateHealth(parts);
                Assert.Equal(expected, PartComponentBridge.AggregateHealth(parts.OrderBy(_ => rnd.Next()).ToList()));
            }
        }

        private static List<string> ColdOilInspections(IReadOnlyList<string> features)
        {
            var deriver = new PartEventDeriver();
            deriver.ConfigureEngine(new EngineLimitsConfig { RpmRedline = 2550.0 });
            var engine = new PartWearEngine(Parts, Rules);
            var parts = Parts.PartsFor(features).Select(d => Part(d.Id, 100.0, d.PerEngine ? 1 : 0)).ToArray();
            var found = new List<string>();
            // Dia frio: óleo 8 °C acima do ar, CHT quente, potência de cruzeiro por 7 min (o C152 de 16/12 num dia de 5 °C)
            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["eng-rpm:1"] = 2450.0,
                ["eng-combustion:1"] = 1.0,
                ["eng-cht:1"] = 200.0,
                ["oil-temperature:1"] = 13.0
            }, DateTime.UtcNow, 1.0);
            for (int s = 0; s < 420; s++)
            {
                foreach (var ev in deriver.Update(frame, 1.0, features).Where(e => e.MetricKey == WearRuleMetrics.HighPowerColdOilMinutes))
                    found.AddRange(engine.ApplyEvent(parts, ev.MetricKey, ev.Value, features).Inspections.Select(i => i.DefectCode));
            }
            return found;
        }

        [Fact]
        public void B33_OleoFrio_NaoPuneOC152_ContinuaValendoParaOsOutros()
        {
            var c152 = new AircraftLimitCatalogLoader().LoadProfiles().Single(p => p.AircraftId == "Cessna C152");
            Assert.Contains(AircraftFeatures.OilTempUnreliable, c152.Features);

            Assert.DoesNotContain("COLD_OIL_OVERSTRESS_INSPECTION", ColdOilInspections(c152.Features.ToList()));
            Assert.Contains("COLD_OIL_OVERSTRESS_INSPECTION",
                ColdOilInspections(c152.Features.Where(f => f != AircraftFeatures.OilTempUnreliable).ToList()));
        }

        [Theory]
        [InlineData(119, "EXCELENTE (MANTEIGA)")]
        [InlineData(120, "EXCELENTE")]
        [InlineData(250, "EXCELENTE")]
        [InlineData(294, "BOM (TOQUE FORTE)")]
        [InlineData(400, "BOM")]
        public void B38_RotuloSegueAsFaixasDoXp(double fpm, string expected)
        {
            var svc = new FlightQualityService();
            svc.RecordTouchdownFpm(fpm);
            Assert.Equal(expected, svc.GetRating());
        }

        [Fact]
        public void B38_FaixasIguaisAsDoXp()
        {
            var xp = XpRules.LoadDefault();
            var quality = new FlightQualityRules();
            Assert.Equal(xp.Quality.ButterFpmMax, quality.ButterFpmMax);
            Assert.Equal(xp.Quality.FirmFpmMax, quality.FirmFpmMax);
        }
    }
}
