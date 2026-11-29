using DeviceOverlay.Core.Models;

namespace DeviceOverlay.Tests.Models;

public sealed class DeviceNamesTests
{
    [Theory]
    [InlineData("PRO X2 SUPERSTRIKE Wireless Mouse", "PRO X2")]
    [InlineData("G522 Gaming Headset", "G522")]
    [InlineData("G915 X LIGHTSPEED Wireless Gaming Keyboard", "G915 X")]
    [InlineData("G502 X PLUS", "G502 X")]
    [InlineData("G305", "G305")]
    [InlineData("Gaming Headset", "Gaming He…")]
    [InlineData("  ", "")]
    public void Short_DropsProductWordsAndKeepsModel(string name, string expected)
    {
        Assert.Equal(expected, DeviceNames.Short(name));
    }

    [Fact]
    public void Short_NeverExceedsMaxLength()
    {
        var result = DeviceNames.Short("SUPERLONGMODELNAMEWITHOUTSPACES");

        Assert.True(result.Length <= DeviceNames.MaxShortLength);
        Assert.EndsWith("…", result);
    }
}
