using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class InspectionDefectPolicyTests
    {
        [Fact]
        public void IsGrounding_TouchdownCodeWithIsGroundingTrue_ReturnsTrue()
        {
            var e = new PartWearInspectionEvent("HARD_LANDING_INSPECTION", "touchdown_hard_landing", "gear", true, "Pouso duro");

            Assert.True(InspectionDefectPolicy.IsGrounding(e));
        }

        [Fact]
        public void IsGrounding_NonTouchdownCodeWithIsGroundingTrue_ReturnsTrue()
        {
            var e = new PartWearInspectionEvent("ENGINE_OVERSPEED_INSPECTION", "piston_rpm_overspeed", "engine", true, "Sobrevelocidade de motor");

            Assert.True(InspectionDefectPolicy.IsGrounding(e));
        }

        [Fact]
        public void IsGrounding_TouchdownCodeWithIsGroundingFalse_ReturnsFalse()
        {
            var e = new PartWearInspectionEvent("HARD_LANDING_INSPECTION", "touchdown_hard_landing", "gear", false, "Pouso duro");

            Assert.False(InspectionDefectPolicy.IsGrounding(e));
        }

        [Fact]
        public void Title_WithDescription_FormatsWithDescription()
        {
            var e = new PartWearInspectionEvent("HARD_LANDING_INSPECTION", "touchdown_hard_landing", "gear", true, "Pouso duro");

            Assert.Equal("Inspeção: Pouso duro", InspectionDefectPolicy.Title(e));
        }

        [Fact]
        public void Title_WithEmptyDescription_FallsBackToGenericPhraseWithoutCode()
        {
            var e = new PartWearInspectionEvent("HARD_LANDING_INSPECTION", "touchdown_hard_landing", "gear", true, "");

            Assert.Equal("Inspeção pendente após uma ocorrência", InspectionDefectPolicy.Title(e));
        }

        [Fact]
        public void InspectionDefectPolicy_Title_SemRepetirNemCodigo()
        {
            var withPrefix = new PartWearInspectionEvent(
                "HARD_LANDING_INSPECTION",
                "touchdown_hard_landing",
                "gear",
                true,
                "Inspeção de trem após pouso duro");
            Assert.Equal("Inspeção de trem após pouso duro", InspectionDefectPolicy.Title(withPrefix));

            var withLowerPrefix = new PartWearInspectionEvent(
                "HARD_LANDING_INSPECTION",
                "touchdown_hard_landing",
                "gear",
                true,
                "inspeção estrutural pós-ocorrência");
            Assert.Equal("inspeção estrutural pós-ocorrência", InspectionDefectPolicy.Title(withLowerPrefix));

            var withoutPrefix = new PartWearInspectionEvent(
                "ENGINE_OVERSPEED_INSPECTION",
                "piston_rpm_overspeed",
                "engine",
                true,
                "Sobrevelocidade de motor");
            Assert.Equal("Inspeção: Sobrevelocidade de motor", InspectionDefectPolicy.Title(withoutPrefix));

            var emptyDesc = new PartWearInspectionEvent(
                "HIGH_ENERGY_BRAKING_INSPECTION",
                "brake_high_energy_antiskid",
                "brakes",
                false,
                "   ");
            var title = InspectionDefectPolicy.Title(emptyDesc);
            Assert.Equal("Inspeção pendente após uma ocorrência", title);
            Assert.DoesNotContain("HIGH_ENERGY_BRAKING_INSPECTION", title);
        }

        [Fact]
        public void DefectCatalog_GetInspectionCode_ReturnsNonGroundingAnd40PercentOfAnnual()
        {
            var spec = DefectCatalog.Get("FOO_INSPECTION");

            Assert.Equal("FOO_INSPECTION", spec.Code);
            Assert.Equal("Inspeção pendente", spec.Title);
            Assert.False(spec.IsGrounding);
            Assert.Equal(250, spec.BaseRepairCost);
            Assert.Equal(DefectEnforcement.None, spec.Enforcement);
        }

        [Fact]
        public void DefectCatalog_IsInspection_DetectsInspectionSuffix()
        {
            Assert.True(DefectCatalog.IsInspection("HARD_LANDING_INSPECTION"));
            Assert.False(DefectCatalog.IsInspection("ENGINE_FAILURE"));
        }
    }
}
