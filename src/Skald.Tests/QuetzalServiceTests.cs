using Skald.CPU;
using Skald.Persistence;
using Xunit;

namespace Skald.Tests;

public sealed class QuetzalServiceTests : IDisposable
{
    private readonly string         _tempDir = Path.Combine(Path.GetTempPath(), $"skald_test_{Guid.NewGuid():N}");
    private readonly QuetzalService _sut;

    public QuetzalServiceTests()
    {
        Directory.CreateDirectory(_tempDir);
        _sut = new QuetzalService(_tempDir);
    }

    [Fact]
    public void ListSlots_EmptyDir_ReturnsNone() =>
        Assert.Empty(_sut.ListSlots("Zork1"));

    [Fact]
    public void ListSlots_AfterMultipleSaves_ReturnsMostRecentFirst()
    {
        var (snap, original) = MakeSnapshotWithOriginal();
        _sut.Save(snap, original, "Zork1", "slot_a");
        System.Threading.Thread.Sleep(10);   // ensure different timestamps
        _sut.Save(snap, original, "Zork1", "slot_b");

        var slots = _sut.ListSlots("Zork1").ToList();
        Assert.Equal(2, slots.Count);
        // Most-recent first
        Assert.Equal("slot_b", slots[0].SlotName);
        Assert.Equal("slot_a", slots[1].SlotName);
    }

    [Fact]
    public void ListSlots_OnlyReturnsMatchingGameId()
    {
        var (snap, original) = MakeSnapshotWithOriginal();
        _sut.Save(snap, original, "Zork1",    "s1");
        _sut.Save(snap, original, "Hitchhiker", "s1");

        Assert.Single(_sut.ListSlots("Zork1"));
        Assert.Single(_sut.ListSlots("Hitchhiker"));
    }

    [Fact]
    public void Load_MissingFile_ReturnsFail()
    {
        var original = new byte[256];
        var r = _sut.Load(Path.Combine(_tempDir, "nope.qzl"), original);
        Assert.False(r.IsOk);
        Assert.Contains("not found", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_CreatesFile()
    {
        var (snap, original) = MakeSnapshotWithOriginal();
        var r = _sut.Save(snap, original, "Zork1", "slot1");
        Assert.True(r.IsOk);
        Assert.True(File.Exists(Path.Combine(_tempDir, "Zork1_slot1.qzl")));
    }

    [Fact]
    public void SaveLoad_RoundTrip_PreservesPC()
    {
        var (snap, original) = MakeSnapshotWithOriginal(pc: 0x012345);
        _sut.Save(snap, original, "Zork1", "rt");

        var loaded = _sut.Load(Path.Combine(_tempDir, "Zork1_rt.qzl"), original);
        Assert.True(loaded.IsOk);
        Assert.Equal(0x012345, loaded.Value!.ProgramCounter);
    }

    [Fact]
    public void SaveLoad_RoundTrip_PreservesDynamicMemory()
    {
        // current memory differs from original at two bytes
        var original  = new byte[256];  original[0] = 3;
        var current   = (byte[])original.Clone();
        current[0x40] = 0xAB;
        current[0x41] = 0xCD;

        var snap = new MachineSnapshot(current, Array.Empty<byte>(), 0x100, DateTime.UtcNow);
        _sut.Save(snap, original, "Test", "mem");

        var loaded = _sut.Load(Path.Combine(_tempDir, "Test_mem.qzl"), original);
        Assert.True(loaded.IsOk);
        Assert.Equal(0xAB, loaded.Value!.DynamicMemory[0x40]);
        Assert.Equal(0xCD, loaded.Value!.DynamicMemory[0x41]);
    }

    [Fact]
    public void SaveLoad_XorDelta_RestoredCorrectly()
    {
        // Verify the XOR round-trip: original ^ delta ^ delta == original
        var original = new byte[512];
        new Random(42).NextBytes(original);
        original[0] = 5;   // version byte

        var current  = (byte[])original.Clone();
        current[100] = (byte)(original[100] ^ 0xFF);
        current[200] = (byte)(original[200] ^ 0x01);

        var snap = new MachineSnapshot(current, Array.Empty<byte>(), 0xABCD, DateTime.UtcNow);
        _sut.Save(snap, original, "XorTest", "s1");

        var loaded = _sut.Load(Path.Combine(_tempDir, "XorTest_s1.qzl"), original);
        Assert.True(loaded.IsOk);
        Assert.Equal(0xFF ^ original[100], loaded.Value!.DynamicMemory[100]);
        Assert.Equal(0x01 ^ original[200], loaded.Value!.DynamicMemory[200]);
        // unchanged bytes must be identical to original
        Assert.Equal(original[50], loaded.Value!.DynamicMemory[50]);
    }

    [Fact]
    public void SavePath_SanitisesSpecialChars()
    {
        var (snap, original) = MakeSnapshotWithOriginal();
        var r = _sut.Save(snap, original, "Zork 1", "vor dem Endkampf");
        Assert.True(r.IsOk);
    }

    [Fact]
    public void ListSlots_AfterSave_ReturnsSavedSlot()
    {
        var (snap, original) = MakeSnapshotWithOriginal();
        _sut.Save(snap, original, "Sherlock", "chapter1");
        var slots = _sut.ListSlots("Sherlock").ToList();
        Assert.Single(slots);
        Assert.Equal("chapter1", slots[0].SlotName);
    }

    [Fact]
    public void Load_CorruptFile_ReturnsFail()
    {
        var path = Path.Combine(_tempDir, "bad.qzl");
        File.WriteAllBytes(path, new byte[] { 0x01, 0x02, 0x03 });
        var r = _sut.Load(path, new byte[256]);
        Assert.False(r.IsOk);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static (MachineSnapshot snap, byte[] original) MakeSnapshotWithOriginal(int pc = 0x1234)
    {
        var original = new byte[256];
        original[0] = 3;   // version
        var current  = (byte[])original.Clone();
        return (new MachineSnapshot(current, Array.Empty<byte>(), pc, DateTime.UtcNow), original);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
