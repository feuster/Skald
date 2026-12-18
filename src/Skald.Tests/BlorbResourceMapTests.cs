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
    public void ExtractStory_ReturnsZcodChunk_NullWithoutOne()
    {
        static byte[] Iff(params (string id, byte[] body)[] chunks)
        {
            var b = new List<byte>("IFRS"u8.ToArray());
            foreach (var (id, body) in chunks)
            {
                b.AddRange(System.Text.Encoding.ASCII.GetBytes(id));
                b.AddRange([(byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length]);
                b.AddRange(body);
                if ((body.Length & 1) != 0) b.Add(0);
            }
            var n = b.Count;
            return [.. "FORM"u8.ToArray(), (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n, .. b];
        }
        Assert.Equal([5, 6, 7], BlorbResourceMap.ExtractStory(Iff(("Pict", new byte[3]), ("ZCOD", [5, 6, 7]))));
        Assert.Null(BlorbResourceMap.ExtractStory(Iff(("Pict", new byte[4]))));
        Assert.Equal(System.Text.Encoding.ASCII.GetBytes("Glul"), BlorbResourceMap.ExtractStory(Iff(("GLUL", System.Text.Encoding.ASCII.GetBytes("Glul")))));
        Assert.True(BlorbResourceMap.IsGlulx("Glul\0\0"u8.ToArray()));
        Assert.False(BlorbResourceMap.IsGlulx([5, 0, 0, 0]));
    }

    [Fact]
    public void Load_ReadsMetadataFrontispieceAndLoops()
    {
        static byte[] Chunk(string id, byte[] body) => [.. System.Text.Encoding.ASCII.GetBytes(id), 0, 0, 0, (byte)body.Length, .. body, .. (body.Length % 2 == 1 ? new byte[] { 0 } : [])];
        var parts = new[]
        {
            Chunk("IFmd", "<ifindex>"u8.ToArray()),
            Chunk("Fspc", [0, 0, 0, 7]),
            Chunk("Loop", [0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 2]),
        };
        var body = parts.SelectMany(p => p).ToArray();
        var n = body.Length + 4;
        var file = new byte[] { (byte)'F', (byte)'O', (byte)'R', (byte)'M', 0, 0, (byte)(n >> 8), (byte)n, (byte)'I', (byte)'F', (byte)'R', (byte)'S' }.Concat(body).ToArray();
        var map = BlorbResourceMap.Load(file).Value!;
        Assert.Equal("<ifindex>", map.Metadata);
        Assert.Equal(7, map.Frontispiece);
        Assert.Equal(0, map.Loops[3]);
        Assert.Equal(2, map.Loops[4]);
    }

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

    // ── Bug #68: "Rect" placeholder pictures (no pixel data, declared size only) ─────

    /// <summary>
    /// Builds a minimal Blorb whose single "Pict" resource is backed by a Blorb
    /// "Rect" chunk (8-byte width+height placeholder, no pixel data) rather than
    /// a real PNG -- exactly the shape Zork Zero's picture #387 has, used purely
    /// as layout/measurement metadata for positioning the window-1 compass icon
    /// (see CLAUDE.md 0.2b point 1 / Bug #68). Constructed by hand rather than via
    /// the shared BuildBlorb() helper above, because that helper always maps a
    /// "Pict"-typed resource to a real "PNG " chunk id -- this test specifically
    /// needs the RIdx entry to say "Pict" while the underlying chunk id is "Rect",
    /// which is the actual real-world mismatch this bug is about.
    /// </summary>
    private static byte[] BuildBlorbWithRectPicture(int number, int width, int height)
    {
        var buf = new List<byte>();
        // Resource chunk lands right after FORM header (12) + RIdx chunk (8 + 16).
        const int offset = 12 + 8 + 16;

        WriteAscii4(buf, "FORM");
        WriteBE32(buf, offset + 8 + 8 - 8);   // FORM body size (everything after these 8 bytes)
        WriteAscii4(buf, "IFRS");

        WriteAscii4(buf, "RIdx");
        WriteBE32(buf, 16);                    // one 12-byte entry + 4-byte count
        WriteBE32(buf, 1);                      // count = 1
        WriteAscii4(buf, "Pict");               // RIdx says this IS a picture resource...
        WriteBE32(buf, number);
        WriteBE32(buf, offset);

        WriteAscii4(buf, "Rect");                // ...but the chunk itself is Rect-shaped.
        WriteBE32(buf, 8);                       // chunk size: two 4-byte ints
        WriteBE32(buf, width);
        WriteBE32(buf, height);

        return buf.ToArray();
    }

    [Fact]
    public void TryGetPictureDimensions_RectPlaceholder_ReturnsDeclaredSize()
    {
        var blorb = BuildBlorbWithRectPicture(387, width: 43, height: 39);
        var map   = BlorbResourceMap.Load(blorb).Value!;

        var dims = map.TryGetPictureDimensions(387);

        Assert.NotNull(dims);
        Assert.Equal(43, dims!.Value.w);
        Assert.Equal(39, dims.Value.h);
    }

    [Fact]
    public void TryGetPictureDimensions_RectPlaceholder_NeverCollapsesToOneByOne()
    {
        // Bug #68 regression guard: before the fix this always came back (0,0)
        // from the PNG-IHDR-length guard, then (1,1) once GraphicMachine's
        // ScalePictureSize clamp ran -- collapsing Zork Zero's compass position
        // to the window's top-left corner regardless of the Rect's real size.
        var blorb = BuildBlorbWithRectPicture(387, width: 43, height: 39);
        var map   = BlorbResourceMap.Load(blorb).Value!;

        var dims = map.TryGetPictureDimensions(387);

        Assert.NotEqual((0, 0), dims);
        Assert.NotEqual((1, 1), dims);
    }

    [Fact]
    public void TryGetPictureDimensions_RealPng_StillDecodesNormally()
    {
        // Guards against the Rect-detection check (Bug #68) accidentally
        // swallowing genuine PNG resources -- a real IHDR is well over 16
        // bytes and does not start with the ASCII bytes "Rect".
        var png = new byte[24];
        png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;   // PNG magic
        // width = 10 at offset 16..20, height = 20 at offset 20..24 (big-endian)
        png[16] = 0; png[17] = 0; png[18] = 0; png[19] = 10;
        png[20] = 0; png[21] = 0; png[22] = 0; png[23] = 20;

        var blorb = BuildBlorb(new[] { ("Pict", 2, png) });
        var map   = BlorbResourceMap.Load(blorb).Value!;

        var dims = map.TryGetPictureDimensions(2);

        Assert.Equal((10, 20), dims);
    }

    // ── AIFF -> WAV (Linux aplay has no AIFF support) ─────────────────────

    /// <summary>Minimal AIFF: COMM (channels, frames, bits, 80-bit rate) + SSND with the given big-endian samples.</summary>
    private static byte[] Aiff(int channels, int bits, int rate, byte[] samples)
    {
        var bps = (bits + 7) / 8;
        var frames = samples.Length / (channels * bps);
        var exp = 16383 + 63 - System.Numerics.BitOperations.LeadingZeroCount((ulong)rate) ;
        var mant = (ulong)rate << System.Numerics.BitOperations.LeadingZeroCount((ulong)rate);
        var ms = new MemoryStream();
        void Be(long v, int n) { for (var i = n - 1; i >= 0; i--) ms.WriteByte((byte)(v >> (8 * i))); }
        void Id(string t) => ms.Write(System.Text.Encoding.ASCII.GetBytes(t));
        Id("FORM"); Be(4 + 26 + 16 + samples.Length, 4); Id("AIFF");
        Id("COMM"); Be(18, 4); Be(channels, 2); Be(frames, 4); Be(bits, 2); Be(exp, 2); Be((long)mant, 8);
        Id("SSND"); Be(8 + samples.Length, 4); Be(0, 4); Be(0, 4); ms.Write(samples);
        return ms.ToArray();
    }

    [Fact]
    public void AiffToWav_16BitStereo_SwapsBytesAndWritesHeader()
    {
        var wav = BlorbResourceMap.AiffToWav(Aiff(2, 16, 22050, [0x12, 0x34, 0xAB, 0xCD]))!;
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(2, BitConverter.ToInt16(wav, 22));          // channels
        Assert.Equal(22050, BitConverter.ToInt32(wav, 24));      // sample rate
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));         // bits
        Assert.Equal(4, BitConverter.ToInt32(wav, 40));          // data length
        Assert.Equal(new byte[] { 0x34, 0x12, 0xCD, 0xAB }, wav[44..]);
    }

    [Fact]
    public void AiffToWav_8Bit_SignedBecomesUnsigned()
    {
        var wav = BlorbResourceMap.AiffToWav(Aiff(1, 8, 11025, [0x00, 0x7F, 0x80]))!;
        Assert.Equal(new byte[] { 0x80, 0xFF, 0x00 }, wav[44..]);
    }

    [Fact]
    public void AiffToWav_RejectsNonAiff() =>
        Assert.Null(BlorbResourceMap.AiffToWav(System.Text.Encoding.ASCII.GetBytes("FORM\0\0\0\u0004AIFCxxxx")));

    [Theory]
    [InlineData("Lurking.blb")]
    [InlineData("Sherlock.blb")]   // odd-sized SSND without pad byte at the end
    public void AiffToWav_RealGameSounds_AllConvertWithSameDuration(string file)
    {
        var blb = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "GAME", file);
        if (!File.Exists(blb)) return;   // GAME is local only
        var map = BlorbResourceMap.Load(blb).Value!;
        var n = 0;
        for (var i = 3; i < 100; i++)
        {
            var r = map.TryGetSound(i);
            if (!r.IsOk) continue;
            var aiff = r.Value!;   // complete AIFF file
            var wav = BlorbResourceMap.AiffToWav(aiff);
            Assert.NotNull(wav);
            var seconds = BitConverter.ToInt32(wav, 40) / (double)BitConverter.ToInt32(wav, 28);
            Assert.Equal(BlorbResourceMap.GetAiffDurationSeconds(aiff), seconds, 2);
            n++;
        }
        Assert.True(n > 0);
    }

    [Theory]
    [InlineData("Lurking.blb")]
    [InlineData("Sherlock.blb")]
    public void SoundPlayer_PlaysRealBlorbSound(string file)
    {
        var blb = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "GAME", file);
        if (!File.Exists(blb) || !OperatingSystem.IsWindows()) return;   // GAME is local only; aplay/afplay need a device
        using var player = SoundPlayerFactory.Create(BlorbResourceMap.Load(blb).Value!);
        player.IsTlhMode = true;
        var r = player.Play(3, 1, 2);   // volume 1 of 8, two repeats
        Assert.True(r.IsOk, r.Error);
        // The NAudio code really ran (it was compiled out before: the WINDOWS symbol was never defined)
        var output = player.GetType().GetField("_currentOut", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(player);
        Assert.NotNull(output);
        player.Stop(3);
    }
}
