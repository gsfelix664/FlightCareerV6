using FlightCareer.Domain.Integrity;
using Xunit;

namespace FlightCareer.Tests.Integrity
{
    public class SimPauseDetectorTests
    {
        [Fact]
        public void Update_EventoNativoDePausa_PausaEDespausaImediatamente()
        {
            var detector = new SimPauseDetector();

            bool paused = detector.Update(
                simPausedEvent: true,
                onGround: false,
                isEngineRunning: true,
                engineRpm: 2300,
                airspeed: 95,
                groundSpeed: 90,
                latitude: -23.5,
                longitude: -47.5,
                altitude: 3500,
                wallDtSeconds: 1.0);

            Assert.True(paused);

            bool resumed = detector.Update(
                simPausedEvent: false,
                onGround: false,
                isEngineRunning: true,
                engineRpm: 2300,
                airspeed: 96,
                groundSpeed: 91,
                latitude: -23.501,
                longitude: -47.501,
                altitude: 3505,
                wallDtSeconds: 1.0);

            Assert.False(resumed);
        }

        [Fact]
        public void Update_TelemetriaCongeladaEmVoo_DetectaPausaEDespausaAoMudar()
        {
            var detector = new SimPauseDetector();

            // 1º sample (baseline)
            Assert.False(detector.Update(false, false, true, 2300, 95, 85, -23.5, -47.5, 3500, 1.0));
            // 1º e 2º ticks iguais (< 3 ticks)
            Assert.False(detector.Update(false, false, true, 2300, 95, 85, -23.5, -47.5, 3500, 1.0));
            Assert.False(detector.Update(false, false, true, 2300, 95, 85, -23.5, -47.5, 3500, 1.0));
            // 3º tick igual e >= 2.5 s acumulados -> congelado
            Assert.True(detector.Update(false, false, true, 2300, 95, 85, -23.5, -47.5, 3500, 1.0));
            Assert.True(detector.IsFrozen);

            // Mudou posição -> despausa imediatamente
            Assert.False(detector.Update(false, false, true, 2300, 95, 85, -23.501, -47.5, 3500, 1.0));
            Assert.False(detector.IsFrozen);
        }

        [Fact]
        public void Update_ParadoNoSoloComMotorDesligado_NaoAcionaFalsoCongelamento()
        {
            var detector = new SimPauseDetector();

            for (int i = 0; i < 6; i++)
            {
                bool paused = detector.Update(
                    simPausedEvent: false,
                    onGround: true,
                    isEngineRunning: false,
                    engineRpm: 0,
                    airspeed: 0,
                    groundSpeed: 0,
                    latitude: -23.5,
                    longitude: -47.5,
                    altitude: 2000,
                    wallDtSeconds: 1.0);
                Assert.False(paused);
            }

            Assert.False(detector.IsFrozen);
        }
    }
}
