using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>Qual avião vai no translado e de onde ele sai.</summary>
    public static class FerryPlanner
    {
        /// <summary>
        /// Avião pedido (o selecionado no Hangar) ou, sem pedido, o ativo.
        /// Pedido que não está na frota devolve null: nunca troca por outro avião em silêncio.
        /// </summary>
        public static PilotAircraft? SelectAircraft(IEnumerable<PilotAircraft>? fleet, Guid? requestedId, Guid? activeId)
        {
            var id = requestedId ?? activeId;
            return id == null ? null : fleet?.FirstOrDefault(a => a.Id == id.Value);
        }

        /// <summary>A origem é o pátio do avião; o local do piloto só vale quando o avião não tem local gravado.</summary>
        public static string ResolveOrigin(PilotAircraft? aircraft, string? pilotAirportIcao)
            => !string.IsNullOrWhiteSpace(aircraft?.CurrentLocationICAO)
                ? aircraft.CurrentLocationICAO.Trim()
                : pilotAirportIcao ?? string.Empty;
    }
}
