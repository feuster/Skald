using Skald.IO;

namespace Skald.Sound;

// ── Shared bleep helper ───────────────────────────────────────────────────────
file static class BleepHelper
{
    public static Result Bleep(int number)
    {
        try
        {
#if WINDOWS
            if (OperatingSystem.IsWindows()) Console.Beep(number == 1 ? 440 : 880, 120);
#endif
            return Result.Ok();
        }
        catch { return Result.Ok(); }
    }
}

// ── Shared volume mapping ─────────────────────────────────────────────────────
public static class SoundVolume
{
    /// <summary>Z-Machine Standard §9 / sound_effect: volume 1 (quietest) .. 8 (loudest), 255 = loudest.
    /// Returns the linear amplitude (NAudio, afplay, HTML5 audio.volume), perceptually scaled like Windows Frotz.</summary>
    public static double Of(int volume) => Loudness(volume is >= 1 and <= 8 ? volume / 8.0 : 1.0);

    /// <summary>Game volume scaled by the user's setting (config sound.volume, 0-255).</summary>
    public static double Of(int volume, int master) => Of(volume) * Loudness(Math.Clamp(master, 0, 255) / 255.0);

    /// <summary>Perceived loudness 0..1 -> amplitude: -10 dB per halving (Weber-Fechner; Frotz GetDecibelVolume),
    /// i.e. amplitude = 10^(10*log2(x)/20) = x^(log2(10)/2). Half the setting sounds half as loud.</summary>
    private static double Loudness(double x) => x <= 0 ? 0 : Math.Pow(x, Math.Log2(10) / 2);
}

#if WINDOWS
/// <summary>Plays the source <c>times</c> times in a row (0 = forever, for sound_effect repeats 255).</summary>
internal sealed class LoopStream(NAudio.Wave.WaveStream source, int times) : NAudio.Wave.WaveStream
{
    private int _left = times;
    public override NAudio.Wave.WaveFormat WaveFormat => source.WaveFormat;
    public override long Length => source.Length;
    public override long Position { get => source.Position; set => source.Position = value; }
    public override int Read(byte[] buffer, int offset, int count)
    {
        var total = 0;
        while (total < count)
        {
            var n = source.Read(buffer, offset + total, count - total);
            if (n > 0) { total += n; continue; }
            if (_left == 1 || source.Length == 0) break;
            if (_left > 1) _left--;
            source.Position = 0;
        }
        return total;
    }
    protected override void Dispose(bool disposing) { if (disposing) source.Dispose(); base.Dispose(disposing); }
}
#endif

// ── Windows (NAudio) ─────────────────────────────────────────────────────────

/// <summary>Sound player for Windows using NAudio WaveOutEvent.</summary>
internal sealed class WindowsSoundPlayer : ISoundPlayer
{
    private readonly BlorbResourceMap _resources;
    private readonly object           _lock = new();
    private IDisposable?              _currentOut;
    private IDisposable?              _currentReader;
    private DateTime                  _playingUntil = DateTime.MinValue;

    public bool IsTlhMode { get; set; }
    private readonly int              _master;
    public WindowsSoundPlayer(BlorbResourceMap resources, int master) { _resources = resources; _master = master; }
    public bool IsAvailable => true;

