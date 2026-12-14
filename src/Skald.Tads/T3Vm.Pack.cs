using System.Buffers.Binary;
using System.Text;

namespace Skald.Tads;

/// <summary>Byte packing (System Manual "Byte Packing"): ByteArray.packBytes/unpackBytes, static ByteArray.packBytes,
/// File.packBytes/unpackBytes. Format: type codes a A b u U w W h H c C s S l L q Q k f d x X @ "lit" {hex},
/// counts (n, *, n*, :type), modifiers &lt; &gt; 0 ! ~ ? %, groups ( ) and [ ] (with ! one list per iteration), prefix counts "type/item".
/// Deviations from the reference, where it looks unintended: a [ ]! group never takes a list it does not iterate over,
/// a group packed zero times writes 0 as its prefix count (and unpacks zero times), h/H pads to the field width exactly.</summary>
public sealed partial class T3Vm
{
    const int IterNone = -1, IterStar = -2;

    sealed class PackType
    {
        public char Code;
        public string Lit = "";          // '"' literal text, '{' hex digits
        public int Count = IterNone;
        public bool Big, InBytes, UpTo, Bang, Tilde, Pct, Qu, NullTerm;
        public int GetCount => Count >= 0 ? Count : 1;
    }

    sealed class PackGroup
    {
        public PackGroup? Parent;
        public char Close;
        public bool Big, Tilde, Pct, UpTo;
        public int Start;                 // format index after the open bracket
        public long StreamOfs;            // stream position of the current iteration ('@' base)
        public int CurIter = 1, NumIters = 1;
        public long RootOfs => Parent?.RootOfs ?? StreamOfs;
    }

    /// <summary>Format string reader; whitespace between codes is ignored.</summary>
    sealed class FmtPos(string s)
    {
        public readonly string S = s;
        public int I;
        void SkipSpace() { while (I < S.Length && char.IsWhiteSpace(S[I])) I++; }
        public bool More() { SkipSpace(); return I < S.Length; }
        public char Peek() { SkipSpace(); return I < S.Length ? S[I] : '\0'; }
        public char Next() { SkipSpace(); return I < S.Length ? S[I++] : '\0'; }
        public void Inc() { if (I < S.Length) I++; }
    }

    /// <summary>Pack arguments: call arguments, the elements of a list, or one value.</summary>
    sealed class PackArgs(IReadOnlyList<Val> items)
    {
        int _i;
        public bool More => _i < items.Count;
        public int Rem => Math.Max(0, items.Count - _i);
        public Val Get() => _i < items.Count ? items[_i] : Val.Nil;
        public void Next() => _i++;
    }

    PackArgs ListArgs(Val v) => new(Seq(v) ?? [v]);

    /// <summary>Data stream: a ByteArray (fixed size, seeks clamped like the reference) or a file.</summary>
    sealed class PackIo(T3Vm vm, Stream s, bool fixedSize)
    {
        public long Pos => s.Position;
        public long Size => s.Length;
        public void SeekTo(long p) => s.Position = Math.Clamp(p, 0, fixedSize ? s.Length : long.MaxValue);
        public void Seek(long delta) => SeekTo(s.Position + delta);
        public void Write(ReadOnlySpan<byte> b)
        {
            if (fixedSize && s.Position + b.Length > s.Length) throw vm.Fatal("packBytes: data does not fit into the byte array");
            s.Write(b);
        }
        public byte[] Read(long n)
        {
            if (n < 0 || n > int.MaxValue) throw vm.Fatal("unpackBytes: numeric overflow");
            var b = new byte[n];
            int t = 0, k;
            while (t < n && (k = s.Read(b, t, (int)n - t)) > 0) t += k;
            return t == n ? b : throw vm.Fatal("unpackBytes: read past the end of the data");
        }
    }

    T3FatalException PackErr(FmtPos p) => Fatal($"byte packing format error at character {p.I + 1} of \"{p.S}\"");

    static bool IsStringCode(char c) => c != '\0' && "aAbuUwWhH".Contains(c);
    static bool ConsumesArg(char c) => !"xX@\"{".Contains(c);

