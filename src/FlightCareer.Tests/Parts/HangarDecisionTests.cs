using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarDecisionTests
    {
        private static HangarDecisionInput BaseInput() => new()
        {
            IsDestroyed = false,
            IsInterdicted = false,
            IsInsured = true,
            EngineClass = EngineClass.Piston,
            HoursUntilOil = 10.0,
            HoursUntilAnnual = 20.0,
            HoursUntilIgnition = 100.0,
            HoursUntilOverhaul = 400.0,
            OilCost = 180.0,
            AnnualCost = 625.0,
            IgnitionCost = 450.0,
            OverhaulCost = 12000.0,
            InsuranceCost = 320.0
        };

        private static HangarPartInput Part(
            string name,
            PartDisplayState state,
            bool blocksFlightWhenBroken = false,
            bool isCritical = false,
            string? lifeNote = null,
            HangarInspectionKind revealedBy = HangarInspectionKind.Annual,
            double replaceCost = 100.0,
            Guid? id = null) =>
            new(id ?? Guid.NewGuid(), name, state, blocksFlightWhenBroken, isCritical, lifeNote, revealedBy, replaceCost);

        [Fact]
        public void AviaoNovo_TudoConhecido_PodeVoarSemItens()
        {
            var input = BaseInput() with
            {
                Parts =
                [
                    Part("Pneu principal", PartDisplayState.Green),
                    Part("Vela de ignição", PartDisplayState.Worn)
                ]
            };

            var decision = HangarDecisionPlanner.Build(input);

            Assert.Equal(HangarVerdict.CanFly, decision.Verdict);
            Assert.Equal("Pode voar", decision.Title);
            Assert.Equal("Pode voar", decision.ShortTitle);
            Assert.Equal("Nada pendente.", decision.Reason);
            Assert.Equal("Estado de todas as peças conhecido", decision.CertaintyText);
            Assert.Null(decision.Main);
            Assert.Empty(decision.Items);
        }

        [Fact]
        public void MotorEInternasSemInspecao_SoSugereAnual()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part("Cilindros", PartDisplayState.Uncertain, isCritical: true, revealedBy: HangarInspectionKind.OilChange),
                    Part("Alternador", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Annual)
                ]
            });

            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.AnnualInspection, item.Kind);
            Assert.Equal(HangarActionPriority.Recommended, item.Priority);
            Assert.Equal("2 peças internas sem inspeção recente", item.Title);
        }

        [Theory]
        [InlineData(true, 0.0)]
        [InlineData(false, 0.5)]
        public void MotorSemInspecao_AnualVencidaOuPerto_NaoSugereOleo(bool interditada, double horasAnual)
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInterdicted = interditada,
                HoursUntilAnnual = horasAnual,
                Parts = [Part("Cilindros", PartDisplayState.Uncertain, isCritical: true, revealedBy: HangarInspectionKind.OilChange)]
            });

            Assert.Equal(HangarActionKind.AnnualInspection, Assert.Single(decision.Items).Kind);
        }

        [Fact]
        public void OleoVencido_ContinuaNaListaJuntoComAnual()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                HoursUntilOil = 0.0,
                Parts =
                [
                    Part("Cilindros", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.OilChange),
                    Part("Alternador", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Annual)
                ]
            });

            Assert.Equal(2, decision.Items.Count);
            Assert.Contains(decision.Items, i => i.Kind == HangarActionKind.AnnualInspection);
            Assert.Contains(decision.Items, i => i.Kind == HangarActionKind.OilChange && i.Title == "Troca de óleo vencida");
        }

        [Fact]
        public void SoMotorSemInspecao_SugereOleo()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts = [Part("Cilindros", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.OilChange)]
            });

            Assert.Equal(HangarActionKind.OilChange, Assert.Single(decision.Items).Kind);
        }

        [Fact]
        public void SoIncertezaExternaNaoCritica_ComRessalvas_MainEhWalkaround()
        {
            var input = BaseInput() with
            {
                Parts =
                [
                    Part("Pneu do nariz", PartDisplayState.Uncertain, isCritical: false, revealedBy: HangarInspectionKind.Walkaround),
                    Part("Fuselagem", PartDisplayState.Green)
                ]
            };

            var decision = HangarDecisionPlanner.Build(input);

            Assert.Equal(HangarVerdict.CanFlyWithRemarks, decision.Verdict);
            Assert.Equal("Pode voar, com ressalvas", decision.Title);
            Assert.Equal("Com ressalvas", decision.ShortTitle);
            Assert.Equal("1 peça externa sem inspeção recente.", decision.Reason);
            Assert.Equal("1 de 2 peças com estado conhecido", decision.CertaintyText);

            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.Walkaround, item.Kind);
            Assert.Equal(HangarActionPriority.Recommended, item.Priority);
            Assert.Equal(3, item.Rank);
            Assert.Equal("1 peça externa sem inspeção recente", item.Title);
            Assert.Equal("O walkaround mostra o estado dela sem custo.", item.Detail);
            Assert.Equal("Fazer walkaround", item.ButtonLabel);
            Assert.Equal(0.0, item.Cost);
            Assert.Equal(item, decision.Main);

            // Plural para 2+ peças externas
            var plural = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part("Luz de navegação", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Walkaround),
                    Part("Tubo de Pitot", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Walkaround)
                ]
            });
            var pluralItem = Assert.Single(plural.Items);
            Assert.Equal("2 peças externas sem inspeção recente", pluralItem.Title);
            Assert.Equal("O walkaround mostra o estado delas sem custo.", pluralItem.Detail);
        }

        [Fact]
        public void IncertezaInternaNaoCritica_PodeVoar_ItemPodeEsperar_SemMain()
        {
            var naoCritica = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part("Alternador", PartDisplayState.Uncertain, isCritical: false, revealedBy: HangarInspectionKind.Annual),
                    Part("Bateria", PartDisplayState.Green)
                ]
            });

            Assert.Equal(HangarVerdict.CanFly, naoCritica.Verdict);
            Assert.Equal("Pode voar", naoCritica.Title);
            Assert.Equal("Pode voar", naoCritica.ShortTitle);
            Assert.Equal("1 item pode esperar.", naoCritica.Reason);
            Assert.Equal("1 de 2 peças com estado conhecido", naoCritica.CertaintyText);
            Assert.Null(naoCritica.Main);

            var itemNaoCritico = Assert.Single(naoCritica.Items);
            Assert.Equal(HangarActionKind.AnnualInspection, itemNaoCritico.Kind);
            Assert.Equal(HangarActionPriority.CanWait, itemNaoCritico.Priority);
            Assert.Equal(0, itemNaoCritico.Rank);
            Assert.Equal("1 peça interna sem inspeção recente", itemNaoCritico.Title);
            Assert.Equal("A anual mostra o estado do avião inteiro.", itemNaoCritico.Detail);
            Assert.Equal("Fazer inspeção anual", itemNaoCritico.ButtonLabel);
            Assert.Equal(625.0, itemNaoCritico.Cost);

            // Mesma peça crítica -> ressalvas e Main é a anual
            var critica = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part("Alternador", PartDisplayState.Uncertain, isCritical: true, revealedBy: HangarInspectionKind.Annual),
                    Part("Bateria", PartDisplayState.Green)
                ]
            });

            Assert.Equal(HangarVerdict.CanFlyWithRemarks, critica.Verdict);
            Assert.Equal("Pode voar, com ressalvas", critica.Title);
            Assert.Equal("Com ressalvas", critica.ShortTitle);
            Assert.Equal("1 peça interna sem inspeção recente.", critica.Reason);
            var itemCritico = Assert.Single(critica.Items);
            Assert.Equal(HangarActionKind.AnnualInspection, itemCritico.Kind);
            Assert.Equal(HangarActionPriority.Recommended, itemCritico.Priority);
            Assert.Equal(4, itemCritico.Rank);
            Assert.Equal(itemCritico, critica.Main);
        }

        [Fact]
        public void PaneNoGo_NaoPodeVoar_MainEhReparar()
        {
            var defectId = Guid.NewGuid();
            var single = HangarDecisionPlanner.Build(BaseInput() with
            {
                Defects =
                [
                    new HangarDefectInput(defectId, "Falha no motor", "Motor perdeu potência em voo", "ENG_FAIL", IsGrounding: true, IsInspectionOnly: false, LinkedPartIds: [], Cost: 950.0)
                ]
            });

            Assert.Equal(HangarVerdict.CannotFly, single.Verdict);
            Assert.Equal("Não pode voar", single.Title);
            Assert.Equal("Não pode voar", single.ShortTitle);
            Assert.Equal("Falha no motor.", single.Reason);
            var item = Assert.Single(single.Items);
            Assert.Equal(HangarActionKind.RepairDefect, item.Kind);
            Assert.Equal(HangarActionPriority.BlocksFlight, item.Priority);
            Assert.Equal(0, item.Rank);
            Assert.Equal("Falha no motor", item.Title);
            Assert.Equal("Motor perdeu potência em voo. Impede o voo.", item.Detail);
            Assert.Equal("Reparar", item.ButtonLabel);
            Assert.Equal(950.0, item.Cost);
            Assert.Equal(defectId, item.TargetId);
            Assert.Equal("ENG_FAIL", item.Tooltip);
            Assert.Equal(item, single.Main);

            // 2 bloqueios -> singular
            var twoBlocks = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInsured = false,
                Defects =
                [
                    new HangarDefectInput(defectId, "Falha no motor", "Sem potência.", null, IsGrounding: true, IsInspectionOnly: false, LinkedPartIds: [], Cost: 950.0)
                ]
            });
            Assert.Equal(HangarVerdict.CannotFly, twoBlocks.Verdict);
            Assert.Equal("Falha no motor e mais 1 pendência que impede o voo.", twoBlocks.Reason);

            // 3 bloqueios -> plural
            var threeBlocks = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInterdicted = true,
                IsInsured = false,
                Defects =
                [
                    new HangarDefectInput(defectId, "Falha no motor", "Sem potência.", null, IsGrounding: true, IsInspectionOnly: false, LinkedPartIds: [], Cost: 950.0)
                ]
            });
            Assert.Equal("Falha no motor e mais 2 pendências que impedem o voo.", threeBlocks.Reason);
        }

        [Fact]
        public void PecaQuebradaLigadaAPane_NaoDuplica()
        {
            var partId = Guid.NewGuid();
            var defectId = Guid.NewGuid();

            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Defects =
                [
                    new HangarDefectInput(defectId, "Pneu estourado", "Estourou no pouso", null, IsGrounding: true, IsInspectionOnly: false, LinkedPartIds: [partId], Cost: 210.0)
                ],
                Parts =
                [
                    Part("Pneu principal", PartDisplayState.Broken, blocksFlightWhenBroken: true, replaceCost: 210.0, id: partId)
                ]
            });

            Assert.Equal(HangarVerdict.CannotFly, decision.Verdict);
            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.RepairDefect, item.Kind);
            Assert.Equal(defectId, item.TargetId);
            Assert.Equal("Pneu estourado", item.Title);
            Assert.Equal(210.0, item.Cost);
        }

        [Fact]
        public void SeguroVencido_NaoPodeVoar()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInsured = false,
                InsuranceCost = 410.0,
                Parts = [Part("Fuselagem", PartDisplayState.Green)]
            });

            Assert.Equal(HangarVerdict.CannotFly, decision.Verdict);
            Assert.Equal("Não pode voar", decision.Title);
            Assert.Equal("Não pode voar", decision.ShortTitle);
            Assert.Equal("Seguro vencido.", decision.Reason);
            Assert.Equal("Estado de todas as peças conhecido", decision.CertaintyText);

            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.RenewInsurance, item.Kind);
            Assert.Equal(HangarActionPriority.BlocksFlight, item.Priority);
            Assert.Equal(3, item.Rank);
            Assert.Equal("Seguro vencido", item.Title);
            Assert.Equal("Sem seguro ativo, o voo não é autorizado.", item.Detail);
            Assert.Equal("Ativar seguro", item.ButtonLabel);
            Assert.Equal(410.0, item.Cost);
            Assert.Equal(item, decision.Main);
        }

        [Fact]
        public void AnualVencidaEPecasInternasIncertas_UmItemSo()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInterdicted = true,
                HoursUntilAnnual = 0.0,
                AnnualCost = 625.0,
                Parts =
                [
                    Part("Alternador", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Annual),
                    Part("Bateria", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Annual)
                ]
            });

            Assert.Equal(HangarVerdict.CannotFly, decision.Verdict);
            Assert.Equal("Inspeção anual vencida.", decision.Reason);

            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.AnnualInspection, item.Kind);
            Assert.Equal(HangarActionPriority.BlocksFlight, item.Priority);
            Assert.Equal(2, item.Rank);
            Assert.Equal("Inspeção anual vencida", item.Title);
            Assert.Equal("Impede o voo até a inspeção. A anual mostra o estado do avião inteiro.", item.Detail);
            Assert.Equal("Fazer inspeção anual", item.ButtonLabel);
            Assert.Equal(625.0, item.Cost);
            Assert.Equal(item, decision.Main);
        }

        [Fact]
        public void OleoVencido_NaoImpedeOVoo()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                HoursUntilOil = 0.0,
                OilCost = 180.0
            });

            Assert.Equal(HangarVerdict.CanFlyWithRemarks, decision.Verdict);
            Assert.Equal("Pode voar, com ressalvas", decision.Title);
            Assert.Equal("Com ressalvas", decision.ShortTitle);
            Assert.Equal("Troca de óleo vencida.", decision.Reason);

            var item = Assert.Single(decision.Items);
            Assert.Equal(HangarActionKind.OilChange, item.Kind);
            Assert.Equal(HangarActionPriority.Recommended, item.Priority);
            Assert.Equal(4, item.Rank);
            Assert.Equal("Troca de óleo vencida", item.Title);
            Assert.Equal("Não impede o voo.", item.Detail);
            Assert.Equal("Trocar o óleo", item.ButtonLabel);
            Assert.Equal(180.0, item.Cost);
            Assert.Equal(item, decision.Main);
        }

        [Fact]
        public void Ignicao_Turbina_NaoAparece()
        {
            var vencida = HangarDecisionPlanner.Build(BaseInput() with
            {
                EngineClass = EngineClass.Turboprop,
                HoursUntilIgnition = 0.0
            });

            Assert.Equal(HangarVerdict.CanFly, vencida.Verdict);
            Assert.Empty(vencida.Items);

            var perto = HangarDecisionPlanner.Build(BaseInput() with
            {
                EngineClass = EngineClass.Jet,
                HoursUntilIgnition = 5.0
            });

            Assert.Equal(HangarVerdict.CanFly, perto.Verdict);
            Assert.Empty(perto.Items);
        }

        [Fact]
        public void Ordem_BloqueioRecomendadoPodeEsperar()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsInterdicted = true,
                IsInsured = false,
                HoursUntilOil = 0.5,
                HoursUntilIgnition = 10.0,
                HoursUntilOverhaul = 0.0,
                Defects =
                [
                    new HangarDefectInput(Guid.NewGuid(), "Pane bloqueante", "Sem pressão hidráulica", null, IsGrounding: true, IsInspectionOnly: false, LinkedPartIds: [], Cost: 500),
                    new HangarDefectInput(Guid.NewGuid(), "Pane leve", "Luz piscando", null, IsGrounding: false, IsInspectionOnly: false, LinkedPartIds: [], Cost: 120)
                ],
                Parts =
                [
                    Part("Pneu bloqueante", PartDisplayState.Broken, blocksFlightWhenBroken: true),
                    Part("Lâmpada quebrada", PartDisplayState.Broken, blocksFlightWhenBroken: false),
                    Part("Bomba crítica", PartDisplayState.Red),
                    Part("Carenagem solta", PartDisplayState.Uncertain, revealedBy: HangarInspectionKind.Walkaround),
                    Part("Freio atenção", PartDisplayState.Yellow),
                    Part("Relé interno", PartDisplayState.Uncertain, isCritical: false, revealedBy: HangarInspectionKind.Annual)
                ]
            });

            Assert.Equal(HangarVerdict.CannotFly, decision.Verdict);
            Assert.Equal(
                [
                    (HangarActionPriority.BlocksFlight, 0, "Pane bloqueante"),
                    (HangarActionPriority.BlocksFlight, 1, "Pneu bloqueante"),
                    (HangarActionPriority.BlocksFlight, 2, "Inspeção anual vencida"),
                    (HangarActionPriority.BlocksFlight, 3, "Seguro vencido"),
                    (HangarActionPriority.Recommended, 0, "Lâmpada quebrada"),
                    (HangarActionPriority.Recommended, 1, "Bomba crítica"),
                    (HangarActionPriority.Recommended, 2, "Pane leve"),
                    (HangarActionPriority.Recommended, 3, "1 peça externa sem inspeção recente"),
                    (HangarActionPriority.Recommended, 4, "Retífica do motor vencida"),
                    (HangarActionPriority.Recommended, 5, "Freio atenção"),
                    (HangarActionPriority.CanWait, 1, "Revisão da ignição perto do prazo"),
                    (HangarActionPriority.CanWait, 1, "Troca de óleo perto do prazo")
                ],
                decision.Items.Select(i => (i.Priority, i.Rank, i.Title)).ToList());
        }

        [Fact]
        public void ModoClassico_SaudeBaixaViraReparo()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts = [],
                Components =
                [
                    new HangarComponentInput(ComponentKind.Engine, "Motor", 15.0, CanRepair: true, RepairCost: 1500.0),
                    new HangarComponentInput(ComponentKind.Tires, "Pneus", 30.0, CanRepair: true, RepairCost: 300.0),
                    new HangarComponentInput(ComponentKind.Brakes, "Freios", 45.0, CanRepair: true, RepairCost: 200.0)
                ]
            });

            Assert.Equal(HangarVerdict.CanFlyWithRemarks, decision.Verdict);
            Assert.Equal("Motor: estado crítico e mais 1 item recomendado.", decision.Reason);
            Assert.Equal(string.Empty, decision.CertaintyText);
            Assert.Equal(2, decision.Items.Count);

            var motor = decision.Items[0];
            Assert.Equal(HangarActionKind.RepairComponent, motor.Kind);
            Assert.Equal(HangarActionPriority.Recommended, motor.Priority);
            Assert.Equal(1, motor.Rank);
            Assert.Equal("Motor", motor.Title);
            Assert.Equal("Estado crítico: chance de pane a cada hora de voo. Não impede o voo.", motor.Detail);
            Assert.Equal("Reparar", motor.ButtonLabel);
            Assert.Equal(1500.0, motor.Cost);
            Assert.Equal(ComponentKind.Engine, motor.Component);

            var pneus = decision.Items[1];
            Assert.Equal(HangarActionKind.RepairComponent, pneus.Kind);
            Assert.Equal(HangarActionPriority.Recommended, pneus.Priority);
            Assert.Equal(5, pneus.Rank);
            Assert.Equal("Pneus", pneus.Title);
            Assert.Equal("Atenção: perto do limite. Não impede o voo.", pneus.Detail);
            Assert.Equal("Reparar", pneus.ButtonLabel);
            Assert.Equal(300.0, pneus.Cost);
            Assert.Equal(ComponentKind.Tires, pneus.Component);
        }

        [Fact]
        public void PerdaTotal_SemItens()
        {
            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                IsDestroyed = true,
                IsInterdicted = true,
                IsInsured = false,
                Defects =
                [
                    new HangarDefectInput(Guid.NewGuid(), "Pane", "Grave", null, true, false, [], 500)
                ],
                Parts =
                [
                    Part("Pneu", PartDisplayState.Broken, blocksFlightWhenBroken: true)
                ]
            });

            Assert.Equal(HangarVerdict.Destroyed, decision.Verdict);
            Assert.Equal("Perda total", decision.Title);
            Assert.Equal("Perda total", decision.ShortTitle);
            Assert.Equal("A aeronave foi destruída. Acione o seguro ou descarte-a.", decision.Reason);
            Assert.Equal("Estado de todas as peças conhecido", decision.CertaintyText);
            Assert.Null(decision.Main);
            Assert.Empty(decision.Items);
        }

        [Fact]
        public void NuncaRevelaSaudeOculta()
        {
            const string nomeOculta1 = "Rolamento secreto alfa";
            const string nomeOculta2 = "Bomba interna beta";
            const string nomeOculta3 = "Atuador gama";

            var decision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part(nomeOculta1, PartDisplayState.Uncertain, isCritical: true, revealedBy: HangarInspectionKind.Walkaround),
                    Part(nomeOculta2, PartDisplayState.Uncertain, isCritical: false, revealedBy: HangarInspectionKind.OilChange),
                    Part(nomeOculta3, PartDisplayState.Uncertain, isCritical: true, revealedBy: HangarInspectionKind.Annual)
                ]
            });

            Assert.Equal(2, decision.Items.Count); // walkaround e anual (que cobre o motor)
            foreach (var item in decision.Items)
            {
                Assert.DoesNotContain(nomeOculta1, item.Title);
                Assert.DoesNotContain(nomeOculta1, item.Detail);
                Assert.DoesNotContain(nomeOculta2, item.Title);
                Assert.DoesNotContain(nomeOculta2, item.Detail);
                Assert.DoesNotContain(nomeOculta3, item.Title);
                Assert.DoesNotContain(nomeOculta3, item.Detail);
                Assert.DoesNotContain("%", item.Title);
                Assert.DoesNotContain("%", item.Detail);
            }
        }

        [Fact]
        public void VereditoBateComODespacho()
        {
            var catalog = new PartCatalog(
            [
                new PartDefinition { Id = "tire_main", Name = "Pneu principal", BlocksFlightWhenBroken = true },
                new PartDefinition { Id = "cabin_light", Name = "Luz de cabine", BlocksFlightWhenBroken = false }
            ]);
            var healthyComponents = new[]
            {
                new AircraftComponent { Kind = ComponentKind.Engine, Health = 80 },
                new AircraftComponent { Kind = ComponentKind.Airframe, Health = 90 }
            };

            var casos = new[]
            {
                (Interdicted: false, Part: (AircraftPart?)null),
                (Interdicted: true, Part: (AircraftPart?)null),
                (Interdicted: false, Part: new AircraftPart { Id = Guid.NewGuid(), PartId = "tire_main", IsBroken = true }),
                (Interdicted: false, Part: new AircraftPart { Id = Guid.NewGuid(), PartId = "cabin_light", IsBroken = true })
            };

            foreach (var (interdicted, part) in casos)
            {
                var aircraft = new PilotAircraft
                {
                    Id = Guid.NewGuid(),
                    Prefix = "PR-TST",
                    IsInterdicted = interdicted,
                    InterdictionReason = interdicted ? "Anual vencida" : string.Empty
                };

                var entityParts = part != null ? new[] { part } : Array.Empty<AircraftPart>();
                var dispatchBlock = FlightDispatchCheck.Evaluate(aircraft, healthyComponents, entityParts, catalog);

                var decisionParts = part != null
                    ? new[]
                    {
                        Part(
                            catalog.Get(part.PartId)!.Name,
                            PartDisplayState.Broken,
                            blocksFlightWhenBroken: catalog.Get(part.PartId)!.BlocksFlightWhenBroken,
                            id: part.Id)
                    }
                    : Array.Empty<HangarPartInput>();

                var decision = HangarDecisionPlanner.Build(BaseInput() with
                {
                    IsInterdicted = interdicted,
                    IsInsured = true,
                    Parts = decisionParts
                });

                Assert.Equal(dispatchBlock != null, decision.Verdict == HangarVerdict.CannotFly);
            }
        }

        [Fact]
        public void LifeNote_EPaneDeInspecao_EOleoComPecaIncerta()
        {
            var lifeDecision = HangarDecisionPlanner.Build(BaseInput() with
            {
                Parts =
                [
                    Part("Pneu", PartDisplayState.Yellow, lifeNote: "125 pousos · passou da vida recomendada (60)")
                ]
            });
            Assert.Equal("Atenção: perto do limite. Não impede o voo. 125 pousos · passou da vida recomendada (60).", lifeDecision.Items[0].Detail);

            var inspDefect = HangarDecisionPlanner.Build(BaseInput() with
            {
                Defects =
                [
                    new HangarDefectInput(Guid.NewGuid(), "Pouso duro", "Verificar trem", null, IsGrounding: false, IsInspectionOnly: true, LinkedPartIds: [], Cost: 250.0)
                ]
            });
            Assert.Equal("Inspecionar", inspDefect.Items[0].ButtonLabel);
            Assert.Equal("Verificar trem. Não impede o voo.", inspDefect.Items[0].Detail);

            var mergedOil = HangarDecisionPlanner.Build(BaseInput() with
            {
                HoursUntilOil = 0.0,
                Parts =
                [
                    Part("Bomba de óleo", PartDisplayState.Uncertain, isCritical: false, revealedBy: HangarInspectionKind.OilChange)
                ]
            });
            var oilItem = Assert.Single(mergedOil.Items);
            Assert.Equal(HangarActionKind.OilChange, oilItem.Kind);
            Assert.Equal(HangarActionPriority.Recommended, oilItem.Priority);
            Assert.Equal("Troca de óleo vencida", oilItem.Title);
            Assert.Equal("Não impede o voo. A troca de óleo mostra o estado do motor e do óleo.", oilItem.Detail);
        }
    }
}
