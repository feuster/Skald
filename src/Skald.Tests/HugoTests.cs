using Skald.Hugo;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

public sealed class HugoTests(ITestOutputHelper output)
{
    /// <summary>Plays a game with scripted lines until the input runs out; returns the text.</summary>
    static string Play(string storyPath, IEnumerable<string> lines, int keys = 0)
    {
        var io = new MockIO { EndWhenInputEmpty = true };
        foreach (var line in lines) io.EnqueueLine(line);
        for (int i = 0; i < keys; i++) io.EnqueueChar('\n');
        return Run(storyPath, io);
    }

    static string Run(string storyPath, MockIO io)
    {
        var save = Path.Combine(Path.GetTempPath(), "skald-hugo-" + Guid.NewGuid().ToString("N"));
        var m = new HugoMachine(io, storyPath, save) { OnSavePrompt = _ => "slot", OnRestorePrompt = _ => "slot" };
        try
        {
            var boot = m.Boot(File.ReadAllBytes(storyPath));
            if (!boot.IsOk) return "BOOT: " + boot.Error;
            for (int i = 0; i < 2000; i++)
            {
                var step = m.Step();
                if (!step.IsOk) return io.Output + "\nERROR: " + step.Error;
                if (!step.Value) break;
            }
            return io.Output;
        }
        finally { if (Directory.Exists(save)) Directory.Delete(save, true); }
    }

    /// <summary>Own test game (Hugo/skaldtest.hug); the expected lines are what the Hugo 3.1 engine prints.</summary>
    static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Hugo", "skaldtest.hex");

    [Fact]
    public void TestGame_MatchesTheReferenceEngine()
    {
        var text = Play(Fixture, ["look", "take brass lamp and coin", "drop lamp", "count 5", "say \"hello there\"",
            "drop coin", "me, look", "xyzzy", "take coin.look", "stop"]);

        foreach (var expected in new[]
        {
            "-3 -5536 0 9\n8 1 42\npre 6 1\n8\nsquares 30 length 5\ntwo or three\n", "You (0)\nBrass lamp (3)\nGold coin (1)\n1 0 3 1\nbrass lamp \"quoted\" x y",
            "You see: brass lamp gold coin.", "\n\n>",   // a blank line before each prompt
            "You can't use the word \"and\".", "The lamp resists.", "Score 5", "You say \"hello there\".",
            "gold coin: dropped.", "Better start with a verb.", "You can't use the word \"xyzzy\".", "You don't have that.",
        })
            Assert.Contains(expected, text);
        Assert.DoesNotContain("ERROR", text);
    }

    [Fact]
    public void TestGame_AllAndWordsWithoutObject()
    {
        var text = Play(Fixture, ["take all", "shelve", "drop all", "take ghost", "lay all", "stop"]);

        Assert.Contains("Nothing to take.", text);                  // "all held" with empty hands
        Assert.Contains("The lamp resists.", text);                 // "all": the lamp ...
        Assert.DoesNotContain("coin: dropped.", text);              // ... without what is in it
        Assert.Contains("That doesn't make any sense.", text);      // "ghost" is a word, but no object's
        Assert.Contains("You can't lay multiple objects.", text);    // the earlier single-object line wins over "multi"
    }

    [Fact]
    public void TestGame_SaveRestoreAndUndo()
    {
        var text = Play(Fixture, ["keep", "count 5", "load", "count 2", "oops2", "count 1", "stop"]);

        Assert.Contains("Saved.", text);
        Assert.Contains("Loaded.", text);
        Assert.Contains("Undone.", text);
        Assert.Equal(["Score 5", "Score 2", "Score 1"], text.Split('\n').Where(l => l.Contains("Score")).Select(l => l.TrimStart('>')));
    }

    [Fact]
    public void TestGame_TurnsPassOnlyAfterSuccess_AndEndOfGameUndoReturns()
    {
        var text = Play(Fixture, ["turns", "count 1", "fail", "turns", "die", "turns", "stop"]);

        Assert.Contains("list 789", text);
        var seen = text.Split('\n').Where(l => l.Contains("elapsed")).Select(l => l.TrimStart('>')).ToList();
        Assert.Equal(["elapsed 1", "elapsed 2"], seen.Take(2));
        Assert.Contains("You died.\nBack again.", text);
    }

