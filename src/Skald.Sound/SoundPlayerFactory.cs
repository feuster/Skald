using Skald.IO;

namespace Skald.Sound;

/// <summary>
/// Creates the appropriate ISoundPlayer for the current OS.
/// Windows  → NAudio (WaveOutEvent, native AIFF support)
/// Linux    → aplay process wrapper (ALSA)
/// macOS    → afplay process wrapper
/// Other    → NullSoundPlayer
/// </summary>
public static class SoundPlayerFactory
{
    public static ISoundPlayer Create(BlorbResourceMap resources)
    {
        if (OperatingSystem.IsWindows()) return new WindowsSoundPlayer(resources);
        if (OperatingSystem.IsLinux())   return new LinuxSoundPlayer(resources);
        if (OperatingSystem.IsMacOS())   return new MacSoundPlayer(resources);
        return NullSoundPlayer.Instance;
    }
}
