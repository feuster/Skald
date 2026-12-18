namespace Skald.Glulx;

public sealed partial class GlulxVm
{
    // Operand signature per opcode: L = load operand, S = store operand (spec section 2).
    static readonly string?[] Sigs = BuildSigs();

    static string?[] BuildSigs()
    {
        var s = new string?[0x240];
        void Def(string sig, params int[] ops) { foreach (var o in ops) s[o] = sig; }
        Def("", 0x00, 0x120, 0x122, 0x129, 0x52);
        Def("LLS", 0x10, 0x11, 0x12, 0x13, 0x14, 0x18, 0x19, 0x1A, 0x1C, 0x1D, 0x1E, 0x30, 0x48, 0x49, 0x4A, 0x4B,
            0x100, 0x130, 0x161, 0x1A0, 0x1A1, 0x1A2, 0x1A3, 0x1AB, 0x1B6);
        Def("LS", 0x123, 0x124, 0x15, 0x1B, 0x40, 0x41, 0x42, 0x44, 0x45, 0x51, 0x103, 0x110, 0x160, 0x178, 0x190, 0x191, 0x192, 0x198, 0x199,
            0x1A8, 0x1A9, 0x1AA, 0x1B0, 0x1B1, 0x1B2, 0x1B3, 0x1B4, 0x1B5);
        Def("L", 0x20, 0x31, 0x54, 0x70, 0x71, 0x72, 0x73, 0x101, 0x104, 0x111, 0x141, 0x179);
        Def("S", 0x50, 0x102, 0x121, 0x125, 0x126, 0x128, 0x140);
        Def("LL", 0x22, 0x23, 0x33, 0x34, 0x53, 0x127, 0x149, 0x170, 0x180, 0x181, 0x1C8, 0x1C9);
        Def("LLL", 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B, 0x2C, 0x2D, 0x171, 0x1C2, 0x1C3, 0x1C4, 0x1C5, 0x238, 0x239);
        Def("SL", 0x32);
        Def("LLL", 0x4C, 0x4D, 0x4E, 0x4F);
        Def("SS", 0x148);
        Def("LLLLLLLS", 0x150, 0x151);
        Def("LLLLLLS", 0x152);
        Def("LLLS", 0x162);
        Def("LLLLS", 0x163);
        Def("LLLL", 0x1C0, 0x1C1);
        Def("LSS", 0x200, 0x203);
        Def("LLS", 0x201, 0x202, 0x204);
        Def("LLSS", 0x1A4 /*fmod: L L S S*/, 0x208, 0x209, 0x218, 0x219, 0x21A, 0x220, 0x221, 0x222, 0x223, 0x224, 0x225);
        Def("LLLLSS", 0x210, 0x211, 0x212, 0x213, 0x214, 0x215, 0x21B, 0x226);
        Def("LLLLL", 0x232, 0x233, 0x234, 0x235);
        Def("LLLLLLL", 0x230, 0x231);
        return s;
    }

    /// <summary>Executes one instruction.</summary>
    public void Step()
    {
        var at = pc;
        history[histPos++ & 15] = at;
        try { StepCore(); }
        catch (GlulxException e) when (!e.Message.Contains(" at pc ")) { throw new GlulxException($"{e.Message} (opcode at pc {at:X}, op {lastOp:X}; last pcs {string.Join(' ', Enumerable.Range(0, 16).Select(i => history[(histPos + i) & 15].ToString("X")))})"); }
    }

    readonly uint[] history = new uint[16];
    int histPos;

    uint lastOp;

    void StepCore()
    {
        var op = ReadOpcode();
        lastOp = op;
        var sig = op < Sigs.Length ? Sigs[op] : null;
        if (sig is null) throw new GlulxException($"Unknown opcode {op:X}.");
        opSize = op == 0x42 ? 1 : op == 0x41 ? 2 : 4;
        var n = sig.Length;
        var modes = pc;
        pc += (uint)((n + 1) / 2);
        for (var i = 0; i < n; i++)
        {
            var mb = ReadByte(modes + (uint)(i >> 1));
            var mode = (i & 1) == 0 ? mb & 0xF : mb >> 4;
            M[i] = (byte)mode;
            if (sig[i] == 'L') L[i] = Load(mode); else DecodeStore(i, mode);
        }
        Exec(op);
    }

