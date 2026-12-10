using System.Text.Json.Serialization;

namespace Skald.Web;

/// <summary>
/// Source-generated JSON context for all WebSocket message types.
/// Replaces reflection-based serialization — required for PublishTrimmed builds.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy        = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ServerMessage))]
[JsonSerializable(typeof(GameOutputMessage))]
[JsonSerializable(typeof(StatusLineMessage))]
[JsonSerializable(typeof(DialogRequestMessage))]
[JsonSerializable(typeof(ThemeUpdateMessage))]
[JsonSerializable(typeof(InputRequestMessage))]
[JsonSerializable(typeof(ErrorMessage))]
[JsonSerializable(typeof(GameEndedMessage))]
[JsonSerializable(typeof(GfxInitMessage))]
[JsonSerializable(typeof(GfxOpsMessage))]
[JsonSerializable(typeof(PictureMessage))]
[JsonSerializable(typeof(UpperWindowMessage))]
[JsonSerializable(typeof(SoundMessage))]
[JsonSerializable(typeof(ClientMessage))]
[JsonSerializable(typeof(InputMessage))]
[JsonSerializable(typeof(DialogResponseMessage))]
[JsonSerializable(typeof(CommandMessage))]
[JsonSerializable(typeof(GfxMetricsMessage))]
internal partial class WsJsonContext : JsonSerializerContext { }
