using System.Buffers.Binary;
using System.Text;

namespace Skald.Tads;

/// <summary>T3 datatype codes (T3 spec, Machine Model / Portable Binary Encoding).</summary>
public enum T3Type : byte
{
    Nil = 1, True = 2, Obj = 5, Prop = 6, Int = 7, SString = 8, DString = 9, List = 10,
    CodeOfs = 11, FuncPtr = 12, Empty = 13, Enum = 15, BifPtr = 16,
}

/// <summary>A VM value. N holds the integer, object ID, property ID, pool offset or code offset.</summary>
public readonly record struct Val(T3Type T, int N)
{
    public static readonly Val Nil = new(T3Type.Nil, 0), True = new(T3Type.True, 0);
    public static Val Int(int n) => new(T3Type.Int, n);
    public static Val Obj(int id) => new(T3Type.Obj, id);
    public static Val Bool(bool b) => b ? True : Nil;
    public bool IsTrue => !(T == T3Type.Nil || (T == T3Type.Int && N == 0));
}

/// <summary>Raised by the VM for a THROW; bytecode exception handlers can catch it. Cause = the VM error it was made from.</summary>
public sealed class T3ThrowException(Val obj, T3FatalException? cause = null) : Exception("T3 exception")
{
    public Val Obj { get; } = obj;
    public T3FatalException? Cause { get; } = cause;
}

/// <summary>Unsupported feature or VM error. ErrNo != 0: a run-time error (vmerrnum.h number) that the program can catch as
/// RuntimeError; 0: unsupported or internal, execution stops. Text = the message without the diagnostic position.</summary>
public sealed class T3FatalException(string msg, string text, int errNo) : Exception(msg)
{
    public string Text { get; } = text;
    public int ErrNo { get; } = errNo;
}

/// <summary>The host has no more input: the program ends.</summary>
public sealed class T3EndOfInputException() : Exception("end of input");

public abstract class T3Obj { public int Meta = -1; }
public sealed class T3TadsObj : T3Obj
{
    public int[] Supers = [];
    public Dictionary<ushort, Val> Props = [];
    public bool IsClass;
    internal List<int>? Linear;   // cached inheritance search order
}
public sealed class T3StrObj(string s) : T3Obj { public readonly string S = s; }
public sealed class T3ListObj(List<Val> items) : T3Obj { public readonly List<Val> Items = items; }
public sealed class T3CtxObj(Val self, Val target, Val definer, Val prop) : T3Obj
{ public readonly Val Self = self, Target = target, Definer = definer, Prop = prop; }
/// <summary>Iterator over a snapshot of a collection (ITERNEXT).</summary>
public sealed class T3IterObj(List<Val> items, List<Val>? keys = null) : T3Obj
{ public readonly List<Val> Items = items; public readonly List<Val>? Keys = keys; public int Pos; }
/// <summary>Vector: mutable list.</summary>
public sealed class T3VecObj(List<Val> items) : T3Obj { public readonly List<Val> Items = items; }
/// <summary>LookupTable: keys compare like EQ (strings by text), insertion order kept.</summary>
public sealed class T3TableObj : T3Obj { public readonly Dictionary<object, (Val Key, Val Val)> Map = []; public Val Default = Val.Nil; }
/// <summary>BigNumber as .NET decimal. shortcut: 28 digits, no NaN/infinity; use an own BCD type if a game needs more.</summary>
public sealed class T3BigObj(decimal v) : T3Obj { public readonly decimal V = v; }
/// <summary>ByteArray: fixed-size array of bytes, 1-based in the program.</summary>
public sealed class T3ByteObj(byte[] b) : T3Obj { public readonly byte[] B = b; }
/// <summary>CharacterSet: the name as given; Enc is null for an unknown character set.</summary>
public sealed class T3CharsetObj(string name) : T3Obj { public readonly string Name = name; public readonly System.Text.Encoding? Enc = T3Vm.EncodingByName(name); }
/// <summary>StringBuffer: mutable text.</summary>
public sealed class T3StrBufObj : T3Obj { public readonly StringBuilder B = new(); }
/// <summary>IntrinsicClass object (e.g. List, Vector): its metaclass and the modifier object with byte-code methods added by the program.</summary>
public sealed class T3ClassObj(int metaIdx, int modObj) : T3Obj { public readonly int MetaIdx = metaIdx, ModObj = modObj; }
/// <summary>Object of a metaclass without implementation yet; keeps its image data.</summary>
public sealed class T3OpaqueObj(byte[] data) : T3Obj { public readonly byte[] Data = data; }

/// <summary>
/// T3 virtual machine: byte-code interpreter written from the published T3 VM specification.
/// Native callbacks into byte code run in a nested loop (return address -1 marks the boundary).
/// </summary>
public sealed partial class T3Vm
{
    readonly T3Image _img;
    readonly byte[] _code, _const;
    readonly int _hdrSize;
    readonly Dictionary<int, T3Obj> _objs = [];
    int _nextId;
    readonly Val[] _stk = new Val[65536];
    int _sp, _fp, _ip, _ep;
    Val _r0 = Val.Nil;
    int? _varArgc;
    bool _exit;
    Val _sayFunc = Val.Nil;
    ushort _sayMethod;
    readonly ushort _propNotDefined, _constructor, _objectCallProp;
    int _lastProp;
    readonly Func<Val, int, Val>?[][] _bif;   // per FNSD entry, per function index (args on stack, arg0 on top)
    readonly int _metaString = -1, _metaList = -1, _metaObject = -1;

    public Action<string>? Output;
    public long Steps { get; private set; }
    long _stepsAtInput;
    /// <summary>Diagnosis for hangs (env TADS_STEP_LIMIT): stops with the call chain when one command runs longer than this.</summary>
    static readonly long StepLimit = long.TryParse(Environment.GetEnvironmentVariable("TADS_STEP_LIMIT"), out var l) ? l : -1;

    public T3Vm(T3Image img)
    {
        _img = img; _code = img.CodePool; _const = img.ConstPool; _hdrSize = img.Entry.MethodHeaderSize;
        for (var i = 0; i < img.Metaclasses.Count; i++)
        {
            var n = img.Metaclasses[i].Name.Split('/')[0];
            if (n == "string") _metaString = i; else if (n == "list") _metaList = i; else if (n == "tads-object") _metaObject = i;
        }
        foreach (var o in img.Objects) { _objs[(int)o.Id] = LoadObject(o); _nextId = Math.Max(_nextId, (int)o.Id + 1); }
        _propNotDefined = SymProp("propNotDefined"); _constructor = SymProp("Constructor"); _objectCallProp = SymProp("ObjectCallProp");
        _lastProp = img.Symbols.TryGetValue("LastProp", out var lp) ? (int)lp.Raw : 0xFFFE;
        _bif = img.FunctionSets.Select(BuiltinSet).ToArray();
        TakeInitialSnapshot();
    }

    ushort SymProp(string name) => _img.Symbols.TryGetValue(name, out var v) && v.Type == (byte)T3Type.Prop ? (ushort)v.Raw : (ushort)0;

