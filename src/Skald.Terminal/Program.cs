using System.Net;
using System.Net.Sockets;
using Skald.Config;
using Skald.Localization;
using Skald.Terminal;
using Skald.Web;
using Spectre.Console;

// MSI uninstall hook: ask whether to delete games/saves/settings (must run before any relaunch).
if (args.Contains("--uninstall-cleanup")) { UninstallCleanup.Run(); return; }

// -h / --help: print usage and exit (before any relaunch, so the text stays in the calling console).
if (args.Any(a => a is "-h" or "--help" or "-?" or "/?"))
{
    Console.WriteLine("""
        Skald Interactive Fiction Interpreter (Z-Machine Standard 1.1 V3-V6/V8, Magnetic Scrolls)

        Usage: Skald [options]

        Options:
          --story <file>      Terminal mode: start a story directly, skipping the menu
                              (file name inside the GAME folder, or a path)
          --web               Run the web interface instead of the terminal UI
          --port <number>     Web server port (default 5000; a free port is used if it is busy)
          --lang <code>       UI language: en, de (default: system language)
          --theme <name>      default, dark, infocom, amber, green, paper, solarized
          --graphics <mode>   Terminal picture rendering: auto, sixel, halfBlock
          --scaler <name>     Pixel-art picture scaler (terminal and web):
                              off, scale2x, mmpx, scalefx, depixel, hqx, xbrz
          --no-restart        Do not relaunch in Windows Terminal when Sixel is unavailable
          -h, --help, -?      Show this help

        CLI options override config.json for this run only.
        """);
    return;
}
// Not in a Sixel-capable terminal (e.g. started by double click -> conhost): restart in Windows Terminal if available.
if (TerminalRelauncher.TryRelaunchInSixelTerminal(args)) return;

// UTF-8 before Spectre/any game output: the OEM code page (850/437) has no ▕▏ bars or ↑↓←→ arrows (Beyond Zork font 3) -> '?'
try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }

// ── Parse arguments ───────────────────────────────────────────────────────────
bool   webMode = args.Contains("--web");
int    port    = 5000;
string? lang   = null;
string? theme  = null;
string? graphicsMode = null;
string? storyFile = null;
string? scaler = null;

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--port"     && i + 1 < args.Length && int.TryParse(args[i + 1], out var p)) { port = p; i++; }
    if (args[i] == "--lang"     && i + 1 < args.Length) { lang  = args[i + 1]; i++; }
    if (args[i] == "--theme"    && i + 1 < args.Length) { theme = args[i + 1]; i++; }
    if (args[i] == "--graphics" && i + 1 < args.Length) { graphicsMode = args[i + 1]; i++; }
    if (args[i] == "--scaler"   && i + 1 < args.Length) { scaler = args[i + 1]; i++; }   // off|scale2x|mmpx|scalefx|depixel|hqx|xbrz
    if (args[i] == "--story"    && i + 1 < args.Length) { storyFile = args[i + 1]; i++; }
}

// ── Bootstrap services ────────────────────────────────────────────────────────
var dirs      = new AppDirectoryService();
var config    = ConfigLoader.Load(dirs.DataPath);
// Use LocaleDetector so "system default" actually resolves the OS language
// rather than falling back to "en" unconditionally.
var locale    = new LocaleDetector().Detect(lang ?? config.Language);
var localizer = ResxLocalizer.Create(locale);

// Apply CLI overrides (--lang, --theme and --graphics take precedence over config.json)
if (lang  is not null) config.Language = lang;
if (theme is not null) config.Theme    = theme;
if (graphicsMode is not null &&
    Enum.TryParse<GraphicsMode>(graphicsMode, ignoreCase: true, out var gm))
    config.Graphics.Mode = gm;
if (scaler is not null) config.Graphics.Scaler = Skald.Sound.PictureScaler.Normalize(scaler);

