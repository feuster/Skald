namespace Skald.Sound;

/// <summary>
/// Renders a tracker module (ProTracker MOD, ScreamTracker 3 S3M, FastTracker II XM) to 16-bit stereo WAV, written from
/// the public format descriptions. The song is rendered once: it ends where it would repeat itself (or after 10 minutes).
/// shortcut: no instrument auto-vibrato, tremor or filters; add when a game needs them.
/// </summary>
public static class TrackerSynth
{
    const int Rate = 22050, Ramp = 32;
    const double MaxSeconds = 600;
    // effects: 0-33 as numbered in XM (0-F, G=16, H=17, K=20, R=27, X=33), plus these for S3M
    const int FineVibrato = 40, SetSpeed = 41, SetTempo = 42;

    sealed record Sample(float[] Data, int LoopStart, int LoopLength, bool PingPong, int Volume, double Tune, int Pan = -1);   // pan 0 left .. 255 right, -1 keeps the channel's
    sealed record Envelope((int X, int Y)[] Points, int Sustain, int LoopFrom, int LoopTo);
    sealed record Instrument(Sample?[] Keys, Envelope Volume, Envelope Panning, int Fadeout);
    readonly record struct Cell(byte Note, byte Instrument, byte Volume, byte Effect, byte Param);   // note 1-96, 97 off, 98 cut

    sealed class Module
    {
        public int Channels, Speed = 6, Tempo = 125, GlobalVolume = 64;
        public int[] Pan = [];   // per channel at the start; empty = centre
        public bool Linear, S3m, RootPan;
        public int[] Orders = [];
        public Cell[][] Patterns = [];   // rows * channels
        public Instrument[] Instruments = [];
    }

    sealed class Channel
    {
        public Instrument? Instrument;
        public Sample? Sample;
        public double Position, Period, Target, Amplitude, VibratoNow, TremoloNow;
        public bool Back, KeyOff;
        public int Volume, Fade = 32768, Tick, PanTick, Pan = 128, PanMemory;
        public int Effect, Param, VolumeColumn, Offset, LoopRow, LoopCount, Arpeggio, VibratoPos, TremoloPos;
        public int UpMemory, DownMemory, SlideMemory, ToneSpeed, VibratoSpeed, VibratoDepth, TremoloSpeed, TremoloDepth, Shared;
        public Cell Delayed;
    }

    public static bool IsModule(ReadOnlySpan<byte> d) =>
        d.StartsWith("Extended Module:"u8)
        || d.Length > 96 && d[44..48].SequenceEqual("SCRM"u8)
        || d.Length > 1084 && ModChannels(d) > 0;

    static int ModChannels(ReadOnlySpan<byte> d)
    {
        var id = d[1080..1084];
        if (id.SequenceEqual("M.K."u8) || id.SequenceEqual("M!K!"u8) || id.SequenceEqual("FLT4"u8)) return 4;
        if (id[1..].SequenceEqual("CHN"u8) && id[0] is >= (byte)'1' and <= (byte)'9') return id[0] - '0';
        if (id[2..].SequenceEqual("CH"u8) && char.IsAsciiDigit((char)id[0]) && char.IsAsciiDigit((char)id[1])) return (id[0] - '0') * 10 + id[1] - '0';
        return 0;
    }

    /// <summary>WAV of one pass through the song; null for a damaged or unknown file.</summary>
    public static byte[]? ToWav(byte[] data)
    {
        if (!IsModule(data)) return null;
        try
        {
            var m = data.AsSpan().StartsWith("Extended Module:"u8) ? LoadXm(data)
                : data.AsSpan(44, 4).SequenceEqual("SCRM"u8) ? LoadS3m(data) : LoadMod(data);
            return m.Channels is > 0 and <= 64 && m.Orders.Length > 0 ? Wav(Render(m)) : null;
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException) { return null; }
    }

    // ── loading ───────────────────────────────────────────────────────────
    static int U16(byte[] d, int at) => d[at] | d[at + 1] << 8;
    static int U32(byte[] d, int at) => d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24;
    static int Big(byte[] d, int at) => d[at] << 8 | d[at + 1];

