using System.IO;
using System.Windows;
using System.Windows.Threading;
using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;
using DeviceOverlay.Core.Settings;
using DeviceOverlay.Services;
using DeviceOverlay.ViewModels;
using DeviceOverlay.Views;

namespace DeviceOverlay;

/// <summary>Composition root: wires G Hub and Windows audio → view model → window, tray, hotkey and settings.</summary>
public partial class App : Application
{
    private const string MutexName = @"Local\DeviceOverlay.SingleInstance";
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(2);

    /// <summary>Refreshes "N분 전" labels and saves last-known batteries.</summary>
    private static readonly TimeSpan MinuteTick = TimeSpan.FromMinutes(1);

    private readonly CancellationTokenSource _shutdown = new();
    private Mutex? _singleInstance;
    private FileLogger _logger = null!;
    private SettingsStore _settingsStore = null!;
    private LastBatteryStore _lastBatteryStore = null!;
    private IReadOnlyDictionary<string, LastKnownBattery> _savedLastKnown = new Dictionary<string, LastKnownBattery>();
    private DispatcherTimer? _minuteTimer;
    private GHubDeviceSource? _source;
    private GHubClient? _client;
    private Task? _clientRun;
    private OverlayViewModel _vm = null!;
    private OverlayWindow? _window;
    private TrayIconService? _tray;
    private HotkeyService? _hotkey;
    private AudioOutputService? _audio;
    private DispatcherTimer? _saveTimer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(initiallyOwned: true, MutexName, out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Device Overlay가 이미 실행 중이에요. 트레이 아이콘을 확인해 주세요.", "Device Overlay");
            Shutdown();
            return;
        }

        _logger = new FileLogger(FileLogger.DefaultPath);
        HookUnhandledExceptions();

        _settingsStore = new SettingsStore(SettingsStore.DefaultPath);
        var loaded = _settingsStore.Load();
        if (loaded.Warning is not null)
        {
            _logger.Error(loaded.Warning);
        }

        var autoStart = new AutoStartService(_logger);
        _client = new GHubClient();
        _source = new GHubDeviceSource(_client, TimeProvider.System, LoadLastKnown());
        _client.Log += _logger.Info;

        _audio = new AudioOutputService(_logger);
        _vm = new OverlayViewModel(loaded.Settings, autoStart.IsEnabled(), () => _client.RequestRefreshAsync(), autoStart.Set, _audio.SetDefault);
        _audio.Changed += () => _vm.Audio.Apply(_audio.Read());
        _vm.Audio.Apply(_audio.Read());
        _source.SnapshotChanged += snapshot => Dispatcher.BeginInvoke(() => _vm.Apply(snapshot, DateTimeOffset.Now));
        _vm.Apply(_source.Snapshot, DateTimeOffset.Now);
        StartMinuteTimer();

        new ClickSoundService(_logger, () => _vm.SoundVolume).AttachToAllButtons();

        ApplyTheme(_vm.Theme);
        _tray = new TrayIconService(_vm, () => _window?.IsVisible == true, ToggleOverlay, Shutdown);
        ShowNewWindow(loaded.Settings.Left, loaded.Settings.Top, rightEdge: null);
        _vm.PreferencesChanged += ScheduleSave;
        _vm.ThemeChanged += () => Dispatcher.BeginInvoke(RebuildForTheme);

        _clientRun = _client.RunAsync(_shutdown.Token);
        _clientRun.ContinueWith(
            t => _logger.Error("G Hub client stopped unexpectedly", t.Exception),
            TaskContinuationOptions.OnlyOnFaulted);

