using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Services;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    /// <summary>
    /// Revisão FASES-2A: só volta ao mercado o contrato que pousou no destino sem cumprir a exigência (TGL/pontos).
    /// Pouso intermediário (multi-leg) mantém a missão aceita, com a origem atualizada.
    /// </summary>
    public class UndeliveredMissionTests
    {
        private static async Task<(DbContextOptions<AppDbContext> options, Guid pilotId, Guid aircraftId)> SetupAsync(SqliteConnection connection, Mission mission)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
            db.Pilots.Add(new Pilot { Id = pilotId, Name = "Comandante Multi" });
            db.AircraftTypes.Add(type);
            db.PilotAircrafts.Add(new PilotAircraft { Id = aircraftId, PilotId = pilotId, AircraftTypeId = type.Id, Prefix = "PT-MLG", FuelAmount = 20.0 });
            mission.PilotId = pilotId;
            mission.IsAccepted = true;
            db.Missions.Add(mission);
            await db.SaveChangesAsync();
            return (options, pilotId, aircraftId);
        }

        private static Task<Application.DTOs.FlightOutcome> FinishAsync(AppDbContext db, Guid pilotId, Guid aircraftId, string landedAt, Mission mission, int tgl) =>
            new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                pilotId: pilotId, aircraftId: aircraftId, originIcao: "SBAA", destinationIcao: landedAt,
                startTime: DateTime.Now.AddHours(-1), initialFuel: 20.0, finalFuel: 15.0, distanceNM: 50.0,
                activeMissions: new List<Mission> { mission }, qualityService: new FlightQualityService(),
                flightDurationMinutes: 40.0, visitedWaypoints: new HashSet<string>(), touchAndGoCount: tgl);

        [Fact]
        public async Task Pouso_intermediario_mantem_a_missao_aceita()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var mission = new Mission { Id = Guid.NewGuid(), Title = "Carga", OriginICAO = "SBAA", DestinationICAO = "SBCC", RewardMoney = 1000, SubId = "2.3.1" };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await FinishAsync(db, pilotId, aircraftId, "SBBB", m, 0);
            }
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.FirstAsync(x => x.Id == mission.Id);
                Assert.True(m.IsAccepted);
                Assert.Equal(pilotId, m.PilotId);
                Assert.Equal("SBBB", m.OriginICAO);
            }
        }

        /// <summary>Decisão do usuário (2026-12-16): outro aeródromo dá XP, sem pagamento e sem concluir a missão.</summary>
        [Fact]
        public async Task Pouso_em_outro_aerodromo_da_XP_sem_pagar_nem_concluir()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var mission = new Mission { Id = Guid.NewGuid(), Title = "Carga", OriginICAO = "SBAA", DestinationICAO = "SBCC", RewardMoney = 1000, SubId = "2.3.1" };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);
            int xpBefore;

            await using (var db = new AppDbContext(options))
            {
                xpBefore = (await db.Pilots.AsNoTracking().FirstAsync(p => p.Id == pilotId)).ExperiencePoints;
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await FinishAsync(db, pilotId, aircraftId, "SBBB", m, 0);
            }
            await using (var db = new AppDbContext(options))
            {
                Assert.True((await db.Pilots.FirstAsync(p => p.Id == pilotId)).ExperiencePoints > xpBefore);
                Assert.DoesNotContain(await db.FinancialTransactions.ToListAsync(), t => t.Type == TransactionType.Income);
                var m = await db.Missions.FirstAsync(x => x.Id == mission.Id);
                Assert.True(m.IsAccepted);
            }
        }

        [Fact]
        public async Task Circuito_incompleto_no_destino_volta_ao_mercado_com_o_mesmo_valor()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var mission = new Mission { Id = Guid.NewGuid(), Title = "Circuito", OriginICAO = "SBAA", DestinationICAO = "SBAA", RewardMoney = 700, SubId = "3.5.2", RequiredTouchAndGoes = 4 };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await FinishAsync(db, pilotId, aircraftId, "SBAA", m, 2);
            }
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.FirstAsync(x => x.Id == mission.Id);
                Assert.False(m.IsAccepted);
                Assert.Null(m.PilotId);
                Assert.Equal(700, m.RewardMoney);
            }
        }

        [Fact]
        public async Task Pouso_intermediario_salva_progresso_e_mantem_maior_entre_voos()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo VFR",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                RewardMoney = 900,
                SubId = "navegacao_vfr",
                OverflyWaypoints = "P:Ponto de Reporte VFR@-23.5,-46.0,2.0,3000",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            var tracker1 = new MultiStopTracker();
            tracker1.Configure(contract, initialIsOnGround: true);
            tracker1.Update(isOnGround: false, -23.2289, -45.8625, 90.0, 30.0, 10.0);
            tracker1.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 24.0, 6.0);

            var visited1 = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Ponto de Reporte VFR",
                "Ponto de Outra Missão"
            };

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 30.0,
                    finalFuel: 25.0,
                    distanceNM: 45.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: visited1, MultiStop: tracker1),
                    finalFuelGal: 24.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.True(saved.IsAccepted);
                Assert.Equal("SBST", saved.OriginICAO);
                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal(1, progress!.CompletedStops);
                Assert.Equal(new[] { "Ponto de Reporte VFR" }, progress.VisitedWaypoints);
                Assert.Equal(24.0, progress.LastSegmentFuelGal);
                Assert.False(progress.RefuelViolation);
                Assert.False(progress.OrderViolation);
                Assert.Null(progress.FailureReason);
            }

            // Segundo pouso intermediário com tracker zerado: progresso nunca diminui
            var trackerEmpty = new MultiStopTracker();
            trackerEmpty.Configure(contract, initialIsOnGround: true);
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBST",
                    destinationIcao: "SDCO",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 24.0,
                    finalFuel: 20.0,
                    distanceNM: 40.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 30.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>(), MultiStop: trackerEmpty),
                    finalFuelGal: 19.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal(1, progress!.CompletedStops);
                Assert.Equal(new[] { "Ponto de Reporte VFR" }, progress.VisitedWaypoints);
                Assert.Equal(19.0, progress.LastSegmentFuelGal);
            }
        }

        [Fact]
        public async Task Voo_invalidado_nao_altera_progresso_da_missao()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            string initialProgress = MissionProgressCodec.Serialize(new MissionProgress(1, new[] { "Ponto A" }, 25.0));
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo VFR",
                OriginICAO = "SBST",
                DestinationICAO = "SBSJ",
                RewardMoney = 900,
                SubId = "navegacao_vfr",
                OverflyWaypoints = "P:Ponto A@-23.5,-46.0,2.0,3000",
                ProgressData = initialProgress
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBST",
                    destinationIcao: "SBSJ",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 25.0,
                    finalFuel: 22.0,
                    distanceNM: 40.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 30.0,
                    isFlightInvalidated: true,
                    invalidationReason: "Combustível alterado",
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>()),
                    finalFuelGal: 21.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.Equal(initialProgress, saved.ProgressData);
            }
        }

        [Fact]
        public async Task Missao_que_volta_ao_mercado_limpa_progresso()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Circuito",
                OriginICAO = "SBAA",
                DestinationICAO = "SBAA",
                RewardMoney = 700,
                SubId = "3.5.2",
                RequiredTouchAndGoes = 4,
                ProgressData = MissionProgressCodec.Serialize(new MissionProgress(0, new[] { "WP1" }, 18.0))
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await FinishAsync(db, pilotId, aircraftId, "SBAA", m, 2);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.False(saved.IsAccepted);
                Assert.Null(saved.PilotId);
                Assert.Null(saved.ProgressData);
            }
        }

        [Fact]
        public async Task Schema_BancoAntigo_GanhaColunaProgressData()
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
                        CargoName TEXT NULL
                    );
                    INSERT INTO Missions (Id, Title, OriginICAO, DestinationICAO)
                    VALUES (@id, 'Triângulo antigo', 'SBSJ', 'SBSJ');
                ";
                var p = cmd.CreateParameter();
                p.ParameterName = "@id";
                p.Value = missionId.ToString();
                cmd.Parameters.Add(p);
                await cmd.ExecuteNonQueryAsync();
            }

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            await using (var db = new AppDbContext(options))
            {
                await db.EnsureSchemaUpdatedAsync();
            }

            string progressJson = MissionProgressCodec.Serialize(new MissionProgress(1, new[] { "WP1" }, 22.5));
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.FirstOrDefaultAsync(x => x.Id == missionId);
                Assert.NotNull(m);
                Assert.Null(m!.ProgressData);
                m.ProgressData = progressJson;
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == missionId);
                Assert.NotNull(m);
                Assert.Equal(progressJson, m!.ProgressData);
            }
        }

        [Fact]
        public async Task Pouso_intermediario_com_violacao_grava_no_ProgressData()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBDN", Lat = -22.1969, Lon = -49.9261, ElevationFt = 1476 },
                    new() { Icao = "SDCO", Lat = -23.4808, Lon = -47.4897, ElevationFt = 2077 }
                },
                RequireNoRefuel = true,
                StopMode = "full_stop"
            };

            var multiMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Pinga-Pinga",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                RewardMoney = 1200,
                SubId = "pinga_pinga",
                ContractData = JsonSerializer.Serialize(contract)
            };

            var otherMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Carga com reporte",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBGR",
                RewardMoney = 500,
                SubId = "2.3.1",
                OverflyWaypoints = "P:WP1@-23.5,-46.0,2.0,3000"
            };

            var (options, pilotId, aircraftId) = await SetupAsync(connection, multiMission);
            await using (var db = new AppDbContext(options))
            {
                otherMission.PilotId = pilotId;
                otherMission.IsAccepted = true;
                db.Missions.Add(otherMission);
                await db.SaveChangesAsync();
            }

            // Simula voo com reabastecimento entre escalas seguido de pouso intermediário em SBDN
            var tracker = new MultiStopTracker();
            tracker.Configure(contract, initialIsOnGround: true);
            tracker.Update(isOnGround: false, -23.2289, -45.8625, 90.0, 50.0, 10.0);
            tracker.Update(isOnGround: false, -22.5, -48.0, 95.0, 35.0, 10.0);
            tracker.Update(isOnGround: true, -22.1969, -49.9261, 1.0, 42.0, 6.0);
            Assert.True(tracker.RefuelViolationDetected);

            await using (var db = new AppDbContext(options))
            {
                var m1 = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == multiMission.Id);
                var m2 = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == otherMission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBDN",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 50.0,
                    finalFuel: 42.0,
                    distanceNM: 120.0,
                    activeMissions: new List<Mission> { m1, m2 },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 60.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>(), MultiStop: tracker),
                    finalFuelGal: 42.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var savedMulti = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == multiMission.Id);
                Assert.True(savedMulti.IsAccepted);
                var multiProg = MissionProgressCodec.Deserialize(savedMulti.ProgressData);
                Assert.NotNull(multiProg);
                Assert.True(multiProg!.RefuelViolation);
                Assert.False(multiProg.OrderViolation);
                Assert.Equal("Reabasteceu entre escalas.", multiProg.FailureReason);

                // Missão não multi-escala não recebe a violação do MultiStopTracker
                var savedOther = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == otherMission.Id);
                var otherProg = MissionProgressCodec.Deserialize(savedOther.ProgressData);
                Assert.NotNull(otherProg);
                Assert.False(otherProg!.RefuelViolation);
                Assert.False(otherProg.OrderViolation);
                Assert.Null(otherProg.FailureReason);
            }

            // Segundo pouso intermediário com tracker limpo: violação gravada não é esquecida
            var cleanTracker = new MultiStopTracker();
            cleanTracker.Configure(contract, initialIsOnGround: true);
            await using (var db = new AppDbContext(options))
            {
                var m1 = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == multiMission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBDN",
                    destinationIcao: "SDCO",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 42.0,
                    finalFuel: 34.0,
                    distanceNM: 110.0,
                    activeMissions: new List<Mission> { m1 },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 55.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>(), MultiStop: cleanTracker),
                    finalFuelGal: 34.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var savedMulti = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == multiMission.Id);
                var multiProg = MissionProgressCodec.Deserialize(savedMulti.ProgressData);
                Assert.NotNull(multiProg);
                Assert.True(multiProg!.RefuelViolation);
                Assert.False(multiProg.OrderViolation);
                Assert.Equal("Reabasteceu entre escalas.", multiProg.FailureReason);
            }
        }

        [Fact]
        public async Task Escala_PousoNaPrimeiraEscala_OutcomeTrazMensagemDeEscala()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo VFR",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                RewardMoney = 900,
                SubId = "navegacao_vfr",
                OverflyWaypoints = "P:Ponto de Reporte VFR@-23.5,-46.0,2.0,3000",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            var tracker1 = new MultiStopTracker();
            tracker1.Configure(contract, initialIsOnGround: true);
            tracker1.Update(isOnGround: false, -23.2289, -45.8625, 90.0, 30.0, 10.0);
            tracker1.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 24.0, 6.0);

            var visited1 = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Ponto de Reporte VFR"
            };

            Application.DTOs.FlightOutcome outcome;
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 30.0,
                    finalFuel: 25.0,
                    distanceNM: 45.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: visited1, MultiStop: tracker1),
                    finalFuelGal: 24.0);
            }

            Assert.True(outcome.Success);
            Assert.Single(outcome.PartialLegMessages);
            Assert.Contains("escala 1/2 cumprida em SBST", outcome.PartialLegMessages[0]);
            Assert.Equal(0, outcome.CompletedMissions);

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.True(saved.IsAccepted);
            }
        }

        [Fact]
        public async Task Escala_PrimeiraPerna_GuardaOrigemEDistanciaRestantePelasEscalas()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            const double sbsjLat = -23.2289;
            const double sbsjLon = -45.8625;
            double originalDistance = Math.Round(MultiLegContract.RouteDistanceNm(sbsjLat, sbsjLon, contract.Stops, sbsjLat, sbsjLon), 0);

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo VFR",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                DistanceNM = originalDistance,
                RewardMoney = 900,
                SubId = "navegacao_vfr",
                OverflyWaypoints = "P:Ponto de Reporte VFR@-23.5,-46.0,2.0,3000",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            double initialBalance;
            int initialXp;
            await using (var db = new AppDbContext(options))
            {
                db.Airports.AddRange(
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBSJ", Name = "São José dos Campos", Latitude = sbsjLat, Longitude = sbsjLon, ElevationFt = 2120 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBST", Name = "Base Aérea de Santos", Latitude = -23.9250, Longitude = -46.2981, ElevationFt = 10 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SDWL", Name = "Ilhabela", Latitude = -23.7500, Longitude = -45.4000, ElevationFt = 15 });
                await db.SaveChangesAsync();

                var pilot = await db.Pilots.AsNoTracking().FirstAsync(p => p.Id == pilotId);
                initialBalance = pilot.Balance;
                initialXp = pilot.ExperiencePoints;
            }

            var tracker1 = new MultiStopTracker();
            tracker1.Configure(contract, initialIsOnGround: true);
            tracker1.Update(isOnGround: false, sbsjLat, sbsjLon, 90.0, 30.0, 10.0);
            tracker1.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 24.0, 6.0);

            Application.DTOs.FlightOutcome outcome;
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 30.0,
                    finalFuel: 25.0,
                    distanceNM: 45.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(
                        VisitedWaypoints: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ponto de Reporte VFR" },
                        MultiStop: tracker1),
                    finalFuelGal: 24.0);
            }

            double expectedRemaining = Math.Round(
                MultiLegContract.RouteDistanceNm(
                    -23.9250, -46.2981,
                    new[] { contract.Stops[1] },
                    sbsjLat, sbsjLon),
                0);
            double directStraight = Math.Round(
                Domain.Utils.LocationUtils.CalculateDistance(-23.9250, -46.2981, sbsjLat, sbsjLon),
                0);
            Assert.NotEqual(directStraight, expectedRemaining);

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.True(saved.IsAccepted);
                Assert.Equal("SBST", saved.OriginICAO);
                Assert.Equal(expectedRemaining, saved.DistanceNM);

                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal("SBSJ", progress!.OriginalOriginIcao);
                Assert.Equal(originalDistance, progress.OriginalDistanceNm);

                var pilot = await db.Pilots.AsNoTracking().FirstAsync(p => p.Id == pilotId);
                Assert.True(pilot.ExperiencePoints > initialXp);
                Assert.Equal(0.0, outcome.Revenue);
                Assert.True(pilot.Balance <= initialBalance);
            }
        }

        [Fact]
        public async Task Escala_SegundaPerna_MantemOrigemOriginal()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            const double sbsjLat = -23.2289;
            const double sbsjLon = -45.8625;
            double originalDistance = Math.Round(MultiLegContract.RouteDistanceNm(sbsjLat, sbsjLon, contract.Stops, sbsjLat, sbsjLon), 0);

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo VFR",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                DistanceNM = originalDistance,
                RewardMoney = 900,
                SubId = "navegacao_vfr",
                OverflyWaypoints = "P:Ponto de Reporte VFR@-23.5,-46.0,2.0,3000",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                db.Airports.AddRange(
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBSJ", Name = "São José dos Campos", Latitude = sbsjLat, Longitude = sbsjLon, ElevationFt = 2120 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBST", Name = "Base Aérea de Santos", Latitude = -23.9250, Longitude = -46.2981, ElevationFt = 10 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SDWL", Name = "Ilhabela", Latitude = -23.7500, Longitude = -45.4000, ElevationFt = 15 });
                await db.SaveChangesAsync();
            }

            var tracker1 = new MultiStopTracker();
            tracker1.Configure(contract, initialIsOnGround: true);
            tracker1.Update(isOnGround: false, sbsjLat, sbsjLon, 90.0, 30.0, 10.0);
            tracker1.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 24.0, 6.0);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-2),
                    initialFuel: 30.0,
                    finalFuel: 24.0,
                    distanceNM: 45.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(
                        VisitedWaypoints: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ponto de Reporte VFR" },
                        MultiStop: tracker1),
                    finalFuelGal: 24.0);
            }

            var tracker2 = new MultiStopTracker();
            tracker2.Configure(contract, initialIsOnGround: true);
            tracker2.RestoreProgress(1, 24.0);
            tracker2.Update(isOnGround: false, -23.9250, -46.2981, 90.0, 24.0, 10.0);
            tracker2.Update(isOnGround: true, -23.7500, -45.4000, 1.0, 19.0, 6.0);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBST",
                    destinationIcao: "SDWL",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 24.0,
                    finalFuel: 19.0,
                    distanceNM: 50.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(
                        VisitedWaypoints: new HashSet<string>(),
                        MultiStop: tracker2),
                    finalFuelGal: 19.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.Equal("SDWL", saved.OriginICAO);
                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal(2, progress!.CompletedStops);
                Assert.Equal("SBSJ", progress.OriginalOriginIcao);
                Assert.Equal(originalDistance, progress.OriginalDistanceNm);
            }
        }

        [Fact]
        public async Task MultiStop_PousoNoDestinoSemEscalas_VoltaAoMercadoNaOrigemOriginal()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            const double sbsjLat = -23.2289;
            const double sbsjLon = -45.8625;
            const double sbgrLat = -23.4356;
            const double sbgrLon = -46.4731;
            double originalDistance = Math.Round(MultiLegContract.RouteDistanceNm(sbsjLat, sbsjLon, contract.Stops, sbgrLat, sbgrLon), 0);

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Pinga-Pinga Regional",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBGR",
                DistanceNM = originalDistance,
                RewardMoney = 1200,
                SubId = "pinga_pinga",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                db.Airports.AddRange(
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBSJ", Name = "São José dos Campos", Latitude = sbsjLat, Longitude = sbsjLon, ElevationFt = 2120 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBST", Name = "Base Aérea de Santos", Latitude = -23.9250, Longitude = -46.2981, ElevationFt = 10 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SDWL", Name = "Ilhabela", Latitude = -23.7500, Longitude = -45.4000, ElevationFt = 15 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Name = "Guarulhos", Latitude = sbgrLat, Longitude = sbgrLon, ElevationFt = 2461 });
                await db.SaveChangesAsync();
            }

            // Perna 1: pousa na escala SBST e grava snapshot da origem original SBSJ
            var tracker1 = new MultiStopTracker();
            tracker1.Configure(contract, initialIsOnGround: true);
            tracker1.Update(isOnGround: false, sbsjLat, sbsjLon, 90.0, 30.0, 10.0);
            tracker1.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 25.0, 6.0);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-2),
                    initialFuel: 30.0,
                    finalFuel: 25.0,
                    distanceNM: 45.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>(), MultiStop: tracker1),
                    finalFuelGal: 25.0);
            }

            // Perna 2: pousa no destino SBGR sem cumprir a segunda escala SDWL -> volta ao mercado em SBSJ
            var tracker2 = new MultiStopTracker();
            tracker2.Configure(contract, initialIsOnGround: true);
            tracker2.RestoreProgress(1, 25.0);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBST",
                    destinationIcao: "SBGR",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 25.0,
                    finalFuel: 20.0,
                    distanceNM: 40.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 30.0,
                    trackers: new MissionTrackerResults(VisitedWaypoints: new HashSet<string>(), MultiStop: tracker2),
                    finalFuelGal: 20.0);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.False(saved.IsAccepted);
                Assert.Null(saved.PilotId);
                Assert.Null(saved.ProgressData);
                Assert.Equal("SBSJ", saved.OriginICAO);
                Assert.Equal(originalDistance, saved.DistanceNM);
            }
        }

        [Fact]
        public async Task MultiStop_VooInvalidadoNaPrimeiraPerna_GuardaOrigemOriginalECancelamentoVoltaAEla()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            const double sbsjLat = -23.2289;
            const double sbsjLon = -45.8625;
            const double sbjdLat = -23.1817;
            const double sbjdLon = -46.9436;
            const double sbgrLat = -23.4356;
            const double sbgrLon = -46.4731;
            double originalDistance = Math.Round(MultiLegContract.RouteDistanceNm(sbsjLat, sbsjLon, contract.Stops, sbgrLat, sbgrLon), 0);

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Pinga-Pinga Regional",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBGR",
                DistanceNM = originalDistance,
                RewardMoney = 1200,
                SubId = "pinga_pinga",
                OverflyWaypoints = "P:WP1@-23.5,-46.0,2.0,3000",
                ContractData = JsonSerializer.Serialize(contract)
            };
            var (options, pilotId, aircraftId) = await SetupAsync(connection, mission);

            await using (var db = new AppDbContext(options))
            {
                db.Airports.AddRange(
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBSJ", Name = "São José dos Campos", Latitude = sbsjLat, Longitude = sbsjLon, ElevationFt = 2120 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBJD", Name = "Jundiaí", Latitude = sbjdLat, Longitude = sbjdLon, ElevationFt = 2484 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBST", Name = "Base Aérea de Santos", Latitude = -23.9250, Longitude = -46.2981, ElevationFt = 10 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SDWL", Name = "Ilhabela", Latitude = -23.7500, Longitude = -45.4000, ElevationFt = 15 },
                    new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Name = "Guarulhos", Latitude = sbgrLat, Longitude = sbgrLon, ElevationFt = 2461 });
                await db.SaveChangesAsync();
            }

            var tracker = new MultiStopTracker();
            tracker.Configure(contract, initialIsOnGround: true);
            tracker.Update(isOnGround: false, sbsjLat, sbsjLon, 90.0, 30.0, 10.0);
            tracker.Update(isOnGround: true, -23.9250, -46.2981, 1.0, 25.0, 6.0);

            // 1ª perna invalidada pousando em SBJD: não grava escalas nem pontos visitados, só a origem/distância originais
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBJD",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 30.0,
                    finalFuel: 25.0,
                    distanceNM: 55.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 40.0,
                    isFlightInvalidated: true,
                    invalidationReason: "Combustível alterado em voo",
                    trackers: new MissionTrackerResults(
                        VisitedWaypoints: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WP1" },
                        MultiStop: tracker),
                    finalFuelGal: 25.0);
            }

            double expectedRemainingFromSbjd = Math.Round(
                MultiLegContract.RouteDistanceNm(sbjdLat, sbjdLon, contract.Stops, sbgrLat, sbgrLon),
                0);

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.True(saved.IsAccepted);
                Assert.Equal("SBJD", saved.OriginICAO);
                Assert.Equal(expectedRemainingFromSbjd, saved.DistanceNM);

                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress);
                Assert.Equal(0, progress!.CompletedStops);
                Assert.Empty(progress.VisitedWaypoints);
                Assert.Null(progress.LastSegmentFuelGal);
                Assert.Equal("SBSJ", progress.OriginalOriginIcao);
                Assert.Equal(originalDistance, progress.OriginalDistanceNm);
            }

            // Cancelamento posterior (perda total em SBJD) devolve à origem original SBSJ com distância original
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                await new FlightService(db, null!, null!).ProcessTotalLossAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBJD",
                    crashSiteIcao: "SBJD",
                    flightDurationMinutes: 15.0,
                    distanceNM: 10.0,
                    activeMissions: new List<Mission> { m });
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                Assert.False(saved.IsAccepted);
                Assert.Null(saved.PilotId);
                Assert.Null(saved.ProgressData);
                Assert.Equal("SBSJ", saved.OriginICAO);
                Assert.Equal(originalDistance, saved.DistanceNM);
            }
        }
    }
}
