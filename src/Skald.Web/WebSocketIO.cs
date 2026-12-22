using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Skald.IO;

namespace Skald.Web;

/// <summary>
/// IZMachineIO adapter that routes all Z-Machine output to a WebSocket client
/// and reads all input from the WebSocket.
/// </summary>
public class WebSocketIO : IZMachineIO, IAsyncDisposable
{
    protected readonly WebSocket       _ws;
    private readonly SemaphoreSlim   _sendLock = new(1, 1);
    private readonly Channel<string> _inputChannel;
    private          TextStyle       _style = TextStyle.Roman;
    private          ZColor          _fg    = ZColor.Default;
    private          ZColor          _bg    = ZColor.Default;
    protected          TextWriter?     _transcript;
    protected          TextWriter?     _commandRecord;

    // ── Dialog support ────────────────────────────────────────────────────
    // RunLoop calls RequestDialogAsync via GetAwaiter().GetResult() (sync-over-async
    // on a thread-pool thread is safe here — no SynchronizationContext in Task.Run).
    // ReceiveLoop calls CompleteDialog from a different thread, so we use Volatile.
    private TaskCompletionSource<string?>? _dialogTcs;

    private static Channel<string> MakeChannel() =>
        Channel.CreateUnbounded<string>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    public WebSocketIO(WebSocket ws)
    {
        _ws           = ws;
        _inputChannel = MakeChannel();
    }

    // ── IZMachineIO ───────────────────────────────────────────────────────

    public virtual int ScreenWidth    { get; set; } = 80;
    public virtual int ScreenHeight   { get; set; } = 25;
    public bool SupportsColor  => true;
    public bool GameOwnsColors { get; set; }
    /// <summary>
    /// When false the game's @set_colour calls are silently ignored and the
    /// client renders with its default / theme palette (accessibility mode).
    /// Mirrors InterpreterConfig.AllowGameColors. Defaults to true.
    /// </summary>
    public bool AllowGameColors { get; set; } = true;

    // ── Upper window (window 1, V4+): a fixed-pitch grid sent to the client before each input ──
    private int _window, _upperRows, _curRow, _curCol;
    private char[][] _grid = [];
    private bool[][] _rev  = [];
    private char[][] _attr = [];                       // per cell: index into _palette ('0' = default colours)
    private readonly List<string> _palette = ["|"];    // "fg|bg" CSS pairs the game set with set_colour
    private bool _upperDirty;

    private void UpperPut(string text)
    {
        foreach (var ch in text)
        {
            if (ch == '\n') { _curRow++; _curCol = 0; continue; }
            if (_curRow < _upperRows && _curCol < ScreenWidth)
            {
                _upperPics = Keep(p => _curRow < p.Row || _curRow >= p.Row + p.Rows || _curCol < p.Col || _curCol >= p.Col + p.Cols);
                _grid[_curRow][_curCol] = ch;
                _rev[_curRow][_curCol]  = (_style & TextStyle.Reverse) != 0;
                _attr[_curRow][_curCol] = ColourAttr();
            }
            _curCol++;
        }
        _upperDirty = true;
    }

    private void UpperClear(int fromRow = 0)
    {
        _upperPics = Keep(p => p.Row + p.Rows <= fromRow);
        for (var r = fromRow; r < _upperRows; r++) { Array.Fill(_grid[r], ' '); Array.Fill(_rev[r], false); Array.Fill(_attr[r], ColourAttr()); }
        _upperDirty = true;
    }

    /// <summary>Sends the upper window when it changed (called before every input request).</summary>
    protected void FlushUpper()
    {
        if (!_upperDirty) return;
        _upperDirty = false;
        SendMessage(new UpperWindowMessage(
            _grid.Select(r => new string(r).TrimEnd()).ToArray(),
            _rev.Select(r => new string(r.Select(b => b ? '1' : '0').ToArray()).TrimEnd('0')).ToArray(),
            _attr.Select(r => new string(r).TrimEnd('0')).ToArray(),
            _palette.ToArray(), _upperPics)).GetAwaiter().GetResult();
    }

    /// <summary>Palette index (as char '0'..) of the current game colours; '0' = theme default.</summary>
    private char ColourAttr() => Pal(_fg, _bg);

