using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Parts
{
    public static class InspectionDefectPolicy
    {
        // Todas as inspeções seguem a indicação de interdição configurada no catálogo de regras.
        public static bool IsGrounding(PartWearInspectionEvent e) => e.IsGrounding;

        public static string Title(PartWearInspectionEvent e)
        {
            if (string.IsNullOrWhiteSpace(e.Description))
            {
                return Services.DefectText.DefaultInspectionTitle;
            }

            string desc = e.Description.Trim();
            if (desc.StartsWith("Inspeção", StringComparison.OrdinalIgnoreCase))
            {
                return desc;
            }

            return $"Inspeção: {desc}";
        }
    }
}
