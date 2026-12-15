using System.Text;
using System.Text.RegularExpressions;
namespace Skald.Tads;

/// <summary>
/// Intrinsic class methods. Method index order = the intrinsic class declarations of the TADS 3 headers
/// (systype.h, vector.h, lookup.h): interface information only, the implementation is our own.
/// </summary>
public sealed partial class T3Vm
{
    static string? ParentMeta(string cls) => cls switch
    {
        "root-object" => null,
        "list" or "vector" or "lookuptable" => "collection",
        "weakreflookuptable" => "lookuptable",
        "indexed-iterator" or "lookuptable-iterator" => "iterator",
        "anon-func-ptr" => "vector",
        _ => "root-object",
    };

    int ArgInt(int i, int argc, int def) => i < argc && NArg(i).T != T3Type.Nil ? IntOf(NArg(i)) : def;

    /// <summary>Calls a function value (function pointer, anonymous function, built-in) with arguments, returns R0.</summary>
    public Val CallFn(Val f, params Val[] args)
    {
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        return Nested(() => CallValue(f, args.Length, -1));
    }

    /// <summary>Tests: intrinsic method <paramref name="ix"/> of <paramref name="meta"/> on self (nil = class method), arguments as the interpreter passes them.</summary>
    internal Val? CallIntrinsic(string meta, int ix, Val self, params Val[] args)
    {
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        try { return self.T == T3Type.Nil ? StaticMethod(meta, ix, args.Length) : Method(meta, ix, self, args.Length); }
        finally { _sp -= args.Length; }
    }

    /// <summary>Tests: built-in function <paramref name="ix"/> of a function set (e.g. "tads-gen").</summary>
    internal Val CallBuiltin(string set, int ix, params Val[] args)
    {
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        try { return BuiltinSet(set)[ix]!(Val.Nil, args.Length); }
        finally { _sp -= args.Length; }
    }

    /// <summary>Static methods, called on the IntrinsicClass object (e.g. List.generate).</summary>
    Val? StaticMethod(string meta, int ix, int argc) => (meta, ix) switch
    {
        ("list", 25) or ("vector", 30) => Generate(meta, argc),
        ("tads-object", 3) => CreateInstanceOf(argc),
        ("tads-object", 4) => Transient(CreateInstanceOf(argc)),   // createTransientInstanceOf
        ("file", _) => FileStatic(ix),
        ("bytearray", 7) => PackNewByteArray(argc),
        ("bignumber", 32) => BigConst(BigPi, argc),   // getPi
        ("bignumber", 33) => BigConst(BigE, argc),    // getE
        _ => null,
    };

    /// <summary>generate(func, n): elements func(1) .. func(n).</summary>
    Val Generate(string meta, int argc)
    {
        var f = NArg(0); var n = IntOf(NArg(1));
        var l = new List<Val>(n);
        for (var i = 1; i <= n; i++) l.Add(CallFn(f, Val.Int(i)));
        return meta == "list" ? NewList(l) : NewObj(new T3VecObj(l));
    }

    Val? Method(string meta, int ix, Val self, int argc) => meta switch
    {
        "root-object" => ObjectMethod(ix, self, argc),
        "tads-object" => ix switch
        {
            0 => CreateInstance(self, argc),
            2 => Transient(CreateInstance(self, argc)),   // createTransientInstance
            1 when Get(self) is T3TadsObj src => NewObj(new T3TadsObj { Supers = src.Supers, Props = new(src.Props) }),   // createClone: no constructor
            5 when Get(self) is T3TadsObj o => SetSupers(o, NArg(0)),   // setSuperclassList
            6 => GetMethod(self),
            7 when Get(self) is T3TadsObj o => SetMethod(o),
            _ => null,
        },
        "collection" when Seq(self) is { } l => ix <= 1 ? NewObj(new T3IterObj([.. l])) : null,
        "collection" when Get(self) is T3TableObj t => ix <= 1 ? NewObj(new T3IterObj([.. t.Map.Values.Select(e => e.Val)], [.. t.Map.Values.Select(e => e.Key)])) : null,
        "iterator" when Get(self) is T3IterObj it => ix switch
        {
            0 => it.Pos < it.Items.Count ? it.Items[it.Pos++] : throw Fatal("iterator past end"),
            1 => Val.Bool(it.Pos < it.Items.Count),
            2 => Reset(it),
            3 => it.Pos > 0 ? (it.Keys?[it.Pos - 1] ?? Val.Int(it.Pos)) : Val.Nil,
            4 => it.Pos > 0 ? it.Items[it.Pos - 1] : Val.Nil,
            _ => null,
        },
        "string" when Str(self) is { } s => StringMethod(ix, s, argc),
        "list" when Lst(self) is { } l => ListMethod(ix, l, argc),
        "vector" when Get(self) is T3VecObj v => VectorMethod(ix, self, v.Items, argc),
        "lookuptable" when Get(self) is T3TableObj t => TableMethod(ix, self, t, argc),
        "dictionary2" when Get(self) is T3DictObj dict => DictMethod(ix, dict, argc),
        "string-comparator" when Get(self) is T3StrCompObj sc => StrCompMethod(ix, sc),
        "grammar-production" when Get(self) is T3GramObj g => GramMethod(ix, self, g, argc),
        "bignumber" when Get(self) is T3BigObj b => BigMethod(ix, b.V, argc),
        "bytearray" when Get(self) is T3ByteObj ba => ByteMethod(ix, self, ba, argc),
        "character-set" when Get(self) is T3CharsetObj cs => CharsetMethod(ix, cs),
        "regex-pattern" when ix == 0 && Get(self) is T3RexObj rx => NewStr(rx.Source),   // getPatternString
        "file" when Get(self) is T3FileObj f => FileMethod(ix, f, argc),
        "stringbuffer" when Get(self) is T3StrBufObj sb => BufferMethod(ix, self, sb.B, argc),
        "http-server" when Get(self) is T3HttpServerObj hs => ServerMethod(ix, hs),
        "http-request" when Get(self) is T3HttpReqObj hr => RequestMethod(ix, hr, argc),
        _ => null,
    };

