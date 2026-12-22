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
[JsonDerivedType(typeof(AnimationMessage),     "animation")]
[JsonDerivedType(typeof(UpperWindowMessage),   "upper-window")]
[JsonDerivedType(typeof(SoundMessage),         "sound")]
[JsonDerivedType(typeof(BannerPanelsMessage),  "banner-panels")]
[JsonDerivedType(typeof(WebUiMessage),         "webui")]
[JsonDerivedType(typeof(MouseModeMessage),     "mouse-mode")]
[JsonDerivedType(typeof(FlowBreakMessage),     "flow-break")]
[JsonDerivedType(typeof(MainCursorMessage),     "main-cursor")]
public abstract record ServerMessage;

/// <summary>Glk mouse input: while <paramref name="On"/> a click in the upper window is sent as <c>glk-mouse:row:column</c> input (1-based cell).</summary>
public sealed record MouseModeMessage(bool On) : ServerMessage;

/// <summary>TADS WebUI game: the client shows the game's own page (this host, <paramref name="Port"/> + <paramref name="Path"/>) in a frame.</summary>
public sealed record WebUiMessage(int Port, string Path) : ServerMessage;

public sealed record GameOutputMessage(
    string Text,
    int    Style   = 0,
    string FgColor = "",
    string BgColor = "",
    bool   Clear   = false,
    string Link    = ""    // TADS <a href>: a click sends this as input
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
    string BgColor = "",
    bool   NoEcho  = false   // Glk: the game prints the typed command itself, the client does not keep the typed text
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

/// <summary>Inline picture in the text flow (Magnetic Scrolls, TADS), Src = data URL. <c>Center</c>: centred (TADS &lt;center&gt;);
/// <c>Natural</c>: natural size (TADS) instead of the fixed width of Magnetic pictures.</summary>
public sealed record PictureMessage(string Src, bool Center = false, bool Natural = false, string? Float = null, int? Win = null) : ServerMessage;   // Win: graphics window canvas (clickable)

/// <summary>Glk flow break: the client ends the text flow around floating pictures.</summary>
public sealed record FlowBreakMessage : ServerMessage;

// Hugo menus: the following output overwrites the main text from this line (counted since the last clear) and column, both 0-based
public sealed record MainCursorMessage(int Row, int Col) : ServerMessage;

/// <summary>Animation of the last inline picture (Magnetic Windows): data URLs of its steps, shown one per 100 ms, once.</summary>
public sealed record AnimationMessage(string[] Frames) : ServerMessage;

/// <summary>Sound effect played in the browser (HTML5 Audio). <c>Src</c> = WAV data URL, sent only the first time a number is
/// played (the client keeps it); Volume 0..1; Repeats 255 = forever; Stop = stop this number. Numbers 1/2 without Src = beeps.
/// <c>Layer</c> (TADS): only sounds of the same layer stop each other; without it one sound plays at a time.
/// <c>FadeIn</c>/<c>FadeOut</c> (TADS, seconds): fade in at the start, out before the end; with <c>Stop</c> the fade-out time.</summary>
public sealed record SoundMessage(int Number, string? Src, double Volume, int Repeats, bool Stop, string? Layer = null,
    double FadeIn = 0, double FadeOut = 0) : ServerMessage;

/// <summary>Upper window (window 1) of a V4+ text game: fixed-pitch rows; <c>Reverse</c> marks reverse-video cells with '1';
/// <c>Pictures</c> (TADS banners above the main text) lie over cells of the grid.</summary>
public sealed record UpperWindowMessage(string[] Lines, string[] Reverse, string[] Attrs, string[] Palette, UpperPicture[]? Pictures = null) : ServerMessage;

/// <summary>Picture fitted into <see cref="Cols"/> x <see cref="Rows"/> cells at 0-based <see cref="Row"/>/<see cref="Col"/> of the
/// upper window; <see cref="Image"/> = data URL, sent only the first time (like <see cref="PanelGrid"/>).</summary>
public sealed record UpperPicture(int Row, int Col, int Cols, int Rows, string Name, string? Image = null, bool Fit = false);   // Fit: scaled into its cells (Hugo)

/// <summary>TADS banners beside and below the main text: cell grids like <see cref="UpperWindowMessage"/> (null = none).</summary>
public sealed record BannerPanelsMessage(PanelGrid? Left, PanelGrid? Right, PanelGrid? Bottom, string[] Palette) : ServerMessage;

/// <summary>Rows of a banner panel: text, reverse-video flags ('1') and palette indexes per cell; a picture filling the panel
/// (<see cref="Image"/> = data URL, sent only the first time; later only its <see cref="ImageName"/>).</summary>
public sealed record PanelGrid(string[] Lines, string[] Reverse, string[] Attrs, string? ImageName = null, string? Image = null, int Row = 0, int Col = 1);   // Row/Col: 1-based screen cell of the first cell (to map clicks)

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