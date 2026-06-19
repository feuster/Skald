using Skald.Memory;

namespace Skald.CPU;

/// <summary>
/// Decodes Z-Machine instruction format and operands (Z-Machine Standard 1.1 §4).
///
/// Opcode forms:
///   LONG   (bit 7=0):          2OP, operand types from bits 6/5
///   SHORT  (bits 7–6 = 10):    0OP or 1OP, operand type from bits 5–4
///   VAR    (bits 7–6 = 11):    2OP or VAR, operand types from a following type byte
///   EXT    (byte = 0xBE):      Extended, second byte is opcode, VAR operand types
///
/// Operand types (2 bits each):
///   00 = Large constant (2 bytes)
///   01 = Small constant (1 byte)
///   10 = Variable
///   11 = Omitted
/// </summary>
public sealed class OpcodeDispatcher
{
    private readonly MemoryManager _mem;
    private readonly ZStack        _stack;

    public OpcodeDispatcher(MemoryManager mem, ZStack stack)
    {
        _mem   = mem;
        _stack = stack;
    }

    // ── Instruction decode ────────────────────────────────────────────────

    /// <summary>
    /// Decodes one instruction at <paramref name="pc"/>.
    /// Advances <paramref name="pc"/> past the opcode and operands.
    /// Branch/store/literal-string bytes are NOT consumed here.
    /// </summary>
    public Instruction Decode(ref int pc)
    {
        var opByte = _mem.ReadByte(pc++).OrDefault(0);

        // EXT (0xBE)
        if (opByte == 0xBE)
        {
            var extOp          = _mem.ReadByte(pc++).OrDefault(0);
            var (vals, types)  = ReadVarOperands(ref pc);
            return new Instruction(InstructionForm.Ext, OpcodeClass.Ext, extOp, vals, types);
        }

        // SHORT form (bits 7–6 == 10)
        if ((opByte & 0xC0) == 0x80)
        {
            var opNum    = opByte & 0x0F;
            var typeBits = (opByte >> 4) & 0x03;

            if (typeBits == 0x03)
                return new Instruction(InstructionForm.Short, OpcodeClass.Op0, opNum,
                    Array.Empty<ushort>(), Array.Empty<OperandType>());

            var (v, t) = ReadOperandOfType((OperandType)typeBits, ref pc);
            return new Instruction(InstructionForm.Short, OpcodeClass.Op1, opNum,
                new[] { v }, new[] { t });
        }

        // LONG form (bit 7 == 0)
        if ((opByte & 0x80) == 0)
        {
            var opNum = opByte & 0x1F;
            var t1    = (opByte & 0x40) != 0 ? OperandType.Variable : OperandType.SmallConst;
            var t2    = (opByte & 0x20) != 0 ? OperandType.Variable : OperandType.SmallConst;
            var (v1, _) = ReadOperandOfType(t1, ref pc);
            var (v2, _) = ReadOperandOfType(t2, ref pc);
            return new Instruction(InstructionForm.Long, OpcodeClass.Op2, opNum,
                new[] { v1, v2 }, new[] { t1, t2 });
        }

        // VAR form (bits 7–6 == 11)
        {
            var isVar   = (opByte & 0x20) != 0;
            var opNum   = opByte & 0x1F;
            var opClass = isVar ? OpcodeClass.Var : OpcodeClass.Op2;

            // call_vs2 (VAR:0x0C) and call_vn2 (VAR:0x1A) use TWO type bytes,
            // allowing up to 8 operands (Z-Machine Standard 1.1 §4.4.3).
            // With only one type byte the second type byte was misread:
            //   call_vs2 consumed it as the store-variable index.
            //   call_vn2 (no store) left PC pointing into the middle of the
            //   type byte, corrupting the instruction stream on return.
            var doubleTypes = isVar
                              && (opNum == 0x0C || opNum == 0x1A)
                              && _mem.Header.Version >= 4;

            var (vals, types) = doubleTypes
                ? ReadDoubleVarOperands(ref pc)
                : ReadVarOperands(ref pc);

            return new Instruction(InstructionForm.Var, opClass, opNum, vals, types);
        }
    }

    // ── Operand reading ───────────────────────────────────────────────────

    private (ushort[] vals, OperandType[] types) ReadVarOperands(ref int pc)
    {
        var typeByte = _mem.ReadByte(pc++).OrDefault(0xFF);
        var vals     = new List<ushort>();
        var types    = new List<OperandType>();

        for (var shift = 6; shift >= 0; shift -= 2)
        {
            var t = (OperandType)((typeByte >> shift) & 0x03);
            if (t == OperandType.Omitted) break;
            var (v, _) = ReadOperandOfType(t, ref pc);
            vals.Add(v);
            types.Add(t);
        }

        return (vals.ToArray(), types.ToArray());
    }

