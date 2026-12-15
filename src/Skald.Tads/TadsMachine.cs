using System.Net;
using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Tads;

/// <summary>
/// TADS 3 story (.t3) as a Skald machine: runs <see cref="T3Vm"/> and sends its output through
/// <see cref="IZMachineIO"/>, so Terminal and Web play it like a Z-machine story with a status line.
/// The HTML in TADS output becomes text with styles, colours and links; pictures and sounds go to <see cref="OnPicture"/>
/// and <see cref="OnSound"/>, tables are laid out as text columns.
/// </summary>
public sealed class TadsMachine(IZMachineIO io, string storyPath, string fileDir) : MachinePluginBase
{
    T3Vm? _vm;
    HtmlText _html = null!;   // set in Boot (needs this machine for resources and media callbacks)

    /// <summary>&lt;img src&gt; in the main window: the resource bytes (PNG or JPEG), its name, and whether it is inside &lt;center&gt;.
    /// Unset: pictures are skipped.</summary>
    public Action<byte[], string, bool>? OnPicture { get; set; }

    /// <summary>Sounds to play or stop per layer (Data null = stop, fading over FadeOut seconds), timed by the layer queues of
    /// <see cref="TadsSoundQueue"/>. Unset: sounds are skipped.</summary>
    public Action<TadsSound>? OnSound { get; set; }

    /// <summary>Length of one pass of a sound in seconds (null = unknown); the layer queues need it to know when a sound ends.</summary>
    public Func<byte[], double?>? SoundLength { get; set; }

    static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    TadsSoundQueue? _sounds;
    internal TadsSoundQueue Sounds => _sounds ??= new TadsSoundQueue(s => OnSound?.Invoke(s), d => SoundLength?.Invoke(d), () => Clock.Elapsed.TotalSeconds);
    readonly string _gameId = Path.GetFileNameWithoutExtension(storyPath);

    /// <summary>Save dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }

    /// <summary>Restore dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    /// <summary>Saved-game slot names of this game (SAVE\&lt;game&gt;_&lt;slot&gt;.t3sav), newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(fileDir)
            ? new DirectoryInfo(fileDir).GetFiles($"{_gameId}_*.t3sav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    /// <summary>inputFile from the game: only saved games (file type 15) get a slot; other files (transcripts, scripts) are cancelled.</summary>
    string? PickFile(string prompt, int dialogType, int fileType)
    {
        if (fileType != 15) return null;
        _html.Flush();
        string? name;
        if ((dialogType == 1 ? OnRestorePrompt : OnSavePrompt) is { } dialog) name = dialog(ListSlots());
        else
        {
            io.Print(HtmlText.Plain(prompt) + " ");
            var r = io.ReadLineAsync(64).GetAwaiter().GetResult();
            _html.AfterInput();
            name = r.IsOk ? r.Value : null;
        }
        if (string.IsNullOrWhiteSpace(name)) return null;
        var safe = new string(name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        return Path.Combine(fileDir, $"{_gameId}_{safe}.t3sav");
    }

    public override byte Version => 3;   // screen model of a V3 story: status line on top, text below

    public static bool IsT3Story(ReadOnlySpan<byte> data) => data.Length >= 11 && data[..11].SequenceEqual("T3-image\r\n\x1a"u8);

    public override Result Boot(byte[] storyData)
    {
        var img = T3Image.Load(storyData);
        if (!img.IsOk) return Result.Fail(img.Error);
        var res = img.Value!.LoadExternalResources(storyPath);
        if (!res.IsOk) return res;
        Directory.CreateDirectory(fileDir);
        _html = new HtmlText(io, this);
        _vm = new T3Vm(img.Value!)
        {
            FileDir = fileDir,
            ResourceDir = Path.GetDirectoryName(Path.GetFullPath(storyPath)),
            Output = _html.Write,
            Input = () => { _html.Flush(); RenderBanners(); var r = io.ReadLineAsync(255).GetAwaiter().GetResult(); _html.AfterInput(); if (r.IsOk && r.Value is { } typed) _html.LogInput(typed); return r.IsOk ? r.Value : null; },
            ReadKey = ReadKey,
            OnBannerFlush = () => { _html.Flush(); RenderBanners(); },
            OnClearScreen = () => { _html.Flush(); _html.ClearLog(); io.EraseWindow(0); },
            Delay = ms => Thread.Sleep(Math.Clamp(ms, 0, 5000)),
            OnStatus = (l, r) => io.ShowStatusLine(HtmlText.Plain(l), HtmlText.Plain(r)),
            InputFile = PickFile,
            ImageId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(storyData)),
            NetBind = io.WebUiBind,
            OnConnectWebUI = (port, path) => { _html.Flush(); io.OpenWebUi(port, path); },
            NetClosed = () => io.InputEnded,
        };
        if (int.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed) && seed != 0) { _vm.Random = new Random(seed); _vm.FixedSeed = seed; }
        SetScreenSize();
        io.SplitWindow(1);
        return Result.Ok();
    }

