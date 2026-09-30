using Skald.Graphic;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Bug #48: GraphicMachine.WriteInterpreterHeader used to hardcode font
/// width/height in units to 1x1 ("1 pixel unit = 1 character cell"), which
/// starves a v6 game's own proportional window/banner layout math (Z-Machine
/// Standard §8.4.2/§8.8) of any real resolution to work with — reported by
/// the user as "position and size don't match a real interpreter, for ALL
/// text and graphic elements" after Bug #47 fixed picture compositing.
///
/// Fix: GraphicMachine now reads IGraphicIO.FontPixelWidth/FontPixelHeight
/// from the host and reports genuine pixel-equivalent screen/font-size
/// header fields. These tests pin the exact byte-level header output for a
/// host that reports a real font pixel size (TerminalGraphicIO: 8x16),
/// alongside the pre-existing 1x1 default for hosts that don't override it.
/// </summary>
public class GraphicMachineHeaderTests
{
    private static byte[] MinimalV6Story()
    {
        var data = new byte[128];
        data[0x00] = 6;   // version
        data[0x0E] = 0;   // static memory base high byte
        data[0x0F] = 64;  // static memory base low byte — within the 128-byte buffer
        return data;
    }

    [Fact]
    public void WriteInterpreterHeader_RealFontPixelHost_ReportsPixelEquivalentScreenSize()
    {
        var io = new MockIO { FontPixelWidth = 8, FontPixelHeight = 16 };
        // MockIO.ScreenWidth/Height are fixed at 80/24 (see MockIO.cs).
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var boot = machine.Boot(MinimalV6Story());
        Assert.True(boot.IsOk, boot.Error);

        var snap = machine.CaptureSnapshot();
        Assert.True(snap.IsOk);
        var mem = snap.Value!.DynamicMemory;

        Assert.Equal(24, mem[0x20]);                          // screen height (lines) — unchanged, char-based
        Assert.Equal(80, mem[0x21]);                          // screen width (chars) — unchanged, char-based
        Assert.Equal(80 * 8,  (mem[0x22] << 8) | mem[0x23]);  // screen width in units (px) — 640, NOT 80
        Assert.Equal(24 * 16, (mem[0x24] << 8) | mem[0x25]);  // screen height in units (px) — 384, NOT 24
        Assert.Equal(16, mem[0x26]);                          // v6: byte 0x26 = font HEIGHT (Frotz H_FONT_HEIGHT)
        Assert.Equal(8,  mem[0x27]);                          // v6: byte 0x27 = font WIDTH (Frotz H_FONT_WIDTH)
    }

    [Fact]
    public void WriteInterpreterHeader_DefaultHost_FallsBackTo1x1FontUnits()
    {
        // A host that doesn't override FontPixelWidth/Height (IGraphicIO's
        // own default, e.g. MockIO's default before this test sets it
        // explicitly) must keep getting the previous, backward-compatible
        // 1x1 behaviour — this is not a behaviour change for such hosts.
        var io = new MockIO();
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var boot = machine.Boot(MinimalV6Story());
        Assert.True(boot.IsOk, boot.Error);

        var snap = machine.CaptureSnapshot();
        var mem = snap.Value!.DynamicMemory;

        Assert.Equal(80, (mem[0x22] << 8) | mem[0x23]);  // unchanged: 80*1
        Assert.Equal(24, (mem[0x24] << 8) | mem[0x25]);  // unchanged: 24*1
        Assert.Equal(1, mem[0x26]);
        Assert.Equal(1, mem[0x27]);
    }

    [Fact]
    public void Boot_RealFontPixelHost_InitialisesWindowManagerInRealPixels()
    {
        // WindowManager must receive the SAME real-pixel dimensions as the
        // header (Bug #48) — otherwise window_size/split_window values from
        // the game (now issued in real pixel units per Standard §8.8) would
        // land in a WindowManager still sized in character cells.
        var io = new MockIO { FontPixelWidth = 8, FontPixelHeight = 16 };
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var boot = machine.Boot(MinimalV6Story());
        Assert.True(boot.IsOk, boot.Error);

        Assert.Equal(80 * 8,  io.LastWindowLayout?[0].Width);
        Assert.Equal(24 * 16, io.LastWindowLayout?[0].Height);
    }
}
