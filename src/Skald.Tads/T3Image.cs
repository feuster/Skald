using System.Buffers.Binary;
using System.Text;

namespace Skald.Tads;

/// <summary>Global sizes from the ENTP block (T3 spec, Image File Format).</summary>
public sealed record T3EntryPoint(
    uint CodeOffset, ushort MethodHeaderSize, ushort ExceptionEntrySize, ushort LineEntrySize,
    ushort DebugHeaderSize, ushort DebugLocalHeaderSize, ushort DebugVersion, ushort DebugFrameHeaderSize);

/// <summary>One MCLD entry: metaclass name (e.g. "tads-object/030005") and the property IDs of its function vector.</summary>
public sealed record T3MetaclassDep(string Name, ushort[] PropertyIds);

/// <summary>A compiler-defined object from an OBJS block; Data is the metaclass-specific payload.</summary>
public sealed record T3StaticObject(uint Id, int MetaclassIndex, bool Transient, byte[] Data);

/// <summary>A portable DATA_HOLDER value (type ID + raw 32-bit payload, see T3 Portable Binary Encoding).</summary>
public readonly record struct T3Value(byte Type, uint Raw);

/// <summary>Parsed T3 image file (.t3). Loads only what execution needs; debug blocks are skipped.</summary>
public sealed class T3Image
{
    public const int SignatureSize = 69;
    static ReadOnlySpan<byte> Magic => "T3-image\r\n\x1a"u8;
    const ushort MaxFormatVersion = 2;

