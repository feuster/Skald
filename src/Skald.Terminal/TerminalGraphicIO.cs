using Skald.Config;
using Skald.IO;
using Spectre.Console;
using System.Runtime.InteropServices;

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

    // Bug #60: while an inline picture drawn into window 0 (the scrolling body-
    // text window) still occupies rows on screen, body text should flow beside
    // it -- like every real v6 interpreter, incl. WinFrotz -- instead of only
    // ever stacking below it. -1 = no picture currently being flowed around.
    private int _sideFlowColStart = -1;
    private int _sideFlowRowStart = -1;
    private int _sideFlowRowEnd   = -1;

    // Bug #60 follow-up: highest window-0 row that has ever been written to
    // (picture OR text) since the last full-screen clear. A nonzero y for a
    // window-0 picture targets the LIVE "top of visible screen"
    // (EffectiveScreenTopRow), which stays put until the terminal has actually
    // scrolled -- side-flow's whole point is using LESS vertical space, so
    // that top row can still be "current" when a LATER picture in the same
    // window also targets it, overwriting whatever text is still sitting
    // there (unlike the old pure-stacking behaviour, where that row only ever
    // held picture pixels, never side-flowed text, by the time a later
    // picture reused it). Tracking the true high-water mark (not just the
    // currently-ACTIVE side-flow region, which clears itself once text moves
    // past it) lets DrawPicture refuse to target any row already written to.
    private int _maxWin0Row = -1;
    /// <summary>Bug #133: true once window-0 TEXT was written after the last window-0 picture. Only then may a new picture be pushed past the high-water mark (#60 side-flow protection); a picture drawn over another picture (Arthur: Merlin on the sword page) keeps its y.</summary>
    private bool _textSincePicture;
    /// <summary>Bug #133: the picture currently being drawn lands on another picture (no window-0 text since): no left-gap background paint (it would grey out the picture below).</summary>
    private bool _overlayDraw;
    // Bug #94: real top row / row count of the last Sixel, after terminal scroll at the buffer bottom.
    private int _lastPicTopRow = -1, _lastPicRows = 0;
    // Bug #94: side-flow lines still to indent (row indices go stale once the screen scrolls).
    private int _sideFlowLinesLeft = 0;

    /// <summary>See TerminalIO.GetEffectiveWidth. Narrows the wrap width to the
    /// space right of an active window-0 side-flow picture for as long as the
    /// CURRENT cursor row is still within that picture''s row span.</summary>
    protected override int GetEffectiveWidth()
    {
        if (_activeWindow != 0) return ScreenWidth;
        // Bug #60 follow-up: ZorkZero calls set_margins on window 0 to inset
        // body text from the decorative pillar graphics either side of it.
        // The right margin always reduces the available width; the left
        // margin only needs to be subtracted here when there is NO active
        // side-flow picture, because a side-flow picture''s colStart is
        // already an absolute column past the left margin (it was positioned
        // via GetWindowOrigin, which now folds the margin in) -- subtracting
        // the left margin again on top of that would narrow the line twice.
        //
        // Bug #74 (R2-4, WinFrotz-Vergleich Runde 2): the above only ever
        // capped the right edge at ScreenWidth minus set_margins'' right
        // operand -- but Zork Zero always sends right=0 (confirmed via
        // SKALD_DEBUG_TOKENISE), so rightAdjusted came out as the full
        // 120-column screen width, with nothing stopping text from running
        // into the right pillar. The game DOES separately declare window 0''s
        // own, narrower extent via window_size/move_window (confirmed via
        // trace: X=130 W=702 device px, ending at column ~103 -- comfortably
        // left of the right pillar at column ~106). GetWindowDeclaredRightEdgeCol
        // reads that boundary directly; if it''s narrower than the
        // margin-based figure, it wins.
        var rightAdjusted = Math.Max(1, ScreenWidth - GetWindowRightMarginCells(0));
        // Shogun (WinFrotz comparison): the right operand of set_margins is relative to the window's own right edge
        // (X+Width), not the screen width: RM=490 in an 822px window ends the text at px 402, left of the side picture.
        if (GetWindowTextRightEdgeCol(0) is int declaredRight)
            rightAdjusted = Math.Max(1, Math.Min(rightAdjusted, declaredRight));
        // Shogun (WinFrotz comparison): the game resets set_margins to (2,2) (newline interrupt), but WinFrotz keeps wrapping at the side
        // picture on the rows beside it; rows below the (scrolled) picture use the full width.
        var curRow = IoTrace.SafeCursorTop();
        if (_marginPicture is { } marginPic && marginPic.X > 1 && curRow >= _marginPicTop && curRow <= _marginPicBottom)
            {
            // marginPic.X is relative to window 0 (X=457 in a window starting at X=93); the text must end left of the picture's absolute edge.
            var win0X = _layout is not null && Array.Find(_layout, lw => lw.Window == 0) is { } w0 ? w0.X : 1;
            rightAdjusted = Math.Max(1, Math.Min(rightAdjusted, (win0X - 1 + marginPic.X - 1) / FontPixelWidth));
        }
        var sideFlowWidth = ComputeEffectiveWidth(rightAdjusted, _sideFlowColStart, _sideFlowRowStart, _sideFlowRowEnd, IoTrace.SafeCursorTop());
        // Bug #75: subtract the window''s absolute origin column (GetWindowOrigin,
        // which already folds the left margin in), not the bare left-margin cell
        // count -- see AfterLineBreak''s Bug #75 comment for the full trace-backed
        // finding. Must stay consistent with the column AfterLineBreak actually
        // repositions to, or text would be allowed to run past the right pillar
        // by exactly the window''s raw origin offset (16 cells, confirmed).
        // Bug #93: row-span check goes stale once the screen scrolls (cursor row clamps),
        // so the first line beside a side-flow picture ran to the full window width and
        // under the right pillar. Derive the real start column of the current line.
        var curDiff = IoTrace.SafeCursorLeft() - _column;
        // Shogun: first line after set_cursor tracks _column as an ABSOLUTE column (cursor-_column == 0); do not subtract the origin again.
        var baseCol = curDiff <= 0 ? 0 : Math.Max(GetWindowOrigin(0).col, curDiff);   // Journey: Titeltext per set_cursor in eingerücktem Fenster 0 (Window 1 Origin 0) -> _column ebenfalls absolut
        var byBase = Math.Max(1, rightAdjusted - baseCol);
        return byBase;
    }

    /// <summary>Right edge of the window's TEXT area in cells: (X-1 + Width - RightMargin) / FontPixelWidth. Equals GetWindowDeclaredRightEdgeCol while the right margin is the default 2px.</summary>
    private int? GetWindowTextRightEdgeCol(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window && w.Width > 0)
                    return Math.Max(1, (w.X - 1 + w.Width - w.RightMargin) / FontPixelWidth);
        return null;
    }

    /// <summary>
    /// Window 0''s own declared right edge in cells (its move_window X plus
    /// window_size W, both device-pixel-equivalent per Bug #64''s "one unit
    /// system" finding -- never Reso-scaled), or null if window 0 has no
    /// layout yet. See Bug #74 / GetEffectiveWidth for why this matters
    /// separately from set_margins'' right operand.
    /// </summary>
    private int? GetWindowDeclaredRightEdgeCol(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window && w.Width > 0)
                    return (w.X - 1 + w.Width) / FontPixelWidth;   // sum first, like GetWindowTextRightEdgeCol: flooring both parts lost a column (Arthur: 121 instead of 122, the repainted strip ate the last letter)
        return null;
    }

    /// <summary>See TerminalIO.AfterLineBreak. Re-indents the just-started row to
    /// the right of the active side-flow picture if still within its row span;
    /// clears the side-flow state once the cursor has moved past it.</summary>
    public Action<int>? NewlineObserver { get; set; }

    protected override void AfterLineBreak()
    {
        NewlineObserver?.Invoke(_activeWindow);
        if (_activeWindow != 0) return;
        if (TryManualScrollWindow0()) return;
        // Bug #99: cursor did not advance => terminal scrolled 1 line, shifting used rows up
        var scrolled = _rowBeforeBreak >= 0 && IoTrace.SafeCursorTop() == _rowBeforeBreak;
        if (scrolled && _maxWin0Row >= 0) _maxWin0Row--;
        if (scrolled && _marginPicture is not null && --_marginPicBottom < GetWindowOrigin(0).row) _marginPicture = null;   // scrolled out completely
        if (scrolled) _marginPicTop--;
        // Bug #98: after a line break the cursor row is still EMPTY; last used row is one above.
        _textSincePicture = true; _maxWin0Row = Math.Max(_maxWin0Row, IoTrace.SafeCursorTop() - (_prevLineCol > 0 ? 1 : 0)); if (IoTrace.Enabled) IoTrace.Log($"AfterLineBreak maxRow={_maxWin0Row} cur={IoTrace.SafeCursorTop()} prevCol={_prevLineCol}");
        var row = IoTrace.SafeCursorTop();
        if (_sideFlowColStart >= 0)
        {
            if (--_sideFlowLinesLeft <= 0)
            {
                _sideFlowColStart = -1;
                // Bug #104: endet das Bild auf der Leerzeile (Absatztrenner), setzt WinFrotz (Schrifthoehe 23 statt 20) den Folgetext erst eine Zeile unter den Bildrand -> eine Zeile Abstand
                if (_prevLineCol == 0)
                {
                    PaintWindow0Rows(row, row, GetWindowRawOriginCol(0));
                    _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.Write('\n'); _column = 0;
                    AfterLineBreak();
                    return;
                }
            }
            else
            {
                try { Console.SetCursorPosition(_sideFlowColStart, row); } catch { }
                PaintWindow0Rows(row, row, _sideFlowColStart);
                return;
            }
        }
        // Bug #60 follow-up: no (or no longer any) active side-flow picture --
        // still apply window 0''s persistent left margin (set_margins), so a
        // fresh line lands past the pillar graphic instead of at column 0.
        //
        // Bug #75 (WinFrotz-Vergleich Runde 2, Zeilenumbruch verschluckt die
        // ersten 2-3 Zeichen): this used to reposition to GetWindowLeftMarginCells
        // (0) ALONE -- the set_margins indent relative to the window''s own left
        // edge -- instead of the window''s absolute screen column. Confirmed via
        // temporary AfterLineBreak-DIAG trace instrumentation: for the "Dimwit is
        // seated..." paragraph (window 0 origin col=16, left margin=9 cells),
        // AfterLineBreak set the real cursor to column 9 (realAfter=(9,23))
        // instead of the correct absolute column 25 (=16+9) -- a deficit of
        // EXACTLY the window''s own raw origin column, landing 16 columns inside
        // the left pillar graphic''s column range. "the " then got written
        // starting there: "t"/"h" fell on pillar-occupied cells (invisible),
        // "e" landed right at the pillar''s visible edge, and " crowded hall."
        // continued normally from the correctly-following columns -- exactly
        // the "first 2-3 characters missing" symptom, reproduced and confirmed
        // against a fresh WinFrotz reference screenshot. The SAME deficit was
        // present for every non-side-flow wrapped line (also confirmed for the
        // pic=2 paragraph, margin=17/origin=33 -> lands at 17), but only
        // visibly clips text where the wrong column still falls inside the
        // pillar''s opaque region -- elsewhere it just silently under-indents.
        // GetWindowOrigin already folds the margin into the window''s own
        // absolute origin column (see its own doc comment and the side-flow
        // branch above, which already relies on that): using it here instead
        // of the bare margin fixes both the visible clipping and the invisible
        // under-indent in one change. GetEffectiveWidth''s matching fallback
        // (subtracting the bare margin from the right edge) had the same gap
        // and is fixed alongside this for consistency -- otherwise the wider,
        // margin-only WIDTH would let text overrun into the right pillar again
        // once the start column moved 16 cells to the right.
        var origin = GetWindowOrigin(0);
        if (origin.col > 0)
        {
            try { Console.SetCursorPosition(origin.col, row); } catch { }
        }
        PaintWindow0Rows(row, row, GetWindowRawOriginCol(0));
    }

    /// <summary>
    /// Bug #76 (WinFrotz-Vergleich Runde 2, fleckiger Hintergrund) + Bug #77
    /// (dieselbe Ursache, zweite Fundstelle: Alexander bestaetigte per Pixel-
    /// Vergleich, dass "Hintergrundfarbe und Texthintergrund zwei
    /// unterschiedliche Grautoene sind" NACH dem #76-Fix -- eine systematische
    /// Kartierung (gray value 182 vs 204 ueber den gesamten Screenshot, nicht
    /// nur Stichproben) zeigte: der Fix wirkte NUR fuer Zeilen, die durch
    /// AfterLineBreak liefen (Wortumbruch). Der Bereich UNTER einem Bild
    /// (z.B. zwischen dem Ende des pic=2-Icons und der naechsten Zeile
    /// "Banquet Hall", die per EXPLIZITEM @set_cursor erreicht wird, nicht per
    /// Umbruch) blieb rot/falsch, weil SetCursor/SetWindow denselben Scroll-
    /// Fuellfarben-Effekt ausloesen koennen, aber NIE PaintRestOfRow aufriefen.
    /// Cells a scroll newly exposes at the bottom of window 0''s DECSTBM scroll
    /// region (Bug #73) come back from Windows Terminal painted with ITS OWN
    /// default background, not our active True-Colour SGR background -- only
    /// cells an actual character later gets written to pick up the correct
    /// colour, which is why the mismatch traces out exactly the shape of
    /// printed text (confirmed by pixel-sampling a screenshot: text cells
    /// measured (182,182,182) = the configured #B6B6B6 v6 default bg, untouched
    /// cells measured (204,204,204)).
    ///
    /// Paints EVERY row from <paramref name="fromRow"/> to <paramref name="toRow"/>
    /// (inclusive, screen-absolute rows) from <paramref name="startCol"/> to
    /// window 0''s own declared right edge (never the screen''s right edge --
    /// an earlier version of this fix ran a bare \x1b[K unconditionally,
    /// confirmed via screenshot to paint over inline pictures and bleed into
    /// the right pillar, see the old single-row PaintRestOfRow this replaces)
    /// with plain spaces under the correct background SGR, then restores
    /// whatever cursor position the CALLER had already set (all three call
    /// sites -- AfterLineBreak, SetCursor, SetWindow -- position the cursor
    /// themselves first; this only fills in the background behind/around
    /// that, it never decides where the next character actually gets typed).
    /// A no-op if fromRow &gt; toRow (nothing to catch up on) or window 0 has
    /// no layout yet.
    /// </summary>
    private void PaintWindow0Rows(int fromRow, int toRow, int startCol, int? endCol = null)
    {
        if (fromRow > toRow) return;
        var rightEdge = endCol ?? GetWindowDeclaredRightEdgeCol(0);
        if (rightEdge is not int edge) return;
        var count = edge - startCol;
        if (count <= 0) return;
        try
        {
            var (curCol, curRow) = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
            var (_, bgHex) = GetEffectiveThemeColors();
            var hex = bgHex.TrimStart('#');
            var br = Convert.ToInt32(hex[..2], 16);
            var bg2 = Convert.ToInt32(hex[2..4], 16);
            var bb = Convert.ToInt32(hex[4..6], 16);
            var spaces = new string(' ', count);
            var sb = new System.Text.StringBuilder();
            sb.Append($"\x1b[48;2;{br};{bg2};{bb}m");
            for (var row = fromRow; row <= toRow; row++)
            {
                // default end (window edge): never paint over the margin picture beside the text
                var n = endCol is null ? RepaintEndCol(row, edge) - startCol : count;
                if (n <= 0) continue;
                sb.Append($"\x1b[{row + 1};{startCol + 1}H");
                sb.Append(n == count ? spaces : spaces[..n]);
            }
            sb.Append($"\x1b[{curRow + 1};{curCol + 1}H");
            Console.Write(sb.ToString());
        }
        catch { }
    }

    /// <summary>
    /// Pure, console-free core of GetEffectiveWidth (Bug #60) -- split out so it
    /// can be unit tested directly without a real console. Returns the full
    /// screen width whenever there is no active side-flow picture (colStart &lt; 0)
    /// or the given row falls outside its [rowStart, rowEnd] span.
    /// </summary>
    internal static int ComputeEffectiveWidth(int screenWidth, int colStart, int rowStart, int rowEnd, int currentRow)
    {
        if (colStart >= 0 && currentRow >= rowStart && currentRow <= rowEnd)
            return Math.Max(1, screenWidth - colStart);
        return screenWidth;
    }

    /// <summary>Pure core of AfterLineBreak''s "still inside the picture'' row span,
    /// re-indent" check.</summary>
    internal static bool ShouldReindentForSideFlow(int rowStart, int currentRow) => currentRow >= rowStart;

    /// <summary>Pure core of AfterLineBreak''s "moved past the picture, clear
    /// side-flow state" check.</summary>
    internal static bool ShouldClearSideFlow(int rowEnd, int currentRow) => currentRow > rowEnd;

    /// <summary>
    /// Pure core of the Bug #60 high-water-mark guard: a window-0 picture must
    /// never target a row at or before the highest row already written to
    /// (maxUsedRow), since a nonzero y otherwise targets the LIVE "top of
    /// visible screen", which can still be showing an earlier picture''s
    /// side-flow text if not enough scrolling has happened yet.
    /// </summary>
    internal static int ClampTargetRowPastHighWaterMark(int targetRow, int maxUsedRow) =>
        targetRow <= maxUsedRow ? maxUsedRow + 1 : targetRow;

    /// <summary>
    /// One v6 window's own accumulated picture content at ONE screen
    /// position, keyed by window number (Bug #52 — see CLAUDE.md 0.3 for the
    /// full background). Replaces the earlier single, GLOBALLY-shared
    /// _compositeKey/_compositeBuffer (Bug #45/#47), which kept only ONE
    /// buffer total regardless of which window a picture belonged to: a
    /// picture from window 0 arriving right after window 1's compass layers
    /// has a different size, so it correctly started a FRESH buffer
    /// internally — but that also meant window 0's picture and window 1's
    /// compass were never combined into one image, and each was sent to the
    /// terminal as its own independent Sixel/half-block output at the SAME
    /// screen position, so whichever was drawn LAST simply overwrote the
    /// other on screen.
    ///
    /// Per-window buffers fix the DATA side of that: window 0 and window 1
    /// each keep their own accumulated picture, never interfering with each
    /// other's reset/merge logic. The RENDER side — combining overlapping
    /// windows' buffers into one actually-sent image — is handled separately
    /// by Skald.Sound.ImageCompositor.ComposeOverlapping, called from
    /// DrawPicture after updating the relevant window's buffer here.
    ///
    /// Bug #78 (WinFrotz-Vergleich Runde 3, Kompassfarben R2-2): a window can
    /// now hold SEVERAL of these concurrently (see _windowBuffers below) —
    /// one window number is not always one screen position. Zork Zero's
    /// window 7 draws three permanently-coexisting, non-overlapping pictures
    /// (the banner plus both pillars); the pre-#78 "one buffer per window"
    /// model could only ever remember the LAST of those three, so by the
    /// time window 1's compass drew and asked ComposeAndRender whether
    /// anything in window 7 overlapped it, the banner — whose own baked-in
    /// compass artwork the compass's 8 accent overlays are meant to sit on
    /// top of, confirmed via the CLAUDE.md 0.4 ground-truth composite — had
    /// already been silently evicted by the later-drawn pillars. See
    /// UpdateWindowBuffer's own doc comment for how window 0 deliberately
    /// keeps the OLD single-buffer-per-window behaviour instead (unbounded
    /// growth risk — same reasoning as _window7History below not covering
    /// window 0 either).
    ///
    /// Each buffer also retains its NativeLayers (the decoded PNGs BEFORE
    /// PicPixelScale) and the raw (x,y) / window it was drawn with, so a
    /// future live-resize-repaint feature could rebuild every window's
    /// picture from scratch at a new console size without needing to
    /// un-scale an already-scaled buffer (not implemented yet — no resize
    /// event hook exists currently — but this is what makes adding one
    /// straightforward later; see CLAUDE.md 0.3).
    /// </summary>
    private sealed class WindowPictureBuffer
    {
        public int Col, Row;
        public Skald.Sound.PngDecoder.PngImage Merged = null!;
        public readonly List<Skald.Sound.PngDecoder.PngImage> NativeLayers = new();
        public long Seq;
    }

    /// <summary>
    /// Bug #78: one window number can now map to SEVERAL concurrently-held
    /// <see cref="WindowPictureBuffer"/> regions (previously a single value,
    /// not a list — see the type's own doc comment). Window 0 is special-
    /// cased in <see cref="UpdateWindowBuffer"/> to always collapse back down
    /// to exactly one entry, matching its original behaviour exactly.
    /// </summary>
    private readonly Dictionary<int, List<WindowPictureBuffer>> _windowBuffers = new();
    private readonly List<(int PicNum, byte[] PngData, int X, int Y)> _window7History = new();
    // Bug #82: remembers window 1's status-line text (position + exact
    // style/colours) so it can be redrawn after a later picture composite
    // (the compass icon, merged with window 7's banner via ComposeAndRender)
    // paints opaque pixels over the same screen cells. Keyed loosely by
    // (row, col-range): a new chunk on the same row that overlaps an
    // existing entry's columns supersedes it, so the list reflects only
    // what should currently be visible rather than growing unbounded across
    // turns.
    private readonly List<(int Row, int Col, string Text, TextStyle Style, ZColor Fg, ZColor Bg)> _window1TextHistory = new();
    private bool _isReplayingWindow7;
    private bool _paletteDirty;
    // Shogun: top-anchored window-0 picture in the right text margin (x>0, y=0). BeforeBlockingRead repaints the
    // margin strip with the game bg, so the picture is replayed after that (like the window-7 frame pieces).
    private (int PicNum, byte[] Png, int X, int Y)? _marginPicture;
    // Screen rows the margin picture covers now; like WinFrotz it scrolls up with the text (shifted in AfterLineBreak) and is forgotten once gone.
    private int _marginPicTop = -1, _marginPicBottom = -1, _marginPicCol = -1, _marginPicEnd = -1;
    /// <summary>Right end (exclusive) for bg repaints on <paramref name="row"/>: stops at the margin picture so it is not overwritten.</summary>
    private int RepaintEndCol(int row, int end) => _marginPicture is not null && row >= _marginPicTop && row <= _marginPicBottom ? Math.Min(end, _marginPicCol) : end;
    // Window-7 frame pieces are composed+sent ONCE when the game leaves window 7 or blocks for input
    // (WinFrotz shows only the final frame; drawing each piece at once flashed the old pillars before the stone pattern).
    private WindowPictureBuffer? _pendingWin7Wb;
    private int _pendingWin;
    // Bug #116: once text was written to window 0 after an icon, that icon belongs to the scrolling text and must not be
    // merged with / redrawn by later icons or window-7 frame composes (stale icons reappeared at their old screen row).
    private bool _win0Sealed;

    private void FlushPendingWin7()
    {
        if (_pendingWin7Wb is null) return;
        var wb = _pendingWin7Wb;
        _pendingWin7Wb = null;
        var savedWindow = _activeWindow;
        var savedColumn = _column;
        var (rc, rr) = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
        try
        {
            _activeWindow = _pendingWin;
            var (composed, col, row) = ComposeAndRender(_pendingWin, wb);
            if (IoTrace.Enabled) IoTrace.Log("FlushPendingWin7");
            if (ShouldUseSixel()) RenderSixel(composed, col, row);
            else RenderHalfBlock(composed, col, row);
            RedrawWindow1Text();
        }
        finally
        {
            _activeWindow = savedWindow;
            _column = savedColumn;
            try { Console.SetCursorPosition(rc, rr); } catch { }
        }
    }
    // Shogun: disjoint window-7 pieces (left/right pillar) must each be rendered; only overlapping pieces are composed together.
    private bool PicBuffersOverlap(WindowPictureBuffer a, WindowPictureBuffer b)
    {
        if (ReferenceEquals(a, b)) return true;
        int ax = a.Col * FontPixelWidth, ay = a.Row * FontPixelHeight, bx = b.Col * FontPixelWidth, by = b.Row * FontPixelHeight;
        return ax < bx + b.Merged.Width && bx < ax + a.Merged.Width && ay < by + b.Merged.Height && by < ay + a.Merged.Height;
    }
    private long _drawSeq;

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

    // ── Terminal auto-enlarge (Shogun/WinFrotz comparison) ─────────────────
    // v6 layouts scale with e = min(cols*cellW/resoW, rows*cellH/resoH). A 120x30 terminal gives e=3, i.e. only ~33
    // monospace columns beside a window-0 picture -> text overflows and scrolls. Before the game reads the screen size
    // (WriteInterpreterHeader), grow the terminal window so that e >= TargetPictureScale, capped to the monitor work area.
    private const double TargetPictureScale = 4.0;
    private bool _sizeEnsured;

    private void EnsureTerminalSizeForPictures()
    {
        if (_sizeEnsured) return;
        _sizeEnsured = true;
        try
        {
            if (Console.IsOutputRedirected || Environment.GetEnvironmentVariable("SKALD_NO_RESIZE") == "1") return;
            var (cw, ch) = GetRealFontPixelSize();
            if (cw <= 0 || ch <= 0 || _resoW <= 0 || _resoH <= 0) return;
            var needCols = (int)Math.Ceiling(_resoW * TargetPictureScale / cw);
            var needRows = (int)Math.Ceiling(_resoH * TargetPictureScale / ch);
            int curCols = Console.WindowWidth, curRows = Console.WindowHeight;
            var dCols = Math.Max(0, needCols - curCols);
            var dRows = Math.Max(0, needRows - curRows);
            if (dCols == 0 && dRows == 0) return;

            var con = GetConsoleWindow();
            if (con == IntPtr.Zero) return;
            var hwnd = GetAncestor(con, 3 /* GA_ROOTOWNER */);
            if (hwnd == IntPtr.Zero) hwnd = con;
            if (IsZoomed(hwnd) || !GetWindowRect(hwnd, out var r)) return;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return;

            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            var newW = Math.Min(w + (int)Math.Round(dCols * cw), mi.rcWork.Right - mi.rcWork.Left);
            var newH = Math.Min(h + (int)Math.Round(dRows * ch), mi.rcWork.Bottom - mi.rcWork.Top);
            var newX = Math.Max(mi.rcWork.Left, Math.Min(r.Left, mi.rcWork.Right - newW));
            var newY = Math.Max(mi.rcWork.Top,  Math.Min(r.Top,  mi.rcWork.Bottom - newH));
            if (IoTrace.Enabled) IoTrace.Log($"EnsureTerminalSize cur={curCols}x{curRows} need={needCols}x{needRows} cell={cw}x{ch} window {w}x{h} -> {newW}x{newH}");
            SetWindowPos(hwnd, IntPtr.Zero, newX, newY, newW, newH, 0x0004 | 0x0010 /* NOZORDER|NOACTIVATE */);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            int lastC = curCols, lastR = curRows, stable = 0;
            while (sw.ElapsedMilliseconds < 2000 && stable < 4)
            {
                Thread.Sleep(50);
                int c2 = Console.WindowWidth, r2 = Console.WindowHeight;
                if (c2 != curCols || r2 != curRows) stable = (c2 == lastC && r2 == lastR) ? stable + 1 : 0;
                lastC = c2; lastR = r2;
            }
            if (IoTrace.Enabled) IoTrace.Log($"EnsureTerminalSize result={Console.WindowWidth}x{Console.WindowHeight}");
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"EnsureTerminalSize failed: {ex.GetType().Name}"); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct WRECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public WRECT rcMonitor; public WRECT rcWork; public uint dwFlags; }
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WRECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    /// <summary>
    /// Blorb "Reso" chunk reference resolution (e.g. 320x200 for Zork Zero) —
    /// see IGraphicIO.SetPictureReference. 0 = not set (no Blorb Reso chunk),
    /// meaning picture x/y/height/width are used as-is (previous behaviour).
    /// </summary>
    private int _resoW;
    private int _resoH;

    public (int y, int x)? GetCursorPixels()
    {
        try
        {
            var (oRow, oCol) = GetWindowOrigin(_activeWindow);
            var y = (Console.CursorTop  - EffectiveScreenTopRow() - oRow) * FontPixelHeight + 1;
            var x = (Console.CursorLeft - oCol) * FontPixelWidth + 1;
            if (IoTrace.Enabled) IoTrace.Log($"GetCursorPixels win={_activeWindow} real=({Console.CursorLeft},{Console.CursorTop}) -> y={y} x={x}");
            return (Math.Max(1, y), Math.Max(1, x));
        }
        catch { return null; }
    }

    public void SetPictureReference(int resoWidth, int resoHeight)
    {
        _resoW = resoWidth;
        _resoH = resoHeight;
        GetRealFontPixelSize();
        EnsureTerminalSizeForPictures();
        if (IoTrace.Enabled) IoTrace.Log($"SetPictureReference resoW={resoWidth} resoH={resoHeight}");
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
        // WinFrotz CalcScalingERF: ONE uniform factor = min(erfx, erfy), aspect preserved.
        var e = Math.Min((Math.Max(1, Console.WindowWidth)  * (double)FontPixelWidth)  / _resoW,
                         (Math.Max(1, Console.WindowHeight) * (double)FontPixelHeight) / _resoH);
        return (e, e);
    }

    /// <summary>Bug #63: see IGraphicIO.ScalePictureSize -- picture_data must report the
    /// SAME device-pixel-scaled size that DrawPicture actually renders at, not the raw
    /// native Blorb/Reso pixel size, or a game computing its own layout from the reported
    /// size (e.g. to centre something) works from numbers in the wrong unit system.</summary>
    public (int width, int height) ScalePictureSize(int nativeWidth, int nativeHeight)
    {
        var (sx, sy) = PicPixelScale();
        return (Math.Max(1, (int)Math.Round(nativeWidth * sx)), Math.Max(1, (int)Math.Round(nativeHeight * sy)));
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
    /// <summary>WinFrotz-Fenster hat exakt Reso-Seitenverhaeltnis (erf = min(erfx,erfy)): Spielbreite auf resoW*erf begrenzen.</summary>
    public override int ScreenWidth
    {
        get
        {
            var full = base.ScreenWidth;
            if (_resoW <= 0 || _resoH <= 0) return full;
            var e = PicPixelScale().x;
            return Math.Max(1, Math.Min(full, (int)Math.Round(_resoW * e / FontPixelWidth)));
        }
    }

    public int FontPixelWidth  => Math.Max(1, (int)Math.Round(GetRealFontPixelSize().col));
    // Bug #61: ZorkZero's own status-line layout routine positions its two
    // header text lines exactly 8 raw units apart (SKALD_IO_TRACE confirmed
    // set_cursor row=1 then row=9 for window 1's two lines), matching the
    // classic MCGA-style 320x200 v6 presentation this game was authored for
    // (200 / 25 text rows = 8px -- see the Standard's own remark that some
    // V6 interpreters need only handle "DOS-intended Version 6 story files
    // and only MCGA pictures"). We previously declared 16 here (a generic
    // PC text-mode 8x16 font assumption), which happened to match
    // FontPixelWidth's 8 for columns but NOT this game's actual vertical
    // unit -- collapsing both header lines onto the SAME converted screen
    // row ((1-1)/16+1 == (9-1)/16+1 == 1), so "Moves:"/"Score:" got
    // overwritten by the room/kingdom name printed right after them. With
    // 8, the two raw rows resolve to DIFFERENT cells (1 and 2), matching
    // WinFrotz's two-line header.
    public int FontPixelHeight => Math.Max(1, (int)Math.Round(GetRealFontPixelSize().row));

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
        : base(config)
    {
        // Bug #96: cells exposed by a scroll come back in the terminal's own default
        // background (204 grey). Set the terminal default bg (OSC 11) to the game bg so
        // they match (WinFrotz: uniform 181); restored on exit (OSC 111).
        if (!Console.IsOutputRedirected)
        {
            var hex = GetEffectiveThemeColors().bg.TrimStart('#');
            if (hex.Length == 6)
            {
                Console.Write($"\x1b]11;rgb:{hex[..2]}/{hex[2..4]}/{hex[4..]}\x1b\\");
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Console.Write("\x1b]111\x1b\\");
            }
        }
    }

    /// <summary>
    /// Bug #67: WinFrotz (and every other real v6 interpreter) renders Zork
    /// Zero's window 0 against a LIGHT background (~182,182,182 grey, per
    /// pixel-sampling the reference screenshot), not the normal Skald
    /// "default" theme's near-black #1A1A1A -- confirmed as a pure Skald
    /// theme choice, not something the game specifies: header bytes 0x2C/0x2D
    /// (default background/foreground) are, per Standard 11.1.3.2, WRITTEN BY
    /// the interpreter to tell the game its colours, not read from the story
    /// file, so there is no "the game wants dark" to defer to either way.
    /// Only substituted when the person hasn''t chosen a different theme
    /// explicitly (config.Theme == "default") -- an explicit theme choice
    /// (e.g. "amber", "solarized") still applies as-is, to v6 sessions too.
    /// #1A1A1A as the new foreground reuses the OLD default theme''s own
    /// background hex, which happens to be a comfortably dark, readable
    /// colour against the new light background.
    /// </summary>
    /// <summary>Bug #102: ZorkZero setzt fuer Fenster 0 Hintergrund Index 9 (WinFrotz: Fensterhintergrund, hier Grau #B5B5B5) - nicht echtes Weiss.</summary>
    protected override bool IsDefaultBackground(ZColor bg) => bg.Hex is null && bg.Index == 9;

    // Game colours first: the base colours the game itself sets for window 0 (set_colour, first explicit call) win;
    // the Skald theme (or the WinFrotz-like defaults below) is only the fallback for whatever the game leaves unspecified.
    private ZColor? _gameFg;
    private ZColor? _gameBg;
    private bool _gameColorsKnown;

    private (string fg, string bg) FallbackThemeColors() =>
        (_config.Theme != "default" && !(BlackWhiteTheme && _config.Theme == "dark")) ? base.GetEffectiveThemeColors() : (BlackWhiteTheme ? ("#FFFFFF", "#000000") : ("#1A1A1A", "#B5B5B5"));

    protected override (string fg, string bg) GetEffectiveThemeColors()
    {
        var (fg, bg) = FallbackThemeColors();
        if (_gameFg is { } gf) fg = gf.ToCss();
        if (_gameBg is { } gb) bg = gb.Hex is null && gb.Index == 9 ? "#B5B5B5" : gb.ToCss();   // index 9 = window background (WinFrotz grey), not pure white
        return (fg, bg);
    }

    public override void SetColor(ZColor foreground, ZColor background)
    {
        base.SetColor(foreground, background);
        if (_gameColorsKnown || _activeWindow != 0 || !_config.AllowGameColors) return;
        var fgSet = foreground.Index > 1 || foreground.Hex is not null;
        var bgSet = background.Index > 1 || background.Hex is not null;
        if (!fgSet && !bgSet) return;
        _gameColorsKnown = true;
        _gameFg = fgSet ? foreground : null;
        _gameBg = bgSet ? background : null;
        _outsideFilledHex = null;
        var (fg, bg) = GetEffectiveThemeColors();
        if (fg.StartsWith('#') && bg.StartsWith('#') && fg.Length >= 7 && bg.Length >= 7) TerminalApp.SetTerminalDefaultColors(fg, bg);
    }

    /// <summary>
    /// Bug #73 (WinFrotz-Vergleich Runde 2, Punkt 5): DECSTBM (see
    /// ApplyWindowLayout) keeps window 7's TOP rows -- the ones entirely
    /// above window 0 -- structurally immune to scrolling. But Zork Zero's
    /// pillar images are tall enough to extend DOWN INTO window 0's own
    /// scrollable rows (same rows, different columns) -- and VT100 scroll
    /// regions are always full-row, so there is no way to protect "just the
    /// side columns" of a row that's otherwise scrollable. Every scroll
    /// event nudges whatever pixels happen to sit in those rows up by one,
    /// including the pillars, even though window 0's actual TEXT lives in
    /// different columns of those same rows. Cheapest reliable fix: redraw
    /// window 7's already-composed content (_windowBuffers already has it --
    /// no need to re-decode or re-fetch anything) right before the person
    /// looks at the prompt and starts typing, i.e. after all of this turn's
    /// scrolling has already happened. Guarded to skip entirely if window 7
    /// was never drawn (e.g. non-v6 Blorb-less sessions).
    ///
    /// Bug #79 (reported by Alexander with an annotated screenshot: stray
    /// text fragments outside window 0's margin, and visible seams in the
    /// pillar graphics, both appearing only after several turns of real
    /// player input): this saved and restored the TRACKED _activeWindow and
    /// _column fields, but never the ACTUAL physical console cursor position
    /// -- confirmed via a fresh SKALD_IO_TRACE showing exactly that split
    /// after a replay: "PrintLine win=0 col=26 real=(0,29)" -- the tracked
    /// column correctly says 26 (where the "&gt; " prompt left it), but the
    /// REAL cursor sits at column 0, wherever the pillar replay's own
    /// RenderSixel calls last left it. Whatever gets written next -- the
    /// room title, or, worse, the terminal's OWN raw keystroke echo of the
    /// player's typed command, which goes straight to the real cursor and
    /// never passes through Skald's Print()/IZMachineIO tracking at all --
    /// lands at that wrong physical position instead of column 26, which
    /// both explains stray text appearing far outside window 0's margin AND
    /// (if that stray write's row happens to fall inside the pillar's own
    /// screen rows) visibly overwrites/gaps the pillar's sixel pixels
    /// sitting there. Bug #78 made this far more likely to actually land
    /// inside the pillars specifically: ComposeAndRender now correctly
    /// merges each pillar redraw with the banner (they genuinely overlap by
    /// one row, see CLAUDE.md 0.3), so the union sent to RenderSixel grew
    /// from just that one pillar's own ~108x199px to the full 960x240px
    /// banner+pillar span (confirmed via trace) -- a much bigger sixel
    /// transmission occupying many more screen rows on EVERY turn, and thus
    /// a much bigger target for the next write to accidentally land inside.
    /// The unrestored-cursor bug itself already existed before Bug #78 (this
    /// method's cursor handling is untouched by that fix) and would have
    /// left the real cursor in some equally wrong spot regardless -- Bug #78
    /// just made a wrong landing spot far more likely to be visually
    /// noticeable. Verified NOT a repeated-compositing/accumulation problem
    /// first (a real concern given Bug #78's now-persistent per-window
    /// regions): pic=497/498 decode with purely binary alpha (0 or 255, no
    /// partial values), and simulating 5 repeated Over() passes onto the
    /// same accumulated buffer (matching 5 BeforeBlockingRead replays)
    /// produced BYTE-IDENTICAL output to a single pass, 0 of 5976 pixels
    /// differing -- ruled out before touching any compositing code.
    /// </summary>
    protected override void BeforeBlockingRead()
    {
        BeforeBlockingReadCore();
        RedrawStatusBar1();
        RenderFrameOverlay();
    }

    // J1: Journey-Rahmen als transparentes 1-px-Sixel-Overlay (siehe FrameOverlay). Standard an (nur Journey, ManualWindow0Scroll); Opt-out SKALD_FRAME_BG=0.
    private static readonly bool FrameBgEnv = Environment.GetEnvironmentVariable("SKALD_FRAME_BG") != "0";   // SKALD_FRAME_BG=0 schaltet das Overlay ab (zusaetzlich zu config.json graphics.frameOverlay, Default true)
    private readonly FrameOverlay _frame = new();
    protected override bool BoldIsBright => ManualWindow0Scroll;
    protected override bool FrameCaptureEnabled => FrameBgEnv && _config.Graphics.FrameOverlay && ManualWindow0Scroll && !Console.IsOutputRedirected;
    protected override void CaptureFrameGlyph(int row, int col, char c) => _frame.Set(row - Console.WindowTop, col, c);
    protected override void ForgetFrameCell(int row, int col, char written) => _frame.Remove(row - Console.WindowTop, col, written);

    // Alte Overlay-Zellen leeren und Zellenliste verwerfen (bei EraseWindow und Layout-Wechsel).
    private void ResetFrameOverlay()
    {
        if (_frame.Count == 0) return;
        try { Console.Write(_frame.BuildWipe()); } catch { }
        _frame.Clear();
    }

    private void RenderFrameOverlay()
    {
        if (!FrameCaptureEnabled) return;
        try { var (cw, ch) = GetRealFontPixelSize(); _frame.SetCellSize((int)Math.Round(cw), (int)Math.Round(ch)); var s = _frame.BuildSixel(); if (s is not null) Console.Write(s); } catch { }
    }

    // Shogun: after all repaints (margin strips, picture replay) the inset status bar is drawn last, so nothing overpaints it.
    private void RedrawStatusBar1()
    {
        if (_window1TextHistory.Count == 0 || Console.IsOutputRedirected || GetWindowOrigin(1).col <= 0) return;
        _bar1Rows.Clear();
        foreach (var e in _window1TextHistory.OrderBy(x => x.Row).ThenBy(x => x.Col)) PaintStatusBar1(e.Row, e.Col, e.Text);
    }

    private void BeforeBlockingReadCore()
    {
        FlushPendingWin7();
        if (_window7History.Count == 0)
        {
            // Arthur text-only pages: cells never written (line remainders, rows below the prompt) keep the
            // terminal bg (204) instead of the game bg (181) -> fill them. Skipped as soon as any picture is on screen.
            if (_windowBuffers.Count == 0 && _canvas == null && _activeWindow == 0 && !Console.IsOutputRedirected)
            {
                try
                {
                    var lines = AutomationSocket.DumpScreen().Split('\n');
                    var w = Console.WindowWidth; var top = Console.WindowTop;
                    for (var r = 0; r < Math.Min(lines.Length, Console.WindowHeight); r++)
                        PaintWindow0Rows(top + r, top + r, Math.Min(w, lines[r].TrimEnd().Length), w);
                }
                catch { }
            }
            return;
        }
        // Bug #96: strips left/right of window 0 (under the pillars' transparent pixels) keep
        // the terminal's default bg after scrolls -> repaint with the game bg before the replay.
        if (_scrollRegionTopRow is int sTop && GetWindowDeclaredRightEdgeCol(0) is int rEdge)
        {
            var lastRow = Math.Max(sTop, Console.WindowTop + Console.WindowHeight - 1);
            // Arthur: keep the window-3 message bar row (below the scroll region) untouched.
            if (_scrollRegionBottomRow is int sBot && sBot < Console.WindowHeight) lastRow = Math.Max(sTop, sBot - 1);
            PaintWindow0Rows(sTop, lastRow, 0, GetWindowRawOriginCol(0));
            for (var r = sTop; r <= lastRow; r++)   // rows beside the margin picture: its last column may reach into the strip
                PaintWindow0Rows(r, r, RepaintEndCol(r, int.MaxValue) == int.MaxValue ? rEdge : Math.Max(rEdge, _marginPicEnd), Math.Max(rEdge, ScreenWidth));
            _outsideFilledHex = null; FillOutsideGameArea();   // Randstreifen rechts vom Spielbereich: Scroll nach fettem Text hinterliess einen Streifen in Fremdfarbe
            // Bug #98: rows below the prompt were never written -> terminal default grey (204); paint game bg.
            // Rows below the prompt may already hold text of another window (Shogun menu: RESTORE/QUIT below the cursor row) -> never blank those cells, only paint around the existing text.
            {
                var c0 = GetWindowRawOriginCol(0);
                string[]? scr = null;
                try { scr = AutomationSocket.DumpScreen().Split('\n'); } catch { }
                for (var r = Math.Max(sTop, IoTrace.SafeCursorTop() + 1); r <= lastRow; r++)
                {
                    var ri = r - Console.WindowTop;
                    var line = scr is not null && ri >= 0 && ri < scr.Length ? scr[ri] : "";
                    var seg = line.Length > c0 ? line.Substring(c0, Math.Min(rEdge, line.Length) - c0) : "";
                    var first = seg.Length - seg.TrimStart().Length;
                    var lastEnd = seg.TrimEnd().Length;
                    var e = RepaintEndCol(r, rEdge);
                    if (seg.Trim().Length == 0) PaintWindow0Rows(r, r, c0, e);
                    else { PaintWindow0Rows(r, r, c0, Math.Min(e, c0 + first)); if (c0 + lastEnd < e) PaintWindow0Rows(r, r, c0 + lastEnd, e); }
                }
            }
        }
        var savedActiveWindow = _activeWindow;
        var savedColumn = _column;
        var (savedRealCol, savedRealRow) = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
        _isReplayingWindow7 = true;
        // Arthur: a sixel ending on the last row of the scroll region scrolls it by one row -> drop the region while replaying
        var regionActive = _scrollRegionTopRow is int && _scrollRegionBottomRow is int rbChk && rbChk < Console.WindowHeight && !Console.IsOutputRedirected;
        if (regionActive) Console.Write("\x1b[r");
        try
        {
            _activeWindow = 7;
            foreach (var (picNum, pngData, x, y) in _window7History)
            {
                // Only entries that START at or below the scrollable
                // boundary need replaying (the pillars, pic=497/498, start
                // at row 5) -- the banner (pic=5) starts at row 0 and merely
                // EXTENDS one row into the boundary (it's 6 rows tall,
                // window 0 starts at row 5), which isn't worth replaying:
                // doing so repaints OVER window 1's status text ("Banquet
                // Hall"/"Moves:"/etc.), drawn AFTER the banner and visually
                // sitting on top of it, erasing that text without anything
                // putting it back. Checking the START row rather than the
                // picture's full extent sidesteps that 1-row edge case.
                var (_, startRow) = PositionCursor(x, y);
                // Arthur: tall thin pillars (2x100) start above the scroll region but extend deep into it -> must be replayed after scrolls.
                var tallIntoRegion = pngData is { Length: > 24 } && ((pngData[20] << 24) | (pngData[21] << 16) | (pngData[22] << 8) | pngData[23]) > ((pngData[16] << 24) | (pngData[17] << 16) | (pngData[18] << 8) | pngData[19]);
                if (!_paletteDirty && _scrollRegionTopRow is int top && startRow + 1 < top && !tallIntoRegion) continue; // Bug #106: pillar start row is floored (6) while window-0 top rounds up (7) at 4x scale -> 1 row tolerance
                DrawPicture(picNum, pngData, x, y);
            }
            FlushPendingWin7();
            _paletteDirty = false;
        }
        finally
        {
            _isReplayingWindow7 = false;
            _activeWindow = savedActiveWindow;
            _column = savedColumn;
            // Bug #79: undo whatever the replay's own PositionCursor/RenderSixel
            // calls did to the REAL cursor -- the tracked fields above say
            // nothing about where physical writes (room-title text, or the
            // terminal's own raw keystroke echo of the player's next command)
            // will actually land; only this does.
            try { Console.SetCursorPosition(savedRealCol, savedRealRow); } catch { }
            if (regionActive) Console.Write($"\x1b[{_scrollRegionTopRow!.Value + 1};{_scrollRegionBottomRow!.Value}r\x1b[{savedRealRow + 1};{savedRealCol + 1}H");
            // Bug #126: RenderSixel/FillOutsideGameArea end with SGR reset (ESC[0m) -> the player's typed input was echoed in the terminal default fg (204 grey on grey bg = unreadable). Re-assert game colours.
            if (!Console.IsOutputRedirected) { var (efg, ebg) = GetEffectiveThemeColors(); ebg = _win0BgHex ?? ebg; Console.Write(SgrFor(efg, ebg)); }
        }
    }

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
                    return ((w.Y - 1) / FontPixelHeight, (w.X - 1 + FontPixelWidth - 1) / FontPixelWidth + GetWindowLeftMarginCells(window)); // Bug #122: round the origin column UP so text never starts inside a wider pillar (X=130 -> col 13, not 12)
        return (0, 0);
    }

    /// <summary>
    /// Bug #77 follow-up: same as <see cref="GetWindowOrigin"/> but WITHOUT
    /// folding in the window''s set_margins left indent -- i.e. the column
    /// immediately after the decorative pillar graphic itself, regardless of
    /// how far any particular paragraph''s text is additionally inset from
    /// it. GetWindowOrigin''s column is right for POSITIONING TEXT (which
    /// should respect the current margin), but wrong as the left edge for
    /// PaintWindow0Rows''s background fill: margins change per paragraph
    /// (confirmed Bug #75: 17 cells beside pic=2, 9 beside pic=216), so
    /// painting from the margin-adjusted column left a strip between the
    /// pillar and the actual text start -- e.g. the space below/right of an
    /// inline picture, where no text ever lands -- permanently at Windows
    /// Terminal''s wrong scroll-fill grey (204) instead of the configured
    /// background. Confirmed via a full-screenshot grey-value map (not just
    /// point samples, which initially gave a false all-clear): a solid red
    /// block traced out exactly that strip, unchanged across repeated runs.
    /// </summary>
    private int GetWindowRawOriginCol(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return (w.X - 1 + FontPixelWidth - 1) / FontPixelWidth; // Bug #122: ceil, see GetWindowOrigin
        return 0;
    }

    /// <summary>Width (in character cells) of the given window from the latest layout snapshot, converted from the real pixel width WindowManager stores (see Bug #48), MINUS left+right margins (Bug #60 follow-up -- see CLAUDE.md: ZorkZero calls set_margins on window 0 to inset text from the decorative pillar graphics, e.g. left=64px; this was tracked in WindowManager/WindowLayout but never actually applied by the terminal renderer). Falls back to the full screen width.</summary>
    /// <summary>v6 games right-align status text assuming PROPORTIONAL glyph widths; with monospace cells it overflows and wraps onto the next line, overwriting game text. Shift it left so it ends at the line end.</summary>
    protected override int RightAlignShift(string text, int width)
    {
        if (_activeWindow == 0 || text.Contains('\n')) return 0;
        var len  = text.TrimEnd().Length;
        var edge = GetWindowDeclaredRightEdgeCol(_activeWindow);   // Arthur: width param is the whole 96-col screen; text must end at the window edge, not under the pillar
        var over = _column + len - (edge is int ed ? Math.Min(width, ed) : width);
        return over > 0 && over <= _column ? over : 0;
    }

    private int GetWindowWidth(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                {
                    var fullWidth = w.Width > 0 ? Math.Max(1, w.Width / FontPixelWidth) : Math.Max(1, Console.WindowWidth);
                    return Math.Max(1, fullWidth - GetWindowLeftMarginCells(window) - GetWindowRightMarginCells(window));
                }
        return Math.Max(1, Console.WindowWidth);
    }

    /// <summary>Left margin of the given window, in character cells (rounded up), from the latest layout snapshot.
    /// Bug #66 (supersedes the Bug #60-follow-up reasoning below the line): set_margins'' left/right
    /// operands are WINDOW-GEOMETRY values -- the same device-pixel-equivalent "units" as window
    /// origin/size and set_cursor's row/column (Standard 8.4.2 describes ONE unit system for all of
    /// these; only a picture's actual bitmap dimensions are Blorb-Reso-relative, see Bug #64's
    /// PositionCursor comment for the equivalent finding about draw_picture's x/y). This method
    /// still multiplied by PicCellScale() -- the Reso-ratio scale meant ONLY for picture-size/position
    /// conversion -- left over from before that distinction was established, so every margin came out
    /// exactly PicCellScale().x / (1.0/FontPixelWidth) = 0.375 / 0.125 = 3x too large (confirmed via
    /// SKALD_IO_TRACE: left=136 device-px resolved to 51 cells via the old PicCellScale path instead
    /// of the correct 136/8=17; left=72 resolved to 27 instead of 9) -- pushing text/pictures far
    /// deeper into the window than the pillar border actually requires. Converts like GetWindowOrigin/
    /// GetWindowWidth now: divide by FontPixelWidth, not by the Reso ratio.</summary>
    private int GetWindowLeftMarginCells(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return w.LeftMargin * 2 < FontPixelWidth ? 0 : (int)Math.Ceiling(w.LeftMargin / (double)FontPixelWidth);   // Shogun: 2px margin is no indent (WinFrotz: text flush with the status bar)
        return 0;
    }

    /// <summary>Right margin of the given window, in character cells (rounded up), from the latest layout snapshot (see GetWindowLeftMarginCells / Bug #66 for the unit-conversion rationale).</summary>
    private int GetWindowRightMarginCells(int window)
    {
        if (_layout is not null)
            foreach (var w in _layout)
                if (w.Window == window)
                    return (int)Math.Ceiling(w.RightMargin / (double)FontPixelWidth);
        return 0;
    }

    // ── IZMachineIO override ───────────────────────────────────────

    /// <summary>
    /// Overrides TerminalIO's simple v3-5 two-window cursor model (which only
    /// knows "window 0" and "window 1 = top N lines") with the real v6 window
    /// origin from the latest ApplyWindowLayout snapshot, anchored to a FIXED
    /// screen-top row instead of the constantly-drifting Console.WindowTop
    /// (see Bug #35/#36/#37).
    /// </summary>
    /// <summary>V6 positions in pixels (GetCursorPixels); print_table keeps its plain new lines here.</summary>
    public override (int row, int column)? GetCursor() => null;

    public override void SetCursor(int row, int column)
    {
        try
        {
            // Per spec: in V6, row=-1 turns the cursor off; row=-2 (column
            // usually 0) turns it back on. Neither is a position request.
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor RAW row={row} col={column} fpw={FontPixelWidth} fph={FontPixelHeight}");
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
            // Bug #101: Fenster-1-Text (Statuszeile) rundet auf die naechste Zelle statt abzuschneiden (y=15/36 -> Zeile 1/2 statt 0/1), WinFrotz-Position
            row = _activeWindow == 1 ? (int)Math.Round((row - 1) / (double)FontPixelHeight, MidpointRounding.AwayFromZero) + 1 : (row - 1) / FontPixelHeight + 1;
            // Bug #62: determine the RIGHT-EDGE convention from the sign of the
            // RAW column value, before dividing by FontPixelWidth. Truncating
            // integer division rounds any negative magnitude smaller than
            // FontPixelWidth (e.g. raw=-7 with FontPixelWidth=8) to exactly 0,
            // which silently discards the "negative" sign that flags Bug #39's
            // right-edge convention below -- so a single right-justified digit
            // (Zork Zero's one-digit Score readout) landed at the window's
            // absolute LEFT edge (column 0, overwriting the unrelated "Moves:"
            // label there) instead of near the right edge. Deciding on sign
            // FIRST, and using that decision (rather than re-testing the already-
            // converted value) to choose the right-edge branch keeps small
            // magnitudes correctly right-justified too.
            var columnWasNegative = column < 0;
            column = columnWasNegative ? column / FontPixelWidth : (column - 1) / FontPixelWidth + 1;

            // Undocumented-but-real V6 convention (not in the written Standard,
            // but used by Zork Zero's status line, and Windows Frotz has had to
            // add special-case handling for this game's window opcodes before):
            // a NEGATIVE column means "this many units in from the RIGHT edge of
            // the window", for right-justifying text such as a score display.
            // Without this, the raw signed value (e.g. -9) was being treated as
            // an absolute column, producing a huge out-of-range request that
            // threw and left the cursor stuck at its previous position (see
            // Bug #39).
            if (columnWasNegative)
            {
                // Bug #65: this previously added a stray "+ 1", one column too
                // far right of what the comment above actually describes ("N
                // units in from the right edge" -> column (width - N), not
                // (width - N + 1)). For a single right-justified character
                // (e.g. the one-digit Score readout) the extra column was
                // masked by ClampToBuffer bringing it back onto the last valid
                // column anyway -- but for a longer right-justified string
                // (Zork Zero's "Flatheadia" location name, 10 characters) it
                // pushed the START column one too far right, so the LAST
                // character no longer fit before the window's right edge and
                // wrapped onto window 1's second row, stomping over "Moves:"
                // (confirmed via SKALD_IO_TRACE: "Flatheadia" resolved to
                // start column 111 of 0..119 -- 111+10=121, one past the last
                // valid column 119 -- then a WriteStyledTracked WRAP moved the
                // 10th character, and the padding/redraw that follows for the
                // Moves digit, onto row 1, producing the garbled "Flathead0").
                var width = GetWindowWidth(_activeWindow);
                column = Math.Max(1, width + column);
                if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) negative column resolved: width={width} -> column={column}");
            }

            var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
            var targetCol = Math.Max(0, colOrigin + column - 1);
            var targetRow = Math.Max(0, EffectiveScreenTopRow() + rowOrigin + row - 1);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(v6) win={_activeWindow} row={row} col={column} origin=({rowOrigin},{colOrigin}) screenTop={EffectiveScreenTopRow()} -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()} maxRow={_maxWin0Row}");
            // Bug #77: read the row we're jumping FROM before moving, so any
            // window-0 rows this jump skips over (e.g. the gap between an
            // inline picture's last row and the next @set_cursor-positioned
            // heading, which never passes through AfterLineBreak) still get
            // the correct background painted -- see PaintWindow0Rows's doc
            // comment for the full finding. Only forward jumps are painted
            // (backward ones re-visit rows that were already handled when
            // the cursor first reached them).
            var jumpFromRow = _activeWindow == 0 ? IoTrace.SafeCursorTop() : -1;
            Console.SetCursorPosition(targetCol, targetRow);
            // Arthur window-3 bar: also position via VT (CUP) so the text bytes cannot land at the stale VT cursor (ConPTY channel ordering, Bug #46).
            if (_activeWindow == 3 && !Console.IsOutputRedirected) Console.Write($"\x1b[{targetRow + 1};{targetCol + 1}H");
            // See Bug #38: keep the shared word-wrap column tracker in sync with
            // the real cursor position so the next Print() doesn't insert a
            // spurious wrap newline based on stale state from a different window.
            _column = targetCol;
            if (_activeWindow == 0 && targetRow > jumpFromRow)
            {
                PaintWindow0Rows(Math.Max(jumpFromRow, EffectiveScreenTopRow() + rowOrigin), targetRow, GetWindowRawOriginCol(0));
            }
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
        if (_activeWindow is 1 or 7 && window != _activeWindow) FlushPendingWin7();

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
            var targetCol = _savedWin0Row >= minRow ? _savedWin0Col : GetWindowRawOriginCol(0); // Bug #112: Fensterursprung statt Spalte 0 (z.B. nach UNDO/Restart ohne set_cursor)
            // Use ANSI CUP (VT channel) rather than Console.SetCursorPosition
            // (Win32 channel): ConPTY does NOT propagate Win32 SetCursorPosition
            // back to the VT cursor, so text output would still start from the
            // old VT position (typically row 1) regardless of the Win32 call.
            // This is the same ConPTY race/desync documented as Bug #46.
            // 1-based row/col for ANSI CUP.
            try { Console.Write($"\x1b[{targetRow + 1};{targetCol + 1}H"); Console.Out.Flush(); } catch { }
            _column = targetCol;
            // Bug #77: re-entering window 0 (e.g. after the player''s input
            // prompt in window 1/7) can land on a row that was never painted
            // with the correct background -- same underlying cause as
            // PaintWindow0Rows's other two call sites, just a third place the
            // cursor can jump to a window-0 row without going through
            // AfterLineBreak first.
            PaintWindow0Rows(targetRow, targetRow, Math.Max(targetCol, GetWindowRawOriginCol(0)));
        }

        if (IoTrace.Enabled) IoTrace.Log($"SetWindow done real={IoTrace.Cursor()}");
    }

    /// <summary>
    /// A full-screen clear starts a fresh "screen frame" — re-anchor the fixed
    /// screen-top row on the next window-relative write instead of keeping the
    /// stale anchor from before the clear.
    /// </summary>
    /// <summary>Shogun (v6): the game shrinks window 0 to a small strip at the bottom for its menu and then calls erase_window 0; only that strip may be cleared, the banner text drawn earlier in the former full-size window 0 stays (WinFrotz). Gated on an indented window 1 like the other Shogun fixes.</summary>
    /// <summary>Journey (v6): the frame is drawn char by char into window 1; the corner glyph in the last column of the last window-1 row reaches the wrap width, and the resulting '\n' would scroll the region by one row (frame one row too high plus a stray line).</summary>
    protected override int EraseLineCellPixels => FontPixelWidth;

    protected override bool SuppressWidthBreak()
    {
        if (_activeWindow != 1 || _layout is null || Console.IsOutputRedirected) return false;
        var w1 = _layout.FirstOrDefault(w => w.Window == 1);
        if (w1 is null || w1.Height <= 0) return false;
        var lastRow = (w1.Y - 1 + w1.Height) / FontPixelHeight - 1;
        return IoTrace.SafeCursorTop() - Console.WindowTop >= lastRow;
    }
    protected override bool EraseWindow0Region()
    {
        if (_layout is null || Console.IsOutputRedirected) return false;
        var w0 = _layout.FirstOrDefault(w => w.Window == 0);
        if (w0 is null || w0.Height <= 0 || w0.Width <= 0) return false;
        var row0 = (w0.Y - 1) / FontPixelHeight;
        var rows = w0.Height / FontPixelHeight;
        var col0 = GetWindowRawOriginCol(0);
        var cols = w0.Width / FontPixelWidth;
        // Journey: Fenster 0 beginnt oben (row0 = 0) rechts neben dem Bild (Spalte > 0), Fenster 1 ist vollbreit; erase_window 0 darf nur diesen Bereich leeren und setzt den Cursor an dessen Anfang.
        var insetTop = row0 <= 1 && col0 > 0;   // row0 = 1 mit oberem Rahmen (Journey, Interpreter 4)
        if (!insetTop && (GetWindowOrigin(1).col <= 0 || row0 <= 0)) return false;
        if (rows <= 0 || cols <= 0) return false;
        if (IoTrace.Enabled) IoTrace.Log($"EraseWindow0Region rows={row0}..{row0 + rows - 1} cols={col0}..{col0 + cols}");
        _win0Chunks.Clear();
        PaintWindow0Rows(Console.WindowTop + row0, Console.WindowTop + row0 + rows - 1, col0, col0 + cols);
        try { Console.SetCursorPosition(col0, Console.WindowTop + row0); } catch { }
        if (insetTop) { _column = 0; _maxWin0Row = -1; }
        return true;
    }
    // Shogun status line: erase_line clears leftovers like '; course west' -> drop them from the replay history too, but keep 'Moves:' beyond the erased width.
    protected override void OnEraseLine(int row, int col, int count)
    {
        if (_activeWindow == 1 && _window1TextHistory.RemoveAll(e => e.Row == row && e.Col < col + count && e.Col + e.Text.Length > col) > 0) _bar1Rows.Remove(row);
    }

    protected override bool OpaqueBackground => false;   // V6 paints its background itself (PaintWindow0Rows, FillOutsideGameArea)

    public override void EraseWindow(int window)
    {
        if (IoTrace.Enabled) IoTrace.Log($"EraseWindow {window}");
        if (window is -1 or -2 or 1) ResetFrameOverlay();
        if (window is -1 or -2) { _win0Chunks.Clear(); _marginPicture = null; _savedWin0Row = -1; _screenTopRow = null; _canvas = null; _windowBuffers.Clear(); _sideFlowColStart = -1; _maxWin0Row = -1; _lastPicRows = 0; _textSincePicture = false; _window1TextHistory.Clear(); _window7History.Clear(); }   // Vollbild-Clear (z.B. Restart): alte Banner-Historie nicht erneut zeichnen
        else if (window >= 0) { _windowBuffers.Remove(window); if (window == 0) _marginPicture = null; if (window == 1) { _window1TextHistory.Clear(); _bar1Rows.Clear(); } }
        base.EraseWindow(window);
        if (window == 7 && IsShogun && !Console.IsOutputRedirected)   // WinFrotz: erase_window 7 (full-screen picture window) wipes the old title picture; sixels stay until cells are overwritten
        {
            try { var pr = IoTrace.SafeCursorTop(); var pc = IoTrace.SafeCursorLeft(); PaintWindow0Rows(Console.WindowTop, Console.WindowTop + Console.WindowHeight - 1, 0, Console.WindowWidth); Console.Write($"\x1b[{pr + 1};{pc + 1}H"); } catch { }
        }
        if ((window == 3 || (window == -3 && _activeWindow == 3)) && _scrollRegionBottomRow is int rbar && rbar < Console.WindowHeight && !Console.IsOutputRedirected)
        {
            // Arthur message bar (window 3) erased by the game before the next command: WinFrotz shows nothing there afterwards -> clear the bar row(s) to the page bg.
            try
            {
                var pr = IoTrace.SafeCursorTop(); var pc = IoTrace.SafeCursorLeft();
                PaintWindow0Rows(Console.WindowTop + rbar, Console.WindowTop + Console.WindowHeight - 1, 0, Console.WindowWidth);
                Console.Write($"\x1b[{pr + 1};{pc + 1}H");
            }
            catch { }
        }
        if (window is -1 or -2) { _outsideFilledHex = null; FillOutsideGameArea(); } // Bug #100: Rest-Flaeche nach Vollbild-Clear (Restart) neu fuellen
        if (window is -1 or -2 && !Console.IsOutputRedirected)
        {
            // Bug #131: cleared cells keep the terminal's own grey (204) wherever neither text nor a picture lands (banner margins,
            // strip under the banner) -> paint the whole screen with the game bg first; pictures (transparent) go on top.
            try
            {
                var pr = IoTrace.SafeCursorTop(); var pc = IoTrace.SafeCursorLeft();
                PaintWindow0Rows(Console.WindowTop, Console.WindowTop + Console.WindowHeight - 1, 0, Console.WindowWidth);
                Console.Write($"\x1b[{pr + 1};{pc + 1}H");
            }
            catch { }
        }
    }

    /// <inheritdoc cref="TerminalIO.OnTextChunkWritten"/>
    public bool ManualWindow0Scroll { get; set; }
    private List<(int Row, int Col, string Text, TextStyle Style, ZColor Fg, ZColor Bg)> _win0Chunks = new();

    /// <summary>Journey: the line break moved the cursor below window 0's last row (into the frame/menu). Scroll only window 0's rectangle: shift the recorded chunks up one row and repaint the rectangle; returns true if it scrolled.</summary>
    private bool TryManualScrollWindow0()
    {
        if (!ManualWindow0Scroll || _layout is null || Console.IsOutputRedirected) return false;
        var w0 = _layout.FirstOrDefault(w => w.Window == 0);
        if (w0 is null || w0.Height <= 0 || w0.Width <= 0) return false;
        var row0 = Console.WindowTop + (w0.Y - 1) / FontPixelHeight;
        var rows = w0.Height / FontPixelHeight;
        var col0 = GetWindowRawOriginCol(0);
        var cols = w0.Width / FontPixelWidth;
        if (rows <= 0 || cols <= 0 || IoTrace.SafeCursorTop() < row0 + rows) return false;
        var shifted = new List<(int Row, int Col, string Text, TextStyle Style, ZColor Fg, ZColor Bg)>();
        foreach (var e in _win0Chunks)
            if (e.Row > row0) shifted.Add((e.Row - 1, e.Col, e.Text, e.Style, e.Fg, e.Bg));
        _win0Chunks = shifted;
        PaintWindow0Rows(row0, row0 + rows - 1, col0, col0 + cols);
        var sbw = new System.Text.StringBuilder();
        foreach (var e in _win0Chunks)
        {
            if (e.Row < row0 || e.Row >= row0 + rows) continue;
            // wie der normale Druckweg: Standardfarbe = Terminal-Vordergrund (nicht Theme-Weiss), nur Bold/explizite Farbe als Escape
            sbw.Append($"\x1b[0m\x1b[{e.Row + 1};{e.Col + 1}H");
            if ((e.Style & TextStyle.Bold) != 0) sbw.Append("\x1b[1m");
            // Vordergrundfarbe bewusst nicht gesetzt: der normale Druckweg (supportsColor=False) ignoriert sie ebenfalls
            sbw.Append(e.Text);
        }
        sbw.Append("\x1b[0m");
        Console.Write(sbw.ToString());
        try { Console.SetCursorPosition(GetWindowOrigin(0).col, row0 + rows - 1); } catch { }
        _column = 0;
        if (IoTrace.Enabled) IoTrace.Log($"ManualScrollWindow0 rows={row0}..{row0 + rows - 1} chunks={_win0Chunks.Count}");
        return true;
    }

    protected override void OnTextChunkWritten(int row, int col, string chunk, TextStyle style, ZColor fg, ZColor bg)
    {
        if (ManualWindow0Scroll && _activeWindow == 0 && row >= 0 && col >= 0 && !string.IsNullOrEmpty(chunk))
        {
            var ne = col + chunk.Length;
            _win0Chunks.RemoveAll(e => e.Row == row && e.Col < ne && e.Col + e.Text.Length > col);
            _win0Chunks.Add((row, col, chunk, style, fg, bg));
        }
        if (_activeWindow == 0) _win0Sealed = true;
        if (_activeWindow == 3 && row >= 0 && col >= 0 && !string.IsNullOrEmpty(chunk) && !Console.IsOutputRedirected) PaintMessageBar(row, col, chunk);
        if (_activeWindow == 0 && bg.Hex is not null && bg.Hex != _win0BgHex) { _win0BgHex = bg.Hex; FillOutsideGameArea(); }
        if (_activeWindow != 1 || row < 0 || col < 0 || string.IsNullOrEmpty(chunk)) return;
        var newEnd = col + chunk.Length;
        _window1TextHistory.RemoveAll(e => e.Row == row && e.Col < newEnd && (e.Col + e.Text.Length) > col);
        _window1TextHistory.Add((row, col, chunk, style, fg, bg));
        if (_window1TextHistory.Count > 64) _window1TextHistory.RemoveAt(0);
        if (_canvas != null)
        {
            var sc = IoTrace.SafeCursorLeft(); var sr = IoTrace.SafeCursorTop();
            WriteStyledOnCanvas(row, col, chunk, style, fg, bg);
            try { Console.SetCursorPosition(sc, sr); } catch { }
        }
        if (_activeWindow == 1 && !Console.IsOutputRedirected) PaintStatusBar1(row, col, chunk);
    }

    // Shogun: window 1 (status line, inset from the pillars) is a full-width inverse bar in WinFrotz; fill the row once, then chunks go on top.
    private readonly HashSet<int> _bar1Rows = new();
    private void PaintStatusBar1(int row, int col, string chunk)
    {
        try
        {
            var (_, col0) = GetWindowOrigin(1);
            if (col0 <= 0) return;
            var raw = _layout?.FirstOrDefault(w => w.Window == 1)?.Width ?? 0;
            var width = raw > 0 ? raw / FontPixelWidth : GetWindowWidth(1);
            var (tFg, tBg) = GetEffectiveThemeColors();
            var (fgHex, bgHex) = ("#FFFFFF", "#000000");   // WinFrotz: white bar, black text
            if (IoTrace.Enabled) IoTrace.Log($"StatusBar1 row={row} col={col} col0={col0} width={width} chunk='{chunk}'");
            var sc = IoTrace.SafeCursorLeft(); var sr = IoTrace.SafeCursorTop();
            var sb = new System.Text.StringBuilder();
            if (_bar1Rows.Add(row)) sb.Append($"\x1b[{row + 1};{col0 + 1}H" + SgrFor(bgHex, fgHex) + new string(' ', width));
            sb.Append($"\x1b[{row + 1};{col + 1}H" + SgrFor(bgHex, fgHex) + chunk + SgrFor(tFg, tBg) + $"\x1b[{sr + 1};{sc + 1}H");
            Console.Write(sb.ToString());
        }
        catch { }
    }

    /// <summary>Arthur window 3 (message bar): WinFrotz draws it inverse to the text window over the full window width; do the same with the inverted theme colours.</summary>
    private void PaintMessageBar(int row, int col, string chunk)
    {
        try
        {
            var (fgHex, bgHex) = GetEffectiveThemeColors();
            var (_, col0) = GetWindowOrigin(3);
            var raw = _layout?.FirstOrDefault(w => w.Window == 3)?.Width ?? 0;
            var width = (raw > 0 ? raw / FontPixelWidth : GetWindowWidth(3)) + 1;   // same span as the status bar (measured: bar was 1 cell short)
            var left = col - col0 <= 1 ? new string(' ', Math.Max(0, col - col0)) : "";
            var startCol = left.Length > 0 || col - col0 <= 1 ? col0 : col;
            var text = left + chunk;
            var room = col0 + width - startCol;
            text = text.Length >= room ? text.Substring(0, Math.Max(0, room)) : text.PadRight(room);
            var sc = IoTrace.SafeCursorLeft(); var sr = IoTrace.SafeCursorTop();
            Console.Write($"\x1b[{row + 1};{startCol + 1}H" + SgrFor(bgHex, fgHex) + text + SgrFor(fgHex, bgHex) + $"\x1b[{sr + 1};{sc + 1}H");
        }
        catch { }
    }

    // ── Sixel-Canvas: logische Pixel aller gerenderten Sixel-Bilder, damit Fenster-1-Text
    //    (Statuszeile) den Banner-Hintergrund pro Zelle uebernimmt statt einer grauen Box ──
    private byte[]? _canvas;
    private int _canvasCols;
    private const int CanvasRows = 60;

    private void CanvasPaint(Skald.Sound.PngDecoder.PngImage im, int col, int row)
    {
        var cols = Math.Max(1, Console.WindowWidth);
        if (_canvas == null || _canvasCols != cols)
        {
            _canvasCols = cols;
            _canvas = new byte[cols * FontPixelWidth * CanvasRows * FontPixelHeight * 4];
        }
        int cw = _canvasCols * FontPixelWidth, chh = CanvasRows * FontPixelHeight;
        int x0 = col * FontPixelWidth, y0 = row * FontPixelHeight;
        for (var y = 0; y < im.Height; y++)
        {
            var dy = y0 + y; if (dy < 0 || dy >= chh) continue;
            for (var x = 0; x < im.Width; x++)
            {
                var dx = x0 + x; if (dx < 0 || dx >= cw) continue;
                var (r, g, b, a) = im.GetPixel(x, y);
                if (a < 128) continue;
                var o = (dy * cw + dx) * 4;
                _canvas[o] = r; _canvas[o + 1] = g; _canvas[o + 2] = b; _canvas[o + 3] = 255;
            }
        }
    }

    private ZColor? SampleCanvasBg(int row, int col)
    {
        if (_canvas == null || row < 0 || row >= CanvasRows || col < 0 || col >= _canvasCols) return null;
        int cw = _canvasCols * FontPixelWidth;
        // Bug #108: dominant colour instead of the mean -- averaging a cell that straddles a banner edge/shadow
        // gave a visibly darker box behind erased/overwritten status text (seen at 100x25).
        var counts = new Dictionary<int, int>(); var n = 0;
        for (var y = 0; y < FontPixelHeight; y++)
        for (var x = 0; x < FontPixelWidth; x++)
        {
            var o = ((row * FontPixelHeight + y) * cw + col * FontPixelWidth + x) * 4;
            if (_canvas[o + 3] == 0) continue;
            var key = (_canvas[o] << 16) | (_canvas[o + 1] << 8) | _canvas[o + 2];
            counts[key] = counts.GetValueOrDefault(key) + 1; n++;
        }
        if (n < FontPixelWidth * FontPixelHeight / 2) return null;
        var best = counts.MaxBy(kv => kv.Value).Key;
        return ZColor.FromHex($"#{best:X6}");
    }

    /// <summary>Schreibt Text mit dem Canvas-Hintergrund der jeweiligen Zelle (falls Bild darunter) als rohe
    /// 24-Bit-ANSI-Sequenz (Spectre-Markup ist hier unzuverlaessig: FASTPATH/NoColors).</summary>
    private void WriteStyledOnCanvas(int row, int col, string text, TextStyle style, ZColor fg, ZColor bg)
    {
        static string Rgb(string hex, out int r, out int g, out int b)
        {
            hex = hex.TrimStart('#');
            r = Convert.ToInt32(hex.Substring(0, 2), 16); g = Convert.ToInt32(hex.Substring(2, 2), 16); b = Convert.ToInt32(hex.Substring(4, 2), 16);
            return hex;
        }
        var (defFg, defBg) = GetEffectiveThemeColors();
        var fgHex = (fg.Index > 1 || fg.Hex != null) ? fg.ToCss() : defFg;
        var revSwap = (style & TextStyle.Reverse) != 0;   // Arthur status line (Reverse): inverse bar, ignore canvas
        var revBg = fgHex;
        if (revSwap) fgHex = (bg.Index > 1 || bg.Hex != null) && bg.Index != 1 ? bg.ToCss() : defBg;
        Rgb(fgHex, out var fr, out var fgc, out var fb);
        var sb = new System.Text.StringBuilder();
        sb.Append($"\x1b[{row + 1};{col + 1}H");
        if ((style & TextStyle.Bold) != 0) sb.Append(BoldIsBright ? "\x1b[1;7m" : "\x1b[1m");
        if (!ManualWindow0Scroll || revSwap) sb.Append($"\x1b[38;2;{fr};{fgc};{fb}m");   // Journey: Standard-Vordergrund wie im normalen Druckweg (grau), sonst waere der Redraw weiss
        for (var i = 0; i < text.Length; i++)
        {
            var cb = SampleCanvasBg(row, col + i);
            if (revSwap)
            {
                Rgb(revBg, out var rr, out var rg, out var rb); sb.Append($"\x1b[48;2;{rr};{rg};{rb}m");
            }
            else if (cb.HasValue)
            {
                Rgb(cb.Value.Hex!, out var br, out var bgg, out var bb2);
                sb.Append($"\x1b[48;2;{br};{bgg};{bb2}m");
            }
            else
            {
                var bgHex = (bg.Index > 1 || bg.Hex != null) && bg.Index != 1 ? bg.ToCss() : defBg;
                Rgb(bgHex, out var br, out var bgg, out var bb2); sb.Append($"\x1b[48;2;{br};{bgg};{bb2}m");
            }
            sb.Append(text[i]);
        }
        Rgb(defFg, out var dfr, out var dfg, out var dfb); Rgb(defBg, out var dbr, out var dbg, out var dbb);
        sb.Append($"\x1b[22m\x1b[27m\x1b[38;2;{dfr};{dfg};{dfb}m\x1b[48;2;{dbr};{dbg};{dbb}m");
        Console.Out.Write(sb.ToString());
    }

    /// <summary>
    /// Redraws every tracked window-1 text chunk at its remembered position.
    /// Called after any picture composite render (Sixel/half-block) so a
    /// same-row picture layer never leaves "Moves:"/"Score:"/the room name
    /// silently erased underneath it (Bug #82). Cheap no-op when nothing is
    /// tracked (the common case away from the status area). Saves and
    /// restores the real cursor position, same pattern as Bug #79's
    /// BeforeBlockingRead fix, since the caller may still be mid-render.
    /// </summary>
    private void RedrawWindow1Text()
    {
        if (_window1TextHistory.Count == 0) return;
        var savedCol = IoTrace.SafeCursorLeft();
        var savedRow = IoTrace.SafeCursorTop();
        foreach (var e in _window1TextHistory)
            WriteStyledOnCanvas(e.Row, e.Col, e.Text, e.Style, e.Fg, e.Bg);
        try { Console.SetCursorPosition(savedCol, savedRow); } catch { }
        Console.Out.Flush();
        if (IoTrace.Enabled) IoTrace.Log($"RedrawWindow1Text count={_window1TextHistory.Count}");
    }

    // ── IGraphicIO ────────────────────────────────────────────────────────

    public void ApplyWindowLayout(WindowLayout[] windows)
    {
        if (_layout is null || !_layout.AsSpan().SequenceEqual(windows)) ResetFrameOverlay();
        _layout = windows;
        if (IoTrace.Enabled)
            foreach (var w in windows)
                IoTrace.Log($"ApplyWindowLayout win={w.Window} LM={w.LeftMargin} RM={w.RightMargin} Y={w.Y} X={w.X} Height={w.Height} Width={w.Width} (cells: row={(w.Y - 1) / FontPixelHeight} col={(w.X - 1) / FontPixelWidth} rows={Math.Max(1, w.Height / FontPixelHeight)} cols={Math.Max(1, w.Width / FontPixelWidth)})");

        // Bug #73 (WinFrotz-Vergleich Runde 2, Punkt 5) -- EXPERIMENT, not yet
        // confirmed safe to keep: window 7's banner/pillar decoration and
        // window 1's compass are drawn via Sixel, which gets baked into the
        // terminal's scrollback at the row it was drawn on -- unlike text,
        // there is no mechanism that redraws them after window 0's content
        // scrolls the viewport, so they scroll away and vanish after the
        // very first player input (confirmed via automation-socket "look").
        // Trying the standard VT100/ANSI answer to "keep some rows immune to
        // scrolling" -- DECSTBM (Set Top and Bottom Margins, CSI r) restricts
        // which rows respond to scroll-on-overflow at all, so text overflow
        // in window 0 only scrolls WITHIN window 0's own rows, structurally
        // protecting whatever is above it instead of needing to notice a
        // scroll happened and redraw. Only applied when window 0's own
        // top row moved past row 0 (i.e. there IS a reserved area above it
        // worth protecting) and output isn't redirected (tests/CI).
        if (!Console.IsOutputRedirected)
        {
            var win0 = Array.Find(windows, w => w.Window == 0);
            if (win0 is not null)
            {
                var win0TopRow = (win0.Y - 1) / FontPixelHeight;
                // Bug #128 (Arthur): window 3 is a one-line message bar BELOW window 0; keep it out of the scroll region so the prompt/echo cannot overwrite it. Only when window 3 lies below window 0 -- other games (ZorkZero) are unaffected.
                var win3 = Array.Find(windows, w => w.Window == 3 && w.Height > 0 && w.Y > win0.Y);
                var bottomLimit = win3 is not null ? Math.Min(Console.WindowHeight, (win3.Y - 1) / FontPixelHeight) : Console.WindowHeight;
                if (win0TopRow != _scrollRegionTopRow || bottomLimit != _scrollRegionBottomRow)
                {
                    _scrollRegionTopRow = win0TopRow;
                    _scrollRegionBottomRow = bottomLimit;
                    var bottom = Math.Max(win0TopRow + 1, bottomLimit);
                    var prevRow = IoTrace.SafeCursorTop(); var prevCol = IoTrace.SafeCursorLeft();
                    if (win0TopRow > 0 || bottom < Console.WindowHeight)
                        Console.Write($"\x1b[{win0TopRow + 1};{bottom}r");
                    else
                        Console.Write("\x1b[r");   // no reserved area above window 0 -- release any prior region
                    // DECSTBM homes the cursor; restore it, and if it lies below the new region bottom, scroll the region up to make room (Arthur window-3 bar).
                    if (win3 is not null)
                    {
                    var maxRow = bottom - 1;
                    var newRow = prevRow;
                    if (prevRow > maxRow && bottom < Console.WindowHeight)
                    {
                        Console.Write($"\x1b[{bottom};1H\x1b[{prevRow - maxRow}S");
                        newRow = maxRow;
                    }
                    Console.Write($"\x1b[{newRow + 1};{prevCol + 1}H");
                    }
                    if (IoTrace.Enabled) IoTrace.Log($"ScrollRegion set top={win0TopRow + 1} bottom={bottom}");
                }
            }
        }
    }

    private static string SgrFor(string fgHex, string bgHex)
    {
        static (int r, int g, int b) P(string h) { h = h.TrimStart('#'); return (Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16)); }
        var (fr, fg, fb) = P(fgHex); var (br, bg, bb) = P(bgHex);
        return $"\x1b[38;2;{fr};{fg};{fb}m\x1b[48;2;{br};{bg};{bb}m";
    }

    private int? _scrollRegionTopRow;
    private int? _scrollRegionBottomRow;

    // Arthur: window-3 message bar sits below the scroll region; a newline there would scroll/clip it.
    protected override bool SuppressLineBreak =>
        _activeWindow == 3 && _scrollRegionBottomRow is int b && b < Console.WindowHeight;

    public void DrawPicture(int picNum, byte[]? pngData, int x, int y)
    {
        if (IoTrace.Enabled) IoTrace.Log($"DrawPicture pic={picNum} x={x} y={y} win={_activeWindow} pngLen={pngData?.Length ?? -1}");
        // Ursprung als 16-Bit-Wert mit Vorzeichen: bei groesseren Fenstern liefert das Spiel negative Koordinaten (z.B. 65342 = -194);
        // als positive Zahl gelesen ueberlief PadTopLeft (w*h*4). Negativ = am Fensterrand beginnen (0 bliebe "Cursorposition").
        if (x >= 0x8000) x = 1;
        if (y >= 0x8000) y = 1;
        _overlayDraw = _activeWindow == 0 && !_textSincePicture && _lastPicRows > 0;
        // Bug #73: _windowBuffers (see UpdateWindowBuffer/ComposeAndRender)
        // is designed for OVERLAPPING layers at the SAME position within a
        // window (e.g. the compass's 9 stacked PNGs) and only remembers the
        // most recent merge -- it has no way to represent "three separate,
        // non-overlapping images" like window 7's banner + left pillar +
        // right pillar. Keep our OWN full history for window 7 specifically,
        // purely so BeforeBlockingRead can replay every one of them (not
        // just whichever was drawn last) after a scroll has carried them
        // away. Not applied to other windows -- this is the one window
        // known to need it, and replaying window 0's history would be both
        // wrong (it's meant to scroll) and unbounded in size.
        // Bug #120: a window-7 draw at (1,1) starts a NEW frame (banner). Drop the previous frame's history/buffers, otherwise stale pieces of the old theme (e.g. brown right pillar at another key) are replayed under the new one and its foot sticks out.
        if (_activeWindow == 7 && !_isReplayingWindow7 && x == 1 && y == 1) { _window7History.Clear(); _windowBuffers.Remove(7); }
        if (_activeWindow == 7 && pngData is not null && !_isReplayingWindow7)
            _window7History.Add((picNum, pngData, x, y));
        if (pngData is not null)
        {
            var img = Skald.Sound.PngDecoder.Decode(pngData);
            if (img is not null)
            {
                img = ApplyAdaptivePalette(img, picNum) ?? RemapEgaKeyColours(img);
                img = PictureGamma ? ApplyWinFrotzGamma(img) : img;   // Bug #130: WinFrotz shows Arthur's palette raw (pixel-compared), ZorkZero gamma-brightened
                if (_activeWindow == 0 && (_win0BgHex ?? GetEffectiveThemeColors().bg) is { Length: >= 7 } bgHex0) img = FlattenOnBackground(img, bgHex0);   // Bug #109: transparent pixels of inline icons would show the unpainted terminal default (204) under the sixel
                if (IoTrace.Enabled) IoTrace.Log($"DrawPicture pic={picNum} decoded {img.Width}x{img.Height}px");
                // Shogun: top-anchored window-0 picture (x>0, y=0) sits beside the text; the sixel leaves the real cursor
                // at the bottom, so remember where the text cursor was and put it back after rendering.
                var topAnchoredDraw = _activeWindow == 0 && x > 0 && y == 0;
                if (topAnchoredDraw && !_isReplayingWindow7) _marginPicture = (picNum, pngData, x, y); if (topAnchoredDraw && IoTrace.Enabled) IoTrace.Log($"MarginPicture pic={picNum} x={x} y={y} win0origin={GetWindowOrigin(0)} fpw={FontPixelWidth}");
                var preDrawCur = topAnchoredDraw ? (Left: IoTrace.SafeCursorLeft(), Top: IoTrace.SafeCursorTop()) : (Left: -1, Top: -1);
                var (targetCol, targetRow) = PositionCursor(x, y);
                var scaled = ApplyPictureScale(img);
                if (topAnchoredDraw && !_isReplayingWindow7) { _marginPicTop = targetRow; _marginPicBottom = targetRow + (scaled.Height + FontPixelHeight - 1) / FontPixelHeight - 1; _marginPicCol = targetCol; _marginPicEnd = targetCol + (scaled.Width + FontPixelWidth - 1) / FontPixelWidth; }
                // Bug #121: frame pieces (windows 1/7) keep their sub-cell pixel position: x/y were floored to whole cells (pillar y=118 -> row 5 = 100px, 17px too high vs WinFrotz). Pad transparent px top/left instead.
                // Bug #123: windows 2-7 were quantised to whole cells INDEPENDENTLY (banner hole vs room picture, up to 1 cell off each way -> grey gap left of the Arthur room picture). Use the absolute device-pixel position (window origin + x/y), floor to a cell and pad the remainder as transparent px so relative placement is pixel-exact.
                if (_activeWindow is >= 2 and <= 7 && x > 0 && y > 0 && _layout is not null && Array.Find(_layout, w => w.Window == _activeWindow) is { } lw)
                {
                    int ax = (lw.X - 1) + (x - 1), ay = (lw.Y - 1) + (y - 1);
                    var (c2, r2) = ClampToBuffer(ax / FontPixelWidth, EffectiveScreenTopRow() + ay / FontPixelHeight);
                    scaled = PadTopLeft(scaled, Math.Max(0, ax - c2 * FontPixelWidth), Math.Max(0, ay - (r2 - EffectiveScreenTopRow()) * FontPixelHeight));
                    targetCol = c2; targetRow = r2;
                }
                else if (_activeWindow is 1 && x > 0 && y > 0) scaled = PadTopLeft(scaled, Math.Max(0, (x - 1) - targetCol * FontPixelWidth), Math.Max(0, (y - 1) - targetRow * FontPixelHeight));
                // Bug #52: update THIS window's own persistent buffer, then
                // ask ComposeAndRender whether any OTHER region currently
                // overlaps it on screen -- if so, the two (or more) get
                // merged into one image before anything is actually sent to
                // the terminal, instead of each window's Sixel/half-block
                // output independently overwriting the other's screen cells.
                // Bug #78: UpdateWindowBuffer's return value identifies the
                // SPECIFIC region just touched (a window can hold several),
                // which ComposeAndRender needs to pick the right trigger.
                if (_activeWindow == 0 && _win0Sealed) { _windowBuffers.Remove(0); _win0Sealed = false; }
                var wb = UpdateWindowBuffer(_activeWindow, targetCol, targetRow, img, scaled);
                var composed = img; var col = targetCol; var row = targetRow;
                if (_activeWindow is 1 or 7)
                {
                    if (_pendingWin7Wb is not null && (_pendingWin != _activeWindow || !PicBuffersOverlap(_pendingWin7Wb, wb))) FlushPendingWin7();
                    _pendingWin = _activeWindow;
                    _pendingWin7Wb = wb;
                }
                else
                {
                    _pendingWin7Wb = null;
                    (composed, col, row) = ComposeAndRender(_activeWindow, wb);
                    if (ShouldUseSixel()) RenderSixel(composed, col, row);
                    else RenderHalfBlock(composed, col, row);
                }
                // Bug #82: a picture composite is fully opaque pixel content
                // and always visually wins over text characters previously
                // written to the same screen cells -- redraw any tracked
                // window-1 status text now that the picture is on screen, so
                // a later-drawn layer (e.g. one of the compass's 9 stacked
                // PNGs) never silently erases it again.
                RedrawWindow1Text();
                if (topAnchoredDraw && preDrawCur.Top >= 0) Console.Write($"\x1b[{preDrawCur.Top + 1};{preDrawCur.Left + 1}H");
                // Bug #60 (+ follow-up): for window 0 (the scrolling body-text
                // window) only, set up side-flow so the NEXT text printed lands
                // beside this picture instead of below it. RenderSixel/
                // RenderHalfBlock above already positioned the cursor at
                // (0, row+rowsOccupied) -- i.e. BELOW the image -- using
                // whatever row-count THEY actually used (which may differ from a
                // naive composed.Height/16 guess if RenderSixel had to downscale
                // to fit the terminal's pixel budget). Reading that ACTUAL
                // resulting position back via IoTrace.SafeCursorTop() and moving
                // RELATIVE to it (rather than independently recomputing an
                // absolute row) keeps this consistent with the terminal's real
                // scroll state. An earlier version of this fix computed an
                // absolute (col,row) instead; that drifted from the terminal's
                // actual scroll position once side-flow kept the cursor from
                // advancing as far as plain sequential printing would have,
                // causing a SECOND picture's "row 0" to land on the SAME
                // physical screen rows as a FIRST picture's still-visible
                // side-flow text -- visible as two unrelated sentences
                // overlapping on one physical line.
                if (_activeWindow == 0)
                {
                    // Bug #113: icon merged with window-7 frame layers -> composed is a union (e.g. 960x600); use the icon's own size/position
                    var isUnion = composed.Width > scaled.Width || composed.Height > scaled.Height;
                    var cellWidth   = Math.Max(1, ((isUnion ? scaled.Width : composed.Width) + FontPixelWidth - 1) / FontPixelWidth);
                    var rowAfter    = IoTrace.SafeCursorTop();
                    var useSixelRows = !isUnion && ShouldUseSixel() && _lastPicRows > 0;
                    var rowsOccupied = useSixelRows ? _lastPicRows : isUnion ? Math.Max(1, (scaled.Height + FontPixelHeight - 1) / FontPixelHeight) : Math.Max(1, rowAfter - row);
                    if (useSixelRows) row = _lastPicTopRow; // Bug #94: row after scroll
                    else if (isUnion) { row = targetRow; col = targetCol; }
                    _maxWin0Row = Math.Max(_maxWin0Row, (useSixelRows || isUnion) ? row + rowsOccupied - 1 : rowAfter - 1); _textSincePicture = false;
                    // Bug #77 (last gap): PositionCursor already painted the
                    // picture''s FIRST row left of it before the picture was
                    // rendered -- but a multi-row picture (e.g. pic=216, the
                    // small room icon) occupies rowsOccupied rows, and rows
                    // 2..rowsOccupied were never separately visited by
                    // anything that paints, since the picture itself covers
                    // their picture-column range and nothing else moves the
                    // cursor through them. Painting now, AFTER the picture is
                    // already on screen, is safe as long as it''s bounded to
                    // col..edge (this picture''s own columns), never touching
                    // startCol..col where the picture pixels actually sit.
                    if (rowsOccupied > 1 && !_overlayDraw && !_isReplayingWindow7)
                        PaintWindow0Rows(row + 1, row + rowsOccupied - 1, GetWindowRawOriginCol(0), col);
                    var sideFlowCol = col + cellWidth;
                    // Only flow text beside the picture if that leaves a reasonably
                    // usable column count -- a near-full-width banner/title image
                    // (e.g. the "ZORK ZERO" title screen) should keep stacking text
                    // below it as before, not squeeze it into a sliver.
                    if (ScreenWidth - sideFlowCol >= 20)
                    {
                        _sideFlowColStart = sideFlowCol;
                        _sideFlowRowStart = row;
                        _sideFlowRowEnd   = row + rowsOccupied - 1;
                        _sideFlowLinesLeft = rowsOccupied;
                        Console.Write($"\x1b[{row + 1};{sideFlowCol + 1}H");
                        Console.Out.Flush();
                        try { Console.SetCursorPosition(sideFlowCol, row); } catch { }
                        if (IoTrace.Enabled) IoTrace.Log($"SideFlow set row={row} sideCol={sideFlowCol} rowsOcc={rowsOccupied} realNow={IoTrace.Cursor()} lastPicTop={_lastPicTopRow} lastPicRows={_lastPicRows}");
                        _column = 0;
                    }
                    else
                    {
                        _sideFlowColStart = -1;
                    }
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
    private (int col, int row) PositionCursor(int x, int y)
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
        var jumpFromRow = _activeWindow == 0 ? IoTrace.SafeCursorTop() : -1;
        try
        {
            // Per spec: a value of 0 for x or y means "use the CURRENT cursor
            // coordinate on that axis", independently per axis — not "jump to
            // the window's absolute origin". This matters most for window 0
            // (the scrolling text window): icons drawn inline with the current
            // text flow always omit y/x (decoded as 0 by Op_DrawPicture), and
            // by the time they're drawn the window's literal top-left has long
            // since scrolled out of view (see Bug #40).
            // Bug #64: draw_picture's x/y share the SAME device-pixel-equivalent
            // "units" as set_cursor's row/col and window geometry (Standard 8.4.2
            // describes ONE unit system, declared via the header's font_width/
            // font_height -- it is not specific to text). PROOF: Bug #63 made
            // picture_data report device-scaled sizes, and Zork Zero's own code
            // immediately started computing the right pillar's x as "bannerWidth
            // (now device-scaled, 960) - pillarWidth (now device-scaled, 111)" =
            // 850 -- a value that only makes sense as device pixels (850 /
            // FontPixelWidth =~ column 106, matching where the pillar graphic is
            // actually observed on screen). The OLD PicCellScale model here
            // additionally multiplied by the Reso ratio (Console.WindowWidth /
            // resoW), which was appropriate for the small HARDCODED constants
            // (x=1) games also send, but sent a genuinely device-scaled value like
            // 850 to column ~319 -- off the right edge of a 120-column screen.
            // Converting exactly like SetCursor does (divide by FontPixelWidth/
            // Height, not by the Reso ratio) handles both cases correctly, since
            // the hardcoded constants are small enough that either formula lands
            // near column/row 0 anyway.
            // Bug #103: Bild-X rundet auf die naechste Zelle (x=850 -> Spalte 85 statt 84): rechte Saeule buendig mit Banner-Aussenkante
            var sxv = x == 0 ? 0 : Math.Max(1, (int)Math.Round((x - 1) / (double)FontPixelWidth, MidpointRounding.AwayFromZero) + 1);
            // Shogun: explicit x with y=0 in window 0 = side picture at the cursor row (Frotz z_draw_picture: y 0 -> y_cursor;
            // Anjiro harbour is drawn after the game made room with blank lines, not at the window top).
            var topAnchored = _activeWindow == 0 && x > 0 && y == 0;
            var syv = y == 0 ? 0 : Math.Max(1, (y - 1) / FontPixelHeight + 1);
            var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
            var targetCol = sxv == 0 ? IoTrace.SafeCursorLeft() : Math.Max(0, colOrigin + sxv - 1);
            // Shogun: a top-anchored side picture sits at window X + x in device px; the left margin (text only) and the double ceil/round
            // in colOrigin + sxv pushed it 1-2 cells right, over the right pillar. Place it from the exact pixel position instead.
            if (topAnchored && _layout is not null && Array.Find(_layout, lw => lw.Window == _activeWindow) is { } twin)
                targetCol = Math.Max(0, (int)Math.Round(((twin.X - 1) + (x - 1)) / (double)FontPixelWidth, MidpointRounding.AwayFromZero));
            var targetRow = syv == 0 ? IoTrace.SafeCursorTop()  : Math.Max(0, EffectiveScreenTopRow() + rowOrigin + syv - 1);
            // Bug #60 follow-up: a nonzero y for window 0 targets the LIVE
            // "top of visible screen" (EffectiveScreenTopRow), which stays put
            // until the terminal has actually scrolled. Side-flow (text beside
            // a picture instead of stacked below it) deliberately uses LESS
            // vertical space per picture+paragraph, so a SECOND window-0
            // picture using the same y=1 convention can now target that same
            // still-unscrolled top row while the FIRST picture's side-flow
            // text is still sitting right there -- overwriting it (visible as
            // two unrelated sentences merged on one physical row). Never let a
            // window-0 picture target a row that's still within an ACTIVE
            // side-flow region; advance to just past it instead so a later
            // picture can never stomp on still-relevant side-flow text.
            if (_activeWindow == 0 && _textSincePicture && !topAnchored)
                targetRow = ClampTargetRowPastHighWaterMark(targetRow, _maxWin0Row);
            (targetCol, targetRow) = ClampToBuffer(targetCol, targetRow);
            if (IoTrace.Enabled) IoTrace.Log($"PositionCursor win={_activeWindow} x={x} y={y} scaled=({sxv},{syv}) origin=({rowOrigin},{colOrigin}) -> target=({targetCol},{targetRow}) realBefore={IoTrace.Cursor()} maxRow={_maxWin0Row}");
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
            // with no Win32 channel interference. The resolved target is
            // RETURNED (rather than stashed in an instance field) so the
            // caller can pass it on — e.g. to UpdateWindowBuffer/RenderSixel,
            // or to ComposeOverlapping's union position if another window's
            // buffer overlaps this one (Bug #52).
            Console.Write($"\x1b[{targetRow + 1};{targetCol + 1}H");
            // Bug #77: same background-painting gap as SetCursor/SetWindow --
            // DrawPicture''s own PositionCursor call is a FOURTH place the
            // cursor can jump to a window-0 row without going through
            // AfterLineBreak, e.g. the small room icon (pic=216) drawn right
            // after the "Banquet Hall" heading. Painting BEFORE the picture
            // itself is rendered (by the caller, right after this returns) is
            // safe -- whatever picture pixels land on top simply overwrite
            // the flat background colour painted here, same as painting the
            // background of a fresh text row before any text is written to it.
            if (_activeWindow == 0 && syv != 0 && targetRow > jumpFromRow && !topAnchored)   // Shogun: the replay of the top-anchored side picture (cursor then in window 7 at row 0) blanked the first text row (row 2) from the window origin on
                PaintWindow0Rows(Math.Max(jumpFromRow, EffectiveScreenTopRow() + rowOrigin), targetRow, GetWindowRawOriginCol(0));
            // Do NOT call Console.SetCursorPosition here — see above.
            return (targetCol, targetRow);
        }
        catch (Exception ex)
        {
            if (IoTrace.Enabled) IoTrace.Log($"PositionCursor EXCEPTION {ex.Message}");
            return (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
        }
    }

    /// <summary>
    /// Alpha-composites <paramref name="scaledLayer"/> into the persistent
    /// buffer for <paramref name="window"/> AT (<paramref name="col"/>,
    /// <paramref name="row"/>) (see the _windowBuffers field doc comment /
    /// Bug #52), using the same "src over dst" blending PIL's alpha_composite
    /// uses. A size mismatch at that exact (col,row), or the very first draw
    /// at that (col,row), starts a FRESH, fully-transparent buffer for THAT
    /// region — identical reset heuristic to the pre-Bug-#52 single shared
    /// buffer (Bug #45/#47), and still what makes Zork Zero's 9-layer
    /// compass icon accumulate correctly within window 1.
    ///
    /// Bug #78: for every window EXCEPT window 0, a (col,row) that DIFFERS
    /// from an existing region no longer discards it — it is simply kept
    /// alongside as an ADDITIONAL, concurrent region for that window (see
    /// _windowBuffers' doc comment for why: Zork Zero's window 7 needs its
    /// banner and both pillars to all stay available at once for
    /// ComposeAndRender's cross-window overlap check). Window 0 (the
    /// scrolling body-text window) keeps the ORIGINAL pre-#78 behaviour
    /// UNCHANGED — a new (col,row) still REPLACES whatever was there, same
    /// as before — for two reasons: (1) a later room's icon must still
    /// replace, not blend with, an earlier room's icon at a reused screen
    /// position, and (2) window 0 can draw at a genuinely new (col,row) many
    /// times over a long session as text scrolls, so retaining every one of
    /// them here (as the other windows now do) would grow unbounded — the
    /// exact same reasoning _window7History's own doc comment gives for not
    /// covering window 0 either.
    /// </summary>
    private static Skald.Sound.PngDecoder.PngImage PadTopLeft(Skald.Sound.PngDecoder.PngImage src, int offX, int offY)
    {
        if (offX <= 0 && offY <= 0) return src;
        var w = src.Width + offX; var h = src.Height + offY;
        var px = new byte[w * h * 4];
        for (var yy = 0; yy < src.Height; yy++)
            Buffer.BlockCopy(src.Pixels, yy * src.Width * 4, px, ((yy + offY) * w + offX) * 4, src.Width * 4);
        return new Skald.Sound.PngDecoder.PngImage(w, h, px);
    }

    private WindowPictureBuffer UpdateWindowBuffer(
        int window, int col, int row,
        Skald.Sound.PngDecoder.PngImage nativeLayer, Skald.Sound.PngDecoder.PngImage scaledLayer)
    {
        if (!_windowBuffers.TryGetValue(window, out var regions))
        {
            regions = new List<WindowPictureBuffer>();
            _windowBuffers[window] = regions;
        }

        var wb = window == 0
            ? (regions.Count > 0 ? regions[0] : null)
            : regions.Find(b => b.Col == col && b.Row == row);

        var needsFresh = wb is null ||
            wb.Merged.Width != scaledLayer.Width || wb.Merged.Height != scaledLayer.Height ||
            (window == 0 && (wb.Col != col || wb.Row != row));

        if (needsFresh)
        {
            if (window == 0) regions.Clear();
            else if (wb is not null) regions.Remove(wb);   // same (col,row), different size -- replace in place, don't leak
            wb = new WindowPictureBuffer
            {
                Col = col,
                Row = row,
                Merged = new Skald.Sound.PngDecoder.PngImage(
                    scaledLayer.Width, scaledLayer.Height, new byte[scaledLayer.Width * scaledLayer.Height * 4]),
            };
            regions.Add(wb);
            if (IoTrace.Enabled) IoTrace.Log($"WindowBuffer win={window} NEW key=({col},{row}) {scaledLayer.Width}x{scaledLayer.Height}px");
        }

        wb!.Merged = Skald.Sound.ImageCompositor.Over(scaledLayer, wb.Merged);
        wb.NativeLayers.Add(nativeLayer);
        // Replay keeps the stacking order: a repainted banner (window 7) must stay below the compass of window 1 drawn after it.
        if (!(_isReplayingWindow7 && !needsFresh)) wb.Seq = ++_drawSeq;
        if (IoTrace.Enabled) IoTrace.Log($"WindowBuffer win={window} merged key=({col},{row}) {wb.Merged.Width}x{wb.Merged.Height}px seq={wb.Seq}");
        return wb;
    }

    /// <summary>
    /// Builds the Skald.Sound.ImageCompositor.WindowLayer list from the
    /// current _windowBuffers (Bug #78: now potentially SEVERAL regions per
    /// window, flattened into one flat layer list) and delegates to
    /// ComposeOverlapping (Bug #52) to find and merge any OTHER region whose
    /// picture currently overlaps <paramref name="trigger"/> on screen.
    /// Returns the merged image plus its top-left screen-cell position,
    /// ready to render as-is — when nothing overlaps (the common case), this
    /// is just the trigger's own buffer, identical to what CompositeLayer
    /// returned before Bug #52.
    ///
    /// Bug #78: takes the specific <see cref="WindowPictureBuffer"/> just
    /// returned by <see cref="UpdateWindowBuffer"/> (rather than only a
    /// window number) so ComposeOverlapping can identify the correct trigger
    /// REGION even when <paramref name="triggerWindow"/> now has several
    /// concurrently-held ones (see ComposeOverlapping's own Bug #78 doc
    /// comment for the full background).
    /// </summary>
    private (Skald.Sound.PngDecoder.PngImage Image, int Col, int Row) ComposeAndRender(int triggerWindow, WindowPictureBuffer trigger)
    {
        var layers = new List<Skald.Sound.ImageCompositor.WindowLayer>();
        foreach (var (w, regions) in _windowBuffers)
            foreach (var wb in regions)
                if (w != 0 || triggerWindow == 0 || !_win0Sealed)
                    // Shogun: the side picture (window 0, replayed after the text) must lie BELOW the pillars/banner of window 7, otherwise its left/right edge paints over the pillar.
                    layers.Add(new Skald.Sound.ImageCompositor.WindowLayer(w, wb.Col, wb.Row, wb.Merged, w == 0 && _marginPicture is not null ? wb.Seq - 1_000_000_000L : wb.Seq));

        var result = Skald.Sound.ImageCompositor.ComposeOverlapping(layers, triggerWindow, trigger.Col, trigger.Row, FontPixelWidth, FontPixelHeight);
        if (IoTrace.Enabled && layers.Count > 1)
            IoTrace.Log($"ComposeAndRender trigger=win{triggerWindow} key=({trigger.Col},{trigger.Row}) layers={layers.Count} -> union=({result.Col},{result.Row}) {result.Image.Width}x{result.Image.Height}px");
        return result;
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
        // Optional pixel-art scaler (config graphics.scaler / --scaler, SharpScaler): one pass with the largest fitting integer
        // factor, then nearest for the remainder. Some scalers blend edges, so the colour set can grow (Sixel quantises later).
        var cur = Skald.Sound.PictureScaler.Apply(img, _config.Graphics.Scaler, newW, newH);
        return cur.Width == newW && cur.Height == newH ? cur : Resize(cur, newW, newH);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COORD { public short X; public short Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CONSOLE_FONT_INFO_EX
    {
        public uint cbSize;
        public uint nFont;
        public COORD dwFontSize;
        public int FontFamily;
        public int FontWeight;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FaceName;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetCurrentConsoleFontEx(IntPtr hConsoleOutput, bool bMaximumWindow, ref CONSOLE_FONT_INFO_EX lpConsoleCurrentFontEx);

    private const int STD_OUTPUT_HANDLE = -11;
    private static (double col, double row)? _cachedRealFontPx;

    private static (double col, double row)? QueryCellSizeViaXtwinops()
    {
        try
        {
            if (Console.IsOutputRedirected || Console.IsInputRedirected) return null;
            Console.Out.Write("\x1b[16t"); Console.Out.Flush();
            var sb = new System.Text.StringBuilder();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 500)
            {
                if (Console.KeyAvailable)
                {
                    var ch = Console.ReadKey(true).KeyChar;
                    sb.Append(ch);
                    if (ch == 't') break;
                }
                else Thread.Sleep(5);
            }
            var m = System.Text.RegularExpressions.Regex.Match(sb.ToString(), @"\x1b\[6;(\d+);(\d+)t");
            if (m.Success && int.Parse(m.Groups[1].Value) > 0 && int.Parse(m.Groups[2].Value) > 0)
                return (int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value));
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Bug #72: the REAL pixel size of one console character cell, queried
    /// directly from Windows via GetCurrentConsoleFontEx instead of guessed.
    /// Replaces Bug #71's hardcoded 19.0 real-row-height estimate, which was
    /// measured from one specific terminal window (mine, during that
    /// session) and overcorrected images the other way in a different
    /// terminal/font setup (Alexander's own interactive session, third
    /// WinFrotz feedback round). Cached for the process's lifetime -- the
    /// font size does not change mid-session, and GetCurrentConsoleFontEx is
    /// a real syscall not worth repeating per picture. Falls back to a
    /// reasonable typical-monospace-font estimate (9x19) ONLY if the API
    /// call itself fails (e.g. output redirected to something without a
    /// real console font) -- Console.IsOutputRedirected sessions never reach
    /// RenderSixel in the first place, so this fallback is a last resort,
    /// not the normal path.
    /// </summary>
    private static (double col, double row) GetRealFontPixelSize()
    {
        if (_cachedRealFontPx.HasValue) return _cachedRealFontPx.Value;
        try
        {
            var handle = GetStdHandle(STD_OUTPUT_HANDLE);
            var info = new CONSOLE_FONT_INFO_EX();
            info.cbSize = (uint)Marshal.SizeOf<CONSOLE_FONT_INFO_EX>();
            if (handle != IntPtr.Zero && GetCurrentConsoleFontEx(handle, false, ref info)
                && info.dwFontSize.X > 0 && info.dwFontSize.Y > 0)
            {
                _cachedRealFontPx = (info.dwFontSize.X, info.dwFontSize.Y);
                if (IoTrace.Enabled) IoTrace.Log($"GetRealFontPixelSize: real console font = {info.dwFontSize.X}x{info.dwFontSize.Y}px (queried via GetCurrentConsoleFontEx)");
                return _cachedRealFontPx.Value;
            }
            if (IoTrace.Enabled) IoTrace.Log("GetRealFontPixelSize: GetCurrentConsoleFontEx returned no usable font size, using fallback 9x19");
        }
        catch (Exception ex)
        {
            if (IoTrace.Enabled) IoTrace.Log($"GetRealFontPixelSize: GetCurrentConsoleFontEx threw {ex.GetType().Name}, using fallback 9x19");
        }
        // Windows Terminal (ConPTY): GetCurrentConsoleFontEx liefert nichts -> XTWINOPS 16 t
        // (Zellgroesse in px) abfragen. Verifiziert: WT antwortet ESC[6;20;10t (Hoehe;Breite).
        var xt = QueryCellSizeViaXtwinops();
        if (xt.HasValue)
        {
            _cachedRealFontPx = xt.Value;
            if (IoTrace.Enabled) IoTrace.Log($"GetRealFontPixelSize: cell = {xt.Value.col}x{xt.Value.row}px (queried via CSI 16 t)");
            return _cachedRealFontPx.Value;
        }
        _cachedRealFontPx = (9.0, 19.0);
        return _cachedRealFontPx.Value;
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
    /// Bug #81 (Saeulenschaft-"Ring"-Artefakte, CLAUDE.md 0.3): several Blorb
    /// assets (confirmed for the banquet-hall pillars, pic=497/498) use
    /// classic MCGA-era ORDERED ROW DITHERING -- two alternating solid colours,
    /// one per source row -- to simulate a smooth shading gradient at native
    /// resolution. <see cref="Resize"/>'s point-sampling nearest-neighbour
    /// preserves crisp edges correctly, but for a 2-row alternating pattern it
    /// duplicates/drops individual source rows unevenly at any non-integer
    /// scale factor -- confirmed by replicating this exact pipeline in Python
    /// against the real pic=497 bytes: RenderSixel's real-font-pixel stretch
    /// (~2.3-2.4x, the dominant factor -- the milder ApplyPictureScale stage
    /// alone showed next to no effect) produced 83 runs of 3+ IDENTICAL
    /// consecutive output rows where the source alternates every row, i.e. a
    /// periodic sequence of anomalously THICK single-colour bands breaking up
    /// the intended fine dither -- exactly the reported "extra collar/ring"
    /// appearance, recurring with a beat-frequency period around every 14
    /// rows. Bilinear interpolation of the SAME pipeline produced ZERO such
    /// runs (smoothly-varying colour values instead), confirmed both
    /// numerically and as the standard fix for scaling dithered/gradient
    /// source images (nearest-neighbour is well known to alias ordered-dither
    /// patterns into visible banding; area/bilinear resampling reconstructs
    /// the intended smooth gradient instead). Only RenderSixel's stretch
    /// switches to this -- ApplyPictureScale (native Blorb pixel art -> our
    /// logical 8px/cell convention) keeps the existing nearest-neighbour
    /// Resize, both because that stage showed negligible anomaly on its own
    /// and to avoid changing the pixel dimensions/positions several other
    /// fixes (Bug #63/#64 in particular) already depend on being computed
    /// from that stage's exact output size.
    /// </summary>
    /// <summary>
    /// WinFrotz comparison: Zork Zero's overlay/icon PNGs (compass layers, room icons) use raw EGA
    /// palette entries as KEY colours, which WinFrotz does not paint literally: light gray
    /// (170,170,170) is transparent, olive/magenta become the banner's medium brown, cyan its
    /// tan; the tiny red 10x7 pic=481 marker is not visible at all. Exact-match only, so images
    /// without these EGA colours (banner, pillars, crest) are unaffected.
    /// </summary>
    private readonly uint[] _screenPalette = new uint[16];
    private IReadOnlySet<int> _adaptive = new HashSet<int>();

    public void SetAdaptivePictures(IReadOnlySet<int> pictures)
    {
        _adaptive = pictures;
        Array.Clear(_screenPalette);
        if (IoTrace.Enabled) IoTrace.Log($"SetAdaptivePictures count={pictures.Count}");
    }

    /// <summary>
    /// WinFrotz (FrotzGfx): indexed pictures write their palette into one shared 16-entry screen palette
    /// when drawn; APal-listed ("adaptive") pictures have no palette of their own and are painted with
    /// that shared palette. Returns null when not applicable (no APal / not an indexed PNG).
    /// </summary>
    private Skald.Sound.PngDecoder.PngImage? ApplyAdaptivePalette(Skald.Sound.PngDecoder.PngImage img, int picNum)
    {
        if (img.Indices is null || img.Palette is null) return null;
        // Stories without an APal chunk (Shogun): every indexed picture still writes the shared palette when
        // drawn; only replays of window-7 frame pieces (border ornaments) are painted with the CURRENT shared
        // palette (WinFrotz: gold in the menu, blue once the storm picture has loaded its palette).
        var noApal = _adaptive.Count == 0;
        if (noApal && !_isReplayingWindow7)
        {
            var nw = Math.Min(16, img.Palette.Length / 3);
            for (var i = 0; i < nw; i++)
            {
                var nc = (uint)((img.Palette[i * 3] << 16) | (img.Palette[i * 3 + 1] << 8) | img.Palette[i * 3 + 2]);
                if (_screenPalette[i] != nc && _window7History.Count is > 0 and <= 4) _paletteDirty = true;
                _screenPalette[i] = nc;
            }
            if (IoTrace.Enabled) IoTrace.Log($"ScreenPalette(noApal) set by pic={picNum} idx2={_screenPalette[2]:X6} idx3={_screenPalette[3]:X6}");
            return null;
        }
        if (!noApal && !_adaptive.Contains(picNum))
        {
            var n = Math.Min(16, img.Palette.Length / 3);
            for (var i = 0; i < n; i++)
            {
                var nc = (uint)((img.Palette[i * 3] << 16) | (img.Palette[i * 3 + 1] << 8) | img.Palette[i * 3 + 2]);
                if (_screenPalette[i] != nc && _window7History.Count is > 0 and <= 4) _paletteDirty = true;   // Bug #124: WinFrotz repaints adaptive pictures (banner) when the shared palette changes
                _screenPalette[i] = nc;
            }
            if (IoTrace.Enabled) IoTrace.Log($"ScreenPalette set by pic={picNum} idx6={_screenPalette[6]:X6} idx7={_screenPalette[7]:X6}");
            return img;
        }
        var p = new byte[img.Pixels.Length];
        for (var i = 0; i < img.Indices.Length; i++)
        {
            if (img.Pixels[i * 4 + 3] == 0) continue;
            var c = _screenPalette[img.Indices[i] & 15];
            p[i * 4] = (byte)(c >> 16); p[i * 4 + 1] = (byte)(c >> 8); p[i * 4 + 2] = (byte)c; p[i * 4 + 3] = 255;
        }
        if (IoTrace.Enabled) IoTrace.Log($"AdaptivePicture pic={picNum} idx6={_screenPalette[6]:X6}");
        return new Skald.Sound.PngDecoder.PngImage(img.Width, img.Height, p);
    }

    private static Skald.Sound.PngDecoder.PngImage RemapEgaKeyColours(Skald.Sound.PngDecoder.PngImage img)
    {
        var p = (byte[])img.Pixels.Clone();
        var isMarker = img.Width == 10 && img.Height == 7;
        var isRoomIcon = img.Width <= 32 && img.Height <= 32 && !isMarker;
        var isCompass = img.Width == 45 && img.Height == 40;   // gray = dark maroon there (petals, letters); icons keep gray
        for (var i = 0; i < p.Length; i += 4)
        {
            if (p[i + 3] == 0) continue;
            byte r = p[i], g = p[i + 1], b = p[i + 2];
            if (r == 170 && g == 170 && b == 170) { if (isCompass || isMarker) { p[i] = 68; p[i + 1] = 0; p[i + 2] = 0; } else if (isRoomIcon) p[i + 3] = 0; }   // Bug #109: gray interior of room icons is transparent in WinFrotz (plain game bg)
            else if (r == 170 && g == 0 && b == 0 && isMarker) p[i + 3] = 0;
            else if ((r == 170 && g == 170 && b == 0) || (r == 170 && g == 0 && b == 170)) { if (isRoomIcon) { p[i] = 102; p[i + 1] = 34; p[i + 2] = 0; } else { p[i] = 136; p[i + 1] = 68; p[i + 2] = 34; } }   // Bug #109: room icons (21x21) are dark brown 102,34,0 in WinFrotz, not medium brown
            else if (r == 0 && g == 170 && b == 170) { p[i] = 204; p[i + 1] = 136; p[i + 2] = 102; }
        }
        return new Skald.Sound.PngDecoder.PngImage(img.Width, img.Height, p);
    }

    private static Skald.Sound.PngDecoder.PngImage FlattenOnBackground(Skald.Sound.PngDecoder.PngImage im, string hex)
    {
        var rgb = Convert.ToInt32(hex.TrimStart('#'), 16);
        byte br = (byte)(rgb >> 16), bg = (byte)(rgb >> 8), bb = (byte)rgb;
        var p = (byte[])im.Pixels.Clone();
        for (var i = 0; i + 3 < p.Length; i += 4)
        {
            if (p[i + 3] >= 128) { p[i + 3] = 255; continue; }
            p[i] = br; p[i + 1] = bg; p[i + 2] = bb; p[i + 3] = 255;
        }
        return new Skald.Sound.PngDecoder.PngImage(im.Width, im.Height, p);
    }

    private static bool HasFewColours(Skald.Sound.PngDecoder.PngImage im, int max)
    {
        var set = new HashSet<int>(); var p = im.Pixels;
        for (var i = 0; i + 3 < p.Length; i += 4) { if (p[i + 3] == 0) continue; set.Add((p[i] << 16) | (p[i + 1] << 8) | p[i + 2]); if (set.Count > max) return false; }
        return true;
    }

    private static Skald.Sound.PngDecoder.PngImage ResizeBilinear(Skald.Sound.PngDecoder.PngImage img, int newW, int newH)
    {
        if (newW == img.Width && newH == img.Height) return img;
        var pixels = new byte[newW * newH * 4];
        var scaleX = (double)img.Width  / newW;
        var scaleY = (double)img.Height / newH;
        for (var y = 0; y < newH; y++)
        {
            var srcYf = (y + 0.5) * scaleY - 0.5;
            var y0 = (int)Math.Floor(srcYf);
            var fy = srcYf - y0;
            var y0c = Math.Clamp(y0, 0, img.Height - 1);
            var y1c = Math.Clamp(y0 + 1, 0, img.Height - 1);
            for (var x = 0; x < newW; x++)
            {
                var srcXf = (x + 0.5) * scaleX - 0.5;
                var x0 = (int)Math.Floor(srcXf);
                var fx = srcXf - x0;
                var x0c = Math.Clamp(x0, 0, img.Width - 1);
                var x1c = Math.Clamp(x0 + 1, 0, img.Width - 1);

                var (r00, g00, b00, a00) = img.GetPixel(x0c, y0c);
                var (r10, g10, b10, a10) = img.GetPixel(x1c, y0c);
                var (r01, g01, b01, a01) = img.GetPixel(x0c, y1c);
                var (r11, g11, b11, a11) = img.GetPixel(x1c, y1c);

                double Lerp(double v00, double v10, double v01, double v11)
                {
                    var top = v00 * (1 - fx) + v10 * fx;
                    var bot = v01 * (1 - fx) + v11 * fx;
                    return top * (1 - fy) + bot * fy;
                }

                var dst = (y * newW + x) * 4;
                pixels[dst]     = (byte)Math.Round(Math.Clamp(Lerp(r00, r10, r01, r11), 0, 255));
                pixels[dst + 1] = (byte)Math.Round(Math.Clamp(Lerp(g00, g10, g01, g11), 0, 255));
                pixels[dst + 2] = (byte)Math.Round(Math.Clamp(Lerp(b00, b10, b01, b11), 0, 255));
                pixels[dst + 3] = (byte)Math.Round(Math.Clamp(Lerp(a00, a10, a01, a11), 0, 255));
            }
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
    /// Renders a PngImage as a DEC Sixel escape sequence via Skald.Sound.SixelEncoder,
    /// starting at the given screen cell (<paramref name="startCol"/>, <paramref name="startRow"/>)
    /// -- explicit rather than implicit (Bug #52): the image passed in may be
    /// a cross-window ComposeAndRender union, whose top-left can differ from
    /// wherever THIS call's own picture would have positioned alone, so this
    /// method writes its own authoritative CUP rather than trusting a
    /// previous PositionCursor call to have already placed the cursor
    /// correctly. The image is downscaled first so the escape sequence stays
    /// a reasonable size and the picture fits the visible terminal area
    /// (approximated from the character-cell window size, assuming a
    /// roughly 8×16px monospace font).
    /// </summary>
    private static readonly byte[] GammaLut = BuildGammaLut(0.822);

    private static byte[] BuildGammaLut(double g)
    {
        var l = new byte[256];
        for (var i = 0; i < 256; i++) l[i] = (byte)Math.Clamp((int)Math.Round(255.0 * Math.Pow(i / 255.0, g)), 0, 255);
        return l;
    }

    /// <summary>WinFrotz-Referenz hellt die Blorb-Palette per Gamma ~0,82 auf (102,34,0 -> 120,49,0; per Pixelvergleich belegt).</summary>
    private static Skald.Sound.PngDecoder.PngImage ApplyWinFrotzGamma(Skald.Sound.PngDecoder.PngImage im)
    {
        var p = (byte[])im.Pixels.Clone();
        for (var i = 0; i + 3 < p.Length; i += 4) { p[i] = GammaLut[p[i]]; p[i + 1] = GammaLut[p[i + 1]]; p[i + 2] = GammaLut[p[i + 2]]; }
        return new Skald.Sound.PngDecoder.PngImage(im.Width, im.Height, p);
    }

    /// <summary>WinFrotz-Gamma (~0,82) auf Bilder anwenden. ZorkZero: ja (pixelbelegt); Arthur: nein (WinFrotz zeigt die Roh-Palette).</summary>
    public bool PictureGamma { get; set; } = true;

    /// <summary>Arthur: WinFrotz zeigt Textfenster weiss auf schwarz (ZorkZero: Spielgrau).</summary>
    public bool IsShogun { get; set; }
    public bool BlackWhiteTheme
    {
        get => _blackWhite;
        set
        {
            if (_blackWhite == value) return;
            _blackWhite = value;
            ReapplyDefaultTheme();
            var hex = GetEffectiveThemeColors().bg.TrimStart('#');
            if (!Console.IsOutputRedirected && hex.Length == 6) Console.Write($"\x1b]11;rgb:{hex[..2]}/{hex[2..4]}/{hex[4..]}\x1b\\");
        }
    }
    private bool _blackWhite;

    private string? _outsideFilledHex;
    private string? _win0BgHex;

    /// <summary>Fuellt den Konsolenbereich rechts der Spielbreite mit der Spiel-Hintergrundfarbe (WinFrotz hat keine Restflaeche).</summary>
    private void FillOutsideGameArea()
    {
        var hex = _win0BgHex ?? GetEffectiveThemeColors().bg;
        if (Console.IsOutputRedirected || string.IsNullOrEmpty(hex) || hex == _outsideFilledHex) return;
        var from = ScreenWidth; var total = Console.WindowWidth;
        if (from >= total || hex.Length < 7) return;
        try
        {
            var rgb = Convert.ToInt32(hex.TrimStart('#'), 16);
            var (sc, sr) = (Console.CursorLeft, Console.CursorTop);
            var sgr = $"\x1b[48;2;{(rgb >> 16) & 255};{(rgb >> 8) & 255};{rgb & 255}m";
            var top = Console.WindowTop;
            for (var row = 0; row < Console.WindowHeight; row++)
            {
                var w = total - from - (row == Console.WindowHeight - 1 ? 1 : 0);
                Console.SetCursorPosition(from, top + row);
                Console.Write(sgr + new string(' ', w) + "\x1b[0m");
            }
            Console.SetCursorPosition(sc, sr);
            _outsideFilledHex = hex;
        }
        catch { }
    }

    private void RenderSixel(Skald.Sound.PngDecoder.PngImage img, int startCol, int startRow)
    {
        FillOutsideGameArea();
        // Bug #125: transparent pixels (banner corners, sub-cell padding) showed the terminal default grey (204) instead of the game background (WinFrotz: theme bg).
        if (img.Height * 10 < Console.WindowHeight * FontPixelHeight * 6 && (_win0BgHex ?? GetEffectiveThemeColors().bg) is { Length: >= 7 } sbg) img = FlattenOnBackground(img, sbg);   // not for near-full-screen overlays (ZorkZero pillars sit OVER the text and must stay transparent)
        // R2-1 (WinFrotz-Vergleich Runde 2, Bug #69): this used to reserve an
        // extra 2 columns/rows of "safety margin" below the console's real
        // size before computing the downscale budget. Zork Zero's window-7
        // banner (pic=5, native 320x34 Reso units) is DELIBERATELY sized to
        // exactly fill the whole screen width -- after Reso scaling it comes
        // out to exactly Console.WindowWidth*FontPixelWidth device px. With
        // the -2 margin, maxPxWidth was 16px SMALLER than that (confirmed via
        // trace at WindowWidth=120: maxPxWidth=944 vs the banner's actual
        // 960px), just barely tripping the "too wide, downscale by 2" branch
        // below -- silently halving the banner to 480px wide and leaving the
        // right half of the top row with no banner image at all. The margin
        // bought no real safety here since ClampToBuffer (below and at every
        // other call site) already guards the CURSOR position against
        // running past the real buffer edge; it only hurt images that are
        // intentionally sized to use the full window.
        //
        // R2-3/R2-5 -- INVESTIGATED, NOT FIXED (tried and reverted): pictures
        // reaching this method are scaled into "device-pixel-equivalent"
        // units calibrated against the LOGICAL FontPixelWidth/Height (8/8)
        // convention used for cell positioning, not the terminal's REAL
        // rendered glyph size (measured here at roughly 19px/row, not 8) --
        // so images needing to span a specific fraction of the real window
        // (like the near-full-height pillars) come out visibly too short.
        // Tried stretching the image height by the measured ~19/8 ratio
        // right here before encoding; it did make the pillars taller and the
        // crest/room icons noticeably closer to square -- but it regressed
        // R2-6/R2-7: window 1's "Banquet Hall"/"Flatheadia" text is
        // positioned by SetCursor using the SAME logical 8px-row convention,
        // unaffected by this image-only stretch, so the now-taller banner
        // pushed/overlapped that text out of the visible area. Reverted --
        // fixing this properly needs the text positioning and the image
        // scaling brought into agreement together, not the image stretched
        // in isolation. See CLAUDE.md 0.2c point R2-3/R2-5 for the full
        // finding and next-step proposal.
        var maxCols = Math.Max(1, Console.WindowWidth  > 0 ? Console.WindowWidth  : 80);
        var maxRows = Math.Max(1, Console.WindowHeight > 0 ? Console.WindowHeight : 24);
        var maxPxWidth  = maxCols * FontPixelWidth;
        var maxPxHeight = maxRows * FontPixelHeight;
        var scale = Math.Max(1, Math.Max(
            (img.Width  + maxPxWidth  - 1) / maxPxWidth,
            (img.Height + maxPxHeight - 1) / maxPxHeight));

        var src = scale > 1 ? Downscale(img, scale) : img;
        CanvasPaint(src, startCol, startRow);

        // Bug #71 (R2-3/R2-5, WinFrotz-Vergleich Runde 2): `src` above is only
        // scaled against the LOGICAL FontPixelHeight=8 convention everything
        // else (cursor advancement, the downscale budget above) is calibrated
        // against -- not the terminal's REAL rendered glyph size. Encoding
        // `src` as-is makes an image come out visibly shorter than the number
        // of rows it's meant to occupy once the terminal actually draws it
        // (confirmed: Zork Zero's near-full-height pillar images stopped
        // around 40% down the screen). `rowsOccupied`/`colsOccupied` below are
        // computed from `src`'s UNSTRETCHED, logical dimensions -- cursor
        // advancement stays exactly as Bug #70 fixed it. Only `renderImg`,
        // used SOLELY for the actual Sixel bytes, gets stretched to
        // rowsOccupied/colsOccupied times the REAL font pixel size, so the
        // logical and visual sizes share those cell-counts as their one
        // common reference instead of each computing an independent "how big
        // is this". (A first attempt stretched `src` itself BEFORE computing
        // rowsOccupied from the already-stretched height -- that double-
        // counted the correction, inflated rowsOccupied by the same factor,
        // and made the cursor jump far past the bottom of the screen,
        // scrolling "Banquet Hall"/"Flatheadia" out of view -- i.e. it
        // silently reintroduced exactly the R2-6/R2-7 symptom R2-1 had just
        // fixed. Keeping the two dimensions independent, tied together only
        // through the shared cell-counts, avoids that regression.)
        //
        // Bug #72 (R2-5 overcorrection, third feedback round): the first
        // version of this fix used a HARDCODED 19.0 for the real row height,
        // measured from a screenshot of MY OWN automated wt.exe test window
        // -- not a property of terminals in general. Alexander's own
        // interactive terminal apparently uses a different font size, so the
        // same hardcoded factor overcorrected the crest/room icons the other
        // way (now visibly taller than wide, having previously been wider
        // than tall). Replaced with a real, per-session query via
        // GetRealFontPixelSize() (Win32 GetCurrentConsoleFontEx) instead of a
        // guessed constant -- see that method for the fallback if the query
        // itself fails. Width is now stretched too, using the same real
        // per-session measurement (no longer a guess), for the same reason
        // height is: column advancement for subsequent text doesn't depend
        // on this method's output at all, so there's no equivalent
        // regression risk to weigh against fixing it.
        var rowsOccupied = Math.Max(1, (src.Height + FontPixelHeight - 1) / FontPixelHeight);
        var colsOccupied = Math.Max(1, (src.Width + FontPixelWidth - 1) / FontPixelWidth);
        var (realColPx, realRowPx) = GetRealFontPixelSize();
        var renderImg = src;
        var targetW = Math.Max(1, (int)Math.Round(colsOccupied * realColPx));
        var targetH = Math.Max(1, (int)Math.Round(rowsOccupied  * realRowPx));
        // Bug #81: bilinear, not point-sampling nearest-neighbour, for this
        // specific stretch -- see ResizeBilinear's own doc comment for the
        // full finding (ordered-dither Blorb art aliasing into visible bands).
        // Bug #110: small few-colour art (icons, drop caps) must keep its exact palette: bilinear blends create >200 colours,
        // the Sixel encoder then falls back to the coarse cube and colours drift away from WinFrotz (e.g. 120,49,0 -> 107,64,20).
        // Bug #118: small few-colour icons keep real pixel size (square, no cell-rounding stretch to 70x80); the remainder becomes the gap to side-flow text like WinFrotz
        var smallIcon = src.Width <= 400 && src.Height <= 400 && HasFewColours(src, 16);
        if (!smallIcon && (targetW != src.Width || targetH != src.Height))
        {
            // Bug #130: large few-colour art (Arthur title/scene pictures, 14 colours) scaled by only a few percent: bilinear blends
            // create >200 colours -> coarse cube -> wrong colours. Nearest keeps the exact palette; big scale-ups stay bilinear (#81).
            var nearScale = targetW <= src.Width * 1.1 && targetH <= src.Height * 1.1 && HasFewColours(src, 16);
            renderImg = nearScale ? Resize(src, targetW, targetH) : ResizeBilinear(src, targetW, targetH);
        }

        // Bug #107: Sixel bands are 6px high; an image reaching the viewport bottom whose height is not a multiple of 6
        // (e.g. 800px) is rounded UP by the terminal and scrolls the screen by one row per render (prompt/echo drift).
        // Crop to the largest multiple of 6 that still fits the visible rows.
        // Same for the bottom of a scroll region (Arthur: window-3 bar below it): an image ending on the region's last row scrolled the text up one line (extra blank line after room headings).
        var bottomRow = _scrollRegionBottomRow is int sb && sb < Console.WindowHeight && startRow < sb ? sb : Math.Max(1, Console.WindowHeight);
        var fitPx = Math.Max(6, (int)((bottomRow - startRow) * realRowPx) / 6 * 6);
        if (renderImg.Height > fitPx && startRow + rowsOccupied >= bottomRow)
            renderImg = new Skald.Sound.PngDecoder.PngImage(renderImg.Width, fitPx, renderImg.Pixels[..(renderImg.Width * fitPx * 4)]);
        var sixel = Skald.Sound.SixelEncoder.Encode(renderImg, _config.Graphics.SixelColorLevels);
        if (IoTrace.Enabled) IoTrace.Log($"RenderSixel palette={System.Text.RegularExpressions.Regex.Matches(sixel, @"#\d+;2;").Count} levels={_config.Graphics.SixelColorLevels} src={src.Width}x{src.Height} render={renderImg.Width}x{renderImg.Height} fewSrc={HasFewColours(src, 16)}");

        // The terminal positions sixel pixel data starting at the cursor's
        // CURRENT pixel row, using its own REAL font pixel height — not our
        // "1 unit = 1 cell" convention. A single trailing newline (the
        // previous behaviour) only advances ONE terminal row regardless of
        // how many rows the image actually occupies once rendered at native
        // pixel size; any image taller than one real font cell then bled
        // into whatever text followed (see Bug #41 — the actual cause of the
        // long-running "text overwrites the Sixel graphic" symptom, found
        // after Bug #40 turned out to be real but insufficient on its own).
        // Bug #70 (R2-3, WinFrotz-Vergleich Runde 2): this used to divide by
        // a hardcoded 16 here (and in maxPxHeight above) -- a holdover from
        // before Bug #61 corrected FontPixelHeight from 16 to 8 to match this
        // game's own 200/25-line MCGA-style assumption. Every OTHER row-count
        // conversion in this file (SetCursor, PositionCursor, window sizing)
        // already uses FontPixelHeight, so this was the one place still
        // silently using the old value. A tall image's occupied-row count
        // came out HALF of what it actually needed: Zork Zero's window-7
        // pillar images (native 166 Reso-units tall, scaled to 199 device px)
        // computed rowsOccupied=13 instead of the correct ceil(199/8)=25,
        // leaving the pillars visually stopping around 40% down the screen
        // instead of reaching the bottom. (rowsOccupied itself is now computed
        // once, further up, alongside the Bug #71 renderImg stretch -- see
        // that comment for why the two stayed split into a logical vs. a
        // real-pixel value.)
        if (IoTrace.Enabled) IoTrace.Log($"RenderSixel logical={src.Width}x{src.Height}px real={renderImg.Width}x{renderImg.Height}px startRow={startRow} rowsOccupied={rowsOccupied}");
        // Write CUP + Sixel bytes into the SAME (not-yet-flushed) Console.Out
        // buffer and flush ONCE, so they travel through the pipe together, in
        // order, with no Win32 channel interference (see Bug #46 fix). This
        // CUP is authoritative for THIS render call regardless of whatever
        // PositionCursor wrote earlier in the same unflushed buffer.
        // Bug #119: with real-size icons the unused cell remainder was never written to and showed the terminal default bg (204) instead of the game bg; paint it first (sixel is transparent, P2=1)
        if (smallIcon)
        {
            try
            {
                var (_, bgH) = GetEffectiveThemeColors(); var hx = bgH.TrimStart('#');
                var cw = (renderImg.Width + FontPixelWidth - 1) / FontPixelWidth;
                var pad = new string(' ', Math.Max(0, Math.Min(cw, Console.BufferWidth - startCol)));
                var pb = new System.Text.StringBuilder($"\x1b[48;2;{Convert.ToInt32(hx[..2], 16)};{Convert.ToInt32(hx[2..4], 16)};{Convert.ToInt32(hx[4..6], 16)}m");
                for (var pr = 0; pr < rowsOccupied; pr++) pb.Append($"\x1b[{startRow + pr + 1};{startCol + 1}H").Append(pad);
                Console.Write(pb.ToString());
            }
            catch { }
        }
        Console.Write($"\x1b[{startRow + 1};{startCol + 1}H");
        Console.Write(sixel);
        // Post-Sixel repositioning: also use CUP (not Win32) so this too goes
        // through the pipe in order. After the flush, the VT cursor is wherever
        // the terminal placed it after the Sixel; we need to move BELOW the
        // image so subsequent text output doesn't overwrite it.
        var (c, r) = ClampToBuffer(0, startRow + rowsOccupied);
        _lastPicRows = rowsOccupied;
        _lastPicTopRow = startRow + rowsOccupied > r ? Math.Max(0, r - rowsOccupied + 1) : startRow;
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
    /// Starts at the given screen cell (Bug #52, same reasoning as RenderSixel:
    /// the image may be a cross-window ComposeAndRender union whose position
    /// can differ from a single picture's own target) via ANSI CUP — not
    /// Console.SetCursorPosition, for the same Win32/VT-channel-ordering
    /// reason documented for Sixel at Bug #46 (half-block output is ANSI/VT
    /// content exactly like Sixel bytes are).
    /// </summary>
    private static void RenderHalfBlock(Skald.Sound.PngDecoder.PngImage img, int startCol, int startRow)
    {
        if (IoTrace.Enabled) IoTrace.Log($"RenderHalfBlock {img.Width}x{img.Height}px startCol={startCol} startRow={startRow}");
        Console.Write($"\x1b[{startRow + 1};{startCol + 1}H");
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
        // row by row. Bug #64: height/width (like x/y) are device-pixel-
        // equivalent units, not Blorb-native Reso pixels -- see PositionCursor's
        // comment. Since Bug #63, GetPictureDims (the source of these values in
        // Op_ErasePicture) already returns device-scaled sizes, so converting
        // via FontPixelWidth/Height here (not the Reso ratio) avoids scaling
        // twice.
        PositionCursor(x, y);
        var lines = Math.Max(1, height / FontPixelHeight);
        var cols  = Math.Max(1, width  / FontPixelWidth);
        var blank = new string(' ', cols);
        var (rowOrigin, colOrigin) = GetWindowOrigin(_activeWindow);
        // Bug #103: Bild-X rundet auf die naechste Zelle (x=850 -> Spalte 85 statt 84): rechte Saeule buendig mit Banner-Aussenkante
            var sxv = x == 0 ? 0 : Math.Max(1, (int)Math.Round((x - 1) / (double)FontPixelWidth, MidpointRounding.AwayFromZero) + 1);
        var syv = y == 0 ? 0 : Math.Max(1, (y - 1) / FontPixelHeight + 1);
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
        // Bug #97: scroll the window's content up by whole text lines (SU honours the DECSTBM
        // scroll region = window 0) regardless of where the cursor is; the old code wrote
        // newlines at the cursor (no scroll unless on the last row) with a wrong /16 divisor.
        if (pixels <= 0 || Console.IsOutputRedirected) return;
        var lines = Math.Max(1, (int)Math.Round(pixels / (double)FontPixelHeight));
        var (cc, cr) = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
        Console.Write($"\x1b[{lines}S\x1b[{cr + 1};{cc + 1}H");
        if (_maxWin0Row >= 0) _maxWin0Row = Math.Max(-1, _maxWin0Row - lines);
        if (IoTrace.Enabled) IoTrace.Log($"ScrollWindowPixels win={window} pixels={pixels} lines={lines}");
        var bottom = Console.WindowTop + Console.WindowHeight - 1;
        PaintWindow0Rows(Math.Max(0, bottom - lines + 1), bottom - 1, GetWindowRawOriginCol(0));
    }
}
