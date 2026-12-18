using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Parts
{
    /// <summary>
    /// Peças renovadas pela troca de óleo (serviço de 12 h do Hangar): só o óleo e o filtro, de pistão ou turbina.
    /// Bomba e radiador de óleo também são do grupo Óleo, mas são reparo à parte (B-42).
    /// </summary>
    public static class OilChangeParts
    {
        private static readonly HashSet<string> Ids = new(StringComparer.OrdinalIgnoreCase)
        {
            "oil.lubricant",
            "oil.turbine_oil",
            "oil.filter",
            "oil.turbine_filter",
        };

        public static bool IsOilChangePart(string? partId) => partId != null && Ids.Contains(partId);

        public static List<AircraftPart> Select(IEnumerable<AircraftPart> parts) =>
            parts.Where(p => IsOilChangePart(p.PartId)).ToList();
    }
}
