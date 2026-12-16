using System.IO.Compression;
using System.Text;
using Skald.Terminal;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>Search GAME for disk images and archives, unpack them into GAME/_extracted and find the games in them.</summary>
public sealed class ImageExtractorTests(ITestOutputHelper output) : IDisposable
{
    readonly string _game = Directory.CreateTempSubdirectory("skald-extract-").FullName;

    public void Dispose() => Directory.Delete(_game, true);

    /// <summary>A small Z-Machine V5 story with a plausible header, the given serial and a valid checksum.</summary>
    static byte[] ZStory(string serial = "861010", int size = 1024)
    {
        var d = new byte[size];
        for (int i = 0x40; i < d.Length; i++) d[i] = (byte)(i * 7);
        d[0] = 5;
        d[3] = 12;                                                  // release 12
        d[0x04] = 0x02; d[0x08] = 0x01; d[0x0A] = 0x00; d[0x0B] = 0x80; d[0x0C] = 0x00; d[0x0D] = 0xC0; d[0x0E] = 0x01;   // tables below the length
        for (int i = 0; i < 6; i++) d[0x12 + i] = (byte)serial[i];
        d[0x1A] = (byte)(size / 4 >> 8); d[0x1B] = (byte)(size / 4);
        int sum = 0;
        for (int i = 0x40; i < d.Length; i++) sum += d[i];
        d[0x1C] = (byte)(sum >> 8); d[0x1D] = (byte)sum;
        return d;
    }

