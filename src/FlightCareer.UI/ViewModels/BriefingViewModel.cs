using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Enums;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Xp;
using FlightCareer.UI.Services;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GMap.NET;

namespace FlightCareer.UI.ViewModels
{
    public partial class BriefingViewModel : ObservableObject
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        private readonly SimConnectService _simConnect;
        private readonly PayloadStationReader _payloadStationReader;
        private readonly Infrastructure.Persistence.AppDbContext _context;
        private readonly IDbContextFactory<Infrastructure.Persistence.AppDbContext> _contextFactory;
        private readonly MetarService _metarService;
        private readonly List<IReadOnlyList<Mission>> _routeUnits = new();
        private readonly List<RouteFuelLeg> _routeFuelLegs = new();
        private readonly Dictionary<int, string> _refuelForbiddenContractTitleByLeg = new();
        private DateTime _lastLookup = DateTime.MinValue;
        private string _nearestAirportICAO = string.Empty;
        private string _nearestAirportMsfsIdent = string.Empty;
        private CancellationTokenSource? _weatherCts;
        private AircraftType? _activeAircraftType;

        /// <summary>Peso do galão conforme o combustível do avião ativo (Avgas 6,0 lb; Jet A 6,7 lb).</summary>
        private double FuelLbsPerGal =>
            new Domain.ValueObjects.FuelGallons(1.0).ToWeightLbs(_activeAircraftType?.FuelType ?? "Avgas");
        private string? _activeAircraftConfiguration;
        private DifficultyMode _pilotDifficulty = DifficultyMode.Medium;
        private Guid? _pilotId;
        private DateTime _pilotCareerClockUtc;
        private readonly Dictionary<string, int> _airportTiers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Runway> _longestRunways = new(StringComparer.OrdinalIgnoreCase);

        // Status de Conexão com Simulador / Debug (Exibição Superior)
        [ObservableProperty] private string _connectionModeText = "SIMULADOR DESCONECTADO";
        [ObservableProperty] private string _connectionModeColor = "#EF4444";
        [ObservableProperty] private string _connectionModeBg = "#2E1214";
        [ObservableProperty] private string _connectionModeBorder = "#EF4444";
        [ObservableProperty] private string _connectionModeIcon = "🔴";
        [ObservableProperty] private string _connectionModeDetail = "Inicie o MSFS ou habilite o Modo Debug para testar";

        // Propriedades do Simulador (SimConnect)
        [ObservableProperty] private string _aircraftTitle = "DESCONHECIDO";
        [ObservableProperty] private double _fuelQuantity;
        [ObservableProperty] private double _fuelWeightLbs;
        [ObservableProperty] private double _unusableFuelWeightLbs;
        [ObservableProperty] private double _totalWeight;
        [ObservableProperty] private double _emptyWeight;
        [ObservableProperty] private double _latitude;
        [ObservableProperty] private double _longitude;
        [ObservableProperty] private bool _isOnGround = true;
        [ObservableProperty] private double _aircraftHeading;
        [ObservableProperty] private double _altitude;
        [ObservableProperty] private double _groundSpeed;
        [ObservableProperty] private string _flightPhaseText = "SOLO / PREPARAÇÃO";
        [ObservableProperty] private string _currentLocation = "AGUARDANDO SIMULADOR...";
        [ObservableProperty] private string _nearestAirportInfo = "LOCALIZANDO...";
        
        // Propriedades da Aeronave Ativa (Hangar)
        [ObservableProperty] private string _hangarAircraftModel = "---";
        [ObservableProperty] private string _hangarAircraftPrefix = "---";
        [ObservableProperty] private string _hangarAircraftLocation = "---";
        [ObservableProperty] private double _hangarAircraftFuel;
        [ObservableProperty] private double _hangarAircraftMtow = 2500;
        [ObservableProperty] private double _hangarAircraftCruiseSpeed = 110;

        partial void OnHangarAircraftLocationChanged(string value)
        {
            _ = RebuildItineraryAndValidateAsync();
        }

        partial void OnHangarAircraftFuelChanged(double value)
        {
            UpdateSelectedLegWbAndFuel();
        }

        // Voo e Rota
        [ObservableProperty] private string _flightNumber = "---";
        [ObservableProperty] private Mission? _selectedMission;
        [ObservableProperty] private double _destLat;
        [ObservableProperty] private double _destLon;
        [ObservableProperty] private string _routeSummaryDisplay = "--- ➔ ---";
        [ObservableProperty] private double _totalRouteDistanceNM;
        [ObservableProperty] private string _totalRouteEteFormatted = "--";

        // Status e Gatekeeper (Plan vs Sim)
        [ObservableProperty] private string _weightStatusText = "AGUARDANDO DADOS";
        [ObservableProperty] private string _weightStatusColor = "#9CA3AF";
        [ObservableProperty] private double _calculatedTotalWeight;
        [ObservableProperty] private bool _canStartFlight;
        [ObservableProperty] private bool _isMonitoring;
        [ObservableProperty] private string _gatekeeperBlockedReason = string.Empty;
        [ObservableProperty] private bool _isGatekeeperAllOk;

        // Gatekeeper Consolidated Summary Badge
        [ObservableProperty] private string _gatekeeperSummaryText = "4/4 SISTEMAS CONFORMES";
        [ObservableProperty] private string _gatekeeperSummaryIcon = "🟢";
        [ObservableProperty] private string _gatekeeperSummaryBadgeBg = "#0D2B1E";
        [ObservableProperty] private string _gatekeeperSummaryBadgeBorder = "#1B4D3E";
        [ObservableProperty] private string _gatekeeperSummaryTextColor = "#00E676";

        private double _simMtowLbs;
        private AircraftWeightSpec? _lastPlanningWeights;

        /// <summary>Peso vazio e MTOW do avião do Hangar (os do simulador só quando é o mesmo avião).</summary>
        private AircraftWeightSpec PlanningWeights => AircraftWeightSpecs.ForPlanning(
            _activeAircraftType != null
                ? AircraftWeightSpecs.GetSpec(_activeAircraftType.Model, _activeAircraftType)
                : new AircraftWeightSpec(HangarAircraftMtow > 0 ? HangarAircraftMtow : 2500.0, 1400.0),
            IsAircraftMatching(AircraftTitle, HangarAircraftModel),
            EmptyWeight,
            _simMtowLbs);

        // Envelope W&B Dedicado
        [ObservableProperty] private double _towPercentage;
        public double TowMarginLbs => Math.Max(0, HangarAircraftMtow - CalculatedTotalWeight);
        public string TowEnvelopeColor => TowPercentage > 100 ? "#EF4444" : (TowPercentage > 90 ? "#FFB300" : "#00E676");
        public string TowMarginDisplay => TowPercentage > 100 ? "⚠️ SOBREPESO" : $"{TowMarginLbs:N0} LBS LIVRES";
        public string TowMarginBadgeBg => TowPercentage > 100 ? "#2E1214" : "#0D2B1E";
        public string TowMarginBadgeBorder => TowPercentage > 100 ? "#4A1C20" : "#1B4D3E";

        private void UpdateTowEnvelope()
        {
            TowPercentage = HangarAircraftMtow > 0 ? Math.Min(100.0, Math.Round((CalculatedTotalWeight / HangarAircraftMtow) * 100.0, 1)) : 0;
            OnPropertyChanged(nameof(TowMarginLbs));
            OnPropertyChanged(nameof(TowEnvelopeColor));
            OnPropertyChanged(nameof(TowMarginDisplay));
            OnPropertyChanged(nameof(TowMarginBadgeBg));
            OnPropertyChanged(nameof(TowMarginBadgeBorder));
        }

        partial void OnCalculatedTotalWeightChanged(double value)
        {
            UpdateTowEnvelope();
        }

        partial void OnHangarAircraftMtowChanged(double value)
        {
            UpdateTowEnvelope();
            UpdateSelectedLegWbAndFuel();
        }

        public string GatekeeperBadgeBg => IsGatekeeperAllOk ? "#0D2B1E" : "#2E1214";
        public string GatekeeperIcon => IsGatekeeperAllOk ? "🟢" : "🔴";

        partial void OnIsGatekeeperAllOkChanged(bool value)
        {
            OnPropertyChanged(nameof(GatekeeperBadgeBg));
            OnPropertyChanged(nameof(GatekeeperIcon));
        }

        public bool CanStartFlightOrCancel => CanStartFlight || IsMonitoring;

        partial void OnCanStartFlightChanged(bool value) => OnPropertyChanged(nameof(CanStartFlightOrCancel));
        partial void OnIsMonitoringChanged(bool value) => OnPropertyChanged(nameof(CanStartFlightOrCancel));

        // Destino final = chegada da última perna do roteiro (vale para vários contratos); sem roteiro, o da missão.
        // As pernas são montadas depois da seleção (RebuildItineraryAndValidateAsync), que avisa a mudança.
        public string FlightDestination
        {
            get
            {
                string? lastLeg = RouteLegs.LastOrDefault()?.DestinationICAO;
                if (!string.IsNullOrWhiteSpace(lastLeg)) return lastLeg;
                string? missionDest = SelectedMission?.DestinationICAO;
                return string.IsNullOrWhiteSpace(missionDest) ? "---" : missionDest;
            }
        }

        partial void OnSelectedMissionChanged(Mission? value)
        {
            OnPropertyChanged(nameof(FlightDestination));
            _ = RebuildItineraryAndValidateAsync();

            if (value != null)
            {
                _ = UpdateDestinationCoordinatesAsync(value.DestinationICAO);
            }
            else
            {
                DestLat = 0;
                DestLon = 0;
            }
        }

        // Coleções do Briefing Multi-Leg e Checklist
        public ObservableCollection<Mission> AcceptedMissions { get; }
        private List<Mission> _flightMissions = new();
        public IReadOnlyList<Mission> FlightMissions => _flightMissions;
        public ObservableCollection<BriefingContractItem> AcceptedContracts { get; } = new();
        /// <summary>Contratos aceitos cuja origem não é o aeródromo do avião: não vão no voo, mas podem ser descartados.</summary>
        public ObservableCollection<Mission> ElsewhereContracts { get; } = new();
        public ObservableCollection<FlightLegModel> RouteLegs { get; } = new();
        /// <summary>Contratos desenhados no mapa (o FlightMapControl monta os visuais).</summary>
        [ObservableProperty]
        private IReadOnlyList<Mission> _contractMissions = Array.Empty<Mission>();

        public ObservableCollection<PreFlightCheckItem> ChecklistItems { get; } = new();
        public ObservableCollection<GateItemView> GateItems { get; } = new();
        public ObservableCollection<PayloadRowModel> PayloadRows { get; } = new();
        public bool HasPayloadRows => PayloadRows.Count > 0;

