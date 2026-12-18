using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Airports.Sim
{
    /// <summary>
    /// O seed do Little Navmap gravava Ids por SQL direto sem hífen ("N" e hex(randomblob)); o EF Core compara
    /// Guid como texto maiúsculo com hífens, então UPDATE/DELETE afetavam 0 linhas e a sincronização de
    /// aeroportos caía com DbUpdateConcurrencyException (2026-12-01).
    /// </summary>
    public class SimAirportGuidIdTests
    {
        private static async Task<(SqliteConnection Conn, DbContextOptions<AppDbContext> Options, Guid AirportId)> CreateLegacyDbAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
            }

            var airportId = Guid.NewGuid();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO Airports (Id, ICAO, Name, City, Country, Latitude, Longitude, ElevationFt, Tier, IsInSimulator, MsfsIdent,
                                          IlsEnds, Approaches, Gates, CargoParking, HasTower, LongestRunwayFt, LongestRunwayPaved,
                                          TierScore, IsMilitary, ScheduledService, TierRulesVersion, Source)
                    VALUES (@id, 'SDNY', 'Aeroclube', 'Nova Iguaçu', 'BR', -22.746, -43.464, 53, 3, 1, 'SDNY',
                            0, 0, 0, 0, 0, 3444, 1, 3, 0, 0, 3, 'LittleNavmap');
                    INSERT INTO Runways (Id, AirportIdent, LengthFt, WidthFt, Surface, IsLighted)
                    VALUES (hex(randomblob(16)), 'SDNY', 3444, 98, 'Asphalt', 0);";
                cmd.Parameters.AddWithValue("@id", airportId.ToString("N"));
                await cmd.ExecuteNonQueryAsync();
            }
            return (connection, options, airportId);
        }

        private static async Task ChangeAirportAndDeleteRunwaysAsync(DbContextOptions<AppDbContext> options)
        {
            await using var db = new AppDbContext(options);
            var airport = await db.Airports.SingleAsync(a => a.ICAO == "SDNY");
            airport.IsInSimulator = false;
            db.Runways.RemoveRange(await db.Runways.Where(r => r.AirportIdent == "SDNY").ToListAsync());
            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task IdSemHifen_EfNaoAtualiza_ReproduzOErro()
        {
            var (conn, options, _) = await CreateLegacyDbAsync();
            await using var _ = conn;

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ChangeAirportAndDeleteRunwaysAsync(options));
        }

        [Fact]
        public async Task EnsureSchemaUpdated_NormalizaIds_EfAtualizaEApaga()
        {
            var (conn, options, airportId) = await CreateLegacyDbAsync();
            await using var _ = conn;

            await using (var db = new AppDbContext(options))
            {
                await db.EnsureSchemaUpdatedAsync();
                await db.EnsureSchemaUpdatedAsync(); // idempotente
            }

            await ChangeAirportAndDeleteRunwaysAsync(options);

            await using (var db = new AppDbContext(options))
            {
                var airport = await db.Airports.SingleAsync(a => a.ICAO == "SDNY");
                Assert.Equal(airportId, airport.Id);
                Assert.False(airport.IsInSimulator);
                Assert.Equal(0, await db.Runways.CountAsync());
            }
        }

        [Fact]
        public async Task FormatoDoEf_EMaiusculoComHifens()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
            var id = Guid.NewGuid();
            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                db.Runways.Add(new Runway { Id = id, AirportIdent = "SBMT", LengthFt = 5000, WidthFt = 100, Surface = "Asphalt" });
                await db.SaveChangesAsync();
            }

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id FROM Runways";
            Assert.Equal(id.ToString().ToUpperInvariant(), (string)(await cmd.ExecuteScalarAsync())!);
        }
    }
}
