using System.Net.WebSockets;
using System.Text;
using Skald.IO;
using Skald.Sound;

namespace Skald.Web;

/// <summary>
/// Z-Machine v6 host for the browser. The server keeps the pixel window model (windows, cursor,
/// margins, word wrap, scrolling) and streams compact draw ops to a canvas in the client
/// (<see cref="GfxOpsMessage"/>). Metrics follow WinFrotz (Segoe UI 10pt = 13px proportional,
/// Consolas 7x17 fixed); proportional advances are measured by the client and sent back
/// (<see cref="GfxMetricsMessage"/>) so server layout and client drawing agree exactly.
/// Pictures sit at exact device pixels, scaled uniformly (erf = min(erfx, erfy)) like WinFrotz.
/// </summary>
public sealed class WebGraphicIO : WebSocketIO, IGraphicIO
{
    /// <summary>Default canvas font size in px (WinFrotz uses 13; 20 reads much better on a 1764 px wide canvas).</summary>
    public const int DefaultFontPx = 20;

    /// <summary>Canvas font size in px (8-40), chosen by the client's font-size setting when the game starts.</summary>
    public int FontPx { get; private set; }
    // Cell size scales with the font (13px = WinFrotz 7 x 17: Consolas '0' width / Segoe UI line height); the canvas stays ~1764 x 1105
    // (Reso aspect 1.6, erf 5.5125), so a bigger font means fewer columns/rows, not a bigger canvas.
    public int CellW { get; private set; }
    public int CellH { get; private set; }
    private int Cols { get; set; }
    private int Rows { get; set; }

    private sealed class Win
    {
        public int X, Y, W, H;          // 0-based device-pixel rect on the canvas
        public int LM, RM;              // margins in px
        public int CurX, CurY;          // cursor in px, relative to the window, 0-based
        public bool Wrap = true;
        public bool WrapSpace;   // Umbruch fiel auf ein Leerzeichen: ein weiteres am Zeilenanfang verwerfen
        public int Fg = 9, Bg = 2;   // Frotz colour codes; Infocom V6 default = white on black
    }

    private readonly Win[] _w = new Win[8];
    private int       _active;
    private TextStyle _style;
    private double    _picScale = 1.0;

    private readonly List<string>   _ops = new();
    private readonly StringBuilder  _word = new();
    private readonly StringBuilder  _run = new();
    private int    _runX, _runY, _runStyle, _runEndX;
    private string _runFg = "", _runBg = "";

    private int[] _roman = Array.Empty<int>(), _bold = Array.Empty<int>();
    private int   _other;
    private readonly ManualResetEventSlim _metricsReady = new(false);
    private static readonly string? TracePath = Environment.GetEnvironmentVariable("SKALD_WEBGFX_TRACE");

    public WebGraphicIO(WebSocket ws) : base(ws)
    {
        for (var i = 0; i < _w.Length; i++) _w[i] = new Win();
        SetFontPx(DefaultFontPx);
    }

    /// <summary>Sets the canvas font size (clamped to 8-40) and the derived cell/screen geometry. Call before the story boots.</summary>
    public void SetFontPx(int fontPx)
    {
        FontPx = Math.Clamp(fontPx, 8, 40);
        CellW = (int)Math.Round(7.0 * FontPx / 13);
        CellH = (int)Math.Round(17.0 * FontPx / 13);
        Cols = 1764 / CellW; Rows = 1105 / CellH;
        _other = CellW;
        _w[0].W = PixW; _w[0].H = PixH;
    }

    private static void Trace(string s) { if (TracePath is not null) try { File.AppendAllText(TracePath, s + "\n"); } catch { } }

    // ── Screen geometry ───────────────────────────────────────────────────

    public override int ScreenWidth  { get => Cols; set { } }
    public override int ScreenHeight { get => Rows; set { } }

    public int FontPixelWidth  => CellW;
    public int FontPixelHeight => CellH;
    public int TextPixelWidth(string text) { var w = 0; foreach (var c in text) w += Adv(c, RunStyle); return w; }
    public bool ManualWindow0Scroll { get; set; }
    public bool AmigaInterpreter { get; set; } = Environment.GetEnvironmentVariable("SKALD_WEBGFX_INTERP") != "6";   // WinFrotz default (registry Interpreter\Number = 4)
    public Action<int>? NewlineObserver { get; set; }

