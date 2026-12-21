using System;
using System.IO;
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
    public class InsurancePolicyTests
    {
        private static readonly InsuranceRules Rules = InsuranceRules.LoadDefault();
        private static readonly DateTime Clock = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void MonthlyPremium_Basico_SoRetaDaClasse()
        {
            double premium = InsurancePolicy.MonthlyPremium(Rules, "basic", "B", 400_000.0);
            Assert.Equal(55.0, premium);
        }

        [Fact]
        public void MonthlyPremium_Padrao_RetaMaisCasco()
        {
            // RETA B (55) + 400.000 * 0.015 / 12 (500) = 555
            double premium = InsurancePolicy.MonthlyPremium(Rules, "standard", "B", 400_000.0);
            Assert.Equal(555.0, premium);
        }

        [Fact]
        public void MonthlyPremium_CascoAbaixoDoMinimo_Usa50()
        {
            // 20.000 * 0.015 / 12 = 25 < 50 => usa mínimo 50 + RETA A (35) = 85
            double premium = InsurancePolicy.MonthlyPremium(Rules, "standard", "A", 20_000.0);
            Assert.Equal(85.0, premium);
        }

        [Fact]
        public void MonthlyPremium_ClasseDesconhecida_UsaPadrao()
        {
            double premium = InsurancePolicy.MonthlyPremium(Rules, "basic", "Z", 100_000.0);
            Assert.Equal(Rules.RetaMonthlyDefault, premium);
        }

        [Fact]
        public void Payout_Basico_Zero()
        {
            Assert.Equal(0.0, InsurancePolicy.Payout(Rules, "basic", 400_000.0));
            Assert.Equal(0.0, InsurancePolicy.Deductible(Rules, "basic", 400_000.0));
        }

        [Fact]
        public void Payout_Total_95()
        {
            Assert.Equal(380_000.0, InsurancePolicy.Payout(Rules, "total", 400_000.0));
            Assert.Equal(8_000.0, InsurancePolicy.Deductible(Rules, "total", 400_000.0));
        }

        [Theory]
        [InlineData("standard", "standard")]
        [InlineData("standard", "STANDARD")]
        [InlineData(null, "basic")]
        public void RenewalBlockReason_MesmoPlanoAtivo_Recusa(string? atual, string novo)
        {
            var expiration = Clock.AddDays(12);
            var reason = InsurancePolicy.RenewalBlockReason(expiration, atual, novo, Clock);
            Assert.NotNull(reason);
            Assert.Contains(expiration.ToString("dd/MM/yyyy"), reason);
        }

        [Fact]
        public void RenewalBlockReason_TrocaDePlanoAtivo_Permite()
        {
            Assert.Null(InsurancePolicy.RenewalBlockReason(Clock.AddDays(12), "basic", "total", Clock));
        }

        [Fact]
        public void RenewalBlockReason_VencidoOuSemSeguro_Permite()
        {
            Assert.Null(InsurancePolicy.RenewalBlockReason(Clock.AddDays(-5), "standard", "standard", Clock));
            Assert.Null(InsurancePolicy.RenewalBlockReason(Clock, "standard", "standard", Clock));
            Assert.Null(InsurancePolicy.RenewalBlockReason(null, "basic", "basic", Clock));
        }

        [Fact]
        public void BlockReason_Vencido_Bloqueia()
        {
            var reason = InsurancePolicy.BlockReason(Clock.AddHours(-1), Clock, "PT-ABC");
            Assert.Equal("Seguro RETA vencido: a PT-ABC não pode voar. Renove no Hangar.", reason);
        }

        [Fact]
        public void BlockReason_Ativo_Nulo()
        {
            var reason = InsurancePolicy.BlockReason(Clock.AddDays(1), Clock, "PT-ABC");
            Assert.Null(reason);
        }

        [Fact]
        public void BlockReason_SemData_Bloqueia()
        {
            var reason = InsurancePolicy.BlockReason(null, Clock, "PT-ABC");
            Assert.Equal("Seguro RETA vencido: a PT-ABC não pode voar. Renove no Hangar.", reason);
        }

        [Fact]
        public void DaysLeft_Vencido_Zero()
        {
            Assert.Equal(0, InsurancePolicy.DaysLeft(Clock.AddDays(-3), Clock));
            Assert.Equal(0, InsurancePolicy.DaysLeft(null, Clock));
            Assert.Equal(10, InsurancePolicy.DaysLeft(Clock.AddDays(10).AddHours(5), Clock));
        }
    }

    public class InsuranceRulesTests
    {
        [Fact]
        public void LoadDefault_TresPlanosEClassesAteJ()
        {
            var rules = InsuranceRules.LoadDefault();

            Assert.Equal(30, rules.TermDays);
            Assert.Equal(50.0, rules.HullMinMonthly);
            Assert.Equal(55.0, rules.RetaMonthlyDefault);
            Assert.Equal(3, rules.Plans.Count);
            Assert.Contains(rules.Plans, p => p.Id == "basic" && p.HullCoverage == 0.0);
            Assert.Contains(rules.Plans, p => p.Id == "standard" && p.HullCoverage == 0.80 && p.DeductibleRate == 0.05);
            Assert.Contains(rules.Plans, p => p.Id == "total" && p.HullCoverage == 0.95 && p.DeductibleRate == 0.02);

            foreach (var c in new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" })
            {
                Assert.True(rules.RetaMonthlyByClass.ContainsKey(c), $"Classe {c} ausente no JSON.");
            }
        }
    }

    public class InsurancePersistenceTests
    {
        [Fact]
        public async Task BancoLegado_PrimeiraAberturaDaReta30DiasSemData_EMantemVencidoBloqueado()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_ins_test_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite($"Data Source={tempDb}")
                    .Options;

                var clock = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
                var pilotId = Guid.NewGuid();
                var acNullId = Guid.NewGuid();
                var acExpiredId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();

                    // Simula carreira salva antes da coluna InsurancePlanId
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE PilotAircrafts DROP COLUMN InsurancePlanId;");

                    var c152 = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna 152", Type = "Geral", FuelType = "AVGAS", PurchasePrice = 120_000 };
                    db.AircraftTypes.Add(c152);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Legado",
                        CompanyName = "Aero Teste",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 10_000,
                        CareerClockUtc = clock
                    });
                    await db.SaveChangesAsync();

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO PilotAircrafts (Id, PilotId, AircraftTypeId, PurchaseDate, CurrentAirframeHours, Prefix, EngineCondition, TiresCondition, AirframeCondition, AvionicsCondition, LandingsCount, FuelAmount, CurrentLocationICAO, InsuranceExpirationDate, EngineTboRemainingHours, HoursUntilNext50hInspection, HoursUntilNext100hInspection, HoursUntilNext500hInspection, MagnetosCondition, OilCondition, IsInterdicted, InterdictionReason, Configuration) " +
                        "VALUES ({0}, {1}, {2}, '2026-01-01', 100, 'PT-NEW', 100, 100, 100, 100, 50, 15, 'SBMT', NULL, 500, 12, 25, 125, 100, 100, 0, '', 'Passageiro')",
                        acNullId, pilotId, c152.Id);

                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO PilotAircrafts (Id, PilotId, AircraftTypeId, PurchaseDate, CurrentAirframeHours, Prefix, EngineCondition, TiresCondition, AirframeCondition, AvionicsCondition, LandingsCount, FuelAmount, CurrentLocationICAO, InsuranceExpirationDate, EngineTboRemainingHours, HoursUntilNext50hInspection, HoursUntilNext100hInspection, HoursUntilNext500hInspection, MagnetosCondition, OilCondition, IsInterdicted, InterdictionReason, Configuration) " +
                        "VALUES ({0}, {1}, {2}, '2026-01-01', 100, 'PT-EXP', 100, 100, 100, 100, 50, 15, 'SBMT', '2026-11-20T00:00:00Z', 500, 12, 25, 125, 100, 100, 0, '', 'Passageiro')",
                        acExpiredId, pilotId, c152.Id);
                }

                // 1ª abertura: migração + concessão de RETA inicial para quem nunca teve data
                await using (var db = new AppDbContext(options))
                {
                    await db.EnsureSchemaUpdatedAsync();
                    await db.EnsureSchemaUpdatedAsync(); // idempotente

                    var pilot = await db.Pilots.Include(p => p.Hangar).SingleAsync(p => p.Id == pilotId);
                    bool changed = false;
                    foreach (var ac in pilot.Hangar)
                    {
                        if (InsurancePolicy.EnsureInitialRetaIfUnset(ac, pilot.CareerClockUtc))
                            changed = true;
                    }
                    Assert.True(changed);
                    await db.SaveChangesAsync();
                }

                // Reabertura em novo contexto: confirma persistência e bloqueio do vencido
                await using (var db = new AppDbContext(options))
                {
                    var acNew = await db.PilotAircrafts.SingleAsync(a => a.Id == acNullId);
                    var acExp = await db.PilotAircrafts.SingleAsync(a => a.Id == acExpiredId);

                    Assert.Equal("basic", acNew.InsurancePlanId);
                    Assert.Equal(clock.AddDays(30), acNew.InsuranceExpirationDate);
                    Assert.Null(InsurancePolicy.BlockReason(acNew.InsuranceExpirationDate, clock, acNew.Prefix));

                    Assert.Equal("basic", acExp.InsurancePlanId);
                    Assert.Equal("Seguro RETA vencido: a PT-EXP não pode voar. Renove no Hangar.",
                        InsurancePolicy.BlockReason(acExp.InsuranceExpirationDate, clock, acExp.Prefix));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(tempDb)) File.Delete(tempDb);
            }
        }

        [Fact]
        public async Task CompraMercado_NovaAeronaveRecebeReta30Dias()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"fc_mkt_ins_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite($"Data Source={tempDb}")
                    .Options;

                var clock = new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
                var pilotId = Guid.NewGuid();
                var listingId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    await db.Database.EnsureCreatedAsync();

                    var c172 = new AircraftType { Id = Guid.NewGuid(), Model = "C172", Type = "Geral", FuelType = "AVGAS", PurchasePrice = 400_000 };
                    db.AircraftTypes.Add(c172);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Comprador Teste",
                        CompanyName = "Teste Air",
                        InitialBaseICAO = "SBMT",
                        CurrentAirportICAO = "SBMT",
                        Balance = 500_000,
                        CareerClockUtc = clock
                    });
                    db.MarketListings.Add(new MarketListing
                    {
                        Id = listingId,
                        AircraftTypeId = c172.Id,
                        Prefix = "PT-MKT",
                        AirframeHours = 500,
                        FuelAmount = 20,
                        BaseMarketValue = 250_000,
                        AskingPrice = 250_000,
                        OriginalAskingPrice = 250_000,
                        CategoryBadge = "USADO"
                    });
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var market = new MarketSimulationService(db);
                    var (success, message, aircraft) = await market.BuyMarketListingAsync(listingId, "Comprador Teste");

                    Assert.True(success, message);
                    Assert.NotNull(aircraft);
                    Assert.Equal("basic", aircraft!.InsurancePlanId);
                    Assert.Equal(clock.AddDays(30), aircraft.InsuranceExpirationDate);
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
