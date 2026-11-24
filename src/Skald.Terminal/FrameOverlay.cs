using System.Text;

namespace Skald.Terminal;

/// <summary>
/// Sammelt Rahmenzellen (Box-Drawing-Zeichen eines V6-Spiels) und erzeugt daraus ein transparentes
/// Sixel-Overlay (1-px-Linien, weiss; Anschlussstuecke fuer Spaltenbalken, grau).
/// Raster: <see cref="CellWidth"/> x <see cref="CellHeight"/> Bild-px je Zelle.
/// Das Terminal skaliert Sixel vertikal (~0,95): Waagerechte liegen deshalb an der Zelloberkante (Bild-y = Zeile * CellHeight),
/// nur dort bleiben sie 1 px scharf; Senkrechte liegen in der Zellmitte. Zeilen mit eingebettetem Text ("The Party")
/// bekommen die Linie durch die Textmitte (Doppelzeile) und Anschluesse an Senkrechte/Balken darueber und darunter.
/// </summary>
internal sealed class FrameOverlay
{
    public const int CellWidth = 10;
    public const int CellHeight = 20;
    /// <summary>Zellgroesse in Bild-px (echte Terminalzelle, CSI 16 t), vor dem Rastern setzen; ungueltige Werte ergeben den Standard 10x20.</summary>
    public int CellW { get; private set; } = CellWidth;
    public int CellH { get; private set; } = CellHeight;
    public void SetCellSize(int w, int h) { CellW = w is >= 4 and <= 64 ? w : CellWidth; CellH = h is >= 8 and <= 64 ? h : CellHeight; }
    private int MidLine => CellH / 2 - 1;   // Bildzeile der Textmitte (Doppelzeile MidLine, MidLine + 1)
    private const int BarHalf = 1;   // Balkenbreite 2*BarHalf+1 = 3 px, in der Zellmitte (WinFrotz: Balken ca. 3x so dick wie die 1-px-Linien)
    private const char BarGlyph = '\u258C';   // Spaltenbalken im Journey-Menue

    private readonly Dictionary<(int Row, int Col), char> _cells = new();
    private readonly Dictionary<(int Row, int Col), char> _text = new();   // Zellen mit echtem (Nicht-Rahmen-)Text

    public int Count => _cells.Count;
    public IReadOnlyCollection<(int Row, int Col)> Cells => _cells.Keys;

    public static bool IsFrameGlyph(char c) => c is '\u250C' or '\u2510' or '\u2514' or '\u2518' or '\u2500' or '\u2502' or BarGlyph;

    public void Set(int row, int col, char glyph) { _cells[(row, col)] = glyph; _text.Remove((row, col)); }

    /// <summary>Ein Nicht-Rahmen-Zeichen wurde in die Zelle geschrieben (Leerzeichen loeschen nur die Rahmenzelle, anderer Text merkt sich Zelle und Zeichen).</summary>
    public void Remove(int row, int col, char written = ' ')
    {
        _cells.Remove((row, col));
        if (written != ' ') _text[(row, col)] = written; else _text.Remove((row, col));
    }

    public void Clear() { _cells.Clear(); _text.Clear(); }

    /// <summary>Rastert alle Zellen in zwei Bool-Bitmaps (weisse Linien, graue Balkenanschluesse; Zeilen von oben); null wenn leer.</summary>
    public bool[]? Rasterize(out int width, out int height) => Rasterize(out width, out height, out _);

