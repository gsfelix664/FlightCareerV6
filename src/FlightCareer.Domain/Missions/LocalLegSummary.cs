using System.Collections.Generic;
using System.Globalization;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

/// <summary>Textos do roteiro para uma perna local que exige toque e arremetida (TGL).</summary>
public static class LocalLegSummary
{
    private static readonly CultureInfo s_ptBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Verdadeiro quando, além dos TGL, a missão exige passar por uma área ou ponto.</summary>
    public static bool HasOverflyArea(Mission? mission) =>
        mission != null && OverflyWaypointCodec.Parse(mission.OverflyWaypoints).Count > 0;

    public static string RouteTag(Mission? mission) => HasOverflyArea(mission) ? "ÁREA + TGL" : "TGL";

    public static string TglAction(Mission? mission, string icao)
    {
        var waypoints = OverflyWaypointCodec.Parse(mission?.OverflyWaypoints);
        if (mission == null || waypoints.Count == 0)
            return $"↳ Circuito de Tráfego: Toque e Arremetida (TGL) em {icao}";

        var steps = new List<string>();
        foreach (var wp in waypoints)
        {
            steps.Add(wp.MinAglFt > 0
                ? string.Format(s_ptBr, "{0} ({1:N0} a {2:N0} ft acima da origem)", wp.Ident, wp.MinAglFt, wp.MaxAglFt)
                : wp.Ident);
        }

        if (mission.RequiredTouchAndGoes > 0)
        {
            steps.Add(mission.RequiredTouchAndGoes == 1
                ? "1 toque e arremetida"
                : $"{mission.RequiredTouchAndGoes} toques e arremetidas");
        }

        steps.Add($"pouso completo em {icao}");
        return "↳ " + string.Join(" → ", steps);
    }
}
