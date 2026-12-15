using System.Text;

namespace Skald.Tads;

/// <summary>Dictionary: word -> (object, vocabulary property) entries, matched through the comparator.</summary>
public sealed class T3DictObj : T3Obj
{
    public Val Comparator = Val.Nil;
    public readonly Dictionary<string, List<(int Obj, ushort Prop)>> Words = new(StringComparer.Ordinal);

    // words by first character as the StringComparator compares it; Mapped = the first character has a mapping (always checked).
    // Words are only ever added, so the index is rebuilt when the count or the comparator changed.
    Dictionary<char, List<string>>? _index;
    int _indexed = -1;
    T3StrCompObj? _indexCmp;
    const char Mapped = '￿';

    static char Key(T3StrCompObj sc, char c) => sc.CaseSensitive ? c : char.ToLowerInvariant(c);

    /// <summary>Dictionary words that can match input starting with <paramref name="first"/> under <paramref name="sc"/>.</summary>
    internal IEnumerable<string> Candidates(T3StrCompObj sc, char first)
    {
        if (_index is null || _indexed != Words.Count || !ReferenceEquals(_indexCmp, sc))
        {
            _index = [];
            foreach (var w in Words.Keys)
            {
                if (w.Length == 0) continue;   // matches only empty input
                var k = sc.Map.ContainsKey(w[0]) ? Mapped : Key(sc, w[0]);
                (_index.TryGetValue(k, out var l) ? l : _index[k] = []).Add(w);
            }
            (_indexed, _indexCmp) = (Words.Count, sc);
        }
        return (_index.GetValueOrDefault(Key(sc, first)) ?? []).Concat(_index.GetValueOrDefault(Mapped) ?? []);
    }
}

/// <summary>StringComparator: truncation length, case sensitivity, equivalence mappings (dictionary char -> input text).</summary>
public sealed class T3StrCompObj(int trunc, bool caseSensitive, Dictionary<char, (string Value, int Uc, int Lc)> map) : T3Obj
{
    public readonly int Trunc = trunc;
    public readonly bool CaseSensitive = caseSensitive;
    public readonly Dictionary<char, (string Value, int Uc, int Lc)> Map = map;

    /// <summary>matchValues(input, dict): 0 = no match, else StrCompMatch 1 | CaseFold 2 | Trunc 4 | mapping flags.</summary>
    public int Match(string s, string d)
    {
        int i = 0, flags = 1;
        foreach (var dc in d)
        {
            if (i >= s.Length) return Trunc > 0 && s.Length >= Trunc ? flags | 4 : 0;
            var ic = s[i];
            if (ic == dc) { i++; continue; }
            if (!CaseSensitive && char.ToLowerInvariant(ic) == char.ToLowerInvariant(dc)) { flags |= 2; i++; continue; }
            if (Map.TryGetValue(dc, out var m) && i + m.Value.Length <= s.Length && string.Compare(s, i, m.Value, 0, m.Value.Length,
                    CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) == 0)
            {
                flags |= char.IsUpper(ic) ? m.Uc : m.Lc;
                i += m.Value.Length;
                continue;
            }
            return 0;
        }
        return i == s.Length ? flags : 0;
    }
}

/// <summary>GrammarProd: alternatives of token slots; parseTokens builds match trees.</summary>
public sealed class T3GramObj : T3Obj { public readonly List<T3GramAlt> Alts = []; }

/// <summary>Token slot: type 1 production, 2 part of speech, 3 literal, 4 token type enum, 5 star, 6 several parts of speech.</summary>
public sealed record T3GramTok(ushort Prop, int Type, int Prod = 0, ushort[]? Speech = null, string Lit = "", int Enum = 0);
public sealed record T3GramAlt(int Score, int Badness, int Proc, T3GramTok[] Toks);

public sealed partial class T3Vm
{
    // ── image formats ─────────────────────────────────────────────────────
    /// <summary>Dictionary: UINT4 comparator, UINT2 entries; entry = UBYTE len, key XOR 0xBD, UINT2 n, n x (UINT4 obj, UINT2 prop).</summary>
    static T3DictObj LoadDict(byte[] d)
    {
        var o = new T3DictObj();
        var cmp = I4(d, 0);
        if (cmp != 0) o.Comparator = Val.Obj(cmp);
        int n = U2(d, 4), p = 6;
        for (var e = 0; e < n; e++)
        {
            int len = d[p++];
            var key = new byte[len];
            for (var k = 0; k < len; k++) key[k] = (byte)(d[p + k] ^ 0xBD);
            p += len;
            var word = Encoding.UTF8.GetString(key);
            int subs = U2(d, p); p += 2;
            var list = o.Words.TryGetValue(word, out var l) ? l : o.Words[word] = [];
            for (var s = 0; s < subs; s++, p += 6) list.Add((I4(d, p), (ushort)U2(d, p + 4)));
        }
        return o;
    }

