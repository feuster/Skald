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
[Collection(nameof(JourneyWalkthroughTests))]
public sealed class JourneyWalkthroughTests
{
    /// <summary>Seed per SKALD_RANDOM_SEED (prozessweit) -> nicht parallel zu anderen Tests.</summary>
    [CollectionDefinition(nameof(JourneyWalkthroughTests), DisableParallelization = true)]
    public sealed class SerialCollection { }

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

        public int  ScreenWidth => 128;
        public int  ScreenHeight => 40;
        public bool SupportsColor => false;
        public bool GameOwnsColors { get; set; }
        public int  FontPixelWidth  => 10;
        public int  FontPixelHeight => 20;
        public bool ManualWindow0Scroll { get; set; }

        private readonly char[,] _grid = new char[40, 128];
        private readonly bool[,] _rev = new bool[40, 128];
        private int _r = 1, _c = 1; private bool _isRev;
        /// <summary>Fenster-1-Bildschirm als Text; Reverse-Zellen (Auswahl) in [ ].</summary>
        public string Screen()
        {
            var sb = new StringBuilder();
            for (int r = 0; r < 40; r++)
            {
                var line = new StringBuilder(); bool any = false;
                for (int c = 0; c < 128; c++)
                {
                    var ch = _grid[r, c]; if (ch == 0) ch = (char)32; else any = true;
                    line.Append(_rev[r, c] && ch != 32 ? char.ToUpperInvariant(ch) == ch ? ch : ch : ch);
                }
                if (any) sb.Append(r).Append(": ").AppendLine(line.ToString().TrimEnd());
            }
            return sb.ToString();
        }
        public string Reversed()
        {
            var sb = new StringBuilder();
            for (int r = 0; r < 40; r++)
            {
                var run = new StringBuilder();
                for (int c = 0; c < 128; c++)
                    if (_rev[r, c] && _grid[r, c] != 0) run.Append(_grid[r, c]);
                    else if (run.Length > 0) { sb.Append(r).Append(":").Append(run).Append("; "); run.Clear(); }
            }
            return sb.ToString();
        }

        public readonly List<string> Ev = new(); public readonly List<string> Hi = new(); private int _evMark;
        public void Print(string t)
        {
            if (_cur != 0) Ev.Add($"w{_cur}{(_isRev ? "R" : "")}:{t.Replace((char)10, (char)126)}");
            if (_cur != 0)
                foreach (var ch in t)
                {
                    if (ch == (char)10) { _r++; _c = 1; continue; }
                    if (_r >= 1 && _r <= 40 && _c >= 1 && _c <= 128) { _grid[_r - 1, _c - 1] = ch; _rev[_r - 1, _c - 1] = _isRev; }
                    _c++;
                }
            if (Log.Count < 60) Log.Add($"w{_cur}:{t.Replace('\n', '~')}");
            if (_cur == 0) Text.Append(t);
            else if (t.Length > 1) Menu.Append(t).Append('|');
        }
        public void PrintLine() { if (_cur == 0) Text.Append('\n'); }
        public void SetTextStyle(TextStyle s) { _isRev = s != TextStyle.Roman; }
        public void SetColor(ZColor f, ZColor b) { }
        public void ShowStatusLine(string l, string r) { }
        public void SplitWindow(int n) { }
        public void SetWindow(int w) { _cur = w == 0 ? 0 : 1; }
        public void EraseWindow(int w) { if (w == 1 || w == -1) { Array.Clear(_grid); Array.Clear(_rev); } }
        public void SetCursor(int r, int c) { _r = (Math.Max(r, 1) - 1) / 20 + 1; _c = (Math.Max(c, 1) - 1) / 10 + 1; }
        public void SetBuffering(bool b) { }
        public void SetTranscript(TextWriter? w) { }
        public void SetCommandRecording(TextWriter? w) { }
        public void SetCommandPlayback(TextReader? r) { }
        public void DrawPicture(int n, byte[]? d, int x, int y) { }
        public void ErasePictureArea(int x, int y, int h, int w) { }
        public void ApplyWindowLayout(WindowLayout[] w) { }

