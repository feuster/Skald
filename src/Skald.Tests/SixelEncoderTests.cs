using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class SixelEncoderTests
{
    private static PngDecoder.PngImage SolidImage(int w, int h, byte r, byte g, byte b, byte a = 255)
    {
        var pixels = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            pixels[i * 4]     = r;
            pixels[i * 4 + 1] = g;
            pixels[i * 4 + 2] = b;
            pixels[i * 4 + 3] = a;
        }
        return new PngDecoder.PngImage(w, h, pixels);
    }

    [Fact]
    public void Encode_StartsWithDcsIntroducer_AndEndsWithStringTerminator()
    {
        var img = SolidImage(1, 1, 255, 0, 0);
        var sixel = SixelEncoder.Encode(img);

        Assert.StartsWith("\x1bP0;1;0q", sixel);
        Assert.EndsWith("\x1b\\", sixel);
    }

    [Fact]
    public void Encode_Introducer_SetsBackgroundParameterToTransparent()
    {
        // p2=1 in the DCS introducer (ESC P p1;p2;p3 q) is what makes pixels
        // with no colour set in THIS image keep showing whatever is already
        // on screen, instead of being painted over with the background colour
        // (the terminal's default when p2 is omitted). This is what allows
        // several pictures drawn at the same position to compose into one
        // image instead of each opaquely erasing the last.
        var img = SolidImage(1, 1, 255, 0, 0);
        var sixel = SixelEncoder.Encode(img);

        Assert.StartsWith("\x1bP0;1;0q", sixel);
    }

    [Fact]
    public void Encode_ContainsRasterAttributesWithImageDimensions()
    {
        var img = SolidImage(12, 7, 0, 255, 0);
        var sixel = SixelEncoder.Encode(img);

        Assert.Contains("\"1;1;12;7", sixel);
    }

    [Fact]
    public void Encode_BlackPixel_ProducesExpectedPaletteRegister()
    {
        var img = SolidImage(1, 1, 0, 0, 0);
        var sixel = SixelEncoder.Encode(img, levelsPerChannel: 6, exactPalette: false);

        // level 0 of 6 -> representative 8% per channel (see LevelToPercent).
        Assert.Contains("#0;2;8;8;8", sixel);
    }

    [Fact]
    public void Encode_WhitePixel_ProducesExpectedPaletteRegister()
    {
        var img = SolidImage(1, 1, 255, 255, 255);
        var sixel = SixelEncoder.Encode(img, levelsPerChannel: 6, exactPalette: false);

        // level 5 of 6 -> representative 92% per channel (see LevelToPercent).
        Assert.Contains("#0;2;92;92;92", sixel);
    }

    [Fact]
    public void Encode_SinglePixel_UsesSixelCharacterForBitZero()
    {
        // A single opaque pixel in row 0 of its band sets bit 0 -> value 1 -> char 0x40 ('@').
        var img = SolidImage(1, 1, 200, 100, 50);
        var sixel = SixelEncoder.Encode(img);

        Assert.Contains("@", sixel);
    }

    [Fact]
    public void Encode_FullyTransparentPixel_EmitsNoPaletteRegister()
    {
        var img = SolidImage(1, 1, 255, 0, 0, a: 0);
        var sixel = SixelEncoder.Encode(img);

        Assert.DoesNotContain("#0;2;", sixel);
    }

    [Fact]
    public void Encode_AlphaAtThreshold_IsVisible()
    {
        var img = SolidImage(1, 1, 10, 10, 10, a: SixelEncoder.AlphaThreshold);
        var sixel = SixelEncoder.Encode(img);

        Assert.Contains("#0;2;", sixel);
    }

    [Fact]
    public void Encode_AlphaJustBelowThreshold_IsTransparent()
    {
        var img = SolidImage(1, 1, 10, 10, 10, a: (byte)(SixelEncoder.AlphaThreshold - 1));
        var sixel = SixelEncoder.Encode(img);

        Assert.DoesNotContain("#0;2;", sixel);
    }

    [Fact]
    public void Encode_SimilarColours_QuantiseToSingleRegister()
    {
        // (10,10,10) and (12,12,12) both fall into quantisation bucket 0 at the default 6 levels.
        var pixels = new byte[2 * 1 * 4];
        void SetPixel(int idx, byte v) { pixels[idx * 4] = v; pixels[idx * 4 + 1] = v; pixels[idx * 4 + 2] = v; pixels[idx * 4 + 3] = 255; }
        SetPixel(0, 10);
        SetPixel(1, 12);
        var img = new PngDecoder.PngImage(2, 1, pixels);

        var sixel = SixelEncoder.Encode(img, levelsPerChannel: 6, exactPalette: false);

        Assert.Contains("#0;2;", sixel);
        Assert.DoesNotContain("#1;2;", sixel);
    }

    [Fact]
    public void Encode_DistinctColours_ProduceSeparateRegisters()
    {
        var pixels = new byte[2 * 1 * 4];
        pixels[0] = 0;   pixels[1] = 0;   pixels[2] = 0;   pixels[3] = 255;
        pixels[4] = 255; pixels[5] = 255; pixels[6] = 255; pixels[7] = 255;
        var img = new PngDecoder.PngImage(2, 1, pixels);

        var sixel = SixelEncoder.Encode(img, levelsPerChannel: 6, exactPalette: false);

        Assert.Contains("#0;2;", sixel);
        Assert.Contains("#1;2;", sixel);
    }

    [Fact]
    public void Encode_LongRunOfSameColour_UsesRunLengthEncoding()
    {
        var img = SolidImage(5, 1, 30, 60, 90);
        var sixel = SixelEncoder.Encode(img);

        // 5 identical pixels in one row (>=4 threshold) -> "!5" + sixel char.
        Assert.Contains("!5", sixel);
    }

    [Fact]
    public void Encode_ShortRunOfSameColour_DoesNotUseRunLengthEncoding()
    {
        var img = SolidImage(3, 1, 30, 60, 90);
        var sixel = SixelEncoder.Encode(img);

        Assert.DoesNotContain("!", sixel);
    }

    [Fact]
    public void Encode_TallImage_InsertsBandSeparatorBetweenSixRowBands()
    {
        // 7 rows -> two bands (6 + 1) -> exactly one '-' band separator before the terminator.
        var img = SolidImage(1, 7, 1, 2, 3);
        var sixel = SixelEncoder.Encode(img);

        var body = sixel[..^2]; // strip the trailing ST (ESC \)
        Assert.Equal(1, body.Count(c => c == '-'));
    }

    [Fact]
    public void Encode_NullImage_Throws() =>
        Assert.Throws<ArgumentNullException>(() => SixelEncoder.Encode(null!));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    public void Encode_LevelsPerChannelOutOfRange_IsClamped(int levels)
    {
        // Should not throw even for out-of-range inputs — clamped internally to [2, 16].
        var img = SolidImage(1, 1, 10, 20, 30);
        var ex = Record.Exception(() => SixelEncoder.Encode(img, levels));
        Assert.Null(ex);
    }

    [Fact]
    public void Encode_ManyColours_KeepsMostFrequentColoursExact()
    {
        // 300 distinct greys once each + a dominant brown (120,48,0): no coarse cube, brown stays exact, <= 256 registers.
        var w = 400;
        var pixels = new byte[w * 4];
        for (var x = 0; x < w; x++)
        {
            var (r, g, b) = x < 300 ? ((byte)(x * 255 / 299), (byte)(x * 255 / 299), (byte)(x % 7)) : ((byte)120, (byte)48, (byte)0);
            pixels[x * 4] = r; pixels[x * 4 + 1] = g; pixels[x * 4 + 2] = b; pixels[x * 4 + 3] = 255;
        }
        var sixel = SixelEncoder.Encode(new PngDecoder.PngImage(w, 1, pixels));

        Assert.Contains(";2;47;19;0", sixel);   // 120,48,0 in percent
        Assert.InRange(System.Text.RegularExpressions.Regex.Matches(sixel, @"#\d+;2;").Count, 2, SixelEncoder.MaxRegisters);
    }

    [Fact]
    public void Encode_Photo_KeepsBrightColoursBesideFrequentDarkOnes()
    {
        // 256 dark colours 4 times each + 512 bright colours once: the most frequent 256 alone would all be dark
        var w = 256 * 4 + 512;
        var pixels = new byte[w * 4];
        for (var x = 0; x < w; x++)
        {
            var (r, g, b) = x < 1024 ? ((byte)(x / 4 % 64), (byte)(x / 4 / 64 * 10), (byte)5) : ((byte)(200 + (x - 1024) % 56), (byte)((x - 1024) / 56 * 20), (byte)100);
            pixels[x * 4] = r; pixels[x * 4 + 1] = g; pixels[x * 4 + 2] = b; pixels[x * 4 + 3] = 255;
        }
        var sixel = SixelEncoder.Encode(new PngDecoder.PngImage(w, 1, pixels));

        var regs = System.Text.RegularExpressions.Regex.Matches(sixel, @"#\d+;2;(\d+);\d+;\d+");
        Assert.InRange(regs.Count, 2, SixelEncoder.MaxRegisters);
        Assert.Contains(regs, m => int.Parse(m.Groups[1].Value) >= 78);   // red >= 200 in percent
    }

    [Fact]
    public void Encode_FewColours_UsesExactPalette()
    {
        var img = SolidImage(1, 1, 181, 181, 181);
        var sixel = SixelEncoder.Encode(img);
        Assert.Contains("#0;2;71;71;71", sixel);
    }
}
