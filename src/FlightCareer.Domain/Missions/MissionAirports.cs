using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Extrai de forma pura os códigos ICAO de aeroportos relevantes para um contrato
    /// (no quadro ou já aceito), ignorando pontos de sobrevoo (<see cref="Mission.OverflyWaypoints"/>).
    /// </summary>
    public static class MissionAirports
    {
        public static IReadOnlyList<string> ForBoard(Mission m)
        {
            if (m == null) return Array.Empty<string>();
            return Collect(m, includeOrigin: true, onlyRemainingStops: false);
        }

        public static IReadOnlyList<string> ForAccepted(Mission m, string? aircraftLocationIcao)
        {
            if (m == null) return Array.Empty<string>();
            bool includeOrigin = !ManifestScope.IsAtAircraft(m, aircraftLocationIcao);
            return Collect(m, includeOrigin, onlyRemainingStops: true);
        }

        private static IReadOnlyList<string> Collect(Mission m, bool includeOrigin, bool onlyRemainingStops)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (includeOrigin)
            {
                Add(result, seen, m.OriginICAO);
            }

            Add(result, seen, m.DestinationICAO);

            if (!string.IsNullOrWhiteSpace(m.ContractData))
            {
                CollectContractDataAirports(m, onlyRemainingStops, result, seen);
            }

            return result;
        }

        private static void CollectContractDataAirports(
            Mission m,
            bool onlyRemainingStops,
            List<string> result,
            HashSet<string> seen)
        {
            try
            {
                using var doc = JsonDocument.Parse(m.ContractData!);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                if (doc.RootElement.TryGetProperty("Stops", out _))
                {
                    var multi = MultiLegContract.ParseContract(m.ContractData);
                    if (multi?.Stops != null && multi.Stops.Count > 0)
                    {
                        var stops = onlyRemainingStops
                            ? MultiLegContract.RemainingStops(multi.Stops, MissionProgressCodec.Deserialize(m.ProgressData)?.CompletedStops ?? 0)
                            : multi.Stops;

                        foreach (var stop in stops)
                        {
                            if (stop != null)
                            {
                                Add(result, seen, stop.Icao);
                            }
                        }
                    }
                }

                if (doc.RootElement.TryGetProperty("StripIcao", out _))
                {
                    var stol = JsonSerializer.Deserialize<StolContractData>(m.ContractData!);
                    if (stol != null)
                    {
                        Add(result, seen, stol.StripIcao);
                    }
                }
            }
            catch (JsonException ex)
            {
                Debug.WriteLine($"[MissionAirports] ContractData inválido ({m.Id}): {ex.Message}");
            }
        }

        private static void Add(List<string> result, HashSet<string> seen, string? ident)
        {
            if (string.IsNullOrWhiteSpace(ident)) return;
            string trimmed = ident.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }
    }
}
