using System;
using System.Collections.Generic;
using System.Linq;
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
    public class MultiLegTrackersAndLandingGradeTests
    {
        private static MultiStopContractData MakeContract(params (string Icao, double Lat, double Lon)[] stops) =>
            new()
            {
                Stops = stops.Select(s => new StopPoint { Icao = s.Icao, Lat = s.Lat, Lon = s.Lon }).ToList(),
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

        private static MultiStopTracker MakeTracker(MultiStopContractData contract, int completedStops)
        {
            var tracker = new MultiStopTracker();
            tracker.Configure(contract, initialIsOnGround: true);
            tracker.RestoreProgress(completedStops, null);
            return tracker;
        }

        [Fact]
        public void MissionTrackerResults_MultiStopFor_UsaDicionarioEFallback()
        {
            var idA = Guid.NewGuid();
            var idB = Guid.NewGuid();
            var contract = MakeContract(("SBST", -23.92, -46.30));
            var fallbackTracker = MakeTracker(contract, 0);
            var trackerA = MakeTracker(contract, 1);

            var visitedFallback = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Geral" };
            var visitedA = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ponto A" };

            var results = new MissionTrackerResults(
                VisitedWaypoints: visitedFallback,
                MultiStop: fallbackTracker,
                MultiStopByMission: new Dictionary<Guid, MultiStopTracker> { [idA] = trackerA },
                VisitedByMission: new Dictionary<Guid, IReadOnlySet<string>> { [idA] = visitedA });

            Assert.Same(trackerA, results.MultiStopFor(idA));
            Assert.Same(fallbackTracker, results.MultiStopFor(idB));
            Assert.Same(visitedA, results.VisitedFor(idA));
            Assert.Same(visitedFallback, results.VisitedFor(idB));
        }

        [Fact]
        public void MissionCompletion_DoisMultiEscala_CadaUmAvaliaSeuRastreador()
        {
            var contractA = MakeContract(("SBST", -23.92, -46.30));
            var contractB = MakeContract(("SDCO", -23.48, -47.49));

            var missionA = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo A",
                SubId = "navegacao_vfr",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                ContractData = JsonSerializer.Serialize(contractA)
            };
            var missionB = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Triângulo B",
                SubId = "navegacao_vfr",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                ContractData = JsonSerializer.Serialize(contractB)
            };

            var trackerA = MakeTracker(contractA, 1);
            var trackerB = MakeTracker(contractB, 0);

            var results = new MissionTrackerResults(
                MultiStop: trackerB,
                MultiStopByMission: new Dictionary<Guid, MultiStopTracker>
                {
                    [missionA.Id] = trackerA,
                    [missionB.Id] = trackerB
                });

            var resA = MissionCompletion.Evaluate(missionA, "SBSJ", trackers: results);
            var resB = MissionCompletion.Evaluate(missionB, "SBSJ", trackers: results);

            Assert.True(resA.IsCompleted);
            Assert.False(resB.IsCompleted);
            Assert.Contains("SDCO", resB.Reason);
        }

        [Fact]
        public void MissionCompletion_PontoRestauradoDeOutraMissao_NaoConta()
        {
            const string sharedIdent = "Represa";
            var missionA = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Panorâmico A",
                SubId = "panoramico",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                OverflyWaypoints = OverflyWaypointCodec.FormatCoordinatePoint(sharedIdent, -23.1, -45.7)
            };
            var missionB = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Panorâmico B",
                SubId = "panoramico",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                OverflyWaypoints = OverflyWaypointCodec.FormatCoordinatePoint(sharedIdent, -23.5, -46.1)
            };

            var results = new MissionTrackerResults(
                VisitedWaypoints: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sharedIdent },
                VisitedByMission: new Dictionary<Guid, IReadOnlySet<string>>
                {
                    [missionA.Id] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sharedIdent },
                    [missionB.Id] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                });

            var resA = MissionCompletion.Evaluate(missionA, "SBSJ", trackers: results);
            var resB = MissionCompletion.Evaluate(missionB, "SBSJ", trackers: results);

            Assert.True(resA.IsCompleted);
            Assert.False(resB.IsCompleted);
            Assert.Contains(sharedIdent, resB.Reason);
        }

        [Fact]
        public void NextWaypointResolver_DuasMultiEscala_UsaProgressoDeCada()
        {
            var contractA = MakeContract(("SBST", -23.92, -46.30), ("SDWL", -23.75, -45.40));
            var contractB = MakeContract(("SDCO", -23.48, -47.49), ("SBJD", -23.18, -46.94));

            var missionA = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                ContractData = JsonSerializer.Serialize(contractA)
            };
            var missionB = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                ContractData = JsonSerializer.Serialize(contractB)
            };

            var trackerA = MakeTracker(contractA, 2); // todas escalas feitas → aponta para SBSJ
            var trackerB = MakeTracker(contractB, 1); // 1 escala feita → aponta para SBJD

            var results = new MissionTrackerResults(
                MultiStop: trackerA,
                MultiStopByMission: new Dictionary<Guid, MultiStopTracker>
                {
                    [missionA.Id] = trackerA,
                    [missionB.Id] = trackerB
                });

            GeoPoint? Lookup(string icao) => icao.ToUpperInvariant() switch
            {
                "SBSJ" => new GeoPoint(-23.23, -45.87),
                _ => null
            };

            var nextForA = NextWaypointResolver.Resolve(new[] { missionA }, results, Lookup);
            var nextForB = NextWaypointResolver.Resolve(new[] { missionB }, results, Lookup);

            Assert.Equal("SBSJ", nextForA!.Ident);
            Assert.Equal("SBJD", nextForB!.Ident);
        }

        [Theory]
        [InlineData(180, 100)]
        [InlineData(-180, 100)]
        [InlineData(181, 95)]
        [InlineData(350, 95)]
        [InlineData(500, 85)]
        [InlineData(750, 65)]
        [InlineData(900, 40)]
        public void LandingGrade_Score_Faixas(double fpm, int expectedScore)
        {
            Assert.Equal(expectedScore, LandingGrade.Score(fpm));
        }

        [Fact]
        public void LandingGrade_Final_MediaArredondadaENuloSeVazio()
        {
            Assert.Null(LandingGrade.Final(null));
            Assert.Null(LandingGrade.Final(Array.Empty<LandingGradeEntry>()));

            var two = new[]
            {
                new LandingGradeEntry("SBST", 150, 100),
                new LandingGradeEntry("SBSJ", 220, 95)
            };
            Assert.Equal(98, LandingGrade.Final(two));

            var three = new[]
            {
                new LandingGradeEntry("SBST", 150, 100),
                new LandingGradeEntry("SDCO", 400, 85),
                new LandingGradeEntry("SBSJ", 600, 65)
            };
            Assert.Equal(83, LandingGrade.Final(three));
        }

        [Fact]
        public void MissionProgressCodec_Merge_AnexaNotasSemPerderAnteriores()
        {
            var first = MissionProgressCodec.Merge(
                previous: null,
                completedStops: 1,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 20.0,
                newLandingGrades: new[] { new LandingGradeEntry("SBST", 210, 95) });

            var second = MissionProgressCodec.Merge(
                previous: first,
                completedStops: 2,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 15.0,
                newLandingGrades: new[]
                {
                    new LandingGradeEntry(null, 160, 100),
                    new LandingGradeEntry("SDCO", 410, 85)
                });

            var thirdWithoutNew = MissionProgressCodec.Merge(
                previous: second,
                completedStops: 2,
                allowedWaypoints: Array.Empty<string>(),
                visitedWaypoints: Array.Empty<string>(),
                lastSegmentFuelGal: 14.0);

            string json = MissionProgressCodec.Serialize(thirdWithoutNew);
            var restored = MissionProgressCodec.Deserialize(json);

            Assert.NotNull(restored?.LandingGrades);
            Assert.Equal(3, restored!.LandingGrades!.Count);
            Assert.Equal(new LandingGradeEntry("SBST", 210, 95), restored.LandingGrades[0]);
            Assert.Equal(new LandingGradeEntry(null, 160, 100), restored.LandingGrades[1]);
            Assert.Equal(new LandingGradeEntry("SDCO", 410, 85), restored.LandingGrades[2]);
        }

        [Fact]
        public void MissionProgressCodec_JsonAntigoSemNotas_DesserializaComNulo()
        {
            const string legacyJson = "{\"CompletedStops\":1,\"VisitedWaypoints\":[\"SBST\"],\"LastSegmentFuelGal\":24.5}";
            var restored = MissionProgressCodec.Deserialize(legacyJson);

            Assert.NotNull(restored);
            Assert.Equal(1, restored!.CompletedStops);
            Assert.Null(restored.LandingGrades);
        }

        [Fact]
        public async Task FlightService_VfrTrianglePernaParcial_GravaNotaDePousoEMostraNotaFinalNaConclusao()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            var contract = MakeContract(("SBST", -23.9250, -46.2981));
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Navegação VFR Triângulo",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                RewardMoney = 900.0,
                SubId = "navegacao_vfr",
                PilotId = pilotId,
                IsAccepted = true,
                ContractData = JsonSerializer.Serialize(contract)
            };

            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                db.Pilots.Add(new Pilot { Id = pilotId, Name = "Aluno VFR", Balance = 1000.0 });
                db.AircraftTypes.Add(type);
                db.PilotAircrafts.Add(new PilotAircraft { Id = aircraftId, PilotId = pilotId, AircraftTypeId = type.Id, Prefix = "PT-VFR", FuelAmount = 25.0 });
                db.Airports.AddRange(
                    new Airport { ICAO = "SBSJ", Name = "São José", Latitude = -23.2289, Longitude = -45.8625, Tier = 4 },
                    new Airport { ICAO = "SBST", Name = "Santos", Latitude = -23.9250, Longitude = -46.2981, Tier = 4 });
                db.Missions.Add(mission);
                await db.SaveChangesAsync();
            }

            // Perna 1: pouso parcial em SBST com toque de 220 fpm (nota 95)
            var trackerLeg1 = MakeTracker(contract, 1);
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var outcome1 = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SBST",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 25.0,
                    finalFuel: 20.0,
                    distanceNM: 50.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(
                        MultiStopByMission: new Dictionary<Guid, MultiStopTracker> { [mission.Id] = trackerLeg1 },
                        VisitedByMission: new Dictionary<Guid, IReadOnlySet<string>> { [mission.Id] = new HashSet<string>() },
                        LandingFpms: new[] { 220.0 }),
                    finalFuelGal: 20.0);

                Assert.True(outcome1.Success);
                Assert.Single(outcome1.PartialLegMessages);
                Assert.Contains(" | Pouso: 95", outcome1.PartialLegMessages[0]);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var progress = MissionProgressCodec.Deserialize(saved.ProgressData);
                Assert.NotNull(progress?.LandingGrades);
                Assert.Single(progress!.LandingGrades!);
                Assert.Equal(new LandingGradeEntry("SBST", 220, 95), progress.LandingGrades[0]);
            }

            // Perna 2: retorno a SBSJ com toque de 150 fpm (nota 100) -> média (95+100)/2 = 98, sem alterar pagamento
            var trackerLeg2 = MakeTracker(contract, 1);
            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var outcome2 = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBST",
                    destinationIcao: "SBSJ",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 20.0,
                    finalFuel: 15.0,
                    distanceNM: 50.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 35.0,
                    trackers: new MissionTrackerResults(
                        MultiStopByMission: new Dictionary<Guid, MultiStopTracker> { [mission.Id] = trackerLeg2 },
                        VisitedByMission: new Dictionary<Guid, IReadOnlySet<string>> { [mission.Id] = new HashSet<string>() },
                        LandingFpms: new[] { 150.0 }),
                    finalFuelGal: 15.0);

                Assert.True(outcome2.Success);
                Assert.Equal(1, outcome2.CompletedMissions);
                Assert.Equal(900.0, outcome2.Revenue);
                Assert.Contains("Nota dos pousos: 98 (2 pousos)", outcome2.Message);
            }
        }

        [Fact]
        public void OverflyRestore_UniqueIdents_MantemExclusivosEExcluiCompartilhados()
        {
            Assert.Empty(OverflyRestore.UniqueIdents(null));
            Assert.Empty(OverflyRestore.UniqueIdents(Array.Empty<(Guid, IEnumerable<string>)>()));

            var idA = Guid.NewGuid();
            var idB = Guid.NewGuid();
            var unique = OverflyRestore.UniqueIdents(new[]
            {
                (idA, (IEnumerable<string>)new[] { "Represa", "Pico", " represa " }),
                (idB, (IEnumerable<string>)new[] { "Lago", "PICO" })
            });

            Assert.Equal(2, unique.Count);
            Assert.Contains("Represa", unique);
            Assert.Contains("Lago", unique);
            Assert.DoesNotContain("Pico", unique);
        }

        [Fact]
        public void OverflyRestore_HudRestauraUnicoSemCreditoCruzado()
        {
            // Cenário 1: triângulo retomado com 1 missão ativa restaura ponto no HUD (Pontos 1/1)
            var idSolo = Guid.NewGuid();
            var trackerSolo = new OverflyTracker();
            trackerSolo.ConfigureWaypoints(new[]
            {
                new OverflyPoint("Represa", -23.1, -45.7, 2000.0)
            });
            var uniqueSolo = OverflyRestore.UniqueIdents(new[]
            {
                (idSolo, (IEnumerable<string>)new[] { "Represa" })
            });
            trackerSolo.RestoreVisited(new[] { "Represa" }.Where(uniqueSolo.Contains));

            var hudLines = ContractProgressFormatter.BuildLines(
                Array.Empty<Mission>(),
                new ContractProgressInputs(Overfly: trackerSolo));
            var overflyLine = Assert.Single(hudLines);
            Assert.Equal("Pontos 1/1", overflyLine.Text);
            Assert.Equal(ContractObjectiveState.Done, overflyLine.State);

            // Cenário 2: duas missões compartilham "Represa", mas só A tem "Represa" e "Torre" restaurados
            var idA = Guid.NewGuid();
            var idB = Guid.NewGuid();
            var trackerMulti = new OverflyTracker();
            trackerMulti.ConfigureWaypoints(new[]
            {
                new OverflyPoint("Represa", -23.1, -45.7, 2000.0),
                new OverflyPoint("Torre", -23.2, -45.8, 2000.0),
                new OverflyPoint("Lago", -23.3, -45.9, 2000.0)
            });

            var uniqueMulti = OverflyRestore.UniqueIdents(new[]
            {
                (idA, (IEnumerable<string>)new[] { "Represa", "Torre" }),
                (idB, (IEnumerable<string>)new[] { "Represa", "Lago" })
            });
            var restoredFromA = new[] { "Represa", "Torre" };
            trackerMulti.RestoreVisited(restoredFromA.Where(uniqueMulti.Contains));

            Assert.True(trackerMulti.IsPointVisited("Torre"));
            Assert.False(trackerMulti.IsPointVisited("Represa"));
            Assert.False(trackerMulti.IsPointVisited("Lago"));
        }
    }
}
