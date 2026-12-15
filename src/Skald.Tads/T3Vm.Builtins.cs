using System.Text;

namespace Skald.Tads;

/// <summary>Intrinsic function sets (index order = the documented interface of each set; null = not implemented yet).</summary>
public sealed partial class T3Vm
{
    Func<Val, int, Val>?[] BuiltinSet(string id) => id.Split('/')[0] switch
    {
        "t3vm" =>
        [
            (_, _) => Val.Nil,                                   // t3RunGC
            (_, _) => SetSay(NArg(0)),                           // t3SetSay
            (_, _) => Val.Int(0x00030100),                       // t3GetVMVsn
            (_, _) => NewStr("skald-t3"),                        // t3GetVMID
            (_, _) => NewStr("Skald T3 VM"),                     // t3GetVMBanner
            (_, _) => Val.Nil,                                   // t3GetVMPreinitMode
            (_, _) => Val.Nil,                                   // t3DebugTrace
            (_, n) => GlobalSymbolTable(n > 0 ? IntOf(NArg(0)) : 1),   // t3GetGlobalSymbols
            (_, _) => new Val(T3Type.Prop, ++_lastProp),         // t3AllocProp
            (_, n) => StackTrace(n > 0 && NArg(0).T != T3Type.Nil ? IntOf(NArg(0)) : 0, n > 1 ? IntOf(NArg(1)) : 0),   // t3GetStackTrace
            (_, n) => NamedArgs().FirstOrDefault(a => a.Name == ToText(NArg(0))) is { Name: not null } a ? _stk[a.Slot]
                      : n > 1 ? NArg(1) : throw Fatal($"missing named argument {ToText(NArg(0))}"),   // t3GetNamedArg
            (_, _) => NewList(NamedArgs().Select(a => NewStr(a.Name)).ToList()),   // t3GetNamedArgList
        ],
        "tads-gen" =>
        [
            (_, _) => Val.Int((int)DataType(NArg(0))),           // dataType
            (_, _) => Arg(IntOf(NArg(0)) - 1),                   // getArg
            (_, n) => NextObj(-1, n, 0),                         // firstObj
            (_, n) => NextObj(NArg(0).N, n, 1),                  // nextObj
            (_, _) => { Random = FixedSeed is { } s ? new Random(s) : new Random(); return Val.Nil; },   // randomize
            (_, n) => Rand(n),                                   // rand
            (_, _) => NewStr(ToText(NArg(0))),                   // toString
            (_, n) => ToInteger(NArg(0), ArgInt(1, n, 10)),     // toInteger
            (_, n) => GetTime(n > 0 ? IntOf(NArg(0)) : 1),       // getTime
            (_, n) => RexMatch(n),                               // rexMatch
            (_, n) => RexSearch(n),                              // rexSearch
            (_, _) => RexGroup(IntOf(NArg(0))),                  // rexGroup
            (_, n) => RexReplace(n),                             // rexReplace
            (_, _) => Savepoint(),                               // savepoint
            (_, _) => Undo(),                                    // undo
            (_, _) => SaveGame(),                                // saveGame (metadata table ignored)
            (_, _) => RestoreGame(),                             // restoreGame
            (_, _) => RestartGame(),                             // restartGame
            (_, n) => Enumerable.Range(0, n).Select(NArg).Aggregate((x, y) => Cmp(x, y) >= 0 ? x : y),   // max
            (_, n) => Enumerable.Range(0, n).Select(NArg).Aggregate((x, y) => Cmp(x, y) <= 0 ? x : y),   // min
            (_, n) => MakeString(NArg(0), ArgInt(1, n, 1)),     // makeString
            (_, _) => FuncParams(NArg(0)),                       // getFuncParams
            (_, n) => ToNumber(NArg(0), ArgInt(1, n, 10)),      // toNumber
            (_, n) => Sprintf(n),                                // sprintf
            (_, n) => NewList(Enumerable.Repeat(NArg(0), n > 1 ? IntOf(NArg(1)) : 1).ToList()),   // makeList
            (_, _) => Val.Int(Math.Abs(IntOf(NArg(0)))),         // abs
            (_, _) => Val.Int(Math.Sign(IntOf(NArg(0)))),        // sgn
            (_, n) => NewStr(string.Concat(Enumerable.Range(0, n).Select(i => ToText(NArg(i))))),   // concat
            (_, n) => RexSearchLast(n),                          // rexSearchLast
        ],
        "tads-io" =>
        [
            (_, n) => { for (var i = 0; i < n; i++) Say(ToText(NArg(i))); return Val.Nil; },  // tadsSay
            (_, _) => Val.Nil,                                   // setLogFile
            (_, _) => { OnClearScreen?.Invoke(); return Val.Nil; },   // clearScreen
            (_, _) => Val.Nil,                                   // morePrompt
            (_, _) => ReadLine() is { } l ? NewStr(l) : Val.Nil, // inputLine
            (_, _) => InputKeyValue(),                           // inputKey
            (_, n) => InputEvent(n),                             // inputEvent
            (_, n) => InputDialog(n),                            // inputDialog
            (_, _) => InputFileDialog(),                         // inputFile
            (_, _) => { OnBannerFlush?.Invoke(); Delay?.Invoke(IntOf(NArg(0))); return Val.Nil; },   // timeDelay
            (_, _) => SystemInfo(IntOf(NArg(0))),                // systemInfo
            (_, _) => SetStatusMode(IntOf(NArg(0))),             // statusMode
            (_, _) => { _statusRight = ToText(NArg(0)); OnStatus?.Invoke(_statusLeft, _statusRight); return Val.Nil; },   // statusRight
            (_, _) => Val.Bool(Str(NArg(0)) is { } r && FindResource(r) is not null),   // resExists
            (_, _) => Val.Nil,                                   // setScriptFile
            (_, _) => NewStr("utf-8"),                           // getLocalCharSet
            (_, _) => Val.Nil,                                   // flushOutput
            (_, _) => ReadLine() is { } lt ? NewList([Val.Int(6), NewStr(lt)]) : NewList([Val.Int(5)]),   // inputLineTimeout: no timeout, InEvtLine / InEvtEof
            (_, _) => Val.Nil,                                   // inputLineCancel
            .. Enumerable.Range(19, 11).Select<int, Func<Val, int, Val>?>(ix => (_, n) => Banner(ix, n)),   // bannerCreate .. bannerSetSize
            .. Enumerable.Repeat<Func<Val, int, Val>?>((_, _) => Val.Nil, 4),   // logConsoleCreate/Close/Say, logInputEvent: no log consoles
        ],
        "tads-net" => NetSet(),
        _ => [],
    };

