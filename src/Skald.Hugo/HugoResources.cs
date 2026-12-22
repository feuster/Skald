// Skald.Hugo — MIT. Resource files (The Hugo Book, "Resourcefiles").

using System.Buffers.Binary;
using System.Text;

namespace Skald.Hugo;

public static class HugoResources
{
    const long MaxSize = 64 << 20;

    /// <summary>A resource from a resource file next to the game (names are not case sensitive), or a plain file there.</summary>
    public static byte[]? Load(string storyPath, string? resourceFile, string name)
    {
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(storyPath))!;
            var wanted = Path.GetFileName(resourceFile ?? name);   // the game names a file, never a path
            var path = Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (path is null || new FileInfo(path).Length > MaxSize) return null;
            using var stream = File.OpenRead(path);
            if (resourceFile is null) { var all = new byte[stream.Length]; stream.ReadExactly(all); return all; }
            return Find(stream, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>Entry <paramref name="name"/> of a resource file: header 'r' (32-bit offsets) or 'R' (24-bit).</summary>
    public static byte[]? Find(Stream file, string name)
    {
        var header = new byte[6];
        if (file.ReadAtLeast(header, 6, throwOnEndOfStream: false) < 6 || header[0] is not ((byte)'r' or (byte)'R')) return null;
        int width = header[0] == 'r' ? 4 : 3;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2));
        int start = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4));   // of the data: the length counts the header too
        if (start < 6) return null;
        var index = new byte[start - 6];
        if (file.ReadAtLeast(index, index.Length, throwOnEndOfStream: false) < index.Length) return null;
        long Number(int at)
        {
            long v = 0;
            for (int i = width - 1; i >= 0; i--) v = v << 8 | index[at + i];
            return v;
        }
        for (int i = 0, at = 0; i < count && at < index.Length; i++)
        {
            int length = index[at];
            if (at + 1 + length + 2 * width > index.Length) return null;
            var entry = Encoding.Latin1.GetString(index, at + 1, length);
            at += 1 + length;
            long offset = start + Number(at), size = Number(at + width);
            at += 2 * width;
            if (!entry.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (size > MaxSize || offset + size > file.Length) return null;
            var data = new byte[size];
            file.Position = offset;
            file.ReadExactly(data);
            return data;
        }
        return null;
    }
}
