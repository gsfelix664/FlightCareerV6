using System.Collections.Generic;
using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    /// <summary>F-3b: estado do disjuntor, causa transitória × persistente e insistência no rearme.</summary>
    public class CircuitBreakerFaultTests
    {
        private sealed class Sequence : IRandomSource
        {
            private readonly Queue<double> _values;
            public Sequence(params double[] values) => _values = new Queue<double>(values);
            public double NextDouble() => _values.Dequeue();
        }

        private static readonly CircuitBreakerSettings Settings = new(); // 0,5 / 2–8 s / 0,25

        /// <summary>Pane já aplicada e confirmada pela leitura.</summary>
        private static CircuitBreakerFault Open(params double[] rolls)
        {
            var fault = new CircuitBreakerFault(Settings, new Sequence(rolls));
            Assert.True(fault.Update(false, 1).Pull);
            Assert.False(fault.Update(true, 1).Pull);
            return fault;
        }

        [Fact]
        public void LeituraAtrasada_NaoMandaOSegundoComando()
        {
            var fault = new CircuitBreakerFault(Settings, new Sequence(0.9));
            Assert.True(fault.Update(false, 1).Pull);
            Assert.False(fault.Update(false, 1).Pull);
            Assert.False(fault.Update(null, 1).Pull);
            Assert.False(fault.Update(true, 1).Pull);
            Assert.Equal(0, fault.PilotResets);
        }

        [Fact]
        public void Transitoria_RearmeResolve()
        {
            var fault = Open(0.49);
            var update = fault.Update(false, 1);

            Assert.False(update.Pull);
            Assert.Equal(new[] { BreakerFaultEvent.PilotReset, BreakerFaultEvent.Cleared }, update.Events);
            Assert.True(fault.IsCleared);
            Assert.False(fault.Update(false, 60).Pull);
        }

        [Fact]
        public void Persistente_SaltaDeNovoDepoisDoTempoSimulado()
        {
            var fault = Open(0.5, 0.5); // persistente; salta em 5 s
            Assert.Equal(new[] { BreakerFaultEvent.PilotReset }, fault.Update(false, 1).Events);
            Assert.False(fault.Update(false, 4.9).Pull);
            Assert.False(fault.Update(false, 0).Pull); // pausa
            var update = fault.Update(false, 0.2);

            Assert.True(update.Pull);
            Assert.Equal(new[] { BreakerFaultEvent.TrippedAgain }, update.Events);
            Assert.False(fault.IsCleared);
        }

        [Theory]
        [InlineData(0.24, true)]
        [InlineData(0.25, false)]
        public void InsistirNoRearme_PodeDanificarOChicote(double roll, bool damaged)
        {
            var fault = Open(0.9, 0.0, roll, 0.0);
            fault.Update(false, 1);                      // 1º rearme: sem risco
            Assert.False(fault.HarnessDamaged);
            Assert.True(fault.Update(false, 2).Pull);    // saltou
            fault.Update(true, 1);
            var update = fault.Update(false, 1);         // 2º rearme

            Assert.Equal(2, fault.PilotResets);
            Assert.Equal(damaged, fault.HarnessDamaged);
            Assert.Equal(damaged, update.Pull);
        }

        [Fact]
        public void ChicoteDanificado_SaltaNaHora_SemNovoSorteio()
        {
            var fault = Open(0.9, 0.0, 0.0);
            fault.Update(false, 1);
            fault.Update(false, 2);
            fault.Update(true, 1);
            fault.Update(false, 1);
            fault.Update(true, 1);
            var update = fault.Update(false, 1); // a sequência acabou: outro sorteio lançaria exceção

            Assert.True(update.Pull);
            Assert.DoesNotContain(BreakerFaultEvent.HarnessDamaged, update.Events);
        }

        [Fact]
        public void PilotoPuxaAntesDoSalto_FicaAberto()
        {
            var fault = Open(0.9, 0.5);
            fault.Update(false, 1);
            Assert.False(fault.Update(true, 1).Pull);
            Assert.False(fault.Update(true, 30).Pull);
            Assert.Equal(1, fault.PilotResets);
        }

        [Fact]
        public void Fusivel_NaoRearma()
        {
            var fault = new CircuitBreakerFault(Settings, new Sequence(0.1), isFuse: true);
            fault.Update(false, 1);
            fault.Update(true, 1);
            var update = fault.Update(false, 1);

            Assert.True(update.Pull);
            Assert.Equal(new[] { BreakerFaultEvent.FuseNotResettable }, update.Events);
            Assert.Equal(0, fault.PilotResets);
        }

        [Fact]
        public void RecargaDaAeronave_ReabreSemContarRearme()
        {
            var fault = Open(0.1);
            fault.OnSimReloaded();

            Assert.True(fault.Update(false, 1).Pull);
            Assert.Equal(0, fault.PilotResets);
            Assert.False(fault.IsCleared);
        }

        [Fact]
        public void Catalogo_TrazOsMesmosValoresPadrao()
        {
            var json = ComponentCatalog.LoadDefault().CircuitBreakers;
            Assert.Equal(Settings.TransientChance, json.TransientChance);
            Assert.Equal(Settings.RetripMinSeconds, json.RetripMinSeconds);
            Assert.Equal(Settings.RetripMaxSeconds, json.RetripMaxSeconds);
            Assert.Equal(Settings.HarnessDamageChance, json.HarnessDamageChance);
            Assert.Equal(Settings.HarnessDamagePercent, json.HarnessDamagePercent);
        }

        [Theory]
        [InlineData(BreakerFaultCause.Transient)]
        [InlineData(BreakerFaultCause.Persistent)]
        public void CircuitBreakerFault_CausaInformada_NaoConsomeSorteio(BreakerFaultCause cause)
        {
            var fault = new CircuitBreakerFault(Settings, new Sequence(), isFuse: false, cause: cause);
            Assert.Equal(cause, fault.Cause);
        }
    }
}
