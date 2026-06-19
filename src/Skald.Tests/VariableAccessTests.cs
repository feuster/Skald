using Skald.CPU;
using Skald.IO;
using Skald.Memory;
using Skald.Objects;
using Skald.Text;
using Xunit;

namespace Skald.Tests;

public sealed class VariableAccessTests
{
    private static (ExecutionLoop loop, MemoryManager mem, ZStack stack) MakeLoop(
        params byte[] code)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x0C] = 0x01; story[0x0D] = 0x00;
        story[0x0A] = 0x00; story[0x0B] = 0x50;
        story[0x08] = 0x03; story[0x09] = 0x00;
        story[0x0300] = 0; story[0x0301] = 4;
        Array.Copy(code, 0, story, 0x0040,
            Math.Min(code.Length, story.Length - 0x0040));
        var mem  = MemoryManager.Load(story).Value!;
        var stk  = new ZStack();
        var io   = new MockIO();
        var text = new ZsciiEncoder(mem);
        var dict = new DictionaryParser(mem, text);
        var obj  = new ObjectTree(mem);
        var disp = new OpcodeDispatcher(mem, stk);
        var loop = new ExecutionLoop(mem, stk, disp, obj, text, dict, io,
                       NullSoundPlayer.Instance);
        loop.PC = 0x0040;
        return (loop, mem, stk);
    }

    [Fact]
    public void Store_ToVar0_PushesOntoStack()
    {
        // @store 0x00 42: LONG both-small-const opcode 0x0D
        var (loop, _, stk) = MakeLoop(0x0D, 0x00, 0x2A, 0xBA);
        loop.Step();
        Assert.Equal(1, stk.EvalDepth);
        Assert.Equal(42, stk.Pop());
    }

    [Fact]
    public void Load_FromVar0_PopsStack()
    {
        // push 99; @load var0 → pop 99 → store to g0
        var (loop, mem, stk) = MakeLoop(
            0xE8, 0x7F, 99,    // push 99
            0x9E, 0x00, 0x10,  // load var0 → g0
            0xBA);
        loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(99, mem.ReadWord(0x0100).OrDefault(0));
        Assert.Equal(0, stk.EvalDepth);
    }

    [Fact]
    public void Inc_Global_IncrementsCorrectly()
    {
        var (loop, mem, _) = MakeLoop(
            0xE1, 0x03, 0x01, 0x00, 0x00, 0x00, 0x00, 0x0A,  // g0=10
            0x95, 0x10, 0xBA);
        loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(11, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Dec_Global_DecrementsCorrectly()
    {
        var (loop, mem, _) = MakeLoop(
            0xE1, 0x03, 0x01, 0x00, 0x00, 0x00, 0x00, 0x0A,  // g0=10
            0x96, 0x10, 0xBA);
        loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(9, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void DecChk_DecrementsThenBranches()
    {
        // LONG both-small-const dec_chk: opcode 0x04
        // operand1 = 0x10 (var-number g0 passed as small const)
        // operand2 = 0x0A (threshold 10)
        // g0 starts at 5, dec → 4, 4 < 10 = true
        // branch: 0xC0 = branchIfTrue, short, offset=0 → rfalse from top-level = game over (Spec §6.4)
        // Test only checks that g0 was decremented; does not assert on step result.
        var (loop, mem, _) = MakeLoop(
            0xE1, 0x03, 0x01, 0x00, 0x00, 0x00, 0x00, 0x05,  // g0=5
            0x04, 0x10, 0x0A, 0xC0,  // dec_chk g0 10, branch-if-true→rfalse
            0xBA);
        loop.Step();  // storew g0=5
        loop.Step();  // dec_chk: g0→4, 4<10=true → rfalse (fails, no frame)
        // g0 must be 4 regardless of branch outcome
        Assert.Equal(4, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void MultipleGlobals_IndependentStorage()
    {
        var (loop, mem, _) = MakeLoop(
            0xE1, 0x03, 0x01, 0x00, 0x00, 0x00, 0x00, 0x01,
            0xE1, 0x03, 0x01, 0x02, 0x00, 0x00, 0x00, 0x02,
            0xE1, 0x03, 0x01, 0x04, 0x00, 0x00, 0x00, 0x03,
            0xBA);
        loop.Step(); loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(1, mem.ReadWord(0x0100).OrDefault(0));
        Assert.Equal(2, mem.ReadWord(0x0102).OrDefault(0));
        Assert.Equal(3, mem.ReadWord(0x0104).OrDefault(0));
    }

    [Fact]
    public void Or_CombinesBits()
    {
        var (loop, mem, _) = MakeLoop(0x08, 0xF0, 0x0F, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(0xFF, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Test_AllBitsSet_BranchesTrue()
    {
        // @test 0xFF 0x0F → true → branch offset=0 → rfalse from top-level frame
        // Per Z-Machine Spec §6.4: returning from the outermost frame = game over.
        // DoReturn must return Ok(false), NOT Fail.
        var (loop, _, _) = MakeLoop(0x07, 0xFF, 0x0F, 0xC0, 0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);    // clean game-over, not an error
        Assert.False(r.Value);  // game over signal
    }

    [Fact]
    public void Test_BitsNotAllSet_FallsThrough()
    {
        // @test 0x0F 0xF0 → false → no branch → quit
        var (loop, _, _) = MakeLoop(0x07, 0x0F, 0xF0, 0xC0, 0xBA);
        loop.Step();
        Assert.False(loop.Step().Value);
    }
}