    /// <summary>Runs the whole program (input is read inside); false = the game ended.</summary>
    public override Result<bool> Step()
    {
        if (_vm is null) return Result<bool>.Fail("not booted");
        // ends of queued sounds; an exception in a timer callback would end the process, a failing sound must not
        using var soundTimer = new Timer(_ => { try { if (_sounds?.Busy == true) _sounds.Tick(); } catch { } }, null, 100, 100);
        try { _vm.Run([storyPath]); }
        catch (T3FatalException ex) { _html.Flush(); return Result<bool>.Fail("TADS: " + ex.Message); }
        finally { _vm.StopNet(); }
        _html.Flush();
        return Result<bool>.Ok(false);
    }

    /// <summary>Key for inputKey/inputEvent: Z-machine key codes to TADS key names; "" = timeout, null = end of input.</summary>
    string? ReadKey(int timeoutMs)
    {
        _html.Flush();
        RenderBanners();
        var r = io.ReadCharAsync(timeoutMs).GetAwaiter().GetResult();
        if (!r.IsOk) return null;
        return r.Value switch
        {
            '\0' => timeoutMs > 0 ? "" : null,   // no timeout asked: the host has no more input
            '\r' or '\n' => "\n",
            (char)129 => "[up]", (char)130 => "[down]", (char)131 => "[left]", (char)132 => "[right]",
            (char)27 => "[esc]", (char)8 or (char)127 => "[bksp]",
            var c => c.ToString(),
        };
    }

    /// <summary>The VM lays out its banners on the screen less one row, so the main window always keeps a line.</summary>
    void SetScreenSize() => _vm!.ScreenSize = (Math.Max(1, io.ScreenWidth), Math.Max(2, io.ScreenHeight) - 1);

    internal T3Vm? Vm => _vm;   // tests
    int _bannerRows = -1;         // rows of the upper window drawn from banners; -1 = no banners yet (status line of the boot split)
    T3Cell[][]? _drawn;            // rows above the main window last drawn, to redraw only what changed
    (int L, int R, int B) _margins;
    bool _sideOk;                  // the host keeps the margins beside/below the main window free

