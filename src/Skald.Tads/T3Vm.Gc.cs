namespace Skald.Tads;

/// <summary>
/// Garbage collection (mark and sweep), like the reference: every string, list and parse tree is an object, so a long game
/// otherwise piles up millions of them (firstObj/nextObj loops and the undo snapshots of all objects get slower each turn).
/// </summary>
public sealed partial class T3Vm
{
    int _objsAfterGc;

    /// <summary>Removes objects nothing can reach any more. Runs only while the program waits for input, so no native code holds
    /// values in C# variables. shortcut: dictionary entries and WeakRefLookupTable count as strong references (keep more than the
    /// reference does, never less).</summary>
    internal void CollectGarbage()
    {
        if (_objs.Count < _objsAfterGc + Math.Max(20000, _objsAfterGc)) return;   // amortised: only when the count has doubled
        var live = new HashSet<int>();
        var work = new Stack<int>();
        void MarkId(int id) { if (live.Add(id)) work.Push(id); }
        void Mark(Val v) { if (v.T == T3Type.Obj) MarkId(v.N); }
        void MarkAll(IEnumerable<Val> vs) { foreach (var v in vs) Mark(v); }

        foreach (var o in _img.Objects) MarkId((int)o.Id);   // the root set: objects of the image file
        foreach (var id in _transient) MarkId(id);           // not in the undo snapshots, so they must stay
        foreach (var id in _classOf.Values) MarkId(id);
        for (var i = 0; i < _sp; i++) Mark(_stk[i]);
        Mark(_r0); Mark(_sayFunc);
        while (work.Count > 0)
        {
            switch (_objs.GetValueOrDefault(work.Pop()))
            {
                case T3TadsObj t: foreach (var s in t.Supers) MarkId(s); MarkAll(t.Props.Values); break;
                case T3ListObj l: MarkAll(l.Items); break;
                case T3VecObj v: MarkAll(v.Items); break;
                case T3IterObj it: MarkAll(it.Items); if (it.Keys is { } k) MarkAll(k); break;
                case T3TableObj tb: foreach (var (key, val) in tb.Map.Values) { Mark(key); Mark(val); } Mark(tb.Default); break;
                case T3CtxObj c: Mark(c.Self); Mark(c.Target); Mark(c.Definer); break;
                case T3DictObj d: Mark(d.Comparator); foreach (var l in d.Words.Values) foreach (var e in l) MarkId(e.Obj); break;
                case T3GramObj g: foreach (var a in g.Alts) { MarkId(a.Proc); foreach (var tok in a.Toks) MarkId(tok.Prod); } break;
                case T3ClassObj c: MarkId(c.ModObj); break;
                case T3HttpReqObj hr: MarkId(hr.Server); break;
            }
        }
        foreach (var id in _objs.Keys.Where(k => !live.Contains(k)).ToList()) _objs.Remove(id);
        _objsAfterGc = _objs.Count;
    }
}
