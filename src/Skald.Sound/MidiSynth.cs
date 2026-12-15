namespace Skald.Sound;

/// <summary>
/// Renders a Standard MIDI File (format 0/1) to 16-bit mono WAV with a small additive synth: browsers and the
/// Linux/macOS players cannot play MIDI themselves. Tempo events, note on/off, channel volume (CC7/CC11) and
/// percussion on channel 10 (as noise) are honoured; programs, pitch bend and controllers otherwise are not.
/// shortcut: one timbre for all instruments, upgrade to a SoundFont synth if the music must sound like General MIDI.
/// </summary>
public static class MidiSynth
{
    const int Rate = 22050;
    const double MaxSeconds = 600, Release = 0.12;

    /// <summary>True when <paramref name="d"/> starts with "MThd".</summary>
    public static bool IsMidi(ReadOnlySpan<byte> d) => d.Length >= 14 && d[..4].SequenceEqual("MThd"u8);

    /// <summary>WAV of the whole piece; <paramref name="bpm"/> is the tempo until the file sets its own.</summary>
    public static byte[] ToWav(byte[] smf, int bpm = 120)
    {
        var notes = Notes(smf, bpm);
        double end = notes.Count == 0 ? 0 : Math.Min(MaxSeconds, notes.Max(n => n.End) + Release);
        var mix = new float[(int)(end * Rate) + 1];
        var rng = new Random(1);
        foreach (var n in notes)
        {
            int s0 = (int)(n.Start * Rate), s1 = Math.Min(mix.Length, (int)((n.End + Release) * Rate));
            double f = 440 * Math.Pow(2, (n.Key - 69) / 12.0), amp = n.Velocity / 127.0 * n.Volume, held = n.End - n.Start;
            for (int i = s0; i < s1; i++)
            {
                double t = (double)(i - s0) / Rate;
                double env = t < 0.005 ? t / 0.005 : n.Drum ? Math.Exp(-(t - 0.005) * (n.Key < 45 ? 12 : 25)) : 0.6 + 0.4 * Math.Exp(-(t - 0.005) * 4);
                if (t > held) env *= Math.Max(0, 1 - (t - held) / Release);
                double ph = 2 * Math.PI * f * t;
                double w = n.Drum ? rng.NextDouble() * 2 - 1 : Math.Sin(ph) + 0.35 * Math.Sin(2 * ph) + 0.15 * Math.Sin(3 * ph);
                mix[i] += (float)(w * env * amp);
            }
        }
        float peak = 0;
        foreach (var v in mix) peak = Math.Max(peak, Math.Abs(v));
        float gain = peak > 0 ? 0.8f / peak : 0;
        var wav = new byte[44 + mix.Length * 2];
        void I32(int o, int v) => BitConverter.TryWriteBytes(wav.AsSpan(o, 4), v);
        void I16(int o, short v) => BitConverter.TryWriteBytes(wav.AsSpan(o, 2), v);
        "RIFF"u8.CopyTo(wav); I32(4, wav.Length - 8); "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        I32(16, 16); I16(20, 1); I16(22, 1); I32(24, Rate); I32(28, Rate * 2); I16(32, 2); I16(34, 16);
        "data"u8.CopyTo(wav.AsSpan(36)); I32(40, mix.Length * 2);
        for (int i = 0; i < mix.Length; i++) I16(44 + i * 2, (short)(mix[i] * gain * 32767));
        return wav;
    }

    public readonly record struct Note(double Start, double End, int Key, int Velocity, double Volume, bool Drum);

