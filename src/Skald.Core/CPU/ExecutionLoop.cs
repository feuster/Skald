using Skald.IO;
using Skald.Memory;
using Skald.Objects;
using Skald.Text;

namespace Skald.CPU;

/// <summary>
/// Fetch–decode–execute loop for Z-Machine versions 3, 4, and 5.
/// (Z-Machine Standard 1.1 §4, §6, §7, §8, §14, §15)
///
/// One call to Step() executes exactly one instruction.
/// Returns false when @quit is executed (game over).
/// </summary>
public sealed class ExecutionLoop
{
    private readonly MemoryManager    _mem;
    private readonly ZStack           _stack;
    private readonly OpcodeDispatcher _decoder;
    private readonly ObjectTree       _objects;
    private readonly ZsciiEncoder     _text;
    private readonly DictionaryParser _dict;
    private readonly IZMachineIO      _io;
    private readonly ISoundPlayer     _sound;

    /// <summary>
    /// Called by @save. Should capture a snapshot and persist it.
    /// Returns true if save succeeded (branch target for v3).
    /// </summary>
    public Func<bool>? OnSave { get; set; }

    /// <summary>
    /// Called by @restore. Should load and restore a snapshot.
    /// Returns true if restore succeeded.
    /// </summary>
    public Func<bool>? OnRestore { get; set; }

    /// <summary>
    /// Called by @save_undo. Should push an undo snapshot.
    /// Returns true if undo slot was available.
    /// </summary>
    public Func<bool>? OnSaveUndo { get; set; }

    /// <summary>
    /// Called by @restore_undo. Should pop and restore the last undo snapshot.
    /// Returns true if an undo snapshot was available.
    /// </summary>
    public Func<bool>? OnRestoreUndo { get; set; }

    // ── v6 graphic hooks (set by GraphicMachine after Boot) ───────────────────
    /// <summary>Returns raw PNG bytes for a Blorb picture, or null if unavailable.</summary>
    public Func<int, byte[]?>?           GetPictureData    { get; set; }
    /// <summary>Returns (width, height) in pixels for a picture, or null.</summary>
    public Func<int, (int w, int h)?>?   GetPictureDims    { get; set; }
    /// <summary>Returns total number of pictures in the Blorb file.</summary>
    public Func<int>?                    GetPictureCount   { get; set; }
    /// <summary>Returns the Blorb picture release number.</summary>
    public Func<int>?                    GetPictureRelease { get; set; }
    /// <summary>Z-Machine v6 window model. Null for v3/v4/v5/v8.</summary>
    public Skald.Graphics.WindowManager? Windows           { get; set; }

    /// <summary>
    /// Optional diagnostic trace sink (wired by the host to IoTrace.Log or
    /// equivalent). Skald.Core has no trace mechanism of its own -- this hook
    /// lets GraphicMachine forward window-opcode diagnostics (move_window,
    /// window_size, split_window, set_window) to whatever the host provides,
    /// without Skald.Core depending on Skald.Terminal. Null = no-op (zero
    /// overhead beyond one null check per call). Added to instrument the
    /// open Window-1-positioning question in CLAUDE.md section 0.3.
    /// </summary>
    public Action<string>? TraceLog { get; set; }

    /// <summary>
    /// Called by the execution loop for non-fatal runtime errors.
    /// Returns Fail only when ErrorLevel = Fatal.
    /// </summary>
    public Func<string, Result>? OnRuntimeError { get; set; }

    /// <summary>
    /// Called when @output_stream activates stream 2 (transcript on).
    /// The host should open a transcript file and call SetTranscript().
    /// </summary>
    public Action<bool>? OnTranscriptToggle { get; set; }

    // PC is a plain field so it can be passed by ref to Decode / ReadBranch
    public int PC;

    // Ring buffer of the last few decoded instructions (PC *before* decode,
    // opcode class, opcode number) — included in "Unknown opcode"/execution
    // error messages to make PC-desync bugs (a preceding instruction that
    // consumed the wrong number of operand/store/branch bytes) diagnosable
    // without external tooling.
    private const int TraceSize = 300;
    private int _win3Countdown;
    private readonly (int pc, OpcodeClass cls, int op, ushort[] ops)[] _trace = new (int, OpcodeClass, int, ushort[])[TraceSize];
    private int _traceIdx;

    private string DumpTrace()
    {
        var parts = new List<string>(TraceSize);
        for (var i = 0; i < TraceSize; i++)
        {
            var slot = _trace[(_traceIdx + i) % TraceSize];
            if (slot.ops is null) continue;
            var opsStr = string.Join(",", slot.ops);
            parts.Add($"0x{slot.pc:X}:{slot.cls}/0x{slot.op:X2}({opsStr})");
        }
        return string.Join(" -> ", parts);
    }

    // Output stream 3 stack (memory output, max 16 — Spec §7.1.2.1)
    private readonly record struct Stream3Slot(int BaseAddr, int WritePtr, int Width = 0, int PixelWidth = 0);
    private readonly Stack<Stream3Slot> _stream3       = new();
    private          int                _outputStreams  = 0x01;

