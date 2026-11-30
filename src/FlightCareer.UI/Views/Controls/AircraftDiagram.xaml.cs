using System;
using System.Collections;
using System.Windows;
using System.Windows.Controls;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views.Controls;

/// <summary>
/// Diagrama MRO estilizado da aeronave com nós clicáveis para cada grupo de componentes.
/// </summary>
public partial class AircraftDiagram : UserControl
{
    public static readonly DependencyProperty GroupsProperty =
        DependencyProperty.Register(
            nameof(Groups),
            typeof(IEnumerable),
            typeof(AircraftDiagram),
            new PropertyMetadata(null));

    public IEnumerable? Groups
    {
        get => (IEnumerable?)GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }

    public event EventHandler<ComponentRowViewModel>? GroupClicked;

    public AircraftDiagram()
    {
        InitializeComponent();
    }

    private void Hotspot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ComponentRowViewModel group })
        {
            group.IsExpanded = true;
            GroupClicked?.Invoke(this, group);
        }
    }
}
