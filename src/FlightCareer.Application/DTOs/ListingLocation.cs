namespace FlightCareer.Application.DTOs
{
    /// <summary>Onde está o avião de um anúncio do Mercado.</summary>
    public sealed record ListingLocation(string Icao, string Ident, string Text, double Latitude, double Longitude, string Country);
}
