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
            IReadOnlyList<HangarAircraft> hangar)
        {
            if (seeds == null || seeds.Count == 0)
            {
                throw new ArgumentException("Nenhuma semente de voo disponível para sorteio.", nameof(seeds));
            }
            ArgumentNullException.ThrowIfNull(hangar);

            int caseSeed = CaseSeed(master, iteration);
            var rng = new SystemRandomSource(caseSeed);

            // 1. Voo semente
            var seedFlight = seeds[NextIndex(rng, seeds.Count)];

            // 2. Avião (50% null = automático pelo título, 50% uniforme entre prefixos compatíveis do hangar)
            string? seedModel = seedFlight.AircraftModel ?? SeedFlightLibrary.ResolveModelFromTitle(
                seedFlight.AircraftTitle ?? SeedFlightLibrary.ExtractFirstTelTitle(seedFlight.Timeline),
                hangar.Select(h => h.Model));
            var compatibleHangar = string.IsNullOrWhiteSpace(seedModel)
                ? new List<HangarAircraft>()
                : hangar.Where(h => string.Equals(h.Model, seedModel, StringComparison.OrdinalIgnoreCase)).ToList();

            string? aircraft = null;
            bool useExplicitAircraft = rng.NextDouble() < FuzzProfile.ExplicitAircraftProbability;
            if (useExplicitAircraft && compatibleHangar.Count > 0)
            {
                aircraft = compatibleHangar[NextIndex(rng, compatibleHangar.Count)].Prefix;
            }

            // 2b. Cadeia de 2 pernas (15% entre sementes encadeáveis, sem mutações/caos/estado)
            if (seedFlight.IsChainable && rng.NextDouble() < FuzzProfile.ChainProbability)
            {
                return new FuzzCase(
                    Iteracao: iteration,
                    SementeMestre: master,
                    SementeCaso: caseSeed,
                    Voo: seedFlight.Name,
                    ArquivoVoo: seedFlight.InputPath,
                    Aviao: aircraft,
                    EscolhaMissao: "melhor",
                    Mutacoes: string.Empty,
                    Caos: string.Empty,
                    Estado: string.Empty,
                    Inicio: string.IsNullOrWhiteSpace(seedFlight.Start) ? "auto" : seedFlight.Start,
                    Desfecho: string.IsNullOrWhiteSpace(seedFlight.ChainExpect) ? "auto" : seedFlight.ChainExpect,
                    Pernas: 2);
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

            // 4b. Combinação de rota (25 %)
            if (rng.NextDouble() < FuzzProfile.RouteProbability && FuzzProfile.RouteCombos.Length > 0)
            {
                string combo = FuzzProfile.RouteCombos[NextIndex(rng, FuzzProfile.RouteCombos.Length)];
                foreach (var token in combo.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (FuzzProfile.IsCompatibleWithAll(token, mutations))
                    {
                        mutations.Add(token);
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
                Estado: string.Join(";", state),
                Inicio: string.IsNullOrWhiteSpace(seedFlight.Start) ? "auto" : seedFlight.Start,
                Desfecho: string.IsNullOrWhiteSpace(seedFlight.Expect) ? "auto" : seedFlight.Expect);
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
