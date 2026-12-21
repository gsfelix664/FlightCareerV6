using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>B-31: o modo da pane combina com a peça que quebrou.</summary>
    public class PartFailureModeTests
    {
        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private static readonly PartCatalog Parts = PartCatalog.LoadDefault();
        private static readonly PartComponentMapping Mapping = PartComponentMapping.CreateDefault();

        /// <summary>Primeiro sorteio (há pane?) sempre positivo; o segundo (qual modo) usa o valor dado.</summary>
        private sealed class ModeRoll : IRandomSource
        {
            private readonly double _mode;
            private bool _first = true;
            public ModeRoll(double mode) => _mode = mode;
            public double NextDouble()
            {
                if (!_first) return _mode;
                _first = false;
                return 0.0;
            }
        }

        private static PartFailure Break(string partId, EngineClass cls, double modeRoll)
        {
            var part = new AircraftPart { Id = Guid.NewGuid(), PartId = partId, Health = 0.0 };
            var engine = new PartFailureEngine(Components, Parts, cls, new ModeRoll(modeRoll));
            return Assert.Single(engine.Evaluate(new[] { part }, 1.0, _ => true, Array.Empty<ComponentKind>()));
        }

        private static string[] ModesOf(string partId, EngineClass cls = EngineClass.Piston) =>
            Enumerable.Range(0, 200).Select(i => Break(partId, cls, i / 200.0).Mode.Id).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();

        [Theory]
        [InlineData("electrical.voltage_regulator", "electrical.alternator")]
        [InlineData("electrical.battery", "electrical.battery")]
        [InlineData("electrical.wiring_harness", "electrical.bus_intermittent,electrical.harness_fire")]
        [InlineData("ignition.magneto_left", "ignition.magneto_left")]
        [InlineData("ignition.magneto_right", "ignition.magneto_right")]
        [InlineData("ignition.spark_plugs", "ignition.plug_fouling")]
        [InlineData("instruments.pitot_tube", "instruments.pitot")]
        [InlineData("airframe.flaps", "airframe.flap_jam")]
        [InlineData("airframe.wing_structure", "airframe.structural_crack")]
        [InlineData("hydraulic.pump", "airframe.hydraulic")]
        [InlineData("gear.main_struts", "gear.collapse,gear.strut_leak")]
        [InlineData("tires.main", "tires.blowout,tires.low_pressure")]
        [InlineData("tires.nose", "tires.low_pressure,tires.nose_blowout")]
        [InlineData("oil.lubricant", "oil.bearing_seizure,oil.degraded")]
        [InlineData("fuel.selector_valve", "engine.fuel_starvation,engine.power_loss")]
        public void PecaSoSorteiaModosQueCombinamComEla(string partId, string expected)
        {
            Assert.Equal(expected.Split(','), ModesOf(partId));
        }

        [Theory]
        [InlineData("avionics.flight_recorders_elt")] // saía "Curto no chicote elétrico"
        [InlineData("wing.ailerons")]                 // saía "Trinca estrutural"
        [InlineData("instruments.gyro_horizon")]
        [InlineData("engine.starter")]
        [InlineData("cabin.passenger_seats")]
        public void PecaSemModoProprio_UsaONomeEOEfeitoDela(string partId)
        {
            var def = Parts.Get(partId)!;
            foreach (double roll in new[] { 0.0, 0.5, 0.999 })
            {
                var failure = Break(partId, EngineClass.Piston, roll);

                Assert.Equal(def.Name, failure.Mode.Name);
                Assert.Equal(def.FailureEffect, failure.Mode.Description);
                Assert.Equal(FailureEffect.None, failure.Mode.Effect);
                Assert.Null(failure.Mode.PartCollateralKind);
                Assert.Null(DefectCatalog.CodeFor(failure.Mode.Effect, failure.Kind, failure.Mode.Critical));
            }
        }

        [Fact]
        public void ListaDePecasDoCatalogo_SoTemPecasDoMesmoComponente()
        {
            foreach (var component in Components.Components)
            foreach (var mode in component.FailureModes)
            foreach (var partId in mode.Parts ?? new List<string>())
            {
                var def = Parts.Get(partId);
                Assert.True(def != null, $"{mode.Id}: peça inexistente '{partId}'");
                Assert.True(Mapping.ResolveComponentKind(def!.Group) == component.Kind, $"{mode.Id}: '{partId}' é de outro componente");
            }
        }

        [Fact]
        public void ModoSoDePecas_DeclaraPecas_ENaoEntraNoAviaoSemPecas()
        {
            foreach (var component in Components.Components)
            {
                Assert.All(component.FailureModes.Where(m => m.PartsOnly), m => Assert.NotEmpty(m.Parts!));
                foreach (var cls in component.AppliesTo)
                    Assert.DoesNotContain(component.ModesFor(cls), m => m.PartsOnly);
            }
        }

        [Fact]
        public void EfeitoDaPeca_NaoTrazCabecalhoDeTabela()
        {
            Assert.DoesNotContain(Parts.Parts, p => p.FailureEffect?.Contains("idPeça") == true || p.FailureEffect?.Contains("external_lighting") == true);
        }

        [Fact]
        public void ModoComCircuito_SemMapa_NaoEntra()
        {
            var electrical = Components.Get(ComponentKind.Electrical);
            Assert.DoesNotContain(electrical.ModesFor(EngineClass.Piston), m => m.Id == "electrical.flap_breaker");
            Assert.DoesNotContain(electrical.ModesForPart(EngineClass.Piston, "electrical.circuit_breakers_relays"), m => m.Id == "electrical.flap_breaker");
            Assert.DoesNotContain(electrical.ModesForPart(EngineClass.Piston, "electrical.circuit_breakers_relays", new[] { "pitotHeat" }), m => m.Id == "electrical.flap_breaker");

            var modesSemMapa = Enumerable.Range(0, 200)
                .Select(i => Break("electrical.circuit_breakers_relays", EngineClass.Piston, i / 200.0).Mode.Id)
                .Distinct()
                .ToArray();
            Assert.DoesNotContain("electrical.flap_breaker", modesSemMapa);
        }

        [Fact]
        public void ModoComCircuito_ComFlapMotor_Entra()
        {
            var electrical = Components.Get(ComponentKind.Electrical);
            Assert.Contains(electrical.ModesForPart(EngineClass.Piston, "electrical.circuit_breakers_relays", new[] { "flapMotor" }), m => m.Id == "electrical.flap_breaker");
            Assert.DoesNotContain(electrical.ModesForPart(EngineClass.Piston, "electrical.wiring_harness", new[] { "flapMotor" }), m => m.Id == "electrical.flap_breaker");

            var part = new AircraftPart { Id = Guid.NewGuid(), PartId = "electrical.circuit_breakers_relays", Health = 0.0 };
            var ids = Enumerable.Range(0, 200)
                .Select(i =>
                {
                    var engine = new PartFailureEngine(Components, Parts, EngineClass.Piston, new ModeRoll(i / 200.0))
                    {
                        AvailableCircuits = new[] { "flapMotor" }
                    };
                    return Assert.Single(engine.Evaluate(new[] { part }, 1.0, _ => true, Array.Empty<ComponentKind>())).Mode.Id;
                })
                .Distinct()
                .ToArray();
            Assert.Contains("electrical.flap_breaker", ids);
        }
    }
}
