// Skald.Level9 — C# port of the Level 9 interpreter core (level9.c, Level9 5.3 by Glen Summers,
// David Kinder, Alan Staniforth, Simon Baldwin, Dieter Baron and Andreas Scherrer). GPL v2+, see COPYING.
//
// Memory: one byte array. The work space list area (0x8000-0x8FFF in A-code) sits at its start, the game
// file follows at FileBase, so every C pointer becomes an index into M and the list area survives loading
// the next part of a multi-part game.

namespace Skald.Level9;

/// <summary>Callbacks the interpreter needs from the host (os_* functions of level9.c).</summary>
public interface ILevel9Host
{
    /// <summary>One character of game text; '\r' = new line. Paragraphs come without line breaks: the host wraps.</summary>
    void PrintChar(char c);
    void Flush();
    /// <summary>Next input line; null = no line this time (the game asks again), e.g. the input ended.</summary>
    string? Input();
    /// <summary>A key within <paramref name="millis"/> ms, or '\0'.</summary>
    char ReadChar(int millis);
    /// <summary>True stops the #dictionary listing.</summary>
    bool StopList() => false;
    bool SaveFile(byte[] data);
    byte[]? LoadFile();
    /// <summary>File of the next part of a multi-part game (tape games); null = cancel.</summary>
    string? GetGameFile(string current) => null;
    /// <summary>Script for #play: lines read as input.</summary>
    TextReader? OpenScriptFile() => null;
    /// <summary>0 = text only, 1 = line-drawn pictures, 2 = bitmap pictures.</summary>
    void Graphics(int mode) { }
    void ClearGraphics() { }
    void SetColour(int colour, int index) { }
    void DrawLine(int x1, int y1, int x2, int y2, int colour1, int colour2) { }
    void Fill(int x, int y, int colour1, int colour2) { }
    void ShowBitmap(int pic, int x, int y) { }
}

public sealed partial class Level9Interpreter
{
    const uint L9Id = 0x4c393031;   // "L901"
    const int ListAreaSize = 0x800, StackSize = 1024, V1FileSize = 0x600, IBuffSize = 500, RamSaveSlots = 10;
    const int GfxStackSize = 100, FirstLineSize = 96, FilenameSize = 256;
    const int ListRegion = 0x1000;   // room for list area pointers up to 0x9000
    const int FileBase = ListRegion;
    const int Pad = 1024;            // zero bytes after the file: berserk code reads stop there
    public const int SaveSize = 16 + 512 + ListAreaSize + StackSize * 2 + FilenameSize;

    enum GameType { V1, V2, V3, V4 }
    enum MsgType { V1, V2 }
    enum GfxMode { V2, V3A, V3B, V3C }

    readonly ILevel9Host _host;

    byte[] M = new byte[ListRegion + Pad];
    int fileSize;                    // FileSize: bytes from startdata on
    int startdata;

    // pictures: either the game file (M) or a separate picture file
    byte[]? picBuf;
    byte[]? pictureFile;
    int picturedata = -1, picturesize;

    readonly int[] L9Pointers = new int[12];
    int absdatablock, list2ptr, list3ptr, list9startptr, acodeptr;
    int startmd, endmd, endwdp5, wordtable, dictdata, defdict;
    int dictdatalen;
    int startmdV2;

    int wordcase, unpackcount;
    readonly int[] unpackbuf = new int[8];
    int dictptr;
    readonly byte[] threechars = new byte[34];
    GameType L9GameType;
    MsgType L9MsgType;
    string LastGame = "";
    readonly byte[] FirstLine = new byte[FirstLineSize];
    int FirstLinePos;
    int FirstPicture = -1;

    readonly byte[][] ramsavearea = Enumerable.Range(0, RamSaveSlots).Select(_ => new byte[512 + ListAreaSize]).ToArray();

    // workspace (GameState)
    readonly ushort[] vartable = new ushort[256];
    readonly ushort[] stack = new ushort[StackSize];
    int stackptr;

    ushort randomseed, constseed;
    bool Running;
    readonly Random _rand = new();

    readonly byte[] ibuff = new byte[IBuffSize + 2];
    int ibuffptr = -1;               // -1 = NULL
    readonly byte[] obuff = new byte[IBuffSize + 2];
    TextReader? scriptfile;

    bool Cheating;
    int CheatWord;
    (ushort[] vars, byte[] list, ushort[] stack, int sp, int code) CheatWorkspace;

