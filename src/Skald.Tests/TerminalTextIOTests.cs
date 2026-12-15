using System.Reflection;
using Skald.Config;
using Skald.IO;
using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

/// <summary>Real TerminalIO (V3-V5): transcript, command playback/recording, key mapping. Console.Out is swapped globally.</summary>
[Collection(nameof(TerminalMenuTests))]
public sealed class TerminalTextIOTests : IDisposable
{
    private readonly TextWriter _stdout = Console.Out;
    private readonly StringWriter _raw = new();

    private readonly Spectre.Console.IAnsiConsole _ansi = Spectre.Console.AnsiConsole.Console;

    // Styled text goes through Spectre, whose console still holds the real stdout -> swap it too.
    public TerminalTextIOTests()
    {
        Console.SetOut(_raw);
        Spectre.Console.AnsiConsole.Console = new Spectre.Console.Testing.TestConsole();
    }

    public void Dispose() { Spectre.Console.AnsiConsole.Console = _ansi; Console.SetOut(_stdout); _raw.Dispose(); }

    private sealed class FixedWidthIO : TerminalIO
    {
        public FixedWidthIO(InterpreterConfig? cfg = null) : base(cfg) { }
        public override int ScreenWidth => 60;   // test host has no console
    }

    [Fact]
    public void Transcript_OnlyLowerWindowText()
    {
        // Frotz: only window 0 has the scripting attribute; the V4/V5 status line in window 1 stays out of the transcript.
        var io = new FixedWidthIO { StoryVersion = 5 };
        using var t = new StringWriter();
        io.SetTranscript(t);
        io.SetWindow(1);
        io.Print("Kitchen   Score: 10");
        io.PrintLine();
        io.SetWindow(0);
        io.Print("You are in the kitchen.");
        io.PrintLine();
        io.FlushTranscript();
        Assert.Equal("You are in the kitchen." + Environment.NewLine, t.ToString());
    }

    [Fact]
    public async Task ReadLine_Playback_ReturnsLines_AndTranscriptsAndRecordsThem()
    {
        var io = new FixedWidthIO();
        using var t = new StringWriter();
        using var rec = new StringWriter();
        io.SetTranscript(t);
        io.SetCommandRecording(rec);
        io.SetCommandPlayback(new StringReader("look\nnorth\n"));
        Assert.Equal("look", (await io.ReadLineAsync(80)).Value);
        Assert.Equal("north", (await io.ReadLineAsync(80)).Value);
        var nl = Environment.NewLine;
        Assert.Equal($"look{nl}north{nl}", rec.ToString());
        Assert.Equal($"look{nl}north{nl}", t.ToString());
    }

    [Theory]
    [InlineData(ConsoleKey.Enter, '\r', '\n')]
    [InlineData(ConsoleKey.UpArrow, '\0', (char)129)]
    [InlineData(ConsoleKey.RightArrow, '\0', (char)132)]
    [InlineData(ConsoleKey.F1, '\0', (char)133)]
    [InlineData(ConsoleKey.F12, '\0', (char)144)]
    [InlineData(ConsoleKey.Backspace, '\b', '\b')]
    [InlineData(ConsoleKey.Escape, (char)27, (char)27)]
    [InlineData(ConsoleKey.A, 'a', 'a')]
    public void KeyToReadChar_MapsToZscii(ConsoleKey key, char keyChar, char expected)
    {
        var m = typeof(TerminalIO).GetMethod("KeyToReadChar", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(expected, (char)m.Invoke(null, new object[] { new ConsoleKeyInfo(keyChar, key, false, false, false) })!);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void SetColor_TakesGameColoursOnlyWhenAllowed(bool allow, bool owns)
    {
        var io = new FixedWidthIO(new InterpreterConfig { AllowGameColors = allow });
        io.SetColor(new ZColor(3), new ZColor(5));
        Assert.Equal(owns, io.GameOwnsColors);
    }
}
