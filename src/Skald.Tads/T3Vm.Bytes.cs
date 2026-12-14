using System.Buffers.Binary;
using System.Text;

namespace Skald.Tads;

/// <summary>ByteArray (bytearr.h) and the raw-file methods File.readBytes / File.writeBytes.</summary>
public sealed partial class T3Vm
{
    /// <summary>0-based offset of a 1-based range of <paramref name="count"/> bytes; out of range is an error.</summary>
    int ByteIndex(T3ByteObj a, int start, int count) =>
        start >= 1 && count >= 0 && (long)start - 1 + count <= a.B.Length ? start - 1 : throw Fatal("index out of range");

    byte ByteValue(Val v) { var n = IntOf(v); return n is >= 0 and <= 255 ? (byte)n : throw Fatal("numeric overflow: byte value " + n); }

    T3ByteObj ByteArg(Val v) => Get(v) as T3ByteObj ?? throw Fatal($"ByteArray required, got {Describe(v)}");

    /// <summary>Character set given as CharacterSet object or name; nil = character codes 0-255 as bytes.
    /// Unknown names raise CharacterSet.UnknownCharSetException.</summary>
    Encoding Charset(Val v)
    {
        if (v.T == T3Type.Nil) return Encoding.Latin1;
        var enc = Get(v) is T3CharsetObj cs ? cs.Enc : EncodingByName(Str(v) ?? throw Fatal($"character set required, got {Describe(v)}"));
        return enc ?? throw NewException("CharacterSet.UnknownCharSetException");
    }

