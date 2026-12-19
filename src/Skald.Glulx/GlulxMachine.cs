using Skald.CPU;
using Skald.IO;
using Skald.Sound;

namespace Skald.Glulx;

/// <summary>Glulx story (.ulx, GLUL chunk of a .gblorb) as a Skald machine: runs <see cref="GlulxVm"/> with a <see cref="GlkHost"/>
/// on <see cref="IZMachineIO"/>, so Terminal and Web play it with a status line like a Z-machine story.</summary>
public sealed class GlulxMachine(IZMachineIO io, string storyPath, string fileDir) : MachinePluginBase
{
    GlulxVm? _vm;
    GlkHost? _host;
    readonly string _gameId = Path.GetFileNameWithoutExtension(storyPath);

    /// <summary>Save dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }

    /// <summary>Restore dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    /// <summary>A picture to show in the text flow: PNG or JPEG bytes (pictures of the game's Blorb drawn in the text window, and the
    /// current contents of a graphics window as PNG). Unset: the game is told that it has no graphics.</summary>
    public Action<byte[]>? OnPicture { get; set; }
    /// <summary>A graphics window's canvas as PNG with its window id (the host can map clicks on it back); unset = <see cref="OnPicture"/>.</summary>
    public Action<byte[], uint>? OnCanvasPicture { get; set; }
    /// <summary>Pictures of the text buffer with their Glk alignment (4/5 = beside the text: left/right margin); hosts that can float images use it, others only <see cref="OnPicture"/>.</summary>
    public Action<byte[], int>? OnPictureAligned { get; set; }
    /// <summary>End of the text flow around margin pictures.</summary>
    public Action? OnFlowBreak { get; set; }

    /// <summary>Called with every Glk selector and its arguments (diagnostics).</summary>
    public Action<uint, uint[]>? Trace { get; set; }

    public override byte Version => 3;   // screen model of a V3 story: status line on top, text below

    /// <summary>Saved-game slot names of this game (SAVE\&lt;game&gt;_&lt;slot&gt;.glksav), newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(fileDir)
            ? new DirectoryInfo(fileDir).GetFiles($"{_gameId}_*.glksav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    /// <summary>A sound of the game's Blorb to play on a Glk sound channel (<see cref="GlkSoundCommand.Data"/> null = stop). Unset: the game is told that it has no sound.</summary>
    public Action<GlkSoundCommand>? OnSound { get; set; }

    /// <summary>Length in seconds of a sound resource (for the end-of-sound notification event); null = unknown.</summary>
    public Func<byte[], double?>? SoundLength { get; set; }

    // the stored resource keeps its 8-byte chunk header, except AIFF (a FORM chunk is the file itself)
    byte[]? SoundData(uint number) =>
        _blorb?.TryGetSound((int)number) is { IsOk: true } r ? r.Value![0] == (byte)'F' && r.Value[1] == (byte)'O' ? r.Value : r.Value![8..] : null;

    readonly Dictionary<uint, GlkImage?> _images = [];

    GlkImage? LoadImage(uint number)
    {
        if (_images.TryGetValue(number, out var cached)) return cached;
        GlkImage? img = null;
        if (_blorb?.TryGetPicture((int)number) is { IsOk: true } p && p.Value![8..] is var data && ImageDecoder.Decode(data) is { } px)
            img = new GlkImage(data, px.Width, px.Height, px.Pixels);   // the stored resource keeps its 8-byte chunk header
        return _images[number] = img;
    }

    BlorbResourceMap? _blorb;

    public override Result Boot(byte[] storyData)
    {
        if (Skald.Config.GameLibrary.IsBlorbStory(storyPath) && BlorbResourceMap.Load(storyPath) is { IsOk: true } map) _blorb = map.Value;
        if (!GlulxVm.IsAcceptedImage(storyData)) return Result.Fail("not a Glulx game image (or a Glulx version this interpreter does not run)");
        Directory.CreateDirectory(fileDir);
        _host = new GlkHost(io, fileDir)
        {
            Trace = Trace,
            SoundSource = OnSound is not null && _blorb is not null ? SoundData : null,
            ResourceSource = _blorb is null ? null : n => _blorb.TryGetData((int)n) is { } d ? (d.Text, d.Bytes) : null,
            OnSound = OnSound,
            SoundLength = SoundLength,
            ImageSource = OnPicture is not null && _blorb is not null ? LoadImage : null,
            OnImage = data => OnPicture?.Invoke(data),
            OnImageAligned = OnPictureAligned,
            OnFlowBreak = OnFlowBreak,
            OnCanvas = (rgba, w, h, id) => { var png = Png(rgba, w, h); if (OnCanvasPicture is not null) OnCanvasPicture(png, id); else OnPicture?.Invoke(png); },
            SaveSlotPath = (restore, prompt) =>
            {
                var dialog = restore ? OnRestorePrompt : OnSavePrompt;
                var name = dialog?.Invoke(ListSlots()) ?? (dialog is null ? prompt() : null);
                if (string.IsNullOrWhiteSpace(name)) return null;
                var safe = new string(name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
                return Path.Combine(fileDir, $"{_gameId}_{safe}.glksav");
            },
        };
        try { _vm = new GlulxVm(storyData, _host); }
        catch (GlulxException ex) { return Result.Fail(ex.Message); }
        return Result.Ok();
    }

    /// <summary>Runs the whole program (input is read inside); false = the game ended.</summary>
    public override Result<bool> Step()
    {
        if (_vm is null || _host is null) return Result<bool>.Fail("not booted");
        try { _vm.Run(); }
        catch (GlulxException ex) { _host.Flush(); _host.CloseAll(); return Result<bool>.Fail("Glulx: " + ex.Message); }
        _host.Flush();
        _host.CloseAll();
        return Result<bool>.Ok(false);
    }

    /// <summary>Minimal PNG writer: 8-bit RGBA, no filtering.</summary>
    internal static byte[] Png(byte[] rgba, int w, int h)
    {
        var raw = new byte[h * (w * 4 + 1)];
        for (var y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * w * 4, raw, y * (w * 4 + 1) + 1, w * 4);
        using var z = new MemoryStream();
        using (var d = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Fastest, true)) d.Write(raw);
        using var o = new MemoryStream();
        o.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        void Chunk(string type, byte[] data)
        {
            var len = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            o.Write(len);
            var td = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            o.Write(td);
            var crc = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(td));
            o.Write(crc);
        }
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk("IHDR", ihdr); Chunk("IDAT", z.ToArray()); Chunk("IEND", []);
        return o.ToArray();
    }

    static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Glulx: saving goes through the game's own save command");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Glulx: saving goes through the game's own save command");
    public override Result Restart() => Result.Fail("Glulx: restart goes through the game's own restart command");
}
