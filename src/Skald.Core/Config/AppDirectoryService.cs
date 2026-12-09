namespace Skald.Config;

/// <summary>
/// Creates and validates the three working directories on first run.
/// All paths are relative to the executable unless running as AppImage/Flatpak,
/// in which case XDG_DATA_HOME is used for SAVE and DATA.
/// </summary>
public sealed class AppDirectoryService
{
    public string GamePath  { get; }
    public string SavePath  { get; }
    public string DataPath  { get; }
    public string ThemePath { get; }

    /// <param name="fallbackBase">Per-user folder used for a directory that cannot be written under
    /// <paramref name="baseDir"/> (e.g. C:\Program Files\Skald without admin rights);
    /// default %APPDATA%\Skald (Linux: ~/.config/Skald).</param>
    public AppDirectoryService(string? baseDir = null, string? fallbackBase = null)
    {
        var root = baseDir ?? ResolveBaseDir();
        var fallback = fallbackBase ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Skald");

        GamePath  = Resolve(root, fallback, "GAME");
        SavePath  = Resolve(root, fallback, "SAVE");
        DataPath  = Resolve(root, fallback, "DATA");
        ThemePath = EnsureDir(Path.Combine(DataPath, "themes")).OrDefault(Path.Combine(DataPath, "themes"));
    }

    private static string Resolve(string root, string fallback, string name)
    {
        var path = Path.Combine(root, name);
        if (EnsureDir(path).IsOk) return path;
        return EnsureDir(Path.Combine(fallback, name)).OrDefault(path);
    }

    private static string ResolveBaseDir()
    {
        // Running as AppImage on Linux → use XDG config home
        if (Environment.GetEnvironmentVariable("APPIMAGE") is not null)
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
                   ?? Path.Combine(Environment.GetFolderPath(
                          Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(xdg, "Skald");
        }

        // Default: prefer working directory if it already has GAME or DATA
        // (user running from repo root or install dir); otherwise next to exe.
        var cwd = Directory.GetCurrentDirectory();
        if (Directory.Exists(Path.Combine(cwd, "GAME")) ||
            Directory.Exists(Path.Combine(cwd, "DATA")))
            return cwd;

        return AppContext.BaseDirectory;
    }

    private static Result<string> EnsureDir(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".skald_probe");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return Result<string>.Ok(path);
        }
        catch (Exception ex)
        {
            return Result<string>.Fail($"Cannot create {path}: {ex.Message}");
        }
    }
}
