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
    private WindowLayout[]? _layout;

    /// <summary>
    /// Cached, FIXED screen-top anchor row. <c>Console.WindowTop</c> tracks the
    /// scroll position of the VISIBLE viewport within the console's scrollback
    /// buffer — it keeps increasing as window 0's normal text output scrolls
    /// the screen. v6 window 1 (the banner/status area) is meant to stay
    /// VISUALLY PINNED at the physical top of the screen for the whole session,
    /// the same way a real interpreter renders it. Re-reading Console.WindowTop
    /// on every SetCursor/DrawPicture call (as this code originally did) made
    /// each subsequent window-1 write drift further down as window 0 scrolled —
    /// e.g. a banner drawn early stayed near row 0, but a second window-1 label
    /// printed after several lines of room-description text had already
    /// scrolled the screen ended up many rows below, completely disconnected
    /// from the banner (see Bug #37). Capturing the anchor ONCE and reusing it
    /// keeps every window-1 write at the same physical screen row for the
    /// whole session, until an explicit full-screen clear re-anchors it.
    /// </summary>
    private int? _screenTopRow;

    private int ScreenTopRow()
    {
        _screenTopRow ??= SafeWindowTop();
        return _screenTopRow.Value;
    }

    private static int SafeWindowTop() { try { return Console.WindowTop; } catch { return 0; } }

    /// <summary>
    /// Clamps a (col,row) pair into the console's actual buffer bounds.
    /// Without this, a computed target outside the real (often quite short,
    /// e.g. a maximized-but-not-tall window) console buffer threw an
    /// ArgumentOutOfRangeException that was caught and silently dropped —
    /// the position update (and whatever was about to be drawn there) simply
    /// never happened, with no visible sign why. Seen for Zork Zero's tall
    /// (166px) banner pillar pieces on a short terminal window.
    /// </summary>
    private static (int col, int row) ClampToBuffer(int col, int row)
    {
        var maxCol = 0; var maxRow = 0;
        try { maxCol = Math.Max(0, Console.BufferWidth  - 1); } catch { }
        try { maxRow = Math.Max(0, Console.BufferHeight - 1); } catch { }
        return (Math.Clamp(col, 0, maxCol), Math.Clamp(row, 0, maxRow));
    }

    public TerminalGraphicIO(InterpreterConfig? config = null)
        : base(config) { }

    /// <summary>
    /// Resolves the on-screen origin (0-based row/col, before the fixed
    /// screen-top anchor) of the given v6 window from the layout snapshot
    /// last pushed via ApplyWindowLayout. Falls back to (0,0) if no layout
    /// has been received yet (shouldn't normally happen — GraphicMachine.Boot()
    /// pushes an initial snapshot immediately).
    /// </summary>
    private (int row, int col) GetWindowOrigin(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return (w.Y - 1, w.X - 1);
        return (0, 0);
    }

    /// <summary>Width (in units/cells) of the given window from the latest layout snapshot. Falls back to the full screen width.</summary>
    private int GetWindowWidth(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return w.Width > 0 ? w.Width : Math.Max(1, Console.WindowWidth);
        return Math.Max(1, Console.WindowWidth);
    }

    // ── IZMachineIO override ───────────────────────────────────────

    /// <summary>
    /// Overrides TerminalIO's simple v3-5 two-window cursor model (which only
    /// knows "window 0" and "window 1 = top N lines") with the real v6 window
    /// origin from the latest ApplyWindowLayout snapshot, anchored to a FIXED
    /// screen-top row instead of the constantly-drifting Console.WindowTop
    /// (see Bug #35/#36/#37).
    /// </summary>
    public override void SetCursor(int row, int column)
    {
        try
        {
            // Per spec: in V6, row=-1 turns the cursor off; row=-2 (column
            // usually 0) turns it back on. Neither is a position request.
            if (row == -1) { Console.CursorVisible = false; return; }
            if (row == -2) { Console.CursorVisible = true; return; }

            // Undocumented-but-real V6 convention (not in the written Standard,
            // but used by Zork Zero's status line, and Windows Frotz has had to
            // add special-case handling for this game's window opcodes before):
            // a NEGATIVE column means "this many units in from the RIGHT edge of
            // the window", for right-justifying text such as a score display.
            // Without this, the raw signed value (e.g. -9) was being treated as
            // an absolute column, producing a huge out-of-range request that
            // threw and left the cursor stuck at its previous position (see
            // Bug #39).
            if (column < 0)
            {
                var width = GetWindowWidth(_activeWindow);
                column = Math.Max(1, width + column + 1);
                if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) negative column resolved: width={width} -> column={column}");
            }

            var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
            var targetCol = Math.Max(0, colOrigin + column - 1);
            var targetRow = Math.Max(0, ScreenTopRow() + rowOrigin + row - 1);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) win={_activeWindow} row={row} col={column} origin=({rowOrigin},{colOrigin}) screenTop={ScreenTopRow()} -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()}");
            Console.SetCursorPosition(targetCol, targetRow);
            // See Bug #38: keep the shared word-wrap column tracker in sync with
            // the real cursor position so the next Print() doesn't insert a
            // spurious wrap newline based on stale state from a different window.
            _column = targetCol;
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) realAfter={IoTrace.Cursor()}");
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) EXCEPTION {ex.Message}"); }
    }

    /// <summary>
    /// A full-screen clear starts a fresh "screen frame" — re-anchor the fixed
    /// screen-top row on the next window-relative write instead of keeping the
    /// stale anchor from before the clear.
    /// </summary>
    public override void EraseWindow(int window)
    {
        if (window is -1 or -2) _screenTopRow = null;
        base.EraseWindow(window);
    }

    // ── IGraphicIO ────────────────────────────────────────────────────────

    public void ApplyWindowLayout(WindowLayout[] windows) => _layout = windows;

    public void DrawPicture(int picNum, byte[]? pngData, int x, int y)
    {
        if (IoTrace.Enabled) IoTrace.Log($"DrawPicture pic={picNum} x={x} y={y} win={_activeWindow} pngLen={pngData?.Length ?? -1}");
        if (pngData is not null)
        {
            var img = Skald.Sound.PngDecoder.Decode(pngData);
            if (img is not null)
            {
                if (IoTrace.Enabled) IoTrace.Log($"DrawPicture pic={picNum} decoded {img.Width}x{img.Height}px");
                PositionCursor(x, y);
                if (ShouldUseSixel())
                    RenderSixel(img);
                else
                    RenderHalfBlock(img);
                return;
            }
        }

        // Fallback: placeholder panel
        PositionCursor(x, y);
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
    /// Moves the console cursor to the (x, y) pixel position the game asked the
    /// picture/erase to be drawn at. We model "1 pixel unit = 1 character cell"
    /// (see GraphicMachine.WriteInterpreterHeader), so x/y map directly onto
    /// column/row. Coordinates are 1-based and window-relative, same convention
    /// as @set_cursor (TerminalIO.SetCursor) — without this, every draw_picture
    /// call just prints at whatever the current cursor position happens to be,
    /// which stacks unrelated picture tiles vertically in column 0 instead of
    /// composing them into the banner/border the game intends (see Bug #35).
    /// </summary>
    private void PositionCursor(int x, int y)
    {
        FlushWordBuffer();
        try
        {
            // Per spec: a value of 0 for x or y means "use the CURRENT cursor
            // coordinate on that axis", independently per axis — not "jump to
            // the window's absolute origin". This matters most for window 0
            // (the scrolling text window): icons drawn inline with the current
            // text flow always omit y/x (decoded as 0 by Op_DrawPicture), and
            // by the time they're drawn the window's literal top-left has long
            // since scrolled out of view (see Bug #40).
            var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
            var targetCol = x == 0 ? IoTrace.SafeCursorLeft() : Math.Max(0, colOrigin + x - 1);
            var targetRow = y == 0 ? IoTrace.SafeCursorTop()  : Math.Max(0, ScreenTopRow() + rowOrigin + y - 1);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"PositionCursor win={_activeWindow} x={x} y={y} origin=({rowOrigin},{colOrigin}) -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()}");
            Console.SetCursorPosition(targetCol, targetRow);
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"PositionCursor EXCEPTION {ex.Message}"); }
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

        // The terminal positions sixel pixel data starting at the cursor's
        // CURRENT pixel row, using its own REAL font pixel height — not our
        // "1 unit = 1 cell" convention. A single trailing newline (the
        // previous behaviour) only advances ONE terminal row regardless of
        // how many rows the image actually occupies once rendered at native
        // pixel size; any image taller than one real font cell then bled
        // into whatever text followed (see Bug #41 — the actual cause of the
        // long-running "text overwrites the Sixel graphic" symptom, found
        // after Bug #40 turned out to be real but insufficient on its own).
        // We don't know the terminal's exact font pixel height, so we reuse
        // the same assumed 16px/row used for the downscale budget above and
        // explicitly position the cursor below the image rather than relying
        // on a single bare '\n'.
        var startRow = IoTrace.SafeCursorTop();
        var rowsOccupied = Math.Max(1, (src.Height + 15) / 16);
        if (IoTrace.Enabled) IoTrace.Log($"RenderSixel {src.Width}x{src.Height}px startRow={startRow} rowsOccupied={rowsOccupied}");
        Console.Write(sixel);
        try
        {
            var (c, r) = ClampToBuffer(0, startRow + rowsOccupied);
            Console.SetCursorPosition(c, r);
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"RenderSixel reposition EXCEPTION {ex.Message}"); Console.WriteLine(); }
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
        // Position at the picture's top-left, then blank out its footprint
        // row by row (proportional to pixel height/width — 1 unit = 1 cell).
        PositionCursor(x, y);
        var lines = Math.Max(1, height);
        var cols  = Math.Max(1, width);
        var blank = new string(' ', cols);
        var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
        var startCol = x == 0 ? IoTrace.SafeCursorLeft() : Math.Max(0, colOrigin + x - 1);
        var startRow = y == 0 ? IoTrace.SafeCursorTop()  : Math.Max(0, ScreenTopRow() + rowOrigin + y - 1);
        (startCol, startRow) = ClampToBuffer(startCol, startRow);
        for (var i = 0; i < lines; i++)
        {
            try
            {
                var (c, r) = ClampToBuffer(startCol, startRow + i);
                Console.SetCursorPosition(c, r);
                Console.Write(blank);
            }
            catch { }
        }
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
}
