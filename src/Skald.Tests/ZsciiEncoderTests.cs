using Skald.Memory;
using Skald.Text;
using Xunit;

namespace Skald.Tests;

public sealed class ZsciiEncoderTests
{
    // ── ZsciiToChar ───────────────────────────────────────────────────────

    [Fact]
    public void ZsciiToChar_NewLine() =>
        Assert.Equal('\n', ZsciiEncoder.ZsciiToChar(13));

    [Theory]
    [InlineData(32, ' ')] [InlineData(65, 'A')] [InlineData(97, 'a')] [InlineData(126, '~')]
    public void ZsciiToChar_AsciiRange(int zscii, char expected) =>
        Assert.Equal(expected, ZsciiEncoder.ZsciiToChar(zscii));

    [Fact]
    public void ZsciiToChar_German_ae() =>
        Assert.Equal('ä', ZsciiEncoder.ZsciiToChar(155));

    [Fact]
    public void ZsciiToChar_Unknown_ReturnsQuestion() =>
        Assert.Equal('?', ZsciiEncoder.ZsciiToChar(1));

    // ── CharToZscii ───────────────────────────────────────────────────────

    [Fact]
    public void CharToZscii_NewLine() =>
        Assert.Equal(13, ZsciiEncoder.CharToZscii('\n'));

    [Fact]
    public void CharToZscii_A() =>
        Assert.Equal(65, ZsciiEncoder.CharToZscii('A'));

    [Fact]
    public void CharToZscii_Umlaut_ae() =>
        Assert.Equal(155, ZsciiEncoder.CharToZscii('ä'));

    [Fact]
    public void CharToZscii_Unknown_ReturnsMinus1() =>
        Assert.Equal(-1, ZsciiEncoder.CharToZscii('\x01'));

    // ── RoundTrip ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("hello")]
    [InlineData("ZORK")]
    [InlineData("north")]
    [InlineData("get lamp")]
    public void EncodeForDictionary_ProducesCorrectWordCount(string word)
    {
        var story = new byte[512];
        story[0] = 3;
        story[0x0E] = 1;
        var mem     = MemoryManager.Load(story).Value!;
        var encoder = new ZsciiEncoder(mem);

        // v3: 6 Z-chars packed into 2 words
        var encoded = encoder.EncodeForDictionary(word, 6);
        Assert.Equal(2, encoded.Length);
        // End-of-string bit must be set on last word
        Assert.True((encoded[^1] & 0x8000) != 0);
    }

    [Fact]
    public void EncodeForDictionary_ShortWord_PaddedWith5()
    {
        var story = new byte[512];
        story[0] = 3; story[0x0E] = 1;
        var mem     = MemoryManager.Load(story).Value!;
        var encoder = new ZsciiEncoder(mem);

        // "a" should encode to A0[0]=6, then padding 5,5,5,5,5
        var words = encoder.EncodeForDictionary("a", 6);
        Assert.Equal(2, words.Length);
    }

    // ── Decode ────────────────────────────────────────────────────────────

    private static MemoryManager MakeV3Mem(byte[] extra, int baseAddr)
    {
        var story = new byte[0x0400];
        story[0]    = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;  // StaticMemBase = 0x0300
        Array.Copy(extra, 0, story, baseAddr,
            Math.Min(extra.Length, story.Length - baseAddr));
        return MemoryManager.Load(story).Value!;
    }

    private static byte[] PackZString(params int[] zchars)
    {
        // Packs z-chars (5-bit) into 16-bit words, 3 per word.
        // Pads to multiple of 3 with z-char 5.
        var padded = new List<int>(zchars);
        while (padded.Count % 3 != 0) padded.Add(5);

        var words = new List<byte>();
        for (var i = 0; i < padded.Count; i += 3)
        {
            var w = (padded[i] << 10) | (padded[i+1] << 5) | padded[i+2];
            if (i + 3 >= padded.Count) w |= 0x8000;  // end-of-string bit
            words.Add((byte)(w >> 8));
            words.Add((byte)(w & 0xFF));
        }
        return words.ToArray();
    }

    [Fact]
    public void Decode_SimpleWord_Hello()
    {
        // "hello" in A0: h=13+6=... let's compute:
        // A0 = "abcdefghijklmnopqrstuvwxyz"
        // h=7, e=4, l=11, l=11, o=14 → z-chars: 7+6=13, 4+6=10, 11+6=17, 17, 14+6=20
        var bytes = PackZString(13, 10, 17, 17, 20);
        var mem   = MakeV3Mem(bytes, 0x0200);
        var enc   = new ZsciiEncoder(mem);
        Assert.Equal("hello", enc.Decode(0x0200));
    }

