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
        IReadOnlyList<string> ActiveMutationDescriptions);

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
        private static readonly string[] GroundSpeedFrameKeys = { "ground-velocity", "gps-ground-speed", "ctx-ground-velocity" };

        internal static readonly JsonSerializerOptions JsonOpts = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private sealed class ResolvedMutation
        {
            public ResolvedMutation(
                MutationKind kind,
                double effectiveValue,
                IReadOnlyList<TouchdownWindow> windows,
                DateTime cutUtc,
                string description,
                IReadOnlyList<GroundSegment>? segments = null,
                GroundSegment? skidSegment = null)
            {
                Kind = kind;
                EffectiveValue = effectiveValue;
                Windows = windows;
                CutUtc = cutUtc;
                Description = description;
                Segments = segments ?? Array.Empty<GroundSegment>();
                SkidSegment = skidSegment;
            }

            public MutationKind Kind { get; }
            public double EffectiveValue { get; }
            public IReadOnlyList<TouchdownWindow> Windows { get; }
            public DateTime CutUtc { get; }
            public string Description { get; }
            public IReadOnlyList<GroundSegment> Segments { get; }
            public GroundSegment? SkidSegment { get; set; }
        }

        private sealed class ApplyState
        {
            public bool SawSteerKeyInTaxi { get; set; }
            public bool LoggedTdTaxiOverlap { get; set; }
        }

        public static MutationResult Apply(
            FlightTimeline timeline,
            IReadOnlyList<MutationItem> mutations,
            IRandomSource rng)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(mutations);
            ArgumentNullException.ThrowIfNull(rng);

            if (mutations.Count == 0)
            {
                return new MutationResult(timeline, Array.Empty<string>(), Array.Empty<string>());
            }

            var touchdowns = TouchdownWindows.Find(timeline);
            var ground = GroundSegments.Find(timeline);
            var resolved = new List<ResolvedMutation>(mutations.Count);
            var scenarioLog = new List<string>();
            var activeDescriptions = new List<string>();

            foreach (var item in mutations)
            {
                var r = ResolveMutation(item, timeline, touchdowns, ground, rng, scenarioLog);
                resolved.Add(r);
                scenarioLog.Add($"mutate: {r.Description}");
                activeDescriptions.Add(r.Description);
            }

            ResolveSkidSegments(timeline, ground, resolved, scenarioLog);

            var executionOrder = resolved
                .OrderBy(m => GetApplicationPriority(m.Kind))
                .ToList();

            var state = new ApplyState();
            var newInputs = new List<SimInputEntry>();
            var newFrames = new List<SensorFrame>();

            foreach (var evt in timeline.Events)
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

            var mutatedTimeline = FlightTimeline.Build(newInputs, newFrames);
            return new MutationResult(mutatedTimeline, scenarioLog, activeDescriptions);
        }

        private static ResolvedMutation ResolveMutation(
            MutationItem item,
            FlightTimeline timeline,
            IReadOnlyList<TouchdownWindow> touchdowns,
            GroundSegmentSet ground,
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
                bool hasFramesInRollout = false;
                DateTime? prevFrameUtc = null;

                foreach (var evt in timeline.Events)
                {
                    if (evt.Frame == null) continue;

                    if (lastRollout.Contains(evt.Utc))
                    {
                        hasFramesInRollout = true;
                        if (TryGetFrameGroundSpeed(evt.Frame.Values, out double gs))
                        {
                            gs = ApplyTaxiSpeedFactors(gs, evt.Utc, taxiSpeedFactors);
                            if (gs > SkidMinGroundSpeedKt && accumSec < targetSec)
                            {
                                double simRate = evt.Frame.SimulationRate > 0 ? evt.Frame.SimulationRate : 1.0;
                                double dt = prevFrameUtc.HasValue
                                    ? Math.Max(0.0, (evt.Utc - prevFrameUtc.Value).TotalSeconds) * simRate
                                    : 0.0;
                                accumSec += dt;
                                skidStartUtc ??= evt.Utc;
                                skidEndUtc = evt.Utc;
                            }
                        }
                    }

                    prevFrameUtc = evt.Utc;
                }

                if (!hasFramesInRollout)
                {
                    DateTime? prevTelUtc = null;
                    foreach (var evt in timeline.Events)
                    {
                        if (evt.Input is not { Kind: "tel" }) continue;

                        if (lastRollout.Contains(evt.Utc))
                        {
                            var tel = evt.Input.As<SimTelemetry>();
                            double gs = ApplyTaxiSpeedFactors(tel.GroundSpeed, evt.Utc, taxiSpeedFactors);
                            if (gs > SkidMinGroundSpeedKt && accumSec < targetSec)
                            {
                                double simRate = tel.SimulationRate > 0 ? tel.SimulationRate : 1.0;
                                double dt = prevTelUtc.HasValue
                                    ? Math.Max(0.0, (evt.Utc - prevTelUtc.Value).TotalSeconds) * simRate
                                    : 0.0;
                                accumSec += dt;
                                skidStartUtc ??= evt.Utc;
                                skidEndUtc = evt.Utc;
                            }
                        }

                        prevTelUtc = evt.Utc;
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
            MutationKind.TaxiSpeed => 10,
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
                bool changed = false;
                bool appliedTdSpeed = false;
                bool appliedTaxiSpeed = false;

                foreach (var m in mutations)
                {
                    switch (m.Kind)
                    {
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

            foreach (var m in mutations)
            {
                switch (m.Kind)
                {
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
