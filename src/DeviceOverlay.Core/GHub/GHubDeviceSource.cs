using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.GHub;

public sealed record DeviceSnapshot(GHubConnectionStatus Status, IReadOnlyList<Device> Devices)
{
    public static readonly DeviceSnapshot Initial = new(GHubConnectionStatus.Connecting, []);
}

/// <summary>
/// Folds G Hub messages into <see cref="DeviceSnapshot"/>s and raises <see cref="SnapshotChanged"/>
/// only when something visible changed. Events fire on the client's thread.
/// </summary>
public sealed class GHubDeviceSource
{
    private readonly object _gate = new();
    private DeviceTracker _tracker;
    private DeviceSnapshot _snapshot = DeviceSnapshot.Initial;

    /// <param name="clock">Time source for last-seen stamps; defaults to the system clock.</param>
    /// <param name="lastKnown">Readings saved by a previous run (see <see cref="LastKnown"/>).</param>
    public GHubDeviceSource(
        GHubClient client,
        TimeProvider? clock = null,
        IReadOnlyDictionary<string, LastKnownBattery>? lastKnown = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        _tracker = DeviceTracker.Create(clock ?? TimeProvider.System, lastKnown);
        client.MessageReceived += OnMessage;
        client.StatusChanged += OnStatus;
    }

    public event Action<DeviceSnapshot>? SnapshotChanged;

    /// <summary>Last reading per physical device; save this on exit and pass it back in next run.</summary>
    public IReadOnlyDictionary<string, LastKnownBattery> LastKnown
    {
        get
        {
            lock (_gate)
            {
                return _tracker.LastKnown;
            }
        }
    }

    public DeviceSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    private void OnMessage(GHubMessage message)
    {
        lock (_gate)
        {
            _tracker = _tracker.Apply(message);
        }

        Publish(status: null);
    }

    private void OnStatus(GHubConnectionStatus status)
    {
        if (status == GHubConnectionStatus.Disconnected)
        {
            lock (_gate)
            {
                _tracker = _tracker.Reset();
            }
        }

        Publish(status);
    }

    private void Publish(GHubConnectionStatus? status)
    {
        DeviceSnapshot next;
        lock (_gate)
        {
            next = new DeviceSnapshot(status ?? _snapshot.Status, _tracker.Devices);
            if (next.Status == _snapshot.Status && next.Devices.SequenceEqual(_snapshot.Devices))
            {
                return;
            }

            _snapshot = next;
        }

        SnapshotChanged?.Invoke(next);
    }
}
