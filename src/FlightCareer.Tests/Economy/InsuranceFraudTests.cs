using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class InsuranceFraudTests
    {
        private sealed class SeededRandomSource : IRandomSource
        {
            private readonly Random _random;
            public SeededRandomSource(int seed) => _random = new Random(seed);
            public double NextDouble() => _random.NextDouble();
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

        [Fact]
        public void CurrentValue_UsadoBarato_LimitaAoPrecoPago()
        {
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", PurchasePrice = 100_000.0 };
            // Encontra condições cujo valor de mercado fique perto de 45.000 (acima do pago 37.771,50)
            var aircraft = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 1980,
                EngineCondition = 50.0,
                TiresCondition = 50.0,
                AirframeCondition = 50.0,
                AvionicsCondition = 50.0,
                CurrentAirframeHours = 5000.0,
                PurchasePricePaid = 37_771.50
            };

            double market = AircraftValuation.CalculateBaseMarketValue(
                type, aircraft.EngineCondition, aircraft.TiresCondition,
                aircraft.AirframeCondition, aircraft.AvionicsCondition,
                aircraft.YearOfManufacture, aircraft.CurrentAirframeHours);

            Assert.True(market > aircraft.PurchasePricePaid, $"Esperava mercado > pago ({market} vs {aircraft.PurchasePricePaid}).");
            Assert.Equal(37_771.50, InsuredHull.CurrentValue(aircraft));
        }

        [Fact]
        public void CurrentValue_DesgastadoDepoisDaCompra_UsaMercado()
        {
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", PurchasePrice = 400_000.0 };
            var aircraft = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 2015,
                EngineCondition = 30.0,
                TiresCondition = 30.0,
                AirframeCondition = 30.0,
                AvionicsCondition = 30.0,
                CurrentAirframeHours = 4000.0,
                PurchasePricePaid = 280_000.0
            };

            double market = AircraftValuation.CalculateBaseMarketValue(
                type, aircraft.EngineCondition, aircraft.TiresCondition,
                aircraft.AirframeCondition, aircraft.AvionicsCondition,
                aircraft.YearOfManufacture, aircraft.CurrentAirframeHours);

            Assert.True(market < aircraft.PurchasePricePaid);
            Assert.Equal(market, InsuredHull.CurrentValue(aircraft));
        }

        [Fact]
        public void CurrentValue_SemCompra_UsaMercado()
        {
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", PurchasePrice = 120_000.0 };
            var aircraft = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 1980,
                EngineCondition = 80.0,
                TiresCondition = 80.0,
                AirframeCondition = 80.0,
                AvionicsCondition = 80.0,
                CurrentAirframeHours = 2000.0,
                PurchasePricePaid = 0.0
            };

            double market = AircraftValuation.CalculateBaseMarketValue(
                type, aircraft.EngineCondition, aircraft.TiresCondition,
                aircraft.AirframeCondition, aircraft.AvionicsCondition,
                aircraft.YearOfManufacture, aircraft.CurrentAirframeHours);

            Assert.Equal(market, InsuredHull.CurrentValue(aircraft));

            var withoutType = new PilotAircraft { AircraftType = null, PurchasePricePaid = 55_000.0 };
            Assert.Equal(55_000.0, InsuredHull.CurrentValue(withoutType));
        }

        [Fact]
        public void Value_ComLossHullValue_UsaCongelado()
        {
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", PurchasePrice = 432_000.0 };
            var aircraft = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 2015,
                EngineCondition = 0.0,
                AirframeCondition = 0.0,
                TiresCondition = 0.0,
                AvionicsCondition = 0.0,
                PurchasePricePaid = 300_000.0,
                LossHullValue = 212_345.67
            };

            Assert.True(InsuredHull.IsDestroyed(aircraft));
            Assert.Equal(212_345.67, InsuredHull.Value(aircraft));
        }

        [Fact]
        public void Value_DestruidoSemRegistro_MenorEntrePagoETabela()
        {
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", PurchasePrice = 400_000.0 };
            int refYear = 2026;
            double table = AircraftValuation.TableValue(type, 2015, refYear);

            var pagoMenor = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 2015,
                EngineCondition = 0.0,
                AirframeCondition = 0.0,
                PurchasePricePaid = table * 0.6,
                LossHullValue = null
            };
            Assert.True(InsuredHull.IsDestroyed(pagoMenor));
            Assert.Equal(table * 0.6, InsuredHull.Value(pagoMenor, refYear), 2);

            var pagoMaior = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 2015,
                EngineCondition = 0.0,
                AirframeCondition = 0.0,
                PurchasePricePaid = table * 1.5,
                LossHullValue = null
            };
            Assert.Equal(table, InsuredHull.Value(pagoMaior, refYear), 2);

            var semPago = new PilotAircraft
            {
                AircraftType = type,
                YearOfManufacture = 2015,
                EngineCondition = 0.0,
                AirframeCondition = 0.0,
                PurchasePricePaid = 0.0,
                LossHullValue = null
            };
            Assert.Equal(table, InsuredHull.Value(semPago, refYear), 2);
        }

        [Fact]
        public void Sinistro_NuncaPagaMaisQueACompra()
        {
            var rng = new SeededRandomSource(42);
            var stockRules = MarketStockRules.LoadDefault();
            var valuationRules = AircraftValuationRules.LoadDefault();
            var insuranceRules = InsuranceRules.LoadDefault();
            var easyEcon = DifficultyEconomy.For(DifficultyMode.Easy);
            const int refYear = 2026;

            var models = new (string Model, string GroupId, double Price, double Tbo, string ClassKey)[]
            {
                ("Cessna C152", "treino", 120_000, 500, "A"),
                ("C172SP G1000", "treino", 432_000, 500, "A"),
                ("Cirrus SR22", "desempenho", 900_000, 500, "B"),
                ("Beechcraft Baron G58", "bimotor", 1_650_000, 500, "C"),
                ("C208B", "turboelice", 2_800_000, 900, "E"),
                ("PC-12 NGX", "turboelice", 5_600_000, 900, "E"),
                ("Beechcraft King Air 250", "turboelice", 6_700_000, 900, "E")
            };

            string[] planIds = { "standard", "total" };

            for (int i = 0; i < 20_000; i++)
            {
                var spec = models[i % models.Length];
                var group = stockRules.Groups.First(g => g.Id == spec.GroupId);
                var type = new AircraftType { Id = Guid.NewGuid(), Model = spec.Model, PurchasePrice = spec.Price };
                var (firstYear, lastYear) = valuationRules.ProductionRange(spec.Model, refYear);
                int year = firstYear + (int)Math.Floor(rng.NextDouble() * Math.Max(1, lastYear - firstYear + 1));
                year = Math.Clamp(year, firstYear, lastYear);

                var cond = MarketStockModel.GenerateCoherentCondition(year, refYear, spec.Tbo, group, rng);
                double baseVal = AircraftValuation.CalculateBaseMarketValue(
                    type, cond.EngineCondition, cond.TiresCondition,
                    cond.AirframeCondition, cond.AvionicsCondition,
                    year, cond.AirframeHours, refYear);

                double markup = MarketStockModel.SampleMarkupRatio(stockRules, rng);
                double purchasePrice = Math.Round(baseVal * markup, 2);

                var aircraft = new PilotAircraft
                {
                    AircraftType = type,
                    YearOfManufacture = year,
                    EngineCondition = cond.EngineCondition,
                    TiresCondition = cond.TiresCondition,
                    AirframeCondition = cond.AirframeCondition,
                    AvionicsCondition = cond.AvionicsCondition,
                    CurrentAirframeHours = cond.AirframeHours,
                    PurchasePricePaid = purchasePrice
                };

                double hull = InsuredHull.Value(aircraft, refYear);
                foreach (var planId in planIds)
                {
                    double payout = InsurancePolicy.Payout(insuranceRules, planId, hull);
                    double deductible = InsurancePolicy.Deductible(insuranceRules, planId, hull);
                    double premiumEasy = easyEcon.ApplyCost(InsurancePolicy.MonthlyPremium(insuranceRules, planId, spec.ClassKey, hull));
                    double net = payout - deductible - premiumEasy - purchasePrice;

                    Assert.True(net < 0.0,
                        $"Iter {i} ({spec.Model}, {planId}, ano {year}): pago={purchasePrice}, hull={hull}, payout={payout}, ded={deductible}, prem={premiumEasy}, net={net}");
                }
            }
        }

        [Fact]
        public void RecentLosses_SemVoos_RetornaZero()
        {
            Assert.Equal(0, AccidentHistory.RecentLosses(Array.Empty<Flight>(), 100.0));
            Assert.Equal(0, AccidentHistory.RecentLosses(null, 100.0));
        }

        [Fact]
        public void RecentLosses_AcidenteCom99Ponto9HorasDepois_Conta()
        {
            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var flights = new[]
            {
                new Flight { Date = t0, DurationHours = 1.5, IsTotalLoss = true },
                new Flight { Date = t0.AddDays(1), DurationHours = 50.0, IsTotalLoss = false },
                new Flight { Date = t0.AddDays(2), DurationHours = 49.9, IsTotalLoss = false }
            };

            Assert.Equal(1, AccidentHistory.RecentLosses(flights, 100.0));
        }

        [Fact]
        public void RecentLosses_AcidenteCom100HorasDepois_NaoConta()
        {
            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var flights = new[]
            {
                new Flight { Date = t0, DurationHours = 1.5, IsTotalLoss = true },
                new Flight { Date = t0.AddDays(1), DurationHours = 60.0, IsTotalLoss = false },
                new Flight { Date = t0.AddDays(2), DurationHours = 40.0, IsTotalLoss = false }
            };

            Assert.Equal(0, AccidentHistory.RecentLosses(flights, 100.0));
        }

        [Fact]
        public void RecentLosses_ProprioVooDoAcidenteNaoEntraNaSoma()
        {
            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var flights = new[]
            {
                new Flight { Date = t0, DurationHours = 150.0, IsTotalLoss = true }
            };

            Assert.Equal(1, AccidentHistory.RecentLosses(flights, 100.0));
        }

        [Fact]
        public void RecentLosses_OrdemDaListaNaoImporta()
        {
            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var f1 = new Flight { Date = t0, DurationHours = 2.0, IsTotalLoss = true };
            var f2 = new Flight { Date = t0.AddDays(1), DurationHours = 120.0, IsTotalLoss = false };
            var f3 = new Flight { Date = t0.AddDays(2), DurationHours = 1.0, IsTotalLoss = true };
            var f4 = new Flight { Date = t0.AddDays(3), DurationHours = 20.0, IsTotalLoss = false };

            Assert.Equal(1, AccidentHistory.RecentLosses(new[] { f1, f2, f3, f4 }, 100.0));
            Assert.Equal(1, AccidentHistory.RecentLosses(new[] { f4, f3, f2, f1 }, 100.0));
            Assert.Equal(1, AccidentHistory.RecentLosses(new[] { f3, f1, f4, f2 }, 100.0));
        }

        [Fact]
        public void MonthlyPremium_ComAcidentes()
        {
            var rules = InsuranceRules.LoadDefault();
            double basePremium = InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0);

            Assert.Equal(555.0, basePremium);
            Assert.Equal(basePremium, InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0, recentLosses: 0));
            Assert.Equal(basePremium, InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0, recentLosses: -3));
            Assert.Equal(Math.Round(basePremium * 1.5, 2), InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0, recentLosses: 1));
            Assert.Equal(Math.Round(basePremium * 2.0, 2), InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0, recentLosses: 2));
            Assert.Equal(Math.Round(basePremium * 4.0, 2), InsurancePolicy.MonthlyPremium(rules, "standard", "B", 400_000.0, recentLosses: 10));

            Assert.Equal(string.Empty, AccidentHistory.FormatSurchargeText(rules, 0));
            Assert.Equal("Histórico: 1 acidente nas últimas 100 h voadas (+50 % no prêmio, +10 pontos na franquia)", AccidentHistory.FormatSurchargeText(rules, 1));
            Assert.Equal("Histórico: 2 acidentes nas últimas 100 h voadas (+100 % no prêmio, +20 pontos na franquia)", AccidentHistory.FormatSurchargeText(rules, 2));

            // JSON antigo sem os novos campos usa padrão do fallback
            var legacyRules = InsuranceRules.LoadFromJson("{\"termDays\":30,\"hullMinMonthly\":50,\"retaMonthlyDefault\":55}");
            Assert.Equal(100.0, legacyRules.AccidentWindowFlightHours);
            Assert.Equal(0.5, legacyRules.AccidentSurchargePerLoss);
            Assert.Equal(3.0, legacyRules.AccidentSurchargeMax);
        }

        [Fact]
        public async Task BancoAntigo_MigraColunasEBackfillSemSobrescreverNovoVooZeroZero()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_ins_fraud_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var pilotId = Guid.NewGuid();
                var acBoughtId = Guid.NewGuid();
                var acStarterId = Guid.NewGuid();
                var oldLossFlightId = Guid.NewGuid();
                var oldNormalFlightId = Guid.NewGuid();
                var newZeroFlightId = Guid.NewGuid();
                var purchaseDate = new DateTime(2026, 10, 10, 15, 0, 0, DateTimeKind.Utc);

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE PilotAircrafts DROP COLUMN PurchasePricePaid;");
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE PilotAircrafts DROP COLUMN LossHullValue;");
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE Flights DROP COLUMN IsTotalLoss;");

                    var c152 = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", Type = "Geral", FuelType = "AVGAS", PurchasePrice = 120_000 };
                    db.AircraftTypes.Add(c152);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Antigo",
                        CompanyName = "Aero Antiga",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 50_000
                    });
                    await db.SaveChangesAsync();

                    // Transação de compra 2s depois da compra da aeronave
                    db.FinancialTransactions.Add(new FinancialTransaction
                    {
                        Id = Guid.NewGuid(),
                        PilotId = pilotId,
                        Date = purchaseDate.AddSeconds(2),
                        Amount = 37_771.50,
                        Type = TransactionType.Expense,
                        Category = "Aeronave",
                        Description = "Compra usada"
                    });
                    await db.SaveChangesAsync();

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO PilotAircrafts (Id, PilotId, AircraftTypeId, PurchaseDate, CurrentAirframeHours, Prefix, EngineCondition, TiresCondition, AirframeCondition, AvionicsCondition, LandingsCount, FuelAmount, CurrentLocationICAO, EngineTboRemainingHours, HoursUntilNext50hInspection, HoursUntilNext100hInspection, HoursUntilNext500hInspection, MagnetosCondition, OilCondition, IsInterdicted, InterdictionReason, Configuration) " +
                        "VALUES ({0}, {1}, {2}, {3}, 100, 'PT-CMP', 80, 80, 80, 80, 50, 15, 'SBMT', 500, 12, 25, 125, 100, 100, 0, '', 'Passageiro')",
                        acBoughtId, pilotId, c152.Id, purchaseDate.ToString("yyyy-MM-dd HH:mm:ss"));

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO PilotAircrafts (Id, PilotId, AircraftTypeId, PurchaseDate, CurrentAirframeHours, Prefix, EngineCondition, TiresCondition, AirframeCondition, AvionicsCondition, LandingsCount, FuelAmount, CurrentLocationICAO, EngineTboRemainingHours, HoursUntilNext50hInspection, HoursUntilNext100hInspection, HoursUntilNext500hInspection, MagnetosCondition, OilCondition, IsInterdicted, InterdictionReason, Configuration) " +
                        "VALUES ({0}, {1}, {2}, '2026-09-01 10:00:00', 50, 'PT-INI', 100, 100, 100, 100, 10, 15, 'SBMT', 500, 12, 25, 125, 100, 100, 0, '', 'Passageiro')",
                        acStarterId, pilotId, c152.Id);

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO Flights (Id, OriginICAO, DestinationICAO, DurationHours, DistanceNM, Date, Revenue, XP, PilotId, AircraftModel) " +
                        "VALUES ({0}, 'SBMT', 'SBJD', 0.5, 20, '2026-10-12 10:00:00', 0, 0, {1}, 'Cessna C152')",
                        oldLossFlightId, pilotId);

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO Flights (Id, OriginICAO, DestinationICAO, DurationHours, DistanceNM, Date, Revenue, XP, PilotId, AircraftModel) " +
                        "VALUES ({0}, 'SBMT', 'SBJD', 0.5, 20, '2026-10-13 10:00:00', 500, 100, {1}, 'Cessna C152')",
                        oldNormalFlightId, pilotId);
                }

                // 1ª migração + novo voo 0/0 que NÃO é perda total
                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();

                    var acBought = await db.PilotAircrafts.AsNoTracking().SingleAsync(a => a.Id == acBoughtId);
                    var acStarter = await db.PilotAircrafts.AsNoTracking().SingleAsync(a => a.Id == acStarterId);
                    Assert.Equal(37_771.50, acBought.PurchasePricePaid, 2);
                    Assert.Null(acBought.LossHullValue);
                    Assert.Equal(0.0, acStarter.PurchasePricePaid);

                    var oldLoss = await db.Flights.AsNoTracking().SingleAsync(f => f.Id == oldLossFlightId);
                    var oldNormal = await db.Flights.AsNoTracking().SingleAsync(f => f.Id == oldNormalFlightId);
                    Assert.True(oldLoss.IsTotalLoss);
                    Assert.False(oldNormal.IsTotalLoss);

                    db.Flights.Add(new Flight
                    {
                        Id = newZeroFlightId,
                        PilotId = pilotId,
                        OriginICAO = "SBMT",
                        DestinationICAO = "SBMT",
                        DurationHours = 0.2,
                        DistanceNM = 10,
                        Date = new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc),
                        Revenue = 0,
                        XP = 0,
                        IsTotalLoss = false,
                        AircraftModel = "Cessna C152"
                    });
                    await db.SaveChangesAsync();
                }

                // 2ª execução não pode sobrescrever IsTotalLoss = false do voo novo
                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();
                    var newZero = await db.Flights.AsNoTracking().SingleAsync(f => f.Id == newZeroFlightId);
                    Assert.False(newZero.IsTotalLoss);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public void Deductible_ComAcidentes_SobeDezPontosAteCinquenta()
        {
            var rules = InsuranceRules.LoadDefault();
            Assert.Equal(2_000.0, InsurancePolicy.Deductible(rules, "total", 100_000.0));
            Assert.Equal(12_000.0, InsurancePolicy.Deductible(rules, "total", 100_000.0, 1));
            Assert.Equal(25_000.0, InsurancePolicy.Deductible(rules, "standard", 100_000.0, 2));
            Assert.Equal(52_000.0, InsurancePolicy.Deductible(rules, "total", 100_000.0, 20));
            Assert.Equal(0.0, InsurancePolicy.Deductible(rules, "basic", 100_000.0, 3));

            var extrema = rules with { AccidentDeductibleMax = 5.0 };
            Assert.Equal(InsurancePolicy.Payout(extrema, "total", 100_000.0), InsurancePolicy.Deductible(extrema, "total", 100_000.0, 50));
        }

        [Fact]
        public void PriorLosses_NaoContaAPropriaQuedaEUsaValorGravado()
        {
            var inteiro = new PilotAircraft { EngineCondition = 80, AirframeCondition = 80 };
            var semRegistro = new PilotAircraft { EngineCondition = 0, AirframeCondition = 0 };
            var gravado = new PilotAircraft { EngineCondition = 0, AirframeCondition = 0, LossHullValue = 1000, LossPriorAccidents = 3 };

            Assert.Equal(2, AccidentHistory.PriorLosses(inteiro, 2));
            Assert.Equal(0, AccidentHistory.PriorLosses(semRegistro, 1));
            Assert.Equal(1, AccidentHistory.PriorLosses(semRegistro, 2));
            Assert.Equal(3, AccidentHistory.PriorLosses(gravado, 0));
        }

        [Fact]
        public async Task ProcessTotalLossAsync_MarcaVooERemoveAnuncioAtivo()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();
                var listingId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", Type = "Geral", FuelType = "Avgas", PurchasePrice = 120_000 };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Perda",
                        Hangar = { new PilotAircraft { Id = aircraftId, PilotId = pilotId, AircraftTypeId = type.Id, Prefix = "PT-PRS" } }
                    });
                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-PRS",
                        IsPlayerOwned = true,
                        PlayerAircraftId = aircraftId,
                        PilotId = pilotId,
                        IsSold = false,
                        AskingPrice = 80_000,
                        BaseMarketValue = 80_000,
                        OriginalAskingPrice = 80_000
                    });
                    db.Flights.Add(new Flight { Id = Guid.NewGuid(), PilotId = pilotId, Date = DateTime.Now.AddDays(-3), DurationHours = 1, IsTotalLoss = true });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    await new FlightService(db, null!, null!).ProcessTotalLossAsync(
                        pilotId, aircraftId, "SBMT", "SBJD", 15, 10, new List<Mission>());
                }

                await using (var check = new AppDbContext(options))
                {
                    var flight = await check.Flights.SingleAsync(f => f.PilotId == pilotId && f.DestinationICAO == "SBJD");
                    var lost = await check.PilotAircrafts.SingleAsync(a => a.Id == aircraftId);
                    Assert.Equal(1, lost.LossPriorAccidents); // só o acidente anterior, não o deste voo
                    Assert.True(flight.IsTotalLoss);
                    Assert.Equal(0, flight.Revenue);
                    Assert.Equal(0, flight.XP);
                    Assert.False(await check.MarketListings.AnyAsync(l => l.Id == listingId));
                }
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }

        [Fact]
        public async Task ProcessFlightFinishAsync_CrashNoPouso_GravaVooCongelaCascoERemoveAnuncio()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();
                var listingId = Guid.NewGuid();
                double expectedHull;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    db.Airports.AddRange(
                        new Airport { ICAO = "SBMT", Name = "Marte", Tier = 1 },
                        new Airport { ICAO = "SBJD", Name = "Jundiaí", Tier = 1 });
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", Type = "Geral", FuelType = "Avgas", PurchasePrice = 400_000 };
                    var ac = new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = type.Id,
                        AircraftType = type,
                        Prefix = "PT-CRS",
                        YearOfManufacture = 2015,
                        EngineCondition = 80,
                        TiresCondition = 80,
                        AirframeCondition = 80,
                        AvionicsCondition = 80,
                        CurrentAirframeHours = 1200,
                        PurchasePricePaid = 210_000
                    };
                    expectedHull = InsuredHull.CurrentValue(ac);

                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Crash",
                        TotalHours = 25.0,
                        CareerClockUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc),
                        Hangar = { ac }
                    });
                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-CRS",
                        IsPlayerOwned = true,
                        PlayerAircraftId = aircraftId,
                        PilotId = pilotId,
                        IsSold = false,
                        AskingPrice = 200_000,
                        BaseMarketValue = 200_000,
                        OriginalAskingPrice = 200_000
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var quality = new FlightQualityService();
                    quality.RecordTouchdownFpm(950);

                    var outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBMT", "SBJD",
                        DateTime.UtcNow.AddMinutes(-30),
                        initialFuel: 40, finalFuel: 32, distanceNM: 25,
                        new List<Mission>(), quality,
                        flightDurationMinutes: 30,
                        engineCondition: 75, tiresCondition: 75, airframeCondition: 75, avionicsCondition: 75);

                    Assert.False(outcome.Success);
                }

                await using (var check = new AppDbContext(options))
                {
                    var ac = await check.PilotAircrafts.SingleAsync(a => a.Id == aircraftId);
                    Assert.Equal(expectedHull, ac.LossHullValue);
                    Assert.Equal(0, ac.LossPriorAccidents);
                    Assert.Equal(0, ac.EngineCondition);
                    Assert.Equal(0, ac.AirframeCondition);

                    var flight = await check.Flights.SingleAsync(f => f.PilotId == pilotId);
                    Assert.True(flight.IsTotalLoss);
                    Assert.Equal(0, flight.Revenue);
                    Assert.Equal(0, flight.XP);

                    var pilot = await check.Pilots.SingleAsync(p => p.Id == pilotId);
                    Assert.Equal(25.0, pilot.TotalHours);

                    Assert.False(await check.MarketListings.AnyAsync(l => l.Id == listingId));
                }
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }

        [Fact]
        public async Task TickMercado_AnuncioOrfao_RemoveSemCreditarSaldoNemTransacao()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_orphan_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
                var pilotId = Guid.NewGuid();
                var listingId = Guid.NewGuid();
                const double initialBalance = 10_000.0;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", Type = "Geral", FuelType = "Avgas", PurchasePrice = 400_000 };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot { Id = pilotId, Name = "Piloto Orfao", Balance = initialBalance });
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = MarketStockRules.Default.RulesVersion });
                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-ORF",
                        BaseMarketValue = 200_000,
                        AskingPrice = 200_000,
                        OriginalAskingPrice = 200_000,
                        ListedAtUtc = t0.AddHours(-1),
                        IsSold = false,
                        IsPlayerOwned = true,
                        PlayerAircraftId = Guid.NewGuid(), // avião não existe mais
                        PilotId = pilotId,
                        CategoryBadge = "Monomotor"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var service = new MarketSimulationService(db, clock: new VirtualClock(t0.AddHours(2)), random: new FixedRandomSource(0.0));
                    await service.ProcessSimulationTicksAsync();
                }

                await using (var check = new AppDbContext(options))
                {
                    var pilot = await check.Pilots.SingleAsync(p => p.Id == pilotId);
                    Assert.Equal(initialBalance, pilot.Balance);
                    Assert.Empty(await check.FinancialTransactions.Where(t => t.PilotId == pilotId).ToListAsync());
                    Assert.False(await check.MarketListings.AnyAsync(l => l.Id == listingId));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task TickMercado_DoisAnunciosMesmoAviao_NaoPagaDuasVezes()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_dup_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var t0 = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();
                const double initialBalance = 10_000.0;
                const double asking = 200_000.0;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", Type = "Geral", FuelType = "Avgas", PurchasePrice = 400_000 };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot { Id = pilotId, Name = "Piloto Dup", Balance = initialBalance });
                    db.PilotAircrafts.Add(new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-DUP",
                        EngineCondition = 80,
                        AirframeCondition = 80
                    });
                    db.MarketStates.Add(new MarketState { Id = 1, LastTickUtc = t0, RulesVersion = MarketStockRules.Default.RulesVersion });
                    db.MarketListings.AddRange(
                        new MarketListing
                        {
                            Id = Guid.NewGuid(),
                            AircraftTypeId = type.Id,
                            Prefix = "PT-DUP",
                            BaseMarketValue = asking,
                            AskingPrice = asking,
                            OriginalAskingPrice = asking,
                            ListedAtUtc = t0.AddHours(-1),
                            IsSold = false,
                            IsPlayerOwned = true,
                            PlayerAircraftId = aircraftId,
                            PilotId = pilotId,
                            CategoryBadge = "Monomotor"
                        },
                        new MarketListing
                        {
                            Id = Guid.NewGuid(),
                            AircraftTypeId = type.Id,
                            Prefix = "PT-DUP",
                            BaseMarketValue = asking,
                            AskingPrice = asking,
                            OriginalAskingPrice = asking,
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
                    var service = new MarketSimulationService(db, clock: new VirtualClock(t0.AddHours(2)), random: new FixedRandomSource(0.0));
                    await service.ProcessSimulationTicksAsync();
                }

                await using (var check = new AppDbContext(options))
                {
                    double expectedNet = Math.Round(asking * MarketStockModel.PlayerBrokerageNetFactor, 2);
                    var pilot = await check.Pilots.SingleAsync(p => p.Id == pilotId);
                    Assert.Equal(initialBalance + expectedNet, pilot.Balance, 2);
                    Assert.Single(await check.FinancialTransactions.Where(t => t.PilotId == pilotId).ToListAsync());
                    Assert.False(await check.PilotAircrafts.AnyAsync(a => a.Id == aircraftId));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task ListPlayerAircraftAsync_AeronaveDestruida_Recusada()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_dest_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var acZeroId = Guid.NewGuid();
                var acFrozenId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", Type = "Geral", FuelType = "Avgas", PurchasePrice = 120_000 };
                    var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto Sucata" };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(pilot);
                    db.PilotAircrafts.AddRange(
                        new PilotAircraft
                        {
                            Id = acZeroId,
                            PilotId = pilot.Id,
                            AircraftTypeId = type.Id,
                            Prefix = "PT-ZER",
                            EngineCondition = 0,
                            AirframeCondition = 0
                        },
                        new PilotAircraft
                        {
                            Id = acFrozenId,
                            PilotId = pilot.Id,
                            AircraftTypeId = type.Id,
                            Prefix = "PT-FRZ",
                            EngineCondition = 50,
                            AirframeCondition = 50,
                            LossHullValue = 40_000
                        });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var market = new MarketSimulationService(db);
                    const string expectedMsg = "Aeronave destruída não pode ser anunciada. Acione o seguro ou descarte-a no Hangar.";

                    var r1 = await market.ListPlayerAircraftAsync(acZeroId, "Piloto Sucata", 50_000);
                    Assert.False(r1.Success);
                    Assert.Equal(expectedMsg, r1.Message);
                    Assert.Null(r1.Listing);

                    var r2 = await market.ListPlayerAircraftAsync(acFrozenId, "Piloto Sucata", 50_000);
                    Assert.False(r2.Success);
                    Assert.Equal(expectedMsg, r2.Message);
                    Assert.Null(r2.Listing);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task BuyMarketListingAsync_GravaPurchasePricePaid()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_paid_{Guid.NewGuid():N}.db");
            try
            {
                var options = CreateSqliteOptions(tempDb);
                var listingId = Guid.NewGuid();
                const double asking = 187_654.32;

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172SP G1000", Type = "Geral", FuelType = "Avgas", PurchasePrice = 400_000 };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot
                    {
                        Id = Guid.NewGuid(),
                        Name = "Comprador Pago",
                        CurrentAirportICAO = "SBMT",
                        Balance = 500_000,
                        CareerClockUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc)
                    });
                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-PAG",
                        BaseMarketValue = 220_000,
                        AskingPrice = asking,
                        OriginalAskingPrice = 220_000,
                        CategoryBadge = "USADO"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var market = new MarketSimulationService(db);
                    var (success, message, aircraft) = await market.BuyMarketListingAsync(listingId, "Comprador Pago");
                    Assert.True(success, message);
                    Assert.NotNull(aircraft);
                    Assert.Equal(asking, aircraft!.PurchasePricePaid, 2);

                    var saved = await db.PilotAircrafts.AsNoTracking().SingleAsync(a => a.Id == aircraft.Id);
                    Assert.Equal(asking, saved.PurchasePricePaid, 2);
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
