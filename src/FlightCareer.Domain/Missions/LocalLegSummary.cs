using System.Collections.Generic;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

/// <summary>Textos do roteiro para uma perna local que exige toque e arremetida (TGL).</summary>
public static class LocalLegSummary
{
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
                ? $"{wp.Ident} ({wp.FormatAltitudeBand()})"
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