// ── Banner ────────────────────────────────────────────────────────────────────
// Apply theme before any output so the banner already uses the right colours.
if (!Console.IsOutputRedirected)
{
    var (themeFg, themeBg) = TerminalApp.GetThemeColors(config.Theme);
    TerminalApp.ApplyThemeAnsi(themeFg, themeBg, explicitBg: false);
}
TerminalApp.WriteLogo(config);

// ── Web mode ──────────────────────────────────────────────────────────────────
if (webMode)
{
    AnsiConsole.MarkupLine($"[grey]  {localizer.T("App.Version", TerminalApp.Version)}[/]");
    AnsiConsole.MarkupLine($"[grey]  {Markup.Escape(localizer.T("App.Standard"))}[/]");   // same lines as the terminal menu
    AnsiConsole.WriteLine();

    // SKALD_WEB_BIND=127.0.0.1: listen on loopback only (tests; no Windows firewall prompt). Default: all interfaces (LAN).
    var bind = IPAddress.TryParse(Environment.GetEnvironmentVariable("SKALD_WEB_BIND"), out var b) ? b : IPAddress.Any;
    port = FindFreePort(bind, port);

    var builder = WebApplication.CreateBuilder(
        new WebApplicationOptions { Args = args });
    builder.WebHost.UseUrls(bind.AddressFamily == AddressFamily.InterNetworkV6 ? $"http://[{bind}]:{port}" : $"http://{bind}:{port}");
    // Ctrl+C should stop quickly even with open WebSocket game sessions.
    // Kestrel's default ShutdownTimeout (30s) otherwise waits for graceful
    // close before forcing the abort.
    // NOTE: ConfigureHostOptions takes Action<HostBuilderContext, HostOptions> --
    // a single-parameter lambda does not match and fails to compile.
    builder.Host.ConfigureHostOptions((_, o) => o.ShutdownTimeout = TimeSpan.FromSeconds(2));

    var opts = new WebSocketHandlerOptions
    {
        GameDirectory   = dirs.GamePath,
        SaveDirectory   = dirs.SavePath,
        AllowGameColors = config.AllowGameColors,
        Scaler          = config.Graphics.Scaler,
        SoundVolume     = config.Sound.Volume,
        Localizer       = localizer,
    };

    builder.Services.AddSingleton(opts);
    builder.Services.AddSingleton<WebSocketHandler>();
    builder.Services.ConfigureHttpJsonOptions(o =>
        o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));

    var webApp = builder.Build();
    webApp.UseWebSockets();

    // SKALD_WEB_TIMEOUT=<seconds>: stop by itself (tests/scripts), so a server whose starter crashed does not linger.
    if (int.TryParse(Environment.GetEnvironmentVariable("SKALD_WEB_TIMEOUT"), out var webTimeout) && webTimeout > 0)
        _ = Task.Delay(TimeSpan.FromSeconds(webTimeout)).ContinueWith(_ => webApp.Lifetime.StopApplication());

    // Every dynamic response (HTML client, JSON endpoints) must never be cached
    // by the browser — otherwise a server update (new translations, new client
    // features, bugfixes) silently keeps showing the OLD cached page/script
    // with no visible error, which looks exactly like a regression.
    webApp.Use(async (context, next) =>
    {
        // String indexer is always available on IHeaderDictionary and avoids
        // any doubt about typed-property overloads across ASP.NET Core versions.
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        context.Response.Headers["Pragma"]        = "no-cache";
        context.Response.Headers["Expires"]       = "0";
        await next();
    });

    // Print banner only after successful bind
    webApp.Lifetime.ApplicationStarted.Register(() =>
    {
        AnsiConsole.MarkupLine($"[grey]Web mode \u2014 http://localhost:{port}/play[/]");
        foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName())
            .Where(a => bind.Equals(IPAddress.Any) && a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)))
            AnsiConsole.MarkupLine($"[grey]             http://{ip}:{port}/play  (LAN)[/]");
        AnsiConsole.MarkupLine($"[grey]Games:   {dirs.GamePath}[/]");
        AnsiConsole.MarkupLine($"[grey]Press Ctrl+C to stop.[/]");
        AnsiConsole.WriteLine();
    });

    // ── Endpoints ─────────────────────────────────────────────────────────
    webApp.MapGet("/", () => Results.Redirect("/play"));

    webApp.MapGet("/strings", (string? lang) =>
    {
        // Allow the web client to request a specific language via ?lang=de.
        // Falls back to the server's configured language.
        var loc = lang is not null
            ? ResxLocalizer.Create(new LocaleDetector().Detect(lang))
            : localizer;
        var s = new StringsResponse(
            Play:          loc.T("Menu.LoadGame"),
            Save:          loc.T("Menu.SaveGame"),
            Load:          loc.T("Dialog.SelectSaveFile"),
            Restart:       loc.T("Menu.Restart"),
            Settings:      loc.T("Menu.Settings"),
            About:         loc.T("Menu.About"),
            SelectGame:    loc.T("Dialog.SelectStoryFile"),
            StartGame:     loc.T("Menu.LoadGame"),
            NoGamesFound:  loc.T("Game.NoStoriesFound", "GAME"),
            Ready:         loc.T("App.Standard"),
            SaveTitle:     loc.T("Menu.SaveGame"),
            LoadTitle:     loc.T("Dialog.SelectSaveFile"),
            SettingsTitle: loc.T("Settings.Header"),
            AboutTitle:    loc.T("Menu.About"),
            CloseBtn:      loc.T("Dialog.Close"),
            CancelBtn:     loc.T("Dialog.Cancel"),
            SaveBtn:       loc.T("Menu.SaveGame"),
            LoadBtn:       loc.T("Menu.LoadGame"),
            FontSize:      loc.T("Settings.FontSize"),
            Font:          loc.T("Settings.Font"),
            LineHeight:    loc.T("Settings.LineHeight"),
            Theme:         loc.T("Settings.ColTheme"),
            Language:      loc.T("Settings.ColLanguage"),
            LangSystem:    loc.T("Settings.LangSystem"),
            Scaler:        loc.T("Settings.ColScaler"),
            ScalerDefault: loc.T("Settings.ScalerDefault"),
            CenterPictures: loc.T("Settings.ColCenterPictures"),
            FontRestart:   loc.T("Settings.FontRestart"),
            SlotName:      loc.T("Dialog.SlotName"),
            ExistingSlots: loc.T("Dialog.SaveChooseSlot"),
            NoSavesFound:  loc.T("Dialog.NoSaveFiles"),
            Loading:       loc.T("Game.Loading", "{0}"),
            Disconnected:  loc.T("Web.Disconnected"),
            ConnectionClosed: loc.T("Web.ConnectionClosed"),
            GameOver:      loc.T("Web.GameOver"),
            GameOverSelect: loc.T("Web.GameOverSelect"),
            WsError:       loc.T("Web.WsError"),
            GamesLoadError: loc.T("Web.GamesLoadError"),
            GameLibrary:   loc.T("Web.GameLibrary"),
            WebUiOpened:   loc.T("Web.WebUiOpened"),
            OpenGameFolder: loc.T("Game.OpenGameFolder").Trim('[', ']'),
            OpenGameFolderLocalOnly: loc.T("Web.OpenGameFolderLocalOnly"),
            ExtractImages: loc.T("Extract.Button"),
            ExtractBusy:   loc.T("Extract.Busy"));
        return Results.Json(s, AppJsonContext.Default.StringsResponse);
    });

    webApp.MapGet("/about", () =>
    {
        var ver = TerminalApp.Version;   // entry assembly carries <Version> (Skald.Web has none -> 1.0.0)
        // Use the same localizer as the terminal UI so all About texts are
        // identical and maintained in a single place (Strings.resx / Strings.de.resx).
        var about = new AboutResponse(
            Name:        "Skald",
            Version:     localizer.T("App.Version", ver),
            Standard:    localizer.T("App.Standard"),
            Description: localizer.T("About.NameExplain"));
        return Results.Json(about, AppJsonContext.Default.AboutResponse);
    });

    webApp.MapGet("/play", () => Results.Content(ClientHtml.Page, "text/html; charset=utf-8"));
    webApp.MapGet("/banner.png",  () => Results.Bytes(WebAssets.Banner,  "image/png"));
    webApp.MapGet("/banner_animated.png", () => Results.Bytes(WebAssets.BannerAnimated, "image/png"));
    webApp.MapGet("/favicon.png",() => Results.Bytes(WebAssets.Favicon, "image/png"));
    webApp.MapGet("/icon.png",    () => Results.Bytes(WebAssets.Icon,    "image/png"));
