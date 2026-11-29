namespace DeviceOverlay.Core.Audio;

/// <summary>Picks the playback device the switch button moves to: A → B → C → A, skipping excluded ones.</summary>
public static class AudioCycle
{
    /// <returns>The output to switch to, or null when there is nowhere else to go.</returns>
    public static AudioOutput? Next(IReadOnlyList<AudioOutput> outputs, IReadOnlySet<string> excluded, string? currentId)
    {
        var included = outputs.Where(o => !excluded.Contains(o.Id)).ToList();
        var index = included.FindIndex(o => o.Id == currentId);

        if (index < 0)
        {
            return included.FirstOrDefault();
        }

        return included.Count > 1 ? included[(index + 1) % included.Count] : null;
    }
}
