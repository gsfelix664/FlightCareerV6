using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class RouteFuelPlannerTests
    {
        [Fact]
        public void Plan_ABordoCobreRota_SemAbastecimento()
        {
            // 10 GPH, 100 KT -> reserva 7,5 gal; pernas: 100 NM (10 gal) + 150 NM (15 gal) = 25 gal. Total c/ reserva = 32,5 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBSJ", 100.0, false),
                new RouteFuelLeg("SBSJ", "SBTA", 150.0, false)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 35.0, tankGal: 50.0, gph: 10.0, cruiseKts: 100.0, _ => 6.0);

            Assert.Equal(250.0, plan.RouteNm, 3);
            Assert.Equal(25.0, plan.RouteFuelGal, 3);
            Assert.Equal(7.5, plan.ReserveGal, 3);
            Assert.Equal(35.0, plan.FuelOnboardGal, 3);
            Assert.Null(plan.FirstRefuelLegIndex);
            Assert.Null(plan.RefuelIcao);
            Assert.Equal(0.0, plan.RefuelGal, 3);
            Assert.Equal(0.0, plan.RefuelCost, 3);
            Assert.False(plan.RefuelForbidden);
            Assert.Equal(0.0, plan.ExtraAtOriginGal, 3);
            Assert.False(plan.RouteExceedsTank);

            Assert.Equal(2, plan.Legs.Count);
            Assert.Equal(35.0, plan.Legs[0].FuelAtDepartureGal, 3);
            Assert.Equal(25.0, plan.Legs[0].FuelAtArrivalGal, 3);
            Assert.Equal(25.0, plan.Legs[1].FuelAtDepartureGal, 3);
            Assert.Equal(10.0, plan.Legs[1].FuelAtArrivalGal, 3);
        }

        [Fact]
        public void Plan_TerceiraPernaExigeAbastecer_IndicaIcaoGalõesECusto()
        {
            // 10 GPH, 100 KT -> reserva 7,5 gal. Pernas: 100 NM (10), 100 NM (10), 100 NM (10), 50 NM (5).
            // A bordo 30 gal:
            // Perna 0: 30 >= 10 + 7,5 -> chega com 20
            // Perna 1: 20 >= 10 + 7,5 -> chega com 10
            // Perna 2 (índice 2, decolando de SBSP): 10 < 10 + 7,5 -> abastece em SBSP!
            // Restante a partir da perna 2 = 10 + 5 = 15 gal; + reserva 7,5 = 22,5 gal necessários; faltam 12,5 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBSJ", 100.0, false),
                new RouteFuelLeg("SBSJ", "SBSP", 100.0, false),
                new RouteFuelLeg("SBSP", "SBRJ", 100.0, false),
                new RouteFuelLeg("SBRJ", "SBGL", 50.0, false)
            };

            double PriceAt(string icao) => icao switch
            {
                "SBJD" => 5.0,
                "SBSJ" => 6.0,
                "SBSP" => 7.2,
                _ => 8.0
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 30.0, tankGal: 60.0, gph: 10.0, cruiseKts: 100.0, PriceAt);

            Assert.Equal(2, plan.FirstRefuelLegIndex);
            Assert.Equal("SBSP", plan.RefuelIcao);
            Assert.Equal(12.5, plan.RefuelGal, 3);
            Assert.Equal(12.5 * 7.2, plan.RefuelCost, 3);
            Assert.False(plan.RefuelForbidden);
            Assert.False(plan.RouteExceedsTank);
            Assert.Equal(22.5, plan.Legs[2].FuelAtDepartureGal, 3);
            Assert.Equal(7.5, plan.Legs[3].FuelAtArrivalGal, 3);
        }

        [Fact]
        public void Plan_AbastecimentoEmEscalaProibida_MarcaForbiddenEExtraNaOrigem()
        {
            // 10 GPH, 100 KT -> reserva 7,5 gal.
            // Contrato multi-escala nos trechos 0->1->2 (proibido reabastecer antes da perna 1 e da perna 2), seguido de perna 3 (liberada).
            // Pernas: 100 NM (10), 100 NM (10), 100 NM (10), 50 NM (5).
            // A bordo 20 gal: perna 0 chega com 10; na perna 1 (SBTA, proibida) 10 < 10 + 7,5.
            // Para completar o contrato sem abastecer até o fim da última perna proibida (índice 2):
            // 10 + 10 + 10 + 7,5 = 37,5 gal na origem; com 20 gal a bordo, ExtraAtOriginGal = 17,5 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBTA", 100.0, false),
                new RouteFuelLeg("SBTA", "SBSJ", 100.0, true),
                new RouteFuelLeg("SBSJ", "SBSP", 100.0, true),
                new RouteFuelLeg("SBSP", "SBRJ", 50.0, false)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 20.0, tankGal: 50.0, gph: 10.0, cruiseKts: 100.0, _ => 6.0);

            Assert.Equal(1, plan.FirstRefuelLegIndex);
            Assert.Equal("SBTA", plan.RefuelIcao);
            Assert.True(plan.RefuelForbidden);
            Assert.Equal(17.5, plan.ExtraAtOriginGal, 3);
        }

        [Fact]
        public void Plan_ExtraNaoCabeNoTanque_ExtraZero()
        {
            // Mesmo cenário acima (precisaria de 37,5 gal na origem para cumprir o contrato sem abastecer), mas tanque = 35 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBTA", 100.0, false),
                new RouteFuelLeg("SBTA", "SBSJ", 100.0, true),
                new RouteFuelLeg("SBSJ", "SBSP", 100.0, true)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 20.0, tankGal: 35.0, gph: 10.0, cruiseKts: 100.0, _ => 6.0);

            Assert.Equal(1, plan.FirstRefuelLegIndex);
            Assert.True(plan.RefuelForbidden);
            Assert.Equal(0.0, plan.ExtraAtOriginGal, 3);
        }

        [Fact]
        public void Plan_RotaMaiorQueTanque_RouteExceedsTank()
        {
            // 10 GPH, 100 KT -> reserva 7,5 gal. Tanque 30 gal, a bordo 20 gal.
            // Perna 0: 100 NM (10 gal) -> 20 >= 10 + 7,5, chega com 10 gal.
            // Perna 1 (SBSJ): 10 < 20 + 7,5. Restante = 20 + 15 = 35 gal; + reserva 7,5 = 42,5 gal > tanque 30 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBSJ", 100.0, false),
                new RouteFuelLeg("SBSJ", "SBRJ", 200.0, false),
                new RouteFuelLeg("SBRJ", "SBKP", 150.0, false)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 20.0, tankGal: 30.0, gph: 10.0, cruiseKts: 100.0, _ => 6.0);

            Assert.Equal(1, plan.FirstRefuelLegIndex);
            Assert.Equal("SBSJ", plan.RefuelIcao);
            Assert.Equal(20.0, plan.RefuelGal, 3); // 30 - 10
            Assert.True(plan.RouteExceedsTank);
        }

        [Fact]
        public void Plan_GphOuCruzeiroZero_UsaPadroes()
        {
            // Padrões: 8 GPH e 110 KT -> 110 NM = 8 gal; reserva = 8 * 0,75 = 6 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBKP", 110.0, false)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 14.0, tankGal: 30.0, gph: 0.0, cruiseKts: 0.0, _ => 5.0);

            Assert.Equal(8.0, plan.RouteFuelGal, 3);
            Assert.Equal(6.0, plan.ReserveGal, 3);
            Assert.Null(plan.FirstRefuelLegIndex);
        }

        [Fact]
        public void Plan_RefuelGalLimitadoAoTanque()
        {
            // 10 GPH, 100 KT -> reserva 7,5 gal. Tanque 40 gal, a bordo 20 gal.
            // Perna 0: 150 NM (15 gal) -> 20 < 15 + 7,5 -> precisa abastecer na origem (perna 0).
            // Restante = 15 + 25 = 40 gal; + reserva 7,5 = 47,5 gal.
            // Déficit = 27,5 gal, mas no tanque (40) só cabem mais 20 gal.
            var legs = new[]
            {
                new RouteFuelLeg("SBJD", "SBSJ", 150.0, false),
                new RouteFuelLeg("SBSJ", "SBRJ", 250.0, false)
            };

            var plan = RouteFuelPlanner.Plan(legs, fuelOnboardGal: 20.0, tankGal: 40.0, gph: 10.0, cruiseKts: 100.0, _ => 5.5);

            Assert.Equal(0, plan.FirstRefuelLegIndex);
            Assert.Equal("SBJD", plan.RefuelIcao);
            Assert.Equal(20.0, plan.RefuelGal, 3);
            Assert.Equal(20.0 * 5.5, plan.RefuelCost, 3);
            Assert.True(plan.RouteExceedsTank);
        }

        [Fact]
        public void Plan_SemPernas_RetornaZerado()
        {
            var plan = RouteFuelPlanner.Plan(Array.Empty<RouteFuelLeg>(), fuelOnboardGal: 20.0, tankGal: 40.0, gph: 10.0, cruiseKts: 100.0, _ => 5.0);

            Assert.Equal(0.0, plan.RouteNm, 3);
            Assert.Equal(0.0, plan.RouteFuelGal, 3);
            Assert.Equal(7.5, plan.ReserveGal, 3);
            Assert.Null(plan.FirstRefuelLegIndex);
            Assert.Empty(plan.Legs);
        }

        [Fact]
        public void FindNoRefuelContractAtDeparture_PernaZeroSempreNulo_EscalaComRequireNoRefuelDetectada()
        {
            var noRefuelContract = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Rota Executiva",
                MissionCategoryType = "multi_stop",
                ContractData = JsonSerializer.Serialize(new MultiStopContractData
                {
                    RequireNoRefuel = true,
                    Stops = new List<StopPoint> { new() { Icao = "SBSJ" } }
                })
            };

            var refuelAllowedContract = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Carga Multi-Escala",
                MissionCategoryType = "multi_stop",
                ContractData = JsonSerializer.Serialize(new MultiStopContractData
                {
                    RequireNoRefuel = false,
                    Stops = new List<StopPoint> { new() { Icao = "SBTA" } }
                })
            };

            // Contrato comum que possui outro tipo de JSON (ex.: Survey) não deve ser confundido com RequireNoRefuel=true
            var simpleSurveyMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = "Levantamento",
                MissionCategoryType = "survey",
                ContractData = JsonSerializer.Serialize(new SurveyContractData { WidthNM = 5, LengthNM = 5 })
            };

            var legPlans = new List<BriefingLegPlan>
            {
                new("SBJD", "SBSJ", BriefingLegKind.ContractStop, noRefuelContract, "full_stop", false, null, null,
                    Array.Empty<Mission>(), new[] { noRefuelContract, simpleSurveyMission }),
                new("SBSJ", "SBTA", BriefingLegKind.Navigation, noRefuelContract, "full_stop", true, null, null,
                    new[] { noRefuelContract }, new[] { noRefuelContract, refuelAllowedContract, simpleSurveyMission }),
                new("SBTA", "SBRJ", BriefingLegKind.Navigation, refuelAllowedContract, "full_stop", true, null, null,
                    new[] { refuelAllowedContract }, new[] { refuelAllowedContract })
            };

            Assert.Null(RouteFuelPlanner.FindNoRefuelContractAtDeparture(legPlans, 0));
            Assert.Same(noRefuelContract, RouteFuelPlanner.FindNoRefuelContractAtDeparture(legPlans, 1));
            Assert.Null(RouteFuelPlanner.FindNoRefuelContractAtDeparture(legPlans, 2));
        }
    }
}
