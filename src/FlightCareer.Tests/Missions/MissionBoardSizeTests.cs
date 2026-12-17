using System;
using System.Linq;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionBoardSizeTests
    {
        [Theory]
        [InlineData(1, 167, 233)]
        [InlineData(2, 100, 140)]
        [InlineData(3, 50, 70)]
        [InlineData(4, 21, 29)]
        public void ForDay_VariaNaFaixaDoTier(int tier, int min, int max)
        {
            Assert.Equal((min, max), MissionBoardSize.Range(tier));

            var start = new DateTime(2026, 1, 1);
            var sizes = Enumerable.Range(0, 3000).Select(d => MissionBoardSize.ForDay("SDLU", tier, start.AddDays(d))).ToList();

            Assert.Equal(min, sizes.Min());
            Assert.Equal(max, sizes.Max());
            Assert.InRange(sizes.Average(), MissionBoardSize.Average(tier) * 0.97, MissionBoardSize.Average(tier) * 1.03);
        }

        [Fact]
        public void ForDay_FixaNoDia_E_DiferenteEntreAeroportos()
        {
            var day = new DateTime(2026, 12, 17);
            Assert.Equal(
                MissionBoardSize.ForDay("SDLU", 3, day),
                MissionBoardSize.ForDay("sdlu ", 3, day.AddHours(23)));

            var icaos = new[] { "SDLU", "SBBU", "SDJL", "SDRK", "SDIO", "SDSC" };
            Assert.True(icaos.Select(i => MissionBoardSize.ForDay(i, 3, day)).Distinct().Count() > 1);
        }
    }
}
