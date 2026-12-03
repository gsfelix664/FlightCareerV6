using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views.Controls;

/// <summary>Painel lateral de peças por zona ao lado do diagrama MRO.</summary>
public partial class HangarZonePanel : UserControl
{
    private static readonly SolidColorBrush MenuBackground = FreezeBrush(0x14, 0x1C, 0x24);
    private static readonly SolidColorBrush MenuBorder = FreezeBrush(0x26, 0x35, 0x45);
    private static readonly SolidColorBrush MenuText = FreezeBrush(0xF0, 0xF4, 0xF8);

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

    public HangarZonePanel()
    {
        InitializeComponent();
    }

    private void GoodPartMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not PartRowViewModel partRow)
            return;

        var menu = new ContextMenu
        {
            Background = MenuBackground,
            BorderBrush = MenuBorder,
            BorderThickness = new Thickness(1),
            Foreground = MenuText,
            PlacementTarget = button,
            Placement = PlacementMode.Bottom
        };

        var item = new MenuItem
        {
            Header = partRow.ReplaceText,
            Command = partRow.ReplaceCommand,
            CommandParameter = partRow,
            IsEnabled = CanService,
            Foreground = MenuText,
            Background = MenuBackground,
            FontSize = 11.5
        };

        menu.Items.Add(item);
        menu.IsOpen = true;
    }

    private static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
