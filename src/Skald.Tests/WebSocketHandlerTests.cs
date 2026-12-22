using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Skald.Config;
using Skald.Web;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Web protocol end to end: WebSocketHandler + WebSocketIO over a real WebSocket (loopback TCP, no HTTP server).
/// Plays the client side like the browser: load, input, dialogs (Skald save/load buttons), restart.
/// Game-dependent tests skip when GAME is missing.
/// </summary>
public sealed class WebSocketHandlerTests : IDisposable
{
    private readonly string _saveDir = Path.Combine(Path.GetTempPath(), "skald-web-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true); }

    private static string? GameDir() =>
        StarcrossWalkthroughTests.Find("Starcross.z3") is { } p ? Path.GetDirectoryName(p) : null;

    /// <summary>Browser side of one web session.</summary>
    private sealed class Client : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly TcpClient _tcp;
        private readonly WebSocket _ws;
        private readonly Task _handler;
        public Task Handler => _handler;
        public Task Close() => _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "tab closed", CancellationToken.None);
        public readonly StringBuilder Text = new();
        public readonly List<string> Types = [];

        private Client(TcpListener l, TcpClient tcp, WebSocket ws, Task handler) { _listener = l; _tcp = tcp; _ws = ws; _handler = handler; }

        public static async Task<Client> Load(WebSocketHandlerOptions opts, string game)
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)l.LocalEndpoint).Port);
            var serverSide = await l.AcceptTcpClientAsync();
            var serverWs = WebSocket.CreateFromStream(serverSide.GetStream(), isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
            var clientWs = WebSocket.CreateFromStream(tcp.GetStream(), isServer: false, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
            var handler = Task.Run(() => new WebSocketHandler(opts).HandleAsync(serverWs, CancellationToken.None));
            var c = new Client(l, tcp, clientWs, handler);
            await c.Send(new { type = "command", action = "load", argument = game });
            return c;
        }

        public Task Send(object msg) =>
            _ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)), WebSocketMessageType.Text, true, CancellationToken.None);

        /// <summary>Reads server messages (collecting game text) until one of the given type arrives.</summary>
        public async Task<JsonElement> Until(string type, int timeoutMs = 30000)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            var buf = new byte[1 << 16];
            var ms = new MemoryStream();
            while (true)
            {
                var r = await _ws.ReceiveAsync(buf, cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) throw new Xunit.Sdk.XunitException($"closed while waiting for '{type}'; text: {Text}");
                ms.Write(buf, 0, r.Count);
                if (!r.EndOfMessage) continue;
                var root = JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
                ms.SetLength(0);
                var t = root.GetProperty("type").GetString()!;
                Types.Add(t);
                if (t == "game-output") Text.Append(root.GetProperty("text").GetString());
                if (t == type) return root;
            }
        }

        public async ValueTask DisposeAsync()
        {
            try { await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "test done", CancellationToken.None); } catch { }
            await Task.WhenAny(_handler, Task.Delay(5000));
            _ws.Dispose(); _tcp.Dispose(); _listener.Stop();
        }
    }

    private WebSocketHandlerOptions Opts(string gameDir) => new() { GameDirectory = gameDir, SaveDirectory = _saveDir };

    [Fact]
    public async Task Web_UnknownGame_SendsError()
    {
        await using var c = await Client.Load(Opts(Path.GetTempPath()), "no-such-game-" + Guid.NewGuid().ToString("N"));
        var err = await c.Until("error");
        Assert.False(string.IsNullOrEmpty(err.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task Web_PathOutsideGameDir_IsRejected()
    {
        await using var c = await Client.Load(Opts(Path.Combine(Path.GetTempPath(), "skald-nogame")), "../../Windows/win");
        await c.Until("error");
    }

    [Fact]
    public async Task Web_TextGame_InputSaveRestoreRestart()
    {
        if (GameDir() is not { } dir) return;   // GAME missing (fresh clone/CI)
        await using var c = await Client.Load(Opts(dir), "Starcross");
        var req = await c.Until("input-request");
        Assert.Equal("line", req.GetProperty("mode").GetString());
        Assert.Contains("STARCROSS", c.Text.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("status-line", c.Types);

        c.Text.Clear();
        await c.Send(new { type = "input", value = "inventory" });
        await c.Until("input-request");
        Assert.Contains("empty handed", c.Text.ToString(), StringComparison.OrdinalIgnoreCase);   // the client echoes input, the server sends only the answer

        // Skald "Save" button = typed SAVE -> slot dialog
        await c.Send(new { type = "input", value = "save" });
        var dlg = await c.Until("dialog-request");
        Assert.Equal("save", dlg.GetProperty("kind").GetString());
        await c.Send(new { type = "dialog-response", path = "webtest" });
        await c.Until("input-request");
        Assert.True(File.Exists(Path.Combine(_saveDir, "Starcross_webtest.qzl")));

        await c.Send(new { type = "input", value = "restore" });
        dlg = await c.Until("dialog-request");
        Assert.Equal("restore", dlg.GetProperty("kind").GetString());
        Assert.Contains("webtest", dlg.GetProperty("slots").EnumerateArray().Select(s => s.GetString()));
        await c.Send(new { type = "dialog-response", path = "webtest" });
        await c.Until("input-request");

        c.Text.Clear();
        await c.Send(new { type = "command", action = "restart" });
        await c.Until("input-request");   // the unblocked read sends nothing; this is the restarted game's prompt
        Assert.Contains("STARCROSS", c.Text.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>TADS restarts through its library: the restart button types the game's RESTART command (with its own question).</summary>
    [Fact]
    public async Task Web_Tads_RestartButtonUsesTheGamesRestart()
    {
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "TADS", "Return to Ditch Day", "ditch3.t3"))) return;
        await using var c = await Client.Load(Opts(dir), "TADS/Return to Ditch Day/ditch3");
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "" });   // Enter starts the game
        await c.Until("input-request");
        c.Text.Clear();
        await c.Send(new { type = "command", action = "restart" });
        await c.Until("input-request");
        var question = c.Text.ToString();
        Assert.True(question.Contains("start over", StringComparison.OrdinalIgnoreCase), question);   // the game's question
        c.Text.Clear();
        await c.Send(new { type = "input", value = "y" });
        await c.Until("input-request");
        Assert.True(c.Text.ToString().Contains("by Michael J. Roberts"), c.Text.ToString());   // the game starts again (title block)
    }

    [Fact]
    public async Task Web_Magnetic_SaveButtonConfirmsAndRestores()
    {
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "MagneticScrolls", "pawnall", "pawn.mag"))) return;
        await using var c = await Client.Load(Opts(dir), "MagneticScrolls/pawnall/pawn");
        await c.Until("input-request");
        Assert.Contains("picture", c.Types);

        await c.Send(new { type = "input", value = "save" });
        Assert.Equal("save", (await c.Until("dialog-request")).GetProperty("kind").GetString());
        c.Text.Clear();
        await c.Send(new { type = "dialog-response", path = "webbtn" });
        await c.Until("input-request");               // no second prompt: the "(y/n)" was answered by the dialog
        Assert.Contains("(y/n)? y", c.Text.ToString());
        Assert.True(File.Exists(Path.Combine(_saveDir, "pawn_webbtn.msav")));

        await c.Send(new { type = "input", value = "restore" });
        var dlg = await c.Until("dialog-request");
        Assert.Equal(new[] { "webbtn" }, dlg.GetProperty("slots").EnumerateArray().Select(s => s.GetString()!).ToArray());
        await c.Send(new { type = "dialog-response", path = "webbtn" });
        await c.Until("input-request");
    }

    [Fact]
    public async Task Web_Magnetic_CancelledDialog_AnswersNo()
    {
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "MagneticScrolls", "pawnall", "pawn.mag"))) return;
        await using var c = await Client.Load(Opts(dir), "MagneticScrolls/pawnall/pawn");
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "save" });
        await c.Until("dialog-request");
        await c.Send(new { type = "dialog-response", path = (string?)null });
        await c.Until("input-request");
        Assert.False(Directory.Exists(_saveDir) && Directory.GetFiles(_saveDir).Length > 0);
    }

    [Fact]
    public async Task Web_Magnetic_TitleMusicPlaysAtTheStart()
    {
        // wonder.mp3 next to the story: title music like Magnetic.exe, sent before the first prompt on the music layer
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "MagneticScrolls", "wonderall", "wonder.mp3"))) return;
        await using var c = await Client.Load(Opts(dir), "MagneticScrolls/wonderall/wonder");
        var snd = await c.Until("sound");
        Assert.Equal(3001, snd.GetProperty("number").GetInt32());
        Assert.Equal("music", snd.GetProperty("layer").GetString());
        Assert.StartsWith("data:audio/mpeg;base64,", snd.GetProperty("src").GetString());
        Assert.DoesNotContain("input-request", c.Types);
    }

    [Theory]
    [InlineData("Starcross")]
    [InlineData("MagneticScrolls/pawnall/pawn")]
    public async Task Web_ClientDisconnect_EndsSession(string game)
    {
        // a closed browser tab must end the game thread, which waits for input at that moment
        if (GameDir() is not { } dir || GameLibrary.ResolveStory(dir, game) is null) return;
        await using var c = await Client.Load(Opts(dir), game);
        await c.Until("input-request");
        await c.Close();
        Assert.Same(c.Handler, await Task.WhenAny(c.Handler, Task.Delay(5000)));
    }

    [Fact]
    public async Task Web_ClientDisconnect_DuringDialog_EndsSession()
    {
        if (GameDir() is not { } dir) return;
        await using var c = await Client.Load(Opts(dir), "Starcross");
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "save" });
        await c.Until("dialog-request");
        await c.Close();
        Assert.Same(c.Handler, await Task.WhenAny(c.Handler, Task.Delay(5000)));
        Assert.False(Directory.Exists(_saveDir) && Directory.GetFiles(_saveDir).Length > 0);
    }

    [Fact]
    public async Task Web_BeyondZork_AttributeLabelsRightAligned()
    {
        // character setup "Create your own character": all attribute labels end in the same column (Endurance was shifted right)
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "BeyondZork.z5"))) return;
        await using var c = await Client.Load(Opts(dir), "BeyondZork");
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "begin" });
        JsonElement up = default;
        foreach (var key in new[] { "\n", "\n", "\u0082", "\u0082", "\u0082", "\n" })   // Enter x2, Down x3, Enter
        {
            await c.Until("input-request");
            await c.Send(new { type = "input", value = key });
        }
        while (true)
        {
            var m = await c.Until("upper-window");
            if (m.GetProperty("lines").EnumerateArray().Any(l => l.GetString()!.Contains("Endurance"))) { up = m; break; }
        }
        var lines = up.GetProperty("lines").EnumerateArray().Select(l => l.GetString()!).ToList();
        int End(string label) => lines.Single(l => l.Contains(label)).IndexOf(label) + label.Length;
        Assert.All(new[] { "Endurance", "Dexterity", "Intelligence", "Compassion", "Luck" }, l => Assert.Equal(End("Strength"), End(l)));
    }

    [Theory]
    [InlineData(255, 0.1961)]   // game volume 3 of 8 = -14.2 dB (Frotz)
    [InlineData(128, 0.0624)]   // user setting about half: another -10 dB
    public async Task Web_Sherlock_SoundPlaysInBrowser(int userVolume, double expected)
    {
        // "wait until 6": Big Ben's six chimes = sound 17, volume 3 of 8, 6 repeats; sent to the browser as WAV, not played on the server
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "Sherlock.z5"))) return;
        await using var c = await Client.Load(new WebSocketHandlerOptions { GameDirectory = dir, SaveDirectory = _saveDir, SoundVolume = userVolume }, "Sherlock");
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "\n" });   // title screen: any key
        await c.Until("input-request");
        await c.Send(new { type = "input", value = "wait until 6" });
        var snd = await c.Until("sound");
        Assert.Equal(17, snd.GetProperty("number").GetInt32());
        Assert.Equal(expected, snd.GetProperty("volume").GetDouble(), 3);
        Assert.Equal(6, snd.GetProperty("repeats").GetInt32());
        Assert.StartsWith("data:audio/wav;base64,UklGR", snd.GetProperty("src").GetString());   // "RIFF"
    }

    [Fact]
    public async Task Web_HugoGame_InputSaveRestore()
    {
        await using var c = await Client.Load(Opts(Path.Combine(AppContext.BaseDirectory, "Hugo")), "skaldtest");
        await c.Until("input-request");
        Assert.Contains("Skald test", c.Text.ToString());

        await c.Send(new { type = "input", value = "keep" });
        var dlg = await c.Until("dialog-request");
        Assert.Equal("save", dlg.GetProperty("kind").GetString());
        await c.Send(new { type = "dialog-response", path = "webtest" });
        await c.Until("input-request");
        Assert.True(File.Exists(Path.Combine(_saveDir, "skaldtest_webtest.hugosav")));

        c.Text.Clear();
        await c.Send(new { type = "input", value = "load" });
        dlg = await c.Until("dialog-request");
        Assert.Contains("webtest", dlg.GetProperty("slots").EnumerateArray().Select(s => s.GetString()));
        await c.Send(new { type = "dialog-response", path = "webtest" });
        await c.Until("input-request");
        Assert.Contains("Loaded.", c.Text.ToString());

        // a row in the main window (menus) reaches the client as a cursor position
        await c.Send(new { type = "input", value = "menu" });
        var cursor = await c.Until("main-cursor");
        Assert.Equal(2, cursor.GetProperty("row").GetInt32());
        Assert.Equal(4, cursor.GetProperty("col").GetInt32());
        await c.Until("input-request");

        // restart button: the game starts again instead of ending
        c.Text.Clear();
        await c.Send(new { type = "command", action = "restart" });
        while (!c.Text.ToString().Contains("Skald test")) await c.Until("input-request");
    }

    [Fact]
    public async Task Web_V6Game_SendsCanvasInit()
    {
        if (GameDir() is not { } dir || !File.Exists(Path.Combine(dir, "ZorkZero.z6"))) return;
        await using var c = await Client.Load(Opts(dir), "ZorkZero");
        var init = await c.Until("gfx-init");
        Assert.True(init.GetProperty("width").GetInt32() > 0);
        await c.Until("gfx");
    }
}
