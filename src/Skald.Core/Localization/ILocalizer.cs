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

        // Invariant globalization (Linux AppImage without libicu): the current culture is always the invariant one,
        // so read the POSIX locale variables directly.
        var posix = FromPosixLocale(Environment.GetEnvironmentVariable("LC_ALL"))
                 ?? FromPosixLocale(Environment.GetEnvironmentVariable("LC_MESSAGES"))
                 ?? FromPosixLocale(Environment.GetEnvironmentVariable("LANG"));
        if (posix is not null && Supported.Contains(posix))
            return posix;

        return "en";
    }

    /// <summary>Language of a POSIX locale value ("de_DE.UTF-8" -> "de"); null when unset, "C" or "POSIX".</summary>
    public static string? FromPosixLocale(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var lang = value.Split('_', '.', '@', '-')[0].ToLowerInvariant();
        return lang is "" or "c" or "posix" ? null : lang;
    }

    public static IReadOnlySet<string> SupportedLocales => Supported;
}
