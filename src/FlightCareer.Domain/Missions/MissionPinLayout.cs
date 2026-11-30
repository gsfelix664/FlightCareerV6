using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    public enum MissionPinGroup
    {
        Instrucao,
        Turismo,
        Passageiros,
        Carga,
        TrabalhoAereo,
        Translado
    }

    public sealed record MissionPinInput(object Key, Mission Mission, double AirportLat, double AirportLon);

    public sealed record MissionPinPlacement(
        object Key,
        MissionPinGroup Group,
        double Lat,
        double Lon,
        bool IsLocal,
        bool HasOwnPoint);

    public sealed record ScreenPin(int Index, double X, double Y);

    public sealed record PinCluster(IReadOnlyList<int> Members, double X, double Y);

    /// <summary>
    /// Classificação de grupo, posição (aeroporto ou ponto de interesse para missões locais) e
    /// agrupamento em tela dos pinos do mapa do quadro. Lógica pura, sem dependências de UI.
    /// </summary>
    public static class MissionPinLayout
    {
        public static MissionPinGroup GroupOf(Mission? m)
        {
            if (m == null) return MissionPinGroup.Translado;

            string? raw = m.SubId?.Trim();
            string? canonical = !string.IsNullOrWhiteSpace(raw)
                ? (MissionCatalog.Shared.Get(raw)?.Id ?? raw)
                : null;

            if (!string.IsNullOrWhiteSpace(canonical))
            {
                if (string.Equals(canonical, "panoramico", StringComparison.OrdinalIgnoreCase))
                    return MissionPinGroup.Turismo;

                if (string.Equals(canonical, "demo_flight", StringComparison.OrdinalIgnoreCase))
                    return MissionPinGroup.Passageiros;

                if (string.Equals(canonical, "ferry_posicionamento", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "translado_manutencao", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "ferry_permit", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "check_flight", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "translado_piloto_agricola", StringComparison.OrdinalIgnoreCase))
                {
                    return MissionPinGroup.Translado;
                }
            }

            var kind = MissionBoardCategory.Classify(m.SubId, m.MissionCategoryType);
            return kind switch
            {
                MissionBoardKind.Instrucao => MissionPinGroup.Instrucao,
                MissionBoardKind.Carga => MissionPinGroup.Carga,
                MissionBoardKind.Sae => MissionPinGroup.TrabalhoAereo,
                MissionBoardKind.TaxiAereo or
                MissionBoardKind.LinhaRegional or
                MissionBoardKind.LinhaRegular or
                MissionBoardKind.Medica => MissionPinGroup.Passageiros,
                _ => MissionPinGroup.Translado
            };
        }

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

        public static IReadOnlyList<MissionPinPlacement> Place(IReadOnlyList<MissionPinInput>? inputs)
        {
            if (inputs == null || inputs.Count == 0)
                return Array.Empty<MissionPinPlacement>();

            var result = new List<MissionPinPlacement>(inputs.Count);

            foreach (var input in inputs)
            {
                if (input?.Mission == null) continue;

                var group = GroupOf(input.Mission);
                bool isLocal = IsLocal(input.Mission);
                bool hasAirport = input.AirportLat != 0 || input.AirportLon != 0;

                if (!isLocal)
                {
                    if (hasAirport)
                    {
                        result.Add(new MissionPinPlacement(
                            input.Key,
                            group,
                            input.AirportLat,
                            input.AirportLon,
                            IsLocal: false,
                            HasOwnPoint: false));
                    }
                    continue;
                }

                var poi = PointOfInterest(input.Mission);
                if (poi != null && (poi.Lat != 0 || poi.Lon != 0))
                {
                    result.Add(new MissionPinPlacement(
                        input.Key,
                        group,
                        poi.Lat,
                        poi.Lon,
                        IsLocal: true,
                        HasOwnPoint: true));
                }
                else if (hasAirport)
                {
                    result.Add(new MissionPinPlacement(
                        input.Key,
                        group,
                        input.AirportLat,
                        input.AirportLon,
                        IsLocal: true,
                        HasOwnPoint: false));
                }
            }

            return result;
        }

        private sealed class MutableCluster
        {
            public List<int> Members { get; } = new();
            public double SumX;
            public double SumY;
            public double CenterX => SumX / Members.Count;
            public double CenterY => SumY / Members.Count;

            public void Add(ScreenPin pin)
            {
                Members.Add(pin.Index);
                SumX += pin.X;
                SumY += pin.Y;
            }
        }

        public static IReadOnlyList<PinCluster> Cluster(IReadOnlyList<ScreenPin>? pins, double thresholdPx = 45)
        {
            if (pins == null || pins.Count == 0)
                return Array.Empty<PinCluster>();

            var clusters = new List<MutableCluster>();

            foreach (var pin in pins)
            {
                MutableCluster? nearest = null;
                double minDistance = double.MaxValue;

                foreach (var c in clusters)
                {
                    double dx = pin.X - c.CenterX;
                    double dy = pin.Y - c.CenterY;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < thresholdPx && dist < minDistance)
                    {
                        minDistance = dist;
                        nearest = c;
                    }
                }

                if (nearest != null)
                {
                    nearest.Add(pin);
                }
                else
                {
                    var created = new MutableCluster();
                    created.Add(pin);
                    clusters.Add(created);
                }
            }

            var result = new List<PinCluster>(clusters.Count);
            foreach (var c in clusters)
            {
                result.Add(new PinCluster(c.Members, c.CenterX, c.CenterY));
            }
            return result;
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
        /// Rótulo curto exibido no pino do mapa para a missão:
        /// destino em voos ponto-a-ponto; escala com "↺" em ida-e-volta; nome da operação em locais com ponto/área próprio.
        /// </summary>
        public static string PinLabel(Mission? m, bool hasOwnPoint = false)
        {
            if (m == null) return string.Empty;

            string origin = (m.OriginICAO ?? string.Empty).Trim().ToUpperInvariant();
            string dest = (m.DestinationICAO ?? string.Empty).Trim().ToUpperInvariant();

            if (!IsLocal(m))
                return dest;

            var stops = ExtractStopIcaos(m);
            if (stops.Count == 1)
                return $"{stops[0]} ↺";
            if (stops.Count > 1)
                return $"{stops[0]} +{stops.Count - 1} ↺";

            if (hasOwnPoint)
                return ResolveLocalOperationLabel(m);

            return !string.IsNullOrEmpty(origin) ? $"{origin} ↺" : "Local";
        }

        /// <summary>
        /// Itinerário completo para exibição no painel e cartão de hover (ex.: "SDAI ➔ SBJD ➔ SDAI").
        /// </summary>
        public static string RouteDisplay(Mission? m)
        {
            if (m == null) return string.Empty;

            string origin = (m.OriginICAO ?? string.Empty).Trim().ToUpperInvariant();
            string dest = (m.DestinationICAO ?? string.Empty).Trim().ToUpperInvariant();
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

        /// <summary>
        /// Rótulo da bolha de agrupamento: "ICAO · n" quando todas as missões estão no mesmo aeródromo,
        /// ou "[ n ]" quando agrupa pontos diferentes pelo zoom.
        /// </summary>
        public static string ClusterLabel(IReadOnlyList<string>? icaos, bool samePoint)
        {
            if (icaos == null || icaos.Count == 0)
                return "[ 0 ]";

            if (samePoint)
            {
                string? common = null;
                bool allSame = true;
                foreach (var raw in icaos)
                {
                    var trimmed = raw?.Trim().ToUpperInvariant();
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        allSame = false;
                        break;
                    }
                    if (common == null)
                    {
                        common = trimmed;
                    }
                    else if (!string.Equals(common, trimmed, StringComparison.Ordinal))
                    {
                        allSame = false;
                        break;
                    }
                }

                if (allSame && !string.IsNullOrEmpty(common))
                    return $"{common} · {icaos.Count}";
            }

            return $"[ {icaos.Count} ]";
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
