using Skald.Config;
using Skald.IO;
using Spectre.Console;

namespace Skald.Terminal;

/// <summary>
/// Terminal implementation of IGraphicIO for Z-Machine v6.
///
/// Pixel rendering in a character-cell terminal is inherently approximate.
/// Strategy:
///   - draw_picture: renders PNG data either as real DEC Sixel graphics
///     (Skald.Sound.SixelEncoder) when the terminal supports it, or as
///     Unicode half-block characters with 24-bit ANSI colour otherwise.
///     Which path is used is controlled by config.json "graphics.mode"
///     ("auto" | "sixel" | "halfBlock") — see SixelCapability for the
///     auto-detection heuristic.
///   - erase_picture: fills the area with background-coloured spaces
///     (approximated as blank lines).
///   - scroll_window / apply_layout: tracked but not visually acted upon;
///     text output continues to flow through the existing TerminalIO.
/// </summary>
internal sealed class TerminalGraphicIO : TerminalIO, IGraphicIO
{
    public TerminalGraphicIO(InterpreterConfig? config = null)
        : base(config) { }

    // ── IGraphicIO ────────────────────────────────────────────────────────

    public void DrawPicture(int picNum, byte[]? pngData, int x, int y)
    {
        if (pngData is not null)
        {
            var img = Skald.Sound.PngDecoder.Decode(pngData);
            if (img is not null)
            {
                if (ShouldUseSixel())
                    RenderSixel(img);
                else
                    RenderHalfBlock(img);
                return;
            }
        }

        // Fallback: placeholder panel
        var sizeInfo = "";
        if (pngData is not null)
        {
            var (w, h) = Skald.Sound.BlorbResourceMap.ReadPngDimensions(pngData);
            if (w > 0) sizeInfo = $" ({w}\u00d7{h}px)";
        }
        try
        {
            AnsiConsole.Write(
                new Panel($"[dim]\U0001F5BC  Picture {picNum}{sizeInfo}[/]")
                    .BorderColor(Color.Grey35)
                    .Padding(0, 0));
        }
        catch { Console.WriteLine($"[Picture {picNum}{sizeInfo}]"); }
    }

    /// <summary>
    /// Decides whether to render via Sixel for the current picture, based on
    /// config.json "graphics.mode" and (in "auto" mode) SixelCapability.Detect().
    /// </summary>
    private bool ShouldUseSixel() => _config.Graphics.Mode switch
    {
        GraphicsMode.Sixel     => true,
        GraphicsMode.HalfBlock => false,
        _                      => SixelCapability.Detect(),
    };

    /// <summary>
    /// Renders a PngImage as a DEC Sixel escape sequence via Skald.Sound.SixelEncoder.
    /// The image is downscaled first so the escape sequence stays a reasonable
    /// size and the picture fits the visible terminal area (approximated from
    /// the character-cell window size, assuming a roughly 8×16px monospace font).
    /// </summary>
    private void RenderSixel(Skald.Sound.PngDecoder.PngImage img)
    {
        var maxCols = Math.Max(1, Console.WindowWidth  > 0 ? Console.WindowWidth  - 2 : 78);
        var maxRows = Math.Max(1, Console.WindowHeight > 0 ? Console.WindowHeight - 2 : 22);
        var maxPxWidth  = maxCols * 8;
        var maxPxHeight = maxRows * 16;
        var scale = Math.Max(1, Math.Max(
            (img.Width  + maxPxWidth  - 1) / maxPxWidth,
            (img.Height + maxPxHeight - 1) / maxPxHeight));

        var src = scale > 1 ? Downscale(img, scale) : img;
        var sixel = Skald.Sound.SixelEncoder.Encode(src, _config.Graphics.SixelColorLevels);
        Console.Write(sixel);
        Console.WriteLine();
    }

