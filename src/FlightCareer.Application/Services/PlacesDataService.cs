using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FlightCareer.Application.Interfaces;

namespace FlightCareer.Application.Services
{
    public class PlacesDataService : IPlacesDataService
    {
        private static readonly object s_lock = new();
        private static bool s_loaded = false;

        private static readonly Dictionary<string, DropZoneInfo> s_dropZones = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> s_trainingAerodromes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ScenicAerodromeInfo> s_scenicAerodromes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<(int LatCell, int LonCell), List<TouristPoiInfo>> s_poiGrid = new();
        private static readonly List<TouristPoiInfo> s_allPois = new();
        private static readonly List<TrainingAreaInfo> s_trainingAreas = new();

        // Só é lido quando a primeira inspeção de linhas é sorteada
        private static readonly Lazy<InfraLineIndex> s_infraLines = new(LoadInfraLines);

        private readonly Dictionary<string, DropZoneInfo>? _customDropZones;
        private readonly HashSet<string>? _customTrainingAerodromes;
        private readonly Dictionary<string, ScenicAerodromeInfo>? _customScenicAerodromes;
        private readonly Dictionary<(int LatCell, int LonCell), List<TouristPoiInfo>>? _customPoiGrid;
        private readonly List<TouristPoiInfo>? _customAllPois;
        private readonly List<TrainingAreaInfo>? _customTrainingAreas;
        private readonly InfraLineIndex? _customInfraLines;

        public PlacesDataService()
        {
            EnsureDataLoaded();
        }

        /// <summary>
        /// Dados informados em memória (testes). Não há construtor público com listas de propósito: o contêiner de DI
        /// resolve qualquer IEnumerable como lista vazia, escolhia aquele construtor e o jogo rodava sem dados de lugares.
        /// </summary>
        public static PlacesDataService FromData(
            IEnumerable<DropZoneInfo>? dropZones,
            IEnumerable<string>? trainingAerodromes,
            IEnumerable<TouristPoiInfo>? pois,
            IEnumerable<ScenicAerodromeInfo>? scenicAerodromes = null,
            IEnumerable<TrainingAreaInfo>? trainingAreas = null,
            IEnumerable<InfraLine>? infraLines = null) =>
            new(dropZones, trainingAerodromes, pois, scenicAerodromes, trainingAreas, infraLines);

        private PlacesDataService(
            IEnumerable<DropZoneInfo>? dropZones,
            IEnumerable<string>? trainingAerodromes,
            IEnumerable<TouristPoiInfo>? pois,
            IEnumerable<ScenicAerodromeInfo>? scenicAerodromes,
            IEnumerable<TrainingAreaInfo>? trainingAreas,
            IEnumerable<InfraLine>? infraLines)
        {
            if (dropZones != null || trainingAerodromes != null || pois != null || scenicAerodromes != null || trainingAreas != null || infraLines != null)
            {
                _customInfraLines = infraLines != null ? new InfraLineIndex(infraLines) : InfraLineIndex.Empty;
                _customDropZones = new Dictionary<string, DropZoneInfo>(StringComparer.OrdinalIgnoreCase);
                if (dropZones != null)
                {
                    foreach (var dz in dropZones)
                    {
                        if (!string.IsNullOrWhiteSpace(dz.Icao))
                            _customDropZones[dz.Icao.Trim().ToUpperInvariant()] = dz;
                    }
                }

                _customTrainingAerodromes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (trainingAerodromes != null)
                {
                    foreach (var icao in trainingAerodromes)
                    {
                        if (!string.IsNullOrWhiteSpace(icao))
                            _customTrainingAerodromes.Add(icao.Trim().ToUpperInvariant());
                    }
                }

                if (scenicAerodromes != null)
                {
                    _customScenicAerodromes = new Dictionary<string, ScenicAerodromeInfo>(StringComparer.OrdinalIgnoreCase);
                    foreach (var sc in scenicAerodromes)
                    {
                        if (!string.IsNullOrWhiteSpace(sc.Icao))
                            _customScenicAerodromes[sc.Icao.Trim().ToUpperInvariant()] = sc;
                    }
                }

                _customPoiGrid = new Dictionary<(int, int), List<TouristPoiInfo>>();
                _customAllPois = new List<TouristPoiInfo>();
                if (pois != null)
                {
                    foreach (var poi in pois)
                    {
                        _customAllPois.Add(poi);
                        var cell = ((int)Math.Floor(poi.Lat), (int)Math.Floor(poi.Lon));
                        if (!_customPoiGrid.TryGetValue(cell, out var list))
                        {
                            list = new List<TouristPoiInfo>();
                            _customPoiGrid[cell] = list;
                        }
                        list.Add(poi);
                    }
                }

                if (trainingAreas != null)
                {
                    _customTrainingAreas = new List<TrainingAreaInfo>(trainingAreas);
                }
            }
            else
            {
                EnsureDataLoaded();
            }
        }

