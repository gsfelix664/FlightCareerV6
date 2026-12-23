using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>Horas e pousos coerentes com a saúde da peça (HORAS-USADO).</summary>
    public class PartUsageEstimateTests
    {
        private static readonly PartCatalog Catalog = PartCatalog.LoadDefault();
        private const string Trim = "empennage.trim_actuator"; // 1500 h
        private const string Cables = "empennage.control_cables"; // 2500 h e 2500 pousos

        private static AircraftPart Part(string id, double health, double hours, int cycles = 0) => new()
        {
            Id = Guid.NewGuid(),
            PartId = id,
            Health = health,
            KnownHealth = health,
            HoursSinceReplacement = hours,
            CyclesSinceReplacement = cycles
        };

        [Fact]
        public void UsadoComprado_PecaBoa_NuncaPassaDaVidaRecomendada()
        {
            var plane = new PilotAircraft { Id = Guid.NewGuid(), CurrentAirframeHours = 5304, LandingsCount = 5304 };
            new PartMigrationService(Catalog).ProvisionPurchasedAircraft(
                plane, new[] { "piston", "tricycleGear", "flaps" }, 1, 66.7, 45, 51, 62.7, 179.1);

            Assert.NotEmpty(plane.Parts);
            Assert.All(plane.Parts.Where(p => p.Health >= 40), p =>
            {
                var def = Catalog.Get(p.PartId)!;
                if (def.LifeHours > 0) Assert.True(p.HoursSinceReplacement < def.LifeHours, p.PartId);
                if (def.LifeCycles > 0) Assert.True(p.CyclesSinceReplacement < def.LifeCycles, p.PartId);
            });
        }

        [Fact]
        public void CapToHealth_CasoRealDoPpXix_CorrigeHorasEPousos()
        {
            var trim = Part(Trim, 55.8, 2210);
            var cables = Part(Cables, 51.9, 4008.3, 4008);

            Assert.True(PartUsageEstimate.CapToHealth(trim, Catalog.Get(Trim)!, 5304));
            Assert.True(PartUsageEstimate.CapToHealth(cables, Catalog.Get(Cables)!, 5304));

            Assert.Equal(947.1, trim.HoursSinceReplacement, 1);
            Assert.Equal(5304 - 947.1, trim.LastReplacedAirframeHours, 1);
            Assert.Equal(55.8, trim.Health);
            Assert.Equal(1717.9, cables.HoursSinceReplacement, 1);
            Assert.Equal(1718, cables.CyclesSinceReplacement);
        }

        [Fact]
        public void CapToHealth_UsoCoerente_PousosCurtosEPecaQuebrada_NaoMudam()
        {
            var def = Catalog.Get(Cables)!;
            Assert.False(PartUsageEstimate.CapToHealth(Part(Cables, 55, 1000, 2400), def, 5304));

            var broken = Part(Cables, 0, 9000);
            broken.IsBroken = true;
            Assert.False(PartUsageEstimate.CapToHealth(broken, def, 9999));
        }

        [Fact]
        public void PecaDesgastadaEmVoo_NaoEhCorrigida()
        {
            // Mesmo sem estresse, o motor de desgaste gasta 70 pontos por vida: o uso real cabe no teto.
            var def = Catalog.Get(Trim)!;
            var part = Part(Trim, 100, 0);
            part.EngineIndex = 0;
            for (int i = 0; i < 1600; i++)
            {
                part.HoursSinceReplacement += 1;
                part.Health = Math.Max(0, part.Health - 70.0 / def.LifeHours * PartHealthBands.LowHealthWearMultiplier(part.Health, new PartBandSettings()));
            }

            Assert.False(PartUsageEstimate.CapToHealth(part, def, 5304));
            Assert.Contains("passou da vida recomendada", PartInspectionFlags.LifeNote(part, def, DateTime.UtcNow));
        }

        [Fact]
        public async Task RepairInflatedUsage_GravaUmaVezESegundaExecucaoNaoMudaNada()
        {
            using var connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = OFF;";
                pragma.ExecuteNonQuery();
            }
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var id = Guid.NewGuid();
            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Teste" };
                var type = new AircraftType { Id = Guid.NewGuid(), Model = "C172" };
                db.Add(pilot);
                db.Add(type);
                var plane = new PilotAircraft { Id = id, PilotId = pilot.Id, AircraftTypeId = type.Id, Prefix = "PP-XIX", CurrentAirframeHours = 5304 };
                plane.Parts.Add(Part(Trim, 55.8, 2210));
                db.PilotAircrafts.Add(plane);
                await db.SaveChangesAsync();
            }

            var service = new PartMigrationService(Catalog);
            await using (var db = new AppDbContext(options)) Assert.Equal(1, await service.RepairInflatedUsageAsync(db));
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(0, await service.RepairInflatedUsageAsync(db));
                var part = await db.AircraftParts.SingleAsync(p => p.PilotAircraftId == id);
                Assert.Equal(947.1, part.HoursSinceReplacement, 1);
                Assert.Equal(55.8, part.Health);
            }
        }
    }
}
