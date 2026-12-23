using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarZonesTests
    {
        private static string DataDir => Path.Combine(AppContext.BaseDirectory, "Data");

        private static HangarZones LoadZonesFromOutput()
        {
            string jsonPath = Path.Combine(DataDir, "hangar_zones.json");
            Assert.True(File.Exists(jsonPath), $"Arquivo ausente na saída de teste: {jsonPath}");
            var zones = HangarZones.Load(DataDir);
            Assert.NotEmpty(zones.All);
            return zones;
        }

        [Fact]
        public void HangarZones_TodaPecaDoCatalogo_TemZona()
        {
            var zones = LoadZonesFromOutput();
            var categories = HangarCategories.Load(DataDir);
            var catalog = PartCatalog.LoadDefault();

            Assert.Equal(6, zones.All.Count);
            Assert.NotEmpty(catalog.Parts);

            foreach (var part in catalog.Parts)
            {
                var cat = categories.Resolve(part);
                Assert.NotNull(cat);

                var exact = zones.TryResolveExact(part.Id, part.Group, cat!.Id);
                Assert.True(exact != null,
                    $"Peça '{part.Id}' (grupo '{part.Group}', categoria '{cat.Id}') caiu no fallback sem regra explícita.");
                Assert.NotNull(zones.GetById(exact!.Id));
            }
        }

        [Fact]
        public void HangarZones_Precedencia_PartIdVenceGrupoQueVenceCategoria()
        {
            var zPart = new HangarZone("zpart", "Por Peça", "core", new HangarZoneSlot(0, 0, 50),
                Array.Empty<string>(), Array.Empty<string>(), new[] { "alvo.peca" });
            var zGroup = new HangarZone("zgroup", "Por Grupo", "core", new HangarZoneSlot(60, 0, 50),
                Array.Empty<string>(), new[] { "GrupoAlvo" }, Array.Empty<string>());
            var zCat = new HangarZone("zcat", "Por Categoria", "core", new HangarZoneSlot(120, 0, 50),
                new[] { "cat_alvo" }, Array.Empty<string>(), Array.Empty<string>());
            var zFus = new HangarZone("fuselagem", "Fuselagem", "fuselage", new HangarZoneSlot(180, 0, 50),
                Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            var zones = new HangarZones(new[] { zPart, zGroup, zCat, zFus });

            Assert.Equal("zpart", zones.Resolve("alvo.peca", "GrupoAlvo", "cat_alvo")?.Id);
            Assert.Equal("zgroup", zones.Resolve("outra.peca", "GrupoAlvo", "cat_alvo")?.Id);
            Assert.Equal("zcat", zones.Resolve("outra.peca", "OutroGrupo", "cat_alvo")?.Id);
            Assert.Null(zones.TryResolveExact("outra.peca", "OutroGrupo", "outra_cat"));
            Assert.Equal("fuselagem", zones.Resolve("outra.peca", "OutroGrupo", "outra_cat")?.Id);
        }

        [Theory]
        [InlineData("wing.ailerons", "asas")]
        [InlineData("airframe.flaps", "asas")]
        [InlineData("empennage.stabilizers", "cauda")]
        [InlineData("hydraulic.pump", "fuselagem")]
        [InlineData("engine.carburetor", "motor")]
        [InlineData("fuselage.antennas", "fuselagem")]
        [InlineData("gear.wheels_bearings", "trem")]
        [InlineData("lights.nav", "fuselagem")]
        [InlineData("emergency.windshield_wipers", "fuselagem")]
        [InlineData("cabin.galley", "cabine")]
        public void HangarZones_CasosReais(string partId, string expectedZoneId)
        {
            var zones = LoadZonesFromOutput();
            var categories = HangarCategories.Load(DataDir);
            var catalog = PartCatalog.LoadDefault();

            var def = catalog.Get(partId);
            Assert.NotNull(def);

            var cat = categories.Resolve(def!);
            Assert.NotNull(cat);

            var resolved = zones.TryResolveExact(def.Id, def.Group, cat!.Id);
            Assert.NotNull(resolved);
            Assert.Equal(expectedZoneId, resolved!.Id);
        }

        [Fact]
        public void HangarZones_SlotsDentroDoCanvasESemSobreposicao()
        {
            var zones = LoadZonesFromOutput();
            const double slotHeight = HangarZones.SlotHeight;
            Assert.Equal(28.0, slotHeight);

            foreach (var z in zones.All)
            {
                Assert.True(z.Slot.Width > 0, $"Slot '{z.Id}' com largura inválida.");
                Assert.InRange(z.Slot.X, 0.0, 360.0 - z.Slot.Width);
                Assert.InRange(z.Slot.Y, 0.0, 192.0 - slotHeight);
                Assert.True(z.Slot.Y + slotHeight <= 300.0);
            }

            for (int i = 0; i < zones.All.Count; i++)
            {
                var a = zones.All[i].Slot;
                for (int j = i + 1; j < zones.All.Count; j++)
                {
                    var b = zones.All[j].Slot;
                    bool separated = a.X + a.Width <= b.X
                        || b.X + b.Width <= a.X
                        || a.Y + slotHeight <= b.Y
                        || b.Y + slotHeight <= a.Y;
                    Assert.True(separated,
                        $"Slots '{zones.All[i].Id}' e '{zones.All[j].Id}' se sobrepõem.");
                }
            }
        }

        [Fact]
        public void HangarZones_AncorasExistemEmTodasAsSilhuetas()
        {
            var zones = LoadZonesFromOutput();
            var blueprints = HangarBlueprints.Load(DataDir);
            Assert.NotEmpty(blueprints.All);

            foreach (var bp in blueprints.All)
            {
                foreach (var z in zones.All)
                {
                    var anchor = bp.TryGetAnchor(z.AnchorCategory);
                    Assert.True(anchor != null,
                        $"Blueprint '{bp.Id}' sem âncora '{z.AnchorCategory}' para zona '{z.Id}'.");
                    Assert.InRange(anchor!.X, 0.0, blueprints.Canvas.Width);
                    Assert.InRange(anchor.Y, 0.0, blueprints.Canvas.Height);
                }
            }
        }

        [Fact]
        public void HangarZones_TremNaVistaLateralEMotorNaFrontal_EmTodasAsSilhuetas()
        {
            var zones = LoadZonesFromOutput();
            var blueprints = HangarBlueprints.Load(DataDir);
            var trem = zones.GetById("trem")!;
            var motor = zones.GetById("motor")!;

            foreach (var bp in blueprints.All)
            {
                var gear = Assert.Single(bp.GetAnchorsOrCenter(trem.AnchorCategory));
                Assert.InRange(gear.X, 14.0, 190.0);
                Assert.InRange(gear.Y, 270.0, 288.0);

                foreach (var engine in bp.GetAnchorsOrCenter(motor.AnchorCategory))
                {
                    Assert.InRange(engine.X, 202.0, 354.0);
                    Assert.InRange(engine.Y, 220.0, 288.0);
                }
            }
        }

        [Theory]
        [InlineData("mono_asa_alta", 1)]
        [InlineData("bimotor", 2)]
        [InlineData("jato_executivo", 2)]
        [InlineData("jato_corredor_unico", 2)]
        [InlineData("jumbo", 4)]
        [InlineData("cargueiro_militar", 4)]
        public void HangarZones_MotorTemUmaAncoraPorMotorNaFrontal(string blueprintId, int expected)
        {
            var bp = HangarBlueprints.Load(DataDir).GetById(blueprintId)!;
            var points = bp.GetAnchorsOrCenter("engine_front");

            Assert.Equal(expected, points.Count);
            Assert.Equal(expected, points.Distinct().Count());
        }

        [Fact]
        public void GetAnchorsOrCenter_SemAncora_DevolveSoOCentro()
        {
            var pt = Assert.Single(AircraftBlueprint.Empty.GetAnchorsOrCenter("engine_front"));
            Assert.Equal(180.0, pt.X);
            Assert.Equal(150.0, pt.Y);
        }

        [Fact]
        public void HangarZones_ArquivoAusenteOuInvalido_ListaVazia()
        {
            string missingDir = Path.Combine(Path.GetTempPath(), $"fc-zones-missing-{Guid.NewGuid():N}");
            var missing = HangarZones.Load(missingDir);
            Assert.Empty(missing.All);
            Assert.Null(missing.Resolve("engine.cylinders", "Motor", "core"));

            Assert.Empty(HangarZones.LoadFromJson(string.Empty).All);
            Assert.Empty(HangarZones.LoadFromJson("{ inválido !!!").All);
            Assert.Empty(HangarZones.LoadFromJson("""{"zones":[]}""").All);
        }

        [Fact]
        public void HangarZones_ModoClassico_TodoComponentKindTemZona()
        {
            var zones = LoadZonesFromOutput();
            foreach (var kind in Enum.GetValues<ComponentKind>())
            {
                string catId = HangarBlueprints.ClassicCategoryId(kind);
                var zone = zones.TryResolveExact(null, null, catId);
                Assert.True(zone != null, $"ComponentKind.{kind} (categoria '{catId}') não mapeou para nenhuma zona.");
            }
        }

        [Theory]
        [InlineData(new[] { PartDisplayState.Broken, PartDisplayState.Green }, PartDisplayState.Broken, "1")]
        [InlineData(new[] { PartDisplayState.Red, PartDisplayState.Yellow, PartDisplayState.Uncertain }, PartDisplayState.Red, "2")]
        [InlineData(new[] { PartDisplayState.Yellow, PartDisplayState.Worn }, PartDisplayState.Yellow, "1")]
        [InlineData(new[] { PartDisplayState.Uncertain, PartDisplayState.Worn, PartDisplayState.Green }, PartDisplayState.Uncertain, "?")]
        [InlineData(new[] { PartDisplayState.Worn, PartDisplayState.Green }, PartDisplayState.Worn, "✓")]
        [InlineData(new[] { PartDisplayState.Green }, PartDisplayState.Green, "✓")]
        [InlineData(new PartDisplayState[0], PartDisplayState.Uncertain, "")]
        public void HangarZoneSummary_Badge(PartDisplayState[] states, PartDisplayState expectedWorst, string expectedBadge)
        {
            var infos = states.Select(s => new PartDisplayInfo(s, PartKnownBand.Unknown, null));
            var summary = HangarZoneSummary.Build(infos);

            Assert.Equal(expectedWorst, summary.Worst);
            Assert.Equal(expectedBadge, summary.BadgeText);
            Assert.Equal(states.Length > 0, summary.HasItems);

            Assert.Equal("Quebrada", HangarZoneSummary.StateLabel(PartDisplayState.Broken));
            Assert.Equal("Crítica", HangarZoneSummary.StateLabel(PartDisplayState.Red));
            Assert.Equal("Atenção", HangarZoneSummary.StateLabel(PartDisplayState.Yellow));
            Assert.Equal("Não inspecionada", HangarZoneSummary.StateLabel(PartDisplayState.Uncertain));
            Assert.Equal("Desgaste normal", HangarZoneSummary.StateLabel(PartDisplayState.Worn));
            Assert.Equal("Íntegra", HangarZoneSummary.StateLabel(PartDisplayState.Green));
        }

        [Fact]
        public void HangarZoneSummary_CountsLabel_OrdemEPlurais()
        {
            Assert.Equal("em bom estado", HangarZoneSummary.CountsLabel(null));
            Assert.Equal("em bom estado", HangarZoneSummary.CountsLabel(new Dictionary<PartDisplayState, int>
            {
                [PartDisplayState.Green] = 3,
                [PartDisplayState.Worn] = 2
            }));

            Assert.Equal(
                "1 quebrada · 1 crítica · 2 em atenção · 3 sem inspeção recente",
                HangarZoneSummary.CountsLabel(new Dictionary<PartDisplayState, int>
                {
                    [PartDisplayState.Uncertain] = 3,
                    [PartDisplayState.Yellow] = 2,
                    [PartDisplayState.Red] = 1,
                    [PartDisplayState.Broken] = 1,
                    [PartDisplayState.Green] = 4
                }));

            Assert.Equal(
                "2 quebradas · 3 críticas",
                HangarZoneSummary.CountsLabel(new Dictionary<PartDisplayState, int>
                {
                    [PartDisplayState.Broken] = 2,
                    [PartDisplayState.Red] = 3
                }));
        }

        [Fact]
        public void HangarZoneOrder_OrdemDosEstados()
        {
            Assert.Equal(0, HangarZoneOrder.Rank(PartDisplayState.Broken));
            Assert.Equal(1, HangarZoneOrder.Rank(PartDisplayState.Red));
            Assert.Equal(2, HangarZoneOrder.Rank(PartDisplayState.Yellow));
            Assert.Equal(3, HangarZoneOrder.Rank(PartDisplayState.Uncertain));
            Assert.Equal(4, HangarZoneOrder.Rank(PartDisplayState.Worn));
            Assert.Equal(5, HangarZoneOrder.Rank(PartDisplayState.Green));

            var input = new[]
            {
                (State: PartDisplayState.Green, Name: "Alternador"),
                (State: PartDisplayState.Worn, Name: "Bateria"),
                (State: PartDisplayState.Yellow, Name: "Zebra"),
                (State: PartDisplayState.Yellow, Name: "Amortecedor"),
                (State: PartDisplayState.Uncertain, Name: "Vela"),
                (State: PartDisplayState.Red, Name: "Bomba"),
                (State: PartDisplayState.Broken, Name: "Pistão")
            };

            var sorted = input
                .OrderBy(x => HangarZoneOrder.Rank(x.State))
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            Assert.Equal("Pistão", sorted[0].Name);
            Assert.Equal("Bomba", sorted[1].Name);
            Assert.Equal("Amortecedor", sorted[2].Name);
            Assert.Equal("Zebra", sorted[3].Name);
            Assert.Equal("Vela", sorted[4].Name);
            Assert.Equal("Bateria", sorted[5].Name);
            Assert.Equal("Alternador", sorted[6].Name);
            Assert.True(HangarZoneOrder.Compare(PartDisplayState.Yellow, "Amortecedor", PartDisplayState.Yellow, "Zebra") < 0);
        }
    }
}
