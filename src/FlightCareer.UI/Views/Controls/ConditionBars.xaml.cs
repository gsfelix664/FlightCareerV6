using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FlightCareer.UI.Views.Controls
{
    /// <summary>
    /// Indicador visual de condição em 4 barras segmentadas (níveis 0 a 4).
    /// </summary>
    public partial class ConditionBars : UserControl
    {
        private static readonly SolidColorBrush BrushLevel4 = FreezeBrush(0x2E, 0xCC, 0x71); // #2ECC71
        private static readonly SolidColorBrush BrushLevel3 = FreezeBrush(0xA3, 0xE6, 0x35); // #A3E635
        private static readonly SolidColorBrush BrushLevel2 = FreezeBrush(0xF1, 0xC4, 0x0F); // #F1C40F
        private static readonly SolidColorBrush BrushLevel1 = FreezeBrush(0xE7, 0x4C, 0x3C); // #E74C3C
        private static readonly SolidColorBrush BrushInactive = FreezeBrush(0x1E, 0x29, 0x3B); // #1E293B

        public static readonly DependencyProperty LevelProperty =
            DependencyProperty.Register(
                nameof(Level),
                typeof(int),
                typeof(ConditionBars),
                new PropertyMetadata(0, OnAppearanceChanged));

        public static readonly DependencyProperty SegmentWidthProperty =
            DependencyProperty.Register(
                nameof(SegmentWidth),
                typeof(double),
                typeof(ConditionBars),
                new PropertyMetadata(10.0, OnAppearanceChanged));

        public static readonly DependencyProperty SegmentHeightProperty =
            DependencyProperty.Register(
                nameof(SegmentHeight),
                typeof(double),
                typeof(ConditionBars),
                new PropertyMetadata(12.0, OnAppearanceChanged));

        public int Level
        {
            get => (int)GetValue(LevelProperty);
            set => SetValue(LevelProperty, value);
        }

        public double SegmentWidth
        {
            get => (double)GetValue(SegmentWidthProperty);
            set => SetValue(SegmentWidthProperty, value);
        }

        public double SegmentHeight
        {
            get => (double)GetValue(SegmentHeightProperty);
            set => SetValue(SegmentHeightProperty, value);
        }

        public ConditionBars()
        {
            InitializeComponent();
            UpdateBars();
        }

        private static void OnAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ConditionBars bars)
            {
                bars.UpdateBars();
            }
        }

        private void UpdateBars()
        {
            int clamped = Math.Clamp(Level, 0, 4);
            double width = SegmentWidth > 0 ? SegmentWidth : 10.0;
            double height = SegmentHeight > 0 ? SegmentHeight : 12.0;

            SolidColorBrush activeBrush = clamped switch
            {
                4 => BrushLevel4,
                3 => BrushLevel3,
                2 => BrushLevel2,
                1 => BrushLevel1,
                _ => BrushInactive
            };

            Border[] segments = { Seg1, Seg2, Seg3, Seg4 };
            for (int i = 0; i < segments.Length; i++)
            {
                segments[i].Width = width;
                segments[i].Height = height;
                segments[i].Background = (i + 1) <= clamped ? activeBrush : BrushInactive;
            }
        }

        private static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
