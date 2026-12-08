using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Scenarios.Mutations;

namespace FlightCareer.TestPilot.Scenarios.Chaos
{
    public sealed record ResolvedChaosEvent(
        ChaosKind Kind,
        double TimeOffsetSeconds,
        DateTime TriggerUtc,
        double SecondaryValue,
        string LogEntry);

    public sealed record ChaosPlan(
        FlightTimeline Timeline,
        IReadOnlyList<ResolvedChaosEvent> ActiveChaos,
        IReadOnlyList<ResolvedChaosEvent> Pauses,
        ResolvedChaosEvent? Ctd,
        IReadOnlyList<string> ScenarioLog,
        bool Refinish = false);

    /// <summary>
    /// Resolve eventos de caos com semente determinística e aplica alterações de linha do tempo
    /// (<c>fuelzero</c>, <c>teleport</c>, <c>slewair</c>), separando <c>pause</c> e <c>ctd</c> para o runner.
    /// </summary>
    public static class ChaosInjector
    {
        private const double EarthRadiusNm = 3440.1;
        private const double DefaultTeleportNm = 50.0;
        private const double DefaultSlewAirSeconds = 20.0;
        private const double DefaultPauseSeconds = 300.0;

        public static ChaosPlan Prepare(
            FlightTimeline timeline,
            IReadOnlyList<ChaosItem> items,
            IRandomSource rng)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(rng);

            if (items.Count == 0)
            {
                return new ChaosPlan(
                    timeline,
                    Array.Empty<ResolvedChaosEvent>(),
                    Array.Empty<ResolvedChaosEvent>(),
                    null,
                    Array.Empty<string>());
            }

            var inv = CultureInfo.InvariantCulture;
            var allResolved = new List<ResolvedChaosEvent>(items.Count);

            foreach (var item in items)
            {
                if (item.Kind == ChaosKind.Refinish)
                {
                    allResolved.Add(new ResolvedChaosEvent(
                        ChaosKind.Refinish,
                        0.0,
                        timeline.StartUtc,
                        0.0,
                        "refinish: repete a finalização do voo depois do fim"));
                    continue;
                }

                double secondary = item.Kind switch
                {
                    ChaosKind.Teleport => item.SecondaryValue ?? DefaultTeleportNm,
                    ChaosKind.SlewAir => item.SecondaryValue ?? DefaultSlewAirSeconds,
                    ChaosKind.Pause => item.SecondaryValue ?? DefaultPauseSeconds,
                    _ => 0.0
                };

                bool sampled = !item.TimeOffsetSeconds.HasValue;
                double minDur = item.Kind == ChaosKind.SlewAir ? secondary + 5.0 : 5.0;
                double offset = item.TimeOffsetSeconds ?? TouchdownWindows.SampleCruiseOffsetSeconds(timeline, rng, minDur);
                DateTime triggerUtc = timeline.StartUtc.AddSeconds(offset);

                string entry = item.Kind switch
                {
                    ChaosKind.FuelZero => string.Create(inv, $"fuelzero={offset:G}s{(sampled ? " (t sorteado no cruzeiro)" : string.Empty)}"),
                    ChaosKind.Teleport => string.Create(inv, $"teleport={offset:G}s,{secondary:G}nm{(sampled ? " (t sorteado no cruzeiro)" : string.Empty)}"),
                    ChaosKind.SlewAir => string.Create(inv, $"slewair={offset:G}s,{secondary:G}s{(sampled ? " (t sorteado no cruzeiro)" : string.Empty)}"),
                    ChaosKind.Pause => string.Create(inv, $"pause={offset:G}s,{secondary:G}s{(sampled ? " (t sorteado no cruzeiro)" : string.Empty)}"),
                    ChaosKind.Ctd => string.Create(inv, $"ctd={offset:G}s{(sampled ? " (t sorteado no cruzeiro)" : string.Empty)}"),
                    _ => item.Kind.ToString().ToLowerInvariant()
                };

                allResolved.Add(new ResolvedChaosEvent(item.Kind, offset, triggerUtc, secondary, entry));
            }

            // Se houver ctd, o que vier depois dele na lista ou no tempo após o primeiro ctd é ignorado com aviso
            var scenarioLog = new List<string>();
            var active = new List<ResolvedChaosEvent>();
            ResolvedChaosEvent? firstCtd = allResolved
                .Where(e => e.Kind == ChaosKind.Ctd)
                .OrderBy(e => e.TriggerUtc)
                .FirstOrDefault();

            bool ctdSeen = false;
            foreach (var ev in allResolved)
            {
                if (firstCtd != null)
                {
                    if (ev.Kind == ChaosKind.Ctd)
                    {
                        if (ctdSeen || ev.TriggerUtc > firstCtd.TriggerUtc)
                        {
                            scenarioLog.Add($"aviso: chaos {ev.LogEntry} ignorado (após ctd em {firstCtd.TimeOffsetSeconds.ToString("G", inv)}s)");
                            continue;
                        }
                        ctdSeen = true;
                        active.Add(ev);
                        scenarioLog.Add($"chaos: {ev.LogEntry}");
                        continue;
                    }

                    if (ctdSeen || ev.TriggerUtc > firstCtd.TriggerUtc)
                    {
                        scenarioLog.Add($"aviso: chaos {ev.LogEntry} ignorado (após ctd em {firstCtd.TimeOffsetSeconds.ToString("G", inv)}s)");
                        continue;
                    }
                }

                active.Add(ev);
                scenarioLog.Add($"chaos: {ev.LogEntry}");
            }

