using CommunityToolkit.Mvvm.ComponentModel;
using FlightCareer.Domain.Economy;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>Opção selecionável de plano de seguro para exibição no Hangar.</summary>
    public partial class InsurancePlanOptionViewModel : ObservableObject
    {
        public string Id { get; }
        public string Name { get; }
        public string Badge { get; }
        public string Description { get; }
        public string CoverageText { get; }
        public double MonthlyPrice { get; }
        public string MonthlyText => $"{MonthlyPrice:C0}/mês";

        [ObservableProperty] private bool _isCurrent;
        [ObservableProperty] private bool _isSelected;

        public InsurancePlanOptionViewModel(InsurancePlan plan, double monthlyPrice, bool isCurrent, bool isSelected, double deductibleRate)
        {
            Id = plan.Id;
            Name = plan.Name;
            Badge = plan.Badge;
            Description = plan.Description;
            CoverageText = plan.HullCoverage > 0
                ? $"{plan.HullCoverage * 100:0} % do casco · franquia {deductibleRate * 100:0} %"
                : "Sem casco";
            MonthlyPrice = monthlyPrice;
            _isCurrent = isCurrent;
            _isSelected = isSelected;
        }
    }
}
