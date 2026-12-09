using Skald.CPU;
using Skald.Config;
using Skald.IO;
using Skald.Memory;
using Skald.Objects;
using Skald.Persistence;
using Skald.Text;

namespace Skald.Classic;

/// <summary>
/// Z-Machine plugin for versions 3, 4, and 5.
/// Not sealed — LargeMachine inherits this class.
/// </summary>
public class ClassicMachine : MachinePluginBase
{
    private readonly byte _version;

    protected MemoryManager?    Memory;
    protected ZStack?           Stack;
    protected OpcodeDispatcher? Dispatcher;
    protected ObjectTree?       Objects;
    protected ZsciiEncoder?     Text;
    protected DictionaryParser? Dict;
    protected ExecutionLoop?    Loop;

    private IZMachineIO         _io          = NullIO.Instance;
    private ISoundPlayer        _sound       = NullSoundPlayer.Instance;
    private QuetzalService?     _quetzal;
    private string              _gameId      = "unknown";
    private string              _savePath    = ".";
    private int                 _undoSlots   = 50;
    private ErrorLevel          _errorLevel  = ErrorLevel.Once;
    private RuntimeErrorPolicy? _errorPolicy;
    private readonly List<MachineSnapshot> _undoStack = new();

    public Func<IEnumerable<SaveSlotInfo>, string?>?   OnSavePrompt    { get; set; }
    public Func<IEnumerable<SaveSlotInfo>, string?>?    OnRestorePrompt { get; set; }

    public ClassicMachine(byte version)
    {
        if (version is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(version),
                "ClassicMachine supports versions 1 to 5 only.");
        _version = version;
    }

    public override byte Version => _version;

    // ── Configuration ─────────────────────────────────────────────────────

    public void SetIO(IZMachineIO io)               => _io         = io;
    public void SetSoundPlayer(ISoundPlayer sound)  => _sound      = sound;
    public void SetUndoSlots(int slots)             => _undoSlots  = slots;
    public void SetErrorLevel(ErrorLevel level)
    {
        _errorLevel  = level;
        _errorPolicy = null;   // reset so it's recreated on next Boot
    }

    public void SetQuetzal(QuetzalService quetzal, string gameId)
    {
        _quetzal  = quetzal;
        _gameId   = gameId;
        _savePath = quetzal.SavePath;
    }

    // ── Boot ──────────────────────────────────────────────────────────────

    public override Result Boot(byte[] storyData)
    {
        var memResult = MemoryManager.Load(storyData);
        if (!memResult.IsOk) return Result.Fail(memResult.Error);

        Memory = memResult.Value!;

        if (Memory.Header.Version != Version)
            return Result.Fail(
                $"Story file is version {Memory.Header.Version}, expected {Version}.");

        WriteInterpreterHeader(Memory);

        Stack      = new ZStack();
        Text       = new ZsciiEncoder(Memory);
        Dict       = new DictionaryParser(Memory, Text);
        Objects    = new ObjectTree(Memory);
        Dispatcher = new OpcodeDispatcher(Memory, Stack);
        Loop       = new ExecutionLoop(Memory, Stack, Dispatcher, Objects, Text, Dict, _io, _sound);
        Loop.PC    = Memory.Header.InitialPC;

        if (_version == 3)
            _io.SplitWindow(1);   // reserve top line for status bar

        Loop.OnSave             = DoSave;
        Loop.OnRestore          = DoRestore;
        Loop.OnSaveUndo         = DoSaveUndo;
        Loop.OnRestoreUndo      = DoRestoreUndo;
        Loop.OnTranscriptToggle = DoTranscriptToggle;
        Loop.OnRuntimeError     = DoRuntimeError;

        return Result.Ok();
    }

    // ── Step ──────────────────────────────────────────────────────────────

    public override Result<bool> Step()
    {
        if (Loop is null)
            return Result<bool>.Fail("Machine not booted — call Boot() first.");
        try
        {
            return Loop.Step();
        }
        catch (ZMachineRestartException)
        {
            var r = Restart();
            return r.IsOk ? Result<bool>.Ok(true) : Result<bool>.Fail(r.Error);
        }
    }

    // ── Snapshot ──────────────────────────────────────────────────────────

