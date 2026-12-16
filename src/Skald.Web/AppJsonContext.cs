using System.Text.Json.Serialization;

namespace Skald.Web;

/// <summary>Response DTO for the GET /about endpoint.</summary>
public sealed record AboutResponse(
    string Name,
    string Version,
    string Standard,
    string Description);

/// <summary>
/// Response DTO for the GET /strings endpoint.
/// Contains all localizable UI strings for the web client.
/// </summary>
public sealed record StringsResponse(
    // Header buttons
    string Play,
    string Save,
    string Load,
    string Restart,
    string Settings,
    string About,
    // Overlay
    string SelectGame,
    string StartGame,
    string NoGamesFound,
    string Ready,
    // Modal titles
    string SaveTitle,
    string LoadTitle,
    string SettingsTitle,
    string AboutTitle,
    // Modal buttons
    string CloseBtn,
    string CancelBtn,
    string SaveBtn,
    string LoadBtn,
    // Settings labels
    string FontSize,
    string Font,
    string LineHeight,
    string Theme,
    string Language,
    string LangSystem,
    string Scaler,
    string ScalerDefault,
    string CenterPictures,
    string FontRestart,
    // Save/Load modal labels
    string SlotName,
    string ExistingSlots,
    string NoSavesFound,
    // Runtime status texts
    string Loading,
    string Disconnected,
    string ConnectionClosed,
    string GameOver,
    string GameOverSelect,
    string WsError,
    string GamesLoadError,
    string GameLibrary,
    string WebUiOpened,
    string OpenGameFolder,
    string OpenGameFolderLocalOnly,
    string ExtractImages,
    string ExtractBusy);

/// <summary>
/// Source-generated JSON context for HTTP endpoint responses.
/// Replaces reflection-based serialization — required for PublishTrimmed builds.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(AboutResponse))]
[JsonSerializable(typeof(StringsResponse))]
public partial class AppJsonContext : JsonSerializerContext { }
