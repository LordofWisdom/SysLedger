using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ITDeviceReporting.App.Controls;

/// <summary>A ring that fills with a value from 0 to 100. The number belongs beside or inside it as text.</summary>
public sealed class ScoreRing : Decorator
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(0.0, OnValueChanged));

    public static readonly DependencyProperty ShownProperty = DependencyProperty.Register(
        nameof(Shown), typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How much of the circle the full scale takes, in degrees: 360 is a ring, 270 a gauge.</summary>
    public static readonly DependencyProperty SweepProperty = DependencyProperty.Register(
        nameof(Sweep), typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(360.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(ScoreRing), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(ScoreRing), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Shown
    {
        get => (double)GetValue(ShownProperty);
        set => SetValue(ShownProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public double Sweep
    {
        get => (double)GetValue(SweepProperty);
        set => SetValue(SweepProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ring = (ScoreRing)d;
        double target = Math.Clamp((double)e.NewValue, 0, 100);
        if (!Motion.IsOn || !ring.IsLoaded)
        {
            ring.BeginAnimation(ShownProperty, null);
            ring.Shown = target;
            return;
        }

        ring.BeginAnimation(ShownProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double start = Sweep >= 360 ? -90 : 90 + ((360 - Sweep) / 2);
        Draw(Track, Sweep);
        if (Shown > 0.5) Draw(Fill, Sweep * Shown / 100);

        void Draw(Brush? brush, double degrees)
        {
            if (brush is null) return;
            var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (degrees >= 359.9)
            {
                drawingContext.DrawEllipse(null, pen, center, radius, radius);
                return;
            }

            var figure = new PathFigure { StartPoint = At(start), IsClosed = false };
            figure.Segments.Add(new ArcSegment(At(start + degrees), new Size(radius, radius), 0, degrees > 180, SweepDirection.Clockwise, true));
            drawingContext.DrawGeometry(null, pen, new PathGeometry([figure]));
        }

        Point At(double angle) => new(center.X + (radius * Math.Cos(angle * Math.PI / 180)), center.Y + (radius * Math.Sin(angle * Math.PI / 180)));
    }
}