    /// <summary>
    /// Reads two consecutive type bytes for call_vs2 / call_vn2,
    /// yielding up to 8 operands (Z-Machine Standard 1.1 §4.4.3).
    /// </summary>
    private (ushort[] vals, OperandType[] types) ReadDoubleVarOperands(ref int pc)
    {
        var tb1   = _mem.ReadByte(pc++).OrDefault(0xFF);
        var tb2   = _mem.ReadByte(pc++).OrDefault(0xFF);
        var bits  = (tb1 << 8) | tb2;   // 16 bits = 8 operand type pairs
        var vals  = new List<ushort>();
        var types = new List<OperandType>();

        for (var shift = 14; shift >= 0; shift -= 2)
        {
            var t = (OperandType)((bits >> shift) & 0x03);
            if (t == OperandType.Omitted) break;
            var (v, _) = ReadOperandOfType(t, ref pc);
            vals.Add(v);
            types.Add(t);
        }

        return (vals.ToArray(), types.ToArray());
    }

    private (ushort value, OperandType type) ReadOperandOfType(OperandType t, ref int pc)
    {
        switch (t)
        {
            case OperandType.LargeConst:
                var hi = _mem.ReadByte(pc++).OrDefault(0);
                var lo = _mem.ReadByte(pc++).OrDefault(0);
                return ((ushort)((hi << 8) | lo), t);

            case OperandType.SmallConst:
                return (_mem.ReadByte(pc++).OrDefault(0), t);

            case OperandType.Variable:
                var varNum = _mem.ReadByte(pc++).OrDefault(0);
                return (ReadVariable(varNum), t);

            default:
                return (0, t);
        }
    }

    // ── Variable access ───────────────────────────────────────────────────

    /// <summary>
    /// Reads variable varNum:
    ///   0x00      → pop evaluation stack
    ///   0x01–0x0F → local (1-based)
    ///   0x10–0xFF → global (memory at GlobalsAddr + (num−0x10)×2)
    /// </summary>
    public ushort ReadVariable(int varNum)
    {
        if (varNum == 0x00) return _stack.Pop();
        if (varNum <= 0x0F) return _stack.GetLocal(varNum);
        return _mem.ReadWord(_mem.Header.GlobalsAddr + (varNum - 0x10) * 2).OrDefault(0);
    }

    /// <summary>
    /// Writes variable varNum:
    ///   0x00      → push onto evaluation stack
    ///   0x01–0x0F → local
    ///   0x10–0xFF → global
    /// </summary>
    public void WriteVariable(int varNum, ushort value)
    {
        if (varNum == 0x00) { _stack.Push(value); return; }
        if (varNum <= 0x0F) { _stack.SetLocal(varNum, value); return; }
        _mem.WriteWord(_mem.Header.GlobalsAddr + (varNum - 0x10) * 2, value);
    }

    // ── Branch decoding ───────────────────────────────────────────────────

    /// <summary>
    /// Reads branch data at pc and advances past it.
    ///
    /// Bit 7: branch if true (1) or false (0)
    /// Bit 6: short offset (1=6-bit unsigned, 0=14-bit signed)
    /// Offset 0 → rfalse; offset 1 → rtrue; else PC += offset − 2
    /// </summary>
    public (bool branchIfTrue, int offset) ReadBranch(ref int pc)
    {
        var b1           = _mem.ReadByte(pc++).OrDefault(0);
        var branchIfTrue = (b1 & 0x80) != 0;

        int offset;
        if ((b1 & 0x40) != 0)
        {
            offset = b1 & 0x3F;   // 6-bit unsigned
        }
        else
        {
            var b2 = _mem.ReadByte(pc++).OrDefault(0);
            var raw = ((b1 & 0x3F) << 8) | b2;
            offset = (raw & 0x2000) != 0 ? raw - 0x4000 : raw;   // 14-bit signed
        }

        return (branchIfTrue, offset);
    }
}

// ── Instruction record ────────────────────────────────────────────────────────

public sealed class Instruction
{
    public InstructionForm Form     { get; }
    public OpcodeClass     Class    { get; }
    public int             Opcode   { get; }
    public ushort[]        Operands { get; }
    public OperandType[]   Types    { get; }

    public Instruction(InstructionForm form, OpcodeClass cls, int opcode,
                       ushort[] operands, OperandType[] types)
    {
        Form     = form;
        Class    = cls;
        Opcode   = opcode;
        Operands = operands;
        Types    = types;
    }
}

public enum InstructionForm { Long, Short, Var, Ext }
public enum OpcodeClass     { Op0, Op1, Op2, Var, Ext }
public enum OperandType     { LargeConst = 0, SmallConst = 1, Variable = 2, Omitted = 3 }
