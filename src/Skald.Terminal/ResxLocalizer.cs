using Skald.Localization;
using System.Resources;

namespace Skald.Terminal;

/// <summary>
/// ILocalizer backed by .resx resource files embedded in Skald.Core.
/// Falls back to English when a key is missing in the active locale.
/// </summary>
public sealed class ResxLocalizer : ILocalizer
{
    private readonly ResourceManager                    _rm;
    private readonly System.Globalization.CultureInfo   _culture;

    public string ActiveLocale { get; }

    private ResxLocalizer(string locale)
    {
        ActiveLocale = locale;
        _culture = locale == "en"
            ? System.Globalization.CultureInfo.InvariantCulture
            : new System.Globalization.CultureInfo(locale);

        _rm = new ResourceManager(
            "Skald.Localization.Resources.Strings",
            typeof(Skald.Result).Assembly);
    }

    public static ResxLocalizer Create(string locale) => new(locale);

    public string T(string key)
    {
        try   { return _rm.GetString(key, _culture) ?? key; }
        catch { return key; }
    }

    public string T(string key, params object[] args)
    {
        var template = T(key);
        try   { return string.Format(template, args); }
        catch { return template; }
    }
}
