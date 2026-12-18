namespace Skald.Glulx;

/// <summary>Fatal VM error (bad opcode, memory access outside the map, stack overflow, ...).</summary>
public sealed class GlulxException(string message) : Exception(message);

/// <summary>I/O side of the VM: the Glk dispatch and the Glk output stream, plus the streams used by save/restore.</summary>
public interface IGlkHost
{
    /// <summary>The glk opcode: selector and the raw popped argument list (first argument first). Stack references (-1)
    /// are resolved by the host with <see cref="GlulxVm.Pop"/>/<see cref="GlulxVm.Push"/>. Returns the value for the store operand.</summary>
    uint Glk(GlulxVm vm, uint selector, uint[] args);

    /// <summary>One character of output while the Glk I/O system is selected (Latin-1 for streamchar, any code point otherwise).</summary>
    void PutChar(uint ch);

    /// <summary>save: writes the state to the Glk stream <paramref name="stream"/>; false = failed.</summary>
    bool WriteSaveStream(uint stream, byte[] data);

    /// <summary>restore: the whole content of the Glk stream, or null on failure.</summary>
    byte[]? ReadSaveStream(uint stream);
}

/// <summary>
/// Glulx virtual machine (spec 3.1.3): memory map, stack with call frames and call stubs, opcodes, strings, heap, undo,
/// Quetzal-style save files. The Glk functions are not part of the VM; the <c>glk</c> opcode is handed to <see cref="IGlkHost"/>.
/// </summary>
public sealed partial class GlulxVm
{
    public const uint SpecVersion = 0x00030103;

    byte[] mem = [];
    readonly byte[] image;
    readonly IGlkHost host;
    uint ramStart, extStart, origEndMem, stackSize, startFunc, origDecodeTbl;
    byte[] stack = [];
    uint sp, fp, frameLen, localsPos, pc;
    uint decodeTbl, iosys, iorock;
    Random rng;
    uint protectStart, protectLen;

    public bool Halted { get; private set; }

    /// <summary>Program counter (diagnostics).</summary>
    public uint Pc => pc;

    /// <summary>Stops the program (glk_exit, end of input).</summary>
    public void Halt() => Halted = true;
    public uint IoSystem => iosys;
    public uint IoRock => iorock;
    public uint ProgramCounter => pc;
    public uint MemorySize => (uint)mem.Length;
    public uint RamStart => ramStart;
    public uint StackPointer => sp;
    /// <summary>Number of values the program can pop in the current call frame.</summary>
    public uint StackCount => (sp - (fp + frameLen)) / 4;
    /// <summary>Called for the debugtrap opcode; default is a fatal error.</summary>
    public Action<uint>? DebugTrap { get; set; }

    public GlulxVm(byte[] gameImage, IGlkHost glkHost)
    {
        image = gameImage;
        host = glkHost;
        rng = NewRandom(0);
        Reset(first: true);
    }

    /// <summary>True when the bytes start with the Glulx magic number and carry an accepted version (2.0.0 to 3.1.*).</summary>
    public static bool IsAcceptedImage(byte[] d) =>
        d.Length >= 36 && d[0] == 'G' && d[1] == 'l' && d[2] == 'u' && d[3] == 'l'
        && ((uint)d[4] << 24 | (uint)d[5] << 16 | (uint)d[6] << 8 | d[7]) is >= 0x00020000 and <= 0x000301FF;

