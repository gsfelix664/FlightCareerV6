using System;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Integrity;
using Xunit;

namespace FlightCareer.Tests.Integrity
{
    public class SlewMonitorTests
    {
        private const double BaseLat = -23.0;
        private const double BaseLon = -46.0;
        private const double GroundFt = 2500.0;
        private const double DegreesPerMeter = 1.0 / 111120.0;

        private static SlewVerdict Step(SlewMonitor m, bool slew, double meters, double heightFt = 0.0, bool inside = true, bool? onGround = null) =>
            m.Update(slew, onGround ?? heightFt <= 0.0, inside, BaseLat + meters * DegreesPerMeter, BaseLon, GroundFt + heightFt);

        private static void Fly(SlewMonitor m, int samples)
        {
            for (int i = 0; i < samples; i++) Step(m, slew: false, meters: 0, heightFt: 500.0);
        }

        [Fact]
        public void Catalogo_TrazOsLimitesDoSlew()
        {
            var s = ComponentCatalog.LoadDefault().Slew;
            Assert.Equal(1000.0, s.MaxDistanceMeters);
            Assert.Equal(100.0, s.MaxHeightFt);
        }

        [Fact]
        public void Slew_CurtoNoSolo_PermitidoERegistrado()
        {
            var m = new SlewMonitor();
            Step(m, false, 0);
            Assert.True(Step(m, true, 0).Allowed);
            Assert.True(Step(m, true, 300).Allowed);

            var end = Step(m, false, 300);

            Assert.True(end.Allowed);
            Assert.True(end.UsageCompleted);
            Assert.InRange(end.UsageMeters, 298.0, 302.0);
        }

        [Fact]
        public void Slew_DistanciaAcumuladaAcimaDoLimite_Invalida()
        {
            var m = new SlewMonitor();
            Step(m, true, 0);
            Step(m, true, 600);
            Assert.True(Step(m, false, 600).Allowed);
            Step(m, true, 600);

            var v = Step(m, true, 1200);

            Assert.True(v.Invalidated);
            Assert.Contains("slew", v.Reason, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("0.54 NM", v.Reason);
        }

        [Fact]
        public void Slew_SaltoAntesDaFlagChegar_ContaNaDistancia()
        {
            var m = new SlewMonitor();
            Step(m, false, 0);

            Assert.True(Step(m, true, 1500).Invalidated);
        }

        [Theory]
        [InlineData(90.0, false)]
        [InlineData(150.0, true)]
        public void Slew_AlturaAcimaDoSolo_SoInvalidaAcimaDoLimite(double heightFt, bool invalidated)
        {
            var m = new SlewMonitor();
            Step(m, false, 0);
            Step(m, true, 0);

            Assert.Equal(invalidated, Step(m, true, 50, heightFt).Invalidated);
        }

        [Fact]
        public void Slew_FlagAtrasadaUmPacote_AindaPermitido()
        {
            var m = new SlewMonitor();
            Step(m, false, 0);
            Step(m, false, 5, heightFt: 20);

            Assert.True(Step(m, true, 10, heightFt: 30).Allowed);
        }

        [Fact]
        public void Slew_LigadoEmVoo_InvalidaMesmoBaixo()
        {
            var m = new SlewMonitor();
            Step(m, false, 0);
            Fly(m, 60);
            Step(m, false, 0, heightFt: 50);

            Assert.True(Step(m, true, 0, heightFt: 50).Invalidated);
        }

        [Fact]
        public void Slew_DepoisDoPouso_PermitidoComLimiteNovo()
        {
            var m = new SlewMonitor();
            Step(m, true, 0);
            Step(m, true, 800);
            Step(m, false, 800);
            Fly(m, 60);
            Step(m, false, 0);
            Step(m, true, 0);

            Assert.True(Step(m, true, 800).Allowed);
            Assert.True(Step(m, true, 1100).Invalidated);
        }

        [Fact]
        public void Slew_ForaDoAerodromo_Invalida()
        {
            var m = new SlewMonitor();
            Step(m, false, 0, inside: false);

            var v = Step(m, true, 10, inside: false);

            Assert.True(v.Invalidated);
            Assert.Contains("aeródromo", v.Reason);
        }

        [Fact]
        public void Slew_Inativo_NaoSomaDistancia()
        {
            var m = new SlewMonitor();
            Step(m, false, 0);

            var v = Step(m, false, 2000, inside: false);

            Assert.True(v.Allowed);
            Assert.Equal(0.0, v.GroundSlewMeters);
            Assert.False(v.UsageCompleted);
        }

        [Fact]
        public void Slew_TelaDeCarregamento_Ignorada()
        {
            var m = new SlewMonitor();
            m.Update(false, false, false, 0.0, 90.0, 0.0);
            Step(m, false, 0);

            Assert.True(Step(m, true, 20).Allowed);
        }

        [Theory]
        [InlineData(false, true, true)]
        [InlineData(true, true, true)]
        [InlineData(true, false, false)]
        public void Freeze_SoToleradoNoSoloAntesDaDecolagem(bool onGround, bool hasTakenOff, bool invalidated)
        {
            var v = new SlewMonitor().CheckFreeze(true, false, false, onGround, hasTakenOff);

            Assert.Equal(invalidated, v.Invalidated);
            if (invalidated) Assert.Contains("congelamento", v.Reason);
        }
    }
}
