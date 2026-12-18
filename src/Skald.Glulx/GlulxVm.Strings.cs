namespace Skald.Glulx;

public sealed partial class GlulxVm
{
    // Output goes through the current I/O system: 0 = null (discard), 1 = filter (call the rock function per character),
    // 2 = Glk (host.PutChar). Filtering needs call stubs of type 10-14, see spec 1.3.4 and 1.3.5.

    void PutOut(uint c)
    {
        if (iosys == 2) host.PutChar(c);
    }

    void StreamChar(uint c)
    {
        if (iosys == 1) CallFunction(iorock, [c], 0, 0, pc);
        else PutOut(c);
    }

    /// <summary>streamnum; <paramref name="pos"/> = next digit to print when resuming a filtered number.</summary>
    void StreamNumber(int n, uint pos, bool stubbed)
    {
        var digits = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (iosys != 1)
        {
            // also when a filter function switched the I/O system in the middle of the number: the rest goes to the new one
            for (var i = (int)pos; i < digits.Length; i++) PutOut(digits[i]);
            if (stubbed) { var (_, _, rpc, rfp) = PopStub(); fp = rfp; LoadFrame(); pc = rpc; }
            return;
        }
        if (!stubbed) PushStub(11, 0, pc, fp);
        if (pos < digits.Length)
        {
            CallFunction(iorock, [digits[(int)pos]], 12, pos + 1, (uint)n);
            return;
        }
        var (_, _, spc, sfp) = PopStub();
        fp = sfp; LoadFrame(); pc = spc;
    }

    /// <summary>
    /// Prints a string object. <paramref name="kind"/>: 0 = fresh string at <paramref name="addr"/> (type byte), 10 = resume a
    /// compressed string at byte <paramref name="addr"/>, bit <paramref name="bit"/>, 13/14 = resume an E0/E2 string at the next
    /// character. <paramref name="stubbed"/>: a type-10/11 stub already sits on the stack below this string.
    /// Returns after the string is finished, or after it called a function (execution then continues in that function).
    /// </summary>
    void StreamString(uint addr, int kind, int bit, bool stubbed)
    {
        var filter = iosys == 1;
        for (; ; )
        {
            var type = kind == 0 ? ReadByte(addr) : kind == 10 ? (byte)0xE1 : kind == 13 ? (byte)0xE0 : (byte)0xE2;
            switch (type)
            {
                case 0xE0:
                    if (kind == 0) addr++;
                    if (!filter)
                    {
                        for (byte c; (c = ReadByte(addr)) != 0; addr++) PutOut(c);
                        break;
                    }
                    if (!stubbed) { PushStub(11, 0, pc, fp); stubbed = true; }
                    {
                        var c = ReadByte(addr);
                        if (c != 0) { CallFunction(iorock, [c], 13, 0, addr + 1); return; }
                    }
                    break;
                case 0xE2:
                    if (kind == 0) addr += 4;
                    if (!filter)
                    {
                        for (uint c; (c = ReadWord(addr)) != 0; addr += 4) PutOut(c);
                        break;
                    }
                    if (!stubbed) { PushStub(11, 0, pc, fp); stubbed = true; }
                    {
                        var c = ReadWord(addr);
                        if (c != 0) { CallFunction(iorock, [c], 14, 0, addr + 4); return; }
                    }
                    break;
                case 0xE1:
                    if (DecodeCompressed(ref addr, ref bit, kind, ref stubbed)) return;
                    break;
                default:
                    throw new GlulxException($"Not a string at {addr:X8} (type {type:X2}).");
            }
            // the string is finished
            if (!stubbed) return;
            var (dt, da, spc, sfp) = PopStub();
            fp = sfp; LoadFrame(); pc = spc;
            if (dt == 11) return;
            if (dt != 10) throw new GlulxException($"Unexpected call stub type {dt} after a string.");
            addr = spc; bit = (int)da; kind = 10; stubbed = true;
        }
    }

    /// <summary>Decodes a compressed (E1) string. True = a function was called (or a nested string started and finished the work),
    /// so the caller must return; false = the string ended.</summary>
    bool DecodeCompressed(ref uint addr, ref int bit, int kind, ref bool stubbed)
    {
        var filter = iosys == 1;
        var tbl = decodeTbl;
        if (tbl == 0) throw new GlulxException("Compressed string without a string-decoding table.");
        if (kind == 0)
        {
            addr++; bit = 0;
            if (!stubbed) { PushStub(11, 0, pc, fp); stubbed = true; }
        }
        var root = ReadWord(tbl + 8);
        var node = root;
        for (; ; )
        {
            var nt = ReadByte(node);
            switch (nt)
            {
                case 0x00:
                {
                    var b = ReadByte(addr) >> bit & 1;
                    if (++bit == 8) { bit = 0; addr++; }
                    node = ReadWord(node + (b == 0 ? 1u : 5u));
                    continue;
                }
                case 0x01:
                    return false;
                case 0x02:
                {
                    uint c = ReadByte(node + 1);
                    if (filter) { CallFunction(iorock, [c], 10, (uint)bit, addr); return true; }
                    PutOut(c);
                    break;
                }
                case 0x04:
                {
                    var c = ReadWord(node + 1);
                    if (filter) { CallFunction(iorock, [c], 10, (uint)bit, addr); return true; }
                    PutOut(c);
                    break;
                }
                case 0x03:
                    if (!filter)
                    {
                        for (var a = node + 1; ReadByte(a) is var c && c != 0; a++) PutOut(c);
                        break;
                    }
                    PushStub(10, (uint)bit, addr, fp);
                    StreamString(node + 1, 13, 0, true);
                    return true;
                case 0x05:
                    if (!filter)
                    {
                        for (var a = node + 1; ReadWord(a) is var c && c != 0; a += 4) PutOut(c);
                        break;
                    }
                    PushStub(10, (uint)bit, addr, fp);
                    StreamString(node + 1, 14, 0, true);
                    return true;
                case 0x08: case 0x09: case 0x0A: case 0x0B:
                {
                    var target = ReadWord(node + 1);
                    if (nt is 0x09 or 0x0B) target = ReadWord(target);
                    var args = Array.Empty<uint>();
                    if (nt is 0x0A or 0x0B)
                    {
                        var cnt = ReadWord(node + 5);
                        if (cnt > 1024) throw new GlulxException("Too many arguments in a string node.");
                        args = new uint[cnt];
                        for (var i = 0u; i < cnt; i++) args[i] = ReadWord(node + 9 + 4 * i);
                    }
                    var tt = ReadByte(target);
                    PushStub(10, (uint)bit, addr, fp);
                    if (tt is 0xE0 or 0xE1 or 0xE2) StreamString(target, 0, 0, true);
                    else if (tt is 0xC0 or 0xC1) EnterFunction(target, args);
                    else throw new GlulxException($"String node refers to type {tt:X2} at {target:X8}.");
                    return true;
                }
                default:
                    throw new GlulxException($"Bad string-decoding node type {nt:X2} at {node:X8}.");
            }
            node = root;
        }
    }
}
