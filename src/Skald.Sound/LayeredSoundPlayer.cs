using System.Diagnostics;

namespace Skald.Sound;

/// <summary>
/// Sounds in named layers (TADS &lt;sound&gt;): one playback per layer, so background music and effects play at once;
/// a new sound in a layer replaces the one playing there. WAV and Ogg Vorbis everywhere, MP3 on Windows (NAudio) and
/// macOS (afplay). Decoding runs in the background, so the game does not wait for long music files.
/// Fades (fadein/fadeout) on Windows; a replaced or stopped sound fades out while the next one starts (like crossfade).
/// shortcut: no queueing within a layer (HTML TADS queues); no fades with aplay/afplay, and aplay plays at full volume.
/// </summary>
public sealed class LayeredSoundPlayer(int master = 255) : IDisposable
{
    readonly object _lock = new();
    readonly Dictionary<string, Playback> _playing = [];
    readonly Dictionary<string, int> _gen = [];

    /// <summary>Plays <paramref name="data"/> in <paramref name="layer"/>: <paramref name="repeats"/> times (0 = loop),
    /// <paramref name="volume"/> 0..1 (scaled by the user's master volume 0-255), fading in/out over the given seconds.</summary>
    public void Play(string layer, byte[] data, int repeats, double volume, double fadeIn = 0, double fadeOut = 0)
    {
        int gen;
        lock (_lock) { StopLocked(layer, null); gen = _gen[layer] = _gen.GetValueOrDefault(layer) + 1; }
        var amp = Math.Clamp(volume, 0, 1) * SoundVolume.Of(8, master);
        _ = Task.Run(() =>
        {
            try
            {
                var playback = Start(data, repeats, amp, fadeIn, fadeOut);
                if (playback is null) return;
                lock (_lock)
                {
                    if (_gen.GetValueOrDefault(layer) == gen) { _playing[layer] = playback; return; }
                }
                playback.Dispose();   // stopped or replaced while decoding
            }
            catch { }   // a sound that cannot be played is skipped, like a missing one
        });
    }

    /// <summary>Stops <paramref name="layer"/>, or every layer when null, fading out over <paramref name="fadeOut"/> seconds
    /// (null = the sound's own fadeout, 0 = at once).</summary>
    public void Stop(string? layer, double? fadeOut = null)
    {
        lock (_lock)
        {
            if (layer is not null) { StopLocked(layer, fadeOut); _gen[layer] = _gen.GetValueOrDefault(layer) + 1; return; }
            foreach (var l in _gen.Keys.ToList()) { StopLocked(l, fadeOut); _gen[l]++; }
        }
    }

    void StopLocked(string layer, double? fadeOut)
    {
        if (!_playing.Remove(layer, out var p)) return;
        var secs = fadeOut ?? p.Env?.FadeOut ?? 0;
        if (p.Env is not { } env || p.Time is not { } time || secs <= 0) { p.Dispose(); return; }
        env.StopAt(time(), secs);
        _ = Task.Delay(TimeSpan.FromSeconds(secs)).ContinueWith(_ => p.Dispose());
    }

    public void Dispose() => Stop(null, 0);

    /// <summary>Length of one pass in seconds of WAV, Ogg Vorbis and (Windows) MP3 data; null for anything else (MIDI).</summary>
    public static double? Length(byte[] d)
    {
        try
        {
            if (IsWav(d))
            {
                int byteRate = 0, at = 12;
                while (at + 8 <= d.Length)
                {
                    var id = System.Text.Encoding.ASCII.GetString(d, at, 4);
                    var size = BitConverter.ToInt32(d, at + 4);
                    if (id == "fmt ") byteRate = BitConverter.ToInt32(d, at + 16);
                    if (id == "data") return byteRate > 0 ? (double)Math.Min(size, d.Length - at - 8) / byteRate : null;
                    at += 8 + size + (size & 1);
                }
                return null;
            }
            if (d.Length > 4 && d[0] == 'O' && d[1] == 'g' && d[2] == 'g' && d[3] == 'S')
            {
                using var vr = new NVorbis.VorbisReader(new MemoryStream(d), true);
                return vr.TotalTime.TotalSeconds;
            }
#if WINDOWS
            if (d.Length > 4 && d[0] == 'M' && d[1] == 'T' && d[2] == 'h' && d[3] == 'd') return null;   // MIDI
            using var mp3 = new NAudio.Wave.Mp3FileReader(new MemoryStream(d));
            return mp3.TotalTime.TotalSeconds;
#endif
        }
        catch { }
        return null;
    }

