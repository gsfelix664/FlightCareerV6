using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.ValueObjects;
using FlightCareer.Infrastructure.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>
    /// Aeronave do hangar para a UI: identificação, barras por componente (com saúde oculta),
    /// status, inspeções, abastecimento e seguro.
    /// </summary>
    public partial class PilotAircraftWrapper : ObservableObject
    {
        private readonly ComponentCatalog _catalog;
        private readonly PartCatalog _partCatalog;
        private readonly string? _classKey;
        private readonly IRelayCommand<PartRowViewModel>? _replacePartCommand;
        private readonly DifficultyEconomy _economy;
        private readonly InsuranceRules _insuranceRules;
        private readonly HangarCategories _hangarCategories;
        private readonly HangarBlueprints _hangarBlueprints;
        private readonly HangarZones _hangarZones;
        private readonly int _engineCount;
        private readonly List<AircraftComponent> _allApplicableComponents = new();

        public PilotAircraft Aircraft { get; }
        public EngineClass EngineClass { get; }
        public AircraftBlueprint Blueprint { get; }
        public ObservableCollection<ComponentRowViewModel> Components { get; } = new();
        public ObservableCollection<HangarZoneViewModel> Zones { get; } = new();

        private DateTime? _careerClock;
        public DateTime CareerClock
        {
            get => _careerClock ?? Aircraft.Pilot?.CareerClockUtc ?? DateTime.UtcNow;
            set
            {
                if (_careerClock != value)
                {
                    _careerClock = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsInsured));
                    OnPropertyChanged(nameof(InsurancePlanBadge));
                    OnPropertyChanged(nameof(InsuranceDaysLeft));
                    OnPropertyChanged(nameof(InsuranceStatusText));
                    OnPropertyChanged(nameof(InsuranceBrush));
                    OnPropertyChanged(nameof(InsuranceExpiryText));
                    OnPropertyChanged(nameof(InsuranceButtonText));
                    OnPropertyChanged(nameof(CanBuyInsurance));
                    OnPropertyChanged(nameof(InsurancePremiumPrice));
                    OnPropertyChanged(nameof(DocInsuranceMonthlyText));
                    UpdateInsurancePlanStates();
                    UpdateReplacementPlans();
                    RebuildDecision();
                }
            }
        }

        public PilotAircraftWrapper(
            PilotAircraft aircraft,
            ComponentCatalog catalog,
            IRelayCommand<ComponentRowViewModel> repairCommand,
            DateTime? careerClock = null,
            PartCatalog? partCatalog = null,
            string? classKey = null,
            bool hasConvertibleCabin = false,
            IRelayCommand<PartRowViewModel>? replacePartCommand = null,
            DifficultyMode difficulty = DifficultyMode.Medium,
            InsuranceRules? insuranceRules = null,
            HangarCategories? hangarCategories = null,
            HangarBlueprints? hangarBlueprints = null,
            HangarZones? hangarZones = null,
            int engineCount = 1)
        {
            Aircraft = aircraft;
            _catalog = catalog;
            _careerClock = careerClock;
            _partCatalog = partCatalog ?? PartCatalog.LoadDefault();
            _classKey = classKey;
            _replacePartCommand = replacePartCommand;
            HasConvertibleCabin = (aircraft.AircraftType?.HasConvertibleCabin == true) || hasConvertibleCabin;
            EngineClass = catalog.ResolveEngineClass(aircraft.AircraftType);
            _economy = DifficultyEconomy.For(difficulty);
            _insuranceRules = insuranceRules ?? InsuranceRules.Default;
            _hangarCategories = hangarCategories ?? HangarCategories.Default;
            _hangarBlueprints = hangarBlueprints ?? HangarBlueprints.Default;
            _hangarZones = hangarZones ?? HangarZones.Default;
            _engineCount = Math.Max(1, Math.Max(engineCount, aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max()));
            Blueprint = _hangarBlueprints.Resolve(aircraft.AircraftType?.Model, EngineClass);

            var order = catalog.Components.Select(d => d.Kind).ToList();
            var applicable = new List<(AircraftComponent Comp, ComponentDefinition Def)>();
            foreach (var c in aircraft.Components.OrderBy(c => order.IndexOf(c.Kind)))
            {
                var def = catalog.Components.FirstOrDefault(d => d.Kind == c.Kind);
                if (def == null || !def.AppliesTo.Contains(EngineClass)) continue;
                applicable.Add((c, def));
                _allApplicableComponents.Add(c);
            }

            if (PartComponentBridge.HasParts(aircraft))
            {
                var byKind = applicable.ToDictionary(x => x.Comp.Kind);
                var mapping = PartComponentMapping.CreateDefault();
                var partsByCat = new Dictionary<string, List<(AircraftPart Part, PartDefinition Def, ComponentKind? Kind)>>(StringComparer.OrdinalIgnoreCase);

                foreach (var part in aircraft.Parts)
                {
                    var partDef = _partCatalog.Get(part.PartId);
                    if (partDef == null) continue;
                    var category = _hangarCategories.Resolve(partDef);
                    if (category == null) continue;
                    var kind = mapping.ResolveComponentKind(partDef.Group);
                    if (!partsByCat.TryGetValue(category.Id, out var list))
                    {
                        list = new List<(AircraftPart, PartDefinition, ComponentKind?)>();
                        partsByCat[category.Id] = list;
                    }
                    list.Add((part, partDef, kind));
                }

                foreach (var category in _hangarCategories.All)
                {
                    if (!partsByCat.TryGetValue(category.Id, out var catParts) || catParts.Count == 0) continue;

                    var partKinds = catParts
                        .Where(x => x.Kind.HasValue)
                        .Select(x => x.Kind!.Value)
                        .Distinct()
                        .ToList();

                    (AircraftComponent Comp, ComponentDefinition Def)? primaryOpt = null;
                    if (byKind.TryGetValue(category.Icon, out var iconComp))
                    {
                        primaryOpt = iconComp;
                    }
                    else
                    {
                        foreach (var k in partKinds)
                        {
                            if (byKind.TryGetValue(k, out var found))
                            {
                                primaryOpt = found;
                                break;
                            }
                        }
                        primaryOpt ??= applicable.Count > 0 ? applicable[0] : null;
                    }
                    if (primaryOpt == null) continue;
                    var primary = primaryOpt.Value;

                    var groupItems = partKinds
                        .Where(k => byKind.ContainsKey(k))
                        .Select(k => byKind[k])
                        .ToList();
                    if (groupItems.Count == 0)
                    {
                        groupItems.Add(primary);
                    }

                    Components.Add(new ComponentRowViewModel(
                        primary.Comp,
                        primary.Def,
                        catalog,
                        EngineClass,
                        PurchasePrice,
                        aircraft.CurrentAirframeHours,
                        repairCommand,
                        aircraft,
                        _economy,
                        groupComponents: groupItems.Select(x => x.Comp).ToList(),
                        groupDefinitions: groupItems.Select(x => x.Def).ToList(),
                        category: category));
                }
            }
            else
            {
                foreach (var (c, def) in applicable)
                {
                    Components.Add(new ComponentRowViewModel(
                        c, def, catalog, EngineClass, PurchasePrice, aircraft.CurrentAirframeHours,
                        repairCommand, aircraft, _economy));
                }
            }

            _targetFuel = aircraft.FuelAmount;
            _selectedPlanId = CurrentInsurancePlan.Id;
            BuildInsurancePlans();
            UpdateReplacementPlans();
        }

        // --- Identificação ---
        public string Prefix => Aircraft.Prefix;
        public string Model => Aircraft.AircraftType?.Model ?? "N/A";
        public double PurchasePrice => Aircraft.AircraftType?.PurchasePrice ?? 0;
        public double MTOW => AircraftWeightSpecs.GetMtow(Aircraft.AircraftType?.Model, Aircraft.AircraftType);
        public double FuelCapacity => Aircraft.AircraftType?.FuelTankGallons ?? 0;
        public string FuelType => Aircraft.AircraftType?.FuelType ?? "AVGAS";
        public int MaxPax => Aircraft.AircraftType?.MaxPax ?? 0;
        public int MaxPayloadLbs => Aircraft.AircraftType?.MaxPayloadLbs ?? 0;
        public int CruiseSpeedKts => Aircraft.AircraftType?.CruiseSpeedKts ?? 0;
        public int RangeNM => Aircraft.AircraftType?.RangeNM ?? 0;
        public string Location => string.IsNullOrEmpty(Aircraft.CurrentLocationICAO) ? "—" : Aircraft.CurrentLocationICAO;
        public double AirframeHours => Aircraft.CurrentAirframeHours;
        public int LandingsCount => Aircraft.LandingsCount;
        public bool IsPiston => EngineClass == EngineClass.Piston;
        public string EngineClassText => EngineClass switch
        {
            EngineClass.Piston => "Pistão",
            EngineClass.Turboprop => "Turboélice",
            _ => "Jato"
        };
        public string Configuration => string.IsNullOrEmpty(Aircraft.Configuration) ? "Passageiro" : Aircraft.Configuration;
        public bool IsCargoConfig => CabinConversion.IsCargoConfiguration(Configuration);
        public bool HasConvertibleCabin { get; }
        public CabinCapacity EffectiveCapacity => CabinConversion.GetEffectiveCapacity(MaxPax, MaxPayloadLbs, Configuration, HasConvertibleCabin);
        public string ConfigurationDisplayText => !HasConvertibleCabin
            ? $"Passageiro: até {EffectiveCapacity.MaxPax} PAX e {EffectiveCapacity.MaxCargoLbs:N0} lb"
            : (IsCargoConfig
                ? $"Carga: até {EffectiveCapacity.MaxCargoLbs:N0} lb"
                : $"Passageiro: até {EffectiveCapacity.MaxPax} PAX e {EffectiveCapacity.MaxCargoLbs:N0} lb bagagem");

        [ObservableProperty] private bool _isActive;

        // --- Saúde geral e status ---
        public bool HasPartsDriven => PartComponentBridge.HasParts(Aircraft);

        private AircraftHealthSummary Summary =>
            AircraftHealthSummary.Compute(_allApplicableComponents, _catalog, EngineClass, Aircraft.CurrentAirframeHours);

        private bool IsAirworthinessInterdicted =>
            HasGroundingDefects || Status.Level is AircraftStatusLevel.Interdicted or AircraftStatusLevel.Destroyed;

        public string AirworthinessText
        {
            get
            {
                if (IsAirworthinessInterdicted)
                    return "Interditada";

                if (HasPartsDriven)
                {
                    return PartsAirworthinessState switch
                    {
                        PartDisplayState.Broken => "Peça quebrada",
                        PartDisplayState.Red => "Risco de pane",
                        PartDisplayState.Yellow => "Atenção",
                        PartDisplayState.Green => "Em ordem",
                        PartDisplayState.Worn => "Em ordem",
                        PartDisplayState.Uncertain => "Incerta — faça uma inspeção",
                        _ => "Em ordem"
                    };
                }
                return Summary.DisplayedAirworthiness.ToString();
            }
        }

        public string ConditionText
        {
            get
            {
                if (HasPartsDriven)
                {
                    return PartsConditionSummaryText;
                }
                return Summary.DisplayedCondition.ToString();
            }
        }

        public double AirworthinessMid => Summary.DisplayedAirworthiness.Mid;

        public SolidColorBrush AirworthinessBrush
        {
            get
            {
                if (IsAirworthinessInterdicted)
                    return HangarPalette.Red;

                if (HasPartsDriven)
                {
                    return PartsAirworthinessBrush;
                }
                return HangarPalette.ForHealth(AirworthinessMid);
            }
        }

        // --- Suporte a peças no topo ---
        private PartDisplayState _partsAirworthinessState = PartDisplayState.Green;
        public PartDisplayState PartsAirworthinessState => _partsAirworthinessState;

        public Geometry PartsAirworthinessIconGeometry =>
            IsAirworthinessInterdicted ? HangarIcons.Broken : HangarIcons.ForDisplayState(_partsAirworthinessState);

        public SolidColorBrush PartsAirworthinessBrush =>
            IsAirworthinessInterdicted ? HangarPalette.Red : HangarPalette.ForDisplayState(_partsAirworthinessState);

        private string _partsConditionSummaryText = string.Empty;
        public string PartsConditionSummaryText => _partsConditionSummaryText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PartsLine))]
        [NotifyPropertyChangedFor(nameof(HasPartsLine))]
        private string _latestCheckText = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(UninspectedPartsHint))]
        [NotifyPropertyChangedFor(nameof(UninspectedPartsHintBrush))]
        private int _uninspectedCount;

        public string UninspectedPartsHint => !HasPartsDriven
            ? string.Empty
            : UninspectedCount > 0
                ? (UninspectedCount == 1 ? "1 componente não inspecionado" : $"{UninspectedCount} componentes não inspecionados")
                : "Todas as peças inspecionadas";

        public SolidColorBrush UninspectedPartsHintBrush => UninspectedCount > 0 ? HangarPalette.Amber : HangarPalette.Green;

        private HangarInspectionKind _hoveredInspection = HangarInspectionKind.None;

        public void SetHoveredInspection(HangarInspectionKind kind)
        {
            if (_hoveredInspection == kind) return;
            _hoveredInspection = kind;
            foreach (var row in Components) row.ApplyHoveredInspection(kind);
            UpdateZoneInspectionHighlights(kind);
        }

        private void ReapplyHover()
        {
            foreach (var row in Components) row.ApplyHoveredInspection(_hoveredInspection);
            UpdateZoneInspectionHighlights(_hoveredInspection);
        }

        private void UpdateZoneInspectionHighlights(HangarInspectionKind kind)
        {
            foreach (var zone in Zones)
            {
                zone.UpdateInspectionHighlight(kind);
            }
        }

        private void RecalculateTopBoxes()
        {
            if (!HasPartsDriven)
            {
                _partsAirworthinessState = PartDisplayState.Green;
                _partsConditionSummaryText = string.Empty;
                LatestCheckText = string.Empty;
                UninspectedCount = 0;
                ReapplyHover();
                return;
            }

            var allPartDisplays = Components
                .SelectMany(c => c.Parts)
                .Select(p => p.Row.Display)
                .ToList();

            var (_, overallCounts) = PartHangarView.Summarize(allPartDisplays);

            _partsConditionSummaryText = HangarPalette.CountsText(overallCounts);
            LatestCheckText = PartHangarView.LatestCheckText(allPartDisplays);

            UninspectedCount = allPartDisplays.Count(d => PartHangarView.MatchesFilter(d, HangarPartFilter.Uninspected));

            var criticalKinds = _catalog.Components
                .Where(d => d.Critical)
                .Select(d => d.Kind)
                .ToHashSet();

            var criticalDisplays = Components
                .SelectMany(c => c.Parts)
                .Where(p => p.ComponentKind.HasValue && criticalKinds.Contains(p.ComponentKind.Value))
                .Select(p => p.Row.Display)
                .ToList();

            var (worstCritical, _) = PartHangarView.Summarize(criticalDisplays);
            _partsAirworthinessState = worstCritical;

            OnPropertyChanged(nameof(PartsAirworthinessState));
            OnPropertyChanged(nameof(PartsAirworthinessIconGeometry));
            OnPropertyChanged(nameof(PartsAirworthinessBrush));
            OnPropertyChanged(nameof(PartsConditionSummaryText));
            OnPropertyChanged(nameof(AirworthinessText));
            OnPropertyChanged(nameof(ConditionText));
            OnPropertyChanged(nameof(AirworthinessBrush));

            ReapplyHover();
        }

        private AircraftStatus Status
        {
            get
            {
                var status = AircraftStatusEvaluator.Evaluate(Aircraft, _allApplicableComponents, _catalog, EngineClass);
                if (status.Level is AircraftStatusLevel.Destroyed or AircraftStatusLevel.Interdicted) return status;

                // Peças quebradas que bloqueiam voo: interdita antes da checagem de panes
                if (PartComponentBridge.HasParts(Aircraft))
                {
                    var groundingParts = PartAirworthiness.GroundingParts(Aircraft.Parts, _partCatalog);
                    if (groundingParts.Count > 0)
                    {
                        int engineCount = Aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
                        string nomes = string.Join(", ", groundingParts.Select(p =>
                        {
                            var def = _partCatalog.Get(p.PartId);
                            return def != null ? PartHangarView.DisplayName(p, def, engineCount) : p.PartId;
                        }));
                        return new AircraftStatus(AircraftStatusLevel.Interdicted, "INTERDITADA (PEÇA)",
                            $"Peça quebrada: {nomes}. Troque a peça no Hangar.");
                    }
                }

                // Panes persistentes abertas: NO-GO interdita; diferida rebaixa "pronta" para atenção
                var grounding = OpenDefects.Where(d => d.IsGrounding).ToList();
                if (grounding.Count > 0)
                {
                    bool allGroundingInspection = DefectText.AllInspectionOnly(grounding, Aircraft.Parts);
                    string action = allGroundingInspection ? "Faça a inspeção na oficina." : "Repare a pane na oficina.";
                    return new AircraftStatus(AircraftStatusLevel.Interdicted, "GROUNDED (PANE)",
                        "Item inoperante: " + string.Join(", ", grounding.Select(d => d.Title)) + ". " + action);
                }

                if (OpenDefects.Count > 0 && status.Level is AircraftStatusLevel.Ready or AircraftStatusLevel.MaintenanceDue)
                    return new AircraftStatus(AircraftStatusLevel.Attention, "PANE DIFERIDA",
                        "Voo permitido com: " + string.Join(", ", OpenDefects.Select(d => d.Title)) + ".");
                return status;
            }
        }

        // --- Panes persistentes (discrepâncias abertas, addon ou simulador) ---
        public ObservableCollection<AircraftDefect> OpenDefects { get; } = new();
        public ObservableCollection<DefectRowViewModel> DefectRows { get; } = new();
        public bool HasOpenDefects => OpenDefects.Count > 0;
        public bool HasGroundingDefects => OpenDefects.Any(d => d.IsGrounding);
        public string DefectsPanelTitle => DefectText.DefectsPanelTitle(OpenDefects, Aircraft.Parts);

        public void SetOpenDefects(IEnumerable<AircraftDefect> defects)
        {
            OpenDefects.Clear();
            DefectRows.Clear();
            foreach (var d in defects)
            {
                OpenDefects.Add(d);
                DefectRows.Add(new DefectRowViewModel(d, _economy, DefectRowRepairCost(d), Aircraft.Parts));
            }
            OnPropertyChanged(nameof(HasOpenDefects));
            OnPropertyChanged(nameof(HasGroundingDefects));
            OnPropertyChanged(nameof(DefectsPanelTitle));
            OnPropertyChanged(nameof(TotalRepairCost));
            OnPropertyChanged(nameof(HasRepairs));
            OnPropertyChanged(nameof(ShowTopRepairAllButton));
            OnPropertyChanged(nameof(RepairAllLabel));
            OnPropertyChanged(nameof(RepairAllText));
            OnPropertyChanged(nameof(StatusLevel));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusDetail));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(AirworthinessText));
            OnPropertyChanged(nameof(AirworthinessBrush));
            OnPropertyChanged(nameof(PartsAirworthinessBrush));
            OnPropertyChanged(nameof(PartsAirworthinessIconGeometry));
            RebuildDecision();
        }

        /// <summary>
        /// Custo do reparo de uma pane sozinha, como o clique na linha cobra (B-17): pane ligada a peça quebrada
        /// custa a troca da peça; sem peça, o preço da pane (inspeção pelo preço atual).
        /// </summary>
        private double DefectRowRepairCost(AircraftDefect defect)
        {
            var quote = DefectPartLink.Quote(new[] { defect }, Aircraft.Parts, PurchasePrice);
            double partsCost = quote.PartsToReplace.Count > 0
                ? PartReplacementPlanner.Plan(quote.PartsToReplace, _partCatalog, _classKey, CareerClock, bands: _catalog.PartBands).TotalCost
                : 0.0;
            return Math.Round(partsCost + quote.DefectsCost, 2);
        }

        // --- Decisão unificada (HANGAR-UX) ---
        private HangarDecision? _decision;

        public HangarDecision Decision
        {
            get
            {
                if (_decision == null) RebuildDecision();
                return _decision!;
            }
        }

        public ObservableCollection<HangarActionRowViewModel> Actions { get; } = new();
        public ObservableCollection<HangarActionRowViewModel> VisibleActions { get; } = new();

        [ObservableProperty] private bool _showAllActions;

        partial void OnShowAllActionsChanged(bool value)
        {
            RebuildVisibleActions();
            OnPropertyChanged(nameof(HasMoreActions));
            OnPropertyChanged(nameof(ToggleActionsText));
        }

        public bool HasActions => Actions.Count > 0;
        public bool HasMoreActions => Actions.Count > 4;
        public string ToggleActionsText => ShowAllActions
            ? "Mostrar menos"
            : $"Mostrar mais {Math.Max(0, Actions.Count - 4)}";

        [RelayCommand]
        private void ToggleActions() => ShowAllActions = !ShowAllActions;

        public HangarActionRowViewModel? MainAction { get; private set; }
        public bool HasMainAction => MainAction != null;
        public string CertaintyText => Decision.CertaintyText;

        public string PartsLine
        {
            get
            {
                if (!HasPartsDriven) return string.Empty;
                var parts = new[] { CertaintyText, LatestCheckText }.Where(s => !string.IsNullOrWhiteSpace(s));
                return string.Join(" · ", parts);
            }
        }

        public bool HasPartsLine => !string.IsNullOrEmpty(PartsLine);

        private void RebuildVisibleActions()
        {
            VisibleActions.Clear();
            var source = ShowAllActions ? Actions : Actions.Take(4);
            foreach (var item in source) VisibleActions.Add(item);
        }

        public void RebuildDecision()
        {
            var defectsInput = OpenDefects
                .Select(d => new HangarDefectInput(
                    d.Id,
                    d.Title,
                    DefectText.Friendly(d),
                    DefectText.Technical(d),
                    d.IsGrounding,
                    DefectText.IsInspectionOnly(d, Aircraft.Parts),
                    DefectPartLink.LinkedBrokenParts(d, Aircraft.Parts).Select(p => p.Id).ToList(),
                    DefectRowRepairCost(d)))
                .ToList();

            var criticalKinds = _catalog.Components
                .Where(d => d.Critical)
                .Select(d => d.Kind)
                .ToHashSet();

            var partsInput = HasPartsDriven
                ? Components.SelectMany(c => c.Parts)
                    .Select(p => new HangarPartInput(
                        p.Part.Id,
                        p.DisplayName,
                        p.Row.Display.State,
                        p.Def.BlocksFlightWhenBroken,
                        p.ComponentKind.HasValue && criticalKinds.Contains(p.ComponentKind.Value),
                        p.LifeNote,
                        p.SourceInspectionKind,
                        p.ReplaceCost))
                    .ToList()
                : new List<HangarPartInput>();

            var componentsInput = partsInput.Count == 0
                ? Components
                    .Select(c => new HangarComponentInput(
                        c.Kind,
                        c.Name,
                        c.Range.Mid,
                        c.CanRepair,
                        c.RepairCost))
                    .ToList()
                : new List<HangarComponentInput>();

            var input = new HangarDecisionInput
            {
                IsDestroyed = AircraftStatusEvaluator.IsDestroyed(_allApplicableComponents),
                IsInterdicted = Aircraft.IsInterdicted,
                InterdictionReason = Aircraft.InterdictionReason ?? string.Empty,
                IsInsured = IsInsured,
                EngineClass = EngineClass,
                HoursUntilOil = Aircraft.HoursUntilNext50hInspection,
                HoursUntilAnnual = Aircraft.HoursUntilNext100hInspection,
                HoursUntilIgnition = Aircraft.HoursUntilNext500hInspection,
                HoursUntilOverhaul = Aircraft.EngineTboRemainingHours,
                OilCost = Cost50hInspection,
                AnnualCost = Cost100hInspection,
                IgnitionCost = Cost500hInspection,
                OverhaulCost = CostOverhaul,
                InsuranceCost = SelectedPlanPremium,
                Defects = defectsInput,
                Parts = partsInput,
                Components = componentsInput
            };

            _decision = HangarDecisionPlanner.Build(input);

            Actions.Clear();
            foreach (var item in _decision.Items)
            {
                Actions.Add(new HangarActionRowViewModel(item, _economy));
            }

            MainAction = _decision.Main != null && Actions.Count > 0 ? Actions[0] : null;
            RebuildVisibleActions();

            OnPropertyChanged(nameof(Decision));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusBadgeText));
            OnPropertyChanged(nameof(StatusDetail));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(IsCrashed));
            OnPropertyChanged(nameof(CanService));
            OnPropertyChanged(nameof(CertaintyText));
            OnPropertyChanged(nameof(PartsLine));
            OnPropertyChanged(nameof(HasPartsLine));
            OnPropertyChanged(nameof(MainAction));
            OnPropertyChanged(nameof(HasMainAction));
            OnPropertyChanged(nameof(HasActions));
            OnPropertyChanged(nameof(HasMoreActions));
            OnPropertyChanged(nameof(ToggleActionsText));
            OnPropertyChanged(nameof(ShowTopRepairAllButton));
        }

        public AircraftStatusLevel StatusLevel => Status.Level;
        public string StatusText => Decision.Title;
        public string StatusBadgeText => Decision.ShortTitle;
        public string StatusDetail => Decision.Reason;
        public SolidColorBrush StatusBrush => Decision.Verdict switch
        {
            HangarVerdict.CanFly => HangarPalette.Green,
            HangarVerdict.CanFlyWithRemarks => HangarPalette.Amber,
            _ => HangarPalette.Red
        };
        public bool IsCrashed => Decision.Verdict == HangarVerdict.Destroyed;
        public bool CanService => !IsCrashed;

        private bool HasExtraPartsToReplace
        {
            get
            {
                if (!PartComponentBridge.HasParts(Aircraft))
                {
                    return Components.Any(c => c.CanRepair);
                }

                var componentPartIds = Components
                    .Where(c => c.CanRepair && c.ReplacementPlan != null)
                    .SelectMany(c => c.ReplacementPlan!.Items)
                    .Select(i => i.Part.Id)
                    .ToList();
                if (componentPartIds.Count == 0) return false;
                if (OpenDefects.Count == 0) return true;

                var quote = DefectPartLink.Quote(OpenDefects, Aircraft.Parts);
                var linkedPartIds = quote.PartsToReplace.Select(p => p.Id).ToHashSet();
                return componentPartIds.Any(id => !linkedPartIds.Contains(id));
            }
        }

        public double TotalRepairCost
        {
            get
            {
                if (!PartComponentBridge.HasParts(Aircraft))
                {
                    double componentsCost = Components.Where(c => c.CanRepair).Sum(c => c.RepairCost);
                    double defectsCost = DefectPartLink.Quote(OpenDefects, Array.Empty<AircraftPart>(), PurchasePrice).DefectsCost;
                    return Math.Round(componentsCost + defectsCost, 2);
                }

                var componentParts = Components
                    .Where(c => c.CanRepair && c.ReplacementPlan != null)
                    .SelectMany(c => c.ReplacementPlan!.Items)
                    .Select(i => i.Part);

                var quote = DefectPartLink.Quote(OpenDefects, Aircraft.Parts, PurchasePrice);
                var allParts = new List<AircraftPart>();
                var seenIds = new HashSet<Guid>();
                foreach (var p in componentParts.Concat(quote.PartsToReplace))
                {
                    if (seenIds.Add(p.Id)) allParts.Add(p);
                }

                double partsCost = 0.0;
                if (allParts.Count > 0)
                {
                    var plan = PartReplacementPlanner.Plan(allParts, _partCatalog, _classKey, CareerClock, bands: _catalog.PartBands);
                    partsCost = plan.TotalCost;
                }

                return Math.Round(partsCost + quote.DefectsCost, 2);
            }
        }
        public bool HasRepairs => HasOpenDefects || HasExtraPartsToReplace || TotalRepairCost > 0;
        public bool ShowTopRepairAllButton =>
            HasRepairs && Decision.Items.Count(i => i.Kind is HangarActionKind.RepairDefect
                                                           or HangarActionKind.ReplacePart
                                                           or HangarActionKind.RepairComponent) >= 2;
        public string RepairAllLabel => DefectText.ServiceAllLabel(OpenDefects, Aircraft.Parts, HasExtraPartsToReplace, HasPartsDriven);
        public string RepairAllText => HasRepairs ? $"{RepairAllLabel} · {_economy.ApplyCost(TotalRepairCost):C0}" : RepairAllLabel;

        // --- Prazos reais (× 4) ---
        public string OilChangeLabel => $"Troca de óleo — a cada {MaintenancePricing.RealHours(MaintenancePricing.OilChangeIntervalHours):F0} h na vida real";
        public string AnnualInspectionLabel => $"Inspeção anual — a cada {MaintenancePricing.RealHours(MaintenancePricing.AnnualInspectionIntervalHours):F0} h na vida real (obrigatória)";
        public string IgnitionRevisionLabel => $"Revisão de ignição — a cada {MaintenancePricing.RealHours(MaintenancePricing.IgnitionRevisionIntervalHours):F0} h na vida real (magnetos e velas)";
        public string TboLabel => $"TBO {MaintenancePricing.RealHours(MaintenancePricing.TboHoursFor(EngineClass)):N0} h (vida real)";

        // --- Inspeções e TBO ---
        public double EngineTboRemainingHours => Math.Round(Aircraft.EngineTboRemainingHours, 1);
        public double HoursUntilNext50hInspection => Math.Round(Aircraft.HoursUntilNext50hInspection, 1);
        public double HoursUntilNext100hInspection => Math.Round(Aircraft.HoursUntilNext100hInspection, 1);
        public double HoursUntilNext500hInspection => Math.Round(Aircraft.HoursUntilNext500hInspection, 1);
        public bool IsInterdicted => Aircraft.IsInterdicted;
        public string InterdictionReason => Aircraft.InterdictionReason;

        public MaintenanceBarInfo OilBar => MaintenanceBar.Oil(Aircraft.HoursUntilNext50hInspection);
        public MaintenanceBarInfo AnnualBar => MaintenanceBar.Annual(Aircraft.HoursUntilNext100hInspection);
        public MaintenanceBarInfo IgnitionBar => MaintenanceBar.Ignition(Aircraft.HoursUntilNext500hInspection);
        public MaintenanceBarInfo TboBar => MaintenanceBar.Tbo(Aircraft.EngineTboRemainingHours, EngineClass);

        public GridLength OilBarFill => BarFill(OilBar.Fraction);
        public GridLength OilBarEmpty => BarEmpty(OilBar.Fraction);
        public SolidColorBrush OilBarBrush => BarFillBrush(OilBar);
        public SolidColorBrush OilBadgeBrush => BarBadgeBrush(OilBar);

        public GridLength AnnualBarFill => BarFill(AnnualBar.Fraction);
        public GridLength AnnualBarEmpty => BarEmpty(AnnualBar.Fraction);
        public SolidColorBrush AnnualBarBrush => BarFillBrush(AnnualBar);
        public SolidColorBrush AnnualBadgeBrush => BarBadgeBrush(AnnualBar);

        public GridLength IgnitionBarFill => BarFill(IgnitionBar.Fraction);
        public GridLength IgnitionBarEmpty => BarEmpty(IgnitionBar.Fraction);
        public SolidColorBrush IgnitionBarBrush => BarFillBrush(IgnitionBar);
        public SolidColorBrush IgnitionBadgeBrush => BarBadgeBrush(IgnitionBar);

        public GridLength TboBarFill => BarFill(TboBar.Fraction);
        public GridLength TboBarEmpty => BarEmpty(TboBar.Fraction);
        public SolidColorBrush TboBarBrush => BarFillBrush(TboBar);
        public SolidColorBrush TboBadgeBrush => BarBadgeBrush(TboBar);

        private static GridLength BarFill(double fraction)
        {
            double pct = Math.Clamp(fraction, 0.0, 1.0) * 100.0;
            return new GridLength(pct, GridUnitType.Star);
        }

        private static GridLength BarEmpty(double fraction)
        {
            double pct = Math.Clamp(fraction, 0.0, 1.0) * 100.0;
            return new GridLength(Math.Max(0.0, 100.0 - pct), GridUnitType.Star);
        }

        private static SolidColorBrush BarFillBrush(MaintenanceBarInfo bar) => bar.Status switch
        {
            MaintenanceBarStatus.Overdue => HangarPalette.Red,
            MaintenanceBarStatus.Attention => HangarPalette.Amber,
            _ => bar.IsElapsedBar ? HangarPalette.Cyan : HangarPalette.Green
        };

        private static SolidColorBrush BarBadgeBrush(MaintenanceBarInfo bar) => bar.Status switch
        {
            MaintenanceBarStatus.Overdue => HangarPalette.Red,
            MaintenanceBarStatus.Attention => HangarPalette.Amber,
            _ => HangarPalette.Green
        };

        public double EngineLifeHours => _catalog.Get(ComponentKind.Engine).LifeHoursFor(EngineClass);

        public double Cost50hInspection => MaintenancePricing.Cost50hInspection;
        /// <summary>Anual escalada pelo valor do avião (US$ 625 × preço ÷ 150 mil, entre 1 e 25).</summary>
        public double Cost100hInspection => MaintenancePricing.AnnualInspectionCost(PurchasePrice);
        public double Cost500hInspection => MaintenancePricing.Cost500hInspection;
        public double CostOverhaul => MaintenancePricing.CalculateOverhaulCost(PurchasePrice);
        public double CostToggleConfiguration => CabinConversion.GetCost(MTOW);
        public double DowntimeToggleConfiguration => CabinConversion.GetDowntimeHours(MTOW);
        public string TargetConfigurationName => IsCargoConfig ? "Passageiro" : "Carga";

        public string TextWalkaround => "Walkaround · $0";
        public string OilPriceText => $"{_economy.ApplyCost(Cost50hInspection):C0}";
        public string AnnualPriceText => $"{_economy.ApplyCost(Cost100hInspection):C0}";
        public string IgnitionPriceText => $"{_economy.ApplyCost(Cost500hInspection):C0}";
        public string OverhaulPriceText => $"{_economy.ApplyCost(CostOverhaul):C0}";
        public string TextToggleConfiguration => $"Converter para {TargetConfigurationName} · {_economy.ApplyCost(CostToggleConfiguration):C0} · {DowntimeToggleConfiguration:F0} h";
        public string OverhaulTooltip => $"Restaura o motor como novo e o TBO para {EngineLifeHours:N0} h";
        public string TboTooltip => $"{TboLabel} — {OverhaulTooltip}";
        public string WalkaroundTooltip => $"Inspeção visual sem custo.\nVerifica: {PartInspectionScope.ServiceReach(HangarInspectionKind.Walkaround)}.";
        public string OilBarTooltip => $"{OilChangeLabel}\nVerifica: {PartInspectionScope.ServiceReach(HangarInspectionKind.OilChange)}.";
        public string AnnualBarTooltip => $"{AnnualInspectionLabel}\nVerifica: {PartInspectionScope.ServiceReach(HangarInspectionKind.Annual)}.";
        public string IgnitionBarTooltip => $"{IgnitionRevisionLabel}\nVerifica: {PartInspectionScope.ServiceReach(HangarInspectionKind.Ignition)}.";
        public string OverhaulBarTooltip => $"{TboTooltip}\nVerifica: {PartInspectionScope.ServiceReach(HangarInspectionKind.Overhaul)}.";

        // --- Abastecimento ---
        private static readonly SolidColorBrush AvgasBadgeBrush = FreezeSolid(0x38, 0xBD, 0xF8);

        [ObservableProperty] private double _targetFuel;
        public double FuelAmount => Aircraft.FuelAmount;
        /// <summary>Tier do aeroporto onde o avião está (preço do combustível, como no briefing). Padrão 3 se o aeroporto não for achado.</summary>
        public int AirportTier { get; init; } = 3;
        public double FuelPricePerGallon => FuelPriceService.GetCurrentPrice(FuelType, AirportTier);
        public double RefuelGallons => Math.Max(0, TargetFuel - Aircraft.FuelAmount);
        public double RefuelCost => RefuelGallons * FuelPricePerGallon;
        public double RefuelCostPrice => _economy.ApplyCost(RefuelCost);
        public bool CanRefuel => RefuelCost > 0.01 && !IsCrashed;
        public string RefuelButtonText => CanRefuel ? $"Abastecer {RefuelGallons:F1} gal · {RefuelCostPrice:C0}" : "Ajuste o volume para abastecer";

        public bool IsJetFuel => FuelType.Contains("JET", StringComparison.OrdinalIgnoreCase);
        public SolidColorBrush FuelTypeBadgeBrush => IsJetFuel ? HangarPalette.Amber : AvgasBadgeBrush;
        public double FuelFraction => FuelCapacity > 0 ? Math.Clamp(FuelAmount / FuelCapacity, 0.0, 1.0) : 0.0;
        public bool IsLowFuel => FuelCapacity > 0 && FuelFraction < 0.25;
        public SolidColorBrush FuelBarBrush => IsLowFuel ? HangarPalette.Red : HangarPalette.Amber;
        public GridLength FuelFillWidth => new(FuelFraction * 100.0, GridUnitType.Star);
        public GridLength FuelEmptyWidth => new(Math.Max(0.0, 100.0 - FuelFraction * 100.0), GridUnitType.Star);
        public SolidColorBrush InsuranceBadgeBrush => IsInsured ? HangarPalette.Secondary : HangarPalette.Red;

        public double FuelAmountLbs => Math.Round(new FuelGallons(FuelAmount).ToWeightLbs(FuelType), 0);
        public double FuelCapacityLbs => Math.Round(new FuelGallons(FuelCapacity).ToWeightLbs(FuelType), 0);
        public double TargetFuelLbs => Math.Round(new FuelGallons(TargetFuel).ToWeightLbs(FuelType), 0);
        public double TargetFuelFraction => FuelCapacity > 0 ? Math.Clamp(TargetFuel / FuelCapacity, 0.0, 1.0) : 0.0;
        public GridLength TargetFuelFillWidth => new(TargetFuelFraction * 100.0, GridUnitType.Star);
        public GridLength TargetFuelEmptyWidth => new(Math.Max(0.0, 100.0 - TargetFuelFraction * 100.0), GridUnitType.Star);
        public string RefuelDeltaLabel => CanRefuel
            ? $"ABASTECER +{RefuelGallons:F1} GAL (+{Math.Round(new FuelGallons(RefuelGallons).ToWeightLbs(FuelType), 0):N0} LBS)"
            : "TANQUE SINCRONIZADO";

        partial void OnTargetFuelChanged(double value)
        {
            if (value < Aircraft.FuelAmount) { TargetFuel = Aircraft.FuelAmount; return; }
            OnPropertyChanged(nameof(RefuelGallons));
            OnPropertyChanged(nameof(RefuelCost));
            OnPropertyChanged(nameof(RefuelCostPrice));
            OnPropertyChanged(nameof(CanRefuel));
            OnPropertyChanged(nameof(RefuelButtonText));
            OnPropertyChanged(nameof(TargetFuelLbs));
            OnPropertyChanged(nameof(TargetFuelFraction));
            OnPropertyChanged(nameof(TargetFuelFillWidth));
            OnPropertyChanged(nameof(TargetFuelEmptyWidth));
            OnPropertyChanged(nameof(RefuelDeltaLabel));
        }

        [RelayCommand]
        private void SetFuelTarget(string? preset)
        {
            if (FuelCapacity <= 0) return;
            double desired = preset switch
            {
                "+10%" => TargetFuel + FuelCapacity * 0.10,
                "50%" => FuelCapacity * 0.50,
                "100%" or "full" => FuelCapacity,
                _ => TargetFuel
            };
            TargetFuel = Math.Clamp(Math.Round(desired, 1), Aircraft.FuelAmount, FuelCapacity);
        }

        private static SolidColorBrush FreezeSolid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        // --- Seguro e custo operacional ---
        public double HullValue => Aircraft.AircraftType != null
            ? AircraftValuation.TableValue(Aircraft.AircraftType, AircraftValuation.ResolveYear(Aircraft))
            : PurchasePrice;
        public InsurancePlan CurrentInsurancePlan => InsurancePolicy.ResolvePlan(_insuranceRules, Aircraft.InsurancePlanId);
        public InsurancePlan SelectedInsurancePlan => InsurancePolicy.ResolvePlan(_insuranceRules, SelectedPlanId);
        public double InsurancePremium => InsurancePolicy.MonthlyPremium(_insuranceRules, CurrentInsurancePlan.Id, _classKey, HullValue);
        public double InsurancePremiumPrice => _economy.ApplyCost(InsurancePremium);
        public double InsuranceDeductible => InsurancePolicy.Deductible(_insuranceRules, CurrentInsurancePlan.Id, HullValue);
        public double InsurancePayout => InsurancePolicy.Payout(_insuranceRules, CurrentInsurancePlan.Id, HullValue);
        public bool IsInsured => InsurancePolicy.IsActive(Aircraft.InsuranceExpirationDate, CareerClock);
        public int InsuranceDaysLeft => InsurancePolicy.DaysLeft(Aircraft.InsuranceExpirationDate, CareerClock);
        public string InsurancePlanBadge => IsInsured ? CurrentInsurancePlan.Badge : "SEG. VENCIDO";
        public string InsuranceStatusText => IsInsured ? $"ATIVA ({InsuranceDaysLeft} DIAS)" : "SEM COBERTURA / VENCIDO";
        public SolidColorBrush InsuranceBrush => IsInsured ? HangarPalette.Green : HangarPalette.Red;
        public string InsuranceExpiryText => IsInsured
            ? $"vence em {Aircraft.InsuranceExpirationDate:dd/MM/yyyy} ({InsuranceDaysLeft} dias) · {CurrentInsurancePlan.Name}"
            : "sem cobertura";

        public ObservableCollection<InsurancePlanOptionViewModel> InsurancePlans { get; } = new();

        [ObservableProperty] private string _selectedPlanId = InsurancePolicy.BasicPlanId;

        partial void OnSelectedPlanIdChanged(string value)
        {
            UpdateInsurancePlanStates();
            OnPropertyChanged(nameof(SelectedInsurancePlan));
            OnPropertyChanged(nameof(SelectedPlanPremium));
            OnPropertyChanged(nameof(SelectedPlanPremiumPrice));
            OnPropertyChanged(nameof(SelectedPlanPayout));
            OnPropertyChanged(nameof(SelectedPlanDeductible));
            OnPropertyChanged(nameof(InsuranceButtonText));
            OnPropertyChanged(nameof(CanBuyInsurance));
            RebuildDecision();
        }

        [RelayCommand]
        private void SelectInsurancePlan(string? id)
        {
            SelectedPlanId = InsurancePolicy.NormalizePlanId(_insuranceRules, id);
        }

        public double SelectedPlanPremium => InsurancePolicy.MonthlyPremium(_insuranceRules, SelectedInsurancePlan.Id, _classKey, HullValue);
        public double SelectedPlanPremiumPrice => _economy.ApplyCost(SelectedPlanPremium);
        public double SelectedPlanPayout => InsurancePolicy.Payout(_insuranceRules, SelectedInsurancePlan.Id, HullValue);
        public double SelectedPlanDeductible => InsurancePolicy.Deductible(_insuranceRules, SelectedInsurancePlan.Id, HullValue);

        /// <summary>Falso quando o plano selecionado já está pago e ativo (só renova depois de vencido).</summary>
        public bool CanBuyInsurance => CanService && InsurancePolicy.RenewalBlockReason(
            Aircraft.InsuranceExpirationDate, CurrentInsurancePlan.Id, SelectedInsurancePlan.Id, CareerClock) == null;

        public string InsuranceButtonText
        {
            get
            {
                var plan = SelectedInsurancePlan;
                string shortName = ShortPlanName(plan);
                if (!IsInsured)
                    return $"Ativar {shortName} · {SelectedPlanPremiumPrice:C0}";

                if (string.Equals(plan.Id, CurrentInsurancePlan.Id, StringComparison.OrdinalIgnoreCase))
                    return $"Seguro ativo até {Aircraft.InsuranceExpirationDate:dd/MM/yyyy}";

                return $"Trocar para {shortName} · {SelectedPlanPremiumPrice:C0} ({_insuranceRules.TermDays} dias a partir de hoje)";
            }
        }

        private static string ShortPlanName(InsurancePlan plan)
        {
            int idx = plan.Name.IndexOf('(');
            return (idx > 0 ? plan.Name[..idx] : plan.Name).Trim();
        }

        private void BuildInsurancePlans()
        {
            InsurancePlans.Clear();
            string currentId = CurrentInsurancePlan.Id;
            bool active = IsInsured;
            foreach (var plan in _insuranceRules.Plans)
            {
                double price = _economy.ApplyCost(InsurancePolicy.MonthlyPremium(_insuranceRules, plan.Id, _classKey, HullValue));
                bool isCurrent = active && string.Equals(plan.Id, currentId, StringComparison.OrdinalIgnoreCase);
                bool isSelected = string.Equals(plan.Id, SelectedPlanId, StringComparison.OrdinalIgnoreCase);
                InsurancePlans.Add(new InsurancePlanOptionViewModel(plan, price, isCurrent, isSelected));
            }
        }

        private void UpdateInsurancePlanStates()
        {
            string currentId = CurrentInsurancePlan.Id;
            bool active = IsInsured;
            foreach (var item in InsurancePlans)
            {
                item.IsCurrent = active && string.Equals(item.Id, currentId, StringComparison.OrdinalIgnoreCase);
                item.IsSelected = string.Equals(item.Id, SelectedPlanId, StringComparison.OrdinalIgnoreCase);
            }
        }

        // --- Custo operacional estimado / hora (DOC) ---
        public string DocFuelPerHourText
        {
            get
            {
                double gph = Aircraft.AircraftType?.FuelConsumptionGPH ?? 0.0;
                if (gph <= 0) return "—";
                double cost = _economy.ApplyCost(gph * FuelPricePerGallon);
                return $"{cost:C0}/h";
            }
        }

        public string DocOverhaulPerHourText
        {
            get
            {
                double tbo = MaintenancePricing.TboHoursFor(EngineClass);
                double cost = tbo > 0 ? _economy.ApplyCost(CostOverhaul / tbo) : 0.0;
                return $"{cost:C0}/h";
            }
        }

        public string DocTotalPerHourText
        {
            get
            {
                double gph = Aircraft.AircraftType?.FuelConsumptionGPH ?? 0.0;
                if (gph <= 0) return "—";
                double fuel = _economy.ApplyCost(gph * FuelPricePerGallon);
                double tbo = MaintenancePricing.TboHoursFor(EngineClass);
                double overhaul = tbo > 0 ? _economy.ApplyCost(CostOverhaul / tbo) : 0.0;
                return $"{(fuel + overhaul):C0}/h";
            }
        }

        public string DocInsuranceMonthlyText => $"+ seguro {InsurancePremiumPrice:C0}/mês";

        /// <summary>
        /// Atualiza os planos de substituição física de peças para cada linha de componente.
        /// </summary>
        public void UpdateReplacementPlans()
        {
            bool hasParts = PartComponentBridge.HasParts(Aircraft);
            if (!hasParts)
            {
                foreach (var row in Components)
                {
                    row.SetReplacementPlan(null);
                    row.SetParts(Array.Empty<PartRowViewModel>());
                }
                RebuildZones();
                RecalculateTopBoxes();
                OnPropertyChanged(nameof(DefectsPanelTitle));
                OnPropertyChanged(nameof(TotalRepairCost));
                OnPropertyChanged(nameof(HasRepairs));
                OnPropertyChanged(nameof(ShowTopRepairAllButton));
                OnPropertyChanged(nameof(RepairAllLabel));
                OnPropertyChanged(nameof(RepairAllText));
                RebuildDecision();
                return;
            }

            var mapping = PartComponentMapping.CreateDefault();
            var partsByCategory = new Dictionary<string, List<AircraftPart>>(StringComparer.OrdinalIgnoreCase);
            var kindByPartId = new Dictionary<Guid, ComponentKind>();
            foreach (var part in Aircraft.Parts)
            {
                var def = _partCatalog.Get(part.PartId);
                if (def == null) continue;
                var kind = mapping.ResolveComponentKind(def.Group);
                if (kind.HasValue)
                {
                    kindByPartId[part.Id] = kind.Value;
                }
                var category = _hangarCategories.Resolve(def);
                if (category != null)
                {
                    if (!partsByCategory.TryGetValue(category.Id, out var list))
                    {
                        list = new List<AircraftPart>();
                        partsByCategory[category.Id] = list;
                    }
                    list.Add(part);
                }
            }

            int engineCount = Aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
            double growthPerHour = _catalog.Visibility?.GrowthPerHour ?? 0.4;

            foreach (var row in Components)
            {
                var groupParts = !string.IsNullOrEmpty(row.CategoryId) && partsByCategory.TryGetValue(row.CategoryId, out var catParts)
                    ? catParts
                    : new List<AircraftPart>();

                if (groupParts.Count > 0)
                {
                    var recommended = PartReplacementPlanner.SelectRecommendedKnown(groupParts, _catalog.PartBands);
                    var plan = PartReplacementPlanner.Plan(recommended, _partCatalog, _classKey, CareerClock, bands: _catalog.PartBands);
                    row.SetReplacementPlan(plan);

                    var hangarRows = PartHangarView.BuildList(groupParts, _partCatalog, engineCount, Aircraft.CurrentAirframeHours, CareerClock, _catalog.PartBands, growthPerHour);
                    var partRowViewModels = new List<PartRowViewModel>();
                    foreach (var hRow in hangarRows)
                    {
                        var singlePlan = PartReplacementPlanner.Plan(new[] { hRow.Part }, _partCatalog, _classKey, CareerClock, bands: _catalog.PartBands);
                        string replaceText = $"Trocar · {_economy.ApplyCost(singlePlan.TotalCost):C0}";
                        var partKind = kindByPartId.TryGetValue(hRow.Part.Id, out var k) ? k : row.Kind;
                        partRowViewModels.Add(new PartRowViewModel(hRow, replaceText, _replacePartCommand, partKind, singlePlan.TotalCost));
                    }
                    row.SetParts(partRowViewModels);
                }
                else
                {
                    row.SetReplacementPlan(new PartReplacementPlan(Array.Empty<PartReplacementItem>(), 0.0, 0.0));
                    row.SetParts(Array.Empty<PartRowViewModel>());
                }
            }

            RebuildZones();
            RecalculateTopBoxes();

            OnPropertyChanged(nameof(DefectsPanelTitle));
            OnPropertyChanged(nameof(TotalRepairCost));
            OnPropertyChanged(nameof(HasRepairs));
            OnPropertyChanged(nameof(ShowTopRepairAllButton));
            OnPropertyChanged(nameof(RepairAllLabel));
            OnPropertyChanged(nameof(RepairAllText));
            RebuildDecision();
        }

        private void RebuildZones()
        {
            if (_hangarZones.All.Count == 0)
            {
                Zones.Clear();
                return;
            }

            var existingById = Zones.ToDictionary(z => z.Id, StringComparer.OrdinalIgnoreCase);
            var orderedZones = new List<HangarZoneViewModel>();

            if (HasPartsDriven)
            {
                var recommendedPartIds = Components
                    .Where(c => c.ReplacementPlan != null)
                    .SelectMany(c => c.ReplacementPlan!.Items)
                    .Select(i => i.Part.Id)
                    .ToHashSet();

                var itemsByZone = new Dictionary<string, List<(ComponentRowViewModel CategoryRow, PartRowViewModel PartRow)>>(StringComparer.OrdinalIgnoreCase);
                foreach (var catRow in Components)
                {
                    foreach (var partRow in catRow.Parts)
                    {
                        var zone = _hangarZones.Resolve(partRow.Def.Id, partRow.Def.Group, catRow.CategoryId);
                        if (zone == null) continue;

                        if (!itemsByZone.TryGetValue(zone.Id, out var list))
                        {
                            list = new List<(ComponentRowViewModel, PartRowViewModel)>();
                            itemsByZone[zone.Id] = list;
                        }
                        list.Add((catRow, partRow));
                    }
                }

                foreach (var zone in _hangarZones.All)
                {
                    if (!itemsByZone.TryGetValue(zone.Id, out var zoneItems) || zoneItems.Count == 0) continue;

                    string displayName = string.Equals(zone.Id, "motor", StringComparison.OrdinalIgnoreCase) && _engineCount > 1
                        ? "Motores"
                        : zone.Name;
                    var anchors = Blueprint.GetAnchorsOrCenter(zone.AnchorCategory, _hangarBlueprints.Canvas);

                    var seenPartIds = new HashSet<Guid>();
                    var zoneRecommended = new List<AircraftPart>();
                    foreach (var (_, partRow) in zoneItems)
                    {
                        if (recommendedPartIds.Contains(partRow.Part.Id) && seenPartIds.Add(partRow.Part.Id))
                        {
                            zoneRecommended.Add(partRow.Part);
                        }
                    }

                    var repairPlan = zoneRecommended.Count > 0
                        ? PartReplacementPlanner.Plan(zoneRecommended, _partCatalog, _classKey, CareerClock, bands: _catalog.PartBands)
                        : new PartReplacementPlan(Array.Empty<PartReplacementItem>(), 0.0, 0.0);

                    if (!existingById.TryGetValue(zone.Id, out var vm))
                    {
                        vm = new HangarZoneViewModel(zone, displayName, anchors);
                    }
                    vm.UpdateParts(displayName, zoneItems, repairPlan, _economy, Cost50hInspection, Cost100hInspection);
                    orderedZones.Add(vm);
                }
            }
            else
            {
                var rowsByZone = new Dictionary<string, List<ComponentRowViewModel>>(StringComparer.OrdinalIgnoreCase);
                foreach (var catRow in Components)
                {
                    var zone = _hangarZones.Resolve(null, null, HangarBlueprints.ClassicCategoryId(catRow.Kind));
                    if (zone == null) continue;

                    if (!rowsByZone.TryGetValue(zone.Id, out var list))
                    {
                        list = new List<ComponentRowViewModel>();
                        rowsByZone[zone.Id] = list;
                    }
                    list.Add(catRow);
                }

                foreach (var zone in _hangarZones.All)
                {
                    if (!rowsByZone.TryGetValue(zone.Id, out var zoneRows) || zoneRows.Count == 0) continue;

                    string displayName = string.Equals(zone.Id, "motor", StringComparison.OrdinalIgnoreCase) && _engineCount > 1
                        ? "Motores"
                        : zone.Name;
                    var anchors = Blueprint.GetAnchorsOrCenter(zone.AnchorCategory, _hangarBlueprints.Canvas);

                    if (!existingById.TryGetValue(zone.Id, out var vm))
                    {
                        vm = new HangarZoneViewModel(zone, displayName, anchors);
                    }
                    vm.UpdateClassic(displayName, zoneRows);
                    orderedZones.Add(vm);
                }
            }

            Zones.Clear();
            foreach (var vm in orderedZones)
            {
                Zones.Add(vm);
            }
            UpdateZoneInspectionHighlights(_hoveredInspection);
        }

        /// <summary>Recalcula tudo após um serviço ou recarga.</summary>
        public void Refresh()
        {
            UpdateReplacementPlans();
            foreach (var row in Components) row.Refresh(Aircraft.CurrentAirframeHours, Aircraft);
            if (TargetFuel < Aircraft.FuelAmount) TargetFuel = Aircraft.FuelAmount;
            RecalculateTopBoxes();
            UpdateInsurancePlanStates();
            RebuildDecision();
            OnPropertyChanged(string.Empty);
        }
    }
}
