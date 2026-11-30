using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlightCareer.Domain.Parts;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views;

public partial class HangarView : UserControl
{
    public HangarView()
    {
        InitializeComponent();
    }

    private void InspectionRow_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement fe
            && fe.Tag?.ToString() is string tag
            && Enum.TryParse<HangarInspectionKind>(tag, out var kind))
        {
            (DataContext as HangarViewModel)?.SetHoveredInspection(kind);
        }
    }

    private void InspectionRow_MouseLeave(object sender, MouseEventArgs e)
    {
        (DataContext as HangarViewModel)?.SetHoveredInspection(HangarInspectionKind.None);
    }

    private void AircraftDiagram_GroupClicked(object? sender, ComponentRowViewModel group)
    {
        if (group == null) return;

        group.IsExpanded = true;
        if (!group.IsVisibleInFilter)
        {
            (DataContext as HangarViewModel)?.SelectedAircraft?.SetPartFilter(HangarPartFilter.All);
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (GroupsItemsControl.ItemContainerGenerator.ContainerFromItem(group) is FrameworkElement container)
            {
                container.BringIntoView();
            }
        }));
    }
}
