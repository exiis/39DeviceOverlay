using System.Collections.Immutable;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.GHub;

/// <summary>
/// Immutable view of what G Hub has told us so far. Each <see cref="Apply"/> returns a new tracker.
/// Also remembers each device's last battery reading (by <see cref="GHubDevice.StableKey"/>) so an
/// offline device can still show it.
/// </summary>
public sealed class DeviceTracker
{
    private readonly TimeProvider _clock;
    private readonly ImmutableDictionary<string, GHubDevice> _devices;
    private readonly ImmutableDictionary<string, BatteryState> _batteries;

    private DeviceTracker(
        TimeProvider clock,
        ImmutableDictionary<string, GHubDevice> devices,
        ImmutableDictionary<string, BatteryState> batteries,
        ImmutableDictionary<string, LastKnownBattery> lastKnown)
    {
        _clock = clock;
        _devices = devices;
        _batteries = batteries;
        LastKnown = RecordOnlineReadings(clock, devices, batteries, lastKnown);
        Devices = BuildDevices(devices, batteries, LastKnown);
    }

    public static DeviceTracker Empty { get; } = Create(TimeProvider.System);

    /// <summary>Battery-capable devices, mice first, then headsets, keyboards, others; by name within a kind.</summary>
    public IReadOnlyList<Device> Devices { get; }

    /// <summary>Last reading per physical device, including devices not currently listed. Persist this between runs.</summary>
    public ImmutableDictionary<string, LastKnownBattery> LastKnown { get; }

    public static DeviceTracker Create(TimeProvider clock, IReadOnlyDictionary<string, LastKnownBattery>? lastKnown = null) => new(
        clock,
        ImmutableDictionary<string, GHubDevice>.Empty,
        ImmutableDictionary<string, BatteryState>.Empty,
        lastKnown?.ToImmutableDictionary() ?? ImmutableDictionary<string, LastKnownBattery>.Empty);

    public DeviceTracker Apply(GHubMessage message) => message switch
    {
        DeviceListMessage list => ApplyList(list),
        BatteryMessage battery => With(_devices, _batteries.SetItem(battery.DeviceId, battery.Battery)),
        ErrorMessage error when TryGetBatteryDeviceId(error.Path, out var id) => With(_devices, _batteries.Remove(id)),
        _ => this,
    };

    /// <summary>Forget the current G Hub session (it disconnected) but keep the last-known readings.</summary>
    public DeviceTracker Reset() => With(
        ImmutableDictionary<string, GHubDevice>.Empty,
        ImmutableDictionary<string, BatteryState>.Empty);

    private DeviceTracker With(
        ImmutableDictionary<string, GHubDevice> devices,
        ImmutableDictionary<string, BatteryState> batteries) =>
        new(_clock, devices, batteries, LastKnown);

    private DeviceTracker ApplyList(DeviceListMessage list)
    {
        var devices = list.Devices
            .GroupBy(d => d.Id)
            .ToImmutableDictionary(g => g.Key, g => g.Last());

        // A live battery is only trusted while its device is listed and active; otherwise it is stale.
        var batteries = _batteries
            .Where(pair => !_devices.ContainsKey(pair.Key) || (devices.TryGetValue(pair.Key, out var d) && d.IsActive))
            .ToImmutableDictionary();

        return With(devices, batteries);
    }

    private static ImmutableDictionary<string, LastKnownBattery> RecordOnlineReadings(
        TimeProvider clock,
        ImmutableDictionary<string, GHubDevice> devices,
        ImmutableDictionary<string, BatteryState> batteries,
        ImmutableDictionary<string, LastKnownBattery> lastKnown)
    {
        var now = clock.GetUtcNow();
        var builder = lastKnown.ToBuilder();
        foreach (var device in devices.Values.Where(d => d.IsActive && d.HasBatteryStatus))
        {
            if (batteries.TryGetValue(device.Id, out var battery))
            {
                builder[device.StableKey] = new LastKnownBattery(battery.Percentage, now);
            }
        }

        return builder.ToImmutable();
    }

    private static IReadOnlyList<Device> BuildDevices(
        ImmutableDictionary<string, GHubDevice> devices,
        ImmutableDictionary<string, BatteryState> batteries,
        ImmutableDictionary<string, LastKnownBattery> lastKnown) =>
        devices.Values
            .Where(d => d.HasBatteryStatus)
            .Select(d => new Device(
                d.Id,
                d.Name,
                ToKind(d.DeviceType),
                d.IsActive,
                d.IsActive ? batteries.GetValueOrDefault(d.Id) : null,
                d.IsActive ? null : lastKnown.GetValueOrDefault(d.StableKey)))
            .OrderBy(d => d.Kind)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToImmutableArray();

    private static DeviceKind ToKind(string deviceType) => deviceType.ToUpperInvariant() switch
    {
        "MOUSE" => DeviceKind.Mouse,
        "HEADSET" => DeviceKind.Headset,
        "KEYBOARD" => DeviceKind.Keyboard,
        _ => DeviceKind.Other,
    };

    private static bool TryGetBatteryDeviceId(string path, out string deviceId)
    {
        const string prefix = "/battery/";
        const string suffix = "/state";
        if (path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(suffix, StringComparison.Ordinal)
            && path.Length > prefix.Length + suffix.Length)
        {
            deviceId = path[prefix.Length..^suffix.Length];
            return true;
        }

        deviceId = string.Empty;
        return false;
    }
}
