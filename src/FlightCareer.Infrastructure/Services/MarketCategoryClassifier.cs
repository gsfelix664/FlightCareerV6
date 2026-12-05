using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>
    /// Categoria do anúncio nos classificados ("Jato", "Turboélice", "Bimotor Pistão", "STOL / Utilitário",
    /// "Monomotor Pistão"). A fonte é o tipo de motor do perfil da aeronave (Data/aircraft/*.json);
    /// a velocidade de cruzeiro não serve (TBM 930 cruza a 330 kt e é turboélice; A400M também).
    /// </summary>
    public static class MarketCategoryClassifier
    {
        public const string Jet = "Jato";
        public const string Turboprop = "Turboélice";
        public const string PistonTwin = "Bimotor Pistão";
        public const string Stol = "STOL / Utilitário";
        public const string PistonSingle = "Monomotor Pistão";

        private static readonly Lazy<AircraftLimitResolver?> Resolver = new(() =>
        {
            try
            {
                return new AircraftLimitResolver(
                    new AircraftLimitCatalogLoader().LoadProfiles(),
                    new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MarketCategoryClassifier] Perfis de aeronave indisponíveis: {ex.Message}");
                return null;
            }
        });

        public static string Classify(AircraftType? type)
        {
            if (type == null) return PistonSingle;
            var resolver = Resolver.Value;
            var profile = resolver?.FindById(type.Model) ?? resolver?.FindProfile(type.Model, type.Model);
            return Classify(profile?.Features, type.Model, type.MinRunwayLength);
        }

        /// <summary>Lógica pura: tipo de motor primeiro; sem perfil, cai na heurística por nome.</summary>
        public static string Classify(IReadOnlyCollection<string>? features, string? model, int minRunwayFt)
        {
            var m = model?.ToUpperInvariant() ?? string.Empty;
            bool isStolName = m.Contains("X-CUB") || m.Contains("NXCUB") || m.Contains("SAVANNAH") || m.Contains("STOL");

            if (features != null && features.Count > 0)
            {
                bool Has(string f) => features.Contains(f, StringComparer.OrdinalIgnoreCase);
                if (Has(AircraftFeatures.Jet)) return Jet;
                if (Has(AircraftFeatures.Turboprop)) return Turboprop;
                if (Has(AircraftFeatures.MultiEngine)) return PistonTwin;
                if (isStolName || (minRunwayFt > 0 && minRunwayFt < 800)) return Stol;
                return PistonSingle;
            }

            // Sem perfil: por nome do modelo (nunca pela velocidade)
            if (m.Contains("CITATION") || m.Contains("A3") || m.Contains("737") || m.Contains("747") || m.Contains("787") || m.Contains("PC-24") || m.Contains("CJ4"))
                return Jet;
            if (m.Contains("KING AIR") || m.Contains("CARAVAN") || m.Contains("C208") || m.Contains("TBM") || m.Contains("PC-12")
                || m.Contains("ATR") || m.Contains("DHC-6") || m.Contains("A400") || m.Contains("SKYCOURIER"))
                return Turboprop;
            if (m.Contains("BARON") || m.Contains("SENECA") || m.Contains("DA62") || m.Contains("DUCHESS") || m.Contains("TITAN"))
                return PistonTwin;
            if (isStolName || (minRunwayFt > 0 && minRunwayFt < 800))
                return Stol;
            return PistonSingle;
        }
    }
}
