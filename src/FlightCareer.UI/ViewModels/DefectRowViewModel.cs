using System.Collections.Generic;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;

namespace FlightCareer.UI.ViewModels
{
    public class DefectRowViewModel
    {
        public AircraftDefect Defect { get; }
        public string Title => Defect.Title;
        public string SeverityLabel => Defect.SeverityLabel;
        public bool IsGrounding => Defect.IsGrounding;
        public string FriendlyText { get; }
        public string TechnicalText { get; }
        public string RepairButtonText { get; }

        public DefectRowViewModel(AircraftDefect defect, DifficultyEconomy economy, IEnumerable<AircraftPart>? installedParts = null, double? aircraftPurchasePrice = null)
        {
            Defect = defect;
            FriendlyText = DefectText.Friendly(defect);
            TechnicalText = DefectText.Technical(defect);
            string action = DefectText.ActionButtonLabel(defect, installedParts);
            // Inspeção de ocorrência: preço atual (40% da anual do avião), não o gravado quando a pane abriu
            double cost = aircraftPurchasePrice.HasValue && DefectCatalog.IsInspection(defect.Code)
                ? FlightCareer.Domain.Components.MaintenancePricing.EventInspectionCost(aircraftPurchasePrice.Value)
                : defect.RepairCost;
            RepairButtonText = $"{action} · {economy.ApplyCost(cost):C0}";
        }
    }
}
