using Skald.CPU;
using Xunit;

namespace Skald.Tests;

public sealed class LargeMachineTests
{
    [Fact]
    public void Version_Is8()
    {
        var m = new Skald.Large.LargeMachine();
        Assert.Equal(8, m.Version);
    }

    [Fact]
    public void Boot_TooLarge_Fails()
    {
        var m    = new Skald.Large.LargeMachine();
        var data = new byte[512 * 1024 + 1];
        var r    = m.Boot(data);
        Assert.False(r.IsOk);
        Assert.Contains("large", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Boot_WrongVersion_Fails()
    {
        var m    = new Skald.Large.LargeMachine();
        // Build a minimal 512-byte story with version byte = 3 (not 8)
        var data = new byte[512];
        data[0] = 3;   // version 3 — should be rejected
        data[0x0E] = 0x01; data[0x0F] = 0x00;  // staticBase = 0x0100
        var r = m.Boot(data);
        Assert.False(r.IsOk);
    }

    [Fact]
    public void Boot_ValidV8Header_BootAttempts()
    {
        var m    = new Skald.Large.LargeMachine();
        var data = new byte[512];
        data[0]    = 8;            // version 8
        data[0x0E] = 0x01;         // staticBase high
        data[0x0F] = 0x00;         // staticBase low = 0x0100
        // Boot will fail because ClassicMachine.Boot is still NotImplemented,
        // but it should NOT fail on the size or version checks
        var r = m.Boot(data);
        // We expect either success or NotImplementedException (which bubbles as an exception,
        // not a Fail result) — what we must NOT see is the size/version Fail messages
        if (!r.IsOk)
        {
            Assert.DoesNotContain("large", r.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("version 3", r.Error, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void PackingFactor_ForV8Story_Is8()
    {
        var data = new byte[512];
        data[0]    = 8;
        data[0x0E] = 0x01;
        var memResult = Skald.Memory.MemoryManager.Load(data);
        Assert.True(memResult.IsOk);
        Assert.Equal(8, memResult.Value!.PackingFactor);
    }

    [Fact]
    public void PackingFactor_ForV3Story_Is2()
    {
        var data = new byte[512];
        data[0]    = 3;
        data[0x0E] = 0x01;
        var memResult = Skald.Memory.MemoryManager.Load(data);
        Assert.True(memResult.IsOk);
        Assert.Equal(2, memResult.Value!.PackingFactor);
    }

    [Fact]
    public void ResolveRoutineAddress_V8_MultiplyBy8()
    {
        var data = new byte[512];
        data[0]    = 8;
        data[0x0E] = 0x01;
        var mem = Skald.Memory.MemoryManager.Load(data).Value!;
        Assert.Equal(0x0080, mem.ResolveRoutineAddress(0x0010));  // 0x10 * 8 = 0x80
    }

    [Fact]
    public void ResolveRoutineAddress_V3_MultiplyBy2()
    {
        var data = new byte[512];
        data[0]    = 3;
        data[0x0E] = 0x01;
        var mem = Skald.Memory.MemoryManager.Load(data).Value!;
        Assert.Equal(0x0020, mem.ResolveRoutineAddress(0x0010));  // 0x10 * 2 = 0x20
    }
}
