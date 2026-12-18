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

        /// <param name="repairCost">
        /// Custo do clique na linha, antes do multiplicador da dificuldade: o mesmo orçamento de
        /// <c>HangarViewModel.RepairDefectsAsync</c> (troca da peça ligada, ou o preço da pane/inspeção sem peça).
        /// </param>
        public DefectRowViewModel(AircraftDefect defect, DifficultyEconomy economy, double repairCost, IEnumerable<AircraftPart>? installedParts = null)
        {
            Defect = defect;
            FriendlyText = DefectText.Friendly(defect);
            TechnicalText = DefectText.Technical(defect);
            string action = DefectText.ActionButtonLabel(defect, installedParts);
            RepairButtonText = $"{action} · {economy.ApplyCost(repairCost):C0}";
        }
    }
}
