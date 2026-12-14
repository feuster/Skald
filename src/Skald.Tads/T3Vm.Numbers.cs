using System.Globalization;
using System.Text;

namespace Skald.Tads;

/// <summary>BigNumber methods (bignum.h order), toNumber/toInteger, makeString and sprintf.</summary>
public sealed partial class T3Vm
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    decimal BigOf(Val v) => Get(v) is T3BigObj b ? b.V : v.T == T3Type.Int ? v.N : throw Fatal($"number required, got {Describe(v)}");

    /// <summary>Digits a decimal stores (its precision): mantissa digits without leading zeros, trailing zeros kept.</summary>
    static int Precision(decimal d) => Math.Max(1, Math.Abs(d).ToString(Inv).Replace(".", "").TrimStart('0').Length);

    /// <summary>Base-10 scale: |d| = 0.ddd x 10^scale (123.4 -> 3, 0.012 -> -1); 0 for zero.</summary>
    static int Scale(decimal d)
    {
        var a = Math.Abs(d); var s = 0;
        if (a == 0) return 0;
        if (a >= 1) for (; a >= 1; a /= 10) s++;
        else for (; a < 0.1m; a *= 10) s--;
        return s;
    }

    static decimal Pow10(int n) { var p = 1m; for (var i = 0; i < Math.Abs(n); i++) p *= 10; return n < 0 ? 1 / p : p; }

    /// <summary>Rounds to <paramref name="places"/> digits after the point (negative = before it), half away from zero.</summary>
    static decimal RoundPlaces(decimal d, int places) => places >= 0
        ? Math.Round(d, Math.Min(places, 28), MidpointRounding.AwayFromZero)
        : Math.Round(d / Pow10(-places), MidpointRounding.AwayFromZero) * Pow10(-places);

    /// <summary>setPrecision: rounds to <paramref name="digits"/> significant digits, or pads with trailing zeros (decimal keeps them).</summary>
    static decimal WithPrecision(decimal d, int digits)
    {
        var places = digits - Scale(d);
        var r = RoundPlaces(d, places);
        if (places <= 0 || places > 28) return r;
        try { return r + new decimal(0, 0, 0, false, (byte)places); } catch (OverflowException) { return r; }
    }

    /// <summary>Math through double. shortcut: about 15 digits instead of the value's precision; use series in decimal if a game needs more.</summary>
    Val Dbl(Func<double, double> f, decimal d)
    {
        var r = f((double)d);
        if (double.IsNaN(r) || double.IsInfinity(r) || Math.Abs(r) > (double)decimal.MaxValue) throw Fatal("BigNumber: result out of range");
        return NewBig((decimal)r);
    }

    Val? BigMethod(int ix, decimal v, int argc)
    {
        switch (ix)
        {
            case 0: return NewStr(FormatBig(v, ArgInt(0, argc, -1), ArgInt(1, argc, 0), ArgInt(2, argc, -1), ArgInt(3, argc, -1),
                ArgInt(4, argc, -1), argc > 5 && NArg(5).T != T3Type.Nil ? ToText(NArg(5)) : " "));
            case 1: { var o = BigOf(NArg(0)); var p = Math.Min(Precision(v), Precision(o)); return Val.Bool(WithPrecision(v, p) == WithPrecision(o, p)); }   // equalRound
            case 2: return Val.Int(Precision(v));
            case 3: return NewBig(WithPrecision(v, IntOf(NArg(0))));
            case 4: return NewBig(v - Math.Truncate(v));
            case 5: return NewBig(Math.Truncate(v));
            case 6: return NewBig(RoundPlaces(v, IntOf(NArg(0))));
            case 7: return NewBig(Math.Abs(v));
            case 8: return NewBig(Math.Ceiling(v));
            case 9: return NewBig(Math.Floor(v));
            case 10: return Val.Int(Scale(v));
            case 11: return NewBig(v * Pow10(IntOf(NArg(0))));
            case 12: return NewBig(-v);
            case 13: return NewBig(BigOf(NArg(0)) < 0 ? -Math.Abs(v) : Math.Abs(v));   // copySignFrom
            case 14: return Val.Bool(v < 0);
            case 15:   // divideBy: [truncated quotient, remainder]
            {
                var x = BigOf(NArg(0));
                if (x == 0) throw Fatal("division by zero");
                var q = Math.Truncate(v / x);
                return NewList([NewBig(q), NewBig(v - q * x)]);
            }
            case 16: return Dbl(Math.Sin, v);
            case 17: return Dbl(Math.Cos, v);
            case 18: return Dbl(Math.Tan, v);
            case 19: return NewBig(v * BigPi / 180);
            case 20: return NewBig(v * 180 / BigPi);
            case 21: return Dbl(Math.Asin, v);
            case 22: return Dbl(Math.Acos, v);
            case 23: return Dbl(Math.Atan, v);
            case 24: return v < 0 ? throw Fatal("BigNumber: square root of a negative number") : Dbl(Math.Sqrt, v);
            case 25: return v <= 0 ? throw Fatal("BigNumber: logarithm of a non-positive number") : Dbl(Math.Log, v);
            case 26: return Dbl(Math.Exp, v);
            case 27: return v <= 0 ? throw Fatal("BigNumber: logarithm of a non-positive number") : Dbl(Math.Log10, v);
            case 28:   // raiseToPower: whole exponents exactly, others through double
            {
                var x = BigOf(NArg(0));
                if (x != Math.Truncate(x) || Math.Abs(x) > 1000) return Dbl(b => Math.Pow(b, (double)x), v);
                var r = 1m;
                try { for (var i = 0; i < Math.Abs(x); i++) r *= v; } catch (OverflowException) { throw Fatal("BigNumber: result out of range"); }
                return NewBig(x < 0 ? (r == 0 ? throw Fatal("division by zero") : 1 / r) : r);
            }
            case 29: return Dbl(Math.Sinh, v);
            case 30: return Dbl(Math.Cosh, v);
            case 31: return Dbl(Math.Tanh, v);
            case 32: return BigConst(BigPi, argc);   // getPi, also callable on an instance
            case 33: return BigConst(BigE, argc);    // getE
            case 34: return Val.Int(1);   // numType: NumTypeNum (decimal has no NaN or infinity)
            default: return null;
        }
    }

    const decimal BigPi = 3.1415926535897932384626433833m, BigE = 2.7182818284590452353602874714m;

    /// <summary>BigNumber.getPi(digits) / getE(digits) (class methods).</summary>
    Val BigConst(decimal c, int argc) => NewBig(argc > 0 && NArg(0).T == T3Type.Int ? WithPrecision(c, Math.Min(IntOf(NArg(0)), 28)) : c);

    /// <summary>formatString(maxDigits, flags, wholePlaces, fracDigits, expDigits, leadFiller); -1 = not given.
    /// Flags: 1 sign, 2 exponential, 4 exponent sign, 8 leading zero, 0x10 point, 0x20 commas, 0x40 space for positive,
    /// 0x80 European style, 0x100 compact, 0x200 max digits count significant digits only, 0x400 keep trailing zeros.</summary>
    internal static string FormatBig(decimal v, int maxDigits, int flags, int wholePlaces, int fracDigits, int expDigits, string filler)
    {
        var neg = v < 0; var a = Math.Abs(v);
        var scale = Scale(a);
        var keepZeros = (flags & 0x400) != 0 || fracDigits >= 0;
        var useExp = (flags & 2) != 0
            || (maxDigits >= 0 && fracDigits < 0 && scale > maxDigits)
            || ((flags & 0x100) != 0 && a != 0 && (scale - 1 < -4 || scale - 1 >= (maxDigits >= 0 ? maxDigits : Precision(a))));
        string body, pad = "";
        if (useExp)
        {
            var exp = a == 0 ? 0 : scale - 1;
            var digits = Math.Max(0, fracDigits >= 0 ? fracDigits : maxDigits >= 0 ? maxDigits - 1 : Precision(a) - 1);
            var mant = Math.Round(a / Pow10(exp), Math.Min(digits, 27), MidpointRounding.AwayFromZero);
            if (mant >= 10) { mant /= 10; exp++; }
            body = Digits(mant, digits, keepZeros, flags | 8) + "e" + (exp < 0 ? "-" : (flags & 4) != 0 ? "+" : "")
                + Math.Abs(exp).ToString(Inv).PadLeft(Math.Max(1, expDigits), '0');
        }
        else
        {
            var places = fracDigits >= 0 ? fracDigits
                : maxDigits >= 0 ? Math.Max(0, maxDigits - ((flags & 0x200) != 0 || scale > 0 ? scale : 0))
                : Math.Max(0, Precision(a) - scale);
            body = Digits(RoundPlaces(a, Math.Min(places, 28)), places, keepZeros, flags);
            var whole = body.IndexOf((flags & 0x80) != 0 ? ',' : '.') is var p and >= 0 ? p : body.Length;
            if (whole < wholePlaces) pad = string.Concat(Enumerable.Repeat(filler.Length > 0 ? filler[..1] : " ", wholePlaces - whole));
        }
        return pad + (neg ? "-" : (flags & 1) != 0 ? "+" : (flags & 0x40) != 0 ? " " : "") + body;   // filler before the sign, like the reference
    }

    /// <summary>Plain digits of a non-negative value with up to <paramref name="places"/> fraction digits.</summary>
    static string Digits(decimal a, int places, bool keepZeros, int flags)
    {
        var s = a.ToString("F" + Math.Min(places, 28), Inv);
        var dot = s.IndexOf('.');
        string whole = dot < 0 ? s : s[..dot], frac = dot < 0 ? "" : s[(dot + 1)..];
        if (!keepZeros) frac = frac.TrimEnd('0');
        if (whole == "0" && (flags & 8) == 0 && frac.Length > 0) whole = "";
        var euro = (flags & 0x80) != 0;
        if ((flags & 0x20) != 0) whole = Group(whole, true).Replace(',', euro ? '.' : ',');
        var point = frac.Length > 0 || (flags & 0x10) != 0;
        return whole + (point ? (euro ? "," : ".") : "") + frac;
    }

    // ── tads-gen conversions ──────────────────────────────────────────────
    /// <summary>toNumber(val, radix = 10): integers and BigNumbers unchanged, true/nil = 1/0; strings are parsed up to the first
    /// non-number character (radix 10 with a point or exponent, or too large for an integer, gives a BigNumber).</summary>
    Val ToNumber(Val v, int radix)
    {
        if (v.T == T3Type.Int || Get(v) is T3BigObj) return v;
        if (v.T == T3Type.True) return Val.Int(1);
        if (v.T == T3Type.Nil) return Val.Int(0);
        var s = (Str(v) ?? throw Fatal($"toNumber: {Describe(v)}")).Trim();
        if (s == "true") return Val.Int(1);
        if (s == "nil") return Val.Int(0);
        return ParseNumber(s, radix) switch
        {
            int i => Val.Int(i),
            decimal d => NewBig(d),
            _ => throw Fatal("toNumber: numeric overflow"),
        };
    }

    /// <summary>Number at the start of a trimmed string: int, decimal, or null on overflow; no digits = 0.</summary>
    internal static object? ParseNumber(string s, int radix)
    {
        if (radix is < 2 or > 36) radix = 10;
        var p = 0; var neg = false;
        if (p < s.Length && s[p] is '+' or '-') neg = s[p++] == '-';
        var start = p;
        static int Dig(char c) => c is >= '0' and <= '9' ? c - '0' : char.ToLowerInvariant(c) is var l and >= 'a' and <= 'z' ? l - 'a' + 10 : 99;
        while (p < s.Length && Dig(s[p]) < radix) p++;
        var intEnd = p;
        var isFloat = false;
        if (radix == 10)
        {
            if (p < s.Length && s[p] == '.') { isFloat = true; p++; while (p < s.Length && char.IsAsciiDigit(s[p])) p++; }
            if (p < s.Length && s[p] is 'e' or 'E')
            {
                var q = p + 1;
                if (q < s.Length && s[q] is '+' or '-') q++;
                if (q < s.Length && char.IsAsciiDigit(s[q])) { isFloat = true; p = q; while (p < s.Length && char.IsAsciiDigit(s[p])) p++; }
            }
        }
        if (isFloat)
            return decimal.TryParse(s[..p], NumberStyles.Float, Inv, out var d) ? d
                : double.TryParse(s[..p], NumberStyles.Float, Inv, out var dd) && Math.Abs(dd) < (double)decimal.MaxValue ? (decimal)dd : null;
        decimal acc = 0;
        try { for (var i = start; i < intEnd; i++) acc = acc * radix + Dig(s[i]); } catch (OverflowException) { return null; }
        if (neg) acc = -acc;
        return acc is >= int.MinValue and <= int.MaxValue ? (int)acc : radix == 10 ? acc : null;
    }

    /// <summary>toInteger(val, radix = 10): like toNumber, BigNumbers rounded; out of range is an error.</summary>
    Val ToInteger(Val v, int radix)
    {
        var n = ToNumber(v, radix);
        if (n.T == T3Type.Int) return n;
        var r = Math.Round(BigOf(n), MidpointRounding.AwayFromZero);
        return r is >= int.MinValue and <= int.MaxValue ? Val.Int((int)r) : throw Fatal("toInteger: numeric overflow");
    }

    /// <summary>makeString(val, count = 1): a string repeated, a Unicode character (integer), or a list of characters.</summary>
    Val MakeString(Val v, int count)
    {
        if (count < 0) throw Fatal("makeString: negative repeat count");
        var unit = v.T == T3Type.Int ? char.ConvertFromUtf32(v.N)
            : Seq(v) is { } l ? string.Concat(l.Select(c => char.ConvertFromUtf32(IntOf(c))))
            : ToText(v);
        return NewStr(new StringBuilder(unit.Length * count).Insert(0, unit, count).ToString());
    }

    // ── sprintf ───────────────────────────────────────────────────────────
    Val Sprintf(int argc) => NewStr(FormatPrintf(ToText(NArg(0)), Enumerable.Range(1, argc - 1).Select(NArg).ToList(),
        ToText, v => BigOf(ToNumber(v, 10)), v => ToInteger(v, 10).N));

    /// <summary>sprintf: %[n$][flags -+ 0#,][width][.precision]type, types d i u x X o b e E f g G s c r R and %%.
    /// shortcut: C printf semantics for these codes only; add further TADS codes when a game uses them.</summary>
    internal static string FormatPrintf(string fmt, List<Val> args, Func<Val, string> text, Func<Val, decimal> num, Func<Val, int> integer)
    {
        var sb = new StringBuilder();
        var next = 0;
        for (var i = 0; i < fmt.Length; i++)
        {
            if (fmt[i] != '%' || i + 1 >= fmt.Length) { sb.Append(fmt[i]); continue; }
            var start = i++;
            if (fmt[i] == '%') { sb.Append('%'); continue; }
            var j = i; while (j < fmt.Length && char.IsAsciiDigit(fmt[j])) j++;
            var argIx = -1;
            if (j < fmt.Length && j > i && fmt[j] == '$') { argIx = int.Parse(fmt[i..j], Inv) - 1; i = j + 1; }
            bool left = false, plus = false, space = false, zero = false, alt = false, group = false;
            for (; i < fmt.Length && "-+ 0#,".Contains(fmt[i]); i++)
                switch (fmt[i])
                {
                    case '-': left = true; break;
                    case '+': plus = true; break;
                    case ' ': space = true; break;
                    case '0': zero = true; break;
                    case '#': alt = true; break;
                    default: group = true; break;
                }
            var width = 0; for (; i < fmt.Length && char.IsAsciiDigit(fmt[i]); i++) width = width * 10 + fmt[i] - '0';
            var prec = -1;
            if (i < fmt.Length && fmt[i] == '.') { prec = 0; for (i++; i < fmt.Length && char.IsAsciiDigit(fmt[i]); i++) prec = prec * 10 + fmt[i] - '0'; }
            if (i >= fmt.Length) { sb.Append(fmt[start..]); break; }
            var type = fmt[i];
            if (!"diuxXobeEfgGscrR".Contains(type)) { sb.Append(fmt[start..(i + 1)]); continue; }
            var ix = argIx >= 0 ? argIx : next++;
            var arg = ix < args.Count ? args[ix] : Val.Nil;
            string s; var numeric = true; var negative = false;
            switch (type)
            {
                case 'd' or 'i':
                {
                    var n = Math.Round(num(arg), MidpointRounding.AwayFromZero);
                    negative = n < 0;
                    s = Group(Math.Abs(n).ToString("0", Inv), group);
                    if (prec >= 0) s = s.PadLeft(prec, '0');
                    break;
                }
                case 'u': s = Group(((uint)integer(arg)).ToString(Inv), group); break;
                case 'x' or 'X' or 'o' or 'b':
                {
                    var n = (uint)integer(arg);
                    s = type == 'b' ? Convert.ToString(n, 2) : type == 'o' ? Convert.ToString(n, 8) : n.ToString(type == 'x' ? "x" : "X", Inv);
                    if (prec >= 0) s = s.PadLeft(prec, '0');
                    if (alt && n != 0) s = (type == 'o' ? "0" : type == 'b' ? "0b" : type == 'x' ? "0x" : "0X") + s;
                    break;
                }
                case 'e' or 'E' or 'f' or 'g' or 'G':
                {
                    var d = num(arg); negative = d < 0;
                    s = FloatFormat(Math.Abs(d), type, prec < 0 ? 6 : prec, alt);
                    if (group && type == 'f') { var p = s.IndexOf('.'); s = Group(p < 0 ? s : s[..p], true) + (p < 0 ? "" : s[p..]); }
                    break;
                }
                case 'c': numeric = false; s = arg.T == T3Type.Int ? char.ConvertFromUtf32(arg.N) : text(arg); break;
                case 'r' or 'R': numeric = false; s = Roman(integer(arg)); if (type == 'r') s = s.ToLowerInvariant(); break;
                default: numeric = false; s = text(arg); if (prec >= 0 && s.Length > prec) s = s[..prec]; break;
            }
            var sign = numeric ? (negative ? "-" : plus ? "+" : space ? " " : "") : "";
            var pad = Math.Max(0, width - s.Length - sign.Length);
            sb.Append(left ? sign + s + new string(' ', pad)
                : zero && numeric ? sign + new string('0', pad) + s
                : new string(' ', pad) + sign + s);
        }
        return sb.ToString();
    }

    static string Group(string digits, bool on)
    {
        if (!on || digits.Length <= 3) return digits;
        var sb = new StringBuilder();
        for (var i = 0; i < digits.Length; i++) { if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append(','); sb.Append(digits[i]); }
        return sb.ToString();
    }

    /// <summary>C printf %e %f %g for a non-negative value.</summary>
    static string FloatFormat(decimal a, char type, int prec, bool alt)
    {
        string Exp(int p)
        {
            var e = a == 0 ? 0 : Scale(a) - 1;
            var m = Math.Round(a / Pow10(e), Math.Min(p, 27), MidpointRounding.AwayFromZero);
            if (m >= 10) { m /= 10; e++; }
            var ms = m.ToString("F" + Math.Min(p, 28), Inv) + (alt && p == 0 ? "." : "");
            return ms + (char.IsUpper(type) ? "E" : "e") + (e < 0 ? "-" : "+") + Math.Abs(e).ToString("00", Inv);
        }
        string Fix(int p) => RoundPlaces(a, Math.Min(p, 28)).ToString("F" + Math.Min(p, 28), Inv) + (alt && p == 0 ? "." : "");
        if (type == 'f') return Fix(prec);
        if (type is 'e' or 'E') return Exp(prec);
        // g / G: P significant digits; exponent X: P > X >= -4 -> %f with P-1-X digits, else %e with P-1
        var pp = prec == 0 ? 1 : prec;
        var x = a == 0 ? 0 : Scale(WithPrecision(a, pp)) - 1;
        var r = x < -4 || x >= pp ? Exp(pp - 1) : Fix(pp - 1 - x);
        if (alt) return r;
        var ei = r.IndexOfAny(['e', 'E']);
        string mant = ei < 0 ? r : r[..ei], tail = ei < 0 ? "" : r[ei..];
        if (mant.Contains('.')) mant = mant.TrimEnd('0').TrimEnd('.');
        return mant + tail;
    }

    static string Roman(int n)
    {
        if (n is <= 0 or > 4999) return n.ToString(Inv);
        (int V, string S)[] t = [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];
        var sb = new StringBuilder();
        foreach (var (v, s) in t) for (; n >= v; n -= v) sb.Append(s);
        return sb.ToString();
    }
}
