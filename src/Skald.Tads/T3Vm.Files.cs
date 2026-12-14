using System.Text;

namespace Skald.Tads;

/// <summary>Open File object: mode 1 text, 2 data, 3 raw; stream is null once closed.</summary>
public sealed class T3FileObj(Stream s, int mode) : T3Obj { public Stream? S = s; public int Mode = mode; }

/// <summary>File intrinsic class (static open methods, read/write); files live in <see cref="FileDir"/>.</summary>
public sealed partial class T3Vm
{
    /// <summary>Folder for the program's files; names outside it raise File.FileSafetyException.</summary>
    public string FileDir { get; set; } = Environment.CurrentDirectory;

    /// <summary>Creates an instance of the library exception class exported as <paramref name="sym"/> (e.g. File.FileNotFoundException).</summary>
    T3ThrowException NewException(string sym)
    {
        if (!_img.Symbols.TryGetValue(sym, out var c) || c.Type != (byte)T3Type.Obj) throw Fatal($"{sym} (exception class not exported)");
        Push(Val.Obj((int)c.Raw));
        New(_metaObject, 1);
        return new T3ThrowException(_r0);
    }

    string FilePath(Val name)
    {
        // special files (file.h): LibraryDefaultsFile = 1 (adv3 settings), WebUIPrefsFile = 2; shared by all games like the reference
        var n = name.T == T3Type.Int && name.N is 1 or 2 ? (name.N == 1 ? "tads-settings.txt" : "tads-webui-prefs.txt")
            : Str(name) ?? throw Fatal($"file name {Describe(name)} not supported yet");
        var root = Path.GetFullPath(FileDir);
        var full = Path.GetFullPath(Path.Combine(root, n));
        if (!full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw NewException("File.FileSafetyException");
        return full;
    }

    /// <summary>openTextFile / openDataFile / openRawFile(name, access): access 1 read, 2 write, 3 read/write keep, 4 read/write truncate.</summary>
    Val OpenFile(int mode)
    {
        var path = FilePath(NArg(0));
        var access = IntOf(NArg(1));
        if (access == 1 && !File.Exists(path)) throw NewException("File.FileNotFoundException");
        try
        {
            var fs = access switch
            {
                1 => new FileStream(path, FileMode.Open, FileAccess.Read),
                2 or 4 => new FileStream(path, FileMode.Create, FileAccess.ReadWrite),
                3 => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite),
                _ => throw Fatal($"file access mode {access} not supported"),
            };
            var o = new T3FileObj(fs, mode);
            var v = NewObj(o); o.Meta = MetaIndex("file");
            return v;
        }
        catch (IOException) { throw NewException(access == 1 ? "File.FileOpenException" : "File.FileCreationException"); }
        catch (UnauthorizedAccessException) { throw NewException(access == 1 ? "File.FileOpenException" : "File.FileCreationException"); }
    }

    Val? FileStatic(int ix) => ix switch
    {
        0 => OpenFile(1), 1 => OpenFile(2), 2 => OpenFile(3),
        17 => NewStr(Path.GetFileName(Str(NArg(0)) ?? "")),   // getRootName
        13 => OpenResource(1), 14 => OpenResource(3),   // openTextResource(name, charset?) / openRawResource(name): read-only
        18 => DeleteFile(),
        _ => null,
    };

    /// <summary>Folder for resources missing from the image and its bundles (the game's folder); null = image only.</summary>
    public string? ResourceDir { get; set; }

