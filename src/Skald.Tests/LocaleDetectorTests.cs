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

    [Theory]   // Linux without libicu (invariant globalization): system language comes from LC_ALL/LC_MESSAGES/LANG
    [InlineData("de_DE.UTF-8", "de")]
    [InlineData("de_AT@euro", "de")]
    [InlineData("en_US", "en")]
    [InlineData("C.UTF-8", null)]
    [InlineData("POSIX", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FromPosixLocale_ReturnsLanguage(string? value, string? expected) =>
        Assert.Equal(expected, LocaleDetector.FromPosixLocale(value));

    [Fact]
    public void EmptyOverride_ReturnsOsOrEn()
    {
        var result = _sut.Detect(string.Empty);
        Assert.True(result is "en" or "de");
    }
}
