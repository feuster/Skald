namespace Skald.IO;

/// <summary>
/// Extended IO interface for Z-Machine v6 pixel-based graphics.
/// All methods have default no-op implementations so hosts that do not
/// support graphics can still boot v6 games without crashing.
/// </summary>
public interface IGraphicIO : IZMachineIO
{
    /// <summary>
    /// Draws Blorb picture <paramref name="picNum"/> at pixel position
    /// (<paramref name="x"/>, <paramref name="y"/>) within the current window.
    /// <paramref name="pngData"/> is null when no Blorb resource is loaded;
    /// hosts should display a placeholder in that case.
    /// </summary>
    void DrawPicture(int picNum, byte[]? pngData, int x, int y) { }

    /// <summary>
    /// Erases a rectangle of <paramref name="height"/> x <paramref name="width"/>
    /// pixels at (<paramref name="x"/>, <paramref name="y"/>) using the current
    /// background colour.
    /// </summary>
    void ErasePictureArea(int x, int y, int height, int width) { }

    /// <summary>
    /// Scrolls the content of <paramref name="window"/> up by
    /// <paramref name="pixels"/> pixels (negative = scroll down).
    /// </summary>
    void ScrollWindowPixels(int window, int pixels) { }

    /// <summary>
    /// Called whenever window geometry or attributes change.
    /// Hosts can use this to repaint or reposition rendering areas.
    /// </summary>
    void ApplyWindowLayout(WindowLayout[] windows) { }

    /// <summary>
    /// Informs the host of the Blorb "Reso" chunk's reference resolution
    /// (the pixel dimensions the game's pictures and draw_picture coordinates
    /// were authored for — e.g. 320x200 for Zork Zero). Picture positions
    /// and sizes are expressed in THIS coordinate space, not in the actual
    /// terminal's pixel/cell dimensions; hosts that render pictures should
    /// scale x/y/height/width proportionally (actual-screen-pixels ÷
    /// reference-resolution) rather than treating them as already matching
    /// the real display. Not called if the Blorb has no Reso chunk.
    /// </summary>
    void SetPictureReference(int resoWidth, int resoHeight) { }
    /// <summary>Blorb APal chunk: picture numbers that have no palette of their own and are painted with the shared 16-colour screen palette (WinFrotz behaviour).</summary>
    void SetAdaptivePictures(IReadOnlySet<int> pictures) { }

    /// <summary>Called with the active window for every line break (explicit or word-wrap), like Frotz countdown().</summary>
    Action<int>? NewlineObserver { get => null; set { } }
    /// <summary>Journey (v6): Fenster 0 ist ein eingerücktes Rechteck neben Bild und Rahmen; Textüberlauf scrollt nur dieses Rechteck (eigener Zeilenpuffer statt Terminal-Scrollen).</summary>
    bool ManualWindow0Scroll { get => false; set { } }
    /// <summary>Frotz-MORE: zeigt [MORE], wartet auf eine Taste, entfernt den Prompt wieder.</summary>
    void MorePrompt() { }

    /// <summary>Aktuelle Cursorposition im aktiven Fenster in Pixel-Einheiten (1-basiert, y/x) fuer get_cursor; null = unbekannt.</summary>
    (int y, int x)? GetCursorPixels() => null;

    /// <summary>
    /// The real pixel size of one character cell on this host's rendering
    /// surface (e.g. 8x16 for a typical monospace terminal font). GraphicMachine
    /// reads this to report accurate screen-size/font-size v6 header fields
    /// (0x22-0x27) instead of the fictional "1 unit = 1 character cell" model
    /// used previously — v6 games are meant to read these fields and compute
    /// their own window/banner layout proportionally (Z-Machine Standard
    /// §8.4.2/§8.8), so reporting real proportions here matters for ANY window
    /// or picture whose position/size the game computes itself, not just
    /// pictures. Defaults to 1x1 (the previous behaviour) for hosts that don't
    /// override it — e.g. a hypothetical future host with no real pixel
    /// concept at all.
    /// </summary>
    int FontPixelWidth  => 1;
    /// <summary>Pixel width of <paramref name="text"/> in the current font/style (V6 stream 3 -> header 0x30). Default: fixed cells.</summary>
    int TextPixelWidth(string text) => text.Length * FontPixelWidth;
    int FontPixelHeight => 1;

    /// <summary>
    /// Converts a picture's NATIVE dimensions (as stored in the Blorb resource,
    /// in the Reso reference-resolution coordinate space) to this host's real
    /// device-pixel-equivalent dimensions -- the same scaling DrawPicture/
    /// ErasePictureArea already apply to the picture's actual rendered size
    /// (Bug #42's PicPixelScale). GraphicMachine calls this so that
    /// `picture_data` reports sizes in the SAME unit system as the
    /// screen/font-size header fields (0x22-0x27) it also reports -- a v6
    /// game computing its own layout (e.g. "centre_x = (screen_width -
    /// pic_width) / 2") needs both operands in matching units, or the
    /// computation is meaningless. Defaults to returning the native size
    /// unscaled, consistent with the 1x1 FontPixelWidth/Height default above.
    /// </summary>
    (int width, int height) ScalePictureSize(int nativeWidth, int nativeHeight) => (nativeWidth, nativeHeight);
    /// <summary>
    /// Frotz-style per-window colour handling. Hosts that return true receive the RAW set_colour operands
    /// (0 = keep, 1 = default, 2-12 = palette, 15 = transparent, >=16 = 15-bit true colour) plus the window
    /// operand (-3 = current window) and apply them with Frotz semantics. false = legacy <see cref="IZMachineIO.SetColor"/> path.
    /// </summary>
    bool SetColourRaw(int window, ushort foreground, ushort background) => false;

    /// <summary>Report interpreter number 4 (Amiga, the WinFrotz default) instead of 6 in the header (selects the game's Amiga screen model).</summary>
    bool AmigaInterpreter => false;

    /// <summary>V6 set_font 3 (character graphics) on/off. Hosts that return true draw the raw font-3 codes themselves
    /// (WinFrotz GfxFont bitmaps); false = the interpreter maps them to Unicode box drawing.</summary>
    bool SetGraphicsFont(bool on) => false;
}

/// <summary>Snapshot of one Z-Machine v6 window for host rendering.</summary>
public sealed record WindowLayout(
    int    Window,
    int    Y,            int X,
    int    Height,       int Width,
    int    CursorY,      int CursorX,
    int    LeftMargin,   int RightMargin,
    int    TextStyle,
    ZColor Foreground,   ZColor Background,
    bool   Wrapping,
    bool   Active);
