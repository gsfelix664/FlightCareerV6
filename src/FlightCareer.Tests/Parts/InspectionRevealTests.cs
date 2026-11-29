using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class InspectionRevealTests
    {
        private static readonly WearRuleCatalog Rules = WearRuleCatalog.LoadDefault();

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
    }
}
