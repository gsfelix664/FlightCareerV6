using System;
using System.Collections.Generic;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Replay;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record GroundSegment(DateTime StartUtc, DateTime EndUtc)
    {
        public bool Contains(DateTime utc) => utc >= StartUtc && utc <= EndUtc;
        public double DurationSeconds => Math.Max(0.0, (EndUtc - StartUtc).TotalSeconds);
    }

    public sealed record GroundSegmentSet(
        IReadOnlyList<GroundSegment> Taxi,
        IReadOnlyList<GroundSegment> Rollouts);

    /// <summary>
    /// Identifica trechos de táxi e rolagem de pouso completo na linha do tempo.
    /// </summary>
    public static class GroundSegments
    {
        private const double MinAirborneSeconds = 10.0;
        private const double PreTakeoffExcludeSeconds = 45.0;
        private const double TaxiMaxGroundSpeedKt = 30.0;
        private const double MinFullStopGroundSeconds = 30.0;
        private const double RolloutEndSpeedKt = 5.0;

        public static GroundSegmentSet Find(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            var tels = new List<(DateTime Utc, SimTelemetry Tel, bool Valid)>();
            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                tels.Add((e.Utc, tel, HasValidPosition(tel)));
            }

            var takeoffs = FindTakeoffs(tels);
            var taxi = FindTaxiSegments(tels, takeoffs);
            var rollouts = FindRollouts(timeline, tels);

            return new GroundSegmentSet(taxi, rollouts);
        }

        private static List<DateTime> FindTakeoffs(List<(DateTime Utc, SimTelemetry Tel, bool Valid)> tels)
        {
            var takeoffs = new List<DateTime>();
            bool seenValidGround = false;
            DateTime? airborneStartUtc = null;
            DateTime? lastAirborneUtc = null;

            foreach (var (utc, tel, valid) in tels)
            {
                if (!valid)
                {
                    if (airborneStartUtc.HasValue && lastAirborneUtc.HasValue &&
                        (lastAirborneUtc.Value - airborneStartUtc.Value).TotalSeconds >= MinAirborneSeconds)
                    {
                        takeoffs.Add(airborneStartUtc.Value);
                    }

                    seenValidGround = false;
                    airborneStartUtc = null;
                    lastAirborneUtc = null;
                    continue;
                }

                if (tel.IsOnGround)
                {
                    if (airborneStartUtc.HasValue)
                    {
                        if ((utc - airborneStartUtc.Value).TotalSeconds >= MinAirborneSeconds)
                        {
                            takeoffs.Add(airborneStartUtc.Value);
                        }

                        airborneStartUtc = null;
                        lastAirborneUtc = null;
                    }

                    seenValidGround = true;
                }
                else
                {
                    if (seenValidGround && !airborneStartUtc.HasValue)
                    {
                        airborneStartUtc = utc;
                    }

                    if (airborneStartUtc.HasValue)
                    {
                        lastAirborneUtc = utc;
                    }
                }
            }

            if (airborneStartUtc.HasValue && lastAirborneUtc.HasValue &&
                (lastAirborneUtc.Value - airborneStartUtc.Value).TotalSeconds >= MinAirborneSeconds)
            {
                takeoffs.Add(airborneStartUtc.Value);
            }

            return takeoffs;
        }

        private static List<GroundSegment> FindTaxiSegments(
            List<(DateTime Utc, SimTelemetry Tel, bool Valid)> tels,
            List<DateTime> takeoffs)
        {
            var taxi = new List<GroundSegment>();
            DateTime? segStart = null;
            DateTime segEnd = DateTime.MinValue;

            foreach (var (utc, tel, valid) in tels)
            {
                bool qualifies = valid &&
                                 tel.IsOnGround &&
                                 double.IsFinite(tel.GroundSpeed) &&
                                 tel.GroundSpeed <= TaxiMaxGroundSpeedKt &&
                                 !IsInPreTakeoffExclusion(utc, takeoffs);

                if (qualifies)
                {
                    segStart ??= utc;
                    segEnd = utc;
                }
                else if (segStart.HasValue)
                {
                    taxi.Add(new GroundSegment(segStart.Value, segEnd));
                    segStart = null;
                }
            }

            if (segStart.HasValue)
            {
                taxi.Add(new GroundSegment(segStart.Value, segEnd));
            }

            return taxi;
        }

        private static List<GroundSegment> FindRollouts(
            FlightTimeline timeline,
            List<(DateTime Utc, SimTelemetry Tel, bool Valid)> tels)
        {
            var touchdowns = TouchdownWindows.Find(timeline);
            var rollouts = new List<GroundSegment>();
            if (touchdowns.Count == 0 || tels.Count == 0)
            {
                return rollouts;
            }

            foreach (var td in touchdowns)
            {
                int i = 0;
                while (i < tels.Count && tels[i].Utc < td.TouchdownUtc)
                {
                    i++;
                }

                if (i >= tels.Count)
                {
                    continue;
                }

                DateTime groundEndUtc = td.TouchdownUtc;
                DateTime rolloutEndUtc = td.TouchdownUtc;
                bool rolloutEnded = false;

                for (int j = i; j < tels.Count; j++)
                {
                    if (!tels[j].Valid || !tels[j].Tel.IsOnGround)
                    {
                        break;
                    }

                    groundEndUtc = tels[j].Utc;

                    if (!rolloutEnded)
                    {
                        if (double.IsFinite(tels[j].Tel.GroundSpeed) && tels[j].Tel.GroundSpeed < RolloutEndSpeedKt)
                        {
                            rolloutEnded = true;
                        }
                        else
                        {
                            rolloutEndUtc = tels[j].Utc;
                        }
                    }
                }

                if ((groundEndUtc - td.TouchdownUtc).TotalSeconds >= MinFullStopGroundSeconds)
                {
                    rollouts.Add(new GroundSegment(td.TouchdownUtc, rolloutEndUtc));
                }
            }

            return rollouts;
        }

        private static bool IsInPreTakeoffExclusion(DateTime utc, List<DateTime> takeoffs)
        {
            for (int i = 0; i < takeoffs.Count; i++)
            {
                var takeoffUtc = takeoffs[i];
                if (utc >= takeoffUtc.AddSeconds(-PreTakeoffExcludeSeconds) && utc <= takeoffUtc)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Mesmo critério do <c>TouchdownWindows.HasValidPosition</c>.</summary>
        private static bool HasValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }
    }
}
