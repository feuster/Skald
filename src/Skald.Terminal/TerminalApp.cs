using Skald.Classic;
using Skald.Config;
using Skald.CPU;
using Skald.Graphic;
using Skald.IO;
using Skald.Large;
using Skald.Localization;
using Skald.Magnetic;
using Skald.Persistence;
using Skald.Sound;
using Spectre.Console;

namespace Skald.Terminal;

/// <summary>
/// Top-level terminal application loop.
/// Handles the main menu, game loading, and the play session.
/// </summary>
public sealed class TerminalApp
{
    private readonly AppDirectoryService _dirs;
    private readonly InterpreterConfig   _config;
    private          ILocalizer          _loc;   // mutable: rebuilt on language change

    /// <summary>
    /// Set via CLI (--story &lt;file&gt;) to skip the main menu and story-file
    /// picker entirely and boot straight into a specific game — primarily a
    /// diagnostic/automation aid (e.g. for SKALD_IO_TRACE debugging sessions)
    /// so a fixed story can be launched without navigating Spectre.Console
    /// SelectionPrompts, which GUI automation tools cannot reliably drive
    /// (see CLAUDE.md §0.5). Not used during normal interactive play.
    /// </summary>
    private readonly string? _directStoryFile;

    internal static readonly string Version =
        typeof(TerminalApp).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            is System.Reflection.AssemblyInformationalVersionAttribute[] { Length: > 0 } attrs
            ? attrs[0].InformationalVersion.Split('+')[0]
            : "1.0.0";

    public TerminalApp(AppDirectoryService dirs, InterpreterConfig config, ILocalizer loc, string? directStoryFile = null)
    {
        _dirs   = dirs;
        _config = config;
        _loc    = loc;
        _directStoryFile = directStoryFile;
    }

