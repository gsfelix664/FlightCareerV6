using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Airports
{
    /// <summary>
    /// Aeroportos que a tradução do MSFS 2024 chama de "Aeroclube de Ushuaia" (nome do SAWO, na Argentina) (B-4).
    /// Nomes e cidades reais: OurAirports (<c>airports.csv</c>). Só age enquanto o texto errado estiver presente:
    /// se o simulador corrigir o nome, vale o do simulador.
    /// </summary>
    public static class AirportNameCorrections
    {
        private const string WrongText = "Ushuaia";

        private static readonly Dictionary<string, (string Name, string City)> Corrections =
            new(StringComparer.OrdinalIgnoreCase)
        {
            ["SDNY"] = ("Aeroclube de Nova Iguaçu", "Nova Iguaçu"),
            ["SNJO"] = ("Aeroclube da Paraíba", "João Pessoa"),
            ["SSAQ"] = ("Aeroclube de Passo Fundo", "Passo Fundo"),
        };

        public static string FixName(string? icao, string? name) =>
            IsWrong(icao, name, out var fix) ? fix.Name : name ?? string.Empty;

        public static string FixCity(string? icao, string? city) =>
            IsWrong(icao, city, out var fix) ? fix.City : city ?? string.Empty;

        private static bool IsWrong(string? icao, string? text, out (string Name, string City) fix)
        {
            fix = default;
            return text != null
                && text.Contains(WrongText, StringComparison.OrdinalIgnoreCase)
                && Corrections.TryGetValue(icao?.Trim() ?? string.Empty, out fix);
        }
    }
}
