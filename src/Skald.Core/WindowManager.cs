using Skald.IO;

namespace Skald.Graphics;

/// <summary>
/// Manages the state of all 8 Z-Machine v6 windows.
/// Tracks pixel positions, sizes, cursor positions and the 18 window properties
/// defined in Z-Machine Standard 1.1 section 8.3.
/// </summary>
public sealed class WindowManager
{
    public const int WindowCount   = 8;
    public const int PropertyCount = 18;

    // Property indices (Z-Machine spec §8.3.1)
    public const int P_Y            = 0;   // y coordinate (top-left pixel)
    public const int P_X            = 1;   // x coordinate
    public const int P_HEIGHT       = 2;   // height in pixels
    public const int P_WIDTH        = 3;   // width in pixels
    public const int P_CURSOR_Y     = 4;   // cursor y (relative to window top)
    public const int P_CURSOR_X     = 5;   // cursor x (relative to window left)
    public const int P_LEFT_MARGIN  = 6;   // left margin in pixels
    public const int P_RIGHT_MARGIN = 7;   // right margin in pixels
    public const int P_NL_ROUTINE   = 8;   // newline interrupt routine (packed addr)
    public const int P_INTERRUPT    = 9;   // interrupt countdown
    public const int P_TEXT_STYLE   = 10;  // current text style flags
    public const int P_COLOUR       = 11;  // low=fg ZColor index, high=bg ZColor index
    public const int P_FONT_NUM     = 12;  // font number
    public const int P_FONT_SIZE    = 13;  // high=y-pixels, low=x-pixels per cell
    public const int P_ATTRIBUTES   = 14;  // attribute flags (see ATTR_* below)
    public const int P_LINE_COUNT   = 15;  // lines since last reset
    public const int P_TRUE_FG      = 16;  // true foreground colour (15-bit)
    public const int P_TRUE_BG      = 17;  // true background colour (15-bit)

    // Attribute flag bits (Property 14, Standard 8.8.3.2; Frotz update_attributes)
    public const int ATTR_WRAPPING  = 0x01;  // word wrapping (sonst wird am rechten Rand abgeschnitten)
    public const int ATTR_SCROLLING = 0x02;  // text scrolling enabled
    public const int ATTR_TRANSCRIPT= 0x04;  // text copied to output stream 2
    public const int ATTR_BUFFERING = 0x08;  // output buffering enabled

    private readonly int[][] _props;
    private int _active = 0;
    private int _screenW;
    private int _screenH;

    public int ActiveWindow => _active;

    public WindowManager()
    {
        _props = new int[WindowCount][];
        for (var i = 0; i < WindowCount; i++)
            _props[i] = new int[PropertyCount];
    }

    // ── Initialisation ────────────────────────────────────────────────────

    /// <summary>
    /// Resets all windows to their boot defaults.
    /// Pass fontPxW=1, fontPxH=1 for character-cell (terminal) hosts.
    /// </summary>
    public void Initialise(int screenPxW, int screenPxH,
                           int fontPxW = 1, int fontPxH = 1)
    {
        for (var i = 0; i < WindowCount; i++)
            _props[i] = new int[PropertyCount];

        _screenW = screenPxW;
        _screenH = screenPxH;

        // Window 0: lower text window — fills entire screen
        _props[0][P_Y]          = 1;
        _props[0][P_X]          = 1;
        _props[0][P_HEIGHT]     = screenPxH;
        _props[0][P_WIDTH]      = screenPxW;
        _props[0][P_CURSOR_Y]   = 1;
        _props[0][P_CURSOR_X]   = 1;
        _props[0][P_COLOUR]     = (1 << 8) | 1;   // default/default
        _props[0][P_FONT_SIZE]  = (fontPxH << 8) | fontPxW;
        // Frotz restart_screen: alle Fenster attribute=8 (gepuffert), Fenster 0 = 15 (wrap/scroll/transcript/buffer)
        for (var i = 1; i < WindowCount; i++) _props[i][P_ATTRIBUTES] = ATTR_BUFFERING;
        _props[0][P_ATTRIBUTES] = ATTR_WRAPPING | ATTR_SCROLLING | ATTR_TRANSCRIPT | ATTR_BUFFERING;

        // Window 1: upper graphics/status window — initially zero height
        _props[1][P_Y]         = 1;
        _props[1][P_X]         = 1;
        _props[1][P_WIDTH]     = screenPxW;
        _props[1][P_FONT_SIZE] = (fontPxH << 8) | fontPxW;

        // Windows 2-7: inactive, but still need a valid Y/X/Width origin —
        // these were previously left at the array default of 0, giving
        // GetWindowOrigin() a bogus (-1,-1) (see Bug #42) the first time a
        // game (e.g. Zork Zero's window 7 banner-tile compositing) used one
        // of these windows before ever calling move_window/window_size on it.
        for (var i = 2; i < WindowCount; i++)
        {
            _props[i][P_Y]         = 1;
            _props[i][P_X]         = 1;
            _props[i][P_WIDTH]     = screenPxW;
            _props[i][P_FONT_SIZE] = (fontPxH << 8) | fontPxW;
        }

        _active = 0;
    }

    // ── Property access ───────────────────────────────────────────────────

    // Z-spec v6: window -3 (0xFFFD) means "the current window" (Frotz: cwin). Arthur centres its
    // title pictures with get_wind_prop -3 <width/height>; returning 0 put them off-screen.
    private int Resolve(int window) => (window == -3 || window == 0xFFFD) ? _active : window;

    public int Get(int window, int prop)
    {
        window = Resolve(window);
        if ((uint)window >= WindowCount || (uint)prop >= PropertyCount) return 0;
        return _props[window][prop];
    }

