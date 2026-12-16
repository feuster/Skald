// Skald.Level9 — GPL v2+ (see COPYING). Adapter: runs Level9Interpreter through Skald's IZMachineIO.

using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Level9;

/// <summary>
/// Level 9 game (any file holding Level 9 game data: .l9 game data, .sna Spectrum snapshots) as a Skald machine.
/// Text goes to <see cref="IZMachineIO"/>; SAVE/RESTORE of the game use slot files SAVE\&lt;game&gt;_&lt;slot&gt;.l9sav.
/// </summary>
public sealed class Level9Machine : MachinePluginBase, ILevel9Host
{
    /// <summary>File extensions of Level 9 games (the data has no fixed name or magic number).</summary>
    public static readonly string[] Extensions = [".l9", ".sna"];

    readonly IZMachineIO _io;
    readonly Level9Interpreter _l9;
    readonly string _storyPath, _savePath, _gameId;
    readonly StringBuilder _out = new();
    bool _lineRead, _afterInput;
    StringBuilder? _bootLog;

    /// <summary>Save: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }

    /// <summary>Restore: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    public Level9Machine(IZMachineIO io, string storyPath, string savePath)
    {
        _io = io;
        _storyPath = storyPath;
        _savePath = savePath;
        _gameId = GameName(storyPath);
        _l9 = new Level9Interpreter(this);
    }

    /// <summary>First part of the multi-part PC releases of the V4 games (gamedat1.dat, gamedat2.dat, ...).</summary>
    public const string MultiPartFirstFile = "gamedat1.dat";

