using Skald.Memory;
using Xunit;

namespace Skald.Tests;

public sealed class MemoryManagerTests
{
    // Build a minimal valid story byte array
    private static byte[] MakeStory(byte version = 3, int size = 512, ushort staticBase = 0x0100)
    {
        var data = new byte[size];
        data[0x00] = version;
        data[0x0E] = (byte)(staticBase >> 8);
        data[0x0F] = (byte)(staticBase & 0xFF);
        return data;
    }

    [Fact]
    public void Load_ValidStory_Succeeds()
    {
        var r = MemoryManager.Load(MakeStory());
        Assert.True(r.IsOk);
    }

    [Fact]
    public void Load_InvalidHeader_Fails()
    {
        var r = MemoryManager.Load(new byte[32]); // too short
        Assert.False(r.IsOk);
    }

    [Fact]
    public void ReadByte_InRange_ReturnsValue()
    {
        var story = MakeStory();
        story[0x40] = 0xAB;
        var mm = MemoryManager.Load(story).Value!;
        var r = mm.ReadByte(0x40);
        Assert.True(r.IsOk);
        Assert.Equal(0xAB, r.Value);
    }

    [Fact]
    public void ReadByte_OutOfRange_Fails()
    {
        var mm = MemoryManager.Load(MakeStory(size: 512)).Value!;
        Assert.False(mm.ReadByte(9999).IsOk);
    }

    [Fact]
    public void WriteByte_DynamicMemory_Succeeds()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        var r = mm.WriteByte(0x40, 0xFF);
        Assert.True(r.IsOk);
        Assert.Equal(0xFF, mm.ReadByte(0x40).Value);
    }

    [Fact]
    public void WriteByte_StaticMemory_Fails()
    {
        // staticBase = 0x0100, so address 0x0100 is static
        var mm = MemoryManager.Load(MakeStory(staticBase: 0x0100)).Value!;
        var r = mm.WriteByte(0x0100, 0x42);
        Assert.False(r.IsOk);
        Assert.Contains("read-only", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadWord_BigEndian()
    {
        var story = MakeStory();
        story[0x50] = 0x12;
        story[0x51] = 0x34;
        var mm = MemoryManager.Load(story).Value!;
        Assert.Equal(0x1234, mm.ReadWord(0x50).Value);
    }

    [Fact]
    public void WriteWord_RoundTrip()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        mm.WriteWord(0x50, 0xBEEF);
        Assert.Equal(0xBEEF, mm.ReadWord(0x50).Value);
    }

    [Fact]
    public void PackingFactor_V3_Is2()
    {
        var mm = MemoryManager.Load(MakeStory(version: 3)).Value!;
        Assert.Equal(2, mm.PackingFactor);
    }

    [Fact]
    public void PackingFactor_V5_Is4()
    {
        var mm = MemoryManager.Load(MakeStory(version: 5)).Value!;
        Assert.Equal(4, mm.PackingFactor);
    }

    [Fact]
    public void PackingFactor_V8_Is8()
    {
        var story = MakeStory(version: 8, size: 512);
        var mm = MemoryManager.Load(story).Value!;
        Assert.Equal(8, mm.PackingFactor);
    }

    [Fact]
    public void ResolveRoutineAddress_V3()
    {
        var mm = MemoryManager.Load(MakeStory(version: 3)).Value!;
        Assert.Equal(0x0010, mm.ResolveRoutineAddress(0x0008)); // 8 × 2 = 16
    }

    [Fact]
    public void DynamicDelta_AfterWrite_ReflectsChange()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        mm.WriteByte(0x40, 0xFF); // was 0x00, XOR = 0xFF
        var delta = mm.DynamicDelta();
        Assert.Equal(0xFF, delta[0x40]);
    }

    [Fact]
    public void DynamicDelta_NoChange_ReturnsEmpty()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        Assert.Empty(mm.DynamicDelta());
    }

    [Fact]
    public void Reset_RestoresOriginalDynamicMemory()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        mm.WriteByte(0x40, 0xFF);
        mm.Reset();
        Assert.Equal(0x00, mm.ReadByte(0x40).Value);
    }

    [Fact]
    public void RestoreDynamic_ReplacesMemory()
    {
        var mm = MemoryManager.Load(MakeStory()).Value!;
        var snap = mm.SnapshotDynamic();
        snap[0x40] = 0xCC;
        mm.RestoreDynamic(snap);
        Assert.Equal(0xCC, mm.ReadByte(0x40).Value);
    }

    [Fact]
    public void RestoreDynamic_TooLarge_Fails()
    {
        var mm = MemoryManager.Load(MakeStory(staticBase: 0x0100)).Value!;
        var r = mm.RestoreDynamic(new byte[0x0200]); // larger than dynamic area
        Assert.False(r.IsOk);
    }
}
