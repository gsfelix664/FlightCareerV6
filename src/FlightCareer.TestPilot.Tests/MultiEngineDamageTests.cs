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
    /// <summary>B-30: em avião com mais de um motor, o dano por grupo fica no motor atingido.</summary>
    public class MultiEngineDamageTests
    {
        /// <summary>Devolve os valores na ordem dada; depois, sempre o último.</summary>
        private sealed class Sequence : IRandomSource
        {
            private readonly Queue<double> _values;
            private double _last;
            public Sequence(params double[] values) => _values = new Queue<double>(values);
            public double NextDouble() => _values.Count > 0 ? _last = _values.Dequeue() : _last;
        }

        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private static readonly PartCatalog Catalog = PartCatalog.LoadDefault();
        private static readonly PartComponentMapping Mapping = PartComponentMapping.CreateDefault();

        private static ComponentKind? KindOf(AircraftPart p) => Mapping.ResolveComponentKind(Catalog.Get(p.PartId)!.Group);

        /// <summary>Peça do grupo Motor no motor atingido, ou compartilhada pelos dois (ex.: bomba auxiliar).</summary>
        private static bool IsHit(AircraftPart p, int engine) =>
            KindOf(p) == ComponentKind.Engine && (p.EngineIndex == 0 || p.EngineIndex == engine);

        private static (ComponentFlightSession Session, PartFlightSession Parts, List<AircraftPart> Copies) Twin(IRandomSource random)
        {
            var copies = Catalog.Parts.Where(d => !d.MinorPart)
                .SelectMany(d => (d.PerEngine ? new[] { 1, 2 } : new[] { 0 })
                    .Select(i => new AircraftPart { Id = Guid.NewGuid(), PartId = d.Id, EngineIndex = i, Health = 90.0 }))
                .ToList();
            var parts = new PartFlightSession(Catalog, WearRuleCatalog.LoadDefault(),
                new AircraftLimitResolver(Array.Empty<AircraftLimitProfile>(), new Dictionary<string, IReadOnlyList<AircraftLimit>>()),
                Components, random);
            parts.Begin(copies, null, Array.Empty<string>());

            var session = new ComponentFlightSession(new SimConnectService(), Components, random, Catalog)
            {
                PartsDriven = true,
                PartDamageSink = parts.DamageGroup,
                PartBreakSink = parts.BreakPart,
                PartEngineCount = parts.EngineCount
            };
            session.Begin(Enum.GetValues<ComponentKind>().Select(k => new AircraftComponent { Kind = k, Health = 100.0 }).ToList(), null);
            return (session, parts, copies);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void FusaoDeBronzina_DanificaSoOMotorDaPecaQuebrada(int engine)
        {
            var (session, _, copies) = Twin(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "oil.pump" && p.EngineIndex == engine);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Oil).FailureModes.Single(m => m.Id == "oil.bearing_seizure");
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Oil, mode, broken.Health) };

            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.True(broken.IsBroken);
            Assert.All(copies.Where(p => p != broken), p =>
                Assert.Equal(IsHit(p, engine) ? 60.0 : 90.0, p.Health));
        }

        [Theory]
        [InlineData(0.1, 1)]
        [InlineData(0.9, 2)]
        public void AveNoMotor_DanificaSoOMotorSorteado(double engineRoll, int engine)
        {
            // acontece, 1º resultado (dano no motor), dano mínimo, motor
            var (session, _, copies) = Twin(new Sequence(0.0, 0.0, 0.0, engineRoll, 0.999999));
            var data = new SimTelemetry { Altitude = 1000.0, Airspeed = 120.0 };

            session.ProcessTick(data, 1.0 / 3600.0);

            var record = Assert.Single(session.History, r => r.Source == "Evento externo");
            Assert.Contains($"motor {engine})", record.Description);
            Assert.All(copies, p =>
                Assert.Equal(IsHit(p, engine) ? 75.0 : 90.0, p.Health));
        }

        [Fact]
        public void TetoDeSaude_ComMotorInformado_PoupaOOutro()
        {
            var (_, parts, copies) = Twin(new Sequence(0.999999));

            parts.ClampGroup(ComponentKind.Engine, 15.0, 1);

            Assert.All(copies, p =>
                Assert.Equal(IsHit(p, 1) ? 15.0 : 90.0, p.Health));
        }

        [Fact]
        public void SemMotorInformado_OuPecaCompartilhada_AtingeTodas()
        {
            var (_, parts, copies) = Twin(new Sequence(0.999999));

            parts.DamageGroup(ComponentKind.Engine, 10.0);
            parts.DamageGroup(ComponentKind.Electrical, 10.0, 2);

            Assert.All(copies.Where(p => KindOf(p) == ComponentKind.Engine), p => Assert.Equal(80.0, p.Health));
            Assert.All(copies.Where(p => KindOf(p) == ComponentKind.Electrical), p =>
                Assert.Equal(p.EngineIndex == 1 ? 90.0 : 80.0, p.Health));
        }
    }
}
