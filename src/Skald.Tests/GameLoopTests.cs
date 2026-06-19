using Skald.Classic;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Simulates a minimal "room description + command" cycle,
/// verifying that @read tokenises input and the game loop runs correctly.
/// </summary>
public sealed class GameLoopTests
{
    private const int CodeAddr    = 0x0040;
    private const int StaticBase  = 0x0200;
    private const int GlobalsAddr = 0x0100;
    private const int DictAddr    = 0x0300;
    private const int ObjAddr     = 0x0350;

    // Pack z-chars (3 per 16-bit word, end-bit on last)
    private static ushort Z(int a, int b, int c, bool end = false)
    {
        var w = (ushort)((a << 10) | (b << 5) | c);
        if (end) w |= 0x8000;
        return w;
    }
    private static byte Hi(ushort w) => (byte)(w >> 8);
    private static byte Lo(ushort w) => (byte)(w & 0xFF);

    private static byte[] BuildStory(byte[] code,
        Action<byte[]>? setup = null)
    {
        var story = new byte[0x0500];
        story[0x00] = 3;
        story[0x06] = (byte)(CodeAddr >> 8); story[0x07] = (byte)(CodeAddr & 0xFF);
        story[0x08] = (byte)(DictAddr >> 8); story[0x09] = (byte)(DictAddr & 0xFF);
        story[0x0A] = (byte)(ObjAddr >> 8);  story[0x0B] = (byte)(ObjAddr & 0xFF);
        story[0x0C] = (byte)(GlobalsAddr >> 8); story[0x0D] = (byte)(GlobalsAddr & 0xFF);
        story[0x0E] = (byte)(StaticBase >> 8); story[0x0F] = (byte)(StaticBase & 0xFF);

        // Minimal dict: 1 separator '.', entryLen=4, 2 entries ("north","south")
        story[DictAddr + 0] = 1;    // 1 separator
        story[DictAddr + 1] = 46;   // '.'
        story[DictAddr + 2] = 4;    // entry length
        story[DictAddr + 3] = 0;    // entry count high
        story[DictAddr + 4] = 0;    // entry count low (0 entries — no lookup needed for this test)

        setup?.Invoke(story);
        Array.Copy(code, 0, story, CodeAddr, Math.Min(code.Length, StaticBase - CodeAddr));
        ushort sum = 0;
        for (var i = 64; i < story.Length; i++) sum += story[i];
        story[0x1C] = (byte)(sum >> 8); story[0x1D] = (byte)(sum & 0xFF);
        return story;
    }

    // ── Tests ─────────────────────────────────────────────────────────────

    [Fact]
    public void GameLoop_PrintThenQuit_OutputsText()
    {
        // @print "go\n" @quit
        // g=index6→z12, o=index14→z20, newline=A2[1]=z-chars 5,7
        // Word1: (12<<10)|(20<<5)|5 = no-end
        // Actually simpler: just use @new_line + print_num
        var io      = new MockIO();
        var machine = new ClassicMachine(3);
        machine.SetIO(io);

        // @print_num 42, @new_line, @quit
        var code = new byte[] { 0xE6, 0x7F, 42, 0xBB, 0xBA };
        machine.Boot(BuildStory(code));
        machine.Step();  // print_num → "42"
        machine.Step();  // new_line
        machine.Step();  // quit

        Assert.Contains("42", io.Output);
        Assert.Contains("\n", io.Output);
    }

