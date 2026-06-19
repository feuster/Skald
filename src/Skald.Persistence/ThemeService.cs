using System.Text.Json;
using Skald.IO;

namespace Skald.Persistence;

/// <summary>
/// Loads, lists and saves colour/font themes from DATA/themes/*.json.
/// All operations are Result-based — no exceptions escape.
/// </summary>
public sealed class ThemeService
{
    private readonly string _themeDir;

    private static readonly JsonSerializerOptions _opts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented               = true,
    };

    public ThemeService(string themeDir) => _themeDir = themeDir;

    public Result<ThemeConfig> Load(string name)
    {
        var path = Path.Combine(_themeDir, name + ".json");
        if (!File.Exists(path))
            return Result<ThemeConfig>.Fail($"Theme not found: {name}");
        try
        {
            var json = File.ReadAllText(path);
            var cfg  = JsonSerializer.Deserialize<ThemeConfig>(json, _opts);
            return cfg is null
                ? Result<ThemeConfig>.Fail($"Theme file is empty or invalid: {name}")
                : Result<ThemeConfig>.Ok(cfg);
        }
        catch (JsonException ex)
        {
            return Result<ThemeConfig>.Fail($"Theme parse error ({name}): {ex.Message}");
        }
    }

    public IEnumerable<string> ListAvailable()
    {
        if (!Directory.Exists(_themeDir)) return [];
        return Directory.GetFiles(_themeDir, "*.json")
                        .Select(p => Path.GetFileNameWithoutExtension(p)!)
                        .OrderBy(n => n);
    }

    public Result SaveCustom(ThemeConfig theme)
    {
        try
        {
            var path = Path.Combine(_themeDir, theme.Name + ".json");
            File.WriteAllText(path, JsonSerializer.Serialize(theme, _opts));
            return Result.Ok();
        }
        catch (IOException ex)
        {
            return Result.Fail($"Could not save theme: {ex.Message}");
        }
    }
}

// ── Theme model ───────────────────────────────────────────────────────────────

public sealed record ThemeConfig(
    string    Name,
    ZColor    Background,
    ZColor    Foreground,
    ZColor    StatusBarBg,
    ZColor    StatusBarFg,
    ZColor    InputAccent,
    ThemeFont Font
)
{
    public static ThemeConfig Default => new(
        Name:        "default",
        Background:  ZColor.White,
        Foreground:  ZColor.Black,
        StatusBarBg: ZColor.Black,
        StatusBarFg: ZColor.White,
        InputAccent: ZColor.Default,
        Font:        ThemeFont.Default
    );
}

public sealed record ThemeFont(
    string Family,
    int    SizePt,
    float  LineHeight
)
{
    public static ThemeFont Default => new("monospace", 14, 1.5f);
}
