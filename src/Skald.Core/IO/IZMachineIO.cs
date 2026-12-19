namespace Skald.IO;

/// <summary>
/// Abstraction over all I/O that the Z-Machine requires from the host environment.
/// Phase 1: Print, ReadLine, StatusLine, SetStyle, SetColor.
/// Phase 2: SplitWindow, SetWindow, EraseWindow, Transcript, Recording.
/// </summary>
public interface IZMachineIO
{
    void Print(string text);
    void PrintLine();
    void SetTextStyle(TextStyle style);
    void SetColor(ZColor foreground, ZColor background);

    void ShowStatusLine(string left, string right);

    void SplitWindow(int lines);
    void SetWindow(int window);
    void EraseWindow(int window);
    void SetCursor(int row, int column);

    /// <summary>Character cursor (1-based row/column) in the current window, or null when unknown.
    /// print_table uses it to start every row in the column of the first one (Z-Machine Standard §15).</summary>
    (int row, int column)? GetCursor() => null;

    /// <summary>Erases from the current cursor position to the end of the current line.</summary>
    void EraseLine() { }   // default no-op — override in IO implementations
    void EraseLine(int pixels) => EraseLine();   // v6: value > 1 = clear that many pixels from the cursor, 1 = to the end of the line

    Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default);
    Task<Result<char>>   ReadCharAsync(int timeoutMs = 0, CancellationToken ct = default);

    void SetTranscript(TextWriter? writer);
    void SetCommandRecording(TextWriter? writer);
    void SetCommandPlayback(TextReader? reader);

    void SetBuffering(bool buffered);

    /// <summary>Draws text runs at 1-based screen positions in one go (window 1 is selected): rows of the upper window, and with
    /// <see cref="SetTextMargins"/> also the cells beside and below the lower window. Hosts that can write a frame at once
    /// override it (the terminal: one write per frame).</summary>
    void DrawScreenRows(IReadOnlyList<ScreenRow> rows)
    {
        foreach (var row in rows)
        {
            SetCursor(row.Row, row.Col);
            foreach (var r in row.Runs) { SetTextStyle(r.Style); SetColor(r.Fg, r.Bg); Print(r.Text); }
        }
    }

    /// <summary>Keeps cells free beside and below the lower window (TADS banners): it wraps in the columns between
    /// <paramref name="left"/> and <paramref name="right"/> and scrolls above the last <paramref name="bottom"/> rows.
    /// False = not supported (default); the caller then draws only the rows above the lower window.</summary>
    bool SetTextMargins(int left, int right, int bottom) => false;

    /// <summary>True when text already in the lower window keeps its place when <see cref="SetTextMargins"/> changes (a terminal):
    /// the caller then erases the window and writes that text again inside the new margins. False when the host re-lays it out (web).</summary>
    bool MarginsKeepWrittenText => false;

    /// <summary>Draws a picture (JPEG/PNG bytes) into the cells kept free by <see cref="SetTextMargins"/>, shrunk to the height of
    /// <paramref name="rows"/> and cut off at the width of <paramref name="cols"/> cells at the 1-based position; called before <see cref="DrawScreenRows"/>.</summary>
    void DrawCellPicture(int row, int col, int cols, int rows, byte[] data, string name) { }

    /// <summary>Hyperlinked text (TADS &lt;a href&gt;): a host with clickable text sends <paramref name="href"/> as input on a click.</summary>
    void PrintLink(string text, string href) => Print(text);

    /// <summary>True when a click on <see cref="PrintLink"/> text reaches the game (the web client); the terminal only shows the text.</summary>
    bool LinksClickable => false;

    /// <summary>True when a click on a cell of the upper window reaches the game (Glk mouse input; the web client). The click arrives as
    /// input text <c>glk-mouse:&lt;row&gt;:&lt;column&gt;</c> (1-based screen cell) while <see cref="SetMouseInput"/> is on.</summary>
    bool MouseClickable => false;

    /// <summary>Glk: the game switches the echo of typed lines off (it prints the command itself) or on again. Hosts then remove the
    /// typed text when the line is finished instead of leaving it in the window. Default: ignored.</summary>
    void SetInputEcho(bool on) { }

    /// <summary>The game asks for (or no longer wants) mouse clicks; the client only sends them while this is on.</summary>
    void SetMouseInput(bool on) { }

    /// <summary>The click text ("glk-mouse:...") that ended the last <see cref="ReadCharAsync"/> with '\uFFFE'; null = none.</summary>
    string? TakeClick() => null;

    /// <summary>TADS WebUI games: address their HTTP server listens on. Loopback (default) for a browser on this machine.</summary>
    System.Net.IPAddress WebUiBind => System.Net.IPAddress.Loopback;

    /// <summary>TADS WebUI games: shows the game's page (its HTTP server's <paramref name="port"/> and <paramref name="path"/>)
    /// to the player. Default: prints the address.</summary>
    void OpenWebUi(int port, string path) => Print($"http://localhost:{port}{path}\n");

    /// <summary>True once the player is gone (web client closed): a TADS WebUI game then gets "UI closed" and ends.</summary>
    bool InputEnded => false;

    int  ScreenWidth   { get; }
    int  ScreenHeight  { get; }
    bool SupportsColor { get; }
    bool GameOwnsColors { get; set; }
}

/// <summary>Text of one look (see <see cref="IZMachineIO.DrawScreenRows"/>).</summary>
public readonly record struct ScreenRun(string Text, ZColor Fg, ZColor Bg, TextStyle Style);

/// <summary>Runs of text from a 1-based screen position (see <see cref="IZMachineIO.DrawScreenRows"/>).</summary>
public sealed record ScreenRow(int Row, int Col, IReadOnlyList<ScreenRun> Runs);

/// <summary>Z-Machine text style flags (§15, combinable).</summary>
[Flags]
public enum TextStyle
{
    Roman   = 0,
    Reverse = 1,
    Bold    = 2,
    Italic  = 4,
    Fixed   = 8,
}

/// <summary>Z-Machine colour values (§8.3).</summary>
public readonly record struct ZColor(byte Index, string? Hex = null)
{
    public static ZColor Default  => new(1);
    public static ZColor Black    => new(2);
    public static ZColor Red      => new(3);
    public static ZColor Green    => new(4);
    public static ZColor Yellow   => new(5);
    public static ZColor Blue     => new(6);
    public static ZColor Magenta  => new(7);
    public static ZColor Cyan     => new(8);
    public static ZColor White    => new(9);

    public static ZColor FromHex(string hex) => new(0, hex);

    public string ToCss() =>
        Hex is not null ? Hex : Index switch
        {
            2 => "#000000", 3 => "#ff0000", 4 => "#00aa00",
            5 => "#ffff00", 6 => "#0000ff", 7 => "#ff00ff",
            8 => "#00aaaa", 9 => "#ffffff", _ => "inherit",
        };
}
