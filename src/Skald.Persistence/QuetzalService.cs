using Skald.CPU;

namespace Skald.Persistence;

/// <summary>
/// Implements save and restore using the Quetzal 1.4 standard (IFF FORM/IFZS).
///
/// IFF structure written:
///   FORM/IFZS
///     IFhd  — story identity (release, serial[6], checksum, PC 3 bytes)
///     CMem  — XOR delta of dynamic memory, run-length compressed
///     Stks  — call stack frames (Quetzal §4.4)
///     Anno  — optional annotation
///
/// On load: CMem and UMem are both supported for reading.
/// </summary>
public sealed class QuetzalService
{
    private readonly string _savePath;
    public string SavePath => _savePath;

    public QuetzalService(string savePath) => _savePath = savePath;

    // ── Save ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Saves a machine snapshot as a Quetzal .qzl file.
    /// Identity fields (release, serial, checksum) come from the story header
    /// embedded in the snapshot's DynamicMemory (first 64 bytes).
    /// <paramref name="originalDynamic"/> is the story-file's original dynamic memory,
    /// used to compute the XOR delta for the CMem chunk (Quetzal 1.4 §4.3).
    /// </summary>
    public Result Save(MachineSnapshot snapshot, byte[] originalDynamic, string gameId, string slotName)
    {
        var path = BuildPath(gameId, slotName);
        try
        {
            Directory.CreateDirectory(_savePath);   // no-op if already exists
            var iff = new IffWriter();

            // IFhd — story identity
            iff.AddChunk("IFhd", BuildIFhd(snapshot));

            // CMem — XOR delta of dynamic memory, run-length compressed (Quetzal §4.3)
            var delta = ComputeDelta(snapshot.DynamicMemory, originalDynamic);
            iff.AddChunk("CMem", CompressCMem(delta));

            // Stks — call stack
            iff.AddChunk("Stks", snapshot.StackData);

            File.WriteAllBytes(path, iff.Build("IFZS"));
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail($"Save failed ({path}): {ex.Message}");
        }
    }

    // ── Load ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Restores a machine snapshot from a Quetzal .qzl file.
    /// <paramref name="originalDynamic"/> is the story-file's original dynamic memory,
    /// needed to XOR back the CMem delta into actual memory contents.
    /// </summary>
    public Result<MachineSnapshot> Load(string path, byte[] originalDynamic)
    {
        if (!File.Exists(path))
            return Result<MachineSnapshot>.Fail($"Save file not found: {path}");

        try
        {
            var data   = File.ReadAllBytes(path);
            var chunks = ParseIff(data);

            if (!chunks.TryGetValue("IFhd", out var ifhd))
                return Result<MachineSnapshot>.Fail("Save file missing IFhd chunk.");

            // IFhd layout: release[0-1] + serial[2-7] + checksum[8-9] + pc[10-12]
            var pc = (ifhd[10] << 16) | (ifhd[11] << 8) | ifhd[12];

            // Verify the save file belongs to the currently-loaded story (Quetzal 1.4 §2).
            // Compare release, serial and checksum from IFhd against the story header.
            if (originalDynamic.Length >= 0x1E && ifhd.Length >= 10)
            {
                var storyRelease  = (originalDynamic[0x02] << 8) | originalDynamic[0x03];
                var storySerial   = System.Text.Encoding.ASCII.GetString(originalDynamic, 0x12, 6);
                var storyCheck    = (originalDynamic[0x1C] << 8) | originalDynamic[0x1D];

                var savedRelease  = (ifhd[0] << 8) | ifhd[1];
                var savedSerial   = System.Text.Encoding.ASCII.GetString(ifhd, 2, 6);
                var savedCheck    = (ifhd[8] << 8) | ifhd[9];

                if (savedRelease != storyRelease || savedSerial != storySerial || savedCheck != storyCheck)
                    return Result<MachineSnapshot>.Fail(
                        $"Save file does not match current story " +
                        $"(saved: r{savedRelease}/{savedSerial}, " +
                        $"current: r{storyRelease}/{storySerial}).");
            }

            // Reconstruct dynamic memory from CMem (preferred) or UMem
            byte[] dynamicMem;
            if (chunks.TryGetValue("CMem", out var cmem))
            {
                // CMem is an XOR delta vs. the original story — XOR back to recover memory
                var delta = DecompressCMem(cmem);
                dynamicMem = ApplyDelta(delta, originalDynamic);
            }
            else if (chunks.TryGetValue("UMem", out var umem))
            {
                dynamicMem = umem;
            }
            else
            {
                return Result<MachineSnapshot>.Fail("Save file has neither CMem nor UMem chunk.");
            }

            var stackData = chunks.TryGetValue("Stks", out var stks) ? stks : Array.Empty<byte>();

            return Result<MachineSnapshot>.Ok(new MachineSnapshot(
                DynamicMemory:  dynamicMem,
                StackData:      stackData,
                ProgramCounter: pc,
                Timestamp:      File.GetLastWriteTimeUtc(path)));
        }
        catch (Exception ex)
        {
            return Result<MachineSnapshot>.Fail($"Load failed: {ex.Message}");
        }
    }

