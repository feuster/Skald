using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Skald.Localization;
using Skald.Classic;
using Skald.CPU;
using Skald.Graphic;
using Skald.Large;
using Skald.Persistence;
using Skald.Sound;

namespace Skald.Web;

public sealed class WebSocketHandler
{
    private readonly WebSocketHandlerOptions _opts;
    public WebSocketHandler(WebSocketHandlerOptions opts) => _opts = opts;

    /// <summary>The IO of the most recent session (debug endpoints only).</summary>
    public static WebSocketIO? CurrentIo { get; private set; }

    public async Task HandleAsync(WebSocket ws, CancellationToken ct)
    {
        await using var plainIo = new WebSocketIO(ws);
        await using var gfxIo   = new WebGraphicIO(ws);   // V6: canvas renderer
        WebSocketIO io = plainIo;
        io.ScreenWidth  = _opts.DefaultScreenWidth;
        io.ScreenHeight = _opts.DefaultScreenHeight;

        bool quitNormally = false;
        try
        {
            var loadCmd = await ReceiveCommandAsync(ws, ct);
            if (loadCmd?.Action != "load" || string.IsNullOrWhiteSpace(loadCmd.Argument))
            {
                await io.SendError(_opts.Localizer.T("Error.LoadFailed"), ct);
                return;
            }
            var gameId    = loadCmd.Argument;
            var storyPath = FindStoryFile(_opts.GameDirectory, gameId);
            if (storyPath is null) { await io.SendError(_opts.Localizer.T("Error.FileNotFound", gameId), ct); return; }
            gameId = Path.GetFileName(gameId);   // id may contain subfolders; saves use the plain game name

            var storyData = BlorbResourceMap.ReadStoryFile(storyPath);
            if (storyData.Length < 64) { await io.SendError(_opts.Localizer.T("Error.CorruptStoryFile"), ct); return; }

            if (Skald.Magnetic.MagneticMachine.IsMagneticStory(storyData))
            {
                CurrentIo = io;
                var mm = new Skald.Magnetic.MagneticMachine(io, storyPath, _opts.SaveDirectory);
                var mBoot = mm.Boot(storyData);
                if (!mBoot.IsOk) { await io.SendError(_opts.Localizer.T("Error.LoadFailed") + ": " + mBoot.Error, ct); return; }
                var mio = io;
                mm.OnSavePrompt    = slots => mio.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult();
                mm.OnRestorePrompt = slots => mio.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult();
                mm.OnPicture = pic => mio.SendMessage(new PictureMessage("data:image/bmp;base64," + Convert.ToBase64String(Skald.Magnetic.MagneticPictureExtensions.ToBmp(pic)))).GetAwaiter().GetResult();
                mm.OnAnimation = steps => mio.SendMessage(new AnimationMessage(steps.Select(s => "data:image/png;base64," + Convert.ToBase64String(Skald.Magnetic.MagneticPictureExtensions.ToPng(s))).ToArray())).GetAwaiter().GetResult();
                // the browser cannot play MIDI: rendered to WAV in the background, the game goes on meanwhile
                int musicGen = 0;
                mm.OnMusic = (midi, tempo) =>
                {
                    var gen = Interlocked.Increment(ref musicGen);
                    mio.SendSound(new SoundMessage(3000, null, 0, 0, true, "music"));
                    if (midi is null) return;
                    _ = Task.Run(() =>
                    {
                        var wav = MidiSynth.ToWav(midi, tempo);
                        if (gen == Volatile.Read(ref musicGen))
                            mio.SendMessage(new SoundMessage(3000, "data:audio/wav;base64," + Convert.ToBase64String(wav), SoundVolume.Of(8, _opts.SoundVolume), 1, false, "music")).GetAwaiter().GetResult();   // not SendSound: its flush belongs to the game thread
                    });
                };
                // title music <story>.mp3 like Magnetic.exe, played once from the start; the game's own music (same layer) replaces it
                var titleMp3 = Path.ChangeExtension(storyPath, ".mp3");
                if (File.Exists(titleMp3))
                    await io.SendMessage(new SoundMessage(3001, "data:audio/mpeg;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(titleMp3, ct)), SoundVolume.Of(8, _opts.SoundVolume), 1, false, "music"), ct);
                using var mCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var mLoop = Task.Run(() => RunLoop(mm, io, mCts.Token), mCts.Token);
                var mRecv = ReceiveLoop(ws, io, ct);
                await Task.WhenAny(mLoop, mRecv);
                mCts.Cancel();
                io.EndInput();   // client gone: release the game thread waiting for input
                try { quitNormally = await mLoop; } catch (OperationCanceledException) { }
                if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    if (quitNormally) try { await io.SendMessage(new GameEndedMessage(), CancellationToken.None); } catch { }
                    try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Game ended", CancellationToken.None); } catch { }
                }
                try { await mRecv; } catch { }
                return;
            }

            if (storyData[0] == 6 && !Skald.Level9.Level9Machine.IsLevel9File(storyPath)
                && !Skald.Hugo.HugoMachine.IsHugoFile(storyPath, storyData))
            {
                io = gfxIo;
                var bw = gameId.StartsWith("Arthur", StringComparison.OrdinalIgnoreCase) || gameId.StartsWith("Shogun", StringComparison.OrdinalIgnoreCase);
                // PictureGamma stays off: WinFrotz (Amiga) shows the raw palette
                gfxIo.WhiteIsGrey  = !bw;
                gfxIo.Scaler       = ResolveScaler(loadCmd.Scaler);
                gfxIo.SetFontPx(loadCmd.FontPx ?? WebGraphicIO.DefaultFontPx);   // client font-size setting
            }

            CurrentIo = io;
            var machine = CreateMachine(storyData, gameId, io, storyPath);
            if (machine is null) { await io.SendError(_opts.Localizer.T("Error.InvalidVersion", storyData[0]), ct); return; }
            _restartInGame = machine is Skald.Tads.TadsMachine or Skald.Glulx.GlulxMachine;

            var boot = machine.Boot(storyData);
            if (!boot.IsOk) { await io.SendError(_opts.Localizer.T("Error.LoadFailed") + ": " + boot.Error, ct); return; }

            // GraphicMachine.SetQuetzal requires _loop (initialised during Boot) -- wire after Boot.
            ConfigurePostBoot(machine, gameId, io);
            if (io is WebGraphicIO gio) await gio.SendInitAsync(ct);

            // gameCts cancels only the game loop -- NOT the WebSocket ReceiveAsync.
            // Cancelling ReceiveAsync via token aborts the WS in ASP.NET Core.
            using var gameCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

            var gameLoop = Task.Run(() => RunLoop(machine, io, gameCts.Token), gameCts.Token);
            var recvLoop = ReceiveLoop(ws, io, ct);

            await Task.WhenAny(gameLoop, recvLoop);
            gameCts.Cancel();
            io.EndInput();   // client gone: release the game thread waiting for input

            try   { quitNormally = await gameLoop; }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                try { await io.SendError(ex.Message, CancellationToken.None); } catch { }
            }

            // Send game-ended + half-close BEFORE awaiting recvLoop.
            // CloseOutputAsync sends the close frame without waiting for the client ACK;
            // recvLoop's ReceiveAsync will then return MessageType.Close naturally.
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                if (quitNormally)
                    try { await io.SendMessage(new GameEndedMessage(), CancellationToken.None); } catch { }
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Game ended", CancellationToken.None); } catch { }
            }

            try { await recvLoop; } catch { }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            try { await io.SendError(ex.Message, CancellationToken.None); } catch { }
        }
        finally
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None); } catch { }
        }
    }

    // ---- Machine factory --------------------------------------------------

    // Restart coordination: ReceiveLoop sets this flag and unblocks the pending
    // read; RunLoop checks it after each Step() and performs the actual restart
    // on the game-loop thread — avoiding the race condition that corrupts PC.
    private volatile bool _restartPending;

    // TADS runs the whole game in one Step (its library restarts itself): the restart button types the game's RESTART command,
    // like the save/restore buttons type SAVE/RESTORE
    private bool _restartInGame;

    /// <summary>
    /// Creates and pre-boot-configures the machine (IO + sound + ClassicMachine Quetzal).
    /// GraphicMachine Quetzal is wired after Boot() in ConfigurePostBoot().
    /// Returns null for unsupported versions.
    /// </summary>
    private MachinePluginBase? CreateMachine(byte[] storyData, string gameId, WebSocketIO io, string storyPath)
    {
        if (Skald.Hugo.HugoMachine.IsHugoFile(storyPath, storyData))
        {
            Dictionary<string, int> sounds = [];
            io.MainCursor = true;
            return new Skald.Hugo.HugoMachine(io, storyPath, _opts.SaveDirectory)
            {
                OnSavePrompt    = slots => io.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult(),
                OnRestorePrompt = slots => io.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult(),
                OnPicture       = data => io.SendMessage(new PictureMessage(DataUrl(data, ""), true, Natural: true)).GetAwaiter().GetResult(),
                OnWindowPicture = io.ShowWindowPicture,
                OnVideo         = data =>
                {
                    if (CinepakAvi.Open(data) is not { } clip) return false;
                    var frames = clip.Frames(10).Select(f => "data:image/png;base64," + Convert.ToBase64String(Skald.Glulx.GlulxMachine.Png(f.Pixels, f.Width, f.Height))).ToArray();
                    io.SendMessage(new PictureMessage(frames[0], true, Natural: true)).GetAwaiter().GetResult();
                    io.SendMessage(new AnimationMessage(frames)).GetAwaiter().GetResult();
                    return true;
                },
                OnSound         = (data, repeat, volume, music) =>
                {
                    var layer = music ? "hugomusic" : "hugosound";
                    if (data is null) { io.SendSound(new SoundMessage(4000, null, 0, 0, true, layer)); return; }
                    // each sound goes once as a data URL; the browser cannot play MIDI or tracker modules, so those are rendered to WAV here
                    var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                    var first = !sounds.TryGetValue(key, out var n);
                    if (first) sounds[key] = n = 4000 + sounds.Count;
                    var playable = first && (MidiSynth.IsMidi(data) || TrackerSynth.IsModule(data)) ? LayeredSoundPlayer.ToWav(data) ?? data : data;
                    io.SendSound(new SoundMessage(n, first ? DataUrl(playable, ".mp3") : null,   // the fallback name: some MP3 files start with padding
                        volume / 100.0 * SoundVolume.Of(8, _opts.SoundVolume), repeat ? 255 : 1, false, layer));
                },
            };
        }
        if (Skald.Config.GameLibrary.IsScottFile(storyPath))
            return new Skald.Scott.ScottMachine(io, storyPath, _opts.SaveDirectory)
            {
                OnSavePrompt    = slots => io.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult(),
                OnRestorePrompt = slots => io.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult(),
            };
        if (Skald.Level9.Level9Machine.IsLevel9File(storyPath))   // Level 9: no magic number, known by the file extension
            return new Skald.Level9.Level9Machine(io, storyPath, _opts.SaveDirectory)
            {
                OnSavePrompt    = slots => io.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult(),
                OnRestorePrompt = slots => io.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult(),
                OnPicture       = png => io.SendMessage(new PictureMessage("data:image/png;base64," + Convert.ToBase64String(png))).GetAwaiter().GetResult(),
            };
        if (BlorbResourceMap.IsGlulx(storyData))   // Glulx: text with status line, saves as SAVE\<game>_<slot>.glksav
        {
            // the browser plays the sounds itself: each resource goes once as a data URL (number 2000 + n), a channel is a layer
            Dictionary<uint, int> sent = [];
            return new Skald.Glulx.GlulxMachine(io, storyPath, _opts.SaveDirectory)
            {
                SoundLength     = LayeredSoundPlayer.Length,
                OnSound         = c =>
                {
                    var layer = $"glk{c.Channel}";
                    if (c.Data is null) { io.SendSound(new SoundMessage(2000 + (int)c.Sound, null, 0, 0, true, layer)); return; }
                    var first = sent.TryAdd(c.Sound, 0);
                    io.SendSound(new SoundMessage(2000 + (int)c.Sound, first ? DataUrl(c.Data, "") : null,
                        c.Volume * SoundVolume.Of(8, _opts.SoundVolume), c.Repeats == 0 ? 255 : c.Repeats, false, layer));
                },
                OnPicture       = data => io.SendMessage(new PictureMessage(DataUrl(data, ""), false, Natural: true)).GetAwaiter().GetResult(),
                // margin images (Glk alignment 4/5) float beside the text in the browser until a flow break
                OnCanvasPicture = (png, id) => io.SendMessage(new PictureMessage("data:image/png;base64," + Convert.ToBase64String(png), false, Natural: true, Win: (int)id)).GetAwaiter().GetResult(),
                OnPictureAligned = (data, align) => io.SendMessage(new PictureMessage(DataUrl(data, ""), align == 3, Natural: true, Float: align == 4 ? "left" : align == 5 ? "right" : null)).GetAwaiter().GetResult(),
                OnFlowBreak     = () => io.SendMessage(new FlowBreakMessage()).GetAwaiter().GetResult(),
                OnSavePrompt    = slots => io.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult(),
                OnRestorePrompt = slots => io.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult(),
            };
        }
        if (Skald.Tads.TadsMachine.IsT3Story(storyData))   // TADS 3: text with status line, the game's own files in SAVE
        {
            var tm = new Skald.Tads.TadsMachine(io, storyPath, _opts.SaveDirectory)
            {
                OnSavePrompt    = slots => io.RequestDialogAsync("save", $"save_{DateTime.Now:yyyyMMdd_HHmm}", slots.ToArray()).GetAwaiter().GetResult(),
                OnRestorePrompt = slots => io.RequestDialogAsync("restore", slots.FirstOrDefault() ?? "", slots.ToArray()).GetAwaiter().GetResult(),
                OnPicture       = (data, name, center) => io.SendMessage(new PictureMessage(DataUrl(data, name), center, Natural: true)).GetAwaiter().GetResult(),
            };
            // the browser plays Ogg/WAV/MP3 itself: each resource goes once as a data URL, a layer stops only its own sound
            // the layer queues decide when: a stop fades over its own FadeOut, a sound replaced by the next one over its own fadeout
            tm.SoundLength = LayeredSoundPlayer.Length;
            Dictionary<string, int> numbers = [];
            Dictionary<string, (int N, double FadeOut)> playing = [];
            tm.OnSound = s =>
            {
                foreach (var l in playing.Keys.Where(l => s.Layer is null || l == s.Layer).ToList())
                {
                    var (pn, pf) = playing[l];
                    io.SendSound(new SoundMessage(pn, null, 0, 0, true, l, FadeOut: s.Data is null ? s.FadeOut : pf));
                    playing.Remove(l);
                }
                if (s.Data is null || s.Layer is null) return;
                var first = !numbers.TryGetValue(s.Name, out var n);
                if (first) numbers[s.Name] = n = 1000 + numbers.Count;
                playing[s.Layer] = (n, s.FadeOut);
                io.SendSound(new SoundMessage(n, first ? DataUrl(s.Data, s.Name) : null,
                    s.Volume / 100.0 * SoundVolume.Of(8, _opts.SoundVolume), s.Repeats == 0 ? 255 : s.Repeats, false, s.Layer, s.FadeIn, s.FadeOut));
            };
            return tm;
        }
        MachinePluginBase? machine = storyData[0] switch
        {
            // v1 and v2 use a different z-char encoding scheme (z-chars 1-2 are
            // alphabet-shift characters, not abbreviation markers). Not supported.
            3 => new ClassicMachine(3),
            4 => new ClassicMachine(4),
            5 => new ClassicMachine(5),
            6 => new GraphicMachine(),
            8 => new LargeMachine(),
            _ => null,
        };
        if (machine is null) return null;

        io.AllowGameColors = _opts.AllowGameColors;

        // Wire IO (both machine types expose SetIO)
        switch (machine)
        {
            case ClassicMachine cm: cm.SetIO(io); break;
            case GraphicMachine gm: gm.SetIO(io); break;
        }

        // Wire sound
        var blorbPath = Skald.Config.GameLibrary.BlorbPath(storyPath);   // next to the story file
        if (File.Exists(blorbPath))
        {
            var blorb = BlorbResourceMap.Load(blorbPath);
            if (blorb.IsOk)
            {
                var player  = new WebSoundPlayer(blorb.Value!, io, _opts.SoundVolume);   // plays in the browser, not on the server
                var release = storyData.Length > 3
                    ? (ushort)((storyData[2] << 8) | storyData[3])
                    : (ushort)0;
                if (release is 219 or 221) player.IsTlhMode = true;

                switch (machine)
                {
                    case ClassicMachine cm: cm.SetSoundPlayer(player); break;
                    case GraphicMachine gm:
                        gm.SetSoundPlayer(player);
                        gm.SetBlorbResources(blorb.Value!);
                        break;
                }
            }
        }

        // ClassicMachine: Quetzal + prompts can be configured before Boot().
        if (machine is ClassicMachine classic)
        {
            var quetzal = new QuetzalService(_opts.SaveDirectory);
            classic.SetQuetzal(quetzal, gameId);
            classic.SetUndoSlots(50);

            classic.OnSavePrompt = existing =>
            {
                var defaultName = $"save_{DateTime.Now:yyyyMMdd_HHmm}";
                var slots       = existing?.Select(s => s.SlotName).ToArray() ?? [];
                return io.RequestDialogAsync("save", defaultName, slots)
                         .GetAwaiter().GetResult();
            };

            classic.OnRestorePrompt = available =>
            {
                var all    = available?.ToArray() ?? [];
                var names  = all.Select(s => s.SlotName).ToArray();
                var chosen = io.RequestDialogAsync("restore", names.FirstOrDefault() ?? "", names)
                               .GetAwaiter().GetResult();
                return all.FirstOrDefault(s => s.SlotName == chosen)?.FilePath;
            };
        }

        return machine;
    }

    /// <summary>
    /// Wires GraphicMachine Quetzal after Boot() (requires _loop to be initialised).
    /// No-op for ClassicMachine (already configured in CreateMachine).
    /// </summary>
    private void ConfigurePostBoot(MachinePluginBase machine, string gameId, WebSocketIO io)
    {
        if (machine is not GraphicMachine gm) return;

        if (gameId.StartsWith("Shogun", StringComparison.OrdinalIgnoreCase))
        {
            gm.ShogunPictureMap = true;
            if (io is WebGraphicIO wgio) wgio.IsShogun = true;
        }

        var opTracePath = Environment.GetEnvironmentVariable("SKALD_WEBGFX_TRACE");
        if (opTracePath is not null && Environment.GetEnvironmentVariable("SKALD_TRACE_OPS") == "1")
            gm.TraceLog = s => { try { File.AppendAllText(opTracePath, "OP " + s + "\n"); } catch { } };

        var quetzal = new QuetzalService(_opts.SaveDirectory);
        gm.SetQuetzal(quetzal, gameId);

        gm.OnSavePrompt = () =>
        {
            var defaultName = $"save_{DateTime.Now:yyyyMMdd_HHmm}";
            return io.RequestDialogAsync("save", defaultName, [])
                     .GetAwaiter().GetResult();
        };

        gm.OnRestorePrompt = available =>
        {
            var all    = available?.ToArray() ?? [];
            var names  = all.Select(s => s.SlotName).ToArray();
            var chosen = io.RequestDialogAsync("restore", names.FirstOrDefault() ?? "", names)
                           .GetAwaiter().GetResult();
            return all.FirstOrDefault(s => s.SlotName == chosen)?.FilePath;
        };
    }

    /// <summary>Client choice (empty/null = use the server config value) as a canonical scaler id.</summary>
    private string ResolveScaler(string? clientChoice)
        => Skald.Sound.PictureScaler.Normalize(string.IsNullOrWhiteSpace(clientChoice) ? _opts.Scaler : clientChoice);

    private static string? FindStoryFile(string dir, string gameId) => Skald.Config.GameLibrary.ResolveStory(dir, gameId);

    // ---- Game loop --------------------------------------------------------

    /// <summary>
    /// Runs the Z-Machine step loop.
    /// Returns true on normal @quit, false on cancel/error.
    /// </summary>
    private bool RunLoop(MachinePluginBase m, WebSocketIO io, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var step = m.Step();
            if (!step.IsOk) { (io as WebGraphicIO)?.Flush(); io.SendError(step.Error).GetAwaiter().GetResult(); return false; }
            if (!step.Value) { (io as WebGraphicIO)?.Flush(); return true; }   // @quit

            // Safe restart: ReceiveLoop sets _restartPending and unblocks the
            // pending read; we restart here on the game-loop thread after Step()
            // has fully completed, so no state is corrupted.
            if (_restartPending)
            {
                _restartPending = false;
                var rr = m.Restart();
                if (!rr.IsOk) { io.SendError(rr.Error).GetAwaiter().GetResult(); return false; }
            }
        }
        return false;
    }

    // ---- Receive loop -----------------------------------------------------

    /// <summary>
    /// Reads client messages and dispatches them.
    /// Uses CancellationToken.None for ReceiveAsync -- passing a cancellable token
    /// to ReceiveAsync aborts the entire WebSocket connection in ASP.NET Core.
    /// The loop exits when the server sends a close frame (CloseSent state) and
    /// the client responds with its own close frame (MessageType.Close).
    /// </summary>
    private async Task ReceiveLoop(WebSocket ws, WebSocketIO io, CancellationToken ct)
    {
        var buf = new byte[8192];
        var sb  = new StringBuilder();
        try
        {
            while (!ct.IsCancellationRequested &&
                   ws.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close) return;

                sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;

                var json = sb.ToString();
                sb.Clear();
                try
                {
                    switch (JsonSerializer.Deserialize<ClientMessage>(json, _jsonOpts))
                    {
                        case InputMessage inp:
                            io.FeedInput(inp.Value);
                            break;

                        case CommandMessage { Action: "restart" } when _restartInGame:
                            io.FeedInput("restart");
                            break;

                        case CommandMessage { Action: "restart" }:
                        {
                            // Do NOT call m.Restart() here — that would race with
                            // RunLoop's Step() call. Instead set a flag and unblock
                            // the pending @read; RunLoop performs the restart safely
                            // after Step() completes.
                            _restartPending = true;
                            io.FeedInput(string.Empty);
                            break;
                        }
                        case CommandMessage { Action: "inject" } cmd when cmd.Argument is not null:
                            // Inject a game command as if the user typed it
                            io.FeedInput(cmd.Argument);
                            break;

                        case CommandMessage { Action: "scaler" } cmd:
                            // Settings change during a running game: applies to every picture drawn from now on.
                            if (io is WebGraphicIO sg) sg.Scaler = ResolveScaler(cmd.Argument);
                            break;

                        case CommandMessage { Action: "quit" }:
                            io.FeedInput("quit");
                            break;

                        case GfxMetricsMessage gm:

                            (io as WebGraphicIO)?.SetMetrics(gm.Roman, gm.Bold, gm.Other);

                            break;

                        

                        case DialogResponseMessage dlg:
                            io.CompleteDialog(dlg.Path);
                            break;
                    }
                }
                catch (JsonException) { }
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
    }

    private static readonly JsonSerializerOptions _jsonOpts = WsJsonContext.Default.Options;

    private static async Task<CommandMessage?> ReceiveCommandAsync(WebSocket ws, CancellationToken ct)
    {
        var buf = new byte[1024];
        var sb  = new StringBuilder();
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;
                try { return JsonSerializer.Deserialize<CommandMessage>(sb.ToString(), _jsonOpts); }
                catch { return null; }
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        return null;
    }

    /// <summary>Data URL of a TADS resource; the type comes from its first bytes, else from the name's extension.</summary>
    internal static string DataUrl(byte[] d, string name)
    {
        var mime = d switch
        {
            [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => "image/png",
            [0xFF, 0xD8, ..] => "image/jpeg",
            [(byte)'G', (byte)'I', (byte)'F', ..] => "image/gif",
            [(byte)'O', (byte)'g', (byte)'g', (byte)'S', ..] => "audio/ogg",
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', ..] => "audio/wav",
            [(byte)'I', (byte)'D', (byte)'3', ..] or [0xFF, >= 0xE0, ..] => "audio/mpeg",
            _ => Path.GetExtension(name).ToLowerInvariant() switch { ".mp3" => "audio/mpeg", ".ogg" => "audio/ogg", ".wav" => "audio/wav", ".jpg" or ".jpeg" => "image/jpeg", _ => "image/png" },
        };
        return $"data:{mime};base64,{Convert.ToBase64String(d)}";
    }
}

public sealed class WebSocketHandlerOptions
{
    public string    GameDirectory       { get; init; } = "GAME";
    public string    SaveDirectory       { get; init; } = "SAVE";
    public int       DefaultScreenWidth  { get; init; } = 80;
    public int       DefaultScreenHeight { get; init; } = 25;
    /// <summary>Mirrors InterpreterConfig.AllowGameColors (default: true).</summary>
    public bool      AllowGameColors     { get; init; } = true;
    /// <summary>Mirrors GraphicsConfig.Scaler: pixel-art scaler for V6 pictures (SharpScaler family id, "off" = none).</summary>
    public string    Scaler              { get; init; } = "off";
    /// <summary>Mirrors SoundConfig.Volume (0-255): scales the HTML5 Audio volume (0.0-1.0) in the browser.</summary>
    public int       SoundVolume         { get; init; } = 255;
    /// <summary>Localizer for UI strings (error messages, dialog prompts).</summary>
    public ILocalizer Localizer          { get; init; } = NullLocalizer.Instance;
}
