namespace Skald.Sound;

/// <summary>
/// Parsed index of a Blorb 2.0 resource file (IFF FORM/IFRS).
/// (Blorb specification §2 — http://eblong.com/zarf/blorb/)
///
/// Chunk layout inside FORM/IFRS:
///   RIdx  — resource index (type, number, offset)
///   AIFF  — sampled sound (AIFF-C or AIFF)
///   PNG   — picture resource
///   Reso  — screen resolution hints
///   (others ignored)
/// </summary>
public sealed class BlorbResourceMap
{
    private readonly Dictionary<int, byte[]> _sounds   = new();
    private readonly Dictionary<int, byte[]> _pictures = new();

    /// <summary>Preferred screen width from Reso chunk (0 = not specified).</summary>
    public int ResoWidth  { get; private set; }
    /// <summary>Preferred screen height from Reso chunk (0 = not specified).</summary>
    public int ResoHeight { get; private set; }
    private readonly HashSet<int> _adaptive = new();
    /// <summary>Picture numbers listed in the APal chunk (palette-less pictures drawn with the shared screen palette).</summary>
    public IReadOnlySet<int> AdaptivePictures => _adaptive;

    public bool HasSoundResources   => _sounds.Count   > 0;
    public bool HasPictureResources => _pictures.Count > 0;

    public Result<byte[]> TryGetSound(int number) =>
        _sounds.TryGetValue(number, out var data)
            ? Result<byte[]>.Ok(data)
            : Result<byte[]>.Fail($"Sound resource {number} not found in Blorb.");

    public Result<byte[]> TryGetPicture(int number) =>
        _pictures.TryGetValue(number, out var data)
            ? Result<byte[]>.Ok(data)
            : Result<byte[]>.Fail($"Picture resource {number} not found in Blorb.");

    /// <summary>Returns the number of picture resources in this Blorb file.</summary>
    public int PictureCount => _pictures.Count;

    /// <summary>Placeholder Blorb release number (from Reso chunk if present).</summary>
    public int PictureRelease { get; private set; }

    /// <summary>
    /// Returns the pixel dimensions of picture <paramref name="number"/> by
    /// reading the PNG IHDR chunk, or null if the picture is not found.
    /// </summary>
    public (int w, int h)? TryGetPictureDimensions(int number)
    {
        if (!_pictures.TryGetValue(number, out var data)) return null;
        // Bug #68: not every Blorb picture RESOURCE is backed by an actual
        // image. The Blorb spec also defines a "Rect" chunk: an 8-byte
        // placeholder (declared width + height, no pixel data at all) a game
        // can use purely as layout/measurement metadata via picture_data,
        // with no need for the Blorb author to supply real pixels. Confirmed
        // via ZIL disassembly + a temporary PC-logged draw_picture/picture_data
        // trace that Zork Zero relies on exactly this for picture #387: it
        // queries ONLY this picture's size (never draws it) to compute the
        // window-1 compass icon's on-screen position as (height+1, width+1)
        // -- see CLAUDE.md 0.2b point 1 for the full call chain (routine at
        // story-file address 0x1b890 -> ec24 -> PICTURE_DATA -> routine at
        // 0x1be44's DRAW_PICTURE calls). Treating every chunk as PNG-shaped
        // made ReadPngDimensions's own length guard (needs >=24 bytes for a
        // real IHDR) correctly refuse the 8-byte Rect body and fall back to
        // (0,0) -- which ScalePictureSize's Math.Max(1, ...) safety clamp
        // then turned into a degenerate (1,1), silently discarding the
        // picture's real declared size (43x39 Blorb-Reso units for #387) and
        // collapsing the compass's computed position to the window's
        // top-left corner instead of somewhere properly offset.
        if (data.Length >= 16 && ReadAscii4(data, 0) == "Rect")
            return (w: ReadBE32(data, 8), h: ReadBE32(data, 12));
        // _pictures stores the full IFF chunk (8-byte header + PNG payload).
        // ReadPngDimensions expects raw PNG, so strip the Blorb prefix first.
        var png = data.Length > 8 ? data[8..] : data;
        return ReadPngDimensions(png);
    }

    /// <summary>
    /// Reads width and height from a PNG file's IHDR chunk without full decoding.
    /// Returns (0, 0) if the data is too short or not a valid PNG.
    /// </summary>
    public static (int w, int h) ReadPngDimensions(byte[] pngData)
    {
        // PNG signature = 8 bytes, IHDR chunk: 4-byte length + "IHDR" + 4-byte W + 4-byte H
        if (pngData is null || pngData.Length < 24) return (0, 0);
        // Check PNG magic
        if (pngData[0] != 0x89 || pngData[1] != 0x50) return (0, 0);
        var w = (pngData[16] << 24) | (pngData[17] << 16) | (pngData[18] << 8) | pngData[19];
        var h = (pngData[20] << 24) | (pngData[21] << 16) | (pngData[22] << 8) | pngData[23];
        return (w, h);
    }

