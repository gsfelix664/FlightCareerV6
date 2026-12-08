using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public enum MutationKind
    {
        Vs,
        G,
        Bank,
        TdSpeed,
        NoFlaps,
        NoLights,
        EngCut,
        TaxiSpeed,
        Steer,
        Brakes,
        Skid
    }

    public sealed record MutationItem(MutationKind Kind, double? Value, int? TouchdownIndex);

    /// <summary>
    /// Faz o parse e a validação da lista de mutações (<c>--mutate</c>).
    /// </summary>
    public static class MutationSpec
    {
        public static IReadOnlyList<MutationItem> Parse(string? raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return Array.Empty<MutationItem>();
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new ArgumentException("Especificação de --mutate vazia.");
            }

            var parts = raw.Split(';');
            var items = new List<MutationItem>(parts.Length);

            foreach (var part in parts)
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0)
                {
                    throw new ArgumentException($"Item vazio na lista de --mutate: '{raw}'.");
                }

                items.Add(ParseItem(trimmed));
            }

            return items;
        }

        private static MutationItem ParseItem(string token)
        {
            int eqIdx = token.IndexOf('=');
            string name = (eqIdx >= 0 ? token[..eqIdx] : token).Trim().ToLowerInvariant();
            string? valPart = eqIdx >= 0 ? token[(eqIdx + 1)..].Trim() : null;

            if (eqIdx >= 0 && string.IsNullOrEmpty(valPart))
            {
                throw new ArgumentException($"Valor ausente após '=' em --mutate '{token}'.");
            }

            return name switch
            {
                "vs" => ParseTouchdownMutation(MutationKind.Vs, token, valPart, allowZero: false, allowNegative: false),
                "g" => ParseTouchdownMutation(MutationKind.G, token, valPart, allowZero: false, allowNegative: false),
                "bank" => ParseTouchdownMutation(MutationKind.Bank, token, valPart, allowZero: true, allowNegative: false),
                "tdspeed" => ParseTouchdownMutation(MutationKind.TdSpeed, token, valPart, allowZero: true, allowNegative: true),
                "noflaps" => ParseFlagOnly(MutationKind.NoFlaps, token, valPart),
                "nolights" => ParseFlagOnly(MutationKind.NoLights, token, valPart),
                "engcut" => ParseEngCut(token, valPart),
                "taxispeed" => ParseBoundedScalar(MutationKind.TaxiSpeed, token, valPart, min: 0.0, minInclusive: false, max: 5.0, maxInclusive: true),
                "steer" => ParseBoundedScalar(MutationKind.Steer, token, valPart, min: 0.0, minInclusive: false, max: 3.0, maxInclusive: true),
                "brakes" => ParseBoundedScalar(MutationKind.Brakes, token, valPart, min: 0.0, minInclusive: true, max: 1.0, maxInclusive: true),
                "skid" => ParseBoundedScalar(MutationKind.Skid, token, valPart, min: 0.0, minInclusive: false, max: 30.0, maxInclusive: true),
                _ => throw new ArgumentException($"Mutação desconhecida: '{name}'. Permitidas: vs, g, bank, tdspeed, noflaps, nolights, engcut, taxispeed, steer, brakes, skid.")
            };
        }

        private static MutationItem ParseTouchdownMutation(
            MutationKind kind,
            string token,
            string? valPart,
            bool allowZero,
            bool allowNegative)
        {
            if (valPart == null)
            {
                return new MutationItem(kind, null, null);
            }

            int atIdx = valPart.IndexOf('@');
            string numRaw = (atIdx >= 0 ? valPart[..atIdx] : valPart).Trim();
            string? tdRaw = atIdx >= 0 ? valPart[(atIdx + 1)..].Trim() : null;

            int? tdIndex = null;
            if (atIdx >= 0)
            {
                if (string.IsNullOrEmpty(tdRaw) ||
                    !int.TryParse(tdRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) ||
                    idx < 1)
                {
                    throw new ArgumentException($"Índice de toque inválido em --mutate '{token}'. Use @n com n >= 1.");
                }
                tdIndex = idx;
            }

            double? value = null;
            if (numRaw.Length > 0)
            {
                if (!double.TryParse(numRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ||
                    !double.IsFinite(parsed))
                {
                    throw new ArgumentException($"Valor numérico inválido em --mutate '{token}'.");
                }

                if (!allowNegative && parsed < 0.0)
                {
                    throw new ArgumentException($"Valor negativo não permitido em --mutate '{token}'.");
                }

                if (!allowZero && parsed <= 0.0)
                {
                    throw new ArgumentException($"Valor deve ser > 0 em --mutate '{token}'.");
                }

                value = parsed;
            }
            else if (atIdx < 0)
            {
                throw new ArgumentException($"Valor inválido em --mutate '{token}'.");
            }

            return new MutationItem(kind, value, tdIndex);
        }

        private static MutationItem ParseFlagOnly(MutationKind kind, string token, string? valPart)
        {
            if (valPart != null || token.Contains('@'))
            {
                throw new ArgumentException($"A mutação '{token}' não aceita valor nem '@n'.");
            }

            return new MutationItem(kind, null, null);
        }

        private static MutationItem ParseEngCut(string token, string? valPart)
        {
            if (token.Contains('@'))
            {
                throw new ArgumentException($"A mutação 'engcut' não aceita '@n' ('{token}').");
            }

            if (valPart == null)
            {
                return new MutationItem(MutationKind.EngCut, null, null);
            }

            if (!double.TryParse(valPart, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
                !double.IsFinite(seconds) ||
                seconds < 0.0)
            {
                throw new ArgumentException($"Tempo inválido para engcut em --mutate '{token}'. Use segundos >= 0.");
            }

            return new MutationItem(MutationKind.EngCut, seconds, null);
        }

        private static MutationItem ParseBoundedScalar(
            MutationKind kind,
            string token,
            string? valPart,
            double min,
            bool minInclusive,
            double max,
            bool maxInclusive)
        {
            if (token.Contains('@'))
            {
                throw new ArgumentException($"A mutação '{token}' não aceita '@n'.");
            }

            if (valPart == null)
            {
                return new MutationItem(kind, null, null);
            }

            if (!double.TryParse(valPart, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                !double.IsFinite(value))
            {
                throw new ArgumentException($"Valor numérico inválido em --mutate '{token}'.");
            }

            bool lowOk = minInclusive ? value >= min : value > min;
            bool highOk = maxInclusive ? value <= max : value < max;
            if (!lowOk || !highOk)
            {
                string lowOp = minInclusive ? ">=" : ">";
                string highOp = maxInclusive ? "<=" : "<";
                throw new ArgumentException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Valor fora da faixa em --mutate '{token}'. Use valor {lowOp} {min:G} e {highOp} {max:G}."));
            }

            return new MutationItem(kind, value, null);
        }
    }
}
