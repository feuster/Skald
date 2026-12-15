using Skald.Config;
using Skald.IO;
using Skald.Magnetic;
using Skald.Persistence;
using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

/// <summary>Config/theme files, ZColor CSS mapping and Magnetic picture conversion (previously untested).</summary>
public sealed class ConfigThemePictureTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "skald-cfg-" + Guid.NewGuid().ToString("N"));
    public ConfigThemePictureTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    // ── ZColor ──────────────────────────────────────────────────────────────
    [Theory]
    [InlineData(2, "#000000")] [InlineData(3, "#ff0000")] [InlineData(4, "#00aa00")] [InlineData(5, "#ffff00")]
    [InlineData(6, "#0000ff")] [InlineData(7, "#ff00ff")] [InlineData(8, "#00aaaa")] [InlineData(9, "#ffffff")]
    [InlineData(1, "inherit")] [InlineData(0, "inherit")] [InlineData(12, "inherit")]
    public void ZColor_ToCss_StandardColours(byte index, string css) => Assert.Equal(css, new ZColor(index).ToCss());

    [Fact]
    public void ZColor_FromHex_WinsOverIndex() => Assert.Equal("#123456", ZColor.FromHex("#123456").ToCss());

    // ── ThemeService ────────────────────────────────────────────────────────
    [Fact]
    public void Theme_SaveLoadList_RoundTrip()
    {
        var svc = new ThemeService(_dir);
        Assert.Empty(svc.ListAvailable());
        var dark = ThemeConfig.Default with { Name = "dark", Background = ZColor.FromHex("#101010"), Font = new ThemeFont("Consolas", 12, 1.2f) };
        Assert.True(svc.SaveCustom(dark).IsOk);
        Assert.True(svc.SaveCustom(ThemeConfig.Default).IsOk);
        Assert.Equal(["dark", "default"], svc.ListAvailable());
        var loaded = svc.Load("dark");
        Assert.True(loaded.IsOk, loaded.Error);
        Assert.Equal(dark, loaded.Value);
    }

    [Fact]
    public void Theme_MissingOrBroken_Fails()
    {
        var svc = new ThemeService(_dir);
        Assert.False(svc.Load("nope").IsOk);
        File.WriteAllText(Path.Combine(_dir, "broken.json"), "{ not json");
        Assert.Contains("broken", svc.Load("broken").Error);
        File.WriteAllText(Path.Combine(_dir, "null.json"), "null");
        Assert.False(svc.Load("null").IsOk);
        Assert.Empty(new ThemeService(Path.Combine(_dir, "missing")).ListAvailable());
    }

    // ── ConfigLoader ────────────────────────────────────────────────────────
    [Fact]
    public void Config_MissingFile_GivesDefaults()
    {
        var c = ConfigLoader.Load(Path.Combine(_dir, "empty"));
        Assert.Equal("default", c.Theme);
        Assert.Equal(ErrorLevel.Once, c.ErrorLevel);
        Assert.Equal("off", c.Graphics.Scaler);
    }

    [Fact]
    public void Config_SaveLoad_RoundTrip()
    {
        var c = new InterpreterConfig { Language = "de", ErrorLevel = ErrorLevel.All, UndoSlots = 7, AllowGameColors = false };
        c.Graphics.Scaler = "mmpx";
        c.Graphics.Mode = GraphicsMode.HalfBlock;
        ConfigLoader.Save(c, _dir);
        var json = File.ReadAllText(Path.Combine(_dir, "config.json"));
        Assert.Contains("\"HalfBlock\"", json);                 // enums written as names
        Assert.DoesNotContain("scale2x", json);                  // legacy keys are never written back
        var r = ConfigLoader.Load(_dir);
        Assert.Equal(("de", ErrorLevel.All, 7, false, "mmpx", GraphicsMode.HalfBlock),
                     (r.Language, r.ErrorLevel, r.UndoSlots, r.AllowGameColors, r.Graphics.Scaler, r.Graphics.Mode));
    }

    [Fact]
    public void Config_CommentsTrailingCommasAndLegacyKeys_AreRead()
    {
        File.WriteAllText(Path.Combine(_dir, "config.json"),
            "{ // user comment\n \"theme\": \"dark\", \"graphics\": { \"scale2x\": true, }, }");
        var r = ConfigLoader.Load(_dir);
        Assert.Equal("dark", r.Theme);
        Assert.Equal("scale2x", r.Graphics.Scaler);
    }

    [Fact]
    public void Config_BrokenJson_GivesDefaults()
    {
        File.WriteAllText(Path.Combine(_dir, "config.json"), "{ \"theme\": ");
        var stderr = Console.Error;
        using var err = new StringWriter();
        Console.SetError(err);   // the expected error message is checked here instead of landing in the test log
        try { Assert.Equal("default", ConfigLoader.Load(_dir).Theme); }
        finally { Console.SetError(stderr); }
        Assert.Contains("config.json error", err.ToString());
    }

    // ── Magnetic pictures ───────────────────────────────────────────────────
    private static MagneticPicture Pic() => new(2, 2, [0, 1, 2, 3], [0x000, 0x700, 0x070, 0x777, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

    [Fact]
    public void Magnetic_Rgb_ExpandsAmiga3BitChannels()
    {
        Assert.Equal(((byte)0, (byte)0, (byte)0), MagneticPictureExtensions.Rgb(0x000));
        Assert.Equal(((byte)255, (byte)0, (byte)0), MagneticPictureExtensions.Rgb(0x700));
        Assert.Equal(((byte)145, (byte)36, (byte)255), MagneticPictureExtensions.Rgb(0x417));
    }

    [Fact]
    public void Magnetic_ToRgba_ScalesPixels()
    {
        var px = Pic().ToRgba(scale: 2);
        Assert.Equal(4 * 4 * 4, px.Length);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, px[8..12]);   // (2,0) = source (1,0) = red
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, px[28..32]);   // (3,1) same source pixel
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, px[^4..]);                                 // (3,3) = source (1,1) = white
    }

    [Fact]
    public void Magnetic_ToBmp_WritesPaletteBmpBottomUp()
    {
        var b = Pic().ToBmp();
        int stride = 4, size = 54 + 1024 + stride * 2;
        Assert.Equal((byte)'B', b[0]); Assert.Equal((byte)'M', b[1]);
        Assert.Equal(size, b.Length);
        Assert.Equal(size, BitConverter.ToInt32(b, 2));
        Assert.Equal(2, BitConverter.ToInt32(b, 18));
        Assert.Equal(8, BitConverter.ToInt16(b, 28));
        Assert.Equal(new byte[] { 0, 0, 255 }, b[(54 + 4)..(54 + 7)]);   // palette entry 1 = red, stored B,G,R
        Assert.Equal(new byte[] { 2, 3 }, b[(54 + 1024)..(54 + 1026)]);   // first stored row = bottom source row
        Assert.Equal(new byte[] { 0, 1 }, b[(54 + 1024 + stride)..(54 + 1024 + stride + 2)]);
    }
}
