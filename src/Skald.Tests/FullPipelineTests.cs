using Skald.Classic;
using Skald.IO;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// End-to-end integration tests using the full ClassicMachine pipeline.
/// These tests verify that ZsciiEncoder, ObjectTree, DictionaryParser
/// and ExecutionLoop all work together correctly.
/// </summary>
public sealed class FullPipelineTests
{
    // ── Story builder ─────────────────────────────────────────────────────

    private const int CodeAddr    = 0x0040;
    private const int GlobalsAddr = 0x0100;
    private const int StaticBase  = 0x0200;
    private const int DictAddr    = 0x0300;
    private const int ObjAddr     = 0x0350;

    private static byte[] BuildStory(params byte[] code)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x01] = 0x20;
        story[0x06] = (byte)(CodeAddr >> 8);
        story[0x07] = (byte)(CodeAddr & 0xFF);
        story[0x08] = (byte)(DictAddr >> 8);  story[0x09] = (byte)(DictAddr & 0xFF);
        story[0x0A] = (byte)(ObjAddr >> 8);   story[0x0B] = (byte)(ObjAddr & 0xFF);
        story[0x0C] = (byte)(GlobalsAddr >> 8); story[0x0D] = (byte)(GlobalsAddr & 0xFF);
        story[0x0E] = (byte)(StaticBase >> 8); story[0x0F] = (byte)(StaticBase & 0xFF);
        // Minimal dict
        story[DictAddr + 0] = 0; story[DictAddr + 1] = 4;
        story[DictAddr + 2] = 0; story[DictAddr + 3] = 0;
        Array.Copy(code, 0, story, CodeAddr, Math.Min(code.Length, StaticBase - CodeAddr));
        // Checksum
        ushort sum = 0;
        for (var i = 64; i < story.Length; i++) sum += story[i];
        story[0x1C] = (byte)(sum >> 8);
        story[0x1D] = (byte)(sum & 0xFF);
        return story;
    }

    private static (ClassicMachine machine, MockIO io) Boot(params byte[] code)
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        var r = machine.Boot(BuildStory(code));
        Assert.True(r.IsOk);
        return (machine, io);
    }

    // ── Arithmetic pipeline ───────────────────────────────────────────────

    [Fact]
    public void Pipeline_Add_Sub_Mul_Chain()
    {
        // global0 = 3 + 4 = 7; global1 = global0 * 6 = 42; global2 = global1 - 0 = 42
        // add 3 4 -> g0(0x10); mul g0_var 6 -> g1(0x11); sub g1_var 0 -> g2(0x12); quit
        // LONG add: 0x14, 3, 4, 0x10
        // LONG mul with first op as variable: bit6=1(var), bit5=0(sc) → 0x16|0x40 = 0x56
        // LONG sub with first op as variable: 0x15|0x40 = 0x55
        var (machine, _) = Boot(
            0x14, 3, 4, 0x10,       // add 3+4 → g0
            0x56, 0x10, 6, 0x11,    // mul g0 6 → g1
            0x55, 0x11, 0, 0x12,    // sub g1 0 → g2
            0xBA);
        machine.Step(); machine.Step(); machine.Step(); machine.Step();

        var mem = (Skald.Memory.MemoryManager)typeof(ClassicMachine)
            .GetField("Memory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(machine)!;

        Assert.Equal(7,  mem.ReadWord(GlobalsAddr + 0).OrDefault(0));
        Assert.Equal(42, mem.ReadWord(GlobalsAddr + 2).OrDefault(0));
        Assert.Equal(42, mem.ReadWord(GlobalsAddr + 4).OrDefault(0));
    }

    // ── Push/Pop ──────────────────────────────────────────────────────────

    [Fact]
    public void Pipeline_PushPop_MultipleLevels()
    {
        // Push 10, push 20, pop→g0, pop→g1; verify g0=20, g1=10 (LIFO)
        var (machine, _) = Boot(
            0xE8, 0x7F, 10,    // push 10
            0xE8, 0x7F, 20,    // push 20
            0xE9, 0x7F, 0x10,  // pull → g0 = 20
            0xE9, 0x7F, 0x11,  // pull → g1 = 10
            0xBA);
        for (var i = 0; i < 5; i++) machine.Step();

        var mem = (Skald.Memory.MemoryManager)typeof(ClassicMachine)
            .GetField("Memory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(machine)!;

        Assert.Equal(20, mem.ReadWord(GlobalsAddr + 0).OrDefault(0));
        Assert.Equal(10, mem.ReadWord(GlobalsAddr + 2).OrDefault(0));
    }

    // ── Branching ─────────────────────────────────────────────────────────

    [Fact]
    public void Pipeline_Je_BranchTaken_SkipsInstruction()
    {
        // je 5 5 [branch true short offset=4] → skip nop → quit
        // VAR je (2OP opcode 1 in VAR form): we use LONG je instead
        // LONG je: bit7=0, bit6=0, bit5=0, opcode=0x01 → 0x01, op1=5, op2=5
        // branch: 0xC4 = bit7=1(branchIfTrue), bit6=1(short), offset=4
        //   PC after decode = 0x0043 (0x0040 + 3 bytes opcode+2ops)
        //   offset=4 → PC += 4-2 = +2 → 0x0045
        // at 0x0043: nop (0xB4) — should be skipped
        // at 0x0044: nop (0xB4) — skipped too
        // at 0x0045: quit (0xBA)
        var (machine, _) = Boot(
            0x01, 5, 5, 0xC3,  // je 5 5 → branch offset=3 → PC+=1
            0xB4,               // nop at 0x0044 (skipped)
            0xBA);              // quit at 0x0045

        var r1 = machine.Step();   // je → branch
        Assert.True(r1.Value);
        var r2 = machine.Step();   // should land on quit
        Assert.False(r2.Value);
    }

    [Fact]
    public void Pipeline_Jz_BranchNotTaken_Falls_Through()
    {
        // jz 1 → false (1 != 0) → no branch → fall through to quit
        // SHORT 1OP jz small const: 0b10_01_0000 = 0x90
        // operand: 1 (non-zero)
        // branch byte: 0xC0 = branchIfTrue, short, offset=0 (rfalse) — won't trigger
        var (machine, _) = Boot(
            0x90, 0x01, 0xC0,  // jz 1 → false → no branch
            0xBA);              // quit

        machine.Step();   // jz — no branch
        var r = machine.Step();
        Assert.False(r.Value);  // quit
    }

    // ── ErrorLevel integration ────────────────────────────────────────────

    [Fact]
    public void Pipeline_ErrorLevel_Once_LogsOnlyFirstError()
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.Once);

        // Two unknown opcodes (2OP 0x1D -- 2OP opcodes are only defined up to
        // 28/0x1C "throw", which Bug #56 implemented for real; 0x1D remains
        // genuinely unmapped for this test's purpose)
        machine.Boot(BuildStory(
            0x1D, 0, 0,    // unknown 1
            0x1D, 0, 0,    // unknown 2
            0xBA));

        machine.Step();  // unknown → error logged once
        machine.Step();  // unknown → suppressed (Once policy)
        var r = machine.Step();

        Assert.False(r.Value);   // quit
        // Output contains exactly one error message
        var errorCount = CountSubstring(io.Output, "[Runtime error:");
        Assert.Equal(1, errorCount);
    }

    [Fact]
    public void Pipeline_ErrorLevel_All_LogsBothErrors()
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.All);

        machine.Boot(BuildStory(
            0x1D, 0, 0,
            0x1D, 0, 0,
            0xBA));

        machine.Step(); machine.Step(); machine.Step();
        var errorCount = CountSubstring(io.Output, "[Runtime error:");
        Assert.Equal(2, errorCount);
    }

    [Fact]
    public void Pipeline_ErrorLevel_Fatal_ReturnsFailResult()
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.Fatal);

        machine.Boot(BuildStory(0x1D, 0, 0, 0xBA));

        var r = machine.Step();
        Assert.False(r.IsOk);   // Fatal → Fail result
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static int CountSubstring(string text, string sub)
    {
        var count = 0;
        var idx   = 0;
        while ((idx = text.IndexOf(sub, idx, StringComparison.Ordinal)) >= 0)
        { count++; idx += sub.Length; }
        return count;
    }
}
