using DeviceOverlay.Core.GHub;

namespace DeviceOverlay.Tests.GHub;

public sealed class GHubClientIntegrationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string ListJson = """
        {"verb":"GET","path":"/devices/list","payload":{"deviceInfos":[
          {"id":"dev2","extendedDisplayName":"PRO X2","deviceType":"MOUSE","state":"ACTIVE","capabilities":{"hasBatteryStatus":true}},
          {"id":"dev1","extendedDisplayName":"G522","deviceType":"HEADSET","state":"BLOCKED","capabilities":{"hasBatteryStatus":true}}]}}
        """;

    private const string MouseBatteryJson = """
        {"verb":"GET","path":"/battery/dev2/state","payload":{"deviceId":"dev2","percentage":56,"charging":false}}
        """;

    private static async Task<DeviceSnapshot> WaitForAsync(GHubDeviceSource source, Func<DeviceSnapshot, bool> condition)
    {
        var done = new TaskCompletionSource<DeviceSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(DeviceSnapshot s)
        {
            if (condition(s))
            {
                done.TrySetResult(s);
            }
        }

        source.SnapshotChanged += Handler;
        try
        {
            if (condition(source.Snapshot))
            {
                return source.Snapshot;
            }

            return await done.Task.WaitAsync(Timeout);
        }
        finally
        {
            source.SnapshotChanged -= Handler;
        }
    }

    private static GHubClientOptions FastOptions(FakeGHubServer server) => new()
    {
        Endpoint = server.Endpoint,
        ReconnectDelay = TimeSpan.FromMilliseconds(100),
        PollInterval = TimeSpan.FromMinutes(5),
    };

    [Fact]
    public async Task Run_SubscribesAndFetchesBatteries_ForActiveBatteryDevices()
    {
        await using var server = new FakeGHubServer();
        server.Respond("/devices/list", ListJson);
        server.Respond("/battery/dev2/state", MouseBatteryJson);
        await using var client = new GHubClient(FastOptions(server));
        var source = new GHubDeviceSource(client);
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        var snapshot = await WaitForAsync(source, s => s.Devices.Any(d => d.Battery is not null));
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.Equal(GHubConnectionStatus.Connected, snapshot.Status);
        Assert.Equal(56, snapshot.Devices.Single(d => d.Id == "dev2").Battery!.Percentage);
        Assert.False(snapshot.Devices.Single(d => d.Id == "dev1").IsOnline);
        Assert.Equal("file://", Assert.Single(server.Origins));
        var requests = server.Requests.ToArray();
        Assert.Contains(requests, r => r.Contains("\"SUBSCRIBE\"") && r.Contains("/battery/state/changed"));
        Assert.Contains(requests, r => r.Contains("\"SUBSCRIBE\"") && r.Contains("/devices/state/changed"));
        Assert.DoesNotContain(requests, r => r.Contains("/battery/dev1/state"));
    }

    [Fact]
    public async Task Run_AppliesBatteryBroadcasts()
    {
        await using var server = new FakeGHubServer();
        server.Respond("/devices/list", ListJson);
        server.Respond("/battery/dev2/state", MouseBatteryJson);
        await using var client = new GHubClient(FastOptions(server));
        var source = new GHubDeviceSource(client);
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        await WaitForAsync(source, s => s.Devices.Any(d => d.Battery?.Percentage == 56));
        await server.BroadcastAsync("""{"verb":"BROADCAST","path":"/battery/state/changed","payload":{"deviceId":"dev2","percentage":55,"charging":true}}""");
        var snapshot = await WaitForAsync(source, s => s.Devices.Any(d => d.Battery?.Percentage == 55));
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.True(snapshot.Devices.Single(d => d.Id == "dev2").Battery!.IsCharging);
    }

    [Fact]
    public async Task Run_ClearsDevicesAndReconnects_WhenServerDropsConnection()
    {
        await using var server = new FakeGHubServer();
        server.Respond("/devices/list", ListJson);
        server.Respond("/battery/dev2/state", MouseBatteryJson);
        await using var client = new GHubClient(FastOptions(server));
        var source = new GHubDeviceSource(client);
        var sawEmptyDisconnect = false;
        source.SnapshotChanged += s => sawEmptyDisconnect |= s.Status == GHubConnectionStatus.Disconnected && s.Devices.Count == 0;
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        await WaitForAsync(source, s => s.Devices.Any(d => d.Battery is not null));
        await server.DropConnectionAsync();
        await WaitForAsync(source, _ => Volatile.Read(ref server.ConnectionCount) >= 2);
        var snapshot = await WaitForAsync(source, s => s.Status == GHubConnectionStatus.Connected && s.Devices.Any(d => d.Battery is not null));
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.True(sawEmptyDisconnect);
        Assert.Equal(56, snapshot.Devices.Single(d => d.Id == "dev2").Battery!.Percentage);
    }

    [Fact]
    public async Task Run_KeepsWorking_WhenAnEventHandlerThrows()
    {
        await using var server = new FakeGHubServer();
        server.Respond("/devices/list", ListJson);
        server.Respond("/battery/dev2/state", MouseBatteryJson);
        await using var client = new GHubClient(FastOptions(server));
        client.MessageReceived += _ => throw new InvalidOperationException("buggy subscriber");
        client.Log += _ => throw new UnauthorizedAccessException("log file locked");
        var source = new GHubDeviceSource(client);
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        var snapshot = await WaitForAsync(source, s => s.Devices.Any(d => d.Battery is not null));
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.Equal(56, snapshot.Devices.Single(d => d.Id == "dev2").Battery!.Percentage);
    }

    [Fact]
    public async Task Run_ReportsConnectingOnlyOnce_WhileGHubIsMissing()
    {
        var options = new GHubClientOptions
        {
            Endpoint = new Uri("ws://localhost:1"),
            ReconnectDelay = TimeSpan.FromMilliseconds(20),
            ConnectTimeout = TimeSpan.FromSeconds(1),
        };
        await using var client = new GHubClient(options);
        var statuses = new List<GHubConnectionStatus>();
        var failures = 0;
        var thirdFailure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.StatusChanged += statuses.Add;
        client.Log += _ =>
        {
            if (Interlocked.Increment(ref failures) == 3)
            {
                thirdFailure.TrySetResult();
            }
        };
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        await thirdFailure.Task.WaitAsync(Timeout);
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.Equal(1, statuses.Count(s => s == GHubConnectionStatus.Connecting));
        Assert.Equal(GHubConnectionStatus.Connecting, statuses[0]);
    }

    [Fact]
    public async Task Dispose_StopsARunningClient()
    {
        await using var server = new FakeGHubServer();
        server.Respond("/devices/list", ListJson);
        var client = new GHubClient(FastOptions(server));
        var source = new GHubDeviceSource(client);

        var run = client.RunAsync(CancellationToken.None);
        await WaitForAsync(source, s => s.Status == GHubConnectionStatus.Connected);
        await client.DisposeAsync();

        Assert.True(run.IsCompleted);
        Assert.Equal(GHubConnectionStatus.Disconnected, source.Snapshot.Status);
        await client.RequestRefreshAsync(); // after dispose: harmless no-op
    }

    [Fact]
    public async Task Run_ReportsDisconnected_WhenNothingIsListening()
    {
        var options = new GHubClientOptions
        {
            Endpoint = new Uri("ws://localhost:1"),
            ReconnectDelay = TimeSpan.FromMilliseconds(50),
            ConnectTimeout = TimeSpan.FromSeconds(1),
        };
        await using var client = new GHubClient(options);
        var source = new GHubDeviceSource(client);
        var logs = new List<string>();
        client.Log += logs.Add;
        using var cts = new CancellationTokenSource();

        var run = client.RunAsync(cts.Token);
        var snapshot = await WaitForAsync(source, s => s.Status == GHubConnectionStatus.Disconnected);
        await cts.CancelAsync();
        await run.WaitAsync(Timeout);

        Assert.Empty(snapshot.Devices);
        Assert.NotEmpty(logs);
    }
}
