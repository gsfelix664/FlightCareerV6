using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Replay;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record TimeSegment(DateTime StartUtc, DateTime EndUtc, bool EndInclusive = true)
    {
        public bool Contains(DateTime utc) =>
            utc >= StartUtc && (EndInclusive ? utc <= EndUtc : utc < EndUtc);

        public double DurationSeconds => Math.Max(0.0, (EndUtc - StartUtc).TotalSeconds);
    }

    public sealed class FlapRecordingStats
    {
        private readonly Dictionary<int, List<double>> _leftSamples;
        private readonly Dictionary<int, List<double>> _rightSamples;

        internal FlapRecordingStats(
            int maxIndex,
            Dictionary<int, List<double>> leftSamples,
            Dictionary<int, List<double>> rightSamples)
        {
            MaxIndex = maxIndex;
            _leftSamples = leftSamples;
            _rightSamples = rightSamples;
        }

        public int MaxIndex { get; }

        public (double Left, double Right) GetTrailingEdgeMedians(int index)
        {
            double fallback = MaxIndex > 0 ? (double)index / MaxIndex : 0.0;
            double left = TryGetMedian(_leftSamples, index, out double l) ? l : fallback;
            double right = TryGetMedian(_rightSamples, index, out double r) ? r : fallback;
            return (left, right);
        }

        private static bool TryGetMedian(Dictionary<int, List<double>> map, int index, out double median)
        {
            if (!map.TryGetValue(index, out var list) || list.Count == 0)
            {
                median = 0.0;
                return false;
            }

            var sorted = list.ToArray();
            Array.Sort(sorted);
            int n = sorted.Length;
            median = (n % 2 == 1)
                ? sorted[n / 2]
                : (sorted[(n / 2) - 1] + sorted[n / 2]) * 0.5;
            return true;
        }
    }

    /// <summary>
    /// Helpers puros de detecção de fases e estatísticas de gravação para mutações de ambiente.
    /// </summary>
    public static class FlightPhases
    {
        private const double MinTakeoffAirborneSeconds = 10.0;
        private const double FallbackFlapWindowSeconds = 180.0;
        private const double FlapNonZeroEpsilon = 1e-6;

        /// <summary>Mesmo critério do <c>TouchdownWindows.HasValidPosition</c> / <c>GroundSegments.HasValidPosition</c>.</summary>
        public static bool HasValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }

        public static bool GetInitialPositionValidity(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            foreach (var e in timeline.Events)
            {
                if (e.Input is { Kind: "tel" })
                {
                    var tel = e.Input.As<SimTelemetry>();
                    return HasValidPosition(tel);
                }
            }

            return true;
        }

        public static DateTime? FindFirstValidTelUtc(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (HasValidPosition(tel))
                {
                    return e.Utc;
                }
            }

            return null;
        }

        public static DateTime? FindFirstTakeoffUtc(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            bool seenValidGround = false;
            DateTime? airborneStartUtc = null;
            DateTime? lastAirborneUtc = null;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel))
                {
                    if (airborneStartUtc.HasValue && lastAirborneUtc.HasValue &&
                        (lastAirborneUtc.Value - airborneStartUtc.Value).TotalSeconds >= MinTakeoffAirborneSeconds)
                    {
                        return airborneStartUtc.Value;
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
                        if ((e.Utc - airborneStartUtc.Value).TotalSeconds >= MinTakeoffAirborneSeconds)
                        {
                            return airborneStartUtc.Value;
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
                        airborneStartUtc = e.Utc;
                    }

                    if (airborneStartUtc.HasValue)
                    {
                        lastAirborneUtc = e.Utc;
                    }
                }
            }

            if (airborneStartUtc.HasValue && lastAirborneUtc.HasValue &&
                (lastAirborneUtc.Value - airborneStartUtc.Value).TotalSeconds >= MinTakeoffAirborneSeconds)
            {
                return airborneStartUtc.Value;
            }

            return TouchdownWindows.FindFirstAirborneInterval(timeline)?.TakeoffUtc;
        }

        public static DateTime? FindFinalTouchdownUtc(FlightTimeline timeline, GroundSegmentSet ground)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(ground);

            if (ground.Rollouts.Count > 0)
            {
                return ground.Rollouts[^1].StartUtc;
            }

            var tds = TouchdownWindows.Find(timeline);
            return tds.Count > 0 ? tds[^1].TouchdownUtc : null;
        }

        public static IReadOnlyList<TimeSegment> FindAirborneSegments(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            return FindValidTelSegments(timeline, static tel => !tel.IsOnGround);
        }

        public static IReadOnlyList<TimeSegment> FindEngineRunningSegments(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            return FindValidTelSegments(timeline, static tel => tel.IsEngineRunning);
        }

        private static IReadOnlyList<TimeSegment> FindValidTelSegments(
            FlightTimeline timeline,
            Func<SimTelemetry, bool> predicate)
        {
            var segments = new List<TimeSegment>();
            DateTime? segStart = null;
            DateTime segEnd = DateTime.MinValue;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                bool qualifies = HasValidPosition(tel) && predicate(tel);

                if (qualifies)
                {
                    segStart ??= e.Utc;
                    segEnd = e.Utc;
                }
                else if (segStart.HasValue)
                {
                    segments.Add(new TimeSegment(segStart.Value, segEnd));
                    segStart = null;
                }
            }

            if (segStart.HasValue)
            {
                segments.Add(new TimeSegment(segStart.Value, segEnd));
            }

            return segments;
        }

        public static TimeSegment? FindTakeoffFlapsWindow(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            DateTime? firstValidUtc = FindFirstValidTelUtc(timeline);
            DateTime? firstTakeoffUtc = FindFirstTakeoffUtc(timeline);
            if (!firstValidUtc.HasValue || !firstTakeoffUtc.HasValue)
            {
                return null;
            }

            bool extendedAtTakeoff = false;
            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel)) continue;

                if (e.Utc <= firstTakeoffUtc.Value)
                {
                    if (e.Utc == firstTakeoffUtc.Value)
                    {
                        extendedAtTakeoff = double.IsFinite(tel.FlapsHandlePercent) && tel.FlapsHandlePercent > FlapNonZeroEpsilon;
                    }
                    continue;
                }

                if (!extendedAtTakeoff)
                {
                    break;
                }

                if (!double.IsFinite(tel.FlapsHandlePercent) || tel.FlapsHandlePercent <= FlapNonZeroEpsilon)
                {
                    return new TimeSegment(firstValidUtc.Value, e.Utc, EndInclusive: false);
                }
            }

            return new TimeSegment(firstValidUtc.Value, firstTakeoffUtc.Value.AddSeconds(FallbackFlapWindowSeconds), EndInclusive: true);
        }

        public static TimeSegment? FindLandingFlapsWindow(FlightTimeline timeline, GroundSegmentSet ground)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(ground);

            if (ground.Rollouts.Count == 0)
            {
                return null;
            }

            DateTime? firstValidUtc = FindFirstValidTelUtc(timeline);
            var lastRollout = ground.Rollouts[^1];
            DateTime tdUtc = lastRollout.StartUtc;

            DateTime? lastExtendUtc = null;
            bool prevNonZero = false;

            foreach (var e in timeline.Events)
            {
                if (e.Utc >= tdUtc) break;
                if (e.Input is not { Kind: "tel" }) continue;

                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel))
                {
                    prevNonZero = false;
                    continue;
                }

                bool curNonZero = double.IsFinite(tel.FlapsHandlePercent) && tel.FlapsHandlePercent > FlapNonZeroEpsilon;
                if (!prevNonZero && curNonZero)
                {
                    lastExtendUtc = e.Utc;
                }
                prevNonZero = curNonZero;
            }

            DateTime startUtc = lastExtendUtc ?? tdUtc.AddSeconds(-FallbackFlapWindowSeconds);
            if (firstValidUtc.HasValue && startUtc < firstValidUtc.Value)
            {
                startUtc = firstValidUtc.Value;
            }

            return new TimeSegment(startUtc, lastRollout.EndUtc, EndInclusive: true);
        }

        public static FlapRecordingStats AnalyzeFlaps(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            bool posValid = GetInitialPositionValidity(timeline);
            bool sawHandleIndex = false;
            int maxObservedIndex = 0;
            var leftSamples = new Dictionary<int, List<double>>();
            var rightSamples = new Dictionary<int, List<double>>();

            foreach (var e in timeline.Events)
            {
                if (e.Input is { Kind: "tel" })
                {
                    var tel = e.Input.As<SimTelemetry>();
                    posValid = HasValidPosition(tel);
                    continue;
                }

                if (e.Frame == null || !posValid) continue;

                if (e.Frame.Values.TryGetValue("af-flaps-handle-index", out double rawIdx) && double.IsFinite(rawIdx))
                {
                    int idx = Math.Max(0, (int)Math.Round(rawIdx));
                    sawHandleIndex = true;
                    if (idx > maxObservedIndex)
                    {
                        maxObservedIndex = idx;
                    }

                    if (e.Frame.Values.TryGetValue("af-trailing-edge-flaps-left-percent", out double left) && double.IsFinite(left))
                    {
                        AddSample(leftSamples, idx, left);
                    }

                    if (e.Frame.Values.TryGetValue("af-trailing-edge-flaps-right-percent", out double right) && double.IsFinite(right))
                    {
                        AddSample(rightSamples, idx, right);
                    }
                }
            }

            int maxIndex = sawHandleIndex ? Math.Max(1, maxObservedIndex) : 3;
            return new FlapRecordingStats(maxIndex, leftSamples, rightSamples);
        }

        public static double ComputeLowPowerAirborneSeconds(FlightTimeline timeline, double maxThrottlePercent)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            double totalSec = 0.0;
            DateTime? prevValidUtc = null;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel))
                {
                    prevValidUtc = null;
                    continue;
                }

                if (prevValidUtc.HasValue && !tel.IsOnGround && tel.ThrottlePercent < maxThrottlePercent)
                {
                    double simRate = tel.SimulationRate > 0.0 ? tel.SimulationRate : 1.0;
                    totalSec += Math.Max(0.0, (e.Utc - prevValidUtc.Value).TotalSeconds) * simRate;
                }

                prevValidUtc = e.Utc;
            }

            return totalSec;
        }

        public static bool HasAnyCarbHeatAvailable(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            bool sawValidTel = false;
            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel)) continue;

                sawValidTel = true;
                if (tel.CarbHeatAvailable > 0.5)
                {
                    return true;
                }
            }

            return !sawValidTel;
        }

        private static void AddSample(Dictionary<int, List<double>> map, int index, double value)
        {
            if (!map.TryGetValue(index, out var list))
            {
                list = new List<double>();
                map[index] = list;
            }
            list.Add(value);
        }
    }
}
