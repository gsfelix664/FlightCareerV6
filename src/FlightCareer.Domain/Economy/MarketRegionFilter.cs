using System;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Escopo geográfico do filtro de anúncios na tela do Mercado.</summary>
    public enum MarketRegion
    {
        All,
        HomeCountry,
        HomeContinent
    }

    /// <summary>Avalia se um anúncio pertence à região selecionada em relação ao país da base inicial do piloto.</summary>
    public static class MarketRegionFilter
    {
        public static bool Matches(MarketRegion region, string? country, string? baseCountry)
        {
            if (region == MarketRegion.All)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(baseCountry))
            {
                return false;
            }

            string normalizedCountry = country.Trim();
            string normalizedBase = baseCountry.Trim();

            // Inclui o país da base tanto em HomeCountry quanto em HomeContinent (mesmo se continente desconhecido).
            if (string.Equals(normalizedCountry, normalizedBase, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (region == MarketRegion.HomeCountry)
            {
                return false;
            }

            if (region == MarketRegion.HomeContinent)
            {
                string? baseContinent = MarketCountryPicker.Default.ContinentOf(normalizedBase);
                if (string.IsNullOrWhiteSpace(baseContinent))
                {
                    return false;
                }

                string? listingContinent = MarketCountryPicker.Default.ContinentOf(normalizedCountry);
                if (string.IsNullOrWhiteSpace(listingContinent))
                {
                    return false;
                }

                return string.Equals(listingContinent, baseContinent, StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }
    }
}
