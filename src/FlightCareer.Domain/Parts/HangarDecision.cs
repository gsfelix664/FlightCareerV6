using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    public enum HangarVerdict
    {
        CanFly,
        CanFlyWithRemarks,
        CannotFly,
        Destroyed
    }

    public enum HangarActionPriority
    {
        BlocksFlight = 0,
        Recommended = 1,
        CanWait = 2
    }

    public enum HangarActionKind
    {
        RepairDefect,
        ReplacePart,
        RepairComponent,
        Walkaround,
        OilChange,
        AnnualInspection,
        IgnitionRevision,
        Overhaul,
        RenewInsurance
    }

    public sealed record HangarDefectInput(
        Guid Id,
        string Title,
        string Detail,
        string? Tooltip,
        bool IsGrounding,
        bool IsInspectionOnly,
        IReadOnlyCollection<Guid> LinkedPartIds,
        double Cost);

    public sealed record HangarPartInput(
        Guid Id,
        string Name,
        PartDisplayState State,
        bool BlocksFlightWhenBroken,
        bool IsCritical,
        string? LifeNote,
        HangarInspectionKind RevealedBy,
        double ReplaceCost);

    public sealed record HangarComponentInput(
        ComponentKind Kind,
        string Name,
        double DisplayedHealth,
        bool CanRepair,
        double RepairCost);

    public sealed record HangarDecisionInput
    {
        public bool IsDestroyed { get; init; }
        public bool IsInterdicted { get; init; }
        public string InterdictionReason { get; init; } = "";
        public bool IsInsured { get; init; } = true;
        public EngineClass EngineClass { get; init; }
        public double HoursUntilOil { get; init; }
        public double HoursUntilAnnual { get; init; }
        public double HoursUntilIgnition { get; init; }
        public double HoursUntilOverhaul { get; init; }
        public double OilCost { get; init; }
        public double AnnualCost { get; init; }
        public double IgnitionCost { get; init; }
        public double OverhaulCost { get; init; }
        public double InsuranceCost { get; init; }
        public IReadOnlyList<HangarDefectInput> Defects { get; init; } = [];
        public IReadOnlyList<HangarPartInput> Parts { get; init; } = [];
        public IReadOnlyList<HangarComponentInput> Components { get; init; } = [];
    }

    public sealed record HangarActionItem(
        HangarActionKind Kind,
        HangarActionPriority Priority,
        int Rank,
        string Title,
        string Detail,
        string ButtonLabel,
        double Cost,
        Guid? TargetId = null,
        ComponentKind? Component = null,
        string? Tooltip = null);

    public sealed record HangarDecision(
        HangarVerdict Verdict,
        string Title,
        string ShortTitle,
        string Reason,
        string CertaintyText,
        IReadOnlyList<HangarActionItem> Items)
    {
        public HangarActionItem? Main =>
            Items.Count > 0 && Items[0].Priority != HangarActionPriority.CanWait ? Items[0] : null;
    }

    /// <summary>
    /// Regra única de decisão do Hangar: consolida panes, peças, componentes clássicos,
    /// revisões e seguro em um único veredito e em uma lista priorizada de ações.
    /// </summary>
    public static class HangarDecisionPlanner
    {
        private sealed record ServiceReason(
            HangarActionPriority Priority,
            int Rank,
            int Order,
            string Title,
            string Detail,
            string ButtonLabel,
            double Cost);

        public static HangarDecision Build(HangarDecisionInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            var inv = CultureInfo.InvariantCulture;
            var parts = input.Parts ?? [];
            var defects = input.Defects ?? [];
            var components = input.Components ?? [];

            string certaintyText = BuildCertaintyText(parts);

            if (input.IsDestroyed)
            {
                return new HangarDecision(
                    HangarVerdict.Destroyed,
                    "Perda total",
                    "Perda total",
                    "A aeronave foi destruída. Acione o seguro ou descarte-a.",
                    certaintyText,
                    Array.Empty<HangarActionItem>());
            }

            var items = new List<HangarActionItem>();
            var linkedPartIds = new HashSet<Guid>();

            foreach (var defect in defects)
            {
                if (defect == null) continue;
                if (defect.LinkedPartIds != null)
                {
                    foreach (var partId in defect.LinkedPartIds)
                    {
                        linkedPartIds.Add(partId);
                    }
                }

                string suffix = defect.IsGrounding ? "Impede o voo." : "Não impede o voo.";
                string detail = string.IsNullOrWhiteSpace(defect.Detail)
                    ? suffix
                    : $"{EnsureSentenceEnd(defect.Detail.Trim())} {suffix}";

                items.Add(new HangarActionItem(
                    HangarActionKind.RepairDefect,
                    defect.IsGrounding ? HangarActionPriority.BlocksFlight : HangarActionPriority.Recommended,
                    defect.IsGrounding ? 0 : 2,
                    defect.Title,
                    detail,
                    defect.IsInspectionOnly ? "Inspecionar" : "Reparar",
                    defect.Cost,
                    TargetId: defect.Id,
                    Tooltip: defect.Tooltip));
            }

            int walkaroundUncertain = 0;
            int oilUncertain = 0;
            bool oilUncertainCritical = false;
            int annualUncertain = 0;
            bool annualUncertainCritical = false;

            if (parts.Count > 0)
            {
                foreach (var part in parts)
                {
                    if (part == null) continue;

                    switch (part.State)
                    {
                        case PartDisplayState.Broken:
                            if (linkedPartIds.Contains(part.Id))
                                break;

                            if (part.BlocksFlightWhenBroken)
                            {
                                items.Add(new HangarActionItem(
                                    HangarActionKind.ReplacePart,
                                    HangarActionPriority.BlocksFlight,
                                    1,
                                    part.Name,
                                    WithLifeNote("Quebrada. Impede o voo até a troca.", part.LifeNote),
                                    "Trocar",
                                    part.ReplaceCost,
                                    TargetId: part.Id));
                            }
                            else
                            {
                                items.Add(new HangarActionItem(
                                    HangarActionKind.ReplacePart,
                                    HangarActionPriority.Recommended,
                                    0,
                                    part.Name,
                                    WithLifeNote("Quebrada. Não impede o voo.", part.LifeNote),
                                    "Trocar",
                                    part.ReplaceCost,
                                    TargetId: part.Id));
                            }
                            break;

                        case PartDisplayState.Red:
                            items.Add(new HangarActionItem(
                                HangarActionKind.ReplacePart,
                                HangarActionPriority.Recommended,
                                1,
                                part.Name,
                                WithLifeNote("Crítica: chance de pane a cada hora de voo. Não impede o voo.", part.LifeNote),
                                "Trocar",
                                part.ReplaceCost,
                                TargetId: part.Id));
                            break;

                        case PartDisplayState.Yellow:
                            items.Add(new HangarActionItem(
                                HangarActionKind.ReplacePart,
                                HangarActionPriority.Recommended,
                                5,
                                part.Name,
                                WithLifeNote("Atenção: perto do limite. Não impede o voo.", part.LifeNote),
                                "Trocar",
                                part.ReplaceCost,
                                TargetId: part.Id));
                            break;

                        case PartDisplayState.Uncertain:
                            if (part.RevealedBy == HangarInspectionKind.Walkaround)
                            {
                                walkaroundUncertain++;
                            }
                            else if (part.RevealedBy == HangarInspectionKind.OilChange)
                            {
                                oilUncertain++;
                                if (part.IsCritical) oilUncertainCritical = true;
                            }
                            else if (part.RevealedBy == HangarInspectionKind.Annual)
                            {
                                annualUncertain++;
                                if (part.IsCritical) annualUncertainCritical = true;
                            }
                            break;
                    }
                }
            }
            else
            {
                foreach (var comp in components)
                {
                    if (comp == null || !comp.CanRepair) continue;

                    if (comp.DisplayedHealth < 20.0)
                    {
                        items.Add(new HangarActionItem(
                            HangarActionKind.RepairComponent,
                            HangarActionPriority.Recommended,
                            1,
                            comp.Name,
                            "Estado crítico: chance de pane a cada hora de voo. Não impede o voo.",
                            "Reparar",
                            comp.RepairCost,
                            Component: comp.Kind));
                    }
                    else if (comp.DisplayedHealth < 40.0)
                    {
                        items.Add(new HangarActionItem(
                            HangarActionKind.RepairComponent,
                            HangarActionPriority.Recommended,
                            5,
                            comp.Name,
                            "Atenção: perto do limite. Não impede o voo.",
                            "Reparar",
                            comp.RepairCost,
                            Component: comp.Kind));
                    }
                }
            }

            var serviceReasons = new Dictionary<HangarActionKind, List<ServiceReason>>();
            void AddServiceReason(HangarActionKind kind, ServiceReason reason)
            {
                if (!serviceReasons.TryGetValue(kind, out var list))
                {
                    list = new List<ServiceReason>();
                    serviceReasons[kind] = list;
                }
                list.Add(reason);
            }

            if (input.IsInterdicted)
            {
                AddServiceReason(HangarActionKind.AnnualInspection, new ServiceReason(
                    HangarActionPriority.BlocksFlight,
                    2,
                    0,
                    "Inspeção anual vencida",
                    "Impede o voo até a inspeção.",
                    "Fazer inspeção anual",
                    input.AnnualCost));
            }
            else if (input.HoursUntilAnnual > 0.0 && input.HoursUntilAnnual <= MaintenanceBar.AnnualWarnHours)
            {
                AddServiceReason(HangarActionKind.AnnualInspection, new ServiceReason(
                    HangarActionPriority.Recommended,
                    4,
                    1,
                    "Inspeção anual perto do prazo",
                    $"Faltam {input.HoursUntilAnnual.ToString("F1", inv)} h de voo; vencida, impede o voo.",
                    "Fazer inspeção anual",
                    input.AnnualCost));
            }

            // A anual já mostra o motor: se ela está na lista, a troca de óleo não é sugerida só para inspecionar.
            if (oilUncertain > 0 && (annualUncertain > 0 || serviceReasons.ContainsKey(HangarActionKind.AnnualInspection)))
            {
                annualUncertain += oilUncertain;
                annualUncertainCritical |= oilUncertainCritical;
                oilUncertain = 0;
            }

            if (annualUncertain > 0)
            {
                string title = annualUncertain == 1
                    ? "1 peça interna sem inspeção recente"
                    : $"{annualUncertain} peças internas sem inspeção recente";

                AddServiceReason(HangarActionKind.AnnualInspection, new ServiceReason(
                    annualUncertainCritical ? HangarActionPriority.Recommended : HangarActionPriority.CanWait,
                    annualUncertainCritical ? 4 : 0,
                    2,
                    title,
                    "A anual mostra o estado do avião inteiro.",
                    "Fazer inspeção anual",
                    input.AnnualCost));
            }

            if (!input.IsInsured)
            {
                AddServiceReason(HangarActionKind.RenewInsurance, new ServiceReason(
                    HangarActionPriority.BlocksFlight,
                    3,
                    0,
                    "Seguro vencido",
                    "Sem seguro ativo, o voo não é autorizado.",
                    "Ativar seguro",
                    input.InsuranceCost));
            }

            if (walkaroundUncertain > 0)
            {
                string title = walkaroundUncertain == 1
                    ? "1 peça externa sem inspeção recente"
                    : $"{walkaroundUncertain} peças externas sem inspeção recente";
                string detail = walkaroundUncertain == 1
                    ? "O walkaround mostra o estado dela sem custo."
                    : "O walkaround mostra o estado delas sem custo.";

                AddServiceReason(HangarActionKind.Walkaround, new ServiceReason(
                    HangarActionPriority.Recommended,
                    3,
                    0,
                    title,
                    detail,
                    "Fazer walkaround",
                    0.0));
            }

            if (input.HoursUntilOil <= 0.0)
            {
                AddServiceReason(HangarActionKind.OilChange, new ServiceReason(
                    HangarActionPriority.Recommended,
                    4,
                    0,
                    "Troca de óleo vencida",
                    "Não impede o voo.",
                    "Trocar o óleo",
                    input.OilCost));
            }
            else if (input.HoursUntilOil <= MaintenanceBar.OilWarnHours)
            {
                AddServiceReason(HangarActionKind.OilChange, new ServiceReason(
                    HangarActionPriority.CanWait,
                    1,
                    2,
                    "Troca de óleo perto do prazo",
                    $"Faltam {input.HoursUntilOil.ToString("F1", inv)} h de voo.",
                    "Trocar o óleo",
                    input.OilCost));
            }

            if (oilUncertain > 0)
            {
                string title = oilUncertain == 1
                    ? "1 peça do motor sem inspeção recente"
                    : $"{oilUncertain} peças do motor sem inspeção recente";

                AddServiceReason(HangarActionKind.OilChange, new ServiceReason(
                    oilUncertainCritical ? HangarActionPriority.Recommended : HangarActionPriority.CanWait,
                    oilUncertainCritical ? 4 : 0,
                    1,
                    title,
                    "A troca de óleo mostra o estado do motor e do óleo.",
                    "Trocar o óleo",
                    input.OilCost));
            }

            if (input.EngineClass == EngineClass.Piston)
            {
                if (input.HoursUntilIgnition <= 0.0)
                {
                    AddServiceReason(HangarActionKind.IgnitionRevision, new ServiceReason(
                        HangarActionPriority.Recommended,
                        4,
                        0,
                        "Revisão da ignição vencida",
                        "Não impede o voo.",
                        "Revisar a ignição",
                        input.IgnitionCost));
                }
                else if (input.HoursUntilIgnition <= MaintenanceBar.IgnitionWarnHours)
                {
                    AddServiceReason(HangarActionKind.IgnitionRevision, new ServiceReason(
                        HangarActionPriority.CanWait,
                        1,
                        1,
                        "Revisão da ignição perto do prazo",
                        $"Faltam {input.HoursUntilIgnition.ToString("F1", inv)} h de voo.",
                        "Revisar a ignição",
                        input.IgnitionCost));
                }
            }

            if (input.HoursUntilOverhaul <= 0.0)
            {
                AddServiceReason(HangarActionKind.Overhaul, new ServiceReason(
                    HangarActionPriority.Recommended,
                    4,
                    0,
                    "Retífica do motor vencida",
                    "Não impede o voo.",
                    "Retificar o motor",
                    input.OverhaulCost));
            }
            else if (input.HoursUntilOverhaul <= MaintenanceBar.TboWarnHours)
            {
                AddServiceReason(HangarActionKind.Overhaul, new ServiceReason(
                    HangarActionPriority.CanWait,
                    1,
                    1,
                    "Retífica do motor perto do prazo",
                    $"Faltam {input.HoursUntilOverhaul.ToString("F1", inv)} h de voo.",
                    "Retificar o motor",
                    input.OverhaulCost));
            }

            foreach (var (kind, reasons) in serviceReasons)
            {
                var ordered = reasons
                    .OrderBy(r => r.Priority)
                    .ThenBy(r => r.Rank)
                    .ThenBy(r => r.Order)
                    .ToList();

                var top = ordered[0];
                string detail = string.Join(" ", ordered.Select(r => r.Detail));

                items.Add(new HangarActionItem(
                    kind,
                    top.Priority,
                    top.Rank,
                    top.Title,
                    detail,
                    top.ButtonLabel,
                    top.Cost));
            }

            var sortedItems = items
                .OrderBy(i => i.Priority)
                .ThenBy(i => i.Rank)
                .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var blocks = sortedItems.Where(i => i.Priority == HangarActionPriority.BlocksFlight).ToList();
            if (blocks.Count > 0)
            {
                int extra = blocks.Count - 1;
                string reason = extra == 0
                    ? $"{ReasonHead(blocks[0])}."
                    : $"{ReasonHead(blocks[0])} e mais {extra} {(extra == 1 ? "pendência" : "pendências")} que {(extra == 1 ? "impede" : "impedem")} o voo.";

                return new HangarDecision(
                    HangarVerdict.CannotFly,
                    "Não pode voar",
                    "Não pode voar",
                    reason,
                    certaintyText,
                    sortedItems);
            }

            var recommended = sortedItems.Where(i => i.Priority == HangarActionPriority.Recommended).ToList();
            if (recommended.Count > 0)
            {
                int extra = recommended.Count - 1;
                string reason = extra == 0
                    ? $"{ReasonHead(recommended[0])}."
                    : $"{ReasonHead(recommended[0])} e mais {extra} {(extra == 1 ? "item recomendado" : "itens recomendados")}.";

                return new HangarDecision(
                    HangarVerdict.CanFlyWithRemarks,
                    "Pode voar, com ressalvas",
                    "Com ressalvas",
                    reason,
                    certaintyText,
                    sortedItems);
            }

            string canFlyReason = sortedItems.Count switch
            {
                0 => "Nada pendente.",
                1 => "1 item pode esperar.",
                _ => $"{sortedItems.Count} itens podem esperar."
            };

            return new HangarDecision(
                HangarVerdict.CanFly,
                "Pode voar",
                "Pode voar",
                canFlyReason,
                certaintyText,
                sortedItems);
        }

        /// <summary>Primeira parte do motivo. O nome de uma peça sozinho não diz o que há com ela.</summary>
        private static string ReasonHead(HangarActionItem item)
        {
            string title = item.Title.TrimEnd('.');
            if (item.Kind is not (HangarActionKind.ReplacePart or HangarActionKind.RepairComponent)) return title;

            bool broken = item.Priority == HangarActionPriority.BlocksFlight || item.Rank == 0;
            string state = broken ? "peça quebrada" : item.Rank == 1 ? "estado crítico" : "perto do limite";
            return $"{title}: {state}";
        }

        private static string BuildCertaintyText(IReadOnlyList<HangarPartInput> parts)
        {
            if (parts.Count == 0) return string.Empty;

            int known = 0;
            int total = 0;
            foreach (var part in parts)
            {
                if (part == null) continue;
                total++;
                if (part.State != PartDisplayState.Uncertain)
                {
                    known++;
                }
            }

            if (total == 0) return string.Empty;
            if (known == total) return "Estado de todas as peças conhecido";
            return $"{known} de {total} peças com estado conhecido";
        }

        private static string WithLifeNote(string baseDetail, string? lifeNote)
        {
            if (string.IsNullOrWhiteSpace(lifeNote)) return baseDetail;
            return $"{baseDetail} {EnsureSentenceEnd(lifeNote.Trim())}";
        }

        private static string EnsureSentenceEnd(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            char last = text[^1];
            return last is '.' or '!' or '?' ? text : $"{text}.";
        }
    }
}
