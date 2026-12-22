using Skald.IO;

namespace Skald.Tests;

/// <summary>
/// Test double for IZMachineIO.
/// Captures all output; feeds scripted input.
/// </summary>
public sealed class MockIO : IGraphicIO
{
    private readonly Queue<string> _inputLines = new();
    private readonly Queue<char>   _inputChars = new();

    public List<string> PrintedLines  { get; } = new();
    public List<string> StatusHistory { get; } = new();
    public string       Output        => string.Join("", PrintedLines);

    public int  ScreenWidth   => 80;
    public int  ScreenHeight  => 24;
    public bool SupportsColor => false;
    public bool GameOwnsColors { get; set; }

    /// <summary>Settable so tests can simulate a real pixel-graphics host (Bug #48); defaults to 1x1, matching IGraphicIO's fallback for non-terminal hosts.</summary>
    public int FontPixelWidth  { get; set; } = 1;
    public int FontPixelHeight { get; set; } = 1;

    public void EnqueueLine(string line) => _inputLines.Enqueue(line);
    public void EnqueueChar(char c)      => _inputChars.Enqueue(c);

    public bool LinksClickable { get; set; }
    public bool MouseClickable { get; set; }
    public Queue<string> Clicks { get; } = new();   // click texts handed out after a '\uFFFE' key
    public string? TakeClick() => Clicks.TryDequeue(out var c) ? c : null;
    public List<bool> Echo { get; } = new();   // Glk: input echo state asked before each line read
    public void SetInputEcho(bool on) => Echo.Add(on);
    public bool MouseOn { get; private set; }
    public void SetMouseInput(bool on) => MouseOn = on;
    public List<(string Text, string Href)> Links { get; } = new();
    public void PrintLink(string text, string href) { Links.Add((text, href)); Print(text); }
    public List<(string Text, ZColor Fg, ZColor Bg)> ColouredRuns { get; } = new();
    public void Print(string text)                     { PrintedLines.Add(text); ColouredRuns.Add((text, LastFg, LastBg)); (Window == 0 ? Lower : Upper).Append(text); }
    /// <summary>The same output by window: lower window, and the upper window since its last clear.</summary>
    public System.Text.StringBuilder Lower { get; } = new();
    public System.Text.StringBuilder Upper { get; } = new();
    public int Window { get; private set; }
    public void PrintLine()                            => PrintedLines.Add("\n");
    public void SetTextStyle(TextStyle style)          { }
    public ZColor LastFg { get; private set; } = ZColor.Default;
    public ZColor LastBg { get; private set; } = ZColor.Default;
    public void SetColor(ZColor fg, ZColor bg)         { LastFg = fg; LastBg = bg; }
    public void ShowStatusLine(string l, string r)     => StatusHistory.Add($"{l}|{r}");
    public int  SplitLines { get; private set; }
    public void SplitWindow(int lines)                 => SplitLines = lines;
    public void SetWindow(int window)                  => Window = window;
    public bool MarginsKeepWrittenText { get; set; }   // a terminal-like host: text stays where it was written
    public int ErasedMain { get; private set; }   // EraseWindow(0) calls
    public void EraseWindow(int window)                { if (window == 0) ErasedMain++; else Upper.Clear(); }
    public int LastCursorRow { get; private set; }
    public int LastCursorCol { get; private set; }
    public void SetCursor(int r, int c)                { LastCursorRow = r; LastCursorCol = c; }
    /// <summary>Character cursor reported to the machine (null = unknown, the default of real IOs outside the upper window).</summary>
    public (int row, int column)? Cursor { get; set; }
    public (int row, int column)? GetCursor()          => Cursor;
    /// <summary>TADS banners: pictures (row, col, cols, rows, name) and the rows drawn, as the host receives them.</summary>
    public List<(int Row, int Col, int Cols, int Rows, string Name)> CellPictures { get; } = new();
    public List<ScreenRow> ScreenRows { get; } = new();
    public void DrawCellPicture(int row, int col, int cols, int rows, byte[] data, string name) => CellPictures.Add((row, col, cols, rows, name));

    /// <summary>TADS WebUI: port and path of the game's page, once the game connects its UI.</summary>
    public TaskCompletionSource<(int Port, string Path)> WebUi { get; } = new();
    public void OpenWebUi(int port, string path) => WebUi.TrySetResult((port, path));
    /// <summary>True once the player is gone; also when <see cref="EndWhenInputEmpty"/> is set and the scripted input ran out.</summary>
    public bool InputEnded { get => _inputEnded || EndWhenInputEmpty && _inputLines.Count == 0 && _inputChars.Count == 0; set => _inputEnded = value; }
    bool _inputEnded;
    public bool EndWhenInputEmpty { get; set; }
    public void DrawScreenRows(IReadOnlyList<ScreenRow> rows)
    {
        ScreenRows.AddRange(rows);
        foreach (var row in rows) { SetCursor(row.Row, row.Col); foreach (var r in row.Runs) { SetColor(r.Fg, r.Bg); Print(r.Text); } }   // like the default
    }
    /// <summary>Margins kept free beside/below the lower window as the machine last asked; null = the mock does not support them (the default).</summary>
    public (int Left, int Right, int Bottom)? Margins { get; private set; }
    public bool MarginsSupported { get; set; }
    public bool SetTextMargins(int left, int right, int bottom) { if (MarginsSupported) Margins = (left, right, bottom); return MarginsSupported; }
    public void SetBuffering(bool b)                   { }
    public void SetTranscript(TextWriter? w)           { }
    public void SetCommandRecording(TextWriter? w)     { }
    public void SetCommandPlayback(TextReader? r)      { }

    public int  LastPicX  { get; private set; } = int.MinValue;
    public int  LastPicY  { get; private set; } = int.MinValue;
    public int  LastPicNum{ get; private set; }
    public void DrawPicture(int picNum, byte[]? pngData, int x, int y)
    {
        LastPicNum = picNum; LastPicX = x; LastPicY = y;
    }

    public int LastEraseX { get; private set; } = int.MinValue;
    public int LastEraseY { get; private set; } = int.MinValue;
    public void ErasePictureArea(int x, int y, int height, int width)
    {
        LastEraseX = x; LastEraseY = y;
    }

    /// <summary>Captures the latest window snapshot for assertions (Bug #48 tests).</summary>
    public WindowLayout[]? LastWindowLayout { get; private set; }
    public void ApplyWindowLayout(WindowLayout[] windows) => LastWindowLayout = windows;

    /// <summary>Diagnostic dumps: each line read is also written to the output as "[> line]".</summary>
    public bool EchoInput { get; set; }

    public Task<Result<string>> ReadLineAsync(
        int maxChars, int timeoutMs = 0, CancellationToken ct = default)
    {
        var line = _inputLines.TryDequeue(out var l) ? l : string.Empty;
        if (EchoInput) PrintedLines.Add($"\n[> {line}]\n");
        return Task.FromResult(Result<string>.Ok(line));
    }

    public Task<Result<char>> ReadCharAsync(
        int timeoutMs = 0, CancellationToken ct = default) =>
        Task.FromResult(
            _inputChars.TryDequeue(out var c)
                ? Result<char>.Ok(c)
                : Result<char>.Ok('\0'));
}
