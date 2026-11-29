using System.Collections.ObjectModel;
using System.Windows.Input;
using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Presentation;
using DeviceOverlay.Core.Settings;

namespace DeviceOverlay.ViewModels;

/// <summary>State behind the slim bar and the detail panel. Touch only from the UI thread.</summary>
public sealed class OverlayViewModel : ObservableObject
{
    private readonly Func<Task> _refresh;
    private readonly Func<bool, bool> _setAutoStart;

    private StatusView _status = OverlayPresenter.PresentStatus(DeviceSnapshot.Initial);
    private double _barOpacity;
    private double _soundVolume;
    private double _overlayScale;
    private bool _isAnimationEnabled;
    private AppTheme _theme;
    private bool _isPanelExpanded;
    private bool _isLocked;
    private bool _isAutoStart;
    private bool _isSettingsOpen;

    /// <param name="refresh">Asks the device source to re-read G Hub.</param>
    /// <param name="setAutoStart">Applies the Windows startup setting; returns the state actually in effect.</param>
    /// <param name="setDefaultAudioOutput">Makes a playback device the Windows default; returns false if that failed.</param>
    public OverlayViewModel(
        AppSettings settings,
        bool isAutoStart,
        Func<Task> refresh,
        Func<bool, bool> setAutoStart,
        Func<string, bool> setDefaultAudioOutput)
    {
        _refresh = refresh;
        _setAutoStart = setAutoStart;
        _barOpacity = settings.BarOpacity;
        _soundVolume = settings.SoundVolume;
        _overlayScale = settings.OverlayScale;
        _isAnimationEnabled = settings.IsAnimationEnabled;
        _theme = settings.Theme;
        _isPanelExpanded = settings.IsPanelExpanded;
        _isLocked = settings.IsLocked;
        _isAutoStart = isAutoStart;
        Audio = new AudioSwitcherViewModel(settings.IsAudioSwitcherVisible, settings.ExcludedAudioOutputs, setDefaultAudioOutput);
        Audio.PreferencesChanged += () => PreferencesChanged?.Invoke();

        TogglePanelCommand = new RelayCommand(() => IsPanelExpanded = !IsPanelExpanded);
        ToggleSettingsCommand = new RelayCommand(() => IsSettingsOpen = !IsSettingsOpen);
        ToggleLockCommand = new RelayCommand(() => IsLocked = !IsLocked);
        UseMikuThemeCommand = new RelayCommand(() => Theme = AppTheme.Miku);
        UseTetoThemeCommand = new RelayCommand(() => Theme = AppTheme.Teto);
        RefreshCommand = new RelayCommand(() => _ = _refresh());
    }

    /// <summary>Raised when a persisted preference changes (opacity, volume, size, panel, lock, audio button).</summary>
    public event Action? PreferencesChanged;

    /// <summary>Raised after <see cref="Theme"/> changes; the window must be rebuilt to pick up the new resources.</summary>
    public event Action? ThemeChanged;

    public ObservableCollection<DeviceView> Devices { get; } = [];

    public AudioSwitcherViewModel Audio { get; }

    public ICommand TogglePanelCommand { get; }

    public ICommand ToggleSettingsCommand { get; }

    public ICommand ToggleLockCommand { get; }

    public ICommand UseMikuThemeCommand { get; }

    public ICommand UseTetoThemeCommand { get; }

    public ICommand RefreshCommand { get; }

    public string CountText => _status.CountText;

    public string? EmptyMessage => _status.EmptyMessage;

    public string? BarMessage => _status.BarMessage;

    public bool HasEmptyMessage => _status.EmptyMessage is not null;

    public bool IsConnected => _status.IsConnected;

    public double BarOpacity
    {
        get => _barOpacity;
        set => SetPreference(ref _barOpacity, Math.Clamp(value, AppSettings.MinBarOpacity, AppSettings.MaxBarOpacity));
    }

    /// <summary>Click sound volume, 0 = mute.</summary>
    public double SoundVolume
    {
        get => _soundVolume;
        set => SetPreference(ref _soundVolume, Math.Clamp(value, AppSettings.MinSoundVolume, AppSettings.MaxSoundVolume));
    }

    /// <summary>Scale of the whole overlay (bar and panel), 1 = design size.</summary>
    public double OverlayScale
    {
        get => _overlayScale;
        set => SetPreference(ref _overlayScale, Math.Clamp(value, AppSettings.MinOverlayScale, AppSettings.MaxOverlayScale));
    }

    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (!Enum.IsDefined(value) || !SetField(ref _theme, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsMikuTheme));
            OnPropertyChanged(nameof(IsTetoTheme));
            PreferencesChanged?.Invoke();
            ThemeChanged?.Invoke();
        }
    }

    public bool IsMikuTheme => Theme == AppTheme.Miku;

    public bool IsTetoTheme => Theme == AppTheme.Teto;

    /// <summary>Star twinkle on the slim bar.</summary>
    public bool IsAnimationEnabled
    {
        get => _isAnimationEnabled;
        set => SetPreference(ref _isAnimationEnabled, value);
    }

    public bool IsPanelExpanded
    {
        get => _isPanelExpanded;
        set => SetPreference(ref _isPanelExpanded, value);
    }

    /// <summary>Locked = click-through everywhere except the bar's lock button, which unlocks it again.</summary>
    public bool IsLocked
    {
        get => _isLocked;
        set => SetPreference(ref _isLocked, value);
    }

    public bool IsAutoStart
    {
        get => _isAutoStart;
        set
        {
            var applied = _setAutoStart(value);
            // Always notify: if the registry write failed the checkbox must snap back.
            _isAutoStart = applied;
            OnPropertyChanged();
        }
    }

    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        set => SetField(ref _isSettingsOpen, value);
    }

    public AppSettings ToSettings(double? left, double? top) =>
        new(left, top, BarOpacity, IsPanelExpanded, IsLocked, SoundVolume, OverlayScale, IsAnimationEnabled, Theme,
            Audio.IsVisible, Audio.ExcludedIds);

    private void SetPreference<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetField(ref field, value, propertyName))
        {
            PreferencesChanged?.Invoke();
        }
    }

    /// <param name="now">Used for "N분 전" on offline devices; re-apply periodically to keep it fresh.</param>
    public void Apply(DeviceSnapshot snapshot, DateTimeOffset now)
    {
        _status = OverlayPresenter.PresentStatus(snapshot);
        SyncDevices(snapshot.Devices.Select(d => OverlayPresenter.PresentDevice(d, now)).ToList());

        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(BarMessage));
        OnPropertyChanged(nameof(HasEmptyMessage));
        OnPropertyChanged(nameof(IsConnected));
    }

    /// <summary>Replaces only rows that changed so ring animations run from their previous value.</summary>
    private void SyncDevices(IReadOnlyList<DeviceView> next)
    {
        for (var i = 0; i < next.Count; i++)
        {
            var existing = Devices.Select((d, index) => (d, index)).FirstOrDefault(p => p.d.Id == next[i].Id);
            if (existing.d is null)
            {
                Devices.Insert(i, next[i]);
            }
            else
            {
                if (existing.index != i)
                {
                    Devices.Move(existing.index, i);
                }

                if (Devices[i] != next[i])
                {
                    Devices[i] = next[i];
                }
            }
        }

        while (Devices.Count > next.Count)
        {
            Devices.RemoveAt(Devices.Count - 1);
        }
    }
}
