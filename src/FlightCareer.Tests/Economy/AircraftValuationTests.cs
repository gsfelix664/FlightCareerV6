using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class AircraftValuationTests
    {
        private const int RefYear = 2026;
        private static readonly AircraftValuationRules Rules = AircraftValuationRules.LoadDefault();

        [Theory]
        [InlineData(2026, 1.0)]
        [InlineData(2021, 0.77)]
        [InlineData(2016, 0.61)]
        [InlineData(2006, 0.47)]
        [InlineData(1979, 0.224)]
        [InlineData(1950, 0.20)]
        [InlineData(2030, 1.0)]
        [InlineData(2011, 0.54)]
        public void AgeFactor_ModeloEmLinha_InterpolaCurvaEConsideraLimites(int year, double expected)
        {
            double actual = Rules.AgeFactor("Cessna 172", year, RefYear);
            Assert.Equal(expected, actual, precision: 6);
        }

        [Fact]
        public void TableValue_C172_1979()
        {
            var c172 = new AircraftType { Model = "Cessna 172", PurchasePrice = 432_000.0 };
            double value = AircraftValuation.TableValue(c172, 1979, referenceYear: RefYear);
            Assert.Equal(96_768.0, value);
        }

        [Fact]
        public void TableValue_ForaDeLinha()
        {
            var c152 = new AircraftType { Model = "cessna c152", PurchasePrice = 60_000.0 };
            double value = AircraftValuation.TableValue(c152, 1980, referenceYear: RefYear);
            Assert.Equal(60_000.0, value);
        }

        [Fact]
        public void BaseMarketValue_AplicaEstado()
        {
            var type = new AircraftType { Model = "Cirrus SR22", PurchasePrice = 1_000_000.0 };
            double value = AircraftValuation.CalculateBaseMarketValue(
                type, 80.0, 80.0, 80.0, 80.0, 2006, 1500.0, referenceYear: RefYear);
            Assert.Equal(376_000.0, value);
        }

        [Fact]
        public void ResolveYear_UsaAnoGravadoOuPadraoPorModelo()
        {
            var withYear = new PilotAircraft
            {
                YearOfManufacture = 1987,
                AircraftType = new AircraftType { Model = "Cessna 172" }
            };
            var c152Zero = new PilotAircraft
            {
                YearOfManufacture = 0,
                AircraftType = new AircraftType { Model = "Cessna C152" }
            };
            var otherZero = new PilotAircraft
            {
                YearOfManufacture = 0,
                AircraftType = new AircraftType { Model = "Cessna 172" }
            };

            Assert.Equal(1987, AircraftValuation.ResolveYear(withYear));
            Assert.Equal(1980, AircraftValuation.ResolveYear(c152Zero));
            Assert.Equal(2012, AircraftValuation.ResolveYear(otherZero));
        }

        [Fact]
        public void Json_IgualAoFallback()
        {
            string jsonPath = Path.Combine(AppContext.BaseDirectory, "Data", "aircraft_valuation.json");
            Assert.True(File.Exists(jsonPath), $"Arquivo não encontrado: {jsonPath}");

            var fromJson = AircraftValuationRules.LoadFromJson(File.ReadAllText(jsonPath));
            var fallback = AircraftValuationRules.CreateFallback();

            Assert.Equal(fallback.AgeCurve, fromJson.AgeCurve);
            Assert.Equal(fallback.InstantSaleRate, fromJson.InstantSaleRate);
            Assert.Equal(fallback.DefaultYear, fromJson.DefaultYear);
            Assert.Equal(fallback.OutOfProductionDefaultYear, fromJson.OutOfProductionDefaultYear);
            Assert.Equal(
                fallback.OutOfProductionModels.OrderBy(m => m, StringComparer.OrdinalIgnoreCase),
                fromJson.OutOfProductionModels.OrderBy(m => m, StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
            Assert.Equal(fallback.ProductionYears.Count, fromJson.ProductionYears.Count);
            foreach (var (model, expectedRange) in fallback.ProductionYears)
            {
                Assert.True(fromJson.ProductionYears.TryGetValue(model, out var actualRange), $"Modelo ausente no JSON: {model}");
                Assert.Equal(expectedRange, actualRange);
            }
        }

        [Fact]
        public void InstantSaleNet_Retorna80PorCento()
        {
            Assert.Equal(80_000.0, AircraftValuation.InstantSaleNet(100_000.0));
        }

        [Fact]
        public async Task CompraAnuncio1987_GravaAnoEMantemAvaliacao()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_val_buy_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite($"Data Source={tempDb}")
                    .Options;

                var listingId = Guid.NewGuid();
                double expectedBaseValue;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();

                    var c172 = new AircraftType
                    {
                        Id = Guid.NewGuid(),
                        Model = "Cessna 172",
                        Type = "Monomotor",
                        FuelType = "AVGAS",
                        PurchasePrice = 432_000.0
                    };
                    db.AircraftTypes.Add(c172);
                    db.Pilots.Add(new Pilot
                    {
                        Id = Guid.NewGuid(),
                        Name = "Comprador Ano",
                        CompanyName = "Aero Ano",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 500_000.0,
                        CareerClockUtc = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc)
                    });

                    expectedBaseValue = AircraftValuation.CalculateBaseMarketValue(
                        c172, 75.0, 80.0, 85.0, 70.0, 1987, 3200.0);

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-ANO",
                        EngineCondition = 75.0,
                        TiresCondition = 80.0,
                        AirframeCondition = 85.0,
                        AvionicsCondition = 70.0,
                        AirframeHours = 3200.0,
                        YearOfManufacture = 1987,
                        FuelAmount = 25.0,
                        BaseMarketValue = expectedBaseValue,
                        AskingPrice = expectedBaseValue,
                        OriginalAskingPrice = expectedBaseValue,
                        CategoryBadge = "Monomotor"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var market = new MarketSimulationService(db);
                    var (success, message, bought) = await market.BuyMarketListingAsync(listingId, "Comprador Ano");

                    Assert.True(success, message);
                    Assert.NotNull(bought);
                    Assert.Equal(1987, bought!.YearOfManufacture);

                    var persisted = await db.PilotAircrafts
                        .Include(a => a.AircraftType)
                        .SingleAsync(a => a.Id == bought.Id);

                    Assert.Equal(1987, persisted.YearOfManufacture);

                    double resaleBaseValue = AircraftValuation.CalculateBaseMarketValue(
                        persisted.AircraftType,
                        persisted.EngineCondition,
                        persisted.TiresCondition,
                        persisted.AirframeCondition,
                        persisted.AvionicsCondition,
                        AircraftValuation.ResolveYear(persisted),
                        persisted.CurrentAirframeHours);

                    Assert.Equal(expectedBaseValue, resaleBaseValue);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task BancoAntigo_SemColunaYearOfManufacture_MigraEAtualizaParaZero()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_val_mig_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite($"Data Source={tempDb}")
                    .Options;

                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE PilotAircrafts DROP COLUMN YearOfManufacture;");

                    var c152 = new AircraftType
                    {
                        Id = Guid.NewGuid(),
                        Model = "Cessna C152",
                        Type = "Geral",
                        FuelType = "AVGAS",
                        PurchasePrice = 60_000.0
                    };
                    db.AircraftTypes.Add(c152);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Antigo",
                        CompanyName = "Aero Antiga",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 10_000.0
                    });
                    await db.SaveChangesAsync();

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO PilotAircrafts (Id, PilotId, AircraftTypeId, PurchaseDate, CurrentAirframeHours, Prefix, EngineCondition, TiresCondition, AirframeCondition, AvionicsCondition, LandingsCount, FuelAmount, CurrentLocationICAO, EngineTboRemainingHours, HoursUntilNext50hInspection, HoursUntilNext100hInspection, HoursUntilNext500hInspection, MagnetosCondition, OilCondition, IsInterdicted, InterdictionReason, Configuration) " +
                        "VALUES ({0}, {1}, {2}, '2026-01-01', 100, 'PT-OLD', 100, 100, 100, 100, 50, 15, 'SBMT', 500, 12, 25, 125, 100, 100, 0, '', 'Passageiro')",
                        aircraftId, pilotId, c152.Id);
                }

                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();
                    await db.EnsureSchemaUpdatedAsync();

                    var ac = await db.PilotAircrafts.SingleAsync(a => a.Id == aircraftId);
                    Assert.Equal(0, ac.YearOfManufacture);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task ReavaliacaoAnunciosNpc_ReescalaNpcIdempotente_NaoTocaAnuncioDoJogador()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_val_reval_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite($"Data Source={tempDb}")
                    .Options;

                var npcListingId = Guid.NewGuid();
                var playerListingId = Guid.NewGuid();
                double expectedNewBase;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();

                    // Consome eventual janela pendente em _lastTickUtc antes de popular o banco de teste (evita dependência da ordem dos testes)
                    await new MarketSimulationService(db).ProcessSimulationTicksAsync();

                    var c172 = new AircraftType
                    {
                        Id = Guid.NewGuid(),
                        Model = "Cessna 172",
                        Type = "Monomotor",
                        FuelType = "AVGAS",
                        PurchasePrice = 432_000.0
                    };
                    var pilot = new Pilot
                    {
                        Id = Guid.NewGuid(),
                        Name = "Dono Anuncio",
                        CompanyName = "Aero Teste",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 100_000.0
                    };
                    db.AircraftTypes.Add(c172);
                    db.Pilots.Add(pilot);

                    expectedNewBase = AircraftValuation.CalculateBaseMarketValue(
                        c172, 80.0, 80.0, 80.0, 80.0, 1979, 2000.0);

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = npcListingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-NPC",
                        EngineCondition = 80.0,
                        TiresCondition = 80.0,
                        AirframeCondition = 80.0,
                        AvionicsCondition = 80.0,
                        AirframeHours = 2000.0,
                        YearOfManufacture = 1979,
                        BaseMarketValue = 330_480.0,
                        AskingPrice = 300_000.0,
                        OriginalAskingPrice = 300_000.0,
                        ListedAtUtc = DateTime.UtcNow,
                        IsSold = false,
                        IsPlayerOwned = false,
                        CategoryBadge = "Monomotor"
                    });

                    db.MarketListings.Add(new MarketListing
                    {
                        Id = playerListingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-PLY",
                        EngineCondition = 80.0,
                        TiresCondition = 80.0,
                        AirframeCondition = 80.0,
                        AvionicsCondition = 80.0,
                        AirframeHours = 2000.0,
                        YearOfManufacture = 1979,
                        BaseMarketValue = 330_480.0,
                        AskingPrice = 300_000.0,
                        OriginalAskingPrice = 300_000.0,
                        ListedAtUtc = DateTime.UtcNow,
                        IsSold = false,
                        IsPlayerOwned = true,
                        PilotId = pilot.Id,
                        CategoryBadge = "Monomotor"
                    });

                    await db.SaveChangesAsync();
                }

                double expectedScaledAsking = Math.Round(300_000.0 * (expectedNewBase / 330_480.0), 2);

                await using (var db = new AppDbContext(options))
                {
                    var market = new MarketSimulationService(db);
                    await market.ProcessSimulationTicksAsync();

                    var npcAfter1 = await db.MarketListings.SingleAsync(l => l.Id == npcListingId);
                    var playerAfter1 = await db.MarketListings.SingleAsync(l => l.Id == playerListingId);

                    Assert.Equal(expectedNewBase, npcAfter1.BaseMarketValue);
                    Assert.Equal(expectedScaledAsking, npcAfter1.AskingPrice);
                    Assert.Equal(expectedScaledAsking, npcAfter1.OriginalAskingPrice);
                    Assert.Equal(300_000.0 / 330_480.0, npcAfter1.AskingPrice / npcAfter1.BaseMarketValue, precision: 3);

                    Assert.Equal(330_480.0, playerAfter1.BaseMarketValue);
                    Assert.Equal(300_000.0, playerAfter1.AskingPrice);
                    Assert.Equal(300_000.0, playerAfter1.OriginalAskingPrice);

                    // Segunda chamada: não altera nada
                    await market.ProcessSimulationTicksAsync();

                    var npcAfter2 = await db.MarketListings.AsNoTracking().SingleAsync(l => l.Id == npcListingId);
                    Assert.Equal(npcAfter1.BaseMarketValue, npcAfter2.BaseMarketValue);
                    Assert.Equal(npcAfter1.AskingPrice, npcAfter2.AskingPrice);
                    Assert.Equal(npcAfter1.OriginalAskingPrice, npcAfter2.OriginalAskingPrice);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public void Seguro_IndenizacaoTotal1987_MenorQue2026()
        {
            var insRules = InsuranceRules.LoadDefault();
            var model = new AircraftType { Model = "Cirrus SR22", PurchasePrice = 1_000_000.0 };

            double hull1987 = AircraftValuation.TableValue(model, 1987, referenceYear: RefYear);
            double hull2026 = AircraftValuation.TableValue(model, 2026, referenceYear: RefYear);

            double payout1987 = InsurancePolicy.Payout(insRules, "total", hull1987);
            double payout2026 = InsurancePolicy.Payout(insRules, "total", hull2026);

            Assert.True(payout1987 < payout2026, $"Esperado payout 1987 ({payout1987}) < 2026 ({payout2026}).");
            Assert.Equal(Math.Round(hull1987 * 0.95, 2), payout1987);
            Assert.Equal(950_000.0, payout2026);
        }
    }
}
