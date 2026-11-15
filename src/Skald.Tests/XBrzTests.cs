using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class XBrzTests
{
    /// <summary>Opaque grey image; each value is the grey level 0..255.</summary>
    private static PngDecoder.PngImage Grey(int w, int h, params int[] v)
    {
        var p = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = (byte)v[i];
            p[i * 4 + 3] = 255;
        }
        return new PngDecoder.PngImage(w, h, p);
    }

    private static int R(PngDecoder.PngImage im, int x, int y) => im.Pixels[(y * im.Width + x) * 4];
    private static int A(PngDecoder.PngImage im, int x, int y) => im.Pixels[(y * im.Width + x) * 4 + 3];

    [Theory]
    [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)]
    public void Apply_ScalesDimensionsByFactor(int f)
    {
        var o = XBrz.Apply(Grey(5, 4, new int[20]), f);
        Assert.Equal(5 * f, o.Width);
        Assert.Equal(4 * f, o.Height);
        Assert.Equal(5 * f * 4 * f * 4, o.Pixels.Length);
    }

    [Theory]
    [InlineData(2)] [InlineData(4)] [InlineData(6)]
    public void Apply_UniformImage_StaysUniform(int f)
    {
        var v = new int[9]; Array.Fill(v, 77);
        var o = XBrz.Apply(Grey(3, 3, v), f);
        for (var y = 0; y < o.Height; y++)
            for (var x = 0; x < o.Width; x++)
                Assert.Equal(77, R(o, x, y));
    }

    [Fact]
    public void Apply_StraightEdge_StaysCrisp()
    {
        // vertical black/white edge: no corner, so nothing may be blended
        var o = XBrz.Apply(Grey(4, 4, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255), 2);
        for (var y = 0; y < o.Height; y++)
            for (var x = 0; x < o.Width; x++)
                Assert.Equal(x < 4 ? 0 : 255, R(o, x, y));
    }

    [Fact]
    public void Apply_Diagonal_IsBlended()
    {
        // diagonal black line on white: xBRZ must introduce intermediate greys (Scale2x never does)
        var o = XBrz.Apply(Grey(4, 4, 0, 255, 255, 255, 255, 0, 255, 255, 255, 255, 0, 255, 255, 255, 255, 0), 3);
        var mid = false;
        for (var y = 0; y < o.Height; y++)
            for (var x = 0; x < o.Width; x++)
                if (R(o, x, y) is > 0 and < 255) mid = true;
        Assert.True(mid);
    }

    [Fact]
    public void Apply_NeverLeavesSourceRange()
    {
        var o = XBrz.Apply(Grey(4, 4, 10, 200, 10, 200, 200, 10, 200, 10, 10, 200, 10, 200, 200, 10, 200, 10), 4);
        for (var y = 0; y < o.Height; y++)
            for (var x = 0; x < o.Width; x++)
                Assert.InRange(R(o, x, y), 10, 200);   // blending is a convex combination
    }

    [Fact]
    public void Apply_TransparentPixels_StayTransparentAwayFromEdges()
    {
        var p = new byte[3 * 3 * 4];
        for (var i = 0; i < 9; i++) { p[i * 4] = 255; p[i * 4 + 3] = 0; }   // all transparent (RGB garbage ignored)
        var o = XBrz.Apply(new PngDecoder.PngImage(3, 3, p), 2);
        for (var y = 0; y < o.Height; y++)
            for (var x = 0; x < o.Width; x++)
                Assert.Equal(0, A(o, x, y));
    }

    [Fact]
    public void Apply_SinglePixel_Works()
    {
        var o = XBrz.Apply(Grey(1, 1, 128), 2);
        Assert.Equal(2, o.Width);
        Assert.Equal(128, R(o, 1, 1));
    }

    [Theory]
    [InlineData(1)] [InlineData(7)]
    public void Apply_InvalidFactor_Throws(int f)
        => Assert.Throws<ArgumentOutOfRangeException>(() => XBrz.Apply(Grey(1, 1, 0), f));

    [Fact]
    public void Apply_Null_Throws() => Assert.Throws<ArgumentNullException>(() => XBrz.Apply(null!));
}
