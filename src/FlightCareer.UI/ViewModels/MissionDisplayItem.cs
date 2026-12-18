using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Weather;
using CommunityToolkit.Mvvm.ComponentModel;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;
using FlightCareer.Infrastructure.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FlightCareer.UI.ViewModels
{
    public partial class MissionDisplayItem : ObservableObject
    {
        public Mission Mission { get; }

        public Guid Id => Mission.Id;
        public string Title => Mission.Title;
        public string Description => Mission.Description;
        public string OriginICAO => Mission.OriginICAO;
        public string DestinationICAO => Mission.DestinationICAO;
        public string RouteDisplay => MissionPinLayout.RouteDisplay(Mission);
        public bool HasIntermediateStops => MissionPinLayout.ExtractStopIcaos(Mission).Count > 0;

        public string CargoSummary { get; }
        public bool IsDangerousGoods { get; }
        public bool HasCargoSummary => !string.IsNullOrEmpty(CargoSummary);

        /// <summary>Linha de prazo do bônus de XP no pré-despacho (vazia em voo local).</summary>
        public string DeadlineSummary { get; } = string.Empty;
        /// <summary>Missão urgente ou do quadro médico: bônus de prazo maior, linha em destaque.</summary>
        public bool IsUrgentDeadline { get; }
        public bool HasDeadlineSummary => !string.IsNullOrEmpty(DeadlineSummary);

        // Dicionário de Códigos ICAO que divergiram entre a base DECEA/AISWEB e a base do MSFS (Asobo/NavBlue)
        public static readonly System.Collections.Generic.Dictionary<string, string> MsfsIcaoAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            { "SBPG", "SSZW" }, // Ponta Grossa - PR (Comandante Antonio Amilton Beraldo)
            { "SBCA", "SSKW" }, // Cascavel - PR (Adalberto Mendes da Silva)
            { "SBTD", "SSTW" }, // Toledo - PR (Luiz dal Canalle Filho)
            { "SBPO", "SSPB" }, // Pato Branco - PR (Juvenal Cardoso)
            { "SBPF", "SSPF" }, // Passo Fundo - RS (Lauro Kurtz)
            { "SBNM", "SSAN" }  // Santo Ângelo - RS (Sepé Tiaraju)
        };

        public string? MsfsAliasIcao
        {
            get
            {
                if (!string.IsNullOrEmpty(Mission.DestinationMsfsIdent) && !string.Equals(DestinationICAO, Mission.DestinationMsfsIdent, StringComparison.OrdinalIgnoreCase))
                    return Mission.DestinationMsfsIdent;

                return MsfsIcaoAliases.TryGetValue(DestinationICAO, out var alias) ? alias : null;
            }
        }

        public bool HasMsfsAlias => !string.IsNullOrEmpty(MsfsAliasIcao);
        public string MsfsBadgeText => HasMsfsAlias ? $"MSFS: {MsfsAliasIcao}" : string.Empty;
        public string DestinationIcaoWithMsfsNotice => HasMsfsAlias ? $"{DestinationICAO} (MSFS: {MsfsAliasIcao})" : DestinationICAO;
        public string DestinationTooltip
        {
            get
            {
                string info;
                if (string.IsNullOrWhiteSpace(DestinationCity) || string.Equals(DestinationCity, "Destino", StringComparison.OrdinalIgnoreCase))
                {
                    info = DestinationName;
                }
                else if (string.Equals(DestinationName, DestinationCity, StringComparison.OrdinalIgnoreCase))
                {
                    info = DestinationName;
                }
                else
                {
                    info = $"{DestinationName} - {DestinationCity}";
                }

                return HasMsfsAlias 
                    ? $"{info}\n💡 MSFS 2024: No simulador, este aeroporto utiliza o código '{MsfsAliasIcao}'."
                    : info;
            }
        }

        public double DistanceNM => Mission.DistanceNM;
        public double PayloadLbs => Mission.PayloadLbs;
        public int PassengerCount => Mission.PassengerCount;
        public double LuggageWeightLbs => Mission.LuggageWeightLbs;
        public double CargoWeightLbs => Mission.CargoWeightLbs;
        public double RewardMoney => Mission.RewardMoney;
        public int ExperienceGain => Mission.ExperienceGain;
        public CareerPhase RequiredPhase => Mission.RequiredPhase;
        [Obsolete("Utilize RequiredPhase")]
        public PilotCategory RequiredCategory => Mission.RequiredCategory;
        public string MissionCategoryType => Mission.MissionCategoryType;
        public DateTime ExpirationTime => Mission.ExpirationTime;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(DestinationTooltip))]
        private string _destinationName = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(DestinationTooltip))]
        private string _destinationCity = string.Empty;
        [ObservableProperty] private string _destinationCountry = string.Empty;
        [ObservableProperty] private double _destLat;
        [ObservableProperty] private double _destLon;
        [ObservableProperty] private int _destTier = 3;

        [ObservableProperty] private bool _isSelectedForBatch;
        [ObservableProperty] private bool _isOverweight;
        [ObservableProperty] private bool _isEligibleForPilot = true;
        [ObservableProperty] private string _ineligibilityReason = string.Empty;
        /// <summary>Fase exigida, em texto curto, para o selo de cadeado e o botão de aceite.</summary>
        public string PhaseLockText => $"FASE {(int)RequiredPhase}";

        public event Action<MissionDisplayItem, bool>? BatchSelectionChanged;

        partial void OnIsSelectedForBatchChanged(bool value)
        {
            BatchSelectionChanged?.Invoke(this, value);
        }

        // Categoria do quadro pelo subtipo (MissionCategoryType guarda o nome da fase desde FASES-1)
        public MissionBoardKind BoardKind => MissionBoardCategory.Classify(Mission.SubId, Mission.MissionCategoryType);
        private bool IsVip => MissionCatalog.Shared.Get(Mission.SubId)?.Vip ?? false;

        // Tag Curta para Badge da Categoria
        public string CategoryShortTag => MissionBoardCategory.ShortTag(BoardKind);
        public string AircraftDisplay { get; }
        public double EstimatedHours { get; }
        public string FlightTypeDisplay { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(GameTimeWindowDisplay))]
        private DateTime? _careerClockUtc;

        public string GameTimeWindowDisplay => MissionBoardText.GameTimeWindow(CareerClockUtc, EstimatedHours);

        // Indicadores de Performance & Lucratividade
        public double ProfitPerNM => DistanceNM > 0 ? Math.Round(RewardMoney / DistanceNM, 1) : 0;
        public string ProfitPerNmDisplay => $"${ProfitPerNM:F1}/NM";

        // Badges Cromáticos Semânticos (Cores apenas para exceções/destaques; neutro sutil para padrão)
        public string SemanticBorderBrush => IsVip ? "#F59E0B" : BoardKind switch
        {
            MissionBoardKind.Medica => "#EF4444",
            MissionBoardKind.Instrucao => "#A855F7",
            MissionBoardKind.Sae => "#00E5FF",
            _ => "#2A3749" // Neutro sutil
        };

        public string SemanticBadgeBackground => IsVip ? "#2E1E05" : BoardKind switch
        {
            MissionBoardKind.Medica => "#2E1214",
            MissionBoardKind.Instrucao => "#251233",
            MissionBoardKind.Sae => "#0B2730",
            _ => "#161F2A" // Fundo neutro discreto
        };

        public string SemanticTextColor => IsVip ? "#F59E0B" : BoardKind switch
        {
            MissionBoardKind.Medica => "#EF4444",
            MissionBoardKind.Instrucao => "#C084FC",
            MissionBoardKind.Sae => "#00E5FF",
            _ => "#94A3B8" // Neutro suave
        };

        public string CategoryColor => SemanticTextColor;
        public string CategoryBadgeBackground => SemanticBadgeBackground;

        public string RequiredCategoryDisplay => RequiredPhase.GetShortName();
        public string RequiredCategoryTooltip => RequiredPhase.GetDisplayName();
        public string RequiredPhaseDisplay => RequiredPhase.GetShortName();
        public string RequiredPhaseTooltip => RequiredPhase.GetDisplayName();

        // Metadados Formatados para a Tabela e Cards Operacionais
        // Mesmo texto do cartão de informações: carga e bagagem aparecem separadas.
        private string LoadText => MissionInfoCardBuilder.Load(CargoWeightLbs, LuggageWeightLbs, null);

        public string PayloadFormatted => PassengerCount > 0 
            ? $"{PassengerCount} PAX • {PayloadLbs:N0} lbs" 
            : LoadText;

        public string MinRunwayDisplay => DestTier switch
        {
            1 => "3.000m+",
            2 => "1.800m",
            3 => "1.200m",
            _ => "800m"
        };

        public int EstimatedXp { get; private set; }
        public string XpDisplay => $"≈ {EstimatedXp} XP";
        public string FlightRulesDisplay => WeatherCategory == "IFR" ? "IFR" : "VFR";
        public string FlightRulesColor => WeatherCategory == "IFR" ? "#FF5252" : "#00E676";

        public string CargoPaxDetailChip => PassengerCount > 0 
            ? $"👥 {PassengerCount} Passageiro(s) • {LoadText}" 
            : $"📦 {LoadText}";

        // Estimativas de Pré-Despacho (calculadas com a aeronave ativa)
        [ObservableProperty] private string _eteFormatted = "--";
        [ObservableProperty] private double _estimatedFuelGallons;
        [ObservableProperty] private double _estimatedFuelLbs;

        // Dados de Despacho (QUADRO-MAPA-5B)
        public string ContractCode { get; }
        public string OriginName { get; }
        public string OriginElevationDisplay { get; }
        public string OriginRunwayDisplay { get; }
        public int DestElevationFt { get; }
        public string DestElevationDisplay { get; }
        public string DestRunwayDisplay { get; }
        public bool HasDispatchEstimate { get; }
        public string TripFuelDisplay { get; } = "—";
        public string ReserveFuelDisplay { get; } = "—";
        public string TotalFuelDisplay { get; } = "—";
        public string FuelCostDisplay { get; } = "—";
        public string FeesDisplay { get; } = "—";
        public string NetEstimateDisplay { get; } = "—";
        public string NetEstimateColor { get; } = "#8B9BAE";
        public int PayloadPercent { get; }
        public int PayloadBarValue { get; }
        public string PayloadBarColor { get; } = "#00E676";
        public string PayloadCapacityDisplay { get; } = "—";
        public string PaxCapacityDisplay { get; } = "—";
        public IReadOnlyList<string> DispatchWarnings { get; } = Array.Empty<string>();
        public bool HasDispatchWarnings => DispatchWarnings.Count > 0;
        public string FirstDispatchWarning => DispatchWarnings.Count > 0 ? DispatchWarnings[0] : string.Empty;

        // Proa / Rumo Geográfico (Initial Bearing)
        [ObservableProperty] private double _headingDegrees;
        [ObservableProperty] private string _headingCardinal = string.Empty;
        [ObservableProperty] private string _headingDisplay = "---";

        // Meteorologia Real (NOAA AviationWeather.gov)
        [ObservableProperty] private string _weatherCategory = "---";
        [ObservableProperty] private string _weatherColor = "#8B9BAE";
        [ObservableProperty] private string _weatherIcon = "🌐";
        [ObservableProperty] private string _weatherSummary = "Buscando transmissão METAR da NOAA...";
        [ObservableProperty] private string _rawMetar = string.Empty;
        [ObservableProperty] private bool _isRealMetarLoaded;
        [ObservableProperty] private bool _isNearestStationMetar;
        [ObservableProperty] private string _weatherStationIcao = string.Empty;
        [ObservableProperty] private string _destWindDisplay = "vento --";

        public string WeatherDisplay => $"{WeatherIcon} {WeatherCategory}";
        public string WeatherBadgeBg => WeatherCategory switch
        {
            "LIFR" => "#2E122A",
            "IFR" => "#2E1214",
            "MVFR" => "#2E1E05",
            "VFR" => "#0D2B1E",
            _ => "#161F2A"
        };
        public string WeatherBadgeBorder => WeatherCategory switch
        {
            "LIFR" => "#5A1E54",
            "IFR" => "#5A1E24",
            "MVFR" => "#593D0F",
            "VFR" => "#1B4D3E",
            _ => "#263545"
        };

        public string WeatherTooltip
        {
            get
            {
                if (string.IsNullOrWhiteSpace(RawMetar))
                    return WeatherSummary;

                if (IsNearestStationMetar)
                    return $"📡 METAR REAL VIA {WeatherStationIcao} (Estação mais próxima do destino):\n{RawMetar}";

                return $"📡 METAR REAL ({DestinationICAO}):\n{RawMetar}";
            }
        }

        public void ApplyRealMetar(FlightCareer.UI.Services.MetarInfo metar)
        {
            WeatherCategory = metar.FlightCategory;
            WeatherColor = metar.CategoryColor;
            WeatherIcon = metar.CategoryIcon;
            RawMetar = metar.RawMetar;
            WeatherSummary = metar.FormattedSummary;
            IsRealMetarLoaded = true;
            IsNearestStationMetar = metar.IsNearestStation;
            WeatherStationIcao = metar.IsNearestStation ? (metar.NearestStationIcao ?? metar.Icao) : metar.Icao;
            DestWindDisplay = MissionBoardText.Wind(metar.WindDir, metar.WindSpeedKt, metar.WindGustKt);

            OnPropertyChanged(nameof(WeatherDisplay));
            OnPropertyChanged(nameof(WeatherBadgeBg));
            OnPropertyChanged(nameof(WeatherBadgeBorder));
            OnPropertyChanged(nameof(WeatherTooltip));
            OnPropertyChanged(nameof(FlightRulesDisplay));
            OnPropertyChanged(nameof(FlightRulesColor));
        }

        public void ApplyMetarUnavailable()
        {
            WeatherCategory = "---";
            WeatherColor = "#8B9BAE";
            WeatherIcon = "🌐";
            RawMetar = string.Empty;
            WeatherSummary = $"METAR indisponível (sem estação a até {NearestStationSearch.MaxDistanceNm:F0} NM ou NOAA fora do ar)";
            IsNearestStationMetar = false;
            WeatherStationIcao = string.Empty;
            DestWindDisplay = "vento --";
            IsRealMetarLoaded = false;

            OnPropertyChanged(nameof(WeatherDisplay));
            OnPropertyChanged(nameof(WeatherBadgeBg));
            OnPropertyChanged(nameof(WeatherBadgeBorder));
            OnPropertyChanged(nameof(WeatherTooltip));
            OnPropertyChanged(nameof(FlightRulesDisplay));
            OnPropertyChanged(nameof(FlightRulesColor));
        }

        // Expiração do Contrato
        public string ExpirationDisplay
        {
            get
            {
                var remaining = ExpirationTime - DateTime.Now;
                if (remaining.TotalMinutes <= 0) return "EXPIRADO";
                if (remaining.TotalHours < 1) return $"{(int)remaining.TotalMinutes}m rest.";
                if (remaining.TotalHours < 24) return $"{(int)remaining.TotalHours}h {remaining.Minutes:D2}m";
                int days = (int)remaining.TotalDays;
                int hours = remaining.Hours;
                return $"{days}d {hours:D2}h";
            }
        }

        public string ExpirationColor
        {
            get
            {
                var remaining = ExpirationTime - DateTime.Now;
                if (remaining.TotalMinutes <= 0 || remaining.TotalHours < 2) return "#FF5252";
                if (remaining.TotalHours < 6) return "#FFB300";
                return "#94A3B8";
            }
        }

        public string ExpirationBadgeBg => ExpirationColor == "#FF5252" ? "#2E1214" : (ExpirationColor == "#FFB300" ? "#2E1E05" : "#161F2A");
        public string ExpirationBadgeBorder => ExpirationColor == "#FF5252" ? "#5A1E24" : (ExpirationColor == "#FFB300" ? "#593D0F" : "#263545");
        public string ExpirationTooltip => $"Validade do contrato até {ExpirationTime:dd/MM/yyyy HH:mm}";

        public MissionDisplayItem(Mission mission, Airport? destAirport, PilotAircraft? activeAircraft, CareerPhase pilotPhase, Airport? originAirport = null)
        {
            Mission = mission;
            ContractCode = MissionDispatchEstimator.ContractCode(mission.Id);
            OriginName = !string.IsNullOrWhiteSpace(originAirport?.Name) ? originAirport.Name : mission.OriginICAO;
            OriginElevationDisplay = MissionDispatchEstimator.ElevationDisplay(originAirport?.ElevationFt);
            OriginRunwayDisplay = MissionDispatchEstimator.RunwayDisplay(originAirport?.LongestRunwayFt ?? 0, originAirport?.LongestRunwayPaved ?? true);
            DestElevationFt = destAirport?.ElevationFt ?? 0;
            DestElevationDisplay = MissionDispatchEstimator.ElevationDisplay(destAirport?.ElevationFt);
            DestRunwayDisplay = MissionDispatchEstimator.RunwayDisplay(destAirport?.LongestRunwayFt ?? 0, destAirport?.LongestRunwayPaved ?? true);

            if (destAirport != null)
            {
                DestinationName = !string.IsNullOrWhiteSpace(destAirport.Name) ? destAirport.Name : mission.DestinationICAO;
                DestinationCountry = AviationDataNormalizer.ResolveCountryFromIcao(destAirport.ICAO, destAirport.Country);
                DestLat = destAirport.Latitude;
                DestLon = destAirport.Longitude;
                DestTier = destAirport.Tier;

                if (IsValidCityName(destAirport.City, DestinationCountry))
                {
                    DestinationCity = AviationDataNormalizer.CapitalizeTitle(destAirport.City.Trim());
                }
                else if (AviationDataNormalizer.TryExtractCityFromName(destAirport.Name, out var extractedCity) && !string.IsNullOrWhiteSpace(extractedCity))
                {
                    DestinationCity = extractedCity;
                }
                else if (!string.IsNullOrWhiteSpace(destAirport.Name) && !AviationDataNormalizer.IsFirCode(destAirport.Name) && destAirport.Name.Trim().Length > 2)
                {
                    DestinationCity = AviationDataNormalizer.CapitalizeTitle(destAirport.Name.Trim());
                }
                else
                {
                    DestinationCity = "Destino";
                }
            }
            else
            {
                DestinationName = mission.DestinationICAO;
                DestinationCity = "Destino";
            }

            // Cálculo de Proa / Rumo (Heading Geográfico)
            if (originAirport != null && destAirport != null)
            {
                if (string.Equals(originAirport.ICAO, destAirport.ICAO, StringComparison.OrdinalIgnoreCase))
                {
                    HeadingDegrees = 0;
                    HeadingCardinal = "LOC";
                    HeadingDisplay = "LOCAL";
                }
                else
                {
                    double bearing = CalculateBearing(originAirport.Latitude, originAirport.Longitude, destAirport.Latitude, destAirport.Longitude);
                    HeadingDegrees = Math.Round(bearing);
                    HeadingCardinal = DegreesToCardinal(bearing);
                    HeadingDisplay = $"{HeadingDegrees:000}° {HeadingCardinal}";
                }
            }
            else
            {
                HeadingDisplay = "---";
            }

            // Checagem de Homologação pela Fase
            if (mission.RequiredPhase > pilotPhase)
            {
                IsEligibleForPilot = false;
                IneligibilityReason = $"Exige {mission.RequiredPhase.GetDisplayName()}";
            }

            // Cálculos com Aeronave Ativa
            if (activeAircraft != null)
            {
                var prefix = activeAircraft.Prefix?.Trim();
                var model = activeAircraft.AircraftType?.Model?.Trim();
                if (!string.IsNullOrEmpty(prefix) && !string.IsNullOrEmpty(model))
                    AircraftDisplay = $"{prefix} · {model}";
                else if (!string.IsNullOrEmpty(prefix))
                    AircraftDisplay = prefix;
                else if (!string.IsNullOrEmpty(model))
                    AircraftDisplay = model;
                else
                    AircraftDisplay = "Sem aeronave ativa";

                var type = activeAircraft.AircraftType;
                double speed = type?.CruiseSpeedKts > 0 ? type.CruiseSpeedKts : 110.0;
                double gph = type?.FuelConsumptionGPH > 0 ? type.FuelConsumptionGPH : 8.0;
                double maxPayload = type?.MaxPayloadLbs > 0 ? type.MaxPayloadLbs : 500.0;
                int maxPax = type?.MaxPax ?? 0;
                bool hasConvertible = type?.HasConvertibleCabin ?? false;

                IsOverweight = !CabinConversion.IsMissionCompatible(
                    activeAircraft.Configuration,
                    maxPax,
                    maxPayload,
                    mission.PassengerCount,
                    mission.PayloadLbs,
                    mission.LuggageWeightLbs,
                    mission.CargoWeightLbs,
                    hasConvertible);

                double hours = Math.Max(0.1, mission.DistanceNM / speed);
                EstimatedHours = hours;
                int totalMinutes = (int)Math.Round(hours * 60.0);
                int h = totalMinutes / 60;
                int m = totalMinutes % 60;
                EteFormatted = h > 0 ? $"{h}h {m:D2}m" : $"{m} min";

                EstimatedFuelGallons = Math.Round(hours * gph, 1);
                // Densidade pelo combustível do tipo (Avgas 6,0 lb/gal; Jet A 6,7 lb/gal)
                EstimatedFuelLbs = Math.Round(new FlightCareer.Domain.ValueObjects.FuelGallons(EstimatedFuelGallons).ToWeightLbs(type?.FuelType ?? "Avgas"), 0);

                double fuelPrice = FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice(type?.FuelType ?? "AVGAS", originAirport?.Tier ?? 3);
                double fees = destAirport == null
                    ? 0.0
                    : GroundServiceCalculator.Calculate(new FeeContext(
                        destAirport.Tier,
                        destAirport.ICAO ?? string.Empty,
                        AircraftWeightSpecs.GetMtow(type?.Model, type),
                        mission.PassengerCount,
                        true,
                        0.0)).Sum(f => f.Total);
                bool dangerousWithPax = DangerousGoodsRules.Resolve(mission)?.CargoAircraftOnly == true && mission.PassengerCount > 0;
                var estimate = MissionDispatchEstimator.Estimate(new DispatchInput(
                    mission.DistanceNM, speed, gph, fuelPrice,
                    mission.PayloadLbs, maxPayload, mission.PassengerCount, maxPax,
                    type?.RangeNM ?? 0, destAirport?.LongestRunwayFt ?? 0, type?.MinRunwayLength ?? 0,
                    IsOverweight, dangerousWithPax, mission.RewardMoney, fees));

                HasDispatchEstimate = true;
                TripFuelDisplay = $"{estimate.TripFuelGal:N1} gal";
                ReserveFuelDisplay = $"{estimate.ReserveFuelGal:N1} gal";
                TotalFuelDisplay = $"{estimate.TotalFuelGal:N1} gal · {estimate.TotalFuelGal * 6.0:N0} lb";
                FuelCostDisplay = estimate.FuelCost.ToString("C0");
                FeesDisplay = estimate.Fees.ToString("C0");
                NetEstimateDisplay = estimate.NetBeforeMaintenance.ToString("C0");
                NetEstimateColor = estimate.NetBeforeMaintenance >= 0 ? "#00E676" : "#FF5252";
                PayloadPercent = estimate.PayloadPercent;
                PayloadBarValue = Math.Min(100, estimate.PayloadPercent);
                PayloadBarColor = estimate.PayloadPercent > 100 ? "#FF5252" : (estimate.PayloadPercent > 85 ? "#FFB300" : "#00E676");
                PayloadCapacityDisplay = $"{mission.PayloadLbs:N0} / {maxPayload:N0} lb ({estimate.PayloadPercent}%)";
                PaxCapacityDisplay = $"{mission.PassengerCount} / {maxPax} + piloto";
                DispatchWarnings = estimate.Warnings;
            }
            else
            {
                AircraftDisplay = "Sem aeronave ativa";
            }

            // Estimativa de XP para exibição no quadro (XP-PONTAS)
            double estSpeed = activeAircraft?.AircraftType?.CruiseSpeedKts > 0 ? activeAircraft.AircraftType.CruiseSpeedKts : 110.0;
            var def = MissionCatalog.Shared.Get(mission.SubId);
            FlightTypeDisplay = !string.IsNullOrWhiteSpace(def?.Name) ? def.Name : CategoryShortTag;
            bool isCircuitOrTgl = (def?.Generator is "local_instruction" or "tgl_circuit") || string.Equals(mission.OriginICAO, mission.DestinationICAO, StringComparison.OrdinalIgnoreCase);
            int legs = isCircuitOrTgl ? 2 : 1;
            EstimatedXp = FlightCareer.Domain.Xp.XpCalculator.Estimate(
                distanceNm: mission.DistanceNM,
                cruiseSpeedKts: estSpeed,
                missionFamilyOrSubId: mission.SubId,
                origin: null,
                destination: null,
                legs: legs,
                isLocal: isCircuitOrTgl);

            // Prazo do bônus de XP (mesma regra do fim do voo, XpCalculator › 5.3)
            IsUrgentDeadline = mission.Urgency > 1.0 || def?.Board == MissionBoardKind.Medica;
            var deadline = FlightCareer.Domain.Xp.XpDeadline.Compute(
                mission.DistanceNM, estSpeed, IsUrgentDeadline, isCircuitOrTgl);
            DeadlineSummary = deadline == null
                ? string.Empty
                : $"Prazo{(IsUrgentDeadline ? " (urgente)" : "")}: +{deadline.OnTimeBonusXp:F0} XP com voo até {FlightCareer.Domain.Xp.XpDeadline.FormatMinutes(deadline.OnTimeLimitMinutes)}"
                  + $" · +{deadline.AcceptableBonusXp:F0} XP até {FlightCareer.Domain.Xp.XpDeadline.FormatMinutes(deadline.AcceptableLimitMinutes)}";

            if (!string.IsNullOrEmpty(mission.CargoName))
            {
                var dg = DangerousGoodsRules.Resolve(mission);
                if (dg != null)
                {
                    IsDangerousGoods = true;
                    string dgSuffix = $" · perigosa classe {dg.Code} ({dg.Label})" + (dg.CargoAircraftOnly ? " · somente cargueiro" : "");
                    CargoSummary = $"Carga: {mission.CargoName}{dgSuffix}";
                }
                else
                {
                    IsDangerousGoods = false;
                    CargoSummary = $"Carga: {mission.CargoName}";
                }
            }
            else
            {
                CargoSummary = string.Empty;
                IsDangerousGoods = false;
            }
        }

        [Obsolete("Utilize o construtor com CareerPhase")]
        public MissionDisplayItem(Mission mission, Airport? destAirport, PilotAircraft? activeAircraft, PilotCategory pilotCategory, Airport? originAirport = null)
            : this(mission, destAirport, activeAircraft, (CareerPhase)(int)pilotCategory, originAirport)
        {
        }

        private static bool IsValidCityName(string? city, string? country)
        {
            if (string.IsNullOrWhiteSpace(city))
                return false;

            string trimmed = city.Trim();

            // Siglas de 2 caracteres (códigos de FIR como "SB", "SS", "K4" ou códigos ISO de país como "BR", "US") não são cidades válidas
            if (trimmed.Length <= 2)
                return false;

            if (AviationDataNormalizer.IsFirCode(trimmed))
                return false;

            if (!string.IsNullOrWhiteSpace(country) && string.Equals(trimmed, country.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        private static double CalculateBearing(double lat1, double lon1, double lat2, double lon2)
        {
            double phi1 = lat1 * Math.PI / 180.0;
            double phi2 = lat2 * Math.PI / 180.0;
            double deltaLambda = (lon2 - lon1) * Math.PI / 180.0;

            double y = Math.Sin(deltaLambda) * Math.Cos(phi2);
            double x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(deltaLambda);
            double theta = Math.Atan2(y, x);
            double bearing = (theta * 180.0 / Math.PI + 360.0) % 360.0;
            return bearing;
        }

        private static string DegreesToCardinal(double degrees)
        {
            string[] cardinals = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };
            int index = (int)Math.Round((degrees % 360.0) / 22.5) % 16;
            return cardinals[index];
        }
    }
}
