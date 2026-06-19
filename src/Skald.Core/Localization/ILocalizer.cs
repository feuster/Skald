namespace Skald.Localization;

/// <summary>
/// Provides localised strings to all UI components.
/// Backed by .resx resource files; falls back to English automatically.
/// </summary>
public interface ILocalizer
{
    string T(string key);
    string T(string key, params object[] args);
    string ActiveLocale { get; }
}

/// <summary>
/// Detects the active locale from OS culture, with config override support.
/// Priority: config.json "language" > OS CultureInfo > "en" (fallback).
/// </summary>
public sealed class LocaleDetector
{
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
    {
        "en", "de",
        // Add more as Strings.{locale}.resx files are created
    };

    public string Detect(string? configOverride)
    {
        if (!string.IsNullOrWhiteSpace(configOverride) &&
            Supported.Contains(configOverride))
            return configOverride.ToLowerInvariant();

        var systemTag = System.Globalization.CultureInfo.CurrentUICulture
                              .TwoLetterISOLanguageName
                              .ToLowerInvariant();
        if (Supported.Contains(systemTag))
            return systemTag;

        return "en";
    }

    public static IReadOnlySet<string> SupportedLocales => Supported;
}
