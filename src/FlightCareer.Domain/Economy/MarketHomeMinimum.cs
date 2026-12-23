using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Candidato pendente elegível para ir ao país da base visando cumprir o mínimo do grupo.</summary>
    public sealed record HomeMinimumCandidate(int Index, string GroupId);

    /// <summary>
    /// Seleciona, ao acaso, quais anúncios NPC pendentes devem ser promovidos para o país da base
    /// a fim de atingir o mínimo configurado (<c>homeMinimum</c>) de cada grupo.
    /// </summary>
    public static class MarketHomeMinimum
    {
        public static IReadOnlyList<int> SelectPromotions(
            IReadOnlyList<HomeMinimumCandidate> candidates,
            IReadOnlyDictionary<string, int> existingHomeCountByGroup,
            IReadOnlyDictionary<string, int> minimumByGroup,
            IRandomSource random)
        {
            if (candidates.Count == 0 || minimumByGroup.Count == 0)
            {
                return Array.Empty<int>();
            }

            var existingMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in existingHomeCountByGroup)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key))
                {
                    existingMap[kv.Key.Trim()] = kv.Value;
                }
            }

            var minimumMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in minimumByGroup)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key))
                {
                    minimumMap[kv.Key.Trim()] = kv.Value;
                }
            }

            var groupOrder = new List<string>();
            var pools = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate.GroupId))
                {
                    continue;
                }

                string groupId = candidate.GroupId.Trim();
                if (!pools.TryGetValue(groupId, out var pool))
                {
                    pool = new List<int>();
                    pools[groupId] = pool;
                    groupOrder.Add(groupId);
                }

                pool.Add(candidate.Index);
            }

            var selected = new List<int>();
            foreach (var groupId in groupOrder)
            {
                if (!minimumMap.TryGetValue(groupId, out int minimum) || minimum <= 0)
                {
                    continue;
                }

                int existing = existingMap.GetValueOrDefault(groupId, 0);
                int needed = minimum - existing;
                if (needed <= 0)
                {
                    continue;
                }

                var pool = pools[groupId];
                if (pool.Count <= needed)
                {
                    selected.AddRange(pool);
                    continue;
                }

                var available = new List<int>(pool);
                for (int i = 0; i < needed; i++)
                {
                    int pick = NextIndex(random, available.Count);
                    selected.Add(available[pick]);
                    available.RemoveAt(pick);
                }
            }

            return selected;
        }

        private static int NextIndex(IRandomSource random, int count)
        {
            double sample = random.NextDouble();
            if (double.IsNaN(sample) || sample <= 0.0)
            {
                return 0;
            }

            if (sample >= 1.0)
            {
                return count - 1;
            }

            int index = (int)(sample * count);
            return index >= count ? count - 1 : index;
        }
    }
}
