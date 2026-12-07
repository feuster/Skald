using System.Text.Json;
using Skald.Config;
using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class PictureScalerTests
{
    private static PngDecoder.PngImage Checker(int w, int h, byte alpha = 255)
    {
        var p = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var v = (byte)(((x / 2 + y / 2) & 1) == 0 ? 0 : 255);
            var i = (y * w + x) * 4;
            p[i] = v; p[i + 1] = v; p[i + 2] = v; p[i + 3] = alpha;
        }
        return new PngDecoder.PngImage(w, h, p);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("off")]
    [InlineData("bogus")]
    public void Normalize_UnknownOrOff_IsOff(string? id) => Assert.Equal(PictureScaler.Off, PictureScaler.Normalize(id));

    [Fact]
    public void Normalize_IsCaseInsensitive() => Assert.Equal("xbrz", PictureScaler.Normalize(" XBRZ "));

    [Fact]
    public void Families_AllResolveInRegistry()
    {
        foreach (var f in PictureScaler.Families)
        {
            var r = PictureScaler.Apply(Checker(8, 8), f.Id, 32, 32);   // throws if a scaler id is not registered
            Assert.True(r.Width > 8, f.Id);
        }
    }

    [Theory]
    [InlineData("scale2x", 32)]
    [InlineData("mmpx", 32)]
    [InlineData("scalefx", 24)]     // no factor <= 4: smallest factor (3) up to ceil(ratio)
    [InlineData("depixel", 32)]
    [InlineData("hqx", 32)]
    [InlineData("xbrz", 32)]
    public void Apply_PicksFittingFactor(string id, int expected)
    {
        var r = PictureScaler.Apply(Checker(8, 8), id, 32, 32);
        Assert.Equal(expected, r.Width);
        Assert.Equal(expected, r.Height);
        Assert.Equal(r.Width * r.Height * 4, r.Pixels.Length);
    }

    [Fact]
    public void Apply_Xbrz_CapsAtFactor6()
    {
        var r = PictureScaler.Apply(Checker(8, 8), "xbrz", 800, 800);
        Assert.Equal(48, r.Width);
    }

    [Fact]
    public void Apply_Depixel_CapsAtFactor4()
    {
        var r = PictureScaler.Apply(Checker(8, 8), "depixel", 800, 800);
        Assert.Equal(32, r.Width);
    }

    [Fact]
    public void Apply_Off_ReturnsSameInstance()
    {
        var img = Checker(8, 8);
        Assert.Same(img, PictureScaler.Apply(img, "off", 64, 64));
        Assert.Same(img, PictureScaler.Apply(img, null, 64, 64));
    }

    [Fact]
    public void Apply_TargetBelowRatioLimit_ReturnsSameInstance()
    {
        var img = Checker(8, 8);
        Assert.Same(img, PictureScaler.Apply(img, "xbrz", 11, 11));   // ratio 1.375 < 1.5
        Assert.Same(img, PictureScaler.Apply(img, "xbrz", 4, 4));     // downscale
    }

    [Fact]
    public void Apply_UsesSmallerAxisRatio()
    {
        var r = PictureScaler.Apply(Checker(8, 8), "scale2x", 64, 16);   // ratio 2 -> scale2x
        Assert.Equal(16, r.Width);
    }

    [Fact]
    public void Apply_TransparentPixelsStayTransparent()
    {
        var r = PictureScaler.Apply(Checker(8, 8, alpha: 0), "scale2x", 16, 16);
        for (var i = 3; i < r.Pixels.Length; i += 4) Assert.Equal(0, r.Pixels[i]);
    }

    [Fact]
    public void Apply_Scale2x_KeepsTwoColourPalette()
    {
        var r = PictureScaler.Apply(Checker(8, 8), "scale2x", 16, 16);
        for (var i = 0; i < r.Pixels.Length; i += 4) Assert.True(r.Pixels[i] is 0 or 255);
    }

    [Fact]
    public void Config_LegacyXbrzKey_MigratesToScaler()
    {
        var g = JsonSerializer.Deserialize<GraphicsConfig>("""{"scale2x": false, "xbrz": true}""")!;
        Assert.Equal("xbrz", g.Scaler);
    }

    [Fact]
    public void Config_LegacyScale2xKey_MigratesToScaler()
    {
        var g = JsonSerializer.Deserialize<GraphicsConfig>("""{"scale2x": true, "xbrz": false}""")!;
        Assert.Equal("scale2x", g.Scaler);
    }

    [Fact]
    public void Config_ScalerKey_RoundTripsWithoutLegacyKeys()
    {
        var json = JsonSerializer.Serialize(new GraphicsConfig { Scaler = "hqx" });
        Assert.Contains("\"scaler\":\"hqx\"", json);
        Assert.DoesNotContain("scale2x", json);
        Assert.DoesNotContain("xbrz", json);
        Assert.Equal("hqx", JsonSerializer.Deserialize<GraphicsConfig>(json)!.Scaler);
    }

    [Fact]
    public void Config_DefaultIsOff() => Assert.Equal("off", new GraphicsConfig().Scaler);
}