        _logger.Info("Started");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_window is not null)
        {
            // Each step runs even if an earlier one fails, so the tray icon never lingers.
            RunExitStep("save settings", SaveSettings);
            RunExitStep("save last battery levels", SaveLastKnown);
            _minuteTimer?.Stop();
            RunExitStep("stop G Hub client", () =>
            {
                _shutdown.Cancel();
                WaitQuietly(_clientRun);
                WaitQuietly(_client?.DisposeAsync().AsTask());
            });
            RunExitStep("release hotkey", () => _hotkey?.Dispose());
            RunExitStep("stop audio notifications", () => _audio?.Dispose());
            RunExitStep("remove tray icon", () => _tray?.Dispose());
            _logger.Info("Exited");
        }

        _shutdown.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Puts the theme's palette first in the app resources and reloads the dictionaries that reference it.</summary>
    private void ApplyTheme(AppTheme theme)
    {
        string[] sources =
        [
            $"Themes/Palette.{theme}.xaml",
            "Themes/Tokens.xaml",
            "Themes/Icons.xaml",
            "Themes/Controls.xaml",
        ];

        // Fresh instances: styles resolved StaticResource brushes when first loaded, so reusing them would keep old colors.
        var merged = Resources.MergedDictionaries;
        merged.Clear();
        foreach (var source in sources)
        {
            merged.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/{source}", UriKind.Absolute) });
        }
    }

    private void ShowNewWindow(double? left, double? top, double? rightEdge)
    {
        _window = new OverlayWindow(_vm, left, top, rightEdge);
        _window.PositionChanged += ScheduleSave;
        _window.Show();

        _hotkey = new HotkeyService(_window, ToggleOverlay);
        if (_hotkey.Register() is { } hotkeyError)
        {
            _logger.Error(hotkeyError);
            _tray?.ShowNotice("단축키 등록 실패", hotkeyError);
        }
    }

    /// <summary>Theme changed: reload resources and swap in a new window at the same spot (right edge kept).</summary>
    private void RebuildForTheme()
    {
        if (_window is not { } old)
        {
            return;
        }

        var (top, rightEdge) = (old.Top, old.Left + old.ActualWidth);
        _hotkey?.Dispose();
        old.PositionChanged -= ScheduleSave;
        old.Close();

        ApplyTheme(_vm.Theme);
        ShowNewWindow(left: null, top, rightEdge);
        _logger.Info($"Theme switched to {_vm.Theme}");
    }

    private void ToggleOverlay()
    {
        if (_window is null)
        {
            return;
        }

        if (_window.IsVisible)
        {
            _window.Hide();
        }
        else
        {
            _window.Show();
        }
    }

    private void ScheduleSave()
    {
        _saveTimer ??= CreateSaveTimer();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private DispatcherTimer CreateSaveTimer()
    {
        var timer = new DispatcherTimer { Interval = SaveDelay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            SaveSettings();
        };
        return timer;
    }

    private void SaveSettings()
    {
        if (_window is null)
        {
            return;
        }

        try
        {
            _settingsStore.Save(_vm.ToSettings(_window.Left, _window.Top));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error($"Could not save settings to '{_settingsStore.FilePath}'", ex);
        }
    }

    private IReadOnlyDictionary<string, LastKnownBattery> LoadLastKnown()
    {
        _lastBatteryStore = new LastBatteryStore(LastBatteryStore.DefaultPath);
        var result = _lastBatteryStore.Load();
        if (result.Warning is not null)
        {
            _logger.Error(result.Warning);
        }

        _savedLastKnown = result.Batteries;
        return result.Batteries;
    }

    private void StartMinuteTimer()
    {
        _minuteTimer = new DispatcherTimer { Interval = MinuteTick };
        _minuteTimer.Tick += (_, _) =>
        {
            if (_source is null)
            {
                return;
            }

            _vm.Apply(_source.Snapshot, DateTimeOffset.Now);
            SaveLastKnown();
        };
        _minuteTimer.Start();
    }

    /// <summary>Writes last-known batteries if they changed since the last write.</summary>
    private void SaveLastKnown()
    {
        if (_source is null)
        {
            return;
        }

        var current = _source.LastKnown;
        if (current.Count == _savedLastKnown.Count
            && current.All(pair => _savedLastKnown.TryGetValue(pair.Key, out var saved) && saved == pair.Value))
        {
            return;
        }

        try
        {
            _lastBatteryStore.Save(current);
            _savedLastKnown = current;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error($"Could not save last battery levels to '{_lastBatteryStore.FilePath}'", ex);
        }
    }

    private void RunExitStep(string name, Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            _logger.Error($"Exit step '{name}' failed", ex);
        }
    }

    private void WaitQuietly(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            task.Wait(ShutdownWait);
        }
        catch (AggregateException ex)
        {
            _logger.Error("Error while shutting down", ex);
        }
    }

    private void HookUnhandledExceptions()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            _logger.Error("Unhandled UI exception", args.Exception);
            MessageBox.Show(
                $"예기치 못한 오류로 오버레이를 종료해요.\n로그: {_logger.FilePath}",
                "Device Overlay",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger.Error("Unhandled exception", args.ExceptionObject as Exception);
    }
}