    private int PixW => Cols * CellW;
    private int PixH => Rows * CellH;

    public void SetPictureReference(int resoWidth, int resoHeight)
    {
        if (resoWidth <= 0 || resoHeight <= 0) return;
        _picScale = Math.Min(PixW / (double)resoWidth, PixH / (double)resoHeight);   // WinFrotz CalcScalingERF
        Trace($"Reso {resoWidth}x{resoHeight} erf={_picScale:F4}");
    }

    public (int width, int height) ScalePictureSize(int nativeWidth, int nativeHeight) =>
        (Math.Max(1, (int)(nativeWidth * _picScale)), Math.Max(1, (int)(nativeHeight * _picScale)));

    private readonly uint[] _screenPalette = new uint[16];
    private IReadOnlySet<int> _adaptive = new HashSet<int>();

    /// <summary>Optional gamma brightening (~0.82) as used by the terminal host; the browser reference (WinFrotz, Amiga) shows the raw palette.</summary>
    public bool PictureGamma { get; set; }   // WinFrotz (Amiga model) draws the raw Blorb palette
    /// <summary>ZorkZero: Z colour 9 (white) as background is the game grey #B5B5B5 in WinFrotz; Arthur/Shogun: real white.</summary>
    public bool WhiteIsGrey { get => _whiteIsGrey; set => _whiteIsGrey = value; }

    public void SetAdaptivePictures(IReadOnlySet<int> pictures)
    {
        _adaptive = pictures;
        Array.Clear(_screenPalette);
    }

    /// <summary>Tells the client to switch to the canvas renderer. Call after Boot, before the first output.</summary>
    public Task SendInitAsync(CancellationToken ct = default) =>
        SendMessage(new GfxInitMessage(PixW, PixH, CellW, CellH, "#FFFFFF", "#000000"), ct);

    public void SetMetrics(int[] roman, int[] bold, int other)
    {
        _roman = roman; _bold = bold.Length == roman.Length ? bold : roman; _other = Math.Max(1, other);
        _metricsReady.Set();
    }

    /// <summary>Run style for the client: TextStyle bits without Reverse, plus <see cref="GfxFontStyle"/> while font 3 is active.</summary>
    private int RunStyle => (int)(_style & ~TextStyle.Reverse) | (_gfxFont ? GfxFontStyle : 0);
    /// <summary>Style bit for V6 font 3: the client draws WinFrotz GfxFont bitmaps scaled to one cell (fixed width, like WinFrotz).</summary>
    private const int GfxFontStyle = 16;
    private bool _gfxFont;

    public bool SetGraphicsFont(bool on) { FlushWord(); _gfxFont = on; return true; }

    private int Adv(char c, int style)
    {
        if ((style & (8 | GfxFontStyle)) != 0) return CellW;
        if (!_metricsReady.IsSet && !_metricsReady.Wait(3000)) { _roman = _bold = Enumerable.Repeat(CellW, 95).ToArray(); _metricsReady.Set(); }
        var t = (style & 2) != 0 ? _bold : _roman;
        return c >= 32 && c <= 126 && t.Length == 95 ? t[c - 32] : _other;
    }

    // ── Op buffer ─────────────────────────────────────────────────────────

    private void AddOp(string op) { FlushRun(); _ops.Add(op); }

    private void FlushRun()
    {
        if (_run.Length == 0) return;
        Trace($"T x={_runX} y={_runY} win={_active} len={_run.Length} st={_runStyle} fg={_runFg} bg={_runBg} LM={_w[_active].LM} CurX={_w[_active].CurX} [{(_run.Length > 24 ? _run.ToString(0, 24) : _run.ToString())}]");
        _ops.Add($"T\t{_runX}\t{_runY}\t{_runStyle}\t{_runFg}\t{_runBg}\t{_run}");
        _run.Clear();
    }

    protected override void FlushPending()
    {
        FlushWord();
        FlushRun();
        if (_ops.Count == 0) return;
        var batch = _ops.ToArray();
        _ops.Clear();
        SendMessage(new GfxOpsMessage(batch)).GetAwaiter().GetResult();
    }

