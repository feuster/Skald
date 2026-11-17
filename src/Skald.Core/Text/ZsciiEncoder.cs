using Skald.Memory;

namespace Skald.Text;

/// <summary>
/// Decodes Z-encoded strings to Unicode (Z-Machine Standard 1.1 §3).
///
/// Encoding overview:
///   - Z-characters are 5-bit values packed 3 per 16-bit word (big-endian).
///   - The high bit of the last word in a string is set.
///   - Three alphabets: A0 (lower), A1 (upper), A2 (punctuation/digits).
///   - Shift characters 4/5 select A1/A2 for the NEXT character only.
///   - Z-character 6 in A2 introduces a 10-bit ZSCII literal (two 5-bit chars).
///   - Z-characters 1–3 introduce abbreviations (looked up recursively).
/// </summary>
public sealed class ZsciiEncoder
{
    private readonly MemoryManager _mem;
    private readonly int           _abbrevTableAddr;

    // Standard alphabets (Spec §3.5.3, Appendix B)
    private const string A0 = "abcdefghijklmnopqrstuvwxyz";
    private const string A1 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    // Standard A2 (Spec §3.5.3, Appendix B) — 26 entries for z-chars 6..31:
    //   index 0  = z-char 6  → 10-bit escape (handled separately, placeholder space)
    //   index 1  = z-char 7  → \n
    //   index 2–11 = z-chars 8–17 → '0'–'9'
    //   index 12–25 = z-chars 18–31 → . , ! ? _ # ' " / \ - : ( )
    private const string A2 = " \n0123456789.,!?_#'\"/\\-:()";

    // Active alphabets (standard, or custom table from header $34, Spec §3.5.5; v5+).
    private readonly string _a0 = A0;
    private readonly string _a1 = A1;
    private readonly string _a2 = A2;
    public ZsciiEncoder(MemoryManager mem)
    {
        _mem             = mem;
        _abbrevTableAddr = mem.Header.AbbrevTableAddr;

        // Custom alphabet table (header word $34, v5+): 3 x 26 ZSCII bytes (A0, A1, A2).
        // Entries 0 and 1 of A2 are ignored (z-char 6 = 10-bit escape, 7 = newline).
        if (mem.Header.Version >= 5)
        {
            var alphaAddr = mem.ReadWord(0x34).OrDefault(0);
            if (alphaAddr != 0)
            {
                var tbl = new char[78];
                var ok  = true;
                for (var i = 0; i < 78; i++)
                {
                    var r = mem.ReadByte(alphaAddr + i);
                    if (!r.IsOk) { ok = false; break; }
                    var ch = r.Value == 11 ? '\v' : ZsciiToChar(r.Value);   // ZSCII 11 (Satz-Luecke) als Marker; Decode gibt zwei Leerzeichen aus
                    tbl[i] = ch == '\0' ? ' ' : ch;
                }
                if (ok)
                {
                    tbl[52] = ' ';   // A2 z-char 6 placeholder (escape)
                    tbl[53] = '\n';  // A2 z-char 7 newline
                    _a0 = new string(tbl, 0, 26);
                    _a1 = new string(tbl, 26, 26);
                    _a2 = new string(tbl, 52, 26);
                }
            }
        }

        // Diagnostic: AbbrevTableAddr = 0 in v2+ games means the story file
        // has no abbreviation table pointer. Strings using z-chars 1-3 will be
        // silently skipped instead of expanded. If game text appears garbled or
        // truncated, check header bytes 0x18-0x19 of the .z3/.z5 file.
        System.Diagnostics.Debug.WriteLineIf(
            _abbrevTableAddr == 0 && mem.Header.Version >= 2,
            $"[Skald] Warning: AbbrevTableAddr = 0 in v{mem.Header.Version} story — " +
            $"abbreviations will be silently skipped (header bytes 0x18-0x19 = 0x0000).");
    }

    // ── Public API ────────────────────────────────────────────────────────

    /// <summary>Decodes a Z-string starting at the given byte address.</summary>
    public string Decode(int addr) => Decode(addr, out _);

    /// <summary>
    /// Decodes a Z-string starting at the given byte address.
    /// Sets <paramref name="endAddr"/> to the first byte after the string.
    /// </summary>
    public string Decode(int addr, out int endAddr)
    {
        var sb = new System.Text.StringBuilder();
        DecodeInto(addr, sb, out endAddr, depth: 0);
        return sb.ToString();
    }

    // ── Internal decoder ─────────────────────────────────────────────────

