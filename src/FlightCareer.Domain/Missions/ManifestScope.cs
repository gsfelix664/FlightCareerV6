using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    public sealed record ManifestSplit(IReadOnlyList<Mission> OnBoard, IReadOnlyList<Mission> Elsewhere);

    public static class ManifestScope
    {
        /// <summary>
        /// Retorna true se o contrato está no aeródromo da aeronave (OriginICAO == local, sem caixa, com Trim).
        /// Local nulo ou vazio retorna true (compatibilidade legado).
        /// </summary>
        public static bool IsAtAircraft(Mission mission, string? aircraftLocationIcao)
        {
            ArgumentNullException.ThrowIfNull(mission);

            if (string.IsNullOrWhiteSpace(aircraftLocationIcao))
            {
                return true;
            }

            string origin = (mission.OriginICAO ?? string.Empty).Trim();
            string location = aircraftLocationIcao.Trim();
            return string.Equals(origin, location, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Separa os contratos aceitos preservando a ordem de entrada.
        /// Considera somente IsAccepted == true; contratos não aceitos são ignorados.
        /// </summary>
        public static ManifestSplit Split(IEnumerable<Mission> accepted, string? aircraftLocationIcao)
        {
            if (accepted == null)
            {
                return new ManifestSplit(Array.Empty<Mission>(), Array.Empty<Mission>());
            }

            var onBoard = new List<Mission>();
            var elsewhere = new List<Mission>();

            foreach (var mission in accepted)
            {
                if (mission == null || !mission.IsAccepted)
                {
                    continue;
                }

                if (IsAtAircraft(mission, aircraftLocationIcao))
                {
                    onBoard.Add(mission);
                }
                else
                {
                    elsewhere.Add(mission);
                }
            }

            return new ManifestSplit(onBoard, elsewhere);
        }

        /// <summary>
        /// Texto de aviso em português para contratos aceitos em outros aeródromos, ou string.Empty se vazio.
        /// </summary>
        public static string ElsewhereWarning(IReadOnlyList<Mission> elsewhere)
        {
            if (elsewhere == null || elsewhere.Count == 0)
            {
                return string.Empty;
            }

            const int MaxListed = 3;
            var listed = elsewhere
                .Take(MaxListed)
                .Select(m =>
                {
                    string title = string.IsNullOrWhiteSpace(m.Title) ? "Contrato" : m.Title.Trim();
                    string icao = string.IsNullOrWhiteSpace(m.OriginICAO) ? "---" : m.OriginICAO.Trim().ToUpperInvariant();
                    return $"{title} ({icao})";
                });

            string items = string.Join("; ", listed);
            int remaining = elsewhere.Count - MaxListed;
            string suffix = remaining > 0 ? $" e mais {remaining}." : ".";

            return elsewhere.Count == 1
                ? $"1 contrato aceito está em outro aeródromo e não vai neste voo: {items}{suffix}"
                : $"{elsewhere.Count} contratos aceitos estão em outros aeródromos e não vão neste voo: {items}{suffix}";
        }
    }
}
