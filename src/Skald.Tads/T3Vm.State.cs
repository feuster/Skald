using System.Text;

namespace Skald.Tads;

/// <summary>Undo (savepoint/undo), restart and saved games: copies of all persistent (non-transient) objects.</summary>
public sealed partial class T3Vm
{
    readonly HashSet<int> _transient = [];          // transient objects keep their state across undo, restore and restart
    readonly List<Dictionary<int, T3Obj>> _undo = [];
    Dictionary<int, T3Obj>? _initial;
    const int MaxUndo = 30;

    /// <summary>Identifies the story file in saved games (a save only fits the program that wrote it).</summary>
    public string ImageId { get; set; } = "";

    /// <summary>inputFile(prompt, dialogType 1 open / 2 save, fileType 15 = saved game): full path, or null when cancelled.</summary>
    public Func<string, int, int, string?>? InputFile;

    /// <summary>Copy of an object's mutable state; immutable objects are shared.</summary>
    static T3Obj Copy(T3Obj o)
    {
        T3Obj c;
        switch (o)
        {
            case T3TadsObj t: c = new T3TadsObj { Supers = t.Supers, Props = new(t.Props), IsClass = t.IsClass }; break;
            case T3VecObj v: c = new T3VecObj([.. v.Items]); break;
            case T3TableObj t: { var n = new T3TableObj { Default = t.Default }; foreach (var e in t.Map) n.Map[e.Key] = e.Value; c = n; break; }
            case T3StrBufObj b: { var n = new T3StrBufObj(); n.B.Append(b.B); c = n; break; }
            case T3DictObj d: { var n = new T3DictObj { Comparator = d.Comparator }; foreach (var e in d.Words) n.Words[e.Key] = [.. e.Value]; c = n; break; }
            case T3IterObj i: c = new T3IterObj(i.Items, i.Keys) { Pos = i.Pos }; break;
            case T3ByteObj ba: c = new T3ByteObj([.. ba.B]); break;
            case T3GramObj g: { var n = new T3GramObj(); n.Alts.AddRange(g.Alts); c = n; break; }   // addAlt/deleteAlt change the rules
            default: return o;
        }
        c.Meta = o.Meta;
        return c;
    }

    Dictionary<int, T3Obj> Snapshot() => _objs.Where(e => !_transient.Contains(e.Key)).ToDictionary(e => e.Key, e => Copy(e.Value));

    /// <summary>Puts the saved objects back. shortcut: objects created after the snapshot stay (the running code may still
    /// hold them, e.g. the UNDO command's own parse tree), so firstObj/nextObj can still see them; drop them if a game trips over it.</summary>
    void Apply(Dictionary<int, T3Obj> snap)
    {
        foreach (var (id, o) in snap) _objs[id] = Copy(o);
    }

    void TakeInitialSnapshot()
    {
        foreach (var o in _img.Objects) if (o.Transient) _transient.Add((int)o.Id);
        _initial = Snapshot();
    }

    Val Savepoint()
    {
        _undo.Add(Snapshot());
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        return Val.Nil;
    }

    Val Undo()
    {
        if (_undo.Count == 0) return Val.Nil;
        Apply(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        return Val.True;
    }

    Val RestartGame()
    {
        Apply(_initial!);
        _undo.Clear();
        return Val.Nil;
    }

    Val InputFileDialog()
    {
        var path = InputFile?.Invoke(ToText(NArg(0)), IntOf(NArg(1)), IntOf(NArg(2)));
        return path is null ? NewList([Val.Int(2)]) : NewList([Val.Int(0), NewStr(path)]);   // InFileCancel / InFileSuccess
    }

    // ── saved game file: "SKALD-T3S1", image id, next id, objects ────────
    const string SaveMagic = "SKALD-T3S1";

    Val SaveGame()
    {
        var path = FilePath(NArg(0));
        using var w = new BinaryWriter(File.Create(path), Encoding.UTF8);
        w.Write(SaveMagic); w.Write(ImageId); w.Write(_nextId);
        var objs = _objs.Where(e => !_transient.Contains(e.Key) && Kind(e.Value) > 0).ToList();
        w.Write(objs.Count);
        foreach (var (id, o) in objs) { w.Write(id); w.Write(o.Meta); WriteObj(w, o); }
        return Val.Nil;
    }

    Val RestoreGame()
    {
        var path = FilePath(NArg(0));
        if (!File.Exists(path)) throw NewException("File.FileNotFoundException");
        var snap = new Dictionary<int, T3Obj>();
        int next;
        using (var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8))
        {
            if (r.ReadString() != SaveMagic || r.ReadString() != ImageId) throw Fatal("saved game does not belong to this story");
            next = r.ReadInt32();
            for (var n = r.ReadInt32(); n > 0; n--) { var id = r.ReadInt32(); var meta = r.ReadInt32(); var o = ReadObj(r); o.Meta = meta; snap[id] = o; }
        }
        Apply(snap);
        _nextId = Math.Max(_nextId, next);
        _undo.Clear();
        return Val.Nil;
    }

