using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Fuzz;
using FlightCareer.TestPilot.Scenarios;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class ChainTests
    {
        private static readonly JsonSerializerOptions TelemetryJsonOptions = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private sealed class ChainTestDb : IDisposable
        {
            private readonly string _dir;
            public string DbPath { get; }
            public Guid PilotId { get; }
            public Guid AircraftId { get; }
            public Guid MissionId { get; }

            private ChainTestDb(string dir, string dbPath, Guid pilotId, Guid aircraftId, Guid missionId)
            {
                _dir = dir;
                DbPath = dbPath;
                PilotId = pilotId;
                AircraftId = aircraftId;
                MissionId = missionId;
            }

            public static async Task<ChainTestDb> CreateAsync(DateTime? careerClockUtc = null)
            {
                string dir = Path.Combine(
                    Path.GetTempPath(),
                    "FlightCareer-ChainTests",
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
                var clockUtc = careerClockUtc ?? new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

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
                            Tier = 2,
                            LongestRunwayFt = 4000,
                            LongestRunwayPaved = true,
                            IsInSimulator = true
                        },
                        new Airport
                        {
                            Id = Guid.NewGuid(),
                            ICAO = "TSTC",
                            Name = "Aeroporto Teste C",
                            City = "Teste C",
                            Country = "BR",
                            Latitude = -22.6000,
                            Longitude = -46.0000,
                            ElevationFt = 2200,
                            Tier = 3,
                            LongestRunwayFt = 4000,
                            LongestRunwayPaved = true,
                            IsInSimulator = true
                        });

                    var aircraft = new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = typeId,
                        Prefix = "PT-TST",
                        PurchaseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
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
                        Title = "Ponte Aérea A→C",
                        Description = "Contrato direto para teste de cadeia.",
                        OriginICAO = "TSTA",
                        DestinationICAO = "TSTC",
                        PayloadLbs = 170,
                        PassengerCount = 1,
                        RewardMoney = 2000,
                        ExperienceGain = 150,
                        DistanceNM = 24,
                        ExpirationTime = clockUtc.AddDays(14),
                        IsAccepted = false,
                        RequiredPhase = CareerPhase.Phase1_FlightSchool,
                        MissionCategoryType = "LinhaRegular",
                        SubId = "ponte_aerea"
                    });

                    await ctx.SaveChangesAsync();

                    int provisioned = await new AircraftPartProvisioner(PartCatalog.LoadDefault()).EnsurePartsAsync(ctx);
                    if (provisioned <= 0)
                    {
                        throw new InvalidOperationException("AircraftPartProvisioner não provisionou peças para PT-TST.");
                    }
                }

                SqliteConnection.ClearAllPools();
                return new ChainTestDb(dir, dbPath, pilotId, aircraftId, missionId);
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

        private static FlightTimeline BuildTwoLegTimeline(DateTime startUtc, double fuelRiseGallons)
        {
            var spec1 = new ShortFlightSpec(
                StartUtc: startUtc,
                OriginLat: -23.0000,
                OriginLon: -46.0000,
                OriginElevFt: 2000,
                DestLat: -22.8000,
                DestLon: -46.0000,
                DestElevFt: 2100,
                Title: "C172SP G1000 Passengers",
                StartFuelGallons: 30.0,
                TouchdownFpm: 150);

            var (inputs1, frames1) = ShortFlightScenario.Build(spec1);
            DateTime end1Utc = inputs1[^1].Utc;
            var lastTel1 = inputs1.Last(e => e.Kind == "tel").As<SimTelemetry>();
            var lastWeight1 = inputs1.Last(e => e.Kind == "weight").As<SimWeightState>();
            var lastFuel1 = inputs1.Last(e => e.Kind == "fuel").As<SimFuelState>();
            var lastInt1 = inputs1.Last(e => e.Kind == "integrity").As<SimIntegrityState>();
            var lastFrame1 = frames1[^1];

            double endTotalFuel1 = lastWeight1.FuelTotalGallonsEx1;
            double newTotalFuel = endTotalFuel1 + fuelRiseGallons;
            double newUsableFuel = Math.Max(0.0, newTotalFuel - lastTel1.UnusableFuelGallons);

            var inputs = new List<SimInputEntry>(inputs1);
            var frames = new List<SensorFrame>(frames1);

            // Janela no solo em TSTB com motor desligado: 10 s no nível final + 15 s após degrau (se houver)
            const int preRiseSeconds = 10;
            const int postRiseSeconds = 15;
            for (int s = 1; s <= preRiseSeconds + postRiseSeconds; s++)
            {
                DateTime utc = end1Utc.AddSeconds(s);
                bool risen = s > preRiseSeconds && fuelRiseGallons > 0.0;
                double totalGal = risen ? newTotalFuel : endTotalFuel1;
                double usableGal = risen ? newUsableFuel : lastTel1.FuelTotalGallons;

                var fuel = lastFuel1 with
                {
                    FuelSystemTankQuantity1 = usableGal / 2.0,
                    FuelSystemTankQuantity2 = usableGal / 2.0
                };
                var weight = lastWeight1 with
                {
                    FuelTotalGallonsEx1 = totalGal,
                    FuelTotalWeightEx1 = totalGal * lastTel1.FuelWeightPerGallon
                };
                var tel = lastTel1 with
                {
                    OnGround = 1.0,
                    EngineRunning = 0.0,
                    GroundSpeed = 0.0,
                    Airspeed = 0.0,
                    FuelTotalGallons = usableGal,
                    FuelWeightLbs = usableGal * lastTel1.FuelWeightPerGallon,
                    TotalWeightLbs = lastTel1.EmptyWeightLbs + 340.0 + (totalGal * lastTel1.FuelWeightPerGallon)
                };

                inputs.Add(new SimInputEntry(0, "fuel", JsonSerializer.SerializeToElement(fuel, TelemetryJsonOptions)) { Utc = utc });
                inputs.Add(new SimInputEntry(0, "weight", JsonSerializer.SerializeToElement(weight, TelemetryJsonOptions)) { Utc = utc });
                inputs.Add(new SimInputEntry(0, "integrity", JsonSerializer.SerializeToElement(lastInt1, TelemetryJsonOptions)) { Utc = utc });
                inputs.Add(new SimInputEntry(0, "tel", JsonSerializer.SerializeToElement(tel, TelemetryJsonOptions)) { Utc = utc });
                frames.Add(new SensorFrame(new Dictionary<string, double>(lastFrame1.Values, StringComparer.OrdinalIgnoreCase), utc, 1.0));
            }

            DateTime start2Utc = end1Utc.AddSeconds(preRiseSeconds + postRiseSeconds + 1);
            double leg2StartTotalFuel = fuelRiseGallons > 0.0 ? newTotalFuel : endTotalFuel1;

            var spec2 = new ShortFlightSpec(
                StartUtc: start2Utc,
                OriginLat: -22.8000,
                OriginLon: -46.0000,
                OriginElevFt: 2100,
                DestLat: -22.6000,
                DestLon: -46.0000,
                DestElevFt: 2200,
                Title: "C172SP G1000 Passengers",
                StartFuelGallons: leg2StartTotalFuel,
                TouchdownFpm: 150);

            var (inputs2, frames2) = ShortFlightScenario.Build(spec2);
            inputs.AddRange(inputs2);
            frames.AddRange(frames2);

            return FlightTimeline.Build(inputs, frames);
        }

        private static string CreateTempOutDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "FlightCareer-ChainTests-Out", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void SafeDeleteDir(string dir)
        {
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public async Task Chain_TruckRefuel_PaysContractOnceAtEnd()
        {
            using var db = await ChainTestDb.CreateAsync();
            string outDir = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), fuelRiseGallons: 10.0);
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));

                var checks = FlightAuditor.AuditChain(result);
                ReportWriter.Write(result.RunDirectory, "chain-pay", result, checks);

                Assert.True(result.Started);
                Assert.True(result.Finished);
                Assert.NotNull(result.After);
                Assert.Equal(0, result.After!.MissionPaymentsInDb);
                Assert.True(result.After.MissionExists);
                Assert.True(result.After.MissionIsAccepted);
                Assert.Equal("TSTB", result.After.PilotAirportIcao);

                Assert.NotNull(result.NextLeg);
                Assert.True(result.NextLeg!.Started);
                Assert.True(result.NextLeg.Finished);
                Assert.NotNull(result.NextLeg.After);
                Assert.Equal(1, result.NextLeg.After!.MissionPaymentsInDb);
                Assert.False(result.NextLeg.After.MissionIsAccepted);

                var contrato = Assert.Single(checks, c => c.Id == "cadeia_contrato");
                Assert.Equal(AuditStatus.Ok, contrato.Status);
            }
            finally
            {
                SafeDeleteDir(outDir);
            }
        }

        [Fact]
        public async Task Chain_TruckRefuel_ChargesGallonsTimesPrice()
        {
            var virtualStart = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            using var db = await ChainTestDb.CreateAsync(virtualStart);
            string outDir = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(virtualStart, fuelRiseGallons: 10.0);
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));

                var checks = FlightAuditor.AuditChain(result);
                var chain = result.Chain!;
                var fuelTxs = chain.ChainAfter!.Transactions
                    .Where(t => t.Type == TransactionType.Expense && string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var tx = Assert.Single(fuelTxs);
                double gal = Math.Round(result.NextLeg!.Before!.FuelAmount - result.After!.FuelAmount, 2);
                double price = FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice(chain.FuelType, chain.AirportTierAtRefuel, tx.Date);
                double mult = DifficultyEconomy.For(chain.Difficulty).CostMultiplier;
                double expectedAmount = Math.Round(gal * price * mult, 2);

                Assert.True(gal > 9.5 && gal < 10.5, $"Galões inesperados: {gal}");
                Assert.InRange(Math.Abs(tx.Amount - expectedAmount), 0.0, 0.01);
                Assert.InRange(Math.Abs(result.NextLeg.Before.FuelAmount - (result.After.FuelAmount + 10.0)), 0.0, 0.1);

                var combustivel = Assert.Single(checks, c => c.Id == "cadeia_combustivel");
                Assert.Equal(AuditStatus.Ok, combustivel.Status);
            }
            finally
            {
                SafeDeleteDir(outDir);
            }
        }

        [Fact]
        public async Task Chain_HoursAreSummed()
        {
            using var db = await ChainTestDb.CreateAsync();
            string outDir = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), fuelRiseGallons: 10.0);
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));

                var checks = FlightAuditor.AuditChain(result);
                var chainAfter = result.Chain!.ChainAfter!;
                Assert.Equal(2, chainAfter.Flights.Count);

                double sumDur = chainAfter.Flights.Sum(f => f.DurationHours);
                double dAirframe = chainAfter.AirframeHours - result.Before!.AirframeHours;
                double dPilot = chainAfter.TotalHours - result.Before.TotalHours;
                Assert.InRange(Math.Abs(dAirframe - sumDur), 0.0, 0.01);
                Assert.InRange(Math.Abs(dPilot - sumDur), 0.0, 0.01);

                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "cadeia_horas").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "cadeia_saldo").Status);
            }
            finally
            {
                SafeDeleteDir(outDir);
            }
        }

        [Fact]
        public async Task Chain_RefuelNone_BlocksSecondLeg()
        {
            using var db = await ChainTestDb.CreateAsync();
            string outDir = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), fuelRiseGallons: 10.0);
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "none"
                }, timeline));

                var checks = FlightAuditor.AuditChain(result);

                Assert.True(result.Started);
                Assert.True(result.Finished);
                Assert.NotNull(result.NextLeg);
                Assert.False(result.NextLeg!.Started);
                Assert.Contains(result.NextLeg.Alerts, a => a.Contains("COMBUSTÍVEL DIVERGENTE", StringComparison.OrdinalIgnoreCase));

                var fuelTxs = result.Chain!.ChainAfter!.Transactions
                    .Where(t => t.Type == TransactionType.Expense && string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                Assert.Empty(fuelTxs);

                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "cadeia_combustivel").Status);
                // Bloqueio esperado: a perna 2 não é auditada e o caso não sai com FALHA
                Assert.DoesNotContain(checks, c => c.Id.StartsWith("p2.", StringComparison.Ordinal));
                Assert.DoesNotContain(checks, c => c.Status == AuditStatus.Falha);
            }
            finally
            {
                SafeDeleteDir(outDir);
            }
        }

        [Fact]
        public async Task Chain_NoRiseBetweenLegs_NoFuelExpense()
        {
            using var db = await ChainTestDb.CreateAsync();
            string outDir = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), fuelRiseGallons: 0.0);
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));

                var checks = FlightAuditor.AuditChain(result);

                Assert.True(result.Started);
                Assert.True(result.Finished);
                Assert.True(result.NextLeg!.Started);
                Assert.True(result.NextLeg.Finished);

                var fuelTxs = result.Chain!.ChainAfter!.Transactions
                    .Where(t => t.Type == TransactionType.Expense && string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                Assert.Empty(fuelTxs);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "cadeia_combustivel").Status);
            }
            finally
            {
                SafeDeleteDir(outDir);
            }
        }

        [Fact]
        public async Task Chain_SameSeed_SameResult()
        {
            using var db = await ChainTestDb.CreateAsync();
            string out1 = CreateTempOutDir();
            string out2 = CreateTempOutDir();
            try
            {
                var timeline = BuildTwoLegTimeline(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), fuelRiseGallons: 10.0);
                var r1 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = out1,
                    UseOutDirDirectly = true,
                    Seed = 42,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));
                var r2 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = out2,
                    UseOutDirDirectly = true,
                    Seed = 42,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, timeline));

                var c1 = FlightAuditor.AuditChain(r1);
                var c2 = FlightAuditor.AuditChain(r2);

                Assert.Equal(r1.Chain!.ChainAfter!.Balance, r2.Chain!.ChainAfter!.Balance, precision: 4);
                double fuel1 = r1.Chain.ChainAfter.Transactions.Where(t => t.Category == "Combustível").Sum(t => t.Amount);
                double fuel2 = r2.Chain.ChainAfter.Transactions.Where(t => t.Category == "Combustível").Sum(t => t.Amount);
                Assert.Equal(fuel1, fuel2, precision: 4);
                Assert.Equal(c1.Select(c => (c.Id, c.Status)).ToList(), c2.Select(c => (c.Id, c.Status)).ToList());
            }
            finally
            {
                SafeDeleteDir(out1);
                SafeDeleteDir(out2);
            }
        }

        [Fact]
        public void Chain_RejectsMutateAndChaos()
        {
            Assert.False(Program.TryParseReplayArgs(new[] { "voo.jsonl.gz", "--legs", "2", "--mutate", "vs" }, out _, out string errMut));
            Assert.Contains("mutate", errMut, StringComparison.OrdinalIgnoreCase);

            Assert.False(Program.TryParseReplayArgs(new[] { "voo.jsonl.gz", "--legs", "2", "--chaos", "pause" }, out _, out string errChaos));
            Assert.Contains("chaos", errChaos, StringComparison.OrdinalIgnoreCase);

            Assert.False(Program.TryParseReplayArgs(new[] { "voo.jsonl.gz", "--legs", "2", "--cut", "off" }, out _, out string errCut));
            Assert.Contains("cut", errCut, StringComparison.OrdinalIgnoreCase);

            Assert.False(Program.TryParseReplayArgs(new[] { "voo.jsonl.gz", "--refuel", "none" }, out _, out string errRefuel));
            Assert.Contains("legs 2", errRefuel, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Fuzz_ChainCase_RoundTripsPernas()
        {
            const string legacyJson = """
                {
                  "caso": {
                    "iteracao": 1,
                    "sementeMestre": 1,
                    "sementeCaso": 123,
                    "voo": "voo-curto",
                    "arquivoVoo": "voo.jsonl.gz",
                    "aviao": null,
                    "escolhaMissao": "melhor",
                    "mutacoes": "",
                    "caos": "",
                    "estado": ""
                  },
                  "db": null,
                  "pilot": null,
                  "comando": "",
                  "resultado": null,
                  "checks": [],
                  "excecao": null
                }
                """;

            var legacy = JsonSerializer.Deserialize<FuzzExportedCase>(legacyJson);
            Assert.NotNull(legacy);
            Assert.Equal(1, legacy!.Caso.Pernas);

            var chainCase = legacy.Caso with { Pernas = 2 };
            string serialized = JsonSerializer.Serialize(chainCase);
            var roundTripped = JsonSerializer.Deserialize<FuzzCase>(serialized);
            Assert.NotNull(roundTripped);
            Assert.Equal(2, roundTripped!.Pernas);

            string cmd = FuzzRunner.BuildReproCommand(roundTripped, null, null);
            var tokens = FuzzRunner.SplitCommandLine(cmd);
            int legsIdx = Array.IndexOf(tokens, "--legs");
            Assert.True(legsIdx >= 0 && legsIdx + 1 < tokens.Length);
            Assert.Equal("2", tokens[legsIdx + 1]);
        }

        [Fact]
        public async Task FuelTruck_PriceUsesVirtualClock()
        {
            // Duas datas bem distantes de hoje para provar que o caminhão usa o relógio virtual e não DateTime.Today
            var dateA = new DateTime(2024, 6, 15, 12, 0, 0, DateTimeKind.Utc);
            var dateB = new DateTime(2030, 8, 20, 12, 0, 0, DateTimeKind.Utc);

            using var dbA = await ChainTestDb.CreateAsync(dateA);
            using var dbB = await ChainTestDb.CreateAsync(dateB);
            string outA = CreateTempOutDir();
            string outB = CreateTempOutDir();
            try
            {
                var rA = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = dbA.DbPath,
                    OutDir = outA,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, BuildTwoLegTimeline(dateA, fuelRiseGallons: 10.0)));

                var rB = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = dbB.DbPath,
                    OutDir = outB,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    Legs = 2,
                    Refuel = "truck"
                }, BuildTwoLegTimeline(dateB, fuelRiseGallons: 10.0)));

                var txA = Assert.Single(rA.Chain!.ChainAfter!.Transactions.Where(t => t.Category == "Combustível"));
                var txB = Assert.Single(rB.Chain!.ChainAfter!.Transactions.Where(t => t.Category == "Combustível"));

                double galA = Math.Round(rA.NextLeg!.Before!.FuelAmount - rA.After!.FuelAmount, 2);
                double galB = Math.Round(rB.NextLeg!.Before!.FuelAmount - rB.After!.FuelAmount, 2);
                double mult = DifficultyEconomy.For(DifficultyMode.Medium).CostMultiplier;

                double expectedA = Math.Round(galA * FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice("Avgas", 2, txA.Date) * mult, 2);
                double expectedB = Math.Round(galB * FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice("Avgas", 2, txB.Date) * mult, 2);

                Assert.Equal(dateA.ToLocalTime().Date, txA.Date.Date);
                Assert.Equal(dateB.ToLocalTime().Date, txB.Date.Date);
                Assert.InRange(Math.Abs(txA.Amount - expectedA), 0.0, 0.01);
                Assert.InRange(Math.Abs(txB.Amount - expectedB), 0.0, 0.01);
                Assert.NotEqual(txA.Amount, txB.Amount);
            }
            finally
            {
                SafeDeleteDir(outA);
                SafeDeleteDir(outB);
            }
        }
    }
}