    T3Obj LoadObject(T3StaticObject o)
    {
        var name = _img.Metaclasses[o.MetaclassIndex].Name.Split('/')[0];
        var d = o.Data;
        T3Obj obj = name switch
        {
            "tads-object" or "int-class-mod" => LoadTadsObj(d),   // modifier objects (modify String ...) share the TadsObject format
            "string" => new T3StrObj(Encoding.UTF8.GetString(d, 2, BinaryPrimitives.ReadUInt16LittleEndian(d))),
            "list" => new T3ListObj(ReadList(d, 0)),
            // UINT2 allocated, UINT2 used, then DATA_HOLDERs (derived from image data, checked by length)
            "vector" or "anon-func-ptr" when d.Length >= 4 && d.Length == 4 + 5 * U2(d, 2) => new T3VecObj(ReadList(d, 2)),
            "lookuptable" or "weakreflookuptable" => LoadTable(d),
            "bignumber" when d.Length >= 5 => LoadBig(d),
            "bytearray" when d.Length >= 4 && d.Length - 4 == I4(d, 0) => new T3ByteObj(d[4..]),   // UINT4 length, then the bytes
            "character-set" when d.Length >= 2 && d.Length - 2 == U2(d, 0) => new T3CharsetObj(System.Text.Encoding.UTF8.GetString(d, 2, d.Length - 2)),   // UINT2 length, name
            "dictionary2" => LoadDict(d),
            "grammar-production" => LoadGram(d),
            "string-comparator" => LoadStrComp(d),
            "regex-pattern" when d.Length >= 5 => new T3RexObj(Str(Holder(d, 0)) ?? ""),
            "intrinsic-class" when d.Length >= 8 => RegisterClass(o.Id, new T3ClassObj(U2(d, 2), I4(d, 4))),
            _ => new T3OpaqueObj(d),
        };
        obj.Meta = o.MetaclassIndex;
        return obj;
    }

    /// <summary>BigNumber image data: UINT2 digits, INT2 exponent, BYTE flags (1 sign, 8 zero), BCD mantissa after an implicit point.</summary>
    static T3BigObj LoadBig(byte[] d)
    {
        int digits = U2(d, 0), exp = (short)U2(d, 2), flags = d[4];
        if ((flags & 6) != 0) throw new FormatException("BigNumber NaN/infinity not supported");
        if ((flags & 8) != 0) return new T3BigObj(0m);
        var s = new System.Text.StringBuilder("0.");
        for (var i = 0; i < digits; i++) s.Append((char)('0' + ((d[5 + i / 2] >> (i % 2 == 0 ? 4 : 0)) & 0xF)));
        var v = decimal.Parse(s.ToString(), System.Globalization.CultureInfo.InvariantCulture);
        for (; exp > 0; exp--) v *= 10;
        for (; exp < 0; exp++) v /= 10;
        return new T3BigObj((flags & 1) != 0 ? -v : v);
    }

    /// <summary>Decimal value when either operand is a BigNumber (integers are promoted), else null.</summary>
    (decimal, decimal)? Big(Val a, Val b)
    {
        decimal? D(Val v) => Get(v) is T3BigObj big ? big.V : v.T == T3Type.Int ? v.N : null;
        return (Get(a) is T3BigObj || Get(b) is T3BigObj) && D(a) is { } x && D(b) is { } y ? (x, y) : null;
    }
    Val NewBig(decimal v) { var o = new T3BigObj(v); var r = NewObj(o); o.Meta = MetaIndex("bignumber"); return r; }

    readonly Dictionary<int, int> _classOf = [];   // metaclass index -> IntrinsicClass object
    T3Obj RegisterClass(uint id, T3ClassObj c) { _classOf[c.MetaIdx] = (int)id; return c; }

    /// <summary>LookupTable image data: bucket count, value count, first free, bucket heads, then (key, value, next) entries.</summary>
    T3TableObj LoadTable(byte[] d)
    {
        var t = new T3TableObj();
        int buckets = U2(d, 0), n = U2(d, 2), p = 6 + 2 * buckets;
        for (var i = 0; i < n && p + 12 <= d.Length; i++, p += 12)
        {
            var k = Holder(d, p);
            if (k.T is not (T3Type.Empty or 0)) t.Map[Key(k)] = (k, Holder(d, p + 5));
        }
        return t;
    }

