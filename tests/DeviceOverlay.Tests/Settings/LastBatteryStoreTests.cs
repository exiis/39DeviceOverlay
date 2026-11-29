using DeviceOverlay.Core.Models;
using DeviceOverlay.Core.Settings;

namespace DeviceOverlay.Tests.Settings;

public sealed class LastBatteryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeviceOverlayTests", Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "last-battery.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Load_ReturnsEmpty_WhenFileMissing()
    {
        var result = new LastBatteryStore(FilePath).Load();

        Assert.Empty(result.Batteries);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = new LastBatteryStore(FilePath);
        var data = new Dictionary<string, LastKnownBattery>
        {
            ["unit:1"] = new(56, new DateTimeOffset(2026, 11, 29, 14, 0, 0, TimeSpan.FromHours(9))),
            ["name:G522"] = new(60, new DateTimeOffset(2026, 11, 28, 1, 2, 3, TimeSpan.Zero)),
        };

        store.Save(data);

        Assert.Equal(data, store.Load().Batteries);
    }

    [Fact]
    public void Load_ReturnsEmptyWithWarning_WhenCorrupt()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "[oops");

        var result = new LastBatteryStore(FilePath).Load();

        Assert.Empty(result.Batteries);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void Load_DropsInvalidEntries()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
            {"unit:ok":{"percentage":50,"seenAt":"2026-11-29T00:00:00+00:00"},
             "unit:bad":{"percentage":250,"seenAt":"2026-11-29T00:00:00+00:00"},
             "":{"percentage":10,"seenAt":"2026-11-29T00:00:00+00:00"}}
            """);

        var batteries = new LastBatteryStore(FilePath).Load().Batteries;

        Assert.Equal(["unit:ok"], batteries.Keys);
    }
}
