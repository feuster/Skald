using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class BlorbResourceMapTests
{
    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>Builds a minimal valid Blorb file in memory.</summary>
    private static byte[] BuildBlorb(
        (string type, int number, byte[] data)[] resources)
    {
        // We need to calculate offsets carefully.
        // FORM header: 12 bytes
        // RIdx chunk: 8 + 4 + resources.Length * 12
        // Resource chunks: 8 + data.Length each (word-aligned)

        var rIdxSize  = 4 + resources.Length * 12;
        var chunkList = new List<(string id, byte[] data)>();

        // We'll set offsets after we know where everything lands.
        // First pass: collect chunk sizes
        var offsets = new int[resources.Length];
        var pos     = 12 + 8 + rIdxSize;   // after FORM header + RIdx chunk
        if ((rIdxSize & 1) != 0) pos++;

        for (var i = 0; i < resources.Length; i++)
        {
            offsets[i] = pos;
            var size = resources[i].data.Length;
            pos += 8 + size;
            if ((size & 1) != 0) pos++;
        }

        // Build RIdx payload
        var rIdx = new List<byte>();
        WriteBE32(rIdx, resources.Length);
        for (var i = 0; i < resources.Length; i++)
        {
            WriteAscii4(rIdx, resources[i].type);
            WriteBE32(rIdx, resources[i].number);
            WriteBE32(rIdx, offsets[i]);
        }

        // Build output
        var buf = new List<byte>();

        // FORM header
        WriteAscii4(buf, "FORM");
        WriteBE32(buf, pos - 8);   // FORM body size
        WriteAscii4(buf, "IFRS");

        // RIdx chunk
        WriteAscii4(buf, "RIdx");
        WriteBE32(buf, rIdx.Count);
        buf.AddRange(rIdx);
        if ((rIdx.Count & 1) != 0) buf.Add(0);

        // Resource chunks
        foreach (var (type, _, data) in resources)
        {
            // Determine IFF chunk id from Blorb type
            var chunkId = type switch
            {
                "Snd " => "AIFF",
                "Pict" => "PNG ",
                _      => type,
            };
            WriteAscii4(buf, chunkId);
            WriteBE32(buf, data.Length);
            buf.AddRange(data);
            if ((data.Length & 1) != 0) buf.Add(0);
        }

        return buf.ToArray();
    }

    private static void WriteAscii4(List<byte> buf, string s) =>
        buf.AddRange(System.Text.Encoding.ASCII.GetBytes(s.PadRight(4)[..4]));

    private static void WriteBE32(List<byte> buf, int value)
    {
        buf.Add((byte)(value >> 24));
        buf.Add((byte)(value >> 16));
        buf.Add((byte)(value >>  8));
        buf.Add((byte) value);
    }

    // ── Tests ─────────────────────────────────────────────────────────────

    [Fact]
    public void Load_EmptyBytes_Fails()
    {
        var r = BlorbResourceMap.Load(Array.Empty<byte>());
        Assert.False(r.IsOk);
    }

    [Fact]
    public void Load_NotIff_Fails()
    {
        var r = BlorbResourceMap.Load(new byte[64]);
        Assert.False(r.IsOk);
    }

    [Fact]
    public void Load_WrongType_Fails()
    {
        var data = new byte[64];
        System.Text.Encoding.ASCII.GetBytes("FORM").CopyTo(data, 0);
        System.Text.Encoding.ASCII.GetBytes("XXXX").CopyTo(data, 8);
        var r = BlorbResourceMap.Load(data);
        Assert.False(r.IsOk);
    }

    [Fact]
    public void Load_ValidBlorb_Succeeds()
    {
        var payload = new byte[] { 0x46, 0x4F, 0x52, 0x4D };  // dummy AIFF body
        var blorb   = BuildBlorb(new[] { ("Snd ", 3, payload) });
        var r       = BlorbResourceMap.Load(blorb);
        Assert.True(r.IsOk);
    }

    [Fact]
    public void Load_SoundResource_RetrievableByNumber()
    {
        var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var blorb   = BuildBlorb(new[] { ("Snd ", 3, payload) });
        var map     = BlorbResourceMap.Load(blorb).Value!;
        Assert.True(map.HasSoundResources);
        var r = map.TryGetSound(3);
        Assert.True(r.IsOk);
    }

    [Fact]
    public void Load_MissingSound_Fails()
    {
        var blorb = BuildBlorb(Array.Empty<(string, int, byte[])>());
        var map   = BlorbResourceMap.Load(blorb).Value!;
        Assert.False(map.TryGetSound(99).IsOk);
    }

    [Fact]
    public void Load_MultipleSounds_AllRetrievable()
    {
        var blorb = BuildBlorb(new[]
        {
            ("Snd ", 3, new byte[] { 0xAA }),
            ("Snd ", 4, new byte[] { 0xBB }),
        });
        var map = BlorbResourceMap.Load(blorb).Value!;
        Assert.True(map.TryGetSound(3).IsOk);
        Assert.True(map.TryGetSound(4).IsOk);
        Assert.False(map.TryGetSound(5).IsOk);
    }

    [Fact]
    public void HasSoundResources_FalseWhenEmpty()
    {
        var blorb = BuildBlorb(Array.Empty<(string, int, byte[])>());
        Assert.False(BlorbResourceMap.Load(blorb).Value!.HasSoundResources);
    }

    [Fact]
    public void Load_FromFile_MissingFile_Fails()
    {
        var r = BlorbResourceMap.Load("C:\\does\\not\\exist.blb");
        Assert.False(r.IsOk);
        Assert.Contains("not found", r.Error, StringComparison.OrdinalIgnoreCase);
    }
}