    static T3TadsObj LoadTadsObj(byte[] d)
    {
        int nSup = U2(d, 0), nProp = U2(d, 2);
        var o = new T3TadsObj { IsClass = (U2(d, 4) & 1) != 0, Supers = new int[nSup] };
        for (var i = 0; i < nSup; i++) o.Supers[i] = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(6 + 4 * i));
        var p = 6 + 4 * nSup;
        for (var i = 0; i < nProp; i++, p += 7) o.Props[(ushort)U2(d, p)] = Holder(d, p + 2);
        return o;
    }

    static int U2(byte[] b, int p) => b[p] | b[p + 1] << 8;
    static int I4(byte[] b, int p) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p));
    static Val Holder(byte[] b, int p)
    {
        var t = (T3Type)b[p]; var raw = I4(b, p + 1);
        return t switch { T3Type.Prop => new(t, raw & 0xFFFF), T3Type.Nil or T3Type.True or T3Type.Empty => new(t, 0), _ => new(t, raw) };
    }
    static List<Val> ReadList(byte[] b, int p)
    {
        var n = U2(b, p); var l = new List<Val>(n);
        for (var i = 0; i < n; i++) l.Add(Holder(b, p + 2 + 5 * i));
        return l;
    }

    // ── values ────────────────────────────────────────────────────────────
    public T3Obj? Get(Val v) => v.T == T3Type.Obj && _objs.TryGetValue(v.N, out var o) ? o : null;
    public string? Str(Val v) => v.T is T3Type.SString or T3Type.DString
        ? Encoding.UTF8.GetString(_const, v.N + 2, U2(_const, v.N))
        : Get(v) is T3StrObj s ? s.S : null;
    public List<Val>? Lst(Val v) => v.T == T3Type.List ? ReadList(_const, v.N) : Get(v) is T3ListObj l ? l.Items : null;
    public Val NewObj(T3Obj o)
    {
        o.Meta = o switch
        {
            T3StrObj => _metaString, T3ListObj => _metaList, T3TadsObj => _metaObject,
            T3VecObj => MetaIndex("vector"), T3TableObj => MetaIndex("lookuptable"), T3IterObj => MetaIndex("iterator"), T3ByteObj => MetaIndex("bytearray"), T3CharsetObj => MetaIndex("character-set"),
            _ => -1,
        };
        _objs[_nextId] = o;
        return Val.Obj(_nextId++);
    }
    int _metaAnonFn => MetaIndex("anon-func-ptr");
    int MetaIndex(string name) => _img.Metaclasses.FindIndex(m => m.Name.Split('/')[0] == name);
    /// <summary>List or Vector elements (the live Vector list), else null.</summary>
    public List<Val>? Seq(Val v) => Get(v) is T3VecObj vec && vec.Meta != _metaAnonFn ? vec.Items : Lst(v);   // anonymous functions are no sequence
    /// <summary>Lookup key: strings by text, everything else by value.</summary>
    object Key(Val v) => Str(v) is { } s ? s : v;
    public Val NewStr(string s) => NewObj(new T3StrObj(s));
    public Val NewList(List<Val> l) => NewObj(new T3ListObj(l));

    public string ToText(Val v) => Str(v) ?? (Get(v) as T3StrBufObj)?.B.ToString()
        ?? (Get(v) as T3BigObj)?.V.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? v.T switch
    {
        T3Type.Int => v.N.ToString(System.Globalization.CultureInfo.InvariantCulture),
        T3Type.Nil => "nil", T3Type.True => "true",
        _ => throw Fatal($"cannot convert {Describe(v)} to string"),
    };

    public bool Eq(Val a, Val b)
    {
        if (a == b) return true;
        if (Big(a, b) is var (x, y)) return x == y;
        if (Str(a) is { } sa) return Str(b) is { } sb && sa == sb;
        if (Lst(a) is { } la)
        {
            if (Lst(b) is not { } lb || la.Count != lb.Count) return false;
            for (var i = 0; i < la.Count; i++) if (!Eq(la[i], lb[i])) return false;
            return true;
        }
        return false;
    }

    int Cmp(Val a, Val b)
    {
        if (a.T == T3Type.Int && b.T == T3Type.Int) return a.N.CompareTo(b.N);
        if (Big(a, b) is var (x, y)) return x.CompareTo(y);
        if (Str(a) is { } sa && Str(b) is { } sb) return string.CompareOrdinal(sa, sb);
        throw Fatal($"invalid comparison {a.T}/{b.T}");
    }

    Val Add(Val a, Val b)
    {
        if (a.T == T3Type.Int && b.T == T3Type.Int) return Val.Int(a.N + b.N);
        if (Big(a, b) is var (x, y)) return NewBig(x + y);
        if (Str(a) is { } s) return NewStr(s + ToText(b));
        if (Lst(a) is { } l) return NewList([.. l, .. Lst(b) ?? [b]]);
        if (Get(a) is T3VecObj v && v.Meta != _metaAnonFn) return NewObj(new T3VecObj([.. v.Items, .. Seq(b) ?? [b]]));
        return Overload(a, "operator +", b) ?? throw Fatal($"ADD {Describe(a)}+{Describe(b)}");
    }

    Val Sub(Val a, Val b)
    {
        if (a.T == T3Type.Int && b.T == T3Type.Int) return Val.Int(a.N - b.N);
        if (Big(a, b) is var (x, y)) return NewBig(x - y);
        if (Lst(a) is { } l) { var rm = Lst(b) ?? [b]; return NewList(l.Where(x => !rm.Any(r => Eq(x, r))).ToList()); }
        if (Get(a) is T3VecObj v && v.Meta != _metaAnonFn) { var rm = Seq(b) ?? [b]; return NewObj(new T3VecObj(v.Items.Where(x => !rm.Any(r => Eq(x, r))).ToList())); }
        return Overload(a, "operator -", b) ?? throw Fatal($"SUB {Describe(a)}-{Describe(b)}");
    }

    /// <summary>Operator overloading: calls the left object's "operator x" method with the right operand.</summary>
    Val? Overload(Val a, string op, params Val[] args)
    {
        var prop = SymProp(op);
        if (a.T != T3Type.Obj || Get(a) is not T3TadsObj || prop == 0) return null;
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        return Nested(() => CallProp(a, prop, args.Length, ret: -1));
    }

    /// <summary>Integer operator, or the left object's "operator x" method.</summary>
    Val IntOp(Val a, Val b, string op, Func<int, int, int> f) =>
        a.T == T3Type.Int && b.T == T3Type.Int ? Val.Int(f(a.N, b.N))
        : Overload(a, op, b) ?? throw Fatal($"{op}: {Describe(a)}, {Describe(b)}");

    int NonZero(int n) => n != 0 ? n : throw Fatal("division by zero");

    Val Peek(int n) => _stk[_sp - 1 - n];
    int IntOf(Val v) => v.T == T3Type.Int ? v.N : throw Fatal($"integer required, got {v.T}");

    Val Index(Val c, Val i)
    {
        if (((Get(c) as T3VecObj)?.Items ?? Lst(c)) is { } l) { var n = IntOf(i); return n >= 1 && n <= l.Count ? l[n - 1] : throw Fatal("index out of range"); }
        if (Get(c) is T3TableObj t) return t.Map.TryGetValue(Key(i), out var e) ? e.Val : t.Default;
        if (Get(c) is T3ByteObj ba) return Val.Int(ba.B[ByteIndex(ba, IntOf(i), 1)]);
        return Overload(c, "operator []", i) ?? throw Fatal($"INDEX on {Describe(c)}");
    }

    Val SetIndex(Val c, Val i, Val v)
    {
        if (Lst(c) is { } l)
        {
            var n = IntOf(i);
            if (n < 1) throw Fatal("index out of range");
            var copy = new List<Val>(l);
            while (copy.Count < n) copy.Add(Val.Nil);
            copy[n - 1] = v;
            return NewList(copy);
        }
        if (Get(c) is T3VecObj vec)
        {
            var n = IntOf(i);
            if (n < 1) throw Fatal("index out of range");
            while (vec.Items.Count < n) vec.Items.Add(Val.Nil);
            vec.Items[n - 1] = v;
            return c;
        }
        if (Get(c) is T3TableObj t) { t.Map[Key(i)] = (i, v); return c; }
        if (Get(c) is T3ByteObj ba) { ba.B[ByteIndex(ba, IntOf(i), 1)] = ByteValue(v); return c; }
        return Overload(c, "operator []=", i, v) ?? throw Fatal($"SETIND on {Describe(c)}");   // returns the new container value
    }

    string Describe(Val v) => Get(v) is { } o ? (o.Meta >= 0 ? _img.Metaclasses[o.Meta].Name : o.GetType().Name) : v.T.ToString();
    string _lastNative = "";
    T3FatalException Fatal(string m) => new($"{m} (ip 0x{_ip:X}, method 0x{_ep:X}, callers {CallChain()}, last native {_lastNative})", m, ErrNo(m));

    /// <summary>Run-time error number for a VM error message (vmerrnum.h); 0 = unsupported feature or broken image/VM state.</summary>
    static int ErrNo(string m) =>
        m.Contains("not supported") || m.StartsWith("opcode") || m.StartsWith("stack underflow") || m.StartsWith("bad code offset")
            || m.Contains("saved game") || m.StartsWith("no default output") || m.StartsWith("speculative")
            || m.Contains("not exported") || m.StartsWith("ITERNEXT") || m.StartsWith("PUSHCTXELE") || m.StartsWith("LOADCTX") || m.StartsWith("INHERIT") ? 0
        : m.Contains("division by zero") ? 2008                   // VMERR_DIVIDE_BY_ZERO
        : m.Contains("index out of range") ? 2015                 // VMERR_INDEX_OUT_OF_RANGE
        : m.Contains("numeric overflow") || m.Contains("result out of range") ? 2023   // VMERR_NUM_OVERFLOW
        : m.StartsWith("wrong number of arguments") ? 2201         // VMERR_WRONG_NUM_OF_ARGS
        : m.StartsWith("invalid comparison") ? 2009                // VMERR_INVALID_COMPARISON
        : m.StartsWith("integer required") || m.StartsWith("number required") ? 2004   // VMERR_NUM_VAL_REQD
        : m.Contains("object value required") ? 2010               // VMERR_OBJ_VAL_REQD
        : m.StartsWith("property pointer required") ? 2011         // VMERR_PROPPTR_VAL_REQD
        : m.StartsWith("function pointer required") ? 2013         // VMERR_FUNCPTR_VAL_REQD
        : m.StartsWith("stack overflow") ? 2303                    // VMERR_STACK_OVERFLOW
        : m.StartsWith("byte packing format error") ? 107          // VMERR_PACK_PARSE
        : m.StartsWith("packBytes: more arguments") ? 109          // VMERR_PACK_ARGC_MISMATCH
        : m.Contains("square root") || m.Contains("logarithm") ? 2027   // VMERR_OUT_OF_RANGE
        : 2306;                                                    // VMERR_BAD_VAL_BIF: other bad values or types

    /// <summary>The RuntimeError object for a run-time error (constructor gets the error number, exceptionMessage the text);
    /// null when the error is not catchable or the program exports no RuntimeError class.
    /// shortcut: without RuntimeError the error stays fatal (the reference throws a plain object nothing can catch by class).</summary>
    Val? RuntimeErrorObj(T3FatalException ex)
    {
        // diagnosis: the game only shows the short message, this keeps ip, method and callers
        if (Environment.GetEnvironmentVariable("TADS_ERROR_LOG") is { Length: > 0 } log) File.AppendAllText(log, ex.Message + "\n");
        if (ex.ErrNo == 0 || !_img.Symbols.TryGetValue("RuntimeError", out var c) || c.Type != (byte)T3Type.Obj) return null;
        Push(Val.Int(ex.ErrNo));
        Push(Val.Obj((int)c.Raw));
        New(_metaObject, 2);
        var obj = _r0;
        if (_img.Symbols.TryGetValue("exceptionMessage", out var p) && p.Type == (byte)T3Type.Prop && Get(obj) is T3TadsObj t)
            t.Props[(ushort)p.Raw] = NewStr(ex.Text);
        return obj;
    }

    string CallChain()
    {
        var sb = new StringBuilder();
        for (int f = _fp, n = 0; f >= 10 && n < 12; f = _stk[f].N, n++) sb.Append($"0x{_stk[f - 2].N:X}<-");
        return sb.ToString();
    }

    // ── stack and frames ──────────────────────────────────────────────────
    internal void Push(Val v) { if (_sp >= _stk.Length) throw Fatal("stack overflow"); _stk[_sp++] = v; }
    internal Val Pop() => _sp > 0 ? _stk[--_sp] : throw Fatal("stack underflow");
    /// <summary>Argument i of a native call (arg0 is on top of the stack).</summary>
    public Val NArg(int i) => _stk[_sp - 1 - i];
    Val Self => _stk[_fp - 6];
    Val Definer => _stk[_fp - 7];
    Val TargetObj => _stk[_fp - 8];
    Val TargetProp => _stk[_fp - 9];
    int Argc => _stk[_fp - 1].N;
    ref Val Arg(int i) => ref _stk[_fp - 10 - i];
    ref Val Local(int i) => ref _stk[_fp + 1 + i];

    void Enter(int code, int argc, Val self, Val definer, Val target, Val prop, int ret, Val? invokee = null)
    {
        if (code < 0 || code + _hdrSize > _code.Length) throw Fatal($"bad code offset 0x{code:X}");
        Push(prop); Push(target); Push(definer); Push(self); Push(invokee ?? new Val(T3Type.FuncPtr, code)); Push(Val.Nil);
        Push(Val.Int(ret)); Push(Val.Int(_ep)); Push(Val.Int(argc)); Push(Val.Int(_fp));
        _fp = _sp - 1; _ep = code;
        int p = _code[code], opt = _code[code + 1], nLocals = U2(_code, code + 2);
        if ((p & 0x80) != 0 ? argc < (p & 0x7F) : argc < p || argc > p + opt) throw Fatal($"wrong number of arguments ({argc}, expected {p})");
        for (var i = 0; i < nLocals; i++) Push(Val.Nil);
        _ip = code + _hdrSize;
    }

    void Leave()
    {
        var f = _fp;
        var argc = _stk[f - 1].N; var ret = _stk[f - 3].N;
        _ep = _stk[f - 2].N; _fp = _stk[f].N; _sp = f - 9 - argc;
        if (ret < 0) _exit = true; else _ip = ret;
    }

    /// <summary>Runs a call set up by <paramref name="enter"/> to completion (for native code calling back into byte code).</summary>
    Val Nested(Action enter)
    {
        var (ip, exit, fp) = (_ip, _exit, _fp);
        _exit = false;
        enter();
        if (_fp != fp) { _exit = false; Loop(); }   // plain values and native methods leave no frame
        _exit = exit; _ip = ip;
        return _r0;
    }

    // ── property evaluation ───────────────────────────────────────────────
    List<int> Linear(int id)
    {
        if (_objs.GetValueOrDefault(id) is not T3TadsObj t) return [id];
        if (t.Linear is { } c) return c;
        var dfs = new List<int> { id };
        foreach (var s in t.Supers) dfs.AddRange(Linear(s));
        var res = dfs.Where((x, i) => dfs.LastIndexOf(x) == i).ToList();   // a shared base class comes after all its subclasses
        return t.Linear = res;
    }

    bool Lookup(int id, ushort prop, out Val v, out int definer, int after = -1)
    {
        var order = Linear(id);
        var start = after < 0 ? 0 : order.IndexOf(after) + 1;
        for (var i = start; i < order.Count && start > 0 == after >= 0; i++)
            if (_objs.GetValueOrDefault(order[i]) is T3TadsObj t && t.Props.TryGetValue(prop, out v)) { definer = order[i]; return true; }
        v = Val.Nil; definer = 0;
        return false;
    }

    public bool Defines(Val obj, ushort prop) => obj.T == T3Type.Obj && Lookup(obj.N, prop, out _, out _);

    /// <summary>
    /// Evaluates prop of target with argc arguments on the stack (CALLPROP semantics; result in R0 or a new frame).
    /// self/targetObj differ from target for DELEGATE and INHERIT; after = defining object to continue the search from.
    /// </summary>
    void CallProp(Val target, ushort prop, int argc, Val? self = null, Val? targetObj = null, int after = -1, int ret = -2)
    {
        if (ret == -2) ret = _ip;
        if (target.T == T3Type.Obj && Get(target) is T3TadsObj)
        {
            if (Lookup(target.N, prop, out var v, out var definer, after))
            {
                Invoke(v, argc, self ?? target, Val.Obj(definer), targetObj ?? target, prop, ret);
                return;
            }
            if (Native(target, prop, argc, ret)) return;
            if (_propNotDefined != 0 && Lookup(target.N, _propNotDefined, out var pnd, out var pdef))
            {
                Push(new Val(T3Type.Prop, prop));
                Invoke(pnd, argc + 1, self ?? target, Val.Obj(pdef), targetObj ?? target, _propNotDefined, ret);
                return;
            }
            _sp -= argc; _r0 = Val.Nil;
            return;
        }
        if (Native(target, prop, argc, ret)) return;
        if (Get(target) is T3ClassObj ic && Array.IndexOf(_img.Metaclasses[ic.MetaIdx].PropertyIds, prop) is var si and >= 0)
        {
            var cls = _img.Metaclasses[ic.MetaIdx].Name;
            _r0 = StaticMethod(cls.Split('/')[0], si, argc) ?? throw Fatal($"static method {cls} #{si} not supported yet");
            _sp -= argc;
            return;
        }
        if (Get(target) is T3OpaqueObj)
            throw Fatal($"property {prop} of {Describe(target)} #{target.N} not supported yet");
        if (target.T is T3Type.Obj or T3Type.SString or T3Type.List) { _sp -= argc; _r0 = Val.Nil; return; }
        throw Fatal($"property {prop} of {target.T} (object value required; code before ip {Convert.ToHexString(_code, Math.Max(_ep, _ip - 200), _ip - Math.Max(_ep, _ip - 200))})");
    }

    void Invoke(Val v, int argc, Val self, Val definer, Val target, ushort prop, int ret)
    {
        switch (v.T)
        {
            case T3Type.CodeOfs: Enter(v.N, argc, self, definer, target, new Val(T3Type.Prop, prop), ret); break;
            case T3Type.DString:
                if (argc != 0) throw Fatal("wrong number of arguments");
                Say(v, ret);
                break;
            default:
                if (argc != 0) throw Fatal("wrong number of arguments");
                _r0 = v;
                if (ret == -1) _exit = true;   // nested evaluation of a plain value
                break;
        }
    }

    /// <summary>Intrinsic (metaclass) methods. Returns false when the property is not one of the metaclass's methods.</summary>
    bool Native(Val target, ushort prop, int argc, int ret)
    {
        var meta = target.T switch { T3Type.SString => _metaString, T3Type.List => _metaList, _ => Get(target)?.Meta ?? -1 };
        if (meta < 0) return false;
        var name = _img.Metaclasses[meta].Name;
        for (var cls = name.Split('/')[0]; cls is not null; cls = ParentMeta(cls))
        {
            var dep = _img.Metaclasses.FirstOrDefault(m => m.Name.Split('/')[0] == cls);
            if (dep is null || Array.IndexOf(dep.PropertyIds, prop) is not (var idx and >= 0)) continue;
            if (Method(cls, idx, target, argc) is not { } r)
                throw Fatal($"intrinsic method {dep.Name} #{idx} not supported yet (called on {name}" +
                    (Get(target) is T3OpaqueObj op ? $", image data [{op.Data.Length}] {Convert.ToHexString(op.Data, 0, Math.Min(24, op.Data.Length))})" : ")"));
            _sp -= argc; _r0 = r;
            _lastNative = $"{cls} #{idx} -> {Describe(r)}";
            return true;
        }
        // byte-code methods added with 'modify <IntrinsicClass>': modifier objects of the class and its ancestors
        for (var cls = name.Split('/')[0]; cls is not null; cls = ParentMeta(cls))
            if (_classOf.TryGetValue(MetaIndex(cls), out var c) && Get(Val.Obj(c)) is T3ClassObj { ModObj: > 0 } co
                && Lookup(co.ModObj, prop, out var v, out var def))
            {
                Invoke(v, argc, target, Val.Obj(def), target, prop, ret);
                return true;
            }
        return false;
    }

    /// <summary>Metaclass name of any value (constants count as string/list).</summary>
    string? MetaName(Val v)
    {
        var m = v.T switch { T3Type.SString => _metaString, T3Type.List => _metaList, _ => Get(v)?.Meta ?? -1 };
        return m < 0 ? null : _img.Metaclasses[m].Name.Split('/')[0];
    }

    /// <summary>ofKind against an IntrinsicClass object: the value's metaclass or one of its ancestors.</summary>
    bool OfIntrinsic(Val v, T3ClassObj cls)
    {
        var target = _img.Metaclasses[cls.MetaIdx].Name.Split('/')[0];
        for (var m = MetaName(v); m is not null; m = ParentMeta(m)) if (m == target) return true;
        return false;
    }

    void Say(Val str, int ret)
    {
        if (str.T == T3Type.DString) str = new Val(T3Type.SString, str.N);   // the output function receives an ordinary string
        if (Self.T == T3Type.Obj && _sayMethod != 0 && Lookup(Self.N, _sayMethod, out var m, out var def))
        {
            Push(str);
            Invoke(m, 1, Self, Val.Obj(def), Self, _sayMethod, ret);
            return;
        }
        if (_sayFunc.T == T3Type.Nil) throw Fatal("no default output function (t3SetSay)");
        Push(str);
        CallValue(_sayFunc, 1, ret);
    }

    void CallValue(Val f, int argc, int ret)
    {
        switch (f.T)
        {
            case T3Type.FuncPtr: Enter(f.N, argc, Val.Nil, Val.Nil, Val.Nil, Val.Nil, ret); break;
            case T3Type.Prop: CallProp(Self, (ushort)f.N, argc, ret: ret); break;
            case T3Type.BifPtr: Builtin(f.N >> 16, f.N & 0xFFFF, argc); if (ret == -1) _exit = true; break;
            // anonymous function: element 1 is the code, the object itself is the invokee (holds the captured context)
            // and also 'self', like the reference (old protocol: older compilers read the context via self[n])
            case T3Type.Obj when Get(f) is T3VecObj { Items: [{ T: T3Type.FuncPtr } fp, ..] } && Describe(f).StartsWith("anon-func-ptr", StringComparison.Ordinal):
                Enter(fp.N, argc, f, Val.Nil, Val.Nil, Val.Nil, ret, f);
                break;
            case T3Type.Obj when _objectCallProp != 0: CallProp(f, _objectCallProp, argc, ret: ret); break;
            default: throw Fatal($"function pointer required, got {Describe(f)} [{string.Join(",", (Get(f) as T3VecObj)?.Items.Select(v => v.T + ":" + v.N) ?? [])}] (code before ip {Convert.ToHexString(_code, _ep, Math.Min(_ip - _ep, 64))})");
        }
    }

    void Builtin(int set, int func, int argc)
    {
        var fs = set < _bif.Length ? _bif[set] : null;
        var fn = fs is not null && func < fs.Length ? fs[func] : null;
        if (fn is null) throw Fatal($"intrinsic {(set < _img.FunctionSets.Count ? _img.FunctionSets[set] : "set " + set)} #{func} not supported yet");
        var r = fn(Val.Nil, argc);
        _sp -= argc; _r0 = r;
        _lastNative = $"{_img.FunctionSets[set]} #{func} -> {Describe(r)}";
    }

    // ── execution ─────────────────────────────────────────────────────────
    /// <summary>Runs static initializers and the entry point; returns when the program ends.</summary>
    public void Run(string[] args)
    {
        // diagnosis for hangs in native code (env TADS_WATCHDOG = seconds): logs where the VM is, racy reads are fine here
        using var watchdog = int.TryParse(Environment.GetEnvironmentVariable("TADS_WATCHDOG"), out var wd) && Environment.GetEnvironmentVariable("TADS_ERROR_LOG") is { Length: > 0 } wlog
            ? new Timer(_ => File.AppendAllText(wlog, $"watchdog: objects {_objs.Count}, steps {Steps}, ip 0x{_ip:X}, method 0x{_ep:X}, callers {CallChain()}, last native {_lastNative}\n"), null, wd * 1000, wd * 1000)
            : null;
        foreach (var (obj, prop) in _img.StaticInitializers)
            if (Get(Val.Obj((int)obj)) is T3TadsObj t)
                t.Props[prop] = Nested(() => CallProp(Val.Obj((int)obj), prop, 0, ret: -1));
        var entry = (int)_img.Entry.CodeOffset;
        try
        {
            Nested(() =>
            {
                var argc = _code[entry] & 0x7F;
                if (argc > 0) Push(NewList(args.Select(NewStr).ToList()));
                Enter(entry, argc, Val.Nil, Val.Nil, Val.Nil, Val.Nil, -1);
            });
        }
        catch (T3EndOfInputException) { }
        catch (T3ThrowException ex) when (ex.Cause is { } c) { throw c; }   // a run-time error nothing caught
    }

    void Loop()
    {
        while (!_exit)
        {
            var start = _ip;
            try
            {
                Step();
                if (++Steps - _stepsAtInput > StepLimit && StepLimit > 0) { _stepsAtInput = Steps; throw Fatal($"more than {StepLimit} steps since the last input"); }
            }
            catch (T3ThrowException ex) { if (!Unwind(ex.Obj, start)) throw; }
            catch (T3FatalException ex) when (RuntimeErrorObj(ex) is { } obj) { if (!Unwind(obj, start)) throw new T3ThrowException(obj, ex); }
        }
        _exit = false;
    }

    bool IsInstance(Val obj, int cls) => obj.T == T3Type.Obj && Linear(obj.N).Contains(cls);

    /// <summary>Finds a handler in the current frame or its callers; false when a native boundary is reached.</summary>
    bool Unwind(Val exc, int at)
    {
        while (true)
        {
            var tbl = U2(_code, _ep + 6);
            if (tbl != 0)
            {
                var p = _ep + tbl; var n = U2(_code, p); var ofs = at - _ep;
                for (var i = 0; i < n; i++)
                {
                    var e = p + 2 + i * _img.Entry.ExceptionEntrySize;
                    int from = U2(_code, e), to = U2(_code, e + 2), cls = I4(_code, e + 4), handler = U2(_code, e + 8);
                    if (ofs < from || ofs > to || (cls != 0 && !IsInstance(exc, cls))) continue;
                    _sp = _fp + 1 + U2(_code, _ep + 2);
                    Push(exc);
                    _ip = _ep + handler;
                    return true;
                }
            }
            var ret = _stk[_fp - 3].N;
            Leave();
            if (ret < 0) { _exit = false; return false; }
            at = ret - 1;
        }
    }

    int B() => _code[_ip++];
    int W() { var v = U2(_code, _ip); _ip += 2; return v; }
    int SW() { var v = (short)U2(_code, _ip); _ip += 2; return v; }
    int D() { var v = I4(_code, _ip); _ip += 4; return v; }
    int Argn(int imm) { var n = _varArgc ?? imm; _varArgc = null; return n; }
    void Jump(bool cond) { var p = _ip; var off = SW(); if (cond) _ip = p + off; }
    ushort PropOf(Val v) => v.T == T3Type.Prop ? (ushort)v.N : throw Fatal($"property pointer required, got {v.T}");

    void Step()
    {
        var op = _code[_ip++];
        Val a, b;
        switch (op)
        {
            case 0x01: Push(Val.Int(0)); break;
            case 0x02: Push(Val.Int(1)); break;
            case 0x03: Push(Val.Int((sbyte)B())); break;
            case 0x04: Push(Val.Int(D())); break;
            case 0x05: Push(new Val(T3Type.SString, D())); break;
            case 0x06: Push(new Val(T3Type.List, D())); break;
            case 0x07: Push(Val.Obj(D())); break;
            case 0x08: Push(Val.Nil); break;
            case 0x09: Push(Val.True); break;
            case 0x0A: Push(new Val(T3Type.Prop, W())); break;
            case 0x0B: Push(new Val(T3Type.FuncPtr, D())); break;
            case 0x0C: { var n = W(); Push(NewStr(Encoding.UTF8.GetString(_code, _ip, n))); _ip += n; break; }
            case 0x0D: { var fixedN = B(); var l = new List<Val>(); for (var i = fixedN; i < Argc; i++) l.Add(Arg(i)); Push(NewList(l)); break; }
            case 0x0E:
            {
                var v = Pop(); var argc = IntOf(Pop());
                if (Lst(v) is { } l) { for (var i = l.Count - 1; i >= 0; i--) Push(l[i]); argc += l.Count; }
                else { Push(v); argc++; }
                Push(Val.Int(argc));
                break;
            }
            case 0x0F: Push(new Val(T3Type.Enum, D())); break;
            case 0x10: { var f = W(); var s = W(); Push(new Val(T3Type.BifPtr, s << 16 | f)); break; }
            case 0x20: a = Pop(); Push(a.T == T3Type.Int ? Val.Int(-a.N) : Get(a) is T3BigObj nb ? NewBig(-nb.V)
                : Overload(a, "operator negate") ?? throw Fatal($"NEG {Describe(a)}")); break;
            case 0x21: a = Pop(); Push(a.T == T3Type.Int ? Val.Int(~a.N) : Overload(a, "operator ~") ?? throw Fatal($"BNOT {Describe(a)}")); break;
            case 0x22: b = Pop(); a = Pop(); Push(Add(a, b)); break;
            case 0x23: b = Pop(); a = Pop(); Push(Sub(a, b)); break;
            case 0x24: b = Pop(); a = Pop(); Push(Big(a, b) is var (mx, my) ? NewBig(mx * my) : IntOp(a, b, "operator *", (x, y) => x * y)); break;
            case 0x25: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator &", (x, y) => x & y)); break;
            case 0x26: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator |", (x, y) => x | y)); break;
            case 0x27: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator <<", (x, y) => x << y)); break;
            case 0x28: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator >>", (x, y) => x >> y)); break;
            case 0x29: b = Pop(); a = Pop(); Push(a.T == T3Type.Int ? Val.Int(a.N ^ IntOf(b)) : Overload(a, "operator ^", b) ?? Val.Bool(a.IsTrue ^ b.IsTrue)); break;
            case 0x2A when Big(Peek(1), Peek(0)) is var (dx, dy): _sp -= 2; Push(dy == 0 ? throw Fatal("division by zero") : NewBig(dx / dy)); break;
            case 0x2A: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator /", (x, y) => x / NonZero(y))); break;
            case 0x2B: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator %", (x, y) => x % NonZero(y))); break;
            case 0x2C: a = Pop(); Push(Val.Bool(!a.IsTrue)); break;
            case 0x2D: a = Pop(); Push(Val.Bool(a.IsTrue)); break;
            case 0x2E: a = Pop(); Push(Add(a, Val.Int(1))); break;
            case 0x2F: a = Pop(); Push(Sub(a, Val.Int(1))); break;
            case 0x30: b = Pop(); a = Pop(); Push(IntOp(a, b, "operator >>>", (x, y) => (int)((uint)x >> y))); break;
            case 0x40: b = Pop(); a = Pop(); Push(Val.Bool(Eq(a, b))); break;
            case 0x41: b = Pop(); a = Pop(); Push(Val.Bool(!Eq(a, b))); break;
            case 0x42: b = Pop(); a = Pop(); Push(Val.Bool(Cmp(a, b) < 0)); break;
            case 0x43: b = Pop(); a = Pop(); Push(Val.Bool(Cmp(a, b) <= 0)); break;
            case 0x44: b = Pop(); a = Pop(); Push(Val.Bool(Cmp(a, b) > 0)); break;
            case 0x45: b = Pop(); a = Pop(); Push(Val.Bool(Cmp(a, b) >= 0)); break;
            case 0x50: _r0 = Pop(); Leave(); break;
            case 0x51: _r0 = Val.Nil; Leave(); break;
            case 0x52: _r0 = Val.True; Leave(); break;
            case 0x54: Leave(); break;
            case 0x56: { var n = B(); W(); _sp -= n; break; }   // NamedArgPtr after a call: drop the named values
            case 0x57: { var size = W(); _sp -= U2(_code, _ip); _ip += size; break; }   // NamedArgTab: drop the named values, skip the table
            case 0x58: { var argc = Argn(B()); var f = D(); Enter(f, argc, Val.Nil, Val.Nil, Val.Nil, Val.Nil, _ip); break; }
            case 0x59: { var argc = Argn(B()); CallValue(Pop(), argc, _ip); break; }
            case 0x60: { var p = (ushort)W(); CallProp(Pop(), p, 0); break; }
            case 0x61: { var argc = Argn(B()); var p = (ushort)W(); CallProp(Pop(), p, argc); break; }
            case 0x62: { var argc = Argn(B()); var p = PropOf(Pop()); CallProp(Pop(), p, argc); break; }
            case 0x63: CallProp(Self, (ushort)W(), 0); break;
            case 0x64: { var argc = Argn(B()); CallProp(Self, (ushort)W(), argc); break; }
            case 0x65: { var argc = Argn(B()); CallProp(Self, PropOf(Pop()), argc); break; }
            case 0x66: { var o = D(); CallProp(Val.Obj(o), (ushort)W(), 0); break; }
            case 0x67: { var argc = Argn(B()); var o = D(); CallProp(Val.Obj(o), (ushort)W(), argc); break; }
            case 0x68: { var p = (ushort)W(); GetPropData(Pop(), p); break; }
            case 0x69: { var p = PropOf(Pop()); GetPropData(Pop(), p); break; }
            case 0x6A: { var l = B(); CallProp(Local(l), (ushort)W(), 0); break; }
            case 0x6B: { var argc = Argn(B()); var l = B(); CallProp(Local(l), (ushort)W(), argc); break; }
            case 0x6C: CallProp(_r0, (ushort)W(), 0); break;
            case 0x6D: { var argc = Argn(B()); CallProp(_r0, (ushort)W(), argc); break; }
            case 0x72: { var argc = Argn(B()); Inherit((ushort)W(), argc); break; }
            case 0x73: { var argc = Argn(B()); Inherit(PropOf(Pop()), argc); break; }
            case 0x74: { var argc = Argn(B()); var p = (ushort)W(); var o = D(); CallProp(Val.Obj(o), p, argc, Self, TargetObj); break; }
            case 0x75: { var argc = Argn(B()); var o = D(); CallProp(Val.Obj(o), PropOf(Pop()), argc, Self, TargetObj); break; }
            case 0x76: _varArgc = IntOf(Pop()); break;
            case 0x77: { var argc = Argn(B()); var p = (ushort)W(); var t = Pop(); CallProp(t, p, argc, Self, t); break; }
            case 0x78: { var argc = Argn(B()); var p = PropOf(Pop()); var t = Pop(); CallProp(t, p, argc, Self, t); break; }
            case 0x7A: { var v1 = Pop(); var v2 = Pop(); var v3 = Pop(); var v4 = Pop(); Push(v2); Push(v1); Push(v4); Push(v3); break; }
            case 0x7B: { int i = B(), j = B(); (_stk[_sp - 1 - i], _stk[_sp - 1 - j]) = (_stk[_sp - 1 - j], _stk[_sp - 1 - i]); break; }
            case >= 0x7C and <= 0x7F: Push(Arg(op - 0x7C)); break;
            case 0x80: Push(Local(B())); break;
            case 0x81: Push(Local(W())); break;
            case 0x82: Push(Arg(B())); break;
            case 0x83: Push(Arg(W())); break;
            case 0x84: Push(Self); break;
            case 0x87: Push(Val.Int(Argc)); break;
            case 0x88: Push(_stk[_sp - 1]); break;
            case 0x89: _sp--; break;
            case 0x8A: _sp -= B(); break;
            case 0x8B: Push(_r0); break;
            case 0x8D: b = Pop(); a = Pop(); Push(b); Push(a); break;
            case 0x8E:
                Push(B() switch
                {
                    1 => TargetProp, 2 => TargetObj, 3 => Definer, 4 => _stk[_fp - 5],
                    var e => throw Fatal($"PUSHCTXELE {e}"),
                });
                break;
            case 0x8F: { var v1 = _stk[_sp - 1]; var v2 = _stk[_sp - 2]; Push(v2); Push(v1); break; }
            case 0x90:
            {
                var v = Pop(); var n = W(); var hit = false;
                for (var i = 0; i < n && !hit; i++)
                {
                    var cv = Holder(_code, _ip); _ip += 5;
                    if (Eq(v, cv)) { Jump(true); hit = true; } else _ip += 2;
                }
                if (!hit) Jump(true);
                break;
            }
            case 0x91: Jump(true); break;
            case 0x92: Jump(Pop().IsTrue); break;
            case 0x93: Jump(!Pop().IsTrue); break;
            case 0x94: b = Pop(); a = Pop(); Jump(Eq(a, b)); break;
            case 0x95: b = Pop(); a = Pop(); Jump(!Eq(a, b)); break;
            case 0x96: b = Pop(); a = Pop(); Jump(Cmp(a, b) > 0); break;
            case 0x97: b = Pop(); a = Pop(); Jump(Cmp(a, b) >= 0); break;
            case 0x98: b = Pop(); a = Pop(); Jump(Cmp(a, b) < 0); break;
            case 0x99: b = Pop(); a = Pop(); Jump(Cmp(a, b) <= 0); break;
            case 0x9A: { var t = _stk[_sp - 1].IsTrue; if (!t) _sp--; Jump(t); break; }
            case 0x9B: { var t = _stk[_sp - 1].IsTrue; if (t) _sp--; Jump(!t); break; }
            case 0x9C: Push(Val.Int(_ip + 2)); Jump(true); break;
            case 0x9D: _ip = IntOf(Local(W())); break;
            case 0x9E: Jump(Pop().T == T3Type.Nil); break;
            case 0x9F: Jump(Pop().T != T3Type.Nil); break;
            case 0xA0: Jump(_r0.IsTrue); break;
            case 0xA1: Jump(!_r0.IsTrue); break;
            case 0xA2:   // ITERNEXT (not in the published spec; derived from compiled code): UINT2 local, INT2 exit branch
            {
                var l = Local(W());
                if (Get(l) is not T3IterObj it) { _ip -= 3; throw Fatal($"ITERNEXT on {Describe(l)}"); }
                if (it.Pos < it.Items.Count) { Push(it.Items[it.Pos++]); _ip += 2; } else Jump(true);
                break;
            }
            case 0xA3: Push(_r0); Local(B()) = _r0; break;                // GETSETLCL1R0
            case 0xA4: Local(B()) = _stk[_sp - 1]; break;                 // GETSETLCL1
            case 0xA5: Push(_r0); Push(_r0); break;                       // DUPR0
            case 0xA6: Push(_stk[_sp - 1 - B()]); break;
            case >= 0xAA and <= 0xAF: Push(Local(op - 0xAA)); break;
            case 0xB0: { var s = D(); Say(new Val(T3Type.DString, s), _ip); break; }
            case >= 0xB1 and <= 0xB4: { var argc = Argn(B()); Builtin(op - 0xB1, B(), argc); break; }
            case 0xB5: { var argc = Argn(B()); var f = B(); Builtin(B(), f, argc); break; }
            case 0xB6: { var argc = Argn(B()); var f = W(); Builtin(B(), f, argc); break; }
            case 0xB8: throw new T3ThrowException(Pop());
            case 0xB9: Say(Pop(), _ip); break;
            case 0xBA: b = Pop(); a = Pop(); Push(Index(a, b)); break;
            case 0xBB: { var l = B(); Push(Index(Local(l), Val.Int(B()))); break; }
            case 0xBC: a = Pop(); Push(Index(a, Val.Int(B()))); break;
            case 0xC0 or 0xC2: { var argc = Argn(B()); New(B(), argc); break; }
            case 0xC1 or 0xC3: { var argc = Argn(W()); New(W(), argc); break; }
            case 0xD0: { ref var l = ref Local(W()); l = Add(l, Val.Int(1)); break; }
            case 0xD1: { ref var l = ref Local(W()); l = Sub(l, Val.Int(1)); break; }
            case 0xD2: { ref var l = ref Local(B()); l = Add(l, Val.Int((sbyte)B())); break; }
            case 0xD3: { ref var l = ref Local(W()); l = Add(l, Val.Int(D())); break; }
            case 0xD4: { var n = W(); Local(n) = Add(Local(n), Pop()); break; }
            case 0xD5: { var n = W(); Local(n) = Sub(Local(n), Pop()); break; }
            case 0xD6: Local(B()) = Val.Int(0); break;
            case 0xD7: Local(W()) = Val.Int(0); break;
            case 0xD8: Local(B()) = Val.Nil; break;
            case 0xD9: Local(W()) = Val.Nil; break;
            case 0xDA: Local(B()) = Val.Int(1); break;
            case 0xDB: Local(W()) = Val.Int(1); break;
            case 0xE0: Local(B()) = Pop(); break;
            case 0xE1: Local(W()) = Pop(); break;
            case 0xE2: Arg(B()) = Pop(); break;
            case 0xE3: Arg(W()) = Pop(); break;
            case 0xE4: { var i = Pop(); var c = Pop(); var v = Pop(); Push(SetIndex(c, i, v)); break; }
            case 0xE5: { var p = (ushort)W(); var o = Pop(); SetProp(o, p, Pop()); break; }
            case 0xE6: { var p = PropOf(Pop()); var o = Pop(); SetProp(o, p, Pop()); break; }
            case 0xE7: SetProp(Self, (ushort)W(), Pop()); break;
            case 0xE8: { var o = D(); SetProp(Val.Obj(o), (ushort)W(), Pop()); break; }
            case 0xEB: _stk[_fp - 6] = Pop(); break;
            case 0xEC:
            {
                if (Get(Pop()) is not T3CtxObj c) throw Fatal("LOADCTX: no method context");
                _stk[_fp - 6] = c.Self; _stk[_fp - 8] = c.Target; _stk[_fp - 7] = c.Definer; _stk[_fp - 9] = c.Prop;
                break;
            }
            case 0xED: Push(NewObj(new T3CtxObj(Self, TargetObj, Definer, TargetProp))); break;
            case 0xEE: Local(B()) = _r0; break;
            case 0xEF: { var l = B(); var i = B(); Local(l) = SetIndex(Local(l), Val.Int(i), Pop()); break; }
            case 0xF1 or 0xF2: break;
            default: _ip--; throw Fatal($"opcode 0x{op:X2} not supported; method bytes {Convert.ToHexString(_code, _ep, Math.Min(48, _code.Length - _ep))}");
        }
    }

    void GetPropData(Val target, ushort prop)
    {
        if (target.T == T3Type.Obj && Lookup(target.N, prop, out var v, out _) && v.T is T3Type.CodeOfs or T3Type.DString)
            throw Fatal("speculative evaluation: property has side effects");
        CallProp(target, prop, 0);
    }

    void Inherit(ushort prop, int argc)
    {
        if (Definer.T != T3Type.Obj) throw Fatal("INHERIT outside of a method");
        CallProp(TargetObj, prop, argc, Self, TargetObj, Definer.N);
    }

    void SetProp(Val obj, ushort prop, Val v)
    {
        if (Get(obj) is not T3TadsObj t) throw Fatal($"SETPROP on {Describe(obj)}");
        t.Props[prop] = v;
    }

    void New(int meta, int argc)
    {
        var name = meta < _img.Metaclasses.Count ? _img.Metaclasses[meta].Name.Split('/')[0] : "?";
        switch (name)
        {
            case "tads-object":
            {
                if (argc < 1) throw Fatal("NEW tads-object without superclass");
                var sup = Pop(); argc--;
                var o = new T3TadsObj { Supers = sup.T == T3Type.Obj ? [sup.N] : [] };
                var v = NewObj(o); o.Meta = meta;
                if (_constructor != 0 && Lookup(v.N, _constructor, out _, out _)) Nested(() => CallProp(v, _constructor, argc, ret: -1));
                else _sp -= argc;
                _r0 = v;
                break;
            }
            case "list":
            {
                var l = new List<Val>(); for (var i = 0; i < argc; i++) l.Add(Pop());
                _r0 = NewList(l);
                break;
            }
            case "vector":   // new Vector(capacity) / (source list) / (count, fill value or source)
            {
                var args = new List<Val>(); for (var i = 0; i < argc; i++) args.Add(Pop());
                var items = new List<Val>();
                if (args.Count >= 1 && Seq(args[0]) is { } src) items.AddRange(src);
                else if (args.Count == 2 && Seq(args[1]) is { } src2) items.AddRange(src2.Take(IntOf(args[0])));
                else if (args.Count == 2) items.AddRange(Enumerable.Repeat(args[1], IntOf(args[0])));
                _r0 = NewObj(new T3VecObj(items));
                break;
            }
            case "anon-func-ptr":   // arguments: function pointer, then the captured context values
            {
                var items = new List<Val>(); for (var i = 0; i < argc; i++) items.Add(Pop());
                var o = new T3VecObj(items); _r0 = NewObj(o); o.Meta = meta;
                break;
            }
            case "bignumber":   // new BigNumber(value, precision?): value is an integer, string or BigNumber
            {
                var v = Pop(); var prec = argc > 1 ? Pop() : Val.Nil; _sp -= Math.Max(0, argc - 2);
                var d = Get(v) is T3BigObj bo ? bo.V : v.T == T3Type.Int ? v.N
                    : decimal.Parse(ToText(v), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
                _r0 = NewBig(prec.T == T3Type.Int ? WithPrecision(d, prec.N) : d);
                break;
            }
            case "bytearray":
            {
                var args = new List<Val>(); for (var i = 0; i < argc; i++) args.Add(Pop());
                var o = NewByteArray(args); _r0 = NewObj(o); o.Meta = meta;
                break;
            }
            case "character-set": { var csName = ToText(Pop()); _sp -= argc - 1; var o = new T3CharsetObj(csName); _r0 = NewObj(o); o.Meta = meta; break; }
            case "dictionary2": { var cmp = argc > 0 ? Pop() : Val.Nil; _sp -= Math.Max(0, argc - 1); var o = new T3DictObj { Comparator = cmp }; _r0 = NewObj(o); o.Meta = meta; break; }
            case "grammar-production": { _sp -= argc; var o = new T3GramObj(); _r0 = NewObj(o); o.Meta = meta; break; }
            case "string-comparator":   // new StringComparator(truncLen, caseSensitive, [[dictChar, inputString, ucFlags, lcFlags], ...])
            {
                var args = new List<Val>(); for (var i = 0; i < argc; i++) args.Add(Pop());
                var map = new Dictionary<char, (string, int, int)>();
                foreach (var m in args.Count > 2 ? Seq(args[2]) ?? [] : [])
                    if (Seq(m) is [var dc, var inp, var uc, var lc] && ToText(dc).Length > 0) map[ToText(dc)[0]] = (ToText(inp), IntOf(uc), IntOf(lc));
                var o = new T3StrCompObj(args.Count > 0 && args[0].T == T3Type.Int ? args[0].N : 0, args.Count > 1 && args[1].IsTrue, map);
                _r0 = NewObj(o); o.Meta = meta;
                break;
            }
            case "regex-pattern": { var src = ToText(Pop()); _sp -= argc - 1; var o = new T3RexObj(src); _r0 = NewObj(o); o.Meta = meta; break; }
            case "stringbuffer": { _sp -= argc; var o = new T3StrBufObj(); _r0 = NewObj(o); o.Meta = meta; break; }
            case "http-server": { var args = new List<Val>(); for (var i = 0; i < argc; i++) args.Add(Pop()); _r0 = NewHttpServer(args); break; }
            case "lookuptable" or "weakreflookuptable": _sp -= argc; _r0 = NewObj(new T3TableObj()); break;
            default: throw Fatal($"NEW {(meta < _img.Metaclasses.Count ? _img.Metaclasses[meta].Name : meta.ToString())} not supported yet");
        }
    }
}
