using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;
using DeviceOverlay.Core.Presentation;

namespace DeviceOverlay.Tests.Presentation;

public sealed class OverlayPresenterTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 15, 0, 0, TimeSpan.Zero);

    private static Device Mouse(int? percentage, bool charging = false, bool online = true, LastKnownBattery? last = null) => new(
        "dev2",
        "PRO X2 SUPERSTRIKE Wireless Mouse",
        DeviceKind.Mouse,
        online,
        percentage is { } p ? new BatteryState(p, charging, IsCritical: false) : null,
        last);

    [Fact]
    public void PresentDevice_ShowsPercentage_WhenDischarging()
    {
        var view = OverlayPresenter.PresentDevice(Mouse(56), Now);

        Assert.Equal("dev2", view.Id);
        Assert.Equal("PRO X2 SUPERSTRIKE Wireless Mouse", view.Name);
        Assert.Equal("PRO X2", view.ShortName);
        Assert.Equal(DeviceKind.Mouse, view.Kind);
        Assert.Equal(BatteryLevel.Medium, view.Level);
        Assert.Equal(0.56, view.Fraction, precision: 3);
        Assert.Equal("56%", view.PercentText);
        Assert.Equal("연결됨", view.StatusText);
        Assert.True(view.IsOnline);
        Assert.False(view.IsCharging);
        Assert.False(view.IsStale);
    }

    [Fact]
    public void PresentDevice_MovesChargingToStatusLine()
    {
        var view = OverlayPresenter.PresentDevice(Mouse(93, charging: true), Now);

        Assert.Equal(BatteryLevel.Charging, view.Level);
        Assert.Equal("93%", view.PercentText);
        Assert.Equal("충전 중", view.StatusText);
        Assert.True(view.IsCharging);
    }

    [Fact]
    public void PresentDevice_ShowsDash_WhenOfflineAndNeverSeen()
    {
        var view = OverlayPresenter.PresentDevice(Mouse(null, online: false), Now);

        Assert.Equal(BatteryLevel.Offline, view.Level);
        Assert.Equal(0, view.Fraction);
        Assert.Equal("–", view.PercentText);
        Assert.Equal("연결 끊김", view.StatusText);
        Assert.False(view.IsOnline);
        Assert.False(view.IsStale);
    }

    [Theory]
    [InlineData(0, "연결 끊김 · 방금 전")]
    [InlineData(10, "연결 끊김 · 10분 전")]
    [InlineData(59, "연결 끊김 · 59분 전")]
    [InlineData(60, "연결 끊김 · 1시간 전")]
    [InlineData(60 * 23 + 59, "연결 끊김 · 23시간 전")]
    [InlineData(60 * 24 * 3, "연결 끊김 · 3일 전")]
    public void PresentDevice_ShowsLastKnownBattery_WhenOffline(int minutesAgo, string expectedStatus)
    {
        var last = new LastKnownBattery(56, Now.AddMinutes(-minutesAgo));

        var view = OverlayPresenter.PresentDevice(Mouse(null, online: false, last: last), Now);

        Assert.Equal(BatteryLevel.Offline, view.Level);
        Assert.Equal(0.56, view.Fraction, precision: 3);
        Assert.Equal("56%", view.PercentText);
        Assert.Equal(expectedStatus, view.StatusText);
        Assert.True(view.IsStale);
    }

    [Fact]
    public void PresentDevice_TreatsFutureTimestampAsJustNow()
    {
        var view = OverlayPresenter.PresentDevice(Mouse(null, online: false, last: new(40, Now.AddMinutes(5))), Now);

        Assert.Equal("연결 끊김 · 방금 전", view.StatusText);
    }

    [Fact]
    public void PresentDevice_ShowsDash_WhileBatteryUnknown()
    {
        var view = OverlayPresenter.PresentDevice(Mouse(null), Now);

        Assert.Equal(BatteryLevel.Unknown, view.Level);
        Assert.Equal("–", view.PercentText);
        Assert.Equal("확인 중", view.StatusText);
    }

    [Theory]
    [InlineData(GHubConnectionStatus.Connecting, 0, "G Hub 연결 중…")]
    [InlineData(GHubConnectionStatus.Disconnected, 0, "G Hub에 연결할 수 없어요. G Hub가 실행 중인지 확인해 주세요.")]
    [InlineData(GHubConnectionStatus.Connected, 0, "배터리를 표시할 기기가 없어요.")]
    [InlineData(GHubConnectionStatus.Connected, 2, null)]
    public void PresentStatus_ExplainsEmptyStates(GHubConnectionStatus status, int count, string? expected)
    {
        var devices = Enumerable.Repeat(Mouse(50), count).ToArray();

        var view = OverlayPresenter.PresentStatus(new DeviceSnapshot(status, devices));

        Assert.Equal(expected, view.EmptyMessage);
        Assert.Equal($"연결된 기기 {count}개", view.CountText);
        Assert.Equal(status == GHubConnectionStatus.Connected, view.IsConnected);
    }

    [Fact]
    public void PresentStatus_CountsOnlyOnlineDevices()
    {
        var snapshot = new DeviceSnapshot(GHubConnectionStatus.Connected, [Mouse(50), Mouse(null, online: false)]);

        Assert.Equal("연결된 기기 1개", OverlayPresenter.PresentStatus(snapshot).CountText);
    }

    [Fact]
    public void PresentStatus_UsesShortEmptyMessageForBar()
    {
        var view = OverlayPresenter.PresentStatus(new DeviceSnapshot(GHubConnectionStatus.Disconnected, []));

        Assert.Equal("G Hub 연결 안 됨", view.BarMessage);
    }
}