    /// <summary>Box-downscales an image by averaging scale×scale pixel blocks.</summary>
    private static Skald.Sound.PngDecoder.PngImage Downscale(Skald.Sound.PngDecoder.PngImage img, int scale)
    {
        var w = Math.Max(1, (img.Width  + scale - 1) / scale);
        var h = Math.Max(1, (img.Height + scale - 1) / scale);
        var pixels = new byte[w * h * 4];
        for (var dy = 0; dy < h; dy++)
        for (var dx = 0; dx < w; dx++)
        {
            var (r, g, b, a) = AveragePixels(img, dx * scale, dy * scale, scale);
            var dst = (dy * w + dx) * 4;
            pixels[dst]     = r;
            pixels[dst + 1] = g;
            pixels[dst + 2] = b;
            pixels[dst + 3] = a;
        }
        return new Skald.Sound.PngDecoder.PngImage(w, h, pixels);
    }

    /// <summary>
    /// Renders a PngImage using Unicode half-block characters (\u2584 = ▄).
    /// Each terminal row covers 2 pixel rows:
    ///   background colour = top pixel, foreground colour = bottom pixel.
    /// Requires a terminal with ANSI 24-bit colour support.
    /// Falls back to 4-bit colour on older terminals.
    /// </summary>
    private static void RenderHalfBlock(Skald.Sound.PngDecoder.PngImage img)
    {
        // Scale to at most 80 columns / 24 rows
        var maxCols = Math.Max(1, Console.WindowWidth  > 0 ? Console.WindowWidth  - 2 : 78);
        var maxRows = Math.Max(1, Console.WindowHeight > 0 ? Console.WindowHeight / 2 - 2 : 22);
        var scaleX  = Math.Max(1, (img.Width  + maxCols - 1) / maxCols);
        var scaleY  = Math.Max(1, (img.Height + maxRows * 2 - 1) / (maxRows * 2));
        var scale   = Math.Max(scaleX, scaleY);
        var cols    = (img.Width  + scale - 1) / scale;
        var rows    = (img.Height + scale * 2 - 1) / (scale * 2);

        var sb = new System.Text.StringBuilder();
        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                var topY = row * scale * 2;
                var botY = topY + scale;
                var px   = col * scale;

                var (tr, tg, tb, _) = AveragePixels(img, px, topY, scale);
                var (br, bg, bb, _) = AveragePixels(img, px, botY, scale);

                // ANSI 24-bit: bg = top row, fg = bottom row + half-block char
                sb.Append($"\x1b[48;2;{tr};{tg};{tb}m\x1b[38;2;{br};{bg};{bb}m\u2584");
            }
            sb.Append("\x1b[0m\n");
        }
        Console.Write(sb);
    }

    /// <summary>Averages pixels in a scale×scale block, clamped to image bounds.</summary>
    private static (byte r, byte g, byte b, byte a) AveragePixels(
        Skald.Sound.PngDecoder.PngImage img, int startX, int startY, int scale)
    {
        int r = 0, g = 0, b = 0, a = 0, n = 0;
        for (var dy = 0; dy < scale; dy++)
        for (var dx = 0; dx < scale; dx++)
        {
            var px = Math.Min(startX + dx, img.Width  - 1);
            var py = Math.Min(startY + dy, img.Height - 1);
            var (pr, pg, pb, pa) = img.GetPixel(px, py);
            r += pr; g += pg; b += pb; a += pa; n++;
        }
        return n == 0 ? ((byte)0, (byte)0, (byte)0, (byte)255)
            : ((byte)(r/n), (byte)(g/n), (byte)(b/n), (byte)(a/n));
    }

    public void ErasePictureArea(int x, int y, int height, int width)
    {
        // Approximate: output blank lines proportional to pixel height.
        // In a character-cell terminal 1 line ≈ font-height pixels.
        // We use a conservative 1-line-per-16-pixels estimate.
        var lines = Math.Max(1, height / 16);
        for (var i = 0; i < lines; i++)
            Console.WriteLine();
    }

    public void ScrollWindowPixels(int window, int pixels)
    {
        // Approximate upward scroll: positive pixels → scroll up
        if (pixels > 0)
        {
            var lines = Math.Max(1, pixels / 16);
            for (var i = 0; i < lines; i++)
                Console.WriteLine();
        }
    }

    public void ApplyWindowLayout(WindowLayout[] windows)
    {
        // No visual repaint needed for terminal — the active window
        // change is already handled via SetWindow/SetCursor from IO.
        // We could in future reposition the Spectre live-display here.
    }
}
