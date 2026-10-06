using Skald.Classic;
using Skald.IO;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Integration tests that boot a minimal hand-crafted v3 story and run it through ClassicMachine.
/// These verify that the full pipeline (Boot → Step → Output) works end-to-end.
/// </summary>
public sealed class ClassicMachineIntegrationTests
{
    // ── Minimal story builder ─────────────────────────────────────────────

    // Story layout:
    //   0x0000: header (64 bytes)
    //   0x0040: story code (routine at packed addr 0x0020 = byte 0x0040 for v3 ×2)
    //   0x0100: globals (256 bytes)
    //   0x0200: static memory base
    //   0x0300: dictionary (minimal)
    //   0x0350: object table (minimal)

    private const int CodeAddr    = 0x0040;
    private const int GlobalsAddr = 0x0100;
    private const int StaticBase  = 0x0200;
    private const int DictAddr    = 0x0300;
    private const int ObjAddr     = 0x0350;

    private static byte[] BuildStory(params byte[] code)
    {
        var story = new byte[0x0400];

        // Header
        story[0x00] = 3;                          // version 3
        story[0x01] = 0x20;                        // Flags1: screen splitting
        story[0x04] = 0x00; story[0x05] = 0x00;   // HighMemBase
        // InitialPC = packed addr → byte addr: CodeAddr/2 = 0x0020
        story[0x06] = (byte)(CodeAddr / 2 >> 8);
        story[0x07] = (byte)(CodeAddr / 2 & 0xFF);
        story[0x08] = (byte)(DictAddr >> 8);       // DictionaryAddr
        story[0x09] = (byte)(DictAddr & 0xFF);
        story[0x0A] = (byte)(ObjAddr >> 8);        // ObjectTableAddr
        story[0x0B] = (byte)(ObjAddr & 0xFF);
        story[0x0C] = (byte)(GlobalsAddr >> 8);    // GlobalsAddr
        story[0x0D] = (byte)(GlobalsAddr & 0xFF);
        story[0x0E] = (byte)(StaticBase >> 8);     // StaticMemBase
        story[0x0F] = (byte)(StaticBase & 0xFF);

        // Minimal dictionary: 0 separators, entryLen=4, 0 entries
        story[DictAddr + 0] = 0;   // 0 separators
        story[DictAddr + 1] = 4;   // entry length
        story[DictAddr + 2] = 0;   // 0 entries (high)
        story[DictAddr + 3] = 0;   // 0 entries (low)

        // Minimal object table: 31 property defaults (all 0)
        // (already zeroed)

        // Routine at CodeAddr: v3 routine has local-default words before first instruction
        // InitialPC in v3 is a word (packed) address, which IS the byte address directly
        // (InitialPC = word addr * 2... but actually for v3 InitialPC is a byte address)
        // ZHeader parses v3 InitialPC as: ReadWord(0x06) (already a word, used directly as byte addr)
        // So we set byte addr directly:
        story[0x06] = (byte)(CodeAddr >> 8);
        story[0x07] = (byte)(CodeAddr & 0xFF);

        // Write routine code at CodeAddr
        Array.Copy(code, 0, story, CodeAddr, Math.Min(code.Length, StaticBase - CodeAddr));

        // Compute checksum (sum of bytes 64..end, mod 65536)
        ushort sum = 0;
        for (var i = 64; i < story.Length; i++) sum += story[i];
        story[0x1C] = (byte)(sum >> 8);
        story[0x1D] = (byte)(sum & 0xFF);

        return story;
    }

    // ── Tests ─────────────────────────────────────────────────────────────

    [Fact]
    public void Boot_ValidV3Story_Succeeds()
    {
        var story   = BuildStory(0xBA);  // @quit immediately
        var machine = new ClassicMachine(3);
        machine.SetIO(new MockIO());
        var r = machine.Boot(story);
        Assert.True(r.IsOk);
    }

