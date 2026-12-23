using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Posição e largura da etiqueta da zona no canvas lógico 360×300 do diagrama MRO.</summary>
    public sealed record HangarZoneSlot(double X, double Y, double Width)
    {
        /// <summary>Retorna o ponto médio da borda do slot mais próxima da âncora informada.</summary>
        public BlueprintPoint ClosestEdgeCenter(double height, BlueprintPoint anchor)
        {
            BlueprintPoint[] edges =
            {
                new(X, Y + height / 2.0),
                new(X + Width, Y + height / 2.0),
                new(X + Width / 2.0, Y),
                new(X + Width / 2.0, Y + height)
            };

            BlueprintPoint best = edges[0];
            double bestDistSq = DistSq(best, anchor);
            for (int i = 1; i < edges.Length; i++)
            {
                double d = DistSq(edges[i], anchor);
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = edges[i];
                }
            }
            return best;
        }

        private static double DistSq(BlueprintPoint a, BlueprintPoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }
    }

    /// <summary>Definição de uma zona interativa do diagrama do Hangar.</summary>
    public sealed record HangarZone(
        string Id,
        string Name,
        string AnchorCategory,
        HangarZoneSlot Slot,
        IReadOnlyList<string> CategoryIds,
        IReadOnlyList<string> PartGroups,
        IReadOnlyList<string> PartIds);

    /// <summary>
    /// Catálogo de zonas do diagrama do Hangar carregado de <c>hangar_zones.json</c>.
    /// Precedência de resolução: <c>partIds</c> &gt; <c>partGroups</c> &gt; <c>categoryIds</c> &gt; <c>fuselagem</c>.
    /// </summary>
    public sealed class HangarZones
    {
        public const double SlotHeight = 28.0;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<HangarZones> _default = new(LoadDefault);

        public static readonly HangarZones Empty = new(Array.Empty<HangarZone>());

        private readonly Dictionary<string, HangarZone> _byId;
        private readonly Dictionary<string, HangarZone> _byPartId;
        private readonly Dictionary<string, HangarZone> _byGroup;
        private readonly Dictionary<string, HangarZone> _byCategoryId;

        public IReadOnlyList<HangarZone> All { get; }

        public HangarZones(IEnumerable<HangarZone> zones)
        {
            All = (zones ?? throw new ArgumentNullException(nameof(zones))).ToList();
            _byId = new Dictionary<string, HangarZone>(StringComparer.OrdinalIgnoreCase);
            _byPartId = new Dictionary<string, HangarZone>(StringComparer.OrdinalIgnoreCase);
            _byGroup = new Dictionary<string, HangarZone>(StringComparer.OrdinalIgnoreCase);
            _byCategoryId = new Dictionary<string, HangarZone>(StringComparer.OrdinalIgnoreCase);

            foreach (var zone in All)
            {
                if (!string.IsNullOrWhiteSpace(zone.Id))
                {
                    _byId[zone.Id.Trim()] = zone;
                }

                foreach (var partId in zone.PartIds)
                {
                    if (!string.IsNullOrWhiteSpace(partId))
                    {
                        _byPartId[partId.Trim()] = zone;
                    }
                }

                foreach (var group in zone.PartGroups)
                {
                    if (!string.IsNullOrWhiteSpace(group))
                    {
                        _byGroup[group.Trim()] = zone;
                    }
                }

                foreach (var catId in zone.CategoryIds)
                {
                    if (!string.IsNullOrWhiteSpace(catId))
                    {
                        _byCategoryId[catId.Trim()] = zone;
                    }
                }
            }
        }

        public static HangarZones Default => _default.Value;

        public static HangarZones LoadDefault() => Load(null);

        public static HangarZones Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "hangar_zones.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "hangar_zones.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "hangar_zones.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "hangar_zones.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "hangar_zones.json")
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
                    Debug.WriteLine($"[HangarZones] Falha ao ler '{path}': {ex.Message}");
                }
            }

            Debug.WriteLine("[HangarZones] Arquivo 'hangar_zones.json' não encontrado; retornando lista vazia.");
            return Empty;
        }

        public static HangarZones LoadFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                Debug.WriteLine("[HangarZones] JSON vazio; retornando lista vazia.");
                return Empty;
            }

            try
            {
                var dto = JsonSerializer.Deserialize<HangarZonesDto>(json, JsonOpts);
                if (dto?.Zones is not { Count: > 0 })
                {
                    Debug.WriteLine("[HangarZones] JSON sem zonas válidas; retornando lista vazia.");
                    return Empty;
                }

                var list = new List<HangarZone>(dto.Zones.Count);
                foreach (var item in dto.Zones)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Slot == null) continue;

                    list.Add(new HangarZone(
                        item.Id.Trim(),
                        item.Name?.Trim() ?? string.Empty,
                        item.AnchorCategory?.Trim() ?? string.Empty,
                        new HangarZoneSlot(item.Slot.X, item.Slot.Y, item.Slot.Width),
                        NormalizeList(item.CategoryIds),
                        NormalizeList(item.PartGroups),
                        NormalizeList(item.PartIds)));
                }

                if (list.Count == 0)
                {
                    Debug.WriteLine("[HangarZones] Nenhuma zona válida no JSON; retornando lista vazia.");
                    return Empty;
                }

                return new HangarZones(list);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HangarZones] Falha ao interpretar JSON de zonas: {ex.Message}");
                return Empty;
            }
        }

        private static IReadOnlyList<string> NormalizeList(List<string>? items)
        {
            if (items == null || items.Count == 0) return Array.Empty<string>();
            return items.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
        }

        public HangarZone? GetById(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return _byId.GetValueOrDefault(id.Trim());
        }

        /// <summary>Resolve exatamente pela precedência <c>partIds</c> &gt; <c>partGroups</c> &gt; <c>categoryIds</c>, sem fallback.</summary>
        public HangarZone? TryResolveExact(string? partId, string? partGroup, string? categoryId)
        {
            if (!string.IsNullOrWhiteSpace(partId) && _byPartId.TryGetValue(partId.Trim(), out var byPart))
            {
                return byPart;
            }

            if (!string.IsNullOrWhiteSpace(partGroup) && _byGroup.TryGetValue(partGroup.Trim(), out var byGroup))
            {
                return byGroup;
            }

            if (!string.IsNullOrWhiteSpace(categoryId) && _byCategoryId.TryGetValue(categoryId.Trim(), out var byCat))
            {
                return byCat;
            }

            return null;
        }

        /// <summary>Resolve a zona pela precedência oficial e cai no fallback <c>fuselagem</c>.</summary>
        public HangarZone? Resolve(string? partId, string? partGroup, string? categoryId)
        {
            return TryResolveExact(partId, partGroup, categoryId)
                ?? GetById("fuselagem")
                ?? All.FirstOrDefault();
        }

        private sealed class HangarZonesDto
        {
            public List<HangarZoneDto>? Zones { get; set; }
        }

        private sealed class HangarZoneDto
        {
            public string? Id { get; set; }
            public string? Name { get; set; }
            public string? AnchorCategory { get; set; }
            public HangarZoneSlotDto? Slot { get; set; }
            public List<string>? CategoryIds { get; set; }
            public List<string>? PartGroups { get; set; }
            public List<string>? PartIds { get; set; }
        }

        private sealed class HangarZoneSlotDto
        {
            public double X { get; set; }
            public double Y { get; set; }
            public double Width { get; set; }
        }
    }

    /// <summary>Resumo agregado das peças de uma zona do diagrama do Hangar.</summary>
    public sealed record HangarZoneSummary(
        PartDisplayState Worst,
        int ProblemCount,
        int UninspectedCount,
        int GoodCount,
        string BadgeText)
    {
        public int TotalCount => ProblemCount + UninspectedCount + GoodCount;
        public bool HasItems => TotalCount > 0;

        public static HangarZoneSummary Build(IEnumerable<PartDisplayInfo> items)
        {
            var (worst, counts) = PartHangarView.Summarize(items);
            int problem = counts.GetValueOrDefault(PartDisplayState.Broken)
                        + counts.GetValueOrDefault(PartDisplayState.Red)
                        + counts.GetValueOrDefault(PartDisplayState.Yellow);
            int uninspected = counts.GetValueOrDefault(PartDisplayState.Uncertain);
            int good = counts.GetValueOrDefault(PartDisplayState.Green)
                     + counts.GetValueOrDefault(PartDisplayState.Worn);

            string badge = problem > 0
                ? problem.ToString(CultureInfo.InvariantCulture)
                : uninspected > 0
                    ? "?"
                    : good > 0
                        ? "✓"
                        : string.Empty;

            return new HangarZoneSummary(worst, problem, uninspected, good, badge);
        }

        public static string StateLabel(PartDisplayState state) => state switch
        {
            PartDisplayState.Broken => "Quebrada",
            PartDisplayState.Red => "Crítica",
            PartDisplayState.Yellow => "Atenção",
            PartDisplayState.Uncertain => "Não inspecionada",
            PartDisplayState.Worn => "Desgaste normal",
            PartDisplayState.Green => "Íntegra",
            _ => "Não inspecionada"
        };

        public static string CountsLabel(IReadOnlyDictionary<PartDisplayState, int>? counts)
        {
            if (counts == null) return "em bom estado";

            int Get(PartDisplayState state) => counts.TryGetValue(state, out int n) ? n : 0;
            var items = new List<string>();

            int broken = Get(PartDisplayState.Broken);
            if (broken > 0)
            {
                items.Add(broken == 1 ? "1 quebrada" : $"{broken} quebradas");
            }

            int red = Get(PartDisplayState.Red);
            if (red > 0)
            {
                items.Add(red == 1 ? "1 crítica" : $"{red} críticas");
            }

            int yellow = Get(PartDisplayState.Yellow);
            if (yellow > 0)
            {
                items.Add($"{yellow} em atenção");
            }

            int uncertain = Get(PartDisplayState.Uncertain);
            if (uncertain > 0)
            {
                items.Add($"{uncertain} sem inspeção recente");
            }

            return items.Count == 0 ? "em bom estado" : string.Join(" · ", items);
        }
    }

    /// <summary>Ordenação de estados das peças na zona: piores primeiro, empate alfabético por nome.</summary>
    public static class HangarZoneOrder
    {
        public static int Rank(PartDisplayState state) => state switch
        {
            PartDisplayState.Broken => 0,
            PartDisplayState.Red => 1,
            PartDisplayState.Yellow => 2,
            PartDisplayState.Uncertain => 3,
            PartDisplayState.Worn => 4,
            PartDisplayState.Green => 5,
            _ => 6
        };

        public static int Compare(PartDisplayState aState, string? aName, PartDisplayState bState, string? bName)
        {
            int rankCmp = Rank(aState).CompareTo(Rank(bState));
            return rankCmp != 0
                ? rankCmp
                : StringComparer.OrdinalIgnoreCase.Compare(aName, bName);
        }
    }
}
