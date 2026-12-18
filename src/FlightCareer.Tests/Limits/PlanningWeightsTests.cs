using FlightCareer.Domain.Services;
using Xunit;

namespace FlightCareer.Tests.Limits;

public class PlanningWeightsTests
{
    private static readonly AircraftWeightSpec C152 = AircraftWeightSpecs.GetSpec("Cessna C152");

    [Fact]
    public void OutroAviaoNoSimulador_UsaPesosOficiais()
    {
        // C172 carregado no simulador, C152 no Hangar: antes dava 1.787 lb contra 1.670 lb.
        var w = AircraftWeightSpecs.ForPlanning(C152, simIsSameAircraft: false, simEmptyLbs: 1567, simMtowLbs: 2558);

        Assert.Equal(C152, w);
        Assert.True(w.EmptyWeightLbs + 35 + 185 <= w.MtowLbs);
    }

    [Fact]
    public void MesmoAviao_UsaPesosDoSimulador()
    {
        Assert.Equal(new AircraftWeightSpec(1675, 1081), AircraftWeightSpecs.ForPlanning(C152, true, 1081.2, 1675.1));
    }

    [Fact]
    public void MesmoAviaoSemLeitura_CaiNosOficiais()
    {
        Assert.Equal(C152, AircraftWeightSpecs.ForPlanning(C152, true, 0, 0));
    }
}
