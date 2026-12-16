// Skald.Level9 — GPL v2+ (see COPYING). Line-drawn pictures (level9.c): the picture data is a set of
// subroutines of drawing instructions; the host draws the lines and fills.

namespace Skald.Level9;

public sealed partial class Level9Interpreter
{
    int scalex(int x) => gfx_mode != GfxMode.V3C ? x >> 6 : x >> 5;
    int scaley(int y) => gfx_mode == GfxMode.V2 ? 127 - (y >> 7) : 95 - (((y >> 5) + (y >> 6)) >> 3);

    void detect_gfx_mode()
    {
        if (L9GameType != GameType.V3) { gfx_mode = GfxMode.V2; return; }
        var fl = FirstText;   // these V3 games use graphics logic similar to the V2 games
        if (fl.Contains("price of magik") || fl.Contains("the archers") || fl.Contains("secret diary of adrian mole")
            || (fl.Contains("worm in paradise") && !fl.Contains("silicon dreams")))
            gfx_mode = GfxMode.V3A;
        else if (fl.Contains("growing pains of adrian mole")) gfx_mode = GfxMode.V3B;
        else if (fl.Contains("jewels of darkness") && picturesize < 11000) gfx_mode = GfxMode.V3B;
        else if (fl.Contains("silicon dreams"))
            gfx_mode = picturesize > 11000
                || (M[startdata] == 0x14 && M[startdata + 1] == 0x7d)    // Return to Eden /SD (PC)
                || (M[startdata] == 0xd7 && M[startdata + 1] == 0x7c)    // Worm in Paradise /SD (PC)
                ? GfxMode.V3C : GfxMode.V3B;
        else gfx_mode = GfxMode.V3C;
    }

    void _screen()
    {
        int mode = 0;
        if (L9GameType == GameType.V3 && FirstLine[0] == 0)
        {
            if (M[codeptr++] != 0) codeptr++;
            return;
        }
        detect_gfx_mode();
        l9textmode = M[codeptr++];
        if (l9textmode != 0)
        {
            if (L9GameType == GameType.V4) mode = 2;
            else if (picturedata >= 0) mode = 1;
        }
        _host.Graphics(mode);
        screencalled = 1;
        if (l9textmode != 0)
        {
            codeptr++;
            _host.ClearGraphics();
            if (showtitle == 1 && mode == 2)   // title picture
            {
                showtitle = 0;
                _host.ShowBitmap(0, 0, 0);
            }
        }
    }

    void cleartg()
    {
        int d0 = M[codeptr++];
        if (d0 != 0 && l9textmode != 0) _host.ClearGraphics();
    }

    bool validgfxptr(int a5) => a5 >= picturedata && a5 < picturedata + picturesize;

    bool findsub(int d0, out int a5)
    {
        var p = picBuf!;
        int d1 = d0 << 4, d2 = d1 >> 8, d3, d4;
        a5 = picturedata;
        while (true)
        {
            d3 = p[a5++];
            if (!validgfxptr(a5)) return false;
            if ((d3 & 0x80) != 0) return false;
            if (d2 == d3 && (d1 & 0xff) == (p[a5] & 0xf0))
            {
                a5 += 2;
                return true;
            }
            d3 = p[a5++] & 0x0f;
            if (!validgfxptr(a5)) return false;
            d4 = p[a5];
            if ((d3 | d4) == 0) return false;
            a5 += (d3 << 8) + d4 - 2;
            if (!validgfxptr(a5)) return false;
        }
    }

    void gosubd0(int d0, ref int a5)
    {
        if (GfxA5StackPos >= GfxStackSize) return;
        GfxA5Stack[GfxA5StackPos++] = a5;
        GfxScaleStack[GfxScaleStackPos++] = scale;
        if (!findsub(d0, out var n))
        {
            a5 = GfxA5Stack[--GfxA5StackPos];
            scale = GfxScaleStack[--GfxScaleStackPos];
        }
        else a5 = n;
    }

    void newxy(int x, int y)
    {
        drawx += (x * scale) & ~7;
        drawy += (y * scale) & ~7;
    }

    // short draw/move: one byte iixxxyyy (x, y with sign bit)
    (int x, int y) getxy1(int d7)
    {
        int x = (d7 & 0x18) >> 3;
        if ((d7 & 0x20) != 0) x = (x | 0xfc) - 0x100;
        int y = (d7 & 0x3) << 2;
        if ((d7 & 0x4) != 0) y = (y | 0xf0) - 0x100;
        if ((reflectflag & 2) != 0) x = -x;
        if ((reflectflag & 1) != 0) y = -y;
        return (x, y);
    }

    // long draw/move: two bytes iiiiixxxxxxyyyyy
    (int x, int y) getxy2(int d7, ref int a5)
    {
        int xy = (d7 << 8) + picBuf![a5++];
        int x = (xy & 0x3e0) >> 5;
        if ((xy & 0x400) != 0) x = (x | 0xe0) - 0x100;
        int y = (xy & 0xf) << 2;
        if ((xy & 0x10) != 0) y = (y | 0xc0) - 0x100;
        if ((reflectflag & 2) != 0) x = -x;
        if ((reflectflag & 1) != 0) y = -y;
        return (x, y);
    }