    /// <summary>Parses the tracks into notes with start/end in seconds. Malformed data ends the track it is in.</summary>
    public static List<Note> Notes(byte[] smf, int bpm)
    {
        if (!IsMidi(smf)) return [];
        int tracks = smf[10] << 8 | smf[11], division = smf[12] << 8 | smf[13];
        if (division is 0 or >= 0x8000) division = 96;   // SMPTE timing is not used by these games
        var events = new List<(long Tick, int Order, byte Status, byte A, byte B, int Tempo)>();
        int pos = 8 + (smf[4] << 24 | smf[5] << 16 | smf[6] << 8 | smf[7]);
        for (int t = 0; t < tracks && pos + 8 <= smf.Length; t++)
        {
            int len = smf[pos + 4] << 24 | smf[pos + 5] << 16 | smf[pos + 6] << 8 | smf[pos + 7], p = pos + 8, end = Math.Min(smf.Length, p + len);
            bool isTrack = smf.AsSpan(pos, 4).SequenceEqual("MTrk"u8);
            pos = p + len;
            if (!isTrack) continue;
            long tick = 0;
            byte status = 0;
            try
            {
                while (p < end)
                {
                    tick += VarLen(smf, ref p);
                    byte b = smf[p];
                    if (b >= 0x80) { status = b; p++; }
                    if (status == 0xFF)
                    {
                        byte type = smf[p++];
                        int l = VarLen(smf, ref p);
                        if (type == 0x51 && l == 3) events.Add((tick, events.Count, 0xFF, 0, 0, smf[p] << 16 | smf[p + 1] << 8 | smf[p + 2]));
                        if (type == 0x2F) break;
                        p += l;
                        status = 0;
                    }
                    else if (status is 0xF0 or 0xF7) { int l = VarLen(smf, ref p); p += l; status = 0; }
                    else if (status >= 0x80)
                    {
                        int kind = status & 0xF0;
                        byte a = smf[p++], c = kind is 0xC0 or 0xD0 ? (byte)0 : smf[p++];
                        events.Add((tick, events.Count, status, a, c, 0));
                    }
                    else break;   // data byte without a running status
                }
            }
            catch (IndexOutOfRangeException) { }
        }
        events.Sort((x, y) => x.Tick != y.Tick ? x.Tick.CompareTo(y.Tick) : x.Order.CompareTo(y.Order));

        var notes = new List<Note>();
        var open = new Dictionary<(int Ch, int Key), Queue<(double Start, int Vel, double Vol)>>();
        var volume = Enumerable.Repeat(100 / 127.0, 16).ToArray();
        var expression = Enumerable.Repeat(1.0, 16).ToArray();
        double usPerQuarter = 60_000_000.0 / Math.Max(1, bpm), time = 0;
        long lastTick = 0;
        void Close(int ch, int key, double at)
        {
            if (open.TryGetValue((ch, key), out var q) && q.Count > 0)
            {
                var (s, v, vol) = q.Dequeue();
                notes.Add(new Note(s, Math.Max(at, s + 0.02), key, v, vol, ch == 9));
            }
        }
        foreach (var e in events)
        {
            time += (e.Tick - lastTick) * usPerQuarter / division / 1_000_000;
            lastTick = e.Tick;
            if (time > MaxSeconds) break;
            if (e.Status == 0xFF) { usPerQuarter = e.Tempo; continue; }
            int ch = e.Status & 15;
            switch (e.Status & 0xF0)
            {
                case 0x90 when e.B > 0:
                    if (!open.TryGetValue((ch, e.A), out var q)) open[(ch, e.A)] = q = new();
                    q.Enqueue((time, e.B, volume[ch] * expression[ch]));
                    break;
                case 0x90: case 0x80: Close(ch, e.A, time); break;
                case 0xB0 when e.A == 7: volume[ch] = e.B / 127.0; break;
                case 0xB0 when e.A == 11: expression[ch] = e.B / 127.0; break;
            }
        }
        foreach (var ((ch, key), q) in open)
            while (q.Count > 0) Close(ch, key, time);   // notes never released end with the piece
        return notes;
    }

    static int VarLen(byte[] d, ref int p)
    {
        int v = 0;
        for (int i = 0; i < 4; i++)
        {
            byte b = d[p++];
            v = v << 7 | b & 0x7F;
            if (b < 0x80) break;
        }
        return v;
    }
}
