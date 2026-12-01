using CommunityToolkit.Mvvm.ComponentModel;
using FlightCareer.Domain.Missions;

namespace FlightCareer.UI.ViewModels
{
    public partial class GateItemView : ObservableObject
    {
        [ObservableProperty] private string _key = string.Empty;
        [ObservableProperty] private string _title = string.Empty;
        [ObservableProperty] private string _detail = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IconText), nameof(Color), nameof(BorderColor), nameof(BackgroundColor))]
        private GateStatus _status = GateStatus.Pending;

        public string IconText => Status switch
        {
            GateStatus.Ok => "✓",
            GateStatus.Warning => "!",
            GateStatus.Fail => "✕",
            _ => "…"
        };

        public string Color => Status switch
        {
            GateStatus.Ok => "#34D399",
            GateStatus.Warning => "#FBBF24",
            GateStatus.Fail => "#F87171",
            _ => "#94A3B8"
        };

        public string BorderColor => Status switch
        {
            GateStatus.Ok => "#1B4D3E",
            GateStatus.Warning => "#78530E",
            GateStatus.Fail => "#7F1D1D",
            _ => "#223041"
        };

        public string BackgroundColor => Status switch
        {
            GateStatus.Ok => "#0D241C",
            GateStatus.Warning => "#261C0A",
            GateStatus.Fail => "#261114",
            _ => "#15202C"
        };
    }
}
