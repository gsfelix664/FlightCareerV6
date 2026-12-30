using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Services;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Views;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>
    /// Hangar: frota, barras por componente, reparos, inspeções, walkaround, abastecimento e seguro.
    /// Cada operação usa um contexto novo do banco (dados sempre atuais, sem entidades presas em cache)
    /// e grava os componentes e as colunas antigas sincronizadas (mercado/HUD/FlightService ainda as leem).
    /// </summary>
    public partial class HangarViewModel : ObservableObject
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        private readonly ComponentCatalog _catalog;
        private readonly PartCatalog _partCatalog;
        private readonly AircraftLimitResolver? _limitResolver;
        private readonly ISimConnectService? _simConnect;
        private readonly Services.FlightMonitor? _flightMonitor;
        private readonly IRandomSource _random = new SystemRandomSource();
        private Guid _pilotId;
        private DifficultyMode _pilotDifficulty = DifficultyMode.Medium;
        private Guid? _lastSelectedAircraftId;
        [ObservableProperty] private ObservableCollection<PilotAircraftWrapper> _fleet = new();
        [ObservableProperty] private PilotAircraftWrapper? _selectedAircraft;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedZone))]
        [NotifyPropertyChangedFor(nameof(HasSelectedZone))]
        private string? _selectedZoneId;
        [ObservableProperty] private bool _isMonitoring;
        [ObservableProperty] private bool _isInsuranceExpanded;
        [ObservableProperty] private bool _isCostsExpanded;
        [ObservableProperty] private string _careerDateText = string.Empty;
        [ObservableProperty] private string _readyCountText = "0";
        [ObservableProperty] private string _maintenanceCountText = "0";
        [ObservableProperty] private string _balanceText = "$0";
        private DateTime _careerClock = DateTime.UtcNow;

        public string FleetCountText => Fleet.Count == 1 ? "1 aeronave" : $"{Fleet.Count} aeronaves";

        public HangarViewModel(
            IDbContextFactory<AppDbContext> contextFactory,
            ComponentCatalog catalog,
            ISimConnectService? simConnect = null,
            Services.FlightMonitor? flightMonitor = null,
            PartCatalog? partCatalog = null,
            AircraftLimitResolver? limitResolver = null,
            WearRuleCatalog? wearRules = null,
            InsuranceRules? insuranceRules = null,
            HangarCategories? hangarCategories = null,
            HangarBlueprints? hangarBlueprints = null,
            HangarZones? hangarZones = null)
        {
            _contextFactory = contextFactory;
            _catalog = catalog;
            _simConnect = simConnect;
            _flightMonitor = flightMonitor;
            _partCatalog = partCatalog ?? PartCatalog.LoadDefault();
            _limitResolver = limitResolver;
            _wearRules = wearRules ?? WearRuleCatalog.LoadDefault();
            _insuranceRules = insuranceRules ?? InsuranceRules.LoadDefault();
            _hangarCategories = hangarCategories ?? HangarCategories.LoadDefault();
            _hangarBlueprints = hangarBlueprints ?? HangarBlueprints.LoadDefault();
            _hangarZones = hangarZones ?? HangarZones.LoadDefault();
        }

        private readonly WearRuleCatalog _wearRules;
        private readonly InsuranceRules _insuranceRules;
        private readonly HangarCategories _hangarCategories;
        private readonly HangarBlueprints _hangarBlueprints;
        private readonly HangarZones _hangarZones;

        public async Task InitializeAsync(Guid pilotId)
        {
            _pilotId = pilotId;
            await LoadFleetAsync();
        }

        public async Task LoadFleetAsync(Guid? keepSelection = null)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            var pilot = await context.Pilots
                .Include(p => p.Hangar).ThenInclude(a => a.AircraftType)
                .Include(p => p.Hangar).ThenInclude(a => a.Components)
                .Include(p => p.Hangar).ThenInclude(a => a.Parts)
                .FirstOrDefaultAsync(p => p.Id == _pilotId);
            if (pilot == null) return;

            _pilotDifficulty = pilot.Difficulty;
            _careerClock = pilot.CareerClockUtc;
            CareerDateText = $"Dia da carreira: {_careerClock:dd/MM/yyyy}";

            // Aeronaves novas (compra / criação de piloto) recebem componentes; danos gravados fora do voo
            // (ex.: crash no pouso pelo FlightService) são aplicados às barras.
            bool changed = false;
            foreach (var aircraft in pilot.Hangar)
            {
                var engineClass = _catalog.ResolveEngineClass(aircraft.AircraftType);
                var existing = aircraft.Components.Select(c => c.Kind).ToHashSet();
                var missing = LegacyComponentMigrator.CreateComponents(aircraft, engineClass, _catalog, _random)
                    .Where(c => !existing.Contains(c.Kind)).ToList();
                if (missing.Count > 0)
                {
                    context.AircraftComponents.AddRange(missing);
                    foreach (var m in missing) if (!aircraft.Components.Contains(m)) aircraft.Components.Add(m);
                    changed = true;
                }
                if (LegacyConditionBridge.ReconcileFromLegacy(aircraft, aircraft.Components, _random, _catalog.Visibility) > 0) changed = true;
                LegacyConditionBridge.WriteToLegacy(aircraft, aircraft.Components);

                if (aircraft.IsInterdicted && aircraft.HoursUntilNext100hInspection > 0 &&
                    (aircraft.InterdictionReason?.Contains("TBO", StringComparison.OrdinalIgnoreCase) == true))
                {
                    aircraft.IsInterdicted = false;
                    aircraft.InterdictionReason = string.Empty;
                    changed = true;
                }

                if (InsurancePolicy.EnsureInitialRetaIfUnset(aircraft, pilot.CareerClockUtc, _insuranceRules.TermDays))
                {
                    changed = true;
                }
            }
            if (changed || context.ChangeTracker.HasChanges()) await context.SaveChangesAsync();

            var repair = RepairComponentCommand;
            var replace = ReplacePartCommand;
            // B-41: o preço do combustível no Hangar usa o tier do aeroporto onde o avião está.
            var fleetIcaos = pilot.Hangar.Select(a => a.CurrentLocationICAO).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            var tierByIcao = await context.Airports.AsNoTracking()
                .Where(ap => fleetIcaos.Contains(ap.ICAO))
                .Select(ap => new { ap.ICAO, ap.Tier })
                .ToDictionaryAsync(ap => ap.ICAO, ap => ap.Tier);
            var pilotFlights = await context.Flights.AsNoTracking()
                .Where(f => f.PilotId == pilot.Id)
                .Select(f => new Flight { Date = f.Date, DurationHours = f.DurationHours, IsTotalLoss = f.IsTotalLoss })
                .ToListAsync();
            int recentLosses = AccidentHistory.RecentLosses(pilotFlights, _insuranceRules.AccidentWindowFlightHours);

            var wrapped = pilot.Hangar
                .OrderBy(a => a.Prefix)
                .Select(a => new PilotAircraftWrapper(a, _catalog, repair, _careerClock, _partCatalog, ResolveClassKey(a), HasConvertibleCabin(a), replace, _pilotDifficulty, _insuranceRules, _hangarCategories, _hangarBlueprints, _hangarZones, ResolveEngineCount(a), recentLosses)
                {
                    IsActive = a.Id == pilot.ActiveAircraftId,
                    AirportTier = !string.IsNullOrEmpty(a.CurrentLocationICAO) && tierByIcao.TryGetValue(a.CurrentLocationICAO, out var tier) ? tier : 3,
                })
                .ToList();

            // Panes persistentes abertas (gravadas pelo voo/vigia em outros contextos)
            var fleetIds = wrapped.Select(w => w.Aircraft.Id).ToList();
            var openDefects = await context.AircraftDefects.AsNoTracking()
                .Where(d => fleetIds.Contains(d.PilotAircraftId) && !d.IsResolved)
                .ToListAsync();
            foreach (var w in wrapped)
                w.SetOpenDefects(openDefects.Where(d => d.PilotAircraftId == w.Aircraft.Id).OrderBy(d => d.DetectedAtUtc));

            int readyCount = wrapped.Count(w => w.Decision.Verdict is HangarVerdict.CanFly or HangarVerdict.CanFlyWithRemarks);
            ReadyCountText = readyCount.ToString();
            MaintenanceCountText = (wrapped.Count - readyCount).ToString();
            BalanceText = $"{pilot.Balance:C0}";

            Fleet = new ObservableCollection<PilotAircraftWrapper>(wrapped);
            OnPropertyChanged(nameof(FleetCountText));
            var selectId = keepSelection ?? SelectedAircraft?.Aircraft.Id ?? pilot.ActiveAircraftId;
            SelectedAircraft = Fleet.FirstOrDefault(a => a.Aircraft.Id == selectId) ?? Fleet.FirstOrDefault();
            RefreshSelectedAircraftParts();
        }

        public HangarZoneViewModel? SelectedZone => SelectedAircraft == null || string.IsNullOrEmpty(SelectedZoneId)
            ? null
            : SelectedAircraft.Zones.FirstOrDefault(z => string.Equals(z.Id, SelectedZoneId, StringComparison.OrdinalIgnoreCase));

        public bool HasSelectedZone => SelectedZone != null;

        partial void OnSelectedAircraftChanged(PilotAircraftWrapper? value)
        {
            // Ao recarregar a frota, a ListBox passa SelectedAircraft por null antes do wrapper novo:
            // null não é troca de avião, então a zona aberta é mantida.
            if (value == null)
            {
                SyncSelectedZoneState();
                return;
            }

            var newId = value.Aircraft.Id;
            if (newId != _lastSelectedAircraftId)
            {
                _lastSelectedAircraftId = newId;
                SelectedZoneId = null;
                value.ShowAllActions = false;
                if (!value.IsInsured)
                {
                    IsInsuranceExpanded = true;
                }
            }

            RefreshSelectedAircraftParts();
        }

        private void SyncSelectedZoneState()
        {
            if (SelectedAircraft == null)
            {
                OnPropertyChanged(nameof(SelectedZone));
                OnPropertyChanged(nameof(HasSelectedZone));
                return;
            }

            var targetId = SelectedZoneId;
            HangarZoneViewModel? matched = null;
            foreach (var z in SelectedAircraft.Zones)
            {
                bool match = !string.IsNullOrEmpty(targetId)
                    && string.Equals(z.Id, targetId, StringComparison.OrdinalIgnoreCase);
                z.IsSelected = match;
                if (match) matched = z;
            }

            if (matched == null && !string.IsNullOrEmpty(SelectedZoneId))
            {
                SelectedZoneId = null;
            }

            OnPropertyChanged(nameof(SelectedZone));
            OnPropertyChanged(nameof(HasSelectedZone));
        }

        private void RefreshSelectedAircraftParts()
        {
            if (SelectedAircraft == null)
            {
                SyncSelectedZoneState();
                return;
            }

            SelectedAircraft.UpdateReplacementPlans();
            SyncSelectedZoneState();
        }

        private string ResolveClassKey(PilotAircraft a)
        {
            var model = a.AircraftType?.Model ?? string.Empty;
            var engineClass = _catalog.ResolveEngineClass(a.AircraftType);
            var profile = _limitResolver?.FindById(model) ?? _limitResolver?.FindProfile(model, model);
            var features = profile?.Features ?? Array.Empty<string>();
            int engineCount = profile?.EngineCount ?? 1;
            double price = a.AircraftType?.PurchasePrice ?? 0.0;
            return AircraftEconomyClass.Resolve(model, engineClass.ToString(), engineCount, features, price);
        }

        private bool HasConvertibleCabin(PilotAircraft a)
        {
            if (a.AircraftType?.HasConvertibleCabin == true) return true;
            var model = a.AircraftType?.Model ?? string.Empty;
            var profile = _limitResolver?.FindById(model) ?? _limitResolver?.FindProfile(model, model);
            var features = profile?.Features ?? Array.Empty<string>();
            return CabinConversion.HasConvertibleCabin(features);
        }

        private int ResolveEngineCount(PilotAircraft a)
        {
            int fromParts = a.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
            var model = a.AircraftType?.Model ?? string.Empty;
            var profile = _limitResolver?.FindById(model) ?? _limitResolver?.FindProfile(model, model);
            return Math.Max(1, Math.Max(profile?.EngineCount ?? 1, fromParts));
        }

        // ------------------------------------------------------------------ Infraestrutura de serviços

        private bool CanOperate(bool allowCrashed = false)
        {
            if (SelectedAircraft == null) return false;
            if (IsMonitoring)
            {
                if (_flightMonitor != null && !_flightMonitor.IsFlightActive)
                {
                    ThemedDialog.Info("Voo em preparação", "O monitoramento do voo já foi iniciado no briefing, mas o voo ainda não começou. Para usar o hangar, clique em CANCELAR VOO no briefing: os contratos e as escalas já voadas continuam aceitos. Depois, inicie o voo de novo.", DialogKind.Warning);
                    return false;
                }
                ThemedDialog.Info("Voo em andamento", "Serviços do hangar não podem ser feitos durante um voo.", DialogKind.Warning);
                return false;
            }
            if (!allowCrashed && SelectedAircraft.IsCrashed)
            {
                ThemedDialog.Info("Perda total", "Esta aeronave foi destruída. Acione o seguro ou descarte-a.", DialogKind.Danger);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Executa um serviço pago: confirma, confere saldo, aplica sobre a aeronave e componentes de um contexto novo,
        /// registra a transação, sincroniza as colunas antigas, salva e recarrega a frota.
        /// Suporta parada em tempo de jogo e serviço expresso (OFICINA-TEMPO-JOGO).
        /// </summary>
        private async Task<bool> RunPaidServiceAsync(string title, string message, double cost, string transactionDescription,
            Action<PilotAircraft, List<AircraftComponent>> apply, string category = "Manutenção", DialogKind kind = DialogKind.Info, string? successMessage = null,
            Func<AppDbContext, Task>? applyInContext = null, Func<int>? getFlaggedCount = null, double downtimeHours = 0.0, bool? express = null)
        {
            if (SelectedAircraft == null) return false;
            var aircraftId = SelectedAircraft.Aircraft.Id;

            var diffEcon = DifficultyEconomy.For(_pilotDifficulty);
            cost = diffEcon.ApplyCost(cost);
            var adjustmentText = DifficultyEconomy.CostAdjustmentText(_pilotDifficulty);
            if (adjustmentText != null)
            {
                message = $"{message}\n\n{adjustmentText}";
            }

            bool isExpress = false;
            double effectiveCost = cost;
            double effectiveDowntimeHours = downtimeHours;

            if (downtimeHours > 0.0)
            {
                var normal = WorkshopDowntime.Apply(downtimeHours, express: false);
                var expressCalc = WorkshopDowntime.Apply(downtimeHours, express: true);
                double normalCost = cost;
                double expressCost = Math.Round(cost * WorkshopDowntime.ExpressCostMultiplier, 2);

                if (express.HasValue)
                {
                    isExpress = express.Value;
                    if (isExpress)
                    {
                        effectiveCost = expressCost;
                        effectiveDowntimeHours = expressCalc.gameHours;
                    }
                    else
                    {
                        effectiveCost = normalCost;
                        effectiveDowntimeHours = normal.gameHours;
                    }
                }
                else
                {
                    string serviceMsg = $"{message}\n\nEscolha o atendimento na oficina:\n• Normal: {WorkshopDowntime.FormatHours(normal.gameHours)} de carreira\n• Expresso (+50% no preço): {WorkshopDowntime.FormatHours(expressCalc.gameHours)} de carreira\n\nO avião sai pronto na hora. O tempo passa no jogo: contratos do quadro perdem validade e o prazo do seguro corre.";
                    var choice = ThemedDialog.ConfirmService(
                        title,
                        serviceMsg,
                        normalCost,
                        normal.gameHours,
                        expressCost,
                        expressCalc.gameHours,
                        kind);

                    if (choice == ServiceOption.Cancel) return false;

                    if (choice == ServiceOption.Express)
                    {
                        isExpress = true;
                        effectiveCost = expressCost;
                        effectiveDowntimeHours = expressCalc.gameHours;
                    }
                    else
                    {
                        effectiveCost = normalCost;
                        effectiveDowntimeHours = normal.gameHours;
                    }
                }
            }
            else
            {
                if (!ThemedDialog.Confirm(title, $"{message}\n\nCusto: {cost:C2}", "Autorizar", kind)) return false;
            }

            await using var context = await _contextFactory.CreateDbContextAsync();
            var pilot = await context.Pilots.FindAsync(_pilotId);
            var aircraft = await context.PilotAircrafts
                .Include(a => a.AircraftType)
                .Include(a => a.Components)
                .Include(a => a.Parts)
                .FirstOrDefaultAsync(a => a.Id == aircraftId);
            if (pilot == null || aircraft == null) return false;

            if (pilot.Balance < effectiveCost)
            {
                ThemedDialog.Info("Saldo insuficiente", $"Este serviço custa {effectiveCost:C2} e o saldo atual é {pilot.Balance:C2}.", DialogKind.Danger);
                return false;
            }

            pilot.Balance -= effectiveCost;
            aircraft.Pilot = pilot;

            int expiredContracts = 0;
            if (effectiveDowntimeHours > 0.0)
            {
                pilot.CareerClockUtc = CareerClock.Advance(pilot.CareerClockUtc, effectiveDowntimeHours);
                _careerClock = pilot.CareerClockUtc;
                CareerDateText = $"Dia da carreira: {_careerClock:dd/MM/yyyy}";
                expiredContracts = await MissionBoardAging.AdvanceAsync(context, effectiveDowntimeHours, DateTime.Now);
            }

            apply(aircraft, aircraft.Components);
            if (applyInContext != null) await applyInContext(context);
            LegacyConditionBridge.WriteToLegacy(aircraft, aircraft.Components);

            if (effectiveCost > 0)
            {
                context.FinancialTransactions.Add(new FinancialTransaction
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilot.Id,
                    Date = DateTime.Now,
                    Category = category,
                    Description = isExpress ? $"{transactionDescription} (EXPRESSO): {aircraft.Prefix}" : $"{transactionDescription}: {aircraft.Prefix}",
                    Amount = effectiveCost,
                    Type = TransactionType.Expense
                });
            }

            await context.SaveChangesAsync();
            await LoadFleetAsync(aircraftId);
            if (effectiveDowntimeHours > 0.0)
            {
                await RefreshMainAfterWorkshopAsync();
            }
            else
            {
                await RefreshMainBalanceAsync();
            }

            if (successMessage != null)
            {
                if (getFlaggedCount != null)
                {
                    int n = getFlaggedCount();
                    if (n > 0)
                    {
                        successMessage = $"{successMessage.TrimEnd('.')} — {n} peça(s) com atenção.";
                    }
                }
                if (effectiveDowntimeHours > 0.0)
                {
                    successMessage = $"{successMessage}\n\n🕒 " + WorkshopDowntime.CompletionSummary(effectiveDowntimeHours, pilot.CareerClockUtc, expiredContracts);
                }
                AppToast.Show(title, successMessage);
            }
            return true;
        }

        private static async Task RefreshMainBalanceAsync()
        {
            try
            {
                if (System.Windows.Application.Current?.MainWindow?.DataContext is MainViewModel main)
                    await main.RefreshPilotBalanceAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Hangar] Falha ao atualizar saldo: {ex.Message}");
            }
        }

        private static async Task RefreshMainAfterWorkshopAsync()
        {
            try
            {
                if (System.Windows.Application.Current?.MainWindow?.DataContext is MainViewModel main)
                    await main.RefreshAfterWorkshopAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Hangar] Falha ao atualizar pós-oficina: {ex.Message}");
            }
        }

        private double Hours(PilotAircraft a) => a.CurrentAirframeHours;
        private AircraftComponent? Find(List<AircraftComponent> list, ComponentKind kind) => list.FirstOrDefault(c => c.Kind == kind);

        private void RepairKind(PilotAircraft aircraft, List<AircraftComponent> components, ComponentKind kind, DateTime? careerNow = null)
        {
            var c = Find(components, kind);
            if (c != null) ComponentMaintenance.Repair(c, Hours(aircraft), _random, _catalog.Visibility);

            var mapping = PartComponentMapping.CreateDefault();
            var now = careerNow ?? aircraft.Pilot?.CareerClockUtc ?? _careerClock;
            foreach (var part in aircraft.Parts)
            {
                var def = _partCatalog.Get(part.PartId);
                if (def == null) continue;
                if (mapping.ResolveComponentKind(def.Group) == kind)
                {
                    part.Health = 100.0;
                    part.HoursSinceReplacement = 0.0;
                    part.CyclesSinceReplacement = 0;
                    part.LastReplacedAirframeHours = Hours(aircraft);
                    part.LastReplacedAtUtc = now;
                    part.IsBroken = false;
                    part.BrokenAtUtc = null;
                }
            }
        }

        private double ResolveDowntimeForKind(ComponentKind kind)
        {
            if (kind == ComponentKind.Engine) return 24.0;
            var mapping = PartComponentMapping.CreateDefault();
            double maxDowntime = 0.0;
            if (SelectedAircraft != null)
            {
                foreach (var part in SelectedAircraft.Aircraft.Parts)
                {
                    var def = _partCatalog.Get(part.PartId);
                    if (def != null && mapping.ResolveComponentKind(def.Group) == kind && def.DowntimeHours != null && def.DowntimeHours.Count > 0)
                    {
                        maxDowntime = Math.Max(maxDowntime, def.DowntimeHours.Max());
                    }
                }
            }
            return maxDowntime > 0.0 ? maxDowntime : CareerClock.DefaultRepairDowntimeHours;
        }

        /// <summary>Efeitos regulatórios de reparar certos componentes (contadores das inspeções e TBO).</summary>
        private void ApplyRegulatoryReset(PilotAircraft aircraft, ComponentKind kind)
        {
            var engineClass = _catalog.ResolveEngineClass(aircraft.AircraftType);
            switch (kind)
            {
                case ComponentKind.Engine:
                    aircraft.EngineTboRemainingHours = _catalog.Get(ComponentKind.Engine).LifeHoursFor(engineClass);
                    break;
                case ComponentKind.Ignition:
                    aircraft.HoursUntilNext500hInspection = MaintenancePricing.IgnitionRevisionIntervalHours;
                    break;
            }
            ClearInterdictionIfResolved(aircraft);
        }

        /// <summary>
        /// Notas do orçamento das inspeções de ocorrência: teto da anual no mesmo serviço e,
        /// com várias pendentes, a dica de que a anual cobre todas e ainda zera o contador.
        /// </summary>
        private static void AddInspectionPricingNotes(List<string> listItems, DefectRepairQuote quote)
        {
            if (quote.InspectionsCapped)
            {
                listItems.Add($"• Teto: {quote.InspectionsCount} inspeções no mesmo serviço custam no máximo o preço da anual ({quote.AnnualInspectionCost:C0})");
            }
            if (MaintenancePricing.ShouldSuggestAnnual(quote.InspectionsCount))
            {
                listItems.Add($"\nDica: a inspeção anual ({quote.AnnualInspectionCost:C0}) cobre todas as inspeções pendentes e ainda zera o contador de 25 h.");
            }
        }

        private static void ClearInterdictionIfResolved(PilotAircraft aircraft)
        {
            if (aircraft.IsInterdicted && aircraft.HoursUntilNext100hInspection > 0)
            {
                aircraft.IsInterdicted = false;
                aircraft.InterdictionReason = string.Empty;
            }
        }

        // ------------------------------------------------------------------ Componentes

        public void SetHoveredInspection(HangarInspectionKind kind) => SelectedAircraft?.SetHoveredInspection(kind);

        [RelayCommand]
        private async Task ReplacePart(PartRowViewModel? row)
        {
            if (row == null || !CanOperate() || SelectedAircraft == null) return;

            var part = row.Part;
            var plan = PartReplacementPlanner.Plan(new[] { part }, _partCatalog, ResolveClassKey(SelectedAircraft.Aircraft), _careerClock, bands: _catalog.PartBands);
            if (plan.Items.Count == 0) return;

            var item = plan.Items[0];
            string name = row.DisplayName;
            double cost = plan.TotalCost;

            var replacedIds = new HashSet<Guid> { part.Id };
            var resolvedDefects = DefectPartLink.ResolvedBy(SelectedAircraft.OpenDefects, SelectedAircraft.Aircraft.Parts, replacedIds);

            string message = $"Trocar {name} em {SelectedAircraft.Prefix}:\n• {item.Reason} ({cost:C0})";
            if (resolvedDefects.Count > 0)
            {
                message += "\n" + string.Join("\n", resolvedDefects.Select(d => $"• Pane \"{d.Title}\": resolvida com a troca"));
            }

            await RunPaidServiceAsync(
                "Trocar peça",
                message,
                cost,
                $"TROCA DE PEÇA: {name}",
                (aircraft, components) =>
                {
                    var p = aircraft.Parts.FirstOrDefault(x => x.Id == part.Id);
                    if (p != null)
                    {
                        var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                        PartReplacementPlanner.ApplyToParts(new[] { p }, Hours(aircraft), now);
                        PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                    }
                },
                kind: DialogKind.Info,
                successMessage: $"{name}: substituída por uma nova.",
                applyInContext: resolvedDefects.Count > 0 ? async context =>
                {
                    var rIds = resolvedDefects.Select(d => d.Id).ToHashSet();
                    var rows = await context.AircraftDefects.Where(d => rIds.Contains(d.Id)).ToListAsync();
                    foreach (var d in rows)
                    {
                        d.IsResolved = true;
                        d.ResolvedAtUtc = DateTime.UtcNow;
                    }
                } : null,
                downtimeHours: plan.DowntimeHours);
        }

        [RelayCommand]
        private void SelectZone(HangarZoneViewModel? zone)
        {
            if (zone == null) return;
            if (string.Equals(SelectedZoneId, zone.Id, StringComparison.OrdinalIgnoreCase))
            {
                SelectedZoneId = null;
            }
            else
            {
                zone.IsGoodExpanded = false;
                SelectedZoneId = zone.Id;
                SelectedAircraft?.SetHoveredInspection(HangarInspectionKind.None);
            }
            SyncSelectedZoneState();
        }

        [RelayCommand]
        private void CloseZone()
        {
            if (SelectedZoneId == null) return;
            SelectedZoneId = null;
            SyncSelectedZoneState();
        }

        [RelayCommand]
        private async Task RepairZone(HangarZoneViewModel? zone)
        {
            if (zone == null || !CanOperate() || !zone.CanRepair || SelectedAircraft == null) return;
            await ReplacePlanAsync($"Serviço — {zone.Name}", zone.Name, zone.RepairPlan);
        }

        [RelayCommand]
        private async Task RunInspection(HangarInspectionKind kind)
        {
            switch (kind)
            {
                case HangarInspectionKind.Walkaround:
                    await Walkaround();
                    break;
                case HangarInspectionKind.OilChange:
                    await Perform50hInspection();
                    break;
                case HangarInspectionKind.Annual:
                    await Perform100hInspection();
                    break;
            }
        }

        [RelayCommand]
        private async Task RunAction(HangarActionRowViewModel? row)
        {
            if (row == null || SelectedAircraft == null) return;

            switch (row.Item.Kind)
            {
                case HangarActionKind.RepairDefect:
                    var defect = SelectedAircraft.OpenDefects.FirstOrDefault(d => d.Id == row.Item.TargetId);
                    if (defect != null)
                        await RepairDefectsAsync(new List<AircraftDefect> { defect });
                    break;
                case HangarActionKind.ReplacePart:
                    var partRow = SelectedAircraft.Components
                        .SelectMany(c => c.Parts)
                        .FirstOrDefault(p => p.Part.Id == row.Item.TargetId);
                    if (partRow != null)
                        await ReplacePart(partRow);
                    break;
                case HangarActionKind.RepairComponent:
                    var compRow = SelectedAircraft.Components
                        .FirstOrDefault(c => c.Kind == row.Item.Component);
                    if (compRow != null)
                        await RepairComponent(compRow);
                    break;
                case HangarActionKind.Walkaround:
                    await Walkaround();
                    break;
                case HangarActionKind.OilChange:
                    await Perform50hInspection();
                    break;
                case HangarActionKind.AnnualInspection:
                    await Perform100hInspection();
                    break;
                case HangarActionKind.IgnitionRevision:
                    await Perform500hInspection();
                    break;
                case HangarActionKind.Overhaul:
                    await PerformOverhaul();
                    break;
                case HangarActionKind.RenewInsurance:
                    await BuyInsurance();
                    break;
            }
        }

        [RelayCommand]
        private async Task RepairComponent(ComponentRowViewModel? row)
        {
            if (row == null || !CanOperate() || !row.CanRepair || SelectedAircraft == null) return;
            var kind = row.Kind;
            string extra = kind == ComponentKind.Engine
                ? "\nO motor volta a 0 h desde o overhaul e o TBO é restaurado."
                : string.Empty;

            if (PartComponentBridge.HasParts(SelectedAircraft.Aircraft))
            {
                await ReplacePlanAsync(row.ServiceName, row.Name, row.ReplacementPlan);
            }
            else
            {
                await RunPaidServiceAsync(
                    row.ServiceName,
                    $"{row.ServiceName} em {SelectedAircraft.Prefix}: {row.Name.ToLowerInvariant()} (estado atual: {row.RangeText.ToLowerInvariant()}) volta a ficar como novo.{extra}",
                    row.RepairCost,
                    row.ServiceName.ToUpperInvariant(),
                    (aircraft, components) =>
                    {
                        RepairKind(aircraft, components, kind);
                        PartInspectionFlags.ClearForKinds(aircraft.Parts, _partCatalog, new HashSet<ComponentKind> { kind });
                        ApplyRegulatoryReset(aircraft, kind);
                    },
                    kind: kind == ComponentKind.Engine ? DialogKind.Warning : DialogKind.Info,
                    successMessage: $"{row.Name}: serviço concluído, como novo.",
                    downtimeHours: ResolveDowntimeForKind(kind));
            }
        }

        private async Task ReplacePlanAsync(string title, string subjectName, PartReplacementPlan? plan)
        {
            if (!CanOperate() || SelectedAircraft == null || plan == null || plan.Items.Count == 0) return;

            var partIds = plan.Items.Select(i => i.Part.Id).ToHashSet();
            var resolvedDefects = DefectPartLink.ResolvedBy(SelectedAircraft.OpenDefects, SelectedAircraft.Aircraft.Parts, partIds);

            int engineCount = SelectedAircraft.Aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
            string list = string.Join("\n", plan.Items.Select(i =>
            {
                string name = PartHangarView.DisplayName(i.Part, i.Def, engineCount);
                return $"• {name}: {i.Reason} ({i.PartPrice + i.LaborCost:C0})";
            }));

            if (resolvedDefects.Count > 0)
            {
                list += "\n" + string.Join("\n", resolvedDefects.Select(d => $"• Pane \"{d.Title}\": resolvida com a troca"));
            }

            await RunPaidServiceAsync(
                title,
                $"{title} em {SelectedAircraft.Prefix}:\n{list}",
                plan.TotalCost,
                title.ToUpperInvariant(),
                (aircraft, components) =>
                {
                    var partsToApply = aircraft.Parts.Where(p => partIds.Contains(p.Id)).ToList();
                    var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                    PartReplacementPlanner.ApplyToParts(partsToApply, Hours(aircraft), now);
                    PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                },
                kind: DialogKind.Info,
                successMessage: $"{subjectName}: {plan.Items.Count} peça(s) substituída(s) por nova(s).",
                applyInContext: resolvedDefects.Count > 0 ? async context =>
                {
                    var rIds = resolvedDefects.Select(d => d.Id).ToHashSet();
                    var rows = await context.AircraftDefects.Where(d => rIds.Contains(d.Id)).ToListAsync();
                    foreach (var d in rows)
                    {
                        d.IsResolved = true;
                        d.ResolvedAtUtc = DateTime.UtcNow;
                    }
                } : null,
                downtimeHours: plan.DowntimeHours);
        }

        // ------------------------------------------------------------------ Panes persistentes

        [RelayCommand]
        private async Task RepairDefect(AircraftDefect? defect)
        {
            if (defect == null) return;
            await RepairDefectsAsync(new List<AircraftDefect> { defect });
        }

        /// <summary>
        /// Repara panes persistentes: troca/conserto do item. A barra do componente não muda (o desgaste continua),
        /// a pane sai do simulador na próxima leitura do vigia (PersistentFailureService) e o NO-GO é liberado.
        /// </summary>
        private async Task RepairDefectsAsync(List<AircraftDefect> defects)
        {
            if (!CanOperate() || SelectedAircraft == null || defects.Count == 0) return;
            var ids = defects.Select(d => d.Id).ToHashSet();

            var quote = DefectPartLink.Quote(defects, SelectedAircraft.Aircraft.Parts, SelectedAircraft.PurchasePrice);
            var plan = PartReplacementPlanner.Plan(quote.PartsToReplace, _partCatalog, ResolveClassKey(SelectedAircraft.Aircraft), _careerClock, bands: _catalog.PartBands);
            double total = Math.Round(plan.TotalCost + quote.DefectsCost, 2);
            double downtimeHours = Math.Max(plan.DowntimeHours, CareerClock.DefaultRepairDowntimeHours);

            int engineCount = SelectedAircraft.Aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
            var listItems = new List<string>();

            foreach (var d in quote.DefectsCharged)
            {
                listItems.Add($"• {d.Title}: {quote.LineCost(d):C0}");
            }
            AddInspectionPricingNotes(listItems, quote);

            foreach (var d in quote.DefectsIncluded)
            {
                var linked = DefectPartLink.LinkedBrokenParts(d, SelectedAircraft.Aircraft.Parts);
                string partNames = string.Join(", ", linked.Select(p =>
                {
                    var def = _partCatalog.Get(p.PartId);
                    return def != null ? PartHangarView.DisplayName(p, def, engineCount) : p.PartId;
                }));
                listItems.Add($"• {d.Title}: incluída na troca de {partNames}");
            }

            foreach (var item in plan.Items)
            {
                string name = PartHangarView.DisplayName(item.Part, item.Def, engineCount);
                listItems.Add($"• {name}: {item.Reason} ({item.PartPrice + item.LaborCost:C0})");
            }

            string list = string.Join("\n", listItems);
            bool allInspection = DefectText.AllInspectionOnly(defects, SelectedAircraft.Aircraft.Parts);
            string dialogTitle = allInspection
                ? (defects.Count == 1 ? "Fazer inspeção" : "Fazer inspeções")
                : (defects.Count == 1 ? "Reparar pane" : "Reparar panes");
            string txDescription = allInspection
                ? (defects.Count == 1 ? $"INSPEÇÃO: {defects[0].Title}" : $"INSPEÇÃO: {defects.Count} itens")
                : (defects.Count == 1 ? $"REPARO DE PANE: {defects[0].Title}" : $"REPARO DE {defects.Count} PANES");
            string successMessage = allInspection
                ? (defects.Count == 1 ? "Inspeção concluída." : "Inspeções concluídas.")
                : (defects.Count == 1 ? $"{defects[0].Title}: reparada." : "Panes reparadas.");

            int flagged = 0;
            await RunPaidServiceAsync(
                dialogTitle,
                $"Oficina em {SelectedAircraft.Prefix}:\n{list}",
                total,
                txDescription,
                (aircraft, components) =>
                {
                    if (plan.Items.Count > 0)
                    {
                        var planPartIds = plan.Items.Select(i => i.Part.Id).ToHashSet();
                        var partsToApply = aircraft.Parts.Where(p => planPartIds.Contains(p.Id)).ToList();
                        var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                        PartReplacementPlanner.ApplyToParts(partsToApply, Hours(aircraft), now);
                        PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                    }
                    flagged = RevealInspectedParts(aircraft, defects);
                },
                kind: DialogKind.Warning,
                successMessage: successMessage,
                getFlaggedCount: () => flagged,
                applyInContext: async context =>
                {
                    var rows = await context.AircraftDefects.Where(d => ids.Contains(d.Id)).ToListAsync();
                    foreach (var d in rows)
                    {
                        d.IsResolved = true;
                        d.ResolvedAtUtc = DateTime.UtcNow;
                    }
                },
                downtimeHours: downtimeHours);
        }

        /// <summary>
        /// A inspeção paga examina as peças ligadas à ocorrência: atualiza as barras (sem %) e os avisos delas.
        /// Devolve quantas peças ficaram com aviso.
        /// </summary>
        private int RevealInspectedParts(PilotAircraft aircraft, IEnumerable<AircraftDefect> defects)
        {
            var codes = defects.Where(d => DefectCatalog.IsInspection(d.Code)).Select(d => d.Code);
            string layout = _hangarBlueprints.Resolve(aircraft.AircraftType?.Model, _catalog.ResolveEngineClass(aircraft.AircraftType)).EngineLayout;
            var partIds = InspectionReveal.PartIdsFor(_wearRules, codes, _catalog.Impact, layout);
            if (partIds.Count == 0) return 0;

            PartKnowledge.Reveal(aircraft.Parts, def => partIds.Contains(def.Id), _partCatalog, Hours(aircraft));
            return PartInspectionFlags.ApplyInspection(
                aircraft.Parts,
                _partCatalog,
                def => partIds.Contains(def.Id),
                PartFlagSource.Inspection,
                Hours(aircraft),
                aircraft.Pilot?.CareerClockUtc ?? _careerClock,
                _catalog.PartBands);
        }

        private static (string DialogTitle, string TxDescription, string SuccessMessage, DialogKind Kind) BuildServiceAllMeta(
            IReadOnlyList<AircraftDefect> defects,
            IReadOnlyList<AircraftPart> installedParts,
            bool hasExtraParts,
            bool isPartsDriven,
            int replacedPartsCount)
        {
            bool hasDefects = defects.Count > 0;
            bool allInspection = hasDefects && DefectText.AllInspectionOnly(defects, installedParts);
            string dialogTitle = DefectText.ServiceAllLabel(defects, installedParts, hasExtraParts, isPartsDriven);
            DialogKind kind = hasDefects ? DialogKind.Warning : DialogKind.Info;

            if (hasDefects && !hasExtraParts)
            {
                if (allInspection)
                {
                    string tx = defects.Count == 1 ? $"INSPEÇÃO: {defects[0].Title}" : $"INSPEÇÃO: {defects.Count} itens";
                    string ok = defects.Count == 1 ? "Inspeção concluída." : "Inspeções concluídas.";
                    return (dialogTitle, tx, ok, kind);
                }

                bool anyInspection = defects.Any(d => DefectText.IsInspectionOnly(d, installedParts));
                if (anyInspection)
                {
                    return (dialogTitle, $"REPARO E INSPEÇÃO: {defects.Count} itens", "Panes reparadas e inspeções concluídas.", kind);
                }

                string txFault = defects.Count == 1 ? $"REPARO DE PANE: {defects[0].Title}" : $"REPARO DE {defects.Count} PANES";
                string okFault = defects.Count == 1 ? $"{defects[0].Title}: reparada." : "Panes reparadas.";
                return (dialogTitle, txFault, okFault, kind);
            }

            if (hasDefects && hasExtraParts)
            {
                string ok;
                if (isPartsDriven && replacedPartsCount > 0)
                {
                    ok = allInspection
                        ? $"{replacedPartsCount} peça(s) substituída(s) e inspeções concluídas."
                        : $"{replacedPartsCount} peça(s) substituída(s) e panes resolvidas.";
                }
                else
                {
                    ok = allInspection
                        ? "Componentes restaurados e inspeções concluídas."
                        : "Componentes restaurados e panes resolvidas.";
                }
                return (dialogTitle, "REPARO COMPLETO", ok, kind);
            }

            if (isPartsDriven)
            {
                return (dialogTitle, "TROCA DE PEÇAS", $"{replacedPartsCount} peça(s) substituída(s) por nova(s).", kind);
            }
            return (dialogTitle, "REPARO DE COMPONENTES", "Todos os componentes foram restaurados.", kind);
        }

        [RelayCommand]
        private async Task RepairAll()
        {
            if (!CanOperate() || SelectedAircraft == null || !SelectedAircraft.HasRepairs) return;

            if (PartComponentBridge.HasParts(SelectedAircraft.Aircraft))
            {
                var rows = SelectedAircraft.Components
                    .Where(r => r.CanRepair && r.ReplacementPlan != null && r.ReplacementPlan.Items.Count > 0)
                    .ToList();
                var componentParts = rows.SelectMany(r => r.ReplacementPlan!.Items.Select(i => i.Part)).ToList();

                var defectsToResolve = SelectedAircraft.OpenDefects.Where(d => !d.IsResolved).ToList();
                var quote = DefectPartLink.Quote(defectsToResolve, SelectedAircraft.Aircraft.Parts, SelectedAircraft.PurchasePrice);

                var allPartsToReplace = new List<AircraftPart>();
                var seenIds = new HashSet<Guid>();
                foreach (var p in componentParts.Concat(quote.PartsToReplace))
                {
                    if (seenIds.Add(p.Id)) allPartsToReplace.Add(p);
                }

                var plan = PartReplacementPlanner.Plan(allPartsToReplace, _partCatalog, ResolveClassKey(SelectedAircraft.Aircraft), _careerClock, bands: _catalog.PartBands);
                if (plan.Items.Count == 0 && defectsToResolve.Count == 0) return;

                double totalCost = Math.Round(plan.TotalCost + quote.DefectsCost, 2);
                double downtimeHours = Math.Max(plan.DowntimeHours, defectsToResolve.Count > 0 ? CareerClock.DefaultRepairDowntimeHours : 0.0);

                var linkedPartIds = quote.PartsToReplace.Select(p => p.Id).ToHashSet();
                bool hasExtraParts = componentParts.Any(p => !linkedPartIds.Contains(p.Id));
                var meta = BuildServiceAllMeta(defectsToResolve, SelectedAircraft.Aircraft.Parts, hasExtraParts, isPartsDriven: true, plan.Items.Count);

                int engineCount = SelectedAircraft.Aircraft.Parts.Select(p => p.EngineIndex).DefaultIfEmpty(0).Max();
                var listItems = new List<string>();

                foreach (var item in plan.Items)
                {
                    string name = PartHangarView.DisplayName(item.Part, item.Def, engineCount);
                    listItems.Add($"• {name}: {item.Reason} ({item.PartPrice + item.LaborCost:C0})");
                }

                foreach (var d in quote.DefectsIncluded)
                {
                    listItems.Add($"• Pane \"{d.Title}\": resolvida com a troca");
                }

                foreach (var d in quote.DefectsCharged)
                {
                    listItems.Add($"• {d.Title}: {quote.LineCost(d):C0}");
                }
                AddInspectionPricingNotes(listItems, quote);

                string list = string.Join("\n", listItems);
                var defectIdsToResolve = defectsToResolve.Select(d => d.Id).ToHashSet();
                int flagged = 0;

                await RunPaidServiceAsync(
                    meta.DialogTitle,
                    $"Serviços em {SelectedAircraft.Prefix}:\n{list}",
                    totalCost,
                    meta.TxDescription,
                    (aircraft, components) =>
                    {
                        if (plan.Items.Count > 0)
                        {
                            var partIds = plan.Items.Select(i => i.Part.Id).ToHashSet();
                            var partsToApply = aircraft.Parts.Where(p => partIds.Contains(p.Id)).ToList();
                            var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                            PartReplacementPlanner.ApplyToParts(partsToApply, Hours(aircraft), now);
                            PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                        }
                        if (defectsToResolve.Count > 0)
                        {
                            flagged = RevealInspectedParts(aircraft, defectsToResolve);
                        }
                    },
                    kind: meta.Kind,
                    getFlaggedCount: () => flagged,
                    successMessage: meta.SuccessMessage,
                    applyInContext: defectIdsToResolve.Count > 0 ? async context =>
                    {
                        var rowsDb = await context.AircraftDefects.Where(d => defectIdsToResolve.Contains(d.Id)).ToListAsync();
                        foreach (var d in rowsDb)
                        {
                            d.IsResolved = true;
                            d.ResolvedAtUtc = DateTime.UtcNow;
                        }
                    } : null,
                    downtimeHours: downtimeHours);
            }
            else
            {
                var rows = SelectedAircraft.Components.Where(r => r.CanRepair).ToList();
                var defectsToResolve = SelectedAircraft.OpenDefects.Where(d => !d.IsResolved).ToList();
                if (rows.Count == 0 && defectsToResolve.Count == 0) return;

                var defectQuote = DefectPartLink.Quote(defectsToResolve, Array.Empty<AircraftPart>(), SelectedAircraft.PurchasePrice);
                double totalCost = Math.Round(rows.Sum(r => r.RepairCost) + defectQuote.DefectsCost, 2);
                var listItems = new List<string>();
                foreach (var r in rows)
                {
                    listItems.Add($"• {r.Name}: {r.RangeText} ({r.RepairCost:C0})");
                }
                foreach (var d in defectsToResolve)
                {
                    listItems.Add($"• {d.Title}: {defectQuote.LineCost(d):C0}");
                }
                AddInspectionPricingNotes(listItems, defectQuote);

                string list = string.Join("\n", listItems);
                var defectIdsToResolve = defectsToResolve.Select(d => d.Id).ToHashSet();
                var meta = BuildServiceAllMeta(defectsToResolve, SelectedAircraft.Aircraft.Parts, hasExtraParts: rows.Count > 0, isPartsDriven: false, replacedPartsCount: 0);

                double componentDowntime = rows.Count > 0 ? rows.Select(r => ResolveDowntimeForKind(r.Kind)).Max() : 0.0;
                double defectDowntime = defectsToResolve.Count > 0 ? CareerClock.DefaultRepairDowntimeHours : 0.0;
                double downtimeHours = Math.Max(componentDowntime, defectDowntime);
                int flagged = 0;

                await RunPaidServiceAsync(
                    meta.DialogTitle,
                    $"Serviços em {SelectedAircraft.Prefix}:\n{list}",
                    totalCost,
                    meta.TxDescription,
                    (aircraft, components) =>
                    {
                        if (rows.Count > 0)
                        {
                            var kinds = new HashSet<ComponentKind>();
                            foreach (var r in rows)
                            {
                                RepairKind(aircraft, components, r.Kind);
                                ApplyRegulatoryReset(aircraft, r.Kind);
                                kinds.Add(r.Kind);
                            }
                            PartInspectionFlags.ClearForKinds(aircraft.Parts, _partCatalog, kinds);
                        }
                        if (defectsToResolve.Count > 0)
                        {
                            flagged = RevealInspectedParts(aircraft, defectsToResolve);
                        }
                    },
                    kind: meta.Kind,
                    getFlaggedCount: () => flagged,
                    successMessage: meta.SuccessMessage,
                    applyInContext: defectIdsToResolve.Count > 0 ? async context =>
                    {
                        var rowsDb = await context.AircraftDefects.Where(d => defectIdsToResolve.Contains(d.Id)).ToListAsync();
                        foreach (var d in rowsDb)
                        {
                            d.IsResolved = true;
                            d.ResolvedAtUtc = DateTime.UtcNow;
                        }
                    } : null,
                    downtimeHours: downtimeHours);
            }
        }

        [RelayCommand]
        private async Task Walkaround()
        {
            if (!CanOperate() || SelectedAircraft == null) return;
            var aircraftId = SelectedAircraft.Aircraft.Id;

            await using var context = await _contextFactory.CreateDbContextAsync();
            var aircraft = await context.PilotAircrafts
                .Include(a => a.Pilot)
                .Include(a => a.Components)
                .Include(a => a.Parts)
                .FirstOrDefaultAsync(a => a.Id == aircraftId);
            if (aircraft == null) return;

            int narrowed = ComponentMaintenance.Walkaround(aircraft.Components, _catalog, aircraft.CurrentAirframeHours, _random);
            PartKnowledge.Reveal(aircraft.Parts, def => def.VisibleOnWalkaround, _partCatalog, aircraft.CurrentAirframeHours);
            int flagged = PartInspectionFlags.ApplyInspection(
                aircraft.Parts,
                _partCatalog,
                def => def.VisibleOnWalkaround,
                PartFlagSource.Walkaround,
                aircraft.CurrentAirframeHours,
                aircraft.Pilot?.CareerClockUtc ?? _careerClock,
                _catalog.PartBands);

            await context.SaveChangesAsync();
            await LoadFleetAsync(aircraftId);

            string msg = narrowed > 0
                ? $"Inspeção visual concluída: {narrowed} componente(s) estimados com mais precisão (pneus, freios, trem, óleo e célula). Motor e sistemas só são avaliados nas inspeções de oficina."
                : "Nada novo a observar: os componentes visíveis por fora já estão com estimativa recente.";

            if (flagged > 0)
            {
                msg = $"{msg.TrimEnd('.')} — {flagged} peça(s) com atenção.";
            }

            AppToast.Show("Walkaround", msg);
        }

        // ------------------------------------------------------------------ Inspeções e TBO

        [RelayCommand]
        private async Task Perform50hInspection()
        {
            if (!CanOperate() || SelectedAircraft == null) return;
            int flagged = 0;
            await RunPaidServiceAsync(
                "Troca de óleo (12 h)",
                "Troca de óleo e filtro, inspeção de limalhas e verificação do motor. O óleo volta a ficar como novo e o motor tem a saúde medida com exatidão.",
                SelectedAircraft.Cost50hInspection,
                "TROCA DE ÓLEO",
                (aircraft, components) =>
                {
                    if (PartComponentBridge.HasParts(aircraft))
                    {
                        // Só óleo e filtro; bomba e radiador são reparo à parte (B-42).
                        var oilParts = OilChangeParts.Select(aircraft.Parts);

                        var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                        PartReplacementPlanner.ApplyToParts(oilParts, Hours(aircraft), now);
                        PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                    }
                    else
                    {
                        RepairKind(aircraft, components, ComponentKind.Oil);
                    }

                    ComponentMaintenance.Inspect(components.Where(c => c.Kind is ComponentKind.Engine or ComponentKind.Oil), Hours(aircraft), _random, _catalog.Visibility);
                    aircraft.HoursUntilNext50hInspection = MaintenancePricing.OilChangeIntervalHours;
                    ClearInterdictionIfResolved(aircraft);

                    var mappingInspection = PartComponentMapping.CreateDefault();
                    PartKnowledge.Reveal(
                        aircraft.Parts,
                        def => mappingInspection.ResolveComponentKind(def.Group) is ComponentKind.Engine or ComponentKind.Oil,
                        _partCatalog,
                        Hours(aircraft));
                    flagged = PartInspectionFlags.ApplyInspection(
                        aircraft.Parts,
                        _partCatalog,
                        def => mappingInspection.ResolveComponentKind(def.Group) is ComponentKind.Engine or ComponentKind.Oil,
                        PartFlagSource.Inspection,
                        Hours(aircraft),
                        aircraft.Pilot?.CareerClockUtc ?? _careerClock,
                        _catalog.PartBands);
                },
                successMessage: "Troca de óleo concluída.",
                getFlaggedCount: () => flagged,
                downtimeHours: CareerClock.Inspection50hDowntimeHours);
        }

        [RelayCommand]
        private async Task Perform100hInspection()
        {
            if (!CanOperate() || SelectedAircraft == null) return;
            int flagged = 0;
            // A anual revisa o avião inteiro: cumpre também as inspeções de ocorrência pendentes (inclusive NO-GO).
            // Inspeção ligada a peça quebrada continua aberta: é reparo, orçado à parte.
            var pendingInspections = SelectedAircraft.OpenDefects
                .Where(d => !d.IsResolved && DefectText.IsInspectionOnly(d, SelectedAircraft.Aircraft.Parts))
                .ToList();
            var pendingIds = pendingInspections.Select(d => d.Id).ToHashSet();
            string pendingText = pendingInspections.Count switch
            {
                0 => string.Empty,
                1 => $"\n\nInclui a inspeção pendente: {pendingInspections[0].Title}.",
                _ => $"\n\nInclui as {pendingInspections.Count} inspeções pendentes:\n" + string.Join("\n", pendingInspections.Select(d => $"• {d.Title}"))
            };
            await RunPaidServiceAsync(
                "Inspeção anual (25 h)",
                "Inspeção regulatória completa: todos os componentes têm a saúde medida com exatidão e o contador da inspeção anual (25 h) é zerado. Não troca peças; reparos são orçados à parte." + pendingText,
                SelectedAircraft.Cost100hInspection,
                "INSPEÇÃO ANUAL (25 H)",
                (aircraft, components) =>
                {
                    ComponentMaintenance.Inspect(components, Hours(aircraft), _random, _catalog.Visibility);
                    aircraft.HoursUntilNext100hInspection = MaintenancePricing.AnnualInspectionIntervalHours;
                    ClearInterdictionIfResolved(aircraft);

                    PartKnowledge.Reveal(aircraft.Parts, _ => true, _partCatalog, Hours(aircraft));
                    PartKnowledge.MarkAnnualFindings(aircraft.Parts, _partCatalog, _catalog.PartBands, Hours(aircraft));

                    flagged = PartInspectionFlags.ApplyInspection(
                        aircraft.Parts,
                        _partCatalog,
                        _ => true,
                        PartFlagSource.Inspection,
                        Hours(aircraft),
                        aircraft.Pilot?.CareerClockUtc ?? _careerClock,
                        _catalog.PartBands);
                },
                successMessage: pendingIds.Count > 0
                    ? "Inspeção anual concluída, com as inspeções pendentes. Veja as barras: agora todos os valores são exatos."
                    : "Inspeção anual concluída. Veja as barras: agora todos os valores são exatos.",
                getFlaggedCount: () => flagged,
                applyInContext: pendingIds.Count > 0 ? async context =>
                {
                    var rowsDb = await context.AircraftDefects.Where(d => pendingIds.Contains(d.Id)).ToListAsync();
                    foreach (var d in rowsDb)
                    {
                        d.IsResolved = true;
                        d.ResolvedAtUtc = DateTime.UtcNow;
                    }
                } : null,
                downtimeHours: CareerClock.Inspection100hDowntimeHours);
        }

        [RelayCommand]
        private async Task Perform500hInspection()
        {
            if (!CanOperate() || SelectedAircraft == null || !SelectedAircraft.IsPiston) return;
            int flagged = 0;
            await RunPaidServiceAsync(
                "Revisão de ignição (125 h)",
                "Revisão dos magnetos, platinados e troca de velas. A ignição volta a ficar como nova.",
                SelectedAircraft.Cost500hInspection,
                "REVISÃO DE IGNIÇÃO",
                (aircraft, components) =>
                {
                    var mapping = PartComponentMapping.CreateDefault();
                    if (PartComponentBridge.HasParts(aircraft))
                    {
                        var ignParts = aircraft.Parts.Where(p =>
                        {
                            var def = _partCatalog.Get(p.PartId);
                            return def != null && mapping.ResolveComponentKind(def.Group) == ComponentKind.Ignition;
                        }).ToList();

                        var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                        PartReplacementPlanner.ApplyToParts(ignParts, Hours(aircraft), now);
                        PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                        ApplyRegulatoryReset(aircraft, ComponentKind.Ignition);
                    }
                    else
                    {
                        RepairKind(aircraft, components, ComponentKind.Ignition);
                        ApplyRegulatoryReset(aircraft, ComponentKind.Ignition);
                    }

                    PartKnowledge.Reveal(
                        aircraft.Parts,
                        def => mapping.ResolveComponentKind(def.Group) == ComponentKind.Ignition,
                        _partCatalog,
                        Hours(aircraft));

                    flagged = PartInspectionFlags.ApplyInspection(
                        aircraft.Parts,
                        _partCatalog,
                        def => mapping.ResolveComponentKind(def.Group) == ComponentKind.Ignition,
                        PartFlagSource.Inspection,
                        Hours(aircraft),
                        aircraft.Pilot?.CareerClockUtc ?? _careerClock,
                        _catalog.PartBands);
                },
                successMessage: "Revisão de ignição concluída.",
                getFlaggedCount: () => flagged,
                downtimeHours: CareerClock.Inspection500hDowntimeHours);
        }

        [RelayCommand]
        private async Task PerformOverhaul()
        {
            if (!CanOperate() || SelectedAircraft == null) return;
            await RunPaidServiceAsync(
                "Retífica geral do motor",
                $"Overhaul completo: {(SelectedAircraft.IsPiston ? "motor como novo" : "motor e seção quente como novos")}, óleo trocado e TBO restaurado para {SelectedAircraft.EngineLifeHours:N0} h.",
                SelectedAircraft.CostOverhaul,
                "RETÍFICA GERAL / OVERHAUL TBO",
                (aircraft, components) =>
                {
                    if (PartComponentBridge.HasParts(aircraft))
                    {
                        var mapping = PartComponentMapping.CreateDefault();
                        var overhaulParts = aircraft.Parts.Where(p =>
                        {
                            var def = _partCatalog.Get(p.PartId);
                            if (def == null) return false;
                            var kind = mapping.ResolveComponentKind(def.Group);
                            return kind is ComponentKind.Engine or ComponentKind.HotSection or ComponentKind.Oil;
                        }).ToList();

                        var now = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                        PartReplacementPlanner.ApplyToParts(overhaulParts, Hours(aircraft), now);
                        PartComponentBridge.SyncComponentsFromParts(aircraft, components, aircraft.Parts, _partCatalog);
                        ApplyRegulatoryReset(aircraft, ComponentKind.Engine);
                    }
                    else
                    {
                        RepairKind(aircraft, components, ComponentKind.Engine);
                        RepairKind(aircraft, components, ComponentKind.HotSection);
                        RepairKind(aircraft, components, ComponentKind.Oil);
                        ApplyRegulatoryReset(aircraft, ComponentKind.Engine);
                    }

                    var mappingOverhaul = PartComponentMapping.CreateDefault();
                    PartKnowledge.Reveal(
                        aircraft.Parts,
                        def => mappingOverhaul.ResolveComponentKind(def.Group) is ComponentKind.Engine or ComponentKind.HotSection or ComponentKind.Oil,
                        _partCatalog,
                        Hours(aircraft));

                    PartInspectionFlags.ClearForKinds(aircraft.Parts, _partCatalog, new HashSet<ComponentKind>
                    {
                        ComponentKind.Engine,
                        ComponentKind.HotSection,
                        ComponentKind.Oil
                    });
                },
                kind: DialogKind.Warning,
                successMessage: "Overhaul concluído. Motor retificado.",
                downtimeHours: CareerClock.OverhaulDowntimeHours);
        }

        [RelayCommand]
        private async Task ToggleConfiguration()
        {
            if (!CanOperate() || SelectedAircraft == null) return;
            if (!SelectedAircraft.HasConvertibleCabin)
            {
                ThemedDialog.Info("Cabine não conversível", "Esta aeronave não possui cabine conversível.", DialogKind.Warning);
                return;
            }
            string current = SelectedAircraft.Configuration;
            string next = CabinConversion.GetNextConfiguration(current);
            double cost = SelectedAircraft.CostToggleConfiguration;
            double downtime = SelectedAircraft.DowntimeToggleConfiguration;

            await RunPaidServiceAsync(
                "Conversão de cabine",
                $"Converter {SelectedAircraft.Prefix} de '{current}' para '{next}'.",
                cost,
                $"CONVERSÃO CABINE ({next})",
                (aircraft, _) => aircraft.Configuration = next,
                successMessage: $"Cabine convertida para: {next}.",
                downtimeHours: downtime);
        }

        // ------------------------------------------------------------------ Abastecimento e seguro

        [RelayCommand]
        private async Task Refuel()
        {
            if (!CanOperate() || SelectedAircraft == null || !SelectedAircraft.CanRefuel) return;

            if (_pilotId != Guid.Empty)
            {
                await using var ctx = await _contextFactory.CreateDbContextAsync();
                var activeWithProgress = await ctx.Missions
                    .AsNoTracking()
                    .Where(m => m.PilotId == _pilotId && m.IsAccepted && m.ProgressData != null)
                    .ToListAsync();

                var blockedMission = activeWithProgress.FirstOrDefault(m =>
                {
                    string? gen = Domain.Missions.MissionCatalog.Shared.Get(m.SubId)?.Generator;
                    return Domain.Missions.MultiLegContract.RefuelBreaksContract(gen, m.ContractData, m.ProgressData);
                });

                if (blockedMission != null)
                {
                    bool proceed = ThemedDialog.Confirm(
                        "Contrato sem reabastecimento",
                        $"O contrato \"{blockedMission.Title}\" proíbe reabastecer entre escalas. Abastecer agora invalida o contrato (sem pagamento no fim). Abastecer mesmo assim?",
                        "Abastecer",
                        DialogKind.Warning);
                    if (!proceed) return;
                }
            }

            double target = SelectedAircraft.TargetFuel;
            double gallons = SelectedAircraft.RefuelGallons;
            await RunPaidServiceAsync(
                "Abastecimento",
                $"Abastecer {gallons:F1} gal de {SelectedAircraft.FuelType} a {SelectedAircraft.FuelPricePerGallon:C2}/gal.",
                SelectedAircraft.RefuelCost,
                $"ABASTECIMENTO ({gallons:F1} GAL)",
                (aircraft, _) => aircraft.FuelAmount = target,
                category: "Combustível",
                successMessage: $"Tanques com {target:F1} gal no app. Coloque {target:F1} gal no simulador (menu ou EFB): o briefing confere antes do voo.");
        }

        [RelayCommand]
        private async Task BuyInsurance()
        {
            if (!CanOperate() || SelectedAircraft == null) return;

            string planId = InsurancePolicy.NormalizePlanId(_insuranceRules, SelectedAircraft.SelectedPlanId);

            // Confere no banco, não na tela: a apólice e o histórico de acidentes podem ter mudado desde a última carga da frota.
            var aircraftId = SelectedAircraft.Aircraft.Id;
            int recentLosses;
            await using (var context = await _contextFactory.CreateDbContextAsync())
            {
                var policy = await context.PilotAircrafts.AsNoTracking()
                    .Where(a => a.Id == aircraftId)
                    .Select(a => new { a.PilotId, a.InsuranceExpirationDate, a.InsurancePlanId, a.Pilot!.CareerClockUtc })
                    .FirstOrDefaultAsync();
                if (policy == null) return;

                string? renewalBlock = InsurancePolicy.RenewalBlockReason(
                    policy.InsuranceExpirationDate,
                    InsurancePolicy.NormalizePlanId(_insuranceRules, policy.InsurancePlanId),
                    planId,
                    policy.CareerClockUtc);
                if (renewalBlock != null)
                {
                    ThemedDialog.Info("Seguro já ativo", renewalBlock, DialogKind.Warning);
                    return;
                }

                var pilotFlights = await context.Flights.AsNoTracking()
                    .Where(f => f.PilotId == policy.PilotId)
                    .Select(f => new Flight { Date = f.Date, DurationHours = f.DurationHours, IsTotalLoss = f.IsTotalLoss })
                    .ToListAsync();
                recentLosses = AccidentHistory.RecentLosses(pilotFlights, _insuranceRules.AccidentWindowFlightHours);
            }

            var plan = InsurancePolicy.ResolvePlan(_insuranceRules, planId);
            string classKey = ResolveClassKey(SelectedAircraft.Aircraft);
            double hullValue = SelectedAircraft.HullValue;
            double basePremium = InsurancePolicy.MonthlyPremium(_insuranceRules, planId, classKey, hullValue, recentLosses);
            double payout = InsurancePolicy.Payout(_insuranceRules, planId, hullValue);
            double deductible = InsurancePolicy.Deductible(_insuranceRules, planId, hullValue);
            string surchargeText = AccidentHistory.FormatSurchargeText(_insuranceRules, recentLosses);
            string surchargeLine = !string.IsNullOrEmpty(surchargeText) ? $"\n{surchargeText}" : string.Empty;

            bool switchingActive = SelectedAircraft.IsInsured &&
                !string.Equals(planId, SelectedAircraft.CurrentInsurancePlan.Id, StringComparison.OrdinalIgnoreCase);

            string coverageLine = payout > 0
                ? $"Cobertura (casco): {payout:C2}\nFranquia: {deductible:C2}"
                : "Cobertura: somente RETA (danos a terceiros; sem cobertura do casco).";
            string validityNote = switchingActive
                ? $"\n\nTroca de plano: os {_insuranceRules.TermDays} dias começam hoje no relógio de carreira (sem reembolso do plano anterior)."
                : string.Empty;

            await RunPaidServiceAsync(
                "Seguro aeronáutico",
                $"Plano {plan.Name} — {_insuranceRules.TermDays} dias para {SelectedAircraft.Prefix}.\n{coverageLine}{surchargeLine}{validityNote}",
                basePremium,
                $"SEGURO ({plan.Badge})",
                (aircraft, _) =>
                {
                    var clock = aircraft.Pilot?.CareerClockUtc ?? _careerClock;
                    aircraft.InsuranceExpirationDate = clock.AddDays(_insuranceRules.TermDays);
                    aircraft.InsurancePlanId = planId;
                },
                category: "Seguro",
                successMessage: $"Plano {plan.Name} ativo por {_insuranceRules.TermDays} dias de carreira.");
        }

        [RelayCommand]
        private async Task ClaimInsurance()
        {
            if (SelectedAircraft == null || !SelectedAircraft.IsCrashed || !CanOperate(allowCrashed: true)) return;
            if (!SelectedAircraft.IsInsured)
            {
                ThemedDialog.Info("Sem cobertura", "Esta aeronave não estava segurada no momento do acidente.", DialogKind.Danger);
                return;
            }

            if (SelectedAircraft.InsurancePayout <= 0)
            {
                ThemedDialog.Info("Sem cobertura de casco", "O RETA não cobre o casco. Descarte a aeronave.", DialogKind.Warning);
                return;
            }

            if (FlightCareer.Application.Services.InsuranceService.ClaimDenied(SelectedAircraft.Aircraft, _partCatalog, out string denialReason))
            {
                ThemedDialog.Info("Sinistro negado", $"A seguradora negou o pagamento da perda total:\n\n{denialReason}.", DialogKind.Danger);
                return;
            }

            double payout = SelectedAircraft.InsurancePayout;
            double deductible = SelectedAircraft.InsuranceDeductible;
            var aircraftId = SelectedAircraft.Aircraft.Id;
            string prefix = SelectedAircraft.Prefix;

            if (!ThemedDialog.Confirm("Acionar seguro",
                    $"Franquia: -{deductible:C2}\nCobertura: +{payout:C2}\n\nA aeronave será removida da frota.", "Acionar", DialogKind.Warning)) return;

            await using var context = await _contextFactory.CreateDbContextAsync();
            var pilot = await context.Pilots.FindAsync(_pilotId);
            if (pilot == null) return;
            if (pilot.Balance < deductible)
            {
                ThemedDialog.Info("Saldo insuficiente", $"Você precisa de {deductible:C2} para pagar a franquia.", DialogKind.Danger);
                return;
            }

            pilot.Balance += payout - deductible;
            context.FinancialTransactions.Add(new FinancialTransaction { Id = Guid.NewGuid(), PilotId = pilot.Id, Date = DateTime.Now, Category = "Seguro", Description = $"PAGTO FRANQUIA: {prefix}", Amount = deductible, Type = TransactionType.Expense });
            context.FinancialTransactions.Add(new FinancialTransaction { Id = Guid.NewGuid(), PilotId = pilot.Id, Date = DateTime.Now, Category = "Seguro", Description = $"RECEBIMENTO SEGURO (PERDA TOTAL): {prefix}", Amount = payout, Type = TransactionType.Income });

            var activeListings = await context.MarketListings
                .Where(l => l.PlayerAircraftId == aircraftId && !l.IsSold)
                .ToListAsync();
            if (activeListings.Count > 0) context.MarketListings.RemoveRange(activeListings);

            var aircraft = await context.PilotAircrafts.FindAsync(aircraftId);
            if (aircraft != null) context.PilotAircrafts.Remove(aircraft);
            if (pilot.ActiveAircraftId == aircraftId) pilot.ActiveAircraftId = null;

            await context.SaveChangesAsync();
            SelectedAircraft = null;
            await LoadFleetAsync();
            await RefreshMainBalanceAsync();
            AppToast.Show("Seguro processado", $"{payout - deductible:C2} creditados (cobertura menos franquia).");
        }

        [RelayCommand]
        private async Task ScrapAircraft()
        {
            if (SelectedAircraft == null || !SelectedAircraft.IsCrashed || !CanOperate(allowCrashed: true)) return;
            var aircraftId = SelectedAircraft.Aircraft.Id;
            if (!ThemedDialog.Confirm("Descartar aeronave",
                    $"Remover {SelectedAircraft.Prefix} da frota permanentemente? Você não recebe nada por isso.", "Descartar", DialogKind.Danger)) return;

            await using var context = await _contextFactory.CreateDbContextAsync();
            var activeListings = await context.MarketListings
                .Where(l => l.PlayerAircraftId == aircraftId && !l.IsSold)
                .ToListAsync();
            if (activeListings.Count > 0) context.MarketListings.RemoveRange(activeListings);
            var aircraft = await context.PilotAircrafts.FindAsync(aircraftId);
            if (aircraft != null) context.PilotAircrafts.Remove(aircraft);
            var pilot = await context.Pilots.FindAsync(_pilotId);
            if (pilot != null && pilot.ActiveAircraftId == aircraftId) pilot.ActiveAircraftId = null;
            await context.SaveChangesAsync();

            SelectedAircraft = null;
            await LoadFleetAsync();
        }

        // ------------------------------------------------------------------ Matrícula

        [RelayCommand]
        private async Task ChangeRegistration()
        {
            if (SelectedAircraft == null || !CanOperate()) return;
            var aircraft = SelectedAircraft.Aircraft;

            await using var context = await _contextFactory.CreateDbContextAsync();
            var (country, block) = await AircraftReRegistration.CheckAsync(context, aircraft);
            if (country == null)
            {
                ThemedDialog.Info("Troca de matrícula", block!, DialogKind.Warning);
                return;
            }

            if (!ThemedDialog.Confirm("Trocar matrícula",
                    $"Registrar {aircraft.Prefix} no país onde ela está ({country.Name})? A nova matrícula é sorteada e não dá para escolher nem repetir o sorteio.\n\nTaxa: {AircraftReRegistration.Fee(aircraft):C2}",
                    "Trocar", DialogKind.Info)) return;

            var (success, message) = await AircraftReRegistration.ApplyAsync(context, aircraft.Id, _random);
            if (!success)
            {
                ThemedDialog.Info("Troca de matrícula", message, DialogKind.Warning);
                return;
            }

            await LoadFleetAsync();
            if (System.Windows.Application.Current.MainWindow?.DataContext is MainViewModel mainVM)
            {
                await mainVM.InitializeForPilotAsync(mainVM.PilotName);
            }
            AppToast.Show("Matrícula trocada", message);
        }

        // ------------------------------------------------------------------ Aeronave ativa

        [RelayCommand]
        private async Task SetActive()
        {
            if (SelectedAircraft == null) return;
            if (IsMonitoring)
            {
                ThemedDialog.Info("Voo em andamento", "Não é possível trocar a aeronave ativa durante um voo.", DialogKind.Warning);
                return;
            }

            var aircraftId = SelectedAircraft.Aircraft.Id;
            await using var context = await _contextFactory.CreateDbContextAsync();
            var pilot = await context.Pilots.FindAsync(_pilotId);
            var aircraft = await context.PilotAircrafts.FindAsync(aircraftId);
            if (pilot == null || aircraft == null) return;

            pilot.ActiveAircraftId = aircraftId;
            pilot.CurrentAirportICAO = aircraft.CurrentLocationICAO; // O piloto vai para onde a aeronave está
            await context.SaveChangesAsync();

            foreach (var w in Fleet) w.IsActive = w.Aircraft.Id == aircraftId;

            AppToast.Show("Aeronave ativa",
                $"{SelectedAircraft.Model} ({SelectedAircraft.Prefix}). Sua localização agora é {pilot.CurrentAirportICAO}.");

            if (System.Windows.Application.Current.MainWindow.DataContext is MainViewModel mainVM)
            {
                await mainVM.InitializeForPilotAsync(pilot.Name);
            }
        }
    }
}
