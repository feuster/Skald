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
    public void Zellgroesse_ist_setzbar_und_ungueltige_Werte_ergeben_den_Standard()
    {
        var f = new FrameOverlay();
        f.SetCellSize(9, 19);
        f.Set(2, 3, '─');
        var px = f.Rasterize(out var w, out var h)!;
        Assert.Equal(4 * 9, w);
        Assert.Equal(3 * 19, h);
        Assert.Equal(9, Count(px));
        var y = 2 * 19;
        for (var x = 3 * 9; x < 4 * 9; x++) Assert.True(px[y * w + x]);
        f.SetCellSize(0, 1000);
        Assert.Equal(FrameOverlay.CellWidth, f.CellW);
        Assert.Equal(FrameOverlay.CellHeight, f.CellH);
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
    [InlineData('▌', true)]
    public void IsFrameGlyph(char c, bool erwartet) => Assert.Equal(erwartet, FrameOverlay.IsFrameGlyph(c));

    [Fact]
    public void Zeile_mit_Text_hat_Linie_durch_die_Textmitte_als_Doppelzeile()
    {
        var f = new FrameOverlay();
        for (var c = 0; c < 5; c++) if (c != 2) f.Set(1, c, '─');   // Luecke fuer den Text in Spalte 2
        f.Remove(1, 2, 'T');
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
        f.Remove(1, 9, 'T');   // rechts vom Linienbereich
        f.Remove(1, 0, 'T');   // links davon
        var px = f.Rasterize(out var w, out _)!;
        Assert.True(px[FrameOverlay.CellHeight * w + 2 * FrameOverlay.CellWidth]);
    }

    private static bool At(bool[] px, int w, int x, int y) => px[y * w + x];

    /// <summary>Kopfzeile in Zeile 1 ("──┬──"-artig mit Text), Senkrechte darueber (Zeile 0) und darunter (Zeile 2) in Spalte 5.</summary>
    private static FrameOverlay Kopfzeile()
    {
        var f = new FrameOverlay();
        for (var c = 0; c < 9; c++) if (c is not (2 or 3)) f.Set(1, c, '─');
        f.Remove(1, 2, 'T'); f.Remove(1, 3, 'x');
        f.Set(0, 5, '│'); f.Set(2, 5, '│');
        return f;
    }

    [Fact]
    public void Senkrechte_ueber_und_unter_der_Textlinie_schliessen_an_die_Linie_an()
    {
        var px = Kopfzeile().Rasterize(out var w, out _)!;
        int xv = 5 * FrameOverlay.CellWidth + FrameOverlay.CellWidth / 2, y0 = FrameOverlay.CellHeight;
        for (var y = 0; y <= 2 * FrameOverlay.CellHeight + FrameOverlay.CellHeight - 1; y++)
            Assert.True(At(px, w, xv, y), $"Luecke in der Senkrechten bei y={y}");   // lueckenlos von Zeile 0 bis Ende Zeile 2
        Assert.True(At(px, w, xv, y0 + 9));
    }

    [Fact]
    public void Balken_unter_der_Textlinie_werden_bis_zur_Linie_verlaengert()
    {
        var f = Kopfzeile();
        f.Set(2, 7, '▌');   // Balken in der Zelle unter der Linie (Spalte 7)
        f.Rasterize(out var w, out _, out var bars);
        int x = 7 * FrameOverlay.CellWidth + FrameOverlay.CellWidth / 2 - 1, y0 = FrameOverlay.CellHeight;
        Assert.True(At(bars!, w, x, y0 + 11));                            // direkt unter der Doppelzeile
        Assert.True(At(bars!, w, x + 2, y0 + FrameOverlay.CellHeight - 1));
        Assert.False(At(bars!, w, x, y0 + 10));                           // Doppelzeile der Linie bleibt weiss
        Assert.False(At(bars!, w, 4 * FrameOverlay.CellWidth, y0 + 11));  // andere Spalten ohne Balken
    }

    [Fact]
    public void Waagerechte_wird_bis_zur_aeusseren_Senkrechten_weitergezogen()
    {
        var f = new FrameOverlay();
        f.Set(0, 0, '│');
        for (var c = 1; c < 4; c++) f.Set(0, c, '─');
        f.Set(0, 4, '│');
        var px = f.Rasterize(out var w, out _)!;
        for (var x = FrameOverlay.CellWidth / 2; x <= 4 * FrameOverlay.CellWidth + FrameOverlay.CellWidth / 2; x++)
            Assert.True(At(px, w, x, 0), $"Luecke in der Waagerechten bei x={x}");
    }

    [Fact]
    public void Sixel_enthaelt_grauen_Balken_nur_wenn_vorhanden()
    {
        var f = Kopfzeile();
        Assert.DoesNotContain("#2!", f.BuildSixel()!.Replace("#2;2;67;67;67", ""));
        f.Set(2, 7, '▌');
        Assert.Contains("#2", f.BuildSixel()!.Replace("#2;2;67;67;67", ""));
    }

    [Fact]
    public void Config_FrameOverlay_Default_an_und_per_Json_abschaltbar()
    {
        Assert.True(new Skald.Config.GraphicsConfig().FrameOverlay);
        var g = System.Text.Json.JsonSerializer.Deserialize<Skald.Config.GraphicsConfig>("{\"frameOverlay\": false}");
        Assert.False(g!.FrameOverlay);
    }
}