    /// <summary>Object kinds in saved games; 0 = not saved (unchanged image data or open files).</summary>
    static int Kind(T3Obj o) => o switch
    {
        T3TadsObj => 1, T3StrObj => 2, T3ListObj => 3, T3VecObj => 4, T3TableObj => 5, T3BigObj => 6, T3StrBufObj => 7,
        T3DictObj => 8, T3IterObj => 9, T3CtxObj => 10, T3RexObj => 11, T3ClassObj => 12, T3StrCompObj => 13, T3GramObj => 14, T3ByteObj => 15, T3CharsetObj => 16, _ => 0,
    };

    static void WriteVal(BinaryWriter w, Val v) { w.Write((byte)v.T); w.Write(v.N); }
    static Val ReadVal(BinaryReader r) => new((T3Type)r.ReadByte(), r.ReadInt32());
    static void WriteVals(BinaryWriter w, List<Val> l) { w.Write(l.Count); foreach (var v in l) WriteVal(w, v); }
    static List<Val> ReadVals(BinaryReader r) { var l = new List<Val>(); for (var n = r.ReadInt32(); n > 0; n--) l.Add(ReadVal(r)); return l; }

    static void WriteObj(BinaryWriter w, T3Obj o)
    {
        w.Write((byte)Kind(o));
        switch (o)
        {
            case T3TadsObj t:
                w.Write(t.IsClass); w.Write(t.Supers.Length); foreach (var s in t.Supers) w.Write(s);
                w.Write(t.Props.Count); foreach (var (p, v) in t.Props) { w.Write(p); WriteVal(w, v); }
                break;
            case T3StrObj s: w.Write(s.S); break;
            case T3ListObj l: WriteVals(w, l.Items); break;
            case T3VecObj v: WriteVals(w, v.Items); break;
            case T3TableObj t: WriteVal(w, t.Default); w.Write(t.Map.Count); foreach (var (k, v) in t.Map.Values) { WriteVal(w, k); WriteVal(w, v); } break;
            case T3BigObj b: w.Write(b.V); break;
            case T3ByteObj ba: w.Write(ba.B.Length); w.Write(ba.B); break;
            case T3CharsetObj cs: w.Write(cs.Name); break;
            case T3StrBufObj b: w.Write(b.B.ToString()); break;
            case T3DictObj d:
                WriteVal(w, d.Comparator); w.Write(d.Words.Count);
                foreach (var (word, l) in d.Words) { w.Write(word); w.Write(l.Count); foreach (var (obj, prop) in l) { w.Write(obj); w.Write(prop); } }
                break;
            case T3IterObj i: WriteVals(w, i.Items); w.Write(i.Keys is not null); if (i.Keys is not null) WriteVals(w, i.Keys); w.Write(i.Pos); break;
            case T3CtxObj c: WriteVal(w, c.Self); WriteVal(w, c.Target); WriteVal(w, c.Definer); WriteVal(w, c.Prop); break;
            case T3RexObj x: w.Write(x.Source); break;
            case T3ClassObj c: w.Write(c.MetaIdx); w.Write(c.ModObj); break;
            case T3StrCompObj sc:
                w.Write(sc.Trunc); w.Write(sc.CaseSensitive); w.Write(sc.Map.Count);
                foreach (var (ch, (val, uc, lc)) in sc.Map) { w.Write(ch); w.Write(val); w.Write(uc); w.Write(lc); }
                break;
            case T3GramObj g:
                w.Write(g.Alts.Count);
                foreach (var a in g.Alts)
                {
                    w.Write(a.Score); w.Write(a.Badness); w.Write(a.Proc); w.Write(a.Toks.Length);
                    foreach (var t in a.Toks)
                    {
                        w.Write(t.Prop); w.Write(t.Type); w.Write(t.Prod); w.Write(t.Lit); w.Write(t.Enum);
                        w.Write(t.Speech?.Length ?? -1); foreach (var sp in t.Speech ?? []) w.Write(sp);
                    }
                }
                break;
        }
    }

