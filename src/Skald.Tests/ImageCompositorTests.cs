using Skald.Sound;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Tests for ImageCompositor.Over — the alpha-compositing fix for Bug #45
/// (multi-layer half-block picture rendering, e.g. Zork Zero's 9-layer
/// compass icon). See ImageCompositor's doc comment for the full background.
/// </summary>
public class ImageCompositorTests
{
    private static PngDecoder.PngImage Solid(int w, int h, byte r, byte g, byte b, byte a)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = a;
        }
        return new PngDecoder.PngImage(w, h, px);
    }

    [Fact]
    public void Over_OpaqueSrcOverOpaqueDst_SrcWins()
    {
        var dst = Solid(2, 2, 10, 10, 10, 255);
        var src = Solid(2, 2, 200, 50, 50, 255);

        var result = ImageCompositor.Over(src, dst);

        var (r, g, b, a) = result.GetPixel(0, 0);
        Assert.Equal(200, r);
        Assert.Equal(50, g);
        Assert.Equal(50, b);
        Assert.Equal(255, a);
    }

    [Fact]
    public void Over_FullyTransparentSrc_DstShowsThrough()
    {
        // Regression for the exact symptom in Bug #45: a fully transparent
        // layer drawn on top must NOT erase what's already in the buffer.
        var dst = Solid(2, 2, 200, 50, 50, 255);
        var src = Solid(2, 2, 0, 0, 0, 0);

        var result = ImageCompositor.Over(src, dst);

        var (r, g, b, a) = result.GetPixel(0, 0);
        Assert.Equal(200, r);
        Assert.Equal(50, g);
        Assert.Equal(50, b);
        Assert.Equal(255, a);
    }

    [Fact]
    public void Over_BothFullyTransparent_ResultFullyTransparent()
    {
        var dst = Solid(2, 2, 0, 0, 0, 0);
        var src = Solid(2, 2, 0, 0, 0, 0);

        var result = ImageCompositor.Over(src, dst);

        var (_, _, _, a) = result.GetPixel(0, 0);
        Assert.Equal(0, a);
    }

    [Fact]
    public void Over_NineLayersEachOneOpaqueCell_AllNineCellsSurviveInFinalComposite()
    {
        // This is the actual Bug #45 scenario: 9 layers, each contributing a
        // DIFFERENT single opaque pixel (a "star point") on an otherwise
        // fully-transparent 3x3 canvas, all drawn at the same position in
        // sequence. Before the fix, a naive "just render each layer alone"
        // approach would only ever show the LAST layer's single pixel —
        // here we verify that composing them one by one via Over() preserves
        // every single earlier contribution, not just the most recent one.
        var width = 3; var height = 3;
        var buffer = Solid(width, height, 0, 0, 0, 0); // start fully transparent

        var layerColours = new (int x, int y, byte r, byte g, byte b)[]
        {
            (0, 0, 255, 0, 0),
            (1, 0, 0, 255, 0),
            (2, 0, 0, 0, 255),
            (0, 1, 255, 255, 0),
            (1, 1, 255, 0, 255),
            (2, 1, 0, 255, 255),
            (0, 2, 128, 128, 128),
            (1, 2, 64, 64, 64),
            (2, 2, 200, 100, 50),
        };

        foreach (var (lx, ly, r, g, b) in layerColours)
        {
            var px = new byte[width * height * 4]; // fully transparent except one pixel
            var off = (ly * width + lx) * 4;
            px[off] = r; px[off + 1] = g; px[off + 2] = b; px[off + 3] = 255;
            var layer = new PngDecoder.PngImage(width, height, px);
            buffer = ImageCompositor.Over(layer, buffer);
        }

        foreach (var (lx, ly, r, g, b) in layerColours)
        {
            var (ar, ag, ab, aa) = buffer.GetPixel(lx, ly);
            Assert.Equal(r, ar);
            Assert.Equal(g, ag);
            Assert.Equal(b, ab);
            Assert.Equal(255, aa);
        }
    }

    [Fact]
    public void Over_SizeMismatch_Throws()
    {
        var dst = Solid(2, 2, 0, 0, 0, 0);
        var src = Solid(3, 3, 0, 0, 0, 0);

        Assert.Throws<ArgumentException>(() => ImageCompositor.Over(src, dst));
    }
}
