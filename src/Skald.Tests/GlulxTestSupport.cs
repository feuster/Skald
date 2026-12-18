using System.Text;
using Skald.Glulx;

namespace Skald.Tests;

/// <summary>Operand for the test assembler (addressing mode + data bytes).</summary>
readonly record struct GOp(int Mode, byte[] Data)
{
    static byte[] B(uint v, int n) => [.. Enumerable.Range(0, n).Select(i => (byte)(v >> 8 * (n - 1 - i)))];
    public static GOp C(int v) => v == 0 ? new(0, []) : v is >= -128 and <= 127 ? new(1, B((uint)v, 1)) : v is >= -32768 and <= 32767 ? new(2, B((uint)v, 2)) : new(3, B((uint)v, 4));
    public static GOp Mem(uint a) => new(7, B(a, 4));
    public static GOp Ram(uint off) => new(0xE, B(off, 2));
    public static GOp Loc(uint off) => new(9, B(off, 1));
    public static GOp Sp => new(8, []);
    public static GOp Discard => new(0, []);
}

/// <summary>Builds small Glulx images: header at 0, functions in ROM, RAM from 0x400, results are written to RAM by the programs.</summary>
sealed class GlulxImg
{
    public const uint RamStart = 0x400, ExtStart = 0x800, EndMem = 0xC00, StartFunc = 0x40;
    public readonly byte[] Bytes = new byte[ExtStart];

    public GlulxImg()
    {
        "Glul"u8.CopyTo(Bytes);
        W(4, 0x00030103); W(8, RamStart); W(12, ExtStart); W(16, EndMem); W(20, 0x1000); W(24, StartFunc);
    }

    public void W(int at, uint v) { Bytes[at] = (byte)(v >> 24); Bytes[at + 1] = (byte)(v >> 16); Bytes[at + 2] = (byte)(v >> 8); Bytes[at + 3] = (byte)v; }
    public GlulxImg Put(uint at, byte[] b) { b.CopyTo(Bytes, at); return this; }
    public GlulxImg SetDecodeTable(uint at) { W(28, at); return this; }

    /// <summary>Function at <paramref name="at"/>: type byte, local pairs, terminator, code.</summary>
    public GlulxImg Func(uint at, byte type, (int size, int count)[] locals, params byte[][] code) =>
        Put(at, [type, .. locals.SelectMany(l => new[] { (byte)l.size, (byte)l.count }), 0, 0, .. code.SelectMany(c => c)]);

    public GlulxImg Start(params byte[][] code) => Func(StartFunc, 0xC1, [], code);

    public byte[] Finish()
    {
        W(32, 0);
        uint sum = 0;
        for (var i = 0; i < Bytes.Length; i += 4) sum += (uint)Bytes[i] << 24 | (uint)Bytes[i + 1] << 16 | (uint)Bytes[i + 2] << 8 | Bytes[i + 3];
        W(32, sum);
        return Bytes;
    }

    public static byte[] Op(uint op, params GOp[] operands)
    {
        var o = new List<byte>();
        if (op < 0x80) o.Add((byte)op);
        else if (op < 0x4000) { o.Add((byte)(0x80 | op >> 8)); o.Add((byte)op); }
        else { o.Add((byte)(0xC0 | op >> 24)); o.Add((byte)(op >> 16)); o.Add((byte)(op >> 8)); o.Add((byte)op); }
        for (var i = 0; i < operands.Length; i += 2)
        {
            var lo = operands[i].Mode;
            var hi = i + 1 < operands.Length ? operands[i + 1].Mode : 0;
            o.Add((byte)(lo | hi << 4));
        }
        foreach (var x in operands) o.AddRange(x.Data);
        return [.. o];
    }

    /// <summary>Branch offset operand that jumps over <paramref name="skip"/> bytes of code placed right after the branch instruction.</summary>
    public static GOp Skip(int skip) => GOp.C(skip + 2);

    public static byte[] E0(string s) => [0xE0, .. Encoding.Latin1.GetBytes(s), 0];
    public static byte[] E2(string s) => [0xE2, 0, 0, 0, .. s.EnumerateRunes().SelectMany(r => new[] { (byte)(r.Value >> 24), (byte)(r.Value >> 16), (byte)(r.Value >> 8), (byte)r.Value }), 0, 0, 0, 0];
}

sealed class GlulxTestHost : IGlkHost
{
    public readonly StringBuilder Out = new();
    public readonly List<(uint sel, uint[] args)> Calls = [];
    public readonly Dictionary<uint, byte[]> Streams = [];
    public Func<GlulxVm, uint, uint[], uint>? OnGlk;
    public uint Glk(GlulxVm vm, uint selector, uint[] args)
    {
        Calls.Add((selector, args));
        return OnGlk?.Invoke(vm, selector, args) ?? 0;
    }
    public void PutChar(uint ch) => Out.Append(char.ConvertFromUtf32((int)ch));
    public bool WriteSaveStream(uint stream, byte[] data) { Streams[stream] = data; return true; }
    public byte[]? ReadSaveStream(uint stream) => Streams.GetValueOrDefault(stream);
}
