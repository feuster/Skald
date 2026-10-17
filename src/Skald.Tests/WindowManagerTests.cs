using Skald.Graphics;
using Xunit;

namespace Skald.Tests;

public sealed class WindowManagerTests
{
    private static WindowManager Make(int screenW = 80, int screenH = 24)
    {
        var w = new WindowManager();
        w.Initialise(screenW, screenH);
        return w;
    }

    [Fact]
    public void Initialise_Window0_FillsWholeScreen()
    {
        var w = Make(80, 24);
        Assert.Equal(1,  w.Get(0, WindowManager.P_Y));
        Assert.Equal(1,  w.Get(0, WindowManager.P_X));
        Assert.Equal(24, w.Get(0, WindowManager.P_HEIGHT));
        Assert.Equal(80, w.Get(0, WindowManager.P_WIDTH));
    }

    [Fact]
    public void Initialise_Window1_HasZeroHeight()
    {
        var w = Make(80, 24);
        Assert.Equal(0, w.Get(1, WindowManager.P_HEIGHT));
    }

    [Theory]
    [InlineData(2)] [InlineData(3)] [InlineData(7)]
    public void Initialise_Windows2To7_HaveValidOrigin(int window)
    {
        // Bug #42: windows 2-7 previously kept the array default of 0 for
        // Y/X/Width, giving a bogus (0,0) origin (-1,-1 once 1-based-adjusted)
        // the first time a game used one of them before any move_window call.
        var w = Make(80, 24);
        Assert.Equal(1,  w.Get(window, WindowManager.P_Y));
        Assert.Equal(1,  w.Get(window, WindowManager.P_X));
        Assert.Equal(80, w.Get(window, WindowManager.P_WIDTH));
    }

    [Fact]
    public void TileSplit_Window1_GetsTopLeftWithGivenHeight()
    {
        var w = Make(80, 24);
        w.TileSplit(4);
        Assert.Equal(1, w.Get(1, WindowManager.P_Y));
        Assert.Equal(1, w.Get(1, WindowManager.P_X));
        Assert.Equal(4, w.Get(1, WindowManager.P_HEIGHT));
        Assert.Equal(80, w.Get(1, WindowManager.P_WIDTH));
    }

    [Fact]
    public void TileSplit_Window0_IsPlacedJustBelowWindow1()
    {
        // Z-Machine Standard 1.1 §8.6.2 commentary on split_window under v6:
        // window 0 is tiled just below window 1, with its height shortened.
        var w = Make(80, 24);
        w.TileSplit(4);
        Assert.Equal(5,  w.Get(0, WindowManager.P_Y));      // 1 + 4
        Assert.Equal(20, w.Get(0, WindowManager.P_HEIGHT)); // 24 - 4
    }

    [Fact]
    public void TileSplit_FullScreen_Window0Disappears()
    {
        var w = Make(80, 24);
        w.TileSplit(24);
        Assert.Equal(0, w.Get(0, WindowManager.P_HEIGHT));
    }

    [Fact]
    public void TileSplit_ZeroLines_UnsplitsScreen()
    {
        var w = Make(80, 24);
        w.TileSplit(4);
        w.TileSplit(0);
        Assert.Equal(0,  w.Get(1, WindowManager.P_HEIGHT));
        Assert.Equal(24, w.Get(0, WindowManager.P_HEIGHT));
        Assert.Equal(1,  w.Get(0, WindowManager.P_Y));
    }

    [Fact]
    public void TileSplit_ClampsToScreenHeight()
    {
        var w = Make(80, 24);
        w.TileSplit(100);
        Assert.Equal(24, w.Get(1, WindowManager.P_HEIGHT));
        Assert.Equal(0,  w.Get(0, WindowManager.P_HEIGHT));
    }

    [Fact]
    public void TileSplit_NegativeLines_ClampsToZero()
    {
        var w = Make(80, 24);
        w.TileSplit(-5);
        Assert.Equal(0,  w.Get(1, WindowManager.P_HEIGHT));
        Assert.Equal(24, w.Get(0, WindowManager.P_HEIGHT));
    }

    [Fact]
    public void Snapshot_ReflectsTileSplitForBothWindows()
    {
        var w = Make(80, 24);
        w.TileSplit(3);
        var snap = w.Snapshot();
        var win0 = Array.Find(snap, s => s.Window == 0)!;
        var win1 = Array.Find(snap, s => s.Window == 1)!;
        Assert.Equal(3, win1.Height);
        Assert.Equal(4, win0.Y);
        Assert.Equal(21, win0.Height);
    }

    // ── Window -3 (0xFFFD) = "the current window" (Bug #123, Arthur centres title pictures with it) ──

    [Fact]
    public void Get_MinusThree_ReturnsPropertyOfActiveWindow()
    {
        var w = Make(80, 24);
        w.Set(1, WindowManager.P_WIDTH, 55);
        w.SetActive(1);
        Assert.Equal(55, w.Get(-3, WindowManager.P_WIDTH));
    }

    [Fact]
    public void Get_MinusThree_FollowsActiveWindowSwitch()
    {
        var w = Make(80, 24);
        w.Set(0, WindowManager.P_HEIGHT, 20);
        w.Set(3, WindowManager.P_HEIGHT, 1);
        w.SetActive(0);
        Assert.Equal(20, w.Get(-3, WindowManager.P_HEIGHT));
        w.SetActive(3);
        Assert.Equal(1, w.Get(-3, WindowManager.P_HEIGHT));
    }

    [Fact]
    public void Get_0xFFFD_IsSameAsMinusThree()
    {
        var w = Make(80, 24);
        w.Set(2, WindowManager.P_X, 7);
        w.SetActive(2);
        Assert.Equal(w.Get(-3, WindowManager.P_X), w.Get(0xFFFD, WindowManager.P_X));
        Assert.Equal(7, w.Get(0xFFFD, WindowManager.P_X));
    }

    [Fact]
    public void Set_MinusThree_WritesActiveWindowOnly()
    {
        var w = Make(80, 24);
        w.SetActive(3);
        w.Set(-3, WindowManager.P_WIDTH, 42);
        Assert.Equal(42, w.Get(3, WindowManager.P_WIDTH));
        Assert.Equal(80, w.Get(0, WindowManager.P_WIDTH));   // other windows untouched
    }

    [Fact]
    public void Get_MinusThree_WithWindow0Active_IsNotZero()
    {
        // Before the fix -3 fell through to "unknown window" and returned 0, which put Arthur's
        // centred title picture at a negative x/y (invisible).
        var w = Make(80, 24);
        w.SetActive(0);
        Assert.Equal(80, w.Get(-3, WindowManager.P_WIDTH));
        Assert.Equal(24, w.Get(-3, WindowManager.P_HEIGHT));
    }

    [Theory]
    [InlineData(-1)] [InlineData(-2)] [InlineData(8)] [InlineData(99)]
    public void Get_OtherInvalidWindows_StillReturnZero(int window)
    {
        var w = Make(80, 24);
        Assert.Equal(0, w.Get(window, WindowManager.P_WIDTH));
    }
}
