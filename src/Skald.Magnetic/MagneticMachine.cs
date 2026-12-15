// Skald.Magnetic — GPL v2+ (see COPYING). Adapter: runs MagneticEmulator through Skald's IZMachineIO.

using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Magnetic;

/// <summary>
/// Magnetic Scrolls story (.mag) as a Skald machine: text and status line go to <see cref="IZMachineIO"/>,
/// pictures to <see cref="OnPicture"/> (the host decides how to show them). Companion files with the same
/// base name (.gfx pictures, .hnt hints, .snd music) are loaded when present.
/// </summary>
public sealed class MagneticMachine : MachinePluginBase, IMagneticHost
{
    readonly IZMachineIO _io;
    readonly MagneticEmulator _emu;
    readonly string _storyPath, _savePath, _gameId;
    readonly StringBuilder _out = new(), _status = new();
    string _line = "";
    int _linePos;
    bool _lineRead;
    string _lastCommand = "";                        // last input line: "save"/"restore" decides which dialog answers the game's filename question
    bool _dialogCancelled;                           // the filename dialog was cancelled: do not ask again in SaveFileFor
    string? _confirm;                                // answer to the game's "(y/n)" right after a filename dialog: the dialog already decided
    readonly StringBuilder _tail = new();            // end of the recent output, to spot "enter filename"   // a new input line was read: Step returns so the host can act between turns (restart)
    string? _lastPicture;
    bool _autoGraphics;                              // Magnetic Windows games start with graphics off: send a hidden GRAPHICS first
    bool _hideOutput;                                // output of that hidden GRAPHICS turn ("Graphics on.") is dropped, pictures stay
    string _heldPrompt = "";                         // the prompt before the hidden turn, printed again after it

    /// <summary>Save without a name from the game: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }

    /// <summary>Restore without a name from the game: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    /// <summary>Saved-game slot names of this game (SAVE\&lt;game&gt;_&lt;slot&gt;.msav), newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(_savePath)
            ? new DirectoryInfo(_savePath).GetFiles($"{_gameId}_*.msav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    /// <summary>Called with each newly shown picture (not again for the same picture).</summary>
    public Action<MagneticPicture>? OnPicture { get; set; }

    /// <summary>Right after <see cref="OnPicture"/> for an animated picture (Magnetic Windows): the steps, one per 100 ms, played once.</summary>
    public Action<IReadOnlyList<MagneticPicture>>? OnAnimation { get; set; }

    /// <summary>Music (Standard MIDI File and the tempo in BPM from the music table) to play once; null = stop.</summary>
    public Action<byte[]?, int>? OnMusic { get; set; }

    public MagneticMachine(IZMachineIO io, string storyPath, string savePath)
    {
        _io = io;
        _storyPath = storyPath;
        _savePath = savePath;
        _gameId = Path.GetFileNameWithoutExtension(storyPath);
        _emu = new MagneticEmulator(this);
    }

    public override byte Version => _emu.Version;
    public bool HasGraphics => _emu.HasGraphics;

    /// <summary>True when <paramref name="data"/> starts with the Magnetic Scrolls story magic "MaSc".</summary>
    public static bool IsMagneticStory(ReadOnlySpan<byte> data) => data.Length >= 4 && data[..4].SequenceEqual("MaSc"u8);

    public override Result Boot(byte[] storyData)
    {
        byte[]? Companion(string ext)
        {
            var p = Path.ChangeExtension(_storyPath, ext);
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        }
        uint.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed);   // 0 = time-based
        if (!_emu.Init(storyData, Companion(".gfx"), Companion(".hnt"), Companion(".snd")))
            return Result.Fail("Not a Magnetic Scrolls story file");
        if (seed != 0) _emu.Seed(seed);
        _emu.Restarted = () => _autoGraphics = _emu.IsMagneticWindows && _emu.HasGraphics;
        _emu.Restarted();
        if (_emu.Version < 4) _io.SplitWindow(1);   // status line (room, score/moves) like a V3 Z-machine story
        return Result.Ok();
    }

    public override Result<bool> Step()
    {
        for (int i = 0; i < 20000 && !_lineRead; i++)
            if (!_emu.Step()) { Flush(); return Result<bool>.Ok(false); }
        _lineRead = false;
        return Result<bool>.Ok(true);
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Magnetic Scrolls games save through the game (SAVE/RESTORE)");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Magnetic Scrolls games save through the game (SAVE/RESTORE)");
    public override Result Restart()
    {
        _out.Clear(); _status.Clear(); _line = ""; _linePos = 0; _lastPicture = null; _hideOutput = false;   // drop the rest of the pending input line
        return _emu.Restart() ? Result.Ok() : Result.Fail("restart failed");
    }

