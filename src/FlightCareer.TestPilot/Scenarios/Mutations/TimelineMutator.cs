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
        internal static readonly JsonSerializerOptions JsonOpts = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private sealed record ResolvedMutation(
            MutationKind Kind,
            double EffectiveValue,
            IReadOnlyList<TouchdownWindow> Windows,
            DateTime CutUtc,
            string Description);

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
            var resolved = new List<ResolvedMutation>(mutations.Count);
            var scenarioLog = new List<string>();
            var activeDescriptions = new List<string>();

            foreach (var item in mutations)
            {
                var r = ResolveMutation(item, timeline, touchdowns, rng, scenarioLog);
                resolved.Add(r);
                scenarioLog.Add($"mutate: {r.Description}");
                activeDescriptions.Add(r.Description);
            }

            var newInputs = new List<SimInputEntry>();
            var newFrames = new List<SensorFrame>();

            foreach (var evt in timeline.Events)
            {
                if (evt.Input != null)
                {
                    newInputs.Add(MutateInput(evt.Input, evt.Utc, resolved));
                }
                else if (evt.Frame != null)
                {
                    newFrames.Add(MutateFrame(evt.Frame, evt.Utc, resolved));
                }
            }

            var mutatedTimeline = FlightTimeline.Build(newInputs, newFrames);
            return new MutationResult(mutatedTimeline, scenarioLog, activeDescriptions);
        }

        private static ResolvedMutation ResolveMutation(
            MutationItem item,
            FlightTimeline timeline,
            IReadOnlyList<TouchdownWindow> touchdowns,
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
                default:
                    throw new ArgumentOutOfRangeException(nameof(item));
            }
        }

        private static SimInputEntry MutateInput(SimInputEntry entry, DateTime utc, IReadOnlyList<ResolvedMutation> mutations)
        {
            if (entry.Kind == "tel")
            {
                var tel = entry.As<SimTelemetry>();
                bool changed = false;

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
                    }
                }

                return changed
                    ? entry with { Data = JsonSerializer.SerializeToElement(tel, JsonOpts) }
                    : entry;
            }

            if (entry.Kind == "fast")
            {
                var fast = entry.As<SimFastFlightState>();
                bool changed = false;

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
                            break;
                    }
                }

                return changed
                    ? entry with { Data = JsonSerializer.SerializeToElement(fast, JsonOpts) }
                    : entry;
            }

            return entry;
        }

        private static SensorFrame MutateFrame(SensorFrame frame, DateTime utc, IReadOnlyList<ResolvedMutation> mutations)
        {
            Dictionary<string, double>? copy = null;

            Dictionary<string, double> EnsureCopy() =>
                copy ??= new Dictionary<string, double>(frame.Values, StringComparer.OrdinalIgnoreCase);

            foreach (var m in mutations)
            {
                switch (m.Kind)
                {
                    case MutationKind.Vs when InAnyWindow(utc, m.Windows):
                        if (frame.Values.TryGetValue("gear-plane-touchdown-normal-velocity", out double tdVel))
                        {
                            EnsureCopy()["gear-plane-touchdown-normal-velocity"] = tdVel * m.EffectiveValue;
                        }
                        break;
                    case MutationKind.G when InAnyWindow(utc, m.Windows):
                        foreach (var key in new[] { "af-g-force", "af-max-g-force", "af-min-g-force" })
                        {
                            if (frame.Values.TryGetValue(key, out double gVal))
                            {
                                EnsureCopy()[key] = 1.0 + (gVal - 1.0) * m.EffectiveValue;
                            }
                        }
                        break;
                    case MutationKind.Bank when InAnyWindow(utc, m.Windows):
                        if (frame.Values.TryGetValue("gear-plane-touchdown-bank-degrees", out double bankDeg))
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
                            if (frame.Values.ContainsKey(key))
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
