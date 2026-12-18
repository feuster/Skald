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
            var c = Path.Combine(dir.FullName, "GAME", "Inform7", name);
            if (File.Exists(c)) return c;
        }
        return null;
    }

    static async Task<string?> Play(string game, string[] commands, string keys = "")
    {
        if (Game(game) is not { } path) return null;
        var io = new MockIO { EndWhenInputEmpty = true };
        foreach (var l in commands) io.EnqueueLine(l);
        foreach (var k in keys) io.EnqueueChar(k);
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        var dir = Directory.CreateTempSubdirectory("skald-gx");
        try
        {
            var m = new GlulxMachine(io, path, dir.FullName);
            Assert.True(m.Boot(BlorbResourceMap.ExtractStory(File.ReadAllBytes(path))!).IsOk);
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
        var text = await Play(g, cmds, Environment.GetEnvironmentVariable("GLULX_KEYS") ?? "");
        if (Environment.GetEnvironmentVariable("GLULX_OUT") is { } o && text is not null) File.WriteAllText(o, text);
        output.WriteLine(text ?? "(game missing)");
    }
}
