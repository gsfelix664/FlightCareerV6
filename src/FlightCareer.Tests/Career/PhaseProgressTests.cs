using FlightCareer.Domain.Career;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Xp;
using Xunit;

namespace FlightCareer.Tests.Career
{
    public class PhaseProgressTests
    {
        [Fact]
        public void Fase1_Parcial()
        {
            var progress = PhaseProgress.Compute(CareerPhase.Phase1_FlightSchool, 3650, 18.5, 21000);

            Assert.Equal(CareerPhase.Phase1_FlightSchool, progress.CurrentPhase);
            Assert.Equal(CareerPhase.Phase2_SAE, progress.NextPhase);
            Assert.False(progress.IsMaxPhase);
            Assert.Equal(4, progress.CurrentLevel);
            Assert.Equal(6, progress.RequiredLevel);

            Assert.NotNull(progress.Level);
            Assert.NotNull(progress.Hours);
            Assert.NotNull(progress.Fee);

            Assert.Equal(3850.0, progress.Level!.Missing, 4);
            Assert.Equal(21.5, progress.Hours!.Missing, 4);
            Assert.Equal(14000.0, progress.Fee!.Missing, 4);
            Assert.Equal(60.0, progress.Fee.Percent, 4);
            Assert.False(progress.CanPromote);
        }

        [Fact]
        public void LimiteExato()
        {
            var progress = PhaseProgress.Compute(CareerPhase.Phase1_FlightSchool, 7500, 40.0, 35000.0);

            Assert.NotNull(progress.Level);
            Assert.NotNull(progress.Hours);
            Assert.NotNull(progress.Fee);

            Assert.True(progress.Level!.IsMet);
            Assert.True(progress.Hours!.IsMet);
            Assert.True(progress.Fee!.IsMet);
            Assert.Equal(100.0, progress.Level.Percent, 4);
            Assert.Equal(100.0, progress.Hours.Percent, 4);
            Assert.Equal(100.0, progress.Fee.Percent, 4);
            Assert.True(progress.CanPromote);
        }

        [Theory]
        [InlineData(7499L, 40.0, 35000.0, false, true, true)]
        [InlineData(7500L, 39.99, 35000.0, true, false, true)]
        [InlineData(7500L, 40.0, 34999.99, true, true, false)]
        public void UmAbaixo(long xp, double hours, double balance, bool levelOk, bool hoursOk, bool feeOk)
        {
            var progress = PhaseProgress.Compute(CareerPhase.Phase1_FlightSchool, xp, hours, balance);

            Assert.Equal(levelOk, progress.Level!.IsMet);
            Assert.Equal(hoursOk, progress.Hours!.IsMet);
            Assert.Equal(feeOk, progress.Fee!.IsMet);
            Assert.False(progress.CanPromote);
        }

        [Fact]
        public void Fase7()
        {
            var progress = PhaseProgress.Compute(CareerPhase.Phase7_InternationalAirline, 1_000_000, 3000.0, 5_000_000.0);

            Assert.Null(progress.NextPhase);
            Assert.True(progress.IsMaxPhase);
            Assert.Null(progress.RequiredLevel);
            Assert.Null(progress.Level);
            Assert.Null(progress.Hours);
            Assert.Null(progress.Fee);
            Assert.False(progress.CanPromote);
        }

        [Fact]
        public void SaldoNegativo()
        {
            var progress = PhaseProgress.Compute(CareerPhase.Phase1_FlightSchool, 7500, 40.0, -5000.0);

            Assert.NotNull(progress.Fee);
            Assert.Equal(0.0, progress.Fee!.Percent, 4);
            Assert.Equal(40000.0, progress.Fee.Missing, 4);
            Assert.False(progress.Fee.IsMet);
            Assert.False(progress.CanPromote);
        }

        [Fact]
        public void ExigidoZero()
        {
            var target = PhaseProgress.ForTarget(CareerPhase.Phase1_FlightSchool, 0, 0.0, 0.0);

            Assert.Equal(100.0, target.Level.Percent, 4);
            Assert.Equal(100.0, target.Hours.Percent, 4);
            Assert.Equal(100.0, target.Fee.Percent, 4);
            Assert.False(double.IsNaN(target.Level.Percent));
            Assert.False(double.IsNaN(target.Hours.Percent));
            Assert.False(double.IsNaN(target.Fee.Percent));
        }

        [Theory]
        [InlineData(CareerPhase.Phase1_FlightSchool)]
        [InlineData(CareerPhase.Phase2_SAE)]
        [InlineData(CareerPhase.Phase3_AirTaxi)]
        [InlineData(CareerPhase.Phase4_HighPerformanceAndMedevac)]
        [InlineData(CareerPhase.Phase5_Commuter)]
        [InlineData(CareerPhase.Phase6_DomesticAirline)]
        public void TodasAsFases(CareerPhase currentPhase)
        {
            var catalog = CareerPhaseCatalog.Instance;
            var expectedNext = (CareerPhase)((int)currentPhase + 1);
            var def = catalog.GetPhase(expectedNext);

            var progress = PhaseProgress.Compute(currentPhase, 0, 0.0, 0.0, catalog);

            Assert.Equal(expectedNext, progress.NextPhase);
            Assert.Equal(def.EntryLevel, progress.RequiredLevel);
            Assert.Equal(PilotLevel.XpForLevel(def.EntryLevel), progress.Level!.Required);
            Assert.Equal(def.MinHours, progress.Hours!.Required);
            Assert.Equal(def.PromotionCost, progress.Fee!.Required);
        }
    }
}
