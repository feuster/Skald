using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class Scale2xTests
{
    /// <summary>Opaque grey image; each value is the grey level (0 = black, 1 = white).</summary>
    private static PngDecoder.PngImage Grey(int w, int h, params int[] v)
    {
        var p = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var g = (byte)(v[i] * 255);
            p[i * 4] = g; p[i * 4 + 1] = g; p[i * 4 + 2] = g; p[i * 4 + 3] = 255;
        }
        return new PngDecoder.PngImage(w, h, p);
    }

    private static int At(PngDecoder.PngImage im, int x, int y) => im.GetPixel(x, y).r / 255;

    [Fact]
    public void Apply_DoublesDimensions()
    {
        var o = Scale2x.Apply(Grey(3, 2, 0, 1, 0, 1, 0, 1));
        Assert.Equal(6, o.Width);
        Assert.Equal(4, o.Height);
    }

    [Fact]
    public void Apply_UniformImage_StaysUniform()
    {
        var o = Scale2x.Apply(Grey(3, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1));
        for (var y = 0; y < 6; y++)
            for (var x = 0; x < 6; x++)
                Assert.Equal(1, At(o, x, y));
    }

    [Fact]
    public void Apply_Corner_RoundsOffInnerCorner()
    {
        // B == D (white), everything else black: E0 takes D, the other three keep E.
        var o = Scale2x.Apply(Grey(3, 3,
            0, 1, 0,
            1, 0, 0,
            0, 0, 0));
        Assert.Equal(1, At(o, 2, 2));   // E0
        Assert.Equal(0, At(o, 3, 2));   // E1
        Assert.Equal(0, At(o, 2, 3));   // E2
        Assert.Equal(0, At(o, 3, 3));   // E3
    }

    [Fact]
    public void Apply_AlternatingRows_AreNotChanged()
    {
        // B == H (row dither): the algorithm must leave E untouched.
        var o = Scale2x.Apply(Grey(3, 3,
            1, 1, 1,
            0, 0, 0,
            1, 1, 1));
        for (var y = 0; y < 6; y++)
            for (var x = 0; x < 6; x++)
                Assert.Equal((y / 2) % 2 == 0 ? 1 : 0, At(o, x, y));
    }

    [Fact]
    public void Apply_NeverCreatesNewColours()
    {
        var o = Scale2x.Apply(Grey(4, 4, 0, 1, 1, 0, 1, 0, 0, 1, 0, 1, 1, 0, 1, 0, 0, 1));
        foreach (var b in o.Pixels.Where((_, i) => i % 4 == 0))
            Assert.True(b == 0 || b == 255);
    }

    [Fact]
    public void Apply_SinglePixel_IsReplicated()
    {
        var o = Scale2x.Apply(Grey(1, 1, 1));
        Assert.Equal(2, o.Width);
        Assert.All(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }, p => Assert.Equal(1, At(o, p.Item1, p.Item2)));
    }

    [Fact]
    public void Apply_Null_Throws() => Assert.Throws<ArgumentNullException>(() => Scale2x.Apply(null!));
}