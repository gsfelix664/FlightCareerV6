using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using System;

namespace FlightCareer.UI.Models
{
    public class MarketOffer
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public AircraftType BaseType { get; set; } = null!;
        public string Prefix { get; set; } = string.Empty;
        
        // Estados (0 a 100)
        public double EngineCondition { get; set; }
        public double TiresCondition { get; set; }
        public double AirframeCondition { get; set; }
        public double AvionicsCondition { get; set; } = 100;
        public double AirframeHours { get; set; }
        public double FuelAmount { get; set; }

        public int YearOfManufacture { get; set; } = 1995;
        public double TsmoHours { get; set; } = 0;
        public double TboHours { get; set; } = 500;
        public string StructuralIncidentHistory { get; set; } = "Sem histórico de incidentes estruturais";
        public string CategoryBadge { get; set; } = "Monomotor Pistão";
        /// <summary>Onde o avião está e fica depois da compra: "Cidade/UF, país".</summary>
        public string Location { get; set; } = "—";
        public string LocationIdent { get; set; } = "—";
        public string? Country { get; set; }
        /// <summary>Distância até o piloto; nulo sem posição conhecida.</summary>
        public double? DistanceNm { get; set; }
        public string AirportText => DistanceNm is double nm ? $"{LocationIdent} · {nm:N0} NM" : LocationIdent;
        public string Manufacturer => FlightCareer.Domain.Economy.AircraftManufacturers.Resolve(BaseType?.Model);

        public double AverageCondition => (EngineCondition + TiresCondition + AirframeCondition + AvionicsCondition) / 4.0;
        public double EstimatedPostBuyCost => Math.Round(Math.Max(0, (100 - AverageCondition) * 120.0), 2);

        public string AirframeConditionText => MarketConditionHelper.ConditionText(AirframeCondition);
        public string AirframeConditionColor => MarketConditionHelper.ConditionColor(AirframeCondition);
        public string EngineConditionText => MarketConditionHelper.ConditionText(EngineCondition);
        public string EngineConditionColor => MarketConditionHelper.ConditionColor(EngineCondition);
        public string TiresConditionText => MarketConditionHelper.ConditionText(TiresCondition);
        public string TiresConditionColor => MarketConditionHelper.ConditionColor(TiresCondition);
        public string AvionicsConditionText => MarketConditionHelper.ConditionText(AvionicsCondition);
        public string AvionicsConditionColor => MarketConditionHelper.ConditionColor(AvionicsCondition);

        public int AirframeLevel => MarketDisplayMath.ConditionLevel(AirframeCondition);
        public int EngineLevel => MarketDisplayMath.ConditionLevel(EngineCondition);
        public int TiresLevel => MarketDisplayMath.ConditionLevel(TiresCondition);
        public int AvionicsLevel => MarketDisplayMath.ConditionLevel(AvionicsCondition);
        public int AverageLevel => MarketDisplayMath.ConditionLevel(AverageCondition);
        
        // Preço baseado no estado (ex: uma aeronave 100% custa o preço cheio, 70% custa proporcional)
        public double SalePrice { get; set; }
        public double BaseMarketValue { get; set; }
        public double OriginalAskingPrice { get; set; }
        public int PriceDropsCount { get; set; }
        public bool IsSold { get; set; }
        public DateTime? SoldAtUtc { get; set; }
        public bool IsPlayerOwned { get; set; }
        public Guid? PlayerAircraftId { get; set; }

        // Indicadores do Mercado Vivo e Flipping
        public double DealRatio => BaseMarketValue > 0 && SalePrice > 0 ? (BaseMarketValue / SalePrice) : 1.0;
        public bool HasPriceDrop => PriceDropsCount > 0 && OriginalAskingPrice > SalePrice;
        public double PriceDropPercentage => OriginalAskingPrice > 0 ? Math.Round(((OriginalAskingPrice - SalePrice) / OriginalAskingPrice) * 100.0, 1) : 0;

        public string DealBadge => DealRatio switch
        {
            >= 1.15 => "BARBADA",
            >= 1.05 => "OPORTUNIDADE",
            <= 0.85 => "ÁGIO",
            _ => "PREÇO JUSTO"
        };

        public string DealBadgeColor => DealRatio switch
        {
            >= 1.15 => "#00E676",
            >= 1.05 => "#00E5FF",
            <= 0.85 => "#E74C3C",
            _ => "#8B9BAE"
        };

        public string GeneralState => AverageCondition switch
        {
            >= 95 => "EXCELENTE",
            >= 80 => "BOM",
            >= 60 => "REGULAR",
            _ => "RESTAURAÇÃO"
        };

        public string StateColor => AverageCondition switch
        {
            >= 95 => "#2ECC71",
            >= 80 => "#3498DB",
            >= 60 => "#F1C40F",
            _ => "#E74C3C"
        };

        public string BluebookMarginText
        {
            get
            {
                double margin = MarketDisplayMath.MarginVsBluebook(BaseMarketValue, SalePrice);
                if (Math.Abs(margin) < 0.0005)
                {
                    return "Igual ao Bluebook";
                }

                if (margin > 0)
                {
                    double diff = BaseMarketValue - SalePrice;
                    return $"−{margin * 100.0:F1}% (${diff:N0} abaixo)";
                }

                return $"+{Math.Abs(margin) * 100.0:F1}% acima";
            }
        }

        public string BluebookMarginColor
        {
            get
            {
                double margin = MarketDisplayMath.MarginVsBluebook(BaseMarketValue, SalePrice);
                if (Math.Abs(margin) < 0.0005) return "#8B9BAE";
                return margin > 0 ? "#00E676" : "#FF5252";
            }
        }

        public string SoldAtLocalText => SoldAtUtc.HasValue
            ? DateTime.SpecifyKind(SoldAtUtc.Value, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm")
            : string.Empty;
    }
}
