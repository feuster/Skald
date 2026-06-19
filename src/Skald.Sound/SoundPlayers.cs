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
            Console.Beep(number == 1 ? 440 : 880, 120);
#endif
            return Result.Ok();
        }
        catch { return Result.Ok(); }
    }
}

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
    public WindowsSoundPlayer(BlorbResourceMap resources) => _resources = resources;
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
                var raw    = r.Value!;
                // Strip the 8-byte Blorb IFF chunk header (chunk-id + size) to get
                // raw AIFF data starting with "FORM".
                var aiff   = raw.Length > 8 ? raw[8..] : raw;
                var stream = new System.IO.MemoryStream(aiff);
                var reader = new NAudio.Wave.AiffFileReader(stream);
                var output = new NAudio.Wave.WaveOutEvent();
                output.Volume = Math.Clamp(volume / 255f, 0f, 1f);
                output.Init(reader);
                output.Play();
                _currentReader = reader;
                _currentOut    = output;
#endif
                if (IsTlhMode)
                {
                    // GetAiffDurationSeconds expects raw AIFF (no Blorb prefix).
                    var aiffForDur = r.Value!.Length > 8 ? r.Value![8..] : r.Value!;
                    var dur = BlorbResourceMap.GetAiffDurationSeconds(aiffForDur);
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
                // Strip the 8-byte Blorb IFF chunk header so aplay receives raw AIFF.
                // Use GetRandomFileName to avoid the orphaned 0-byte file that
                // Path.GetTempFileName() would create as a side effect.
                var raw  = r.Value!;
                var aiff = raw.Length > 8 ? raw[8..] : raw;
                var tmp  = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    System.IO.Path.GetRandomFileName() + ".aiff");
                System.IO.File.WriteAllBytes(tmp, aiff);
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
    public MacSoundPlayer(BlorbResourceMap resources) => _resources = resources;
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
                var raw  = r.Value!;
                var aiff = raw.Length > 8 ? raw[8..] : raw;
                var tmp  = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    System.IO.Path.GetRandomFileName() + ".aiff");
                System.IO.File.WriteAllBytes(tmp, aiff);
                _lastTmpPath = tmp;
                var vol  = (volume / 255.0).ToString("F2",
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
