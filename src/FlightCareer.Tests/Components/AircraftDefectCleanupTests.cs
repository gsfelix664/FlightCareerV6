using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Components
{
    /// <summary>B-45: panes de avião que saiu da frota não ficam em AircraftDefects.</summary>
    public class AircraftDefectCleanupTests
    {
        private static AircraftDefect Defect(Guid aircraftId, string code) => new()
        {
            Id = Guid.NewGuid(), PilotAircraftId = aircraftId, Code = code, Title = code, Description = "",
            Cause = "teste", FlightPhase = "CRUZEIRO", IsGrounding = false, RepairCost = 100,
            DetectedAtUtc = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc)
        };

        private static async Task<(DbContextOptions<AppDbContext> Options, Guid Sold, Guid Kept)> SeedAsync(SqliteConnection connection)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var sold = Guid.NewGuid();
            var kept = Guid.NewGuid();
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Teste" };
            db.AircraftTypes.Add(type);
            db.Pilots.Add(pilot);
            db.PilotAircrafts.Add(new PilotAircraft { Id = sold, PilotId = pilot.Id, AircraftTypeId = type.Id, Prefix = "PP-AAA" });
            db.PilotAircrafts.Add(new PilotAircraft { Id = kept, PilotId = pilot.Id, AircraftTypeId = type.Id, Prefix = "PP-BBB" });
            var resolved = Defect(sold, "PITOT");
            resolved.IsResolved = true;
            db.AircraftDefects.AddRange(Defect(sold, "VACUUM"), resolved, Defect(kept, "ALT"));
            await db.SaveChangesAsync();
            return (options, sold, kept);
        }

        [Fact]
        public async Task Remover_aviao_apaga_as_panes_dele_e_mantem_as_dos_outros()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var (options, sold, kept) = await SeedAsync(connection);

            await using (var db = new AppDbContext(options))
            {
                var aircraft = await db.PilotAircrafts.SingleAsync(a => a.Id == sold);
                db.PilotAircrafts.Remove(aircraft);
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                Assert.False(await db.AircraftDefects.AnyAsync(d => d.PilotAircraftId == sold));
                Assert.Equal("ALT", (await db.AircraftDefects.SingleAsync()).Code);
                Assert.Equal(kept, (await db.AircraftDefects.SingleAsync()).PilotAircraftId);
            }
        }

        [Fact]
        public async Task Atualizacao_do_esquema_apaga_panes_orfas_de_bancos_antigos()
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var (options, sold, kept) = await SeedAsync(connection);

            await using (var db = new AppDbContext(options))
            {
                // Banco antigo: o avião saiu por SQL, sem passar pela limpeza do SaveChanges
                await db.Database.ExecuteSqlRawAsync("DELETE FROM AircraftComponents WHERE PilotAircraftId = {0};", sold);
                await db.Database.ExecuteSqlRawAsync("DELETE FROM PilotAircrafts WHERE Id = {0};", sold);
                Assert.Equal(3, await db.AircraftDefects.CountAsync());

                await db.EnsureSchemaUpdatedAsync();
                await db.EnsureSchemaUpdatedAsync(); // idempotente
            }

            await using (var db = new AppDbContext(options))
            {
                var remaining = await db.AircraftDefects.ToListAsync();
                Assert.Single(remaining);
                Assert.Equal(kept, remaining[0].PilotAircraftId);
            }
        }
    }
}