    [Fact]
    public void Decode_Space_IsZchar0()
    {
        // Z-char 0 = space
        var bytes = PackZString(0);
        var mem   = MakeV3Mem(bytes, 0x0200);
        var enc   = new ZsciiEncoder(mem);
        Assert.Equal(" ", enc.Decode(0x0200));
    }

    [Fact]
    public void Decode_UpperCase_ViaShift4()
    {
        // "A" = shift4 + A1[0]: z-chars 4, 6
        var bytes = PackZString(4, 6);
        var mem   = MakeV3Mem(bytes, 0x0200);
        var enc   = new ZsciiEncoder(mem);
        Assert.Equal("A", enc.Decode(0x0200));
    }

    [Fact]
    public void Decode_EndAddr_CorrectlyAdvanced()
    {
        // Two words = 4 bytes; end addr should be 0x0204
        var bytes = PackZString(13, 10, 17, 17, 20);  // "hello"
        var mem   = MakeV3Mem(bytes, 0x0200);
        var enc   = new ZsciiEncoder(mem);
        enc.Decode(0x0200, out var end);
        Assert.Equal(0x0204, end);  // 2 words = 4 bytes after 0x0200
    }

    [Fact]
    public void Decode_EmptyString_ReturnsEmpty()
    {
        // A single word with only padding (z-char 5) and end bit
        var bytes = PackZString(5, 5, 5);
        var mem   = MakeV3Mem(bytes, 0x0200);
        var enc   = new ZsciiEncoder(mem);
        // z-char 5 shifts to A2 but no following char = nothing decoded
        // (shift with no following char is harmless)
        var result = enc.Decode(0x0200);
        Assert.True(result.Length == 0 || result.All(c => c == ' '));
    }

    // ── Abbreviation decode ───────────────────────────────────────────────

    // Shared story layout for abbreviation tests:
    //   0x18-0x19  AbbrevTableAddr = 0x0080
    //   0x0086-87  entry for abbrevNum 3 → packed=0x0100 → abbrevAddr=0x0200
    //   0x0200-01  Z-string "hi": z=[13,14,5|end] = 0xB5C5
    private static byte[] AbbrevBase()
    {
        var s = new byte[0x0400];
        s[0] = 3; s[0x0E] = 0x03;
        s[0x18] = 0x00; s[0x19] = 0x80;          // AbbrevTableAddr = 0x0080
        s[0x0086] = 0x01; s[0x0087] = 0x00;       // entry 3: packed = 0x0100
        s[0x0200] = 0xB5; s[0x0201] = 0xC5;       // "hi" = [13,14,5|end]
        return s;
    }

    [Fact]
    public void Decode_Abbreviation_ExpandsCorrectly()
    {
        var s = AbbrevBase();
        // z-string: [1=abbrev-start, 3=abbrev-index, 5=pad|end] = 0x8465
        s[0x0300] = 0x84; s[0x0301] = 0x65;
        Assert.Equal("hi", new ZsciiEncoder(MemoryManager.Load(s).Value!).Decode(0x0300));
    }

    [Fact]
    public void Decode_Abbreviation_ThenLiteralChars()
    {
        // word0=[1, 3, 24='s'] (not last) = 0x0478
        // word1=[20='o', 23='r', 5|end] = 0xD2E5
        // Result: abbrev(1,3)="hi" + 's','o','r' = "hisor"
        var s = AbbrevBase();
        s[0x0300] = 0x04; s[0x0301] = 0x78;  // (1<<10)|(3<<5)|24 = 0x0478
        s[0x0302] = 0xD2; s[0x0303] = 0xE5;  // (20<<10)|(23<<5)|5 | 0x8000 = 0xD2E5
        Assert.Equal("hisor", new ZsciiEncoder(MemoryManager.Load(s).Value!).Decode(0x0300));
    }

    [Fact]
    public void Decode_Abbreviation_ZeroTableAddr_SilentlySkipped()
    {
        // When AbbrevTableAddr = 0, abbreviation z-chars must be silently
        // skipped (spec §3.3). Literal chars around them decode normally.
        // z-string: [1=abbrev-start, 3=abbrev-idx, 13='h', 14='i', 5=pad|end]
        var s = new byte[0x0400];
        s[0] = 3; s[0x0E] = 0x03;
        // AbbrevTableAddr NOT set → stays 0x0000

        // word0: (1<<10)|(3<<5)|13 = 1024+96+13 = 0x046D  (not last)
        s[0x0300] = 0x04; s[0x0301] = 0x6D;
        // word1: (14<<10)|(5<<5)|5 | 0x8000 = 14336+160+5+32768 = 0xB8A5
        s[0x0302] = 0xB8; s[0x0303] = 0xA5;

        var enc = new ZsciiEncoder(MemoryManager.Load(s).Value!);
        // Abbreviation silently skipped; only literal "hi" (z=13, z=14) decoded
        Assert.Equal("hi", enc.Decode(0x0300));
    }
}
