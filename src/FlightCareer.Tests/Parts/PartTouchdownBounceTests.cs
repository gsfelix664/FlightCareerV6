using System;
using System.Collections.Generic;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>
    /// B-5: o quique (toque marcado como bounce logo depois do contato anterior) é o mesmo pouso.
    /// Cada métrica de toque só é aplicada de novo se o valor piorar.
    /// </summary>
    public class PartTouchdownBounceTests
    {
        private static readonly PartCatalog PartsCatalog = PartCatalog.LoadDefault();
        private static readonly WearRuleCatalog WearRules = WearRuleCatalog.LoadDefault();

        private static readonly string[] Features =
            { "piston", "fixedPitchProp", "fixedGear", "tricycleGear", "carbureted", "naturallyAspirated", "unpressurized" };

        private static AircraftLimitProfile Profile() => new(
            "C152", "A", 1,
            new[] { "Cessna 152", "C152" },
            new[] { "C152" },
            new List<AircraftLimit>(),
            Features,
            1);

        private static (PartFlightTracker Tracker, AircraftPart Part) Start(string partId = "tires.main")
        {
            var resolver = new AircraftLimitResolver(new[] { Profile() }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var tracker = new PartFlightTracker(PartsCatalog, WearRules, resolver);
            var part = new AircraftPart { Id = Guid.NewGuid(), PartId = partId, Health = 100.0 };
            tracker.Begin(new[] { part }, Profile(), Features);
            return (tracker, part);
        }

        private static void AdvanceSimSeconds(PartFlightTracker tracker, double seconds)
        {
            var now = DateTime.UtcNow;
            var frame = new SensorFrame(new Dictionary<string, double>(), now, 1.0);
            tracker.ProcessTick(frame, seconds / 3600.0, now);
        }

        [Fact]
        public void QuiqueMaisLeve_NaoReaplicaDano()
        {
            var (tracker, tires) = Start();
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);
            double afterFirst = tires.Health;
            Assert.True(afterFirst < 100.0);

            AdvanceSimSeconds(tracker, 1.0);
            var res = tracker.ProcessTouchdown(500.0, null, null, null, isBounce: true);

            Assert.Equal(afterFirst, tires.Health, 9);
            Assert.Equal(0.0, res.TotalDamageApplied, 9);
            Assert.Equal(1, tires.CyclesSinceReplacement);
        }

        [Fact]
        public void QuiqueIgual_NaoReaplicaDano()
        {
            var (tracker, tires) = Start();
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);
            double afterFirst = tires.Health;

            AdvanceSimSeconds(tracker, 1.0);
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: true);

            Assert.Equal(afterFirst, tires.Health, 9);
        }

        [Fact]
        public void QuiquePior_AplicaDano()
        {
            var (tracker, tires) = Start();
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);
            double afterFirst = tires.Health;

            AdvanceSimSeconds(tracker, 1.0);
            var res = tracker.ProcessTouchdown(1000.0, null, null, null, isBounce: true);

            Assert.True(tires.Health < afterFirst, "2º toque mais duro deve causar dano");
            Assert.True(res.TotalDamageApplied > 0);
            Assert.Equal(1, tires.CyclesSinceReplacement);
        }

        [Fact]
        public void NovoPouso_AplicaDanoDeNovo()
        {
            var (tracker, tires) = Start();
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);
            double afterFirst = tires.Health;

            AdvanceSimSeconds(tracker, 1.0);
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);

            Assert.True(tires.Health < afterFirst, "Pouso novo (não bounce) conta de novo");
            Assert.Equal(2, tires.CyclesSinceReplacement);
        }

        [Fact]
        public void BounceForaDaJanela_AbreSequenciaNova()
        {
            var (tracker, tires) = Start();
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: false);
            double afterFirst = tires.Health;

            // Ex.: quique na decolagem de um toque e arremetida, bem depois do pouso
            AdvanceSimSeconds(tracker, PartFlightTracker.BounceSequenceWindowSeconds + 5.0);
            tracker.ProcessTouchdown(700.0, null, null, null, isBounce: true);

            Assert.True(tires.Health < afterFirst, "Fora da janela o toque não é o mesmo pouso");
            Assert.Equal(1, tires.CyclesSinceReplacement);
        }

        [Fact]
        public void MetricasSaoIndependentes_InclinacaoPiorAplicaMesmoComFpmMenor()
        {
            var (tracker, wingtip) = Start("wing.tips_winglets");

            tracker.ProcessTouchdown(300.0, null, 2.0, null, isBounce: false);
            double afterFirst = wingtip.Health;

            AdvanceSimSeconds(tracker, 1.0);
            var res = tracker.ProcessTouchdown(200.0, null, 15.0, null, isBounce: true);

            Assert.True(wingtip.Health < afterFirst, "Inclinação pior no quique deve aplicar a regra de ponta de asa");
            Assert.True(res.TotalDamageApplied > 0);
        }
    }
}