    /// <summary>Draws the banners: the rows above the main window into the upper window (only rows that changed), and when the host
    /// supports margins the banners beside and below it. Those are drawn every time: scrolling the main window moves the cells
    /// beside it along. The host's main window is one row taller than the VM's (see <see cref="SetScreenSize"/>), so rows below
    /// it are one row further down.</summary>
    internal void RenderBanners()
    {
        if (_vm is null || (!_vm.HasBanners && _bannerRows < 0)) return;
        SetScreenSize();
        var f = _vm.ComposeBanners();
        var g = f.Cells;
        int rows = g.GetLength(0), cols = g.GetLength(1), top = f.Y;
        var margins = (f.X, cols - f.X - f.W, rows - f.Y - f.H);
        if (top != _bannerRows) { io.SplitWindow(top); _bannerRows = top; _drawn = null; }
        if (margins != _margins)
        {
            _sideOk = io.SetTextMargins(margins.Item1, margins.Item2, margins.Item3);
            _margins = margins;
            if (_sideOk && io.MarginsKeepWrittenText) _html.Replay();   // text written before the banner appeared would lie under it
        }
        var draw = new List<ScreenRow>();
        var drawn = new T3Cell[top][];
        // pictures above the main window are drawn every time like those beside it; their cells are left out of the text rows
        var pictures = f.Pictures.Where(p => p.Y + p.H <= top).ToList();
        bool Covered(int r, int c0, int c1) => pictures.Any(p => r >= p.Y && r < p.Y + p.H && c0 >= p.X && c1 <= p.X + p.W);
        for (var r = 0; r < top; r++)
        {
            drawn[r] = Enumerable.Range(0, cols).Select(c => g[r, c]).ToArray();
            if (_drawn is { } d && r < d.Length && d[r].AsSpan().SequenceEqual(drawn[r])) continue;
            if (pictures.FirstOrDefault(p => r >= p.Y && r < p.Y + p.H) is { } pic)
            {
                if (pic.X > 0) draw.Add(new ScreenRow(r + 1, 1, Runs(g, r, 0, pic.X)));
                if (pic.X + pic.W < cols) draw.Add(new ScreenRow(r + 1, pic.X + pic.W + 1, Runs(g, r, pic.X + pic.W, cols)));
                continue;
            }
            draw.Add(new ScreenRow(r + 1, 1, Runs(g, r, 0, cols)));
        }
        _drawn = drawn;
        if (_sideOk)
        {
            pictures.AddRange(f.Pictures.Where(p => p.Y >= top && (p.X + p.W <= f.X || p.X >= f.X + f.W || p.Y >= top + f.H)));
            for (var r = top; r < top + f.H; r++)
            {
                if (f.X > 0 && !Covered(r, 0, f.X)) draw.Add(new ScreenRow(r + 1, 1, Runs(g, r, 0, f.X)));
                if (f.X + f.W < cols && !Covered(r, f.X + f.W, cols)) draw.Add(new ScreenRow(r + 1, f.X + f.W + 1, Runs(g, r, f.X + f.W, cols)));
            }
            for (var r = top + f.H; r < rows; r++) if (!Covered(r, 0, cols)) draw.Add(new ScreenRow(r + 2, 1, Runs(g, r, 0, cols)));
        }
        if (draw.Count == 0 && pictures.Count == 0) return;
        foreach (var p in pictures)
            if (_vm.FindResource(p.Src) is { } data)
                io.DrawCellPicture(p.Y + (p.Y >= top + f.H ? 2 : 1), p.X + 1, p.W, p.H, data.ToArray(), p.Src);
        io.SetWindow(1);
        io.DrawScreenRows(draw);
        io.SetTextStyle(TextStyle.Roman);
        io.SetColor(ZColor.Default, ZColor.Default);
        io.SetWindow(0);
    }

    /// <summary>Cells [from, to) of a row as runs of one look.</summary>
    static List<ScreenRun> Runs(T3Cell[,] g, int r, int from, int to)
    {
        var runs = new List<ScreenRun>();
        for (var c = from; c < to;)
        {
            var look = CellLook(g[r, c]);
            var run = new StringBuilder();
            for (; c < to && CellLook(g[r, c]) == look; c++) run.Append(g[r, c].Ch);
            runs.Add(new ScreenRun(run.ToString(), look.Fg, look.Bg, look.Style));
        }
        return runs;
    }

    /// <summary>Colours and style of a cell: RGB as hex, Text/TextBg as the default colours, the status colours as reverse video.</summary>
    static (ZColor Fg, ZColor Bg, TextStyle Style) CellLook(T3Cell c)
    {
        var status = c.Bg == T3Vm.ColorStatusBg || c.Fg == T3Vm.ColorStatusText;
        var style = (status ? TextStyle.Reverse : 0) | (c.Bold ? TextStyle.Bold : 0) | (c.Italic ? TextStyle.Italic : 0);
        static ZColor Z(int v) => v is >= 0 and <= 0xFFFFFF ? ZColor.FromHex($"#{v:X6}") : ZColor.Default;
        return status ? (ZColor.Default, ZColor.Default, style) : (Z(c.Fg), Z(c.Bg), style);
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("TADS 3: saving is not supported yet");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("TADS 3: saving is not supported yet");
    public override Result Restart() => Result.Fail("TADS 3: restart is not supported yet");

    /// <summary>TADS HTML to IZMachineIO: tags set styles, colours, links or line breaks, entities become characters, spaces collapse;
    /// &lt;img&gt; and &lt;sound&gt; go to the machine's media callbacks, tables are laid out as text columns.</summary>
    /// <remarks>shortcut: an entity split across two output calls is not decoded; buffer text up to ';' if that shows up.
    /// shortcut: text inside tables loses styles and links, &lt;body&gt; colours are ignored (the host theme stays); add them when a game needs it.</remarks>
    internal sealed class HtmlText(IZMachineIO io, TadsMachine owner)
    {
        readonly StringBuilder _line = new(), _tag = new(), _pending = new();
        bool _inTag, _space = true, _atLineStart = true, _caps, _nocaps;
        int _blank = 1, _skip, _bold, _italic, _fixed, _center;   // _blank: line ends in a row (2 = blank line)
        string? _href;                                     // inside <a href>
        readonly Stack<(ZColor Fg, ZColor Bg)> _fonts = new();
        ZColor _fg = ZColor.Default, _bg = ZColor.Default;
        StringBuilder? _table;                             // raw HTML of the <table> being read, laid out at </table>
        int _tableDepth;

        /// <summary>Tag-free text of HTML (status line).</summary>
        public static string Plain(string s) =>
            WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "")).Replace('\u00A0', ' ').Trim();