    public Result Play(int number, int volume, int repeats)
    {
        if (number is 1 or 2) return BleepHelper.Bleep(number);
        var r = _resources.TryGetSound(number);
        if (!r.IsOk) return Result.Fail(r.Error);

        // TLH timing: wait for the previous sample's first cycle to finish
        if (IsTlhMode)
        {
            var wait = _playingUntil - DateTime.UtcNow;
            if (wait.TotalMilliseconds > 0 && wait.TotalSeconds < 10)
                System.Threading.Thread.Sleep(wait);
        }

        lock (_lock)
        {
            try
            {
                DisposeCurrentPlayback();
#if WINDOWS
                // The Blorb sound resource is the complete AIFF file ("FORM"<size>"AIFF"...). Played as WAV: NAudio's
                // AiffFileReader rejects Sherlock's AIFFs (no pad byte after the odd-sized SSND) and throws at the end of the data.
                var wav    = BlorbResourceMap.AiffToWav(r.Value!);
                if (wav is null) return Result.Fail("Sound: unsupported AIFF format");
                var reader = new LoopStream(new NAudio.Wave.WaveFileReader(new System.IO.MemoryStream(wav)), repeats == 255 ? 0 : Math.Max(1, repeats));
                var output = new NAudio.Wave.WaveOutEvent();
                output.Volume = (float)SoundVolume.Of(volume, _master);
                output.Init(reader);
                output.Play();
                _currentReader = reader;
                _currentOut    = output;
#endif
                if (IsTlhMode)
                {
                    var dur = BlorbResourceMap.GetAiffDurationSeconds(r.Value!);
                    _playingUntil = dur > 0
                        ? DateTime.UtcNow.AddSeconds(dur)
                        : DateTime.MinValue;
                }
                return Result.Ok();
            }
            catch (Exception ex) { return Result.Fail(ex.Message); }
        }
    }

    public Result Stop(int number)    { lock (_lock) { DisposeCurrentPlayback(); } return Result.Ok(); }
    public Result Prepare(int number) { _ = _resources.TryGetSound(number); return Result.Ok(); }

    private void DisposeCurrentPlayback()
    {
        _currentOut?.Dispose();
        _currentReader?.Dispose();
        _currentOut    = null;
        _currentReader = null;
        _playingUntil  = DateTime.MinValue;
    }

    public void Dispose() { lock (_lock) { DisposeCurrentPlayback(); } }
}

// ── Linux (aplay) ─────────────────────────────────────────────────────────────

/// <summary>Sound player for Linux using ALSA aplay.</summary>
internal sealed class LinuxSoundPlayer : ISoundPlayer
{
    private readonly BlorbResourceMap           _resources;
    private readonly object                     _lock = new();
    private System.Diagnostics.Process?        _current;
    private string?                            _lastTmpPath;
    private DateTime                            _playingUntil = DateTime.MinValue;

    public bool IsTlhMode { get; set; }
    public LinuxSoundPlayer(BlorbResourceMap resources) => _resources = resources;
    public bool IsAvailable => true;

    public Result Play(int number, int volume, int repeats)
    {
        if (number is 1 or 2) return BleepHelper.Bleep(number);
        var r = _resources.TryGetSound(number);
        if (!r.IsOk) return Result.Fail(r.Error);

        if (IsTlhMode)
        {
            var wait = _playingUntil - DateTime.UtcNow;
            if (wait.TotalMilliseconds > 0 && wait.TotalSeconds < 10)
                System.Threading.Thread.Sleep(wait);
        }

        lock (_lock)
        {
            try
            {
                StopCurrent();
                // The Blorb resource is the complete AIFF file; convert to WAV: aplay plays only
                // raw/WAV/VOC/AU, not AIFF. Use GetRandomFileName to avoid the orphaned 0-byte file
                // that Path.GetTempFileName() would create as a side effect.
                var aiff = r.Value!;
                var wav  = BlorbResourceMap.AiffToWav(aiff);
                if (wav is null) return Result.Fail("Sound: unsupported AIFF format for aplay");
                var tmp  = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    System.IO.Path.GetRandomFileName() + ".wav");
                System.IO.File.WriteAllBytes(tmp, wav);
                _lastTmpPath = tmp;
                _current = System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo("aplay", tmp)
                    { RedirectStandardOutput = true, UseShellExecute = false });

                if (IsTlhMode)
                {
                    var dur = BlorbResourceMap.GetAiffDurationSeconds(aiff);
                    _playingUntil = dur > 0
                        ? DateTime.UtcNow.AddSeconds(dur)
                        : DateTime.MinValue;
                }
                return Result.Ok();
            }
            catch (Exception ex) { return Result.Fail(ex.Message); }
        }
    }

    public Result Stop(int number)    { lock (_lock) { StopCurrent(); } return Result.Ok(); }
    public Result Prepare(int number) { _ = _resources.TryGetSound(number); return Result.Ok(); }

    private void StopCurrent()
    {
        try { _current?.Kill(); } catch { }
        _current?.Dispose();
        _current      = null;
        _playingUntil = DateTime.MinValue;
        if (_lastTmpPath is not null)
        {
            try { System.IO.File.Delete(_lastTmpPath); } catch { }
            _lastTmpPath = null;
        }
    }

    public void Dispose() { lock (_lock) { StopCurrent(); } }
}

