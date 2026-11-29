using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;

namespace DeviceOverlay.Core.GHub;

public enum GHubConnectionStatus
{
    Connecting,
    Connected,
    Disconnected,
}

public sealed record GHubClientOptions
{
    public static readonly Uri DefaultEndpoint = new("ws://localhost:9010");

    public Uri Endpoint { get; init; } = DefaultEndpoint;

    /// <summary>Fallback refresh in case G Hub stops broadcasting changes.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan ReconnectDelay { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Largest message accepted; anything bigger drops the connection (G Hub's device list is ~100 KB).</summary>
    public int MaxMessageBytes { get; init; } = 4 * 1024 * 1024;
}

/// <summary>
/// Keeps a WebSocket session to G Hub alive: connects, subscribes to device and battery changes,
/// asks for each battery after every device list, polls as a fallback, and reconnects when G Hub goes away.
/// Event handlers run on thread-pool threads; an exception in a handler is logged and never stops the client.
/// </summary>
public sealed class GHubClient(GHubClientOptions? options = null) : IAsyncDisposable
{
    private const string SubProtocol = "json";
    private const string Origin = "file://";
    private const int ReceiveBufferSize = 64 * 1024;
    private static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(2);

    private readonly GHubClientOptions _options = options ?? new GHubClientOptions();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _disposed = new();
    private ClientWebSocket? _socket;
    private Task? _run;

    public event Action<GHubMessage>? MessageReceived;

    public event Action<GHubConnectionStatus>? StatusChanged;

    /// <summary>Diagnostic messages (connection failures, malformed frames). Never contains user data beyond device ids.</summary>
    public event Action<string>? Log;

    /// <summary>Runs sessions back to back until cancelled or disposed. Never throws except for misuse.</summary>
    public Task RunAsync(CancellationToken cancellationToken)
    {
        if (_run is not null)
        {
            throw new InvalidOperationException("RunAsync was already started.");
        }

        _run = RunLoopAsync(cancellationToken);
        return _run;
    }

    /// <summary>Asks G Hub for the device list again; batteries follow automatically. No-op while disconnected.</summary>
    public Task RequestRefreshAsync(CancellationToken cancellationToken = default) =>
        SendAsync(GHubVerb.Get, GHubProtocol.DeviceListPath, cancellationToken);

    /// <summary>Stops the run loop and waits briefly for it to finish.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        await _disposed.CancelAsync().ConfigureAwait(false);
        if (_run is not null)
        {
            await _run.WaitAsync(DisposeWait).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // _sendLock holds no unmanaged resources; leaving it undisposed avoids racing a late SendAsync.
        _disposed.Dispose();
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);
        var token = linked.Token;
        var everConnected = false;

