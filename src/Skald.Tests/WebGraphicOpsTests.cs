using System.Net.WebSockets;
using System.Reflection;
using Skald.IO;
using Skald.Web;
using Xunit;

namespace Skald.Tests;

/// <summary>V6 web canvas: drawing ops (fill, scroll, pictures) that WebGraphicIO buffers for the browser.</summary>
public sealed class WebGraphicOpsTests : IDisposable
{
    private readonly WebSocket _ws = WebSocket.CreateFromStream(new MemoryStream(), isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
    private readonly WebGraphicIO _io;

    public WebGraphicOpsTests()
    {
        _io = new WebGraphicIO(_ws);
        _io.SetTextStyle((TextStyle)8);   // fixed pitch: no client font metrics needed
    }

    public void Dispose() => _ws.Dispose();

    private int PixW => _io.ScreenWidth * _io.FontPixelWidth;
    private int PixH => _io.ScreenHeight * _io.FontPixelHeight;

    private static List<string> OpList(WebGraphicIO io) =>
        (List<string>)typeof(WebGraphicIO).GetField("_ops", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(io)!;

    /// <summary>Takes the buffered ops (and clears them), each split into its tab-separated fields.</summary>
    private List<string[]> TakeOps()
    {
        var ops = OpList(_io);
        var r = ops.Select(o => o.Split('\t')).ToList();
        ops.Clear();
        return r;
    }

    private static byte[] Png(int w, int h, byte[] indices, params (byte, byte, byte)[] palette) =>
        PngDecoderTests.BuildIndexedPng(w, h, 8, indices, palette);

    private static byte[] Pixels(string[] pOp) => Convert.FromBase64String(pOp[4]);

    [Fact]
    public void Transcript_OnlyWindowZero()
    {
        using var t = new StringWriter();
        _io.SetTranscript(t);
        _io.SetWindow(1);
        _io.Print("Score: 5");
        _io.PrintLine();
        _io.SetWindow(0);
        _io.Print("Hello");
        _io.PrintLine();
        Assert.Equal("Hello" + Environment.NewLine, t.ToString());
    }

    [Fact]
    public void EraseWindow_All_FillsScreenAndResetsCursor()
    {
        _io.SetCursor(5, 20);
        _io.EraseWindow(-1);
        var f = Assert.Single(TakeOps());
        Assert.Equal(new[] { "F", "0", "0", PixW.ToString(), PixH.ToString(), "#000000" }, f);
        Assert.Equal((1, 1), _io.GetCursorPixels());
    }

    [Fact]
    public void EraseWindow_InvalidWindow_DoesNothing()
    {
        _io.EraseWindow(8);
        Assert.Empty(TakeOps());
    }

    [Fact]
    public void SetColor_GameColour_UsedForErase_UnlessGameColoursOff()
    {
        _io.SetColor(new ZColor(9), new ZColor(6));
        _io.EraseWindow(0);
        Assert.Equal("#006BB5", TakeOps().Single()[5]);   // Z colour 6 (WinFrotz RGB5 0x59A0)

        using var ws = WebSocket.CreateFromStream(new MemoryStream(), isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
        var io2 = new WebGraphicIO(ws) { AllowGameColors = false };
        io2.SetColor(new ZColor(9), new ZColor(6));
        io2.EraseWindow(0);
        Assert.EndsWith("#000000", Assert.Single(OpList(io2)));
    }

    [Fact]
    public void SetCursor_VisibilityToggleIgnored_NegativeColumnCountsFromRight()
    {
        _io.SetCursor(10, 30);
        _io.SetCursor(-1, 0);   // cursor on/off: position unchanged
        Assert.Equal((10, 30), _io.GetCursorPixels());
        _io.SetCursor(4, -10);
        Assert.Equal((4, PixW - 10 + 1), _io.GetCursorPixels());
        Assert.Null(_io.GetCursor());   // V6: positions are pixels, no character cursor
    }

    [Fact]
    public void EraseLine_OneClearsToLineEnd_OtherValueClearsThatWidth()
    {
        _io.SetCursor(1, 101);
        _io.EraseLine();
        _io.EraseLine(20);
        var ops = TakeOps();
        Assert.Equal(new[] { "F", "100", "0", (PixW - 100).ToString(), _io.FontPixelHeight.ToString(), "#000000" }, ops[0]);
        Assert.Equal("20", ops[1][3]);
    }

    [Fact]
    public void ErasePictureArea_ZeroPositionUsesCursor()
    {
        _io.SetCursor(41, 11);
        _io.ErasePictureArea(0, 0, 30, 50);
        Assert.Equal(new[] { "F", "10", "40", "50", "30", "#000000" }, TakeOps().Single());
    }

    [Fact]
    public void ScrollWindowPixels_ScrollsOnlyValidWindowsAndNonZeroAmounts()
    {
        _io.ScrollWindowPixels(0, 0);
        _io.ScrollWindowPixels(8, 5);
        Assert.Empty(TakeOps());
        _io.ScrollWindowPixels(0, 5);
        Assert.Equal(new[] { "S", "0", "0", PixW.ToString(), PixH.ToString(), "5", "#000000" }, TakeOps().Single());
    }

    [Fact]
    public void DrawPicture_MissingData_DrawsNothing()
    {
        _io.DrawPicture(1, null, 1, 1);
        _io.DrawPicture(1, new byte[10], 1, 1);
        Assert.Empty(TakeOps());
    }

    [Fact]
    public void DrawPicture_SendsPixelsOnce_ThenOnlyDrawOps()
    {
        var png = Png(2, 2, new byte[] { 1, 1, 1, 1 }, (0, 0, 0), (255, 0, 0));
        _io.DrawPicture(1, png, 11, 21);
        var first = TakeOps();
        Assert.Equal(new[] { "P", "D" }, first.Select(o => o[0]));
        Assert.Equal(new[] { first[0][1], "10", "20", "2", "2" }, first[1][1..]);
        _io.DrawPicture(1, png, 1, 1);
        Assert.Equal(new[] { "D", first[0][1], "0", "0", "2", "2" }, Assert.Single(TakeOps()));
    }

    [Fact]
    public void DrawPicture_NegativeCoordinates_ClampToOne()
    {
        _io.DrawPicture(1, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (1, 2, 3)), 65342, 0x8000);   // 16-bit signed: -194 / -32768
        var d = TakeOps().Single(o => o[0] == "D");
        Assert.Equal(("0", "0"), (d[2], d[3]));
    }

    [Fact]
    public void DrawPicture_WithScaler_SendsScaledPixelsAndCachesThem()
    {
        _io.SetPictureReference(PixW / 2, PixH / 2);   // pictures shown at twice their size
        _io.Scaler = "scale2x";
        var png = Png(2, 2, new byte[] { 1, 2, 2, 1 }, (0, 0, 0), (255, 0, 0), (0, 0, 255));
        _io.DrawPicture(1, png, 1, 1);
        var p = TakeOps().First(o => o[0] == "P");
        Assert.Equal(("4", "4"), (p[2], p[3]));
        _io.DrawPicture(1, png, 1, 1);
        Assert.DoesNotContain(TakeOps(), o => o[0] == "P");
    }

    [Fact]
    public void DrawPicture_RoomIcon_EgaGreyBecomesTransparent()
    {
        _io.DrawPicture(1, Png(2, 1, new byte[] { 1, 2 }, (0, 0, 0), (170, 170, 170), (255, 255, 255)), 1, 1);
        var px = Pixels(TakeOps().First(o => o[0] == "P"));
        Assert.Equal(0, px[3]);     // grey key colour of small icons -> transparent (WinFrotz)
        Assert.Equal(255, px[7]);
    }

    [Fact]
    public void DrawPicture_PictureGamma_BrightensMidTones()
    {
        _io.PictureGamma = true;
        _io.DrawPicture(1, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (128, 128, 128)), 1, 1);
        var px = Pixels(TakeOps().First(o => o[0] == "P"));
        Assert.True(px[0] > 128, $"gamma 0.822 should brighten 128, got {px[0]}");
    }

    [Fact]
    public void DrawPicture_AdaptivePicture_UsesPaletteOfPreviousPicture()
    {
        _io.SetAdaptivePictures(new HashSet<int> { 5 });
        _io.DrawPicture(4, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (10, 20, 30)), 1, 1);   // sets the screen palette
        var pic4 = TakeOps().First(o => o[0] == "P")[1];
        _io.DrawPicture(5, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (200, 200, 200)), 1, 1);
        // recoloured with pic 4's palette -> identical pixels, so the client reuses pic 4's bitmap
        Assert.Equal(pic4, Assert.Single(TakeOps())[1]);
    }

    [Fact]
    public void DrawPicture_Shogun_FramePiecesRedrawnWhenPaletteChanges()
    {
        _io.IsShogun = true;
        _io.SetWindow(7);
        _io.DrawPicture(3, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (200, 160, 0)), 1, 1);   // gold pillar piece
        TakeOps();
        _io.SetWindow(0);
        _io.DrawPicture(7, Png(1, 1, new byte[] { 1 }, (0, 0, 0), (0, 0, 200)), 50, 1);     // new palette: blue
        var ops = TakeOps();
        Assert.Equal(2, ops.Count(o => o[0] == "D"));   // the picture itself plus the recoloured piece
        Assert.Equal(new byte[] { 0, 0, 200, 255 }, Pixels(ops.Last(o => o[0] == "P")));
    }
}
