using System.Text;
using Skald.Level9;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Level 9 interpreter test suite (Walkthroughs/Level9, from github.com/DavidKinder/Level9 Data/L9TestSuite):
/// each script is played like l9test.c (#play, 76-column word wrap) and the output must equal the reference.
/// The game files stay local: GAME\Level9\TestSuite\&lt;name&gt;.dat, or the BBC files named in <see cref="Known"/>.
/// Dump: LEVEL9_GAME=&lt;file&gt; LEVEL9_SCRIPT=&lt;file&gt; LEVEL9_OUT=&lt;file&gt;.
/// </summary>
public sealed class Level9TestSuiteTests
{
    readonly ITestOutputHelper _out;
    public Level9TestSuiteTests(ITestOutputHelper output) => _out = output;

    static readonly Dictionary<string, string> Known = new()
    {
        ["adventure_quest_v1"] = "BBC/Adventure Quest.l9",
        ["dungeon_adventure_v1"] = "BBC/Dungeon Adventure.l9",
        ["lords_of_time_v1"] = "BBC/Lords of Time.l9",
        ["snowball_v1"] = "BBC/Snowball.l9",
    };

    internal static string? GameFile(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "GAME", "Level9", rel);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    static string? SuiteGame(string name) => GameFile(Known.GetValueOrDefault(name, $"TestSuite/{name}.dat"));

    /// <summary>The host of l9test.c: text buffered and wrapped at 76 columns, input = "#play" then "#quit".</summary>
    internal sealed class SuiteHost(string script) : ILevel9Host
    {
        const int ScreenWidth = 76;
        readonly char[] _buf = new char[10241];
        int _bufPtr, _column;
        bool _playScript = true;
        public readonly StringBuilder Text = new();

        public void PrintChar(char c)
        {
            if (c == '\r')
            {
                Flush();
                Text.Append('\n');
                _column = 0;
            }
            else if (c is >= ' ' and <= '~')
            {
                if (_bufPtr >= _buf.Length - 1) Flush();
                _buf[_bufPtr++] = c;
            }
        }

        public string? Input()
        {
            Flush();
            if (_playScript) { _playScript = false; return "#play"; }
            return "#quit";
        }

        public char ReadChar(int millis) =>
            new string(_buf, 0, 11).Equals("press space", StringComparison.OrdinalIgnoreCase) ? ' ' : '\0';

        public void Flush()
        {
            if (_bufPtr < 1) return;
            _buf[_bufPtr] = ' ';
            int ptr = 0;
            while (_bufPtr + _column > ScreenWidth)
            {
                int space = ptr, lastspace = space;
                bool searching = true;
                while (searching)
                {
                    while (_buf[space] != ' ') space++;
                    if (space - ptr + _column > ScreenWidth)
                    {
                        space = lastspace;
                        Text.Append(_buf, ptr, space - ptr).Append('\n');
                        _column = 0;
                        space++;
                        if (_buf[space] == ' ') space++;
                        _bufPtr -= space - ptr;
                        ptr = space;
                        searching = false;
                    }
                    else lastspace = space;
                    space++;
                }
            }
            if (_bufPtr > 0)
            {
                Text.Append(_buf, ptr, _bufPtr);
                _column += _bufPtr;
            }
            _bufPtr = 0;
        }

        public bool SaveFile(byte[] data) => false;
        public byte[]? LoadFile() => null;
        public TextReader? OpenScriptFile() => File.Exists(script) ? new StreamReader(script) : null;
    }

    internal static string Play(string game, string script, long maxSteps = 200_000_000)
    {
        var host = new SuiteHost(script);
        var l9 = new Level9Interpreter(host);
        l9.Seed(42);   // before #seed the reference uses the clock: Adventure Quest's wolves may come at once
        Assert.True(l9.LoadGame(game), "not a Level 9 game: " + host.Text);
        long steps = 0;
        while (l9.RunGame() && ++steps < maxSteps) { }
        Assert.True(steps < maxSteps, "game did not end");
        l9.StopGame();
        host.Flush();
        return host.Text.ToString();
    }

    static string Normalize(string s) => string.Join("\n", s.Replace("\r", "").Split('\n'));

    public static IEnumerable<object[]> Scripts() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Walkthroughs", "Level9", "scripts"), "*.txt")
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) }).OrderBy(x => (string)x[0]);

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Level9_TestSuite_MatchesReference(string name)
    {
        if (SuiteGame(name) is not { } game) { _out.WriteLine("SKIP (no game file)"); return; }
        var dir = Path.Combine(AppContext.BaseDirectory, "Walkthroughs", "Level9");
        var actual = Normalize(Play(game, Path.Combine(dir, "scripts", name + ".txt")));
        var expected = Normalize(File.ReadAllText(Path.Combine(dir, "ref", name + ".ref")));
        if (actual != expected)
        {
            var a = actual.Split('\n');
            var e = expected.Split('\n');
            int i = 0;
            while (i < a.Length && i < e.Length && a[i] == e[i]) i++;
            Assert.Fail($"{name}: first difference in line {i + 1}\nexpected: {(i < e.Length ? e[i] : "<end>")}\nactual:   {(i < a.Length ? a[i] : "<end>")}");
        }
    }

    /// <summary>Diagnosis: LEVEL9_INFO = files separated by ';', LEVEL9_OUT = report (A-code version, line pictures, first text).</summary>
    [Fact]
    public void Level9_Info()
    {
        var files = Environment.GetEnvironmentVariable("LEVEL9_INFO");
        var outFile = Environment.GetEnvironmentVariable("LEVEL9_OUT");
        if (string.IsNullOrEmpty(files) || string.IsNullOrEmpty(outFile)) return;
        var sb = new StringBuilder();
        foreach (var f in files.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var host = new SuiteHost("");
            var l9 = new Level9Interpreter(host);
            var ok = l9.LoadGame(f);
            sb.AppendLine($"{f}: ok={ok} v{l9.Version} lineGfx={l9.HasLineGraphics} size={l9.PictureSize} text={host.Text.ToString().Replace('\n', '|')}");
        }
        File.WriteAllText(outFile, sb.ToString());
    }

    [Fact]
    public void Level9_Dump()
    {
        var game = Environment.GetEnvironmentVariable("LEVEL9_GAME");
        var script = Environment.GetEnvironmentVariable("LEVEL9_SCRIPT");
        var outFile = Environment.GetEnvironmentVariable("LEVEL9_OUT");
        if (string.IsNullOrEmpty(game) || string.IsNullOrEmpty(script) || string.IsNullOrEmpty(outFile)) return;
        File.WriteAllText(outFile, Play(game, script));
    }
}
