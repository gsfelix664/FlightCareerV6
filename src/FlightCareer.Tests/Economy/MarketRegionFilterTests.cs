using FlightCareer.Domain.Economy;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class MarketRegionFilterTests
    {
        [Theory]
        [InlineData("BR", "BR")]
        [InlineData("US", "BR")]
        [InlineData(null, "BR")]
        [InlineData("BR", null)]
        [InlineData(null, null)]
        public void RegionFilter_All_SempreVerdadeiro(string? country, string? baseCountry)
        {
            Assert.True(MarketRegionFilter.Matches(MarketRegion.All, country, baseCountry));
        }

        [Theory]
        [InlineData("BR", "BR", true)]
        [InlineData("br", "BR", true)]
        [InlineData("BR", "br", true)]
        [InlineData("AR", "BR", false)]
        [InlineData("US", "BR", false)]
        public void RegionFilter_HomeCountry_ComparaSemDiferenciarMaiusculas(string country, string baseCountry, bool expected)
        {
            Assert.Equal(expected, MarketRegionFilter.Matches(MarketRegion.HomeCountry, country, baseCountry));
        }

        [Theory]
        [InlineData("BR", "BR", true)]
        [InlineData("br", "BR", true)]
        [InlineData("AR", "BR", true)]
        [InlineData("ar", "br", true)]
        [InlineData("US", "BR", false)]
        [InlineData("FR", "BR", false)]
        [InlineData("XX", "XX", true)] // base incluída mesmo com continente desconhecido
        [InlineData("BR", "XX", false)]
        [InlineData("XX", "BR", false)]
        public void RegionFilter_HomeContinent_IncluiPaisDaBaseEMesmoContinente(string country, string baseCountry, bool expected)
        {
            Assert.Equal(expected, MarketRegionFilter.Matches(MarketRegion.HomeContinent, country, baseCountry));
        }

        [Theory]
        [InlineData(MarketRegion.HomeCountry, null, "BR")]
        [InlineData(MarketRegion.HomeCountry, "", "BR")]
        [InlineData(MarketRegion.HomeCountry, "BR", null)]
        [InlineData(MarketRegion.HomeCountry, "BR", "")]
        [InlineData(MarketRegion.HomeContinent, null, "BR")]
        [InlineData(MarketRegion.HomeContinent, "", "BR")]
        [InlineData(MarketRegion.HomeContinent, "BR", null)]
        [InlineData(MarketRegion.HomeContinent, "BR", "")]
        public void RegionFilter_PaisOuBaseNulosOuVazios_RetornaFalseExcetoAll(MarketRegion region, string? country, string? baseCountry)
        {
            Assert.False(MarketRegionFilter.Matches(region, country, baseCountry));
        }
    }
}
