using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Enums;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Services;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Services
{
    public class FlightServiceOffFieldLandingTests
    {
        private static async Task<(SqliteConnection Connection, DbContextOptions<AppDbContext> Options)> CreateInMemoryDbAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();

            db.Airports.AddRange(
                new Airport { ICAO = "SBJD", Name = "Jundiaí", Latitude = -23.18, Longitude = -46.94, Tier = 1 },
                new Airport { ICAO = "SBBP", Name = "Bragança Paulista", Latitude = -22.98, Longitude = -46.54, Tier = 2 },
                new Airport { ICAO = "SBSJ", Name = "São José dos Campos", Latitude = -23.2289, Longitude = -45.8625, Tier = 1 },
                new Airport { ICAO = "SBST", Name = "Santos", Latitude = -23.9250, Longitude = -46.2981, Tier = 2 }
            );
            await db.SaveChangesAsync();

            return (connection, options);
        }

        [Fact]
        public async Task Pouso_fora_de_pista_mantem_contratos_simples_e_triangulo_cobra_resgate_e_taxas()
        {
            var (connection, options) = await CreateInMemoryDbAsync();
            await using (connection)
            {
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();
                var simpleId = Guid.NewGuid();
                var triangleId = Guid.NewGuid();
                var initialClock = new DateTime(2026, 11, 22, 14, 0, 0, DateTimeKind.Utc);

                var contract = new MultiStopContractData
                {
                    Stops = new List<StopPoint>
                    {
                        new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                        new() { Icao = "SBBP", Lat = -22.98, Lon = -46.54, ElevationFt = 2800 }
                    },
                    RequireNoRefuel = false,
                    StopMode = "full_stop"
                };

                var simpleMission = new Mission
                {
                    Id = simpleId,
                    PilotId = pilotId,
                    IsAccepted = true,
                    OriginICAO = "SBJD",
                    DestinationICAO = "SBSJ",
                    DistanceNM = 60.0,
                    RewardMoney = 1_500.0,
                    ExperienceGain = 60,
                    Title = "Frete Regional",
                    SubId = "2.3.1",
                    OriginalOriginICAO = "SBJD",
                    OriginalDistanceNM = 60.0,
                    OriginalExperienceGain = 60
                };

                var triangleMission = new Mission
                {
                    Id = triangleId,
                    PilotId = pilotId,
                    IsAccepted = true,
                    OriginICAO = "SBST",
                    DestinationICAO = "SBJD",
                    DistanceNM = 110.0,
                    RewardMoney = 1_200.0,
                    ExperienceGain = 80,
                    Title = "Triângulo VFR",
                    SubId = "navegacao_vfr",
                    ContractData = JsonSerializer.Serialize(contract),
                    ProgressData = MissionProgressCodec.Serialize(
                        new MissionProgress(1, Array.Empty<string>(), 25.0, OriginalOriginIcao: "SBJD", OriginalDistanceNm: 170.0)),
                    OriginalOriginICAO = "SBJD",
                    OriginalDistanceNM = 170.0,
                    OriginalExperienceGain = 80
                };

                await using (var db = new AppDbContext(options))
                {
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                    db.AircraftTypes.Add(type);

                    var aircraft = new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-OFF",
                        FuelAmount = 25.0,
                        EngineCondition = 100.0,
                        TiresCondition = 100.0,
                        AirframeCondition = 100.0,
                        AvionicsCondition = 100.0
                    };

                    var pilot = new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Pouso Forçado",
                        Balance = 10_000.0,
                        Difficulty = DifficultyMode.Medium,
                        ExperiencePoints = 100,
                        CareerClockUtc = initialClock,
                        Hangar = { aircraft }
                    };
                    db.Pilots.Add(pilot);
                    db.Missions.AddRange(simpleMission, triangleMission);
                    await db.SaveChangesAsync();
                }

                // Simula um tracker que teria tentado completar a 2ª escala, mas pouso fora de pista não conta escala
                var tracker = new MultiStopTracker();
                tracker.Configure(contract, initialIsOnGround: true);
                tracker.RestoreProgress(1, 25.0);
                tracker.Update(isOnGround: false, -23.9250, -46.2981, 90.0, 24.0, 10.0);
                tracker.Update(isOnGround: true, -22.98, -46.54, 1.0, 18.0, 6.0);

                Application.DTOs.FlightOutcome outcome;
                await using (var serviceContext = new AppDbContext(options))
                {
                    var active = await serviceContext.Missions.AsNoTracking().ToListAsync();
                    var service = new FlightService(serviceContext, null!, null!);

                    outcome = await service.ProcessFlightFinishAsync(
                        pilotId: pilotId,
                        aircraftId: aircraftId,
                        originIcao: "SBJD",
                        destinationIcao: "SBBP",
                        startTime: DateTime.Now.AddMinutes(-60),
                        initialFuel: 25.0,
                        finalFuel: 18.0,
                        distanceNM: 45.2,
                        activeMissions: active,
                        qualityService: new FlightQualityService(),
                        isOffFieldLanding: true,
                        nearestDistance: 10.0,
                        flightDurationMinutes: 60.0,
                        trackers: new MissionTrackerResults(MultiStop: tracker));
                }

                Assert.False(outcome.Success);
                Assert.True(outcome.IsOffFieldLanding);
                Assert.Equal(2, outcome.RemainingMissions);
                Assert.Equal(0, outcome.CompletedMissions);
                Assert.Equal(0, outcome.Revenue);
                Assert.Equal(400.0, outcome.RecoveryFee, 2); // 300 + 10 * 10
                Assert.True(outcome.LandingFee > 0);
                Assert.True(outcome.XP > 0);

                await using var check = new AppDbContext(options);
                var savedSimple = await check.Missions.AsNoTracking().FirstAsync(m => m.Id == simpleId);
                Assert.True(savedSimple.IsAccepted);
                Assert.Equal("SBBP", savedSimple.OriginICAO);
                Assert.Equal("SBJD", savedSimple.OriginalOriginICAO);
                Assert.True(savedSimple.DistanceNM > 0);

                var savedTriangle = await check.Missions.AsNoTracking().FirstAsync(m => m.Id == triangleId);
                Assert.True(savedTriangle.IsAccepted);
                Assert.Equal("SBBP", savedTriangle.OriginICAO);
                Assert.Equal("SBJD", savedTriangle.OriginalOriginICAO);
                var progress = MissionProgressCodec.Deserialize(savedTriangle.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal(1, progress!.CompletedStops); // Não contou nova escala no pouso fora de pista

                var transactions = await check.FinancialTransactions.Where(t => t.PilotId == pilotId).ToListAsync();
                Assert.Contains(transactions, t => t.Category == "Transporte da aeronave" && Math.Abs(t.Amount - 400.0) < 0.01);
                Assert.Contains(transactions, t => t.Category == "Taxa de Pouso");

                var updatedPilot = await check.Pilots.FindAsync(pilotId);
                Assert.NotNull(updatedPilot);
                Assert.True(updatedPilot!.CareerClockUtc > initialClock);
                Assert.Equal(100 + outcome.XP, updatedPilot.ExperiencePoints);
                Assert.Equal(10_000.0 - outcome.LandingFee - outcome.RecoveryFee, updatedPilot.Balance, 2);
            }
        }

        [Fact]
        public async Task Pouso_fora_de_pista_junto_ao_destino_entrega_simples_por_terra_com_metade_e_mantem_exigencia()
        {
            var (connection, options) = await CreateInMemoryDbAsync();
            await using (connection)
            {
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();
                var simpleId = Guid.NewGuid();
                var tglId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Junto Destino",
                        Balance = 1_000.0,
                        Difficulty = DifficultyMode.Medium,
                        Hangar =
                        {
                            new PilotAircraft
                            {
                                Id = aircraftId,
                                PilotId = pilotId,
                                AircraftTypeId = type.Id,
                                Prefix = "PT-DST",
                                FuelAmount = 25.0
                            }
                        }
                    });
                    db.Missions.AddRange(
                        new Mission
                        {
                            Id = simpleId,
                            PilotId = pilotId,
                            IsAccepted = true,
                            OriginICAO = "SBJD",
                            DestinationICAO = "SBBP",
                            RewardMoney = 1_000.0,
                            PassengerCount = 1,
                            Title = "Frete Simples",
                            SubId = "2.3.1",
                            OriginalOriginICAO = "SBJD",
                            OriginalDistanceNM = 25.0,
                            OriginalExperienceGain = 20
                        },
                        new Mission
                        {
                            Id = tglId,
                            PilotId = pilotId,
                            IsAccepted = true,
                            OriginICAO = "SBJD",
                            DestinationICAO = "SBBP",
                            RewardMoney = 800.0,
                            RequiredTouchAndGoes = 2,
                            Title = "Circuito TGL",
                            SubId = "3.5.2",
                            OriginalOriginICAO = "SBJD",
                            OriginalDistanceNM = 25.0,
                            OriginalExperienceGain = 30
                        });
                    await db.SaveChangesAsync();
                }

                Application.DTOs.FlightOutcome outcome;
                await using (var db = new AppDbContext(options))
                {
                    var active = await db.Missions.AsNoTracking().ToListAsync();
                    outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBJD", "SBBP",
                        DateTime.Now.AddMinutes(-30), 25.0, 20.0, 25.0,
                        active, new FlightQualityService(),
                        isOffFieldLanding: true, nearestDistance: 2.0, flightDurationMinutes: 30.0);
                }

                Assert.False(outcome.Success);
                Assert.True(outcome.IsOffFieldLanding);
                Assert.Equal(1, outcome.CompletedMissions);
                Assert.Equal(1, outcome.RemainingMissions);
                Assert.Equal(500.0, outcome.Revenue, 2); // 1000 * 0.5
                Assert.Equal(320.0, outcome.RecoveryFee, 2); // 300 + 2 * 10
                Assert.True(outcome.LandingFee > 0);

                await using var check = new AppDbContext(options);
                Assert.Null(await check.Missions.FindAsync(simpleId));
                var remainingTgl = await check.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == tglId);
                Assert.NotNull(remainingTgl);
                Assert.True(remainingTgl!.IsAccepted);
                Assert.Equal("SBBP", remainingTgl.OriginICAO);

                var updatedPilot = await check.Pilots.FindAsync(pilotId);
                Assert.Equal(1_000.0 + 500.0 - outcome.LandingFee - 320.0, updatedPilot!.Balance, 2);
            }
        }

        [Fact]
        public async Task Pouso_fora_de_pista_aplica_dificuldade_e_permite_saldo_negativo()
        {
            var (connection, options) = await CreateInMemoryDbAsync();
            await using (connection)
            {
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Saldo Baixo",
                        Balance = 100.0,
                        Difficulty = DifficultyMode.Hard, // CostMultiplier = 1.15
                        Hangar =
                        {
                            new PilotAircraft
                            {
                                Id = aircraftId,
                                PilotId = pilotId,
                                AircraftTypeId = type.Id,
                                Prefix = "PT-NEG",
                                FuelAmount = 20.0
                            }
                        }
                    });
                    await db.SaveChangesAsync();
                }

                Application.DTOs.FlightOutcome outcome;
                await using (var db = new AppDbContext(options))
                {
                    outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBJD", "SBBP",
                        DateTime.Now.AddMinutes(-20), 20.0, 16.0, 15.0,
                        new List<Mission>(), new FlightQualityService(),
                        isOffFieldLanding: true, nearestDistance: 10.0, flightDurationMinutes: 20.0);
                }

                // (300 + 10 * 10) * 1.15 = 460.0
                Assert.Equal(460.0, outcome.RecoveryFee, 2);

                await using var check = new AppDbContext(options);
                var updatedPilot = await check.Pilots.FindAsync(pilotId);
                Assert.NotNull(updatedPilot);
                Assert.True(updatedPilot!.Balance < 0);
                Assert.Equal(100.0 - outcome.LandingFee - outcome.RecoveryFee, updatedPilot.Balance, 2);
            }
        }

        [Fact]
        public async Task Pouso_fora_de_pista_com_terrainDamageApplied_true_nao_altera_pneus_nem_celula()
        {
            var (connection, options) = await CreateInMemoryDbAsync();
            await using (connection)
            {
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                    db.AircraftTypes.Add(type);

                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Sem Dano Duplicado",
                        Hangar =
                        {
                            new PilotAircraft
                            {
                                Id = aircraftId,
                                PilotId = pilotId,
                                AircraftTypeId = type.Id,
                                Prefix = "PT-TRN",
                                FuelAmount = 20.0,
                                TiresCondition = 82.0,
                                AirframeCondition = 91.0
                            }
                        }
                    });
                    await db.SaveChangesAsync();
                }

                await using var serviceContext = new AppDbContext(options);
                var service = new FlightService(serviceContext, null!, null!);

                await service.ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBJD",
                    destinationIcao: "SBBP",
                    startTime: DateTime.Now.AddMinutes(-30),
                    initialFuel: 20.0,
                    finalFuel: 16.0,
                    distanceNM: 20.0,
                    activeMissions: new List<Mission>(),
                    qualityService: new FlightQualityService(),
                    tiresCondition: 82.0,
                    airframeCondition: 91.0,
                    isOffFieldLanding: true,
                    nearestDistance: 12.0,
                    flightDurationMinutes: 30.0,
                    terrainDamageApplied: true
                );

                await using var check = new AppDbContext(options);
                var updatedAircraft = await check.PilotAircrafts.FindAsync(aircraftId);
                Assert.NotNull(updatedAircraft);
                Assert.Equal(82.0, updatedAircraft!.TiresCondition, 2);
                Assert.Equal(91.0, updatedAircraft.AirframeCondition, 2);
            }
        }

        [Fact]
        public async Task Pouso_fora_de_pista_com_terrainDamageApplied_false_aplica_dano_em_pneus_e_celula()
        {
            var (connection, options) = await CreateInMemoryDbAsync();
            await using (connection)
            {
                var pilotId = Guid.NewGuid();
                var aircraftId = Guid.NewGuid();

                await using (var db = new AppDbContext(options))
                {
                    var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                    db.AircraftTypes.Add(type);

                    db.Pilots.Add(new Pilot
                    {
                        Id = pilotId,
                        Name = "Piloto Com Dano Terreno",
                        Hangar =
                        {
                            new PilotAircraft
                            {
                                Id = aircraftId,
                                PilotId = pilotId,
                                AircraftTypeId = type.Id,
                                Prefix = "PT-DMG",
                                FuelAmount = 20.0,
                                TiresCondition = 80.0,
                                AirframeCondition = 90.0
                            }
                        }
                    });
                    await db.SaveChangesAsync();
                }

                await using var serviceContext = new AppDbContext(options);
                var service = new FlightService(serviceContext, null!, null!);

                await service.ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBJD",
                    destinationIcao: "SBBP",
                    startTime: DateTime.Now.AddMinutes(-30),
                    initialFuel: 20.0,
                    finalFuel: 16.0,
                    distanceNM: 20.0,
                    activeMissions: new List<Mission>(),
                    qualityService: new FlightQualityService(),
                    tiresCondition: 80.0,
                    airframeCondition: 90.0,
                    isOffFieldLanding: true,
                    nearestDistance: 12.0,
                    flightDurationMinutes: 30.0,
                    terrainDamageApplied: false
                );

                await using var check = new AppDbContext(options);
                var updatedAircraft = await check.PilotAircrafts.FindAsync(aircraftId);
                Assert.NotNull(updatedAircraft);
                Assert.Equal(45.0, updatedAircraft!.TiresCondition, 2);
                Assert.Equal(70.0, updatedAircraft.AirframeCondition, 2);
            }
        }
    }
}