        // Report "connecting" only on the first attempt so a missing G Hub doesn't flicker every retry.
        RaiseStatus(GHubConnectionStatus.Connecting);
        while (!token.IsCancellationRequested)
        {
            try
            {
                await RunSessionAsync(() => everConnected = true, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                RaiseLog($"G Hub connection {(everConnected ? "lost" : "failed")}: {ex.GetType().Name}: {ex.Message}");
            }

            RaiseStatus(GHubConnectionStatus.Disconnected);
            try
            {
                await Task.Delay(_options.ReconnectDelay, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        RaiseStatus(GHubConnectionStatus.Disconnected);
    }

    private async Task RunSessionAsync(Action onConnected, CancellationToken cancellationToken)
    {
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(SubProtocol);
        socket.Options.SetRequestHeader("Origin", Origin);

        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            connectTimeout.CancelAfter(_options.ConnectTimeout);
            await socket.ConnectAsync(_options.Endpoint, connectTimeout.Token).ConfigureAwait(false);
        }

        Volatile.Write(ref _socket, socket);
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            onConnected();
            RaiseStatus(GHubConnectionStatus.Connected);
            await SendAsync(GHubVerb.Subscribe, GHubProtocol.DeviceStateChangedPath, session.Token).ConfigureAwait(false);
            await SendAsync(GHubVerb.Subscribe, GHubProtocol.BatteryStateChangedPath, session.Token).ConfigureAwait(false);
            await RequestRefreshAsync(session.Token).ConfigureAwait(false);

            var poll = PollAsync(session.Token);
            try
            {
                await ReceiveLoopAsync(socket, session.Token).ConfigureAwait(false);
            }
            finally
            {
                await session.CancelAsync().ConfigureAwait(false);
                await poll.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
        finally
        {
            // Take the send lock so no SendAsync is mid-flight on the socket we're about to dispose.
            await _sendLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                Interlocked.CompareExchange(ref _socket, null, socket);
            }
            finally
            {
                _sendLock.Release();
            }
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.PollInterval);
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            await RequestRefreshAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[ReceiveBufferSize];
        using var frame = new MemoryStream();

        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                RaiseLog($"G Hub closed the connection: {result.CloseStatus} {result.CloseStatusDescription}");
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "ack", cancellationToken).ConfigureAwait(false);
                return;
            }

            frame.Write(buffer, 0, result.Count);
            if (frame.Length > _options.MaxMessageBytes)
            {
                throw new InvalidDataException($"G Hub message exceeded {_options.MaxMessageBytes} bytes.");
            }

            if (!result.EndOfMessage)
            {
                continue;
            }

            if (result.MessageType == WebSocketMessageType.Text)
            {
                var text = Encoding.UTF8.GetString(frame.GetBuffer(), 0, (int)frame.Length);
                await HandleTextAsync(text, cancellationToken).ConfigureAwait(false);
            }

            frame.SetLength(0);
        }
    }

    private async Task HandleTextAsync(string text, CancellationToken cancellationToken)
    {
        GHubMessage message;
        try
        {
            message = GHubProtocol.Parse(text);
        }
        catch (GHubProtocolException ex)
        {
            RaiseLog(ex.Message);
            return;
        }

        RaiseMessage(message);

        switch (message)
        {
            case DeviceListMessage list:
                foreach (var device in list.Devices.Where(d => d.HasBatteryStatus && d.IsActive))
                {
                    await SendAsync(GHubVerb.Get, GHubProtocol.BatteryStatePath(device.Id), cancellationToken).ConfigureAwait(false);
                }

                break;
            case DeviceStateChangedMessage:
                await RequestRefreshAsync(cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>Best effort: a request that can't be sent is logged and dropped; the receive loop notices a dead socket.</summary>
    private async Task SendAsync(GHubVerb verb, string path, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(GHubProtocol.BuildRequest(verb, path));
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var socket = Volatile.Read(ref _socket);
            if (socket is null || socket.State != WebSocketState.Open)
            {
                return;
            }

            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            RaiseLog($"Could not send {verb} {path}: {ex.Message}");
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private void RaiseStatus(GHubConnectionStatus status) =>
        InvokeEach(StatusChanged, handler => handler(status), nameof(StatusChanged));

    private void RaiseMessage(GHubMessage message) =>
        InvokeEach(MessageReceived, handler => handler(message), nameof(MessageReceived));

    private void RaiseLog(string text)
    {
        foreach (var handler in Log?.GetInvocationList().Cast<Action<string>>() ?? [])
        {
            try
            {
                handler(text);
            }
            catch (Exception ex)
            {
                // The log sink itself failed; Trace is the last place left to report it.
                Trace.TraceError($"GHubClient log handler failed: {ex}. Original message: {text}");
            }
        }
    }

    /// <summary>Calls every subscriber separately so one throwing handler can't starve the others.</summary>
    private void InvokeEach<T>(T? multicast, Action<T> invoke, string eventName)
        where T : Delegate
    {
        foreach (var handler in multicast?.GetInvocationList().Cast<T>() ?? [])
        {
            try
            {
                invoke(handler);
            }
            catch (Exception ex)
            {
                RaiseLog($"{eventName} handler threw {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
