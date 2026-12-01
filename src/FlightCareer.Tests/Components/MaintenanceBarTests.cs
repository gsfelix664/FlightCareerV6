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

            Assert.Equal("ÓLEO & FILTROS (CICLO 12H)", bar.Title);
            Assert.Equal("0.0 h / 12 h", bar.ValueText);
            Assert.Equal("OK", bar.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, bar.Status);
            Assert.Equal(0.0, bar.Fraction, 3);
            Assert.True(bar.IsElapsedBar);
        }

        [Fact]
        public void Oleo_EmUsoENoLimite_BarraCresceEAtencao()
        {
            var mid = MaintenanceBar.Oil(6.0);
            Assert.Equal("6.0 h / 12 h", mid.ValueText);
            Assert.Equal("OK", mid.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, mid.Status);
            Assert.Equal(0.5, mid.Fraction, 3);

            var limit = MaintenanceBar.Oil(MaintenanceBar.OilWarnHours);
            Assert.Equal("10.8 h / 12 h", limit.ValueText);
            Assert.Equal("ATENÇÃO", limit.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, limit.Status);
            Assert.Equal(0.9, limit.Fraction, 3);
        }

        [Fact]
        public void Oleo_Vencido_FracaoLimitadaEmUmEVencido()
        {
            var zero = MaintenanceBar.Oil(0.0);
            Assert.Equal("12.0 h / 12 h", zero.ValueText);
            Assert.Equal("VENCIDO", zero.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, zero.Status);
            Assert.Equal(1.0, zero.Fraction, 3);

            var overdue = MaintenanceBar.Oil(-2.5);
            Assert.Equal("14.5 h / 12 h", overdue.ValueText);
            Assert.Equal("VENCIDO", overdue.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, overdue.Status);
            Assert.Equal(1.0, overdue.Fraction, 3);
        }

        [Fact]
        public void AnualIgnicaoTbo_EstadosEIntervalosDeMaintenancePricing()
        {
            var annualOk = MaintenanceBar.Annual(MaintenancePricing.AnnualInspectionIntervalHours);
            Assert.Equal("INSPEÇÃO ANUAL (CICLO 25H)", annualOk.Title);
            Assert.Equal("25.0 h restantes", annualOk.ValueText);
            Assert.Equal("EM DIA", annualOk.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Ok, annualOk.Status);
            Assert.Equal(1.0, annualOk.Fraction, 3);
            Assert.False(annualOk.IsElapsedBar);

            var annualWarn = MaintenanceBar.Annual(MaintenanceBar.AnnualWarnHours);
            Assert.Equal("ATENÇÃO", annualWarn.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, annualWarn.Status);
            Assert.Equal(0.1, annualWarn.Fraction, 3);

            var annualOverdue = MaintenanceBar.Annual(-1.0);
            Assert.Equal("0.0 h restantes", annualOverdue.ValueText);
            Assert.Equal("VENCIDO", annualOverdue.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Overdue, annualOverdue.Status);
            Assert.Equal(0.0, annualOverdue.Fraction, 3);

            var ign = MaintenanceBar.Ignition(62.5);
            Assert.Equal("IGNIÇÃO (CICLO 125H)", ign.Title);
            Assert.Equal("62.5 h restantes", ign.ValueText);
            Assert.Equal("EM DIA", ign.BadgeText);
            Assert.Equal(0.5, ign.Fraction, 3);

            var tboPiston = MaintenanceBar.Tbo(250.0, EngineClass.Piston);
            Assert.Equal("RETÍFICA / TBO (500H)", tboPiston.Title);
            Assert.Equal("250 h restantes", tboPiston.ValueText);
            Assert.Equal("EM DIA", tboPiston.BadgeText);
            Assert.Equal(0.5, tboPiston.Fraction, 3);

            var tboTurbine = MaintenanceBar.Tbo(900.0, EngineClass.Turboprop);
            Assert.Equal("RETÍFICA / TBO (900H)", tboTurbine.Title);
            Assert.Equal("900 h restantes", tboTurbine.ValueText);
            Assert.Equal(1.0, tboTurbine.Fraction, 3);

            var tboWarn = MaintenanceBar.Tbo(MaintenanceBar.TboWarnHours, EngineClass.Piston);
            Assert.Equal("ATENÇÃO", tboWarn.BadgeText);
            Assert.Equal(MaintenanceBarStatus.Attention, tboWarn.Status);
        }
    }
}
