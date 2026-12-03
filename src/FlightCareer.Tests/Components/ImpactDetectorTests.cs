using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class ImpactDetectorTests
    {
        private static FastFlightSample S(double t, bool ground, double gs, double ias, double vs = 0, double g = 1.0) =>
            new(t, ground, vs, 0.0, g, 2.0, 0.0, ias, gs);

        private static ImpactDetector NewDetector() => new(new LandingSettings());

        [Fact]
        public void GroundStop_32To0In01s_FiresAfter1sConfirm()
        {
            var d = NewDetector();
            double t = 0.0;

            for (; t < 1.0 - 1e-6; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 32.0, 30.0), false, 1.0));
            }

            // Queda de 32 -> 0 em 0,1 s
            Assert.Null(d.Update(S(1.00, true, 16.0, 15.0), false, 1.0));
            Assert.Null(d.Update(S(1.05, true, 0.0, 0.0), false, 1.0));

            ImpactEvent? ev = null;
            for (double ct = 1.10; ct <= 2.00; ct += 0.05)
            {
                var r = d.Update(S(ct, true, 0.0, 0.0), false, 1.0);
                if (ct < 2.04) Assert.Null(r);
                else ev = r;
            }

            // A janela de confirmação de 1,0 s a partir de 1,05 s fecha em >= 2,05 s
            ev ??= d.Update(S(2.05, true, 0.0, 0.0), false, 1.0);

            Assert.NotNull(ev);
            Assert.Equal(32.0, ev!.SpeedBeforeKnots);
            Assert.Equal(0.0, ev.SpeedAfterKnots);
            Assert.True(ev.OnGround);
            Assert.NotEmpty(ev.Trace);
        }

        [Fact]
        public void MaxBraking_08G_From60To0_NoEvent()
        {
            // 0,8 G ≈ 7,85 m/s² ≈ 15,25 kt/s
            var d = NewDetector();
            double gs = 60.0;
            double dt = 0.05;
            double decelPerSec = 15.25;

            for (double t = 0.0; t <= 6.0; t += dt)
            {
                Assert.Null(d.Update(S(t, true, gs, gs), false, 1.0));
                gs = Math.Max(0.0, gs - decelPerSec * dt);
            }
        }

        [Fact]
        public void MaxBraking_08G_AtSimRate4x_NoEvent()
        {
            // A 4x sim rate, tempo real 0,05 s equivale a 0,20 s simulado; o limiar escala com max(1, simRate) = 4
            var d = NewDetector();
            double gs = 60.0;
            double dt = 0.05;
            double simRate = 4.0;
            double decelPerWallSec = 15.25 * simRate;

            for (double t = 0.0; t <= 3.0; t += dt)
            {
                Assert.Null(d.Update(S(t, true, gs, gs), false, simRate));
                gs = Math.Max(0.0, gs - decelPerWallSec * dt);
            }
        }

        [Fact]
        public void AirborneCollision_GsAndIasDrop60To10_FiresEvent()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, false, 60.0, 60.0), false, 1.0));
            }

            Assert.Null(d.Update(S(1.00, false, 10.0, 10.0), false, 1.0));

            ImpactEvent? ev = null;
            for (double t = 1.05; t <= 2.05; t += 0.05)
            {
                ev = d.Update(S(t, false, 10.0, 10.0), false, 1.0) ?? ev;
            }

            Assert.NotNull(ev);
            Assert.False(ev!.OnGround);
            Assert.Equal(60.0, ev.SpeedBeforeKnots);
            Assert.Equal(10.0, ev.SpeedAfterKnots);
        }

        [Fact]
        public void Airborne_GsDropsWithConstantIas_NoEvent()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, false, 60.0, 60.0), false, 1.0));
            }

            for (double t = 1.00; t <= 3.00; t += 0.05)
            {
                Assert.Null(d.Update(S(t, false, 10.0, 60.0), false, 1.0));
            }
        }

        [Fact]
        public void SpuriousDrop_RecoveringSpeed_DiscardsCandidate()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 32.0, 32.0), false, 1.0));
            }

            Assert.Null(d.Update(S(1.00, true, 0.0, 0.0), false, 1.0));
            Assert.Null(d.Update(S(1.10, true, 0.0, 0.0), false, 1.0));
            // Volta acima de (32 - 10) = 22 kt antes de fechar 1,0 s
            Assert.Null(d.Update(S(1.20, true, 32.0, 32.0), false, 1.0));

            for (double t = 1.25; t <= 3.00; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 32.0, 32.0), false, 1.0));
            }
        }

        [Fact]
        public void GapOver025Sec_ClearsBufferAndIgnoresJump()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 60.0, 60.0), false, 1.0));
            }

            // Buraco de 1,0 s entre 0,95 e 1,95 com queda de 60 -> 0
            for (double t = 1.95; t <= 3.50; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 0.0, 0.0), false, 1.0));
            }
        }

        [Fact]
        public void MotionPaused_DuringConfirm_ClearsCandidate()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 40.0, 40.0), false, 1.0));
            }

            Assert.Null(d.Update(S(1.00, true, 0.0, 0.0), false, 1.0));
            Assert.Null(d.Update(S(1.30, true, 0.0, 0.0), false, 1.0));
            // Pausa no meio da confirmação
            Assert.Null(d.Update(S(1.35, true, 0.0, 0.0), motionPaused: true, 1.0));

            for (double t = 1.40; t <= 3.00; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 0.0, 0.0), false, 1.0));
            }
        }

        [Fact]
        public void NaNOrInfinity_IgnoredWithoutBreakingState()
        {
            var d = NewDetector();
            for (double t = 0.0; t < 0.5; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, 32.0, 32.0), false, 1.0));
            }

            Assert.Null(d.Update(S(0.55, true, double.NaN, 32.0), false, 1.0));
            Assert.Null(d.Update(S(0.60, true, 32.0, double.PositiveInfinity), false, 1.0));
            Assert.Null(d.Update(S(double.NaN, true, 0.0, 0.0), false, 1.0));

            // Continua operando normalmente com amostras válidas (sem salto excessivo desde 0,45 -> 0,65 <= 0,25)
            Assert.Null(d.Update(S(0.65, true, 32.0, 32.0), false, 1.0));
        }

        [Fact]
        public void NormalLanding_841Fpm_37KtRollout_NoEvent()
        {
            var d = NewDetector();
            double t = 0.0;
            // Aproximação a 45 kt GS / 50 kt IAS, descendo a -841 fpm
            for (; t < 1.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, false, 45.0, 50.0, vs: -841.0), false, 1.0));
            }

            // Toque a 37 kt GS e frenagem normal (~0,4 G ≈ 7,6 kt/s) até 0
            double gs = 37.0;
            for (; t < 7.0; t += 0.05)
            {
                Assert.Null(d.Update(S(t, true, gs, gs, vs: 0.0, g: 1.5), false, 1.0));
                gs = Math.Max(0.0, gs - 7.6 * 0.05);
            }
        }

        [Theory]
        [InlineData(25)]
        [InlineData(10)]
        public void TouchdownAndHardBraking_08G_AtDifferentSampleRates_NoEvent(int hz)
        {
            var d = NewDetector();
            double dt = 1.0 / hz;
            double t = 0.0;

            for (; t < 1.0; t += dt)
            {
                Assert.Null(d.Update(S(t, false, 58.0, 55.0, vs: -300.0), false, 1.0));
            }

            double gs = 56.0;
            for (; t < 6.0; t += dt)
            {
                Assert.Null(d.Update(S(t, true, gs, gs, vs: 0.0, g: 1.3), false, 1.0));
                gs = Math.Max(0.0, gs - 15.25 * dt);
            }
        }

        [Fact]
        public void Rearm_SecondImpactBefore5sIgnored_After5sFires()
        {
            var d = NewDetector();
            double t = 0.0;

            // Primeira colisão em t = 0,50 (confirma em t = 1,50)
            for (; t < 0.50; t += 0.05) Assert.Null(d.Update(S(t, true, 35.0, 35.0), false, 1.0));
            ImpactEvent? first = null;
            for (; t <= 1.60; t += 0.05)
                first = d.Update(S(t, true, 0.0, 0.0), false, 1.0) ?? first;
            Assert.NotNull(first);

            // Reacelera suavemente e bate de novo antes dos 5 s (t = 4,0 -> 0 em 4,1 -> 5,1)
            for (double gs = 0.0; gs < 35.0; gs += 2.0, t += 0.05)
                Assert.Null(d.Update(S(t, true, gs, gs), false, 1.0));
            for (int i = 0; i < 30; i++, t += 0.05)
                Assert.Null(d.Update(S(t, true, 0.0, 0.0), false, 1.0));

            // Fica mais de 5 s sem perda brusca (t += 6 s a 35 kt constantes)
            for (int i = 0; i < 120; i++, t += 0.05)
                Assert.Null(d.Update(S(t, true, 35.0, 35.0), false, 1.0));

            // Segunda colisão após o rearme
            ImpactEvent? second = null;
            for (int i = 0; i < 25; i++, t += 0.05)
                second = d.Update(S(t, true, 0.0, 0.0), false, 1.0) ?? second;
            Assert.NotNull(second);
        }
    }
}
