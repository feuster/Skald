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

    /// <summary>V4 game with bitmap pictures (n.PIC next to the game data): title and room pictures at the prompt.</summary>
    [Theory]
    [InlineData("Knight-Orc_DOS_EN/knight-orc/GAMEDAT1.DAT", "KnightOrc", Level9Bitmap.Kind.Pc1, 2)]          // title + room
    [InlineData("Gnome-Ranger_DOS_EN/GAMEDAT1.DAT", "GnomeRanger", Level9Bitmap.Kind.Pc1, 1)]                  // no title (reference too)
    [InlineData("Time-and-Magik-The-Trilogy_DOS_EN/GAMEDAT1.DAT", "TimeAndMagik", Level9Bitmap.Kind.Pc2, 2)]   // title + room
    public void BitmapGame_PcDos_ShowsPictures(string game, string name, Level9Bitmap.Kind kind, int minPictures)
    {
        if (Level9TestSuiteTests.GameFile(game) is not { } path) return;
        var io = new MockIO();
        foreach (var c in (Environment.GetEnvironmentVariable("LEVEL9_CMDS") ?? "look;n;s").Split(';')) io.EnqueueLine(c);
        var pics = new List<byte[]>();
        var textBefore = new List<string>();   // text already out when a picture is sent
        var m = new Level9Machine(io, path, Path.GetTempPath()) { OnPicture = p => { pics.Add(p); textBefore.Add(io.Output); } };
        Assert.True(m.Boot([]).IsOk);
        for (int i = 0; i < 6 && m.Step().Value; i++) { }
        Assert.All(textBefore, t => Assert.False(t.TrimEnd().EndsWith("What now?"), "picture after the prompt"));
        if (Environment.GetEnvironmentVariable("LEVEL9_PICDIR") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            for (int i = 0; i < pics.Count; i++) File.WriteAllBytes(Path.Combine(dir, $"{name}_{i}.png"), pics[i]);
            File.WriteAllText(Path.Combine(dir, $"{name}.txt"), io.Output);
        }
        Assert.Equal(kind, new Level9Bitmap(Path.GetDirectoryName(path)!).Type);
        Assert.True(pics.Count >= minPictures, $"{pics.Count} pictures");
        Assert.Equal(pics.Count, pics.Select(Convert.ToBase64String).Distinct().Count());   // a redrawn picture is not sent again
        var img = ImageDecoder.Decode(pics[0])!;
        Assert.InRange(img.Width, 600, 640);                                                 // ~320 px wide, doubled
        Assert.True(img.Pixels.Chunk(4).Select(p => (p[0], p[1], p[2])).Distinct().Count() >= 4, "picture has too few colours");
    }

    /// <summary>Multi-part game: Time and Magik loads GAMEDAT2/3.DAT for parts 2 and 3 (texts as in the reference
    /// Level9.exe, which shows the same pictures: the clock at the selection prompt, then the part's first room).</summary>
    [Theory]
    [InlineData("2", "Welcome to Red Moon, the second part of Time and Magik", "wide, flat grassy plain")]
    [InlineData("3", "Welcome to the Price of Magik, the third part of Time and Magik", "dark and winding drive")]
    public void MultiPartGame_TimeAndMagik_LoadsLaterParts(string part, string welcome, string room)
    {
        if (Level9TestSuiteTests.GameFile("Time-and-Magik-The-Trilogy_DOS_EN/GAMEDAT1.DAT") is not { } path) return;
        var io = new MockIO();
        io.EnqueueLine(part);
        io.EnqueueLine("inventory");
        var pics = new List<byte[]>();
        var m = new Level9Machine(io, path, Path.GetTempPath()) { OnPicture = pics.Add };
        Assert.True(m.Boot([]).IsOk);
        for (int i = 0; i < 6 && m.Step().Value; i++) { }
        Assert.Contains(welcome, io.Output);
        Assert.Contains(room, io.Output);
        Assert.Contains("You own nothing", io.Output);   // the part plays on after loading
        Assert.True(pics.Count >= 3, $"{pics.Count} pictures");   // title, clock, first room of the part
    }

    /// <summary>PC (v1) format built by hand: main picture at (0,0), sub-picture drawn into it, EGA colours.</summary>
    [Fact]
    public void Bitmap_Pc1_MainAndSubPicture()
    {
        var dir = Directory.CreateTempSubdirectory("l9bmp").FullName;
        try
        {
            static byte[] Pic(int w, int h, byte nybble, byte ega)
            {
                var d = new byte[23 + w * h / 2 + 1];
                (d[2], d[3], d[4], d[5]) = ((byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8));
                for (int i = 0; i < 16; i++) d[6 + i] = (byte)i;
                d[6 + nybble] = ega;
                Array.Fill(d, (byte)(nybble * 0x11), 23, w * h / 2);
                return d;
            }
            File.WriteAllBytes(Path.Combine(dir, "2.PIC"), Pic(0x140, 0x87, 1, 0x3F));   // 320x135 = PC1, colour 1 = EGA white
            File.WriteAllBytes(Path.Combine(dir, "3.pic"), Pic(4, 2, 2, 0x04));          // colour 2 = EGA red
            var b = new Level9Bitmap(dir);
            Assert.Equal(Level9Bitmap.Kind.Pc1, b.Type);
            Assert.True(b.Decode(2, 0, 0));
            Assert.Equal((320, 135), (b.Width, b.Height));
            Assert.True(b.Decode(3, 10, 5));
            Assert.Equal((320, 135), (b.Width, b.Height));                                 // drawn into the main picture
            Assert.Equal(1, b.Pixels[5 * 320 + 9]);
            Assert.Equal(2, b.Pixels[5 * 320 + 10]);
            Assert.Equal(2, b.Pixels[6 * 320 + 13]);
            Assert.Equal(((byte)0xAA, (byte)0, (byte)0), b.Palette[2]);
            Assert.False(b.Decode(7, 0, 0));                                                // no such file
        }
        finally { Directory.Delete(dir, true); }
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
