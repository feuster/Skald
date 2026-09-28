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
            var (r, g, b, a) = Blend(src.GetPixel(x, y), dst.GetPixel(x, y));
            var off = (y * width + x) * 4;
            merged[off] = r; merged[off + 1] = g; merged[off + 2] = b; merged[off + 3] = a;
        }

        return new PngDecoder.PngImage(width, height, merged);
    }

    /// <summary>
    /// Composites <paramref name="src"/> onto <paramref name="dst"/> at pixel
    /// offset (<paramref name="offsetX"/>, <paramref name="offsetY"/>) using
    /// the same blend as <see cref="Over"/>, clipped to dst's bounds. Unlike
    /// <see cref="Over"/>, src and dst need NOT be the same size or aligned —
    /// this is what lets <see cref="ComposeOverlapping"/> merge picture
    /// buffers from DIFFERENT v6 windows that occupy overlapping but not
    /// necessarily identical screen regions (see Bug #52 / CLAUDE.md 0.3).
    /// dst pixels outside src's footprint are returned unchanged.
    /// </summary>
    public static PngDecoder.PngImage OverAt(PngDecoder.PngImage src, PngDecoder.PngImage dst, int offsetX, int offsetY)
    {
        if (src is null) throw new ArgumentNullException(nameof(src));
        if (dst is null) throw new ArgumentNullException(nameof(dst));

        var merged = new byte[dst.Pixels.Length];
        Array.Copy(dst.Pixels, merged, dst.Pixels.Length);

        for (var y = 0; y < src.Height; y++)
        {
            var dy = y + offsetY;
            if (dy < 0 || dy >= dst.Height) continue;
            for (var x = 0; x < src.Width; x++)
            {
                var dx = x + offsetX;
                if (dx < 0 || dx >= dst.Width) continue;

                var srcPixel = src.GetPixel(x, y);
                if (srcPixel.a == 0) continue; // fully transparent: dst already correct there

                var off = (dy * dst.Width + dx) * 4;
                var dstPixel = (merged[off], merged[off + 1], merged[off + 2], merged[off + 3]);
                var (r, g, b, a) = Blend(srcPixel, dstPixel);
                merged[off] = r; merged[off + 1] = g; merged[off + 2] = b; merged[off + 3] = a;
            }
        }

        return new PngDecoder.PngImage(dst.Width, dst.Height, merged);
    }

    /// <summary>Standard premultiplied "src over dst" alpha blend for one pixel — the shared core of <see cref="Over"/> and <see cref="OverAt"/>.</summary>
    private static (byte r, byte g, byte b, byte a) Blend(
        (byte r, byte g, byte b, byte a) s, (byte r, byte g, byte b, byte a) d)
    {
        var sA = s.a / 255.0;
        var dA = d.a / 255.0;
        var outA = sA + dA * (1 - sA);
        if (outA <= 0.0001) return (0, 0, 0, 0);
        return (
            (byte)Math.Clamp((s.r * sA + d.r * dA * (1 - sA)) / outA, 0, 255),
            (byte)Math.Clamp((s.g * sA + d.g * dA * (1 - sA)) / outA, 0, 255),
            (byte)Math.Clamp((s.b * sA + d.b * dA * (1 - sA)) / outA, 0, 255),
            (byte)Math.Clamp(outA * 255, 0, 255));
    }

    /// <summary>
    /// One v6 window's current on-screen picture footprint: its top-left in
    /// screen CELL coordinates, its already fully-scaled/merged pixel image,
    /// and a monotonically increasing draw-order sequence number used as the
    /// Z-order tiebreaker in <see cref="ComposeOverlapping"/> (higher Seq =
    /// drawn more recently = rendered on top).
    /// </summary>
    public sealed record WindowLayer(int WindowNumber, int Col, int Row, PngDecoder.PngImage Image, long Seq);

    /// <summary>
    /// Finds every layer in <paramref name="layers"/> that overlaps the
    /// TRIGGER layer's own current footprint on screen (AABB overlap in cell
    /// space, converting each image's pixel size to a cell span via
    /// <paramref name="cellPixelWidth"/>/<paramref name="cellPixelHeight"/>),
    /// and composites all of them (trigger included) into ONE image in
    /// ascending Seq order (oldest/bottom first), returning the merged image
    /// plus its top-left cell position. Returns the trigger's own image/
    /// position UNCHANGED when nothing else overlaps it (fast path — the
    /// overwhelming majority of draw_picture calls, and IDENTICAL to the
    /// pre-Bug-#52 single-window behaviour).
    ///
    /// Background (Bug #52 / CLAUDE.md 0.3): a real v6 game can deliberately
    /// anchor several windows at the identical origin and rely on picture
    /// transparency + draw order for the visual composition (confirmed via
    /// SKALD_IO_TRACE for Zork Zero's windows 0/1/7, all anchored at Y=1 X=1,
    /// differing only in width/height) — the same idiom Zork Zero's own
    /// 9-layer compass icon already uses WITHIN one window. Sending each
    /// window's picture as its own independent Sixel/half-block output
    /// cannot reproduce that: whichever window is drawn LAST simply
    /// overwrites the screen cells an EARLIER window already painted there.
    ///
    /// Bug #78 (WinFrotz-Vergleich Runde 3, Kompassfarben R2-2): the trigger
    /// is now identified by (<paramref name="triggerWindow"/>, <paramref
    /// name="triggerCol"/>, <paramref name="triggerRow"/>) instead of by
    /// window number alone. A single v6 window can legitimately hold SEVERAL
    /// simultaneous, non-overlapping picture regions at once now (see
    /// TerminalGraphicIO's _windowBuffers, Bug #78) — Zork Zero's window 7
    /// holds its banner AND both pillars concurrently, each at a different
    /// (Col,Row). Matching on window number alone (the pre-#78 behaviour)
    /// meant <c>layers.First(l =&gt; l.WindowNumber == triggerWindow)</c> could
    /// pick ANY of that window's regions arbitrarily (dictionary/list
    /// enumeration order, not necessarily the one just drawn) — confirmed via
    /// SKALD_IO_TRACE as the direct cause of Zork Zero's window-1 compass
    /// icon never actually merging with window 7's banner (whose own baked-in
    /// compass artwork the 8 accent overlays are meant to sit on top of): by
    /// the time the compass drew, window 7's single remembered region had
    /// already been overwritten by the later-drawn right pillar, which does
    /// NOT overlap the compass, so ComposeOverlapping's fast path silently
    /// returned the compass alone -- a ground-truth Python/PIL composite of
    /// the SAME 8 layers over the banner (CLAUDE.md 0.3/0.4) had already
    /// confirmed that combination matches the WinFrotz reference exactly, so
    /// the banner never reaching the merge was the missing piece.
    ///
    /// Simplification: only DIRECT overlap with the trigger region is
    /// checked, not transitive chains (A overlaps B, B overlaps C, but A
    /// doesn't directly overlap C). No evidence of a 3-way transitive case
    /// exists yet; a future game needing it would require a full connected-
    /// components pass over all layers instead of this direct-neighbour check.
    /// </summary>
    public static (PngDecoder.PngImage Image, int Col, int Row) ComposeOverlapping(
        IReadOnlyList<WindowLayer> layers, int triggerWindow, int triggerCol, int triggerRow, int cellPixelWidth, int cellPixelHeight)
    {
        var trigger = layers.First(l => l.WindowNumber == triggerWindow && l.Col == triggerCol && l.Row == triggerRow);
        var triggerBounds = CellBounds(trigger, cellPixelWidth, cellPixelHeight);

        // Transitive closure: a layer joins if it overlaps ANY already-involved layer, not just
        // the trigger. Needed for Zork Zero's final pic=481 draw (small, overlaps only the
        // banner): without the closure the compass region (overlaps the banner, not 481) was
        // left out, and the opaque banner union got sixel-painted over the finished compass.
        var involved = new List<WindowLayer> { trigger };
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var l in layers)
            {
                if (involved.Contains(l)) continue;
                var lb = CellBounds(l, cellPixelWidth, cellPixelHeight);
                if (involved.Any(i => Overlaps(CellBounds(i, cellPixelWidth, cellPixelHeight), lb)))
                {
                    involved.Add(l);
                    grew = true;
                }
            }
        }

        if (involved.Count == 1) return (trigger.Image, trigger.Col, trigger.Row);

        var minCol    = involved.Min(l => l.Col);
        var minRow    = involved.Min(l => l.Row);
        var maxColEnd = involved.Max(l => CellBounds(l, cellPixelWidth, cellPixelHeight).colEnd);
        var maxRowEnd = involved.Max(l => CellBounds(l, cellPixelWidth, cellPixelHeight).rowEnd);

        var canvasW = Math.Max(1, (maxColEnd - minCol) * cellPixelWidth);
        var canvasH = Math.Max(1, (maxRowEnd - minRow) * cellPixelHeight);
        var canvas  = new PngDecoder.PngImage(canvasW, canvasH, new byte[canvasW * canvasH * 4]);

        foreach (var l in involved.OrderBy(l => l.Seq))
        {
            var offX = (l.Col - minCol) * cellPixelWidth;
            var offY = (l.Row - minRow) * cellPixelHeight;
            canvas = OverAt(l.Image, canvas, offX, offY);
        }

        return (canvas, minCol, minRow);
    }

    private static (int col, int row, int colEnd, int rowEnd) CellBounds(WindowLayer l, int cellPixelWidth, int cellPixelHeight)
    {
        var colSpan = Math.Max(1, (l.Image.Width  + cellPixelWidth  - 1) / cellPixelWidth);
        var rowSpan = Math.Max(1, (l.Image.Height + cellPixelHeight - 1) / cellPixelHeight);
        return (l.Col, l.Row, l.Col + colSpan, l.Row + rowSpan);
    }

    private static bool Overlaps(
        (int col, int row, int colEnd, int rowEnd) a,
        (int col, int row, int colEnd, int rowEnd) b) =>
        a.col < b.colEnd && a.colEnd > b.col && a.row < b.rowEnd && a.rowEnd > b.row;
}
