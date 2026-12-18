using System;
using System.Collections.Generic;
using System.Linq;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public static class CircuitMapAnalyzer
    {
        public static CircuitTrialResult Analyze(CircuitTrial trial)
        {
            if (trial == null)
            {
                throw new ArgumentNullException(nameof(trial));
            }

            string controlSlot = trial.Method == CircuitTrialMethod.Breaker
                ? $"CIRCUIT BREAKER PULLED:{trial.Circuit}"
                : $"CIRCUIT CONNECTION ON:{trial.Circuit}";

            bool? controlBefore = AsBool(trial.Before.Get(controlSlot));
            bool? controlDuring = AsBool(trial.During.Get(controlSlot));
            bool? controlAfter = AsBool(trial.After.Get(controlSlot));

            bool writeAccepted = trial.Method == CircuitTrialMethod.Breaker
                ? controlBefore == false && controlDuring == true
                : controlBefore == true && controlDuring == false;

            bool restored = controlBefore.HasValue &&
                            controlAfter.HasValue &&
                            controlAfter.Value == controlBefore.Value;

            double? ampsBefore = trial.Before.Get($"ELECTRICAL CIRCUIT AMPS:{trial.Circuit}");
            double? ampsDuring = trial.During.Get($"ELECTRICAL CIRCUIT AMPS:{trial.Circuit}");
            double? voltageBefore = trial.Before.Get($"ELECTRICAL CIRCUIT VOLTAGE:{trial.Circuit}");
            bool? switchOnBefore = AsBool(trial.Before.Get($"CIRCUIT SWITCH ON:{trial.Circuit}"));

            var allSlots = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in trial.Before.Values.Keys) allSlots.Add(k);
            foreach (var k in trial.During.Values.Keys) allSlots.Add(k);
            foreach (var k in trial.After.Values.Keys) allSlots.Add(k);

            var evidence = new List<string>();
            var noise = new List<string>();
            var rawMatches = new List<CircuitTypeMatch>();

            foreach (string slot in allSlots)
            {
                if (!CircuitTypeCatalog.TryResolveEvidenceSlot(slot, out var circuitType, out int? localIndex, out bool isBreakerSimVar) ||
                    circuitType == null)
                {
                    continue;
                }

                bool? b = AsBool(trial.Before.Get(slot));
                bool? d = AsBool(trial.During.Get(slot));
                bool? a = AsBool(trial.After.Get(slot));

                // Valor ausente nunca vira evidência nem ruído.
                if (!b.HasValue || !d.HasValue || !a.HasValue)
                {
                    continue;
                }

                if (b.Value == d.Value && b.Value == a.Value)
                {
                    continue;
                }

                if (a.Value != b.Value)
                {
                    noise.Add(slot);
                    continue;
                }

                // a == b && d != b
                bool rightDirection = isBreakerSimVar
                    ? (b.Value == false && d.Value == true)
                    : (b.Value == true && d.Value == false);

                if (rightDirection)
                {
                    evidence.Add(slot);
                    rawMatches.Add(new CircuitTypeMatch(circuitType, localIndex));
                }
            }

            var dedupedTypes = DeduplicateMatches(rawMatches);

            return new CircuitTrialResult(
                Circuit: trial.Circuit,
                Method: trial.Method,
                WriteAccepted: writeAccepted,
                Restored: restored,
                AmpsBefore: ampsBefore,
                AmpsDuring: ampsDuring,
                VoltageBefore: voltageBefore,
                SwitchOnBefore: switchOnBefore,
                Types: dedupedTypes,
                Evidence: evidence,
                Noise: noise);
        }

        internal static IReadOnlyList<CircuitTypeMatch> DeduplicateMatches(IEnumerable<CircuitTypeMatch> matches)
        {
            var result = new List<CircuitTypeMatch>();

            foreach (var group in matches.GroupBy(m => m.Type.Number).OrderBy(g => g.Key))
            {
                var type = group.First().Type;
                var localIndices = group
                    .Where(m => m.LocalIndex.HasValue)
                    .Select(m => m.LocalIndex!.Value)
                    .Distinct()
                    .OrderBy(k => k)
                    .ToList();

                if (localIndices.Count == 0)
                {
                    result.Add(new CircuitTypeMatch(type, null));
                }
                else
                {
                    // Um índice local k >= 1 subsume o índice :0 do mesmo tipo.
                    foreach (int k in localIndices)
                    {
                        result.Add(new CircuitTypeMatch(type, k));
                    }
                }
            }

            return result;
        }

        public static bool? AsBool(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
            {
                return null;
            }

            return value.Value >= 0.5;
        }
    }
}
