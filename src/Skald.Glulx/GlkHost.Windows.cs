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
    (int, int, int) margins;                    // cells kept free beside/below the lower window (left, right, bottom)
    bool marginsOk = true, usesMargins;         // the host supports margins / grid windows are drawn at their real place

    GlkWindow? Win(uint id) => windows.GetValueOrDefault(id);

    /// <summary>The window whose output goes to the lower window of the host: the first text buffer window.</summary>
    GlkWindow? MainWindow => windows.Values.Where(w => w.Type == 3).MinBy(w => w.Id);

    // ---- window tree ------------------------------------------------------------------------------------------

    uint OpenWindow(uint splitId, uint method, uint size, uint type, uint rock)
    {
        if (type is not (2 or 3 or 4) && !(type == 5 && Graphics)) return 0;
        GlkWindow? split = null;
        if (splitId == 0)
        {
            if (root is not null) return 0;
        }
        else if ((split = Win(splitId)) is null) return 0;

        var win = new GlkWindow(NewId(), rock, type) { Hints = new(hints) };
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
        if (Win(id) is not { Type: not 1 } w) return;                              // pair windows cannot be closed by the game
        FlushMain();
        if (w.MouseReq) { w.MouseReq = false; SyncMouse(); }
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
        if (w is { Type: 5 }) { Ref(wRef, (uint)(w.W * CellW)); Ref(hRef, (uint)(w.H * CellH)); return; }   // graphics windows: pixels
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
        // the host has one lower window (the main text buffer). Grid windows above it go into the host's upper window; windows
        // beside or below it are drawn into the margins the host keeps free (SetTextMargins). Without margin support all stack at the top.
        var grids = Grids();
        var main = MainWindow;
        // only text windows drawn by the host count: graphics windows (Counterfeit Monkey's map beside the text) are shown as pictures before the prompt
        var sideways = main is not null && grids.Any(g => g.X + g.W <= main.X || g.X >= main.X + main.W || g.Y >= main.Y + main.H);
        var wanted = main is null || !sideways ? (0, 0, 0) : (main.X, sw - main.X - main.W, sh - main.Y - main.H);
        var replay = false;
        if (wanted != margins)
        {
            FlushMain();
            marginsOk = io.SetTextMargins(wanted.Item1, wanted.Item2, wanted.Item3) || wanted == (0, 0, 0);
            margins = wanted; gridDirty = true;
            replay = marginsOk && io.MarginsKeepWrittenText;      // a terminal leaves written text where it was: wrap it again in the new width
        }
        usesMargins = sideways && marginsOk;
        int rows;
        if (usesMargins)
        {
            rows = Math.Min(main!.Y, sh - 1);
            foreach (var g in grids) { g.DrawX = g.X; g.DrawY = g.Y; }
        }
        else
        {
            rows = Math.Min(grids.Sum(g => g.H), sh - 1);
            var top = 0;
            foreach (var g in grids) { g.DrawX = g.X; g.DrawY = top; top += g.H; }
            if (main is not null) { main.X = 0; main.Y = rows; main.W = sw; main.H = sh - rows; }
        }
        if (rows != upperRows)
        {
            FlushMain();
            io.SplitWindow(rows);
            upperRows = rows;
            gridDirty = true;
        }
        foreach (var g in grids) { g.ResizeGrid(); gridDirty = true; }
        foreach (var g in windows.Values.Where(w => w.Type == 5)) EnsureCanvas(g);
        if (replay) ReplayMain();
    }

    // the host has one lower window: grid windows and further text buffer windows (kept as a scrolling grid, plain text) share the upper block
    List<GlkWindow> Grids() => [.. windows.Values.Where(w => w.Type == 4 || w.Type == 3 && w != MainWindow).OrderBy(w => w.Y).ThenBy(w => w.X)];

    void Place(GlkWindow w, int x, int y, int ww, int hh)
    {
        w.X = x; w.Y = y; w.W = ww; w.H = hh;
        if (w.Type != 1) return;
        var dir = w.Method & 0xF;                                              // 0 left, 1 right, 2 above, 3 below
        var horizontal = dir < 2;
        var total = horizontal ? ww : hh;
        var fixedSize = w.Key?.Type == 5 ? (int)(w.SizeArg / (horizontal ? CellW : CellH)) : (int)Math.Min(w.SizeArg, int.MaxValue);   // graphics windows are sized in pixels
        var size = (w.Method & 0xF0) == 0x20 ? (int)Math.Min(total, (long)total * w.SizeArg / 100) : Math.Min(total, fixedSize);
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
    (ZColor Fg, ZColor Bg) mainColours = (ZColor.Default, ZColor.Default);
    uint mainLink;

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
            if (w != MainWindow) { PutBuffer(w, ch); return; }
            var look = Look(3, s.Style, w.Hints);
            var colours = Colours(3, s.Style, w.Hints);
            if (look != mainStyle || colours != mainColours || s.Link != mainLink) { FlushMain(); mainStyle = look; mainColours = colours; mainLink = s.Link; }
            mainText.Append(RuneText(ch));
        }
        else if (w.Type == 4) PutGrid(w, s, ch);
    }

    /// <summary>A further text buffer window: characters wrap at the width and the window scrolls up when full.</summary>
    void PutBuffer(GlkWindow w, uint ch)
    {
        if (w.Cells.GetLength(0) == 0 || w.Cells.GetLength(1) == 0) return;
        if (ch != '\n')
        {
            if (w.Cx >= w.W) { w.Cx = 0; w.Cy++; }
            ScrollIfFull(w);
            w.Cells[w.Cy, w.Cx] = (int)ch;
            w.CellStyles[w.Cy, w.Cx] = 0;
            w.Cx++;
        }
        else { w.Cx = 0; w.Cy++; ScrollIfFull(w); }
        gridDirty = true;
    }

    static void ScrollIfFull(GlkWindow w)
    {
        while (w.Cy >= w.H)
        {
            for (var r = 1; r < w.H; r++)
                for (var c = 0; c < w.W; c++) { w.Cells[r - 1, c] = w.Cells[r, c]; w.CellStyles[r - 1, c] = w.CellStyles[r, c]; }
            for (var c = 0; c < w.W; c++) { w.Cells[w.H - 1, c] = ' '; w.CellStyles[w.H - 1, c] = 0; }
            w.Cy--;
        }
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

    void Emit(string text, uint link)
    {
        if (link != 0 && io.LinksClickable) io.PrintLink(text, "glk-link:" + link);   // the client sends the href back on a click
        else io.Print(text);
    }

    /// <summary>Prints the pending text of the main window; with <paramref name="keepLastLine"/> the unfinished last line (the prompt) stays pending.</summary>
    void FlushMain(bool keepLastLine = false)
    {
        if (mainText.Length == 0) return;
        var text = mainText.ToString();
        mainText.Clear();
        if (keepLastLine)
        {
            var cut = text.LastIndexOf('\n') + 1;
            mainText.Append(text[cut..]);
            text = text[..cut];
            if (text.Length == 0) return;
        }
        WriteMain(new MainOp(text, mainStyle, mainColours, mainLink));
    }

    // ---- log of the main window (to write it again inside new margins) ------------------------------------------

    /// <summary>One thing written to the main window: text with its look, a picture (with Glk alignment) or a flow break.</summary>
    sealed record MainOp(string? Text, TextStyle Style = TextStyle.Roman, (ZColor Fg, ZColor Bg) Colours = default, uint Link = 0, byte[]? Pic = null, int Align = 0, bool Flow = false);

    readonly List<MainOp> mainLog = [];

    void WriteMain(MainOp op)
    {
        mainLog.Add(op);
        TrimMainLog();
        if (op.Pic is not null) { if (OnImageAligned is not null) OnImageAligned(op.Pic, op.Align); else OnImage?.Invoke(op.Pic); return; }
        if (op.Flow) { OnFlowBreak?.Invoke(); return; }
        var text = op.Text!;
        io.SetTextStyle(op.Style);
        io.SetColor(op.Colours.Fg, op.Colours.Bg);
        for (var i = 0; i < text.Length;)
        {
            var nl = text.IndexOf('\n', i);
            if (nl < 0) { Emit(text[i..], op.Link); break; }
            if (nl > i) Emit(text[i..nl], op.Link);
            io.PrintLine();
            i = nl + 1;
        }
        io.SetTextStyle(TextStyle.Roman);
        io.SetColor(ZColor.Default, ZColor.Default);
    }

    /// <summary>Keeps about one screen of the log: that is all a terminal still shows after the margins changed.</summary>
    void TrimMainLog()
    {
        var limit = Math.Max(4, io.ScreenHeight - 3);
        int Lines(MainOp o) => o.Pic is not null ? 6 : o.Text?.Count(c => c == '\n') ?? 0;
        var total = mainLog.Sum(Lines);
        while (total > limit && mainLog.Count > 1) { total -= Lines(mainLog[0]); mainLog.RemoveAt(0); }
        if (total > limit && mainLog[0].Text is { } t)                       // one long text: keep its last lines
        {
            var cut = t.Length;
            for (var n = 0; n < limit && cut > 0; n++) cut = t.LastIndexOf('\n', Math.Max(0, cut - 2)) is var p and >= 0 ? p : 0;
            mainLog[0] = mainLog[0] with { Text = t[(cut > 0 ? cut + 1 : 0)..] };
        }
    }

    /// <summary>The host kept the text where it was written, but the margins changed: erase the window and write the log again so it wraps in the new width.</summary>
    void ReplayMain()
    {
        if (mainLog.Count == 0) return;
        var ops = mainLog.ToList();
        mainLog.Clear();
        io.EraseWindow(0);
        foreach (var op in ops) WriteMain(op);
    }

    /// <summary>A picture in the main window; margin alignments float it beside the text where the host can.</summary>
    void ShowMainPicture(byte[] data, int align) => WriteMain(new MainOp(null, Pic: data, Align: align));

    void MainFlowBreak()
    {
        FlushMain();
        WriteMain(new MainOp(null, Flow: true));
    }

    /// <summary>Brings the host screen up to date: pending text of the lower window and the grid windows.</summary>
    public void Flush()
    {
        if (windows.Values.Any(w => w.Type == 5 && w.CanvasDirty)) { FlushMain(keepLastLine: true); FlushCanvases(); }   // pictures go before the prompt line
        FlushMain();
        if (usesMargins) gridDirty = true;       // scrolling the lower window moves the cells beside it along: draw them again
        if (!gridDirty) return;
        gridDirty = false;
        var rows = new List<ScreenRow>();
        foreach (var g in Grids())
        {
            for (var r = 0; r < g.H && g.DrawY + r < io.ScreenHeight; r++)
            {
                if (!usesMargins && g.DrawY + r >= upperRows) break;
                var runs = new List<ScreenRun>();
                for (var c = 0; c < g.W;)
                {
                    var st = g.CellStyles[r, c];
                    var sb = new StringBuilder();
                    for (; c < g.W && g.CellStyles[r, c] == st; c++) sb.Append(RuneText((uint)g.Cells[r, c]));
                    runs.Add(new ScreenRun(sb.ToString(), Colours(4, st, g.Hints).Fg, Colours(4, st, g.Hints).Bg, Look(4, st, g.Hints)));
                }
                rows.Add(new ScreenRow(g.DrawY + r + 1, g.DrawX + 1, runs));
            }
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
        if (w.Type == 3 && w == MainWindow) { FlushMain(); mainLog.Clear(); io.EraseWindow(0); }
        else if (w.Type == 4 || w.Type == 3) { w.ClearGrid(); gridDirty = true; }
        else if (w.Type == 5) { EnsureCanvas(w); FillAll(w); w.CanvasDirty = true; }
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

    /// <summary>Tells the client whether any window waits for a click.</summary>
    void SyncMouse() => io.SetMouseInput(windows.Values.Any(w => w.MouseReq));

    /// <summary>A click "glk-mouse:row:column" (1-based screen cell) in a grid window (or "glk-mouse:gfx:window:x:y" in a graphics window) that asked for it becomes a mouse event (x, y 0-based in the window); false = nobody was there.</summary>
    bool MouseEvent(string click, uint eventRef)
    {
        var p = click.Split(':');
        if (p.Length == 5 && p[1] == "gfx")                                     // glk-mouse:gfx:<window>:<x>:<y> = pixel in a graphics window's canvas
        {
            if (!uint.TryParse(p[2], out var id) || !int.TryParse(p[3], out var px) || !int.TryParse(p[4], out var py)) return false;
            if (!windows.TryGetValue(id, out var gw) || gw is not { Type: 5, MouseReq: true } || px < 0 || py < 0 || px >= gw.PW || py >= gw.PH) return false;
            gw.MouseReq = false;
            SyncMouse();
            WriteEvent(eventRef, 4, gw.Id, (uint)px, (uint)py);
            return true;
        }
        if (p.Length != 3 || !int.TryParse(p[1], out var row) || !int.TryParse(p[2], out var col)) return false;
        var w = windows.Values.FirstOrDefault(w => w.MouseReq && row > w.DrawY && row <= w.DrawY + w.H && col > w.DrawX && col <= w.DrawX + w.W);
        if (w is null) return false;
        w.MouseReq = false;
        SyncMouse();
        WriteEvent(eventRef, 4, w.Id, (uint)(col - w.DrawX - 1), (uint)(row - w.DrawY - 1));
        return true;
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
        if (poll)
        {
            if (!DeliverDue(eventRef)) WriteEvent(eventRef, 0, 0, 0, 0);
            return;
        }
        var line = windows.Values.FirstOrDefault(w => w.LineReq);
        var chr = windows.Values.FirstOrDefault(w => w.CharReq);
        var mouse = windows.Values.FirstOrDefault(w => w.MouseReq);
        if ((line is not null || chr is not null || mouse is not null) && io.InputEnded) { EndedByInput = true; vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
        var due = NextDue();
        var wait = due is { } d ? (int)Math.Max(1, (d - DateTime.UtcNow).TotalMilliseconds) : 0;   // 0 = wait for the player without a limit
        if (line is not null || chr is null && mouse is not null)        // a mouse request alone is waited for with a line read: only a click ends it
        {
            // when the host read times out (empty result) and something is due, that is the event and the line request stays
            // (shortcut: text typed so far is lost, the host returns it only on Enter)
            io.SetInputEcho(line is null || !line.NoEcho);
            var r = io.ReadLineAsync(line is null ? 1 : (int)Math.Min(line.LineMax, 1024), wait).GetAwaiter().GetResult();
            if (!r.IsOk || r.Value is null) { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
            if (r.Value.StartsWith("glk-link:", StringComparison.Ordinal))      // a click on a link: the hyperlink event, the line request stays
            {
                if (windows.Values.FirstOrDefault(w => w.LinkReq) is { } lw && uint.TryParse(r.Value.AsSpan(9), out var lv))
                { lw.LinkReq = false; WriteEvent(eventRef, 8, lw.Id, lv, 0); return; }
                Select(eventRef, poll); return;                                 // nobody asked for links: read again
            }
            if (r.Value.StartsWith("glk-mouse:", StringComparison.Ordinal))      // a click on a grid window: the mouse event, a line request stays
            {
                if (MouseEvent(r.Value, eventRef)) return;
                Select(eventRef, poll); return;
            }
            if (due is not null && r.Value.Length == 0 && DeliverDue(eventRef)) return;
            if (line is null) { Select(eventRef, poll); return; }                // only the mouse was asked for: typed text is not wanted
            var typed = r.Value;
            line.LineReq = false;
            var n = StoreLine(line, typed);
            if (line.Stream.Win?.Echo is { } echo) { foreach (var c in typed.EnumerateRunes()) Put(echo, (uint)c.Value); Put(echo, '\n'); }
            WriteEvent(eventRef, 3, line.Id, n, 0);
            return;
        }
        if (chr is not null)
        {
            var r = io.ReadCharAsync(wait).GetAwaiter().GetResult();
            if (!r.IsOk) { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); return; }
            if (r.Value == '\0')
            {
                if (!DeliverDue(eventRef)) { vm.Halt(); WriteEvent(eventRef, 0, 0, 0, 0); }
                return;
            }
            if (r.Value == '\uFFFE' && io.TakeClick() is { } click)             // a click while a key was asked for: the mouse event (the key request stays)
            {
                if (MouseEvent(click, eventRef)) return;
                Select(eventRef, poll); return;
            }
            chr.CharReq = false;
            WriteEvent(eventRef, 2, chr.Id, KeyOf(r.Value), 0);
            return;
        }
        if (due is { } at)
        {
            for (var left = (int)Math.Ceiling((at - DateTime.UtcNow).TotalMilliseconds); left > 0; left = (int)Math.Ceiling((at - DateTime.UtcNow).TotalMilliseconds))
                Thread.Sleep(left);
            if (DeliverDue(eventRef)) return;
        }
        vm.Halt();                                                              // nothing to wait for: the game would hang forever
        WriteEvent(eventRef, 0, 0, 0, 0);
    }

    /// <summary>When the next timer or sound notification event is due; null = none pending.</summary>
    DateTime? NextDue()
    {
        DateTime? d = timerMs > 0 ? timerNext : null;
        foreach (var c in channels.Values)
            if (c.NotifyAt is { } t && (d is null || t < d)) d = t;
        return d;
    }

    /// <summary>Writes the earliest due timer or sound notification event; false when none is due yet.</summary>
    bool DeliverDue(uint eventRef)
    {
        var now = DateTime.UtcNow;
        var snd = channels.Values.Where(c => c.NotifyAt is { } t && t <= now).MinBy(c => c.NotifyAt);
        if (snd is not null && (timerMs == 0 || now < timerNext || snd.NotifyAt <= timerNext))
        {
            WriteEvent(eventRef, 7, 0, snd.Sound, snd.Notify);                   // evtype_SoundNotify
            snd.NotifyAt = null;
            return true;
        }
        if (timerMs > 0 && now >= timerNext)
        {
            timerNext = now.AddMilliseconds(timerMs);
            WriteEvent(eventRef, 1, 0, 0, 0);
            return true;
        }
        return false;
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