    /// <summary>Palette index of a colour pair (true colours included); '0' = theme default.</summary>
    private char Pal(ZColor fg, ZColor bg)
    {
        static string Css(ZColor c) => c.Index > 1 || c.Hex != null ? c.ToCss() : "";
        if (!AllowGameColors) return '0';
        var key = $"{Css(fg)}|{Css(bg)}";
        var i = _palette.IndexOf(key);
        if (i < 0) { if (_palette.Count >= 70) return '0'; _palette.Add(key); i = _palette.Count - 1; }   // shortcut: 70 pairs max, then default
        return (char)('0' + i);
    }

    public virtual void Print(string text)
    {
        if (_window == 1 && _upperRows > 0) { UpperPut(text); return; }
        _transcript?.Write(text);
        SendMessage(new GameOutputMessage(
            Text:    text,
            Style:   (int)_style,
            FgColor: _style != TextStyle.Roman || _fg.Index != 1 ? _fg.ToCss() : "",
            BgColor: _bg.Index != 1 ? _bg.ToCss() : "")).GetAwaiter().GetResult();
    }

    /// <summary>TADS WebUI: the game's HTTP server listens where the web server does (SKALD_WEB_BIND, default all interfaces).</summary>
    public System.Net.IPAddress WebUiBind =>
        System.Net.IPAddress.TryParse(Environment.GetEnvironmentVariable("SKALD_WEB_BIND"), out var b) ? b : System.Net.IPAddress.Any;

    public void OpenWebUi(int port, string path) => SendMessage(new WebUiMessage(port, path)).GetAwaiter().GetResult();

    /// <summary>TADS link: text the client makes clickable; a click sends <paramref name="href"/> as input.</summary>
    public bool LinksClickable => true;

    string? _click;
    public string? TakeClick() { var c = _click; _click = null; return c; }

    bool _noEcho;
    public void SetInputEcho(bool on) => _noEcho = !on;

    public bool MouseClickable => true;
    bool _mouseOn;
    public void SetMouseInput(bool on)
    {
        if (on == _mouseOn) return;
        _mouseOn = on;
        SendMessage(new MouseModeMessage(on)).GetAwaiter().GetResult();
    }

    public virtual void PrintLink(string text, string href)
    {
        if (_window == 1 && _upperRows > 0) { UpperPut(text); return; }
        _transcript?.Write(text);
        SendMessage(new GameOutputMessage(Text: text, Style: (int)_style, FgColor: _fg.Index != 1 ? _fg.ToCss() : "",
            BgColor: _bg.Index != 1 ? _bg.ToCss() : "", Link: href)).GetAwaiter().GetResult();
    }

    // ── TADS banners: cells kept beside/below the main text become panels around it ──
    private int _mLeft, _mRight, _mBottom;

    public virtual bool SetTextMargins(int left, int right, int bottom)
    {
        (_mLeft, _mRight, _mBottom) = (left, right, bottom);
        if (left == 0 && right == 0 && bottom == 0) SendMessage(new BannerPanelsMessage(null, null, null, [])).GetAwaiter().GetResult();
        return true;
    }

    /// <summary>Banner cells: rows of the upper window go into its grid, rows beside/below the main text into panels. Sent at once,
    /// so banner animations (timeDelay without input) show in the browser too.</summary>
    public virtual void DrawScreenRows(IReadOnlyList<ScreenRow> rows)
    {
        var mainEnd = ScreenHeight - _mBottom;   // last row of the main text (1-based)
        List<ScreenRow> left = [], right = [], bottom = [];
        foreach (var row in rows)
        {
            if (row.Runs.Count == 0) continue;
            if (row.Row <= _upperRows)
            {
                var (r, c) = (row.Row - 1, row.Col - 1);
                foreach (var run in row.Runs)
                    foreach (var ch in run.Text)
                    {
                        if (r >= 0 && c >= 0 && c < _grid[r].Length)
                        { _grid[r][c] = ch; _rev[r][c] = (run.Style & TextStyle.Reverse) != 0; _attr[r][c] = Pal(run.Fg, run.Bg); }
                        c++;
                    }
            }
            else if (row.Row > mainEnd) bottom.Add(row);
            else if (row.Col == 1 && _mLeft > 0) left.Add(row);
            else right.Add(row);
        }
        _upperDirty = true;
        _upperPics = _framePics.Count > 0 ? [.. _framePics] : null;   // the host draws every picture with each frame
        _framePics.Clear();
        FlushUpper();
        if (_upperPics is { } sent) _upperPics = [.. sent.Select(p => p with { Image = null })];   // data URLs only once
        if (left.Count + right.Count + bottom.Count + _cellPics.Count > 0)
            SendMessage(new BannerPanelsMessage(Panel(left, "left"), Panel(right, "right"), Panel(bottom, "bottom"), _palette.ToArray())).GetAwaiter().GetResult();
        _cellPics.Clear();
    }

