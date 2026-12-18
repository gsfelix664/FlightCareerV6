using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public enum CircuitTrialMethod
    {
        Breaker,
        Connection
    }

    public sealed class CircuitSnapshot
    {
        private readonly Dictionary<string, double?> _values;

        public static CircuitSnapshot Empty { get; } = new(new Dictionary<string, double?>());

        public IReadOnlyDictionary<string, double?> Values => _values;

        public CircuitSnapshot(IEnumerable<KeyValuePair<string, double?>> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            _values = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in values)
            {
                _values[kvp.Key] = kvp.Value;
            }
        }

        public CircuitSnapshot(IEnumerable<KeyValuePair<string, double>> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            _values = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in values)
            {
                _values[kvp.Key] = kvp.Value;
            }
        }

        public double? Get(string slotName)
        {
            if (string.IsNullOrWhiteSpace(slotName))
            {
                return null;
            }

            if (_values.TryGetValue(slotName, out double? val) &&
                val.HasValue &&
                !double.IsNaN(val.Value) &&
                !double.IsInfinity(val.Value))
            {
                return val.Value;
            }

            return null;
        }
    }

    public sealed record CircuitTrial(
        int Circuit,
        CircuitTrialMethod Method,
        CircuitSnapshot Before,
        CircuitSnapshot During,
        CircuitSnapshot After);

    public sealed record CircuitTypeMatch(
        CircuitType Type,
        int? LocalIndex);

    public sealed record CircuitTrialResult(
        int Circuit,
        CircuitTrialMethod Method,
        bool WriteAccepted,
        bool Restored,
        double? AmpsBefore,
        double? AmpsDuring,
        double? VoltageBefore,
        bool? SwitchOnBefore,
        IReadOnlyList<CircuitTypeMatch> Types,
        IReadOnlyList<string> Evidence,
        IReadOnlyList<string> Noise);

    public sealed record AmbiguousCircuit(
        int Circuit,
        IReadOnlyList<string> Types,
        IReadOnlyList<string> Evidence);

    public sealed record CircuitMapBuildResult(
        IReadOnlyDictionary<string, int> Circuits,
        IReadOnlyList<AmbiguousCircuit> Ambiguous,
        IReadOnlyList<string> Unmapped);
}
