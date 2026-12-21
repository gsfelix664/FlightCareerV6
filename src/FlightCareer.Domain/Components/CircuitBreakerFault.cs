using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Components
{
    /// <summary>Números da pane por disjuntor (component_catalog.json › circuitBreakers). Estimativas, a calibrar.</summary>
    public sealed class CircuitBreakerSettings
    {
        /// <summary>Chance de a causa ser transitória (o rearme resolve).</summary>
        public double TransientChance { get; set; } = 0.5;
        /// <summary>Causa persistente: o disjuntor salta de novo entre estes tempos, em segundos simulados.</summary>
        public double RetripMinSeconds { get; set; } = 2.0;
        public double RetripMaxSeconds { get; set; } = 8.0;
        /// <summary>Chance de dano no chicote a cada rearme além do primeiro.</summary>
        public double HarnessDamageChance { get; set; } = 0.25;
        /// <summary>Dano no grupo Elétrico quando insistir no rearme danifica o chicote (estimativa).</summary>
        public double HarnessDamagePercent { get; set; } = 20.0;
    }

    public enum BreakerFaultCause { Transient, Persistent }

    public enum BreakerFaultEvent
    {
        /// <summary>O piloto rearmou o disjuntor.</summary>
        PilotReset,
        /// <summary>Causa transitória: o rearme resolveu.</summary>
        Cleared,
        /// <summary>Causa persistente: saltou de novo.</summary>
        TrippedAgain,
        /// <summary>Insistir no rearme danificou o chicote; a partir daí o disjuntor não segura mais.</summary>
        HarnessDamaged,
        /// <summary>Fusível não rearma em voo: só troca no solo.</summary>
        FuseNotResettable
    }

    /// <param name="Pull">Enviar agora o comando que abre o disjuntor.</param>
    public sealed record BreakerFaultUpdate(bool Pull, IReadOnlyList<BreakerFaultEvent> Events);

    /// <summary>
    /// Pane elétrica de um circuito protegido por disjuntor ou fusível (F-3b, iluminacao-panes-disjuntor.md §§ 2.1 e 7).
    /// Lógica pura: recebe a leitura do disjuntor (CIRCUIT BREAKER PULLED) e diz quando abri-lo. Não fala com o simulador.
    /// </summary>
    public sealed class CircuitBreakerFault
    {
        private static readonly BreakerFaultEvent[] NoEvents = Array.Empty<BreakerFaultEvent>();

        private readonly CircuitBreakerSettings _settings;
        private readonly IRandomSource _random;
        private readonly bool _isFuse;

        private bool _pullSent;
        private bool _confirmedOpen;
        private double _retripIn = -1.0;

        public CircuitBreakerFault(CircuitBreakerSettings settings, IRandomSource random, bool isFuse = false, BreakerFaultCause? cause = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _isFuse = isFuse;
            Cause = cause ?? (random.NextDouble() < settings.TransientChance ? BreakerFaultCause.Transient : BreakerFaultCause.Persistent);
        }

        public BreakerFaultCause Cause { get; }
        public int PilotResets { get; private set; }
        public bool HarnessDamaged { get; private set; }
        /// <summary>O rearme resolveu: não há mais pane a manter nem a registrar.</summary>
        public bool IsCleared { get; private set; }

        /// <summary>O simulador recarregou a aeronave e fechou os disjuntores: reabrir sem contar como rearme do piloto.</summary>
        public void OnSimReloaded()
        {
            _pullSent = false;
            _confirmedOpen = false;
            _retripIn = -1.0;
        }

        /// <param name="breakerOpen">Leitura do disjuntor: true = aberto; null = sem leitura.</param>
        /// <param name="simSeconds">Tempo simulado desde a última chamada (0 em pausa).</param>
        public BreakerFaultUpdate Update(bool? breakerOpen, double simSeconds)
        {
            if (IsCleared) return new BreakerFaultUpdate(false, NoEvents);

            if (_retripIn >= 0.0)
            {
                // O piloto desistiu e puxou de novo antes do salto: nada a comandar
                if (breakerOpen == true)
                {
                    _retripIn = -1.0;
                    _confirmedOpen = true;
                    return new BreakerFaultUpdate(false, NoEvents);
                }

                _retripIn -= Math.Max(0.0, simSeconds);
                if (_retripIn > 0.0) return new BreakerFaultUpdate(false, NoEvents);
                return Trip(BreakerFaultEvent.TrippedAgain);
            }

            if (breakerOpen == true)
            {
                _confirmedOpen = true;
                return new BreakerFaultUpdate(false, NoEvents);
            }

            if (!_confirmedOpen)
            {
                // Ainda fechado depois do comando = atraso da leitura: um segundo toggle fecharia o disjuntor
                if (_pullSent) return new BreakerFaultUpdate(false, NoEvents);
                return Trip();
            }

            if (breakerOpen == null) return new BreakerFaultUpdate(false, NoEvents);

            // Estava aberto e fechou sem comando do app: o piloto rearmou
            if (_isFuse) return Trip(BreakerFaultEvent.FuseNotResettable);

            PilotResets++;
            if (HarnessDamaged) return Trip(BreakerFaultEvent.PilotReset, BreakerFaultEvent.TrippedAgain);

            if (Cause == BreakerFaultCause.Transient)
            {
                IsCleared = true;
                return new BreakerFaultUpdate(false, new[] { BreakerFaultEvent.PilotReset, BreakerFaultEvent.Cleared });
            }

            if (PilotResets > 1 && _random.NextDouble() < _settings.HarnessDamageChance)
            {
                HarnessDamaged = true;
                return Trip(BreakerFaultEvent.PilotReset, BreakerFaultEvent.HarnessDamaged);
            }

            double span = Math.Max(0.0, _settings.RetripMaxSeconds - _settings.RetripMinSeconds);
            _retripIn = Math.Max(0.0, _settings.RetripMinSeconds + _random.NextDouble() * span);
            return new BreakerFaultUpdate(false, new[] { BreakerFaultEvent.PilotReset });
        }

        private BreakerFaultUpdate Trip(params BreakerFaultEvent[] events)
        {
            _pullSent = true;
            _confirmedOpen = false;
            _retripIn = -1.0;
            return new BreakerFaultUpdate(true, events);
        }
    }
}
