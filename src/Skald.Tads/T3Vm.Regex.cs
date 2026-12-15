using System.Text;
using System.Text.RegularExpressions;

namespace Skald.Tads;

/// <summary>RexPattern object: a compiled TADS regular expression.</summary>
public sealed class T3RexObj(string src) : T3Obj { public readonly string Source = src; }

/// <summary>TADS regular expressions (rexMatch/rexSearch/rexGroup/rexReplace/rexSearchLast) on .NET Regex.</summary>
/// <remarks>shortcut: .NET picks the first alternative (Perl style), TADS the longest match; &lt;Min&gt;/&lt;FirstEnd&gt; are ignored.
/// Upgrade to an own matcher if a game depends on longest-alternative matching.</remarks>
public sealed partial class T3Vm
{
    readonly Dictionary<(string, bool), Regex> _rexCache = [];
    Match? _rexLast;

    /// <summary>Pattern argument: string or RexPattern object; null otherwise.</summary>
    string? RexSource(Val v) => Str(v) ?? (Get(v) as T3RexObj)?.Source;

    Regex Rex(Val pat, bool ignoreCase = false)
    {
        var src = RexSource(pat) ?? throw Fatal($"regular expression {Describe(pat)} not supported");
        if (_rexCache.TryGetValue((src, ignoreCase), out var r)) return r;
        var ic = ignoreCase;
        var net = TranslateRex(src, ref ic);
        return _rexCache[(src, ignoreCase)] = new Regex(net,
            RegexOptions.Singleline | RegexOptions.CultureInvariant | (ic ? RegexOptions.IgnoreCase : 0));
    }