    // ── format parsing ────────────────────────────────────────────────────
    PackType ParseType(FmtPos p, PackGroup g)
    {
        var c = p.Next();
        if (c == '\0' || !"aAbuUwWhHcCsSlLqQkfdxX@\"{".Contains(c)) { p.I = Math.Max(0, p.I - 1); throw PackErr(p); }
        var t = new PackType { Code = c, Big = g.Big, Tilde = g.Tilde, Pct = g.Pct };
        if (c == '"')   // literal up to the closing quote; "" inside is one quote
        {
            var sb = new StringBuilder();
            while (true)
            {
                if (p.I >= p.S.Length) throw PackErr(p);
                var ch = p.S[p.I++];
                if (ch != '"') sb.Append(ch);
                else if (p.I < p.S.Length && p.S[p.I] == '"') { sb.Append('"'); p.I++; }
                else break;
            }
            t.Lit = sb.ToString();
        }
        else if (c == '{')   // hex digits up to the closing brace
        {
            var sb = new StringBuilder();
            for (char ch; (ch = p.Next()) != '}';)
            {
                if (!char.IsAsciiHexDigit(ch)) { p.I = Math.Max(0, p.I - 1); throw PackErr(p); }
                sb.Append(ch);
            }
            t.Lit = sb.ToString();
        }
        ParseMods(p, t);
        return t;
    }

    void ParseMods(FmtPos p, PackType t)
    {
        while (p.More())
        {
            var c = p.Peek();
            if (c == '<') t.Big = false;
            else if (c == '>') t.Big = true;
            else if (c == '0')
            {
                if (t.Code == '\0' || !"auwhH".Contains(t.Code)) throw PackErr(p);
                t.NullTerm = true;
            }
            else if (char.IsAsciiDigit(c))
            {
                if (t.Count == IterStar) t.UpTo = true;
                long n = 0;
                while (p.I < p.S.Length && char.IsAsciiDigit(p.S[p.I])) { n = n * 10 + p.S[p.I++] - '0'; if (n > int.MaxValue) throw PackErr(p); }
                if (n < (t.Code == '@' ? 0 : 1)) throw PackErr(p);
                t.Count = (int)n;
                continue;
            }
            else if (c == ':')   // count = size of a type; the string types and k count as 2, like the reference
            {
                p.Inc();
                t.Count = p.Next() switch
                {
                    'a' or 'A' or 'b' or 'u' or 'U' or 'h' or 'H' or 'k' or 'w' or 'W' or 's' or 'S' => 2,
                    'c' or 'C' => 1,
                    'l' or 'L' or 'f' => 4,
                    'q' or 'Q' or 'd' => 8,
                    _ => throw PackErr(p),
                };
                continue;
            }
            else if (c == '*')
            {
                if (t.Count >= 0) t.UpTo = true;
                else t.Count = t.Code is 'x' or 'X' or '@' ? 0 : IterStar;
            }
            else if (c == '!') { if (t.Code is 'w' or 'W' or 'h' or 'H') t.InBytes = true; else t.Bang = true; }
            else if (c == '~') t.Tilde = true;
            else if (c == '?') t.Qu = true;
            else if (c == '%') t.Pct = true;
            else break;
            p.Inc();
        }
    }

    /// <summary>Index of the bracket closing the group whose content starts at <paramref name="from"/> (literals skipped).</summary>
    int GroupEnd(FmtPos p, int from, char close)
    {
        var depth = 1;
        for (var i = from; i < p.S.Length; i++)
        {
            var c = p.S[i];
            if (c == '"')   // skip a literal, "" inside it included
            {
                for (i++; i < p.S.Length; i++)
                    if (p.S[i] == '"') { if (i + 1 < p.S.Length && p.S[i + 1] == '"') i++; else break; }
                continue;
            }
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            if (c == close && depth == 0) return i;
        }
        p.I = p.S.Length;
        throw PackErr(p);
    }

    static char CloseOf(char open) => open == '(' ? ')' : ']';

