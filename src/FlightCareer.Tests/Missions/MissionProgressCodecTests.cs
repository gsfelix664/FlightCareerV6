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
            Assert.False(restoredWithoutFuel.RefuelViolation);
            Assert.False(restoredWithoutFuel.OrderViolation);
            Assert.Null(restoredWithoutFuel.FailureReason);

            // JSON antigo sem os 3 campos opcionais continua válido
            const string legacyJson = "{\"CompletedStops\":1,\"VisitedWaypoints\":[\"SBST\"],\"LastSegmentFuelGal\":24.5}";
            var restoredLegacy = MissionProgressCodec.Deserialize(legacyJson);
            Assert.NotNull(restoredLegacy);
            Assert.Equal(1, restoredLegacy!.CompletedStops);
            Assert.Equal(new[] { "SBST" }, restoredLegacy.VisitedWaypoints);
            Assert.Equal(24.5, restoredLegacy.LastSegmentFuelGal);
            Assert.False(restoredLegacy.RefuelViolation);
            Assert.False(restoredLegacy.OrderViolation);
            Assert.Null(restoredLegacy.FailureReason);

            var withViolation = new MissionProgress(
                CompletedStops: 1,
                VisitedWaypoints: new[] { "SBST" },
                LastSegmentFuelGal: 19.0,
                RefuelViolation: true,
                OrderViolation: false,
                FailureReason: "Reabasteceu entre escalas.");
            var restoredViolation = MissionProgressCodec.Deserialize(MissionProgressCodec.Serialize(withViolation));
            Assert.NotNull(restoredViolation);
            Assert.True(restoredViolation!.RefuelViolation);
            Assert.False(restoredViolation.OrderViolation);
            Assert.Equal("Reabasteceu entre escalas.", restoredViolation.FailureReason);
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

        [Fact]
        public void Merge_ViolacaoNuncaEsquecida()
        {
            var previousWithRefuel = new MissionProgress(
                CompletedStops: 1,
                VisitedWaypoints: Array.Empty<string>(),
                LastSegmentFuelGal: 30.0,
                RefuelViolation: true,
                OrderViolation: false,
                FailureReason: "Reabasteceu entre escalas.");

            // Voo seguinte sem violação não apaga violação anterior
            var mergedCleanNext = MissionProgressCodec.Merge(
                previous: previousWithRefuel,
                completedStops: 2,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 20.0,
                refuelViolation: false,
                orderViolation: false,
                failureReason: null);

            Assert.True(mergedCleanNext.RefuelViolation);
            Assert.False(mergedCleanNext.OrderViolation);
            Assert.Equal("Reabasteceu entre escalas.", mergedCleanNext.FailureReason);

            // Nova violação no voo seguinte acumula flags, mas mantém o primeiro motivo
            var mergedSecondViolation = MissionProgressCodec.Merge(
                previous: mergedCleanNext,
                completedStops: 2,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 15.0,
                refuelViolation: false,
                orderViolation: true,
                failureReason: "Escala SDCO visitada antes de SBDN.");

            Assert.True(mergedSecondViolation.RefuelViolation);
            Assert.True(mergedSecondViolation.OrderViolation);
            Assert.Equal("Reabasteceu entre escalas.", mergedSecondViolation.FailureReason);

            // Sem violação, motivo calculado nunca é guardado
            var mergedNoViolation = MissionProgressCodec.Merge(
                previous: null,
                completedStops: 1,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 25.0,
                refuelViolation: false,
                orderViolation: false,
                failureReason: "Escala SBDN não visitada.");

            Assert.False(mergedNoViolation.RefuelViolation);
            Assert.False(mergedNoViolation.OrderViolation);
            Assert.Null(mergedNoViolation.FailureReason);
        }

        [Fact]
        public void Merge_GuardaPrimeiraOrigem()
        {
            var first = MissionProgressCodec.Merge(
                previous: null,
                completedStops: 1,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 20.0,
                originalOriginIcao: "SBSJ",
                originalDistanceNm: 120.0);

            Assert.Equal("SBSJ", first.OriginalOriginIcao);
            Assert.Equal(120.0, first.OriginalDistanceNm);

            // Novo Merge mantém o primeiro snapshot mesmo com outros valores
            var second = MissionProgressCodec.Merge(
                previous: first,
                completedStops: 2,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 15.0,
                originalOriginIcao: "SBJD",
                originalDistanceNm: 75.0);

            Assert.Equal("SBSJ", second.OriginalOriginIcao);
            Assert.Equal(120.0, second.OriginalDistanceNm);

            // Espaços em branco são ignorados como nulos
            var blankOrigin = MissionProgressCodec.Merge(
                previous: null,
                completedStops: 1,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 20.0,
                originalOriginIcao: "   ",
                originalDistanceNm: null);
            Assert.Null(blankOrigin.OriginalOriginIcao);
            Assert.Null(blankOrigin.OriginalDistanceNm);

            // JSON antigo sem os novos campos continua válido com nulos
            const string legacyJson = "{\"CompletedStops\":1,\"VisitedWaypoints\":[\"SBST\"],\"LastSegmentFuelGal\":24.5}";
            var restoredLegacy = MissionProgressCodec.Deserialize(legacyJson);
            Assert.NotNull(restoredLegacy);
            Assert.Null(restoredLegacy!.OriginalOriginIcao);
            Assert.Null(restoredLegacy.OriginalDistanceNm);

            // Round trip preserva os novos campos
            var roundTrip = MissionProgressCodec.Deserialize(MissionProgressCodec.Serialize(second));
            Assert.NotNull(roundTrip);
            Assert.Equal("SBSJ", roundTrip!.OriginalOriginIcao);
            Assert.Equal(120.0, roundTrip.OriginalDistanceNm);
        }
    }
}
