using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class AircraftSeatsSyncTests
    {
        [Fact]
        public async Task BancoAntigoPassaAContarSoPassageiros()
        {
            await using var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                db.AircraftTypes.AddRange(
                    new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", MaxPax = 2 },
                    new AircraftType { Id = Guid.NewGuid(), Model = "A320neo", MaxPax = 195 },
                    new AircraftType { Id = Guid.NewGuid(), Model = "Fora do CSV", MaxPax = 7 });
                await db.SaveChangesAsync();
                await new DataSeeder(db).SyncAircraftSeatsAsync();
                await new DataSeeder(db).SyncAircraftSeatsAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                var seats = db.AircraftTypes.ToDictionary(t => t.Model, t => t.MaxPax);
                Assert.Equal(1, seats["Cessna C152"]);
                Assert.Equal(195, seats["A320neo"]);
                Assert.Equal(7, seats["Fora do CSV"]);
            }
        }
    }
}
