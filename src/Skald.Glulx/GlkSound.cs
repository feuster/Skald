namespace Skald.Glulx;

/// <summary>What the host should do on a sound channel: <see cref="Data"/> null = stop; otherwise play the resource
/// <see cref="Repeats"/> times (0 = loop forever) at <see cref="Volume"/> (1.0 = full; the Glk volume / 0x10000).</summary>
public sealed record GlkSoundCommand(uint Channel, uint Sound, byte[]? Data, int Repeats, double Volume);

sealed class GlkChannel(uint id, uint rock)
{
    public readonly uint Id = id, Rock = rock;
    public double Volume = 1;
    public uint Sound, Notify;
    public DateTime? NotifyAt;
    public bool Paused;
}

/// <summary>Glk sound channels: playing is the host's job (<see cref="OnSound"/>), the notification events come from the sound's length.</summary>
public sealed partial class GlkHost
{
    /// <summary>Sound resource by number (null = no such sound). Unset: no sound (gestalt says so).</summary>
    public Func<uint, byte[]?>? SoundSource { get; set; }

    /// <summary>Play or stop a sound on a channel. Unset: dropped.</summary>
    public Action<GlkSoundCommand>? OnSound { get; set; }

    /// <summary>Length of a sound in seconds, for the notification event after its last repetition; null = unknown (no event).</summary>
    public Func<byte[], double?>? SoundLength { get; set; }

    readonly Dictionary<uint, GlkChannel> channels = [];

    bool SoundOn => SoundSource is not null && OnSound is not null;

    GlkChannel? Chan(uint id) => channels.GetValueOrDefault(id);

    uint IterateChannel(uint after, uint rockRef) => Iterate(channels.Keys, after, rockRef, id => channels[id].Rock);

    uint NewChannel(uint rock, uint volume)
    {
        if (!SoundOn) return 0;
        var c = new GlkChannel(NewId(), rock) { Volume = volume / 65536.0 };
        channels[c.Id] = c;
        return c.Id;
    }

    void DestroyChannel(uint id)
    {
        if (Chan(id) is not { } c) return;
        StopChannel(c);
        channels.Remove(id);
    }

    void StopChannel(GlkChannel c)
    {
        if (c.Sound != 0) OnSound?.Invoke(new GlkSoundCommand(c.Id, c.Sound, null, 1, c.Volume));
        c.Sound = 0;
        c.NotifyAt = null;
    }

    uint PlaySound(GlkChannel? c, uint sound, uint repeats, uint notify)
    {
        if (c is null) return 0;
        StopChannel(c);                                                       // a new sound replaces the one playing
        if (repeats == 0) return 1;
        if (SoundSource!(sound) is not { } data) return 0;
        var count = repeats == 0xFFFFFFFF ? 0 : (int)Math.Min(repeats, int.MaxValue);
        c.Sound = sound; c.Notify = notify;
        if (notify != 0 && count > 0 && SoundLength?.Invoke(data) is { } secs) c.NotifyAt = DateTime.UtcNow.AddSeconds(secs * count);
        if (!c.Paused) OnSound!(new GlkSoundCommand(c.Id, sound, data, count, c.Volume));
        return 1;
    }

    void SetChannelVolume(GlkChannel? c, uint volume)
    {
        if (c is null) return;
        c.Volume = volume / 65536.0;                                          // shortcut: applies from the next sound on, one playing is not changed
    }
}