    int reflectflag, scale, gintcolour, option;
    int l9textmode, drawx, drawy, screencalled, showtitle = 1;
    int gfxa5 = -1;
    GfxMode gfx_mode = GfxMode.V2;
    readonly int[] GfxA5Stack = new int[GfxStackSize];
    int GfxA5StackPos;
    readonly int[] GfxScaleStack = new int[GfxStackSize];
    int GfxScaleStackPos;

    int lastchar = '.';
    int lastactualchar;
    int d5;

    int codeptr;
    int code;
    int list9ptr;
    int unpackd3;

    static readonly byte[] exitreversaltable = [0x00, 0x04, 0x06, 0x07, 0x01, 0x08, 0x02, 0x03, 0x05, 0x0a, 0x09, 0x0c, 0x0b, 0xff, 0xff, 0x0f, 0xff, 0xff, 0xff, 0xff];

    readonly ushort[] gnostack = new ushort[128];
    readonly byte[] gnoscratch = new byte[32];
    int @object, gnosp, numobjectfound, searchdepth, inithisearchpos;

    int mdtmode, depthV1, depthV2;

    readonly record struct V1GameInfo(byte DictVal1, byte DictVal2, int DictStart, int[] Ptrs, int AbsData, int MsgStart, int MsgLen);
    static readonly V1GameInfo[] L9V1Games =
    [
        new(0x1a, 0x24, 301, [0x0000, -0x004b, 0x0080, -0x002b, 0x00d0], 0x03b0, 0x0f80, 0x4857),   // Colossal Adventure
        new(0x20, 0x3b, 283, [-0x0583, 0x0000, -0x0508, -0x04e0, 0x0000], 0x0800, 0x1000, 0x39d1),  // Adventure Quest
        new(0x14, 0xff, 153, [-0x00d6, 0x0000, 0x0000, 0x0000, 0x0000], 0x0a20, 0x16bf, 0x420d),    // Dungeon Adventure
        new(0x15, 0x5d, 252, [-0x3e70, 0x0000, -0x3d30, -0x3ca0, 0x0100], 0x4120, -0x3b9d, 0x3988), // Lords of Time
        new(0x15, 0x6c, 284, [-0x00f0, 0x0000, -0x0050, -0x0050, -0x0050], 0x0300, 0x1930, 0x3c17), // Snowball
    ];
    int L9V1Game = -1;

    public Level9Interpreter(ILevel9Host host) => _host = host;

    /// <summary>A-code version 1-4 of the loaded game.</summary>
    public int Version => (int)L9GameType + 1;
    public bool IsRunning => Running;
    public bool HasLineGraphics => picturedata >= 0;
    /// <summary>Lower-cased start of the game's first text (identifies the game, like detect_gfx_mode).</summary>
    public string FirstText => CString(FirstLine, 0);

    // ── helpers ───────────────────────────────────────────────────────────
    int W(int p) => M[p] | (M[p + 1] << 8);
    void SetW(int p, int v) { M[p] = (byte)v; M[p + 1] = (byte)(v >> 8); }
    static int ToLower(int c) => c is >= 'A' and <= 'Z' ? c + 32 : c;
    static int ToUpper(int c) => c is >= 'a' and <= 'z' ? c - 32 : c;
    static bool IsAlnum(int c) => c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    static int Strlen(byte[] b, int i = 0) { int n = 0; while (b[i + n] != 0) n++; return n; }
    static string CString(byte[] b, int i) => new(b.Skip(i).TakeWhile(x => x != 0).Select(x => (char)x).ToArray());
    void SetIbuff(string s)
    {
        int n = Math.Min(s.Length, IBuffSize - 1);
        for (int i = 0; i < n; i++) ibuff[i] = s[i] < 0x80 ? (byte)s[i] : (byte)'?';
        ibuff[n] = 0;
    }

    // ── dictionary unpacking ──────────────────────────────────────────────
    void initdict(int ptr) { dictptr = ptr; unpackcount = 8; }

    int getdictionarycode()
    {
        if (unpackcount != 8) return unpackbuf[unpackcount++];
        int d1 = M[dictptr++], d2;
        unpackbuf[0] = d1 >> 3;
        d2 = M[dictptr++];
        unpackbuf[1] = ((d2 >> 6) + (d1 << 2)) & 0x1f;
        d1 = M[dictptr++];
        unpackbuf[2] = (d2 >> 1) & 0x1f;
        unpackbuf[3] = ((d1 >> 4) + (d2 << 4)) & 0x1f;
        d2 = M[dictptr++];
        unpackbuf[4] = ((d1 << 1) + (d2 >> 7)) & 0x1f;
        d1 = M[dictptr++];
        unpackbuf[5] = (d2 >> 2) & 0x1f;
        unpackbuf[6] = ((d2 << 3) + (d1 >> 5)) & 0x1f;
        unpackbuf[7] = d1 & 0x1f;
        unpackcount = 1;
        return unpackbuf[0];
    }