// ── macOS (afplay) ────────────────────────────────────────────────────────────

/// <summary>Sound player for macOS using afplay.</summary>
internal sealed class MacSoundPlayer : ISoundPlayer
{
    private readonly BlorbResourceMap           _resources;
    private readonly object                     _lock = new();
    private System.Diagnostics.Process?        _current;
    private string?                            _lastTmpPath;
    private DateTime                            _playingUntil = DateTime.MinValue;

    public bool IsTlhMode { get; set; }
    private readonly int                        _master;
    public MacSoundPlayer(BlorbResourceMap resources, int master) { _resources = resources; _master = master; }
    public bool IsAvailable => true;

    public Result Play(int number, int volume, int repeats)
    {
        if (number is 1 or 2) return BleepHelper.Bleep(number);
        var r = _resources.TryGetSound(number);
        if (!r.IsOk) return Result.Fail(r.Error);

        if (IsTlhMode)
        {
            var wait = _playingUntil - DateTime.UtcNow;
            if (wait.TotalMilliseconds > 0 && wait.TotalSeconds < 10)
                System.Threading.Thread.Sleep(wait);
        }

        lock (_lock)
        {
            try
            {
                StopCurrent();
                var aiff = r.Value!;   // complete AIFF file ("FORM"<size>"AIFF"...)
                var tmp  = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    System.IO.Path.GetRandomFileName() + ".aiff");
                System.IO.File.WriteAllBytes(tmp, aiff);
                _lastTmpPath = tmp;
                var vol  = SoundVolume.Of(volume, _master).ToString("F2",
                    System.Globalization.CultureInfo.InvariantCulture);
                // afplay -r N repeats the file N times; 255 = indefinite in Z-Machine
                // spec, so cap at a large number rather than passing 255 directly.
                var repeatFlag = repeats > 1
                    ? $"-r {(repeats == 255 ? 99 : repeats)} "
                    : string.Empty;
                _current = System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(
                        "afplay", $"{repeatFlag}-v {vol} \"{tmp}\"")
                    { UseShellExecute = false });

                if (IsTlhMode)
                {
                    var dur = BlorbResourceMap.GetAiffDurationSeconds(aiff);
                    _playingUntil = dur > 0
                        ? DateTime.UtcNow.AddSeconds(dur)
                        : DateTime.MinValue;
                }
                return Result.Ok();
            }
            catch (Exception ex) { return Result.Fail(ex.Message); }
        }
    }

    public Result Stop(int number)    { lock (_lock) { StopCurrent(); } return Result.Ok(); }
    public Result Prepare(int number) { _ = _resources.TryGetSound(number); return Result.Ok(); }

    private void StopCurrent()
    {
        try { _current?.Kill(); } catch { }
        _current?.Dispose();
        _current      = null;
        _playingUntil = DateTime.MinValue;
        if (_lastTmpPath is not null)
        {
            try { System.IO.File.Delete(_lastTmpPath); } catch { }
            _lastTmpPath = null;
        }
    }

    public void Dispose() { lock (_lock) { StopCurrent(); } }
}
