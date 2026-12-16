// Skald.Level9 — GPL v2+ (see COPYING). Port of bitmap.c (Level9 5.3): the bitmap pictures of the V4 games
// (Knight Orc, Gnome Ranger, Lancelot, Ingrid's Back, Time & Magik, Scapeghost) in the file formats of
// the Amiga, PC, Atari ST, Macintosh, C64, BBC B, Amstrad CPC and Spectrum +3 releases.

namespace Skald.Level9;

/// <summary>The bitmap picture of a V4 game: one palette index per pixel, sub-pictures drawn into the main picture.</summary>
public sealed class Level9Bitmap
{
    public enum Kind { None, Amiga, Pc1, Pc2, C64, Bbc, Cpc, Mac, St1, St2 }

    const int MaxWidth = 512, MaxHeight = 218;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Pixels { get; private set; } = [];
    public (byte R, byte G, byte B)[] Palette { get; private set; } = [];

    readonly string _dir;
    public Kind Type { get; }

    /// <summary>Picture files in <paramref name="dir"/> (the game's folder); <see cref="Type"/> None = no pictures found.</summary>
    public Level9Bitmap(string dir)
    {
        _dir = dir;
        Type = Detect();
    }

    // ── files (os_find_file: names are matched without regard to case) ──
    string? Find(string name) =>
        Directory.Exists(_dir)
            ? Directory.EnumerateFiles(_dir).FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>File bytes followed by zeros, so reads past the end (bad files) give 0 instead of failing.</summary>
    static byte[] Load(string file, out int size)
    {
        var raw = File.ReadAllBytes(file);
        size = raw.Length;
        Array.Resize(ref raw, raw.Length + 0x10000);
        return raw;
    }

    static string St2Name(int num) => $"{(num == 0 ? 30 : num)}.squ";   // title picture is #30
    static string PcName(int num) => $"{(num == 0 ? 30 : num)}.pic";
    string NoExtName(int num) => num == 0 && Find("title") is not null ? "title" : $"{(num == 0 ? 30 : num)}";
    static string C64Name(int num) => num == 0 ? "title mpic" : $"pic{num}";
    string BbcName(int num) =>
        num == 0 ? (Find("P.Title") is not null ? "P.Title" : "title") : (Find($"P.Pic{num}") is not null ? $"P.Pic{num}" : $"pic{num}");
    static string CpcName(int num) => num == 0 ? "title.pic" : num == 1 ? "1.pic" : "allpics.pic";

    Kind Detect()
    {
        if (Find(NoExtName(2)) is { } f) return NoExtType(f);
        if (Find(PcName(2)) is { } p) return PcType(p);
        if (Find(C64Name(2)) is { } c) return new FileInfo(c).Length is 10048 or 6494 ? Kind.Bbc : Kind.C64;
        if (Find(BbcName(2)) is not null) return Kind.Bbc;
        if (Find(CpcName(2)) is not null) return Kind.Cpc;
        if (Find(St2Name(2)) is not null) return Kind.St2;
        return Kind.None;
    }

    static Kind PcType(string file)
    {
        var d = Load(file, out _);
        int x = d[2] + d[3] * 256, y = d[4] + d[5] * 256;
        return (x, y) is (0x140, 0x87) or (0xE0, 0x74) or (0xE1, 0x76) ? Kind.Pc1 : Kind.Pc2;
    }

    static Kind NoExtType(string file)
    {
        var d = Load(file, out _);
        int x = d[67] + d[66] * 256, y = d[71] + d[70] * 256;
        if ((x, y) is (0x140, 0x88) or (0x140, 0x87) or (0xE0, 0x75) or (0xE4, 0x75) or (0xE0, 0x76) or (0xDB, 0x76)) return Kind.Amiga;
        x = d[3] + d[2] * 256; y = d[7] + d[6] * 256;
        if ((x, y) is (0x200, 0xD8) or (0x168, 0xBA) or (0x168, 0xBC) or (0x200, 0xDA) or (0x168, 0xDA)) return Kind.Mac;
        x = d[35] + d[34] * 256; y = d[39] + d[38] * 256;
        if ((x, y) is (0x50, 0x87) or (0x38, 0x74)) return Kind.St1;
        return Kind.None;
    }

