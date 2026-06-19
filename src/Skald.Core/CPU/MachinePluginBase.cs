namespace Skald.CPU;

/// <summary>
/// Abstract base for all Z-Machine version plugins.
/// Using an abstract class (not interface) allows adding new virtual members
/// without breaking existing plugin implementations.
/// </summary>
public abstract class MachinePluginBase
{
    /// <summary>The Z-Machine version this plugin handles (3, 4, 5, 6, 7, or 8).</summary>
    public abstract byte Version { get; }

    /// <summary>Loads a story file and initialises the machine state.</summary>
    public abstract Result Boot(byte[] storyData);

    /// <summary>Executes a single instruction cycle. Returns false when the game has ended.</summary>
    public abstract Result<bool> Step();

    /// <summary>Captures a full snapshot of the machine state for Quetzal save.</summary>
    public abstract Result<MachineSnapshot> CaptureSnapshot();

    /// <summary>Restores a previously captured snapshot.</summary>
    public abstract Result RestoreSnapshot(MachineSnapshot snapshot);

    /// <summary>Resets the machine to its initial state (implements @restart).</summary>
    public abstract Result Restart();

    /// <summary>Verifies the story file checksum (implements @verify).</summary>
    public virtual Result<bool> Verify() => Result<bool>.Ok(true);

    /// <summary>
    /// Called when an unknown or unsupported opcode is encountered.
    /// Default: returns Fail with the opcode number.
    /// </summary>
    public virtual Result HandleUnknownOpcode(byte opcode) =>
        Result.Fail($"Unknown opcode 0x{opcode:X2}");
}

/// <summary>Immutable snapshot of a Z-Machine execution state (for Quetzal).</summary>
public sealed record MachineSnapshot(
    byte[]   DynamicMemory,
    byte[]   StackData,
    int      ProgramCounter,
    DateTime Timestamp
);
