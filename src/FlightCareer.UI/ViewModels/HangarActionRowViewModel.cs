using System;
using System.Windows.Media;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Parts;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>Linha exibida na lista "O que fazer" e na ação principal do cartão de decisão do Hangar.</summary>
    public sealed class HangarActionRowViewModel
    {
        public HangarActionItem Item { get; }
        public string Title => Item.Title;
        public string Detail => Item.Detail;
        public string? Tooltip => string.IsNullOrWhiteSpace(Item.Tooltip) ? null : Item.Tooltip;

        public string PriorityLabel => Item.Priority switch
        {
            HangarActionPriority.BlocksFlight => "Impede o voo",
            HangarActionPriority.Recommended => "Recomendado",
            _ => "Pode esperar"
        };

        public SolidColorBrush PriorityBrush => Item.Priority switch
        {
            HangarActionPriority.BlocksFlight => HangarPalette.Red,
            HangarActionPriority.Recommended => HangarPalette.Amber,
            _ => HangarPalette.Secondary
        };

        public string ButtonText { get; }

        public HangarActionRowViewModel(HangarActionItem item, DifficultyEconomy economy)
        {
            Item = item ?? throw new ArgumentNullException(nameof(item));
            if (economy == null) throw new ArgumentNullException(nameof(economy));

            ButtonText = item.Kind == HangarActionKind.Walkaround
                ? $"{item.ButtonLabel} · grátis"
                : $"{item.ButtonLabel} · {economy.ApplyCost(item.Cost):C0}";
        }
    }
}
