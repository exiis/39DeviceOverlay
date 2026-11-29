namespace DeviceOverlay.Core.Settings;

/// <summary>User preferences persisted between runs. Position is null until the user moves the overlay.</summary>
/// <remarks>Constructor defaults matter: System.Text.Json uses them for fields missing from an older file.</remarks>
/// <param name="SoundVolume">Button click volume, 0 (mute) to 1.</param>
/// <param name="OverlayScale">Size of the whole overlay, 1 = design size.</param>
/// <param name="IsAnimationEnabled">Decorative motion (star twinkle) on or off.</param>
/// <param name="Theme">Character art and palette.</param>
/// <param name="IsAudioSwitcherVisible">Playback device button under the slim bar.</param>
/// <param name="ExcludedAudioOutputs">Windows endpoint ids the button skips; null = none.</param>
public sealed record AppSettings(
    double? Left = null,
    double? Top = null,
    double BarOpacity = AppSettings.DefaultBarOpacity,
    bool IsPanelExpanded = false,
    bool IsLocked = false,
    double SoundVolume = AppSettings.DefaultSoundVolume,
    double OverlayScale = AppSettings.DefaultOverlayScale,
    bool IsAnimationEnabled = true,
    AppTheme Theme = AppTheme.Miku,
    bool IsAudioSwitcherVisible = true,
    IReadOnlyList<string>? ExcludedAudioOutputs = null)
{
    public const double MinBarOpacity = 0.2;
    public const double MaxBarOpacity = 1.0;
    public const double DefaultBarOpacity = 0.9;

    public const double MinSoundVolume = 0.0;
    public const double MaxSoundVolume = 1.0;
    public const double DefaultSoundVolume = 0.6;

    public const double MinOverlayScale = 0.7;
    public const double MaxOverlayScale = 1.5;
    public const double DefaultOverlayScale = 1.0;

    public static readonly AppSettings Default = new();

    public AppSettings Normalize()
    {
        var hasPosition = Left is { } l && Top is { } t && double.IsFinite(l) && double.IsFinite(t);

        return this with
        {
            Left = hasPosition ? Left : null,
            Top = hasPosition ? Top : null,
            BarOpacity = ClampOrDefault(BarOpacity, MinBarOpacity, MaxBarOpacity, DefaultBarOpacity),
            SoundVolume = ClampOrDefault(SoundVolume, MinSoundVolume, MaxSoundVolume, DefaultSoundVolume),
            OverlayScale = ClampOrDefault(OverlayScale, MinOverlayScale, MaxOverlayScale, DefaultOverlayScale),
            Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.Miku,
            ExcludedAudioOutputs = CleanIds(ExcludedAudioOutputs),
        };
    }

    /// <summary>Null stays the "nothing excluded" value so default settings keep comparing equal.</summary>
    private static IReadOnlyList<string>? CleanIds(IReadOnlyList<string>? ids)
    {
        var clean = ids?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        return clean is { Length: > 0 } ? clean : null;
    }

    private static double ClampOrDefault(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
