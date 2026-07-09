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

    // Saved cursor position for window 0 (save on leave, restore on re-enter).
    // -1 = not yet initialized (use window-0 origin as minimum on first entry).
    private int _savedWin0Col = 0;
    private int _savedWin0Row = -1;

    /// <summary>
    /// Target row/col stored by PositionCursor so that RenderSixel can use
    /// it as the Sixel startRow without reading Console.CursorTop (which
    /// reflects only Win32 state and would be stale if we skip the Win32
    /// SetCursorPosition call — see Bug #46 fix).
    /// </summary>
    private int _pictureTargetRow;
    private int _pictureTargetCol;

    /// <summary>
    /// Persistent alpha-composite buffer, keyed by the absolute screen
    /// (col,row) a layer was positioned at — used by BOTH render paths (see
    /// Bug #45 for half-block, Bug #47 for Sixel). A NEW key (different
    /// position, first layer, or size mismatch) starts a fresh, fully
    /// transparent buffer; the SAME key as the previous call means "another
    /// layer of the same composite" and gets alpha-blended on top via
    /// Skald.Sound.ImageCompositor.Over.
    ///
    /// Half-block (Bug #45): a terminal CHARACTER CELL can only ever hold ONE
    /// glyph + one fg/bg colour pair, so several separate Console.Write()
    /// calls to the same cell cannot layer — whichever is written LAST always
    /// wins the whole cell.
    ///
    /// Sixel (Bug #47): a real Sixel terminal composites transparency
    /// PIXEL-BY-PIXEL on its own side (DCS P2=1), so N separate images at the
    /// same position should layer correctly on their own — and an isolated
    /// 2-image test during Bug #43 confirmed that. But Zork Zero's window-1
    /// compass icon draws NINE separate images at the same position within
    /// ~40ms, and that reproducibly renders as a flat one-colour blob instead
    /// of the full composition — confirmed via a standalone test
    /// (ClaudeTools/SixelLayerTest) that sends the 9 real Blorb layers via
    /// SixelEncoder directly, fully independent of TerminalGraphicIO's
    /// positioning/timing code, and shows the identical wrong result.
    /// PngDecoder/SixelEncoder were independently verified correct. Rather
    /// than depend on the terminal's cross-image transparency handling for
    /// MANY rapid same-position layers, we composite in memory ourselves and
    /// send one already-fully-merged image per layer update.
    /// </summary>
    private (int col, int row)? _compositeKey;
    private Skald.Sound.PngDecoder.PngImage? _compositeBuffer;

    private int ScreenTopRow()
    {
        _screenTopRow ??= SafeWindowTop();
        return _screenTopRow.Value;
    }

    private static int SafeWindowTop() { try { return Console.WindowTop; } catch { return 0; } }

    /// <summary>
    /// Picks the right top-of-window anchor for whichever window is currently
    /// active: the FIXED pinned anchor (<see cref="ScreenTopRow"/>) for window
    /// 1 and any other split/status window, or the LIVE current viewport top
    /// for window 0.
    ///
    /// Window 0 is the normal scrolling text window — it has no fixed screen
    /// position, its "top" is wherever the live viewport currently sits, and
    /// that keeps changing as text scrolls. Window 1+ are split/status areas
    /// that occupy a static screen region for the whole session, which is
    /// exactly what the FIXED anchor from Bug #37 is for.
    ///
    /// Before this distinction existed, every non-zero-y draw_picture/erase
    /// /set_cursor call — REGARDLESS of which window it targeted — used the
    /// pinned anchor. That's correct for window 1 (e.g. its status-bar icon),
    /// but Zork Zero also draws ordinary inline room icons into window 0 with
    /// an explicit non-zero y=1 (not the y=0 "use current cursor" convention
    /// Bug #40 assumed all inline icons would use). Those window-0 pictures
    /// then targeted the STALE pinned anchor from session start instead of
    /// the live, currently-visible top of the scrolling window — landing
    /// several rows above the visible viewport, in already-scrolled-past
    /// buffer history, with no visible trace on screen (see Bug #44).
    /// </summary>
    private int EffectiveScreenTopRow() => _activeWindow == 0 ? SafeWindowTop() : ScreenTopRow();

    /// <summary>
    /// Blorb "Reso" chunk reference resolution (e.g. 320x200 for Zork Zero) —
    /// see IGraphicIO.SetPictureReference. 0 = not set (no Blorb Reso chunk),
    /// meaning picture x/y/height/width are used as-is (previous behaviour).
    /// </summary>
    private int _resoW;
    private int _resoH;

    public void SetPictureReference(int resoWidth, int resoHeight)
    {
        _resoW = resoWidth;
        _resoH = resoHeight;
        if (IoTrace.Enabled) IoTrace.Log($"SetPictureReference resoW={resoWidth} resoH={resoHeight}");
    }

    /// <summary>
    /// Cell-level scale factor from Blorb reference-resolution units to actual
    /// terminal cells (e.g. resoW=320 on a 120-column terminal -> 0.375
    /// cells per reference unit). (1,1) when no Reso chunk was present.
    /// Picture x/y/height/width are expressed in the Blorb's reference pixel
    /// space, NOT in our "1 unit = 1 character cell" text-cursor convention
    /// (the spec's font_width/height_units=1 declaration only governs how the
    /// GAME interprets screen/font-size header fields and set_cursor — it does
    /// not retroactively rescale picture resources). Treating picture
    /// coordinates as already-cell-sized made everything wildly oversized
    /// relative to a typical terminal (e.g. y=35/height=166 on a ~30-row
    /// screen) and made images render far smaller on screen than intended
    /// (see Bug #42).
    /// </summary>
    private (double x, double y) PicCellScale()
    {
        if (_resoW <= 0 || _resoH <= 0) return (1.0, 1.0);
        return ((double)Math.Max(1, Console.WindowWidth)  / _resoW,
                (double)Math.Max(1, Console.WindowHeight) / _resoH);
    }

    /// <summary>
    /// Pixel-level scale factor (assuming ~8x16px terminal cells) used to
    /// resize the actual image bitmap before encoding, so a picture occupies
    /// roughly the same PROPORTION of the screen on our terminal as it would
    /// on a real bitmap display at the Blorb's reference resolution.
    /// </summary>
    private (double x, double y) PicPixelScale()
    {
        if (_resoW <= 0 || _resoH <= 0) return (1.0, 1.0);
        return ((Math.Max(1, Console.WindowWidth)  * (double)FontPixelWidth)  / _resoW,
                (Math.Max(1, Console.WindowHeight) * (double)FontPixelHeight) / _resoH);
    }

    /// <summary>
    /// IGraphicIO.FontPixelWidth/Height (Bug #48): the real pixel size we
    /// assume for one terminal character cell. GraphicMachine reads these to
    /// report genuine pixel-equivalent screen/font-size v6 header fields
    /// instead of the old "1 unit = 1 cell" fiction, so the GAME's own
    /// window/banner layout math (Standard §8.4.2/§8.8) gets real proportions
    /// to work with — not just pictures (which already used this same 8x16
    /// assumption via PicPixelScale above since Bug #42). GetWindowOrigin/
    /// GetWindowWidth divide the resulting pixel-unit window_size/set_cursor
    /// values from WindowManager back down to character cells using these
    /// same constants, so the whole pipeline shares ONE assumption instead of
    /// two independent ones drifting apart.
    /// </summary>
    public int FontPixelWidth  => 8;
    public int FontPixelHeight => 16;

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
                    return ((w.Y - 1) / FontPixelHeight, (w.X - 1) / FontPixelWidth);
        return (0, 0);
    }

    /// <summary>Width (in character cells) of the given window from the latest layout snapshot, converted from the real pixel width WindowManager stores (see Bug #48). Falls back to the full screen width.</summary>
    private int GetWindowWidth(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return w.Width > 0 ? Math.Max(1, w.Width / FontPixelWidth) : Math.Max(1, Console.WindowWidth);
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

            // Bug #48 follow-up: @set_cursor's row/column are now real pixel-unit
            // coordinates (same "units" as window origin/size, Standard §8.8),
            // since the header reports a genuine font pixel size instead of the
            // old 1x1 fiction — GraphicMachine no longer lies to the game about
            // being 1 unit = 1 cell, so the game no longer sends cell-sized
            // numbers here either. Convert down to character cells BEFORE the
            // unchanged cell-based logic below (which still expects a 1-based
            // cell row/column, exactly like it did before Bug #48). A negative
            // column is a PIXEL delta from the right edge (Bug #39's
            // undocumented convention), so it's scaled as a delta, not
            // repositioned as a 1-based coordinate. Confirmed via SKALD_IO_TRACE:
            // the game now sends e.g. row=9 col=129, which previously (unconverted)
            // resolved to target=(119,8) — eight rows deep into window 0's text
            // instead of the status line.
            row = (row - 1) / FontPixelHeight + 1;
            column = column < 0 ? column / FontPixelWidth : (column - 1) / FontPixelWidth + 1;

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
            var targetRow = Math.Max(0, EffectiveScreenTopRow() + rowOrigin + row - 1);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) win={_activeWindow} row={row} col={column} origin=({rowOrigin},{colOrigin}) screenTop={EffectiveScreenTopRow()} -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()}");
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
    /// v6-correct cursor save/restore for window switching (Z-Machine Standard
    /// 1.1 §8.4: cursor position is preserved per window). The base-class
    /// TerminalIO.SetWindow uses Math.Max(_upperLines+1, CursorTop) which in
    /// v6 (where _upperLines is typically 0) always resolves to row 1 --
    /// causing window 0 text and prompts to start in the banner/status area
    /// instead of below it (confirmed via SKALD_IO_TRACE, Bug #49).
    /// Strategy:
    ///   Leaving window 0 (to any window): save Console cursor as win0 cursor.
    ///   Entering window 0 (from any window): restore saved win0 cursor, but
    ///   clamp to at least the window 0 Y-origin so we never land inside the
    ///   status-bar region even on the very first entry.
    ///   All other window transitions: just update _activeWindow (game code
    ///   always follows set_window(1..7) with explicit set_cursor calls).
    /// </summary>
    public override void SetWindow(int window)
    {
        if (IoTrace.Enabled) IoTrace.Log($"SetWindow {_activeWindow}->{window} real={IoTrace.Cursor()}");
        FlushWordBuffer();

        // Save window 0 cursor whenever we leave window 0
        if (_activeWindow == 0 && window != 0)
        {
            _savedWin0Col = IoTrace.SafeCursorLeft();
            _savedWin0Row = IoTrace.SafeCursorTop();
        }

        _activeWindow = window;
        _column       = 0;

        if (window == 0)
        {
            // The minimum valid row for window 0 is the first row below the
            // status/banner region (window-0 Y-origin from the current layout).
            var (win0OriginRow, _) = GetWindowOrigin(0);
            var minRow    = ScreenTopRow() + win0OriginRow;
            var targetRow = _savedWin0Row >= minRow ? _savedWin0Row : minRow;
            var targetCol = _savedWin0Row >= minRow ? _savedWin0Col : 0;
            // Use ANSI CUP (VT channel) rather than Console.SetCursorPosition
            // (Win32 channel): ConPTY does NOT propagate Win32 SetCursorPosition
            // back to the VT cursor, so text output would still start from the
            // old VT position (typically row 1) regardless of the Win32 call.
            // This is the same ConPTY race/desync documented as Bug #46.
            // 1-based row/col for ANSI CUP.
            try { Console.Write($"\x1b[{targetRow + 1};{targetCol + 1}H"); Console.Out.Flush(); } catch { }
            _column = targetCol;
        }

        if (IoTrace.Enabled) IoTrace.Log($"SetWindow done real={IoTrace.Cursor()}");
    }

    /// <summary>
    /// A full-screen clear starts a fresh "screen frame" — re-anchor the fixed
    /// screen-top row on the next window-relative write instead of keeping the
    /// stale anchor from before the clear.
    /// </summary>
    public override void EraseWindow(int window)
    {
        if (IoTrace.Enabled) IoTrace.Log($"EraseWindow {window}");
        if (window is -1 or -2) _screenTopRow = null;
        if (window is -1 or -2 or 1) { _compositeKey = null; _compositeBuffer = null; }
        base.EraseWindow(window);
    }

    // ── IGraphicIO ────────────────────────────────────────────────────────

    public void ApplyWindowLayout(WindowLayout[] windows)
    {
        _layout = windows;
        if (IoTrace.Enabled)
            foreach (var w in windows)
                IoTrace.Log($"ApplyWindowLayout win={w.Window} Y={w.Y} X={w.X} Height={w.Height} Width={w.Width} (cells: row={(w.Y - 1) / FontPixelHeight} col={(w.X - 1) / FontPixelWidth} rows={Math.Max(1, w.Height / FontPixelHeight)} cols={Math.Max(1, w.Width / FontPixelWidth)})");
    }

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
                var scaled = ApplyPictureScale(img);
                if (ShouldUseSixel())
                {
                    // See _compositeBuffer doc comment / Bug #47: don't rely on
                    // the terminal's own cross-image Sixel transparency handling
                    // for multiple rapid same-position layers — merge in memory
                    // first and send one already-complete image instead.
                    var key = (_pictureTargetCol, _pictureTargetRow);
                    RenderSixel(CompositeLayer(key, scaled));
                }
                else
                {
                    // See _compositeBuffer doc comment / Bug #45: the half-block
                    // path cannot correctly layer separate Console.Write() calls
                    // onto the same cell, so every picture drawn at the same
                    // screen position is alpha-composited into a persistent
                    // buffer FIRST, and the buffer's current merged state (not
                    // just this one layer) is what actually gets rendered.
                    var key = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
                    RenderHalfBlock(CompositeLayer(key, scaled));
                }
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
        // Bug #46 investigation: window 1's Sixel pictures (Zork Zero's compass
        // icon) were measured rendering ~18 columns to the right of the column
        // Console.SetCursorPosition was explicitly told to use, while window 0
        // and window 7 pictures land exactly where expected, and window 1's own
        // TEXT output (e.g. the right-justified "Score:" label) also lands at
        // the correct column. The leading theory: a lot of buffered TEXT output
        // precedes window 1's pictures (status-line labels, space-fills, room
        // title) that Console.Write() may not have fully flushed to the real
        // terminal yet by the time we reposition the cursor via the Win32
        // SetConsoleCursorPosition API (which acts immediately, bypassing
        // whatever is still sitting in Console.Out's own buffer) and then write
        // raw Sixel bytes directly — if the buffered text flushes out LATE,
        // interleaved after the position call but before/during the Sixel
        // write, the terminal's actual cursor ends up further right than our
        // explicit repositioning intended. Forcing a flush here, immediately
        // before changing the cursor position, ensures all prior buffered
        // output is physically sent first.
        Console.Out.Flush();
        try
        {
            // Per spec: a value of 0 for x or y means "use the CURRENT cursor
            // coordinate on that axis", independently per axis — not "jump to
            // the window's absolute origin". This matters most for window 0
            // (the scrolling text window): icons drawn inline with the current
            // text flow always omit y/x (decoded as 0 by Op_DrawPicture), and
            // by the time they're drawn the window's literal top-left has long
            // since scrolled out of view (see Bug #40).
            var (sx, sy) = PicCellScale();
            var sxv = x == 0 ? 0 : Math.Max(1, (int)Math.Round(x * sx));
            var syv = y == 0 ? 0 : Math.Max(1, (int)Math.Round(y * sy));
            var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
            var targetCol = sxv == 0 ? IoTrace.SafeCursorLeft() : Math.Max(0, colOrigin + sxv - 1);
            var targetRow = syv == 0 ? IoTrace.SafeCursorTop()  : Math.Max(0, EffectiveScreenTopRow() + rowOrigin + syv - 1);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"PositionCursor win={_activeWindow} x={x} y={y} scaled=({sxv},{syv}) origin=({rowOrigin},{colOrigin}) -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()}");
            // Bug #46 root-cause fix: mixing Win32 SetConsoleCursorPosition with
            // VT (Sixel) pipe output creates a race condition in Windows Terminal.
            // Win32 API calls and stdout pipe bytes flow through TWO SEPARATE
            // channels inside Windows Terminal's ConPTY model — the Win32 API
            // handler and the VT parser run on different threads without ordering
            // guarantees between them. If any buffered text (e.g. the score "0")
            // is flushed through the pipe JUST BEFORE the Win32 cursor move, the
            // VT cursor can still be on the old column when the Sixel DCS is
            // processed, because the Win32 move hasn't been applied to the VT
            // renderer state yet — producing a systematic offset equal to however
            // far the prior text moved the cursor. Windows 0/7 pictures don't
            // exhibit this because they have no pending text output in the buffer
            // when PositionCursor is called.
            //
            // Fix: write the ANSI CUP sequence into the SAME Console.Out buffer
            // as the subsequent Sixel bytes, flush them TOGETHER in RenderSixel,
            // and do NOT issue a Win32 SetCursorPosition at all. Both CUP and
            // Sixel then travel through the same pipe, in the correct order,
            // with no Win32 channel interference. We store the target in instance
            // fields for RenderSixel to use as startRow/Col (Console.CursorTop
            // cannot be used since we no longer make the Win32 call that would
            // update it).
            _pictureTargetRow = targetRow;
            _pictureTargetCol = targetCol;
            Console.Write($"\x1b[{targetRow + 1};{targetCol + 1}H");
            // Do NOT call Console.SetCursorPosition here — see above.
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"PositionCursor EXCEPTION {ex.Message}"); }
    }

    /// <summary>
    /// Alpha-composites <paramref name="layer"/> onto the persistent
    /// <see cref="_compositeBuffer"/> for the half-block fallback path (see
    /// the field's doc comment / Bug #45) using the same "src over dst"
    /// blending PIL's alpha_composite uses, then returns the buffer's new
    /// merged state. A different <paramref name="key"/> than last time (a
    /// different screen position, the very first layer, or a size mismatch)
    /// starts a fresh, fully-transparent buffer instead of blending onto
    /// whatever the previous, unrelated composite happened to leave behind.
    /// </summary>
    private Skald.Sound.PngDecoder.PngImage CompositeLayer(
        (int col, int row) key, Skald.Sound.PngDecoder.PngImage layer)
    {
        if (_compositeKey != key || _compositeBuffer is null ||
            _compositeBuffer.Width != layer.Width || _compositeBuffer.Height != layer.Height)
        {
            _compositeKey    = key;
            _compositeBuffer = new Skald.Sound.PngDecoder.PngImage(
                layer.Width, layer.Height, new byte[layer.Width * layer.Height * 4]);
            if (IoTrace.Enabled) IoTrace.Log($"CompositeLayer NEW buffer key=({key.col},{key.row}) {layer.Width}x{layer.Height}px");
        }

        _compositeBuffer = Skald.Sound.ImageCompositor.Over(layer, _compositeBuffer);
        if (IoTrace.Enabled) IoTrace.Log($"CompositeLayer merged key=({key.col},{key.row}) {layer.Width}x{layer.Height}px");
        return _compositeBuffer;
    }

    /// <summary>
    /// Resizes a picture from the Blorb's reference resolution to our actual
    /// terminal's assumed pixel budget (see PicPixelScale), so it occupies
    /// roughly the same proportion of the screen the game's designers
    /// intended — instead of being rendered at native Blorb-resource pixel
    /// size regardless of how that relates to the real display (see Bug #42).
    /// A no-op when the Blorb has no Reso chunk.
    /// </summary>
    private Skald.Sound.PngDecoder.PngImage ApplyPictureScale(Skald.Sound.PngDecoder.PngImage img)
    {
        var (sx, sy) = PicPixelScale();
        if (sx == 1.0 && sy == 1.0) return img;
        var newW = Math.Max(1, (int)Math.Round(img.Width  * sx));
        var newH = Math.Max(1, (int)Math.Round(img.Height * sy));
        if (newW == img.Width && newH == img.Height) return img;
        if (IoTrace.Enabled) IoTrace.Log($"ApplyPictureScale {img.Width}x{img.Height} -> {newW}x{newH} (sx={sx:F2} sy={sy:F2})");
        return Resize(img, newW, newH);
    }

    /// <summary>Nearest-neighbour resize — keeps the crisp look appropriate for pixel-art Blorb resources.</summary>
    private static Skald.Sound.PngDecoder.PngImage Resize(Skald.Sound.PngDecoder.PngImage img, int newW, int newH)
    {
        var pixels = new byte[newW * newH * 4];
        for (var y = 0; y < newH; y++)
        for (var x = 0; x < newW; x++)
        {
            var srcX = Math.Min(img.Width  - 1, x * img.Width  / newW);
            var srcY = Math.Min(img.Height - 1, y * img.Height / newH);
            var (r, g, b, a) = img.GetPixel(srcX, srcY);
            var dst = (y * newW + x) * 4;
            pixels[dst]     = r;
            pixels[dst + 1] = g;
            pixels[dst + 2] = b;
            pixels[dst + 3] = a;
        }
        return new Skald.Sound.PngDecoder.PngImage(newW, newH, pixels);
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
        var startRow = _pictureTargetRow;
        var rowsOccupied = Math.Max(1, (src.Height + 15) / 16);
        if (IoTrace.Enabled) IoTrace.Log($"RenderSixel {src.Width}x{src.Height}px startRow={startRow} rowsOccupied={rowsOccupied}");
        // CUP was already written to Console.Out buffer by PositionCursor (not
        // yet flushed). We write the Sixel bytes into the SAME buffer and flush
        // ONCE so CUP + Sixel travel through the pipe in a single write, with
        // guaranteed ordering and no Win32 interference (see Bug #46 fix).
        Console.Write(sixel);
        // Post-Sixel repositioning: also use CUP (not Win32) so this too goes
        // through the pipe in order. After the flush, the VT cursor is wherever
        // the terminal placed it after the Sixel; we need to move BELOW the
        // image so subsequent text output doesn't overwrite it.
        var (c, r) = ClampToBuffer(0, startRow + rowsOccupied);
        Console.Write($"\x1b[{r + 1};{c + 1}H");
        Console.Out.Flush();
        // Sync the Win32 cursor so that IoTrace.SafeCursorTop() and any
        // subsequent Console.SetCursorPosition calls for TEXT output (which
        // still use Win32) have an accurate starting point.
        try { Console.SetCursorPosition(c, r); } catch { }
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
    ///
    /// Transparency: pixels below <see cref="Skald.Sound.SixelEncoder.AlphaThreshold"/>
    /// are treated as transparent, same threshold as the Sixel path. A cell whose
    /// TOP AND BOTTOM source pixel are both transparent is skipped via a cursor-
    /// forward move (CSI n C) instead of printing a coloured block — this leaves
    /// whatever was already on screen there untouched. Without this, every cell
    /// got an opaque ANSI background colour (black, for fully-transparent source
    /// pixels) regardless of alpha, so layering several pictures at the same
    /// screen position — exactly what Zork Zero's composite status-window
    /// graphics do — had each later picture opaquely erase the one before it, even
    /// though PngDecoder/SixelEncoder correctly track alpha (this was the actual
    /// cause of the "layered picture is a flat monochrome blob" symptom on
    /// terminals where SixelCapability.Detect() reports no Sixel support and this
    /// half-block path is used instead). A cell with only ONE half transparent
    /// uses the matching upper/lower half-block glyph with just a foreground
    /// colour set (no background escape), so it doesn't paint over its other half.
    /// </summary>
    private static void RenderHalfBlock(Skald.Sound.PngDecoder.PngImage img)
    {
        if (IoTrace.Enabled) IoTrace.Log($"RenderHalfBlock {img.Width}x{img.Height}px");
        // Scale to at most 80 columns / 24 rows
        var maxCols = Math.Max(1, Console.WindowWidth  > 0 ? Console.WindowWidth  - 2 : 78);
        var maxRows = Math.Max(1, Console.WindowHeight > 0 ? Console.WindowHeight / 2 - 2 : 22);
        var scaleX  = Math.Max(1, (img.Width  + maxCols - 1) / maxCols);
        var scaleY  = Math.Max(1, (img.Height + maxRows * 2 - 1) / (maxRows * 2));
        var scale   = Math.Max(scaleX, scaleY);
        var cols    = (img.Width  + scale - 1) / scale;
        var rows    = (img.Height + scale * 2 - 1) / (scale * 2);
        const byte AlphaThreshold = Skald.Sound.SixelEncoder.AlphaThreshold;

        var sb = new System.Text.StringBuilder();
        for (var row = 0; row < rows; row++)
        {
            var pendingSkip = 0;
            for (var col = 0; col < cols; col++)
            {
                var topY = row * scale * 2;
                var botY = topY + scale;
                var px   = col * scale;

                var (tr, tg, tb, ta) = AveragePixels(img, px, topY, scale);
                var (br, bg, bb, ba) = AveragePixels(img, px, botY, scale);
                var topOpaque = ta >= AlphaThreshold;
                var botOpaque = ba >= AlphaThreshold;

                if (!topOpaque && !botOpaque)
                {
                    // Fully transparent cell — batch into a single cursor-forward
                    // move rather than overwriting whatever is already there.
                    pendingSkip++;
                    continue;
                }
                if (pendingSkip > 0) { sb.Append($"\x1b[{pendingSkip}C"); pendingSkip = 0; }

                if (topOpaque && botOpaque)
                {
                    // ANSI 24-bit: bg = top row, fg = bottom row + lower half-block char
                    sb.Append($"\x1b[48;2;{tr};{tg};{tb}m\x1b[38;2;{br};{bg};{bb}m\u2584");
                }
                else if (topOpaque)
                {
                    // Only the top half is opaque — upper half-block, no background
                    // escape, so the (transparent) bottom half doesn't get painted.
                    sb.Append($"\x1b[0m\x1b[38;2;{tr};{tg};{tb}m\u2580");
                }
                else
                {
                    sb.Append($"\x1b[0m\x1b[38;2;{br};{bg};{bb}m\u2584");
                }
            }
            sb.Append("\x1b[0m");
            // Any fully-transparent cells trailing at the end of the row need no
            // explicit skip — the upcoming '\n' moves past them on its own.
            sb.Append('\n');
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
        // row by row (proportional to pixel height/width, scaled from the
        // Blorb reference resolution — see PicCellScale/Bug #42).
        PositionCursor(x, y);
        var (sx, sy) = PicCellScale();
        var lines = Math.Max(1, (int)Math.Round(height * sy));
        var cols  = Math.Max(1, (int)Math.Round(width  * sx));
        var blank = new string(' ', cols);
        var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
        var sxv = x == 0 ? 0 : Math.Max(1, (int)Math.Round(x * sx));
        var syv = y == 0 ? 0 : Math.Max(1, (int)Math.Round(y * sy));
        var startCol = sxv == 0 ? IoTrace.SafeCursorLeft() : Math.Max(0, colOrigin + sxv - 1);
        var startRow = syv == 0 ? IoTrace.SafeCursorTop()  : Math.Max(0, EffectiveScreenTopRow() + rowOrigin + syv - 1);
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
