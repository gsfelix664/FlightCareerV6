using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class FlightDispatchCheckTests
    {
        private static PilotAircraft Aircraft(bool interdicted = false) =>
            new() { Id = Guid.NewGuid(), Prefix = "PR-TST", IsInterdicted = interdicted, InterdictionReason = interdicted ? "Inspeção Anual Vencida" : string.Empty };

        private static List<AircraftComponent> Components(double engine, double airframe) => new()
        {
            new AircraftComponent { Kind = ComponentKind.Engine, Health = engine },
            new AircraftComponent { Kind = ComponentKind.Airframe, Health = airframe },
        };

        private static PartCatalog Catalog() => new(new[]
        {
            new PartDefinition { Id = "tire_main", Name = "Pneu principal", BlocksFlightWhenBroken = true },
            new PartDefinition { Id = "cabin_light", Name = "Luz de cabine", BlocksFlightWhenBroken = false },
        });

        [Fact]
        public void Crash_ComMotorECelulaZerados_BloqueiaMesmoSemInterdicao()
        {
            var block = FlightDispatchCheck.Evaluate(Aircraft(), Components(0, 0), Array.Empty<AircraftPart>(), Catalog());
            Assert.NotNull(block);
            Assert.Equal("Aeronave Destruída", block!.Title);
        }

        [Fact]
        public void AeronaveSaudavel_Libera()
        {
            Assert.Null(FlightDispatchCheck.Evaluate(Aircraft(), Components(80, 90), Array.Empty<AircraftPart>(), Catalog()));
        }

        [Fact]
        public void SoMotorZerado_NaoEPerdaTotal()
        {
            Assert.Null(FlightDispatchCheck.Evaluate(Aircraft(), Components(0, 50), Array.Empty<AircraftPart>(), Catalog()));
        }

        [Fact]
        public void Interditada_Bloqueia()
        {
            var block = FlightDispatchCheck.Evaluate(Aircraft(interdicted: true), Components(80, 90), Array.Empty<AircraftPart>(), Catalog());
            Assert.Equal("Aeronave Interditada", block!.Title);
        }

        [Fact]
        public void PecaQuebradaQueBloqueiaVoo_Bloqueia_OutraNao()
        {
            var aircraft = Aircraft();
            var quebradaCritica = new[] { new AircraftPart { PartId = "tire_main", IsBroken = true } };
            var quebradaLeve = new[] { new AircraftPart { PartId = "cabin_light", IsBroken = true } };

            var block = FlightDispatchCheck.Evaluate(aircraft, Components(80, 90), quebradaCritica, Catalog());
            Assert.Contains("Pneu principal", block!.Message);
            Assert.Null(FlightDispatchCheck.Evaluate(aircraft, Components(80, 90), quebradaLeve, Catalog()));
        }
    }
}
