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
        private readonly AirportRegionLookup _regions = new();
        private static readonly SemaphoreSlim _simulationLock = new(1, 1);

        public MarketSimulationService(
            AppDbContext context,
            PartMigrationService? partMigrationService = null,
            IClock? clock = null,
            IRandomSource? random = null)
        {
            _context = context;
            _partMigrationService = partMigrationService;
            _clock = clock ?? SystemClock.Instance;
            _random = random ?? new SystemRandomSource();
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
                int activeCount = await _context.MarketListings.CountAsync(l => !l.IsSold);
                if (activeCount > 0)
                {
                    return;
                }

                var aircraftTypes = await _context.AircraftTypes.ToListAsync();
                if (aircraftTypes.Count == 0)
                {
                    return;
                }

                DateTime nowUtc = _clock.UtcNow;
                int targetCount = NextInt(90, 111); // entre 90 e 110
                var newListings = new List<MarketListing>();

                for (int i = 0; i < targetCount; i++)
                {
                    var type = aircraftTypes[NextInt(0, aircraftTypes.Count)];
                    var listing = CreateProceduralListing(type, nowUtc);
                    newListings.Add(listing);
                }

                await _context.MarketListings.AddRangeAsync(newListings);

                var marketState = await _context.MarketStates.FirstOrDefaultAsync(s => s.Id == 1);
                if (marketState == null)
                {
                    marketState = new MarketState { Id = 1, LastTickUtc = nowUtc };
                    _context.MarketStates.Add(marketState);
                }
                else
                {
                    marketState.LastTickUtc = nowUtc;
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

                var soldDuringRun = new List<MarketListing>();

                for (int h = 0; h < simulationHours; h++)
                {
                    DateTime tickUtc = lastTickUtc.AddHours(h + 1);

                    // 1. Saídas por Compra NPC
                    foreach (var listing in activeListings)
                    {
                        if (listing.IsSold || EnsureUtc(listing.ListedAtUtc) > tickUtc)
                        {
                            continue;
                        }

                        double asking = listing.AskingPrice > 0 ? listing.AskingPrice : 1.0;
                        double dealRatio = listing.BaseMarketValue / asking;

                        double baseChance = dealRatio switch
                        {
                            >= 1.15 => 0.08,    // 8% por hora
                            >= 0.95 => 0.025,   // 2.5% por hora
                            _ => 0.003          // 0.3% por hora
                        };

                        double categoryMultiplier = GetCategoryMultiplier(listing.CategoryBadge);
                        double finalChance = baseChance * categoryMultiplier;

                        if (_random.NextDouble() < finalChance)
                        {
                            listing.IsSold = true;
                            listing.SoldAtUtc = tickUtc;
                            soldDuringRun.Add(listing);

                            if (listing.IsPlayerOwned && listing.PilotId.HasValue)
                            {
                                var pilot = await _context.Pilots
                                    .Include(p => p.Hangar)
                                    .FirstOrDefaultAsync(p => p.Id == listing.PilotId.Value);

                                if (pilot != null)
                                {
                                    double netAmount = Math.Round(listing.AskingPrice * 0.92, 2); // 8% taxa da corretora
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

                                    if (listing.PlayerAircraftId.HasValue)
                                    {
                                        var pa = await _context.PilotAircrafts
                                            .FirstOrDefaultAsync(a => a.Id == listing.PlayerAircraftId.Value);

                                        if (pa != null && _context.Entry(pa).State != EntityState.Deleted)
                                        {
                                            if (pilot.ActiveAircraftId == pa.Id)
                                            {
                                                pilot.ActiveAircraftId = null;
                                            }
                                            _context.PilotAircrafts.Remove(pa);
                                        }
                                    }
                                }
                            }
                        }
                    }

                    activeListings.RemoveAll(l => l.IsSold);

                    // 2. Vendedores NPC Impacientes (Redução de Preço)
                    var removedInTick = new List<MarketListing>();
                    foreach (var listing in activeListings.Where(l => !l.IsPlayerOwned))
                    {
                        DateTime listedAtUtc = EnsureUtc(listing.ListedAtUtc);
                        if (listedAtUtc > tickUtc)
                        {
                            continue;
                        }

                        double ageHours = (tickUtc - listedAtUtc).TotalHours;

                        if (ageHours >= 72.0 && listing.PriceDropsCount < 3)
                        {
                            bool canDrop = listing.LastPriceDropAtUtc == null ||
                                           (tickUtc - EnsureUtc(listing.LastPriceDropAtUtc.Value)).TotalHours >= 24.0;

                            if (canDrop)
                            {
                                double dropPercent = 0.03 + (_random.NextDouble() * 0.04); // 3% a 7%
                                listing.AskingPrice = Math.Round(listing.AskingPrice * (1.0 - dropPercent), 2);
                                listing.PriceDropsCount++;
                                listing.LastPriceDropAtUtc = tickUtc;
                            }
                        }
                        else if (listing.PriceDropsCount >= 3 && ageHours >= 360.0) // 15 dias encalhado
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

                    // 3. Reposição de Estoque (Manter entre 95 e 110)
                    int currentActive = activeListings.Count;
                    if (currentActive < 95)
                    {
                        int targetCount = NextInt(95, 111);
                        int toAdd = targetCount - currentActive;
                        var replenishments = new List<MarketListing>(toAdd);
                        for (int i = 0; i < toAdd; i++)
                        {
                            var type = aircraftTypes[NextInt(0, aircraftTypes.Count)];
                            replenishments.Add(CreateProceduralListing(type, tickUtc));
                        }
                        await _context.MarketListings.AddRangeAsync(replenishments);
                        activeListings.AddRange(replenishments);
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

        public async Task<Dictionary<Guid, ListingLocation>> GetListingLocationsAsync(IReadOnlyCollection<MarketListing> listings)
        {
            await AssignNpcLocationsAsync(listings);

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
                    return new ListingLocation(airport.ICAO, airport.DisplayIdent, texts[airport.ICAO], airport.Latitude, airport.Longitude);
                });
        }

        /// <summary>
        /// Dá um aeroporto fixo, e a matrícula do país dele, aos anúncios do mercado que ainda não têm
        /// (novos e os de antes da coluna). O país sai pelo peso de aircraft_registrations.json, entre os que têm pista para o modelo.
        /// </summary>
        private async Task AssignNpcLocationsAsync(IReadOnlyCollection<MarketListing> listings)
        {
            var pending = listings.Where(l => !l.IsPlayerOwned && string.IsNullOrEmpty(l.LocationICAO)).ToList();
            if (pending.Count == 0) return;

            var registrations = AircraftRegistrations.Default;
            var countries = registrations.Countries.Select(c => c.Country).ToList();

            // CsvType preenchido = posição conferida com o airports.csv, de onde sai o estado
            var airports = await _context.Airports.AsNoTracking()
                .Where(a => a.IsInSimulator && !a.IsMilitary && a.Tier <= 3 && a.City != "" && countries.Contains(a.Country)
                    && (a.CsvType == "small_airport" || a.CsvType == "medium_airport" || a.CsvType == "large_airport"))
                .OrderBy(a => a.ICAO)
                .Select(a => new { a.ICAO, a.Country, a.LongestRunwayFt })
                .ToListAsync();
            if (airports.Count == 0) return;

            int longest = airports.Max(a => a.LongestRunwayFt);
            foreach (var listing in pending)
            {
                int needed = Math.Min(listing.AircraftType?.MinRunwayLength ?? 0, longest);
                var suitable = airports.Where(a => a.LongestRunwayFt >= needed).ToLookup(a => a.Country);

                string? home = registrations.CountryOfModel(listing.AircraftType?.Model);
                var available = home != null && suitable.Contains(home) ? new[] { home } : suitable.Select(g => g.Key);
                var country = registrations.Pick(available, _random);
                if (country == null) continue;

                var options = suitable[country.Country].ToList();
                listing.LocationICAO = options[NextInt(0, options.Count)].ICAO;
                listing.Prefix = await AircraftReRegistration.NewPrefixAsync(_context, country, _random);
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

        private MarketListing CreateProceduralListing(AircraftType type, DateTime referenceUtc)
        {
            double engine = NextInt(40, 101);
            double tires = NextInt(35, 101);
            double airframe = NextInt(50, 101);
            double avionics = NextInt(45, 101);

            var (firstYear, lastYear) = AircraftValuationRules.Default.ProductionRange(type.Model, referenceUtc.Year);
            int year = NextInt(firstYear, lastYear + 1);
            double hours = NextInt(120, 9500);

            double tbo = (type.FuelType?.Contains("JET", StringComparison.OrdinalIgnoreCase) == true ||
                          type.Type?.Contains("Turboprop", StringComparison.OrdinalIgnoreCase) == true) ? 900.0 : 500.0;
            double tsmo = Math.Round(_random.NextDouble() * Math.Min(tbo, hours % tbo == 0 ? tbo : hours % tbo), 1);

            double fuel = Math.Round(_random.NextDouble() * type.FuelTankGallons, 1);

            string incident = airframe switch
            {
                < 65 => "Histórico de pouso duro e substituição de longarina registrado em diário",
                < 80 => "Pequeno reparo estrutural de bordo de ataque registrado em caderneta",
                _ => "Sem histórico de incidentes estruturais"
            };

            double baseValue = AircraftValuation.CalculateBaseMarketValue(
                type, engine, tires, airframe, avionics, year, hours, referenceYear: referenceUtc.Year);

            // Variação de ágio/deságio (0.82 a 1.25)
            double markupRatio = 0.82 + (_random.NextDouble() * (1.25 - 0.82));
            double askingPrice = Math.Round(baseValue * markupRatio, 2);

            return new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = type.Id,
                AircraftType = type,
                Prefix = GeneratePrefix(),
                EngineCondition = engine,
                TiresCondition = tires,
                AirframeCondition = airframe,
                AvionicsCondition = avionics,
                AirframeHours = hours,
                YearOfManufacture = year,
                TboHours = tbo,
                TsmoHours = tsmo,
                StructuralIncidentHistory = incident,
                FuelAmount = fuel,
                BaseMarketValue = baseValue,
                AskingPrice = askingPrice,
                OriginalAskingPrice = askingPrice,
                PriceDropsCount = 0,
                ListedAtUtc = referenceUtc.AddHours(-NextInt(1, 120)),
                IsSold = false,
                SoldAtUtc = null,
                IsPlayerOwned = false,
                PlayerAircraftId = null,
                PilotId = null,
                CategoryBadge = DetermineCategoryBadge(type)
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
