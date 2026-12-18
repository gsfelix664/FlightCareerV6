using System;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Career;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Xp;

namespace FlightCareer.UI.ViewModels
{
    public enum PhaseNodeState
    {
        Completed,
        Current,
        Next,
        Locked
    }

    public sealed class PhaseSegmentItem
    {
        public int Number { get; init; }
        public string FillColor { get; init; } = "#263545";
    }

    public sealed class CareerRequirementItem
    {
        public string Label { get; init; } = string.Empty;
        public string ValueText { get; init; } = string.Empty;
        public string PanelDetailText { get; init; } = string.Empty;
        public string MissingText { get; init; } = string.Empty;
        public double Percent { get; init; }
        public bool IsMet { get; init; }
        public string BarColor => IsMet ? "#2ECC71" : "#3B82F6";
    }

    public partial class CareerPhaseNodeItem : ObservableObject
    {
        public CareerPhase Phase { get; init; }
        public int Number { get; init; }
        public string ShortLabel { get; init; } = string.Empty;
        public PhaseNodeState State { get; init; }
        public string BadgeColor { get; init; } = "#3B82F6";
        public bool ShowLeftConnector { get; init; }
        public bool ShowRightConnector { get; init; }
        public string LeftConnectorColor { get; init; } = "#263545";
        public string RightConnectorColor { get; init; } = "#263545";

        [ObservableProperty]
        private bool _isSelected;

        public bool IsCompleted => State == PhaseNodeState.Completed;
        public bool IsCurrent => State == PhaseNodeState.Current;
        public bool IsNext => State == PhaseNodeState.Next;
        public bool IsLocked => State == PhaseNodeState.Locked;

        public string CircleFill => State switch
        {
            PhaseNodeState.Completed => BadgeColor,
            PhaseNodeState.Current => BadgeColor,
            _ => "#141C24"
        };

        public string CircleBorderBrush => State switch
        {
            PhaseNodeState.Completed => BadgeColor,
            PhaseNodeState.Current => "#F0F4F8",
            PhaseNodeState.Next => BadgeColor,
            _ => "#263545"
        };

        public double CircleBorderThickness => State is PhaseNodeState.Next or PhaseNodeState.Current ? 2.0 : 1.5;

        public string CircleForeground => State switch
        {
            PhaseNodeState.Completed => "#FFFFFF",
            PhaseNodeState.Current => "#FFFFFF",
            PhaseNodeState.Next => BadgeColor,
            _ => "#64748B"
        };

        public string LabelForeground => State switch
        {
            PhaseNodeState.Completed => "#F0F4F8",
            PhaseNodeState.Current => "#F0F4F8",
            PhaseNodeState.Next => "#CBD5E1",
            _ => "#64748B"
        };
    }

    public partial class CareerViewModel : ObservableObject
    {
        private readonly CareerPhaseCatalog _catalog = CareerPhaseCatalog.Instance;
        private CareerPhase _currentPhase = CareerPhase.Phase1_FlightSchool;
        private long _xp;
        private double _hours;
        private double _balance;
        private CareerPhase _selectedPhase = CareerPhase.Phase2_SAE;
        private bool _hasSelection;

        [ObservableProperty] private int _currentLevel = 1;
        [ObservableProperty] private double _levelProgressPercent;
        [ObservableProperty] private string _xpToNextLevelText = string.Empty;
        [ObservableProperty] private string _ringToolTip = string.Empty;
        [ObservableProperty] private string _careerSummaryText = string.Empty;

