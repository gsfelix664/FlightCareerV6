using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>Próximo alvo da navegação (linha magenta do HUD).</summary>
    public sealed record NextWaypoint(string Ident, double Lat, double Lon);

    /// <summary>
    /// Escolhe o próximo waypoint da rota, na mesma ordem da linha do contrato
    /// (pontos de sobrevoo → escalas → pista STOL → destino), pulando o que os rastreadores já validaram.
    /// O destino final nunca é dado como cumprido: a linha fica nele até o voo acabar.
    /// </summary>
    public static class NextWaypointResolver
    {
        public static NextWaypoint? Resolve(
            IReadOnlyList<Mission>? missions,
            MissionTrackerResults? results,
            Func<string, GeoPoint?>? airportByIcao)
        {
            if (missions == null) return null;

            foreach (var mission in missions)
            {
                if (mission == null) continue;
                var next = ResolveForMission(mission, results, airportByIcao);
                if (next != null) return next;
            }
            return null;
        }

        private static NextWaypoint? ResolveForMission(Mission mission, MissionTrackerResults? results, Func<string, GeoPoint?>? airportByIcao)
        {
            var stops = BriefingLegPlanner.ReadStops(mission);
            bool hasStops = stops != null && stops.Count > 0;
            int completedStops = hasStops ? Math.Max(0, results?.MultiStopFor(mission.Id)?.CompletedStopsCount ?? 0) : 0;

            // 1. Pontos de sobrevoo pendentes. Com escalas, só valem antes da primeira (ex.: ponto de reporte):
            //    se o piloto já pousou na escala 1, o ponto perdido não prende a linha.
            if (completedStops == 0 && !string.IsNullOrWhiteSpace(mission.OverflyWaypoints))
            {
                var visited = results?.VisitedFor(mission.Id);
                foreach (var item in OverflyWaypointCodec.Parse(mission.OverflyWaypoints))
                {
                    if (IsVisited(visited, item.Ident)) continue;

                    GeoPoint? pos = null;
                    if (item.IsAirport)
                        pos = airportByIcao?.Invoke(item.Ident);
                    else if (item.Lat.HasValue && item.Lon.HasValue)
                        pos = new GeoPoint(item.Lat.Value, item.Lon.Value);

                    if (IsValid(pos)) return new NextWaypoint(item.Ident, pos!.Lat, pos.Lon);
                }
            }

            // 2. Próxima escala ainda não validada (pouso na escala avança o contador do rastreador)
            if (hasStops)
            {
                for (int i = completedStops; i < stops!.Count; i++)
                {
                    var stop = stops[i];
                    if (stop.Lat != 0 || stop.Lon != 0)
                        return new NextWaypoint(stop.Icao, stop.Lat, stop.Lon);
                }
            }

            // 3. Pista STOL enquanto os pousos exigidos não foram cumpridos
            var stol = ReadStol(mission);
            if (stol != null && (stol.Lat != 0 || stol.Lon != 0) && !(results?.Stol?.IsCompleted ?? false))
                return new NextWaypoint(stol.StripIcao, stol.Lat, stol.Lon);

            // 4. Destino final
            if (!string.IsNullOrWhiteSpace(mission.DestinationICAO))
            {
                var dest = airportByIcao?.Invoke(mission.DestinationICAO.Trim());
                if (IsValid(dest)) return new NextWaypoint(mission.DestinationICAO.Trim(), dest!.Lat, dest.Lon);
            }
            return null;
        }

        private static bool IsVisited(IReadOnlySet<string>? visited, string ident)
        {
            if (visited == null) return false;
            foreach (var v in visited)
                if (string.Equals(v, ident, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsValid(GeoPoint? p) => p != null && (p.Lat != 0 || p.Lon != 0);

        private static StolContractData? ReadStol(Mission mission)
        {
            if (string.IsNullOrWhiteSpace(mission.ContractData)) return null;
            try
            {
                using var doc = JsonDocument.Parse(mission.ContractData);
                if (!doc.RootElement.TryGetProperty("StripIcao", out _)) return null;
                var stol = JsonSerializer.Deserialize<StolContractData>(mission.ContractData);
                return stol != null && !string.IsNullOrWhiteSpace(stol.StripIcao) ? stol : null;
            }
            catch (JsonException ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NextWaypointResolver] ContractData inválido ({mission.Id}): {ex.Message}");
                return null;
            }
        }
    }
}
