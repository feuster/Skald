namespace Skald.Sound;

/// <summary>
/// Scale2x (AdvMAME2x) pixel-art upscaler, 2x in both directions.
/// Algorithm: https://www.scale2x.it/algorithm (docs/Scale2x.txt). Console-free and pure,
/// so it is unit-testable. Output pixels are always copies of input pixels (no blending),
/// so the colour set of the source is preserved exactly.
/// </summary>
public static class Scale2x
{
    /// <summary>Returns a (2w x 2h) copy of <paramref name="src"/>. Border: nearest edge pixel is reused.</summary>
    public static PngDecoder.PngImage Apply(PngDecoder.PngImage src)
    {
        ArgumentNullException.ThrowIfNull(src);
        int w = src.Width, h = src.Height;
        if (w == 0 || h == 0) return src;

        // Pack RGBA into uint for fast equality; fully transparent pixels are all "equal".
        var px = new uint[w * h];
        var s  = src.Pixels;
        for (int i = 0; i < px.Length; i++)
        {
            int o = i * 4;
            px[i] = s[o + 3] == 0 ? 0u
                  : (uint)(s[o] << 24 | s[o + 1] << 16 | s[o + 2] << 8 | s[o + 3]);
        }

        var dst = new byte[w * 2 * h * 2 * 4];
        int dw = w * 2;

        for (int y = 0; y < h; y++)
        {
            int yu = y > 0 ? y - 1 : 0, yd = y < h - 1 ? y + 1 : h - 1;
            for (int x = 0; x < w; x++)
            {
                int xl = x > 0 ? x - 1 : 0, xr = x < w - 1 ? x + 1 : w - 1;
                int e = y * w + x;
                uint B = px[yu * w + x], D = px[y * w + xl], F = px[y * w + xr], H = px[yd * w + x];

                int i0 = e, i1 = e, i2 = e, i3 = e;   // source index each output pixel is copied from
                if (B != H && D != F)
                {
                    if (D == B) i0 = y * w + xl;      // D (== B)
                    if (B == F) i1 = y * w + xr;      // F (== B)
                    if (D == H) i2 = y * w + xl;      // D
                    if (H == F) i3 = y * w + xr;      // F
                }

                Copy(s, i0, dst, (2 * y) * dw + 2 * x);
                Copy(s, i1, dst, (2 * y) * dw + 2 * x + 1);
                Copy(s, i2, dst, (2 * y + 1) * dw + 2 * x);
                Copy(s, i3, dst, (2 * y + 1) * dw + 2 * x + 1);
            }
        }
        return new PngDecoder.PngImage(dw, h * 2, dst);
    }

    private static void Copy(byte[] s, int si, byte[] d, int di)
        => Buffer.BlockCopy(s, si * 4, d, di * 4, 4);
}

