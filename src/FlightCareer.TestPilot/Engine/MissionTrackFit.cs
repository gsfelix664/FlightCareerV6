using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Engine
{
    public static class MissionTrackFit
    {
        private static readonly HashSet<string> SpecialContractGenerators = new(StringComparer.OrdinalIgnoreCase)
        {
            "survey",
            "skydive",
            "multi_stop",
            "vfr_triangle",
            "round_trip",
            "stol_training",
            "check_flight",
            "ferry_permit",
            "patrol",
            "line_inspection",
            "traffic_orbit",
            "sar_pattern"
        };

        public static (bool Fits, string Reason) Evaluate(AppDbContext ctx, Mission m, IReadOnlyList<SimTelemetry> track)
        {
            ArgumentNullException.ThrowIfNull(ctx);
            ArgumentNullException.ThrowIfNull(m);
            ArgumentNullException.ThrowIfNull(track);

            return EvaluateCore(ctx, m, track, timestamps: null);
        }

        public static (bool Fits, string Reason) Evaluate(AppDbContext ctx, Mission m, IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> timedTrack)
        {
            ArgumentNullException.ThrowIfNull(ctx);
            ArgumentNullException.ThrowIfNull(m);
            ArgumentNullException.ThrowIfNull(timedTrack);

            var tels = new SimTelemetry[timedTrack.Count];
            var timestamps = new DateTime[timedTrack.Count];
            for (int i = 0; i < timedTrack.Count; i++)
            {
                timestamps[i] = timedTrack[i].Utc;
                tels[i] = timedTrack[i].Tel;
            }

            return EvaluateCore(ctx, m, tels, timestamps);
        }

        private static (bool Fits, string Reason) EvaluateCore(
            AppDbContext ctx,
            Mission m,
            IReadOnlyList<SimTelemetry> track,
            IReadOnlyList<DateTime>? timestamps)
        {
            var def = MissionCatalog.Shared.Get(m.SubId);
            string generator = def?.Generator ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(m.ContractData) && SpecialContractGenerators.Contains(generator))
            {
                return (false, $"Contrato especial ({generator}) não verificado pela trajetória");
            }

            var reasons = new List<string>();

            if (!string.IsNullOrWhiteSpace(m.OverflyWaypoints))
            {
                var parsedItems = OverflyWaypointCodec.Parse(m.OverflyWaypoints);
                var wpList = new List<OverflyPoint>();
                var requiredIdents = new List<string>();

                double originElev = 0.0;
                if (parsedItems.Any(i => !i.IsAirport))
                {
                    var originAirp = ctx.Airports.AsNoTracking().FirstOrDefault(a => a.ICAO == m.OriginICAO);
                    if (originAirp != null) originElev = originAirp.ElevationFt;
                }

                foreach (var item in parsedItems)
                {
                    if (!string.IsNullOrWhiteSpace(item.Ident))
                    {
                        requiredIdents.Add(item.Ident.Trim());
                    }

                    if (item.IsAirport)
                    {
                        var airp = ctx.Airports.AsNoTracking().FirstOrDefault(a => a.ICAO == item.Ident);
                        if (airp != null && !wpList.Any(p => p.Ident.Equals(airp.ICAO, StringComparison.OrdinalIgnoreCase)))
                        {
                            wpList.Add(new OverflyPoint(airp.ICAO, airp.Latitude, airp.Longitude, airp.ElevationFt, item.RadiusNm, item.MaxAglFt, item.MinAglFt));
                        }
                    }
                    else if (item.Lat.HasValue && item.Lon.HasValue)
                    {
                        if (!wpList.Any(p => p.Ident.Equals(item.Ident, StringComparison.OrdinalIgnoreCase)))
                        {
                            wpList.Add(new OverflyPoint(item.Ident, item.Lat.Value, item.Lon.Value, item.RefElevationFt ?? originElev, item.RadiusNm, item.MaxAglFt, item.MinAglFt));
                        }
                    }
                }

                if (requiredIdents.Count > 0 && wpList.Count < requiredIdents.Count)
                {
                    var missingCfg = requiredIdents.Where(id => !wpList.Any(p => p.Ident.Equals(id, StringComparison.OrdinalIgnoreCase)));
                    return (false, $"Ponto(s) de sobrevoo sem coordenadas: {string.Join(", ", missingCfg)}");
                }

                var tracker = new OverflyTracker();
                tracker.ConfigureWaypoints(wpList);

                for (int i = 0; i < track.Count; i++)
                {
                    var tel = track[i];
                    tracker.Update(tel.Latitude, tel.Longitude, tel.AltimeterAltitude);
                }

                var missing = wpList
                    .Where(p => !tracker.VisitedWaypoints.Contains(p.Ident))
                    .Select(p => p.Ident)
                    .ToList();

                if (missing.Count > 0)
                {
                    return (false, $"Sobrevoo não cumprido: {string.Join(", ", missing)}");
                }

                reasons.Add($"Sobrevoo cumprido ({wpList.Count}/{wpList.Count})");
            }

            if (m.RequiredTouchAndGoes > 0)
            {
                if (track.Count == 0)
                {
                    return (false, $"Trajetória vazia para {m.RequiredTouchAndGoes} TGL(s)");
                }

                var counter = new TouchAndGoCounter();
                counter.Reset(track[0].IsOnGround);

                double simSeconds = 0.0;
                for (int i = 0; i < track.Count; i++)
                {
                    var tel = track[i];
                    double simRate = tel.SimulationRate > 0.0 && double.IsFinite(tel.SimulationRate) ? tel.SimulationRate : 1.0;

                    if (i > 0)
                    {
                        double wallStep = timestamps != null
                            ? Math.Clamp((timestamps[i] - timestamps[i - 1]).TotalSeconds, 0.0, 5.0)
                            : 1.0;
                        simSeconds += wallStep * simRate;
                    }

                    counter.Update(tel.IsOnGround, tel.GroundSpeed, simSeconds);
                }

                if (counter.Count < m.RequiredTouchAndGoes)
                {
                    return (false, $"TGL insuficiente: {counter.Count}/{m.RequiredTouchAndGoes}");
                }

                reasons.Add($"{counter.Count}/{m.RequiredTouchAndGoes} TGL");
            }

            return reasons.Count == 0
                ? (true, "Sem sobrevoo nem TGL exigidos")
                : (true, string.Join(" + ", reasons));
        }
    }
}
