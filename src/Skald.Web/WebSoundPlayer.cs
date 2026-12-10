using Skald.IO;
using Skald.Sound;

namespace Skald.Web;

/// <summary>
/// Plays Blorb sounds in the player's browser instead of on the server: each sound goes once as a WAV data URL
/// (<see cref="BlorbResourceMap.AiffToWav"/>), afterwards only play/stop commands (<see cref="SoundMessage"/>).
/// </summary>
internal sealed class WebSoundPlayer(BlorbResourceMap resources, WebSocketIO io, int master = 255) : ISoundPlayer
{
    private readonly HashSet<int> _sent = [];
    private DateTime _playingUntil = DateTime.MinValue;

    public bool IsTlhMode { get; set; }
    public bool IsAvailable => true;

    public Result Play(int number, int volume, int repeats)
    {
        string? src = null;
        double seconds = 0;
        if (number is not (1 or 2))   // 1/2 = beeps, made by the client
        {
            var r = resources.TryGetSound(number);
            if (!r.IsOk) return Result.Fail(r.Error);
            seconds = BlorbResourceMap.GetAiffDurationSeconds(r.Value!);
            if (!_sent.Contains(number))
            {
                var wav = BlorbResourceMap.AiffToWav(r.Value!);
                if (wav is null) return Result.Fail("Sound: unsupported AIFF format");
                src = "data:audio/wav;base64," + Convert.ToBase64String(wav);
            }
        }
        // TLH timing (as the native players): wait for the previous sample's first cycle to finish
        if (IsTlhMode)
        {
            var wait = _playingUntil - DateTime.UtcNow;
            if (wait.TotalMilliseconds > 0 && wait.TotalSeconds < 10) Thread.Sleep(wait);
            _playingUntil = seconds > 0 ? DateTime.UtcNow.AddSeconds(seconds) : DateTime.MinValue;
        }
        try { io.SendSound(new SoundMessage(number, src, SoundVolume.Of(volume, master), repeats, false)); }
        catch (Exception ex) { return Result.Fail(ex.Message); }
        if (src is not null) _sent.Add(number);
        return Result.Ok();
    }

    public Result Stop(int number)
    {
        _playingUntil = DateTime.MinValue;
        try { io.SendSound(new SoundMessage(number, null, 0, 0, true)); } catch { }
        return Result.Ok();
    }

    public Result Prepare(int number) => Result.Ok();
    public void Dispose() { }
}
