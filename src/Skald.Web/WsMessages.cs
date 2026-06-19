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
    int    TimeoutMs = 0
) : ServerMessage;

public sealed record ErrorMessage(string Text) : ServerMessage;

/// <summary>Sent by the server when @quit terminates the game normally.</summary>
public sealed record GameEndedMessage() : ServerMessage;

// ── Client → Server messages ─────────────────────────────────────────────────

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(InputMessage),          "input")]
[JsonDerivedType(typeof(DialogResponseMessage), "dialog-response")]
[JsonDerivedType(typeof(CommandMessage),        "command")]
public abstract record ClientMessage;

public sealed record InputMessage(string Value) : ClientMessage;

/// <summary>Response to a dialog-request. Path is null when the user cancels.</summary>
public sealed record DialogResponseMessage(string? Path) : ClientMessage;

public sealed record CommandMessage(
    string  Action,
    string? Argument = null
) : ClientMessage;