    // ── IMagneticHost ─────────────────────────────────────────────────────
    public void PutChar(byte c)
    {
        if (_hideOutput) return;
        if (c == 0x08) { if (_out.Length > 0) _out.Length--; return; }
        _out.Append((char)c);
        _tail.Append((char)c);
        if (_tail.Length > 80) _tail.Remove(0, _tail.Length - 40);
        if (c == '\n' || _out.Length >= 80) Flush();
    }

    public void Flush()
    {
        if (_out.Length == 0) return;
        var text = _out.ToString();
        if (_autoGraphics)   // before the hidden GRAPHICS: hold the unfinished line (the prompt) back, it goes after the start picture
        {
            var nl = text.LastIndexOf('\n');
            if (nl < 0) return;
            text = text[..(nl + 1)];
            _out.Remove(0, nl + 1);
        }
        else _out.Clear();
        var parts = text.Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0) _io.Print(parts[i]);
            if (i < parts.Length - 1) _io.PrintLine();
        }
    }

    public void StatusChar(byte c)
    {
        if (c != 0x0a) { _status.Append((char)c); return; }
        var s = _status.ToString();
        _status.Clear();
        var tab = s.IndexOf('\t');
        _io.ShowStatusLine(tab < 0 ? s.Trim() : s[..tab].Trim(), tab < 0 ? "" : s[(tab + 1)..].Trim());
    }

    public byte GetChar(bool translateUndo)
    {
        if (_linePos == 0 && _hideOutput) { _hideOutput = false; _io.Print(_heldPrompt); }
        else if (_linePos == 0 && _autoGraphics)
        {
            _autoGraphics = false;   // graphics on by default when there are pictures (V1-3 games already start that way)
            _heldPrompt = _out.ToString();
            _out.Clear();
            _hideOutput = true;
            _line = "graphics\n";
        }
        if (_linePos == 0 && !_hideOutput)
        {
            Flush();
            string line;
            if (_confirm is { } yn && _tail.ToString().Contains("y/n", StringComparison.OrdinalIgnoreCase))
            {
                line = yn;
                _io.Print(yn);
                _confirm = null;
            }
            else if (FilenameDialog() is { } chosen) line = chosen;   // V1-3 games ask for the file name themselves
            else
            {
                var r = _io.ReadLineAsync(255).GetAwaiter().GetResult();
                if (!r.IsOk) { _emu.Stop(); return 1; }
                line = r.Value ?? "";
                _dialogCancelled = false;
                _confirm = null;
            }
            _tail.Clear();
            _lastCommand = line.Trim().ToLowerInvariant();
            if (translateUndo && line.Trim().TrimStart('#').Equals("undo", StringComparison.OrdinalIgnoreCase)) return 0;
            _line = line + "\n";
            _lineRead = true;
        }
        var c = _line[_linePos++];
        if (c == '\n') _linePos = 0;
        return c > 0xff ? (byte)'?' : (byte)c;
    }

    /// <summary>
    /// The game asks "Please enter filename" after SAVE/RESTORE: answered by the host dialog when one is set.
    /// Returns the chosen name ("" when cancelled, the game then reports a failure) or null to read the line normally.
    /// </summary>
    string? FilenameDialog()
    {
        if (!_tail.ToString().Contains("filename", StringComparison.OrdinalIgnoreCase)) return null;
        var restore = _lastCommand.StartsWith("restore") || _lastCommand.StartsWith("load");
        if (!restore && !_lastCommand.StartsWith("save")) return null;
        var prompt = restore ? OnRestorePrompt : OnSavePrompt;
        if (prompt is null) return null;
        var name = prompt(ListSlots());
        _dialogCancelled = name is null;
        _confirm = name is null ? "n" : "y";
        name ??= "";
        _io.Print(name);   // echo like typed input
        return name;
    }

    public void ShowPicture(uint c, byte mode)
    {
        if (mode == 0 || OnPicture is null) { if (mode == 0) _lastPicture = null; return; }
        var key = _emu.PictureKey(c);
        if (key == _lastPicture) return;
        if (_emu.Extract(c) is not { Width: > 0, Height: > 0 } pic) return;
        _lastPicture = key;
        Flush();
        OnPicture(pic);
        if (OnAnimation is not null && _emu.AnimationSteps() is { Count: > 0 } steps) OnAnimation(steps);
    }

    public void PlayMusic(byte[]? midi, int tempo) => OnMusic?.Invoke(midi, tempo);

    string? SaveFileFor(string? name, bool restore)
    {
        if (_dialogCancelled) { _dialogCancelled = false; return null; }
        if (string.IsNullOrWhiteSpace(name) && (restore ? OnRestorePrompt : OnSavePrompt) is { } prompt)
        {
            Flush();
            name = prompt(ListSlots());
            if (string.IsNullOrWhiteSpace(name)) return null;   // dialog cancelled
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            Flush();
            _io.Print("Filename: ");
            var r = _io.ReadLineAsync(64).GetAwaiter().GetResult();
            name = r.IsOk && !string.IsNullOrWhiteSpace(r.Value) ? r.Value : "autosave";
        }
        var safe = new string(name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        Directory.CreateDirectory(_savePath);
        return Path.Combine(_savePath, $"{_gameId}_{safe}.msav");
    }

    public bool SaveFile(string? name, byte[] data)
    {
        try { return SaveFileFor(name, restore: false) is { } p && WriteAll(p, data); }
        catch { return false; }
    }

    public byte[]? LoadFile(string? name, int size)
    {
        try { var p = SaveFileFor(name, restore: true); return p is not null && File.Exists(p) ? File.ReadAllBytes(p) : null; }
        catch { return null; }
    }

    static bool WriteAll(string path, byte[] data) { File.WriteAllBytes(path, data); return true; }

    public void Fatal(string text)
    {
        Flush();
        _io.PrintLine();
        _io.Print($"[Magnetic Scrolls interpreter error: {text}]");
        _io.PrintLine();
    }
}

