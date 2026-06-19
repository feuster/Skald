using System.Text.Json.Serialization;

namespace Skald.Config;

/// <summary>
/// All user-configurable interpreter settings, loaded from DATA/config.json.
/// Missing fields fall back to the defaults defined here.
/// </summary>
public sealed class InterpreterConfig
{
    [JsonPropertyName("language")]
    public string? Language { get; set; } = null;

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "default";

    [JsonPropertyName("font")]
    public FontConfig Font { get; init; } = new();

    [JsonPropertyName("interpreterNumber")]
    public byte InterpreterNumber { get; init; } = 6;

    [JsonPropertyName("tandyBit")]
    public bool TandyBit { get; init; } = false;

    [JsonPropertyName("errorLevel")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ErrorLevel ErrorLevel { get; set; } = ErrorLevel.Once;

    [JsonPropertyName("randomSeed")]
    public int? RandomSeed { get; init; } = null;

    [JsonPropertyName("undoSlots")]
    public int UndoSlots { get; set; } = 50;

    [JsonPropertyName("expandAbbreviations")]
    public bool ExpandAbbreviations { get; init; } = false;

    [JsonPropertyName("allowGameColors")]
    public bool AllowGameColors { get; set; } = true;

    [JsonPropertyName("sound")]
    public SoundConfig Sound { get; set; } = new();
}

public sealed class FontConfig
{
    [JsonPropertyName("family")]
    public string Family { get; init; } = "monospace";

    [JsonPropertyName("sizePt")]
    public int SizePt { get; init; } = 14;

    [JsonPropertyName("lineHeight")]
    public float LineHeight { get; init; } = 1.5f;
}

public sealed class SoundConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("volume")]
    public int Volume { get; set; } = 80;
}