    private PanelGrid? Panel(List<ScreenRow> rows, string side)
    {
        var pic = _cellPics.GetValueOrDefault(side);
        if (rows.Count == 0 && pic.Name is null) return null;
        var url = pic.Name is not null && _sentPics.Add(pic.Name) ? WebSocketHandler.DataUrl(pic.Data, pic.Name) : null;
        return new(
            rows.Select(r => string.Concat(r.Runs.Select(x => x.Text))).ToArray(),
            rows.Select(r => string.Concat(r.Runs.Select(x => new string((x.Style & TextStyle.Reverse) != 0 ? '1' : '0', x.Text.Length)))).ToArray(),
            rows.Select(r => string.Concat(r.Runs.Select(x => new string(Pal(x.Fg, x.Bg), x.Text.Length)))).ToArray(),
            pic.Name, url, rows.Count > 0 ? rows.Min(r => r.Row) : 0, rows.Count > 0 ? rows[0].Col : 1);
    }

    // Banner pictures of the next DrawScreenRows by panel; names already sent to the browser (it keeps their data URLs)
    private readonly Dictionary<string, (string Name, byte[] Data)> _cellPics = [];
    private readonly HashSet<string> _sentPics = [];

    public virtual void DrawCellPicture(int row, int col, int cols, int rows, byte[] data, string name)
    {
        if (row <= _upperRows) _framePics.Add(new UpperPicture(row - 1, col - 1, cols, rows, name, _sentPics.Add(name) ? WebSocketHandler.DataUrl(data, name) : null));
        else _cellPics[row > ScreenHeight - _mBottom ? "bottom" : col == 1 && _mLeft > 0 ? "left" : "right"] = (name, data);
    }

    // Pictures in the upper window: those of the frame being drawn, and those shown (sent with every upper-window message)
    private readonly List<UpperPicture> _framePics = [];
    private UpperPicture[]? _upperPics;

    /// <summary>A Hugo window picture (1-based cell rectangle): stays in the upper window until text or a clear covers it.</summary>
    public void ShowWindowPicture(byte[] data, int left, int top, int right, int bottom)
    {
        var name = "hugo" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        var picture = new UpperPicture(top - 1, left - 1, right - left + 1, bottom - top + 1, name,
            _sentPics.Add(name) ? WebSocketHandler.DataUrl(data, "") : null, Fit: true);
        _upperPics = [.. Keep(p => p.Row >= bottom || p.Row + p.Rows < top || p.Col >= right || p.Col + p.Cols < left) ?? [], picture];
        _upperDirty = true;
        FlushUpper();
        _upperPics = [.. _upperPics.Select(p => p with { Image = null })];   // data URLs only once
    }

    /// <summary>The Hugo pictures that stay; the TADS ones are replaced with every frame anyway.</summary>
    private UpperPicture[]? Keep(Func<UpperPicture, bool> stays) =>
        _upperPics is { Length: > 0 } all ? [.. all.Where(p => !p.Fit || stays(p))] : _upperPics;

    public virtual void PrintLine()
    {
        if (_window == 1 && _upperRows > 0) { UpperPut("\n"); return; }
        _transcript?.WriteLine();
        SendMessage(new GameOutputMessage(Text: "\n")).GetAwaiter().GetResult();
    }

    public virtual void SetTextStyle(TextStyle style) => _style = style;

