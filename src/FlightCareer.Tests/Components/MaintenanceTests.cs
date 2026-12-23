using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using Xunit;
using static FlightCareer.Tests.Components.TestData;

namespace FlightCareer.Tests.Components
{
    public class MaintenanceTests
    {
        [Fact]
        public void Todo_componente_tem_servico_e_custo_no_catalogo()
        {
            Assert.All(Catalog.Components, d =>
            {
                Assert.False(string.IsNullOrWhiteSpace(d.ServiceName));
                Assert.True(d.MinFullRepairCost > 0);
            });
        }

        [Fact]
        public void Orcamento_e_proporcional_ao_que_falta_e_respeita_o_minimo()
        {
            var def = Catalog.Get(ComponentKind.Tires); // mínimo 800 para 0 → 100%
            var tires = new AircraftComponent { Kind = ComponentKind.Tires, Health = 75 };

            Assert.Equal(200, ComponentMaintenance.RepairCost(def, tires, aircraftPurchasePrice: 300_000), 2);   // 0,0008 × 300k = 240 < 800
            Assert.Equal(1000, ComponentMaintenance.RepairCost(def, tires, aircraftPurchasePrice: 5_000_000), 2); // 0,0008 × 5M = 4.000 × 25%
            tires.Health = 100;
            Assert.Equal(0, ComponentMaintenance.RepairCost(def, tires, 300_000));
        }

        [Fact]
        public void Reparo_completo_zera_uso_e_revela_valor_exato()
        {
            var c = new AircraftComponent { Kind = ComponentKind.Brakes, Health = 35, CyclesSinceOverhaul = 400, LastInspectionAirframeHours = 0 };

            ComponentMaintenance.Repair(c, 250, new FixedRandom(0.5), Catalog.Visibility);

            Assert.Equal(100, c.Health);
            Assert.Equal(0, c.CyclesSinceOverhaul);
            Assert.True(HealthVisibility.GetDisplayedRange(c, 250, Catalog.Visibility).IsExact);
        }

        [Fact]
        public void Vida_restante_usa_horas_ou_ciclos()
        {
            var oil = new AircraftComponent { Kind = ComponentKind.Oil, HoursSinceOverhaul = 60 };
            var tires = new AircraftComponent { Kind = ComponentKind.Tires, CyclesSinceOverhaul = 100 };

            var (oilLeft, _, oilCycles) = ComponentMaintenance.RemainingLife(Catalog.Get(ComponentKind.Oil), oil, EngineClass.Piston);
            var (tireLeft, _, tireCycles) = ComponentMaintenance.RemainingLife(Catalog.Get(ComponentKind.Tires), tires, EngineClass.Piston);

            Assert.Equal(-10, oilLeft);
            Assert.False(oilCycles);
            Assert.Equal(150, tireLeft);
            Assert.True(tireCycles);
        }

        [Fact]
        public void IsDestroyed_so_quando_motor_e_celula_zerados()
        {
            var comps = NewComponents(EngineClass.Piston);
            Assert.False(AircraftStatusEvaluator.IsDestroyed(comps));

            comps.Get(ComponentKind.Engine).Health = 0;
            Assert.False(AircraftStatusEvaluator.IsDestroyed(comps));

            comps.Get(ComponentKind.Airframe).Health = 0;
            Assert.True(AircraftStatusEvaluator.IsDestroyed(comps));
        }
    }
}
