using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Tests.Models;

public sealed class BatteryLevelClassifierTests
{
    private static Device Online(int percentage, bool charging = false) =>
        new("d1", "Mouse", DeviceKind.Mouse, IsOnline: true, new BatteryState(percentage, charging, IsCritical: false));

    [Theory]
    [InlineData(100, BatteryLevel.High)]
    [InlineData(70, BatteryLevel.High)]
    [InlineData(69, BatteryLevel.Medium)]
    [InlineData(30, BatteryLevel.Medium)]
    [InlineData(29, BatteryLevel.Low)]
    [InlineData(0, BatteryLevel.Low)]
    public void Classify_UsesDesignThresholds(int percentage, BatteryLevel expected)
    {
        Assert.Equal(expected, BatteryLevelClassifier.Classify(Online(percentage)));
    }

    [Fact]
    public void Classify_ReturnsCharging_RegardlessOfPercentage()
    {
        Assert.Equal(BatteryLevel.Charging, BatteryLevelClassifier.Classify(Online(10, charging: true)));
    }

    [Fact]
    public void Classify_ReturnsOffline_WhenDeviceIsOff()
    {
        var device = Online(80) with { IsOnline = false };

        Assert.Equal(BatteryLevel.Offline, BatteryLevelClassifier.Classify(device));
    }

    [Fact]
    public void Classify_ReturnsUnknown_WhenBatteryNotReportedYet()
    {
        var device = Online(80) with { Battery = null };

        Assert.Equal(BatteryLevel.Unknown, BatteryLevelClassifier.Classify(device));
    }
}
