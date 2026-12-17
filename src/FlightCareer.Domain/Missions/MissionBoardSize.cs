using System;
using System.Globalization;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Quantidade de contratos no quadro de um aeroporto. O valor médio depende do tier e varia
    /// <see cref="Variation"/> para mais ou para menos, por aeroporto e por dia.
    /// </summary>
    public static class MissionBoardSize
    {
        /// <summary>Variação em torno da média (1/6: tier 3 vai de 50 a 70).</summary>
        public const double Variation = 1.0 / 6.0;

        /// <summary>Média de contratos por tier.</summary>
        public static int Average(int tier) => tier switch
        {
            1 => 200, // Grandes hubs internacionais
            2 => 120, // Regionais médios, capitais estaduais, polos de instrução
            3 => 60,  // Municipais, interior, aeroclubes locais
            _ => 25   // Pistas remotas, não pavimentadas, fazendas
        };

        /// <summary>Menor e maior quantidade possível no tier.</summary>
        public static (int Min, int Max) Range(int tier)
        {
            int average = Average(tier);
            int delta = (int)Math.Round(average * Variation);
            return (average - delta, average + delta);
        }

        /// <summary>
        /// Cota do dia. É fixa para o mesmo aeroporto e dia de propósito: se fosse sorteada a cada atualização,
        /// a reposição (que só acrescenta) levaria o quadro sempre ao máximo.
        /// </summary>
        public static int ForDay(string icao, int tier, DateTime day)
        {
            var (min, max) = Range(tier);
            int seed = CargoKindCatalog.StableSeed(
                "board_size",
                (icao ?? string.Empty).Trim().ToUpperInvariant(),
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            return min + (int)((uint)seed % (uint)(max - min + 1));
        }
    }
}
