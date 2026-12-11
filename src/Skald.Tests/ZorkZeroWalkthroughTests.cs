using System.Text.RegularExpressions;
using Skald.Graphic;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// ZorkZero-Walkthrough (Walkthroughs\ZorkZero_Commands.txt, abgeleitet aus GAME\ZorkZero_Walkthrough.txt) headless gegen
/// GraphicMachine (V6, Blorb falls vorhanden). Ueberspringt automatisch, wenn ZorkZero.z6 fehlt.
/// Dump-Test: ZORK0_CMDS=<Befehlsdatei> ZORK0_OUT=<Transkript>, optional ZORK0_SAVEDIR=<Ordner> (Befehl "save" schreibt dorthin).
/// </summary>
[Collection(nameof(ZorkZeroWalkthroughTests))]
public sealed class ZorkZeroWalkthroughTests
{
    /// <summary>SKALD_RANDOM_SEED ist prozessweit: nicht parallel zu anderen Tests laufen lassen (sonst erben z.B. Starcross-Tests den Seed).</summary>
    [CollectionDefinition(nameof(ZorkZeroWalkthroughTests), DisableParallelization = true)]
    public sealed class SerialCollection { }

    private readonly ITestOutputHelper _out;
    public ZorkZeroWalkthroughTests(ITestOutputHelper output) => _out = output;

