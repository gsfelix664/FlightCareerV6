using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Sorteia o país de um anúncio NPC favorecendo o país da base inicial do piloto,
    /// depois o mesmo continente (via <c>country_continents.json</c>) e depois o resto do mundo.
    /// </summary>
    public sealed class MarketCountryPicker
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<MarketCountryPicker> _default = new(LoadDefault);
        public static MarketCountryPicker Default => _default.Value;

        private readonly Dictionary<string, string> _continentByCountry;

        public MarketCountryPicker(IReadOnlyDictionary<string, string> continentByCountry)
        {
            _continentByCountry = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in continentByCountry)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                {
                    _continentByCountry[kv.Key.Trim()] = kv.Value.Trim();
                }
            }
        }

        public string? ContinentOf(string? country) =>
            string.IsNullOrWhiteSpace(country) ? null : _continentByCountry.GetValueOrDefault(country.Trim());

        public static MarketCountryPicker LoadDefault() => Load(null);

        public static MarketCountryPicker Load(string? directory = null)
        {
            const string file = "country_continents.json";
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, file) }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", file),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", file),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", file),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", file)
                };

            foreach (var path in candidates)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        return FromJson(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[MarketCountryPicker] Falha ao ler '{path}': {ex.Message}");
                }
            }

            Debug.WriteLine("[MarketCountryPicker] country_continents.json não encontrado; usando tabela vazia.");
            return new MarketCountryPicker(new Dictionary<string, string>());
        }

        public static MarketCountryPicker FromJson(string json)
        {
            CountryContinentsDto? dto;
            try
            {
                dto = JsonSerializer.Deserialize<CountryContinentsDto>(json, JsonOpts);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MarketCountryPicker] JSON inválido: {ex.Message}. Usando tabela vazia.");
                return new MarketCountryPicker(new Dictionary<string, string>());
            }

            if (dto?.Continents == null)
            {
                Debug.WriteLine("[MarketCountryPicker] country_continents.json vazio ou sem bloco 'continents'; usando tabela vazia.");
                return new MarketCountryPicker(new Dictionary<string, string>());
            }

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (continent, countries) in dto.Continents)
            {
                if (string.IsNullOrWhiteSpace(continent) || countries == null) continue;
                string normalizedContinent = continent.Trim();
                foreach (var country in countries)
                {
                    if (string.IsNullOrWhiteSpace(country)) continue;
                    map.TryAdd(country.Trim(), normalizedContinent);
                }
            }

            return new MarketCountryPicker(map);
        }

        public static RegistrationCountry? Pick(
            IEnumerable<string> available,
            string? baseCountry,
            AircraftRegistrations registrations,
            MarketCountryShares shares,
            IRandomSource random) =>
            Default.PickCountry(available, baseCountry, registrations, shares, random);

        public RegistrationCountry? PickCountry(
            IEnumerable<string> available,
            string? baseCountry,
            AircraftRegistrations registrations,
            MarketCountryShares shares,
            IRandomSource random)
        {
            if (string.IsNullOrWhiteSpace(baseCountry))
            {
                return registrations.Pick(available, random);
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var validCountries = new List<RegistrationCountry>();
            foreach (var code in available)
            {
                if (registrations.For(code) is { Weight: > 0 } country && seen.Add(country.Country))
                {
                    validCountries.Add(country);
                }
            }

            if (validCountries.Count == 0)
            {
                return null;
            }

            string normalizedBase = baseCountry.Trim();
            string? baseContinent = ContinentOf(normalizedBase);

            var homeGroup = new List<string>();
            var continentGroup = new List<string>();
            var worldGroup = new List<string>();

            foreach (var country in validCountries)
            {
                if (string.Equals(country.Country, normalizedBase, StringComparison.OrdinalIgnoreCase))
                {
                    homeGroup.Add(country.Country);
                }
                else if (baseContinent != null &&
                         string.Equals(ContinentOf(country.Country), baseContinent, StringComparison.OrdinalIgnoreCase))
                {
                    continentGroup.Add(country.Country);
                }
                else
                {
                    worldGroup.Add(country.Country);
                }
            }

            var activeGroups = new List<(List<string> Group, double Share)>(3);
            if (homeGroup.Count > 0 && double.IsFinite(shares.Home) && shares.Home > 0.0)
                activeGroups.Add((homeGroup, shares.Home));
            if (continentGroup.Count > 0 && double.IsFinite(shares.Continent) && shares.Continent > 0.0)
                activeGroups.Add((continentGroup, shares.Continent));
            if (worldGroup.Count > 0 && double.IsFinite(shares.World) && shares.World > 0.0)
                activeGroups.Add((worldGroup, shares.World));

            double totalShare = activeGroups.Sum(g => g.Share);
            if (activeGroups.Count == 0 || !double.IsFinite(totalShare) || totalShare <= 0.0)
            {
                return registrations.Pick(available, random);
            }

            double roll = random.NextDouble() * totalShare;
            List<string> chosen = activeGroups[^1].Group;
            foreach (var (group, weight) in activeGroups)
            {
                roll -= weight;
                if (roll < 0)
                {
                    chosen = group;
                    break;
                }
            }

            return registrations.Pick(chosen, random);
        }

        private sealed class CountryContinentsDto
        {
            public Dictionary<string, List<string>>? Continents { get; set; }
        }
    }
}
