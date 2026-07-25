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

    // Bug #60: body text in window 0 should flow BESIDE an active inline
    // picture (matching every real v6 interpreter, e.g. WinFrotz) instead of
    // only ever stacking below it. TerminalGraphicIO.ComputeEffectiveWidth /
    // ShouldReindentForSideFlow / ShouldClearSideFlow are the pure,
    // console-free core of that logic -- tested directly here since the
    // console-integrated parts (real cursor positioning) aren't practically
    // unit-testable (see the class-level comment above).

    [Fact]
    public void ComputeEffectiveWidth_RowWithinPictureSpan_NarrowsToSpaceRightOfPicture()
    {
        // Picture occupies columns [0,16) and rows [0,5]; row 2 is inside that span.
        var width = Skald.Terminal.TerminalGraphicIO.ComputeEffectiveWidth(
            screenWidth: 120, colStart: 16, rowStart: 0, rowEnd: 5, currentRow: 2);
        Assert.Equal(104, width);
    }

    [Fact]
    public void ComputeEffectiveWidth_RowAtSpanBoundaries_StillNarrowed()
    {
        Assert.Equal(104, Skald.Terminal.TerminalGraphicIO.ComputeEffectiveWidth(120, 16, 0, 5, currentRow: 0));
        Assert.Equal(104, Skald.Terminal.TerminalGraphicIO.ComputeEffectiveWidth(120, 16, 0, 5, currentRow: 5));
    }

    [Fact]
    public void ComputeEffectiveWidth_RowPastPictureBottom_ReturnsFullScreenWidth()
    {
        var width = Skald.Terminal.TerminalGraphicIO.ComputeEffectiveWidth(
            screenWidth: 120, colStart: 16, rowStart: 0, rowEnd: 5, currentRow: 6);
        Assert.Equal(120, width);
    }

    [Fact]
    public void ComputeEffectiveWidth_NoActivePicture_ReturnsFullScreenWidth()
    {
        // colStart < 0 signals "no side-flow picture active" regardless of row.
        var width = Skald.Terminal.TerminalGraphicIO.ComputeEffectiveWidth(
            screenWidth: 120, colStart: -1, rowStart: 0, rowEnd: 5, currentRow: 2);
        Assert.Equal(120, width);
    }

    [Fact]
    public void ShouldReindentForSideFlow_RowAtOrAfterPictureTop_ReturnsTrue()
    {
        Assert.True(Skald.Terminal.TerminalGraphicIO.ShouldReindentForSideFlow(rowStart: 3, currentRow: 3));
        Assert.True(Skald.Terminal.TerminalGraphicIO.ShouldReindentForSideFlow(rowStart: 3, currentRow: 4));
    }

    [Fact]
    public void ShouldClearSideFlow_RowPastPictureBottom_ReturnsTrue()
    {
        Assert.True(Skald.Terminal.TerminalGraphicIO.ShouldClearSideFlow(rowEnd: 5, currentRow: 6));
        Assert.False(Skald.Terminal.TerminalGraphicIO.ShouldClearSideFlow(rowEnd: 5, currentRow: 5));
    }

    [Fact]
    public void ClampTargetRowPastHighWaterMark_TargetAtOrBeforeHighWaterMark_AdvancesPastIt()
    {
        // Bug #60 follow-up: a second window-0 picture targeting row 0 again
        // (nonzero y always targets the live "top of visible screen") must not
        // be allowed to land on a row already written to by an earlier
        // picture's side-flow text -- it must advance to just past it instead.
        Assert.Equal(6, Skald.Terminal.TerminalGraphicIO.ClampTargetRowPastHighWaterMark(targetRow: 0, maxUsedRow: 5));
        Assert.Equal(6, Skald.Terminal.TerminalGraphicIO.ClampTargetRowPastHighWaterMark(targetRow: 5, maxUsedRow: 5));
    }

    [Fact]
    public void ClampTargetRowPastHighWaterMark_TargetAlreadyPastHighWaterMark_Unchanged()
    {
        Assert.Equal(10, Skald.Terminal.TerminalGraphicIO.ClampTargetRowPastHighWaterMark(targetRow: 10, maxUsedRow: 5));
    }

    [Fact]
    public void ClampTargetRowPastHighWaterMark_NoPriorContent_Unchanged()
    {
        // maxUsedRow = -1 means "nothing written yet" (fresh screen).
        Assert.Equal(0, Skald.Terminal.TerminalGraphicIO.ClampTargetRowPastHighWaterMark(targetRow: 0, maxUsedRow: -1));
    }
}
