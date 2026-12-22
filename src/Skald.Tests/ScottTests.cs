using Skald.Config;
using Skald.Scott;
using Xunit;

namespace Skald.Tests;

public sealed class ScottTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("scott").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    static int[] Act(int verb, int noun, (int Code, int Value)[]? conditions = null, params int[] commands)
    {
        var c = new int[5];
        for (int i = 0; i < (conditions?.Length ?? 0); i++) c[i] = 20 * conditions![i].Value + conditions[i].Code;
        var a = new int[4];
        commands.CopyTo(a, 0);
        return [150 * verb + noun, .. c, 150 * a[0] + a[1], 150 * a[2] + a[3]];
    }

    /// <summary>A small database of our own: two rooms, a treasure, a lamp.</summary>
    static string Database(int light = 100)
    {
        int[][] actions =
        [
            Act(2, 0, null, 65),                                  // SCORE
            Act(3, 0, null, 66),                                  // INVENTORY
            Act(4, 7, [(1, 0)], 1),                               // WAVE ROCK while carried: message 1
            Act(5, 0, [(0, 5)], 79, 77, 78, 71),                  // TEST: counter 5, minus one, print; save
            Act(6, 0, null, 56),                                  // DARK
        ];
        string[] verbs = ["AUT", "GO", "SCO", "INV", "WAV", "TES", "DAR", "", "", "", "GET", "*TAK", "", "", "", "", "", "", "DRO"];
        string[] nouns = ["ANY", "NOR", "SOU", "EAS", "WES", "UP", "DOW", "ROC", "GOL", "LAM"];
        string[] items = ["\"Rock/ROC/\" 1", "\"*Gold*/GOL/\" 1", "\"b\" 0", "\"c\" 0", "\"d\" 0", "\"e\" 0", "\"f\" 0", "\"g\" 0", "\"h\" 0", "\"Lamp/LAM/\" -1"];
        var lines = new List<string>();
        void Add(params int[] n) => lines.AddRange(n.Select(x => x.ToString()));
        Add(0, items.Length - 1, actions.Length - 1, verbs.Length - 1, 2, 3, 1, 1, 3, light, 1, 2);
        foreach (var a in actions) Add(a);
        for (int i = 0; i < verbs.Length; i++) lines.Add($"\"{verbs[i]}\" \"{(i < nouns.Length ? nouns[i] : "")}\"");
        Add(0, 0, 0, 0, 0, 0); lines.Add("\"\"");
        Add(2, 0, 0, 0, 0, 0); lines.Add("\"*I am at the start.\"");
        Add(0, 1, 0, 0, 0, 0); lines.Add("\"cave\"");
        lines.AddRange(["\"\"", "\"You wave the `rock`.\""]);
        lines.AddRange(items);
        lines.AddRange(actions.Select(_ => "\"\""));
        Add(1, 1, 0);
        return string.Join("\n", lines);
    }

    (ScottMachine Machine, MockIO Io) Boot(string database)
    {
        var path = Path.Combine(_dir, "test.dat");
        File.WriteAllText(path, database);
        var io = new MockIO();
        var machine = new ScottMachine(io, path, _dir);
        var boot = machine.Boot(File.ReadAllBytes(path));
        Assert.True(boot.IsOk, boot.Error);
        return (machine, io);
    }

    static string Play((ScottMachine Machine, MockIO Io) game, params string[] commands)
    {
        game.Io.PrintedLines.Clear();
        foreach (var c in commands) { game.Io.EnqueueLine(c); game.Machine.Step(); }
        return game.Io.Output;
    }

    [Fact]
    public void Words_Items_And_Messages()
    {
        var output = Play(Boot(Database()), "wave rock", "take rock", "waving rock", "xyzzy", "get tree", "drop rock", "drop rock", "get", "w", "test");
        Assert.Contains("I am at the start.", output);
        Assert.Contains("Obvious exits: North.", output);
        Assert.Contains("I can also see: Rock - *Gold*", output);
        Assert.Contains("I can't do that yet. ", output);        // wave without the rock
        Assert.Contains("O.K. ", output);
        Assert.Contains("You wave the \"rock\".\n", output);      // word length 3, backquotes
        Assert.Contains("You use word(s) I don't know! ", output);
        Assert.Contains("What ? ", output);                          // unknown word, and no word at all
        Assert.Contains("It's beyond my power to do that. ", output);
        Assert.Contains("I can't go in that direction. ", output);
        Assert.Contains("4 ", output);                            // counter
    }

    [Fact]
    public void Empty_Line_Only_Asks_Again()
    {
        var game = Boot(Database());
        Play(game, "n");
        Assert.Equal("\nTell me what to do ? ", Play(game, ""));
    }

    [Fact]
    public void Treasure_In_The_Treasure_Room_Ends_The_Game()
    {
        var game = Boot(Database());
        var output = Play(game, "get all", "n", "drop gold", "score");
        Assert.Contains("Rock: O.K.\n*Gold*: O.K.\n", output);
        Assert.Contains("I'm in a cave", output);
        Assert.Contains("that rates 100 .\nWell done.\nThe game is now over.\n", output);
        Assert.False(game.Machine.Step().Value);
    }

    [Fact]
    public void Save_And_Restore()
    {
        var game = Boot(Database());
        Play(game, "get rock", "save", "drop rock", "n");
        var output = Play(game, "restore", "inventory");
        Assert.Contains("Restored.", output);
        Assert.Contains("Rock - Lamp.", output);

        File.WriteAllText(Path.Combine(_dir, "test_save.scsav"), "1 2 3\n");
        Assert.Contains("Not restored", Play(game, "restore"));
    }

    [Fact]
    public void Lamp_Runs_Out_And_Darkness_Kills()
    {
        var game = Boot(Database(light: 2));
        Assert.Contains("Your light has run out. ", Play(game, "inventory", "inventory"));
        var output = Play(game, "dark", "drop lamp", "n", "w");
        Assert.Contains("I can't see. It is too dark!", output);
        Assert.Contains("I fell down and broke my neck.", output);
        Assert.False(game.Machine.Step().Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0 9999999 1 1 1 1 1 1 3 1 1 1")]
    [InlineData("0 1 1 1 1 6 0 1 3 100 1 0\n1 2 3")]
    [InlineData("not a database")]
    public void Damaged_File_Is_Refused(string text) =>
        Assert.False(ScottDatabase.Load(System.Text.Encoding.Latin1.GetBytes(text)).IsOk);

    [Fact]
    public void Only_Scott_Databases_Count_As_Story_Files()
    {
        var game = Path.Combine(_dir, "adv.DAT");
        var other = Path.Combine(_dir, "other.dat");
        File.WriteAllText(game, Database());
        File.WriteAllText(other, "just some data file with words in it");
        Assert.True(GameLibrary.IsStoryFile(game));
        Assert.False(GameLibrary.IsStoryFile(other));
        Assert.Equal(["adv"], GameLibrary.FindGameIds(_dir));
        Assert.Equal(game, GameLibrary.ResolveStory(_dir, "adv"), ignoreCase: true);
    }

    /// <summary>Diagnosis: SCOTT_DIR holds *.cmds files (line 1 = game file, then commands); writes *.out next to them
    /// with the lower-window text and the room view after every step. SCOTT_ROLL fixes the chance lines.</summary>
    [Fact]
    public void Dump()
    {
        if (Environment.GetEnvironmentVariable("SCOTT_DIR") is not { } dir) return;
        foreach (var file in Directory.GetFiles(dir, "*.cmds"))
        {
            var lines = File.ReadAllLines(file);
            var io = new MockIO();
            var machine = new ScottMachine(io, lines[0], _dir) { Wait = () => { } };
            Assert.True(machine.Boot(File.ReadAllBytes(lines[0])).IsOk);
            if (int.TryParse(Environment.GetEnvironmentVariable("SCOTT_ROLL"), out var roll)) machine.Roll = () => roll;
            var output = new System.Text.StringBuilder();
            foreach (var command in lines.Skip(1))
            {
                io.Lower.Clear();
                io.EnqueueLine(command);
                var more = machine.Step().Value;
                output.Append(io.Lower).Append('\u0001').Append(io.Upper).Append('\u0002');
                if (!more) break;
            }
            File.WriteAllText(Path.ChangeExtension(file, ".out"), output.ToString());
        }
    }

    /// <summary>The Golden Baton (Mysterious Adventures 1) played to its end; the same output as the reference, step by step.
    /// Skipped without GAME\ScottAdams and the
    /// third-party solution next to the game (local only).</summary>
    [Fact]
    public void Baton_Walkthrough_Wins()
    {
        if (Local("Mysterious", "1_baton.dat") is not { } path) return;
        if (Local("Mysterious", "1_baton_Walkthrough.txt") is not { } walkthrough) return;
        var io = new MockIO();
        var machine = new ScottMachine(io, path, _dir) { Wait = () => { }, Roll = () => 0 };
        Assert.True(machine.Boot(File.ReadAllBytes(path)).IsOk);
        foreach (var command in File.ReadAllLines(walkthrough))
        {
            io.EnqueueLine(command);
            machine.Step();
        }
        Assert.Contains("WELL DONE! You have succeeded!", io.Output);
    }

    static string? Local(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "GAME", "ScottAdams"))) dir = Path.GetDirectoryName(dir);
        return dir is null ? null : Path.Combine([dir, "GAME", "ScottAdams", .. parts]) is var p && (File.Exists(p) || Directory.Exists(p)) ? p : null;
    }

    /// <summary>Every local game loads and takes a few commands; skipped without GAME\ScottAdams.</summary>
    [Fact]
    public void Local_Games_Load()
    {
        if (Local() is not { } dir) return;
        var games = Directory.GetFiles(dir, "*.dat", SearchOption.AllDirectories);
        var silent = new List<string>();
        foreach (var path in games)
        {
            Assert.True(GameLibrary.IsStoryFile(path), path);
            var io = new MockIO();
            // the web buttons type bare SAVE and RESTORE: both must reach Skald's dialog in every game
            bool saveAsked = false, restoreAsked = false;
            var machine = new ScottMachine(io, path, _dir)
            {
                Wait = () => { }, Roll = () => 99,
                OnSavePrompt = _ => { saveAsked = true; return null; },
                OnRestorePrompt = _ => { restoreAsked = true; return null; },
            };
            var boot = machine.Boot(File.ReadAllBytes(path));
            Assert.True(boot.IsOk, $"{path}: {boot.Error}");
            foreach (var c in new[] { "save", "restore" }) { io.EnqueueLine(c); machine.Step(); }
            if (!saveAsked) silent.Add(Path.GetFileName(path) + " save");
            if (!restoreAsked) silent.Add(Path.GetFileName(path) + " restore");
            foreach (var c in new[] { "n", "s", "e", "w", "get all", "inventory", "drop all", "look", "score", "help" })
            {
                io.EnqueueLine(c);
                Assert.True(machine.Step().IsOk, path);
            }
        }
        Assert.Empty(silent);
    }
}
