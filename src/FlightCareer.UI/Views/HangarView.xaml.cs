using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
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

    private void DiagramOrReviews_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double targetHeight = Math.Max(300.0, Math.Max(DiagramColumnPanel.ActualHeight, ReviewsPanel.ActualHeight));
        if (double.IsNaN(ZonePanel.Height) || Math.Abs(ZonePanel.Height - targetHeight) > 0.5)
        {
            ZonePanel.Height = targetHeight;
        }
    }

    private void HangarView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled) return;

        if (DataContext is not HangarViewModel vm || !vm.HasSelectedZone) return;

        var owner = Window.GetWindow(this);
        if (owner == null || !owner.IsActive) return;

        foreach (Window win in System.Windows.Application.Current.Windows)
        {
            if (!ReferenceEquals(win, owner) && win.IsVisible)
            {
                return;
            }
        }

        if (Keyboard.FocusedElement is DependencyObject focused && !IsDescendantOf(focused, this))
        {
            return;
        }

        if (vm.CloseZoneCommand.CanExecute(null))
        {
            vm.CloseZoneCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor)
    {
        DependencyObject? current = node;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor)) return true;
            DependencyObject? parent = current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null;
            current = parent ?? LogicalTreeHelper.GetParent(current);
        }
        return false;
    }
}
