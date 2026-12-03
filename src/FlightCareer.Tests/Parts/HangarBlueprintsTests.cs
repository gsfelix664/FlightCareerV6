using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarBlueprintsTests
    {
        private static HangarBlueprints LoadBlueprintsFromOutput()
        {
            string jsonPath = Path.Combine(AppContext.BaseDirectory, "Data", "blueprints.json");
            Assert.True(File.Exists(jsonPath), $"Arquivo ausente na saída de teste: {jsonPath}");
            return HangarBlueprints.Load(Path.Combine(AppContext.BaseDirectory, "Data"));
        }

        private static string FindAircraftCsvPath()
        {
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "CSV", "aircrafts.csv"),
                Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "CSV", "aircrafts.csv"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "CSV", "aircrafts.csv")
            };

            return candidates.FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException("Arquivo 'aircrafts.csv' não encontrado.");
        }

        [Fact]
        public void TodosModelosDoCsv_EstaoMapeadosParaBlueprintExistente()
        {
            var blueprints = LoadBlueprintsFromOutput();
            var csvPath = FindAircraftCsvPath();
            var lines = File.ReadAllLines(csvPath)
                .Skip(1)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            Assert.NotEmpty(lines);

            var validIds = blueprints.All.Select(b => b.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var line in lines)
            {
                string model = line.Split(',')[0].Trim();
                Assert.False(string.IsNullOrEmpty(model));
                Assert.True(blueprints.Models.TryGetValue(model, out var targetId),
                    $"Modelo '{model}' de aircrafts.csv não está em blueprints.json -> models.");
                Assert.True(validIds.Contains(targetId!),
                    $"Modelo '{model}' aponta para id inexistente '{targetId}'.");

                var resolved = blueprints.Resolve(model, EngineClass.Piston);
                Assert.Equal(targetId, resolved.Id);
            }
        }

        [Fact]
        public void TodoBlueprint_TemAncoraParaTodaCategoriaDentroDoCanvasComDistanciaMinima20()
        {
            var blueprints = LoadBlueprintsFromOutput();
            var categories = HangarCategories.Load(Path.Combine(AppContext.BaseDirectory, "Data"));

            Assert.Equal(360, blueprints.Canvas.Width);
            Assert.Equal(300, blueprints.Canvas.Height);
            Assert.NotEmpty(blueprints.All);

            var expectedCategoryIds = categories.All.Select(c => c.Id).ToList();

            foreach (var bp in blueprints.All)
            {
                foreach (var catId in expectedCategoryIds)
                {
                    var anchor = bp.TryGetAnchor(catId);
                    Assert.True(anchor != null,
                        $"Blueprint '{bp.Id}' não tem âncora para a categoria '{catId}'.");
                    Assert.InRange(anchor!.X, 0.0, blueprints.Canvas.Width);
                    Assert.InRange(anchor.Y, 0.0, blueprints.Canvas.Height);
                }

                var anchors = expectedCategoryIds
                    .Select(id => (Id: id, Point: bp.Anchors[id]))
                    .ToList();

                for (int i = 0; i < anchors.Count; i++)
                {
                    for (int j = i + 1; j < anchors.Count; j++)
                    {
                        double dx = anchors[i].Point.X - anchors[j].Point.X;
                        double dy = anchors[i].Point.Y - anchors[j].Point.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        Assert.True(dist >= 20.0,
                            $"Blueprint '{bp.Id}': âncoras '{anchors[i].Id}' e '{anchors[j].Id}' estão muito próximas ({dist:F2} < 20).");
                    }
                }
            }
        }

        [Fact]
        public void TodaShape_TemKindConhecidoEDNaoVazio()
        {
            var blueprints = LoadBlueprintsFromOutput();
            Assert.NotEmpty(blueprints.All);

            foreach (var bp in blueprints.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(bp.Id));
                Assert.False(string.IsNullOrWhiteSpace(bp.Name));
                Assert.NotEmpty(bp.Shapes);

                foreach (var shape in bp.Shapes)
                {
                    Assert.True(HangarBlueprints.KnownShapeKinds.Contains(shape.Kind),
                        $"Blueprint '{bp.Id}' tem shape com kind desconhecido '{shape.Kind}'.");
                    Assert.False(string.IsNullOrWhiteSpace(shape.D),
                        $"Blueprint '{bp.Id}' tem shape '{shape.Kind}' com path 'd' vazio.");
                }
            }
        }

        [Theory]
        [InlineData(null, EngineClass.Piston, "mono_asa_alta")]
        [InlineData("", EngineClass.Turboprop, "turbo_mono_alta")]
        [InlineData("Modelo Desconhecido XYZ", EngineClass.Piston, "mono_asa_alta")]
        [InlineData("Modelo Desconhecido XYZ", EngineClass.Turboprop, "turbo_mono_alta")]
        [InlineData("Modelo Desconhecido XYZ", EngineClass.Jet, "jato_corredor_unico")]
        [InlineData("c172sp g1000", EngineClass.Turboprop, "mono_asa_alta")]
        [InlineData("A320NEO", EngineClass.Piston, "jato_corredor_unico")]
        public void ModeloDesconhecidoOuCaseInsensitive_ResolveConformeRegra(
            string? model, EngineClass engineClass, string expectedBlueprintId)
        {
            var blueprints = LoadBlueprintsFromOutput();
            var resolved = blueprints.Resolve(model, engineClass);
            Assert.Equal(expectedBlueprintId, resolved.Id);
        }

        [Fact]
        public void ArquivoAusente_DevolveBlueprintVazioSemExcecao()
        {
            string missingDir = Path.Combine(Path.GetTempPath(), $"fc-missing-{Guid.NewGuid():N}");
            var blueprints = HangarBlueprints.Load(missingDir);

            Assert.Empty(blueprints.All);
            var resolved = blueprints.Resolve("C172SP G1000", EngineClass.Piston);
            Assert.Equal(string.Empty, resolved.Id);
            Assert.Empty(resolved.Shapes);
            Assert.Empty(resolved.Anchors);
        }

        [Fact]
        public void ModoClassico_MapeiaTodosOsComponentKindParaAncoraValida()
        {
            var blueprints = LoadBlueprintsFromOutput();
            var sample = blueprints.All[0];

            foreach (var kind in Enum.GetValues<ComponentKind>())
            {
                string catId = HangarBlueprints.ClassicCategoryId(kind);
                Assert.NotNull(sample.TryGetAnchor(catId));
            }
        }

        [Fact]
        public void TodoBlueprint_TemEngineLayoutValidoEMapeamentosPrincipaisCorretos()
        {
            var blueprints = LoadBlueprintsFromOutput();
            Assert.NotEmpty(blueprints.All);

            foreach (var bp in blueprints.All)
            {
                Assert.True(HangarBlueprints.KnownEngineLayouts.Contains(bp.EngineLayout),
                    $"Blueprint '{bp.Id}' com engineLayout inválido '{bp.EngineLayout}'.");
            }

            Assert.Equal("nose", blueprints.Resolve("CAP-4", EngineClass.Piston).EngineLayout);
            Assert.Equal("aft", blueprints.Resolve("Cessna Citation CJ4", EngineClass.Jet).EngineLayout);
            Assert.Equal("wing", blueprints.Resolve("A320neo", EngineClass.Jet).EngineLayout);
        }
    }
}