        public Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default)
        {
            Exhausted = "line";
            return Task.FromResult(Result<string>.Fail("INPUT_EXHAUSTED"));
        }
        public Task<Result<char>> ReadCharAsync(int timeoutMs = 0, CancellationToken ct = default)
        {
            if (!Keys.TryDequeue(out var c)) { Exhausted = "keys"; Hi.Add(string.Join(",", Ev.Skip(_evMark).Where(x => x.StartsWith("w1R") && x.Trim().Length > 4).Select(x => x.Substring(4)).Distinct())); return Task.FromResult(Result<char>.Fail("INPUT_EXHAUSTED")); }
            KeysRead++; TextLenAtKey.Add(Text.Length);
            Hi.Add(string.Join(",", Ev.Skip(_evMark).Where(x => x.StartsWith("w1R") && x.Trim().Length > 4).Select(x => x.Substring(4)).Distinct()) is var h && h.Length > 0 ? h : "-"); _evMark = Ev.Count;
            return Task.FromResult(Result<char>.Ok(c));
        }
    }

    /// <summary>Spielt das Tastenskript mit Seed 1 (Zufall z.B. Bergroute deterministisch); liefert IO und ggf. Fehler.</summary>
    private (JourneyIO io, string? err) Play(string script)
    {
        var old = Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED");
        Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", "1");
        try { return PlaySeeded(script); }
        finally { Environment.SetEnvironmentVariable("SKALD_RANDOM_SEED", old); }
    }

    private (JourneyIO io, string? err) PlaySeeded(string script)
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

    /// <summary>Weg: Proceed, Minar spaeht links, rechter Pfad (r), Minar spaeht (Steinhuegel), Praxix: Examine bodies
    /// (Feuer- und Wasser-Essenz, noetig fuer Glow in der Cave), Proceed, Minar spaeht, Follow Smoke (f).
    /// Nach einer Aktion bleibt der Cursor in der Befehlsspalte (Cast); RIGHT = Examine, Leertaste = zurueck in Spalte 1.</summary>
    private const string PathToSmoke = " LEFT UP ENTER SPACE DOWN DOWN ENTER LEFT r SPACE DOWN ENTER RIGHT ENTER ENTER SPACE p SPACE DOWN DOWN ENTER LEFT f";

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

    /// <summary>Esher: Examine stream (Cursor startet in Spalte 1; Leertaste -> Befehlsspalte, erste Zeile Bergon).</summary>
    private const string StreamExamine = " SPACE DOWN ENTER ENTER";
    /// <summary>Find Gold zweimal (ENTER wiederholt den Befehl; nach Examine sitzt der Cursor in Spalte 1).</summary>
    private const string StreamFindGoldTwice = " SPACE DOWN ENTER ENTER";
    /// <summary>Praxix: Cast -> Elevation -> at Tag. Spruchliste seit den Essenzen in zwei Spalten zu je 5 Zeilen
    /// (Flare, Glow, Blaze, Lightning, Mud | Elevation, Tremor, Rain, Wind, [cancel]) -> Elevation = RIGHT;
    /// Zielliste Bergon, Esher, Minar, Tag.</summary>
    private const string StreamElevationAtTag = " SPACE DOWN ENTER RIGHT ENTER DOWN DOWN DOWN ENTER";

    [Fact]
    public void Journey_Stream_ElevationAtTag()
    {
        if (Find("Journey.z6") is null) return;
        var pre = Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed;
        var (a, _) = Play(pre);
        var (io, err) = Play(pre + StreamExamine + StreamFindGoldTwice + StreamElevationAtTag);
        Assert.Null(err);
        var t = io.Text.ToString().Substring(a.Text.Length);
        Assert.Contains("icy mountain waters", t);          // Examine stream
        Assert.Contains("searched in vain for gold", t);    // 2x Find Gold
        Assert.Contains("levitate spell", t);               // Elevation auf Tag -> Torrent abgewendet
        Assert.DoesNotContain("Too late!", t);
        Assert.Contains("water essence", t);
        Assert.Contains("our concern turned to alarm", t);  // weiter am See (Minar taucht nicht auf)
    }

    private const string Stream = StreamExamine + StreamFindGoldTwice + StreamElevationAtTag;

    [Fact]
    public void Journey_Lake_Proceed()
    {
        if (Find("Journey.z6") is null) return;
        var pre = Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream;
        var (a, _) = Play(pre);
        var (io, err) = Play(pre + " ENTER");   // Lake: Proceed
        Assert.Null(err);
        var t = io.Text.ToString().Substring(a.Text.Length);
        Assert.Contains("narrow cave through which a warm spring emptied", t);
    }

    private const string Lake = " ENTER";
    /// <summary>Cave: Praxix Cast -> Glow (2. Spruch) -> on staff; Enter Cave; Proceed; Enter Pool (3. Eintrag);
    /// am Tunnelende Leave Tube (statt Return) -> Land der Nymphen.</summary>
    private const string CaveGlowEnterPool = " SPACE ENTER DOWN ENTER ENTER SPACE DOWN ENTER ENTER DOWN DOWN ENTER DOWN ENTER";

    [Fact]
    public void Journey_Cave_GlowEnterPool()
    {
        if (Find("Journey.z6") is null) return;
        var pre = Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + Lake;
        var (a, _) = Play(pre);
        var (io, err) = Play(pre + CaveGlowEnterPool);
        Assert.Null(err);
        var t = io.Text.ToString().Substring(a.Text.Length);
        Assert.Contains("glow with a brilliant red light", t);   // Glow auf den Stab (braucht Feuer-Essenz vom Steinhuegel)
        Assert.Contains("deep, warm pool", t);
        Assert.Contains("land of the Nymphs", t);
        Assert.Contains("there, to my surprise, was Minar", t);
        Assert.Contains("Stand|Hide|", io.Menu.ToString());     // naechste Szene: Nymphen
    }

    /// <summary>Nymphen: Hide (RIGHT ENTER); Wide Path (w), links in die stinkende Hoehle (l), Fackel nehmen;
    /// Back, rechts in die Schatzkammer (r), Amulett nehmen; Proceed (p) zur Deckelkammer, Deckel heben, Amulett in den
    /// Teich werfen (der Bann haelt Tag sonst in der Schatzkammer); Back, Proceed, Junction (j), Smelly Pool (s),
    /// Dive (d), Amulett aufheben, Surface; Back (b) zu Minar, To Cave (t) -> zurueck zur Gruppe.
    /// Nach einer Aktion bleibt der Cursor auf dem gewaehlten Befehl; Leertaste wechselt zwischen Spalte 1 und Befehlen.</summary>
    private const string Nymphs = " RIGHT ENTER w l SPACE ENTER ENTER SPACE ENTER r SPACE ENTER ENTER SPACE p SPACE ENTER ENTER ENTER ENTER"
                                + " SPACE ENTER ENTER j s d SPACE ENTER ENTER SPACE ENTER b t";

    [Fact]
    public void Journey_Nymphs_RescueMinar()
    {
        if (Find("Journey.z6") is null) return;
        var pre = Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + Lake + CaveGlowEnterPool;
        var (a, _) = Play(pre);
        var (io, err) = Play(pre + Nymphs);
        Assert.Null(err);
        var t = io.Text.ToString().Substring(a.Text.Length);
        Assert.Contains("ropes which bound together Minar's hands", t);   // Hide
        Assert.Contains("take one of the torches", t);
        Assert.Contains("grasped the amulet", t);
        Assert.Contains("dropped the amulet into the pool", t);
        Assert.Contains("grabbed onto the blue amulet", t);
        Assert.Contains("returning to the shore of the lake", t);
    }

    /// <summary>Fluss: Proceed, Upstream (u), Build Raft (b), Launch Raft (l), 4x Cross (c) bis ans Ufer vor dem Wasserfall
    /// (Upstream am Wasserfall kostet Esher).</summary>
    private const string River = " ENTER u b l c c c c";
    /// <summary>Berg: die Gabelungsroute ist zufaellig (Walkthrough-Folge L,R,R,L,L,L passt nicht); fuer Seed 1 per
    /// Journey_Dump-Suche (JOURNEY_SEARCH=forks) gefunden. Falsche Wege toeten Esher und fuehren zurueck zum Ausgangspunkt.</summary>
    private const string Mountain = " l l l r r r";

    [Fact]
    public void Journey_River_Mountain_ReachAstrix()
    {
        if (Find("Journey.z6") is null) return;
        var pre = Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + Lake + CaveGlowEnterPool + Nymphs;
        var (a, _) = Play(pre);
        var (io, err) = Play(pre + River + Mountain);
        Assert.Null(err);
        var t = io.Text.ToString().Substring(a.Text.Length);
        Assert.Contains("lash them together with some of the rope", t);   // Floss (Seil aus dem Rucksack)
        Assert.Contains("Bergon swung himself off the raft", t);          // sicher ueber den Fluss
        Assert.DoesNotContain("Esher met his end", t);
        Assert.Contains("Yes, this is the Nymph Stone", t);               // Ende Teil I bei Astrix
        Assert.Contains("entrance to the Dwarves' kingdom", t);
    }

    /// <summary>Diagnose: spielt bis zur Cave-Szene plus Env JOURNEY_KEYS und gibt Fenster 1, Hervorhebungen
    /// und Textende aus (dotnet test --filter Journey_Dump --logger "console;verbosity=detailed"). Ohne Env: nichts.</summary>
    [Fact]
    public void Journey_Dump()
    {
        var keys = Environment.GetEnvironmentVariable("JOURNEY_KEYS");
        if (keys is null || Find("Journey.z6") is null) return;
        var pre = Environment.GetEnvironmentVariable("JOURNEY_FROM") switch
        {
            "tavern" => Intro + ShopBuyMap + TavernAcceptMinar,
            "stream" => Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed,
            "nymphs" => Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + Lake + CaveGlowEnterPool,
            "river" => Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + Lake + CaveGlowEnterPool + Nymphs,
            _ => Intro + ShopBuyMap + TavernAcceptMinar + PathToSmoke + HutKnockTruthLook + HutProceed + Stream + " ENTER",
        };
        var (a, _) = Play(pre);
        if (Environment.GetEnvironmentVariable("JOURNEY_SEARCH") == "forks")
        {
            // Tiefensuche l/r ab pre+keys: Zweig tot, wenn die Gruppe zum Ausgangspunkt zurueckkehrt
            var stack = new Stack<string>(new[] { "" });
            while (stack.Count > 0)
            {
                var path = stack.Pop();
                var (s, _) = Play(pre + " " + keys + path);
                var nt = s.Text.ToString().Substring(a.Text.Length);
                if (path.Length > 0 && (nt.Contains("starting point") || nt.Contains("Give Up"))) { _out.WriteLine($"tot: {path}"); continue; }
                var menu = s.Menu.ToString(); var tail = menu[Math.Max(0, menu.Length - 200)..];
                if (path.Length >= 2 * 10 || !(tail.Contains("Left|") && tail.Contains("Right|")))
                { _out.WriteLine($"=== ZIEL? {path} ==="); _out.WriteLine(nt[Math.Max(0, nt.Length - 1500)..]); break; }
                stack.Push(path + " r"); stack.Push(path + " l");
            }
            return;
        }
        var (io, err) = Play(pre + " " + keys);
        _out.WriteLine($"=== err={err} ===");
        _out.WriteLine("--- Fenster 1 ---"); _out.WriteLine(io.Screen());
        // Hi[i] = Fett/Revers-Ausgaben vor dem i-ten read_char, also das Ergebnis der Taste i-1
        var own = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _out.WriteLine("--- Taste -> danach hervorgehoben ---");
        for (int i = 0; i < own.Length; i++)
        {
            int k = a.KeysRead + i + 1;
            _out.WriteLine($"{own[i],-6} -> {(k < io.Hi.Count ? io.Hi[k] : "?")}");
        }
        _out.WriteLine("--- Neuer Text ---"); _out.WriteLine(io.Text.ToString().Substring(a.Text.Length));
    }
}
