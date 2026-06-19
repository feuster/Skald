namespace Skald.Localization;

/// <summary>
/// No-op ILocalizer: returns the key itself as the string.
/// Used as a safe default when no localizer is configured.
/// </summary>
public sealed class NullLocalizer : ILocalizer
{
    public static readonly NullLocalizer Instance = new();
    private NullLocalizer() { }

    public string ActiveLocale => "en";
    public string T(string key) => key;
    public string T(string key, params object[] args)
    {
        try   { return string.Format(key, args); }
        catch { return key; }
    }
}
