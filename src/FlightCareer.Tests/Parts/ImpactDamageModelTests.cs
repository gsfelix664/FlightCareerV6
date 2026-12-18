using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class ImpactDamageModelTests
    {
        private static readonly ComponentCatalog Catalog = ComponentCatalog.LoadDefault();
        private static readonly PartCatalog PartsCatalog = PartCatalog.LoadDefault();

        private static AircraftPart Part(string partId, int engineIndex = 0, double health = 100.0, bool isBroken = false, DateTime? brokenAt = null) =>
            new()
            {
                Id = Guid.NewGuid(),
                PartId = partId,
                EngineIndex = engineIndex,
                Health = health,
                IsBroken = isBroken,
                BrokenAtUtc = brokenAt
            };

        [Fact]
        public void CatalogoImpact_TodasAsPecasExistemNoPartCatalog()
        {
            Assert.NotEmpty(Catalog.Impact.Common);
            Assert.Contains("nose", Catalog.Impact.ByLayout.Keys);
            Assert.Contains("wing", Catalog.Impact.ByLayout.Keys);
            Assert.Contains("aft", Catalog.Impact.ByLayout.Keys);

            ImpactDamageModel.ValidateCatalog(Catalog.Impact, PartsCatalog);
        }

        [Fact]
        public void Nose_32Kt_QuebraHelice_DanificaCapoEBerco_RadomeSoSeInstalado()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var withoutRadome = new List<AircraftPart>
            {
                Part("propeller.blades", 1),
                Part("engine.cowling_nacelle", 1),
                Part("engine.mounts_trusses", 1),
                Part("fuselage.frames_bulkheads", 0)
            };

            var res1 = ImpactDamageModel.Apply(withoutRadome, 32.0, "nose", Catalog.Impact, now);
            Assert.Equal(32.0 / 60.0, res1.Severity, 4);

            var prop = withoutRadome.Single(p => p.PartId == "propeller.blades");
            var cowl = withoutRadome.Single(p => p.PartId == "engine.cowling_nacelle");
            var mount = withoutRadome.Single(p => p.PartId == "engine.mounts_trusses");

            Assert.True(prop.IsBroken);
            Assert.Equal(0.0, prop.Health);
            Assert.Equal(now, prop.BrokenAtUtc);
            Assert.Equal(100.0, res1.Damages.Single(d => d.Part == prop).LossPct, 2);

            // 140 * (32/60) = 74.666... -> saúde ~25.33%
            Assert.False(cowl.IsBroken);
            Assert.InRange(res1.Damages.Single(d => d.Part == cowl).LossPct, 74.6, 74.7);
            Assert.InRange(cowl.Health, 25.3, 25.4);

            // 100 * (32/60) = 53.333... -> saúde ~46.67%
            Assert.False(mount.IsBroken);
            Assert.InRange(res1.Damages.Single(d => d.Part == mount).LossPct, 53.3, 53.4);
            Assert.DoesNotContain(res1.Damages, d => d.Part.PartId == "fuselage.radome");

            // Com radome instalado: radome recebe 160 * (32/60) = 85.33%
            var withRadome = new List<AircraftPart> { Part("fuselage.radome", 0) };
            var res2 = ImpactDamageModel.Apply(withRadome, 32.0, "nose", Catalog.Impact, now);
            var radome = Assert.Single(res2.Damages);
            Assert.Equal("fuselage.radome", radome.Part.PartId);
            Assert.InRange(radome.LossPct, 85.3, 85.4);
        }

        [Fact]
        public void Nose_20Kt_HelicePerde667Pct_NadaQuebra()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var parts = new List<AircraftPart>
            {
                Part("propeller.blades", 1),
                Part("engine.cowling_nacelle", 1),
                Part("fuselage.windshield_windows", 0)
            };

            var res = ImpactDamageModel.Apply(parts, 20.0, "nose", Catalog.Impact, now);
            var propDamage = res.Damages.Single(d => d.Part.PartId == "propeller.blades");

            Assert.InRange(propDamage.LossPct, 66.6, 66.7);
            Assert.All(res.Damages, d => Assert.False(d.Broke));
            Assert.All(parts, p => Assert.False(p.IsBroken));
        }

        [Fact]
        public void Wing_32Kt_AplicaEmTodosOsMotores()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var parts = new List<AircraftPart>
            {
                Part("propeller.blades", 1),
                Part("propeller.blades", 2),
                Part("fuselage.frames_bulkheads", 0)
            };

            var res = ImpactDamageModel.Apply(parts, 32.0, "wing", Catalog.Impact, now);
            var propDamages = res.Damages.Where(d => d.Part.PartId == "propeller.blades").ToList();

            Assert.Equal(2, propDamages.Count);
            Assert.All(propDamages, d => Assert.InRange(d.LossPct, 53.3, 53.4));
        }

        [Fact]
        public void Aft_NenhumaPecaDeMotorOuHeliceSofreDano()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var parts = new List<AircraftPart>
            {
                Part("engine.fan", 1),
                Part("engine.cowling_nacelle", 1),
                Part("engine.compressor", 2),
                Part("propeller.blades", 1),
                Part("fuselage.windshield_windows", 0)
            };

            var res = ImpactDamageModel.Apply(parts, 60.0, "aft", Catalog.Impact, now);

            Assert.DoesNotContain(res.Damages, d =>
                d.Part.PartId.StartsWith("engine.", StringComparison.OrdinalIgnoreCase) ||
                d.Part.PartId.StartsWith("propeller.", StringComparison.OrdinalIgnoreCase));
            var windshield = Assert.Single(res.Damages);
            Assert.Equal("fuselage.windshield_windows", windshield.Part.PartId);
            Assert.Equal(80.0, windshield.LossPct, 2);
        }

        [Fact]
        public void PerdaAcimaDe60Kt_GravidadeLimitadaA1()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var parts = new List<AircraftPart> { Part("fuselage.longerons_stringers", 0) };

            var res = ImpactDamageModel.Apply(parts, 95.0, "nose", Catalog.Impact, now);

            Assert.Equal(1.0, res.Severity, 4);
            Assert.Equal(40.0, Assert.Single(res.Damages).LossPct, 2);
            Assert.Equal(60.0, parts[0].Health, 2);
        }

        [Fact]
        public void PecaJaQuebrada_Ignorada()
        {
            var oldBrokenAt = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
            var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var broken = Part("propeller.blades", 1, health: 0.0, isBroken: true, brokenAt: oldBrokenAt);
            var intact = Part("engine.cowling_nacelle", 1, health: 100.0);

            var res = ImpactDamageModel.Apply(new[] { broken, intact }, 32.0, "nose", Catalog.Impact, now);

            Assert.DoesNotContain(res.Damages, d => d.Part == broken);
            Assert.Equal(oldBrokenAt, broken.BrokenAtUtc);
            Assert.Contains(res.Damages, d => d.Part == intact);
        }
    }
}
