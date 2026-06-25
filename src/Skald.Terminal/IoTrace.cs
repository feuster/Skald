namespace Skald.Terminal;

/// <summary>
/// Opt-in diagnostic trace for the IO layer's cursor/window positioning
/// decisions (SetCursor, DrawPicture, Print, SetWindow), written to a
/// separate log FILE rather than stdout so it never interferes with the
/// actual game's console rendering. Off by default (zero overhead beyond
/// one environment-variable check) — enable with the SKALD_IO_TRACE
/// environment variable set to a file path.
///
/// This exists specifically to diagnose v6 window/cursor positioning bugs
/// (Bug #35-#38) without needing screen-capture access to the user's
/// terminal: the user runs normally in their own visible console, and the
/// positioning decisions get recorded in parallel for offline analysis.
/// </summary>
internal static class IoTrace
{
    private static readonly string? Path = Environment.GetEnvironmentVariable("SKALD_IO_TRACE");
    private static readonly object Gate = new();

    public static bool Enabled => Path is not null;

    public static void Log(string message)
    {
        if (Path is null) return;
        lock (Gate)
        {
            try
            {
                File.AppendAllText(Path,
                    $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch { /* tracing must never crash the game */ }
        }
    }

    /// <summary>Reads the real console cursor position, or "(?,?)" if unavailable.</summary>
    public static string Cursor()
    {
        try { return $"({Console.CursorLeft},{Console.CursorTop})"; }
        catch { return "(?,?)"; }
    }

    public static int SafeCursorLeft() { try { return Console.CursorLeft; } catch { return 0; } }
    public static int SafeCursorTop()  { try { return Console.CursorTop;  } catch { return 0; } }

    public static string Truncate(string s) => s.Length > 60 ? s[..60] + "…" : s;
}
