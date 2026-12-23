using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Utilitários puros para identificar missões locais, extrair pontos de interesse e escalas
    /// e formatar a exibição do itinerário no quadro de missões.
    /// </summary>
    public static class MissionPinLayout
    {
        public static bool IsLocal(Mission? m)
        {
            if (m == null) return false;
            string origin = (m.OriginICAO ?? string.Empty).Trim();
            string dest = (m.DestinationICAO ?? string.Empty).Trim();
            return origin.Length > 0 && string.Equals(origin, dest, StringComparison.OrdinalIgnoreCase);
        }

        public static GeoPoint? PointOfInterest(Mission? m)
        {
            if (m == null) return null;

            try
            {
                var visuals = ContractMarkerBuilder.Build(new[] { m });

                static bool IsValidCoord(double lat, double lon) =>
                    !double.IsNaN(lat) && !double.IsNaN(lon) &&
                    !double.IsInfinity(lat) && !double.IsInfinity(lon) &&
                    (lat != 0 || lon != 0);

                // 1. Primeiro marcador DropZone
                foreach (var mk in visuals.Markers)
                {
                    if (mk.Kind == ContractMarkerKind.DropZone && IsValidCoord(mk.Lat, mk.Lon))
                        return new GeoPoint(mk.Lat, mk.Lon);
                }

                // 2. Primeiro marcador Area
                foreach (var mk in visuals.Markers)
                {
                    if (mk.Kind == ContractMarkerKind.Area && IsValidCoord(mk.Lat, mk.Lon))
                        return new GeoPoint(mk.Lat, mk.Lon);
                }

                // 3. Centróide de SurveyArea.Corners
                if (visuals.SurveyArea != null && visuals.SurveyArea.Corners.Count > 0)
                {
                    double sumLat = 0;
                    double sumLon = 0;
                    int count = 0;
                    foreach (var corner in visuals.SurveyArea.Corners)
                    {
                        if (IsValidCoord(corner.Lat, corner.Lon))
                        {
                            sumLat += corner.Lat;
                            sumLon += corner.Lon;
                            count++;
                        }
                    }

                    if (count > 0)
                    {
                        double avgLat = sumLat / count;
                        double avgLon = sumLon / count;
                        if (IsValidCoord(avgLat, avgLon))
                            return new GeoPoint(avgLat, avgLon);
                    }
                }

                // 4. Primeiro marcador Point
                foreach (var mk in visuals.Markers)
                {
                    if (mk.Kind == ContractMarkerKind.Point && IsValidCoord(mk.Lat, mk.Lon))
                        return new GeoPoint(mk.Lat, mk.Lon);
                }

                // 5. Primeiro marcador Stop
                foreach (var mk in visuals.Markers)
                {
                    if (mk.Kind == ContractMarkerKind.Stop && IsValidCoord(mk.Lat, mk.Lon))
                        return new GeoPoint(mk.Lat, mk.Lon);
                }

                return null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MissionPinLayout] Erro ao extrair ponto de interesse: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Extrai os ICAOs de escalas intermediárias (<see cref="MultiStopContractData"/>) ou pista STOL
        /// (<see cref="StolContractData"/>) em ordem, normalizados em maiúsculas.
        /// </summary>
        public static IReadOnlyList<string> ExtractStopIcaos(Mission? m)
        {
            if (m == null) return Array.Empty<string>();

            var result = new List<string>();
            var stops = BriefingLegPlanner.ReadStops(m);
            if (stops.Count > 0)
            {
                foreach (var stop in stops)
                {
                    var icao = stop?.Icao?.Trim().ToUpperInvariant();
                    if (!string.IsNullOrEmpty(icao))
                        result.Add(icao);
                }
            }

            if (result.Count == 0 && !string.IsNullOrWhiteSpace(m.ContractData))
            {
                try
                {
                    using var doc = JsonDocument.Parse(m.ContractData);
                    if (doc.RootElement.TryGetProperty("StripIcao", out _))
                    {
                        var stol = JsonSerializer.Deserialize<StolContractData>(m.ContractData);
                        var stripIcao = stol?.StripIcao?.Trim().ToUpperInvariant();
                        if (!string.IsNullOrEmpty(stripIcao))
                            result.Add(stripIcao);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[MissionPinLayout] Erro ao ler StripIcao ({m.Id}): {ex.Message}");
                }
            }

            return result;
        }

        /// <summary>
        /// Itinerário completo para exibição no quadro de missões (ex.: "SDAI ➔ SBJD ➔ SDAI").
        /// </summary>
        public static string RouteDisplay(Mission? m)
        {
            if (m == null) return string.Empty;

            string origin = (m.OriginICAO ?? string.Empty).Trim().ToUpperInvariant();
            string dest = (m.DestinationDisplayIdent ?? string.Empty).Trim().ToUpperInvariant();
            var stops = ExtractStopIcaos(m);

            if (stops.Count > 0)
            {
                var parts = new List<string>(stops.Count + 2);
                if (!string.IsNullOrEmpty(origin)) parts.Add(origin);
                parts.AddRange(stops);
                if (!string.IsNullOrEmpty(dest)) parts.Add(dest);
                return string.Join(" ➔ ", parts);
            }

            if (IsLocal(m))
            {
                if (PointOfInterest(m) != null)
                    return !string.IsNullOrEmpty(origin)
                        ? $"{origin} (Local · {ResolveLocalOperationLabel(m)})"
                        : $"Local · {ResolveLocalOperationLabel(m)}";

                return !string.IsNullOrEmpty(origin) ? $"{origin} (Local)" : "Local";
            }

            return $"{origin} ➔ {dest}";
        }

        private static string ResolveLocalOperationLabel(Mission m)
        {
            string? raw = m.SubId?.Trim();
            string? canonical = !string.IsNullOrWhiteSpace(raw)
                ? (MissionCatalog.Shared.Get(raw)?.Id ?? raw)
                : null;

            if (!string.IsNullOrWhiteSpace(canonical))
            {
                switch (canonical.ToLowerInvariant())
                {
                    case "paraquedismo": return "Salto";
                    case "aerolevantamento": return "Levant.";
                    case "panoramico": return "Panorâm.";
                    case "sar": return "SAR";
                    case "pulverizacao": return "Agríc.";
                    case "inspecao_linhas": return "Inspeção";
                    case "patrulha_vigilancia": return "Patrulha";
                    case "monitoramento_trafego": return "Tráfego";
                    case "calibracao_auxilios": return "Calib.";
                    case "publicidade_aerea": return "Faixa";
                    case "reboque_planador": return "Reboque";
                    case "instrucao_stol": return "STOL";
                }
            }

            if (!string.IsNullOrWhiteSpace(m.ContractData))
            {
                try
                {
                    using var doc = JsonDocument.Parse(m.ContractData);
                    if (doc.RootElement.TryGetProperty("DropZoneLatitude", out _))
                        return "Salto";
                    if (doc.RootElement.TryGetProperty("RequiredLegs", out _))
                        return "Levant.";
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[MissionPinLayout] Erro ao classificar rótulo local ({m.Id}): {ex.Message}");
                }
            }

            return "Área";
        }
    }
}