            var timelineEvents = active
                .Where(e => e.Kind is ChaosKind.FuelZero or ChaosKind.Teleport or ChaosKind.SlewAir)
                .ToList();

            FlightTimeline effectiveTimeline = timelineEvents.Count == 0
                ? timeline
                : ApplyTimelineChaos(timeline, timelineEvents);

            var pauses = active
                .Where(e => e.Kind == ChaosKind.Pause)
                .OrderBy(e => e.TriggerUtc)
                .ToList();

            bool refinish = active.Any(e => e.Kind == ChaosKind.Refinish);

            return new ChaosPlan(effectiveTimeline, active, pauses, firstCtd, scenarioLog, refinish);
        }

        private static FlightTimeline ApplyTimelineChaos(FlightTimeline timeline, IReadOnlyList<ResolvedChaosEvent> chaosEvents)
        {
            var fuelZeros = chaosEvents.Where(e => e.Kind == ChaosKind.FuelZero).ToList();
            var teleports = chaosEvents.Where(e => e.Kind == ChaosKind.Teleport).ToList();
            var slewAirs = chaosEvents.Where(e => e.Kind == ChaosKind.SlewAir).ToList();

            var newInputs = new List<SimInputEntry>(timeline.Events.Count);
            var newFrames = new List<SensorFrame>();
            var existingIntegrityUtcs = new List<DateTime>();
            bool hadAnyIntegrity = false;

            foreach (var evt in timeline.Events)
            {
                if (evt.Input != null)
                {
                    if (evt.Input.Kind == "integrity")
                    {
                        hadAnyIntegrity = true;
                        existingIntegrityUtcs.Add(evt.Utc);
                    }

                    newInputs.Add(MutateInput(evt.Input, evt.Utc, fuelZeros, teleports, slewAirs));
                }
                else if (evt.Frame != null)
                {
                    newFrames.Add(MutateFrame(evt.Frame, evt.Utc, fuelZeros, teleports));
                }
            }

            DateTime lastTimelineUtc = timeline.Events[^1].Utc;
            foreach (var slew in slewAirs)
            {
                int durSeconds = Math.Max(1, (int)Math.Ceiling(slew.SecondaryValue));
                for (int s = 0; s <= durSeconds; s++)
                {
                    DateTime sampleUtc = slew.TriggerUtc.AddSeconds(s);
                    if (sampleUtc > lastTimelineUtc) break;

                    bool existsNear = existingIntegrityUtcs.Any(u => Math.Abs((u - sampleUtc).TotalSeconds) <= 0.5);
                    if (!existsNear)
                    {
                        double offsetSec = (sampleUtc - timeline.StartUtc).TotalSeconds;
                        var integrity = new SimIntegrityState { IsSlewActive = 1.0 };
                        newInputs.Add(new SimInputEntry(offsetSec, "integrity", JsonSerializer.SerializeToElement(integrity, TimelineMutator.JsonOpts))
                        {
                            Utc = sampleUtc
                        });
                        existingIntegrityUtcs.Add(sampleUtc);
                    }
                }

                if (!hadAnyIntegrity)
                {
                    DateTime endClearUtc = slew.TriggerUtc.AddSeconds(durSeconds + 1);
                    if (endClearUtc <= lastTimelineUtc && !existingIntegrityUtcs.Any(u => Math.Abs((u - endClearUtc).TotalSeconds) <= 0.5))
                    {
                        double offsetSec = (endClearUtc - timeline.StartUtc).TotalSeconds;
                        var integrity = new SimIntegrityState { IsSlewActive = 0.0 };
                        newInputs.Add(new SimInputEntry(offsetSec, "integrity", JsonSerializer.SerializeToElement(integrity, TimelineMutator.JsonOpts))
                        {
                            Utc = endClearUtc
                        });
                    }
                }
            }

            return FlightTimeline.Build(newInputs, newFrames);
        }

