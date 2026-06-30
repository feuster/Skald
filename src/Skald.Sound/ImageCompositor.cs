namespace Skald.Sound;

/// <summary>
/// Pixel-space alpha compositing for <see cref="PngDecoder.PngImage"/>.
///
/// Why this exists (Bug #45 investigation): a real Sixel terminal composites
/// transparency PIXEL-BY-PIXEL on the terminal side (DEC Sixel DCS P2=1), but
/// the half-block fallback path has no such luxury — a terminal CHARACTER
/// CELL can only ever hold one glyph plus one foreground/background colour
/// pair. Rendering several separate, mostly-transparent picture layers (e.g.
/// Zork Zero's 9-layer compass icon, each layer just one coloured star point)
/// at the same screen position by issuing one independent Console.Write() per
/// layer therefore cannot work: whichever layer is drawn LAST always wins the
/// WHOLE cell outright, silently discarding any earlier layer's contribution
/// to that same cell — even though each individual layer correctly tracked
/// its own per-pixel alpha. The fix is to alpha-composite every layer drawn
/// at the same screen position into one in-memory image FIRST (exactly the
/// "src over dst" blending PIL's <c>Image.alpha_composite</c> performs — see
/// CLAUDE.md §0.4's ground-truth comparison technique), and only render the
/// resulting MERGED image, not each layer in isolation.
///
/// No Console/terminal dependency — fully unit-testable, same philosophy as
/// <see cref="SixelEncoder"/>.
/// </summary>
public static class ImageCompositor
{
    /// <summary>
    /// Composites <paramref name="src"/> over <paramref name="dst"/> using the
    /// standard premultiplied "src over dst" alpha-blending formula (the same
    /// operation PIL's <c>Image.alpha_composite</c> performs), returning a new
    /// <see cref="PngDecoder.PngImage"/> of the same dimensions. Both images
    /// must have identical width/height.
    /// </summary>
    public static PngDecoder.PngImage Over(PngDecoder.PngImage src, PngDecoder.PngImage dst)
    {
        if (src is null) throw new ArgumentNullException(nameof(src));
        if (dst is null) throw new ArgumentNullException(nameof(dst));
        if (src.Width != dst.Width || src.Height != dst.Height)
            throw new ArgumentException(
                $"Size mismatch: src={src.Width}x{src.Height} dst={dst.Width}x{dst.Height}");

        var width  = src.Width;
        var height = src.Height;
        var merged = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var (sr, sg, sb, sa) = src.GetPixel(x, y);
            var (dr, dg, db, da) = dst.GetPixel(x, y);

            var sA = sa / 255.0;
            var dA = da / 255.0;
            var outA = sA + dA * (1 - sA);

            var off = (y * width + x) * 4;
            if (outA <= 0.0001)
            {
                // Fully transparent result — leave at the default (0,0,0,0)
                // the array was already zero-initialised to.
                continue;
            }

            merged[off]     = (byte)Math.Clamp((sr * sA + dr * dA * (1 - sA)) / outA, 0, 255);
            merged[off + 1] = (byte)Math.Clamp((sg * sA + dg * dA * (1 - sA)) / outA, 0, 255);
            merged[off + 2] = (byte)Math.Clamp((sb * sA + db * dA * (1 - sA)) / outA, 0, 255);
            merged[off + 3] = (byte)Math.Clamp(outA * 255, 0, 255);
        }

        return new PngDecoder.PngImage(width, height, merged);
    }
}
