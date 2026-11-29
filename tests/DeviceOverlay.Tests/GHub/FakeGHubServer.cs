using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace DeviceOverlay.Tests.GHub;

/// <summary>Minimal stand-in for lghub_agent's WebSocket endpoint. Answers GET paths from a response table.</summary>
internal sealed class FakeGHubServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;
    private readonly ConcurrentDictionary<string, string> _responses = new();
    private WebSocket? _current;

    public FakeGHubServer()
    {
        Port = FreePort();
        _listener.Prefixes.Add($"http://localhost:{Port}/");
        _listener.Start();
        _acceptLoop = AcceptLoopAsync();
    }

    public int Port { get; }

    public Uri Endpoint => new($"ws://localhost:{Port}");

    public ConcurrentQueue<string> Requests { get; } = new();

    public ConcurrentQueue<string?> Origins { get; } = new();

    public int ConnectionCount;

    public void Respond(string path, string json) => _responses[path] = json;

    public async Task BroadcastAsync(string json)
    {
        if (_current is { State: WebSocketState.Open } socket)
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);
        }
    }

    public async Task DropConnectionAsync()
    {
        if (_current is { State: WebSocketState.Open } socket)
        {
            // CloseOutputAsync only sends the close frame; ServeAsync's pending receive sees the client's reply.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "restart", timeout.Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _acceptLoop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _listener.Close();
        _stop.Dispose();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var context = await _listener.GetContextAsync();
            Origins.Enqueue(context.Request.Headers["Origin"]);
            var ws = await context.AcceptWebSocketAsync("json");
            Interlocked.Increment(ref ConnectionCount);
            _current = ws.WebSocket;
            _ = ServeAsync(ws.WebSocket);
        }
    }

    private async Task ServeAsync(WebSocket socket)
    {
        var buffer = new byte[8192];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(buffer, _stop.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                Requests.Enqueue(text);
                var path = JsonDocument.Parse(text).RootElement.GetProperty("path").GetString()!;
                if (_responses.TryGetValue(path, out var reply))
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(reply), WebSocketMessageType.Text, true, _stop.Token);
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // Client went away or test ended; nothing to serve.
        }
    }
}
