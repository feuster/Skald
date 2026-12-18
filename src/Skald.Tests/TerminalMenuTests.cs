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
    private const int SettingsItems = 12;   // toggle sound, volume, undo, colours, scaler, frame, centre pictures, theme, error level, language, auto-unpack, back
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "skald menu-" + Guid.NewGuid().ToString("N"));   // space: like C:\Program Files\Skald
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
    public void Settings_VolumeSlider_ArrowKeysAndSaved(string lang)
    {
        _con.EmitAnsiSequences();   // to see the cursor hide/show sequences
        var (app, cfg, dirs) = App(lang);
        Choose(1);
        foreach (var k in new[] { ConsoleKey.Home, ConsoleKey.LeftArrow,                   // 0, stays 0
                                  ConsoleKey.UpArrow, ConsoleKey.UpArrow, ConsoleKey.UpArrow, ConsoleKey.UpArrow, ConsoleKey.UpArrow,   // 125
                                  ConsoleKey.RightArrow, ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.Enter })                 // 130
            _con.Input.PushKey(k);
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Equal(130, cfg.Sound.Volume);
        Assert.Contains("130/255", _con.Output);
        Assert.True(_con.Output.IndexOf("\x1b[?25h") > _con.Output.IndexOf("\x1b[?25l") && _con.Output.Contains("\x1b[?25l"));   // cursor hidden behind the bar, shown again
        Assert.Equal(130, ConfigLoader.Load(dirs.DataPath).Sound.Volume);
    }

    [Fact]
    public void Settings_VolumeSlider_EndAndEscape()
    {
        var (app, cfg, _) = App("en");
        cfg.Sound.Volume = 80;
        Choose(1); _con.Input.PushKey(ConsoleKey.End); _con.Input.PushKey(ConsoleKey.Escape);   // Esc: old value stays
        Choose(1); _con.Input.PushKey(ConsoleKey.End); _con.Input.PushKey(ConsoleKey.UpArrow); _con.Input.PushKey(ConsoleKey.Enter);
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.Equal(255, cfg.Sound.Volume);   // End = 255, Up does not go past it
        Assert.Contains("80/255", _con.Output);
    }

    [Theory]
    [InlineData(8, 255, 1.0)]
    [InlineData(8, 0, 0.0)]
    [InlineData(4, 255, 0.3162)]   // half the game volume = -10 dB, like Windows Frotz
    [InlineData(2, 255, 0.1)]      // quarter = -20 dB
    [InlineData(1, 255, 0.0316)]   // Frotz: -30 dB
    [InlineData(255, 128, 0.3183)] // user setting about half = about -10 dB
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
        var sound = cfg.Sound.Enabled; var colours = cfg.AllowGameColors; var frame = cfg.Graphics.FrameOverlay; var center = cfg.Graphics.CenterPictures;
        Choose(0);                     // toggle sound
        Choose(3);                     // toggle game colours
        Choose(5);                     // toggle frame overlay
        Choose(6);                     // toggle centred pictures
        Choose(7); Choose(2);          // theme -> "infocom"
        Choose(4); Choose(1);          // scaler -> first scaler family
        Choose(8); Choose(2);          // error level -> All
        Choose(9); Choose(1);          // language -> de (the menu is German from now on)
        Choose(10);                    // toggle unpacking disk images automatically
        Choose(SettingsItems - 1);
        app.ShowSettings();
        Assert.True(cfg.AutoExtractImages);   // off by default
        Assert.Equal(!sound, cfg.Sound.Enabled);
        Assert.Equal(!colours, cfg.AllowGameColors);
        Assert.Equal(!frame, cfg.Graphics.FrameOverlay);
        Assert.Equal(!center, cfg.Graphics.CenterPictures);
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

    [Theory]
    [InlineData('o')]
    [InlineData('0')]   // 0 too: O and 0 look alike
    public async Task MainMenu_LoadGame_NoStories_OpensGameFolder(char key)
    {
        var (app, _, dirs) = App("en");
        Directory.Delete(dirs.GamePath, true);           // OpenFolder creates it again
        var started = new List<System.Diagnostics.ProcessStartInfo>();
        var saved = TerminalApp.StartProcess;
        TerminalApp.StartProcess = started.Add;          // no file manager window in tests
        try
        {
            Choose(0); _con.Input.PushCharacter(key);
            Choose(3);
            await app.RunAsync();
        }
        finally { TerminalApp.StartProcess = saved; }
        var psi = Assert.Single(started);
        var path = Path.GetFullPath(dirs.GamePath).TrimEnd('\\', '/');
        Assert.True(Directory.Exists(path));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("explorer.exe", psi.FileName);
            Assert.Equal($"\"{path}\"", psi.Arguments);   // quoted: the path contains a space
        }
        else Assert.Equal([path], psi.ArgumentList);
    }

    [Fact]
    public async Task MainMenu_LoadGame_SelectionOpensGameFolderAndGoesBack()
    {
        var (app, _, dirs) = App("de");
        Directory.CreateDirectory(dirs.GamePath);
        File.WriteAllBytes(Path.Combine(dirs.GamePath, "zork1.z3"), new byte[64]);   // one game: the list is shown all the same
        var started = new List<System.Diagnostics.ProcessStartInfo>();
        var saved = TerminalApp.StartProcess;
        TerminalApp.StartProcess = started.Add;          // no file manager window in tests
        try
        {
            Choose(0);                                   // main menu: load game
            Choose(0);                                   // [GAME-Ordner öffnen], [Disk-Images ... entpacken], zork1.z3, <- Zurück
            Choose(1); _con.Input.PushKey(ConsoleKey.Enter);   // unpack images: none there, any key
            Choose(3);                                   // list again: back to the main menu
            Choose(3);                                   // quit
            await app.RunAsync();
        }
        finally { TerminalApp.StartProcess = saved; }
        Assert.Single(started);
        Assert.Contains("GAME-Ordner", _con.Output);
        Assert.Contains("Keine Disk-Images oder Archive gefunden", _con.Output);
        Assert.DoesNotContain("wird geladen", _con.Output);
    }

    [Theory]
    [InlineData(GraphicsMode.HalfBlock)]
    [InlineData(GraphicsMode.Sixel)]   // redirected output (test host, pipes): never Sixel bytes, ASCII logo instead
    public void Logo_WithoutSixelOutput_IsAsciiArt(GraphicsMode mode)
    {
        var cfg = new InterpreterConfig();
        cfg.Graphics.Mode = mode;
        var stdout = Console.Out;
        using var raw = new StringWriter();
        Console.SetOut(raw);
        try { TerminalApp.WriteLogo(cfg); }
        finally { Console.SetOut(stdout); }
        Assert.Contains("/ ___|", _con.Output);           // Figlet "Skald"
        Assert.DoesNotContain("\x1bP", raw.ToString());   // no Sixel (DCS) written past Spectre
    }

    [Fact]
    public void Print_LineFillingWidthExactly_ThenNewLine_GivesNoBlankLine()
    {
        // Frotz: an exactly fitting line followed by new_line ends the line once (ZorkZero Kitchen, "A baker").
        var io = new FixedWidthIO();
        var stdout = Console.Out;
        using var raw = new StringWriter();
        Console.SetOut(raw);
        try
        {
            io.Print(new string('x', io.ScreenWidth));
            io.PrintLine();
            io.Print("next");
            io.PrintLine();
        }
        finally { Console.SetOut(stdout); }
        Assert.Equal(2, raw.ToString().Count(c => c == '\n'));   // auto break + the one after "next" (was 3: blank line)
    }

    [Fact]
    public void EraseWindow0_ResetsTheColumn_SoTheNextTextDoesNotWrapEarly()
    {
        var io = new FixedWidthIO();
        var stdout = Console.Out;
        using var raw = new StringWriter();
        Console.SetOut(raw);
        try
        {
            io.Print(new string('x', 30));                     // the last line of the old page has no line break
            io.EraseWindow(0);
            io.Print("aaaa bbbb cccc dddd eeee");              // 24 characters fit the 40 columns from column 0
            io.PrintLine();
        }
        finally { Console.SetOut(stdout); }
        Assert.Equal(1, raw.ToString().Count(c => c == '\n'));   // only the final break (was 2: wrapped at the stale column 30)
    }

    private sealed class FixedWidthIO : TerminalIO { public override int ScreenWidth => 40; }   // test host has no console

    [Fact]
    public async Task MainMenu_LoadGame_FileNamesWithBrackets_DoNotCrash()
    {
        var (app, _, dirs) = App("en");
        var bad = new byte[64]; bad[0] = 7;               // V7: not supported -> message, back to the menu
        File.WriteAllBytes(Path.Combine(dirs.GamePath, "a [r1].z5"), bad);
        File.WriteAllBytes(Path.Combine(dirs.GamePath, "b.z5"), bad);
        Choose(0); Choose(2);                             // load game, "a [r1].z5" (below "[Open GAME folder]" and "[Unpack ...]")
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
