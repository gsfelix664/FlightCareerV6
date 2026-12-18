using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Career;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Xp;
using FlightCareer.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace FlightCareer.Application.Services
{
    public class MissionGenerator : IMissionGenerator
    {
        private readonly IAppDbContext _context;
        private readonly IHubDataService _hubService;
        private readonly IPlacesDataService _placesService;
        private readonly MissionTextCatalog _textCatalog;
        private readonly Random _random;
        private bool? _hasSimScenery;
        private DateTime? _currentReferenceTime;

        public double PayMultiplier { get; set; } = 1.0;
        public MissionPayTable PayTable { get; set; } = MissionPayTable.Shared;

        public MissionGenerator(
            IAppDbContext context,
            IHubDataService? hubService = null,
            Random? random = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null)
        {
            _context = context;
            _hubService = hubService ?? new HubDataService();
            _random = random ?? new Random();
            _placesService = placesService ?? new PlacesDataService();
            _textCatalog = textCatalog ?? MissionTextCatalog.Default;
        }

        public MissionGenerator(
            IAppDbContext context,
            IHubDataService? hubService,
            FlightCareer.Domain.Components.IRandomSource randomSource,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null)
            : this(context, hubService, new RandomAdapter(randomSource), placesService, textCatalog)
        {
        }

        private sealed class RandomAdapter : Random
        {
            private readonly FlightCareer.Domain.Components.IRandomSource _source;
            public RandomAdapter(FlightCareer.Domain.Components.IRandomSource source) => _source = source ?? throw new ArgumentNullException(nameof(source));
            public override double NextDouble() => _source.NextDouble();
            public override int Next() => (int)(_source.NextDouble() * int.MaxValue);
            public override int Next(int maxValue)
            {
                if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue));
                if (maxValue == 0) return 0;
                return (int)(_source.NextDouble() * maxValue);
            }
            public override int Next(int minValue, int maxValue)
            {
                if (minValue > maxValue) throw new ArgumentOutOfRangeException(nameof(minValue));
                if (minValue == maxValue) return minValue;
                long range = (long)maxValue - minValue;
                return (int)(minValue + (_source.NextDouble() * range));
            }
        }

        private async Task<bool> HasSimSceneryAsync()
        {
            if (!_hasSimScenery.HasValue)
            {
                _hasSimScenery = await _context.Airports.AnyAsync(a => a.IsInSimulator);
            }
            return _hasSimScenery.Value;
        }

        public async Task<IEnumerable<Mission>> GenerateMissionsAsync(Airport currentAirport, DateTime? referenceTime = null)
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            var now = referenceTime ?? DateTime.Now;
            _currentReferenceTime = now;
            // 1. Limpar missões expiradas (que não foram aceitas)
            var expired = await _context.Missions
                .Where(m => !m.IsAccepted && m.ExpirationTime < now)
                .ToListAsync();
            
            if (expired.Any())
            {
                _context.Missions.RemoveRange(expired);
                await _context.SaveChangesAsync();
            }

            // 1b. Com base sincronizada: remover do quadro missões que citam aeroporto fora do simulador
            // e bloquear geração se a própria origem saiu do simulador (sem consumir _random)
            if (await HasSimSceneryAsync())
            {
                var boardMissions = await _context.Missions
                    .Where(m => m.OriginICAO == currentAirport.ICAO && !m.IsAccepted)
                    .ToListAsync();

                var identsToCheck = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(currentAirport.ICAO))
                {
                    identsToCheck.Add(currentAirport.ICAO.Trim());
                }

                var airportsByMission = new List<(Mission Mission, IReadOnlyList<string> Airports)>(boardMissions.Count);
                foreach (var m in boardMissions)
                {
                    var mAirports = MissionAirports.ForBoard(m);
                    airportsByMission.Add((m, mAirports));
                    foreach (var icao in mAirports)
                    {
                        identsToCheck.Add(icao);
                    }
                }

                var missingIcaos = await SimAirportAvailability.FindMissingAsync(_context, identsToCheck);

                if (missingIcaos.Count > 0 && boardMissions.Count > 0)
                {
                    var toRemoveMissing = airportsByMission
                        .Where(x => x.Airports.Any(missingIcaos.Contains))
                        .Select(x => x.Mission)
                        .ToList();

                    if (toRemoveMissing.Count > 0)
                    {
                        _context.Missions.RemoveRange(toRemoveMissing);
                        await _context.SaveChangesAsync();
                    }
                }

                if (!string.IsNullOrWhiteSpace(currentAirport.ICAO) && missingIcaos.Contains(currentAirport.ICAO.Trim()))
                {
                    return new List<Mission>();
                }
            }

            // 2. Simular Tráfego Virtual (Outros pilotos aceitando missões)
            // Se as missões existentes forem muito antigas, removemos algumas aleatoriamente
            var currentMktMissions = await _context.Missions
                .Where(m => m.OriginICAO == currentAirport.ICAO && !m.IsAccepted)
                .OrderBy(m => m.DestinationICAO)
                .ThenBy(m => m.PayloadLbs)
                .ThenBy(m => m.RewardMoney)
                .ToListAsync();

            if (currentMktMissions.Any())
            {
                var oldestMission = currentMktMissions.OrderBy(m => m.Id).First(); // Usamos o Id/GUID como proxy de criação se não tivermos data de criação
                // Como não temos CreatedAt, vamos usar a ExpirationTime para estimar
                // Se o tempo para expirar de muitas missões for curto, significa que elas estão lá há tempo
                int toRemoveCount = 0;
                foreach(var m in currentMktMissions)
                {
                    // 10% de chance de uma missão sumir a cada "verificação" se ela já estiver na metade da vida
                    // Isso simula o fluxo do mercado
                    if (_random.NextDouble() < 0.05) toRemoveCount++; 
                }

                if (toRemoveCount > 0)
                {
                    var toRemove = currentMktMissions.OrderBy(x => _random.Next()).Take(toRemoveCount);
                    _context.Missions.RemoveRange(toRemove);
                    await _context.SaveChangesAsync();
                    
                    // Atualiza a lista local após a remoção
                    currentMktMissions = await _context.Missions
                        .Where(m => m.OriginICAO == currentAirport.ICAO && !m.IsAccepted)
                        .OrderBy(m => m.DestinationICAO)
                        .ThenBy(m => m.PayloadLbs)
                        .ThenBy(m => m.RewardMoney)
                        .ToListAsync();
                }
            }

            // 3. Verificar se precisamos repor o estoque
            if (currentAirport.Tier < 1 || currentAirport.Tier > 4)
                return currentMktMissions;

            // Cota do dia: média pelo porte do aeroporto, com variação por aeroporto e dia
            int targetCount = MissionBoardSize.ForDay(currentAirport.ICAO, currentAirport.Tier, now);

            if (currentMktMissions.Count < targetCount)
            {
                int needed = targetCount - currentMktMissions.Count;
                var originTags = MissionBoardCore.AugmentOriginTags(currentAirport, AirportProfileCatalog.Shared.TagsFor(currentAirport.ICAO), _placesService);

                // Calcular maior alcance entre missões elegíveis na origem
                double maxRangeNm = 500.0;
                foreach (var m in MissionCatalog.Shared.Missions.Values)
                {
                    if (m.Enabled && MissionWeighting.OriginWeight(m, currentAirport.Tier, originTags) > 0.0)
                    {
                        foreach (var p in m.Profiles)
                        {
                            if (p.RangeNm.Length > 1 && p.RangeNm[1] > maxRangeNm)
                            {
                                maxRangeNm = p.RangeNm[1];
                            }
                        }
                    }
                }

                double latDelta = maxRangeNm / 60.0;
                double minLat = currentAirport.Latitude - latDelta;
                double maxLat = currentAirport.Latitude + latDelta;
                double cosLat = Math.Max(0.01, Math.Cos(currentAirport.Latitude * Math.PI / 180.0));
                double lonDelta = maxRangeNm / (60.0 * cosLat);
                double minLon = currentAirport.Longitude - lonDelta;
                double maxLon = currentAirport.Longitude + lonDelta;

                var query = _context.Airports.AsQueryable();
                if (await HasSimSceneryAsync())
                {
                    query = query.Where(a => a.IsInSimulator);
                }
                if (minLat > -90.0) query = query.Where(a => a.Latitude >= minLat);
                if (maxLat < 90.0) query = query.Where(a => a.Latitude <= maxLat);
                if (lonDelta < 180.0)
                {
                    query = query.Where(a => a.Longitude >= minLon && a.Longitude <= maxLon);
                }

                var candidateAirports = await query.ToListAsync();
                candidateAirports = LimitCandidates(currentAirport, candidateAirports, _random);

                var candidateIcaos = candidateAirports.Select(a => a.ICAO).ToHashSet(StringComparer.OrdinalIgnoreCase);
                candidateIcaos.Add(currentAirport.ICAO);
                var candidateRunways = await _context.Runways
                    .Where(r => candidateIcaos.Contains(r.AirportIdent))
                    .ToListAsync();

                var runwaysByIcao = candidateRunways
                    .GroupBy(r => r.AirportIdent, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g => g.OrderByDescending(r => !RunwaySurface.IsUnpaved(r.Surface)).ThenByDescending(r => r.LengthFt).FirstOrDefault(),
                        StringComparer.OrdinalIgnoreCase);

                var originRunway = runwaysByIcao.GetValueOrDefault(currentAirport.ICAO);

                var candidates = candidateAirports
                    .Select(a => new AirportCandidate(a, runwaysByIcao.GetValueOrDefault(a.ICAO)))
                    .ToList();

                var pilotInfo = await _context.Pilots.AsNoTracking().OrderBy(p => p.Id).Select(p => new { p.CareerClockUtc, p.ExperiencePoints }).FirstOrDefaultAsync();
                var seasonDate = pilotInfo?.CareerClockUtc;
                int? pilotLevel = pilotInfo != null ? PilotLevel.ForXp(pilotInfo.ExperiencePoints) : null;

                var newMissions = MissionBoardCore.GenerateBoard(
                    currentAirport,
                    candidates,
                    originTags,
                    icao => AirportProfileCatalog.Shared.TagsFor(icao),
                    MissionCatalog.Shared,
                    _random,
                    now,
                    needed,
                    PayMultiplier,
                    PayTable,
                    _textCatalog,
                    _placesService,
                    originRunway,
                    seasonDate: seasonDate,
                    pilotLevel: pilotLevel);

                if (newMissions.Count > 0)
                {
                    await _context.Missions.AddRangeAsync(newMissions);
                    await _context.SaveChangesAsync();
                }

                // Retorna a união das existentes com as novas
                return await _context.Missions
                    .Where(m => m.OriginICAO == currentAirport.ICAO && !m.IsAccepted)
                    .ToListAsync();
            }

            return currentMktMissions;
        }

        /// <summary>Raio em que todos os candidatos são mantidos (missões curtas e regionais).</summary>
        public const double NearCandidateRadiusNm = 600.0;
        /// <summary>Máximo de candidatos carregados do banco por quadro.</summary>
        public const int MaxCandidates = 3000;

        /// <summary>
        /// Limita os candidatos sem prejudicar as missões curtas: mantém todos os aeroportos até
        /// <see cref="NearCandidateRadiusNm"/> (amostra aleatória só se passarem de 5/6 do limite) e completa
        /// com uma amostra aleatória dos distantes (longo curso). Ordena por ICAO antes de sortear para que a
        /// mesma semente dê o mesmo resultado independentemente da ordem do banco.
        /// </summary>
        public static List<Airport> LimitCandidates(Airport origin, List<Airport> airports, Random random)
        {
            if (airports.Count <= MaxCandidates) return airports;

            var ordered = airports.OrderBy(a => a.ICAO, StringComparer.Ordinal).ToList();
            var near = new List<Airport>();
            var far = new List<Airport>();
            foreach (var a in ordered)
            {
                double d = CalculateDistance(origin.Latitude, origin.Longitude, a.Latitude, a.Longitude);
                (d <= NearCandidateRadiusNm ? near : far).Add(a);
            }

            int nearQuota = Math.Min(near.Count, MaxCandidates * 5 / 6);
            var result = near.Count > nearQuota
                ? near.OrderBy(_ => random.Next()).Take(nearQuota).ToList()
                : near;
            // Distantes tier 1-2 entram sempre: são quase os únicos destinos dos tipos de longo alcance e,
            // sorteados entre dezenas de milhares de tier 3-4, cada um aparecia em ~4% dos quadros (2026-12-01).
            // A lista pode passar de MaxCandidates pela quantidade desses aeroportos (~3 mil numa caixa continental).
            var farMajor = far.Where(a => a.Tier is 1 or 2).ToList();
            var farMinor = far.Where(a => a.Tier is not (1 or 2)).ToList();
            result.AddRange(farMajor);
            int farQuota = MaxCandidates - result.Count;
            if (farQuota > 0 && farMinor.Count > 0)
            {
                result.AddRange(farMinor.Count > farQuota ? farMinor.OrderBy(_ => random.Next()).Take(farQuota) : farMinor);
            }
            return result;
        }

        public static Mission CreateMissionObjectSync(
            Airport origin, 
            Airport dest, 
            double dist, 
            MissionDefinition sub, 
            int paxCount, 
            double luggageWeightLbs, 
            double cargoWeight, 
            Random random, 
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            int requiredTouchAndGoes = 0,
            string? overflyWaypoints = null,
            string? titleOverride = null,
            string? descriptionOverride = null,
            Runway? destRunway = null,
            string? contractData = null,
            MissionTextCatalog? textCatalog = null,
            IReadOnlySet<string>? originTags = null,
            IReadOnlySet<string>? destTags = null,
            CargoKindCatalog? cargoCatalog = null,
            bool realRoute = false)
        {
            double totalPayload = (paxCount * 170) + luggageWeightLbs + cargoWeight;

            // Determinar a Fase Regulatória Requerida da Missão (Fases 1 a 7 conforme catálogo e subtipo)
            var requiredPhase = CareerPhaseCatalog.Instance.ResolvePhase(sub.Id, fallback: CareerPhase.Phase1_FlightSchool);
            string categoryType = requiredPhase.GetDisplayName();
            bool? isDifficult = destRunway != null ? IsDifficultRunway(destRunway) : null;

            string title = titleOverride ?? sub.Name;
            string desc = descriptionOverride ?? sub.Description;

            var pick = (cargoCatalog ?? CargoKindCatalog.Default).Pick(
                sub.Id,
                originTags,
                destTags,
                CargoKindCatalog.StableSeed(
                    origin.ICAO,
                    dest.ICAO,
                    sub.Id,
                    Math.Round(cargoWeight, 0).ToString(CultureInfo.InvariantCulture),
                    referenceTime.ToString("O", CultureInfo.InvariantCulture)
                )
            );

            if (titleOverride == null && descriptionOverride == null)
            {
                string cargoNote = "";
                if (pick?.Dg != null)
                {
                    cargoNote = pick.Dg.CargoAircraftOnly
                        ? $"Carga perigosa classe {pick.Dg.Code} ({pick.Dg.Label}): somente aeronave cargueira, sem passageiros a bordo."
                        : $"Carga perigosa classe {pick.Dg.Code} ({pick.Dg.Label}): documentação e embalagem conforme a norma.";
                }

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = dest.ICAO,
                    ["pax"] = paxCount.ToString(),
                    ["cargo_lbs"] = Math.Round(cargoWeight, 0).ToString(),
                    ["distance_nm"] = Math.Round(dist, 0).ToString(),
                    ["deadline"] = referenceTime.AddHours((random ?? new Random()).Next(sub.MinExpHours, sub.MaxExpHours + 1)).ToString("dd/MM HH:mm"),
                    ["cargo"] = pick?.Name ?? "carga geral",
                    ["cargo_note"] = cargoNote,
                    ["safra"] = AgroSeason.Note(originTags),
                    ["route_note"] = realRoute ? " Rota regular com demanda consolidada." : ""
                };
                var rendered = (textCatalog ?? MissionTextCatalog.Default).Render(sub.Id, random, values, sub.Name, sub.Description);
                title = rendered.Title;
                desc = rendered.Description;
            }

            return new Mission
            {
                Id = Guid.NewGuid(),
                SubId = sub.Id,
                Title = title,
                Description = desc,
                OriginICAO = origin.ICAO,
                DestinationICAO = dest.ICAO,
                OriginMsfsIdent = origin.MsfsIdent ?? origin.ICAO,
                DestinationMsfsIdent = dest.MsfsIdent ?? dest.ICAO,
                DistanceNM = Math.Round(dist, 0),
                PassengerCount = paxCount,
                LuggageWeightLbs = Math.Round(luggageWeightLbs, 0),
                CargoWeightLbs = Math.Round(cargoWeight, 0),
                PayloadLbs = Math.Round(totalPayload, 0),
                Urgency = sub.Urgency,
                RewardMoney = CalculateReward(dist, totalPayload, sub.Urgency, sub.Id, paxCount, origin.Tier, dest.Tier, random, payMultiplier, payTable, isDifficult),
                ExperienceGain = (int)(dist * 0.5 * sub.Urgency),
                ExpirationTime = referenceTime.AddHours((random ?? new Random()).Next(sub.MinExpHours, sub.MaxExpHours + 1)),
                RequiredPhase = requiredPhase,
                RequiredCategory = (PilotCategory)(int)requiredPhase,
                RequiredTier = (CompanyTier)(int)requiredPhase,
                MissionCategoryType = categoryType,
                RequiredTouchAndGoes = requiredTouchAndGoes,
                OverflyWaypoints = overflyWaypoints,
                ContractData = contractData,
                CargoKind = pick?.KindId,
                CargoName = pick?.Name
            };
        }

        public static int ResolveReferenceElevationFt(
            double lat,
            double lon,
            Airport origin,
            IEnumerable<Airport>? airports)
        {
            double bestDist = double.MaxValue;
            int? bestElev = null;

            if (origin != null && origin.ElevationFt != 0)
            {
                bestDist = CalculateDistance(lat, lon, origin.Latitude, origin.Longitude);
                bestElev = origin.ElevationFt;
            }

            if (airports != null)
            {
                foreach (var a in airports)
                {
                    if (a == null || a.ElevationFt == 0) continue;
                    double dist = CalculateDistance(lat, lon, a.Latitude, a.Longitude);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestElev = a.ElevationFt;
                    }
                }
            }

            int chosenElev = bestElev ?? origin?.ElevationFt ?? 0;
            return (int)Math.Ceiling(chosenElev / 100.0) * 100;
        }

        public static int ResolveMaxReferenceElevationFt(
            IEnumerable<(double Lat, double Lon)>? points,
            double fallbackLat,
            double fallbackLon,
            Airport origin,
            IEnumerable<Airport>? airports)
        {
            int? maxRef = null;
            if (points != null)
            {
                foreach (var (lat, lon) in points)
                {
                    int refElev = ResolveReferenceElevationFt(lat, lon, origin, airports);
                    if (!maxRef.HasValue || refElev > maxRef.Value)
                    {
                        maxRef = refElev;
                    }
                }
            }

            return maxRef ?? ResolveReferenceElevationFt(fallbackLat, fallbackLon, origin, airports);
        }

        public static bool TryResolveRealAreaBand(TrainingAreaInfo area, int refElevFt, out int minAgl, out int maxAgl)
        {
            int pisoAgl = string.Equals(area.FloorRef, "SFC", StringComparison.OrdinalIgnoreCase)
                ? area.FloorFt
                : area.FloorFt - refElevFt;

            int tetoAgl = string.Equals(area.CeilRef, "SFC", StringComparison.OrdinalIgnoreCase)
                ? area.CeilFt
                : area.CeilFt - refElevFt;

            int baseAgl = (int)Math.Ceiling(Math.Max(pisoAgl, 1500) / 500.0) * 500;
            int topAgl = (int)Math.Floor(Math.Min(tetoAgl, baseAgl + 1500) / 500.0) * 500;

            if (topAgl - baseAgl >= 1000)
            {
                minAgl = baseAgl;
                maxAgl = topAgl;
                return true;
            }

            minAgl = 0;
            maxAgl = 0;
            return false;
        }

        private static readonly System.Globalization.CultureInfo s_altitudeCulture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Faixa de altitude do texto do contrato em ft MSL, sempre no formato pt-BR (independe da cultura do Windows).</summary>
        private static string FormatAltitudeBand(int refElevFt, int minAgl, int maxAgl) =>
            string.Format(s_altitudeCulture, "{0:N0} a {1:N0} ft MSL", refElevFt + minAgl, refElevFt + maxAgl);

        private static string FormatAltitudeFt(int altitudeFt) =>
            altitudeFt.ToString("N0", s_altitudeCulture);

        public static double CalculateInitialBearing(double lat1, double lon1, double lat2, double lon2)
        {
            double lat1Rad = lat1 * Math.PI / 180.0;
            double lat2Rad = lat2 * Math.PI / 180.0;
            double dLonRad = (lon2 - lon1) * Math.PI / 180.0;

            double y = Math.Sin(dLonRad) * Math.Cos(lat2Rad);
            double x = Math.Cos(lat1Rad) * Math.Sin(lat2Rad) - Math.Sin(lat1Rad) * Math.Cos(lat2Rad) * Math.Cos(dLonRad);
            double bearingRad = Math.Atan2(y, x);
            return (bearingRad * 180.0 / Math.PI + 360.0) % 360.0;
        }

        private static (double MinNm, double MaxNm) ResolveSyntheticAreaRangeNm(MissionProfileDefinition? profile, MissionDefinition? sub)
        {
            int[]? areaNm = profile != null
                ? profile.AreaNm
                : sub?.Profiles?.FirstOrDefault(p => p.AreaNm is { Length: >= 2 })?.AreaNm;

            if (areaNm is { Length: >= 2 } && areaNm[0] >= 0 && areaNm[1] >= areaNm[0])
            {
                return (areaNm[0], areaNm[1]);
            }

            return (5.0, 15.0);
        }

        private static bool TryResolveVisualRefConfig(
            MissionProfileDefinition? profile,
            MissionDefinition? sub,
            out double minNm,
            out double maxNm,
            out IReadOnlySet<string> kinds)
        {
            var effective = profile ?? sub?.Profiles?.FirstOrDefault(p => p.AreaNm is { Length: >= 2 });
            if (effective?.AreaNm is { Length: >= 2 } areaNm
                && areaNm[0] >= 0
                && areaNm[1] >= areaNm[0]
                && effective.AreaRefKinds is { Count: > 0 } refKinds)
            {
                minNm = areaNm[0];
                maxNm = areaNm[1];
                kinds = new HashSet<string>(refKinds, StringComparer.OrdinalIgnoreCase);
                return true;
            }

            minNm = 0.0;
            maxNm = 0.0;
            kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return false;
        }

        public static bool TryPickVisualReferenceArea(
            Airport origin,
            double minNm,
            double maxNm,
            IReadOnlySet<string> kinds,
            IPlacesDataService places,
            IReadOnlyList<Airport>? nearbyTierAirports,
            Random random,
            out TouristPoiInfo poi)
        {
            poi = default!;
            if (origin == null || places == null || kinds == null || kinds.Count == 0 || random == null)
                return false;

            var rawPois = places.FindPois(origin.Latitude, origin.Longitude, minNm, maxNm, kinds);
            if (rawPois == null || rawPois.Count == 0)
                return false;

            var bestByName = new Dictionary<string, TouristPoiInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawPois.Count; i++)
            {
                var cand = rawPois[i];
                if (string.IsNullOrWhiteSpace(cand.Name))
                    continue;

                if (nearbyTierAirports != null && nearbyTierAirports.Count > 0)
                {
                    bool tooClose = false;
                    for (int j = 0; j < nearbyTierAirports.Count; j++)
                    {
                        var a = nearbyTierAirports[j];
                        if (CalculateDistance(cand.Lat, cand.Lon, a.Latitude, a.Longitude) < 5.0)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose)
                        continue;
                }

                string key = cand.Name.Trim();
                if (!bestByName.TryGetValue(key, out var existing) || cand.Popularity > existing.Popularity)
                {
                    bestByName[key] = cand;
                }
            }

            if (bestByName.Count == 0)
                return false;

            var candidates = new List<TouristPoiInfo>(bestByName.Values);
            double totalWeight = 0.0;
            for (int i = 0; i < candidates.Count; i++)
            {
                totalWeight += Math.Max(1.0, 1.0 + candidates[i].Popularity);
            }

            double roll = random.NextDouble() * totalWeight;
            double running = 0.0;
            for (int i = 0; i < candidates.Count; i++)
            {
                running += Math.Max(1.0, 1.0 + candidates[i].Popularity);
                if (roll <= running)
                {
                    poi = candidates[i];
                    return true;
                }
            }

            poi = candidates[^1];
            return true;
        }

        public static Mission CreateLocalInstructionMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<Airport>? nearbyTierAirports = null,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            IPlacesDataService? placesService = null,
            IReadOnlyList<Airport>? referenceAirports = null,
            MissionProfileDefinition? profile = null)
        {
            if (placesService != null)
            {
                var candidateAreas = placesService.FindTrainingAreas(origin.Latitude, origin.Longitude);
                var validAreas = new List<(TrainingAreaInfo Area, int MinAgl, int MaxAgl, int RefElevFt)>();
                for (int i = 0; i < candidateAreas.Count; i++)
                {
                    var cand = candidateAreas[i];
                    int refElev = ResolveReferenceElevationFt(cand.Lat, cand.Lon, origin, referenceAirports);
                    if (TryResolveRealAreaBand(cand, refElev, out int min, out int max))
                    {
                        validAreas.Add((cand, min, max, refElev));
                    }
                }

                if (validAreas.Count > 0)
                {
                    var (area, minAgl, maxAgl, refElevFt) = validAreas[random.Next(validAreas.Count)];
                    double realDistToArea = CalculateDistance(origin.Latitude, origin.Longitude, area.Lat, area.Lon);
                    double headingDeg = CalculateInitialBearing(origin.Latitude, origin.Longitude, area.Lat, area.Lon);
                    string realDir = GetCardinalDirection(headingDeg);
                    double radius = Math.Clamp(area.RadiusNm, 3.0, 6.0);
                    string realAltBand = FormatAltitudeBand(refElevFt, minAgl, maxAgl);
                    string realAreaIdent = $"Área {area.Id} {area.Name}";
                    string realOverflyWp = OverflyWaypointCodec.FormatCoordinatePoint(realAreaIdent, area.Lat, area.Lon, radius, maxAgl, minAgl, refElevFt);

                    int realTgl = random.Next(1, 3);
                    double realTotalDist = Math.Round((2.0 * realDistToArea) + 10.0, 0);
                    string realManeuvers = PickManeuvers(random);

                    var realValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["origin"] = origin.ICAO,
                        ["dest"] = origin.ICAO,
                        ["area_dir"] = $"{realDir} ({area.Name})",
                        ["area_nm"] = realDistToArea.ToString("F0"),
                        ["alt_band"] = realAltBand,
                        ["maneuvers"] = realManeuvers,
                        ["tgl"] = realTgl.ToString(),
                        ["distance_nm"] = realTotalDist.ToString("F0")
                    };

                    string realFallbackTitle = $"Instrução Local: Setor {realDir} ({realTgl} TGL)";
                    string realFallbackDesc = $"Voo de instrução no setor {realDir} a {realDistToArea:F0} NM ({realAltBand}). Pratique {realManeuvers}. Retorne para {realTgl} TGL(s) e pouso completo em {origin.ICAO}.";

                    var realCatalog = textCatalog ?? MissionTextCatalog.Default;
                    var realRendered = realCatalog.Render(sub.Id, random, realValues, realFallbackTitle, realFallbackDesc);

                    return CreateMissionObjectSync(
                        origin, origin, realTotalDist, sub, 1, 0, 0,
                        random, referenceTime, payMultiplier, payTable,
                        requiredTouchAndGoes: realTgl,
                        overflyWaypoints: realOverflyWp,
                        titleOverride: realRendered.Title,
                        descriptionOverride: realRendered.Description);
                }
            }

            var (minAreaNm, maxAreaNm) = ResolveSyntheticAreaRangeNm(profile, sub);
            double bestDistToTier = -1.0;
            double areaLat = origin.Latitude;
            double areaLon = origin.Longitude;
            double distToArea = (minAreaNm + maxAreaNm) / 2.0;
            string dir = "N";
            string areaDir = dir;
            string areaIdent = $"Área de instrução {dir}";

            if (placesService != null
                && TryResolveVisualRefConfig(profile, sub, out double refMinNm, out double refMaxNm, out var refKinds)
                && TryPickVisualReferenceArea(origin, refMinNm, refMaxNm, refKinds, placesService, nearbyTierAirports, random, out var visualPoi))
            {
                areaLat = visualPoi.Lat;
                areaLon = visualPoi.Lon;
                distToArea = CalculateDistance(origin.Latitude, origin.Longitude, visualPoi.Lat, visualPoi.Lon);
                double headingDeg = CalculateInitialBearing(origin.Latitude, origin.Longitude, visualPoi.Lat, visualPoi.Lon);
                dir = GetCardinalDirection(headingDeg);
                areaDir = $"{dir} ({visualPoi.Name})";
                areaIdent = $"Área {visualPoi.Name}";
            }
            else
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    double headingDeg = random.NextDouble() * 360.0;
                    double d = minAreaNm + (random.NextDouble() * (maxAreaNm - minAreaNm));
                    double azRad = headingDeg * Math.PI / 180.0;
                    double cLat = origin.Latitude + ((d / 60.0) * Math.Cos(azRad));
                    double cosLat = Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0));
                    double cLon = origin.Longitude + ((d / (60.0 * cosLat)) * Math.Sin(azRad));

                    double minDist = double.MaxValue;
                    if (nearbyTierAirports != null && nearbyTierAirports.Count > 0)
                    {
                        for (int j = 0; j < nearbyTierAirports.Count; j++)
                        {
                            var a = nearbyTierAirports[j];
                            double distToA = CalculateDistance(cLat, cLon, a.Latitude, a.Longitude);
                            if (distToA < minDist) minDist = distToA;
                        }
                    }
                    else
                    {
                        minDist = 100.0;
                    }

                    if (minDist >= 5.0 || minDist > bestDistToTier)
                    {
                        bestDistToTier = minDist;
                        areaLat = cLat;
                        areaLon = cLon;
                        distToArea = d;
                        dir = GetCardinalDirection(headingDeg);
                        if (minDist >= 5.0) break;
                    }
                }

                areaDir = dir;
                areaIdent = $"Área de instrução {dir}";
            }

            // Área sintética: 1.500–3.500 ft AGL, como as áreas reais de instrução (decisão do usuário, 2026-12-06)
            int altBase = 1500 + (random.Next(0, 3) * 500);
            int altTop = Math.Min(3500, altBase + 1000 + (random.Next(0, 2) * 500));
            int synthRefElevFt = ResolveReferenceElevationFt(areaLat, areaLon, origin, referenceAirports);
            string altBand = FormatAltitudeBand(synthRefElevFt, altBase, altTop);

            string overflyWp = OverflyWaypointCodec.FormatCoordinatePoint(areaIdent, areaLat, areaLon, 3.0, altTop, altBase, synthRefElevFt);

            int tgl = random.Next(1, 3);
            double totalDist = Math.Round((2.0 * distToArea) + 10.0, 0);
            string maneuvers = PickManeuvers(random);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["area_dir"] = areaDir,
                ["area_nm"] = distToArea.ToString("F0"),
                ["alt_band"] = altBand,
                ["maneuvers"] = maneuvers,
                ["tgl"] = tgl.ToString(),
                ["distance_nm"] = totalDist.ToString("F0")
            };

            string fallbackTitle = $"Instrução Local: Setor {areaDir} ({tgl} TGL)";
            string fallbackDesc = $"Voo de instrução no setor {areaDir} a {distToArea:F0} NM ({altBand}). Pratique {maneuvers}. Retorne para {tgl} TGL(s) e pouso completo em {origin.ICAO}.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, totalDist, sub, 1, 0, 0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: tgl,
                overflyWaypoints: overflyWp,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description);
        }

        public static Mission CreateCheckrideMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<Airport>? nearbyTierAirports = null,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            IPlacesDataService? placesService = null,
            IReadOnlyList<Airport>? referenceAirports = null,
            MissionProfileDefinition? profile = null)
        {
            if (placesService != null)
            {
                var candidateAreas = placesService.FindTrainingAreas(origin.Latitude, origin.Longitude);
                var validAreas = new List<(TrainingAreaInfo Area, int MinAgl, int MaxAgl, int RefElevFt)>();
                for (int i = 0; i < candidateAreas.Count; i++)
                {
                    var cand = candidateAreas[i];
                    int refElev = ResolveReferenceElevationFt(cand.Lat, cand.Lon, origin, referenceAirports);
                    if (TryResolveRealAreaBand(cand, refElev, out int min, out int max))
                    {
                        validAreas.Add((cand, min, max, refElev));
                    }
                }

                if (validAreas.Count > 0)
                {
                    var (area, minAgl, maxAgl, refElevFt) = validAreas[random.Next(validAreas.Count)];
                    double realDistToArea = CalculateDistance(origin.Latitude, origin.Longitude, area.Lat, area.Lon);
                    double headingDeg = CalculateInitialBearing(origin.Latitude, origin.Longitude, area.Lat, area.Lon);
                    string realDir = GetCardinalDirection(headingDeg);
                    double radius = Math.Clamp(area.RadiusNm, 3.0, 6.0);
                    string realAltBand = FormatAltitudeBand(refElevFt, minAgl, maxAgl);
                    string realAreaIdent = $"Área {area.Id} {area.Name}";
                    string realOverflyWp = OverflyWaypointCodec.FormatCoordinatePoint(realAreaIdent, area.Lat, area.Lon, radius, maxAgl, minAgl, refElevFt);

                    int realTgl = 2;
                    double realTotalDist = Math.Round((2.0 * realDistToArea) + 10.0, 0);

                    var realValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["origin"] = origin.ICAO,
                        ["dest"] = origin.ICAO,
                        ["pax"] = "1",
                        ["area_dir"] = $"{realDir} ({area.Name})",
                        ["area_nm"] = realDistToArea.ToString("F0"),
                        ["alt_band"] = realAltBand,
                        ["tgl"] = "2",
                        ["distance_nm"] = realTotalDist.ToString("F0")
                    };

                    string realFallbackTitle = $"Voo de Cheque Prático (2 TGL)";
                    string realFallbackDesc = $"Avaliação prática de voo com examinador a bordo em {origin.ICAO}. Área no setor {realDir} ({area.Name}) a {realDistToArea:F0} NM ({realAltBand}). Pane simulada (falha de motor simulada pelo examinador, pouso de precisão) e 2 TGLs com pouso completo na origem.";

                    var realCatalog = textCatalog ?? MissionTextCatalog.Default;
                    var realRendered = realCatalog.Render(sub.Id, random, realValues, realFallbackTitle, realFallbackDesc);

                    return CreateMissionObjectSync(
                        origin, origin, realTotalDist, sub, 1, 0, 0,
                        random, referenceTime, payMultiplier, payTable,
                        requiredTouchAndGoes: realTgl,
                        overflyWaypoints: realOverflyWp,
                        titleOverride: realRendered.Title,
                        descriptionOverride: realRendered.Description);
                }
            }

            var (minCheckAreaNm, maxCheckAreaNm) = ResolveSyntheticAreaRangeNm(profile, sub);
            double bestDistToTier = -1.0;
            double areaLat = origin.Latitude;
            double areaLon = origin.Longitude;
            double distToArea = (minCheckAreaNm + maxCheckAreaNm) / 2.0;
            string dir = "N";
            string areaDir = dir;
            string areaIdent = $"Área de instrução {dir}";

            if (placesService != null
                && TryResolveVisualRefConfig(profile, sub, out double refMinNm, out double refMaxNm, out var refKinds)
                && TryPickVisualReferenceArea(origin, refMinNm, refMaxNm, refKinds, placesService, nearbyTierAirports, random, out var visualPoi))
            {
                areaLat = visualPoi.Lat;
                areaLon = visualPoi.Lon;
                distToArea = CalculateDistance(origin.Latitude, origin.Longitude, visualPoi.Lat, visualPoi.Lon);
                double headingDeg = CalculateInitialBearing(origin.Latitude, origin.Longitude, visualPoi.Lat, visualPoi.Lon);
                dir = GetCardinalDirection(headingDeg);
                areaDir = $"{dir} ({visualPoi.Name})";
                areaIdent = $"Área {visualPoi.Name}";
            }
            else
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    double headingDeg = random.NextDouble() * 360.0;
                    double d = minCheckAreaNm + (random.NextDouble() * (maxCheckAreaNm - minCheckAreaNm));
                    double azRad = headingDeg * Math.PI / 180.0;
                    double cLat = origin.Latitude + ((d / 60.0) * Math.Cos(azRad));
                    double cosLat = Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0));
                    double cLon = origin.Longitude + ((d / (60.0 * cosLat)) * Math.Sin(azRad));

                    double minDist = double.MaxValue;
                    if (nearbyTierAirports != null && nearbyTierAirports.Count > 0)
                    {
                        for (int j = 0; j < nearbyTierAirports.Count; j++)
                        {
                            var a = nearbyTierAirports[j];
                            double distToA = CalculateDistance(cLat, cLon, a.Latitude, a.Longitude);
                            if (distToA < minDist) minDist = distToA;
                        }
                    }
                    else
                    {
                        minDist = 100.0;
                    }

                    if (minDist >= 5.0 || minDist > bestDistToTier)
                    {
                        bestDistToTier = minDist;
                        areaLat = cLat;
                        areaLon = cLon;
                        distToArea = d;
                        dir = GetCardinalDirection(headingDeg);
                        if (minDist >= 5.0) break;
                    }
                }

                areaDir = dir;
                areaIdent = $"Área de instrução {dir}";
            }

            // Área sintética: 1.500–3.500 ft AGL, como as áreas reais de instrução (decisão do usuário, 2026-12-06)
            int altBase = 1500 + (random.Next(0, 3) * 500);
            int altTop = Math.Min(3500, altBase + 1000 + (random.Next(0, 2) * 500));
            int synthRefElevFt = ResolveReferenceElevationFt(areaLat, areaLon, origin, referenceAirports);
            string altBand = FormatAltitudeBand(synthRefElevFt, altBase, altTop);

            string overflyWp = OverflyWaypointCodec.FormatCoordinatePoint(areaIdent, areaLat, areaLon, 3.0, altTop, altBase, synthRefElevFt);

            int tgl = 2;
            double totalDist = Math.Round((2.0 * distToArea) + 10.0, 0);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["pax"] = "1",
                ["area_dir"] = areaDir,
                ["area_nm"] = distToArea.ToString("F0"),
                ["alt_band"] = altBand,
                ["tgl"] = "2",
                ["distance_nm"] = totalDist.ToString("F0")
            };

            string fallbackTitle = $"Voo de Cheque Prático (2 TGL)";
            string fallbackDesc = $"Avaliação prática de voo com examinador a bordo em {origin.ICAO}. Área no setor {areaDir} a {distToArea:F0} NM ({altBand}). Pane simulada (falha de motor simulada pelo examinador, pouso de precisão) e 2 TGLs com pouso completo na origem.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, totalDist, sub, 1, 0, 0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: tgl,
                overflyWaypoints: overflyWp,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description);
        }

        public static Mission? CreateScenicTourMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            IReadOnlyList<Airport>? referenceAirports = null)
        {
            var places = placesService ?? new PlacesDataService();
            var scenicAerodrome = places.GetScenicAerodrome(origin.ICAO);

            if (scenicAerodrome != null && scenicAerodrome.Points.Count >= 2)
            {
                int targetCount = Math.Min(scenicAerodrome.Points.Count, random.Next(2, 5));
                var picked = new List<ScenicPoint>();

                for (int setAttempt = 0; setAttempt < 10 && picked.Count < 2; setAttempt++)
                {
                    var pool = new List<ScenicPoint>(scenicAerodrome.Points);
                    picked.Clear();
                    int attempts = 0;
                    while (picked.Count < targetCount && pool.Count > 0 && attempts < 30)
                    {
                        attempts++;
                        int idx = random.Next(pool.Count);
                        var candidate = pool[idx];
                        pool.RemoveAt(idx);

                        bool tooClose = false;
                        for (int j = 0; j < picked.Count; j++)
                        {
                            double d = CalculateDistance(candidate.Lat, candidate.Lon, picked[j].Lat, picked[j].Lon);
                            if (d < 2.0)
                            {
                                tooClose = true;
                                break;
                            }
                        }

                        if (!tooClose)
                        {
                            picked.Add(candidate);
                        }
                    }
                }

                if (picked.Count < 2 && scenicAerodrome.Points.Count >= 2)
                {
                    // Fallback de maior separação se a malha de pontos for densa (< 2 NM entre pares sorteados)
                    ScenicPoint bestA = scenicAerodrome.Points[0];
                    ScenicPoint bestB = scenicAerodrome.Points[1];
                    double maxD = 0;
                    for (int i = 0; i < scenicAerodrome.Points.Count; i++)
                    {
                        for (int j = i + 1; j < scenicAerodrome.Points.Count; j++)
                        {
                            double d = CalculateDistance(scenicAerodrome.Points[i].Lat, scenicAerodrome.Points[i].Lon,
                                                         scenicAerodrome.Points[j].Lat, scenicAerodrome.Points[j].Lon);
                            if (d > maxD)
                            {
                                maxD = d;
                                bestA = scenicAerodrome.Points[i];
                                bestB = scenicAerodrome.Points[j];
                            }
                        }
                    }
                    picked = new List<ScenicPoint> { bestA, bestB };
                }

                if (picked.Count < 2) return null;

                picked = picked.OrderBy(p => Math.Atan2(p.Lat - origin.Latitude, p.Lon - origin.Longitude)).ToList();

                double totalTourDist = CalculateDistance(origin.Latitude, origin.Longitude, picked[0].Lat, picked[0].Lon);
                for (int i = 0; i < picked.Count - 1; i++)
                {
                    totalTourDist += CalculateDistance(picked[i].Lat, picked[i].Lon, picked[i + 1].Lat, picked[i + 1].Lon);
                }
                totalTourDist += CalculateDistance(picked[^1].Lat, picked[^1].Lon, origin.Latitude, origin.Longitude);
                totalTourDist = Math.Round(totalTourDist, 0);

                var wpItems = picked.Select(p =>
                {
                    int refElevFt = ResolveReferenceElevationFt(p.Lat, p.Lon, origin, referenceAirports);
                    return OverflyWaypointCodec.FormatCoordinatePoint(p.Name, p.Lat, p.Lon, 1.5, 3000, null, refElevFt);
                });
                string wpString = string.Join(";", wpItems);

                var poiNames = picked.Select(p => p.Name).ToList();
                string poiListStr = poiNames.Count == 2
                    ? $"{poiNames[0]} e {poiNames[1]}"
                    : $"{string.Join(", ", poiNames.Take(poiNames.Count - 1))} e {poiNames[^1]}";

                int tourPax = random.Next(1, 4);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["poi_list"] = poiListStr,
                    ["pax"] = tourPax.ToString(),
                    ["distance_nm"] = totalTourDist.ToString("F0"),
                    ["scenic_name"] = scenicAerodrome.Name,
                    ["scenic_note"] = scenicAerodrome.Note
                };

                string fallbackTitle = $"{scenicAerodrome.Name} ({string.Join(" • ", picked.Select(p => p.Name))})";
                string fallbackDesc = $"{scenicAerodrome.Note} Voo panorâmico sobrevoando {poiListStr}. Retorno para pouso em {origin.ICAO} (sobrevoo a ≤ 1,5 NM e no máximo 3.000 ft acima do aeródromo mais próximo de cada ponto).";

                // Variantes com {scenic_name}/{scenic_note} só nos aeródromos turísticos (em outros o título ficaria cortado).
                var catalog = textCatalog ?? MissionTextCatalog.Default;
                var rendered = catalog.Render("voo_panoramico-turistico", random, values, fallbackTitle, fallbackDesc);

                return CreateMissionObjectSync(
                    origin, origin, totalTourDist, sub, tourPax, Math.Min(tourPax * 15.0, 30.0), 0,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: wpString,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description);
            }

            var pois = places.FindPois(origin.Latitude, origin.Longitude, 5.0, 30.0);
            if (pois.Count < 2)
            {
                pois = places.FindPois(origin.Latitude, origin.Longitude, 5.0, 45.0);
            }

            if (pois.Count < 2) return null;

            int targetPoiCount = Math.Min(pois.Count, random.Next(2, 4));
            var poolLegacy = new List<TouristPoiInfo>(pois);
            var pickedLegacy = new List<TouristPoiInfo>();

            int attemptsLegacy = 0;
            while (pickedLegacy.Count < targetPoiCount && poolLegacy.Count > 0 && attemptsLegacy < 30)
            {
                attemptsLegacy++;
                var candidate = PickWeightedPoi(poolLegacy, random);
                if (candidate == null) break;
                poolLegacy.Remove(candidate);

                bool tooClose = false;
                for (int j = 0; j < pickedLegacy.Count; j++)
                {
                    double d = CalculateDistance(candidate.Lat, candidate.Lon, pickedLegacy[j].Lat, pickedLegacy[j].Lon);
                    if (d < 3.0)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (!tooClose)
                {
                    pickedLegacy.Add(candidate);
                }
            }

            if (pickedLegacy.Count < 2) return null;

            pickedLegacy = pickedLegacy.OrderBy(p => Math.Atan2(p.Lat - origin.Latitude, p.Lon - origin.Longitude)).ToList();

            double totalTourDistLegacy = CalculateDistance(origin.Latitude, origin.Longitude, pickedLegacy[0].Lat, pickedLegacy[0].Lon);
            for (int i = 0; i < pickedLegacy.Count - 1; i++)
            {
                totalTourDistLegacy += CalculateDistance(pickedLegacy[i].Lat, pickedLegacy[i].Lon, pickedLegacy[i + 1].Lat, pickedLegacy[i + 1].Lon);
            }
            totalTourDistLegacy += CalculateDistance(pickedLegacy[^1].Lat, pickedLegacy[^1].Lon, origin.Latitude, origin.Longitude);
            totalTourDistLegacy = Math.Round(totalTourDistLegacy, 0);

            var wpItemsLegacy = pickedLegacy.Select(p =>
            {
                int refElevFt = ResolveReferenceElevationFt(p.Lat, p.Lon, origin, referenceAirports);
                return OverflyWaypointCodec.FormatCoordinatePoint(p.Name, p.Lat, p.Lon, 1.5, 3000, null, refElevFt);
            });
            string wpStringLegacy = string.Join(";", wpItemsLegacy);

            var poiNamesFormatted = pickedLegacy.Select(FormatPoiWithKind).ToList();
            string poiListStrLegacy = poiNamesFormatted.Count == 2
                ? $"{poiNamesFormatted[0]} e {poiNamesFormatted[1]}"
                : $"{string.Join(", ", poiNamesFormatted.Take(poiNamesFormatted.Count - 1))} e {poiNamesFormatted[^1]}";

            int tourPaxLegacy = random.Next(1, 4);

            var valuesLegacy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["poi_list"] = poiListStrLegacy,
                ["pax"] = tourPaxLegacy.ToString(),
                ["distance_nm"] = totalTourDistLegacy.ToString("F0")
            };

            string fallbackTitleLegacy = $"Voo Panorâmico ({string.Join(" • ", pickedLegacy.Select(p => p.Name))})";
            string fallbackDescLegacy = $"Voo panorâmico sobrevoando {poiListStrLegacy}. Retorno para pouso em {origin.ICAO} (sobrevoo a ≤ 1,5 NM e no máximo 3.000 ft acima do aeródromo mais próximo de cada ponto).";

            var catalogLegacy = textCatalog ?? MissionTextCatalog.Default;
            var renderedLegacy = catalogLegacy.Render(sub.Id, random, valuesLegacy, fallbackTitleLegacy, fallbackDescLegacy);

            return CreateMissionObjectSync(
                origin, origin, totalTourDistLegacy, sub, tourPaxLegacy, Math.Min(tourPaxLegacy * 15.0, 30.0), 0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: wpStringLegacy,
                titleOverride: renderedLegacy.Title,
                descriptionOverride: renderedLegacy.Description);
        }

        public static Mission CreateSurveyMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null)
        {
            var places = placesService ?? new PlacesDataService();
            var eligibleKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "barragem", "porto", "ponte", "ilha", "lago", "estadio", "parque_nacional", "praia", "reserva_natural"
            };
            var pois = places.FindPois(origin.Latitude, origin.Longitude, 5.0, 25.0, eligibleKinds);

            double centerLat;
            double centerLon;
            double distToCenter;
            string targetName;
            string clientName;

            if (pois.Count > 0)
            {
                var poi = PickWeightedPoi(pois, random) ?? pois[0];
                centerLat = poi.Lat;
                centerLon = poi.Lon;
                distToCenter = CalculateDistance(origin.Latitude, origin.Longitude, centerLat, centerLon);
                targetName = FormatPoiWithKind(poi);
                clientName = GetClientNameForKind(poi.Kind);
            }
            else
            {
                distToCenter = 5.0 + (random.NextDouble() * 20.0);
                double azRad = random.NextDouble() * 2.0 * Math.PI;
                centerLat = origin.Latitude + ((distToCenter / 60.0) * Math.Cos(azRad));
                double cosOriginLat = Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0));
                centerLon = origin.Longitude + ((distToCenter / (60.0 * cosOriginLat)) * Math.Sin(azRad));
                targetName = $"área demarcada a {distToCenter:F0} NM de {origin.ICAO}";
                clientName = "empresa de geoprocessamento";
            }

            double widthNM = Math.Round(2.0 + (random.NextDouble() * 2.0), 1);
            double lengthNM = Math.Round(2.0 + (random.NextDouble() * 2.0), 1);
            double orientationDeg = random.Next(0, 36) * 10.0;
            int requiredLegs = random.Next(3, 6);

            double minAlt = Math.Max(2000.0, origin.ElevationFt + 1000.0);
            double maxAlt = Math.Max(minAlt + 500.0, 6000.0);
            double targetAltitudeFt = Math.Round((minAlt + (random.NextDouble() * (maxAlt - minAlt))) / 100.0) * 100.0;
            double targetSpeedKt = 80.0 + (random.Next(0, 4) * 5.0);

            double estimatedDist = (2.0 * distToCenter) + (requiredLegs * lengthNM) + ((requiredLegs - 1) * (widthNM / requiredLegs));
            estimatedDist = Math.Round(estimatedDist, 0);

            var surveyData = new SurveyContractData
            {
                CenterLatitude = Math.Round(centerLat, 4),
                CenterLongitude = Math.Round(centerLon, 4),
                WidthNM = widthNM,
                LengthNM = lengthNM,
                OrientationDeg = orientationDeg,
                RequiredLegs = requiredLegs,
                TargetAltitudeFt = targetAltitudeFt,
                TargetSpeedKt = targetSpeedKt
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(surveyData);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["target"] = targetName,
                ["client"] = clientName,
                ["legs"] = requiredLegs.ToString(),
                ["alt"] = targetAltitudeFt.ToString("F0"),
                ["speed"] = targetSpeedKt.ToString("F0"),
                ["heading"] = ((int)orientationDeg).ToString("D3"),
                ["distance_nm"] = estimatedDist.ToString("F0")
            };

            string fallbackTitle = $"Levantamento Aéreo ({requiredLegs} pernas • {targetAltitudeFt:F0} ft)";
            string fallbackDesc = $"Levantamento fotográfico para {clientName} sobre {targetName}. Exige {requiredLegs} pernas a {targetAltitudeFt:F0} ft e {targetSpeedKt:F0} kt, rumo {(int)orientationDeg:D3}°. Retorno para pouso em {origin.ICAO}.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, estimatedDist, sub, 0, 0, 80.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: null,
                contractData: contractJson);
        }

        public static Mission CreateSkydiveMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double distanceNm,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            string? engineClass = null,
            int? paxOverride = null)
        {
            var places = placesService ?? new PlacesDataService();
            var dz = places.GetDropZone(origin.ICAO);

            double dropLat = dz != null ? dz.Lat : origin.Latitude;
            double dropLon = dz != null ? dz.Lon : origin.Longitude;
            string dzName = dz != null ? dz.Name : origin.ICAO;

            bool isTurboprop = engineClass != null && engineClass.Contains("turboprop", StringComparison.OrdinalIgnoreCase);
            double targetAglFt = isTurboprop
                ? 12000.0 + (random.Next(0, 5) * 500.0)
                : 10000.0 + (random.Next(0, 5) * 500.0);

            int paxCount = paxOverride.HasValue && paxOverride.Value > 0
                ? paxOverride.Value
                : random.Next(3, 15);
            double maxDropSpeedKt = 90.0;

            var skydiveData = new SkydiveContractData
            {
                DropZoneLatitude = dropLat,
                DropZoneLongitude = dropLon,
                DropZoneElevationFt = origin.ElevationFt,
                TargetAltitudeAglFt = targetAglFt,
                MaxDropSpeedKt = maxDropSpeedKt
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(skydiveData);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["dz"] = dzName,
                ["dz_note"] = dz?.Note ?? string.Empty,
                ["alt"] = targetAglFt.ToString("N0"),
                ["speed"] = maxDropSpeedKt.ToString("F0"),
                ["pax"] = paxCount.ToString(),
                ["distance_nm"] = distanceNm.ToString("F0")
            };

            string fallbackTitle = $"Lançamento de Paraquedistas ({paxCount} saltadores)";
            string fallbackDesc = $"Lançamento de {paxCount} paraquedistas sobre {dzName}. Subida para salto a {targetAglFt:N0} ft AGL sobre a zona (≤ 2 NM), estabilização a velocidade segura (≤ {maxDropSpeedKt:F0} kt) por ≥ 30 s e descida sem choque térmico. Retorno para pouso em {origin.ICAO}.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            double luggageLbs = paxCount * 14.0 * 2.20462;

            return CreateMissionObjectSync(
                origin, origin, distanceNm, sub, paxCount, luggageLbs, 0.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: null,
                contractData: contractJson);
        }

        public static Mission? CreateMultiStopMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<AirportCandidate> candidates,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 4,
            double cargoLbs = 500.0,
            MissionProfileDefinition? profile = null)
        {
            if (candidates == null || candidates.Count == 0) return null;

            const double MinLegDistanceNm = 25.0;
            const double MaxLegDistanceNm = 120.0;
            const double MaxLegFallbackDistanceNm = 160.0;

            var prof = profile ?? sub.Profiles?.FirstOrDefault();
            int minTotal = (prof?.RangeNm != null && prof.RangeNm.Length > 0) ? prof.RangeNm[0] : 100;
            int maxTotal = (prof?.RangeNm != null && prof.RangeNm.Length > 1) ? prof.RangeNm[1] : 400;

            int targetLegs = random.Next(3, 5); // 3 ou 4 etapas
            var route = new List<AirportCandidate>();
            var visitedIcaos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { origin.ICAO };
            var current = origin;
            double currentDist = 0.0;

            for (int step = 0; step < targetLegs; step++)
            {
                var eligible = candidates.Where(c =>
                    c.Airport.Tier >= 2 && c.Airport.Tier <= 4 &&
                    !visitedIcaos.Contains(c.Airport.ICAO)).ToList();

                var sameCountry = eligible.Where(c => string.Equals(c.Airport.Country, origin.Country, StringComparison.OrdinalIgnoreCase)).ToList();
                if (sameCountry.Count > 0) eligible = sameCountry;

                double reserva = MinLegDistanceNm * Math.Max(0, 3 - (step + 1));

                var inRange = eligible.Where(c =>
                {
                    double d = CalculateDistance(current.Latitude, current.Longitude, c.Airport.Latitude, c.Airport.Longitude);
                    return d >= MinLegDistanceNm && d <= MaxLegDistanceNm && (currentDist + d + reserva <= maxTotal);
                }).ToList();

                if (inRange.Count == 0)
                {
                    // Fallback para alcance ligeiramente estendido
                    inRange = eligible.Where(c =>
                    {
                        double d = CalculateDistance(current.Latitude, current.Longitude, c.Airport.Latitude, c.Airport.Longitude);
                        return d >= MinLegDistanceNm && d <= MaxLegFallbackDistanceNm && (currentDist + d + reserva <= maxTotal);
                    }).ToList();
                }

                if (inRange.Count == 0) break;

                var picked = inRange[random.Next(inRange.Count)];
                route.Add(picked);
                visitedIcaos.Add(picked.Airport.ICAO);
                currentDist += CalculateDistance(current.Latitude, current.Longitude, picked.Airport.Latitude, picked.Airport.Longitude);
                current = picked.Airport;
            }

            if (route.Count < 3) return null; // Exige ao menos 3 etapas

            var intermediateStops = route.Take(route.Count - 1).Select(r => r.Airport).ToList();
            var finalDestCandidate = route[^1];
            var finalDest = finalDestCandidate.Airport;

            double totalDist = CalculateDistance(origin.Latitude, origin.Longitude, route[0].Airport.Latitude, route[0].Airport.Longitude);
            for (int i = 0; i < route.Count - 1; i++)
            {
                totalDist += CalculateDistance(route[i].Airport.Latitude, route[i].Airport.Longitude, route[i + 1].Airport.Latitude, route[i + 1].Airport.Longitude);
            }
            totalDist = Math.Round(totalDist, 0);

            if (totalDist < minTotal) return null;

            var contract = new MultiStopContractData
            {
                Stops = intermediateStops.Select(s => new StopPoint
                {
                    Icao = s.ICAO,
                    Lat = s.Latitude,
                    Lon = s.Longitude,
                    ElevationFt = s.ElevationFt
                }).ToList(),
                RequireNoRefuel = true
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

            string stopsListStr = string.Join(" • ", intermediateStops.Select(s => s.ICAO));
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = finalDest.ICAO,
                ["pax"] = paxCount.ToString(),
                ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString(),
                ["distance_nm"] = totalDist.ToString("F0"),
                ["stops_list"] = stopsListStr,
                ["stops_count"] = route.Count.ToString()
            };

            string fallbackTitle = $"Pinga-Pinga Regional ({finalDest.ICAO})";
            string fallbackDesc = $"Voo regular de interior com {route.Count} etapas conectando {origin.ICAO} a {finalDest.ICAO} via {stopsListStr}. {paxCount} passageiros e {cargoLbs:F0} lbs de carga sem reabastecimento entre escalas.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            double luggageWeight = paxCount * 15.0;

            return CreateMissionObjectSync(
                origin, finalDest, totalDist, sub, paxCount, luggageWeight, cargoLbs,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: finalDestCandidate.BestRunway,
                contractData: contractJson);
        }

        public static Mission? CreateVfrTriangleMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<AirportCandidate> candidates,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            MissionProfileDefinition? profile = null)
        {
            if (candidates == null || candidates.Count == 0) return null;

            string variant = profile?.Variant ?? "triangle";
            if (string.IsNullOrWhiteSpace(variant))
            {
                variant = "triangle";
            }

            var eligible = candidates
                .Where(c => InstructionDestinations.IsInstructionDestinationEligible(origin, c, sub.Destination))
                .ToList();

            bool isOutAndBack = string.Equals(variant, "out_and_back", StringComparison.OrdinalIgnoreCase);
            int minCandidatesNeeded = isOutAndBack ? 1 : 2;
            if (eligible.Count < minCandidatesNeeded) return null;

            if (isOutAndBack)
            {
                double minLeg = profile?.LegNm != null && profile.LegNm.Length >= 1 ? profile.LegNm[0] : 40.0;
                double maxLeg = profile?.LegNm != null && profile.LegNm.Length >= 2 ? profile.LegNm[1] : 120.0;
                double minTotal = profile?.RangeNm != null && profile.RangeNm.Length >= 1 ? profile.RangeNm[0] : 80.0;
                double maxTotal = profile?.RangeNm != null && profile.RangeNm.Length >= 2 ? profile.RangeNm[1] : 240.0;

                var validCandidates = new List<(AirportCandidate A, double DistTotal)>();
                for (int i = 0; i < eligible.Count; i++)
                {
                    var candA = eligible[i];
                    double distOriginA = CalculateDistance(origin.Latitude, origin.Longitude, candA.Airport.Latitude, candA.Airport.Longitude);
                    if (distOriginA >= minLeg && distOriginA <= maxLeg)
                    {
                        double distTotal = distOriginA * 2.0;
                        if (distTotal >= minTotal && distTotal <= maxTotal)
                        {
                            validCandidates.Add((candA, Math.Round(distTotal, 0)));
                        }
                    }
                }

                if (validCandidates.Count == 0) return null;

                var chosen = validCandidates[random.Next(validCandidates.Count)];
                var airportA = chosen.A.Airport;
                double totalDist = chosen.DistTotal;

                // Ponto de reporte VFR no meio da primeira etapa (origin -> A) com desvio de 3 a 8 NM
                double midLat = (origin.Latitude + airportA.Latitude) / 2.0;
                double midLon = (origin.Longitude + airportA.Longitude) / 2.0;
                double cosMid = Math.Max(0.01, Math.Cos(midLat * Math.PI / 180.0));
                double dLatNm = (airportA.Latitude - origin.Latitude) * 60.0;
                double dLonNm = (airportA.Longitude - origin.Longitude) * 60.0 * cosMid;
                double legDistNm = Math.Max(1.0, Math.Sqrt((dLatNm * dLatNm) + (dLonNm * dLonNm)));

                double perpLat = -dLonNm / legDistNm;
                double perpLon = dLatNm / legDistNm;
                double offsetNm = 3.0 + (random.NextDouble() * 5.0); // 3 a 8 NM
                double side = random.Next(0, 2) == 0 ? 1.0 : -1.0;

                double pLat = midLat + (side * offsetNm * perpLat / 60.0);
                double pLon = midLon + (side * offsetNm * perpLon / (60.0 * cosMid));

                int refElevFt = ResolveReferenceElevationFt(pLat, pLon, origin, candidates.Select(c => c.Airport));
                string overflyWp = OverflyWaypointCodec.FormatCoordinatePoint("Ponto de Reporte VFR", pLat, pLon, 2.0, 3000.0, refElevationFt: refElevFt);

                var contract = new MultiStopContractData
                {
                    Stops = new List<StopPoint>
                    {
                        new() { Icao = airportA.ICAO, Lat = airportA.Latitude, Lon = airportA.Longitude, ElevationFt = airportA.ElevationFt }
                    },
                    RequireNoRefuel = false,
                    StopMode = "full_stop"
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["stop_a"] = airportA.ICAO,
                    ["distance_nm"] = totalDist.ToString("F0"),
                    ["pax"] = "1"
                };

                string fallbackTitle = $"Navegação VFR de Ida e Volta ({airportA.ICAO})";
                string fallbackDesc = $"Navegação estimada ida e volta: {origin.ICAO} -> {airportA.ICAO} -> {origin.ICAO}. Sobrevoe o ponto de reporte na ida e realize pouso completo em {airportA.ICAO}.";

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                string textKey = $"{sub.Id}:{variant}";
                var rendered = catalog.Templates.ContainsKey(textKey)
                    ? catalog.Render(textKey, random, values, fallbackTitle, fallbackDesc)
                    : catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                var outAndBackMission = CreateMissionObjectSync(
                    origin, origin, totalDist, sub, 1, 15.0, 0.0,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: overflyWp,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
                MissionBoardCore.ApplyProfilePhase(outAndBackMission, profile);
                return outAndBackMission;
            }
            else
            {
                bool isTgl = string.Equals(variant, "triangle_tgl", StringComparison.OrdinalIgnoreCase);
                bool isLong = string.Equals(variant, "triangle_long", StringComparison.OrdinalIgnoreCase);
                double fallbackMinLeg = isLong ? 40.0 : 25.0;
                double fallbackMaxLeg = isLong ? 130.0 : (isTgl ? 70.0 : 90.0);
                double fallbackMinTotal = isLong ? 150.0 : (isTgl ? 75.0 : 80.0);
                double fallbackMaxTotal = isLong ? 300.0 : (isTgl ? 200.0 : 250.0);

                double minLeg = profile?.LegNm != null && profile.LegNm.Length >= 1 ? profile.LegNm[0] : fallbackMinLeg;
                double maxLeg = profile?.LegNm != null && profile.LegNm.Length >= 2 ? profile.LegNm[1] : fallbackMaxLeg;
                double minTotal = profile?.RangeNm != null && profile.RangeNm.Length >= 1 ? profile.RangeNm[0] : fallbackMinTotal;
                double maxTotal = profile?.RangeNm != null && profile.RangeNm.Length >= 2 ? profile.RangeNm[1] : fallbackMaxTotal;

                var validPairs = new List<(AirportCandidate A, AirportCandidate B, double DistTotal)>();

                // As duas escalas ficam a [minLeg, maxLeg] da origem: filtrar antes evita o laço de pares sobre todos os elegíveis (tier 4 é numeroso).
                var inLegRange = eligible
                    .Where(c =>
                    {
                        double d = CalculateDistance(origin.Latitude, origin.Longitude, c.Airport.Latitude, c.Airport.Longitude);
                        return d >= minLeg && d <= maxLeg;
                    })
                    .ToList();

                for (int i = 0; i < inLegRange.Count; i++)
                {
                    var candA = inLegRange[i];
                    double distOriginA = CalculateDistance(origin.Latitude, origin.Longitude, candA.Airport.Latitude, candA.Airport.Longitude);
                    if (distOriginA < minLeg || distOriginA > maxLeg) continue;

                    for (int j = 0; j < inLegRange.Count; j++)
                    {
                        if (i == j) continue;
                        var candB = inLegRange[j];

                        double distAB = CalculateDistance(candA.Airport.Latitude, candA.Airport.Longitude, candB.Airport.Latitude, candB.Airport.Longitude);
                        if (distAB < minLeg || distAB > maxLeg) continue;

                        double distBOrigin = CalculateDistance(candB.Airport.Latitude, candB.Airport.Longitude, origin.Latitude, origin.Longitude);
                        if (distBOrigin < minLeg || distBOrigin > maxLeg) continue;

                        double distTotal = distOriginA + distAB + distBOrigin;
                        if (distTotal >= minTotal && distTotal <= maxTotal)
                        {
                            validPairs.Add((candA, candB, Math.Round(distTotal, 0)));
                        }
                    }
                }

                if (validPairs.Count == 0) return null;

                var chosen = validPairs[random.Next(validPairs.Count)];
                var airportA = chosen.A.Airport;
                var airportB = chosen.B.Airport;
                double totalDist = chosen.DistTotal;

                // Ponto de reporte VFR no meio da primeira etapa (origin -> A) com desvio de 3 a 8 NM
                double midLat = (origin.Latitude + airportA.Latitude) / 2.0;
                double midLon = (origin.Longitude + airportA.Longitude) / 2.0;
                double cosMid = Math.Max(0.01, Math.Cos(midLat * Math.PI / 180.0));
                double dLatNm = (airportA.Latitude - origin.Latitude) * 60.0;
                double dLonNm = (airportA.Longitude - origin.Longitude) * 60.0 * cosMid;
                double legDistNm = Math.Max(1.0, Math.Sqrt((dLatNm * dLatNm) + (dLonNm * dLonNm)));

                double perpLat = -dLonNm / legDistNm;
                double perpLon = dLatNm / legDistNm;
                double offsetNm = 3.0 + (random.NextDouble() * 5.0); // 3 a 8 NM
                double side = random.Next(0, 2) == 0 ? 1.0 : -1.0;

                double pLat = midLat + (side * offsetNm * perpLat / 60.0);
                double pLon = midLon + (side * offsetNm * perpLon / (60.0 * cosMid));

                int refElevFt = ResolveReferenceElevationFt(pLat, pLon, origin, candidates.Select(c => c.Airport));
                string overflyWp = OverflyWaypointCodec.FormatCoordinatePoint("Ponto de Reporte VFR", pLat, pLon, 2.0, 3000.0, refElevationFt: refElevFt);

                var contract = new MultiStopContractData
                {
                    Stops = new List<StopPoint>
                    {
                        new() { Icao = airportA.ICAO, Lat = airportA.Latitude, Lon = airportA.Longitude, ElevationFt = airportA.ElevationFt },
                        new() { Icao = airportB.ICAO, Lat = airportB.Latitude, Lon = airportB.Longitude, ElevationFt = airportB.ElevationFt }
                    },
                    RequireNoRefuel = false,
                    StopMode = isTgl ? "touch_and_go" : "full_stop"
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["stop_a"] = airportA.ICAO,
                    ["stop_b"] = airportB.ICAO,
                    ["distance_nm"] = totalDist.ToString("F0"),
                    ["pax"] = "1"
                };

                string fallbackTitle = isLong
                    ? $"Navegação VFR Longa ({airportA.ICAO} e {airportB.ICAO})"
                    : (isTgl
                        ? $"Triângulo VFR com Toque e Arremetida ({airportA.ICAO} e {airportB.ICAO})"
                        : $"Navegação VFR em Triângulo ({airportA.ICAO} e {airportB.ICAO})");

                string fallbackDesc = isLong
                    ? $"Navegação visual longa: {origin.ICAO} -> {airportA.ICAO} -> {airportB.ICAO} -> {origin.ICAO} ({totalDist:F0} NM total). Sobrevoe o ponto de reporte, cumpra paradas completas nas escalas {airportA.ICAO} e {airportB.ICAO} e regresse à base."
                    : (isTgl
                        ? $"Navegação estimada triangular: {origin.ICAO} -> {airportA.ICAO} -> {airportB.ICAO} -> {origin.ICAO}. Sobrevoe o ponto de reporte na primeira etapa e realize toque e arremetida em cada aeródromo na ordem."
                        : $"Navegação estimada triangular: {origin.ICAO} -> {airportA.ICAO} -> {airportB.ICAO} -> {origin.ICAO}. Sobrevoe o ponto de reporte na primeira etapa e realize parada completa em cada aeródromo na ordem.");

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                string textKey = $"{sub.Id}:{variant}";
                var rendered = catalog.Templates.ContainsKey(textKey)
                    ? catalog.Render(textKey, random, values, fallbackTitle, fallbackDesc)
                    : catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                var triangleMission = CreateMissionObjectSync(
                    origin, origin, totalDist, sub, 1, 15.0, 0.0,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: overflyWp,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
                MissionBoardCore.ApplyProfilePhase(triangleMission, profile);
                return triangleMission;
            }
        }

        public static Mission? CreateVfrOneWayMissionSync(
            Airport origin,
            MissionDefinition def,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<AirportCandidate> candidates,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            MissionProfileDefinition? profile = null,
            DateTime? careerDate = null)
        {
            if (candidates == null || candidates.Count == 0) return null;

            string variant = profile?.Variant ?? "iniciante";
            int minRange = profile?.RangeNm != null && profile.RangeNm.Length > 0 ? profile.RangeNm[0] : 50;
            int maxRange = profile?.RangeNm != null && profile.RangeNm.Length > 1 ? profile.RangeNm[1] : 100;

            AirportCandidate? dest;
            if (string.Equals(variant, "intermediaria", StringComparison.OrdinalIgnoreCase))
            {
                dest = VfrOneWayDestinations.PickIntermediate(origin, candidates, minRange, maxRange, random, def.Destination);
            }
            else
            {
                int poolSize = profile?.RepeatPool ?? 3;
                // Rodízio pelo relógio de carreira; referenceTime (validade do contrato) é a data do PC no app
                int rotationSeed = VfrOneWayDestinations.WeeklyRotationSeed(origin.ICAO, careerDate ?? referenceTime);
                var pool = VfrOneWayDestinations.BeginnerPool(origin, candidates, minRange, maxRange, poolSize, rotationSeed, def.Destination);
                dest = pool.Count > 0 ? pool[random.Next(pool.Count)] : null;
            }

            if (dest == null) return null;

            double rawDist = CalculateDistance(origin.Latitude, origin.Longitude, dest.Airport.Latitude, dest.Airport.Longitude);
            double dist = Math.Round(rawDist, 0);

            // Ponto de reporte VFR no meio da etapa (origin -> dest) com desvio de 3 a 8 NM
            double midLat = (origin.Latitude + dest.Airport.Latitude) / 2.0;
            double midLon = (origin.Longitude + dest.Airport.Longitude) / 2.0;
            double cosMid = Math.Max(0.01, Math.Cos(midLat * Math.PI / 180.0));
            double dLatNm = (dest.Airport.Latitude - origin.Latitude) * 60.0;
            double dLonNm = (dest.Airport.Longitude - origin.Longitude) * 60.0 * cosMid;
            double legDistNm = Math.Max(1.0, Math.Sqrt((dLatNm * dLatNm) + (dLonNm * dLonNm)));

            double perpLat = -dLonNm / legDistNm;
            double perpLon = dLatNm / legDistNm;
            double offsetNm = 3.0 + (random.NextDouble() * 5.0); // 3 a 8 NM
            double side = random.Next(0, 2) == 0 ? 1.0 : -1.0;

            double pLat = midLat + (side * offsetNm * perpLat / 60.0);
            double pLon = midLon + (side * offsetNm * perpLon / (60.0 * cosMid));

            int refElevFt = ResolveReferenceElevationFt(pLat, pLon, origin, candidates.Select(c => c.Airport));
            string overflyWp = OverflyWaypointCodec.FormatCoordinatePoint("Ponto de Reporte VFR", pLat, pLon, 2.0, 3000.0, refElevationFt: refElevFt);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = dest.Airport.ICAO,
                ["distance_nm"] = dist.ToString("F0"),
                ["pax"] = "1"
            };

            string fallbackTitle = $"Navegação VFR {origin.ICAO} → {dest.Airport.ICAO}";
            string fallbackDesc = $"Navegação visual de {origin.ICAO} a {dest.Airport.ICAO} ({dist:F0} NM). Sobrevoe o ponto de reporte e faça pouso completo em {dest.Airport.ICAO}.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            string textKey = $"{def.Id}:{variant}";
            var rendered = catalog.Templates.ContainsKey(textKey)
                ? catalog.Render(textKey, random, values, fallbackTitle, fallbackDesc)
                : catalog.Render(def.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, dest.Airport, dist, def, 1, 15.0, 0.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: overflyWp,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: dest.BestRunway,
                textCatalog: textCatalog);
        }

        public static Mission? CreateStolTrainingMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            IReadOnlyList<AirportCandidate> candidates,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null)
        {
            if (candidates == null || candidates.Count == 0) return null;

            var stolCandidates = candidates.Where(c =>
                c.Airport.Tier == 4 &&
                c.BestRunway != null &&
                !string.Equals(c.Airport.ICAO, origin.ICAO, StringComparison.OrdinalIgnoreCase)).ToList();

            var validInRange = stolCandidates.Where(c =>
            {
                double d = CalculateDistance(origin.Latitude, origin.Longitude, c.Airport.Latitude, c.Airport.Longitude);
                return d >= 10.0 && d <= 40.0;
            }).ToList();

            if (validInRange.Count == 0) return null;

            var chosen = validInRange[random.Next(validInRange.Count)];
            var strip = chosen.Airport;
            double dist = CalculateDistance(origin.Latitude, origin.Longitude, strip.Latitude, strip.Longitude);
            double totalDist = Math.Round((2.0 * dist) + 10.0, 0);

            double rwyLen = chosen.BestRunway!.LengthFt > 0 ? chosen.BestRunway.LengthFt : 1200.0;
            double maxStopFt = Math.Clamp(0.6 * rwyLen, 300.0, 1000.0);

            var contract = new StolContractData
            {
                StripIcao = strip.ICAO,
                Lat = strip.Latitude,
                Lon = strip.Longitude,
                ElevationFt = strip.ElevationFt,
                RunwayLengthFt = rwyLen,
                RequiredLandings = 3,
                MaxStopDistanceFt = maxStopFt,
                MinApproachAngleDeg = 4.0,
                CrosswindBonusKt = 8.0
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["strip"] = strip.ICAO,
                ["rwy_len"] = rwyLen.ToString("F0"),
                ["max_stop"] = maxStopFt.ToString("F0"),
                ["landings"] = "3",
                ["pax"] = "1",
                ["distance_nm"] = totalDist.ToString("F0")
            };

            string fallbackTitle = $"Instrução STOL / Bush em {strip.ICAO}";
            string fallbackDesc = $"Treinamento STOL em pista curta em {strip.ICAO} ({rwyLen:F0} ft). Rampa de aproximação >= 4°, 3 pousos com parada completa em até {maxStopFt:F0} ft e pouso final em {origin.ICAO}.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, totalDist, sub, 1, 15.0, 0.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: null,
                contractData: contractJson);
        }

        public static Mission CreateCheckFlightMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double distanceNm,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 1)
        {
            double testAlt = Math.Round((origin.ElevationFt + 3000.0) / 500.0) * 500.0;

            var contract = new CheckFlightContractData
            {
                TestAltitudeFt = testAlt,
                AltitudeToleranceFt = 300.0,
                PowerHoldSeconds = 10.0,
                HeadingHoldSeconds = 15.0,
                HeadingToleranceDeg = 10.0
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = origin.ICAO,
                ["alt"] = testAlt.ToString("N0"),
                ["pax"] = paxCount.ToString(),
                ["distance_nm"] = distanceNm.ToString("F0")
            };

            string fallbackTitle = $"Voo de Teste Pós-Manutenção ({origin.ICAO})";
            string fallbackDesc = $"Voo de verificação funcional e checagem de sistemas em {origin.ICAO}. Subida para {testAlt:N0} ft MSL, 10 s de potência máxima, 15 s em cada rumo cardinal (N, E, S, W) estabilizado e pouso na origem.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, distanceNm, sub, paxCount, paxCount * 15.0, 0.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: null,
                contractData: contractJson);
        }

        public static Mission? CreateFerryPermitMissionSync(
            Airport origin,
            Airport destAirport,
            double dist,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            Runway? destRunway = null)
        {
            string restriction = random.Next(0, 2) == 0 ? "max_altitude" : "flaps_fixed";
            double maxAlt = 0.0;
            string restrictionDesc;

            if (restriction == "max_altitude")
            {
                double baseAlt = Math.Max(origin.ElevationFt, destAirport.ElevationFt) + 2000.0;
                maxAlt = Math.Max(baseAlt, 8000.0 + (random.Next(0, 5) * 500.0));
                if (maxAlt > 10000.0 && baseAlt <= 10000.0) maxAlt = 10000.0;
                restrictionDesc = $"teto de {maxAlt:N0} ft MSL";
            }
            else
            {
                restrictionDesc = "flaps fixos na posição de decolagem";
            }

            var contract = new FerryPermitContractData
            {
                Restriction = restriction,
                MaxAltitudeFt = maxAlt,
                FlapTolerancePct = 5.0
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(contract);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = destAirport.ICAO,
                ["restriction"] = restriction,
                ["restriction_desc"] = restrictionDesc,
                ["distance_nm"] = Math.Round(dist, 0).ToString()
            };

            string fallbackTitle = $"Translado com Restrição Técnica ({destAirport.ICAO})";
            string fallbackDesc = $"Voo com autorização especial de translado (Special Permit) de {origin.ICAO} para {destAirport.ICAO} ({dist:F0} NM). Limitação técnica: {restrictionDesc}. Voo vazio sem pax ou carga.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, destAirport, dist, sub, 0, 0.0, 0.0,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: destRunway,
                contractData: contractJson);
        }

        public static Mission? CreatePatrolMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 1,
            double cargoLbs = 0,
            MissionProfileDefinition? profile = null,
            IReadOnlyList<Airport>? referenceAirports = null)
        {
            var places = placesService ?? new PlacesDataService();
            var eligibleKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "parque_nacional", "reserva_natural", "lago", "barragem"
            };

            int minRange = profile?.RangeNm != null && profile.RangeNm.Length > 0 ? profile.RangeNm[0] : 30;
            int maxRange = profile?.RangeNm != null && profile.RangeNm.Length > 1 ? profile.RangeNm[1] : 200;

            for (int attempt = 0; attempt < 10; attempt++)
            {
                var pois = places.FindPois(origin.Latitude, origin.Longitude, 10.0, 60.0, eligibleKinds);
                double centerLat;
                double centerLon;
                double distCenter;
                string targetName;

                if (pois.Count > 0)
                {
                    var poi = PickWeightedPoi(pois, random) ?? pois[0];
                    centerLat = poi.Lat;
                    centerLon = poi.Lon;
                    distCenter = CalculateDistance(origin.Latitude, origin.Longitude, centerLat, centerLon);
                    targetName = FormatPoiWithKind(poi);
                }
                else
                {
                    distCenter = 10.0 + (random.NextDouble() * 50.0);
                    double azRad = random.NextDouble() * 2.0 * Math.PI;
                    centerLat = origin.Latitude + ((distCenter / 60.0) * Math.Cos(azRad));
                    double cosLat = Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0));
                    centerLon = origin.Longitude + ((distCenter / (60.0 * cosLat)) * Math.Sin(azRad));
                    targetName = $"área de patrulha a {distCenter:F0} NM de {origin.ICAO}";
                }

                int sectorCount = random.Next(3, 6); // 3 a 5 setores
                double rSector = 3.0 + (random.NextDouble() * 3.0); // 3 a 6 NM

                double baseAngle = random.NextDouble() * 360.0;
                double step = 360.0 / sectorCount;
                var points = new List<WorkPoint>();

                for (int i = 0; i < sectorCount; i++)
                {
                    double jitter = (random.NextDouble() * 20.0) - 10.0;
                    double ang = (baseAngle + (i * step) + jitter + 360.0) % 360.0;
                    var (sLat, sLon) = PointFrom(centerLat, centerLon, rSector, ang);
                    points.Add(new WorkPoint
                    {
                        Ident = $"S{i + 1}",
                        Lat = sLat,
                        Lon = sLon
                    });
                }

                // Perímetro entre setores
                double perimeter = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    var pA = points[i];
                    var pB = points[(i + 1) % points.Count];
                    perimeter += CalculateDistance(pA.Lat, pA.Lon, pB.Lat, pB.Lon);
                }

                double estimatedDist = (2.0 * distCenter) + perimeter;
                if (estimatedDist < minRange || estimatedDist > maxRange || estimatedDist < 30 || estimatedDist > 200)
                {
                    continue;
                }

                estimatedDist = Math.Round(estimatedDist, 0);

                int refElevFt = ResolveMaxReferenceElevationFt(
                    points.Select(p => (p.Lat, p.Lon)),
                    centerLat,
                    centerLon,
                    origin,
                    referenceAirports);
                string maxAltStr = FormatAltitudeFt(refElevFt + 1500);

                var contractData = new AerialWorkContractData
                {
                    Mode = "sectors",
                    Points = points,
                    PointRadiusNm = 1.0,
                    RefElevationFt = refElevFt,
                    MinAglFt = 0.0,
                    MaxAglFt = 1500.0,
                    MaxIasKt = 130.0
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contractData);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["target"] = targetName,
                    ["sectors_count"] = sectorCount.ToString(),
                    ["max_alt"] = maxAltStr,
                    ["max_speed"] = "130",
                    ["pax"] = paxCount.ToString(),
                    ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString("F0"),
                    ["distance_nm"] = estimatedDist.ToString("F0")
                };

                string fallbackTitle = $"Patrulha e Vigilância de Área ({targetName})";
                string fallbackDesc = $"Voo de patrulha ambiental e vigilância cobrindo {sectorCount} setores sobre {targetName}. Mantenha altitude até {maxAltStr} ft MSL e velocidade até 130 kt. Retorno e pouso em {origin.ICAO}.";

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                return CreateMissionObjectSync(
                    origin, origin, estimatedDist, sub, paxCount, 0, cargoLbs,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: null,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
            }

            return null;
        }

        private const double LineStartMinNm = 3.0;
        private const double LineStartMaxNm = 25.0;
        private const double LinePointSpacingMinNm = 3.0;
        private const double LinePointSpacingMaxNm = 8.0;
        private const int LineMinPoints = 6;
        private const int LineMaxPoints = 10;

        /// <summary>Maior variação do terreno no trecho: o teto é fixo, e acima disso deixaria de ser voo baixo.</summary>
        private const int LineMaxReliefFt = 1500;

        /// <summary>
        /// Inspeção sobre um traçado real (OpenStreetMap, infra_lines.json). Devolve nulo quando não há linha real
        /// utilizável perto da origem: o quadro completa a cota com outros tipos (decisão do usuário, 2026-12-18).
        /// </summary>
        public static Mission? CreateLineInspectionMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 1,
            double cargoLbs = 0,
            MissionProfileDefinition? profile = null)
        {
            var places = placesService ?? new PlacesDataService();
            double minRange = Math.Max(40, profile?.RangeNm != null && profile.RangeNm.Length > 0 ? profile.RangeNm[0] : 40);
            double maxRange = Math.Min(200, profile?.RangeNm != null && profile.RangeNm.Length > 1 ? profile.RangeNm[1] : 200);

            // tipo -> traçado -> vértices de entrada possíveis
            var options = places.FindInfraLines(origin.Latitude, origin.Longitude, LineStartMinNm, LineStartMaxNm)
                .GroupBy(h => h.Line.Kind)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.GroupBy(h => h.Line).Select(l => l.ToList()).ToList())
                .ToList();
            if (options.Count == 0) return null;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                var sameKind = options[random.Next(options.Count)];
                var entries = sameKind[random.Next(sameKind.Count)];
                var (line, entryVertex) = entries[random.Next(entries.Count)];
                string lineKind = line.Kind;
                double startNm = line.VertexNm(entryVertex);
                int direction = random.Next(2) == 0 ? 1 : -1;
                int nPoints = random.Next(LineMinPoints, LineMaxPoints + 1);
                double spacingNm = LinePointSpacingMinNm + (random.NextDouble() * (LinePointSpacingMaxNm - LinePointSpacingMinNm));

                // Traçado curto: aproxima os pontos e, se preciso, reduz a quantidade
                double availableNm = direction > 0 ? line.LengthNm - startNm : startNm;
                if (spacingNm * (nPoints - 1) > availableNm)
                {
                    nPoints = Math.Min(nPoints, 1 + (int)Math.Floor(availableNm / LinePointSpacingMinNm));
                    if (nPoints < LineMinPoints) continue;
                    spacingNm = Math.Min(spacingNm, availableNm / (nPoints - 1));
                }

                double pathDist = spacingNm * (nPoints - 1);
                var (minGroundFt, refElevFt) = line.GroundBetween(startNm, startNm + (direction * pathDist));
                if (refElevFt - minGroundFt > LineMaxReliefFt) continue;

                var points = new List<WorkPoint>();
                for (int i = 0; i < nPoints; i++)
                {
                    var (lat, lon) = line.PointAt(startNm + (direction * spacingNm * i));
                    points.Add(new WorkPoint { Ident = $"L{i + 1}", Lat = Math.Round(lat, 4), Lon = Math.Round(lon, 4) });
                }

                double totalDist = CalculateDistance(origin.Latitude, origin.Longitude, points[0].Lat, points[0].Lon)
                    + pathDist
                    + CalculateDistance(points[^1].Lat, points[^1].Lon, origin.Latitude, origin.Longitude);
                if (totalDist < minRange || totalDist > maxRange) continue;

                totalDist = Math.Round(totalDist, 0);

                string maxAltStr = FormatAltitudeFt(refElevFt + 1000);

                var contractData = new AerialWorkContractData
                {
                    Mode = "route",
                    Points = points,
                    PointRadiusNm = 0.5,
                    RefElevationFt = refElevFt,
                    MinAglFt = 0.0,
                    MaxAglFt = 1000.0,
                    MaxIasKt = 0.0
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contractData);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["line_kind"] = lineKind,
                    ["points_count"] = nPoints.ToString(),
                    ["max_alt"] = maxAltStr,
                    ["pax"] = paxCount.ToString(),
                    ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString("F0"),
                    ["distance_nm"] = totalDist.ToString("F0")
                };

                string fallbackTitle = $"Inspeção Aérea de {lineKind} ({nPoints} pontos)";
                string fallbackDesc = $"Inspeção visual e técnica ao longo do traçado de {lineKind} cobrindo {nPoints} pontos a até {maxAltStr} ft MSL com {paxCount} inspetor. Retorno para pouso em {origin.ICAO}.";

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                return CreateMissionObjectSync(
                    origin, origin, totalDist, sub, paxCount, 0, cargoLbs,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: null,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
            }

            return null;
        }

        public static Mission? CreateTrafficOrbitMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 1,
            double cargoLbs = 0,
            MissionProfileDefinition? profile = null,
            IReadOnlyList<Airport>? referenceAirports = null)
        {
            var places = placesService ?? new PlacesDataService();
            var eligibleKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "estadio", "ponte", "porto", "arranha_ceu", "marco_arquitetonico"
            };

            int minRange = profile?.RangeNm != null && profile.RangeNm.Length > 0 ? profile.RangeNm[0] : 10;
            int maxRange = profile?.RangeNm != null && profile.RangeNm.Length > 1 ? profile.RangeNm[1] : 40;
            double maxDistTarget = Math.Min(20.0, Math.Max(5.0, (maxRange - 15.0) / 2.0));

            for (int attempt = 0; attempt < 10; attempt++)
            {
                var pois = places.FindPois(origin.Latitude, origin.Longitude, 5.0, maxDistTarget, eligibleKinds);
                double targetLat;
                double targetLon;
                double distTarget;
                string targetName;

                if (pois.Count > 0)
                {
                    var poi = PickWeightedPoi(pois, random) ?? pois[0];
                    targetLat = poi.Lat;
                    targetLon = poi.Lon;
                    distTarget = CalculateDistance(origin.Latitude, origin.Longitude, targetLat, targetLon);
                    targetName = FormatPoiWithKind(poi);
                }
                else
                {
                    distTarget = 5.0 + (random.NextDouble() * Math.Max(1.0, maxDistTarget - 5.0)); // 5 a maxDistTarget NM
                    double azRad = random.NextDouble() * 2.0 * Math.PI;
                    targetLat = origin.Latitude + ((distTarget / 60.0) * Math.Cos(azRad));
                    double cosLat = Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0));
                    targetLon = origin.Longitude + ((distTarget / (60.0 * cosLat)) * Math.Sin(azRad));
                    targetName = $"trecho de rodovia a {distTarget:F0} NM de {origin.ICAO}";
                }

                int minMin = Math.Max(10, (int)Math.Ceiling((minRange - (2.0 * distTarget)) / 1.5));
                int maxMin = Math.Min(20, (int)Math.Floor((maxRange - (2.0 * distTarget)) / 1.5));
                if (maxMin < 10 || minMin > 20 || minMin > maxMin)
                {
                    continue;
                }

                int minutes = random.Next(minMin, maxMin + 1); // 10 a 20 min
                double estimatedDist = (2.0 * distTarget) + (minutes * 1.5);

                if (estimatedDist < minRange || estimatedDist > maxRange || estimatedDist < 10 || estimatedDist > 40)
                {
                    continue;
                }

                estimatedDist = Math.Round(estimatedDist, 0);

                int refElevFt = ResolveReferenceElevationFt(targetLat, targetLon, origin, referenceAirports);
                string minAltStr = FormatAltitudeFt(refElevFt + 1000);
                string maxAltStr = FormatAltitudeFt(refElevFt + 2500);

                var contractData = new AerialWorkContractData
                {
                    Mode = "orbit",
                    OrbitCenterLat = Math.Round(targetLat, 4),
                    OrbitCenterLon = Math.Round(targetLon, 4),
                    OrbitRadiusNm = 1.5,
                    OrbitMinutes = minutes,
                    RefElevationFt = refElevFt,
                    MinAglFt = 1000.0,
                    MaxAglFt = 2500.0,
                    MaxIasKt = 0.0
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contractData);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["target"] = targetName,
                    ["minutes"] = minutes.ToString(),
                    ["min_alt"] = minAltStr,
                    ["max_alt"] = maxAltStr,
                    ["pax"] = paxCount.ToString(),
                    ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString("F0"),
                    ["distance_nm"] = estimatedDist.ToString("F0")
                };

                string fallbackTitle = $"Monitoramento de Tráfego: {targetName} ({minutes} min)";
                string fallbackDesc = $"Voo de monitoramento de tráfego sobre {targetName}. Mantenha órbita a até 1,5 NM do ponto por {minutes} minutos entre {minAltStr} e {maxAltStr} ft MSL. Retorno para {origin.ICAO}.";

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                return CreateMissionObjectSync(
                    origin, origin, estimatedDist, sub, paxCount, 0, cargoLbs,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: null,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
            }

            return null;
        }

        public static Mission? CreateSarMissionSync(
            Airport origin,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 1,
            double cargoLbs = 0,
            MissionProfileDefinition? profile = null,
            IReadOnlyList<Airport>? referenceAirports = null)
        {
            string[] targetKinds = { "aeronave desaparecida", "embarcação à deriva", "excursionistas perdidos" };
            int minRange = profile?.RangeNm != null && profile.RangeNm.Length > 0 ? profile.RangeNm[0] : 40;
            int maxRange = profile?.RangeNm != null && profile.RangeNm.Length > 1 ? profile.RangeNm[1] : 250;

            string variant = profile?.Variant ?? string.Empty;
            if (string.IsNullOrWhiteSpace(variant))
            {
                variant = random.Next(2) == 0 ? "expanding_square" : "creeping_line";
            }

            for (int attempt = 0; attempt < 10; attempt++)
            {
                double distDatum = 15.0 + (random.NextDouble() * 85.0); // 15 a 100 NM
                double azRad = random.NextDouble() * 2.0 * Math.PI;
                double datumLat = origin.Latitude + ((distDatum / 60.0) * Math.Cos(azRad));
                double cosDLat = Math.Max(0.01, Math.Cos(datumLat * Math.PI / 180.0));
                double datumLon = origin.Longitude + ((distDatum / (60.0 * cosDLat)) * Math.Sin(azRad));

                var points = new List<WorkPoint>();
                double patternDist = 0.0;
                string patternKind;

                // Pernas como segmentos (StartLat, StartLon, EndLat, EndLon)
                var legs = new List<(double StartLat, double StartLon, double EndLat, double EndLon, double LengthNm, double HeadingDeg)>();

                if (string.Equals(variant, "expanding_square", StringComparison.OrdinalIgnoreCase))
                {
                    patternKind = "quadrado crescente (expanding square)";
                    double h0 = random.Next(0, 36) * 10.0;
                    double[] legLengths = { 1.0, 1.0, 2.0, 2.0, 3.0, 3.0, 4.0, 4.0 };
                    double currLat = datumLat;
                    double currLon = datumLon;

                    for (int i = 0; i < legLengths.Length; i++)
                    {
                        double legLen = legLengths[i];
                        double legHeading = (h0 + (i * 90.0) + 360.0) % 360.0;
                        var (nextLat, nextLon) = PointFrom(currLat, currLon, legLen, legHeading);

                        legs.Add((currLat, currLon, nextLat, nextLon, legLen, legHeading));
                        patternDist += legLen;

                        points.Add(new WorkPoint
                        {
                            Ident = $"P{i + 1}",
                            Lat = nextLat,
                            Lon = nextLon
                        });

                        currLat = nextLat;
                        currLon = nextLon;
                    }
                }
                else
                {
                    patternKind = "rota paralela (creeping line)";
                    int nLegs = random.Next(5, 8); // 5 a 7 pernas
                    double legLen = 4.0 + (random.NextDouble() * 2.0); // 4 a 6 NM
                    double hAxis = random.Next(0, 36) * 10.0;
                    double hTrans = (hAxis + 90.0 + 360.0) % 360.0;

                    double currLat = datumLat;
                    double currLon = datumLon;

                    for (int i = 0; i < nLegs; i++)
                    {
                        double legHeading = (i % 2 == 0) ? hTrans : (hTrans + 180.0) % 360.0;
                        var (pEndLat, pEndLon) = PointFrom(currLat, currLon, legLen, legHeading);

                        legs.Add((currLat, currLon, pEndLat, pEndLon, legLen, legHeading));
                        patternDist += legLen;

                        points.Add(new WorkPoint
                        {
                            Ident = $"P{i + 1}",
                            Lat = pEndLat,
                            Lon = pEndLon
                        });

                        currLat = pEndLat;
                        currLon = pEndLon;

                        // Passo de avanço de 1 NM ao longo do eixo se não for a última perna
                        if (i < nLegs - 1)
                        {
                            var (stepLat, stepLon) = PointFrom(currLat, currLon, 1.0, hAxis);
                            patternDist += 1.0;
                            currLat = stepLat;
                            currLon = stepLon;
                        }
                    }
                }

                double totalDist = (2.0 * distDatum) + patternDist;
                if (totalDist < minRange || totalDist > maxRange || totalDist < 40 || totalDist > 250)
                {
                    continue;
                }

                totalDist = Math.Round(totalDist, 0);

                // Alvo numa perna >= 2, a 20-80% do comprimento, deslocado <= 0.15 NM da perna
                int targetLegIdx = random.Next(1, legs.Count); // index 1 = perna 2
                var chosenLeg = legs[targetLegIdx];
                double frac = 0.20 + (random.NextDouble() * 0.60);

                double onLegLat = chosenLeg.StartLat + (frac * (chosenLeg.EndLat - chosenLeg.StartLat));
                double onLegLon = chosenLeg.StartLon + (frac * (chosenLeg.EndLon - chosenLeg.StartLon));

                double offsetNm = (random.NextDouble() * 0.30) - 0.15; // -0.15 a +0.15 NM
                double offsetHeading = (chosenLeg.HeadingDeg + 90.0 + 360.0) % 360.0;
                var (targetLat, targetLon) = PointFrom(onLegLat, onLegLon, Math.Abs(offsetNm), offsetNm >= 0 ? offsetHeading : (offsetHeading + 180.0) % 360.0);

                string targetName = targetKinds[random.Next(targetKinds.Length)];

                int refElevFt = ResolveMaxReferenceElevationFt(
                    points.Select(p => (p.Lat, p.Lon)).Append((datumLat, datumLon)),
                    datumLat,
                    datumLon,
                    origin,
                    referenceAirports);
                string maxAltStr = FormatAltitudeFt(refElevFt + 1500);

                var contractData = new AerialWorkContractData
                {
                    Mode = "search",
                    Points = points,
                    PointRadiusNm = 0.5,
                    TargetLat = Math.Round(targetLat, 4),
                    TargetLon = Math.Round(targetLon, 4),
                    TargetRadiusNm = 0.3,
                    TargetName = targetName,
                    OrbitCenterLat = Math.Round(datumLat, 4),
                    OrbitCenterLon = Math.Round(datumLon, 4),
                    RefElevationFt = refElevFt,
                    MinAglFt = 0.0,
                    MaxAglFt = 1500.0,
                    MaxIasKt = 160.0
                };
                string contractJson = System.Text.Json.JsonSerializer.Serialize(contractData);

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["origin"] = origin.ICAO,
                    ["dest"] = origin.ICAO,
                    ["target_name"] = targetName,
                    ["pattern_kind"] = patternKind,
                    ["legs_count"] = points.Count.ToString(),
                    ["max_alt"] = maxAltStr,
                    ["max_speed"] = "160",
                    ["pax"] = paxCount.ToString(),
                    ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString("F0"),
                    ["distance_nm"] = totalDist.ToString("F0")
                };

                string fallbackTitle = $"Busca e Salvamento (SAR): {targetName}";
                string fallbackDesc = $"Operação de busca e salvamento visual ({patternKind}) visando localizar {targetName}. Mantenha altitude até {maxAltStr} ft MSL e velocidade até 160 kt durante a varredura com {paxCount} observador(es). Retorno a {origin.ICAO}.";

                var catalog = textCatalog ?? MissionTextCatalog.Default;
                string textKey = $"{sub.Id}:{variant}";
                var rendered = catalog.Templates.ContainsKey(textKey)
                    ? catalog.Render(textKey, random, values, fallbackTitle, fallbackDesc)
                    : catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

                return CreateMissionObjectSync(
                    origin, origin, totalDist, sub, paxCount, 0, cargoLbs,
                    random, referenceTime, payMultiplier, payTable,
                    requiredTouchAndGoes: 0,
                    overflyWaypoints: null,
                    titleOverride: rendered.Title,
                    descriptionOverride: rendered.Description,
                    destRunway: null,
                    contractData: contractJson);
            }

            return null;
        }

        public static Mission? CreateRoundTripMissionSync(
            Airport origin,
            Airport destAirport,
            double actualIdaDist,
            MissionDefinition sub,
            Random random,
            DateTime referenceTime,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            MissionTextCatalog? textCatalog = null,
            int paxCount = 3,
            double cargoLbs = 100,
            Runway? destRunway = null)
        {
            double totalDist = Math.Round(actualIdaDist * 2.0, 0);

            var stops = new List<StopPoint>
            {
                new()
                {
                    Icao = destAirport.ICAO,
                    Lat = destAirport.Latitude,
                    Lon = destAirport.Longitude,
                    ElevationFt = destAirport.ElevationFt
                }
            };

            var contractData = new MultiStopContractData
            {
                Stops = stops,
                StopMode = "full_stop",
                RequireNoRefuel = false,
                MinGroundMinutes = Math.Max(0, sub.MinGroundMinutes)
            };
            string contractJson = System.Text.Json.JsonSerializer.Serialize(contractData);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["origin"] = origin.ICAO,
                ["dest"] = destAirport.ICAO,
                ["stops_list"] = destAirport.ICAO,
                ["pax"] = paxCount.ToString(),
                ["cargo_lbs"] = Math.Round(cargoLbs, 0).ToString("F0"),
                ["distance_nm"] = totalDist.ToString("F0")
            };

            string fallbackTitle = $"Ronda Médica e Vacinação: {origin.ICAO} a {destAirport.ICAO}";
            string fallbackDesc = $"Transporte de equipe médica multidisciplinar ({paxCount} profissionais) e {cargoLbs:F0} lbs de insumos e caixas térmicas de vacinas de {origin.ICAO} até {destAirport.ICAO}. Parada completa no destino e retorno à base no mesmo dia.";

            var catalog = textCatalog ?? MissionTextCatalog.Default;
            var rendered = catalog.Render(sub.Id, random, values, fallbackTitle, fallbackDesc);

            return CreateMissionObjectSync(
                origin, origin, totalDist, sub, paxCount, 0, cargoLbs,
                random, referenceTime, payMultiplier, payTable,
                requiredTouchAndGoes: 0,
                overflyWaypoints: null,
                titleOverride: rendered.Title,
                descriptionOverride: rendered.Description,
                destRunway: destRunway,
                contractData: contractJson);
        }

        private static (double Lat, double Lon) PointFrom(double lat, double lon, double distanceNm, double headingDeg)
        {
            double rad = headingDeg * Math.PI / 180.0;
            double dLat = (distanceNm / 60.0) * Math.Cos(rad);
            double newLat = lat + dLat;
            double midLat = (lat + newLat) / 2.0;
            double cosLat = Math.Max(0.01, Math.Cos(midLat * Math.PI / 180.0));
            double dLon = (distanceNm / (60.0 * cosLat)) * Math.Sin(rad);
            return (Math.Round(newLat, 4), Math.Round(lon + dLon, 4));
        }

        public static string GetCardinalDirection(double headingDeg)
        {
            headingDeg = (headingDeg % 360.0 + 360.0) % 360.0;
            if (headingDeg >= 337.5 || headingDeg < 22.5) return "N";
            if (headingDeg < 67.5) return "NE";
            if (headingDeg < 112.5) return "E";
            if (headingDeg < 157.5) return "SE";
            if (headingDeg < 202.5) return "S";
            if (headingDeg < 247.5) return "SW";
            if (headingDeg < 292.5) return "W";
            return "NW";
        }

        private static readonly string[] s_instructionManeuvers =
        {
            "curvas de grande inclinação 45°",
            "estol com e sem motor",
            "voo lento",
            "planeio para pouso simulado",
            "curvas em S sobre referência"
        };

        public static string PickManeuvers(Random random)
        {
            var shuffled = s_instructionManeuvers.OrderBy(_ => random.Next()).ToList();
            int count = random.Next(2, 5);
            var picked = shuffled.Take(count).ToList();
            if (picked.Count == 2)
                return $"{picked[0]} e {picked[1]}";
            return $"{string.Join(", ", picked.Take(picked.Count - 1))} e {picked[^1]}";
        }

        public static string FormatPoiWithKind(TouristPoiInfo poi)
        {
            return poi.Kind.ToLowerInvariant() switch
            {
                "cachoeira" => $"a cachoeira {poi.Name}",
                "farol" => $"o farol {poi.Name}",
                "ponte" => $"a ponte {poi.Name}",
                "barragem" => $"a barragem {poi.Name}",
                "parque_nacional" => $"o parque nacional {poi.Name}",
                "reserva_natural" => $"a reserva natural {poi.Name}",
                "ilha" => $"a ilha {poi.Name}",
                "lago" => $"o lago {poi.Name}",
                "estadio" => $"o estádio {poi.Name}",
                "castelo" => $"o castelo {poi.Name}",
                "montanha" or "pico" => $"o pico {poi.Name}",
                "praia" => $"a praia {poi.Name}",
                _ => poi.Name
            };
        }

        public static string GetClientNameForKind(string kind)
        {
            return kind.ToLowerInvariant() switch
            {
                "barragem" or "lago" => "concessionária de energia e saneamento",
                "porto" or "ponte" => "autoridade portuária e de infraestrutura de transportes",
                "parque_nacional" or "reserva_natural" => "instituto ambiental",
                "ilha" or "praia" => "secretaria municipal de turismo",
                "estadio" => "empresa de engenharia e construtora",
                _ => "empresa de engenharia e geoprocessamento"
            };
        }

        private static TouristPoiInfo? PickWeightedPoi(IReadOnlyList<TouristPoiInfo> pois, Random random)
        {
            if (pois == null || pois.Count == 0) return null;
            double totalWeight = 0;
            for (int i = 0; i < pois.Count; i++) totalWeight += Math.Max(1, pois[i].Popularity);
            double roll = random.NextDouble() * totalWeight;
            double running = 0;
            for (int i = 0; i < pois.Count; i++)
            {
                running += Math.Max(1, pois[i].Popularity);
                if (roll <= running) return pois[i];
            }
            return pois[^1];
        }

        public static List<Mission> GenerateMissionsInMemory(
            Airport currentAirport,
            IReadOnlyList<Airport> allAirports,
            IHubDataService? hubService,
            Random random,
            DateTime referenceTime,
            int? countOverride = null,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            IReadOnlyList<Runway>? allRunways = null,
            IPlacesDataService? placesService = null,
            MissionTextCatalog? textCatalog = null,
            BoardCache? cache = null,
            DateTime? seasonDate = null,
            int? pilotLevel = null)
        {
            if (currentAirport == null) return new List<Mission>();
            if (currentAirport.Tier < 1 || currentAirport.Tier > 4)
                return new List<Mission>();

            hubService ??= new HubDataService();
            int targetCount = countOverride ?? MissionBoardSize.Average(currentAirport.Tier);

            IReadOnlyList<AirportCandidate> candidates;
            Runway? originRunway;
            IReadOnlySet<string> originTags;

            if (cache != null)
            {
                candidates = cache.GetOrCreateCandidates(allAirports, allRunways);
                originRunway = cache.GetRunway(currentAirport.ICAO);
                originTags = cache.GetOrComputeOriginTags(currentAirport, placesService);
            }
            else
            {
                Dictionary<string, Runway?> runwaysByIcao;
                if (allRunways != null && allRunways.Count > 0)
                {
                    runwaysByIcao = allRunways
                        .GroupBy(r => r.AirportIdent, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            g => g.Key,
                            g => g.OrderByDescending(r => !RunwaySurface.IsUnpaved(r.Surface)).ThenByDescending(r => r.LengthFt).FirstOrDefault(),
                            StringComparer.OrdinalIgnoreCase);
                }
                else
                {
                    runwaysByIcao = new Dictionary<string, Runway?>(StringComparer.OrdinalIgnoreCase);
                }

                originRunway = runwaysByIcao.GetValueOrDefault(currentAirport.ICAO);

                candidates = allAirports
                    .Select(a => new AirportCandidate(a, runwaysByIcao.GetValueOrDefault(a.ICAO)))
                    .ToList();

                originTags = MissionBoardCore.AugmentOriginTags(currentAirport, AirportProfileCatalog.Shared.TagsFor(currentAirport.ICAO), placesService);
            }

            return MissionBoardCore.GenerateBoard(
                currentAirport,
                candidates,
                originTags,
                icao => AirportProfileCatalog.Shared.TagsFor(icao),
                MissionCatalog.Shared,
                random,
                referenceTime,
                targetCount,
                payMultiplier,
                payTable,
                textCatalog,
                placesService,
                originRunway,
                cache,
                seasonDate: seasonDate,
                pilotLevel: pilotLevel);
        }

        public static bool IsDifficultRunway(Runway? runway)
        {
            if (runway == null) return false;
            return RunwaySurface.IsUnpaved(runway.Surface) || (runway.LengthFt > 0 && runway.LengthFt < 2500);
        }

        public double CalculateReward(
            double distance, 
            double payload, 
            double urgency, 
            string subId = "", 
            int paxCount = 0, 
            int originTier = 3, 
            int destTier = 3,
            Runway? destRunway = null)
        {
            bool? isDifficult = destRunway != null ? IsDifficultRunway(destRunway) : null;
            return CalculateReward(distance, payload, urgency, subId, paxCount, originTier, destTier, _random, PayMultiplier, PayTable, isDifficult);
        }

        public static double CalculateReward(
            double distance, 
            double payload, 
            double urgency, 
            string subId, 
            int paxCount, 
            int originTier, 
            int destTier, 
            Runway? destRunway,
            Random? random = null,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null)
        {
            bool? isDifficult = destRunway != null ? IsDifficultRunway(destRunway) : null;
            return CalculateReward(distance, payload, urgency, subId, paxCount, originTier, destTier, random, payMultiplier, payTable, isDifficult);
        }

        public static double CalculateReward(
            double distance, 
            double payload, 
            double urgency, 
            string subId, 
            int paxCount, 
            int originTier, 
            int destTier, 
            Random? random = null,
            double payMultiplier = 1.0,
            MissionPayTable? payTable = null,
            bool? isDifficultRunway = null)
        {
            payTable ??= MissionPayTable.Shared;
            var family = payTable.Resolve(subId);

            double effectivePax = family.PaxAtLeastOne ? Math.Max(1, paxCount) : paxCount;
            double ratePerMile = family.RatePerMile + (effectivePax * family.RatePerPaxMile);
            double baseFee = family.BaseFee + (effectivePax * family.BaseFeePerPax);
            double ratePerPayloadLb = family.RatePerPayloadLb;

            // 2. Base Bruta multiplicada pela Urgência da Missão
            double urgencyMultiplier = Math.Max(1.0, urgency);
            double grossBase = (baseFee + (distance * ratePerMile) + (payload * ratePerPayloadLb)) * urgencyMultiplier;

            // 3. Fator Econômico do Aeródromo de Origem
            double originFactor = originTier switch
            {
                1 => 1.20, // Hubs internacionais (maior poder aquisitivo e taxas de solo)
                2 => 1.08, // Regionais médios
                3 => 1.00, // Municipais (base)
                4 => 0.95, // Remotos rurais
                _ => 1.00
            };

            // 4. Adicional de Pista Desafiadora / Não Pavimentada (Bush Premium: +25% de taxa de risco)
            // Se houver informação de pista: não pavimentada ou maior pista < 2.500 ft; sem dado de pista: fallback no tier 4
            double bushBonus = isDifficultRunway.HasValue 
                ? (isDifficultRunway.Value ? 1.25 : 1.00) 
                : ((destTier == 4) ? 1.25 : 1.00);

            // 5. Flutuação de Mercado Orgânica (+/- 14% de variação estocástica realista)
            double marketSpread = 0.88 + ((random ?? new Random()).NextDouble() * 0.26);

            double finalReward = grossBase * originFactor * bushBonus * marketSpread * family.Scale * payMultiplier;

            return Math.Round(finalReward, 2);
        }

        public static double CalculateDistance(double lat1, double lon1, double lat2, double lon2)
        {
            var d1 = lat1 * (Math.PI / 180.0);
            var num1 = lon1 * (Math.PI / 180.0);
            var d2 = lat2 * (Math.PI / 180.0);
            var num2 = lon2 * (Math.PI / 180.0) - num1;
            var d3 = Math.Pow(Math.Sin((d2 - d1) / 2.0), 2.0) + Math.Cos(d1) * Math.Cos(d2) * Math.Pow(Math.Sin(num2 / 2.0), 2.0);
            return 6376500.0 * (2.0 * Math.Atan2(Math.Sqrt(d3), Math.Sqrt(1.0 - d3))) / 1852.0;
        }
    }
}
