using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;

namespace FlightCareer.Domain.Parts
{
    public sealed record DefectRepairQuote(
        IReadOnlyList<AircraftPart> PartsToReplace,      // união (sem repetir Id) das peças ligadas
        IReadOnlyList<AircraftDefect> DefectsCharged,    // panes sem peça ligada: cobram RepairCost
        IReadOnlyList<AircraftDefect> DefectsIncluded,   // panes com peça ligada: custo 0, resolvidas pela troca
        double DefectsCost,                              // panes cobradas + inspeções (com teto da anual)
        int InspectionsCount = 0,                        // inspeções de ocorrência cobradas neste serviço
        double InspectionUnitCost = 0.0,                 // preço de cada uma (0 = usa o RepairCost gravado)
        double InspectionsCost = 0.0,                    // soma das inspeções, já com o teto
        double AnnualInspectionCost = 0.0)               // teto: preço da anual do avião
    {
        /// <summary>A soma das inspeções bateu no preço da anual.</summary>
        public bool InspectionsCapped => InspectionsCount > 0 && InspectionUnitCost > 0 && InspectionsCost < InspectionsCount * InspectionUnitCost - 0.005;

        /// <summary>Preço da linha de uma pane cobrada (inspeção pelo preço atual; demais pelo RepairCost).</summary>
        public double LineCost(AircraftDefect defect)
            => InspectionUnitCost > 0 && DefectCatalog.IsInspection(defect.Code) ? InspectionUnitCost : defect.RepairCost;
    }

    /// <summary>
    /// Vincula panes persistentes a peças físicas quebradas correspondentes e orça reparos unificados.
    /// </summary>
    public static class DefectPartLink
    {
        /// <summary>
        /// Peças instaladas e quebradas ligadas à pane. Pane nativa: candidatas do ID (ComponentIdFromCause) que estão IsBroken.
        /// Pane do addon ou sem ID: lista vazia (continua com o RepairCost próprio).
        /// </summary>
        public static IReadOnlyList<AircraftPart> LinkedBrokenParts(AircraftDefect defect, IEnumerable<AircraftPart> installedParts)
        {
            if (defect == null || defect.IsResolved || installedParts == null)
            {
                return Array.Empty<AircraftPart>();
            }

            int? nativeId = NativeWearFailureMap.ComponentIdFromCause(defect.Cause);
            if (!nativeId.HasValue)
            {
                return Array.Empty<AircraftPart>();
            }

            var candidates = NativeFailurePartMap.CandidatesFor(nativeId.Value);
            if (candidates.Count == 0)
            {
                return Array.Empty<AircraftPart>();
            }

            var candidateSet = candidates.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return installedParts
                .Where(p => p.IsBroken && candidateSet.Contains(p.PartId))
                .ToList();
        }

        /// <summary>
        /// Gera orçamento unificado de reparo para as panes abertas fornecidas.
        /// Panes com peças quebradas vinculadas são incluídas na troca física (custo da pane zero).
        /// Panes sem peças quebradas vinculadas cobram seu RepairCost normal.
        /// Com <paramref name="aircraftPurchasePrice"/>, as inspeções de ocorrência são cobradas pelo preço atual
        /// (40% da anual cada) e a soma delas não passa do preço da anual.
        /// </summary>
        public static DefectRepairQuote Quote(IEnumerable<AircraftDefect> defects, IEnumerable<AircraftPart> installedParts, double? aircraftPurchasePrice = null)
        {
            if (defects == null)
            {
                return new DefectRepairQuote(Array.Empty<AircraftPart>(), Array.Empty<AircraftDefect>(), Array.Empty<AircraftDefect>(), 0.0);
            }

            var openDefects = defects.Where(d => !d.IsResolved).ToList();
            var partsList = installedParts != null ? installedParts.ToList() : new List<AircraftPart>();

            var partsToReplace = new List<AircraftPart>();
            var seenPartIds = new HashSet<Guid>();
            var defectsCharged = new List<AircraftDefect>();
            var defectsIncluded = new List<AircraftDefect>();
            double defectsCost = 0.0;
            int inspections = 0;

            foreach (var defect in openDefects)
            {
                var linked = LinkedBrokenParts(defect, partsList);
                if (linked.Count > 0)
                {
                    defectsIncluded.Add(defect);
                    foreach (var part in linked)
                    {
                        if (seenPartIds.Add(part.Id))
                        {
                            partsToReplace.Add(part);
                        }
                    }
                }
                else
                {
                    defectsCharged.Add(defect);
                    if (aircraftPurchasePrice.HasValue && DefectCatalog.IsInspection(defect.Code))
                    {
                        inspections++;
                    }
                    else
                    {
                        defectsCost += defect.RepairCost;
                    }
                }
            }

            if (!aircraftPurchasePrice.HasValue)
            {
                return new DefectRepairQuote(partsToReplace, defectsCharged, defectsIncluded, Math.Round(defectsCost, 2));
            }

            double price = aircraftPurchasePrice.Value;
            double inspectionsCost = MaintenancePricing.EventInspectionBatchCost(inspections, price);
            return new DefectRepairQuote(partsToReplace, defectsCharged, defectsIncluded, Math.Round(defectsCost + inspectionsCost, 2),
                inspections, MaintenancePricing.EventInspectionCost(price), inspectionsCost, MaintenancePricing.AnnualInspectionCost(price));
        }

        /// <summary>
        /// Identifica quais panes abertas são resolvidas após a troca de um conjunto de peças.
        /// Uma pane é resolvida se possuir peças vinculadas quebradas e todas elas estiverem em <paramref name="replacedPartIds"/>.
        /// </summary>
        public static IReadOnlyList<AircraftDefect> ResolvedBy(IEnumerable<AircraftDefect> openDefects, IEnumerable<AircraftPart> installedParts, IReadOnlySet<Guid> replacedPartIds)
        {
            if (openDefects == null || installedParts == null || replacedPartIds == null || replacedPartIds.Count == 0)
            {
                return Array.Empty<AircraftDefect>();
            }

            var partsList = installedParts.ToList();
            var resolved = new List<AircraftDefect>();

            foreach (var defect in openDefects.Where(d => !d.IsResolved))
            {
                var linked = LinkedBrokenParts(defect, partsList);
                if (linked.Count > 0 && linked.All(p => replacedPartIds.Contains(p.Id)))
                {
                    resolved.Add(defect);
                }
            }

            return resolved;
        }
    }
}
