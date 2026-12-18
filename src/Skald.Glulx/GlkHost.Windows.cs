using System.Text;
using Skald.IO;

namespace Skald.Glulx;

public sealed partial class GlkHost
{
    readonly Dictionary<uint, GlkWindow> windows = [];
    GlkWindow? root;
    GlkStream? current;
    int upperRows = -1;
    bool gridDirty;

    GlkWindow? Win(uint id) => windows.GetValueOrDefault(id);

    /// <summary>The window whose output goes to the lower window of the host: the first text buffer window.</summary>
    GlkWindow? MainWindow => windows.Values.Where(w => w.Type == 3).MinBy(w => w.Id);

    // ---- window tree ------------------------------------------------------------------------------------------

    uint OpenWindow(uint splitId, uint method, uint size, uint type, uint rock)
    {
        if (type is not (2 or 3 or 4)) return 0;                               // graphics windows are not offered
        GlkWindow? split = null;
        if (splitId == 0)
        {
            if (root is not null) return 0;
        }
        else if ((split = Win(splitId)) is null) return 0;

        var win = new GlkWindow(NewId(), rock, type);
        win.Stream = new GlkStream(NewId(), 0, GlkStreamKind.Window, 1) { Win = win };
        streams[win.Stream.Id] = win.Stream;
        windows[win.Id] = win;

        if (split is null) root = win;
        else
        {
            var pair = new GlkWindow(NewId(), 0, 1) { Method = method, SizeArg = size, Key = win, Parent = split.Parent };
            windows[pair.Id] = pair;
            var first = (method & 0xF) is 2 or 0;                              // above / left: the new window comes first
            pair.Child1 = first ? win : split;
            pair.Child2 = first ? split : win;
            win.Parent = pair;
            ReplaceChild(split.Parent, split, pair);
            split.Parent = pair;
        }
        Relayout();
        return win.Id;
    }

    void ReplaceChild(GlkWindow? parent, GlkWindow old, GlkWindow replacement)
    {
        if (parent is null) root = replacement;
        else if (parent.Child1 == old) parent.Child1 = replacement;
        else parent.Child2 = replacement;
        replacement.Parent = parent;
    }

    void CloseWindow(uint id, uint result)
    {
        if (Win(id) is not { } w) return;
        FlushMain();
        RefStruct(result, w.Stream.ReadCount, w.Stream.WriteCount);
        if (w.Parent is { } pair)
        {
            var sibling = pair.Child1 == w ? pair.Child2! : pair.Child1!;
            ReplaceChild(pair.Parent, pair, sibling);
            windows.Remove(pair.Id);
        }
        else root = null;
        Discard(w);
        Relayout();
    }

    void Discard(GlkWindow w)
    {
        if (w.Child1 is not null) Discard(w.Child1);
        if (w.Child2 is not null) Discard(w.Child2);
        windows.Remove(w.Id);
        streams.Remove(w.Stream?.Id ?? 0);
        if (current == w.Stream) current = null;
        foreach (var o in windows.Values) if (o.Echo == w.Stream) o.Echo = null;
    }

    uint Sibling(GlkWindow? w) => w?.Parent is { } p ? (p.Child1 == w ? p.Child2 : p.Child1)?.Id ?? 0 : 0;

    uint IterateWindow(uint after, uint rockRef) => Iterate(windows.Keys, after, rockRef, id => windows[id].Rock);

    /// <summary>Next object after <paramref name="after"/> in creation order (0 = first); fills the rock output reference.</summary>
    uint Iterate(IEnumerable<uint> ids, uint after, uint rockRef, Func<uint, uint> rock)
    {
        var next = ids.Order().FirstOrDefault(i => i > after);
        if (next != 0) Ref(rockRef, rock(next));
        return next;
    }

    void GetSize(uint id, uint wRef, uint hRef)
    {
        var w = Win(id);
        Ref(wRef, (uint)(w?.W ?? 0));
        Ref(hRef, (uint)(w?.H ?? 0));
    }

