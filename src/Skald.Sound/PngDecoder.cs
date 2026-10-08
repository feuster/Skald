using System.IO.Compression;

namespace Skald.Sound;

/// <summary>
/// Minimal PNG decoder sufficient for Z-Machine v6 Blorb picture resources.
/// Supports: RGBA/RGB/Grayscale/Palette colour types, bit depths 1/2/4/8/16.
/// Does NOT support interlaced PNGs (rare in Blorb bundles).
/// Output is always RGBA8888 as a flat byte[] of width*height*4 bytes.
/// </summary>
public static class PngDecoder
{
    // ── Public API ────────────────────────────────────────────────────────

    public sealed class PngImage
    {
        public int    Width    { get; }
        public int    Height   { get; }
        /// <summary>RGBA8888 pixels, row-major, top-to-bottom.</summary>
        public byte[] Pixels   { get; }
        /// <summary>Palette index per pixel (colour type 3 only), else null.</summary>
        public byte[]? Indices { get; init; }
        /// <summary>RGB palette triples (colour type 3 only), else null.</summary>
        public byte[]? Palette { get; init; }

        public PngImage(int w, int h, byte[] pixels)
        { Width = w; Height = h; Pixels = pixels; }

        public (byte r, byte g, byte b, byte a) GetPixel(int x, int y)
        {
            var idx = (y * Width + x) * 4;
            return (Pixels[idx], Pixels[idx+1], Pixels[idx+2], Pixels[idx+3]);
        }
    }

    /// <summary>
    /// Decodes a PNG byte array to RGBA8888.
    /// Returns null if the data is not a valid PNG or an unsupported variant.
    /// </summary>
    public static PngImage? Decode(byte[] png)
    {
        try { return DecodeInternal(png); }
        catch { return null; }
    }

    // ── Internal decoder ──────────────────────────────────────────────────

