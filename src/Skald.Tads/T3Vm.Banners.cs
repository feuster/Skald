using System.Net;
using System.Text;

namespace Skald.Tads;

/// <summary>One character cell of a banner: colours are TADS colour values (RGB or the parameterised Color* codes of tadsio.h).</summary>
public readonly record struct T3Cell(char Ch, int Fg, int Bg, bool Bold = false, bool Italic = false);

/// <summary>Composed banner screen: cells of the whole screen, and the main window's rectangle in it.</summary>
public sealed record BannerFrame(T3Cell[,] Cells, int X, int Y, int W, int H)
{
    /// <summary>Pictures of banners (&lt;img src&gt;, the last one of each banner) with the banner's rectangle in cells.</summary>
    public IReadOnlyList<BannerPicture> Pictures { get; init; } = [];
    /// <summary>First row of the main window (rows above it belong to banners).</summary>
    public int MainTop => Y;
    public void Deconstruct(out int mainTop, out T3Cell[,] cells) { mainTop = Y; cells = Cells; }
}

public sealed record BannerPicture(string Src, int X, int Y, int W, int H);

/// <summary>A banner window (tadsio.h banner API) in the character-cell model of a text-only interpreter.</summary>
public sealed class T3Banner
{
    public int Handle, Type, Align, Size, Units, Style;
    public T3Banner? Parent;
    public readonly List<T3Banner> Kids = [];
    public int X, Y, W, H;                         // position on the screen in cells, set by the layout
    internal readonly List<List<T3Cell>> Lines = [[]];
    internal readonly List<int> RightFrom = [-1];  // text banners: index where right-aligned text (<tab align=right>) starts
    internal int Row, Col;                         // grid banners: output position (0-based)
    internal int Fg = T3Vm.ColorText, Bg = T3Vm.ColorTransparent, Screen = T3Vm.ColorTextBg;
    internal bool Bold, Italic;
    internal readonly Stack<(int Fg, int Bg)> Fonts = new();
    internal readonly StringBuilder Pending = new();   // text banners: an unfinished tag or entity
    internal bool Space = true;                         // text banners: the last character was white space
    internal string? Picture;                           // text banners: src of the last <img>
}

/// <summary>Banner API (tads-io bannerXxx) and timed key input. The host draws <see cref="ComposeBanners"/> around the main window.
/// Like the text-mode reference (osgen), borders and scrollbars are not drawn.</summary>
public sealed partial class T3Vm
{
    internal const int ColorTransparent = 0x01000000, ColorText = 0x02000000, ColorTextBg = 0x03000000,
        ColorStatusText = 0x04000000, ColorStatusBg = 0x05000000, ColorInput = 0x06000000;

    readonly T3Banner _mainWin = new();
    readonly Dictionary<int, T3Banner> _banners = [];
    int _lastBanner;

    /// <summary>Screen size in character cells (host window); used for the banner layout.</summary>
    public (int Cols, int Rows) ScreenSize { get; set; } = (80, 24);

    /// <summary>True once the program has created a banner (the host then draws the area above the main window itself).</summary>
    public bool HasBanners => _banners.Count > 0;

    /// <summary>Banner output should be shown now (bannerFlush, timeDelay).</summary>
    public Action? OnBannerFlush;

    /// <summary>clearScreen from the program: the host clears the main window (banners stay).</summary>
    public Action? OnClearScreen;

    /// <summary>Key input with timeout in ms (0 = wait): key name ("a", "\n", "[up]", ...), "" on timeout, null at end of input.
    /// Unset: inputEvent reads a line (old behaviour for hosts without key input).</summary>
    public Func<int, string?>? ReadKey;

    /// <summary>timeDelay(ms) from the program; unset = no delay.</summary>
    public Action<int>? Delay;

    T3Banner BannerOf(Val h) => h.T == T3Type.Int && _banners.TryGetValue(h.N, out var b) ? b : throw Fatal($"invalid banner handle {Describe(h)}");

    /// <summary>bannerCreate(parent, where, other, windowType, align, size, sizeUnits, styleFlags): the new handle.</summary>
    Val BannerCreate()
    {
        var parent = NArg(0).T == T3Type.Nil ? _mainWin : BannerOf(NArg(0));
        var b = new T3Banner
        {
            Handle = ++_lastBanner, Parent = parent, Type = IntOf(NArg(3)), Align = IntOf(NArg(4)),
            Size = NArg(5).T == T3Type.Int ? NArg(5).N : 0, Units = NArg(6).T == T3Type.Int ? NArg(6).N : 2, Style = IntOf(NArg(7)),
        };
        var other = NArg(2).T == T3Type.Int && _banners.TryGetValue(NArg(2).N, out var o) && o.Parent == parent ? parent.Kids.IndexOf(o) : -1;
        var at = IntOf(NArg(1)) switch
        {
            1 => 0,                                                    // BannerFirst
            3 when other >= 0 => other,                                // BannerBefore
            4 when other >= 0 => other + 1,                            // BannerAfter
            _ => parent.Kids.Count,                                    // BannerLast
        };
        parent.Kids.Insert(at, b);
        _banners[b.Handle] = b;
        return Val.Int(b.Handle);
    }