/// <summary>Picture conversions for the hosts.</summary>
public static class MagneticPictureExtensions
{
    /// <summary>Amiga colour 0x0RGB (3 bits per channel) to 8-bit RGB.</summary>
    public static (byte r, byte g, byte b) Rgb(ushort c) =>
        ((byte)(((c >> 8) & 7) * 255 / 7), (byte)(((c >> 4) & 7) * 255 / 7), (byte)((c & 7) * 255 / 7));

    /// <summary>RGBA8888 pixels, each source pixel repeated <paramref name="scale"/> times in both directions.</summary>
    public static byte[] ToRgba(this MagneticPicture p, int scale = 1)
    {
        int w = p.Width * scale, h = p.Height * scale;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (r, g, b) = Rgb(p.Palette[p.Pixels[(y / scale) * p.Width + x / scale] & 15]);
                int o = (y * w + x) * 4;
                px[o] = r; px[o + 1] = g; px[o + 2] = b; px[o + 3] = 255;
            }
        return px;
    }

    /// <summary>8-bit palette PNG (much smaller than <see cref="ToBmp"/>: the web client gets every animation step as one).</summary>
    public static byte[] ToPng(this MagneticPicture p)
    {
        var raw = new byte[(p.Width + 1) * p.Height];   // filter byte 0 before each row
        for (int y = 0; y < p.Height; y++) Array.Copy(p.Pixels, y * p.Width, raw, y * (p.Width + 1) + 1, p.Width);
        var z = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Fastest, true)) zs.Write(raw);
        var plte = new byte[48];
        for (int i = 0; i < 16; i++) (plte[i * 3], plte[i * 3 + 1], plte[i * 3 + 2]) = Rgb(p.Palette[i]);
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, p.Width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), p.Height);
        ihdr[8] = 8; ihdr[9] = 3;   // 8 bits, palette
        var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        void Chunk(string type, byte[] data)
        {
            var b = new byte[12 + data.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
            System.Text.Encoding.ASCII.GetBytes(type, b.AsSpan(4));
            data.CopyTo(b, 8);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < 8 + data.Length; i++)
            {
                crc ^= b[i];
                for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320 & (uint)-(int)(crc & 1));
            }
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8 + data.Length), ~crc);
            png.Write(b);
        }
        Chunk("IHDR", ihdr); Chunk("PLTE", plte); Chunk("IDAT", z.ToArray()); Chunk("IEND", []);
        return png.ToArray();
    }

    /// <summary>8-bit palette BMP (browsers show it in an &lt;img&gt;).</summary>
    public static byte[] ToBmp(this MagneticPicture p)
    {
        int stride = (p.Width + 3) & ~3, size = 54 + 1024 + stride * p.Height;
        var b = new byte[size];
        void I32(int o, int v) => BitConverter.TryWriteBytes(b.AsSpan(o, 4), v);
        void I16(int o, short v) => BitConverter.TryWriteBytes(b.AsSpan(o, 2), v);
        b[0] = (byte)'B'; b[1] = (byte)'M';
        I32(2, size); I32(10, 54 + 1024);
        I32(14, 40); I32(18, p.Width); I32(22, p.Height); I16(26, 1); I16(28, 8); I32(34, stride * p.Height); I32(46, 256);
        for (int i = 0; i < 16; i++)
        {
            var (r, g, bl) = Rgb(p.Palette[i]);
            b[54 + i * 4] = bl; b[55 + i * 4] = g; b[56 + i * 4] = r;
        }
        for (int y = 0; y < p.Height; y++)   // BMP rows bottom-up
            Array.Copy(p.Pixels, y * p.Width, b, 54 + 1024 + (p.Height - 1 - y) * stride, p.Width);
        return b;
    }
}
