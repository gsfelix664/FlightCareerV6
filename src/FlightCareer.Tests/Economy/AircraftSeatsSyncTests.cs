using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.ValueObjects;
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
                await new DataSeeder(db).SyncAircraftSpecsAsync();
                await new DataSeeder(db).SyncAircraftSpecsAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                var seats = db.AircraftTypes.ToDictionary(t => t.Model, t => t.MaxPax);
                Assert.Equal(1, seats["Cessna C152"]);
                Assert.Equal(195, seats["A320neo"]);
                Assert.Equal(7, seats["Fora do CSV"]);
            }
        }

        [Fact]
        public async Task BancoAntigoRecebeTanqueCargaConsumoECombustivel()
        {
            await using var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                db.AircraftTypes.AddRange(
                    new AircraftType { Id = Guid.NewGuid(), Model = "Cessna Citation Longitude", FuelTankGallons = 1900, FuelType = "Jet A-1", PurchasePrice = 123 },
                    new AircraftType { Id = Guid.NewGuid(), Model = "C208B", FuelConsumptionGPH = 45, FuelType = "Jet A-1" },
                    new AircraftType { Id = Guid.NewGuid(), Model = "Diamond DA40NG", MaxPayloadLbs = 900, FuelType = "Avgas" });
                await db.SaveChangesAsync();
                await new DataSeeder(db).SyncAircraftSpecsAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                var types = db.AircraftTypes.ToDictionary(t => t.Model);
                Assert.Equal(2164, types["Cessna Citation Longitude"].FuelTankGallons);
                Assert.Equal(123, types["Cessna Citation Longitude"].PurchasePrice);
                Assert.Equal(66, types["C208B"].FuelConsumptionGPH);
                Assert.Equal(890, types["Diamond DA40NG"].MaxPayloadLbs);
                Assert.Equal("Jet A-1", types["Diamond DA40NG"].FuelType);
            }
        }

        /// <summary>Nenhum avião do catálogo pode ter carga máxima acima de MTOW − peso vazio.</summary>
        [Fact]
        public void CargaMaximaCabeNoMtowDeTodosOsAvioes()
        {
            var path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CSV", "aircrafts.csv");
            var rows = System.IO.File.ReadAllLines(path).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
            Assert.NotEmpty(rows);
            var acima = rows
                .Select(f => (Model: f[0], Payload: double.Parse(f[5], System.Globalization.CultureInfo.InvariantCulture), Spec: AircraftWeightSpecs.GetSpec(f[0])))
                .Where(x => x.Payload > x.Spec.MtowLbs - x.Spec.EmptyWeightLbs)
                .Select(x => x.Model);
            Assert.Empty(acima);
        }

        [Theory]
        [InlineData(539, "Jet A-1", 3611)]
        [InlineData(56, "Avgas", 336)]
        public void PesoDoTanqueSegueOCombustivel(double gal, string fuel, double lbs) =>
            Assert.Equal(lbs, Math.Round(new FuelGallons(gal).ToWeightLbs(fuel), 0));
    }
}
