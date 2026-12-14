using System.Net;
using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Tads;

/// <summary>
/// TADS 3 story (.t3) as a Skald machine: runs <see cref="T3Vm"/> and sends its output through
/// <see cref="IZMachineIO"/>, so Terminal and Web play it like a Z-machine story with a status line.
/// The HTML in TADS output is reduced to text with bold/italic/fixed styles.
/// </summary>
public sealed class TadsMachine(IZMachineIO io, string storyPath, string fileDir) : MachinePluginBase
{
    T3Vm? _vm;
    readonly HtmlText _html = new(io);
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
        _vm = new T3Vm(img.Value!)
        {
            FileDir = fileDir,
            ResourceDir = Path.GetDirectoryName(Path.GetFullPath(storyPath)),
            Output = _html.Write,
            Input = () => { _html.Flush(); RenderBanners(); var r = io.ReadLineAsync(255).GetAwaiter().GetResult(); _html.AfterInput(); return r.IsOk ? r.Value : null; },
            ReadKey = ReadKey,
            OnBannerFlush = () => { _html.Flush(); RenderBanners(); },
            Delay = ms => Thread.Sleep(Math.Clamp(ms, 0, 5000)),
            OnStatus = (l, r) => io.ShowStatusLine(HtmlText.Plain(l), HtmlText.Plain(r)),
            InputFile = PickFile,
            ImageId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(storyData)),
        };
        if (int.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed) && seed != 0) _vm.Random = new Random(seed);
        SetScreenSize();
        io.SplitWindow(1);
        return Result.Ok();
    }

    /// <summary>Runs the whole program (input is read inside); false = the game ended.</summary>
    public override Result<bool> Step()
    {
        if (_vm is null) return Result<bool>.Fail("not booted");
        try { _vm.Run([storyPath]); }
        catch (T3FatalException ex) { _html.Flush(); return Result<bool>.Fail("TADS: " + ex.Message); }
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

    int _bannerRows = -1;          // rows of the upper window drawn from banners; -1 = no banners yet (status line of the boot split)
    T3Cell[][]? _drawn;            // rows last drawn, to redraw only what changed

    /// <summary>Draws the banners above the main window into the upper window, row by row where something changed.</summary>
    void RenderBanners()
    {
        if (_vm is null || (!_vm.HasBanners && _bannerRows < 0)) return;
        SetScreenSize();
        var (top, cells) = _vm.ComposeBanners();
        if (top != _bannerRows) { io.SplitWindow(top); _bannerRows = top; _drawn = null; }
        if (top == 0) return;
        var cols = cells.GetLength(1);
        var rows = Enumerable.Range(0, top).Select(r => Enumerable.Range(0, cols).Select(c => cells[r, c]).ToArray()).ToArray();
        var changed = new List<(int, IReadOnlyList<ScreenRun>)>();
        for (var r = 0; r < top; r++)
        {
            if (_drawn is { } d && r < d.Length && d[r].AsSpan().SequenceEqual(rows[r])) continue;
            var runs = new List<ScreenRun>();
            for (var c = 0; c < cols;)
            {
                var (fg, bg, style) = CellLook(rows[r][c]);
                var run = new StringBuilder();
                for (; c < cols && CellLook(rows[r][c]) == (fg, bg, style); c++) run.Append(rows[r][c].Ch);
                runs.Add(new ScreenRun(run.ToString(), fg, bg, style));
            }
            changed.Add((r + 1, runs));
        }
        _drawn = rows;
        if (changed.Count == 0) return;
        io.SetWindow(1);
        io.DrawUpperRows(changed);
        io.SetTextStyle(TextStyle.Roman);
        io.SetColor(ZColor.Default, ZColor.Default);
        io.SetWindow(0);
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

    /// <summary>TADS HTML subset to IZMachineIO: tags set styles or line breaks, entities become characters, spaces collapse.</summary>
    /// <remarks>shortcut: an entity split across two output calls is not decoded; buffer text up to ';' if that shows up.</remarks>
    sealed class HtmlText(IZMachineIO io)
    {
        readonly StringBuilder _line = new(), _tag = new(), _pending = new();
        bool _inTag, _space = true, _atLineStart = true, _caps, _nocaps;
        int _blank = 1, _skip, _bold, _italic, _fixed;   // _blank: line ends in a row (2 = blank line)

        /// <summary>Tag-free text of HTML (status line).</summary>
        public static string Plain(string s) =>
            WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "")).Replace('\u00A0', ' ').Trim();

        public void AfterInput() { _atLineStart = true; _space = true; _blank = 1; }

        public void Write(string s)
        {
            foreach (var c in s)
            {
                if (_inTag)
                {
                    if (c == '>') { _inTag = false; Tag(_tag.ToString()); _tag.Clear(); }
                    else _tag.Append(c);
                }
                else if (c == '<') { DecodePending(); _inTag = true; }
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
                case '\n': NewLine(); return;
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
            io.PrintLine();
            _blank++; _space = true; _atLineStart = true;
        }

        void Paragraph() { if (!_atLineStart || _blank == 0) NewLine(); NewLine(); }

        public void Flush()
        {
            if (_line.Length == 0) return;
            io.Print(_line.ToString());
            _line.Clear();
        }

        void Style()
        {
            Flush();
            io.SetTextStyle((_bold > 0 ? TextStyle.Bold : 0) | (_italic > 0 ? TextStyle.Italic : 0) | (_fixed > 0 ? TextStyle.Fixed : 0));
        }

        void Tag(string tag)
        {
            var end = tag.StartsWith('/');
            var name = new string(tag.TrimStart('/').TakeWhile(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var d = end ? -1 : 1;
            switch (name)
            {
                case "title" or "aboutbox" or "banner" or "head" or "sound" or "script": _skip = Math.Max(0, _skip + d); break;
                case "br": NewLine(); break;
                case "p" or "div" or "blockquote" or "center" or "ul" or "ol" or "table": if (_skip == 0) Paragraph(); break;
                case "li": if (!end && _skip == 0) { if (!_atLineStart) NewLine(); Char('\u2022'); Char(' '); } break;
                case "tr": if (!end && _skip == 0 && !_atLineStart) NewLine(); break;
                case "tab": Char(' '); break;
                case "hr": if (_skip == 0) { if (!_atLineStart) NewLine(); foreach (var ch in "--------") Char(ch); NewLine(); } break;
                case "q": Char(end ? '\u201D' : '\u201C'); break;
                case "b" or "strong" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    if (name[0] == 'h' && _skip == 0) Paragraph();
                    _bold = Math.Max(0, _bold + d); Style(); break;
                case "i" or "em" or "cite": _italic = Math.Max(0, _italic + d); Style(); break;
                case "tt" or "pre" or "code": _fixed = Math.Max(0, _fixed + d); Style(); break;
                // everything else (a, font, img, u, ...) keeps only its text
            }
        }
    }
}