    /// <summary>StringComparator: UINT2 trunc, UINT2 flags (1 = case sensitive), UINT2 count, UINT2 total chars, then mappings
    /// (UINT2 dictionary char, UBYTE n, UINT4 upper-case flags, UINT4 lower-case flags, n x UINT2 input chars).</summary>
    static T3StrCompObj LoadStrComp(byte[] d)
    {
        int n = U2(d, 4), p = 8;
        var map = new Dictionary<char, (string, int, int)>();
        for (var i = 0; i < n; i++)
        {
            var refc = (char)U2(d, p); int cnt = d[p + 2]; int uc = I4(d, p + 3), lc = I4(d, p + 7);
            p += 11;
            var v = new StringBuilder();
            for (var k = 0; k < cnt; k++, p += 2) v.Append((char)U2(d, p));
            map[refc] = (v.ToString(), uc, lc);
        }
        return new T3StrCompObj(U2(d, 0), (U2(d, 2) & 1) != 0, map);
    }

    /// <summary>GrammarProd: UINT2 alts; alt = INT2 score, INT2 badness, UINT4 processor, UINT2 tokens; token = UINT2 prop, BYTE type, data.</summary>
    static T3GramObj LoadGram(byte[] d)
    {
        var g = new T3GramObj();
        int n = U2(d, 0), p = 2;
        for (var a = 0; a < n; a++)
        {
            int score = (short)U2(d, p), bad = (short)U2(d, p + 2), proc = I4(d, p + 4), nt = U2(d, p + 8);
            p += 10;
            var toks = new T3GramTok[nt];
            for (var t = 0; t < nt; t++)
            {
                var prop = (ushort)U2(d, p); int type = d[p + 2]; p += 3;
                switch (type)
                {
                    case 1: toks[t] = new(prop, 1, Prod: I4(d, p)); p += 4; break;
                    case 2: toks[t] = new(prop, 2, Speech: [(ushort)U2(d, p)]); p += 2; break;
                    case 3: { int len = U2(d, p); toks[t] = new(prop, 3, Lit: Encoding.UTF8.GetString(d, p + 2, len)); p += 2 + len; break; }
                    case 4: toks[t] = new(prop, 4, Enum: I4(d, p)); p += 4; break;
                    case 5: toks[t] = new(prop, 5); break;
                    case 6:
                    {
                        int c = U2(d, p); p += 2;
                        var sp = new ushort[c];
                        for (var k = 0; k < c; k++, p += 2) sp[k] = (ushort)U2(d, p);
                        toks[t] = new(prop, 6, Speech: sp);
                        break;
                    }
                    default: throw new FormatException($"grammar token type {type}");
                }
            }
            g.Alts.Add(new T3GramAlt(score, bad, proc, toks));
        }
        return g;
    }

    // ── comparator and lookup ─────────────────────────────────────────────
    static bool IsMatch(Val r) => r.IsTrue && r is not { T: T3Type.Int, N: 0 };

    /// <summary>Comparator result for input word vs dictionary word: nil/0 = no match.</summary>
    Val MatchWord(T3DictObj dict, string input, string word)
    {
        if (dict.Comparator.T == T3Type.Nil) return Val.Int(input == word ? 1 : 0);
        if (Get(dict.Comparator) is T3StrCompObj sc) return Val.Int(sc.Match(input, word));
        Push(NewStr(word)); Push(NewStr(input));
        return Nested(() => CallProp(dict.Comparator, SymProp("IfcComparator.matchValues"), 2, ret: -1));
    }

