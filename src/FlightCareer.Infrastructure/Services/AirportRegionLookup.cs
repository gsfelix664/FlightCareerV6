using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CsvHelper;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>
    /// Estado (UF) dos aeroportos, lido do <c>iso_region</c> do airports.csv, que não está no banco.
    /// Só vale quando a posição do CSV bate com a do banco (o mesmo código pode ser outro aeródromo no simulador).
    /// </summary>
    public class AirportRegionLookup
    {
        private static readonly HashSet<string> CountriesWithStates = new(StringComparer.OrdinalIgnoreCase) { "BR", "US", "CA", "AU", "MX" };

        private readonly string _csvFile;
        private readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

        public AirportRegionLookup(string? csvFile = null) =>
            _csvFile = csvFile ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CSV", "airports.csv");

        /// <summary>"Cidade/UF, país"; sem estado conhecido, "Cidade, país"; sem cidade, o código do aeroporto.</summary>
        public async Task<Dictionary<string, string>> DescribeAsync(IReadOnlyCollection<Airport> airports)
        {
            var missing = airports.Where(a => !_cache.ContainsKey(a.ICAO)).ToList();
            if (missing.Count > 0) await Task.Run(() => Load(missing));

            return airports.ToDictionary(
                a => a.ICAO,
                a => Format(a.City, _cache.GetValueOrDefault(a.ICAO), a.Country, a.DisplayIdent),
                StringComparer.OrdinalIgnoreCase);
        }

        public static string Format(string? city, string? region, string? country, string ident)
        {
            if (string.IsNullOrWhiteSpace(city)) return ident;
            string place = string.IsNullOrEmpty(region) ? city : $"{city}/{region}";
            return string.IsNullOrWhiteSpace(country) ? place : $"{place}, {country}";
        }

        /// <summary>"BR-SP" → "SP", só nos países em que a sigla do estado é de uso comum; nos outros (ex.: "GB-ENG") → null.</summary>
        public static string? RegionCode(string? isoRegion)
        {
            int dash = isoRegion?.IndexOf('-') ?? -1;
            if (dash < 0 || !CountriesWithStates.Contains(isoRegion![..dash])) return null;
            string code = isoRegion![(dash + 1)..].Trim();
            return code.Length is 2 or 3 && code.All(char.IsAsciiLetter) ? code.ToUpperInvariant() : null;
        }

        private void Load(List<Airport> airports)
        {
            var pending = airports.ToDictionary(a => a.ICAO, StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(_csvFile))
                {
                    using var reader = new StreamReader(_csvFile);
                    using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
                    csv.Read();
                    csv.ReadHeader();
                    while (pending.Count > 0 && csv.Read())
                    {
                        string ident = csv.GetField("ident")?.Trim() ?? string.Empty;
                        if (!pending.Remove(ident, out var airport)) continue;

                        bool samePlace =
                            double.TryParse(csv.GetField("latitude_deg"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                            double.TryParse(csv.GetField("longitude_deg"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon) &&
                            DataSeeder.IsSameAirportPosition(lat, lon, airport.Latitude, airport.Longitude);
                        _cache[airport.ICAO] = samePlace ? RegionCode(csv.GetField("iso_region")) : null;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AirportRegionLookup] Erro ao ler os estados do airports.csv: {ex.Message}");
            }

            foreach (string icao in pending.Keys) _cache[icao] = null;
        }
    }
}