        private static SimInputEntry MutateInput(
            SimInputEntry entry,
            DateTime utc,
            IReadOnlyList<ResolvedChaosEvent> fuelZeros,
            IReadOnlyList<ResolvedChaosEvent> teleports,
            IReadOnlyList<ResolvedChaosEvent> slewAirs)
        {
            switch (entry.Kind)
            {
                case "tel":
                {
                    var tel = entry.As<SimTelemetry>();
                    bool changed = false;

                    if (fuelZeros.Any(f => utc >= f.TriggerUtc))
                    {
                        double fuelWeight = Math.Max(0.0, tel.FuelWeightLbs);
                        tel.TotalWeightLbs = Math.Max(tel.EmptyWeightLbs, tel.TotalWeightLbs - fuelWeight);
                        tel.FuelTotalGallons = 0.0;
                        tel.FuelWeightLbs = 0.0;
                        changed = true;
                    }

                    double totalNorthNm = 0.0;
                    foreach (var tp in teleports)
                    {
                        if (utc >= tp.TriggerUtc)
                        {
                            totalNorthNm += tp.SecondaryValue;
                        }
                    }
                    if (totalNorthNm > 0.0)
                    {
                        double deltaLatDeg = totalNorthNm * 180.0 / (Math.PI * EarthRadiusNm);
                        tel.Latitude = Math.Clamp(tel.Latitude + deltaLatDeg, -89.999, 89.999);
                        changed = true;
                    }

                    return changed
                        ? entry with { Data = JsonSerializer.SerializeToElement(tel, TimelineMutator.JsonOpts) }
                        : entry;
                }
                case "weight":
                {
                    if (!fuelZeros.Any(f => utc >= f.TriggerUtc)) return entry;
                    var weight = entry.As<SimWeightState>();
                    weight.FuelTotalGallonsEx1 = 0.0;
                    weight.FuelTotalWeightEx1 = 0.0;
                    return entry with { Data = JsonSerializer.SerializeToElement(weight, TimelineMutator.JsonOpts) };
                }
                case "fuel":
                {
                    if (!fuelZeros.Any(f => utc >= f.TriggerUtc)) return entry;
                    var fuel = entry.As<SimFuelState>();
                    ZeroFuelTanks(ref fuel);
                    return entry with { Data = JsonSerializer.SerializeToElement(fuel, TimelineMutator.JsonOpts) };
                }
                case "integrity":
                {
                    bool inSlew = slewAirs.Any(s => utc >= s.TriggerUtc && utc <= s.TriggerUtc.AddSeconds(s.SecondaryValue));
                    if (!inSlew) return entry;
                    var integrity = entry.As<SimIntegrityState>();
                    integrity.IsSlewActive = 1.0;
                    return entry with { Data = JsonSerializer.SerializeToElement(integrity, TimelineMutator.JsonOpts) };
                }
                default:
                    return entry;
            }
        }

        private static SensorFrame MutateFrame(
            SensorFrame frame,
            DateTime utc,
            IReadOnlyList<ResolvedChaosEvent> fuelZeros,
            IReadOnlyList<ResolvedChaosEvent> teleports)
        {
            Dictionary<string, double>? copy = null;
            Dictionary<string, double> EnsureCopy() =>
                copy ??= new Dictionary<string, double>(frame.Values, StringComparer.OrdinalIgnoreCase);

            if (fuelZeros.Any(f => utc >= f.TriggerUtc))
            {
                if (frame.Values.ContainsKey("fuel-total-quantity"))
                {
                    EnsureCopy()["fuel-total-quantity"] = 0.0;
                }
                if (frame.Values.ContainsKey("fuel-total-quantity-weight"))
                {
                    EnsureCopy()["fuel-total-quantity-weight"] = 0.0;
                }
            }

            double totalNorthNm = 0.0;
            foreach (var tp in teleports)
            {
                if (utc >= tp.TriggerUtc)
                {
                    totalNorthNm += tp.SecondaryValue;
                }
            }
            if (totalNorthNm > 0.0)
            {
                double deltaLatDeg = totalNorthNm * 180.0 / (Math.PI * EarthRadiusNm);
                foreach (var kv in frame.Values)
                {
                    if (kv.Key.Contains("latitude", StringComparison.OrdinalIgnoreCase))
                    {
                        EnsureCopy()[kv.Key] = Math.Clamp(kv.Value + deltaLatDeg, -89.999, 89.999);
                    }
                }
            }

            return copy == null ? frame : new SensorFrame(copy, frame.ReceivedUtc, frame.SimulationRate);
        }

        private static void ZeroFuelTanks(ref SimFuelState fuel)
        {
            fuel.FuelSystemTankQuantity1 = 0.0;
            fuel.FuelSystemTankQuantity2 = 0.0;
            fuel.FuelSystemTankQuantity3 = 0.0;
            fuel.FuelSystemTankQuantity4 = 0.0;
            fuel.FuelSystemTankQuantity5 = 0.0;
            fuel.FuelSystemTankQuantity6 = 0.0;
            fuel.FuelSystemTankQuantity7 = 0.0;
            fuel.FuelSystemTankQuantity8 = 0.0;

            fuel.TankLeftMainQuantity = 0.0;
            fuel.TankRightMainQuantity = 0.0;
            fuel.TankLeftAuxQuantity = 0.0;
            fuel.TankRightAuxQuantity = 0.0;
            fuel.TankLeftTipQuantity = 0.0;
            fuel.TankRightTipQuantity = 0.0;
            fuel.TankCenterQuantity = 0.0;
            fuel.TankCenter2Quantity = 0.0;
            fuel.TankCenter3Quantity = 0.0;
        }
    }
}