    void GetArrangement(uint id, uint methodRef, uint sizeRef, uint keyRef)
    {
        var w = Win(id);
        Ref(methodRef, w?.Type == 1 ? w.Method : 0);
        Ref(sizeRef, w?.Type == 1 ? w.SizeArg : 0);
        Ref(keyRef, w?.Type == 1 ? w.Key?.Id ?? 0 : 0);
    }

    void SetArrangement(uint id, uint method, uint size, uint keyId)
    {
        if (Win(id) is not { Type: 1 } pair) return;
        pair.Method = method;
        pair.SizeArg = size;
        if (Win(keyId) is { } key) pair.Key = key;
        Relayout();
    }

    // ---- layout ----------------------------------------------------------------------------------------------

    void Relayout()
    {
        var sw = Math.Max(1, io.ScreenWidth);
        var sh = Math.Max(2, io.ScreenHeight);
        if (root is not null) Place(root, 0, 0, sw, sh);
        // the host has one lower window: it gets what the grid windows leave over
        var grids = Grids();
        var rows = Math.Min(grids.Sum(g => g.H), sh - 1);
        if (MainWindow is { } main) { main.X = 0; main.Y = rows; main.W = sw; main.H = sh - rows; }
        if (rows != upperRows)
        {
            FlushMain();
            io.SplitWindow(rows);
            upperRows = rows;
            gridDirty = true;
        }
        foreach (var g in grids) { g.ResizeGrid(); gridDirty = true; }
    }

    List<GlkWindow> Grids() => [.. windows.Values.Where(w => w.Type == 4).OrderBy(w => w.Y).ThenBy(w => w.X)];

    void Place(GlkWindow w, int x, int y, int ww, int hh)
    {
        w.X = x; w.Y = y; w.W = ww; w.H = hh;
        if (w.Type != 1) return;
        var dir = w.Method & 0xF;                                              // 0 left, 1 right, 2 above, 3 below
        var horizontal = dir < 2;
        var total = horizontal ? ww : hh;
        var size = (w.Method & 0xF0) == 0x20 ? (int)Math.Min(total, (long)total * w.SizeArg / 100) : (int)Math.Min((uint)total, w.SizeArg);
        var keyFirst = w.Key == w.Child1;
        var firstSize = keyFirst ? size : total - size;
        var c1 = w.Child1!;
        var c2 = w.Child2!;
        if (horizontal) { Place(c1, x, y, firstSize, hh); Place(c2, x + firstSize, y, ww - firstSize, hh); }
        else { Place(c1, x, y, ww, firstSize); Place(c2, x, y + firstSize, ww, hh - firstSize); }
    }

    // ---- window output ---------------------------------------------------------------------------------------

    readonly StringBuilder mainText = new();
    TextStyle mainStyle = TextStyle.Roman;

    void Put(GlkStream? s, uint ch)
    {
        if (s is null) return;
        s.WriteCount++;
        switch (s.Kind)
        {
            case GlkStreamKind.Window: PutWindow(s.Win!, s, ch); break;
            case GlkStreamKind.Memory: PutMemory(s, ch); break;
            case GlkStreamKind.File: PutFile(s, ch); break;
        }
    }

    void PutWindow(GlkWindow w, GlkStream s, uint ch)
    {
        if (w.Echo is { } echo) Put(echo, ch);
        if (w.Type == 3)
        {
            if (w != MainWindow) return;
            var look = Look(3, s.Style);
            if (look != mainStyle) { FlushMain(); mainStyle = look; }
            mainText.Append(RuneText(ch));
        }
        else if (w.Type == 4) PutGrid(w, s, ch);
    }