    public async Task RunAsync()
    {
        if (_directStoryFile is not null)
        {
            // Diagnostic/automation fast path (--story CLI arg): boot straight
            // into the given game, no menu, no story-file picker. Exit once the
            // session ends rather than falling back to the interactive menu —
            // this mode exists for scripted/automated single-shot launches.
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Skald").Color(Color.SteelBlue1));
            AnsiConsole.MarkupLine($"[grey]  {_loc.T("App.Version", Version)}[/]");
            AnsiConsole.MarkupLine($"[grey]  {Markup.Escape(_loc.T("App.Standard"))}[/]");   // supported engines
            AnsiConsole.WriteLine();
            await LoadAndPlayAsync(_directStoryFile);
            return;
        }

        while (true)
        {
            ApplyTheme(_config.Theme);   // menu always in theme colours (resets game colours after a game; also clears the screen)
            AnsiConsole.Clear();
            WriteLogo();
            AnsiConsole.MarkupLine($"[grey]  {_loc.T("App.Version", Version)}[/]");
            AnsiConsole.MarkupLine($"[grey]  {Markup.Escape(_loc.T("App.Standard"))}[/]");   // supported engines
            AnsiConsole.WriteLine();

            var choice = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title(_loc.T("App.Title"))
                    .AddChoices(
                        _loc.T("Menu.LoadGame"),
                        _loc.T("Menu.Settings"),
                        _loc.T("Menu.About"),
                        _loc.T("Menu.Quit")));

            if (choice == _loc.T("Menu.Quit"))      break;
            if (choice == _loc.T("Menu.About"))     { ShowAbout(); continue; }
            if (choice == _loc.T("Menu.Settings"))  { ShowSettings(); continue; }
            if (choice == _loc.T("Menu.LoadGame"))  await LoadAndPlayAsync();
        }
    }

    /// <summary>Volume 0-255 as a bar: Left/Right +-5, Up/Down +-25, Home/End 0/255, Enter takes it, Esc keeps the old value.</summary>
    private int VolumeSlider(int start)
    {
        const int width = 32;
        var v = Math.Clamp(start, 0, 255);
        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(_loc.T("Settings.VolumeHelp"))}[/]");
        AnsiConsole.Cursor.Hide();   // no blinking cursor behind the bar
        try
        {
            while (true)
            {
                var filled = (v * width + 127) / 255;
                AnsiConsole.Markup($"\r{Markup.Escape(_loc.T("Settings.VolumePrompt"))} [green]{new string('█', filled)}[/][grey]{new string('░', width - filled)}[/] {v,3}/255 ");
                var key = MenuKey().Key;
                switch (key)
                {
                    case ConsoleKey.Enter:      AnsiConsole.WriteLine(); return v;
                    case ConsoleKey.Escape:     AnsiConsole.WriteLine(); return start;
                    case ConsoleKey.LeftArrow:  v = Math.Max(0, v - 5);    break;
                    case ConsoleKey.RightArrow: v = Math.Min(255, v + 5);  break;
                    case ConsoleKey.DownArrow:  v = Math.Max(0, v - 25);   break;
                    case ConsoleKey.UpArrow:    v = Math.Min(255, v + 25); break;
                    case ConsoleKey.Home:       v = 0;   break;
                    case ConsoleKey.End:        v = 255; break;
                }
            }
        }
        finally { AnsiConsole.Cursor.Show(); }
    }

    /// <summary>Waits for a key in the menus. Through Spectre's input (also Console.ReadKey), so tests can drive the menus with a TestConsole.</summary>
    private static ConsoleKeyInfo MenuKey() => AnsiConsole.Console.Input.ReadKey(intercept: true) ?? default;

    // -- Settings -----------------------------------------------------------

    internal void ShowSettings()
    {
        while (true)
        {
            AnsiConsole.Clear();
            AnsiConsole.MarkupLine($"[bold steelblue1]{_loc.T("Settings.Header")}[/]\n");

            var on  = $"[green]{_loc.T("Settings.On")}[/]";
            var off = $"[grey]{_loc.T("Settings.Off")}[/]";

            var table = new Table().Border(TableBorder.Rounded).BorderColor(Color.Grey)
                .AddColumn(new TableColumn($"[grey]{_loc.T("Settings.ColSetting")}[/]").Width(26))
                .AddColumn(new TableColumn($"[grey]{_loc.T("Settings.ColValue")}[/]"));

            table.AddRow(_loc.T("Settings.ColSound"),      _config.Sound.Enabled   ? on : off);
            table.AddRow(_loc.T("Settings.ColVolume"),     $"{_config.Sound.Volume}");
            table.AddRow(_loc.T("Settings.ColUndoSlots"),  $"{_config.UndoSlots}");
            table.AddRow(_loc.T("Settings.ColGameColors"), _config.AllowGameColors ? on : off);
            table.AddRow(_loc.T("Settings.ColScaler"),     _config.Graphics.Scaler == Skald.Sound.PictureScaler.Off ? off : $"[green]{Skald.Sound.PictureScaler.DisplayName(_config.Graphics.Scaler)}[/]");
            table.AddRow(_loc.T("Settings.ColFrameOverlay"), _config.Graphics.FrameOverlay ? on : off);
            table.AddRow(_loc.T("Settings.ColCenterPictures"), _config.Graphics.CenterPictures ? on : off);
            table.AddRow(_loc.T("Settings.ColTheme"),      Markup.Escape(_config.Theme));   // config.json is user-editable
            table.AddRow(_loc.T("Settings.ColErrorLevel"), $"{_config.ErrorLevel}");
            table.AddRow(_loc.T("Settings.ColLanguage"),   _config.Language ?? _loc.T("Settings.System"));
            table.AddRow(_loc.T("Settings.ColAutoExtract"), _config.AutoExtractImages ? on : off);
            AnsiConsole.Write(table);
            AnsiConsole.WriteLine();

            var toggleSound  = _loc.T("Settings.ToggleSound");
            var setVolume    = _loc.T("Settings.SetVolume");
            var setUndo      = _loc.T("Settings.SetUndoSlots");
            var toggleColors = _loc.T("Settings.ToggleColors");
            var setScaler    = _loc.T("Settings.SetScaler");
            var toggleFrame  = _loc.T("Settings.ToggleFrameOverlay");
            var toggleCenter = _loc.T("Settings.ToggleCenterPictures");
            var setTheme     = _loc.T("Settings.SetTheme");
            var setError     = _loc.T("Settings.SetErrorLevel");
            var setLang      = _loc.T("Settings.SetLanguage");
            var toggleExtract = _loc.T("Settings.ToggleAutoExtract");
            var back         = _loc.T("Settings.Back");   // "<- Back" / "<- Zuruck" (ASCII, no Unicode arrow)

            var action = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title($"[cyan]{_loc.T("Settings.ChangeSetting")}[/]")
                    .HighlightStyle(new Style(Color.Cyan1))
                    .AddChoices(toggleSound, setVolume, setUndo,
                                toggleColors, setScaler, toggleFrame, toggleCenter, setTheme, setError, setLang, toggleExtract, back));

            if (action == back) break;

            if (action == toggleExtract)
            {
                _config.AutoExtractImages = !_config.AutoExtractImages;   // persisted; applies the next time the game list is shown
            }
            else if (action == toggleSound)
            {
                _config.Sound.Enabled = !_config.Sound.Enabled;
            }
            else if (action == setVolume)
            {
                _config.Sound.Volume = VolumeSlider(_config.Sound.Volume);
            }
            else if (action == setUndo)
            {
                _config.UndoSlots = AnsiConsole.Prompt(
                    new TextPrompt<int>(Markup.Escape(_loc.T("Settings.UndoPrompt")))
                        .DefaultValue(_config.UndoSlots)
                        .Validate(v => v is >= 0 and <= 200
                            ? ValidationResult.Success()
                            : ValidationResult.Error("0-200")));
            }
            else if (action == toggleColors)
            {
                _config.AllowGameColors = !_config.AllowGameColors;
                // Applied immediately: next @set_colour call in a running game will
                // re-check AllowGameColors. From the menu there is no running game,
                // but the config is persisted and takes effect on next launch.
            }
            else if (action == setScaler)
            {
                // All SharpScaler families in one sub-list; persisted, applies to the next rendered picture (terminal and web).
                var offLabel = _loc.T("Settings.Off");
                var names = Skald.Sound.PictureScaler.Families.ToDictionary(f => f.DisplayName, f => f.Id);
                var chosenScaler = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title($"[cyan]{_loc.T("Settings.ChangeScaler")}[/]")
                        .HighlightStyle(new Style(Color.Cyan1))
                        .AddChoices(new[] { offLabel }.Concat(names.Keys)));
                _config.Graphics.Scaler = chosenScaler == offLabel ? Skald.Sound.PictureScaler.Off : names[chosenScaler];
            }
            else if (action == toggleFrame)
            {
                _config.Graphics.FrameOverlay = !_config.Graphics.FrameOverlay;   // persisted; applies at next game start (Journey frame overlay)
            }
            else if (action == toggleCenter)
            {
                _config.Graphics.CenterPictures = !_config.Graphics.CenterPictures;   // persisted; applies to the next picture drawn
            }
            else if (action == setTheme)
            {
                var themes = new[] { "default", "dark", "infocom", "amber", "green", "paper", "solarized" };
                var chosen = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title($"[cyan]{_loc.T("Settings.ChangeTheme")}[/]")
                        .HighlightStyle(new Style(Color.Cyan1))
                        .AddChoices(themes));
                _config.Theme = chosen;
                ApplyTheme(chosen);   // immediate visual effect
            }
            else if (action == setError)
            {
                _config.ErrorLevel = AnsiConsole.Prompt(
                    new SelectionPrompt<ErrorLevel>()
                        .Title($"[cyan]{_loc.T("Settings.ErrorPrompt")}[/]")
                        .AddChoices(ErrorLevel.None, ErrorLevel.Once,
                                    ErrorLevel.All,  ErrorLevel.Fatal));
            }
            else if (action == setLang)
            {
                var sysLabel = _loc.T("Settings.LangSystem");
                var lang = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title($"[cyan]{_loc.T("Settings.LangPrompt")}[/]")
                        .AddChoices("en", "de", sysLabel));
                _config.Language = lang == sysLabel ? null : lang;
                // Rebuild localizer immediately -- menu strings refresh on next render
                _loc = ResxLocalizer.Create(new LocaleDetector().Detect(_config.Language));
            }

            ConfigLoader.Save(_config, _dirs.DataPath);
        }
    }

    /// <summary>
    /// Theme colours as (fgHex, bgHex) pairs.
    /// Applied via raw ANSI escape codes so Spectre.Console cannot override them.
    /// </summary>
    private static readonly Dictionary<string, (string fg, string bg)> ThemeColors = new()
    {
        ["default"]   = ("#D4D4D4", "#1A1A1A"),
        ["dark"]       = ("#AAAAAA", "#000000"),
        ["infocom"]    = ("#FFFFFF", "#000000"),
        ["amber"]      = ("#FFB000", "#1A0A00"),
        ["green"]      = ("#00CC00", "#001400"),
        ["paper"]      = ("#1A1A1A", "#F5F0E8"),
        ["solarized"]  = ("#839496", "#002B36"),
    };

    internal static (string fg, string bg) GetThemeColors(string theme) =>
        ThemeColors.TryGetValue(theme, out var c) ? c : ThemeColors["default"];

    /// <summary>
    /// Applies a named theme immediately using raw ANSI escape codes.
    /// Console.BackgroundColor is ignored by Spectre; direct ANSI SGR codes are not.
    /// </summary>
    private static void ApplyTheme(string theme)
    {
        var (fg, bg) = GetThemeColors(theme);
        ApplyThemeAnsi(fg, bg, explicitBg: false);
    }

    /// <summary>
    /// Writes ANSI SGR codes to set fg/bg and clears the screen.
    /// <paramref name="explicitBg"/> false: Hintergrund nur per OSC 11 + SGR 49 (Menue). Windows Terminal
    /// zeichnet bei Transparenz/Acrylic Zellen mit Standardhintergrund und den Rand um das Raster
    /// durchscheinend, Zellen mit SGR 48 deckend -> sonst uneinheitlicher Hintergrund.
    /// </summary>
    internal static void ApplyThemeAnsi(string fgHex, string bgHex, bool explicitBg = true)
    {
        static (int r, int g, int b) Hex(string h) {
            h = h.TrimStart('#');
            return (Convert.ToInt32(h[..2], 16),
                    Convert.ToInt32(h[2..4], 16),
                    Convert.ToInt32(h[4..6], 16));
        }
        var (fr, fg2, fb) = Hex(fgHex);
        var (br, bg2, bb) = Hex(bgHex);
        SetTerminalDefaultColors(fgHex, bgHex);
        Console.Write($"\x1b[38;2;{fr};{fg2};{fb}m");
        Console.Write(explicitBg ? $"\x1b[48;2;{br};{bg2};{bb}m" : "\x1b[49m");
        Console.Write("\x1b[2J\x1b[H");
    }

    private static bool _exitResetRegistered;
    private static bool _colorsReset = true;

    /// <summary>
    /// Sets the terminal's own default fg/bg (OSC 10/11) so that SGR resets (Spectre.Console emits them)
    /// and cells exposed by clear/scroll use the theme/game colours instead of the terminal defaults.
    /// </summary>
    internal static void SetTerminalDefaultColors(string fgHex, string bgHex)
    {
        if (Console.IsOutputRedirected) return;
        static string Osc(string h) { h = h.TrimStart('#'); return $"rgb:{h[..2]}/{h[2..4]}/{h[4..6]}"; }
        try
        {
            Console.Write($"\x1b]10;{Osc(fgHex)}\x1b\\\x1b]11;{Osc(bgHex)}\x1b\\");
            _colorsReset = false;
            if (!_exitResetRegistered)
            {
                _exitResetRegistered = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => ResetTerminalColors();
            }
        }
        catch { }
    }

    /// <summary>Restores the terminal's default colours (OSC 110/111, SGR 0), scroll region and cursor; clears the screen. Runs on exit.</summary>
    internal static void ResetTerminalColors()
    {
        if (_colorsReset || Console.IsOutputRedirected) return;
        _colorsReset = true;
        try { Console.Write("\x1b[0m\x1b[r\x1b]110\x1b\\\x1b]111\x1b\\\x1b[2J\x1b[H\x1b[?25h"); } catch { }
    }

    /// <summary>
    /// "Game ended" prompt: scroll one line and write it on its own bottom row, so it never lands on top of
    /// a sixel picture or game text.
    /// </summary>
    private void ShowGameEnded()
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Write("\x1b[r\x1b[0m\x1b[999;1H\n\x1b[2K\x1b[?25h");
            AnsiConsole.Markup($"[grey]{_loc.T("Game.Ended")}[/]");
        }
        else
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.Ended")}[/]");
        }
        MenuKey();
    }

    // -- Logo ---------------------------------------------------------------

    private static string? _bannerSixel;

    /// <summary>Banner picture as Sixel when the terminal supports it (and is wide enough), else the ASCII logo.</summary>
    private void WriteLogo() => WriteLogo(_config);

    /// <inheritdoc cref="WriteLogo()"/>
    internal static void WriteLogo(InterpreterConfig config)
    {
        var sixel = config.Graphics.Mode switch
        {
            GraphicsMode.Sixel     => true,
            GraphicsMode.HalfBlock => false,
            _                      => SixelCapability.Detect(),
        };
        // 768 px banner needs ~80-85 columns at usual cell widths
        if (sixel && !Console.IsOutputRedirected && Console.WindowWidth >= 90)
        {
            _bannerSixel ??= PngDecoder.Decode(Skald.Web.WebAssets.Banner) is { } img
                ? SixelEncoder.Encode(img, config.Graphics.SixelColorLevels, exactPalette: false)
                : null;
            if (_bannerSixel is not null)
            {
                Console.Out.Write(_bannerSixel);
                Console.Out.WriteLine();
                return;
            }
        }
        AnsiConsole.Write(new FigletText("Skald").Color(Color.SteelBlue1));
    }

    // -- About --------------------------------------------------------------

    private void ShowAbout()
    {
        AnsiConsole.Clear();
        WriteLogo();
        AnsiConsole.MarkupLine($"[bold]  {_loc.T("App.Version", Version)}[/]");
        AnsiConsole.MarkupLine($"[grey]  {_loc.T("App.Standard")}[/]");
        AnsiConsole.WriteLine();
        AnsiConsole.WriteLine(_loc.T("About.NameExplain"));
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.PressAnyKey")}[/]");
        MenuKey();
    }

    // -- Load and play ------------------------------------------------------

    private async Task LoadAndPlayAsync(string? presetStoryFile = null)
    {
        if (_config.AutoExtractImages && presetStoryFile is null)   // new disk images and archives first, so their games are in the list
        {
            var reports = RunExtractor(onlyNew: true);
            if (reports.Count > 0) PrintExtractReport(reports);
        }
        var storyFiles = GameLibrary.FindStoryFiles(_dirs.GamePath);   // also in subfolders (e.g. GAME\Infocom, GAME\MagneticScrolls)

        if (storyFiles.Count == 0)
        {
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(_loc.T("Game.NoStoriesFound", _dirs.GamePath))}[/]");
            AnsiConsole.MarkupLine($"[grey]({Markup.Escape(_loc.T("Game.PlaceStories", _dirs.GamePath))})[/]");
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(_loc.T("Game.OpenFolderPrompt"))}[/]");
            var key = MenuKey();
            if (char.ToUpperInvariant(key.KeyChar) is 'O' or '0') OpenFolder(_dirs.GamePath);   // 0 too: O and 0 look alike
            return;
        }

        string storyPath;
        if (presetStoryFile is not null)
        {
            // --story CLI arg: accept either a bare filename (resolved against
            // GamePath, e.g. "ZorkZero.z6") or a full/relative path as given.
            storyPath = Path.IsPathRooted(presetStoryFile) || File.Exists(presetStoryFile)
                ? presetStoryFile
                : Path.Combine(_dirs.GamePath, presetStoryFile);
            if (!File.Exists(storyPath))
            {
                AnsiConsole.MarkupLine($"[red]{Markup.Escape(_loc.T("Error.FileNotFound", storyPath))}[/]");
                return;
            }
        }
        else
        {
            // besides the games: open the GAME folder (to put more games there; the list is read again) and back to the menu
            string openFolder = _loc.T("Game.OpenGameFolder"), extract = _loc.T("Game.ExtractImages"), back = _loc.T("Settings.Back");   // no story extension: never a file name
            while (true)
            {
                var name = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title(_loc.T("Dialog.SelectStoryFile"))
                        .UseConverter(Markup.Escape)   // file names like "Zork [r88].z5" are not markup
                        .AddChoices(storyFiles.Select(f => Path.GetRelativePath(_dirs.GamePath, f)).Prepend(extract).Prepend(openFolder).Append(back)));
                if (name == back) return;
                if (name == openFolder || name == extract)
                {
                    if (name == openFolder) OpenFolder(_dirs.GamePath);
                    else ExtractImages();
                    storyFiles = GameLibrary.FindStoryFiles(_dirs.GamePath);
                    continue;
                }
                storyPath = Path.Combine(_dirs.GamePath, name);
                break;
            }
        }

        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(_loc.T("Game.Loading", Path.GetFileName(storyPath)))}[/]");

        byte[] storyData;
        try   { storyData = BlorbResourceMap.ReadStoryFile(storyPath); }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(_loc.T("Error.FileNotFound", ex.Message))}[/]");
            return;
        }

        if (storyData.Length < 64)
        {
            AnsiConsole.MarkupLine($"[red]{_loc.T("Error.CorruptStoryFile")}[/]");
            return;
        }

        ShowTitlePicture(storyPath, storyData);
        var io      = new TerminalIO(_config);
        if (Skald.Hugo.HugoMachine.IsHugoFile(storyPath, storyData))
        {
            io.PageOutput = true;
            await PlayHugoAsync(storyPath, storyData, io);
            return;
        }
        if (GameLibrary.IsScottFile(storyPath))
        {
            io.PageOutput = true;
            await PlayScottAsync(storyPath, storyData, io);
            return;
        }
        if (Skald.Level9.Level9Machine.IsLevel9File(storyPath))
        {
            io.PageOutput = true;
            await PlayLevel9Async(storyPath, storyData, io);
            return;
        }
        if (MagneticMachine.IsMagneticStory(storyData))
        {
            io.PageOutput = true;
            await PlayMagneticAsync(storyPath, storyData, io);
            return;
        }
        if (BlorbResourceMap.IsGlulx(storyData))
        {
            io.PageOutput = true;
            await PlayGlulxAsync(storyPath, storyData, io);
            return;
        }
        if (Skald.Tads.TadsMachine.IsT3Story(storyData))
        {
            io.WebUiNotice = _loc.T("Game.WebUiOpened");
            await PlayTadsAsync(storyPath, storyData, io);
            return;
        }
        var version = storyData[0];
        io.StoryVersion = version;
        io.PageOutput = version is 3 or 4 or 5 or 8;
        MachinePluginBase machine;

        switch (version)
        {
            case 1:
            case 2:
                AnsiConsole.MarkupLine(
                    $"[red]{_loc.T("Error.InvalidVersion", version)}[/] " +
                    $"[grey]{_loc.T("Game.V1V2Unsupported")}[/]");
                AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.PressAnyKey")}[/]");
                MenuKey();
                return;

            case 6:
            {
                // No Sixel support (auto mode, e.g. classic conhost): start like a game without graphics (text mode, no placeholder panels).
                // Explicit graphics.mode "sixel"/"halfBlock" (config.json or --graphics) still forces picture output.
                if (_config.Graphics.Mode == GraphicsMode.Auto && !SixelCapability.Detect())
                {
                    AnsiConsole.MarkupLine("[grey]Sixel graphics not available in this terminal - starting in text mode (use Windows Terminal or --graphics sixel/halfBlock for pictures).[/]");
                    var tgm = new GraphicMachine();
                    tgm.SetIO(io);
                    tgm.TraceLog = IoTrace.Log;
                    var tId   = Path.GetFileNameWithoutExtension(storyPath);
                    var tBoot = tgm.Boot(storyData);
                    if (!tBoot.IsOk) { AnsiConsole.MarkupLine($"[red]{tBoot.Error}[/]"); return; }
                    var tSvc = new QuetzalService(_dirs.SavePath);
                    tgm.SetQuetzal(tSvc, tId);
                    WireV6SlotPrompts(tgm, io, tSvc, tId);
                    AnsiConsole.Clear();
                    try   { await RunGameLoopAsync(tgm, io); }
                    catch (Exception ex) { AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]"); }
                    finally { io.FlushTranscript(); }
                    ShowGameEnded();
                    return;
                }
                var gfxIo       = new TerminalGraphicIO(_config);
                var gm          = new GraphicMachine();
                gm.SetIO(gfxIo);
                gm.TraceLog     = IoTrace.Log;
                var v6GameId    = Path.GetFileNameWithoutExtension(storyPath);
                gfxIo.PictureGamma = !v6GameId.StartsWith("Arthur", StringComparison.OrdinalIgnoreCase);   // Bug #130
                gfxIo.BlackWhiteTheme = v6GameId.StartsWith("Arthur", StringComparison.OrdinalIgnoreCase) || v6GameId.StartsWith("Shogun", StringComparison.OrdinalIgnoreCase);   // WinFrotz: schwarz/weiss
                gfxIo.IsShogun = v6GameId.StartsWith("Shogun", StringComparison.OrdinalIgnoreCase);
                var v6BlorbPath = GameLibrary.BlorbPath(storyPath);   // next to the story file (also in subfolders)
                if (File.Exists(v6BlorbPath))   // pictures come from the Blorb: load it regardless of Sound.Enabled (only the sound player depends on it)
                {
                    var v6Blorb = BlorbResourceMap.Load(v6BlorbPath);
                    if (v6Blorb.IsOk)
                    {
                        gm.SetBlorbResources(v6Blorb.Value!);
                        if (_config.Sound.Enabled) gm.SetSoundPlayer(SoundPlayerFactory.Create(v6Blorb.Value!, _config.Sound.Volume));
                    }
                }
                var gBoot = gm.Boot(storyData);
                if (!gBoot.IsOk) { AnsiConsole.MarkupLine($"[red]{gBoot.Error}[/]"); return; }
                var gSvc = new QuetzalService(_dirs.SavePath);
                gm.SetQuetzal(gSvc, v6GameId);
                WireV6SlotPrompts(gm, gfxIo, gSvc, v6GameId);
                AnsiConsole.Clear();
                try   { await RunGameLoopAsync(gm, gfxIo); }
                catch (Exception ex) { AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]"); }
                finally { gfxIo.FlushTranscript(); }
                ShowGameEnded();
                return;
            }

            case 3: machine = new ClassicMachine(3); break;
            case 4: machine = new ClassicMachine(4); break;
            case 5: machine = new ClassicMachine(5); break;
            case 8: machine = new LargeMachine();    break;

            default:
                AnsiConsole.MarkupLine($"[red]{_loc.T("Error.InvalidVersion", version)}[/]");
                AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.PressAnyKey")}[/]");
                MenuKey();
                return;
        }

        var cm       = (ClassicMachine)machine;
        var gameId   = Path.GetFileNameWithoutExtension(storyPath);
        var blorbPath = GameLibrary.BlorbPath(storyPath);

        cm.SetIO(io);

        if (_config.Sound.Enabled && File.Exists(blorbPath))
        {
            var blorb = BlorbResourceMap.Load(blorbPath);
            if (blorb.IsOk)
            {
                var player  = SoundPlayerFactory.Create(blorb.Value!, _config.Sound.Volume);
                var release = storyData.Length > 3
                    ? (ushort)((storyData[2] << 8) | storyData[3])
                    : (ushort)0;
                if (release is 219 or 221) player.IsTlhMode = true;
                cm.SetSoundPlayer(player);
            }
            else AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.SoundNotFound", gameId)}[/]");
        }
        else if (!_config.Sound.Enabled)
            AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.SoundDisabled")}[/]");

        cm.SetQuetzal(new QuetzalService(_dirs.SavePath), gameId);
        cm.SetUndoSlots(_config.UndoSlots);
        cm.SetErrorLevel(_config.ErrorLevel);

        // -- Save / restore pickers (shared with Magnetic Scrolls) ------------
        cm.OnSavePrompt = existingSlots => PickSaveSlot(existingSlots.Select(s => (s.SlotName, s.Saved)));
        cm.OnRestorePrompt = slots =>
        {
            var list = slots.OrderByDescending(s => s.Saved).ToList();
            var idx  = PickRestoreSlot(list.Select(s => (s.SlotName, s.Saved)).ToList());
            return idx >= 0 ? list[idx].FilePath : null;
        };

        var bootResult = cm.Boot(storyData);
        if (!bootResult.IsOk)
        {
            AnsiConsole.MarkupLine($"[red]{bootResult.Error}[/]");
            return;
        }

        AnsiConsole.Clear();

        io.PlaceCursorBelowStatus();

        try   { await RunGameLoopAsync(cm, io); }
        catch (Exception ex) { AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]"); }
        finally { io.FlushTranscript(); }

        ShowGameEnded();
    }

    /// <summary>Title picture &lt;story&gt;.png next to the story file: shown as Sixel before the game starts (key to continue).</summary>
    private void ShowTitlePicture(string storyPath, byte[] storyData)
    {
        var png = Path.ChangeExtension(storyPath, ".png");
        var blorbCover = File.Exists(png) ? null : BlorbResourceMap.ReadCover(storyPath);
        if ((!File.Exists(png) && blorbCover is null) || Console.IsOutputRedirected) return;
        if (!(_config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect()))) return;
        PngDecoder.PngImage? img;
        try { img = blorbCover is null ? PngDecoder.Decode(File.ReadAllBytes(png)) : ImageDecoder.Decode(blorbCover); } catch { return; }
        if (img is null) return;
        // shortcut: cell size assumed 10x20 px (Windows Terminal); the whole picture fits above the title, details and key prompt
        img = Skald.Sound.ImageDecoder.Fit(img, Math.Max(10, Console.WindowWidth - 1) * 10, Math.Max(4, Console.WindowHeight - 6) * 20);
        AnsiConsole.Clear();
        if (PictureIndent(img.Width) is > 0 and var indent) Console.Out.Write($"\u001b[{indent}C");
        Console.Out.Write(SixelEncoder.Encode(img));
        Console.Out.WriteLine();
        if (GameInfo(storyPath, storyData) is { } info)   // title and edition read from the story file
        {
            AnsiConsole.MarkupLine($"[bold]{Markup.Escape(info.Title)}[/]");
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(info.Details)}[/]");
        }
        if (Environment.GetEnvironmentVariable("SKALD_AUTOMATION_PORT") is not null) return;   // automation scripts cannot press a key here
        // title music <story>.mp3 (Magnetic Scrolls Memorial), like Magnetic.exe's title dialog: plays while the title is shown
        var mp3 = Path.ChangeExtension(storyPath, ".mp3");
        using var music = _config.Sound.Enabled && File.Exists(mp3) ? new LayeredSoundPlayer(_config.Sound.Volume) : null;
        music?.Play("title", File.ReadAllBytes(mp3), 1, 1.0);
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.PressAnyKey")}[/]");
        MenuKey();
    }

    /// <summary>Columns to move right so a picture of <paramref name="widthPx"/> pixels is centred (graphics.centerPictures); 0 = left-aligned.</summary>
    // shortcut: cell width assumed 10 px (Windows Terminal), like the other Sixel layout here
    private int PictureIndent(int widthPx) =>
        _config.Graphics.CenterPictures ? Math.Max(0, (Math.Max(10, Console.WindowWidth) * 10 - widthPx) / 20) : 0;

    /// <summary>Title and details shown with the title picture: Magnetic from its header table, Z-Machine as file name + release/serial/version.</summary>
    public static MagneticGameInfo? GameInfo(string storyPath, byte[] data)
    {
        if (storyPath.EndsWith(".mag", StringComparison.OrdinalIgnoreCase)) return MagneticGameInfo.Identify(data);
        if (GameLibrary.IsScottFile(storyPath)) return new(Path.GetFileNameWithoutExtension(storyPath), "Scott Adams");
        if (Skald.Level9.Level9Machine.IsLevel9File(storyPath)) return new(Skald.Level9.Level9Machine.GameName(storyPath), "Level 9");
        if (Skald.Hugo.HugoMachine.IsHugoFile(storyPath, data))
            return new(Path.GetFileNameWithoutExtension(storyPath), $"Hugo {data[0] / 10}.{data[0] % 10} · Serial {System.Text.Encoding.ASCII.GetString(data, 3, 8)}");
        if (BlorbResourceMap.IsGlulx(data))   // Glulx: the iFiction record of the Blorb file
        {
            var meta = BlorbResourceMap.ReadMeta(storyPath);
            var details = string.Join(" · ", new[] { meta?.Author, meta?.Headline ?? meta?.Description, "Glulx" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return new(meta?.Title ?? Path.GetFileNameWithoutExtension(storyPath), details);
        }
        if (data.Length < 0x18 || data[0] is < 1 or > 8) return null;
        var serial  = System.Text.Encoding.ASCII.GetString(data, 0x12, 6);
        var release = data[2] << 8 | data[3];
        var known   = InfocomTitles.Find(release, serial);   // fallback: file name
        return new(known ?? Path.GetFileNameWithoutExtension(storyPath), $"Release {release} · Serial {serial} · Z-Machine V{data[0]}" + (known is null ? "" : " · Infocom"));
    }

    /// <summary>Save slot picker: existing slots, "new slot" (asks for a name) or cancel; returns the slot name or null.</summary>
    internal string? PickSaveSlot(IEnumerable<(string Name, DateTime Saved)> existing)
    {
        var slots  = existing.OrderByDescending(s => s.Saved).ToList();
        var lines  = slots.Select(s => $"  {s.Name,-20}  {s.Saved:yyyy-MM-dd HH:mm}").ToList();
        var newOpt    = $"  +  {_loc.T("Dialog.NewSlot")}";
        var cancelOpt = $"  x  {_loc.T("Dialog.Cancel")}";
        lines.Add(newOpt);
        lines.Add(cancelOpt);
        AnsiConsole.WriteLine();

        var choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title($"[cyan]{_loc.T("Dialog.SaveChooseSlot")}[/]")
                .PageSize(12)
                .HighlightStyle(new Style(Color.Cyan1))
                .UseConverter(Markup.Escape)   // slot names come from file names
                .AddChoices(lines));

        if (choice == cancelOpt) return null;
        if (choice == newOpt)
        {
            var name = AnsiConsole.Ask<string>($"[cyan]{_loc.T("Dialog.SlotName")}[/]", $"save_{DateTime.Now:yyyyMMdd_HHmm}");
            return string.IsNullOrWhiteSpace(name) ? null : SanitiseSlotName(name.Trim());
        }
        var idx = lines.IndexOf(choice);
        if (idx < 0 || idx >= slots.Count) return null;
        return AnsiConsole.Confirm($"[yellow]{_loc.T("Dialog.Overwrite", Markup.Escape(slots[idx].Name))}[/]", defaultValue: true)
            ? slots[idx].Name : null;
    }

    /// <summary>Restore slot picker over <paramref name="list"/> (newest first); returns the chosen index or -1.</summary>
    internal int PickRestoreSlot(IReadOnlyList<(string Name, DateTime Saved)> list)
    {
        AnsiConsole.WriteLine();
        if (list.Count == 0)
        {
            AnsiConsole.MarkupLine($"[yellow]{_loc.T("Dialog.NoSaveFiles")}[/]");
            AnsiConsole.MarkupLine($"[grey]{_loc.T("Game.PressAnyKey")}[/]");
            MenuKey();
            return -1;
        }
        var lines     = list.Select(s => $"  {s.Name,-20}  {s.Saved:yyyy-MM-dd HH:mm}").ToList();
        var cancelOpt = $"  x  {_loc.T("Dialog.Cancel")}";
        lines.Add(cancelOpt);
        var choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title($"[cyan]{_loc.T("Dialog.RestoreChooseSlot")}[/]")
                .PageSize(12)
                .HighlightStyle(new Style(Color.Cyan1))
                .UseConverter(Markup.Escape)   // slot names come from file names
                .AddChoices(lines));
        var idx = lines.IndexOf(choice);
        return choice == cancelOpt || idx >= list.Count ? -1 : idx;
    }

    /// <summary>Magnetic Scrolls (.mag): text through TerminalIO, pictures inline as Sixel when the terminal supports it.</summary>
    private async Task PlayMagneticAsync(string storyPath, byte[] storyData, TerminalIO io)
    {
        io.StoryVersion = 3;   // V3-style screen: status line on top, text below
        var mm = new MagneticMachine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.msav"));
        mm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        mm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var boot = mm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{boot.Error}[/]"); return; }
        var sixel = _config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect());
        if (sixel && !Console.IsOutputRedirected)
        {
            static string Sixel(MagneticPicture p) => SixelEncoder.Encode(new PngDecoder.PngImage(p.Width * 2, p.Height * 2, p.ToRgba(2)));
            (int Top, int RowAfter, int Breaks, int Col) at = default;
            IReadOnlyList<MagneticPicture>? steps = null;
            int next = 0;
            long due = 0;
            mm.OnPicture = pic =>
            {
                steps = null;
                io.PrintLine();   // flushes buffered text, picture starts on its own line
                var rows = pic.Height * 2 / 16 + 2;   // shortcut: cells at least 16 px high; room is made first, so the picture itself never scrolls and its row is known
                io.MakeRoom(rows);
                var top = Console.CursorTop;
                var col = PictureIndent(pic.Width * 2);
                if (col > 0) Console.Out.Write($"\u001b[{col}C");
                Console.Out.Write(Sixel(pic));
                Console.Out.WriteLine();
                at = (top, Console.CursorTop, io.LineBreaks, col);
            };
            // the animation runs while the game waits for input, redrawn in place; a key ends it on its last step
            mm.OnAnimation = s => { steps = s; next = 0; due = Environment.TickCount64; };
            io.KeyWait = key =>
            {
                if (steps is not { } s || (!key && Environment.TickCount64 < due)) return;
                try
                {
                    var top = at.Top - (at.RowAfter + io.LineBreaks - at.Breaks - Console.CursorTop);   // minus the rows the text scrolled since
                    if (top < Console.WindowTop) { steps = null; return; }   // scrolled (partly) off the screen
                    var p = key ? s[^1] : s[next++];
                    due += 100;
                    if (key || next >= s.Count) steps = null;
                    var (col, row) = (Console.CursorLeft, Console.CursorTop);
                    Console.SetCursorPosition(at.Col, top);
                    Console.Out.Write(Sixel(p));
                    Console.SetCursorPosition(col, row);
                }
                catch { steps = null; }
            };
        }
        using var sound = _config.Sound.Enabled ? new LayeredSoundPlayer(_config.Sound.Volume) : null;
        if (sound is not null)   // the MIDI file carries the tempo of the music table itself; rendered to WAV in the background
            mm.OnMusic = (midi, _) => { if (midi is null) sound.Stop("music", 0); else sound.Play("music", midi, 1, 1.0); };
        AnsiConsole.Clear();
        io.PlaceCursorBelowStatus();
        try   { await RunGameLoopAsync(mm, io); }
        catch (Exception ex) { AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]"); }
        finally { io.FlushTranscript(); }
        ShowGameEnded();
    }

    /// <summary>Level 9 (.l9 game data, .sna snapshots): text and line-drawn pictures (Sixel); SAVE/RESTORE through the slot dialogs.</summary>
    private async Task PlayLevel9Async(string storyPath, byte[] storyData, TerminalIO io)
    {
        var lm = new Skald.Level9.Level9Machine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.l9sav"));
        lm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        lm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var sixel = _config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect());
        if (sixel && !Console.IsOutputRedirected)
            lm.OnPicture = png =>
            {
                if (ImageDecoder.Decode(png) is not { } img) return;   // comes at the start of a line, before the prompt
                var cols = Math.Max(10, io.ScreenWidth - 2);   // shortcut: cell size assumed 10x20 px, as for TADS pictures
                img = ImageDecoder.Fit(img, cols * 10, Math.Max(4, io.ScreenHeight / 2) * 20);
                io.MakeRoom(img.Height / 20 + 1);   // room first: the picture itself never scrolls
                var indent = _config.Graphics.CenterPictures ? (cols * 10 - img.Width) / 20 : 0;
                if (indent > 0) Console.Out.Write($"\u001b[{indent}C");
                Console.Out.Write(SixelEncoder.Encode(img));
                Console.Out.WriteLine();
            };
        var boot = lm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{Markup.Escape(boot.Error)}[/]"); return; }
        AnsiConsole.Clear();
        try   { await RunGameLoopAsync(lm, io); }
        catch (Exception ex) { AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]"); }
        finally { io.FlushTranscript(); }
        ShowGameEnded();
    }

    /// <summary>TADS 3 (.t3): text through TerminalIO with a status line; the game's own files go to SAVE.</summary>
    /// <summary>A picture in the text flow as Sixel: at most the text width and half the screen height, then a line break.</summary>
    private void WriteInlinePicture(TerminalIO io, byte[] data, bool center)
    {
        if (ImageDecoder.Decode(data) is not { } img) return;
        // shortcut: cell size assumed 10x20 px; at most the text width (from the cursor, which sits at the left margin) and half the screen height
        var cols = Math.Max(10, io.ScreenWidth - Console.CursorLeft - 2);
        img = ImageDecoder.Fit(img, cols * 10, Math.Max(4, io.ScreenHeight / 2) * 20);
        var indent = center || _config.Graphics.CenterPictures ? (cols * 10 - img.Width) / 20 : 0;
        if (indent > 0) Console.Out.Write($"\u001b[{indent}C");
        Console.Out.Write(SixelEncoder.Encode(img));
        Console.Out.WriteLine();
    }

    /// <summary>A video clip in the text flow as Sixel frames drawn over each other; a key ends it.</summary>
    private static bool PlayVideo(TerminalIO io, byte[] data)
    {
        if (CinepakAvi.Open(data) is not { } clip) return false;
        var cols = Math.Max(10, io.ScreenWidth - 2);   // shortcut: cell size assumed 10x20 px, as for pictures
        var watch = new System.Diagnostics.Stopwatch();
        int top = -1, frame = 0;
        foreach (var picture in clip.Frames(10))
        {
            var img = ImageDecoder.Fit(picture, cols * 10, Math.Max(4, io.ScreenHeight / 2) * 20);
            if (top < 0)
            {
                io.PrintLine();
                io.MakeRoom(img.Height / 20 + 1);
                top = Console.CursorTop;
                watch.Start();
            }
            Console.SetCursorPosition(0, top);
            Console.Out.Write(SixelEncoder.Encode(img));
            if (!Console.IsInputRedirected && Console.KeyAvailable) { Console.ReadKey(true); break; }
            var wait = ++frame * 100 - (int)watch.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }
        Console.Out.WriteLine();
        return true;
    }

    /// <summary>Hugo (.hex): windows and status line through TerminalIO, pictures as Sixel, saves as .hugosav.</summary>
    private async Task PlayHugoAsync(string storyPath, byte[] storyData, TerminalIO io)
    {
        io.StoryVersion = 5;   // the game draws its own status line in a window
        var hm = new Skald.Hugo.HugoMachine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.hugosav"));
        hm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        hm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var sixel = _config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect());
        if (sixel && !Console.IsOutputRedirected)
        {
            hm.OnPicture = data => WriteInlinePicture(io, data, true);
            hm.OnVideo = data => PlayVideo(io, data);
            hm.OnWindowPicture = (data, left, top, right, bottom) =>
            {
                if (ImageDecoder.Decode(data) is not { } img) return;
                // cells assumed 10 px wide and (to stay inside the window) 18 px high
                int width = (right - left + 1) * 10;
                img = ImageDecoder.Fit(img, width, (bottom - top + 1) * 18);
                io.SetCursor(top, left + (width - img.Width) / 20);
                Console.Out.Write(SixelEncoder.Encode(img));
            };
        }
        using var sound = _config.Sound.Enabled ? new LayeredSoundPlayer(_config.Sound.Volume) : null;
        if (sound is not null)
            hm.OnSound = (data, repeat, volume, music) =>
            {
                var layer = music ? "music" : "sound";
                if (data is null) sound.Stop(layer, 0);
                else sound.Play(layer, data, repeat ? 0 : 1, volume / 100.0);
            };
        var boot = hm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{Markup.Escape(boot.Error)}[/]"); return; }
        AnsiConsole.Clear();
        io.PlaceCursorBelowStatus();
        try   { await RunGameLoopAsync(hm, io); }
        finally { io.FlushTranscript(); }
        ShowGameEnded();
    }

    /// <summary>Scott Adams (ScottFree .dat): room view in the upper window, saves as .scsav.</summary>
    private async Task PlayScottAsync(string storyPath, byte[] storyData, TerminalIO io)
    {
        io.StoryVersion = 5;   // the room view is an upper window
        var sm = new Skald.Scott.ScottMachine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.scsav"));
        sm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        sm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var boot = sm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{Markup.Escape(boot.Error)}[/]"); return; }
        AnsiConsole.Clear();
        io.PlaceCursorBelowStatus();
        try   { await RunGameLoopAsync(sm, io); }
        finally { io.FlushTranscript(); }
        ShowGameEnded();
    }

    private async Task PlayGlulxAsync(string storyPath, byte[] storyData, TerminalIO io)
    {
        io.StoryVersion = 3;
        var gm = new Skald.Glulx.GlulxMachine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.glksav"));
        gm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        gm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var sixel = _config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect());
        if (sixel && !Console.IsOutputRedirected) gm.OnPicture = data => WriteInlinePicture(io, data, false);
        if (sixel && !Console.IsOutputRedirected)
        {
            io.CellPictures = true;
            // margin pictures float beside the text (the text wraps next to them); the other alignments stay blocks in the text
            gm.OnPictureAligned = (data, align) => { if (align is not (4 or 5) || !io.PrintFlowPicture(data, align == 5)) WriteInlinePicture(io, data, align == 3); };
            gm.OnFlowBreak = io.FlowBreak;
        }
        using var sound = _config.Sound.Enabled ? new LayeredSoundPlayer(_config.Sound.Volume) : null;
        if (sound is not null)
        {
            gm.SoundLength = LayeredSoundPlayer.Length;
            gm.OnSound = c =>
            {
                if (c.Data is null) sound.Stop($"glk{c.Channel}", 0);
                else sound.Play($"glk{c.Channel}", c.Data, c.Repeats, c.Volume);
            };
        }
        var boot = gm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{Markup.Escape(boot.Error)}[/]"); return; }
        AnsiConsole.Clear();
        io.PlaceCursorBelowStatus();
        try   { await RunGameLoopAsync(gm, io); }
        finally { io.SetMouseInput(false); io.FlushTranscript(); }
        ShowGameEnded();
    }

    private async Task PlayTadsAsync(string storyPath, byte[] storyData, TerminalIO io)
    {
        io.StoryVersion = 3;
        var tm = new Skald.Tads.TadsMachine(io, storyPath, _dirs.SavePath);
        var gameName = Path.GetFileNameWithoutExtension(storyPath);
        DateTime Saved(string slot) => File.GetLastWriteTime(Path.Combine(_dirs.SavePath, $"{gameName}_{slot}.t3sav"));
        tm.OnSavePrompt    = slots => PickSaveSlot(slots.Select(s => (s, Saved(s))));
        tm.OnRestorePrompt = slots => { var l = slots.Select(s => (s, Saved(s))).ToList(); var i = PickRestoreSlot(l); return i >= 0 ? l[i].Item1 : null; };
        var boot = tm.Boot(storyData);
        if (!boot.IsOk) { AnsiConsole.MarkupLine($"[red]{Markup.Escape(boot.Error)}[/]"); return; }
        var sixel = _config.Graphics.Mode == GraphicsMode.Sixel || (_config.Graphics.Mode == GraphicsMode.Auto && SixelCapability.Detect());
        io.CellPictures = sixel && !Console.IsOutputRedirected;
        if (io.CellPictures)
            tm.OnPicture = (data, _, center) => WriteInlinePicture(io, data, center);
        using var sound = _config.Sound.Enabled ? new LayeredSoundPlayer(_config.Sound.Volume) : null;
        if (sound is not null)
            tm.OnSound = s =>
            {
                if (s.Data is null) sound.Stop(s.Layer, s.FadeOut);
                else sound.Play(s.Layer ?? "foreground", s.Data, s.Repeats, s.Volume / 100.0, s.FadeIn, s.FadeOut);
            };
        tm.SoundLength = LayeredSoundPlayer.Length;
        AnsiConsole.Clear();
        io.PlaceCursorBelowStatus();
        try   { await RunGameLoopAsync(tm, io); }
        finally { io.FlushTranscript(); }
        ShowGameEnded();
    }

    private static async Task RunGameLoopAsync(MachinePluginBase machine, TerminalIO io)
    {
        await Task.Run(() =>
        {
            while (true)
            {
                Result<bool> step;
                try   { step = machine.Step(); }
                catch (Exception ex)
                {
                    io.FlushTranscript();
                    AnsiConsole.WriteLine();
                    AnsiConsole.MarkupLine($"[red]Fatal: {Markup.Escape(ex.Message)}[/]");
                    break;
                }

                if (!step.IsOk)
                {
                    io.FlushTranscript();
                    AnsiConsole.WriteLine();
                    AnsiConsole.MarkupLine($"[red]Error: {Markup.Escape(step.Error)}[/]");
                    break;
                }

                if (!step.Value) break;   // @quit
            }
        });
    }

    /// <summary>Starts the file manager; tests replace it so no window opens.</summary>
    internal static Action<System.Diagnostics.ProcessStartInfo> StartProcess = psi => System.Diagnostics.Process.Start(psi)?.Dispose();

    /// <summary>Unpacks the disk images and archives in GAME (<see cref="ImageExtractor"/>) and shows a report per image.</summary>
    void ExtractImages() => PrintExtractReport(RunExtractor(onlyNew: false));

    /// <summary>Runs the extractor with a spinner and a hint, so a long run (big images) does not look like a hang.</summary>
    List<ImageExtractor.Report> RunExtractor(bool onlyNew) =>
        AnsiConsole.Status().Spinner(Spinner.Known.Dots).SpinnerStyle(new Style(Color.Grey))
            .Start(Markup.Escape(_loc.T("Extract.Searching", _dirs.GamePath)), _ => ImageExtractor.Run(_dirs.GamePath, onlyNew));

    void PrintExtractReport(List<ImageExtractor.Report> reports)
    {
        foreach (var (kind, text) in ImageExtractor.ReportLines(reports, _loc, _dirs.GamePath))
            AnsiConsole.MarkupLine($"[{kind switch { 'h' => "bold", 'e' => "red", 'w' => "yellow", 'g' => "green", 'k' => "grey", _ => "default" }}]{Markup.Escape(text)}[/]");
        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(_loc.T("Game.PressAnyKey"))}[/]");
        MenuKey();
    }

    /// <summary>Opens a folder in the system file manager; failures are ignored (headless, no xdg-open).</summary>
    internal static void OpenFolder(string path)
    {
        try
        {
            path = Path.GetFullPath(path).TrimEnd('\\', '/');   // trailing \ would escape the closing quote
            Directory.CreateDirectory(path);
            // Windows: explorer "<path>" quoted explicitly (paths with spaces, e.g. C:\Program Files\Skald\GAME)
            var psi = OperatingSystem.IsWindows()
                ? new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false }
                : new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { ArgumentList = { path } };
            StartProcess(psi);
        }
        catch { /* no file manager available */ }
    }


    private static string SanitiseSlotName(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());

    /// <summary>V6 im Terminal: Slot-Abfrage als Textzeile im Spiel (wie dfrotz), kein Auswahlmenue ueber der Grafik.
    /// save: "Name [autosave]", restore: Slots auflisten, Standard = neuester. Mit SKALD_AUTOMATION_PORT ohne Abfrage
    /// (Automationsskripte senden nur "save"/"restore").</summary>
    private void WireV6SlotPrompts(GraphicMachine g, TerminalIO io, QuetzalService svc, string gameId)
    {
        if (Environment.GetEnvironmentVariable("SKALD_AUTOMATION_PORT") is not null) return;
        string? Ask(string def)
        {
            io.PrintLine();
            io.Print($"{_loc.T("Dialog.SlotName")} [{def}] ");
            // Hoch/Runter blaettert durch die Spielstandnamen statt durch die letzten Befehle
            io.HistoryOverride = svc.ListSlots(gameId).OrderByDescending(s => s.Saved).Select(s => s.SlotName).ToList();
            Result<string> r;
            try { r = io.ReadLineAsync(40).GetAwaiter().GetResult(); }
            finally { io.HistoryOverride = null; }
            if (!r.IsOk) return null;
            var s = r.Value!.Trim();
            return SanitiseSlotName(s.Length == 0 ? def : s);
        }
        g.OnSavePrompt = () => Ask("autosave");
        g.OnRestorePrompt = slots =>
        {
            var list = slots.OrderByDescending(s => s.Saved).ToList();
            io.PrintLine();
            if (list.Count == 0) { io.Print(_loc.T("Dialog.NoSaveFiles")); io.PrintLine(); return null; }
            io.Print(_loc.T("Dialog.RestoreChooseSlot"));
            foreach (var s in list) { io.PrintLine(); io.Print($"  {s.SlotName}  ({s.Saved:yyyy-MM-dd HH:mm})"); }
            var name = Ask(list[0].SlotName);
            return list.FirstOrDefault(s => s.SlotName.Equals(name, StringComparison.OrdinalIgnoreCase))?.FilePath;
        };
    }
}