        public static void EnsureDataLoaded()
        {
            if (s_loaded) return;

            lock (s_lock)
            {
                if (s_loaded) return;

                LoadDropZones();
                LoadTrainingAerodromes();
                LoadScenicAerodromes();
                LoadTouristPois();
                LoadTrainingAreas();

                s_loaded = true;
            }
        }

        private static string? ResolvePlacesFilePath(string fileName)
        {
            var p1 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "places", fileName);
            if (File.Exists(p1)) return p1;

            var p2 = Path.Combine(Directory.GetCurrentDirectory(), "Data", "places", fileName);
            if (File.Exists(p2)) return p2;

            var p3 = Path.Combine(Directory.GetCurrentDirectory(), "..", "FlightCareer.Infrastructure", "Data", "places", fileName);
            if (File.Exists(p3)) return p3;

            var p4 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "FlightCareer.Infrastructure", "Data", "places", fileName);
            if (File.Exists(p4)) return p4;

            return null;
        }

        private static void LoadDropZones()
        {
            try
            {
                var path = ResolvePlacesFilePath("dropzones.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] dropzones.json não encontrado.");
                    return;
                }

                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("dropzones", out var arrayElem) && arrayElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in arrayElem.EnumerateArray())
                    {
                        string icao = elem.GetProperty("icao").GetString()?.Trim().ToUpperInvariant() ?? "";
                        string airport = elem.TryGetProperty("airport", out var a) ? a.GetString() ?? "" : "";
                        string cc = elem.TryGetProperty("cc", out var c) ? c.GetString() ?? "" : "";
                        string name = elem.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        double lat = elem.GetProperty("lat").GetDouble();
                        double lon = elem.GetProperty("lon").GetDouble();
                        string note = elem.TryGetProperty("note", out var nt) ? nt.GetString() ?? "" : "";

                        if (!string.IsNullOrEmpty(icao))
                        {
                            s_dropZones[icao] = new DropZoneInfo(icao, airport, cc, name, lat, lon, note);
                        }
                    }
                }
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregadas {s_dropZones.Count} zonas de salto.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar dropzones.json: {ex.Message}");
            }
        }

        private static void LoadTrainingAerodromes()
        {
            try
            {
                var path = ResolvePlacesFilePath("training_aerodromes.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] training_aerodromes.json não encontrado.");
                    return;
                }

                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("aerodromes", out var arrayElem) && arrayElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in arrayElem.EnumerateArray())
                    {
                        string icao = elem.GetProperty("icao").GetString()?.Trim().ToUpperInvariant() ?? "";
                        if (!string.IsNullOrEmpty(icao))
                        {
                            s_trainingAerodromes.Add(icao);
                        }
                    }
                }
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregados {s_trainingAerodromes.Count} aeródromos de instrução.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar training_aerodromes.json: {ex.Message}");
            }
        }

        private static void LoadScenicAerodromes()
        {
            try
            {
                var path = ResolvePlacesFilePath("scenic_aerodromes.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] scenic_aerodromes.json não encontrado.");
                    return;
                }

                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("aerodromes", out var arrayElem) && arrayElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in arrayElem.EnumerateArray())
                    {
                        string icao = elem.GetProperty("icao").GetString()?.Trim().ToUpperInvariant() ?? "";
                        string name = elem.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        string cc = elem.TryGetProperty("cc", out var c) ? c.GetString() ?? "" : "";
                        string note = elem.TryGetProperty("note", out var nt) ? nt.GetString() ?? "" : "";

                        var points = new List<ScenicPoint>();
                        if (elem.TryGetProperty("points", out var ptsElem) && ptsElem.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var pt in ptsElem.EnumerateArray())
                            {
                                string ptName = pt.GetProperty("n").GetString() ?? "";
                                double lat = pt.GetProperty("lat").GetDouble();
                                double lon = pt.GetProperty("lon").GetDouble();
                                if (!string.IsNullOrWhiteSpace(ptName))
                                {
                                    points.Add(new ScenicPoint(ptName, lat, lon));
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(icao))
                        {
                            string role = elem.TryGetProperty("role", out var roleElem) ? roleElem.GetString() ?? "panoramico" : "panoramico";
                            s_scenicAerodromes[icao] = new ScenicAerodromeInfo(icao, name, cc, note, points, role);
                        }
                    }
                }
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregados {s_scenicAerodromes.Count} aeródromos turísticos.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar scenic_aerodromes.json: {ex.Message}");
            }
        }

        private static void LoadTouristPois()
        {
            try
            {
                var path = ResolvePlacesFilePath("tourist_pois.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] tourist_pois.json não encontrado.");
                    return;
                }

                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("pois", out var arrayElem) && arrayElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in arrayElem.EnumerateArray())
                    {
                        string id = elem.GetProperty("id").GetString() ?? "";
                        string n = elem.GetProperty("n").GetString() ?? "";
                        double lat = elem.GetProperty("lat").GetDouble();
                        double lon = elem.GetProperty("lon").GetDouble();
                        string k = elem.GetProperty("k").GetString() ?? "";
                        string cc = elem.TryGetProperty("cc", out var c) ? c.GetString() ?? "" : "";
                        int p = elem.TryGetProperty("p", out var pElem) ? pElem.GetInt32() : 0;

                        var poi = new TouristPoiInfo(id, n, lat, lon, k, cc, p);
                        s_allPois.Add(poi);

                        var cell = ((int)Math.Floor(lat), (int)Math.Floor(lon));
                        if (!s_poiGrid.TryGetValue(cell, out var list))
                        {
                            list = new List<TouristPoiInfo>();
                            s_poiGrid[cell] = list;
                        }
                        list.Add(poi);
                    }
                }
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregados {s_allPois.Count} pontos turísticos (POIs).");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar tourist_pois.json: {ex.Message}");
            }
        }

        public int TouristPoisCount => _customAllPois != null ? _customAllPois.Count : s_allPois.Count;
        public int TrainingAerodromesCount => _customTrainingAerodromes != null ? _customTrainingAerodromes.Count : s_trainingAerodromes.Count;
        public int DropZonesCount => _customDropZones != null ? _customDropZones.Count : s_dropZones.Count;
        public int ScenicAerodromesCount => _customScenicAerodromes != null ? _customScenicAerodromes.Count : s_scenicAerodromes.Count;
        public int TrainingAreasCount => _customTrainingAreas != null ? _customTrainingAreas.Count : s_trainingAreas.Count;

        public bool IsTrainingAerodrome(string icao)
        {
            if (string.IsNullOrWhiteSpace(icao)) return false;
            string key = icao.Trim().ToUpperInvariant();
            if (_customTrainingAerodromes != null)
                return _customTrainingAerodromes.Contains(key);

            return s_trainingAerodromes.Contains(key);
        }

        public DropZoneInfo? GetDropZone(string icao)
        {
            if (string.IsNullOrWhiteSpace(icao)) return null;
            string key = icao.Trim().ToUpperInvariant();
            if (_customDropZones != null)
            {
                return _customDropZones.TryGetValue(key, out var dz) ? dz : null;
            }

            return s_dropZones.TryGetValue(key, out var globalDz) ? globalDz : null;
        }

        public ScenicAerodromeInfo? GetScenicAerodrome(string icao)
        {
            if (string.IsNullOrWhiteSpace(icao)) return null;
            string key = icao.Trim().ToUpperInvariant();
            if (_customScenicAerodromes != null)
            {
                return _customScenicAerodromes.TryGetValue(key, out var sc) ? sc : null;
            }

            return s_scenicAerodromes.TryGetValue(key, out var globalSc) ? globalSc : null;
        }

        public IReadOnlyList<TouristPoiInfo> FindPois(double lat, double lon, double minNm, double maxNm, IReadOnlySet<string>? kinds = null)
        {
            var grid = _customPoiGrid ?? s_poiGrid;
            var results = new List<TouristPoiInfo>();

            int minLatCell = (int)Math.Floor(lat - (maxNm / 60.0));
            int maxLatCell = (int)Math.Floor(lat + (maxNm / 60.0));
            double cosLat = Math.Max(0.01, Math.Cos(lat * Math.PI / 180.0));
            int minLonCell = (int)Math.Floor(lon - (maxNm / (60.0 * cosLat)));
            int maxLonCell = (int)Math.Floor(lon + (maxNm / (60.0 * cosLat)));

            for (int rLat = minLatCell; rLat <= maxLatCell; rLat++)
            {
                for (int rLon = minLonCell; rLon <= maxLonCell; rLon++)
                {
                    if (grid.TryGetValue((rLat, rLon), out var cellPois))
                    {
                        for (int i = 0; i < cellPois.Count; i++)
                        {
                            var poi = cellPois[i];
                            if (kinds != null && !kinds.Contains(poi.Kind))
                                continue;

                            double distNm = CalculateDistanceNM(lat, lon, poi.Lat, poi.Lon);
                            if (distNm >= minNm && distNm <= maxNm)
                            {
                                results.Add(poi);
                            }
                        }
                    }
                }
            }

            return results;
        }

        private static InfraLineIndex LoadInfraLines()
        {
            try
            {
                var path = ResolvePlacesFilePath("infra_lines.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] infra_lines.json não encontrado.");
                    return InfraLineIndex.Empty;
                }

                using var stream = File.OpenRead(path);
                var index = InfraLineIndex.Load(stream);
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregados {index.Count} traçados reais de ferrovias, linhas e dutos.");
                return index;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar infra_lines.json: {ex.Message}");
                return InfraLineIndex.Empty;
            }
        }

        public IReadOnlyList<InfraLineHit> FindInfraLines(double lat, double lon, double minNm, double maxNm) =>
            (_customInfraLines ?? s_infraLines.Value).Find(lat, lon, minNm, maxNm);

        private static void LoadTrainingAreas()
        {
            try
            {
                var path = ResolvePlacesFilePath("training_areas.json");
                if (path == null)
                {
                    System.Diagnostics.Debug.WriteLine("[PlacesDataService] training_areas.json não encontrado.");
                    return;
                }

                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("areas", out var arrayElem) && arrayElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in arrayElem.EnumerateArray())
                    {
                        string id = elem.GetProperty("id").GetString()?.Trim().ToUpperInvariant() ?? "";
                        string name = elem.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        string kind = elem.TryGetProperty("kind", out var k) ? k.GetString() ?? "instrucao" : "instrucao";
                        double lat = elem.GetProperty("lat").GetDouble();
                        double lon = elem.GetProperty("lon").GetDouble();
                        double radiusNm = elem.GetProperty("radiusNm").GetDouble();
                        int floorFt = elem.GetProperty("floorFt").GetInt32();
                        string floorRef = elem.TryGetProperty("floorRef", out var fr) ? fr.GetString() ?? "SFC" : "SFC";
                        int ceilFt = elem.GetProperty("ceilFt").GetInt32();
                        string ceilRef = elem.TryGetProperty("ceilRef", out var cr) ? cr.GetString() ?? "MSL" : "MSL";

                        if (!string.IsNullOrEmpty(id))
                        {
                            s_trainingAreas.Add(new TrainingAreaInfo(id, name, kind, lat, lon, radiusNm, floorFt, floorRef, ceilFt, ceilRef));
                        }
                    }
                }
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Carregadas {s_trainingAreas.Count} áreas de instrução/acrobacia.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PlacesDataService] Erro ao carregar training_areas.json: {ex.Message}");
            }
        }

        public IReadOnlyList<TrainingAreaInfo> FindTrainingAreas(double lat, double lon, double maxNm = 25.0, string kind = "instrucao")
        {
            var source = _customTrainingAreas ?? s_trainingAreas;
            var results = new List<(TrainingAreaInfo Area, double Distance)>();

            for (int i = 0; i < source.Count; i++)
            {
                var area = source[i];
                if (!string.Equals(area.Kind, kind, StringComparison.OrdinalIgnoreCase))
                    continue;

                double dist = CalculateDistanceNM(lat, lon, area.Lat, area.Lon);
                if (dist <= maxNm)
                {
                    results.Add((area, dist));
                }
            }

            return results
                .OrderBy(r => r.Distance)
                .ThenBy(r => r.Area.Id, StringComparer.Ordinal)
                .Select(r => r.Area)
                .ToList();
        }

        public static double CalculateDistanceNM(double lat1, double lon1, double lat2, double lon2)
        {
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;

            double a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);

            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
            return 6371.0 * c / 1.852;
        }
    }
}