    void Exec(uint op)
    {
        switch (op)
        {
            case 0x00: break;
            // integer math
            case 0x10: Store(2, L[0] + L[1]); break;
            case 0x11: Store(2, L[0] - L[1]); break;
            case 0x12: Store(2, L[0] * L[1]); break;
            case 0x13:
                if (L[1] == 0) throw new GlulxException("Division by zero.");
                if ((int)L[0] == int.MinValue && (int)L[1] == -1) throw new GlulxException("Division overflow (-0x80000000 / -1).");
                Store(2, (uint)((int)L[0] / (int)L[1])); break;
            case 0x14:
                if (L[1] == 0) throw new GlulxException("Remainder by zero.");
                if ((int)L[0] == int.MinValue && (int)L[1] == -1) throw new GlulxException("Remainder overflow (-0x80000000 % -1).");
                Store(2, (uint)((int)L[0] % (int)L[1])); break;
            case 0x15: Store(1, (uint)-(int)L[0]); break;
            case 0x18: Store(2, L[0] & L[1]); break;
            case 0x19: Store(2, L[0] | L[1]); break;
            case 0x1A: Store(2, L[0] ^ L[1]); break;
            case 0x1B: Store(1, ~L[0]); break;
            case 0x1C: Store(2, L[1] >= 32 ? 0 : L[0] << (int)L[1]); break;
            case 0x1D: Store(2, L[1] >= 32 ? ((int)L[0] < 0 ? 0xFFFFFFFF : 0) : (uint)((int)L[0] >> (int)L[1])); break;
            case 0x1E: Store(2, L[1] >= 32 ? 0 : L[0] >> (int)L[1]); break;
            // branches
            case 0x20: Branch(L[0]); break;
            case 0x22: if (L[0] == 0) Branch(L[1]); break;
            case 0x23: if (L[0] != 0) Branch(L[1]); break;
            case 0x24: if (L[0] == L[1]) Branch(L[2]); break;
            case 0x25: if (L[0] != L[1]) Branch(L[2]); break;
            case 0x26: if ((int)L[0] < (int)L[1]) Branch(L[2]); break;
            case 0x27: if ((int)L[0] >= (int)L[1]) Branch(L[2]); break;
            case 0x28: if ((int)L[0] > (int)L[1]) Branch(L[2]); break;
            case 0x29: if ((int)L[0] <= (int)L[1]) Branch(L[2]); break;
            case 0x2A: if (L[0] < L[1]) Branch(L[2]); break;
            case 0x2B: if (L[0] >= L[1]) Branch(L[2]); break;
            case 0x2C: if (L[0] > L[1]) Branch(L[2]); break;
            case 0x2D: if (L[0] <= L[1]) Branch(L[2]); break;
            case 0x104: pc = L[0]; break;
            // calls
            case 0x30: CallFunction(L[0], PopArgs(L[1]), DT[2], DA[2], pc); break;
            case 0x31: ReturnValue(L[0]); break;
            case 0x32: // catch S1 L1
            {
                PushStub(DT[0], DA[0], pc, fp);
                StoreTo(DT[0], DA[0], sp, 4);
                Branch(L[1]);
                break;
            }
            case 0x33: // throw L1 L2
            {
                var token = L[1];
                if (token < 16 || token > sp || (token & 3) != 0) throw new GlulxException("Invalid catch token.");
                sp = token;
                var (dt, da, spc, sfp) = PopStub();
                fp = sfp; LoadFrame(); pc = spc;
                StoreTo(dt, da, L[0]);
                break;
            }
            case 0x34: // tailcall
            {
                var args = PopArgs(L[1]);
                sp = fp;
                EnterFunction(L[0], args);
                break;
            }
            case 0x160: CallFunction(L[0], [], DT[1], DA[1], pc); break;
            case 0x161: CallFunction(L[0], [L[1]], DT[2], DA[2], pc); break;
            case 0x162: CallFunction(L[0], [L[1], L[2]], DT[3], DA[3], pc); break;
            case 0x163: CallFunction(L[0], [L[1], L[2], L[3]], DT[4], DA[4], pc); break;
            // moving data
            case 0x40: Store(1, L[0]); break;
            case 0x41: Store(1, L[0] & 0xFFFF); break;
            case 0x42: Store(1, L[0] & 0xFF); break;
            case 0x44: Store(1, (uint)(short)L[0]); break;
            case 0x45: Store(1, (uint)(sbyte)L[0]); break;
            // arrays
            case 0x48: Store(2, ReadWord(L[0] + 4 * L[1])); break;
            case 0x49: Store(2, ReadU16(L[0] + 2 * L[1])); break;
            case 0x4A: Store(2, ReadByte(L[0] + L[1])); break;
            case 0x4B: { var (a, b) = BitAddr(L[0], L[1]); Store(2, (uint)(ReadByte(a) >> b & 1)); break; }
            case 0x4C: WriteWord(L[0] + 4 * L[1], L[2]); break;
            case 0x4D: WriteU16(L[0] + 2 * L[1], (ushort)L[2]); break;
            case 0x4E: WriteByte(L[0] + L[1], (byte)L[2]); break;
            case 0x4F:
            {
                var (a, b) = BitAddr(L[0], L[1]);
                var v = ReadByte(a);
                WriteByte(a, (byte)(L[2] != 0 ? v | 1 << b : v & ~(1 << b)));
                break;
            }
            // stack
            case 0x50: Store(0, StackCount); break;
            case 0x51:
            {
                if (L[0] >= StackCount) throw new GlulxException("stkpeek beyond the stack.");
                Store(1, StackRead(sp - 4 - 4 * L[0]));
                break;
            }
            case 0x52:
            {
                if (StackCount < 2) throw new GlulxException("stkswap needs two values.");
                var a = StackRead(sp - 4); var b = StackRead(sp - 8);
                StackWrite(sp - 4, b); StackWrite(sp - 8, a);
                break;
            }
            case 0x53: StackRoll(L[0], (int)L[1]); break;
            case 0x54:
            {
                if (L[0] > StackCount) throw new GlulxException("stkcopy beyond the stack.");
                for (var i = 0u; i < L[0]; i++) Push(StackRead(sp - 4 * L[0]));
                break;
            }
            // output
            case 0x70: StreamChar(L[0] & 0xFF); break;
            case 0x71: StreamNumber((int)L[0], 0, false); break;
            case 0x72: StreamString(L[0], 0, 0, false); break;
            case 0x73: StreamChar(L[0]); break;
            // misc
            case 0x100: Store(2, Gestalt(L[0], L[1])); break;
            case 0x101:
                if (DebugTrap is null) throw new GlulxException($"debugtrap {L[0]}.");
                DebugTrap(L[0]); break;
            case 0x102: Store(0, (uint)mem.Length); break;
            case 0x103: Store(1, SetMemSize(L[0])); break;
            case 0x110:
            {
                var r = (int)L[0];
                uint v = r == 0 ? (uint)rng.NextInt64(0, 1L << 32) : r > 0 ? (uint)rng.NextInt64(0, r) : (uint)(int)(-rng.NextInt64(0, -(long)r));
                Store(1, v);
                break;
            }
            case 0x111: rng = NewRandom(L[0]); break;
            case 0x120: Halted = true; break;
            case 0x121: Store(0, Verify() ? 0u : 1u); break;
            case 0x122: Reset(first: false); break;
            case 0x123: Store(1, SaveGame(L[0])); break;
            case 0x124: { if (!RestoreGame(L[0])) Store(1, 1); break; }
            case 0x125: Store(0, SaveUndo()); break;
            case 0x126: { if (!RestoreUndo()) Store(0, 1); break; }
            case 0x127: protectStart = L[0]; protectLen = L[1]; break;
            case 0x128: Store(0, undo.Count > 0 ? 0u : 1u); break;
            case 0x129: if (undo.Count > 0) undo.RemoveAt(undo.Count - 1); break;
            case 0x130: Store(2, host.Glk(this, L[0], PopArgs(L[1]))); break;
            case 0x140: Store(0, decodeTbl); break;
            case 0x141: decodeTbl = L[0]; break;
            case 0x148: StoreTo(DT[0], DA[0], iosys); StoreTo(DT[1], DA[1], iorock); break;
            case 0x149:
                iosys = L[0] is 0 or 1 or 2 ? L[0] : 0;
                iorock = iosys == 0 ? 0 : L[1];
                break;
            case 0x150: Store(7, LinearSearch()); break;
            case 0x151: Store(7, BinarySearch()); break;
            case 0x152: Store(6, LinkedSearch()); break;
            case 0x170: MemZero(L[0], L[1]); break;
            case 0x171: MemCopy(L[0], L[1], L[2]); break;
            case 0x178: Store(1, Malloc(L[0])); break;
            case 0x179: Mfree(L[0]); break;
            // shortcut: accelerated functions are not implemented (gestalt AccelFunc says 0); the game's own code runs instead
            case 0x180: case 0x181: break;
            default:
                if (!ExecMath(op)) throw new GlulxException($"Unimplemented opcode {op:X}.");
                break;
        }
    }

