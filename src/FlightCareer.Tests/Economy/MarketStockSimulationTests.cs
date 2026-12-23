using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
using Xunit.Abstractions;

namespace FlightCareer.Tests.Economy
{
    public class MarketStockSimulationTests
    {
        private readonly ITestOutputHelper _output;

        public MarketStockSimulationTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private sealed class FixedRandomSource : IRandomSource
        {
            private readonly double _value;
            public FixedRandomSource(double value) => _value = value;
            public double NextDouble() => _value;
        }

        private static DbContextOptions<AppDbContext> CreateSqliteOptions(string dbPath) =>
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

        private static List<AircraftType> LoadCatalogTypes()
        {
            string csvPath = Path.Combine(AppContext.BaseDirectory, "CSV", "aircrafts.csv");
            if (!File.Exists(csvPath))
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "FlightCareer.Infrastructure")))
                {
                    dir = dir.Parent;
                }

                csvPath = Path.Combine(dir!.FullName, "FlightCareer.Infrastructure", "CSV", "aircrafts.csv");
            }

            var list = new List<AircraftType>();
            foreach (var line in File.ReadAllLines(csvPath).Skip(1))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cols = line.Split(',');
                list.Add(new AircraftType
                {
                    Id = Guid.NewGuid(),
                    Model = cols[0].Trim(),
                    Type = cols[1].Trim(),
                    PurchasePrice = double.Parse(cols[2].Trim(), CultureInfo.InvariantCulture),
                    FuelTankGallons = double.Parse(cols[3].Trim(), CultureInfo.InvariantCulture),
                    MinRunwayLength = int.Parse(cols[9].Trim(), CultureInfo.InvariantCulture),
                    FuelType = cols[10].Trim()
                });
            }

            return list;
        }

        private static AircraftType CreateType(
            string model,
            double price = 432_000.0,
            string type = "Geral",
            string fuel = "Avgas",
            int minRunway = 1600) =>
            new()
            {
                Id = Guid.NewGuid(),
                Model = model,
                Type = type,
                FuelType = fuel,
                PurchasePrice = price,
                FuelTankGallons = 50.0,
                MinRunwayLength = minRunway
            };

        [Fact]
        public async Task NoventaDias_EstoquePorGrupoPertoDoAlvo()
        {
            var sw = Stopwatch.StartNew();
            var rules = MarketStockRules.LoadDefault();
            var catalog = LoadCatalogTypes();
            Assert.Equal(46, catalog.Count);

            var groupByModel = catalog.ToDictionary(
                t => t.Model,
                t => rules.ResolveGroup(t.Model, MarketCategoryClassifier.Classify(t)).Id,
                StringComparer.OrdinalIgnoreCase);

            var treinoModels = rules.Groups.Single(g => g.Id == "treino").Models;
            const int seeds = 10;
            const int totalDays = 90;
            const int warmupDays = 30;
            const int measuredDays = totalDays - warmupDays;

            var groupDaySum = rules.Groups.ToDictionary(g => g.Id, _ => 0.0, StringComparer.OrdinalIgnoreCase);
            var treinoAvailableDays = treinoModels.ToDictionary(m => m, _ => 0, StringComparer.OrdinalIgnoreCase);
            double totalSum = 0.0;
            double jetSum = 0.0;
            var jetGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "executivo",
                "corredor_unico",
                "fuselagem_larga"
            };

            for (int s = 0; s < seeds; s++)
            {
                int seed = 1000 + (s * 73);
                await using var conn = new SqliteConnection("Data Source=:memory:");
                await conn.OpenAsync();

                var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
                var startUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
                var clock = new VirtualClock(startUtc);

                await using var db = new AppDbContext(options);
                await db.Database.EnsureCreatedAsync();
                db.AircraftTypes.AddRange(catalog);
                await db.SaveChangesAsync();

                var service = new MarketSimulationService(db, clock: clock, random: new SystemRandomSource(seed), stockRules: rules);
                await service.EnsureMarketInitializedAsync();

                for (int day = 1; day <= totalDays; day++)
                {
                    clock.Advance(TimeSpan.FromHours(24));
                    await service.ProcessSimulationTicksAsync();

                    if (day <= warmupDays) continue;

                    var active = await db.MarketListings
                        .AsNoTracking()
                        .Where(l => !l.IsSold && !l.IsPlayerOwned)
                        .Select(l => l.AircraftTypeId)
                        .ToListAsync();

                    var modelByTypeId = catalog.ToDictionary(t => t.Id, t => t.Model);
                    var countByGroup = rules.Groups.ToDictionary(g => g.Id, _ => 0, StringComparer.OrdinalIgnoreCase);
                    var modelsPresent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var typeId in active)
                    {
                        var model = modelByTypeId[typeId];
                        modelsPresent.Add(model);
                        countByGroup[groupByModel[model]]++;
                    }

                    totalSum += active.Count;
                    foreach (var g in rules.Groups)
                    {
                        groupDaySum[g.Id] += countByGroup[g.Id];
                        if (jetGroups.Contains(g.Id))
                        {
                            jetSum += countByGroup[g.Id];
                        }
                    }

                    foreach (var tm in treinoModels)
                    {
                        if (modelsPresent.Contains(tm))
                        {
                            treinoAvailableDays[tm]++;
                        }
                    }
                }
            }

            sw.Stop();
            double samples = seeds * measuredDays;
            double avgTotal = totalSum / samples;
            double jetPct = (jetSum / totalSum) * 100.0;

            var sb = new StringBuilder();
            sb.AppendLine($"Simulação 90 dias ({seeds} sementes, {measuredDays} dias medidos/semente) concluída em {sw.Elapsed.TotalSeconds:F2}s");
            sb.AppendLine("| Grupo | Modelos | Alvo | Média | Desvio |");
            sb.AppendLine("|---|---:|---:|---:|---:|");
            foreach (var g in rules.Groups)
            {
                double target = g.TargetPerModel * g.Models.Count;
                double avg = groupDaySum[g.Id] / samples;
                double devPct = target > 0 ? ((avg - target) / target) * 100.0 : 0.0;
                sb.AppendLine($"| {g.Id} | {g.Models.Count} | {target:F1} | {avg:F2} | {devPct:+0.0;-0.0;0.0}% |");
            }

            sb.AppendLine($"Total médio: {avgTotal:F2} | Jatos: {jetPct:F1}%");
            double minTreinoAvailPct = treinoAvailableDays.Values.Min() / samples * 100.0;
            sb.AppendLine($"Menor disponibilidade em treino: {minTreinoAvailPct:F2}%");
            _output.WriteLine(sb.ToString());

            Assert.InRange(avgTotal, 135.0, 159.0);
            Assert.InRange(jetPct, 9.0, 17.0);

            foreach (var groupId in new[] { "treino", "desempenho", "bimotor", "turboelice" })
            {
                var g = rules.Groups.Single(x => x.Id == groupId);
                double target = g.TargetPerModel * g.Models.Count;
                double avg = groupDaySum[groupId] / samples;
                double dev = Math.Abs(avg - target) / target;
                Assert.True(dev <= 0.15, $"Grupo {groupId} fora de ±15%: média {avg:F2} vs alvo {target:F2}");
            }

            foreach (var tm in treinoModels)
            {
                double availPct = treinoAvailableDays[tm] / samples * 100.0;
                Assert.True(availPct >= 98.0, $"Modelo de treino '{tm}' disponível em apenas {availPct:F2}% dos dias");
            }

        }

        [Fact]
        public async Task Entradas_SaoGraduais()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_grad_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(1);
                var rules = MarketStockRules.LoadDefault();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    db.AircraftTypes.AddRange(LoadCatalogTypes());
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = rules.RulesVersion });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new FixedRandomSource(0.0), // força entrada em todo modelo com taxa > 0
                        stockRules: rules);

                    await service.ProcessSimulationTicksAsync();

                    var added = await db.MarketListings.AsNoTracking().Where(l => !l.IsSold).ToListAsync();
                    Assert.Equal(46, added.Count);
                    Assert.All(added.GroupBy(l => l.AircraftTypeId), g => Assert.Single(g));
                    Assert.All(added, l => Assert.Equal(nowUtc, DateTime.SpecifyKind(l.ListedAtUtc, DateTimeKind.Utc)));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task QuedaDePreco_NaoPassaDoPiso()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_floor_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(1);
                var rules = MarketStockRules.LoadDefault();
                Guid nearFloorId = Guid.NewGuid();
                Guid belowFloorId = Guid.NewGuid();
                double baseValue = 100_000.0;
                double belowFloorPrice = 75_000.0;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var c172 = CreateType("C172SP G1000");
                    db.AircraftTypes.Add(c172);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = rules.RulesVersion });

                    baseValue = AircraftValuation.CalculateBaseMarketValue(c172, 80, 80, 80, 80, 2015, 1000, referenceYear: nowUtc.Year);
                    belowFloorPrice = Math.Round(baseValue * 0.75, 2);

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = nearFloorId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-FL1",
                        EngineCondition = 80,
                        TiresCondition = 80,
                        AirframeCondition = 80,
                        AvionicsCondition = 80,
                        AirframeHours = 1000,
                        YearOfManufacture = 2015,
                        BaseMarketValue = baseValue,
                        AskingPrice = Math.Round(baseValue * 0.83, 2),
                        OriginalAskingPrice = Math.Round(baseValue * 0.83, 2),
                        PriceDropsCount = 0,
                        ListedAtUtc = nowUtc.AddHours(-72),
                        CategoryBadge = "Monomotor Pistão"
                    });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = belowFloorId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-FL2",
                        EngineCondition = 80,
                        TiresCondition = 80,
                        AirframeCondition = 80,
                        AvionicsCondition = 80,
                        AirframeHours = 1000,
                        YearOfManufacture = 2015,
                        BaseMarketValue = baseValue,
                        AskingPrice = belowFloorPrice,
                        OriginalAskingPrice = belowFloorPrice,
                        PriceDropsCount = 0,
                        ListedAtUtc = nowUtc.AddHours(-72),
                        CategoryBadge = "Monomotor Pistão"
                    });

                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(
                        db,
                        clock: new VirtualClock(nowUtc),
                        random: new FixedRandomSource(0.999), // sem venda, maior queda (7%)
                        stockRules: rules);

                    await service.ProcessSimulationTicksAsync();

                    var nearFloor = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == nearFloorId);
                    var belowFloor = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == belowFloorId);

                    double floor = Math.Round(baseValue * rules.MinPriceRatio, 2);
                    Assert.Equal(floor, nearFloor.AskingPrice);
                    Assert.Equal(1, nearFloor.PriceDropsCount);

                    Assert.Equal(belowFloorPrice, belowFloor.AskingPrice);
                    Assert.Equal(1, belowFloor.PriceDropsCount);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task CompraERevendaImediata_NaoDaLucro()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
            var clock = new VirtualClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
            var rules = MarketStockRules.LoadDefault();

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            db.AircraftTypes.AddRange(LoadCatalogTypes());
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, clock: clock, random: new SystemRandomSource(777), stockRules: rules);
            await service.EnsureMarketInitializedAsync();

            for (int day = 0; day < 20; day++)
            {
                clock.Advance(TimeSpan.FromHours(24));
                await service.ProcessSimulationTicksAsync();

                var npcs = await db.MarketListings
                    .AsNoTracking()
                    .Where(l => !l.IsSold && !l.IsPlayerOwned)
                    .ToListAsync();

                Assert.NotEmpty(npcs);
                foreach (var l in npcs)
                {
                    double instantNet = AircraftValuation.InstantSaleNet(l.BaseMarketValue);
                    Assert.True(
                        l.AskingPrice > instantNet,
                        $"Arbitragem detectada: {l.Prefix} Asking={l.AskingPrice:F2} <= InstantNet={instantNet:F2} (Base={l.BaseMarketValue:F2})");
                }
            }
        }

        [Fact]
        public async Task VersaoNova_RefazEstoqueUmaVez()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_ver_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var nowUtc = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
                Guid playerListingId = Guid.NewGuid();
                Guid soldListingId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var c172 = CreateType("C172SP G1000");
                    var a320 = CreateType("A320neo", 110_600_000, "Comercial", "Jet A-1", 6500);
                    db.AircraftTypes.AddRange(c172, a320);

                    var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto", CurrentAirportICAO = "SBMT" };
                    db.Pilots.Add(pilot);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = nowUtc.AddHours(-2), RulesVersion = 0 });

                    for (int i = 0; i < 44; i++)
                    {
                        db.MarketListings.Add(new MarketListing
                        {
                            Id = Guid.NewGuid(),
                            AircraftTypeId = a320.Id,
                            Prefix = $"PT-J{i:00}",
                            BaseMarketValue = 50_000_000,
                            AskingPrice = 50_000_000,
                            OriginalAskingPrice = 50_000_000,
                            ListedAtUtc = nowUtc.AddHours(-10),
                            IsSold = false,
                            IsPlayerOwned = false,
                            CategoryBadge = "Jato"
                        });
                    }

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = playerListingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-MEU",
                        BaseMarketValue = 300_000,
                        AskingPrice = 300_000,
                        OriginalAskingPrice = 300_000,
                        ListedAtUtc = nowUtc.AddHours(-5),
                        IsSold = false,
                        IsPlayerOwned = true,
                        PilotId = pilot.Id,
                        CategoryBadge = "Monomotor Pistão"
                    });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = soldListingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-VND",
                        BaseMarketValue = 300_000,
                        AskingPrice = 300_000,
                        OriginalAskingPrice = 300_000,
                        ListedAtUtc = nowUtc.AddHours(-20),
                        SoldAtUtc = nowUtc.AddHours(-1),
                        IsSold = true,
                        IsPlayerOwned = false,
                        CategoryBadge = "Monomotor Pistão"
                    });

                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(nowUtc), random: new SystemRandomSource(123));
                    await service.EnsureMarketInitializedAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(MarketStockRules.Default.RulesVersion, state.RulesVersion);

                    Assert.True(await db.MarketListings.AnyAsync(l => l.Id == playerListingId && !l.IsSold));
                    Assert.True(await db.MarketListings.AnyAsync(l => l.Id == soldListingId && l.IsSold));

                    var activeAfterFirst = await db.MarketListings
                        .AsNoTracking()
                        .Where(l => !l.IsSold)
                        .Select(l => l.Id)
                        .OrderBy(id => id)
                        .ToListAsync();

                    // C172 (treino, alvo 7.5 → 7 ou 8) + A320neo (corredor_unico, alvo 1.5 → 1 ou 2) + 1 anúncio do piloto
                    var activeModels = await db.MarketListings
                        .AsNoTracking()
                        .Where(l => !l.IsSold && !l.IsPlayerOwned)
                        .Select(l => l.AircraftType!.Model)
                        .ToListAsync();
                    Assert.InRange(activeModels.Count(m => m == "C172SP G1000"), 7, 8);
                    Assert.InRange(activeModels.Count(m => m == "A320neo"), 1, 2);
                    Assert.Equal(activeModels.Count + 1, activeAfterFirst.Count);

                    await service.EnsureMarketInitializedAsync();

                    var activeAfterSecond = await db.MarketListings
                        .AsNoTracking()
                        .Where(l => !l.IsSold)
                        .Select(l => l.Id)
                        .OrderBy(id => id)
                        .ToListAsync();

                    Assert.Equal(activeAfterFirst, activeAfterSecond);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task VersaoNova_AnunciosGanhamAeroportoEMatricula()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_loc_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(2);

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    db.AircraftTypes.AddRange(
                        CreateType("C172SP G1000"),
                        CreateType("A321", 129_500_000, "Comercial", "Jet A-1", 7200));

                    db.Airports.AddRange(
                        new Airport
                        {
                            Id = Guid.NewGuid(),
                            ICAO = "SBGR",
                            Name = "Guarulhos",
                            City = "São Paulo",
                            Country = "BR",
                            Tier = 1,
                            IsInSimulator = true,
                            IsMilitary = false,
                            LongestRunwayFt = 12139,
                            CsvType = "large_airport"
                        },
                        new Airport
                        {
                            Id = Guid.NewGuid(),
                            ICAO = "KMIA",
                            Name = "Miami Intl",
                            City = "Miami",
                            Country = "US",
                            Tier = 1,
                            IsInSimulator = true,
                            IsMilitary = false,
                            LongestRunwayFt = 13016,
                            CsvType = "large_airport"
                        });

                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = 0 });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(nowUtc), random: new SystemRandomSource(99));
                    await service.EnsureMarketInitializedAsync();
                    await service.ProcessSimulationTicksAsync();
                    var active = await service.GetActiveListingsAsync();
                    var locations = await service.GetListingLocationsAsync(active);

                    var countryByIcao = await db.Airports.AsNoTracking().ToDictionaryAsync(a => a.ICAO, a => a.Country);
                    var npcs = await db.MarketListings.AsNoTracking().Where(l => !l.IsSold && !l.IsPlayerOwned).ToListAsync();

                    Assert.NotEmpty(npcs);
                    foreach (var npc in npcs)
                    {
                        Assert.False(string.IsNullOrWhiteSpace(npc.LocationICAO));
                        Assert.True(locations.ContainsKey(npc.Id));
                        string country = countryByIcao[npc.LocationICAO!];
                        Assert.True(
                            AircraftRegistrations.Default.For(country)!.Matches(npc.Prefix),
                            $"Matrícula '{npc.Prefix}' não casa com o país '{country}' do aeroporto '{npc.LocationICAO}'.");
                    }
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task VersaoNova_NaoAvancaLastTick()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_tick_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var nowUtc = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
                var oldTick = nowUtc.AddHours(-10);

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    db.AircraftTypes.Add(CreateType("C172SP G1000"));
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = oldTick, RulesVersion = 0 });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(nowUtc), random: new SystemRandomSource(1));
                    await service.EnsureMarketInitializedAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(oldTick, DateTime.SpecifyKind(state.LastTickUtc!.Value, DateTimeKind.Utc));
                    Assert.Equal(MarketStockRules.Default.RulesVersion, state.RulesVersion);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Theory]
        [InlineData(0.0324, true)]
        [InlineData(0.0326, false)]
        public async Task AviaoDoPiloto_ChanceDeVendaNaoMudou(double sample, bool expectedSold)
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_pil_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
                var nowUtc = t0.AddHours(1);
                Guid listingId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var c172 = CreateType("C172SP G1000");
                    var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto Venda", Balance = 10_000, CurrentAirportICAO = "SBMT" };
                    var aircraft = new PilotAircraft { Id = Guid.NewGuid(), PilotId = pilot.Id, AircraftTypeId = c172.Id, Prefix = "PT-OWN", CurrentLocationICAO = "SBMT" };

                    db.AircraftTypes.Add(c172);
                    db.Pilots.Add(pilot);
                    db.PilotAircrafts.Add(aircraft);
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = MarketStockRules.Default.RulesVersion });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-OWN",
                        YearOfManufacture = 2015,
                        BaseMarketValue = 300_000,
                        AskingPrice = 300_000,
                        OriginalAskingPrice = 300_000,
                        ListedAtUtc = t0.AddHours(-1),
                        IsSold = false,
                        IsPlayerOwned = true,
                        PlayerAircraftId = aircraft.Id,
                        PilotId = pilot.Id,
                        CategoryBadge = "Monomotor Pistão"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(nowUtc), random: new FixedRandomSource(sample));
                    await service.ProcessSimulationTicksAsync();

                    var listing = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == listingId);
                    Assert.Equal(expectedSold, listing.IsSold);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task BancoAntigo_GanhaRulesVersion()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_oldver_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    await db.Database.ExecuteSqlRawAsync("DROP TABLE MarketStates;");
                    await db.Database.ExecuteSqlRawAsync("CREATE TABLE MarketStates (Id INTEGER PRIMARY KEY, LastTickUtc TEXT NULL);");
                    await db.Database.ExecuteSqlRawAsync("INSERT INTO MarketStates (Id, LastTickUtc) VALUES (1, '2026-12-20T10:00:00Z');");
                }

                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();
                    await db.EnsureSchemaUpdatedAsync();

                    var state = await db.MarketStates.AsNoTracking().SingleAsync(s => s.Id == 1);
                    Assert.Equal(0, state.RulesVersion);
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
