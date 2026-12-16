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
        _gameId = Path.GetFileNameWithoutExtension(storyPath);
        _l9 = new Level9Interpreter(this);
    }

    public static bool IsLevel9File(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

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
            if (!_l9.RunGame()) { Flush(); return Result<bool>.Ok(false); }
        _lineRead = false;
        return Result<bool>.Ok(true);
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Level 9 games save through the game (SAVE/RESTORE)");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Level 9 games save through the game (SAVE/RESTORE)");

    public override Result Restart()
    {
        _out.Clear();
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
            Flush();
            _io.PrintLine();
            return;
        }
        _out.Append(c);
        if (_out.Length >= 200) Flush();
    }

    public void Flush()
    {
        if (_out.Length == 0) return;
        _io.Print(_out.ToString());
        _out.Clear();
    }

    public string? Input()
    {
        Flush();
        var r = _io.ReadLineAsync(255).GetAwaiter().GetResult();
        if (!r.IsOk) { _l9.StopGame(); return null; }
        _lineRead = true;
        _afterInput = true;
        return r.Value ?? "";
    }

    public char ReadChar(int millis)
    {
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