        [ObservableProperty] private string _gateCounterText = "0 / 4 OK";
        /// <summary>Dica de distribuição de peso no tablet do MSFS (vazia em voo ou sem contrato).</summary>
        [ObservableProperty] private string _weightHintText = string.Empty;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasCgHint))]
        private string _cgHintText = string.Empty;
        [ObservableProperty] private string _cgHintColor = "#8B9BAE";
        public bool HasCgHint => !string.IsNullOrEmpty(CgHintText);

        // Economia e XP (rodapé EFB)
        [ObservableProperty] private string _footerGrossText = "$0";
        [ObservableProperty] private string _footerExpensesText = "$0";
        [ObservableProperty] private string _footerNetText = "$0";
        [ObservableProperty] private string _footerXpText = "≈ 0 XP";
        [ObservableProperty] private string _footerXpBestText = "até ≈ 0 XP";

        // Seleção de perna e meteorologia
        [ObservableProperty] private FlightLegModel? _selectedLeg;
        [ObservableProperty] private bool _hasManualRouteOrder;
        [ObservableProperty] private LegWeatherView? _originWeather;
        [ObservableProperty] private LegWeatherView? _destWeather;

        partial void OnSelectedLegChanged(FlightLegModel? value)
        {
            foreach (var leg in RouteLegs)
            {
                leg.IsSelected = ReferenceEquals(leg, value);
            }

            UpdateSelectedLegWbAndFuel();
            _ = LoadLegWeatherAsync(value);
        }

        [RelayCommand]
        private void SelectLeg(FlightLegModel? leg)
        {
            if (leg != null)
            {
                SelectedLeg = leg;
            }
        }

        [RelayCommand]
        private Task MoveLegUnitUpAsync(FlightLegModel? leg) => MoveRouteUnitAsync(leg, -1);

        [RelayCommand]
        private Task MoveLegUnitDownAsync(FlightLegModel? leg) => MoveRouteUnitAsync(leg, +1);

        private async Task MoveRouteUnitAsync(FlightLegModel? leg, int delta)
        {
            if (leg == null || !leg.CanReorder || leg.RouteUnitIndex < 0)
                return;

            int fromIndex = leg.RouteUnitIndex;
            int toIndex = fromIndex + delta;
            if (toIndex < 0 || toIndex >= _routeUnits.Count)
                return;

            var reorderedUnits = _routeUnits.ToList();
            (reorderedUnits[fromIndex], reorderedUnits[toIndex]) = (reorderedUnits[toIndex], reorderedUnits[fromIndex]);

            var updates = new Dictionary<Guid, int?>();
            int order = 1;
            foreach (var unit in reorderedUnits)
            {
                foreach (var mission in unit)
                {
                    mission.RouteOrder = order;
                    if (mission.Id != Guid.Empty)
                    {
                        updates[mission.Id] = order;
                    }
                    order++;
                }
            }

            await SaveRouteOrdersAsync(updates);
            await RebuildItineraryAndValidateAsync();
        }

        [RelayCommand]
        private async Task ResetRouteOrderAsync()
        {
            if (!_flightMissions.Any())
                return;

            var updates = new Dictionary<Guid, int?>();
            foreach (var mission in _flightMissions)
            {
                mission.RouteOrder = null;
                if (mission.Id != Guid.Empty)
                {
                    updates[mission.Id] = null;
                }
            }

            await SaveRouteOrdersAsync(updates);
            await RebuildItineraryAndValidateAsync();
        }

        private async Task SaveRouteOrdersAsync(Dictionary<Guid, int?> updates)
        {
            if (updates.Count == 0)
                return;

            try
            {
                var ids = updates.Keys.ToList();
                await using var db = await _contextFactory.CreateDbContextAsync();
                var dbMissions = await db.Missions
                    .Where(m => ids.Contains(m.Id))
                    .ToListAsync();

                foreach (var dbMission in dbMissions)
                {
                    if (updates.TryGetValue(dbMission.Id, out var newOrder))
                    {
                        dbMission.RouteOrder = newOrder;
                    }
                }

                await db.SaveChangesAsync();

                foreach (var entry in _context.ChangeTracker.Entries<Mission>())
                {
                    if (updates.TryGetValue(entry.Entity.Id, out var newOrder))
                    {
                        entry.Entity.RouteOrder = newOrder;
                        entry.Property(m => m.RouteOrder).IsModified = false;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao gravar RouteOrder: {ex.Message}");
            }
        }

        internal static async Task<Dictionary<string, GeoPoint>> LoadAirportCoordsAsync(
            IDbContextFactory<Infrastructure.Persistence.AppDbContext> contextFactory,
            IEnumerable<Mission> missions,
            string? originIcao)
        {
            var icaos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(originIcao))
            {
                icaos.Add(originIcao.Trim().ToUpperInvariant());
            }

            foreach (var m in missions)
            {
                if (m == null) continue;

                if (!string.IsNullOrWhiteSpace(m.OriginICAO))
                    icaos.Add(m.OriginICAO.Trim().ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(m.DestinationICAO))
                    icaos.Add(m.DestinationICAO.Trim().ToUpperInvariant());

                foreach (var stop in BriefingLegPlanner.ReadStops(m))
                {
                    if (!string.IsNullOrWhiteSpace(stop.Icao))
                        icaos.Add(stop.Icao.Trim().ToUpperInvariant());
                }
            }

            var result = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase);
            if (icaos.Count == 0)
                return result;

            var icaoList = icaos.ToList();
            await using var db = await contextFactory.CreateDbContextAsync();
            var rows = await db.Airports.AsNoTracking()
                .Where(a => icaoList.Contains(a.ICAO))
                .Select(a => new { a.ICAO, a.Latitude, a.Longitude })
                .ToListAsync();

            foreach (var row in rows)
            {
                if (!string.IsNullOrWhiteSpace(row.ICAO))
                {
                    result[row.ICAO] = new GeoPoint(row.Latitude, row.Longitude);
                }
            }

            return result;
        }

        // W&B da perna selecionada e combustível (somente leitura)
        [ObservableProperty] private string _wbLegTitle = "Nenhuma perna selecionada";
        [ObservableProperty] private double _wbTowLbs;
        [ObservableProperty] private double _wbMtowPercent;
        [ObservableProperty] private double _wbOewLbs;
        [ObservableProperty] private double _wbPayloadLbs;
        [ObservableProperty] private double _wbFuelLbs;
        [ObservableProperty] private double _wbOewFraction;
        [ObservableProperty] private double _wbPayloadFraction;
        [ObservableProperty] private double _wbFuelFraction;
        [ObservableProperty] private bool _wbEnvelopeOk = true;
        [ObservableProperty] private string _wbEnvelopeText = "DENTRO DO ENVELOPE";
        [ObservableProperty] private string _fuelOnboardText = "0 lbs (0 gal)";
        [ObservableProperty] private string _fuelTypeText = "Avgas";
        [ObservableProperty] private double _fuelTankFraction;
        [ObservableProperty] private string _enduranceText = "00h 00m";
        [ObservableProperty] private string _rangeText = "0 NM";
        [ObservableProperty] private string _fuelCostText = "$0";
        [ObservableProperty] private string _fuelRangeWarning = string.Empty;
        [ObservableProperty] private string _routeFuelSummaryText = string.Empty;
        [ObservableProperty] private string _routeRefuelText = string.Empty;
        [ObservableProperty] private string _routeRefuelWarning = string.Empty;
        [ObservableProperty] private bool _routeRefuelNeeded;
        [ObservableProperty] private string _elsewhereContractsWarning = string.Empty;
        [ObservableProperty] private string _capacityWarning = string.Empty;
        [ObservableProperty] private string _groundWaitText = string.Empty;
        [ObservableProperty] private int _groundWaitMinutes;

        partial void OnElsewhereContractsWarningChanged(string value)
        {
            OnPropertyChanged(nameof(HasElsewhereContractsWarning));
            OnPropertyChanged(nameof(ShowNoContractsHint));
        }

        partial void OnCapacityWarningChanged(string value)
        {
            OnPropertyChanged(nameof(HasCapacityWarning));
        }

        partial void OnGroundWaitMinutesChanged(int value)
        {
            OnPropertyChanged(nameof(HasGroundWait));
            OnPropertyChanged(nameof(GroundWaitButtonText));
        }

        // Cabeçalho da aeronave ativa (acima do W&B).
        [ObservableProperty] private string _activeSpecOewText = "—";
        [ObservableProperty] private string _activeSpecMtowText = "—";
        [ObservableProperty] private string _activeSpecMaxFuelText = "—";
        [ObservableProperty] private string _activeSpecCruiseText = "—";

        public double WbRemainderFraction => Math.Max(0.0, 1.0 - (WbOewFraction + WbPayloadFraction + WbFuelFraction));
        public double FuelTankRemainderFraction => Math.Max(0.0, 1.0 - FuelTankFraction);
        public bool HasFuelRangeWarning => !string.IsNullOrWhiteSpace(FuelRangeWarning);
        public bool HasRouteFuelInfo => !string.IsNullOrWhiteSpace(RouteFuelSummaryText);
        public bool HasRouteRefuelWarning => !string.IsNullOrWhiteSpace(RouteRefuelWarning);
        public bool HasElsewhereContractsWarning => !string.IsNullOrWhiteSpace(ElsewhereContractsWarning);
        public bool HasCapacityWarning => !string.IsNullOrWhiteSpace(CapacityWarning);
        public bool HasGroundWait => GroundWaitMinutes > 0;
        public string GroundWaitButtonText => GroundWaitMinutes > 0 ? $"Aguardar {GroundWaitMinutes} min" : "Aguardar";
        public string WbLegPrefix => SelectedLeg != null ? "Cálculo para " : "Nenhuma perna selecionada";
        public string WbLegRouteHighlight => SelectedLeg != null ? $"LEG {SelectedLeg.LegNumber} ({SelectedLeg.OriginICAO} ➔ {SelectedLeg.DestinationICAO})" : string.Empty;

        public double TotalManifestWeight => _flightMissions.Sum(m => m.PayloadLbs) + 170; // +170 lbs Piloto
        public int TotalPaxCount => _flightMissions.Sum(m => m.PassengerCount);
        public double TotalCargoWeight => _flightMissions.Sum(m => m.CargoWeightLbs + m.LuggageWeightLbs);
        public double TotalSeatsWeight => (TotalPaxCount + 1) * 170.0;
        public int TotalOccupantsCount => TotalPaxCount + 1;
        public bool HasAcceptedMissions => _flightMissions.Any();
        /// <summary>"Nenhum contrato aceito" só quando não há aceitos em lugar nenhum (com aceitos em outro aeródromo, vale o aviso amarelo).</summary>
        public bool ShowNoContractsHint => !HasAcceptedMissions && !HasElsewhereContractsWarning;

        public BriefingViewModel(SimConnectService simConnect, 
            ObservableCollection<Mission> activeMissions,
            Infrastructure.Persistence.AppDbContext context,
            IDbContextFactory<Infrastructure.Persistence.AppDbContext> contextFactory,
            MetarService metarService)
        {
            _simConnect = simConnect;
            _payloadStationReader = new PayloadStationReader(_simConnect);
            // Os pesos já são revalidados a cada segundo pela telemetria (OnDataReceived); aqui só a troca de avião ou de CG no solo.
            _payloadStationReader.Updated += () =>
                System.Windows.Application.Current?.Dispatcher?.Invoke(() => { if (!IsMonitoring) ValidatePreFlightConditions(); });
            _context = context;
            _contextFactory = contextFactory;
            _metarService = metarService;
            AcceptedMissions = activeMissions;

            AcceptedMissions.CollectionChanged += (s, e) => 
            {
                OnPropertyChanged(nameof(TotalManifestWeight));
                OnPropertyChanged(nameof(TotalPaxCount));
                OnPropertyChanged(nameof(TotalCargoWeight));
                OnPropertyChanged(nameof(TotalSeatsWeight));
                OnPropertyChanged(nameof(TotalOccupantsCount));
                OnPropertyChanged(nameof(HasAcceptedMissions));
                OnPropertyChanged(nameof(ShowNoContractsHint));
                _ = RebuildItineraryAndValidateAsync();
            };

            // Atualização contínua de telemetria
            _simConnect.OnDataReceived += (s, data) =>
            {
                System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                {
                    AircraftTitle = data.Title;
                    var weight = _simConnect.CurrentWeightState;
                    bool hasWeight = _simConnect.HasWeightState;
                    double fuelWeightPerGal = data.FuelWeightPerGallon > 0 ? data.FuelWeightPerGallon : FuelLbsPerGal;
                    UnusableFuelWeightLbs = Math.Round(data.UnusableFuelGallons * fuelWeightPerGal, 1);
                    FuelQuantity = Math.Round(SimLoadMath.TotalFuelGallons(
                        hasWeight ? weight.FuelTotalGallonsEx1 : 0.0,
                        data.FuelTotalGallons,
                        data.UnusableFuelGallons), 1);
                    FuelWeightLbs = Math.Round(SimLoadMath.TotalFuelLbs(
                        hasWeight ? weight.FuelTotalWeightEx1 : 0.0,
                        data.FuelWeightLbs,
                        data.UnusableFuelGallons,
                        fuelWeightPerGal), 1);
                    TotalWeight = data.TotalWeightLbs;
                    EmptyWeight = data.EmptyWeightLbs;
                    Latitude = data.Latitude;
                    Longitude = data.Longitude;
                    IsOnGround = data.IsOnGround;
                    AircraftHeading = data.PlaneHeading;
                    Altitude = data.Altitude;
                    GroundSpeed = data.GroundSpeed;
                    CurrentLocation = $"{data.Latitude:F4}, {data.Longitude:F4}";

                    _simMtowLbs = data.MaxGrossWeightLbs;
                    bool sameAircraft = IsAircraftMatching(AircraftTitle, HangarAircraftModel);
                    var planning = PlanningWeights;
                    HangarAircraftMtow = planning.MtowLbs;

                    double plannedFuelLbs = sameAircraft ? FuelWeightLbs : HangarAircraftFuel * FuelLbsPerGal;
                    CalculatedTotalWeight = TotalManifestWeight + plannedFuelLbs + planning.EmptyWeightLbs;

                    // O aviso de MTOW é montado com as pernas: refaz quando os pesos mudam.
                    if (planning != _lastPlanningWeights && !IsMonitoring)
                    {
                        _lastPlanningWeights = planning;
                        _ = RebuildItineraryAndValidateAsync();
                    }
                    UpdateConnectionStatus();
                    ValidatePreFlightConditions();

                    if ((DateTime.Now - _lastLookup).TotalSeconds > 8)
                    {
                        _ = UpdateNearestAirportAsync(data.Latitude, data.Longitude);
                        _lastLookup = DateTime.Now;
                    }
                });
            };

            // Handlers para conexão / desconexão imediata
            _simConnect.OnConnected += (s, e) =>
            {
                System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                {
                    UpdateConnectionStatus();
                    ValidatePreFlightConditions();
                });
            };

            _simConnect.OnDisconnected += (s, e) =>
            {
                System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                {
                    UpdateConnectionStatus();
                    ValidatePreFlightConditions();
                });
            };

            // Iniciar com checklist padrão e status de conexão inicial
            InitializeChecklistItems();
            UpdateConnectionStatus();
            UpdateTowEnvelope();
            ValidatePreFlightConditions();
            UpdateSelectedLegWbAndFuel();
        }

        public void UpdateConnectionStatus()
        {
            if (_simConnect.DebugMode)
            {
                ConnectionModeText = "MODO DEBUG / TESTE ATIVO";
                ConnectionModeColor = "#00E5FF";
                ConnectionModeBg = "#0B2533";
                ConnectionModeBorder = "#00E5FF";
                ConnectionModeIcon = "⚡";
                ConnectionModeDetail = "Telemetria artificial simulada via painel de Depuração";
            }
            else if (_simConnect.IsConnected)
            {
                ConnectionModeText = "SIMULADOR CONECTADO";
                ConnectionModeColor = "#00E676";
                ConnectionModeBg = "#0D2B1E";
                ConnectionModeBorder = "#00E676";
                ConnectionModeIcon = "🟢";
                ConnectionModeDetail = "SimConnect SDK sincronizado em tempo real";
            }
            else
            {
                ConnectionModeText = "SIMULADOR DESCONECTADO";
                ConnectionModeColor = "#EF4444";
                ConnectionModeBg = "#2E1214";
                ConnectionModeBorder = "#EF4444";
                ConnectionModeIcon = "🔴";
                ConnectionModeDetail = "Inicie o simulador MSFS ou ative o painel Debug";
            }
        }

        private void InitializeChecklistItems()
        {
            if (ChecklistItems.Count == 0)
            {
                ChecklistItems.Add(new PreFlightCheckItem { ItemIcon = "✈", ParameterName = "MODELO DA AERONAVE", SoftwareValue = "Aguardando Hangar...", SimStatusValue = "Aguardando Simulador...", IsOk = false });
                ChecklistItems.Add(new PreFlightCheckItem { ItemIcon = "📍", ParameterName = "LOCALIZAÇÃO / RAMPA", SoftwareValue = "Aguardando Base...", SimStatusValue = "Aguardando GPS...", IsOk = false });
                ChecklistItems.Add(new PreFlightCheckItem { ItemIcon = "👥", ParameterName = "PAYLOAD & PASSAGEIROS", SoftwareValue = "Aguardando Manifesto...", SimStatusValue = "Aguardando W&B...", IsOk = false });
                ChecklistItems.Add(new PreFlightCheckItem { ItemIcon = "⛽", ParameterName = "COMBUSTÍVEL NOS TANQUES", SoftwareValue = "Aguardando Dados...", SimStatusValue = "Aguardando Tanques...", IsOk = false });
            }
        }

        public async System.Threading.Tasks.Task RebuildItineraryAndValidateAsync()
        {
            try
            {
                int? previousLegNumber = SelectedLeg?.LegNumber;
                var expandedByMissionId = AcceptedContracts.ToDictionary(c => c.Mission.Id, c => c.IsExpanded);
                RouteLegs.Clear();
                _routeFuelLegs.Clear();
                _refuelForbiddenContractTitleByLeg.Clear();
                AcceptedContracts.Clear();
                _airportTiers.Clear();

                await LoadPilotAndAircraftContextAsync();

                bool localConhecido = !string.IsNullOrWhiteSpace(HangarAircraftLocation) && HangarAircraftLocation != "---";
                string originIcao = localConhecido
                    ? HangarAircraftLocation
                    : (AcceptedMissions.FirstOrDefault()?.OriginICAO ?? "SBJD");

                var split = ManifestScope.Split(AcceptedMissions, localConhecido ? HangarAircraftLocation : null);
                _flightMissions = split.OnBoard.ToList();
                ElsewhereContractsWarning = ManifestScope.ElsewhereWarning(split.Elsewhere);
                ElsewhereContracts.Clear();
                foreach (var mission in split.Elsewhere) ElsewhereContracts.Add(mission);
                UpdateGroundWait(_pilotCareerClockUtc);
                OnPropertyChanged(nameof(FlightMissions));
                OnPropertyChanged(nameof(TotalManifestWeight));
                OnPropertyChanged(nameof(TotalPaxCount));
                OnPropertyChanged(nameof(TotalCargoWeight));
                OnPropertyChanged(nameof(TotalSeatsWeight));
                OnPropertyChanged(nameof(TotalOccupantsCount));
                OnPropertyChanged(nameof(HasAcceptedMissions));
                OnPropertyChanged(nameof(ShowNoContractsHint));

                ContractMissions = _flightMissions.Any()
                    ? _flightMissions.ToList()
                    : (SelectedMission != null ? new[] { SelectedMission } : Array.Empty<Mission>());

                if (!string.IsNullOrWhiteSpace(originIcao) && originIcao != "---")
                {
                    var originApt = await _context.Airports.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.ICAO == originIcao);
                    if (originApt != null)
                    {
                        _airportTiers[originIcao] = originApt.Tier;
                    }
                }

                if (!_flightMissions.Any())
                {
                    _routeUnits.Clear();
                    HasManualRouteOrder = false;
                    RouteSummaryDisplay = $"{originIcao} ➔ (SEM MISSÕES)";
                    TotalRouteDistanceNM = 0;
                    TotalRouteEteFormatted = "--";
                    FooterGrossText = "$0";
                    FooterExpensesText = "$0";
                    FooterNetText = "$0";
                    FooterXpText = "≈ 0 XP";
                    FooterXpBestText = "até ≈ 0 XP";
                    CapacityWarning = string.Empty;
                    _longestRunways.Clear();
                    SelectedLeg = null;
                    UpdateSelectedLegWbAndFuel();
                    OriginWeather = null;
                    DestWeather = null;
                    ValidatePreFlightConditions();
                    return;
                }

                // Construção sequencial das pernas (Multi-Leg, TGL, Voo Local e Escalas) com ordenação de rota
                HasManualRouteOrder = _flightMissions.Any(m => m.RouteOrder.HasValue);
                var airportCoords = await LoadAirportCoordsAsync(_contextFactory, _flightMissions, originIcao);
                var legPlans = BriefingLegPlanner.Plan(
                    _flightMissions,
                    originIcao,
                    icao => airportCoords.TryGetValue(icao, out var pt) ? pt : null);

                _routeUnits.Clear();
                var closingLegToUnitIndex = new Dictionary<int, int>();
                var currentUnitMissions = new List<Mission>();
                var seenUnitMissions = new HashSet<Mission>(ReferenceEqualityComparer.Instance);
                for (int i = 0; i < legPlans.Count; i++)
                {
                    var p = legPlans[i];
                    if (p.Kind == BriefingLegKind.TouchAndGo || p.Kind == BriefingLegKind.Local)
                        continue;

                    if (p.Mission != null && seenUnitMissions.Add(p.Mission))
                        currentUnitMissions.Add(p.Mission);

                    foreach (var d in p.Delivered)
                    {
                        if (seenUnitMissions.Add(d))
                            currentUnitMissions.Add(d);
                    }

                    if (p.Kind == BriefingLegKind.Navigation && p.IsFinalLegOfMission && currentUnitMissions.Count > 0)
                    {
                        int unitIdx = _routeUnits.Count;
                        _routeUnits.Add(currentUnitMissions.ToList());
                        closingLegToUnitIndex[i] = unitIdx;
                        currentUnitMissions.Clear();
                        seenUnitMissions.Clear();
                    }
                }
                if (currentUnitMissions.Count > 0 && legPlans.Count > 0)
                {
                    int unitIdx = _routeUnits.Count;
                    _routeUnits.Add(currentUnitMissions.ToList());
                    closingLegToUnitIndex[legPlans.Count - 1] = unitIdx;
                }

                // Montar lista de pontos para o sumário de rota
                var summaryHops = new List<string>();
                double totalDistance = 0;
                int legIndex = 1;
                var missionsWithCoordinates = new HashSet<Mission>();
                var missionCoordsById = new Dictionary<Guid, IReadOnlyList<Domain.Missions.MissionCoordinatePoint>>();
                var missionInfoCardById = new Dictionary<Guid, MissionInfoCard>();
                var airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var landings = new List<BriefingLandingInput>();
                async System.Threading.Tasks.Task<string> GetAirportNameAsync(string? icao)
                {
                    if (string.IsNullOrWhiteSpace(icao)) return string.Empty;
                    string key = icao.Trim();
                    if (airportNames.TryGetValue(key, out var cached)) return cached;
                    string name = await _context.Airports
                        .Where(a => a.ICAO == key)
                        .Select(a => a.Name)
                        .FirstOrDefaultAsync() ?? string.Empty;
                    airportNames[key] = name;
                    return name;
                }

                for (int i = 0; i < legPlans.Count; i++)
                {
                    var plan = legPlans[i];
                    var aptOrigin = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == plan.From);
                    var aptDest = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == plan.To);
                    if (aptOrigin != null) _airportTiers[plan.From] = aptOrigin.Tier;
                    if (aptDest != null) _airportTiers[plan.To] = aptDest.Tier;

                    double originLat = aptOrigin?.Latitude ?? 0;
                    double originLon = aptOrigin?.Longitude ?? 0;
                    double destLat = aptDest?.Latitude ?? plan.ToLat ?? aptOrigin?.Latitude ?? 0;
                    double destLon = aptDest?.Longitude ?? plan.ToLon ?? aptOrigin?.Longitude ?? 0;

                    double dist = 40.0;
                    if (plan.Kind == BriefingLegKind.TouchAndGo || plan.Kind == BriefingLegKind.Local || plan.From == plan.To)
                    {
                        dist = (plan.Mission != null && plan.Mission.DistanceNM > 0) ? plan.Mission.DistanceNM : 10.0;
                    }
                    else if (aptOrigin != null && (aptDest != null || (plan.ToLat.HasValue && plan.ToLon.HasValue)))
                    {
                        dist = Math.Round(Domain.Utils.LocationUtils.CalculateDistance(originLat, originLon, destLat, destLon), 0);
                        if (dist <= 0) dist = (plan.Mission != null && plan.Mission.DistanceNM > 0) ? plan.Mission.DistanceNM : 40.0;
                    }
                    else if (plan.Mission != null && plan.Mission.DistanceNM > 0)
                    {
                        dist = plan.Mission.DistanceNM;
                    }

                    totalDistance += dist;

                    var blockingContract = RouteFuelPlanner.FindNoRefuelContractAtDeparture(legPlans, i);
                    bool refuelForbidden = blockingContract != null;
                    _routeFuelLegs.Add(new RouteFuelLeg(plan.From, plan.To, dist, refuelForbidden));
                    if (blockingContract != null)
                    {
                        _refuelForbiddenContractTitleByLeg[i] = !string.IsNullOrWhiteSpace(blockingContract.Title)
                            ? blockingContract.Title.Trim()
                            : "multi-escala";
                    }

                    // Formatar sumário da rota
                    if (i == 0)
                    {
                        if (plan.Kind == BriefingLegKind.TouchAndGo)
                            summaryHops.Add($"{plan.From} ({Domain.Missions.LocalLegSummary.RouteTag(plan.Mission)})");
                        else if (plan.Kind == BriefingLegKind.Local)
                            summaryHops.Add($"{plan.From} (LOCAL)");
                        else
                            summaryHops.Add(plan.From);
                    }
                    if (plan.Kind == BriefingLegKind.ContractStop || plan.Kind == BriefingLegKind.Navigation)
                    {
                        if (!summaryHops.Any() || summaryHops.Last() != plan.To)
                        {
                            summaryHops.Add(plan.To);
                        }
                    }

                    // Ações e carga nesta perna
                    string actionText;
                    int onboardPax = plan.Onboard.Sum(m => m.PassengerCount);
                    double onboardCargo = plan.Onboard.Sum(m => m.CargoWeightLbs + m.LuggageWeightLbs);
                    int deliveredPax = plan.Delivered.Sum(m => m.PassengerCount);
                    double deliveredCargo = plan.Delivered.Sum(m => m.CargoWeightLbs);
                    double deliveredLuggage = plan.Delivered.Sum(m => m.LuggageWeightLbs);
                    decimal reward = plan.Delivered.Sum(m => (decimal)m.RewardMoney);
                    string fallbackTitle = "Escala Técnica / Translado";

                    if (plan.Kind == BriefingLegKind.TouchAndGo)
                    {
                        actionText = Domain.Missions.LocalLegSummary.TglAction(plan.Mission, plan.To);
                        fallbackTitle = "Instrução Local / TGL";
                    }
                    else if (plan.Kind == BriefingLegKind.Local)
                    {
                        actionText = $"↳ Voo local com retorno a {plan.To}";
                        fallbackTitle = "Voo Local";
                    }
                    else if (plan.Kind == BriefingLegKind.ContractStop)
                    {
                        actionText = plan.StopMode == "touch_and_go"
                            ? $"↳ Toque e arremetida em {plan.To} (escala do contrato)"
                            : $"↳ Pouso completo em {plan.To} (escala do contrato)";
                    }
                    else
                    {
                        // Navigation
                        string loadText = MissionInfoCardBuilder.Load(deliveredCargo, deliveredLuggage, null);
                        if (deliveredPax > 0)
                            actionText = $"↳ Desembarque em {plan.To}: {deliveredPax} PAX · {loadText}";
                        else if (deliveredCargo > 0)
                            actionText = $"↳ Entrega em {plan.To} · {loadText}";
                        else if (plan.Delivered.Count > 0)
                            actionText = $"↳ Chegada em {plan.To} · {loadText}";
                        else
                            actionText = $"↳ Escala técnica / Trânsito em {plan.To}";
                    }

                    double legPayload = (onboardPax * 170.0) + onboardCargo + 170.0; // +170 lbs Piloto

                    var weights = PlanningWeights;
                    double emptyW = weights.EmptyWeightLbs;
                    double fuelW = HangarAircraftFuel > 0 ? (HangarAircraftFuel * FuelLbsPerGal) : 0.0;
                    double tow = emptyW + fuelW + legPayload;
                    double mtow = weights.MtowLbs;
                    double mtowPct = Math.Round((tow / mtow) * 100.0, 1);

                    landings.Add(new BriefingLandingInput(
                        aptDest?.Tier ?? 4,
                        plan.To,
                        mtow,
                        deliveredPax,
                        plan.Delivered.Count > 0));

                    double speed = HangarAircraftCruiseSpeed > 0 ? HangarAircraftCruiseSpeed : 110.0;
                    double legMinutes = Math.Round((dist / speed) * 60.0);
                    int lh = (int)legMinutes / 60;
                    int lm = (int)legMinutes % 60;
                    string legEte = lh > 0 ? $"{lh}h {lm:D2}m" : $"{lm} min";

                    IReadOnlyList<Domain.Missions.MissionCoordinatePoint> legCoords = Array.Empty<Domain.Missions.MissionCoordinatePoint>();
                    MissionInfoCard? infoCard = null;
                    var legMissions = plan.Delivered.Count > 0
                        ? plan.Delivered
                        : (plan.Mission != null ? new[] { plan.Mission } : Array.Empty<Mission>());
                    var combinedCoords = new List<Domain.Missions.MissionCoordinatePoint>();

                    foreach (var legMission in legMissions)
                    {
                        if (missionsWithCoordinates.Add(legMission))
                        {
                            var coords = Domain.Missions.MissionCoordinates.For(legMission);
                            string nomeOrigem = await GetAirportNameAsync(legMission.OriginICAO);
                            string nomeDestino = await GetAirportNameAsync(legMission.DestinationICAO);
                            var card = MissionInfoCardBuilder.Build(
                                legMission,
                                HangarAircraftPrefix,
                                HangarAircraftModel,
                                HangarAircraftCruiseSpeed,
                                nomeOrigem,
                                nomeDestino);
                            missionCoordsById[legMission.Id] = coords;
                            missionInfoCardById[legMission.Id] = card;
                            combinedCoords.AddRange(coords);

                            if (ReferenceEquals(legMission, plan.Mission) || infoCard == null)
                            {
                                infoCard = card;
                            }
                        }
                    }

                    if (combinedCoords.Count > 0)
                    {
                        legCoords = combinedCoords;
                    }

                    string missionTitle = plan.Delivered.Count > 1
                        ? $"{plan.Delivered.Count} contratos"
                        : (plan.Mission?.Title ?? fallbackTitle);

                    bool isClosingUnitLeg = closingLegToUnitIndex.TryGetValue(i, out int unitIndex);
                    bool canReorder = isClosingUnitLeg && _routeUnits.Count > 1;

                    RouteLegs.Add(new FlightLegModel
                    {
                        LegNumber = legIndex++,
                        OriginICAO = plan.From,
                        DestinationICAO = plan.To,
                        AssociatedMission = plan.Mission,
                        MissionTitle = missionTitle,
                        RewardMoney = reward,
                        CoordinatePoints = legCoords,
                        InfoCard = infoCard,
                        OriginMsfsIdent = aptOrigin?.MsfsIdent ?? plan.From,
                        DestinationMsfsIdent = aptDest?.MsfsIdent ?? plan.To,
                        OriginLat = originLat,
                        OriginLon = originLon,
                        DestLat = destLat,
                        DestLon = destLon,
                        IsTglOrLocal = plan.Kind == BriefingLegKind.TouchAndGo,
                        IsLocal = plan.Kind == BriefingLegKind.Local,
                        HasOverflyArea = Domain.Missions.LocalLegSummary.HasOverflyArea(plan.Mission),
                        DistanceNM = dist,
                        OnboardPax = onboardPax,
                        OnboardCargoLbs = onboardCargo,
                        LegPayloadLbs = legPayload,
                        TakeoffWeightLbs = tow,
                        AircraftMtowLbs = mtow,
                        MtowPercent = mtowPct,
                        IsOverweight = mtowPct > 100.0,
                        ActionSummary = actionText,
                        EteFormatted = legEte,
                        RouteUnitIndex = isClosingUnitLeg ? unitIndex : -1,
                        CanReorder = canReorder,
                        CanMoveUp = canReorder && unitIndex > 0,
                        CanMoveDown = canReorder && unitIndex < _routeUnits.Count - 1
                    });
                }

                if (_activeAircraftType != null)
                {
                    var loadLimits = AircraftLoadLimits.From(
                        _activeAircraftType.MaxPax,
                        _activeAircraftType.MaxPayloadLbs,
                        _activeAircraftConfiguration,
                        _activeAircraftType.HasConvertibleCabin);
                    var capacityIssues = new List<ManifestIssue>(ManifestRules.CheckLegs(legPlans, loadLimits));
                    foreach (var leg in RouteLegs)
                    {
                        if (leg.IsOverweight)
                        {
                            capacityIssues.Add(ManifestRules.MtowIssue(
                                leg.LegNumber,
                                leg.OriginICAO,
                                leg.DestinationICAO,
                                leg.TakeoffWeightLbs,
                                leg.AircraftMtowLbs));
                        }
                    }
                    CapacityWarning = ManifestRules.FormatWarning(capacityIssues);
                }
                else
                {
                    CapacityWarning = string.Empty;
                }

                RouteSummaryDisplay = summaryHops.Any() ? string.Join(" ➔ ", summaryHops) : $"{originIcao} ➔ (SEM ROTA)";
                TotalRouteDistanceNM = totalDistance;
                OnPropertyChanged(nameof(FlightDestination));

                double totalSpeed = HangarAircraftCruiseSpeed > 0 ? HangarAircraftCruiseSpeed : 110.0;
                double totalMin = Math.Round((totalDistance / totalSpeed) * 60.0);
                int th = (int)totalMin / 60;
                int tm = (int)totalMin % 60;
                TotalRouteEteFormatted = th > 0 ? $"{th}h {tm:D2}m" : $"{tm} min";

                // Atualizar destino padrão no mapa se houver primeira perna
                if (RouteLegs.Any())
                {
                    var nonTglLeg = RouteLegs.FirstOrDefault(l => !l.IsTglOrLocal && !l.IsLocal) ?? RouteLegs.First();
                    await UpdateDestinationCoordinatesAsync(nonTglLeg.DestinationICAO);
                }

                var legIcaos = RouteLegs
                    .SelectMany(l => new[] { l.OriginICAO, l.DestinationICAO })
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(s => s.Trim().ToUpperInvariant())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var legRunways = legIcaos.Count > 0
                    ? await _context.Runways.AsNoTracking()
                        .Where(r => legIcaos.Contains(r.AirportIdent))
                        .ToListAsync()
                    : new List<Runway>();

                _longestRunways.Clear();
                foreach (var group in legRunways.GroupBy(r => r.AirportIdent, StringComparer.OrdinalIgnoreCase))
                {
                    var longest = group.OrderByDescending(r => r.LengthFt).FirstOrDefault();
                    if (longest != null)
                    {
                        _longestRunways[group.Key] = longest;
                    }
                }

                // Economia e XP (rodapé EFB)
                double estSpeed = _activeAircraftType?.CruiseSpeedKts > 0
                    ? _activeAircraftType.CruiseSpeedKts
                    : (HangarAircraftCruiseSpeed > 0 ? HangarAircraftCruiseSpeed : 110.0);

                var contracts = _flightMissions.Select(m =>
                {
                    var def = MissionCatalog.Shared.Get(m.SubId);
                    bool isCircuitOrTgl = (def?.Generator is "local_instruction" or "tgl_circuit")
                        || string.Equals(m.OriginICAO, m.DestinationICAO, StringComparison.OrdinalIgnoreCase);
                    int legs = isCircuitOrTgl ? 2 : 1;
                    bool isUrgent = m.Urgency > 1.0 || def?.Board == MissionBoardKind.Medica;
                    int xpNormal = XpCalculator.Estimate(m.DistanceNM, estSpeed, m.SubId, null, null, legs, isLocal: isCircuitOrTgl);
                    int xpBest = XpCalculator.EstimateBest(m.DistanceNM, estSpeed, m.SubId, null, null, legs, isUrgent: isUrgent, isLocal: isCircuitOrTgl);
                    return new BriefingContractInput(m.RewardMoney, xpNormal, xpBest);
                }).ToList();

                double costMultiplier = DifficultyEconomy.For(_pilotDifficulty).CostMultiplier;
                var economy = BriefingEconomy.Estimate(contracts, landings, costMultiplier);
                FooterGrossText = economy.Gross.ToString("C0");
                FooterExpensesText = economy.Expenses.ToString("C0");
                FooterNetText = economy.Net.ToString("C0");
                FooterXpText = string.Create(PtBr, $"≈ {economy.XpNormal:N0} XP");
                FooterXpBestText = string.Create(PtBr, $"até ≈ {economy.XpBest:N0} XP");

                int contractIdx = 1;
                foreach (var mission in _flightMissions)
                {
                    if (!missionCoordsById.TryGetValue(mission.Id, out var coords))
                        coords = Domain.Missions.MissionCoordinates.For(mission);

                    if (!missionInfoCardById.TryGetValue(mission.Id, out var card))
                    {
                        string nomeOrigem = await GetAirportNameAsync(mission.OriginICAO);
                        string nomeDestino = await GetAirportNameAsync(mission.DestinationICAO);
                        card = MissionInfoCardBuilder.Build(
                            mission,
                            HangarAircraftPrefix,
                            HangarAircraftModel,
                            HangarAircraftCruiseSpeed,
                            nomeOrigem,
                            nomeDestino);
                    }

                    string? catalogName = MissionCatalog.Shared.Get(mission.SubId)?.Name;
                    string flightTypeDisplay = !string.IsNullOrWhiteSpace(catalogName)
                        ? catalogName.Trim()
                        : mission.MissionCategoryType.Replace('_', ' ');

                    bool wasExpanded = expandedByMissionId.TryGetValue(mission.Id, out bool expanded) && expanded;
                    AcceptedContracts.Add(new BriefingContractItem(
                        contractIdx++,
                        mission,
                        flightTypeDisplay,
                        card,
                        coords,
                        wasExpanded));
                }

                var targetLeg = previousLegNumber.HasValue
                    ? RouteLegs.FirstOrDefault(l => l.LegNumber == previousLegNumber.Value) ?? RouteLegs.FirstOrDefault()
                    : RouteLegs.FirstOrDefault();

                if (ReferenceEquals(SelectedLeg, targetLeg))
                {
                    foreach (var leg in RouteLegs)
                    {
                        leg.IsSelected = ReferenceEquals(leg, targetLeg);
                    }
                    UpdateSelectedLegWbAndFuel();
                    _ = LoadLegWeatherAsync(targetLeg);
                }
                else
                {
                    SelectedLeg = targetLeg;
                }

                ValidatePreFlightConditions();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao reconstruir pernas: {ex.Message}");
            }
        }

        private async System.Threading.Tasks.Task UpdateNearestAirportAsync(double lat, double lon)
        {
            try 
            {
                double range = 1.0; 
                var nearbyAirports = await _context.Airports.Where(a => 
                        a.Latitude > lat - range && a.Latitude < lat + range &&
                        a.Longitude > lon - range && a.Longitude < lon + range)
                    .ToListAsync();

                var nearest = nearbyAirports
                    .Select(a => new { Airport = a, Distance = Domain.Utils.LocationUtils.CalculateDistance(lat, lon, a.Latitude, a.Longitude) })
                    .OrderBy(x => x.Distance)
                    .FirstOrDefault();

                if (nearest != null && nearest.Distance < 5)
                {
                    _nearestAirportICAO = nearest.Airport.ICAO;
                    _nearestAirportMsfsIdent = nearest.Airport.MsfsIdent ?? nearest.Airport.ICAO;
                    NearestAirportInfo = $"{nearest.Airport.DisplayIdent} - {nearest.Airport.Name}";
                }
                else
                {
                    _nearestAirportICAO = string.Empty;
                    _nearestAirportMsfsIdent = string.Empty;
                    NearestAirportInfo = "NENHUM AEROPORTO PRÓXIMO (< 5 NM)";
                }
                ValidatePreFlightConditions();
            }
            catch { NearestAirportInfo = "ERRO AO BUSCAR AEROPORTO"; }
        }

        public void Refresh()
        {
            UpdateConnectionStatus();
            _ = RebuildItineraryAndValidateAsync();
        }

        private static bool IsAircraftMatching(string? simTitle, string? hangarModel)
        {
            if (string.IsNullOrWhiteSpace(simTitle) || string.IsNullOrWhiteSpace(hangarModel))
                return false;

            string sSim = simTitle.Trim().ToUpper();
            string sHangar = hangarModel.Split('(')[0].Trim().ToUpper();

            if (sSim.Contains(sHangar) || sHangar.Contains(sSim))
                return true;

            string Clean(string s)
            {
                s = Regex.Replace(s, @"\bC([0-9]{3})\b", "$1");
                return Regex.Replace(s, @"[^A-Z0-9]", "");
            }

            string cSim = Clean(sSim);
            string cHangar = Clean(sHangar);

            if (!string.IsNullOrEmpty(cSim) && !string.IsNullOrEmpty(cHangar))
            {
                if (cSim.Contains(cHangar) || cHangar.Contains(cSim))
                    return true;
            }

            var simNums = Regex.Matches(sSim, @"\d{3,4}").Select(m => m.Value).ToList();
            var hangarNums = Regex.Matches(sHangar, @"\d{3,4}").Select(m => m.Value).ToList();

            if (simNums.Any() && hangarNums.Any())
            {
                if (simNums.Intersect(hangarNums).Any())
                    return true;
            }

            return false;
        }

        private (int Pax, double CargoLbs, double PayloadLbs) DepartureLegLoad()
        {
            if (RouteLegs.Count > 0)
            {
                var leg = RouteLegs[0];
                return (leg.OnboardPax, leg.OnboardCargoLbs, leg.LegPayloadLbs);
            }
            return (TotalPaxCount, TotalCargoWeight, TotalManifestWeight);
        }

        private void ValidatePreFlightConditions()
        {
            InitializeChecklistItems();
            UpdateConnectionStatus();

            double fuelWeightPerGal = (FuelQuantity > 0 && FuelWeightLbs > 0) ? (FuelWeightLbs / FuelQuantity) : FuelLbsPerGal;

            // CASO 1: MONITORAMENTO EM ANDAMENTO (EM VOO / TÁXI)
            if (IsMonitoring)
            {
                bool isAirborne = !IsOnGround || GroundSpeed > 35;
                string phase = isAirborne ? "VOO EM PROGRESSO" : (GroundSpeed > 4 ? "TÁXI / ROLAGEM" : "SOLO (MONITORAMENTO ATIVO)");
                FlightPhaseText = phase;
                WeightStatusText = $"{phase} • GS: {GroundSpeed:N0} KT • ALT: {Altitude:N0} FT";
                WeightStatusColor = isAirborne ? "#00E5FF" : "#00E676";
                GatekeeperBlockedReason = "Monitoramento ativo. Telemetria e parâmetros operacionais estão sendo gravados continuamente.";
                CanStartFlight = true;
                IsGatekeeperAllOk = true;

                double fuelWeightInFlight = FuelWeightLbs > 0 ? FuelWeightLbs : (FuelQuantity * fuelWeightPerGal);
                double stationsSumInFlight = _simConnect.HasWeightState
                    ? SimLoadMath.StationsPayloadLbs(_simConnect.CurrentWeightState.GetPayloadStations())
                    : 0.0;
                double currentPayload = SimLoadMath.PayloadLbs(
                    stationsSumInFlight,
                    _simConnect.HasWeightState,
                    TotalWeight,
                    EmptyWeight,
                    fuelWeightInFlight);

                UpdateChecklistItem(0, "✈", "AERONAVE EM OPERAÇÃO",
                    HangarAircraftModel,
                    $"✓ Em operação no MSFS: {AircraftTitle}",
                    true,
                    "Aeronave em voo e telemetria registrada continuamente.",
                    "ATIVO");

                UpdateChecklistItem(1, "📍", "POSIÇÃO EM ROTA",
                    $"Partida: {HangarAircraftLocation} ➔ Destino: {FlightDestination}",
                    isAirborne ? $"✓ Em Voo • Altitude: {Altitude:N0} ft • GS: {GroundSpeed:N0} kt" : $"✓ Solo / Rampa em {NearestAirportInfo}",
                    true,
                    "Navegação por GPS e telemetria ativas.",
                    "A BORDO");

                UpdateChecklistItem(2, "👥", "PAYLOAD & MANIFESTO",
                    $"{TotalPaxCount} PAX • {TotalManifestWeight:N0} lbs despachados",
                    $"✓ Carga útil a bordo: {currentPayload:N0} lbs",
                    true,
                    "Manifesto de carga e passageiros embarcado com sucesso.",
                    "DESPACHADO");

                UpdateChecklistItem(3, "⛽", "COMBUSTÍVEL RESTANTE",
                    $"Início: {HangarAircraftFuel:F1} gal",
                    $"✓ Tanques: {FuelQuantity:F1} gal ({FuelQuantity * FuelLbsPerGal:N0} lbs)",
                    true,
                    "Consumo e fluxo de combustível monitorados em tempo real.",
                    "EM USO");

                string monitoringAirport = !string.IsNullOrEmpty(_nearestAirportICAO)
                    ? _nearestAirportICAO.Trim().ToUpperInvariant()
                    : (!string.IsNullOrEmpty(HangarAircraftLocation) ? HangarAircraftLocation : "---");
                SyncGateItems(new[]
                {
                    new GateItem("aircraft", "Aeronave carregada no simulador", string.IsNullOrWhiteSpace(AircraftTitle) ? HangarAircraftModel : AircraftTitle, GateStatus.Ok),
                    new GateItem("airport", "Posição em rota", isAirborne ? $"Em voo · {Altitude:N0} ft · {GroundSpeed:N0} kt" : monitoringAirport, GateStatus.Ok),
                    new GateItem("payload", "Payload e PAX", string.Create(PtBr, $"{TotalPaxCount} PAX · sim {currentPayload:N0} lbs"), GateStatus.Ok),
                    new GateItem("fuel", "Combustível", string.Create(PtBr, $"{FuelQuantity:F1} gal ({FuelQuantity * fuelWeightPerGal:N0} lbs)"), GateStatus.Ok)
                });
                GateCounterText = "4 / 4 OK";
                WeightHintText = string.Empty;
                ClearPayloadDistribution();

                return;
            }

            // CASO 2: DESPACHO PRÉ-VOO (RAMPA / SOLO)
            bool connectionOk = _simConnect.IsConnected;

            string modelOnly = (HangarAircraftModel ?? "").Split('(')[0].Trim();
            bool aircraftOk = connectionOk && IsAircraftMatching(AircraftTitle, HangarAircraftModel);

            string simLocation = (_nearestAirportICAO ?? "").Trim().ToUpper();
            string simMsfsIdent = (_nearestAirportMsfsIdent ?? "").Trim().ToUpper();
            string hangarLocation = (HangarAircraftLocation ?? "").Trim().ToUpper();
            bool locationOk = connectionOk && (!string.IsNullOrEmpty(simLocation) || !string.IsNullOrEmpty(simMsfsIdent)) &&
                (simLocation == hangarLocation || (!string.IsNullOrEmpty(simMsfsIdent) && simMsfsIdent == hangarLocation));

            double fuelDiff = FuelQuantity - HangarAircraftFuel;
            bool fuelOk = connectionOk && HangarAircraftFuel > 0 && (Math.Abs(fuelDiff) <= Math.Max(1.0, HangarAircraftFuel * 0.02));
            // Reprodução de voo gravado (Debug): combustível e carga vêm da gravação, não do hangar/missão atuais
            bool replayActive = Services.FlightReplayPlayer.IsReplayActive;
            fuelOk |= connectionOk && replayActive;

            var departureLoad = DepartureLegLoad();
            double plannedPayload = departureLoad.PayloadLbs;
            int plannedPax = departureLoad.Pax;
            double plannedCargoLbs = departureLoad.CargoLbs;
            double plannedSeatsWeight = (plannedPax + 1) * 170.0;
            double fuelWeight = FuelWeightLbs > 0 ? FuelWeightLbs : (FuelQuantity * fuelWeightPerGal);
            double stationsSum = _simConnect.HasWeightState
                ? SimLoadMath.StationsPayloadLbs(_simConnect.CurrentWeightState.GetPayloadStations())
                : 0.0;
            double reportedSimPayload = SimLoadMath.PayloadLbs(
                stationsSum,
                _simConnect.HasWeightState,
                TotalWeight,
                EmptyWeight,
                fuelWeight);
            double payloadDiff = reportedSimPayload - plannedPayload;
            bool payloadOk = connectionOk && (Math.Abs(payloadDiff) <= Math.Max(15.0, plannedPayload * 0.02));
            payloadOk |= connectionOk && replayActive;

            // 1. Aeronave
            string acftSoftware = string.IsNullOrWhiteSpace(HangarAircraftModel) || HangarAircraftModel == "---"
                ? "Nenhuma aeronave selecionada no Hangar"
                : HangarAircraftModel;
            string acftSim;
            string acftExplanation;
            if (!connectionOk)
            {
                acftSim = "Aguardando conexão com o simulador...";
                acftExplanation = "Inicie o Microsoft Flight Simulator ou ative o painel Debug para sincronizar.";
            }
            else if (aircraftOk)
            {
                acftSim = $"✓ Sincronizada no MSFS: {AircraftTitle}";
                acftExplanation = $"Aeronave '{modelOnly}' identificada e pronta para o despacho da missão.";
            }
            else
            {
                acftSim = $"✕ Detectada no MSFS: {(string.IsNullOrWhiteSpace(AircraftTitle) ? "Não identificada" : AircraftTitle)}";
                acftExplanation = $"⚠️ Selecione o modelo '{modelOnly}' no menu de aeronaves do MSFS antes de decolar.";
            }
            string acftTolerance = !connectionOk ? "AGUARDANDO" : (aircraftOk ? "✓ CORRESPONDENTE" : "✕ DIVERGENTE");
            UpdateChecklistItem(0, "✈", "MODELO DA AERONAVE", acftSoftware, acftSim, aircraftOk, acftExplanation, aircraftOk ? "OK" : "DIVERGENTE",
                cleanPlanned: modelOnly,
                cleanSim: string.IsNullOrWhiteSpace(AircraftTitle) ? "N/A" : AircraftTitle,
                toleranceBadge: acftTolerance);

            // 2. Localização / Posição
            string locSoftware = string.IsNullOrWhiteSpace(hangarLocation) || hangarLocation == "---"
                ? "Base de partida não definida"
                : $"Base de Saída: {hangarLocation}";
            string locSim;
            string locExplanation;
            if (!connectionOk)
            {
                locSim = "Aguardando GPS do simulador...";
                locExplanation = $"Aguardando link de telemetria para confirmar posicionamento em {hangarLocation}.";
            }
            else if (locationOk)
            {
                locSim = $"✓ Posicionada em: {simLocation} ({NearestAirportInfo})";
                locExplanation = $"Aeronave no aeroporto de partida correto ({hangarLocation}) para as missões aceitas.";
            }
            else
            {
                locSim = string.IsNullOrEmpty(simLocation)
                    ? "✕ Fora de alcance de aeródromos conhecidos"
                    : $"✕ Detectada em: {simLocation} (Esperado: {hangarLocation})";
                locExplanation = $"⚠️ Posicione sua aeronave no aeroporto {hangarLocation} no MSFS antes de iniciar o voo.";
            }
            string locTolerance = !connectionOk ? "AGUARDANDO" : (locationOk ? "✓ NA RAMPA" : "✕ LOCAL ERRADO");
            UpdateChecklistItem(1, "📍", "LOCALIZAÇÃO / RAMPA", locSoftware, locSim, locationOk, locExplanation, locationOk ? "OK" : "DIVERGENTE",
                cleanPlanned: hangarLocation,
                cleanSim: string.IsNullOrEmpty(simLocation) ? "GPS N/A" : simLocation,
                toleranceBadge: locTolerance);

            // 3. Payload & Passageiros
            string payloadSoftware = $"Manifesto: {plannedPax} PAX • {plannedPayload:N0} lbs (Peso para PAX: {plannedSeatsWeight:N0} lbs | Peso para Carga: {plannedCargoLbs:N0} lbs)";
            string payloadSim;
            string payloadExplanation;
            string payloadTolerance;
            if (!connectionOk)
            {
                payloadSim = "Aguardando telemetria de peso...";
                payloadExplanation = $"Carga útil exigida no manifesto: {plannedPayload:N0} lbs (Peso para PAX: {plannedSeatsWeight:N0} lbs | Peso para Carga: {plannedCargoLbs:N0} lbs).";
                payloadTolerance = "AGUARDANDO";
            }
            else if (payloadOk)
            {
                payloadSim = $"✓ Carga útil no MSFS: {reportedSimPayload:N0} lbs";
                payloadExplanation = "Peso de passageiros e carga configurados conforme o manifesto de despacho.";
                payloadTolerance = Math.Abs(payloadDiff) < 1.0 ? "✓ 100% EXATO" : $"✓ ±{Math.Abs(payloadDiff):N0} lbs";
            }
            else
            {
                string diffStr = payloadDiff > 0 ? $"+{payloadDiff:N0} lbs (excesso)" : $"{payloadDiff:N0} lbs (falta)";
                payloadSim = $"✕ Carga útil no MSFS: {reportedSimPayload:N0} lbs ({diffStr})";
                payloadTolerance = payloadDiff > 0 ? $"+{payloadDiff:N0} lbs" : $"{payloadDiff:N0} lbs";
                payloadExplanation = $"⚠️ Peso para PAX: {plannedSeatsWeight:N0} lbs ({plannedPax} PAX + Piloto) | Peso para Carga: {plannedCargoLbs:N0} lbs. Total: {plannedPayload:N0} lbs. IMPORTANTE: No MSFS 2024, clique no botão azul 'CARREGAR A AERONAVE' para aplicar!";
            }
            UpdateChecklistItem(2, "👥", "PAYLOAD & PASSAGEIROS", payloadSoftware, payloadSim, payloadOk, payloadExplanation, payloadOk ? "OK" : "DIVERGENTE",
                cleanPlanned: $"{plannedPayload:N0} lbs ({plannedPax} PAX)",
                cleanSim: !connectionOk ? "--" : $"{reportedSimPayload:N0} lbs",
                toleranceBadge: payloadTolerance);

            // 4. Combustível nos Tanques
            string fuelSoftware = $"Combustível Solicitado: {HangarAircraftFuel:F1} gal ({HangarAircraftFuel * FuelLbsPerGal:N0} lbs)";
            string fuelSim;
            string fuelExplanation;
            string fuelTolerance;
            if (!connectionOk)
            {
                fuelSim = "Aguardando telemetria dos tanques...";
                fuelExplanation = $"Quantidade nos tanques do Hangar: {HangarAircraftFuel:F1} galões.";
                fuelTolerance = "AGUARDANDO";
            }
            else if (fuelOk)
            {
                fuelSim = $"✓ Abastecido no MSFS: {FuelQuantity:F1} gal ({FuelQuantity * FuelLbsPerGal:N0} lbs)";
                fuelExplanation = "Nível de combustível conferido e seguro para completar as pernas da rota.";
                fuelTolerance = Math.Abs(fuelDiff) < 0.1 ? "✓ 100% EXATO" : $"✓ ±{Math.Abs(fuelDiff):F1} gal";
            }
            else
            {
                string diffStr = fuelDiff > 0 ? $"+{fuelDiff:F1} gal (excesso)" : $"{fuelDiff:F1} gal (falta)";
                fuelSim = $"✕ Abastecido no MSFS: {FuelQuantity:F1} gal ({diffStr})";
                fuelTolerance = fuelDiff > 0 ? $"+{fuelDiff:F1} gal" : $"{fuelDiff:F1} gal";
                fuelExplanation = $"⚠️ Abasteça {HangarAircraftFuel:F1} galões nos tanques do MSFS ou abasteça a aeronave no Hangar.";
            }
            UpdateChecklistItem(3, "⛽", "COMBUSTÍVEL NOS TANQUES", fuelSoftware, fuelSim, fuelOk, fuelExplanation, fuelOk ? "OK" : "DIVERGENTE",
                cleanPlanned: $"{HangarAircraftFuel:F1} gal ({HangarAircraftFuel * FuelLbsPerGal:N0} lbs)",
                cleanSim: !connectionOk ? "--" : $"{FuelQuantity:F1} gal ({FuelQuantity * FuelLbsPerGal:N0} lbs)",
                toleranceBadge: fuelTolerance);

            string simIcaoForGate = !string.IsNullOrEmpty(simLocation)
                ? simLocation
                : (!string.IsNullOrEmpty(simMsfsIdent) ? simMsfsIdent : string.Empty);

            var gateInput = new GateInput(
                Connected: connectionOk,
                AircraftOk: aircraftOk,
                HangarModel: HangarAircraftModel ?? string.Empty,
                SimTitle: AircraftTitle ?? string.Empty,
                AirportOk: locationOk,
                ExpectedAirport: hangarLocation,
                SimAirportText: simIcaoForGate,
                PayloadOk: payloadOk,
                FuelOk: fuelOk,
                PlannedPayloadLbs: plannedPayload,
                SimPayloadLbs: reportedSimPayload,
                PlannedFuelGal: HangarAircraftFuel,
                SimFuelGal: FuelQuantity,
                PlannedPax: plannedPax,
                PlannedPaxLbs: plannedPax * 170.0,
                PilotLbs: 170.0,
                PlannedCargoLbs: plannedCargoLbs);
            var gateResult = PreFlightGate.Evaluate(gateInput);

            SyncGateItems(gateResult.Items);
            UpdatePayloadDistribution(connectionOk, aircraftOk, plannedPax, plannedCargoLbs);
            WeightHintText = HasAcceptedMissions
                ? PreFlightGate.BuildWeightHint(gateInput, includeNoCargoTip: PayloadRows.Count == 0)
                : string.Empty;
            GateCounterText = $"{gateResult.PassedCount} / 4 OK";

            bool allChecksPassed = gateResult.CanStart;
            IsGatekeeperAllOk = allChecksPassed;
            CanStartFlight = allChecksPassed;

            int passedCount = gateResult.PassedCount;
            if (!connectionOk)
            {
                GatekeeperSummaryText = "MSFS DESCONECTADO";
                GatekeeperSummaryIcon = "⚪";
                GatekeeperSummaryBadgeBg = "#1F2937";
                GatekeeperSummaryBadgeBorder = "#374151";
                GatekeeperSummaryTextColor = "#94A3B8";
            }
            else if (allChecksPassed)
            {
                GatekeeperSummaryText = "4/4 SISTEMAS CONFORMES";
                GatekeeperSummaryIcon = "🟢";
                GatekeeperSummaryBadgeBg = "#0D2B1E";
                GatekeeperSummaryBadgeBorder = "#1B4D3E";
                GatekeeperSummaryTextColor = "#00E676";
            }
            else
            {
                GatekeeperSummaryText = $"{passedCount}/4 SINCRONIZADOS";
                GatekeeperSummaryIcon = "⚠️";
                GatekeeperSummaryBadgeBg = "#2D220D";
                GatekeeperSummaryBadgeBorder = "#5C4408";
                GatekeeperSummaryTextColor = "#FFB300";
            }

            if (!connectionOk)
            {
                WeightStatusText = _simConnect.DebugMode ? "MODO DEBUG ATIVO" : "SIMULADOR DESCONECTADO";
                WeightStatusColor = "#EF4444";
            }
            else if (!aircraftOk)
            {
                WeightStatusText = $"AERONAVE DIVERGENTE ({AircraftTitle})";
                WeightStatusColor = "#EF4444";
            }
            else if (!locationOk)
            {
                WeightStatusText = $"LOCALIZAÇÃO DIVERGENTE (Sim: {simLocation} / Base: {hangarLocation})";
                WeightStatusColor = "#EF4444";
            }
            else if (!fuelOk)
            {
                WeightStatusText = $"COMBUSTÍVEL DIVERGENTE ({FuelQuantity:F1} gal)";
                WeightStatusColor = "#FFB300";
            }
            else if (!payloadOk)
            {
                WeightStatusText = $"PAYLOAD DIVERGENTE ({reportedSimPayload:F0} lbs)";
                WeightStatusColor = "#FFB300";
            }
            else
            {
                WeightStatusText = "DESPACHO APROVADO • PRONTO PARA DECOLAR";
                WeightStatusColor = "#00E676";
            }

            GatekeeperBlockedReason = gateResult.BlockReason;
        }

        private void UpdateChecklistItem(int index, string icon, string paramName, string softwareVal, string simVal, bool isOk, string explanation, string diff, string cleanPlanned = "", string cleanSim = "", string toleranceBadge = "")
        {
            if (index < ChecklistItems.Count)
            {
                var item = ChecklistItems[index];
                item.ItemIcon = icon;
                item.ParameterName = paramName;
                item.SoftwareValue = softwareVal;
                item.SimStatusValue = simVal;
                item.IsOk = isOk;
                item.Explanation = explanation;
                item.DiffMessage = diff;
                item.PlannedValue = softwareVal;
                item.SimReportedValue = simVal;
                item.CleanPlanned = !string.IsNullOrWhiteSpace(cleanPlanned) ? cleanPlanned : softwareVal;
                item.CleanSim = !string.IsNullOrWhiteSpace(cleanSim) ? cleanSim : simVal;
                item.ToleranceBadge = toleranceBadge;
            }
        }

        [RelayCommand]
        private void CopyPreFlightWeights()
        {
            try
            {
                double fuelLbs = HangarAircraftFuel * FuelLbsPerGal;
                string text = 
$@"=== FLIGHTCAREER V6 - PRE-FLIGHT W&B DISPATCH ===
Voo: {FlightNumber} | Rota: {RouteSummaryDisplay}
Aeronave: {HangarAircraftModel}
Localização: {HangarAircraftLocation}

[COMO AJUSTAR NO MENU 'MASSA E EQUILÍBRIO' DO MSFS]
1. PASSAGEIROS / PILOTO:
   • Piloto: 170 lbs
   • Passageiro(s): {TotalPaxCount} PAX ({TotalPaxCount * 170:N0} lbs)
   ↳ TOTAL PASSAGEIROS / PILOTO: {TotalSeatsWeight:N0} lbs ({TotalOccupantsCount} ocupantes)

2. CARGA / BAGAGEM:
   • Bagagem / Compartimento de Carga: {TotalCargoWeight:N0} lbs

3. COMBUSTÍVEL:
   • Combustível: {HangarAircraftFuel:F1} gal ({fuelLbs:N0} lbs)

------------------------------------------------
• PAYLOAD TOTAL (W&B): {TotalManifestWeight:N0} lbs
• TOW ESTIMADO: {CalculatedTotalWeight:N0} lbs (MTOW: {HangarAircraftMtow:N0} lbs)
================================================";

                Clipboard.SetText(text);
                Views.AppToast.Show("Copiado", "Dados de peso e combustível na área de transferência.");
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"Não foi possível copiar para a Área de Transferência.\n\n{ex.Message}", "Falha ao copiar", Views.DialogKind.Danger);
            }
        }

        [RelayCommand]
        private void CopyCoordinates(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Falha ao copiar coordenadas: {ex.Message}");
                Views.AppMessageBox.Show($"Não foi possível copiar para a Área de Transferência.\n\n{ex.Message}", "Falha ao copiar", Views.DialogKind.Danger);
            }
        }

        private async System.Threading.Tasks.Task UpdateDestinationCoordinatesAsync(string icao)
        {
            try
            {
                var airport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == icao);
                if (airport != null)
                {
                    DestLat = airport.Latitude;
                    DestLon = airport.Longitude;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao obter coordenadas de destino ({icao}): {ex.Message}");
            }
        }

        private void SyncGateItems(IReadOnlyList<GateItem> items)
        {
            if (GateItems.Count != items.Count)
            {
                GateItems.Clear();
                foreach (var item in items)
                {
                    GateItems.Add(new GateItemView
                    {
                        Key = item.Key,
                        Title = item.Title,
                        Detail = item.Detail,
                        Status = item.Status
                    });
                }
                return;
            }

            for (int idx = 0; idx < items.Count; idx++)
            {
                var src = items[idx];
                var dst = GateItems[idx];
                dst.Key = src.Key;
                dst.Title = src.Title;
                dst.Detail = src.Detail;
                dst.Status = src.Status;
            }
        }

        private void ClearPayloadDistribution()
        {
            if (PayloadRows.Count > 0)
            {
                PayloadRows.Clear();
                OnPropertyChanged(nameof(HasPayloadRows));
            }
            CgHintText = string.Empty;
            CgHintColor = "#8B9BAE";
        }

        private void UpdatePayloadDistribution(bool connectionOk, bool aircraftOk, int plannedPax, double plannedCargoLbs)
        {
            if (!connectionOk || !aircraftOk || !HasAcceptedMissions || IsMonitoring)
            {
                ClearPayloadDistribution();
                return;
            }

            var suggestions = PayloadPlanner.Suggest(
                _payloadStationReader.Stations,
                plannedPax,
                plannedCargoLbs,
                _activeAircraftType?.MaxPax ?? 0);

            var cg = _payloadStationReader.CgPercent;
            var fwd = _payloadStationReader.CgFwdLimit;
            var aft = _payloadStationReader.CgAftLimit;
            if (cg.HasValue && fwd.HasValue && aft.HasValue
                && double.IsFinite(cg.Value) && double.IsFinite(fwd.Value) && double.IsFinite(aft.Value)
                && aft.Value > fwd.Value
                && !(Math.Abs(fwd.Value) < 1e-9 && Math.Abs(aft.Value - 100.0) < 1e-9))
            {
                bool outOfLimits = cg.Value < fwd.Value || cg.Value > aft.Value;
                string cgText = string.Create(PtBr, $"CG {cg.Value:F1}% (limite {fwd.Value:F1}% a {aft.Value:F1}%)");
                CgHintText = outOfLimits ? $"{cgText} — fora do limite" : cgText;
                CgHintColor = outOfLimits ? "#FBBF24" : "#8B9BAE";
            }
            else
            {
                CgHintText = string.Empty;
                CgHintColor = "#8B9BAE";
            }

            if (suggestions.Count == 0)
            {
                if (PayloadRows.Count > 0)
                {
                    PayloadRows.Clear();
                    OnPropertyChanged(nameof(HasPayloadRows));
                }
                return;
            }

            bool hasWeight = _simConnect.HasWeightState;
            double[]? simWeights = hasWeight ? _simConnect.CurrentWeightState.GetPayloadStations() : null;

            bool stationsChanged = PayloadRows.Count != suggestions.Count;
            if (!stationsChanged)
            {
                for (int i = 0; i < suggestions.Count; i++)
                {
                    if (PayloadRows[i].Index != suggestions[i].Index
                        || !string.Equals(PayloadRows[i].Name, suggestions[i].DisplayName, StringComparison.Ordinal))
                    {
                        stationsChanged = true;
                        break;
                    }
                }
            }

            if (stationsChanged)
            {
                PayloadRows.Clear();
                for (int i = 0; i < suggestions.Count; i++)
                {
                    var s = suggestions[i];
                    var row = new PayloadRowModel
                    {
                        Index = s.Index,
                        Name = s.DisplayName
                    };
                    ApplyPayloadRowValues(row, s, hasWeight, simWeights);
                    PayloadRows.Add(row);
                }
                OnPropertyChanged(nameof(HasPayloadRows));
            }
            else
            {
                for (int i = 0; i < suggestions.Count; i++)
                {
                    ApplyPayloadRowValues(PayloadRows[i], suggestions[i], hasWeight, simWeights);
                }
            }
        }

        private static void ApplyPayloadRowValues(PayloadRowModel row, PayloadSuggestion s, bool hasWeight, double[]? simWeights)
        {
            row.Note = s.Note;
            row.SuggestedText = string.Create(PtBr, $"{s.Lbs:N0} lb");

            if (hasWeight && simWeights != null && s.Index >= 1 && s.Index <= simWeights.Length)
            {
                double simLbs = simWeights[s.Index - 1];
                int simRounded = (int)Math.Round(Math.Max(0.0, simLbs), MidpointRounding.AwayFromZero);
                row.SimText = string.Create(PtBr, $"{simRounded:N0} lb");
                row.IsMatch = Math.Abs(simLbs - s.Lbs) <= 1.0;
            }
            else
            {
                row.SimText = "—";
                row.IsMatch = false;
            }
        }

        private async Task LoadPilotAndAircraftContextAsync()
        {
            try
            {
                Guid? pilotId = AcceptedMissions.FirstOrDefault(m => m.PilotId.HasValue)?.PilotId;

                Pilot? pilot = null;
                if (pilotId.HasValue)
                {
                    pilot = await _context.Pilots.AsNoTracking()
                        .Include(p => p.Hangar)
                        .ThenInclude(a => a.AircraftType)
                        .FirstOrDefaultAsync(p => p.Id == pilotId.Value);
                }

                if (pilot == null && !string.IsNullOrWhiteSpace(HangarAircraftPrefix) && HangarAircraftPrefix != "---")
                {
                    pilot = await _context.Pilots.AsNoTracking()
                        .Include(p => p.Hangar)
                        .ThenInclude(a => a.AircraftType)
                        .FirstOrDefaultAsync(p => p.Hangar.Any(a => a.Prefix == HangarAircraftPrefix));
                }

                if (pilot == null)
                {
                    pilot = await _context.Pilots.AsNoTracking()
                        .Include(p => p.Hangar)
                        .ThenInclude(a => a.AircraftType)
                        .FirstOrDefaultAsync();
                }

                if (pilot != null)
                {
                    _pilotId = pilot.Id;
                    _pilotCareerClockUtc = pilot.CareerClockUtc;
                    _pilotDifficulty = pilot.Difficulty;
                    var active = pilot.ActiveAircraftId.HasValue
                        ? pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId.Value)
                        : null;
                    _activeAircraftType = active?.AircraftType;
                    _activeAircraftConfiguration = active?.Configuration;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao ler piloto e aeronave ativa: {ex.Message}");
            }
        }

        public void UpdateGroundWait(DateTime careerClockUtc)
        {
            _pilotCareerClockUtc = careerClockUtc;
            var longest = GroundWait.LongestWait(_flightMissions, careerClockUtc);
            if (longest == null || longest.Value.RemainingMinutes <= 0)
            {
                GroundWaitMinutes = 0;
                GroundWaitText = string.Empty;
                return;
            }

            int mins = longest.Value.RemainingMinutes;
            string label = GroundWait.FormatBriefingLabel(longest.Value.Mission);
            GroundWaitMinutes = mins;
            GroundWaitText = $"{label}: a equipe precisa de mais {mins} min no solo.";
        }

        public async Task<DateTime?> AdvanceCareerClockAsync(Guid pilotId, int minutes)
        {
            if (minutes <= 0) return null;

            await using var db = await _contextFactory.CreateDbContextAsync();
            var dbPilot = await db.Pilots.FindAsync(pilotId);
            if (dbPilot == null) return null;

            dbPilot.CareerClockUtc = CareerClock.Advance(dbPilot.CareerClockUtc, minutes / 60.0);
            await db.SaveChangesAsync();

            var tracked = _context.ChangeTracker.Entries<Pilot>()
                .FirstOrDefault(e => e.Entity.Id == dbPilot.Id);
            if (tracked != null)
            {
                tracked.Entity.CareerClockUtc = dbPilot.CareerClockUtc;
                tracked.Property(p => p.CareerClockUtc).IsModified = false;
            }

            UpdateGroundWait(dbPilot.CareerClockUtc);
            return dbPilot.CareerClockUtc;
        }

        [RelayCommand]
        private async Task WaitOnGroundAsync()
        {
            int minutes = GroundWaitMinutes;
            if (minutes <= 0 || !_pilotId.HasValue) return;

            try
            {
                await AdvanceCareerClockAsync(_pilotId.Value, minutes);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao aguardar no solo: {ex.Message}");
            }
        }

        private void UpdateSelectedLegWbAndFuel()
        {
            var weights = PlanningWeights;
            double oew = weights.EmptyWeightLbs;
            double fuelGal = Math.Max(0.0, HangarAircraftFuel);
            double fuelLbs = Math.Round(fuelGal * FuelLbsPerGal, 0);
            double mtow = weights.MtowLbs;
            double payloadLbs = SelectedLeg?.LegPayloadLbs ?? TotalManifestWeight;
            double towLbs = oew + fuelLbs + payloadLbs;

            if (SelectedLeg != null)
            {
                SelectedLeg.TakeoffWeightLbs = towLbs;
                SelectedLeg.MtowPercent = mtow > 0 ? Math.Round((towLbs / mtow) * 100.0, 1) : 0.0;
                SelectedLeg.IsOverweight = towLbs > mtow;
                WbLegTitle = $"Cálculo para LEG {SelectedLeg.LegNumber} ({SelectedLeg.OriginICAO} ➔ {SelectedLeg.DestinationICAO})";
            }
            else
            {
                WbLegTitle = "Nenhuma perna selecionada";
            }

            WbOewLbs = oew;
            WbPayloadLbs = payloadLbs;
            WbFuelLbs = fuelLbs;
            WbTowLbs = towLbs;
            WbMtowPercent = mtow > 0 ? Math.Round((towLbs / mtow) * 100.0, 1) : 0.0;

            double denom = Math.Max(mtow, towLbs);
            if (denom > 0)
            {
                WbOewFraction = Math.Clamp(oew / denom, 0.0, 1.0);
                WbPayloadFraction = Math.Clamp(payloadLbs / denom, 0.0, 1.0);
                WbFuelFraction = Math.Clamp(fuelLbs / denom, 0.0, 1.0);
            }
            else
            {
                WbOewFraction = 0.0;
                WbPayloadFraction = 0.0;
                WbFuelFraction = 0.0;
            }

            WbEnvelopeOk = towLbs <= mtow;
            WbEnvelopeText = WbEnvelopeOk ? "DENTRO DO ENVELOPE" : "ACIMA DO MTOW";

            double tankGal = _activeAircraftType?.FuelTankGallons ?? 0.0;
            double gph = _activeAircraftType?.FuelConsumptionGPH ?? 0.0;
            double cruiseKts = _activeAircraftType?.CruiseSpeedKts > 0
                ? _activeAircraftType.CruiseSpeedKts
                : HangarAircraftCruiseSpeed;
            double legNm = SelectedLeg?.DistanceNM ?? 0.0;
            string fuelTypeRaw = _activeAircraftType?.FuelType ?? "AVGAS";
            string tierIcao = SelectedLeg?.OriginICAO ?? HangarAircraftLocation;
            int originTier = (!string.IsNullOrWhiteSpace(tierIcao) && _airportTiers.TryGetValue(tierIcao, out int t)) ? t : 3;
            double pricePerGal = FuelPriceService.GetCurrentPrice(fuelTypeRaw, originTier);

            ActiveSpecOewText = string.Create(PtBr, $"{oew:N0} lbs");
            ActiveSpecMtowText = string.Create(PtBr, $"{mtow:N0} lbs");
            ActiveSpecMaxFuelText = tankGal > 0 ? string.Create(PtBr, $"{tankGal * FuelLbsPerGal:N0} lbs") : "—";
            ActiveSpecCruiseText = gph > 0
                ? string.Create(PtBr, $"{cruiseKts:N0} KTS ({gph * FuelLbsPerGal:N0} lbs/h)")
                : string.Create(PtBr, $"{cruiseKts:N0} KTS");

            var endurance = FuelEndurance.Compute(fuelGal, tankGal, gph, cruiseKts, legNm, pricePerGal);
            FuelOnboardText = string.Create(PtBr, $"{fuelLbs:N0} lbs ({fuelGal:0.#} gal)");
            FuelTypeText = fuelTypeRaw.Contains("JET", StringComparison.OrdinalIgnoreCase) ? "Jet-A1" : "Avgas";
            FuelTankFraction = Math.Clamp(endurance.TankPercent, 0.0, 1.0);

            int totalMin = (int)Math.Round(endurance.EnduranceHours * 60.0);
            EnduranceText = $"{totalMin / 60:D2}h {totalMin % 60:D2}m";
            RangeText = string.Create(PtBr, $"{Math.Round(endurance.RangeNm):N0} NM");
            FuelCostText = endurance.FuelCost.ToString("C0");
            FuelRangeWarning = (SelectedLeg != null && !endurance.LegFitsWithReserve)
                ? string.Create(PtBr, $"Alcance insuficiente para a perna ({SelectedLeg.DistanceNM:N0} NM) com reserva de 45 min.")
                : string.Empty;

            if (_routeFuelLegs.Count == 0)
            {
                RouteFuelSummaryText = string.Empty;
                RouteRefuelText = string.Empty;
                RouteRefuelWarning = string.Empty;
                RouteRefuelNeeded = false;
            }
            else
            {
                var routePlan = RouteFuelPlanner.Plan(
                    _routeFuelLegs,
                    fuelGal,
                    tankGal,
                    gph,
                    cruiseKts,
                    icao =>
                    {
                        int tier = (!string.IsNullOrWhiteSpace(icao) && _airportTiers.TryGetValue(icao, out int tierVal)) ? tierVal : 3;
                        return FuelPriceService.GetCurrentPrice(fuelTypeRaw, tier);
                    });

                RouteFuelSummaryText = string.Create(
                    PtBr,
                    $"Rota {Math.Round(routePlan.RouteNm):N0} NM · {routePlan.RouteFuelGal:N0} gal + reserva {routePlan.ReserveGal:N0} gal · a bordo {routePlan.FuelOnboardGal:0.#} gal");

                if (!routePlan.FirstRefuelLegIndex.HasValue)
                {
                    RouteRefuelNeeded = false;
                    RouteRefuelText = "Combustível a bordo cobre a rota com reserva";
                }
                else
                {
                    RouteRefuelNeeded = true;
                    int legNumber = routePlan.FirstRefuelLegIndex.Value + 1;
                    string icao = routePlan.RefuelIcao ?? "---";
                    RouteRefuelText = routePlan.RefuelGal > 1e-9
                        ? string.Create(PtBr, $"Abastecer em {icao} antes da perna {legNumber}: ≈ {Math.Ceiling(routePlan.RefuelGal):N0} gal (US$ {Math.Round(routePlan.RefuelCost):N0})")
                        : string.Create(PtBr, $"Tanque cheio em {icao} não cobre a perna {legNumber} com reserva");
                }

                var routeWarnings = new List<string>();
                if (routePlan.RefuelForbidden && routePlan.FirstRefuelLegIndex.HasValue)
                {
                    string icao = routePlan.RefuelIcao ?? "---";
                    string title = _refuelForbiddenContractTitleByLeg.TryGetValue(routePlan.FirstRefuelLegIndex.Value, out var contractTitle)
                        ? contractTitle
                        : "multi-escala";
                    routeWarnings.Add(routePlan.ExtraAtOriginGal > 1e-9
                        ? string.Create(PtBr, $"O contrato {title} proíbe reabastecer em {icao}: decole com mais ≈ {Math.Ceiling(routePlan.ExtraAtOriginGal):N0} gal")
                        : string.Create(PtBr, $"O contrato {title} proíbe reabastecer em {icao} e o tanque não basta: reveja a rota"));
                }

                if (routePlan.RouteExceedsTank)
                {
                    routeWarnings.Add("A rota exige mais de uma parada para abastecer.");
                }

                RouteRefuelWarning = routeWarnings.Count > 0 ? string.Join(" ", routeWarnings) : string.Empty;
            }

            OnPropertyChanged(nameof(WbRemainderFraction));
            OnPropertyChanged(nameof(FuelTankRemainderFraction));
            OnPropertyChanged(nameof(HasFuelRangeWarning));
            OnPropertyChanged(nameof(HasRouteFuelInfo));
            OnPropertyChanged(nameof(HasRouteRefuelWarning));
            OnPropertyChanged(nameof(WbLegPrefix));
            OnPropertyChanged(nameof(WbLegRouteHighlight));
        }

        private async Task LoadLegWeatherAsync(FlightLegModel? leg)
        {
            var previousCts = _weatherCts;
            _weatherCts = new CancellationTokenSource();
            if (previousCts != null)
            {
                previousCts.Cancel();
                previousCts.Dispose();
            }

            CancellationToken ct = _weatherCts.Token;

            if (leg == null)
            {
                OriginWeather = null;
                DestWeather = null;
                return;
            }

            try
            {
                string originIcao = (leg.OriginICAO ?? string.Empty).Trim().ToUpperInvariant();
                string destIcao = (leg.DestinationICAO ?? string.Empty).Trim().ToUpperInvariant();

                var cachedRunways = new List<Runway>(2);
                if (!string.IsNullOrWhiteSpace(originIcao) && _longestRunways.TryGetValue(originIcao, out var originRunway))
                    cachedRunways.Add(originRunway);
                if (!string.IsNullOrWhiteSpace(destIcao)
                    && !string.Equals(originIcao, destIcao, StringComparison.OrdinalIgnoreCase)
                    && _longestRunways.TryGetValue(destIcao, out var destRunway))
                    cachedRunways.Add(destRunway);

                var originMetar = string.IsNullOrWhiteSpace(originIcao)
                    ? null
                    : await _metarService.GetMetarAsync(originIcao, ct);
                var destMetar = string.IsNullOrWhiteSpace(destIcao)
                    ? null
                    : (string.Equals(originIcao, destIcao, StringComparison.OrdinalIgnoreCase)
                        ? originMetar
                        : await _metarService.GetMetarAsync(destIcao, ct));

                if (ct.IsCancellationRequested)
                    return;

                OriginWeather = BuildWeatherView(originIcao, originMetar, cachedRunways);
                DestWeather = BuildWeatherView(destIcao, destMetar, cachedRunways);
            }
            catch (OperationCanceledException)
            {
                // Cancelamento esperado ao trocar de perna rapidamente.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BriefingViewModel] Erro ao carregar meteorologia/pista da perna: {ex.Message}");
            }
        }

        private static LegWeatherView BuildWeatherView(string icao, MetarInfo? metar, IReadOnlyList<Runway> runways)
        {
            var longestRunway = runways
                .Where(r => string.Equals(r.AirportIdent, icao, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.LengthFt)
                .FirstOrDefault();

            string runwayText = FormatRunwayText(longestRunway);

            if (metar == null || string.IsNullOrWhiteSpace(metar.RawMetar))
            {
                return new LegWeatherView(
                    Icao: icao,
                    RawMetar: "METAR indisponível",
                    Category: "---",
                    CategoryColor: "#94A3B8",
                    WindText: "—",
                    VisibilityText: "—",
                    QnhText: "QNH —",
                    RunwayText: runwayText);
            }

            string windText = FormatWindText(metar.WindDir, metar.WindSpeedKt, metar.WindGustKt);
            string visibilityText = string.IsNullOrWhiteSpace(metar.VisibilityStr) ? "—" : metar.VisibilityStr;
            string qnhText = metar.AltimeterHpa.HasValue ? $"QNH {metar.AltimeterHpa.Value:F0}" : "QNH —";

            return new LegWeatherView(
                Icao: icao,
                RawMetar: metar.FormattedSummary, // sem estação própria: "Via SBGL (45 NM): ..."
                Category: metar.FlightCategory,
                CategoryColor: metar.CategoryColor,
                WindText: windText,
                VisibilityText: visibilityText,
                QnhText: qnhText,
                RunwayText: runwayText);
        }

        private static string FormatWindText(int? dirDeg, int? speedKt, int? gustKt)
        {
            if (speedKt is null)
                return "—";
            if (speedKt.Value <= 0)
                return "Calmo";

            string dir = dirDeg.HasValue ? $"{dirDeg.Value:000}°" : "VRB";
            return gustKt.HasValue && gustKt.Value > 0
                ? $"{dir} {speedKt.Value} kt G{gustKt.Value}"
                : $"{dir} {speedKt.Value} kt";
        }

        private static string FormatRunwayText(Runway? runway)
        {
            if (runway == null || runway.LengthFt <= 0)
                return "Pista sem dados";

            string surfaceRaw = runway.Surface ?? string.Empty;
            string surfaceUpper = surfaceRaw.Trim().ToUpperInvariant();
            string surfaceLabel;
            if (surfaceUpper.Contains("ASP") || surfaceUpper.Contains("BIT") || surfaceUpper.Contains("TAR"))
                surfaceLabel = "asfalto";
            else if (surfaceUpper.Contains("CON"))
                surfaceLabel = "concreto";
            else if (surfaceUpper.Contains("GRAV") || surfaceUpper.Contains("GRV") || surfaceUpper.Contains("GVL") || surfaceUpper.Contains("MAC"))
                surfaceLabel = "cascalho";
            else if (surfaceUpper.Contains("TURF") || surfaceUpper.Contains("GRS") || surfaceUpper.Contains("GRASS"))
                surfaceLabel = "grama";
            else if (surfaceUpper.Contains("DIRT") || surfaceUpper.Contains("EARTH") || surfaceUpper.Contains("CLAY") || surfaceUpper.Contains("SAND"))
                surfaceLabel = "terra";
            else if (RunwaySurface.IsHard(surfaceRaw))
                surfaceLabel = "pavimentada";
            else
                surfaceLabel = "não pavimentada";

            string lightLabel = runway.IsLighted ? "iluminada" : "sem balizamento";
            return string.Create(PtBr, $"Pista {runway.LengthFt:N0} ft · {surfaceLabel} · {lightLabel}");
        }
    }

    public partial class PayloadRowModel : ObservableObject
    {
        [ObservableProperty] private int _index;
        [ObservableProperty] private string _name = string.Empty;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasNote))]
        private string _note = string.Empty;
        [ObservableProperty] private string _suggestedText = "0 lb";
        [ObservableProperty] private string _simText = "0 lb";
        [ObservableProperty] private bool _isMatch;

        public bool HasNote => !string.IsNullOrEmpty(Note);
    }
}
