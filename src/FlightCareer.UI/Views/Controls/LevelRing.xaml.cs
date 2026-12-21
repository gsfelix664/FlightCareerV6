using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FlightCareer.UI.Views.Controls
{
    /// <summary>
    /// Indicador circular de nível com arco de progresso de XP.
    /// </summary>
    public partial class LevelRing : UserControl
    {
        private const double StrokeWidth = 4.5;

        public static readonly DependencyProperty LevelProperty =
            DependencyProperty.Register(
                nameof(Level),
                typeof(int),
                typeof(LevelRing),
                new PropertyMetadata(1, OnAppearanceChanged));

        public static readonly DependencyProperty ProgressProperty =
            DependencyProperty.Register(
                nameof(Progress),
                typeof(double),
                typeof(LevelRing),
                new PropertyMetadata(0.0, OnAppearanceChanged));

        public int Level
        {
            get => (int)GetValue(LevelProperty);
            set => SetValue(LevelProperty, value);
        }

        public double Progress
        {
            get => (double)GetValue(ProgressProperty);
            set => SetValue(ProgressProperty, value);
        }

        public LevelRing()
        {
            InitializeComponent();
            Loaded += (_, _) => UpdateVisual();
            SizeChanged += (_, _) => UpdateVisual();
            UpdateVisual();
        }

        private static void OnAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is LevelRing ring)
            {
                ring.UpdateVisual();
            }
        }

        private void UpdateVisual()
        {
            LevelText.Text = Math.Max(1, Level).ToString();

            double size = Math.Min(
                ActualWidth > 0 ? ActualWidth : Width,
                ActualHeight > 0 ? ActualHeight : Height);
            if (double.IsNaN(size) || size <= StrokeWidth)
            {
                ArcPath.Data = Geometry.Empty;
                return;
            }

            double clamped = double.IsNaN(Progress) || double.IsInfinity(Progress)
                ? 0.0
                : Math.Clamp(Progress, 0.0, 100.0);

            if (clamped <= 0.01)
            {
                ArcPath.Data = Geometry.Empty;
                return;
            }

            double radius = (size - StrokeWidth) / 2.0;
            var center = new Point(size / 2.0, size / 2.0);

            if (clamped >= 99.99)
            {
                var fullCircle = new EllipseGeometry(center, radius, radius);
                fullCircle.Freeze();
                ArcPath.Data = fullCircle;
                return;
            }

            double angleRad = (clamped / 100.0) * 2.0 * Math.PI;
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + angleRad;

            var startPoint = new Point(
                center.X + radius * Math.Cos(startRad),
                center.Y + radius * Math.Sin(startRad));
            var endPoint = new Point(
                center.X + radius * Math.Cos(endRad),
                center.Y + radius * Math.Sin(endRad));

            bool isLargeArc = clamped > 50.0;

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(startPoint, isFilled: false, isClosed: false);
                ctx.ArcTo(
                    endPoint,
                    new Size(radius, radius),
                    0.0,
                    isLargeArc,
                    SweepDirection.Clockwise,
                    isStroked: true,
                    isSmoothJoin: false);
            }
            geometry.Freeze();
            ArcPath.Data = geometry;
        }
    }
}
