using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>Correções da análise dos 30 voos de 2026-12-14 (B-22, B-23, B-24 e B-26).</summary>
    public class WearFixes20261214Tests
    {
        private sealed class FixedRandom : IRandomSource
        {
            private readonly double _val;
            public FixedRandom(double val) => _val = val;
            public double NextDouble() => _val;
        }

        private const double Redline = 2550.0;
        private static readonly string[] C152Features = { "piston", "singleEngine", "fixedGear", "highWing" };
        private static readonly PartCatalog Parts = PartCatalog.LoadDefault();
        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private static readonly WearRuleCatalog Rules = WearRuleCatalog.LoadDefault();

        private static AircraftPart Part(string id, double health, int engine = 0) =>
            new() { Id = Guid.NewGuid(), PartId = id, EngineIndex = engine, Health = health };

        private static List<string> RunRpm(params (double Rpm, double Seconds)[] steps)
        {
            var limits = new List<AircraftLimit> { new(LimitKeys.RpmRedline, Redline, "rpm", LimitSource.POH, "teste") };
            var profile = new AircraftLimitProfile("C152T", "A", 1, new[] { "C152T" }, new[] { "C152T" }, limits, C152Features, 1);
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var engine = new PartWearEngine(Parts, Rules);
            var parts = new[] { Part("engine.cylinders", 100.0, 1) };
            var log = new List<string>();

            foreach (var (rpm, seconds) in steps)
            {
                var frame = new SensorFrame(new Dictionary<string, double>
                {
                    ["eng-rpm:1"] = rpm,
                    ["eng-max-reached-rpm:1"] = rpm,
                    ["eng-combustion:1"] = 1.0
                }, DateTime.UtcNow, 1.0);

                for (double t = 0; t < seconds; t += 1.0)
                {
                    var r = engine.ApplyTick(parts, frame, 1.0 / 3600.0, C152Features, resolver, profile);
                    log.AddRange(r.Inspections.Select(i => i.DefectCode));
                    if (r.Exceedances.Any(e => e.RuleId == "piston_rpm_overspeed")) log.Add("excedencia");
                }
            }

            return log;
        }

        [Fact]
        public void B22_TempoNaFaixaLeve_NaoContaParaInspecaoDaSevera()
        {
            // 10 min em 'warning' e só 2 s em 'severe' (1,09×): antes a inspeção saía no 1º segundo
            Assert.DoesNotContain("ENGINE_OVERSPEED_INSPECTION", RunRpm((Redline * 1.05, 600), (Redline * 1.09, 2)));
        }

        [Fact]
        public void B22_HistereseNaoContaComoTempoSevero()
        {
            // 2 s acima do corte e 60 s só retidos pela histerese (1,07× entre 1,06 e 1,08)
            Assert.DoesNotContain("ENGINE_OVERSPEED_INSPECTION", RunRpm((Redline * 1.09, 2), (Redline * 1.07, 60)));
        }

        [Theory]
        [InlineData(9, 0)]
        [InlineData(11, 1)]
        public void B22_InspecaoSaiCom10SegundosNaSevera(int seconds, int expected)
        {
            Assert.Equal(expected, RunRpm((Redline * 1.09, seconds)).Count(x => x == "ENGINE_OVERSPEED_INSPECTION"));
        }

        [Fact]
        public void B26_SubidaAPlenoDoC152_NaoAbreExcedencia()
        {
            Assert.Empty(RunRpm((2618.0, 300)));
            Assert.Contains("excedencia", RunRpm((2630.0, 5)));
        }

        private static PartFailureEngine Failures(double random) =>
            new(Components, Parts, EngineClass.Piston, new FixedRandom(random));

        [Fact]
        public void B23_PneuEmZero_NaoQuebraSozinho_MasOSorteioDoPousoPega()
        {
            var tire = new[] { Part("tires.main", 0.0) };
            Assert.Empty(Failures(0.5).Evaluate(tire, 1.0 / 3600.0, _ => true, Array.Empty<ComponentKind>()));
            Assert.Single(Failures(0.5).Evaluate(tire, 1.0 / 3600.0, _ => true, Array.Empty<ComponentKind>(), landed: true));
        }

        [Fact]
        public void B23_PneuEmZero_NoArNaoPaneia()
        {
            Assert.Empty(Failures(0.0).Evaluate(new[] { Part("tires.main", 0.0) }, 1.0 / 3600.0, _ => false, Array.Empty<ComponentKind>()));
        }

        [Theory]
        [InlineData(20.0, 0.0, 0.001)]
        [InlineData(10.0, 0.09, 0.11)]
        [InlineData(5.0, 0.30, 0.34)]
        [InlineData(0.5, 0.85, 0.95)]
        [InlineData(0.0, 1.0, 1.0)]
        public void B23_ChancePorPousoCresceComODesgaste(double health, double min, double max)
        {
            Assert.InRange(Failures(0.0).CalculateProbability(Part("tires.main", health), 1.0 / 3600.0, landed: true), min, max);
        }

        [Fact]
        public void B23_SorteioPorPousoNaoAtingePecaDeVidaEmHoras()
        {
            var engine = Failures(0.0);
            var part = Part("engine.cylinders", 5.0, 1);
            Assert.Equal(engine.CalculateProbability(part, 0.001), engine.CalculateProbability(part, 0.001, landed: true), 12);
        }

        private static double BrakeLoss(string[] features, double pct)
        {
            var pads = Part("brakes.pads_discs", 100.0);
            new PartWearEngine(Parts, Rules).ApplyEvent(new[] { pads }, WearRuleMetrics.BrakeEnergyPctRef, pct, features);
            return 100.0 - pads.Health;
        }

        [Fact]
        public void B24_ParadaNormalDoC152NaoGastaExtra_JatoMantemLimites()
        {
            Assert.Equal(0.0, BrakeLoss(C152Features, 114.0), 6);
            Assert.Equal(0.35, BrakeLoss(C152Features, 140.0), 6);
            Assert.Equal(1.4, BrakeLoss(C152Features, 190.0), 6);
            Assert.Equal(1.4, BrakeLoss(new[] { "jet", "multiEngine" }, 114.0), 6);
        }

        [Fact]
        public void B24_FreioEmPulsos_SoContaVelocidadePerdidaComFreio()
        {
            var deriver = new PartEventDeriver();
            var events = new List<DerivedPartEvent>();
            double gs = 60.0;
            // Pulsos de 1 s com freio (perde 4 kt) e 1 s solto (perde 4 kt por arrasto), até parar
            for (int i = 0; gs >= 0.0; i++, gs -= 4.0)
            {
                double brake = i % 2 == 0 ? 32767.0 : 0.0;
                events.AddRange(deriver.Update(new SensorFrame(new Dictionary<string, double>
                {
                    ["ctx-sim-on-ground"] = 1.0,
                    ["ctx-ground-velocity"] = gs,
                    ["brake-left-position"] = brake,
                    ["brake-right-position"] = brake,
                    ["brake-parking-position"] = 0.0,
                    ["af-design-speed-vs0"] = 33.0
                }, DateTime.UtcNow, 1.0), 1.0, C152Features));
            }

            // Energia total de 60 kt a 0 = 196 % da referência; só a metade dos pulsos conta
            var ev = Assert.Single(events, e => e.MetricKey == WearRuleMetrics.BrakeEnergyPctRef);
            Assert.InRange(ev.Value, 80.0, 105.0);
        }
    }
}