    /// <summary>Sends everything still buffered (call before the game-ended message).</summary>
    public void Flush() => FlushPending();

    // ── Colours (WinFrotz FrotzApp::m_colours, RGB5) ──────────────────────

    private static readonly ushort[] Rgb5 =
        { 0x0000, 0x001D, 0x0340, 0x03BD, 0x59A0, 0x7C1F, 0x77A0, 0x7FFF, 0x5AD6, 0x4631, 0x2D6B };   // Z colours 2..12

    private static string Hex(ushort c)
    {
        static int S(int v) => (int)Math.Round(v * 255 / 31.0, MidpointRounding.AwayFromZero);
        return $"#{S(c & 31):X2}{S((c >> 5) & 31):X2}{S((c >> 10) & 31):X2}";
    }

    private static readonly string[] Table = Rgb5.Select(Hex).ToArray();

    private static bool _whiteIsGrey = true;   // mirrors WhiteIsGrey (one game per process in practice)

    /// <summary>CSS colour for a Frotz colour code, or "" for TRANSPARENT (code 15 as background).</summary>
    private static string Css(int c, bool background)
    {
        if (c >= 0x10000) return "@" + (c - 0x10000);   // sampled pixel colour (client-side slot)
        if (background && c == 9 && _whiteIsGrey) return "#B5B5B5";
        if (c is >= 2 and <= 12) return Table[c - 2];
        if (c >= 16)   // 15-bit true colour (bbbbb ggggg rrrrr)
            return Hex((ushort)c);
        return background ? "#000000" : "#FFFFFF";
    }
    private (string fg, string bg, int style) Attr(Win w)
    {
        var fg = Css(w.Fg, false); var bg = Css(w.Bg, true);
        if ((_style & TextStyle.Reverse) != 0) (fg, bg) = (bg.Length == 0 ? "#000000" : bg, fg);
        return (fg, bg, RunStyle);
    }

    private static string Solid(int c) { var s = Css(c, true); return s.Length == 0 ? "#000000" : s; }

    // ── Text output ───────────────────────────────────────────────────────

    public override void Print(string text)
    {
        if (_active == 0) _transcript?.Write(text);   // Frotz: only window 0 is transcripted by default
        Emit(text);
        if (_ops.Count > 300) FlushPending();
    }

    public override void PrintLine() { if (_active == 0) _transcript?.WriteLine(); Emit("\n"); }

    private void Emit(string text)
    {
        var w = _w[_active];
        foreach (var ch in text)
        {
            if (ch == '\n') { FlushWord(); NewLine(w); }
            else if (ch == '\r') { }
            else if (ch == ' ') { FlushWord(); Put(w, ' '); }
            else _word.Append(ch);
        }
    }

    private int WordWidth(int style)
    {
        var sum = 0;
        foreach (var c in _word.ToString()) sum += Adv(c, style);
        return sum;
    }

    private void FlushWord()
    {
        if (_word.Length == 0) return;
        var w = _w[_active];
        var style = RunStyle;
        var s = _word.ToString();
        var width = WordWidth(style);
        _word.Clear();
        if (w.Wrap && w.CurX > w.LM && w.CurX + width > w.W - w.RM) NewLine(w);
        foreach (var c in s) Put(w, c);
    }

    private void Put(Win w, char ch)
    {
        var style = RunStyle;
        var a = Adv(ch, style);
        if (w.CurX + a > w.W - w.RM)
        {
            if (!w.Wrap) return;
            NewLine(w);
            if (ch == ' ') { w.WrapSpace = true; return; }   // Frotz screen_word: Leerzeichen am Umbruch nicht an den Zeilenanfang uebernehmen
        }
        if (ch == ' ' && w.WrapSpace && w.CurX == w.LM) return;   // zweites Leerzeichen von "Ende.  Weiter" (ZSCII 11) ebenfalls
        w.WrapSpace = false;
        int ax = w.X + w.CurX, ay = w.Y + w.CurY;
        var (fg, bg, st) = Attr(w);
        if (_run.Length > 0 && (ay != _runY || ax != _runEndX || st != _runStyle || fg != _runFg || bg != _runBg))
            FlushRun();
        if (_run.Length == 0) { _runX = ax; _runY = ay; _runStyle = st; _runFg = fg; _runBg = bg; }
        _run.Append(ch == '\t' ? ' ' : ch);
        w.CurX += a;
        _runEndX = w.X + w.CurX;
    }

