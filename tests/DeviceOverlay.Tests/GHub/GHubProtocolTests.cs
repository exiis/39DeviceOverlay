using System.Text.Json;
using DeviceOverlay.Core.GHub;

namespace DeviceOverlay.Tests.GHub;

public sealed class GHubProtocolTests
{
    // Shapes captured from a live G Hub (lghub_agent, port 9010) on 2026-11-29.
    private const string DeviceListJson = """
        {"msgId":"","verb":"GET","path":"/devices/list","origin":"backend","payload":{"deviceInfos":[
          {"id":"dev00000000","displayName":"PRO X","extendedDisplayName":"PRO X Gaming Headset","deviceType":"HEADSET","state":"ACTIVE","capabilities":{"hasBatteryStatus":false}},
          {"id":"dev00000001","displayName":"G522","extendedDisplayName":"G522 Gaming Headset","deviceType":"HEADSET","state":"BLOCKED","capabilities":{"hasBatteryStatus":true}},
          {"id":"dev00000002","displayName":"PRO X2","extendedDisplayName":"PRO X2 SUPERSTRIKE Wireless Mouse","deviceType":"MOUSE","state":"ACTIVE","capabilities":{"hasBatteryStatus":true}}
        ]}}
        """;

    private const string BatteryJson = """
        {"msgId":"","verb":"GET","path":"/battery/dev00000002/state","origin":"backend","payload":
          {"@type":"type.googleapis.com/logi.protocol.wireless.Battery","deviceId":"dev00000002","percentage":56,"mileage":51.6,"charging":false,"criticalLevel":false}}
        """;

    private const string NoSuchPathJson = """
        {"msgId":"x","verb":"GET","path":"/battery/dev00000001/state","origin":"backend","result":{"code":"NO_SUCH_PATH","what":"message path '/battery/dev00000001/state' not found."}}
        """;

    [Fact]
    public void Parse_ReturnsDeviceList_WithAllDeviceFields()
    {
        var message = GHubProtocol.Parse(DeviceListJson);

        var list = Assert.IsType<DeviceListMessage>(message);
        Assert.Equal(3, list.Devices.Count);
        Assert.Equal(new GHubDevice("dev00000002", "PRO X2 SUPERSTRIKE Wireless Mouse", "MOUSE", "ACTIVE", true), list.Devices[2]);
        Assert.False(list.Devices[1].IsActive);
        Assert.False(list.Devices[0].HasBatteryStatus);
    }

    [Fact]
    public void Parse_ReadsUnitId_WhenPresent()
    {
        const string json = """
            {"path":"/devices/list","payload":{"deviceInfos":[{"id":"d1","displayName":"G502","deviceUnitId":"153646377"},{"id":"d2","displayName":"PRO X"}]}}
            """;

        var list = Assert.IsType<DeviceListMessage>(GHubProtocol.Parse(json));

        Assert.Equal("153646377", list.Devices[0].UnitId);
        Assert.Equal("unit:153646377", list.Devices[0].StableKey);
        Assert.Equal(string.Empty, list.Devices[1].UnitId);
        Assert.Equal("name:PRO X", list.Devices[1].StableKey);
    }

    [Fact]
    public void Parse_FallsBackToDisplayName_WhenExtendedNameMissing()
    {
        const string json = """
            {"verb":"GET","path":"/devices/list","payload":{"deviceInfos":[{"id":"d1","displayName":"G502","deviceType":"MOUSE","state":"ACTIVE","capabilities":{"hasBatteryStatus":true}}]}}
            """;

        var list = Assert.IsType<DeviceListMessage>(GHubProtocol.Parse(json));

        Assert.Equal("G502", list.Devices[0].Name);
    }

