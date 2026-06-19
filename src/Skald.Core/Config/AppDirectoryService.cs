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

    public AppDirectoryService(string? baseDir = null)
    {
        var root = baseDir ?? ResolveBaseDir();

        GamePath  = EnsureDir(Path.Combine(root, "GAME")).OrDefault(Path.Combine(root, "GAME"));
        SavePath  = EnsureDir(Path.Combine(root, "SAVE")).OrDefault(Path.Combine(root, "SAVE"));
        DataPath  = EnsureDir(Path.Combine(root, "DATA")).OrDefault(Path.Combine(root, "DATA"));
        ThemePath = EnsureDir(Path.Combine(DataPath, "themes")).OrDefault(Path.Combine(DataPath, "themes"));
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