    /// <summary>DecodeBitmap: picture <paramref name="num"/> (0 = title); at (0,0) it starts a new picture,
    /// elsewhere it is drawn into the current one. False = no such picture.</summary>
    public bool Decode(int num, int x, int y)
    {
        try
        {
            switch (Type)
            {
                case Kind.Pc1: return Find(PcName(num)) is { } f1 && Pc1(f1, x, y);
                case Kind.Pc2: return Find(PcName(num)) is { } f2 && Pc2(f2, x, y);
                case Kind.Amiga: return Find(NoExtName(num)) is { } fa && Amiga(fa, x, y);
                case Kind.C64: return Find(C64Name(num)) is { } fc && C64(fc, num);
                case Kind.Bbc: return Find(BbcName(num)) is { } fb && Bbc(fb, num);
                case Kind.Cpc: return Find(CpcName(num)) is { } fp && C64(fp, num);
                case Kind.Mac: return Find(NoExtName(num)) is { } fm && Mac(fm, x, y);
                case Kind.St1: return Find(NoExtName(num)) is { } fs && St1(fs, x, y);
                case Kind.St2: return Find(St2Name(num)) is { } ft && Pc2(ft, x, y);
            }
        }
        catch (IOException) { }
        return false;
    }

    /// <summary>New picture at (0,0); max_x/max_y cut to the part that fits into the current picture.</summary>
    bool Place(int x, int y, ref int maxX, ref int maxY)
    {
        if (maxX > MaxWidth || maxY > MaxHeight) return false;
        if (x == 0 && y == 0) Alloc(maxX, maxY);
        if (Pixels.Length == 0) return false;
        if (x + maxX > Width) maxX = Width - x;
        if (y + maxY > Height) maxY = Height - y;
        return true;
    }

    void Alloc(int w, int h)
    {
        Width = w;
        Height = h;
        Pixels = new byte[w * h];
    }

    /// <summary>PC/ST palette colour: low three nybbles hold r, g, b (0-7 each).</summary>
    static (byte, byte, byte) PcStColour(int big, int small) =>
        ((byte)(((big & 0xF) * 0x49) >> 1), (byte)((((small >> 4) & 0xF) * 0x49) >> 1), (byte)(((small & 0xF) * 0x49) >> 1));

    // ── ST (Knight Orc, Gnome Ranger): 4 bitplanes per 16-pixel block ──
    bool St1(string file, int x, int y)
    {
        var d = Load(file, out _);
        int bitplanesRow = d[35] + d[34] * 256, blocksRow = bitplanesRow / 4, maxX = bitplanesRow * 4, maxY = d[39] + d[38] * 256;
        int lastBlock = d[43] + d[42] * 256;
        if (lastBlock != 0xFFFF)   // sub-picture with rows shorter than whole blocks
        {
            int i = 0;
            while ((lastBlock & 1) == 0 && i < 16) { lastBlock >>= 1; i++; }
            maxX -= i;
        }
        if (!Place(x, y, ref maxX, ref maxY)) return false;
        for (int yi = 0; yi < maxY; yi++)
        {
            int count = 0;
            for (int xi = 0; xi < blocksRow; xi++)
            {
                int get = Math.Min(16, maxX - count);
                count += St1Pixels((y + yi) * Width + x + xi * 16, d, 44 + yi * bitplanesRow * 2 + xi * 8, get);
            }
        }
        Palette = Enumerable.Range(0, 16).Select(i => PcStColour(d[i * 2], d[1 + i * 2])).ToArray();
        return true;
    }

    /// <summary>bitmap_st1_decode_pixels: up to 16 pixels from 8 bytes (4 bitplanes of 2 bytes).</summary>
    int St1Pixels(int at, byte[] d, int src, int pixels)
    {
        int n = 0;
        for (int b = 0; b < 2 && n < pixels; b++)
            for (int bit = 7; bit >= 0 && n < pixels; bit--)
                Pixels[at + n++] = (byte)((((d[src + 6 + b] >> bit) & 1) << 3) | (((d[src + 4 + b] >> bit) & 1) << 2)
                                         | (((d[src + 2 + b] >> bit) & 1) << 1) | ((d[src + b] >> bit) & 1));
        return n;
    }

    /// <summary>EGA colour number (rgbRGB: low bits 75 %, high bits 25 %).</summary>
    static (byte, byte, byte) Pc1Colour(int i) =>
        ((byte)((((i & 4) >> 1) | ((i & 0x20) >> 5)) * 0x55), (byte)(((i & 2) | ((i & 0x10) >> 4)) * 0x55),
         (byte)((((i & 1) << 1) | ((i & 8) >> 3)) * 0x55));

    // ── PC (Knight Orc, Gnome Ranger): 22-byte header with EGA colours, 4-bit pixels ──
    bool Pc1(string file, int x, int y)
    {
        var d = Load(file, out _);
        int maxX = d[2] + d[3] * 256, maxY = d[4] + d[5] * 256;
        if (!Place(x, y, ref maxX, ref maxY)) return false;
        for (int yi = 0; yi < maxY; yi++)
            for (int xi = 0; xi < maxX; xi++)
                Pixels[Width * (y + yi) + x + xi] = (byte)((d[23 + yi * maxX / 2 + xi / 2] >> ((1 - (xi & 1)) * 4)) & 0x0f);
        Palette = Enumerable.Range(0, 16).Select(i => Pc1Colour(d[6 + i])).ToArray();
        return true;
    }