    /// <summary>Group modifiers after the matching close bracket (p stays at the open bracket).</summary>
    PackType GroupMods(FmtPos p, PackGroup g)
    {
        var gt = new PackType { Big = g.Big, Tilde = g.Tilde, Pct = g.Pct };
        var open = p.Peek();
        ParseMods(new FmtPos(p.S) { I = GroupEnd(p, p.I + 1, CloseOf(open)) + 1 }, gt);
        return gt;
    }

    static PackGroup ChildGroup(FmtPos p, PackGroup g, PackType gt, char open, PackIo io) => new()
    {
        Parent = g, Close = CloseOf(open), Big = gt.Big, Tilde = gt.Tilde, Pct = gt.Pct,
        Start = p.I, StreamOfs = io.Pos, NumIters = gt.Count, UpTo = gt.UpTo,
    };

    static int Align(PackType t, PackGroup g, PackIo io, int dir)
    {
        if (t.Count <= 1) return 0;
        var ofs = (int)((io.Pos - g.RootOfs) % t.Count);
        return ofs == 0 ? 0 : dir > 0 ? t.Count - ofs : -ofs;
    }

    // ── packing ───────────────────────────────────────────────────────────
    /// <summary>Packs the arguments by the format; the stream position afterwards gives the length.</summary>
    void Pack(PackIo io, string fmt, List<Val> args)
    {
        var p = new FmtPos(fmt);
        var a = new PackArgs(args);
        PackGroupRun(p, a, new PackGroup { StreamOfs = io.Pos }, io, false);
        if (p.More()) throw PackErr(p);
        if (a.More) throw Fatal($"packBytes: more arguments than the format \"{fmt}\" uses");
    }

    void PackGroupRun(FmtPos p, PackArgs main, PackGroup g, PackIo io, bool listPerIter)
    {
        var args = main;
        var more = main.More;
        if (listPerIter) { args = ListArgs(main.Get()); main.Next(); }
        if ((g.NumIters == IterStar || g.UpTo) && !more)
        {
            p.I = GroupEnd(p, g.Start, g.Close);
            g.CurIter = 0;
            return;
        }
        while (p.More())
        {
            var c = p.Peek();
            if (c is '(' or '[') PackSubgroup(p, args, g, io, null);
            else if (c == g.Close)
            {
                more = listPerIter ? main.More : args.More;
                if ((g.NumIters == IterStar ? !more : g.CurIter >= g.NumIters) || (g.UpTo && !more))
                {
                    if (g.UpTo) { var drain = listPerIter ? main : args; while (drain.More) drain.Next(); }
                    return;
                }
                if (listPerIter) { args = ListArgs(main.Get()); main.Next(); }
                g.CurIter++;
                g.StreamOfs = io.Pos;
                p.I = g.Start;
            }
            else
            {
                var t = ParseType(p, g);
                if (p.Peek() != '/') { PackItem(g, args, t, null, io); continue; }
                p.Inc();
                if (p.Peek() is '(' or '[') PackSubgroup(p, args, g, io, t);
                else PackItem(g, args, ParseType(p, g), t, io);
            }
        }
    }

    void PackSubgroup(FmtPos p, PackArgs args, PackGroup g, PackIo io, PackType? prefix)
    {
        var gt = GroupMods(p, g);
        var open = p.Next();
        var child = ChildGroup(p, g, gt, open, io);
        var childArgs = args;
        var perIter = false;
        if (open == '[')
        {
            if (gt.Bang) perIter = true;
            else { childArgs = ListArgs(args.Get()); args.Next(); }
        }
        long prefixPos = 0;
        if (prefix is not null)
        {
            if (prefix.Code == 'k' || (IsStringCode(prefix.Code) && prefix.Count == IterStar)) throw Fatal("packBytes: a group count needs a fixed-size type");
            prefixPos = io.Pos;
            PackOne(g, new PackArgs([Val.Int(0)]), prefix, null, io);   // placeholder, patched below
            child.NumIters = IterStar;
        }
        PackGroupRun(p, childArgs, child, io, perIter);
        if (p.Next() != child.Close) { p.I = Math.Max(0, p.I - 1); throw PackErr(p); }
        if (prefix is not null)
        {
            var end = io.Pos;
            io.SeekTo(prefixPos);
            PackOne(g, new PackArgs([Val.Int(child.CurIter)]), prefix, null, io);
            io.SeekTo(end);
        }
        ParseMods(p, gt);
    }