    static byte[] Zip(params (string Name, byte[] Data)[] files)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (name, data) in files)
                using (var s = zip.CreateEntry(name).Open()) s.Write(data);
        return ms.ToArray();
    }

    [Fact]
    public void NestedZip_IsUnpacked_GameGetsItsExtension_PathsStayInside()
    {
        byte[] inner = Zip(("story.dat", ZStory()), ("readme.txt", "hi"u8.ToArray()));
        File.WriteAllBytes(Path.Combine(_game, "pack.zip"), Zip(("disk/inner.zip", inner), ("../evil.txt", "x"u8.ToArray()), ("__MACOSX/disk/._inner.zip", "m"u8.ToArray())));
        Directory.CreateDirectory(Path.Combine(_game, ".hidden"));
        File.WriteAllBytes(Path.Combine(_game, ".hidden", "skip.zip"), inner);   // dot folder: not searched
        File.WriteAllBytes(Path.Combine(_game, "tape.cas"), new byte[100]);
        File.WriteAllBytes(Path.Combine(_game, "cover.jpg"), new byte[100]);

        var reports = ImageExtractor.Run(_game);

        var zip = Assert.Single(reports, r => r.Image == "pack.zip");
        Assert.Equal("ZIP", zip.Format);
        Assert.Null(zip.Error);
        string dir = Path.Combine(_game, ImageExtractor.TargetFolder, "pack", "disk", "inner");
        Assert.True(File.Exists(Path.Combine(dir, "story.dat")));            // original name kept
        Assert.True(File.Exists(Path.Combine(dir, "pack.z5")));              // only game: copy named after the image
        Assert.Contains(zip.Games, g => g.Contains("pack.z5 (Z-Machine V5 r12 861010)"));
        Assert.False(File.Exists(Path.Combine(_game, ImageExtractor.TargetFolder, "evil.txt")));
        Assert.True(File.Exists(Path.Combine(_game, ImageExtractor.TargetFolder, "pack", "_", "evil.txt")));   // ".." made harmless
        var cas = Assert.Single(reports, r => r.Image == "tape.cas");
        Assert.Null(cas.Format);                                              // known image type, not read
        Assert.DoesNotContain(reports, r => r.Image == "cover.jpg");
        Assert.DoesNotContain(reports, r => r.Image.Contains("skip.zip"));
        Assert.False(Directory.Exists(Path.Combine(_game, ImageExtractor.TargetFolder, "pack", "__MACOSX")));

        var again = Assert.Single(ImageExtractor.Run(_game), r => r.Image == "pack.zip");   // own output is not unpacked again,
        Assert.Empty(again.Games);                                                           // and the game is there already
        Assert.Single(again.Known);
    }

    /// <summary>IFF Blorb ("FORM" + length + "IFRS") with the given chunks (odd lengths padded).</summary>
    static byte[] BlorbFile(params (string Type, byte[] Data)[] chunks)
    {
        var body = new List<byte>("IFRS"u8.ToArray());
        foreach (var (type, data) in chunks)
        {
            body.AddRange(Encoding.ASCII.GetBytes(type));
            body.AddRange([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
            body.AddRange(data);
            if (data.Length % 2 == 1) body.Add(0);
        }
        int n = body.Count;
        return [.. "FORM"u8.ToArray(), (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n, .. body];
    }

    [Fact]
    public void Blorb_StoryUnpackedWithBlbNextToIt_ResourceBlorbLeftAlone()
    {
        var pict = new byte[37];   // odd: padded chunk before the story
        File.WriteAllBytes(Path.Combine(_game, "game.zblorb"), BlorbFile(("Pict", pict), ("ZCOD", ZStory("861010"))));
        File.WriteAllBytes(Path.Combine(_game, "Arthur.blb"), BlorbFile(("Pict", pict)));   // pictures only (V6 companion)
        File.WriteAllBytes(Path.Combine(_game, "pack.zip"), Zip(("other.zblorb", BlorbFile(("ZCOD", ZStory("870915")))), ("readme.txt", "x"u8.ToArray())));

        var reports = ImageExtractor.Run(_game);
        Assert.DoesNotContain(reports, r => r.Image == "Arthur.blb");
        var loose = Assert.Single(reports, r => r.Image == "game.zblorb");
        Assert.Equal("Blorb", loose.Format);
        Assert.Contains("(Z-Machine V5 r12 861010)", Assert.Single(loose.Games));
        string dir = Path.Combine(_game, ImageExtractor.TargetFolder, "game");
        Assert.Equal(ZStory("861010"), File.ReadAllBytes(Path.Combine(dir, "game.z5")));
        Assert.True(File.Exists(Path.Combine(dir, "game.blb")));   // pictures and sounds next to the story
        Assert.Contains("(Z-Machine V5 r12 870915)", Assert.Single(Assert.Single(reports, r => r.Image == "pack.zip").Games));
        Assert.True(File.Exists(Path.Combine(_game, ImageExtractor.TargetFolder, "pack", "other.blb")));

        Assert.Single(Assert.Single(ImageExtractor.Run(_game), r => r.Image == "game.zblorb").Known);   // second run: already there
    }

    [Fact]
    public void Automatic_OnlyNewOrChangedImages_NoReportForUnsupported()
    {
        string zip = Path.Combine(_game, "a.zip");
        File.WriteAllBytes(zip, Zip(("A.DAT", ZStory("861010"))));
        File.WriteAllBytes(Path.Combine(_game, "tape.cas"), new byte[100]);

        var first = ImageExtractor.Run(_game, onlyNew: true);
        Assert.Contains("(Z-Machine V5 r12 861010)", Assert.Single(first).Games.Single());   // no line for tape.cas
        Assert.Empty(ImageExtractor.Run(_game, onlyNew: true));                              // nothing new: nothing read

        File.WriteAllBytes(Path.Combine(_game, "b.zip"), Zip(("B.DAT", ZStory("870915"))));
        Assert.Equal("b.zip", Assert.Single(ImageExtractor.Run(_game, onlyNew: true)).Image);

        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1));                       // changed image: read again
        var again = Assert.Single(ImageExtractor.Run(_game, onlyNew: true));
        Assert.Equal("a.zip", again.Image);
        Assert.Single(again.Known);                                                          // its game is there already

        Assert.Equal(3, ImageExtractor.Run(_game).Count);                                    // by hand: everything, tape.cas included
    }

    [Fact]
    public void Duplicates_SameReleaseAndSerialSkipped_OtherSerialKept()
    {
        File.WriteAllBytes(Path.Combine(_game, "zork.z5"), ZStory("861010"));
        File.WriteAllBytes(Path.Combine(_game, "a.zip"), Zip(("A.DAT", [.. ZStory("861010"), .. new byte[512]]), ("A.GFX", new byte[10])));   // same game, padded
        File.WriteAllBytes(Path.Combine(_game, "b.zip"), Zip(("B.DAT", ZStory("870915"))));                                 // other serial: other version

        var reports = ImageExtractor.Run(_game);

        var a = Assert.Single(reports, r => r.Image == "a.zip");
        Assert.Empty(a.Games);
        Assert.Equal("zork.z5 (Z-Machine V5 r12 861010)", Assert.Single(a.Known));
        Assert.False(Directory.Exists(Path.Combine(_game, ImageExtractor.TargetFolder, "a")));   // nothing written, not even A.GFX
        var b = Assert.Single(reports, r => r.Image == "b.zip");
        Assert.Contains("(Z-Machine V5 r12 870915)", Assert.Single(b.Games));
    }

    [Fact]
    public void RawStory_FindsAStoryWithoutFileSystem_AlsoOverTwoSides()
    {
        var story = ZStory(size: 4096);
        var disk = new byte[8192];
        story.CopyTo(disk, 1024);
        Assert.Equal(story, ImageExtractor.RawStory(disk, null));

        var sideA = new byte[1024 + 5 * 256];          // side 1: header at 1024, then 5 pages, then the side is full
        story.AsSpan(0, 5 * 256).CopyTo(sideA.AsSpan(1024));
        var sideB = new byte[8192];
        story.AsSpan(5 * 256).CopyTo(sideB);
        Assert.Null(ImageExtractor.RawStory(sideA, null));
        Assert.Equal(story, ImageExtractor.RawStory(sideA, sideB));
    }

    [Fact]
    public void SiblingName_AndLevel9LineGraphics()
    {
        Assert.Equal("LGOP (Side B).atr", ImageExtractor.SiblingName("LGOP (Side A).atr"));
        Assert.Equal("LGOP _ side b.atr", ImageExtractor.SiblingName("LGOP _ side a.atr"));
        Assert.Equal("Game Disk 2.dsk", ImageExtractor.SiblingName("Game Disk 1.dsk"));
        Assert.Null(ImageExtractor.SiblingName("Game Disk 10.dsk"));
        Assert.Null(ImageExtractor.SiblingName("Asideways.atr"));

        Assert.Equal("Colossal/picture.dat", ImageExtractor.LineGraphics("Colossal/gamedata.dat", ["Colossal/gamedata.dat", "Colossal/picture.dat", "Quest/picture.dat"]));
        Assert.Equal("PIC4B.BIN", ImageExtractor.LineGraphics("COMPLE6B.BIN", ["COMPLE6A.BIN", "COMPLE6B.BIN", "PIC4A.BIN", "PIC4B.BIN", "PIC4C.BIN"]));
        Assert.Null(ImageExtractor.LineGraphics("game.dat", ["game.dat", "title.dat"]));
    }

    [Fact]
    public void ZVersion_NeedsLengthAndChecksum()
    {
        var d = ZStory();
        Assert.Equal(5, ImageExtractor.ZVersion(d));
        d[0x50] ^= 1;
        Assert.Null(ImageExtractor.ZVersion(d));
    }

    /// <summary>The images in GAME (copied with a second side, GAME stays untouched): container format and the games
    /// found (part of their name, e.g. the engine or the Z-Machine release and serial).</summary>
    [Theory]
    [InlineData("Level9/Jewels-of-Darkness_Amiga_EN/Jewels of Darkness (1986)(Level 9 Computing)[WB].adf", "Amiga ADF", "Level 9")]
    [InlineData("Level9/Silicon-Dreams_Amstrad-CPC_EN/SDREAMS.DSK", "Amstrad CPC DSK", "Level 9")]
    [InlineData("Level9/Lords-of-Time_BBC-Micro_EN/Lords of Time (19xx)(Level 9).ssd", "BBC Micro DFS", "Level 9")]
    [InlineData("Level9/Red-Moon_C64_EN/REDMOON.D64", "C64 D64", null)]        // cracked and packed: no game data
    [InlineData("Level9/The-Worm-in-Paradise_MSX_EN/Silicon Dreams III - The Worm in Paradise v2 (1986)(Level 9 Computing)(GB)[RUN'CAS-'].cas", null, null)]
    [InlineData("MagneticScrolls/archives/mythall.zip", "ZIP", "Magnetic Scrolls")]
    [InlineData("Infocom/Infidel (1983)(Infocom)(C64)/Infidel (1983)(Infocom).d64", "C64 D64", "r22 830916")]
    [InlineData("Infocom/Infidel r22 (1986)(Infocom)(Amiga)/Infidel r22 (1986)(Infocom).adf", "Amiga ADF", "r22 830916")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_C64_EN/LEATHERG.D64", "C64 D64", "r59 860730")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_Apple-II_EN/Leather Goddesses of Phobos (1986)(Infocom).dsk", "Apple II DSK", "r50 860711")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_Atari-ST_EN/Leather Goddesses of Phobos (1986)(Activision)[b].st", "Disk image", "r59 860730")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_Atari-8-bit_EN/Leather Godesses of Phobos (1986)(Infocom)(US)(Side A).atr", "Atari 8-bit ATR", "r59 860730")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_Amstrad-CPC_EN/leathgod.dsk.gz", "GZIP", "r59 860730")]
    [InlineData("Infocom/Leather-Goddesses-Of-Phobos_Mac_EN.zip", "ZIP", "r59 860730")]
    public void RealImages(string rel, string? format, string? game)
    {
        if (Level9TestSuiteTests.GameFile("../" + rel) is not { } path) return;
        File.Copy(path, Path.Combine(_game, Path.GetFileName(path)));
        if (ImageExtractor.SiblingName(Path.GetFileName(path)) is { } side2 && File.Exists(Path.Combine(Path.GetDirectoryName(path)!, side2)))
            File.Copy(Path.Combine(Path.GetDirectoryName(path)!, side2), Path.Combine(_game, side2));

        var r = Assert.Single(ImageExtractor.Run(_game));                    // the second side is read with the first
        output.WriteLine($"{r.Image}: {r.Format}, {r.Files} files, error {r.Error}");
        foreach (var g in r.Games) output.WriteLine("  " + g);
        foreach (var g in r.Known) output.WriteLine("  known " + g);

        Assert.Equal(format, r.Format);
        Assert.Null(r.Error);
        if (game is null) Assert.Empty(r.Games);
        else Assert.Contains(r.Games, g => g.Contains(game));

        foreach (var g in r.Games.Where(g => g.Contains("(Level 9")))   // the unpacked game really starts: first text, then quit
        {
            string text = Level9TestSuiteTests.Play(Path.Combine(_game, g[..g.LastIndexOf(" (", StringComparison.Ordinal)]), "");
            output.WriteLine($"  {text.Trim().Split('\n')[0]}");
            Assert.True(text.Trim().Length > 20, g + ": " + text);
        }
    }
}
