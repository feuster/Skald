// Skald.Magnetic — GPL v2+ (see COPYING). Game table from Magnetic's Generic/games.txt.

namespace Skald.Magnetic;

/// <summary>Title and edition of a Magnetic Scrolls story, identified from the .mag header (the file holds no plain title).</summary>
public sealed record MagneticGameInfo(string Title, string Details)
{
    // Undo PC (header 0x26) per game, version and system, from Magnetic's games.txt
    static readonly (uint UndoPc, string Game, string Version, string System)[] Known =
    [
        (0x427E, "Corruption", "1.11", "Amstrad CPC"), (0x43A0, "Corruption", "1.11", "Archimedes / DOS"),
        (0x4336, "Corruption", "1.11", "Commodore 64"), (0x4222, "Corruption", "1.11", "Spectrum +3"),
        (0x4350, "Corruption", "1.12", "Archimedes"), (0x6624, "Corruption", "1.12", "DOS (Magnetic Windows)"),
        (0x3FA0, "Fish!", "1.02", "DOS"), (0x4364, "Fish!", "1.03", "Spectrum +3"), (0x3F72, "Fish!", "1.07", "Commodore 64"),
        (0x3F9C, "Fish!", "1.08", "Archimedes"), (0x583A, "Fish!", "1.10", "DOS (Magnetic Windows)"),
        (0x6C30, "The Guild of Thieves", "1.0", "Amstrad CPC"), (0x6CAC, "The Guild of Thieves", "1.0", "Commodore 64"),
        (0x6D5C, "The Guild of Thieves", "1.1", "DOS"), (0x698A, "The Guild of Thieves", "1.3", "Archimedes"),
        (0x6772, "The Guild of Thieves", "1.3", "Spectrum +3"), (0x6528, "The Guild of Thieves", "1.3", "DOS (Magnetic Windows)"),
        (0x488C, "Jinxter", "1.05", "Commodore 64"), (0x4A08, "Jinxter", "1.05", "DOS"), (0x487A, "Jinxter", "1.05", "Spectrum +3"),
        (0x4A56, "Jinxter", "1.10", "DOS"), (0x4924, "Jinxter", "1.22", "Amstrad CPC"), (0x4960, "Jinxter", "1.30", "Archimedes"),
        (0x3940, "Myth", "1.0", "Commodore 64"), (0x3A0A, "Myth", "1.0", "DOS"),
        (0x42CC, "The Pawn", "2.3", "Amstrad CPC"), (0x4420, "The Pawn", "2.3", "Archimedes / DOS"),
        (0x3FB0, "The Pawn", "2.3", "Commodore 64"), (0x42E4, "The Pawn", "2.3", "Spectrum 128"), (0x42F4, "The Pawn", "2.4", "Spectrum +3"),
        (0x75F2, "Wonderland", "1.21", "DOS (Magnetic Windows)"), (0x75F8, "Wonderland", "1.27", "Archimedes"),
    ];

    /// <summary>Identifies a story from its first 42 bytes; null when it is not a Magnetic Scrolls story or unknown.</summary>
    public static MagneticGameInfo? Identify(ReadOnlySpan<byte> mag)
    {
        if (!MagneticMachine.IsMagneticStory(mag) || mag.Length < 42) return null;
        uint undoPc = (uint)(mag[38] << 24 | mag[39] << 16 | mag[40] << 8 | mag[41]);
        foreach (var k in Known)
            if (k.UndoPc == undoPc) return new(k.Game, $"Version {k.Version} · {k.System} · Magnetic Scrolls");
        return mag[13] switch   // interpreter version byte: only the first three games are unambiguous
        {
            0 => new("The Pawn", "Magnetic Scrolls"),
            1 => new("The Guild of Thieves", "Magnetic Scrolls"),
            2 => new("Jinxter", "Magnetic Scrolls"),
            _ => null,
        };
    }
}
