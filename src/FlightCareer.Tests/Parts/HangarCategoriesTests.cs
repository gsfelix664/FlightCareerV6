using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarCategoriesTests
    {
        [Fact]
        public void TodasAsPecasDoCatalogo_CaemEmExatamenteUmaCategoria()
        {
            string jsonPath = Path.Combine(AppContext.BaseDirectory, "Data", "hangar_categories.json");
            Assert.True(File.Exists(jsonPath), $"Arquivo ausente na saída de teste: {jsonPath}");

            var categories = HangarCategories.Load(Path.Combine(AppContext.BaseDirectory, "Data"));
            Assert.Equal(17, categories.All.Count);

            var partCatalog = PartCatalog.LoadDefault();
            var validGroups = partCatalog.Parts.Select(p => p.Group).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var seenCategoryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenPartIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var cat in categories.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(cat.Id));
                Assert.True(seenCategoryIds.Add(cat.Id), $"Categoria repetida: {cat.Id}");
                Assert.False(string.IsNullOrWhiteSpace(cat.Name));

                foreach (var group in cat.PartGroups)
                {
                    Assert.True(validGroups.Contains(group), $"Grupo inexistente no catálogo: '{group}' em '{cat.Id}'.");
                    Assert.True(seenGroups.Add(group), $"Grupo '{group}' aparece em mais de uma categoria.");
                }

                foreach (var partId in cat.PartIds)
                {
                    Assert.NotNull(partCatalog.Find(partId));
                    Assert.True(seenPartIds.Add(partId), $"partId '{partId}' aparece em mais de uma categoria.");
                }
            }

            foreach (var part in partCatalog.Parts)
            {
                var matches = new List<string>();
                foreach (var cat in categories.All)
                {
                    if (cat.PartIds.Contains(part.Id, StringComparer.OrdinalIgnoreCase))
                    {
                        matches.Add(cat.Id);
                    }
                }

                if (matches.Count == 0)
                {
                    foreach (var cat in categories.All)
                    {
                        if (cat.PartGroups.Contains(part.Group, StringComparer.OrdinalIgnoreCase))
                        {
                            matches.Add(cat.Id);
                        }
                    }
                }

                Assert.True(matches.Count == 1,
                    $"Peça '{part.Id}' (grupo '{part.Group}') mapeou para {matches.Count} categorias: [{string.Join(", ", matches)}].");

                var resolved = categories.Resolve(part);
                Assert.NotNull(resolved);
                Assert.Equal(matches[0], resolved!.Id);
            }
        }

        [Theory]
        [InlineData("engine.carburetor", "Motor", "fuel")]
        [InlineData("engine.fuel_injectors", "Motor", "fuel")]
        [InlineData("engine.turbocharger", "Motor", "fuel")]
        [InlineData("engine.air_intake_filter", "Motor", "fuel")]
        [InlineData("engine.cylinders", "Motor", "core")]
        [InlineData("hotsection.igniters", "Seção quente", "ignition")]
        [InlineData("hotsection.ignition_exciters", "Seção quente", "ignition")]
        [InlineData("avionics.analog_flight_instruments", "Aviônicos", "instruments")]
        [InlineData("avionics.ahrs_irs", "Aviônicos", "instruments")]
        [InlineData("avionics.adc", "Aviônicos", "instruments")]
        [InlineData("avionics.standby_instruments", "Aviônicos", "instruments")]
        [InlineData("emergency.ice_detector", "Emergência", "instruments")]
        [InlineData("fuselage.antennas", "Fuselagem", "avionics")]
        [InlineData("gear.wheels_bearings", "Trem", "tires")]
        [InlineData("gear.antiskid_system", "Trem", "brakes")]
        [InlineData("empennage.stabilizers", "Empenagem", "wings")]
        [InlineData("empennage.hinges_counterweights", "Empenagem", "wings")]
        [InlineData("airframe.flaps", "Asa", "controls")]
        [InlineData("wing.ailerons", "Asa", "controls")]
        [InlineData("wing.slats", "Asa", "controls")]
        [InlineData("wing.spoilers", "Asa", "controls")]
        [InlineData("fuselage.doors_seals", "Fuselagem", "doors")]
        [InlineData("fuselage.windshield_windows", "Fuselagem", "doors")]
        [InlineData("fuselage.cargo_doors_latches", "Fuselagem", "doors")]
        [InlineData("emergency.windshield_wipers", "Emergência", "doors")]
        [InlineData("fuselage.skin_frames", "Fuselagem", "fuselage")]
        public void ExcecaoPorPecaVenceOGrupo(string partId, string partGroup, string expectedCategoryId)
        {
            var categories = HangarCategories.Load(Path.Combine(AppContext.BaseDirectory, "Data"));
            var resolved = categories.Resolve(partId, partGroup);
            Assert.NotNull(resolved);
            Assert.Equal(expectedCategoryId, resolved!.Id);
        }

        [Fact]
        public void DiagramaDistanciaMinima()
        {
            var categories = HangarCategories.Load(Path.Combine(AppContext.BaseDirectory, "Data"));
            var list = categories.All;

            foreach (var c in list)
            {
                Assert.InRange(c.Diagram.X, 10.0, 310.0);
                Assert.InRange(c.Diagram.Y, 10.0, 160.0);
            }

            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    double dx = list[i].Diagram.X - list[j].Diagram.X;
                    double dy = list[i].Diagram.Y - list[j].Diagram.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    Assert.True(dist >= 20.0,
                        $"Categorias '{list[i].Id}' e '{list[j].Id}' estão muito próximas no diagrama: {dist:F2} < 20.");
                }
            }
        }
    }
}
