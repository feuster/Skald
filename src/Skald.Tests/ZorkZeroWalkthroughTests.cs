using System.Text.RegularExpressions;
using Skald.Graphic;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// ZorkZero-Walkthrough (GAME\ZorkZero_Commands.txt, abgeleitet aus GAME\ZorkZero_Walkthrough.txt) headless gegen
/// GraphicMachine (V6, Blorb falls vorhanden). Ueberspringt automatisch, wenn ZorkZero.z6 fehlt.
/// Dump-Test: ZORK0_CMDS=<Befehlsdatei> ZORK0_OUT=<Transkript>, optional ZORK0_SAVEDIR=<Ordner> (Befehl "save" schreibt dorthin).
/// </summary>
public sealed class ZorkZeroWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public ZorkZeroWalkthroughTests(ITestOutputHelper output) => _out = output;

    private static string? Find(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var c = Path.Combine(dir.FullName, "GAME", name);
            if (File.Exists(c)) return c;
            dir = dir.Parent;
        }
        return null;
    }

    /// <summary>Spielt die Befehle; Transkript = Fenster-0-Text je Prompt, Fehler/Ende in err.</summary>
    internal static (string transcript, string? err, int score) Play(IEnumerable<string> cmds, string? saveDir = null)
    {
        var io = new SherlockWalkthroughTests.ScriptIO();
        foreach (var c in cmds) io.Inputs.Enqueue(c);
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var blb = Find("ZorkZero.blb");
        if (blb is not null)
        {
            var res = BlorbResourceMap.Load(blb);
            if (res.IsOk) machine.SetBlorbResources(res.Value!);
        }
        var boot = machine.Boot(File.ReadAllBytes(Find("ZorkZero.z6")!));
        Assert.True(boot.IsOk, boot.Error);
        // "save" schreibt <saveDir>\ZorkZero_autosave.qzl (Quetzal, z.B. fuer den Abgleich ab einem Zwischenstand in WinFrotz)
        if (saveDir is not null) machine.SetQuetzal(new Skald.Persistence.QuetzalService(saveDir), "ZorkZero");
        string? err = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (long steps = 0; steps < 200_000_000; steps++)
        {
            var s = machine.Step();
            if (!s.IsOk) { err = s.Error; break; }
            if (!s.Value) { err = "QUIT"; break; }
            if (io.Exhausted is not null) break;
            if ((steps & 0xFFFF) == 0 && sw.Elapsed.TotalSeconds > 60) { err = "TIMEOUT"; break; }
        }
        return (io.Transcript.ToString() + "\n" + io.Pending, err ?? io.Exhausted, io.Score);
    }

    private static IEnumerable<string>? Walkthrough()
    {
        var p = Find("ZorkZero_Commands.txt");
        return p is null ? null : File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#');
    }

    [Fact]
    public void ZorkZero_Walkthrough_Prolog_bis_Schritt8()
    {
        var cmds = Walkthrough();
        if (Find("ZorkZero.z6") is null || cmds is null) { _out.WriteLine("SKIP"); return; }
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");       // Jester/Taube deterministisch
        string t; string? err;
        try { (t, err, _) = Play(cmds); }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); }
        var flat = Regex.Replace(t, @"\s+", " ");
        Assert.Equal("line", err);   // alle Befehle verbraucht, kein Eingabe-Mismatch (Tasten "!x" = "[Hit any key to continue.]")
        Assert.Contains("Show me the one responsible for the statue", flat);       // Prolog: Megaboz erscheint
        Assert.Contains("The king is dead!", flat);
        Assert.Contains("94 YEARS LATER", flat);                                     // Hauptspiel beginnt
        Assert.Contains("You pick up the sceptre. [Your score has just gone up by 12.", flat);   // Schritt 1: Zepter
        Assert.Contains("the sceptre vanishes amidst the vapors", flat);             // ... in den Kessel
        Assert.Contains("[Your score has just gone up by 5.]", flat);
        Assert.Contains("The portcullis creaks open", flat);                        // Schritt 2: Jester-Raetsel
        Assert.Contains("sleeping bedbug disappears", flat);
        Assert.Contains("You pick up the T-square. [Your score has just gone up by 12.", flat);
        Assert.Contains("You pick up the fancy violin. [Your score has just gone up by 12.", flat);
        Assert.Contains("the T-square vanishes amidst the vapors", flat);
        Assert.Contains("the fancy violin vanishes amidst the vapors", flat);       // Schritt 3
        Assert.Contains("a metronome falls from the shadowy recesses", flat);       // Schritt 4: Folterkammer
        Assert.Contains("the metronome vanishes amidst the vapors", flat);
        Assert.Contains("You pick up the screwdriver. [Your score has just gone up by 12.", flat);   // Schritt 5: Labor
        Assert.Contains("the screwdriver vanishes amidst the vapors", flat);
        Assert.Contains("A faint click indicates that the door is now unlocked.", flat);              // Schritt 6: West Hall
        Assert.Contains("You pick up the dumbbell. [Your score has just gone up by 12.", flat);
        Assert.Contains("the dumbbell vanishes amidst the vapors", flat);
        Assert.Contains("it is now bubbling very actively", flat);
        Assert.Contains("A faint click ripples up your arm.", flat);                // Schritt 7: Tresor mit Handschuh
        Assert.Contains("You pick up the stock certificate. [Your score has just gone up by 12.", flat);
        Assert.Contains("the stock certificate vanishes amidst the vapors", flat);
        Assert.Contains("Here's the key!\" The jester", flat);                       // Schritt 8: Jester-Raetsel im Solar
        Assert.Contains("The armor opens and a lance falls out!", flat);
        Assert.Contains("the lance vanishes amidst the vapors", flat);
    }

    [Fact]
    public void ZorkZero_Dump()
    {
        var f = Environment.GetEnvironmentVariable("ZORK0_CMDS");
        var o = Environment.GetEnvironmentVariable("ZORK0_OUT");
        if (Find("ZorkZero.z6") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var cmds = File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#');
        var saveDir = Environment.GetEnvironmentVariable("ZORK0_SAVEDIR");
        var (t, err, score) = Play(cmds, string.IsNullOrEmpty(saveDir) ? null : saveDir);
        File.WriteAllText(o, t + "\n[ERR=" + err + " SCORE=" + score + "]\n");
    }
}