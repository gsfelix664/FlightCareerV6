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
            string desc = !string.IsNullOrWhiteSpace(e.Description) ? e.Description : e.DefectCode;
            return $"Inspeção: {desc}";
        }
    }
}