    // ── Slot management ───────────────────────────────────────────────────

    public IEnumerable<SaveSlotInfo> ListSlots(string gameId)
    {
        var prefix = SanitizeId(gameId) + "_";
        if (!Directory.Exists(_savePath)) return [];
        return Directory
            .GetFiles(_savePath, prefix + "*.qzl")
            .Select(p => new SaveSlotInfo(
                SlotName: Path.GetFileNameWithoutExtension(p)[prefix.Length..],
                FilePath: p,
                Saved:    File.GetLastWriteTime(p)))
            .OrderByDescending(s => s.Saved);
    }

    private string BuildPath(string gameId, string slotName) =>
        Path.Combine(_savePath, $"{SanitizeId(gameId)}_{SanitizeId(slotName)}.qzl");

    private static string SanitizeId(string id) =>
        string.Concat(id.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

    // ── IFhd builder ──────────────────────────────────────────────────────

    private static byte[] BuildIFhd(MachineSnapshot snap)
    {
        // IFhd: release(2) + serial(6) + checksum(2) + pc(3) = 13 bytes
        var mem = snap.DynamicMemory;
        var buf = new byte[13];

        // Release number from header $02
        buf[0] = mem.Length > 2 ? mem[0x02] : (byte)0;
        buf[1] = mem.Length > 3 ? mem[0x03] : (byte)0;

        // Serial number from header $12 (6 bytes)
        for (var i = 0; i < 6 && 0x12 + i < mem.Length; i++)
            buf[2 + i] = mem[0x12 + i];

        // Checksum from header $1C
        buf[8]  = mem.Length > 0x1D ? mem[0x1C] : (byte)0;
        buf[9]  = mem.Length > 0x1E ? mem[0x1D] : (byte)0;

        // PC — 3 bytes big-endian
        buf[10] = (byte)(snap.ProgramCounter >> 16);
        buf[11] = (byte)(snap.ProgramCounter >>  8);
        buf[12] = (byte)(snap.ProgramCounter);

        return buf;
    }

    // ── CMem delta helpers ────────────────────────────────────────────────

    /// <summary>
    /// Computes the XOR delta: current dynamic memory XOR original story memory.
    /// Trailing zero bytes are left in — CompressCMem trims them before RLE.
    /// </summary>
    private static byte[] ComputeDelta(byte[] current, byte[] original)
    {
        var len   = Math.Min(current.Length, original.Length);
        var delta = new byte[current.Length];
        for (var i = 0; i < len; i++)
            delta[i] = (byte)(current[i] ^ original[i]);
        // bytes beyond original length: XOR with 0 = same as current
        if (current.Length > original.Length)
            Array.Copy(current, original.Length, delta, original.Length,
                current.Length - original.Length);
        return delta;
    }

    /// <summary>
    /// Applies a CMem XOR delta to <paramref name="original"/> to recover actual memory.
    /// The delta may be shorter than the original (trailing zeroes stripped by the writer).
    /// </summary>
    private static byte[] ApplyDelta(byte[] delta, byte[] original)
    {
        var result = (byte[])original.Clone();
        var len    = Math.Min(delta.Length, result.Length);
        for (var i = 0; i < len; i++)
            result[i] ^= delta[i];
        return result;
    }

    // ── CMem compression (run-length encoding of XOR delta) ──────────────

    /// <summary>
    /// Compresses a pre-computed XOR delta using Quetzal CMem run-length encoding.
    /// Trailing zeroes are trimmed; non-zero bytes are emitted as-is;
    /// runs of zeros are encoded as 0x00 + (count−1).
    /// </summary>
    private static byte[] CompressCMem(byte[] delta)
    {
        // Trim trailing zeroes
        var len = delta.Length;
        while (len > 0 && delta[len - 1] == 0) len--;

        var out_ = new List<byte>();
        var i    = 0;

        while (i < len)
        {
            if (delta[i] != 0)
            {
                out_.Add(delta[i++]);
            }
            else
            {
                // Count run of zeroes (max 256 per RLE unit)
                var run = 0;
                while (i < len && delta[i] == 0 && run < 256) { i++; run++; }
                out_.Add(0x00);
                out_.Add((byte)(run - 1));
            }
        }

        return out_.ToArray();
    }

    /// <summary>Decompresses a CMem chunk back to a flat delta array.</summary>
    private static byte[] DecompressCMem(byte[] cmem)
    {
        var out_ = new List<byte>();
        var i    = 0;

        while (i < cmem.Length)
        {
            var b = cmem[i++];
            if (b != 0)
            {
                out_.Add(b);
            }
            else
            {
                if (i >= cmem.Length) break;
                var run = cmem[i++] + 1;
                for (var j = 0; j < run; j++) out_.Add(0);
            }
        }

        return out_.ToArray();
    }

    // ── IFF parser ────────────────────────────────────────────────────────

    private static Dictionary<string, byte[]> ParseIff(byte[] data)
    {
        var result = new Dictionary<string, byte[]>();

        if (data.Length < 12) return result;

        // FORM header: "FORM" + 4-byte size + 4-byte type
        var formId = Ascii4(data, 0);
        if (formId != "FORM") return result;

        // Skip FORM header (12 bytes: FORM + size + type-id)
        var pos = 12;

        while (pos + 8 <= data.Length)
        {
            var id   = Ascii4(data, pos);
            var size = ReadBE32(data, pos + 4);
            pos += 8;

            if (pos + size > data.Length) break;

            var payload = new byte[size];
            Array.Copy(data, pos, payload, 0, size);
            result[id] = payload;

            pos += size;
            if ((size & 1) != 0) pos++;   // IFF chunks are word-aligned
        }

        return result;
    }

    private static string Ascii4(byte[] data, int offset) =>
        System.Text.Encoding.ASCII.GetString(data, offset, 4);

    private static int ReadBE32(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) |
        (data[offset + 2] << 8) | data[offset + 3];
}

// ── IFF writer ────────────────────────────────────────────────────────────────

internal sealed class IffWriter
{
    private readonly List<(string id, byte[] data)> _chunks = new();

