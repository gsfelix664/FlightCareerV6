using System;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Parts
{
    /// <summary>
    /// Uso (horas ou pousos) coerente com a saúde da peça, na mesma escala do desgaste em voo
    /// (<see cref="PartWearEngine"/>): a vida inteira consome 70 pontos de saúde (100 → 30 %).
    /// </summary>
    public static class PartUsageEstimate
    {
        /// <summary>Pontos de saúde perdidos ao longo da vida recomendada.</summary>
        public const double HealthLossOverLifePct = 70.0;

        /// <summary>Uso máximo que explica a saúde atual; estresse e panes só reduzem o uso real.</summary>
        public static double FromHealth(double health, double life)
            => life <= 0 ? 0.0 : Math.Max(0.0, 100.0 - health) / HealthLossOverLifePct * life;

        /// <summary>
        /// Reduz horas e pousos maiores do que a saúde da peça permite (usados comprados até 2026-12-23,
        /// estimados com 30 pontos em vez de 70). Não mexe na saúde; repetir não muda nada.
        /// </summary>
        /// <returns>True se a peça foi corrigida.</returns>
        public static bool CapToHealth(AircraftPart part, PartDefinition def, double airframeHours)
        {
            if (part == null || def == null || part.IsBroken) return false;

            bool changed = false;
            if (def.LifeHours > 0)
            {
                double maxHours = FromHealth(part.Health, def.LifeHours);
                if (part.HoursSinceReplacement > maxHours + 0.01)
                {
                    part.HoursSinceReplacement = maxHours;
                    part.LastReplacedAirframeHours = Math.Max(0.0, airframeHours - maxHours);
                    changed = true;
                }
            }

            // Peça com as duas vidas desgasta só por hora: muitos pousos curtos são legítimos.
            // Nela os pousos só são corrigidos quando as horas também estavam infladas.
            if (def.LifeCycles is int lifeCycles && lifeCycles > 0 && (def.LifeHours <= 0 || changed))
            {
                int maxCycles = (int)Math.Ceiling(FromHealth(part.Health, lifeCycles));
                if (part.CyclesSinceReplacement > maxCycles)
                {
                    part.CyclesSinceReplacement = maxCycles;
                    changed = true;
                }
            }

            return changed;
        }
    }
}
