using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Repositories;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace FlightCareer.UI.ViewModels
{
    public partial class FerryFlightViewModel : ObservableObject
    {
        private readonly AppDbContext _context;
        private readonly IPilotRepository _pilotRepository;
        private readonly Action _onFerryCompleted;
        private readonly Guid? _requestedAircraftId;

        [ObservableProperty] private string _pilotName = string.Empty;
        [ObservableProperty] private double _pilotBalance;
        [ObservableProperty] private string _originIcao = string.Empty;
        [ObservableProperty] private string _originAirportName = "---";
        [ObservableProperty] private string _originLocation = "---";
        [ObservableProperty] private double _originLat;
        [ObservableProperty] private double _originLon;

        [ObservableProperty] private string _aircraftPrefix = "---";
        [ObservableProperty] private string _aircraftModel = "---";
        [ObservableProperty] private double _cruiseSpeed = 110;
        [ObservableProperty] private double _fuelConsumptionGph = 8.0;
        [ObservableProperty] private string _fuelType = "Avgas";

        [ObservableProperty] private string _searchQuery = string.Empty;
        [ObservableProperty] private string _destinationIcao = string.Empty;
        [ObservableProperty] private string _destinationAirportName = "Nenhum selecionado";
        [ObservableProperty] private string _destinationLocation = "Informe o código ICAO de destino";
        [ObservableProperty] private double _destLat;
        [ObservableProperty] private double _destLon;
        [ObservableProperty] private bool _hasValidDestination;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRangeWarning))]
        private string _rangeWarning = string.Empty; // só informa: o voo manual segue liberado
        public bool HasRangeWarning => RangeWarning.Length > 0;

        [ObservableProperty] private double _distanceNM;
        [ObservableProperty] private double _estimatedHours;
        [ObservableProperty] private double _estimatedFuelGallons;
        [ObservableProperty] private double _fuelPricePerGallon;
        [ObservableProperty] private double _directFuelCost;

        // Custos do Translado Imediato (Pular)
        [ObservableProperty] private double _jumpFuelCost; // combustível com margem de 50%
        [ObservableProperty] private double _jumpPilotFee;
        [ObservableProperty] private double _jumpHandlingFee;
        [ObservableProperty] private double _totalJumpCost;
        [ObservableProperty] private bool _canAffordJump;
        [ObservableProperty] private string _statusMessage = string.Empty;

        private Pilot? _pilot;
        private PilotAircraft? _aircraft;
        private Airport? _destAirport;

        public FerryFlightViewModel(
            AppDbContext context, 
            IPilotRepository pilotRepository,
            string pilotName,
            Action onFerryCompleted,
            Guid? aircraftId = null) // null = aeronave ativa
        {
            _requestedAircraftId = aircraftId;
            _context = context;
            _pilotRepository = pilotRepository;
            _pilotName = pilotName;
            _onFerryCompleted = onFerryCompleted;

            _ = LoadCurrentDataAsync();
        }

        partial void OnHasValidDestinationChanged(bool value)
        {
            if (!value) RangeWarning = string.Empty;
        }

        public async Task LoadCurrentDataAsync()
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            _pilot = await _context.Pilots
                .Include(p => p.Hangar)
                .ThenInclude(a => a.AircraftType)
                .FirstOrDefaultAsync(p => p.Name == PilotName);

            if (_pilot == null)
            {
                var pilots = await _pilotRepository.GetAllAsync();
                _pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
            }

            if (_pilot == null) return;

            PilotBalance = _pilot.Balance;

            _aircraft = FerryPlanner.SelectAircraft(_pilot.Hangar, _requestedAircraftId, _pilot.ActiveAircraftId);
            var aircraftId = _requestedAircraftId ?? _pilot.ActiveAircraftId;
            if (_aircraft == null && aircraftId != null)
            {
                _aircraft = await _context.PilotAircrafts
                    .Include(a => a.AircraftType)
                    .FirstOrDefaultAsync(a => a.Id == aircraftId.Value && a.PilotId == _pilot.Id);
            }

            // A rota sai de onde o avião do translado está, que pode não ser onde o piloto está
            OriginIcao = FerryPlanner.ResolveOrigin(_aircraft, _pilot.CurrentAirportICAO);

            var originAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == OriginIcao);
            if (originAirport != null)
            {
                OriginAirportName = originAirport.Name;
                OriginLocation = $"{originAirport.City}, {originAirport.Country} (Tier {originAirport.Tier})";
                OriginLat = originAirport.Latitude;
                OriginLon = originAirport.Longitude;
            }

            if (_aircraft != null)
            {
                AircraftPrefix = _aircraft.Prefix;
                AircraftModel = _aircraft.AircraftType?.Model ?? "Aeronave Padrão";
                CruiseSpeed = _aircraft.AircraftType?.CruiseSpeedKts > 0 ? _aircraft.AircraftType.CruiseSpeedKts : 110;
                FuelConsumptionGph = _aircraft.AircraftType?.FuelConsumptionGPH > 0 ? _aircraft.AircraftType.FuelConsumptionGPH : 8.0;
                FuelType = string.IsNullOrWhiteSpace(_aircraft.AircraftType?.FuelType) ? "Avgas" : _aircraft.AircraftType.FuelType;
            }

            FuelPricePerGallon = FuelPriceService.GetCurrentPrice(FuelType, originAirport?.Tier ?? 3); // B-41: tier da origem, como no briefing
        }

        [RelayCommand]
        public async Task SearchDestinationAsync()
        {
            if (string.IsNullOrWhiteSpace(SearchQuery))
            {
                StatusMessage = "Digite o código ICAO do aeroporto de destino.";
                return;
            }

            string cleanQuery = SearchQuery.Trim().ToUpper();

            if (cleanQuery == OriginIcao)
            {
                StatusMessage = "O destino não pode ser o mesmo aeroporto de origem.";
                HasValidDestination = false;
                return;
            }

            // Buscar por ICAO, MsfsIdent ou Nome
            _destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == cleanQuery || a.MsfsIdent == cleanQuery)
                        ?? await _context.Airports.FirstOrDefaultAsync(a => a.Name.ToUpper().Contains(cleanQuery) || a.City.ToUpper().Contains(cleanQuery));

            if (_destAirport == null)
            {
                StatusMessage = $"Nenhum aeroporto encontrado com o código/nome '{cleanQuery}'.";
                HasValidDestination = false;
                DestinationIcao = string.Empty;
                DestinationAirportName = "Não encontrado";
                DestinationLocation = "Verifique o ICAO e tente novamente";
                return;
            }

            if (_destAirport.ICAO == OriginIcao)
            {
                StatusMessage = "O destino não pode ser o mesmo aeroporto de origem.";
                HasValidDestination = false;
                return;
            }

            DestinationIcao = _destAirport.ICAO;
            DestinationAirportName = _destAirport.Name;
            DestinationLocation = $"{_destAirport.City}, {_destAirport.Country} (Tier {_destAirport.Tier})";
            DestLat = _destAirport.Latitude;
            DestLon = _destAirport.Longitude;

            // Recalcular distâncias e custos
            DistanceNM = Math.Round(LocationUtils.CalculateDistance(OriginLat, OriginLon, DestLat, DestLon), 0);
            EstimatedHours = Math.Max(0.1, DistanceNM / Math.Max(50, CruiseSpeed));
            EstimatedFuelGallons = Math.Round(EstimatedHours * FuelConsumptionGph, 1);
            DirectFuelCost = Math.Round(EstimatedFuelGallons * FuelPricePerGallon, 2);

            var range = FerryPlanner.CheckRange(_aircraft?.AircraftType, DistanceNM);
            RangeWarning = range?.NeedsStops == true
                ? $"⚠ Além do alcance: cerca de {range.RangeNm:N0} NM com reserva de 45 min. Pouse em pelo menos {range.MinFuelStops} {(range.MinFuelStops == 1 ? "escala" : "escalas")} para abastecer."
                : string.Empty;

            // Fórmula do Translado Imediato (Pular):
            // Custo deve ser sempre superior ao voo real (combustível com margem + diária de piloto terceirizado + despacho operacional)
            JumpFuelCost = Math.Round(DirectFuelCost * 1.5, 2);
            JumpPilotFee = Math.Round((EstimatedHours * 100.0) + 150.0, 2);
            JumpHandlingFee = Math.Round(80.0 + (DistanceNM * 0.15), 2);
            TotalJumpCost = Math.Round(JumpFuelCost + JumpPilotFee + JumpHandlingFee, 2);

            CanAffordJump = PilotBalance >= TotalJumpCost;
            HasValidDestination = true;
            StatusMessage = CanAffordJump 
                ? "Destino selecionado! Escolha abaixo como deseja realizar o translado." 
                : "Aviso: Saldo insuficiente para Translado Imediato. Você pode voar por conta própria no simulador.";
        }

        [RelayCommand]
        public async Task SetupRealFlightAsync(Window? window)
        {
            if (!HasValidDestination || _destAirport == null)
            {
                StatusMessage = "Selecione um destino válido: pesquise pelo código ICAO ou pelo nome da cidade.";
                return;
            }

            if (_pilot == null)
            {
                Views.AppMessageBox.Show("Perfil de piloto não encontrado.", "Erro de Perfil", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (_aircraft == null)
            {
                Views.AppMessageBox.Show("Você precisa ter uma aeronave ativa selecionada no seu Hangar para realizar o translado.", "Aeronave Necessária", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Voar o translado exige estar no avião: ele vira o ativo e o piloto vai até ele (mesma regra do "Tornar ativa" do Hangar).
            // Piloto relido: o contexto é compartilhado e pode ter sido limpo com a janela aberta.
            var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Id == _pilot.Id);
            if (pilot == null) return;
            bool becameActive = pilot.ActiveAircraftId != _aircraft.Id;
            pilot.ActiveAircraftId = _aircraft.Id;
            pilot.CurrentAirportICAO = OriginIcao;

            // Criar missão de Translado no Manifesto
            var ferryMission = new Mission
            {
                Id = Guid.NewGuid(),
                Title = $"Voo de Translado (Ferry) - {OriginIcao} ➔ {_destAirport.ICAO}",
                Description = $"Voo técnico de reposicionamento de aeronave até {_destAirport.Name} ({_destAirport.City}, {_destAirport.Country}). Sem passageiros ou carga comercial a bordo.",
                OriginICAO = OriginIcao,
                DestinationICAO = _destAirport.ICAO,
                OriginMsfsIdent = (await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == OriginIcao))?.MsfsIdent ?? OriginIcao,
                DestinationMsfsIdent = _destAirport.MsfsIdent ?? _destAirport.ICAO,
                DistanceNM = DistanceNM,
                PassengerCount = 0,
                LuggageWeightLbs = 0,
                CargoWeightLbs = 0,
                PayloadLbs = 0,
                Urgency = 1.0,
                RewardMoney = 0,
                ExperienceGain = (int)(DistanceNM * 0.5),
                ExpirationTime = DateTime.Now.AddHours(72),
                IsAccepted = true,
                PilotId = _pilot.Id,
                RequiredPhase = CareerPhase.Phase1_FlightSchool,
                MissionCategoryType = "Translado / Ferry"
            };

            await _context.Missions.AddAsync(ferryMission);
            await _context.SaveChangesAsync();

            Views.AppToast.Show("Translado no manifesto", $"{OriginIcao} → {_destAirport.ICAO}, {DistanceNM:F0} NM (~{EstimatedHours:F1} h)."
                + (becameActive ? $" {AircraftPrefix} agora é a aeronave ativa e você está em {OriginIcao}." : string.Empty));

            _onFerryCompleted?.Invoke();
            window?.Close();
        }

        [RelayCommand]
        public async Task ExecuteInstantJumpAsync(Window? window)
        {
            if (!HasValidDestination || _destAirport == null)
            {
                StatusMessage = "Selecione um destino válido: pesquise pelo código ICAO ou pelo nome da cidade.";
                return;
            }

            if (_pilot == null)
            {
                Views.AppMessageBox.Show("Perfil de piloto não encontrado.", "Erro de Perfil", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (_aircraft == null)
            {
                Views.AppMessageBox.Show("Você precisa ter uma aeronave ativa selecionada no seu Hangar para realizar o translado.", "Aeronave Necessária", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Aeronave destruída, interditada ou com peça que bloqueia voo não pode ser trasladada (mesma regra do "Iniciar voo")
            var dispatchComponents = await _context.AircraftComponents.AsNoTracking().Where(c => c.PilotAircraftId == _aircraft.Id).ToListAsync();
            var dispatchParts = await _context.AircraftParts.AsNoTracking().Where(p => p.PilotAircraftId == _aircraft.Id).ToListAsync();
            var dispatchBlock = FlightCareer.Domain.Components.FlightDispatchCheck.Evaluate(
                _aircraft, dispatchComponents, dispatchParts, FlightCareer.Domain.Parts.PartCatalog.LoadDefault());
            if (dispatchBlock != null)
            {
                Views.AppMessageBox.Show(dispatchBlock.Message, dispatchBlock.Title, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!CanAffordJump)
            {
                Views.AppMessageBox.Show($"Saldo insuficiente! Você precisa de {TotalJumpCost:C2}, mas seu saldo atual é {PilotBalance:C2}.", "Saldo Insuficiente", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = Views.AppMessageBox.Show(
                $"CONFIRMAÇÃO DE TRANSLADO IMEDIATO (PULAR)\n\n" +
                $"Origem: {OriginIcao}\n" +
                $"Destino: {_destAirport.ICAO} ({_destAirport.Name})\n" +
                $"Distância: {DistanceNM:F0} NM (~{EstimatedHours:F1}h)\n\n" +
                $"DETALHAMENTO DO CUSTO:\n" +
                $"- Combustível ({EstimatedFuelGallons:F1} GAL): {JumpFuelCost:C2}\n" +
                $"- Diária do Piloto de Translado: {JumpPilotFee:C2}\n" +
                $"- Taxas de Despacho e Rampa: {JumpHandlingFee:C2}\n" +
                $"TOTAL A PAGAR: {TotalJumpCost:C2}\n\n" +
                $"ATENÇÃO: A aeronave {AircraftPrefix} terá o desgaste de {EstimatedHours:F1}h aplicado ao motor/célula. Como o voo foi terceirizado, NÃO serão adicionadas horas nem XP ao seu perfil de piloto.\n\nDeseja pagar e reposicionar agora?",
                "Confirmar Translado Imediato",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                // 1. Debitar saldo
                _pilot.Balance -= TotalJumpCost;

                // 2. Reposicionar a aeronave; o piloto só vai junto quando ela é a ativa
                bool isActive = _pilot.ActiveAircraftId == _aircraft.Id;
                if (isActive) _pilot.CurrentAirportICAO = _destAirport.ICAO;
                _aircraft.CurrentLocationICAO = _destAirport.ICAO;

                // 3. Aplicar desgaste de horas na aeronave
                _aircraft.CurrentAirframeHours += EstimatedHours;
                _aircraft.EngineTboRemainingHours = Math.Max(0, _aircraft.EngineTboRemainingHours - EstimatedHours);
                _aircraft.HoursUntilNext50hInspection = Math.Max(0, _aircraft.HoursUntilNext50hInspection - EstimatedHours);
                _aircraft.HoursUntilNext100hInspection = Math.Max(0, _aircraft.HoursUntilNext100hInspection - EstimatedHours);

                if (_aircraft.HoursUntilNext100hInspection <= 0)
                {
                    _aircraft.IsInterdicted = true;
                    _aircraft.InterdictionReason = "Inspeção Anual Vencida durante Translado";
                }

                // 4. Registrar transação financeira
                _context.FinancialTransactions.Add(new FinancialTransaction
                {
                    Id = Guid.NewGuid(),
                    PilotId = _pilot.Id,
                    Date = DateTime.Now,
                    Type = TransactionType.Expense,
                    Category = "Translado",
                    Description = $"TRANSLADO IMEDIATO: {OriginIcao} ➔ {_destAirport.ICAO} ({DistanceNM:F0} NM) - Piloto Terceirizado e Combustível",
                    Amount = TotalJumpCost
                });

                await _context.SaveChangesAsync();

                Views.AppToast.Show("Translado concluído", isActive
                    ? $"{AircraftPrefix} e sua empresa agora estão em {_destAirport.ICAO} ({_destAirport.Name})."
                    : $"{AircraftPrefix} agora está em {_destAirport.ICAO} ({_destAirport.Name}). Você continua em {_pilot.CurrentAirportICAO}.");

                _onFerryCompleted?.Invoke();
                window?.Close();
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"Erro ao processar translado: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
