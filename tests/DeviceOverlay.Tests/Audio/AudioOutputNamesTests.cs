using DeviceOverlay.Core.Audio;

namespace DeviceOverlay.Tests.Audio;

public sealed class AudioOutputNamesTests
{
    [Theory]
    // Generic endpoint name: the device is in the parentheses.
    [InlineData("헤드폰(G522 LIGHTSPEED - Wireless Mode)", "G522 LIGHTSPEED")]
    [InlineData("스피커(Logitech PRO X Gaming Headset)", "PRO X Gaming Headset")]
    [InlineData("Speakers (Realtek(R) Audio)", "Realtek(R) Audio")]
    [InlineData("Headphones (WH-1000XM4 Stereo)", "WH-1000XM4 Stereo")]
    // Named endpoint (HDMI monitor, soundbar): the parentheses hold only the driver.
    [InlineData("MSI G2712(NVIDIA High Definition Audio)", "MSI G2712")]
    [InlineData("LG TV SSCR2 (NVIDIA High Definition Audio)", "LG TV SSCR2")]
    // No parentheses at all.
    [InlineData("Soundbar", "Soundbar")]
    [InlineData("  ", "")]
    public void Short_PicksTheDevicePartOfTheWindowsName(string name, string expected)
    {
        Assert.Equal(expected, AudioOutputNames.Short(name));
    }

    [Theory]
    [InlineData(3, "아무 이름", AudioOutputKind.Headphones)]
    [InlineData(5, "아무 이름", AudioOutputKind.Headphones)]
    [InlineData(1, "MSI G2712(NVIDIA High Definition Audio)", AudioOutputKind.Speaker)]
    [InlineData(9, "MSI G2712(NVIDIA High Definition Audio)", AudioOutputKind.Speaker)]
    // Some USB headsets report themselves as "speakers"; fall back to the name.
    [InlineData(1, "스피커(Logitech PRO X Gaming Headset)", AudioOutputKind.Headphones)]
    [InlineData(null, "헤드폰(Something)", AudioOutputKind.Headphones)]
    [InlineData(null, "Speakers (Realtek(R) Audio)", AudioOutputKind.Speaker)]
    public void Kind_UsesFormFactorThenName(int? formFactor, string name, AudioOutputKind expected)
    {
        Assert.Equal(expected, AudioOutputNames.Kind(formFactor, name));
    }
}
