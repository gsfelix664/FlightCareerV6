using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    /// <summary>Toque e crash medidos pelo addon na leitura rápida (independe do aviso de crash do simulador).</summary>
    public class TouchdownDetectorTests
    {
        private const double Dt = 0.05; // ~20 Hz

        private static FastFlightSample S(double t, bool ground, double vs = 0, double g = 1, double noseUp = 2, double bank = 0, double bodyY = 0, double gs = 60, double normalFps = double.NaN) =>
            new(t, ground, vs, bodyY, g, noseUp, bank, ground ? 50 : 60, gs, normalFps);

        /// <summary>Voo no ar por 3 s descendo a <paramref name="vs"/>, toque e 1 s no solo.</summary>
        private static List<TouchdownEvent> Approach(TouchdownDetector d, double vs, double noseUp = 3, double bank = 0, double contactG = 1.4, double bodyY = 0, double normalBefore = double.NaN, double normalAfter = double.NaN)
        {
            var events = new List<TouchdownEvent>();
            double t = 0;
            for (; t < 3.0; t += Dt)
                if (d.Update(S(t, false, vs, 1.0, noseUp, bank, bodyY, normalFps: normalBefore)) is { } e) events.Add(e);
            for (int i = 0; i < 20; i++, t += Dt)
                if (d.Update(S(t, true, i < 3 ? vs / 3 : 0, i < 3 ? contactG : 1.0, noseUp, bank, normalFps: normalAfter)) is { } e) events.Add(e);
            return events;
        }

        private static TouchdownDetector New() => new(new LandingSettings());

        [Fact]
        public void NormalLanding_MeasuresDescentBeforeContact()
        {
            var e = Assert.Single(Approach(New(), vs: -250));
            Assert.Equal(TouchdownKind.Normal, e.Kind);
            Assert.Equal(250, e.TouchdownFpm);
            Assert.Equal(1.4, e.PeakG);
            Assert.Equal(string.Empty, e.Reason);
        }

        [Fact]
        public void HardButSurvivable_IsNormalKindWithRealFpm()
        {
            var e = Assert.Single(Approach(New(), vs: -900));
            Assert.Equal(TouchdownKind.Normal, e.Kind); // dano de pouso duro fica com o WearEngine
            Assert.Equal(900, e.TouchdownFpm);
        }

        [Fact]
        public void HighDescent_IsCrash()
        {
            var e = Assert.Single(Approach(New(), vs: -1600));
            Assert.Equal(TouchdownKind.Crash, e.Kind);
            Assert.Contains("razão de descida", e.Reason);
        }

        [Fact]
        public void TodayCrash_C152_NoseUpPancakeWith74DegBank_IsCrash()
        {
            // Voo 20261115-0905: chegou ao chão a ~1.077 fpm, nariz 37° para cima e 74° de inclinação (sim sem dano de colisão)
            var e = Assert.Single(Approach(New(), vs: -1077, noseUp: 37, bank: 74));
            Assert.Equal(TouchdownKind.Crash, e.Kind);
            Assert.Contains("inclinação", e.Reason);
            Assert.Contains("nariz 37° para cima", e.Reason);
        }

        [Fact]
        public void NoseDownContact_IsCrash()
        {
            var e = Assert.Single(Approach(New(), vs: -500, noseUp: -20));
            Assert.Equal(TouchdownKind.Crash, e.Kind);
            Assert.Contains("para baixo", e.Reason);
            Assert.Equal(-20, e.NoseUpDeg);
        }

        /// <summary>Amostras (tempo relativo ao contato, solo, VS, G, nariz, inclinação) e mais 0,6 s no solo.</summary>
        private static TouchdownEvent Replay(params (double T, bool Ground, double Vs, double G, double Nose, double Bank, double Normal)[] samples)
        {
            var d = New();
            d.Update(S(7.0, false));
            foreach (var x in samples)
                Assert.Null(d.Update(S(10 + x.T, x.Ground, x.Vs, x.G, x.Nose, x.Bank, normalFps: x.Normal)));
            var last = samples[^1];
            return Assert.IsType<TouchdownEvent>(d.Update(S(10.6, true, 0, 1, last.Nose, last.Bank, normalFps: last.Normal)));
        }

        [Fact]
        public void Queda20261230_C152_AtitudeEhADoContato_NaoADoSegundoAnterior()
        {
            // REC de 30/12 (C152, SBWM): estol, nariz a -17° 1,2 s antes e já a +1,5° no contato, 1.655 fpm.
            // O aviso dizia "nariz 16° para baixo no contato" (B-55).
            var e = Replay(
                (-1.22, false, 131, -0.13, -17.1, -0.1, 1.86),
                (-0.98, false, -255, 0.09, -16.0, -1.5, 1.86),
                (-0.74, false, -572, 0.39, -11.6, -2.7, 1.86),
                (-0.49, false, -837, 0.75, -5.3, -3.2, 1.86),
                (-0.24, false, -1025, 0.99, -0.5, -3.0, 1.86),
                (-0.13, false, -1100, 1.04, 0.9, -3.1, 1.86),
                (-0.02, false, -1163, 1.08, 1.5, -3.7, 1.86),
                (0.00, true, -1174, 1.09, 1.4, -3.4, 27.58),
                (0.08, true, -1120, 3.72, -1.8, 1.3, 27.58),
                (0.32, true, -843, 1.91, -14.3, 17.4, 27.58));

            Assert.Equal(TouchdownKind.Crash, e.Kind); // continua perda total, pela razão de descida
            Assert.Contains("1655 fpm", e.Reason);
            Assert.DoesNotContain("nariz", e.Reason);
            Assert.Equal(1.5, e.NoseUpDeg);
            Assert.Equal(3.7, e.BankDeg);
        }

        [Fact]
        public void AtitudeCorrigidaAntesDoToque_NaoViraAcidente()
        {
            // Rajada na final: nariz a -18° e asa a 32° meio segundo antes, tudo corrigido no toque suave
            var e = Replay(
                (-0.60, false, -300, 1, -18, 32, double.NaN),
                (-0.40, false, -250, 1, -8, 15, double.NaN),
                (-0.10, false, -150, 1, 4, 3, double.NaN),
                (0.00, true, -120, 1.2, 5, 2, double.NaN));
            Assert.Equal(TouchdownKind.Normal, e.Kind);
            Assert.Equal(5, e.NoseUpDeg);
            Assert.Equal(3, e.BankDeg);
        }

        [Fact]
        public void LeituraLenta_UsaAUltimaAmostraNoAr()
        {
            // Quadros a 0,3 s: a última amostra no ar fica fora da janela curta, mas ainda vale
            var e = Replay(
                (-0.60, false, -300, 1, 2, 0, double.NaN),
                (-0.30, false, -300, 1, 12, 9, double.NaN),
                (0.00, true, -200, 1.3, 6, 1, double.NaN));
            Assert.Equal(12, e.NoseUpDeg);
            Assert.Equal(9, e.BankDeg);
        }

        [Fact]
        public void HighImpactG_IsCrash()
        {
            var e = Assert.Single(Approach(New(), vs: -700, contactG: 7.0));
            Assert.Equal(TouchdownKind.Crash, e.Kind);
            Assert.Contains("G", e.Reason);
        }

        [Fact]
        public void Pouso_suave_de_nariz_alto_usa_a_velocidade_normal_do_sim()
        {
            // Aproximação com VS caindo de −60 a 0 fpm, BodyVerticalFps = −10,6 e nariz +6° nas amostras antes do contato;
            // TouchdownNormalFps = 0,30 antes do contato (toque anterior) e 1,666 depois -> TouchdownFpm ≈ 100 (±1), Kind Normal.
            var d = New();
            var events = new List<TouchdownEvent>();
            double t = 0;
            for (; t < 3.0; t += Dt)
            {
                double vs = t >= 2.0 ? -60.0 * (3.0 - t) : -60.0;
                if (d.Update(S(t, false, vs: vs, g: 1.0, noseUp: 6.0, bank: 0, bodyY: -10.6, normalFps: 0.30)) is { } e)
                    events.Add(e);
            }
            for (int i = 0; i < 20; i++, t += Dt)
            {
                if (d.Update(S(t, true, vs: 0, g: 1.09, noseUp: 6.0, bank: 0, normalFps: 1.666)) is { } e)
                    events.Add(e);
            }
            var ev = Assert.Single(events);
            Assert.Equal(TouchdownKind.Normal, ev.Kind);
            Assert.InRange(ev.TouchdownFpm, 99, 101);
        }

        [Fact]
        public void Sem_velocidade_normal_usa_vertical_speed_e_ignora_body_y()
        {
            // TouchdownNormalFps = NaN em tudo; VS mínimo −250 fpm antes do contato; BodyVerticalFps = −12 -> TouchdownFpm = 250 (não 720)
            var e = Assert.Single(Approach(New(), vs: -250, bodyY: -12, normalBefore: double.NaN, normalAfter: double.NaN));
            Assert.Equal(250, e.TouchdownFpm);
        }

        [Fact]
        public void Velocidade_normal_sem_mudar_no_contato_usa_vertical_speed()
        {
            // TouchdownNormalFps constante 1,5 antes e depois (o sim não atualizou) -> usa VS (-300 fpm)
            var e = Assert.Single(Approach(New(), vs: -300, normalBefore: 1.5, normalAfter: 1.5));
            Assert.Equal(300, e.TouchdownFpm);
        }

        [Fact]
        public void Pouso_duro_pela_velocidade_normal()
        {
            // TouchdownNormalFps muda para 12,5 ft/s (750 fpm) depois do contato, VS −700 -> TouchdownFpm = 750
            var e = Assert.Single(Approach(New(), vs: -700, normalBefore: 0.0, normalAfter: 12.5));
            Assert.Equal(750, e.TouchdownFpm);
        }

        [Fact]
        public void Crash_pela_velocidade_normal()
        {
            // Valor normal acima de CrashFpm/60 -> Kind Crash com o motivo de razão de descida (1600 fpm / 60 = 26.666 ft/s)
            var e = Assert.Single(Approach(New(), vs: -300, normalBefore: 0.0, normalAfter: 1600.0 / 60.0));
            Assert.Equal(TouchdownKind.Crash, e.Kind);
            Assert.Contains("razão de descida", e.Reason);
            Assert.Equal(1600, e.TouchdownFpm);
        }

        [Fact]
        public void StartOnGround_TaxiNoEvent()
        {
            var d = New();
            for (double t = 0; t < 5; t += Dt) Assert.Null(d.Update(S(t, true, 0)));
        }

        [Fact]
        public void ShortGroundFlicker_IsNotNewContact()
        {
            var d = New();
            var events = Approach(d, vs: -200);
            Assert.Single(events);
            // 0,1 s no ar (sensor pulando na rolagem) e volta ao solo: não é novo toque
            double t = 10;
            Assert.Null(d.Update(S(t, false))); t += Dt;
            Assert.Null(d.Update(S(t, false))); t += Dt;
            for (int i = 0; i < 20; i++, t += Dt) Assert.Null(d.Update(S(t, true)));
        }

        [Fact]
        public void Bounce_ProducesSecondEvent()
        {
            var d = New();
            Assert.Single(Approach(d, vs: -300));
            var second = Approach(d, vs: -500);
            var e = Assert.Single(second);
            Assert.Equal(500, e.TouchdownFpm);
        }

        [Fact]
        public void Trace_CoversTwoSecondsBeforeAndWindowAfter()
        {
            var e = Assert.Single(Approach(New(), vs: -300));
            Assert.True(e.Trace.First().TimeSec <= e.ContactTimeSec - 1.9);
            Assert.True(e.Trace.Last().TimeSec >= e.ContactTimeSec + 0.45);
        }

        [Fact]
        public void Thresholds_ComeFromSettings()
        {
            var d = new TouchdownDetector(new LandingSettings { CrashFpm = 800 });
            Assert.Equal(TouchdownKind.Crash, Assert.Single(Approach(d, vs: -900)).Kind);
        }

        /// <summary>Corrida no solo, <paramref name="airborneSec"/> no ar e contato a <paramref name="vs"/>.</summary>
        private static TouchdownEvent TakeoffThenContact(double airborneSec, double vs)
        {
            var d = New();
            var events = new List<TouchdownEvent>();
            double t = 0;
            for (; t < 5.0; t += Dt) if (d.Update(S(t, true)) is { } e) events.Add(e);
            double liftoff = t;
            for (; t < liftoff + airborneSec; t += Dt) if (d.Update(S(t, false, vs)) is { } e) events.Add(e);
            for (int i = 0; i < 20; i++, t += Dt) if (d.Update(S(t, true)) is { } e) events.Add(e);
            return Assert.Single(events);
        }

        [Fact]
        public void TakeoffBounce_ShortHopAfterLiftoff_IsNotLanding()
        {
            // Voo de 2026-11-25 em SBJS: 1,5 s no ar depois de sair do chão e toque numa roda
            var ev = TakeoffThenContact(1.5, vs: -158);
            Assert.InRange(ev.AirborneSec, 1.4, 1.6);
            Assert.True(TouchdownDetector.IsTakeoffBounce(ev, landedSinceTakeoff: false, new LandingSettings()));
        }

        [Fact]
        public void TakeoffBounce_AfterLandingSinceTakeoff_IsRegularBounce()
        {
            // Quique depois de um pouso continua sendo quique de pouso (regra antiga)
            var ev = TakeoffThenContact(1.5, vs: -158);
            Assert.False(TouchdownDetector.IsTakeoffBounce(ev, landedSinceTakeoff: true, new LandingSettings()));
        }

        [Fact]
        public void TakeoffBounce_LongFlight_IsLanding()
        {
            var ev = TakeoffThenContact(20.0, vs: -300);
            Assert.False(TouchdownDetector.IsTakeoffBounce(ev, landedSinceTakeoff: false, new LandingSettings()));
        }

        [Fact]
        public void TakeoffBounce_WindowComesFromSettings()
        {
            var ev = TakeoffThenContact(5.0, vs: -200);
            Assert.True(TouchdownDetector.IsTakeoffBounce(ev, false, new LandingSettings()));
            Assert.False(TouchdownDetector.IsTakeoffBounce(ev, false, new LandingSettings { TakeoffBounceMaxAirborneSec = 4.0 }));
        }
    }
}
