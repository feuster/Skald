namespace Skald.CPU;

/// <summary>
/// Z-Machine evaluation stack and call frame stack.
///
/// The Z-Machine has two stacks (Z-Machine Standard 1.1 §6):
///   - Evaluation stack: ushort values pushed/popped during expression evaluation
///   - Call frame stack: one frame per active routine call
///
/// Variable 0x00 = top of evaluation stack.
/// Variables 0x01–0x0F = current frame's locals.
/// Variables 0x10–0xFF = globals (stored in memory, not here).
/// </summary>
public sealed class ZStack
{
    // ── Evaluation stack ──────────────────────────────────────────────────

    private readonly ushort[] _evalStack = new ushort[1024];
    private          int      _evalTop   = 0;

    public int EvalDepth => _evalTop;

    public void Push(ushort value)
    {
        if (_evalTop >= _evalStack.Length)
            throw new InvalidOperationException("Z-Machine evaluation stack overflow.");
        _evalStack[_evalTop++] = value;
    }

    public ushort Pop()
    {
        if (_evalTop == 0)
            throw new InvalidOperationException("Z-Machine evaluation stack underflow.");
        return _evalStack[--_evalTop];
    }

    public ushort Peek()
    {
        if (_evalTop == 0)
            throw new InvalidOperationException("Z-Machine evaluation stack is empty.");
        return _evalStack[_evalTop - 1];
    }

    // ── Call frames ───────────────────────────────────────────────────────

    private readonly CallFrame[] _frames   = new CallFrame[512];
    private          int         _frameTop = 0;

    public int  FrameDepth => _frameTop;
    public bool HasFrames  => _frameTop > 0;

    public ref CallFrame CurrentFrame
    {
        get
        {
            if (_frameTop == 0)
                throw new InvalidOperationException("No active call frame.");
            return ref _frames[_frameTop - 1];
        }
    }

    public void PushFrame(int returnPC, byte storeVar, byte argCount, byte localCount)
    {
        if (_frameTop >= _frames.Length)
            throw new InvalidOperationException("Z-Machine call stack overflow.");

        _frames[_frameTop++] = new CallFrame(
            returnPC:      returnPC,
            storeVariable: storeVar,
            argumentCount: argCount,
            locals:        new ushort[localCount],
            evalBase:      _evalTop);
    }

    public CallFrame PopFrame()
    {
        if (_frameTop == 0)
            throw new InvalidOperationException("Z-Machine call stack underflow.");

        var frame = _frames[--_frameTop];
        _evalTop = frame.EvalBase;   // discard eval values pushed inside the routine
        return frame;
    }

    public ushort GetLocal(int index)
    {
        var locals = CurrentFrame.Locals;
        if ((uint)(index - 1) >= (uint)locals.Length)
            throw new ArgumentOutOfRangeException(nameof(index),
                $"Local variable {index} out of range (routine has {locals.Length} locals).");
        return locals[index - 1];
    }

    public void SetLocal(int index, ushort value)
    {
        var locals = CurrentFrame.Locals;
        if ((uint)(index - 1) >= (uint)locals.Length)
            throw new ArgumentOutOfRangeException(nameof(index),
                $"Local variable {index} out of range (routine has {locals.Length} locals).");
        locals[index - 1] = value;
    }

    public void Reset()
    {
        _evalTop  = 0;
        _frameTop = 0;
    }

    // ── Quetzal deserialisation ───────────────────────────────────────────

    /// <summary>
    /// Restores the call stack from a Quetzal Stks binary chunk (format of <see cref="SerialiseFrames"/>).
    /// <paramref name="dummyFrame"/>: true for V1-5/V8, whose chunk starts with a faked frame (all zero) that only
    /// carries the evaluation stack used outside any routine (Quetzal 1.4 §4.11; V6 has none).
    /// Falls back to the legacy Skald layout (before 2026-12: arg count in the flags nibble, local count in
    /// byte 6, no dummy frame) so older Skald saves still load. <paramref name="frameValid"/> (pc, store variable or
    /// 0xFF) rejects implausible frames like Frotz does (function frames: byte before the return PC = store variable),
    /// so a legacy chunk is not misread as Quetzal.
    /// </summary>
    public Result DeserialiseFrames(byte[] stks, bool dummyFrame = false, Func<int, byte, bool>? frameValid = null)
    {
        if (TryParse(stks, legacy: false, dummyFrame, frameValid, out var frames, out var baseEval) ||
            TryParse(stks, legacy: true, dummyFrame: false, frameValid, out frames, out baseEval))
        {
            Reset();
            foreach (var v in baseEval) _evalStack[_evalTop++] = v;
            foreach (var (pc, store, args, locals, eval) in frames)
            {
                _frames[_frameTop++] = new CallFrame(pc, store, args, locals, _evalTop);
                foreach (var v in eval) _evalStack[_evalTop++] = v;
            }
            return Result.Ok();
        }
        return Result.Fail("Stks chunk malformed (neither Quetzal 1.4 nor legacy Skald layout).");
    }