    public override Result<MachineSnapshot> CaptureSnapshot()
    {
        if (Memory is null || Stack is null || Loop is null)
            return Result<MachineSnapshot>.Fail("Machine not booted.");

        return Result<MachineSnapshot>.Ok(new MachineSnapshot(
            DynamicMemory:  Memory.SnapshotDynamic(),
            StackData:      Stack.SerialiseFrames(dummyFrame: true),   // Quetzal: V1-5/V8 start with a dummy frame
            ProgramCounter: Loop.PC,
            Timestamp:      DateTime.UtcNow));
    }

    public override Result RestoreSnapshot(MachineSnapshot snapshot)
    {
        if (Memory is null || Stack is null || Loop is null)
            return Result.Fail("Machine not booted.");

        // Preserve transcript bit across restore (Spec §6.1.2.2)
        var transcriptBit = (Memory.ReadWord(0x10).OrDefault(0) & 0x0001) != 0;

        var r = Memory.RestoreDynamic(snapshot.DynamicMemory);
        if (!r.IsOk) return r;

        if (transcriptBit)
            Memory.WriteWordUnchecked(0x10,
                (ushort)(Memory.ReadWord(0x10).OrDefault(0) | 0x0001));

        Stack.Reset();
        if (snapshot.StackData.Length > 0)
        {
            var mem = Memory;
            var sr = Stack.DeserialiseFrames(snapshot.StackData, dummyFrame: true,
                (pc, sv) => mem.ReadByte(pc).IsOk && (sv == 0xFF || mem.ReadByte(pc - 1).OrDefault(0) == sv));
            if (!sr.IsOk) return sr;
        }
        Loop.PC = snapshot.ProgramCounter;
        return Result.Ok();
    }

    // ── Restart ───────────────────────────────────────────────────────────

    public override Result Restart()
    {
        if (Memory is null || Stack is null || Loop is null)
            return Result.Fail("Machine not booted.");

        var transcriptBit = (Memory.ReadWord(0x10).OrDefault(0) & 0x0001) != 0;

        Memory.Reset();
        Stack.Reset();
        _undoStack.Clear();
        _errorPolicy = null;   // fresh policy per game session
        WriteInterpreterHeader(Memory);

        if (transcriptBit)
            Memory.WriteWordUnchecked(0x10,
                (ushort)(Memory.ReadWord(0x10).OrDefault(0) | 0x0001));

        Loop.PC = Memory.Header.InitialPC;
        return Result.Ok();
    }

    // ── Verify ────────────────────────────────────────────────────────────

    public override Result<bool> Verify()
    {
        if (Memory is null) return Result<bool>.Fail("Machine not booted.");
        ushort sum = 0;
        for (var i = 64; i < Memory.Size; i++)
            sum += Memory.ReadByte(i).OrDefault(0);
        return Result<bool>.Ok(sum == Memory.Header.Checksum);
    }

    // ── Callbacks ─────────────────────────────────────────────────────────

    private Result DoRuntimeError(string msg)
    {
        _errorPolicy ??= new RuntimeErrorPolicy(
            _errorLevel,
            m => _io.Print($"[Runtime error: {m}]\n"));
        return _errorPolicy.Handle(msg);
    }

