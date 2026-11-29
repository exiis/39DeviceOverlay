namespace DeviceOverlay.Core.Audio;

/// <summary>Reads Windows playback device names, which look like "endpoint (adapter)".</summary>
public static class AudioOutputNames
{
    /// <summary>Endpoint names Windows gives USB and onboard devices; the real device name is then in the parentheses.</summary>
    private static readonly HashSet<string> GenericEndpoints = new(StringComparer.OrdinalIgnoreCase)
    {
        "스피커", "헤드폰", "헤드셋", "이어폰", "Speakers", "Speaker", "Headphones", "Headset", "Earphones",
    };

    private static readonly string[] HeadphoneWords = ["헤드폰", "헤드셋", "이어폰", "Headphone", "Headset", "Earphone", "Earbud"];

    /// <summary>Windows EndpointFormFactor values that mean something worn on the head.</summary>
    private const int FormFactorHeadphones = 3;
    private const int FormFactorHeadset = 5;

    private const string VendorPrefix = "Logitech ";

    public static string Short(string name)
    {
        var trimmed = name.Trim();
        var open = trimmed.IndexOf('(');
        if (open <= 0 || !trimmed.EndsWith(')'))
        {
            return trimmed;
        }

        var endpoint = trimmed[..open].Trim();
        var adapter = trimmed[(open + 1)..^1].Trim();
        var device = GenericEndpoints.Contains(endpoint) ? adapter : endpoint;

        // "G522 LIGHTSPEED - Wireless Mode": the part after " - " is a mode, not the name.
        var dash = device.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0)
        {
            device = device[..dash];
        }

        return device.StartsWith(VendorPrefix, StringComparison.OrdinalIgnoreCase) ? device[VendorPrefix.Length..] : device;
    }

    /// <param name="formFactor">Windows EndpointFormFactor, if it could be read.</param>
    public static AudioOutputKind Kind(int? formFactor, string name)
    {
        if (formFactor is FormFactorHeadphones or FormFactorHeadset)
        {
            return AudioOutputKind.Headphones;
        }

        return HeadphoneWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))
            ? AudioOutputKind.Headphones
            : AudioOutputKind.Speaker;
    }
}