    // ── PC and ST, later games (Lancelot, Ingrid's Back, Time & Magik, Scapeghost): compressed bit stream ──
    bool Pc2(string file, int x, int y)
    {
        var d = Load(file, out _);
        int maxX = d[37] + d[36] * 256, maxY = d[39] + d[38] * 256;
        if (!Place(x, y, ref maxX, ref maxY)) return false;
        const int pixelTable = 42, stripTable = 298, indexTable = 314, image = 570;
        int pixel = d[40], at = 0, counter = 8;   // pixel primed with the seed byte
        int buffer = d[image + at++];
        buffer += 0x100 * d[image + at++];
        void Strip(int bits)
        {
            for (; bits > 0; bits--)
            {
                buffer >>= 1;
                if (--counter == 0)   // high byte used up: refill it
                {
                    buffer += 0x100 * d[image + (at++ & 0xFFFF)];
                    counter = 8;
                }
            }
        }
        for (int yi = 0; yi < maxY; yi++)
            for (int xi = 0; xi < maxX; xi++)
            {
                int selector = buffer & 0xFF, index;
                if (selector != 0xFF)
                {
                    index = d[indexTable + selector];
                    Strip(d[stripTable + index]);
                }
                else
                {
                    Strip(8);
                    index = buffer & 0x0F;   // literal pixel index
                    Strip(4);
                }
                pixel = d[pixelTable + ((((pixel << 4) & 0xF0) + index) & 0xFF)];
                Pixels[Width * (y + yi) + x + xi] = (byte)pixel;
            }
        Palette = Enumerable.Range(0, 16).Select(i => PcStColour(d[4 + i * 2], d[5 + i * 2])).ToArray();
        return true;
    }

    static byte AmigaIntensity(int col) => (byte)(int)(Math.Pow(col / 15.0, 1.0 / 0.8) * 0xff);

    // ── Amiga: 32-colour palette, 5 bitplanes ──
    bool Amiga(string file, int x, int y)
    {
        var d = Load(file, out _);
        int maxX = (d[64] << 24) | (d[65] << 16) | (d[66] << 8) | d[67], maxY = (d[68] << 24) | (d[69] << 16) | (d[70] << 8) | d[71];
        if (!Place(x, y, ref maxX, ref maxY)) return false;
        for (int yi = 0; yi < maxY; yi++)
            for (int xi = 0; xi < maxX; xi++)
            {
                int p = 0;
                for (int b = 0; b < 5; b++) p |= ((d[72 + maxX / 8 * (maxY * b + yi) + xi / 8] >> (7 - xi % 8)) & 1) << b;
                Pixels[Width * (y + yi) + x + xi] = (byte)p;
            }
        Palette = Enumerable.Range(0, 32)
            .Select(i => (AmigaIntensity(d[i * 2] & 0xf), AmigaIntensity(d[i * 2 + 1] >> 4), AmigaIntensity(d[i * 2 + 1] & 0xf))).ToArray();
        return true;
    }

    // ── Macintosh: 1 bit per pixel, 1 = white ──
    bool Mac(string file, int x, int y)
    {
        var d = Load(file, out _);
        int maxX = d[3] + d[2] * 256, maxY = d[7] + d[6] * 256;
        if (maxX > MaxWidth || maxY > MaxHeight) return false;
        if (x > 0) x = 78;   // Mac bug, apparently
        if (!Place(x, y, ref maxX, ref maxY)) return false;
        for (int yi = 0; yi < maxY; yi++)
            for (int xi = 0; xi < maxX; xi++)
                Pixels[Width * (y + yi) + x + xi] = (byte)((d[10 + maxX / 8 * yi + xi / 8] >> (7 - xi % 8)) & 1);
        Palette = [(0, 0, 0), (0xff, 0xff, 0xff)];
        return true;
    }

    /// <summary>Commodore 64 palette from Vice.</summary>
    static readonly (byte, byte, byte)[] C64Colours =
    [
        (0x00, 0x00, 0x00), (0xff, 0xff, 0xff), (0x89, 0x40, 0x36), (0x7a, 0xbf, 0xc7), (0x8a, 0x46, 0xae), (0x68, 0xa9, 0x41),
        (0x3e, 0x31, 0xa2), (0xd0, 0xdc, 0x71), (0x90, 0x5f, 0x25), (0x5c, 0x47, 0x00), (0xbb, 0x77, 0x6d), (0x55, 0x55, 0x55),
        (0x80, 0x80, 0x80), (0xac, 0xea, 0x88), (0x7c, 0x70, 0xda), (0xab, 0xab, 0xab),
    ];

