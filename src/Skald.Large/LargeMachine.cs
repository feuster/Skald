using Skald.Classic;
using Skald.CPU;
using Skald.Memory;

namespace Skald.Large;

/// <summary>
/// Z-Machine plugin for version 8.
/// Inherits ClassicMachine (v5 feature set). Key differences from v5:
/// - Packed address factor: 8 (instead of 4) — no routine/string offsets
/// - Story file size limit: 512 KB (instead of 256 KB)
/// </summary>
public sealed class LargeMachine : ClassicMachine
{
    public LargeMachine() : base(version: 5) { }

    public override byte Version => 8;

    public override Result Boot(byte[] storyData)
    {
        if (storyData.Length > 512 * 1024)
            return Result.Fail(
                $"Story file too large for v8: {storyData.Length} bytes (max 524288).");

        // Load memory — header version byte must be 8
        var memResult = MemoryManager.Load(storyData);
        if (!memResult.IsOk) return Result.Fail(memResult.Error);

        var mem = memResult.Value!;
        if (mem.Header.Version != 8)
            return Result.Fail(
                $"Story file is version {mem.Header.Version}, expected 8.");

        // Verify packing factor is 8 as derived by MemoryManager
        if (mem.PackingFactor != 8)
            return Result.Fail(
                $"Expected packing factor 8 for v8, got {mem.PackingFactor}.");

        // Delegate to full ClassicMachine boot with the already-loaded data
        // (ClassicMachine.Boot reloads from bytes — that's fine for v8 too)
        return base.Boot(storyData);
    }

    /// <summary>
    /// v8 header: same as v5 but no routine/string offset fields ($28/$2A are 0).
    /// InterpreterNumber stays 6 (IBM PC), std revision 1.1.
    /// </summary>
    protected override void WriteInterpreterHeader(MemoryManager mem)
    {
        base.WriteInterpreterHeader(mem);
        // Explicitly zero out the v6/v7 offset fields — v8 must not use them
        mem.WriteByteUnchecked(0x28, 0);
        mem.WriteByteUnchecked(0x29, 0);
        mem.WriteByteUnchecked(0x2A, 0);
        mem.WriteByteUnchecked(0x2B, 0);
    }
}