    private void NewLine(Win w)
    {
        FlushRun();
        w.WrapSpace = false;
        w.CurX = w.LM;
        w.CurY += CellH;
        if (_active == 0 && w.CurY + CellH > w.H)
        {
            var dy = w.CurY + CellH - w.H;
            ScrollRect(w, dy);
            w.CurY -= dy;
        }
        Trace($"NL win={_active} CurY={w.CurY}");
        NewlineObserver?.Invoke(_active);
    }

    private void ScrollRect(Win w, int dy)
    {
        Trace($"Scroll win={Array.IndexOf(_w, w)} dy={dy}");
        AddOp($"S\t{w.X}\t{w.Y}\t{w.W}\t{w.H}\t{dy}\t{Solid(w.Bg)}");
    }

    private void Fill(int x, int y, int width, int height, string color) =>
        AddOp($"F\t{x}\t{y}\t{width}\t{height}\t{color}");

    // ── Style / colour / windows ──────────────────────────────────────────

    public override void SetTextStyle(TextStyle style) { FlushWord(); _style = style; }

    private bool _transparency = true;   // TRANSPARENT_FLAG: colour 15 as background is transparent

    /// <summary>Frotz z_set_colour: operands resolved against the window's current colour (V6: per window).</summary>
    public bool SetColourRaw(int window, ushort rfg, ushort rbg)
    {
        FlushWord();
        if (window is < 0 or > 7) window = _active;   // -3 = current window
        var w = _w[window];
        int fg = rfg == 0xFFFF ? Peek(w) : rfg, bg = rbg == 0xFFFF ? Peek(w) : rbg;   // -1 = colour of the pixel at the cursor (os_peek_colour)
        if (fg == 0) fg = w.Fg;
        if (bg == 0) bg = w.Bg;
        if (fg == 1) fg = 9;
        if (bg == 1) bg = 2;
        if (fg == 15) fg = w.Fg;
        if (bg == 15 && !_transparency) bg = w.Bg;
        w.Fg = fg; w.Bg = bg;
        GameOwnsColors = true;
        Trace($"SetColourRaw win={window} cur={_active} raw={rfg}/{rbg} -> {fg}/{bg}");
        return true;
    }

    private int _peekSeq;

    /// <summary>os_peek_colour: the client samples the canvas pixel at the cursor (in op order) into a named slot "@n".</summary>
    private int Peek(Win w)
    {
        var n = _peekSeq++;
        AddOp($"K\t{n}\t{w.X + w.CurX}\t{w.Y + w.CurY}");
        return 0x10000 + n;
    }

    public override void SetColor(ZColor fg, ZColor bg)
    {
        if (!AllowGameColors) return;
        FlushWord();
        var w = _w[_active];
        if (fg.Hex is null && fg.Index is >= 2 and <= 12) w.Fg = fg.Index;
        if (bg.Hex is null && bg.Index is >= 2 and <= 12) w.Bg = bg.Index;
        GameOwnsColors = true;
    }
    public override void ShowStatusLine(string left, string right) { }
    public override void SplitWindow(int lines) { }
    public override void SetBuffering(bool b) { }

    public override void SetWindow(int window)
    {
        FlushWord();
        Trace($"SetWindow {_active}->{window}");
        if (window is >= 0 and < 8) _active = window;
    }

    public override void EraseWindow(int window)
    {
        FlushWord();
        Trace($"EraseWindow {window}");
        if (window < 0)
        {
            _w7Pieces.Clear();
            Fill(0, 0, PixW, PixH, Solid(_w[0].Bg));
            foreach (var x in _w) { x.CurX = x.LM; x.CurY = 0; }
            return;
        }
        if (window >= 8) return;
        if (window == 7) _w7Pieces.Clear();
        var w = _w[window];
        Fill(w.X, w.Y, w.W, w.H, Solid(w.Bg));
        w.CurX = w.LM; w.CurY = 0; w.WrapSpace = false;
    }

    /// <summary>V6 positions in pixels (GetCursorPixels); print_table keeps its plain new lines here.</summary>
    public override (int row, int column)? GetCursor() => null;