    private bool TryParse(byte[] stks, bool legacy, bool dummyFrame, Func<int, byte, bool>? frameValid,
                          out List<(int Pc, byte Store, byte Args, ushort[] Locals, ushort[] Eval)> frames,
                          out ushort[] baseEval)
    {
        frames = new(); baseEval = Array.Empty<ushort>();
        var pos = 0; var evalTotal = 0;
        ushort Word(int at) => (ushort)((stks[at] << 8) | stks[at + 1]);
        if (dummyFrame && stks.Length > 0)
        {
            if (stks.Length < 8) return false;
            for (var i = 0; i < 6; i++) if (stks[i] != 0) return false;
            var n = Word(6); pos = 8;
            if (pos + n * 2 > stks.Length) return false;
            baseEval = new ushort[n];
            for (var i = 0; i < n; i++, pos += 2) baseEval[i] = Word(pos);
            evalTotal = n;
        }
        while (pos < stks.Length)
        {
            if (pos + 8 > stks.Length) return false;
            var returnPC = (stks[pos] << 16) | (stks[pos + 1] << 8) | stks[pos + 2];
            var flags    = stks[pos + 3];
            var storeVar = stks[pos + 4];
            var b6       = stks[pos + 5];
            var evalCount = Word(pos + 6);
            pos += 8;
            int localCount, argCount;
            if (legacy) { argCount = flags & 0x0F; localCount = b6; }
            else
            {
                // Quetzal: flags bits 0-3 = number of locals, byte 6 = mask of supplied arguments (bit 0 = arg 1)
                localCount = flags & 0x0F;
                if ((b6 & (b6 + 1)) != 0) return false;   // only contiguous argument lists (Frotz rejects others too)
                argCount = System.Numerics.BitOperations.PopCount(b6);
            }
            if ((flags & 0x10) != 0) storeVar = 0xFF;   // discard result: internal sentinel
            if (frameValid is not null && !frameValid(returnPC, storeVar)) return false;
            if (pos + (localCount + evalCount) * 2 > stks.Length) return false;
            if (frames.Count >= _frames.Length || (evalTotal += evalCount) > _evalStack.Length) return false;
            var locals = new ushort[localCount];
            for (var i = 0; i < localCount; i++, pos += 2) locals[i] = Word(pos);
            var eval = new ushort[evalCount];
            for (var i = 0; i < evalCount; i++, pos += 2) eval[i] = Word(pos);
            frames.Add((returnPC, storeVar, (byte)argCount, locals, eval));
        }
        return true;
    }

    // ── Quetzal serialisation (Stks chunk) ───────────────────────────────

    /// <summary>
    /// Serialises the call stack as a Quetzal 1.4 Stks chunk (§4.4), readable by other interpreters (Frotz).
    ///
    /// Per frame:
    ///   3 bytes: return PC (big-endian; for functions the address after the store byte)
    ///   1 byte:  flags (bits 0-3 = number of locals, bit 4 = discard result)
    ///   1 byte:  store variable (0 when discarding)
    ///   1 byte:  arguments supplied (bit 0 = argument 1, ...)
    ///   2 bytes: eval-stack words used by this frame (big-endian)
    ///   locals x 2 bytes, then eval values x 2 bytes
    /// <paramref name="dummyFrame"/>: true for V1-5/V8: a leading all-zero frame carries the evaluation stack used
    /// outside any routine (Quetzal 1.4 §4.11); V6 starts with the main routine's frame instead.
    /// </summary>
    public byte[] SerialiseFrames(bool dummyFrame = false)
    {
        var buf = new List<byte>();
        void AddWord(int v) { buf.Add((byte)(v >> 8)); buf.Add((byte)v); }

        if (dummyFrame)
        {
            var baseCount = _frameTop > 0 ? _frames[0].EvalBase : _evalTop;
            buf.AddRange(new byte[6]);
            AddWord(baseCount);
            for (var j = 0; j < baseCount; j++) AddWord(_evalStack[j]);
        }

        for (var i = 0; i < _frameTop; i++)
        {
            ref var f = ref _frames[i];

            // Number of eval values belonging to this frame
            var evalStart = f.EvalBase;
            var evalEnd   = i < _frameTop - 1 ? _frames[i + 1].EvalBase : _evalTop;
            var evalCount = evalEnd - evalStart;

            buf.Add((byte)(f.ReturnPC >> 16));
            buf.Add((byte)(f.ReturnPC >>  8));
            buf.Add((byte) f.ReturnPC);

            byte flags = (byte)(f.Locals.Length & 0x0F);
            if (f.StoreVariable == 0xFF) flags |= 0x10;
            buf.Add(flags);

            // store variable is undefined when discarding; write 0x00 (not 0xFF, our internal sentinel)
            buf.Add(f.StoreVariable == 0xFF ? (byte)0x00 : f.StoreVariable);
            buf.Add((byte)((1 << Math.Min((int)f.ArgumentCount, 7)) - 1));

            AddWord(evalCount);
            foreach (var l in f.Locals) AddWord(l);
            for (var j = 0; j < evalCount; j++) AddWord(_evalStack[evalStart + j]);
        }

        return buf.ToArray();
    }
}

// ── Call frame ────────────────────────────────────────────────────────────────

public struct CallFrame
{
    public int      ReturnPC      { get; init; }
    public byte     StoreVariable { get; init; }
    public byte     ArgumentCount { get; init; }
    public ushort[] Locals        { get; init; }
    public int      EvalBase      { get; init; }

    public CallFrame(int returnPC, byte storeVariable, byte argumentCount,
                     ushort[] locals, int evalBase)
    {
        ReturnPC      = returnPC;
        StoreVariable = storeVariable;
        ArgumentCount = argumentCount;
        Locals        = locals;
        EvalBase      = evalBase;
    }
}