    private static PngImage? DecodeInternal(byte[] png)
    {
        if (png == null || png.Length < 33) return null;

        // Verify PNG signature
        if (png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47)
            return null;

        int    width = 0, height = 0, bitDepth = 0, colourType = 0;
        byte[]? palette = null;
        // tRNS: for colourType 3 = per-palette-index alpha bytes;
        //       for colourType 0 = single 16-bit grey value that is transparent;
        //       for colourType 2 = single R/G/B 16-bit triple that is transparent.
        // (Z-Machine Blorb pictures only ever use colourType 3 with a tRNS chunk
        //  in practice, but all three forms are handled per the PNG spec.)
        byte[]? trns    = null;
        var    idatBlocks = new List<byte[]>();

        // Walk chunks
        var pos = 8;
        while (pos + 8 <= png.Length)
        {
            var len  = ReadInt32Be(png, pos);
            var type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.Skip(pos + 8).Take(len).ToArray();
            pos += 12 + len;   // length(4) + type(4) + data(len) + crc(4)

            switch (type)
            {
                case "IHDR":
                    width      = ReadInt32Be(data, 0);
                    height     = ReadInt32Be(data, 4);
                    bitDepth   = data[8];
                    colourType = data[9];
                    if (data[12] != 0) return null;   // interlace not supported
                    break;
                case "PLTE":
                    palette = data;
                    break;
                case "tRNS":
                    trns = data;
                    break;
                case "IDAT":
                    idatBlocks.Add(data);
                    break;
                case "IEND":
                    goto done;
            }
        }
        done:

        if (width == 0 || height == 0 || idatBlocks.Count == 0) return null;

        // Decompress IDAT (zlib = 2-byte header + deflate)
        var compressed = ConcatArrays(idatBlocks);
        var raw = ZlibDecompress(compressed);

        // Reconstruct scanlines
        int samplesPerPixel = colourType switch
        {
            0 => 1,   // greyscale
            2 => 3,   // RGB
            3 => 1,   // indexed
            4 => 2,   // greyscale+alpha
            6 => 4,   // RGBA
            _ => throw new InvalidOperationException($"Unknown colour type {colourType}")
        };
        var bytesPerSample = Math.Max(1, bitDepth / 8);
        var stride = (width * samplesPerPixel * bitDepth + 7) / 8;

        var scanlines = Reconstruct(raw, width, height, stride, samplesPerPixel, bitDepth);

        // Convert to RGBA
        var pixels = new byte[width * height * 4];
        var idxArr = (colourType == 3 && palette != null) ? new byte[width * height] : null;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = SampleToRgba(
                    scanlines, y, x, width, bitDepth, colourType, samplesPerPixel, palette, trns);
                var dst = (y * width + x) * 4;
                pixels[dst]     = r;
                pixels[dst + 1] = g;
                pixels[dst + 2] = b;
                pixels[dst + 3] = a;
                if (idxArr != null) idxArr[y * width + x] = (byte)GetSample(scanlines, y, x, 0, width, bitDepth, 1);
            }
        }

        return new PngImage(width, height, pixels) { Indices = idxArr, Palette = idxArr != null ? palette : null };
    }

    // ── Scanline reconstruction (PNG filter types 0–4) ────────────────────

    private static byte[,] Reconstruct(byte[] raw, int width, int height,
        int stride, int samplesPerPixel, int bitDepth)
    {
        var bpp  = Math.Max(1, (samplesPerPixel * bitDepth) / 8);
        var lines = new byte[height, stride];
        var pos  = 0;
        for (var y = 0; y < height; y++)
        {
            var filter = raw[pos++];
            for (var i = 0; i < stride; i++)
            {
                var x   = raw[pos++];
                var a   = i >= bpp        ? lines[y, i - bpp]   : (byte)0;
                var b   = y > 0           ? lines[y - 1, i]     : (byte)0;
                var c   = (y > 0 && i >= bpp) ? lines[y - 1, i - bpp] : (byte)0;
                lines[y, i] = filter switch
                {
                    0 => x,
                    1 => (byte)(x + a),
                    2 => (byte)(x + b),
                    3 => (byte)(x + (a + b) / 2),
                    4 => (byte)(x + Paeth(a, b, c)),
                    _ => x,
                };
            }
        }
        return lines;
    }

    private static int Paeth(int a, int b, int c)
    {
        var p  = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    // ── Sample → RGBA conversion ──────────────────────────────────────────

    private static (byte r, byte g, byte b, byte a) SampleToRgba(
        byte[,] lines, int y, int x, int width,
        int bitDepth, int colourType, int samplesPerPixel, byte[]? palette, byte[]? trns)
    {
        if (colourType == 3 && palette != null)
        {
            // Indexed colour. tRNS (if present) holds one alpha byte per
            // palette index, in palette order, and may be SHORTER than the
            // full palette (missing entries default to fully opaque per the
            // PNG spec). Blorb picture resources rely on this — e.g. index 0
            // is the "transparent" colour key used to layer several pictures
            // into one composite image, so skipping tRNS here makes every
            // draw_picture call paint an opaque rectangle and silently erase
            // whatever was drawn underneath.
            var idx = GetSample(lines, y, x, 0, width, bitDepth, 1);
            var pi  = idx * 3;
            if (pi + 2 >= palette.Length) return ((byte)0, (byte)0, (byte)0, (byte)255);
            var alpha = (trns != null && idx < trns.Length) ? trns[idx] : (byte)255;
            return (palette[pi], palette[pi+1], palette[pi+2], alpha);
        }

        if (colourType == 0)
        {
            var raw = GetSample(lines, y, x, 0, width, bitDepth, 1);
            var v   = Scale(raw, bitDepth);
            // tRNS for greyscale = one 16-bit sample value (at the image's
            // own bit depth, stored big-endian) that should render as
            // transparent wherever it occurs exactly.
            var alpha = (trns != null && trns.Length >= 2 &&
                         raw == ((trns[0] << 8) | trns[1]))
                ? (byte)0 : (byte)255;
            return (v, v, v, alpha);
        }

        if (colourType == 4)
        {
            var v = Scale(GetSample(lines, y, x, 0, width, bitDepth, 2), bitDepth);
            var a = Scale(GetSample(lines, y, x, 1, width, bitDepth, 2), bitDepth);
            return (v, v, v, a);
        }

        if (colourType == 2)
        {
            var rawR = GetSample(lines, y, x, 0, width, bitDepth, 3);
            var rawG = GetSample(lines, y, x, 1, width, bitDepth, 3);
            var rawB = GetSample(lines, y, x, 2, width, bitDepth, 3);
            // tRNS for truecolour = one R/G/B triple (16-bit each, at the
            // image's own bit depth) that should render as transparent.
            var alpha = (trns != null && trns.Length >= 6 &&
                         rawR == ((trns[0] << 8) | trns[1]) &&
                         rawG == ((trns[2] << 8) | trns[3]) &&
                         rawB == ((trns[4] << 8) | trns[5]))
                ? (byte)0 : (byte)255;
            return (Scale(rawR, bitDepth), Scale(rawG, bitDepth), Scale(rawB, bitDepth), alpha);
        }

        // RGBA (colourType == 6)
        return (
            Scale(GetSample(lines, y, x, 0, width, bitDepth, 4), bitDepth),
            Scale(GetSample(lines, y, x, 1, width, bitDepth, 4), bitDepth),
            Scale(GetSample(lines, y, x, 2, width, bitDepth, 4), bitDepth),
            Scale(GetSample(lines, y, x, 3, width, bitDepth, 4), bitDepth));
    }

    /// <summary>Extracts the n-th sample for pixel x on scanline y.</summary>
    private static int GetSample(byte[,] lines, int y, int x, int ch,
        int width, int bitDepth, int spp)
    {
        if (bitDepth >= 8)
        {
            var bytesPerSample = bitDepth / 8;
            var byteIdx = (x * spp + ch) * bytesPerSample;
            if (bitDepth == 16)
                return (lines[y, byteIdx] << 8) | lines[y, byteIdx + 1];
            return lines[y, byteIdx];
        }
        // Sub-byte depths (1, 2, 4)
        var bit     = (x * spp + ch) * bitDepth;
        var bytePos = bit / 8;
        var shift   = 8 - bitDepth - (bit % 8);
        var mask    = (1 << bitDepth) - 1;
        return (lines[y, bytePos] >> shift) & mask;
    }

    /// <summary>Scales a sample from its native bit-depth to 8-bit (0–255).</summary>
    private static byte Scale(int value, int bitDepth) => bitDepth switch
    {
        1  => (byte)(value * 255),
        2  => (byte)(value * 85),
        4  => (byte)(value * 17),
        8  => (byte)value,
        16 => (byte)(value >> 8),
        _  => (byte)value,
    };

    // ── zlib helper ───────────────────────────────────────────────────────

    private static byte[] ZlibDecompress(byte[] data)
    {
        // zlib stream = 2-byte CMF/FLG header + deflate data + 4-byte Adler-32
        using var input  = new MemoryStream(data, 2, data.Length - 2);
        using var ds     = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        ds.CopyTo(output);
        return output.ToArray();
    }

    // ── Utilities ─────────────────────────────────────────────────────────

    private static int ReadInt32Be(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset+1] << 16) |
        (data[offset+2] <<  8) |  data[offset+3];

    private static byte[] ConcatArrays(List<byte[]> blocks)
    {
        var total = blocks.Sum(b => b.Length);
        var result = new byte[total];
        var pos = 0;
        foreach (var b in blocks) { b.CopyTo(result, pos); pos += b.Length; }
        return result;
    }
}
