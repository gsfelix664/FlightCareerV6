using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Regras puras para contratos multi-perna (<c>multi_stop</c>, <c>vfr_triangle</c>, <c>round_trip</c>):
    /// origem original, distância restante pelas escalas, cancelamento e aviso de reabastecimento.
    /// </summary>
    public static class MultiLegContract
    {
        public static bool IsMultiLeg(string? generator)
        {
            if (string.IsNullOrWhiteSpace(generator)) return false;
            return string.Equals(generator, "multi_stop", StringComparison.OrdinalIgnoreCase)
                || string.Equals(generator, "vfr_triangle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(generator, "round_trip", StringComparison.OrdinalIgnoreCase);
        }

        public static bool FollowsAircraft(string? generator, bool isAcceptedInDb)
        {
            return isAcceptedInDb && !IsMultiLeg(generator);
        }

        public static string ResolveOriginalOrigin(
            string? generator,
            string currentOriginIcao,
            string destinationIcao,
            MissionProgress? progress)
        {
            if (!string.IsNullOrWhiteSpace(progress?.OriginalOriginIcao))
            {
                return progress!.OriginalOriginIcao!.Trim();
            }

            bool isClosedLoop = string.Equals(generator, "vfr_triangle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(generator, "round_trip", StringComparison.OrdinalIgnoreCase);
            if (isClosedLoop && !string.IsNullOrWhiteSpace(destinationIcao))
            {
                return destinationIcao;
            }

            return currentOriginIcao;
        }

        public static double RouteDistanceNm(
            double startLat,
            double startLon,
            IEnumerable<StopPoint> stops,
            double destLat,
            double destLon)
        {
            double total = 0.0;
            double curLat = startLat;
            double curLon = startLon;

            if (stops != null)
            {
                foreach (var stop in stops)
                {
                    if (stop == null) continue;
                    total += LocationUtils.CalculateDistance(curLat, curLon, stop.Lat, stop.Lon);
                    curLat = stop.Lat;
                    curLon = stop.Lon;
                }
            }

            total += LocationUtils.CalculateDistance(curLat, curLon, destLat, destLon);
            return total;
        }

        public static IReadOnlyList<StopPoint> RemainingStops(IReadOnlyList<StopPoint> stops, int completedStops)
        {
            if (stops == null || stops.Count == 0)
            {
                return Array.Empty<StopPoint>();
            }

            int skip = Math.Clamp(completedStops, 0, stops.Count);
            return stops.Skip(skip).ToList();
        }

        public static MultiStopContractData? ParseContract(string? contractData)
        {
            if (string.IsNullOrWhiteSpace(contractData))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<MultiStopContractData>(contractData);
            }
            catch (JsonException ex)
            {
                Debug.WriteLine($"[MultiLegContract] Erro ao desserializar contrato multi-escala: {ex.Message}");
                return null;
            }
        }

        public static void ApplyCancellation(
            Mission mission,
            string originalOriginIcao,
            double? distanceNm,
            DateTime now,
            int maxExpHours)
        {
            ArgumentNullException.ThrowIfNull(mission);

            mission.IsAccepted = false;
            mission.PilotId = null;
            mission.ProgressData = null;
            mission.RouteOrder = null;
            mission.OriginICAO = originalOriginIcao;

            if (distanceNm.HasValue)
            {
                mission.DistanceNM = Math.Round(distanceNm.Value, 0);
            }

            DateTime minExpiration = now.AddHours(Math.Max(1, maxExpHours));
            if (mission.ExpirationTime < minExpiration)
            {
                mission.ExpirationTime = minExpiration;
            }
        }

        public static bool RefuelBreaksContract(string? generator, string? contractData, string? progressData)
        {
            if (!IsMultiLeg(generator))
            {
                return false;
            }

            var contract = ParseContract(contractData);
            if (contract == null || !contract.RequireNoRefuel)
            {
                return false;
            }

            var progress = MissionProgressCodec.Deserialize(progressData);
            return progress != null && progress.CompletedStops > 0;
        }
    }
}
