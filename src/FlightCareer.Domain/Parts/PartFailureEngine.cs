using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Parts
{
    public sealed record PartFailure(
        AircraftPart Part,
        ComponentKind Kind,
        FailureModeDefinition Mode,
        double HealthAtFailure);

    public sealed class PartFailureEngine
    {
        private readonly ComponentCatalog _catalog;
        private readonly PartCatalog _parts;
        private readonly EngineClass _engineClass;
        private readonly IRandomSource _random;
        private readonly PartComponentMapping _mapping;
        private readonly HashSet<ComponentKind> _failedThisFlight = new();

        public PartFailureEngine(
            ComponentCatalog catalog,
            PartCatalog parts,
            EngineClass engineClass,
            IRandomSource random,
            PartComponentMapping? mapping = null)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _engineClass = engineClass;
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _mapping = mapping ?? PartComponentMapping.CreateDefault();
        }

        public double HazardMultiplier { get; set; } = 1.0;

        /// <summary>Chaves de circuitos mapeados no electricalMap do avião carregado no simulador.</summary>
        public IReadOnlyCollection<string>? AvailableCircuits { get; set; }

        public IReadOnlyCollection<ComponentKind> FailedThisFlight => _failedThisFlight;

        public void Reset() => _failedThisFlight.Clear();

        public double CalculateProbability(AircraftPart part, double dtHours, bool landed = false)
        {
            if (part == null || part.IsBroken || dtHours <= 0) return 0.0;
            var def = _parts.Get(part.PartId);
            if (def == null || def.MinorPart) return 0.0;

            var kind = _mapping.ResolveComponentKind(def.Group);
            if (!kind.HasValue) return 0.0;

            var compDef = _catalog.Components.FirstOrDefault(c => c.Kind == kind.Value);
            if (compDef == null || !compDef.AppliesTo.Contains(_engineClass)) return 0.0;

            return Probability(part.Health, kind.Value, compDef, dtHours, landed);
        }

        /// <summary>
        /// Chance de pane no intervalo: taxa por hora de uso e, no pouso, um sorteio por ciclo para trem, pneus e freios
        /// (B-23: eles só rolam 1 a 2 min por voo, então a taxa por hora quase nunca disparava).
        /// Peça em 0% não quebra sozinha: quem decide é sempre o sorteio (decisão do usuário, 2026-12-14).
        /// </summary>
        private double Probability(double health, ComponentKind kind, ComponentDefinition compDef, double dtHours, bool landed)
        {
            var hazard = _catalog.Hazard;
            double lambda = FailureEngine.HazardPerHour(health, hazard, compDef.HazardScale) * HazardMultiplier;
            double p = lambda <= 0.0 ? 0.0 : 1.0 - Math.Exp(-lambda * dtHours);

            if (landed && ComponentUsage.IsCycleDriven(kind) && health < hazard.Threshold)
            {
                double fraction = (hazard.Threshold - health) / hazard.Threshold; // 0 no limiar, 1 em 0%
                double perLanding = hazard.LandingChanceAtThreshold
                    * Math.Pow(hazard.LandingChanceAtZero / hazard.LandingChanceAtThreshold, fraction);
                perLanding = Math.Clamp(perLanding * compDef.HazardScale * HazardMultiplier, 0.0, 1.0);
                p = 1.0 - ((1.0 - p) * (1.0 - perLanding));
            }

            return p;
        }

        /// <summary>
        /// Pane de peça sem modo no catálogo de componentes (B-31): nome e efeito da própria peça, sem efeito no simulador.
        /// Não é crítica, então não abre discrepância; a interdição vem da peça quebrada (BlocksFlightWhenBroken).
        /// </summary>
        private static FailureModeDefinition OwnMode(PartDefinition def) => new()
        {
            Id = $"part.{def.Id}",
            Name = def.Name,
            Description = string.IsNullOrWhiteSpace(def.FailureEffect) ? "Peça inoperante." : def.FailureEffect
        };

        public IReadOnlyList<PartFailure> Evaluate(
            IEnumerable<AircraftPart> parts,
            double dtHours,
            Func<ComponentKind, bool> isInUse,
            IReadOnlyCollection<ComponentKind> alreadyFailed,
            bool landed = false)
        {
            var failures = new List<PartFailure>();
            if (parts == null || dtHours <= 0) return failures;

            foreach (var part in parts)
            {
                if (part.IsBroken) continue;

                var def = _parts.Get(part.PartId);
                if (def == null || def.MinorPart) continue;

                var kind = _mapping.ResolveComponentKind(def.Group);
                if (!kind.HasValue) continue;

                if (alreadyFailed != null && alreadyFailed.Contains(kind.Value)) continue;
                if (_failedThisFlight.Contains(kind.Value)) continue;
                bool landingCycle = landed && ComponentUsage.IsCycleDriven(kind.Value);
                if (!landingCycle && isInUse != null && !isInUse(kind.Value)) continue;

                var compDef = _catalog.Components.FirstOrDefault(c => c.Kind == kind.Value);
                if (compDef == null || !compDef.AppliesTo.Contains(_engineClass)) continue;

                double p = Probability(part.Health, kind.Value, compDef, dtHours, landed);

                if (p <= 0.0 || _random.NextDouble() >= p) continue;

                var mode = FailureEngine.PickModeForPart(compDef, _engineClass, def.Id, _random, AvailableCircuits) ?? OwnMode(def);

                _failedThisFlight.Add(kind.Value);
                failures.Add(new PartFailure(part, kind.Value, mode, part.Health));
            }

            return failures;
        }
    }
}
