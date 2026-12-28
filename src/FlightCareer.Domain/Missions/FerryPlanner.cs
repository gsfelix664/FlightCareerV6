using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>Alcance útil do avião e o mínimo de escalas para abastecer até o destino (0 = vai direto).</summary>
    public sealed record FerryRangeResult(double RangeNm, int MinFuelStops)
    {
        public bool NeedsStops => MinFuelStops > 0;
    }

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

        /// <summary>
        /// Alcance com tanque cheio e a reserva do briefing, limitado pelo alcance do catálogo (vale o menor).
        /// Sem nenhum dos dois devolve null: sem dado não há aviso.
        /// </summary>
        public static FerryRangeResult? CheckRange(AircraftType? type, double distanceNm)
        {
            if (type == null) return null;

            double rangeNm = type.RangeNM > 0 ? type.RangeNM : double.PositiveInfinity;
            if (type.FuelTankGallons > 0 && type.FuelConsumptionGPH > 0 && type.CruiseSpeedKts > 0)
            {
                double hours = type.FuelTankGallons / type.FuelConsumptionGPH - MissionDispatchEstimator.ReserveHours;
                if (hours > 0) rangeNm = Math.Min(rangeNm, hours * type.CruiseSpeedKts);
            }

            if (double.IsInfinity(rangeNm)) return null;

            int stops = distanceNm > rangeNm ? (int)Math.Ceiling(distanceNm / rangeNm) - 1 : 0;
            return new FerryRangeResult(rangeNm, stops);
        }
    }
}