    public void AddChunk(string id, byte[] data) => _chunks.Add((id, data));

    /// <summary>Builds a FORM IFF file with the given type identifier.</summary>
    public byte[] Build(string formType)
    {
        // Calculate total FORM body size
        var bodySize = 4;   // form type ID
        foreach (var (_, data) in _chunks)
            bodySize += 8 + data.Length + (data.Length & 1);   // id + size + data + pad

        var buf = new List<byte>(12 + bodySize);

        // FORM header
        WriteAscii4(buf, "FORM");
        WriteBE32(buf, bodySize);
        WriteAscii4(buf, formType);

        // Chunks
        foreach (var (id, data) in _chunks)
        {
            WriteAscii4(buf, id);
            WriteBE32(buf, data.Length);
            buf.AddRange(data);
            if ((data.Length & 1) != 0) buf.Add(0);   // pad to word boundary
        }

        return buf.ToArray();
    }

    private static void WriteAscii4(List<byte> buf, string s)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(s.PadRight(4)[..4]);
        buf.AddRange(bytes);
    }

    private static void WriteBE32(List<byte> buf, int value)
    {
        buf.Add((byte)(value >> 24));
        buf.Add((byte)(value >> 16));
        buf.Add((byte)(value >>  8));
        buf.Add((byte) value);
    }
}

public sealed record SaveSlotInfo(string SlotName, string FilePath, DateTime Saved);
