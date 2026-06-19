namespace Skald.Memory;

/// <summary>
/// Manages the Z-Machine address space.
///
/// Memory layout (Z-Machine Standard 1.1 §1.1):
///   [0 .. StaticMemBase)       Dynamic memory  — readable and writable
///   [StaticMemBase .. HighMem) Static memory   — readable, NOT writable
///   [HighMem ..)               High memory     — only via packed addresses
///
/// Packed address factors (§1.2.3):
///   v3:   addr × 2
///   v4/5: addr × 4
///   v6/7: addr × 4 + offset × 8  (offsets from header $28/$2A)
///   v8:   addr × 8
/// </summary>
public sealed class MemoryManager
{
    private readonly byte[]  _original;   // immutable story image (for @restart / delta)
    private readonly byte[]  _memory;     // working copy
    private readonly int     _dynamicEnd; // == StaticMemBase

    public ZHeader Header          { get; }
    public int     Size            => _memory.Length;
    public int     PackingFactor   { get; }
    public int     RoutineOffset   { get; }   // v6/v7 only, bytes (header value × 8)
    public int     StringOffset    { get; }   // v6/v7 only, bytes (header value × 8)

    // ── Factory ───────────────────────────────────────────────────────────

    private MemoryManager(byte[] story, ZHeader header)
    {
        Header       = header;
        _original    = (byte[])story.Clone();
        _memory      = (byte[])story.Clone();
        _dynamicEnd  = header.StaticMemBase;

        (PackingFactor, RoutineOffset, StringOffset) = header.Version switch
        {
            3       => (2, 0, 0),
            4 or 5  => (4, 0, 0),
            6 or 7  => (4, header.RoutineOffset * 8, header.StringOffset * 8),
            8       => (8, 0, 0),
            _       => (2, 0, 0),
        };
    }

    /// <summary>
    /// Loads a story file and returns an initialised MemoryManager.
    /// Validates the header before returning.
    /// </summary>
    public static Result<MemoryManager> Load(byte[] storyData)
    {
        var headerResult = ZHeader.Parse(storyData);
        if (!headerResult.IsOk)
            return Result<MemoryManager>.Fail(headerResult.Error);

        return Result<MemoryManager>.Ok(new MemoryManager(storyData, headerResult.Value!));
    }

    // ── Byte access ───────────────────────────────────────────────────────

    public Result<byte> ReadByte(int addr)
    {
        if ((uint)addr >= (uint)_memory.Length)
            return Result<byte>.Fail($"ReadByte: address 0x{addr:X} out of range.");
        return Result<byte>.Ok(_memory[addr]);
    }

    public Result WriteByte(int addr, byte value)
    {
        if ((uint)addr >= (uint)_memory.Length)
            return Result.Fail($"WriteByte: address 0x{addr:X} out of range.");
        if (addr >= _dynamicEnd)
            return Result.Fail($"WriteByte: address 0x{addr:X} is in static/high memory (read-only).");
        _memory[addr] = value;
        return Result.Ok();
    }

    // ── Word access (big-endian) ──────────────────────────────────────────

    public Result<ushort> ReadWord(int addr)
    {
        if ((uint)(addr + 1) >= (uint)_memory.Length)
            return Result<ushort>.Fail($"ReadWord: address 0x{addr:X} out of range.");
        return Result<ushort>.Ok((ushort)((_memory[addr] << 8) | _memory[addr + 1]));
    }

    public Result WriteWord(int addr, ushort value)
    {
        if ((uint)(addr + 1) >= (uint)_memory.Length)
            return Result.Fail($"WriteWord: address 0x{addr:X} out of range.");
        if (addr >= _dynamicEnd)
            return Result.Fail($"WriteWord: address 0x{addr:X} is in static/high memory (read-only).");
        _memory[addr]     = (byte)(value >> 8);
        _memory[addr + 1] = (byte)(value & 0xFF);
        return Result.Ok();
    }

    // ── Direct (unchecked) write for header fields set by the interpreter ─

    /// <summary>
    /// Writes a byte without the static-memory guard.
    /// Only for interpreter-controlled header fields (InterpreterNumber, ScreenSize, etc.).
    /// </summary>
    public void WriteByteUnchecked(int addr, byte value) => _memory[addr] = value;

    /// <summary>
    /// Writes a word without the static-memory guard.
    /// Only for interpreter-controlled header fields.
    /// </summary>
    public void WriteWordUnchecked(int addr, ushort value)
    {
        _memory[addr]     = (byte)(value >> 8);
        _memory[addr + 1] = (byte)(value & 0xFF);
    }

    // ── Packed address resolution ─────────────────────────────────────────

    /// <summary>Resolves a packed routine address to a byte address.</summary>
    public int ResolveRoutineAddress(ushort packed) =>
        packed * PackingFactor + RoutineOffset;

    /// <summary>Resolves a packed string address to a byte address.</summary>
    public int ResolveStringAddress(ushort packed) =>
        packed * PackingFactor + StringOffset;

    // ── Snapshot / restore for Quetzal and @restart ───────────────────────

    /// <summary>Returns a full copy of dynamic memory (for UMem chunk).</summary>
    public byte[] SnapshotDynamic() =>
        _memory[.._dynamicEnd];

    /// <summary>Returns the original (story-file) dynamic memory for Quetzal XOR operations.</summary>
    public byte[] GetOriginalDynamic() =>
        _original[.._dynamicEnd];

    /// <summary>
    /// Returns XOR delta of current dynamic memory vs. original story (for CMem chunk).
    /// Trailing zero bytes are NOT included — callers apply run-length compression.
    /// </summary>
    public byte[] DynamicDelta()
    {
        var delta = new byte[_dynamicEnd];
        for (var i = 0; i < _dynamicEnd; i++)
            delta[i] = (byte)(_memory[i] ^ _original[i]);

        // Trim trailing zeroes
        var len = _dynamicEnd;
        while (len > 0 && delta[len - 1] == 0) len--;
        return delta[..len];
    }

    /// <summary>Replaces dynamic memory from a snapshot (after @restore).</summary>
    public Result RestoreDynamic(byte[] snapshot)
    {
        if (snapshot.Length > _dynamicEnd)
            return Result.Fail(
                $"RestoreDynamic: snapshot length {snapshot.Length} exceeds dynamic area {_dynamicEnd}.");
        Array.Copy(snapshot, _memory, snapshot.Length);
        // Zero out any bytes beyond the snapshot but within dynamic area
        if (snapshot.Length < _dynamicEnd)
            Array.Clear(_memory, snapshot.Length, _dynamicEnd - snapshot.Length);
        return Result.Ok();
    }

    /// <summary>
    /// Resets dynamic memory to the original story state (@restart).
    /// Static and high memory are never modified, so only dynamic needs resetting.
    /// </summary>
    public void Reset() =>
        Array.Copy(_original, _memory, _dynamicEnd);
}
