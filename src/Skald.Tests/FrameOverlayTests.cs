using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

public class FrameOverlayTests
{
    private static int Count(bool[] px) => px.Count(p => p);

    [Fact]
    public void Leer_liefert_kein_Raster_und_kein_Sixel()
    {
        var f = new FrameOverlay();
        Assert.Null(f.Rasterize(out _, out _));
        Assert.Null(f.BuildSixel());
    }

    [Fact]
    public void Waagerechte_liegt_an_der_Zelloberkante()
    {
        var f = new FrameOverlay();
        f.Set(2, 3, '─');
        var px = f.Rasterize(out var w, out var h)!;
        Assert.Equal(4 * FrameOverlay.CellWidth, w);
        Assert.Equal(3 * FrameOverlay.CellHeight, h);
        Assert.Equal(FrameOverlay.CellWidth, Count(px));
        var y = 2 * FrameOverlay.CellHeight;
        for (var x = 3 * FrameOverlay.CellWidth; x < 4 * FrameOverlay.CellWidth; x++) Assert.True(px[y * w + x]);
    }

    [Fact]
    public void Senkrechte_liegt_in_der_Zellmitte_ueber_die_ganze_Hoehe()
    {
        var f = new FrameOverlay();
        f.Set(1, 1, '│');
        var px = f.Rasterize(out var w, out _)!;
        Assert.Equal(FrameOverlay.CellHeight, Count(px));
        var x = FrameOverlay.CellWidth + FrameOverlay.CellWidth / 2;
        for (var y = FrameOverlay.CellHeight; y < 2 * FrameOverlay.CellHeight; y++) Assert.True(px[y * w + x]);
    }

    [Theory]
    [InlineData('┌', 5, 1)]   // Waagerechte Mitte..rechts (5 px) + Senkrechte (20 px) mit gemeinsamem Eckpixel
    [InlineData('┐', 6, 1)]   // links..Mitte (6 px) + Senkrechte
    [InlineData('└', 5, 0)]   // nur Waagerechte Mitte..rechts
    [InlineData('┘', 6, 0)]   // nur Waagerechte links..Mitte
    public void Ecken(char glyph, int waagerecht, int senkrecht)
    {
        var f = new FrameOverlay();
        f.Set(0, 0, glyph);
        var px = f.Rasterize(out _, out _)!;
        var erwartet = waagerecht + (senkrecht == 1 ? FrameOverlay.CellHeight - 1 : 0);
        Assert.Equal(erwartet, Count(px));
    }

    [Fact]
    public void Benachbarte_Zellen_ergeben_durchgehende_Linie()
    {
        var f = new FrameOverlay();
        for (var c = 0; c < 5; c++) f.Set(0, c, '─');
        var px = f.Rasterize(out var w, out _)!;
        for (var x = 0; x < w; x++) Assert.True(px[x]);
    }

    [Fact]
    public void Remove_und_Clear()
    {
        var f = new FrameOverlay();
        f.Set(0, 0, '─'); f.Set(0, 1, '─');
        f.Remove(0, 0);
        Assert.Equal(1, f.Count);
        f.Clear();
        Assert.Equal(0, f.Count);
    }

    [Fact]
    public void Sixel_ist_transparent_ohne_Scroll_und_stellt_Cursor_wieder_her()
    {
        var f = new FrameOverlay();
        f.Set(0, 0, '─');
        var s = f.BuildSixel()!;
        Assert.StartsWith("\u001b7\u001b[?80h\u001b[1;1H\u001bP0;1;q\"1;1;10;20", s);
        Assert.EndsWith("\u001b\\\u001b[?80l\u001b8", s);
        Assert.DoesNotContain('Ƹ', s);   // U+01B8: Falle bei \x1b8 in C#
    }

    [Fact]
    public void Wipe_schreibt_je_Zelle_ein_Leerzeichen()
    {
        var f = new FrameOverlay();
        f.Set(2, 4, '─');
        Assert.Equal("\u001b7\u001b[3;5H \u001b8", f.BuildWipe());
    }

    [Theory]
    [InlineData('─', true)]
    [InlineData('│', true)]
    [InlineData('a', false)]
    [InlineData('▌', false)]
    public void IsFrameGlyph(char c, bool erwartet) => Assert.Equal(erwartet, FrameOverlay.IsFrameGlyph(c));

    [Fact]
    public void Zeile_mit_Text_hat_Linie_durch_die_Textmitte_als_Doppelzeile()
    {
        var f = new FrameOverlay();
        for (var c = 0; c < 5; c++) if (c != 2) f.Set(1, c, '─');   // Luecke fuer den Text in Spalte 2
        f.Remove(1, 2, isText: true);
        var px = f.Rasterize(out var w, out _)!;
        int y0 = FrameOverlay.CellHeight;
        Assert.Equal(4 * FrameOverlay.CellWidth * 2, Count(px));          // 4 Linienzellen, je 2 Bildzeilen
        Assert.False(px[y0 * w]);                                         // nicht mehr an der Zelloberkante
        Assert.True(px[(y0 + 9) * w]);
        Assert.True(px[(y0 + 10) * w]);
        Assert.False(px[(y0 + 9) * w + 2 * FrameOverlay.CellWidth]);      // Textzelle bleibt frei
    }

    [Fact]
    public void Leerzeichen_zaehlen_nicht_als_Text()
    {
        var f = new FrameOverlay();
        for (var c = 0; c < 5; c++) if (c != 2) f.Set(1, c, '─');
        f.Remove(1, 2);   // nur Leerzeichen
        var px = f.Rasterize(out var w, out _)!;
        Assert.True(px[FrameOverlay.CellHeight * w]);                     // Linie bleibt an der Zelloberkante
        Assert.Equal(4 * FrameOverlay.CellWidth, Count(px));
    }

    [Fact]
    public void Text_ausserhalb_der_Linie_macht_die_Zeile_nicht_zur_Textzeile()
    {
        var f = new FrameOverlay();
        for (var c = 2; c < 5; c++) f.Set(1, c, '─');
        f.Remove(1, 9, isText: true);   // rechts vom Linienbereich
        f.Remove(1, 0, isText: true);   // links davon
        var px = f.Rasterize(out var w, out _)!;
        Assert.True(px[FrameOverlay.CellHeight * w + 2 * FrameOverlay.CellWidth]);
    }
}