    static (uint addr, int bit) BitAddr(uint baseAddr, uint index)
    {
        var i = (int)index;
        return (baseAddr + (uint)(i >> 3), i & 7);   // arithmetic shift/mask: negative bit numbers count backwards
    }

    uint[] PopArgs(uint count)
    {
        if (count > StackCount) throw new GlulxException("Too many call arguments for the stack.");
        var a = new uint[count];
        for (var i = 0; i < count; i++) a[i] = Pop();
        return a;
    }

    void StackRoll(uint count, int places)
    {
        if (count == 0 || places == 0) return;
        if (count > StackCount) throw new GlulxException("stkroll beyond the stack.");
        var p = places % (int)count;
        if (p < 0) p += (int)count;
        if (p == 0) return;
        var items = new uint[count];
        var baseAddr = sp - 4 * count;
        for (var i = 0u; i < count; i++) items[i] = StackRead(baseAddr + 4 * i);
        // rotating "up" moves the top p values to the bottom of the group
        for (var i = 0u; i < count; i++) StackWrite(baseAddr + 4 * ((i + (uint)p) % count), items[i]);
    }

    uint Gestalt(uint selector, uint arg) => selector switch
    {
        0 => SpecVersion,
        1 => 0x00010000,           // terp version 1.0.0
        2 or 3 or 5 or 6 or 7 or 9 or 11 or 12 or 13 => 1,
        4 => arg is 0 or 1 or 2 ? 1u : 0u,
        8 => heapStart,
        10 => 0,                   // AccelFunc: none implemented
        _ => 0,
    };