    static readonly (byte, byte, byte)[] BbcColours =
        [(0, 0, 0), (0xff, 0, 0), (0, 0xff, 0), (0xff, 0xff, 0), (0, 0, 0xff), (0xff, 0, 0xff), (0, 0xff, 0xff), (0xff, 0xff, 0xff)];

    // ── C64 multi-colour bitmaps; BBC B, CPC and Spectrum +3 use nearly the same files. Always a whole picture. ──
    bool C64(string file, int num)
    {
        var d = Load(file, out int size);
        int maxY, off, offScr, offCol, offBg;
        bool colComp;
        switch (Type)
        {
            case Kind.C64 when size == 10018: (maxY, off, offScr, offBg, offCol, colComp) = (200, 2, 8002, 9003, 9018, false); break;   // title
            case Kind.C64 when size == 6464: (maxY, off, offScr, offCol, offBg, colComp) = (136, 2, 5442, 6122, 6463, true); break;
            case Kind.Bbc when size == 10058: (maxY, off, offScr, offBg, offCol, colComp) = (200, 10, 8010, 9011, 9026, false); break;
            case Kind.Bbc when size == 10048: (maxY, off, offScr, offBg, offCol, colComp) = (200, 0, 8000, 9001, 9016, false); break;
            case Kind.Bbc when size == 6504: (maxY, off, offScr, offCol, offBg, colComp) = (136, 10, 5450, 6130, 6471, true); break;
            case Kind.Bbc when size == 6494: (maxY, off, offScr, offCol, offBg, colComp) = (136, 0, 5440, 6120, 6461, true); break;
            case Kind.Cpc when num == 0: (maxY, off, offScr, offBg, offCol, colComp) = (200, 128, 8128, 9128, 9144, false); break;
            case Kind.Cpc when num == 1: (maxY, off, offScr, offCol, offBg, colComp) = (136, 128, 5568, 6248, 6588, true); break;
            case Kind.Cpc when num is >= 2 and <= 29:
                int o = (num - 2) * 6462;   // all other pictures in allpics.pic
                (maxY, off, offScr, offCol, offBg, colComp) = (136, o, 5440 + o, 6120 + o, 6460 + o, true);
                break;
            default: return false;
        }
        const int maxX = 320;
        Alloc(maxX, maxY);
        for (int yi = 0; yi < maxY; yi++)
            for (int xi = 0; xi < maxX / 2; xi++)
            {
                int cx = xi / 4, px = xi % 4, cy = yi / 8, py = yi % 8, cell = cy * 40 + cx;
                int p = (d[off + cell * 8 + py] >> ((3 - px) * 2)) & 3;
                int i = p switch
                {
                    0 => d[offBg] & 0x0f,
                    1 => d[offScr + cell] >> 4,
                    2 => d[offScr + cell] & 0x0f,
                    _ => colComp ? (d[offCol + cell / 2] >> ((1 - cx % 2) * 4)) & 0x0f : d[offCol + cell] & 0x0f,
                };
                Pixels[Width * yi + xi * 2] = Pixels[Width * yi + xi * 2 + 1] = (byte)i;
            }
        Palette = C64Colours;
        return true;
    }

    /// <summary>BBC B: C64 file plus 32 bytes of pix-patterns that map the 16 C64 colours to 8 BBC colours.</summary>
    bool Bbc(string file, int num)
    {
        if (!C64(file, num)) return false;
        var d = Load(file, out int size);
        var pat = new byte[16, 2, 2];
        for (int k = 0, i = size - 32; k < 2; k++)
            for (int j = 0; j < 16; j++, i++)
            {
                int r = d[i];
                pat[j, k, 0] = (byte)(((r >> 4) & 8) + ((r >> 3) & 4) + ((r >> 2) & 2) + ((r >> 1) & 1));
                pat[j, k, 1] = (byte)(((r >> 3) & 8) + ((r >> 2) & 4) + ((r >> 1) & 2) + (r & 1));
            }
        int at = 0, oddRow = 0;
        for (int j = 0; j < Height; j++, oddRow ^= 1)
            for (int k = 0, oddCol = 0; k < Width / 2; k++, oddCol ^= 1, at += 2)
                Pixels[at] = Pixels[at + 1] = pat[Pixels[at], oddCol, oddRow];   // as bitmap.c: [colour][column][row]
        Palette = BbcColours;
        return true;
    }
}
