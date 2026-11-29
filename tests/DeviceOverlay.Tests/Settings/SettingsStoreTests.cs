using DeviceOverlay.Core.Settings;

namespace DeviceOverlay.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeviceOverlayTests", Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenFileMissing()
    {
        var result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(AppSettings.Default, result.Settings);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        var store = new SettingsStore(SettingsPath);
        var saved = new AppSettings(Left: 120.5, Top: 40, BarOpacity: 0.55, IsPanelExpanded: true, IsLocked: true, SoundVolume: 0.3, OverlayScale: 1.25, IsAnimationEnabled: false, Theme: AppTheme.Teto);

        store.Save(saved);

        Assert.Equal(saved, store.Load().Settings);
    }

    [Fact]
    public void Save_CreatesMissingDirectory_AndLeavesNoTempFile()
    {
        new SettingsStore(SettingsPath).Save(AppSettings.Default);

        Assert.True(File.Exists(SettingsPath));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Load_ReturnsDefaultsWithWarning_WhenFileCorrupt()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");

        var result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(AppSettings.Default, result.Settings);
        Assert.NotNull(result.Warning);
    }

    [Theory]
    [InlineData(0.05, AppSettings.MinBarOpacity)]
    [InlineData(3.0, AppSettings.MaxBarOpacity)]
    [InlineData(double.NaN, AppSettings.DefaultBarOpacity)]
    [InlineData(0.6, 0.6)]
    public void Normalize_ClampsBarOpacity(double input, double expected)
    {
        var normalized = (AppSettings.Default with { BarOpacity = input }).Normalize();

        Assert.Equal(expected, normalized.BarOpacity, precision: 6);
    }

    [Theory]
    [InlineData(-0.5, 0.0)]
    [InlineData(1.7, 1.0)]
    [InlineData(double.NaN, AppSettings.DefaultSoundVolume)]
    [InlineData(0.0, 0.0)]
    public void Normalize_ClampsSoundVolume(double input, double expected)
    {
        var normalized = (AppSettings.Default with { SoundVolume = input }).Normalize();

        Assert.Equal(expected, normalized.SoundVolume, precision: 6);
    }

    [Theory]
    [InlineData(0.1, AppSettings.MinOverlayScale)]
    [InlineData(9.0, AppSettings.MaxOverlayScale)]
    [InlineData(double.NegativeInfinity, AppSettings.DefaultOverlayScale)]
    [InlineData(1.2, 1.2)]
    public void Normalize_ClampsOverlayScale(double input, double expected)
    {
        var normalized = (AppSettings.Default with { OverlayScale = input }).Normalize();

        Assert.Equal(expected, normalized.OverlayScale, precision: 6);
    }

    [Fact]
    public void Default_UsesFullSizeAudibleClickAndAnimation()
    {
        Assert.Equal(1.0, AppSettings.Default.OverlayScale);
        Assert.InRange(AppSettings.Default.SoundVolume, 0.01, 1.0);
        Assert.True(AppSettings.Default.IsAnimationEnabled);
    }

    [Fact]
    public void Save_WritesThemeAsReadableName()
    {
        new SettingsStore(SettingsPath).Save(AppSettings.Default with { Theme = AppTheme.Teto });

        Assert.Contains("\"theme\": \"Teto\"", File.ReadAllText(SettingsPath));
    }

    [Theory]
    [InlineData("""{"theme": "teto"}""", AppTheme.Teto)]
    [InlineData("""{"theme": "Miku"}""", AppTheme.Miku)]
    [InlineData("""{"barOpacity": 0.5}""", AppTheme.Miku)]
    public void Load_ReadsTheme_CaseInsensitive_DefaultingToMiku(string json, AppTheme expected)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, json);

        Assert.Equal(expected, new SettingsStore(SettingsPath).Load().Settings.Theme);
    }

    [Fact]
    public void Normalize_FallsBackToMiku_ForUndefinedTheme()
    {
        var normalized = (AppSettings.Default with { Theme = (AppTheme)42 }).Normalize();

        Assert.Equal(AppTheme.Miku, normalized.Theme);
    }

    [Fact]
    public void Load_KeepsAnimationOn_ForFilesFromBeforeTheSettingExisted()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{"barOpacity": 0.5}""");

        Assert.True(new SettingsStore(SettingsPath).Load().Settings.IsAnimationEnabled);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Normalize_DropsNonFinitePosition(double bad)
    {
        var normalized = (AppSettings.Default with { Left = bad, Top = 10 }).Normalize();

        Assert.Null(normalized.Left);
        Assert.Null(normalized.Top);
    }

    [Fact]
    public void Load_UsesDefaults_ForFieldsMissingFromFile()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{"isPanelExpanded": true}""");

        var settings = new SettingsStore(SettingsPath).Load().Settings;

        Assert.Equal(AppSettings.Default with { IsPanelExpanded = true }, settings);
    }

    [Fact]
    public void Load_NormalizesOutOfRangeValuesFromDisk()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{"barOpacity": 9, "isLocked": true}""");

        var settings = new SettingsStore(SettingsPath).Load().Settings;

        Assert.Equal(AppSettings.MaxBarOpacity, settings.BarOpacity);
        Assert.True(settings.IsLocked);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAudioSwitcherSettings()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(AppSettings.Default with { IsAudioSwitcherVisible = false, ExcludedAudioOutputs = ["id-b", "id-c"] });

        var loaded = store.Load().Settings;

        Assert.False(loaded.IsAudioSwitcherVisible);
        Assert.Equal(["id-b", "id-c"], loaded.ExcludedAudioOutputs);
    }

    [Fact]
    public void Default_ShowsAudioSwitcher_AndExcludesNothing()
    {
        Assert.True(AppSettings.Default.IsAudioSwitcherVisible);
        Assert.Null(AppSettings.Default.ExcludedAudioOutputs);
    }

    [Fact]
    public void Normalize_DropsBlankAndDuplicateExcludedOutputs()
    {
        var normalized = (AppSettings.Default with { ExcludedAudioOutputs = ["id-a", " ", "id-a", "id-b"] }).Normalize();

        Assert.Equal(["id-a", "id-b"], normalized.ExcludedAudioOutputs);
    }

    [Fact]
    public void Normalize_TurnsEmptyExcludedListIntoNull()
    {
        var normalized = (AppSettings.Default with { ExcludedAudioOutputs = [] }).Normalize();

        Assert.Null(normalized.ExcludedAudioOutputs);
    }
}