    void PackItem(PackGroup g, PackArgs args, PackType t, PackType? prefix, PackIo io)
    {
        var count = prefix is not null ? IterStar : t.Count;
        if (!ConsumesArg(t.Code))
        {
            // literals and positioning use no argument: a count repeats a literal, '*' would loop forever
            for (var i = t.Code is '"' or '{' && count > 1 ? count : 1; i > 0; i--) PackOne(g, args, t, null, io);
            return;
        }
        if (Seq(args.Get()) is { } list)   // a list argument supplies the repetitions
        {
            var la = new PackArgs(list);
            args.Next();
            if (prefix is not null) PackOne(g, new PackArgs([Val.Int(list.Count)]), prefix, null, io);
            var iters = count == IterStar ? list.Count : count < 1 ? 1 : count;
            if (t.UpTo && iters > list.Count) iters = list.Count;
            for (var i = 0; i < iters; i++) PackOne(g, la, t, null, io);
        }
        else if (!IsStringCode(t.Code) && (count == IterStar || count > 1))
        {
            if (prefix is not null) PackOne(g, new PackArgs([Val.Int(args.Rem)]), prefix, null, io);
            for (var n = 0; count == IterStar ? args.More : n < count; n++)
            {
                if (t.UpTo && !args.More) break;
                PackOne(g, args, t, null, io);
            }
            if (t.UpTo) while (args.More) args.Next();
        }
        else PackOne(g, args, t, prefix, io);
    }

