using System.Text.RegularExpressions;
using Skald.Classic;
using Skald.Large;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Opening walkthroughs for games without a full walkthrough test (Zork I, The Lurking Horror, Beyond Zork, Jigsaw):
/// Walkthroughs\&lt;Game&gt;_Commands.txt is played headless (seed 1) and fixed milestones (rooms, score) are checked.
/// Skips when the story is missing. Dump: OPENING_GAME=&lt;story file&gt; OPENING_CMDS=&lt;command file&gt; OPENING_OUT=&lt;transcript&gt;.
/// </summary>
[Collection(nameof(ZorkZeroWalkthroughTests))]   // SKALD_RANDOM_SEED is process-wide -> serial with the other walkthroughs
public sealed class OpeningWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public OpeningWalkthroughTests(ITestOutputHelper output) => _out = output;

    private static Func<ClassicMachine> MachineFor(string story) =>
        Path.GetExtension(story).ToLowerInvariant() switch
        {
            ".z8" => () => new LargeMachine(),
            var e => () => new ClassicMachine((byte)(e[^1] - '0')),
        };

    internal static (string flat, string transcript, string? err) Run(string story, IEnumerable<string> cmds)
    {
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        try
        {
            var (t, err, _) = StarcrossWalkthroughTests.Play(cmds, story, MachineFor(story));
            return (Regex.Replace(t, @"\s+", " "), t, err);
        }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); }
    }

    private static IEnumerable<string> Commands(string file) =>
        File.ReadAllLines(file).Where(x => x.Length > 0 && x[0] != '#');   // "!x" = key x, "!" = Enter (ScriptIO)

    /// <summary>Plays the command file and checks the milestones in order of appearance.</summary>
    private void Check(string story, string commands, params string[] milestones)
    {
        var cmdFile = StarcrossWalkthroughTests.Find(commands);
        if (StarcrossWalkthroughTests.Find(story) is null || cmdFile is null) { _out.WriteLine("SKIP"); return; }
        var (flat, t, err) = Run(story, Commands(cmdFile));
        _out.WriteLine(t.Length > 4000 ? t[^4000..] : t);
        Assert.True(err is "line" or "key", $"did not run through all commands: {err}");
        int pos = 0;
        foreach (var m in milestones)
        {
            var i = flat.IndexOf(m, pos, StringComparison.Ordinal);
            Assert.True(i >= 0, $"milestone missing (after position {pos}): {m}");
            pos = i + m.Length;
        }
    }

    /// <summary>V3: leaflet, egg from the tree, kitchen window (10), egg in the trophy case, cellar (25) -> 45 points.</summary>
    [Fact]
    public void Zork1_Opening_ToCellar_45Points() => Check("zork1.z3", "Zork1_Commands.txt",
        "West of House", "\"WELCOME TO ZORK!", "Up a Tree", "Taken.", "With great effort, you open the window",
        "Kitchen", "Living Room", "Opened.", "Done.", "revealing the dusty cover of a closed trap door",
        "The trap door crashes shut", "Cellar", "Your sword is glowing with a faint blue glow.",
        "Your score is 45 (total of 350 points), in 20 moves.");

    /// <summary>V3 (Release 219, sound story): login at the PC, the paper drags you into the dream, wake up with the stone -> 5 points.</summary>
    [Fact]
    public void Lurking_Opening_DreamAndStone_5Points() => Check("Lurking.z3", "Lurking_Commands.txt",
        "Release 219 / Serial number 870912", "The computer responds \"PASSWORD PLEASE:\"", "Edit Classics Paper.",
        "The paper appears to be a facsimile", "Basalt Bowl", "At Platform", "You are awakened by the thump of your head",
        "You are carrying a smooth stone and an assignment.", "This one is called 'Lovecraft.'",
        "Your score is 5 of a possible 100, in 24 moves.");

    /// <summary>V5: BEGIN, intro, character setup and "press any key" via read_char (Enter), first moves.</summary>
    [Fact]
    public void BeyondZork_Opening_CharacterSetupAndFirstMove() => Check("BeyondZork.z5", "BeyondZork_Commands.txt",
        "[Type BEGIN, RESTORE or QUIT.]", "\"Our doom is sealed.\"", "Use the ↑ and ↓ keys to highlight your selection.",
        "Press any key to begin the story.", "Hilltop", "A financial nymph appears on your keyboard.",
        "The hillside is too steep that way.", "You amble down the hill. Cove", "[Your rank is Level 0");

    /// <summary>V8 (LargeMachine): title key, Century Park, beer tent, first jigsaw piece (1 point), churchyard.</summary>
    [Fact]
    public void Jigsaw_Opening_FirstPiece_1Point() => Check("Jigsaw.z8", "Jigsaw_Commands.txt",
        "Welcome to JIGSAW", "Prologue - Century Park", "Release 3 / Serial number 951129", "Standard interpreter 1.1",
        "a white party ticket", "Beer Tent", "a jigsaw piece here.", "[Your score has just gone up by one point.]",
        "A large jigsaw piece, six inches on a side", "Churchyard",
        "You have so far scored 1 out of a possible 100, in 9 turns");

    /// <summary>
    /// TerpEtude (Andrew Plotkin's interpreter exerciser, GAME\\Z-Machine\\etude.z5, Standard 0.99): the self-checking parts: signed multiplication/division/modulo,
    /// single and multiple undo, the accented characters 155 to 223, the header flags Skald reports. (Colour, timed input and the styles are visual or need a clock.)
    /// </summary>
    [Fact]
    public void Etude_ArithmeticUndoAccentsAndHeader() => Check("etude.z5", "Etude_Commands.txt",
        "13 * 5 = 65 (ok)", "-13 * -5 = 65 (ok)", "13 % -5 = 3 (ok)", "-13 % -5 = -3 (ok)",
        "This aspect of your interpreter appears to behave according to spec.",
        "Undo succeeded (undid second move).", "Undo succeeded (undid first move).", "it supports multiple \"undo\".",
        "a-umlaut:ä", "sz-ligature:ß", "o-slash:ø", "inverse-?:¿",
        "Your interpreter claims to follow revision 1.1 of the Z-Spec.", "Interpreter claims that \"undo\" IS available.");

    /// <summary>
    /// Curses (Release 16, V5): the full solution from GAME\\Z-Machine\\curses__R16_walkthrough.txt (554 of 550 points, 1114 turns); the score is checked after
    /// every section against the walkthrough and the game ends with "You have won". Seed 1: the statue puzzle and the paces on the croquet lawn are random per game.
    /// </summary>
    [Fact]
    public void Curses_FullSolution_WinsWith554Points() => Check("curses.z5", "Curses_Commands.txt",
        "Release 16 / Serial number 951024", "scored 19 out of a possible 550", "scored 28 out of", "scored 54 out of", "scored 83 out of",
        "scored 144 out of", "scored 176 out of", "scored 232 out of", "scored 270 out of", "scored 362 out of", "scored 402 out of",
        "scored 453 out of", "scored 475 out of", "scored 498 out of", "scored 542 out of",
        "*** You have won ***", "In that game you scored 554 out of a possible 550");

    /// <summary>
    /// Abenteuer (Toni Arnold's German Colossal Cave Adventure, GAME\\Z-Machine\\abent.z5): the opening with German commands. The complete 350-point
    /// solution (colossal-cave-adventure-350-walkthrough.md, English commands) is not translated yet: its routes are only sketched and the dwarves and the pirate are random.
    /// </summary>
    [Fact]
    public void Abent_Opening_GrateBirdAndGold() => Check("abent.z5", "Abent_Commands.txt",
        "Übersetzt ins Deutsche von Toni Arnold (1998)", "Am Ende der Strasse", "Im Innern des Hauses", "Schlüsselbund: Genommen.",
        "Du öffnest das stählerne Gitter.", "Im Kopfsteingang", "Du schaltest die blecherne Laterne ein.", "Du fängst den Vogel im Weidenkäfig.",
        "In der Nebelhalle", "Genommen! [Dein Punktestand hat sich erhöht um sieben Punkte.]", "Aus dem Schatten hinter dir springt ein bärtiger Pirat!",
        "Halle des Bergkönigs", "Der kleine Vogel greift mit wilder Entschlossenheit", "Du hast bisher 63 Punkte von möglichen 350");

    [Fact]
    public void Opening_Dump()
    {
        string? g = Environment.GetEnvironmentVariable("OPENING_GAME"), c = Environment.GetEnvironmentVariable("OPENING_CMDS"),
                o = Environment.GetEnvironmentVariable("OPENING_OUT");
        if (string.IsNullOrEmpty(g) || string.IsNullOrEmpty(c) || string.IsNullOrEmpty(o) || StarcrossWalkthroughTests.Find(g) is null) { _out.WriteLine("SKIP"); return; }
        var (_, t, err) = Run(g, Commands(c));
        File.WriteAllText(o, t + $"\n[END: {err}]\n");
    }
}
