using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Coordenada de um nó no diagrama MRO do Hangar (canvas 320×170).</summary>
    public sealed record HangarDiagramPoint(double X, double Y);

    /// <summary>Categoria de exibição da oficina no Hangar (grupos do catálogo + exceções por peça).</summary>
    public sealed record HangarCategory(
        string Id,
        string Name,
        string? Ata,
        HangarDiagramPoint Diagram,
        ComponentKind Icon,
        IReadOnlyList<string> PartGroups,
        IReadOnlyList<string> PartIds);

    /// <summary>
    /// Agrupamento detalhado das peças para exibição no Hangar, carregado de <c>hangar_categories.json</c>.
    /// Exceções por <c>partIds</c> vencem o agrupamento por <c>partGroups</c>.
    /// </summary>
    public sealed class HangarCategories
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<HangarCategories> _default = new(() => LoadDefault());

        private readonly Dictionary<string, HangarCategory> _byId;
        private readonly Dictionary<string, HangarCategory> _byPartId;
        private readonly Dictionary<string, HangarCategory> _byGroup;

        public IReadOnlyList<HangarCategory> All { get; }

        public HangarCategories(IEnumerable<HangarCategory> categories)
        {
            All = (categories ?? throw new ArgumentNullException(nameof(categories))).ToList();
            _byId = new Dictionary<string, HangarCategory>(StringComparer.OrdinalIgnoreCase);
            _byPartId = new Dictionary<string, HangarCategory>(StringComparer.OrdinalIgnoreCase);
            _byGroup = new Dictionary<string, HangarCategory>(StringComparer.OrdinalIgnoreCase);

            foreach (var category in All)
            {
                if (!string.IsNullOrWhiteSpace(category.Id))
                {
                    _byId[category.Id.Trim()] = category;
                }

                foreach (var partId in category.PartIds)
                {
                    if (!string.IsNullOrWhiteSpace(partId))
                    {
                        _byPartId[partId.Trim()] = category;
                    }
                }

                foreach (var group in category.PartGroups)
                {
                    if (!string.IsNullOrWhiteSpace(group))
                    {
                        _byGroup[group.Trim()] = category;
                    }
                }
            }
        }

        public static HangarCategories Default => _default.Value;

        public static HangarCategories LoadDefault() => Load(null);

        public static HangarCategories Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "hangar_categories.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "hangar_categories.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "hangar_categories.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "hangar_categories.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "hangar_categories.json")
                };

            foreach (var path in candidates)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        return LoadFromJson(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[HangarCategories] Falha ao ler '{path}': {ex.Message}");
                }
            }

            return CreateFallback();
        }

        public static HangarCategories LoadFromJson(string json)
        {
            var dto = JsonSerializer.Deserialize<HangarCategoriesDto>(json, JsonOpts);
            if (dto?.Categories is not { Count: > 0 })
            {
                return CreateFallback();
            }

            var list = new List<HangarCategory>(dto.Categories.Count);
            foreach (var item in dto.Categories)
            {
                var icon = Enum.TryParse<ComponentKind>(item.Icon, ignoreCase: true, out var parsed)
                    ? parsed
                    : ComponentKind.Airframe;

                var diagram = item.Diagram != null
                    ? new HangarDiagramPoint(item.Diagram.X, item.Diagram.Y)
                    : new HangarDiagramPoint(160, 85);

                string? ata = string.IsNullOrWhiteSpace(item.Ata) ? null : item.Ata.Trim();

                list.Add(new HangarCategory(
                    item.Id?.Trim() ?? string.Empty,
                    item.Name?.Trim() ?? string.Empty,
                    ata,
                    diagram,
                    icon,
                    item.PartGroups?.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).ToList()
                        ?? (IReadOnlyList<string>)Array.Empty<string>(),
                    item.PartIds?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList()
                        ?? (IReadOnlyList<string>)Array.Empty<string>()));
            }

            return new HangarCategories(list);
        }

        /// <summary>Resolve a categoria de exibição de uma peça (exceção por <c>partId</c> vence o grupo).</summary>
        public HangarCategory? Resolve(PartDefinition def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return Resolve(def.Id, def.Group);
        }

        /// <summary>Resolve a categoria de exibição por id e grupo da peça (exceção por peça vence o grupo).</summary>
        public HangarCategory? Resolve(string partId, string partGroup)
        {
            if (!string.IsNullOrWhiteSpace(partId) && _byPartId.TryGetValue(partId.Trim(), out var byId))
            {
                return byId;
            }

            if (!string.IsNullOrWhiteSpace(partGroup) && _byGroup.TryGetValue(partGroup.Trim(), out var byGroup))
            {
                return byGroup;
            }

            return null;
        }

        public HangarCategory? GetById(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return _byId.GetValueOrDefault(id.Trim());
        }

        private static HangarCategories CreateFallback() => new(new HangarCategory[]
        {
            new("oil", "Óleo e filtros", null, new(66, 63), ComponentKind.Oil, new[] { "Óleo" }, Array.Empty<string>()),
            new("fuel", "Combustível e indução", null, new(66, 107), ComponentKind.Engine, new[] { "Combustível" },
                new[] { "engine.carburetor", "engine.fuel_injectors", "engine.turbocharger", "engine.air_intake_filter" }),
            new("core", "Grupo motopropulsor / núcleo do motor", null, new(66, 85), ComponentKind.Engine, new[] { "Motor", "Hélice" }, Array.Empty<string>()),
            new("hotsection", "Seção quente", null, new(110, 85), ComponentKind.HotSection, new[] { "Seção quente" }, Array.Empty<string>()),
            new("ignition", "Sistema de ignição", "ATA 74", new(88, 85), ComponentKind.Ignition, new[] { "Ignição" },
                new[] { "hotsection.igniters", "hotsection.ignition_exciters" }),
            new("electrical", "Geração e distribuição elétrica", "ATA 24", new(110, 63), ComponentKind.Electrical, new[] { "Elétrico" }, Array.Empty<string>()),
            new("lights", "Iluminação interna e externa", "ATA 33", new(140, 24), ComponentKind.Electrical, new[] { "Iluminação" }, Array.Empty<string>()),
            new("instruments", "Instrumentos de voo e pitot-estático / vácuo", null, new(108, 107), ComponentKind.Instruments, new[] { "Instrumentos" },
                new[] { "avionics.analog_flight_instruments", "avionics.ahrs_irs", "avionics.adc", "avionics.standby_instruments", "emergency.ice_detector" }),
            new("avionics", "Aviônicos, comunicação e navegação", null, new(132, 85), ComponentKind.Electrical, new[] { "Aviônicos" },
                new[] { "fuselage.antennas" }),
            new("tires", "Pneus e rodas", null, new(142, 148), ComponentKind.Tires, new[] { "Pneus" },
                new[] { "gear.wheels_bearings" }),
            new("brakes", "Sistema de freios", null, new(142, 126), ComponentKind.Brakes, new[] { "Freios" },
                new[] { "gear.antiskid_system" }),
            new("gear", "Amortecedores, direção e estrutura do trem", null, new(168, 134), ComponentKind.LandingGear, new[] { "Trem" }, Array.Empty<string>()),
            new("fuselage", "Estrutura da fuselagem", "ATA 53", new(226, 85), ComponentKind.Airframe, new[] { "Fuselagem" }, Array.Empty<string>()),
            new("wings", "Estrutura das asas e empenagem", "ATA 55 / 57", new(150, 48), ComponentKind.Airframe, new[] { "Asa" },
                new[] { "empennage.stabilizers", "empennage.hinges_counterweights" }),
            new("controls", "Superfícies de comando e acionamento", "ATA 27", new(255, 56), ComponentKind.Airframe, new[] { "Empenagem", "Hidráulico" },
                new[] { "airframe.flaps", "wing.ailerons", "wing.slats", "wing.spoilers" }),
            new("doors", "Portas, janelas e transparências", "ATA 52 / 56", new(202, 85), ComponentKind.Airframe, Array.Empty<string>(),
                new[] { "fuselage.doors_seals", "fuselage.windshield_windows", "fuselage.cargo_doors_latches", "emergency.windshield_wipers" }),
            new("equipment", "Equipamentos de cabine e segurança", "ATA 25 / 26", new(178, 85), ComponentKind.Airframe,
                new[] { "Cabine", "Proteção contra Fogo", "Emergência", "Oxigênio", "Pressurização", "Pneumático" }, Array.Empty<string>())
        });

        private sealed class HangarCategoriesDto
        {
            public List<HangarCategoryDto>? Categories { get; set; }
        }

        private sealed class HangarCategoryDto
        {
            public string? Id { get; set; }
            public string? Name { get; set; }
            public string? Ata { get; set; }
            public HangarDiagramPointDto? Diagram { get; set; }
            public string? Icon { get; set; }
            public List<string>? PartGroups { get; set; }
            public List<string>? PartIds { get; set; }
        }

        private sealed class HangarDiagramPointDto
        {
            public double X { get; set; }
            public double Y { get; set; }
        }
    }
}
