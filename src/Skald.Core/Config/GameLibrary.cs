namespace Skald.Config;

/// <summary>
/// Story files in the GAME folder (and all its subfolders). A game id is the path below GAME without
/// extension, with '/' separators (e.g. "zork1", "Infocom/zork1", "MagneticScrolls/pawnall/pawn").
/// Companion files (.blb, .gfx, .hnt, .snd, .png) sit next to the story file and share its name.
/// </summary>
public static class GameLibrary
{
    /// <summary>Story extensions, preferred first when several files share a base name (zork1.z1 + zork1.z3 -> z3).</summary>
    public static readonly string[] StoryExtensions = [".mag", ".t3", ".z8", ".z6", ".z5", ".z4", ".z3", ".z2", ".z1", ".l9", ".sna", ".zblorb", ".ulx", ".gblorb", ".hex"];   // .hex: Hugo (the engine checks the header)

    /// <summary>Story file without a story extension: first part of the Level 9 PC releases (same as Level9Machine.MultiPartFirstFile).</summary>
    const string Level9MultiPart = "gamedat1.dat";

    public static bool IsStoryFile(string path) =>
        StoryExtensions.Contains(Path.GetExtension(path).ToLowerInvariant())
        || Path.GetFileName(path).Equals(Level9MultiPart, StringComparison.OrdinalIgnoreCase)
        || IsScottFile(path);

    /// <summary>Scott Adams (ScottFree) databases share ".dat" with many other files, so the content decides:
    /// it starts with twelve numbers, the header, followed by more numbers.</summary>
    public static bool IsScottFile(string path)
    {
        if (!path.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var file = File.OpenRead(path);
            var head = new byte[512];
            int length = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var tokens = System.Text.Encoding.Latin1.GetString(head, 0, length).Split([' ', '\t', '\r', '\n'], 20, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 20) return false;
            var h = new int[19];
            for (int i = 0; i < h.Length; i++)
                if (!int.TryParse(tokens[i], out h[i])) return false;
            // last index of items, actions, words and rooms; start room, word length, messages, treasure room
            return h[1] is > 0 and < 4000 && h[2] is > 0 and < 4000 && h[3] is > 0 and < 4000 && h[4] is > 0 and < 4000
                && h[6] >= 0 && h[6] <= h[4] && h[8] is > 0 and <= 16 && h[10] is > 0 and < 4000 && h[11] >= 0 && h[11] <= h[4];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>True when a folder of the relative path is "__MACOSX" (macOS metadata in zips) or starts with '.'
    /// (hidden folders such as .git); such folders are never searched for games.</summary>
    public static bool InIgnoredFolder(string relativePath)
    {
        var parts = relativePath.Split('/', '\\');
        return parts[..^1].Any(p => p.StartsWith('.') && p is not ("." or "..") || p.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>All story files below <paramref name="gameDir"/> (not in ignored folders), sorted by relative path;
    /// empty when the folder is missing.</summary>
    public static IReadOnlyList<string> FindStoryFiles(string gameDir)
    {
        if (!Directory.Exists(gameDir)) return [];
        var all = Directory.GetFiles(gameDir, "*.*", SearchOption.AllDirectories)
            .Where(f => IsStoryFile(f) && !InIgnoredFolder(Path.GetRelativePath(gameDir, f)))
            .ToList();
        // a .zblorb next to its own unpacked story (game.z5 + game.blb) is the same game: list it once
        var plain = all.Where(f => !IsBlorbStory(f)).Select(f => Path.ChangeExtension(f, null)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(f => !IsBlorbStory(f) || !plain.Contains(Path.ChangeExtension(f, null)))
            .OrderBy(f => Path.GetRelativePath(gameDir, f), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Blorb that carries its own story (.zblorb Z-Machine, .gblorb Glulx).</summary>
    public static bool IsBlorbStory(string path) => Path.GetExtension(path).ToLowerInvariant() is ".zblorb" or ".gblorb";

    /// <summary>Resource Blorb of a story: the .zblorb itself, else the ".blb" next to the story file.</summary>
    public static string BlorbPath(string storyPath) => IsBlorbStory(storyPath) ? storyPath : Path.ChangeExtension(storyPath, ".blb");

    /// <summary>Game id of a story file below <paramref name="gameDir"/>.</summary>
    public static string GameId(string gameDir, string storyPath) =>
        Path.ChangeExtension(Path.GetRelativePath(gameDir, storyPath), null).Replace('\\', '/');

    /// <summary>Distinct game ids (web game list).</summary>
    public static IReadOnlyList<string> FindGameIds(string gameDir) =>
        FindStoryFiles(gameDir).Select(f => GameId(gameDir, f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Story file for a game id, or null when missing or outside GAME (path traversal).</summary>
    public static string? ResolveStory(string gameDir, string gameId)
    {
        foreach (var ext in StoryExtensions)
            if (InsideGameDir(gameDir, gameId + ext) is { } p && File.Exists(p)) return p;
        // gamedat1.dat: real file name, in any case (PC disks have GAMEDAT1.DAT)
        return InsideGameDir(gameDir, gameId + ".dat") is { } d && Path.GetDirectoryName(d) is { } dir && Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir).FirstOrDefault(f => IsStoryFile(f) && string.Equals(f, d, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>Companion file (e.g. ".png" title picture) for a game id, or null when missing or outside GAME.</summary>
    public static string? ResolveCompanion(string gameDir, string gameId, string extension) =>
        InsideGameDir(gameDir, gameId + extension) is { } p && File.Exists(p) ? p : null;

    static string? InsideGameDir(string gameDir, string relative)
    {
        var root = Path.GetFullPath(gameDir);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        return full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
