namespace Skald.IO;

/// <summary>
/// Abstraction over sound playback. NullSoundPlayer is the default when no
/// sound resources are present — the Z-Machine runs silently without errors.
/// </summary>
public interface ISoundPlayer : IDisposable
{
    bool IsAvailable { get; }

    /// <summary>
    /// When true, applies Amiga-style inter-sound timing: a new sampled sound
    /// waits for the previous one to complete its first cycle before starting.
    /// Required for The Lurking Horror (releases 219/221) whose game script fires
    /// multiple sounds in rapid succession within a single game round.
    /// </summary>
    bool IsTlhMode { get; set; }

    /// <summary>
    /// Plays sound effect number.
    /// Numbers 1 and 2 are bleeps; 3+ are sampled effects from the Blorb bundle.
    /// Volume: 0–255 (255 = max). Repeats: 0–254 = count, 255 = forever.
    /// </summary>
    Result Play(int number, int volume, int repeats);

    /// <summary>Stops sound number (0 = stop all).</summary>
    Result Stop(int number);

    /// <summary>Pre-load hint. Silently ignored if caching is not supported.</summary>
    Result Prepare(int number);
}

/// <summary>
/// No-op implementation used when no sound bundle is present or sound is disabled.
/// All methods succeed silently — the game sees no difference.
/// </summary>
public sealed class NullSoundPlayer : ISoundPlayer
{
    public static readonly NullSoundPlayer Instance = new();

    public bool IsAvailable  => false;
    public bool IsTlhMode    { get; set; }

    public Result Play(int number, int volume, int repeats) => Result.Ok();
    public Result Stop(int number)                          => Result.Ok();
    public Result Prepare(int number)                       => Result.Ok();

    public void Dispose() { }
}
