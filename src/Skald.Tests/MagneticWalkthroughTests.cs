using System.Text;
using Skald.Magnetic;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Magnetic Scrolls headless against <see cref="MagneticEmulator"/>: plays the solution scripts of the
/// Magnetic interpreter (Walkthroughs\Magnetic\*.rec, from github.com/DavidKinder/Magnetic, GPL) with seed 12345.
/// The story files stay local in GAME\MagneticScrolls; tests skip when they are missing.
/// Dump: MAGNETIC_GAME=pawnall/pawn MAGNETIC_REC=Pawn.rec MAGNETIC_OUT=&lt;file&gt;.
/// </summary>
public sealed class MagneticWalkthroughTests
{
    private readonly ITestOutputHelper _out;
    public MagneticWalkthroughTests(ITestOutputHelper output) => _out = output;

    internal sealed class Host : IMagneticHost
    {
        public readonly StringBuilder Text = new(), Status = new();
        public readonly List<string> Fatals = [];
        public int Pictures, PictureFailures;
        public readonly List<string> Failed = [];
        public MagneticEmulator Emu = null!;
        readonly Queue<string> _lines;
        string _cur = "";
        int _pos;
        readonly Dictionary<string, byte[]> _saves = [];
        public Host(IEnumerable<string> lines) => _lines = new(lines);
        public bool InputExhausted { get; private set; }

        public void PutChar(byte c) => Text.Append((char)c);
        public void StatusChar(byte c) => Status.Append((char)c);
        public void Flush() { }
        public byte GetChar(bool trans)
        {
            if (_pos == 0)
            {
                if (_lines.Count == 0) { InputExhausted = true; Emu.Stop(); return 1; }
                _cur = _lines.Dequeue();
                if (_cur == "#seed" && _lines.Count > 0)
                {
                    Emu.Seed(uint.Parse(_lines.Dequeue()));   // like Magnetic's script playback: reseed, then an empty line
                    _cur = "";
                }
                Text.Append(_cur).Append('\n');   // echo like a terminal
                if (trans && _cur.Trim() == "#undo") return 0;
                _cur += "\n";
            }
            var c = (byte)_cur[_pos++];
            if (c == '\n') _pos = 0;
            return c;
        }
        public void ShowPicture(uint c, byte mode)
        {
            if (mode == 0) return;
            if (Emu.Extract(c) is { Width: > 0, Height: > 0 }) Pictures++; else { PictureFailures++; Failed.Add(Emu.PictureKey(c)); }
        }
        public bool SaveFile(string? name, byte[] data) { _saves[name ?? ""] = data; return true; }
        public byte[]? LoadFile(string? name, int size) => _saves.GetValueOrDefault(name ?? "");
        public void Fatal(string text) => Fatals.Add(text);
    }

    internal static string? GameFile(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "GAME", "MagneticScrolls", rel);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>Runs the story <paramref name="game"/> (e.g. "pawnall/pawn") with the commands of a .rec script.</summary>
    internal static Host Play(string game, string rec, long maxSteps = 400_000_000)
    {
        var mag = GameFile(game + ".mag")!;
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Walkthroughs", "Magnetic", rec)).ToList();
        var host = new Host(lines);
        var emu = new MagneticEmulator(host);
        host.Emu = emu;
        byte[]? Opt(string ext) => GameFile(game + ext) is { } f ? File.ReadAllBytes(f) : null;
        Assert.True(emu.Init(File.ReadAllBytes(mag), Opt(".gfx"), Opt(".hnt"), Opt(".snd")));
        emu.Seed(12345);
        for (long i = 0; i < maxSteps && emu.Step(); i++) ;
        return host;
    }

    [Theory]
    [InlineData("pawnall/pawn", "Pawn.rec")]
    [InlineData("guildall/guild", "Guild.rec")]
    [InlineData("guildmwall/cguild", "GuildColl.rec")]
    [InlineData("corruptall/corrupt", "Corrupt.rec")]
    [InlineData("corrmwall/ccorrupt", "Corrupt.rec")]
    [InlineData("fishall/fish", "Fish.rec")]
    [InlineData("fishmwall/cfish", "FishColl.rec")]
    [InlineData("mythall/myth", "Myth.rec")]
    [InlineData("wonderall/wonder", "Wonder.rec")]
    public void Magnetic_Walkthrough_Completes(string game, string rec)
    {
        if (GameFile(game + ".mag") is null) { _out.WriteLine("SKIP"); return; }
        var h = Play(game, rec);
        var t = h.Text.ToString();
        _out.WriteLine(t.Length > 4000 ? t[^4000..] : t);
        Assert.Empty(h.Fatals);
        Assert.True(h.InputExhausted, "game stopped before the script ended");
        Assert.All(h.Failed, k => Assert.Equal("nopic", k));   // Magnetic Windows Corruption asks for "nopic", which the .gfx does not contain
        Assert.True(h.Pictures > 0);
    }

