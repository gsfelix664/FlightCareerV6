using System;
using System.Collections.Generic;

namespace FlightCareer.TestPilot.Fuzz
{
    /// <summary>
    /// Pesos, listas de tokens e exclusões mútuas do sorteio do lote <c>fuzz</c>.
    /// Mutações novas (ex.: H-4d) entram apenas nestes arrays.
    /// </summary>
    public static class FuzzProfile
    {
        /// <summary>Probabilidade de sortear uma aeronave explícita do hangar (caso contrário usa seleção automática por título).</summary>
        public const double ExplicitAircraftProbability = 0.50;

        /// <summary>Probabilidade de usar <c>--mission-pick aleatoria</c> em vez de <c>melhor</c>.</summary>
        public const double RandomMissionProbability = 0.30;

        /// <summary>Pesos para sortear 0, 1, 2, 3 ou 4 mutações por caso (soma = 1,00).</summary>
        public static readonly double[] MutationCountWeights = { 0.20, 0.30, 0.25, 0.15, 0.10 };

        /// <summary>Em 1 de cada 3 casos com >= 1 mutação, força ao menos uma mutação de solo para exercitar pneus e freios.</summary>
        public const double ForceGroundMutationProbability = 1.0 / 3.0;

        /// <summary>Pesos para sortear 0, 1 ou 2 eventos de caos por caso (soma = 1,00).</summary>
        public static readonly double[] ChaosCountWeights = { 0.50, 0.35, 0.15 };

        /// <summary>Pesos para sortear 0, 1 ou 2 alterações de estado inicial por caso (soma = 1,00).</summary>
        public static readonly double[] StateCountWeights = { 0.50, 0.35, 0.15 };

        /// <summary>Todos os tokens elegíveis para <c>--mutate</c> (sem valor; valores sorteados pelo TimelineMutator).</summary>
        public static readonly string[] MutationTokens =
        {
            "vs",
            "g",
            "bank",
            "tdspeed",
            "noflaps",
            "nolights",
            "engcut",
            "taxispeed",
            "steer",
            "brakes",
            "skid",
            "lights",
            "toflaps",
            "ldgflaps",
            "carbheat",
            "carbice",
            "weather"
        };

        /// <summary>Subconjunto de mutações voltadas ao solo (táxi, direção, freios e derrapagem).</summary>
        public static readonly string[] GroundMutationTokens =
        {
            "taxispeed",
            "steer",
            "brakes",
            "skid"
        };

        /// <summary>Probabilidade de sortear uma cadeia de duas pernas entre sementes encadeáveis (sem mutações, caos nem estado).</summary>
        public const double ChainProbability = 0.15;

        /// <summary>Probabilidade de adicionar uma combinação de rota ao <c>--mutate</c> do caso no <c>fuzz</c>.</summary>
        public const double RouteProbability = 0.25;

        /// <summary>Combinações de rota sorteadas separadamente das mutações comuns.</summary>
        public static readonly string[] RouteCombos =
        {
            "divert",
            "offfield",
            "stopgo",
            "stopgo;groundfuel",
            "groundfuel",
            "divert;groundfuel"
        };

        /// <summary>Tokens pertencentes às mutações de rota.</summary>
        public static readonly string[] RouteMutationTokens =
        {
            "divert",
            "offfield",
            "stopgo",
            "groundfuel"
        };

        /// <summary>Tokens elegíveis para <c>--chaos</c>.</summary>
        public static readonly string[] ChaosTokens =
        {
            "fuelzero",
            "teleport",
            "slewair",
            "pause",
            "ctd",
            "refinish"
        };

        /// <summary>Tokens elegíveis para <c>--state</c>.</summary>
        public static readonly string[] StateTokens =
        {
            "wornparts",
            "fullparts",
            "balance",
            "inspdue",
            "tbo"
        };

        /// <summary>Pares de tokens mutuamente exclusivos dentro do mesmo caso.</summary>
        public static readonly (string First, string Second)[] ExclusivePairs =
        {
            ("ctd", "refinish"),
            ("wornparts", "fullparts"),
            ("lights", "nolights"),
            ("toflaps", "noflaps"),
            ("ldgflaps", "noflaps"),
            ("divert", "offfield")
        };

        public static bool AreExclusive(string a, string b)
        {
            foreach (var (first, second) in ExclusivePairs)
            {
                if ((string.Equals(a, first, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(b, second, StringComparison.OrdinalIgnoreCase)) ||
                    (string.Equals(a, second, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(b, first, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsCompatibleWithAll(string candidate, IReadOnlyList<string> selected)
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (string.Equals(candidate, selected[i], StringComparison.OrdinalIgnoreCase) ||
                    AreExclusive(candidate, selected[i]))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