    int getdictionary(int d0) => d0 >= 0x1a ? getlongcode() : d0 + 0x61;

    int getlongcode()
    {
        int d0 = getdictionarycode();
        if (d0 == 0x10)
        {
            wordcase = 1;
            d0 = getdictionarycode();
            return getdictionary(d0);
        }
        int d1 = getdictionarycode();
        return 0x80 | ((d0 << 5) & 0xe0) | (d1 & 0x1f);
    }

    // ── text output ───────────────────────────────────────────────────────
    void printchar(int c)
    {
        if (Cheating) return;
        c &= 0xff;
        if ((c & 128) != 0) lastchar = c &= 0x7f;
        else if (c != 0x20 && c != 0x0d && (c < '"' || c >= '.'))
        {
            if (lastchar is '!' or '?' or '.') c = ToUpper(c);
            lastchar = c;
        }
        if (c != 0x0d || lastactualchar != 0x0d)   // eat multiple CRs
        {
            _host.PrintChar((char)c);
            if (FirstLinePos < FirstLineSize - 1) FirstLine[FirstLinePos++] = (byte)ToLower(c);
        }
        lastactualchar = c;
    }

    void printstring(string s) { foreach (var ch in s) printchar(ch); }
    void printdecimald0(int d0) => printstring(d0.ToString());
    void error(string s) { foreach (var ch in s) _host.PrintChar(ch); }

    void printautocase(int d0)
    {
        if ((d0 & 128) != 0) printchar(d0);
        else if (wordcase != 0) printchar(ToUpper(d0));
        else if (d5 < 6) printchar(d0);
        else
        {
            wordcase = 0;
            printchar(ToUpper(d0));
        }
    }

    void displaywordref(int Off)
    {
        wordcase = 0;
        d5 = (Off >> 12) & 7;
        Off &= 0xfff;
        if (Off < 0xf80)
        {
            if (mdtmode == 1) printchar(0x20);
            mdtmode = 1;
            int a0 = dictdata, d2 = dictdatalen, d0;
            int oPtr = a0;
            while (d2 != 0 && Off >= W(a0 + 2)) { a0 += 4; d2--; }
            if (a0 == oPtr) a0 = defdict;
            else
            {
                a0 -= 4;
                Off -= W(a0 + 2);
                a0 = startdata + W(a0);
            }
            Off++;
            initdict(a0);
            int a3 = 0;
            while (true)
            {
                d0 = getdictionarycode();
                if (d0 < 0x1c)
                {
                    if (d0 >= 0x1a) d0 = getlongcode();
                    else d0 += 0x61;
                    threechars[a3++] = (byte)d0;
                }
                else
                {
                    d0 &= 3;
                    a3 = d0;
                    if (--Off == 0) break;
                }
            }
            for (int i = 0; i < d0; i++) printautocase(threechars[i]);
            while (true)
            {
                d0 = getdictionarycode();
                if (d0 >= 0x1b) return;
                printautocase(getdictionary(d0));
            }
        }
        if ((d5 & 2) != 0) printchar(0x20);   // prespace
        mdtmode = 2;
        Off &= 0x7f;
        if (Off != 0x7e) printchar(Off);
        if ((d5 & 1) != 0) printchar(0x20);   // postspace
    }

    int getmdlength(ref int ptr)
    {
        int tot = 0, len;
        do
        {
            len = (M[ptr++] - 1) & 0x3f;
            tot += len;
        } while (len == 0x3f);
        return tot;
    }

    void printmessage(int Msg)
    {
        int Msgptr = startmd, len;
        while (Msg > 0 && Msgptr - endmd <= 0)
        {
            int Data = M[Msgptr];
            if ((Data & 128) != 0) { Msgptr++; Msg -= Data & 0x7f; }
            else { len = getmdlength(ref Msgptr); Msgptr += len; }
            Msg--;
        }
        if (Msg < 0 || (M[Msgptr] & 128) != 0) return;
        len = getmdlength(ref Msgptr);
        if (len == 0) return;
        while (len != 0)
        {
            int Data = M[Msgptr++], Off;
            len--;
            if ((Data & 128) != 0)
            {
                Off = (Data << 8) + M[Msgptr++];   // long form (reverse word)
                len--;
            }
            else Off = (M[wordtable + Data * 2] << 8) + M[wordtable + Data * 2 + 1];
            if (Off == 0x8f80) break;
            displaywordref(Off);
        }
    }