        public void AfterInput() { _atLineStart = true; _space = true; _blank = 1; }

        // What went into the main window since it was last cleared (about two screens), to write it again in new margins.
        // shortcut: style and colour set before the kept part are lost on replay; keep a style snapshot if that shows.
        readonly List<(Action<IZMachineIO> Do, bool Line)> _log = [];
        int _logLines;

        void Out(Action<IZMachineIO> a, bool line = false) { a(io); Log(a, line); }

        void Log(Action<IZMachineIO> a, bool line)
        {
            _log.Add((a, line));
            if (!line || ++_logLines <= 2 * Math.Max(10, io.ScreenHeight)) return;
            _log.RemoveRange(0, _log.FindIndex(e => e.Line) + 1);   // drop the oldest line
            _logLines--;
        }

        /// <summary>The player's input as the terminal echoed it, for <see cref="Replay"/>.</summary>
        public void LogInput(string s) { Log(x => x.Print(s), false); Log(x => x.PrintLine(), true); }

        public void ClearLog() { _log.Clear(); _logLines = 0; }

        /// <summary>Erases the main window and writes its text again (it then wraps inside the current margins).</summary>
        public void Replay()
        {
            if (_log.Count == 0) return;
            io.EraseWindow(0);
            io.SetTextStyle(TextStyle.Roman);
            io.SetColor(ZColor.Default, ZColor.Default);
            foreach (var e in _log) e.Do(io);
        }

        public void Write(string s)
        {
            foreach (var c in s)
            {
                if (_inTag)
                {
                    if (c != '>') { _tag.Append(c); continue; }
                    _inTag = false;
                    var tag = _tag.ToString();
                    _tag.Clear();
                    if (_table != null && !IsTable(tag)) _table.Append('<').Append(tag).Append('>');
                    else Tag(tag);
                }
                else if (c == '<') { DecodePending(); _inTag = true; }
                else if (_table != null) _table.Append(c);
                else if (_skip == 0) _pending.Append(c);
            }
            DecodePending();
        }

        void DecodePending()
        {
            if (_pending.Length == 0) return;
            var raw = _pending.ToString();
            _pending.Clear();
            foreach (var c in WebUtility.HtmlDecode(raw)) Char(c);
        }

