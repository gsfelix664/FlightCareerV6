using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Escopo da inspeção paga de uma pane: quais peças ela examina (e portanto revela no Hangar).</summary>
    public static class InspectionReveal
    {
        public const string CollisionInspectionCode = "COLLISION_INSPECTION";

        private static readonly Lazy<ImpactSettings?> DefaultImpact = new(() =>
        {
            try
            {
                return ComponentCatalog.LoadDefault().Impact;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[InspectionReveal] Falha ao carregar ImpactSettings padrão: {ex.Message}");
                return null;
            }
        });

        /// <summary>
        /// Peças das regras de desgaste que geram qualquer um dos códigos informados. Entram as peças de todas
        /// as faixas da regra: o abuso que pediu a inspeção também as desgastou nas faixas anteriores.
        /// Para COLLISION_INSPECTION (que não vem das regras contínuas), revela as peças atingidas na colisão frontal.
        /// </summary>
        public static IReadOnlySet<string> PartIdsFor(
            WearRuleCatalog rules,
            IEnumerable<string> defectCodes,
            ImpactSettings? impact = null,
            string? engineLayout = null)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (defectCodes == null) return result;

            var codes = defectCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (rules != null)
            {
                foreach (var rule in rules.Rules)
                {
                    bool matches = rule.Bands.Any(b => b.Inspection != null && codes.Contains(b.Inspection.DefectCode))
                        || (rule.Inspection != null && codes.Contains(rule.Inspection.DefectCode));
                    if (!matches) continue;

                    foreach (var part in rule.Bands.SelectMany(b => b.Parts)) result.Add(part.PartId);
                }
            }

            if (codes.Contains(CollisionInspectionCode))
            {
                var effectiveImpact = impact ?? DefaultImpact.Value;
                if (effectiveImpact != null)
                {
                    IEnumerable<string> impactIds = string.IsNullOrWhiteSpace(engineLayout)
                        ? effectiveImpact.AllPartIds()
                        : effectiveImpact.DamageMapFor(engineLayout).Keys;
                    foreach (var id in impactIds) result.Add(id);
                }
            }

            return result;
        }
    }
}