    static readonly Envelope NoEnvelope = new([], -1, -1, -1);
    static Instrument Plain(Sample s) => new([.. Enumerable.Repeat<Sample?>(s, 96)], NoEnvelope, NoEnvelope, 0);

    /// <summary>Sample data as floats; a truncated file gives a shorter sample.</summary>
    static float[] Pcm(byte[] d, int at, int bytes, bool wide, bool unsigned, bool delta)
    {
        int size = wide ? 2 : 1;
        var pcm = new float[Math.Max(0, Math.Min(bytes, d.Length - Math.Max(0, at)) / size)];
        int last = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            int v = wide ? U16(d, at + 2 * i) : d[at + i];
            if (delta) v = last = (last + v) & (wide ? 0xFFFF : 0xFF);
            if (unsigned) v ^= wide ? 0x8000 : 0x80;
            pcm[i] = wide ? (short)v / 32768f : (sbyte)v / 128f;
        }
        return pcm;
    }

    static Sample Looped(float[] pcm, int start, int length, bool loop, bool pingPong, int volume, double tune)
    {
        start = Math.Clamp(start, 0, pcm.Length);
        length = loop ? Math.Clamp(length, 0, pcm.Length - start) : 0;
        return new(pcm, start, length > 2 ? length : 0, pingPong, Math.Clamp(volume, 0, 64), tune);
    }

    static Module LoadMod(byte[] d)
    {
        var m = new Module { Channels = ModChannels(d), Instruments = new Instrument[31] };
        m.Pan = [.. Enumerable.Range(0, m.Channels).Select(i => i % 4 is 0 or 3 ? 64 : 192)];
        int songLength = Math.Min((int)d[950], 128), patterns = 0;
        for (int i = 0; i < 128; i++) patterns = Math.Max(patterns, d[952 + i] + 1);
        m.Orders = [.. Enumerable.Range(0, songLength).Select(i => (int)d[952 + i])];
        m.Patterns = new Cell[patterns][];
        int at = 1084;
        for (int p = 0; p < patterns; p++)
        {
            var cells = m.Patterns[p] = new Cell[64 * m.Channels];
            for (int i = 0; i < cells.Length && at + 4 <= d.Length; i++, at += 4)
            {
                int period = (d[at] & 0x0F) << 8 | d[at + 1];
                int note = period == 0 ? 0 : Math.Clamp(49 + (int)Math.Round(12 * Math.Log2(428.0 / period)), 1, 96);
                cells[i] = new((byte)note, (byte)(d[at] & 0xF0 | d[at + 2] >> 4), 0, (byte)(d[at + 2] & 0x0F), d[at + 3]);
            }
        }
        for (int i = 0; i < 31; i++)
        {
            int h = 20 + 30 * i, length = Big(d, h + 22) * 2, fine = d[h + 24] & 0x0F, loopLength = Big(d, h + 28) * 2;
            var pcm = Pcm(d, at, length, false, false, false);
            at += length;
            m.Instruments[i] = Plain(Looped(pcm, Big(d, h + 26) * 2, loopLength, loopLength > 2, false, d[h + 25],
                (fine > 7 ? fine - 16 : fine) / 8.0));
        }
        return m;
    }

    static Module LoadS3m(byte[] d)
    {
        int orders = U16(d, 0x20), instruments = U16(d, 0x22), patterns = U16(d, 0x24);
        bool signed = U16(d, 0x2A) == 1;
        var map = new int[32];   // file channel -> ours; unused and AdLib channels are dropped
        var m = new Module { S3m = true, Speed = d[0x31] is > 0 and var sp ? sp : 6, Tempo = d[0x32] is >= 32 and var t ? t : 125, GlobalVolume = Math.Min((int)d[0x30], 64) };
        for (int i = 0; i < 32; i++) map[i] = (d[0x40 + i] & 0x7F) < 16 && d[0x40 + i] != 255 ? m.Channels++ : -1;
        m.Orders = [.. Enumerable.Range(0, orders).Select(i => (int)d[0x60 + i]).Where(o => o != 254).TakeWhile(o => o != 255)];
        int pointers = 0x60 + orders;
        if ((d[0x33] & 128) != 0)   // stereo song
        {
            int table = pointers + 2 * instruments + 2 * patterns;
            var pan = new int[m.Channels];
            for (int i = 0; i < 32; i++)
            {
                if (map[i] < 0) continue;
                pan[map[i]] = (d[0x40 + i] & 0x7F) < 8 ? 3 * 17 : 12 * 17;
                if (d[0x35] == 252 && (d[table + i] & 32) != 0) pan[map[i]] = (d[table + i] & 15) * 17;
            }
            m.Pan = pan;
        }
        m.Instruments = new Instrument[instruments];
        for (int i = 0; i < instruments; i++)
        {
            int h = U16(d, pointers + 2 * i) * 16;
            if (h + 0x50 > d.Length || d[h] != 1) { m.Instruments[i] = Plain(Looped([], 0, 0, false, false, 0, 0)); continue; }
            int data = (d[h + 0x0D] << 16 | U16(d, h + 0x0E)) * 16, begin = U32(d, h + 0x14), c2 = U32(d, h + 0x20);
            bool wide = (d[h + 0x1F] & 4) != 0;
            var pcm = Pcm(d, data, U32(d, h + 0x10) * (wide ? 2 : 1), wide, !signed, false);
            m.Instruments[i] = Plain(Looped(pcm, begin, U32(d, h + 0x18) - begin, (d[h + 0x1F] & 1) != 0, false, d[h + 0x1C],
                c2 > 0 ? 12 * Math.Log2(c2 / 8363.0) : 0));
        }
        m.Patterns = new Cell[patterns][];
        for (int p = 0; p < patterns; p++)
        {
            var cells = m.Patterns[p] = new Cell[64 * Math.Max(1, m.Channels)];
            int at = U16(d, pointers + 2 * instruments + 2 * p) * 16;
            if (at == 0) continue;
            at += 2;
            for (int row = 0; row < 64 && at < d.Length;)
            {
                int what = d[at++];
                if (what == 0) { row++; continue; }
                byte note = 0, instrument = 0, volume = 0, effect = 0, param = 0;
                if ((what & 32) != 0)
                {
                    int n = d[at++];
                    instrument = d[at++];
                    note = n == 254 ? (byte)98 : n == 255 ? (byte)0 : (byte)Math.Clamp((n >> 4) * 12 + (n & 15) + 1, 1, 96);
                }
                if ((what & 64) != 0) volume = (byte)(0x10 + Math.Min((int)d[at++], 64));
                if ((what & 128) != 0) { effect = d[at++]; param = d[at++]; }
                if (map[what & 31] is var c && c >= 0) cells[row * m.Channels + c] = new(note, instrument, volume, effect, param);
            }
        }
        return m;
    }

    static Module LoadXm(byte[] d)
    {
        var m = new Module
        {
            Channels = U16(d, 68), RootPan = d[36] != 0,   // FastTracker pads the title with spaces; other writers use NULs and pan linearly
            Linear = (U16(d, 74) & 1) != 0,
            Speed = U16(d, 76) is > 0 and var s ? s : 6, Tempo = U16(d, 78) is >= 32 and var t ? t : 125,
        };
        m.Orders = [.. Enumerable.Range(0, Math.Min(U16(d, 64), 256)).Select(i => (int)d[80 + i])];
        m.Patterns = new Cell[U16(d, 70)][];
        m.Instruments = new Instrument[U16(d, 72)];
        int at = 60 + U32(d, 60);
        Span<byte> v = stackalloc byte[5];   // one cell: note, instrument, volume, effect, parameter
        for (int p = 0; p < m.Patterns.Length; p++)
        {
            int rows = U16(d, at + 5), packed = U16(d, at + 7), pos = at + U32(d, at), end = pos + packed;
            var cells = m.Patterns[p] = new Cell[Math.Clamp(rows, 1, 256) * m.Channels];
            for (int i = 0; i < cells.Length && pos < end; i++)
            {
                int flags = (d[pos] & 0x80) != 0 ? d[pos++] : 0x1F;
                for (int bit = 0; bit < 5; bit++) v[bit] = (flags & 1 << bit) != 0 ? d[pos++] : (byte)0;
                cells[i] = new(v[0], v[1], v[2], v[3], v[4]);
            }
            at = end;
        }
        for (int n = 0; n < m.Instruments.Length; n++)
        {
            int size = U32(d, at), samples = U16(d, at + 27);
            if (samples == 0) { m.Instruments[n] = Plain(Looped([], 0, 0, false, false, 0, 0)); at += size; continue; }
            int headerSize = U32(d, at + 29), type = d[at + 233];
            var volume = XmEnvelope(d, type, at + 129, at + 225, at + 227);
            var panning = XmEnvelope(d, d[at + 234], at + 177, at + 226, at + 230);
            var keymap = d.AsSpan(at + 33, 96).ToArray();
            int fadeout = U16(d, at + 239), header = at + size, data = header + samples * headerSize;
            var list = new Sample[samples];
            for (int i = 0; i < samples; i++, header += headerSize)
            {
                int length = U32(d, header), flags = d[header + 14];
                bool wide = (flags & 16) != 0;
                int unit = wide ? 2 : 1;
                var pcm = Pcm(d, data, length, wide, false, true);
                data += length;
                list[i] = Looped(pcm, U32(d, header + 4) / unit, U32(d, header + 8) / unit, (flags & 3) != 0, (flags & 3) == 2,
                    d[header + 12], (sbyte)d[header + 16] + (sbyte)d[header + 13] / 128.0) with { Pan = d[header + 15] };
            }
            m.Instruments[n] = new([.. keymap.Select(k => k < list.Length ? list[k] : null)], volume, panning, fadeout);
            at = data;
        }
        return m;
    }

    static Envelope XmEnvelope(byte[] d, int type, int points, int count, int marks) => (type & 1) == 0 ? NoEnvelope : new(
        [.. Enumerable.Range(0, Math.Min((int)d[count], 12)).Select(i => (X: U16(d, points + 4 * i), Y: U16(d, points + 2 + 4 * i)))],
        (type & 2) != 0 ? d[marks] : -1, (type & 4) != 0 ? d[marks + 1] : -1, (type & 4) != 0 ? d[marks + 2] : -1);

    // ── playing ───────────────────────────────────────────────────────────
    static double PeriodOf(Module m, double note) => m.Linear ? 7680 - note * 64 : 1712 * Math.Pow(2, (48 - note) / 12);

    static double Frequency(Module m, double period) =>
        m.Linear ? 8363 * Math.Pow(2, (4608 - period) / 768) : 8363 * 1712 / Math.Max(1, period);

    static (List<float> Left, List<float> Right) Render(Module m)
    {
        var channels = Enumerable.Range(0, m.Channels).Select(i => new Channel { Pan = i < m.Pan.Length ? m.Pan[i] : 128 }).ToArray();
        List<float> mix = new(Rate * 60), right = new(Rate * 60);
        var visited = new HashSet<int>();
        int order = 0, row = 0, speed = m.Speed, tempo = m.Tempo, global = m.GlobalVolume;
        double carry = 0;
        while (mix.Count < MaxSeconds * Rate)
        {
            if (order >= m.Orders.Length || !visited.Add(order << 9 | row)) break;
            if (m.Orders[order] >= m.Patterns.Length) { order++; row = 0; continue; }
            var cells = m.Patterns[m.Orders[order]];
            int rows = cells.Length / m.Channels;
            if (row >= rows) row = 0;
            int jumpOrder = -1, jumpRow = -1, loopRow = -1, delay = 0;
            for (int c = 0; c < channels.Length; c++)
            {
                var ch = channels[c];
                var cell = cells[row * m.Channels + c];
                var (effect, param) = m.S3m ? S3mEffect(ch, cell.Effect, cell.Param) : (cell.Effect, (int)cell.Param);
                ch.Effect = effect;
                ch.Param = param;
                ch.VolumeColumn = cell.Volume;
                ch.VibratoNow = ch.TremoloNow = 0;
                ch.Arpeggio = 0;
                int x = param >> 4, y = param & 15;
                if (effect == 14 && x == 13 && y > 0) ch.Delayed = cell;   // note delay
                else Trigger(m, ch, cell);
                switch (effect)
                {
                    case 1 when param != 0: ch.UpMemory = param; break;
                    case 2 when param != 0: ch.DownMemory = param; break;
                    case 3 when param != 0: ch.ToneSpeed = param; break;
                    case 4 or FineVibrato:
                        if (x != 0) ch.VibratoSpeed = x;
                        if (y != 0) ch.VibratoDepth = y;
                        break;
                    case 7:
                        if (x != 0) ch.TremoloSpeed = x;
                        if (y != 0) ch.TremoloDepth = y;
                        break;
                    case 5 or 6 or 10 or 17 when param != 0: ch.SlideMemory = param; break;
                    case 9:
                        if (param != 0) ch.Offset = param << 8;
                        if (cell.Note is > 0 and <= 96) ch.Position = ch.Offset;
                        break;
                    case 11: jumpOrder = param; break;
                    case 8: ch.Pan = Math.Min(param, 255); break;
                    case 12: ch.Volume = Math.Min(param, 64); break;
                    case 25 when param != 0: ch.PanMemory = param; break;
                    case 13: jumpRow = x * 10 + y; break;
                    case 14:
                        switch (x)
                        {
                            case 1: ch.Period -= y * 4; break;
                            case 2: ch.Period += y * 4; break;
                            case 8: ch.Pan = y * 17; break;
                            case 6:
                                if (y == 0) ch.LoopRow = row;
                                else if (ch.LoopCount == 0) { ch.LoopCount = y; loopRow = ch.LoopRow; }
                                else if (--ch.LoopCount > 0) loopRow = ch.LoopRow;
                                break;
                            case 10: ch.Volume = Math.Min(ch.Volume + y, 64); break;
                            case 11: ch.Volume = Math.Max(ch.Volume - y, 0); break;
                            case 14: delay = y; break;
                        }
                        break;
                    case 15 when param != 0:
                        if (param < 32) speed = param; else tempo = param;
                        break;
                    case SetSpeed when param != 0: speed = param; break;
                    case SetTempo when param >= 32: tempo = param; break;
                    case 16: global = Math.Min(param, 64); break;
                    case 33:
                        if (x == 1) ch.Period -= y;
                        else if (x == 2) ch.Period += y;
                        break;
                }
                switch (cell.Volume >> 4)
                {
                    case 12: ch.Pan = (cell.Volume & 15) * 17; break;
                    case 8: ch.Volume = Math.Max(ch.Volume - (cell.Volume & 15), 0); break;
                    case 9: ch.Volume = Math.Min(ch.Volume + (cell.Volume & 15), 64); break;
                    case 10: ch.VibratoSpeed = cell.Volume & 15; break;
                    case 11 when (cell.Volume & 15) != 0: ch.VibratoDepth = cell.Volume & 15; break;
                    case 15 when (cell.Volume & 15) != 0: ch.ToneSpeed = (cell.Volume & 15) << 4; break;
                }
            }
            for (int tick = 0; tick < speed * (1 + delay) && mix.Count < MaxSeconds * Rate; tick++)
            {
                foreach (var ch in channels) Effects(m, ch, tick % speed, tick, ref global);
                carry += Rate * 2.5 / tempo;
                int length = (int)carry;
                carry -= length;
                int start = mix.Count;
                for (int i = 0; i < length; i++) { mix.Add(0); right.Add(0); }
                var l = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mix)[start..];
                var r = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(right)[start..];
                foreach (var ch in channels) Mix(m, ch, l, r, global);
            }
            if (loopRow >= 0)
            {
                for (int r = loopRow; r <= row; r++) visited.Remove(order << 9 | r);
                row = loopRow;
            }
            else if (jumpOrder >= 0 || jumpRow >= 0)
            {
                order = jumpOrder >= 0 ? jumpOrder : order + 1;
                row = Math.Max(0, jumpRow);
                foreach (var ch in channels) ch.LoopRow = 0;
            }
            else if (++row >= rows)
            {
                row = 0;
                order++;
                foreach (var ch in channels) ch.LoopRow = 0;
            }
        }
        return (mix, right);
    }

    /// <summary>ScreamTracker letters (1 = A) as the XM effects above; a zero parameter repeats the channel's last one.</summary>
    static (int, int) S3mEffect(Channel ch, int command, int param)
    {
        if (command is 4 or 5 or 6 or 9 or 10 or 11 or 12 or 17 or 18 or 19)
        {
            if (param != 0) ch.Shared = param;
            else param = ch.Shared;
        }
        int x = param >> 4, y = param & 15;
        return command switch
        {
            1 => (SetSpeed, param),
            2 => (11, param),
            3 => (13, param),
            4 => y == 15 && x != 0 ? (14, 0xA0 | x) : x == 15 && y != 0 ? (14, 0xB0 | y) : (10, param),
            5 => x == 15 ? (14, 0x20 | y) : x == 14 ? (33, 0x20 | y) : (2, param),
            6 => x == 15 ? (14, 0x10 | y) : x == 14 ? (33, 0x10 | y) : (1, param),
            7 => (3, param),
            8 => (4, param),
            10 => (0, param),
            11 => (6, param),
            12 => (5, param),
            15 => (9, param),
            17 => (27, param),
            18 => (7, param),
            19 => x switch { 0x8 => (14, 0x80 | y), 0xB => (14, 0x60 | y), 0xC => (14, 0xC0 | y), 0xD => (14, 0xD0 | y), 0xE => (14, 0xE0 | y), _ => (0, 0) },
            20 => (SetTempo, param),
            21 => (FineVibrato, param),
            22 => (16, param),
            24 => (8, Math.Min(param * 2, 255)),
            _ => (0, 0),
        };
    }

    /// <summary>Note, instrument and set-volume of a row.</summary>
    static void Trigger(Module m, Channel ch, Cell cell)
    {
        bool slide = ch.Effect is 3 or 5 || cell.Volume >> 4 == 15;
        if (cell.Instrument > 0) ch.Instrument = cell.Instrument <= m.Instruments.Length ? m.Instruments[cell.Instrument - 1] : null;
        if (cell.Note is > 0 and <= 96)
        {
            if (ch.Instrument?.Keys[cell.Note - 1] is not { } sample) ch.Sample = null;
            else
            {
                var period = PeriodOf(m, cell.Note - 1 + sample.Tune);
                if (slide && ch.Sample is not null && ch.Period > 0) ch.Target = period;
                else
                {
                    ch.Sample = sample;
                    ch.Period = ch.Target = period;
                    ch.Position = 0;
                    ch.Back = false;
                    ch.VibratoPos = ch.TremoloPos = 0;
                }
            }
        }
        if (cell.Instrument > 0 && ch.Sample is not null)
        {
            if (ch.Sample.Pan >= 0) ch.Pan = ch.Sample.Pan;
            ch.PanTick = 0;
            ch.Volume = ch.Sample.Volume;
            ch.Fade = 32768;
            ch.Tick = 0;
            ch.KeyOff = false;
        }
        if (cell.Note == 97) Release(ch);
        if (cell.Note == 98) ch.Volume = 0;
        if (cell.Volume is >= 0x10 and <= 0x50) ch.Volume = cell.Volume - 0x10;
    }

    static void Release(Channel ch)
    {
        ch.KeyOff = true;
        if (ch.Instrument is not { Volume.Points.Length: > 0 }) ch.Volume = 0;
    }

    static double Wave(int position) => Math.Sin(position * Math.PI / 32);

    /// <summary>What the row's effect does on one tick.</summary>
    static void Effects(Module m, Channel ch, int tick, int songTick, ref int global)
    {
        int effect = ch.Effect, param = ch.Param, x = param >> 4, y = param & 15;
        if (effect == 14 && x == 13 && songTick == y && y > 0) Trigger(m, ch, ch.Delayed);
        if (effect == 14 && x == 12 && songTick == y) ch.Volume = 0;
        if (effect == 20 && songTick == param) Release(ch);
        if (effect == 0 && param != 0) ch.Arpeggio = (tick % 3) switch { 1 => x, 2 => y, _ => 0 };
        if (effect == 14 && x == 9 && y > 0 && tick > 0 && tick % y == 0) ch.Position = 0;
        if (effect == 27 && y > 0 && songTick > 0 && songTick % y == 0)
        {
            ch.Position = 0;
            ch.Volume = Math.Clamp(x switch
            {
                1 => ch.Volume - 1, 2 => ch.Volume - 2, 3 => ch.Volume - 4, 4 => ch.Volume - 8, 5 => ch.Volume - 16,
                6 => ch.Volume * 2 / 3, 7 => ch.Volume / 2,
                9 => ch.Volume + 1, 10 => ch.Volume + 2, 11 => ch.Volume + 4, 12 => ch.Volume + 8, 13 => ch.Volume + 16,
                14 => ch.Volume * 3 / 2, 15 => ch.Volume * 2, _ => ch.Volume,
            }, 0, 64);
        }
        if (effect is 4 or 6 or FineVibrato || ch.VolumeColumn >> 4 == 11)
        {
            ch.VibratoNow = Wave(ch.VibratoPos) * ch.VibratoDepth * (effect == FineVibrato ? 2 : 8);
            if (tick > 0) ch.VibratoPos += ch.VibratoSpeed;
        }
        if (effect == 7)
        {
            ch.TremoloNow = Wave(ch.TremoloPos) * ch.TremoloDepth * 4;
            if (tick > 0) ch.TremoloPos += ch.TremoloSpeed;
        }
        if (tick == 0) return;
        switch (effect)
        {
            case 1: ch.Period -= ch.UpMemory * 4; break;
            case 2: ch.Period += ch.DownMemory * 4; break;
            case 5 or 6 or 10:
                ch.Volume = Math.Clamp(ch.Volume + (ch.SlideMemory >> 4 != 0 ? ch.SlideMemory >> 4 : -(ch.SlideMemory & 15)), 0, 64);
                break;
            case 25: ch.Pan = Math.Clamp(ch.Pan + (ch.PanMemory >> 4) - (ch.PanMemory & 15), 0, 255); break;
            case 17: global = Math.Clamp(global + (ch.SlideMemory >> 4) - (ch.SlideMemory & 15), 0, 64); break;
        }
        if (effect is 3 or 5 || ch.VolumeColumn >> 4 == 15)
        {
            double step = ch.ToneSpeed * 4;
            ch.Period = ch.Period < ch.Target ? Math.Min(ch.Period + step, ch.Target) : Math.Max(ch.Period - step, ch.Target);
        }
        if (ch.VolumeColumn >> 4 == 13) ch.Pan = Math.Max(ch.Pan - (ch.VolumeColumn & 15), 0);
        if (ch.VolumeColumn >> 4 == 14) ch.Pan = Math.Min(ch.Pan + (ch.VolumeColumn & 15), 255);
        if (ch.VolumeColumn >> 4 == 6) ch.Volume = Math.Max(ch.Volume - (ch.VolumeColumn & 15), 0);
        if (ch.VolumeColumn >> 4 == 7) ch.Volume = Math.Min(ch.Volume + (ch.VolumeColumn & 15), 64);
    }

    /// <summary>The envelope's value (0..64) at <paramref name="tick"/>, advancing it.</summary>
    static double Step(Envelope envelope, ref int tick, bool keyOff)
    {
        var points = envelope.Points;
        double value = points[^1].Y;
        for (int i = 1; i < points.Length; i++)
            if (tick <= points[i].X)
            {
                var (a, b) = (points[i - 1], points[i]);
                value = b.X > a.X ? a.Y + (b.Y - a.Y) * (double)(tick - a.X) / (b.X - a.X) : b.Y;
                break;
            }
        bool held = !keyOff && envelope.Sustain >= 0 && envelope.Sustain < points.Length && tick == points[envelope.Sustain].X;
        if (!held)
        {
            tick++;
            if (envelope.LoopFrom >= 0 && envelope.LoopTo >= envelope.LoopFrom && envelope.LoopTo < points.Length && tick > points[envelope.LoopTo].X)
                tick = points[envelope.LoopFrom].X;
        }
        return value;
    }

    /// <summary>Volume envelope and fade-out of this tick (0..1).</summary>
    static double Loudness(Channel ch)
    {
        if (ch.Instrument is not { Volume.Points.Length: > 0 } inst) return 1;
        var value = Step(inst.Volume, ref ch.Tick, ch.KeyOff);
        if (ch.KeyOff) ch.Fade = Math.Max(0, ch.Fade - inst.Fadeout);
        return Math.Clamp(value / 64, 0, 1) * (ch.Fade / 32768.0);
    }

    /// <summary>The channel's pan, moved by the instrument's panning envelope (32 = unchanged).</summary>
    static double PanOf(Channel ch)
    {
        if (ch.Instrument is not { Panning.Points.Length: > 0 } inst) return ch.Pan;
        var value = Step(inst.Panning, ref ch.PanTick, ch.KeyOff);
        return Math.Clamp(ch.Pan + (value - 32) * (128 - Math.Abs(ch.Pan - 128)) / 32, 0, 255);
    }

    /// <summary>Adds one tick of a channel to the buffer (linear interpolation, short ramp against clicks).</summary>
    static void Mix(Module m, Channel ch, Span<float> left, Span<float> right, int global)
    {
        double envelope = Loudness(ch), pan = PanOf(ch);
        // centre = 1 on both sides; FastTracker pans along a square-root curve, everything else linearly
        double l = (256 - pan) / 128, r = pan / 128;
        float toLeft = (float)(m.RootPan ? Math.Sqrt(l) : l), toRight = (float)(m.RootPan ? Math.Sqrt(r) : r);
        if (ch.Sample is not { Data.Length: > 0 } s) return;
        double target = Math.Clamp(ch.Volume + ch.TremoloNow, 0, 64) / 64 * envelope * global / 64;
        var period = ch.Period + ch.VibratoNow;
        if (ch.Arpeggio != 0) period = m.Linear ? period - ch.Arpeggio * 64 : period * Math.Pow(2, -ch.Arpeggio / 12.0);
        double step = Math.Clamp(Frequency(m, period) / Rate, 0, 64);
        var data = s.Data;
        int end = s.LoopLength > 0 ? s.LoopStart + s.LoopLength : data.Length;
        for (int i = 0; i < left.Length; i++)
        {
            if (!ch.Back && ch.Position >= end)
            {
                if (s.LoopLength == 0) { ch.Sample = null; return; }
                if (s.PingPong) { ch.Back = true; ch.Position = Math.Max(s.LoopStart, 2.0 * end - ch.Position - 1); }
                else ch.Position = s.LoopStart + (ch.Position - s.LoopStart) % s.LoopLength;
            }
            else if (ch.Back && ch.Position < s.LoopStart)
            {
                ch.Back = false;
                ch.Position = Math.Min(end - 1, 2.0 * s.LoopStart - ch.Position);
            }
            int at = Math.Clamp((int)ch.Position, 0, data.Length - 1);
            float a = data[at], b = at + 1 < end ? data[at + 1] : s.LoopLength > 0 ? data[s.LoopStart] : a;
            double amplitude = i < Ramp ? ch.Amplitude + (target - ch.Amplitude) * i / Ramp : target;
            var value = (float)((a + (b - a) * (ch.Position - at)) * amplitude);
            left[i] += value * toLeft;
            right[i] += value * toRight;
            ch.Position += ch.Back ? -step : step;
        }
        ch.Amplitude = target;
    }

    static byte[] Wav((List<float> Left, List<float> Right) mix)
    {
        var (left, right) = mix;
        float peak = 0;
        foreach (var v in left) peak = Math.Max(peak, Math.Abs(v));
        foreach (var v in right) peak = Math.Max(peak, Math.Abs(v));
        float gain = peak > 0 ? 0.8f / peak : 0;
        var wav = new byte[44 + left.Count * 4];
        void I32(int o, int v) => BitConverter.TryWriteBytes(wav.AsSpan(o, 4), v);
        void I16(int o, short v) => BitConverter.TryWriteBytes(wav.AsSpan(o, 2), v);
        "RIFF"u8.CopyTo(wav); I32(4, wav.Length - 8); "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        I32(16, 16); I16(20, 1); I16(22, 2); I32(24, Rate); I32(28, Rate * 4); I16(32, 4); I16(34, 16);
        "data"u8.CopyTo(wav.AsSpan(36)); I32(40, left.Count * 4);
        for (int i = 0; i < left.Count; i++)
        {
            I16(44 + i * 4, (short)(left[i] * gain * 32767));
            I16(46 + i * 4, (short)(right[i] * gain * 32767));
        }
        return wav;
    }
}
