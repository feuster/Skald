using Skald.Localization;
using Xunit;

namespace Skald.Tests;

public sealed class LocaleDetectorTests
{
    private readonly LocaleDetector _sut = new();

    [Fact]
    public void ConfigOverride_De_ReturnsDE() =>
        Assert.Equal("de", _sut.Detect("de"));

    [Fact]
    public void ConfigOverride_EN_Normalised() =>
        Assert.Equal("en", _sut.Detect("EN"));

    [Fact]
    public void UnsupportedOverride_FallsBackToOsOrEn()
    {
        var result = _sut.Detect("zz");
        Assert.True(result is "en" or "de");
    }

    [Fact]
    public void NullOverride_ReturnsOsOrEn()
    {
        var result = _sut.Detect(null);
        Assert.True(result is "en" or "de");
    }

    [Fact]
    public void EmptyOverride_ReturnsOsOrEn()
    {
        var result = _sut.Detect(string.Empty);
        Assert.True(result is "en" or "de");
    }
}
