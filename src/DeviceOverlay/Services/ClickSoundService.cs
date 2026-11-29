using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DeviceOverlay.Services;

/// <summary>Plays a short click for every button and toggle in the overlay (any <see cref="ButtonBase"/>).</summary>
internal sealed class ClickSoundService
{
    private static readonly string SoundPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds", "click.mp3");

    private readonly MediaPlayer _player = new();
    private readonly FileLogger _logger;
    private readonly Func<double> _volume;
    private readonly bool _isAvailable;

    /// <param name="volume">Read on every click, so volume changes apply immediately. 0 = mute.</param>
    public ClickSoundService(FileLogger logger, Func<double> volume)
    {
        _logger = logger;
        _volume = volume;
        _isAvailable = File.Exists(SoundPath);
        if (!_isAvailable)
        {
            logger.Error($"Click sound not found at '{SoundPath}'; buttons will be silent.");
            return;
        }

        _player.MediaFailed += (_, e) => _logger.Error("Click sound failed to play", e.ErrorException);
        _player.Open(new Uri(SoundPath));
    }

    /// <summary>Hooks Click on every ButtonBase in the app. Call once, on the UI thread.</summary>
    public void AttachToAllButtons() =>
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => Play()));

    public void Play()
    {
        var volume = _volume();
        if (!_isAvailable || volume <= 0)
        {
            return;
        }

        _player.Volume = volume;

        // Rewind so rapid clicks restart the sound instead of being ignored.
        _player.Stop();
        _player.Position = TimeSpan.Zero;
        _player.Play();
    }
}