    int _statusMode;
    /// <summary>t3GetGlobalSymbols(which): 1 = symbols (name -> value), 2 = macros (name -> [expansion, [args], flags]);
    /// nil unless the image carries them (debug builds). shortcut: a new LookupTable per call, the reference reuses one.</summary>
    Val GlobalSymbolTable(int which)
    {
        IEnumerable<(string Name, Val Val)>? entries = which switch
        {
            1 => _img.GlobalSymbols?.Select(s => (s.Name, new Val((T3Type)s.Value.Type, (int)s.Value.Raw)))
                .Where(e => !(Get(e.Item2) is { Meta: >= 0 } o && _img.Metaclasses[o.Meta].Name.StartsWith("int-class-mod", StringComparison.Ordinal))),
            2 => _img.Macros?.Select(m => (m.Name, NewList([NewStr(m.Expansion), NewList([.. m.Args.Select(NewStr)]), Val.Int(m.Flags)]))),
            _ => null,
        };
        if (entries is null) return Val.Nil;
        var t = new T3TableObj();
        foreach (var (name, v) in entries) { var k = NewStr(name); t.Map[name] = (k, v); }
        return NewObj(t);
    }

    /// <summary>inputDialog(icon, prompt, buttons, default, cancel) in text mode: prompt with the labels, answered by label,
    /// shortcut letter (after "&amp;") or number; Enter picks the default button. Returns the 1-based button index.</summary>
    Val InputDialog(int argc)
    {
        string Std(int id) => id switch { 1 => "&OK", 2 => "&Cancel", 3 => "&Yes", 4 => "&No", _ => throw Fatal($"inputDialog: label {id}") };
        var b = NArg(2);
        List<string> labels = b.T == T3Type.Int
            ? b.N switch { 1 => ["&OK"], 2 => ["&OK", "&Cancel"], 3 => ["&Yes", "&No"], 4 => ["&Yes", "&No", "&Cancel"], _ => throw Fatal($"inputDialog: buttons {b.N}") }
            : [.. (Seq(b) ?? throw Fatal($"inputDialog: buttons {Describe(b)}")).Select(x => x.T == T3Type.Int ? Std(x.N) : ToText(x))];
        var def = argc > 3 && NArg(3).T == T3Type.Int ? NArg(3).N : 0;
        var prompt = ToText(NArg(1));
        string Plain(string l) => l.Replace("&", "");
        while (true)
        {
            Say(prompt + " (" + string.Join("/", labels.Select(Plain)) + ") ");
            var t = ReadLine()!.Trim();
            if (t.Length == 0 && def >= 1 && def <= labels.Count) return Val.Int(def);
            for (var i = 0; i < labels.Count; i++)
            {
                var amp = labels[i].IndexOf('&');
                if (Plain(labels[i]).Equals(t, StringComparison.OrdinalIgnoreCase)
                    || (t.Length == 1 && amp >= 0 && amp + 1 < labels[i].Length && char.ToLowerInvariant(labels[i][amp + 1]) == char.ToLowerInvariant(t[0])))
                    return Val.Int(i + 1);
            }
            if (int.TryParse(t, out var k) && k >= 1 && k <= labels.Count) return Val.Int(k);
        }
    }

