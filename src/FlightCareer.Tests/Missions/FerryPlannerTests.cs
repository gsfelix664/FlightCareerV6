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

        // 50 gal a 10 GPH = 5 h; menos 45 min de reserva = 4,25 h a 100 kts = 425 NM
        private static AircraftType Type(int catalogRangeNm, double tankGal = 50) => new()
        {
            RangeNM = catalogRangeNm, FuelTankGallons = tankGal, FuelConsumptionGPH = 10, CruiseSpeedKts = 100
        };

        [Theory]
        [InlineData(300, 0)]
        [InlineData(425, 0)] // no limite ainda vai direto
        [InlineData(426, 1)]
        [InlineData(850, 1)]
        [InlineData(851, 2)]
        public void Alcance_ContaAsEscalasMinimas(double distanceNm, int stops)
        {
            var result = FerryPlanner.CheckRange(Type(600), distanceNm);

            Assert.Equal(425, result!.RangeNm, 3);
            Assert.Equal(stops, result.MinFuelStops);
            Assert.Equal(stops > 0, result.NeedsStops);
        }

        [Fact]
        public void Alcance_ValeOCatalogoQuandoForMenor()
            => Assert.Equal(400, FerryPlanner.CheckRange(Type(400), 100)!.RangeNm, 3);

        [Fact]
        public void Alcance_SemCatalogo_UsaOTanque()
            => Assert.Equal(425, FerryPlanner.CheckRange(Type(0), 100)!.RangeNm, 3);

        [Fact]
        public void Alcance_SemTanque_UsaOCatalogo()
            => Assert.Equal(600, FerryPlanner.CheckRange(Type(600, tankGal: 0), 100)!.RangeNm, 3);

        [Fact]
        public void Alcance_SemDados_NaoAvisa()
        {
            Assert.Null(FerryPlanner.CheckRange(null, 5000));
            Assert.Null(FerryPlanner.CheckRange(new AircraftType(), 5000));
        }
    }
}