    void line(int x, int y)
    {
        int x1 = drawx, y1 = drawy;
        newxy(x, y);
        _host.DrawLine(scalex(x1), scaley(y1), scalex(drawx), scaley(drawy), gintcolour & 3, option & 3);
    }

    static readonly int[] sizetable = [0x02, 0x04, 0x06, 0x07, 0x09, 0x0c, 0x10];

    void size(int d7)
    {
        d7 &= 7;
        if (d7 != 0)
        {
            int d0 = (scale * sizetable[d7 - 1]) >> 3;
            scale = d0 < 0x100 ? d0 : 0xff;
        }
        else
        {
            scale = 0x80;   // sizereset
            if (gfx_mode is GfxMode.V2 or GfxMode.V3A) GfxScaleStackPos = 0;
        }
    }

    void gintfill(int d7)
    {
        d7 = (d7 & 7) == 0 ? gintcolour : d7 & 3;
        _host.Fill(scalex(drawx), scaley(drawy), d7 & 3, option & 3);
    }

    void reflect(int d7)
    {
        if ((d7 & 4) != 0)
        {
            d7 &= 3;
            d7 ^= reflectflag;
        }
        reflectflag = d7;
    }

    bool rts(ref int a5)
    {
        if (GfxA5StackPos <= 0) return false;
        a5 = GfxA5Stack[--GfxA5StackPos];
        if (GfxScaleStackPos > 0) scale = GfxScaleStack[--GfxScaleStackPos];
        return true;
    }

    bool getinstruction(ref int a5)
    {
        var p = picBuf!;
        int d7 = p[a5++];
        if ((d7 & 0xc0) != 0xc0)
        {
            switch ((d7 >> 6) & 3)
            {
                case 0: { var (x, y) = getxy1(d7); line(x, y); break; }            // sdraw
                case 1: { var (x, y) = getxy1(d7); newxy(x, y); break; }           // smove
                case 2: gosubd0(d7 & 0x3f, ref a5); break;                          // sgosub
            }
        }
        else if ((d7 & 0x38) != 0x38)
        {
            switch ((d7 >> 3) & 7)
            {
                case 0: { var (x, y) = getxy2(d7, ref a5); line(x, y); break; }    // draw
                case 1: { var (x, y) = getxy2(d7, ref a5); newxy(x, y); break; }   // move
                case 2: gintcolour = d7 & 3; break;                                 // icolour
                case 3: size(d7); break;
                case 4: gintfill(d7); break;
                case 5: { int d0 = ((d7 & 7) << 8) + p[a5++]; gosubd0(d0, ref a5); break; }   // gosub
                case 6: reflect(d7); break;
            }
        }
        else
        {
            switch (d7 & 7)
            {
                case 1: { int d0 = p[a5++]; _host.SetColour((d0 >> 3) & 3, d0 & 7); break; }   // gintchgcol
                case 3: drawx = 0x40 * p[a5++]; drawy = 0x40 * p[a5++]; break;                  // amove
                case 4: { int d0 = p[a5++]; option = d0 != 0 ? (d0 & 3) | 0x80 : 0; break; }   // opt
                case 5: if (GfxScaleStackPos > 0) scale = GfxScaleStack[GfxScaleStackPos - 1]; break;   // restorescale
                case 7: return rts(ref a5);
            }
        }
        return true;
    }

    void absrunsub(int d0)
    {
        if (!findsub(d0, out var a5)) return;
        while (getinstruction(ref a5)) { }
    }

    void show_picture(int pic)
    {
        if (L9GameType == GameType.V3 && FirstLine[0] == 0)
        {
            FirstPicture = pic;
            return;
        }
        if (picturedata < 0) return;
        if (screencalled == 0 && l9textmode == 0)   // some games draw without calling screen first
        {
            detect_gfx_mode();
            l9textmode = 1;
            _host.Graphics(1);
        }
        _host.ClearGraphics();
        gintcolour = 3;   // gintinit
        option = 0x80;
        reflectflag = 0;
        drawx = 0x1400;
        drawy = 0x1400;
        scale = 0x80;
        GfxA5StackPos = 0;
        GfxScaleStackPos = 0;
        absrunsub(0);
        gfxa5 = findsub(pic, out var a5) ? a5 : -1;
    }

    /// <summary>Size of the line-drawn picture area in pixels (0, 0 for bitmap games).</summary>
    public (int Width, int Height) PictureSize =>
        L9GameType == GameType.V4 ? (0, 0) : (gfx_mode != GfxMode.V3C ? 160 : 320, gfx_mode == GfxMode.V2 ? 128 : 96);

    /// <summary>Runs one drawing instruction of the current picture; false when there is nothing (left) to draw.</summary>
    public bool RunGraphics()
    {
        if (gfxa5 < 0) return false;
        if (!getinstruction(ref gfxa5)) gfxa5 = -1;
        return true;
    }
}
