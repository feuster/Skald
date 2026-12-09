using System.Runtime.InteropServices;
using Skald.Localization;

namespace Skald.Terminal;

/// <summary>
/// Called by the MSI during uninstall (<c>Skald.exe --uninstall-cleanup</c>, before the files are removed):
/// asks whether to delete games, saved games and settings. Default answer: keep everything.
/// Deletes the GAME/SAVE/DATA folders next to the exe and the current user's %APPDATA%\Skald.
/// </summary>
internal static class UninstallCleanup
{
    private const uint MB_YESNO = 0x4, MB_ICONQUESTION = 0x20, MB_DEFBUTTON2 = 0x100,
                       MB_SETFOREGROUND = 0x10000, MB_TOPMOST = 0x40000;
    private const int IDYES = 6;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    public static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        FreeConsole();   // no empty console window behind the question

        var loc = ResxLocalizer.Create(new LocaleDetector().Detect(null));
        var answer = MessageBoxW(IntPtr.Zero, loc.T("Uninstall.AskDeleteData"), "Skald",
            MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2 | MB_SETFOREGROUND | MB_TOPMOST);
        if (answer != IDYES) return;

        foreach (var name in new[] { "GAME", "SAVE", "DATA" })
            TryDelete(Path.Combine(AppContext.BaseDirectory, name));
        TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Skald"));
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch { /* never fail the uninstall: leftovers stay */ }
    }
}