    public ushort FormatVersion { get; private set; }
    public string Timestamp { get; private set; } = "";
    public T3EntryPoint Entry { get; private set; } = null!;
    public byte[] CodePool { get; private set; } = [];
    public byte[] ConstPool { get; private set; } = [];
    public List<T3MetaclassDep> Metaclasses { get; } = [];
    public List<string> FunctionSets { get; } = [];
    public List<T3StaticObject> Objects { get; } = [];
    public Dictionary<string, T3Value> Symbols { get; } = new(StringComparer.Ordinal);
    public uint StaticCodeOffset { get; private set; } = uint.MaxValue;
    public List<(uint ObjectId, ushort PropertyId)> StaticInitializers { get; } = [];
    /// <summary>Resources (MRES) of the image and of external bundles (.3r0-.3r9): name -> bytes.</summary>
    public Dictionary<string, ReadOnlyMemory<byte>> Resources { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Global symbols (GSYM, debug builds only); null when the image has none.</summary>
    public List<(string Name, T3Value Value)>? GlobalSymbols { get; private set; }
    /// <summary>Preprocessor macros (MACR, debug builds only); null when the image has none.</summary>
    public List<(string Name, string Expansion, string[] Args, int Flags)>? Macros { get; private set; }
    public byte[] File { get; private set; } = [];

    public static Result<T3Image> Load(string path)
    {
        try { return Load(System.IO.File.ReadAllBytes(path)); }
        catch (IOException e) { return Result<T3Image>.Fail(e.Message); }
        catch (UnauthorizedAccessException e) { return Result<T3Image>.Fail(e.Message); }
    }

    public static Result<T3Image> Load(byte[] data)
    {
        // A malformed file must fail cleanly, never crash the host: every read is bounds-checked.
        try { return Result<T3Image>.Ok(new T3Image().Parse(data)); }
        catch (FormatException e) { return Result<T3Image>.Fail(e.Message); }
    }

    T3Image Parse(byte[] d)
    {
        File = d;
        Need(d, 0, SignatureSize);
        if (!d.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new FormatException("not a T3 image file");
        FormatVersion = U2(d, 11);
        if (FormatVersion is 0 or > MaxFormatVersion) throw new FormatException($"unsupported T3 format version {FormatVersion}");
        Timestamp = Encoding.ASCII.GetString(d, 45, 24);

        int pos = SignatureSize;
        bool haveMcld = false, haveFnsd = false;
        var pageSize = new Dictionary<ushort, uint>();
        var pools = new Dictionary<ushort, byte[]>();
        while (true)
        {
            Need(d, pos, 10);
            string type = Encoding.ASCII.GetString(d, pos, 4);
            uint size = U4(d, pos + 4);
            bool mandatory = (U2(d, pos + 8) & 1) != 0;
            int b = pos + 10;
            if (size > d.Length - b) throw new FormatException($"block {type} exceeds file");
            int end = b + (int)size;
            switch (type)
            {
                case "EOF ":
                    if (Entry is null) throw new FormatException("missing ENTP block");
                    if (!haveMcld) throw new FormatException("missing MCLD block");
                    if (!haveFnsd) throw new FormatException("missing FNSD block");
                    CodePool = pools.GetValueOrDefault((ushort)1) ?? [];
                    ConstPool = pools.GetValueOrDefault((ushort)2) ?? [];
                    if (Entry.CodeOffset >= CodePool.Length) throw new FormatException("entry point outside code pool");
                    return this;
                case "ENTP":
                    if (Entry is not null) throw new FormatException("more than one ENTP block");
                    Need(d, b, 16, end);
                    Entry = new T3EntryPoint(U4(d, b), U2(d, b + 4), U2(d, b + 6), U2(d, b + 8), U2(d, b + 10),
                        U2(d, b + 12), U2(d, b + 14), size >= 18 ? U2(d, b + 16) : (ushort)4);
                    break;
                case "CPDF":
                {
                    Need(d, b, 10, end);
                    ushort pool = U2(d, b);
                    uint pages = U4(d, b + 2), psize = U4(d, b + 6);
                    if (pool is 1 or 2)
                    {
                        if (pageSize.ContainsKey(pool)) throw new FormatException($"duplicate CPDF for pool {pool}");
                        long total = (long)pages * psize;
                        if (total > int.MaxValue) throw new FormatException("constant pool too large");
                        pageSize[pool] = psize;
                        pools[pool] = new byte[total];
                    }
                    break;
                }
                case "CPPG":
                {
                    Need(d, b, 7, end);
                    ushort pool = U2(d, b);
                    if (pool is not (1 or 2)) break;
                    if (!pageSize.TryGetValue(pool, out var psize)) throw new FormatException("CPPG before its CPDF");
                    uint index = U4(d, b + 2);
                    byte mask = d[b + 6];
                    int len = end - (b + 7);
                    long dst = (long)index * psize;
                    if (len > psize || dst + len > pools[pool].Length) throw new FormatException("constant pool page out of range");
                    var target = pools[pool];
                    for (int i = 0; i < len; i++) target[dst + i] = (byte)(d[b + 7 + i] ^ mask);
                    break;
                }
                case "MCLD":
                {
                    if (haveMcld) throw new FormatException("more than one MCLD block");
                    haveMcld = true;
                    int n = U2(d, Need(d, b, 2, end)), p = b + 2;
                    for (int i = 0; i < n; i++)
                    {
                        Need(d, p, 3, end);
                        int next = p + U2(d, p);
                        int nameLen = d[p + 2];
                        Need(d, p + 3, nameLen + 4, end);
                        string name = Encoding.ASCII.GetString(d, p + 3, nameLen);
                        int q = p + 3 + nameLen;
                        int count = U2(d, q), recSize = U2(d, q + 2);
                        if (recSize < 2) throw new FormatException("bad MCLD property record size");
                        Need(d, q + 4, count * recSize, end);
                        var props = new ushort[count];
                        for (int k = 0; k < count; k++) props[k] = U2(d, q + 4 + k * recSize);
                        Metaclasses.Add(new T3MetaclassDep(name, props));
                        if (next <= p || next > end) throw new FormatException("bad MCLD entry size");
                        p = next;
                    }
                    break;
                }
                case "FNSD":
                {
                    if (haveFnsd) throw new FormatException("more than one FNSD block");
                    haveFnsd = true;
                    int n = U2(d, Need(d, b, 2, end)), p = b + 2;
                    for (int i = 0; i < n; i++)
                    {
                        int len = d[Need(d, p, 1, end)];
                        Need(d, p + 1, len, end);
                        FunctionSets.Add(Encoding.ASCII.GetString(d, p + 1, len));
                        p += 1 + len;
                    }
                    break;
                }
                case "OBJS":
                {
                    if (!haveMcld) throw new FormatException("OBJS before MCLD");
                    Need(d, b, 6, end);
                    int n = U2(d, b), meta = U2(d, b + 2), flags = U2(d, b + 4);
                    if (meta >= Metaclasses.Count) throw new FormatException("OBJS metaclass index out of range");
                    bool large = (flags & 1) != 0, transient = (flags & 2) != 0;
                    int p = b + 6;
                    for (int i = 0; i < n; i++)
                    {
                        Need(d, p, large ? 8 : 6, end);
                        uint id = U4(d, p);
                        uint len = large ? U4(d, p + 4) : U2(d, p + 4);
                        p += large ? 8 : 6;
                        if (len > end - p) throw new FormatException("object data exceeds OBJS block");
                        Objects.Add(new T3StaticObject(id, meta, transient, d.AsSpan(p, (int)len).ToArray()));
                        p += (int)len;
                    }
                    break;
                }
                case "SYMD":
                {
                    int n = U2(d, Need(d, b, 2, end)), p = b + 2;
                    for (int i = 0; i < n; i++)
                    {
                        Need(d, p, 6, end);
                        var val = new T3Value(d[p], U4(d, p + 1));
                        int len = d[p + 5];
                        Need(d, p + 6, len, end);
                        string name = Encoding.ASCII.GetString(d, p + 6, len);
                        if (Symbols.TryGetValue(name, out var old) && old != val)
                            throw new FormatException($"symbol {name} defined twice with different values");
                        Symbols[name] = val;
                        p += 6 + len;
                    }
                    break;
                }
                case "SINI":
                {
                    Need(d, b, 12, end);
                    uint hdr = U4(d, b), count = U4(d, b + 8);
                    StaticCodeOffset = U4(d, b + 4);
                    if (hdr < 12 || hdr > size || count > (size - hdr) / 6) throw new FormatException("bad SINI block");
                    for (int i = 0, p = b + (int)hdr; i < count; i++, p += 6)
                        StaticInitializers.Add((U4(d, p), U2(d, p + 4)));
                    break;
                }
                case "MRES":
                    ParseMres(d, b, end);
                    break;
                case "GSYM":
                {
                    uint n = U4(d, Need(d, b, 4, end));
                    int p = b + 4;
                    GlobalSymbols ??= [];
                    for (uint i = 0; i < n; i++)
                    {
                        Need(d, p, 6, end);
                        int symLen = U2(d, p), datLen = U2(d, p + 2), symType = U2(d, p + 4), dat = p + 6 + symLen;
                        Need(d, p + 6, symLen + datLen, end);
                        // tc_symtype_t: 1 function, 2 object, 3 property, 6 built-in function, 9 metaclass, 10 enum; others are skipped
                        T3Value? v = (symType, datLen) switch
                        {
                            (1, >= 4) => new T3Value(12, U4(d, dat)),
                            (2, >= 4) => new T3Value(5, U4(d, dat)),
                            (3, >= 2) => new T3Value(6, U2(d, dat)),
                            (6, >= 4) => new T3Value(16, (uint)U2(d, dat + 2) << 16 | U2(d, dat)),   // set << 16 | function, like PUSHBIFPTR
                            (9, >= 6) => new T3Value(5, U4(d, dat + 2)),
                            (10, >= 4) => new T3Value(15, U4(d, dat)),
                            _ => null,
                        };
                        if (v is { } val && symLen <= 80) GlobalSymbols.Add((Encoding.UTF8.GetString(d, p + 6, symLen), val));
                        p = dat + datLen;
                    }
                    break;
                }
                case "MACR":
                {
                    uint n = U4(d, Need(d, b, 4, end));
                    int p = b + 4;
                    Macros ??= [];
                    for (uint i = 0; i < n; i++)
                    {
                        int symLen = U2(d, Need(d, p, 2, end));
                        Need(d, p + 2, symLen + 4, end);
                        string name = Encoding.UTF8.GetString(d, p + 2, symLen);
                        int flags = U2(d, p + 2 + symLen), argc = U2(d, p + 4 + symLen);
                        p += 6 + symLen;
                        var args = new string[argc];
                        for (int k = 0; k < argc; k++)
                        {
                            int len = U2(d, Need(d, p, 2, end));
                            args[k] = Encoding.UTF8.GetString(d, Need(d, p + 2, len, end), len);
                            p += 2 + len;
                        }
                        uint exp = U4(d, Need(d, p, 4, end));
                        if (exp > end - p - 4) throw new FormatException("MACR entry exceeds block");
                        Macros.Add((name, Encoding.UTF8.GetString(d, p + 4, (int)exp), args, flags));
                        p += 4 + (int)exp;
                    }
                    break;
                }
                case "SRCF": case "MHLS": case "MREL":
                    break; // debug information, not needed to run a game
                default:
                    if (mandatory) throw new FormatException($"unknown mandatory block {type}");
                    break;
            }
            pos = end;
        }
    }

    /// <summary>MRES block: entry count, then (offset from block start, length, masked name) per resource. Image entries win.</summary>
    void ParseMres(byte[] d, int b, int end)
    {
        int n = U2(d, Need(d, b, 2, end)), p = b + 2;
        for (int i = 0; i < n; i++)
        {
            Need(d, p, 9, end);
            uint ofs = U4(d, p), len = U4(d, p + 4);
            int nameLen = d[p + 8];
            Need(d, p + 9, nameLen, end);
            var name = new char[nameLen];
            for (int k = 0; k < nameLen; k++) name[k] = (char)(d[p + 9 + k] ^ 0xFF);
            if (ofs > end - b || len > end - b - ofs) throw new FormatException("MRES entry out of range");
            Resources.TryAdd(new string(name), d.AsMemory(b + (int)ofs, (int)len));
            p += 9 + nameLen;
        }
    }

    /// <summary>Loads the external resource bundles next to the image (name.3r0 ... name.3r9, also upper case), like the reference VM.</summary>
    public Result LoadExternalResources(string imagePath)
    {
        for (var i = 0; i < 10; i++)
        {
            var lc = Path.ChangeExtension(imagePath, "3r" + i);
            var path = System.IO.File.Exists(lc) ? lc : Path.ChangeExtension(imagePath, "3R" + i);
            if (!System.IO.File.Exists(path)) continue;
            try { LoadResourceFile(System.IO.File.ReadAllBytes(path)); }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            { return Result.Fail($"{Path.GetFileName(path)}: {e.Message}"); }
        }
        return Result.Ok();
    }

    /// <summary>Resource bundle (.3rN): image header, then MRES blocks up to EOF.</summary>
    internal void LoadResourceFile(byte[] d)
    {
        Need(d, 0, SignatureSize);
        if (!d.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new FormatException("not a T3 resource file");
        for (int pos = SignatureSize; ;)
        {
            Need(d, pos, 10);
            string type = Encoding.ASCII.GetString(d, pos, 4);
            uint size = U4(d, pos + 4);
            int b = pos + 10;
            if (size > d.Length - b) throw new FormatException($"block {type} exceeds file");
            int end = b + (int)size;
            if (type == "EOF ") return;
            if (type == "MRES") ParseMres(d, b, end);
            else if ((U2(d, pos + 8) & 1) != 0) throw new FormatException($"unknown mandatory block {type}");
            pos = end;
        }
    }

    /// <summary>Throws unless <paramref name="count"/> bytes from <paramref name="pos"/> lie before <paramref name="limit"/>; returns pos.</summary>
    static int Need(byte[] d, int pos, int count, int limit = -1)
    {
        if (limit < 0) limit = d.Length;
        if (pos < 0 || count < 0 || pos > limit - count) throw new FormatException("unexpected end of T3 data");
        return pos;
    }

    static ushort U2(byte[] d, int p) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p, 2));
    static uint U4(byte[] d, int p) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p, 4));
}
