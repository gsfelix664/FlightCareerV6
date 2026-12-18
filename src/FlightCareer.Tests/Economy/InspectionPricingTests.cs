using System;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    /// <summary>
    /// Preço das inspeções (2026-12-05): ocorrência = 40% da anual; várias no mesmo serviço com teto da anual;
    /// anual e ocorrência escalam juntas pelo valor do avião.
    /// </summary>
    public class InspectionPricingTests
    {
        private const double C152Price = 60000.0;      // fator 1
        private const double JetPrice = 2400000.0;     // fator das inspeções = raiz(16) = 4

        [Fact]
        public void AviaoPequeno_AnualCusta625_OcorrenciaCusta250()
        {
            Assert.Equal(625.0, MaintenancePricing.AnnualInspectionCost(C152Price));
            Assert.Equal(250.0, MaintenancePricing.EventInspectionCost(C152Price));
        }

        [Fact]
        public void AnualEOcorrencia_EscalamJuntasPeloValorDoAviao()
        {
            Assert.Equal(2500.0, MaintenancePricing.AnnualInspectionCost(JetPrice));
            Assert.Equal(1000.0, MaintenancePricing.EventInspectionCost(JetPrice));
            // Fator das inspeções limitado a 5
            Assert.Equal(625.0 * 5, MaintenancePricing.AnnualInspectionCost(100_000_000.0));
        }

        [Theory]
        [InlineData(C152Price)]
        [InlineData(JetPrice)]
        public void VariasInspecoes_NuncaPassamDoPrecoDaAnual(double price)
        {
            double annual = MaintenancePricing.AnnualInspectionCost(price);
            double one = MaintenancePricing.EventInspectionCost(price);

            Assert.Equal(0.0, MaintenancePricing.EventInspectionBatchCost(0, price));
            Assert.Equal(one, MaintenancePricing.EventInspectionBatchCost(1, price));
            Assert.Equal(2 * one, MaintenancePricing.EventInspectionBatchCost(2, price));
            Assert.Equal(annual, MaintenancePricing.EventInspectionBatchCost(3, price));
            Assert.Equal(annual, MaintenancePricing.EventInspectionBatchCost(10, price));
            Assert.True(one < annual);
        }

        [Fact]
        public void SugereAnual_ComDuasOuMaisPendentes()
        {
            Assert.False(MaintenancePricing.ShouldSuggestAnnual(0));
            Assert.False(MaintenancePricing.ShouldSuggestAnnual(1));
            Assert.True(MaintenancePricing.ShouldSuggestAnnual(2));
        }

        [Fact]
        public void CalculateRepairCost_InspecaoUsa40PorCentoDaAnual_PaneNormalMantemFator()
        {
            Assert.Equal(250.0, DefectCatalog.CalculateRepairCost("HARD_LANDING_INSPECTION", C152Price));
            Assert.Equal(1000.0, DefectCatalog.CalculateRepairCost("HARD_LANDING_INSPECTION", JetPrice));
            double engine = DefectCatalog.Get(DefectCatalog.EngineFailure).BaseRepairCost;
            Assert.Equal(engine * 16, DefectCatalog.CalculateRepairCost(DefectCatalog.EngineFailure, JetPrice));
        }

        [Fact]
        public void Quote_InspecoesComTeto_PaneNormalPeloRepairCost()
        {
            var defects = new[]
            {
                Inspection("HARD_LANDING_INSPECTION", storedCost: 400),
                Inspection("FLAP_OVERSPEED_INSPECTION", storedCost: 400),
                Inspection("HIGH_ENERGY_BRAKING_INSPECTION", storedCost: 400),
                new AircraftDefect { Id = Guid.NewGuid(), Code = DefectCatalog.EngineFailure, RepairCost = 900 }
            };

            var quote = DefectPartLink.Quote(defects, Array.Empty<AircraftPart>(), C152Price);

            Assert.Equal(3, quote.InspectionsCount);
            Assert.Equal(250.0, quote.InspectionUnitCost);
            Assert.Equal(625.0, quote.InspectionsCost);      // 3 × 250 = 750 → teto 625
            Assert.True(quote.InspectionsCapped);
            Assert.Equal(625.0 + 900.0, quote.DefectsCost);
            Assert.Equal(250.0, quote.LineCost(defects[0])); // preço atual, não os 400 gravados
            Assert.Equal(900.0, quote.LineCost(defects[3]));
        }

        [Fact]
        public void Quote_SemPreco_MantemComportamentoAntigo()
        {
            var defects = new[] { Inspection("HARD_LANDING_INSPECTION", storedCost: 400), Inspection("FLAP_OVERSPEED_INSPECTION", storedCost: 400) };

            var quote = DefectPartLink.Quote(defects, Array.Empty<AircraftPart>());

            Assert.Equal(800.0, quote.DefectsCost);
            Assert.Equal(0, quote.InspectionsCount);
            Assert.False(quote.InspectionsCapped);
        }

        private static AircraftDefect Inspection(string code, double storedCost)
            => new AircraftDefect { Id = Guid.NewGuid(), Code = code, Title = code, RepairCost = storedCost };
    }
}
