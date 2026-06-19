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
        _loop.PC = _mem.ResolveRoutineAddress((ushort)_mem.Header.InitialPC);

        // ── v6 window model ────────────────────────────────────────────
        _windows = new Skald.Graphics.WindowManager();
        _windows.Initialise(_io.ScreenWidth, _io.ScreenHeight);
        _loop.Windows = _windows;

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
        _loop.PC = _mem.ResolveRoutineAddress((ushort)_mem.Header.InitialPC);
        _windows?.Initialise(_io.ScreenWidth, _io.ScreenHeight);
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

    private static void WriteInterpreterHeader(MemoryManager mem)
    {
        // Interpreter number 6 = Apple Macintosh (most common for v6 games)
        _ = mem.WriteByte(0x1E, 6);
        // Interpreter version 'A'
        _ = mem.WriteByte(0x1F, (byte)'A');
        // Standard revision 1.1
        _ = mem.WriteByte(0x32, 1);
        _ = mem.WriteByte(0x33, 1);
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