    private void DecodeInto(int addr, System.Text.StringBuilder sb,
                             out int endAddr, int depth)
    {
        // Guard against runaway abbreviation recursion (spec allows 1 level)
        if (depth > 1) { endAddr = addr; return; }

        int  alphabet   = 0;   // 0=A0, 1=A1, 2=A2
        bool abbrev     = false;
        int  abbrevBase = 0;
        // 10-bit ZSCII literal state machine (Spec §3.4):
        //   0 = normal
        //   1 = saw z=6 in A2, waiting for hi-5 bits
        //   2 = have hi-5, waiting for lo-5 bits → emit char
        int  litState   = 0;
        int  literalHi  = 0;

        while (true)
        {
            var wordResult = _mem.ReadWord(addr);
            if (!wordResult.IsOk) break;

            var word   = wordResult.Value;
            var isLast = (word & 0x8000) != 0;
            addr += 2;

            // Extract three 5-bit Z-characters
            int[] zc = { (word >> 10) & 0x1F, (word >> 5) & 0x1F, word & 0x1F };

            foreach (var z in zc)
            {
                // ── Abbreviation (takes priority) ─────────────────────
                if (abbrev)
                {
                    // Guard: AbbrevTableAddr == 0 means no table is present.
                    // Per spec §3.3, abbreviation z-chars must not be used in
                    // that case. Silently skip instead of reading garbage from
                    // header bytes at address 0.
                    if (_abbrevTableAddr != 0)
                    {
                        var abbrevNum  = (abbrevBase - 1) * 32 + z;
                        var entryAddr  = _abbrevTableAddr + abbrevNum * 2;
                        var packed     = _mem.ReadWord(entryAddr).OrDefault(0);
                        var abbrevAddr = packed * 2;   // always factor 2 (§3.3)
                        // packed == 0 would again decode from address 0 — skip.
                        if (abbrevAddr != 0)
                            DecodeInto(abbrevAddr, sb, out _, depth + 1);
                    }
                    abbrev   = false;
                    alphabet = 0;
                    continue;
                }

                // ── 10-bit literal: capture hi-5 bits ────────────────
                if (litState == 1)
                {
                    literalHi = z;
                    litState  = 2;
                    continue;
                }

                // ── 10-bit literal: capture lo-5 bits → emit char ────
                if (litState == 2)
                {
                    var zscii = (literalHi << 5) | z;
                    var litCh = ZsciiToChar(zscii);
                    if (litCh != '\0') sb.Append(zscii == 11 ? "  " : litCh.ToString());   // ZSCII 11 = sentence space -> two spaces like WinFrotz
                    litState = 0;
                    alphabet = 0;
                    continue;
                }

                // ── Normal z-character dispatch ───────────────────────
                switch (z)
                {
                    case 0:
                        sb.Append(' ');
                        alphabet = 0;
                        break;

                    case 1:
                    case 2:
                    case 3:
                        abbrev     = true;
                        abbrevBase = z;
                        break;

                    case 4:
                        alphabet = 1;   // shift to A1 for next char only
                        break;

                    case 5:
                        alphabet = 2;   // shift to A2 for next char only
                        break;

                    default:
                        if (alphabet == 2 && z == 6)
                        {
                            // 10-bit ZSCII literal (Spec §3.4):
                            // next z-char = hi-5 bits, one after = lo-5 bits
                            litState = 1;
                            alphabet = 0;
                        }
                        else
                        {
                            var charIndex = z - 6;
                            if (charIndex >= 0)
                            {
                                var alpha = alphabet switch
                                {
                                    1 => _a1,
                                    2 => _a2,
                                    _ => _a0,
                                };
                                if (charIndex < alpha.Length)
                                    { if (alpha[charIndex] == '\v') sb.Append("  "); else sb.Append(alpha[charIndex]); }
                            }
                            alphabet = 0;
                        }
                        break;
                }

                // Shifts last only one character; don't reset if we just set a
                // shift or are mid-literal
                if (z != 4 && z != 5 && !abbrev && litState == 0)
                    alphabet = 0;
            }

            if (isLast) break;
        }

        endAddr = addr;
    }

    // ── ZSCII → Unicode ───────────────────────────────────────────────────

    /// <summary>
    /// Converts a ZSCII code point to a Unicode character (Spec §3.8).
    /// ZSCII 32–126 map directly to ASCII/Unicode.
    /// ZSCII 155–251 map to the Unicode extra characters table.
    /// </summary>
    public static char ZsciiToChar(int zscii)
    {
        if (zscii == 0)                      return '\0';
        if (zscii == 13)                     return '\n';
        if (zscii == 11)                     return ' ';    // v6 sentence space (Frotz ZC_GAP prints two spaces, see callers)
        if (zscii >= 32 && zscii <= 126)     return (char)zscii;

        var extra = zscii - 155;
        if ((uint)extra < (uint)UnicodeExtra.Length)
            return UnicodeExtra[extra];

        return '?';
    }

