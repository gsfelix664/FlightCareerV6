using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>
    /// B-16: peças provisionadas a ±3 % da barra (compra de usado e migração) não podem subir de graça
    /// no 1º voo. Depois de provisionar, as barras de componente seguem o agregado das peças, então a
    /// reconciliação do início do voo (<see cref="PartComponentBridge.ReconcilePartsFromComponents"/>) não muda nada.
    /// </summary>
    public class B16ProvisionedPartsAlignmentTests
    {
        private static readonly PartCatalog Parts = PartCatalog.LoadDefault();
        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private const string C152Features = "[\"piston\", \"fixedPitchProp\", \"fixedGear\", \"tricycleGear\", \"carbureted\", \"naturallyAspirated\", \"unpressurized\"]";

        private static void AssertAlignedAndStable(PilotAircraft aircraft)
        {
            var mapping = PartComponentMapping.CreateDefault();
            Assert.NotEmpty(aircraft.Components);

            foreach (var comp in aircraft.Components)
            {
                var groupParts = aircraft.Parts
                    .Where(p => Parts.Get(p.PartId) is { } d && mapping.ResolveComponentKind(d.Group) == comp.Kind)
                    .ToList();
                if (groupParts.Count == 0) continue;
                Assert.Equal(PartComponentBridge.AggregateHealth(groupParts, Parts, mapping.Aggregation), comp.Health, 3);
            }

            var before = aircraft.Parts.ToDictionary(p => p.Id, p => p.Health);
            int changed = PartComponentBridge.ReconcilePartsFromComponents(aircraft.Components, aircraft.Parts, Parts);
            Assert.Equal(0, changed);
            Assert.All(aircraft.Parts, p => Assert.Equal(before[p.Id], p.Health));
        }

        [Fact]
        public void ProvisionPurchasedAircraft_Used_ComponentsFollowParts_NoFreeRepairOnFirstFlight()
        {
            var migrator = new PartMigrationService(Parts, componentCatalog: Components);
            var plane = new PilotAircraft
            {
                Id = Guid.NewGuid(),
                Prefix = "PS-B16",
                CurrentAirframeHours = 3200.0,
                LandingsCount = 2900,
                EngineCondition = 92.0,
                TiresCondition = 88.0,
                AirframeCondition = 90.0,
                AvionicsCondition = 93.0,
                OilCondition = 95.0,
                MagnetosCondition = 94.0
            };

            migrator.ProvisionPurchasedAircraft(plane, new[] { "piston", "tricycleGear", "flaps" }, 1,
                92.0, 88.0, 90.0, 93.0, tsmoHours: 400.0);

            AssertAlignedAndStable(plane);

            // Colunas antigas também seguem as peças (o Hangar e o ReconcileFromLegacy do voo leem delas)
            var engine = plane.Components.Where(c => c.Kind is ComponentKind.Engine or ComponentKind.HotSection).Min(c => c.Health);
            Assert.Equal(engine, plane.EngineCondition, 3);
        }

        [Fact]
        public void ProvisionPurchasedAircraft_WithoutComponentCatalog_KeepsOldBehavior()
        {
            var migrator = new PartMigrationService(Parts);
            var plane = new PilotAircraft { Id = Guid.NewGuid(), CurrentAirframeHours = 850.0, EngineCondition = 62.0 };

            migrator.ProvisionPurchasedAircraft(plane, new[] { "piston", "tricycleGear" }, 1, 62.0, 65.0, 70.0, 68.0);

            Assert.NotEmpty(plane.Parts);
            Assert.Empty(plane.Components);
            Assert.Equal(62.0, plane.EngineCondition);
        }

        [Theory]
        [InlineData(true)]  // barras já criadas na abertura do app (AircraftComponentProvisioner roda antes)
        [InlineData(false)] // barras criadas pela própria migração
        public async Task MigrateAircraftAsync_ComponentsFollowParts_AndPersist(bool componentsExistBefore)
        {
            await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var aircraftId = Guid.NewGuid();

            await using (var db = new AppDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                await db.EnsureSchemaUpdatedAsync();

                var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
                var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto B16" };
                db.AircraftTypes.Add(type);
                db.Pilots.Add(pilot);
                db.AircraftLimitProfiles.Add(new AircraftLimitProfileEntity
                {
                    Id = Guid.NewGuid(),
                    AircraftTypeModel = "C152",
                    Class = "A",
                    DataVersion = 1,
                    EngineCount = 1,
                    FeaturesJson = C152Features,
                    SimMatchJson = "{\"TitlePatterns\":[\"C152\"],\"AtcModelPatterns\":[\"C152\"]}"
                });

                var aircraft = new PilotAircraft
                {
                    Id = aircraftId,
                    PilotId = pilot.Id,
                    AircraftTypeId = type.Id,
                    AircraftType = type,
                    Prefix = "PT-B16",
                    CurrentAirframeHours = 500.0,
                    LandingsCount = 450,
                    EngineCondition = 85.0,
                    AirframeCondition = 88.0,
                    TiresCondition = 82.0,
                    AvionicsCondition = 90.0
                };
                db.PilotAircrafts.Add(aircraft);
                if (componentsExistBefore)
                {
                    var comps = LegacyComponentMigrator.CreateComponents(aircraft, Components.ResolveEngineClass(type), Components, new SystemRandomSource(1));
                    db.AircraftComponents.AddRange(comps);
                }
                await db.SaveChangesAsync();
            }

            var migrator = new PartMigrationService(Parts, componentCatalog: Components);
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(1, await migrator.MigrateAllPendingAsync(db));
            }

            await using (var db = new AppDbContext(options))
            {
                var aircraft = await db.PilotAircrafts
                    .Include(a => a.Components)
                    .Include(a => a.Parts)
                    .FirstAsync(a => a.Id == aircraftId);

                Assert.NotEmpty(aircraft.Parts);
                Assert.Equal(aircraft.Components.Count, aircraft.Components.Select(c => c.Kind).Distinct().Count());
                AssertAlignedAndStable(aircraft);
            }
        }
    }
}
