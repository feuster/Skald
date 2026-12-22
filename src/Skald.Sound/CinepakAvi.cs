// Skald.Sound — MIT. AVI (RIFF) with Cinepak video, written from the public format descriptions.
// shortcut: picture only (no audio stream) and Cinepak only, which is all the known Hugo video uses; other codecs return null.

using System.Buffers.Binary;

namespace Skald.Sound;

/// <summary>A silent video clip: <see cref="Frames"/> decodes lazily, one RGBA picture per frame shown.</summary>
public sealed class CinepakAvi
{
    public int Width { get; private init; }
    public int Height { get; private init; }
    public double FramesPerSecond { get; private init; }
    public int Count => _chunks.Count;

    const int MaxSide = 1024, MaxStrips = 32;
    readonly byte[] _data;
    readonly List<(int At, int Length)> _chunks = [];

    CinepakAvi(byte[] data) => _data = data;

    public static bool IsAvi(ReadOnlySpan<byte> d) => d.Length > 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("AVI "u8);

    public static CinepakAvi? Open(byte[] data)
    {
        if (!IsAvi(data)) return null;
        int width = 0, height = 0;
        double fps = 0;
        var cinepak = false;
        var chunks = new List<(int, int)>();
        var isVideo = false;

        void Walk(int at, int end, int depth)
        {
            while (at + 8 <= end && depth < 8)
            {
                var id = data.AsSpan(at, 4);
                var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
                if (length < 0) return;
                var body = at + 8;
                length = Math.Min(length, end - body);
                if (id.SequenceEqual("LIST"u8)) Walk(body + 4, body + length, depth + 1);
                else if (id.SequenceEqual("strh"u8) && length >= 28)
                {
                    isVideo = data.AsSpan(body, 4).SequenceEqual("vids"u8);
                    var scale = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(body + 20));
                    var rate = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(body + 24));
                    if (isVideo && scale > 0) fps = (double)rate / scale;
                }
                else if (id.SequenceEqual("strf"u8) && isVideo && length >= 20)
                {
                    width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(body + 4));
                    height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(body + 8)));
                    cinepak = data.AsSpan(body + 16, 4).SequenceEqual("cvid"u8);
                }
                else if (id[2..].SequenceEqual("dc"u8) || id[2..].SequenceEqual("db"u8)) chunks.Add((body, length));
                at = body + length + (length & 1);
            }
        }

        Walk(12, data.Length, 0);
        if (!cinepak || width is <= 0 or > MaxSide || height is <= 0 or > MaxSide || chunks.Count == 0) return null;
        var video = new CinepakAvi(data) { Width = width, Height = height, FramesPerSecond = fps is > 0 and <= 120 ? fps : 15 };
        video._chunks.AddRange(chunks);
        return video;
    }

    /// <summary>The pictures of the clip at about <paramref name="perSecond"/> a second; all frames are decoded, some are skipped.</summary>
    public IEnumerable<PngDecoder.PngImage> Frames(double perSecond)
    {
        var picture = new byte[Width * Height * 4];
        for (var i = 3; i < picture.Length; i += 4) picture[i] = 255;
        var books = new (byte[] V4, byte[] V1)[MaxStrips];   // 256 entries of 4 pixels RGB
        for (var i = 0; i < MaxStrips; i++) books[i] = (new byte[256 * 12], new byte[256 * 12]);

        double due = 0, step = Math.Max(1, FramesPerSecond / perSecond);
        for (var i = 0; i < _chunks.Count; i++)
        {
            Decode(_data.AsSpan(_chunks[i].At, _chunks[i].Length), picture, books);
            if (i < due) continue;
            due += step;
            yield return new PngDecoder.PngImage(Width, Height, (byte[])picture.Clone());
        }
    }

    void Decode(ReadOnlySpan<byte> frame, byte[] picture, (byte[] V4, byte[] V1)[] books)
    {
        if (frame.Length < 10) return;   // an empty chunk repeats the picture
        var inherit = (frame[0] & 1) == 0;
        var strips = Math.Min((int)BinaryPrimitives.ReadUInt16BigEndian(frame[8..]), MaxStrips);
        int at = 10, bottom = 0;
        for (var s = 0; s < strips && at + 12 <= frame.Length; s++)
        {
            int size = BinaryPrimitives.ReadUInt16BigEndian(frame[(at + 2)..]);
            if (size < 12) return;
            int y1 = BinaryPrimitives.ReadUInt16BigEndian(frame[(at + 4)..]), x1 = BinaryPrimitives.ReadUInt16BigEndian(frame[(at + 6)..]);
            int y2 = BinaryPrimitives.ReadUInt16BigEndian(frame[(at + 8)..]), x2 = BinaryPrimitives.ReadUInt16BigEndian(frame[(at + 10)..]);
            if (y1 == 0) { y1 = bottom; y2 += bottom; }   // the strip gives its height only
            bottom = y2;
            if (s > 0 && inherit)
            {
                books[s - 1].V4.CopyTo(books[s].V4, 0);
                books[s - 1].V1.CopyTo(books[s].V1, 0);
            }
            var strip = frame.Slice(at + 12, Math.Min(size - 12, frame.Length - at - 12));
            for (var c = 0; c + 4 <= strip.Length;)
            {
                int id = strip[c], length = BinaryPrimitives.ReadUInt16BigEndian(strip[(c + 2)..]);
                if (length < 4) break;
                var body = strip.Slice(c + 4, Math.Min(length - 4, strip.Length - c - 4));
                if (id is >= 0x20 and <= 0x27) Book(body, (id & 2) != 0 ? books[s].V1 : books[s].V4, (id & 1) != 0, (id & 4) != 0);
                else if (id is >= 0x30 and <= 0x32) Blocks(body, id, picture, books[s], x1, y1, x2, y2);
                c += length;
            }
            at += size;
        }
    }

    /// <summary>Entries of four luma values (and one chroma pair unless grey); a partial book says which ones it replaces.</summary>
    static void Book(ReadOnlySpan<byte> d, byte[] book, bool partial, bool grey)
    {
        int at = 0, size = grey ? 4 : 6;
        uint flags = 0;
        for (var i = 0; i < 256; i++)
        {
            if (partial)
            {
                if ((i & 31) == 0)
                {
                    if (at + 4 > d.Length) return;
                    flags = BinaryPrimitives.ReadUInt32BigEndian(d[at..]);
                    at += 4;
                }
                if ((flags & 0x80000000u >> (i & 31)) == 0) continue;
            }
            if (at + size > d.Length) return;
            int u = grey ? 0 : (sbyte)d[at + 4], v = grey ? 0 : (sbyte)d[at + 5];
            for (var p = 0; p < 4; p++)
            {
                int y = d[at + p], o = i * 12 + p * 3;
                book[o] = (byte)Math.Clamp(y + v * 2, 0, 255);
                book[o + 1] = (byte)Math.Clamp(y - (u >> 1) - v, 0, 255);
                book[o + 2] = (byte)Math.Clamp(y + u * 2, 0, 255);
            }
            at += size;
        }
    }

    /// <summary>The 4x4 blocks of a strip: one V1 entry stretched, or four V4 entries; inter frames may leave a block as it was.</summary>
    void Blocks(ReadOnlySpan<byte> d, int id, byte[] picture, (byte[] V4, byte[] V1) books, int x1, int y1, int x2, int y2)
    {
        var at = 0;
        uint flags = 0, mask = 0;
        bool Bit(ReadOnlySpan<byte> data, out bool set)
        {
            set = false;
            if (mask == 0)
            {
                if (at + 4 > data.Length) return false;
                flags = BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
                at += 4;
                mask = 0x80000000;
            }
            set = (flags & mask) != 0;
            mask >>= 1;
            return true;
        }

        void Pixel(int x, int y, byte[] book, int entry, int p)
        {
            if (x >= Width || y >= Height) return;
            book.AsSpan(entry * 12 + p * 3, 3).CopyTo(picture.AsSpan((y * Width + x) * 4));
        }

        for (var y = y1; y < Math.Min(y2, Height); y += 4)
            for (var x = x1; x < Math.Min(x2, Width); x += 4)
            {
                var v4 = false;
                if (id == 0x31)   // inter: first bit "changed", second "V4"
                {
                    if (!Bit(d, out var changed)) return;
                    if (!changed) continue;
                }
                if (id != 0x32 && !Bit(d, out v4)) return;
                if (at + (v4 ? 4 : 1) > d.Length) return;
                if (v4)
                    for (var q = 0; q < 4; q++)
                    {
                        var entry = d[at++];
                        for (var p = 0; p < 4; p++) Pixel(x + (q & 1) * 2 + (p & 1), y + (q >> 1) * 2 + (p >> 1), books.V4, entry, p);
                    }
                else
                {
                    var entry = d[at++];
                    for (var py = 0; py < 4; py++)
                        for (var px = 0; px < 4; px++) Pixel(x + px, y + py, books.V1, entry, py / 2 * 2 + px / 2);
                }
            }
    }
}
