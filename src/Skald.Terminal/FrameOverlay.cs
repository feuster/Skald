using System.Text;

namespace Skald.Terminal;

/// <summary>
/// Sammelt Rahmenzellen (Box-Drawing-Zeichen eines V6-Spiels) und erzeugt daraus ein transparentes
/// 1-px-Sixel-Overlay. Raster: <see cref="CellWidth"/> x <see cref="CellHeight"/> Bild-px je Zelle.
/// Das Terminal skaliert Sixel vertikal (~0,95): Waagerechte liegen deshalb an der Zelloberkante (Bild-y = Zeile * CellHeight),
/// nur dort bleiben sie 1 px scharf; Senkrechte liegen in der Zellmitte.
/// </summary>
internal sealed class FrameOverlay
{
    public const int CellWidth = 10;
    public const int CellHeight = 20;

    private readonly Dictionary<(int Row, int Col), char> _cells = new();

    public int Count => _cells.Count;
    public IReadOnlyCollection<(int Row, int Col)> Cells => _cells.Keys;

    public static bool IsFrameGlyph(char c) => c is '\u250C' or '\u2510' or '\u2514' or '\u2518' or '\u2500' or '\u2502';

    public void Set(int row, int col, char glyph) => _cells[(row, col)] = glyph;

    public void Remove(int row, int col) { if (_cells.Count > 0) _cells.Remove((row, col)); }

    public void Clear() => _cells.Clear();

    /// <summary>Rastert alle Zellen in ein Bool-Bitmap (Zeilen von oben); null wenn leer.</summary>
    public bool[]? Rasterize(out int width, out int height)
    {
        width = height = 0;
        if (_cells.Count == 0) return null;
        var maxR = 0; var maxC = 0;
        foreach (var (r, c) in _cells.Keys) { if (r + 1 > maxR) maxR = r + 1; if (c + 1 > maxC) maxC = c + 1; }
        int w = maxC * CellWidth, h = maxR * CellHeight;
        var px = new bool[w * h];
        void Set(int x, int y) { if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = true; }
        void H(int x0, int x1, int y) { for (var x = x0; x <= x1; x++) Set(x, y); }
        void V(int x, int y0, int y1) { for (var y = y0; y <= y1; y++) Set(x, y); }
        const int mid = CellWidth / 2;
        foreach (var ((row, col), g) in _cells)
        {
            int x0 = col * CellWidth, y0 = row * CellHeight, x1 = x0 + CellWidth - 1, y1 = y0 + CellHeight - 1;
            switch (g)
            {
                case '\u2500': H(x0, x1, y0); break;
                case '\u2502': V(x0 + mid, y0, y1); break;
                case '\u250C': H(x0 + mid, x1, y0); V(x0 + mid, y0, y1); break;
                case '\u2510': H(x0, x0 + mid, y0); V(x0 + mid, y0, y1); break;
                case '\u2514': H(x0 + mid, x1, y0); break;   // senkrechter Teil kommt aus der Zelle darueber
                case '\u2518': H(x0, x0 + mid, y0); break;
            }
        }
        width = w; height = h;
        return px;
    }

    /// <summary>
    /// Escape-Folge fuer das Overlay: Cursor sichern, Sixel-Anzeigemodus (DECSDM, kein Scroll) setzen, ein transparentes Sixel ab (1,1), zuruecksetzen.
    /// Null, wenn keine Zellen vorhanden sind. (Hinweis C#: ESC immer als \u001b, nie \x1b gefolgt von Hexziffern.)
    /// </summary>
    public string? BuildSixel()
    {
        var px = Rasterize(out var w, out var h);
        if (px is null) return null;
        var sb = new StringBuilder("\u001b7\u001b[?80h\u001b[1;1H\u001bP0;1;q\"1;1;");
        sb.Append(w).Append(';').Append(h).Append("#1;2;100;100;100#1");
        for (var band = 0; band * 6 < h; band++)
        {
            var prev = '\0'; var run = 0;
            void Flush()
            {
                if (run == 0) return;
                if (run > 3) sb.Append('!').Append(run).Append(prev); else sb.Append(prev, run);
                run = 0;
            }
            for (var x = 0; x < w; x++)
            {
                var v = 0;
                for (var b = 0; b < 6; b++) { var y = band * 6 + b; if (y < h && px[y * w + x]) v |= 1 << b; }
                var c = (char)(63 + v);
                if (c == prev) run++; else { Flush(); prev = c; run = 1; }
            }
            Flush();
            sb.Append('-');
        }
        sb.Append("\u001b\\\u001b[?80l\u001b8");
        return sb.ToString();
    }

    /// <summary>Leerzeichen-Folge, die alle Overlay-Zellen leert (Sixel bleibt sonst stehen, bis Zellen ueberschrieben werden).</summary>
    public string BuildWipe()
    {
        var sb = new StringBuilder("\u001b7");
        foreach (var (r, c) in _cells.Keys) sb.Append("\u001b[").Append(r + 1).Append(';').Append(c + 1).Append("H ");
        return sb.Append("\u001b8").ToString();
    }
}
