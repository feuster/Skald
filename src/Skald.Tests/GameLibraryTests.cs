using Skald.Config;
using Skald.Magnetic;
using Xunit;

namespace Skald.Tests;

/// <summary>File handling in the GAME folder: story discovery in subfolders, game ids, resolving ids and companion files.</summary>
public sealed class GameLibraryTests : IDisposable
{
    readonly string _game = Path.Combine(Path.GetTempPath(), "skald-gamelib-" + Guid.NewGuid().ToString("N"), "GAME");

    public GameLibraryTests()
    {
        foreach (var f in new[]
        {
            "zork1.z3", "zork1.z1", "notes.txt", "Starcross_Map.gif",
            "Infocom/ZorkZero.z6", "Infocom/ZorkZero.blb", "Infocom/trinity.Z4",
            "MagneticScrolls/pawnall/pawn.mag", "MagneticScrolls/pawnall/pawn.gfx", "MagneticScrolls/pawnall/pawn.png",
            "Level9/ko/GAMEDAT1.DAT", "Level9/ko/GAMEDAT2.DAT", "Level9/ko/1.PIC",   // Level 9 PC multi-part game: only part 1 is a story
            "TADS/PQ/__MACOSX/PQ/._PQ.t3", "__MACOSX/a.z5", ".git/b.z5", "Infocom/.cache/c.z3",   // ignored folders
        })
        {
            var p = Path.Combine(_game, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, [0]);
        }
        File.WriteAllBytes(Path.Combine(_game, "..", "secret.z3"), [0]);   // outside GAME
    }

    public void Dispose() { try { Directory.Delete(Path.GetDirectoryName(_game)!, true); } catch { } }

    [Fact]
    public void FindStoryFiles_SearchesSubfolders_IgnoresOtherFiles()
    {
        var rel = GameLibrary.FindStoryFiles(_game).Select(f => Path.GetRelativePath(_game, f).Replace('\\', '/')).ToList();
        Assert.Equal(["Infocom/trinity.Z4", "Infocom/ZorkZero.z6", "Level9/ko/GAMEDAT1.DAT", "MagneticScrolls/pawnall/pawn.mag", "zork1.z1", "zork1.z3"], rel);
    }

    [Fact]
    public void ZBlorb_IsAStory_ItsOwnResourceBlorb_AndListedOnceNextToUnpackedStory()
    {
        File.WriteAllBytes(Path.Combine(_game, "eden.zblorb"), [0]);
        File.WriteAllBytes(Path.Combine(_game, "both.zblorb"), [0]);
        File.WriteAllBytes(Path.Combine(_game, "both.z5"), [0]);
        var rel = GameLibrary.FindStoryFiles(_game).Select(f => Path.GetRelativePath(_game, f).Replace('\\', '/')).ToList();
        Assert.Contains("eden.zblorb", rel);
        Assert.DoesNotContain("both.zblorb", rel);
        Assert.Contains("both.z5", rel);
        File.WriteAllBytes(Path.Combine(_game, "bl.gblorb"), [0]);
        File.WriteAllBytes(Path.Combine(_game, "raw.ulx"), [0]);
        rel = GameLibrary.FindStoryFiles(_game).Select(f => Path.GetRelativePath(_game, f).Replace('\\', '/')).ToList();
        Assert.Contains("bl.gblorb", rel);
        Assert.Contains("raw.ulx", rel);
        Assert.EndsWith("bl.gblorb", GameLibrary.BlorbPath(Path.Combine(_game, "bl.gblorb")));
        Assert.EndsWith("eden.zblorb", GameLibrary.BlorbPath(Path.Combine(_game, "eden.zblorb")));
        Assert.EndsWith("zork1.blb", GameLibrary.BlorbPath(Path.Combine(_game, "zork1.z3")));
    }

    [Fact]
    public void FindStoryFiles_MissingFolder_IsEmpty() =>
        Assert.Empty(GameLibrary.FindStoryFiles(Path.Combine(_game, "nope")));

    [Fact]
    public void FindGameIds_RelativePathWithoutExtension_Distinct()
    {
        var ids = GameLibrary.FindGameIds(_game);
        Assert.Equal(["Infocom/trinity", "Infocom/ZorkZero", "Level9/ko/GAMEDAT1", "MagneticScrolls/pawnall/pawn", "zork1"], ids);
    }

    [Theory]
    [InlineData("zork1", "zork1.z3")]                                  // z3 preferred over z1
    [InlineData("Infocom/ZorkZero", "Infocom/ZorkZero.z6")]
    [InlineData("MagneticScrolls/pawnall/pawn", "MagneticScrolls/pawnall/pawn.mag")]
    [InlineData("Level9/ko/GAMEDAT1", "Level9/ko/GAMEDAT1.DAT")]
    public void ResolveStory_FindsFile(string id, string expected) =>
        Assert.Equal(Path.GetFullPath(Path.Combine(_game, expected)), GameLibrary.ResolveStory(_game, id));