    // ---- search opcodes --------------------------------------------------------------------------------------

    bool KeyEquals(uint key, uint keySize, uint recordKey, bool indirect)
    {
        if (indirect)
        {
            for (uint i = 0; i < keySize; i++) if (ReadByte(key + i) != ReadByte(recordKey + i)) return false;
            return true;
        }
        var v = ReadSized(recordKey, keySize == 1 ? 1 : keySize == 2 ? 2 : 4);
        return keySize switch { 1 => (byte)key == (byte)v, 2 => (ushort)key == (ushort)v, _ => key == v };
    }

    bool KeyIsZero(uint recordKey, uint keySize)
    {
        for (uint i = 0; i < keySize; i++) if (ReadByte(recordKey + i) != 0) return false;
        return true;
    }

    uint LinearSearch()
    {
        uint key = L[0], keySize = L[1], start = L[2], structSize = L[3], num = L[4], keyOff = L[5], opts = L[6];
        bool indirect = (opts & 1) != 0, zeroTerm = (opts & 2) != 0, retIndex = (opts & 4) != 0;
        if (!indirect && keySize is not (1 or 2 or 4)) throw new GlulxException("Bad key size for a direct search.");
        for (uint i = 0; num == 0xFFFFFFFF || i < num; i++)
        {
            var rec = start + i * structSize;
            if (KeyEquals(key, keySize, rec + keyOff, indirect)) return retIndex ? i : rec;
            if (zeroTerm && KeyIsZero(rec + keyOff, keySize)) break;
        }
        return retIndex ? 0xFFFFFFFF : 0;
    }

    uint BinarySearch()
    {
        uint key = L[0], keySize = L[1], start = L[2], structSize = L[3], num = L[4], keyOff = L[5], opts = L[6];
        bool indirect = (opts & 1) != 0, retIndex = (opts & 4) != 0;
        if (!indirect && keySize is not (1 or 2 or 4)) throw new GlulxException("Bad key size for a direct search.");
        var keyBytes = new byte[keySize];
        for (uint i = 0; i < keySize; i++)
            keyBytes[i] = indirect ? ReadByte(key + i) : (byte)(key >> (int)(8 * (keySize - 1 - i)));
        uint lo = 0, hi = num;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            var rec = start + mid * structSize;
            var cmp = 0;
            for (uint i = 0; i < keySize && cmp == 0; i++) cmp = ReadByte(rec + keyOff + i).CompareTo(keyBytes[i]);
            if (cmp == 0) return retIndex ? mid : rec;
            if (cmp < 0) lo = mid + 1; else hi = mid;
        }
        return retIndex ? 0xFFFFFFFF : 0;
    }

    uint LinkedSearch()
    {
        uint key = L[0], keySize = L[1], node = L[2], keyOff = L[3], nextOff = L[4], opts = L[5];
        bool indirect = (opts & 1) != 0, zeroTerm = (opts & 2) != 0;
        if (!indirect && keySize is not (1 or 2 or 4)) throw new GlulxException("Bad key size for a direct search.");
        while (node != 0)
        {
            if (KeyEquals(key, keySize, node + keyOff, indirect)) return node;
            if (zeroTerm && KeyIsZero(node + keyOff, keySize)) break;
            node = ReadWord(node + nextOff);
        }
        return 0;
    }

    void MemZero(uint count, uint addr)
    {
        if (count == 0) return;
        CheckW(addr, checked((int)count));
        Array.Clear(mem, (int)addr, (int)count);
    }

    void MemCopy(uint count, uint from, uint to)
    {
        if (count == 0) return;
        Check(from, checked((int)count));
        CheckW(to, (int)count);
        Buffer.BlockCopy(mem, (int)from, mem, (int)to, (int)count);   // handles overlap like memmove
    }

    bool Verify()
    {
        if (image.Length < extStart) return false;
        uint sum = 0;
        for (uint a = 0; a + 4 <= extStart; a += 4)
            if (a != 32) sum += (uint)image[a] << 24 | (uint)image[a + 1] << 16 | (uint)image[a + 2] << 8 | image[a + 3];
        return sum == ReadImage32(32);
    }
}
