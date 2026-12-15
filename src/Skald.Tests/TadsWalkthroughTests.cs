using Skald.Tads;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// TADS 3 games played to their ending headless (seed 1): Walkthroughs\&lt;Game&gt;_Commands.txt through TadsMachine, then the
/// ending is checked. Skips when the game is missing below GAME\TADS (fresh clone, CI). Dump: T3ImageTests.TadsMachine_Dump.
/// </summary>
[Collection(nameof(ZorkZeroWalkthroughTests))]   // SKALD_RANDOM_SEED is process-wide -> serial with the other walkthroughs
public sealed class TadsWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public TadsWalkthroughTests(ITestOutputHelper output) => _out = output;

    /// <summary>Plays the command file ('#' = comment) with the keys for single-key prompts; returns the transcript, or null when the game is missing.</summary>
    private async Task<string?> Play(string game, string commands, string keys)
    {
        if (T3ImageTests.GameFile(game) is not { } path) { _out.WriteLine("SKIP: " + game); return null; }
        var io = new MockIO();
        foreach (var l in File.ReadAllLines(StarcrossWalkthroughTests.Find(commands)!)) if (!l.StartsWith('#')) io.EnqueueLine(l.Trim());
        foreach (var c in keys) io.EnqueueChar(c);
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        try
        {
            var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName);
            Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
            var run = Task.Run(m.Step);
            var ended = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(240))) == run;
            Assert.True(ended, $"{game} did not end:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
            Assert.True((await run).IsOk, (await run).Error);
        }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); }
        Assert.DoesNotContain("Runtime error", io.Output);
        return io.Output;
    }

    [Fact]
    public async Task Elysium_WonWithAllPoints()
    {
        if (await Play("The Elysium Enigma/Elysium.t3", "Elysium_Commands.txt", " ") is not { } t) return;
        Assert.Contains("*** YOU HAVE WON ***", t);
        Assert.Contains("you have scored 30 of a possible 30 points", t);
    }

    [Fact]
    public async Task Contentment_Won()
    {
        if (await Play("Koustrea's Contenment/Contentment.t3", "Contentment_Commands.txt", " ") is not { } t) return;
        Assert.Contains("The Door responds with an awesome flash", t);   // golden door: the six sunken tiles
        Assert.Contains("Suddenly you notice a glimmer on the horizon", t);   // beacon answered
        Assert.Contains("Lubandhu leaps onto its back and deals the death blow", t);
        Assert.Contains("Marble Road", t);   // the ending
    }

    [Fact]
    public async Task GunMute_WonWithAllPoints()
    {
        if (await Play("Gun Mute/GunMute.t3", "GunMute_Commands.txt", " ") is not { } t) return;
        Assert.Contains("*** THE END ***", t);
        Assert.Contains("you have scored 20 of a possible 20 points", t);
    }

    [Fact]
    public async Task Poe_ReachesTheEnding()
    {
        if (await Play("Edgar Allan Poe/poe.t3", "Poe_Commands.txt", "nn" + new string('y', 40)) is not { } t) return;
        Assert.Contains("you wrestle out the opening words of what might become a novel", t);
    }
}
