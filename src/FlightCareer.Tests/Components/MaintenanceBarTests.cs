using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class MaintenanceBarTests
    {
        [Fact]
        public void Oleo_RecemTrocado_FracaoZeroEOk()
        {
            var bar = MaintenanceBar.Oil(MaintenancePricing.OilChangeIntervalHours);

            Assert.Equal("Óleo e filtros", bar.Title);
            Assert.Equal("faltam 12.0 h", bar.ValueText);
            Assert.Equal("OK", bar.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, bar.Status);
            Assert.Equal(0.0, bar.Fraction, 3);
            Assert.True(bar.IsElapsedBar);
        }

        [Fact]
        public void Oleo_EmUsoENoLimite_BarraCresceEAtencao()
        {
            var mid = MaintenanceBar.Oil(6.0);
            Assert.Equal("faltam 6.0 h", mid.ValueText);
            Assert.Equal("OK", mid.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, mid.Status);
            Assert.Equal(0.5, mid.Fraction, 3);

            var limit = MaintenanceBar.Oil(MaintenanceBar.OilWarnHours);
            Assert.Equal("faltam 1.2 h", limit.ValueText);
            Assert.Equal("ATENÇÃO", limit.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, limit.Status);
            Assert.Equal(0.9, limit.Fraction, 3);
        }

        [Fact]
        public void Oleo_Vencido_FracaoLimitadaEmUmEVencido()
        {
            var zero = MaintenanceBar.Oil(0.0);
            Assert.Equal("vencida", zero.ValueText);
            Assert.Equal("VENCIDO", zero.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, zero.Status);
            Assert.Equal(1.0, zero.Fraction, 3);

            var overdue = MaintenanceBar.Oil(-2.5);
            Assert.Equal("vencida", overdue.ValueText);
            Assert.Equal("VENCIDO", overdue.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, overdue.Status);
            Assert.Equal(1.0, overdue.Fraction, 3);
        }

        [Fact]
        public void AnualIgnicaoTbo_EstadosEIntervalosDeMaintenancePricing()
        {
            var annualOk = MaintenanceBar.Annual(MaintenancePricing.AnnualInspectionIntervalHours);
            Assert.Equal("Inspeção anual", annualOk.Title);
            Assert.Equal("faltam 25.0 h", annualOk.ValueText);
            Assert.Equal("EM DIA", annualOk.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, annualOk.Status);
            Assert.Equal(1.0, annualOk.Fraction, 3);
            Assert.False(annualOk.IsElapsedBar);

            var annualWarn = MaintenanceBar.Annual(MaintenanceBar.AnnualWarnHours);
            Assert.Equal("ATENÇÃO", annualWarn.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, annualWarn.Status);
            Assert.Equal(0.1, annualWarn.Fraction, 3);

            var annualOverdue = MaintenanceBar.Annual(-1.0);
            Assert.Equal("vencida", annualOverdue.ValueText);
            Assert.Equal("VENCIDO", annualOverdue.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, annualOverdue.Status);
            Assert.Equal(0.0, annualOverdue.Fraction, 3);

            var ign = MaintenanceBar.Ignition(62.5);
            Assert.Equal("Ignição", ign.Title);
            Assert.Equal("faltam 62.5 h", ign.ValueText);
            Assert.Equal("EM DIA", ign.BadgeText);
            Assert.Equal(0.5, ign.Fraction, 3);

            var tboPiston = MaintenanceBar.Tbo(250.0, EngineClass.Piston);
            Assert.Equal("Retífica do motor", tboPiston.Title);
            Assert.Equal("faltam 250 h", tboPiston.ValueText);
            Assert.Equal("EM DIA", tboPiston.BadgeText);
            Assert.Equal(0.5, tboPiston.Fraction, 3);

            var tboTurbine = MaintenanceBar.Tbo(900.0, EngineClass.Turboprop);
            Assert.Equal("Retífica do motor", tboTurbine.Title);
            Assert.Equal("faltam 900 h", tboTurbine.ValueText);
            Assert.Equal(1.0, tboTurbine.Fraction, 3);

            var tboWarn = MaintenanceBar.Tbo(MaintenanceBar.TboWarnHours, EngineClass.Piston);
            Assert.Equal("ATENÇÃO", tboWarn.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, tboWarn.Status);
        }
    }
}
