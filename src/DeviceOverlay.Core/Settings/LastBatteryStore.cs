using System.Text.Json;
using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Core.Settings;

public sealed record LastBatteryLoadResult(IReadOnlyDictionary<string, LastKnownBattery> Batteries, string? Warning);

/// <summary>Persists each device's last battery reading so an offline device still shows it after a restart.</summary>
public sealed class LastBatteryStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public string FilePath { get; } = filePath;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DeviceOverlay",
        "last-battery.json");

    public LastBatteryLoadResult Load()
    {
        var empty = new Dictionary<string, LastKnownBattery>();
        if (!File.Exists(FilePath))
        {
            return new LastBatteryLoadResult(empty, null);
        }

        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, LastKnownBattery>>(File.ReadAllText(FilePath), JsonOptions) ?? empty;
            var valid = raw
                .Where(pair => pair.Key.Length > 0 && pair.Value is { Percentage: >= 0 and <= 100 })
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            return new LastBatteryLoadResult(valid, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new LastBatteryLoadResult(empty, $"Could not read last battery levels from '{FilePath}': {ex.Message}");
        }
    }

    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(IReadOnlyDictionary<string, LastKnownBattery> batteries)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(batteries, JsonOptions));
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