    /// <summary>WAV bytes for WAV, Ogg Vorbis, MIDI (rendered by <see cref="MidiSynth"/>) and (Windows) MP3 data; null for anything else.</summary>
    public static byte[]? ToWav(byte[] d)
    {
        if (d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F') return d;
        if (d.Length > 4 && d[0] == 'O' && d[1] == 'g' && d[2] == 'g' && d[3] == 'S') return OggToWav(d);
        if (MidiSynth.IsMidi(d)) return MidiSynth.ToWav(d);
        if (TrackerSynth.IsModule(d)) return TrackerSynth.ToWav(d);
#if WINDOWS
        try
        {
            using var mp3 = new NAudio.Wave.Mp3FileReader(new MemoryStream(d));
            var ms = new MemoryStream();
            NAudio.Wave.WaveFileWriter.WriteWavFileToStream(ms, mp3);
            return ms.ToArray();
        }
        catch { }
#endif
        return null;
    }

    /// <summary>Decodes Ogg Vorbis to 16-bit PCM WAV.</summary>
    public static byte[] OggToWav(byte[] ogg)
    {
        using var vr = new NVorbis.VorbisReader(new MemoryStream(ogg), true);
        int ch = vr.Channels, rate = vr.SampleRate;
        var pcm = new MemoryStream();
        var buf = new float[rate * ch];
        int n;
        while ((n = vr.ReadSamples(buf, 0, buf.Length)) > 0)
            for (var i = 0; i < n; i++)
            {
                var s = (short)Math.Clamp((int)(buf[i] * 32767f), short.MinValue, short.MaxValue);
                pcm.WriteByte((byte)s); pcm.WriteByte((byte)(s >> 8));
            }
        var data = pcm.ToArray();
        var wav = new MemoryStream();
        var w = new BinaryWriter(wav);
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(data.Length); w.Write(data);
        return wav.ToArray();
    }

    static Playback? Start(byte[] data, int repeats, double amp, double fadeIn, double fadeOut)
    {
#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            if (ToWav(data) is not { } wav) return null;
            var reader = new LoopStream(new NAudio.Wave.WaveFileReader(new MemoryStream(wav)), repeats);
            var env = new FadeEnvelope(fadeIn, fadeOut, repeats == 0 ? -1 : reader.TotalTime.TotalSeconds * repeats);
            var fader = new Fader(NAudio.Wave.WaveExtensionMethods.ToSampleProvider(reader), env);
            var output = new NAudio.Wave.WaveOutEvent();
            output.Volume = (float)amp;
            output.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider16(fader));
            output.Play();
            return new Playback(() => { output.Dispose(); reader.Dispose(); }, env, () => fader.Time);
        }
#endif
        var mac = OperatingSystem.IsMacOS();
        var file = ToWav(data) ?? (mac ? data : null);   // afplay also plays MP3 itself
        if (file is null) return null;
        var tmp = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + (ReferenceEquals(file, data) && !IsWav(data) ? ".mp3" : ".wav"));
        File.WriteAllBytes(tmp, file);
        var vol = amp.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        return ProcessLoop(mac ? "afplay" : "aplay", mac ? $"-v {vol} \"{tmp}\"" : $"-q \"{tmp}\"", repeats, tmp);
    }

    static bool IsWav(byte[] d) => d.Length > 4 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F';

    /// <summary>Runs the player process <paramref name="repeats"/> times (0 = until stopped); disposing kills it and deletes the file.</summary>
    static Playback ProcessLoop(string exe, string args, int repeats, string tmp)
    {
        var cts = new CancellationTokenSource();
        Process? current = null;
        _ = Task.Run(() =>
        {
            for (var i = 0; (repeats == 0 || i < repeats) && !cts.IsCancellationRequested; i++)
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
                if (p is null) break;
                current = p;
                p.WaitForExit();
                current = null;
            }
        });
        return new Playback(() =>
        {
            cts.Cancel();
            try { current?.Kill(); } catch { }
            try { File.Delete(tmp); } catch { }
        });
    }

    /// <summary>A playing sound; <see cref="Env"/>/<see cref="Time"/> (play time in seconds) only where it can fade.</summary>
    sealed class Playback(Action stop, FadeEnvelope? env = null, Func<double>? time = null) : IDisposable
    {
        int _done;
        public FadeEnvelope? Env => env;
        public Func<double>? Time => time;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) stop(); }
    }

#if WINDOWS
    /// <summary>Applies the envelope to the samples; <see cref="Time"/> = seconds played so far.</summary>
    sealed class Fader(NAudio.Wave.ISampleProvider source, FadeEnvelope env) : NAudio.Wave.ISampleProvider
    {
        long _frames;
        public NAudio.Wave.WaveFormat WaveFormat => source.WaveFormat;
        public double Time => (double)Interlocked.Read(ref _frames) / WaveFormat.SampleRate;
        public int Read(float[] buffer, int offset, int count)
        {
            var n = source.Read(buffer, offset, count);
            int ch = WaveFormat.Channels; double rate = WaveFormat.SampleRate;
            var frames = Interlocked.Read(ref _frames);
            var gain = 1f;
            for (var i = 0; i < n; i++)
            {
                if (i % ch == 0) gain = (float)env.Gain(frames++ / rate);
                buffer[offset + i] *= gain;
            }
            Interlocked.Exchange(ref _frames, frames);
            return n;
        }
    }
#endif
}
