// Skald.Level9 — GPL v2+ (see COPYING). The 4-colour bitmap the line-drawn pictures are drawn into
// (os_cleargraphics/os_setcolour/os_drawline/os_fill as described in Level9's porting.txt).

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Skald.Level9;

/// <summary>4-colour picture of a Level 9 game; the 4 colours index the 8-colour table of the interpreters.</summary>
public sealed class LineCanvas(int width, int height)
{
    /// <summary>Colour table close to the Amiga releases (porting.txt): black, red, green, yellow, blue, brown, cyan, white.</summary>
    static readonly (byte R, byte G, byte B)[] Colours =
        [(0, 0, 0), (0xFF, 0, 0), (0x30, 0xE8, 0x30), (0xFF, 0xFF, 0), (0, 0, 0xFF), (0xA0, 0x68, 0), (0, 0xFF, 0xFF), (0xFF, 0xFF, 0xFF)];

    public int Width { get; } = width;
    public int Height { get; } = height;
    public readonly byte[] Pixels = new byte[width * height];   // 0-3
    public readonly int[] Palette = new int[4];                 // index into Colours; all black after a clear

    /// <summary>All pixels colour 0, all colours black (like the Glk port).</summary>
    public void Clear()
    {
        Array.Clear(Pixels);
        Array.Clear(Palette);
    }

    public void SetColour(int colour, int index) => Palette[colour & 3] = index & 7;

    /// <summary>Line from (x1,y1) to (x2,y2): each pixel of colour2 on it becomes colour1; points outside are clipped.</summary>
    public void DrawLine(int x1, int y1, int x2, int y2, int colour1, int colour2)
    {
        int dx = Math.Abs(x2 - x1), dy = -Math.Abs(y2 - y1), sx = x1 < x2 ? 1 : -1, sy = y1 < y2 ? 1 : -1, err = dx + dy;
        while (true)
        {
            Plot(x1, y1, colour1, colour2);
            if (x1 == x2 && y1 == y2) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x1 += sx; }
            if (e2 <= dx) { err += dx; y1 += sy; }
        }
    }

    void Plot(int x, int y, int colour1, int colour2)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return;
        ref var p = ref Pixels[y * Width + x];
        if (p == colour2) p = (byte)colour1;
    }

    /// <summary>If the pixel at (x,y) has colour2, the 4-connected region of colour2 around it becomes colour1.</summary>
    public void Fill(int x, int y, int colour1, int colour2)
    {
        if (colour1 == colour2 || x < 0 || y < 0 || x >= Width || y >= Height || Pixels[y * Width + x] != colour2) return;
        var stack = new Stack<(int X, int Y)>();
        stack.Push((x, y));
        while (stack.TryPop(out var at))
        {
            int row = at.Y * Width, l = at.X, r = at.X;
            if (Pixels[row + l] != colour2) continue;
            while (l > 0 && Pixels[row + l - 1] == colour2) l--;
            while (r < Width - 1 && Pixels[row + r + 1] == colour2) r++;
            for (int i = l; i <= r; i++)
            {
                Pixels[row + i] = (byte)colour1;
                if (at.Y > 0 && Pixels[row - Width + i] == colour2) stack.Push((i, at.Y - 1));
                if (at.Y < Height - 1 && Pixels[row + Width + i] == colour2) stack.Push((i, at.Y + 1));
            }
        }
    }

    /// <summary>The picture as an 8-bit palette PNG, every pixel enlarged to scale x scale.</summary>
    public byte[] ToPng(int scale) => Png(Pixels, Width, Height, Palette.Select(i => Colours[i]).ToArray(), scale);

    /// <summary>Palette pixels (index into <paramref name="palette"/>, at most 256 colours) as an 8-bit PNG, enlarged scale x scale.</summary>
    public static byte[] Png(byte[] pixels, int width, int height, (byte R, byte G, byte B)[] palette, int scale)
    {
        int w = width * scale, h = height * scale;
        var raw = new byte[(w + 1) * h];   // filter byte 0 before each row
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) raw[y * (w + 1) + 1 + x] = pixels[(y / scale) * width + x / scale];
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Fastest, true)) zs.Write(raw);
        var plte = new byte[palette.Length * 3];
        for (int i = 0; i < palette.Length; i++) (plte[i * 3], plte[i * 3 + 1], plte[i * 3 + 2]) = palette[i];
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 3;   // 8 bits, palette
        var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        void Chunk(string type, byte[] data)
        {
            var b = new byte[12 + data.Length];
            BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
            Encoding.ASCII.GetBytes(type, b.AsSpan(4));
            data.CopyTo(b, 8);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < 8 + data.Length; i++)
            {
                crc ^= b[i];
                for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320 & (uint)-(int)(crc & 1));
            }
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8 + data.Length), ~crc);
            png.Write(b);
        }
        Chunk("IHDR", ihdr); Chunk("PLTE", plte); Chunk("IDAT", z.ToArray()); Chunk("IEND", []);
        return png.ToArray();
    }
}
