using Skald.CPU;
using Skald.IO;
using Skald.Memory;
using Skald.Objects;
using Skald.Persistence;
using Skald.Text;

namespace Skald.Graphic;

/// <summary>
/// Z-Machine plugin for version 6 (YZIP / "Graphic" games).
/// Boots, executes and routes all v6 opcodes.
/// Pixel rendering is delegated to IGraphicIO; falls back gracefully
/// to text-only output when no IGraphicIO host is provided.
/// </summary>
public sealed class GraphicMachine : MachinePluginBase
{
    private MemoryManager?    _mem;
    private ZStack?           _stack;
    private OpcodeDispatcher? _dispatcher;
    private ObjectTree?       _objects;
    private ZsciiEncoder?     _text;
    private DictionaryParser? _dict;
    private ExecutionLoop?    _loop;
    private readonly List<MachineSnapshot> _undoStack = new();
    private int _undoSlots = 50;
    public void SetUndoSlots(int slots) => _undoSlots = slots;
    private Skald.Graphics.WindowManager?  _windows;
    private Skald.Sound.BlorbResourceMap?  _blorb;

    private IZMachineIO  _io    = GraphicNullIO.Instance;
    private ISoundPlayer _sound = NullSoundPlayer.Instance;

    public override byte Version => 6;

    // ── Configuration ─────────────────────────────────────────────────────

    public void SetIO(IZMachineIO io)
    {
        _io = io;
        if (io is IGraphicIO g) g.ManualWindow0Scroll = _isJourney;
    }
    private bool _isJourney;
    public void SetSoundPlayer(ISoundPlayer sound)                 => _sound = sound;
    public void SetBlorbResources(Skald.Sound.BlorbResourceMap b)  => _blorb = b;

    private bool _shogunPictureMap;
    /// <summary>Shogun (Amiga release): Frotz picture mapper (pic 3 also draws pic 59 at the right edge, pic 50 -> 61/62).</summary>
    public bool ShogunPictureMap
    {
        get => _shogunPictureMap;
        set { _shogunPictureMap = value; if (_loop is not null) _loop.ShogunPictureMap = value; }
    }
    private Action<string>? _traceLog;

    /// <summary>
    /// Optional diagnostic trace sink, forwarded to the underlying
    /// ExecutionLoop's TraceLog hook (see CLAUDE.md 0.3: instruments
    /// move_window/window_size/split_window/set_window to diagnose why
    /// Window 1 never receives a non-default size/position from the game).
    /// Can be set before or after Boot() -- stored and (re-)applied to
    /// _loop whenever it exists.
    /// </summary>
    public Action<string>? TraceLog
    {
        get => _traceLog;
        set { _traceLog = value; if (_loop is not null) _loop.TraceLog = value; }
    }

    /// <summary>
    /// Wires up Quetzal save/restore for this v6 session.
    /// Must be called after Boot().
    /// </summary>
    public void SetQuetzal(QuetzalService svc, string gameId)
    {
        if (_loop is null) return;
        var original = _mem!.GetOriginalDynamic();
        _loop.OnSave = () =>
        {
            var snap = CaptureSnapshot();
            if (!snap.IsOk) return false;
            // null vom Picker = Abbruch (nicht auf den Standard ausweichen)
            var slot = OnSavePrompt is not null ? OnSavePrompt() : "autosave";
            if (slot is null) return false;
            return svc.Save(snap.Value!, original, gameId, slot).IsOk;
        };
        _loop.OnRestore = () =>
        {
            var slots = svc.ListSlots(gameId);
            var path  = OnRestorePrompt is not null
                ? OnRestorePrompt(slots)
                : slots.OrderByDescending(s => s.Saved).FirstOrDefault()?.FilePath;
            if (path is null) return false;
            var snap = svc.Load(path, original);
            return snap.IsOk && RestoreSnapshot(snap.Value!).IsOk;
        };
    }

    /// <summary>Optional: slot-name picker for @save (defaults to "autosave").</summary>
    public Func<string?>? OnSavePrompt { get; set; }
    /// <summary>Optional: custom restore-slot picker (same contract as ClassicMachine).</summary>
    public Func<IEnumerable<SaveSlotInfo>, string?>? OnRestorePrompt { get; set; }

    // ── Boot ──────────────────────────────────────────────────────────────