    public override void SetCursor(int row, int column)
    {
        FlushWord();
        if (row is -1 or -2) return;   // cursor visibility toggle
        var w = _w[_active];
        w.CurY = Math.Max(0, row - 1);
        w.CurX = column < 0 ? Math.Max(0, w.W + column) : Math.Max(0, column - 1); w.WrapSpace = false;
        Trace($"SetCursor win={_active} row={row} col={column} -> ({w.CurX},{w.CurY})");
    }

    public override void EraseLine() => EraseLine(1);

    public void EraseLine(int pixels)
    {
        FlushWord();
        var w = _w[_active];
        var width = pixels <= 1 ? w.W - w.CurX : Math.Min(pixels, w.W - w.CurX);
        if (width > 0) Fill(w.X + w.CurX, w.Y + w.CurY, width, CellH, Solid(w.Bg));
    }

    public void ApplyWindowLayout(WindowLayout[] windows)
    {
        FlushWord();
        foreach (var l in windows)
        {
            if (l.Window is < 0 or >= 8) continue;
            var w = _w[l.Window];
            w.X = Math.Max(0, l.X - 1); w.Y = Math.Max(0, l.Y - 1);
            w.W = l.Width; w.H = l.Height;
            var oldLM = w.LM;
            w.LM = l.LeftMargin; w.RM = l.RightMargin;
            if (w.CurX == oldLM && oldLM != w.LM) w.CurX = w.LM;   // Zeilenanfang folgt dem Rand (WinFrotz: Margin-Reset nach Ueberschrift+Newline, Scullery)
            w.Wrap = l.Wrapping;
            if (l.Window == 0 && w.CurY + CellH > w.H) w.CurY = Math.Max(0, w.H - CellH);
            if (w.CurX < w.LM) w.CurX = w.LM;   // Frotz z_set_margins: protect the margin, move the cursor inside
            Trace($"Layout win={l.Window} X={l.X} Y={l.Y} W={l.Width} H={l.Height} LM={l.LeftMargin} RM={l.RightMargin} wrap={l.Wrapping}");
        }
    }

    public (int y, int x)? GetCursorPixels()
    {
        var w = _w[_active];
        var style = RunStyle;
        return (w.CurY + 1, w.CurX + (_word.Length > 0 ? WordWidth(style) : 0) + 1);
    }

    // ── Pictures ──────────────────────────────────────────────────────────

    public void DrawPicture(int picNum, byte[]? pngData, int x, int y)
    {
        FlushWord();
        Trace($"DrawPictureCall pic={picNum} win={_active} x={x} y={y} data={(pngData?.Length ?? -1)}");
        if (pngData is null || pngData.Length < 24) return;
        if (x >= 0x8000) x = 1;
        if (y >= 0x8000) y = 1;
        var w = _w[_active];
        var img = PngDecoder.Decode(pngData);
        if (img is null) return;
        var nw = img.Width; var nh = img.Height;
        var (sw, sh) = ScalePictureSize(nw, nh);
        var px = x == 0 ? w.X + w.CurX : w.X + x - 1;
        var py = y == 0 ? w.Y + w.CurY : w.Y + y - 1;
        // Palette handling must run on EVERY draw (indexed pictures update the shared screen palette), the
        // (possibly recoloured) RGBA is sent per draw when it differs from what the client already holds.
        _paletteChanged = false;
        var prepared = ApplyAdaptivePalette(img, picNum) ?? RemapEgaKeyColours(img);
        if (PictureGamma) prepared = ApplyWinFrotzGamma(prepared);
        Trace($"DrawPicture pic={picNum} win={_active} x={x} y={y} native={nw}x{nh} -> ({px},{py}) {sw}x{sh}");
        EmitPicture(prepared, px, py, sw, sh);
        // Shogun (no APal chunk): window-7 frame pieces (ornament pillars) are painted with the CURRENT shared palette
        // (WinFrotz: gold in the menu, blue once the storm picture has loaded its palette) -> redraw them on a palette change.
        if (IsShogun && _adaptive.Count == 0 && img.Indices is not null)
        {
            if (_active == 7)
            {
                if (x == 1 && y == 1) _w7Pieces.Clear();
                _w7Pieces.Add((img, px, py, sw, sh));
            }
            else if (_paletteChanged)
                foreach (var pc in _w7Pieces)
                {
                    var r = RecolourWithScreenPalette(pc.Img);
                    if (PictureGamma) r = ApplyWinFrotzGamma(r);
                    EmitPicture(r, pc.X, pc.Y, pc.W, pc.H);
                }
        }
    }