// Debug helpers for canvas (V6) comparisons — only active when SKALD_WEBGFX_DEBUG=<output dir> is set.
if (Environment.GetEnvironmentVariable("SKALD_WEBGFX_DEBUG") is { Length: > 0 } gfxDbgDir)
{
    Directory.CreateDirectory(gfxDbgDir);
    webApp.MapPost("/gfx-shot", async (HttpRequest r, string? name) =>
    {
        using var ms = new MemoryStream();
        await r.Body.CopyToAsync(ms);
        await File.WriteAllBytesAsync(Path.Combine(gfxDbgDir, Path.GetFileName(name ?? "latest") + ".png"), ms.ToArray());
        return Results.Ok();
    });
    webApp.MapPost("/gfx-cmd", async (HttpRequest r) =>
    {
        using var sr = new StreamReader(r.Body);
        Skald.Web.WebSocketHandler.CurrentIo?.FeedInput((await sr.ReadToEndAsync()).TrimEnd('\r', '\n'));
        return Results.Ok();
    });
}

    // Title picture of a game: <id>.png next to the story file (id may contain subfolders, must stay inside GAME)
    webApp.MapGet("/cover", (string game) =>
    {
        var png = GameLibrary.ResolveCompanion(dirs.GamePath, game, ".png");
        if (png is not null) return Results.File(png, "image/png");
        // Blorb cover (Inform 7 .gblorb/.zblorb carry their title picture in the Fspc chunk)
        var story = GameLibrary.ResolveStory(dirs.GamePath, game);
        return story is not null && Skald.Sound.BlorbResourceMap.ReadCover(story) is { } cover
            ? Results.File(cover, cover[0] == 0x89 ? "image/png" : "image/jpeg") : Results.NotFound();
    });

    // Title and details of a game read from its story file (Magnetic: header table, Z-Machine: release/serial); 404 when unknown
    webApp.MapGet("/gameinfo", (string game) =>
    {
        var story = GameLibrary.ResolveStory(dirs.GamePath, game);
        var info  = story is null ? null : TerminalApp.GameInfo(story, Skald.Sound.BlorbResourceMap.ReadStoryFile(story));
        return info is null ? Results.NotFound() : Results.Ok(new { title = info.Title, details = info.Details });
    });

    // Opens GAME in the file manager of the machine the server runs on: only for a browser on that machine
    webApp.MapPost("/open-game-folder", (HttpContext c) =>
    {
        if (c.Connection.RemoteIpAddress is not { } ip || !System.Net.IPAddress.IsLoopback(ip)) return Results.StatusCode(403);
        TerminalApp.OpenFolder(dirs.GamePath);
        return Results.Ok();
    });

    // unpack disk images and archives in GAME (writes there: only from the server machine); the report as plain text
    webApp.MapPost("/extract-images", (HttpContext c) =>
    {
        if (c.Connection.RemoteIpAddress is not { } ip || !System.Net.IPAddress.IsLoopback(ip)) return Results.StatusCode(403);
        var lines = ImageExtractor.ReportLines(ImageExtractor.Run(dirs.GamePath), localizer, dirs.GamePath);
        return Results.Text(string.Join('\n', lines.Select(l => l.Text)), "text/plain; charset=utf-8");
    });

    webApp.MapGet("/games", () =>
    {
        if (config.AutoExtractImages) ImageExtractor.Run(dirs.GamePath, onlyNew: true);   // new disk images first (setting, off by default)
        return Results.Ok(GameLibrary.FindGameIds(dirs.GamePath));   // id = path below GAME without extension (subfolders allowed)
    });

    // All saved games (Quetzal .qzl, Magnetic Scrolls .msav, TADS 3 .t3sav, Level 9 .l9sav, Scott Adams .scsav): [{game, slot, file, saved}], newest first
    webApp.MapGet("/saves", () =>
    {
        // game names may hold '_' themselves (1_baton): the longest known name the file starts with is the game
        var games = GameLibrary.FindStoryFiles(dirs.GamePath).Select(f => Path.GetFileNameWithoutExtension(f)!).OrderByDescending(n => n.Length).ToList();
        return Results.Ok(
        (Directory.Exists(dirs.SavePath) ? new DirectoryInfo(dirs.SavePath).GetFiles() : [])
            .Where(f => f.Extension is ".qzl" or ".msav" or ".t3sav" or ".l9sav" or ".glksav" or ".hugosav" or ".scsav" && f.Name.Contains('_'))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => { var stem = Path.GetFileNameWithoutExtension(f.Name);
                           var i = games.FirstOrDefault(g => stem.StartsWith(g + "_", StringComparison.OrdinalIgnoreCase))?.Length ?? stem.IndexOf('_');
                           return new { game = stem[..i], slot = stem[(i + 1)..], file = f.Name, saved = f.LastWriteTimeUtc }; }));
    });

    // Slots of one game; the id may contain subfolders (saves use the plain game name)
    webApp.MapGet("/saves/{**gameId}", (string gameId) =>
    {
        gameId = Path.GetFileName(gameId);
        if (!Directory.Exists(dirs.SavePath) || gameId.Length == 0)
            return Results.Ok(Array.Empty<string>());

        var prefix = $"{gameId}_";
        var slots  = Directory
            .GetFiles(dirs.SavePath, $"{gameId}_*.*")
            .Where(f => Path.GetExtension(f) is ".qzl" or ".msav" or ".t3sav" or ".l9sav" or ".glksav" or ".hugosav" or ".scsav")
            .Select(f =>
            {
                var stem = Path.GetFileNameWithoutExtension(f);
                return stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    ? stem[prefix.Length..] : stem;
            })
            .OrderByDescending(n => n)
            .ToArray();
        return Results.Ok(slots);
    });

    webApp.MapGet("/ws", async context =>
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        var ws      = await context.WebSockets.AcceptWebSocketAsync();
        var handler = context.RequestServices.GetRequiredService<WebSocketHandler>();
        await handler.HandleAsync(ws, context.RequestAborted);
    });

    try
    {
        await webApp.RunAsync();
    }
    catch (IOException ex) when (ex.Message.Contains("address already in use") ||
                                  ex.Message.Contains("already in use"))
    {
        AnsiConsole.MarkupLine($"[red]Port {port} is already in use. Try --port <number>.[/]");
    }
    return;
}

// ── Helpers ───────────────────────────────────────────────────────────────────
static int FindFreePort(IPAddress bind, int preferred)
{
    try
    {
        using var probe = new TcpListener(bind, preferred);
        probe.Start(); probe.Stop();
        return preferred;
    }
    catch
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var free = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return free;
    }
}

// ── Terminal mode (default) ───────────────────────────────────────────────────
// Diagnostic-only: starts a local TCP automation listener IF AND ONLY IF
// SKALD_AUTOMATION_PORT is set in the environment. No-op otherwise. See
// AutomationSocket.cs for rationale (bypasses GUI-automation focus issues).
Skald.Terminal.AutomationSocket.StartIfConfigured();

var termApp = new TerminalApp(dirs, config, localizer, storyFile);
await termApp.RunAsync();
