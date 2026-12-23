using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Formato de matrícula de um país: <c>@</c> = letra, <c>#</c> = dígito.</summary>
    public sealed record RegistrationCountry(string Country, string Name, double Weight, IReadOnlyList<string> Patterns)
    {
        public string Generate(IRandomSource random)
        {
            // Sem I, O e Q, que se confundem com números
            const string letters = "ABCDEFGHJKLMNPRSTUVWXYZ";
            var text = new StringBuilder();
            foreach (char c in Patterns[Index(random, Patterns.Count)])
            {
                text.Append(c switch
                {
                    '@' => letters[Index(random, letters.Length)],
                    '#' => (char)('1' + Index(random, 9)),
                    _ => c
                });
            }
            return text.ToString();
        }

        public bool Matches(string? prefix) => prefix != null && Patterns.Any(p =>
            p.Length == prefix.Length && p.Zip(prefix).All(x => x.First switch
            {
                '@' => char.IsAsciiLetter(x.Second),
                '#' => char.IsAsciiDigit(x.Second),
                _ => char.ToUpperInvariant(x.Second) == x.First
            }));

        private static int Index(IRandomSource random, int count) =>
            Math.Clamp((int)(random.NextDouble() * count), 0, count - 1);
    }

    /// <summary>Taxa da troca de matrícula, em US$: valor fixo mais um percentual do preço do modelo novo.</summary>
    public sealed record RegistrationFee(double Base, double NewPricePercent)
    {
        public double For(double newPrice) => Math.Round(Base + Math.Max(0, newPrice) * NewPricePercent / 100.0);
    }

    /// <summary>Matrículas por país e distribuição dos anúncios do Mercado (<c>aircraft_registrations.json</c>).</summary>
    public sealed class AircraftRegistrations
    {
        private static readonly Lazy<AircraftRegistrations> _default = new(Load);
        public static AircraftRegistrations Default => _default.Value;

        private readonly Dictionary<string, RegistrationCountry> _byCountry;
        private readonly Dictionary<string, string> _modelCountries;

        public AircraftRegistrations(IEnumerable<RegistrationCountry> countries, IReadOnlyDictionary<string, string>? modelCountries = null,
            RegistrationFee? changeFee = null)
        {
            ChangeFee = changeFee ?? new RegistrationFee(500, 0.1);
            _byCountry = countries.ToDictionary(c => c.Country, StringComparer.OrdinalIgnoreCase);
            _modelCountries = new(modelCountries ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        }

        public RegistrationFee ChangeFee { get; }

        public IReadOnlyCollection<RegistrationCountry> Countries => _byCountry.Values;

        public RegistrationCountry? For(string? country) => country == null ? null : _byCountry.GetValueOrDefault(country);

        /// <summary>País onde o modelo é vendido, quando só existe em um (ex.: CAP-4 no Brasil).</summary>
        public string? CountryOfModel(string? model) => model == null ? null : _modelCountries.GetValueOrDefault(model);

        /// <summary>Sorteia pelo peso um dos países da lista.</summary>
        public RegistrationCountry? Pick(IEnumerable<string> available, IRandomSource random)
        {
            var options = available.Select(For).OfType<RegistrationCountry>().Where(c => c.Weight > 0).ToList();
            double roll = random.NextDouble() * options.Sum(c => c.Weight);
            foreach (var option in options)
            {
                roll -= option.Weight;
                if (roll < 0) return option;
            }
            return options.LastOrDefault();
        }

        public static AircraftRegistrations FromJson(string json)
        {
            var dto = JsonSerializer.Deserialize<Dto>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new JsonException("aircraft_registrations.json vazio");
            return new AircraftRegistrations(dto.Countries, dto.ModelCountries, dto.ChangeFee);
        }

        private static AircraftRegistrations Load()
        {
            const string file = "aircraft_registrations.json";
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "Data", file),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", file)
            };
            foreach (string path in candidates)
            {
                try
                {
                    if (File.Exists(path)) return FromJson(File.ReadAllText(path));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AircraftRegistrations] Falha ao ler '{path}': {ex.Message}");
                }
            }
            return new AircraftRegistrations(new[]
            {
                new RegistrationCountry("BR", "Brasil", 1, new[] { "PP-@@@", "PR-@@@", "PS-@@@", "PT-@@@" })
            });
        }

        private sealed record Dto(List<RegistrationCountry> Countries, Dictionary<string, string>? ModelCountries, RegistrationFee? ChangeFee);
    }
}
