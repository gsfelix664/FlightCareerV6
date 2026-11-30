using System;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionProgressCodecTests
    {
        [Fact]
        public void RoundTrip()
        {
            var original = new MissionProgress(
                CompletedStops: 1,
                VisitedWaypoints: new[] { "Ponto de Reporte VFR", "SBST" },
                LastSegmentFuelGal: 24.5);

            string json = MissionProgressCodec.Serialize(original);
            var restored = MissionProgressCodec.Deserialize(json);

            Assert.NotNull(restored);
            Assert.Equal(1, restored!.CompletedStops);
            Assert.Equal(new[] { "Ponto de Reporte VFR", "SBST" }, restored.VisitedWaypoints);
            Assert.Equal(24.5, restored.LastSegmentFuelGal);

            var withoutFuel = new MissionProgress(0, Array.Empty<string>(), null);
            var restoredWithoutFuel = MissionProgressCodec.Deserialize(MissionProgressCodec.Serialize(withoutFuel));
            Assert.NotNull(restoredWithoutFuel);
            Assert.Equal(0, restoredWithoutFuel!.CompletedStops);
            Assert.Empty(restoredWithoutFuel.VisitedWaypoints);
            Assert.Null(restoredWithoutFuel.LastSegmentFuelGal);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("{quebrado")]
        [InlineData("texto")]
        public void TextoVazioOuInvalido_Null(string? input)
        {
            var result = MissionProgressCodec.Deserialize(input);
            Assert.Null(result);
        }

        [Fact]
        public void Merge_ProgressoNuncaDiminui_EFiltraPontosDaMissao()
        {
            var previous = new MissionProgress(
                CompletedStops: 2,
                VisitedWaypoints: new[] { "Ponto A" },
                LastSegmentFuelGal: 30.0);

            var merged = MissionProgressCodec.Merge(
                previous: previous,
                completedStops: 1,
                allowedWaypoints: new[] { "Ponto A", "Ponto B" },
                visitedWaypoints: new[] { "ponto b", "Ponto de Outra Missao" },
                lastSegmentFuelGal: 22.0);

            Assert.Equal(2, merged.CompletedStops);
            Assert.Equal(new[] { "Ponto A", "Ponto B" }, merged.VisitedWaypoints);
            Assert.Equal(22.0, merged.LastSegmentFuelGal);
        }
    }
}