    void PackOne(PackGroup g, PackArgs args, PackType t, PackType? prefix, PackIo io)
    {
        switch (t.Code)
        {
            case 'x': io.Write(new byte[t.Bang ? Align(t, g, io, 1) : t.GetCount]); return;
            case 'X': io.Seek(t.Bang ? Align(t, g, io, -1) : -t.GetCount); return;
            case '"': io.Write(t.Lit.Select(ch => ch <= 255 ? (byte)ch : throw Fatal("numeric overflow: literal character above 255")).ToArray()); return;
            case '{': io.Write(HexBytes(t.Lit)); return;
            case '@':
                if (!t.Qu)   // fill with NUL bytes up to the position, or back up to it
                {
                    var l = (t.Bang ? g.RootOfs : g.StreamOfs) + t.GetCount - io.Pos;
                    if (l > 0) io.Write(new byte[l]); else io.Seek(l);
                }
                return;
        }
        var val = args.Get();
        args.Next();
        if (IsStringCode(t.Code)) { PackString(g, t, prefix, val, io); return; }
        Span<byte> b = stackalloc byte[8];
        int len;
        switch (t.Code)
        {
            case 'c': b[0] = (byte)IntVal(val, -128, 127, t.Pct, 0xFF); len = 1; break;
            case 'C': b[0] = (byte)IntVal(val, 0, 255, t.Pct, 0xFF); len = 1; break;
            case 's': BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)IntVal(val, short.MinValue, short.MaxValue, t.Pct, 0xFFFF)); len = 2; break;
            case 'S': BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)IntVal(val, 0, ushort.MaxValue, t.Pct, 0xFFFF)); len = 2; break;
            case 'l': BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)IntVal(val, int.MinValue, int.MaxValue, t.Pct, 0xFFFFFFFF)); len = 4; break;
            case 'L':
            {
                uint u;
                if (Get(val) is T3BigObj || Str(val) is not null)   // values above int.MaxValue come as BigNumber or string
                {
                    var d = Math.Truncate(BigOf(ToNumber(val, 10)));
                    u = d is >= 0 and <= uint.MaxValue ? (uint)d : t.Pct ? (uint)(long)(d % 4294967296m) : throw Fatal("numeric overflow");
                }
                else u = (uint)IntVal(val, 0, int.MaxValue, t.Pct, 0xFFFFFFFF);
                BinaryPrimitives.WriteUInt32LittleEndian(b, u);
                len = 4;
                break;
            }
            case 'q' or 'Q':
            {
                ulong q;
                if (val.T == T3Type.Int)
                    q = t.Code == 'q' ? (ulong)(long)val.N : val.N >= 0 || t.Pct ? (uint)val.N : throw Fatal("numeric overflow");
                else if (val.T == T3Type.Nil) q = 0;
                else
                {
                    var d = Math.Truncate(BigOf(ToNumber(val, 10)));
                    var fits = t.Code == 'q' ? d is >= long.MinValue and <= long.MaxValue : d is >= 0 and <= ulong.MaxValue;
                    if (fits) q = t.Code == 'q' ? (ulong)(long)d : (ulong)d;
                    else if (!t.Pct) throw Fatal("numeric overflow");
                    else { var w = d % 18446744073709551616m; q = (ulong)(w < 0 ? w + 18446744073709551616m : w); }
                }
                BinaryPrimitives.WriteUInt64LittleEndian(b, q);
                len = 8;
                break;
            }
            case 'k': io.Write(Ber(val, t.Pct)); return;
            case 'f' or 'd':
            {
                len = t.Code == 'f' ? 4 : 8;
                if (val.T == T3Type.Nil) { b[..len].Clear(); break; }
                var dv = (double)BigOf(ToNumber(val, 10));
                if (len == 4)
                {
                    var f = (float)dv;
                    if (float.IsInfinity(f) && !t.Pct) throw Fatal("numeric overflow");
                    BinaryPrimitives.WriteSingleLittleEndian(b, f);
                }
                else BinaryPrimitives.WriteDoubleLittleEndian(b, dv);
                break;
            }
            default: throw Fatal($"packBytes: type {t.Code}");
        }
        if (t.Big && len > 1) b[..len].Reverse();
        io.Write(b[..len]);
    }

    /// <summary>Integer for a fixed-size field: nil = 0, BigNumbers and strings rounded; out of range is an error unless '%' (then masked).</summary>
    long IntVal(Val v, long min, long max, bool pct, long mask)
    {
        long l;
        if (v.T == T3Type.Nil) l = 0;
        else if (v.T == T3Type.Int) l = v.N;
        else
        {
            var d = Math.Round(BigOf(ToNumber(v, 10)), MidpointRounding.AwayFromZero);
            l = d is >= long.MinValue and <= long.MaxValue ? (long)d : pct ? (long)(d % 4294967296m) : throw Fatal("numeric overflow");
        }
        if (pct) return l & mask;
        return l < min || l > max ? throw Fatal("numeric overflow") : l;
    }

    /// <summary>BER compressed unsigned integer: base-128 digits, most significant first, high bit set on all but the last.</summary>
    byte[] Ber(Val v, bool pct)
    {
        if (v.T == T3Type.Nil) return [0];
        var d = v.T == T3Type.Int ? v.N : Math.Truncate(BigOf(ToNumber(v, 10)));
        if (d < 0) d = pct ? -d : throw Fatal("numeric overflow");
        var digits = new List<byte>();
        do { digits.Insert(0, (byte)(d % 128)); d = Math.Truncate(d / 128); } while (d > 0);
        for (var i = 0; i < digits.Count - 1; i++) digits[i] |= 0x80;
        return [.. digits];
    }

    static byte[] HexBytes(string hex)
    {
        var r = new byte[(hex.Length + 1) / 2];
        for (var i = 0; i < hex.Length; i++) r[i / 2] |= (byte)(Convert.ToInt32(hex[i].ToString(), 16) << (i % 2 == 0 ? 4 : 0));
        return r;
    }

    void PackString(PackGroup g, PackType t, PackType? prefix, Val val, PackIo io)
    {
        // source characters: a ByteArray's bytes as Latin-1, else the text's code points
        var chars = Get(val) is T3ByteObj src ? src.B.Select(x => (int)x).ToArray() : ToText(val).EnumerateRunes().Select(r => r.Value).ToArray();
        var n = chars.Length;
        if (prefix is not null)   // prefix count = the source length in the field's units
        {
            var arrayLen = t.Code switch
            {
                'w' or 'W' => t.InBytes ? 2 * n : n,
                'h' or 'H' => t.InBytes ? (n + 1) / 2 : n,
                'u' or 'U' => chars.Sum(ch => ch < 0x80 ? 1 : ch < 0x800 ? 2 : ch < 0x10000 ? 3 : 4),
                _ => n,
            };
            PackOne(g, new PackArgs([Val.Int(arrayLen)]), prefix, null, io);
        }
        var limit = prefix is not null || t.Count == IterStar || (t.Count == IterNone && t.NullTerm) ? -1
            : t.InBytes ? t.GetCount
            : t.Code switch { 'w' or 'W' => t.GetCount * 2, 'h' or 'H' => (t.GetCount + 1) / 2, _ => t.GetCount };
        var outB = new List<byte>();
        if (t.Code is 'h' or 'H')
        {
            var nib = chars.Select(ch => ch < 128 && char.IsAsciiHexDigit((char)ch) ? Convert.ToInt32(((char)ch).ToString(), 16) : 0).ToList();
            if (limit >= 0 && nib.Count > limit * 2) nib.RemoveRange(limit * 2, nib.Count - limit * 2);
            for (var i = 0; i < nib.Count; i += 2)
            {
                int first = nib[i], second = i + 1 < nib.Count ? nib[i + 1] : 0;
                outB.Add((byte)(t.Code == 'H' ? first << 4 | second : second << 4 | first));
            }
        }
        else
        {
            Span<byte> u8 = stackalloc byte[4];
            foreach (var ch in chars)
            {
                byte[] piece = t.Code switch
                {
                    'a' or 'A' => [(byte)(ch <= 255 ? ch : t.Pct ? ch & 0xFF : '?')],
                    'b' => [ch <= 255 ? (byte)ch : t.Pct ? (byte)(ch & 0xFF) : throw Fatal("numeric overflow")],
                    'u' or 'U' => u8[..new Rune(ch).EncodeToUtf8(u8)].ToArray(),
                    _ => t.Big ? [(byte)(ch >> 8), (byte)ch] : [(byte)ch, (byte)(ch >> 8)],   // w / W: UCS-2
                };
                if (limit >= 0 && outB.Count + piece.Length > limit) break;
                outB.AddRange(piece);
            }
        }
        if (limit >= 0 && outB.Count < limit && !t.UpTo)   // space padding for A U W, NUL for the others
        {
            var pad = (byte)(t.Code is 'A' or 'U' or 'W' ? ' ' : 0);
            for (var i = outB.Count; i < limit; i++)
                outB.Add(t.Code is 'w' or 'W' && (i % 2 == 0) == t.Big ? (byte)0 : pad);   // UCS-2: the pad character's high byte is 0
        }
        if (t.NullTerm) { outB.Add(0); if (t.Code is 'w' or 'W') outB.Add(0); }
        io.Write(outB.ToArray());
    }

    // ── unpacking ─────────────────────────────────────────────────────────
    Val Unpack(PackIo io, string fmt)
    {
        var p = new FmtPos(fmt);
        var root = new List<object>();
        UnpackGroupRun(p, root, new PackGroup { StreamOfs = io.Pos }, io, false);
        if (p.More()) throw PackErr(p);
        return ToPackList(root);
    }

    Val ToPackList(List<object> l) => NewList([.. l.Select(o => o is List<object> s ? ToPackList(s) : (Val)o)]);

    void UnpackGroupRun(FmtPos p, List<object> parent, PackGroup g, PackIo io, bool listPerIter)
    {
        if (g.NumIters == 0 || ((g.NumIters == IterStar || g.UpTo) && io.Pos >= io.Size)) { p.I = GroupEnd(p, g.Start, g.Close); return; }
        var lst = parent;
        if (listPerIter) parent.Add(lst = []);
        while (p.More())
        {
            var c = p.Peek();
            if (c is '(' or '[') UnpackSubgroup(p, lst, g, io, null);
            else if (c == g.Close)
            {
                g.CurIter++;
                if (g.NumIters == IterStar ? io.Pos >= io.Size : g.CurIter > g.NumIters) return;
                if (g.UpTo && io.Pos >= io.Size) return;
                p.I = g.Start;
                g.StreamOfs = io.Pos;
                if (listPerIter) parent.Add(lst = []);
            }
            else if (c == '/')   // the value unpacked last is the count for the next item or group
            {
                if (lst.Count == 0 || lst[^1] is not Val cv) throw PackErr(p);
                lst.RemoveAt(lst.Count - 1);
                var cnt = ToInteger(cv, 10).N;
                p.Inc();
                if (p.Peek() is '(' or '[') UnpackSubgroup(p, lst, g, io, cnt);
                else UnpackIterItem(p, lst, g, io, cnt);
            }
            else UnpackIterItem(p, lst, g, io, null);
        }
    }

    void UnpackSubgroup(FmtPos p, List<object> lst, PackGroup g, PackIo io, int? prefix)
    {
        var gt = GroupMods(p, g);
        var open = p.Next();
        var child = ChildGroup(p, g, gt, open, io);
        if (prefix is { } n) child.NumIters = n;
        if (open == '[' && !gt.Bang) { List<object> sub = []; lst.Add(sub); UnpackGroupRun(p, sub, child, io, false); }
        else UnpackGroupRun(p, lst, child, io, open == '[');
        if (p.Next() != child.Close) { p.I = Math.Max(0, p.I - 1); throw PackErr(p); }
        ParseMods(p, gt);
    }

    void UnpackIterItem(FmtPos p, List<object> lst, PackGroup g, PackIo io, int? prefix)
    {
        var t = ParseType(p, g);
        switch (t.Code)
        {
            case 'x': io.Seek(t.Bang ? Align(t, g, io, 1) : t.GetCount); return;
            case 'X': io.Seek(t.Bang ? Align(t, g, io, -1) : -t.GetCount); return;
            case '"': io.Seek((long)t.Lit.Length * t.GetCount); return;
            case '{': io.Seek((long)HexBytes(t.Lit).Length * t.GetCount); return;
            case '@':
                if (t.Qu) lst.Add(Val.Int((int)(io.Pos - (t.Bang ? g.RootOfs : g.StreamOfs))));
                else io.SeekTo((t.Bang ? g.RootOfs : g.StreamOfs) + t.GetCount);
                return;
        }
        if (prefix is { } n) t.Count = n;
        if (IsStringCode(t.Code)) lst.Add(UnpackItem(t, io));   // for strings the count is the field length
        else if (t.Count == IterStar) while (io.Pos < io.Size) lst.Add(UnpackItem(t, io));
        else for (var i = 0; i < t.GetCount && (!t.UpTo || io.Pos < io.Size); i++) lst.Add(UnpackItem(t, io));
    }

    static long BytesToCount(char code, long bytes) => code switch { 'w' or 'W' => (bytes + 1) / 2, 'h' or 'H' => bytes * 2, _ => bytes };

    Val UnpackItem(PackType t, PackIo io)
    {
        if (IsStringCode(t.Code))
        {
            if (t.NullTerm && t.Count <= 0) return NewStr(ReadToNull(t, io));
            var count = t.InBytes ? BytesToCount(t.Code, t.GetCount) : t.GetCount;
            if (count == 0) return NewStr("");
            if (t.Count == IterStar || t.UpTo)
            {
                var rest = BytesToCount(t.Code, io.Size - io.Pos);
                count = t.Count == IterStar ? rest : Math.Min(count, rest);
            }
            Val v;
            if (t.Code == 'b') v = NewObj(new T3ByteObj(io.Read(count)));   // a ByteArray, padding kept
            else
            {
                var s = t.Code switch
                {
                    'a' or 'A' => Encoding.Latin1.GetString(io.Read(count)),
                    'u' or 'U' => Encoding.UTF8.GetString(io.Read(count)),
                    'w' or 'W' => (t.Big ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(io.Read(count * 2)),
                    _ => HexString(io.Read((count + 1) / 2), (int)count, t.Code == 'H'),
                };
                v = NewStr(s.TrimEnd(t.Code is 'A' or 'U' or 'W' ? ' ' : '\0'));
            }
            if (t.NullTerm)
            {
                ReadPackChar(t, io);   // the terminator after the fixed-width field
                if (Str(v) is { } str && str.IndexOf('\0') is var z and >= 0) v = NewStr(str[..z]);
            }
            return v;
        }
        byte[] Num(int len) { var b = io.Read(len); if (t.Big && len > 1) Array.Reverse(b); return b; }
        switch (t.Code)
        {
            case 'c': return Val.Int((sbyte)Num(1)[0]);
            case 'C': return Val.Int(Num(1)[0]);
            case 's': return Val.Int(BinaryPrimitives.ReadInt16LittleEndian(Num(2)));
            case 'S': return Val.Int(BinaryPrimitives.ReadUInt16LittleEndian(Num(2)));
            case 'l': return Val.Int(BinaryPrimitives.ReadInt32LittleEndian(Num(4)));
            case 'L': { var u = BinaryPrimitives.ReadUInt32LittleEndian(Num(4)); return t.Tilde && u <= int.MaxValue ? Val.Int((int)u) : NewBig(u); }
            case 'q': { var q = BinaryPrimitives.ReadInt64LittleEndian(Num(8)); return t.Tilde && q is >= int.MinValue and <= int.MaxValue ? Val.Int((int)q) : NewBig(q); }
            case 'Q': { var q = BinaryPrimitives.ReadUInt64LittleEndian(Num(8)); return t.Tilde && q <= int.MaxValue ? Val.Int((int)q) : NewBig(q); }
            case 'k':
            {
                decimal d = 0;
                for (var i = 0; ; i++)
                {
                    if (i >= 256) throw Fatal("numeric overflow");
                    var b = io.Read(1)[0];
                    d = d * 128 + (b & 0x7F);
                    if ((b & 0x80) == 0) break;
                }
                return d <= int.MaxValue ? Val.Int((int)d) : NewBig(d);
            }
            case 'f': return FloatBig(BinaryPrimitives.ReadSingleLittleEndian(Num(4)));
            case 'd': return FloatBig(BinaryPrimitives.ReadDoubleLittleEndian(Num(8)));
            default: throw Fatal($"unpackBytes: type {t.Code}");
        }
    }

    Val FloatBig(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) throw Fatal("BigNumber NaN/infinity not supported");
        try { return NewBig((decimal)v); }
        catch (OverflowException) { throw Fatal("numeric overflow"); }
    }

    static string HexString(byte[] b, int count, bool highFirst)
    {
        var sb = new StringBuilder(count);
        for (var i = 0; i < count; i++)
            sb.Append("0123456789ABCDEF"[(i % 2 == 0) == highFirst ? b[i / 2] >> 4 : b[i / 2] & 0xF]);
        return sb.ToString();
    }

    /// <summary>One character in the field's encoding (null-terminated fields): byte, UTF-8 sequence or UCS-2 unit; returns the code point.</summary>
    int ReadPackChar(PackType t, PackIo io)
    {
        if (t.Code is 'w' or 'W') { var w = io.Read(2); return t.Big ? w[0] << 8 | w[1] : w[1] << 8 | w[0]; }
        var b = io.Read(1)[0];
        if (t.Code is not ('u' or 'U') || b < 0x80) return b;
        var s = Encoding.UTF8.GetString([b, .. io.Read(b >= 0xF0 ? 3 : b >= 0xE0 ? 2 : 1)]);
        return s.Length > 0 ? char.ConvertToUtf32(s, 0) : 0;
    }

    string ReadToNull(PackType t, PackIo io)
    {
        var sb = new StringBuilder();
        for (int c; (c = ReadPackChar(t, io)) != 0;) sb.Append(char.ConvertFromUtf32(c));
        return sb.ToString();
    }
}
