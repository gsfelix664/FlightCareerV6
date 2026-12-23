using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class MarketSimulationTickTests
    {
        private sealed class FixedRandomSource : IRandomSource
        {
            private readonly double _value;
            public int Calls { get; private set; }

            public FixedRandomSource(double value) => _value = value;

            public double NextDouble()
            {
                Calls++;
                return _value;
            }
        }

        private sealed class DelegateRandomSource : IRandomSource
        {
            private readonly Func<double> _next;
            public DelegateRandomSource(Func<double> next) => _next = next;
            public double NextDouble() => _next();
        }

        private static DbContextOptions<AppDbContext> CreateSqliteOptions(string dbPath) =>
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

        private static AircraftType CreateType(string model, double price = 432_000.0, string type = "Geral", string fuel = "Avgas") =>
            new()
            {
                Id = Guid.NewGuid(),
                Model = model,
                Type = type,
                FuelType = fuel,
                PurchasePrice = price,
                FuelTankGallons = 50.0
            };

        private static MarketListing CreateNpcListing(
            AircraftType type,
            DateTime listedAtUtc,
            int year = 2010,
            double askingPrice = 300_000.0,
            int priceDrops = 0,
            DateTime? lastDropUtc = null)
        {
            double baseVal = AircraftValuation.CalculateBaseMarketValue(
                type, 80.0, 80.0, 80.0, 80.0, year, 1500.0, referenceYear: listedAtUtc.Year);

            return new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = type.Id,
                Prefix = "PT-TST",
                EngineCondition = 80.0,
                TiresCondition = 80.0,
                AirframeCondition = 80.0,
                AvionicsCondition = 80.0,
                AirframeHours = 1500.0,
                YearOfManufacture = year,
                BaseMarketValue = baseVal,
                AskingPrice = askingPrice,
                OriginalAskingPrice = askingPrice,
                PriceDropsCount = priceDrops,
                ListedAtUtc = listedAtUtc,
                LastPriceDropAtUtc = lastDropUtc,
                IsSold = false,
                IsPlayerOwned = false,
                CategoryBadge = "Monomotor"
            };
        }

        [Fact]
        public async Task UltimoTick_SobreviveAoReinicio()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_restart_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var startUtc = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
                var clock1 = new VirtualClock(startUtc);

                await using (var db1 = new AppDbContext(options))
                {
                    await db1.Database.EnsureCreatedAsync();
                    db1.AircraftTypes.Add(CreateType("C172SP G1000"));
                    await db1.SaveChangesAsync();

                    var service1 = new MarketSimulationService(db1, clock: clock1, random: new FixedRandomSource(0.5));
                    await service1.EnsureMarketInitializedAsync();

                    var savedState = await db1.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.NotNull(savedState.LastTickUtc);
                    Assert.Equal(startUtc, DateTime.SpecifyKind(savedState.LastTickUtc!.Value, DateTimeKind.Utc));
                }

                // Simula reinício do app 10 horas depois
                var clock2 = new VirtualClock(startUtc.AddHours(10));
                var rng2 = new FixedRandomSource(0.999);

                await using (var db2 = new AppDbContext(options))
                {
                    var service2 = new MarketSimulationService(db2, clock: clock2, random: rng2);
                    await service2.ProcessSimulationTicksAsync();

                    var savedState = await db2.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(startUtc.AddHours(10), DateTime.SpecifyKind(savedState.LastTickUtc!.Value, DateTimeKind.Utc));
                    // Estoque inicial de C172 = 7 anúncios (alvo 7.5 com amostra 0.5) com ListedAtUtc = startUtc - 48h (máx 58h em 10h, sem queda);
                    // cada hora faz 7 sorteios de venda + 1 sorteio de entrada do modelo = (7 + 1) * 10 = 80 chamadas.
                    Assert.Equal((7 + 1) * 10, rng2.Calls);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task AppFechado30Dias_SimulaSo72h()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_30d_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddDays(30); // 720 horas depois

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0 });

                    // 100 anúncios com ListedAtUtc = nowUtc - 71h: elegíveis em todas as 72 horas da janela [nowUtc-71h..nowUtc],
                    // atingindo no máximo 71h de idade (sem quedas de preço) -> exatamente 100 * 72 = 7200 chamadas se rodar só 72h.
                    for (int i = 0; i < 100; i++)
                    {
                        db.MarketListings.Add(CreateNpcListing(type, nowUtc.AddHours(-71), year: 2015));
                    }
                    await db.SaveChangesAsync();
                }

                var clock = new VirtualClock(nowUtc);
                var rng = new FixedRandomSource(0.999);

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: clock, random: rng);
                    await service.ProcessSimulationTicksAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(nowUtc, DateTime.SpecifyKind(state.LastTickUtc!.Value, DateTimeKind.Utc));

                    // 100 anúncios + 1 sorteio de entrada do modelo por hora x 72h = 7272 chamadas se rodar só 72h.
                    Assert.Equal((100 + 1) * 72, rng.Calls);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task MinutosQuebrados_SaoPreservados()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_mins_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
                var clock = new VirtualClock(t0.AddHours(2).AddMinutes(47));

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0 });
                    for (int i = 0; i < 100; i++)
                        db.MarketListings.Add(CreateNpcListing(type, t0.AddHours(-10), year: 2015));
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: clock, random: new FixedRandomSource(0.999));
                    await service.ProcessSimulationTicksAsync();

                    var state1 = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    // 2h47m decorridos -> avança exatamente 2h (12:00), preservando os 47 minutos
                    Assert.Equal(t0.AddHours(2), DateTime.SpecifyKind(state1.LastTickUtc!.Value, DateTimeKind.Utc));

                    // Avança mais 20 min -> total 1h07m desde 12:00 -> avança mais 1h (13:00)
                    clock.Advance(TimeSpan.FromMinutes(20));
                    await service.ProcessSimulationTicksAsync();

                    var state2 = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(t0.AddHours(3), DateTime.SpecifyKind(state2.LastTickUtc!.Value, DateTimeKind.Utc));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task RelogioVoltou_NaoSimulaERegravaAgora()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_back_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var futureTick = new DateTime(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
                var nowUtc = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
                Guid listingId;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = futureTick });

                    var listing = CreateNpcListing(type, nowUtc.AddHours(-10), year: 2015);
                    listingId = listing.Id;
                    db.MarketListings.Add(listing);
                    await db.SaveChangesAsync();
                }

                var clock = new VirtualClock(nowUtc);
                var rng = new FixedRandomSource(0.0); // se simulasse, venderia imediatamente

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: clock, random: rng);
                    await service.ProcessSimulationTicksAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(nowUtc, DateTime.SpecifyKind(state.LastTickUtc!.Value, DateTimeKind.Utc));

                    var listing = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == listingId);
                    Assert.False(listing.IsSold);
                    Assert.Equal(0, rng.Calls);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task AnuncioDoJogador_72h_PagaUmaVezSo()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_pay1_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(72);

                Guid pilotId = Guid.NewGuid();
                Guid aircraftId = Guid.NewGuid();
                Guid listingId = Guid.NewGuid();
                const double askingPrice = 200_000.0;
                const double initialBalance = 100_000.0;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);

                    var pilot = new Pilot
                    {
                        Id = pilotId,
                        Name = "Vendedor Teste",
                        CompanyName = "Aero Venda",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = initialBalance,
                        ActiveAircraftId = aircraftId
                    };
                    db.Pilots.Add(pilot);

                    db.PilotAircrafts.Add(new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-VND",
                        YearOfManufacture = 2015,
                        CurrentLocationICAO = "SBMT"
                    });

                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0 });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-VND",
                        YearOfManufacture = 2015,
                        BaseMarketValue = askingPrice,
                        AskingPrice = askingPrice,
                        OriginalAskingPrice = askingPrice,
                        ListedAtUtc = t0.AddHours(-1),
                        IsSold = false,
                        IsPlayerOwned = true,
                        PlayerAircraftId = aircraftId,
                        PilotId = pilotId,
                        CategoryBadge = "Monomotor"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new FixedRandomSource(0.0));

                    await service.ProcessSimulationTicksAsync();

                    var pilot = await db.Pilots.AsNoTracking().SingleAsync(p => p.Id == pilotId);
                    var transactions = await db.FinancialTransactions.AsNoTracking().Where(t => t.PilotId == pilotId).ToListAsync();
                    var aircraftExists = await db.PilotAircrafts.AnyAsync(a => a.Id == aircraftId);
                    var activeListingExists = await db.MarketListings.AnyAsync(l => l.Id == listingId && !l.IsSold);

                    Assert.Single(transactions);
                    Assert.Equal(Math.Round(askingPrice * 0.92, 2), transactions[0].Amount);
                    Assert.Equal(initialBalance + Math.Round(askingPrice * 0.92, 2), pilot.Balance);
                    Assert.False(aircraftExists);
                    Assert.Null(pilot.ActiveAircraftId);
                    Assert.False(activeListingExists);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task EntradasGraduais_72h_NaoSaltaPara95()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_repl_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(72);

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = MarketStockRules.Default.RulesVersion });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new SystemRandomSource(42));

                    await service.ProcessSimulationTicksAsync();

                    int activeCount = await db.MarketListings.CountAsync(l => !l.IsSold);
                    Assert.InRange(activeCount, 1, 20);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task Encalhados_RemovidosPorStaleFactorDoGrupo()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_enc_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(1);
                Guid treinoStaleId;
                Guid execKeepId;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var c172 = CreateType("C172SP G1000"); // treino: 4 * 24 * 3 = 288h
                    var cj4 = CreateType("Cessna Citation CJ4", 10_750_000, "Comercial", "Jet A-1"); // executivo: 10 * 24 * 3 = 720h
                    db.AircraftTypes.AddRange(c172, cj4);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = MarketStockRules.Default.RulesVersion });

                    // Ambos com 3 quedas e 400h (16,6 dias): remove só o de treino (288h), mantém o executivo (720h)
                    var treinoStale = CreateNpcListing(
                        c172,
                        nowUtc.AddHours(-400),
                        year: 2015,
                        priceDrops: 3,
                        lastDropUtc: nowUtc.AddDays(-5));
                    treinoStaleId = treinoStale.Id;

                    var execKeep = CreateNpcListing(
                        cj4,
                        nowUtc.AddHours(-400),
                        year: 2015,
                        priceDrops: 3,
                        lastDropUtc: nowUtc.AddDays(-5));
                    execKeepId = execKeep.Id;
                    execKeep.CategoryBadge = "Jato";

                    db.MarketListings.AddRange(treinoStale, execKeep);
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(nowUtc), random: new FixedRandomSource(0.999));
                    await service.ProcessSimulationTicksAsync();

                    Assert.False(await db.MarketListings.AnyAsync(l => l.Id == treinoStaleId));
                    Assert.True(await db.MarketListings.AnyAsync(l => l.Id == execKeepId && !l.IsSold));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task AnuncioCriadoDepoisDaHoraDoTick_NaoVendeNaquelaHora()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_future_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(3); // ticks em 11:00, 12:00 e 13:00

                Guid listingLaterSameRunId;
                Guid listingAfterLastTickId;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(type);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0 });

                    // Criado às 12:30: não deve vender às 11:00 nem às 12:00; só fica elegível às 13:00
                    var laterSameRun = CreateNpcListing(type, t0.AddHours(2).AddMinutes(30), year: 2015);
                    listingLaterSameRunId = laterSameRun.Id;
                    db.MarketListings.Add(laterSameRun);

                    // Criado às 13:30 (depois da última hora simulada 13:00): não deve ser vendido
                    var afterLastTick = CreateNpcListing(type, t0.AddHours(3).AddMinutes(30), year: 2015);
                    listingAfterLastTickId = afterLastTick.Id;
                    db.MarketListings.Add(afterLastTick);

                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new FixedRandomSource(0.0));

                    await service.ProcessSimulationTicksAsync();

                    var soldListing = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == listingLaterSameRunId);
                    var futureListing = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == listingAfterLastTickId);

                    Assert.True(soldListing.IsSold);
                    Assert.Equal(t0.AddHours(3), DateTime.SpecifyKind(soldListing.SoldAtUtc!.Value, DateTimeKind.Utc));
                    Assert.False(futureListing.IsSold);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public void FaixaDeProducao_TodosOsModelosDoCsvTemFaixa()
        {
            string csvPath = Path.Combine(AppContext.BaseDirectory, "CSV", "aircrafts.csv");
            Assert.True(File.Exists(csvPath), $"CSV não encontrado: {csvPath}");

            var models = File.ReadAllLines(csvPath)
                .Skip(1)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => l.Split(',')[0].Trim())
                .ToList();

            Assert.NotEmpty(models);

            var rules = AircraftValuationRules.LoadDefault();
            const int currentYear = 2026;

            foreach (var model in models)
            {
                Assert.True(
                    rules.ProductionYears.ContainsKey(model),
                    $"Modelo do aircrafts.csv sem faixa em productionYears: '{model}'.");

                var (first, last) = rules.ProductionRange(model, currentYear);
                Assert.True(first <= last, $"Faixa inválida para {model}: {first}..{last}");
                Assert.True(last <= currentYear, $"Last acima do ano atual para {model}: {last}");
            }

            Assert.Equal((2017, 2026), rules.ProductionRange("737 Max 8", currentYear));
            Assert.Equal((1977, 1985), rules.ProductionRange("Cessna C152", currentYear));
            Assert.Equal((1975, currentYear), rules.ProductionRange("Modelo Inexistente XYZ", currentYear));
            Assert.Equal((2020, 2020), rules.ProductionRange("ES30", 2020));
        }

        [Fact]
        public async Task AnuncioGerado_AnoDentroDaFaixa()
        {
            var models = new[]
            {
                "737 Max 8",
                "Cessna C152",
                "Piper J-3 Cub",
                "C172SP G1000",
                "A321",
                "Cessna 408 SkyCourier"
            };

            var rules = AircraftValuationRules.LoadDefault();
            var nowUtc = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

            foreach (var model in models)
            {
                string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_yr_{Guid.NewGuid():N}.db");
                try
                {
                    var options = CreateSqliteOptions(tempDb);
                    var (first, last) = rules.ProductionRange(model, nowUtc.Year);

                    await using (var db = new AppDbContext(options))
                    {
                        await db.Database.EnsureCreatedAsync();
                        db.AircraftTypes.Add(CreateType(model));
                        await db.SaveChangesAsync();

                        var service = new MarketSimulationService(
                            db,
                            clock: new VirtualClock(nowUtc),
                            random: new SystemRandomSource(12345));

                        await service.EnsureMarketInitializedAsync();

                        var years = await db.MarketListings
                            .AsNoTracking()
                            .Select(l => l.YearOfManufacture)
                            .ToListAsync();

                        Assert.NotEmpty(years);
                        Assert.All(years, y => Assert.InRange(y, first, last));
                    }

                    // Garante inclusão das pontas (min com 0.0, max com 0.999999999)
                    foreach (double extreme in new[] { 0.0, 0.999999999 })
                    {
                        string edgeDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_yre_{Guid.NewGuid():N}.db");
                        try
                        {
                            var edgeOptions = CreateSqliteOptions(edgeDb);
                            await using var dbEdge = new AppDbContext(edgeOptions);
                            await dbEdge.Database.EnsureCreatedAsync();
                            dbEdge.AircraftTypes.Add(CreateType(model));
                            await dbEdge.SaveChangesAsync();

                            var edgeService = new MarketSimulationService(
                                dbEdge,
                                clock: new VirtualClock(nowUtc),
                                random: new FixedRandomSource(extreme));

                            await edgeService.EnsureMarketInitializedAsync();
                            var edgeYears = await dbEdge.MarketListings
                                .AsNoTracking()
                                .Select(l => l.YearOfManufacture)
                                .Distinct()
                                .ToListAsync();

                            int expectedEdge = extreme == 0.0 ? first : last;
                            Assert.Contains(expectedEdge, edgeYears);
                        }
                        finally
                        {
                            SqliteConnection.ClearAllPools();
                            if (File.Exists(edgeDb)) File.Delete(edgeDb);
                        }
                    }
                }
                finally
                {
                    SqliteConnection.ClearAllPools();
                    if (File.Exists(tempDb)) File.Delete(tempDb);
                }
            }
        }

        [Fact]
        public async Task AnuncioNpcComAnoImpossivel_EAjustado_JogadorNao()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_clamp_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var nowUtc = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
                Guid npcId = Guid.NewGuid();
                Guid playerId = Guid.NewGuid();
                double oldBase;
                const double markup = 1.10;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var max8 = CreateType("737 Max 8", price: 121_600_000.0, type: "Comercial", fuel: "Jet A-1");
                    db.AircraftTypes.Add(max8);

                    var pilot = new Pilot
                    {
                        Id = Guid.NewGuid(),
                        Name = "Piloto 737",
                        CompanyName = "Aero 737",
                        InitialBaseICAO = "SBGR",
                        CurrentAirportICAO = "SBGR",
                        Balance = 1_000_000.0
                    };
                    db.Pilots.Add(pilot);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = nowUtc });

                    oldBase = AircraftValuation.CalculateBaseMarketValue(
                        max8, 80.0, 80.0, 80.0, 80.0, 1984, 2000.0, referenceYear: nowUtc.Year);
                    double asking = Math.Round(oldBase * markup, 2);

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = npcId,
                        AircraftTypeId = max8.Id,
                        Prefix = "PR-NPC",
                        EngineCondition = 80.0,
                        TiresCondition = 80.0,
                        AirframeCondition = 80.0,
                        AvionicsCondition = 80.0,
                        AirframeHours = 2000.0,
                        YearOfManufacture = 1984,
                        BaseMarketValue = oldBase,
                        AskingPrice = asking,
                        OriginalAskingPrice = asking,
                        ListedAtUtc = nowUtc,
                        IsSold = false,
                        IsPlayerOwned = false,
                        CategoryBadge = "Jato"
                    });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = playerId,
                        AircraftTypeId = max8.Id,
                        Prefix = "PR-PLY",
                        EngineCondition = 80.0,
                        TiresCondition = 80.0,
                        AirframeCondition = 80.0,
                        AvionicsCondition = 80.0,
                        AirframeHours = 2000.0,
                        YearOfManufacture = 1984,
                        BaseMarketValue = oldBase,
                        AskingPrice = asking,
                        OriginalAskingPrice = asking,
                        ListedAtUtc = nowUtc,
                        IsSold = false,
                        IsPlayerOwned = true,
                        PilotId = pilot.Id,
                        CategoryBadge = "Jato"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new FixedRandomSource(0.999));

                    await service.ProcessSimulationTicksAsync();

                    var npc = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == npcId);
                    var player = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == playerId);

                    Assert.Equal(2017, npc.YearOfManufacture);
                    Assert.True(npc.BaseMarketValue > oldBase);
                    Assert.Equal(markup, npc.AskingPrice / npc.BaseMarketValue, precision: 3);
                    Assert.Equal(markup, npc.OriginalAskingPrice / npc.BaseMarketValue, precision: 3);

                    Assert.Equal(1984, player.YearOfManufacture);
                    Assert.Equal(oldBase, player.BaseMarketValue);
                    Assert.Equal(Math.Round(oldBase * markup, 2), player.AskingPrice);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task BancoAntigo_SemMarketStates_Migra()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_mig_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    await db.Database.ExecuteSqlRawAsync("DROP TABLE MarketStates;");
                }

                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();
                    await db.EnsureSchemaUpdatedAsync();

                    db.AircraftTypes.Add(CreateType("C172SP G1000"));
                    await db.SaveChangesAsync();

                    var clock = new VirtualClock(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc));
                    var service = new MarketSimulationService(db, clock: clock, random: new FixedRandomSource(0.999));
                    await service.EnsureMarketInitializedAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1);
                    Assert.NotNull(state);
                    Assert.Equal(clock.UtcNow, DateTime.SpecifyKind(state!.LastTickUtc!.Value, DateTimeKind.Utc));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }
    }
}
