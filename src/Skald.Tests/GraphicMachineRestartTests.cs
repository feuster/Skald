using Skald.Graphic;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Bug #55: ExecutionLoop.Step() deliberately RE-THROWS ZMachineRestartException
/// (see its own catch block: "catch (ZMachineRestartException) { throw; }") so
/// that each machine plugin can convert @restart into an actual Restart() call
/// itself. ClassicMachine.Step() already did this; GraphicMachine.Step() simply
/// forwarded to _loop.Step() with no try/catch at all, so @restart in ANY v6
/// game propagated all the way up uncaught -- reported by the user as a "Fatal:
/// @restart" crash immediately after choosing RESTART at ZorkZero's game-over
/// prompt (death -> RESTART -> crash instead of restarting).
/// </summary>
public class GraphicMachineRestartTests
{
    /// <summary>
    /// A minimal, ACTUALLY STEPPABLE v6 story: InitialPC (packed 16, routine
    /// offset 0) resolves to byte address 64 (16 * PackingFactor 4). Address 64
    /// holds the routine's locals-count byte (0), address 65 the first real
    /// instruction. A canary byte at address 100 lets tests detect whether
    /// Restart() actually reset dynamic memory back to the story's original
    /// content, not just silently swallowed the exception.
    /// </summary>
    private static byte[] MinimalSteppableV6Story(params byte[] firstInstruction)
    {
        var data = new byte[256];
        data[0x00] = 6;          // version
        data[0x06] = 0x00; data[0x07] = 0x10; // InitialPC packed = 16 -> byte addr 64
        data[0x0E] = 0x00; data[0x0F] = 0xC8; // StaticMemBase = 200 (beyond our code)
        data[64] = 0x00;         // locals count = 0
        Array.Copy(firstInstruction, 0, data, 65, firstInstruction.Length);
        data[100] = 0xAA;        // canary: original dynamic-memory content
        return data;
    }

    [Fact]
    public void Step_Restart_DoesNotFail_AndActuallyResetsMemory()
    {
        // 0xB7 = short form, Op0 class, opcode 7 = "restart" (no operands).
        var story = MinimalSteppableV6Story(0xB7);
        var io = new MockIO();
        var machine = new GraphicMachine();
        machine.SetIO(io);
        var boot = machine.Boot(story);
        Assert.True(boot.IsOk, boot.Error);

        // Corrupt dynamic memory to prove a real Restart() (which reloads
        // dynamic memory from the original story bytes) ran, not a no-op.
        var snapBefore = machine.CaptureSnapshot();
        Assert.True(snapBefore.IsOk);
        snapBefore.Value!.DynamicMemory[100] = 0xFF;
        var restore = machine.RestoreSnapshot(snapBefore.Value! with { });
        Assert.True(restore.IsOk);

        // Step onto the restart opcode. Before Bug #55's fix, this call would
        // propagate ZMachineRestartException uncaught (visible to a caller as
        // an unhandled exception, matching the reported "Fatal: @restart").
        var step = machine.Step();

        Assert.True(step.IsOk, step.Error);
        Assert.True(step.Value); // "keep running", not "game ended"

        var snapAfter = machine.CaptureSnapshot();
        Assert.True(snapAfter.IsOk);
        Assert.Equal(0xAA, snapAfter.Value!.DynamicMemory[100]); // reset, not still 0xFF
        // PC must be back at the SAME entry point (byte 65, right after the
        // locals-count byte) -- proves Restart() re-resolved InitialPC rather
        // than leaving PC wherever it happened to be.
        Assert.Equal(65, snapAfter.Value!.ProgramCounter);
    }

    // ── Coverage gaps: guards before Boot, wrong version, verify, undo ──

    [Fact]
    public void Calls_BeforeBoot_Fail()
    {
        var m = new GraphicMachine();
        Assert.False(m.Step().IsOk);
        Assert.False(m.CaptureSnapshot().IsOk);
        Assert.False(m.Verify().IsOk);
        Assert.False(m.Restart().IsOk);
    }

    [Fact]
    public void Boot_NonV6Story_Fails()
    {
        var story = MinimalSteppableV6Story(0xBA);
        story[0] = 5;
        var m = new GraphicMachine();
        m.SetIO(new MockIO());
        Assert.False(m.Boot(story).IsOk);
    }

    [Fact]
    public void Verify_ChecksumMatchesHeader()
    {
        var story = MinimalSteppableV6Story(0xBA);
        ushort sum = 0;
        for (var i = 64; i < story.Length; i++) sum += story[i];
        story[0x1C] = (byte)(sum >> 8); story[0x1D] = (byte)sum;
        var m = new GraphicMachine();
        m.SetIO(new MockIO());
        Assert.True(m.Boot(story).IsOk);
        Assert.True(m.Verify().Value);
    }

    [Fact]
    public void SaveUndo_ThenRestoreUndo_BringsBackMemory()
    {
        // save_undo -> sp; storeb 120 0 0x55; restore_undo -> sp; quit
        var story = MinimalSteppableV6Story(0xBE, 0x09, 0xFF, 0x00, 0xE2, 0x57, 120, 0, 0x55, 0xBE, 0x0A, 0xFF, 0x00, 0xBA);
        var m = new GraphicMachine();
        m.SetIO(new MockIO());
        Assert.True(m.Boot(story).IsOk);
        Assert.True(m.Step().IsOk);                                    // save_undo
        Assert.True(m.Step().IsOk);                                    // storeb
        Assert.Equal(0x55, m.CaptureSnapshot().Value!.DynamicMemory[120]);
        Assert.True(m.Step().IsOk);                                    // restore_undo
        Assert.Equal(0, m.CaptureSnapshot().Value!.DynamicMemory[120]);
    }
}