    [Fact]
    public void RepositoryGames_TimedEventsKeepTime()
    {
        if (RepositoryHugo() is not { } folder) return;
        var game = Path.Combine(folder, "memory.hex");

        // a daemon (in_scope through FindObject) whose times are set up with a list assignment: the sun rises on the third turn
        Assert.DoesNotContain("The sun has risen", Play(game, ["x me", "inventory"], keys: 1));
        Assert.Contains("The sun has risen", Play(game, ["x me", "inventory", "north"], keys: 1));
    }

    /// <summary>GAME\Hugo of the repository; null without it (then those tests do nothing).</summary>
    static string? RepositoryHugo()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "GAME", "Hugo"))) return Path.Combine(dir.FullName, "GAME", "Hugo");
        return null;
    }

    [Fact]
    public void Windows_TextStartsBelowTheLowestWindowUntilWindowZero()
    {
        var io = new MockIO { EndWhenInputEmpty = true };
        io.EnqueueLine("frames");
        Run(Fixture, io);
        Assert.Equal(10, io.SplitLines);   // the later one-line window does not move the text up

        io = new MockIO { EndWhenInputEmpty = true };
        io.EnqueueLine("frames");
        io.EnqueueLine("unframe");
        Run(Fixture, io);
        Assert.Equal(0, io.SplitLines);
    }

    [Fact]
    public void TrackerMusic_IsRecognised()
    {
        if (RepositoryHugo() is not { } folder) return;
        using var file = File.OpenRead(Path.Combine(folder, "DragonHunt", "DMUSIC"));
        var data = HugoResources.Find(file, "crystal");
        Assert.NotNull(data);
        var wav = Skald.Sound.TrackerSynth.ToWav(data!);
        Assert.NotNull(wav);
        Assert.InRange((wav!.Length - 44) / 44100.0, 5, 600);   // seconds: 22050 Hz, 16 bit
    }

    [Fact]
    public void DamagedFiles_AreRejectedNotCrashing()
    {
        var good = File.ReadAllBytes(Fixture);
        var random = new Random(1);
        for (int i = 0; i < 300; i++)
        {
            var data = (byte[])good.Clone();
            for (int n = 0; n < 8; n++) data[random.Next(0x40, data.Length)] = (byte)random.Next(256);
            var file = Path.GetTempFileName();
            File.WriteAllBytes(file, i % 10 == 0 ? data[..random.Next(data.Length)] : data);
            try { Play(file, ["look", "take coin", "count 3", "oops2", "stop"]); }   // must return, not throw
            finally { File.Delete(file); }
        }
    }

    /// <summary>The redistributable games in GAME\Hugo must start and take commands; skipped without GAME.</summary>
    [Theory]
    [InlineData("memory.hex", "Persistence of Memory", "license", "FREEWARE GENERAL PUBLIC LICENSE")]
    [InlineData("DragonHunt/dragon.hex", "Dragon", "inventory", "")]
    public void RepositoryGames_Play(string game, string title, string command, string answer)
    {
        var file = Enumerable.Range(0, 8).Select(up => Path.Combine(AppContext.BaseDirectory, string.Concat(Enumerable.Repeat("../", up)), "GAME", "Hugo", game))
            .FirstOrDefault(File.Exists);
        if (file is null) return;

        var text = Play(file, [command, "look"], keys: 1);

        Assert.Contains(title, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(answer, text);
        Assert.DoesNotContain("ERROR", text);
    }

    /// <summary>Format 2.2 (before the two-byte string length and the window arguments); skipped without the local game.</summary>
    [Fact]
    public void OldFormat22_Plays()
    {
        var file = Enumerable.Range(0, 8).Select(up => Path.Combine(AppContext.BaseDirectory, string.Concat(Enumerable.Repeat("../", up)), "GAME", "HugoLocal", "colossal.hex"))
            .FirstOrDefault(File.Exists);
        if (file is null) return;

        var text = Play(file, ["e", "take all", "w", "s", "s", "s", "unlock grate with keys"]);

        Assert.Contains("set of keys:  Taken.", text);
        Assert.Contains("Unlocked.", text);
        Assert.Matches("At End Of Road +36 / ", text);   // the status line pads up to the score
        Assert.DoesNotContain("ERROR", text);
    }

    /// <summary>A hand-made AVI: one Cinepak picture of one colour, then an empty chunk that repeats it.</summary>
    [Fact]
    public void CinepakVideo_Decodes()
    {
        static byte[] Chunk(string id, params byte[][] parts)
        {
            var body = parts.SelectMany(p => p).ToArray();
            return [.. System.Text.Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(body.Length), .. body, .. new byte[body.Length & 1]];
        }
        var strh = new byte[56];
        "vids"u8.CopyTo(strh);
        BitConverter.GetBytes(1).CopyTo(strh, 20);
        BitConverter.GetBytes(10).CopyTo(strh, 24);   // 10 pictures a second
        var strf = new byte[40];
        BitConverter.GetBytes(4).CopyTo(strf, 4);
        BitConverter.GetBytes(4).CopyTo(strf, 8);
        "cvid"u8.CopyTo(strf.AsSpan(16));
        byte[] frame =
        [
            0, 0, 0, 37,  0, 4,  0, 4,  0, 1,                      // frame header, one strip
            0x10, 0, 0, 27,  0, 0, 0, 0, 0, 4, 0, 4,               // strip: 4x4
            0x22, 0, 0, 10,  100, 100, 100, 100, 0, 10,            // V1 book: one entry, V = 10
            0x32, 0, 0, 5,  0,                                     // the one block uses it
        ];
        var avi = Chunk("RIFF", "AVI "u8.ToArray(),
            Chunk("LIST", "strl"u8.ToArray(), Chunk("strh", strh), Chunk("strf", strf)),
            Chunk("LIST", "movi"u8.ToArray(), Chunk("00dc", frame), Chunk("00dc")));

        var clip = Skald.Sound.CinepakAvi.Open(avi)!;
        var pictures = clip.Frames(10).ToList();

        Assert.Equal(2, pictures.Count);
        Assert.All(pictures, p => Assert.Equal((120, 90, 100, 255), ((int, int, int, int))p.GetPixel(3, 3)));
        Assert.Null(Skald.Sound.CinepakAvi.Open(avi[..40]));
    }

    [Fact]
    public void Sweep()
    {
        var folder = Environment.GetEnvironmentVariable("HUGO_DIR");
        if (folder is null) return;
        var commands = (Environment.GetEnvironmentVariable("HUGO_CMDS") ?? "look").Split(";;");
        var report = new System.Text.StringBuilder();
        foreach (var file in Directory.EnumerateFiles(folder, "*.hex", SearchOption.AllDirectories).Order())
        {
            File.AppendAllText(Environment.GetEnvironmentVariable("HUGO_OUT") + ".progress", Path.GetFileName(file) + "\n");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var text = Play(file, commands, keys: 5);
            File.WriteAllText(Path.ChangeExtension(Environment.GetEnvironmentVariable("HUGO_OUT")!, Path.GetFileNameWithoutExtension(file) + ".txt"), text);
            var bad = text.Split('\n').FirstOrDefault(l => l.StartsWith("ERROR") || l.StartsWith("BOOT"));
            report.AppendLine($"{Path.GetFileName(file),-20} {text.Length,7} {watch.ElapsedMilliseconds,6}ms {bad}");
        }
        File.WriteAllText(Environment.GetEnvironmentVariable("HUGO_OUT")!, report.ToString());
    }

    [Fact]
    public void Dump()
    {
        var game = Environment.GetEnvironmentVariable("HUGO_GAME");
        if (game is null) return;
        var commands = (Environment.GetEnvironmentVariable("HUGO_CMDS") ?? "look").Split(";;");
        var text = Play(game, commands);
        if (Environment.GetEnvironmentVariable("HUGO_OUT") is { } file) File.WriteAllText(file, text);
        output.WriteLine(text);
    }
}