// -- TerminalIO ---------------------------------------------------------------

/// <summary>
/// Full IZMachineIO implementation backed by Spectre.Console and System.Console.
/// Supports: status line, split window (basic), text styles, ANSI colour,
/// transcript (stream 2), command recording/playback (stream 4).
/// </summary>
public class TerminalIO : IZMachineIO
{
    protected readonly InterpreterConfig _config;

    private int  _upperLines   = 0;

    /// <summary>Story-Version (V3+ = Fenstersemantik wie Frotz; 0 = Legacy-Verhalten inkl. Leerzeile unter der Statuszeile).</summary>
    public int StoryVersion { get; set; } = 0;
    private bool ZWindows => StoryVersion >= 3;
    /// <summary>Erste Zeile (0-basiert) des unteren Fensters.</summary>
    private int LowerTop => _upperLines + (ZWindows ? 0 : 1);
    // Cursor des unteren Fensters, solange das obere aktiv ist (Z-Machine: jedes Fenster hat seinen eigenen Cursor)
    private int _lowerSavedRow = -1, _lowerSavedCol, _lowerSavedColumn;

    /// <summary>Scrollbereich (DECSTBM) auf das untere Fenster begrenzen, damit Statuszeile/oberes Fenster nicht mitscrollen.</summary>
    private void ApplyScrollRegion()
    {
        if (!ZWindows || Console.IsOutputRedirected) return;
        try
        {
            int cc = Console.CursorLeft, cr = Console.CursorTop;
            Console.Write(_upperLines > 0 || _marginBottom > 0 ? $"\x1b[{LowerTop + 1};{Math.Max(LowerTop + 1, ScreenHeight - _marginBottom)}r" : "\x1b[r");
            Console.SetCursorPosition(cc, cr);
        }
        catch { }
    }
    protected int  _activeWindow = 0;
    private bool _buffering    = true;

