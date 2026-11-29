using System;
using System.Collections.Generic;
using System.Linq;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Escopo da inspeção paga de uma pane: quais peças ela examina (e portanto revela no Hangar).</summary>
    public static class InspectionReveal
    {
        /// <summary>
        /// Peças das regras de desgaste que geram qualquer um dos códigos informados. Entram as peças de todas
        /// as faixas da regra: o abuso que pediu a inspeção também as desgastou nas faixas anteriores.
        /// </summary>
        public static IReadOnlySet<string> PartIdsFor(WearRuleCatalog rules, IEnumerable<string> defectCodes)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rules == null || defectCodes == null) return result;

            var codes = defectCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules.Rules)
            {
                bool matches = rule.Bands.Any(b => b.Inspection != null && codes.Contains(b.Inspection.DefectCode))
                    || (rule.Inspection != null && codes.Contains(rule.Inspection.DefectCode));
                if (!matches) continue;

                foreach (var part in rule.Bands.SelectMany(b => b.Parts)) result.Add(part.PartId);
            }

            return result;
        }
    }
}
