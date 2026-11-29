using DeviceOverlay.Core.Audio;

namespace DeviceOverlay.Tests.Audio;

public sealed class AudioCycleTests
{
    private static readonly AudioOutput Headset = new("id-a", "헤드폰(G522 LIGHTSPEED - Wireless Mode)", AudioOutputKind.Headphones);
    private static readonly AudioOutput Wired = new("id-b", "스피커(Logitech PRO X Gaming Headset)", AudioOutputKind.Headphones);
    private static readonly AudioOutput Soundbar = new("id-c", "MSI G2712(NVIDIA High Definition Audio)", AudioOutputKind.Speaker);
    private static readonly AudioOutput[] All = [Headset, Wired, Soundbar];
    private static readonly HashSet<string> NoneExcluded = [];

    [Theory]
    [InlineData("id-a", "id-b")]
    [InlineData("id-b", "id-c")]
    [InlineData("id-c", "id-a")]
    public void Next_GoesToFollowingOutput_AndWrapsAround(string current, string expected)
    {
        Assert.Equal(expected, AudioCycle.Next(All, NoneExcluded, current)?.Id);
    }

    [Fact]
    public void Next_SkipsExcludedOutputs()
    {
        var next = AudioCycle.Next(All, new HashSet<string> { "id-b" }, "id-a");

        Assert.Equal("id-c", next?.Id);
    }

    [Fact]
    public void Next_StartsAtFirstIncluded_WhenCurrentIsExcluded()
    {
        var next = AudioCycle.Next(All, new HashSet<string> { "id-a" }, "id-a");

        Assert.Equal("id-b", next?.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public void Next_StartsAtFirstIncluded_WhenCurrentIsUnknown(string? current)
    {
        Assert.Equal("id-a", AudioCycle.Next(All, NoneExcluded, current)?.Id);
    }

    [Fact]
    public void Next_ReturnsNull_WhenEverythingIsExcluded()
    {
        Assert.Null(AudioCycle.Next(All, new HashSet<string> { "id-a", "id-b", "id-c" }, "id-a"));
    }

    [Fact]
    public void Next_ReturnsNull_WhenOnlyTheCurrentOutputIsIncluded()
    {
        Assert.Null(AudioCycle.Next(All, new HashSet<string> { "id-b", "id-c" }, "id-a"));
    }

    [Fact]
    public void Next_ReturnsNull_WhenThereAreNoOutputs()
    {
        Assert.Null(AudioCycle.Next([], NoneExcluded, null));
    }
}