    /// <summary>Translates TADS regex syntax (% escapes, &lt;class&gt; expressions, [] ranges) into .NET syntax.</summary>
    public static string TranslateRex(string p, ref bool ignoreCase)
    {
        var o = new StringBuilder();
        var depth = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var c = p[i];
            switch (c)
            {
                case '%' when i + 1 < p.Length:
                    var e = p[++i];
                    o.Append(e switch
                    {
                        >= '1' and <= '9' => "\\" + e,
                        '<' => @"\b(?=\w)", '>' => @"\b(?<=\w)",
                        'b' or 'B' or 'd' or 'D' or 's' or 'S' or 'w' or 'W' => "\\" + e,
                        'v' => @"[\n\r\v\u2028\u2029]", 'V' => @"[^\n\r\v\u2028\u2029]",
                        _ => Regex.Escape(e.ToString()),
                    });
                    break;
                case '<':
                {
                    var end = p.IndexOf('>', i + 1);
                    if (end < 0) { o.Append('<'); break; }
                    var body = p[(i + 1)..end];
                    i = end;
                    switch (body.ToLowerInvariant())
                    {
                        case "case": ignoreCase = false; break;
                        case "nocase": ignoreCase = true; break;
                        case "firstbegin" or "fb" or "firstend" or "fe" or "max" or "min": break;
                        default: o.Append(RexClass(body)); break;
                    }
                    break;
                }
                case '[':
                {
                    // range: ']' and '^' are only special at the start, '-' is literal at the start; nothing else is special
                    var j = i + 1;
                    var neg = j < p.Length && p[j] == '^';
                    if (neg) j++;
                    var items = new StringBuilder();
                    var lead = j;   // a leading ']' is literal, and so is a '-' right after it ("[]-^]")
                    for (; j < p.Length && (j == lead || p[j] != ']'); j++)
                        items.Append(p[j] == '-' && j > lead && !(j == lead + 1 && p[lead] == ']') && j + 1 < p.Length && p[j + 1] != ']' ? "-" : EscClass(p[j]));
                    i = j;
                    o.Append('[').Append(neg ? "^" : "").Append(items).Append(']');
                    break;
                }
                case '$': o.Append(@"\z"); break;
                case '\\' or '#' or ' ': o.Append(Regex.Escape(c.ToString())); break;
                // like the reference: a ')' without an open group is ignored, open groups close at the end of the pattern
                case '(': depth++; o.Append(c); break;
                case ')': if (depth > 0) { depth--; o.Append(c); } break;
                default: o.Append(c); break;
            }
        }
        return o.Append(')', depth).ToString();
    }

    static string EscClass(char c) => c is '\\' or ']' or '[' or '^' or '-' ? "\\" + c : c.ToString();

    /// <summary>&lt;Alpha|x|a-f&gt;, &lt;^Digit&gt;, named characters such as &lt;langle&gt;.</summary>
    static string RexClass(string body)
    {
        var neg = body.StartsWith('^');
        var items = new StringBuilder();
        foreach (var part in (neg ? body[1..] : body).Split('|'))
            items.Append(part.ToLowerInvariant() switch
            {
                "alpha" => @"\p{L}", "upper" => @"\p{Lu}", "lower" => @"\p{Ll}", "digit" => @"\d",
                "alphanum" => @"\p{L}\d", "space" => @"\t\p{Zs}", "punct" => @"\p{P}\p{S}",
                "newline" or "vspace" => @"\n\r\v\u2028\u2029",
                "langle" => "<", "rangle" => ">", "lsquare" => @"\[", "rsquare" => @"\]", "lparen" => "(", "rparen" => ")",
                "lbrace" => "{", "rbrace" => "}", "vbar" => "|", "caret" => @"\^", "period" or "dot" => ".",
                "squote" => "'", "dquote" => "\"", "star" => "*", "plus" => "+", "percent" => "%", "question" => "?",
                "dollar" => "$", "backslash" => @"\\", "return" => @"\r", "linefeed" => @"\n", "tab" => @"\t",
                "nul" or "null" => @"\0",
                _ when part.Length == 3 && part[1] == '-' => EscClass(part[0]) + "-" + EscClass(part[2]),
                _ when part.Length == 1 => EscClass(part[0]),
                _ => throw new FormatException($"unknown regex class <{part}>"),
            });
        return "[" + (neg ? "^" : "") + items + "]";
    }

    /// <summary>1-based start index (negative = from the end) into a 0-based position.</summary>
    static int StartPos(int index, int len) => Math.Clamp(index < 0 ? len + index : index - 1, 0, len);

    Val Triple(Group m) => NewList([Val.Int(m.Index + 1), Val.Int(m.Length), NewStr(m.Value)]);

    static Regex Anchored(Regex r) => new(@"\G(?:" + r + ")", r.Options);

    Val RexMatch(int argc)
    {
        var s = ToText(NArg(1));
        var m = Anchored(Rex(NArg(0))).Match(s, StartPos(ArgInt(2, argc, 1), s.Length));
        _rexLast = m.Success ? m : null;
        return m.Success ? Val.Int(m.Length) : Val.Nil;
    }

    Val RexSearch(int argc)
    {
        var s = ToText(NArg(1));
        var m = Rex(NArg(0)).Match(s, StartPos(ArgInt(2, argc, 1), s.Length));
        _rexLast = m.Success ? m : null;
        return m.Success ? Triple(m) : Val.Nil;
    }

    /// <summary>rexSearchLast: the match starting closest before index (0 or omitted = end of string).</summary>
    Val RexSearchLast(int argc)
    {
        var s = ToText(NArg(1));
        var idx = ArgInt(2, argc, 0);
        var g = Anchored(Rex(NArg(0)));
        for (var p = idx == 0 ? s.Length : StartPos(idx, s.Length) - 1; p >= 0; p--)
            if (g.Match(s, p) is { Success: true } m) { _rexLast = m; return Triple(m); }
        _rexLast = null;
        return Val.Nil;
    }

    Val RexGroup(int n) =>
        _rexLast is null || n < 0 || n >= _rexLast.Groups.Count || !_rexLast.Groups[n].Success ? Val.Nil : Triple(_rexLast.Groups[n]);

    /// <summary>rexReplace(pat, str, replacement, flags, index, limit); pat/replacement may be lists.
    /// <paramref name="literal"/>: string patterns are plain text (String.findReplace).</summary>
    Val RexReplace(Val pat, string s, Val one, int flags, int index, Val? limitArg, bool literal = false)
    {
        if (flags == 0) flags = 0x10;
        var limit = limitArg is { } la ? (la.T == T3Type.Nil ? int.MaxValue : IntOf(la)) : (flags & 1) != 0 ? int.MaxValue : 1;
        var patList = Seq(pat);
        var pats = patList?.ToList() ?? [pat];
        var reps = patList is not null ? Seq(one)?.ToList() : null;
        var ic = (flags & 2) != 0;
        var regexes = pats.Select(p => literal && Str(p) is { } lit
            ? new Regex(Regex.Escape(lit), RegexOptions.CultureInvariant | (ic ? RegexOptions.IgnoreCase : 0)) : Rex(p, ic)).ToList();
        Val Rep(int k) => reps is null ? one : k < reps.Count ? reps[k] : NewStr("");
        var start = StartPos(index, s.Length);

        if ((flags & 8) != 0)   // serial: each pattern over the whole (updated) string in turn
        {
            for (var k = 0; k < regexes.Count; k++) { var kk = k; s = ReplaceRun(s, [regexes[k]], _ => Rep(kk), start, limit, flags); }
            return NewStr(s);
        }
        return NewStr(ReplaceRun(s, regexes, Rep, start, limit, flags));
    }

    Val RexReplace(int argc) =>
        RexReplace(NArg(0), ToText(NArg(1)), NArg(2), ArgInt(3, argc, 1), ArgInt(4, argc, 1), argc > 5 ? NArg(5) : null);

    string ReplaceRun(string s, List<Regex> regexes, Func<int, Val> rep, int start, int limit, int flags)
    {
        var o = new StringBuilder(s[..start]);
        var pos = start;
        for (var n = 0; n < limit && pos <= s.Length; n++)
        {
            Match? best = null; var bk = -1;
            for (var k = 0; k < regexes.Count; k++)   // leftmost match of any pattern; lower index wins a tie
                if (regexes[k].Match(s, pos) is { Success: true } m && (best is null || m.Index < best.Index)) { best = m; bk = k; }
            if (best is null) break;
            o.Append(s, pos, best.Index - pos);
            var r = rep(bk);
            var text = Str(r) is { } t ? Expand(t, best) : ToText(CallFn(r, ArityArgs(r, NewStr(best.Value), Val.Int(best.Index + 1), NewStr(s))));
            if ((flags & 4) != 0 && Str(r) is not null) text = FollowCase(best.Value, text);
            o.Append(text);
            pos = best.Index + best.Length;
            if (best.Length == 0) { if (pos < s.Length) o.Append(s[pos]); pos++; }
        }
        if (pos < s.Length) o.Append(s, pos, s.Length - pos);
        return o.ToString();
    }

    /// <summary>Replacement text: %1..%9 groups, %* whole match, %% percent.</summary>
    static string Expand(string t, Match m)
    {
        var o = new StringBuilder();
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] != '%' || i + 1 >= t.Length) { o.Append(t[i]); continue; }
            var c = t[++i];
            if (c is >= '1' and <= '9') o.Append(c - '0' < m.Groups.Count ? m.Groups[c - '0'].Value : "");
            else if (c == '*') o.Append(m.Value);
            else o.Append(c);
        }
        return o.ToString();
    }

    static string FollowCase(string match, string rep)
    {
        var letters = match.Where(char.IsLetter).ToList();
        if (letters.Count == 0 || letters.All(char.IsLower)) return rep;
        if (letters.All(char.IsUpper)) return rep.ToUpperInvariant();
        var i = rep.ToList().FindIndex(char.IsLower);
        return i < 0 ? rep : rep[..i] + char.ToUpperInvariant(rep[i]) + rep[(i + 1)..];
    }

    /// <summary>Callback arguments cut to the number the function accepts (callbacks may take fewer).</summary>
    Val[] ArityArgs(Val f, params Val[] args)
    {
        var code = f.T == T3Type.FuncPtr ? f.N : Get(f) is T3VecObj { Items: [{ T: T3Type.FuncPtr } fp, ..] } ? fp.N : -1;
        if (code < 0 || (_code[code] & 0x80) != 0) return args;
        return args[..Math.Min(args.Length, (_code[code] & 0x7F) + _code[code + 1])];
    }
}
