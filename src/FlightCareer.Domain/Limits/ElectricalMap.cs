using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Limits
{
    /// <summary>
    /// Mapa elétrico levantado por aeronave (índices globais de circuitos em systems.cfg / CIRCUIT BREAKER PULLED:n).
    /// </summary>
    public sealed record ElectricalMap(
        IReadOnlyDictionary<string, int> Circuits,
        bool BreakersResettable,
        string Source)
    {
        public const string FlapMotor = "flapMotor";

        /// <summary>
        /// Retorna o índice global do circuito (sem diferenciar maiúsculas), ou null se não mapeado.
        /// </summary>
        public int? CircuitIndex(string? key)
        {
            if (string.IsNullOrWhiteSpace(key) || Circuits == null)
                return null;

            if (Circuits.TryGetValue(key, out int direct))
                return direct;

            foreach (var kv in Circuits)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }

            return null;
        }
    }
}
