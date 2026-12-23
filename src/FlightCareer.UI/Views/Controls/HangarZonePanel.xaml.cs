using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views.Controls;

/// <summary>Painel lateral de peças por zona ao lado do diagrama MRO.</summary>
public partial class HangarZonePanel : UserControl
{
    public static readonly DependencyProperty ZoneProperty =
        DependencyProperty.Register(
            nameof(Zone),
            typeof(HangarZoneViewModel),
            typeof(HangarZonePanel),
            new PropertyMetadata(null));

    public static readonly DependencyProperty CanServiceProperty =
        DependencyProperty.Register(
            nameof(CanService),
            typeof(bool),
            typeof(HangarZonePanel),
            new PropertyMetadata(true));

    public static readonly DependencyProperty CloseCommandProperty =
        DependencyProperty.Register(
            nameof(CloseCommand),
            typeof(ICommand),
            typeof(HangarZonePanel),
            new PropertyMetadata(null));

    public static readonly DependencyProperty RepairZoneCommandProperty =
        DependencyProperty.Register(
            nameof(RepairZoneCommand),
            typeof(ICommand),
            typeof(HangarZonePanel),
            new PropertyMetadata(null));

    public static readonly DependencyProperty RunInspectionCommandProperty =
        DependencyProperty.Register(
            nameof(RunInspectionCommand),
            typeof(ICommand),
            typeof(HangarZonePanel),
            new PropertyMetadata(null));

    public HangarZoneViewModel? Zone
    {
        get => (HangarZoneViewModel?)GetValue(ZoneProperty);
        set => SetValue(ZoneProperty, value);
    }

    public bool CanService
    {
        get => (bool)GetValue(CanServiceProperty);
        set => SetValue(CanServiceProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    public ICommand? RepairZoneCommand
    {
        get => (ICommand?)GetValue(RepairZoneCommandProperty);
        set => SetValue(RepairZoneCommandProperty, value);
    }

    public ICommand? RunInspectionCommand
    {
        get => (ICommand?)GetValue(RunInspectionCommandProperty);
        set => SetValue(RunInspectionCommandProperty, value);
    }

    private const double MinPartNameWidth = 160.0;
    private const double IconSlotWidth = 24.0;
    private const double ButtonLeftMargin = 8.0;

    public HangarZonePanel()
    {
        InitializeComponent();
    }

    private void PartRowGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid grid || grid.Children.Count < 3) return;
        if (!e.WidthChanged && grid.Tag is bool) return;
        if (grid.Children[1] is not FrameworkElement textBlock || grid.Children[2] is not FrameworkElement actionBtn) return;

        bool stacked = false;
        if (actionBtn.Visibility == Visibility.Visible)
        {
            double btnWidth = actionBtn.ActualWidth > 0 ? actionBtn.ActualWidth : actionBtn.DesiredSize.Width;
            double availableForName = grid.ActualWidth - IconSlotWidth - btnWidth - ButtonLeftMargin;
            stacked = availableForName < MinPartNameWidth;
        }

        if (grid.Tag is bool prev && prev == stacked) return;
        grid.Tag = stacked;

        if (stacked)
        {
            Grid.SetRow(textBlock, 0);
            Grid.SetColumn(textBlock, 1);
            Grid.SetColumnSpan(textBlock, 2);

            Grid.SetRow(actionBtn, 1);
            Grid.SetColumn(actionBtn, 1);
            Grid.SetColumnSpan(actionBtn, 2);
            actionBtn.HorizontalAlignment = HorizontalAlignment.Left;
            actionBtn.Margin = new Thickness(0, 6, 0, 0);
        }
        else
        {
            Grid.SetRow(textBlock, 0);
            Grid.SetColumn(textBlock, 1);
            Grid.SetColumnSpan(textBlock, 1);

            Grid.SetRow(actionBtn, 0);
            Grid.SetColumn(actionBtn, 2);
            Grid.SetColumnSpan(actionBtn, 1);
            actionBtn.HorizontalAlignment = HorizontalAlignment.Right;
            actionBtn.Margin = new Thickness(ButtonLeftMargin, 0, 0, 0);
        }
    }
}