    public virtual void SetColor(ZColor fg, ZColor bg)
    {
        if (!AllowGameColors) return;
        _fg = fg; _bg = bg;
        GameOwnsColors = true;
    }

    public virtual void ShowStatusLine(string left, string right) =>
        SendMessage(new StatusLineMessage(left, right)).GetAwaiter().GetResult();

    public virtual void SplitWindow(int lines)
    {
        lines = Math.Clamp(lines, 0, ScreenHeight);
        var w = Math.Max(1, ScreenWidth);
        _grid = Enumerable.Range(0, lines).Select(r => r < _grid.Length ? _grid[r] : Enumerable.Repeat(' ', w).ToArray()).ToArray();
        _rev  = Enumerable.Range(0, lines).Select(r => r < _rev.Length  ? _rev[r]  : new bool[w]).ToArray();
        _attr = Enumerable.Range(0, lines).Select(r => r < _attr.Length ? _attr[r] : Enumerable.Repeat('0', w).ToArray()).ToArray();
        _upperRows = lines;
        _upperPics = Keep(p => p.Row + p.Rows <= lines);
        _upperDirty = true;
    }

    public virtual void SetWindow(int window)
    {
        _window = window;
        if (window == 1) _curRow = _curCol = 0;   // spec 8.7.2: selecting the upper window homes its cursor
    }

    public virtual void EraseWindow(int window)
    {
        if (window == 1) { UpperClear(); return; }
        if (window == -1) SplitWindow(0);
        if (window == -2) UpperClear();
        // erase fills with the current background colour (Z-Machine spec 8.7.3)
        SendMessage(new GameOutputMessage(Text: "", BgColor: _bg.Index != 1 ? _bg.ToCss() : "", Clear: true)).GetAwaiter().GetResult();
    }

    public virtual void SetCursor(int r, int c)
    {
        if (_window == 1) { _curRow = r - 1; _curCol = c - 1; }
        else if (MainCursor && r > _upperRows) SendMessage(new MainCursorMessage(r - _upperRows - 1, c - 1)).GetAwaiter().GetResult();
    }

    /// <summary>Set for games that position the cursor in the main window (Hugo menus).</summary>
    public bool MainCursor { get; set; }

    /// <summary>Known only in the upper window (fixed grid); the lower window is a flowing text stream.</summary>
    public virtual (int row, int column)? GetCursor() =>
        _window == 1 && _upperRows > 0 ? (_curRow + 1, _curCol + 1) : null;

    public virtual void EraseLine()
    {
        if (_window != 1 || _curRow < 0 || _curRow >= _upperRows) return;
        for (var c = Math.Max(0, _curCol); c < _grid[_curRow].Length; c++) { _grid[_curRow][c] = ' '; _rev[_curRow][c] = false; _attr[_curRow][c] = ColourAttr(); }
        _upperDirty = true;
    }
    public virtual void SetBuffering(bool b)    { }

    public void SetTranscript(TextWriter? w)       => _transcript    = w;
    public void SetCommandRecording(TextWriter? w) => _commandRecord = w;
    public void SetCommandPlayback(TextReader? r)  { }

    public virtual async Task<Result<string>> ReadLineAsync(
        int maxChars, int timeoutMs = 0, CancellationToken ct = default)
    {
        FlushPending(); await SendMessage(MakeInputRequest("line", timeoutMs) with { NoEcho = _noEcho }, ct);
        try
        {
            using var linked = timeoutMs > 0
                ? CancellationTokenSource.CreateLinkedTokenSource(ct) : null;
            if (linked != null) linked.CancelAfter(timeoutMs);
            var token = linked?.Token ?? ct;

            var input = await _inputChannel.Reader.ReadAsync(token);
            if (input.Length > maxChars && !input.StartsWith("glk-", StringComparison.Ordinal)) input = input[..maxChars];   // glk-link:/glk-mouse: are clicks, not typed text
            if (!input.StartsWith("glk-", StringComparison.Ordinal)) _transcript?.WriteLine(input);
            _commandRecord?.WriteLine(input);
            return Result<string>.Ok(input);
        }
        catch (OperationCanceledException) { return Result<string>.Ok(string.Empty); }
        catch (ChannelClosedException) { return Result<string>.Fail("connection closed"); }
    }