    static Val Reset(T3IterObj it) { it.Pos = 0; return Val.Nil; }

    Val? ObjectMethod(int ix, Val self, int argc)
    {
        var t = Get(self) as T3TadsObj;
        switch (ix)
        {
            case 0:   // ofKind: TADS class, or an IntrinsicClass such as Vector
                return Val.Bool(Get(NArg(0)) is T3ClassObj ic ? OfIntrinsic(self, ic)
                    : NArg(0).T == T3Type.Obj && (self == NArg(0) || IsInstance(self, NArg(0).N)));
            case 1: return NewList(t is null ? [] : t.Supers.Select(Val.Obj).ToList());   // getSuperclassList
            case 2:   // propDefined(prop, flags = PropDefAny 1, Directly 2, Inherits 3, GetClass 4)
            {
                var prop = PropOf(NArg(0)); var flags = ArgInt(1, argc, 1);
                if (self.T != T3Type.Obj || !Lookup(self.N, prop, out _, out var def)) return Val.Nil;
                return flags switch { 2 => Val.Bool(def == self.N), 3 => Val.Bool(def != self.N), 4 => Val.Obj(def), _ => Val.True };
            }
            case 3:   // propType
                return self.T == T3Type.Obj && Lookup(self.N, PropOf(NArg(0)), out var v, out _) ? Val.Int((int)DataType(v)) : Val.Nil;
            case 4: return NewList(t is null ? [] : t.Props.Keys.Select(p => new Val(T3Type.Prop, p)).ToList());   // getPropList
            case 6: return Val.Bool(t?.IsClass == true);   // isClass
            case 7:   // propInherited(prop, origTargetObj, definingObj, flags): like 'inherited' from definingObj in origTarget's order
            {
                var orig = NArg(1); var flags = ArgInt(3, argc, 1);
                if (orig.T != T3Type.Obj || !Lookup(orig.N, PropOf(NArg(0)), out _, out var def, NArg(2).N)) return Val.Nil;
                return flags switch { 2 => Val.Bool(def == orig.N), 3 => Val.Bool(def != orig.N), 4 => Val.Obj(def), _ => Val.True };
            }
            case 8: return Val.Nil;   // isTransient
            default: return null;
        }
    }

    Val Transient(Val v) { _transient.Add(v.N); return v; }

    Val SetSupers(T3TadsObj o, Val list) { o.Supers = (Seq(list) ?? []).Select(v => v.N).ToArray(); o.Linear = null; return Val.Nil; }

    Val CreateInstance(Val self, int argc)
    {
        var args = Enumerable.Range(0, argc).Select(NArg).ToList();
        for (var i = args.Count - 1; i >= 0; i--) Push(args[i]);   // copies for the constructor; the caller discards the originals
        Push(self);
        New(_metaObject, argc + 1);
        return _r0;
    }

    /// <summary>createInstanceOf(sc | [sc, ctorArgs...], ...): one object with all given superclasses (first = dominant);
    /// only list arguments run that superclass's constructor, with self = the new object.</summary>
    Val CreateInstanceOf(int argc)
    {
        var args = Enumerable.Range(0, argc).Select(NArg).ToList();
        var sups = args.Select(a => Lst(a) is { Count: > 0 } l ? l[0] : a).ToList();
        if (sups.Any(s => Get(s) is not T3TadsObj)) throw Fatal("createInstanceOf: superclass must be a TadsObject");
        var o = new T3TadsObj { Supers = sups.Select(s => s.N).ToArray() };
        var v = NewObj(o); o.Meta = _metaObject;
        foreach (var a in args)
        {
            if (Lst(a) is not { Count: > 0 } l || _constructor == 0 || !Lookup(l[0].N, _constructor, out _, out _)) continue;
            for (var i = l.Count - 1; i >= 1; i--) Push(l[i]);
            Nested(() => CallProp(l[0], _constructor, l.Count - 1, self: v, targetObj: l[0], ret: -1));
        }
        return v;
    }

