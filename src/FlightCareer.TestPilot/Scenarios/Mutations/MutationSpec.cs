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
        Skid,
        Lights,
        TakeoffFlaps,
        LandingFlaps,
        CarbHeat,
        CarbIce,
        Weather,
        Divert,
        OffField,
        StopGo,
        GroundFuel
    }

    public sealed record MutationItem(MutationKind Kind, double? Value, int? TouchdownIndex, string? TextValue = null);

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

            ValidateCombinations(items);

            return items;
        }

        private static void ValidateCombinations(IReadOnlyList<MutationItem> items)
        {
            bool hasLights = false;
            bool hasNoLights = false;
            bool hasFlaps = false;
            bool hasNoFlaps = false;
            bool hasDivert = false;
            bool hasOffField = false;

            for (int i = 0; i < items.Count; i++)
            {
                switch (items[i].Kind)
                {
                    case MutationKind.Lights:
                        hasLights = true;
                        break;
                    case MutationKind.NoLights:
                        hasNoLights = true;
                        break;
                    case MutationKind.TakeoffFlaps:
                    case MutationKind.LandingFlaps:
                        hasFlaps = true;
                        break;
                    case MutationKind.NoFlaps:
                        hasNoFlaps = true;
                        break;
                    case MutationKind.Divert:
                        hasDivert = true;
                        break;
                    case MutationKind.OffField:
                        hasOffField = true;
                        break;
                }
            }

            if (hasLights && hasNoLights)
            {
                throw new ArgumentException("Não é possível combinar 'lights' com 'nolights' em --mutate.");
            }

            if (hasFlaps && hasNoFlaps)
            {
                throw new ArgumentException("Não é possível combinar 'toflaps'/'ldgflaps' com 'noflaps' em --mutate.");
            }

            if (hasDivert && hasOffField)
            {
                throw new ArgumentException("Não é possível combinar 'divert' com 'offfield' em --mutate.");
            }
        }

        private static MutationItem ParseItem(string token)
        {
            int eqIdx = token.IndexOf('=');
            string name = (eqIdx >= 0 ? token[..eqIdx] : token).Trim().ToLowerInvariant();
            string? valPart = eqIdx >= 0 ? token[(eqIdx + 1)..].Trim() : null;

            if (eqIdx < 0 && name.StartsWith("stopgo@", StringComparison.Ordinal))
            {
                int atPos = token.IndexOf('@');
                name = "stopgo";
                valPart = token[atPos..].Trim();
            }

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
                "lights" => ParseLights(token, valPart),
                "toflaps" => ParseIntRange(MutationKind.TakeoffFlaps, token, valPart, min: 0, max: 8),
                "ldgflaps" => ParseIntRange(MutationKind.LandingFlaps, token, valPart, min: 0, max: 8),
                "carbheat" => ParseEnumText(MutationKind.CarbHeat, token, valPart, "on", "off", "random", "need"),
                "carbice" => ParseBoundedScalar(MutationKind.CarbIce, token, valPart, min: -40.0, minInclusive: true, max: 40.0, maxInclusive: true),
                "weather" => ParseEnumText(MutationKind.Weather, token, valPart, "claro", "vento", "chuva", "neve", "gelo", "nevoeiro"),
                "divert" => ParseBoundedScalar(MutationKind.Divert, token, valPart, min: 3.0, minInclusive: true, max: 150.0, maxInclusive: true),
                "offfield" => ParseFlagOnly(MutationKind.OffField, token, valPart),
                "stopgo" => ParseStopGo(token, valPart),
                "groundfuel" => ParseBoundedScalar(MutationKind.GroundFuel, token, valPart, min: 0.0, minInclusive: false, max: 500.0, maxInclusive: true),
                _ => throw new ArgumentException($"Mutação desconhecida: '{name}'. Permitidas: vs, g, bank, tdspeed, noflaps, nolights, engcut, taxispeed, steer, brakes, skid, lights, toflaps, ldgflaps, carbheat, carbice, weather, divert, offfield, stopgo, groundfuel.")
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

        private static MutationItem ParseLights(string token, string? valPart)
        {
            if (token.Contains('@'))
            {
                throw new ArgumentException($"A mutação '{token}' não aceita '@n'.");
            }

            if (valPart == null)
            {
                return new MutationItem(MutationKind.Lights, null, null, null);
            }

            if (valPart == "0")
            {
                return new MutationItem(MutationKind.Lights, null, null, "0");
            }

            string upper = valPart.ToUpperInvariant();
            bool hasP = false, hasT = false, hasB = false, hasS = false, hasN = false;
            foreach (char ch in upper)
            {
                switch (ch)
                {
                    case 'P': hasP = true; break;
                    case 'T': hasT = true; break;
                    case 'B': hasB = true; break;
                    case 'S': hasS = true; break;
                    case 'N': hasN = true; break;
                    default:
                        throw new ArgumentException($"Valor inválido para lights em --mutate '{token}'. Use letras de PTBSN ou '0'.");
                }
            }

            string canonical = string.Concat(
                hasP ? "P" : string.Empty,
                hasT ? "T" : string.Empty,
                hasB ? "B" : string.Empty,
                hasS ? "S" : string.Empty,
                hasN ? "N" : string.Empty);

            return new MutationItem(MutationKind.Lights, null, null, canonical);
        }

        private static MutationItem ParseIntRange(MutationKind kind, string token, string? valPart, int min, int max)
        {
            if (token.Contains('@'))
            {
                throw new ArgumentException($"A mutação '{token}' não aceita '@n'.");
            }

            if (valPart == null)
            {
                return new MutationItem(kind, null, null);
            }

            if (!int.TryParse(valPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                throw new ArgumentException($"Valor inteiro inválido em --mutate '{token}'.");
            }

            if (value < min || value > max)
            {
                throw new ArgumentException($"Valor fora da faixa em --mutate '{token}'. Use inteiro de {min} a {max}.");
            }

            return new MutationItem(kind, value, null);
        }

        private static MutationItem ParseEnumText(MutationKind kind, string token, string? valPart, params string[] allowed)
        {
            if (token.Contains('@'))
            {
                throw new ArgumentException($"A mutação '{token}' não aceita '@n'.");
            }

            if (valPart == null)
            {
                return new MutationItem(kind, null, null, null);
            }

            string normalized = valPart.ToLowerInvariant();
            foreach (string candidate in allowed)
            {
                if (normalized == candidate)
                {
                    return new MutationItem(kind, null, null, candidate);
                }
            }

            throw new ArgumentException($"Valor inválido em --mutate '{token}'. Permitidos: {string.Join(", ", allowed)}.");
        }

        private static MutationItem ParseStopGo(string token, string? valPart)
        {
            if (valPart == null)
            {
                return new MutationItem(MutationKind.StopGo, null, null);
            }

            int atIdx = valPart.IndexOf('@');
            string numRaw = (atIdx >= 0 ? valPart[..atIdx] : valPart).Trim();
            string? tdRaw = atIdx >= 0 ? valPart[(atIdx + 1)..].Trim() : null;

            int? tglIndex = null;
            if (atIdx >= 0)
            {
                if (string.IsNullOrEmpty(tdRaw) ||
                    !int.TryParse(tdRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) ||
                    idx < 1)
                {
                    throw new ArgumentException($"Índice de TGL inválido em --mutate '{token}'. Use @n com n >= 1.");
                }
                tglIndex = idx;
            }

            double? minutes = null;
            if (numRaw.Length > 0)
            {
                if (!double.TryParse(numRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ||
                    !double.IsFinite(parsed))
                {
                    throw new ArgumentException($"Valor numérico inválido em --mutate '{token}'.");
                }

                if (parsed < 0.5 || parsed > 60.0)
                {
                    throw new ArgumentException($"Valor fora da faixa em --mutate '{token}'. Use minutos >= 0.5 e <= 60.");
                }

                minutes = parsed;
            }
            else if (atIdx < 0)
            {
                throw new ArgumentException($"Valor inválido em --mutate '{token}'.");
            }

            return new MutationItem(MutationKind.StopGo, minutes, tglIndex);
        }
    }
}
