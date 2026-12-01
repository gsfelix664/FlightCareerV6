using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class LocalLegSummaryTests
{
    [Fact]
    public void ComAreaListaAreaAltitudeTglEPouso()
    {
        var mission = new Mission
        {
            RequiredTouchAndGoes = 2,
            OverflyWaypoints = "P:Área de instrução SW@-23.42363,-45.98504,3.0,3500,2500"
        };

        Assert.Equal("ÁREA + TGL", LocalLegSummary.RouteTag(mission));
        Assert.Equal(
            "↳ Área de instrução SW (2.500 a 3.500 ft acima da origem) → 2 toques e arremetidas → pouso completo em SBSJ",
            LocalLegSummary.TglAction(mission, "SBSJ"));
    }

    [Fact]
    public void ComAreaERefElevation_ExibeFaixaEmMsl()
    {
        var mission = new Mission
        {
            RequiredTouchAndGoes = 2,
            OverflyWaypoints = "P:Área de instrução SW@-23.42363,-45.98504,3.0,3500,2500,2000"
        };

        Assert.Equal("ÁREA + TGL", LocalLegSummary.RouteTag(mission));
        Assert.Equal(
            "↳ Área de instrução SW (4.500 a 5.500 ft MSL) → 2 toques e arremetidas → pouso completo em SBSJ",
            LocalLegSummary.TglAction(mission, "SBSJ"));
    }

    [Fact]
    public void SemAreaContinuaCircuitoDeTrafego()
    {
        var mission = new Mission { RequiredTouchAndGoes = 3 };

        Assert.Equal("TGL", LocalLegSummary.RouteTag(mission));
        Assert.Equal(
            "↳ Circuito de Tráfego: Toque e Arremetida (TGL) em SBSJ",
            LocalLegSummary.TglAction(mission, "SBSJ"));
    }
}