    public virtual async Task<Result<char>> ReadCharAsync(
        int timeoutMs = 0, CancellationToken ct = default)
    {
        FlushPending(); await SendMessage(MakeInputRequest("char", timeoutMs), ct);
        try
        {
            using var linked = timeoutMs > 0
                ? CancellationTokenSource.CreateLinkedTokenSource(ct) : null;
            if (linked != null) linked.CancelAfter(timeoutMs);
            var token = linked?.Token ?? ct;

            var s = await _inputChannel.Reader.ReadAsync(token);
            if (s.StartsWith("glk-mouse:", StringComparison.Ordinal)) { _click = s; return Result<char>.Ok('\uFFFE'); }
            var c = s.Length > 0 ? s[0] : '\0';
            // Single-char input also belongs in transcript / command record.
            if (c != '\0')
            {
                _transcript?.Write(c);
                _commandRecord?.Write(c);
            }
            return Result<char>.Ok(c);
        }
        catch (OperationCanceledException) { return Result<char>.Ok('\0'); }
        catch (ChannelClosedException) { return Result<char>.Fail("connection closed"); }
    }

    /// <summary>Hook: subclasses flush buffered output before an input request is sent.</summary>
    protected virtual void FlushPending() => FlushUpper();
    protected virtual InputRequestMessage MakeInputRequest(string mode, int timeoutMs) => new(mode, timeoutMs);

    // ── Input feed ────────────────────────────────────────────────────────

    /// <summary>Feeds a line of input into the machine's input channel.</summary>
    public void FeedInput(string text) => _inputChannel.Writer.TryWrite(text);

    private volatile bool _inputEnded;
    public bool InputEnded => _inputEnded;

    /// <summary>The client is gone: pending and later reads fail, a pending dialog counts as cancelled,
    /// so the game thread waiting for input ends instead of blocking forever.</summary>
    public void EndInput()
    {
        _inputEnded = true;
        _inputChannel.Writer.TryComplete();
        CompleteDialog(null);
    }

    // ── Dialog ────────────────────────────────────────────────────────────

    /// <summary>
    /// Sends a dialog-request to the client and waits for the user's response.
    /// Returns the selected slot name/path, or null if the user cancelled.
    /// Called synchronously (via GetAwaiter().GetResult()) from game callbacks.
    /// </summary>
    public async Task<string?> RequestDialogAsync(
        string    kind,
        string    defaultName,
        string[]  slots,
        CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _dialogTcs, tcs);
        try
        {
            if (_inputEnded) return null;
            await SendMessage(new DialogRequestMessage(kind, defaultName, slots), ct);
            return await tcs.Task.WaitAsync(ct);
        }
        catch (OperationCanceledException) { return null; }
        finally { Volatile.Write(ref _dialogTcs, null); }
    }

    /// <summary>Called from ReceiveLoop when a dialog-response arrives.</summary>
    public void CompleteDialog(string? value) =>
        Volatile.Read(ref _dialogTcs)?.TrySetResult(value);

    // ── Send helpers ──────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions _jsonOpts = WsJsonContext.Default.Options;

    public async Task SendMessage(ServerMessage msg, CancellationToken ct = default)
    {
        if (_ws.State != WebSocketState.Open) return;

        var json  = JsonSerializer.Serialize<ServerMessage>(msg, _jsonOpts);
        var bytes = Encoding.UTF8.GetBytes(json);

        await _sendLock.WaitAsync(ct);
        try
        {
            await _ws.SendAsync(
                new ArraySegment<byte>(bytes),
                WebSocketMessageType.Text,
                endOfMessage: true, ct);
        }
        finally { _sendLock.Release(); }
    }

    /// <summary>Sends a sound command after the pending output, so the text that triggers a sound is shown first.</summary>
    public void SendSound(SoundMessage msg) { FlushPending(); SendMessage(msg).GetAwaiter().GetResult(); }

    public async Task SendError(string text, CancellationToken ct = default) =>
        await SendMessage(new ErrorMessage(text), ct);

    public async ValueTask DisposeAsync()
    {
        _inputChannel.Writer.TryComplete();
        _sendLock.Dispose();
        await Task.CompletedTask;
    }
}
