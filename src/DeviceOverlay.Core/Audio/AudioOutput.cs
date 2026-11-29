namespace DeviceOverlay.Core.Audio;

public enum AudioOutputKind
{
    Speaker,
    Headphones,
}

/// <summary>An active Windows playback device.</summary>
/// <param name="Id">Windows endpoint id; stable across reboots and reconnects.</param>
/// <param name="Name">Full Windows name, e.g. "헤드폰(G522 LIGHTSPEED - Wireless Mode)".</param>
public sealed record AudioOutput(string Id, string Name, AudioOutputKind Kind)
{
    public string ShortName => AudioOutputNames.Short(Name);
}
