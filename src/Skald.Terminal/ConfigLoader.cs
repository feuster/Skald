using System.Text.Json;
using System.Text.Json.Serialization;
using Skald.Config;

namespace Skald.Terminal;

/// <summary>
/// Loads and saves InterpreterConfig from/to DATA/config.json.
/// Returns defaults on any error — never throws.
/// </summary>
public static class ConfigLoader
{
    private static readonly JsonSerializerOptions _readOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas         = true,
        ReadCommentHandling         = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions _writeOpts = new()
    {
        WriteIndented = true,
        Converters    = { new JsonStringEnumConverter() },
    };

    public static void Save(InterpreterConfig config, string dataPath)
    {
        try
        {
            Directory.CreateDirectory(dataPath);
            var path = Path.Combine(dataPath, "config.json");
            File.WriteAllText(path, JsonSerializer.Serialize(config, _writeOpts));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[skald] could not save config: {ex.Message}");
        }
    }

    public static InterpreterConfig Load(string dataPath)
    {
        var path = Path.Combine(dataPath, "config.json");

        if (!File.Exists(path))
        {
            TryCopyDefault(path);
            return new InterpreterConfig();
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<InterpreterConfig>(json, _readOpts)
                   ?? new InterpreterConfig();
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"[skald] config.json error (using defaults): {ex.Message}");
            return new InterpreterConfig();
        }
    }

    private static void TryCopyDefault(string target)
    {
        try
        {
            var template = Path.Combine(AppContext.BaseDirectory, "config.default.json");
            if (File.Exists(template))
                File.Copy(template, target);
        }
        catch { }
    }
}