    public void Set(int window, int prop, int value)
    {
        window = Resolve(window);
        if ((uint)window >= WindowCount || (uint)prop >= PropertyCount) return;
        _props[window][prop] = value;
    }

    // ── Active window ─────────────────────────────────────────────────────

    public int Active => _active;

    public void SetActive(int window)
    {
        if ((uint)window < WindowCount) _active = window;
    }

    // ── Cursor ────────────────────────────────────────────────────────────

    public (int y, int x) GetCursor() =>
        (_props[_active][P_CURSOR_Y], _props[_active][P_CURSOR_X]);

    public void SetCursor(int y, int x)
    {
        _props[_active][P_CURSOR_Y] = y;
        _props[_active][P_CURSOR_X] = x;
    }

    // ── Geometry ──────────────────────────────────────────────────────────

    public void SetPosition(int window, int y, int x)
    {
        if ((uint)window >= WindowCount) return;
        _props[window][P_Y] = y;
        _props[window][P_X] = x;
    }

    public void SetSize(int window, int height, int width)
    {
        if ((uint)window >= WindowCount) return;
        _props[window][P_HEIGHT] = height;
        _props[window][P_WIDTH]  = width;
    }

    public void SetMargins(int window, int left, int right)
    {
        if ((uint)window >= WindowCount) return;
        _props[window][P_LEFT_MARGIN]  = left;
        _props[window][P_RIGHT_MARGIN] = right;
    }

    /// <summary>
    /// Classic v3-5 split_window backward-compatibility behaviour for v6
    /// (Z-Machine Standard 1.1 §8.6.2 commentary): windows 0 and 1 are tiled
    /// to fill the screen — window 1 gets the given height at the top-left,
    /// window 0 is placed just below it with its height shortened accordingly.
    /// Several real v6 games (Zork Zero, Journey) use split_window rather than
    /// the more flexible window_size/move_window for their banner area, so
    /// without this the WindowManager's window-1 height would silently stay 0.
    /// </summary>
    public void TileSplit(int upperLines)
    {
        upperLines = Math.Max(0, Math.Min(upperLines, _screenH));
        _props[1][P_Y]      = 1;
        _props[1][P_X]      = 1;
        _props[1][P_HEIGHT] = upperLines;
        _props[1][P_WIDTH]  = _screenW;

        _props[0][P_Y]      = 1 + upperLines;
        _props[0][P_X]      = 1;
        _props[0][P_HEIGHT] = Math.Max(0, _screenH - upperLines);
        _props[0][P_WIDTH]  = _screenW;
    }

    // ── Style ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Applies a style operation to window attribute flags.
    /// operation: 0=set, 1=OR, 2=AND, 3=XOR.
    /// </summary>
    public void ApplyStyle(int window, int flagBits, int operation)
    {
        if ((uint)window >= WindowCount) return;
        ref var attr = ref _props[window][P_ATTRIBUTES];
        attr = operation switch
        {
            0 => flagBits,
            1 => attr | flagBits,
            2 => attr & ~flagBits,
            3 => attr ^ flagBits,
            _ => attr,
        };
    }

    // ── Snapshot for host rendering ───────────────────────────────────────

    public WindowLayout[] Snapshot()
    {
        var result = new WindowLayout[WindowCount];
        for (var i = 0; i < WindowCount; i++)
        {
            var p   = _props[i];
            var col = p[P_COLOUR];
            result[i] = new WindowLayout(
                Window:      i,
                Y:           p[P_Y],           X:           p[P_X],
                Height:      p[P_HEIGHT],       Width:       p[P_WIDTH],
                CursorY:     p[P_CURSOR_Y],     CursorX:     p[P_CURSOR_X],
                LeftMargin:  p[P_LEFT_MARGIN],  RightMargin: p[P_RIGHT_MARGIN],
                TextStyle:   p[P_TEXT_STYLE],
                Foreground:  new ZColor((byte)(col & 0xFF)),
                Background:  new ZColor((byte)((col >> 8) & 0xFF)),
                Wrapping:    (p[P_ATTRIBUTES] & ATTR_WRAPPING) != 0,
                Active:      i == _active);
        }
        return result;
    }

    /// <summary>Frotz countdown(): every newline in a window (explicit or wrapped) decrements P_INTERRUPT; returns the packed newline-interrupt routine (P_NL_ROUTINE) when the counter hits zero, else 0.</summary>
    public int CountNewline(int window)
    {
        if (window < 0 || window >= WindowCount) return 0;
        if (_props[window][P_INTERRUPT] != 0 && --_props[window][P_INTERRUPT] == 0)
            return _props[window][P_NL_ROUTINE];
        return 0;
    }

    /// <summary>Frotz screen_new_line: zaehlt eine Zeile im Fenster; true, wenn ein MORE-Prompt faellig ist (Zaehler >= Fensterzeilen-1; Scrolling-Attribut noetig; -999 = aus).</summary>
    public bool CountLineForMore(int window, int windowRows)
    {
        if (window < 0 || window >= WindowCount || windowRows < 2) return false;
        var p = _props[window];
        if ((p[P_ATTRIBUTES] & ATTR_SCROLLING) == 0 || p[P_LINE_COUNT] == -999) return false;
        if (++p[P_LINE_COUNT] >= windowRows - 1) { p[P_LINE_COUNT] = 0; return true; }
        return false;
    }

    /// <summary>Frotz: line_count zuruecksetzen bei Eingabe (alle Fenster) und erase_window; -999 (MORE aus) bleibt erhalten.</summary>
    public void ResetLineCounts(int window = -1)
    {
        for (var i = 0; i < WindowCount; i++)
            if ((window < 0 || window == i) && _props[i][P_LINE_COUNT] != -999) _props[i][P_LINE_COUNT] = 0;
    }
}