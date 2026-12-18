using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class FuelEnduranceTests
    {
        [Fact]
        public void Compute_AutonomiaEAlcance()
        {
            var res = FuelEndurance.Compute(
                fuelGal: 112.0,
                tankGal: 140.0,
                gph: 55.0,
                cruiseKts: 175.0,
                legNm: 175.0,
                pricePerGal: 6.0);

            Assert.Equal(112.0 / 55.0, res.EnduranceHours, 3);
            Assert.Equal((112.0 / 55.0) * 175.0, res.RangeNm, 1);
            Assert.Equal(0.80, res.TankPercent, 3);
            Assert.True(res.LegFitsWithReserve);
        }

        [Fact]
        public void Compute_SemConsumo_UsaPadrao()
        {
            var res = FuelEndurance.Compute(
                fuelGal: 16.0,
                tankGal: 30.0,
                gph: 0.0,
                cruiseKts: 0.0,
                legNm: 110.0,
                pricePerGal: 5.0);

            // Padrões: 8 GPH e 110 KT -> 16 / 8 = 2h, alcance = 220 NM
            Assert.Equal(2.0, res.EnduranceHours, 3);
            Assert.Equal(220.0, res.RangeNm, 1);
            Assert.Equal(8.0, res.LegFuelGal, 3);
        }

        [Fact]
        public void Compute_PernaSemReserva_NaoCabe()
        {
            // Consumo 10 GPH, reserva 45 min = 7.5 gal. Perna de 110 NM a 110 KT = 10 gal.
            // Total necessário com reserva = 17.5 gal; com 16 gal não cabe.
            var res = FuelEndurance.Compute(
                fuelGal: 16.0,
                tankGal: 40.0,
                gph: 10.0,
                cruiseKts: 110.0,
                legNm: 110.0,
                pricePerGal: 6.5);

            Assert.False(res.LegFitsWithReserve);
        }

        [Fact]
        public void Compute_CustoDaPerna()
        {
            // Perna de 175 NM a 175 KT = 1h -> 55 gal * 5,50 = 302,50 (independe do combustível a bordo)
            var res = FuelEndurance.Compute(
                fuelGal: 112.0,
                tankGal: 140.0,
                gph: 55.0,
                cruiseKts: 175.0,
                legNm: 175.0,
                pricePerGal: 5.5);

            Assert.Equal(55.0, res.LegFuelGal, 3);
            Assert.Equal(302.50, res.FuelCost, 2);
        }
    }
}