    [Fact]
    public void Parse_SkipsDeviceEntries_WithoutId()
    {
        const string json = """
            {"verb":"GET","path":"/devices/list","payload":{"deviceInfos":[{"displayName":"ghost"},{"id":"d1","displayName":"ok"}]}}
            """;

        var list = Assert.IsType<DeviceListMessage>(GHubProtocol.Parse(json));

        var device = Assert.Single(list.Devices);
        Assert.Equal("d1", device.Id);
        Assert.False(device.HasBatteryStatus);
    }

    [Fact]
    public void Parse_ReturnsBattery_FromStateResponse()
    {
        var battery = Assert.IsType<BatteryMessage>(GHubProtocol.Parse(BatteryJson));

        Assert.Equal("dev00000002", battery.DeviceId);
        Assert.Equal(56, battery.Battery.Percentage);
        Assert.False(battery.Battery.IsCharging);
        Assert.False(battery.Battery.IsCritical);
    }

    [Fact]
    public void Parse_ReturnsBattery_FromChangedEvent()
    {
        const string json = """
            {"verb":"BROADCAST","path":"/battery/state/changed","payload":{"deviceId":"dev00000001","percentage":61,"charging":true,"criticalLevel":false}}
            """;

        var battery = Assert.IsType<BatteryMessage>(GHubProtocol.Parse(json));

        Assert.Equal("dev00000001", battery.DeviceId);
        Assert.True(battery.Battery.IsCharging);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(140, 100)]
    public void Parse_ClampsBatteryPercentage(int reported, int expected)
    {
        var json = $$$"""{"path":"/battery/d1/state","payload":{"deviceId":"d1","percentage":{{{reported}}}}}""";

        var battery = Assert.IsType<BatteryMessage>(GHubProtocol.Parse(json));

        Assert.Equal(expected, battery.Battery.Percentage);
    }

    [Fact]
    public void Parse_ReturnsError_ForNoSuchPath()
    {
        var error = Assert.IsType<ErrorMessage>(GHubProtocol.Parse(NoSuchPathJson));

        Assert.Equal("/battery/dev00000001/state", error.Path);
        Assert.Equal("NO_SUCH_PATH", error.Code);
    }

    [Fact]
    public void Parse_ReturnsDeviceStateChanged_ForStateEvent()
    {
        const string json = """{"verb":"BROADCAST","path":"/devices/state/changed","payload":{"id":"dev00000001","state":"ACTIVE"}}""";

        Assert.IsType<DeviceStateChangedMessage>(GHubProtocol.Parse(json));
    }

    [Theory]
    [InlineData("""{"msgId":"","verb":"OPTIONS","path":"/","origin":"backend"}""")]
    [InlineData("""{"path":"/battery/d1/state","result":{"code":"SUCCESS"}}""")]
    [InlineData("""{"path":"/battery/d1/state","payload":{"deviceId":"d1"}}""")]
    [InlineData("""[1,2,3]""")]
    public void Parse_IgnoresUnrelatedOrIncompleteMessages(string json)
    {
        Assert.IsType<IgnoredMessage>(GHubProtocol.Parse(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"path\":")]
    public void Parse_Throws_ForMalformedJson(string json)
    {
        Assert.Throws<GHubProtocolException>(() => GHubProtocol.Parse(json));
    }

    [Fact]
    public void BuildRequest_SerializesVerbAndPath()
    {
        var json = GHubProtocol.BuildRequest(GHubVerb.Subscribe, "/battery/state/changed");

        using var doc = JsonDocument.Parse(json);
        Assert.Equal("SUBSCRIBE", doc.RootElement.GetProperty("verb").GetString());
        Assert.Equal("/battery/state/changed", doc.RootElement.GetProperty("path").GetString());
        Assert.Equal(string.Empty, doc.RootElement.GetProperty("msgId").GetString());
    }

    [Fact]
    public void BatteryStatePath_EmbedsDeviceId()
    {
        Assert.Equal("/battery/dev00000002/state", GHubProtocol.BatteryStatePath("dev00000002"));
    }
}
