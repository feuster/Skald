using Skald.Memory;
using Skald.Text;
using Xunit;

namespace Skald.Tests;

public sealed class DictionaryParserTests
{
    // ── Story / Dictionary builder ────────────────────────────────────────

    // Dictionary at 0x0180:
    //   [0x0180] sepCount = 1
    //   [0x0181] sep char = '.' (ZSCII 46)
    //   [0x0182] entryLen = 4  (2 encoded words + 0 extra)
    //   [0x0183-0x0184] entryCount = 2 (big-endian)
    //   [0x0185..] entries (sorted ascending)

    private const int DictAddr = 0x0180;

    private static MemoryManager MakeStory(Action<byte[]> setup)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x08] = (byte)(DictAddr >> 8);
        story[0x09] = (byte)(DictAddr & 0xFF);  // DictionaryAddr
        setup(story);
        return MemoryManager.Load(story).Value!;
    }

    private static void WriteBE16(byte[] s, int addr, ushort v)
    { s[addr] = (byte)(v >> 8); s[addr + 1] = (byte)(v & 0xFF); }

    // Encode a word directly to get the expected bytes for the dictionary
    private static ushort[] EncodeWord(string word, MemoryManager mem)
    {
        var enc = new ZsciiEncoder(mem);
        return enc.EncodeForDictionary(word, 6);  // v3: 6 z-chars
    }

    private static MemoryManager BuildDict(string[] words)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x08] = (byte)(DictAddr >> 8); story[0x09] = (byte)(DictAddr & 0xFF);

        var mem = MemoryManager.Load(story).Value!;
        var enc = new ZsciiEncoder(mem);

        // Sort words to satisfy binary search requirement
        var sorted = words.OrderBy(w => w).ToArray();

        story[DictAddr + 0] = 1;    // 1 separator
        story[DictAddr + 1] = 46;   // '.' = ZSCII 46
        story[DictAddr + 2] = 4;    // entryLen = 4 (2 words)
        WriteBE16(story, DictAddr + 3, (ushort)sorted.Length);

        var entryPtr = DictAddr + 5;
        foreach (var word in sorted)
        {
            var encoded = enc.EncodeForDictionary(word, 6);
            WriteBE16(story, entryPtr,     encoded[0]);
            WriteBE16(story, entryPtr + 2, encoded[1]);
            entryPtr += 4;
        }

        // Reload with populated dictionary
        return MemoryManager.Load(story).Value!;
    }

    // ── LookupWord ────────────────────────────────────────────────────────

    [Fact]
    public void LookupWord_Found_ReturnsNonZero()
    {
        var mem    = BuildDict(new[] { "north", "south", "east" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        Assert.NotEqual(0, parser.LookupWord("north", DictAddr));
    }

    [Fact]
    public void LookupWord_NotFound_ReturnsZero()
    {
        var mem    = BuildDict(new[] { "north", "south" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        Assert.Equal(0, parser.LookupWord("west", DictAddr));
    }

    [Fact]
    public void LookupWord_AllWords_Found()
    {
        var words  = new[] { "get", "drop", "look", "north", "south" };
        var mem    = BuildDict(words);
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        foreach (var w in words)
            Assert.NotEqual(0, parser.LookupWord(w, DictAddr));
    }

    [Fact]
    public void LookupWord_TruncatedAt6Chars()
    {
        // Dictionary entries are truncated at 6 Z-chars;
        // "examine" and "examina" should both find "examine" if stored
        var mem    = BuildDict(new[] { "examine" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        // Both should resolve to same entry (first 6 chars = "examin")
        var a = parser.LookupWord("examine", DictAddr);
        var b = parser.LookupWord("examina", DictAddr);
        Assert.Equal(a, b);
    }

    // ── Tokenise ──────────────────────────────────────────────────────────

    // Parse buffer at 0x0250: [max=8, count, token0(4), token1(4), ...]
    private const int ParseAddr = 0x0250;

    private static MemoryManager BuildForTokenise(string[] dictWords,
        Action<byte[]>? extra = null)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x08] = (byte)(DictAddr >> 8); story[0x09] = (byte)(DictAddr & 0xFF);

        var mem0 = MemoryManager.Load(story).Value!;
        var enc0 = new ZsciiEncoder(mem0);
        var sorted = dictWords.OrderBy(w => w).ToArray();

        story[DictAddr + 0] = 1; story[DictAddr + 1] = 46;
        story[DictAddr + 2] = 4;
        WriteBE16(story, DictAddr + 3, (ushort)sorted.Length);
        var ep = DictAddr + 5;
        foreach (var w in sorted)
        {
            var e = enc0.EncodeForDictionary(w, 6);
            WriteBE16(story, ep, e[0]); WriteBE16(story, ep + 2, e[1]); ep += 4;
        }

        story[ParseAddr] = 8;  // max 8 tokens
        extra?.Invoke(story);
        return MemoryManager.Load(story).Value!;
    }

    [Fact]
    public void Tokenise_SingleWord_WritesOneToken()
    {
        var mem    = BuildForTokenise(new[] { "north" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        parser.Tokenise("north", ParseAddr, DictAddr);
        Assert.Equal(1, mem.ReadByte(ParseAddr + 1).OrDefault(0));
    }

    [Fact]
    public void Tokenise_TwoWords_WritesTwoTokens()
    {
        var mem    = BuildForTokenise(new[] { "get", "lamp" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        parser.Tokenise("get lamp", ParseAddr, DictAddr);
        Assert.Equal(2, mem.ReadByte(ParseAddr + 1).OrDefault(0));
    }

    [Fact]
    public void Tokenise_UnknownWord_AddressIsZero()
    {
        var mem    = BuildForTokenise(new[] { "north" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        parser.Tokenise("blarg", ParseAddr, DictAddr);
        Assert.Equal(1, mem.ReadByte(ParseAddr + 1).OrDefault(0));
        Assert.Equal(0, mem.ReadWord(ParseAddr + 2).OrDefault(0));  // dict addr = 0
    }

    [Fact]
    public void Tokenise_WordPosition_Is1Based()
    {
        var mem    = BuildForTokenise(new[] { "get", "lamp" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        parser.Tokenise("get lamp", ParseAddr, DictAddr);
        var pos1 = mem.ReadByte(ParseAddr + 2 + 3).OrDefault(0);  // first token pos
        Assert.Equal(1, pos1);
    }

    [Fact]
    public void Tokenise_SeparatorBecomesOwnToken()
    {
        var mem    = BuildForTokenise(new[] { "north" });
        var enc    = new ZsciiEncoder(mem);
        var parser = new DictionaryParser(mem, enc);
        // '.' is a separator — "north.south" → ["north", ".", "south"]
        parser.Tokenise("north.south", ParseAddr, DictAddr);
        Assert.Equal(3, mem.ReadByte(ParseAddr + 1).OrDefault(0));
    }
}
