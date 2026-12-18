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
        var mapped = mode switch
        {
            0 => s.ToLowerInvariant(),
            1 => s.Replace("ß", "SS").ToUpperInvariant(),                            // full case mapping: ß becomes SS
            _ => s.Length == 0 ? s : (s[0] == 'ß' ? "Ss" : char.ToUpperInvariant(s[0]).ToString()) + (mode == 2 ? s[1..].ToLowerInvariant() : s[1..]),
        };
        var n = 0u;
        foreach (var r in mapped.EnumerateRunes())
        {
            if (n >= len) break;
            vm.WriteWord(buf + 4 * n++, (uint)r.Value);
        }
        return n;
    }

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
