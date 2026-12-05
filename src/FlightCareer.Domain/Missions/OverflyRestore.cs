using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Auxilia a restauração segura de pontos de sobrevoo no rastreador compartilhado do HUD.
    /// </summary>
    public static class OverflyRestore
    {
        /// <summary>
        /// Retorna apenas os identificadores de sobrevoo que pertencem a uma única missão ativa.
        /// Identificadores presentes em duas ou mais missões ficam excluídos para evitar crédito cruzado no HUD.
        /// </summary>
        public static HashSet<string> UniqueIdents(IEnumerable<(Guid Id, IEnumerable<string> Idents)>? missionIdents)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (missionIdents == null) return result;

            var owners = new Dictionary<string, (Guid MissionId, bool Shared)>(StringComparer.OrdinalIgnoreCase);

            foreach (var (id, idents) in missionIdents)
            {
                if (idents == null) continue;
                foreach (var raw in idents)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string ident = raw.Trim();

                    if (!owners.TryGetValue(ident, out var state))
                    {
                        owners[ident] = (id, false);
                    }
                    else if (!state.Shared && state.MissionId != id)
                    {
                        owners[ident] = (state.MissionId, true);
                    }
                }
            }

            foreach (var (ident, state) in owners)
            {
                if (!state.Shared)
                {
                    result.Add(ident);
                }
            }

            return result;
        }
    }
}