    [Fact]
    public void GameLoop_ReadWithMockInput_TokenisesInput()
    {
        // Layout:
        //   textBuf  at 0x0150: [maxChars=80, count, ...]
        //   parseBuf at 0x0160: [maxTokens=8, count, ...]
        //
        // @storew 0x0150 0 80   (set maxChars)
        // @storew 0x0160 0 8    (set maxTokens)
        // @read   textBuf parseBuf
        // @quit

        var io = new MockIO();
        io.EnqueueLine("north");

        var machine = new ClassicMachine(3);
        machine.SetIO(io);

        var code = new byte[]
        {
            // storew 0x0150 0 80:  VAR 0xE1, type=0x03 (3 large), addr, idx, val
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0x50,
            // storew 0x0160 0 8
            0xE1, 0x03, 0x01, 0x60, 0x00, 0x00, 0x00, 0x08,
            // read: VAR 0xE4, type=0x0F (2 large consts), textBuf, parseBuf
            0xE4, 0x0F, 0x01, 0x50, 0x01, 0x60,
            0xBA,  // quit
        };

        machine.Boot(BuildStory(code));
        machine.Step();  // storew textBuf max
        machine.Step();  // storew parseBuf max
        machine.Step();  // read — consumes "north" from MockIO
        machine.Step();  // quit

        var mem = (Skald.Memory.MemoryManager)typeof(ClassicMachine)
            .GetField("Memory",
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!
            .GetValue(machine)!;

        // v3 @read: NO count byte — chars start directly at buf[1]
        // buf[1] = first char of input ('n' = ZSCII 110)
        var firstChar = mem.ReadByte(0x0151).OrDefault(0);
        Assert.True(firstChar > 0, "Expected input at buf[1] after v3 @read");
        Assert.Equal(110, firstChar);  // 'n' = ZSCII 110

        // buf[2] = second char ('o' = ZSCII 111)
        var secondChar = mem.ReadByte(0x0152).OrDefault(0);
        Assert.Equal(111, secondChar); // 'o' = ZSCII 111
    }

    [Fact]
    public void GameLoop_MultipleCommands_RunsWithoutError()
    {
        // Simulate 3 rounds: print, read, print, read, quit
        var io = new MockIO();
        io.EnqueueLine("north");
        io.EnqueueLine("south");

        var machine = new ClassicMachine(3);
        machine.SetIO(io);

        var code = new byte[]
        {
            0xE1, 0x03, 0x01, 0x50, 0x00, 0x00, 0x00, 0x50,  // storew textBuf max=80
            0xE6, 0x7F, 1,                                      // print_num 1
            0xE4, 0x0F, 0x01, 0x50, 0x00, 0x00,               // read (no parse buf)
            0xE6, 0x7F, 2,                                      // print_num 2
            0xE4, 0x0F, 0x01, 0x50, 0x00, 0x00,               // read
            0xBA,
        };

        machine.Boot(BuildStory(code));
        machine.Step();  // storew
        machine.Step();  // print_num 1
        machine.Step();  // read → "north"
        machine.Step();  // print_num 2
        machine.Step();  // read → "south"
        var r = machine.Step();  // quit

        Assert.True(r.IsOk);
        Assert.False(r.Value);
        Assert.Contains("1", io.Output);
        Assert.Contains("2", io.Output);
    }

    [Fact]
    public void GameLoop_RandomRange_NeverExceedsRange()
    {
        // @random 10 → store g0; run 100 times via loop
        // We run it once and verify range
        var (loop, _, mem) = MakeLoop(
            0xE7, 0x7F, 100, 0x10,   // random 100 → g0
            0xBA);
        loop.Step(); loop.Step();
        var result = mem.ReadWord(GlobalsAddr).OrDefault(0);
        Assert.InRange(result, (ushort)1, (ushort)100);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static (Skald.CPU.ExecutionLoop loop, MockIO io,
                    Skald.Memory.MemoryManager mem)
        MakeLoop(params byte[] code)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x0C] = 0x01; story[0x0D] = 0x00;
        story[0x0A] = 0x00; story[0x0B] = 0x50;
        story[0x08] = 0x03; story[0x09] = 0x00;
        story[DictAddr + 0] = 0; story[DictAddr + 1] = 4;
        Array.Copy(code, 0, story, CodeAddr, Math.Min(code.Length, story.Length - CodeAddr));
        var mem  = Skald.Memory.MemoryManager.Load(story).Value!;
        var stk  = new Skald.CPU.ZStack();
        var io   = new MockIO();
        var text = new Skald.Text.ZsciiEncoder(mem);
        var dict = new Skald.Text.DictionaryParser(mem, text);
        var obj  = new Skald.Objects.ObjectTree(mem);
        var disp = new Skald.CPU.OpcodeDispatcher(mem, stk);
        var loop = new Skald.CPU.ExecutionLoop(mem, stk, disp, obj, text, dict, io,
                       Skald.IO.NullSoundPlayer.Instance);
        loop.PC = CodeAddr;
        return (loop, io, mem);
    }
}
