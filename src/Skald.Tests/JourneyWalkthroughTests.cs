using System.Text;
using Skald.Graphic;
using Skald.IO;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Journey-Walkthrough (GAME\Journey_Walkthrough.txt, Teil I) headless gegen GraphicMachine.
/// Journey ist menuegesteuert: die Eingabe sind read_char-Tastencodes (Pfeile 129-132, Enter 13,
/// Leertaste, Anfangsbuchstaben der Eintraege der ersten Spalte), keine Textzeilen.
/// Ueberspringt automatisch, wenn Journey.z6 fehlt.
/// </summary>
public sealed class JourneyWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public JourneyWalkthroughTests(ITestOutputHelper output) => _out = output;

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

    /// <summary>Taste als Token: UP DOWN LEFT RIGHT ENTER SPACE oder einzelne Zeichen.</summary>
    internal static char Key(string token) => token switch
    {
        "UP" => (char)129, "DOWN" => (char)130, "LEFT" => (char)131, "RIGHT" => (char)132,
        "ENTER" => '\n', "SPACE" => ' ',
        _ => token.Length == 1 ? token[0] : throw new ArgumentException("Unbekannte Taste: " + token)
    };

    private sealed class JourneyIO : IGraphicIO
    {
        public readonly Queue<char> Keys = new();
        public readonly StringBuilder Text = new();          // Fenster 0 (Geschichte)
        public readonly StringBuilder Menu = new();          // Fenster 1 (Rahmen/Menue), nur Text >1 Zeichen
        public readonly List<int> TextLenAtKey = new();      // Laenge von Text beim jeweils n-ten read_char
        public readonly List<string> Log = new();            // Diagnose: alle Prints mit Fenster
        public int KeysRead;
        public string? Exhausted;
        private int _cur;
        private int _winLayoutCalls;

        public int  ScreenWidth => 128;
        public int  ScreenHeight => 40;
        public bool SupportsColor => false;
        public bool GameOwnsColors { get; set; }
        public int  FontPixelWidth  => 10;
        public int  FontPixelHeight => 20;
        public bool ManualWindow0Scroll { get; set; }

        public void Print(string t)
        {
            if (Log.Count < 60) Log.Add($"w{_cur}:{t.Replace('\n', '~')}");
            if (_cur == 0) Text.Append(t);
            else if (t.Length > 1) Menu.Append(t).Append('|');
        }
        public void PrintLine() { if (_cur == 0) Text.Append('\n'); }
        public void SetTextStyle(TextStyle s) { }
        public void SetColor(ZColor f, ZColor b) { }
        public void ShowStatusLine(string l, string r) { }
        public void SplitWindow(int n) { }
        public void SetWindow(int w) { _cur = w == 0 ? 0 : 1; }
        public void EraseWindow(int w) { }
        public void SetCursor(int r, int c) { }
        public void SetBuffering(bool b) { }
        public void SetTranscript(TextWriter? w) { }
        public void SetCommandRecording(TextWriter? w) { }
        public void SetCommandPlayback(TextReader? r) { }
        public void DrawPicture(int n, byte[]? d, int x, int y) { }
        public void ErasePictureArea(int x, int y, int h, int w) { }
        public void ApplyWindowLayout(WindowLayout[] w) { _winLayoutCalls++; }

        public Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default)
        {
            Exhausted = "line";
            return Task.FromResult(Result<string>.Fail("INPUT_EXHAUSTED"));
        }
        public Task<Result<char>> ReadCharAsync(int timeoutMs = 0, CancellationToken ct = default)
        {
            if (!Keys.TryDequeue(out var c)) { Exhausted = "keys"; return Task.FromResult(Result<char>.Fail("INPUT_EXHAUSTED")); }
            KeysRead++; TextLenAtKey.Add(Text.Length);
            return Task.FromResult(Result<char>.Ok(c));
        }
    }

    /// <summary>Spielt das Tastenskript; liefert IO (Text/Menue) und ggf. Fehler.</summary>
    private (JourneyIO io, string? err) Play(string script)
    {
        var story = Find("Journey.z6");
        Assert.NotNull(story);
        var io = new JourneyIO();
        foreach (var tok in script.Split(' ', StringSplitOptions.RemoveEmptyEntries)) io.Keys.Enqueue(Key(tok));

        var machine = new GraphicMachine();
        machine.SetIO(io);
        var blb = Find("Journey.blb");
        if (blb is not null) { var b = BlorbResourceMap.Load(blb); if (b.IsOk) machine.SetBlorbResources(b.Value!); }
        var boot = machine.Boot(File.ReadAllBytes(story!));
        Assert.True(boot.IsOk, boot.Error);

        string? err = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (long steps = 0; steps < 50_000_000; steps++)
        {
            var s = machine.Step();
            if (!s.IsOk) { err = s.Error; break; }
            if (!s.Value) { err = "QUIT"; break; }
            if (io.Exhausted is not null) break;                // Skript abgespielt
            if ((steps & 0xFFFF) == 0 && sw.Elapsed.TotalSeconds > 60) { err = "TIMEOUT"; break; }
        }
        _out.WriteLine($"Zeit={sw.Elapsed.TotalSeconds:F1}s err={err} keys={io.KeysRead} exhausted={io.Exhausted}");
        _out.WriteLine("--- Log ---"); foreach (var l in io.Log.Take(40)) _out.WriteLine(l);
        _out.WriteLine("--- Menue (Fenster 1, Ende) ---");
        var mm = io.Menu.ToString();
        _out.WriteLine(mm.Length > 400 ? mm[^400..] : mm);
        _out.WriteLine("--- Text (Ende) ---");
        var t = io.Text.ToString();
        _out.WriteLine(t.Length > 1500 ? t[^1500..] : t);
        return (io, err);
    }

    /// <summary>Titel: Restore-Frage mit n, dann zweimal Taste (Titelbild, Intro), dann Start im Startmenue.</summary>
    private const string Intro = "n ENTER ENTER ENTER ENTER ENTER";

    [Fact]
    public void Journey_Intro_ReachesLavos()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro);
        Assert.Null(err);
        Assert.Contains("Lavos", io.Text.ToString());
    }

    private const string ShopBuyMap = " DOWN ENTER SPACE DOWN DOWN ENTER DOWN ENTER LEFT UP ENTER";

    /// <summary>Laden verlassen, Taverne betreten (Look Around, Examine), Minar annehmen.</summary>
    private const string TavernAcceptMinar = " ENTER DOWN ENTER SPACE DOWN ENTER ENTER SPACE ENTER ENTER ENTER ENTER LEFT UP ENTER ENTER";

    [Fact]
    public void Journey_Tavern_AcceptMinar()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro + ShopBuyMap + TavernAcceptMinar);
        Assert.Null(err);
        var t = io.Text.ToString();
        Assert.Contains("Lands End", t);
        Assert.Contains("Minar", t);
        Assert.Contains("Minar|", io.Menu.ToString());   // Minar steht danach im Party-Menue
    }

    /// <summary>Weg: Proceed, Minar spaeht links, rechter Pfad (r), Proceed, Minar spaeht, Follow Smoke (f).</summary>
    private const string PathToSmoke = " LEFT UP ENTER SPACE DOWN DOWN ENTER LEFT r p SPACE DOWN DOWN ENTER LEFT f";

    [Fact]
    public void Journey_Path_FollowSmoke()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke);
        Assert.Null(err);
        var t = io.Text.ToString();
        Assert.Contains("southern route", t);
        Assert.Contains("Minar went on ahead", t);
        Assert.Contains("smoke", t);
    }

    /// <summary>Game -> Controls -> Refresh im ersten Spielbild (Lavos): laut WinFrotz-Gegenprobe bleibt das Textfenster leer,
    /// das Spiel druckt keinen Text neu; Menue und Rahmen werden neu gezeichnet.</summary>
    [Fact]
    public void Journey_Refresh_DoesNotReprintStoryText()
    {
        if (Find("Journey.z6") is null) return;
        var (a, _) = Play(Intro);
        var before = a.Text.Length;
        var (io, err) = Play(Intro + " g DOWN DOWN DOWN ENTER DOWN ENTER");
        Assert.Null(err);
        Assert.Equal(before, io.Text.Length);                         // kein Text in Fenster 0 neu gedruckt
        Assert.Contains("Script On|Refresh|Version|Check Disk", io.Menu.ToString());   // Controls-Untermenue war offen
        Assert.EndsWith("Proceed|", io.Menu.ToString().TrimEnd());    // danach wieder Hauptmenue
    }

    /// <summary>Laden: Enter, Leertaste (Befehlsspalte), Buy, map; danach Exit.</summary>
    [Fact]
    public void Journey_Shop_BuyMap()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro + ShopBuyMap);
        Assert.Null(err);
        var t = io.Text.ToString();
        Assert.Contains("Webba", t);
        Assert.Contains("decided to buy", t);
        Assert.Contains("strange map", t);
    }

    /// <summary>Huette: Knock, Tell Truth (Bergon), Look Around (Minar); danach wieder auf der Hochebene.</summary>
    private const string HutKnockTruthLook = " k ENTER DOWN DOWN DOWN SPACE ENTER";
    /// <summary>Hütte verlassen: Cursor in die Menüspalte und Proceed (Walkthrough: Proceed -> Stream).</summary>
    private const string HutProceed = " RIGHT DOWN DOWN RIGHT ENTER";

    [Fact]
    public void Journey_Hut_TellTruth_LookAround()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook);
        Assert.Null(err);
        var t = io.Text.ToString();
        Assert.Contains("We have journeyed from Lavos", t);   // Tell Truth
        Assert.Contains("There is no Wizard", t);
        Assert.Contains("We left the hut in silence", t);
        Assert.Contains("old Ale House", t);
    }

    [Fact]
    public void Journey_Stream_Arrive()
    {
        if (Find("Journey.z6") is null) return;
        var (io, err) = Play(Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed);
        Assert.Null(err);
        var t = io.Text.ToString();
        Assert.Contains("wide stream", t);
        Assert.Contains("great, white bird", t);
    }
}