    // SKALD_RANDOM_SEED fixiert den Seed (Walkthrough-Tests); sonst zeitbasiert
    private Random _rng = int.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var _seed) ? new Random(_seed) : new Random();

    public ExecutionLoop(
        MemoryManager    mem,
        ZStack           stack,
        OpcodeDispatcher decoder,
        ObjectTree       objects,
        ZsciiEncoder     text,
        DictionaryParser dict,
        IZMachineIO      io,
        ISoundPlayer     sound)
    {
        _mem     = mem;
        _stack   = stack;
        _decoder = decoder;
        _objects = objects;
        _text    = text;
        _dict    = dict;
        _io      = io;
        _sound   = sound;
    }

    // ── Main step ─────────────────────────────────────────────────────────

    private static readonly int[] _watchVars = (Environment.GetEnvironmentVariable("SKALD_WATCH_VARS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.Parse(s)).ToArray();
    private readonly ushort[] _watchLast = new ushort[_watchVars.Length];

    private static readonly bool _opTrace = Environment.GetEnvironmentVariable("SKALD_TRACE_OPS") == "1";

    public Result<bool> Step()
    {
        var pcBefore = PC;
        try
        {
            var instr = _decoder.Decode(ref PC);
            _trace[_traceIdx] = (pcBefore, instr.Class, instr.Opcode, instr.Operands);
        if (_win3Countdown > 0 && --_win3Countdown == 0) { try { System.IO.File.WriteAllText(@"C:\AI\Skald\trace-win3b.txt", DumpTrace()); } catch { } }
            _traceIdx = (_traceIdx + 1) % TraceSize;
            _opTraceNow = _opTrace && TraceLog is not null && Windows is not null && (Windows.Active == 1 || Environment.GetEnvironmentVariable("SKALD_TRACE_OPS_ALL") == "1");   // SKALD_TRACE_OPS=1: opcodes while the status window is active
            if (_opTraceNow)
                TraceLog!($"OP pc=0x{pcBefore:X} {instr.Class}:{instr.Opcode:X2} [{string.Join(",", instr.Operands)}] types={string.Concat(instr.Types.Select(t => t switch { OperandType.LargeConst => 'L', OperandType.SmallConst => 'S', OperandType.Variable => 'V', _ => '-' }))}");
            if (_watchVars.Length == 0 || TraceLog is null) return Execute(instr);
            var res = Execute(instr);
            for (var wi = 0; wi < _watchVars.Length; wi++)
            {
                var cur = _decoder.ReadVariable((ushort)_watchVars[wi]);
                if (cur != _watchLast[wi]) { TraceLog($"WATCH var=0x{_watchVars[wi]:X2} {(short)_watchLast[wi]} -> {(short)cur} at pc=0x{pcBefore:X} ({instr.Class}:{instr.Opcode:X2} [{string.Join(",", instr.Operands)}])"); _watchLast[wi] = cur; }
            }
            return res;
        }
        catch (ZMachineRestartException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result<bool>.Fail($"Execution error at PC=0x{PC:X}: {ex.Message} | trace: {DumpTrace()}");
        }
    }

    // ── Dispatch ──────────────────────────────────────────────────────────

    private Result<bool> Execute(Instruction instr)
    {
        var op  = instr.Opcode;
        var ops = instr.Operands;

        return (instr.Class, op) switch
        {
            (OpcodeClass.Op2, 0x01) => Op_Je(ops),
            (OpcodeClass.Op2, 0x02) => Op_Jl(ops),
            (OpcodeClass.Op2, 0x03) => Op_Jg(ops),
            (OpcodeClass.Op2, 0x04) => Op_DecChk(ops),
            (OpcodeClass.Op2, 0x05) => Op_IncChk(ops),
            (OpcodeClass.Op2, 0x06) => Op_Jin(ops),
            (OpcodeClass.Op2, 0x07) => Op_Test(ops),
            (OpcodeClass.Op2, 0x08) => Op_Or(ops),
            (OpcodeClass.Op2, 0x09) => Op_And(ops),
            (OpcodeClass.Op2, 0x0A) => Op_TestAttr(ops),
            (OpcodeClass.Op2, 0x0B) => Op_SetAttr(ops),
            (OpcodeClass.Op2, 0x0C) => Op_ClearAttr(ops),
            (OpcodeClass.Op2, 0x0D) => Op_Store(ops),
            (OpcodeClass.Op2, 0x0E) => Op_InsertObj(ops),
            (OpcodeClass.Op2, 0x0F) => Op_Loadw(ops),
            (OpcodeClass.Op2, 0x10) => Op_Loadb(ops),
            (OpcodeClass.Op2, 0x11) => Op_GetProp(ops),
            (OpcodeClass.Op2, 0x12) => Op_GetPropAddr(ops),
            (OpcodeClass.Op2, 0x13) => Op_GetNextProp(ops),
            (OpcodeClass.Op2, 0x14) => Op_Add(ops),
            (OpcodeClass.Op2, 0x15) => Op_Sub(ops),
            (OpcodeClass.Op2, 0x16) => Op_Mul(ops),
            (OpcodeClass.Op2, 0x17) => Op_Div(ops),
            (OpcodeClass.Op2, 0x18) => Op_Mod(ops),
            (OpcodeClass.Op2, 0x19) => Op_CallVs(ops),
            (OpcodeClass.Op2, 0x1A) => Op_CallVn(ops),
            (OpcodeClass.Op2, 0x1B) => Op_SetColour(ops),   // v5+
            (OpcodeClass.Op2, 0x1C) => Op_Throw(ops),        // v5+

            (OpcodeClass.Op1, 0x00) => Op_Jz(ops),
            (OpcodeClass.Op1, 0x01) => Op_GetSibling(ops),
            (OpcodeClass.Op1, 0x02) => Op_GetChild(ops),
            (OpcodeClass.Op1, 0x03) => Op_GetParent(ops),
            (OpcodeClass.Op1, 0x04) => Op_GetPropLen(ops),
            (OpcodeClass.Op1, 0x05) => Op_Inc(ops),
            (OpcodeClass.Op1, 0x06) => Op_Dec(ops),
            (OpcodeClass.Op1, 0x07) => Op_PrintAddr(ops),
            (OpcodeClass.Op1, 0x08) => Op_CallVs(ops),
            (OpcodeClass.Op1, 0x09) => Op_RemoveObj(ops),
            (OpcodeClass.Op1, 0x0A) => Op_PrintObj(ops),
            (OpcodeClass.Op1, 0x0B) => Op_Ret(ops),
            (OpcodeClass.Op1, 0x0C) => Op_Jump(ops),
            (OpcodeClass.Op1, 0x0D) => Op_PrintPaddr(ops),
            (OpcodeClass.Op1, 0x0E) => Op_Load(ops),
            (OpcodeClass.Op1, 0x0F) => _mem.Header.Version <= 4 ? Op_Not(ops) : Op_CallVn(ops),

            (OpcodeClass.Op0, 0x00) => Op_Rtrue(),
            (OpcodeClass.Op0, 0x01) => Op_Rfalse(),
            (OpcodeClass.Op0, 0x02) => Op_Print(),
            (OpcodeClass.Op0, 0x03) => Op_PrintRet(),
            (OpcodeClass.Op0, 0x04) => Continue(),
            (OpcodeClass.Op0, 0x05) => Op_Save(),
            (OpcodeClass.Op0, 0x06) => Op_Restore(),
            (OpcodeClass.Op0, 0x07) => Op_Restart(),
            (OpcodeClass.Op0, 0x08) => Op_RetPopped(),
            (OpcodeClass.Op0, 0x09) => Op_Pop(),
            (OpcodeClass.Op0, 0x0A) => Result<bool>.Ok(false),  // quit
            (OpcodeClass.Op0, 0x0B) => Op_NewLine(),
            (OpcodeClass.Op0, 0x0C) => Op_ShowStatus(),
            (OpcodeClass.Op0, 0x0D) => Op_Verify(),
            (OpcodeClass.Op0, 0x0F) => Continue(),              // piracy

            (OpcodeClass.Var, 0x00) => Op_CallVs(ops),
            (OpcodeClass.Var, 0x01) => Op_Storew(ops),
            (OpcodeClass.Var, 0x02) => Op_Storeb(ops),
            (OpcodeClass.Var, 0x03) => Op_PutProp(ops),
            (OpcodeClass.Var, 0x04) => Op_Read(ops),
            (OpcodeClass.Var, 0x05) => Op_PrintChar(ops),
            (OpcodeClass.Var, 0x06) => Op_PrintNum(ops),
            (OpcodeClass.Var, 0x07) => Op_Random(ops),
            (OpcodeClass.Var, 0x08) => Op_Push(ops),
            (OpcodeClass.Var, 0x09) => Op_Pull(ops),
            (OpcodeClass.Var, 0x0A) => Op_SplitWindow(ops),
            (OpcodeClass.Var, 0x0B) => Op_SetWindow(ops),
            (OpcodeClass.Var, 0x0C) => Op_CallVs(ops),
            (OpcodeClass.Var, 0x0D) => Op_EraseWindow(ops),
            (OpcodeClass.Var, 0x0E) => Op_EraseLine(ops),
            (OpcodeClass.Var, 0x0F) => Op_SetCursor(ops),
            (OpcodeClass.Var, 0x10) => Op_GetCursor(ops),
            (OpcodeClass.Var, 0x11) => Op_SetTextStyle(ops),
            (OpcodeClass.Var, 0x12) => Op_BufferMode(ops),
            (OpcodeClass.Var, 0x13) => Op_OutputStream(ops),
            (OpcodeClass.Var, 0x14) => Op_InputStream(ops),
            (OpcodeClass.Var, 0x15) => Op_SoundEffect(ops),
            (OpcodeClass.Var, 0x16) => Op_ReadChar(ops),
            (OpcodeClass.Var, 0x17) => Op_ScanTable(ops),
            (OpcodeClass.Var, 0x18) => Op_Not(ops),
            (OpcodeClass.Var, 0x19) => Op_CallVn(ops),
            (OpcodeClass.Var, 0x1A) => Op_CallVn(ops),
            (OpcodeClass.Var, 0x1B) => Op_Tokenise(ops),
            (OpcodeClass.Var, 0x1C) => Op_EncodeText(ops),
            (OpcodeClass.Var, 0x1D) => Op_CopyTable(ops),
            (OpcodeClass.Var, 0x1E) => Op_PrintTable(ops),
            (OpcodeClass.Var, 0x1F) => Op_CheckArgCount(ops),

            // EXT opcodes (Z-Machine Standard 1.1 §15.2)
            // NOTE: opcodes are ordered by their SPEC numbers, which differ
            // from earlier incorrect assignments. draw_picture is 0x05 (not 0x0D).
            (OpcodeClass.Ext, 0x00) => Op_Save(),               // save (v5 EXT form)
            (OpcodeClass.Ext, 0x01) => Op_Restore(),            // restore (v5 EXT form)
            (OpcodeClass.Ext, 0x02) => Op_LogShift(ops),        // log_shift
            (OpcodeClass.Ext, 0x03) => Op_ArtShift(ops),        // art_shift
            (OpcodeClass.Ext, 0x04) => Op_SetFont(ops),         // set_font
            (OpcodeClass.Ext, 0x05) => Op_DrawPicture(ops),     // draw_picture (v6)
            (OpcodeClass.Ext, 0x06) => Op_PictureData(ops),     // picture_data (v6)
            (OpcodeClass.Ext, 0x07) => Op_ErasePicture(ops),    // erase_picture (v6)
            (OpcodeClass.Ext, 0x08) => Op_SetMargins(ops),      // set_margins (v6)
            (OpcodeClass.Ext, 0x09) => Op_SaveUndo(),           // save_undo
            (OpcodeClass.Ext, 0x0A) => Op_RestoreUndo(),        // restore_undo
            (OpcodeClass.Ext, 0x0B) => Op_PrintUnicode(ops),    // print_unicode
            (OpcodeClass.Ext, 0x0C) => Op_CheckUnicode(ops),    // check_unicode
            (OpcodeClass.Ext, 0x0D) => Op_SetTrueColour(ops),   // set_true_colour (Standard 1.1)
            (OpcodeClass.Ext, 0x10) => Op_MoveWindow(ops),      // move_window (v6)
            (OpcodeClass.Ext, 0x11) => Op_WindowSize(ops),      // window_size (v6)
            (OpcodeClass.Ext, 0x12) => Op_WindowStyle(ops),     // window_style (v6)
            (OpcodeClass.Ext, 0x13) => Op_GetWindProp(ops),     // get_wind_prop (v6)
            (OpcodeClass.Ext, 0x14) => Op_ScrollWindow(ops),    // scroll_window (v6)
            (OpcodeClass.Ext, 0x15) => Op_PopStack(ops),        // pop_stack (v6)
            (OpcodeClass.Ext, 0x16) => Op_ReadMouse(ops),       // read_mouse (v6)
            (OpcodeClass.Ext, 0x17) => Op_MouseWindow(ops),     // mouse_window (v6)
            (OpcodeClass.Ext, 0x18) => Op_PushStack(ops),       // push_stack (v6)
            (OpcodeClass.Ext, 0x19) => Op_PutWindProp(ops),     // put_wind_prop (v6)
            (OpcodeClass.Ext, 0x1A) => Op_PrintForm(ops),       // print_form (v6)
            (OpcodeClass.Ext, 0x1B) => Op_MakeMenu(ops),        // make_menu (v6)
            (OpcodeClass.Ext, 0x1C) => Continue(),              // picture_table (preload hint)
            (OpcodeClass.Ext, 0x1D) => Op_Gestalt(ops),         // gestalt / buffer_screen
            (OpcodeClass.Ext, _)    => Continue(),

            _ => HandleUnknownOpcode(instr),
        };
    }

    // ── 2OP ───────────────────────────────────────────────────────────────

    private Result<bool> Op_Je(ushort[] ops)
    {
        var match = (ops.Length > 1 && ops[0] == ops[1])
                 || (ops.Length > 2 && ops[0] == ops[2])
                 || (ops.Length > 3 && ops[0] == ops[3]);
        return DoBranch(match);
    }

    private Result<bool> Op_Jl(ushort[] ops) => DoBranch((short)ops[0] < (short)ops[1]);
    private Result<bool> Op_Jg(ushort[] ops) => DoBranch((short)ops[0] > (short)ops[1]);

    private Result<bool> Op_DecChk(ushort[] ops)
    {
        var varNum = ops[0];
        var val    = (short)(_decoder.ReadVariable(varNum) - 1);
        _decoder.WriteVariable(varNum, (ushort)val);
        return DoBranch(val < (short)ops[1]);
    }

    private Result<bool> Op_IncChk(ushort[] ops)
    {
        var varNum = ops[0];
        var val    = (short)(_decoder.ReadVariable(varNum) + 1);
        _decoder.WriteVariable(varNum, (ushort)val);
        return DoBranch(val > (short)ops[1]);
    }

    private Result<bool> Op_Jin(ushort[] ops)   => DoBranch(_objects.GetParent(ops[0]) == ops[1]);
    private Result<bool> Op_Test(ushort[] ops)  => DoBranch((ops[0] & ops[1]) == ops[1]);
    private Result<bool> Op_Or(ushort[] ops)    { Store((ushort)(ops[0] | ops[1])); return Continue(); }
    private Result<bool> Op_And(ushort[] ops)   { Store((ushort)(ops[0] & ops[1])); return Continue(); }

    private Result<bool> Op_TestAttr(ushort[] ops) => DoBranch(_objects.TestAttribute(ops[0], ops[1]));
    private Result<bool> Op_SetAttr(ushort[] ops)   { _objects.SetAttribute(ops[0], ops[1]);  return Continue(); }
    private Result<bool> Op_ClearAttr(ushort[] ops) { _objects.ClearAttribute(ops[0], ops[1]); return Continue(); }

    private Result<bool> Op_Store(ushort[] ops)
    {
        _decoder.WriteVariable(ops[0], ops[1]);
        return Continue();
    }

    private Result<bool> Op_InsertObj(ushort[] ops) { _objects.InsertObject(ops[0], ops[1]); return Continue(); }
    private Result<bool> Op_Loadw(ushort[] ops)     { Store(_mem.ReadWord(ops[0] + ops[1] * 2).OrDefault(0)); return Continue(); }
    private Result<bool> Op_Loadb(ushort[] ops)     { Store(_mem.ReadByte(ops[0] + ops[1]).OrDefault(0)); return Continue(); }
    private Result<bool> Op_GetProp(ushort[] ops)     { Store(_objects.GetProperty(ops[0], ops[1])); return Continue(); }
    private Result<bool> Op_GetPropAddr(ushort[] ops) { Store((ushort)_objects.GetPropertyAddr(ops[0], ops[1])); return Continue(); }
    private Result<bool> Op_GetNextProp(ushort[] ops) { Store((ushort)_objects.GetNextProperty(ops[0], ops[1])); return Continue(); }

    private Result<bool> Op_Add(ushort[] ops) { Store((ushort)((short)ops[0] + (short)ops[1])); return Continue(); }
    private Result<bool> Op_Sub(ushort[] ops) { Store((ushort)((short)ops[0] - (short)ops[1])); return Continue(); }
    private Result<bool> Op_Mul(ushort[] ops) { Store((ushort)((short)ops[0] * (short)ops[1])); return Continue(); }

    private Result<bool> Op_Div(ushort[] ops)
    {
        if (ops[1] == 0) return Result<bool>.Fail($"Division by zero (@div) at PC=0x{PC:X} | trace: {DumpTrace()}");
        Store((ushort)((short)ops[0] / (short)ops[1]));
        return Continue();
    }

    private Result<bool> Op_Mod(ushort[] ops)
    {
        if (ops[1] == 0) return Result<bool>.Fail($"Division by zero (@mod) at PC=0x{PC:X} | trace: {DumpTrace()}");
        Store((ushort)((short)ops[0] % (short)ops[1]));
        return Continue();
    }

    // ── 1OP ───────────────────────────────────────────────────────────────

    private Result<bool> Op_Jz(ushort[] ops) => DoBranch(ops[0] == 0);

    private Result<bool> Op_GetSibling(ushort[] ops)
    {
        var sib = (ushort)_objects.GetSibling(ops[0]);
        Store(sib);
        return DoBranch(sib != 0);
    }

    private Result<bool> Op_GetChild(ushort[] ops)
    {
        var child = (ushort)_objects.GetChild(ops[0]);
        Store(child);
        return DoBranch(child != 0);
    }

    private Result<bool> Op_GetParent(ushort[] ops)  { Store((ushort)_objects.GetParent(ops[0])); return Continue(); }
    private Result<bool> Op_GetPropLen(ushort[] ops) { Store((ushort)_objects.GetPropertyLen(ops[0])); return Continue(); }

    private Result<bool> Op_Inc(ushort[] ops) { _decoder.WriteVariable(ops[0], (ushort)(_decoder.ReadVariable(ops[0]) + 1)); return Continue(); }
    private Result<bool> Op_Dec(ushort[] ops) { _decoder.WriteVariable(ops[0], (ushort)(_decoder.ReadVariable(ops[0]) - 1)); return Continue(); }

    private Result<bool> Op_PrintAddr(ushort[] ops)  { Output(_text.Decode(ops[0])); return Continue(); }
    private Result<bool> Op_RemoveObj(ushort[] ops)  { _objects.RemoveObject(ops[0]); return Continue(); }

    private Result<bool> Op_PrintObj(ushort[] ops)
    {
        var propAddr = _objects.GetPropTableAddr(ops[0]);
        if (propAddr != 0) Output(_text.Decode(propAddr + 1));
        return Continue();
    }

    private Result<bool> Op_Ret(ushort[] ops) => DoReturn(ops[0]);
    private Result<bool> Op_RetPopped()       => DoReturn(_stack.Pop());

    private Result<bool> Op_Jump(ushort[] ops)
    {
        PC += (short)ops[0] - 2;
        return Continue();
    }

    private Result<bool> Op_PrintPaddr(ushort[] ops) { Output(_text.Decode(_mem.ResolveStringAddress(ops[0]))); return Continue(); }
    private Result<bool> Op_Load(ushort[] ops) { Store(_decoder.ReadVariable(ops[0])); return Continue(); }
    private Result<bool> Op_Not(ushort[] ops)  { Store((ushort)~ops[0]); return Continue(); }

    // ── 0OP ───────────────────────────────────────────────────────────────

    private Result<bool> Op_Rtrue()  => DoReturn(1);
    private Result<bool> Op_Rfalse() => DoReturn(0);

    private Result<bool> Op_Print()
    {
        Output(_text.Decode(PC, out var end));
        PC = end;
        return Continue();
    }

    private Result<bool> Op_PrintRet()
    {
        Output(_text.Decode(PC, out var end));
        PC = end;
        NewLine();
        return DoReturn(1);
    }

    private Result<bool> Op_Save()
    {
        if (_mem.Header.Version <= 4)
        {
            // @save is a branch instruction in v3/v4.
            // Quetzal §IFhd: saved PC = address of instruction executed AFTER save completes.
            // For a successful save (branch taken) that is the BRANCH TARGET — NOT the
            // branch-byte address that PC currently points to.
            // Pre-read branch bytes so CaptureSnapshot() sees the correct PC.
            var (branchIfTrue, offset) = _decoder.ReadBranch(ref PC);
            var pcFallThrough = PC;                              // PC after branch bytes
            int pcTaken = offset < 2 ? pcFallThrough : PC + offset - 2;

            // Point PC at the “save succeeded” path before invoking OnSave
            PC = branchIfTrue ? pcTaken : pcFallThrough;

            var ok   = OnSave?.Invoke() ?? false;
            bool taken = (ok == branchIfTrue);
            if (taken)
            {
                if (offset == 0) return DoReturn(0);
                if (offset == 1) return DoReturn(1);
                PC = pcTaken;
            }
            else
            {
                PC = pcFallThrough;
            }
            return Continue();
        }

        // v5+: pre-read store variable byte BEFORE calling OnSave
        // so the snapshot captures the instruction AFTER the complete @save encoding.
        {
            var storeVar = _mem.ReadByte(PC++).OrDefault(0);
            var ok       = OnSave?.Invoke() ?? false;
            _decoder.WriteVariable(storeVar, ok ? (ushort)1 : (ushort)0);
            return Continue();
        }
    }

    private Result<bool> Op_Restore()
    {
        if (_mem.Header.Version <= 4)
        {
            // On failure  : DoBranch reads @restore's branch bytes (PC unchanged).
            // On success  : RestoreSnapshot already replaced PC with the snapshot PC
            //               (= @save’s branch target after our Op_Save fix).
            //               Do NOT read @restore’s branch bytes — we’re no longer there.
            var ok = OnRestore?.Invoke() ?? false;
            if (!ok) return DoBranch(false);
            return Continue();   // PC already replaced by snapshot
        }

        // v5+: pre-read store variable BEFORE restoring so we don’t accidentally
        // read from the (post-restore) wrong PC location.
        {
            var storeVar = _mem.ReadByte(PC++).OrDefault(0);
            var ok       = OnRestore?.Invoke() ?? false;
            // 2 = restored ok (stored in @save's result variable at PC-1, Bug #111), 0 = failed (own variable)
            _decoder.WriteVariable(ok ? _mem.ReadByte(PC - 1).OrDefault(0) : storeVar, ok ? (ushort)2 : (ushort)0);
            return Continue();
        }
    }

    private Result<bool> Op_Restart()
    {
        throw new ZMachineRestartException();
    }

    private Result<bool> Op_Pop()
    {
        // Standard 1.1 §15 "pop"/"catch": 0OP:9 means completely different things
        // depending on version -- another version-conditional-opcode trap (same
        // class of bug as Bug #54's "pull"; see that fix's comment for the
        // general pattern this project keeps running into).
        //   v1-4: "pop" -- discards the top of the game stack. No store byte.
        //   v5+:  "catch -> (result)" -- captures an opaque value representing
        //         the current call-frame depth, for a later "throw" to unwind
        //         to. This IS a store opcode: a store byte follows, exactly
        //         like every other store opcode, even though there are no
        //         operands to read first.
        // Before this fix, v5+ always ran the v1-4 "pop" branch: no store byte
        // was ever consumed, leaving PC one byte short of the true next
        // instruction -- the same PC-misalignment/garbage-decode symptom as
        // Bug #54, just for a different opcode. Confirmed via SKALD_IO_TRACE
        // on Zork Zero's "dive" handler: trace ends in "...->Op0/0x09()->
        // Op1/0x0C(40965)", then "Unknown opcode: class=Op2 op=0x00" a few
        // bytes later -- Op_Jump's OWN formula (PC += offset - 2) is correct
        // and lands exactly where its (garbage, one-byte-shifted) operand
        // says to; the actual corruption originates one instruction earlier,
        // at this "pop"/"catch" opcode. See CLAUDE.md Bug #56.
        if (_mem.Header.Version >= 5)
        {
            Store((ushort)_stack.FrameDepth);
            return Continue();
        }

        if (_stack.EvalDepth > 0) _stack.Pop();
        return Continue();
    }

    private Result<bool> Op_NewLine()    { NewLine(); return Continue(); }
    private Result<bool> Op_ShowStatus() { UpdateStatusLine(); return Continue(); }

    private Result<bool> Op_Verify()
    {
        ushort sum = 0;
        for (var i = 64; i < _mem.Size; i++)
            sum += _mem.ReadByte(i).OrDefault(0);
        return DoBranch(sum == _mem.Header.Checksum);
    }

    // ── VAR ───────────────────────────────────────────────────────────────

    private Result<bool> Op_CallVs(ushort[] ops)
    {
        if (ops.Length == 0 || ops[0] == 0) { Store(0); return Continue(); }
        var storeVar = _mem.ReadByte(PC++).OrDefault(0);
        return EnterRoutine(_mem.ResolveRoutineAddress(ops[0]), ops[1..], storeVar);
    }

    private Result<bool> Op_CallVn(ushort[] ops)
    {
        if (ops.Length == 0 || ops[0] == 0) return Continue();
        return EnterRoutine(_mem.ResolveRoutineAddress(ops[0]), ops[1..], 0xFF);
    }

    private Result<bool> Op_Storew(ushort[] ops) { _mem.WriteWord(ops[0] + ops[1] * 2, ops[2]); return Continue(); }
    private Result<bool> Op_Storeb(ushort[] ops) { _mem.WriteByte(ops[0] + ops[1], (byte)ops[2]); return Continue(); }

    private Result<bool> Op_PutProp(ushort[] ops)
    {
        var r = _objects.SetProperty(ops[0], ops[1], ops[2]);
        return r.IsOk ? Continue() : Result<bool>.Fail(r.Error);
    }

    private Result<bool> Op_Read(ushort[] ops)
    {
        ServiceSoundCallback();
        UpdateStatusLine();
        var textBuf  = ops[0];
        var parseBuf = ops.Length > 1 ? (int)ops[1] : 0;
        // v5+: ops[2]=timeout (tenths of second), ops[3]=routine addr (callback)
        var timeoutTenths = (_mem.Header.Version >= 5 && ops.Length > 2) ? ops[2] : 0;
        var timeoutMs     = timeoutTenths > 0 ? timeoutTenths * 100 : 0;
        var maxChars      = _mem.ReadByte(textBuf).OrDefault(80);

        TraceLog?.Invoke($"Op_Read timeoutTenths={timeoutTenths} routine={(ops.Length > 3 ? ops[3] : 0)} maxChars={maxChars}");
        var inputResult = _io.ReadLineAsync(maxChars, timeoutMs).GetAwaiter().GetResult(); Windows?.ResetLineCounts();
        var input       = (inputResult.IsOk ? inputResult.Value! : string.Empty).ToLowerInvariant();

        // Echo input to screen (TerminalIO already echoes via Console.ReadLine,
        // but WebSocketIO needs explicit echo for the game output stream)
        // The IO layer handles echoing internally — no extra Print() call needed here.

        if (_mem.Header.Version <= 4)
        {
            // v1–v4: characters start at buf[1], null-terminated, no separate count byte.
            // (Z-Machine Standard 1.1 §7.1.1: only v5+ has a pre-fill count at buf[1].)
            for (var i = 0; i < input.Length; i++)
                _mem.WriteByte(textBuf + 1 + i, (byte)ZsciiEncoder.CharToZscii(input[i]));
            _mem.WriteByte(textBuf + 1 + input.Length, 0);
        }
        else
        {
            // v5: buf[1] = pre-filled count; existing chars start at buf[2]
            var preFilled = _mem.ReadByte(textBuf + 1).OrDefault(0);

            // Display pre-filled text so the player sees it
            if (preFilled > 0)
            {
                var preText = new System.Text.StringBuilder();
                for (var i = 0; i < preFilled; i++)
                {
                    var b = _mem.ReadByte(textBuf + 2 + i).OrDefault(0);
                    preText.Append(ZsciiEncoder.ZsciiToChar(b));
                }
                _io.Print(preText.ToString());
            }

            for (var i = 0; i < input.Length; i++)
                _mem.WriteByte(textBuf + 2 + preFilled + i,
                    (byte)ZsciiEncoder.CharToZscii(input[i]));
            _mem.WriteByte(textBuf + 2 + preFilled + input.Length, 0);
            // Spec §7.1.1: after successful read, buf[1] must hold the total
            // number of characters now in the buffer (pre-filled + newly typed).
            _mem.WriteByte(textBuf + 1, (byte)(preFilled + input.Length));
        }

        if (parseBuf != 0)
            _dict.Tokenise(input, parseBuf, _mem.Header.DictionaryAddr);
        if (parseBuf != 0 && TraceLog is not null)
            foreach (var tw in input.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                TraceLog("Tokenise " + _dict.DescribeLookup(tw.TrimEnd('.', ',', '!', '?'), _mem.Header.DictionaryAddr));

        if (Environment.GetEnvironmentVariable("SKALD_DEBUG_TOKENISE") == "1")
            Console.Error.WriteLine($"[DBG Op_Read] textBuf={textBuf} parseBuf={parseBuf} input='{input}' len={input.Length}");

        // v5+: store terminating character (13=Enter, 0=timeout)
        if (_mem.Header.Version >= 5)
            Store(input.Length == 0 && timeoutMs > 0 ? (ushort)0 : (ushort)13);

        return Continue();
    }

    private Result<bool> Op_PrintChar(ushort[] ops)
    {
        var ch = ZsciiEncoder.ZsciiToChar(ops[0]);
        if (ch != '\0') Output(ops[0] == 11 ? "  " : ch.ToString());   // ZSCII 11 sentence space -> two spaces
        return Continue();
    }
    private Result<bool> Op_PrintNum(ushort[] ops)  { Output(((short)ops[0]).ToString()); return Continue(); }

    private Result<bool> Op_Random(ushort[] ops)
    {
        var range = (short)ops[0];
        if (range <= 0)
        {
            // range == 0: re-seed from system time ("truly random" mode)
            // range  < 0: predictable seed equal to |range| (for testing)
            _rng = range == 0 ? new Random() : new Random(-range);
            Store(0);
            return Continue();
        }
        Store((ushort)_rng.Next(1, range + 1));
        return Continue();
    }

    private Result<bool> Op_Push(ushort[] ops) { _stack.Push(ops[0]); return Continue(); }

    private Result<bool> Op_Pull(ushort[] ops)
    {
        // Standard 1.1 §15 "pull": the operand's MEANING and whether this
        // instruction stores a result depends on the Z-Machine version --
        // a classic version-conditional-opcode trap (this exact class of bug
        // already bit Op_SetCursor/Op_SplitWindow differently, see Bug #39/#48).
        //   v1-5: "pull (variable)" -- ops[0] IS the destination variable
        //         number directly. No separate store byte follows.
        //   v6:   "pull stack -> (result)" -- ops[0] is a STACK TABLE address
        //         (0 = the game's own stack); the popped value is written to
        //         a variable given by a TRAILING STORE BYTE, exactly like
        //         add/loadw/and every other store opcode.
        // Before this fix, v6 always ran the v1-5 branch: ops[0] (a stack
        // TABLE ADDRESS, not a variable number) was passed straight to
        // WriteVariable, AND the trailing store byte was never consumed --
        // leaving PC one byte short of where the NEXT instruction actually
        // starts. Every subsequent decode in the same routine call then
        // silently reads garbage as if it were a fresh opcode, eventually
        // surfacing as an unrelated "Unknown opcode" crash many instructions
        // later (confirmed via SKALD_IO_TRACE on ZorkZero's "south" handler --
        // see CLAUDE.md Bug #54 for the full trace).
        //
        // Bug #57 follow-up: the "stack" operand can ALSO be omitted entirely
        // (0 operands) -- "otherwise it is the game's stack" in the spec text
        // covers both operand==0 AND operand-omitted, exactly like push_stack's
        // own optional stack operand a few lines below. The first fix's
        // "ops[0]" access crashed with an uncaught IndexOutOfRangeException
        // the moment a real game (Zork Zero's "dive" handler) actually used
        // the zero-operand form -- confirmed via a from-scratch disassembly
        // and a from-scratch Python re-simulation of the exact story bytes,
        // both independently reaching this same zero-operand "pull" as the
        // CORRECT next instruction (not misaligned garbage): the two dec_chk
        // branches immediately before it were verified byte-for-byte to
        // legitimately fall through here given the actual argument value in
        // play, so this is real, reachable game code, not decoder drift.
        // only V6: V7/V8 are V5 with bigger stories ("pull (variable)", no store byte); ">= 6" broke Inform 7 .z8 games
        if (_mem.Header.Version == 6)
        {
            var stackAddr = ops.Length > 0 ? (int)ops[0] : 0;
            var value = stackAddr == 0
                ? _stack.Pop()
                : PopUserStack(stackAddr);
            if (Environment.GetEnvironmentVariable("SKALD_DEBUG_TOKENISE") == "1")
                Console.Error.WriteLine($"[DBG pull] stackAddr={stackAddr} poppedValue={value} PC=0x{PC:X}");
            Store(value);
            return Continue();
        }

        _decoder.WriteVariable(ops[0], _stack.Pop());
        return Continue();
    }

    /// <summary>
    /// Pops a value off a v6 user-defined stack (Standard 1.1 §6.9.3): a table
    /// with a SINGLE header word (spare/free slot count, starting at the
    /// table's capacity and decreasing as values are pushed), immediately
    /// followed by the free words and then the pushed values, most-recently-
    /// pushed first. This must mirror Op_PushStack's (EXT 0x18, above) layout
    /// exactly -- see the fix note there (Bug #58) for why the previous
    /// two-word-header assumption was wrong.
    /// </summary>
    private ushort PopUserStack(int stackAddr)
    {
        var spare = (int)_mem.ReadWord(stackAddr).OrDefault(0);
        var value = _mem.ReadWord(stackAddr + (spare + 1) * 2).OrDefault(0);
        _mem.WriteWord(stackAddr, (ushort)(spare + 1));
        return value;
    }

    private Result<bool> Op_SplitWindow(ushort[] ops)
    {
        _io.SplitWindow(ops[0]);
        Windows?.TileSplit((int)ops[0]);
        NotifyLayout();
        TraceLog?.Invoke($"Op_SplitWindow lines={ops[0]} -> win1={DescribeWin(1)} win0={DescribeWin(0)}");
        return Continue();
    }
    private Result<bool> Op_SetWindow(ushort[] ops)
    {
        _io.SetWindow(ops[0]);
        Windows?.SetActive(ops[0]);
        if (ops[0] == 3 && Environment.GetEnvironmentVariable("SKALD_TRACE_WIN3") == "1") { _win3Countdown = 70; try { System.IO.File.WriteAllText(@"C:\AI\Skald\trace-win3.txt", DumpTrace()); } catch { } }
        ApplyTextStyle();
        TraceLog?.Invoke($"Op_SetWindow win={ops[0]}");
        return Continue();
    }
    private Result<bool> Op_EraseWindow(ushort[] ops)
    {
        var w = (short)ops[0];
        if (w == -3 && _mem.Header.Version == 6 && Windows is not null) w = (short)Windows.ActiveWindow;   // Frotz winarg0: V6 -3 = current window
        _io.EraseWindow(w); Windows?.ResetLineCounts(w < 0 ? -1 : w); return Continue();
    }
    private Result<bool> Op_SetCursor(ushort[] ops)
    {
        if (ops.Length < 1) return Continue();
        var row = (short)ops[0];
        var col = ops.Length > 1 ? (short)ops[1] : (short)0;
        // Column (and, per spec, only the column) may legitimately be negative
        // in Version 6 — interpreted as a signed 16-bit value. The Standard only
        // documents row=-1/-2 as a cursor-visibility toggle, but real V6 games
        // (Zork Zero's status line among them) also pass a negative COLUMN to
        // mean "N units in from the RIGHT edge of the window", used for
        // right-justifying text like a score display. Passing the raw unsigned
        // ushort straight to Console.SetCursorPosition (as this used to do)
        // produced values like 65527 and threw, leaving the cursor stuck at its
        // previous position so the next Print() landed in the wrong place
        // entirely (see Bug #39). The actual right-edge resolution happens in
        // TerminalGraphicIO.SetCursor, which knows the window's width.
        _io.SetCursor(row, col);
        Windows?.SetCursor(row, col);
        return Continue();
    }
    // V6: Frotz haelt set_text_style je Fenster (cwp->style) und stellt es bei set_window wieder her (Shogun: Reverse der Statuszeile darf nicht in Fenster 0 durchschlagen).
    private readonly ushort[] _userTextStyle = new ushort[8];
    private int StyleWin => _mem.Header.Version == 6 && Windows is not null ? Math.Clamp(Windows.Active, 0, 7) : 0;
    // Bug #98: Frotz refresh_text_style = set_text_style OR window prop 10 of the active window (bold room heading).
    private void ApplyTextStyle()
    {
        var ws = Windows is null ? 0 : Windows.Get(Windows.Active, Skald.Graphics.WindowManager.P_TEXT_STYLE);
        // Frotz: the font is per window and separate from the style; font 4 renders fixed regardless of set_text_style
        var font = _font[StyleWin];
        _io.SetTextStyle((TextStyle)(_userTextStyle[StyleWin] | (ushort)(ws & 0xF)) | (font == 4 ? TextStyle.Fixed : 0));
        var gfx = font == 3 && _mem.Header.Version >= 5;   // font 3 = Infocom character graphics (V6 Journey frame, V5 Beyond Zork arrows/bars)
        // Hosts that draw font 3 themselves (web canvas) get the raw codes; otherwise map to box drawing
        _graphicsFont = (_io as Skald.IO.IGraphicIO)?.SetGraphicsFont(gfx) == true ? false : gfx;
    }
    private readonly int[] _font = { 1, 1, 1, 1, 1, 1, 1, 1 };
    private Result<bool> Op_SetTextStyle(ushort[] ops) { _userTextStyle[StyleWin] = ops[0]; ApplyTextStyle(); return Continue(); }
    private Result<bool> Op_InputStream(ushort[] ops)
    {
        // input_stream number (§10.3)
        // 0 = keyboard, 1 = command playback file
        var stream = ops[0];
        if (stream == 0)
            _io.SetCommandPlayback(null);   // stop playback, back to keyboard
        // stream 1: caller must open the file; we signal via SetCommandPlayback
        // For now: no-op for stream 1 (playback not yet wired to a file)
        return Continue();
    }

    private Result<bool> Op_BufferMode(ushort[] ops)   { _io.SetBuffering(ops[0] != 0); return Continue(); }

    private Result<bool> Op_OutputStream(ushort[] ops)
    {
        var stream = (short)ops[0];
        switch (stream)
        {
            case  1: _outputStreams |=  0x01; break;
            case -1: _outputStreams &= ~0x01; break;
            case  2:
                _outputStreams |=  0x02;
                // Flags2 bit 0: transcript active (survives @restore)
                _mem.WriteWordUnchecked(0x10,
                    (ushort)(_mem.ReadWord(0x10).OrDefault(0) | 0x0001));
                OnTranscriptToggle?.Invoke(true);
                break;
            case -2:
                _outputStreams &= ~0x02;
                _mem.WriteWordUnchecked(0x10,
                    (ushort)(_mem.ReadWord(0x10).OrDefault(0) & ~0x0001));
                OnTranscriptToggle?.Invoke(false);
                break;
            case  3:
                if (ops.Length > 1 && _stream3.Count < 16)
                {
                    var addr = ops[1];
                    _mem.WriteWord(addr, 0);
                    _stream3.Push(new Stream3Slot(addr, addr + 2, ops.Length > 2 ? 1 : 0));   // any 3-operand (v6 table) form -> zero-terminated
                    _outputStreams |= 0x04;
                }
                break;
            case -3:
                if (_stream3.Count > 0)
                {
                    var closed = _stream3.Pop();
                    // V6: header word 0x30 (H_LINE_WIDTH) = total pixel width of the text sent to the closed stream 3; Shogun's status line right-aligns Score/Moves with it (WinFrotz: redirect.c memory_close).
                    if (_mem.Header.Version == 6) _mem.WriteWordUnchecked(0x30, (ushort)closed.PixelWidth);
                }
                if (_stream3.Count == 0) _outputStreams &= ~0x04;
                break;
        }
        return Continue();
    }

    private int _soundRoutine, _soundAge;

    /// <summary>
    /// Modell "Sound ist beim naechsten Eingabeprompt fertig": die Sound-Ende-Routine laeuft einen Eingabeprompt nach dem Start
    /// (wie in WinFrotz, wo der Sample waehrend der Spielerpause endet). Verzoegert um eine Anfrage, damit ein direkt folgendes
    /// "[Press any key]" den laufenden Sound noch sieht.
    /// </summary>
    private void ServiceSoundCallback()
    {
        if (_soundRoutine == 0) return;
        if (_soundAge++ < 1) return;
        var r = _soundRoutine; _soundRoutine = 0;
        CallInterrupt(r);
    }

    private Result<bool> Op_SoundEffect(ushort[] ops)
    {
        if (ops.Length == 0) { _sound.Play(1, 255, 1); return Continue(); }
        var num    = ops[0];
        var effect = ops.Length > 1 ? ops[1] : 2;
        var vol    = ops.Length > 2 ? (ops[2] & 0xFF) : 255;
        var rep    = ops.Length > 2 ? ((ops[2] >> 8) & 0xFF) : 0;
        switch (effect)
        {
            case 1: _sound.Prepare(num); break;
            case 2:
                _sound.Play(num, vol, rep);
                // V5 sound_effect routine = "sound finished"-Interrupt (Frotz end_of_sound -> direct_call). Endlos-Loops (255) enden nie.
                if (ops.Length > 3 && ops[3] != 0 && rep != 255) { _soundRoutine = ops[3]; _soundAge = 0; }
                break;
            case 3: _sound.Stop(num); break;
        }
        return Continue();
    }

    private Result<bool> Op_ReadChar(ushort[] ops)
    {
        ServiceSoundCallback();
        // read_char 1 [timeout routine]  (Z-Machine Standard 1.1 §10.4)
        // ops[0] = input device (always 1 = keyboard)
        // ops[1] = timeout in tenths of a second (optional, 0 = no timeout)
        // ops[2] = routine address called on timeout (optional, not yet executed)
        var timeoutTenths = ops.Length > 1 ? ops[1] : (ushort)0;
        var timeoutMs     = timeoutTenths > 0 ? timeoutTenths * 100 : 0;
        var r     = _io.ReadCharAsync(timeoutMs).GetAwaiter().GetResult(); Windows?.ResetLineCounts();
        // On timeout ReadCharAsync returns '\0'; CharToZscii('\0') = -1 → store 0
        var zscii = r.IsOk ? ZsciiEncoder.CharToZscii(r.Value) : 13;
        Store((ushort)(zscii < 0 ? 0 : zscii));
        return Continue();
    }

    private Result<bool> Op_ScanTable(ushort[] ops)
    {
        var x      = ops[0];
        var table  = ops[1];
        var len    = ops[2];
        var form   = ops.Length > 3 ? ops[3] : 0x82;  // default: 2-byte entries, word compare
        var step   = form & 0x7F;                        // bits 0-6: entry size in bytes
        var isWord = (form & 0x80) != 0;                 // bit 7: compare word (1) or byte (0)
        if (step == 0) step = isWord ? 2 : 1;            // guard against zero step
        for (var i = 0; i < len; i++)
        {
            var addr = table + i * step;
            var val  = isWord ? (ushort)_mem.ReadWord(addr).OrDefault(0)
                               : (ushort)_mem.ReadByte(addr).OrDefault(0);
            if (val == x) { Store((ushort)addr); return DoBranch(true); }
        }
        Store(0);
        return DoBranch(false);
    }

    private Result<bool> Op_Tokenise(ushort[] ops)
    {
        var textBuf  = ops[0];
        var parseBuf = ops[1];
        var dictAddr = ops.Length > 2 && ops[2] != 0 ? (int)ops[2] : _mem.Header.DictionaryAddr;
        var flag     = ops.Length > 3 && ops[3] != 0;
        var textStart = _mem.Header.Version <= 4 ? 1 : 2;   // v1-v4: chars at buf[1]; v5+: buf[2]
        var sb = new System.Text.StringBuilder();
        for (var i = textStart; ; i++)
        {
            var b = _mem.ReadByte(textBuf + i).OrDefault(0);
            if (b == 0) break;
            sb.Append(ZsciiEncoder.ZsciiToChar(b));
        }
        if (Environment.GetEnvironmentVariable("SKALD_DEBUG_TOKENISE") == "1")
            Console.Error.WriteLine($"[DBG Op_Tokenise] textBuf={textBuf} parseBuf={parseBuf} dictAddr={dictAddr} flag={flag} scannedLen={sb.Length} text='{sb}'");
        if (TraceLog is not null)
        {
            TraceLog($"Op_Tokenise textBuf={textBuf} parseBuf={parseBuf} dict=0x{dictAddr:X} flag={flag} len={_mem.ReadByte(textBuf + 1).OrDefault(0)} text='{sb}'");
            foreach (var tw in sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                TraceLog("Tokenise " + _dict.DescribeLookup(tw, dictAddr));
        }
        _dict.Tokenise(sb.ToString(), parseBuf, dictAddr, flag);
        return Continue();
    }

    private Result<bool> Op_CopyTable(ushort[] ops)
    {
        var src  = ops[0];
        var dest = ops[1];
        var size = (short)ops[2];
        if (dest == 0)
            // dest=0: zero out the SOURCE table (Spec §2.1)
            for (var i = 0; i < size; i++) _mem.WriteByte(src + i, 0);
        else if (size < 0)
            for (var i = 0; i < -size; i++) _mem.WriteByte(dest + i, _mem.ReadByte(src + i).OrDefault(0));
        else if (dest > src)
            for (var i = size - 1; i >= 0; i--) _mem.WriteByte(dest + i, _mem.ReadByte(src + i).OrDefault(0));
        else
            for (var i = 0; i < size; i++) _mem.WriteByte(dest + i, _mem.ReadByte(src + i).OrDefault(0));
        return Continue();
    }

    private Result<bool> Op_CheckArgCount(ushort[] ops) =>
        DoBranch(_stack.HasFrames && _stack.CurrentFrame.ArgumentCount >= ops[0]);

    private Result<bool> Op_Throw(ushort[] ops)
    {
        // 2OP:28 "throw value stack" (Standard 1.1 §15, v5+): unwinds every call
        // frame ABOVE (not including) the one whose depth matches "stack" (the
        // opaque value a previous "catch" -- see Op_Pop -- produced), then
        // performs an ordinary "return value" from THAT frame, as if by @ret.
        // Not exercised by any known trace yet -- added alongside the Op_Pop/
        // "catch" fix (Bug #56) for completeness: leaving @throw entirely
        // unmapped would just trade one "Unknown opcode" crash for another the
        // moment a game actually uses it.
        var value       = ops[0];
        var targetDepth = (int)ops[1];
        while (_stack.FrameDepth > targetDepth && _stack.HasFrames)
            _stack.PopFrame();
        return DoReturn(value);
    }

    // ── EXT ───────────────────────────────────────────────────────────────

    private Result<bool> Op_SetColour(ushort[] ops)
    {
        // set_colour fg bg (2OP 0x1B, v5+; window operand in v6 ignored — we have no
        // independent per-window foreground/background tracking yet)
        //
        // Colour value semantics (Z-Machine Standard 1.1 §8.3.1 + True Colour amendment):
        //   0       = "stays the same as it currently is"   -> safe fallback: Default
        //   1       = "default colour for this kind of element"
        //   2-9     = the 8 named colours (ZColor.Index)
        //   16-65534= true-colour, 15-bit RGB (5 bits/channel, bbbbb ggggg rrrrr)
        //   65535   = -1 = "the colour it would have inherited" (transparent) -> Default
        // Values 10-15 are reserved/unused; also map to Default rather than an
        // out-of-range ZColor index (which previously crashed the renderer, see Bug #34).
        if (_io is Skald.IO.IGraphicIO gRaw && gRaw.SetColourRaw(ops.Length > 2 ? (int)(short)ops[2] : -3, ops[0], ops.Length > 1 ? ops[1] : (ushort)1)) return Continue();
        var fg = ResolveSetColourValue(ops[0]);
        var bg = ops.Length > 1 ? ResolveSetColourValue(ops[1]) : ZColor.Default;
        _io.SetColor(fg, bg);
        return Continue();
    }

    private Result<bool> Op_SetTrueColour(ushort[] ops)
    {
        // set_true_colour fg bg [window]: 15-bit RGB 0-0x7FFF (black included), -1 = default, other negatives = keep (no per-window tracking, so default)
        static ZColor Value(ushort raw) => raw < 0x8000 ? DecodeTrueColour(raw) : ZColor.Default;
        _io.SetColor(Value(ops[0]), ops.Length > 1 ? Value(ops[1]) : ZColor.Default);
        return Continue();
    }

    private static ZColor ResolveSetColourValue(ushort raw) => raw switch
    {
        0      => ZColor.Default,
        1      => ZColor.Default,
        >= 2 and <= 9 => new ZColor((byte)raw),
        0xFFFF => ZColor.Default,
        _ when raw is < 16 => ZColor.Default,   // reserved 10-15
        _ => DecodeTrueColour(raw),
    };

    /// <summary>Decodes a Z-Machine true-colour 15-bit RGB value (5 bits/channel) to a hex ZColor.</summary>
    private static ZColor DecodeTrueColour(ushort raw)
    {
        static byte Scale5(int v5) => (byte)Math.Round(v5 * 255.0 / 31.0);
        var r = Scale5(raw & 0x1F);
        var g = Scale5((raw >> 5) & 0x1F);
        var b = Scale5((raw >> 10) & 0x1F);
        return ZColor.FromHex($"#{r:X2}{g:X2}{b:X2}");
    }

    private Result<bool> Op_EraseLine(ushort[] ops)
    {
        // erase_line value: 1=erase from cursor to end of line (§8.7.2)
        TraceLog?.Invoke($"Op_EraseLine value={(ops.Length > 0 ? ops[0] : 0)}");
        _io.EraseLine(ops.Length > 0 ? ops[0] : 1);
        return Continue();
    }

    private Result<bool> Op_GetCursor(ushort[] ops)
    {
        // get_cursor array: writes row(2B) + col(2B) to array
        // V6: pixels from the graphic IO; V4/5: character cell from the IO (upper window); unknown: (1,1)
        var arr = ops[0];
        var pos = (_io as Skald.IO.IGraphicIO)?.GetCursorPixels();
        if (pos is null && _io.GetCursor() is { } cell) pos = (cell.row, cell.column);
        _mem.WriteWord(arr,     (ushort)(pos?.y ?? 1));
        _mem.WriteWord(arr + 2, (ushort)(pos?.x ?? 1));
        return Continue();
    }

    private Result<bool> Op_EncodeText(ushort[] ops)
    {
        // encode_text zscii-text length from coded-text
        // Encodes a ZSCII string at ops[0]+ops[2] of length ops[1]
        // into dictionary-encoded format at ops[3]
        // Used by some v5 games for custom tokenisation
        if (ops.Length < 4) return Continue();
        var zsciiTable = ops[0];
        var length     = ops[1];
        var from       = ops[2];
        var dest       = ops[3];

        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < length; i++)
        {
            var b = _mem.ReadByte(zsciiTable + from + i).OrDefault(0);
            sb.Append(ZsciiEncoder.ZsciiToChar(b));
        }

        // Dictionary width: 6 z-chars (2 words) in v1-3, 9 z-chars (3 words) in v4+ -- encode_text only exists in v5+
        var encoded = _text.EncodeForDictionary(sb.ToString(), _mem.Header.Version <= 3 ? 6 : 9);
        for (var i = 0; i < encoded.Length; i++)
            _mem.WriteWord(dest + i * 2, encoded[i]);

        return Continue();
    }

    private Result<bool> Op_PrintTable(ushort[] ops)
    {
        // print_table zscii-text width [height] [skip]
        // Prints a ZSCII table in a rectangular block
        if (ops.Length < 2) return Continue();
        var table  = ops[0];
        var width  = ops[1];
        var height = ops.Length > 2 ? ops[2] : (ushort)1;
        var skip   = ops.Length > 3 ? ops[3] : (ushort)0;
        var ptr    = table;
        // every row starts in the column of the first one (§15); unknown cursor or stream 3: plain new lines
        var start  = (_outputStreams & 0x04) != 0 && _stream3.Count > 0 ? null : _io.GetCursor();

        for (var row = 0; row < height; row++)
        {
            var sb = new System.Text.StringBuilder();
            for (var col = 0; col < width; col++)
            {
                var b = _mem.ReadByte(ptr++).OrDefault(0);
                sb.Append(ZsciiEncoder.ZsciiToChar(b));
            }
            Output(sb.ToString());
            if (row < height - 1)
            {
                if (start is { } s) _io.SetCursor(s.row + row + 1, s.column);
                else NewLine();
                ptr += skip;
            }
        }
        return Continue();
    }

    private Result<bool> Op_LogShift(ushort[] ops)
    {
        // log_shift number places -> result
        // Logical shift: positive=left, negative=right (unsigned)
        var number = ops[0];
        var places = (short)ops[1];
        var result = places >= 0
            ? (ushort)(number << places)
            : (ushort)(number >> -places);
        Store(result);
        return Continue();
    }

    private Result<bool> Op_ArtShift(ushort[] ops)
    {
        // art_shift number places -> result
        // Arithmetic shift: preserves sign on right shift
        var number = (short)ops[0];
        var places = (short)ops[1];
        var result = places >= 0
            ? (short)(number << places)
            : (short)(number >> -places);
        Store((ushort)result);
        return Continue();
    }

    private Result<bool> Op_SetFont(ushort[] ops)
    {
        // set_font font -> previous font
        // Fonts: 1=normal, 2=picture, 3=character-graphics, 4=fixed
        // We only support 1 (normal) and 4 (fixed) via TextStyle
        var font = ops[0];
        TraceLog?.Invoke($"Op_SetFont font={font}");
        var prev = 1;  // always report "normal" as previous
        if (font == 1 || font == 3 || font == 4)
        {
            _font[StyleWin] = font;
            ApplyTextStyle();
        }
        // font 0 = query (just return current, don't change)
        Store((ushort)prev);
        return Continue();
    }

    private Result<bool> Op_PrintUnicode(ushort[] ops)
    {
        // print_unicode char-number
        // Outputs a single Unicode code point
        var codePoint = ops[0];
        try
        {
            Output(char.ConvertFromUtf32(codePoint));
        }
        catch
        {
            Output("?");
        }
        return Continue();
    }

    private Result<bool> Op_CheckUnicode(ushort[] ops)
    {
        var codePoint = ops[0];
        ushort flags  = 0;
        if (codePoint < 0xD800 || (codePoint >= 0xE000 && codePoint <= 0xFFFF))
            flags |= 0x01;
        if (codePoint >= 32 && codePoint <= 126)
            flags |= 0x02;
        Store(flags);
        return Continue();
    }

    private Result<bool> Op_Gestalt(ushort[] ops)
    {
        // gestalt selector value -> result  (Standard 1.2 §8)
        // Returns interpreter capabilities so games can probe features.
        var sel = ops[0];
        ushort result = sel switch
        {
            0x0001 => 0x0102,  // ZMachineVersion:  1.2 (reported as 0x0102)
            0x0002 => 0x0001,  // UndoAvailable: 1 (yes)
            0x0003 => 0x0001,  // ScoreAvailable: 1
            0x0004 => 0x0001,  // VersionAvailable: 1
            0x0005 => 0x0001,  // GlulxVersion: not applicable (return 1 = supported)
            0x0006 => 0x0000,  // ResizeAvailable: 0
            0x0007 => 0x0001,  // GraphicsAvailable: 1 (basic)
            0x0008 => 0x0001,  // SoundAvailable: 1 (basic)
            0x0009 => 0x0001,  // TranscriptAvailable: 1
            0x000A => 0x0001,  // FixedWidthFont: 1
            0x000B => 0x0001,  // TimedInputAvailable: 1 (yes — ReadCharAsync supports timeoutMs)
            0x000C => 0x0000,  // DrawPictureNum: not supported
            0x000D => 0x0000,  // PictureFileId: not supported
            _ => 0x0000,
        };
        Store(result);
        return Continue();
    }

    private Result<bool> Op_SaveUndo()
    {
        // Bug #111: read the store byte BEFORE the snapshot so the saved PC lies after the complete
        // instruction; @restore_undo then finds the store variable at PC-1 (see Op_RestoreUndo).
        var storeVar = _mem.ReadByte(PC++).OrDefault(0);
        var ok = OnSaveUndo?.Invoke() ?? false;
        _decoder.WriteVariable(storeVar, ok ? (ushort)1 : (ushort)0);
        return Continue();
    }

    private Result<bool> Op_RestoreUndo()
    {
        // Pre-read the store-variable byte BEFORE calling OnRestoreUndo.
        // OnRestoreUndo invokes RestoreSnapshot which resets PC to the snapshot's PC
        // (= the instruction after @save_undo). If we called Store() after the restore
        // we would read the store byte from the wrong address. Same pattern as Op_Restore v5.
        var storeVar = _mem.ReadByte(PC++).OrDefault(0);
        var ok = OnRestoreUndo?.Invoke() ?? false;
        if (!ok) { _decoder.WriteVariable(storeVar, 0); return Continue(); }
        // Bug #111: success -> continue after @save_undo, whose result variable (byte at PC-1) receives 2
        // (not restore_undo's own variable, which belongs to the discarded future).
        _decoder.WriteVariable(_mem.ReadByte(PC - 1).OrDefault(0), 2);
        return Continue();
    }

    // ── v6 graphic & window opcodes ───────────────────────────────────────

    private void NotifyLayout()
    {
        if (Windows is not null && _io is Skald.IO.IGraphicIO g)
            g.ApplyWindowLayout(Windows.Snapshot());
    }

    // EXT 0x05 — draw_picture picture y x
    private Result<bool> Op_DrawPicture(ushort[] ops)
    {
        var picNum = (int)ops[0];
        // Per spec, an OMITTED y/x operand means "use the current cursor
        // position", signalled internally as 0 (see PositionCursor in
        // TerminalGraphicIO). Defaulting to 1 here (the previous behaviour)
        // wrongly treated every "draw at current position" call — used by
        // EVERY inline icon Zork Zero draws into the scrolling window 0 — as
        // an explicit request for the window's absolute top-left corner,
        // which by the time the icon is drawn has long since scrolled away
        // (see Bug #40).
        var y = ops.Length > 1 ? (int)ops[1] : 0;
        var x = ops.Length > 2 ? (int)ops[2] : 0;
        if (_io is Skald.IO.IGraphicIO g)
        {
            var data = GetPictureData?.Invoke(picNum);
            // Frotz screen.c z_draw_picture picture mapper (Shogun, Amiga release split into several MCGA pictures):
            // pic 50 = top picture, 61/62 = left/right borders below it; pic 3 (left pillar) additionally draws pic 59 at the right edge.
            if (ShogunPictureMap && picNum == 50 && GetPictureDims?.Invoke(50) is { } d50 && GetPictureDims?.Invoke(62) is { } d62)
            {
                g.DrawPicture(61, GetPictureData?.Invoke(61), x, y + d50.h);
                g.DrawPicture(62, GetPictureData?.Invoke(62), x + d50.w - d62.w, y + d50.h);
            }
            g.DrawPicture(picNum, data, x, y);
            if (ShogunPictureMap && picNum == 3 && GetPictureDims?.Invoke(59) is { } d59)
            {
                var sw = _mem.ReadWord(0x22).OrDefault(0);
                if (sw > 0) g.DrawPicture(59, GetPictureData?.Invoke(59), sw - d59.w + 1, y);
            }
        }
        return Continue();
    }

    /// <summary>Shogun (V6, Amiga release): apply Frotz's picture mapper (pic 3 -> also pic 59 at the right edge; pic 50 -> 61/62).</summary>
    public bool ShogunPictureMap { get; set; }

    // EXT 0x06 — picture_data picture array -> (branch)
    private Result<bool> Op_PictureData(ushort[] ops)
    {
        var picNum = (int)(short)ops[0];
        var array  = (int)ops[1];
        if (picNum == 0)
        {
            // picNum == 0: query total count + release number.
            // Cache the count so GetPictureCount is only invoked once.
            var count = GetPictureCount?.Invoke() ?? 0;
            _mem.WriteWord(array,     (ushort)count);
            _mem.WriteWord(array + 2, (ushort)(GetPictureRelease?.Invoke() ?? 0));
            return DoBranch(count > 0);
        }
        var dims = GetPictureDims?.Invoke(picNum);
        if (dims is null) return DoBranch(false);
        _mem.WriteWord(array,     (ushort)dims.Value.h);
        _mem.WriteWord(array + 2, (ushort)dims.Value.w);
        return DoBranch(true);
    }

    // EXT 0x07 — erase_picture picture y x
    private Result<bool> Op_ErasePicture(ushort[] ops)
    {
        var picNum = (int)ops[0];
        var y = ops.Length > 1 ? (int)ops[1] : 0;  // 0 = current cursor (see Bug #40)
        var x = ops.Length > 2 ? (int)ops[2] : 0;
        var dims = GetPictureDims?.Invoke(picNum) ?? (0, 0);
        if (_io is Skald.IO.IGraphicIO g)
            g.ErasePictureArea(x, y, dims.h, dims.w);
        return Continue();
    }

    // EXT 0x08 — set_margins left right window
    private Result<bool> Op_SetMargins(ushort[] ops)
    {
        var left = (int)ops[0];
        var right = (int)ops[1];
        var win  = ops.Length > 2 ? (int)ops[2] : (Windows?.ActiveWindow ?? 0);
        if (Environment.GetEnvironmentVariable("SKALD_DEBUG_TOKENISE") == "1")
            Console.Error.WriteLine($"[DBG set_margins] win={win} left={left} right={right}");
        Windows?.SetMargins(win, left, right);
        NotifyLayout();
        return Continue();
    }

    // EXT 0x10 — move_window window y x
    private Result<bool> Op_MoveWindow(ushort[] ops)
    {
        var win = (int)ops[0];
        TraceLog?.Invoke($"Op_MoveWindow win={win} y={(int)ops[1]} x={(int)ops[2]} before={DescribeWin(win)}");
        Windows?.SetPosition(win, (int)ops[1], (int)ops[2]);
        NotifyLayout();
        TraceLog?.Invoke($"Op_MoveWindow win={win} after={DescribeWin(win)}");
        return Continue();
    }

    // EXT 0x11 — window_size window y x
    private Result<bool> Op_WindowSize(ushort[] ops)
    {
        var win = (int)ops[0];
        TraceLog?.Invoke($"Op_WindowSize win={win} h={(int)ops[1]} w={(int)ops[2]} before={DescribeWin(win)}");
        Windows?.SetSize(win, (int)ops[1], (int)ops[2]);
        NotifyLayout();
        TraceLog?.Invoke($"Op_WindowSize win={win} after={DescribeWin(win)}");
        return Continue();
    }

    /// <summary>Diagnostic helper for TraceLog — formats a window's current geometry.</summary>
    private string DescribeWin(int w) =>
        Windows is null ? "n/a" :
        $"Y={Windows.Get(w, Skald.Graphics.WindowManager.P_Y)} X={Windows.Get(w, Skald.Graphics.WindowManager.P_X)} " +
        $"H={Windows.Get(w, Skald.Graphics.WindowManager.P_HEIGHT)} W={Windows.Get(w, Skald.Graphics.WindowManager.P_WIDTH)}";

    // EXT 0x12 — window_style window flags operation
    private Result<bool> Op_WindowStyle(ushort[] ops)
    {
        var op = ops.Length > 2 ? (int)ops[2] : 0;
        TraceLog?.Invoke($"Op_WindowStyle win={(short)ops[0]} flags={ops[1]} op={op}");
        var win = (int)(short)ops[0];
        if (win == -3 && Windows is not null) win = Windows.Active;   // Frotz winarg0: -3 = aktuelles Fenster
        Windows?.ApplyStyle(win, (int)ops[1], op);
        return Continue();
    }

    // EXT 0x13 — get_wind_prop window property -> result
    private Result<bool> Op_GetWindProp(ushort[] ops)
    {
        TraceLog?.Invoke($"Op_GetWindProp win={(short)ops[0]} prop={(ops.Length > 1 ? ops[1] : -1)} stored={Windows?.Get((int)ops[0], ops.Length > 1 ? (int)ops[1] : 0)}");
        // Cursor-Properties (4=Y, 5=X) des AKTIVEN Fensters live vom IO holen: Textausgabe aktualisiert
        // die gespeicherten Werte nie, das Spiel misst damit aber, wie viele Zeilen es nach einem Icon
        // noch auffuellen muss.
        if (Windows is not null && ops.Length > 1 && (ops[1] == 4 || ops[1] == 5)
            && ((int)(short)ops[0] == Windows.Active || (short)ops[0] == -3)
            && (_io as Skald.IO.IGraphicIO)?.GetCursorPixels() is { } cur)
        {
            Store((ushort)(ops[1] == 4 ? cur.y : cur.x));
            return Continue();
        }
        // Journey: Fenster -3 = aktuelles Fenster. Farbdaten (Prop 11: high=bg, low=fg) liefert Frotz mit den Standardfarben
        // schwarz (2) / weiss (9); das Spiel vertauscht sie per set_colour und zieht mit erase_line seine waagerechten Rahmenlinien.
        var gwWin = (int)(short)ops[0];
        if (gwWin == -3 && Windows is not null) gwWin = Windows.Active;
        var gwVal = Windows?.Get(gwWin, (int)ops[1]) ?? 0;
        if ((short)ops[0] == -3 && ops[1] == Skald.Graphics.WindowManager.P_COLOUR && (gwVal == 0 || gwVal == ((1 << 8) | 1))) gwVal = (2 << 8) | 9;
        Store((ushort)gwVal);
        return Continue();
    }

    // EXT 0x14 — scroll_window window pixels
    private Result<bool> Op_ScrollWindow(ushort[] ops)
    {
        TraceLog?.Invoke($"Op_ScrollWindow win={(short)ops[0]} pixels={(short)ops[1]}");
        if (_io is Skald.IO.IGraphicIO g)
        {
            // Shogun: das Spiel fuellt das Fenster in WinFrotz per Newlines auf, bis Frotz-MORE ausloest, und scrollt dann
            // (Raumwechsel). Skald-Fenster ist (Monospace) frueher voll, das Spiel sieht Cursor unten und fuellt nicht auf.
            // Deshalb: vor einem (nahezu) Vollfenster-Scroll mit ungelesenem Text (line_count > 0) MORE zeigen.
            var win = (int)(short)ops[0];
            if (Windows is { } wm && (short)ops[1] > 0 && wm.Get(win, Skald.Graphics.WindowManager.P_LINE_COUNT) > 0
                && (short)ops[1] * 2 >= wm.Get(win, Skald.Graphics.WindowManager.P_HEIGHT))
            {
                g.MorePrompt();
                wm.ResetLineCounts(win);
            }
            g.ScrollWindowPixels((int)ops[0], (short)ops[1]);
        }
        return Continue();
    }

    // EXT 0x15 — pop_stack items stack
    private Result<bool> Op_PopStack(ushort[] ops)
    {
        // Bug #59 (found via direct comparison against Frotz's src/common/variable.c
        // z_pop_stack): this discards `count` items from a v6 user stack by freeing
        // up that many slots again -- i.e. the header word (spare/free-slot count)
        // must be INCREASED by `count` (size += zargs[0] in Frotz), the same
        // direction as Op_PushStack decrements it. This previously SUBTRACTED
        // count instead, consuming capacity on every discard instead of freeing it
        // -- the opposite of correct behaviour. Since ZorkZero's generalized parser
        // calls pop_stack routinely to discard rejected candidate matches while
        // scanning syntax rules, this single sign error caused its per-word working
        // stacks (e.g. the word-candidate stack at a fixed address used throughout
        // parsing) to fill up roughly TWICE as fast as intended, exhausting a
        // capacity the original compiler had sized exactly for correct operation --
        // the root cause of "[Sorry, but that sentence is too complicated.]" for
        // ordinary verbs like "look"/"wait" (see CLAUDE.md Bug #59).
        var count = (int)ops[0];
        var stackAddr = ops.Length > 1 ? (int)ops[1] : 0;
        if (stackAddr == 0)
            for (var i = 0; i < count; i++) _stack.Pop();
        else
        {
            var cur = (int)_mem.ReadWord(stackAddr).OrDefault(0);
            _mem.WriteWord(stackAddr, (ushort)(cur + count));
        }
        return Continue();
    }

    // EXT 0x16 — read_mouse array (no mouse: write zeros)
    private Result<bool> Op_ReadMouse(ushort[] ops)
    {
        var a = (int)ops[0];
        _mem.WriteWord(a,     0);
        _mem.WriteWord(a + 2, 0);
        _mem.WriteWord(a + 4, 0);
        _mem.WriteWord(a + 6, 0);
        return Continue();
    }

    // EXT 0x17 — mouse_window window (no mouse: ignore)
    private Result<bool> Op_MouseWindow(ushort[] ops) => Continue();

    // EXT 0x18 — push_stack value stack -> (branch on success)
    //
    // Bug (found via SKALD_IO_TRACE + Z-Machine Standard 1.1 §6.9.3 verification):
    // this originally assumed a TWO-WORD header (word0=current used count,
    // word1=capacity), with data starting at word2. The real spec format has
    // only ONE header word: it holds the number of SPARE (still-free) slots,
    // starting equal to the table's total capacity and DECREASING with each
    // push. Data is written into the highest still-free word (word[spare]),
    // then spare is decremented — so the most-recently-pushed value always
    // ends up immediately after the header's current spare count. The old
    // (wrong) layout read word[1] as a "capacity" that doesn't exist in the
    // real format; for a freshly-zeroed table (the common case right after a
    // game allocates one) this made word[1]==0 look like "capacity 0", so
    // count(0) >= cap(0) was true and EVERY push failed immediately -- this
    // was the root cause of ZorkZero's parser rejecting ordinary verbs like
    // "look"/"wait" with "[Sorry, but that sentence is too complicated.]"
    // while direction words (which bypass this user-stack mechanism) still
    // worked (see CLAUDE.md Bug #58 for the full trace evidence).
    private Result<bool> Op_PushStack(ushort[] ops)
    {
        var value = ops[0];
        var stackAddr = ops.Length > 1 ? (int)ops[1] : 0;
        if (stackAddr == 0) { _stack.Push(value); return DoBranch(true); }
        var spare = (int)_mem.ReadWord(stackAddr).OrDefault(0);
        // Bug #59 continued: Frotz's z_push_stack writes the value and decrements
        // `spare` only when spare!=0, then branches on the RESULTING (decremented)
        // spare count -- NOT unconditionally on "did the write happen". That means
        // using the very last free slot writes the value successfully but still
        // reports a FALSE branch (spare-after == 0), matching the Z-Machine Standard's
        // description of this opcode as branching on the stack's remaining room, not
        // simply on success/failure. Previously this always branched true whenever a
        // write occurred, which let ZorkZero's parser believe its scratch stacks had
        // more headroom than they actually did.
        if (spare == 0) return DoBranch(false);   // no free slots left; nothing written
        _mem.WriteWord(stackAddr + spare * 2, value);
        spare--;
        _mem.WriteWord(stackAddr, (ushort)spare);
        return DoBranch(spare != 0);
    }

    // EXT 0x19 — put_wind_prop window property value
    private Result<bool> Op_PutWindProp(ushort[] ops)
    {
        Windows?.Set((int)ops[0], (int)ops[1], (int)(short)ops[2]);
        TraceLog?.Invoke($"Op_PutWindProp win={ops[0]} prop={ops[1]} val={(short)ops[2]}");
        if (ops[1] == Skald.Graphics.WindowManager.P_TEXT_STYLE) ApplyTextStyle();
        NotifyLayout();
        return Continue();
    }

    // EXT 0x1A — print_form table (formatted table; simplified: print as Z-string)
    // EXT 0x1A print_form (v6): table of lines, each [len word][ZSCII bytes], terminated by a zero-length line (the format output_stream 3 produces). NOT a Z-string (Bug #127: decoding it as one printed 448 chars of garbage in Arthur's window 3).
    private Result<bool> Op_PrintForm(ushort[] ops)
    {
        int addr = ops[0];
        for (var guard = 0; guard < 256; guard++)
        {
            int len = _mem.ReadWord(addr).OrDefault(0);
            addr += 2;
            if (len == 0) break;
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < len; i++) sb.Append(ZsciiEncoder.ZsciiToChar(_mem.ReadByte(addr++).OrDefault(0)));
            Output(sb.ToString());
            NewLine();
        }
        return Continue();
    }

    // EXT 0x1B — make_menu number table -> (branch)  (menus: not supported)
    private Result<bool> Op_MakeMenu(ushort[] ops) => DoBranch(false);

    private Result<bool> HandleUnknownOpcode(Instruction instr)
    {
        var msg = $"Unknown opcode: class={instr.Class} op=0x{instr.Opcode:X2} at PC=0x{PC:X} | trace: {DumpTrace()}";
        if (OnRuntimeError is not null)
        {
            var r = OnRuntimeError(msg);
            if (!r.IsOk) return Result<bool>.Fail(r.Error);
            return Continue();  // non-fatal: skip and continue
        }
        return Result<bool>.Fail(msg);
    }

    // ── Core helpers ──────────────────────────────────────────────────────

    private bool _opTraceNow;

    private void Store(ushort value)
    {
        var v = _mem.ReadByte(PC++).OrDefault(0);
        if (_opTraceNow) TraceLog!($"      store var=0x{v:X2} val={(short)value}");
        _decoder.WriteVariable(v, value);
    }

    private Result<bool> DoBranch(bool condition)
    {
        var (branchIfTrue, offset) = _decoder.ReadBranch(ref PC);
        if (condition != branchIfTrue) return Continue();
        if (offset == 0) return DoReturn(0);
        if (offset == 1) return DoReturn(1);
        PC += offset - 2;
        return Continue();
    }

    private Result<bool> DoReturn(ushort value)
    {
        // Returning from the top-level frame = game over (Z-Machine Spec §6.4).
        // Do NOT return Fail here — ClassicMachine.Step() would swallow the error
        // via RuntimeErrorPolicy and let execution continue, which is wrong.
        if (!_stack.HasFrames)
            return Result<bool>.Ok(false);
        var frame = _stack.PopFrame();
        PC = frame.ReturnPC;
        if (frame.StoreVariable != 0xFF)
            _decoder.WriteVariable(frame.StoreVariable, value);
        return Continue();
    }

    private static Result<bool> Continue() => Result<bool>.Ok(true);

    private bool _inInterrupt;

    /// <summary>Frotz direct_call: runs a packed routine to completion from host code (newline interrupt), then restores PC.</summary>
    public void CallInterrupt(int packed)
    {
        if (packed == 0 || _inInterrupt) return;
        _inInterrupt = true;
        try
        {
            var depth = _stack.FrameDepth; var savedPC = PC;
            EnterRoutine(_mem.ResolveRoutineAddress((ushort)packed), Array.Empty<ushort>(), 0xFF);
            for (var guard = 0; _stack.FrameDepth > depth && guard < 1_000_000; guard++)
            { var r = Step(); if (!r.IsOk || !r.Value) break; }
            PC = savedPC;
        }
        finally { _inInterrupt = false; }
    }

    private Result<bool> EnterRoutine(int addr, ushort[] args, byte storeVar)
    {
        // Save return PC BEFORE we advance addr past the routine header
        var returnPC   = PC;
        var localCount = _mem.ReadByte(addr++).OrDefault(0);
        var locals     = new ushort[localCount];
        // v3/v4: routine header contains default local values (2 bytes each)
        // v5+:   locals are zero-initialised; no default values in header
        if (_mem.Header.Version <= 4)
            for (var i = 0; i < localCount; i++) { locals[i] = _mem.ReadWord(addr).OrDefault(0); addr += 2; }
        // Arguments supplied by caller overwrite the defaults
        for (var i = 0; i < Math.Min(args.Length, localCount); i++)
            locals[i] = args[i];
        // addr now points at the first instruction of the routine body
        _stack.PushFrame(returnPC, storeVar, (byte)args.Length, localCount);
        for (var i = 0; i < localCount; i++) _stack.SetLocal(i + 1, locals[i]);
        PC = addr;
        return Continue();
    }

    /// <summary>new_line honouring output streams (3=memory, 1=screen); ZorkZero r0012 hides the echo newline via output_stream -1.</summary>
    private void NewLine()
    {
        if ((_outputStreams & 0x04) != 0 && _stream3.Count > 0) { Output("\n"); return; }
        if ((_outputStreams & 0x01) != 0) _io.PrintLine();
    }

    private bool _graphicsFont;

    // Font 3 glyphs 32..95 (WinFrotz GfxFont.bmp) -> Unicode: lines, T-pieces and corners as box drawing, Beyond Zork's map
    // rooms as half/quarter blocks; corners with a diagonal exit (50-53, 67-70) and one-pixel dots (71-74) approximated.
    // O..W = attribute bars of 0..8 eighths, X/Y = bar ends. 96..122 are runes and stay letters; 123..126 = inverse arrows.
    private const string Font3 =
        " \u2190\u2192\u2571\u2572 \u2500\u2500\u2502\u2502\u2534\u252C\u251C\u2524\u2514\u250C" +   // 32-47  sp ! " # $ % & ' ( ) * + , - . /
        "\u2510\u2518\u2514\u250C\u2510\u2518\u2588\u2580\u2584\u258C\u2590\u2584\u2580\u258C\u2590\u259D" +   // 48-63  0-9 : ; < = > ?
        "\u2597\u2596\u2598\u259D\u2597\u2596\u2598    \u2594\u2581\u258F\u2595 " +                    // 64-79  @ A-O
        "\u258F\u258E\u258D\u258C\u258B\u258A\u2589\u2588\u2595\u258F\u2573\u253C\u2191\u2193\u2195\u25A1";       // 80-95  P-Z [ \ ] ^ _

    private static string MapGraphicsFont(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
            sb.Append(c switch
            {
                >= ' ' and <= '_' => Font3[c - ' '],
                '{' => '\u2191', '|' => '\u2193', '}' => '\u2195',
                _ => c
            });
        return sb.ToString();
    }

    private void Output(string text)
    {
        // Stream 3 (memory): suppresses all other streams while active
        if ((_outputStreams & 0x04) != 0 && _stream3.Count > 0)
        {
            var slot = _stream3.Pop();
            var ptr  = slot.WritePtr;
            var gio3 = _io as Skald.IO.IGraphicIO; var cellW = gio3?.FontPixelWidth ?? 1;
            foreach (var c in text)
            {
                if (c != '\n') slot = slot with { PixelWidth = slot.PixelWidth + (gio3 is null ? cellW : gio3.TextPixelWidth(c.ToString())) };
                var zscii = ZsciiEncoder.CharToZscii(c);
                if (zscii >= 0) _mem.WriteByte(ptr++, (byte)zscii);
            }
            _mem.WriteWord(slot.BaseAddr, (ushort)(ptr - slot.BaseAddr - 2));
            // v6 width-table form (3 operands): table = [len][text...] lines closed by a 0 word (Arthur scans for it; without it the scan ran into stale memory -> 448 chars of garbage in window 3).
            if (slot.Width != 0) _mem.WriteWord(ptr, 0);
            _stream3.Push(slot with { WritePtr = ptr });
            return;
        }
        // Stream 1 (screen)
        if ((_outputStreams & 0x01) != 0) _io.Print(_graphicsFont ? MapGraphicsFont(text) : text);
        // Stream 2 handled by TerminalIO/WebSocketIO internally via their transcript writer.

        if (Environment.GetEnvironmentVariable("SKALD_DEBUG_TOKENISE") == "1" && text.Contains("complicated"))
        {
            Console.Error.WriteLine($"[DBG TRACE before 'too complicated'] {DumpTrace()}");
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < 48; i += 2)
                sb.Append($"word[{i/2}]@{64+i}={_mem.ReadWord(64 + i).OrDefault(0)} ");
            Console.Error.WriteLine($"[DBG MEM @64..112] {sb}");
        }
    }

    private void UpdateStatusLine()
    {
        if (_mem.Header.Version > 3) return;
        var g0      = _mem.Header.GlobalsAddr;
        var roomObj = _mem.ReadWord(g0).OrDefault(0);
        var score   = (short)_mem.ReadWord(g0 + 2).OrDefault(0);
        var turns   = _mem.ReadWord(g0 + 4).OrDefault(0);
        var prop    = _objects.GetPropTableAddr(roomObj);
        var room    = prop != 0 ? _text.Decode(prop + 1) : string.Empty;
        var right   = _mem.Header.IsTimeGame
            ? $"{score}:{turns:D2}"
            : $"Score: {score}  Moves: {turns}";
        _io.ShowStatusLine(room, right);
    }
}

public sealed class ZMachineRestartException : Exception
{
    public ZMachineRestartException() : base("@restart") { }
}
