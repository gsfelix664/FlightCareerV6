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

    public static readonly DependencyProperty InspectPartCommandProperty =
        DependencyProperty.Register(
            nameof(InspectPartCommand),
            typeof(ICommand),
            typeof(HangarZonePanel),
            new PropertyMetadata(null));

    public static readonly DependencyProperty ViewAllPartsCommandProperty =
        DependencyProperty.Register(
            nameof(ViewAllPartsCommand),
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

    public ICommand? InspectPartCommand
    {
        get => (ICommand?)GetValue(InspectPartCommandProperty);
        set => SetValue(InspectPartCommandProperty, value);
    }

    public ICommand? ViewAllPartsCommand
    {
        get => (ICommand?)GetValue(ViewAllPartsCommandProperty);
        set => SetValue(ViewAllPartsCommandProperty, value);
    }

    public HangarZonePanel()
    {
        InitializeComponent();
    }

    private void GoodPartMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not PartRowViewModel partRow)
            return;

        PartMenuHelper.OpenGoodPartMenu(button, partRow, CanService);
    }
}
