using System.Runtime.InteropServices;
using FlightCareer.Domain.Fuel;
using Xunit;

namespace FlightCareer.Tests.Fuel
{
    public class SimLoadMathTests
    {
        [Fact]
        public void TotalFuelGallons_ComEx1_UsaEx1()
        {
            Assert.Equal(152.6, SimLoadMath.TotalFuelGallons(152.6, 152.6, 2.3), 6);
        }

        [Fact]
        public void TotalFuelGallons_SemEx1_SomaNaoUtilizavel()
        {
            Assert.Equal(152.6, SimLoadMath.TotalFuelGallons(0.0, 150.3, 2.3), 6);
        }

        [Fact]
        public void TotalFuelLbs_ComEx1_UsaEx1()
        {
            Assert.Equal(1367.98, SimLoadMath.TotalFuelLbs(1367.98, 1367.98, 2.9, 6.0), 6);
        }

        [Fact]
        public void TotalFuelLbs_SemEx1_Soma()
        {
            Assert.Equal(1367.98, SimLoadMath.TotalFuelLbs(0.0, 1350.58, 2.9, 6.0), 6);
        }

        [Fact]
        public void StationsPayloadLbs_SomaIgnoraNegativoENaN()
        {
            var stations = new[] { 170.0, 170.0, 170.0, 0.0, 20.0, 18.0, -5.0, double.NaN };
            Assert.Equal(548.0, SimLoadMath.StationsPayloadLbs(stations), 6);
        }

        [Fact]
        public void PayloadLbs_ComEstacoes_UsaEstacoes()
        {
            Assert.Equal(548.0, SimLoadMath.PayloadLbs(548.0, true, 9225.0, 7659.0, 1018.0), 6);
            Assert.Equal(548.0, SimLoadMath.PayloadLbs(548.0, true, 9225.0, 7659.0, 1035.0), 6);
        }

        [Fact]
        public void PayloadLbs_SemEstacoes_UsaPesoTotal()
        {
            Assert.Equal(548.0, SimLoadMath.PayloadLbs(0.0, false, 9225.0, 7659.0, 1018.0), 6);
            Assert.Equal(548.0, SimLoadMath.PayloadLbs(600.0, false, 9225.0, 7659.0, 1018.0), 6);
        }

        [Fact]
        public void PayloadLbs_EstacoesZeradas_UsaPesoTotal()
        {
            Assert.Equal(548.0, SimLoadMath.PayloadLbs(0.0, true, 9225.0, 7659.0, 1018.0), 6);
        }

        [Fact]
        public void PayloadLbs_NuncaNegativo()
        {
            Assert.Equal(0.0, SimLoadMath.PayloadLbs(0.0, false, 7000.0, 7659.0, 1018.0), 6);
        }

        [Fact]
        public void SimWeightState_TemUmCampoPorDatum()
        {
            // 15 estações PAYLOAD STATION WEIGHT:1..15 + FUEL TOTAL QUANTITY EX1 + FUEL TOTAL QUANTITY WEIGHT EX1
            const int datums = 17;
            Assert.Equal(datums * sizeof(double), Marshal.SizeOf<SimWeightState>());
            Assert.Equal(15, new SimWeightState().GetPayloadStations().Length);
        }
    }
}
