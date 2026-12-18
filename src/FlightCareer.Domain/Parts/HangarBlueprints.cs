using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Coordenada de uma âncora no blueprint MRO do Hangar.</summary>
    public sealed record BlueprintPoint(double X, double Y);

    /// <summary>Dimensões lógicas do canvas do blueprint MRO.</summary>
    public sealed record BlueprintCanvas(double Width, double Height);

    /// <summary>Primitiva vetorial de um blueprint (path data do WPF e tipo de traço).</summary>
    public sealed record BlueprintShape(string Kind, string D);

    /// <summary>Silhueta vetorial e posições de nós para um grupo de modelos de aeronave.</summary>
    public sealed record AircraftBlueprint(
        string Id,
        string Name,
        IReadOnlyDictionary<string, BlueprintPoint> Anchors,
        IReadOnlyList<BlueprintShape> Shapes,
        string EngineLayout = "nose")
    {
        public static readonly AircraftBlueprint Empty = new(
            string.Empty,
            string.Empty,
            new Dictionary<string, BlueprintPoint>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<BlueprintShape>(),
            "nose");

        public BlueprintPoint? TryGetAnchor(string? categoryId)
        {
            if (string.IsNullOrWhiteSpace(categoryId)) return null;
            return Anchors.TryGetValue(categoryId.Trim(), out var pt) ? pt : null;
        }

        /// <summary>Todos os pontos da âncora: <c>id</c>, <c>id_2</c>, <c>id_3</c>... (ex.: um por motor na vista frontal).</summary>
        public IReadOnlyList<BlueprintPoint> GetAnchorsOrCenter(string? categoryId, BlueprintCanvas? canvas = null)
        {
            var points = new List<BlueprintPoint> { GetAnchorOrCenter(categoryId, canvas) };
            if (string.IsNullOrWhiteSpace(categoryId)) return points;

            string id = categoryId.Trim();
            for (int i = 2; TryGetAnchor($"{id}_{i}") is { } pt; i++)
            {
                points.Add(pt);
            }
            return points;
        }

        public BlueprintPoint GetAnchorOrCenter(string? categoryId, BlueprintCanvas? canvas = null)
        {
            var pt = TryGetAnchor(categoryId);
            if (pt != null) return pt;

            double w = canvas is { Width: > 0 } ? canvas.Width : 360.0;
            double h = canvas is { Height: > 0 } ? canvas.Height : 300.0;
            return new BlueprintPoint(w / 2.0, h / 2.0);
        }
    }

    /// <summary>
    /// Catálogo de blueprints vetoriais do diagrama MRO do Hangar, carregado de <c>blueprints.json</c>.
    /// </summary>
    public sealed class HangarBlueprints
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<HangarBlueprints> _default = new(() => LoadDefault());

        public static readonly IReadOnlySet<string> KnownShapeKinds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "body", "thin", "prop", "dim" };

        public static readonly IReadOnlySet<string> KnownEngineLayouts =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "nose", "wing", "aft" };

        public static readonly HangarBlueprints Empty = new(
            new BlueprintCanvas(360, 300),
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<AircraftBlueprint>());

        private readonly Dictionary<string, string> _models;
        private readonly Dictionary<string, AircraftBlueprint> _byId;

        public BlueprintCanvas Canvas { get; }
        public IReadOnlyDictionary<string, string> Models => _models;
        public IReadOnlyList<AircraftBlueprint> All { get; }

        public HangarBlueprints(
            BlueprintCanvas canvas,
            IReadOnlyDictionary<string, string> models,
            IEnumerable<AircraftBlueprint> blueprints)
        {
            Canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
            if (models == null) throw new ArgumentNullException(nameof(models));
            if (blueprints == null) throw new ArgumentNullException(nameof(blueprints));

            _models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in models)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                {
                    _models[kv.Key.Trim()] = kv.Value.Trim();
                }
            }

            var list = new List<AircraftBlueprint>();
            _byId = new Dictionary<string, AircraftBlueprint>(StringComparer.OrdinalIgnoreCase);
            foreach (var bp in blueprints)
            {
                var anchors = new Dictionary<string, BlueprintPoint>(StringComparer.OrdinalIgnoreCase);
                foreach (var anchor in bp.Anchors)
                {
                    if (!string.IsNullOrWhiteSpace(anchor.Key))
                    {
                        anchors[anchor.Key.Trim()] = anchor.Value;
                    }
                }

                var normalized = new AircraftBlueprint(
                    bp.Id?.Trim() ?? string.Empty,
                    bp.Name?.Trim() ?? string.Empty,
                    anchors,
                    bp.Shapes ?? Array.Empty<BlueprintShape>(),
                    bp.EngineLayout?.Trim().ToLowerInvariant() ?? string.Empty);

                list.Add(normalized);
                if (!string.IsNullOrEmpty(normalized.Id))
                {
                    _byId[normalized.Id] = normalized;
                }
            }

            All = list;
        }

        public static HangarBlueprints Default => _default.Value;

        public static HangarBlueprints LoadDefault() => Load(null);

        public static HangarBlueprints Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "blueprints.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "blueprints.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "blueprints.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "blueprints.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "blueprints.json")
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
                    Debug.WriteLine($"[HangarBlueprints] Falha ao ler '{path}': {ex.Message}");
                }
            }

            Debug.WriteLine("[HangarBlueprints] Arquivo 'blueprints.json' não encontrado; usando blueprint vazio.");
            return Empty;
        }

        public static HangarBlueprints LoadFromJson(string json)
        {
            try
            {
                var dto = JsonSerializer.Deserialize<BlueprintsFileDto>(json, JsonOpts);
                if (dto?.Blueprints is not { Count: > 0 })
                {
                    Debug.WriteLine("[HangarBlueprints] JSON sem blueprints válidos; usando blueprint vazio.");
                    return Empty;
                }

                var canvas = dto.Canvas is { Width: > 0, Height: > 0 }
                    ? new BlueprintCanvas(dto.Canvas.Width, dto.Canvas.Height)
                    : new BlueprintCanvas(360, 300);

                var models = dto.Models ?? new Dictionary<string, string>();
                var list = new List<AircraftBlueprint>(dto.Blueprints.Count);

                foreach (var item in dto.Blueprints)
                {
                    var anchors = new Dictionary<string, BlueprintPoint>(StringComparer.OrdinalIgnoreCase);
                    if (item.Anchors != null)
                    {
                        foreach (var kv in item.Anchors)
                        {
                            if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                            {
                                anchors[kv.Key.Trim()] = new BlueprintPoint(kv.Value.X, kv.Value.Y);
                            }
                        }
                    }

                    var shapes = item.Shapes?
                        .Select(s => new BlueprintShape(s.Kind?.Trim() ?? string.Empty, s.D ?? string.Empty))
                        .ToList() ?? (IReadOnlyList<BlueprintShape>)Array.Empty<BlueprintShape>();

                    list.Add(new AircraftBlueprint(
                        item.Id?.Trim() ?? string.Empty,
                        item.Name?.Trim() ?? string.Empty,
                        anchors,
                        shapes,
                        item.EngineLayout?.Trim().ToLowerInvariant() ?? string.Empty));
                }

                return new HangarBlueprints(canvas, models, list);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HangarBlueprints] Falha ao interpretar JSON de blueprints: {ex.Message}");
                return Empty;
            }
        }

        public AircraftBlueprint? GetById(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return _byId.GetValueOrDefault(id.Trim());
        }

        /// <summary>Id padrão de blueprint quando o modelo não consta no mapa.</summary>
        public static string DefaultIdFor(EngineClass engineClass) => engineClass switch
        {
            EngineClass.Piston => "mono_asa_alta",
            EngineClass.Turboprop => "turbo_mono_alta",
            EngineClass.Jet => "jato_corredor_unico",
            _ => "mono_asa_alta"
        };

        /// <summary>Mapeia o componente do modo clássico (sem peças) para o id de âncora correspondente.</summary>
        public static string ClassicCategoryId(ComponentKind kind) => kind switch
        {
            ComponentKind.Engine => "core",
            ComponentKind.Oil => "oil",
            ComponentKind.HotSection => "hotsection",
            ComponentKind.Electrical => "electrical",
            ComponentKind.Ignition => "ignition",
            ComponentKind.Instruments => "instruments",
            ComponentKind.LandingGear => "gear",
            ComponentKind.Tires => "tires",
            ComponentKind.Brakes => "brakes",
            ComponentKind.Airframe => "fuselage",
            _ => "fuselage"
        };

        /// <summary>
        /// Resolve o blueprint pelo nome do modelo (sem diferenciar maiúsculas); se ausente,
        /// cai no padrão da classe do motor ou no blueprint vazio quando o catálogo não foi carregado.
        /// </summary>
        public AircraftBlueprint Resolve(string? model, EngineClass engineClass)
        {
            if (!string.IsNullOrWhiteSpace(model)
                && _models.TryGetValue(model.Trim(), out var id)
                && _byId.TryGetValue(id, out var blueprint))
            {
                return blueprint;
            }

            if (_byId.TryGetValue(DefaultIdFor(engineClass), out var fallback))
            {
                return fallback;
            }

            return AircraftBlueprint.Empty;
        }

        private sealed class BlueprintsFileDto
        {
            public CanvasDto? Canvas { get; set; }
            public Dictionary<string, string>? Models { get; set; }
            public List<BlueprintDto>? Blueprints { get; set; }
        }

        private sealed class CanvasDto
        {
            public double Width { get; set; }
            public double Height { get; set; }
        }

        private sealed class BlueprintDto
        {
            public string? Id { get; set; }
            public string? Name { get; set; }
            public string? EngineLayout { get; set; }
            public Dictionary<string, PointDto>? Anchors { get; set; }
            public List<ShapeDto>? Shapes { get; set; }
        }

        private sealed class PointDto
        {
            public double X { get; set; }
            public double Y { get; set; }
        }

        private sealed class ShapeDto
        {
            public string? Kind { get; set; }
            public string? D { get; set; }
        }
    }
}
