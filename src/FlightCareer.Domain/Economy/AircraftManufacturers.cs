using System;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Fabricante da aeronave a partir do nome do modelo no catálogo (<c>aircrafts.csv</c>).</summary>
    public static class AircraftManufacturers
    {
        public const string Unknown = "Não informado";

        // A ordem importa: o nome do fabricante no modelo vence os códigos curtos.
        private static readonly (string Key, string Manufacturer)[] Rules =
        {
            ("Cessna", "Cessna"),
            ("Beechcraft", "Beechcraft"),
            ("Piper", "Piper"),
            ("Diamond", "Diamond"),
            ("Cirrus", "Cirrus"),
            ("Pilatus", "Pilatus"),
            ("Robin", "Robin"),
            ("Flight Design", "Flight Design"),
            ("Boeing", "Boeing"),
            ("Airbus", "Airbus"),
            ("ATR", "ATR"),
            ("C172", "Cessna"),
            ("C208", "Cessna"),
            ("Corvalis", "Cessna"),
            ("PC-12", "Pilatus"),
            ("NXCub", "CubCrafters"),
            ("DHC-", "de Havilland Canada"),
            ("ES30", "Heart Aerospace"),
            ("TBM", "Daher"),
            ("CAP-4", "Cia. Aeronáutica Paulista"),
            ("A3", "Airbus"),
            ("A400M", "Airbus"),
            ("737", "Boeing"),
            ("747", "Boeing"),
            ("787", "Boeing"),
        };

        public static string Resolve(string? model)
        {
            if (string.IsNullOrWhiteSpace(model)) return Unknown;
            foreach (var (key, manufacturer) in Rules)
            {
                if (model.Contains(key, StringComparison.OrdinalIgnoreCase)) return manufacturer;
            }
            return Unknown;
        }
    }
}
