using System.Text.Json;

namespace DeviceOverlay.Core.Settings;

public sealed record SettingsLoadResult(AppSettings Settings, string? Warning);

/// <summary>Reads and writes <see cref="AppSettings"/> as JSON. Writes go through a temp file so a crash never leaves half a file.</summary>
public sealed class SettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public string FilePath { get; } = filePath;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DeviceOverlay",
        "settings.json");

    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new SettingsLoadResult(AppSettings.Default, null);
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? AppSettings.Default;
            return new SettingsLoadResult(settings.Normalize(), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new SettingsLoadResult(
                AppSettings.Default,
                $"Could not read settings from '{FilePath}', using defaults: {ex.Message}");
        }
    }

    /// <exception cref="IOException">The settings file could not be written.</exception>
    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings.Normalize(), JsonOptions));
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
