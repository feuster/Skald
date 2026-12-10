using System.Text.Json.Serialization;

namespace Skald.Web;

// ── Server → Client messages ─────────────────────────────────────────────────

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(GameOutputMessage),    "game-output")]
[JsonDerivedType(typeof(StatusLineMessage),    "status-line")]
[JsonDerivedType(typeof(DialogRequestMessage), "dialog-request")]
[JsonDerivedType(typeof(ThemeUpdateMessage),   "theme-update")]
[JsonDerivedType(typeof(InputRequestMessage),  "input-request")]
[JsonDerivedType(typeof(ErrorMessage),         "error")]
[JsonDerivedType(typeof(GameEndedMessage),     "game-ended")]
[JsonDerivedType(typeof(GfxInitMessage),       "gfx-init")]
[JsonDerivedType(typeof(GfxOpsMessage),        "gfx")]
[JsonDerivedType(typeof(PictureMessage),       "picture")]
[JsonDerivedType(typeof(UpperWindowMessage),   "upper-window")]
[JsonDerivedType(typeof(SoundMessage),         "sound")]
public abstract record ServerMessage;

public sealed record GameOutputMessage(
    string Text,
    int    Style   = 0,
    string FgColor = "",
    string BgColor = "",
    bool   Clear   = false
) : ServerMessage;

public sealed record StatusLineMessage(string Left, string Right) : ServerMessage;

public sealed record DialogRequestMessage(
    string    Kind,
    string    DefaultName = "",
    string[]? Slots       = null   // available slot names (for restore) or existing saves (for save)
) : ServerMessage;

public sealed record ThemeUpdateMessage(string Css) : ServerMessage;

public sealed record InputRequestMessage(
    string Mode,
    int    TimeoutMs = 0,
    // Graphics mode only: absolute canvas position/colours for the client-side live echo.
    int    CursorX = 0,
    int    CursorY = 0,
    int    LimitX  = 0,
    int    Style   = 0,
    string FgColor = "",
    string BgColor = ""
) : ServerMessage;

/// <summary>Switches the client to the V6 canvas renderer (fixed pixel surface).</summary>
public sealed record GfxInitMessage(
    int Width, int Height, int CellWidth, int CellHeight, string FgColor, string BgColor
) : ServerMessage;

/// <summary>
/// Batch of canvas draw ops, each a TAB-separated string:
///   T x y style fg bg text      text run (cell grid, CellWidth per char)
///   F x y w h color             fill rectangle
///   S x y w h dy color          scroll rectangle up by dy px (negative = down), vacated area filled with color
///   P num base64png             register picture (sent once per picture number)
///   D num x y w h               draw registered picture scaled to w x h
/// </summary>
public sealed record GfxOpsMessage(string[] Ops) : ServerMessage;

/// <summary>Inline picture in the text flow (Magnetic Scrolls), Src = data URL.</summary>
public sealed record PictureMessage(string Src) : ServerMessage;

/// <summary>Sound effect played in the browser (HTML5 Audio). <c>Src</c> = WAV data URL, sent only the first time a number is
/// played (the client keeps it); Volume 0..1; Repeats 255 = forever; Stop = stop this number. Numbers 1/2 without Src = beeps.</summary>
public sealed record SoundMessage(int Number, string? Src, double Volume, int Repeats, bool Stop) : ServerMessage;

/// <summary>Upper window (window 1) of a V4+ text game: fixed-pitch rows; <c>Reverse</c> marks reverse-video cells with '1'.</summary>
public sealed record UpperWindowMessage(string[] Lines, string[] Reverse, string[] Attrs, string[] Palette) : ServerMessage;

public sealed record ErrorMessage(string Text) : ServerMessage;

/// <summary>Sent by the server when @quit terminates the game normally.</summary>
public sealed record GameEndedMessage() : ServerMessage;

// ── Client → Server messages ─────────────────────────────────────────────────

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(InputMessage),          "input")]
[JsonDerivedType(typeof(DialogResponseMessage), "dialog-response")]
[JsonDerivedType(typeof(CommandMessage),        "command")]
[JsonDerivedType(typeof(GfxMetricsMessage),    "gfx-metrics")]
public abstract record ClientMessage;

public sealed record InputMessage(string Value) : ClientMessage;

/// <summary>Response to a dialog-request. Path is null when the user cancels.</summary>
public sealed record DialogResponseMessage(string? Path) : ClientMessage;

public sealed record CommandMessage(
    string  Action,
    string? Argument = null,
    string? Scaler   = null,  // optional on 'load': client's picture scaler choice (empty = server default)
    int?    FontPx   = null   // optional on 'load': client's font-size setting, used for the V6 canvas
) : ClientMessage;


/// <summary>V6 canvas: advance widths (px) of chars 32..126 in the client's roman/bold fonts, plus the width used for everything else.</summary>
public sealed record GfxMetricsMessage(int[] Roman, int[] Bold, int Other) : ClientMessage;