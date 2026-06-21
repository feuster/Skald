namespace Skald.Terminal;

/// <summary>
/// Best-effort detection of Sixel graphics support in the host terminal.
///
/// There is no universal, non-blocking way to query every terminal reliably
/// (the "proper" approach — sending a Device Attributes (DA1) request
/// <c>ESC[c</c> and parsing the reply for attribute "4" — requires raw-mode
/// stdin and a read timeout, which is risky to do unconditionally on every
/// host including CI/redirected-output scenarios). Detection therefore
/// relies on well-known environment-variable signatures used by terminal
/// emulators that ship with Sixel support.
///
/// **Windows Terminal**: Sixel support landed in Preview 1.22 (Aug 2024) and
/// was promoted to the STABLE channel in Windows Terminal 1.22 (~early 2025,
/// see https://devblogs.microsoft.com/commandline/windows-terminal-preview-1-23-release/
/// and https://devblogs.microsoft.com/commandline/windows-terminal-preview-1-22-release/).
/// As of mid-2026 that is well over a year in stable, with ongoing Sixel-related
/// fixes still landing (e.g. terminal release v1.24.x). Windows Terminal sets
/// the `WT_SESSION` environment variable for every session, so its presence is
/// treated as a positive Sixel signal. Users on a very old, never-updated
/// pre-1.22 Windows Terminal (auto-update is on by default via the Microsoft
/// Store) can opt out via `SKALD_SIXEL=0`.
///
/// Users can always force the decision via <c>config.json</c> ("graphics":
/// { "mode": "sixel" | "halfBlock" }) or the SKALD_SIXEL=1 / SKALD_SIXEL=0
/// environment variable, which always takes precedence over auto-detection.
/// </summary>
public static class SixelCapability
{
    private static readonly string[] KnownSixelTermPrograms =
        { "WezTerm", "mintty", "foot", "contour", "MobaXterm" };

    /// <summary>Detects Sixel support from the current process environment.</summary>
    public static bool Detect() => Detect(Environment.GetEnvironmentVariables());

    /// <summary>
    /// Detects Sixel support from the given environment-variable map.
    /// Exposed as a separate overload so the heuristic is unit-testable
    /// without touching the real process environment.
    /// </summary>
    public static bool Detect(System.Collections.IDictionary env)
    {
        string? Get(string key) => env.Contains(key) ? env[key] as string : null;

        var force = Get("SKALD_SIXEL");
        if (force == "1") return true;
        if (force == "0") return false;

        var term        = Get("TERM") ?? "";
        var termProgram = Get("TERM_PROGRAM") ?? "";
        var wtSession    = Get("WT_SESSION");

        if (!string.IsNullOrEmpty(wtSession)) return true; // Windows Terminal (stable Sixel support since 1.22)
        if (term.Contains("sixel", StringComparison.OrdinalIgnoreCase)) return true;
        if (term.Contains("mlterm", StringComparison.OrdinalIgnoreCase)) return true;

        foreach (var known in KnownSixelTermPrograms)
            if (termProgram.Contains(known, StringComparison.OrdinalIgnoreCase)) return true;

        return false;
    }
}
