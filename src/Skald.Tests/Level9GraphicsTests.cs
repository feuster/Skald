using Skald.Level9;
using Skald.Sound;
using Xunit;

namespace Skald.Tests;

/// <summary>The 4-colour canvas of the Level 9 line-drawn pictures (rules from Level9's porting.txt).</summary>
public sealed class Level9GraphicsTests
{
    [Fact]
    public void Line_ChangesOnlyPixelsOfColour2_AndClipsOutside()
    {
        var c = new LineCanvas(10, 5);
        c.DrawLine(-5, 2, 20, 2, 1, 0);                    // runs off both sides
        Assert.All(Enumerable.Range(0, 10), x => Assert.Equal(1, c.Pixels[2 * 10 + x]));
        c.DrawLine(3, 0, 3, 4, 2, 0);                      // crosses the first line: that pixel is colour 1, not 0
        Assert.Equal(1, c.Pixels[2 * 10 + 3]);
        Assert.Equal(2, c.Pixels[0 * 10 + 3]);
        Assert.Equal(2, c.Pixels[4 * 10 + 3]);
    }

    [Fact]
    public void Fill_StaysInsideTheBorder_AndNeedsColour2AtTheStart()
    {
        var c = new LineCanvas(8, 8);
        c.DrawLine(2, 2, 5, 2, 1, 0); c.DrawLine(5, 2, 5, 5, 1, 0);
        c.DrawLine(5, 5, 2, 5, 1, 0); c.DrawLine(2, 5, 2, 2, 1, 0);
        c.Fill(3, 3, 3, 0);
        Assert.Equal(3, c.Pixels[3 * 8 + 3]);
        Assert.Equal(3, c.Pixels[4 * 8 + 4]);
        Assert.Equal(0, c.Pixels[0]);                       // outside the square untouched
        Assert.Equal(1, c.Pixels[2 * 8 + 2]);               // border untouched
        c.Fill(0, 0, 2, 1);                                 // start pixel is not colour 1: nothing happens
        Assert.Equal(0, c.Pixels[0]);
    }

    /// <summary>Games with line-drawn pictures (game data and picture file taken from the disks as .l9/.pic): pictures
    /// drawn at the prompt. Dump: LEVEL9_PICDIR = folder for the PNGs, LEVEL9_CMDS = commands separated by ';'.</summary>
    [Theory]
    [InlineData("Jewels of Darkness (Amiga)/Colossal Adventure")]
    [InlineData("Jewels of Darkness (Amiga)/Adventure Quest")]
    [InlineData("Jewels of Darkness (Amiga)/Dungeon Adventure")]
    [InlineData("Silicon Dreams (CPC)/Return to Eden")]
    [InlineData("Silicon Dreams (CPC)/Worm in Paradise")]
    public void LineGraphicsGames_DrawPictures(string rel)
    {
        if (Level9TestSuiteTests.GameFile(rel + ".l9") is not { } path) return;
        var game = rel.Replace('/', '_');
        var io = new MockIO();
        foreach (var c in (Environment.GetEnvironmentVariable("LEVEL9_CMDS") ?? "look;n;s;e").Split(';')) io.EnqueueLine(c);
        var pics = new List<byte[]>();
        var m = new Level9Machine(io, path, Path.GetTempPath()) { OnPicture = pics.Add };
        Assert.True(m.Boot([]).IsOk);
        for (int i = 0; i < 6 && m.Step().Value; i++) { }
        if (Environment.GetEnvironmentVariable("LEVEL9_PICDIR") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            for (int i = 0; i < pics.Count; i++) File.WriteAllBytes(Path.Combine(dir, $"{game}_{i}.png"), pics[i]);
            File.WriteAllText(Path.Combine(dir, $"{game}.txt"), io.Output);
        }
        Assert.NotEmpty(pics);
        var img = ImageDecoder.Decode(pics[0])!;
        Assert.Equal(640, img.Width);
        Assert.True(img.Pixels.Chunk(4).Select(p => (p[0], p[1], p[2])).Distinct().Count() >= 2, "picture has a single colour");
    }

    [Fact]
    public void Png_UsesThePaletteAtTheEnd_AndIsScaled()
    {
        var c = new LineCanvas(4, 2);
        c.SetColour(1, 1);                                  // colour 1 = red
        c.DrawLine(0, 0, 3, 0, 1, 0);
        c.SetColour(1, 4);                                  // changed afterwards: the drawn pixels become blue
        var img = ImageDecoder.Decode(c.ToPng(3));
        Assert.NotNull(img);
        Assert.Equal((12, 6), (img!.Width, img.Height));
        Assert.Equal(new byte[] { 0, 0, 0xFF, 0xFF }, img.Pixels[..4]);                       // top row: blue
        Assert.Equal(new byte[] { 0, 0, 0, 0xFF }, img.Pixels[(5 * 12 * 4)..(5 * 12 * 4 + 4)]); // bottom row: black
        c.Clear();
        Assert.All(c.Pixels, p => Assert.Equal(0, p));
        Assert.All(c.Palette, p => Assert.Equal(0, p));
    }
}
