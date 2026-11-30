using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;

namespace FlightCareer.UI.ViewModels
{
    public partial class BriefingContractItem : ObservableObject
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public int Index { get; }
        public string IndexBadge => $"#{Index}";
        public Mission Mission { get; }
        public string FlightTypeDisplay { get; }
        public string OriginICAO => Mission.OriginICAO;
        public string DestinationICAO => Mission.DestinationDisplayIdent;
        public string WeightDisplay { get; }
        public string SummaryLine { get; }
        public string RewardDisplay => Mission.RewardMoney.ToString("C0");
        public MissionInfoCard? InfoCard { get; }
        public IReadOnlyList<MissionCoordinatePoint> CoordinatePoints { get; }
        public bool HasInfoCard => InfoCard != null;
        public bool HasCoordinatePoints => CoordinatePoints.Count > 0;

        [ObservableProperty] private bool _isExpanded;

        public BriefingContractItem(
            int index,
            Mission mission,
            string flightTypeDisplay,
            MissionInfoCard? infoCard,
            IReadOnlyList<MissionCoordinatePoint> coordinatePoints,
            bool isExpanded = false)
        {
            Index = index;
            Mission = mission;
            FlightTypeDisplay = flightTypeDisplay;
            WeightDisplay = string.Create(PtBr, $"{mission.PayloadLbs:N0} lbs");
            SummaryLine = !string.IsNullOrWhiteSpace(mission.CargoName)
                ? mission.CargoName
                : (!string.IsNullOrWhiteSpace(mission.Title) ? mission.Title : flightTypeDisplay);
            InfoCard = infoCard;
            CoordinatePoints = coordinatePoints ?? Array.Empty<MissionCoordinatePoint>();
            _isExpanded = isExpanded;
        }

        [RelayCommand]
        private void ToggleExpanded() => IsExpanded = !IsExpanded;
    }
}
