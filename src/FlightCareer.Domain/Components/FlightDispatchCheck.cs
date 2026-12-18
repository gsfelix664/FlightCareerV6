using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;

namespace FlightCareer.Domain.Components
{
    /// <summary>Motivo que impede o despacho de um voo (título e texto para o aviso ao jogador).</summary>
    public sealed record DispatchBlock(string Title, string Message);

    /// <summary>
    /// Checagem única de despacho: a aeronave pode iniciar um voo? Usa as mesmas regras do status do Hangar
    /// (perda total, interdição, peça quebrada que bloqueia voo), para que o que o Hangar mostra como
    /// "PERDA TOTAL"/"INTERDITADA" não possa decolar.
    /// </summary>
    public static class FlightDispatchCheck
    {
        public static DispatchBlock? Evaluate(
            PilotAircraft aircraft,
            IEnumerable<AircraftComponent> components,
            IEnumerable<AircraftPart> parts,
            PartCatalog? partCatalog)
        {
            if (AircraftStatusEvaluator.IsDestroyed(components))
                return new DispatchBlock("Aeronave Destruída",
                    $"Voo não autorizado! A aeronave {aircraft.Prefix} sofreu PERDA TOTAL.\n\nAcione o seguro ou descarte-a no Hangar.");

            if (aircraft.IsInterdicted)
                return new DispatchBlock("Aeronave Interditada",
                    $"Voo não autorizado! A aeronave {aircraft.Prefix} está INTERDITADA.\n\nMotivo: {aircraft.InterdictionReason}\n\nRealize a manutenção regulatória obrigatória no Hangar antes da decolagem.");

            if (partCatalog != null)
            {
                var grounding = PartAirworthiness.GroundingParts(parts, partCatalog);
                if (grounding.Count > 0)
                {
                    string nomes = string.Join(", ", grounding.Select(p => partCatalog.Get(p.PartId)?.Name ?? p.PartId).Distinct());
                    return new DispatchBlock("Aeronave Interditada",
                        $"Voo não autorizado! A aeronave {aircraft.Prefix} tem peça quebrada que impede o voo: {nomes}.\n\nTroque a peça no Hangar antes da decolagem.");
                }
            }

            return null;
        }
    }
}