    void PutGrid(GlkWindow w, GlkStream s, uint ch)
    {
        if (w.Cells.GetLength(0) == 0 || w.Cells.GetLength(1) == 0) return;
        if (ch == '\n') { w.Cx = 0; w.Cy++; return; }
        if (w.Cx >= w.W) { w.Cx = 0; w.Cy++; }
        if (w.Cy >= w.H) return;
        w.Cells[w.Cy, w.Cx] = (int)ch;
        w.CellStyles[w.Cy, w.Cx] = (byte)s.Style;
        w.Cx++;
        gridDirty = true;
    }

    void FlushMain()
    {
        if (mainText.Length == 0) return;
        var text = mainText.ToString();
        mainText.Clear();
        io.SetTextStyle(mainStyle);
        for (var i = 0; i < text.Length;)
        {
            var nl = text.IndexOf('\n', i);
            if (nl < 0) { io.Print(text[i..]); break; }
            if (nl > i) io.Print(text[i..nl]);
            io.PrintLine();
            i = nl + 1;
        }
        io.SetTextStyle(TextStyle.Roman);
    }

    /// <summary>Brings the host screen up to date: pending text of the lower window and the grid windows.</summary>
    public void Flush()
    {
        FlushMain();
        if (!gridDirty) return;
        gridDirty = false;
        var rows = new List<ScreenRow>();
        var top = 0;
        foreach (var g in Grids())
        {
            for (var r = 0; r < g.H && top + r < upperRows; r++)
            {
                var runs = new List<ScreenRun>();
                for (var c = 0; c < g.W;)
                {
                    var st = g.CellStyles[r, c];
                    var sb = new StringBuilder();
                    for (; c < g.W && g.CellStyles[r, c] == st; c++) sb.Append(RuneText((uint)g.Cells[r, c]));
                    runs.Add(new ScreenRun(sb.ToString(), ZColor.Default, ZColor.Default, Look(4, st)));
                }
                rows.Add(new ScreenRow(top + r + 1, g.X + 1, runs));
            }
            top += g.H;
        }
        if (rows.Count == 0) return;
        io.SetWindow(1);
        io.DrawScreenRows(rows);
        io.SetTextStyle(TextStyle.Roman);
        io.SetColor(ZColor.Default, ZColor.Default);
        io.SetWindow(0);
    }

    void ClearWindow(GlkWindow? w)
    {
        if (w is null) return;
        if (w.Type == 3 && w == MainWindow) { FlushMain(); io.EraseWindow(0); }
        else if (w.Type == 4) { w.ClearGrid(); gridDirty = true; }
    }

    void MoveCursor(GlkWindow? w, uint x, uint y)
    {
        if (w is not { Type: 4 }) return;
        w.Cx = (int)Math.Min(x, int.MaxValue);
        w.Cy = (int)Math.Min(y, int.MaxValue);
    }

    // ---- events ----------------------------------------------------------------------------------------------

    /// <summary>True when the program stopped because the player is gone (or the scripted input of a test ran out) while it waited for input.</summary>
    public bool EndedByInput { get; private set; }

    uint timerMs;
    DateTime timerNext;

    void SetTimer(uint ms)
    {
        timerMs = ms;
        timerNext = DateTime.UtcNow.AddMilliseconds(ms);
    }

    void RequestLine(GlkWindow? w, uint buf, uint max, bool uni)
    {
        if (w is not { Type: 3 or 4 }) return;
        w.LineReq = true; w.LineBuf = buf; w.LineMax = max; w.LineUni = uni;
    }

    void RequestChar(GlkWindow? w, bool uni)
    {
        if (w is not { Type: 3 or 4 }) return;
        w.CharReq = true; w.CharUni = uni;
    }

    void CancelLine(GlkWindow? w, uint eventRef)
    {
        if (w is null || !w.LineReq) { WriteEvent(eventRef, 0, 0, 0, 0); return; }
        w.LineReq = false;
        WriteEvent(eventRef, 3, w.Id, 0, 0);
    }