    /// <summary>Reads a command line from the host; null (no host or end of input) ends the program.</summary>
    public Func<string?>? Input;

    string? ReadLine() { CollectGarbage(); _stepsAtInput = Steps; return Input?.Invoke() ?? throw new T3EndOfInputException(); }
    /// <summary>Reads one key from the host ("\n" for Enter); null ends the program. Unset: first character of a line.</summary>
    public Func<string?>? InputKey;
    /// <summary>Status line changed: left text (written in status mode), right text (statusRight).</summary>
    public Action<string, string>? OnStatus;

    readonly System.Text.StringBuilder _status = new();
    string _statusLeft = "", _statusRight = "";

    void Say(string s) { if (_statusMode == 0) Output?.Invoke(s); else _status.Append(s); }

    static readonly DateTime Started = DateTime.Now;

    /// <summary>getTime(GetTimeDateAndTime = 1): [year, month, day, weekday 1=Sunday, yearday, hour, minute, second, Unix seconds];
    /// GetTimeTicks = 2: milliseconds since start.</summary>
    Val GetTime(int kind)
    {
        var n = DateTime.Now;
        if (kind == 2) return Val.Int((int)(n - Started).TotalMilliseconds);
        return NewList([Val.Int(n.Year), Val.Int(n.Month), Val.Int(n.Day), Val.Int((int)n.DayOfWeek + 1), Val.Int(n.DayOfYear),
            Val.Int(n.Hour), Val.Int(n.Minute), Val.Int(n.Second), Val.Int((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds())]);
    }

    Val SetStatusMode(int mode)
    {
        if (_statusMode != 0 && mode == 0)
        {
            _statusLeft = _status.ToString();
            _status.Clear();
            OnStatus?.Invoke(_statusLeft, _statusRight);
        }
        _statusMode = mode;
        return Val.Nil;
    }

    /// <summary>systemInfo (SysInfo* codes from tadsio.h): an HTML-class interpreter, so games send pictures, sounds and links;
    /// shortcut: no MIDI, MNG or fades (TadsMachine plays WAV/Ogg/MP3 without fading), add them if a game needs them.</summary>
    Val SystemInfo(int code) => code switch
    {
        2 => NewStr("3.1.3"),        // SysInfoVersion
        3 => NewStr("Skald"),        // SysInfoOsName
        31 => Val.Int(1),            // SysInfoTextHilite
        32 => Val.Int(4),            // SysInfoTextColors = SysInfoTxcRGB
        33 => Val.Int(1),            // SysInfoBanners
        34 => Val.Int(3),            // SysInfoInterpClass = SysInfoIClassHTML
        5 or 6 or 7 or 18 or 25 or 26 or 27 => Val.Int(1),   // JPEG, PNG, WAV, MP3, PNG transparency/alpha, Ogg
        11 or 12 or 13 or 14 or 20 => Val.Int(1),            // images, sounds, music, links on; http links
        _ => Val.Int(0),
    };

    /// <summary>getFuncParams: [minimum args, optional args, varargs] from the method header.</summary>
    Val FuncParams(Val f)
    {
        var code = f.T == T3Type.FuncPtr ? f.N
            : Get(f) is T3VecObj { Items: [{ T: T3Type.FuncPtr } fp, ..] } ? fp.N
            : throw Fatal($"getFuncParams on {Describe(f)}");
        int p = _code[code], opt = _code[code + 1];
        return NewList([Val.Int(p & 0x7F), Val.Int(opt), Val.Bool((p & 0x80) != 0)]);
    }

    /// <summary>Random source; tests may replace it with a seeded one.</summary>
    public Random Random { get; set; } = new(1);

    /// <summary>Seed for reproducible runs (SKALD_RANDOM_SEED): randomize() then starts this sequence again instead of using the clock.</summary>
    public int? FixedSeed { get; set; }

    /// <summary>rand(n): 0..n-1; rand(list): random element; rand(a, b, ...): one of the arguments.</summary>
    Val Rand(int argc)
    {
        if (argc > 1) return NArg(Random.Next(argc));
        if (Str(NArg(0)) is { } tpl) return NewStr(RandString(tpl));
        if (Seq(NArg(0)) is { } l) return l.Count == 0 ? Val.Nil : l[Random.Next(l.Count)];
        var n = IntOf(NArg(0));
        return Val.Int(n <= 0 ? 0 : Random.Next(n));
    }

    /// <summary>rand('template'): each code character becomes a random character (x hex, d/9 digit, a/A/c letters, z letter or
    /// digit, . ASCII, ? Latin-1, b byte), "%c" is c itself, others stay. shortcut: "[a-z]" ranges, groups and repeats of the
    /// full template syntax are not parsed (no game here uses them); '*' (any Unicode) draws from Latin-1.</summary>
    string RandString(string tpl) => RandString(tpl, FixedSeed is null ? null : Random);

    /// <param name="fixedRng">null = OS randomness: templates make WebUI session keys, and Skald's web mode serves the LAN,
    /// so keys must be unguessable unless a fixed seed is wanted.</param>
    internal static string RandString(string tpl, Random? fixedRng)
    {
        char R(params (char Lo, char Hi)[] ranges)
        {
            var total = ranges.Sum(r => r.Hi - r.Lo + 1);
            var k = fixedRng is null ? System.Security.Cryptography.RandomNumberGenerator.GetInt32(total) : fixedRng.Next(total);
            foreach (var (lo, hi) in ranges) { if (k <= hi - lo) return (char)(lo + k); k -= hi - lo + 1; }
            return ranges[0].Lo;
        }
        var o = new StringBuilder();
        for (var i = 0; i < tpl.Length; i++)
            o.Append(tpl[i] switch
            {
                'x' => R(('0', '9'), ('a', 'f')),
                'X' => R(('0', '9'), ('A', 'F')),
                'd' or '9' => R(('0', '9')),
                'a' => R(('a', 'z')),
                'A' => R(('A', 'Z')),
                'c' => R(('a', 'z'), ('A', 'Z')),
                'z' => R(('0', '9'), ('a', 'z'), ('A', 'Z')),
                '.' or 'i' => R((' ', '~')),
                '?' or 'l' or '*' or 'u' => R((' ', '~'), (' ', 'ÿ')),
                'b' => R(('\0', 'ÿ')),
                '%' when i + 1 < tpl.Length => tpl[++i],
                var ch => ch,
            });
        return o.ToString();
    }

    Val SetSay(Val v)
    {
        Val old;
        if (v.T == T3Type.Prop || (v.T == T3Type.Int && v.N == 2))   // T3SetSayNoMethod = 2
        {
            old = _sayMethod == 0 ? Val.Int(2) : new Val(T3Type.Prop, _sayMethod);
            _sayMethod = v.T == T3Type.Prop ? (ushort)v.N : (ushort)0;
            return old;
        }
        old = _sayFunc.T == T3Type.Nil ? Val.Int(1) : _sayFunc;      // T3SetSayNoFunc = 1
        _sayFunc = v.T == T3Type.Int && v.N == 1 ? Val.Nil : v;
        return old;
    }

    T3Type DataType(Val v) => Get(v) switch
    {
        T3StrObj => T3Type.SString,
        T3ListObj => T3Type.List,
        _ => v.T,
    };

    /// <summary>firstObj/nextObj: next TADS object after id, optionally of a class; flags 1 = instances, 2 = classes.</summary>
    Val NextObj(int after, int argc, int first)
    {
        int cls = -1, flags = 1;
        for (var i = first; i < argc; i++)
        {
            var a = NArg(i);
            if (a.T == T3Type.Obj) cls = a.N; else if (a.T == T3Type.Int) flags = a.N;
        }
        foreach (var id in _objs.Keys.Where(k => k > after).Order())
            if (_objs[id] is T3TadsObj t && (t.IsClass ? (flags & 2) != 0 : (flags & 1) != 0) && (cls < 0 || (id != cls && IsInstance(Val.Obj(id), cls))))
                return Val.Obj(id);
        return Val.Nil;
    }

    /// <summary>Named arguments visible from the current call, innermost frame first: the caller pushes the values before the
    /// positional arguments and puts a NamedArgTab (or a NamedArgPtr to one) right after the call; the table lists the names in push order.</summary>
    IEnumerable<(string Name, int Slot)> NamedArgs()
    {
        for (var f = _fp; f >= 10; f = _stk[f].N)
            foreach (var a in NamedArgsOf(f)) yield return a;
    }

    /// <summary>Named arguments passed to the call of frame <paramref name="f"/>, in source order.</summary>
    IEnumerable<(string Name, int Slot)> NamedArgsOf(int f)
    {
        var ip = _stk[f - 3].N;   // return address in the caller
        if (ip <= 0 || ip >= _code.Length) yield break;   // native caller: no named arguments
        if (_code[ip] == 0x56) ip += 2 + (short)U2(_code, ip + 2);
        if (_code[ip] != 0x57) yield break;
        var t = ip + 3;
        var n = U2(_code, t); t += 2;
        var first = f - 10 - _stk[f - 1].N - (n - 1);   // slot of the first value pushed, just below the positional arguments
        for (var k = n - 1; k >= 0; k--)   // source order is the reverse of push order
        {
            int o = U2(_code, t + 2 * k), e = U2(_code, t + 2 * k + 2);
            yield return (Encoding.UTF8.GetString(_code, t + o, e - o), first + k);
        }
    }

    /// <summary>t3GetStackTrace(level?, flags?): T3StackInfo objects, the active level first; level &gt; 0 returns only that one.
    /// shortcut: no source locations or local variables (no debug records read) and no levels for native callers;
    /// read the debug records if a game shows or needs them.</summary>
    Val StackTrace(int level, int flags)
    {
        if (!_img.Symbols.TryGetValue("T3StackInfo", out var sym) || sym.Type != (byte)T3Type.Obj) return Val.Nil;
        var cls = Val.Obj((int)sym.Raw);
        var frames = new List<(int Entry, Val Self, Val Definer, Val Prop, List<Val> Args, List<(string Name, Val Value)> Named)>();
        for (int f = _fp, entry = _ep; f >= 10; entry = _stk[f - 2].N, f = _stk[f].N)
        {
            var args = Enumerable.Range(0, _stk[f - 1].N).Select(i => _stk[f - 10 - i]).ToList();
            var named = (flags & 1) != 0 ? NamedArgsOf(f).Select(a => (a.Name, _stk[a.Slot])).ToList() : [];
            frames.Add((entry, _stk[f - 6], _stk[f - 7], _stk[f - 9], args, named));
        }
        if (level > frames.Count) throw Fatal($"t3GetStackTrace: level {level} out of range");
        // the constructor may take named arguments, locals and a frame reference after the six standard values
        var extra = Lookup(cls.N, _constructor, out var ctor, out _) && ctor.T == T3Type.CodeOfs
            ? Math.Clamp(((_code[ctor.N] & 0x80) != 0 ? 9 : _code[ctor.N] + _code[ctor.N + 1]) - 6, 0, 3) : 0;
        Val Info((int Entry, Val Self, Val Definer, Val Prop, List<Val> Args, List<(string Name, Val Value)> Named) fr)
        {
            var isMethod = fr.Definer.T == T3Type.Obj;
            Val[] a = [isMethod ? Val.Nil : new Val(T3Type.FuncPtr, fr.Entry), isMethod ? fr.Definer : Val.Nil, isMethod ? fr.Prop : Val.Nil,
                       isMethod ? fr.Self : Val.Nil, NewList(fr.Args), Val.Nil];
            var more = new List<Val>();
            if (extra >= 1)   // named arguments as a LookupTable, in source order
            {
                var table = Val.Nil;
                if (fr.Named.Count > 0)
                {
                    var t = new T3TableObj();
                    foreach (var (name, v) in fr.Named) { var k = NewStr(name); t.Map[Key(k)] = (k, v); }
                    table = NewObj(t);
                }
                more.Add(table);
            }
            if (extra >= 2) more.Add(Val.Nil);   // locals
            if (extra >= 3) more.Add(Val.Nil);   // frame reference
            Val[] all = [.. a, .. more];
            for (var i = all.Length - 1; i >= 0; i--) Push(all[i]);
            Push(cls);
            New(_metaObject, all.Length + 1);
            return _r0;
        }
        return level > 0 ? Info(frames[level - 1]) : NewList(frames.Select(Info).ToList());
    }
}
