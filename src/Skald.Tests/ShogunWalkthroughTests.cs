using System.Text;
using System.Text.RegularExpressions;
using Skald.Graphic;
using Skald.IO;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Prototyp: Shogun-Walkthrough (GAME\Shogun_Walktrhough.txt) headless gegen GraphicMachine.
/// Ueberspringt automatisch, wenn Story/Walkthrough fehlen.
/// </summary>
public sealed class ShogunWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public ShogunWalkthroughTests(ITestOutputHelper output) => _out = output;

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

    /// <summary>Befehle je Szene (1-basiert) aus dem Walkthrough-Text.</summary>
    internal static Dictionary<int, List<string>> ParseWalkthrough(string text)
    {
        var scenes = new Dictionary<int, List<string>>();
        List<string>? cur = null;
        var header = new Regex(@"SCENE\s*(\d+)\b", RegexOptions.IgnoreCase);
        var cmd = new Regex(@"^[ \*]\*?\s?([A-Z][A-Z0-9 ,'\-\.]*?)(\s{2,}|\t|\s*\[|$)");
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var h = header.Match(line);
            if (h.Success && line.Contains("SHOGUN", StringComparison.OrdinalIgnoreCase))
            {
                cur = scenes[int.Parse(h.Groups[1].Value)] = new List<string>();
                continue;
            }
            if (cur is null || line.Length == 0 || line[0] == '\t') continue;
            if (line.StartsWith("TOTAL") || line.StartsWith("POINTS") || line.StartsWith("FINAL")) continue;
            var m = cmd.Match(line);
            if (!m.Success) continue;
            var c = m.Groups[1].Value.Trim();
            if (c.Length == 0 || c == "GRAPHICS") continue;
            cur.Add(c);
        }
        return scenes;
    }

    internal static Dictionary<int, int> ParseExpectedTotals(string text)
    {
        var res = new Dictionary<int, int>();
        var scene = 0;
        foreach (var raw in text.Split('\n'))
        {
            var h = Regex.Match(raw, @"SCENE\s*(\d+)\b", RegexOptions.IgnoreCase);
            if (h.Success && raw.Contains("SHOGUN", StringComparison.OrdinalIgnoreCase)) { scene = int.Parse(h.Groups[1].Value); continue; }
            var m = Regex.Match(raw, @"(?:SO FAR IN GAME|IN GAME SO FAR|FINAL GAME POINT TOTAL):\s*(\d+)");
            if (m.Success && scene > 0) res[scene] = int.Parse(m.Groups[1].Value);
        }
        return res;
    }

    private sealed class ScriptIO : IGraphicIO
    {
        public readonly Queue<char>   Keys  = new();
        public readonly Queue<string> Lines = new();
        public readonly StringBuilder Transcript = new();
        private readonly StringBuilder[] _win = { new(), new() };
        private int _cur;
        public int  Score { get; private set; } = -1;
        public int  LinesRead;
        public readonly List<int> ScoreAtLine = new();
        public int  KeysRead;
        public int  EmptyKeyPolls;
        private int _pollsAtLastLine;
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
        public void ShowStatusLine(string l, string r) { }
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
            Transcript.Append(_win[0]).Append("\n> ").Append(input).Append('\n');
            _win[0].Clear();
        }
        public string Pending => _win[0].ToString();

        public Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default)
        {
            if (!Lines.TryDequeue(out var l)) { Exhausted = "line"; return Task.FromResult(Result<string>.Fail("INPUT_EXHAUSTED")); }
            _pollsAtLastLine = EmptyKeyPolls; ScoreAtLine.Add(Score); LinesRead++; Flush(l); return Task.FromResult(Result<string>.Ok(l));
        }
        public Task<Result<char>> ReadCharAsync(int timeoutMs = 0, CancellationToken ct = default)
        {
            if (!Keys.TryDequeue(out var c)) { c = '\n'; if (++EmptyKeyPolls - _pollsAtLastLine > 5000) Exhausted = "stuck-on-key"; }
            KeysRead++; Flush("<key " + (int)c + ">"); return Task.FromResult(Result<char>.Ok(c));
        }
    }

    /// <summary>Spielt Szenen 1..lastScene; liefert Score je Szenenende (nach letztem Befehl der Szene).</summary>
    private (Dictionary<int,int> actual, ScriptIO io, string? err) Play(int lastScene)
    {
        var story = Find("Shogun.z6")!;
        var text  = File.ReadAllText(Find("Shogun_Walktrhough.txt")!);
        var scenes = ParseWalkthrough(text);

        var io = new ScriptIO();
        for (var i = 0; i < 4; i++) io.Keys.Enqueue('\n');
        var ends = new List<(int scene, int count)>();
        var total = 0;
        for (var s = 1; s <= lastScene; s++)
        {
            foreach (var c in scenes[s]) { io.Lines.Enqueue(c.ToLowerInvariant()); total++; }
            ends.Add((s, total));
        }

        var machine = new GraphicMachine();
        machine.SetIO(io);
        var blb = Find("Shogun.blb");
        if (blb is not null) { var b = BlorbResourceMap.Load(blb); if (b.IsOk) machine.SetBlorbResources(b.Value!); }
        var boot = machine.Boot(File.ReadAllBytes(story));
        Assert.True(boot.IsOk, boot.Error);

        string? err = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (long steps = 0; steps < 50_000_000; steps++)
        {
            var s = machine.Step();
            if (!s.IsOk) { err = s.Error; break; }
            if (!s.Value) { err = "QUIT"; break; }
            if (io.Exhausted is not null) break;               // Skript abgespielt
            if ((steps & 0xFFFF) == 0 && sw.Elapsed.TotalSeconds > 60) { err = "TIMEOUT"; break; }
        }
        _out.WriteLine($"Zeit={sw.Elapsed.TotalSeconds:F1}s err={err} lines={io.LinesRead}/{total} keyPolls={io.EmptyKeyPolls} score(letzter Prompt)={io.Score}");

        var actual = new Dictionary<int,int>();
        foreach (var (scene, count) in ends)
            actual[scene] = count < io.ScoreAtLine.Count ? io.ScoreAtLine[count] : io.Score;
        return (actual, io, err);
    }

    /// <summary>
    /// Szenen 1-9 sind laut Walkthrough ohne Zufallsabhaengigkeit durchspielbar (Szene 4: Strohhalm-Zufall,
    /// bisher stabil). Ab Szene 10 (Osaka-Labyrinth, zufaelliges Layout) ist das Skript nicht mehr 1:1 abspielbar.
    /// </summary>
    [Fact]
    public void Shogun_Scenes1To9_Walkthrough_ScoreMatches()
    {
        var wt = Find("Shogun_Walktrhough.txt");
        if (Find("Shogun.z6") is null || wt is null) { _out.WriteLine("SKIP: Shogun-Dateien fehlen"); return; }
        var expected = ParseExpectedTotals(File.ReadAllText(wt));
        var (actual, io, err) = Play(9);
        foreach (var k in actual.Keys.OrderBy(x => x)) _out.WriteLine($"Szene {k}: erwartet {expected[k]}, erreicht {actual[k]}");
        var t = io.Transcript.ToString();
        _out.WriteLine(t[Math.Max(0, t.Length - 2000)..]);
        for (var k = 1; k <= 9; k++) Assert.True(expected[k] == actual[k], $"Szene {k}: erwartet {expected[k]}, erreicht {actual[k]} (err={err})");
    }
}
