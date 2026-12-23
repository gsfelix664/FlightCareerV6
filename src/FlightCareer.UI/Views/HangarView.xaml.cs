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
    public static readonly DependencyProperty AreasColumnsProperty =
        DependencyProperty.Register(
            nameof(AreasColumns),
            typeof(int),
            typeof(HangarView),
            new PropertyMetadata(1));

    public int AreasColumns
    {
        get => (int)GetValue(AreasColumnsProperty);
        set => SetValue(AreasColumnsProperty, value);
    }

    private bool? _isHeaderStacked;
    private bool? _isDecisionStacked;
    private bool? _isFleetChipsStacked;
    private bool? _isDiagramStacked;
    private bool? _isReviewsTwoCol;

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

    private void DecisionHeaderGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool stacked = DecisionHeaderGrid.ActualWidth < 440.0;
        if (_isHeaderStacked == stacked) return;
        _isHeaderStacked = stacked;

        Grid.SetColumnSpan(DecisionHeaderName, stacked ? 2 : 1);
        Grid.SetRow(DecisionHeaderButtons, stacked ? 1 : 0);
        Grid.SetColumn(DecisionHeaderButtons, stacked ? 0 : 1);
        Grid.SetColumnSpan(DecisionHeaderButtons, stacked ? 2 : 1);
        DecisionHeaderButtons.Margin = new Thickness(0, stacked ? 8 : 0, 0, 0);
    }

    private void DecisionMainGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged && _isDecisionStacked.HasValue) return;
        bool stacked = DecisionMainGrid.ActualWidth < 520.0;
        if (_isDecisionStacked == stacked) return;
        _isDecisionStacked = stacked;

        if (stacked)
        {
            Grid.SetRow(DecisionStatusStack, 0);
            Grid.SetColumn(DecisionStatusStack, 0);
            Grid.SetColumnSpan(DecisionStatusStack, 2);

            Grid.SetRow(DecisionMainButton, 1);
            Grid.SetColumn(DecisionMainButton, 0);
            Grid.SetColumnSpan(DecisionMainButton, 2);
            DecisionMainButton.HorizontalAlignment = HorizontalAlignment.Left;
            DecisionMainButton.Margin = new Thickness(0, 8, 0, 0);
        }
        else
        {
            Grid.SetRow(DecisionStatusStack, 0);
            Grid.SetColumn(DecisionStatusStack, 0);
            Grid.SetColumnSpan(DecisionStatusStack, 1);

            Grid.SetRow(DecisionMainButton, 0);
            Grid.SetColumn(DecisionMainButton, 1);
            Grid.SetColumnSpan(DecisionMainButton, 1);
            DecisionMainButton.HorizontalAlignment = HorizontalAlignment.Right;
            DecisionMainButton.Margin = new Thickness(12, 0, 0, 0);
        }
    }

    private void FleetChipsGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged && _isFleetChipsStacked.HasValue) return;
        bool stacked = FleetChipsGrid.ActualWidth < 300.0;
        if (_isFleetChipsStacked == stacked) return;
        _isFleetChipsStacked = stacked;

        if (stacked)
        {
            ChipCol0.Width = new GridLength(1, GridUnitType.Star);
            ChipCol1.Width = new GridLength(1, GridUnitType.Star);
            ChipCol2.Width = new GridLength(0);

            Grid.SetRow(ChipReady, 0);
            Grid.SetColumn(ChipReady, 0);
            Grid.SetColumnSpan(ChipReady, 1);
            ChipReady.Margin = new Thickness(0, 0, 4, 0);

            Grid.SetRow(ChipStopped, 0);
            Grid.SetColumn(ChipStopped, 1);
            Grid.SetColumnSpan(ChipStopped, 1);
            ChipStopped.Margin = new Thickness(0);

            Grid.SetRow(ChipBalance, 1);
            Grid.SetColumn(ChipBalance, 0);
            Grid.SetColumnSpan(ChipBalance, 2);
            ChipBalance.Margin = new Thickness(0, 5, 0, 0);
        }
        else
        {
            ChipCol0.Width = new GridLength(1.3, GridUnitType.Star);
            ChipCol1.Width = new GridLength(1.0, GridUnitType.Star);
            ChipCol2.Width = new GridLength(1.25, GridUnitType.Star);

            Grid.SetRow(ChipReady, 0);
            Grid.SetColumn(ChipReady, 0);
            Grid.SetColumnSpan(ChipReady, 1);
            ChipReady.Margin = new Thickness(0, 0, 4, 0);

            Grid.SetRow(ChipStopped, 0);
            Grid.SetColumn(ChipStopped, 1);
            Grid.SetColumnSpan(ChipStopped, 1);
            ChipStopped.Margin = new Thickness(0, 0, 4, 0);

            Grid.SetRow(ChipBalance, 0);
            Grid.SetColumn(ChipBalance, 2);
            Grid.SetColumnSpan(ChipBalance, 1);
            ChipBalance.Margin = new Thickness(0);
        }
    }

    private void DiagramAreasGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged && _isDiagramStacked.HasValue) return;
        bool stacked = DiagramAreasGrid.ActualWidth < 700.0;
        if (_isDiagramStacked == stacked) return;
        _isDiagramStacked = stacked;

        if (stacked)
        {
            Grid.SetRow(DiagramColumnPanel, 0);
            Grid.SetColumn(DiagramColumnPanel, 0);
            Grid.SetColumnSpan(DiagramColumnPanel, 3);
            DiagramColumnPanel.MaxWidth = 420.0;
            DiagramColumnPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            DiagramColumnPanel.Margin = new Thickness(0, 0, 0, 10);

            Grid.SetRow(AreasAndZoneContainer, 1);
            Grid.SetColumn(AreasAndZoneContainer, 0);
            Grid.SetColumnSpan(AreasAndZoneContainer, 3);

            AreasColumns = 2;
            ZonePanel.Height = double.NaN;
            ZonePanel.MaxHeight = 420.0;
        }
        else
        {
            Grid.SetRow(DiagramColumnPanel, 0);
            Grid.SetColumn(DiagramColumnPanel, 0);
            Grid.SetColumnSpan(DiagramColumnPanel, 1);
            DiagramColumnPanel.MaxWidth = double.PositiveInfinity;
            DiagramColumnPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            DiagramColumnPanel.Margin = new Thickness(0);

            Grid.SetRow(AreasAndZoneContainer, 0);
            Grid.SetColumn(AreasAndZoneContainer, 2);
            Grid.SetColumnSpan(AreasAndZoneContainer, 1);

            AreasColumns = 1;
            ZonePanel.MaxHeight = double.PositiveInfinity;
            UpdateSideBySideZoneHeight();
        }
    }

    private void DiagramOrReviews_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isDiagramStacked == true) return;

        UpdateSideBySideZoneHeight();
    }

    private void UpdateSideBySideZoneHeight()
    {
        double targetHeight = Math.Max(300.0, Math.Max(DiagramColumnPanel.ActualHeight, AreasPanel.ActualHeight));
        if (double.IsNaN(ZonePanel.Height) || Math.Abs(ZonePanel.Height - targetHeight) > 0.5)
        {
            ZonePanel.Height = targetHeight;
        }
    }

    private void ReviewsUniformGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged && _isReviewsTwoCol.HasValue) return;
        bool twoCol = ReviewsUniformGrid.ActualWidth < 560.0;
        if (_isReviewsTwoCol == twoCol) return;
        _isReviewsTwoCol = twoCol;

        if (twoCol)
        {
            ReviewsUniformGrid.Rows = 0;
            ReviewsUniformGrid.Columns = 2;
        }
        else
        {
            ReviewsUniformGrid.Columns = 0;
            ReviewsUniformGrid.Rows = 1;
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