    /// <summary>getMethod(prop): the method as a function pointer (a self-printing string as a string), without calling it; nil otherwise.</summary>
    Val GetMethod(Val self)
    {
        if (!Lookup(self.N, PropOf(NArg(0)), out var v, out _)) return Val.Nil;
        return v.T switch
        {
            T3Type.CodeOfs => new Val(T3Type.FuncPtr, v.N),
            T3Type.DString => new Val(T3Type.SString, v.N),
            _ => Val.Nil,   // shortcut: invokable objects and built-in function pointers as methods are not supported (setMethod rejects them too)
        };
    }

    /// <summary>setMethod(prop, func): a function pointer becomes a method, a constant string a self-printing string.</summary>
    Val SetMethod(T3TadsObj o)
    {
        var prop = PropOf(NArg(0)); var m = NArg(1);
        o.Props[prop] = m.T switch
        {
            T3Type.FuncPtr => new Val(T3Type.CodeOfs, m.N),
            T3Type.SString => new Val(T3Type.DString, m.N),
            _ => throw Fatal($"setMethod: {m.T} not supported yet"),   // shortcut: string objects, invokable objects, built-in function pointers; add when a game needs them
        };
        return Val.Nil;
    }

    // ── String ────────────────────────────────────────────────────────────
    Val? StringMethod(int ix, string s, int argc)
    {
        switch (ix)
        {
            case 0: return Val.Int(s.Length);
            case 1:   // substr(start, len?): 1-based, negative start counts from the end, negative len omits from the end
            {
                var st = IntOf(NArg(0)); st = Math.Min(s.Length, st < 0 ? Math.Max(0, s.Length + st) : Math.Max(0, st - 1));
                var len = ArgInt(1, argc, s.Length - st);
                if (len < 0) len = Math.Max(0, s.Length - st + len);
                return NewStr(s.Substring(st, Math.Min(len, s.Length - st)));
            }
            case 2: return NewStr(s.ToUpperInvariant());
            case 3: return NewStr(s.ToLowerInvariant());
            case 4:   // find(str, index = 1)
            {
                var from = ArgInt(1, argc, 1) - 1;
                if (Str(NArg(0)) is not { } f)   // RexPattern: like rexSearch, returns the index only
                {
                    var m = Rex(NArg(0)).Match(s, Math.Clamp(from, 0, s.Length));
                    _rexLast = m.Success ? m : null;
                    return m.Success ? Val.Int(m.Index + 1) : Val.Nil;
                }
                var i = from <= s.Length ? s.IndexOf(f, from, StringComparison.Ordinal) : -1;
                return i < 0 ? Val.Nil : Val.Int(i + 1);
            }
            case 5:   // toUnicode(index?)
                return argc > 0 ? (IntOf(NArg(0)) is var n && n >= 1 && n <= s.Length ? Val.Int(s[n - 1]) : Val.Nil)
                                : NewList(s.Select(c => Val.Int(c)).ToList());
            case 6: return NewStr(Htmlify(s, ArgInt(0, argc, 0)));
            case 13 or 14: return NewStr(SpecialsWithState(s, ix == 13, argc > 0 ? NArg(0) : Val.Nil));   // specialsToHtml / specialsToText(stateObj?)
            case 7: return Val.Bool(s.StartsWith(Str(NArg(0)) ?? "", StringComparison.Ordinal));
            case 8: return Val.Bool(s.EndsWith(Str(NArg(0)) ?? "", StringComparison.Ordinal));
            case 9: return NewObj(NewByteArray([NewStr(s), argc > 0 ? NArg(0) : Val.Nil]));   // mapToByteArray(charset?)
            case 10:   // findReplace(pattern(s), replacement(s), flags = ReplaceAll, index = 1, limit); string patterns are literal
                return RexReplace(NArg(0), s, NArg(1), ArgInt(2, argc, 1), ArgInt(3, argc, 1), argc > 4 ? NArg(4) : null, literal: true);
            case 12:   // split(delim = 1, limit?)
            {
                var d = argc > 0 && NArg(0).T != T3Type.Nil ? NArg(0) : Val.Int(1);
                var limit = ArgInt(1, argc, int.MaxValue);
                if (d.T == T3Type.Int) return NewList(s.Chunk(Math.Max(1, d.N)).Select(c => NewStr(new string(c))).ToList());
                if (Get(d) is T3RexObj) return NewList(Rex(d).Split(s, limit).Select(NewStr).ToList());
                if (Str(d) is not { } ds) return null;
                return NewList(s.Split(ds, limit).Select(NewStr).ToList());
            }
            case 21: return NewStr(s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..]);
            case 22: return NewStr(s.ToLowerInvariant());
            case 23: return Val.Int(Math.Sign(string.CompareOrdinal(s, Str(NArg(0)))));
            case 24: return Val.Int(Math.Sign(string.Compare(s, Str(NArg(0)), StringComparison.OrdinalIgnoreCase)));
            case 27:   // match(pattern, index = 1): length of the match at index, or nil
            {
                var m = Anchored(Str(NArg(0)) is { } lit ? new Regex(Regex.Escape(lit)) : Rex(NArg(0))).Match(s, StartPos(ArgInt(1, argc, 1), s.Length));
                _rexLast = m.Success ? m : null;
                return m.Success ? Val.Int(m.Length) : Val.Nil;
            }
            case 25:   // findLast(str)
            {
                if (Str(NArg(0)) is not { } f) return null;
                var i = s.LastIndexOf(f, StringComparison.Ordinal);
                return i < 0 ? Val.Nil : Val.Int(i + 1);
            }
            case 11:   // splice(index, deleteLength, insert?): 1-based, negative index from the end; nil insert = none
            {
                var st = IntOf(NArg(0)); st = Math.Clamp(st < 0 ? st + s.Length : st - 1, 0, s.Length);
                var del = Math.Clamp(IntOf(NArg(1)), 0, s.Length - st);
                var ins = argc > 2 && NArg(2).T != T3Type.Nil ? ToText(NArg(2)) : "";
                return NewStr(s[..st] + ins + s[(st + del)..]);
            }
            case 15: return NewStr(UrlEncode(s));
            case 16: return NewStr(UrlDecode(s));
            case 17: return NewStr(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(s))));   // sha256
            case 18: return NewStr(Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(s))));      // digestMD5
            case 26:   // findAll(target, func?): every match, or func(match, index) of each.
            {          // shortcut: the callback gets no group arguments; pass them if a game's callback needs them
                var rx = Str(NArg(0)) is { } lit ? new Regex(Regex.Escape(lit)) : Rex(NArg(0));
                var fn = argc > 1 && NArg(1).T != T3Type.Nil ? NArg(1) : (Val?)null;
                var all = new List<Val>();
                foreach (Match m in rx.Matches(s))
                {
                    if (m.Length == 0) continue;   // like the reference: an empty match ends nothing but adds nothing
                    all.Add(fn is { } f ? CallFn(f, NewStr(m.Value), Val.Int(m.Index + 1)) : NewStr(m.Value));
                }
                return NewList(all);
            }
            default: return null;
        }
    }

    /// <summary>String.urlEncode: UTF-8 bytes; letters, digits, '-' and '_' stay, space becomes '+', the rest %xx.</summary>
    internal static string UrlEncode(string s)
    {
        var o = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(s))
            if (b == ' ') o.Append('+');
            else if (char.IsAsciiLetterOrDigit((char)b) || b is (byte)'-' or (byte)'_') o.Append((char)b);
            else o.Append('%').Append(b.ToString("X2"));
        return o.ToString();
    }

    /// <summary>String.urlDecode: '+' is a space, %xx a byte; the bytes are read as UTF-8.</summary>
    internal static string UrlDecode(string s)
    {
        var src = Encoding.UTF8.GetBytes(s);
        var o = new List<byte>(src.Length);
        for (var i = 0; i < src.Length; i++)
            if (src[i] == '+') o.Add((byte)' ');
            else if (src[i] == '%' && i + 2 < src.Length && char.IsAsciiHexDigit((char)src[i + 1]) && char.IsAsciiHexDigit((char)src[i + 2]))
            { o.Add(Convert.ToByte(Encoding.ASCII.GetString(src, i + 1, 2), 16)); i += 2; }
            else o.Add(src[i]);
        return Encoding.UTF8.GetString([.. o]);
    }

    /// <summary>String.htmlify(flags): &amp; &lt; &gt; as entities; flag 1 = a space after whitespace becomes &amp;nbsp;,
    /// 2 = newlines become &lt;br&gt;, 4 = tabs become &lt;tab&gt;.</summary>
    internal static string Htmlify(string s, int flags)
    {
        const char LS = (char)0x2028;   // Unicode line separator, counts as newline
        var sb = new StringBuilder(s.Length);
        var prevSpace = false;
        foreach (var c in s)
        {
            var space = c is ' ' or '\t' or '\n' or LS;
            sb.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                ' ' when prevSpace && (flags & 1) != 0 => "&nbsp;",
                '\n' or LS when (flags & 2) != 0 => "<br>",
                '\t' when (flags & 4) != 0 => "<tab>",
                _ => c.ToString(),
            });
            prevSpace = space;
        }
        return sb.ToString();
    }

    /// <summary>specialsToHtml/-Text with the optional state object: its exported properties flags_ and tag_ carry the state
    /// (pending space, open tag, quote level, ...) from one call to the next, so text written in pieces converts like one string.</summary>
    string SpecialsWithState(string s, bool html, Val state)
    {
        ushort fp = SymProp("String.specialsToHtml.flags"), tp = SymProp("String.specialsToHtml.tag");
        var obj = state.T == T3Type.Obj && Get(state) is T3TadsObj;
        var flags = obj && fp != 0 && Lookup(state.N, fp, out var f, out _) && f.T == T3Type.Int ? f.N : 0;
        var tag = obj && tp != 0 && Lookup(state.N, tp, out var t, out _) ? Str(t) ?? "" : "";
        var r = SpecialsTo(s, html, ref flags, ref tag);
        if (obj)
        {
            if (fp != 0) SetProp(state, fp, Val.Int(flags));
            if (tp != 0) SetProp(state, tp, (flags & 0x208) != 0 ? NewStr(tag) : Val.Nil);
        }
        return r;
    }

    internal static string SpecialsToText(string s) { int f = 0; var t = ""; return SpecialsTo(s, false, ref f, ref t); }

    /// <summary>String.specialsToText / specialsToHtml (like the reference's single converter): the TADS specials \n \b \^ \v
    /// and quoted space take effect, runs of spaces collapse and &lt;q&gt; becomes alternating double/single quotes. Text mode:
    /// tags go (br, p and block tags become line breaks) and entities are decoded. HTML mode: tags and entities stay, line
    /// breaks become &lt;br&gt;, tabs non-breaking spaces. <paramref name="flags"/>/<paramref name="tagBuf"/> = state in and out.</summary>
    internal static string SpecialsTo(string s, bool html, ref int flags, ref string tagBuf)
    {
        var o = new StringBuilder(s.Length + 16);
        bool inLine = (flags & 1) != 0, caps = (flags & 2) != 0, nocaps = (flags & 4) != 0, inTag = (flags & 8) != 0,
             space = (flags & 0x40) != 0, qspace = (flags & 0x80) != 0, qlevel = (flags & 0x100) != 0, inEntity = (flags & 0x200) != 0;
        var attrq = (flags & 0x10) != 0 ? '"' : (flags & 0x20) != 0 ? '\'' : '\0';
        var col = (flags >> 12) & 3;
        var tag = new StringBuilder(tagBuf);
        foreach (var ch in s)
        {
            if (inTag)
            {
                switch (ch)
                {
                    case '\n' or '\u000B' or '\u0015' or '\t': tag.Append(' '); break;
                    case '\u000E' or '\u000F': break;
                    case '"' or '\'':
                        if (attrq == '\0') attrq = ch; else if (attrq == ch) attrq = '\0';
                        tag.Append(ch); break;
                    case '>' when attrq != '\0': tag.Append(ch); break;
                    case '>':
                    {
                        inTag = false;
                        var body = tag.ToString();
                        var trimmed = body.TrimStart();
                        var isEnd = trimmed.StartsWith('/');
                        var name = (isEnd ? trimmed[1..].TrimStart() : trimmed).Split(' ', '\t', '\n', '\r')[0];
                        var keep = true;
                        switch (name.ToLowerInvariant())
                        {
                            case "q":
                                if (isEnd) qlevel = !qlevel;
                                o.Append(html ? (qlevel ? (isEnd ? "&rsquo;" : "&lsquo;") : (isEnd ? "&rdquo;" : "&ldquo;"))
                                              : qlevel ? "'" : "\"");
                                col++;
                                if (!isEnd) qlevel = !qlevel;
                                keep = false;
                                break;
                            case "br":
                                var h = Regex.Match(body, @"\sheight\s*=\s*['""]?(\d*)", RegexOptions.IgnoreCase);
                                if (h.Success)
                                {
                                    var n = (int.TryParse(h.Groups[1].Value, out var hv) ? hv : 0) + (inLine ? 1 : 0);
                                    for (; n > 0; n--) o.Append(html ? "<br>" : "\n");
                                    keep = false;
                                }
                                else if (!html) o.Append('\n');
                                inLine = false; col = 0;
                                break;
                            case "p":
                                if (!html) o.Append(inLine ? "\n\n" : "\n");
                                inLine = false; col = 0;
                                break;
                            case "div" or "center" or "table" or "td" or "th" or "caption":
                                inLine = false; col = 0;
                                if (!html) o.Append('\n');
                                break;
                        }
                        if (html && keep) o.Append('<').Append(body).Append('>');
                        tag.Clear();
                        break;
                    }
                    default: tag.Append(ch); break;
                }
                continue;
            }
            if (inEntity)
            {
                if (ch == ';' || tag.Length >= 10 || (tag.Length > 0 && tag[0] == '#' && !char.IsAsciiDigit(ch)))
                {
                    var n = tag.ToString();
                    if (n.StartsWith('#'))
                    {
                        o.Append(int.TryParse(n[1..], out var cp) && cp > 0 && cp <= 0x10FFFF ? char.ConvertFromUtf32(cp) : "");
                        if (ch != ';') o.Append(ch);
                    }
                    else o.Append(n.ToLowerInvariant() switch
                    {
                        "nbsp" => " ", "gt" => ">", "lt" => "<", "amp" => "&",
                        "ldquo" or "rdquo" or "quot" => "\"", "lsquo" or "rsquo" => "'",
                        _ => n,
                    });
                    inEntity = false; tag.Clear();
                }
                else tag.Append(ch);
                continue;
            }
            // a pending space comes out before the next character, whatever it is (also before a tag or entity)
            if (space) { if (ch != '\u0015') { o.Append(' '); col++; } space = false; }
            else if (qspace)
            {
                if (ch == ' ') continue;
                o.Append(html && ch == '\u0015' ? "&nbsp;" : " "); col++;
                qspace = false;
            }
            switch (ch)
            {
                case '\n': if (inLine) o.Append(html ? "<br>" : "\n"); inLine = false; col = 0; caps = nocaps = false; break;
                case '\u000B': o.Append(html ? "<br>" : "\n"); if (inLine) o.Append(html ? "<br>" : "\n"); inLine = false; col = 0; caps = nocaps = false; break;   // \b
                case '\u000F': caps = true; nocaps = false; break;     // \^
                case '\u000E': nocaps = true; caps = false; break;     // \v
                case '\u0015': qspace = true; break;                   // quoted space
                case ' ': space = true; break;
                case '\t':
                    if (html)
                    {
                        col = ((col + 1) & 3) - 1;
                        for (; col + 1 < 3; col++) o.Append("&nbsp;");
                        o.Append(' '); col++;
                    }
                    else o.Append('\t');
                    break;
                case '<': inTag = true; break;
                case '&': if (!html) inEntity = true; else o.Append('&'); break;
                default:
                    o.Append(caps ? char.ToUpperInvariant(ch) : nocaps ? char.ToLowerInvariant(ch) : ch);
                    caps = nocaps = false; inLine = true; col++;
                    break;
            }
        }
        flags = (inLine ? 1 : 0) | (caps ? 2 : 0) | (nocaps ? 4 : 0) | (inTag ? 8 : 0) | (attrq == '"' ? 0x10 : attrq == '\'' ? 0x20 : 0)
              | (space ? 0x40 : 0) | (qspace ? 0x80 : 0) | (qlevel ? 0x100 : 0) | (inEntity ? 0x200 : 0) | ((col & 3) << 12);
        tagBuf = tag.ToString();
        return o.ToString();
    }

    // ── List / Vector (shared read-only operations) ──────────────────────
    Val? SeqQuery(string op, List<Val> l, int argc, Func<List<Val>, Val> make)
    {
        switch (op)
        {
            case "subset": { var f = NArg(0); return make(l.ToList().Where(x => CallFn(f, x).IsTrue).ToList()); }
            case "mapAll": { var f = NArg(0); return make(l.ToList().Select(x => CallFn(f, x)).ToList()); }
            case "indexOf": { var x0 = NArg(0); var i = l.FindIndex(x => Eq(x, x0)); return i < 0 ? Val.Nil : Val.Int(i + 1); }
            case "lastIndexOf": { var x0 = NArg(0); var i = l.FindLastIndex(x => Eq(x, x0)); return i < 0 ? Val.Nil : Val.Int(i + 1); }
            case "indexWhich": { var f = NArg(0); var i = l.ToList().FindIndex(x => CallFn(f, x).IsTrue); return i < 0 ? Val.Nil : Val.Int(i + 1); }
            case "lastIndexWhich": { var f = NArg(0); var i = l.ToList().FindLastIndex(x => CallFn(f, x).IsTrue); return i < 0 ? Val.Nil : Val.Int(i + 1); }
            case "valWhich": { var f = NArg(0); var c = l.ToList(); var i = c.FindIndex(x => CallFn(f, x).IsTrue); return i < 0 ? Val.Nil : c[i]; }
            case "lastValWhich": { var f = NArg(0); var c = l.ToList(); var i = c.FindLastIndex(x => CallFn(f, x).IsTrue); return i < 0 ? Val.Nil : c[i]; }
            case "forEach": { var f = NArg(0); foreach (var x in l.ToList()) CallFn(f, x); return Val.Nil; }
            case "forEachAssoc": { var f = NArg(0); var c = l.ToList(); for (var i = 0; i < c.Count; i++) CallFn(f, Val.Int(i + 1), c[i]); return Val.Nil; }
            case "countOf": { var x0 = NArg(0); return Val.Int(l.Count(x => Eq(x, x0))); }
            case "countWhich": { var f = NArg(0); return Val.Int(l.ToList().Count(x => CallFn(f, x).IsTrue)); }
            case "getUnique": return make(Unique(l));
            case "join": return NewStr(string.Join(argc > 0 ? Str(NArg(0)) ?? "" : "", l.Select(ToText)));
            case "sort": return make(Sorted(l, argc));
            case "length": return Val.Int(l.Count);
            case "indexOfMin" or "minVal" or "indexOfMax" or "maxVal":
            {
                if (l.Count == 0) return Val.Nil;
                var f = argc > 0 ? NArg(0) : Val.Nil;
                var c = l.ToList();
                var keys = c.Select(x => f.T == T3Type.Nil ? x : CallFn(f, x)).ToList();
                var best = 0; var max = op.Contains("Max", StringComparison.Ordinal);
                for (var i = 1; i < keys.Count; i++) if (max ? Cmp(keys[i], keys[best]) > 0 : Cmp(keys[i], keys[best]) < 0) best = i;
                return op.StartsWith("index", StringComparison.Ordinal) ? Val.Int(best + 1) : c[best];
            }
            default: return null;
        }
    }

    List<Val> Unique(List<Val> l)
    {
        var r = new List<Val>();
        foreach (var x in l) if (!r.Any(y => Eq(x, y))) r.Add(x);
        return r;
    }

    /// <summary>sort(descending = nil, comparator?). Not stable, on purpose: the same quicksort as the reference (last element
    /// as pivot), so equal elements end up in the same order. adv3 picks among equally ranked parser readings by this order.</summary>
    List<Val> Sorted(List<Val> l, int argc)
    {
        var desc = argc > 0 && NArg(0).IsTrue;
        var cmp = argc > 1 ? NArg(1) : Val.Nil;
        var a = l.ToList();
        int C(int x, int y) { var r = cmp.T == T3Type.Nil ? Cmp(a[x], a[y]) : IntOf(CallFn(cmp, a[x], a[y])); return desc ? -r : r; }
        void Swap(int x, int y) => (a[x], a[y]) = (a[y], a[x]);
        void Sort(int lo, int hi)
        {
            if (hi <= lo) return;
            int i = lo - 1, j = hi, pivot = hi;
            do
            {
                do i++; while (i != hi && C(i, pivot) < 0);
                do j--; while (j != lo && C(j, pivot) > 0);
                Swap(i, j);
                if (pivot == i) pivot = j; else if (pivot == j) pivot = i;
            } while (j > i);
            Swap(i, j);
            Swap(i, hi);
            if (i > lo) Sort(lo, i - 1);
            if (i < hi) Sort(i + 1, hi);
        }
        Sort(0, a.Count - 1);
        return a;
    }

    static readonly string[] ListNames =
    [
        "subset", "mapAll", "length", "sublist", "intersect", "indexOf", "car", "cdr", "indexWhich", "forEach", "valWhich",
        "lastIndexOf", "lastIndexWhich", "lastValWhich", "countOf", "countWhich", "getUnique", "appendUnique", "append", "sort",
        "prepend", "insertAt", "removeElementAt", "removeRange", "forEachAssoc", "generate", "splice", "join", "indexOfMin",
        "minVal", "indexOfMax", "maxVal",
    ];

    Val? ListMethod(int ix, List<Val> l, int argc)
    {
        var op = ix < ListNames.Length ? ListNames[ix] : "";
        switch (op)
        {
            case "sublist":
            {
                var st = IntOf(NArg(0)); st = Math.Min(l.Count, st < 0 ? Math.Max(0, l.Count + st) : Math.Max(0, st - 1));
                var len = ArgInt(1, argc, l.Count - st);
                if (len < 0) len = Math.Max(0, l.Count - st + len);
                return NewList(l.Skip(st).Take(len).ToList());
            }
            case "intersect": { var o = Seq(NArg(0)) ?? []; return NewList(l.Where(x => o.Any(y => Eq(x, y))).ToList()); }
            case "car": return l.Count > 0 ? l[0] : Val.Nil;
            case "cdr": return l.Count > 0 ? NewList(l.Skip(1).ToList()) : Val.Nil;
            case "appendUnique": return NewList(Unique([.. l, .. Seq(NArg(0)) ?? [NArg(0)]]));
            case "append": return NewList([.. l, NArg(0)]);
            case "prepend": return NewList([NArg(0), .. l]);
            case "insertAt":
            {
                var c = new List<Val>(l);
                c.InsertRange(Math.Clamp(IntOf(NArg(0)) - 1, 0, l.Count), Enumerable.Range(1, argc - 1).Select(NArg).ToList());
                return NewList(c);
            }
            case "removeElementAt": { var c = new List<Val>(l); c.RemoveAt(IntOf(NArg(0)) - 1); return NewList(c); }
            case "removeRange":
            {
                int a = IntOf(NArg(0)) - 1, b = IntOf(NArg(1)) - 1;
                var c = new List<Val>(l); c.RemoveRange(a, b - a + 1); return NewList(c);
            }
            default: return SeqQuery(op, l, argc, NewList);
        }
    }

    static readonly string[] VectorNames =
    [
        "toList", "length", "copyFrom", "fillValue", "subset", "applyAll", "indexWhich", "forEach", "forEachAssoc", "mapAll",
        "indexOf", "valWhich", "lastIndexOf", "lastIndexWhich", "lastValWhich", "countOf", "countWhich", "getUnique",
        "appendUnique", "sort", "setLength", "insertAt", "removeElementAt", "removeRange", "append", "prepend", "appendAll",
        "removeElement", "splice", "join", "generate", "indexOfMin", "minVal", "indexOfMax", "maxVal",
    ];

    Val? VectorMethod(int ix, Val self, List<Val> v, int argc)
    {
        var op = ix < VectorNames.Length ? VectorNames[ix] : "";
        switch (op)
        {
            case "toList":
            {
                var st = ArgInt(0, argc, 1) - 1;
                return NewList(v.Skip(st).Take(ArgInt(1, argc, v.Count - st)).ToList());
            }
            case "applyAll": { var f = NArg(0); for (var i = 0; i < v.Count; i++) v[i] = CallFn(f, v[i]); return self; }
            case "fillValue":
            {
                var st = ArgInt(1, argc, 1) - 1; var n = ArgInt(2, argc, v.Count - st);
                while (v.Count < st + n) v.Add(Val.Nil);
                for (var i = st; i < st + n; i++) v[i] = NArg(0);
                return self;
            }
            case "setLength": { var n = IntOf(NArg(0)); if (n < v.Count) v.RemoveRange(n, v.Count - n); else while (v.Count < n) v.Add(Val.Nil); return self; }
            case "append": v.Add(NArg(0)); return self;
            case "appendAll": v.AddRange(Seq(NArg(0)) ?? [NArg(0)]); return self;
            case "prepend": v.Insert(0, NArg(0)); return self;
            case "appendUnique": { var u = Unique([.. v, .. Seq(NArg(0)) ?? [NArg(0)]]); v.Clear(); v.AddRange(u); return self; }
            case "insertAt": v.InsertRange(Math.Clamp(IntOf(NArg(0)) - 1, 0, v.Count), Enumerable.Range(1, argc - 1).Select(NArg).ToList()); return self;
            case "removeElementAt": v.RemoveAt(IntOf(NArg(0)) - 1); return self;
            case "removeRange": { int a = IntOf(NArg(0)) - 1, b = IntOf(NArg(1)) - 1; v.RemoveRange(a, b - a + 1); return self; }
            case "removeElement": { var x = NArg(0); v.RemoveAll(y => Eq(x, y)); return self; }
            case "sort": { var s = Sorted(v, argc); v.Clear(); v.AddRange(s); return self; }
            case "copyFrom":
            {
                var src = Seq(NArg(0)) ?? []; int sst = IntOf(NArg(1)) - 1, dst = IntOf(NArg(2)) - 1, n = IntOf(NArg(3));
                for (var i = 0; i < n; i++) { while (v.Count <= dst + i) v.Add(Val.Nil); v[dst + i] = src[sst + i]; }
                return self;
            }
            default: return SeqQuery(op, v, argc, l => NewObj(new T3VecObj(l)));
        }
    }

    /// <summary>StringBuffer: length, charAt, append, insert, copyChars, deleteChars, splice, substr (1-based, negative = from end).</summary>
    Val? BufferMethod(int ix, Val self, System.Text.StringBuilder b, int argc)
    {
        int Pos(int i) { var n = IntOf(NArg(i)); return Math.Clamp(n < 0 ? b.Length + n : n - 1, 0, b.Length); }
        switch (ix)
        {
            case 0: return Val.Int(b.Length);
            case 1: { var n = IntOf(NArg(0)); n = n < 0 ? b.Length + n : n - 1; return n >= 0 && n < b.Length ? Val.Int(b[n]) : Val.Nil; }
            case 2: b.Append(ToText(NArg(0))); return self;
            case 3: b.Insert(Pos(0), ToText(NArg(1))); return self;
            case 4: { var p = Pos(0); var s = ToText(NArg(1)); b.Remove(p, Math.Min(s.Length, b.Length - p)).Insert(p, s); return self; }
            case 5: { var p = Pos(0); b.Remove(p, Math.Min(ArgInt(1, argc, b.Length - p), b.Length - p)); return self; }
            case 6: { var p = Pos(0); b.Remove(p, Math.Min(IntOf(NArg(1)), b.Length - p)).Insert(p, ToText(NArg(2))); return self; }
            case 7: { var p = Pos(0); return NewStr(b.ToString(p, Math.Min(ArgInt(1, argc, b.Length - p), b.Length - p))); }
            default: return null;
        }
    }

    Val? TableMethod(int ix, Val self, T3TableObj t, int argc)
    {
        switch (ix)
        {
            case 0: return Val.Bool(t.Map.ContainsKey(Key(NArg(0))));
            case 1: return t.Map.Remove(Key(NArg(0)), out var removed) ? removed.Val : Val.Nil;
            case 2: { var f = NArg(0); foreach (var (k, e) in t.Map.ToList()) t.Map[k] = (e.Key, CallFn(f, e.Key, e.Val)); return Val.Nil; }
            case 3: { var f = NArg(0); foreach (var e in t.Map.Values.ToList()) CallFn(f, e.Val); return Val.Nil; }
            case 4: return Val.Int(Math.Max(1, t.Map.Count));
            case 5: return Val.Int(t.Map.Count);
            case 6: { var f = NArg(0); foreach (var e in t.Map.Values.ToList()) CallFn(f, e.Key, e.Val); return Val.Nil; }
            case 7: return NewList(t.Map.Values.Select(e => e.Key).ToList());
            case 8: return NewList(t.Map.Values.Select(e => e.Val).ToList());
            case 9: return t.Default;
            case 10: t.Default = NArg(0); return self;
            case 11: { var n = IntOf(NArg(0)); return n >= 1 && n <= t.Map.Count ? t.Map.Values.ElementAt(n - 1).Key : Val.Nil; }
            case 12: { var n = IntOf(NArg(0)); return n >= 1 && n <= t.Map.Count ? t.Map.Values.ElementAt(n - 1).Val : Val.Nil; }
            default: return null;
        }
    }
}
