using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class FerryPlannerTests
    {
        private static readonly PilotAircraft Active = new() { Id = Guid.NewGuid(), CurrentLocationICAO = "SBMT" };
        private static readonly PilotAircraft Bought = new() { Id = Guid.NewGuid(), CurrentLocationICAO = "EDPA" };
        private static readonly PilotAircraft[] Fleet = { Active, Bought };

        [Fact]
        public void AviaoSelecionado_SaiDeOndeEleEsta_NaoDoAviaoAtivo()
        {
            var aircraft = FerryPlanner.SelectAircraft(Fleet, Bought.Id, Active.Id);

            Assert.Same(Bought, aircraft);
            Assert.Equal("EDPA", FerryPlanner.ResolveOrigin(aircraft, "SBMT"));
        }

        [Fact]
        public void SemSelecao_UsaAviaoAtivo()
            => Assert.Same(Active, FerryPlanner.SelectAircraft(Fleet, null, Active.Id));

        [Fact]
        public void SelecionadoForaDaFrota_NaoTrocaPeloAtivo()
            => Assert.Null(FerryPlanner.SelectAircraft(Fleet, Guid.NewGuid(), Active.Id));

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        public void AviaoSemLocal_UsaLocalDoPiloto(string location)
            => Assert.Equal("SBMT", FerryPlanner.ResolveOrigin(new PilotAircraft { CurrentLocationICAO = location }, "SBMT"));
    }
}
