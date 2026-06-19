namespace Skald.Memory;

/// <summary>
/// Parses and exposes the Z-Machine header (first 64 bytes of the story file).
/// All multi-byte values are big-endian as per the spec.
/// </summary>
public sealed class ZHeader
{
    // ── Raw offsets (Z-Machine Standard 1.1 §11) ─────────────────────────

    public byte   Version           { get; }   // $00
    public byte   Flags1            { get; }   // $01
    public ushort HighMemBase       { get; }   // $04
    public int    InitialPC         { get; }   // $06  (word addr v3; byte addr v5+)
    public ushort DictionaryAddr    { get; }   // $08
    public ushort ObjectTableAddr   { get; }   // $0A
    public ushort GlobalsAddr       { get; }   // $0C
    public ushort StaticMemBase     { get; }   // $0E  dynamic/static boundary
    public ushort Flags2            { get; }   // $10
    public string SerialNumber      { get; }   // $12  6 ASCII bytes
    public ushort AbbrevTableAddr   { get; }   // $18
    public ushort FileLength        { get; }   // $1A  packed; multiply by PackingDivisor
    public ushort Checksum          { get; }   // $1C
    public ushort RoutineOffset     { get; }   // $28  v6/v7 only (× 8 = byte offset)
    public ushort StringOffset      { get; }   // $2A  v6/v7 only (× 8 = byte offset)

    // ── Derived flags ─────────────────────────────────────────────────────

    /// <summary>Flags2 bit 0: transcript active (survives @restore).</summary>
    public bool TranscriptOn        => (Flags2 & 0x0001) != 0;

    /// <summary>Flags2 bit 7: game wants sampled sound (AIFF).</summary>
    public bool GameWantsSampledSound => (Flags2 & 0x0080) != 0;

    /// <summary>Flags1 bit 1 (v3): game uses time-format status line (hours:mins).</summary>
    public bool IsTimeGame          => Version == 3 && (Flags1 & 0x02) != 0;

    // ── Constructor ───────────────────────────────────────────────────────

    private ZHeader(byte[] data)
    {
        Version         = data[0x00];
        Flags1          = data[0x01];
        HighMemBase     = ReadWord(data, 0x04);
        InitialPC       = ReadWord(data, 0x06);    // direct byte address for v1-v5/v8;
                                                      // packed routine address for v6/v7 (resolve via ResolveRoutineAddress)
        DictionaryAddr  = ReadWord(data, 0x08);
        ObjectTableAddr = ReadWord(data, 0x0A);
        GlobalsAddr     = ReadWord(data, 0x0C);
        StaticMemBase   = ReadWord(data, 0x0E);
        Flags2          = ReadWord(data, 0x10);
        SerialNumber    = System.Text.Encoding.ASCII.GetString(data, 0x12, 6);
        AbbrevTableAddr = ReadWord(data, 0x18);
        FileLength      = ReadWord(data, 0x1A);
        Checksum        = ReadWord(data, 0x1C);
        RoutineOffset   = ReadWord(data, 0x28);
        StringOffset    = ReadWord(data, 0x2A);
    }

    /// <summary>
    /// Parses the header from the first 64 bytes of a story file.
    /// Fails for v7 (not supported) and for truncated files.
    /// </summary>
    public static Result<ZHeader> Parse(byte[] data)
    {
        if (data.Length < 64)
            return Result<ZHeader>.Fail(
                $"Story file too short to contain a valid header ({data.Length} bytes).");

        var version = data[0x00];

        if (version == 7)
            return Result<ZHeader>.Fail(
                "Z-Machine version 7 is not supported.");

        if (version is < 1 or > 8)
            return Result<ZHeader>.Fail(
                $"Unrecognised Z-Machine version: {version}.");

        return Result<ZHeader>.Ok(new ZHeader(data));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static ushort ReadWord(byte[] data, int offset) =>
        (ushort)((data[offset] << 8) | data[offset + 1]);
}
