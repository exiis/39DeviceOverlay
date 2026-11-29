using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Tests.GHub;

public sealed class DeviceTrackerTests
{
    private static readonly GHubDevice WiredHeadset = new("dev0", "PRO X Gaming Headset", "HEADSET", "ACTIVE", HasBatteryStatus: false);
    private static readonly GHubDevice G522 = new("dev1", "G522 Gaming Headset", "HEADSET", "ACTIVE", HasBatteryStatus: true);
    private static readonly GHubDevice Mouse = new("dev2", "PRO X2 SUPERSTRIKE Wireless Mouse", "MOUSE", "ACTIVE", HasBatteryStatus: true);

    private static DeviceListMessage List(params GHubDevice[] devices) => new(devices);

    private static BatteryMessage Battery(string id, int percentage, bool charging = false) =>
        new(id, new BatteryState(percentage, charging, IsCritical: false));

    [Fact]
    public void Empty_HasNoDevices()
    {
        Assert.Empty(DeviceTracker.Empty.Devices);
    }

    [Fact]
    public void Apply_DeviceList_ShowsOnlyBatteryCapableDevices_MouseFirst()
    {
        var tracker = DeviceTracker.Empty.Apply(List(WiredHeadset, G522, Mouse));

        Assert.Collection(
            tracker.Devices,
            d => Assert.Equal(new Device("dev2", Mouse.Name, DeviceKind.Mouse, true, null), d),
            d => Assert.Equal(new Device("dev1", G522.Name, DeviceKind.Headset, true, null), d));
    }

    [Fact]
    public void Apply_Battery_AttachesStateToDevice()
    {
        var tracker = DeviceTracker.Empty
            .Apply(List(Mouse))
            .Apply(Battery("dev2", 56));

        Assert.Equal(56, Assert.Single(tracker.Devices).Battery?.Percentage);
    }

    [Fact]
    public void Apply_BatteryBeforeList_IsKeptUntilDeviceAppears()
    {
        var tracker = DeviceTracker.Empty
            .Apply(Battery("dev2", 40))
            .Apply(List(Mouse));

        Assert.Equal(40, Assert.Single(tracker.Devices).Battery?.Percentage);
    }

    [Fact]
    public void Apply_DoesNotMutatePreviousTracker()
    {
        var before = DeviceTracker.Empty.Apply(List(Mouse));

        _ = before.Apply(Battery("dev2", 90));

        Assert.Null(Assert.Single(before.Devices).Battery);
    }

    [Fact]
    public void Apply_InactiveDevice_IsOfflineAndDropsStaleBattery()
    {
        var tracker = DeviceTracker.Empty
            .Apply(List(G522))
            .Apply(Battery("dev1", 60))
            .Apply(List(G522 with { State = "BLOCKED" }));

        var device = Assert.Single(tracker.Devices);
        Assert.False(device.IsOnline);
        Assert.Null(device.Battery);
    }

    [Fact]
    public void Apply_DeviceRemovedFromList_DisappearsWithItsBattery()
    {
        var tracker = DeviceTracker.Empty
            .Apply(List(Mouse, G522))
            .Apply(Battery("dev1", 60))
            .Apply(List(Mouse))
            .Apply(List(Mouse, G522));

        Assert.All(tracker.Devices, d => Assert.Null(d.Battery));
    }

    [Fact]
    public void Apply_BatteryPathError_ClearsThatDevicesBattery()
    {
        var tracker = DeviceTracker.Empty
            .Apply(List(G522))
            .Apply(Battery("dev1", 60))
            .Apply(new ErrorMessage("/battery/dev1/state", "NO_SUCH_PATH"));

        Assert.Null(Assert.Single(tracker.Devices).Battery);
    }

    [Theory]
    [InlineData("KEYBOARD", DeviceKind.Keyboard)]
    [InlineData("keyboard", DeviceKind.Keyboard)]
    [InlineData("HEADSET", DeviceKind.Headset)]
    [InlineData("MOUSE", DeviceKind.Mouse)]
    [InlineData("SPEAKER", DeviceKind.Other)]
    [InlineData("", DeviceKind.Other)]
    public void Apply_MapsDeviceTypeToKind(string deviceType, DeviceKind expected)
    {
        var tracker = DeviceTracker.Empty.Apply(List(Mouse with { DeviceType = deviceType }));

        Assert.Equal(expected, Assert.Single(tracker.Devices).Kind);
    }

    [Fact]
    public void Apply_SortsBySameKindByName()
    {
        var a = new GHubDevice("a", "Zeta Mouse", "MOUSE", "ACTIVE", true);
        var b = new GHubDevice("b", "Alpha Mouse", "MOUSE", "ACTIVE", true);
        var k = new GHubDevice("k", "Keys", "KEYBOARD", "ACTIVE", true);

        var tracker = DeviceTracker.Empty.Apply(List(k, a, b));

        Assert.Equal(["b", "a", "k"], tracker.Devices.Select(d => d.Id));
    }

    [Theory]
    [MemberData(nameof(NeutralMessages))]
    public void Apply_NeutralMessages_LeaveDevicesUnchanged(GHubMessage message)
    {
        var before = DeviceTracker.Empty.Apply(List(Mouse)).Apply(Battery("dev2", 50));

        var after = before.Apply(message);

        Assert.Equal(before.Devices, after.Devices);
    }

    public static TheoryData<GHubMessage> NeutralMessages() => new()
    {
        new IgnoredMessage("/"),
        new DeviceStateChangedMessage(),
        new ErrorMessage("/devices/list", "INTERNAL"),
    };
}
