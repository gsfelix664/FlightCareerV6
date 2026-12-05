using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Estado parcial de progresso de uma missão multi-voo (escalas cumpridas, pontos visitados e combustível ao fim da perna).
    /// </summary>
    public sealed record MissionProgress(
        int CompletedStops,
        IReadOnlyList<string> VisitedWaypoints,
        double? LastSegmentFuelGal,
        bool RefuelViolation = false,
        bool OrderViolation = false,
        string? FailureReason = null,
        string? OriginalOriginIcao = null,
        double? OriginalDistanceNm = null,
        IReadOnlyList<LandingGradeEntry>? LandingGrades = null,
        DateTime? LastStopArrivalUtc = null);

    /// <summary>
    /// Serialização, desserialização e mesclagem monotônica de <see cref="MissionProgress"/>.
    /// </summary>
    public static class MissionProgressCodec
    {
        public static string Serialize(MissionProgress progress)
        {
            ArgumentNullException.ThrowIfNull(progress);
            var normalized = progress.VisitedWaypoints == null
                ? progress with { VisitedWaypoints = Array.Empty<string>() }
                : progress;
            return JsonSerializer.Serialize(normalized);
        }

        public static MissionProgress? Deserialize(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                var parsed = JsonSerializer.Deserialize<MissionProgress>(json);
                if (parsed == null)
                {
                    return null;
                }

                return parsed.VisitedWaypoints == null
                    ? parsed with { VisitedWaypoints = Array.Empty<string>() }
                    : parsed;
            }
            catch (JsonException ex)
            {
                Debug.WriteLine($"[MissionProgressCodec] Progresso inválido: {ex.Message}");
                return null;
            }
        }

        public static MissionProgress Merge(
            MissionProgress? previous,
            int completedStops,
            IEnumerable<string>? allowedWaypoints,
            IEnumerable<string>? visitedWaypoints,
            double? lastSegmentFuelGal,
            bool refuelViolation = false,
            bool orderViolation = false,
            string? failureReason = null,
            string? originalOriginIcao = null,
            double? originalDistanceNm = null,
            IEnumerable<LandingGradeEntry>? newLandingGrades = null,
            DateTime? lastStopArrivalUtc = null)
        {
            int mergedStops = Math.Max(0, Math.Max(previous?.CompletedStops ?? 0, completedStops));

            var visitedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (previous?.VisitedWaypoints != null)
            {
                foreach (var wp in previous.VisitedWaypoints)
                {
                    if (!string.IsNullOrWhiteSpace(wp))
                    {
                        visitedSet.Add(wp.Trim());
                    }
                }
            }

            if (visitedWaypoints != null)
            {
                foreach (var wp in visitedWaypoints)
                {
                    if (!string.IsNullOrWhiteSpace(wp))
                    {
                        visitedSet.Add(wp.Trim());
                    }
                }
            }

            var mergedVisited = new List<string>();
            var addedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (allowedWaypoints != null)
            {
                foreach (var allowed in allowedWaypoints)
                {
                    if (string.IsNullOrWhiteSpace(allowed)) continue;
                    string trimmed = allowed.Trim();
                    if (visitedSet.Contains(trimmed) && addedSet.Add(trimmed))
                    {
                        mergedVisited.Add(trimmed);
                    }
                }
            }

            double? mergedFuel = lastSegmentFuelGal ?? previous?.LastSegmentFuelGal;
            bool mergedRefuelViolation = (previous?.RefuelViolation ?? false) || refuelViolation;
            bool mergedOrderViolation = (previous?.OrderViolation ?? false) || orderViolation;

            string? mergedFailureReason = null;
            if (mergedRefuelViolation || mergedOrderViolation)
            {
                bool prevHadViolation = (previous?.RefuelViolation ?? false) || (previous?.OrderViolation ?? false);
                string? prevReason = prevHadViolation && !string.IsNullOrWhiteSpace(previous?.FailureReason)
                    ? previous!.FailureReason
                    : null;
                string? currReason = (refuelViolation || orderViolation) && !string.IsNullOrWhiteSpace(failureReason)
                    ? failureReason
                    : null;
                mergedFailureReason = prevReason ?? currReason;
            }

            string? prevOrigin = string.IsNullOrWhiteSpace(previous?.OriginalOriginIcao)
                ? null
                : previous!.OriginalOriginIcao!.Trim();
            string? currOrigin = string.IsNullOrWhiteSpace(originalOriginIcao)
                ? null
                : originalOriginIcao.Trim();
            string? mergedOriginalOrigin = prevOrigin ?? currOrigin;
            double? mergedOriginalDistance = previous?.OriginalDistanceNm ?? originalDistanceNm;

            List<LandingGradeEntry>? mergedGrades = null;
            if (previous?.LandingGrades != null)
            {
                foreach (var g in previous.LandingGrades)
                {
                    if (g != null)
                    {
                        mergedGrades ??= new List<LandingGradeEntry>();
                        mergedGrades.Add(g);
                    }
                }
            }
            if (newLandingGrades != null)
            {
                foreach (var g in newLandingGrades)
                {
                    if (g != null)
                    {
                        mergedGrades ??= new List<LandingGradeEntry>();
                        mergedGrades.Add(g);
                    }
                }
            }

            DateTime? mergedLastStopArrivalUtc = lastStopArrivalUtc ?? previous?.LastStopArrivalUtc;

            return new MissionProgress(
                mergedStops,
                mergedVisited,
                mergedFuel,
                mergedRefuelViolation,
                mergedOrderViolation,
                mergedFailureReason,
                mergedOriginalOrigin,
                mergedOriginalDistance,
                mergedGrades,
                mergedLastStopArrivalUtc);
        }
    }
}
