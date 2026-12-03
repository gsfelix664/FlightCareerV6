using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionOriginRepairTests
    {
        private static async Task<DbContextOptions<AppDbContext>> CreateDbAsync(SqliteConnection connection)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();

            db.Airports.AddRange(
                new Airport { Id = Guid.NewGuid(), ICAO = "SBMT", Name = "Campo de Marte", Latitude = -23.5092, Longitude = -46.6378, ElevationFt = 2371 },
                new Airport { Id = Guid.NewGuid(), ICAO = "SDZH", Name = "Aeródromo SDZH", Latitude = -23.1000, Longitude = -47.2000, ElevationFt = 2100 },
                new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Name = "Guarulhos", Latitude = -23.4356, Longitude = -46.4731, ElevationFt = 2461 });
            await db.SaveChangesAsync();
            return options;
        }

        private static string TriangleContractJson() => JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint>
            {
                new() { Icao = "SDPD", Lat = -23.1500, Lon = -46.8000, ElevationFt = 2500 },
                new() { Icao = "SNZA", Lat = -22.9000, Lon = -46.5000, ElevationFt = 2600 }
            },
            RequireNoRefuel = false,
            StopMode = "full_stop"
        });

        [Fact]
        public async Task Repara_CasoReal_VfrTriangle_E_IdempotenteNaSegundaExecucao()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = await CreateDbAsync(connection);

            var contractJson = TriangleContractJson();
            var contract = MultiLegContract.ParseContract(contractJson)!;
            double expectedDistance = Math.Round(
                MultiLegContract.RouteDistanceNm(-23.5092, -46.6378, contract.Stops, -23.5092, -46.6378),
                0);

            var missionId = Guid.NewGuid();
            await using (var db = new AppDbContext(options))
            {
                db.Missions.Add(new Mission
                {
                    Id = missionId,
                    Title = "Triângulo VFR",
                    SubId = "navegacao_vfr",
                    OriginICAO = "SDZH",
                    DestinationICAO = "SBMT",
                    OriginMsfsIdent = "SBMT",
                    DistanceNM = 73.0,
                    IsAccepted = false,
                    ProgressData = null,
                    ContractData = contractJson
                });
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                int first = await new MissionOriginRepair(db).RepairAsync();
                Assert.Equal(1, first);
            }

            await using (var db = new AppDbContext(options))
            {
                var saved = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == missionId);
                Assert.Equal("SBMT", saved.OriginICAO);
                Assert.Equal(expectedDistance, saved.DistanceNM);

                int second = await new MissionOriginRepair(db).RepairAsync();
                Assert.Equal(0, second);
            }
        }

        [Fact]
        public async Task Repara_RoundTrip_E_NaoTocaEmAceitaMultiStopOuOrigemIgualDestino()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = await CreateDbAsync(connection);

            var roundTripContractJson = JsonSerializer.Serialize(new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SDPD", Lat = -23.1500, Lon = -46.8000, ElevationFt = 2500 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            });
            var roundTripContract = MultiLegContract.ParseContract(roundTripContractJson)!;
            double expectedRoundTripDist = Math.Round(
                MultiLegContract.RouteDistanceNm(-23.5092, -46.6378, roundTripContract.Stops, -23.5092, -46.6378),
                0);

            var roundTripId = Guid.NewGuid();
            var acceptedId = Guid.NewGuid();
            var multiStopId = Guid.NewGuid();
            var intactId = Guid.NewGuid();
            var withProgressId = Guid.NewGuid();

            await using (var db = new AppDbContext(options))
            {
                db.Missions.AddRange(
                    new Mission
                    {
                        Id = roundTripId,
                        Title = "Ronda Médica",
                        SubId = "saude_familia",
                        OriginICAO = "SDZH",
                        DestinationICAO = "SBMT",
                        DistanceNM = 41.0,
                        IsAccepted = false,
                        ProgressData = null,
                        ContractData = roundTripContractJson
                    },
                    new Mission
                    {
                        Id = acceptedId,
                        Title = "Triângulo Aceito",
                        SubId = "navegacao_vfr",
                        OriginICAO = "SDZH",
                        DestinationICAO = "SBMT",
                        DistanceNM = 73.0,
                        IsAccepted = true,
                        ProgressData = null,
                        ContractData = TriangleContractJson()
                    },
                    new Mission
                    {
                        Id = multiStopId,
                        Title = "Pinga-Pinga",
                        SubId = "pinga_pinga",
                        OriginICAO = "SDZH",
                        DestinationICAO = "SBGR",
                        DistanceNM = 120.0,
                        IsAccepted = false,
                        ProgressData = null,
                        ContractData = TriangleContractJson()
                    },
                    new Mission
                    {
                        Id = intactId,
                        Title = "Triângulo Intacto",
                        SubId = "navegacao_vfr",
                        OriginICAO = "SBMT",
                        DestinationICAO = "SBMT",
                        DistanceNM = 99.0,
                        IsAccepted = false,
                        ProgressData = null,
                        ContractData = TriangleContractJson()
                    },
                    new Mission
                    {
                        Id = withProgressId,
                        Title = "Triângulo Com Progresso",
                        SubId = "navegacao_vfr",
                        OriginICAO = "SDZH",
                        DestinationICAO = "SBMT",
                        DistanceNM = 73.0,
                        IsAccepted = false,
                        ProgressData = MissionProgressCodec.Serialize(new MissionProgress(1, Array.Empty<string>(), 20.0)),
                        ContractData = TriangleContractJson()
                    });
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                int first = await new MissionOriginRepair(db).RepairAsync();
                Assert.Equal(1, first);
            }

            await using (var db = new AppDbContext(options))
            {
                var roundTrip = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == roundTripId);
                Assert.Equal("SBMT", roundTrip.OriginICAO);
                Assert.Equal(expectedRoundTripDist, roundTrip.DistanceNM);

                var accepted = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == acceptedId);
                Assert.Equal("SDZH", accepted.OriginICAO);
                Assert.Equal(73.0, accepted.DistanceNM);

                var multiStop = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == multiStopId);
                Assert.Equal("SDZH", multiStop.OriginICAO);
                Assert.Equal(120.0, multiStop.DistanceNM);

                var intact = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == intactId);
                Assert.Equal("SBMT", intact.OriginICAO);
                Assert.Equal(99.0, intact.DistanceNM);

                var withProgress = await db.Missions.AsNoTracking().FirstAsync(m => m.Id == withProgressId);
                Assert.Equal("SDZH", withProgress.OriginICAO);
                Assert.Equal(73.0, withProgress.DistanceNM);

                int second = await new MissionOriginRepair(db).RepairAsync();
                Assert.Equal(0, second);
            }
        }
    }
}
