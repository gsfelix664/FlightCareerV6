using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.UI.Services;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    /// <summary>B-28: a pane de uma peça não derruba as outras do grupo (sessão real de voo, sem o simulador).</summary>
    public class PartFailureCollateralTests
    {
        private sealed class NoLuck : IRandomSource
        {
            public double NextDouble() => 0.999999; // nenhum evento externo
        }

        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private static readonly PartCatalog Catalog = PartCatalog.LoadDefault();
        private static readonly PartComponentMapping Mapping = PartComponentMapping.CreateDefault();

        private static ComponentKind? KindOf(AircraftPart p) => Mapping.ResolveComponentKind(Catalog.Get(p.PartId)!.Group);

        /// <summary>Aplica a pane na primeira peça do grupo, com todas em 50 %, e devolve as peças depois do tick.</summary>
        private static (AircraftPart Broken, List<AircraftPart> Others) Fail(ComponentKind kind, string modeId)
        {
            var random = new NoLuck();
            var parts = new PartFlightSession(Catalog, WearRuleCatalog.LoadDefault(),
                new AircraftLimitResolver(Array.Empty<AircraftLimitProfile>(), new Dictionary<string, IReadOnlyList<AircraftLimit>>()),
                Components, random);
            var copies = Catalog.Parts.Where(d => !d.MinorPart)
                .Select(d => new AircraftPart { Id = Guid.NewGuid(), PartId = d.Id, Health = 50.0 }).ToList();
            parts.Begin(copies, null, Array.Empty<string>());

            var broken = copies.First(p => KindOf(p) == kind);
            var mode = Components.Components.Single(c => c.Kind == kind).FailureModes.Single(m => m.Id == modeId);

            var session = new ComponentFlightSession(new SimConnectService(), Components, random, Catalog)
            {
                PartsDriven = true,
                PartDamageSink = parts.DamageGroup,
                PartBreakSink = parts.BreakPart,
                PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, kind, mode, broken.Health) }
            };
            session.Begin(new List<AircraftComponent> { new() { Kind = ComponentKind.Engine, Health = 100.0 } }, null);
            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.Contains(session.History, r => r.Kind == kind && r.Source == "Desgaste");
            return (broken, copies.Where(p => p != broken).ToList());
        }

        [Theory]
        [InlineData(ComponentKind.Tires, "tires.blowout")]
        [InlineData(ComponentKind.Tires, "tires.low_pressure")]
        [InlineData(ComponentKind.Brakes, "brakes.fade")]
        [InlineData(ComponentKind.LandingGear, "gear.strut_leak")]
        [InlineData(ComponentKind.Engine, "engine.ifsd")]
        public void PaneSemDanoColateral_SoQuebraAPecaSorteada(ComponentKind kind, string modeId)
        {
            var (broken, others) = Fail(kind, modeId);

            Assert.True(broken.IsBroken);
            Assert.Equal(0.0, broken.Health);
            Assert.Contains(others, p => KindOf(p) == kind); // o grupo tem outras peças para proteger
            Assert.All(others, p => Assert.Equal(50.0, p.Health));
        }

        [Theory]
        [InlineData(ComponentKind.LandingGear, "gear.collapse", ComponentKind.Airframe, 20.0)]
        [InlineData(ComponentKind.Oil, "oil.bearing_seizure", ComponentKind.Engine, 20.0)]
        [InlineData(ComponentKind.Electrical, "electrical.harness_fire", ComponentKind.Electrical, 30.0)]
        public void DanoColateralDeclarado_AtingeSoOGrupoAlvo(ComponentKind kind, string modeId, ComponentKind target, double expected)
        {
            var (broken, others) = Fail(kind, modeId);

            Assert.True(broken.IsBroken);
            Assert.Contains(others, p => KindOf(p) == target);
            Assert.All(others, p => Assert.Equal(KindOf(p) == target ? expected : 50.0, p.Health));
        }
    }
}
