using FlightCareer.Domain.Missions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Repositories;
using FlightCareer.Domain.Services;
using FlightCareer.Application.DTOs;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Linq;
using System;

namespace FlightCareer.UI.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private readonly IPilotRepository _pilotRepository;
        private readonly IMissionGenerator _missionGenerator;
        private readonly MarketViewModel _marketViewModel;
        private readonly HangarViewModel _hangarViewModel;
        private readonly BriefingViewModel _briefingViewModel;
        private readonly FinanceViewModel _financeViewModel;
        private readonly FlightLogsViewModel _flightLogsViewModel;
        private readonly Infrastructure.Persistence.AppDbContext _context;
        private readonly IDbContextFactory<Infrastructure.Persistence.AppDbContext> _contextFactory;
        private readonly Services.SimConnectService _simConnect;
        private readonly Services.FlightMonitor _flightMonitor;
        private readonly Services.MetarService _metarService;
        private readonly Services.SimAirportImporter _airportImporter;
        private System.Timers.Timer? _metarRefreshTimer;
        private System.Timers.Timer? _missionLifecycleTimer;

        [ObservableProperty] private string _pilotName = string.Empty;
        [ObservableProperty] private string _pilotCompanyName = string.Empty;
        [ObservableProperty] private string _rank = string.Empty;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HoursDisplay))]
        private double _totalHours;
        [ObservableProperty] private string _currentAirportICAO = string.Empty;
        [ObservableProperty] private string _currentAirportName = string.Empty;
        [ObservableProperty] private int _airportTier;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CashDisplay))]
        private double _balance;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PilotLevel), nameof(RankDisplay), nameof(XpDisplay), nameof(XpProgress), nameof(XpToNextLevelDisplay))]
        private int _experiencePoints;
        [ObservableProperty] private Mission? _selectedMission;
        [ObservableProperty] private MissionDisplayItem? _selectedMissionItem;
        [ObservableProperty] private double _latitude;
        [ObservableProperty] private double _longitude;
        [ObservableProperty] private double _originLat;
        [ObservableProperty] private double _originLon;
        [ObservableProperty] private double _destLat;
        [ObservableProperty] private double _destLon;
        [ObservableProperty] private string _currentView = "Missions";
        [ObservableProperty] private Guid? _activeAircraftId;
        [ObservableProperty] private CareerPhase _careerPhase = CareerPhase.Phase1_FlightSchool;
        public PilotCategory PilotCategory
        {
            get => (PilotCategory)(int)CareerPhase;
            set => CareerPhase = (CareerPhase)(int)value;
        }

        // Filtros e Busca da Tabela de Missões
        [ObservableProperty] private string _selectedCategoryFilter = "TODOS";
        [ObservableProperty] private string _searchQuery = string.Empty;
        [ObservableProperty] private double _maxDistanceFilter = 1000.0;
        [ObservableProperty] private bool _filterOnlyCompatiblePayload = false;
        [ObservableProperty] private bool _filterOnlyFitsOnboard = false;
        [ObservableProperty] private bool _filterOnlyMyPhase = false;
        [ObservableProperty] private string _mapAirportFilterIcao = string.Empty;
        [ObservableProperty] private bool _hasFilteredMissions = true;
        [ObservableProperty] private int _selectedBatchCount = 0;
        [ObservableProperty] private MissionSortOption _selectedSortOption = MissionSortOption.Pagamento;
        public IReadOnlyList<MissionSortOptionItem> SortOptions => MissionBoardSort.Options;

        private const string DefaultEmptyBoardText = "Nenhuma missão encontrada para os filtros atuais. Tente expandir o raio de distância ou alternar os tipos de carga.";
        private AircraftLoadLimits? _activeAircraftLimits;
        private readonly HashSet<Guid> _warnedUnavailableContracts = new();
        private readonly List<MissionDisplayItem> _allMissionDisplayItems = new();
        public ObservableCollection<MissionDisplayItem> FilteredMissions { get; } = new();
        public ObservableCollection<MissionDisplayItem> MapMissions { get; } = new();
        public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();
        [ObservableProperty] private string _emptyBoardText = DefaultEmptyBoardText;
        [ObservableProperty] private MissionBatchSummary _batchSummary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());
        [ObservableProperty] private string _originWeatherDisplay = "METAR da origem: consultando...";
        [ObservableProperty] private string _activeAircraftSpecsDisplay = "Sem aeronave ativa";
        [ObservableProperty] private string _remainingCapacityText = string.Empty;
        [ObservableProperty] private double _activeAircraftRangeNm;
        [ObservableProperty] private string _originRawMetar = string.Empty;
        [ObservableProperty] private string _originQnhDisplay = "—";
        [ObservableProperty] private string _originWindDisplay = "—";

        public string MaxDistanceDisplay => MaxDistanceFilter >= 990 ? "ILIMITADO" : $"{MaxDistanceFilter:N0} NM";

        public string CtaButtonText
        {
            get
            {
                if (SelectedBatchCount > 1)
                    return $"ACEITAR {SelectedBatchCount} CONTRATOS & INICIAR BRIEFING";
                if (SelectedBatchCount == 1)
                    return "ACEITAR 1 CONTRATO & INICIAR BRIEFING";
                if (SelectedMissionItem?.IsEligibleForPilot == false)
                    return $"BLOQUEADO: EXIGE {SelectedMissionItem.PhaseLockText}";
                if (SelectedMissionItem != null)
                    return "ACEITAR CONTRATO & INICIAR BRIEFING";
                return "SELECIONE UM CONTRATO";
            }
        }

        public bool CanAcceptMission => SelectedBatchCount > 0 || SelectedMissionItem?.IsEligibleForPilot == true;
        public string SelectedMissionBatchButtonText => SelectedMissionItem?.IsSelectedForBatch == true ? "− REMOVER DO VOO" : "+ ADICIONAR AO VOO";

        partial void OnSelectedCategoryFilterChanged(string value) => ApplyMissionFilters();
        partial void OnSearchQueryChanged(string value) => ApplyMissionFilters();
        partial void OnMaxDistanceFilterChanged(double value)
        {
            OnPropertyChanged(nameof(MaxDistanceDisplay));
            ApplyMissionFilters();
        }
        partial void OnFilterOnlyCompatiblePayloadChanged(bool value) => ApplyMissionFilters();
        partial void OnFilterOnlyFitsOnboardChanged(bool value) => ApplyMissionFilters();
        partial void OnFilterOnlyMyPhaseChanged(bool value) => ApplyMissionFilters();
        partial void OnMapAirportFilterIcaoChanged(string value) => ApplyMissionFilters();
        partial void OnSelectedSortOptionChanged(MissionSortOption value) => ApplyMissionFilters();

        partial void OnSelectedMissionItemChanged(MissionDisplayItem? value)
        {
            SelectedMission = value?.Mission;
            if (value != null)
            {
                DestLat = value.DestLat;
                DestLon = value.DestLon;

                if (!value.IsRealMetarLoaded)
                {
                    _ = Task.Run(async () =>
                    {
                        var metar = await _metarService.GetMetarAsync(value.DestinationICAO);
                        if (metar != null)
                        {
                            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => value.ApplyRealMetar(metar));
                        }
                        else
                        {
                            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => value.ApplyMetarUnavailable());
                        }
                    });
                }
            }
            else
            {
                DestLat = 0;
                DestLon = 0;
            }
            OnPropertyChanged(nameof(SelectedMission));
            OnPropertyChanged(nameof(TotalPaxCount));
            OnPropertyChanged(nameof(TotalPaxWeight));
            OnPropertyChanged(nameof(TotalFlightWeight));
            OnPropertyChanged(nameof(CtaButtonText));
            OnPropertyChanged(nameof(CanAcceptMission));
            OnPropertyChanged(nameof(SelectedMissionBatchButtonText));
        }

        public CompanyTier CompanyTier
        {
            get => (CompanyTier)(int)CareerPhase;
            set => CareerPhase = (CareerPhase)(int)value;
        }

        public string CareerPhaseStatusDisplay => CareerPhase.FormatPhaseStatus(PilotLevel);
        public string CareerPhaseDisplay => CareerPhase.GetDisplayName();
        public string CareerPhaseBadge => CareerPhase.GetShortName();
        public string CareerPhaseColor => CareerPhase.GetBadgeColor();

        // Aliases para compatibilidade XAML
        public string PilotCategoryDisplay => CareerPhaseStatusDisplay;
        public string PilotCategoryBadge => CareerPhaseBadge;
        public string PilotCategoryColor => CareerPhaseColor;

        public string CompanyTierDisplay => CareerPhaseStatusDisplay;
        public string CompanyTierBadge => CareerPhaseBadge;
        public string CompanyTierColor => CareerPhaseColor;
        
        partial void OnSelectedMissionChanged(Mission? value)
        {
            OnPropertyChanged(nameof(TotalPaxCount));
            OnPropertyChanged(nameof(TotalPaxWeight));
            OnPropertyChanged(nameof(TotalFlightWeight));

            if (value != null)
            {
                if (SelectedMissionItem?.Mission != value)
                {
                    _selectedMissionItem = FilteredMissions.FirstOrDefault(m => m.Mission == value);
                    OnPropertyChanged(nameof(SelectedMissionItem));
                }
                _ = UpdateMissionMapAsync(value);
            }
            else
            {
                OriginLat = 0;
                OriginLon = 0;
                DestLat = 0;
                DestLon = 0;
            }
        }

        private async Task UpdateMissionMapAsync(Mission mission)
        {
            try
            {
                // Buscar Origem
                var origin = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.OriginICAO);
                if (origin != null)
                {
                    OriginLat = origin.Latitude;
                    OriginLon = origin.Longitude;
                }

                // Buscar Destino
                var dest = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                if (dest != null)
                {
                    DestLat = dest.Latitude;
                    DestLon = dest.Longitude;
                }
                
                // Backup para posição da aeronave (Briefing)
                if (Latitude == 0 || Longitude == 0)
                {
                    var currentAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == CurrentAirportICAO);
                    if (currentAirport != null)
                    {
                        Latitude = currentAirport.Latitude;
                        Longitude = currentAirport.Longitude;
                    }
                }
            }
            catch { }
        }

        [ObservableProperty] private string _simStatusText = "SIMULADOR DESCONECTADO";
        [ObservableProperty] private string _airportSyncText = string.Empty;
        [ObservableProperty] private string _simStatusColor = "#E74C3C";
        [ObservableProperty] private string _monitorStatus = "PRONTO PARA MISSÃO";
        [ObservableProperty] private bool _isMonitoring;

        // Propriedades para Detalhes da Missão Selecionada
        public int TotalPaxCount => (SelectedMission?.PassengerCount ?? 0) + 1; // +1 para o Piloto
        public double TotalPaxWeight => (SelectedMission?.PassengerCount ?? 0) * 170;
        public double TotalFlightWeight => (SelectedMission?.PayloadLbs ?? 0) + 170; // +170 lbs para o Piloto
        
        public string StartFlightButtonText => IsMonitoring ? "CANCELAR VOO" : "INICIAR VOO AGORA";
        public string StartFlightButtonColor => IsMonitoring ? "#EF4444" : "#2ECC71";

        public ObservableCollection<Mission> ActiveMissions { get; } = new();

        // Propriedades formatadas para a UI
        public MarketViewModel Market => _marketViewModel;
        public HangarViewModel Hangar => _hangarViewModel;
        public BriefingViewModel Briefing => _briefingViewModel;
        public FinanceViewModel Finance => _financeViewModel;
        public FlightLogsViewModel FlightLogs => _flightLogsViewModel;
        public string CashDisplay => $"$ {Balance:N2}";
        public int PilotLevel => FlightCareer.Domain.Xp.PilotLevel.ForXp(ExperiencePoints);
        public string RankDisplay => $"{Rank?.ToUpper() ?? "STUDENT"} · NÍVEL {PilotLevel}";
        public string XpDisplay => $"{ExperiencePoints:N0} XP";
        public double XpProgress => FlightCareer.Domain.Xp.PilotLevel.ProgressPercent(ExperiencePoints);
        public string XpToNextLevelDisplay => $"Faltam {FlightCareer.Domain.Xp.PilotLevel.XpToNextLevel(ExperiencePoints):N0} XP para o nível {PilotLevel + 1}";
        public string HoursDisplay => $"{TotalHours:N1} h";
        public string CurrentLocation => $"{CurrentAirportICAO} - {CurrentAirportName}";

        public ObservableCollection<Flight> RecentFlights { get; } = new();
        public ObservableCollection<Mission> AvailableMissions { get; } = new();

        public IAsyncRelayCommand RefreshMetarsCommand { get; }

        public MainViewModel(IPilotRepository pilotRepository, 
            IMissionGenerator missionGenerator, 
            MarketViewModel marketViewModel,
            HangarViewModel hangarViewModel,
            FlightLogsViewModel flightLogsViewModel,
            Infrastructure.Persistence.AppDbContext context,
            IDbContextFactory<Infrastructure.Persistence.AppDbContext> contextFactory,
            Services.SimConnectService simConnect,
            Services.FlightMonitor flightMonitor,
            Services.MetarService metarService,
            Services.SimAirportImporter airportImporter)
        {
            _pilotRepository = pilotRepository;
            _missionGenerator = missionGenerator;
            _marketViewModel = marketViewModel;
            _hangarViewModel = hangarViewModel;
            _flightLogsViewModel = flightLogsViewModel;
            _context = context;
            _contextFactory = contextFactory;
            _simConnect = simConnect;
            _flightMonitor = flightMonitor;
            _metarService = metarService;
            _airportImporter = airportImporter;
            _airportSyncText = _airportImporter.CurrentStatus;
            _airportImporter.StatusChanged += status =>
                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(() => AirportSyncText = status);
            _briefingViewModel = new BriefingViewModel(_simConnect, ActiveMissions, _context, _contextFactory, _metarService);
            _financeViewModel = new FinanceViewModel(_context);
            ActiveMissions.CollectionChanged += (_, _) => OnActiveMissionsChanged();

            RefreshMetarsCommand = new AsyncRelayCommand(FetchRealMetarsForMissionsAsync);

            // Timer para atualização periódica de METAR a cada 5 minutos
            _metarRefreshTimer = new System.Timers.Timer(TimeSpan.FromMinutes(5).TotalMilliseconds);
            _metarRefreshTimer.Elapsed += async (s, e) => await FetchRealMetarsForMissionsAsync();
            _metarRefreshTimer.AutoReset = true;
            _metarRefreshTimer.Start();

            // Timer para Mundo Vivo: Ciclo de Vida de Missões (TTL & Churn de Pilotos Virtuais NPC a cada 60s)
            _missionLifecycleTimer = new System.Timers.Timer(TimeSpan.FromSeconds(60).TotalMilliseconds);
            _missionLifecycleTimer.Elapsed += async (s, e) => await ProcessMissionLifecycleAndChurnAsync();
            _missionLifecycleTimer.AutoReset = true;
            _missionLifecycleTimer.Start();

            ShowMissionsCommand = new RelayCommand(() => CurrentView = "Missions");
            ShowBriefingCommand = new AsyncRelayCommand(async () => {
                await RefreshBriefingAircraftAsync();
                
                string prefix = "FC";
                if (!string.IsNullOrWhiteSpace(PilotCompanyName) && PilotCompanyName.Length >= 2)
                {
                    prefix = PilotCompanyName.Substring(0, 2).ToUpper();
                }
                else if (!string.IsNullOrWhiteSpace(PilotCompanyName))
                {
                    prefix = PilotCompanyName.Substring(0, 1).ToUpper() + "X";
                }

                _briefingViewModel.FlightNumber = $"{prefix}{new Random().Next(1000, 9999)}";
                await _briefingViewModel.RebuildItineraryAndValidateAsync();
                CurrentView = "Briefing";
            });
            ShowMarketCommand = new AsyncRelayCommand(async () => {
                await _marketViewModel.InitializeAsync(PilotName, Balance);
                // O mercado pode ter vendido avião do piloto com o app fechado (B-36): reler o saldo creditado
                await RefreshPilotBalanceAsync();
                _marketViewModel.UserBalance = Balance;
                CurrentView = "Market";
            });
            ShowHangarCommand = new AsyncRelayCommand(async () => {
                var pilots = await _pilotRepository.GetAllAsync();
                var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
                if (pilot != null)
                {
                    await _hangarViewModel.InitializeAsync(pilot.Id);
                    CurrentView = "Hangar";
                }
            });
            ShowFinanceCommand = new AsyncRelayCommand(async () => {
                var pilots = await _pilotRepository.GetAllAsync();
                var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
                if (pilot != null)
                {
                    await _financeViewModel.InitializeAsync(pilot.Id);
                    CurrentView = "Finance";
                }
            });
            ShowFlightLogsCommand = new AsyncRelayCommand(async () => {
                await _flightLogsViewModel.LoadLogsAsync();
                CurrentView = "FlightLogs";
            });

            AcceptSelectedMissionsCommand = new AsyncRelayCommand(AcceptSelectedMissionsAsync);
            AcceptMissionCommand = AcceptSelectedMissionsCommand;
            SetCategoryFilterCommand = new RelayCommand<string>(SetCategoryFilter);
            ResetFiltersCommand = new RelayCommand(ResetFilters);
            ClearMapAirportFilterCommand = new RelayCommand(() => MapAirportFilterIcao = string.Empty);
            ToggleSelectAllBatchCommand = new RelayCommand(ToggleSelectAllBatch);
            ToggleMissionBatchCommand = new RelayCommand<MissionDisplayItem>(item =>
            {
                if (item != null && item.IsEligibleForPilot)
                    item.IsSelectedForBatch = !item.IsSelectedForBatch;
            });
            RemoveMissionFromBatchCommand = new RelayCommand<MissionDisplayItem>(item =>
            {
                if (item != null)
                    item.IsSelectedForBatch = false;
            });

            RemoveMissionCommand = new RelayCommand<Mission>(RemoveMission);
            StartFlightCommand = new AsyncRelayCommand(async () => {
                if (IsMonitoring) await CancelFlightAsync();
                else StartFlight();
            });
            ShowDebugCommand = new RelayCommand(ShowDebug);
            ShowOverlayCommand = new RelayCommand(ShowOverlay);
            PromoteCompanyTierCommand = new AsyncRelayCommand(PromoteCompanyTierAsync);
            OpenFerryWindowCommand = new RelayCommand(OpenFerryWindow);
            RefreshMarketMissionsCommand = new AsyncRelayCommand(RefreshMarketMissionsAsync);

            _simConnect.OnConnected += (s, e) => {
                SimStatusText = "SIMULADOR CONECTADO";
                SimStatusColor = "#2ECC71";
            };
            _simConnect.OnDisconnected += (s, e) => {
                SimStatusText = "SIMULADOR DESCONECTADO";
                SimStatusColor = "#E74C3C";
            };

            _simConnect.OnDataReceived += (s, data) => {
                System.Windows.Application.Current.Dispatcher.Invoke(() => {
                    Latitude = data.Latitude;
                    Longitude = data.Longitude;
                });
            };

            _flightMonitor.OnStatusChanged += (msg) => {
                MonitorStatus = msg;
                SyncMonitoringState();
            };
            _flightMonitor.OnAlert += (title, msg, isError) => {
                // Overlay por cima do simulador (não modal): o alerta não trava o monitor de voo nem tira o foco do MSFS
                ShowFlightMessage(title, msg, isError ? AlertKind.Error : AlertKind.Info);
            };
            _flightMonitor.OnFlightFinished += OnFlightFinished;
            _flightMonitor.OnTotalLoss += OnTotalLoss;
            _flightMonitor.OnMonitoringCancelled += OnMonitoringCancelled;
            _flightMonitor.OnFuelTruckCharged += aircraftId =>
                System.Windows.Application.Current.Dispatcher.InvokeAsync(() => RefreshAfterFuelTruckAsync(aircraftId));
        }

        /// <summary>
        /// O caminhão de combustível foi cobrado em outro contexto: recarrega saldo e aeronave rastreados por este
        /// contexto longo, para que um SaveChanges posterior não grave valores antigos (AGENTS.md › 6).
        /// </summary>
        private async Task RefreshAfterFuelTruckAsync(Guid aircraftId)
        {
            try
            {
                await RefreshPilotBalanceAsync();
                // Em voo monitorado a mesma entidade é a do FlightMonitor (já atualizada em memória): não recarregar
                if (_flightMonitor.IsMonitoring) return;
                var tracked = _context.PilotAircrafts.Local.FirstOrDefault(a => a.Id == aircraftId);
                if (tracked != null) await _context.Entry(tracked).ReloadAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainViewModel] Falha ao recarregar após o caminhão de combustível: {ex.Message}");
            }
        }

        /// <summary>Main, Briefing e Hangar sempre refletem o FlightMonitor (fonte da verdade do estado do voo).</summary>
        private void SyncMonitoringState()
        {
            IsMonitoring = _flightMonitor.IsMonitoring;
            _briefingViewModel.IsMonitoring = IsMonitoring;
            _hangarViewModel.IsMonitoring = IsMonitoring;
            OnPropertyChanged(nameof(StartFlightButtonText));
            OnPropertyChanged(nameof(StartFlightButtonColor));
        }

        private void OnMonitoringCancelled()
        {
            System.Windows.Application.Current.Dispatcher.Invoke(async () => {
                try
                {
                    SyncMonitoringState();
                    await InitializeForPilotAsync(PilotName);
                }
                catch (Exception ex)
                {
                    Services.AppErrorLog.Write("MainViewModel.OnMonitoringCancelled", ex);
                }
            });
        }

        /// <summary>Mensagens do voo vão para o overlay por cima do simulador (AlertOverlayService).</summary>
        private static void ShowFlightMessage(
            string title,
            string message,
            AlertKind kind,
            bool sticky = false,
            IReadOnlyList<AlertAction>? actions = null)
        {
            var provider = ((App)System.Windows.Application.Current).ServiceProvider;
            Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<Services.AlertOverlayService>(provider)
                .Show(title, message, kind, sticky, actions);
        }

        private static void BringMainWindowToFront()
        {
            var mainWindow = System.Windows.Application.Current?.MainWindow;
            if (mainWindow == null) return;

            if (mainWindow.WindowState == System.Windows.WindowState.Minimized)
            {
                mainWindow.WindowState = System.Windows.WindowState.Normal;
            }

            if (!mainWindow.IsVisible)
            {
                mainWindow.Show();
            }

            mainWindow.Activate();
        }

        private void OnActiveMissionsChanged()
        {
            UpdateRemainingCapacity();
            if (FilterOnlyFitsOnboard)
            {
                ApplyMissionFilters();
            }
        }

        private void UpdateRemainingCapacity()
        {
            if (_activeAircraftLimits == null)
            {
                RemainingCapacityText = string.Empty;
                return;
            }

            string local = CurrentAirportICAO ?? string.Empty;
            var onboard = ManifestScope.Split(ActiveMissions, local).OnBoard;
            RemainingCapacityText = ManifestFit.FormatRemaining(onboard, local, _activeAircraftLimits);
        }

        private void OnTotalLoss(PilotAircraft aircraft)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(async () => {
                IsMonitoring = false;
                _briefingViewModel.IsMonitoring = false;
                _hangarViewModel.IsMonitoring = false;
                OnPropertyChanged(nameof(StartFlightButtonText));
                OnPropertyChanged(nameof(StartFlightButtonColor));

                ShowFlightMessage("CRASH - PERDA TOTAL", $"A aeronave {aircraft.Prefix} sofreu danos catastróficos e foi destruída. Verifique seu hangar para acionar o seguro.", AlertKind.Error);
                
                await InitializeForPilotAsync(PilotName);
            });
        }

        public IRelayCommand ShowMissionsCommand { get; }
        public IRelayCommand ShowBriefingCommand { get; }
        public IRelayCommand ShowMarketCommand { get; }
        public IRelayCommand ShowHangarCommand { get; }
        public IRelayCommand ShowFinanceCommand { get; }
        public IRelayCommand ShowFlightLogsCommand { get; }
        public IRelayCommand AcceptMissionCommand { get; }
        public IAsyncRelayCommand AcceptSelectedMissionsCommand { get; }
        public IRelayCommand<string> SetCategoryFilterCommand { get; }
        public IRelayCommand ResetFiltersCommand { get; }
        public IRelayCommand ClearMapAirportFilterCommand { get; }
        public IRelayCommand ToggleSelectAllBatchCommand { get; }
        public IRelayCommand<MissionDisplayItem> ToggleMissionBatchCommand { get; }
        public IRelayCommand<MissionDisplayItem> RemoveMissionFromBatchCommand { get; }
        public IRelayCommand RemoveMissionCommand { get; }
        public IAsyncRelayCommand StartFlightCommand { get; }
        public IRelayCommand ShowDebugCommand { get; }
        public IRelayCommand ShowOverlayCommand { get; }
        public IAsyncRelayCommand PromoteCompanyTierCommand { get; }
        public IAsyncRelayCommand PromotePilotCategoryCommand => PromoteCompanyTierCommand;
        public IRelayCommand OpenFerryWindowCommand { get; }
        public IAsyncRelayCommand RefreshMarketMissionsCommand { get; }

        public async Task RefreshMarketMissionsAsync()
        {
            try
            {
                var pilots = await _pilotRepository.GetAllAsync();
                var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
                if (pilot == null) return;

                // 1. Remover ofertas não aceitas do aeroporto atual
                var currentAirportIcao = pilot.CurrentAirportICAO;
                var currentMktMissions = await _context.Missions
                    .Where(m => m.OriginICAO == currentAirportIcao && !m.IsAccepted)
                    .ToListAsync();

                if (currentMktMissions.Any())
                {
                    _context.Missions.RemoveRange(currentMktMissions);
                    await _context.SaveChangesAsync();
                }

                // 2. Recarregar e gerar com o novo volume e novas regras
                await InitializeForPilotAsync(pilot.Name);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainViewModel] Erro ao atualizar mercado: {ex.Message}");
            }
        }

        private async Task ProcessMissionLifecycleAndChurnAsync()
        {
            if (string.IsNullOrEmpty(PilotName) || string.IsNullOrEmpty(CurrentAirportICAO) || _flightMonitor.IsFlightActive) return;

            try
            {
                // Mundo Vivo: executa churn, expiração de TTL e reposição caso estejamos na tela de missões
                if (CurrentView == "Missions")
                {
                    await InitializeForPilotAsync(PilotName, preserveUiState: true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MissionLifecycle] Erro no ciclo de vida e churn: {ex.Message}");
            }
        }

        private void OpenFerryWindow()
        {
            var pilots = _pilotRepository.GetAllAsync().GetAwaiter().GetResult();
            var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
            if (pilot == null || pilot.ActiveAircraftId == null)
            {
                Views.AppMessageBox.Show("Você precisa ter uma aeronave ativa selecionada no Hangar para planejar um translado.", "Aeronave Necessária", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            var vm = new FerryFlightViewModel(
                _context,
                _pilotRepository,
                PilotName,
                async () =>
                {
                    await InitializeForPilotAsync(PilotName);
                    CurrentView = "Briefing";
                });

            var window = new Views.FerryFlightWindow
            {
                DataContext = vm,
                Owner = System.Windows.Application.Current.MainWindow
            };
            window.ShowDialog();
        }

        private void ShowDebug()
        {
            var debugWindow = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Views.DebugWindow>(((App)System.Windows.Application.Current).ServiceProvider);
            debugWindow.Show();
        }

        private void ShowOverlay()
        {
            var overlayWindow = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Views.DebugOverlayWindow>(((App)System.Windows.Application.Current).ServiceProvider);
            if (overlayWindow.DataContext is DebugOverlayViewModel overlayViewModel)
            {
                overlayViewModel.AcceptedMissions = ActiveMissions;
                overlayViewModel.AttachMainContext(_briefingViewModel, StartFlightCommand, RefreshBriefingAircraftAsync);
                overlayViewModel.RefreshRouteFromCurrentState();
            }
            overlayWindow.Show();
            overlayWindow.Activate();
        }

        private async Task RefreshBriefingAircraftAsync()
        {
            // Sem rastreamento: o _context é de longa duração e devolvia o avião em cache, com o combustível
            // de antes de abastecer no Hangar (o briefing seguia conferindo a quantidade antiga).
            var pilot = await _context.Pilots
                .AsNoTracking()
                .Include(p => p.Hangar)
                .ThenInclude(a => a.AircraftType)
                .FirstOrDefaultAsync(p => p.Name == PilotName);

            if (pilot != null && pilot.ActiveAircraftId != null)
            {
                var active = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
                if (active != null)
                {
                    _briefingViewModel.HangarAircraftModel = $"{active.AircraftType?.Model} ({active.Prefix})";
                    _briefingViewModel.HangarAircraftPrefix = active.Prefix;
                    _briefingViewModel.HangarAircraftFuel = active.FuelAmount;
                    _briefingViewModel.HangarAircraftLocation = active.CurrentLocationICAO;
                    _briefingViewModel.HangarAircraftMtow = AircraftWeightSpecs.GetMtow(active.AircraftType?.Model, active.AircraftType);
                    _briefingViewModel.HangarAircraftCruiseSpeed = active.AircraftType?.CruiseSpeedKts ?? 110.0;
                }
            }
            else
            {
                _briefingViewModel.HangarAircraftModel = "NENHUMA ATIVA";
                _briefingViewModel.HangarAircraftPrefix = "---";
                _briefingViewModel.HangarAircraftFuel = 0;
                _briefingViewModel.HangarAircraftLocation = "---";
                _briefingViewModel.HangarAircraftMtow = 2500.0;
                _briefingViewModel.HangarAircraftCruiseSpeed = 110.0;
            }
            
            await _briefingViewModel.RebuildItineraryAndValidateAsync();
        }

        private async void RemoveMission(Mission? mission)
        {
            if (mission == null) return;
            if (!ActiveMissions.Contains(mission)) return;

            bool isUnavailable = false;
            try
            {
                var unavailable = await SimAirportAvailability.FindUnavailableContractsAsync(
                    _context,
                    new[] { mission },
                    CurrentAirportICAO);
                isUnavailable = unavailable.Count > 0;
            }
            catch (Exception ex)
            {
                Services.AppErrorLog.Write("MainViewModel.RemoveMission.CheckUnavailable", ex);
            }

            if (isUnavailable)
            {
                await ExecuteReturnUnavailableContractsAsync(new[] { mission.Id });
                return;
            }

            var missionDef = MissionCatalog.Shared.Get(mission.SubId);
            string missionGen = missionDef?.Generator ?? string.Empty;
            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            string originalOrigin = ContractLifecycle.ResolveOriginalOrigin(mission, missionGen);
            int completedStops = progress?.CompletedStops ?? 0;
            bool isMoved = ContractLifecycle.HasMoved(mission, CurrentAirportICAO);

            if (isMoved)
            {
                string legsNote = completedStops > 0
                    ? $"As {completedStops} escala(s) e o transporte feito serão perdidos, sem pagamento (o XP já ganho nas pernas fica)."
                    : "O transporte feito até aqui será perdido, sem pagamento.";
                var result = Views.AppMessageBox.Show(
                    $"Cancelar o contrato \"{mission.Title}\"?\n\n" +
                    $"{legsNote}\n\n" +
                    $"O contrato volta ao quadro de {originalOrigin} como se não tivesse sido voado: para aceitá-lo de novo, leve o avião até {originalOrigin}. O avião fica em {CurrentAirportICAO}.",
                    "Cancelar contrato",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Warning);

                if (result != System.Windows.MessageBoxResult.Yes) return;
            }
            else
            {
                var result = Views.AppMessageBox.Show(
                    "Deseja remover esta missão do seu manifesto?",
                    "Remover Missão",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Question);

                if (result != System.Windows.MessageBoxResult.Yes) return;
            }

            ActiveMissions.Remove(mission);

            double? fallbackDistance = null;
            if (!mission.OriginalDistanceNM.HasValue && progress?.OriginalDistanceNm == null)
            {
                if (MultiLegContract.IsMultiLeg(missionGen))
                {
                    var contract = MultiLegContract.ParseContract(mission.ContractData);
                    if (contract != null)
                    {
                        var origAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == originalOrigin);
                        var destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                        if (origAirport != null && destAirport != null)
                        {
                            fallbackDistance = MultiLegContract.RouteDistanceNm(
                                origAirport.Latitude, origAirport.Longitude,
                                contract.Stops,
                                destAirport.Latitude, destAirport.Longitude);
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(originalOrigin)
                    && !string.IsNullOrWhiteSpace(mission.DestinationICAO)
                    && !string.Equals(originalOrigin, mission.DestinationICAO, StringComparison.OrdinalIgnoreCase))
                {
                    var origAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == originalOrigin);
                    var destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                    if (origAirport != null && destAirport != null)
                    {
                        fallbackDistance = Domain.Utils.LocationUtils.CalculateDistance(
                            origAirport.Latitude, origAirport.Longitude,
                            destAirport.Latitude, destAirport.Longitude);
                    }
                }
            }

            ContractLifecycle.ReturnToBoard(
                mission,
                DateTime.Now,
                missionDef?.MaxExpHours ?? 24,
                fallbackDistance);

            bool atCurrentAirport = string.Equals(mission.OriginICAO, CurrentAirportICAO, StringComparison.OrdinalIgnoreCase);
            if (atCurrentAirport)
            {
                AvailableMissions.Add(mission);
            }

            await StageMissionStateAsync(mission);
            await _context.SaveChangesAsync();

            if (atCurrentAirport)
            {
                try
                {
                    var pilots = await _pilotRepository.GetAllAsync();
                    var p = pilots.FirstOrDefault(x => x.Name == PilotName);
                    var activeAircraft = p?.Hangar.FirstOrDefault(a => a.Id == p.ActiveAircraftId);
                    var pPhase = p?.CareerPhase ?? CareerPhase.Phase1_FlightSchool;
                    var originAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.OriginICAO);
                    var destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                    var item = new MissionDisplayItem(mission, destAirport, activeAircraft, pPhase, originAirport);
                    if (p != null)
                        item.CareerClockUtc = p.CareerClockUtc;
                    item.BatchSelectionChanged += (s, sel) => UpdateBatchCount();
                    _allMissionDisplayItems.Add(item);
                    ApplyMissionFilters();
                }
                catch (Exception ex)
                {
                    Services.AppErrorLog.Write("MainViewModel.RemoveMission", ex);
                }
            }

            string doneMsg = isMoved
                ? $"Contrato cancelado. Ele voltou ao quadro de {originalOrigin}. O avião fica em {CurrentAirportICAO}."
                : $"Contrato removido do manifesto. Ele voltou ao quadro de {originalOrigin}.";
            Views.AppMessageBox.Show(doneMsg, isMoved ? "Contrato cancelado" : "Contrato removido", Views.DialogKind.Success);
        }

        public void ApplyMissionFilters(Guid? preferredSelectedId = null)
        {
            var query = _allMissionDisplayItems.AsEnumerable();
            // QUADRO-FASES: missão bloqueada pela fase aparece com cadeado, sem poder ser aceita
            // (decisão do usuário 2026-12-16; substitui a de 2026-11-29, QUADRO-MAPA-1)
            if (FilterOnlyMyPhase)
            {
                query = query.Where(m => m.IsEligibleForPilot);
            }

            // 1. Categoria
            if (!string.IsNullOrWhiteSpace(SelectedCategoryFilter) && SelectedCategoryFilter != "TODOS")
            {
                query = query.Where(m => MissionBoardCategory.MatchesFilter(m.BoardKind, SelectedCategoryFilter));
            }

            // 2. Busca Rápida (ICAO ou Cidade)
            if (!string.IsNullOrWhiteSpace(SearchQuery))
            {
                var term = SearchQuery.Trim();
                query = query.Where(m =>
                    m.DestinationICAO.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    m.DestinationCity.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    m.DestinationName.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            // 3. Raio de Distância
            if (MaxDistanceFilter < 990)
            {
                query = query.Where(m => m.DistanceNM <= MaxDistanceFilter);
            }

            // 4. Carga Compatível
            if (FilterOnlyCompatiblePayload)
            {
                query = query.Where(m => !m.IsOverweight);
            }

            // 5. Cabe a bordo (capacidade restante na 1ª perna descontando contratos já a bordo)
            var limits = _activeAircraftLimits;
            string local = CurrentAirportICAO ?? string.Empty;
            var onboard = limits != null
                ? ManifestScope.Split(ActiveMissions, local).OnBoard
                : Array.Empty<Mission>();
            RemainingCapacityText = limits != null
                ? ManifestFit.FormatRemaining(onboard, local, limits)
                : string.Empty;

            if (FilterOnlyFitsOnboard && limits != null)
            {
                query = query.Where(m => ManifestFit.Fits(onboard, m.Mission, local, limits));
            }

            var mapItems = query.ToList();
            MapMissions.Clear();
            foreach (var item in mapItems)
            {
                MapMissions.Add(item);
            }

            string mapFilter = MissionRadarLayout.NormalizeIcao(MapAirportFilterIcao);
            bool Touches(MissionDisplayItem m) => MissionRadarLayout
                .AirportsOf(m.DestinationICAO, BriefingLegPlanner.ReadStops(m.Mission).Select(s => s.Icao))
                .Contains(mapFilter);
            bool mapFilterInvalid = mapFilter.Length > 0 && !mapItems.Any(Touches);

            var list = MissionBoardSort.Apply(
                mapFilter.Length > 0 && !mapFilterInvalid ? mapItems.Where(Touches) : mapItems,
                SelectedSortOption,
                m => new MissionSortKeys(m.RewardMoney, m.DistanceNM, m.ExperienceGain, m.ExpirationTime));

            FilteredMissions.Clear();
            foreach (var item in list)
            {
                FilteredMissions.Add(item);
            }

            HasFilteredMissions = FilteredMissions.Count > 0;

            if (preferredSelectedId.HasValue)
            {
                var preferred = FilteredMissions.FirstOrDefault(m => m.Id == preferredSelectedId.Value);
                if (preferred != null)
                {
                    SelectedMissionItem = preferred;
                }
            }

            if (SelectedMissionItem == null || !FilteredMissions.Contains(SelectedMissionItem))
            {
                SelectedMissionItem = FilteredMissions.FirstOrDefault();
            }

            UpdateBatchCount();
            if (mapFilterInvalid) MapAirportFilterIcao = string.Empty;
        }

        public void UpdateBatchCount()
        {
            SelectedBatchCount = MapMissions.Count(m => m.IsSelectedForBatch);
            OnPropertyChanged(nameof(CtaButtonText));
            OnPropertyChanged(nameof(CanAcceptMission));

            BatchMissions.Clear();
            foreach (var missionItem in MapMissions.Where(m => m.IsSelectedForBatch))
            {
                BatchMissions.Add(missionItem);
            }

            BatchSummary = MissionBoardText.Batch(BatchMissions.Select(m =>
                new MissionBatchEntry(m.PassengerCount, m.CargoWeightLbs, m.LuggageWeightLbs, m.RewardMoney, m.EstimatedXp)));

            OnPropertyChanged(nameof(SelectedMissionBatchButtonText));
        }

        public void SetCategoryFilter(string? category)
        {
            SelectedCategoryFilter = category ?? "TODOS";
        }

        public void ResetFilters()
        {
            SelectedCategoryFilter = "TODOS";
            SearchQuery = string.Empty;
            MaxDistanceFilter = 1000.0;
            FilterOnlyCompatiblePayload = false;
            FilterOnlyFitsOnboard = false;
            FilterOnlyMyPhase = false;
            MapAirportFilterIcao = string.Empty;
        }

        public void ToggleSelectAllBatch()
        {
            var selectable = FilteredMissions.Where(m => m.IsEligibleForPilot).ToList();
            bool anyUnselected = selectable.Any(m => !m.IsSelectedForBatch);
            foreach (var m in selectable)
            {
                m.IsSelectedForBatch = anyUnselected;
            }
            UpdateBatchCount();
        }

        public async Task AcceptSelectedMissionsAsync()
        {
            var pilots = await _pilotRepository.GetAllAsync();
            var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
            if (pilot == null) return;

            var itemsToAccept = MapMissions.Where(m => m.IsSelectedForBatch).ToList();
            if (itemsToAccept.Count == 0 && SelectedMissionItem != null)
            {
                itemsToAccept.Add(SelectedMissionItem);
            }

            if (itemsToAccept.Count == 0) return;

            // Checagem de Homologação pela Fase
            var blocked = itemsToAccept.Where(i => i.Mission.RequiredPhase > pilot.CareerPhase).ToList();
            if (blocked.Count > 0)
            {
                var firstBlocked = blocked.First();
                Views.AppMessageBox.Show(
                    $"Sua empresa ({pilot.CareerPhase.GetDisplayName()}) ainda não possui homologação para realizar contratos da '{firstBlocked.Mission.RequiredPhase.GetDisplayName()}'.\n\nEvolua a fase da sua empresa para desbloquear esta operação.",
                    "Contrato Bloqueado por Homologação",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            var dgReason = DangerousGoodsRules.CheckManifest(ActiveMissions.Concat(itemsToAccept.Select(i => i.Mission)));
            if (dgReason != null)
            {
                Views.AppMessageBox.Show(
                    dgReason,
                    "Carga Perigosa",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            // Checagem de Compatibilidade da Aeronave Ativa (Prevenir absurdos operacionais: Cessna 152 com 50 pax ou Boeing 737 em fazenda)
            var activeAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
            if (activeAircraft?.AircraftType != null)
            {
                var type = activeAircraft.AircraftType;
                if (type.HasConvertibleCabin)
                {
                    var effectiveCap = CabinConversion.GetEffectiveCapacity(type.MaxPax, type.MaxPayloadLbs, activeAircraft.Configuration, hasConvertibleCabin: true);

                    if (CabinConversion.IsCargoConfiguration(activeAircraft.Configuration) && itemsToAccept.Any(m => m.PassengerCount > 0))
                    {
                        Views.AppMessageBox.Show(
                            $"A aeronave ativa ({activeAircraft.Prefix}) está configurada para CARGA (sem assentos de passageiros).\n\n" +
                            $"Para aceitar contratos com passageiros, alterne a configuração da cabine para Passageiro no Hangar.",
                            "Configuração Incompatível",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Warning);
                        return;
                    }

                    if (!CabinConversion.IsCargoConfiguration(activeAircraft.Configuration) && itemsToAccept.Any(m => m.PassengerCount == 0 && m.PayloadLbs > effectiveCap.MaxCargoLbs))
                    {
                        Views.AppMessageBox.Show(
                            $"A aeronave ativa ({activeAircraft.Prefix}) está configurada para PASSAGEIRO.\n\n" +
                            $"Contratos de carga pura estão limitados à capacidade do bagageiro ({effectiveCap.MaxCargoLbs:N0} LBS).\n" +
                            $"Para transportar cargas maiores, alterne a configuração da cabine para Carga no Hangar.",
                            "Configuração Incompatível",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Warning);
                        return;
                    }
                }

                string? local = activeAircraft.CurrentLocationICAO;
                var candidatos = ManifestScope.Split(ActiveMissions, local).OnBoard.ToList();
                var seenIds = new HashSet<Guid>(candidatos.Where(m => m.Id != Guid.Empty).Select(m => m.Id));
                foreach (var item in itemsToAccept)
                {
                    var mission = item.Mission;
                    if (!ManifestScope.IsAtAircraft(mission, local)) continue;
                    if (candidatos.Any(c => ReferenceEquals(c, mission)) || (mission.Id != Guid.Empty && !seenIds.Add(mission.Id)))
                        continue;
                    candidatos.Add(mission);
                }

                if (candidatos.Count > 0)
                {
                    string originIcao = !string.IsNullOrWhiteSpace(local) ? local : candidatos[0].OriginICAO;
                    var acceptCoords = await BriefingViewModel.LoadAirportCoordsAsync(_contextFactory, candidatos, originIcao);
                    var legs = BriefingLegPlanner.Plan(
                        candidatos,
                        originIcao,
                        icao => acceptCoords.TryGetValue(icao, out var pt) ? pt : null);
                    var limits = AircraftLoadLimits.From(type.MaxPax, type.MaxPayloadLbs, activeAircraft.Configuration, type.HasConvertibleCabin);
                    var issues = ManifestRules.CheckLegs(legs, limits);
                    var blocking = ManifestRules.Blocking(issues);
                    if (blocking.Count > 0)
                    {
                        Views.AppMessageBox.Show(
                            $"{ManifestRules.FormatWarning(blocking)}\n\nVoe a instrução separada dos contratos de passageiro ou carga.",
                            "Voo de Instrução (NO-GO)",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Error);
                        return;
                    }

                    var warnings = issues.Where(i => !i.IsBlocking).ToList();
                    if (warnings.Count > 0)
                    {
                        var capacityWarning = Views.AppMessageBox.Show(
                            $"Aviso de capacidade ({type.Model}):\n\n" +
                            $"{ManifestRules.FormatWarning(warnings)}\n\n" +
                            $"Deseja aceitar mesmo assim (ex.: voar em mais de uma ida ou trocar de aeronave)?",
                            "Alerta de Capacidade da Aeronave",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Question);

                        if (capacityWarning != System.Windows.MessageBoxResult.Yes) return;
                    }
                }
            }

            // Modal de Confirmação com detalhes
            string title = itemsToAccept.Count == 1 ? "Confirmar Contrato de Voo" : "Confirmar Contratos em Lote";
            string message = itemsToAccept.Count == 1
                ? $"Destino: {itemsToAccept[0].DestinationICAO} ({itemsToAccept[0].DestinationCity})\nDistância: {itemsToAccept[0].DistanceNM:N0} NM\nPeso: {itemsToAccept[0].PayloadLbs:N0} LBS\nRecompensa: {itemsToAccept[0].RewardMoney:C0}\n\nDeseja aceitar o contrato e prosseguir para o Briefing?"
                : $"Você selecionou {itemsToAccept.Count} contratos.\nPeso Total: {itemsToAccept.Sum(m => m.PayloadLbs):N0} LBS\nReceita Estimada: {itemsToAccept.Sum(m => m.RewardMoney):C0}\n\nDeseja aceitar todos os contratos selecionados e prosseguir para o Briefing?";

            var confirmResult = Views.AppMessageBox.Show(message, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (confirmResult != System.Windows.MessageBoxResult.Yes) return;

            foreach (var item in itemsToAccept)
            {
                var mission = item.Mission;
                if (!ActiveMissions.Contains(mission))
                {
                    // Marca o aceite antes do Add: o Add reconstrói o briefing, que só considera contratos aceitos (ManifestScope).
                    ContractLifecycle.CaptureOriginalSnapshot(mission);
                    mission.IsAccepted = true;
                    mission.PilotId = pilot.Id;
                    ActiveMissions.Add(mission);
                    AvailableMissions.Remove(mission);
                    _allMissionDisplayItems.Remove(item);
                    await StageMissionStateAsync(mission);
                }
            }

            SelectedMissionItem = null;
            SelectedMission = null;

            await _context.SaveChangesAsync();
            ApplyMissionFilters();

            // Redireciona e prepara o Briefing
            ShowBriefingCommand.Execute(null);
        }

        /// <summary>
        /// As missões do quadro vêm do contexto do MissionGenerator, não deste. Copia o estado da instância
        /// exibida para a entidade rastreada aqui; sem isso o SaveChanges deste contexto não gravava
        /// o aceite/descarregamento (o manifesto sumia ao recarregar).
        /// </summary>
        private async Task StageMissionStateAsync(Mission mission)
        {
            var db = await _context.Missions.FindAsync(mission.Id);
            if (db == null || ReferenceEquals(db, mission)) return;
            db.IsAccepted = mission.IsAccepted;
            db.PilotId = mission.PilotId;
            db.OriginICAO = mission.OriginICAO;
            db.DistanceNM = mission.DistanceNM;
            db.RewardMoney = mission.RewardMoney;
            db.ExperienceGain = mission.ExperienceGain;
            db.ProgressData = mission.ProgressData;
            db.ExpirationTime = mission.ExpirationTime;
            db.OriginalOriginICAO = mission.OriginalOriginICAO;
            db.OriginalDistanceNM = mission.OriginalDistanceNM;
            db.OriginalExperienceGain = mission.OriginalExperienceGain;
            db.RouteOrder = mission.RouteOrder;
        }

        private async void AcceptMission()
        {
            await AcceptSelectedMissionsAsync();
        }

        private FlightCareer.Domain.Parts.PartCatalog? _dispatchPartCatalog;

        private async void StartFlight()
        {
            var pilots = await _pilotRepository.GetAllAsync();
            var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
            if (pilot == null || pilot.ActiveAircraftId == null)
            {
                Views.AppMessageBox.Show("Você precisa de uma aeronave ativa para voar. Selecione uma no Hangar.", "Aeronave necessária", Views.DialogKind.Warning);
                return;
            }

            var aircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
            if (aircraft == null) return;

            // Mesma regra do status do Hangar: perda total (crash), interdição ou peça quebrada que bloqueia voo
            await using (var dispatchDb = await _contextFactory.CreateDbContextAsync())
            {
                var components = await dispatchDb.AircraftComponents.AsNoTracking().Where(c => c.PilotAircraftId == aircraft.Id).ToListAsync();
                var parts = await dispatchDb.AircraftParts.AsNoTracking().Where(p => p.PilotAircraftId == aircraft.Id).ToListAsync();
                _dispatchPartCatalog ??= FlightCareer.Domain.Parts.PartCatalog.LoadDefault();
                var block = FlightDispatchCheck.Evaluate(aircraft, components, parts, _dispatchPartCatalog);
                if (block != null)
                {
                    Views.AppMessageBox.Show(block.Message, block.Title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    return;
                }
            }

            var flightMissions = ManifestScope.Split(ActiveMissions, aircraft.CurrentLocationICAO).OnBoard.ToList();

            var prohibitedMission = flightMissions.FirstOrDefault(m => m.RequiredPhase > pilot.CareerPhase);
            if (prohibitedMission != null)
            {
                Views.AppMessageBox.Show($"Operação não homologada!\nA missão '{prohibitedMission.Title}' exige a {prohibitedMission.RequiredPhase.GetDisplayName()}, mas sua empresa opera na {pilot.CareerPhase.GetDisplayName()}.\n\nRemova a missão do manifesto ou obtenha a certificação necessária.", "Homologação Regulatória Insuficiente", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (aircraft.AircraftType?.HasConvertibleCabin == true)
            {
                if (flightMissions.Any(m => m.PassengerCount > 0) && CabinConversion.IsCargoConfiguration(aircraft.Configuration))
                {
                    Views.AppMessageBox.Show($"A aeronave {aircraft.Prefix} está configurada para CARGA (sem assentos de passageiros).\n\nPara transportar passageiros, alterne a configuração da cabine para Passageiro no Hangar.", "Configuração Incompatível", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }

                var effectiveFlightCap = CabinConversion.GetEffectiveCapacity(aircraft.AircraftType.MaxPax, aircraft.AircraftType.MaxPayloadLbs, aircraft.Configuration, hasConvertibleCabin: true);
                if (!CabinConversion.IsCargoConfiguration(aircraft.Configuration) && flightMissions.Any(m => m.PassengerCount == 0 && m.PayloadLbs > effectiveFlightCap.MaxCargoLbs))
                {
                    Views.AppMessageBox.Show($"A aeronave {aircraft.Prefix} está em configuração PASSAGEIRO e possui contrato de carga que excede o bagageiro ({effectiveFlightCap.MaxCargoLbs:N0} LBS).\n\nConverta a cabine para Carga no Hangar para transportar este volume.", "Carga Excede Capacidade de Bagagem", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
            }

            var dgFlightReason = DangerousGoodsRules.CheckManifest(flightMissions);
            if (dgFlightReason != null)
            {
                Views.AppMessageBox.Show(
                    dgFlightReason,
                    "Carga Perigosa (NO-GO)",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
                return;
            }

            if (flightMissions.Count > 0)
            {
                string flightOrigin = !string.IsNullOrWhiteSpace(aircraft.CurrentLocationICAO)
                    ? aircraft.CurrentLocationICAO
                    : flightMissions[0].OriginICAO;
                var flightCoords = await BriefingViewModel.LoadAirportCoordsAsync(_contextFactory, flightMissions, flightOrigin);
                var flightLegs = BriefingLegPlanner.Plan(
                    flightMissions,
                    flightOrigin,
                    icao => flightCoords.TryGetValue(icao, out var pt) ? pt : null);

                var orderedMissions = new List<Mission>(flightMissions.Count);
                var seenOrdered = new HashSet<Mission>(ReferenceEqualityComparer.Instance);
                foreach (var leg in flightLegs)
                {
                    if (leg.Mission != null && seenOrdered.Add(leg.Mission))
                        orderedMissions.Add(leg.Mission);

                    foreach (var d in leg.Delivered)
                    {
                        if (seenOrdered.Add(d))
                            orderedMissions.Add(d);
                    }
                }
                foreach (var remaining in flightMissions)
                {
                    if (seenOrdered.Add(remaining))
                        orderedMissions.Add(remaining);
                }
                flightMissions = orderedMissions;

                if (aircraft.AircraftType != null)
                {
                    var flightType = aircraft.AircraftType;
                    var flightLimits = AircraftLoadLimits.From(
                        flightType.MaxPax,
                        flightType.MaxPayloadLbs,
                        aircraft.Configuration,
                        flightType.HasConvertibleCabin);
                    var flightIssues = ManifestRules.CheckLegs(flightLegs, flightLimits);
                    var flightBlocking = ManifestRules.Blocking(flightIssues);
                    if (flightBlocking.Count > 0)
                    {
                        Views.AppMessageBox.Show(
                            $"{ManifestRules.FormatWarning(flightBlocking)}\n\nVoe a instrução separada dos contratos de passageiro ou carga.",
                            "Voo de Instrução (NO-GO)",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Error);
                        return;
                    }

                    var flightWarnings = flightIssues.Where(i => !i.IsBlocking).ToList();
                    if (flightWarnings.Count > 0)
                    {
                        var capacityStart = Views.AppMessageBox.Show(
                            $"{ManifestRules.FormatWarning(flightWarnings)}\n\nDeseja iniciar o voo mesmo assim?",
                            "Aviso de Capacidade",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Warning);

                        if (capacityStart != System.Windows.MessageBoxResult.Yes) return;
                    }
                }
            }

            var groundingDefects = _flightMonitor.GetGroundingDefects(aircraft.Id);
            if (groundingDefects.Count > 0)
            {
                var lista = string.Join("\n", groundingDefects.Select(d => $"• {d.Title} ({d.DetectedAtUtc.ToLocalTime():dd/MM HH:mm})"));
                Views.AppMessageBox.Show($"Voo não autorizado! A aeronave {aircraft.Prefix} tem itens inoperantes:\n\n{lista}\n\nRepare as panes na oficina do Hangar antes de iniciar ou receber por missões.", "Pane em Aberto (NO-GO)", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                return;
            }

            if (aircraft.InsuranceExpirationDate == null)
            {
                await using var insContext = await _contextFactory.CreateDbContextAsync();
                var dbAircraft = await insContext.PilotAircrafts.FindAsync(aircraft.Id);
                if (dbAircraft != null && InsurancePolicy.EnsureInitialRetaIfUnset(dbAircraft, pilot.CareerClockUtc, InsuranceRules.Default.TermDays))
                {
                    await insContext.SaveChangesAsync();
                }
                InsurancePolicy.EnsureInitialRetaIfUnset(aircraft, pilot.CareerClockUtc, InsuranceRules.Default.TermDays);
            }

            var insuranceBlock = InsurancePolicy.BlockReason(aircraft.InsuranceExpirationDate, pilot.CareerClockUtc, aircraft.Prefix);
            if (insuranceBlock != null)
            {
                Views.AppMessageBox.Show(insuranceBlock, "Seguro vencido (NO-GO)", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                return;
            }

            int groundWaitMinutes = GroundWait.MaxRemainingMinutes(flightMissions, pilot.CareerClockUtc);
            if (groundWaitMinutes > 0)
            {
                string waitIcao = !string.IsNullOrWhiteSpace(aircraft.CurrentLocationICAO)
                    ? aircraft.CurrentLocationICAO
                    : (GroundWait.LongestWait(flightMissions, pilot.CareerClockUtc)?.Mission.OriginICAO ?? "---");
                var waitChoice = Views.AppMessageBox.Show(
                    $"A equipe ainda precisa de {groundWaitMinutes} min no solo em {waitIcao}. Aguardar agora e iniciar o voo?",
                    "Espera no Solo",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Question);
                if (waitChoice != System.Windows.MessageBoxResult.Yes) return;

                var updatedClock = await _briefingViewModel.AdvanceCareerClockAsync(pilot.Id, groundWaitMinutes);
                if (updatedClock.HasValue)
                {
                    pilot.CareerClockUtc = updatedClock.Value;
                }
                else
                {
                    pilot.CareerClockUtc = CareerClock.Advance(pilot.CareerClockUtc, groundWaitMinutes / 60.0);
                    _briefingViewModel.UpdateGroundWait(pilot.CareerClockUtc);
                }
            }

            if (!_flightMonitor.StartMonitoring(pilot, aircraft, flightMissions)) return;
            SyncMonitoringState();
        }

        private async Task PromoteCompanyTierAsync()
        {
            // Carregado deste contexto (antes vinha do repositório e o SaveChanges abaixo não gravava saldo nem categoria)
            _context.ChangeTracker.Clear();
            var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Name == PilotName);
            if (pilot == null) return;

            if (pilot.CareerPhase >= CareerPhase.Phase7_InternationalAirline)
            {
                Views.AppMessageBox.Show(
                    "Parabéns! Sua companhia já atingiu a homologação máxima da aviação: Fase 7 (Companhia internacional / widebody)!\n\n" +
                    "Não há mais fases a desbloquear. Seus níveis continuam progredindo livremente pelo ganho de experiência (XP).", 
                    "Fase Máxima Atingida", 
                    System.Windows.MessageBoxButton.OK, 
                    System.Windows.MessageBoxImage.Information);
                return;
            }

            var nextPhase = (CareerPhase)((int)pilot.CareerPhase + 1);
            int reqLevel = nextPhase.GetEntryLevel();
            double reqHours = nextPhase.GetMinHours();
            double cost = nextPhase.GetPromotionCost();

            bool levelOk = pilot.Level >= reqLevel;
            bool hoursOk = TotalHours >= reqHours;
            bool balanceOk = Balance >= cost;
            bool canPromote = levelOk && hoursOk && balanceOk;

            string levelStatus = levelOk ? $"Nível {reqLevel} — ok" : $"Nível {pilot.Level}/{reqLevel}";
            string hoursStatus = hoursOk ? $"Horas {reqHours:F0} — ok" : $"Horas {TotalHours:F1}/{reqHours:F0}";
            string balanceStatus = balanceOk ? $"Homologação {cost:C0} — ok" : $"Homologação {cost:C0} (Saldo: {Balance:C0})";
            string summaryLine = $"{levelStatus} · {hoursStatus} · {balanceStatus}";

            string statusMsg = $"=== CERTIFICAÇÃO REGULATÓRIA DA EMPRESA ===\n\n" +
                               $"Fase Atual: {pilot.CareerPhase.FormatPhaseStatus(pilot.Level)}\n" +
                               $"Próxima Fase: {nextPhase.FormatPhaseStatus(reqLevel)}\n\n" +
                               $"REQUISITOS OPERACIONAIS:\n{nextPhase.GetOperationalDescription()}\n\n" +
                               $"TRÍADE DE PROGRESSÃO:\n" +
                               $"• Nível do Piloto: {pilot.Level} / {reqLevel} {(levelOk ? "[OK]" : "[PENDENTE]")}\n" +
                               $"• Horas de Voo: {TotalHours:F1}h / {reqHours:F0}h {(hoursOk ? "[OK]" : "[PENDENTE]")}\n" +
                               $"• Taxa de Homologação: {cost:C2} (Saldo: {Balance:C2}) {(balanceOk ? "[OK]" : "[PENDENTE]")}\n\n" +
                               $"Status: {summaryLine}\n\n";

            if (!canPromote)
            {
                statusMsg += "SUA EMPRESA AINDA NÃO CUMPRE TODOS OS REQUISITOS:\n";
                if (!levelOk) statusMsg += $"- Nível insuficiente. Alcance o nível {reqLevel} por meio de XP (atualmente nível {pilot.Level}).\n";
                if (!hoursOk) statusMsg += $"- Faltam {(reqHours - TotalHours):F1} horas de voo registradas no manche.\n";
                if (!balanceOk) statusMsg += $"- Capital insuficiente. Faltam {(cost - Balance):C2} em caixa para pagar a homologação regulatória.\n";

                Views.AppMessageBox.Show(statusMsg, "Progresso de Certificação", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }

            statusMsg += $"Todos os requisitos ({summaryLine}) foram atingidos!\n\nDeseja pagar a taxa de {cost:C2} e homologar sua empresa para a {nextPhase.GetDisplayName()} agora?";
            var result = Views.AppMessageBox.Show(statusMsg, "Evolução de Fase da Carreira", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (result != System.Windows.MessageBoxResult.Yes) return;

            pilot.Balance -= cost;
            pilot.CareerPhase = nextPhase;

            _context.FinancialTransactions.Add(new FinancialTransaction
            {
                Id = Guid.NewGuid(),
                PilotId = pilot.Id,
                Date = DateTime.Now,
                Category = "Certificação",
                Description = $"HOMOLOGAÇÃO REGULATÓRIA: {nextPhase.GetDisplayName()}",
                Amount = cost,
                Type = TransactionType.Expense
            });

            await _context.SaveChangesAsync();
            await InitializeForPilotAsync(pilot.Name);

            Views.AppMessageBox.Show($"HOMOLOGAÇÃO APROVADA!\n\nSua empresa agora opera oficialmente sob a: {nextPhase.GetDisplayName()}.\nNovas missões e operações comerciais foram desbloqueadas!", "Certificação Concluída", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }

        private async Task CancelFlightAsync()
        {
            var result = Views.AppMessageBox.Show(
                "ATENÇÃO: Você deseja CANCELAR o monitoramento deste voo?\n\n" +
                "Caso você já tenha iniciado a decolagem ou movido a aeronave, sua localização atual, combustível e desgaste serão SALVOS no banco de dados." +
                "\n\nContratos aceitos e escalas já voadas continuam no manifesto. Para desistir de um contrato, remova a missão do manifesto.", 
                "Confirmar Cancelamento", 
                System.Windows.MessageBoxButton.YesNo, 
                System.Windows.MessageBoxImage.Warning);

            if (result != System.Windows.MessageBoxResult.Yes) return;

            if (_simConnect.IsConnected)
            {
                await _flightMonitor.CancelMonitoringAsync(_simConnect.CurrentData);
            }
            else
            {
                _flightMonitor.StopMonitoring();
            }

            SyncMonitoringState();
            
            // Recarregar dados do piloto caso a localização tenha mudado
            await InitializeForPilotAsync(PilotName);
        }

        private void OnFlightFinished(FlightOutcome outcome)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(async () => {
                try
                {
                    SyncMonitoringState();

                    if (outcome.Success)
                    {
                        string summary = $"Recompensa: {outcome.Revenue:C2} · XP: {outcome.XP} · Missões: {outcome.CompletedMissions}";
                        string partialBlock = outcome.PartialLegMessages.Count > 0
                            ? "\n" + string.Join("\n", outcome.PartialLegMessages)
                            : string.Empty;
                        if (outcome.IncompleteReasons.Count > 0)
                        {
                            // Sem o motivo, o piloto vê $0 com qualidade alta e não sabe por quê
                            ShowFlightMessage("CONTRATO NÃO CUMPRIDO", $"{summary}{partialBlock}\n{string.Join("\n", outcome.IncompleteReasons)}\nO contrato voltou ao mercado, sem multa.", AlertKind.Warning, sticky: true);

                            // Recarregar tudo do banco (isso vai atualizar as missões ativas restantes)
                            await InitializeForPilotAsync(PilotName);
                        }
                        else
                        {
                            // Recarregar antes para saber se ainda restam contratos a bordo
                            await InitializeForPilotAsync(PilotName);

                            string title = outcome.CompletedMissions == 0 && outcome.PartialLegMessages.Count > 0
                                ? "ESCALA CONCLUÍDA"
                                : "VOO CONCLUÍDO";

                            var actions = new List<AlertAction>
                            {
                                new("Quadro local", () =>
                                {
                                    ShowMissionsCommand.Execute(null);
                                    BringMainWindowToFront();
                                })
                            };

                            if (ManifestScope.Split(ActiveMissions, CurrentAirportICAO).OnBoard.Count > 0)
                            {
                                actions.Add(new("Próxima perna", () =>
                                {
                                    ShowBriefingCommand.Execute(null);
                                    BringMainWindowToFront();
                                }));
                            }

                            ShowFlightMessage(title, $"{summary}{partialBlock}", AlertKind.Info, sticky: true, actions: actions);
                        }
                    }
                    else
                    {
                        string title = outcome.IsOffFieldLanding ? "POUSO FORA DE PISTA" : "VOO NÃO REGISTRADO";
                        ShowFlightMessage(title, outcome.Message, AlertKind.Warning, sticky: true);
                        if (outcome.IsOffFieldLanding || outcome.DistanceNM >= 0.01)
                        {
                            await InitializeForPilotAsync(PilotName);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Services.AppErrorLog.Write("MainViewModel.OnFlightFinished", ex);
                }
            });
        }

        /// <summary>
        /// Relê o saldo do banco após serviços feitos em outro contexto (Hangar). Recarrega também a entidade
        /// rastreada por este contexto, para que um SaveChanges posterior não grave um saldo antigo.
        /// </summary>
        public async Task RefreshPilotBalanceAsync()
        {
            var tracked = _context.Pilots.Local.FirstOrDefault(p => p.Name == PilotName);
            if (tracked != null)
            {
                await _context.Entry(tracked).ReloadAsync();
                Balance = tracked.Balance;
                return;
            }
            var balance = await _context.Pilots.AsNoTracking().Where(p => p.Name == PilotName).Select(p => (double?)p.Balance).FirstOrDefaultAsync();
            if (balance.HasValue) Balance = balance.Value;
        }

        /// <summary>
        /// Atualiza o estado da janela principal após serviço na oficina. Recarrega o piloto e repõe o quadro
        /// de missões se não estiver em voo; se estiver monitorando voo ou sem piloto, apenas atualiza o saldo.
        /// </summary>
        public async Task RefreshAfterWorkshopAsync()
        {
            if (_flightMonitor.IsMonitoring || string.IsNullOrEmpty(PilotName))
            {
                await RefreshPilotBalanceAsync();
                return;
            }

            await InitializeForPilotAsync(PilotName);
        }

        public async Task InitializeForPilotAsync(string pilotName, bool preserveUiState = false)
        {
            string previousAirport = CurrentAirportICAO;
            Guid? previousAircraftId = ActiveAircraftId;
            Guid? previousSelectedId = null;
            HashSet<Guid> previousBatchIds = new();
            HashSet<Guid> previousMissionIds = new();

            if (preserveUiState && System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    previousSelectedId = SelectedMissionItem?.Id;
                    previousBatchIds = _allMissionDisplayItems.Where(m => m.IsSelectedForBatch).Select(m => m.Id).ToHashSet();
                    previousMissionIds = _allMissionDisplayItems.Select(m => m.Id).ToHashSet();
                });
            }

            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            var pilot = await _context.Pilots
                .Include(p => p.Hangar)
                .ThenInclude(a => a.AircraftType)
                .FirstOrDefaultAsync(p => p.Name == pilotName);
                
            if (pilot == null) return;

            PilotName = pilot.Name;
            PilotCompanyName = pilot.CompanyName;
            Rank = pilot.Rank;
            TotalHours = pilot.TotalHours;
            Balance = pilot.Balance;
            ExperiencePoints = pilot.ExperiencePoints;
            ActiveAircraftId = pilot.ActiveAircraftId;
            CareerPhase = pilot.CareerPhase;

            // REGRA: A localização do piloto é ONDE ESTÁ O AVIÃO ATIVO
            var activeAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
            if (activeAircraft != null)
            {
                var activeType = activeAircraft.AircraftType;
                var specParts = new List<string>();
                var prefix = activeAircraft.Prefix?.Trim();
                var model = activeType?.Model?.Trim();
                if (!string.IsNullOrEmpty(prefix)) specParts.Add(prefix);
                if (!string.IsNullOrEmpty(model)) specParts.Add(model);
                if (activeType != null)
                {
                    if (activeType.MaxPayloadLbs > 0 && activeType.MaxPax > 0)
                        specParts.Add($"CAP {activeType.MaxPayloadLbs:N0} lb / {activeType.MaxPax} PAX");
                    else if (activeType.MaxPayloadLbs > 0)
                        specParts.Add($"CAP {activeType.MaxPayloadLbs:N0} lb");
                    else if (activeType.MaxPax > 0)
                        specParts.Add($"{activeType.MaxPax} PAX");

                    if (activeType.RangeNM > 0)
                        specParts.Add($"ALC {activeType.RangeNM:N0} NM");
                    if (activeType.CruiseSpeedKts > 0)
                        specParts.Add($"{activeType.CruiseSpeedKts} KT");
                }
                ActiveAircraftSpecsDisplay = specParts.Count > 0 ? string.Join(" · ", specParts) : "Sem aeronave ativa";
                ActiveAircraftRangeNm = activeType?.RangeNM ?? 0;
                _activeAircraftLimits = activeType != null
                    ? AircraftLoadLimits.From(activeType.MaxPax, activeType.MaxPayloadLbs, activeAircraft.Configuration, activeType.HasConvertibleCabin)
                    : null;

                CurrentAirportICAO = activeAircraft.CurrentLocationICAO;
                if (pilot.CurrentAirportICAO != CurrentAirportICAO)
                {
                    pilot.CurrentAirportICAO = CurrentAirportICAO;
                    await _context.SaveChangesAsync();
                }
            }
            else
            {
                ActiveAircraftSpecsDisplay = "Sem aeronave ativa";
                ActiveAircraftRangeNm = 0;
                _activeAircraftLimits = null;
                CurrentAirportICAO = pilot.CurrentAirportICAO;
            }

            // Panes abertas da aeronave ativa ficam aplicadas no simulador também fora do voo
            _flightMonitor.WatchAircraft(activeAircraft);

            OnPropertyChanged(nameof(CashDisplay));
            OnPropertyChanged(nameof(RankDisplay));
            OnPropertyChanged(nameof(XpProgress));
            OnPropertyChanged(nameof(CareerPhaseStatusDisplay));
            OnPropertyChanged(nameof(CareerPhaseDisplay));
            OnPropertyChanged(nameof(CareerPhaseBadge));
            OnPropertyChanged(nameof(CareerPhaseColor));
            OnPropertyChanged(nameof(PilotCategoryDisplay));
            OnPropertyChanged(nameof(PilotCategoryBadge));
            OnPropertyChanged(nameof(PilotCategoryColor));
            OnPropertyChanged(nameof(CompanyTierDisplay));
            OnPropertyChanged(nameof(CompanyTierBadge));
            OnPropertyChanged(nameof(CompanyTierColor));

            // Carregar missões aceitas do banco para o manifesto
            var acceptedMissions = await _context.Missions
                .Where(m => m.PilotId == pilot.Id && m.IsAccepted)
                .ToListAsync();

            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
            {
                ActiveMissions.Clear();
                foreach (var m in acceptedMissions) ActiveMissions.Add(m);
                UpdateRemainingCapacity();
            });

            if (!_flightMonitor.IsFlightActive)
            {
                await WarnUnavailableContractsAsync(acceptedMissions);
            }

            var airport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == CurrentAirportICAO);
            if (airport != null)
            {
                CurrentAirportName = airport.Name;
                AirportTier = airport.Tier;
                OnPropertyChanged(nameof(CurrentLocation));

                // Inicializar coordenadas para o mapa (caso o simulador ainda não tenha enviado)
                if (Latitude == 0 || Longitude == 0)
                {
                    Latitude = airport.Latitude;
                    Longitude = airport.Longitude;
                    OriginLat = airport.Latitude;
                    OriginLon = airport.Longitude;
                }
                
                if (_missionGenerator is MissionGenerator mg)
                {
                    mg.PayMultiplier = DifficultyEconomy.For(pilot.Difficulty).PayMultiplier;
                }

                var missions = await _missionGenerator.GenerateMissionsAsync(airport);
                var missionList = missions.ToList();

                string nextEmptyBoardText = (!airport.IsInSimulator && missionList.Count == 0)
                    ? $"{airport.ICAO} não existe mais no simulador, então não há missões saindo daqui. Use o translado para levar o avião a outro aeroporto."
                    : DefaultEmptyBoardText;
                if (System.Windows.Application.Current?.Dispatcher != null)
                    System.Windows.Application.Current.Dispatcher.Invoke(() => EmptyBoardText = nextEmptyBoardText);
                else
                    EmptyBoardText = nextEmptyBoardText;

                bool boardUnchanged = preserveUiState
                    && string.Equals(previousAirport, CurrentAirportICAO, StringComparison.OrdinalIgnoreCase)
                    && previousAircraftId == ActiveAircraftId
                    && previousMissionIds.Count > 0
                    && missionList.Count == previousMissionIds.Count
                    && missionList.All(m => previousMissionIds.Contains(m.Id));

                if (boardUnchanged)
                {
                    System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        foreach (var existing in _allMissionDisplayItems)
                        {
                            existing.CareerClockUtc = pilot.CareerClockUtc;
                        }
                    });
                }
                else
                {
                    activeAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
                    var pilotPhase = pilot.CareerPhase;

                    var destIcaos = missionList.Select(m => m.DestinationICAO).Distinct().ToList();
                    var destAirports = await _context.Airports
                        .Where(a => destIcaos.Contains(a.ICAO))
                        .ToDictionaryAsync(a => a.ICAO);

                    var displayItems = new List<MissionDisplayItem>();
                    foreach (var m in missionList)
                    {
                        destAirports.TryGetValue(m.DestinationICAO, out var dest);
                        var item = new MissionDisplayItem(m, dest, activeAircraft, pilotPhase, airport);
                        item.CareerClockUtc = pilot.CareerClockUtc;
                        if (preserveUiState && item.IsEligibleForPilot && previousBatchIds.Contains(m.Id))
                        {
                            item.IsSelectedForBatch = true;
                        }
                        item.BatchSelectionChanged += (s, sel) => UpdateBatchCount();
                        displayItems.Add(item);
                    }

                    System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        AvailableMissions.Clear();
                        foreach (var m in missionList) AvailableMissions.Add(m);

                        _allMissionDisplayItems.Clear();
                        _allMissionDisplayItems.AddRange(displayItems);
                        ApplyMissionFilters(preserveUiState ? previousSelectedId : null);
                    });

                    _ = FetchRealMetarsForMissionsAsync();
                }
            }
            else
            {
                CurrentAirportName = "AEROPORTO NÃO LOCALIZADO";
                OnPropertyChanged(nameof(CurrentLocation));
                if (System.Windows.Application.Current?.Dispatcher != null)
                    System.Windows.Application.Current.Dispatcher.Invoke(() => EmptyBoardText = DefaultEmptyBoardText);
                else
                    EmptyBoardText = DefaultEmptyBoardText;
            }

            // Atualizar dados da aeronave no briefing (para sincronizar localização/combustível)
            await RefreshBriefingAircraftAsync();
        }

        private async Task WarnUnavailableContractsAsync(IReadOnlyList<Mission> acceptedMissions)
        {
            try
            {
                if (acceptedMissions.Count == 0) return;

                var unavailable = await SimAirportAvailability.FindUnavailableContractsAsync(
                    _context,
                    acceptedMissions,
                    CurrentAirportICAO);

                var toWarn = unavailable
                    .Where(c => !_warnedUnavailableContracts.Contains(c.Mission.Id))
                    .ToList();

                if (toWarn.Count == 0) return;

                foreach (var item in toWarn)
                {
                    _warnedUnavailableContracts.Add(item.Mission.Id);
                }

                string message;
                if (toWarn.Count == 1)
                {
                    var only = toWarn[0];
                    string title = string.IsNullOrWhiteSpace(only.Mission.Title) ? "Contrato" : only.Mission.Title.Trim();
                    string icaos = string.Join(", ", only.MissingIcaos);
                    message = $"O contrato \"{title}\" envolve aeroporto fora do simulador ({icaos}). Você pode devolver sem multa.";
                }
                else
                {
                    var lines = toWarn.Select(c =>
                    {
                        string title = string.IsNullOrWhiteSpace(c.Mission.Title) ? "Contrato" : c.Mission.Title.Trim();
                        string icaos = string.Join(", ", c.MissingIcaos);
                        return $"• {title} ({icaos})";
                    });
                    message = $"{toWarn.Count} contratos envolvem aeroportos fora do simulador:\n{string.Join("\n", lines)}\nVocê pode devolver sem multa.";
                }

                var ids = toWarn.Select(c => c.Mission.Id).ToList();
                string actionLabel = toWarn.Count == 1 ? "Devolver contrato" : "Devolver contratos";
                var actions = new List<AlertAction>
                {
                    new(actionLabel, () => _ = ExecuteReturnUnavailableContractsAsync(ids))
                };

                ShowFlightMessage("AEROPORTO FORA DO SIMULADOR", message, AlertKind.Warning, sticky: true, actions: actions);
            }
            catch (Exception ex)
            {
                Services.AppErrorLog.Write("MainViewModel.WarnUnavailableContracts", ex);
            }
        }

        private async Task ExecuteReturnUnavailableContractsAsync(IReadOnlyCollection<Guid> ids)
        {
            try
            {
                await ReturnUnavailableContractsAsync(ids);
            }
            catch (Exception ex)
            {
                Services.AppErrorLog.Write("MainViewModel.ReturnUnavailableContracts", ex);
            }
        }

        private async Task ReturnUnavailableContractsAsync(IReadOnlyCollection<Guid> ids)
        {
            if (ids == null || ids.Count == 0) return;

            if (_flightMonitor.IsFlightActive)
            {
                Views.AppMessageBox.Show(
                    "Há um voo em andamento. Termine ou cancele o monitoramento do voo antes de devolver contratos.",
                    "Voo em andamento",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            string locationNote = string.IsNullOrWhiteSpace(CurrentAirportICAO)
                ? "O avião permanece onde está."
                : $"O avião fica em {CurrentAirportICAO}.";
            string confirmMessage = ids.Count == 1
                ? $"Devolver este contrato por aeroporto fora do simulador?\n\nO contrato será encerrado sem multa e sem pagamento. {locationNote}"
                : $"Devolver os {ids.Count} contratos com aeroporto fora do simulador?\n\nOs contratos serão encerrados sem multa e sem pagamento. {locationNote}";

            var confirm = Views.AppMessageBox.Show(
                confirmMessage,
                "Devolver Contrato",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);

            if (confirm != System.Windows.MessageBoxResult.Yes) return;

            int returned = 0;
            await using (var db = await _contextFactory.CreateDbContextAsync())
            {
                var pilot = await db.Pilots.AsNoTracking().FirstOrDefaultAsync(p => p.Name == PilotName);
                if (pilot == null) return;

                var idList = ids.Distinct().ToList();
                var dbMissions = await db.Missions
                    .Where(m => idList.Contains(m.Id) && m.IsAccepted && m.PilotId == pilot.Id)
                    .ToListAsync();

                if (dbMissions.Count > 0)
                {
                    var stillUnavailable = await SimAirportAvailability.FindUnavailableContractsAsync(
                        db,
                        dbMissions,
                        CurrentAirportICAO);

                    if (stillUnavailable.Count > 0)
                    {
                        foreach (var item in stillUnavailable)
                        {
                            db.Missions.Remove(item.Mission);
                            _warnedUnavailableContracts.Remove(item.Mission.Id);
                        }
                        await db.SaveChangesAsync();
                        returned = stillUnavailable.Count;
                    }
                }
            }

            await InitializeForPilotAsync(PilotName);

            string doneMsg = returned switch
            {
                0 => "Nenhum contrato foi devolvido: o aeroporto voltou ao simulador ou o contrato já não está no manifesto.",
                1 => "Contrato encerrado sem multa.",
                _ => $"{returned} contratos encerrados sem multa."
            };
            Views.AppMessageBox.Show(doneMsg, "Devolver Contrato", returned > 0 ? Views.DialogKind.Success : Views.DialogKind.Info);
        }

        public async Task FetchRealMetarsForMissionsAsync()
        {
            try
            {
                var itemsToUpdate = _allMissionDisplayItems.ToList();
                if (!itemsToUpdate.Any()) return;

                var icaos = itemsToUpdate.Select(m => m.DestinationICAO).Distinct().ToList();
                if (!string.IsNullOrEmpty(CurrentAirportICAO) && !icaos.Contains(CurrentAirportICAO))
                    icaos.Add(CurrentAirportICAO);

                var metars = await _metarService.GetMetarsAsync(icaos);

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    foreach (var item in itemsToUpdate)
                    {
                        if (metars.TryGetValue(item.DestinationICAO, out var metar))
                        {
                            item.ApplyRealMetar(metar);
                        }
                        else if (!item.IsRealMetarLoaded) // falha passageira da NOAA não apaga o METAR já mostrado
                        {
                            item.ApplyMetarUnavailable();
                        }
                    }

                    if (!string.IsNullOrEmpty(CurrentAirportICAO))
                    {
                        if (metars.TryGetValue(CurrentAirportICAO, out var originMetar))
                        {
                            OriginWeatherDisplay = $"{CurrentAirportICAO} {originMetar.FlightCategory} · {MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt)}";
                            OriginRawMetar = originMetar.RawMetar ?? string.Empty;
                            OriginQnhDisplay = originMetar.AltimeterHpa is double q ? $"{q:F0} hPa" : "—";
                            OriginWindDisplay = MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt);
                        }
                        else
                        {
                            OriginWeatherDisplay = $"{CurrentAirportICAO}: METAR indisponível";
                            OriginRawMetar = string.Empty;
                            OriginQnhDisplay = "—";
                            OriginWindDisplay = "—";
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[METAR] Falha ao buscar METARs do quadro: {ex.Message}");
            }
        }
    }
}
