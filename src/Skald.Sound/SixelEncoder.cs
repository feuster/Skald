using System.Text;

namespace Skald.Sound;

/// <summary>
/// Encodes RGBA images (as decoded by <see cref="PngDecoder"/>) into DEC Sixel
/// escape sequences for terminals that support the Sixel graphics protocol
/// (xterm -ti vt340, mlterm, WezTerm, foot, contour, mintty, recent Windows
/// Terminal builds, etc.).
///
/// Colour handling: pixels are quantised onto a uniform RGB colour cube
/// (<paramref name="levelsPerChannel"/> levels per channel, default 6×6×6 =
/// 216 colours) so the number of Sixel colour registers stays bounded. Only
/// registers that are actually used by the image are emitted, keeping the
/// escape sequence as small as possible. Pixels whose alpha channel is below
/// <see cref="AlphaThreshold"/> are treated as fully transparent and are
/// skipped in every colour pass, so the terminal's own background colour
/// shows through instead of being painted over.
///
/// This class has no Console/terminal dependency and is therefore fully
/// unit-testable; the actual "is this terminal Sixel-capable" decision and
/// the Console.Write() call live in Skald.Terminal (SixelCapability /
/// TerminalGraphicIO).
/// </summary>
public static class SixelEncoder
{
    /// <summary>Pixels with alpha below this value are treated as transparent.</summary>
    public const byte AlphaThreshold = 128;

    /// <summary>Up to this many distinct colours the image is encoded with its exact palette.</summary>
    public const int MaxExactColours = 200;

    /// <summary>Default number of quantisation levels per RGB channel (6×6×6 = 216 colours).</summary>
    public const int DefaultLevelsPerChannel = 6;

