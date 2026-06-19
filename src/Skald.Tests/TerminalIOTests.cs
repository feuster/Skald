using Skald.Config;
using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

public sealed class TerminalIOTests
{
    // We can't test the actual console output easily, but we CAN test
    // MockIO behaviour and the word-wrap logic indirectly via the
    // column tracking.

    [Fact]
    public void MockIO_Print_CapturesOutput()
    {
        var io = new MockIO();
        io.Print("hello");
        io.Print(" world");
        Assert.Equal("hello world", io.Output);
    }

    [Fact]
    public void MockIO_PrintLine_AddsNewline()
    {
        var io = new MockIO();
        io.Print("line");
        io.PrintLine();
        Assert.Contains("\n", io.Output);
    }

    [Fact]
    public async Task MockIO_ReadLine_ReturnsEnqueued()
    {
        var io = new MockIO();
        io.EnqueueLine("north");
        var r = await io.ReadLineAsync(80);
        Assert.True(r.IsOk);
        Assert.Equal("north", r.Value);
    }

    [Fact]
    public async Task MockIO_ReadLine_EmptyQueue_ReturnsEmpty()
    {
        var io = new MockIO();
        var r  = await io.ReadLineAsync(80);
        Assert.True(r.IsOk);
        Assert.Equal(string.Empty, r.Value);
    }

    [Fact]
    public async Task MockIO_ReadChar_ReturnsEnqueued()
    {
        var io = new MockIO();
        io.EnqueueChar('y');
        var r = await io.ReadCharAsync();
        Assert.True(r.IsOk);
        Assert.Equal('y', r.Value);
    }

    [Fact]
    public void MockIO_ShowStatusLine_RecordsHistory()
    {
        var io = new MockIO();
        io.ShowStatusLine("West of House", "Score: 0  Moves: 1");
        Assert.Single(io.StatusHistory);
        Assert.Contains("West of House", io.StatusHistory[0]);
    }

    [Fact]
    public void MockIO_GameOwnsColors_DefaultFalse()
    {
        var io = new MockIO();
        Assert.False(io.GameOwnsColors);
    }

    [Fact]
    public void MockIO_SetTextStyle_DoesNotThrow()
    {
        var io = new MockIO();
        var ex = Record.Exception(() => io.SetTextStyle(Skald.IO.TextStyle.Bold));
        Assert.Null(ex);
    }

    [Fact]
    public void MockIO_MultipleLines_AllCaptured()
    {
        var io = new MockIO();
        io.Print("West of House");
        io.PrintLine();
        io.Print("There is a small mailbox here.");
        Assert.Contains("West of House", io.Output);
        Assert.Contains("There is a small mailbox here.", io.Output);
    }

    [Fact]
    public void MockIO_ScreenDimensions_DefaultValues()
    {
        var io = new MockIO();
        Assert.Equal(80, io.ScreenWidth);
        Assert.Equal(24, io.ScreenHeight);
    }
}
