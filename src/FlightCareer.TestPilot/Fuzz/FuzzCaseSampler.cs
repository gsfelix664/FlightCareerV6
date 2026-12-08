using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;

namespace FlightCareer.TestPilot.Fuzz
{
    /// <summary>
    /// Sorteio determinístico de casos do lote <c>fuzz</c> a partir da semente mestre e da iteração.
    /// </summary>
    public static class FuzzCaseSampler
    {
        public static int CaseSeed(int master, int iteration)
        {
            ulong z = unchecked((ulong)(uint)master * 0x9E3779B97F4A7C15UL + (ulong)(uint)iteration + 1UL);
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            z ^= z >> 31;
            return (int)(z & 0x7FFFFFFF);
        }

        public static FuzzCase Sample(
            int master,
            int iteration,
            IReadOnlyList<SeedFlight> seeds,
            IReadOnlyList<string> hangarPrefixes)
        {
            if (seeds == null || seeds.Count == 0)
            {
                throw new ArgumentException("Nenhuma semente de voo disponível para sorteio.", nameof(seeds));
            }
            ArgumentNullException.ThrowIfNull(hangarPrefixes);

            int caseSeed = CaseSeed(master, iteration);
            var rng = new SystemRandomSource(caseSeed);

            // 1. Voo semente
            var seedFlight = seeds[NextIndex(rng, seeds.Count)];

            // 2. Avião (50% null = automático pelo título, 50% uniforme entre prefixos do hangar)
            string? aircraft = null;
            bool useExplicitAircraft = rng.NextDouble() < FuzzProfile.ExplicitAircraftProbability;
            if (useExplicitAircraft && hangarPrefixes.Count > 0)
            {
                aircraft = hangarPrefixes[NextIndex(rng, hangarPrefixes.Count)];
            }

            // 3. Escolha de missão (70% melhor, 30% aleatoria)
            string missionPick = rng.NextDouble() < FuzzProfile.RandomMissionProbability ? "aleatoria" : "melhor";

            // 4. Mutações (0..4) com reforço de solo em 1/3 dos casos com mutação
            int mutCount = SampleCount(rng, FuzzProfile.MutationCountWeights);
            var mutations = SampleDistinctCompatible(rng, FuzzProfile.MutationTokens, mutCount);
            if (mutations.Count > 0)
            {
                bool forceGround = rng.NextDouble() < FuzzProfile.ForceGroundMutationProbability;
                if (forceGround && !mutations.Any(m => FuzzProfile.GroundMutationTokens.Contains(m, StringComparer.OrdinalIgnoreCase)))
                {
                    var remaining = mutations.Skip(1).ToList();
                    var compatibleGround = FuzzProfile.GroundMutationTokens
                        .Where(g => FuzzProfile.IsCompatibleWithAll(g, remaining))
                        .ToList();
                    if (compatibleGround.Count > 0)
                    {
                        mutations[0] = compatibleGround[NextIndex(rng, compatibleGround.Count)];
                    }
                }
            }

            // 5. Caos (0..2)
            int chaosCount = SampleCount(rng, FuzzProfile.ChaosCountWeights);
            var chaos = SampleDistinctCompatible(rng, FuzzProfile.ChaosTokens, chaosCount);

            // 6. Estado (0..2)
            int stateCount = SampleCount(rng, FuzzProfile.StateCountWeights);
            var state = SampleDistinctCompatible(rng, FuzzProfile.StateTokens, stateCount);

            return new FuzzCase(
                Iteracao: iteration,
                SementeMestre: master,
                SementeCaso: caseSeed,
                Voo: seedFlight.Name,
                ArquivoVoo: seedFlight.InputPath,
                Aviao: aircraft,
                EscolhaMissao: missionPick,
                Mutacoes: string.Join(";", mutations),
                Caos: string.Join(";", chaos),
                Estado: string.Join(";", state));
        }

        private static int NextIndex(IRandomSource rng, int count)
        {
            int idx = (int)(rng.NextDouble() * count);
            return Math.Clamp(idx, 0, count - 1);
        }

        private static int SampleCount(IRandomSource rng, double[] weights)
        {
            double r = rng.NextDouble();
            double acc = 0.0;
            for (int i = 0; i < weights.Length; i++)
            {
                acc += weights[i];
                if (r < acc)
                {
                    return i;
                }
            }
            return weights.Length - 1;
        }

        private static List<string> SampleDistinctCompatible(IRandomSource rng, string[] tokens, int count)
        {
            var pool = new List<string>(tokens);
            var chosen = new List<string>(count);

            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                string pick = pool[NextIndex(rng, pool.Count)];
                chosen.Add(pick);
                pool.RemoveAll(t =>
                    string.Equals(t, pick, StringComparison.OrdinalIgnoreCase) ||
                    FuzzProfile.AreExclusive(t, pick));
            }

            return chosen;
        }
    }
}
