using Skald.Config;
using Skald.Terminal;
using Spectre.Console;
using Spectre.Console.Testing;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Terminal menus (Spectre.Console prompts) driven with simulated keys. AnsiConsole.Console is process-wide,
/// so these tests run in one collection. Every localized or file-derived text must be escaped: "[0-255]" in a
/// prompt was read as a style and crashed the settings menu.
/// </summary>
[CollectionDefinition(nameof(TerminalMenuTests), DisableParallelization = true)]   // AnsiConsole.Console is swapped globally
public sealed class TerminalMenuCollection;

[Collection(nameof(TerminalMenuTests))]
public sealed class TerminalMenuTests : IDisposable
{
    private const int SettingsItems = 10;   // toggle sound, volume, undo, colours, scaler, frame, theme, error level, language, back
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "skald-menu-" + Guid.NewGuid().ToString("N"));
    private readonly IAnsiConsole _saved = AnsiConsole.Console;
    private readonly TestConsole _con = new();

    public TerminalMenuTests()
    {
        _con.Interactive();
        _con.Profile.Width = 120;
        AnsiConsole.Console = _con;
    }

    public void Dispose()
    {
        AnsiConsole.Console = _saved;
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (TerminalApp app, InterpreterConfig cfg, AppDirectoryService dirs) App(string lang)
    {
        var dirs = new AppDirectoryService(_dir);
        var cfg = new InterpreterConfig { Language = lang };
        return (new TerminalApp(dirs, cfg, ResxLocalizer.Create(lang)), cfg, dirs);
    }

    /// <summary>Selects entry <paramref name="index"/> (0-based) of a selection prompt; the cursor starts at the top.</summary>
    private void Choose(int index)
    {
        for (var i = 0; i < index; i++) _con.Input.PushKey(ConsoleKey.DownArrow);
        _con.Input.PushKey(ConsoleKey.Enter);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Settings_SetVolume_DoesNotCrashAndIsSaved(string lang)
    {
        var (app, cfg, dirs) = App(lang);
        Choose(1); _con.Input.PushTextWithEnter("300");   // out of range: rejected, asked again
        _con.Input.PushTextWithEnter("128");
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Equal(128, cfg.Sound.Volume);
        Assert.Contains("0-255", _con.Output);              // the prompt text itself is shown, not parsed as markup
        Assert.Equal(128, ConfigLoader.Load(dirs.DataPath).Sound.Volume);
    }

    [Theory]
    [InlineData(8, 255, 1.0)]
    [InlineData(8, 0, 0.0)]
    [InlineData(4, 255, 0.5)]
    [InlineData(255, 51, 0.2)]     // game asks loudest, user set 51/255
    [InlineData(8, 999, 1.0)]      // out of range from a hand-edited config.json
    public void SoundVolume_ScaledByUserSetting(int game, int master, double expected) =>
        Assert.Equal(expected, Skald.Sound.SoundVolume.Of(game, master), 3);

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Settings_SetUndoSlots(string lang)
    {
        var (app, cfg, _) = App(lang);
        Choose(2); _con.Input.PushTextWithEnter("7");
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Equal(7, cfg.UndoSlots);
    }

    [Fact]
    public void Settings_TogglesThemeScalerErrorLevelLanguage()
    {
        var (app, cfg, _) = App("en");
        var sound = cfg.Sound.Enabled; var colours = cfg.AllowGameColors; var frame = cfg.Graphics.FrameOverlay;
        Choose(0);                     // toggle sound
        Choose(3);                     // toggle game colours
        Choose(5);                     // toggle frame overlay
        Choose(6); Choose(2);          // theme -> "infocom"
        Choose(4); Choose(1);          // scaler -> first scaler family
        Choose(7); Choose(2);          // error level -> All
        Choose(8); Choose(1);          // language -> de (the menu is German from now on)
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Equal(!sound, cfg.Sound.Enabled);
        Assert.Equal(!colours, cfg.AllowGameColors);
        Assert.Equal(!frame, cfg.Graphics.FrameOverlay);
        Assert.Equal("infocom", cfg.Theme);
        Assert.NotEqual(Skald.Sound.PictureScaler.Off, cfg.Graphics.Scaler);
        Assert.Equal(ErrorLevel.All, cfg.ErrorLevel);
        Assert.Equal("de", cfg.Language);
        Assert.Contains("Zur", _con.Output);   // German "Zurueck" after switching
    }

    [Fact]
    public void Settings_ThemeFromConfigWithBrackets_DoesNotCrash()
    {
        var (app, cfg, _) = App("en");
        cfg.Theme = "[odd]";           // config.json is user-editable
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Contains("[odd]", _con.Output);
    }

    [Fact]
    public void SaveSlot_NamesWithBrackets_DoNotCrash()
    {
        var (app, _, _) = App("en");
        Choose(0); _con.Input.PushTextWithEnter("y");   // newest slot, confirm overwrite
        var name = app.PickSaveSlot([("Zork [old]", DateTime.Now), ("other", DateTime.Now.AddDays(-1))]);
        Assert.Equal("Zork [old]", name);
    }

    [Fact]
    public void SaveSlot_NewSlotAndCancel()
    {
        var (app, _, _) = App("en");
        Choose(1); _con.Input.PushTextWithEnter("my slot");   // "+ new slot"
        Assert.Equal("my slot", app.PickSaveSlot([("a", DateTime.Now)])?.Replace('_', ' '));
        Choose(2);                                               // "x cancel"
        Assert.Null(app.PickSaveSlot([("a", DateTime.Now)]));
    }

    [Fact]
    public void RestoreSlot_NamesWithBrackets_DoNotCrash()
    {
        var (app, _, _) = App("de");
        Choose(1);
        Assert.Equal(1, app.PickRestoreSlot([("[a]", DateTime.Now), ("b [2]", DateTime.Now)]));
        Choose(2);                                               // cancel
        Assert.Equal(-1, app.PickRestoreSlot([("[a]", DateTime.Now), ("b [2]", DateTime.Now)]));
    }

    // Main menu: load game (0), settings (1), about (2), quit (3)

    [Fact]
    public async Task MainMenu_SettingsBackAboutQuit()
    {
        var (app, _, _) = App("de");
        Choose(1); Choose(SettingsItems - 1);           // settings, back
        Choose(2); _con.Input.PushKey(ConsoleKey.Enter);   // about, any key
        Choose(3);                                      // quit
        await app.RunAsync();
        Assert.Contains("Skald", _con.Output);
    }

    [Fact]
    public async Task MainMenu_LoadGame_NoStories_ShowsHintAndReturns()
    {
        var (app, _, _) = App("en");
        Choose(0); _con.Input.PushCharacter('x');       // load game: no stories, any key except O
        Choose(3);
        await app.RunAsync();
        Assert.Contains("No story files", _con.Output);
    }

    [Fact]
    public async Task MainMenu_LoadGame_FileNamesWithBrackets_DoNotCrash()
    {
        var (app, _, dirs) = App("en");
        var bad = new byte[64]; bad[0] = 7;               // V7: not supported -> message, back to the menu
        File.WriteAllBytes(Path.Combine(dirs.GamePath, "a [r1].z5"), bad);
        File.WriteAllBytes(Path.Combine(dirs.GamePath, "b.z5"), bad);
        Choose(0); Choose(0);                             // load game, "a [r1].z5"
        _con.Input.PushCharacter('x');                    // "unsupported version": any key (no title picture without a PNG)
        Choose(3);
        await app.RunAsync();
        Assert.Contains("a [r1].z5", _con.Output);
    }

    [Fact]
    public void RestoreSlot_NoSaves_WaitsForKey()
    {
        var (app, _, _) = App("en");
        _con.Input.PushKey(ConsoleKey.Enter);
        Assert.Equal(-1, app.PickRestoreSlot([]));
    }
}
