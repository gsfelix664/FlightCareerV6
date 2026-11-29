using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarComponentGroupsTests
    {
        [Fact]
        public void HangarComponentGroups_CadaKind_EmExatamenteUmGrupo()
        {
            var allKinds = Enum.GetValues<ComponentKind>();
            var occurrences = new Dictionary<ComponentKind, int>();

            foreach (var group in HangarComponentGroups.All)
            {
                foreach (var kind in group.Kinds)
                {
                    occurrences[kind] = occurrences.GetValueOrDefault(kind) + 1;
                }
            }

            Assert.Equal(5, HangarComponentGroups.All.Count);
            foreach (var kind in allKinds)
            {
                Assert.True(occurrences.TryGetValue(kind, out int count), $"ComponentKind.{kind} ausente nos grupos.");
                Assert.Equal(1, count);
                var resolved = HangarComponentGroups.ForKind(kind);
                Assert.Contains(kind, resolved.Kinds);
            }
        }

        [Fact]
        public void HangarComponentGroups_Agrupamento_MotorEletricaTrem()
        {
            var engine = HangarComponentGroups.ForKind(ComponentKind.Engine);
            var oil = HangarComponentGroups.ForKind(ComponentKind.Oil);
            Assert.Same(engine, oil);
            Assert.Equal(ComponentKind.Engine, engine.Primary);
            Assert.Equal("Motor e lubrificação", engine.Name);
            Assert.Equal("Serviço de motor e lubrificação", engine.ServiceName);

            var electrical = HangarComponentGroups.ForKind(ComponentKind.Electrical);
            var ignition = HangarComponentGroups.ForKind(ComponentKind.Ignition);
            var instruments = HangarComponentGroups.ForKind(ComponentKind.Instruments);
            Assert.Same(electrical, ignition);
            Assert.Same(electrical, instruments);
            Assert.Equal(ComponentKind.Electrical, electrical.Primary);
            Assert.Equal("Elétrica, ignição e instrumentos", electrical.Name);
            Assert.Equal("Serviço elétrico, de ignição e instrumentos", electrical.ServiceName);

            var gear = HangarComponentGroups.ForKind(ComponentKind.LandingGear);
            var tires = HangarComponentGroups.ForKind(ComponentKind.Tires);
            var brakes = HangarComponentGroups.ForKind(ComponentKind.Brakes);
            Assert.Same(gear, tires);
            Assert.Same(gear, brakes);
            Assert.Equal(ComponentKind.LandingGear, gear.Primary);
            Assert.Equal("Trem de pouso, pneus e freios", gear.Name);
            Assert.Equal("Serviço de trem, pneus e freios", gear.ServiceName);

            var hot = HangarComponentGroups.ForKind(ComponentKind.HotSection);
            var airframe = HangarComponentGroups.ForKind(ComponentKind.Airframe);
            Assert.Equal(new[] { ComponentKind.HotSection }, hot.Kinds);
            Assert.Equal(new[] { ComponentKind.Airframe }, airframe.Kinds);
            Assert.Null(hot.Name);
            Assert.Null(hot.ServiceName);
            Assert.Null(airframe.Name);
            Assert.Null(airframe.ServiceName);
        }
    }
}