    static T3Vm() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);   // Windows/DOS/Mac code pages

    /// <summary>The built-in TADS names (charset.h), else any name .NET knows (iso-8859-x, windows-125x, ...); null = unknown.</summary>
    internal static Encoding? EncodingByName(string name)
    {
        switch (name.ToLowerInvariant())
        {
            case "us-ascii" or "ascii": return Encoding.ASCII;
            case "latin1" or "iso-8859-1" or "iso1": return Encoding.Latin1;
            case "utf-8" or "utf8": return new UTF8Encoding(false);
            case "utf-16le": return new UnicodeEncoding(false, false);
            case "utf-16be": return new UnicodeEncoding(true, false);
        }
        try { return Encoding.GetEncoding(name); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>CharacterSet methods: getName, isMappingKnown, isMappable, isRoundTripMappable.
    /// shortcut: isMappable is exact like isRoundTripMappable (no approximated mappings such as a-umlaut to "a").</summary>
    Val? CharsetMethod(int ix, T3CharsetObj cs) => ix switch
    {
        0 => NewStr(cs.Name),
        1 => Val.Bool(cs.Enc is not null),
        2 or 3 => Val.Bool(cs.Enc is { } e && NArg(0) switch
        {
            { T: T3Type.Int } c => c.N is >= 0 and <= 0xFFFF && RoundTrips(e, ((char)c.N).ToString()),
            var s => Str(s) is { } str && RoundTrips(e, str),
        }),
        _ => null,
    };

    static bool RoundTrips(Encoding e, string s)
    {
        var strict = (Encoding)e.Clone();
        strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        try { return strict.GetString(strict.GetBytes(s)) == s; }
        catch (ArgumentException) { return false; }   // EncoderFallbackException / DecoderFallbackException
    }

    /// <summary>new ByteArray(length) / (byteArray, start?, length?) / (string, charset?).</summary>
    internal T3ByteObj NewByteArray(List<Val> a)
    {
        if (a.Count == 0) throw Fatal("new ByteArray: argument required");
        if (a[0].T == T3Type.Int) return a[0].N >= 0 ? new T3ByteObj(new byte[a[0].N]) : throw Fatal("new ByteArray: negative length");
        if (Get(a[0]) is T3ByteObj src)
        {
            var start = a.Count > 1 ? IntOf(a[1]) : 1;
            var len = a.Count > 2 ? IntOf(a[2]) : src.B.Length - start + 1;
            return new T3ByteObj(src.B.AsSpan(ByteIndex(src, start, len), len).ToArray());
        }
        var s = Str(a[0]) ?? throw Fatal($"new ByteArray({Describe(a[0])})");
        if (a.Count > 1 && a[1].T != T3Type.Nil) return new T3ByteObj(Charset(a[1]).GetBytes(s));
        return new T3ByteObj(s.Select(ch => ch <= 255 ? (byte)ch : throw Fatal("numeric overflow: character above 255")).ToArray());
    }

    Val? ByteMethod(int ix, Val self, T3ByteObj a, int argc)
    {
        switch (ix)
        {
            case 0: return Val.Int(a.B.Length);   // length
            case 1:   // subarray(start, length?)
            {
                var start = IntOf(NArg(0));
                var len = argc > 1 ? IntOf(NArg(1)) : a.B.Length - start + 1;
                return NewObj(new T3ByteObj(a.B.AsSpan(ByteIndex(a, start, len), len).ToArray()));
            }
            case 2:   // copyFrom(src, srcStart, dstStart, length)
            {
                var src = ByteArg(NArg(0));
                var len = IntOf(NArg(3));
                Array.Copy(src.B, ByteIndex(src, IntOf(NArg(1)), len), a.B, ByteIndex(a, IntOf(NArg(2)), len), len);
                return self;
            }
            case 3:   // fillValue(val, start?, length?)
            {
                var start = ArgInt(1, argc, 1);
                var len = argc > 2 ? IntOf(NArg(2)) : a.B.Length - start + 1;
                a.B.AsSpan(ByteIndex(a, start, len), len).Fill(ByteValue(NArg(0)));
                return self;
            }
            case 4:   // mapToString(charset, start?, length?)
            {
                var start = ArgInt(1, argc, 1);
                var len = argc > 2 ? IntOf(NArg(2)) : a.B.Length - start + 1;
                return NewStr(Charset(NArg(0)).GetString(a.B, ByteIndex(a, start, len), len));
            }
            case 5: return Val.Int(ReadInt(a, IntOf(NArg(0)), IntOf(NArg(1))));
            case 6: WriteInt(a, IntOf(NArg(0)), IntOf(NArg(1)), IntOf(NArg(2))); return Val.Nil;
            case 7:   // packBytes(index, format, ...): bytes written
            case 8:   // unpackBytes(index, format)
            {
                var io = new PackIo(this, new MemoryStream(a.B, true), true);
                io.SeekTo(Math.Clamp(IntOf(NArg(0)), 1, Math.Max(1, a.B.Length)) - 1);
                if (ix == 8) return Unpack(io, ToText(NArg(1)));
                var start = io.Pos;
                Pack(io, ToText(NArg(1)), PackCallArgs(2, argc));
                return Val.Int((int)(io.Pos - start));
            }
            default: return null;
        }
    }

    List<Val> PackCallArgs(int from, int argc) => [.. Enumerable.Range(from, Math.Max(0, argc - from)).Select(NArg)];

    /// <summary>Static ByteArray.packBytes(format, ...): a new ByteArray with the packed bytes.</summary>
    Val PackNewByteArray(int argc)
    {
        var ms = new MemoryStream();
        Pack(new PackIo(this, ms, false), ToText(NArg(0)), PackCallArgs(1, argc));
        return NewObj(new T3ByteObj(ms.ToArray()));
    }

    /// <summary>File.packBytes(format, ...) / unpackBytes(format): raw mode only.</summary>
    Val FilePack(T3FileObj f, Stream s, int ix, int argc)
    {
        if (f.Mode != 3) throw NewException("File.FileModeException");
        var io = new PackIo(this, s, false);
        if (ix == 21) return Unpack(io, ToText(NArg(0)));
        var start = io.Pos;
        Pack(io, ToText(NArg(0)), PackCallArgs(1, argc));
        return Val.Int((int)(io.Pos - start));
    }

    /// <summary>Format: size 0/1/2 = 8/16/32 bits, 0x10 big-endian, 0x100 unsigned (bytearr.h Fmt* constants).</summary>
    static int IntSize(int fmt) => (fmt & 3) switch { 0 => 1, 1 => 2, _ => 4 };

    int ReadInt(T3ByteObj a, int start, int fmt)
    {
        var p = a.B.AsSpan(ByteIndex(a, start, IntSize(fmt)), IntSize(fmt));
        bool be = (fmt & 0x10) != 0, unsigned = (fmt & 0x100) != 0;
        return IntSize(fmt) switch
        {
            1 => unsigned ? p[0] : (sbyte)p[0],
            2 => be ? (unsigned ? BinaryPrimitives.ReadUInt16BigEndian(p) : BinaryPrimitives.ReadInt16BigEndian(p))
                    : (unsigned ? BinaryPrimitives.ReadUInt16LittleEndian(p) : BinaryPrimitives.ReadInt16LittleEndian(p)),
            _ => be ? BinaryPrimitives.ReadInt32BigEndian(p) : BinaryPrimitives.ReadInt32LittleEndian(p),
        };
    }

    /// <summary>writeInt: the low bytes of the value (truncated like the reference).</summary>
    void WriteInt(T3ByteObj a, int start, int fmt, int v)
    {
        var p = a.B.AsSpan(ByteIndex(a, start, IntSize(fmt)), IntSize(fmt));
        if ((fmt & 0x10) != 0) for (var i = p.Length - 1; i >= 0; i--, v >>= 8) p[i] = (byte)v;
        else for (var i = 0; i < p.Length; i++, v >>= 8) p[i] = (byte)v;
    }

    /// <summary>File.readBytes(byteArr, start?, cnt?): raw mode only; returns the number of bytes read (fewer at end of file).</summary>
    Val ReadBytes(T3FileObj f, Stream s, int argc)
    {
        if (f.Mode != 3) throw NewException("File.FileModeException");
        var a = ByteArg(NArg(0));
        var start = ArgInt(1, argc, 1);
        var cnt = argc > 2 ? IntOf(NArg(2)) : a.B.Length - start + 1;
        var ofs = ByteIndex(a, start, cnt);
        int total = 0, n;
        while (total < cnt && (n = s.Read(a.B, ofs + total, cnt - total)) > 0) total += n;
        return Val.Int(total);
    }

    /// <summary>File.writeBytes(source, start?, cnt?): source is a ByteArray (1-based range) or an open File (seek position, byte count).</summary>
    Val WriteBytes(T3FileObj f, Stream s, int argc)
    {
        if (f.Mode != 3) throw NewException("File.FileModeException");
        var src = NArg(0);
        if (Get(src) is T3FileObj sf)
        {
            var ss = sf.S ?? throw NewException("File.FileClosedException");
            if (argc > 1 && NArg(1).T != T3Type.Nil) ss.Position = IntOf(NArg(1));
            var cnt = argc > 2 ? IntOf(NArg(2)) : ss.Length - ss.Position;
            var buf = new byte[81920];
            for (int n; cnt > 0 && (n = ss.Read(buf, 0, (int)Math.Min(buf.Length, cnt))) > 0; cnt -= n) s.Write(buf, 0, n);
            return Val.Nil;
        }
        var a = ByteArg(src);
        var start = ArgInt(1, argc, 1);
        var len = argc > 2 ? IntOf(NArg(2)) : a.B.Length - start + 1;
        s.Write(a.B, ByteIndex(a, start, len), len);
        return Val.Nil;
    }
}
