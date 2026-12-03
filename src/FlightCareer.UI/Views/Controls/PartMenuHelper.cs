using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views.Controls;

/// <summary>Abre o menu de ações preventivas ("⋯") para peças em bom estado no Hangar.</summary>
internal static class PartMenuHelper
{
    private static readonly SolidColorBrush MenuBackground = FreezeBrush(0x14, 0x1C, 0x24);
    private static readonly SolidColorBrush MenuBorder = FreezeBrush(0x26, 0x35, 0x45);
    private static readonly SolidColorBrush MenuText = FreezeBrush(0xF0, 0xF4, 0xF8);

    public static void OpenGoodPartMenu(Button button, PartRowViewModel partRow, bool canService)
    {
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
            IsEnabled = canService,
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