    private void DoTranscriptToggle(bool enable)
    {
        if (enable)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var path  = Path.Combine(_savePath, $"transcript_{_gameId}_{stamp}.txt");
            try
            {
                Directory.CreateDirectory(_savePath);
                _io.SetTranscript(
                    new StreamWriter(path, append: false, System.Text.Encoding.UTF8));
            }
            catch { }
        }
        else
        {
            _io.SetTranscript(null);
        }
    }

    private bool DoSave()
    {
        if (_quetzal is null || Memory is null) return false;
        var snap = CaptureSnapshot();
        if (!snap.IsOk) return false;
        var slots    = _quetzal.ListSlots(_gameId);
        var slotName = OnSavePrompt is not null ? OnSavePrompt(slots) : "save";   // null vom Picker = Abbruch
        if (slotName is null) return false;
        var original = Memory.GetOriginalDynamic();
        return _quetzal.Save(snap.Value!, original, _gameId, slotName).IsOk;
    }

    private bool DoRestore()
    {
        if (_quetzal is null || Memory is null) return false;
        var path = OnRestorePrompt is not null
            ? OnRestorePrompt(_quetzal.ListSlots(_gameId))
            : _quetzal.ListSlots(_gameId).FirstOrDefault()?.FilePath;
        if (path is null) return false;
        var original = Memory.GetOriginalDynamic();
        var snap = _quetzal.Load(path, original);
        return snap.IsOk && RestoreSnapshot(snap.Value!).IsOk;
    }

    private bool DoSaveUndo()
    {
        if (_undoSlots <= 0) return false;
        var snap = CaptureSnapshot();
        if (!snap.IsOk) return false;
        _undoStack.Add(snap.Value!);
        while (_undoStack.Count > _undoSlots)
            _undoStack.RemoveAt(0);
        return true;
    }

    private bool DoRestoreUndo()
    {
        if (_undoStack.Count == 0) return false;
        var snap = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        return RestoreSnapshot(snap).IsOk;
    }

    // ── Header ────────────────────────────────────────────────────────────

    protected virtual void WriteInterpreterHeader(MemoryManager mem)
    {
        var v = mem.Header.Version;

        mem.WriteByteUnchecked(0x1E, 4);           // interpreter: Amiga (WinFrotz-Standard, wie Windows Frotz)
        mem.WriteByteUnchecked(0x1F, (byte)'F');   // interpreter version (WinFrotz: 'F')
        mem.WriteByteUnchecked(0x32, 1);            // std revision 1.1
        mem.WriteByteUnchecked(0x33, 1);

        var w = _io.ScreenWidth  > 0 ? _io.ScreenWidth  : 80;
        var h = _io.ScreenHeight > 0 ? _io.ScreenHeight : 24;

        if (v >= 3)
        {
            mem.WriteByteUnchecked(0x20, (byte)h);
            mem.WriteByteUnchecked(0x21, (byte)w);
        }
        if (v >= 5)
        {
            mem.WriteWordUnchecked(0x22, (ushort)w);
            mem.WriteWordUnchecked(0x24, (ushort)h);
            mem.WriteByteUnchecked(0x26, 1);
            mem.WriteByteUnchecked(0x27, 1);
        }

        var flags1 = mem.ReadByte(0x01).OrDefault(0);
        if (v == 3)
            // Clear bits 4–6 (status-line-available, screen-splitting, variable-pitch);
            // set bit 5 (screen-splitting available) and bit 7 (timed keyboard input).
            flags1 = (byte)((flags1 & ~0x70) | 0x20 | 0x80);
        else if (v >= 4)
        {
            var cb = (byte)(_io.SupportsColor  ? 0x01 : 0x00);
            var sb = (byte)(_sound.IsAvailable ? 0x20 : 0x00);
            // Bit 0: colours; bits 2–4: bold/italic/fixed; bit 5: sound; bit 7: timed input.
            flags1 = (byte)((flags1 & 0x40) | cb | 0x1C | sb | 0x80);
        }
        mem.WriteByteUnchecked(0x01, flags1);

        if (!_sound.IsAvailable)
            mem.WriteWordUnchecked(0x10,
                (ushort)(mem.ReadWord(0x10).OrDefault(0) & ~0x0080));
    }
}

// ── NullIO ────────────────────────────────────────────────────────────────────

file sealed class NullIO : IZMachineIO
{
    public static readonly NullIO Instance = new();
    public int  ScreenWidth    => 80;
    public int  ScreenHeight   => 24;
    public bool SupportsColor  => false;
    public bool GameOwnsColors { get; set; }
    public void Print(string t)                    { }
    public void PrintLine()                        { }
    public void SetTextStyle(TextStyle s)          { }
    public void SetColor(ZColor f, ZColor b)       { }
    public void ShowStatusLine(string l, string r) { }
    public void SplitWindow(int n)                 { }
    public void SetWindow(int w)                   { }
    public void EraseWindow(int w)                 { }
    public void SetCursor(int r, int c)            { }
    public void SetBuffering(bool b)               { }
    public void SetTranscript(TextWriter? w)       { }
    public void SetCommandRecording(TextWriter? w) { }
    public void SetCommandPlayback(TextReader? r)  { }
    public Task<Result<string>> ReadLineAsync(int m, int t = 0, CancellationToken ct = default)
        => Task.FromResult(Result<string>.Ok(string.Empty));
    public Task<Result<char>> ReadCharAsync(int t = 0, CancellationToken ct = default)
        => Task.FromResult(Result<char>.Ok('\0'));
}
