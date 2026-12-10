using System.Text;
using System.Text.RegularExpressions;
using Skald.Classic;
using Skald.IO;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Sherlock-Walkthrough (GAME\Sherlock_Walkthrough.txt) headless gegen ClassicMachine(5), Abgleich mit WinFrotz.
/// Ueberspringt automatisch, wenn Story fehlt. Dump-Test: SHERLOCK_CMDS=<Befehlsdatei> SHERLOCK_OUT=<Transkript>.
/// </summary>
public sealed class SherlockWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    private List<string> _lastTimes = new();
    public SherlockWalkthroughTests(ITestOutputHelper output) => _out = output;

    private static string? Find(string name)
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
        internal class ScriptIO : IGraphicIO
    {
        public readonly Queue<string> Inputs = new();
        
        public readonly StringBuilder Transcript = new();
        private readonly StringBuilder[] _win = { new(), new() };
        private int _cur;
        public int  Score { get; private set; } = -1;
        public int  LinesRead;
        public readonly List<int> ScoreAtLine = new();
        public int  KeysRead;
        public string? Exhausted;

        public int  ScreenWidth => 100;
        public int  ScreenHeight => 30;
        public bool SupportsColor => false;
        public bool GameOwnsColors { get; set; }
        public int  FontPixelWidth  => 8;
        public int  FontPixelHeight => 16;

        public void Print(string t)
        {
            if (_cur == 0) _win[0].Append(t);
            else { _win[1].Append(t); var m = Regex.Matches(_win[1].ToString(), @"Score:\s*(\d+)"); if (m.Count > 0) Score = int.Parse(m[^1].Groups[1].Value); }
        }
        public void PrintLine() { if (_cur == 0) _win[0].Append('\n'); else _win[1].Append('\n'); }
        public void SetTextStyle(TextStyle s) { }
        public void SetColor(ZColor f, ZColor b) { }
        public virtual void ShowStatusLine(string l, string r) { }
        public void SplitWindow(int n) { }
        public void SetWindow(int w) { _cur = w == 0 ? 0 : 1; }
        public void EraseWindow(int w) { if (w == 1 || w == -1) _win[1].Clear(); }
        public void SetCursor(int r, int c) { }
        public void SetBuffering(bool b) { }
        public void SetTranscript(TextWriter? w) { }
        public void SetCommandRecording(TextWriter? w) { }
        public void SetCommandPlayback(TextReader? r) { }
        public void DrawPicture(int n, byte[]? d, int x, int y) { }
        public void ErasePictureArea(int x, int y, int h, int w) { }
        public void ApplyWindowLayout(WindowLayout[] w) { }

        private void Flush(string input)
        {
            Last = _win[0].ToString(); Times.Add(input + "\t" + LastTime);
            Transcript.Append(_win[0]).Append("\n> ").Append(input).Append('\n');
            _win[0].Clear();
        }
        public string Last = "";
        public readonly List<string> Times = new();
        private string LastTime { get { var m = Regex.Matches(_win[1].ToString(), @"\d+:\d\d:\d\d [ap]\.m\."); return m.Count > 0 ? m[^1].Value : "?"; } }
        private string? _rep; private string _repRx = ""; private int _repN;
        public string Pending => _win[0].ToString();
        /// <summary>"@if <regex> ? A : B": waehlt A, wenn die letzte Spielausgabe (Fenster 0) oder das bisherige Transkript zur Regex passt, sonst B.</summary>
        private string Resolve(string l)
        {
            if (l.StartsWith("@re "))
            {
                // "@re <regex> => <vorlage mit $1>": letzter Treffer im bisherigen Transkript, $1 = erste Gruppe
                var arrow = l.IndexOf(" => ", StringComparison.Ordinal);
                var ms = Regex.Matches(Transcript.ToString() + Pending, l[4..arrow], RegexOptions.IgnoreCase);
                return ms.Count == 0 ? "?" : l[(arrow + 4)..].Replace("$1", ms[^1].Groups[1].Value);
            }
            if (!l.StartsWith("@if ")) return l;
            var q = l.IndexOf(" ? ", StringComparison.Ordinal); var c = l.LastIndexOf(" : ", StringComparison.Ordinal);
            var rx = l[4..q]; var a = l[(q + 3)..c]; var b = l[(c + 3)..];
            return Regex.IsMatch(Transcript.ToString() + Pending, rx, RegexOptions.IgnoreCase) ? a : b;
        }
        public string Upper { get { var s = Regex.Replace(_win[1].ToString(), @"\s+", " ").Trim(); return s.Length > 90 ? s[^90..] : s; } }

        public Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default)
        {
            string? l;
            if (_rep is not null && _repN < 40 && !Regex.IsMatch(Pending, _repRx, RegexOptions.IgnoreCase)) { _repN++; l = _rep; }
            else {
                _rep = null;
                if (Inputs.TryDequeue(out l) && l.StartsWith("@until ")) { var k = l.IndexOf(" : ", StringComparison.Ordinal); _repRx = l[7..k]; _rep = l[(k + 3)..]; _repN = 0; l = _rep; }
            }
            if (l is null) { Exhausted = "line"; return Task.FromResult(Result<string>.Fail("INPUT_EXHAUSTED")); }
            l = Resolve(l);
            if (l.StartsWith('!')) { Exhausted = "MISMATCH: Spiel erwartet Zeile, Skript liefert Taste " + l; return Task.FromResult(Result<string>.Fail("INPUT_MISMATCH")); }
            ScoreAtLine.Add(Score); LinesRead++; Flush(l); return Task.FromResult(Result<string>.Ok(l));
        }
        public Task<Result<char>> ReadCharAsync(int timeoutMs = 0, CancellationToken ct = default)
        {
            if (!Inputs.TryDequeue(out var k)) { Exhausted = "key"; return Task.FromResult(Result<char>.Fail("INPUT_EXHAUSTED")); }
            if (!k.StartsWith('!')) { Exhausted = "MISMATCH: Spiel erwartet Taste, Skript liefert Zeile " + k; return Task.FromResult(Result<char>.Fail("INPUT_MISMATCH")); }
            var c = k.Length > 1 ? k[1] : '\n';
            KeysRead++; Flush("<key " + (int)c + ">"); return Task.FromResult(Result<char>.Ok(c));
        }
    }

    /// <summary>Spielt die Befehle; Transkript = Fenster-0-Text je Prompt, Fehler/Ende in err.</summary>
    internal (string transcript, string? err) Play(IEnumerable<string> cmds, Skald.IO.ISoundPlayer? sound = null)
    {
        var io = new ScriptIO();
        io.Inputs.Enqueue("!");
        foreach (var c in cmds) io.Inputs.Enqueue(c);
        var machine = new ClassicMachine(5);
        machine.SetIO(io);
        if (sound is not null) machine.SetSoundPlayer(sound);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.Once);
        var boot = machine.Boot(File.ReadAllBytes(Find("Sherlock.z5")!));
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
        _lastTimes = io.Times;
        return (io.Transcript.ToString() + "\n" + io.Pending + "\n[UPPER: " + io.Upper + "]", err ?? io.Exhausted);
    }

    private IEnumerable<string>? Walkthrough()
    {
        var p = Find("Sherlock_Commands.txt");
        return p is null ? null : File.ReadAllLines(p).Where(x => x.Length > 0 && x[0] != '#');
    }

    /// <summary>
    /// Kompletter Walkthrough (Befehle = Walkthroughs\Sherlock_Commands.txt, abgeleitet aus Sherlock_Walkthrough.txt, gegen WinFrotz abgeglichen).
    /// Muss ohne Eingabe-Mismatch (Taste/Zeile) bis zum Ende "100 von 100" laufen; die Taste-Eintraege (!) decken die
    /// "[Press any key to continue.]"-Prompts nach Sound-Ende-Routine ab (ohne Callback laeuft die Liste in einen Mismatch).
    /// </summary>
    [Fact]
    public void Sherlock_Walkthrough_endet_mit_100_Punkten()
    {
        var cmds = Walkthrough();
        if (Find("Sherlock.z5") is null || cmds is null) { _out.WriteLine("SKIP"); return; }
        var (t, err) = Play(cmds);
        var flat = Regex.Replace(t, @"\s+", " ");
        Assert.Contains("Your score is 100 out of 100", flat);
        Assert.Contains("Consulting Detective", flat);
        Assert.Equal("key", err);   // wartet am Ende auf die Auswahl (1) Quit ... (5) Undo
    }

    [Fact]
    public void Sherlock_Interpreter_Header_wie_WinFrotz()
    {
        if (Find("Sherlock.z5") is null) { _out.WriteLine("SKIP"); return; }
        var (t, _) = Play(new[] { "look" });
        Assert.Contains("Interpreter 4 Version F", t);
    }

    [Fact]
    public void Sherlock_Passwort_Wachter_nimmt_aktuelles_Passwort()
    {
        var cmds = Walkthrough();
        if (Find("Sherlock.z5") is null || cmds is null) { _out.WriteLine("SKIP"); return; }
        var (t, _) = Play(cmds);
        Assert.Contains("The guard steps aside as you walk in", Regex.Replace(t, @"\s+", " "));
    }

    [Fact]
    public void Sherlock_Dump()
    {
        var f = Environment.GetEnvironmentVariable("SHERLOCK_CMDS");
        var o = Environment.GetEnvironmentVariable("SHERLOCK_OUT");
        if (Find("Sherlock.z5") is null || string.IsNullOrEmpty(f) || string.IsNullOrEmpty(o)) { _out.WriteLine("SKIP"); return; }
        var cmds = File.ReadAllLines(f).Where(x => x.Length > 0 && x[0] != '#');
        var (t, err) = Play(cmds);
        File.WriteAllText(o, t + "\n[ERR=" + err + "]\n");
        File.WriteAllLines(o + ".times", _lastTimes);
    }
}