    /// <summary>
    /// Jinxter: the solution script ends on purpose with the bus death after the bracelet scene. Checked against the
    /// reference interpreter (ClaudeTools/MagneticWindows/Magnetic.exe, File > Playback): word-identical transcript.
    /// </summary>
    [Fact]
    public void Magnetic_Jinxter_MatchesReferenceEnding()
    {
        if (GameFile("jinxterall/jinxter.mag") is null) { _out.WriteLine("SKIP"); return; }
        var h = Play("jinxterall/jinxter", "Jinxter.rec");
        var t = System.Text.RegularExpressions.Regex.Replace(h.Text.ToString(), @"\s+", " ");
        Assert.Empty(h.Fatals);
        Assert.True(h.InputExhausted);
        Assert.Equal(0, h.PictureFailures);
        Assert.Contains("As you clasp the bracelet securely to the probing wrist of Jannedor", t);
        Assert.Contains("You are carrying a cheese sandwich.", t);
        Assert.Contains("Then you are run over. Congratulations. You have died.", t);
    }

    [Fact]
    public void Magnetic_StatusLine_PawnRoomAndScore()
    {
        if (GameFile("pawnall/pawn.mag") is null) { _out.WriteLine("SKIP"); return; }
        // MagneticMachine must reserve the status row (terminal only draws it then) and pass room | score/moves
        var io = new MockIO();
        io.EnqueueLine("e");
        var mm = new MagneticMachine(io, GameFile("pawnall/pawn.mag")!, Path.GetTempPath());
        Assert.True(mm.Boot(File.ReadAllBytes(GameFile("pawnall/pawn.mag")!)).IsOk);
        for (int i = 0; i < 500 && !io.StatusHistory.Any(s => s.StartsWith("Grassy", StringComparison.OrdinalIgnoreCase)); i++) mm.Step();
        Assert.Equal(1, io.SplitLines);
        Assert.Contains(io.StatusHistory, s => s.StartsWith("ON THE PATH|0/"));
        Assert.Contains(io.StatusHistory, s => s.StartsWith("GRASSY WILDERNESS|0/"));
    }

    [Fact]
    public void Magnetic_Restart_AfterInput_ShowsIntroAgain()
    {
        if (GameFile("pawnall/pawn.mag") is null) { _out.WriteLine("SKIP"); return; }
        // web restart: Step must return after each input line, otherwise the next read blocks before Restart runs
        var io = new MockIO();
        io.EnqueueLine("e");
        var mm = new MagneticMachine(io, GameFile("pawnall/pawn.mag")!, Path.GetTempPath());
        Assert.True(mm.Boot(File.ReadAllBytes(GameFile("pawnall/pawn.mag")!)).IsOk);
        Assert.True(mm.Step().Value);   // reads "e" and returns before the next prompt
        Assert.True(mm.Restart().IsOk);
        io.PrintedLines.Clear();
        io.EnqueueLine("look");
        for (int i = 0; i < 50 && !io.Output.Contains("ON THE PATH", StringComparison.OrdinalIgnoreCase); i++) mm.Step();
        Assert.Contains("on the path", io.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Magnetic_Dump()
    {
        string? g = Environment.GetEnvironmentVariable("MAGNETIC_GAME"), r = Environment.GetEnvironmentVariable("MAGNETIC_REC"),
                o = Environment.GetEnvironmentVariable("MAGNETIC_OUT");
        if (string.IsNullOrEmpty(g) || string.IsNullOrEmpty(r) || string.IsNullOrEmpty(o) || GameFile(g + ".mag") is null) { _out.WriteLine("SKIP"); return; }
        var h = Play(g, r);
        File.WriteAllText(o, h.Text + $"\n[STATUS: {h.Status}]\n[FATAL: {string.Join("; ", h.Fatals)}]\n[PICS: {h.Pictures} ok, {h.PictureFailures} failed ({string.Join(",", h.Failed)}), input exhausted={h.InputExhausted}]\n");
    }
}