    [Theory]
    [InlineData("missing")]
    [InlineData("Level9/ko/GAMEDAT2")]                                 // later part of a multi-part game
    [InlineData("../secret")]                                          // path traversal
    [InlineData("Infocom/../../secret")]
    public void ResolveStory_MissingOrOutside_IsNull(string id) =>
        Assert.Null(GameLibrary.ResolveStory(_game, id));

    [Fact]
    public void ResolveCompanion_TitlePictureAndBlorb()
    {
        Assert.NotNull(GameLibrary.ResolveCompanion(_game, "MagneticScrolls/pawnall/pawn", ".png"));
        Assert.NotNull(GameLibrary.ResolveCompanion(_game, "Infocom/ZorkZero", ".blb"));
        Assert.Null(GameLibrary.ResolveCompanion(_game, "zork1", ".png"));
        Assert.Null(GameLibrary.ResolveCompanion(_game, "../secret", ".z3"));
    }

    [Fact]
    public void GameId_UsesForwardSlashes() =>
        Assert.Equal("Infocom/ZorkZero", GameLibrary.GameId(_game, Path.Combine(_game, "Infocom", "ZorkZero.z6")));

    static byte[] MagHeader(byte version, uint undoPc)
    {
        var h = new byte[42];
        "MaSc"u8.CopyTo(h);
        h[11] = 42; h[13] = version;
        h[38] = (byte)(undoPc >> 24); h[39] = (byte)(undoPc >> 16); h[40] = (byte)(undoPc >> 8); h[41] = (byte)undoPc;
        return h;
    }

    [Theory]
    [InlineData(0, 0x3FB0u, "The Pawn", "Version 2.3 · Commodore 64 · Magnetic Scrolls")]
    [InlineData(4, 0x75F2u, "Wonderland", "Version 1.21 · DOS (Magnetic Windows) · Magnetic Scrolls")]
    [InlineData(1, 0x1234u, "The Guild of Thieves", "Magnetic Scrolls")]   // unknown edition: title from the version byte
    public void MagneticGameInfo_IdentifiesFromHeader(byte version, uint undoPc, string title, string details)
    {
        var info = MagneticGameInfo.Identify(MagHeader(version, undoPc));
        Assert.NotNull(info);
        Assert.Equal(title, info.Title);
        Assert.Equal(details, info.Details);
    }

    [Fact]
    public void MagneticGameInfo_UnknownOrNotMagnetic_IsNull()
    {
        Assert.Null(MagneticGameInfo.Identify(MagHeader(3, 0x1234)));   // version 3 is shared by three games
        Assert.Null(MagneticGameInfo.Identify(new byte[42]));
    }

    static byte[] ZHeader(byte version, int release, string serial)
    {
        var h = new byte[64];
        h[0] = version; h[2] = (byte)(release >> 8); h[3] = (byte)release;
        System.Text.Encoding.ASCII.GetBytes(serial).CopyTo(h, 0x12);
        return h;
    }

    [Theory]
    [InlineData(5, 57, "871221", "Beyond Zork", "Release 57 · Serial 871221 · Z-Machine V5 · Infocom")]      // eblong table
    [InlineData(6, 393, "890714", "Zork Zero", "Release 393 · Serial 890714 · Z-Machine V6 · Infocom")]
    [InlineData(5, 1, "991231", "mygame", "Release 1 · Serial 991231 · Z-Machine V5")]                       // unknown: file name
    public void ZMachineGameInfo_TitleFromTableOrFileName(byte version, int release, string serial, string title, string details)
    {
        var info = Skald.Terminal.TerminalApp.GameInfo("/games/mygame.z" + version, ZHeader(version, release, serial));
        Assert.NotNull(info);
        Assert.Equal(title, info.Title);
        Assert.Equal(details, info.Details);
    }

    [Fact]
    public void MagneticGameInfo_RealStories_WhenPresent()
    {
        var pawn = MagneticWalkthroughTests.GameFile("pawnall/pawn.mag");
        if (pawn is null) return;   // game files are local only
        Assert.Equal("The Pawn", MagneticGameInfo.Identify(File.ReadAllBytes(pawn))!.Title);
        foreach (var (rel, title) in new[] { ("fishmwall/cfish.mag", "Fish!"), ("mythall/myth.mag", "Myth"), ("corruptall/corrupt.mag", "Corruption") })
            if (MagneticWalkthroughTests.GameFile(rel) is { } f) Assert.Equal(title, MagneticGameInfo.Identify(File.ReadAllBytes(f))!.Title);
    }
}