    public override Result Boot(byte[] storyData)
    {
        var memResult = MemoryManager.Load(storyData);
        if (!memResult.IsOk) return Result.Fail(memResult.Error);

        _mem = memResult.Value!;

        if (_mem.Header.Version != 6)
            return Result.Fail(
                $"Story file is version {_mem.Header.Version}, expected 6.");

        if (_io is IGraphicIO gEarly && _blorb is not null && _blorb.ResoWidth > 0 && _blorb.ResoHeight > 0) gEarly.SetPictureReference(_blorb.ResoWidth, _blorb.ResoHeight);
        if (_io is IGraphicIO gAd && _blorb is not null) gAd.SetAdaptivePictures(_blorb.AdaptivePictures);
        WriteInterpreterHeader(_mem);

        _stack      = new ZStack();
        _text       = new ZsciiEncoder(_mem);
        _dict       = new DictionaryParser(_mem, _text);
        _objects    = new ObjectTree(_mem);
        _dispatcher = new OpcodeDispatcher(_mem, _stack);
        _loop       = new ExecutionLoop(_mem, _stack, _dispatcher, _objects,
                                        _text, _dict, _io, _sound);
        _loop.TraceLog = _traceLog;
        _loop.ShogunPictureMap = _shogunPictureMap;
        _undoStack.Clear();
        _loop.OnSaveUndo = () =>
        {
            if (_undoSlots <= 0) return false;
            var s = CaptureSnapshot();
            if (!s.IsOk) return false;
            _undoStack.Add(s.Value!);
            while (_undoStack.Count > _undoSlots) _undoStack.RemoveAt(0);
            return true;
        };
        _loop.OnRestoreUndo = () =>
        {
            if (_undoStack.Count == 0) return false;
            var s = _undoStack[^1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            return RestoreSnapshot(s).IsOk;
        };
        // v6: InitialPC in the header is a PACKED routine address, not a byte
        // address (Z-Machine Standard 1.1 §5.2). Must be resolved before use.
        // ResolveRoutineAddress() yields the routine's HEADER address (the
        // 1-byte locals-count prefix per Spec §5.2/§6.3.1), not its first
        // instruction — same as every CALL elsewhere (see ExecutionLoop.EnterRoutine,
        // which does `_mem.ReadByte(addr++)` to skip that byte). v6 has no
        // default-value words after the count byte (those only exist in v3/v4),
        // so the first real instruction is exactly routineAddr + 1.
        _loop.PC = _mem.ResolveRoutineAddress((ushort)_mem.Header.InitialPC) + 1;

        // ── v6 window model ────────────────────────────────────────────
        _windows = new Skald.Graphics.WindowManager();
        {
            var (fpw, fph) = _io is IGraphicIO fpio0
                ? (Math.Max(1, fpio0.FontPixelWidth), Math.Max(1, fpio0.FontPixelHeight))
                : (1, 1);
            // Real pixel-equivalent dims (Bug #48) — matches header fields just
            // written above, so game-issued window_size/split_window values
            // (now in the SAME real-pixel units per Standard §8.8) land in
            // WindowManager as pixels, not fake "1 unit = 1 cell" numbers.
            _windows.Initialise(_io.ScreenWidth * fpw, _io.ScreenHeight * fph, fpw, fph);
        }
        _loop.Windows = _windows;
        if (_io is IGraphicIO gNl) gNl.NewlineObserver = w => { var nl = _windows?.CountNewline(w) ?? 0; if (nl != 0) _loop.CallInterrupt(nl); if (_windows is not null && _windows.CountLineForMore(w, _windows.Get(w, Skald.Graphics.WindowManager.P_HEIGHT) / Math.Max(1, gNl.FontPixelHeight))) gNl.MorePrompt(); };
        if (_io is IGraphicIO g0) g0.ApplyWindowLayout(_windows.Snapshot());

        // ── Blorb picture callbacks ────────────────────────────────────
        if (_blorb is not null)
        {
            _loop.GetPictureData = n =>
            {
                var pr = _blorb.TryGetPicture(n);
                if (!pr.IsOk) return null;
                // Strip the 8-byte Blorb IFF chunk header (chunk-id + size)
                // so callers receive raw PNG data starting with the PNG magic.
                var raw = pr.Value!;
                return raw.Length > 8 ? raw[8..] : raw;
            };
            _loop.GetPictureDims    = n =>
            {
                var native = _blorb.TryGetPictureDimensions(n);
                if (native is null) return null;
                // Bug #63: picture_data must report the picture's size in the SAME
                // device-pixel-equivalent units as the screen/font-size header fields
                // (0x22-0x27), not the raw native Blorb/Reso pixels -- otherwise a game
                // that computes its own layout from the reported size (e.g. to centre
                // a picture) works from two operands in mismatched unit systems.
                if (_io is IGraphicIO gscale)
                {
                    var (sw, sh) = gscale.ScalePictureSize(native.Value.w, native.Value.h);
                    return (w: sw, h: sh);
                }
                return native;
            };
            _loop.GetPictureCount   = () => _blorb.PictureCount;
            _loop.GetPictureRelease = () => _blorb.PictureRelease;

            if (_blorb.ResoWidth > 0 && _blorb.ResoHeight > 0 && _io is IGraphicIO gr)
                gr.SetPictureReference(_blorb.ResoWidth, _blorb.ResoHeight);
        }

        return Result.Ok();
    }

    // ── Step ──────────────────────────────────────────────────────────────

    public override Result<bool> Step()
    {
        if (_loop is null)
            return Result<bool>.Fail("GraphicMachine not booted.");
        try
        {
            return _loop.Step();
        }
        catch (Skald.CPU.ZMachineRestartException)
        {
            // Bug #55: ExecutionLoop.Step() deliberately RE-THROWS this (never swallows it
            // itself, see its own catch block) so that EACH machine plugin can restart itself
            // correctly -- ClassicMachine.Step() already does this; GraphicMachine.Step() simply
            // forwarded to _loop.Step() with no try/catch at all, so @restart in ANY v6 game
            // propagated all the way up uncaught, surfacing as "Fatal: @restart" and ending the
            // whole session instead of actually restarting. Reproduced live: dying in ZorkZero,
            // then choosing RESTART at the game-over prompt, crashed instead of restarting.
            var r = Restart();
            return r.IsOk ? Result<bool>.Ok(true) : Result<bool>.Fail(r.Error);
        }
    }

    // ── Snapshot / Restore ────────────────────────────────────────────────

    public override Result<MachineSnapshot> CaptureSnapshot()
    {
        if (_mem is null || _stack is null || _loop is null)
            return Result<MachineSnapshot>.Fail("GraphicMachine not booted.");

        return Result<MachineSnapshot>.Ok(new MachineSnapshot(
            DynamicMemory:  _mem.SnapshotDynamic(),
            StackData:      _stack.SerialiseFrames(),
            ProgramCounter: _loop.PC,
            Timestamp:      DateTime.UtcNow));
    }

    public override Result RestoreSnapshot(MachineSnapshot snapshot)
    {
        if (_mem is null || _stack is null || _loop is null)
            return Result.Fail("GraphicMachine not booted.");

        // Transcript bit (Flags2 bit 0) survives @restore (Z-Machine Standard 1.1 §8.6.1.3).
        var transcriptOn = (_mem.ReadWord(0x10).OrDefault(0) & 0x0001) != 0;

        // Stack first: a malformed chunk then fails without touching memory (the check only reads code bytes)
        var mem = _mem;
        var sr = _stack.DeserialiseFrames(snapshot.StackData, dummyFrame: false,   // V6: no dummy frame (Quetzal 1.4)
            (pc, sv) => mem.ReadByte(pc).IsOk && (sv == 0xFF || mem.ReadByte(pc - 1).OrDefault(0) == sv));
        if (!sr.IsOk) return sr;

        var r = _mem.RestoreDynamic(snapshot.DynamicMemory);
        if (!r.IsOk) return r;
        _loop.PC = snapshot.ProgramCounter;

        if (transcriptOn)
            _mem.WriteWordUnchecked(0x10,
                (ushort)(_mem.ReadWord(0x10).OrDefault(0) | 0x0001));

        return Result.Ok();
    }

    // ── Restart ───────────────────────────────────────────────────────────

    public override Result Restart()
    {
        _undoStack.Clear();
        if (_mem is null || _stack is null || _loop is null)
            return Result.Fail("GraphicMachine not booted.");

        _mem.Reset();
        _stack.Reset();
        if (_io is IGraphicIO gEarly && _blorb is not null && _blorb.ResoWidth > 0 && _blorb.ResoHeight > 0) gEarly.SetPictureReference(_blorb.ResoWidth, _blorb.ResoHeight);
        if (_io is IGraphicIO gAd && _blorb is not null) gAd.SetAdaptivePictures(_blorb.AdaptivePictures);
        WriteInterpreterHeader(_mem);
        _loop.PC = _mem.ResolveRoutineAddress((ushort)_mem.Header.InitialPC) + 1;  // skip locals-count byte (see Boot())
        {
            var (fpw, fph) = _io is IGraphicIO fpio1
                ? (Math.Max(1, fpio1.FontPixelWidth), Math.Max(1, fpio1.FontPixelHeight))
                : (1, 1);
            _windows?.Initialise(_io.ScreenWidth * fpw, _io.ScreenHeight * fph, fpw, fph);
        }
        if (_windows is not null && _io is IGraphicIO g1)
        {
            g1.ApplyWindowLayout(_windows.Snapshot());
            if (_blorb is not null && _blorb.ResoWidth > 0 && _blorb.ResoHeight > 0)
                g1.SetPictureReference(_blorb.ResoWidth, _blorb.ResoHeight);
        }
        // Like Frotz restart_screen: window 0, cleared screen (cursors home), roman style -- else the
        // first text after restart starts at the old cursor (e.g. right of the restore prompt).
        _io.SetWindow(0);
        _io.EraseWindow(-1);
        _io.SetTextStyle(TextStyle.Roman);
        return Result.Ok();
    }

    // ── Verify ────────────────────────────────────────────────────────────

    public override Result<bool> Verify()
    {
        if (_mem is null) return Result<bool>.Fail("Not booted.");
        ushort sum = 0;
        for (var i = 64; i < _mem.Size; i++)
            sum += _mem.ReadByte(i).OrDefault(0);
        return Result<bool>.Ok(sum == _mem.Header.Checksum);
    }

    // ── Private ───────────────────────────────────────────────────────────

    private void WriteInterpreterHeader(MemoryManager mem)
    {
        // Interpreter number: Standard 11.1.3 / Frotz platform table: 6 = IBM PC,
        // 3 = Macintosh, 4 = Amiga, 5 = Atari ST (previous comment here incorrectly
        // said 6 = Macintosh; 6 is nonetheless the right choice for this specific
        // Blorb, whose pictures are in classic PC/MCGA 320x200 style).
        // Journey (Release 83, Serial 890706) draws its upper frame only with interpreter number 4
        // (Amiga; routine 0x4DA4 sets flag G9F=1). WinFrotz defaults to Amiga, so Journey alone gets 4.
        var release = (mem.ReadByte(2).OrDefault(0) << 8) | mem.ReadByte(3).OrDefault(0);
        var isJourney = release == 83 && mem.Header.SerialNumber == "890706";
        _isJourney = isJourney;
        if (_io is IGraphicIO gj) gj.ManualWindow0Scroll = isJourney;
        _ = mem.WriteByte(0x1E, (isJourney || (_io is IGraphicIO gAmiga && gAmiga.AmigaInterpreter)) ? (byte)4 : (byte)6);
        // Interpreter version 'A'
        _ = mem.WriteByte(0x1F, (byte)'A');
        // Standard revision 1.1
        _ = mem.WriteByte(0x32, 1);
        _ = mem.WriteByte(0x33, 1);

        // Screen/font size header fields (Z-Machine Standard 1.1 §8.4, §8.8, §11.1).
        // v6 games compute pixel-based layouts (window sizes, margins, centring)
        // directly from these fields during early startup; if they're left at
        // the story file's shipped defaults (typically 0) the very first such
        // calculation divides by zero. ClassicMachine writes the same fields for
        // v5 — mirrored here.
        //
        // Font width/height in units used to be hardcoded to 1x1 ("1 pixel unit
        // = 1 character cell"), matching our character-cell-based IZMachineIO
        // surface. But Standard §8.4.2 explicitly allows an interpreter to pick
        // ANY granularity from character-sized units down to true pixels — and
        // §8.8's window model expects the GAME to read font width/height back
        // and compute its OWN window/banner layout proportionally against the
        // declared screen size. Reporting a screen that's only as many "pixels"
        // wide as our terminal is characters (e.g. 120x30) starves that
        // proportional math of any real resolution to work with, which — on
        // top of the picture-specific Reso scaling already handled separately
        // via SetPictureReference (Bug #42) — was producing window/text layout
        // that didn't match a real (pixel-granular) v6 interpreter like WinFrotz
        // at all, not just pictures (reported by Alexander after Bug #47).
        //
        // Fix: ask the host for its REAL font-cell pixel size (IGraphicIO.
        // FontPixelWidth/Height — 8x16 for TerminalGraphicIO, matching the
        // same assumption PicPixelScale already uses for pictures) and report
        // genuine pixel-equivalent screen dimensions. TerminalGraphicIO's
        // GetWindowOrigin/GetWindowWidth convert the resulting pixel-unit
        // window_size/split_window/set_cursor values back to character cells
        // for actual rendering — see Bug #48.
        var screenW = _io.ScreenWidth  > 0 ? _io.ScreenWidth  : 80;
        var screenH = _io.ScreenHeight > 0 ? _io.ScreenHeight : 24;
        var (fontPxW, fontPxH) = _io is IGraphicIO fpio
            ? (Math.Max(1, fpio.FontPixelWidth), Math.Max(1, fpio.FontPixelHeight))
            : (1, 1);
        var screenPxW = screenW * fontPxW;
        var screenPxH = screenH * fontPxH;

        mem.WriteByteUnchecked(0x20, (byte)Math.Min(255, screenH));    // screen height (lines)
        mem.WriteByteUnchecked(0x21, (byte)Math.Min(255, screenW));    // screen width (chars)
        mem.WriteWordUnchecked(0x22, (ushort)Math.Min(65535, screenPxW));  // screen width in units (px)
        mem.WriteWordUnchecked(0x24, (ushort)Math.Min(65535, screenPxH));  // screen height in units (px)
        mem.WriteByteUnchecked(0x26, (byte)Math.Min(255, fontPxH));    // v6 (Frotz H_FONT_HEIGHT=0x26): font HEIGHT
        mem.WriteByteUnchecked(0x27, (byte)Math.Min(255, fontPxW));    // v6 (Frotz H_FONT_WIDTH=0x27): font WIDTH

        // Flags1: advertise colour/sound/style/timed-input support (mirrors
        // ClassicMachine's v>=4 branch — v6 games gate features on these bits).
        var flags1 = mem.ReadByte(0x01).OrDefault(0);
        var colourBit = (byte)(_io.SupportsColor  ? 0x01 : 0x00);
        var soundBit  = (byte)(_sound.IsAvailable ? 0x20 : 0x00);
        // Bit 0: colours; bits 2–4: bold/italic/fixed; bit 5: sound; bit 7: timed input.
        flags1 = (byte)((flags1 & 0x40) | colourBit | 0x1C | soundBit | 0x80);
        mem.WriteByteUnchecked(0x01, flags1);

        if (!_sound.IsAvailable)
            mem.WriteWordUnchecked(0x10,
                (ushort)(mem.ReadWord(0x10).OrDefault(0) & ~0x0080));
    }
}

// ── GraphicNullIO ─────────────────────────────────────────────────────────────
// Minimal no-op IO used before SetIO() is called.

file sealed class GraphicNullIO : IZMachineIO
{
    public static readonly GraphicNullIO Instance = new();
    public void Print(string t) { }
    public void PrintLine() { }
    public void SetTextStyle(TextStyle s) { }
    public void SetColor(ZColor f, ZColor b) { }
    public void ShowStatusLine(string l, string r) { }
    public void SplitWindow(int n) { }
    public void SetWindow(int w) { }
    public void EraseWindow(int w) { }
    public void SetCursor(int r, int c) { }
    public void SetTranscript(System.IO.TextWriter? w) { }
    public void SetCommandRecording(System.IO.TextWriter? w) { }
    public void SetCommandPlayback(System.IO.TextReader? r) { }
    public void SetBuffering(bool b) { }
    public int  ScreenWidth  => 80;
    public int  ScreenHeight => 25;
    public bool SupportsColor => false;
    public bool GameOwnsColors { get; set; }
    public Task<Result<string>> ReadLineAsync(int m, int t = 0, CancellationToken ct = default)
        => Task.FromResult(Result<string>.Ok(string.Empty));
    public Task<Result<char>> ReadCharAsync(int t = 0, CancellationToken ct = default)
        => Task.FromResult(Result<char>.Ok('\0'));
}