    /// <summary>Resource by URL-style name: image/bundle first, then a file below <see cref="ResourceDir"/>; null if absent.</summary>
    internal ReadOnlyMemory<byte>? FindResource(string name)
    {
        if (_img.Resources.TryGetValue(name, out var r)) return r;
        if (ResourceDir is null || name.Length == 0) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ResourceDir));
        var full = Path.GetFullPath(Path.Combine(root, name));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full)
            ? (ReadOnlyMemory<byte>?)File.ReadAllBytes(full) : null;   // typed: a null byte[] would become an empty, non-null memory
    }

    Val OpenResource(int mode)
    {
        var data = FindResource(Str(NArg(0)) ?? throw Fatal($"resource name {Describe(NArg(0))}"))
            ?? throw NewException("File.FileNotFoundException");
        var o = new T3FileObj(new MemoryStream(data.ToArray(), writable: false), mode);
        var v = NewObj(o); o.Meta = MetaIndex("file");
        return v;
    }

    Val DeleteFile()
    {
        var path = FilePath(NArg(0));
        if (!File.Exists(path)) throw NewException("File.FileNotFoundException");
        File.Delete(path);
        return Val.Nil;
    }

    Val? FileMethod(int ix, T3FileObj f, int argc)
    {
        if (ix is >= 5 and <= 21 && f.S is null) throw NewException("File.FileClosedException");
        var s = f.S!;
        try
        {
            switch (ix)
            {
                case 3: return NewStr("utf-8");   // getCharacterSet
                case 4: return Val.Nil;           // setCharacterSet: shortcut, files are always UTF-8
                case 5: s.Dispose(); f.S = null; return Val.Nil;
                case 6: return f.Mode == 1 ? ReadLine(s) : ReadData(s);
                case 8: return ReadBytes(f, s, argc);
                case 9: return WriteBytes(f, s, argc);
                case 20 or 21: return FilePack(f, s, ix, argc);
                case 7: if (f.Mode == 1) WriteText(s, ToText(NArg(0))); else WriteData(s, NArg(0)); return Val.Nil;
                case 10: return Val.Int((int)s.Position);
                case 11: s.Position = IntOf(NArg(0)); return Val.Nil;
                case 12: s.Seek(0, SeekOrigin.End); return Val.Nil;
                case 15: return Val.Int((int)s.Length);
                case 16: return Val.Int(f.Mode);
                case 19: f.Mode = IntOf(NArg(0)); return Val.Nil;
                default: return null;
            }
        }
        catch (IOException) { throw NewException("File.FileIOException"); }
        catch (NotSupportedException) { throw NewException("File.FileModeException"); }   // writing a resource or a file opened for reading
    }

    /// <summary>Text mode: next line with "\n" (CR/LF folded), nil at end of file.</summary>
    Val ReadLine(Stream s)
    {
        var bytes = new List<byte>();
        int b;
        while ((b = s.ReadByte()) >= 0)
        {
            if (b == '\r') { if (s.ReadByte() is var n && n != '\n' && n >= 0) s.Position--; b = '\n'; }
            bytes.Add((byte)b);
            if (b == '\n') break;
        }
        return bytes.Count == 0 ? Val.Nil : NewStr(Encoding.UTF8.GetString(bytes.ToArray()));
    }

    static void WriteText(Stream s, string t) => s.Write(Encoding.UTF8.GetBytes(t));

    /// <summary>Data mode, one tagged value: 1 int (4 bytes), 3 string (length+2, UTF-8), 8 true, 0x20 enum.</summary>
    Val ReadData(Stream s)
    {
        var tag = s.ReadByte();
        if (tag < 0) return Val.Nil;
        var buf = new byte[4];
        switch (tag)
        {
            case 1: s.ReadExactly(buf); return Val.Int(BitConverter.ToInt32(buf));
            case 0x20: s.ReadExactly(buf); return new Val(T3Type.Enum, BitConverter.ToInt32(buf));
            case 8: return Val.True;
            case 3:
            {
                s.ReadExactly(buf, 0, 2);
                var str = new byte[BitConverter.ToUInt16(buf) - 2];
                s.ReadExactly(str);
                return NewStr(Encoding.UTF8.GetString(str));
            }
            default: throw NewException("File.FileIOException");
        }
    }

    void WriteData(Stream s, Val v)
    {
        if (v.T == T3Type.True) { s.WriteByte(8); return; }
        if (v.T is T3Type.Int or T3Type.Enum) { s.WriteByte(v.T == T3Type.Int ? (byte)1 : (byte)0x20); s.Write(BitConverter.GetBytes(v.N)); return; }
        var b = Encoding.UTF8.GetBytes(Str(v) ?? throw Fatal($"writeFile of {Describe(v)} in data mode not supported yet"));
        s.WriteByte(3); s.Write(BitConverter.GetBytes((ushort)(b.Length + 2))); s.Write(b);
    }
}
