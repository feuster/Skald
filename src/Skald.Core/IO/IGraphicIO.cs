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
