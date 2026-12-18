using System.Text.RegularExpressions;
using Skald.Classic;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Starcross-Walkthrough (GAME\Starcross_Walkthrough.txt -> Walkthroughs\Starcross_Commands.txt) headless gegen ClassicMachine(3).
/// Ueberspringt automatisch, wenn Story fehlt. Dump-Test: STARCROSS_CMDS=<Befehlsdatei> STARCROSS_OUT=<Transkript>.
/// </summary>
public sealed class StarcrossWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public StarcrossWalkthroughTests(ITestOutputHelper output) => _out = output;

    internal static string? Find(string name)
    {
        var w = Path.Combine(AppContext.BaseDirectory, "Walkthroughs", name);   // versioned command scripts
        if (File.Exists(w)) return w;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            foreach (var sub in new[] { "", "Z-Machine" })   // GAME\ and GAME\Z-Machine (curses, abent, ...)
            {
                var c = Path.Combine(dir.FullName, "GAME", sub, name);
                if (File.Exists(c)) return c;
            }
            dir = dir.Parent;
        }
        return null;
    }

    /// <summary>ScriptIO aus dem Sherlock-Test; zusaetzlich: letzte Statuszeile merken.</summary>
    private sealed class StarIO : SherlockWalkthroughTests.ScriptIO
    {
        public string Status = "";
        public override void ShowStatusLine(string l, string r) => Status = l + " | " + r;
    }

    /// <summary>Plays a V3-5 story headless with the given commands (shared by the Trinity test).</summary>
    internal static (string transcript, string? err, string status) Play(IEnumerable<string> cmds, string story = "Starcross.z3", byte version = 3)
        => Play(cmds, story, () => new ClassicMachine(version));

    /// <summary>Same for any Classic-based machine (e.g. LargeMachine for V8).</summary>
    internal static (string transcript, string? err, string status) Play(IEnumerable<string> cmds, string story, Func<ClassicMachine> create)
    {
        var io = new StarIO();
        foreach (var c in cmds) io.Inputs.Enqueue(c);
        var machine = create();
        machine.SetIO(io);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.Once);
        var boot = machine.Boot(File.ReadAllBytes(Find(story)!));
        Assert.True(boot.IsOk, boot.Error);
        string? err = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (long steps = 0; steps < 100_000_000; steps++)
        {
            var s = machine.Step();
            if (!s.IsOk) { err = s.Error; break; }
            if (!s.Value) { err = "QUIT"; break; }
            if (io.Exhausted is not null) break;
            if ((steps & 0xFFFF) == 0 && sw.Elapsed.TotalSeconds > 60) { err = "TIMEOUT"; break; }
        }
        return (io.Transcript.ToString() + "\n" + io.Pending, err ?? io.Exhausted, io.Status);
    }

    private IEnumerable<string>? Walkthrough()
    {
        var p = Find("Starcross_Commands.txt");
        return p is null ? null : File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#');
    }

    /// <summary>
    /// Kompletter Walkthrough (Walkthroughs\Starcross_Commands.txt aus Starcross_Walkthrough.txt, Text gegen WinFrotz abgeglichen).
    /// Zufallsanteile (Maintenance-Mouse, Warren-Verfolgung, Muelltonne) koennen den Lauf verfehlen -> bis zu 8 Versuche.
    /// </summary>
    [Fact]
    public void Starcross_Walkthrough_endet_als_Galactic_Overlord()
    {
        var cmds = Walkthrough()?.ToList();
        if (Find("Starcross.z3") is null || cmds is null) { _out.WriteLine("SKIP"); return; }
        string flat = "";
        for (int i = 0; i < 8; i++)
        {
            var (t, _, _) = Play(cmds);
            flat = Regex.Replace(t, @"\s+", " ");
            if (flat.Contains("Galactic Overlord")) break;
        }
        Assert.Contains("Galactic Overlord", flat);
        Assert.Contains("The artifact, under your assured control, moves serenely toward Earth", flat);
    }

    [Fact]
    public void Starcross_Dump()
    {
        var f = Environment.GetEnvironmentVariable("STARCROSS_CMDS");
        var o = Environment.GetEnvironmentVariable("STARCROSS_OUT");
        if (Find("Starcross.z3") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var cmds = File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#');
        var want = Environment.GetEnvironmentVariable("STARCROSS_WANT");   // z.B. "mass UM28": Zufalls-UM wiederholen, bis passend (Abgleich mit WinFrotz-Lauf)
        var (t, err, st) = Play(cmds);
        for (int i = 0; !string.IsNullOrEmpty(want) && !t.Contains(want) && i < 300; i++) (t, err, st) = Play(cmds);
        File.WriteAllText(o, t + "\n[STATUS: " + st + "]\n[ERR=" + err + "]\n");
    }
}
