using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class ContractLifecycleTests
    {
        private static async Task<(SqliteConnection Connection, DbContextOptions<AppDbContext> Options, Guid PilotId, Guid AircraftId)> SetupDbAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();

            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
            db.AircraftTypes.Add(type);
            db.Pilots.Add(new Pilot
            {
                Id = pilotId,
                Name = "Piloto Ciclo",
                Balance = 10_000.0,
                CurrentAirportICAO = "SBAA",
                Hangar =
                {
                    new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = type.Id,
                        Prefix = "PT-CIC",
                        CurrentLocationICAO = "SBAA",
                        FuelAmount = 30.0
                    }
                }
            });
            db.Airports.AddRange(
                new Airport { Id = Guid.NewGuid(), ICAO = "SBAA", Name = "Origem", Latitude = -23.50, Longitude = -46.50, Tier = 2 },
                new Airport { Id = Guid.NewGuid(), ICAO = "SBBB", Name = "Escala 1", Latitude = -23.00, Longitude = -46.00, Tier = 2 },
                new Airport { Id = Guid.NewGuid(), ICAO = "SBCC", Name = "Escala 2", Latitude = -22.50, Longitude = -45.50, Tier = 2 },
                new Airport { Id = Guid.NewGuid(), ICAO = "SBDD", Name = "Destino", Latitude = -22.00, Longitude = -45.00, Tier = 2 }
            );
            await db.SaveChangesAsync();

            return (connection, options, pilotId, aircraftId);
        }

        [Fact]
        public void Cancelar_SimplesMovido_RestauraOrigemDistanciaXpOriginaisEMantemPagamento()
        {
            DateTime now = new(2026, 12, 3, 10, 0, 0);
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Carga Expressa",
                OriginICAO = "SBAA",
                DestinationICAO = "SBDD",
                DistanceNM = 180.0,
                ExperienceGain = 90,
                RewardMoney = 2_400.0,
                ExpirationTime = now.AddHours(-1),
                SubId = "2.3.1"
            };

            ContractLifecycle.CaptureOriginalSnapshot(mission);
            mission.IsAccepted = true;
            mission.PilotId = Guid.NewGuid();
            mission.OriginICAO = "SBCC";
            mission.DistanceNM = 42.0;
            mission.ExperienceGain = 21;

            Assert.True(ContractLifecycle.HasMoved(mission, "SBCC"));

            ContractLifecycle.ReturnToBoard(mission, now, maxExpHours: 24);

            Assert.False(mission.IsAccepted);
            Assert.Null(mission.PilotId);
            Assert.Null(mission.ProgressData);
            Assert.Equal("SBAA", mission.OriginICAO);
            Assert.Equal(180.0, mission.DistanceNM);
            Assert.Equal(90, mission.ExperienceGain);
            Assert.Equal(2_400.0, mission.RewardMoney);
            Assert.Null(mission.OriginalOriginICAO);
            Assert.Null(mission.OriginalDistanceNM);
            Assert.Null(mission.OriginalExperienceGain);
            Assert.Equal(now.AddHours(24), mission.ExpirationTime);
        }

        [Fact]
        public void Cancelar_SemVoar_MantemOrigemDistanciaXpEPagamento()
        {
            DateTime now = new(2026, 12, 3, 10, 0, 0);
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Passageiro Regional",
                OriginICAO = "SBAA",
                DestinationICAO = "SBDD",
                DistanceNM = 150.0,
                ExperienceGain = 75,
                RewardMoney = 1_800.0,
                ExpirationTime = now.AddHours(12),
                SubId = "2.1.1"
            };

            ContractLifecycle.CaptureOriginalSnapshot(mission);
            mission.IsAccepted = true;
            mission.PilotId = Guid.NewGuid();

            Assert.False(ContractLifecycle.HasMoved(mission, "SBAA"));

            ContractLifecycle.ReturnToBoard(mission, now, maxExpHours: 24);

            Assert.False(mission.IsAccepted);
            Assert.Null(mission.PilotId);
            Assert.Equal("SBAA", mission.OriginICAO);
            Assert.Equal(150.0, mission.DistanceNM);
            Assert.Equal(75, mission.ExperienceGain);
            Assert.Equal(1_800.0, mission.RewardMoney);
            Assert.Equal(now.AddHours(24), mission.ExpirationTime);
        }

        [Fact]
        public async Task DuasPernasIntermediarias_DepoisCancelar_VoltaAOrigemOriginal()
        {
            var (connection, options, pilotId, aircraftId) = await SetupDbAsync();
            await using (connection)
            {
                var mission = new Mission
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilotId,
                    IsAccepted = true,
                    Title = "Frete Longo",
                    OriginICAO = "SBAA",
                    DestinationICAO = "SBDD",
                    DistanceNM = 122.0,
                    ExperienceGain = 110,
                    RewardMoney = 3_100.0,
                    SubId = "2.3.1"
                };
                ContractLifecycle.CaptureOriginalSnapshot(mission);

                await using (var db = new AppDbContext(options))
                {
                    db.Missions.Add(mission);
                    await db.SaveChangesAsync();
                }

                // Perna 1: SBAA -> SBBB
                await using (var db = new AppDbContext(options))
                {
                    var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBAA", "SBBB",
                        DateTime.Now.AddMinutes(-90), 30.0, 25.0, 40.0,
                        new List<Mission> { m }, new FlightQualityService(), flightDurationMinutes: 30.0);
                }

                // Perna 2: SBBB -> SBCC
                await using (var db = new AppDbContext(options))
                {
                    var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBBB", "SBCC",
                        DateTime.Now.AddMinutes(-45), 25.0, 20.0, 40.0,
                        new List<Mission> { m }, new FlightQualityService(), flightDurationMinutes: 30.0);
                }

                // Simula cancelamento no manifesto após duas pernas intermediárias
                await using (var db = new AppDbContext(options))
                {
                    var saved = await db.Missions.FirstAsync(x => x.Id == mission.Id);
                    Assert.Equal("SBCC", saved.OriginICAO);
                    Assert.Equal("SBAA", saved.OriginalOriginICAO);
                    Assert.Equal(122.0, saved.OriginalDistanceNM);
                    Assert.Equal(110, saved.OriginalExperienceGain);

                    ContractLifecycle.ReturnToBoard(saved, DateTime.Now, 24);
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var cancelled = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    Assert.False(cancelled.IsAccepted);
                    Assert.Null(cancelled.PilotId);
                    Assert.Equal("SBAA", cancelled.OriginICAO);
                    Assert.Equal(122.0, cancelled.DistanceNM);
                    Assert.Equal(110, cancelled.ExperienceGain);
                    Assert.Equal(3_100.0, cancelled.RewardMoney);
                    Assert.Null(cancelled.OriginalOriginICAO);
                    Assert.Null(cancelled.OriginalDistanceNM);
                    Assert.Null(cancelled.OriginalExperienceGain);
                }
            }
        }

        [Fact]
        public void ContratoAntigoSemSnapshot_RespeitaRegrasLegadas()
        {
            var multiWithProgress = new Mission
            {
                OriginICAO = "SBBB",
                DestinationICAO = "SBDD",
                SubId = "pinga_pinga",
                ProgressData = MissionProgressCodec.Serialize(
                    new MissionProgress(1, Array.Empty<string>(), 20.0, OriginalOriginIcao: "SBAA", OriginalDistanceNm: 140.0))
            };
            Assert.Equal("SBAA", ContractLifecycle.ResolveOriginalOrigin(multiWithProgress));
            Assert.Equal(140.0, ContractLifecycle.ResolveOriginalDistance(multiWithProgress));

            var triangleWithoutProgress = new Mission
            {
                OriginICAO = "SBBB",
                DestinationICAO = "SBAA",
                SubId = "navegacao_vfr"
            };
            Assert.Equal("SBAA", ContractLifecycle.ResolveOriginalOrigin(triangleWithoutProgress));

            var legacySimple = new Mission
            {
                OriginICAO = "SBBB",
                DestinationICAO = "SBDD",
                SubId = "2.3.1"
            };
            Assert.Equal("SBBB", ContractLifecycle.ResolveOriginalOrigin(legacySimple));
        }

        [Fact]
        public async Task ReturnToMarket_SimplesComExigenciaNaoCumprida_NaoDeixaOrigemIgualDestino()
        {
            var (connection, options, pilotId, aircraftId) = await SetupDbAsync();
            await using (connection)
            {
                double distAaToDd = Math.Round(LocationUtils.CalculateDistance(-23.50, -46.50, -22.00, -45.00), 0);
                var mission = new Mission
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilotId,
                    IsAccepted = true,
                    Title = "Navegação com Reporte",
                    OriginICAO = "SBAA",
                    DestinationICAO = "SBDD",
                    DistanceNM = distAaToDd,
                    ExperienceGain = 95,
                    RewardMoney = 1_400.0,
                    OverflyWaypoints = "P:WP1@-22.8,-45.7,2.0,3000",
                    SubId = "navegacao_vfr_ida"
                };
                ContractLifecycle.CaptureOriginalSnapshot(mission);

                await using (var db = new AppDbContext(options))
                {
                    db.Missions.Add(mission);
                    await db.SaveChangesAsync();
                }

                // Perna intermediária para SBBB (ainda sem visitar o waypoint)
                await using (var db = new AppDbContext(options))
                {
                    var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBAA", "SBBB",
                        DateTime.Now.AddMinutes(-90), 30.0, 25.0, 40.0,
                        new List<Mission> { m }, new FlightQualityService(), flightDurationMinutes: 30.0,
                        visitedWaypoints: new HashSet<string>());
                }

                // Pouso no destino SBDD sem cumprir o sobrevoo -> returnToMarket
                await using (var db = new AppDbContext(options))
                {
                    var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    var outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBBB", "SBDD",
                        DateTime.Now.AddMinutes(-45), 25.0, 20.0, 80.0,
                        new List<Mission> { m }, new FlightQualityService(), flightDurationMinutes: 40.0,
                        visitedWaypoints: new HashSet<string>());

                    Assert.Single(outcome.IncompleteReasons);
                }

                await using (var db = new AppDbContext(options))
                {
                    var returned = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    Assert.False(returned.IsAccepted);
                    Assert.Null(returned.PilotId);
                    Assert.Null(returned.ProgressData);
                    Assert.Equal("SBAA", returned.OriginICAO);
                    Assert.NotEqual(returned.DestinationICAO, returned.OriginICAO);
                    Assert.Equal(distAaToDd, returned.DistanceNM);
                    Assert.Equal(95, returned.ExperienceGain);
                    Assert.Equal(1_400.0, returned.RewardMoney);
                    Assert.Null(returned.OriginalOriginICAO);
                }
            }
        }

        [Fact]
        public async Task ProcessTotalLoss_SimplesMovido_VoltaAOrigemOriginal()
        {
            var (connection, options, pilotId, aircraftId) = await SetupDbAsync();
            await using (connection)
            {
                var mission = new Mission
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilotId,
                    IsAccepted = true,
                    Title = "Carga em Trânsito",
                    OriginICAO = "SBAA",
                    DestinationICAO = "SBDD",
                    DistanceNM = 122.0,
                    ExperienceGain = 88,
                    RewardMoney = 2_000.0,
                    SubId = "2.3.1"
                };
                ContractLifecycle.CaptureOriginalSnapshot(mission);
                mission.OriginICAO = "SBBB";
                mission.DistanceNM = 82.0;

                await using (var db = new AppDbContext(options))
                {
                    db.Missions.Add(mission);
                    await db.SaveChangesAsync();
                }

                await using (var db = new AppDbContext(options))
                {
                    var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    await new FlightService(db, null!, null!).ProcessTotalLossAsync(
                        pilotId, aircraftId, originIcao: "SBBB", crashSiteIcao: "SBCC",
                        flightDurationMinutes: 20.0, distanceNM: 30.0, activeMissions: new List<Mission> { m });
                }

                await using (var db = new AppDbContext(options))
                {
                    var returned = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                    Assert.False(returned.IsAccepted);
                    Assert.Null(returned.PilotId);
                    Assert.Equal("SBAA", returned.OriginICAO);
                    Assert.Equal(122.0, returned.DistanceNM);
                    Assert.Equal(88, returned.ExperienceGain);
                    Assert.Equal(2_000.0, returned.RewardMoney);
                    Assert.Null(returned.OriginalOriginICAO);
                }
            }
        }

        [Fact]
        public async Task DoisContratosComDestinosDistintos_EntregarUmMantemOutro()
        {
            var (connection, options, pilotId, aircraftId) = await SetupDbAsync();
            await using (connection)
            {
                var m1 = new Mission
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilotId,
                    IsAccepted = true,
                    Title = "Entrega 1",
                    OriginICAO = "SBAA",
                    DestinationICAO = "SBBB",
                    DistanceNM = 41.0,
                    ExperienceGain = 40,
                    RewardMoney = 900.0,
                    SubId = "2.3.1"
                };
                var m2 = new Mission
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilotId,
                    IsAccepted = true,
                    Title = "Entrega 2",
                    OriginICAO = "SBAA",
                    DestinationICAO = "SBDD",
                    DistanceNM = 122.0,
                    ExperienceGain = 90,
                    RewardMoney = 2_200.0,
                    SubId = "2.3.1"
                };
                ContractLifecycle.CaptureOriginalSnapshot(m1);
                ContractLifecycle.CaptureOriginalSnapshot(m2);

                await using (var db = new AppDbContext(options))
                {
                    db.Missions.AddRange(m1, m2);
                    await db.SaveChangesAsync();
                }

                Application.DTOs.FlightOutcome outcome;
                await using (var db = new AppDbContext(options))
                {
                    var list = await db.Missions.AsNoTracking().ToListAsync();
                    outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                        pilotId, aircraftId, "SBAA", "SBBB",
                        DateTime.Now.AddMinutes(-30), 30.0, 24.0, 41.0,
                        list, new FlightQualityService(), flightDurationMinutes: 30.0);
                }

                Assert.True(outcome.Success);
                Assert.Equal(1, outcome.CompletedMissions);
                Assert.Equal(1, outcome.RemainingMissions);
                Assert.Equal(900.0, outcome.Revenue);

                await using (var db = new AppDbContext(options))
                {
                    Assert.Null(await db.Missions.FindAsync(m1.Id));
                    var remaining = await db.Missions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == m2.Id);
                    Assert.NotNull(remaining);
                    Assert.True(remaining!.IsAccepted);
                    Assert.Equal("SBBB", remaining.OriginICAO);
                    Assert.Equal("SBAA", remaining.OriginalOriginICAO);
                    Assert.Equal(122.0, remaining.OriginalDistanceNM);
                    Assert.Equal(90, remaining.OriginalExperienceGain);
                }
            }
        }

        [Fact]
        public async Task Schema_BancoAntigo_GanhaColunasDeCicloDoContrato()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var missionId = Guid.NewGuid();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = @"
                    CREATE TABLE Missions (
                        Id TEXT PRIMARY KEY COLLATE NOCASE,
                        Title TEXT NOT NULL DEFAULT '',
                        Description TEXT NOT NULL DEFAULT '',
                        OriginICAO TEXT NOT NULL DEFAULT '',
                        DestinationICAO TEXT NOT NULL DEFAULT '',
                        OriginMsfsIdent TEXT NULL,
                        DestinationMsfsIdent TEXT NULL,
                        PayloadLbs REAL NOT NULL DEFAULT 0,
                        PassengerCount INTEGER NOT NULL DEFAULT 0,
                        LuggageWeightLbs REAL NOT NULL DEFAULT 0,
                        CargoWeightLbs REAL NOT NULL DEFAULT 0,
                        Urgency REAL NOT NULL DEFAULT 1,
                        RewardMoney REAL NOT NULL DEFAULT 0,
                        ExperienceGain INTEGER NOT NULL DEFAULT 0,
                        DistanceNM REAL NOT NULL DEFAULT 0,
                        ExpirationTime TEXT NOT NULL DEFAULT '2026-12-01T00:00:00Z',
                        IsAccepted INTEGER NOT NULL DEFAULT 0,
                        PilotId TEXT NULL,
                        RequiredPhase INTEGER NOT NULL DEFAULT 1,
                        RequiredCategory INTEGER NOT NULL DEFAULT 1,
                        MissionCategoryType TEXT NOT NULL DEFAULT 'Instrucao',
                        SubId TEXT NULL,
                        RequiredTouchAndGoes INTEGER NOT NULL DEFAULT 0,
                        OverflyWaypoints TEXT NULL,
                        ContractData TEXT NULL,
                        CargoKind TEXT NULL,
                        CargoName TEXT NULL,
                        ProgressData TEXT NULL
                    );
                    INSERT INTO Missions (Id, Title, OriginICAO, DestinationICAO)
                    VALUES (@id, 'Contrato legado', 'SBAA', 'SBBB');
                ";
                var p = cmd.CreateParameter();
                p.ParameterName = "@id";
                p.Value = missionId.ToString().ToUpperInvariant();
                cmd.Parameters.Add(p);
                await cmd.ExecuteNonQueryAsync();
            }

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            await using (var db = new AppDbContext(options))
            {
                await db.EnsureSchemaUpdatedAsync();
                await db.EnsureSchemaUpdatedAsync(); // Idempotente
            }

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.FirstOrDefaultAsync(x => x.Id == missionId);
                Assert.NotNull(m);
                Assert.Null(m!.OriginalOriginICAO);
                Assert.Null(m.OriginalDistanceNM);
                Assert.Null(m.OriginalExperienceGain);

                m.OriginalOriginICAO = "SBAA";
                m.OriginalDistanceNM = 95.0;
                m.OriginalExperienceGain = 48;
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == missionId);
                Assert.Equal("SBAA", m.OriginalOriginICAO);
                Assert.Equal(95.0, m.OriginalDistanceNM);
                Assert.Equal(48, m.OriginalExperienceGain);
            }
        }

        [Fact]
        public void CanCompleteOffFieldByGround_AvaliaExigencias()
        {
            Assert.True(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = "2.3.1" }));
            Assert.True(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = null }));
            Assert.False(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = "3.5.2", RequiredTouchAndGoes = 2 }));
            Assert.False(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = "navegacao_vfr_ida", OverflyWaypoints = "P:WP1@-23,-46,2,3000" }));
            Assert.False(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = "pinga_pinga", ContractData = "{}" }));
            Assert.False(ContractLifecycle.CanCompleteOffFieldByGround(new Mission { SubId = "navegacao_vfr" }));
        }
    }
}