    /// <summary>All dictionary entries matching the input word, with the comparator result.</summary>
    List<(int Obj, ushort Prop, Val Result, string Word)> DictLookup(T3DictObj dict, string input)
    {
        var res = new List<(int, ushort, Val, string)>();
        if (dict.Comparator.T == T3Type.Nil)
        {
            if (dict.Words.TryGetValue(input, out var exact)) foreach (var e in exact) res.Add((e.Obj, e.Prop, Val.Int(1), input));
            return res;
        }
        // a StringComparator: only the words of the input's first character (and those starting with a mapped character);
        // a comparator object of the game compares in its own way: all words
        var words = Get(dict.Comparator) is T3StrCompObj sc && input.Length > 0 ? dict.Candidates(sc, input[0]) : dict.Words.Keys;
        foreach (var word in words)
        {
            var r = MatchWord(dict, input, word);
            if (IsMatch(r)) foreach (var e in dict.Words[word]) res.Add((e.Obj, e.Prop, r, word));
        }
        return res;
    }

    Val? StrCompMethod(int ix, T3StrCompObj sc) => ix switch
    {
        0 => Val.Int(StableHash(sc.CaseSensitive ? ToText(NArg(0)) : ToText(NArg(0)).ToLowerInvariant(), sc.Trunc)),   // calcHash
        1 => Val.Int(sc.Match(ToText(NArg(0)), ToText(NArg(1)))),   // matchValues(input, dict)
        _ => null,
    };

    static int StableHash(string s, int trunc)
    {
        var h = 0;
        foreach (var c in trunc > 0 && s.Length > trunc ? s[..trunc] : s) h = h * 31 + c;
        return h & 0x7FFFFFFF;
    }

    Val? DictMethod(int ix, T3DictObj dict, int argc)
    {
        switch (ix)
        {
            case 0: dict.Comparator = NArg(0); return Val.Nil;   // setComparator
            case 1:   // findWord(str, prop?) -> [obj, result, obj, result, ...]
            {
                var prop = argc > 1 && NArg(1).T == T3Type.Prop ? (ushort)NArg(1).N : (ushort)0;
                var l = new List<Val>();
                foreach (var e in DictLookup(dict, ToText(NArg(0))))
                    if (prop == 0 || e.Prop == prop) { l.Add(Val.Obj(e.Obj)); l.Add(e.Result); }
                return NewList(l);
            }
            case 2:   // addWord(obj, str, prop); str may be a list of words
                foreach (var w in Seq(NArg(1)) ?? [NArg(1)])
                {
                    var word = ToText(w);
                    var list = dict.Words.TryGetValue(word, out var l) ? l : dict.Words[word] = [];
                    var entry = (NArg(0).N, (ushort)NArg(2).N);
                    if (!list.Contains(entry)) list.Add(entry);
                }
                return Val.Nil;
            case 3:   // removeWord(obj, str, prop)
                foreach (var w in Seq(NArg(1)) ?? [NArg(1)])
                    if (dict.Words.TryGetValue(ToText(w), out var l)) l.Remove((NArg(0).N, (ushort)NArg(2).N));
                return Val.Nil;
            case 4:   // isWordDefined(str, filter?)
            {
                var f = argc > 1 ? NArg(1) : Val.Nil;
                foreach (var e in DictLookup(dict, ToText(NArg(0))))
                    if (f.T == T3Type.Nil || CallFn(f, e.Result).IsTrue) return Val.True;
                return Val.Nil;
            }
            case 5:   // forEachWord(func(obj, str, prop))
            {
                var f = NArg(0);
                foreach (var (word, list) in dict.Words.ToList())
                    foreach (var e in list.ToList()) CallFn(f, Val.Obj(e.Obj), NewStr(word), new Val(T3Type.Prop, e.Prop));
                return Val.Nil;
            }
            case 6:   // correctSpelling(str, maxDist) -> [[word, dist, repl], ...]
            {
                var s = ToText(NArg(0)).ToLowerInvariant(); var max = IntOf(NArg(1));
                var l = new List<Val>();
                foreach (var (word, list) in dict.Words)
                    if (list.Count > 0 && Math.Abs(word.Length - s.Length) <= max && EditDistance(s, word.ToLowerInvariant()) is var (dist, repl) && dist <= max)
                        l.Add(NewList([NewStr(word), Val.Int(dist), Val.Int(repl)]));
                return NewList(l);
            }
            default: return null;
        }
    }

