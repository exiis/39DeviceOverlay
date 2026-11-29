using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;

// Connects to the local G Hub and prints every device snapshot. Usage: DeviceOverlay.Probe [seconds=10]
var seconds = args.Length > 0 && int.TryParse(args[0], out var s) && s > 0 ? s : 10;

await using var client = new GHubClient();
var source = new GHubDeviceSource(client);
client.Log += message => Console.Error.WriteLine($"[log] {message}");
source.SnapshotChanged += snapshot =>
{
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {snapshot.Status}, {snapshot.Devices.Count} device(s)");
    foreach (var device in snapshot.Devices)
    {
        var battery = device.Battery is { } b ? $"{b.Percentage}%{(b.IsCharging ? " charging" : string.Empty)}" : "-";
        Console.WriteLine($"    {device.Kind,-8} {device.Name,-40} online={device.IsOnline,-5} battery={battery,-14} level={BatteryLevelClassifier.Classify(device)}");
    }
};

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
await client.RunAsync(cts.Token);
