using System.Text;

namespace Skald.Glulx;

public sealed partial class GlkHost
{
    readonly Dictionary<uint, GlkStream> streams = [];
    readonly Dictionary<uint, GlkFileRef> refs = [];

    GlkStream? Str(uint id) => streams.GetValueOrDefault(id);

    uint IterateStream(uint after, uint rockRef) => Iterate(streams.Keys, after, rockRef, id => streams[id].Rock);
    uint IterateRef(uint after, uint rockRef) => Iterate(refs.Keys, after, rockRef, id => refs[id].Rock);

    // ---- streams ---------------------------------------------------------------------------------------------

    uint OpenMemory(uint buf, uint len, uint mode, uint rock, bool uni)
    {
        if (mode is not (1 or 2 or 3)) return 0;
        var s = new GlkStream(NewId(), rock, GlkStreamKind.Memory, mode) { Buf = buf, Len = buf == 0 ? 0 : len, Uni = uni };
        streams[s.Id] = s;
        return s.Id;
    }

    uint OpenFileStream(uint refId, uint mode, uint rock, bool uni)
    {
        if (refs.GetValueOrDefault(refId) is not { } fr || mode is not (1 or 2 or 3 or 5)) return 0;
        try
        {
            if (mode == 2 && !File.Exists(fr.Path)) return 0;
            var fm = mode switch { 1 => FileMode.Create, 2 => FileMode.Open, 3 => FileMode.OpenOrCreate, _ => FileMode.Append };
            var access = mode == 2 ? FileAccess.Read : mode == 3 ? FileAccess.ReadWrite : FileAccess.Write;
            Directory.CreateDirectory(Path.GetDirectoryName(fr.Path)!);
            var s = new GlkStream(NewId(), rock, GlkStreamKind.File, mode)
            {
                File = new FileStream(fr.Path, fm, access, FileShare.ReadWrite), Uni = uni, Text = (fr.Usage & 0x100) != 0,
            };
            streams[s.Id] = s;
            return s.Id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Blorb Data resource as a read-only stream (null source or missing resource: 0, the game then falls back).</summary>
    public Func<uint, (bool Text, byte[] Data)?>? ResourceSource { get; set; }

    uint OpenResource(uint number, uint rock, bool uni)
    {
        if (ResourceSource?.Invoke(number) is not { } r) return 0;
        var s = new GlkStream(NewId(), rock, GlkStreamKind.File, 2) { File = new MemoryStream(r.Data, false), Uni = uni, Text = r.Text };
        streams[s.Id] = s;
        return s.Id;
    }

    void CloseStream(GlkStream? s, uint result)
    {
        if (s is null || s.Kind == GlkStreamKind.Window) return;                // window streams close with their window
        RefStruct(result, s.ReadCount, s.WriteCount);
        s.File?.Dispose();
        streams.Remove(s.Id);
        if (current == s) current = null;
        foreach (var w in windows.Values) if (w.Echo == s) w.Echo = null;
    }

    /// <summary>Closes every open file stream (glk_exit; the machine adapter calls it when the program ends in other ways).</summary>
    public void CloseAll()
    {
        foreach (var s in streams.Values) s.File?.Dispose();
        foreach (var c in channels.Values.ToList()) StopChannel(c);
    }

    void SetPosition(GlkStream? s, int pos, uint mode)
    {
        if (s is null) return;
        if (s.Kind == GlkStreamKind.Memory)
        {
            long basePos = mode == 1 ? s.Pos : mode == 2 ? s.Len : 0;
            s.Pos = (uint)Math.Clamp(basePos + pos, 0, s.Len);
        }
        else if (s.Kind == GlkStreamKind.File && s.File is { } f)
        {
            var unit = s.Uni && !s.Text ? 4 : 1;
            f.Seek(pos * unit, mode == 1 ? SeekOrigin.Current : mode == 2 ? SeekOrigin.End : SeekOrigin.Begin);
        }
    }

    uint GetPosition(GlkStream? s) => s?.Kind switch
    {
        GlkStreamKind.Memory => s.Pos,
        GlkStreamKind.File => (uint)(s.File!.Position / (s.Uni && !s.Text ? 4 : 1)),
        _ => 0,
    };

    // ---- output ----------------------------------------------------------------------------------------------

    void PutMemory(GlkStream s, uint ch)
    {
        if (s.Pos >= s.Len) return;
        if (s.Uni) vm.WriteWord(s.Buf + 4 * s.Pos, ch);
        else vm.WriteByte(s.Buf + s.Pos, (byte)(ch > 255 ? '?' : ch));
        s.Pos++;
    }

    void PutFile(GlkStream s, uint ch)
    {
        var f = s.File!;
        if (s.Uni && s.Text) f.Write(Encoding.UTF8.GetBytes(RuneText(ch)));
        else if (s.Uni) f.Write([(byte)(ch >> 24), (byte)(ch >> 16), (byte)(ch >> 8), (byte)ch]);
        else f.WriteByte((byte)(ch > 255 ? '?' : ch));
    }

    void PutString(GlkStream? s, uint addr)
    {
        if (s is null) return;
        foreach (var c in StringAt(addr)) Put(s, c);
    }

    void PutBuffer(GlkStream? s, uint addr, uint len, bool uni)
    {
        if (s is null) return;
        for (var i = 0u; i < len; i++) Put(s, uni ? vm.ReadWord(addr + 4 * i) : vm.ReadByte(addr + i));
    }

    // ---- input from streams ----------------------------------------------------------------------------------

    /// <summary>Next character of a readable stream, or -1.</summary>
    long ReadCp(GlkStream s)
    {
        if (!s.Readable) return -1;
        long v;
        if (s.Kind == GlkStreamKind.Memory)
        {
            if (s.Pos >= s.Len) return -1;
            v = s.Uni ? vm.ReadWord(s.Buf + 4 * s.Pos) : vm.ReadByte(s.Buf + s.Pos);
            s.Pos++;
        }
        else if (s.Kind == GlkStreamKind.File)
        {
            var f = s.File!;
            if (s.Uni && !s.Text)
            {
                var b = new byte[4];
                if (f.Read(b) < 4) return -1;
                v = (long)((uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3]);
            }
            else if (s.Uni)
            {
                var b0 = f.ReadByte();
                if (b0 < 0) return -1;
                var extra = b0 >= 0xF0 ? 3 : b0 >= 0xE0 ? 2 : b0 >= 0xC0 ? 1 : 0;
                var cp = extra == 0 ? b0 : b0 & (0x3F >> extra);
                for (var i = 0; i < extra; i++) cp = cp << 6 | (f.ReadByte() & 0x3F);
                v = cp;
            }
            else
            {
                var b0 = f.ReadByte();
                if (b0 < 0) return -1;
                v = b0;
            }
        }
        else return -1;
        s.ReadCount++;
        return v;
    }

    uint GetChar(GlkStream? s, bool uni)
    {
        if (s is null) return Max;
        var v = ReadCp(s);
        return v < 0 ? Max : !uni && v > 255 ? '?' : (uint)v;
    }

    void StoreChar(uint buf, uint i, long v, bool uni)
    {
        if (uni) vm.WriteWord(buf + 4 * i, (uint)v);
        else vm.WriteByte(buf + i, (byte)(v > 255 ? '?' : v));
    }

    uint GetBuffer(GlkStream? s, uint buf, uint len, bool uni)
    {
        if (s is null) return 0;
        var n = 0u;
        for (; n < len; n++)
        {
            var v = ReadCp(s);
            if (v < 0) break;
            StoreChar(buf, n, v, uni);
        }
        return n;
    }

    uint GetLine(GlkStream? s, uint buf, uint len, bool uni)
    {
        if (s is null || len == 0) return 0;
        var n = 0u;
        while (n + 1 < len)
        {
            var v = ReadCp(s);
            if (v < 0) break;
            StoreChar(buf, n++, v, uni);
            if (v == '\n') break;
        }
        StoreChar(buf, n, 0, uni);
        return n;
    }

    // ---- file references -------------------------------------------------------------------------------------

    static string Extension(uint usage) => (usage & 0xF) switch { 1 => ".glksave", 2 or 3 => ".txt", _ => ".glkdata" };

    string TempName() => Path.Combine(fileDir, "glk-temp-" + Guid.NewGuid().ToString("N")[..8]);

    uint NewFileRef(string path, uint usage, uint rock)
    {
        var f = new GlkFileRef(NewId(), rock, path, usage);
        refs[f.Id] = f;
        return f.Id;
    }

    /// <summary>The file lives below <c>fileDir</c> whatever the game asks for: only letters, digits and a few characters of the name are kept.</summary>
    string PathFor(string name, uint usage)
    {
        var clean = new string([.. name.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.')]).Trim('.', ' ');
        if (clean.Length == 0) clean = "file";
        if (clean.Length > 64) clean = clean[..64];
        return Path.Combine(fileDir, Path.GetFileNameWithoutExtension(clean) + Extension(usage));
    }

    uint FileRefByName(uint usage, uint nameAddr, uint rock) =>
        NewFileRef(PathFor(string.Concat(StringAt(nameAddr).Select(RuneText)), usage), usage, rock);

    /// <summary>The host's stand-in for the file dialog: asks for a name on the console; an empty answer cancels.</summary>
    /// <summary>Slot dialog for saved games (usage 1): (restore, text prompt) in, file path out (null = cancelled). Unset: a text prompt.</summary>
    public Func<bool, Func<string?>, string?>? SaveSlotPath { get; set; }

    uint FileRefByPrompt(uint usage, uint mode, uint rock)
    {
        Flush();
        if ((usage & 0xFF) == 1 && SaveSlotPath is { } slot)
        {
            var p = slot(mode == 2, () => AskName(mode));
            return p is null || (mode == 2 && !File.Exists(p)) ? 0 : NewFileRef(p, usage, rock);
        }
        var name = AskName(mode);
        if (string.IsNullOrWhiteSpace(name)) return 0;
        var path = PathFor(name, usage);
        if (mode == 2 && !File.Exists(path)) return 0;
        return NewFileRef(path, usage, rock);
    }

    string? AskName(uint mode)
    {
        io.Print(mode == 2 ? "Enter the name of the file to read: " : "Enter a name for the file: ");
        var r = io.ReadLineAsync(64).GetAwaiter().GetResult();
        return r.IsOk ? r.Value : null;
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- IGlkHost ---------------------------------------------------------------------------------------------

    /// <summary>Output while the Glk I/O system is selected: goes to the current stream.</summary>
    public void PutChar(uint ch) => Put(current, ch);

    public bool WriteSaveStream(uint stream, byte[] data)
    {
        if (Str(stream) is not { Writable: true } s) return false;
        if (s.Kind == GlkStreamKind.File) { s.File!.Write(data); s.File.Flush(); }
        else if (s.Kind == GlkStreamKind.Memory) foreach (var b in data) PutMemory(s, b);
        else return false;
        s.WriteCount += (uint)data.Length;
        return true;
    }

    public byte[]? ReadSaveStream(uint stream)
    {
        if (Str(stream) is not { Readable: true } s) return null;
        if (s.Kind == GlkStreamKind.File)
        {
            using var ms = new MemoryStream();
            s.File!.CopyTo(ms);
            s.ReadCount += (uint)ms.Length;
            return ms.ToArray();
        }
        var bytes = new List<byte>();
        while (s.Pos < s.Len) bytes.Add((byte)vm.ReadByte(s.Buf + s.Pos++));
        s.ReadCount += (uint)bytes.Count;
        return [.. bytes];
    }

    // ---- Unicode case mapping ---------------------------------------------------------------------------------

    /// <summary>mode 0 lower, 1 upper, 2 title + lower rest, 3 title only. Returns the new number of characters (clipped to the buffer).</summary>
    uint CaseBuffer(uint buf, uint len, uint num, uint mode)
    {
        var text = new StringBuilder();
        for (var i = 0u; i < num && i < len; i++) text.Append(RuneText(vm.ReadWord(buf + 4 * i)));
        var s = text.ToString();
        var sb = new StringBuilder();
        var first = true;
        foreach (var r in s.EnumerateRunes())
        {
            sb.Append(mode switch
            {
                0 => LowerRune(r),
                1 => UpperRune(r),
                _ when first => TitleRune(r),
                2 => LowerRune(r),
                _ => r.ToString(),
            });
            first = false;
        }
        return WriteRunes(buf, len, sb.ToString());
    }

    /// <summary>Writes at most len characters; the result is the full length, even when it did not fit (Glk: the game can retry with a bigger buffer).</summary>
    uint WriteRunes(uint buf, uint len, string mapped)
    {
        var n = 0u;
        foreach (var r in mapped.EnumerateRunes())
        {
            if (n < len) vm.WriteWord(buf + 4 * n, (uint)r.Value);
            n++;
        }
        return n;
    }

    uint NormalizeBuffer(uint buf, uint len, uint num, bool compose)
    {
        var text = new StringBuilder();
        for (var i = 0u; i < num && i < len; i++) text.Append(RuneText(vm.ReadWord(buf + 4 * i)));
        string s;
        try { s = text.ToString().Normalize(compose ? NormalizationForm.FormC : NormalizationForm.FormD); }
        catch (Exception e) when (e is ArgumentException or PlatformNotSupportedException) { s = text.ToString(); }   // invariant-globalisation builds: no tables
        return WriteRunes(buf, len, s);
    }

    // Unconditional SpecialCasing.txt entries: code point -> (title, upper); the Greek iota-subscript forms are added in the static constructor.
    static readonly Dictionary<int, (string Title, string Upper)> Special = BuildSpecialCasing();

    static Dictionary<int, (string, string)> BuildSpecialCasing()
    {
        var d = new Dictionary<int, (string, string)>
        {
            [0xDF] = ("Ss", "SS"), [0x149] = ("\u02BCN", "\u02BCN"), [0x1F0] = ("J\u030C", "J\u030C"),
            [0x390] = ("\u0399\u0308\u0301", "\u0399\u0308\u0301"), [0x3B0] = ("\u03A5\u0308\u0301", "\u03A5\u0308\u0301"),
            [0x587] = ("\u0535\u0582", "\u0535\u0552"),
            [0x1E96] = ("H\u0331", "H\u0331"), [0x1E97] = ("T\u0308", "T\u0308"), [0x1E98] = ("W\u030A", "W\u030A"),
            [0x1E99] = ("Y\u030A", "Y\u030A"), [0x1E9A] = ("A\u02BE", "A\u02BE"),
            [0xFB00] = ("Ff", "FF"), [0xFB01] = ("Fi", "FI"), [0xFB02] = ("Fl", "FL"), [0xFB03] = ("Ffi", "FFI"),
            [0xFB04] = ("Ffl", "FFL"), [0xFB05] = ("St", "ST"), [0xFB06] = ("St", "ST"),
            [0xFB13] = ("\u0544\u0576", "\u0544\u0546"), [0xFB14] = ("\u0544\u0565", "\u0544\u0535"),
            [0xFB15] = ("\u0544\u056B", "\u0544\u053B"), [0xFB16] = ("\u054E\u0576", "\u054E\u0546"), [0xFB17] = ("\u0544\u056D", "\u0544\u053D"),
            [0x1F50] = ("\u03A5\u0313", "\u03A5\u0313"), [0x1F52] = ("\u03A5\u0313\u0300", "\u03A5\u0313\u0300"),
            [0x1F54] = ("\u03A5\u0313\u0301", "\u03A5\u0313\u0301"), [0x1F56] = ("\u03A5\u0313\u0342", "\u03A5\u0313\u0342"),
            [0x1FB6] = ("\u0391\u0342", "\u0391\u0342"), [0x1FC6] = ("\u0397\u0342", "\u0397\u0342"),
            [0x1FD2] = ("\u0399\u0308\u0300", "\u0399\u0308\u0300"), [0x1FD3] = ("\u0399\u0308\u0301", "\u0399\u0308\u0301"),
            [0x1FD6] = ("\u0399\u0342", "\u0399\u0342"), [0x1FD7] = ("\u0399\u0308\u0342", "\u0399\u0308\u0342"),
            [0x1FE2] = ("\u03A5\u0308\u0300", "\u03A5\u0308\u0300"), [0x1FE3] = ("\u03A5\u0308\u0301", "\u03A5\u0308\u0301"),
            [0x1FE4] = ("\u03A1\u0313", "\u03A1\u0313"), [0x1FE6] = ("\u03A5\u0342", "\u03A5\u0342"),
            [0x1FE7] = ("\u03A5\u0308\u0342", "\u03A5\u0308\u0342"), [0x1FF6] = ("\u03A9\u0342", "\u03A9\u0342"),
            [0x1FB3] = ("\u1FBC", "\u0391\u0399"), [0x1FBC] = ("\u1FBC", "\u0391\u0399"),
            [0x1FC3] = ("\u1FCC", "\u0397\u0399"), [0x1FCC] = ("\u1FCC", "\u0397\u0399"),
            [0x1FF3] = ("\u1FFC", "\u03A9\u0399"), [0x1FFC] = ("\u1FFC", "\u03A9\u0399"),
            [0x1FB2] = ("\u1FBA\u0345", "\u1FBA\u0399"), [0x1FB4] = ("\u0386\u0345", "\u0386\u0399"),
            [0x1FC2] = ("\u1FCA\u0345", "\u1FCA\u0399"), [0x1FC4] = ("\u0389\u0345", "\u0389\u0399"),
            [0x1FF2] = ("\u1FFA\u0345", "\u1FFA\u0399"), [0x1FF4] = ("\u038F\u0345", "\u038F\u0399"),
            [0x1FB7] = ("\u0391\u0342\u0345", "\u0391\u0342\u0399"), [0x1FC7] = ("\u0397\u0342\u0345", "\u0397\u0342\u0399"),
            [0x1FF7] = ("\u03A9\u0342\u0345", "\u03A9\u0342\u0399"),
            // digraphs: title case is the mixed form (the simple upper case would be the capital digraph)
            [0x1C4] = ("\u01C5", "\u01C4"), [0x1C5] = ("\u01C5", "\u01C4"), [0x1C6] = ("\u01C5", "\u01C4"),
            [0x1C7] = ("\u01C8", "\u01C7"), [0x1C8] = ("\u01C8", "\u01C7"), [0x1C9] = ("\u01C8", "\u01C7"),
            [0x1CA] = ("\u01CB", "\u01CA"), [0x1CB] = ("\u01CB", "\u01CA"), [0x1CC] = ("\u01CB", "\u01CA"),
            [0x1F1] = ("\u01F2", "\u01F1"), [0x1F2] = ("\u01F2", "\u01F1"), [0x1F3] = ("\u01F2", "\u01F1"),
        };
        foreach (var (low, up) in new[] { (0x1F80, 0x1F08), (0x1F90, 0x1F28), (0x1FA0, 0x1F68) })
            for (var i = 0; i < 8; i++)
            {
                var upper = char.ConvertFromUtf32(up + i) + "\u0399";
                d[low + i] = (char.ConvertFromUtf32(low + 8 + i), upper);        // small form: title = the capital-with-iota form
                d[low + 8 + i] = (char.ConvertFromUtf32(low + 8 + i), upper);
            }
        return d;
    }

    static string UpperRune(Rune r) => Special.TryGetValue(r.Value, out var s) ? s.Upper : Rune.ToUpperInvariant(r).ToString();
    static string TitleRune(Rune r) => Special.TryGetValue(r.Value, out var s) ? s.Title : Rune.ToUpperInvariant(r).ToString();
    static string LowerRune(Rune r) => r.Value == 0x130 ? "i\u0307" : Rune.ToLowerInvariant(r).ToString();   // only unconditional special lower case

    // ---- time -------------------------------------------------------------------------------------------------

    uint[] ReadStruct(uint p, int n)
    {
        var r = new uint[n];
        for (var i = 0; i < n; i++) r[i] = p == Max ? vm.Pop() : p == 0 ? 0 : vm.ReadWord(p + 4 * (uint)i);
        return r;
    }

    static DateTimeOffset FromSeconds(long secs, bool local)
    {
        var utc = DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(secs, -62135596800L, 253402300799L));
        return local ? TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.Local) : utc;
    }

    static long SecondsOf(uint high, uint low) => (long)(int)high << 32 | low;

    void WriteTimeval(uint r, long secs, uint micro) => RefStruct(r, (uint)(secs >> 32), (uint)secs, micro);

    void WriteDate(uint r, DateTimeOffset d, uint micro)
    {
        RefStruct(r, (uint)d.Year, (uint)d.Month, (uint)d.Day, (uint)d.DayOfWeek, (uint)d.Hour, (uint)d.Minute, (uint)d.Second, micro);
    }

    /// <summary>Seconds since 1970 of a date structure read as UTC or local time.</summary>
    static long SecondsOfDate(uint[] d, bool local)
    {
        var dt = new DateTime(1, 1, 1).AddYears((int)d[0] - 1).AddMonths((int)d[1] - 1).AddDays((int)d[2] - 1)
            .AddHours((int)d[4]).AddMinutes((int)d[5]).AddSeconds((int)d[6]);
        var offset = local ? TimeZoneInfo.Local.GetUtcOffset(dt) : TimeSpan.Zero;
        return new DateTimeOffset(dt, offset).ToUnixTimeSeconds();
    }

    static long FloorDiv(long a, long b) => b == 0 ? 0 : (long)Math.Floor((double)a / b);

    uint TimeCall(uint sel, uint[] a)
    {
        switch (sel)
        {
            case 0x160:
                {
                    var now = DateTimeOffset.UtcNow;
                    WriteTimeval(a[0], now.ToUnixTimeSeconds(), (uint)(now.Ticks % TimeSpan.TicksPerSecond / 10));
                    return 0;
                }
            case 0x161: return (uint)FloorDiv(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), (int)a[0]);
            case 0x168 or 0x169:
                {
                    var t = ReadStruct(a[0], 3);
                    WriteDate(a[1], FromSeconds(SecondsOf(t[0], t[1]), sel == 0x169), t[2]);
                    return 0;
                }
            case 0x16A or 0x16B:
                WriteDate(a[2], FromSeconds((long)(int)a[0] * (int)a[1], sel == 0x16B), 0);
                return 0;
            case 0x16C or 0x16D:
                {
                    var d = ReadStruct(a[0], 8);
                    WriteTimeval(a[1], SecondsOfDate(d, sel == 0x16D), d[7]);
                    return 0;
                }
            case 0x16E or 0x16F:
                return (uint)FloorDiv(SecondsOfDate(ReadStruct(a[0], 8), sel == 0x16F), (int)a[1]);
            default: throw new GlulxException($"Unsupported Glk function {sel:X}.");
        }
    }
}
