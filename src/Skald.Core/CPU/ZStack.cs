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
    /// Restores the call stack from a Quetzal Stks binary chunk.
    /// Mirrors the format produced by SerialiseFrames().
    ///
    /// Per-frame layout (Quetzal 1.4 §4.4):
    ///   3 bytes: return PC (big-endian)
    ///   1 byte:  flags (bit4=discard result, bits0-3=arg count)
    ///   1 byte:  store variable
    ///   1 byte:  number of locals
    ///   2 bytes: eval-stack count for this frame (big-endian)
    ///   locals × 2 bytes (big-endian)
    ///   eval values × 2 bytes (big-endian)
    /// </summary>
    public Result DeserialiseFrames(byte[] stks)
    {
        Reset();
        var pos = 0;

        while (pos < stks.Length)
        {
            if (pos + 8 > stks.Length)
                return Result.Fail($"Stks chunk truncated at offset {pos}.");

            // Return PC — 3 bytes big-endian
            var returnPC = (stks[pos] << 16) | (stks[pos + 1] << 8) | stks[pos + 2];
            pos += 3;

            // Flags
            var flags    = stks[pos++];
            var argCount = (byte)(flags & 0x0F);
            var discard  = (flags & 0x10) != 0;

            var storeVar   = stks[pos++];
            var localCount = stks[pos++];

            // Eval count — 2 bytes big-endian
            var evalCount = (stks[pos] << 8) | stks[pos + 1];
            pos += 2;

            if (discard) storeVar = 0xFF;

            // Read locals
            if (pos + localCount * 2 > stks.Length)
                return Result.Fail($"Stks chunk truncated reading locals at offset {pos}.");

            var locals = new ushort[localCount];
            for (var i = 0; i < localCount; i++)
            {
                locals[i] = (ushort)((stks[pos] << 8) | stks[pos + 1]);
                pos += 2;
            }

            if (pos + evalCount * 2 > stks.Length)
                return Result.Fail($"Stks chunk truncated reading eval stack at offset {pos}.");

            // Push the frame
            if (_frameTop >= _frames.Length)
                return Result.Fail("Stks deserialisation: call stack overflow.");

            _frames[_frameTop++] = new CallFrame(
                returnPC:      returnPC,
                storeVariable: storeVar,
                argumentCount: argCount,
                locals:        locals,
                evalBase:      _evalTop);

            // Push eval values belonging to this frame
            for (var i = 0; i < evalCount; i++)
            {
                if (_evalTop >= _evalStack.Length)
                    return Result.Fail("Stks deserialisation: eval stack overflow.");
                _evalStack[_evalTop++] = (ushort)((stks[pos] << 8) | stks[pos + 1]);
                pos += 2;
            }
        }

        return Result.Ok();
    }

    // ── Quetzal serialisation (Stks chunk) ───────────────────────────────

    /// <summary>
    /// Serialises the full call stack into Quetzal Stks binary format.
    ///
    /// Per-frame layout (Quetzal 1.4 §4.4):
    ///   3 bytes: return PC (big-endian)
    ///   1 byte:  flags (bit4=discard result, bits0–3=arg count)
    ///   1 byte:  store variable
    ///   1 byte:  number of locals
    ///   2 bytes: eval-stack count for this frame (big-endian)
    ///   locals × 2 bytes (big-endian)
    ///   eval values × 2 bytes (big-endian)
    /// </summary>
    public byte[] SerialiseFrames()
    {
        var buf = new List<byte>();

        for (var i = 0; i < _frameTop; i++)
        {
            ref var f = ref _frames[i];

            // Number of eval values belonging to this frame
            var evalStart = f.EvalBase;
            var evalEnd   = i < _frameTop - 1 ? _frames[i + 1].EvalBase : _evalTop;
            var evalCount = evalEnd - evalStart;

            // Return PC — 3 bytes big-endian
            buf.Add((byte)(f.ReturnPC >> 16));
            buf.Add((byte)(f.ReturnPC >>  8));
            buf.Add((byte) f.ReturnPC);

            // Flags: bit4 = discard result, bits0–3 = arg count
            byte flags = (byte)(f.ArgumentCount & 0x0F);
            if (f.StoreVariable == 0xFF) flags |= 0x10;
            buf.Add(flags);

            // Quetzal 1.4 §4.4: store variable is undefined when discarding;
            // write 0x00 (not 0xFF, our internal sentinel) for cross-interpreter compatibility.
            buf.Add(f.StoreVariable == 0xFF ? (byte)0x00 : f.StoreVariable);
            buf.Add((byte)f.Locals.Length);

            // Eval count — 2 bytes big-endian
            buf.Add((byte)(evalCount >> 8));
            buf.Add((byte) evalCount);

            // Locals
            foreach (var l in f.Locals)
            {
                buf.Add((byte)(l >> 8));
                buf.Add((byte) l);
            }

            // Eval slice for this frame
            for (var j = 0; j < evalCount; j++)
            {
                var v = _evalStack[evalStart + j];
                buf.Add((byte)(v >> 8));
                buf.Add((byte) v);
            }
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
