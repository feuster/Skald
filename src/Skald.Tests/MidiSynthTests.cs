using Skald.Sound;
using Xunit;

namespace Skald.Tests;

public sealed class MidiSynthTests
{
    static byte[] Smf(params byte[] track)
    {
        byte[] head = [(byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 0, 0, 1, 0, 96,
                       (byte)'M', (byte)'T', (byte)'r', (byte)'k', 0, 0, 0, (byte)track.Length];
        return [.. head, .. track];
    }

    [Fact]
    public void Notes_TempoRunningStatusAndVelocityZeroOff()
    {
        // tempo 1 s per quarter; note 60 on for a quarter, then (running status) note 64 for half a quarter, off via velocity 0
        var smf = Smf(0x00, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40,
                      0x00, 0x90, 60, 100,
                      0x60, 0x80, 60, 0,
                      0x00, 0x90, 64, 127,
                      0x30, 64, 0,
                      0x00, 0xFF, 0x2F, 0x00);
        var notes = MidiSynth.Notes(smf, 120);
        Assert.Equal(2, notes.Count);
        Assert.Equal((60, 0.0, 1.0), (notes[0].Key, notes[0].Start, notes[0].End));
        Assert.Equal((64, 1.0, 1.5), (notes[1].Key, notes[1].Start, notes[1].End));
        var wav = MidiSynth.ToWav(smf, 120);
        Assert.Equal(1.62, LayeredSoundPlayer.Length(wav)!.Value, 2);   // last note end + release
        Assert.Equal(wav, LayeredSoundPlayer.ToWav(smf));               // the players take MIDI as it is
        Assert.Contains(wav.Skip(44), b => b != 0);
    }

    [Fact]
    public void Wonderland_MusicParsesToWholePieces()
    {
        var snd = MagneticWalkthroughTests.GameFile("wonderall/wonder.snd");
        if (snd is null) return;
        var s = File.ReadAllBytes(snd);
        int hsize = s[4] << 8 | s[5];
        for (int p = 0; p < hsize; p += 18)   // music table: name[8], tempo, offset, length (big-endian)
        {
            int off = s[16 + p] << 24 | s[17 + p] << 16 | s[18 + p] << 8 | s[19 + p], len = s[20 + p] << 24 | s[21 + p] << 16 | s[22 + p] << 8 | s[23 + p];
            var notes = MidiSynth.Notes(s[off..(off + len)], 120);
            Assert.True(notes.Count > 50, $"piece at {off}: {notes.Count} notes");
            Assert.InRange(notes.Max(n => n.End), 10, 300);
        }
    }
}