    // v2 messages
    int msglenV2(ref int ptr)
    {
        int i = 0, a;
        if (ptr >= startdata + fileSize) return 0;   // catch berserking code
        while ((a = M[ptr]) == 0)
        {
            ptr++;
            if (ptr >= startdata + fileSize) return 0;
            i += 255;
        }
        return i + a;
    }

    void printcharV2(int c)
    {
        if (c == 0x25) c = 0xd;
        else if (c == 0x5f) c = 0x20;
        printautocase(c);
    }

    void displaywordV2(int ptr, int msg)
    {
        if (msg == 0) return;
        while (--msg != 0) { int len = msglenV2(ref ptr); ptr += len; }   // C: ptr advanced over the 0 bytes first
        int n = msglenV2(ref ptr);
        while (--n > 0)
        {
            int a = M[++ptr];
            if (a < 3) return;
            if (a >= 0x5e) displaywordV2(startmdV2 - 1, a - 0x5d);
            else printcharV2(a + 0x1d);
        }
    }

    int msglenV1(ref int ptr)
    {
        int ptr2 = ptr;
        while (ptr2 < startdata + fileSize && M[ptr2++] != 1) { }
        return ptr2 - ptr;
    }

    void displaywordV1(int ptr, int msg)
    {
        while (msg-- != 0) ptr += msglenV1(ref ptr);
        int n = msglenV1(ref ptr);
        while (--n > 0)
        {
            int a = M[ptr++];
            if (a < 3) return;
            if (a >= 0x5e) displaywordV1(startmdV2, a - 0x5e);
            else printcharV2(a + 0x1d);
        }
    }

    bool amessageV2(int ptr, int msg, ref long w, ref long c)
    {
        if (msg == 0) return false;
        while (--msg != 0) { int len = msglenV2(ref ptr); ptr += len; }   // C: ptr advanced over the 0 bytes first
        if (ptr >= startdata + fileSize) return false;
        int n = msglenV2(ref ptr);
        while (--n > 0)
        {
            int a = M[++ptr];
            if (a < 3) return true;
            if (a >= 0x5e)
            {
                if (++depthV2 > 10 || !amessageV2(startmdV2 - 1, a - 0x5d, ref w, ref c)) { depthV2--; return false; }
                depthV2--;
            }
            else
            {
                int ch = a + 0x1d;
                if (ch == 0x5f || ch == ' ') w++; else c++;
            }
        }
        return true;
    }

    bool amessageV1(int ptr, int msg, ref long w, ref long c)
    {
        while (msg-- != 0) ptr += msglenV1(ref ptr);
        if (ptr >= startdata + fileSize) return false;
        int n = msglenV1(ref ptr);
        while (--n > 0)
        {
            int a = M[ptr++];
            if (a < 3) return true;
            if (a >= 0x5e)
            {
                if (++depthV1 > 10 || !amessageV1(startmdV2, a - 0x5e, ref w, ref c)) { depthV1--; return false; }
                depthV1--;
            }
            else
            {
                int ch = a + 0x1d;
                if (ch == 0x5f || ch == ' ') w++; else c++;
            }
        }
        return true;
    }

    bool analyseV2(out double wl)
    {
        long words = 0, chars = 0;
        wl = 0;
        for (int i = 1; i < 256; i++)
        {
            long w = 0, c = 0;
            if (!amessageV2(startmd, i, ref w, ref c)) return false;
            words += w; chars += c;
        }
        wl = words != 0 ? (double)chars / words : 0.0;
        return true;
    }

    bool analyseV1(out double wl)
    {
        long words = 0, chars = 0;
        wl = 0;
        for (int i = 0; i < 256; i++)
        {
            long w = 0, c = 0;
            if (!amessageV1(startmd, i, ref w, ref c)) return false;
            words += w; chars += c;
        }
        wl = words != 0 ? (double)chars / words : 0.0;
        return true;
    }

    void printmessageV2(int Msg)
    {
        if (L9MsgType == MsgType.V2) displaywordV2(startmd, Msg);
        else displaywordV1(startmd, Msg);
    }
}