    /// <summary>Damerau-Levenshtein distance (insert, delete, replace, transpose) and the replacements on that path.</summary>
    static (int Dist, int Repl) EditDistance(string a, string b)
    {
        var d = new (int D, int R)[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = (i, 0);
        for (var j = 0; j <= b.Length; j++) d[0, j] = (j, 0);
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                (int D, int R) best = a[i - 1] == b[j - 1] ? d[i - 1, j - 1] : (d[i - 1, j - 1].D + 1, d[i - 1, j - 1].R + 1);
                if (d[i - 1, j].D + 1 < best.D) best = (d[i - 1, j].D + 1, d[i - 1, j].R);
                if (d[i, j - 1].D + 1 < best.D) best = (d[i, j - 1].D + 1, d[i, j - 1].R);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1] && d[i - 2, j - 2].D + 1 < best.D)
                    best = (d[i - 2, j - 2].D + 1, d[i - 2, j - 2].R);
                d[i, j] = best;
            }
        return d[a.Length, b.Length];
    }

    // ── GrammarProd methods ───────────────────────────────────────────────
    Val? GramMethod(int ix, Val self, T3GramObj g, int argc) => ix switch
    {
        0 => ParseTokens(self.N),
        1 => GrammarInfo(g),
        2 => AddAlt(self, g, argc),
        3 => DeleteAlts(self, g, AltsMatching(g, NArg(0)), argc > 1 ? NArg(1) : Val.Nil),   // deleteAlt(id, dict?)
        4 => DeleteAlts(self, g, [.. Enumerable.Range(0, g.Alts.Count)], argc > 0 ? NArg(0) : Val.Nil),   // clearAlts(dict?)
        _ => null,
    };

    /// <summary>New instance of an exported class (constructor runs with the arguments); nil when the program does not export it.</summary>
    Val Construct(string sym, params Val[] args)
    {
        if (!_img.Symbols.TryGetValue(sym, out var s) || s.Type != (byte)T3Type.Obj) return Val.Nil;
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        Push(Val.Obj((int)s.Raw));
        New(_metaObject, args.Length + 1);
        return _r0;
    }

    /// <summary>getGrammarInfo: GrammarAltInfo(score, badness, matchObj, [GrammarAltTokInfo(prop, type, extra), ...]) per alternative.</summary>
    Val GrammarInfo(T3GramObj g) => NewList(g.Alts.Select(a => Construct("GrammarProd.GrammarAltInfo",
        Val.Int(a.Score), Val.Int(a.Badness), a.Proc != 0 ? Val.Obj(a.Proc) : Val.Nil,
        NewList(a.Toks.Select(t => Construct("GrammarProd.GrammarAltTokInfo",
            t.Prop != 0 ? new Val(T3Type.Prop, t.Prop) : Val.Nil, Val.Int(t.Type), t.Type switch
            {
                1 => Val.Obj(t.Prod),
                2 => new Val(T3Type.Prop, t.Speech![0]),
                3 => NewStr(t.Lit),
                4 => new Val(T3Type.Enum, t.Enum),
                6 => NewList(t.Speech!.Select(p => new Val(T3Type.Prop, p)).ToList()),
                _ => Val.Nil,
            })).ToList()))).ToList());

    /// <summary>deleteAlt id: index (1-based), grammarTag string of the match object, or match object class.</summary>
    List<int> AltsMatching(T3GramObj g, Val id)
    {
        if (id.T == T3Type.Int)
            return id.N >= 1 && id.N <= g.Alts.Count ? [id.N - 1] : throw Fatal("deleteAlt: index out of range");
        var tag = Str(id);
        var tagProp = SymProp("GrammarProd.grammarTag");
        if (tag is null && id.T != T3Type.Obj) throw Fatal($"deleteAlt: {Describe(id)}");
        bool Hit(int proc) => proc != 0 && (tag is not null
            ? tagProp != 0 && Str(Nested(() => CallProp(Val.Obj(proc), tagProp, 0, ret: -1))) == tag
            : proc == id.N || IsInstance(Val.Obj(proc), id.N));
        return [.. Enumerable.Range(0, g.Alts.Count).Where(i => Hit(g.Alts[i].Proc))];
    }

    /// <summary>Removes the alternatives at the given indices; with a dictionary also the literals no other alternative uses.</summary>
    Val DeleteAlts(Val self, T3GramObj g, List<int> idx, Val dict)
    {
        var dead = idx.Select(i => g.Alts[i]).ToList();
        for (var k = idx.Count - 1; k >= 0; k--) g.Alts.RemoveAt(idx[k]);
        if (Get(dict) is T3DictObj d && SymProp("GrammarProd.miscVocab") is var vocab and not 0)
            foreach (var lit in dead.SelectMany(a => a.Toks).Where(t => t.Type == 3).Select(t => t.Lit).Distinct())
                if (!g.Alts.Any(a => a.Toks.Any(t => t.Type == 3 && t.Lit == lit)) && d.Words.TryGetValue(lit, out var l))
                    l.Remove((self.N, vocab));
        foreach (var proc in dead.Select(a => a.Proc).Distinct()) SetAltProps(g, proc);
        return self;
    }

    /// <summary>matchObj.grammarAltProps = the "->" properties of this production's alternatives with that match object.</summary>
    void SetAltProps(T3GramObj g, int proc)
    {
        if (SymProp("GrammarProd.altProps") is var p and not 0 && Get(Val.Obj(proc)) is T3TadsObj o)
            o.Props[p] = NewList(g.Alts.Where(a => a.Proc == proc).SelectMany(a => a.Toks).Where(t => t.Prop != 0)
                .Select(t => t.Prop).Distinct().Select(x => new Val(T3Type.Prop, x)).ToList());
    }

    /// <summary>addAlt(rules, matchObj, dict?, symtab?): rules in 'grammar' statement syntax ('lit', production, part of speech,
    /// token type, &lt;pos pos&gt;, *, -&gt;prop, ( | ) groups, [badness n]); names resolve through symtab, else the image's exports.
    /// shortcut: score = number of tokens (the compiler's own scoring is not documented); change it if a game reads scores.</summary>
    Val AddAlt(Val self, T3GramObj g, int argc)
    {
        var src = Str(NArg(0)) ?? throw Fatal("addAlt: rule string required");
        var match = NArg(1);
        if (Get(match) is not T3TadsObj) throw Fatal("addAlt: match object required");
        var dict = argc > 2 ? Get(NArg(2)) as T3DictObj : null;
        var symtab = argc > 3 ? Get(NArg(3)) as T3TableObj : null;
        Val Resolve(string name) =>
            symtab is not null && symtab.Map.TryGetValue(name, out var e) ? e.Val
            : _img.Symbols.TryGetValue(name, out var s) ? new Val((T3Type)s.Type, (int)s.Raw)
            : throw Fatal($"addAlt: undefined symbol {name}");
        var vocab = SymProp("GrammarProd.miscVocab");
        foreach (var (toks, bad) in new GramRuleParser(src, Resolve, this).Parse())
        {
            g.Alts.Add(new T3GramAlt(toks.Count, bad, match.N, [.. toks]));
            if (dict is null || vocab == 0) continue;
            foreach (var t in toks.Where(t => t.Type == 3))
            {
                var list = dict.Words.TryGetValue(t.Lit, out var l) ? l : dict.Words[t.Lit] = [];
                if (!list.Contains((self.N, vocab))) list.Add((self.N, vocab));
            }
        }
        SetAltProps(g, match.N);
        return self;
    }

    /// <summary>Recursive-descent parser for addAlt rule strings; groups expand into all combinations.</summary>
    sealed class GramRuleParser(string src, Func<string, Val> resolve, T3Vm vm)
    {
        int _p;

        public List<(List<T3GramTok> Toks, int Bad)> Parse()
        {
            var r = Alts();
            if (Peek() is { } extra) throw vm.Fatal($"addAlt: unexpected '{extra}'");
            return r;
        }

        List<(List<T3GramTok> Toks, int Bad)> Alts()
        {
            var res = new List<(List<T3GramTok>, int)>();
            do res.AddRange(Seq()); while (Accept("|"));
            return res;
        }

        List<(List<T3GramTok> Toks, int Bad)> Seq()
        {
            List<(List<T3GramTok> Toks, int Bad)> cur = [([], 0)];
            while (Peek() is { } t && t != "|" && t != ")")
            {
                if (Accept("["))
                {
                    if (Next() != "badness") throw vm.Fatal("addAlt: [badness n] expected");
                    var n = int.Parse(Next() ?? "0", Inv);
                    Expect("]");
                    cur = [.. cur.Select(c => (c.Toks, Math.Max(c.Bad, n)))];
                }
                else if (Accept("("))
                {
                    var inner = Alts();
                    Expect(")");
                    cur = [.. cur.SelectMany(c => inner.Select(i => (new List<T3GramTok>([.. c.Toks, .. i.Toks]), Math.Max(c.Bad, i.Bad))))];
                }
                else
                {
                    var tok = Item();
                    if (Accept("->")) tok = tok with { Prop = PropOf(Next()) };
                    cur = [.. cur.Select(c => (new List<T3GramTok>([.. c.Toks, tok]), c.Bad))];
                }
            }
            return cur;
        }

        T3GramTok Item()
        {
            var t = Next() ?? throw vm.Fatal("addAlt: token expected");
            if (t == "*") return new(0, 5);
            if (t[0] is '\'' or '"') return new(0, 3, Lit: t[1..]);
            if (t == "<")
            {
                var props = new List<ushort>();
                while (!Accept(">")) props.Add(PropOf(Next()));
                return new(0, 6, Speech: [.. props]);
            }
            var v = resolve(t);
            return v.T switch
            {
                T3Type.Prop => new(0, 2, Speech: [(ushort)v.N]),
                T3Type.Enum => new(0, 4, Enum: v.N),
                T3Type.Obj when vm.Get(v) is T3GramObj => new(0, 1, Prod: v.N),
                _ => throw vm.Fatal($"addAlt: {t} is not a production, part of speech or token type"),
            };
        }

        ushort PropOf(string? name) => name is not null && resolve(name) is { T: T3Type.Prop } v ? (ushort)v.N
            : throw vm.Fatal($"addAlt: property expected, got {name}");

        void Expect(string s) { if (!Accept(s)) throw vm.Fatal($"addAlt: '{s}' expected"); }
        bool Accept(string s) { var save = _p; if (Next() == s) return true; _p = save; return false; }
        string? Peek() { var save = _p; var t = Next(); _p = save; return t; }

        /// <summary>Next token: quoted literal (returned with its opening quote, unescaped), name or number, "->", or one symbol.</summary>
        string? Next()
        {
            while (_p < src.Length && char.IsWhiteSpace(src[_p])) _p++;
            if (_p >= src.Length) return null;
            var c = src[_p];
            if (c is '\'' or '"')
            {
                var sb = new StringBuilder().Append(c);
                for (_p++; _p < src.Length && src[_p] != c; _p++) sb.Append(src[_p] == '\\' && _p + 1 < src.Length ? src[++_p] : src[_p]);
                _p++;
                return sb.ToString();
            }
            if (c == '-' && _p + 1 < src.Length && src[_p + 1] == '>') { _p += 2; return "->"; }
            if (char.IsLetterOrDigit(c) || c is '_' or '-')
            {
                var st = _p++;
                while (_p < src.Length && (char.IsLetterOrDigit(src[_p]) || src[_p] == '_')) _p++;
                return src[st.._p];
            }
            _p++;
            return c.ToString();
        }
    }

    // ── parseTokens ───────────────────────────────────────────────────────
    /// <summary>Match tree node: a production (processor object + children with their slot property) or one token.</summary>
    sealed record PNode(int Proc, List<(ushort Prop, PNode Node)>? Kids, int Pos, Val Result, bool Star);

    sealed class ParseCtx
    {
        public required List<Val> TokVals;              // token value (element 1 of each token)
        public required List<int> TokTypes;             // token type enum (element 2) or 0
        public required List<HashSet<ushort>> Speech;   // parts of speech of each token
        public required T3DictObj? Dict;
        public readonly Stack<PState> Work = [];        // states to continue; the newest first
        public readonly List<PState> Bad = [];          // states of alternatives with badness, put aside (newest first)
        public readonly List<(PNode Node, int End)> Success = [];   // complete matches, the newest first
        public readonly Dictionary<(string, int), Val> Lits = [];   // literal match result per token position
    }

    /// <summary>An alternative being matched: the slots matched so far and the state it reports to when complete.
    /// Each state owns its chain of enclosing states (copied when a production has more than one alternative).</summary>
    sealed class PState
    {
        public required T3GramAlt Alt;
        public required int Prod;
        public required (ushort Prop, PNode Node)[] Slots;
        public int AltPos, TokPos;
        public bool Star, HasCirc;
        public ushort SubProp;   // slot property of the sub-production being matched
        public PState? Enc;

        public PState Clone() => new()
        {
            Alt = Alt, Prod = Prod, Slots = ((ushort, PNode)[])Slots.Clone(), AltPos = AltPos, TokPos = TokPos,
            Star = Star, HasCirc = HasCirc, SubProp = SubProp, Enc = Enc?.Clone(),
        };
    }

    /// <summary>parseTokens(tokenList, dict): all ways the whole token list (or up to a '*') matches this production.
    /// Works like the reference, because adv3 picks among equally ranked readings by the order of this list: a stack of
    /// states (the newest first); alternatives with badness wait aside and are only continued, lowest badness first, when
    /// nothing else is left and nothing has matched yet.</summary>
    Val ParseTokens(int self)
    {
        var tokList = NArg(0);
        var dict = Get(NArg(1)) as T3DictObj;
        var toks = Seq(tokList) ?? throw Fatal("parseTokens: token list required");
        var ctx = new ParseCtx { TokVals = [], TokTypes = [], Speech = [], Dict = dict };
        foreach (var t in toks)
        {
            var parts = Seq(t) ?? [];
            var v = parts.Count > 0 ? parts[0] : Val.Nil;
            ctx.TokVals.Add(v);
            ctx.TokTypes.Add(parts.Count > 1 && parts[1].T == T3Type.Enum ? parts[1].N : 0);
            var sp = new HashSet<ushort>();
            if (dict is not null && Str(v) is { } w) foreach (var e in DictLookup(dict, w)) sp.Add(e.Prop);
            ctx.Speech.Add(sp);
        }
        EnqueueAlts(self, 0, null, null, ctx);
        while (true)
        {
            if (ctx.Work.Count == 0 && ctx.Success.Count == 0 && ctx.Bad.Count > 0)
            {
                var min = ctx.Bad.Min(s => s.Alt.Badness);
                foreach (var s in ctx.Bad.Where(s => s.Alt.Badness == min).ToList()) { ctx.Bad.Remove(s); ctx.Work.Push(s); }
            }
            if (ctx.Work.Count == 0) break;
            Continue(ctx.Work.Pop(), ctx);
        }
        var result = new List<Val>();
        foreach (var (node, end) in ctx.Success)
        {
            var matchList = Enumerable.Repeat(Val.Nil, end).ToList();   // filled while building: comparator result per literal token
            result.Add(BuildTree(node, tokList, NewList(matchList), matchList, ctx, out _, out _));
        }
        return NewList(result);
    }

    /// <summary>Starts a state for each alternative of a production that can still match from <paramref name="start"/>.
    /// With <paramref name="circ"/> only the left-recursive alternatives (A := A x), their first slot being that match.</summary>
    void EnqueueAlts(int prod, int start, PState? enc, PNode? circ, ParseCtx ctx)
    {
        var g = Get(Val.Obj(prod)) as T3GramObj ?? throw Fatal($"grammar production required, got {Describe(Val.Obj(prod))}");
        bool IsCirc(T3GramAlt a) => a.Toks.Length > 0 && a.Toks[0].Type == 1 && a.Toks[0].Prod == prod;
        var hasCirc = g.Alts.Any(IsCirc);
        var clone = circ is not null;
        foreach (var a in g.Alts)
        {
            if (IsCirc(a) != circ is not null || !CanMatch(a, start, circ is not null, ctx)) continue;
            var s = new PState { Alt = a, Prod = prod, Slots = new (ushort, PNode)[a.Toks.Length], TokPos = start, HasCirc = hasCirc, Enc = clone ? enc?.Clone() : enc };
            clone = true;
            if (circ is not null) { s.Slots[0] = (a.Toks[0].Prop, circ); s.AltPos = 1; }
            if (a.Badness != 0) ctx.Bad.Insert(0, s); else ctx.Work.Push(s);
        }
    }

    /// <summary>Quick check like the reference: every token slot (literal, part of speech, token type) must match in order;
    /// after a sub-production it may match any later token.</summary>
    bool CanMatch(T3GramAlt a, int start, bool circ, ParseCtx ctx)
    {
        var n = ctx.TokVals.Count;
        var idx = start;
        var prodBefore = false;
        for (var k = 0; k < a.Toks.Length; k++)
        {
            var t = a.Toks[k];
            if (t.Type == 1) { if (!(circ && k == 0)) prodBefore = true; continue; }
            bool match, star;
            while (true)
            {
                match = TokMatch(t, idx, ctx, out _, out star);
                if (match || !prodBefore || idx >= n) break;
                idx++;
            }
            if (!match) return false;
            if (star) idx = n;
            else if (idx < n) idx++;
        }
        return true;
    }

    /// <summary>Does the token at <paramref name="pos"/> match this (non-production) slot? '*' matches always.</summary>
    bool TokMatch(T3GramTok t, int pos, ParseCtx ctx, out Val result, out bool star)
    {
        result = Val.Nil;
        star = t.Type == 5;
        if (star) return true;
        if (pos >= ctx.TokVals.Count) return false;
        switch (t.Type)
        {
            case 2 or 6: return t.Speech!.Any(ctx.Speech[pos].Contains);
            case 3:
                if (Str(ctx.TokVals[pos]) is not { } w) return false;
                if (!ctx.Lits.TryGetValue((t.Lit, pos), out result))
                    ctx.Lits[(t.Lit, pos)] = result = ctx.Dict is { } dict ? MatchWord(dict, w, t.Lit) : Val.Int(w == t.Lit ? 1 : 0);
                return IsMatch(result);
            case 4: return ctx.TokTypes[pos] == t.Enum;
        }
        return false;
    }

    /// <summary>Continues a state: matches its token slots until a sub-production (whose alternatives are started) or a mismatch.
    /// A complete state hands its match to the enclosing state, or becomes a result if it covers all tokens (or ends in '*').</summary>
    void Continue(PState s, ParseCtx ctx)
    {
        var n = ctx.TokVals.Count;
        var sawStar = false;
        while (s.AltPos < s.Alt.Toks.Length)
        {
            var t = s.Alt.Toks[s.AltPos];
            if (t.Type == 1) { s.SubProp = t.Prop; EnqueueAlts(t.Prod, s.TokPos, s, null, ctx); return; }
            if (!TokMatch(t, s.TokPos, ctx, out var result, out var star)) return;
            if (star) s.Star = sawStar = true;
            s.Slots[s.AltPos++] = (t.Prop, new PNode(0, null, s.TokPos, result, sawStar));
            if (!s.Star) s.TokPos++;
        }
        var node = new PNode(s.Alt.Proc, [.. s.Slots], s.TokPos, Val.Nil, false);
        if (s.HasCirc) EnqueueAlts(s.Prod, s.TokPos, s.Enc, node, ctx);
        if (s.Enc is { } enc)
        {
            enc.Slots[enc.AltPos++] = (enc.SubProp, node);
            enc.TokPos = s.TokPos;
            enc.Star = s.Star;
            ctx.Work.Push(enc);
        }
        else if (s.TokPos >= n || s.Star) ctx.Success.Insert(0, (node, s.TokPos));
    }

    /// <summary>Creates the match objects (instances of the processor objects) with slot properties and token indices.</summary>
    Val BuildTree(PNode node, Val tokList, Val matchListVal, List<Val> matchList, ParseCtx ctx, out int first, out int last)
    {
        if (node.Kids is null)
        {
            first = last = node.Pos;
            if (node.Star) { first = node.Pos + 1; last = node.Pos; }
            else if (node.Pos < matchList.Count) matchList[node.Pos] = node.Result;
            return node.Pos < ctx.TokVals.Count ? ctx.TokVals[node.Pos] : Val.Nil;
        }
        // like the reference: a real 'new' of the processor object, so its constructor runs before the slots are set
        Push(Val.Obj(node.Proc));
        New(_metaObject, 1);
        var v = _r0;
        var o = (T3TadsObj)Get(v)!;
        first = node.Pos + 1; last = node.Pos;
        for (var i = 0; i < node.Kids.Count; i++)
        {
            var (prop, kid) = node.Kids[i];
            var kv = BuildTree(kid, tokList, matchListVal, matchList, ctx, out var f, out var l);
            if (i == 0) { first = f; last = l; }
            else if (f <= l) { first = Math.Min(first, f); last = Math.Max(last, l); }
            if (prop != 0) o.Props[prop] = kv;
        }
        void Set(string sym, Val val) { if (SymProp(sym) is var p and not 0) o.Props[p] = val; }
        Set("GrammarProd.firstTokenIndex", Val.Int(first + 1));
        Set("GrammarProd.lastTokenIndex", Val.Int(last + 1));
        Set("GrammarProd.tokenList", tokList);
        Set("GrammarProd.tokenMatchList", matchListVal);
        return v;
    }
}
