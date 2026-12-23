using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Multiplicadores da chance de venda conforme a atratividade do preço.</summary>
    public sealed record MarketDealFactors(double Cheap, double Fair, double Expensive);

    /// <summary>Proporções de sorteio de país para anúncios NPC (país da base, continente e resto do mundo).</summary>
    public sealed record MarketCountryShares(double Home, double Continent, double World);

    /// <summary>Proporções de sorteio do tier do aeroporto para anúncios NPC, dentro do país sorteado.</summary>
    public sealed record MarketTierShares(double Tier1, double Tier2, double Tier3)
    {
        public double For(int tier) => tier switch { 1 => Tier1, 2 => Tier2, 3 => Tier3, _ => 0.0 };
    }

    /// <summary>Parâmetros de estoque, giro e uso anual de um grupo de modelos do Mercado.</summary>
    public sealed record MarketStockGroup(
        string Id,
        double TargetPerModel,
        double SaleDays,
        double AnnualHours,
        double MaxAirframeHours,
        IReadOnlyList<string> Models,
        int HomeMinimum = 0);

    /// <summary>
    /// Regras de estoque por modelo, giro e coerência dos anúncios carregadas de market_stock.json.
    /// </summary>
    public sealed class MarketStockRules
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly MarketCountryShares DefaultCountryShares = new(Home: 0.40, Continent: 0.40, World: 0.20);
        private static readonly MarketTierShares DefaultTierShares = new(Tier1: 0.25, Tier2: 0.35, Tier3: 0.40);

        private static readonly Lazy<MarketStockRules> _default = new(LoadDefault);
        public static MarketStockRules Default => _default.Value;

        public int RulesVersion { get; }
        public double MinCorrection { get; }
        public double MaxCorrection { get; }
        public MarketDealFactors DealFactors { get; }
        public double CheapRatio { get; }
        public double FairRatio { get; }
        public double MinMarkup { get; }
        public double MaxMarkup { get; }
        public double MinPriceRatio { get; }
        public double StaleFactor { get; }
        public MarketCountryShares CountryShares { get; }
        public MarketTierShares TierShares { get; }
        public IReadOnlyList<MarketStockGroup> Groups { get; }
        public IReadOnlyDictionary<string, string> CategoryFallback { get; }

        private readonly Dictionary<string, MarketStockGroup> _groupById;
        private readonly Dictionary<string, MarketStockGroup> _groupByModel;

        public MarketStockRules(
            int rulesVersion,
            double minCorrection,
            double maxCorrection,
            MarketDealFactors dealFactors,
            double cheapRatio,
            double fairRatio,
            double minMarkup,
            double maxMarkup,
            double minPriceRatio,
            double staleFactor,
            IReadOnlyList<MarketStockGroup> groups,
            IReadOnlyDictionary<string, string> categoryFallback,
            MarketCountryShares? countryShares = null,
            MarketTierShares? tierShares = null)
        {
            RulesVersion = rulesVersion;
            MinCorrection = minCorrection;
            MaxCorrection = maxCorrection;
            DealFactors = dealFactors;
            CheapRatio = cheapRatio;
            FairRatio = fairRatio;
            MinMarkup = minMarkup;
            MaxMarkup = maxMarkup;
            MinPriceRatio = minPriceRatio;
            StaleFactor = staleFactor;
            CountryShares = countryShares ?? DefaultCountryShares;
            TierShares = tierShares ?? DefaultTierShares;
            Groups = groups;
            CategoryFallback = new Dictionary<string, string>(categoryFallback, StringComparer.OrdinalIgnoreCase);

            _groupById = new Dictionary<string, MarketStockGroup>(StringComparer.OrdinalIgnoreCase);
            _groupByModel = new Dictionary<string, MarketStockGroup>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in groups)
            {
                if (!string.IsNullOrWhiteSpace(group.Id))
                {
                    _groupById[group.Id.Trim()] = group;
                }

                foreach (var model in group.Models)
                {
                    if (!string.IsNullOrWhiteSpace(model))
                    {
                        _groupByModel.TryAdd(model.Trim(), group);
                    }
                }
            }
        }

        public static MarketStockRules LoadDefault() => Load(null);

        public static MarketStockRules Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "market_stock.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "market_stock.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "market_stock.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "market_stock.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "market_stock.json")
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
                    Debug.WriteLine($"[MarketStockRules] Falha ao ler '{path}': {ex.Message}");
                }
            }

            Debug.WriteLine("[MarketStockRules] market_stock.json não encontrado; usando fallback interno.");
            return CreateFallback();
        }

        public static MarketStockRules LoadFromJson(string json)
        {
            var fallback = CreateFallback();
            MarketStockRulesDto? dto;
            try
            {
                dto = JsonSerializer.Deserialize<MarketStockRulesDto>(json, JsonOpts);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MarketStockRules] JSON inválido: {ex.Message}. Usando fallback.");
                return fallback;
            }

            if (dto == null)
            {
                Debug.WriteLine("[MarketStockRules] JSON vazio; usando fallback.");
                return fallback;
            }

            int rulesVersion = dto.RulesVersion > 0
                ? dto.RulesVersion
                : FallbackWithLog(fallback.RulesVersion, "rulesVersion", dto.RulesVersion);

            double minCorrection = IsPositiveFinite(dto.MinCorrection)
                ? dto.MinCorrection
                : FallbackWithLog(fallback.MinCorrection, "minCorrection", dto.MinCorrection);

            double maxCorrection = IsPositiveFinite(dto.MaxCorrection)
                ? dto.MaxCorrection
                : FallbackWithLog(fallback.MaxCorrection, "maxCorrection", dto.MaxCorrection);

            if (minCorrection > maxCorrection)
            {
                Debug.WriteLine($"[MarketStockRules] minCorrection ({minCorrection}) > maxCorrection ({maxCorrection}); usando fallback.");
                minCorrection = fallback.MinCorrection;
                maxCorrection = fallback.MaxCorrection;
            }

            var dealFactors = fallback.DealFactors;
            if (dto.DealFactors != null)
            {
                double cheap = IsNonNegativeFinite(dto.DealFactors.Cheap)
                    ? dto.DealFactors.Cheap
                    : FallbackWithLog(fallback.DealFactors.Cheap, "dealFactors.cheap", dto.DealFactors.Cheap);
                double fair = IsNonNegativeFinite(dto.DealFactors.Fair)
                    ? dto.DealFactors.Fair
                    : FallbackWithLog(fallback.DealFactors.Fair, "dealFactors.fair", dto.DealFactors.Fair);
                double expensive = IsNonNegativeFinite(dto.DealFactors.Expensive)
                    ? dto.DealFactors.Expensive
                    : FallbackWithLog(fallback.DealFactors.Expensive, "dealFactors.expensive", dto.DealFactors.Expensive);
                dealFactors = new MarketDealFactors(cheap, fair, expensive);
            }
            else
            {
                Debug.WriteLine("[MarketStockRules] dealFactors ausente; usando fallback.");
            }

            double cheapRatio = IsPositiveFinite(dto.CheapRatio)
                ? dto.CheapRatio
                : FallbackWithLog(fallback.CheapRatio, "cheapRatio", dto.CheapRatio);

            double fairRatio = IsPositiveFinite(dto.FairRatio)
                ? dto.FairRatio
                : FallbackWithLog(fallback.FairRatio, "fairRatio", dto.FairRatio);

            if (cheapRatio < fairRatio)
            {
                Debug.WriteLine($"[MarketStockRules] cheapRatio ({cheapRatio}) < fairRatio ({fairRatio}); usando fallback.");
                cheapRatio = fallback.CheapRatio;
                fairRatio = fallback.FairRatio;
            }

            double minMarkup = IsPositiveFinite(dto.MinMarkup)
                ? dto.MinMarkup
                : FallbackWithLog(fallback.MinMarkup, "minMarkup", dto.MinMarkup);

            double maxMarkup = IsPositiveFinite(dto.MaxMarkup)
                ? dto.MaxMarkup
                : FallbackWithLog(fallback.MaxMarkup, "maxMarkup", dto.MaxMarkup);

            if (minMarkup > maxMarkup)
            {
                Debug.WriteLine($"[MarketStockRules] minMarkup ({minMarkup}) > maxMarkup ({maxMarkup}); usando fallback.");
                minMarkup = fallback.MinMarkup;
                maxMarkup = fallback.MaxMarkup;
            }

            double minPriceRatio = IsNonNegativeFinite(dto.MinPriceRatio)
                ? dto.MinPriceRatio
                : FallbackWithLog(fallback.MinPriceRatio, "minPriceRatio", dto.MinPriceRatio);

            double staleFactor = IsPositiveFinite(dto.StaleFactor)
                ? dto.StaleFactor
                : FallbackWithLog(fallback.StaleFactor, "staleFactor", dto.StaleFactor);

            var countryShares = fallback.CountryShares;
            if (dto.CountryShares != null)
            {
                double home = dto.CountryShares.Home;
                double continent = dto.CountryShares.Continent;
                double world = dto.CountryShares.World;
                double sum = home + continent + world;
                if (IsNonNegativeFinite(home) &&
                    IsNonNegativeFinite(continent) &&
                    IsNonNegativeFinite(world) &&
                    double.IsFinite(sum) && sum > 0.0)
                {
                    countryShares = new MarketCountryShares(home, continent, world);
                }
                else
                {
                    Debug.WriteLine($"[MarketStockRules] countryShares inválido (home={home}, continent={continent}, world={world}); usando fallback.");
                }
            }
            else
            {
                Debug.WriteLine("[MarketStockRules] countryShares ausente; usando fallback.");
            }

            var tierShares = fallback.TierShares;
            if (dto.TierShares is { } tiers)
            {
                double sum = tiers.Tier1 + tiers.Tier2 + tiers.Tier3;
                if (IsNonNegativeFinite(tiers.Tier1) &&
                    IsNonNegativeFinite(tiers.Tier2) &&
                    IsNonNegativeFinite(tiers.Tier3) &&
                    double.IsFinite(sum) && sum > 0.0)
                {
                    tierShares = new MarketTierShares(tiers.Tier1, tiers.Tier2, tiers.Tier3);
                }
                else
                {
                    Debug.WriteLine($"[MarketStockRules] tierShares inválido (tier1={tiers.Tier1}, tier2={tiers.Tier2}, tier3={tiers.Tier3}); usando fallback.");
                }
            }
            else
            {
                Debug.WriteLine("[MarketStockRules] tierShares ausente; usando fallback.");
            }

            var fallbackGroupsById = fallback.Groups.ToDictionary(g => g.Id, StringComparer.OrdinalIgnoreCase);
            var groups = new List<MarketStockGroup>();

            if (dto.Groups is { Count: > 0 })
            {
                foreach (var g in dto.Groups)
                {
                    if (g == null || string.IsNullOrWhiteSpace(g.Id))
                    {
                        Debug.WriteLine("[MarketStockRules] Grupo sem id ignorado.");
                        continue;
                    }

                    string id = g.Id.Trim();
                    fallbackGroupsById.TryGetValue(id, out var fbGroup);

                    double target = IsNonNegativeFinite(g.TargetPerModel)
                        ? g.TargetPerModel
                        : FallbackWithLog(fbGroup?.TargetPerModel ?? 0.0, $"groups[{id}].targetPerModel", g.TargetPerModel);

                    double saleDays = IsPositiveFinite(g.SaleDays)
                        ? g.SaleDays
                        : FallbackWithLog(fbGroup?.SaleDays ?? 5.0, $"groups[{id}].saleDays", g.SaleDays);

                    double annualHours = IsNonNegativeFinite(g.AnnualHours)
                        ? g.AnnualHours
                        : FallbackWithLog(fbGroup?.AnnualHours ?? 120.0, $"groups[{id}].annualHours", g.AnnualHours);

                    double maxAirframeHours = IsFiniteAndAtLeast(g.MaxAirframeHours, MarketStockModel.MinAirframeHours)
                        ? g.MaxAirframeHours
                        : FallbackWithLog(fbGroup?.MaxAirframeHours ?? 8000.0, $"groups[{id}].maxAirframeHours", g.MaxAirframeHours);

                    int homeMinimum;
                    if (g.HomeMinimum is int hm && hm >= 0)
                    {
                        homeMinimum = hm;
                    }
                    else if (g.HomeMinimum is int negHm)
                    {
                        homeMinimum = FallbackWithLog(fbGroup?.HomeMinimum ?? 0, $"groups[{id}].homeMinimum", negHm);
                    }
                    else
                    {
                        homeMinimum = fbGroup?.HomeMinimum ?? 0;
                    }

                    var models = g.Models?
                        .Where(m => !string.IsNullOrWhiteSpace(m))
                        .Select(m => m.Trim())
                        .ToList() ?? new List<string>();

                    groups.Add(new MarketStockGroup(id, target, saleDays, annualHours, maxAirframeHours, models, homeMinimum));
                }
            }

            if (groups.Count == 0)
            {
                Debug.WriteLine("[MarketStockRules] Nenhum grupo válido no JSON; usando fallback.");
                groups = fallback.Groups.ToList();
            }

            var categoryFallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (dto.CategoryFallback is { Count: > 0 })
            {
                foreach (var kv in dto.CategoryFallback)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                    {
                        categoryFallback[kv.Key.Trim()] = kv.Value.Trim();
                    }
                }
            }

            if (categoryFallback.Count == 0)
            {
                Debug.WriteLine("[MarketStockRules] categoryFallback ausente; usando fallback.");
                foreach (var kv in fallback.CategoryFallback)
                {
                    categoryFallback[kv.Key] = kv.Value;
                }
            }

            return new MarketStockRules(
                rulesVersion,
                minCorrection,
                maxCorrection,
                dealFactors,
                cheapRatio,
                fairRatio,
                minMarkup,
                maxMarkup,
                minPriceRatio,
                staleFactor,
                groups,
                categoryFallback,
                countryShares,
                tierShares);
        }

        public bool TryGetGroup(string id, out MarketStockGroup group)
        {
            if (!string.IsNullOrWhiteSpace(id) && _groupById.TryGetValue(id.Trim(), out var found))
            {
                group = found;
                return true;
            }

            group = null!;
            return false;
        }

        public MarketStockGroup ResolveGroup(string? model, string? categoryBadge)
        {
            if (!string.IsNullOrWhiteSpace(model) && _groupByModel.TryGetValue(model.Trim(), out var byModel))
            {
                return byModel;
            }

            if (!string.IsNullOrWhiteSpace(categoryBadge))
            {
                string trimmedBadge = categoryBadge.Trim();
                if (CategoryFallback.TryGetValue(trimmedBadge, out var exactGroupId) &&
                    _groupById.TryGetValue(exactGroupId, out var byExactBadge))
                {
                    return byExactBadge;
                }

                string? matchedKey = null;
                if (trimmedBadge.Contains("Jato", StringComparison.OrdinalIgnoreCase))
                    matchedKey = "Jato";
                else if (trimmedBadge.Contains("Turboélice", StringComparison.OrdinalIgnoreCase))
                    matchedKey = "Turboélice";
                else if (trimmedBadge.Contains("Bimotor", StringComparison.OrdinalIgnoreCase))
                    matchedKey = "Bimotor Pistão";
                else if (trimmedBadge.Contains("STOL", StringComparison.OrdinalIgnoreCase))
                    matchedKey = "STOL / Utilitário";
                else if (trimmedBadge.Contains("Monomotor", StringComparison.OrdinalIgnoreCase))
                    matchedKey = "Monomotor Pistão";

                if (matchedKey != null &&
                    CategoryFallback.TryGetValue(matchedKey, out var groupId) &&
                    _groupById.TryGetValue(groupId, out var byCategory))
                {
                    return byCategory;
                }
            }

            return _groupById.TryGetValue("desempenho", out var defaultGroup)
                ? defaultGroup
                : Groups[0];
        }

        public static MarketStockRules CreateFallback()
        {
            var groups = new List<MarketStockGroup>
            {
                new("treino", 7.5, 4, 300, 15000, new[]
                {
                    "Cessna C152",
                    "C172SP G1000",
                    "Piper PA28-236 Dakota",
                    "Robin DR400",
                    "Piper J-3 Cub",
                    "CAP-4",
                    "Flight Design CT"
                }, HomeMinimum: 1),
                new("desempenho", 4.05, 5, 120, 8000, new[]
                {
                    "Cirrus SR22",
                    "C400 Corvalis",
                    "Beechcraft Bonanza",
                    "Beechcraft Bonanza V35",
                    "Beechcraft Bonanza G36",
                    "Diamond DA40NG",
                    "Cessna 207T Stationair",
                    "NXCub",
                    "Cessna 188 AGTruck"
                }, HomeMinimum: 1),
                new("bimotor", 4.5, 6, 150, 12000, new[]
                {
                    "Beechcraft Baron G58",
                    "Diamond DA62",
                    "Cessna 404 Titan"
                }, HomeMinimum: 1),
                new("turboelice", 2.625, 7, 400, 25000, new[]
                {
                    "C208B",
                    "Asobo TBM 930",
                    "PC-12 NGX",
                    "Beechcraft King Air",
                    "Beechcraft King Air 250",
                    "Beechcraft King Air C90GTx",
                    "DHC-6-300 Twin",
                    "Cessna 408 SkyCourier"
                }, HomeMinimum: 1),
                new("executivo", 3, 10, 350, 20000, new[]
                {
                    "Cessna Citation CJ4",
                    "Pilatus PC-24",
                    "Cessna Citation Longitude"
                }, HomeMinimum: 1),
                new("regional", 2.25, 12, 2000, 60000, new[]
                {
                    "ATR 42-600",
                    "ATR 72-600"
                }, HomeMinimum: 1),
                new("corredor_unico", 1.5, 12, 3000, 90000, new[]
                {
                    "A320neo",
                    "A321",
                    "Airbus A321LR",
                    "737 Max 8"
                }, HomeMinimum: 1),
                new("fuselagem_larga", 0.75, 15, 4000, 110000, new[]
                {
                    "A310",
                    "A330-200",
                    "Airbus A330-300",
                    "Boeing 747-400",
                    "747-8i",
                    "Boeing 787-10 Dreamliner"
                }, HomeMinimum: 1),
                new("raro", 0.15, 20, 800, 40000, new[]
                {
                    "A330-BelugaXL",
                    "A400M",
                    "Boeing 747-400 Global Supertanker",
                    "ES30"
                }, HomeMinimum: 0)
            };

            var categoryFallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Monomotor Pistão"] = "desempenho",
                ["STOL / Utilitário"] = "desempenho",
                ["Bimotor Pistão"] = "bimotor",
                ["Turboélice"] = "turboelice",
                ["Jato"] = "executivo"
            };

            return new MarketStockRules(
                rulesVersion: 2,
                minCorrection: 0.25,
                maxCorrection: 2.0,
                dealFactors: new MarketDealFactors(Cheap: 3.0, Fair: 1.0, Expensive: 0.35),
                cheapRatio: 1.15,
                fairRatio: 0.95,
                minMarkup: 0.82,
                maxMarkup: 1.25,
                minPriceRatio: 0.82,
                staleFactor: 3.0,
                groups: groups,
                categoryFallback: categoryFallback,
                countryShares: DefaultCountryShares,
                tierShares: DefaultTierShares);
        }

        private static bool IsPositiveFinite(double value) => double.IsFinite(value) && value > 0.0;
        private static bool IsNonNegativeFinite(double value) => double.IsFinite(value) && value >= 0.0;
        private static bool IsFiniteAndAtLeast(double value, double min) => double.IsFinite(value) && value >= min;

        private static T FallbackWithLog<T>(T fallbackValue, string fieldName, object rawValue)
        {
            Debug.WriteLine($"[MarketStockRules] Valor inválido em '{fieldName}' ({rawValue}); usando fallback ({fallbackValue}).");
            return fallbackValue;
        }

        private sealed class MarketStockRulesDto
        {
            public int RulesVersion { get; set; }
            public double MinCorrection { get; set; }
            public double MaxCorrection { get; set; }
            public MarketDealFactorsDto? DealFactors { get; set; }
            public double CheapRatio { get; set; }
            public double FairRatio { get; set; }
            public double MinMarkup { get; set; }
            public double MaxMarkup { get; set; }
            public double MinPriceRatio { get; set; }
            public double StaleFactor { get; set; }
            public MarketCountrySharesDto? CountryShares { get; set; }
            public MarketTierSharesDto? TierShares { get; set; }
            public Dictionary<string, string>? CategoryFallback { get; set; }
            public List<MarketStockGroupDto>? Groups { get; set; }
        }

        private sealed class MarketCountrySharesDto
        {
            public double Home { get; set; }
            public double Continent { get; set; }
            public double World { get; set; }
        }

        private sealed class MarketTierSharesDto
        {
            public double Tier1 { get; set; }
            public double Tier2 { get; set; }
            public double Tier3 { get; set; }
        }

        private sealed class MarketDealFactorsDto
        {
            public double Cheap { get; set; }
            public double Fair { get; set; }
            public double Expensive { get; set; }
        }

        private sealed class MarketStockGroupDto
        {
            public string? Id { get; set; }
            public double TargetPerModel { get; set; }
            public double SaleDays { get; set; }
            public double AnnualHours { get; set; }
            public double MaxAirframeHours { get; set; }
            public int? HomeMinimum { get; set; }
            public List<string>? Models { get; set; }
        }
    }
}
