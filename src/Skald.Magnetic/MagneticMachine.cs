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
    bool _lineRead;   // a new input line was read: Step returns so the host can act between turns (restart)
    string? _lastPicture;

    /// <summary>Called with each newly shown picture (not again for the same picture).</summary>
    public Action<MagneticPicture>? OnPicture { get; set; }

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
        _out.Clear(); _status.Clear(); _line = ""; _linePos = 0; _lastPicture = null;   // drop the rest of the pending input line
        return _emu.Restart() ? Result.Ok() : Result.Fail("restart failed");
    }

    // ── IMagneticHost ─────────────────────────────────────────────────────
    public void PutChar(byte c)
    {
        if (c == 0x08) { if (_out.Length > 0) _out.Length--; return; }
        _out.Append((char)c);
        if (c == '\n' || _out.Length >= 80) Flush();
    }

    public void Flush()
    {
        if (_out.Length == 0) return;
        var text = _out.ToString();
        _out.Clear();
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
        if (_linePos == 0)
        {
            Flush();
            var r = _io.ReadLineAsync(255).GetAwaiter().GetResult();
            if (!r.IsOk) { _emu.Stop(); return 1; }
            var line = r.Value ?? "";
            if (translateUndo && line.Trim().TrimStart('#').Equals("undo", StringComparison.OrdinalIgnoreCase)) return 0;
            _line = line + "\n";
            _lineRead = true;
        }
        var c = _line[_linePos++];
        if (c == '\n') _linePos = 0;
        return c > 0xff ? (byte)'?' : (byte)c;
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
    }

    string SaveFileFor(string? name)
    {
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
        try { File.WriteAllBytes(SaveFileFor(name), data); return true; }
        catch { return false; }
    }

    public byte[]? LoadFile(string? name, int size)
    {
        try { var p = SaveFileFor(name); return File.Exists(p) ? File.ReadAllBytes(p) : null; }
        catch { return null; }
    }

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
