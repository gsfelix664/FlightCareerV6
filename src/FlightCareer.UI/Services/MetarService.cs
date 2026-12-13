using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Weather;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlightCareer.UI.Services
{
    public class MetarInfo
    {
        public string Icao { get; set; } = string.Empty;
        public string RawMetar { get; set; } = string.Empty;
        public string FlightCategory { get; set; } = "VFR"; // VFR, MVFR, IFR, LIFR
        public int? WindDir { get; set; }
        public int? WindSpeedKt { get; set; }
        public int? WindGustKt { get; set; }
        public string VisibilityStr { get; set; } = string.Empty;
        public double? TempC { get; set; }
        public double? DewpointC { get; set; }
        public double? AltimeterHpa { get; set; }
        public DateTime ReportTime { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public bool IsNearestStation { get; set; }
        public string? NearestStationIcao { get; set; }
        public double? DistanceToStationNm { get; set; }

        public string CategoryColor => FlightCategory switch
        {
            "LIFR" => "#E040FB", // Roxo / Magenta
            "IFR" => "#FF5252",  // Vermelho
            "MVFR" => "#FFB300", // Âmbar
            _ => "#00E676"       // Verde VFR
        };

        public string CategoryIcon => FlightCategory switch
        {
            "LIFR" => "🌫️",
            "IFR" => "🌧️",
            "MVFR" => "⛅",
            _ => "☀️"
        };

        public string FormattedSummary
        {
            get
            {
                if (string.IsNullOrWhiteSpace(RawMetar))
                    return "Meteorologia indisponível no momento";

                if (IsNearestStation)
                {
                    return $"Via {NearestStationIcao} ({DistanceToStationNm:F0} NM): {RawMetar}";
                }

                return RawMetar;
            }
        }
    }

    /// <summary>
    /// Serviço de Meteorologia Aeronáutica Real conectado diretamente à API oficial da NOAA (AviationWeather.gov).
    /// Realiza requisições em lote de alta performance, armazena cache com TTL e resolve estações próximas para pistas não reportantes.
    /// </summary>
    public class MetarService
    {
        private readonly HttpClient _httpClient;
        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        private readonly ConcurrentDictionary<string, (MetarInfo Info, DateTime FetchedAt)> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTime> _noStationCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly TimeSpan _cacheTtl = TimeSpan.FromMinutes(10);

        [ActivatorUtilitiesConstructor]
        public MetarService(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(12)
            };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "FlightCareerV6/1.0 (Aviation Weather Client; Windows)");
        }

        /// <summary>
        /// Obtém o METAR real de um aeroporto específico.
        /// </summary>
        public async Task<MetarInfo?> GetMetarAsync(string icao, CancellationToken ct = default)
        {
            var dict = await GetMetarsAsync(new[] { icao }, ct);
            dict.TryGetValue(icao, out var metar);
            return metar;
        }

        /// <summary>
        /// Obtém em lote os METARs reais para uma coleção de códigos ICAO.
        /// </summary>
        public async Task<Dictionary<string, MetarInfo>> GetMetarsAsync(IEnumerable<string> icaos, CancellationToken ct = default)
        {
            var result = new Dictionary<string, MetarInfo>(StringComparer.OrdinalIgnoreCase);
            var distinctIcaos = icaos
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim().ToUpper())
                .Distinct()
                .ToList();

            if (!distinctIcaos.Any())
                return result;

            var toFetch = new List<string>();
            var skippedNoStation = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var now = DateTime.UtcNow;

            foreach (var icao in distinctIcaos)
            {
                if (_cache.TryGetValue(icao, out var entry) && (now - entry.FetchedAt) < _cacheTtl)
                {
                    result[icao] = entry.Info;
                }
                else if (_noStationCache.TryGetValue(icao, out var noStationAt) && (now - noStationAt) < _cacheTtl)
                {
                    skippedNoStation.Add(icao);
                }
                else
                {
                    toFetch.Add(icao);
                }
            }

            var idsFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (toFetch.Any())
            {
                // Dividir em lotes de 60 aeroportos por chamada
                const int batchSize = 60;
                for (int i = 0; i < toFetch.Count; i += batchSize)
                {
                    if (ct.IsCancellationRequested)
                        break;

                    var batch = toFetch.Skip(i).Take(batchSize).ToList();
                    bool batchComplete = await FetchBatchFromNoaaAsync(batch, result, ct);
                    if (!batchComplete)
                    {
                        foreach (var id in batch)
                            idsFailed.Add(id);
                    }
                }
            }

            // Para os aeroportos solicitados que não foram retornados pela NOAA (pistas pequenas sem estação AWOS/METAR):
            // Busca estações reportantes reais por área ao redor do aeródromo (até 60 NM e depois 200 NM)
            var missingIcaos = distinctIcaos
                .Where(id => !result.ContainsKey(id) && !skippedNoStation.Contains(id))
                .ToList();
            if (missingIcaos.Any() && !ct.IsCancellationRequested)
            {
                await ResolveNearestReportingStationsAsync(missingIcaos, idsFailed, result, ct);
            }

            return result;
        }

        private async Task<bool> FetchBatchFromNoaaAsync(List<string> batch, Dictionary<string, MetarInfo> result, CancellationToken ct)
        {
            string idsParam = string.Join(",", batch);
            string url = $"https://aviationweather.gov/api/data/metar?ids={idsParam}&format=json";

            var (stations, complete) = await FetchFromNoaaAsync(url, ct);
            var now = DateTime.UtcNow;

            foreach (var metar in stations)
            {
                _cache[metar.Icao] = (metar, now);
                _noStationCache.TryRemove(metar.Icao, out _);
                result[metar.Icao] = metar;
            }

            return complete;
        }

        private async Task<(List<MetarInfo> Stations, bool Complete)> FetchFromNoaaAsync(string url, CancellationToken ct)
        {
            var stations = new List<MetarInfo>();
            try
            {
                using var response = await _httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[METAR] NOAA retornou HTTP {(int)response.StatusCode} para {url}");
                    return (stations, false);
                }

                if (response.StatusCode == HttpStatusCode.NoContent)
                    return (stations, true);

                string json = await response.Content.ReadAsStringAsync(ct);
                if (string.IsNullOrWhiteSpace(json) || json.Trim() == "[]")
                    return (stations, true);

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Debug.WriteLine($"[METAR] Resposta inesperada da NOAA (JSON não é array) para {url}");
                    return (stations, false);
                }

                int rawCount = doc.RootElement.GetArrayLength();
                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    var metar = ParseMetarElement(element);
                    if (metar != null && !string.IsNullOrWhiteSpace(metar.Icao))
                        stations.Add(metar);
                }

                return (stations, rawCount < NearestStationSearch.ApiResultLimit);
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine($"[METAR] Consulta à NOAA cancelada: {url}");
                return (stations, false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[METAR] Falha ao consultar NOAA ({url}): {ex.Message}");
                return (stations, false);
            }
        }

        private MetarInfo? ParseMetarElement(JsonElement el)
        {
            try
            {
                string icao = el.TryGetProperty("icaoId", out var pIcao) ? pIcao.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(icao))
                    return null;

                string rawMetar = el.TryGetProperty("rawOb", out var pRaw) ? pRaw.GetString() ?? "" : "";
                string fltCat = el.TryGetProperty("fltCat", out var pCat) ? pCat.GetString() ?? "VFR" : "VFR";
                
                // Normalizar categoria
                fltCat = fltCat.Trim().ToUpper() switch
                {
                    "LIFR" => "LIFR",
                    "IFR" => "IFR",
                    "MVFR" => "MVFR",
                    _ => "VFR"
                };

                int? wdir = null;
                if (el.TryGetProperty("wdir", out var pWdir) && pWdir.ValueKind == JsonValueKind.Number)
                    wdir = pWdir.GetInt32();

                int? wspd = null;
                if (el.TryGetProperty("wspd", out var pWspd) && pWspd.ValueKind == JsonValueKind.Number)
                    wspd = pWspd.GetInt32();

                int? wgst = null;
                if (el.TryGetProperty("wgst", out var pWgst) && pWgst.ValueKind == JsonValueKind.Number)
                    wgst = pWgst.GetInt32();

                double? temp = null;
                if (el.TryGetProperty("temp", out var pTemp) && pTemp.ValueKind == JsonValueKind.Number)
                    temp = pTemp.GetDouble();

                double? dewp = null;
                if (el.TryGetProperty("dewp", out var pDewp) && pDewp.ValueKind == JsonValueKind.Number)
                    dewp = pDewp.GetDouble();

                double? altim = null;
                if (el.TryGetProperty("altim", out var pAltim) && pAltim.ValueKind == JsonValueKind.Number)
                    altim = pAltim.GetDouble();

                double lat = el.TryGetProperty("lat", out var pLat) && pLat.ValueKind == JsonValueKind.Number ? pLat.GetDouble() : 0.0;
                double lon = el.TryGetProperty("lon", out var pLon) && pLon.ValueKind == JsonValueKind.Number ? pLon.GetDouble() : 0.0;

                DateTime reportTime = DateTime.UtcNow;
                if (el.TryGetProperty("reportTime", out var pRep) && pRep.GetString() is string repStr && DateTime.TryParse(repStr, out var parsedTime))
                    reportTime = parsedTime;

                string visibStr = "";
                if (el.TryGetProperty("visib", out var pVis))
                {
                    visibStr = pVis.ValueKind == JsonValueKind.String ? pVis.GetString() ?? "" : pVis.ToString();
                }

                return new MetarInfo
                {
                    Icao = icao,
                    RawMetar = rawMetar,
                    FlightCategory = fltCat,
                    WindDir = wdir,
                    WindSpeedKt = wspd,
                    WindGustKt = wgst,
                    TempC = temp,
                    DewpointC = dewp,
                    AltimeterHpa = altim,
                    Latitude = lat,
                    Longitude = lon,
                    ReportTime = reportTime,
                    VisibilityStr = visibStr,
                    IsNearestStation = false
                };
            }
            catch
            {
                return null;
            }
        }

        private async Task ResolveNearestReportingStationsAsync(
            List<string> missingIcaos,
            HashSet<string> idsFailed,
            Dictionary<string, MetarInfo> result,
            CancellationToken ct)
        {
            try
            {
                // Obter coordenadas dos aeródromos sem METAR direto (uma única consulta sem rastreamento)
                await using var context = await _contextFactory.CreateDbContextAsync(ct);
                var missingAirports = await context.Airports
                    .AsNoTracking()
                    .Where(a => missingIcaos.Contains(a.ICAO))
                    .ToDictionaryAsync(a => a.ICAO, StringComparer.OrdinalIgnoreCase, ct);

                var targets = new List<GeoPoint>();
                foreach (var icao in missingIcaos)
                {
                    if (missingAirports.TryGetValue(icao, out var airport) && HasValidCoordinates(airport.Latitude, airport.Longitude))
                        targets.Add(new GeoPoint(icao, airport.Latitude, airport.Longitude));
                }

                if (targets.Count == 0)
                    return;

                // Etapa perto (60 NM)
                var remainingForFar = new List<GeoPoint>();
                foreach (var cluster in NearestStationSearch.Cluster(targets))
                {
                    if (ct.IsCancellationRequested)
                        return;

                    bool nearComplete = await FetchClusterAreaAsync(cluster, NearestStationSearch.NearRadiusNm, ct);
                    if (!nearComplete)
                    {
                        remainingForFar.AddRange(cluster);
                        continue;
                    }

                    var now = DateTime.UtcNow;
                    var (byIcao, candidatePoints) = BuildActiveCandidatePool(now);

                    foreach (var target in cluster)
                    {
                        var match = NearestStationSearch.FindNearest(target, candidatePoints, NearestStationSearch.NearRadiusNm);
                        if (match.HasValue)
                        {
                            var derivedMetar = CreateDerivedMetar(target, byIcao[match.Value.Station.Icao], match.Value.DistanceNm);
                            result[target.Icao] = derivedMetar;

                            if (!idsFailed.Contains(target.Icao))
                            {
                                _cache[target.Icao] = (derivedMetar, now);
                                _noStationCache.TryRemove(target.Icao, out _);
                            }
                        }
                        else
                        {
                            remainingForFar.Add(target);
                        }
                    }
                }

                if (remainingForFar.Count == 0 || ct.IsCancellationRequested)
                    return;

                // Etapa longe (200 NM) apenas para os que ficaram sem estação na etapa perto
                foreach (var cluster in NearestStationSearch.Cluster(remainingForFar))
                {
                    if (ct.IsCancellationRequested)
                        return;

                    bool farComplete = await FetchClusterAreaAsync(cluster, NearestStationSearch.MaxDistanceNm, ct);
                    var now = DateTime.UtcNow;
                    var (byIcao, candidatePoints) = BuildActiveCandidatePool(now);

                    foreach (var target in cluster)
                    {
                        var match = NearestStationSearch.FindNearest(target, candidatePoints, NearestStationSearch.MaxDistanceNm);
                        if (match.HasValue)
                        {
                            var derivedMetar = CreateDerivedMetar(target, byIcao[match.Value.Station.Icao], match.Value.DistanceNm);
                            result[target.Icao] = derivedMetar;

                            if (farComplete && !idsFailed.Contains(target.Icao))
                            {
                                _cache[target.Icao] = (derivedMetar, now);
                                _noStationCache.TryRemove(target.Icao, out _);
                            }
                        }
                        else if (farComplete && !idsFailed.Contains(target.Icao))
                        {
                            _noStationCache[target.Icao] = now;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("[METAR] Resolução de estações próximas cancelada.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[METAR] Falha ao resolver estações próximas: {ex.Message}");
            }
        }

        private async Task<bool> FetchClusterAreaAsync(IReadOnlyCollection<GeoPoint> cluster, double radiusNm, CancellationToken ct)
        {
            var boxes = NearestStationSearch.BuildBoxes(cluster, radiusNm);
            bool allComplete = true;

            foreach (var box in boxes)
            {
                if (ct.IsCancellationRequested)
                    return false;

                string url = $"https://aviationweather.gov/api/data/metar?format=json&bbox={box.ToQuery()}";
                var (stations, complete) = await FetchFromNoaaAsync(url, ct);
                if (!complete)
                    allComplete = false;

                var now = DateTime.UtcNow;
                foreach (var station in stations)
                {
                    _cache[station.Icao] = (station, now);
                    _noStationCache.TryRemove(station.Icao, out _);
                }
            }

            return allComplete;
        }

        private (Dictionary<string, MetarInfo> ByIcao, List<GeoPoint> Points) BuildActiveCandidatePool(DateTime now)
        {
            var byIcao = new Dictionary<string, MetarInfo>(StringComparer.OrdinalIgnoreCase);
            var points = new List<GeoPoint>();

            foreach (var entry in _cache.Values)
            {
                if ((now - entry.FetchedAt) >= _cacheTtl)
                    continue;

                var info = entry.Info;
                if (info.IsNearestStation || string.IsNullOrWhiteSpace(info.Icao))
                    continue;

                if (!HasValidCoordinates(info.Latitude, info.Longitude))
                    continue;

                if (byIcao.TryAdd(info.Icao, info))
                    points.Add(new GeoPoint(info.Icao, info.Latitude, info.Longitude));
            }

            return (byIcao, points);
        }

        private static MetarInfo CreateDerivedMetar(GeoPoint target, MetarInfo station, double distanceNm)
        {
            if (string.Equals(station.Icao, target.Icao, StringComparison.OrdinalIgnoreCase))
                return station;

            return new MetarInfo
            {
                Icao = target.Icao,
                RawMetar = station.RawMetar,
                FlightCategory = station.FlightCategory,
                WindDir = station.WindDir,
                WindSpeedKt = station.WindSpeedKt,
                WindGustKt = station.WindGustKt,
                TempC = station.TempC,
                DewpointC = station.DewpointC,
                AltimeterHpa = station.AltimeterHpa,
                ReportTime = station.ReportTime,
                VisibilityStr = station.VisibilityStr,
                Latitude = target.Latitude,
                Longitude = target.Longitude,
                IsNearestStation = true,
                NearestStationIcao = station.Icao,
                DistanceToStationNm = distanceNm
            };
        }

        private static bool HasValidCoordinates(double lat, double lon)
        {
            return !double.IsNaN(lat)
                && !double.IsNaN(lon)
                && lat >= -90.0 && lat <= 90.0
                && lon >= -180.0 && lon <= 180.0
                && (Math.Abs(lat) > 0.01 || Math.Abs(lon) > 0.01);
        }
    }
}