    [Fact]
    public void Step_Quit_ReturnsFalse()
    {
        var story   = BuildStory(0xBA);  // @quit
        var machine = new ClassicMachine(3);
        machine.SetIO(new MockIO());
        machine.Boot(story);
        var r = machine.Step();
        Assert.True(r.IsOk);
        Assert.False(r.Value);
    }

    [Fact]
    public void Step_NewLine_OutputsNewline()
    {
        var story   = BuildStory(0xBB, 0xBA);  // @new_line, @quit
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);
        machine.Step();  // new_line
        machine.Step();  // quit
        Assert.Contains("\n", io.Output);
    }

    [Fact]
    public void Step_Add_StoresInGlobal()
    {
        // @add 10 32 -> global 0 (0x10), @quit
        var story   = BuildStory(0x14, 10, 32, 0x10, 0xBA);
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);
        machine.Step();  // add
        machine.Step();  // quit

        // Read global 0 directly
        var mem = typeof(ClassicMachine)
            .GetField("Memory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(machine) as Skald.Memory.MemoryManager;
        Assert.Equal(42, mem!.ReadWord(GlobalsAddr).OrDefault(0));
    }

    [Fact]
    public void Step_PrintNum_OutputsCorrectly()
    {
        // @print_num (small const) 99, @quit
        var story   = BuildStory(0xE6, 0x7F, 99, 0xBA);
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);
        machine.Step();  // print_num
        machine.Step();  // quit
        Assert.Contains("99", io.Output);
    }

    [Fact]
    public void Restart_ResetsMachineState()
    {
        // @add 5 5 -> global 0, @quit
        var story   = BuildStory(0x14, 5, 5, 0x10, 0xBA);
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);
        machine.Step();  // add → global 0 = 10

        machine.Restart();
        machine.Step();  // add again → global 0 = 10 (from original)

        var mem = typeof(ClassicMachine)
            .GetField("Memory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(machine) as Skald.Memory.MemoryManager;
        Assert.Equal(10, mem!.ReadWord(GlobalsAddr).OrDefault(0));
    }

    [Fact]
    public void Verify_ValidChecksum_ReturnsTrue()
    {
        var story   = BuildStory(0xBA);
        var machine = new ClassicMachine(3);
        machine.SetIO(new MockIO());
        machine.Boot(story);
        var r = machine.Verify();
        Assert.True(r.IsOk);
        Assert.True(r.Value);
    }

    [Fact]
    public void Step_StoreUndo_ThenRestoreUndo()
    {
        // @add 5 5 -> global 0, then save_undo, add 10 10, restore_undo → global 0 back to 10
        // EXT save_undo: 0xBE 0x09, type=0xFF (no operands), store=global 0
        // But save_undo stores machine state — we test via ClassicMachine's undo stack
        var story = BuildStory(
            0x14, 5, 5, 0x10,          // add 5+5 → global 0 = 10
            0xBE, 0x09, 0xFF, 0x11,    // save_undo, store result in global 1
            0x14, 10, 10, 0x10,        // add 10+10 → global 0 = 20
            0xBE, 0x0A, 0xFF, 0x11,    // restore_undo, store result in global 1
            0xBA);                      // quit

        var io = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);
        machine.Boot(story);

        machine.Step();  // add 5+5
        machine.Step();  // save_undo
        machine.Step();  // add 10+10

        var mem = typeof(ClassicMachine)
            .GetField("Memory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(machine) as Skald.Memory.MemoryManager;

        Assert.Equal(20, mem!.ReadWord(GlobalsAddr).OrDefault(0));  // before restore

        machine.Step();  // restore_undo → global 0 should be back to 10

        Assert.Equal(10, mem.ReadWord(GlobalsAddr).OrDefault(0));
        // Bug #111: save_undo's result variable (global 1) must now hold 2; PC resumes after save_undo
        Assert.Equal(2, mem.ReadWord(GlobalsAddr + 2).OrDefault(0));
        machine.Step();  // add 10+10 again (not a garbage opcode)
        Assert.Equal(20, mem.ReadWord(GlobalsAddr).OrDefault(0));
    }
}
