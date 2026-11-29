using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    }
}