    void BannerDelete(T3Banner b)
    {
        foreach (var k in b.Kids.ToList()) BannerDelete(k);
        b.Parent?.Kids.Remove(b);
        _banners.Remove(b.Handle);
    }

    static void BannerClear(T3Banner b)
    {
        b.Lines.Clear(); b.Lines.Add([]);
        b.RightFrom.Clear(); b.RightFrom.Add(-1);
        b.Row = b.Col = 0;
        b.Pending.Clear();
        b.Space = true;
        b.Picture = null;
    }

    /// <summary>bannerSay: text banners interpret a subset of HTML, grid banners write the text at the cursor.</summary>
    void BannerSay(T3Banner b, string s)
    {
        if (b.Type == 2) { foreach (var c in s) GridChar(b, c); return; }
        b.Pending.Append(s);
        var t = b.Pending.ToString();
        b.Pending.Clear();
        for (var i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (c is '<' or '&')
            {
                var end = t.IndexOf(c == '<' ? '>' : ';', i);
                if (end < 0) { b.Pending.Append(t[i..]); return; }   // finished by the next bannerSay
                var token = t[i..(end + 1)];
                if (c == '<') BannerTag(b, token[1..^1]);
                else foreach (var d in WebUtility.HtmlDecode(token)) TextChar(b, d == ' ' ? '\x15' : d);
                i = end;
            }
            else TextChar(b, c);
        }
    }

    static void GridChar(T3Banner b, char c)
    {
        if (c == '\n') { b.Row++; b.Col = 0; return; }
        if (c < ' ') return;
        while (b.Lines.Count <= b.Row) b.Lines.Add([]);
        var line = b.Lines[b.Row];
        while (line.Count <= b.Col) line.Add(new T3Cell(' ', b.Fg, ColorTransparent));
        line[b.Col++] = new T3Cell(c, b.Fg, b.Bg);
    }

    static void TextChar(T3Banner b, char c)
    {
        switch (c)
        {
            case '\n': TextNewLine(b); return;
            case ' ' or '\t' or '\r':
                if (b.Space) return;
                c = ' '; b.Space = true; break;
            case '\x15' or (>= ' ' and <= ' '): c = ' '; b.Space = false; break;   // quoted / typographic space
            case < ' ' or '﻿' or ' ' or '​' or '­': return;
            default: b.Space = false; break;
        }
        b.Lines[^1].Add(new T3Cell(c, b.Fg, b.Bg, b.Bold, b.Italic));
    }

    static void TextNewLine(T3Banner b) { b.Lines.Add([]); b.RightFrom.Add(-1); b.Space = true; }

