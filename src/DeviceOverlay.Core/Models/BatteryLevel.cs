namespace DeviceOverlay.Core.Models;

public enum BatteryLevel
{
    High,
    Medium,
    Low,
    Charging,
    Unknown,
    Offline,
}

public static class BatteryLevelClassifier
{
    public const int HighThreshold = 70;
    public const int MediumThreshold = 30;

    public static BatteryLevel Classify(Device device)
    {
        if (!device.IsOnline)
        {
            return BatteryLevel.Offline;
        }

        if (device.Battery is null)
        {
            return BatteryLevel.Unknown;
        }

        if (device.Battery.IsCharging)
        {
            return BatteryLevel.Charging;
        }

        return device.Battery.Percentage switch
        {
            >= HighThreshold => BatteryLevel.High,
            >= MediumThreshold => BatteryLevel.Medium,
            _ => BatteryLevel.Low,
        };
    }
}
