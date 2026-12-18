using System;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Regras puras do ciclo de vida do contrato aceito: snapshot da origem/distância/XP originais,
    /// devolução única ao quadro, detecção de deslocamento e entrega por terra após pouso fora de pista.
    /// </summary>
    public static class ContractLifecycle
    {
        public static void CaptureOriginalSnapshot(Mission mission, string? generator = null)
        {
            ArgumentNullException.ThrowIfNull(mission);

            if (!string.IsNullOrWhiteSpace(mission.OriginalOriginICAO))
            {
                return;
            }

            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            mission.OriginalOriginICAO = ResolveOriginalOrigin(mission, generator);
            mission.OriginalDistanceNM ??= progress?.OriginalDistanceNm ?? mission.DistanceNM;
            mission.OriginalExperienceGain ??= mission.ExperienceGain;
        }

        public static string ResolveOriginalOrigin(Mission mission, string? generator = null)
        {
            ArgumentNullException.ThrowIfNull(mission);

            if (!string.IsNullOrWhiteSpace(mission.OriginalOriginICAO))
            {
                return mission.OriginalOriginICAO.Trim();
            }

            string? resolvedGenerator = generator ?? MissionCatalog.Shared.Get(mission.SubId)?.Generator;
            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            return MultiLegContract.ResolveOriginalOrigin(
                resolvedGenerator,
                mission.OriginICAO,
                mission.DestinationICAO,
                progress);
        }

        public static double? ResolveOriginalDistance(Mission mission, double? fallbackDistance = null)
        {
            ArgumentNullException.ThrowIfNull(mission);

            if (mission.OriginalDistanceNM.HasValue)
            {
                return mission.OriginalDistanceNM.Value;
            }

            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            if (progress?.OriginalDistanceNm != null)
            {
                return progress.OriginalDistanceNm.Value;
            }

            return fallbackDistance;
        }

        public static void ReturnToBoard(
            Mission mission,
            DateTime now,
            int maxExpHours,
            double? fallbackDistance = null)
        {
            ArgumentNullException.ThrowIfNull(mission);

            string? generator = MissionCatalog.Shared.Get(mission.SubId)?.Generator;
            string originalOrigin = ResolveOriginalOrigin(mission, generator);
            double? resolvedDistance = ResolveOriginalDistance(mission, fallbackDistance);
            int? originalXp = mission.OriginalExperienceGain;

            MultiLegContract.ApplyCancellation(mission, originalOrigin, resolvedDistance, now, maxExpHours);

            if (originalXp.HasValue)
            {
                mission.ExperienceGain = originalXp.Value;
            }

            mission.OriginalOriginICAO = null;
            mission.OriginalDistanceNM = null;
            mission.OriginalExperienceGain = null;
        }

        public static bool HasMoved(Mission mission, string? currentAirportIcao = null)
        {
            ArgumentNullException.ThrowIfNull(mission);

            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            if ((progress?.CompletedStops ?? 0) > 0)
            {
                return true;
            }

            string originalOrigin = ResolveOriginalOrigin(mission);
            if (!string.Equals(mission.OriginICAO, originalOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(currentAirportIcao)
                && !string.Equals(currentAirportIcao, originalOrigin, StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanCompleteOffFieldByGround(Mission? mission)
        {
            if (mission == null)
            {
                return false;
            }

            if (mission.RequiredTouchAndGoes > 0
                || !string.IsNullOrWhiteSpace(mission.OverflyWaypoints)
                || !string.IsNullOrWhiteSpace(mission.ContractData))
            {
                return false;
            }

            string? generator = MissionCatalog.Shared.Get(mission.SubId)?.Generator;
            return string.IsNullOrWhiteSpace(generator)
                || string.Equals(generator, "standard", StringComparison.OrdinalIgnoreCase);
        }
    }
}