    /// <summary>
    /// Encodes <paramref name="img"/> as a complete Sixel escape sequence
    /// (DCS introducer ... raster attributes ... palette ... pixel data ... ST).
    /// </summary>
    public static string Encode(PngDecoder.PngImage img, int levelsPerChannel = DefaultLevelsPerChannel, bool exactPalette = true)
    {
        if (img is null) throw new ArgumentNullException(nameof(img));
        levelsPerChannel = Math.Clamp(levelsPerChannel, 2, 16);

        var width  = img.Width;
        var height = img.Height;

        // 1. Quantise every pixel onto the colour cube. -1 = transparent.
        var cubeIndex   = new int[width * height];
        var registerOf  = new Dictionary<int, int>();   // cube index -> register number
        var usedCubes   = new List<int>();              // in first-seen order

        // Exact-palette mode: few distinct colours (EGA-style Blorb art) keep true colours (no cube banding).
        var exact = new HashSet<int>();
        for (var y0 = 0; y0 < height && exact.Count <= MaxExactColours; y0++)
            for (var x0 = 0; x0 < width && exact.Count <= MaxExactColours; x0++)
            {
                var (r0, g0, b0, a0) = img.GetPixel(x0, y0);
                if (a0 >= AlphaThreshold) exact.Add((r0 << 16) | (g0 << 8) | b0);
            }
        // Too many colours for an exact palette (smoothed art composed with icons): map onto the most frequent colours
        // instead of the coarse cube, which shifted whole banners to a few wrong tones (ZorkZero Kitchen: 11 cube colours).
        var popular = exactPalette && exact.Count > MaxExactColours ? PopularColourMap(img) : null;
        var useExact = exactPalette;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = y * width + x;
                var (r, g, b, a) = img.GetPixel(x, y);
                if (a < AlphaThreshold) { cubeIndex[i] = -1; continue; }

                var rgb = (r << 16) | (g << 8) | b;
                var cube = popular is not null ? popular[rgb] : useExact ? rgb : ToCubeIndex(r, g, b, levelsPerChannel);
                cubeIndex[i] = cube;
                if (!registerOf.ContainsKey(cube))
                {
                    registerOf[cube] = registerOf.Count;
                    usedCubes.Add(cube);
                }
            }
        }

        var sb = new StringBuilder();
        // DCS introducer "ESC P p1;p2;p3 q" — p2=1 is the critical part: it tells
        // the terminal that pixel positions with NO colour set in this image
        // (i.e. our transparent/skipped pixels) should keep showing whatever is
        // already on screen there, instead of being painted with the background
        // colour (register 0, usually black — the terminal's DEFAULT action when
        // p2 is omitted/0). Without this, layering several pictures at the same
        // screen position — exactly what Zork Zero's composite status-window
        // graphics do — has every later picture opaquely erase the one before it,
        // even though PngDecoder/this encoder correctly tracked alpha per pixel.
        sb.Append("\x1bP0;1;0q");
        sb.Append($"\"1;1;{width};{height}");

        // 2. Palette definitions (only colours actually used by the image).
        foreach (var cube in usedCubes)
        {
            int rPct, gPct, bPct;
            if (useExact)
            {
                rPct = (int)Math.Round(((cube >> 16) & 255) * 100.0 / 255.0);
                gPct = (int)Math.Round(((cube >> 8) & 255) * 100.0 / 255.0);
                bPct = (int)Math.Round((cube & 255) * 100.0 / 255.0);
            }
            else
            {
                var (rl, gl, bl) = FromCubeIndex(cube, levelsPerChannel);
                rPct = LevelToPercent(rl, levelsPerChannel);
                gPct = LevelToPercent(gl, levelsPerChannel);
                bPct = LevelToPercent(bl, levelsPerChannel);
            }
            sb.Append($"#{registerOf[cube]};2;{rPct};{gPct};{bPct}");
        }

        // 3. Pixel data, one 6-pixel-tall band at a time.
        for (var bandTop = 0; bandTop < height; bandTop += 6)
        {
            var bandHeight = Math.Min(6, height - bandTop);
            var colorsInBand = ColoursInBand(cubeIndex, width, bandTop, bandHeight);

            for (var ci = 0; ci < colorsInBand.Count; ci++)
            {
                var cube = colorsInBand[ci];
                sb.Append('#').Append(registerOf[cube]);
                AppendSixelRow(sb, cubeIndex, cube, width, bandTop, bandHeight);
                if (ci < colorsInBand.Count - 1) sb.Append('$');
            }
            if (bandTop + 6 < height) sb.Append('-');
        }

        sb.Append("\x1b\\");
        return sb.ToString();
    }

    /// <summary>Maximum number of Sixel colour registers used for a many-colour image (common terminal limit).</summary>
    public const int MaxRegisters = 256;

    /// <summary>Maps every opaque colour of the image to the nearest of its <see cref="MaxRegisters"/> most frequent colours.</summary>
    private static Dictionary<int, int> PopularColourMap(PngDecoder.PngImage img)
    {
        var count = new Dictionary<int, int>();
        for (var y = 0; y < img.Height; y++)
            for (var x = 0; x < img.Width; x++)
            {
                var (r, g, b, a) = img.GetPixel(x, y);
                if (a < AlphaThreshold) continue;
                var rgb = (r << 16) | (g << 8) | b;
                count[rgb] = count.GetValueOrDefault(rgb) + 1;
            }
        var palette = count.OrderByDescending(kv => kv.Value).Take(MaxRegisters).Select(kv => kv.Key).ToArray();
        var map = new Dictionary<int, int>(count.Count);
        foreach (var rgb in count.Keys)
        {
            int best = palette[0], bestD = int.MaxValue;
            foreach (var p in palette)
            {
                int dr = ((rgb >> 16) & 255) - ((p >> 16) & 255), dg = ((rgb >> 8) & 255) - ((p >> 8) & 255), db = (rgb & 255) - (p & 255);
                var d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = p; if (d == 0) break; }
            }
            map[rgb] = best;
        }
        return map;
    }

    // ── Colour cube quantisation ────────────────────────────────────────────

    private static int ToCubeIndex(byte r, byte g, byte b, int levels)
    {
        var rl = QuantizeChannel(r, levels);
        var gl = QuantizeChannel(g, levels);
        var bl = QuantizeChannel(b, levels);
        return (rl * levels + gl) * levels + bl;
    }

    private static (int r, int g, int b) FromCubeIndex(int cube, int levels)
    {
        var bl = cube % levels;
        var rest = cube / levels;
        var gl = rest % levels;
        var rl = rest / levels;
        return (rl, gl, bl);
    }

    private static int QuantizeChannel(byte value, int levels) =>
        Math.Min(levels - 1, value * levels / 256);

    /// <summary>Bucket level (0..levels-1) -> representative colour, as 0-100% (Sixel colour spec mode 2 = RGB).</summary>
    private static int LevelToPercent(int level, int levels)
    {
        var midpoint = (level + 0.5) * 256.0 / levels;          // 0..256
        var pct = midpoint / 255.0 * 100.0;
        return (int)Math.Round(Math.Clamp(pct, 0, 100));
    }

    // ── Band/row helpers ─────────────────────────────────────────────────────

    /// <summary>Distinct colour-cube indices that appear anywhere in the given band, in first-seen order.</summary>
    private static List<int> ColoursInBand(int[] cubeIndex, int width, int bandTop, int bandHeight)
    {
        var seen = new HashSet<int>();
        var order = new List<int>();
        for (var dy = 0; dy < bandHeight; dy++)
        {
            var rowBase = (bandTop + dy) * width;
            for (var x = 0; x < width; x++)
            {
                var cube = cubeIndex[rowBase + x];
                if (cube >= 0 && seen.Add(cube)) order.Add(cube);
            }
        }
        return order;
    }

    /// <summary>
    /// Appends one colour's Sixel-encoded row for the given band (RLE-compressed).
    /// Each output character encodes up to 6 vertical pixels via bits 0..5
    /// (bit set = pixel belongs to <paramref name="targetCube"/>), offset by 0x3F.
    /// </summary>
    private static void AppendSixelRow(
        StringBuilder sb, int[] cubeIndex, int targetCube, int width, int bandTop, int bandHeight)
    {
        var x = 0;
        while (x < width)
        {
            var value = SixelValueAt(cubeIndex, targetCube, width, bandTop, bandHeight, x);
            var run = 1;
            while (x + run < width &&
                   SixelValueAt(cubeIndex, targetCube, width, bandTop, bandHeight, x + run) == value)
                run++;

            var ch = (char)(0x3F + value);
            if (run >= 4)
                sb.Append('!').Append(run).Append(ch);
            else
                sb.Append(ch, run);

            x += run;
        }
    }

    private static int SixelValueAt(
        int[] cubeIndex, int targetCube, int width, int bandTop, int bandHeight, int x)
    {
        var v = 0;
        for (var dy = 0; dy < bandHeight; dy++)
            if (cubeIndex[(bandTop + dy) * width + x] == targetCube)
                v |= 1 << dy;
        return v;
    }
}
