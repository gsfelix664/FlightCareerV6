using System;
using System.Linq;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class BriefingEconomyTests
    {
        [Fact]
        public void Estimate_SomaRecompensasEXp()
        {
            var contracts = new[]
            {
                new BriefingContractInput(1200.0, 140, 210),
                new BriefingContractInput(850.0, 95, 145)
            };

            var res = BriefingEconomy.Estimate(contracts, Array.Empty<BriefingLandingInput>(), costMultiplier: 1.0);

            Assert.Equal(2050.0, res.Gross, 2);
            Assert.Equal(235, res.XpNormal);
            Assert.Equal(355, res.XpBest);
        }

        [Fact]
        public void Estimate_TaxasPorPousoComMultiplicador()
        {
            var contracts = new[] { new BriefingContractInput(1000.0, 100, 150) };
            var landings = new[]
            {
                new BriefingLandingInput(Tier: 2, Icao: "SBSJ", MtowLbs: 2550, PaxDelivered: 2, DeliversMission: true),
                new BriefingLandingInput(Tier: 1, Icao: "SBSP", MtowLbs: 2550, PaxDelivered: 1, DeliversMission: true)
            };

            const double costMultiplier = 1.15;
            double expectedExpenses = landings.Sum(l =>
                GroundServiceCalculator.Calculate(new FeeContext(l.Tier, l.Icao, l.MtowLbs, l.PaxDelivered, l.DeliversMission, parkedGameHours: 0.0))
                    .Where(f => f.Total > 0)
                    .Sum(f => Math.Round(f.Total * costMultiplier, 2)));
            expectedExpenses = Math.Round(expectedExpenses, 2);

            var res = BriefingEconomy.Estimate(contracts, landings, costMultiplier);

            Assert.True(res.Expenses > 0);
            Assert.Equal(expectedExpenses, res.Expenses, 2);
            Assert.Equal(Math.Round(1000.0 - expectedExpenses, 2), res.Net, 2);
        }

        [Fact]
        public void Estimate_SemPousos_DespesaZero()
        {
            var contracts = new[] { new BriefingContractInput(500.0, 80, 120) };

            var res = BriefingEconomy.Estimate(contracts, Array.Empty<BriefingLandingInput>(), costMultiplier: 1.15);

            Assert.Equal(500.0, res.Gross, 2);
            Assert.Equal(0.0, res.Expenses, 2);
            Assert.Equal(500.0, res.Net, 2);
        }
    }
}
