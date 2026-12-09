using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class DefectTextTests
    {
        [Fact]
        public void DefectText_Friendly_MotorEmVoo()
        {
            var defect = new AircraftDefect
            {
                Code = DefectCatalog.EngineFailure,
                FlightPhase = "VOANDO (PLANANDO / MOTOR CORTADO)"
            };

            var text = DefectText.Friendly(defect);
            Assert.Equal("O motor parou de funcionar em voo.", text);
        }

        [Theory]
        [InlineData("POUSO (733 FPM)", " no pouso.")]
        [InlineData("POUSO BOUNCE (200 FPM)", " no pouso.")]
        [InlineData("SOLO (FORA DE VOO)", " em solo.")]
        [InlineData("PREPARAÇÃO", " em solo.")]
        [InlineData("TÁXI / PÁTIO", " em solo.")]
        [InlineData("FINALIZANDO (5s)", " em solo.")]
        [InlineData("CANCELANDO (5s)", " em solo.")]
        [InlineData("VOO CANCELADO EM SOLO", " em solo.")]
        [InlineData("ACIDENTE", " no acidente.")]
        [InlineData("", ".")]
        [InlineData("   ", ".")]
        [InlineData(null, ".")]
        [InlineData("OUTRA_FASE", ".")]
        public void DefectText_Friendly_CenariosDeFase(string? phase, string expectedSuffix)
        {
            var defect = new AircraftDefect
            {
                Code = DefectCatalog.EngineFailure,
                FlightPhase = phase ?? string.Empty
            };

            var text = DefectText.Friendly(defect);
            Assert.Equal($"O motor parou de funcionar{expectedSuffix}", text);
        }

        [Fact]
        public void DefectText_Friendly_Inspecao()
        {
            var known = new AircraftDefect
            {
                Code = "HARD_LANDING_INSPECTION",
                FlightPhase = "POUSO"
            };

            Assert.Equal("O toque na pista foi forte demais.", DefectText.Friendly(known));

            var unknown = new AircraftDefect
            {
                Code = "CUSTOM_UNKNOWN_INSPECTION",
                FlightPhase = "POUSO"
            };

            Assert.Equal("Inspeção pendente após uma ocorrência no pouso.", DefectText.Friendly(unknown));
        }

        [Fact]
        public void DefectText_Friendly_CodigoDesconhecido()
        {
            var defect = new AircraftDefect
            {
                Code = "UNKNOWN_CODE",
                FlightPhase = "VOANDO"
            };

            var text = DefectText.Friendly(defect);
            Assert.Equal("Defeito registrado em voo.", text);
        }

        [Fact]
        public void DefectText_Friendly_TodosOsCodigos()
        {
            var fields = typeof(DefectCatalog)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string));

            int count = 0;
            foreach (var field in fields)
            {
                string code = (string)field.GetValue(null)!;
                var defect = new AircraftDefect
                {
                    Code = code,
                    FlightPhase = "VOANDO"
                };

                var text = DefectText.Friendly(defect);
                Assert.DoesNotContain("Defeito registrado", text);
                Assert.EndsWith(" em voo.", text);
                count++;
            }

            Assert.True(count >= 25, $"Esperava ao menos 25 códigos no catálogo, encontrou {count}");
        }

        [Fact]
        public void DefectText_Technical_OmiteVazios()
        {
            var fullDefect = new AircraftDefect
            {
                Code = DefectCatalog.EngineDamage,
                Origin = DefectOrigin.Native,
                FlightPhase = "VOANDO",
                Cause = "[Desgaste] Desgaste excessivo no motor",
                Description = "Dano interno de motor acumulado no simulador."
            };

            var fullText = DefectText.Technical(fullDefect);
            Assert.Equal("Origem: Simulador\nFase: Em voo\nCausa: Desgaste excessivo no motor\nDano interno de motor acumulado no simulador.", fullText);

            var nativeWearDefect = new AircraftDefect
            {
                Code = DefectCatalog.EngineFailure,
                Origin = DefectOrigin.Native,
                FlightPhase = "OUTRA_FASE",
                Cause = NativeWearFailureMap.CauseFor(39, "PISTON ENGINE"),
                Description = "O desgaste do próprio simulador (wear and tear) quebrou esta peça."
            };

            var nativeWearText = DefectText.Technical(nativeWearDefect);
            Assert.Equal("Origem: Simulador\nO desgaste do próprio simulador quebrou esta peça.", nativeWearText);

            var partialDefect = new AircraftDefect
            {
                Origin = DefectOrigin.Addon,
                FlightPhase = "",
                Cause = "   ",
                Description = "Pane injetada"
            };

            var partialText = DefectText.Technical(partialDefect);
            Assert.Equal("Origem: Add-on\nPane injetada", partialText);

            var emptyDefect = new AircraftDefect
            {
                Origin = DefectOrigin.Addon,
                FlightPhase = "",
                Cause = "WEAR",
                Description = ""
            };

            var emptyText = DefectText.Technical(emptyDefect);
            Assert.Equal("Origem: Add-on", emptyText);
        }

        [Fact]
        public void DefectText_CleanTitle_CorrigeRegistrosAntigos()
        {
            Assert.Equal("Inspeção do trem de pouso e dos pneus",
                DefectText.CleanTitle("Inspeção: Inspeção pós-pouso duro", "HARD_LANDING_INSPECTION"));
            Assert.Equal("Inspeção de freios, rodas e pneus",
                DefectText.CleanTitle("Inspeção: HIGH_ENERGY_BRAKING_INSPECTION", "HIGH_ENERGY_BRAKING_INSPECTION"));
            Assert.Equal("Inspeção do trem de pouso e dos pneus",
                DefectText.CleanTitle("Inspeção: HARD_LANDING_INSPECTION", "HARD_LANDING_INSPECTION"));
            Assert.Equal("Motor #1 inoperante",
                DefectText.CleanTitle("Motor #1 inoperante", DefectCatalog.EngineFailure));
            Assert.Equal("Inspeção pendente após uma ocorrência",
                DefectText.CleanTitle("Inspeção: UNKNOWN_INSPECTION", "UNKNOWN_INSPECTION"));

            var legacyBraking = new AircraftDefect
            {
                Code = "HIGH_ENERGY_BRAKING_INSPECTION",
                Title = "Inspeção: HIGH_ENERGY_BRAKING_INSPECTION"
            };
            Assert.Equal("Inspeção de freios, rodas e pneus", legacyBraking.Title);

            var duplicatedPrefix = new AircraftDefect
            {
                Code = "FLAP_OVERSPEED_INSPECTION",
                Title = "Inspeção: Inspeção de flaps por excesso de velocidade"
            };
            Assert.Equal("Inspeção dos flaps por excesso de velocidade", duplicatedPrefix.Title);
        }

        [Fact]
        public void DefectText_SoInspecao_ClassificaBotao()
        {
            var brokenFlap = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "airframe.flaps",
                IsBroken = true
            };

            var onlyInspection = new AircraftDefect
            {
                Code = "HARD_LANDING_INSPECTION",
                Cause = "Excedência no pouso",
                RepairCost = 400
            };

            var inspectionWithBrokenPart = new AircraftDefect
            {
                Code = "FLAP_OVERSPEED_INSPECTION",
                Cause = NativeWearFailureMap.CauseFor(5, "Flaps"),
                RepairCost = 400
            };

            var standardDefect = new AircraftDefect
            {
                Code = DefectCatalog.EngineFailure,
                Cause = "Falha interna",
                RepairCost = 8000
            };

            var parts = new[] { brokenFlap };

            Assert.True(DefectText.IsInspectionOnly(onlyInspection, parts));
            Assert.Equal("Inspecionar", DefectText.ActionButtonLabel(onlyInspection, parts));

            Assert.False(DefectText.IsInspectionOnly(inspectionWithBrokenPart, parts));
            Assert.Equal("Reparar", DefectText.ActionButtonLabel(inspectionWithBrokenPart, parts));

            Assert.False(DefectText.IsInspectionOnly(standardDefect, parts));
            Assert.Equal("Reparar", DefectText.ActionButtonLabel(standardDefect, parts));

            Assert.True(DefectText.AllInspectionOnly(new[] { onlyInspection }, parts));
            Assert.Equal("Fazer todas as inspeções", DefectText.ServiceAllLabel(new[] { onlyInspection }, parts, hasExtraParts: false));

            Assert.False(DefectText.AllInspectionOnly(new[] { standardDefect, inspectionWithBrokenPart }, parts));
            Assert.Equal("Reparar todas as panes", DefectText.ServiceAllLabel(new[] { standardDefect, inspectionWithBrokenPart }, parts, hasExtraParts: false));

            Assert.False(DefectText.AllInspectionOnly(new[] { onlyInspection, standardDefect }, parts));
            Assert.Equal("Reparar panes e inspecionar", DefectText.ServiceAllLabel(new[] { onlyInspection, standardDefect }, parts, hasExtraParts: false));

            Assert.Equal("Resolver tudo", DefectText.ServiceAllLabel(new[] { onlyInspection }, parts, hasExtraParts: true));
            Assert.Equal("Resolver tudo", DefectText.ServiceAllLabel(new[] { standardDefect }, parts, hasExtraParts: true));
            Assert.Equal("Resolver tudo", DefectText.ServiceAllLabel(new[] { onlyInspection, standardDefect }, parts, hasExtraParts: true));
            Assert.Equal("Trocar peças desgastadas", DefectText.ServiceAllLabel(Array.Empty<AircraftDefect>(), parts, hasExtraParts: true, isPartsDriven: true));
            Assert.Equal("Reparar componentes", DefectText.ServiceAllLabel(Array.Empty<AircraftDefect>(), parts, hasExtraParts: true, isPartsDriven: false));
            Assert.Equal("Nada a reparar", DefectText.ServiceAllLabel(Array.Empty<AircraftDefect>(), parts, hasExtraParts: false));
        }

        [Theory]
        [InlineData(false, true, false, true, "Fazer todas as inspeções")]
        [InlineData(true, false, false, true, "Reparar todas as panes")]
        [InlineData(true, true, false, true, "Reparar panes e inspecionar")]
        [InlineData(false, true, true, true, "Resolver tudo")]
        [InlineData(true, false, true, true, "Resolver tudo")]
        [InlineData(true, true, true, true, "Resolver tudo")]
        [InlineData(false, true, true, false, "Resolver tudo")]
        [InlineData(true, false, true, false, "Resolver tudo")]
        [InlineData(true, true, true, false, "Resolver tudo")]
        [InlineData(false, false, true, true, "Trocar peças desgastadas")]
        [InlineData(false, false, true, false, "Reparar componentes")]
        [InlineData(false, false, false, true, "Nada a reparar")]
        [InlineData(false, false, false, false, "Nada a reparar")]
        public void DefectText_ServiceAllLabel_TodasAsCombinacoes(
            bool hasFaults, bool hasInspections, bool hasExtraParts, bool isPartsDriven, string expected)
        {
            Assert.Equal(expected, DefectText.ServiceAllLabel(hasFaults, hasInspections, hasExtraParts, isPartsDriven));
        }

        [Fact]
        public void DefectText_DefectsPanelTitle_TresCasos()
        {
            Assert.Equal("INSPEÇÕES PENDENTES", DefectText.DefectsPanelTitle(hasFaults: false, hasInspections: true));
            Assert.Equal("PANES EM ABERTO", DefectText.DefectsPanelTitle(hasFaults: true, hasInspections: false));
            Assert.Equal("PANES E INSPEÇÕES", DefectText.DefectsPanelTitle(hasFaults: true, hasInspections: true));

            var brokenFlap = new AircraftPart
            {
                Id = Guid.NewGuid(),
                PartId = "airframe.flaps",
                IsBroken = true
            };
            var onlyInspection = new AircraftDefect { Code = "HARD_LANDING_INSPECTION" };
            var inspectionWithBrokenPart = new AircraftDefect
            {
                Code = "FLAP_OVERSPEED_INSPECTION",
                Cause = NativeWearFailureMap.CauseFor(5, "Flaps")
            };
            var standardDefect = new AircraftDefect { Code = DefectCatalog.EngineFailure };
            var parts = new[] { brokenFlap };

            Assert.Equal("INSPEÇÕES PENDENTES", DefectText.DefectsPanelTitle(new[] { onlyInspection }, parts));
            Assert.Equal("PANES EM ABERTO", DefectText.DefectsPanelTitle(new[] { standardDefect }, parts));
            Assert.Equal("PANES EM ABERTO", DefectText.DefectsPanelTitle(new[] { inspectionWithBrokenPart }, parts));
            Assert.Equal("PANES E INSPEÇÕES", DefectText.DefectsPanelTitle(new[] { onlyInspection, standardDefect }, parts));
        }

        [Fact]
        public void InspectionTexts_CobreTodosOsCodigosDasRegras()
        {
            var catalog = WearRuleCatalog.LoadDefault();
            var codes = catalog.Rules
                .SelectMany(r => r.Bands.Select(b => b.Inspection).Concat(new[] { r.Inspection }))
                .Where(i => i != null)
                .Select(i => i!.DefectCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            Assert.NotEmpty(codes);
            foreach (var code in codes)
            {
                Assert.True(InspectionTexts.TryGet(code, out var text), $"Código de inspeção sem texto em InspectionTexts: {code}");
                Assert.False(string.IsNullOrWhiteSpace(text.Title));
                Assert.False(string.IsNullOrWhiteSpace(text.Event));
            }

            Assert.True(InspectionTexts.TryGet("COLLISION_INSPECTION", out var collisionText));
            Assert.Equal("Inspeção da frente do avião após colisão", collisionText.Title);
            Assert.Equal("O avião bateu em um obstáculo", collisionText.Event);
        }

        [Fact]
        public void Textos_SemIdInterno()
        {
            var catalog = WearRuleCatalog.LoadDefault();
            var forbiddenInspectionWords = new[]
            {
                "mandatória", "mandante", "SB ", "FAR", "ITT", "TIT", "EGT", "CHT",
                "Vfe", "Vle", "Vlo", "N1", "flat spot", "tailstrike", "crab"
            };

            void AssertCleanText(string text, bool isInspection)
            {
                Assert.DoesNotContain("_", text);
                Assert.DoesNotContain("INSPECTION", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("WEAR AND TEAR", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(DefectText.DefaultInspectionTitle, text, StringComparison.OrdinalIgnoreCase);

                if (isInspection)
                {
                    foreach (var term in forbiddenInspectionWords)
                    {
                        if (Regex.IsMatch(term, @"^[A-Za-z0-9]+$"))
                        {
                            Assert.False(
                                Regex.IsMatch(text, $@"\b{Regex.Escape(term)}\b"),
                                $"Termo proibido '{term}' encontrado em: {text}");
                        }
                        else
                        {
                            Assert.DoesNotContain(term, text, StringComparison.OrdinalIgnoreCase);
                        }
                    }
                }
            }

            var inspections = catalog.Rules
                .SelectMany(r => r.Bands.Select(b => b.Inspection).Concat(new[] { r.Inspection })
                    .Where(i => i != null)
                    .Select(i => (RuleId: r.Id, Inspection: i!)))
                .GroupBy(x => x.Inspection.DefectCode, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First());

            foreach (var (ruleId, insp) in inspections)
            {
                var defect = new AircraftDefect
                {
                    Code = insp.DefectCode,
                    Origin = DefectOrigin.Addon,
                    Title = $"Inspeção: {insp.DefectCode}",
                    Description = insp.Description,
                    Cause = $"[Inspeção] {ruleId}",
                    FlightPhase = "VOANDO"
                };

                AssertCleanText(defect.Title, isInspection: true);
                AssertCleanText(DefectText.Friendly(defect), isInspection: true);
                AssertCleanText(DefectText.Technical(defect), isInspection: true);
            }

            var defectCodes = typeof(DefectCatalog)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string))
                .Select(f => (string)f.GetValue(null)!)
                .ToList();

            var nativeCauses = new[]
            {
                NativeWearFailureMap.CauseFor(39, "PISTON ENGINE"),
                "ENG FAILED:1 passou de 0 para 1 (falha do simulador)",
                "ENG ON FIRE:1 ativo",
                "GENERAL ENG DAMAGE PERCENT passou do limite de dano",
                "FLAP DAMAGE BY SPEED (flaps estendidos acima da velocidade)",
                "GEAR DAMAGE BY SPEED (trem estendido acima da velocidade)",
                "BRAKE WEIGHT REMAINING abaixo do limite de serviço",
                "SUCTION PRESSURE 1.5 inHg com motor funcionando"
            };

            foreach (var code in defectCodes)
            {
                foreach (var cause in nativeCauses)
                {
                    var defect = new AircraftDefect
                    {
                        Code = code,
                        Origin = DefectOrigin.Native,
                        Title = DefectCatalog.Get(code).Title,
                        Description = "O desgaste do próprio simulador (wear and tear) quebrou esta peça.",
                        Cause = cause,
                        FlightPhase = "VOANDO"
                    };

                    AssertCleanText(defect.Title, isInspection: false);
                    AssertCleanText(DefectText.Friendly(defect), isInspection: false);
                    AssertCleanText(DefectText.Technical(defect), isInspection: false);
                }
            }
        }

        [Theory]
        [InlineData("TAILSTRIKE_INSPECTION")]
        [InlineData("WINGTIP_STRIKE_INSPECTION")]
        [InlineData("CROSSWIND_LANDING_LOAD_INSPECTION")]
        [InlineData("HARD_LANDING_INSPECTION")]
        public void Friendly_ToqueSalvoComoVoando_NaoDizEmVoo(string code)
        {
            foreach (var phase in new[] { "VOANDO", "VOANDO (PLANANDO / MOTOR CORTADO)" })
            {
                var defect = new AircraftDefect
                {
                    Code = code,
                    Origin = DefectOrigin.Addon,
                    FlightPhase = phase,
                    Cause = "[Inspeção] touchdown_rule"
                };

                var friendly = DefectText.Friendly(defect);
                var technical = DefectText.Technical(defect);

                Assert.DoesNotContain("em voo", friendly, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Fase: No pouso", technical);
                Assert.DoesNotContain("Fase: Em voo", technical);
            }
        }

        [Fact]
        public void Tailstrike_NaoSeAplicaABequilha()
        {
            var partCatalog = PartCatalog.LoadDefault();
            var wearCatalog = WearRuleCatalog.LoadDefault();
            var engine = new PartWearEngine(partCatalog, wearCatalog);

            static List<AircraftPart> CreateTailParts() => new()
            {
                new AircraftPart { Id = Guid.NewGuid(), PartId = "empennage.stabilizers", Health = 100.0 },
                new AircraftPart { Id = Guid.NewGuid(), PartId = "fuselage.longerons_stringers", Health = 100.0 },
                new AircraftPart { Id = Guid.NewGuid(), PartId = "fuselage.skin_fairings", Health = 100.0 }
            };

            var tailwheelParts = CreateTailParts();
            var tailwheelFeatures = new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.FixedGear, AircraftFeatures.Tailwheel };
            var tailwheelResult = engine.ApplyEvent(tailwheelParts, WearRuleMetrics.TouchdownPitchDegrees, 10.0, tailwheelFeatures);

            Assert.Empty(tailwheelResult.Inspections);
            Assert.Equal(0.0, tailwheelResult.TotalDamageApplied);

            var tricycleParts = CreateTailParts();
            var tricycleFeatures = new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.FixedGear, AircraftFeatures.NoseWheelSteering };
            var tricycleResult = engine.ApplyEvent(tricycleParts, WearRuleMetrics.TouchdownPitchDegrees, 14.5, tricycleFeatures);

            Assert.Contains(tricycleResult.Inspections, i => i.DefectCode == "TAILSTRIKE_INSPECTION");
            Assert.True(tricycleResult.TotalDamageApplied > 0.0);
        }

        [Fact]
        public void Tailstrike_MonomotorLeveNaoMarcaFlareNormal()
        {
            // Voo de 05/12 (C172 PR-DJJ): pouso de 18 fpm com 10,3° de nariz gerou inspeção de cauda.
            var engine = new PartWearEngine(PartCatalog.LoadDefault(), WearRuleCatalog.LoadDefault());
            static List<AircraftPart> Parts() => new()
            {
                new AircraftPart { Id = Guid.NewGuid(), PartId = "empennage.stabilizers", Health = 100.0 },
                new AircraftPart { Id = Guid.NewGuid(), PartId = "fuselage.longerons_stringers", Health = 100.0 },
                new AircraftPart { Id = Guid.NewGuid(), PartId = "fuselage.skin_fairings", Health = 100.0 }
            };

            var c172 = new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.FixedGear, AircraftFeatures.NoseWheelSteering };
            var leve = engine.ApplyEvent(Parts(), WearRuleMetrics.TouchdownPitchDegrees, 10.3, c172);
            Assert.Empty(leve.Inspections);
            Assert.Equal(0.0, leve.TotalDamageApplied);

            // Turbina mantém o limite de avião de linha (9,5°).
            var jato = new[] { AircraftFeatures.Jet, AircraftFeatures.MultiEngine, AircraftFeatures.RetractableGear, AircraftFeatures.NoseWheelSteering };
            var pesado = engine.ApplyEvent(Parts(), WearRuleMetrics.TouchdownPitchDegrees, 10.3, jato);
            Assert.Contains(pesado.Inspections, i => i.DefectCode == "TAILSTRIKE_INSPECTION");
        }
        [Theory]
        // Voo de 07/12 (C152, asa alta): 2º toque com 8,2° gerou inspeção de ponta de asa (B-8).
        [InlineData(8.2, true, "piston", false)]
        [InlineData(17.0, true, "piston", false)]
        [InlineData(19.0, true, "piston", true)]
        // Pistão de asa baixa (PA-28): ponta a ~0,9 m, toca por volta de 13°.
        [InlineData(8.2, false, "piston", false)]
        [InlineData(12.0, false, "piston", true)]
        // Turboélice de asa baixa (TBM, PC-12, King Air): ponta toca por volta de 12–13,5° (B-9).
        [InlineData(8.2, false, "turboprop", false)]
        [InlineData(12.0, false, "turboprop", true)]
        // Turboélice de asa alta (C208, ATR, DHC-6, A400M): ponta toca por volta de 15–21° (B-9).
        [InlineData(12.0, true, "turboprop", false)]
        [InlineData(15.0, true, "turboprop", true)]
        // Jato mantém o limite genérico (7°).
        [InlineData(8.2, false, "jet", true)]
        public void PontaDeAsa_LimitePorGeometria(double bankDeg, bool highWing, string engineKind, bool expectInspection)
        {
            var engine = new PartWearEngine(PartCatalog.LoadDefault(), WearRuleCatalog.LoadDefault());
            var parts = new List<AircraftPart>
            {
                new AircraftPart { Id = Guid.NewGuid(), PartId = "wing.tips_winglets", Health = 100.0 },
                new AircraftPart { Id = Guid.NewGuid(), PartId = "wing.ailerons", Health = 100.0 }
            };
            var features = new List<string>
            {
                engineKind switch
                {
                    "jet" => AircraftFeatures.Jet,
                    "turboprop" => AircraftFeatures.Turboprop,
                    _ => AircraftFeatures.Piston
                },
                AircraftFeatures.SingleEngine, AircraftFeatures.FixedGear, AircraftFeatures.NoseWheelSteering
            };
            if (highWing) features.Add(AircraftFeatures.HighWing);

            var result = engine.ApplyEvent(parts, WearRuleMetrics.TouchdownBankDegrees, bankDeg, features);

            Assert.Equal(expectInspection, result.Inspections.Any(i => i.DefectCode == "WINGTIP_STRIKE_INSPECTION"));
            Assert.Equal(expectInspection, result.TotalDamageApplied > 0.0);
        }
    }
}
