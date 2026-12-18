using FlightCareer.Domain.Economy;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class MarketDisplayMathTests
    {
        [Theory]
        [InlineData(-5, 1)]
        [InlineData(0, 1)]
        [InlineData(10, 1)]
        [InlineData(20, 2)]
        [InlineData(39.9, 2)]
        [InlineData(40, 3)]
        [InlineData(79.9, 3)]
        [InlineData(80, 4)]
        [InlineData(100, 4)]
        public void ConditionLevel_Faixas(double condition, int expected)
        {
            Assert.Equal(expected, MarketDisplayMath.ConditionLevel(condition));
        }

        [Fact]
        public void MarginVsBluebook_AbaixoPositivo()
        {
            Assert.Equal(0.10, MarketDisplayMath.MarginVsBluebook(100_000, 90_000), 6);
        }

        [Fact]
        public void MarginVsBluebook_AcimaNegativo()
        {
            Assert.Equal(-0.10, MarketDisplayMath.MarginVsBluebook(100_000, 110_000), 6);
        }

        [Fact]
        public void MarginVsBluebook_BluebookZero_Zero()
        {
            Assert.Equal(0.0, MarketDisplayMath.MarginVsBluebook(0, 50_000), 6);
            Assert.Equal(0.0, MarketDisplayMath.MarginVsBluebook(-100, 50_000), 6);
        }
    }
}
