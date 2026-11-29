using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows.Input;
using DeviceOverlay.Core.Audio;
using DeviceOverlay.Services;

namespace DeviceOverlay.ViewModels;

/// <summary>One playback device in the settings list.</summary>
public sealed class AudioOutputView(AudioOutput output, bool isCurrent, bool isIncluded, Action<AudioOutputView> includedChanged)
    : ObservableObject
{
    private bool _isIncluded = isIncluded;

    public string Id => output.Id;

    public string Name => output.Name;

    public string ShortName => output.ShortName;

    public bool IsHeadphones => output.Kind == AudioOutputKind.Headphones;

    public bool IsCurrent { get; } = isCurrent;

    /// <summary>Whether the switch button stops at this device.</summary>
    public bool IsIncluded
    {
        get => _isIncluded;
        set
        {
            if (SetField(ref _isIncluded, value))
            {
                includedChanged(this);
            }
        }
    }
}

/// <summary>The playback device button under the slim bar: shows the default device, click moves to the next one.</summary>
public sealed class AudioSwitcherViewModel : ObservableObject
{
    private readonly Func<string, bool> _setDefault;
    private AudioOutputState _state = AudioOutputState.Empty;
    private ImmutableHashSet<string> _excluded;
    private bool _isVisible;

    /// <param name="setDefault">Makes a device the Windows default; returns false if that failed.</param>
    public AudioSwitcherViewModel(bool isVisible, IReadOnlyList<string>? excluded, Func<string, bool> setDefault)
    {
        _isVisible = isVisible;
        _excluded = excluded?.ToImmutableHashSet(StringComparer.Ordinal) ?? ImmutableHashSet.Create<string>(StringComparer.Ordinal);
        _setDefault = setDefault;
        CycleCommand = new RelayCommand(Cycle);
    }

    /// <summary>Raised when a persisted setting (visibility, excluded devices) changes.</summary>
    public event Action? PreferencesChanged;

    public ObservableCollection<AudioOutputView> Outputs { get; } = [];

    public ICommand CycleCommand { get; }

    public AudioOutputView? Current { get; private set; }

    public bool HasOutputs => Outputs.Count > 0;

    public bool ShowsButton => IsVisible && Current is not null;

    public string ButtonToolTip => AudioCycle.Next(_state.Outputs, _excluded, _state.DefaultId) is { } next
        ? $"클릭하면 {next.ShortName}(으)로 바꿔요"
        : "설정에서 바꿀 장치를 2개 이상 켜 주세요";

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (SetField(ref _isVisible, value))
            {
                OnPropertyChanged(nameof(ShowsButton));
                PreferencesChanged?.Invoke();
            }
        }
    }

    /// <summary>Excluded endpoint ids, kept even for devices that are unplugged right now.</summary>
    public IReadOnlyList<string>? ExcludedIds => _excluded.Count > 0 ? [.. _excluded.Order(StringComparer.Ordinal)] : null;

    public void Apply(AudioOutputState state)
    {
        _state = state;
        Outputs.Clear();
        foreach (var output in state.Outputs)
        {
            Outputs.Add(new AudioOutputView(output, output.Id == state.DefaultId, !_excluded.Contains(output.Id), OnIncludedChanged));
        }

        Current = Outputs.FirstOrDefault(o => o.IsCurrent);
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(HasOutputs));
        OnPropertyChanged(nameof(ShowsButton));
        OnPropertyChanged(nameof(ButtonToolTip));
    }

    private void Cycle()
    {
        if (AudioCycle.Next(_state.Outputs, _excluded, _state.DefaultId) is not { } next || !_setDefault(next.Id))
        {
            return;
        }

        // Show the new device now; Windows' own change notification confirms it a moment later.
        Apply(_state with { DefaultId = next.Id });
    }

    private void OnIncludedChanged(AudioOutputView view)
    {
        _excluded = view.IsIncluded ? _excluded.Remove(view.Id) : _excluded.Add(view.Id);
        OnPropertyChanged(nameof(ButtonToolTip));
        PreferencesChanged?.Invoke();
    }
}