    public bool[]? Rasterize(out int width, out int height, out bool[]? bars)
    {
        width = height = 0; bars = null;
        if (_cells.Count == 0) return null;
        var maxR = 0; var maxC = 0;
        foreach (var (r, c) in _cells.Keys) { if (r + 1 > maxR) maxR = r + 1; if (c + 1 > maxC) maxC = c + 1; }
        int cw = CellW, ch = CellH, w = maxC * cw, h = maxR * ch;
        var px = new bool[w * h];
        var bar = new bool[w * h];
        void Set(bool[] a, int x, int y) { if (x >= 0 && y >= 0 && x < w && y < h) a[y * w + x] = true; }
        void H(int x0, int x1, int y) { for (var x = x0; x <= x1; x++) Set(px, x, y); }
        void V(int x, int y0, int y1) { for (var y = y0; y <= y1; y++) Set(px, x, y); }
        int mid = cw / 2;
        var textRows = TextRows();
        foreach (var ((row, col), g) in _cells)
        {
            int x0 = col * cw, y0 = row * ch, x1 = x0 + cw - 1, y1 = y0 + ch - 1;
            // Zeile mit eingebettetem Text: Linie durch die Textmitte (wie im Original). Eine 1-px-Linie mitten in der Zelle waere
            // wegen der Skalierung unscharf; zwei Bildzeilen ergeben eine helle Kernzeile mit weichem Rand.
            var inText = textRows.Contains(row);
            int yl = inText ? y0 + MidLine : y0;
            void HL(int xa, int xb) { H(xa, xb, yl); if (inText) H(xa, xb, yl + 1); }
            switch (g)
            {
                case '\u2500':
                    HL(x0, x1);
                    // Anschluss nach unten: '│' oder Balken in der Zelle darunter beginnt erst an deren Oberkante
                    if (_cells.TryGetValue((row + 1, col), out var below) && below == '\u2502') V(x0 + mid, yl, y1);
                    if (inText)
                    {
                        // Anschluss nach oben: '│' in der Zelle darueber endet an deren Unterkante
                        if (_cells.TryGetValue((row - 1, col), out var above) && above == '\u2502') V(x0 + mid, y0, yl);
                        if (_cells.TryGetValue((row + 1, col), out var t) && t == BarGlyph)
                            for (var y = yl + 2; y <= y1; y++) for (var x = x0 + mid - BarHalf; x <= x0 + mid + BarHalf; x++) Set(bar, x, y);
                    }
                    break;
                case '\u2502':
                    V(x0 + mid, y0, y1);
                    // Waagerechte aus der Nachbarzelle endet an deren Zellkante: bis zur Senkrechten (Zellmitte) weiterziehen
                    if (_cells.TryGetValue((row, col - 1), out var left) && left == '\u2500') HL(x0, x0 + mid);
                    if (_cells.TryGetValue((row, col + 1), out var right) && right == '\u2500') HL(x0 + mid, x1);
                    break;
                case BarGlyph:
                    for (var y = y0; y <= y1; y++) for (var x = x0 + mid - BarHalf; x <= x0 + mid + BarHalf; x++) Set(bar, x, y);
                    break;
                case '\u250C': HL(x0 + mid, x1); V(x0 + mid, yl, y1); break;
                case '\u2510': HL(x0, x0 + mid); V(x0 + mid, yl, y1); break;
                case '\u2514': HL(x0 + mid, x1); if (inText) V(x0 + mid, y0, yl); break;   // sonst kommt der senkrechte Teil aus der Zelle darueber
                case '\u2518': HL(x0, x0 + mid); if (inText) V(x0 + mid, y0, yl); break;
            }
        }
        width = w; height = h; bars = bar;
        return px;
    }

    /// <summary>Zeilen, in denen Text zwischen den Waagerechten steht (Kopfzeilen wie "The Party").</summary>
    private HashSet<int> TextRows()
    {
        var rows = new HashSet<int>();
        if (_text.Count == 0) return rows;
        var range = new Dictionary<int, (int Min, int Max)>();
        foreach (var ((row, col), g) in _cells)
        {
            if (g != '\u2500') continue;
            range[row] = range.TryGetValue(row, out var r) ? (Math.Min(r.Min, col), Math.Max(r.Max, col)) : (col, col);
        }
        foreach (var ((row, col), ch) in _text)
            if (range.TryGetValue(row, out var r) && col > r.Min && col < r.Max) rows.Add(row);
        return rows;
    }

    /// <summary>
    /// Escape-Folge fuer das Overlay: Cursor sichern, Sixel-Anzeigemodus (DECSDM, kein Scroll) setzen, ein transparentes Sixel ab (1,1), zuruecksetzen.
    /// Null, wenn keine Zellen vorhanden sind. (Hinweis C#: ESC immer als \u001b, nie \x1b gefolgt von Hexziffern.)
    /// </summary>
    public string? BuildSixel()
    {
        var px = Rasterize(out var w, out var h, out var bar);
        if (px is null || bar is null) return null;
        var sb = new StringBuilder("\u001b7\u001b[?80h\u001b[1;1H\u001bP0;1;q\"1;1;");
        sb.Append(w).Append(';').Append(h).Append("#1;2;100;100;100#2;2;67;67;67");
        for (var band = 0; band * 6 < h; band++)
        {
            Layer(sb, 2, bar, w, h, band);   // grau zuerst, damit weisse Linien darueberliegen
            Layer(sb, 1, px, w, h, band);
            sb.Append('-');
        }
        sb.Append("\u001b\\\u001b[?80l\u001b8");
        return sb.ToString();
    }

    private static void Layer(StringBuilder sb, int color, bool[] a, int w, int h, int band)
    {
        var data = new StringBuilder();
        var any = false;
        var prev = '\0'; var run = 0;
        void Flush()
        {
            if (run == 0) return;
            if (run > 3) data.Append('!').Append(run).Append(prev); else data.Append(prev, run);
            run = 0;
        }
        for (var x = 0; x < w; x++)
        {
            var v = 0;
            for (var b = 0; b < 6; b++) { var y = band * 6 + b; if (y < h && a[y * w + x]) v |= 1 << b; }
            if (v != 0) any = true;
            var c = (char)(63 + v);
            if (c == prev) run++; else { Flush(); prev = c; run = 1; }
        }
        Flush();
        if (any) sb.Append('#').Append(color).Append(data).Append('$');
    }

    /// <summary>Leerzeichen-Folge, die alle Overlay-Zellen leert (Sixel bleibt sonst stehen, bis Zellen ueberschrieben werden).</summary>
    public string BuildWipe()
    {
        var sb = new StringBuilder("\u001b7");
        foreach (var (r, c) in _cells.Keys) sb.Append("\u001b[").Append(r + 1).Append(';').Append(c + 1).Append("H ");
        return sb.Append("\u001b8").ToString();
    }
}
