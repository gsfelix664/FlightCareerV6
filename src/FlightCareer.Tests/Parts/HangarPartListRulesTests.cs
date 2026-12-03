using System;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarPartListRulesTests
    {
        [Theory]
        [InlineData("hélice", "helice", true)]
        [InlineData("HÉLICE", "héli", true)]
        [InlineData("Bomba hidráulica", "hidraulica", true)]
        [InlineData("Bomba hidráulica", "  hidráulica  ", true)]
        [InlineData("Hélice", "", true)]
        [InlineData("Hélice", "   ", true)]
        [InlineData("Hélice", null, true)]
        [InlineData("Pneu", "freio", false)]
        public void MatchesSearch_IgnoraAcentoEMaiuscula(string name, string? query, bool expected)
        {
            Assert.Equal(expected, HangarPartListRules.MatchesSearch(name, query));
        }

        [Fact]
        public void Matches_BuscaEFiltro_PrecisaDosDois()
        {
            var yellow = new PartDisplayInfo(PartDisplayState.Yellow, PartKnownBand.Yellow, 1.0);
            var green = new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 1.0);

            Assert.True(HangarPartListRules.Matches(yellow, "Bomba hidráulica", HangarPartFilter.AttentionCritical, "bomba"));
            Assert.False(HangarPartListRules.Matches(green, "Bomba hidráulica", HangarPartFilter.AttentionCritical, "bomba"));
            Assert.False(HangarPartListRules.Matches(yellow, "Bomba hidráulica", HangarPartFilter.AttentionCritical, "freio"));
        }

        [Fact]
        public void DefaultExpandedIndex_RetornaPrimeiroComPiorEstado()
        {
            Assert.Equal(2, HangarPartListRules.DefaultExpandedIndex(new[]
            {
                PartDisplayState.Green,
                PartDisplayState.Yellow,
                PartDisplayState.Red,
                PartDisplayState.Red
            }));

            Assert.Equal(0, HangarPartListRules.DefaultExpandedIndex(new[]
            {
                PartDisplayState.Green,
                PartDisplayState.Green
            }));

            Assert.Equal(-1, HangarPartListRules.DefaultExpandedIndex(Array.Empty<PartDisplayState>()));

            Assert.Equal(1, HangarPartListRules.DefaultExpandedIndex(new[]
            {
                PartDisplayState.Worn,
                PartDisplayState.Broken,
                PartDisplayState.Red
            }));
        }

        [Theory]
        [InlineData(HangarPartFilter.All, null, false, true)]
        [InlineData(HangarPartFilter.All, "", false, true)]
        [InlineData(HangarPartFilter.All, "   ", false, true)]
        [InlineData(HangarPartFilter.AttentionCritical, "", false, false)]
        [InlineData(HangarPartFilter.Uninspected, "", false, false)]
        [InlineData(HangarPartFilter.All, "pneu", false, false)]
        [InlineData(HangarPartFilter.All, "", true, false)]
        [InlineData(HangarPartFilter.AttentionCritical, "pneu", true, false)]
        public void IsSingleOpen_SoAtivoSemFiltroSemBuscaESemExpandirTodas(
            HangarPartFilter filter,
            string? query,
            bool expandedAll,
            bool expected)
        {
            Assert.Equal(expected, HangarPartListRules.IsSingleOpen(filter, query, expandedAll));
        }

        [Fact]
        public void ApplyToggle_RespeitaSingleOpen()
        {
            // Abrir outra categoria fecha as demais quando singleOpen=true
            Assert.Equal(
                new[] { false, true, false },
                HangarPartListRules.ApplyToggle(new[] { true, false, false }, 1, singleOpen: true));

            // Fechar a categoria aberta deixa todas fechadas
            Assert.Equal(
                new[] { false, false, false },
                HangarPartListRules.ApplyToggle(new[] { false, true, false }, 1, singleOpen: true));

            // singleOpen=false preserva as demais ao abrir e ao fechar
            Assert.Equal(
                new[] { true, true, false },
                HangarPartListRules.ApplyToggle(new[] { true, false, false }, 1, singleOpen: false));

            Assert.Equal(
                new[] { false, true, false },
                HangarPartListRules.ApplyToggle(new[] { true, true, false }, 0, singleOpen: false));
        }
    }
}
