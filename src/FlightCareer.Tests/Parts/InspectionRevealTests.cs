using FlightCareer.Domain.Components;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class InspectionRevealTests
    {
        private static readonly WearRuleCatalog Rules = WearRuleCatalog.LoadDefault();
        private static readonly ComponentCatalog Catalog = ComponentCatalog.LoadDefault();

        [Fact]
        public void PartIdsFor_SobrerrotacaoDoMotor_IncluiHeliceEMotor()
        {
            var ids = InspectionReveal.PartIdsFor(Rules, new[] { "ENGINE_OVERSPEED_INSPECTION" });

            Assert.Contains("propeller.blades", ids);
            Assert.Contains("engine.cylinders", ids);
            Assert.DoesNotContain("airframe.flaps", ids);
        }

        [Fact]
        public void PartIdsFor_FlapEFreio_UneOsEscopos()
        {
            var ids = InspectionReveal.PartIdsFor(Rules,
                new[] { "FLAP_OVERSPEED_INSPECTION", "HIGH_ENERGY_BRAKING_INSPECTION" });

            Assert.Contains("airframe.flaps", ids);
            Assert.Contains("brakes.pads_discs", ids);
            Assert.DoesNotContain("propeller.blades", ids);
        }

        [Fact]
        public void PartIdsFor_CodigoSemRegra_Vazio()
        {
            Assert.Empty(InspectionReveal.PartIdsFor(Rules, new[] { "ENGINE_FAILURE" }));
        }

        [Fact]
        public void PartIdsFor_Colisao_RevelaPecasDoLayout()
        {
            var aftIds = InspectionReveal.PartIdsFor(Rules, new[] { InspectionReveal.CollisionInspectionCode }, Catalog.Impact, "aft");
            Assert.Contains("fuselage.radome", aftIds);
            Assert.Contains("gear.nose_strut", aftIds);
            Assert.DoesNotContain("propeller.blades", aftIds);
            Assert.DoesNotContain("engine.cowling_nacelle", aftIds);

            var allIds = InspectionReveal.PartIdsFor(Rules, new[] { InspectionReveal.CollisionInspectionCode }, Catalog.Impact);
            Assert.Contains("propeller.blades", allIds);
            Assert.Contains("engine.fan", allIds);
        }
    }
}