        void Char(char c)
        {
            switch (c)
            {
                case '\n': if (!_atLineStart) NewLine(); return;   // like the reference: "\n" adds no space at the start of a line
                case '\x0B': Paragraph(); return;                    // \b: blank line
                case '\x0F': _caps = true; _nocaps = false; return;   // \^: capitalize the next letter
                case '\x0E': _nocaps = true; _caps = false; return;   // \v: lower-case the next letter
                case '\x15' or (>= '\u2002' and <= '\u2009'): _line.Append(' '); _space = false; _atLineStart = false; return;   // quoted space
                case '\uFEFF' or '\u200A' or '\u200B' or '\u00AD': return;   // invisible marks
                case ' ' or '\t' or '\r':
                    if (!_space) { _line.Append(' '); _space = true; }
                    return;
                case '\u00A0': _line.Append(' '); _space = false; _atLineStart = false; return;
                case < ' ': return;   // other control characters
                default:
                    if (char.IsLetter(c) && (_caps || _nocaps)) { c = _caps ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c); _caps = _nocaps = false; }
                    _line.Append(c); _space = false; _atLineStart = false; _blank = 0; return;
            }
        }

        void NewLine()
        {
            if (_blank >= 2) return;
            Flush();
            Out(x => x.PrintLine(), true);
            _blank++; _space = true; _atLineStart = true;
        }

        void Paragraph() { if (!_atLineStart || _blank == 0) NewLine(); NewLine(); }

        public void Flush()
        {
            if (_line.Length == 0) return;
            var s = _line.ToString();
            if (_href is { } h) Out(x => x.PrintLink(s, h)); else Out(x => x.Print(s));
            _line.Clear();
        }

        void Style()
        {
            Flush();
            var st = (_bold > 0 ? TextStyle.Bold : 0) | (_italic > 0 ? TextStyle.Italic : 0) | (_fixed > 0 ? TextStyle.Fixed : 0);
            Out(x => x.SetTextStyle(st));
        }

        static readonly System.Text.RegularExpressions.RegexOptions Ic = System.Text.RegularExpressions.RegexOptions.IgnoreCase;

        /// <summary>Attribute value of a tag (quotes removed, entities decoded); null when absent or without a value.</summary>
        static string? Attr(string tag, string name) =>
            System.Text.RegularExpressions.Regex.Match(tag, $@"\b{name}\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", Ic)
                is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim('"', '\'')) : null;

        /// <summary>HTML colour as a ZColor: RGB as hex, the parameterised colours (text, bgcolor, ...) as the default.</summary>
        static ZColor? Colour(string? s) =>
            T3Vm.ParseColor(s) is not { } v ? null : v is >= 0 and <= 0xFFFFFF ? ZColor.FromHex($"#{v:X6}") : ZColor.Default;

        void Tag(string tag)
        {
            var end = tag.StartsWith('/');
            var name = new string(tag.TrimStart('/').TakeWhile(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var d = end ? -1 : 1;
            switch (name)
            {
                case "title" or "aboutbox" or "banner" or "head" or "script": _skip = Math.Max(0, _skip + d); break;
                case "br": NewLine(); break;
                case "p" or "div" or "blockquote" or "center" or "ul" or "ol":
                    if (name == "center") _center = Math.Max(0, _center + d);   // shortcut: only pictures are centred, text stays left
                    if (_skip == 0) Paragraph();
                    break;
                case "li": if (!end && _skip == 0) { if (!_atLineStart) NewLine(); Char('\u2022'); Char(' '); } break;
                case "table": if (_skip == 0) Table(end); break;
                case "tr": if (!end && _skip == 0 && !_atLineStart) NewLine(); break;
                case "tab": Char(' '); break;
                case "hr": if (_skip == 0) { if (!_atLineStart) NewLine(); foreach (var ch in "--------") Char(ch); NewLine(); } break;
                case "q": Char(end ? '\u201D' : '\u201C'); break;
                case "b" or "strong" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    if (name[0] == 'h' && _skip == 0) Paragraph();
                    _bold = Math.Max(0, _bold + d); Style(); break;
                case "i" or "em" or "cite": _italic = Math.Max(0, _italic + d); Style(); break;
                case "tt" or "pre" or "code": _fixed = Math.Max(0, _fixed + d); Style(); break;
                case "a": Flush(); _href = end ? null : Attr(tag, "href"); break;
                case "font":
                    Flush();
                    if (end) { if (_fonts.TryPop(out var f)) (_fg, _bg) = f; }
                    else
                    {
                        _fonts.Push((_fg, _bg));
                        if (Colour(Attr(tag, "color")) is { } fg) _fg = fg;
                        if (Colour(Attr(tag, "bgcolor")) is { } bg) _bg = bg;
                    }
                    var (fc, bc) = (_fg, _bg);
                    Out(x => x.SetColor(fc, bc));
                    break;
                case "img" when !end && _skip == 0: Picture(tag); break;
                case "sound" when !end: Sound(tag); break;
                // everything else (body, u, nobr, ...) keeps only its text
            }
        }

        /// <summary>&lt;img src&gt;: the resource goes to OnPicture on a line of its own.</summary>
        void Picture(string tag)
        {
            if (owner.OnPicture is not { } show || Attr(tag, "src") is not { } src || owner._vm?.FindResource(src) is not { } data) return;
            Flush();
            if (!_atLineStart) NewLine();
            var (bytes, center) = (data.ToArray(), _center > 0);
            Out(_ => show(bytes, src, center));
            _atLineStart = true; _space = true; _blank = 1;
        }

        /// <summary>&lt;sound&gt;: cancel=layer (or all layers) stops, src plays in its layer (default foreground).</summary>
        void Sound(string tag)
        {
            if (owner.OnSound is null) return;
            var (fadeIn, crossIn) = Fade(tag, "fadein");
            var (fadeOut, crossOut) = Fade(tag, "fadeout");
            var cancel = System.Text.RegularExpressions.Regex.Match(tag, @"\bcancel\b(\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+))?", Ic);
            if (cancel.Success) owner.Sounds.Cancel(cancel.Groups[2].Success ? cancel.Groups[2].Value.Trim('"', '\'').ToLowerInvariant() : null, fadeOut, crossOut);
            if (Attr(tag, "src") is not { } src || owner._vm?.FindResource(src) is not { } data) return;
            var repeat = Attr(tag, "repeat");
            var repeats = repeat is null ? 1 : repeat.Equals("loop", StringComparison.OrdinalIgnoreCase) ? 0 : int.TryParse(repeat, out var n) ? Math.Max(1, n) : 1;
            var volume = int.TryParse(Attr(tag, "volume"), out var v) ? Math.Clamp(v, 0, 100) : 100;
            var sequence = (Attr(tag, "sequence") ?? "replace").ToLowerInvariant();
            owner.Sounds.Add(new QueuedSound(new TadsSound((Attr(tag, "layer") ?? "foreground").ToLowerInvariant(), src, data.ToArray(), repeats, volume,
                fadeIn, fadeOut), sequence, System.Text.RegularExpressions.Regex.IsMatch(tag, @"\binterrupt\b", Ic), crossIn, crossOut));
        }

        /// <summary>fadein/fadeout="[crossfade,]seconds": seconds (0 = none) and whether it is a crossfade.</summary>
        static (double Seconds, bool Cross) Fade(string tag, string name)
        {
            if (Attr(tag, name) is not { } a) return (0, false);
            var parts = a.Split(',');
            var cross = parts.Length > 1 && parts[0].Trim().Equals("crossfade", StringComparison.OrdinalIgnoreCase);
            return double.TryParse(parts[^1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)
                ? (Math.Clamp(s, 0, 60), cross) : (0, false);
        }

        static bool IsTable(string tag) => System.Text.RegularExpressions.Regex.IsMatch(tag, @"^/?table\b", Ic);

        /// <summary>&lt;table&gt; collects its HTML up to the matching &lt;/table&gt;. A layout table (line breaks, pictures or paragraphs
        /// in its cells, like a picture beside a column of text) is shown cell after cell in the text flow; a data table as text columns.</summary>
        void Table(bool end)
        {
            if (!end)
            {
                if (_tableDepth++ > 0) { _table?.Append("<table>"); return; }   // nested tables stay in the outer one's HTML
                Paragraph();
                _table = new StringBuilder();
                return;
            }
            if (_tableDepth == 0) return;
            if (--_tableDepth > 0) { _table?.Append("</table>"); return; }
            var html = _table!.ToString();
            _table = null;
            if (System.Text.RegularExpressions.Regex.IsMatch(html, @"<(br|img|p|div|table)\b", Ic))
            {
                Write(System.Text.RegularExpressions.Regex.Replace(html, @"</?tr\b[^>]*>|</t[dh]\s*>", "<br>", Ic));
                Paragraph();
                return;
            }
            var rows = System.Text.RegularExpressions.Regex.Split(html, @"<tr\b[^>]*>", Ic)
                .Select(r => System.Text.RegularExpressions.Regex.Split(r, @"<t[dh]\b[^>]*>", Ic).Skip(1)
                    .Select(c => System.Text.RegularExpressions.Regex.Replace(Plain(c), @"\s+", " ")).ToList())
                .Where(r => r.Count > 0).ToList();
            var widths = Enumerable.Range(0, rows.Count == 0 ? 0 : rows.Max(r => r.Count))
                .Select(i => rows.Max(r => i < r.Count ? r[i].Length : 0)).ToArray();
            foreach (var r in rows)
            {
                var text = string.Join("  ", r.Select((c, i) => i < r.Count - 1 ? c.PadRight(widths[i]) : c)).TrimEnd();
                if (text.Length == 0) continue;
                Out(x => x.Print(text));
                Out(x => x.PrintLine(), true);
            }
            _atLineStart = true; _space = true; _blank = 1;
            Paragraph();
        }
    }
}

/// <summary>A &lt;sound&gt; tag: <see cref="Data"/> null = stop <see cref="Layer"/> (null = all layers); otherwise play the resource
/// (WAV, Ogg or MP3) in its layer, <see cref="Repeats"/> times (0 = loop), at <see cref="Volume"/> 0-100.</summary>
public sealed record TadsSound(string? Layer, string Name, byte[]? Data, int Repeats, int Volume, double FadeIn = 0, double FadeOut = 0);