    private TextStyle _currentStyle = TextStyle.Roman;
    private ZColor    _currentFg    = ZColor.Default;
    protected ZColor    _currentBg    = ZColor.Default;

    private TextWriter?  _transcript;
    private TextWriter?  _commandRecord;
    private TextReader?  _commandPlayback;

    private readonly System.Text.StringBuilder _wordBuf = new();
    protected int _column = 0;

    /// <summary>TADS WebUI notice with {0} = the game's address (localised by the caller).</summary>
    public string WebUiNotice { get; set; } = "{0}";

    /// <summary>TADS WebUI game: tells the player where it runs and opens the default browser there (not under automation).</summary>
    public virtual void OpenWebUi(int port, string path)
    {
        var url = $"http://localhost:{port}{path}";
        Print(string.Format(WebUiNotice, url));
        PrintLine();
        if (Environment.GetEnvironmentVariable("SKALD_AUTOMATION_PORT") is null)
            try { TerminalApp.StartProcess(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }   // no browser: the address is on screen
    }

    public TerminalIO(InterpreterConfig? config = null)
    {
        _config = config ?? new InterpreterConfig();
        // Initialise default fg/bg from the configured theme so WriteStyled
        // uses the correct colours from the very first character. Routed
        // through the virtual GetEffectiveThemeColors() (Bug #67) rather than
        // calling TerminalApp.GetThemeColors directly, so TerminalGraphicIO
        // (v6) can substitute a different default without touching v3-5's
        // TerminalIO theme behaviour at all.
        var (fgHex, bgHex) = GetEffectiveThemeColors();
        _currentFg = ZColor.FromHex(fgHex);
        _currentBg = ZColor.FromHex(bgHex);
        // Apply immediately via ANSI so the terminal background matches.
        // Guard against redirected output (unit tests, CI) where ANSI codes
        // would pollute the log.
        if (!Console.IsOutputRedirected)
            TerminalApp.ApplyThemeAnsi(fgHex, bgHex);
    }

    /// <summary>Default-Farben neu aus GetEffectiveThemeColors() setzen (nach spaeter Konfiguration einer Unterklasse).</summary>
    protected void ReapplyDefaultTheme()
    {
        var (fgHex, bgHex) = GetEffectiveThemeColors();
        _currentFg = ZColor.FromHex(fgHex);
        _currentBg = ZColor.FromHex(bgHex);
        if (!Console.IsOutputRedirected) TerminalApp.ApplyThemeAnsi(fgHex, bgHex);
    }

    /// <summary>
    /// Resolves the (fg, bg) hex colour pair applied as this session's
    /// starting default. Base (v3-5) behaviour: just look up the configured
    /// theme name, unchanged from before Bug #67. Overridden by
    /// TerminalGraphicIO to substitute a light default scheme for v6
    /// sessions -- see that override for the rationale. Safe to call from
    /// this constructor despite being virtual: it only reads _config, which
    /// is already assigned on the line above, and no subclass field.
    /// </summary>
    protected virtual (string fg, string bg) GetEffectiveThemeColors() =>
        TerminalApp.GetThemeColors(_config.Theme);

    /// <summary>
    /// Bug #73 hook: called right before ReadLineAsync/ReadCharAsync starts
    /// blocking for player input -- i.e. right when the person is looking at
    /// the prompt, about to type. No-op for v3-5 games (TerminalIO itself),
    /// which have no persistent pinned-window graphics to worry about.
    /// Overridden by TerminalGraphicIO to redraw window 7's banner/pillars,
    /// which DECSTBM's scroll region can't protect on its own since they
    /// span the SAME rows as window 0's scrolling text, just different
    /// columns -- VT100 scroll regions are always full-row, so anything
    /// drawn in window 0's scrollable rows drifts away one row at a time as
    /// text scrolls, no matter how narrow or off to the side it visually is.
    /// </summary>
    protected virtual void BeforeBlockingRead() { }
    // J1: Rahmenglyphen nicht als Text schreiben, sondern als Zellen melden (Overlay-Linien)
    protected virtual bool FrameCaptureEnabled => false;
    /// <summary>Fett = invertiert (grau hinterlegt, schwarze Schrift): Auswahl in Textmenues (Journey) muss sich deutlich abheben.</summary>
    protected virtual bool BoldIsBright => false;
    protected virtual void CaptureFrameGlyph(int row, int col, char c) { }
    protected virtual void ForgetFrameCell(int row, int col, char written) { }
    private string CaptureFrameChunk(int row, int col, string chunk)
    {
        var sb = new System.Text.StringBuilder(chunk.Length);
        for (var k = 0; k < chunk.Length; k++)
        {
            var c = chunk[k];
            if (FrameOverlay.IsFrameGlyph(c)) { CaptureFrameGlyph(row, col + k, c); sb.Append(' '); }
            else { ForgetFrameCell(row, col + k, c); sb.Append(c); }
        }
        return sb.ToString();
    }

    public virtual int  ScreenWidth    => Console.WindowWidth  > 0 ? Console.WindowWidth  : 80;
    public int  ScreenHeight   => Console.WindowHeight > 0 ? Console.WindowHeight : 24;
    /// <summary>Bug #102: Hook - Hintergrundfarbe, die wie die Theme-Standardfarbe behandelt wird (Grafik-Spiele: Index 9 = Fensterhintergrund).</summary>
    protected virtual bool IsDefaultBackground(ZColor bg) => false;

    public bool SupportsColor  => AnsiConsole.Profile.Capabilities.ColorSystem != ColorSystem.NoColors;
    public bool GameOwnsColors { get; set; }

    // -- Output -------------------------------------------------------------

    public void Print(string text)
    {
        if (IoTrace.Enabled) IoTrace.Log($"Print win={_activeWindow} col={_column} buffering={_buffering} real={IoTrace.Cursor()} len={text.Length} newlines={text.Count(c => c == '\n')} text=\"{IoTrace.Truncate(text)}\"");
        if (_buffering && _activeWindow == 0)
            _wordBuf.Append(text);
        else
        {
            FlushWordBuffer();
            WriteStyledTracked(text);
        }
        if (_activeWindow == 0) _transcript?.Write(text);   // Frotz: only window 0 has the scripting attribute (no status line in the transcript)
    }

    /// <summary>Frotz os_more_prompt: [MORE] an der Cursorposition, wartet auf Taste, loescht den Prompt. Ohne Konsole oder bei Command-Playback uebersprungen.</summary>
    public void MorePrompt()
    {
        if (Console.IsOutputRedirected || _commandPlayback != null) return;
        FlushWordBuffer();
        const string text = "[MORE]";
        var (cc, cr) = (IoTrace.SafeCursorLeft(), IoTrace.SafeCursorTop());
        Console.Write(text);
        while (!Console.KeyAvailable) Thread.Sleep(5);
        Console.ReadKey(intercept: true);
        Console.Write($"\x1b[{cr + 1};{cc + 1}H{new string(' ', text.Length)}\x1b[{cr + 1};{cc + 1}H");
    }
    public void PrintLine()
    {
        FlushWordBuffer();
        if (IoTrace.Enabled) IoTrace.Log($"PrintLine win={_activeWindow} col={_column} real={IoTrace.Cursor()}");
        var script = _activeWindow == 0 ? _transcript : null;
        if (SuppressLineBreak) { script?.WriteLine(); return; }
        if (ConsumeWidthBreak()) { script?.WriteLine(); return; }
        _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.Write('\n');
        _prevLineCol = _column; _column = 0;
        AfterLineBreak();
        script?.WriteLine();
    }

    /// <summary>True when a line break must not be emitted (Arthur's last-row message bar, window 3).</summary>
    protected virtual bool SuppressLineBreak => false;

    protected void FlushWordBuffer()
    {
        if (_wordBuf.Length == 0) return;
        var text = _wordBuf.ToString();
        _wordBuf.Clear();
        WriteStyledTracked(text);
    }

    /// <summary>Cells to shift a single-line print LEFT so it fits instead of wrapping (right-aligned status text; 0 = none).</summary>
    protected virtual int RightAlignShift(string text, int width) => 0;

    private readonly Dictionary<int, int> _rightTextStart = new();
    // True right after an automatic wrap: a space chunk there is dropped (Frotz screen_word drops the ZC_GAP sentence space at a wrap).
    private bool _wrapSpace;
    // Row reached by an automatic break after a line that filled the width exactly; a newline right after it
    // is already done (Frotz: an exactly fitting line plus new_line gives no blank line, ZorkZero Kitchen "A baker").
    private int _widthBreakRow = -1;

    private bool ConsumeWidthBreak()
    {
        var pending = _widthBreakRow >= 0 && _column == 0 && IoTrace.SafeCursorTop() == _widthBreakRow;
        _widthBreakRow = -1;
        if (pending) _wrapSpace = false;   // like an explicit newline: keep the next paragraph's indent
        return pending;
    }

    private void WriteStyledTracked(string text)
    {
        if (IoTrace.Enabled) IoTrace.Log($"WriteStyledTracked ENTER win={_activeWindow} col={_column} real={IoTrace.Cursor()} len={text.Length} newlines={text.Count(c => c == '\n')} consoleWidth={Console.WindowWidth} spectreWidth={AnsiConsole.Profile.Width} spectreOut={AnsiConsole.Profile.Out.IsTerminal}");
        var i = 0;
        var rShift = RightAlignShift(text, Math.Max(1, GetEffectiveWidth()));
        if (rShift > 0)
        {
            try { Console.CursorLeft = Math.Max(0, Console.CursorLeft - rShift); } catch { }
            _column = Math.Max(0, _column - rShift);
            // Rechts ausgerichteter Statustext (v6): wechselt die Startspalte zwischen Updates, blieben Reste des alten Texts links davon stehen.
            try
            {
                var rsRow = Console.CursorTop;
                if (_rightTextStart.TryGetValue(rsRow, out var oldStart) && oldStart < _column)
                {
                    Console.CursorLeft = oldStart;
                    WriteStyled(new string(' ', _column - oldStart));
                }
                _rightTextStart[rsRow] = _rightTextStart.TryGetValue(rsRow, out var os2) ? Math.Min(os2, _column) : _column;
            }
            catch { }
        }
        while (i < text.Length)
        {
            var width = Math.Max(1, GetEffectiveWidth());
            if (text[i] == '\n')
            {
                if (ConsumeWidthBreak()) { i++; continue; }
                _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.Write('\n');
                _prevLineCol = _column; _column = 0;
                AfterLineBreak();
                _wrapSpace = false;
                i++;
                continue;
            }

            var wordEnd  = i;
            while (wordEnd < text.Length && text[wordEnd] != ' ' && text[wordEnd] != '\n')
                wordEnd++;

            var spaceEnd = wordEnd;
            if (spaceEnd < text.Length && text[spaceEnd] == ' ') spaceEnd++;

            if (_column > 0 && _column + (wordEnd - i) > width)
            {
                if (IoTrace.Enabled) IoTrace.Log($"WriteStyledTracked WRAP col={_column} width={width} real={IoTrace.Cursor()}");
                _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.Write('\n');
                _prevLineCol = _column; _column = 0;
                AfterLineBreak();
                _wrapSpace = true;
                width = Math.Max(1, GetEffectiveWidth());
            }

            var chunk = text[i..spaceEnd];
            if (_wrapSpace && chunk == " ") { i = spaceEnd; continue; }   // second space of "end.  Next" at the start of a wrapped line
            _wrapSpace = false;
            if (_column + chunk.Length > width && chunk.EndsWith(' '))
                chunk = chunk.TrimEnd();

            int chunkRow = -1, chunkCol = -1;
            try { chunkRow = Console.CursorTop; chunkCol = Console.CursorLeft; } catch { }
            if (FrameCaptureEnabled && chunkRow >= 0) chunk = CaptureFrameChunk(chunkRow, chunkCol, chunk);
            _widthBreakRow = -1;
            WriteStyled(chunk);
            if (chunkRow >= 0) OnTextChunkWritten(chunkRow, chunkCol, chunk, _currentStyle, _currentFg, _currentBg);
            _column += chunk.Length;
            if (IoTrace.Enabled) IoTrace.Log($"WriteStyledTracked CHUNK col={_column} chunkLen={chunk.Length} chunk=\"{IoTrace.Truncate(chunk)}\"");

            if (_column >= width && !SuppressWidthBreak()) { _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.Write('\n'); _prevLineCol = _column; _column = 0; AfterLineBreak(); _wrapSpace = true; _widthBreakRow = IoTrace.SafeCursorTop(); }
            i = spaceEnd;
        }
    }

    /// <summary>
    /// The wrap width to use for the CURRENT cursor row. Base implementation is
    /// just the full screen width; overridden by TerminalGraphicIO to narrow it
    /// while an inline picture is still occupying the current row in window 0,
    /// so body text flows beside the image instead of only ever stacking below
    /// it (see Bug #60).
    /// </summary>
    protected virtual int GetEffectiveWidth() => ScreenWidth - (_activeWindow == 0 ? LeftEdge + RightEdge : 0);

    /// <summary>v6 hook: true if reaching the wrap width must NOT emit a line break (a '\n' on the last row of the scroll region would scroll the whole frame up).</summary>
    protected virtual bool SuppressWidthBreak() => false;

    /// <summary>
    /// Called immediately after writing a newline and resetting _column to 0.
    /// Base implementation does nothing (natural terminal behaviour already
    /// puts the cursor at column 0). Overridden by TerminalGraphicIO to
    /// reposition the cursor to the right of an active inline picture instead,
    /// for as long as the new row is still within that picture''s row span.
    /// </summary>
    protected int _prevLineCol;
    protected int _rowBeforeBreak = -1;
    protected virtual void AfterLineBreak()
    {
        LineBreaks++;
        if (PageOutput && _activeWindow == 0 && ++_pageLines >= PageRows) { _pageLines = 0; if (!Automation) MorePrompt(); }
        if (_flowRows > 0 && _activeWindow == 0 && --_flowRows == 0) _flowLeft = _flowRight = 0;   // the lines beside a floating picture are used up
        if (LeftEdge > 0 && _activeWindow == 0) try { Console.CursorLeft = LeftEdge; } catch { }   // left TADS banner / picture
    }

    /// <summary>
    /// Called immediately after a chunk of text is written via WriteStyled,
    /// with the real screen position it was written at and the exact style/
    /// colours used. Base implementation does nothing. TerminalGraphicIO
    /// overrides this to remember window 1's status-line text so it can be
    /// redrawn after a later picture composite (e.g. the compass icon)
    /// repaints over it -- the mirror image of Bug #77's picture-under-text
    /// problem: opaque picture pixels always visually win over characters
    /// already sitting in the same screen cells.
    /// </summary>
    protected virtual void OnTextChunkWritten(int row, int col, string chunk, TextStyle style, ZColor fg, ZColor bg) { }

    /// <summary>
    /// Writes styled text at an explicit screen position, using exactly
    /// WriteStyled's own markup logic (so colour/style handling -- including
    /// the Bug #80 explicit-both-colours fix -- stays identical), then
    /// restores the previously active style/colour state. Used by
    /// TerminalGraphicIO to redraw remembered window-1 text after a picture
    /// composite has overwritten it.
    /// </summary>
    protected void WriteStyledAt(int row, int col, string text, TextStyle style, ZColor fg, ZColor bg)
    {
        var (savedStyle, savedFg, savedBg) = (_currentStyle, _currentFg, _currentBg);
        try
        {
            Console.SetCursorPosition(col, row);
            _currentStyle = style;
            _currentFg    = fg;
            _currentBg    = bg;
            WriteStyled(text);
        }
        catch { }
        finally
        {
            _currentStyle = savedStyle;
            _currentFg    = savedFg;
            _currentBg    = savedBg;
        }
    }

    private void WriteStyled(string text)
    {
        if (!SupportsColor || (_currentStyle == TextStyle.Roman
                               && _currentFg.Index == 1
                               && _currentBg.Index == 1))
        {
            if (IoTrace.Enabled) IoTrace.Log($"WriteStyled FASTPATH len={text.Length} style={_currentStyle} supportsColor={SupportsColor}");
            if ((_currentStyle & (TextStyle.Bold | TextStyle.Italic | TextStyle.Reverse)) != 0 && !Console.IsOutputRedirected) Console.Write(((_currentStyle & TextStyle.Bold) != 0 ? (BoldIsBright ? "\x1b[1;7m" : "\x1b[1m") : "") + ((_currentStyle & TextStyle.Italic) != 0 ? "\x1b[3m" : "") + ((_currentStyle & TextStyle.Reverse) != 0 ? "\x1b[7m" : "") + text + "\x1b[27m\x1b[23m\x1b[22m" + (BoldIsBright ? "\x1b[39m" : "")); else Console.Write(text);
            return;
        }
        if (IoTrace.Enabled) IoTrace.Log($"WriteStyled MARKUPPATH len={text.Length} style={_currentStyle} fgIdx={_currentFg.Index} fgHex={_currentFg.Hex} bgIdx={_currentBg.Index} bgHex={_currentBg.Hex}");

        // Bug #80 (reported by Alexander with two annotated screenshots: three
        // distinct background shades visible at once -- a white/light "text"
        // background, the intended dark-grey window-0 background, and yet
        // another mid-grey terminal background). Root cause: a fresh
        // SKALD_IO_TRACE showed EVERY single WriteStyled call during normal
        // story text takes this markup path -- 292 MARKUPPATH hits, 0
        // FASTPATH hits -- because Zork Zero keeps TextStyle.Fixed set
        // throughout, which alone is enough to fail the fast-path's
        // "_currentStyle == TextStyle.Roman" check. The background markup
        // tag below used to be omitted entirely whenever _currentBg was
        // Default (index 1) on the theory that leaving it unspecified would
        // just let whatever ANSI background was already active show through
        // unchanged. It doesn't: Spectre.Console renders any colour this
        // markup call doesn't mention using ITS OWN notion of "no colour",
        // not by inheriting the raw ANSI state from a previous write -- so
        // text and (especially) trailing whitespace written this way render
        // with Spectre's/the terminal's raw native background instead of the
        // window's actual #B6B6B6, visible anywhere nothing else happens to
        // immediately repaint over it (most obviously at line-wrap points,
        // where the last word before a wrap is exactly the last thing
        // written to that row). Always specifying BOTH colours explicitly --
        // falling back to GetEffectiveThemeColors() precisely when the game
        // hasn't overridden one -- removes the ambiguity Spectre was filling
        // in with its own default, for every single markup call, not just
        // the ones the game explicitly recoloured.
        var (defaultFg, defaultBg) = GetEffectiveThemeColors();
        var fgHex = _currentFg.Index > 1 || _currentFg.Hex != null
            ? _currentFg.ToCss().TrimStart('#') : defaultFg.TrimStart('#');
        var bgHex = (_currentBg.Index > 1 || _currentBg.Hex != null) && _currentBg.Index != 1 && !IsDefaultBackground(_currentBg)
            ? _currentBg.ToCss().TrimStart('#') : defaultBg.TrimStart('#');

        var parts = new System.Text.StringBuilder("[");
        if ((_currentStyle & TextStyle.Bold)    != 0) parts.Append("bold ");
        if ((_currentStyle & TextStyle.Italic)  != 0) parts.Append("italic ");
        if ((_currentStyle & TextStyle.Reverse) != 0) parts.Append("invert ");
        parts.Append($"#{fgHex} on #{bgHex} ");

        var markup = parts.ToString().TrimEnd() + "]";
        try
        {
            AnsiConsole.Markup($"{markup}{Markup.Escape(text)}[/]");
            if (OpaqueBackground) Console.Write(BgSgr());   // Spectre ends with SGR 0: lines scrolled in next would be translucent
        }
        catch (Exception)
        {
            // Defensive fallback: an unexpected colour/markup value must never crash
            // the whole game loop (see Bug #34 — true-colour "inherit" sentinel).
            // Print the plain text so the game keeps running even if styling fails.
            Console.Write(text);
        }
    }

    public void SetTextStyle(TextStyle style) { if (IoTrace.Enabled) IoTrace.Log($"SetTextStyle win={_activeWindow} style={style}"); if (style != _currentStyle) FlushWordBuffer(); _currentStyle = style; }

    public virtual void SetColor(ZColor foreground, ZColor background)
    {
        _lastSetBgIndex = background.Hex is null ? background.Index : -1;   // Journey: erase_line mit weissem Hintergrund = Rahmenlinie (unabhaengig von AllowGameColors)
        if (!_config.AllowGameColors) return;
        if (foreground != _currentFg || background != _currentBg) FlushWordBuffer();   // text printed so far keeps the colours it was printed in
        // back to the default background: a coloured one is still active in the console and plain text would be written on it
        var leaving = background != _currentBg && background == ZColor.Default;
        _currentFg     = foreground;
        _currentBg     = background;
        if (leaving && OpaqueBackground) Console.Write(BgSgr());
        if (IoTrace.Enabled) IoTrace.Log($"SetColor win={_activeWindow} fg={foreground.Hex ?? foreground.Index.ToString()} bg={background.Hex ?? background.Index.ToString()}");
        GameOwnsColors = true;
    }

    // -- Status line --------------------------------------------------------

    public void ShowStatusLine(string left, string right)
    {
        if (_upperLines < 1) return;
        var width  = ScreenWidth;
        var avail  = Math.Max(0, width - right.Length - 2);
        var lPart  = left.Length > avail ? left[..avail] : left;
        var pad    = Math.Max(0, width - 1 - lPart.Length - right.Length);
        var line   = $" {lPart}{new string(' ', pad)}{right}";
        if (line.Length > width) line = line[..width];

        var targetRow = 0;
        try { targetRow = Console.WindowTop; } catch { }
        var curRow = Console.CursorTop;
        var curCol = Console.CursorLeft;

        try
        {
            Console.SetCursorPosition(0, targetRow);
            var prevBg = Console.BackgroundColor;
            var prevFg = Console.ForegroundColor;
            Console.BackgroundColor = ConsoleColor.White;
            Console.ForegroundColor = ConsoleColor.Black;
            Console.Write(line);
            Console.BackgroundColor = prevBg;
            Console.ForegroundColor = prevFg;
        }
        catch { }
        finally
        {
            try { Console.SetCursorPosition(curCol, Math.Max(targetRow + 1, curRow)); } catch { }
        }
    }

    // -- Windows ------------------------------------------------------------

    /// <summary>Nach Clear: Cursor unter die reservierte Statuszeile (V3), damit die erste Spielzeile nicht ueberschrieben wird.</summary>
    public void PlaceCursorBelowStatus()
    {
        if (ZWindows && _upperLines > 0) try { Console.SetCursorPosition(_marginLeft, LowerTop); } catch { }
    }

    public void SplitWindow(int lines)
    {
        _upperLines = lines;
        ApplyScrollRegion();
        if (ZWindows && _activeWindow == 0 && lines > 0)   // V3: Textbereich beginnt unter der Statuszeile
            try { if (Console.CursorTop < LowerTop) Console.SetCursorPosition(_marginLeft, LowerTop); } catch { }
    }

    public virtual void SetWindow(int window)
    {
        if (IoTrace.Enabled) IoTrace.Log($"SetWindow {_activeWindow}->{window} real={IoTrace.Cursor()}");
        FlushWordBuffer();
        if (ZWindows && _activeWindow == 0 && window == 1)
        {
            try { _lowerSavedRow = Console.CursorTop; _lowerSavedCol = Console.CursorLeft; _lowerSavedColumn = _column; } catch { _lowerSavedRow = -1; }
        }
        _activeWindow = window;
        _column       = 0;
        if (window == 1 && _upperLines > 0)
            try { Console.SetCursorPosition(0, ZWindows ? 0 : 1); } catch { }
        else if (window == 0 && ZWindows && _lowerSavedRow >= 0)
        {
            try { Console.SetCursorPosition(_lowerSavedCol, Math.Max(LowerTop, _lowerSavedRow)); _column = _lowerSavedColumn; } catch { }
        }
        else if (window == 0)
            try { Console.SetCursorPosition(_marginLeft, Math.Max(LowerTop, Console.CursorTop)); } catch { }
        if (IoTrace.Enabled) IoTrace.Log($"SetWindow done real={IoTrace.Cursor()}");
    }

    /// <summary>v6 hook: erase only window 0's own rectangle (it may be a small strip, e.g. Shogun menu at the bottom) instead of everything below the upper window. Return true if handled.</summary>
    protected virtual bool EraseWindow0Region() => false;

    /// <summary>
    /// Windows Terminal draws cells in the default background translucent (Console.Clear and lines scrolled in after Spectre's
    /// SGR reset): cleared and scrolled-in cells get the text background as explicit SGR. V6 paints its own background.
    /// </summary>
    protected virtual bool OpaqueBackground => !Console.IsOutputRedirected;

    /// <summary>SGR for the current background: the game's colour if it set one, else the theme's.</summary>
    private string BgSgr()
    {
        var (_, defaultBg) = GetEffectiveThemeColors();
        var bg = (_currentBg.Index > 1 || _currentBg.Hex != null) && !IsDefaultBackground(_currentBg) ? _currentBg.ToCss() : defaultBg;
        return $"\x1b[48;2;{Rgb(bg)}m";
    }

    private void ClearScreen()
    {
        if (OpaqueBackground) Console.Write(BgSgr() + "\x1b[2J\x1b[H"); else Console.Clear();
    }

    public virtual void EraseWindow(int window)
    {
        FlushWordBuffer();
        if (window is 0 or 1 && OpaqueBackground) Console.Write(BgSgr());   // the spaces below are written in it
        switch (window)
        {
            case -1: ClearScreen(); _upperLines = 0; _column = 0; _lowerSavedRow = -1; ApplyScrollRegion(); break;
            case -2: ClearScreen(); _column = 0; _lowerSavedRow = -1; break;
            case 0:
                _flowLeft = _flowRight = _flowRows = 0;
                if (EraseWindow0Region()) break;
                try
                {
                    for (var r = LowerTop; r < ScreenHeight; r++)
                    { Console.SetCursorPosition(0, r); Console.Write(new string(' ', ScreenWidth)); }
                    Console.SetCursorPosition(_marginLeft, LowerTop);
                    _lowerSavedRow = -1;
                }
                catch { }
                _column = 0;   // the cursor is back at the top left: text after the erase must not wrap at the old column (Blue Lacuna menu)
                break;
            case 1:
                try
                {
                    for (var r = 0; r < _upperLines; r++)
                    { Console.SetCursorPosition(0, r); Console.Write(new string(' ', ScreenWidth)); }
                }
                catch { }
                break;
        }
    }

    /// <summary>Upper window only (same row base as SetCursor); the lower window flows and has no fixed position.</summary>
    public virtual (int row, int column)? GetCursor()
    {
        if (_activeWindow != 1 || _upperLines < 1) return null;
        try { return (Console.CursorTop - Console.WindowTop + 1, Console.CursorLeft + 1); }
        catch { return null; }   // no console (redirected output)
    }

    public virtual void SetCursor(int row, int column)
    {
        try
        {
            var windowBase = _activeWindow == 1 ? Console.WindowTop : 0;
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(base) win={_activeWindow} row={row} col={column} windowBase={windowBase} -> target=({column-1},{windowBase+row-1}) realBefore={IoTrace.Cursor()}");
            Console.SetCursorPosition(column - 1, windowBase + row - 1);
            // Keep the word-wrap column tracker (used by Print()/WriteStyledTracked)
            // in sync with the REAL cursor position. Without this, _column kept
            // whatever stale value was left over from a PREVIOUS Print() call in a
            // different window, causing the next Print() to insert a spurious wrap
            // newline (moving the cursor away from the position we just set) before
            // it even started writing the new text (see Bug #38).
            _column = Math.Max(0, column - 1);
            _wrapSpace = false;
            if (IoTrace.Enabled) IoTrace.Log($"SetCursor(base) realAfter={IoTrace.Cursor()}");
        }
        catch (Exception ex) { if (IoTrace.Enabled) IoTrace.Log($"SetCursor(base) EXCEPTION {ex.Message}"); }
    }

    private int _lastSetBgIndex = 1;

    /// <summary>v6 hook: width of one text cell in pixels (0 = unknown, erase_line then always clears to the end of the line).</summary>
    protected virtual int EraseLineCellPixels => 0;

    /// <summary>v6 hook: cells [col, col+count) of <paramref name="row"/> were cleared by erase_line.</summary>
    protected virtual void OnEraseLine(int row, int col, int count) { }

    public void EraseLine(int pixels)
    {
        try
        {
            var col = Console.CursorLeft;
            var rem = Math.Max(0, ScreenWidth - col);
            if (pixels > 1 && EraseLineCellPixels > 0) rem = Math.Min(rem, (pixels + EraseLineCellPixels - 1) / EraseLineCellPixels);   // v6: erase_line <pixels> clears only that width (Journey menu columns)
            OnEraseLine(Console.CursorTop, col, rem);
            // Hintergrund weiss (Z-Farbe 9): erase_line zeichnet in Frotz eine helle Linie -> hier als duenne Linie (Journey-Rahmen)
            if (rem > 0) { if (_lastSetBgIndex == 9 && FrameCaptureEnabled) { for (var q = 0; q < rem; q++) CaptureFrameGlyph(Console.CursorTop, col + q, '─'); Console.Write(new string(' ', rem)); } else Console.Write(new string(_lastSetBgIndex == 9 ? '─' : ' ', rem)); }
            Console.SetCursorPosition(col, Console.CursorTop);
        }
        catch { }
    }

    public void EraseLine()
    {
        try
        {
            var col = Console.CursorLeft;
            var rem = Math.Max(0, ScreenWidth - col);
            // Hintergrund weiss (Z-Farbe 9): erase_line zeichnet in Frotz eine helle Linie -> hier als duenne Linie (Journey-Rahmen)
            if (rem > 0) { if (_lastSetBgIndex == 9 && FrameCaptureEnabled) { for (var q = 0; q < rem; q++) CaptureFrameGlyph(Console.CursorTop, col + q, '─'); Console.Write(new string(' ', rem)); } else Console.Write(new string(_lastSetBgIndex == 9 ? '─' : ' ', rem)); }
            Console.SetCursorPosition(col, Console.CursorTop);
        }
        catch { }
    }

    public void SetBuffering(bool buffered)
    {
        if (!buffered) FlushWordBuffer();
        _buffering = buffered;
    }

    // -- Streams ------------------------------------------------------------

    public void SetTranscript(TextWriter? writer) { FlushTranscript(); _transcript = writer; }
    public void SetCommandRecording(TextWriter? writer) => _commandRecord   = writer;
    public void SetCommandPlayback(TextReader? reader)  => _commandPlayback = reader;
    public void FlushTranscript() { try { _transcript?.Flush(); } catch { } }

    // -- Input --------------------------------------------------------------

    private readonly List<string> _history = new();

    /// <summary>Ersetzt die Befehlshistorie fuer Hoch/Runter (z.B. Spielstandnamen bei der Slot-Abfrage); Eingaben werden dann nicht gespeichert.</summary>
    public IReadOnlyList<string>? HistoryOverride { get; set; }

    /// <summary>Wartet per Polling auf eine Taste; bricht bei Cancel ab, ohne einen blockierenden ReadKey zu hinterlassen (der sonst die naechste Taste verschluckt).</summary>
    private ConsoleKeyInfo ReadKeyCancellable(CancellationToken ct)
    {
        while (true)
        {
            while (!Console.KeyAvailable)
            {
                ct.ThrowIfCancellationRequested();
                KeyWait?.Invoke(false);
                Thread.Sleep(5);
            }
            KeyWait?.Invoke(true);
            var k = Console.ReadKey(intercept: true);
            if (!_mouseOn || k.KeyChar != '\x1b') return k;   // (with VT input the key code of an ESC is not Escape)
            // mouse tracking is on: the terminal sends clicks as ESC [ < b ; col ; row M (SGR), and with VT input also the arrow keys as ESC [ A-D
            if (NextChar(30) != '[') return k;
            var c = NextChar(30);
            switch (c)
            {
                case 'A': return new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false);
                case 'B': return new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false);
                case 'C': return new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, false, false, false);
                case 'D': return new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false);
                case '<':
                    var seq = new System.Text.StringBuilder();
                    for (var i = 0; i < 24 && NextChar(30) is { } ch; i++) { seq.Append(ch); if (ch is 'M' or 'm') break; }
                    if (ParseSgrMouse(seq.ToString()) is { } click) { _pendingClick = click; return new ConsoleKeyInfo('\uFFFE', ConsoleKey.NoName, false, false, false); }
                    break;                                                       // motion, release, other buttons: ignored
            }
        }
    }

    private static char? NextChar(int ms)
    {
        for (var end = Environment.TickCount64 + ms; Environment.TickCount64 < end; Thread.Sleep(1))
            if (Console.KeyAvailable) return Console.ReadKey(intercept: true).KeyChar;
        return null;
    }

    /// <summary>"b;col;rowM" of an SGR mouse report: the click text "glk-mouse:row:col" for a press of the left button, otherwise null.</summary>
    internal static string? ParseSgrMouse(string seq)
    {
        var p = seq.TrimEnd('M', 'm').Split(';');
        if (!seq.EndsWith('M') || p.Length != 3 || !int.TryParse(p[0], out var b) || !int.TryParse(p[1], out var col) || !int.TryParse(p[2], out var row)) return null;
        return (b & 3) == 0 && (b & (32 | 64)) == 0 ? $"glk-mouse:{row}:{col}" : null;   // 32 = motion, 64 = wheel
    }

    // Glk mouse input: while the game asks for clicks the terminal reports them (xterm SGR mode; Windows needs VT input for that)
    private bool _mouseOn;
    private string? _pendingClick;
    private uint _savedInputMode;
    public bool MouseClickable => !Console.IsOutputRedirected && !Console.IsInputRedirected && !Automation;
    public string? TakeClick() { var c = _pendingClick; _pendingClick = null; return c; }

    public void SetMouseInput(bool on)
    {
        if (on == _mouseOn || !MouseClickable) return;
        _mouseOn = on;
        Console.Write(on ? "\u001b[?1000h\u001b[?1006h" : "\u001b[?1006l\u001b[?1000l");
        if (!OperatingSystem.IsWindows()) return;
        var h = GetStdHandle(-10);
        if (on) { if (GetConsoleMode(h, out _savedInputMode)) SetConsoleMode(h, _savedInputMode | 0x200); }   // ENABLE_VIRTUAL_TERMINAL_INPUT
        else SetConsoleMode(h, _savedInputMode);
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int n);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool GetConsoleMode(IntPtr h, out uint mode);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetConsoleMode(IntPtr h, uint mode);

    private string ReadLineInline(int maxChars, CancellationToken ct = default)
    {
        var buf  = new System.Text.StringBuilder();
        var hIdx = -1;
        var hist = HistoryOverride ?? _history;
        (int Row, int Col)? start = null;
        if (!_echoInput && !Console.IsOutputRedirected) try { start = (Console.CursorTop, Console.CursorLeft); } catch { }
        while (true)
        {
            var key = ReadKeyCancellable(ct);
            if (key.KeyChar == '\uFFFE' && _pendingClick is { } click)           // a click: the typed text goes, the game asks again if it wants a line
            {
                _pendingClick = null;
                if (buf.Length > 0) Console.Write(string.Concat(Enumerable.Repeat("\b \b", buf.Length)));
                return click;
            }
            switch (key.Key)
            {
                case ConsoleKey.Enter when !_echoInput && start is not null:
                    // Glk game that prints the typed command itself: take the typed text back, the cursor stays where it was typed
                    var (sRow, sCol) = start!.Value;
                    var extraRows = (sCol + buf.Length) / Math.Max(1, Console.WindowWidth);   // wrapped input: clear those rows only (panels around the text stay)
                    Console.Write($"\x1b[{sRow + 1};{sCol + 1}H\x1b[K" + string.Concat(Enumerable.Repeat("\x1b[B\x1b[2K", extraRows)) + $"\x1b[{sRow + 1};{sCol + 1}H");
                    _column = sCol;
                    var quiet = buf.ToString();
                    if (HistoryOverride is null && !string.IsNullOrWhiteSpace(quiet)) _history.Insert(0, quiet);
                    return quiet;

                case ConsoleKey.Enter:
                    _rowBeforeBreak = IoTrace.SafeCursorTop(); Console.WriteLine();
                    _prevLineCol = _column; _column = 0; AfterLineBreak(); _wrapSpace = false;
                    var result = buf.ToString();
                    if (HistoryOverride is null && !string.IsNullOrWhiteSpace(result)) _history.Insert(0, result);
                    return result;

                case ConsoleKey.Backspace when buf.Length > 0:
                    buf.Remove(buf.Length - 1, 1);
                    Console.Write("\b \b");
                    break;

                case ConsoleKey.UpArrow when hIdx + 1 < hist.Count:
                    Replace(buf, hist[++hIdx]);
                    break;

                case ConsoleKey.DownArrow:
                    if (hIdx > 0)       Replace(buf, hist[--hIdx]);
                    else if (hIdx == 0) { hIdx = -1; Replace(buf, string.Empty); }
                    break;

                default:
                    if (!char.IsControl(key.KeyChar) && buf.Length < maxChars)
                    { buf.Append(key.KeyChar); Console.Write(key.KeyChar); }
                    break;
            }
        }
        void Replace(System.Text.StringBuilder b, string t)
        {
            for (var i = 0; i < b.Length; i++) Console.Write("\b \b");
            b.Clear(); b.Append(t); Console.Write(t);
        }
    }

    public async Task<Result<string>> ReadLineAsync(
        int maxChars, int timeoutMs = 0, CancellationToken ct = default)
    {
        FlushWordBuffer();
        BeforeBlockingRead();
        SetCursorVisible(true);
        _pageLines = 0;

        if (_commandPlayback != null)
        {
            var line = await Task.Run(() => _commandPlayback.ReadLine(), ct);
            if (line != null)
            {
                AnsiConsole.WriteLine(line);
                _transcript?.WriteLine(line);
                _commandRecord?.WriteLine(line);
                return Result<string>.Ok(line);
            }
            _commandPlayback = null;
        }

        string input;
        if (timeoutMs > 0)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            try   { input = await Task.Run(() => ReadLineInline(maxChars, cts.Token), cts.Token); }
            catch (OperationCanceledException) { input = string.Empty; }
        }
        else
        {
            input = await Task.Run(() => ReadLineInline(maxChars, ct), ct);
        }

        if (input.StartsWith("glk-", StringComparison.Ordinal)) return Result<string>.Ok(input);   // a click, not typed text
        if (input.Length > maxChars) input = input[..maxChars];
        _transcript?.WriteLine(input);
        _commandRecord?.WriteLine(input);
        return Result<string>.Ok(input);
    }

    /// <summary>
    /// Maps a console key to the char handed to read_char. Enter arrives as '\r',
    /// which has no ZSCII mapping in CharToZscii (-> 0); the Z-Machine expects 13.
    /// </summary>
    private static char KeyToReadChar(ConsoleKeyInfo k) => k.Key switch
    {
        ConsoleKey.Enter      => '\n',
        ConsoleKey.UpArrow    => (char)129,   // ZSCII cursor keys 129-132, function keys 133-144 (spec 3.8)
        ConsoleKey.DownArrow  => (char)130,
        ConsoleKey.LeftArrow  => (char)131,
        ConsoleKey.RightArrow => (char)132,
        >= ConsoleKey.F1 and <= ConsoleKey.F12 => (char)(133 + (k.Key - ConsoleKey.F1)),
        ConsoleKey.Backspace  => '\b',
        ConsoleKey.Escape     => (char)27,
        _                     => k.KeyChar,
    };

    // Cells kept free beside/below the lower window (TADS banners): it wraps between them and scrolls above the bottom ones.
    private int _marginLeft, _marginRight, _marginBottom;

    // Glk margin pictures: columns left/right and lines still taken beside a picture that text flows around
    private int _flowLeft, _flowRight, _flowRows;
    private int LeftEdge => _marginLeft + _flowLeft;
    private int RightEdge => _marginRight + _flowRight;

    /// <summary>A picture beside the text (Glk image alignment margin left/right): Sixel at the margin, the text wraps next to it
    /// for as many lines as the picture is tall. False = not possible here (no Sixel); the caller shows it as a block.</summary>
    public bool PrintFlowPicture(byte[] data, bool right)
    {
        if (!CellPictures || Console.IsOutputRedirected || _activeWindow != 0) return false;
        if (Skald.Sound.ImageDecoder.Decode(data) is not { } img) return false;
        FlushWordBuffer();
        FlowBreak();                                                          // a second picture ends the flow of the first
        if (_column > 0) PrintLine();
        // shortcut: cell size 10x20 px; at most a third of the text width and of the screen height
        img = Skald.Sound.ImageDecoder.Fit(img, Math.Max(6, GetEffectiveWidth() / 3) * 10, Math.Max(3, ScreenHeight / 3) * 20 - 2);
        int cols = (img.Width + 9) / 10, rows = (img.Height + 19) / 20;
        MakeRoom(rows);
        try { Console.CursorLeft = right ? ScreenWidth - RightEdge - cols : LeftEdge; } catch { }
        Console.Write("\u001b7" + SixelEncoder.Encode(img) + "\u001b8");      // save/restore the text cursor
        if (right) _flowRight = cols + 1; else _flowLeft = cols + 1;
        _flowRows = rows;
        try { Console.CursorLeft = LeftEdge; } catch { }
        _column = 0;
        return true;
    }

    /// <summary>Glk flow break: the text continues below the floating picture.</summary>
    public void FlowBreak()
    {
        FlushWordBuffer();
        if (_flowRows == 0) return;
        if (_column > 0) PrintLine();
        while (_flowRows > 0) PrintLine();
    }

    // Glk: the game prints typed commands itself, so the typed line is removed when it is finished
    private bool _echoInput = true;
    public void SetInputEcho(bool on) => _echoInput = on;
    public bool MarginsKeepWrittenText => true;

    public bool SetTextMargins(int left, int right, int bottom)
    {
        if (Console.IsOutputRedirected || !ZWindows) return false;
        if (IoTrace.Enabled) IoTrace.Log($"SetTextMargins L={left} R={right} B={bottom}");
        (_marginLeft, _marginRight, _marginBottom) = (Math.Max(0, left), Math.Max(0, right), Math.Max(0, bottom));
        ApplyScrollRegion();
        if (_activeWindow == 0) try { if (Console.CursorLeft < _marginLeft) Console.CursorLeft = _marginLeft; } catch { }
        return true;
    }

    private bool _cursorHidden;
    private void SetCursorVisible(bool visible)
    {
        if (_cursorHidden != visible || Console.IsOutputRedirected) return;
        _cursorHidden = !visible;
        Console.Write(visible ? "\x1b[?25h" : "\x1b[?25l");
    }

    /// <summary>Banner cells in ONE console write (TADS): cursor moves and SGR inline instead of
    /// one tracked write per word, which queried the cursor position several times each.</summary>
    public void DrawScreenRows(IReadOnlyList<ScreenRow> rows)
    {
        FlushWordBuffer();
        var sb = new System.Text.StringBuilder();
        var ansi = !Console.IsOutputRedirected;
        var (defFg, defBg) = GetEffectiveThemeColors();
        foreach (var row in rows)
        {
            if (ansi) sb.Append($"\x1b[{row.Row + (ZWindows ? 0 : 1)};{row.Col}H");
            foreach (var r in row.Runs)
            {
                if (ansi)
                {
                    sb.Append("\x1b[0");
                    if ((r.Style & TextStyle.Bold) != 0) sb.Append(";1");
                    if ((r.Style & TextStyle.Italic) != 0) sb.Append(";3");
                    if ((r.Style & TextStyle.Reverse) != 0) sb.Append(";7");
                    if (SupportsColor)
                    {
                        sb.Append(";38;2;").Append(Rgb(r.Fg.Index > 1 || r.Fg.Hex != null ? r.Fg.ToCss() : defFg));
                        sb.Append(";48;2;").Append(Rgb(r.Bg.Index > 1 || r.Bg.Hex != null ? r.Bg.ToCss() : defBg));
                    }
                    sb.Append('m');
                }
                sb.Append(r.Text);
            }
            if (!ansi) sb.Append('\n');
        }
        if (ansi) sb.Append("\x1b[0m");
        Console.Write(sb.ToString());
        _column = 0;
    }

    /// <summary>Sixel output is available (TADS banner pictures beside the text).</summary>
    public bool CellPictures { get; set; }

    /// <summary>Line breaks written in the text so far: tells how far the screen scrolled since a picture.</summary>
    public int LineBreaks { get; private set; }

    /// <summary>[MORE] once a screenful was written since the last input, like Frotz (V3-5/V8 and Magnetic; V6 pages through GraphicMachine).</summary>
    public bool PageOutput { get; set; }
    private int _pageLines;
    private int PageRows => Math.Max(2, ScreenHeight - LowerTop - 1);
    // automation injects real keys: a [MORE] would swallow the first character of the next command
    private static bool Automation => Environment.GetEnvironmentVariable("SKALD_AUTOMATION_PORT") is not null;

    /// <summary>
    /// Room for <paramref name="rows"/> rows below the cursor (inline picture), cleared in the theme background: lines the
    /// terminal scrolls in keep the current SGR colours, which Spectre markup resets to the (in Windows Terminal translucent) default.
    /// Pages with [MORE] first if the room would push unread text off the screen; the cursor stays where it was.
    /// </summary>
    public void MakeRoom(int rows)
    {
        if (PageOutput && _pageLines > 0 && _pageLines + rows >= PageRows) { _pageLines = 0; if (!Automation) MorePrompt(); }
        if (PageOutput) _pageLines += rows;
        Console.Out.Write(BgSgr() + string.Concat(Enumerable.Repeat("\x1b[K\n", rows)) + $"\x1b[K\x1b[{rows}A");
    }

    /// <summary>Called about every 5 ms while waiting for a key (false) and once when one arrived (true), on the reading thread.</summary>
    public Action<bool>? KeyWait { get; set; }
    private readonly Dictionary<string, string> _cellSixels = [];

    public void DrawCellPicture(int row, int col, int cols, int rows, byte[] data, string name)
    {
        if (!CellPictures || rows < 2) return;
        var key = $"{name}|{cols}|{rows}";
        if (!_cellSixels.TryGetValue(key, out var sixel))
        {
            if (Skald.Sound.ImageDecoder.Decode(data) is not { } img) return;
            // Windows Terminal maps sixel to 10x20 px per cell; one row less, so the cursor after the image never scrolls the region.
            // Shrunk to the banner's height (a terminal is far less tall than QTads' window, Cain's gutter lost its lower half),
            // then cut off at the banner's width like HTML TADS
            var h = (rows - 1) * 20;
            sixel = SixelEncoder.Encode(Skald.Sound.ImageDecoder.Crop(Skald.Sound.ImageDecoder.Fit(img, int.MaxValue, h), cols * 10, h));
            if (_cellSixels.Count > 8) _cellSixels.Clear();
            _cellSixels[key] = sixel;
        }
        FlushWordBuffer();
        Console.Write($"\u001b7\u001b[{row + (ZWindows ? 0 : 1)};{col}H{sixel}\u001b8");   // save/restore the text cursor (\u: "\x1b7" would be U+01B7)
    }

    private static string Rgb(string css)
    {
        var h = css.TrimStart('#');
        if (h.Length != 6) return "192;192;192";
        var v = Convert.ToInt32(h, 16);
        return $"{v >> 16};{(v >> 8) & 255};{v & 255}";
    }

    public async Task<Result<char>> ReadCharAsync(
        int timeoutMs = 0, CancellationToken ct = default)
    {
        FlushWordBuffer();
        BeforeBlockingRead();
        SetCursorVisible(false);   // single keys only: no text is typed, so no blinking cursor (shown again by ReadLineAsync / game end)
        _pageLines = 0;
        char key;
        if (timeoutMs > 0)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            try   { key = await Task.Run(() => KeyToReadChar(ReadKeyCancellable(cts.Token)), cts.Token); }
            catch (OperationCanceledException) { return Result<char>.Ok('\0'); }
        }
        else
        {
            key = await Task.Run(() => KeyToReadChar(ReadKeyCancellable(ct)), ct);
        }
        if (key >= ' ' || key == '\n') _transcript?.Write(key);   // control codes (cursor/function keys, escape) are not text
        _commandRecord?.Write(key);
        return Result<char>.Ok(key);
    }
}