    /// <summary>
    /// Converts a Unicode character to a ZSCII code point.
    /// Returns -1 if no mapping exists.
    /// </summary>
    public static int CharToZscii(char c)
    {
        if (c == '\n') return 13;
        if (c >= (char)32 && c <= (char)126) return c;
        // Input-only ZSCII codes (spec 3.8): delete, escape, cursor keys 129-132, function keys 133-144, keypad 145-154.
        // TerminalApp.KeyToReadChar delivers them as the equally numbered chars.
        if (c == '\b' || c == (char)27 || (c >= (char)129 && c <= (char)154)) return c == '\b' ? 8 : c;

        for (var i = 0; i < UnicodeExtra.Length; i++)
            if (UnicodeExtra[i] == c) return 155 + i;

        return -1;
    }

    // Spec Appendix C — ZSCII 155–251 extra character set
    private static readonly char[] UnicodeExtra =
    {
        'ä','ö','ü','Ä','Ö','Ü','ß','»','«','ë','ï','ÿ','Ë','Ï',
        'á','é','í','ó','ú','ý','Á','É','Í','Ó','Ú','Ý',
        'à','è','ì','ò','ù','À','È','Ì','Ò','Ù',
        'â','ê','î','ô','û','Â','Ê','Î','Ô','Û',
        'å','Å','ø','Ø','ã','ñ','õ','Ã','Ñ','Õ',
        'æ','Æ','ç','Ç','þ','ð','Þ','Ð','£','œ','Œ','¡','¿',
    };

    // ── Encode string → Z-characters (for dictionary lookup) ─────────────

    /// <summary>
    /// Encodes a Unicode string to Z-characters for dictionary comparison.
    /// Returns maxZChars Z-characters packed into 16-bit words (2 or 3 words).
    /// Pads with Z-char 5 (shift) to fill remaining slots.
    /// The high bit of the last word is set (end-of-string marker).
    /// </summary>
    public ushort[] EncodeForDictionary(string text, int maxZChars)
    {
        var zchars = new List<int>();

        foreach (var c in text.ToLowerInvariant())
        {
            if (zchars.Count >= maxZChars) break;

            // Space is z-char 0 — must NOT go through the A2 path,
            // because A2[0] is the placeholder for the 10-bit escape.
            if (c == ' ') { zchars.Add(0); continue; }

            var idx = _a0.IndexOf(c);
            if (idx >= 0) { zchars.Add(idx + 6); continue; }

            // Custom alphabet table (header 0x34, e.g. Shogun: A1 = "jqvxz..."): lowercase letters can live in A1 (shift 4).
            idx = _a1.IndexOf(c);
            if (idx >= 0)
            {
                if (zchars.Count + 2 > maxZChars) break;
                zchars.Add(4);
                zchars.Add(idx + 6);
                continue;
            }

            idx = _a2.IndexOf(c, 2);   // skip escape/newline slots
            if (idx >= 0)
            {
                if (zchars.Count + 2 > maxZChars) break;
                zchars.Add(5);
                zchars.Add(idx + 6);
                continue;
            }

            var zscii = CharToZscii(c);
            if (zscii > 0)
            {
                // 10-bit ZSCII literal: z=5, z=6, hi5, lo5 (4 z-chars)
                if (zchars.Count + 4 > maxZChars) break;
                zchars.Add(5);
                zchars.Add(6);
                zchars.Add((zscii >> 5) & 0x1F);
                zchars.Add(zscii & 0x1F);
            }
        }

        // Pad to maxZChars with 5
        while (zchars.Count < maxZChars)
            zchars.Add(5);

        // Pack 3 z-chars per word
        var wordCount = maxZChars / 3;
        var words     = new ushort[wordCount];
        for (var i = 0; i < wordCount; i++)
        {
            var z0 = zchars[i * 3]     & 0x1F;
            var z1 = zchars[i * 3 + 1] & 0x1F;
            var z2 = zchars[i * 3 + 2] & 0x1F;
            words[i] = (ushort)((z0 << 10) | (z1 << 5) | z2);
        }

        // Set end-of-string bit on last word
        words[wordCount - 1] |= 0x8000;
        return words;
    }
}