    static Random NewRandom(uint seed)
    {
        if (seed != 0) return new Random((int)seed);
        if (uint.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var env) && env != 0) return new Random((int)env);
        return new Random();
    }

    // ---- start / restart -------------------------------------------------------------------------------------

    void Reset(bool first)
    {
        if (!IsAcceptedImage(image)) throw new GlulxException("Not a Glulx game file (magic number or version).");
        ramStart = ReadImage32(8); extStart = ReadImage32(12); origEndMem = ReadImage32(16);
        stackSize = ReadImage32(20); startFunc = ReadImage32(24); origDecodeTbl = ReadImage32(28);
        if (ramStart < 256 || (ramStart & 0xFF) != 0 || (extStart & 0xFF) != 0 || extStart < ramStart || origEndMem < extStart)
            throw new GlulxException("Bad memory map in the Glulx header.");
        if (image.Length < extStart) throw new GlulxException("Game file shorter than EXTSTART.");
        if (stackSize == 0 || stackSize > 256u * 1024 * 1024) throw new GlulxException("Bad stack size in the Glulx header.");

        var protectedBytes = !first && protectLen > 0 && (ulong)protectStart + protectLen <= (ulong)mem.Length
            ? mem[(int)protectStart..(int)(protectStart + protectLen)] : null;
        mem = new byte[origEndMem];
        Array.Copy(image, mem, extStart);
        if (protectedBytes is not null && (ulong)protectStart + protectLen <= (ulong)mem.Length)
            Array.Copy(protectedBytes, 0, mem, protectStart, protectedBytes.Length);
        if (first || stack.Length != stackSize) stack = new byte[stackSize];
        sp = fp = frameLen = localsPos = 0;
        decodeTbl = origDecodeTbl; iosys = 0; iorock = 0;
        heapStart = 0; blocks.Clear();
        Halted = false;
        EnterFunction(startFunc, []);
    }

    uint ReadImage32(int a) => (uint)image[a] << 24 | (uint)image[a + 1] << 16 | (uint)image[a + 2] << 8 | image[a + 3];

    /// <summary>Runs until the program quits (return from the start function, quit opcode).</summary>
    public void Run()
    {
        while (!Halted) Step();
    }

    // ---- memory ----------------------------------------------------------------------------------------------

    void Check(uint a, int n)
    {
        if ((ulong)a + (ulong)n > (ulong)mem.Length) throw new GlulxException($"Memory access outside the map at {a:X8}.");
    }

    public byte ReadByte(uint a) { Check(a, 1); return mem[a]; }
    public ushort ReadU16(uint a) { Check(a, 2); return (ushort)(mem[a] << 8 | mem[a + 1]); }
    public uint ReadWord(uint a) { Check(a, 4); return (uint)mem[a] << 24 | (uint)mem[a + 1] << 16 | (uint)mem[a + 2] << 8 | mem[a + 3]; }

    void CheckW(uint a, int n)
    {
        Check(a, n);
        if (a < ramStart) throw new GlulxException($"Write to ROM at {a:X8}.");
    }

    public void WriteByte(uint a, byte v) { CheckW(a, 1); mem[a] = v; }
    public void WriteU16(uint a, ushort v) { CheckW(a, 2); mem[a] = (byte)(v >> 8); mem[a + 1] = (byte)v; }
    public void WriteWord(uint a, uint v)
    {
        CheckW(a, 4);
        mem[a] = (byte)(v >> 24); mem[a + 1] = (byte)(v >> 16); mem[a + 2] = (byte)(v >> 8); mem[a + 3] = (byte)v;
    }

    uint ReadSized(uint a, int size) => size switch { 1 => ReadByte(a), 2 => ReadU16(a), _ => ReadWord(a) };
    void WriteSized(uint a, uint v, int size)
    {
        switch (size) { case 1: WriteByte(a, (byte)v); break; case 2: WriteU16(a, (ushort)v); break; default: WriteWord(a, v); break; }
    }

    // ---- stack -----------------------------------------------------------------------------------------------

    void CheckStack(uint a, int n)
    {
        if ((ulong)a + (ulong)n > (ulong)stack.Length) throw new GlulxException("Stack overflow.");
    }

    uint StackRead(uint a) => (uint)stack[a] << 24 | (uint)stack[a + 1] << 16 | (uint)stack[a + 2] << 8 | stack[a + 3];
    void StackWrite(uint a, uint v)
    {
        stack[a] = (byte)(v >> 24); stack[a + 1] = (byte)(v >> 16); stack[a + 2] = (byte)(v >> 8); stack[a + 3] = (byte)v;
    }

    /// <summary>Pushes a 32-bit value on the stack (used by opcodes and by the Glk host for output references).</summary>
    public void Push(uint v)
    {
        CheckStack(sp, 4);
        StackWrite(sp, v);
        sp += 4;
    }

    /// <summary>Pops a 32-bit value; popping below the current call frame is an error.</summary>
    public uint Pop()
    {
        if (sp < fp + frameLen + 4) throw new GlulxException("Stack underflow.");
        sp -= 4;
        return StackRead(sp);
    }

    uint PopRaw()
    {
        if (sp < 4) throw new GlulxException("Stack underflow.");
        sp -= 4;
        return StackRead(sp);
    }

    void LoadFrame()
    {
        frameLen = StackRead(fp);
        localsPos = StackRead(fp + 4);
    }

    uint LocalAddr(uint off, int size)
    {
        var a = fp + localsPos + off;
        if (off + (ulong)size > frameLen - localsPos) throw new GlulxException("Local variable outside the call frame.");
        return a;
    }

    uint ReadLocal(uint off, int size)
    {
        var a = LocalAddr(off, size);
        return size switch { 1 => stack[a], 2 => (uint)(stack[a] << 8 | stack[a + 1]), _ => StackRead(a) };
    }

    void WriteLocal(uint off, uint v, int size)
    {
        var a = LocalAddr(off, size);
        switch (size)
        {
            case 1: stack[a] = (byte)v; break;
            case 2: stack[a] = (byte)(v >> 8); stack[a + 1] = (byte)v; break;
            default: StackWrite(a, v); break;
        }
    }

    // ---- call stubs, calls, returns --------------------------------------------------------------------------

    void PushStub(uint destType, uint destAddr, uint stubPc, uint stubFp)
    {
        Push(destType); Push(destAddr); Push(stubPc); Push(stubFp);
    }

    (uint dt, uint da, uint pc, uint fp) PopStub()
    {
        var f = PopRaw(); var p = PopRaw(); var da = PopRaw(); var dt = PopRaw();
        return (dt, da, p, f);
    }

    /// <summary>Stores a result where a call stub (or store operand) says: 0 discard, 1 memory, 2 local, 3 stack.</summary>
    void StoreTo(uint destType, uint destAddr, uint v, int size = 4)
    {
        switch (destType)
        {
            case 0: break;
            case 1: WriteSized(destAddr, v, size); break;
            case 2: WriteLocal(destAddr, v, size); break;
            case 3: Push(v); break;
            default: throw new GlulxException($"Bad call stub destination type {destType}.");
        }
    }

    /// <summary>Pushes a call stub for the return to <paramref name="returnPc"/> and enters the function.</summary>
    void CallFunction(uint addr, uint[] args, uint destType, uint destAddr, uint returnPc)
    {
        PushStub(destType, destAddr, returnPc, fp);
        EnterFunction(addr, args);
    }

    void EnterFunction(uint addr, uint[] args)
    {
        var type = ReadByte(addr);
        if (type != 0xC0 && type != 0xC1) throw new GlulxException($"Call to a non-function at {addr:X8} (type {type:X2}).");
        var pairs = new List<(int size, int count)>();
        var p = addr + 1;
        for (; ; p += 2)
        {
            int lt = ReadByte(p), lc = ReadByte(p + 1);
            if (lt == 0 && lc == 0) break;
            if (lt is not (1 or 2 or 4)) throw new GlulxException($"Bad local type {lt} in function {addr:X8}.");
            if (lc != 0) pairs.Add((lt, lc));
        }
        var codeStart = p + 2;
        var formatLen = (uint)(pairs.Count * 2 + 2);
        var lpos = 8 + ((formatLen + 3) & ~3u);
        uint off = 0;
        foreach (var (size, count) in pairs)
            for (var k = 0; k < count; k++) { off = (uint)((off + size - 1) & ~(size - 1)); off += (uint)size; }
        var localsSize = (off + 3) & ~3u;
        var newFp = sp;
        var total = lpos + localsSize;
        CheckStack(newFp, (int)total + (type == 0xC0 ? 4 * (args.Length + 1) : 0));
        Array.Clear(stack, (int)newFp, (int)total);
        StackWrite(newFp, total);
        StackWrite(newFp + 4, lpos);
        var w = newFp + 8;
        foreach (var (size, count) in pairs)
        {
            stack[w++] = (byte)size; stack[w++] = (byte)count;
        }
        fp = newFp; frameLen = total; localsPos = lpos;
        sp = fp + frameLen;
        if (type == 0xC0)
        {
            for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
            Push((uint)args.Length);
        }
        else
        {
            uint o = 0; var j = 0;
            foreach (var (size, count) in pairs)
                for (var k = 0; k < count; k++)
                {
                    o = (uint)((o + size - 1) & ~(size - 1));
                    if (j < args.Length) WriteLocal(o, args[j], size);
                    j++; o += (uint)size;
                }
        }
        pc = codeStart;
    }

    void ReturnValue(uint v)
    {
        sp = fp;
        if (sp == 0) { Halted = true; return; }
        var (dt, da, spc, sfp) = PopStub();
        fp = sfp; LoadFrame();
        pc = spc;
        switch (dt)
        {
            case 10: StreamString(spc, 10, (int)da, true); break;
            case 12: StreamNumber((int)spc, da, true); break;
            case 13: StreamString(spc, 13, 0, true); break;
            case 14: StreamString(spc, 14, 0, true); break;
            case 11: throw new GlulxException("Return into a string-end call stub.");
            default: StoreTo(dt, da, v); break;
        }
    }

    void Branch(uint offset)
    {
        if (offset is 0 or 1) ReturnValue(offset);
        else pc = (uint)(pc + (int)offset - 2);
    }

    // ---- operand decoding ------------------------------------------------------------------------------------

    readonly uint[] L = new uint[8];     // loaded operand values
    readonly byte[] M = new byte[8];     // addressing modes
    readonly uint[] DT = new uint[8];    // store destinations: call stub type ...
    readonly uint[] DA = new uint[8];    // ... and address
    int opSize = 4;

    uint Load(int mode)
    {
        switch (mode)
        {
            case 0: return 0;
            case 1: return (uint)(sbyte)ReadByte(pc++);
            case 2: { var v = (uint)(short)ReadU16(pc); pc += 2; return v; }
            case 3: { var v = ReadWord(pc); pc += 4; return v; }
            case 5: return ReadSized(ReadByte(pc++), opSize);
            case 6: { var a = ReadU16(pc); pc += 2; return ReadSized(a, opSize); }
            case 7: { var a = ReadWord(pc); pc += 4; return ReadSized(a, opSize); }
            case 8: return Pop();
            case 9: return ReadLocal(ReadByte(pc++), opSize);
            case 10: { var a = ReadU16(pc); pc += 2; return ReadLocal(a, opSize); }
            case 11: { var a = ReadWord(pc); pc += 4; return ReadLocal(a, opSize); }
            case 13: return ReadSized(ramStart + ReadByte(pc++), opSize);
            case 14: { var a = ReadU16(pc); pc += 2; return ReadSized(ramStart + a, opSize); }
            case 15: { var a = ReadWord(pc); pc += 4; return ReadSized(ramStart + a, opSize); }
            default: throw new GlulxException($"Bad load addressing mode {mode}.");
        }
    }

    void DecodeStore(int i, int mode)
    {
        switch (mode)
        {
            case 0: DT[i] = 0; DA[i] = 0; break;
            case 5: DT[i] = 1; DA[i] = ReadByte(pc++); break;
            case 6: DT[i] = 1; DA[i] = ReadU16(pc); pc += 2; break;
            case 7: DT[i] = 1; DA[i] = ReadWord(pc); pc += 4; break;
            case 8: DT[i] = 3; DA[i] = 0; break;
            case 9: DT[i] = 2; DA[i] = ReadByte(pc++); break;
            case 10: DT[i] = 2; DA[i] = ReadU16(pc); pc += 2; break;
            case 11: DT[i] = 2; DA[i] = ReadWord(pc); pc += 4; break;
            case 13: DT[i] = 1; DA[i] = ramStart + ReadByte(pc++); break;
            case 14: DT[i] = 1; DA[i] = ramStart + ReadU16(pc); pc += 2; break;
            case 15: DT[i] = 1; DA[i] = ramStart + ReadWord(pc); pc += 4; break;
            default: throw new GlulxException($"Bad store addressing mode {mode}.");
        }
    }

    void Store(int i, uint v) => StoreTo(DT[i], DA[i], v, opSize);

    uint ReadOpcode()
    {
        var b = ReadByte(pc++);
        if (b < 0x80) return b;
        if (b < 0xC0) return (uint)((b & 0x3F) << 8 | ReadByte(pc++));
        var v = (uint)(b & 0x0F) << 24 | (uint)ReadByte(pc++) << 16;
        v |= (uint)ReadByte(pc++) << 8;
        v |= ReadByte(pc++);
        return v;
    }
}
