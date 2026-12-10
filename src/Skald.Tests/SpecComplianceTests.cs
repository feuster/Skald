using Skald.Classic;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Tests for spec-compliance edge cases.
/// </summary>
public sealed class SpecComplianceTests
{
    private const int CodeAddr    = 0x0040;
    private const int GlobalsAddr = 0x0100;
    private const int StaticBase  = 0x0200;
    private const int DictAddr    = 0x0300;
    private const int ObjAddr     = 0x0350;

    private static byte[] BuildStory(params byte[] code)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x06] = (byte)(CodeAddr >> 8); story[0x07] = (byte)(CodeAddr & 0xFF);
        story[0x08] = (byte)(DictAddr >> 8); story[0x09] = (byte)(DictAddr & 0xFF);
        story[0x0A] = (byte)(ObjAddr >> 8);  story[0x0B] = (byte)(ObjAddr & 0xFF);
        story[0x0C] = (byte)(GlobalsAddr >> 8); story[0x0D] = (byte)(GlobalsAddr & 0xFF);
        story[0x0E] = (byte)(StaticBase >> 8); story[0x0F] = (byte)(StaticBase & 0xFF);
        story[DictAddr + 0] = 0; story[DictAddr + 1] = 4;
        Array.Copy(code, 0, story, CodeAddr, Math.Min(code.Length, StaticBase - CodeAddr));
        ushort sum = 0;
        for (var i = 64; i < story.Length; i++) sum += story[i];
        story[0x1C] = (byte)(sum >> 8); story[0x1D] = (byte)(sum & 0xFF);
        return story;
    }

    private static (ClassicMachine m, Skald.Memory.MemoryManager mem) Boot(params byte[] code)
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(BuildStory(code));
        var mem = (Skald.Memory.MemoryManager)typeof(ClassicMachine)
            .GetField("Memory",
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!
            .GetValue(machine)!;
        return (machine, mem);
    }

    // ── @copy_table ───────────────────────────────────────────────────────

    [Fact]
    public void CopyTable_Dest0_ZerosSource()
    {
        // Place 0xAB 0xCD at 0x0150; copy_table 0x0150 0 2 → zeroes source
        var (m, mem) = Boot(
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0xAB,  // storew 0x0150 0 0xAB
            0xE1, 0x03, 0x01, 0x52, 0x00, 0x00, 0x00, 0xCD,  // storew 0x0152 0 0xCD
            // copy_table: VAR 0xFD (0x1D), type=0x03 (3 large consts), src=0x0150, dest=0, size=4
            0xFD, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0x04,
            0xBA);
        for (var i = 0; i < 4; i++) m.Step();
        Assert.Equal(0, mem.ReadWord(0x0150).OrDefault(0xFF));
        Assert.Equal(0, mem.ReadWord(0x0152).OrDefault(0xFF));
    }

    [Fact]
    public void CopyTable_ForwardCopy()
    {
        // Write 0x1234 at 0x0150; copy to 0x0160 (no overlap)
        var (m, mem) = Boot(
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x12, 0x34,  // storew 0x0150 0 0x1234
            0xFD, 0x03, 0x01, 0x50, 0x01, 0x60, 0x00, 0x02,  // copy_table 0x0150 0x0160 2
            0xBA);
        for (var i = 0; i < 3; i++) m.Step();
        Assert.Equal(0x1234, mem.ReadWord(0x0160).OrDefault(0));
    }

    [Fact]
    public void CopyTable_NegativeSize_AlwaysForward()
    {
        // Negative size = always forward regardless of overlap direction
        var (m, mem) = Boot(
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0xBE, 0xEF,
            // copy_table 0x0150 0x0151 -2 (0xFFFE = signed -2)
            0xFD, 0x03, 0x01, 0x50, 0x01, 0x51, 0xFF, 0xFE,
            0xBA);
        for (var i = 0; i < 3; i++) m.Step();
        // Forward copy: byte[0x0151] = byte[0x0150] = 0xBE
        Assert.Equal(0xBE, mem.ReadByte(0x0151).OrDefault(0));
    }

    // ── @scan_table ───────────────────────────────────────────────────────

    [Fact]
    public void ScanTable_WordFound_ReturnsBranchTrue()
    {
        // Build a table at 0x0150: [0x0001, 0x0002, 0x0042, 0x0004]
        // scan_table 0x0042 0x0150 4 → found at entry 2 (byte offset 4)
        var (m, mem) = Boot(
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0x01,  // [0]=1
            0xE1, 0x03, 0x01, 0x52, 0x00, 0x00, 0x00, 0x02,  // [1]=2
            0xE1, 0x03, 0x01, 0x54, 0x00, 0x00, 0x00, 0x42,  // [2]=0x42
            0xE1, 0x03, 0x01, 0x56, 0x00, 0x00, 0x00, 0x04,  // [3]=4
            // scan_table: VAR 0xF7, type=0x03 (3 large consts) x=0x0042, table=0x0150, len=4
            // store=g0, branch on found
            0xF7, 0x03, 0x00, 0x42, 0x01, 0x50, 0x00, 0x04,
            0x10,         // store → global 0
            0xC0,         // branch if true, offset=0 (rfalse — we just want to see the store)
            0xBA);
        for (var i = 0; i < 5 + 1; i++) m.Step();  // 4 storews + scan_table
        // scan_table found entry and stored its address in global 0
        var found = mem.ReadWord(GlobalsAddr).OrDefault(0);
        Assert.Equal(0x0154, found);   // entry 2 = base + 2*2 = 0x0154
    }

    [Fact]
    public void ScanTable_NotFound_StoresZero()
    {
        var (m, mem) = Boot(
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0x01,
            0xE1, 0x03, 0x01, 0x52, 0x00, 0x00, 0x00, 0x02,
            // search for 0x99 — not in table
            0xF7, 0x03, 0x00, 0x99, 0x01, 0x50, 0x00, 0x02,
            0x10,         // store
            0xC0,         // branch
            0xBA);
        for (var i = 0; i < 4; i++) m.Step();
        Assert.Equal(0, mem.ReadWord(GlobalsAddr).OrDefault(0xFF));
    }

    // ── @verify ───────────────────────────────────────────────────────────

    [Fact]
    public void Verify_CorrectChecksum_ReturnsTrue()
    {
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(BuildStory(0xBA));
        var r = machine.Verify();
        Assert.True(r.IsOk && r.Value);
    }

    [Fact]
    public void Verify_CorruptedStory_ReturnsFalse()
    {
        var story  = BuildStory(0xBA);
        story[0x50] ^= 0xFF;   // corrupt a byte (invalidates checksum)
        // Fix: checksum was calculated from original; don't recalculate — leave corrupt
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);
        var r = machine.Verify();
        Assert.True(r.IsOk);
        Assert.False(r.Value);   // checksum mismatch
    }

    // ── Object-0 null-safety ──────────────────────────────────────────────

    [Fact]
    public void GetParent_Object0_Returns0()
    {
        var story = new byte[0x0400];
        story[0x00] = 3; story[0x0E] = 2;
        story[0x0A] = 0x01; story[0x0B] = 0x00;
        var mem  = Skald.Memory.MemoryManager.Load(story).Value!;
        var tree = new Skald.Objects.ObjectTree(mem);
        Assert.Equal(0, tree.GetParent(0));
        Assert.Equal(0, tree.GetChild(0));
        Assert.Equal(0, tree.GetSibling(0));
        Assert.False(tree.TestAttribute(0, 0));
    }

    // ── ClassicMachine guards and transcript bit (coverage gaps) ──

    [Fact]
    public void ClassicMachine_InvalidVersion_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClassicMachine(6));

    [Fact]
    public void ClassicMachine_CallsBeforeBoot_Fail()
    {
        var m = new ClassicMachine(3);
        Assert.False(m.Step().IsOk);
        Assert.False(m.CaptureSnapshot().IsOk);
        Assert.False(m.Restart().IsOk);
    }

    [Fact]
    public void ClassicMachine_BootWrongVersion_Fails()
    {
        var m = new ClassicMachine(5);
        m.SetIO(new MockIO());
        Assert.False(m.Boot(BuildStory(0xBA)).IsOk);   // story is v3
    }

    [Fact]
    public void RestoreAndRestart_KeepTranscriptBit()
    {
        // Standard 7.1.2: Flags2 bit 0 (transcript) survives restore and restart
        var (m, mem) = Boot(0xBA);
        var snap = m.CaptureSnapshot().Value!;
        mem.WriteWordUnchecked(0x10, 1);
        Assert.True(m.RestoreSnapshot(snap).IsOk);
        Assert.Equal(1, mem.ReadWord(0x10).Value & 1);
        Assert.True(m.Restart().IsOk);
        Assert.Equal(1, mem.ReadWord(0x10).Value & 1);
    }
}
