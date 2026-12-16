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

    /// <summary>Unpack new disk images and archives in GAME by itself when the game list is shown (off by default).</summary>
    [JsonPropertyName("autoExtractImages")]
    public bool AutoExtractImages { get; set; }

    [JsonPropertyName("sound")]
    public SoundConfig Sound { get; set; } = new();

    [JsonPropertyName("graphics")]
    public GraphicsConfig Graphics { get; set; } = new();
}

/// <summary>Rendering strategy for Z-Machine v6 pixel graphics in the terminal host.</summary>
public enum GraphicsMode
{
    /// <summary>Auto-detect Sixel support via <c>SixelCapability.Detect()</c>; falls back to half-block rendering.</summary>
    Auto,
    /// <summary>Always render pictures as DEC Sixel graphics (see <c>Skald.Sound.SixelEncoder</c>).</summary>
    Sixel,
    /// <summary>Always render pictures as Unicode half-block characters (▄) with 24-bit ANSI colour.</summary>
    HalfBlock
}

public sealed class GraphicsConfig
{
    [JsonPropertyName("mode")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public GraphicsMode Mode { get; set; } = GraphicsMode.Auto;

    /// <summary>Quantisation levels per RGB channel for Sixel output (2–16). Default 6 (6³=216 colours).</summary>
    [JsonPropertyName("sixelColorLevels")]
    public int SixelColorLevels { get; set; } = 6;

    /// <summary>
    /// Pixel-art upscaler for pictures (SharpScaler library), terminal and web: "off" (default), "scale2x", "mmpx",
    /// "scalefx", "depixel", "hqx" or "xbrz". Unknown values count as "off".
    /// </summary>
    [JsonPropertyName("scaler")]
    public string Scaler { get; set; } = "off";

    // Legacy keys (built-in Scale2x/xBRZ, removed): read once so an old config.json keeps its choice; never written back.
    [JsonPropertyName("scale2x")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyScale2x { get => null; set { if (value == true && Scaler == "off") Scaler = "scale2x"; } }

    [JsonPropertyName("xbrz")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyXBrz { get => null; set { if (value == true) Scaler = "xbrz"; } }
    /// <summary>Journey: Rahmenlinien, Spaltenbalken und Menue-Auswahl als Sixel-Overlay statt Textglyphen (nur mit Sixel-Ausgabe). Default an.</summary>
    [JsonPropertyName("frameOverlay")]
    public bool FrameOverlay { get; set; } = true;

    /// <summary>Pictures in the text (Magnetic, TADS) and the title picture centred instead of left-aligned (terminal; the web client has its own setting). Not V6: there the game places them.</summary>
    [JsonPropertyName("centerPictures")]
    public bool CenterPictures { get; set; }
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
    public int Volume { get; set; } = 255;   // 0-255, scales sound effects (not the system beep)
}
