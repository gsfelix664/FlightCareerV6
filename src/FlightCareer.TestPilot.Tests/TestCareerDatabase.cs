using System;
using System.IO;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Tests
{
    internal sealed class TestCareerDatabase : IDisposable
    {
        private readonly string _dir;

        public string DbPath { get; }
        public Guid PilotId { get; }
        public Guid AircraftId { get; }
        public Guid MissionId { get; }

        private TestCareerDatabase(string dir, string dbPath, Guid pilotId, Guid aircraftId, Guid missionId)
        {
            _dir = dir;
            DbPath = dbPath;
            PilotId = pilotId;
            AircraftId = aircraftId;
            MissionId = missionId;
        }

        public static async Task<TestCareerDatabase> CreateAsync()
        {
            string dir = Path.Combine(
                Path.GetTempPath(),
                "FlightCareer-TestPilot-Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string dbPath = Path.Combine(dir, "career.db");

            var cs = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Pooling = false
            }.ConnectionString;

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(cs)
                .Options;

            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            var typeId = Guid.NewGuid();
            var missionId = Guid.NewGuid();

            await using (var ctx = new AppDbContext(options))
            {
                await ctx.Database.EnsureCreatedAsync();
                await ctx.EnsureSchemaUpdatedAsync();
                await new AircraftLimitSeeder(ctx).SeedLimitsAsync();

                var c172 = new AircraftType
                {
                    Id = typeId,
                    Model = "C172SP G1000",
                    Type = "Monomotor Pistão",
                    PurchasePrice = 400_000,
                    FuelTankGallons = 53,
                    RangeNM = 640,
                    MaxPayloadLbs = 800,
                    CruiseSpeedKts = 120,
                    MaxPax = 3,
                    FuelConsumptionGPH = 9,
                    MinRunwayLength = 1500,
                    ServiceCeiling = 14000,
                    FuelType = "Avgas",
                    HasConvertibleCabin = false
                };
                ctx.AircraftTypes.Add(c172);

                ctx.Airports.AddRange(
                    new Airport
                    {
                        Id = Guid.NewGuid(),
                        ICAO = "TSTA",
                        Name = "Aeroporto Teste A",
                        City = "Teste A",
                        Country = "BR",
                        Latitude = -23.0000,
                        Longitude = -46.0000,
                        ElevationFt = 2000,
                        Tier = 3,
                        LongestRunwayFt = 4000,
                        LongestRunwayPaved = true,
                        IsInSimulator = true
                    },
                    new Airport
                    {
                        Id = Guid.NewGuid(),
                        ICAO = "TSTB",
                        Name = "Aeroporto Teste B",
                        City = "Teste B",
                        Country = "BR",
                        Latitude = -22.8000,
                        Longitude = -46.0000,
                        ElevationFt = 2100,
                        Tier = 3,
                        LongestRunwayFt = 4000,
                        LongestRunwayPaved = true,
                        IsInSimulator = true
                    });

                var clockUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
                var aircraft = new PilotAircraft
                {
                    Id = aircraftId,
                    PilotId = pilotId,
                    AircraftTypeId = typeId,
                    Prefix = "PT-TST",
                    PurchaseDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    CurrentAirframeHours = 10.0,
                    LandingsCount = 5,
                    FuelAmount = 40.0,
                    CurrentLocationICAO = "TSTA",
                    EngineTboRemainingHours = 500.0,
                    HoursUntilNext50hInspection = 50.0,
                    HoursUntilNext100hInspection = 100.0,
                    HoursUntilNext500hInspection = 500.0
                };

                var pilot = new Pilot
                {
                    Id = pilotId,
                    Name = "Piloto Teste",
                    CompanyName = "Teste Táxi Aéreo",
                    InitialBaseICAO = "TSTA",
                    CurrentAirportICAO = "TSTA",
                    Balance = 100_000.0,
                    Difficulty = DifficultyMode.Medium,
                    CareerPhase = CareerPhase.Phase1_FlightSchool,
                    CareerClockUtc = clockUtc,
                    ActiveAircraftId = aircraftId,
                    Hangar = { aircraft }
                };
                ctx.Pilots.Add(pilot);

                ctx.Missions.Add(new Mission
                {
                    Id = missionId,
                    Title = "Voo Curto Teste",
                    Description = "Voo sintético de teste ponta a ponta.",
                    OriginICAO = "TSTA",
                    DestinationICAO = "TSTB",
                    PayloadLbs = 170,
                    PassengerCount = 1,
                    RewardMoney = 1000,
                    ExperienceGain = 100,
                    DistanceNM = 12,
                    ExpirationTime = clockUtc.AddDays(14),
                    IsAccepted = false,
                    RequiredPhase = CareerPhase.Phase1_FlightSchool,
                    MissionCategoryType = "Instrucao",
                    SubId = "navegacao_vfr_ida"
                });

                await ctx.SaveChangesAsync();

                int provisioned = await new AircraftPartProvisioner(PartCatalog.LoadDefault()).EnsurePartsAsync(ctx);
                if (provisioned <= 0)
                {
                    throw new InvalidOperationException("AircraftPartProvisioner não provisionou peças para PT-TST.");
                }
            }

            SqliteConnection.ClearAllPools();
            return new TestCareerDatabase(dir, dbPath, pilotId, aircraftId, missionId);
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(_dir))
                {
                    Directory.Delete(_dir, recursive: true);
                }
            }
            catch
            {
                // Ignora falha transitória de limpeza em pasta temporária de teste
            }
        }
    }
}
