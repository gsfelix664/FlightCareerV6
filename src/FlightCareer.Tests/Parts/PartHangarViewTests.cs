using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class PartHangarViewTests
    {
        private readonly PartCatalog _catalog = PartCatalog.LoadDefault();

        [Fact]
        public void Build_NuncaInspecionada_UnknownETracoENuncaInspecionada()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 80.0,
                KnownHealth = null,
                KnownAtAirframeHours = null,
                IsBroken = false
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 50.0, careerNow: DateTime.UtcNow);

            Assert.Equal(PartKnownBand.Unknown, row.Band);
            Assert.Equal("—", row.HealthText);
            Assert.Equal("nunca inspecionada", row.SeenText);
            Assert.Null(row.KnownHealth);
        }

        [Fact]
        public void Build_VistaHa3h_TextoComHoras()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 62.0,
                KnownHealth = 62.0,
                KnownAtAirframeHours = 100.0,
                IsBroken = false
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 103.0, careerNow: DateTime.UtcNow);

            Assert.Equal(PartKnownBand.Green, row.Band);
            Assert.Equal("Boa", row.HealthText);
            Assert.Equal("visto há 3 h", row.SeenText);
        }

        [Fact]
        public void Build_VistaAgora()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 70.0,
                KnownHealth = 70.0,
                KnownAtAirframeHours = 150.0,
                IsBroken = false
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 150.0, careerNow: DateTime.UtcNow);

            Assert.Equal("visto agora", row.SeenText);
        }

        [Fact]
        public void Build_FaixasPeloConhecidoNaoPeloReal()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 15.0, // real vermelho
                KnownHealth = 55.0, // conhecido verde (>= 40%)
                KnownAtAirframeHours = 100.0,
                IsBroken = false
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 105.0, careerNow: DateTime.UtcNow);

            Assert.Equal(PartKnownBand.Green, row.Band);
            Assert.Equal("Boa", row.HealthText);
        }

        [Fact]
        public void Build_QuebradaVenceConhecido()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 0.0,
                KnownHealth = 90.0, // conhecido alto, mas quebrada
                KnownAtAirframeHours = 100.0,
                IsBroken = true
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 105.0, careerNow: DateTime.UtcNow);

            Assert.Equal(PartKnownBand.Broken, row.Band);
        }

        [Fact]
        public void Build_YellowERed()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var partYellow = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 30.0,
                KnownHealth = 30.0,
                KnownAtAirframeHours = 100.0,
                IsBroken = false
            };
            var partRed = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 10.0,
                KnownHealth = 10.0,
                KnownAtAirframeHours = 100.0,
                IsBroken = false
            };

            var rowYellow = PartHangarView.Build(partYellow, def, engineCount: 1, airframeHours: 100.0, careerNow: DateTime.UtcNow);
            var rowRed = PartHangarView.Build(partRed, def, engineCount: 1, airframeHours: 100.0, careerNow: DateTime.UtcNow);

            Assert.Equal(PartKnownBand.Yellow, rowYellow.Band);
            Assert.Equal(PartKnownBand.Red, rowRed.Band);
        }

        [Fact]
        public void Build_NomeComMotor()
        {
            var def = _catalog.Get("engine.cylinders")!; // PerEngine = true
            var partMotor2 = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                EngineIndex = 2
            };
            var partMotor1 = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                EngineIndex = 1
            };

            // 2 motores
            string nameBimotor = PartHangarView.DisplayName(partMotor2, def, engineCount: 2);
            Assert.Equal($"{def.Name} (motor 2)", nameBimotor);

            // 1 motor
            string nameMonomotor = PartHangarView.DisplayName(partMotor1, def, engineCount: 1);
            Assert.Equal(def.Name, nameMonomotor);
        }

        [Fact]
        public void Build_LifeNotePropagada()
        {
            var def = _catalog.Get("oil.lubricant")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "oil.lubricant",
                Health = 90.0,
                KnownHealth = 90.0,
                HoursSinceReplacement = def.LifeHours + 1.0,
                IsBroken = false
            };

            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 100.0, careerNow: DateTime.UtcNow);

            Assert.NotNull(row.LifeNote);
            Assert.Contains("vencido", row.LifeNote);
        }

        [Fact]
        public void BuildList_OrdemPorGravidade()
        {
            var pBroken = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.cylinders", IsBroken = true, KnownHealth = 50.0 };
            var pRed = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.carburetor", KnownHealth = 15.0, KnownAtAirframeHours = 100.0 };
            var pYellow = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.valves", KnownHealth = 35.0, KnownAtAirframeHours = 100.0 };
            var pUnknown = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.starter", KnownHealth = null };
            var pGreen = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.crankshaft", KnownHealth = 80.0, KnownAtAirframeHours = 100.0 };

            var list = new List<AircraftPart> { pGreen, pUnknown, pYellow, pBroken, pRed };

            var result = PartHangarView.BuildList(list, _catalog, engineCount: 1, airframeHours: 100.0, careerNow: DateTime.UtcNow);

            Assert.Equal(5, result.Count);
            Assert.Equal(PartKnownBand.Broken, result[0].Band);
            Assert.Equal(PartKnownBand.Red, result[1].Band);
            Assert.Equal(PartKnownBand.Yellow, result[2].Band);
            Assert.Equal(PartKnownBand.Unknown, result[3].Band);
            Assert.Equal(PartKnownBand.Green, result[4].Band);
        }

        [Fact]
        public void SelectRecommendedKnown_IgnoraSaudeReal()
        {
            var pHealth5KnownNull = new AircraftPart { Id = Guid.NewGuid(), PartId = "p1", Health = 5.0, KnownHealth = null, IsBroken = false };
            var pHealth50Known10 = new AircraftPart { Id = Guid.NewGuid(), PartId = "p2", Health = 50.0, KnownHealth = 10.0, IsBroken = false };
            var pBroken = new AircraftPart { Id = Guid.NewGuid(), PartId = "p3", Health = 90.0, KnownHealth = 90.0, IsBroken = true };
            var pGood = new AircraftPart { Id = Guid.NewGuid(), PartId = "p4", Health = 90.0, KnownHealth = 90.0, IsBroken = false };

            var selected = PartReplacementPlanner.SelectRecommendedKnown(new[] { pHealth5KnownNull, pHealth50Known10, pBroken, pGood });

            Assert.Equal(2, selected.Count);
            Assert.Contains(pHealth50Known10, selected);
            Assert.Contains(pBroken, selected);
            Assert.DoesNotContain(pHealth5KnownNull, selected);
            Assert.DoesNotContain(pGood, selected);
        }

        [Fact]
        public void Plan_MotivoPeloConhecido()
        {
            var pNull = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.cylinders", Health = 5.0, KnownHealth = null, IsBroken = false };
            var pYellow = new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.carburetor", Health = 80.0, KnownHealth = 30.0, IsBroken = false };

            var plan = PartReplacementPlanner.Plan(new[] { pNull, pYellow }, _catalog, "A", DateTime.UtcNow);

            Assert.Equal(2, plan.Items.Count);
            Assert.Equal("Troca por escolha do piloto", plan.Items[0].Reason);
            Assert.Equal("Faixa amarela", plan.Items[1].Reason);
        }

        [Fact]
        public void E5_KnownHealthSemKnownAtAirframeHours_RetornaUncertainEUnknown()
        {
            var def = _catalog.Get("engine.cylinders")!;
            var part = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "engine.cylinders",
                Health = 100.0,
                KnownHealth = 100.0,
                KnownAtAirframeHours = null,
                IsBroken = false
            };

            var display = PartHangarView.DisplayState(part, airframeHours: 25.0, growthPerHour: 0.4);
            var row = PartHangarView.Build(part, def, engineCount: 1, airframeHours: 25.0, careerNow: DateTime.UtcNow);
            var blocks = PartHangarView.VisualBlocks(row.Display, row.KnownHealth);

            Assert.Equal(PartDisplayState.Uncertain, display.State);
            Assert.Equal(PartKnownBand.Unknown, display.LastKnownBand);
            Assert.Null(display.HoursSinceSeen);

            Assert.Equal(PartDisplayState.Uncertain, row.Display.State);
            Assert.Equal(PartKnownBand.Unknown, row.Band);
            Assert.Equal("—", row.HealthText);
            Assert.Equal("nunca inspecionada", row.SeenText);
            Assert.True(blocks.IsUnknown);
            Assert.False(blocks.IsStale);
            Assert.False(blocks.IsBroken);
            Assert.Equal(0, blocks.FilledBlocks);
        }

        [Fact]
        public void VisualBlocks_TodosOsEstados()
        {
            var green = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 1.0), 90.0);
            Assert.Equal(new PartVisualBlocks(4, IsBroken: false, IsUnknown: false, IsStale: false), green);

            var worn = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Worn, PartKnownBand.Green, 1.0), 65.0);
            Assert.Equal(new PartVisualBlocks(3, IsBroken: false, IsUnknown: false, IsStale: false), worn);

            var yellow = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Yellow, PartKnownBand.Yellow, 1.0), 30.0);
            Assert.Equal(new PartVisualBlocks(2, IsBroken: false, IsUnknown: false, IsStale: false), yellow);

            var red = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Red, PartKnownBand.Red, 1.0), 10.0);
            Assert.Equal(new PartVisualBlocks(1, IsBroken: false, IsUnknown: false, IsStale: false), red);

            var broken = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Broken, PartKnownBand.Broken, 1.0), 0.0);
            Assert.Equal(new PartVisualBlocks(0, IsBroken: true, IsUnknown: false, IsStale: false), broken);

            var unknown = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null), null);
            Assert.Equal(new PartVisualBlocks(0, IsBroken: false, IsUnknown: true, IsStale: false), unknown);

            var staleGreenHigh = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Green, 20.0), 85.0);
            Assert.Equal(new PartVisualBlocks(4, IsBroken: false, IsUnknown: false, IsStale: true), staleGreenHigh);

            var staleGreenWorn = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Green, 20.0), 50.0);
            Assert.Equal(new PartVisualBlocks(3, IsBroken: false, IsUnknown: false, IsStale: true), staleGreenWorn);

            var staleYellow = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Yellow, 20.0), 30.0);
            Assert.Equal(new PartVisualBlocks(2, IsBroken: false, IsUnknown: false, IsStale: true), staleYellow);

            var staleRed = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Red, 20.0), 10.0);
            Assert.Equal(new PartVisualBlocks(1, IsBroken: false, IsUnknown: false, IsStale: true), staleRed);

            var staleBroken = PartHangarView.VisualBlocks(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Broken, 20.0), 0.0);
            Assert.Equal(new PartVisualBlocks(0, IsBroken: false, IsUnknown: false, IsStale: true), staleBroken);
        }

        [Fact]
        public void StaleAgeText_ELatestCheckText()
        {
            Assert.Null(PartHangarView.StaleAgeText(new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 2.0)));
            Assert.Null(PartHangarView.StaleAgeText(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null)));
            Assert.Equal("~5h atrás", PartHangarView.StaleAgeText(new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 5.0)));
            Assert.Equal("~3h atrás", PartHangarView.StaleAgeText(new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Green, 3.0)));

            Assert.Equal("Nenhuma inspeção registrada", PartHangarView.LatestCheckText(Array.Empty<PartDisplayInfo>()));
            Assert.Equal("Nenhuma inspeção registrada", PartHangarView.LatestCheckText(new[]
            {
                new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null)
            }));
            Assert.Equal("Última checagem: agora", PartHangarView.LatestCheckText(new[]
            {
                new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 0.2),
                new PartDisplayInfo(PartDisplayState.Worn, PartKnownBand.Green, 12.0)
            }));
            Assert.Equal("Última checagem: há 4 h", PartHangarView.LatestCheckText(new[]
            {
                new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null),
                new PartDisplayInfo(PartDisplayState.Worn, PartKnownBand.Green, 4.0),
                new PartDisplayInfo(PartDisplayState.Yellow, PartKnownBand.Yellow, 10.0)
            }));
        }

        [Fact]
        public void MatchesFilter_AllAttentionCriticalUninspected()
        {
            var green = new PartDisplayInfo(PartDisplayState.Green, PartKnownBand.Green, 1.0);
            var worn = new PartDisplayInfo(PartDisplayState.Worn, PartKnownBand.Green, 1.0);
            var yellow = new PartDisplayInfo(PartDisplayState.Yellow, PartKnownBand.Yellow, 1.0);
            var red = new PartDisplayInfo(PartDisplayState.Red, PartKnownBand.Red, 1.0);
            var broken = new PartDisplayInfo(PartDisplayState.Broken, PartKnownBand.Broken, 1.0);
            var uncertain = new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null);

            foreach (var item in new[] { green, worn, yellow, red, broken, uncertain })
            {
                Assert.True(PartHangarView.MatchesFilter(item, HangarPartFilter.All));
            }

            Assert.False(PartHangarView.MatchesFilter(green, HangarPartFilter.AttentionCritical));
            Assert.False(PartHangarView.MatchesFilter(worn, HangarPartFilter.AttentionCritical));
            Assert.True(PartHangarView.MatchesFilter(yellow, HangarPartFilter.AttentionCritical));
            Assert.True(PartHangarView.MatchesFilter(red, HangarPartFilter.AttentionCritical));
            Assert.True(PartHangarView.MatchesFilter(broken, HangarPartFilter.AttentionCritical));
            Assert.False(PartHangarView.MatchesFilter(uncertain, HangarPartFilter.AttentionCritical));

            Assert.False(PartHangarView.MatchesFilter(green, HangarPartFilter.Uninspected));
            Assert.False(PartHangarView.MatchesFilter(worn, HangarPartFilter.Uninspected));
            Assert.False(PartHangarView.MatchesFilter(yellow, HangarPartFilter.Uninspected));
            Assert.False(PartHangarView.MatchesFilter(red, HangarPartFilter.Uninspected));
            Assert.False(PartHangarView.MatchesFilter(broken, HangarPartFilter.Uninspected));
            Assert.True(PartHangarView.MatchesFilter(uncertain, HangarPartFilter.Uninspected));
        }

        [Fact]
        public void PartInspectionScope_EscopoERotulos()
        {
            var walkaroundDef = new PartDefinition { Id = "tires.main", VisibleOnWalkaround = true };
            var hiddenDef = new PartDefinition { Id = "engine.cylinders", VisibleOnWalkaround = false };

            Assert.Equal(HangarInspectionKind.Walkaround, PartInspectionScope.CheapestRevealingInspection(walkaroundDef, ComponentKind.Tires));
            Assert.Equal(HangarInspectionKind.Walkaround, PartInspectionScope.CheapestRevealingInspection(walkaroundDef, ComponentKind.Engine));
            Assert.Equal(HangarInspectionKind.OilChange, PartInspectionScope.CheapestRevealingInspection(hiddenDef, ComponentKind.Engine));
            Assert.Equal(HangarInspectionKind.OilChange, PartInspectionScope.CheapestRevealingInspection(hiddenDef, ComponentKind.Oil));
            Assert.Equal(HangarInspectionKind.Annual, PartInspectionScope.CheapestRevealingInspection(hiddenDef, ComponentKind.Electrical));
            Assert.Equal(HangarInspectionKind.Annual, PartInspectionScope.CheapestRevealingInspection(hiddenDef, null));

            Assert.True(PartInspectionScope.IsRevealedBy(walkaroundDef, ComponentKind.Tires, HangarInspectionKind.Walkaround));
            Assert.False(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Engine, HangarInspectionKind.Walkaround));

            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Engine, HangarInspectionKind.OilChange));
            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Oil, HangarInspectionKind.OilChange));
            Assert.False(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Electrical, HangarInspectionKind.OilChange));

            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Electrical, HangarInspectionKind.Annual));
            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, null, HangarInspectionKind.Annual));

            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Ignition, HangarInspectionKind.Ignition));
            Assert.False(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Engine, HangarInspectionKind.Ignition));

            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Engine, HangarInspectionKind.Overhaul));
            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.HotSection, HangarInspectionKind.Overhaul));
            Assert.True(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Oil, HangarInspectionKind.Overhaul));
            Assert.False(PartInspectionScope.IsRevealedBy(hiddenDef, ComponentKind.Brakes, HangarInspectionKind.Overhaul));

            Assert.False(PartInspectionScope.IsRevealedBy(walkaroundDef, ComponentKind.Tires, HangarInspectionKind.None));

            Assert.Equal("Requer Walkaround", PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.Walkaround));
            Assert.Equal("Requer Troca de Óleo", PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.OilChange));
            Assert.Equal("Requer Anual", PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.Annual));
            Assert.Equal("Requer Anual", PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.Ignition));
            Assert.Equal("Requer Anual", PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.Overhaul));
            Assert.Equal(string.Empty, PartInspectionScope.RequiredInspectionLabel(HangarInspectionKind.None));

            Assert.Equal("Verificável no Walkaround", PartInspectionScope.SourceTooltip(HangarInspectionKind.Walkaround));
            Assert.Equal("Verificada na Troca de óleo", PartInspectionScope.SourceTooltip(HangarInspectionKind.OilChange));
            Assert.Equal("Verificada na Inspeção anual", PartInspectionScope.SourceTooltip(HangarInspectionKind.Annual));
            Assert.Equal(string.Empty, PartInspectionScope.SourceTooltip(HangarInspectionKind.None));

            Assert.Equal("Walkaround", PartInspectionScope.ServiceName(HangarInspectionKind.Walkaround));
            Assert.Equal("Troca de óleo", PartInspectionScope.ServiceName(HangarInspectionKind.OilChange));
            Assert.Equal("Inspeção anual", PartInspectionScope.ServiceName(HangarInspectionKind.Annual));
            Assert.Equal("Revisão da ignição", PartInspectionScope.ServiceName(HangarInspectionKind.Ignition));
            Assert.Equal("Retífica do motor", PartInspectionScope.ServiceName(HangarInspectionKind.Overhaul));
            Assert.Equal(string.Empty, PartInspectionScope.ServiceName(HangarInspectionKind.None));

            Assert.Equal("peças visíveis por fora", PartInspectionScope.ServiceReach(HangarInspectionKind.Walkaround));
            Assert.Equal("motor e óleo", PartInspectionScope.ServiceReach(HangarInspectionKind.OilChange));
            Assert.Equal("avião inteiro", PartInspectionScope.ServiceReach(HangarInspectionKind.Annual));
            Assert.Equal("ignição", PartInspectionScope.ServiceReach(HangarInspectionKind.Ignition));
            Assert.Equal("motor", PartInspectionScope.ServiceReach(HangarInspectionKind.Overhaul));
            Assert.Equal(string.Empty, PartInspectionScope.ServiceReach(HangarInspectionKind.None));
        }
    }
}