    T3Obj ReadObj(BinaryReader r)
    {
        switch (r.ReadByte())
        {
            case 1:
            {
                var t = new T3TadsObj { IsClass = r.ReadBoolean() };
                t.Supers = new int[r.ReadInt32()];
                for (var i = 0; i < t.Supers.Length; i++) t.Supers[i] = r.ReadInt32();
                for (var n = r.ReadInt32(); n > 0; n--) t.Props[r.ReadUInt16()] = ReadVal(r);
                return t;
            }
            case 2: return new T3StrObj(r.ReadString());
            case 3: return new T3ListObj(ReadVals(r));
            case 4: return new T3VecObj(ReadVals(r));
            case 5:
            {
                var t = new T3TableObj { Default = ReadVal(r) };
                for (var n = r.ReadInt32(); n > 0; n--) { var k = ReadVal(r); t.Map[Key(k)] = (k, ReadVal(r)); }
                return t;
            }
            case 6: return new T3BigObj(r.ReadDecimal());
            case 7: { var b = new T3StrBufObj(); b.B.Append(r.ReadString()); return b; }
            case 8:
            {
                var d = new T3DictObj { Comparator = ReadVal(r) };
                for (var n = r.ReadInt32(); n > 0; n--)
                {
                    var l = d.Words[r.ReadString()] = [];
                    for (var m = r.ReadInt32(); m > 0; m--) l.Add((r.ReadInt32(), r.ReadUInt16()));
                }
                return d;
            }
            case 9: { var items = ReadVals(r); var keys = r.ReadBoolean() ? ReadVals(r) : null; return new T3IterObj(items, keys) { Pos = r.ReadInt32() }; }
            case 10: return new T3CtxObj(ReadVal(r), ReadVal(r), ReadVal(r), ReadVal(r));
            case 11: return new T3RexObj(r.ReadString());
            case 12: return new T3ClassObj(r.ReadInt32(), r.ReadInt32());
            case 13:
            {
                int trunc = r.ReadInt32(); var cs = r.ReadBoolean();
                var map = new Dictionary<char, (string, int, int)>();
                for (var n = r.ReadInt32(); n > 0; n--) map[r.ReadChar()] = (r.ReadString(), r.ReadInt32(), r.ReadInt32());
                return new T3StrCompObj(trunc, cs, map);
            }
            case 15: return new T3ByteObj(r.ReadBytes(r.ReadInt32()));
            case 16: return new T3CharsetObj(r.ReadString());
            case 14:
            {
                var g = new T3GramObj();
                for (var n = r.ReadInt32(); n > 0; n--)
                {
                    int score = r.ReadInt32(), bad = r.ReadInt32(), proc = r.ReadInt32();
                    var toks = new T3GramTok[r.ReadInt32()];
                    for (var k = 0; k < toks.Length; k++)
                    {
                        ushort prop = r.ReadUInt16(); int type = r.ReadInt32(), prod = r.ReadInt32(); var lit = r.ReadString(); var en = r.ReadInt32();
                        var sc = r.ReadInt32();
                        ushort[]? sp = sc < 0 ? null : new ushort[sc];
                        for (var i = 0; i < sc; i++) sp![i] = r.ReadUInt16();
                        toks[k] = new T3GramTok(prop, type, prod, sp, lit, en);
                    }
                    g.Alts.Add(new T3GramAlt(score, bad, proc, toks));
                }
                return g;
            }
            default: throw Fatal("damaged saved game");
        }
    }
}
