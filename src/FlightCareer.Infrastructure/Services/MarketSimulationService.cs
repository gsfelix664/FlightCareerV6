using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Application.Interfaces;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.Infrastructure.Services
{
    public class MarketSimulationService : IMarketSimulationService
    {
        private readonly AppDbContext _context;
        private readonly PartMigrationService? _partMigrationService;
        private readonly IClock _clock;
        private readonly IRandomSource _random;
        private readonly MarketStockRules _stockRules;
        private readonly AirportRegionLookup _regions = new();
        private static readonly SemaphoreSlim _simulationLock = new(1, 1);

        public MarketSimulationService(
            AppDbContext context,
            PartMigrationService? partMigrationService = null,
            IClock? clock = null,
            IRandomSource? random = null,
            MarketStockRules? stockRules = null)
        {
            _context = context;
            _partMigrationService = partMigrationService;
            _clock = clock ?? SystemClock.Instance;
            _random = random ?? new SystemRandomSource();
            _stockRules = stockRules ?? MarketStockRules.Default;
        }

        public double CalculateBaseMarketValue(
            AircraftType type,
            double engineCond,
            double tiresCond,
            double airframeCond,
            double avionicsCond,
            int year,
            double airframeHours)
        {
            return AircraftValuation.CalculateBaseMarketValue(
                type,
                engineCond,
                tiresCond,
                airframeCond,
                avionicsCond,
                year,
                airframeHours,
                referenceYear: _clock.UtcNow.Year);
        }

        public async Task EnsureMarketInitializedAsync()
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            await _simulationLock.WaitAsync();
            try
            {
                var marketState = await _context.MarketStates.FirstOrDefaultAsync(s => s.Id == 1);
                var activeNpcListings = await _context.MarketListings
                    .Where(l => !l.IsSold && !l.IsPlayerOwned)
                    .ToListAsync();

                bool versionChanged = (marketState?.RulesVersion ?? 0) != _stockRules.RulesVersion;
                if (activeNpcListings.Count > 0 && !versionChanged)
                {
                    return;
                }

                var aircraftTypes = await _context.AircraftTypes.ToListAsync();
                if (aircraftTypes.Count == 0)
                {
                    return;
                }

                if (versionChanged && activeNpcListings.Count > 0)
                {
                    _context.MarketListings.RemoveRange(activeNpcListings);
                }

                DateTime nowUtc = _clock.UtcNow;
                var newListings = new List<MarketListing>();

                foreach (var type in aircraftTypes)
                {
                    string badge = DetermineCategoryBadge(type);
                    var group = _stockRules.ResolveGroup(type.Model, badge);
                    int count = MarketStockModel.SampleInitialStockCount(group.TargetPerModel, _random);

                    for (int i = 0; i < count; i++)
                    {
                        DateTime listedAtUtc = nowUtc.AddHours(-MarketStockModel.SampleInitialBackdateHours(group, _random));
                        newListings.Add(CreateProceduralListing(type, nowUtc, listedAtUtc, group, badge));
                    }
                }

                await _context.MarketListings.AddRangeAsync(newListings);

                if (marketState == null)
                {
                    marketState = new MarketState
                    {
                        Id = 1,
                        LastTickUtc = nowUtc,
                        RulesVersion = _stockRules.RulesVersion
                    };
                    _context.MarketStates.Add(marketState);
                }
                else
                {
                    marketState.RulesVersion = _stockRules.RulesVersion;
                    if (!marketState.LastTickUtc.HasValue)
                    {
                        marketState.LastTickUtc = nowUtc;
                    }
                }

                await _context.SaveChangesAsync();
            }
            finally
            {
                _simulationLock.Release();
            }
        }

        public async Task ProcessSimulationTicksAsync()
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            await _simulationLock.WaitAsync();
            try
            {
                await ReevaluateActiveNpcListingsAsync();

                DateTime nowUtc = _clock.UtcNow;
                var marketState = await _context.MarketStates.FirstOrDefaultAsync(s => s.Id == 1);
                if (marketState == null)
                {
                    marketState = new MarketState { Id = 1 };
                    _context.MarketStates.Add(marketState);
                }

                DateTime lastTickUtc = marketState.LastTickUtc.HasValue
                    ? EnsureUtc(marketState.LastTickUtc.Value)
                    : nowUtc.AddHours(-1);

                // Se o relógio do PC voltou no tempo, grava agora e sai sem simular
                if (lastTickUtc > nowUtc)
                {
                    marketState.LastTickUtc = nowUtc;
                    await _context.SaveChangesAsync();
                    return;
                }

                TimeSpan elapsed = nowUtc - lastTickUtc;
                // Limita o processamento acumulado a no máximo 72 horas (3 dias), evitando reset total do mercado ou travamento se o jogador ficar 30 dias sem abrir o app
                int simulationHours = (int)Math.Min(elapsed.TotalHours, 72);
                if (simulationHours < 1)
                {
                    return;
                }

                // Se o tempo decorrido exceder 72h (ex: jogador ficou semanas sem abrir o app),
                // alinha lastTickUtc para o limite da janela de 72h em relação a nowUtc,
                // garantindo que não fique eternamente atrasado e preserve os minutos quebrados.
                if (elapsed.TotalHours > 72)
                {
                    lastTickUtc = nowUtc.AddHours(-simulationHours);
                }

                var aircraftTypes = await _context.AircraftTypes.ToListAsync();
                if (aircraftTypes.Count == 0)
                {
                    marketState.LastTickUtc = lastTickUtc.AddHours(simulationHours);
                    await _context.SaveChangesAsync();
                    return;
                }

                var activeListings = await _context.MarketListings
                    .Include(l => l.AircraftType)
                    .Where(l => !l.IsSold)
                    .ToListAsync();

                // Corrige anúncios gravados com a categoria antiga
                foreach (var listing in activeListings.Where(l => l.AircraftType != null))
                    listing.CategoryBadge = DetermineCategoryBadge(listing.AircraftType!);

                var typeProfiles = aircraftTypes
                    .Select(t =>
                    {
                        string badge = DetermineCategoryBadge(t);
                        return (Type: t, Badge: badge, Group: _stockRules.ResolveGroup(t.Model, badge));
                    })
                    .ToList();
                var groupByTypeId = typeProfiles.ToDictionary(x => x.Type.Id, x => x.Group);

                var soldDuringRun = new List<MarketListing>();

                // Pré-carrega aeronaves e pilotos dos anúncios do jogador para evitar consulta ao banco dentro do laço horário
                var playerAircraftIds = activeListings
                    .Where(l => l.IsPlayerOwned && l.PlayerAircraftId.HasValue)
                    .Select(l => l.PlayerAircraftId!.Value)
                    .Distinct()
                    .ToList();
                var playerAircraftById = playerAircraftIds.Count > 0
                    ? await _context.PilotAircrafts
                        .Where(a => playerAircraftIds.Contains(a.Id))
                        .ToDictionaryAsync(a => a.Id)
                    : new Dictionary<Guid, PilotAircraft>();

                var playerPilotIds = activeListings
                    .Where(l => l.IsPlayerOwned && l.PilotId.HasValue)
                    .Select(l => l.PilotId!.Value)
                    .Distinct()
                    .ToList();
                var playerPilotById = playerPilotIds.Count > 0
                    ? await _context.Pilots
                        .Where(p => playerPilotIds.Contains(p.Id))
                        .ToDictionaryAsync(p => p.Id)
                    : new Dictionary<Guid, Pilot>();

                // Remove anúncios órfãos de piloto cujo avião já não existe ou está destruído
                // (preserva anúncios legados sem PlayerAircraftId usados por testes de reavaliação NPC)
                var orphanPlayerListings = activeListings
                    .Where(l => l.IsPlayerOwned && l.PlayerAircraftId.HasValue &&
                                (!playerAircraftById.TryGetValue(l.PlayerAircraftId.Value, out var pa) || InsuredHull.IsDestroyed(pa)))
                    .ToList();
                if (orphanPlayerListings.Count > 0)
                {
                    _context.MarketListings.RemoveRange(orphanPlayerListings);
                    foreach (var orphan in orphanPlayerListings)
                    {
                        activeListings.Remove(orphan);
                    }
                }

                for (int h = 0; h < simulationHours; h++)
                {
                    DateTime tickUtc = lastTickUtc.AddHours(h + 1);
                    var orphanedInTick = new HashSet<MarketListing>();

                    // 1. Saídas por Compra NPC
                    foreach (var listing in activeListings)
                    {
                        if (listing.IsSold || EnsureUtc(listing.ListedAtUtc) > tickUtc)
                        {
                            continue;
                        }

                        double finalChance;
                        if (listing.IsPlayerOwned)
                        {
                            double asking = listing.AskingPrice > 0 ? listing.AskingPrice : 1.0;
                            double dealRatio = listing.BaseMarketValue / asking;

                            double baseChance = dealRatio >= _stockRules.CheapRatio
                                ? MarketStockModel.PlayerCheapSaleChance
                                : dealRatio >= _stockRules.FairRatio
                                    ? MarketStockModel.PlayerFairSaleChance
                                    : MarketStockModel.PlayerExpensiveSaleChance;

                            double categoryMultiplier = GetCategoryMultiplier(listing.CategoryBadge);
                            finalChance = baseChance * categoryMultiplier;
                        }
                        else
                        {
                            var group = groupByTypeId.TryGetValue(listing.AircraftTypeId, out var resolvedGroup)
                                ? resolvedGroup
                                : _stockRules.ResolveGroup(listing.AircraftType?.Model, listing.CategoryBadge);
                            finalChance = MarketStockModel.SaleProbabilityPerHour(
                                listing.BaseMarketValue,
                                listing.AskingPrice,
                                group,
                                _stockRules);
                        }

                        if (_random.NextDouble() < finalChance)
                        {
                            if (listing.IsPlayerOwned)
                            {
                                if (!listing.PlayerAircraftId.HasValue ||
                                    !playerAircraftById.TryGetValue(listing.PlayerAircraftId.Value, out var pa) ||
                                    _context.Entry(pa).State == EntityState.Deleted ||
                                    InsuredHull.IsDestroyed(pa))
                                {
                                    _context.MarketListings.Remove(listing);
                                    orphanedInTick.Add(listing);
                                    continue;
                                }

                                listing.IsSold = true;
                                listing.SoldAtUtc = tickUtc;
                                soldDuringRun.Add(listing);

                                if (listing.PilotId.HasValue && playerPilotById.TryGetValue(listing.PilotId.Value, out var pilot))
                                {
                                    double netAmount = Math.Round(listing.AskingPrice * MarketStockModel.PlayerBrokerageNetFactor, 2); // 8% taxa da corretora
                                    pilot.Balance += netAmount;

                                    _context.FinancialTransactions.Add(new FinancialTransaction
                                    {
                                        Id = Guid.NewGuid(),
                                        PilotId = pilot.Id,
                                        Date = tickUtc.ToLocalTime(),
                                        Amount = netAmount,
                                        Type = TransactionType.Income,
                                        Category = "Venda de Aeronave",
                                        Description = $"Venda de Aeronave no Mercado: {listing.AircraftType?.Model ?? "Aeronave"} ({listing.Prefix})"
                                    });

                                    if (pilot.ActiveAircraftId == pa.Id)
                                    {
                                        pilot.ActiveAircraftId = null;
                                    }
                                    _context.PilotAircrafts.Remove(pa);
                                }
                            }
                            else
                            {
                                listing.IsSold = true;
                                listing.SoldAtUtc = tickUtc;
                                soldDuringRun.Add(listing);
                            }
                        }
                    }

                    activeListings.RemoveAll(l => l.IsSold || orphanedInTick.Contains(l));

                    // 2. Vendedores NPC Impacientes (Redução de Preço e Remoção por encalhe)
                    var removedInTick = new List<MarketListing>();
                    foreach (var listing in activeListings.Where(l => !l.IsPlayerOwned))
                    {
                        DateTime listedAtUtc = EnsureUtc(listing.ListedAtUtc);
                        if (listedAtUtc > tickUtc)
                        {
                            continue;
                        }

                        double ageHours = (tickUtc - listedAtUtc).TotalHours;
                        var group = groupByTypeId.TryGetValue(listing.AircraftTypeId, out var resolvedGroup)
                            ? resolvedGroup
                            : _stockRules.ResolveGroup(listing.AircraftType?.Model, listing.CategoryBadge);

                        if (ageHours >= MarketStockModel.FirstPriceDropAgeHours && listing.PriceDropsCount < MarketStockModel.MaxPriceDrops)
                        {
                            bool canDrop = listing.LastPriceDropAtUtc == null ||
                                           (tickUtc - EnsureUtc(listing.LastPriceDropAtUtc.Value)).TotalHours >= MarketStockModel.PriceDropCooldownHours;

                            if (canDrop)
                            {
                                double dropPercent = MarketStockModel.SamplePriceDropPercent(_random);
                                listing.AskingPrice = MarketStockModel.ApplyPriceDrop(
                                    listing.AskingPrice,
                                    listing.BaseMarketValue,
                                    dropPercent,
                                    _stockRules.MinPriceRatio);
                                listing.PriceDropsCount++;
                                listing.LastPriceDropAtUtc = tickUtc;
                            }
                        }
                        else if (listing.PriceDropsCount >= MarketStockModel.MaxPriceDrops &&
                                 ageHours >= MarketStockModel.StaleRemovalHours(group, _stockRules))
                        {
                            _context.MarketListings.Remove(listing);
                            removedInTick.Add(listing);
                        }
                    }

                    if (removedInTick.Count > 0)
                    {
                        foreach (var removed in removedInTick)
                        {
                            activeListings.Remove(removed);
                        }
                    }

                    // 3. Entradas graduais por modelo (no máximo uma por modelo por hora; anúncios do piloto não contam)
                    var npcCountByType = activeListings
                        .Where(l => !l.IsPlayerOwned && !l.IsSold)
                        .GroupBy(l => l.AircraftTypeId)
                        .ToDictionary(g => g.Key, g => g.Count());

                    foreach (var profile in typeProfiles)
                    {
                        int activeForModel = npcCountByType.GetValueOrDefault(profile.Type.Id, 0);
                        double arrivalChance = MarketStockModel.ArrivalProbabilityPerHour(activeForModel, profile.Group, _stockRules);
                        if (arrivalChance > 0.0 && _random.NextDouble() < arrivalChance)
                        {
                            var newListing = CreateProceduralListing(profile.Type, tickUtc, tickUtc, profile.Group, profile.Badge);
                            _context.MarketListings.Add(newListing);
                            activeListings.Add(newListing);
                        }
                    }
                }

                // 4. Limpeza de Fantasmas Antigos
                // Manter apenas até 5 aeronaves vendidas nas últimas 24h para exibição na UI; deletar vendidas mais antigas
                var cutoff24h = nowUtc.AddHours(-24);
                var dbSold = await _context.MarketListings
                    .Where(l => l.IsSold)
                    .ToListAsync();

                var allSold = dbSold
                    .Concat(soldDuringRun)
                    .GroupBy(l => l.Id)
                    .Select(g => g.First())
                    .ToList();

                var oldSold = allSold
                    .Where(l => l.SoldAtUtc == null || EnsureUtc(l.SoldAtUtc.Value) < cutoff24h)
                    .ToList();

                if (oldSold.Count > 0)
                {
                    _context.MarketListings.RemoveRange(oldSold);
                }

                var recentSold = allSold
                    .Where(l => l.SoldAtUtc != null && EnsureUtc(l.SoldAtUtc.Value) >= cutoff24h)
                    .OrderByDescending(l => EnsureUtc(l.SoldAtUtc!.Value))
                    .ToList();

                if (recentSold.Count > 5)
                {
                    var excessSold = recentSold.Skip(5).ToList();
                    _context.MarketListings.RemoveRange(excessSold);
                }

                // Avança o LastTickUtc apenas pelas horas inteiras consumidas (preserva os minutos quebrados para o próximo tick)
                marketState.LastTickUtc = lastTickUtc.AddHours(simulationHours);
                await _context.SaveChangesAsync();
            }
            finally
            {
                _simulationLock.Release();
            }
        }

        public async Task<List<MarketListing>> GetActiveListingsAsync()
        {
            return await _context.MarketListings
                .Include(l => l.AircraftType)
                .Where(l => !l.IsSold)
                .OrderBy(l => l.AskingPrice)
                .ToListAsync();
        }

        public async Task<List<MarketListing>> GetRecentlySoldListingsAsync(int count = 5)
        {
            var cutoff24h = _clock.UtcNow.AddHours(-24);
            return await _context.MarketListings
                .Include(l => l.AircraftType)
                .Where(l => l.IsSold && l.SoldAtUtc >= cutoff24h)
                .OrderByDescending(l => l.SoldAtUtc)
                .Take(count)
                .ToListAsync();
        }

        public async Task<Dictionary<Guid, ListingLocation>> GetListingLocationsAsync(IReadOnlyCollection<MarketListing> listings, string? pilotName = null)
        {
            await AssignNpcLocationsAsync(listings, pilotName);

            // Avião do piloto: vale onde ele está agora, não onde estava ao ser anunciado
            var playerIds = listings.Where(l => l.PlayerAircraftId != null).Select(l => l.PlayerAircraftId!.Value).ToList();
            var playerLocations = await _context.PilotAircrafts.AsNoTracking()
                .Where(a => playerIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.CurrentLocationICAO);

            var icaoByListing = new Dictionary<Guid, string>();
            foreach (var listing in listings)
            {
                string? icao = listing.PlayerAircraftId is Guid id ? playerLocations.GetValueOrDefault(id) : listing.LocationICAO;
                if (!string.IsNullOrWhiteSpace(icao)) icaoByListing[listing.Id] = icao;
            }

            var icaos = icaoByListing.Values.Distinct().ToList();
            var airports = (await _context.Airports.AsNoTracking().Where(a => icaos.Contains(a.ICAO)).ToListAsync())
                .DistinctBy(a => a.ICAO, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(a => a.ICAO, StringComparer.OrdinalIgnoreCase);
            var texts = await _regions.DescribeAsync(airports.Values);

            return icaoByListing
                .Where(p => airports.ContainsKey(p.Value))
                .ToDictionary(p => p.Key, p =>
                {
                    var airport = airports[p.Value];
                    return new ListingLocation(airport.ICAO, airport.DisplayIdent, texts[airport.ICAO], airport.Latitude, airport.Longitude, airport.Country);
                });
        }

        /// <summary>
        /// Dá um aeroporto fixo, e a matrícula do país dele, aos anúncios do mercado que ainda não têm
        /// (novos e os de antes da coluna). Favorece o país da base inicial do piloto informado, depois o continente e o resto do mundo;
        /// dentro do país, sorteia o tier do aeroporto (<c>tierShares</c>).
        /// </summary>
        private async Task AssignNpcLocationsAsync(IReadOnlyCollection<MarketListing> listings, string? pilotName)
        {
            var pending = listings.Where(l => !l.IsPlayerOwned && string.IsNullOrEmpty(l.LocationICAO)).ToList();
            if (pending.Count == 0) return;

            string? baseCountry = null;
            if (!string.IsNullOrWhiteSpace(pilotName))
            {
                baseCountry = await (from p in _context.Pilots.AsNoTracking()
                                     join a in _context.Airports.AsNoTracking() on p.InitialBaseICAO equals a.ICAO
                                     where p.Name == pilotName
                                     select a.Country).FirstOrDefaultAsync();
            }

            var registrations = AircraftRegistrations.Default;
            var countries = registrations.Countries.Select(c => c.Country).ToList();

            // CsvType preenchido = posição conferida com o airports.csv, de onde sai o estado
            var airports = await _context.Airports.AsNoTracking()
                .Where(a => a.IsInSimulator && !a.IsMilitary && a.Tier <= 3 && a.City != "" && countries.Contains(a.Country)
                    && (a.CsvType == "small_airport" || a.CsvType == "medium_airport" || a.CsvType == "large_airport"))
                .OrderBy(a => a.ICAO)
                .Select(a => new { a.ICAO, a.Country, a.Tier, a.LongestRunwayFt })
                .ToListAsync();
            if (airports.Count == 0) return;

            int longest = airports.Max(a => a.LongestRunwayFt);

            // 1. Sorteia o país de todos os pendentes como antes (inclusive os vendidos).
            var entries = new List<(MarketListing Listing, ILookup<string, (string ICAO, string Country, int Tier, int LongestRunwayFt)> Suitable, string? ModelHome, RegistrationCountry? Country)>(pending.Count);
            var airportRows = airports.Select(a => (a.ICAO, a.Country, a.Tier, a.LongestRunwayFt)).ToList();
            foreach (var listing in pending)
            {
                int needed = Math.Min(listing.AircraftType?.MinRunwayLength ?? 0, longest);
                var suitable = airportRows.Where(a => a.LongestRunwayFt >= needed).ToLookup(a => a.Country, StringComparer.OrdinalIgnoreCase);

                string? home = registrations.CountryOfModel(listing.AircraftType?.Model);
                var country = home != null && suitable.Contains(home)
                    ? registrations.Pick(new[] { home }, _random)
                    : MarketCountryPicker.Pick(suitable.Select(g => g.Key), baseCountry, registrations, _stockRules.CountryShares, _random);

                entries.Add((listing, suitable, home, country));
            }

            // 2. Aplica o mínimo por grupo no país da base antes de sortear tier, aeroporto e matrícula.
            if (!string.IsNullOrWhiteSpace(baseCountry) && registrations.For(baseCountry) is { } baseReg)
            {
                string ResolveGroupId(AircraftType? type, string? fallbackBadge)
                {
                    string badge = type != null ? DetermineCategoryBadge(type) : (fallbackBadge ?? string.Empty);
                    return _stockRules.ResolveGroup(type?.Model, badge).Id;
                }

                var existingInBase = await (from l in _context.MarketListings.AsNoTracking()
                                            join a in _context.Airports.AsNoTracking() on l.LocationICAO equals a.ICAO
                                            where !l.IsSold && !l.IsPlayerOwned
                                                  && l.LocationICAO != null && l.LocationICAO != ""
                                                  && a.Country == baseCountry
                                            select new { l.Id, l.AircraftType, l.CategoryBadge })
                    .ToListAsync();

                var existingCountByGroup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in existingInBase.DistinctBy(x => x.Id))
                {
                    string groupId = ResolveGroupId(row.AircraftType, row.CategoryBadge);
                    existingCountByGroup[groupId] = existingCountByGroup.GetValueOrDefault(groupId, 0) + 1;
                }

                var candidates = new List<HomeMinimumCandidate>();
                for (int i = 0; i < entries.Count; i++)
                {
                    var item = entries[i];
                    if (item.Listing.IsSold) continue;

                    if (string.Equals(item.Country?.Country, baseReg.Country, StringComparison.OrdinalIgnoreCase))
                    {
                        string groupId = ResolveGroupId(item.Listing.AircraftType, item.Listing.CategoryBadge);
                        existingCountByGroup[groupId] = existingCountByGroup.GetValueOrDefault(groupId, 0) + 1;
                        continue;
                    }

                    if (item.ModelHome != null) continue;
                    if (!item.Suitable.Contains(baseReg.Country)) continue;

                    candidates.Add(new HomeMinimumCandidate(i, ResolveGroupId(item.Listing.AircraftType, item.Listing.CategoryBadge)));
                }

                var minimumByGroup = _stockRules.Groups.ToDictionary(g => g.Id, g => g.HomeMinimum, StringComparer.OrdinalIgnoreCase);
                var promoted = MarketHomeMinimum.SelectPromotions(candidates, existingCountByGroup, minimumByGroup, _random);
                foreach (int idx in promoted)
                {
                    var item = entries[idx];
                    entries[idx] = (item.Listing, item.Suitable, item.ModelHome, baseReg);
                }
            }

            // 3. Sorteia tier, aeroporto e matrícula com o país final.
            foreach (var item in entries)
            {
                if (item.Country == null) continue;

                var options = item.Suitable[item.Country.Country].ToList();
                if (options.Count == 0) continue;

                int? tier = MarketTierPicker.Pick(options.Select(a => a.Tier), _stockRules.TierShares, _random);
                if (tier != null) options = options.Where(a => a.Tier == tier).ToList();
                item.Listing.LocationICAO = options[NextInt(0, options.Count)].ICAO;
                item.Listing.Prefix = await AircraftReRegistration.NewPrefixAsync(_context, item.Country, _random);
            }
            await _context.SaveChangesAsync();
        }

        public async Task<List<MarketListing>> GetPlayerActiveListingsAsync(string pilotName)
        {
            var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Name == pilotName);
            if (pilot == null) return new List<MarketListing>();

            return await _context.MarketListings
                .Include(l => l.AircraftType)
                .Where(l => l.PilotId == pilot.Id && !l.IsSold)
                .ToListAsync();
        }

        public async Task<(bool Success, string Message, PilotAircraft? Aircraft)> BuyMarketListingAsync(Guid marketListingId, string pilotName)
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            await _simulationLock.WaitAsync();
            try
            {
                var listing = await _context.MarketListings
                    .Include(l => l.AircraftType)
                    .FirstOrDefaultAsync(l => l.Id == marketListingId);

                if (listing == null)
                {
                    return (false, "Anúncio não encontrado.", null);
                }

                if (listing.IsSold)
                {
                    return (false, "Esta aeronave já foi vendida por outro comprador!", null);
                }

                var pilot = await _context.Pilots
                    .Include(p => p.Hangar)
                    .FirstOrDefaultAsync(p => p.Name == pilotName);

                if (pilot == null)
                {
                    return (false, "Piloto não encontrado.", null);
                }

                if (listing.IsPlayerOwned && listing.PilotId == pilot.Id)
                {
                    return (false, "Você não pode comprar sua própria aeronave anunciada.", null);
                }

                if (pilot.Balance < listing.AskingPrice)
                {
                    return (false, $"Saldo insuficiente. Você tem ${pilot.Balance:N2} e o valor é ${listing.AskingPrice:N2}.", null);
                }

                // 1. Deduzir saldo
                pilot.Balance -= listing.AskingPrice;

                // 2. Criar e adicionar aeronave ao hangar do comprador. Ela fica onde foi vendida: o piloto vai até lá buscar
                string? sellerLocation = listing.PlayerAircraftId is Guid soldAircraftId
                    ? await _context.PilotAircrafts.Where(a => a.Id == soldAircraftId).Select(a => a.CurrentLocationICAO).FirstOrDefaultAsync()
                    : listing.LocationICAO;
                string location = string.IsNullOrWhiteSpace(sellerLocation) ? pilot.CurrentAirportICAO : sellerLocation;

                var newAircraft = new PilotAircraft
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilot.Id,
                    AircraftTypeId = listing.AircraftTypeId,
                    PurchaseDate = _clock.Now,
                    YearOfManufacture = listing.YearOfManufacture,
                    Prefix = listing.Prefix,
                    EngineCondition = listing.EngineCondition,
                    TiresCondition = listing.TiresCondition,
                    AirframeCondition = listing.AirframeCondition,
                    AvionicsCondition = listing.AvionicsCondition,
                    CurrentAirframeHours = listing.AirframeHours,
                    LandingsCount = (int)Math.Round(listing.AirframeHours),
                    FuelAmount = listing.FuelAmount,
                    CurrentLocationICAO = location,
                    EngineTboRemainingHours = Math.Max(25.0, listing.TboHours - listing.TsmoHours),
                    PurchasePricePaid = listing.AskingPrice,
                    InsurancePlanId = FlightCareer.Domain.Economy.InsurancePolicy.BasicPlanId,
                    InsuranceExpirationDate = pilot.CareerClockUtc.AddDays(FlightCareer.Domain.Economy.InsuranceRules.Default.TermDays)
                };

                // Provisiona peças coerentes com o estado da aeronave comprada (F2.3 - Decisão 3)
                if (_partMigrationService != null && listing.AircraftType != null)
                {
                    var profile = await _context.AircraftLimitProfiles
                        .FirstOrDefaultAsync(p => p.AircraftTypeModel.ToLower() == listing.AircraftType.Model.ToLower());
                    var features = new List<string>();
                    int engineCount = 1;
                    if (profile != null)
                    {
                        try
                        {
                            features = System.Text.Json.JsonSerializer.Deserialize<List<string>>(profile.FeaturesJson) ?? new();
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Mercado] Falha ao deserializar FeaturesJson para perfil {profile.AircraftTypeModel}: {ex.Message}");
                        }
                        engineCount = profile.EngineCount;
                    }
                    _partMigrationService.ProvisionPurchasedAircraft(
                        newAircraft,
                        features,
                        engineCount,
                        listing.EngineCondition,
                        listing.TiresCondition,
                        listing.AirframeCondition,
                        listing.AvionicsCondition,
                        listing.TsmoHours);
                }

                _context.PilotAircrafts.Add(newAircraft);

                // 3. Registrar transação financeira de despesa para o comprador
                _context.FinancialTransactions.Add(new FinancialTransaction
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilot.Id,
                    Date = _clock.Now,
                    Amount = listing.AskingPrice,
                    Type = TransactionType.Expense,
                    Category = "Aeronave",
                    Description = $"Compra de Aeronave: {listing.AircraftType?.Model ?? "Aeronave"} ({listing.Prefix})"
                });

                // 4. Se pertencia a outro jogador, transferir recursos e remover do vendedor
                if (listing.IsPlayerOwned && listing.PilotId.HasValue)
                {
                    var seller = await _context.Pilots
                        .Include(p => p.Hangar)
                        .FirstOrDefaultAsync(p => p.Id == listing.PilotId.Value);

                    if (seller != null)
                    {
                        double netSellerAmount = Math.Round(listing.AskingPrice * 0.92, 2);
                        seller.Balance += netSellerAmount;

                        _context.FinancialTransactions.Add(new FinancialTransaction
                        {
                            Id = Guid.NewGuid(),
                            PilotId = seller.Id,
                            Date = _clock.Now,
                            Amount = netSellerAmount,
                            Type = TransactionType.Income,
                            Category = "Venda de Aeronave",
                            Description = $"Venda de Aeronave para Jogador: {listing.AircraftType?.Model ?? "Aeronave"} ({listing.Prefix})"
                        });

                        if (listing.PlayerAircraftId.HasValue)
                        {
                            var sellerAircraft = await _context.PilotAircrafts
                                .FirstOrDefaultAsync(a => a.Id == listing.PlayerAircraftId.Value);

                            if (sellerAircraft != null)
                            {
                                if (seller.ActiveAircraftId == sellerAircraft.Id)
                                {
                                    seller.ActiveAircraftId = null;
                                }
                                _context.PilotAircrafts.Remove(sellerAircraft);
                            }
                        }
                    }
                }

                // 5. Marcar listing como vendida
                listing.IsSold = true;
                listing.SoldAtUtc = _clock.UtcNow;

                await _context.SaveChangesAsync();

                string ident = (await _context.Airports.AsNoTracking().FirstOrDefaultAsync(a => a.ICAO == location))?.DisplayIdent ?? location;
                return (true, $"Aeronave {listing.Prefix} adquirida por ${listing.AskingPrice:N2}. Ela está em {ident}: no Hangar, defina-a para despacho para ir até lá.", newAircraft);
            }
            finally
            {
                _simulationLock.Release();
            }
        }

        public async Task<(bool Success, string Message, MarketListing? Listing)> ListPlayerAircraftAsync(Guid playerAircraftId, string pilotName, double askingPrice)
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            await _simulationLock.WaitAsync();
            try
            {
                var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Name == pilotName);
                if (pilot == null)
                {
                    return (false, "Piloto não encontrado.", null);
                }

                var aircraft = await _context.PilotAircrafts
                    .Include(a => a.AircraftType)
                    .FirstOrDefaultAsync(a => a.Id == playerAircraftId);

                if (aircraft == null || aircraft.AircraftType == null)
                {
                    return (false, "Aeronave não encontrada no hangar.", null);
                }

                if (aircraft.PilotId != pilot.Id)
                {
                    return (false, "Esta aeronave não pertence ao piloto.", null);
                }

                if (InsuredHull.IsDestroyed(aircraft))
                {
                    return (false, "Aeronave destruída não pode ser anunciada. Acione o seguro ou descarte-a no Hangar.", null);
                }

                var existingListing = await _context.MarketListings
                    .FirstOrDefaultAsync(l => l.PlayerAircraftId == playerAircraftId && !l.IsSold);

                if (existingListing != null)
                {
                    return (false, "Esta aeronave já possui um anúncio ativo no mercado.", null);
                }

                int year = FlightCareer.Domain.Economy.AircraftValuation.ResolveYear(aircraft);
                double baseVal = CalculateBaseMarketValue(
                    aircraft.AircraftType,
                    aircraft.EngineCondition,
                    aircraft.TiresCondition,
                    aircraft.AirframeCondition,
                    aircraft.AvionicsCondition,
                    year,
                    aircraft.CurrentAirframeHours);

                double finalAskingPrice = askingPrice > 0 ? askingPrice : baseVal;

                var listing = new MarketListing
                {
                    Id = Guid.NewGuid(),
                    AircraftTypeId = aircraft.AircraftTypeId,
                    Prefix = aircraft.Prefix,
                    EngineCondition = aircraft.EngineCondition,
                    TiresCondition = aircraft.TiresCondition,
                    AirframeCondition = aircraft.AirframeCondition,
                    AvionicsCondition = aircraft.AvionicsCondition,
                    AirframeHours = aircraft.CurrentAirframeHours,
                    YearOfManufacture = year,
                    TboHours = (aircraft.AircraftType.FuelType?.Contains("JET", StringComparison.OrdinalIgnoreCase) == true ||
                                aircraft.AircraftType.Type?.Contains("Turboprop", StringComparison.OrdinalIgnoreCase) == true) ? 900.0 : 500.0,
                    TsmoHours = Math.Max(0, ((aircraft.AircraftType.FuelType?.Contains("JET", StringComparison.OrdinalIgnoreCase) == true ||
                                              aircraft.AircraftType.Type?.Contains("Turboprop", StringComparison.OrdinalIgnoreCase) == true) ? 900.0 : 500.0) - aircraft.EngineTboRemainingHours),
                    StructuralIncidentHistory = "Aeronave operada pela frota da companhia",
                    FuelAmount = aircraft.FuelAmount,
                    BaseMarketValue = baseVal,
                    AskingPrice = finalAskingPrice,
                    OriginalAskingPrice = finalAskingPrice,
                    PriceDropsCount = 0,
                    ListedAtUtc = _clock.UtcNow,
                    IsSold = false,
                    IsPlayerOwned = true,
                    PlayerAircraftId = playerAircraftId,
                    PilotId = pilot.Id,
                    CategoryBadge = DetermineCategoryBadge(aircraft.AircraftType)
                };

                _context.MarketListings.Add(listing);
                await _context.SaveChangesAsync();

                return (true, $"Aeronave {aircraft.Prefix} anunciada no mercado com sucesso!", listing);
            }
            finally
            {
                _simulationLock.Release();
            }
        }

        public async Task<(bool Success, string Message)> CancelPlayerListingAsync(Guid marketListingId, string pilotName)
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            await _simulationLock.WaitAsync();
            try
            {
                var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Name == pilotName);
                if (pilot == null)
                {
                    return (false, "Piloto não encontrado.");
                }

                var listing = await _context.MarketListings.FirstOrDefaultAsync(l => l.Id == marketListingId);
                if (listing == null)
                {
                    return (false, "Anúncio não encontrado.");
                }

                if (listing.PilotId != pilot.Id)
                {
                    return (false, "Você não tem permissão para cancelar este anúncio.");
                }

                if (listing.IsSold)
                {
                    return (false, "A aeronave já foi vendida e não pode ser cancelada.");
                }

                _context.MarketListings.Remove(listing);
                await _context.SaveChangesAsync();

                return (true, "Anúncio cancelado com sucesso. A aeronave permanece em seu hangar.");
            }
            finally
            {
                _simulationLock.Release();
            }
        }

        private async Task ReevaluateActiveNpcListingsAsync()
        {
            var npcListings = await _context.MarketListings
                .Include(l => l.AircraftType)
                .Where(l => !l.IsSold && !l.IsPlayerOwned)
                .ToListAsync();

            int currentYear = _clock.UtcNow.Year;
            var rules = AircraftValuationRules.Default;
            bool anyChanged = false;

            foreach (var listing in npcListings)
            {
                if (listing.AircraftType == null)
                    continue;

                var (firstYear, lastYear) = rules.ProductionRange(listing.AircraftType.Model, currentYear);
                int clampedYear = Math.Clamp(listing.YearOfManufacture, firstYear, lastYear);
                if (clampedYear != listing.YearOfManufacture)
                {
                    listing.YearOfManufacture = clampedYear;
                    anyChanged = true;
                }

                if (listing.BaseMarketValue <= 0.0)
                    continue;

                double newBase = AircraftValuation.CalculateBaseMarketValue(
                    listing.AircraftType,
                    listing.EngineCondition,
                    listing.TiresCondition,
                    listing.AirframeCondition,
                    listing.AvionicsCondition,
                    listing.YearOfManufacture,
                    listing.AirframeHours,
                    referenceYear: currentYear);

                if (Math.Abs(newBase - listing.BaseMarketValue) / listing.BaseMarketValue > 0.01)
                {
                    double ratio = newBase / listing.BaseMarketValue;
                    listing.AskingPrice = Math.Round(listing.AskingPrice * ratio, 2);
                    listing.OriginalAskingPrice = Math.Round(listing.OriginalAskingPrice * ratio, 2);
                    listing.BaseMarketValue = newBase;
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                await _context.SaveChangesAsync();
            }
        }

        private MarketListing CreateProceduralListing(
            AircraftType type,
            DateTime referenceUtc,
            DateTime listedAtUtc,
            MarketStockGroup group,
            string categoryBadge)
        {
            var (firstYear, lastYear) = AircraftValuationRules.Default.ProductionRange(type.Model, referenceUtc.Year);
            int year = NextInt(firstYear, lastYear + 1);

            double tbo = (type.FuelType?.Contains("JET", StringComparison.OrdinalIgnoreCase) == true ||
                          type.Type?.Contains("Turboprop", StringComparison.OrdinalIgnoreCase) == true)
                ? MarketStockModel.TurbineTboHours
                : MarketStockModel.PistonTboHours;

            var condition = MarketStockModel.GenerateCoherentCondition(year, referenceUtc.Year, tbo, group, _random);

            double fuel = Math.Round(_random.NextDouble() * type.FuelTankGallons, 1);

            string incident = condition.AirframeCondition switch
            {
                < 65 => "Histórico de pouso duro e substituição de longarina registrado em diário",
                < 80 => "Pequeno reparo estrutural de bordo de ataque registrado em caderneta",
                _ => "Sem histórico de incidentes estruturais"
            };

            double baseValue = AircraftValuation.CalculateBaseMarketValue(
                type,
                condition.EngineCondition,
                condition.TiresCondition,
                condition.AirframeCondition,
                condition.AvionicsCondition,
                year,
                condition.AirframeHours,
                referenceYear: referenceUtc.Year);

            double markupRatio = MarketStockModel.SampleMarkupRatio(_stockRules, _random);
            double askingPrice = Math.Round(baseValue * markupRatio, 2);

            return new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = type.Id,
                AircraftType = type,
                Prefix = GeneratePrefix(),
                LocationICAO = null,
                EngineCondition = condition.EngineCondition,
                TiresCondition = condition.TiresCondition,
                AirframeCondition = condition.AirframeCondition,
                AvionicsCondition = condition.AvionicsCondition,
                AirframeHours = condition.AirframeHours,
                YearOfManufacture = year,
                TboHours = tbo,
                TsmoHours = condition.TsmoHours,
                StructuralIncidentHistory = incident,
                FuelAmount = fuel,
                BaseMarketValue = baseValue,
                AskingPrice = askingPrice,
                OriginalAskingPrice = askingPrice,
                PriceDropsCount = 0,
                ListedAtUtc = listedAtUtc,
                IsSold = false,
                SoldAtUtc = null,
                IsPlayerOwned = false,
                PlayerAircraftId = null,
                PilotId = null,
                CategoryBadge = categoryBadge
            };
        }

        // Categoria pelo tipo de motor do perfil da aeronave (antes a velocidade jogava TBM/A400M em "Jato")
        private static string DetermineCategoryBadge(AircraftType type) => MarketCategoryClassifier.Classify(type);

        private double GetCategoryMultiplier(string categoryBadge)
        {
            if (string.IsNullOrWhiteSpace(categoryBadge)) return 1.0;

            if (categoryBadge.Contains("Monomotor", StringComparison.OrdinalIgnoreCase) ||
                categoryBadge.Contains("STOL", StringComparison.OrdinalIgnoreCase))
            {
                return 1.3;
            }

            if (categoryBadge.Contains("Bimotor", StringComparison.OrdinalIgnoreCase))
            {
                return 1.0;
            }

            if (categoryBadge.Contains("Turboélice", StringComparison.OrdinalIgnoreCase))
            {
                return 0.8;
            }

            if (categoryBadge.Contains("Jato", StringComparison.OrdinalIgnoreCase))
            {
                return 0.6;
            }

            return 1.0;
        }

        private string GeneratePrefix()
        {
            string[] brPrefixes = { "PP-", "PT-", "PR-", "PS-" };
            string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            string letters = new string(Enumerable.Repeat(chars, 3).Select(s => s[NextInt(0, s.Length)]).ToArray());
            return brPrefixes[NextInt(0, brPrefixes.Length)] + letters;
        }

        private int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                return minInclusive;

            double sample = _random.NextDouble();
            if (double.IsNaN(sample) || sample <= 0.0)
                return minInclusive;
            if (sample >= 1.0)
                return maxExclusive - 1;

            int range = maxExclusive - minInclusive;
            int offset = (int)(sample * range);
            if (offset >= range)
                offset = range - 1;

            return minInclusive + offset;
        }

        private static DateTime EnsureUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}
