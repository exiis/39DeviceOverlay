using System.Runtime.InteropServices;
using System.Windows.Threading;
using DeviceOverlay.Core.Audio;
using DeviceOverlay.Interop;

namespace DeviceOverlay.Services;

public sealed record AudioOutputState(IReadOnlyList<AudioOutput> Outputs, string? DefaultId)
{
    public static readonly AudioOutputState Empty = new([], null);
}

/// <summary>
/// Lists Windows playback devices, reports the default one and switches it. Create and use on the UI thread;
/// <see cref="Changed"/> is raised there too, once per burst of Windows notifications.
/// </summary>
internal sealed class AudioOutputService : IDisposable
{
    /// <summary>Windows sends several notifications per switch or plug; wait for them to settle.</summary>
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(150);

    private static readonly ERole[] AllRoles = [ERole.Console, ERole.Multimedia, ERole.Communications];

    private readonly FileLogger _logger;
    private readonly IMMDeviceEnumerator? _enumerator;
    private readonly NotificationClient? _notifications;
    private readonly DispatcherTimer _settleTimer;

    public AudioOutputService(FileLogger logger)
    {
        _logger = logger;
        _settleTimer = new DispatcherTimer { Interval = SettleDelay };
        _settleTimer.Tick += (_, _) =>
        {
            _settleTimer.Stop();
            Changed?.Invoke();
        };

        try
        {
            _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            _notifications = new NotificationClient(Dispatcher.CurrentDispatcher, ScheduleChanged);
            Check(_enumerator.RegisterEndpointNotificationCallback(_notifications), "register notifications");
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            _logger.Error("Audio device list unavailable", ex);
            _enumerator = null;
        }
    }

    /// <summary>Devices were added, removed or the default changed.</summary>
    public event Action? Changed;

    public AudioOutputState Read()
    {
        if (_enumerator is null)
        {
            return AudioOutputState.Empty;
        }

        try
        {
            return new AudioOutputState(ReadOutputs(_enumerator), ReadDefaultId(_enumerator));
        }
        catch (COMException ex)
        {
            _logger.Error("Could not read audio devices", ex);
            return AudioOutputState.Empty;
        }
    }

    /// <summary>Makes <paramref name="id"/> the default for every role, so calls (Discord etc.) follow too.</summary>
    /// <returns>False if Windows refused; the reason is logged.</returns>
    public bool SetDefault(string id)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClientCom();
            try
            {
                foreach (var role in AllRoles)
                {
                    Check(policy.SetDefaultEndpoint(id, role), $"set default ({role})");
                }
            }
            finally
            {
                Marshal.ReleaseComObject(policy);
            }

            _logger.Info($"Default audio output set to {id}");
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            _logger.Error($"Could not switch audio output to {id}", ex);
            return false;
        }
    }

    public void Dispose()
    {
        _settleTimer.Stop();
        if (_enumerator is null || _notifications is null)
        {
            return;
        }

        _enumerator.UnregisterEndpointNotificationCallback(_notifications);
        Marshal.ReleaseComObject(_enumerator);
    }

    private void ScheduleChanged()
    {
        _settleTimer.Stop();
        _settleTimer.Start();
    }

    private static List<AudioOutput> ReadOutputs(IMMDeviceEnumerator enumerator)
    {
        Check(enumerator.EnumAudioEndpoints(EDataFlow.Render, CoreAudioConstants.DeviceStateActive, out var collection), "list devices");
        Check(collection.GetCount(out var count), "count devices");

        var outputs = new List<AudioOutput>((int)count);
        for (uint i = 0; i < count; i++)
        {
            Check(collection.Item(i, out var device), "get device");
            Check(device.GetId(out var id), "get device id");
            Check(device.OpenPropertyStore(CoreAudioConstants.StgmRead, out var properties), "open properties");

            var name = ReadString(properties, CoreAudioConstants.FriendlyName) ?? id;
            var formFactor = ReadUInt(properties, CoreAudioConstants.FormFactor);
            outputs.Add(new AudioOutput(id, name, AudioOutputNames.Kind((int?)formFactor, name)));
        }

        // Windows' enumeration order isn't guaranteed; sort so the cycle order stays put.
        return [.. outputs.OrderBy(o => o.ShortName, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string? ReadDefaultId(IMMDeviceEnumerator enumerator)
    {
        // E_NOTFOUND (no playback device at all) is a normal state, not an error.
        if (enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device) != 0)
        {
            return null;
        }

        return device.GetId(out var id) == 0 ? id : null;
    }

    private static string? ReadString(IPropertyStore properties, PropertyKey key)
    {
        var value = default(PropVariant);
        try
        {
            if (properties.GetValue(ref key, out value) != 0 || value.VarType != CoreAudioConstants.VtLpwstr)
            {
                return null;
            }

            return Marshal.PtrToStringUni(value.Pointer);
        }
        finally
        {
            NativeAudio.PropVariantClear(ref value);
        }
    }

    private static uint? ReadUInt(IPropertyStore properties, PropertyKey key)
    {
        var value = default(PropVariant);
        try
        {
            return properties.GetValue(ref key, out value) == 0 && value.VarType == CoreAudioConstants.VtUi4 ? value.UInt32 : null;
        }
        finally
        {
            NativeAudio.PropVariantClear(ref value);
        }
    }

    private static void Check(int hresult, string what)
    {
        if (hresult != 0)
        {
            throw new COMException($"Core Audio: {what} failed", hresult);
        }
    }

    /// <summary>Windows calls this on its own threads; hop to the UI thread and do nothing else here.</summary>
    [ComVisible(true)]
    private sealed class NotificationClient(Dispatcher dispatcher, Action changed) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => Post();

        public void OnDeviceAdded(string deviceId) => Post();

        public void OnDeviceRemoved(string deviceId) => Post();

        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
        {
            if (flow == EDataFlow.Render)
            {
                Post();
            }
        }

        public void OnPropertyValueChanged(string deviceId, PropertyKey key)
        {
            // Fires constantly (volume, formats); names rarely change, so ignore.
        }

        private void Post() => dispatcher.BeginInvoke(changed);
    }
}
