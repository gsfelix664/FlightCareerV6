using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCareer.TestPilot.Scenarios.Chaos
{
    public enum ChaosKind
    {
        FuelZero,
        Teleport,
        SlewAir,
        Pause,
        Ctd,
        Refinish
    }

    public sealed record ChaosItem(ChaosKind Kind, double? TimeOffsetSeconds, double? SecondaryValue);

    /// <summary>
    /// Faz o parse e a validação da lista de eventos de caos (<c>--chaos</c>).
    /// </summary>
    public static class ChaosSpec
    {
        public static IReadOnlyList<ChaosItem> Parse(string? raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return Array.Empty<ChaosItem>();
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new ArgumentException("Especificação de --chaos vazia.");
            }

            var parts = raw.Split(';');
            var items = new List<ChaosItem>(parts.Length);

            foreach (var part in parts)
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0)
                {
                    throw new ArgumentException($"Item vazio na lista de --chaos: '{raw}'.");
                }

                items.Add(ParseItem(trimmed));
            }

            return items;
        }

        private static ChaosItem ParseItem(string token)
        {
            int eqIdx = token.IndexOf('=');
            string name = (eqIdx >= 0 ? token[..eqIdx] : token).Trim().ToLowerInvariant();
            string? valPart = eqIdx >= 0 ? token[(eqIdx + 1)..].Trim() : null;

            if (eqIdx >= 0 && string.IsNullOrEmpty(valPart))
            {
                throw new ArgumentException($"Valor ausente após '=' em --chaos '{token}'.");
            }

            return name switch
            {
                "fuelzero" => ParseSingleTime(ChaosKind.FuelZero, token, valPart),
                "ctd" => ParseSingleTime(ChaosKind.Ctd, token, valPart),
                "teleport" => ParseTimeAndPositiveSecondary(ChaosKind.Teleport, token, valPart),
                "slewair" => ParseTimeAndPositiveSecondary(ChaosKind.SlewAir, token, valPart),
                "pause" => ParseTimeAndPositiveSecondary(ChaosKind.Pause, token, valPart),
                "refinish" => ParseNoValue(ChaosKind.Refinish, valPart),
                _ => throw new ArgumentException($"Caos desconhecido: '{name}'. Permitidos: fuelzero, teleport, slewair, pause, ctd, refinish.")
            };
        }

        private static ChaosItem ParseNoValue(ChaosKind kind, string? valPart)
        {
            if (valPart != null)
            {
                throw new ArgumentException("o caos 'refinish' não aceita valor");
            }

            return new ChaosItem(kind, null, null);
        }

        private static ChaosItem ParseSingleTime(ChaosKind kind, string token, string? valPart)
        {
            if (valPart == null)
            {
                return new ChaosItem(kind, null, null);
            }

            if (valPart.Contains(','))
            {
                throw new ArgumentException($"O caos '{token}' aceita apenas um valor numérico (tempo em segundos).");
            }

            double t = ParseNonNegativeDouble(valPart, token);
            return new ChaosItem(kind, t, null);
        }

        private static ChaosItem ParseTimeAndPositiveSecondary(ChaosKind kind, string token, string? valPart)
        {
            if (valPart == null)
            {
                return new ChaosItem(kind, null, null);
            }

            var pieces = valPart.Split(',');
            if (pieces.Length > 2)
            {
                throw new ArgumentException($"Formato inválido em --chaos '{token}'. Use 'nome', 'nome=t' ou 'nome=t,valor'.");
            }

            double t = ParseNonNegativeDouble(pieces[0].Trim(), token);
            double? secondary = null;

            if (pieces.Length == 2)
            {
                secondary = ParsePositiveDouble(pieces[1].Trim(), token);
            }

            return new ChaosItem(kind, t, secondary);
        }

        private static double ParseNonNegativeDouble(string raw, string token)
        {
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                !double.IsFinite(value) ||
                value < 0.0)
            {
                throw new ArgumentException($"Tempo inválido em --chaos '{token}'. Use segundos >= 0.");
            }
            return value;
        }

        private static double ParsePositiveDouble(string raw, string token)
        {
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                !double.IsFinite(value) ||
                value <= 0.0)
            {
                throw new ArgumentException($"Valor secundário inválido em --chaos '{token}'. Use número > 0.");
            }
            return value;
        }
    }
}