    static void BannerTag(T3Banner b, string tag)
    {
        var end = tag.StartsWith('/');
        var name = new string(tag.TrimStart('/').TakeWhile(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        string? Attr(string a) =>
            System.Text.RegularExpressions.Regex.Match(tag, $@"\b{a}\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                is { Success: true } m ? m.Groups[1].Value.Trim('"', '\'') : null;
        switch (name)
        {
            case "br": TextNewLine(b); break;
            case "p" or "div": if (b.Lines[^1].Count > 0) TextNewLine(b); break;
            case "b" or "strong": b.Bold = !end; break;
            case "i" or "em": b.Italic = !end; break;
            case "tab" when (Attr("align") ?? "").Equals("right", StringComparison.OrdinalIgnoreCase):
                b.RightFrom[^1] = b.Lines[^1].Count; b.Space = true; break;
            case "body":
                if (ParseColor(Attr("bgcolor")) is { } bg) b.Screen = bg;
                if (ParseColor(Attr("text")) is { } fg) b.Fg = fg;
                break;
            case "font" when end: if (b.Fonts.TryPop(out var f)) (b.Fg, b.Bg) = f; break;
            case "font":
                b.Fonts.Push((b.Fg, b.Bg));
                if (ParseColor(Attr("color")) is { } c) b.Fg = c;
                if (ParseColor(Attr("bgcolor")) is { } cb) b.Bg = cb;
                break;
            // shortcut: the banner shows one picture filling it (Cain's gutters); text beside it and alignment are ignored
            case "img" when !end && Attr("src") is { } src: b.Picture = WebUtility.HtmlDecode(src); break;
            // everything else (a, ...) keeps only its text
        }
    }

    /// <summary>HTML colour: #rrggbb / rrggbb, a colour name, or one of the parameterised names (text, bgcolor, statustext, statusbg, input).</summary>
    internal static int? ParseColor(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().TrimStart('#').ToLowerInvariant();
        return s switch
        {
            "text" => ColorText, "bgcolor" => ColorTextBg, "statustext" => ColorStatusText, "statusbg" => ColorStatusBg, "input" => ColorInput,
            "black" => 0x000000, "white" => 0xFFFFFF, "red" => 0xFF0000, "blue" => 0x0000FF, "green" => 0x008000, "yellow" => 0xFFFF00,
            "cyan" or "aqua" => 0x00FFFF, "magenta" or "fuchsia" => 0xFF00FF, "silver" => 0xC0C0C0, "gray" or "grey" => 0x808080,
            "maroon" => 0x800000, "purple" => 0x800080, "lime" => 0x00FF00, "olive" => 0x808000, "navy" => 0x000080, "teal" => 0x008080,
            _ => s.Length == 6 && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var rgb) ? rgb : null,
        };
    }

    /// <summary>Lays out the banners: each takes its size from the space its earlier siblings left in the parent; the rest is the parent's.
    /// Returns the main window's rectangle.</summary>
    (int X, int Y, int W, int H) LayoutBanners()
    {
        var (cols, rows) = ScreenSize;
        return Layout(_mainWin, 0, 0, Math.Max(1, cols), Math.Max(1, rows));
    }

    static (int X, int Y, int W, int H) Layout(T3Banner parent, int x, int y, int w, int h)
    {
        foreach (var b in parent.Kids)
        {
            var vertical = b.Align is 0 or 1;
            var avail = vertical ? h : w;
            var size = Math.Clamp(b.Units == 1 ? avail * b.Size / 100 : b.Size, 0, avail);
            (b.X, b.Y, b.W, b.H) = b.Align switch
            {
                0 => (x, y, w, size),
                1 => (x, y + h - size, w, size),
                2 => (x, y, size, h),
                _ => (x + w - size, y, size, h),
            };
            switch (b.Align) { case 0: y += size; h -= size; break; case 1: h -= size; break; case 2: x += size; w -= size; break; default: w -= size; break; }
            Layout(b, b.X, b.Y, b.W, b.H);
        }
        return (x, y, w, h);
    }

    /// <summary>Lines of a text banner wrapped to <paramref name="width"/>: (cells, index where right-aligned text starts or -1).</summary>
    static List<(List<T3Cell> Cells, int Right)> Wrapped(T3Banner b, int width)
    {
        var r = new List<(List<T3Cell>, int)>();
        for (var i = 0; i < b.Lines.Count; i++)
        {
            var line = b.Lines[i];
            if (b.RightFrom[i] >= 0 || width <= 0 || line.Count <= width) { r.Add((line, b.RightFrom[i])); continue; }
            var start = 0;
            while (line.Count - start > width)
            {
                var cut = start + width;
                var sp = line.FindLastIndex(cut, width + 1, c => c.Ch == ' ');
                var end = sp > start ? sp : cut;
                r.Add((line.GetRange(start, end - start), -1));
                start = sp > start ? sp + 1 : cut;
            }
            r.Add((line.GetRange(start, line.Count - start), -1));
        }
        return r;
    }

    /// <summary>bannerSizeToContents: rows (top/bottom) or columns (left/right) the content needs.</summary>
    void BannerSizeToContents(T3Banner b)
    {
        LayoutBanners();
        if (b.Align is 0 or 1)
        {
            var lines = b.Type == 2 ? b.Lines : Wrapped(b, b.W).Select(l => l.Cells).ToList();
            var n = lines.Count;
            while (n > 0 && lines[n - 1].Count == 0) n--;   // the trailing newline adds no row
            b.Size = n;
        }
        else b.Size = b.Lines.Count == 0 ? 0 : b.Lines.Max(l => l.Count);
        b.Units = 2;
    }

    /// <summary>All banners as cells over the whole screen and the main window's rectangle (its cells are unused).
    /// Text banners with BannerStyleAutoVScroll show their last rows, like the text-mode reference; no borders or scrollbars there either.</summary>
    public BannerFrame ComposeBanners()
    {
        var main = LayoutBanners();
        int cols = Math.Max(1, ScreenSize.Cols), rows = Math.Max(1, ScreenSize.Rows);
        var g = new T3Cell[rows, cols];
        var pictures = new List<BannerPicture>();
        for (var r = 0; r < rows; r++) for (var c = 0; c < cols; c++) g[r, c] = new T3Cell(' ', ColorText, ColorTextBg);
        void Draw(T3Banner b)
        {
            if (b.Picture is { } pic && b.W > 0 && b.H > 0) pictures.Add(new BannerPicture(pic, b.X, b.Y, b.W, b.H));
            for (var r = b.Y; r < Math.Min(rows, b.Y + b.H); r++)
                for (var c = b.X; c < Math.Min(cols, b.X + b.W); c++) g[r, c] = new T3Cell(' ', b.Fg, b.Screen);
            void Put(int r, int c, T3Cell cell) { if (c < cols) g[r, c] = cell with { Bg = cell.Bg == ColorTransparent ? b.Screen : cell.Bg }; }
            var lines = b.Type == 2 ? b.Lines.Select(l => (l, -1)).ToList() : Wrapped(b, b.W);
            var first = b.Type != 2 && (b.Style & 0x08) != 0 ? Math.Max(0, lines.Count - b.H) : 0;   // auto-vscroll: keep the cursor line visible
            for (var i = 0; i < Math.Min(lines.Count - first, b.H); i++)
            {
                var (cells, right) = lines[first + i];
                var row = b.Y + i;
                if (row >= rows) break;
                var leftEnd = right >= 0 ? right : cells.Count;
                for (var k = 0; k < leftEnd && k < b.W; k++) Put(row, b.X + k, cells[k]);
                if (right < 0) continue;
                var n = cells.Count - right;
                while (n > 0 && cells[right + n - 1].Ch == ' ') n--;   // trailing blanks of the right part
                var at = Math.Max(b.X, b.X + b.W - n - 1);              // one blank at the right edge, like a status line
                for (var k = 0; k < n && at + k < b.X + b.W; k++) Put(row, at + k, cells[right + k]);
            }
            foreach (var k in b.Kids) Draw(k);
        }
        foreach (var b in _mainWin.Kids) Draw(b);
        return new BannerFrame(g, main.X, main.Y, main.W, main.H) { Pictures = pictures };
    }

    /// <summary>bannerGetInfo: [align, style, rows, columns, pixel height, pixel width] (cells count as pixels in text mode).</summary>
    Val BannerInfo(T3Banner b)
    {
        LayoutBanners();
        return NewList([Val.Int(b.Align), Val.Int(b.Style), Val.Int(b.H), Val.Int(b.W), Val.Int(b.H), Val.Int(b.W)]);
    }

    /// <summary>Calls one banner function (tads-io index 19-29: bannerCreate .. bannerSetSize).</summary>
    Val Banner(int ix, int argc)
    {
        if (ix == 19) return BannerCreate();
        var b = BannerOf(NArg(0));
        switch (ix)
        {
            case 20: BannerDelete(b); break;
            case 21: BannerClear(b); break;
            case 22: for (var i = 1; i < argc; i++) BannerSay(b, ToText(NArg(i))); break;
            case 23: OnBannerFlush?.Invoke(); break;
            case 24: BannerSizeToContents(b); break;
            case 25: if (b.Type == 2) { b.Row = Math.Max(0, IntOf(NArg(1)) - 1); b.Col = Math.Max(0, IntOf(NArg(2)) - 1); } break;   // 1-based
            case 26: b.Fg = IntOf(NArg(1)); b.Bg = IntOf(NArg(2)); break;
            case 27: b.Screen = IntOf(NArg(1)); break;
            case 28: return BannerInfo(b);
            case 29: if (!NArg(3).IsTrue) { b.Size = IntOf(NArg(1)); b.Units = IntOf(NArg(2)); } break;   // advisory: sizeToContents follows
        }
        return Val.Nil;
    }

    /// <summary>inputEvent(timeout?): [InEvtKey, key], [InEvtTimeout] or [InEvtEof].</summary>
    Val InputEvent(int argc)
    {
        if (ReadKey is null)   // host without key input: a line counts as an event
            return ReadLine() is { } e ? NewList([Val.Int(6), NewStr(e)]) : NewList([Val.Int(5)]);
        var timeout = argc > 0 && NArg(0).T == T3Type.Int ? Math.Max(1, NArg(0).N) : 0;
        return ReadKey(timeout) switch
        {
            null => NewList([Val.Int(5)]),
            "" => NewList([Val.Int(2)]),
            var k => NewList([Val.Int(1), NewStr(k)]),
        };
    }

    /// <summary>inputKey: the next key (no timeout).</summary>
    Val InputKeyValue()
    {
        if (ReadKey is not null)
            while (true)
                switch (ReadKey(0))
                {
                    case null: throw new T3EndOfInputException();
                    case "": continue;
                    case var k: return NewStr(k);
                }
        return (InputKey ?? (() => ReadLine() is { } k ? (k.Length > 0 ? k[..1] : "\n") : null))() is { } key ? NewStr(key) : throw new T3EndOfInputException();
    }
}
