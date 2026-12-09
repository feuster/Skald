using System.Collections;
using System.Globalization;
using System.Resources;
using Skald.Terminal;
using Xunit;

namespace Skald.Tests;

/// <summary>English and German UI strings stay complete (a missing key shows up as English or as the key itself).</summary>
public sealed class LocalizationTests
{
    static readonly ResourceManager Rm = new("Skald.Localization.Resources.Strings", typeof(Skald.Result).Assembly);

    static HashSet<string> Keys(CultureInfo c) =>
        Rm.GetResourceSet(c, createIfNotExists: true, tryParents: false)!
          .Cast<DictionaryEntry>().Select(e => (string)e.Key).ToHashSet();

    [Fact]
    public void GermanAndEnglish_HaveTheSameKeys()
    {
        var en = Keys(CultureInfo.InvariantCulture);
        var de = Keys(new CultureInfo("de"));
        Assert.Empty(en.Except(de).Order());   // missing German translation
        Assert.Empty(de.Except(en).Order());   // German key without English default
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void AllKeys_ResolveToText(string locale)
    {
        var loc = ResxLocalizer.Create(locale);
        foreach (var key in Keys(CultureInfo.InvariantCulture))
            Assert.False(string.IsNullOrWhiteSpace(loc.T(key)), key);
    }

    [Fact]
    public void WebLabels_AreTranslated()
    {
        var de = ResxLocalizer.Create("de");
        Assert.Equal("Spiele", de.T("Web.GameLibrary"));
        Assert.Contains(".mag", de.T("Game.PlaceStories", "x"));
        Assert.Contains(".mag", ResxLocalizer.Create("en").T("Game.PlaceStories", "x"));
    }
}
