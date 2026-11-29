using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DeviceOverlay.Controls;

/// <summary>Circular battery gauge: a full track plus an arc that starts at 12 o'clock and runs clockwise.</summary>
public sealed class BatteryRing : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(BatteryRing),
        new FrameworkPropertyMetadata(0.0, OnValueChanged, CoerceFraction));

    /// <summary>Animated copy of <see cref="Value"/>; this is what gets drawn.</summary>
    private static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
        "DisplayValue", typeof(double), typeof(BatteryRing),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(BatteryRing),
        new FrameworkPropertyMetadata(Brushes.Cyan, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(BatteryRing),
        new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(BatteryRing),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Duration AnimationDuration = new(TimeSpan.FromMilliseconds(450));

    /// <summary>Fill fraction, 0..1.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush RingBrush
    {
        get => (Brush)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - Thickness) / 2;

        dc.DrawEllipse(null, MakePen(TrackBrush), center, radius, radius);

        var fraction = (double)GetValue(DisplayValueProperty);
        if (fraction <= 0)
        {
            return;
        }

        if (fraction >= 0.999)
        {
            dc.DrawEllipse(null, MakePen(RingBrush), center, radius, radius);
            return;
        }

        dc.DrawGeometry(null, MakePen(RingBrush), BuildArc(center, radius, fraction));
    }

    private static object CoerceFraction(DependencyObject d, object value) =>
        value is double v && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0.0;

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ring = (BatteryRing)d;
        var animation = new DoubleAnimation((double)e.NewValue, AnimationDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        ring.BeginAnimation(DisplayValueProperty, animation);
    }

    private static StreamGeometry BuildArc(Point center, double radius, double fraction)
    {
        var angle = fraction * 2 * Math.PI;
        var start = new Point(center.X, center.Y - radius);
        var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new Size(radius, radius), 0, isLargeArc: fraction > 0.5, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private Pen MakePen(Brush brush)
    {
        var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        // Brushes from resources are frozen; an animated or bound brush isn't, and Freeze() would throw.
        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        return pen;
    }
}
