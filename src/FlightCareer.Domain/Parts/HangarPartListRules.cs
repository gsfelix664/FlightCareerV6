using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FlightCareer.Domain.Parts
{
    /// <summary>Regras puras de busca, filtragem e expansão da lista completa de peças no Hangar.</summary>
    public static class HangarPartListRules
    {
        /// <summary>Compara o nome da peça com a consulta ignorando acentos, maiúsculas/minúsculas e espaços nas pontas.</summary>
        public static bool MatchesSearch(string name, string? query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            if (string.IsNullOrEmpty(name)) return false;

            string normalizedName = RemoveDiacritics(name);
            string normalizedQuery = RemoveDiacritics(query.Trim());
            return normalizedName.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Retorna verdadeiro quando a peça satisfaz simultaneamente o filtro e a busca textual.</summary>
        public static bool Matches(PartDisplayInfo display, string name, HangarPartFilter filter, string? query)
        {
            if (display == null) throw new ArgumentNullException(nameof(display));
            return PartHangarView.MatchesFilter(display, filter) && MatchesSearch(name, query);
        }

        /// <summary>Retorna o primeiro índice com o pior estado segundo <see cref="HangarZoneOrder.Rank"/>, ou -1 se vazia.</summary>
        public static int DefaultExpandedIndex(IReadOnlyList<PartDisplayState> states)
        {
            if (states == null || states.Count == 0) return -1;

            int bestIndex = 0;
            int bestRank = HangarZoneOrder.Rank(states[0]);
            for (int i = 1; i < states.Count; i++)
            {
                int rank = HangarZoneOrder.Rank(states[i]);
                if (rank < bestRank)
                {
                    bestRank = rank;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        /// <summary>Modo uma-categoria-por-vez vale apenas sem filtro ativo, sem busca e sem "Expandir todas".</summary>
        public static bool IsSingleOpen(HangarPartFilter filter, string? query, bool expandedAll)
            => filter == HangarPartFilter.All && string.IsNullOrWhiteSpace(query) && !expandedAll;

        /// <summary>Calcula o próximo estado de expansão ao alternar uma categoria.</summary>
        public static bool[] ApplyToggle(IReadOnlyList<bool> expanded, int index, bool singleOpen)
        {
            if (expanded == null) throw new ArgumentNullException(nameof(expanded));

            var result = new bool[expanded.Count];
            if (index < 0 || index >= expanded.Count)
            {
                for (int i = 0; i < expanded.Count; i++) result[i] = expanded[i];
                return result;
            }

            bool nextValue = !expanded[index];
            if (singleOpen)
            {
                if (nextValue)
                {
                    result[index] = true;
                }
                return result;
            }

            for (int i = 0; i < expanded.Count; i++) result[i] = expanded[i];
            result[index] = nextValue;
            return result;
        }

        private static string RemoveDiacritics(string text)
        {
            string decomposed = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