    internal static string? Find(string name)
    {
        var w = Path.Combine(AppContext.BaseDirectory, "Walkthroughs", name);   // versioned command scripts
        if (File.Exists(w)) return w;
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
    internal static (string transcript, string? err, int score) Play(IEnumerable<string> cmds, string? saveDir = null, Func<string?>? savePrompt = null, string story = "ZorkZero")
    {
        var io = new SherlockWalkthroughTests.ScriptIO();
        foreach (var c in cmds) io.Inputs.Enqueue(c);
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var blb = Find(story + ".blb");
        if (blb is not null)
        {
            var res = BlorbResourceMap.Load(blb);
            if (res.IsOk) machine.SetBlorbResources(res.Value!);
        }
        var boot = machine.Boot(File.ReadAllBytes(Find(story + ".z6")!));
        Assert.True(boot.IsOk, boot.Error);
        // "save" schreibt <saveDir>\<story>_autosave.qzl (Quetzal, z.B. fuer den Abgleich ab einem Zwischenstand in WinFrotz)
        if (saveDir is not null) machine.SetQuetzal(new Skald.Persistence.QuetzalService(saveDir), story);
        if (savePrompt is not null) machine.OnSavePrompt = savePrompt;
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
        return (io.Transcript.ToString() + "\n" + io.Pending + "\n[UPPER: " + io.Upper + "]", err ?? io.Exhausted, io.Score);
    }

    /// <summary>Save-Slot-Picker: Name -> eigener Slot, null (Abbruch) -> keine Datei (frueher fiel null auf "autosave" zurueck).</summary>
    [Fact]
    public void ZorkZero_Save_SlotPickerNameAndCancel()
    {
        if (Find("ZorkZero.z6") is null) return;
        var dir = Path.Combine(Path.GetTempPath(), "skald-slots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Play(new[] { "save" }, dir, () => null);
            Assert.Empty(Directory.GetFiles(dir));
            Play(new[] { "save" }, dir, () => "kapitel1");
            Assert.True(File.Exists(Path.Combine(dir, "ZorkZero_kapitel1.qzl")));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static IEnumerable<string>? Walkthrough()
    {
        var p = Find("ZorkZero_Commands.txt");
        return p is null ? null : File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#');
    }

    [Fact]
    public void ZorkZero_Walkthrough_Komplett()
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
        Assert.Contains("You're now wearing the pair of goggles.", flat);            // Schritt 9 (Bettwanze vorher per yawn)
        Assert.Contains("It tilts to the right. The small louvered door swings silently shut.", flat);   // Tuerme geloest
        Assert.Contains("You pick up the manuscript. [Your score has just gone up by 12.", flat);
        Assert.Contains("the manuscript vanishes amidst the vapors", flat);
        Assert.Contains("A secret doorway to the north slides open.", flat);       // Schritt 10: Peggleboz
        Assert.Contains("He removes the bill and hands it to you.", flat);
        Assert.Contains("the zorkmid bill vanishes amidst the vapors", flat);
        Assert.Contains("Wishyfoo Territory", flat);                                   // Schritt 11: Tuerraetsel
        Assert.Contains("It's a treasure chest!", flat);
        Assert.Contains("the gaudy crown vanishes amidst the vapors", flat);
        Assert.Contains("Three undertrumps after a Trebled Fromp discard!", flat);   // Schritt 12: Fanucci
        Assert.Contains("Sitting at the base of the wall is a stoppered glass flask", flat);
        Assert.Contains("the stoppered glass flask filled with liquid vanishes amidst the vapors", flat);
        Assert.Contains("you feel yourself rising out of the oubliette", flat);        // Schritt 13: triplet
        Assert.Contains("Go to the head of the class!", flat);                         // ... music
        Assert.Contains("the diploma vanishes amidst the vapors", flat);
        Assert.Contains("You pick up the saddle.", flat);                              // Schritt 14
        Assert.Contains("the saddle vanishes amidst the vapors", flat);
        Assert.Contains("I'm very impressed; you passed my test!", flat);              // Schritt 15: Walnuss
        Assert.Contains("you've turned me into your biggest fan!", flat);              // Snarfem
        Assert.Contains("the fan vanishes amidst the vapors", flat);
        Assert.Contains("Guards, throw this wise guy outta here!", flat);                // Schritt 16: Inquisition
        Assert.Contains("You take the moby ruby from the waldo.", flat);               // Bathysphaere
        Assert.Contains("Glacier", flat);                                               // Orakel
        Assert.Contains("a beautiful young maiden, in peaceful sleep", flat);
        Assert.Contains("the scale model vanishes amidst the vapors", flat);
        Assert.Contains("You tie the rope to the spire", flat);                        // Schritt 17: Orakel -> Crag
        Assert.Contains("the landscape vanishes amidst the vapors", flat);
        Assert.Contains("the easel vanishes amidst the vapors", flat);                // Schritt 18
        Assert.Contains("There's now a passage leading northwest from the room.", flat); // Schritt 19: Baustelle
        Assert.Contains("You're now wearing the hardhat.", flat);                      // Soldat
        Assert.Contains("Mine Entrance", flat);                                         // Orakel
        Assert.Contains("the quill pen vanishes amidst the vapors", flat);
        Assert.Contains("the silk tie vanishes amidst the vapors", flat);              // Schritt 20
        Assert.Contains("That's my proper appellation; the finest in the nation!", flat); // Schritt 21: Jester-Name
        Assert.Contains("The bomb silently explodes", flat);
        Assert.Contains("A vial appears in front of you.", flat);                      // Hexen
        Assert.Contains("Yum! Your hunger fades.", flat);                              // Gumboz-Fluch
        Assert.Contains("\"Gloop! Gloop! Gloop!\" The four-gloop vial is now filled to the brim.", flat); // 6 Gloops
        Assert.Contains("It tilts to the left.", flat);                                 // Tuerme zum linken Stift
        Assert.Contains("A little fungus trots up and says, \"That's me!\"", flat);
        Assert.Contains("You pick up the hunk of brogmoid ear wax.", flat);
        Assert.Contains("The enchantment begone!", flat);
        Assert.Contains("the wooden club vanishes amidst the vapors", flat);
        Assert.Contains("the brass lantern vanishes amidst the vapors", flat);         // Schritt 22
        Assert.Contains("Your fingers are just long enough to touch the elixir.", flat); // Schritt 23: Elixier
        Assert.Contains("Zee ingredients for Borphbelly Stew and a Nice Lunch Spot", flat); // Fuchs-Hahn-Wurm
        Assert.Contains("A seam appears in the cliff wall", flat);                     // Sechskantblock
        Assert.Contains("You pick up the rusty key.", flat);                           // Ring/Saphir
        Assert.Contains("Zilbeetha and her lover recede from sight", flat);            // Orb auf dem Altar
        Assert.Contains("You pick up the ladder.", flat);
        Assert.Contains("You pick up the even larger fly.", flat);                     // Truhe
        Assert.Contains("the spyglass vanishes amidst the vapors", flat);              // Otto
        Assert.Contains("the seaman's cap vanishes amidst the vapors", flat);          // Schritt 24
        Assert.Contains("As you utter the sacred word, time resumes its normal motion!", flat); // Schritt 25
        Assert.Contains("You have scored 1000 points (out of 1000)", flat);
        Assert.Contains("Dungeon Master", flat);
    }

    [Fact]
    public void ZorkZero_Dump()
    {
        var f = Environment.GetEnvironmentVariable("ZORK0_CMDS");
        var o = Environment.GetEnvironmentVariable("ZORK0_OUT");
        var story = Environment.GetEnvironmentVariable("ZORK0_STORY") is { Length: > 0 } s ? s : "ZorkZero";   // other V6 games, e.g. Shogun
        if (Find(story + ".z6") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var cmds = File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#');
        var saveDir = Environment.GetEnvironmentVariable("ZORK0_SAVEDIR");
        var (t, err, score) = Play(cmds, string.IsNullOrEmpty(saveDir) ? null : saveDir, story: story);
        File.WriteAllText(o, t + "\n[ERR=" + err + " SCORE=" + score + "]\n");
    }
}