    void WriteEvent(uint r, uint type, uint win, uint v1, uint v2)
    {
        RefStruct(r, type, win, v1, v2);
    }

    /// <summary>Waits for an event (glk_select) or looks for one without waiting (glk_select_poll).</summary>
    void Select(uint eventRef, bool poll)
    {
        Flush();
        var timerDue = timerMs > 0 && DateTime.UtcNow >= timerNext;
        if (poll)
        {
            if (timerDue) { timerNext = DateTime.UtcNow.AddMilliseconds(timerMs); WriteEvent(eventRef, 1, 0, 0, 0); }
            else WriteEvent(eventRef, 0, 0, 0, 0);
            return;
        }
        var line = windows.Values.FirstOrDefault(w => w.LineReq);
        var chr = windows.Values.FirstOrDefault(w => w.CharReq);
        if ((line is not null || chr is not null) && io.InputEnded) { EndedByInput = true; vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
        if (line is not null)
        {
            // a timer cannot interrupt a line input of the host
            var r = io.ReadLineAsync((int)Math.Min(line.LineMax, 1024)).GetAwaiter().GetResult();
            if (!r.IsOk || r.Value is null) { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
            var typed = r.Value;
            line.LineReq = false;
            var n = StoreLine(line, typed);
            if (line.Stream.Win?.Echo is { } echo) { foreach (var c in typed.EnumerateRunes()) Put(echo, (uint)c.Value); Put(echo, '\n'); }
            WriteEvent(eventRef, 3, line.Id, n, 0);
            return;
        }
        if (chr is not null)
        {
            var wait = timerMs > 0 ? (int)Math.Max(1, (timerNext - DateTime.UtcNow).TotalMilliseconds) : 0;
            var r = io.ReadCharAsync(wait).GetAwaiter().GetResult();
            if (!r.IsOk) { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
            if (r.Value == '\0')
            {
                if (timerMs > 0) { timerNext = DateTime.UtcNow.AddMilliseconds(timerMs); WriteEvent(eventRef, 1, 0, 0, 0); }
                else { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); }
                return;
            }
            chr.CharReq = false;
            WriteEvent(eventRef, 2, chr.Id, KeyOf(r.Value), 0);
            return;
        }
        if (timerMs > 0)
        {
            var left = (int)(timerNext - DateTime.UtcNow).TotalMilliseconds;
            if (left > 0) Thread.Sleep(left);
            timerNext = DateTime.UtcNow.AddMilliseconds(timerMs);
            WriteEvent(eventRef, 1, 0, 0, 0);
            return;
        }
        vm.Halt();                                                              // nothing to wait for: the game would hang forever
        WriteEvent(eventRef, 0, 0, 0, 0);
    }

    /// <summary>Host key to Glk character or special key code.</summary>
    static uint KeyOf(char c) => c switch
    {
        '\r' or '\n' => 0xFFFFFFFA,                                             // keycode_Return
        (char)129 => 0xFFFFFFFC, (char)130 => 0xFFFFFFFB,                       // up, down
        (char)131 => 0xFFFFFFFE, (char)132 => 0xFFFFFFFD,                       // left, right
        (char)27 => 0xFFFFFFF8, (char)8 or (char)127 => 0xFFFFFFF9,             // escape, delete
        '\t' => 0xFFFFFFF7,
        _ => c,
    };

    /// <summary>Writes the typed line into the game's buffer; returns the number of characters stored.</summary>
    uint StoreLine(GlkWindow w, string typed)
    {
        var cps = typed.EnumerateRunes().Select(r => (uint)r.Value).Take((int)w.LineMax).ToList();
        for (var i = 0; i < cps.Count; i++)
        {
            if (w.LineUni) vm.WriteWord(w.LineBuf + 4 * (uint)i, cps[i]);
            else vm.WriteByte(w.LineBuf + (uint)i, (byte)(cps[i] > 255 ? '?' : cps[i]));
        }
        return (uint)cps.Count;
    }
}
