using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Skald.Config;
using Skald.Level9;
using Skald.Magnetic;
using Skald.Tads;

namespace Skald.Terminal;

/// <summary>
/// Searches GAME for disk images and archives, unpacks each into <c>GAME/_extracted/&lt;image&gt;/</c> (files under
/// their own names) and looks for games in what it finds. Originals are never changed.
/// Step 1: container by content (ZIP, GZIP, Amiga ADF, C64 D64, Amstrad CPC DSK, Atari 8-bit ATR; by extension:
/// BBC DFS .ssd, Apple II .dsk/.do, other raw disks .st/.img/.dsk), nested containers too.
/// Step 2: game format (Z-Machine header + checksum, Magnetic Scrolls, TADS 3, Level 9 by the loader's scan), on
/// disks without a file system also the raw Infocom story (sector order of the platform, Atari over two sides).
/// A game Skald already has is not written again: Z-Machine by version, release, serial and checksum (other
/// releases are other games), everything else by SHA-256.
/// </summary>
internal static class ImageExtractor
{
    public const string TargetFolder = "_extracted";
    const long MaxFile = 64L << 20, MaxTotal = 256L << 20;
    const int MaxDepth = 4;

    /// <summary>File extensions of images and archives that are known but not read (reported as unsupported).</summary>
    static readonly HashSet<string> Unsupported = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cas", ".tap", ".tzx", ".dsd", ".msa", ".po", ".nib", ".woz", ".t64", ".g64", ".d81", ".7z", ".rar", ".lha", ".lzh", ".tar",
    };

    /// <summary>One image: its container format (null = known but not read), files unpacked, games written
    /// (path relative to GAME + format) and games that were there already (existing path + format).</summary>
    public sealed record Report(string Image, string? Format, int Files, IReadOnlyList<string> Games, IReadOnlyList<string> Known, string? Error);

    sealed record Game(string Name, string Ext, string Key);

    /// <summary>The report as text lines for terminal and browser; Kind: h = image, e = error, w = warning,
    /// g = game unpacked, k = game already in GAME, s = summary.</summary>
    public static List<(char Kind, string Text)> ReportLines(List<Report> reports, Skald.Localization.ILocalizer loc, string gameDir)
    {
        var lines = new List<(char, string)>();
        if (reports.Count == 0) lines.Add(('w', loc.T("Extract.NoImages")));
        foreach (var r in reports)
        {
            lines.Add(('h', r.Image + ": " + (r.Format is null ? loc.T("Extract.Unsupported") : loc.T("Extract.Files", r.Format, r.Files))));
            if (r.Error is not null) lines.Add(('e', "  " + loc.T("Extract.Failed", r.Error)));
            else if (r.Format is not null && r.Games.Count == 0 && r.Known.Count == 0) lines.Add(('w', "  " + loc.T("Extract.NoGame")));
            lines.AddRange(r.Games.Select(g => ('g', "  -> " + g)));
            lines.AddRange(r.Known.Distinct().Select(g => ('k', "  " + loc.T("Extract.Known", g))));
        }
        int games = reports.Sum(r => r.Games.Count);
        if (games > 0) lines.Add(('s', loc.T("Extract.Summary", games, Path.Combine(gameDir, TargetFolder))));
        return lines;
    }

    /// <summary>File in the target folder that lists the images already unpacked (path, size, time of change).</summary>
    public const string DoneFile = ".done";

    static readonly object Busy = new();   // terminal and web server must not unpack at the same time

    /// <summary>Unpacks every image below <paramref name="gameDir"/> (except the target folder) and reports each one.
    /// <paramref name="onlyNew"/> (automatic mode): only images not unpacked before or changed since (see
    /// <see cref="DoneFile"/>), no report for unsupported formats; with nothing new nothing is read.</summary>
    public static List<Report> Run(string gameDir, bool onlyNew = false)
    {
        lock (Busy) return RunLocked(gameDir, onlyNew);
    }

    static List<Report> RunLocked(string gameDir, bool onlyNew)
    {
        var reports = new List<Report>();
        if (!Directory.Exists(gameDir)) return reports;
        string target = Path.Combine(gameDir, TargetFolder), donePath = Path.Combine(target, DoneFile);
        var done = File.Exists(donePath) ? File.ReadAllLines(donePath).ToHashSet() : [];
        static string Mark(string rel, FileInfo f) => $"{rel.Replace('\\', '/')}\t{f.Length}\t{f.LastWriteTimeUtc.Ticks}";

        var images = new List<(string Path, string Rel, string Format, long Len)>();
        foreach (var path in Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            string rel = Path.GetRelativePath(gameDir, path);
            if (rel.StartsWith(TargetFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || GameLibrary.InIgnoredFolder(rel)) continue;
            if (GameLibrary.IsStoryFile(path)) continue;
            var info = new FileInfo(path);
            if (onlyNew && done.Contains(Mark(rel, info))) continue;
            string ext = Path.GetExtension(path);
            byte[] head = new byte[16];
            using (var fs = File.OpenRead(path)) fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            if (Detect(head, info.Length, ext) is { } format) images.Add((path, rel, format, info.Length));
            else if (Unsupported.Contains(ext) && !onlyNew) reports.Add(new Report(rel, null, 0, [], [], null));
        }
        if (images.Count == 0) return reports;

        var known = new Dictionary<string, string>();   // game key -> path relative to GAME
        foreach (var story in GameLibrary.FindStoryFiles(gameDir))
            if (new FileInfo(story).Length <= MaxFile)
            {
                var d = Skald.Sound.BlorbResourceMap.ReadStoryFile(story);
                known.TryAdd(GameKind(story, d)?.Key ?? Sha(d), Path.GetRelativePath(gameDir, story));
            }
        var partOf = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // second sides read with their first side
        foreach (var (path, rel, format, len) in images)
        {
            if (partOf.Contains(path)) continue;
            try
            {
                if (len > MaxFile) throw new InvalidDataException("file too large");
                byte[]? Sibling(string name)
                {
                    if (SiblingName(name) is not { } other) return null;
                    string p = Path.Combine(Path.GetDirectoryName(path)!, other);
                    if (!File.Exists(p) || new FileInfo(p).Length > MaxFile) return null;
                    partOf.Add(p);
                    return File.ReadAllBytes(p);
                }
                string name = Path.GetFileName(path);
                byte[] data = File.ReadAllBytes(path);
                var files = format == "Blorb" ? Expand([(name, data)], 0) : Expand(Unpack(format, data, name, Sibling), 0);
                if (format == "Blorb" && files.Count == 1) continue;   // pictures and sounds of a game (e.g. Arthur.blb): nothing to unpack
                var (games, dups) = Store(files, Path.Combine(target, Safe(Path.GetFileNameWithoutExtension(path))), gameDir, known);
                reports.Add(new Report(rel, format, files.Count, games, dups, null));
            }
            catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or IOException or KeyNotFoundException)
            {
                reports.Add(new Report(rel, format, 0, [], [], e.Message));
            }
        }
        // remember what was read (also images without games and second sides), so automatic mode does not read them again
        foreach (var p in images.Select(i => i.Path).Concat(partOf))
            done.Add(Mark(Path.GetRelativePath(gameDir, p), new FileInfo(p)));
        Directory.CreateDirectory(target);
        File.WriteAllLines(donePath, done.Order(StringComparer.Ordinal));
        return reports;
    }

    /// <summary>Container format from the first bytes, the size and the extension; null if none.</summary>
    internal static string? Detect(ReadOnlySpan<byte> head, long len, string ext)
    {
        bool Ext(params string[] e) => e.Any(x => ext.Equals(x, StringComparison.OrdinalIgnoreCase));
        if (head.StartsWith("PK\x03\x04"u8)) return "ZIP";
        if (head.StartsWith("FORM"u8) && head[8..].StartsWith("IFRS"u8)) return "Blorb";
        if (head.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B])) return "GZIP";
        if (len is 901120 or 1802240 && head.StartsWith("DOS"u8)) return "Amiga ADF";
        if (head.StartsWith("MV - CPC"u8) || head.StartsWith("EXTENDED"u8)) return "Amstrad CPC DSK";
        if (head.StartsWith((ReadOnlySpan<byte>)[0x96, 0x02])) return "Atari 8-bit ATR";
        if (len is 174848 or 175531 or 196608 or 197376) return "C64 D64";
        if (Ext(".ssd") && len % 256 == 0 && len is >= 512 and <= 204800) return "BBC Micro DFS";
        if (Ext(".dsk", ".do") && len == 143360) return "Apple II DSK";
        if (Ext(".dsk", ".st", ".img", ".ima") && len % 512 == 0 && len <= 4L << 20) return "Disk image";
        return null;
    }

    /// <summary>The files in a container; on disks also the raw Infocom story, named after the container.</summary>
    static List<(string Name, byte[] Data)> Unpack(string format, byte[] d, string name, Func<string, byte[]?> sibling)
    {
        List<(string Name, byte[] Data)> files = format switch
        {
            "ZIP" => Zip(d),
            "GZIP" => [(Regex.Replace(name, @"\.gz$", "", RegexOptions.IgnoreCase), Gunzip(d))],
            "Amiga ADF" => Adf(d),
            "Amstrad CPC DSK" => CpcDsk(d),
            "C64 D64" => D64(d),
            "BBC Micro DFS" => Dfs(d),
            _ => [],
        };
        if (format is "ZIP" or "GZIP" or "Amiga ADF" or "BBC Micro DFS" || files.Any(f => ZVersion(f.Data) is not null)) return files;
        byte[] stream = format switch
        {
            "C64 D64" => InfocomC64(d),
            "Amstrad CPC DSK" => CpcSectors(d).SelectMany(t => t.OrderBy(s => s.Key).SelectMany(s => s.Value)).ToArray(),
            "Apple II DSK" => ApplePhysical(d),
            "Atari 8-bit ATR" => d[16..],
            _ => d,
        };
        byte[]? next = format == "Atari 8-bit ATR" && sibling(name) is { Length: > 16 } b && b[0] == 0x96 ? b[16..] : null;
        if (RawStory(stream, next) is { } story)
            files.Add((Path.GetFileNameWithoutExtension(name) + ".z" + story[0], story));
        return files;
    }

    /// <summary>A Blorb with a Z-Machine story (ZCOD chunk, e.g. .zblorb): the story as "&lt;stem&gt;.z&lt;v&gt;" and the Blorb
    /// as "&lt;stem&gt;.blb" next to it (pictures and sounds); a Blorb without a story yields nothing.
    /// shortcut: Glulx (GLUL) and other executables are skipped, Skald cannot run them.</summary>
    internal static List<(string Name, byte[] Data)> Blorb(byte[] d, string stem)
    {
        for (int o = 12; o + 8 <= d.Length;)
        {
            int len = d[o + 4] << 24 | d[o + 5] << 16 | d[o + 6] << 8 | d[o + 7];
            if (len < 0 || o + 8 + len > d.Length) break;
            if (d.AsSpan(o, 4).SequenceEqual("ZCOD"u8) && d[(o + 8)..(o + 8 + len)] is var story && ZVersion(story) is int v)
                return [(stem + ".z" + v, story), (stem + ".blb", d)];
            o += 8 + len + (len & 1);
        }
        return [];
    }

    /// <summary>The second side of a two-sided image ("side A" -> "side B", "disk 1" -> "disk 2"), or null.</summary>
    internal static string? SiblingName(string name)
    {
        var m = Regex.Match(name, @"(?i)(side\s*)A\b|(disk\s*)1\b");
        if (!m.Success) return null;
        string repl = m.Groups[1].Success ? m.Groups[1].Value + (char.IsLower(m.Value[^1]) ? "b" : "B") : m.Groups[2].Value + "2";
        return name[..m.Index] + repl + name[(m.Index + m.Length)..];
    }

    /// <summary>Unpacks containers inside the container (into a folder named like the inner file), up to a depth limit.</summary>
    static List<(string Name, byte[] Data)> Expand(List<(string Name, byte[] Data)> files, int depth)
    {
        var result = new List<(string, byte[])>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var (name, data) in files)
        {
            if (used.Contains(name)) continue;   // second side, read with the first one
            total += data.Length;
            if (total > MaxTotal) throw new InvalidDataException("unpacked data too large");
            string? inner = depth < MaxDepth ? Detect(data.AsSpan(0, Math.Min(16, data.Length)), data.Length, Path.GetExtension(name)) : null;
            if (inner is null) { result.Add((name, data)); continue; }
            if (inner == "Blorb")   // story + the Blorb itself next to it, never unpacked again; without a story it stays as it is
            {
                var parts = Blorb(data, Path.GetFileNameWithoutExtension(name));
                if (parts.Count == 0) result.Add((name, data));
                foreach (var (n, d) in parts) result.Add((Path.Combine(Path.GetDirectoryName(name) ?? "", n), d));
                continue;
            }
            byte[]? Sibling(string n)
            {
                string? other = SiblingName(n) is { } s ? Path.Combine(Path.GetDirectoryName(name) ?? "", s) : null;
                var hit = files.FirstOrDefault(f => other is not null && Path.Combine(f.Name.Split('/', '\\')).Equals(Path.Combine(other.Split('/', '\\')), StringComparison.OrdinalIgnoreCase));
                if (hit.Data is null) return null;
                used.Add(hit.Name);
                return hit.Data;
            }
            // the only file (a disk in a zip) or a gzip stream: no extra folder level
            string dir = inner == "GZIP" || files.Count == 1 ? Path.GetDirectoryName(name) ?? "" : Path.Combine(Path.GetDirectoryName(name) ?? "", Path.GetFileNameWithoutExtension(name));
            foreach (var (n, d) in Expand(Unpack(inner, data, Path.GetFileName(name), Sibling), depth + 1)) result.Add((Path.Combine(dir, n), d));
        }
        return result;
    }

    /// <summary>Writes the files below <paramref name="dir"/>; returns the new games and the ones already in GAME.
    /// Writes nothing when all games found are there already (only companion files would be left).</summary>
    static (List<string> Games, List<string> Known) Store(List<(string Name, byte[] Data)> files, string dir, string gameDir, Dictionary<string, string> known)
    {
        string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
        var found = files.Select(f => (f.Name, f.Data, Kind: GameKind(f.Name, f.Data))).ToList();
        var games = new List<string>();
        var dups = new List<string>();
        var fresh = new HashSet<string>();
        foreach (var f in found.Where(f => f.Kind is not null))
            if (known.TryGetValue(f.Kind!.Key, out var at) && !fresh.Contains(f.Kind.Key)) dups.Add($"{at} ({f.Kind.Name})");
            else if (fresh.Add(f.Kind.Key)) known[f.Kind.Key] = "";
            else dups.Add($"{f.Name} ({f.Kind.Name})");   // twice in this image
        if (fresh.Count == 0) return (games, dups);
        int count = fresh.Count;
        var written = new HashSet<string>();
        foreach (var (name, data, kind) in found)
        {
            if (kind is not null && (!fresh.Contains(kind.Key) || !written.Add(kind.Key))) continue;   // already in GAME
            string rel = string.Join(Path.DirectorySeparatorChar, name.Split('/', '\\').Select(Safe));
            string path = Path.GetFullPath(Path.Combine(dir, rel));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;   // zip slip
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
            if (kind is null) continue;
            if (!GameLibrary.IsStoryFile(path))   // e.g. Level 9 "gamedata.dat": a copy Skald lists
            {
                path = Path.Combine(Path.GetDirectoryName(path)!, GameStem(path, dir, count) + kind.Ext);
                File.WriteAllBytes(path, data);
            }
            if (kind.Ext == ".l9" && Path.ChangeExtension(path, ".pic") is var pic && !File.Exists(pic)
                && LineGraphics(name, found.Select(f => f.Name)) is { } picName)
                File.WriteAllBytes(pic, found.First(f => f.Name == picName).Data);
            string relGame = Path.GetRelativePath(gameDir, path);
            known[kind.Key] = relGame;
            games.Add($"{relGame} ({kind.Name})");
        }
        return (games, dups);
    }

    /// <summary>Name of the listed copy: the image when it holds one game, the folder for generic names ("gamedata"
    /// of Level 9, "Story.Data" of Infocom's Amiga disks), else the file's own name.</summary>
    static string GameStem(string path, string dir, int games)
    {
        string own = Path.GetFileNameWithoutExtension(path);
        if (games == 1) return Path.GetFileName(dir);
        return own.Equals("gamedata", StringComparison.OrdinalIgnoreCase) || own.Equals("story", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(Path.GetDirectoryName(path)!) : own;
    }

    /// <summary>The Level 9 line-drawing file of a game in the same folder: "picture.dat" (Amiga) or a file with "pic"
    /// in its name; with several, the one ending in the same letter as the game (CPC: COMPLE6A + PIC4A).</summary>
    internal static string? LineGraphics(string game, IEnumerable<string> names)
    {
        string dir = Path.GetDirectoryName(game) ?? "";
        var pics = names.Where(n => (Path.GetDirectoryName(n) ?? "") == dir && n != game
                                    && Path.GetFileName(n).Contains("pic", StringComparison.OrdinalIgnoreCase)).ToList();
        if (pics.Count <= 1) return pics.FirstOrDefault();
        char last = char.ToUpperInvariant(Path.GetFileNameWithoutExtension(game)[^1]);
        return pics.FirstOrDefault(p => char.ToUpperInvariant(Path.GetFileNameWithoutExtension(p)[^1]) == last);
    }

    /// <summary>The game format of a file and the key that tells games apart, or null.</summary>
    static Game? GameKind(string name, byte[] d)
    {
        if (MagneticMachine.IsMagneticStory(d)) return new("Magnetic Scrolls", ".mag", Sha(d));
        if (TadsMachine.IsT3Story(d)) return new("TADS 3", ".t3", Sha(d));
        if (Skald.Hugo.HugoImage.Load(d).IsOk) return new($"Hugo {d[0] / 10}.{d[0] % 10}", ".hex", Sha(d));
        if (ZVersion(d) is int v)   // the same release and serial on another platform is the same game
            return new($"Z-Machine V{v} r{d[2] << 8 | d[3]} {Encoding.ASCII.GetString(d, 0x12, 6)}", ".z" + v,
                       $"Z{v} r{d[2] << 8 | d[3]} {Encoding.ASCII.GetString(d, 0x12, 6)} {d[0x1C]:X2}{d[0x1D]:X2}");
        // later parts of a multi-part game start from gamedat1.dat, not on their own
        if (Regex.IsMatch(Path.GetFileName(name), @"^gamedat[2-9]\.dat$", RegexOptions.IgnoreCase)) return null;
        if (d.Length <= 2 << 20 && Level9Interpreter.FindGame(d) is int l9) return new($"Level 9 V{l9}", ".l9", Sha(d));
        return null;
    }

    static string Sha(byte[] d) => Convert.ToHexString(SHA256.HashData(d));

    /// <summary>Z-Machine version 3-6 or 8 when the header's length and checksum fit the data, else null.</summary>
    internal static int? ZVersion(byte[] d) => d.Length >= 64 && ZLength(d, 0) is int len && len <= d.Length && ZSum(d, 0x40, len) == ZChecksum(d, 0) ? d[0] : null;

    /// <summary>Story length from a plausible Z-Machine header at <paramref name="o"/> (version 3-6/8, serial of
    /// digits, tables inside the story), else null.</summary>
    static int? ZLength(byte[] d, int o)
    {
        if (o + 64 > d.Length || d[o] is not (3 or 4 or 5 or 6 or 8)) return null;
        for (int i = 0x12; i < 0x18; i++) if (d[o + i] is < (byte)'0' or > (byte)'9') return null;
        int W(int i) => d[o + i] << 8 | d[o + i + 1];
        int len = W(0x1A) * (d[o] == 3 ? 2 : d[o] <= 5 ? 4 : 8);
        if (len <= 64 || W(0x0E) < 64 || W(0x0E) >= len || W(0x08) >= len || W(0x0A) >= len || W(0x0C) >= len || W(0x04) > len) return null;
        return len;
    }

    static int ZChecksum(byte[] d, int o) => d[o + 0x1C] << 8 | d[o + 0x1D];

    static int ZSum(byte[] d, int from, int to)
    {
        int sum = 0;
        for (int i = from; i < to; i++) sum += d[i];
        return sum & 0xFFFF;
    }

    /// <summary>A Z-Machine story stored without a file system (Infocom disks): a header at a 128-byte step whose
    /// length and checksum fit; if the story goes on on the second side, side 1 holds whole 256-byte pages of it and
    /// side 2 the rest from its start (the split is found by the checksum).</summary>
    internal static byte[]? RawStory(byte[] s, byte[]? next)
    {
        for (int o = 0; o + 64 <= s.Length; o += 128)
        {
            if (ZLength(s, o) is not int len) continue;
            int chk = ZChecksum(s, o);
            if (o + len <= s.Length && ZSum(s, o + 0x40, o + len) == chk) return s[o..(o + len)];
            if (next is null) continue;
            // shortcut: the first split whose checksum fits wins (a wrong one has a chance of about 1/65536 per page)
            var prefix = new int[next.Length + 1];
            for (int i = 0; i < next.Length; i++) prefix[i + 1] = prefix[i] + next[i];
            int sumA = 0, a = o + 0x40;
            for (int k = 1; o + k * 256 <= s.Length; k++)
            {
                for (; a < o + k * 256; a++) sumA += s[a];
                int rest = len - k * 256;
                if (rest < 0) break;
                if (rest <= next.Length && ((sumA + prefix[rest]) & 0xFFFF) == chk)
                    return [.. s.AsSpan(o, k * 256), .. next.AsSpan(0, rest)];
            }
        }
        return null;
    }

    /// <summary>Infocom's C64 story layout: 17 sectors per track from track 1, track 17 left out, on track 18 the
    /// sectors after directory and BAM (2-18). Checked with Infidel and Leather Goddesses of Phobos.</summary>
    static byte[] InfocomC64(byte[] img)
    {
        var o = new MemoryStream();
        for (int t = 1; t <= 35; t++)
        {
            if (t == 17) continue;
            int start = D64Offset(t, t == 18 ? 2 : 0);
            o.Write(img, start, Math.Min(17 * 256, img.Length - start));
        }
        return o.ToArray();
    }

    /// <summary>Apple II .dsk/.do images are in DOS 3.3 order; Infocom reads the physical sectors 0-15 of each track.</summary>
    static byte[] ApplePhysical(byte[] img)
    {
        int[] dos = [0, 13, 11, 9, 7, 5, 3, 1, 14, 12, 10, 8, 6, 4, 2, 15];   // physical sector p is DOS sector dos[p]
        var o = new byte[img.Length];
        for (int t = 0; t < img.Length / 4096; t++)
            for (int p = 0; p < 16; p++)
                Array.Copy(img, t * 4096 + dos[p] * 256, o, t * 4096 + p * 256, 256);
        return o;
    }

    /// <summary>A file or folder name that is safe on every system ("..", separators and invalid characters replaced).</summary>
    static string Safe(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.Trim()) sb.Append(c < ' ' || "<>:\"/\\|?*".Contains(c) ? '_' : c);
        string s = sb.ToString().TrimEnd('.', ' ');
        return s.Length == 0 ? "_" : s;
    }

    // ---- containers ----

    static List<(string, byte[])> Zip(byte[] d)
    {
        var list = new List<(string, byte[])>();
        using var zip = new ZipArchive(new MemoryStream(d), ZipArchiveMode.Read);
        foreach (var e in zip.Entries)
        {
            if (e.FullName.EndsWith('/') || e.Length == 0 || GameLibrary.InIgnoredFolder(e.FullName)) continue;
            if (e.Length > MaxFile) throw new InvalidDataException($"{e.FullName}: file too large");
            var ms = new MemoryStream();
            using (var s = e.Open()) s.CopyTo(ms);
            list.Add((e.FullName, ms.ToArray()));
        }
        return list;
    }

    static byte[] Gunzip(byte[] d)
    {
        using var gz = new GZipStream(new MemoryStream(d), CompressionMode.Decompress);
        var ms = new MemoryStream();
        var buf = new byte[81920];
        for (int n; (n = gz.Read(buf)) > 0; )
        {
            ms.Write(buf, 0, n);
            if (ms.Length > MaxFile) throw new InvalidDataException("file too large");
        }
        return ms.ToArray();
    }

    /// <summary>Amiga OFS/FFS: root block in the middle of the disk, hash tables of file and directory headers.</summary>
    static List<(string, byte[])> Adf(byte[] img)
    {
        const int BS = 512;
        bool ffs = (img[3] & 1) != 0;
        var list = new List<(string, byte[])>();
        var seen = new HashSet<long>();
        uint L(long off) => (uint)(img[off] << 24 | img[off + 1] << 16 | img[off + 2] << 8 | img[off + 3]);
        void Walk(long dirBlock, string path)
        {
            for (int i = 0; i < 72; i++)
                for (long h = L(dirBlock * BS + 24 + i * 4); h != 0; h = L(h * BS + BS - 16))
                {
                    if (!seen.Add(h)) throw new InvalidDataException("ADF: loop in the directory");
                    long o = h * BS;
                    string name = Encoding.Latin1.GetString(img, (int)o + BS - 79, img[o + BS - 80]);
                    int type = (int)L(o + BS - 4);
                    if (type == 2) Walk(h, path + name + "/");
                    else if (type == -3)
                    {
                        int size = (int)L(o + BS - 188);
                        var data = new MemoryStream();
                        for (long fh = o; ; )
                        {
                            int count = (int)L(fh + 8);
                            for (int k = 0; k < count; k++)
                            {
                                long db = L(fh + BS - 204 - k * 4) * BS;
                                if (ffs) data.Write(img, (int)db, BS);
                                else data.Write(img, (int)db + 24, (int)L(db + 12));
                            }
                            long ext = L(fh + BS - 8);
                            if (ext == 0 || data.Length >= size) break;
                            if (!seen.Add(ext)) throw new InvalidDataException("ADF: loop in a file");
                            fh = ext * BS;
                        }
                        list.Add((path + name, data.GetBuffer().AsSpan(0, (int)Math.Min(size, data.Length)).ToArray()));
                    }
                }
        }
        Walk(img.Length / BS / 2, "");
        return list;
    }

    static int D64Offset(int t, int s)
    {
        int n = 0;
        for (int i = 1; i < t; i++) n += i <= 17 ? 21 : i <= 24 ? 19 : i <= 30 ? 18 : 17;
        return (n + s) * 256;
    }

    /// <summary>C64 1541: directory chain from track 18 sector 1, files as sector chains.</summary>
    static List<(string, byte[])> D64(byte[] img)
    {
        var list = new List<(string, byte[])>();
        var seen = new HashSet<int>();
        for (int t = 18, s = 1; t != 0; )
        {
            int b = D64Offset(t, s);
            if (!seen.Add(b)) break;
            for (int e = 0; e < 8; e++)
            {
                int d = b + e * 32, type = img[d + 2] & 7;
                if (type is 0 or > 4) continue;
                var data = new MemoryStream();
                var chain = new HashSet<int>();
                for (int ft = img[d + 3], fs = img[d + 4]; ft != 0; )
                {
                    int o = D64Offset(ft, fs);
                    if (!chain.Add(o)) break;
                    if (img[o] == 0) { data.Write(img, o + 2, Math.Max(0, img[o + 1] - 1)); break; }
                    data.Write(img, o + 2, 254);
                    (ft, fs) = (img[o], img[o + 1]);
                }
                string name = Encoding.Latin1.GetString(img, d + 5, 16).TrimEnd('\xa0');
                list.Add((name + "." + new[] { "del", "seq", "prg", "usr", "rel" }[type], data.ToArray()));
            }
            (t, s) = (img[b], img[b + 1]);
        }
        return list;
    }

    /// <summary>The sectors of each track of an Amstrad CPC DSK (standard or extended), by sector ID.</summary>
    static List<Dictionary<int, byte[]>> CpcSectors(byte[] img)
    {
        bool extended = img[0] == 'E';
        int tracks = img[0x30] * img[0x31], pos = 0x100;
        var trs = new List<Dictionary<int, byte[]>>();
        for (int t = 0; t < tracks; t++)
        {
            int size = extended ? img[0x34 + t] * 256 : img[0x32] | img[0x33] << 8;
            var secs = new Dictionary<int, byte[]>();
            if (size > 0)
            {
                int p = pos + 0x100;
                for (int i = 0; i < img[pos + 0x15]; i++)
                {
                    int si = pos + 0x18 + i * 8;
                    int ss = extended ? img[si + 6] | img[si + 7] << 8 : 128 << img[si + 3];
                    secs[img[si + 2]] = img.AsSpan(p, ss).ToArray();
                    p += ss;
                }
            }
            trs.Add(secs);
            pos += size;
        }
        return trs;
    }

    /// <summary>Amstrad CPC DSK files (AMSDOS data or system format); AMSDOS headers removed. Disks with another
    /// layout (Infocom's own format) give no files; their story is found by the raw search.</summary>
    static List<(string, byte[])> CpcDsk(byte[] img)
    {
        var trs = CpcSectors(img);
        if (trs.Count == 0 || trs[0].Count == 0) return [];
        int minId = trs[0].Keys.Min();
        if (minId is not (0xC1 or 0x41)) return [];
        bool dataFormat = minId == 0xC1;
        int firstTrack = dataFormat ? 0 : 2, firstId = minId;
        byte[] Sector(int n) => trs[firstTrack + n / 9][firstId + n % 9];
        byte[] Block(int n) => [.. Sector(n * 2), .. Sector(n * 2 + 1)];
        byte[] dir = [.. Block(0), .. Block(1)];
        var files = new Dictionary<(int User, string Name), List<(int Extent, int Records, byte[] Blocks)>>();
        for (int e = 0; e < 64; e++)
        {
            int d = e * 32;
            if (dir[d] == 0xE5 || dir[d] > 15) continue;
            string name = Encoding.Latin1.GetString(dir, d + 1, 8).TrimEnd() + "." + new string(dir.AsSpan(d + 9, 3).ToArray().Select(c => (char)(c & 0x7f)).ToArray()).TrimEnd();
            var key = ((int)dir[d], name);
            if (!files.TryGetValue(key, out var exts)) files[key] = exts = [];
            exts.Add((dir[d + 12], dir[d + 15], dir.AsSpan(d + 16, 16).ToArray().Where(b => b != 0).ToArray()));
        }
        var list = new List<(string, byte[])>();
        foreach (var ((_, name), exts) in files)
        {
            var data = new List<byte>();
            foreach (var (_, records, blocks) in exts.OrderBy(x => x.Extent))
                data.AddRange(blocks.SelectMany(b => Block(b)).Take(records * 128));
            byte[] bytes = [.. data];
            if (bytes.Length >= 128 && (bytes.Take(67).Sum(b => b) & 0xFFFF) == (bytes[67] | bytes[68] << 8))
            {
                int length = bytes[64] | bytes[65] << 8 | bytes[66] << 16;
                bytes = bytes.AsSpan(128, Math.Min(length, bytes.Length - 128)).ToArray();
            }
            list.Add((name, bytes));
        }
        return list;
    }

    /// <summary>BBC Micro Acorn DFS (single sided .ssd): catalogue in sectors 0 and 1, files stored in one piece.</summary>
    static List<(string, byte[])> Dfs(byte[] img)
    {
        // shortcut: double sided .dsd (sides interleaved per track) is not read, add when a game needs it
        var list = new List<(string, byte[])>();
        int count = img[0x105] / 8;
        for (int i = 1; i <= count; i++)
        {
            int n = i * 8, m = 0x100 + i * 8, mix = img[m + 6];
            string name = Encoding.Latin1.GetString(img, n, 7).TrimEnd(' ', '\0');
            char dir = (char)(img[n + 7] & 0x7f);
            int length = img[m + 4] | img[m + 5] << 8 | (mix >> 4 & 3) << 16;
            int start = (img[m + 7] | (mix & 3) << 8) * 256;
            list.Add((dir == '$' ? name : dir + "." + name, img.AsSpan(start, Math.Min(length, img.Length - start)).ToArray()));
        }
        return list;
    }
}
