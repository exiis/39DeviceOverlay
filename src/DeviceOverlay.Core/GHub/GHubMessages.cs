using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.GHub;

/// <summary>
/// A device entry from G Hub's /devices/list. <see cref="Id"/> (e.g. "dev00000002") is only stable while
/// G Hub runs; <see cref="UnitId"/> is the device's serial and survives restarts, when G Hub reports one.
/// </summary>
public sealed record GHubDevice(
    string Id,
    string Name,
    string DeviceType,
    string State,
    bool HasBatteryStatus,
    string UnitId = "")
{
    public const string ActiveState = "ACTIVE";

    public bool IsActive => string.Equals(State, ActiveState, StringComparison.OrdinalIgnoreCase);

    /// <summary>Key that identifies the physical device across G Hub and app restarts.</summary>
    public string StableKey => UnitId.Length > 0 ? $"unit:{UnitId}" : $"name:{Name}";
}

public abstract record GHubMessage;

public sealed record DeviceListMessage(IReadOnlyList<GHubDevice> Devices) : GHubMessage;

public sealed record BatteryMessage(string DeviceId, BatteryState Battery) : GHubMessage;

/// <summary>G Hub reported that a device was connected, disconnected or changed state.</summary>
public sealed record DeviceStateChangedMessage : GHubMessage;

/// <summary>G Hub answered a request with an error, e.g. NO_SUCH_PATH for a device that is off.</summary>
public sealed record ErrorMessage(string Path, string Code) : GHubMessage;

public sealed record IgnoredMessage(string? Path) : GHubMessage;
