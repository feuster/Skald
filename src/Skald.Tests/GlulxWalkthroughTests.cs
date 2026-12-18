using Skald.Glulx;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Glulx games (Inform 7 .gblorb in GAME\Inform7) played with command files (Walkthroughs\*_Commands.txt, '#' = comment) through
/// GlulxMachine, fixed random seed; the transcript must contain the expected passages and no VM error. Skipped without GAME.
/// Diagnose: GLULX_GAME (path relative to GAME\Inform7), GLULX_CMDS (command file), GLULX_OUT (transcript file) with the Dump test.
/// </summary>
[Collection(nameof(ZorkZeroWalkthroughTests))]   // SKALD_RANDOM_SEED is process-wide -> serial with the other walkthroughs
public sealed class GlulxWalkthroughTests(ITestOutputHelper output)
{
    static string? Game(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            foreach (var sub in new[] { "Inform7", "Glulx", Path.Combine("Glulx", "UnitTests") })
            {
                var c = Path.Combine(dir.FullName, "GAME", sub, name);
                if (File.Exists(c)) return c;
            }
        }
        return null;
    }

    /// <summary>Glk selectors called during the last <see cref="Play"/> with their counts (diagnosis: which Glk features a game uses).</summary>
    static readonly Dictionary<uint, int> Sels = [];
    static readonly HashSet<string> Hints = [];
    static List<string>? Log;

    static async Task<string?> Play(string game, string[] commands, string keys = "", List<byte[]>? pictures = null)
    {
        if (Game(game) is not { } path) return null;
        var io = new MockIO { EndWhenInputEmpty = true };
        foreach (var l in commands) io.EnqueueLine(l);
        foreach (var k in keys) io.EnqueueChar(k);
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        Sels.Clear(); Hints.Clear();
        var dir = Directory.CreateTempSubdirectory("skald-gx");
        try
        {
            var m = new GlulxMachine(io, path, dir.FullName) { Trace = (sel, a) => { Sels[sel] = Sels.GetValueOrDefault(sel) + 1; if (sel == 0xB0) Hints.Add($"{a[0]},{a[1]},{a[2]}={a[3]:X}"); if (Log is not null && sel is 0x23 or 0x24 or 0x25 or 0x26 or 0x2A or 0x2B or 0xD0 or 0xD2 or 0xC0 && Log.Count < 600) Log.Add($"{sel:X}({string.Join(",", a.Select(x => x.ToString("X")))})"); }, OnPicture = pictures is null ? null : pictures.Add };
            Assert.True(m.Boot(BlorbResourceMap.ExtractStory(File.ReadAllBytes(path)) ?? File.ReadAllBytes(path)).IsOk);
            var run = Task.Run(m.Step);
            Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromMinutes(4))) == run, "did not come back:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
            Assert.True((await run).IsOk, (await run).Error);
        }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); dir.Delete(true); }
        return io.Output;
    }

    static string[] Commands(string file) =>
        [.. File.ReadAllLines(StarcrossWalkthroughTests.Find(file)!).Where(l => !l.StartsWith('#')).Select(l => l.TrimEnd())];

    [Fact]
    public async Task Superluminal_LandsTalksAndReadsTheLogs()
    {
        if (await Play("Superluminal_Vagrant_Twin.gblorb", Commands("Superluminal_Commands.txt")) is not { } t) return;
        Assert.Contains("Surface of Boony", t);
        Assert.Contains("My name's Aurea", t);                    // talk to woman
        Assert.Contains("ZF-SERIES STARSHIP FLIGHT MANUAL", t);
        Assert.Contains("You're already at Boony.", t);           // jump to the world we are at
        Assert.Contains("2/5 fusion cells charged.", t);
        Assert.Contains("Credits: 0k", t);                        // status line
    }

    [Fact]
    public async Task CounterfeitMonkey_IntroductionAndAWalkThroughAtlantis()
    {
        if (await Play("CounterfeitMonkey-11.gblorb", Commands("CounterfeitMonkey_Commands.txt"), " ") is not { } t) return;
        Assert.Contains("Counterfeit Monkey", t);
        Assert.Contains("Sigil Street", t);
        Assert.Contains("Ampersand Bend", t);
        Assert.Contains("So far you are without points.", t);
    }

    /// <summary>
    /// Andrew Plotkin's Glulx unit-test games (https://www.eblong.com/zarf/glulx/, GAME\\Glulx\\UnitTests, not part of the repository) check themselves:
    /// Unicode case mapping and normalisation, resource streams, an autorestore save read from a resource, external files, discarded undo states.
    /// </summary>
    [Theory]
    [InlineData("unicasetest.ulx", "all|quit", "All tests okay")]
    [InlineData("resstreamtest.gblorb", "quit", "All tests passed")]
    [InlineData("startsavetest.gblorb", "quit", "restored successfully")]
    [InlineData("externalfile.ulx", "quit", "All tests passed")]
    [InlineData("extbinaryfile.ulx", "quit", "All tests passed")]
    [InlineData("discardundotest.ulx", "quit", "All tests passed")]
    [InlineData("windowtest.ulx", "open bottom grid 3|windows|close|quit", "stream: no stream")]   // lists the pair window too: it has no stream
    public async Task UnitTestGame_ChecksItself(string game, string commands, string expected)
    {
        var text = await Play(game, commands.Split('|'));
        if (text is null) return;
        Assert.Contains(expected, text);
        Assert.DoesNotContain("FAILED", text);
        Assert.DoesNotContain("not support", text);
    }

    [Fact]
    public async Task CounterfeitMonkey_DrawsItsMapInAGraphicsWindow()
    {
        List<byte[]> pictures = [];
        if (await Play("CounterfeitMonkey-11.gblorb", Commands("CounterfeitMonkey_Commands.txt"), " ", pictures) is null) return;
        Assert.NotEmpty(pictures);
        Assert.All(pictures, p => Assert.True(p is [0x89, (byte)'P', ..] or [0xFF, 0xD8, ..]));
        Assert.NotNull(Skald.Sound.ImageDecoder.Decode(pictures[^1]));
    }

    [Fact]
    public async Task BlueLacuna_PrologueChoicesLeadToChapterOne()
    {
        if (await Play("BlueLacuna.gblorb", Commands("BlueLacuna_Commands.txt"), "n") is not { } t) return;
        Assert.Contains("Chapter One", t);
        Assert.Contains("Loft (on the bed)", t);
        Assert.Contains("You are wearing a wooden band.", t);
    }

    [Fact]
    public async Task Dump()
    {
        if (Environment.GetEnvironmentVariable("GLULX_GAME") is not { } g) return;
        var cmds = Environment.GetEnvironmentVariable("GLULX_CMDS") is { } f ? File.ReadAllLines(f).Where(l => !l.StartsWith('#')).ToArray() : [];
        if (Environment.GetEnvironmentVariable("GLULX_TRACE") is not null) Log = [];
        List<byte[]> pics = [];
        var text = await Play(g, cmds, Environment.GetEnvironmentVariable("GLULX_KEYS") ?? "", pics);
        output.WriteLine($"Pictures sent: {pics.Count}");
        if (Environment.GetEnvironmentVariable("GLULX_OUT") is { } o && text is not null) File.WriteAllText(o, text);
        output.WriteLine(text ?? "(game missing)");
        if (Log is not null) output.WriteLine("Glk log: " + string.Join(" ", Log));
        output.WriteLine("Style hints (wintype,style,hint=val): " + string.Join(" ", Hints));
        output.WriteLine("Glk selectors: " + string.Join(" ", Sels.OrderBy(k => k.Key).Select(k => $"{k.Key:X}x{k.Value}")));
    }
}
