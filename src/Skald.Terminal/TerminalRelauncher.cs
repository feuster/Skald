using System.Diagnostics;

namespace Skald.Terminal;

/// <summary>
/// Restarts Skald inside Windows Terminal (<c>wt.exe</c>) when the current host
/// cannot display Sixel graphics (typically the classic conhost, e.g. after a
/// double click on Skald.exe). Detection is <see cref="SixelCapability.Detect()"/>.
/// If wt.exe is not available, nothing happens and the caller continues in the
/// current host (graphics fall back to text mode in <c>TerminalApp</c>).
///
/// Opt out: <c>--no-restart</c> or environment variable <c>SKALD_NO_RESTART=1</c>.
/// </summary>
public static class TerminalRelauncher
{
    public const string RestartMarker = "--wt-restarted";

    /// <summary>
    /// Starts a new Windows Terminal running this executable with the same arguments
    /// and working directory. Returns true if it was started; the caller must then exit.
    /// </summary>
    public static bool TryRelaunchInSixelTerminal(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return false;
            if (args.Contains(RestartMarker) || args.Contains("--no-restart")) return false;
            if (Environment.GetEnvironmentVariable("SKALD_NO_RESTART") == "1") return false;
            if (Console.IsInputRedirected || Console.IsOutputRedirected) return false;
            if (SixelCapability.Detect()) return false;

            var exe = Environment.ProcessPath;
            var wt  = FindWindowsTerminal();
            if (string.IsNullOrEmpty(exe) || wt is null) return false;

            // ShellExecute (like Start-Process / Explorer): CreateProcess on the wt.exe
            // app-execution alias did not start the terminal reliably.
            var parts = new List<string> { "-d", Environment.CurrentDirectory.TrimEnd('\\') + "\\.", exe };
            parts.AddRange(args);
            parts.Add(RestartMarker);

            var psi = new ProcessStartInfo(wt)
            {
                UseShellExecute = true,
                Arguments = string.Join(' ', parts.Select(Quote)),
            };
            var started = DateTime.Now;
            using var p = Process.Start(psi);
            if (p is null) return false;
            // Exiting at once closes the default-terminal handoff tab; on a cold start that
            // can end the Windows Terminal process before the new window exists (start lost).
            WaitForRelaunchedInstance(exe, started, TimeSpan.FromSeconds(10));
            return true;
        }
        catch
        {
            return false; // never block startup: continue in the current host
        }
    }

    /// <summary>Waits until another process of this executable has started after <paramref name="since"/>.</summary>
    private static void WaitForRelaunchedInstance(string exe, DateTime since, TimeSpan timeout)
    {
        var name  = Path.GetFileNameWithoutExtension(exe);
        var self  = Environment.ProcessId;
        var until = DateTime.Now + timeout;
        while (DateTime.Now < until)
        {
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                    try { if (p.Id != self && p.StartTime >= since) return; } catch { /* exited or no access */ }
            Thread.Sleep(100);
        }
    }

    /// <summary>Quotes one argument for a Windows command line (CommandLineToArgvW rules).</summary>
    private static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
        var sb = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') { sb.Append('\\', backslashes * 2 + 1).Append('"'); }
            else          { sb.Append('\\', backslashes).Append(c); }
            backslashes = 0;
        }
        sb.Append('\\', backslashes * 2).Append('"');
        return sb.ToString();
    }

    private static string? FindWindowsTerminal()
    {
        var alias = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "wt.exe");
        if (File.Exists(alias)) return alias;

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "wt.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { /* ignore malformed PATH entries */ }
        }
        return null;
    }
}