    /// <summary>
    /// Parses the AIFF COMM chunk to determine the sample duration in seconds.
    /// Returns 0 if the data is malformed or the COMM chunk cannot be found.
    /// </summary>
    public static double GetAiffDurationSeconds(byte[] aiffData)
    {
        if (aiffData is null || aiffData.Length < 12) return 0.0;

        // Skip the 12-byte FORM/AIFF header and scan for the COMM chunk
        var pos = 12;
        while (pos + 8 <= aiffData.Length)
        {
            var id   = System.Text.Encoding.ASCII.GetString(aiffData, pos, 4);
            var size = (aiffData[pos+4] << 24) | (aiffData[pos+5] << 16)
                     | (aiffData[pos+6] <<  8) |  aiffData[pos+7];
            pos += 8;

            if (id == "COMM" && size >= 18)
            {
                // numChannels  : 2 bytes
                // numFrames    : 4 bytes (offset 2 in chunk)
                // bitDepth     : 2 bytes
                // sampleRate   : 10 bytes (80-bit extended, offset 8 in chunk)
                var numFrames  = (uint)((aiffData[pos+2] << 24) | (aiffData[pos+3] << 16)
                               |        (aiffData[pos+4] <<  8) |  aiffData[pos+5]);
                var sampleRate = Extended80ToDouble(aiffData, pos + 8);
                if (sampleRate > 0) return numFrames / sampleRate;
                return 0.0;
            }

            pos += size;
            if ((size & 1) != 0) pos++;  // IFF word-alignment pad
        }
        return 0.0;
    }

    /// <summary>Converts an Apple 80-bit extended-precision float to double.</summary>
    private static double Extended80ToDouble(byte[] data, int offset)
    {
        if (offset + 10 > data.Length) return 0.0;
        var exponent = ((data[offset] & 0x7F) << 8) | data[offset + 1];
        ulong mantissa = 0;
        for (var i = 2; i < 10; i++)
            mantissa = (mantissa << 8) | data[offset + i];
        if (exponent == 0 && mantissa == 0) return 0.0;
        var value = mantissa * Math.Pow(2.0, exponent - 16383 - 63);
        return (data[offset] & 0x80) != 0 ? -value : value;
    }

    // ── Factory ───────────────────────────────────────────────────────────

    public static Result<BlorbResourceMap> Load(string path)
    {
        if (!File.Exists(path))
            return Result<BlorbResourceMap>.Fail($"Blorb file not found: {path}");

        try
        {
            return Load(File.ReadAllBytes(path));
        }
        catch (Exception ex)
        {
            return Result<BlorbResourceMap>.Fail($"Blorb read error: {ex.Message}");
        }
    }

    public static Result<BlorbResourceMap> Load(byte[] data)
    {
        try
        {
            if (data.Length < 12)
                return Result<BlorbResourceMap>.Fail("File too short to be a valid Blorb.");

            if (ReadAscii4(data, 0) != "FORM")
                return Result<BlorbResourceMap>.Fail("Not an IFF FORM file.");

            if (ReadAscii4(data, 8) != "IFRS")
                return Result<BlorbResourceMap>.Fail("IFF type is not IFRS (not a Blorb file).");

            var map   = new BlorbResourceMap();
            var index = ParseIndex(data);   // RIdx: number → file offset

            // Walk every chunk and collect resources
            var pos = 12;
            while (pos + 8 <= data.Length)
            {
                var id   = ReadAscii4(data, pos);
                var size = ReadBE32(data, pos + 4);
                var body = pos + 8;

                if (id == "Reso" && size >= 8)
                    map.ParseReso(data, body);
                if (id == "APal")
                    for (var q = 0; q + 4 <= size; q += 4) map._adaptive.Add(ReadBE32(data, body + q));

                pos += 8 + size;
                if ((size & 1) != 0) pos++;   // word-align
            }

            // Now collect actual resource data using the index
            foreach (var (key, offset) in index)
            {
                var (rtype, number) = key;
                if (offset + 8 > data.Length) continue;

                var chunkId   = ReadAscii4(data, offset);
                var chunkSize = ReadBE32(data, offset + 4);
                if (offset + 8 + chunkSize > data.Length) continue;

                var payload = new byte[chunkSize + 8];   // keep full IFF chunk for AIFF playback
                Array.Copy(data, offset, payload, 0, payload.Length);

                if (rtype == "Snd ")
                    map._sounds[number] = payload;
                else if (rtype == "Pict")
                    map._pictures[number] = payload;
            }

            return Result<BlorbResourceMap>.Ok(map);
        }
        catch (Exception ex)
        {
            return Result<BlorbResourceMap>.Fail($"Blorb parse error: {ex.Message}");
        }
    }

    // ── RIdx parser ───────────────────────────────────────────────────────

    private static Dictionary<(string type, int number), int> ParseIndex(byte[] data)
    {
        var result = new Dictionary<(string, int), int>();
        var pos    = 12;   // skip FORM header

        while (pos + 8 <= data.Length)
        {
            var id   = ReadAscii4(data, pos);
            var size = ReadBE32(data, pos + 4);
            var body = pos + 8;

            if (id == "RIdx")
            {
                var count = ReadBE32(data, body);
                var entry = body + 4;
                for (var i = 0; i < count && entry + 12 <= data.Length; i++, entry += 12)
                {
                    var rtype  = ReadAscii4(data, entry);
                    var number = ReadBE32(data, entry + 4);
                    var offset = ReadBE32(data, entry + 8);
                    result[(rtype, number)] = offset;
                }
                break;   // only one RIdx per file
            }

            pos += 8 + size;
            if ((size & 1) != 0) pos++;
        }

        return result;
    }

    // ── Reso chunk ────────────────────────────────────────────────────────

    private void ParseReso(byte[] data, int body)
    {
        // Reso: px(4) py(4) ... (screen size hints)
        if (body + 8 > data.Length) return;
        ResoWidth  = ReadBE32(data, body);
        ResoHeight = ReadBE32(data, body + 4);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static string ReadAscii4(byte[] data, int offset) =>
        System.Text.Encoding.ASCII.GetString(data, offset, 4);

    private static int ReadBE32(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) |
        (data[offset + 2] << 8) | data[offset + 3];
}
