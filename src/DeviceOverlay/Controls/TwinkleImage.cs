using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DeviceOverlay.Controls;

/// <summary>
/// An image that twinkles (fades, shrinks and tilts slightly, then back) while <see cref="IsTwinkling"/> is true.
/// Give each star its own <see cref="Delay"/> and <see cref="Period"/> so they don't pulse in sync.
/// </summary>
public sealed class TwinkleImage : Image
{
    public static readonly DependencyProperty IsTwinklingProperty = DependencyProperty.Register(
        nameof(IsTwinkling), typeof(bool), typeof(TwinkleImage),
        new PropertyMetadata(false, (d, _) => ((TwinkleImage)d).Restart()));

    public static readonly DependencyProperty DelayProperty = DependencyProperty.Register(
        nameof(Delay), typeof(TimeSpan), typeof(TwinkleImage),
        new PropertyMetadata(TimeSpan.Zero, (d, _) => ((TwinkleImage)d).Restart()));

    public static readonly DependencyProperty PeriodProperty = DependencyProperty.Register(
        nameof(Period), typeof(TimeSpan), typeof(TwinkleImage),
        new PropertyMetadata(TimeSpan.FromSeconds(2.4), (d, _) => ((TwinkleImage)d).Restart()));

    private const double DimOpacity = 0.3;
    private const double SmallScale = 0.7;
    private const double TiltDegrees = 18;

    private readonly ScaleTransform _scale = new();
    private readonly RotateTransform _rotate = new();

    public TwinkleImage()
    {
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _scale, _rotate } };
        Loaded += (_, _) => Restart();
        Unloaded += (_, _) => Stop();
    }

    public bool IsTwinkling
    {
        get => (bool)GetValue(IsTwinklingProperty);
        set => SetValue(IsTwinklingProperty, value);
    }

    /// <summary>Wait before the first twinkle.</summary>
    public TimeSpan Delay
    {
        get => (TimeSpan)GetValue(DelayProperty);
        set => SetValue(DelayProperty, value);
    }

    /// <summary>One full dim-and-back cycle.</summary>
    public TimeSpan Period
    {
        get => (TimeSpan)GetValue(PeriodProperty);
        set => SetValue(PeriodProperty, value);
    }

    private void Restart()
    {
        Stop();
        if (!IsTwinkling || !IsLoaded || Period <= TimeSpan.Zero)
        {
            return;
        }

        var half = new Duration(Period / 2);
        BeginAnimation(OpacityProperty, Pulse(1.0, DimOpacity, half));
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, Pulse(1.0, SmallScale, half));
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, Pulse(1.0, SmallScale, half));
        _rotate.BeginAnimation(RotateTransform.AngleProperty, Pulse(0, TiltDegrees, half));
    }

    /// <summary>Clears the animations so the star rests fully visible at normal size.</summary>
    private void Stop()
    {
        BeginAnimation(OpacityProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _rotate.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    private DoubleAnimation Pulse(double from, double to, Duration half) => new(from, to, half)
    {
        BeginTime = Delay,
        AutoReverse = true,
        RepeatBehavior = RepeatBehavior.Forever,
        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
    };
}
