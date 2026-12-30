using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Application.Interfaces;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Repositories;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace FlightCareer.UI.ViewModels
{
    public sealed record MarketRegionOption(MarketRegion Region, string Label)
    {
        public override string ToString() => Label;
    }

    public partial class MarketViewModel : ObservableObject
    {
        private static readonly CultureInfo PtBrCulture = CultureInfo.GetCultureInfo("pt-BR");

        private readonly AppDbContext _context;
        private readonly IPilotRepository _pilotRepository;
        private readonly IMarketSimulationService _marketService;
        private readonly ComponentCatalog _componentCatalog;
        private string _currentPilotName = string.Empty;
        private string? _baseCountry;
        private AircraftBlueprint? _selectedOfferBlueprint;

        [ObservableProperty] private ObservableCollection<MarketOffer> _offers = new();
        [ObservableProperty] 
        [NotifyCanExecuteChangedFor(nameof(BuyCommand))]
        private MarketOffer? _selectedOffer;
        
        [ObservableProperty] private bool _isLoading;
        [ObservableProperty] private double _userBalance;
        [ObservableProperty] private string _searchText = string.Empty;

        // Filtros rápidos e Ordenação
        [ObservableProperty] private string _selectedCategoryFilter = "TODAS";
        [ObservableProperty] private IReadOnlyList<MarketRegionOption> _regionOptions = BuildRegionOptions(null);
        [ObservableProperty] private MarketRegionOption? _selectedRegion;
        [ObservableProperty] private string _selectedSortOption = "MENOR PREÇO";
        public IReadOnlyList<string> SortOptions { get; } = new[]
        {
            "MENOR PREÇO",
            "MAIS PRÓXIMAS",
            "MAIOR CONDIÇÃO",
            "MENOS HORAS (TTAF)",
            "MELHORES OPORTUNIDADES"
        };

        [RelayCommand]
        private void SetCategoryFilter(string? category)
        {
            if (!string.IsNullOrWhiteSpace(category))
            {
                SelectedCategoryFilter = category;
            }
        }

        [RelayCommand]
        private void SelectTab(object? parameter)
        {
            if (parameter is int idx)
            {
                SelectedTab = idx;
            }
            else if (parameter != null && int.TryParse(parameter.ToString(), out int parsed))
            {
                SelectedTab = parsed;
            }
        }

        // Abas: 0 = Comprar, 1 = Vender
        [ObservableProperty] private int _selectedTab = 0;
        [ObservableProperty] private ObservableCollection<PlayerAircraftSaleItem> _playerAircraftsForSale = new();
        [ObservableProperty] private PlayerAircraftSaleItem? _selectedPlayerAircraft;

        private List<MarketOffer> _allOffers = new();

        public MarketViewModel(
            AppDbContext context, 
            IPilotRepository pilotRepository, 
            IMarketSimulationService marketService,
            ComponentCatalog componentCatalog)
        {
            _context = context;
            _pilotRepository = pilotRepository;
            _marketService = marketService;
            _componentCatalog = componentCatalog;
            _selectedRegion = _regionOptions[0];
        }

        public async Task InitializeAsync(string pilotName, double balance)
        {
            _currentPilotName = pilotName;
            UserBalance = balance;
            
            await _marketService.EnsureMarketInitializedAsync();
            await _marketService.ProcessSimulationTicksAsync();
            
            await LoadOffersAsync();
            await LoadPlayerAircraftsForSaleAsync();
        }

        partial void OnSearchTextChanged(string value) => ApplyFilter();
        partial void OnSelectedCategoryFilterChanged(string value) => ApplyFilter();
        partial void OnSelectedRegionChanged(MarketRegionOption? value) => ApplyFilter();
        partial void OnSelectedSortOptionChanged(string value) => ApplyFilter();

        private static IReadOnlyList<MarketRegionOption> BuildRegionOptions(string? baseCountry)
        {
            string? name = AircraftRegistrations.Default.For(baseCountry)?.Name;
            string homeLabel = string.IsNullOrWhiteSpace(name)
                ? "SÓ PAÍS DA BASE"
                : $"SÓ {name.Trim().ToUpper(PtBrCulture)}";

            return new[]
            {
                new MarketRegionOption(MarketRegion.All, "TODOS OS PAÍSES"),
                new MarketRegionOption(MarketRegion.HomeCountry, homeLabel),
                new MarketRegionOption(MarketRegion.HomeContinent, "MEU CONTINENTE")
            };
        }

        partial void OnSelectedTabChanged(int value)
        {
            if (value == 1)
            {
                _ = LoadPlayerAircraftsForSaleAsync();
            }
        }

        partial void OnSelectedOfferChanged(MarketOffer? value)
        {
            _selectedOfferBlueprint = value == null
                ? null
                : HangarBlueprints.Default.Resolve(value.BaseType?.Model, _componentCatalog.ResolveEngineClass(value.BaseType));

            OnPropertyChanged(nameof(BuyButtonText));
            OnPropertyChanged(nameof(BalanceAfterPurchase));
            OnPropertyChanged(nameof(BalanceAfterPurchaseText));
            OnPropertyChanged(nameof(IsBalanceAfterPurchaseNegative));
            OnPropertyChanged(nameof(SelectedOfferBlueprint));
        }

        partial void OnUserBalanceChanged(double value)
        {
            BuyCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(BuyButtonText));
            OnPropertyChanged(nameof(BalanceAfterPurchase));
            OnPropertyChanged(nameof(BalanceAfterPurchaseText));
            OnPropertyChanged(nameof(IsBalanceAfterPurchaseNegative));
        }

        partial void OnPlayerAircraftsForSaleChanged(ObservableCollection<PlayerAircraftSaleItem> value)
        {
            OnPropertyChanged(nameof(FleetTotalValue));
            OnPropertyChanged(nameof(ActiveListingsCount));
        }

        public double BalanceAfterPurchase => SelectedOffer != null ? UserBalance - SelectedOffer.SalePrice : UserBalance;

        public string BalanceAfterPurchaseText => SelectedOffer == null
            ? "—"
            : BalanceAfterPurchase < 0
                ? $"-${Math.Abs(BalanceAfterPurchase):N2}"
                : $"${BalanceAfterPurchase:N2}";

        public bool IsBalanceAfterPurchaseNegative => SelectedOffer != null && BalanceAfterPurchase < 0;

        public double FleetTotalValue => PlayerAircraftsForSale.Sum(a => a.GrossValue);

        public int ActiveListingsCount => PlayerAircraftsForSale.Count(a => a.IsListed);

        public AircraftBlueprint? SelectedOfferBlueprint => _selectedOfferBlueprint;

        partial void OnSelectedPlayerAircraftChanged(PlayerAircraftSaleItem? value)
        {
            OnPropertyChanged(nameof(SellButtonText));
        }

        private void ApplyFilter()
        {
            var query = _allOffers.AsEnumerable();

            // 1. Filtro textual
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                var term = SearchText.Trim().ToLowerInvariant();
                query = query.Where(o =>
                    (o.BaseType?.Model != null && o.BaseType.Model.ToLowerInvariant().Contains(term)) ||
                    (o.BaseType?.Type != null && o.BaseType.Type.ToLowerInvariant().Contains(term)) ||
                    (o.CategoryBadge != null && o.CategoryBadge.ToLowerInvariant().Contains(term)) ||
                    (o.Prefix != null && o.Prefix.ToLowerInvariant().Contains(term)) ||
                    o.Location.ToLowerInvariant().Contains(term) ||
                    o.LocationIdent.ToLowerInvariant().Contains(term));
            }

            // 2. Filtro rápido de categoria
            if (!string.IsNullOrWhiteSpace(SelectedCategoryFilter) && SelectedCategoryFilter != "TODAS")
            {
                if (SelectedCategoryFilter == "MONOMOTOR")
                {
                    query = query.Where(o => o.CategoryBadge.Contains("Monomotor", StringComparison.OrdinalIgnoreCase) ||
                                             o.CategoryBadge.Contains("STOL", StringComparison.OrdinalIgnoreCase));
                }
                else if (SelectedCategoryFilter == "BIMOTOR")
                {
                    query = query.Where(o => o.CategoryBadge.Contains("Bimotor", StringComparison.OrdinalIgnoreCase));
                }
                else if (SelectedCategoryFilter == "TURBOÉLICE")
                {
                    query = query.Where(o => o.CategoryBadge.Contains("Turboélice", StringComparison.OrdinalIgnoreCase));
                }
                else if (SelectedCategoryFilter == "JATO")
                {
                    query = query.Where(o => o.CategoryBadge.Contains("Jato", StringComparison.OrdinalIgnoreCase));
                }
                else if (SelectedCategoryFilter == "ATÉ $100K")
                {
                    query = query.Where(o => o.SalePrice <= 100000.0);
                }
            }

            // 3. Filtro de região (vale também para vendidos)
            var activeRegion = SelectedRegion?.Region ?? MarketRegion.All;
            if (activeRegion != MarketRegion.All)
            {
                query = query.Where(o => MarketRegionFilter.Matches(activeRegion, o.Country, _baseCountry));
            }

            // 4. Ordenação
            query = SelectedSortOption switch
            {
                "MAIOR CONDIÇÃO" => query.OrderBy(o => o.IsSold).ThenByDescending(o => o.AverageCondition),
                "MAIS PRÓXIMAS" => query.OrderBy(o => o.IsSold).ThenBy(o => o.DistanceNm ?? double.MaxValue),
                "MENOS HORAS (TTAF)" => query.OrderBy(o => o.IsSold).ThenBy(o => o.AirframeHours),
                "MELHORES OPORTUNIDADES" => query.OrderBy(o => o.IsSold).ThenByDescending(o => o.DealRatio),
                _ => query.OrderBy(o => o.IsSold).ThenBy(o => o.SalePrice) // Padrão: "MENOR PREÇO"
            };

            var filtered = query.ToList();
            Offers = new ObservableCollection<MarketOffer>(filtered);

            if (SelectedOffer == null || !Offers.Contains(SelectedOffer))
            {
                SelectedOffer = Offers.FirstOrDefault(o => !o.IsSold) ?? Offers.FirstOrDefault();
            }
        }

        public async Task LoadOffersAsync()
        {
            IsLoading = true;
            try
            {
                var activeListings = await _marketService.GetActiveListingsAsync();
                var recentlySold = await _marketService.GetRecentlySoldListingsAsync(5);

                var generatedOffers = new List<MarketOffer>();

                foreach (var l in activeListings)
                {
                    generatedOffers.Add(new MarketOffer
                    {
                        Id = l.Id,
                        BaseType = l.AircraftType ?? new AircraftType(),
                        Prefix = l.Prefix,
                        EngineCondition = l.EngineCondition,
                        TiresCondition = l.TiresCondition,
                        AirframeCondition = l.AirframeCondition,
                        AvionicsCondition = l.AvionicsCondition,
                        AirframeHours = l.AirframeHours,
                        YearOfManufacture = l.YearOfManufacture,
                        TboHours = l.TboHours,
                        TsmoHours = l.TsmoHours,
                        StructuralIncidentHistory = l.StructuralIncidentHistory,
                        CategoryBadge = l.AircraftType != null ? MarketCategoryClassifier.Classify(l.AircraftType) : l.CategoryBadge,
                        FuelAmount = l.FuelAmount,
                        SalePrice = l.AskingPrice,
                        BaseMarketValue = l.BaseMarketValue,
                        OriginalAskingPrice = l.OriginalAskingPrice,
                        PriceDropsCount = l.PriceDropsCount,
                        IsSold = false,
                        SoldAtUtc = null,
                        IsPlayerOwned = l.IsPlayerOwned,
                        PlayerAircraftId = l.PlayerAircraftId
                    });
                }

                foreach (var s in recentlySold)
                {
                    generatedOffers.Add(new MarketOffer
                    {
                        Id = s.Id,
                        BaseType = s.AircraftType ?? new AircraftType(),
                        Prefix = s.Prefix,
                        EngineCondition = s.EngineCondition,
                        TiresCondition = s.TiresCondition,
                        AirframeCondition = s.AirframeCondition,
                        AvionicsCondition = s.AvionicsCondition,
                        AirframeHours = s.AirframeHours,
                        YearOfManufacture = s.YearOfManufacture,
                        TboHours = s.TboHours,
                        TsmoHours = s.TsmoHours,
                        StructuralIncidentHistory = s.StructuralIncidentHistory,
                        CategoryBadge = s.AircraftType != null ? MarketCategoryClassifier.Classify(s.AircraftType) : s.CategoryBadge,
                        FuelAmount = s.FuelAmount,
                        SalePrice = s.AskingPrice,
                        BaseMarketValue = s.BaseMarketValue,
                        OriginalAskingPrice = s.OriginalAskingPrice,
                        PriceDropsCount = s.PriceDropsCount,
                        IsSold = true,
                        SoldAtUtc = s.SoldAtUtc,
                        IsPlayerOwned = s.IsPlayerOwned,
                        PlayerAircraftId = s.PlayerAircraftId
                    });
                }

                var locations = await _marketService.GetListingLocationsAsync(activeListings.Concat(recentlySold).ToList(), _currentPilotName);
                var pilotAirport = await (from p in _context.Pilots.AsNoTracking()
                                          join a in _context.Airports.AsNoTracking() on p.CurrentAirportICAO equals a.ICAO
                                          where p.Name == _currentPilotName
                                          select a).FirstOrDefaultAsync();
                string? baseCountry = await (from p in _context.Pilots.AsNoTracking()
                                             join a in _context.Airports.AsNoTracking() on p.InitialBaseICAO equals a.ICAO
                                             where p.Name == _currentPilotName
                                             select a.Country).FirstOrDefaultAsync();
                foreach (var offer in generatedOffers)
                {
                    if (!locations.TryGetValue(offer.Id, out var location)) continue;
                    offer.Location = location.Text;
                    offer.LocationIdent = location.Ident;
                    offer.Country = location.Country;
                    if (pilotAirport != null)
                    {
                        offer.DistanceNm = FlightCareer.Domain.Utils.LocationUtils.CalculateDistance(
                            pilotAirport.Latitude, pilotAirport.Longitude, location.Latitude, location.Longitude);
                    }
                }

                MarketRegion currentRegion = SelectedRegion?.Region ?? MarketRegion.All;
                _baseCountry = baseCountry;
                var newOptions = BuildRegionOptions(baseCountry);
                if (!RegionOptions.SequenceEqual(newOptions))
                {
                    RegionOptions = newOptions;
                }
                SelectedRegion = RegionOptions.FirstOrDefault(o => o.Region == currentRegion) ?? RegionOptions[0];

                _allOffers = generatedOffers;
                ApplyFilter();
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"Não foi possível carregar o mercado.\n\n{ex.Message}", "Erro no mercado", Views.DialogKind.Danger);
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task LoadPlayerAircraftsForSaleAsync()
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            try
            {
                var pilot = await _context.Pilots
                    .Include(p => p.Hangar)
                    .ThenInclude(a => a.AircraftType)
                    .FirstOrDefaultAsync(p => p.Name == _currentPilotName);

                if (pilot?.Hangar != null)
                {
                    var playerListings = await _marketService.GetPlayerActiveListingsAsync(_currentPilotName);

                    var saleItems = new List<PlayerAircraftSaleItem>();
                    foreach (var a in pilot.Hangar)
                    {
                        if (InsuredHull.IsDestroyed(a)) continue;

                        int year = AircraftValuation.ResolveYear(a);
                        double baseVal = a.AircraftType != null
                            ? _marketService.CalculateBaseMarketValue(
                                a.AircraftType,
                                a.EngineCondition,
                                a.TiresCondition,
                                a.AirframeCondition,
                                a.AvionicsCondition,
                                year,
                                a.CurrentAirframeHours)
                            : 0.0;

                        var existingListing = playerListings.FirstOrDefault(l => l.PlayerAircraftId == a.Id);

                        saleItems.Add(new PlayerAircraftSaleItem
                        {
                            Aircraft = a,
                            CalculatedBaseValue = baseVal,
                            AskingPrice = existingListing != null ? existingListing.AskingPrice : baseVal,
                            IsListed = existingListing != null,
                            ListingId = existingListing?.Id
                        });
                    }

                    PlayerAircraftsForSale = new ObservableCollection<PlayerAircraftSaleItem>(saleItems);
                    if (SelectedPlayerAircraft == null || !PlayerAircraftsForSale.Contains(SelectedPlayerAircraft))
                    {
                        SelectedPlayerAircraft = PlayerAircraftsForSale.FirstOrDefault();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MarketViewModel] Erro ao carregar frota para venda: {ex.Message}");
            }
        }

        public string BuyButtonText
        {
            get
            {
                if (SelectedOffer == null) return "SELECIONE UMA AERONAVE";
                if (SelectedOffer.IsSold) return "AERONAVE VENDIDA (INDISPONÍVEL)";
                if (UserBalance < SelectedOffer.SalePrice) return "SALDO INSUFICIENTE";
                return $"COMPRAR POR {SelectedOffer.SalePrice:C2}";
            }
        }

        public string SellButtonText
        {
            get
            {
                if (SelectedPlayerAircraft == null) return "SELECIONE UMA AERONAVE DA SUA FROTA";
                return $"VENDER AERONAVE POR {SelectedPlayerAircraft.NetValue:C2}";
            }
        }

        [RelayCommand(CanExecute = nameof(CanBuy))]
        private async Task Buy()
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            if (SelectedOffer == null) return;

            if (SelectedOffer.IsSold)
            {
                Views.AppMessageBox.Show("Esta aeronave já foi arrematada por outro comprador!", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = Views.AppMessageBox.Show(
                $"Confirmar a compra do {SelectedOffer.BaseType?.Model} ({SelectedOffer.Prefix}) por {SelectedOffer.SalePrice:C2}?\n\nO avião fica em {SelectedOffer.Location} ({SelectedOffer.AirportText}). Para usá-lo, vá até lá pelo Hangar.", 
                "Mercado de Aeronaves", 
                MessageBoxButton.YesNo, 
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            try
            {
                var (success, message, aircraft) = await _marketService.BuyMarketListingAsync(SelectedOffer.Id, _currentPilotName);

                if (!success)
                {
                    Views.AppMessageBox.Show(message, "Falha na Transação", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Atualizar Saldo do Piloto
                var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Name == _currentPilotName);
                if (pilot != null)
                {
                    UserBalance = pilot.Balance;
                }

                Views.AppToast.Show("Compra concluída", message);

                // Remover ou atualizar status da oferta
                var offerToRemove = SelectedOffer;
                SelectedOffer = null;
                if (offerToRemove != null)
                {
                    _allOffers.Remove(offerToRemove);
                    Offers.Remove(offerToRemove);
                }

                OnPropertyChanged(nameof(BuyButtonText));

                // Se a aba de venda estiver ativa, atualiza
                if (SelectedTab == 1)
                {
                    await LoadPlayerAircraftsForSaleAsync();
                }

                // Atualizar MainWindow se estiver aberta
                if (System.Windows.Application.Current.MainWindow?.DataContext is MainViewModel mainVM && pilot != null)
                {
                    await mainVM.InitializeForPilotAsync(pilot.Name);
                }
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"A transação não foi concluída.\n\n{ex.Message}", "Falha na transação", Views.DialogKind.Danger);
            }
        }

        private bool CanBuy => SelectedOffer != null && !SelectedOffer.IsSold && UserBalance >= SelectedOffer.SalePrice;

        [RelayCommand]
        public Task Sell(object? parameter) => SellAircraft(parameter);

        [RelayCommand]
        public async Task SellAircraft(object? parameter)
        {
            _context.ChangeTracker.Clear(); // Contexto de longa duração: descarta entidades em cache para ler o estado atual do banco
            PilotAircraft? aircraft = null;

            if (parameter is PlayerAircraftSaleItem item)
            {
                aircraft = item.Aircraft;
            }
            else if (parameter is PilotAircraft pa)
            {
                aircraft = pa;
            }
            else if (SelectedPlayerAircraft != null)
            {
                aircraft = SelectedPlayerAircraft.Aircraft;
            }

            if (aircraft == null)
            {
                Views.AppToast.Show("Selecione uma aeronave para vender", kind: Views.DialogKind.Warning);
                return;
            }

            var pilot = await _context.Pilots
                .Include(p => p.Hangar)
                .ThenInclude(a => a.AircraftType)
                .FirstOrDefaultAsync(p => p.Name == _currentPilotName);

            if (pilot == null)
            {
                Views.AppMessageBox.Show("Perfil de piloto não encontrado.", "Erro de perfil", Views.DialogKind.Danger);
                return;
            }

            var dbAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == aircraft.Id);
            if (InsuredHull.IsDestroyed(dbAircraft ?? aircraft))
            {
                Views.AppMessageBox.Show(
                    "Aeronave destruída não pode ser vendida. Acione o seguro ou descarte-a no Hangar.",
                    "Aviso",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                await LoadPlayerAircraftsForSaleAsync();
                return;
            }

            int year = AircraftValuation.ResolveYear(aircraft);
            double grossValue = aircraft.AircraftType != null
                ? _marketService.CalculateBaseMarketValue(
                    aircraft.AircraftType,
                    aircraft.EngineCondition,
                    aircraft.TiresCondition,
                    aircraft.AirframeCondition,
                    aircraft.AvionicsCondition,
                    year,
                    aircraft.CurrentAirframeHours)
                : 0.0;

            if (grossValue <= 0)
            {
                double avgCondition = (aircraft.EngineCondition + aircraft.TiresCondition + aircraft.AirframeCondition + aircraft.AvionicsCondition) / 4.0;
                double basePrice = aircraft.AircraftType?.PurchasePrice ?? 0;
                grossValue = Math.Round(basePrice * (avgCondition / 100.0) * 0.9, 2);
            }

            double netAmount = AircraftValuation.InstantSaleNet(grossValue);
            double discount = Math.Round(grossValue - netAmount, 2);
            int discountPct = AircraftValuationRules.Default.InstantSaleDiscountPercent;

            var confirm = Views.AppMessageBox.Show(
                $"Confirmar a LIQUIDAÇÃO IMEDIATA da aeronave {aircraft.AircraftType?.Model} ({aircraft.Prefix})?\n\n" +
                $"• Avaliação de Mercado Justo: ${grossValue:N2}\n" +
                $"• Desconto da venda imediata ({discountPct}%): -${discount:N2}\n" +
                $"• Valor Líquido a Receber: ${netAmount:N2}\n\n" +
                $"A aeronave será removida da frota da sua empresa com crédito imediato em conta.",
                "Confirmação de Venda de Aeronave",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                // Se houver anúncio ativo no mercado, cancela
                var activeListing = await _context.MarketListings
                    .FirstOrDefaultAsync(l => l.PlayerAircraftId == aircraft.Id && !l.IsSold);
                if (activeListing != null)
                {
                    _context.MarketListings.Remove(activeListing);
                }

                // Se for a aeronave ativa, desvincula
                if (pilot.ActiveAircraftId == aircraft.Id)
                {
                    pilot.ActiveAircraftId = null;
                }

                // Creditar saldo líquido
                pilot.Balance += netAmount;
                UserBalance = pilot.Balance;

                // Registrar transação financeira de receita
                _context.FinancialTransactions.Add(new FinancialTransaction
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilot.Id,
                    Date = DateTime.Now,
                    Amount = netAmount,
                    Type = TransactionType.Income,
                    Category = "Venda de Aeronave",
                    Description = $"Liquidação de Aeronave: {aircraft.AircraftType?.Model ?? "Aeronave"} ({aircraft.Prefix})"
                });

                // Remover do banco
                var entityToRemove = await _context.PilotAircrafts.FirstOrDefaultAsync(a => a.Id == aircraft.Id);
                if (entityToRemove != null)
                {
                    _context.PilotAircrafts.Remove(entityToRemove);
                }

                await _context.SaveChangesAsync();

                Views.AppToast.Show("Venda realizada", $"${netAmount:N2} creditados no caixa da sua empresa.");

                await LoadPlayerAircraftsForSaleAsync();
                OnPropertyChanged(nameof(BuyButtonText));
                OnPropertyChanged(nameof(SellButtonText));

                // Atualizar MainWindow se estiver aberta
                if (System.Windows.Application.Current.MainWindow?.DataContext is MainViewModel mainVM)
                {
                    await mainVM.InitializeForPilotAsync(pilot.Name);
                }
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"Falha ao processar a venda: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        [RelayCommand]
        public async Task ListOnMarket(PlayerAircraftSaleItem? item)
        {
            var target = item ?? SelectedPlayerAircraft;
            if (target == null || target.Aircraft == null)
            {
                Views.AppToast.Show("Selecione uma aeronave para anunciar", kind: Views.DialogKind.Warning);
                return;
            }

            double asking = target.AskingPrice > 0 ? target.AskingPrice : target.GrossValue;

            var (success, message, listing) = await _marketService.ListPlayerAircraftAsync(target.Aircraft.Id, _currentPilotName, asking);
            if (!success)
            {
                Views.AppMessageBox.Show(message, "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Views.AppToast.Show("Anúncio publicado", message);
            await LoadPlayerAircraftsForSaleAsync();
            await LoadOffersAsync();
        }

        [RelayCommand]
        public async Task CancelListing(PlayerAircraftSaleItem? item)
        {
            var target = item ?? SelectedPlayerAircraft;
            if (target == null || !target.ListingId.HasValue)
            {
                Views.AppToast.Show("Sem anúncio ativo para cancelar", kind: Views.DialogKind.Warning);
                return;
            }

            var (success, message) = await _marketService.CancelPlayerListingAsync(target.ListingId.Value, _currentPilotName);
            if (!success)
            {
                Views.AppMessageBox.Show(message, "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Views.AppToast.Show("Anúncio cancelado", "A aeronave permanece no seu hangar.");
            await LoadPlayerAircraftsForSaleAsync();
            await LoadOffersAsync();
        }
    }
}
