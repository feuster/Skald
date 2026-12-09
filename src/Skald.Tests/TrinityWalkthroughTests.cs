using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Trinity (V4, Release 12/860926) headless gegen ClassicMachine(4): Befehle aus Walkthroughs\Trinity_Commands.txt,
/// Punkte und Raeume ermittelt aus dem ZIL-Quellcode (eblong.com/infocom, trinity-r12).
/// Ueberspringt automatisch, wenn die Story fehlt. Dump-Test: TRINITY_CMDS=&lt;Befehlsdatei&gt; TRINITY_OUT=&lt;Transkript&gt;.
/// </summary>
public sealed class TrinityWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public TrinityWalkthroughTests(ITestOutputHelper output) => _out = output;

    private static (string transcript, string? err, string status) Play(IEnumerable<string> cmds)
        => StarcrossWalkthroughTests.Play(cmds, "trinity.z4", 4);

    /// <summary>
    /// V4 gameplay: buy crumbs (1 point), timed gust of wind (I-BLOW) blows the umbrella into the tree,
    /// knock it down with the soccer ball and take it (5 points) -> 7 of 100.
    /// </summary>
    [Fact]
    public void Trinity_Prolog_UmbrellaFromTree_7Points()
    {
        var p = StarcrossWalkthroughTests.Find("Trinity_Commands.txt");
        if (StarcrossWalkthroughTests.Find("trinity.z4") is null || p is null) { _out.WriteLine("SKIP"); return; }
        var (t, err, _) = Play(File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#'));
        var flat = Regex.Replace(t, @"\s+", " ");
        _out.WriteLine(t.Length > 3000 ? t[^3000..] : t);

        Assert.Equal("line", err);   // ran through all commands, now waiting for the next one
        Assert.Contains("\"Bless yer,\" coos the bird woman", flat);
        Assert.Contains("A strong gust of wind snatches the umbrella", flat);
        Assert.Contains("then tumbles out of the tree and lands at your feet", flat);
        Assert.Contains("[Your score is 7 points out of 100, in 16 moves.", flat);
    }

    [Fact]
    public void Trinity_Dump()
    {
        var f = Environment.GetEnvironmentVariable("TRINITY_CMDS");
        var o = Environment.GetEnvironmentVariable("TRINITY_OUT");
        if (StarcrossWalkthroughTests.Find("trinity.z4") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var (t, err, st) = Play(File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#'));
        File.WriteAllText(o, t + "\n[STATUS: " + st + "]\n[ERR=" + err + "]\n");
    }
}
