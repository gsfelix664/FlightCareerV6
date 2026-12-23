using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>Seção de categoria dentro do painel de uma zona do Hangar.</summary>
    public sealed class HangarZoneSectionViewModel
    {
        public string CategoryId { get; }
        public string Name { get; }
        public PartDisplayState WorstState { get; }
        public ObservableCollection<PartRowViewModel> Parts { get; }

        public HangarZoneSectionViewModel(
            string categoryId,
            string name,
            PartDisplayState worstState,
            IEnumerable<PartRowViewModel> parts)
        {
            CategoryId = categoryId;
            Name = name;
            WorstState = worstState;
            Parts = new ObservableCollection<PartRowViewModel>(parts);
        }
    }

    /// <summary>Serviço de inspeção oferecido no topo do painel da zona para revelar peças incertas.</summary>
    public sealed class HangarZoneInspectionServiceViewModel
    {
        public HangarInspectionKind Kind { get; }
        public string ButtonText { get; }
        public string Detail { get; }

        public HangarZoneInspectionServiceViewModel(HangarInspectionKind kind, string buttonText, string detail)
        {
            Kind = kind;
            ButtonText = buttonText;
            Detail = detail;
        }
    }

    /// <summary>ViewModel de uma zona clicável do diagrama do Hangar e do painel lateral.</summary>
    public partial class HangarZoneViewModel : ObservableObject
    {
        public const double SlotHeight = HangarZones.SlotHeight;

        private readonly List<PartRowViewModel> _allParts = new();
        private DifficultyEconomy _economy = DifficultyEconomy.For(DifficultyMode.Medium);

        public string Id { get; }
        public string Name { get; private set; }
        public double SlotX { get; }
        public double SlotY { get; }
        public double SlotWidth { get; }
        public double SlotHeightValue => SlotHeight;
        /// <summary>Linhas-guia da etiqueta: uma por âncora (ex.: cada motor na vista frontal).</summary>
        public IReadOnlyList<HangarZoneLeader> Leaders { get; }

        public bool IsPartsDriven { get; private set; }
        public PartDisplayState WorstState { get; private set; } = PartDisplayState.Green;
        public string BadgeText { get; private set; } = "✓";
        public SolidColorBrush Brush { get; private set; } = HangarPalette.Green;
        public bool IsCritical { get; private set; }
        public string Tooltip { get; private set; } = string.Empty;
        public string AutomationName { get; private set; } = string.Empty;
        public int TotalPartsCount { get; private set; }
        public string PartsCountText { get; private set; } = string.Empty;
        public string StateSummaryText { get; private set; } = "em bom estado";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShouldPulse))]
        private bool _isSelected;

        [ObservableProperty]
        private bool _isHighlightedByInspection;

        [ObservableProperty]
        private bool _isGoodExpanded;

        public bool ShouldPulse => IsCritical && !IsSelected;

        public ObservableCollection<HangarZoneInspectionServiceViewModel> InspectionServices { get; } = new();
        public ObservableCollection<HangarZoneSectionViewModel> ProblemSections { get; } = new();
        public ObservableCollection<PartRowViewModel> GoodParts { get; } = new();
        public ObservableCollection<ComponentRowViewModel> ClassicRows { get; } = new();

        public bool HasInspectionServices => InspectionServices.Count > 0;
        public bool HasProblemSections => ProblemSections.Count > 0;
        public bool HasGoodParts => GoodParts.Count > 0;
        public bool HasClassicRows => ClassicRows.Count > 0;
        public string GoodText => GoodParts.Count == 1 ? "1 em bom estado" : $"{GoodParts.Count} em bom estado";

        public PartReplacementPlan? RepairPlan { get; private set; }
        public bool CanRepair => IsPartsDriven && RepairPlan != null && RepairPlan.Items.Count > 0;

        public string RepairText
        {
            get
            {
                if (RepairPlan == null || RepairPlan.Items.Count == 0) return string.Empty;
                int count = RepairPlan.Items.Count;
                double price = _economy.ApplyCost(RepairPlan.TotalCost);
                return count == 1
                    ? $"Trocar 1 recomendada · {price:C0}"
                    : $"Trocar {count} recomendadas · {price:C0}";
            }
        }

        public HangarZoneViewModel(HangarZone zone, string displayName, IReadOnlyList<BlueprintPoint> anchors)
        {
            Id = zone.Id;
            Name = displayName;
            SlotX = zone.Slot.X;
            SlotY = zone.Slot.Y;
            SlotWidth = zone.Slot.Width;
            // As linhas saem da borda mais próxima do centro das âncoras (vários motores saem do mesmo ponto).
            var center = new BlueprintPoint(anchors.Average(a => a.X), anchors.Average(a => a.Y));
            var edge = zone.Slot.ClosestEdgeCenter(SlotHeight, center);
            Leaders = anchors.Select(a => new HangarZoneLeader(this, edge, a)).ToList();
            Tooltip = displayName;
            AutomationName = displayName;
        }

        [RelayCommand]
        private void ToggleGoodExpanded() => IsGoodExpanded = !IsGoodExpanded;

        public void UpdateParts(
            string displayName,
            IReadOnlyList<(ComponentRowViewModel CategoryRow, PartRowViewModel PartRow)> items,
            PartReplacementPlan? repairPlan,
            DifficultyEconomy economy,
            double oilCost = 0.0,
            double annualCost = 0.0)
        {
            Name = displayName;
            _economy = economy;
            IsPartsDriven = true;
            RepairPlan = repairPlan;

            _allParts.Clear();
            _allParts.AddRange(items.Select(x => x.PartRow));

            InspectionServices.Clear();
            ClassicRows.Clear();
            ProblemSections.Clear();
            GoodParts.Clear();

            var summary = HangarZoneSummary.Build(_allParts.Select(p => p.Display));
            var (_, counts) = PartHangarView.Summarize(_allParts.Select(p => p.Display));
            WorstState = summary.Worst;
            BadgeText = summary.BadgeText;
            Brush = HangarPalette.ForDiagramTone(PartHangarView.DiagramTone(WorstState));
            IsCritical = WorstState is PartDisplayState.Broken or PartDisplayState.Red;
            TotalPartsCount = _allParts.Count;
            PartsCountText = TotalPartsCount == 1 ? "1 peça" : $"{TotalPartsCount} peças";
            StateSummaryText = HangarZoneSummary.CountsLabel(counts);

            string countsText = HangarPalette.CountsText(counts);
            Tooltip = !string.IsNullOrEmpty(countsText) ? $"{Name} · {countsText}" : Name;
            AutomationName = $"{Name} — {HangarZoneSummary.StateLabel(WorstState)}";

            foreach (var group in _allParts
                .Where(p => p.DisplayState == PartDisplayState.Uncertain && p.SourceInspectionKind != HangarInspectionKind.None)
                .GroupBy(p => p.SourceInspectionKind)
                .OrderBy(g => (int)g.Key))
            {
                var kind = group.Key;
                int count = group.Count();
                string serviceName = PartInspectionScope.ServiceName(kind);
                string buttonText = kind == HangarInspectionKind.Walkaround
                    ? $"{serviceName} · grátis"
                    : $"{serviceName} · {economy.ApplyCost(kind == HangarInspectionKind.OilChange ? oilCost : annualCost):C0}";
                string pecas = count == 1 ? "peça" : "peças";
                string detail = $"Mostra {count} {pecas} desta área. Verifica: {PartInspectionScope.ServiceReach(kind)}.";
                InspectionServices.Add(new HangarZoneInspectionServiceViewModel(kind, buttonText, detail));
            }

            var sections = new List<HangarZoneSectionViewModel>();
            foreach (var group in items.GroupBy(x => x.CategoryRow.CategoryId ?? x.CategoryRow.Name, StringComparer.OrdinalIgnoreCase))
            {
                var problemParts = group
                    .Select(x => x.PartRow)
                    .Where(p => p.DisplayState is PartDisplayState.Broken
                        or PartDisplayState.Red
                        or PartDisplayState.Yellow
                        or PartDisplayState.Uncertain)
                    .OrderBy(p => HangarZoneOrder.Rank(p.DisplayState))
                    .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (problemParts.Count == 0) continue;

                var catRow = group.First().CategoryRow;
                sections.Add(new HangarZoneSectionViewModel(
                    catRow.CategoryId ?? catRow.Name,
                    catRow.Name,
                    problemParts[0].DisplayState,
                    problemParts));
            }

            foreach (var section in sections
                .OrderBy(s => HangarZoneOrder.Rank(s.WorstState))
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            {
                ProblemSections.Add(section);
            }

            foreach (var goodPart in _allParts
                .Where(p => p.DisplayState is PartDisplayState.Worn or PartDisplayState.Green)
                .OrderBy(p => HangarZoneOrder.Rank(p.DisplayState))
                .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                GoodParts.Add(goodPart);
            }

            NotifySummaryChanged();
        }

        public void UpdateClassic(string displayName, IReadOnlyList<ComponentRowViewModel> rows)
        {
            Name = displayName;
            IsPartsDriven = false;
            RepairPlan = null;
            _allParts.Clear();
            InspectionServices.Clear();
            ProblemSections.Clear();
            GoodParts.Clear();
            ClassicRows.Clear();

            var ordered = rows
                .OrderBy(r => r.Range.Mid)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var row in ordered)
            {
                ClassicRows.Add(row);
            }

            double worstMid = ordered.Count > 0 ? ordered[0].Range.Mid : 100.0;
            WorstState = worstMid < 20.0
                ? PartDisplayState.Red
                : worstMid < 40.0
                    ? PartDisplayState.Yellow
                    : PartDisplayState.Green;
            int problems = ordered.Count(r => r.Range.Mid < 40.0);
            BadgeText = problems > 0 ? problems.ToString(CultureInfo.InvariantCulture) : "✓";
            Brush = HangarPalette.ForDiagramTone(PartHangarView.DiagramTone(WorstState));
            IsCritical = WorstState == PartDisplayState.Red;
            TotalPartsCount = ordered.Count;
            PartsCountText = TotalPartsCount == 1 ? "1 componente" : $"{TotalPartsCount} componentes";
            StateSummaryText = problems > 0 ? $"{problems} em atenção" : "em bom estado";

            Tooltip = ordered.Count > 0
                ? $"{Name} · pior {worstMid:F0}%"
                : Name;
            AutomationName = $"{Name} — {HangarZoneSummary.StateLabel(WorstState)}";

            NotifySummaryChanged();
        }

        public void UpdateInspectionHighlight(HangarInspectionKind kind)
        {
            IsHighlightedByInspection = kind != HangarInspectionKind.None
                && _allParts.Any(p => p.IsHighlightedByInspection);
        }

        private void NotifySummaryChanged()
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(IsPartsDriven));
            OnPropertyChanged(nameof(WorstState));
            OnPropertyChanged(nameof(BadgeText));
            OnPropertyChanged(nameof(Brush));
            OnPropertyChanged(nameof(IsCritical));
            OnPropertyChanged(nameof(ShouldPulse));
            OnPropertyChanged(nameof(Tooltip));
            OnPropertyChanged(nameof(AutomationName));
            OnPropertyChanged(nameof(TotalPartsCount));
            OnPropertyChanged(nameof(PartsCountText));
            OnPropertyChanged(nameof(StateSummaryText));
            OnPropertyChanged(nameof(HasInspectionServices));
            OnPropertyChanged(nameof(HasProblemSections));
            OnPropertyChanged(nameof(HasGoodParts));
            OnPropertyChanged(nameof(HasClassicRows));
            OnPropertyChanged(nameof(GoodText));
            OnPropertyChanged(nameof(RepairPlan));
            OnPropertyChanged(nameof(CanRepair));
            OnPropertyChanged(nameof(RepairText));
        }
    }

    /// <summary>Linha-guia e ponto clicável de uma etiqueta de zona até uma âncora do diagrama.</summary>
    public sealed record HangarZoneLeader(HangarZoneViewModel Zone, BlueprintPoint Edge, BlueprintPoint Anchor)
    {
        public double HitLeft => Anchor.X - 12.0;
        public double HitTop => Anchor.Y - 12.0;
    }
}