    public static bool IsLevel9File(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant())
        || Path.GetFileName(path).Equals(MultiPartFirstFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>Game name for titles and save slots: the folder name for gamedat1.dat (every such game has that file name).</summary>
    public static string GameName(string path) =>
        Path.GetFileName(path).Equals(MultiPartFirstFile, StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path))) ?? "gamedat"
            : Path.GetFileNameWithoutExtension(path);

    public override byte Version => (byte)_l9.Version;

    /// <summary>Saved-game slot names of this game, newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(_savePath)
            ? new DirectoryInfo(_savePath).GetFiles($"{_gameId}_*.l9sav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    public override Result Boot(byte[] storyData)
    {
        if (ushort.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed) && seed != 0) _l9.Seed(seed);
        _bootLog = new StringBuilder();   // load errors go to the result, not the screen
        var ok = _l9.LoadGame(_storyPath, PictureFile());
        var why = _bootLog.ToString().Trim();
        _bootLog = null;
        return ok ? Result.Ok() : Result.Fail(why.Length > 0 ? why : "Not a Level 9 game");
    }

    /// <summary>Line-drawn pictures in a separate file with the same name (.pic, MS-DOS .cga/.hrc).</summary>
    string? PictureFile() =>
        new[] { ".pic", ".cga", ".hrc" }.Select(e => Path.ChangeExtension(_storyPath, e)).FirstOrDefault(File.Exists);

    public override Result<bool> Step()
    {
        for (int i = 0; i < 20000 && !_lineRead; i++)
            if (!_l9.RunGame()) { FlushText(); return Result<bool>.Ok(false); }
        _lineRead = false;
        return Result<bool>.Ok(true);
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Level 9 games save through the game (SAVE/RESTORE)");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Level 9 games save through the game (SAVE/RESTORE)");

    public override Result Restart()
    {
        _out.Clear();
        _lastBitmap = null;   // the title picture shows again
        return _l9.LoadGame(_storyPath, PictureFile()) ? Result.Ok() : Result.Fail("restart failed");
    }

    // ── ILevel9Host ───────────────────────────────────────────────────────
    public void PrintChar(char c)
    {
        if (_bootLog is { } log) { log.Append(c == '\r' ? '\n' : c); return; }
        var afterInput = _afterInput;
        _afterInput = false;
        if (c == '\r')
        {
            if (afterInput) return;   // the host already ended the input line
            FlushText();
            _io.PrintLine();
            return;
        }
        _out.Append(c);
        if (_out.Length >= 200) FlushText();
    }

    /// <summary>The interpreter flushes before it waits for input: the finished picture comes before the prompt.</summary>
    public void Flush()
    {
        ShowPicture();
        FlushText();
    }

    void FlushText()
    {
        if (_out.Length == 0) return;
        _io.Print(_out.ToString());
        _out.Clear();
    }

    // ── line-drawn pictures: drawn into the canvas, shown when the game waits for input ──
    LineCanvas? _canvas;
    bool _picDirty;

    /// <summary>Finished picture as PNG (each pixel enlarged to about 640 px picture width). Unset: no pictures.</summary>
    public Action<byte[]>? OnPicture { get; set; }

    public void Graphics(int mode)
    {
        _bitmapMode = mode == 2 && OnPicture is not null;
        if (mode != 1 || OnPicture is null) { _canvas = null; return; }
        var (w, h) = _l9.PictureSize;
        if (_canvas is null || _canvas.Width != w || _canvas.Height != h) _canvas = new LineCanvas(w, h);
    }

    public void ClearGraphics() => _canvas?.Clear();
    public void SetColour(int colour, int index) => _canvas?.SetColour(colour, index);

    public void DrawLine(int x1, int y1, int x2, int y2, int colour1, int colour2)
    {
        if (_canvas is null) return;
        _canvas.DrawLine(x1, y1, x2, y2, colour1, colour2);
        _picDirty = true;
    }

    public void Fill(int x, int y, int colour1, int colour2)
    {
        if (_canvas is null) return;
        _canvas.Fill(x, y, colour1, colour2);
        _picDirty = true;
    }

    // ── bitmap pictures (V4 games): picture files next to the game data ──
    Level9Bitmap? _bitmap;
    bool _bitmapMode, _bitmapDirty;
    byte[]? _lastBitmap;

    public void ShowBitmap(int pic, int x, int y)
    {
        if (!_bitmapMode) return;
        _bitmap ??= new Level9Bitmap(Path.GetDirectoryName(Path.GetFullPath(_storyPath)) ?? ".");
        if (_bitmap.Decode(pic, x, y)) _bitmapDirty = true;
    }

    /// <summary>Runs the drawing of the current picture to its end and shows it once (porting.txt: input routines call RunGraphics).</summary>
    void ShowPicture()
    {
        byte[] png;
        if (_bitmapDirty && _bitmap is { } b)
        {
            _bitmapDirty = false;
            png = LineCanvas.Png(b.Pixels, b.Width, b.Height, b.Palette, Math.Max(1, 640 / b.Width));
            if (_lastBitmap is not null && png.AsSpan().SequenceEqual(_lastBitmap)) return;   // V4 games redraw it every move
            _lastBitmap = png;
        }
        else
        {
            if (_canvas is null) return;
            for (int i = 0; i < 1_000_000 && _l9.RunGraphics(); i++) { }   // a broken picture must not hang the game
            if (!_picDirty) return;
            _picDirty = false;
            png = _canvas.ToPng(Math.Max(1, 640 / _canvas.Width));
        }
        var prompt = _out.ToString();   // the unfinished line (the prompt) follows the picture
        _out.Clear();
        OnPicture?.Invoke(png);
        _out.Append(prompt);
    }

    public string? Input()
    {
        ShowPicture();
        Flush();
        var r = _io.ReadLineAsync(255).GetAwaiter().GetResult();
        if (!r.IsOk) { _l9.StopGame(); return null; }
        _lineRead = true;
        _afterInput = true;
        return r.Value ?? "";
    }

    public char ReadChar(int millis)
    {
        ShowPicture();
        Flush();
        var r = _io.ReadCharAsync(millis).GetAwaiter().GetResult();
        if (!r.IsOk) { _l9.StopGame(); return '\0'; }
        return r.Value;
    }

    string? SlotFile(bool restore)
    {
        Flush();
        string? name;
        if ((restore ? OnRestorePrompt : OnSavePrompt) is { } prompt)
        {
            name = prompt(ListSlots());
            if (string.IsNullOrWhiteSpace(name)) return null;   // dialog cancelled
        }
        else
        {
            _io.Print("Filename: ");
            var r = _io.ReadLineAsync(64).GetAwaiter().GetResult();
            name = r.IsOk && !string.IsNullOrWhiteSpace(r.Value) ? r.Value : "autosave";
            _io.PrintLine();
        }
        var safe = new string(name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        Directory.CreateDirectory(_savePath);
        return Path.Combine(_savePath, $"{_gameId}_{safe}.l9sav");
    }

    public bool SaveFile(byte[] data)
    {
        try
        {
            if (SlotFile(restore: false) is not { } p) return false;
            File.WriteAllBytes(p, data);
            return true;
        }
        catch { return false; }
    }

    public byte[]? LoadFile()
    {
        try { return SlotFile(restore: true) is { } p && File.Exists(p) ? File.ReadAllBytes(p) : null; }
        catch { return null; }
    }
}
