using Skald.Memory;

namespace Skald.Text;

/// <summary>
/// Tokenises player input and looks up words in the Z-Machine dictionary
/// (Z-Machine Standard 1.1 §13).
///
/// v3: 6 Z-characters (2 words) per entry, 4 bytes per entry total
/// v4+: 9 Z-characters (3 words) per entry, 6 bytes per entry total
///
/// Dictionary layout (at dictAddr):
///   1 byte:  number of word separator characters
///   n bytes: separator characters (ZSCII)
///   1 byte:  entry length in bytes
///   2 bytes: number of entries (may be negative = unsorted, linear search)
///   entries: encoded word (2 or 3 words) + extra data bytes
/// </summary>
public sealed class DictionaryParser
{
    private readonly MemoryManager _mem;
    private readonly ZsciiEncoder  _encoder;
    private readonly bool          _isV3;            // v3: 6 z-chars / 2 encoded words per dict entry
    private readonly int           _textBufCharOffset; // v1-v4: chars at buf[1]; v5+: chars at buf[2]

    private int ZCharsPerWord => _isV3 ? 6 : 9;
    private int EncodedWords  => _isV3 ? 2 : 3;

    public DictionaryParser(MemoryManager mem, ZsciiEncoder encoder)
    {
        _mem     = mem;
        _encoder = encoder;
        _isV3    = mem.Header.Version <= 3;
        _textBufCharOffset = mem.Header.Version <= 4 ? 1 : 2;
    }

    // ── Public API ────────────────────────────────────────────────────────

    /// <summary>
    /// Tokenises the input string and writes tokens to the parse buffer.
    ///
    /// Parse buffer layout:
    ///   buf[0]: max tokens (set by game before @read)
    ///   buf[1]: number of tokens found (written here)
    ///   per token (4 bytes):
    ///     [0–1] dictionary address (0 if not found)
    ///     [2]   length of word in input
    ///     [3]   byte position of word in input (1-based)
    /// </summary>
    public void Tokenise(string input, int parseAddr, int dictAddr,
                         bool skipUnknown = false)
    {
        var maxTokens = _mem.ReadByte(parseAddr).OrDefault(0);
        var tokens    = SplitWords(input, dictAddr);
        var count     = Math.Min(tokens.Count, maxTokens);

        _mem.WriteByte(parseAddr + 1, (byte)count);

        for (var i = 0; i < count; i++)
        {
            var (word, start, len) = tokens[i];
            var dictEntry          = LookupWord(word, dictAddr);

            if (skipUnknown && dictEntry == 0) continue;

            var entryAddr = parseAddr + 2 + i * 4;
            _mem.WriteWord(entryAddr,     (ushort)dictEntry);
            _mem.WriteByte(entryAddr + 2, (byte)len);
            _mem.WriteByte(entryAddr + 3, (byte)(start + _textBufCharOffset));  // 1-based position in text buffer
        }
    }

    /// <summary>
    /// Looks up an already-tokenised word in the given dictionary.
    /// Returns the dictionary entry address, or 0 if not found.
    /// Supports both sorted (binary search) and unsorted (linear) dictionaries.
    /// </summary>
    public int LookupWord(string word, int dictAddr)
    {
        var (sepCount, entryLen, entryCount, firstEntry) = ReadDictHeader(dictAddr);

        var encoded = _encoder.EncodeForDictionary(word, ZCharsPerWord);

        if (entryCount >= 0)
        {
            // Sorted dictionary: binary search
            var lo = 0;
            var hi = entryCount - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) / 2;
                var addr = firstEntry + mid * entryLen;
                var cmp  = CompareEncoded(encoded, addr);
                if (cmp == 0) return addr;
                if (cmp < 0)  hi = mid - 1;
                else          lo = mid + 1;
            }
        }
        else
        {
            // Unsorted dictionary (negative count): linear search
            var count = -entryCount;
            for (var i = 0; i < count; i++)
            {
                var addr = firstEntry + i * entryLen;
                if (CompareEncoded(encoded, addr) == 0) return addr;
            }
        }

        return 0;
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>Diagnostics: encoded form and lookup result of a word (for the IO trace).</summary>
    public string DescribeLookup(string word, int dictAddr)
    {
        var (sepCount, entryLen, entryCount, firstEntry) = ReadDictHeader(dictAddr);
        var enc = _encoder.EncodeForDictionary(word, ZCharsPerWord);
        return $"word='{word}' enc=[{string.Join(",", enc.Select(e => e.ToString("X4")))}] dict=0x{dictAddr:X} sep={sepCount} entLen={entryLen} count={entryCount} zc={ZCharsPerWord} -> 0x{LookupWord(word, dictAddr):X}";
    }

    private (int sepCount, int entryLen, int entryCount, int firstEntry)
        ReadDictHeader(int dictAddr)
    {
        var sepCount   = _mem.ReadByte(dictAddr).OrDefault(0);
        var entryLen   = _mem.ReadByte(dictAddr + 1 + sepCount).OrDefault(0);
        var rawCount   = (short)_mem.ReadWord(dictAddr + 2 + sepCount).OrDefault(0);
        var firstEntry = dictAddr + 4 + sepCount;
        return (sepCount, entryLen, rawCount, firstEntry);
    }

    private int CompareEncoded(ushort[] encoded, int addr)
    {
        for (var i = 0; i < EncodedWords; i++)
        {
            var dictWord = _mem.ReadWord(addr + i * 2).OrDefault(0);
            // Mask off end-of-string bit for comparison
            var enc  = (ushort)(encoded[i] & 0x7FFF);
            var dict = (ushort)(dictWord   & 0x7FFF);
            if (enc < dict) return -1;
            if (enc > dict) return  1;
        }
        return 0;
    }

    private List<(string word, int start, int len)> SplitWords(
        string input, int dictAddr)
    {
        // Read separator characters from the dictionary header
        var sepCount = _mem.ReadByte(dictAddr).OrDefault(0);
        var seps     = new HashSet<char>();
        for (var i = 0; i < sepCount; i++)
        {
            var zscii = _mem.ReadByte(dictAddr + 1 + i).OrDefault(0);
            seps.Add(ZsciiEncoder.ZsciiToChar(zscii));
        }

        var result = new List<(string, int, int)>();
        var pos    = 0;

        while (pos < input.Length)
        {
            var c = input[pos];

            if (c == ' ') { pos++; continue; }

            if (seps.Contains(c))
            {
                // Separators are tokens in their own right
                result.Add((c.ToString(), pos, 1));
                pos++;
                continue;
            }

            // Regular word — scan until space or separator
            var start = pos;
            while (pos < input.Length && input[pos] != ' ' && !seps.Contains(input[pos]))
                pos++;

            result.Add((input[start..pos], start, pos - start));
        }

        return result;
    }
}
