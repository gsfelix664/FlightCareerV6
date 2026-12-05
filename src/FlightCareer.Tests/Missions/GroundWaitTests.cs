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
    public class GroundWaitTests
    {
        private static readonly DateTime BaseClock = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

        private static MultiStopContractData MakeContract(int minGroundMinutes, params string[] stopIcaos)
        {
            var stops = new List<StopPoint>();
            foreach (var icao in stopIcaos)
            {
                stops.Add(new StopPoint { Icao = icao, Lat = -23.0, Lon = -46.0 });
            }

            return new MultiStopContractData
            {
                Stops = stops,
                RequireNoRefuel = false,
                StopMode = "full_stop",
                MinGroundMinutes = minGroundMinutes
            };
        }

        [Fact]
        public void GroundWait_SemMinimo_Zero()
        {
            var contract = MakeContract(0, "SDCO");
            var progress = new MissionProgress(1, Array.Empty<string>(), null, LastStopArrivalUtc: BaseClock);

            Assert.Equal(0, GroundWait.RemainingMinutes(contract, progress, BaseClock));
            Assert.Equal(0, GroundWait.RemainingMinutes(null, progress, BaseClock));
        }

        [Fact]
        public void GroundWait_AntesDaPrimeiraEscala_Zero()
        {
            var contract = MakeContract(90, "SDCO");
            var progress = new MissionProgress(0, Array.Empty<string>(), null, LastStopArrivalUtc: BaseClock);

            Assert.Equal(0, GroundWait.RemainingMinutes(contract, progress, BaseClock));
            Assert.Equal(0, GroundWait.RemainingMinutes(contract, null, BaseClock));
        }

        [Fact]
        public void GroundWait_ChegouHa30MinDe90_Faltam60()
        {
            var contract = MakeContract(90, "SDCO");
            var progress = new MissionProgress(1, Array.Empty<string>(), null, LastStopArrivalUtc: BaseClock);
            var clock = BaseClock.AddMinutes(30);

            Assert.Equal(60, GroundWait.RemainingMinutes(contract, progress, clock));
        }

        [Fact]
        public void GroundWait_JaPassou_Zero()
        {
            var contract = MakeContract(90, "SDCO");
            var progress = new MissionProgress(1, Array.Empty<string>(), null, LastStopArrivalUtc: BaseClock);

            Assert.Equal(0, GroundWait.RemainingMinutes(contract, progress, BaseClock.AddMinutes(90)));
            Assert.Equal(0, GroundWait.RemainingMinutes(contract, progress, BaseClock.AddMinutes(120)));

            // Avanço pelo mesmo método usado pelo botão "Aguardar" (em horas) não deixa resíduo de ponto flutuante
            DateTime after35 = CareerClock.Advance(BaseClock, 35.0 / 60.0);
            int remaining = GroundWait.RemainingMinutes(contract, progress, after35);
            Assert.Equal(55, remaining);
            DateTime afterWaitButton = CareerClock.Advance(after35, remaining / 60.0);
            Assert.Equal(0, GroundWait.RemainingMinutes(contract, progress, afterWaitButton));
        }

        [Fact]
        public void GroundWait_SemHoraDeChegada_Zero()
        {
            var contract = MakeContract(90, "SDCO");
            var legacyProgress = new MissionProgress(1, Array.Empty<string>(), 20.0);

            Assert.Equal(0, GroundWait.RemainingMinutes(contract, legacyProgress, BaseClock));
        }

        [Fact]
        public void GroundWait_MaxEntreContratos()
        {
            var contract45 = MakeContract(45, "SDCO");
            var contract90 = MakeContract(90, "SBNP");
            var progress = new MissionProgress(1, Array.Empty<string>(), null, LastStopArrivalUtc: BaseClock);

            var m1 = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Ronda A",
                ContractData = JsonSerializer.Serialize(contract45),
                ProgressData = MissionProgressCodec.Serialize(progress)
            };
            var m2 = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Ronda Médica e Vacinação: SBSJ a SBNP",
                ContractData = JsonSerializer.Serialize(contract90),
                ProgressData = MissionProgressCodec.Serialize(progress)
            };
            var mSemEspera = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Carga Simples",
                ContractData = null,
                ProgressData = null
            };

            var clock = BaseClock.AddMinutes(20); // m1: 25 min, m2: 70 min
            Assert.Equal(70, GroundWait.MaxRemainingMinutes(new[] { m1, m2, mSemEspera }, clock));

            var longest = GroundWait.LongestWait(new[] { m1, m2, mSemEspera }, clock);
            Assert.NotNull(longest);
            Assert.Equal(m2.Id, longest!.Value.Mission.Id);
            Assert.Equal(70, longest.Value.RemainingMinutes);
            Assert.Equal("Ronda Médica e Vacinação", GroundWait.FormatBriefingLabel(m2));
        }

        [Fact]
        public void MissionProgressCodec_Merge_GravaChegadaESubstitui()
        {
            var t1 = BaseClock;
            var t2 = BaseClock.AddHours(2);

            var first = MissionProgressCodec.Merge(
                previous: null,
                completedStops: 1,
                allowedWaypoints: null,
                visitedWaypoints: null,
                lastSegmentFuelGal: 20.0,
                lastStopArrivalUtc: t1);

            Assert.Equal(t1, first.LastStopArrivalUtc);

            // Quando não informado (null), mantém a chegada anterior
            var kept = MissionProgressCodec.Merge(
                previous: first,
                completedStops: 1,
                allowedWaypoints: null,
                visitedWaypoints: null,
                lastSegmentFuelGal: 18.0);
            Assert.Equal(t1, kept.LastStopArrivalUtc);

            // Quando informado, substitui a chegada anterior
            var replaced = MissionProgressCodec.Merge(
                previous: kept,
                completedStops: 2,
                allowedWaypoints: null,
                visitedWaypoints: null,
                lastSegmentFuelGal: 15.0,
                lastStopArrivalUtc: t2);
            Assert.Equal(t2, replaced.LastStopArrivalUtc);

            var roundTrip = MissionProgressCodec.Deserialize(MissionProgressCodec.Serialize(replaced));
            Assert.NotNull(roundTrip);
            Assert.Equal(t2, roundTrip!.LastStopArrivalUtc);
        }

        [Fact]
        public void MissionProgressCodec_JsonAntigo_SemChegada()
        {
            const string legacyJson = "{\"CompletedStops\":1,\"VisitedWaypoints\":[\"SDCO\"],\"LastSegmentFuelGal\":24.5}";
            var restored = MissionProgressCodec.Deserialize(legacyJson);

            Assert.NotNull(restored);
            Assert.Equal(1, restored!.CompletedStops);
            Assert.Null(restored.LastStopArrivalUtc);
        }

        [Fact]
        public void MultiStopContractData_JsonAntigo_MinGroundMinutesZero()
        {
            const string legacyJson = "{\"Stops\":[{\"Icao\":\"SDCO\",\"Lat\":-23.48,\"Lon\":-47.49,\"ElevationFt\":2077}],\"RequireNoRefuel\":false,\"StopMode\":\"full_stop\"}";
            var contract = JsonSerializer.Deserialize<MultiStopContractData>(legacyJson);

            Assert.NotNull(contract);
            Assert.Equal(0, contract!.MinGroundMinutes);
        }

        [Fact]
        public void RoundTripGenerator_SaudeFamilia_GravaMinGroundMinutes90()
        {
            var def = MissionCatalog.Shared.Get("saude_familia");
            Assert.NotNull(def);
            Assert.Equal(90, def!.MinGroundMinutes);

            var origin = new Airport { ICAO = "SBSJ", Name = "São José", Country = "Brazil", Latitude = -23.23, Longitude = -45.86, ElevationFt = 2120, Tier = 3 };
            var dest = new Airport { ICAO = "SNAA", Name = "Fazenda Água Doce", Country = "Brazil", Latitude = -21.80, Longitude = -48.20, ElevationFt = 1800, Tier = 4 };

            var mission = MissionGenerator.CreateRoundTripMissionSync(
                origin, dest, 155.0, def, new Random(42), BaseClock, paxCount: 5, cargoLbs: 205);

            Assert.NotNull(mission);
            Assert.False(string.IsNullOrWhiteSpace(mission!.ContractData));
            var contract = JsonSerializer.Deserialize<MultiStopContractData>(mission.ContractData!);
            Assert.NotNull(contract);
            Assert.Equal(90, contract!.MinGroundMinutes);
        }

        [Fact]
        public async Task FlightService_RoundTripEscalaCumprida_GravaChegadaEMostraEspera()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            var contract = MakeContract(90, "SNAA");
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Ronda Médica e Vacinação: SBSJ a SNAA",
                OriginICAO = "SBSJ",
                DestinationICAO = "SBSJ",
                RewardMoney = 2000.0,
                SubId = "saude_familia",
                PilotId = pilotId,
                IsAccepted = true,
                ContractData = JsonSerializer.Serialize(contract)
            };

            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var type = new AircraftType { Id = Guid.NewGuid(), Model = "C208", Type = "Geral", FuelType = "JetA1" };
                db.Pilots.Add(new Pilot
                {
                    Id = pilotId,
                    Name = "Piloto Saúde",
                    Balance = 1000.0,
                    CareerClockUtc = BaseClock
                });
                db.AircraftTypes.Add(type);
                db.PilotAircrafts.Add(new PilotAircraft { Id = aircraftId, PilotId = pilotId, AircraftTypeId = type.Id, Prefix = "PT-MED", FuelAmount = 40.0 });
                db.Airports.AddRange(
                    new Airport { ICAO = "SBSJ", Name = "São José", Latitude = -23.2289, Longitude = -45.8625, Tier = 3 },
                    new Airport { ICAO = "SNAA", Name = "Fazenda Água Doce", Latitude = -21.8000, Longitude = -48.2000, Tier = 4 });
                db.Missions.Add(mission);
                await db.SaveChangesAsync();
            }

            var tracker = new MultiStopTracker();
            tracker.Configure(contract, initialIsOnGround: true);
            tracker.RestoreProgress(1, null);

            await using (var db = new AppDbContext(options))
            {
                var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var outcome = await new FlightService(db, null!, null!).ProcessFlightFinishAsync(
                    pilotId: pilotId,
                    aircraftId: aircraftId,
                    originIcao: "SBSJ",
                    destinationIcao: "SNAA",
                    startTime: DateTime.Now.AddHours(-1),
                    initialFuel: 40.0,
                    finalFuel: 28.0,
                    distanceNM: 155.0,
                    activeMissions: new List<Mission> { m },
                    qualityService: new FlightQualityService(),
                    flightDurationMinutes: 60.0,
                    trackers: new MissionTrackerResults(
                        MultiStopByMission: new Dictionary<Guid, MultiStopTracker> { [mission.Id] = tracker },
                        VisitedByMission: new Dictionary<Guid, IReadOnlySet<string>> { [mission.Id] = new HashSet<string>() },
                        LandingFpms: new[] { 180.0 }),
                    finalFuelGal: 28.0);

                Assert.True(outcome.Success);
                Assert.Single(outcome.PartialLegMessages);
                Assert.Contains("Espera mínima no solo: 90 min (botão Aguardar no briefing).", outcome.PartialLegMessages[0]);
            }

            await using (var db = new AppDbContext(options))
            {
                var savedPilot = await db.Pilots.AsNoTracking().FirstAsync(p => p.Id == pilotId);
                var savedMission = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == mission.Id);
                var progress = MissionProgressCodec.Deserialize(savedMission.ProgressData);

                Assert.NotNull(progress);
                Assert.Equal(1, progress!.CompletedStops);
                Assert.Equal(savedPilot.CareerClockUtc, progress.LastStopArrivalUtc);
                Assert.Equal(90, GroundWait.RemainingMinutes(contract, progress, savedPilot.CareerClockUtc));
            }
        }
    }
}
