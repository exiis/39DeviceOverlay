namespace DeviceOverlay.Core.Models;

public enum DeviceKind
{
    Mouse,
    Headset,
    Keyboard,
    Other,
}

public sealed record BatteryState(int Percentage, bool IsCharging, bool IsCritical);

/// <summary>The last battery reading seen while the device was online.</summary>
public sealed record LastKnownBattery(int Percentage, DateTimeOffset SeenAt);

/// <summary>
/// A device as shown in the overlay. Battery is null until G Hub reports it, and always null while offline;
/// LastKnown is only set while offline, if a reading was ever seen.
/// </summary>
public sealed record Device(
    string Id,
    string Name,
    DeviceKind Kind,
    bool IsOnline,
    BatteryState? Battery,
    LastKnownBattery? LastKnown = null);
