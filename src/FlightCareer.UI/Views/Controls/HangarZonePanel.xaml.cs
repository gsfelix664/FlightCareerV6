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

    public HangarZonePanel()
    {
        InitializeComponent();
    }
}
