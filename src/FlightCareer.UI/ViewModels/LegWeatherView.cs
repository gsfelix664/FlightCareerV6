namespace FlightCareer.UI.ViewModels
{
    public sealed record LegWeatherView(
        string Icao,
        string RawMetar,
        string Category,
        string CategoryColor,
        string WindText,
        string VisibilityText,
        string QnhText,
        string RunwayText);
}
