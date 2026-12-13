using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class SimAirportAvailabilityTests
    {
        [Fact]
        public void OnlyInSimulator_SemSincronizar_DevolveTodos()
        {
            var list = new List<Airport>
            {
                new() { Id = Guid.NewGuid(), ICAO = "SBGR", IsInSimulator = false },
                new() { Id = Guid.NewGuid(), ICAO = "SBKP", IsInSimulator = false },
                new() { Id = Guid.NewGuid(), ICAO = "SDCO", IsInSimulator = false }
            };

            var result = SimAirportAvailability.OnlyInSimulator(list);

            Assert.Equal(new[] { "SBGR", "SBKP", "SDCO" }, result.Select(a => a.ICAO));
        }

        [Fact]
        public void OnlyInSimulator_MantemOrdem()
        {
            var list = new List<Airport>
            {
                new() { Id = Guid.NewGuid(), ICAO = "SBKP", IsInSimulator = true },
                new() { Id = Guid.NewGuid(), ICAO = "XXXX", IsInSimulator = false },
                new() { Id = Guid.NewGuid(), ICAO = "SBGR", IsInSimulator = true },
                new() { Id = Guid.NewGuid(), ICAO = "YYYY", IsInSimulator = false },
                new() { Id = Guid.NewGuid(), ICAO = "SDCO", IsInSimulator = true }
            };

            var result = SimAirportAvailability.OnlyInSimulator(list);

            Assert.Equal(new[] { "SBKP", "SBGR", "SDCO" }, result.Select(a => a.ICAO));
        }

        [Fact]
        public async Task FindMissing_IdentSemLinha_NaoEhSumido()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(
                new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", IsInSimulator = true },
                new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", IsInSimulator = false }
            );
            await db.SaveChangesAsync();

            var missing = await SimAirportAvailability.FindMissingAsync(db, new[] { "SBGR", "sdxx", "POI_NAO_AEROPORTO" });

            Assert.Single(missing);
            Assert.Contains("SDXX", missing);
            Assert.DoesNotContain("POI_NAO_AEROPORTO", missing);
        }

        [Fact]
        public async Task FindMissing_BaseNaoSincronizada_Vazio()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(
                new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", IsInSimulator = false },
                new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", IsInSimulator = false }
            );
            await db.SaveChangesAsync();

            var missing = await SimAirportAvailability.FindMissingAsync(db, new[] { "SBGR", "SDXX" });

            Assert.Empty(missing);
        }

        [Fact]
        public async Task Gerador_MissaoComDestinoSumido_SaiDoQuadro()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var origin = new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Country = "Brazil", Tier = 1, Latitude = -23.4356, Longitude = -46.4731, IsInSimulator = true };
            var validDest = new Airport { Id = Guid.NewGuid(), ICAO = "SBKP", Country = "Brazil", Tier = 1, Latitude = -23.0074, Longitude = -47.1345, IsInSimulator = true };
            var missingDest = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", Country = "Brazil", Tier = 3, Latitude = -23.1500, Longitude = -46.5000, IsInSimulator = false };

            var validMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Voo válido",
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP",
                ExpirationTime = now.AddHours(12),
                IsAccepted = false
            };
            var missingMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Voo para aeroporto sumido",
                OriginICAO = "SBGR",
                DestinationICAO = "SDXX",
                ExpirationTime = now.AddHours(12),
                IsAccepted = false
            };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(origin, validDest, missingDest);
            await db.Runways.AddRangeAsync(
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBGR", LengthFt = 12000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBKP", LengthFt = 10000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDXX", LengthFt = 4000, Surface = "Asphalt" }
            );
            await db.Missions.AddRangeAsync(validMission, missingMission);
            await db.SaveChangesAsync();

            var gen = new MissionGenerator(db, null, new Random(42));
            var result = (await gen.GenerateMissionsAsync(origin, now)).ToList();

            Assert.DoesNotContain(result, m => m.Id == missingMission.Id);
            Assert.Contains(result, m => m.Id == validMission.Id);
            Assert.Null(await db.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == missingMission.Id));
        }

        [Fact]
        public async Task Gerador_MissaoComEscalaSumida_SaiDoQuadro()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var origin = new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Country = "Brazil", Tier = 1, Latitude = -23.4356, Longitude = -46.4731, IsInSimulator = true };
            var validDest = new Airport { Id = Guid.NewGuid(), ICAO = "SBKP", Country = "Brazil", Tier = 1, Latitude = -23.0074, Longitude = -47.1345, IsInSimulator = true };
            var missingStop = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", Country = "Brazil", Tier = 3, Latitude = -23.1500, Longitude = -46.5000, IsInSimulator = false };

            var validMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Voo válido",
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP",
                ExpirationTime = now.AddHours(12),
                IsAccepted = false
            };
            var multiWithMissingStop = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Multi com escala sumida",
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP",
                ContractData = JsonSerializer.Serialize(new MultiStopContractData
                {
                    Stops = new List<StopPoint> { new() { Icao = "SDXX", Lat = -23.15, Lon = -46.50 } }
                }),
                ExpirationTime = now.AddHours(12),
                IsAccepted = false
            };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(origin, validDest, missingStop);
            await db.Runways.AddRangeAsync(
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBGR", LengthFt = 12000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBKP", LengthFt = 10000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDXX", LengthFt = 4000, Surface = "Asphalt" }
            );
            await db.Missions.AddRangeAsync(validMission, multiWithMissingStop);
            await db.SaveChangesAsync();

            var gen = new MissionGenerator(db, null, new Random(42));
            var result = (await gen.GenerateMissionsAsync(origin, now)).ToList();

            Assert.DoesNotContain(result, m => m.Id == multiWithMissingStop.Id);
            Assert.Contains(result, m => m.Id == validMission.Id);
            Assert.Null(await db.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == multiWithMissingStop.Id));
        }

        [Fact]
        public async Task Gerador_MissaoAceitaComDestinoSumido_Permanece()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var origin = new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Country = "Brazil", Tier = 1, Latitude = -23.4356, Longitude = -46.4731, IsInSimulator = true };
            var validDest = new Airport { Id = Guid.NewGuid(), ICAO = "SBKP", Country = "Brazil", Tier = 1, Latitude = -23.0074, Longitude = -47.1345, IsInSimulator = true };
            var missingDest = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", Country = "Brazil", Tier = 3, Latitude = -23.1500, Longitude = -46.5000, IsInSimulator = false };

            var acceptedMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Contrato aceito",
                OriginICAO = "SBGR",
                DestinationICAO = "SDXX",
                ExpirationTime = now.AddHours(12),
                IsAccepted = true,
                PilotId = Guid.NewGuid()
            };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(origin, validDest, missingDest);
            await db.Runways.AddRangeAsync(
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBGR", LengthFt = 12000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBKP", LengthFt = 10000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDXX", LengthFt = 4000, Surface = "Asphalt" }
            );
            await db.Missions.AddAsync(acceptedMission);
            await db.SaveChangesAsync();

            var gen = new MissionGenerator(db, null, new Random(42));
            await gen.GenerateMissionsAsync(origin, now);

            var persisted = await db.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == acceptedMission.Id);
            Assert.NotNull(persisted);
            Assert.True(persisted!.IsAccepted);
        }

        [Fact]
        public async Task Gerador_OrigemForaDoSimulador_QuadroVazio()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var originInDb = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", Country = "Brazil", Tier = 2, Latitude = -23.1500, Longitude = -46.5000, IsInSimulator = false };
            var otherInSim = new Airport { Id = Guid.NewGuid(), ICAO = "SBGR", Country = "Brazil", Tier = 1, Latitude = -23.4356, Longitude = -46.4731, IsInSimulator = true };

            var oldBoardMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Velha do quadro",
                OriginICAO = "SDXX",
                DestinationICAO = "SBGR",
                ExpirationTime = now.AddHours(12),
                IsAccepted = false
            };
            var acceptedMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Aceita na origem",
                OriginICAO = "SDXX",
                DestinationICAO = "SBGR",
                ExpirationTime = now.AddHours(12),
                IsAccepted = true,
                PilotId = Guid.NewGuid()
            };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(originInDb, otherInSim);
            await db.Runways.AddRangeAsync(
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDXX", LengthFt = 4500, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBGR", LengthFt = 12000, Surface = "Asphalt" }
            );
            await db.Missions.AddRangeAsync(oldBoardMission, acceptedMission);
            await db.SaveChangesAsync();

            // Objeto passado ao gerador propositalmente desatualizado (IsInSimulator = true): gerador deve confiar no banco
            var staleOriginArg = new Airport
            {
                Id = originInDb.Id,
                ICAO = "SDXX",
                Country = "Brazil",
                Tier = 2,
                Latitude = originInDb.Latitude,
                Longitude = originInDb.Longitude,
                IsInSimulator = true
            };

            var gen = new MissionGenerator(db, null, new Random(42));
            var generated = (await gen.GenerateMissionsAsync(staleOriginArg, now)).ToList();

            Assert.Empty(generated);
            Assert.Null(await db.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == oldBoardMission.Id));
            Assert.NotNull(await db.Missions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == acceptedMission.Id));
        }

        [Fact]
        public async Task Gerador_NenhumaMissaoNovaParaForaDoSimulador()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var origin = new Airport { Id = Guid.NewGuid(), ICAO = "SBMT", Country = "Brazil", Tier = 2, Latitude = -23.5091, Longitude = -46.6378, IsInSimulator = true };
            var simNeighbor = new Airport { Id = Guid.NewGuid(), ICAO = "SDCO", Country = "Brazil", Tier = 3, Latitude = -23.4800, Longitude = -47.4900, IsInSimulator = true };
            var simNeighbor2 = new Airport { Id = Guid.NewGuid(), ICAO = "SBKP", Country = "Brazil", Tier = 1, Latitude = -23.0074, Longitude = -47.1345, IsInSimulator = true };
            var missingCloseNeighbor = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", Country = "Brazil", Tier = 3, Latitude = -23.4500, Longitude = -46.7000, IsInSimulator = false };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(origin, simNeighbor, simNeighbor2, missingCloseNeighbor);
            await db.Runways.AddRangeAsync(
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBMT", LengthFt = 5200, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDCO", LengthFt = 5000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SBKP", LengthFt = 10000, Surface = "Asphalt" },
                new Runway { Id = Guid.NewGuid(), AirportIdent = "SDXX", LengthFt = 4000, Surface = "Asphalt" }
            );
            await db.SaveChangesAsync();

            var gen = new MissionGenerator(db, null, new Random(123));
            var generated = (await gen.GenerateMissionsAsync(origin, now)).ToList();

            Assert.NotEmpty(generated);
            foreach (var mission in generated)
            {
                var airports = MissionAirports.ForBoard(mission);
                Assert.DoesNotContain("SDXX", airports, StringComparer.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public async Task Contratos_DestinoSumido_Listado_E_VoltouAoSimulador_NaoListado()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            var destAirport = new Airport { Id = Guid.NewGuid(), ICAO = "SDXX", IsInSimulator = false };
            var originAirport = new Airport { Id = Guid.NewGuid(), ICAO = "SBMT", IsInSimulator = true };
            var accepted = new List<Mission>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    Title = "Contrato teste",
                    IsAccepted = true,
                    OriginICAO = "SBMT",
                    DestinationICAO = "SDXX"
                }
            };

            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Airports.AddRangeAsync(originAirport, destAirport);
            await db.SaveChangesAsync();

            var unavailableBefore = await SimAirportAvailability.FindUnavailableContractsAsync(db, accepted, "SBMT");
            Assert.Single(unavailableBefore);
            Assert.Equal(accepted[0].Id, unavailableBefore[0].Mission.Id);
            Assert.Equal(new[] { "SDXX" }, unavailableBefore[0].MissingIcaos);

            // Aeroporto voltou ao simulador
            destAirport.IsInSimulator = true;
            await db.SaveChangesAsync();

            var unavailableAfter = await SimAirportAvailability.FindUnavailableContractsAsync(db, accepted, "SBMT");
            Assert.Empty(unavailableAfter);
        }

        [Fact]
        public void CountOutsideSimulator_ContaSoAsAusentes()
        {
            var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SDXX", "SDYY" };

            var missions = new List<Mission>
            {
                new() { Id = Guid.NewGuid(), OriginICAO = "SBMT", DestinationICAO = "SDCO" },
                new() { Id = Guid.NewGuid(), OriginICAO = "SBMT", DestinationICAO = "SDXX" },
                new()
                {
                    Id = Guid.NewGuid(),
                    OriginICAO = "SBMT",
                    DestinationICAO = "SBKP",
                    ContractData = JsonSerializer.Serialize(new MultiStopContractData
                    {
                        Stops = new List<StopPoint> { new() { Icao = "sdyy" } }
                    })
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    OriginICAO = "SBMT",
                    DestinationICAO = "SBMT",
                    OverflyWaypoints = "SDXX" // sobrevoo não conta
                }
            };

            int count = SimAirportAvailability.CountOutsideSimulator(missions, missing);

            Assert.Equal(2, count);
        }
    }
}
