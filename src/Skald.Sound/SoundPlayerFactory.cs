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
    /// <param name="master">User volume 0-255 (config sound.volume); aplay on Linux cannot set a volume and ignores it.</param>
    public static ISoundPlayer Create(BlorbResourceMap resources, int master = 255)
    {
        if (OperatingSystem.IsWindows()) return new WindowsSoundPlayer(resources, master);
        if (OperatingSystem.IsLinux())   return new LinuxSoundPlayer(resources);
        if (OperatingSystem.IsMacOS())   return new MacSoundPlayer(resources, master);
        return NullSoundPlayer.Instance;
    }
}
