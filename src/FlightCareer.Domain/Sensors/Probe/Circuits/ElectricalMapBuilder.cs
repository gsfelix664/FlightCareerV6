using System;
using System.Collections.Generic;
using System.Linq;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public static class ElectricalMapBuilder
    {
        private sealed record CircuitCandidate(int Circuit, CircuitType Type, int? LocalIndex);

        public static CircuitMapBuildResult Build(
            IReadOnlyList<CircuitTrialResult> trials,
            IReadOnlyCollection<int>? existingTypeNumbers = null)
        {
            if (trials == null)
            {
                throw new ArgumentNullException(nameof(trials));
            }

            var unambiguous = new List<CircuitCandidate>();
            var ambiguous = new List<AmbiguousCircuit>();

            foreach (var circuitGroup in trials.GroupBy(t => t.Circuit).OrderBy(g => g.Key))
            {
                var acceptedTrials = circuitGroup.Where(t => t.WriteAccepted).ToList();
                if (acceptedTrials.Count == 0)
                {
                    continue;
                }

                var mergedMatches = CircuitMapAnalyzer.DeduplicateMatches(
                    acceptedTrials.SelectMany(t => t.Types));

                if (mergedMatches.Count == 0)
                {
                    // Sem evidência: nunca adivinhar tipo.
                    continue;
                }

                if (mergedMatches.Select(m => m.Type.Number).Distinct().Count() > 1)
                {
                    var typeKeys = mergedMatches
                        .Select(m => m.Type.MapKey)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var evidenceList = acceptedTrials
                        .SelectMany(t => t.Evidence)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    ambiguous.Add(new AmbiguousCircuit(circuitGroup.Key, typeKeys, evidenceList));
                    continue;
                }

                // Um só tipo com vários índices locais continua sendo um tipo: o índice local é que fica indefinido.
                var onlyMatch = mergedMatches[0];
                int? localIndex = mergedMatches.Count == 1 ? onlyMatch.LocalIndex : null;
                unambiguous.Add(new CircuitCandidate(circuitGroup.Key, onlyMatch.Type, localIndex));
            }

            // Atribui chaves (com, com2, com3...) por ordem de índice local e fallback pelo global.
            var keyedCandidates = new List<(string Key, int Circuit, int TypeNumber)>();
            var mappedTypeNumbers = new HashSet<int>();

            foreach (var typeGroup in unambiguous.GroupBy(c => c.Type.Number))
            {
                var ordered = typeGroup
                    .OrderBy(c => c.LocalIndex ?? int.MaxValue)
                    .ThenBy(c => c.Circuit)
                    .ToList();

                mappedTypeNumbers.Add(typeGroup.Key);

                for (int i = 0; i < ordered.Count; i++)
                {
                    var c = ordered[i];
                    string key = i == 0 ? c.Type.MapKey : $"{c.Type.MapKey}{i + 1}";
                    keyedCandidates.Add((key, c.Circuit, c.Type.Number));
                }
            }

            var circuits = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in keyedCandidates.OrderBy(k => k.Circuit).ThenBy(k => k.Key, StringComparer.Ordinal))
            {
                circuits[item.Key] = item.Circuit;
            }

            var unmapped = new List<string>();
            if (existingTypeNumbers != null)
            {
                foreach (int typeNumber in existingTypeNumbers.Distinct().OrderBy(n => n))
                {
                    if (CircuitTypeCatalog.ByNumber.TryGetValue(typeNumber, out var type) &&
                        !mappedTypeNumbers.Contains(typeNumber))
                    {
                        unmapped.Add(type.MapKey);
                    }
                }
            }

            return new CircuitMapBuildResult(circuits, ambiguous, unmapped);
        }
    }
}
