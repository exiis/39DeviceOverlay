namespace DeviceOverlay.Core.Models;

/// <summary>Turns G Hub product names into the short label shown under a battery ring.</summary>
public static class DeviceNames
{
    public const int MaxShortLength = 10;
    private const int MaxWords = 2;

    private static readonly HashSet<string> ProductWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Gaming", "Wireless", "Mouse", "Headset", "Keyboard", "LIGHTSPEED", "Lightsync", "Bluetooth",
    };

    public static string Short(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return string.Empty;
        }

        var model = words.TakeWhile(w => !ProductWords.Contains(w)).ToArray();
        var picked = model.Length > 0 ? model : words;
        var label = string.Join(' ', picked.Take(MaxWords));

        return label.Length <= MaxShortLength ? label : label[..(MaxShortLength - 1)] + "…";
    }
}
