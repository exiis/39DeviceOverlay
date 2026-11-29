using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Tests.GHub;

public sealed class DeviceTrackerLastKnownTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 14, 0, 0, TimeSpan.Zero);

    private static readonly GHubDevice Mouse = new("dev2", "PRO X2", "MOUSE", "ACTIVE", true, UnitId: "153646377");
    private static readonly GHubDevice Headset = new("dev1", "G522", "HEADSET", "ACTIVE", true);

    private static BatteryMessage Battery(string id, int percentage) =>
        new(id, new BatteryState(percentage, IsCharging: false, IsCritical: false));

    [Fact]
    public void OfflineDevice_ShowsLastReadingAndWhenItWasSeen()
    {
        var clock = new ManualClock(T0);
        var tracker = DeviceTracker.Create(clock)
            .Apply(new DeviceListMessage([Mouse]))
            .Apply(Battery("dev2", 56));

        clock.Now = T0.AddMinutes(10);
        tracker = tracker.Apply(new DeviceListMessage([Mouse with { State = "INACTIVE" }]));

        var device = Assert.Single(tracker.Devices);
        Assert.False(device.IsOnline);
        Assert.Null(device.Battery);
        Assert.Equal(new LastKnownBattery(56, T0), device.LastKnown);
    }

    [Fact]
    public void OnlineDevice_HasNoLastKnown_ButRefreshesIt()
    {
        var clock = new ManualClock(T0);
        var tracker = DeviceTracker.Create(clock)
            .Apply(new DeviceListMessage([Mouse]))
            .Apply(Battery("dev2", 56));

        clock.Now = T0.AddMinutes(5);
        tracker = tracker.Apply(Battery("dev2", 55));

        Assert.Null(Assert.Single(tracker.Devices).LastKnown);
        Assert.Equal(new LastKnownBattery(55, T0.AddMinutes(5)), tracker.LastKnown["unit:153646377"]);
    }

    [Fact]
    public void LastKnown_SurvivesGHubIdChange_ViaUnitId()
    {
        var tracker = DeviceTracker.Create(new ManualClock(T0))
            .Apply(new DeviceListMessage([Mouse]))
            .Apply(Battery("dev2", 70))
            .Apply(new DeviceListMessage([Mouse with { Id = "dev9", State = "INACTIVE" }]));

        Assert.Equal(70, Assert.Single(tracker.Devices).LastKnown?.Percentage);
    }

    [Fact]
    public void LastKnown_FallsBackToName_WhenNoUnitId()
    {
        var tracker = DeviceTracker.Create(new ManualClock(T0))
            .Apply(new DeviceListMessage([Headset]))
            .Apply(Battery("dev1", 60))
            .Apply(new DeviceListMessage([Headset with { State = "BLOCKED" }]));

        Assert.Equal(60, Assert.Single(tracker.Devices).LastKnown?.Percentage);
        Assert.True(tracker.LastKnown.ContainsKey("name:G522"));
    }

    [Fact]
    public void Create_SeedsLastKnown_FromPreviousRun()
    {
        var seed = new Dictionary<string, LastKnownBattery> { ["unit:153646377"] = new(42, T0.AddDays(-1)) };

        var tracker = DeviceTracker.Create(new ManualClock(T0), seed)
            .Apply(new DeviceListMessage([Mouse with { State = "INACTIVE" }]));

        Assert.Equal(new LastKnownBattery(42, T0.AddDays(-1)), Assert.Single(tracker.Devices).LastKnown);
    }

    [Fact]
    public void BatteryBeforeList_IsRecordedOnceDeviceIsKnown()
    {
        var tracker = DeviceTracker.Create(new ManualClock(T0))
            .Apply(Battery("dev2", 33))
            .Apply(new DeviceListMessage([Mouse]));

        Assert.Equal(33, tracker.LastKnown["unit:153646377"].Percentage);
    }

    [Fact]
    public void WithoutReset_KeepsLastKnown_AfterDeviceListIsCleared()
    {
        var tracker = DeviceTracker.Create(new ManualClock(T0))
            .Apply(new DeviceListMessage([Mouse]))
            .Apply(Battery("dev2", 80));

        var reset = tracker.Reset();

        Assert.Empty(reset.Devices);
        Assert.Equal(80, reset.LastKnown["unit:153646377"].Percentage);
    }
}

internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
