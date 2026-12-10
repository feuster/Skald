using System.IO.Compression;
using Skald.Sound;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Tests for <see cref="PngDecoder"/>, focused on the tRNS (transparency)
/// chunk for indexed-colour (colourType 3) images — the exact PNG variant
/// used by Z-Machine v6 Blorb picture resources (see Zork Zero's layered
/// status-window graphics, which rely on index-0-is-transparent to
/// composite several small pictures into one image).
/// </summary>
public sealed class PngDecoderTests
{
    /// <summary>
    /// Hand-builds a minimal, valid indexed-colour (colourType 3) PNG so the
    /// decoder can be exercised without needing real Blorb assets.
    /// CRCs are zeroed — PngDecoder does not validate them.
    /// </summary>
    internal static byte[] BuildIndexedPng(
        int width, int height, int bitDepth,
        byte[] pixelIndices,                 // row-major, one entry per pixel
        (byte r, byte g, byte b)[] palette,
        byte[]? trns = null)
    {
        var stride = (width * bitDepth + 7) / 8;
        var raw = new byte[(stride + 1) * height];   // +1 filter byte per row
        var pos = 0;
        for (var y = 0; y < height; y++)
        {
            raw[pos++] = 0;   // filter type 0 (None)
            var rowBytes = new byte[stride];
            for (var x = 0; x < width; x++)
            {
                var idx  = pixelIndices[y * width + x];
                var bit  = x * bitDepth;
                var byteI = bit / 8;
                var shift = 8 - bitDepth - (bit % 8);
                rowBytes[byteI] |= (byte)(idx << shift);
            }
            Array.Copy(rowBytes, 0, raw, pos, stride);
            pos += stride;
        }

        var deflated = RawDeflate(raw);
        var zlibStream = new byte[2 + deflated.Length + 4];
        zlibStream[0] = 0x78; zlibStream[1] = 0x9C;   // zlib header (default compression)
        Array.Copy(deflated, 0, zlibStream, 2, deflated.Length);
        // trailing 4 bytes = Adler-32, never checked by PngDecoder — zeros are fine.

        using var ms = new MemoryStream();
        ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }); // signature

        WriteChunk(ms, "IHDR", BuildIhdr(width, height, bitDepth, colourType: 3));

        var plteData = new byte[palette.Length * 3];
        for (var i = 0; i < palette.Length; i++)
        {
            plteData[i * 3]     = palette[i].r;
            plteData[i * 3 + 1] = palette[i].g;
            plteData[i * 3 + 2] = palette[i].b;
        }
        WriteChunk(ms, "PLTE", plteData);

        if (trns != null) WriteChunk(ms, "tRNS", trns);

        WriteChunk(ms, "IDAT", zlibStream);
        WriteChunk(ms, "IEND", Array.Empty<byte>());

        return ms.ToArray();
    }

    private static byte[] BuildIhdr(int width, int height, int bitDepth, int colourType)
    {
        var data = new byte[13];
        WriteBe32(data, 0, width);
        WriteBe32(data, 4, height);
        data[8]  = (byte)bitDepth;
        data[9]  = (byte)colourType;
        data[10] = 0; // compression
        data[11] = 0; // filter method
        data[12] = 0; // interlace = none
        return data;
    }

    private static void WriteChunk(MemoryStream ms, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBe32(len, 0, data.Length);
        ms.Write(len);
        ms.Write(System.Text.Encoding.ASCII.GetBytes(type));
        ms.Write(data);
        ms.Write(new byte[4]); // CRC, unchecked by PngDecoder
    }

    private static void WriteBe32(byte[] buf, int offset, int value)
    {
        buf[offset]     = (byte)(value >> 24);
        buf[offset + 1] = (byte)(value >> 16);
        buf[offset + 2] = (byte)(value >> 8);
        buf[offset + 3] = (byte)value;
    }

    private static byte[] RawDeflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
            deflate.Write(data, 0, data.Length);
        return output.ToArray();
    }

    // ── Tests ────────────────────────────────────────────────────────────

    [Fact]
    public void Decode_IndexedPng_WithTrns_MakesIndexZeroTransparent()
    {
        // 2x1 image: pixel 0 = palette index 0 (should become transparent),
        // pixel 1 = palette index 1 (opaque yellow). Mirrors the real Blorb
        // picture layers (index 0 = black background = transparency key).
        var palette = new[] { ((byte)0, (byte)0, (byte)0), ((byte)170, (byte)170, (byte)0) };
        var trns    = new byte[] { 0 };   // index 0 -> alpha 0, index 1 defaults to opaque
        var png     = BuildIndexedPng(2, 1, bitDepth: 8, new byte[] { 0, 1 }, palette, trns);

        var img = PngDecoder.Decode(png);

        Assert.NotNull(img);
        var (_, _, _, a0) = img!.GetPixel(0, 0);
        var (r1, g1, b1, a1) = img.GetPixel(1, 0);
        Assert.Equal(0, a0);                 // transparent
        Assert.Equal(255, a1);               // opaque
        Assert.Equal((170, 170, 0), (r1, g1, b1));
    }

    [Fact]
    public void Decode_IndexedPng_WithoutTrns_IsFullyOpaque()
    {
        var palette = new[] { ((byte)0, (byte)0, (byte)0), ((byte)170, (byte)170, (byte)0) };
        var png     = BuildIndexedPng(2, 1, bitDepth: 8, new byte[] { 0, 1 }, palette, trns: null);

        var img = PngDecoder.Decode(png);

        Assert.NotNull(img);
        var (_, _, _, a0) = img!.GetPixel(0, 0);
        var (_, _, _, a1) = img.GetPixel(1, 0);
        Assert.Equal(255, a0);
        Assert.Equal(255, a1);
    }

    [Fact]
    public void Decode_4BitIndexedPng_WithTrns_DecodesPackedNibblesAndTransparency()
    {
        // Reproduces the real Blorb picture format: 4-bit indexed, index 0
        // transparent. 4 pixels packed into 2 bytes (2 pixels/byte).
        var palette = new[]
        {
            ((byte)0, (byte)0, (byte)0),         // 0: transparent key
            ((byte)170, (byte)0, (byte)0),        // 1: red
            ((byte)0, (byte)170, (byte)170),      // 2: cyan
            ((byte)170, (byte)170, (byte)170),    // 3: grey
        };
        var trns = new byte[] { 0 };
        var png  = BuildIndexedPng(4, 1, bitDepth: 4, new byte[] { 0, 1, 2, 3 }, palette, trns);

        var img = PngDecoder.Decode(png);

        Assert.NotNull(img);
        Assert.Equal(0,   img!.GetPixel(0, 0).a);
        Assert.Equal((170, 0, 0, 255), Tuple(img.GetPixel(1, 0)));
        Assert.Equal((0, 170, 170, 255), Tuple(img.GetPixel(2, 0)));
        Assert.Equal((170, 170, 170, 255), Tuple(img.GetPixel(3, 0)));
    }

    [Fact]
    public void Decode_IndexedPng_TrnsShorterThanPalette_RemainingIndicesDefaultOpaque()
    {
        // Per the PNG spec, a tRNS chunk may be shorter than the palette;
        // any index beyond its length defaults to fully opaque.
        var palette = new[]
        {
            ((byte)0, (byte)0, (byte)0),
            ((byte)0, (byte)0, (byte)170),
            ((byte)0, (byte)170, (byte)0),
        };
        var trns = new byte[] { 0 };   // only index 0 specified
        var png  = BuildIndexedPng(3, 1, bitDepth: 8, new byte[] { 0, 1, 2 }, palette, trns);

        var img = PngDecoder.Decode(png);

        Assert.NotNull(img);
        Assert.Equal(0,   img!.GetPixel(0, 0).a);
        Assert.Equal(255, img.GetPixel(1, 0).a);
        Assert.Equal(255, img.GetPixel(2, 0).a);
    }

    [Fact]
    public void Decode_IndexedPng_ExposesIndicesAndPalette()
    {
        // 4-bit indexed 3x1 image using indices 0, 6, 7 of a 16-entry palette
        // (the adaptive-picture case: pixel index selects the shared screen palette).
        var palette = new (byte, byte, byte)[16];
        palette[6] = (102, 34, 0);
        palette[7] = (68, 0, 0);
        var png = BuildIndexedPng(3, 1, bitDepth: 4, new byte[] { 0, 6, 7 }, palette, new byte[] { 0 });

        var img = PngDecoder.Decode(png);

        Assert.NotNull(img);
        Assert.Equal(new byte[] { 0, 6, 7 }, img!.Indices);
        Assert.Equal(16 * 3, img.Palette!.Length);
        Assert.Equal(102, img.Palette[6 * 3]);
        Assert.Equal(0, img.GetPixel(0, 0).a);
        Assert.Equal(255, img.GetPixel(1, 0).a);
    }
    // ── Non-indexed colour types, bit depths and scanline filters (coverage gaps) ──

    /// <summary>Builds a PNG from unfiltered scanlines, filtering every row with <paramref name="filter"/> (encoder side of PNG 9.2).</summary>
    private static byte[] BuildPng(int width, int height, int bitDepth, int colourType, byte[][] rows, int filter = 0, byte[]? trns = null)
    {
        var spp = colourType switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        var bpp = Math.Max(1, spp * bitDepth / 8);
        var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte((byte)filter);
            var cur = rows[y]; var prev = y > 0 ? rows[y - 1] : new byte[cur.Length];
            for (var i = 0; i < cur.Length; i++)
            {
                int a = i >= bpp ? cur[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                var pred = filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Math.Abs(b - c) <= Math.Abs(a - c) && Math.Abs(b - c) <= Math.Abs(a + b - 2 * c) ? a
                       : Math.Abs(a - c) <= Math.Abs(a + b - 2 * c) ? b : c,
                    _ => 0,
                };
                raw.WriteByte((byte)(cur[i] - pred));
            }
        }
        var deflated = RawDeflate(raw.ToArray());
        var zlib = new byte[2 + deflated.Length + 4];
        zlib[0] = 0x78; zlib[1] = 0x9C;
        Array.Copy(deflated, 0, zlib, 2, deflated.Length);
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        WriteChunk(ms, "IHDR", BuildIhdr(width, height, bitDepth, colourType));
        if (trns != null) WriteChunk(ms, "tRNS", trns);
        WriteChunk(ms, "IDAT", zlib);
        WriteChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void Decode_Rgb_AllScanlineFilters_ReconstructPixels(int filter)
    {
        // 3x3 RGB with irregular values so Sub/Up/Average/Paeth predictions all differ
        var rows = new[]
        {
            new byte[] { 10, 200, 30,   250, 5, 60,    7, 99, 180 },
            new byte[] { 90, 15, 220,   33, 166, 2,    255, 0, 128 },
            new byte[] { 1, 2, 3,       140, 141, 142, 77, 210, 9 },
        };
        var img = PngDecoder.Decode(BuildPng(3, 3, 8, colourType: 2, rows, filter));
        Assert.NotNull(img);
        for (var y = 0; y < 3; y++)
            for (var x = 0; x < 3; x++)
                Assert.Equal((rows[y][x * 3], rows[y][x * 3 + 1], rows[y][x * 3 + 2], 255), Tuple(img!.GetPixel(x, y)));
    }

    [Fact]
    public void Decode_Greyscale8_WithTrns_MakesKeyValueTransparent()
    {
        var img = PngDecoder.Decode(BuildPng(2, 1, 8, colourType: 0, [[0x10, 0x80]], trns: [0x00, 0x10]));
        Assert.Equal((16, 16, 16, 0), Tuple(img!.GetPixel(0, 0)));
        Assert.Equal((128, 128, 128, 255), Tuple(img.GetPixel(1, 0)));
    }

    [Fact]
    public void Decode_Greyscale2Bit_ScalesSubByteSamples()
    {
        // samples 0,1,2,3 packed into one byte: 00 01 10 11
        var img = PngDecoder.Decode(BuildPng(4, 1, 2, colourType: 0, [[0b00_01_10_11]]));
        Assert.Equal(new[] { 0, 85, 170, 255 }, Enumerable.Range(0, 4).Select(x => (int)img!.GetPixel(x, 0).r));
    }

    [Fact]
    public void Decode_GreyscaleAlpha8_UsesAlphaChannel()
    {
        var img = PngDecoder.Decode(BuildPng(1, 1, 8, colourType: 4, [[200, 77]]));
        Assert.Equal((200, 200, 200, 77), Tuple(img!.GetPixel(0, 0)));
    }

    [Fact]
    public void Decode_Rgb8_WithTrns_MakesKeyColourTransparent()
    {
        var img = PngDecoder.Decode(BuildPng(2, 1, 8, colourType: 2, [[1, 2, 3, 4, 5, 6]], trns: [0, 1, 0, 2, 0, 3]));
        Assert.Equal(0, img!.GetPixel(0, 0).a);
        Assert.Equal((4, 5, 6, 255), Tuple(img.GetPixel(1, 0)));
    }

    [Fact]
    public void Decode_Rgb16_UsesHighByte()
    {
        var img = PngDecoder.Decode(BuildPng(1, 1, 16, colourType: 2, [[0x12, 0x34, 0xAB, 0xCD, 0xFF, 0x00]]));
        Assert.Equal((0x12, 0xAB, 0xFF, 255), Tuple(img!.GetPixel(0, 0)));
    }

    [Fact]
    public void Decode_Rgba8_KeepsAllChannels()
    {
        var img = PngDecoder.Decode(BuildPng(1, 1, 8, colourType: 6, [[9, 8, 7, 6]]));
        Assert.Equal((9, 8, 7, 6), Tuple(img!.GetPixel(0, 0)));
    }

    private static (int r, int g, int b, int a) Tuple((byte r, byte g, byte b, byte a) p) =>
        (p.r, p.g, p.b, p.a);
}
