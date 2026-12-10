using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Arthur-Walkthrough (Walkthroughs\Arthur_Commands.txt, Route aus CLAUDE.md 0.0, gegen WinFrotz abgeglichen) headless gegen
/// GraphicMachine (V6). Ueberspringt automatisch, wenn Arthur.z6 fehlt. "!" = Enter-Taste, "! " = Leertaste.
/// Dump-Test: ARTHUR_CMDS=<Befehlsdatei> ARTHUR_OUT=<Transkript>.
/// </summary>
[Collection(nameof(ZorkZeroWalkthroughTests))]   // SKALD_RANDOM_SEED ist prozessweit -> seriell mit den anderen Walkthroughs
public sealed class ArthurWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public ArthurWalkthroughTests(ITestOutputHelper output) => _out = output;

    private static (string t, string? err, int score) PlaySeeded(IEnumerable<string> cmds)
    {
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        try { return ZorkZeroWalkthroughTests.Play(cmds, story: "Arthur"); }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); }
    }

    [Fact]
    public void Arthur_Walkthrough_BisThronraum()
    {
        var p = ZorkZeroWalkthroughTests.Find("Arthur_Commands.txt");
        if (ZorkZeroWalkthroughTests.Find("Arthur.z6") is null || p is null) { _out.WriteLine("SKIP"); return; }
        var (t, err, _) = PlaySeeded(File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#'));
        var flat = Regex.Replace(t, @"\s+", " ");
        Assert.Equal("line", err);   // alle Befehle verbraucht, kein Tasten-/Zeilen-Mismatch
        Assert.Contains("WHOSO PULLETH OUT THIS SWORD OF THIS STONE", flat);                 // Intro
        Assert.Contains("a torque hangs in mid-air for a second and then falls to the ground", flat);
        Assert.Contains("You put on the torque.", flat);
        Assert.Contains("[You have earned ten chivalry points.]", flat);                     // pray
        Assert.Contains("You jump behind the gravestone", flat);
        Assert.Contains("[You have earned five experience points and two quest points.]", flat);   // Lot mit dem Schwert
        Assert.Contains("Hi! My name's Floyd.", flat);
        Assert.Contains("everything you were carrying suddenly disappears", flat);           // Meadow: Invisible Knight
        Assert.Contains("OUTSIDE MERLIN'S CAVE", flat);
        Assert.Contains("The word you will need is 'Cyr,'", flat);
        Assert.Contains("CRYSTAL CAVE", flat);
        Assert.Contains("You take the bag.", flat);
        Assert.Contains("you disabled the hints", flat);
        Assert.Contains("You have twenty chivalry points, zero wisdom points, five experience points, and two quest points.", flat);
        // Taverne, Badger-Bau, Zelle, Geheimgang bis hinter den Thron
        Assert.Contains("You gobble up the piece of cheese and your hunger disappears.", flat);
        Assert.Contains("It looks like a badger tunnel leading underground.", flat);
        Assert.Contains("It wobbles. You give it another push and it falls into the room beyond!", flat);
        Assert.Contains("bean the guard with the stone", flat);
        Assert.Contains("The smith puts on the helmet.", flat);
        Assert.Contains("BEHIND THE THRONE", flat);
        Assert.Contains("\"The new password is verse three, line three.\"", flat);
        Assert.Contains("You have forty chivalry points, ten wisdom points, twelve experience points, and nine quest points.", flat);
    }

    [Fact]
    public void Arthur_Dump()
    {
        var f = Environment.GetEnvironmentVariable("ARTHUR_CMDS");
        var o = Environment.GetEnvironmentVariable("ARTHUR_OUT");
        if (ZorkZeroWalkthroughTests.Find("Arthur.z6") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var (t, err, score) = PlaySeeded(File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#'));
        File.WriteAllText(o, t + "\n[ERR=" + err + " SCORE=" + score + "]\n");
    }
}
