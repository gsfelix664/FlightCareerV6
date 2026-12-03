using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FlightCareer.Domain.Parts;
using ShapePath = System.Windows.Shapes.Path;

namespace FlightCareer.UI.Views.Controls;

/// <summary>
/// Diagrama MRO em estilo blueprint da aeronave com silhueta por modelo e zonas clicáveis.
/// </summary>
public partial class AircraftDiagram : UserControl
{
    private static readonly SolidColorBrush BodyStroke = FreezeStroke(235);
    private static readonly SolidColorBrush ThinStroke = FreezeStroke(165);
    private static readonly SolidColorBrush PropStroke = FreezeStroke(210);
    private static readonly SolidColorBrush DimStroke = FreezeStroke(110);

    private static readonly Dictionary<string, IReadOnlyList<CachedShape>> ShapeCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static readonly DependencyProperty ZonesProperty =
        DependencyProperty.Register(
            nameof(Zones),
            typeof(IEnumerable),
            typeof(AircraftDiagram),
            new PropertyMetadata(null));

    public static readonly DependencyProperty SelectZoneCommandProperty =
        DependencyProperty.Register(
            nameof(SelectZoneCommand),
            typeof(ICommand),
            typeof(AircraftDiagram),
            new PropertyMetadata(null));

    public static readonly DependencyProperty BlueprintProperty =
        DependencyProperty.Register(
            nameof(Blueprint),
            typeof(AircraftBlueprint),
            typeof(AircraftDiagram),
            new PropertyMetadata(null, OnBlueprintChanged));

    public IEnumerable? Zones
    {
        get => (IEnumerable?)GetValue(ZonesProperty);
        set => SetValue(ZonesProperty, value);
    }

    public ICommand? SelectZoneCommand
    {
        get => (ICommand?)GetValue(SelectZoneCommandProperty);
        set => SetValue(SelectZoneCommandProperty, value);
    }

    public AircraftBlueprint? Blueprint
    {
        get => (AircraftBlueprint?)GetValue(BlueprintProperty);
        set => SetValue(BlueprintProperty, value);
    }

    public AircraftDiagram()
    {
        InitializeComponent();
        RenderBlueprint(Blueprint);
    }

    private static void OnBlueprintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AircraftDiagram diagram)
        {
            diagram.RenderBlueprint(e.NewValue as AircraftBlueprint);
        }
    }

    private void RenderBlueprint(AircraftBlueprint? blueprint)
    {
        BlueprintNameText.Text = string.IsNullOrWhiteSpace(blueprint?.Name)
            ? "DIAGRAMA MRO"
            : blueprint.Name;

        BlueprintLayer.Children.Clear();
        if (blueprint == null || blueprint.Shapes.Count == 0) return;

        var cached = GetOrBuildShapes(blueprint);
        foreach (var item in cached)
        {
            BlueprintLayer.Children.Add(new ShapePath
            {
                Data = item.Geometry,
                Stroke = item.Stroke,
                StrokeThickness = item.Thickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
        }
    }

    private static IReadOnlyList<CachedShape> GetOrBuildShapes(AircraftBlueprint blueprint)
    {
        if (!string.IsNullOrEmpty(blueprint.Id) && ShapeCache.TryGetValue(blueprint.Id, out var existing))
        {
            return existing;
        }

        var list = new List<CachedShape>(blueprint.Shapes.Count);
        foreach (var shape in blueprint.Shapes)
        {
            if (string.IsNullOrWhiteSpace(shape.D)) continue;

            try
            {
                var geometry = Geometry.Parse(shape.D);
                if (geometry.CanFreeze) geometry.Freeze();
                var (stroke, thickness) = ResolveStyle(shape.Kind);
                list.Add(new CachedShape(geometry, stroke, thickness));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AircraftDiagram] Geometria inválida em '{blueprint.Id}' ({shape.Kind}): {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(blueprint.Id))
        {
            ShapeCache[blueprint.Id] = list;
        }

        return list;
    }

    private static (SolidColorBrush Stroke, double Thickness) ResolveStyle(string? kind) =>
        kind?.Trim().ToLowerInvariant() switch
        {
            "body" => (BodyStroke, 1.0),
            "thin" => (ThinStroke, 0.55),
            "prop" => (PropStroke, 0.9),
            "dim" => (DimStroke, 0.5),
            _ => (ThinStroke, 0.6)
        };

    private static SolidColorBrush FreezeStroke(byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, 0xE1, 0xEE, 0xFF));
        brush.Freeze();
        return brush;
    }

    private sealed record CachedShape(Geometry Geometry, SolidColorBrush Stroke, double Thickness);
}
