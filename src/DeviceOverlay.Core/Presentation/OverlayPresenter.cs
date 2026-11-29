using DeviceOverlay.Core.GHub;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.Presentation;

/// <summary>Everything one device row / ring needs, already formatted.</summary>
/// <param name="PercentText">Only the number ("56%" or "–") so every row's value column lines up.</param>
/// <param name="StatusText">Second line under the name: 연결됨 / 충전 중 / 연결 끊김 · 10분 전 / 확인 중.</param>
/// <param name="IsStale">Offline, showing the last known reading instead of a live one.</param>
public sealed record DeviceView(
    string Id,
    string Name,
    string ShortName,
    DeviceKind Kind,
    BatteryLevel Level,
    double Fraction,
    string PercentText,
    string StatusText,
    bool IsOnline,
    bool IsCharging,
    bool IsStale);

/// <summary>Header and empty-state text for the current snapshot. Messages are null when devices are shown.</summary>
public sealed record StatusView(bool IsConnected, string CountText, string? EmptyMessage, string? BarMessage);

/// <summary>Maps domain state to the Korean UI strings from the design.</summary>
public static class OverlayPresenter
{
    private const string NoValue = "–";
    private const string Offline = "연결 끊김";

    public static DeviceView PresentDevice(Device device, DateTimeOffset now)
    {
        var level = BatteryLevelClassifier.Classify(device);
        var live = device.IsOnline ? device.Battery : null;
        var stale = device.IsOnline ? null : device.LastKnown;
        int? percentage = live?.Percentage ?? stale?.Percentage;
        var charging = live?.IsCharging == true;

        var status = level switch
        {
            BatteryLevel.Offline when stale is not null => $"{Offline} · {Ago(now - stale.SeenAt)}",
            BatteryLevel.Offline => Offline,
            BatteryLevel.Unknown => "확인 중",
            BatteryLevel.Charging => "충전 중",
            _ => "연결됨",
        };

        return new DeviceView(
            device.Id,
            device.Name,
            DeviceNames.Short(device.Name),
            device.Kind,
            level,
            percentage is { } p ? p / 100.0 : 0,
            percentage is { } q ? $"{q}%" : NoValue,
            status,
            device.IsOnline,
            charging,
            stale is not null);
    }

    public static StatusView PresentStatus(DeviceSnapshot snapshot)
    {
        var online = snapshot.Devices.Count(d => d.IsOnline);
        var (empty, bar) = snapshot.Status switch
        {
            GHubConnectionStatus.Connecting => ("G Hub 연결 중…", "연결 중…"),
            GHubConnectionStatus.Disconnected => ("G Hub에 연결할 수 없어요. G Hub가 실행 중인지 확인해 주세요.", "G Hub 연결 안 됨"),
            _ when snapshot.Devices.Count == 0 => ("배터리를 표시할 기기가 없어요.", "기기 없음"),
            _ => ((string?)null, (string?)null),
        };

        return new StatusView(
            snapshot.Status == GHubConnectionStatus.Connected,
            $"연결된 기기 {online}개",
            empty,
            bar);
    }

    private static string Ago(TimeSpan elapsed) => elapsed switch
    {
        { TotalMinutes: < 1 } => "방금 전",
        { TotalHours: < 1 } => $"{(int)elapsed.TotalMinutes}분 전",
        { TotalDays: < 1 } => $"{(int)elapsed.TotalHours}시간 전",
        _ => $"{(int)elapsed.TotalDays}일 전",
    };
}