        [ObservableProperty] private string _currentPhaseShortName = string.Empty;
        [ObservableProperty] private string _currentPhaseCounterText = "1/7";
        [ObservableProperty] private string _currentPhaseColor = "#3B82F6";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowNextPhaseRequirements), nameof(ShowPromoteCtaInCard), nameof(ShowNextPhaseHeaderInCard))]
        private bool _isMaxPhase;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowPromoteCtaInCard), nameof(ShowNextPhaseHeaderInCard))]
        private bool _canPromote;

        [ObservableProperty] private string _nextPhaseHeaderText = string.Empty;
        [ObservableProperty] private string _promoteButtonText = string.Empty;

        public bool ShowNextPhaseRequirements => !IsMaxPhase;
        public bool ShowPromoteCtaInCard => !IsMaxPhase && CanPromote;
        public bool ShowNextPhaseHeaderInCard => !IsMaxPhase && !CanPromote;

        public ObservableCollection<PhaseSegmentItem> PhaseSegments { get; } = new();
        public ObservableCollection<CareerRequirementItem> CardRequirements { get; } = new();
        public ObservableCollection<CareerPhaseNodeItem> Phases { get; } = new();

        [ObservableProperty] private string _selectedPhaseTitle = string.Empty;
        [ObservableProperty] private string _selectedPhaseLicense = string.Empty;
        [ObservableProperty] private string _selectedPhaseDescription = string.Empty;
        [ObservableProperty] private string _selectedPhaseColor = "#3B82F6";
        [ObservableProperty] private string _selectedPhaseStatusBadge = string.Empty;
        [ObservableProperty] private string _selectedPhaseStatusColor = "#3B82F6";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowSelectedPhaseRequirements))]
        private bool _isSelectedPhaseReached;

        [ObservableProperty] private bool _isSelectedPhaseCompleted;
        [ObservableProperty] private bool _showPromoteButtonInDetail;
        [ObservableProperty] private string _selectedPhasePromoteButtonText = string.Empty;

        public bool ShowSelectedPhaseRequirements => !IsSelectedPhaseReached;

        public ObservableCollection<CareerRequirementItem> SelectedPhaseRequirements { get; } = new();

        public CareerViewModel()
        {
            Update(CareerPhase.Phase1_FlightSchool, 0, 0, 0);
            SelectDefaultPhase();
        }

        public void Update(CareerPhase currentPhase, long xp, double hours, double balance)
        {
            // Recarga sem mudança (a cada 60 s): não recria a trilha, para não perder o foco do teclado
            if (_hasSelection && currentPhase == _currentPhase && xp == _xp && hours == _hours && balance == _balance) return;

            _currentPhase = currentPhase;
            _xp = xp;
            _hours = hours;
            _balance = balance;

            var culture = CultureInfo.CurrentCulture;
            var progress = PhaseProgress.Compute(currentPhase, xp, hours, balance, _catalog);
            var currentDef = _catalog.GetPhase(currentPhase);

            CurrentLevel = progress.CurrentLevel;
            LevelProgressPercent = PilotLevel.ProgressPercent(xp);
            long xpToNext = PilotLevel.XpToNextLevel(xp);
            XpToNextLevelText = $"{xpToNext.ToString("N0", culture)} XP para o nível {CurrentLevel + 1}";
            RingToolTip = $"{Math.Max(0L, xp).ToString("N0", culture)} XP · {FloorTenth(hours).ToString("N1", culture)} h de voo";
            CareerSummaryText = $"Nível {CurrentLevel} · {Math.Max(0L, xp).ToString("N0", culture)} XP · {FloorTenth(hours).ToString("N1", culture)} h";

            CurrentPhaseShortName = currentDef.ShortName;
            CurrentPhaseCounterText = $"{(int)currentPhase}/7";
            CurrentPhaseColor = currentDef.BadgeColor;

            IsMaxPhase = progress.IsMaxPhase;
            CanPromote = progress.CanPromote;

            if (progress.NextPhase is { } nextPhase)
            {
                int nextNum = (int)nextPhase;
                NextPhaseHeaderText = $"Para a fase {nextNum}";
                PromoteButtonText = $"Homologar fase {nextNum}";
            }
            else
            {
                NextPhaseHeaderText = "Fase máxima";
                PromoteButtonText = string.Empty;
            }

            PhaseSegments.Clear();
            int currentNum = (int)currentPhase;
            for (int i = 1; i <= 7; i++)
            {
                PhaseSegments.Add(new PhaseSegmentItem
                {
                    Number = i,
                    FillColor = i <= currentNum ? CurrentPhaseColor : "#263545"
                });
            }

            CardRequirements.Clear();
            if (!progress.IsMaxPhase && progress.Level != null && progress.Hours != null && progress.Fee != null && progress.RequiredLevel.HasValue)
            {
                CardRequirements.Add(BuildLevelRequirement("Nível", progress.CurrentLevel, progress.RequiredLevel.Value, progress.Level, culture));
                CardRequirements.Add(BuildHoursRequirement("Horas", progress.Hours, culture));
                CardRequirements.Add(BuildFeeRequirement("Taxa", progress.Fee, culture));
            }

            RebuildPhaseNodes(currentPhase);

            if (!_hasSelection)
            {
                _selectedPhase = GetDefaultTargetPhase(currentPhase);
                _hasSelection = true;
            }

            RefreshSelectedPhaseDetail();
        }

        public void SelectDefaultPhase()
        {
            _selectedPhase = GetDefaultTargetPhase(_currentPhase);
            _hasSelection = true;
            RefreshSelectedPhaseDetail();
        }

        [RelayCommand]
        private void SelectPhase(CareerPhaseNodeItem? node)
        {
            if (node == null) return;
            _selectedPhase = node.Phase;
            _hasSelection = true;
            RefreshSelectedPhaseDetail();
        }

        private static CareerPhase GetDefaultTargetPhase(CareerPhase current)
        {
            return current < CareerPhase.Phase7_InternationalAirline
                ? (CareerPhase)((int)current + 1)
                : CareerPhase.Phase7_InternationalAirline;
        }

        private void RebuildPhaseNodes(CareerPhase currentPhase)
        {
            Phases.Clear();
            int currentNum = (int)currentPhase;

            for (int i = 1; i <= 7; i++)
            {
                var phase = (CareerPhase)i;
                var def = _catalog.GetPhase(phase);

                var state = i < currentNum
                    ? PhaseNodeState.Completed
                    : i == currentNum
                        ? PhaseNodeState.Current
                        : i == currentNum + 1
                            ? PhaseNodeState.Next
                            : PhaseNodeState.Locked;

                string leftColor = i <= currentNum ? _catalog.GetPhase(currentPhase).BadgeColor : "#263545";
                string rightColor = i < currentNum ? _catalog.GetPhase(currentPhase).BadgeColor : "#263545";

                Phases.Add(new CareerPhaseNodeItem
                {
                    Phase = phase,
                    Number = i,
                    ShortLabel = ExtractShortLabel(def.ShortName),
                    State = state,
                    BadgeColor = def.BadgeColor,
                    ShowLeftConnector = i > 1,
                    ShowRightConnector = i < 7,
                    LeftConnectorColor = leftColor,
                    RightConnectorColor = rightColor,
                    IsSelected = phase == _selectedPhase
                });
            }
        }

        private void RefreshSelectedPhaseDetail()
        {
            foreach (var node in Phases)
            {
                node.IsSelected = node.Phase == _selectedPhase;
            }

            var culture = CultureInfo.CurrentCulture;
            var def = _catalog.GetPhase(_selectedPhase);
            int selNum = (int)_selectedPhase;
            int curNum = (int)_currentPhase;

            SelectedPhaseTitle = $"Fase {selNum} — {def.Name}";
            SelectedPhaseLicense = def.LicenseDisplay;
            SelectedPhaseDescription = def.OperationalDescription;
            SelectedPhaseColor = def.BadgeColor;

            IsSelectedPhaseCompleted = selNum < curNum;
            IsSelectedPhaseReached = selNum <= curNum;

            if (selNum < curNum)
            {
                SelectedPhaseStatusBadge = "Concluída";
                SelectedPhaseStatusColor = "#2ECC71";
            }
            else if (selNum == curNum)
            {
                SelectedPhaseStatusBadge = "Fase atual";
                SelectedPhaseStatusColor = def.BadgeColor;
            }
            else if (selNum == curNum + 1)
            {
                SelectedPhaseStatusBadge = "Próxima fase";
                SelectedPhaseStatusColor = def.BadgeColor;
            }
            else
            {
                SelectedPhaseStatusBadge = "Bloqueada";
                SelectedPhaseStatusColor = "#64748B";
            }

            ShowPromoteButtonInDetail = !IsMaxPhase && selNum == curNum + 1;
            SelectedPhasePromoteButtonText = $"Homologar fase {selNum}";

            SelectedPhaseRequirements.Clear();
            if (!IsSelectedPhaseReached)
            {
                var target = PhaseProgress.ForTarget(_selectedPhase, _xp, _hours, _balance, _catalog);
                SelectedPhaseRequirements.Add(BuildLevelRequirement("Nível", target.CurrentLevel, target.RequiredLevel, target.Level, culture));
                SelectedPhaseRequirements.Add(BuildHoursRequirement("Horas de voo", target.Hours, culture));
                SelectedPhaseRequirements.Add(BuildFeeRequirement("Taxa de homologação", target.Fee, culture));
            }
        }

        private static string ExtractShortLabel(string shortName)
        {
            if (string.IsNullOrWhiteSpace(shortName))
                return string.Empty;

            int colon = shortName.IndexOf(':');
            if (colon >= 0 && colon + 1 < shortName.Length)
                return shortName[(colon + 1)..].Trim();

            return shortName.Trim();
        }

        private static CareerRequirementItem BuildLevelRequirement(
            string label,
            int currentLevel,
            int requiredLevel,
            PhaseRequirement req,
            CultureInfo culture)
        {
            string valueText = req.IsMet ? $"{requiredLevel}" : $"{currentLevel} / {requiredLevel}";
            string missingText = string.Empty;
            if (!req.IsMet)
            {
                long missingXp = Math.Max(1L, (long)Math.Ceiling(req.Missing - 1e-9));
                missingText = missingXp == 1
                    ? "falta 1 XP"
                    : $"faltam {missingXp.ToString("N0", culture)} XP";
            }

            return new CareerRequirementItem
            {
                Label = label,
                ValueText = valueText,
                PanelDetailText = valueText,
                MissingText = missingText,
                Percent = req.Percent,
                IsMet = req.IsMet
            };
        }

        private static CareerRequirementItem BuildHoursRequirement(
            string label,
            PhaseRequirement req,
            CultureInfo culture)
        {
            double curFloor = FloorTenth(req.Current);
            if (!req.IsMet && curFloor >= req.Required)
            {
                curFloor = Math.Max(0.0, Math.Floor((req.Required - 0.1) * 10.0 + 1e-9) / 10.0);
            }

            string cardValue = req.IsMet
                ? FormatDecimal(req.Required, culture)
                : $"{FormatDecimal(curFloor, culture)} / {FormatDecimal(req.Required, culture)}";

            string panelValue = req.IsMet
                ? $"{FormatDecimal(req.Required, culture)} h"
                : $"{FormatDecimal(curFloor, culture)} / {FormatDecimal(req.Required, culture)} h";

            string missingText = string.Empty;
            if (!req.IsMet)
            {
                double mh = Math.Ceiling(req.Missing * 10.0 - 1e-9) / 10.0;
                if (mh < 0.1) mh = 0.1;
                missingText = $"faltam {FormatDecimal(mh, culture)} h";
            }

            return new CareerRequirementItem
            {
                Label = label,
                ValueText = cardValue,
                PanelDetailText = panelValue,
                MissingText = missingText,
                Percent = req.Percent,
                IsMet = req.IsMet
            };
        }

        private static CareerRequirementItem BuildFeeRequirement(
            string label,
            PhaseRequirement req,
            CultureInfo culture)
        {
            string cardValue = FormatCompactFee(req, culture);

            double curFloor = Math.Floor(req.Current + 1e-9);
            if (!req.IsMet && curFloor >= req.Required)
            {
                curFloor = req.Required - 1.0;
            }

            string panelValue = req.IsMet
                ? $"$ {req.Required.ToString("N0", culture)}"
                : $"$ {curFloor.ToString("N0", culture)} / $ {req.Required.ToString("N0", culture)}";

            string missingText = string.Empty;
            if (!req.IsMet)
            {
                double mf = Math.Max(1.0, Math.Ceiling(req.Missing - 1e-9));
                missingText = $"faltam $ {mf.ToString("N0", culture)}";
            }

            return new CareerRequirementItem
            {
                Label = label,
                ValueText = cardValue,
                PanelDetailText = panelValue,
                MissingText = missingText,
                Percent = req.Percent,
                IsMet = req.IsMet
            };
        }

        private static string FormatCompactFee(PhaseRequirement req, CultureInfo culture)
        {
            if (req.Required >= 1_000_000.0)
            {
                double curMi = Math.Floor((req.Current / 1_000_000.0) * 10.0 + 1e-9) / 10.0;
                double reqMi = req.Required / 1_000_000.0;
                if (!req.IsMet && curMi >= reqMi)
                {
                    curMi = Math.Floor((reqMi - 0.1) * 10.0 + 1e-9) / 10.0;
                }

                return req.IsMet
                    ? $"{FormatDecimal(reqMi, culture)} mi"
                    : $"{FormatDecimal(curMi, culture)} / {FormatDecimal(reqMi, culture)} mi";
            }

            if (req.Required >= 1_000.0)
            {
                double curMil = Math.Floor((req.Current / 1_000.0) + 1e-9);
                double reqMil = req.Required / 1_000.0;
                if (!req.IsMet && curMil >= reqMil)
                {
                    curMil = reqMil - 1.0;
                }

                return req.IsMet
                    ? $"{FormatDecimal(reqMil, culture)} mil"
                    : $"{FormatDecimal(curMil, culture)} / {FormatDecimal(reqMil, culture)} mil";
            }

            double curFloor = Math.Floor(req.Current + 1e-9);
            if (!req.IsMet && curFloor >= req.Required)
            {
                curFloor = req.Required - 1.0;
            }

            return req.IsMet
                ? $"$ {req.Required.ToString("N0", culture)}"
                : $"$ {curFloor.ToString("N0", culture)} / $ {req.Required.ToString("N0", culture)}";
        }

        private static double FloorTenth(double value) => Math.Floor(Math.Max(0.0, value) * 10.0 + 1e-9) / 10.0;

        private static string FormatDecimal(double value, CultureInfo culture)
            => value.ToString("#,##0.#", culture);
    }
}
