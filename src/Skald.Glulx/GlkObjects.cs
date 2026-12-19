namespace Skald.Glulx;

/// <summary>Glk window (wintype 1 pair, 2 blank, 3 text buffer, 4 text grid, 5 graphics).</summary>
sealed class GlkWindow(uint id, uint rock, uint type)
{
    public readonly uint Id = id, Rock = rock, Type = type;
    public GlkWindow? Parent, Child1, Child2;   // pair: Child1 = top/left, Child2 = bottom/right
    public uint Method, SizeArg;                // pair: split method and size (applies to Key)
    public GlkWindow? Key;
    public GlkStream Stream = null!;
    public Dictionary<(uint wintype, uint style, uint hint), int> Hints = [];   // style hints as they were when the window opened (Glk: later hints do not change open windows)
    public GlkStream? Echo;
    public int X, Y, W, H;                      // layout rectangle in cells
    public int DrawX, DrawY;                    // where a grid window is drawn on the host screen

    // input requests
    public bool LineReq, CharReq, LineUni, CharUni, LinkReq, MouseReq, NoEcho;
    public uint LineBuf, LineMax;

    // graphics window: RGBA canvas in virtual pixels (cells times GlkHost.CellW/CellH)
    public byte[] Pix = [];
    public int PW, PH;
    public uint Background = 0xFFFFFF;
    public bool CanvasDirty;

    // text grid: code point and style per cell
    public int Cx, Cy;
    public int[,] Cells = new int[0, 0];
    public byte[,] CellStyles = new byte[0, 0];

    public void ResizeGrid()
    {
        var w = Math.Max(0, W);
        var h = Math.Max(0, H);
        if (Cells.GetLength(1) == w && Cells.GetLength(0) == h) return;
        var cells = new int[h, w];
        var styles = new byte[h, w];
        for (var r = 0; r < h; r++)
            for (var c = 0; c < w; c++)
                if (r < Cells.GetLength(0) && c < Cells.GetLength(1)) { cells[r, c] = Cells[r, c]; styles[r, c] = CellStyles[r, c]; }
                else cells[r, c] = ' ';
        Cells = cells;
        CellStyles = styles;
    }

    public void ClearGrid()
    {
        for (var r = 0; r < Cells.GetLength(0); r++)
            for (var c = 0; c < Cells.GetLength(1); c++) { Cells[r, c] = ' '; CellStyles[r, c] = 0; }
        Cx = Cy = 0;
    }
}

enum GlkStreamKind { Window, Memory, File }

/// <summary>Glk stream: output of a window, a memory buffer in the game's memory, or a file.</summary>
sealed class GlkStream(uint id, uint rock, GlkStreamKind kind, uint mode)
{
    public readonly uint Id = id, Rock = rock, Mode = mode;   // mode 1 write, 2 read, 3 read/write, 5 append
    public readonly GlkStreamKind Kind = kind;
    public GlkWindow? Win;
    public uint Style;
    public uint Link;                         // hyperlink value of the text written (0 = none)
    public uint Buf, Len, Pos;                // memory stream
    public bool Uni;
    public Stream? File;                      // file stream (or the bytes of a resource)
    public bool Text;
    public uint ReadCount, WriteCount;
    public bool Writable => Mode != 2;
    public bool Readable => Mode is 2 or 3;
}

/// <summary>Glk file reference: a path below the save directory plus its usage.</summary>
sealed class GlkFileRef(uint id, uint rock, string path, uint usage)
{
    public readonly uint Id = id, Rock = rock, Usage = usage;
    public readonly string Path = path;
}
