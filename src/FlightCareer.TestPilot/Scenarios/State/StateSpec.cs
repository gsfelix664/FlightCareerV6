using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FlightCareer.TestPilot.Scenarios.State
{
    public enum StateMutationKind
    {
        WornParts,
        FullParts,
        Balance,
        InspDue,
        Tbo
    }

    public sealed record StateMutationItem(StateMutationKind Kind, double? Value);

    /// <summary>
    /// Faz o parse e a validação das mutações de estado inicial da carreira (<c>--state</c>).
    /// </summary>
    public static class StateSpec
    {
        public static IReadOnlyList<StateMutationItem> Parse(string? raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return Array.Empty<StateMutationItem>();
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new ArgumentException("Especificação de --state vazia.");
            }

            var parts = raw.Split(';');
            var items = new List<StateMutationItem>(parts.Length);

            foreach (var part in parts)
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0)
                {
                    throw new ArgumentException($"Item vazio na lista de --state: '{raw}'.");
                }

                items.Add(ParseItem(trimmed));
            }

            bool hasWorn = items.Any(i => i.Kind == StateMutationKind.WornParts);
            bool hasFull = items.Any(i => i.Kind == StateMutationKind.FullParts);
            if (hasWorn && hasFull)
            {
                throw new ArgumentException("Os estados 'wornparts' e 'fullparts' não podem ser usados juntos.");
            }

            return items;
        }

        private static StateMutationItem ParseItem(string token)
        {
            int eqIdx = token.IndexOf('=');
            string name = (eqIdx >= 0 ? token[..eqIdx] : token).Trim().ToLowerInvariant();
            string? valPart = eqIdx >= 0 ? token[(eqIdx + 1)..].Trim() : null;

            if (eqIdx >= 0 && string.IsNullOrEmpty(valPart))
            {
                throw new ArgumentException($"Valor ausente após '=' em --state '{token}'.");
            }

            return name switch
            {
                "wornparts" => ParseWornParts(token, valPart),
                "fullparts" => ParseNoValue(StateMutationKind.FullParts, name, valPart),
                "balance" => ParseBalance(token, valPart),
                "inspdue" => ParseNoValue(StateMutationKind.InspDue, name, valPart),
                "tbo" => ParseNoValue(StateMutationKind.Tbo, name, valPart),
                _ => throw new ArgumentException($"Estado desconhecido: '{name}'. Permitidos: wornparts, fullparts, balance, inspdue, tbo.")
            };
        }

        private static StateMutationItem ParseWornParts(string token, string? valPart)
        {
            if (valPart == null)
            {
                return new StateMutationItem(StateMutationKind.WornParts, null);
            }

            if (!int.TryParse(valPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count < 1)
            {
                throw new ArgumentException($"Valor inválido em --state '{token}'. Use um inteiro >= 1.");
            }

            return new StateMutationItem(StateMutationKind.WornParts, count);
        }

        private static StateMutationItem ParseBalance(string token, string? valPart)
        {
            if (valPart == null)
            {
                return new StateMutationItem(StateMutationKind.Balance, null);
            }

            if (!double.TryParse(valPart, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                !double.IsFinite(value))
            {
                throw new ArgumentException($"Valor numérico inválido em --state '{token}'.");
            }

            return new StateMutationItem(StateMutationKind.Balance, value);
        }

        private static StateMutationItem ParseNoValue(StateMutationKind kind, string name, string? valPart)
        {
            if (valPart != null)
            {
                throw new ArgumentException($"O estado '{name}' não aceita valor.");
            }

            return new StateMutationItem(kind, null);
        }
    }
}
