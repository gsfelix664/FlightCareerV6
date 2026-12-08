using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record MutationResult(
        FlightTimeline Timeline,
        IReadOnlyList<string> ScenarioLog,
        IReadOnlyList<string> ActiveMutationDescriptions,
        RouteScenario? Route = null);

    /// <summary>
    /// Aplica mutações determinísticas a uma linha do tempo e devolve uma linha do tempo reconstruída.
    /// </summary>
    public static class TimelineMutator
    {
        private const double TaxiSpeedCapKt = 38.0;
        private const double MaxBrakePosition = 32767.0;
        private const double MinSkidBrakePosition = 0.5 * MaxBrakePosition;
        private const double SkidMinGroundSpeedKt = 12.0;
        private const double TaxiPulseMinGroundSpeedKt = 5.0;
        private const double CarbIceSampleMinC = -10.0;
        private const double CarbIceSampleMaxC = 2.0;
        private const double CarbHeatNeedMarginC = 5.0;
        private const int CarbHeatRandomMinBlocks = 1;
        private const int CarbHeatRandomMaxBlocks = 4;
        private const double CarbHeatRandomMinDurationSec = 20.0;
        private const double CarbHeatRandomMaxDurationSec = 120.0;
        private const double MinAirborneCloudBlocksSeconds = 20.0;
        private const double MinCruiseCloudAirborneSeconds = 30.0;
        private const double CruiseCloudStartFraction = 0.10;
        private const double CruiseCloudEndFraction = 0.90;
        private static readonly string[] GroundSpeedFrameKeys = { "ground-velocity", "gps-ground-speed", "ctx-ground-velocity" };
        private static readonly string[] CarbHeatModes = { "on", "off", "random", "need" };
        private static readonly Lazy<CarbIcingSettings> CarbIcingConfig = new(() => ComponentCatalog.LoadDefault().CarbIcing);

        internal static readonly JsonSerializerOptions JsonOpts = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private sealed record LightFlags(bool Landing, bool Taxi, bool Beacon, bool Strobe, bool Nav);

        private sealed record FlapPlan(
            int TargetIndex,
            int MaxIndex,
            double LeftTrailingEdge,
            double RightTrailingEdge,
            TimeSegment? Window);

        private sealed record GustBlock(DateTime StartUtc, DateTime EndUtc, double WindKt);

        private sealed class WeatherPlan
        {
            public WeatherPlan(
                WeatherPresetSpec preset,
                double baseWindKt,
                double windDirDeg,
                double? targetTempC,
                double? targetVisM,
                IReadOnlyList<GustBlock> gustSchedule,
                IReadOnlyList<TimeSegment> cloudBlocks,
                double iceCeilingPct)
            {
                Preset = preset;
                BaseWindKt = baseWindKt;
                WindDirDeg = windDirDeg;
                TargetTempC = targetTempC;
                TargetVisM = targetVisM;
                GustSchedule = gustSchedule;
                CloudBlocks = cloudBlocks;
                IceCeilingPct = iceCeilingPct;
            }

            public WeatherPresetSpec Preset { get; }
            public double BaseWindKt { get; }
            public double WindDirDeg { get; }
            public double? TargetTempC { get; }
            public double? TargetVisM { get; }
            public IReadOnlyList<GustBlock> GustSchedule { get; }
            public IReadOnlyList<TimeSegment> CloudBlocks { get; }
            public double IceCeilingPct { get; }

            public double GetWindAt(DateTime utc)
            {
                if (GustSchedule.Count == 0)
                {
                    return BaseWindKt;
                }

                int lo = 0;
                int hi = GustSchedule.Count - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) / 2);
                    var b = GustSchedule[mid];
                    if (utc < b.StartUtc)
                    {
                        hi = mid - 1;
                    }
                    else if (utc >= b.EndUtc)
                    {
                        lo = mid + 1;
                    }
                    else
                    {
                        return b.WindKt;
                    }
                }

                return GustSchedule[^1].WindKt;
            }

            public bool IsInCloudAt(DateTime utc, bool isOnGround)
            {
                return Preset.CloudMode switch
                {
                    WeatherCloudMode.None => false,
                    WeatherCloudMode.AirborneBlocks or WeatherCloudMode.CruiseBlocks =>
                        !isOnGround && InAnyTimeSegment(utc, CloudBlocks),
                    WeatherCloudMode.FogTakeoffAndApproach => InAnyTimeSegment(utc, CloudBlocks),
                    _ => false
                };
            }
        }

        private sealed class ResolvedMutation
        {
            public ResolvedMutation(
                MutationKind kind,
                double effectiveValue,
                IReadOnlyList<TouchdownWindow> windows,
                DateTime cutUtc,
                string description,
                IReadOnlyList<GroundSegment>? segments = null,
                GroundSegment? skidSegment = null,
                LightFlags? lights = null,
                FlapPlan? flaps = null,
                string? carbHeatMode = null,
                IReadOnlyList<TimeSegment>? timeSegments = null,
                WeatherPlan? weather = null)
            {
                Kind = kind;
                EffectiveValue = effectiveValue;
                Windows = windows;
                CutUtc = cutUtc;
                Description = description;
                Segments = segments ?? Array.Empty<GroundSegment>();
                SkidSegment = skidSegment;
                Lights = lights;
                Flaps = flaps;
                CarbHeatMode = carbHeatMode;
                TimeSegments = timeSegments ?? Array.Empty<TimeSegment>();
                Weather = weather;
            }

            public MutationKind Kind { get; }
            public double EffectiveValue { get; }
            public IReadOnlyList<TouchdownWindow> Windows { get; }
            public DateTime CutUtc { get; }
            public string Description { get; }
            public IReadOnlyList<GroundSegment> Segments { get; }
            public GroundSegment? SkidSegment { get; set; }
            public LightFlags? Lights { get; }
            public FlapPlan? Flaps { get; }
            public string? CarbHeatMode { get; }
            public IReadOnlyList<TimeSegment> TimeSegments { get; }
            public WeatherPlan? Weather { get; }
        }

        private sealed class ApplyState
        {
            public bool IsCurrentPositionValid { get; set; } = true;
            public bool LastTelOnGround { get; set; } = true;
            public double LastTelSimRate { get; set; } = 1.0;
            public bool LastTelLowPowerAirborne { get; set; }
            public bool LastCarbHeatNeedOn { get; set; }
            public double LastAmbientTempDelta { get; set; }
            public DateTime? LastIceUtc { get; set; }
            public double CurrentIcePct { get; set; }
            public bool SawSteerKeyInTaxi { get; set; }
            public bool LoggedTdTaxiOverlap { get; set; }

            public void AdvanceIce(
                DateTime utc,
                bool inCloud,
                double simRate,
                double ceilingPct,
                double climbPctPerMin,
                double meltPctPerMin)
            {
                if (!LastIceUtc.HasValue)
                {
                    LastIceUtc = utc;
                    return;
                }

                if (utc <= LastIceUtc.Value)
                {
                    return;
                }

                double rate = simRate > 0.0 ? simRate : 1.0;
                double dtMin = (utc - LastIceUtc.Value).TotalSeconds * rate / 60.0;
                CurrentIcePct = inCloud
                    ? Math.Min(ceilingPct, CurrentIcePct + (climbPctPerMin * dtMin))
                    : Math.Max(0.0, CurrentIcePct - (meltPctPerMin * dtMin));
                LastIceUtc = utc;
            }
        }

        public static MutationResult Apply(
            FlightTimeline timeline,
            IReadOnlyList<MutationItem> mutations,
            IRandomSource rng,
            MutationContext? context = null)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(mutations);
            ArgumentNullException.ThrowIfNull(rng);

            if (mutations.Count == 0)
            {
                return new MutationResult(timeline, Array.Empty<string>(), Array.Empty<string>());
            }

            var standardMutations = new List<MutationItem>(mutations.Count);
            var routeMutations = new List<MutationItem>();
            foreach (var m in mutations)
            {
                if (m.Kind is MutationKind.Divert or MutationKind.OffField or MutationKind.StopGo or MutationKind.GroundFuel)
                {
                    routeMutations.Add(m);
                }
                else
                {
                    standardMutations.Add(m);
                }
            }

            var scenarioLog = new List<string>();
            var activeDescriptions = new List<string>();
            var workingTimeline = timeline;

            if (standardMutations.Count > 0)
            {
                var touchdowns = TouchdownWindows.Find(workingTimeline);
                var ground = GroundSegments.Find(workingTimeline);
                var flapStats = FlightPhases.AnalyzeFlaps(workingTimeline);
                var resolved = new List<ResolvedMutation>(standardMutations.Count);

                foreach (var item in standardMutations)
                {
                    var r = ResolveMutation(item, workingTimeline, touchdowns, ground, flapStats, rng, scenarioLog);
                    resolved.Add(r);
                    scenarioLog.Add($"mutate: {r.Description}");
                    activeDescriptions.Add(r.Description);
                }

                ResolveSkidSegments(workingTimeline, ground, resolved, scenarioLog);

                var executionOrder = resolved
                    .OrderBy(m => GetApplicationPriority(m.Kind))
                    .ToList();

                var state = new ApplyState
                {
                    IsCurrentPositionValid = FlightPhases.GetInitialPositionValidity(workingTimeline)
                };
                var newInputs = new List<SimInputEntry>();
                var newFrames = new List<SensorFrame>();

                foreach (var evt in workingTimeline.Events)
                {
                    if (evt.Input != null)
                    {
                        newInputs.Add(MutateInput(evt.Input, evt.Utc, executionOrder, state, scenarioLog));
                    }
                    else if (evt.Frame != null)
                    {
                        newFrames.Add(MutateFrame(evt.Frame, evt.Utc, executionOrder, state));
                    }
                }

                if (resolved.Any(m => m.Kind == MutationKind.Steer && m.Segments.Count > 0) && !state.SawSteerKeyInTaxi)
                {
                    scenarioLog.Add("aviso: steer sem gear-steer-angle-pct no REC");
                }

                workingTimeline = FlightTimeline.Build(newInputs, newFrames);
            }

            RouteScenario? routeScenario = null;
            if (routeMutations.Count > 0)
            {
                var routeOutcome = RouteMutations.Apply(workingTimeline, routeMutations, rng, context);
                workingTimeline = routeOutcome.Timeline;
                scenarioLog.AddRange(routeOutcome.ScenarioLog);
                activeDescriptions.AddRange(routeOutcome.AppliedDescriptions);
                if (routeOutcome.Route.HasAny)
                {
                    routeScenario = routeOutcome.Route;
                }
            }

            return new MutationResult(workingTimeline, scenarioLog, activeDescriptions, routeScenario);
        }

        private static ResolvedMutation ResolveMutation(
            MutationItem item,
            FlightTimeline timeline,
            IReadOnlyList<TouchdownWindow> touchdowns,
            GroundSegmentSet ground,
            FlapRecordingStats flapStats,
            IRandomSource rng,
            List<string> scenarioLog)
        {
            var inv = CultureInfo.InvariantCulture;
            IReadOnlyList<TouchdownWindow> windows = touchdowns;
            string tdSuffix = item.TouchdownIndex.HasValue ? $"@{item.TouchdownIndex.Value}" : string.Empty;

            if (item.TouchdownIndex.HasValue)
            {
                int target = item.TouchdownIndex.Value;
                var match = touchdowns.Where(w => w.Index == target).ToList();
                windows = match;
                if (match.Count == 0)
                {
                    scenarioLog.Add($"aviso: toque @{target} não encontrado (total de toques={touchdowns.Count})");
                }
            }

            switch (item.Kind)
            {
                case MutationKind.Vs:
                {
                    bool sampled = !item.Value.HasValue;
                    double k = item.Value ?? Math.Round(1.5 + rng.NextDouble() * 2.5, 2);
                    string desc = string.Create(inv, $"vs={k:G}{tdSuffix}{(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.Vs, k, windows, DateTime.MinValue, desc);
                }
                case MutationKind.G:
                {
                    bool sampled = !item.Value.HasValue;
                    double k = item.Value ?? Math.Round(1.5 + rng.NextDouble() * 1.5, 2);
                    string desc = string.Create(inv, $"g={k:G}{tdSuffix}{(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.G, k, windows, DateTime.MinValue, desc);
                }
                case MutationKind.Bank:
                {
                    bool sampled = !item.Value.HasValue;
                    double deg = item.Value ?? Math.Round(5.0 + rng.NextDouble() * 20.0, 1);
                    string desc = string.Create(inv, $"bank={deg:G}{tdSuffix}{(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.Bank, deg, windows, DateTime.MinValue, desc);
                }
                case MutationKind.TdSpeed:
                {
                    bool sampled = !item.Value.HasValue;
                    double delta = item.Value ?? Math.Round(-15.0 + rng.NextDouble() * 40.0, 1);
                    string desc = string.Create(inv, $"tdspeed={delta:G}{tdSuffix}{(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.TdSpeed, delta, windows, DateTime.MinValue, desc);
                }
                case MutationKind.NoFlaps:
                    return new ResolvedMutation(MutationKind.NoFlaps, 0.0, Array.Empty<TouchdownWindow>(), DateTime.MinValue, "noflaps");
                case MutationKind.NoLights:
                    return new ResolvedMutation(MutationKind.NoLights, 0.0, Array.Empty<TouchdownWindow>(), DateTime.MinValue, "nolights");
                case MutationKind.EngCut:
                {
                    bool sampled = !item.Value.HasValue;
                    double offset = item.Value ?? TouchdownWindows.SampleCruiseOffsetSeconds(timeline, rng);
                    DateTime cutUtc = timeline.StartUtc.AddSeconds(offset);
                    string desc = string.Create(inv, $"engcut={offset:G}s{(sampled ? " (sorteado no cruzeiro)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.EngCut, offset, Array.Empty<TouchdownWindow>(), cutUtc, desc);
                }
                case MutationKind.TaxiSpeed:
                {
                    bool sampled = !item.Value.HasValue;
                    double k = item.Value ?? Math.Round(0.5 + rng.NextDouble() * 2.5, 2);
                    string desc = string.Create(inv, $"taxispeed={k:G}{(sampled ? " (sorteado)" : string.Empty)}");
                    if (ground.Taxi.Count == 0)
                    {
                        scenarioLog.Add("aviso: taxispeed sem trecho de solo");
                    }
                    return new ResolvedMutation(MutationKind.TaxiSpeed, k, Array.Empty<TouchdownWindow>(), DateTime.MinValue, desc, ground.Taxi);
                }
                case MutationKind.Steer:
                {
                    bool sampled = !item.Value.HasValue;
                    double k = item.Value ?? Math.Round(0.5 + rng.NextDouble() * 1.5, 2);
                    string desc = string.Create(inv, $"steer={k:G}{(sampled ? " (sorteado)" : string.Empty)}");
                    if (ground.Taxi.Count == 0)
                    {
                        scenarioLog.Add("aviso: steer sem trecho de solo");
                    }
                    return new ResolvedMutation(MutationKind.Steer, k, Array.Empty<TouchdownWindow>(), DateTime.MinValue, desc, ground.Taxi);
                }
                case MutationKind.Brakes:
                {
                    bool sampled = !item.Value.HasValue;
                    double f = item.Value ?? Math.Round(rng.NextDouble(), 2);
                    int targetPulses = Math.Min(3, (int)Math.Floor(rng.NextDouble() * 4.0));
                    var movingTaxi = FindMovingTaxiSegments(timeline, ground);
                    var pulses = SampleTaxiPulses(movingTaxi, targetPulses, rng);

                    int n = ground.Rollouts.Count;
                    int m = pulses.Count;
                    if (n == 0 && movingTaxi.Count == 0)
                    {
                        scenarioLog.Add("aviso: brakes sem trecho de solo");
                    }

                    var allSegments = new List<GroundSegment>(n + m);
                    allSegments.AddRange(ground.Rollouts);
                    allSegments.AddRange(pulses);

                    string desc = string.Create(inv, $"brakes={f:G} (rolagem {n}, pulsos {m}){(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.Brakes, f, Array.Empty<TouchdownWindow>(), DateTime.MinValue, desc, allSegments);
                }
                case MutationKind.Skid:
                {
                    bool sampled = !item.Value.HasValue;
                    double s = item.Value ?? Math.Round(1.0 + rng.NextDouble() * 7.0, 1);
                    string desc = string.Create(inv, $"skid={s:G}s{(sampled ? " (sorteado)" : string.Empty)}");
                    if (ground.Rollouts.Count == 0)
                    {
                        scenarioLog.Add("aviso: skid sem trecho de solo");
                    }
                    return new ResolvedMutation(MutationKind.Skid, s, Array.Empty<TouchdownWindow>(), DateTime.MinValue, desc);
                }
                case MutationKind.Lights:
                    return ResolveLights(item, rng);
                case MutationKind.TakeoffFlaps:
                    return ResolveFlaps(MutationKind.TakeoffFlaps, "toflaps", item, timeline, ground, flapStats, rng, scenarioLog);
                case MutationKind.LandingFlaps:
                    return ResolveFlaps(MutationKind.LandingFlaps, "ldgflaps", item, timeline, ground, flapStats, rng, scenarioLog);
                case MutationKind.CarbHeat:
                    return ResolveCarbHeat(item, timeline, rng, scenarioLog);
                case MutationKind.CarbIce:
                {
                    bool sampled = !item.Value.HasValue;
                    double tempC = item.Value ?? Math.Round(CarbIceSampleMinC + rng.NextDouble() * (CarbIceSampleMaxC - CarbIceSampleMinC), 1);
                    int lowPowerSec = (int)Math.Round(FlightPhases.ComputeLowPowerAirborneSeconds(timeline, CarbIcingConfig.Value.MaxThrottlePercent));
                    string desc = string.Create(inv, $"carbice={tempC:G} ({lowPowerSec} s em baixa potência){(sampled ? " (sorteado)" : string.Empty)}");
                    return new ResolvedMutation(MutationKind.CarbIce, tempC, Array.Empty<TouchdownWindow>(), DateTime.MinValue, desc);
                }
                case MutationKind.Weather:
                    return ResolveWeather(item, timeline, ground, rng);
                default:
                    throw new ArgumentOutOfRangeException(nameof(item));
            }
        }

        private static List<GroundSegment> FindMovingTaxiSegments(FlightTimeline timeline, GroundSegmentSet ground)
        {
            var result = new List<GroundSegment>();
            if (ground.Taxi.Count == 0)
            {
                return result;
            }

            DateTime? segStart = null;
            DateTime segEnd = DateTime.MinValue;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                bool qualifies = InAnySegment(e.Utc, ground.Taxi) &&
                                 !InAnySegment(e.Utc, ground.Rollouts) &&
                                 double.IsFinite(tel.GroundSpeed) &&
                                 tel.GroundSpeed > TaxiPulseMinGroundSpeedKt;

                if (qualifies)
                {
                    segStart ??= e.Utc;
                    segEnd = e.Utc;
                }
                else if (segStart.HasValue)
                {
                    result.Add(new GroundSegment(segStart.Value, segEnd));
                    segStart = null;
                }
            }

            if (segStart.HasValue)
            {
                result.Add(new GroundSegment(segStart.Value, segEnd));
            }

            return result;
        }

        private static List<GroundSegment> SampleTaxiPulses(
            List<GroundSegment> movingTaxi,
            int targetCount,
            IRandomSource rng)
        {
            var pulses = new List<GroundSegment>();
            if (targetCount <= 0 || movingTaxi.Count == 0)
            {
                return pulses;
            }

            var eligible = movingTaxi.Where(s => s.DurationSeconds >= 2.0).ToList();
            if (eligible.Count == 0)
            {
                return pulses;
            }

            double totalDur = eligible.Sum(s => s.DurationSeconds);
            double slotSpan = totalDur / targetCount;
            if (slotSpan < 2.0)
            {
                targetCount = Math.Max(1, (int)Math.Floor(totalDur / 2.0));
                slotSpan = totalDur / targetCount;
            }

            for (int i = 0; i < targetCount; i++)
            {
                double desiredDur = Math.Round(2.0 + rng.NextDouble() * 3.0, 1);
                double slotStartGlobal = i * slotSpan;
                double slotEndGlobal = (i + 1) * slotSpan;
                double maxAllowedDur = Math.Max(2.0, slotEndGlobal - slotStartGlobal);
                double dur = Math.Min(desiredDur, maxAllowedDur);
                double slack = Math.Max(0.0, (slotEndGlobal - slotStartGlobal) - dur);
                double globalStart = slotStartGlobal + slack * rng.NextDouble();

                if (TryMapGlobalToSegment(eligible, globalStart, dur, out var pulse))
                {
                    pulses.Add(pulse);
                }
            }

            return pulses;
        }

        private static bool TryMapGlobalToSegment(
            List<GroundSegment> segments,
            double globalStart,
            double desiredDur,
            out GroundSegment pulse)
        {
            double cursor = 0.0;
            foreach (var seg in segments)
            {
                double len = seg.DurationSeconds;
                if (globalStart <= cursor + len)
                {
                    double localStart = Math.Max(0.0, globalStart - cursor);
                    double available = len - localStart;
                    if (available < 2.0)
                    {
                        if (len >= 2.0)
                        {
                            localStart = Math.Max(0.0, len - Math.Min(desiredDur, len));
                            available = len - localStart;
                        }
                        else
                        {
                            pulse = default!;
                            return false;
                        }
                    }

                    double actualDur = Math.Min(desiredDur, available);
                    var startUtc = seg.StartUtc.AddSeconds(localStart);
                    var endUtc = startUtc.AddSeconds(actualDur);
                    pulse = new GroundSegment(startUtc, endUtc);
                    return true;
                }

                cursor += len;
            }

            pulse = default!;
            return false;
        }

        private static void ResolveSkidSegments(
            FlightTimeline timeline,
            GroundSegmentSet ground,
            List<ResolvedMutation> resolved,
            List<string> scenarioLog)
        {
            if (ground.Rollouts.Count == 0)
            {
                return;
            }

            var inv = CultureInfo.InvariantCulture;
            var lastRollout = ground.Rollouts[^1];
            var taxiSpeedFactors = resolved
                .Where(m => m.Kind == MutationKind.TaxiSpeed)
                .ToList();

            foreach (var skid in resolved)
            {
                if (skid.Kind != MutationKind.Skid) continue;

                double targetSec = skid.EffectiveValue;
                double accumSec = 0.0;
                DateTime? skidStartUtc = null;
                DateTime skidEndUtc = DateTime.MinValue;
                DateTime? prevQualifyingTelUtc = null;

                foreach (var evt in timeline.Events)
                {
                    if (evt.Input is not { Kind: "tel" }) continue;
                    if (!lastRollout.Contains(evt.Utc)) continue;

                    var tel = evt.Input.As<SimTelemetry>();
                    if (!FlightPhases.HasValidPosition(tel)) continue;

                    double gs = ApplyTaxiSpeedFactors(tel.GroundSpeed, evt.Utc, taxiSpeedFactors);
                    if (gs <= SkidMinGroundSpeedKt)
                    {
                        continue;
                    }

                    if (!skidStartUtc.HasValue)
                    {
                        skidStartUtc = evt.Utc;
                        skidEndUtc = evt.Utc;
                        prevQualifyingTelUtc = evt.Utc;
                        continue;
                    }

                    if (accumSec < targetSec - 1e-9)
                    {
                        double simRate = tel.SimulationRate > 0 ? tel.SimulationRate : 1.0;
                        double dt = prevQualifyingTelUtc.HasValue
                            ? Math.Max(0.0, (evt.Utc - prevQualifyingTelUtc.Value).TotalSeconds) * simRate
                            : 0.0;
                        accumSec += dt;
                        skidEndUtc = evt.Utc;
                        prevQualifyingTelUtc = evt.Utc;
                    }
                }

                if (accumSec < targetSec - 1e-6)
                {
                    scenarioLog.Add(string.Create(
                        inv,
                        $"aviso: skid pediu {targetSec:G}s mas trecho com GS > 12 kt no último rollout teve {Math.Round(accumSec, 1):G}s"));
                }

                skid.SkidSegment = skidStartUtc.HasValue
                    ? new GroundSegment(skidStartUtc.Value, skidEndUtc)
                    : null;
            }
        }

        private static double ApplyTaxiSpeedFactors(
            double gs,
            DateTime utc,
            List<ResolvedMutation> taxiSpeedFactors)
        {
            foreach (var m in taxiSpeedFactors)
            {
                if (InAnySegment(utc, m.Segments))
                {
                    gs = Math.Min(TaxiSpeedCapKt, Math.Max(0.0, gs * m.EffectiveValue));
                }
            }
            return gs;
        }

        private static int GetApplicationPriority(MutationKind kind) => kind switch
        {
            MutationKind.Weather => 5,
            MutationKind.CarbIce => 6,
            MutationKind.CarbHeat => 7,
            MutationKind.TakeoffFlaps => 8,
            MutationKind.LandingFlaps => 9,
            MutationKind.Lights => 10,
            MutationKind.TaxiSpeed => 11,
            MutationKind.Steer => 20,
            MutationKind.Brakes => 30,
            MutationKind.Skid => 40,
            _ => 0
        };

        private static SimInputEntry MutateInput(
            SimInputEntry entry,
            DateTime utc,
            IReadOnlyList<ResolvedMutation> mutations,
            ApplyState state,
            List<string> scenarioLog)
        {
            if (entry.Kind == "tel")
            {
                var tel = entry.As<SimTelemetry>();
                bool posValid = FlightPhases.HasValidPosition(tel);
                state.IsCurrentPositionValid = posValid;
                state.LastTelOnGround = tel.IsOnGround;
                state.LastTelSimRate = tel.SimulationRate > 0.0 ? tel.SimulationRate : 1.0;
                state.LastTelLowPowerAirborne = posValid &&
                                                !tel.IsOnGround &&
                                                tel.ThrottlePercent < CarbIcingConfig.Value.MaxThrottlePercent;
                state.LastAmbientTempDelta = 0.0;

                bool changed = false;
                bool appliedTdSpeed = false;
                bool appliedTaxiSpeed = false;

                foreach (var m in mutations)
                {
                    switch (m.Kind)
                    {
                        case MutationKind.Weather when posValid && m.Weather != null:
                        {
                            var w = m.Weather;
                            tel.AmbientWindVelocity = w.GetWindAt(utc);
                            tel.AmbientWindDirection = w.WindDirDeg;
                            tel.AmbientPrecipState = w.Preset.PrecipState;
                            tel.SurfaceCondition = tel.IsOnGround ? w.Preset.GroundSurfaceCondition : 0.0;

                            if (w.TargetTempC.HasValue)
                            {
                                double delta = w.TargetTempC.Value - tel.AmbientTemperature;
                                tel.AmbientTemperature = w.TargetTempC.Value;
                                tel.CarbTemperature += delta;
                                state.LastAmbientTempDelta = delta;
                            }

                            if (w.TargetVisM.HasValue)
                            {
                                tel.AmbientVisibility = w.TargetVisM.Value;
                            }

                            bool inCloud = w.IsInCloudAt(utc, tel.IsOnGround);
                            tel.AmbientInCloud = inCloud ? 1.0 : 0.0;

                            if (w.Preset.HasIcing)
                            {
                                state.AdvanceIce(
                                    utc,
                                    inCloud,
                                    state.LastTelSimRate,
                                    w.IceCeilingPct,
                                    w.Preset.IceClimbRatePctPerMin,
                                    w.Preset.IceMeltRatePctPerMin);
                                tel.StructuralIcePct = state.CurrentIcePct;
                                tel.PitotIcePct = state.CurrentIcePct;
                            }
                            else
                            {
                                tel.StructuralIcePct = 0.0;
                                tel.PitotIcePct = 0.0;
                            }

                            changed = true;
                            break;
                        }
                        case MutationKind.CarbIce when posValid && state.LastTelLowPowerAirborne:
                            tel.CarbTemperature = m.EffectiveValue;
                            changed = true;
                            break;
                        case MutationKind.CarbHeat when posValid && m.CarbHeatMode != null:
                        {
                            bool on = m.CarbHeatMode switch
                            {
                                "on" => true,
                                "off" => false,
                                "random" => InAnyTimeSegment(utc, m.TimeSegments),
                                "need" => !tel.IsOnGround &&
                                          tel.ThrottlePercent < CarbIcingConfig.Value.MaxThrottlePercent &&
                                          tel.CarbTemperature <= CarbIcingConfig.Value.MaxCarbTemperature + CarbHeatNeedMarginC,
                                _ => false
                            };
                            if (m.CarbHeatMode == "need")
                            {
                                state.LastCarbHeatNeedOn = on;
                            }
                            tel.EngAntiIce = on ? 1.0 : 0.0;
                            changed = true;
                            break;
                        }
                        case MutationKind.TakeoffFlaps when posValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                            tel.FlapsHandlePercent = m.Flaps.MaxIndex > 0
                                ? (double)m.Flaps.TargetIndex / m.Flaps.MaxIndex
                                : 0.0;
                            changed = true;
                            break;
                        case MutationKind.LandingFlaps when posValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                            tel.FlapsHandlePercent = m.Flaps.MaxIndex > 0
                                ? (double)m.Flaps.TargetIndex / m.Flaps.MaxIndex
                                : 0.0;
                            changed = true;
                            break;
                        case MutationKind.Lights when posValid && m.Lights != null:
                            tel.LightLanding = m.Lights.Landing ? 1.0 : 0.0;
                            tel.LightTaxi = m.Lights.Taxi ? 1.0 : 0.0;
                            changed = true;
                            break;
                        case MutationKind.Vs when InAnyWindow(utc, m.Windows):
                            tel.VerticalSpeed *= m.EffectiveValue;
                            tel.VelocityBodyY *= m.EffectiveValue;
                            changed = true;
                            break;
                        case MutationKind.G when InAnyWindow(utc, m.Windows):
                            tel.GForce = 1.0 + (tel.GForce - 1.0) * m.EffectiveValue;
                            changed = true;
                            break;
                        case MutationKind.Bank when InAnyWindow(utc, m.Windows):
                            tel.PlaneBank = AddBankWithSign(tel.PlaneBank, m.EffectiveValue);
                            changed = true;
                            break;
                        case MutationKind.TdSpeed when InAnyWindow(utc, m.Windows):
                            tel.Airspeed = Math.Max(0.0, tel.Airspeed + m.EffectiveValue);
                            tel.GroundSpeed = Math.Max(0.0, tel.GroundSpeed + m.EffectiveValue);
                            changed = true;
                            appliedTdSpeed = true;
                            break;
                        case MutationKind.NoFlaps:
                            tel.FlapsHandlePercent = 0.0;
                            changed = true;
                            break;
                        case MutationKind.NoLights:
                            tel.LightLanding = 0.0;
                            tel.LightTaxi = 0.0;
                            changed = true;
                            break;
                        case MutationKind.EngCut when utc >= m.CutUtc:
                            tel.EngineRunning = 0.0;
                            tel.EngineRPM = 0.0;
                            tel.EngineN1 = 0.0;
                            changed = true;
                            break;
                        case MutationKind.TaxiSpeed when InAnySegment(utc, m.Segments):
                            tel.GroundSpeed = Math.Min(TaxiSpeedCapKt, Math.Max(0.0, tel.GroundSpeed * m.EffectiveValue));
                            changed = true;
                            appliedTaxiSpeed = true;
                            break;
                        case MutationKind.Brakes when InAnySegment(utc, m.Segments):
                        {
                            double brakePos = m.EffectiveValue * MaxBrakePosition;
                            tel.BrakeLeftPosition = brakePos;
                            tel.BrakeRightPosition = brakePos;
                            changed = true;
                            break;
                        }
                        case MutationKind.Skid when m.SkidSegment != null && m.SkidSegment.Contains(utc) && tel.GroundSpeed > SkidMinGroundSpeedKt:
                            if (tel.BrakeLeftPosition < MinSkidBrakePosition)
                            {
                                tel.BrakeLeftPosition = MinSkidBrakePosition;
                                changed = true;
                            }
                            if (tel.BrakeRightPosition < MinSkidBrakePosition)
                            {
                                tel.BrakeRightPosition = MinSkidBrakePosition;
                                changed = true;
                            }
                            break;
                    }
                }

                if (appliedTdSpeed && appliedTaxiSpeed && !state.LoggedTdTaxiOverlap)
                {
                    state.LoggedTdTaxiOverlap = true;
                    scenarioLog.Add("aviso: tdspeed e taxispeed sobrepuseram no mesmo pacote; ambos aplicados");
                }

                return changed
                    ? entry with { Data = JsonSerializer.SerializeToElement(tel, JsonOpts) }
                    : entry;
            }

            if (entry.Kind == "fast")
            {
                var fast = entry.As<SimFastFlightState>();
                bool changed = false;
                bool appliedTdSpeed = false;
                bool appliedTaxiSpeed = false;

                foreach (var m in mutations)
                {
                    switch (m.Kind)
                    {
                        case MutationKind.Vs when InAnyWindow(utc, m.Windows):
                            fast.VerticalSpeed *= m.EffectiveValue;
                            fast.BodyVertical *= m.EffectiveValue;
                            fast.TouchdownNormalVelocity *= m.EffectiveValue;
                            changed = true;
                            break;
                        case MutationKind.G when InAnyWindow(utc, m.Windows):
                            fast.GForce = 1.0 + (fast.GForce - 1.0) * m.EffectiveValue;
                            changed = true;
                            break;
                        case MutationKind.Bank when InAnyWindow(utc, m.Windows):
                            fast.Bank = AddBankWithSign(fast.Bank, m.EffectiveValue);
                            changed = true;
                            break;
                        case MutationKind.TdSpeed when InAnyWindow(utc, m.Windows):
                            fast.Airspeed = Math.Max(0.0, fast.Airspeed + m.EffectiveValue);
                            fast.GroundSpeed = Math.Max(0.0, fast.GroundSpeed + m.EffectiveValue);
                            changed = true;
                            appliedTdSpeed = true;
                            break;
                        case MutationKind.TaxiSpeed when InAnySegment(utc, m.Segments):
                            fast.GroundSpeed = Math.Min(TaxiSpeedCapKt, Math.Max(0.0, fast.GroundSpeed * m.EffectiveValue));
                            changed = true;
                            appliedTaxiSpeed = true;
                            break;
                    }
                }

                if (appliedTdSpeed && appliedTaxiSpeed && !state.LoggedTdTaxiOverlap)
                {
                    state.LoggedTdTaxiOverlap = true;
                    scenarioLog.Add("aviso: tdspeed e taxispeed sobrepuseram no mesmo pacote; ambos aplicados");
                }

                return changed
                    ? entry with { Data = JsonSerializer.SerializeToElement(fast, JsonOpts) }
                    : entry;
            }

            if (entry.Kind == "failure")
            {
                var failure = entry.As<SimFailureState>();
                bool changed = false;

                foreach (var m in mutations)
                {
                    switch (m.Kind)
                    {
                        case MutationKind.TakeoffFlaps when state.IsCurrentPositionValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                        case MutationKind.LandingFlaps when state.IsCurrentPositionValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                            failure.FlapsHandleIndex = m.Flaps!.TargetIndex;
                            failure.TrailingEdgeFlapsLeftPercent = m.Flaps.LeftTrailingEdge;
                            changed = true;
                            break;
                    }
                }

                return changed
                    ? entry with { Data = JsonSerializer.SerializeToElement(failure, JsonOpts) }
                    : entry;
            }

            return entry;
        }

        private static SensorFrame MutateFrame(
            SensorFrame frame,
            DateTime utc,
            IReadOnlyList<ResolvedMutation> mutations,
            ApplyState state)
        {
            Dictionary<string, double>? copy = null;

            Dictionary<string, double> EnsureCopy() =>
                copy ??= new Dictionary<string, double>(frame.Values, StringComparer.OrdinalIgnoreCase);

            IReadOnlyDictionary<string, double> CurrentValues() =>
                (IReadOnlyDictionary<string, double>?)copy ?? frame.Values;

            void SetLightIfPresent(string key, bool on)
            {
                if (CurrentValues().ContainsKey(key))
                {
                    EnsureCopy()[key] = on ? 1.0 : 0.0;
                }
            }

            foreach (var m in mutations)
            {
                switch (m.Kind)
                {
                    case MutationKind.Weather when state.IsCurrentPositionValid && m.Weather != null:
                    {
                        var w = m.Weather;
                        var dict = EnsureCopy();
                        dict["amb-wind-velocity"] = w.GetWindAt(utc);
                        dict["amb-wind-direction"] = w.WindDirDeg;

                        if (w.Preset.HasIcing)
                        {
                            bool onGround = frame.Values.TryGetValue("ctx-sim-on-ground", out double og)
                                ? og >= 0.5
                                : state.LastTelOnGround;
                            double simRate = frame.SimulationRate > 0.0 ? frame.SimulationRate : state.LastTelSimRate;
                            bool inCloud = w.IsInCloudAt(utc, onGround);
                            state.AdvanceIce(
                                utc,
                                inCloud,
                                simRate,
                                w.IceCeilingPct,
                                w.Preset.IceClimbRatePctPerMin,
                                w.Preset.IceMeltRatePctPerMin);
                            dict["inst-structural-ice-pct"] = state.CurrentIcePct;
                            dict["inst-pitot-ice-pct"] = state.CurrentIcePct;
                        }
                        else
                        {
                            dict["inst-structural-ice-pct"] = 0.0;
                            dict["inst-pitot-ice-pct"] = 0.0;
                        }

                        if (w.TargetTempC.HasValue && Math.Abs(state.LastAmbientTempDelta) > 1e-12)
                        {
                            foreach (var key in frame.Values.Keys)
                            {
                                if (MatchesSensorPrefix(key, "eng-carb-temperature") &&
                                    CurrentValues().TryGetValue(key, out double curCarb))
                                {
                                    dict[key] = curCarb + state.LastAmbientTempDelta;
                                }
                            }
                        }

                        break;
                    }
                    case MutationKind.CarbIce when state.IsCurrentPositionValid && state.LastTelLowPowerAirborne:
                        foreach (var key in frame.Values.Keys)
                        {
                            if (MatchesSensorPrefix(key, "eng-carb-temperature"))
                            {
                                EnsureCopy()[key] = m.EffectiveValue;
                            }
                        }
                        break;
                    case MutationKind.CarbHeat when state.IsCurrentPositionValid && m.CarbHeatMode != null:
                    {
                        double antiIceVal = m.CarbHeatMode switch
                        {
                            "on" => 1.0,
                            "off" => 0.0,
                            "random" => InAnyTimeSegment(utc, m.TimeSegments) ? 1.0 : 0.0,
                            "need" => state.LastCarbHeatNeedOn ? 1.0 : 0.0,
                            _ => 0.0
                        };
                        foreach (var key in frame.Values.Keys)
                        {
                            if (MatchesSensorPrefix(key, "inst-eng-anti-ice") ||
                                MatchesSensorPrefix(key, "inst-general-eng-anti-ice-position"))
                            {
                                EnsureCopy()[key] = antiIceVal;
                            }
                        }
                        break;
                    }
                    case MutationKind.TakeoffFlaps when state.IsCurrentPositionValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                    case MutationKind.LandingFlaps when state.IsCurrentPositionValid && m.Flaps?.Window != null && m.Flaps.Window.Contains(utc):
                    {
                        var fp = m.Flaps!;
                        if (CurrentValues().ContainsKey("af-flaps-handle-index"))
                        {
                            EnsureCopy()["af-flaps-handle-index"] = fp.TargetIndex;
                        }
                        if (CurrentValues().ContainsKey("af-flaps-handle-percent"))
                        {
                            EnsureCopy()["af-flaps-handle-percent"] = fp.MaxIndex > 0
                                ? 100.0 * fp.TargetIndex / fp.MaxIndex
                                : 0.0;
                        }
                        if (CurrentValues().ContainsKey("af-trailing-edge-flaps-left-percent"))
                        {
                            EnsureCopy()["af-trailing-edge-flaps-left-percent"] = fp.LeftTrailingEdge;
                        }
                        if (CurrentValues().ContainsKey("af-trailing-edge-flaps-right-percent"))
                        {
                            EnsureCopy()["af-trailing-edge-flaps-right-percent"] = fp.RightTrailingEdge;
                        }
                        break;
                    }
                    case MutationKind.Lights when state.IsCurrentPositionValid && m.Lights != null:
                    {
                        var lf = m.Lights;
                        SetLightIfPresent("light-landing-on", lf.Landing);
                        SetLightIfPresent("light-taxi-on", lf.Taxi);
                        SetLightIfPresent("light-beacon-on", lf.Beacon);
                        SetLightIfPresent("light-strobe-on", lf.Strobe);
                        SetLightIfPresent("light-nav-on", lf.Nav);
                        break;
                    }
                    case MutationKind.Vs when InAnyWindow(utc, m.Windows):
                        if (CurrentValues().TryGetValue("gear-plane-touchdown-normal-velocity", out double tdVel))
                        {
                            EnsureCopy()["gear-plane-touchdown-normal-velocity"] = tdVel * m.EffectiveValue;
                        }
                        break;
                    case MutationKind.G when InAnyWindow(utc, m.Windows):
                        foreach (var key in new[] { "af-g-force", "af-max-g-force", "af-min-g-force" })
                        {
                            if (CurrentValues().TryGetValue(key, out double gVal))
                            {
                                EnsureCopy()[key] = 1.0 + (gVal - 1.0) * m.EffectiveValue;
                            }
                        }
                        break;
                    case MutationKind.Bank when InAnyWindow(utc, m.Windows):
                        if (CurrentValues().TryGetValue("gear-plane-touchdown-bank-degrees", out double bankDeg))
                        {
                            EnsureCopy()["gear-plane-touchdown-bank-degrees"] = AddBankWithSign(bankDeg, m.EffectiveValue);
                        }
                        break;
                    case MutationKind.NoFlaps:
                        foreach (var key in new[]
                        {
                            "af-flaps-handle-index",
                            "af-flaps-handle-percent",
                            "af-trailing-edge-flaps-left-percent",
                            "af-trailing-edge-flaps-right-percent"
                        })
                        {
                            if (CurrentValues().ContainsKey(key))
                            {
                                EnsureCopy()[key] = 0.0;
                            }
                        }
                        break;
                    case MutationKind.NoLights:
                        foreach (var key in frame.Values.Keys)
                        {
                            if (key.StartsWith("light-", StringComparison.OrdinalIgnoreCase))
                            {
                                EnsureCopy()[key] = 0.0;
                            }
                        }
                        break;
                    case MutationKind.EngCut when utc >= m.CutUtc:
                        foreach (var key in frame.Values.Keys)
                        {
                            if (MatchesSensorPrefix(key, "eng-rpm") ||
                                MatchesSensorPrefix(key, "turb-n1") ||
                                MatchesSensorPrefix(key, "eng-n1"))
                            {
                                EnsureCopy()[key] = 0.0;
                            }
                        }
                        break;
                    case MutationKind.TaxiSpeed when InAnySegment(utc, m.Segments):
                        foreach (var key in GroundSpeedFrameKeys)
                        {
                            if (CurrentValues().TryGetValue(key, out double gsVal))
                            {
                                EnsureCopy()[key] = Math.Min(TaxiSpeedCapKt, Math.Max(0.0, gsVal * m.EffectiveValue));
                            }
                        }
                        break;
                    case MutationKind.Steer when InAnySegment(utc, m.Segments):
                        if (CurrentValues().TryGetValue("gear-steer-angle-pct", out double steerVal))
                        {
                            state.SawSteerKeyInTaxi = true;
                            EnsureCopy()["gear-steer-angle-pct"] = Math.Clamp(steerVal * m.EffectiveValue, -100.0, 100.0);
                        }
                        break;
                    case MutationKind.Brakes when InAnySegment(utc, m.Segments):
                    {
                        double brakePos = m.EffectiveValue * MaxBrakePosition;
                        var dict = EnsureCopy();
                        dict["brake-left-position"] = brakePos;
                        dict["brake-right-position"] = brakePos;
                        break;
                    }
                    case MutationKind.Skid when m.SkidSegment != null && m.SkidSegment.Contains(utc):
                        if (TryGetFrameGroundSpeed(CurrentValues(), out double skidGs) && skidGs > SkidMinGroundSpeedKt)
                        {
                            var dict = EnsureCopy();
                            dict["gear-is-skidding"] = 1.0;
                            double curLeft = dict.TryGetValue("brake-left-position", out double bl) ? bl : 0.0;
                            double curRight = dict.TryGetValue("brake-right-position", out double br) ? br : 0.0;
                            dict["brake-left-position"] = Math.Max(curLeft, MinSkidBrakePosition);
                            dict["brake-right-position"] = Math.Max(curRight, MinSkidBrakePosition);
                        }
                        break;
                }
            }

            return copy == null ? frame : new SensorFrame(copy, frame.ReceivedUtc, frame.SimulationRate);
        }

        private static ResolvedMutation ResolveLights(MutationItem item, IRandomSource rng)
        {
            bool sampled = string.IsNullOrEmpty(item.TextValue);
            bool p, t, b, s, n;
            string mask;

            if (sampled)
            {
                p = rng.NextDouble() < 0.5;
                t = rng.NextDouble() < 0.5;
                b = rng.NextDouble() < 0.5;
                s = rng.NextDouble() < 0.5;
                n = rng.NextDouble() < 0.5;
                mask = string.Concat(
                    p ? "P" : string.Empty,
                    t ? "T" : string.Empty,
                    b ? "B" : string.Empty,
                    s ? "S" : string.Empty,
                    n ? "N" : string.Empty);
                if (mask.Length == 0)
                {
                    mask = "0";
                }
            }
            else
            {
                mask = item.TextValue!;
                p = mask.Contains('P');
                t = mask.Contains('T');
                b = mask.Contains('B');
                s = mask.Contains('S');
                n = mask.Contains('N');
            }

            string desc = $"lights={mask}{(sampled ? " (sorteado)" : string.Empty)}";
            return new ResolvedMutation(
                MutationKind.Lights,
                0.0,
                Array.Empty<TouchdownWindow>(),
                DateTime.MinValue,
                desc,
                lights: new LightFlags(p, t, b, s, n));
        }

        private static ResolvedMutation ResolveFlaps(
            MutationKind kind,
            string tokenName,
            MutationItem item,
            FlightTimeline timeline,
            GroundSegmentSet ground,
            FlapRecordingStats flapStats,
            IRandomSource rng,
            List<string> scenarioLog)
        {
            var inv = CultureInfo.InvariantCulture;
            int maxN = flapStats.MaxIndex;
            bool sampled = !item.Value.HasValue;
            int requested = sampled
                ? Math.Min(maxN, (int)Math.Floor(rng.NextDouble() * (maxN + 1)))
                : (int)Math.Round(item.Value!.Value);

            int effective = requested;
            if (!sampled && requested > maxN)
            {
                scenarioLog.Add($"aviso: {tokenName}={requested} excede o máximo da gravação ({maxN}); limitado a {maxN}");
                effective = maxN;
            }

            TimeSegment? window = kind == MutationKind.TakeoffFlaps
                ? FlightPhases.FindTakeoffFlapsWindow(timeline)
                : FlightPhases.FindLandingFlapsWindow(timeline, ground);

            if (window == null)
            {
                scenarioLog.Add($"aviso: {tokenName} sem janela na gravação");
            }

            (double left, double right) = flapStats.GetTrailingEdgeMedians(effective);
            string desc = string.Create(inv, $"{tokenName}={effective}{(sampled ? " (sorteado)" : string.Empty)}");

            return new ResolvedMutation(
                kind,
                effective,
                Array.Empty<TouchdownWindow>(),
                DateTime.MinValue,
                desc,
                flaps: new FlapPlan(effective, maxN, left, right, window));
        }

        private static ResolvedMutation ResolveCarbHeat(
            MutationItem item,
            FlightTimeline timeline,
            IRandomSource rng,
            List<string> scenarioLog)
        {
            bool sampled = string.IsNullOrEmpty(item.TextValue);
            string mode = sampled
                ? CarbHeatModes[Math.Min(CarbHeatModes.Length - 1, (int)Math.Floor(rng.NextDouble() * CarbHeatModes.Length))]
                : item.TextValue!;

            if (!FlightPhases.HasAnyCarbHeatAvailable(timeline))
            {
                scenarioLog.Add("aviso: avião sem carb heat");
            }

            IReadOnlyList<TimeSegment> blocks = Array.Empty<TimeSegment>();
            if (mode == "random")
            {
                var engineSegments = FlightPhases.FindEngineRunningSegments(timeline);
                int targetBlocks = CarbHeatRandomMinBlocks + Math.Min(
                    CarbHeatRandomMaxBlocks - CarbHeatRandomMinBlocks,
                    (int)Math.Floor(rng.NextDouble() * (CarbHeatRandomMaxBlocks - CarbHeatRandomMinBlocks + 1)));
                blocks = SampleTimeBlocks(engineSegments, targetBlocks, CarbHeatRandomMinDurationSec, CarbHeatRandomMaxDurationSec, rng);
                if (engineSegments.Count == 0)
                {
                    scenarioLog.Add("aviso: carbheat=random sem motor ligado na gravação");
                }
            }

            string desc = mode == "random"
                ? $"carbheat=random ({blocks.Count} blocos){(sampled ? " (sorteado)" : string.Empty)}"
                : $"carbheat={mode}{(sampled ? " (sorteado)" : string.Empty)}";

            return new ResolvedMutation(
                MutationKind.CarbHeat,
                0.0,
                Array.Empty<TouchdownWindow>(),
                DateTime.MinValue,
                desc,
                carbHeatMode: mode,
                timeSegments: blocks);
        }

        private static ResolvedMutation ResolveWeather(
            MutationItem item,
            FlightTimeline timeline,
            GroundSegmentSet ground,
            IRandomSource rng)
        {
            var inv = CultureInfo.InvariantCulture;
            bool sampled = string.IsNullOrEmpty(item.TextValue);
            WeatherPresetKind kind;
            if (sampled)
            {
                kind = WeatherPresets.AllKinds[Math.Min(WeatherPresets.AllKinds.Count - 1, (int)Math.Floor(rng.NextDouble() * WeatherPresets.AllKinds.Count))];
            }
            else if (!WeatherPresets.TryParse(item.TextValue, out kind))
            {
                throw new ArgumentOutOfRangeException(nameof(item));
            }

            var p = WeatherPresets.Get(kind);
            double baseWindKt = Math.Round(p.WindMinKt + rng.NextDouble() * (p.WindMaxKt - p.WindMinKt), 1);
            double windDirDeg = Math.Floor(rng.NextDouble() * 360.0) % 360.0;

            var gustSchedule = new List<GustBlock>();
            if (p.HasGusts && timeline.Events.Count > 0)
            {
                DateTime cursor = timeline.StartUtc;
                DateTime endUtc = timeline.Events[^1].Utc;
                while (cursor <= endUtc)
                {
                    double dur = p.GustIntervalMinSec + rng.NextDouble() * (p.GustIntervalMaxSec - p.GustIntervalMinSec);
                    double mag = p.GustDeltaMinKt + rng.NextDouble() * (p.GustDeltaMaxKt - p.GustDeltaMinKt);
                    double sign = rng.NextDouble() < 0.5 ? -1.0 : 1.0;
                    double gustWind = Math.Max(0.0, Math.Round(baseWindKt + (sign * mag), 1));
                    DateTime next = cursor.AddSeconds(dur);
                    gustSchedule.Add(new GustBlock(cursor, next, gustWind));
                    cursor = next;
                }
            }

            double? targetTempC = p.TempMinC.HasValue
                ? Math.Round(p.TempMinC.Value + rng.NextDouble() * (p.TempMaxC!.Value - p.TempMinC.Value), 1)
                : null;

            double? targetVisM = p.VisMinM.HasValue
                ? Math.Round(p.VisMinM.Value + rng.NextDouble() * (p.VisMaxM!.Value - p.VisMinM.Value), 0)
                : null;

            var airborne = FlightPhases.FindAirborneSegments(timeline);
            double totalAir = airborne.Sum(s => s.DurationSeconds);
            List<TimeSegment> cloudBlocks;

            switch (p.CloudMode)
            {
                case WeatherCloudMode.None:
                    cloudBlocks = new List<TimeSegment>();
                    break;
                case WeatherCloudMode.AirborneBlocks:
                    cloudBlocks = BuildAirborneCloudBlocks(airborne, totalAir, p, cruiseOnly: false, rng);
                    break;
                case WeatherCloudMode.CruiseBlocks:
                    cloudBlocks = BuildAirborneCloudBlocks(airborne, totalAir, p, cruiseOnly: true, rng);
                    break;
                case WeatherCloudMode.FogTakeoffAndApproach:
                {
                    var rawFog = new List<TimeSegment>();
                    DateTime? firstTakeoff = FlightPhases.FindFirstTakeoffUtc(timeline);
                    if (firstTakeoff.HasValue)
                    {
                        rawFog.Add(new TimeSegment(firstTakeoff.Value, firstTakeoff.Value.AddSeconds(p.FogPostTakeoffSeconds)));
                    }
                    DateTime? finalTouchdown = FlightPhases.FindFinalTouchdownUtc(timeline, ground);
                    if (finalTouchdown.HasValue)
                    {
                        rawFog.Add(new TimeSegment(finalTouchdown.Value.AddSeconds(-p.FogPreLandingSeconds), finalTouchdown.Value));
                    }
                    cloudBlocks = MergeTimeSegments(rawFog);
                    break;
                }
                default:
                    cloudBlocks = new List<TimeSegment>();
                    break;
            }

            double iceCeilingPct = p.HasIcing
                ? Math.Round(p.IceCeilingMinPct + rng.NextDouble() * (p.IceCeilingMaxPct - p.IceCeilingMinPct), 1)
                : 0.0;

            int cloudPct = ComputeCloudCoveragePct(airborne, totalAir, cloudBlocks);
            string visText = targetVisM.HasValue
                ? string.Create(inv, $"{targetVisM.Value:0} m")
                : "gravada";
            string tempText = targetTempC.HasValue
                ? string.Create(inv, $", temp {targetTempC.Value:G} °C")
                : string.Empty;
            string iceText = p.HasIcing
                ? string.Create(inv, $", teto gelo {iceCeilingPct:G} %")
                : string.Empty;

            string desc = string.Create(
                inv,
                $"weather={p.Name} (vento {baseWindKt:G} kt/{windDirDeg:0}°, vis {visText}, nuvem {cloudPct} %{tempText}{iceText}){(sampled ? " (sorteado)" : string.Empty)}");

            return new ResolvedMutation(
                MutationKind.Weather,
                0.0,
                Array.Empty<TouchdownWindow>(),
                DateTime.MinValue,
                desc,
                weather: new WeatherPlan(p, baseWindKt, windDirDeg, targetTempC, targetVisM, gustSchedule, cloudBlocks, iceCeilingPct));
        }

        private static List<TimeSegment> BuildAirborneCloudBlocks(
            IReadOnlyList<TimeSegment> airborne,
            double totalAir,
            WeatherPresetSpec p,
            bool cruiseOnly,
            IRandomSource rng)
        {
            if (totalAir <= 0.0 || airborne.Count == 0)
            {
                return new List<TimeSegment>();
            }

            double frac = p.CloudFractionMin + rng.NextDouble() * (p.CloudFractionMax - p.CloudFractionMin);
            double targetCloudSec = totalAir * frac;

            IReadOnlyList<TimeSegment> source = cruiseOnly && totalAir >= MinCruiseCloudAirborneSeconds
                ? SliceTimeSegments(airborne, totalAir * CruiseCloudStartFraction, totalAir * (CruiseCloudEndFraction - CruiseCloudStartFraction))
                : airborne;

            double sourceDur = source.Sum(s => s.DurationSeconds);
            if (sourceDur <= 0.0)
            {
                return new List<TimeSegment>();
            }

            targetCloudSec = Math.Min(targetCloudSec, sourceDur);
            int blockCount = sourceDur >= MinAirborneCloudBlocksSeconds
                ? 2 + Math.Min(2, (int)Math.Floor(rng.NextDouble() * 3.0))
                : 1;

            double slotSpan = sourceDur / blockCount;
            double blockDur = targetCloudSec / blockCount;
            double slack = Math.Max(0.0, slotSpan - blockDur);

            var result = new List<TimeSegment>();
            for (int i = 0; i < blockCount; i++)
            {
                double globalStart = (i * slotSpan) + (slack * rng.NextDouble());
                AppendMappedTimeSegments(source, globalStart, blockDur, result);
            }

            return result;
        }

        private static List<TimeSegment> SampleTimeBlocks(
            IReadOnlyList<TimeSegment> segments,
            int targetCount,
            double minDurSec,
            double maxDurSec,
            IRandomSource rng)
        {
            var blocks = new List<TimeSegment>();
            if (targetCount <= 0 || segments.Count == 0)
            {
                return blocks;
            }

            var eligible = segments.Where(s => s.DurationSeconds >= minDurSec).ToList();
            if (eligible.Count == 0)
            {
                var longest = segments.OrderByDescending(s => s.DurationSeconds).First();
                if (longest.DurationSeconds > 0.0)
                {
                    blocks.Add(longest);
                }
                return blocks;
            }

            double totalDur = eligible.Sum(s => s.DurationSeconds);
            double slotSpan = totalDur / targetCount;
            if (slotSpan < minDurSec)
            {
                targetCount = Math.Max(1, (int)Math.Floor(totalDur / minDurSec));
                slotSpan = totalDur / targetCount;
            }

            for (int i = 0; i < targetCount; i++)
            {
                double desiredDur = Math.Round(minDurSec + rng.NextDouble() * (maxDurSec - minDurSec), 1);
                double slotStartGlobal = i * slotSpan;
                double slotEndGlobal = (i + 1) * slotSpan;
                double maxAllowedDur = Math.Max(minDurSec, slotEndGlobal - slotStartGlobal);
                double dur = Math.Min(desiredDur, maxAllowedDur);
                double slack = Math.Max(0.0, (slotEndGlobal - slotStartGlobal) - dur);
                double globalStart = slotStartGlobal + (slack * rng.NextDouble());

                if (TryMapGlobalToTimeSegment(eligible, globalStart, dur, minDurSec, out var block))
                {
                    blocks.Add(block);
                }
            }

            return blocks;
        }

        private static bool TryMapGlobalToTimeSegment(
            IReadOnlyList<TimeSegment> segments,
            double globalStart,
            double desiredDur,
            double minDurSec,
            out TimeSegment block)
        {
            double cursor = 0.0;
            foreach (var seg in segments)
            {
                double len = seg.DurationSeconds;
                if (globalStart <= cursor + len)
                {
                    double localStart = Math.Max(0.0, globalStart - cursor);
                    double available = len - localStart;
                    if (available < minDurSec)
                    {
                        if (len >= minDurSec)
                        {
                            localStart = Math.Max(0.0, len - Math.Min(desiredDur, len));
                            available = len - localStart;
                        }
                        else
                        {
                            block = default!;
                            return false;
                        }
                    }

                    double actualDur = Math.Min(desiredDur, available);
                    var startUtc = seg.StartUtc.AddSeconds(localStart);
                    block = new TimeSegment(startUtc, startUtc.AddSeconds(actualDur));
                    return true;
                }

                cursor += len;
            }

            block = default!;
            return false;
        }

        private static IReadOnlyList<TimeSegment> SliceTimeSegments(
            IReadOnlyList<TimeSegment> segments,
            double globalStart,
            double globalDuration)
        {
            var sliced = new List<TimeSegment>();
            AppendMappedTimeSegments(segments, globalStart, globalDuration, sliced);
            return sliced;
        }

        private static void AppendMappedTimeSegments(
            IReadOnlyList<TimeSegment> segments,
            double globalStart,
            double globalDuration,
            List<TimeSegment> target)
        {
            if (globalDuration <= 0.0) return;

            double reqStart = globalStart;
            double reqEnd = globalStart + globalDuration;
            double cursor = 0.0;

            foreach (var seg in segments)
            {
                double len = seg.DurationSeconds;
                double segGlobalStart = cursor;
                double segGlobalEnd = cursor + len;
                cursor = segGlobalEnd;

                double ovStart = Math.Max(reqStart, segGlobalStart);
                double ovEnd = Math.Min(reqEnd, segGlobalEnd);
                if (ovEnd > ovStart)
                {
                    target.Add(new TimeSegment(
                        seg.StartUtc.AddSeconds(ovStart - segGlobalStart),
                        seg.StartUtc.AddSeconds(ovEnd - segGlobalStart)));
                }
            }
        }

        private static List<TimeSegment> MergeTimeSegments(List<TimeSegment> raw)
        {
            if (raw.Count <= 1) return raw;

            var ordered = raw.OrderBy(s => s.StartUtc).ToList();
            var merged = new List<TimeSegment>(ordered.Count) { ordered[0] };
            for (int i = 1; i < ordered.Count; i++)
            {
                var prev = merged[^1];
                var cur = ordered[i];
                if (cur.StartUtc <= prev.EndUtc)
                {
                    merged[^1] = new TimeSegment(prev.StartUtc, cur.EndUtc > prev.EndUtc ? cur.EndUtc : prev.EndUtc);
                }
                else
                {
                    merged.Add(cur);
                }
            }
            return merged;
        }

        private static int ComputeCloudCoveragePct(
            IReadOnlyList<TimeSegment> airborne,
            double totalAirSeconds,
            IReadOnlyList<TimeSegment> cloudBlocks)
        {
            if (totalAirSeconds <= 0.0 || cloudBlocks.Count == 0)
            {
                return 0;
            }

            double covered = 0.0;
            foreach (var air in airborne)
            {
                foreach (var cloud in cloudBlocks)
                {
                    var s = air.StartUtc > cloud.StartUtc ? air.StartUtc : cloud.StartUtc;
                    var e = air.EndUtc < cloud.EndUtc ? air.EndUtc : cloud.EndUtc;
                    if (e > s)
                    {
                        covered += (e - s).TotalSeconds;
                    }
                }
            }

            return (int)Math.Clamp(Math.Round((covered / totalAirSeconds) * 100.0), 0.0, 100.0);
        }

        private static bool InAnyTimeSegment(DateTime utc, IReadOnlyList<TimeSegment> segments)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i].Contains(utc)) return true;
            }
            return false;
        }

        private static bool InAnyWindow(DateTime utc, IReadOnlyList<TouchdownWindow> windows)
        {
            for (int i = 0; i < windows.Count; i++)
            {
                if (windows[i].Contains(utc)) return true;
            }
            return false;
        }

        private static bool InAnySegment(DateTime utc, IReadOnlyList<GroundSegment> segments)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i].Contains(utc)) return true;
            }
            return false;
        }

        private static bool TryGetFrameGroundSpeed(IReadOnlyDictionary<string, double> values, out double gsKnots)
        {
            if (values.TryGetValue("ground-velocity", out gsKnots) ||
                values.TryGetValue("gps-ground-speed", out gsKnots) ||
                values.TryGetValue("ctx-ground-velocity", out gsKnots) ||
                values.TryGetValue("af-airspeed-true", out gsKnots))
            {
                return double.IsFinite(gsKnots);
            }

            gsKnots = 0.0;
            return false;
        }

        private static double AddBankWithSign(double original, double addedDeg)
        {
            return original < 0.0 ? original - addedDeg : original + addedDeg;
        }

        private static bool MatchesSensorPrefix(string key, string baseKey)
        {
            return string.Equals(key, baseKey, StringComparison.OrdinalIgnoreCase) ||
                   key.StartsWith(baseKey + ":", StringComparison.OrdinalIgnoreCase);
        }
    }
}