    /// <summary>Shogun: true when the game's own WinFrotz-style picture mapper applies (pic 3 also draws pic 59 at the right edge, pic 50 draws 61/62).</summary>
    public bool IsShogun { get; set; }
    private bool _paletteChanged;
    private readonly List<(PngDecoder.PngImage Img, int X, int Y, int W, int H)> _w7Pieces = new();

    /// <summary>Pixel-art scaler for pictures (SharpScaler family id, <see cref="PictureScaler.Off"/> = none); the client scales the remainder to the target size.</summary>
    public string Scaler { get; set; } = PictureScaler.Off;
    private readonly Dictionary<string, (PngDecoder.PngImage Img, string Key)> _scaledPics = new();

    private void EmitPicture(PngDecoder.PngImage prepared, int px, int py, int sw, int sh)
    {
        var src = prepared;
        string key;
        if (Scaler != PictureScaler.Off)
        {
            // Scaling is deterministic per (picture, target size): cache it, the scalers can be slow.
            var ck = $"{Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(prepared.Pixels))}|{Scaler}|{sw}x{sh}";
            if (!_scaledPics.TryGetValue(ck, out var s))
            {
                var img = PictureScaler.Apply(prepared, Scaler, sw, sh);
                _scaledPics[ck] = s = (img, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(img.Pixels)));
                Trace($"Scaler {Scaler} {prepared.Width}x{prepared.Height} -> {img.Width}x{img.Height} (target {sw}x{sh})");
            }
            (src, key) = s;
        }
        else key = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(prepared.Pixels));
        if (_sentPicKeys.Add(key))
            AddOp($"P\t{key}\t{src.Width}\t{src.Height}\t{Convert.ToBase64String(src.Pixels)}");
        AddOp($"D\t{key}\t{px}\t{py}\t{sw}\t{sh}");
    }

    private PngDecoder.PngImage RecolourWithScreenPalette(PngDecoder.PngImage img)
    {
        var p = new byte[img.Pixels.Length];
        for (var i = 0; i < img.Indices!.Length; i++)
        {
            if (img.Pixels[i * 4 + 3] == 0) continue;
            var c = _screenPalette[img.Indices[i] & 15];
            p[i * 4] = (byte)(c >> 16); p[i * 4 + 1] = (byte)(c >> 8); p[i * 4 + 2] = (byte)c; p[i * 4 + 3] = 255;
        }
        return new PngDecoder.PngImage(img.Width, img.Height, p);
    }

    private readonly HashSet<string> _sentPicKeys = new();

    // ── WinFrotz picture colour pipeline (ported from TerminalGraphicIO) ──

    private PngDecoder.PngImage? ApplyAdaptivePalette(PngDecoder.PngImage img, int picNum)
    {
        if (img.Indices is null || img.Palette is null) return null;
        var noApal = _adaptive.Count == 0;
        if (noApal)
        {
            SetScreenPalette(img);
            return null;
        }
        if (!_adaptive.Contains(picNum))
        {
            SetScreenPalette(img);
            return img;
        }
        var p = new byte[img.Pixels.Length];
        for (var i = 0; i < img.Indices.Length; i++)
        {
            if (img.Pixels[i * 4 + 3] == 0) continue;
            var c = _screenPalette[img.Indices[i] & 15];
            p[i * 4] = (byte)(c >> 16); p[i * 4 + 1] = (byte)(c >> 8); p[i * 4 + 2] = (byte)c; p[i * 4 + 3] = 255;
        }
        return new PngDecoder.PngImage(img.Width, img.Height, p);
    }

    private void SetScreenPalette(PngDecoder.PngImage img)
    {
        var n = Math.Min(16, img.Palette!.Length / 3);
        for (var i = 0; i < n; i++)
        {
            var nc = (uint)((img.Palette[i * 3] << 16) | (img.Palette[i * 3 + 1] << 8) | img.Palette[i * 3 + 2]);
            if (_screenPalette[i] != nc) _paletteChanged = true;
            _screenPalette[i] = nc;
        }
    }

    private static PngDecoder.PngImage RemapEgaKeyColours(PngDecoder.PngImage img)
    {
        var p = (byte[])img.Pixels.Clone();
        var isMarker = img.Width == 10 && img.Height == 7;
        var isRoomIcon = img.Width <= 32 && img.Height <= 32 && !isMarker;
        var isCompass = img.Width == 45 && img.Height == 40;
        for (var i = 0; i < p.Length; i += 4)
        {
            if (p[i + 3] == 0) continue;
            byte r = p[i], g = p[i + 1], b = p[i + 2];
            if (r == 170 && g == 170 && b == 170) { if (isCompass || isMarker) { p[i] = 68; p[i + 1] = 0; p[i + 2] = 0; } else if (isRoomIcon) p[i + 3] = 0; }
            else if (r == 170 && g == 0 && b == 0 && isMarker) p[i + 3] = 0;
            else if ((r == 170 && g == 170 && b == 0) || (r == 170 && g == 0 && b == 170)) { if (isRoomIcon) { p[i] = 102; p[i + 1] = 34; p[i + 2] = 0; } else { p[i] = 136; p[i + 1] = 68; p[i + 2] = 34; } }
            else if (r == 0 && g == 170 && b == 170) { p[i] = 204; p[i + 1] = 136; p[i + 2] = 102; }
        }
        return new PngDecoder.PngImage(img.Width, img.Height, p);
    }

    private static readonly byte[] GammaLut = BuildGammaLut(0.822);

    private static byte[] BuildGammaLut(double g)
    {
        var l = new byte[256];
        for (var i = 0; i < 256; i++) l[i] = (byte)Math.Clamp((int)Math.Round(255.0 * Math.Pow(i / 255.0, g)), 0, 255);
        return l;
    }

    private static PngDecoder.PngImage ApplyWinFrotzGamma(PngDecoder.PngImage im)
    {
        var p = (byte[])im.Pixels.Clone();
        for (var i = 0; i + 3 < p.Length; i += 4) { p[i] = GammaLut[p[i]]; p[i + 1] = GammaLut[p[i + 1]]; p[i + 2] = GammaLut[p[i + 2]]; }
        return new PngDecoder.PngImage(im.Width, im.Height, p);
    }
    public void ErasePictureArea(int x, int y, int height, int width)
    {
        FlushWord();
        var w = _w[_active];
        var px = x == 0 ? w.X + w.CurX : w.X + x - 1;
        var py = y == 0 ? w.Y + w.CurY : w.Y + y - 1;
        Fill(px, py, width, height, Solid(w.Bg));
    }

    public void ScrollWindowPixels(int window, int pixels)
    {
        FlushWord();
        if (window is < 0 or >= 8 || pixels == 0) return;
        ScrollRect(_w[window], pixels);
    }

    // ── [MORE] and input ──────────────────────────────────────────────────

    public void MorePrompt()
    {
        FlushWord();
        var w = _w[0];
        int ax = w.X + w.LM, ay = w.Y + Math.Min(w.CurY, Math.Max(0, w.H - CellH));
        var more = "[MORE]";
        var width = more.Sum(c => Adv(c, 0));
        AddOp($"T\t{ax}\t{ay}\t0\t{Css(w.Fg, false)}\t{Solid(w.Bg)}\t{more}");
        FlushPending();
        ReadCharAsync().GetAwaiter().GetResult();
        Fill(ax, ay, width, CellH, Solid(w.Bg));
    }

    protected override InputRequestMessage MakeInputRequest(string mode, int timeoutMs)
    {
        var w = _w[_active];
        var (fg, bg, st) = Attr(w);
        return new InputRequestMessage(mode, timeoutMs,
            CursorX: w.X + w.CurX, CursorY: w.Y + w.CurY, LimitX: w.X + w.W - w.RM,
            Style: st, FgColor: fg, BgColor: bg);
    }

    public override async Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs = 0, CancellationToken ct = default)
    {
        var r = await base.ReadLineAsync(maxChars, timeoutMs, ct);
        if (r.IsOk) { Emit(r.Value + "\n"); FlushWord(); }   // echo: persistent copy of the client's live text
        return r;
    }
}
