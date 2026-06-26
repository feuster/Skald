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
    private Skald.Graphics.WindowManager?  _windows;
    private Skald.Sound.BlorbResourceMap?  _blorb;

    private IZMachineIO  _io    = GraphicNullIO.Instance;
    private ISoundPlayer _sound = NullSoundPlayer.Instance;

    public override byte Version => 6;

    // ── Configuration ─────────────────────────────────────────────────────

    public void SetIO(IZMachineIO io)                              => _io    = io;
    public void SetSoundPlayer(ISoundPlayer sound)                 => _sound = sound;
    public void SetBlorbResources(Skald.Sound.BlorbResourceMap b)  => _blorb = b;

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
            var slot = OnSavePrompt?.Invoke() ?? "autosave";
            return svc.Save(snap.Value!, original, gameId, slot).IsOk;
        };
        _loop.OnRestore = () =>
        {
            var slots = svc.ListSlots(gameId);
            var path  = OnRestorePrompt?.Invoke(slots) ??
                        slots.OrderByDescending(s => s.Saved).FirstOrDefault()?.FilePath;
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

        WriteInterpreterHeader(_mem);

        _stack      = new ZStack();
        _text       = new ZsciiEncoder(_mem);
        _dict       = new DictionaryParser(_mem, _text);
        _objects    = new ObjectTree(_mem);
        _dispatcher = new OpcodeDispatcher(_mem, _stack);
        _loop       = new ExecutionLoop(_mem, _stack, _dispatcher, _objects,
                                        _text, _dict, _io, _sound);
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
        _windows.Initialise(_io.ScreenWidth, _io.ScreenHeight);
        _loop.Windows = _windows;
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
            _loop.GetPictureDims    = n => _blorb.TryGetPictureDimensions(n);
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
        return _loop.Step();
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

        var r = _mem.RestoreDynamic(snapshot.DynamicMemory);
        if (!r.IsOk) return r;

        _stack.DeserialiseFrames(snapshot.StackData);
        _loop.PC = snapshot.ProgramCounter;

        if (transcriptOn)
            _mem.WriteWordUnchecked(0x10,
                (ushort)(_mem.ReadWord(0x10).OrDefault(0) | 0x0001));

        return Result.Ok();
    }

    // ── Restart ───────────────────────────────────────────────────────────

    public override Result Restart()
    {
        if (_mem is null || _stack is null || _loop is null)
            return Result.Fail("GraphicMachine not booted.");

        _mem.Reset();
        _stack.Reset();
        WriteInterpreterHeader(_mem);
        _loop.PC = _mem.ResolveRoutineAddress((ushort)_mem.Header.InitialPC) + 1;  // skip locals-count byte (see Boot())
        _windows?.Initialise(_io.ScreenWidth, _io.ScreenHeight);
        if (_windows is not null && _io is IGraphicIO g1)
        {
            g1.ApplyWindowLayout(_windows.Snapshot());
            if (_blorb is not null && _blorb.ResoWidth > 0 && _blorb.ResoHeight > 0)
                g1.SetPictureReference(_blorb.ResoWidth, _blorb.ResoHeight);
        }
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
        // Interpreter number 6 = Apple Macintosh (most common for v6 games)
        _ = mem.WriteByte(0x1E, 6);
        // Interpreter version 'A'
        _ = mem.WriteByte(0x1F, (byte)'A');
        // Standard revision 1.1
        _ = mem.WriteByte(0x32, 1);
        _ = mem.WriteByte(0x33, 1);

        // Screen/font size header fields (Z-Machine Standard 1.1 §8.4, §11.1).
        // v6 games compute pixel-based layouts (window sizes, margins, centring)
        // directly from these fields during early startup; if they're left at
        // the story file's shipped defaults (typically 0) the very first such
        // calculation divides by zero. ClassicMachine writes the same fields for
        // v5 — mirrored here. We model "1 pixel unit = 1 character cell" since
        // our IZMachineIO surface is character-cell based, not true-pixel.
        var screenW = _io.ScreenWidth  > 0 ? _io.ScreenWidth  : 80;
        var screenH = _io.ScreenHeight > 0 ? _io.ScreenHeight : 24;

        mem.WriteByteUnchecked(0x20, (byte)Math.Min(255, screenH));   // screen height (lines)
        mem.WriteByteUnchecked(0x21, (byte)Math.Min(255, screenW));   // screen width (chars)
        mem.WriteWordUnchecked(0x22, (ushort)screenW);                 // screen width in units (px)
        mem.WriteWordUnchecked(0x24, (ushort)screenH);                 // screen height in units (px)
        mem.WriteByteUnchecked(0x26, 1);                               // font width in units
        mem.WriteByteUnchecked(0x27, 1);                               // font height in units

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
