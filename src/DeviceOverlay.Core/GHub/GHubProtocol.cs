using System.Text.Json;
using System.Text.Json.Nodes;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.GHub;

public enum GHubVerb
{
    Get,
    Subscribe,
}

public sealed class GHubProtocolException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// G Hub's local WebSocket API (unofficial, used by lghub_agent's own UI).
/// Requests are {msgId, verb, path}; responses and broadcasts echo the path and carry
/// either a payload or a result with an error code.
/// </summary>
public static class GHubProtocol
{
    public const string DeviceListPath = "/devices/list";
    public const string DeviceStateChangedPath = "/devices/state/changed";
    public const string BatteryStateChangedPath = "/battery/state/changed";

    private const string BatteryPathPrefix = "/battery/";
    private const string SuccessCode = "SUCCESS";

    public static string BatteryStatePath(string deviceId) => $"{BatteryPathPrefix}{deviceId}/state";

    public static string BuildRequest(GHubVerb verb, string path)
    {
        var request = new JsonObject
        {
            ["msgId"] = string.Empty,
            ["verb"] = verb switch
            {
                GHubVerb.Get => "GET",
                GHubVerb.Subscribe => "SUBSCRIBE",
                _ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unsupported verb."),
            },
            ["path"] = path,
        };
        return request.ToJsonString();
    }

    /// <exception cref="GHubProtocolException">The text is not valid JSON.</exception>
    public static GHubMessage Parse(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new GHubProtocolException("G Hub sent a message that is not valid JSON.", ex);
        }

        if (root is not JsonObject message)
        {
            return new IgnoredMessage(null);
        }

        var path = ReadString(message, "path");
        var payload = message["payload"] as JsonObject;

        if (payload is null)
        {
            return ParseResultOnly(message, path);
        }

        if (path == DeviceListPath)
        {
            return ParseDeviceList(payload);
        }

        if (path == DeviceStateChangedPath)
        {
            return new DeviceStateChangedMessage();
        }

        if (path?.StartsWith(BatteryPathPrefix, StringComparison.Ordinal) == true)
        {
            return ParseBattery(payload, path);
        }

        return new IgnoredMessage(path);
    }

    private static GHubMessage ParseResultOnly(JsonObject message, string? path)
    {
        var code = message["result"] is JsonObject result ? ReadString(result, "code") : null;
        if (path is null || code is null || code == SuccessCode)
        {
            return new IgnoredMessage(path);
        }

        return new ErrorMessage(path, code);
    }

    private static DeviceListMessage ParseDeviceList(JsonObject payload)
    {
        var infos = payload["deviceInfos"] as JsonArray ?? [];
        var devices = infos
            .OfType<JsonObject>()
            .Select(ParseDevice)
            .OfType<GHubDevice>()
            .ToList();
        return new DeviceListMessage(devices);
    }

    private static GHubDevice? ParseDevice(JsonObject info)
    {
        var id = ReadString(info, "id");
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var name = ReadString(info, "extendedDisplayName") is { Length: > 0 } extended
            ? extended
            : ReadString(info, "displayName") ?? id;
        var hasBattery = info["capabilities"] is JsonObject caps && ReadBool(caps, "hasBatteryStatus");

        return new GHubDevice(
            id,
            name,
            ReadString(info, "deviceType") ?? string.Empty,
            ReadString(info, "state") ?? string.Empty,
            hasBattery,
            ReadString(info, "deviceUnitId") ?? string.Empty);
    }

    private static GHubMessage ParseBattery(JsonObject payload, string path)
    {
        var deviceId = ReadString(payload, "deviceId");
        var percentage = ReadInt(payload, "percentage");
        if (string.IsNullOrEmpty(deviceId) || percentage is null)
        {
            return new IgnoredMessage(path);
        }

        var battery = new BatteryState(
            Math.Clamp(percentage.Value, 0, 100),
            ReadBool(payload, "charging"),
            ReadBool(payload, "criticalLevel"));
        return new BatteryMessage(deviceId, battery);
    }

    private static string? ReadString(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<string>(out var s) ? s : null;

    private static bool ReadBool(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<bool>(out var b) && b;

    private static int? ReadInt(JsonObject obj, string key)
    {
        if (obj[key] is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue<int>(out var i))
        {
            return i;
        }

        return value.TryGetValue<double>(out var d) && double.IsFinite(d) ? (int)Math.Round(d) : null;
    }
}
