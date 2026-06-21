using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

public sealed class SixelCapabilityTests
{
    private static System.Collections.Generic.Dictionary<string, string> Env(
        params (string key, string value)[] entries)
    {
        var dict = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var (key, value) in entries) dict[key] = value;
        return dict;
    }

    [Fact]
    public void Detect_ForceEnabled_ReturnsTrue_EvenForUnknownTerm() =>
        Assert.True(SixelCapability.Detect(Env(("SKALD_SIXEL", "1"), ("TERM", "dumb"))));

    [Fact]
    public void Detect_ForceDisabled_ReturnsFalse_EvenForKnownSixelTerm() =>
        Assert.False(SixelCapability.Detect(Env(("SKALD_SIXEL", "0"), ("TERM", "xterm-sixel"))));

    [Theory]
    [InlineData("xterm-sixel")]
    [InlineData("mlterm")]
    [InlineData("MLTERM-256color")]
    public void Detect_KnownSixelTerm_ReturnsTrue(string term) =>
        Assert.True(SixelCapability.Detect(Env(("TERM", term))));

    [Theory]
    [InlineData("WezTerm")]
    [InlineData("mintty")]
    [InlineData("foot")]
    [InlineData("contour")]
    public void Detect_KnownSixelTermProgram_ReturnsTrue(string termProgram) =>
        Assert.True(SixelCapability.Detect(Env(("TERM_PROGRAM", termProgram))));

    [Fact]
    public void Detect_UnknownTerm_ReturnsFalse() =>
        Assert.False(SixelCapability.Detect(Env(("TERM", "xterm-256color"))));

    [Fact]
    public void Detect_NoEnvironmentVariables_ReturnsFalse() =>
        Assert.False(SixelCapability.Detect(Env()));

    [Fact]
    public void Detect_KnownNonSixelTermProgram_ReturnsFalse() =>
        Assert.False(SixelCapability.Detect(Env(("TERM_PROGRAM", "iTerm.app"))));

    [Fact]
    public void Detect_WindowsTerminal_WtSessionPresent_ReturnsTrue() =>
        Assert.True(SixelCapability.Detect(Env(("WT_SESSION", "3a1b2c3d-0000-0000-0000-000000000000"))));

    [Fact]
    public void Detect_WindowsTerminal_ForceDisabledOverridesWtSession() =>
        Assert.False(SixelCapability.Detect(Env(("WT_SESSION", "3a1b2c3d-0000-0000-0000-000000000000"), ("SKALD_SIXEL", "0"))));
}
