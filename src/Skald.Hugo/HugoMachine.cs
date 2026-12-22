// Skald.Hugo — MIT. Clean-room Hugo engine (The Hugo Book, Book II): state, game loop, objects, saving.

using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Hugo;

/// <summary>A fault of the running game; it ends the game with a message instead of crashing the host.</summary>
sealed class HugoError(string message) : Exception(message);

/// <summary>Thrown when there is no more input or the game quits.</summary>
sealed class HugoQuit : Exception;

/// <summary>A Hugo (.hex) game as a Skald machine. One <see cref="Step"/> is one turn of the game loop.</summary>
public sealed partial class HugoMachine : MachinePluginBase
{
    // globals the compiler defines, in this order
    const int GObject = 0, GXObject = 1, GSelf = 2, GWords = 3, GPlayer = 4, GActor = 5, GLocation = 6,
        GVerbRoutine = 7, GEndFlag = 8, GPrompt = 9, GObjects = 10, GSystemStatus = 11;
    const int PName = 0, PBefore = 1, PAfter = 2, PNoun = 3, PAdjective = 4, PArticle = 5;
    const int MaxWords = 32, MaxUndo = 30;

    readonly IZMachineIO _io;
    readonly string _storyPath, _savePath, _gameId;
    HugoImage _img = null!;
    byte[] _original = [];
    byte[] _mem = [];
    readonly int[] _globals = new int[HugoImage.Globals];
    Random _random = new();
    int? _seed;
    bool _started, _ended;
    readonly Dictionary<int, string> _words = [];
    readonly Dictionary<string, int> _wordAddress = new(StringComparer.Ordinal);
    int _dictionaryEnd;
    int _displayObject = -1;
    readonly List<Snapshot> _undo = [];
    bool _restored;

    sealed record Snapshot(byte[] Memory, int[] Globals);

    /// <summary>Save: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }
    /// <summary>Restore: existing slot names in, chosen name out (null = cancel). Unset: text prompt.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    public HugoMachine(IZMachineIO io, string storyPath, string savePath)
    {
        _io = io;
        _storyPath = storyPath;
        _savePath = savePath;
        _gameId = Path.GetFileNameWithoutExtension(storyPath);
    }

    /// <summary>".hex" also names Intel HEX files, so the header decides.</summary>
    public static bool IsHugoFile(string path, byte[] data) =>
        path.EndsWith(".hex", StringComparison.OrdinalIgnoreCase) && HugoImage.IsHugo(data);

    public static bool IsHugoStory(ReadOnlySpan<byte> data) => HugoImage.IsHugo(data);

    public override byte Version => (byte)(_img?.Version ?? 0);

    public override Result Boot(byte[] storyData)
    {
        var img = HugoImage.Load(storyData);
        if (!img.IsOk) return Result.Fail(img.Error);
        _img = img.Value!;
        _original = (byte[])_img.Mem.Clone();
        _mem = _img.Mem;
        if (ushort.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed) && seed != 0) _seed = seed;
        if (_seed is { } s) _random = new Random(s);
        try { ResetState(); }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or HugoError)
        {
            return Result.Fail("Damaged Hugo game file");
        }
        _started = _ended = false;
        return Result.Ok();
    }

    /// <summary>Initial memory, globals and dictionary (start and restart).</summary>
    void ResetState()
    {
        Array.Copy(_original, _mem, _original.Length);
        Array.Clear(_globals);
        for (int i = 0; i < HugoImage.Globals; i++) _globals[i] = (short)_img.Word(_img.ArrayTable + 2 * i);
        _globals[GObjects] = _img.ObjectCount;
        SetOldLineLength();
        _words.Clear();
        _wordAddress.Clear();
        int count = _img.Word(_img.Dictionary), at = _img.Dictionary + 2;
        for (int i = 0; i < count; i++)
        {
            int length = _mem[at], address = at - _img.Dictionary - 2;
            var word = _img.Text(at + 1, length);
            _words[address] = word;
            _wordAddress.TryAdd(word, address);
            at += 1 + length;
        }
        _dictionaryEnd = at - _img.Dictionary - 2;
        LoadSpecialWords();
        _displayObject = -1;
        _lowestWindow = _mainRow = 0;
        for (int o = 0; o < _img.ObjectCount; o++)
            if (PropertyEntry(o, PName) is { } e && e.Length == 1 && WordText(e.Word(0)) == "(display)") { _displayObject = o; break; }
    }

    public override Result<bool> Step()
    {
        if (_ended) return Result<bool>.Ok(false);
        try
        {
            if (!_started)
            {
                _started = true;
                if (_img.Init != 0) Call(_img.Init);
                CheckEnd();
                RunMain();
            }
            Turn();
            return Result<bool>.Ok(!_ended);
        }
        catch (HugoQuit)
        {
            Finish();
            return Result<bool>.Ok(false);
        }
        catch (HugoError ex)
        {
            Finish();
            return Result<bool>.Fail($"Hugo: {ex.Message}");
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            Finish();
            return Result<bool>.Fail("Hugo: the game accessed memory outside its file");
        }
    }

    void Finish()
    {
        _ended = true;
        CloseWindows();
        CloseTranscript();
        FlushText();
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Hugo games save through the game (SAVE/RESTORE)");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Hugo games save through the game (SAVE/RESTORE)");

    public override Result Restart()
    {
        ResetState();
        _undo.Clear();
        _started = _ended = false;
        return Result.Ok();
    }

    // ── objects ───────────────────────────────────────────────────────────
    bool IsObject(int o) => o >= 0 && o < _img.ObjectCount;
    int ObjectAt(int o) => _img.ObjectTable + 2 + o * HugoImage.ObjectSize;
    int Field(int o, int offset) => IsObject(o) ? Word(ObjectAt(o) + offset) : 0;
    int Parent(int o) => Field(o, 16);
    int Sibling(int o) => Field(o, 18);
    int Child(int o) => Field(o, 20);

    int Word(int a) => _mem[a] | _mem[a + 1] << 8;
    void SetWord(int a, int v) { _mem[a] = (byte)v; _mem[a + 1] = (byte)(v >> 8); }

    bool HasAttribute(int o, int a) => IsObject(o) && a is >= 0 and < 128 && (_mem[ObjectAt(o) + a / 8] & 1 << (a % 8)) != 0;

    void SetAttribute(int o, int a, bool on)
    {
        if (!IsObject(o) || a is < 0 or >= 128) return;
        if (on) _mem[ObjectAt(o) + a / 8] |= (byte)(1 << (a % 8));
        else _mem[ObjectAt(o) + a / 8] &= (byte)~(1 << (a % 8));
    }

    IEnumerable<int> Children(int o)
    {
        for (int c = Child(o), n = 0; c != 0 && n <= _img.ObjectCount; c = Sibling(c), n++) yield return c;
    }

    int Youngest(int o) => Children(o).LastOrDefault();

    int Elder(int o) => Parent(o) == 0 ? 0 : Children(Parent(o)).TakeWhile(c => c != o).LastOrDefault();

    /// <summary>Puts an object (with its children) as youngest child of <paramref name="parent"/>; 0 removes it from the tree.</summary>
    void Move(int o, int parent)
    {
        if (!IsObject(o) || o == 0 || !IsObject(parent)) return;
        for (int p = parent, n = 0; p != 0 && n <= _img.ObjectCount; p = Parent(p), n++)
            if (p == o) return;   // an object cannot go into itself
        if (Parent(o) is var old && old != 0)
        {
            if (Child(old) == o) SetWord(ObjectAt(old) + 20, Sibling(o));
            else if (Elder(o) is var elder && elder != 0) SetWord(ObjectAt(elder) + 18, Sibling(o));
        }
        SetWord(ObjectAt(o) + 16, parent);
        SetWord(ObjectAt(o) + 18, 0);
        if (parent == 0) return;
        var last = Youngest(parent);
        if (last == 0) SetWord(ObjectAt(parent) + 20, o);
        else SetWord(ObjectAt(last) + 18, o);
    }

    // ── properties ────────────────────────────────────────────────────────
    /// <summary>One property entry of an object: <see cref="Length"/> words, or a routine address when <see cref="IsRoutine"/>.</summary>
    readonly record struct Property(HugoMachine Machine, int At)
    {
        public bool IsRoutine => Machine._mem[At + 1] == 255;
        public int Length => IsRoutine ? 1 : Machine._mem[At + 1];
        public int Word(int i) => Machine.Word(At + 2 + 2 * i);
        public void Set(int i, int v) => Machine.SetWord(At + 2 + 2 * i, v);
        public void Mark(bool routine) { if (routine) Machine._mem[At + 1] = 255; else if (IsRoutine) Machine._mem[At + 1] = 1; }
    }

    IEnumerable<Property> PropertyEntries(int o, int p)
    {
        if (!IsObject(o)) yield break;
        int at = _img.PropertyTable + Field(o, 22);
        for (int guard = 0; guard < 512 && at + 1 < _mem.Length && _mem[at] != 255; guard++)
        {
            var entry = new Property(this, at);
            if (_mem[at] == p) yield return entry;
            at += 2 + 2 * entry.Length;
        }
    }

    Property? PropertyEntry(int o, int p)
    {
        foreach (var e in PropertyEntries(o, p)) return e;
        return null;
    }

    int PropertyDefault(int p) => p >= 0 && p < _img.PropertyCount ? Word(_img.PropertyTable + 2 + 2 * p) : 0;

    /// <summary>before/after and other $complex properties have flag bytes after the defaults.</summary>
    bool IsComplex(int p) => p >= 0 && p < _img.PropertyCount && (_mem[_img.PropertyTable + 2 + 2 * _img.PropertyCount + p] & 1) != 0;

    /// <summary>Value of obj.prop (element 1-based); a property routine runs with <paramref name="self"/> set unless borrowed with "..".</summary>
    int GetProperty(int o, int p, int element = 1, bool borrow = false)
    {
        if (o == _displayObject && o >= 0 && p is >= 1 and <= 12) return DisplayValue(p);
        if (PropertyEntry(o, p) is null) return element == 1 ? (short)PropertyDefault(p) : 0;
        if (IsComplex(p))
        {
            // the object's own entry first, then the inherited ones, until one of them answers
            foreach (var entry in PropertyEntries(o, p).Reverse())
                if (RunPropertyRoutine(o, entry, borrow) is var r && r != 0) return r;
            return 0;
        }
        var e = PropertyEntry(o, p)!.Value;
        if (e.IsRoutine) return element == 1 ? RunPropertyRoutine(o, e, borrow) : 0;
        return element >= 1 && element <= e.Length ? (short)e.Word(element - 1) : 0;
    }

    int RunPropertyRoutine(int o, Property e, bool borrow)
    {
        int self = _globals[GSelf];
        if (!borrow) _globals[GSelf] = o;
        try { return Call(e.Word(0) * _img.Scale); }
        finally { _globals[GSelf] = self; }
    }

    void SetProperty(int o, int p, int element, int value)
    {
        if (o == _displayObject && o >= 0 && p is >= 1 and <= 12) { if (p == 8) SetTitle(value); return; }
        if (PropertyEntry(o, p) is not { } e) return;
        e.Mark(routine: false);
        if (element >= 1 && element <= e.Length) e.Set(element - 1, value);
    }

    int PropertyLength(int o, int p) => PropertyEntry(o, p)?.Length ?? 0;

    // ── dictionary ────────────────────────────────────────────────────────
    string WordText(int address) => _words.GetValueOrDefault(address, "");

    int AddWord(string word)
    {
        if (_wordAddress.TryGetValue(word, out var a)) return a;
        if (_dictionaryEnd + 1 + word.Length > 0xFFFF) return 0;
        a = _dictionaryEnd;
        _words[a] = word;
        _wordAddress[word] = a;
        _dictionaryEnd += 1 + word.Length;
        return a;
    }

    // ── arrays (addresses count words from the start of the array table) ──
    int ArrayByte(int index)
    {
        int a = _img.ArrayTable + 2 * index;
        return index >= 0 && a + 1 < _img.Dictionary ? a : -1;
    }

    int ArrayGet(int index)
    {
        if (index >= 0 && index < HugoImage.Globals) return _globals[index];
        return ArrayByte(index) is var a && a >= 0 ? (short)Word(a) : 0;
    }

    void ArraySet(int index, int v)
    {
        if (index >= 0 && index < HugoImage.Globals) _globals[index] = (short)v;
        else if (ArrayByte(index) is var a && a >= 0) SetWord(a, v);
    }

    // ── undo, save, restore ───────────────────────────────────────────────
    Snapshot TakeSnapshot() => new(_mem.AsSpan(_img.ObjectTable, _img.TextBank - _img.ObjectTable).ToArray(), (int[])_globals.Clone());

    void Apply(Snapshot s)
    {
        s.Memory.CopyTo(_mem, _img.ObjectTable);
        s.Globals.CopyTo(_globals, 0);
        _restored = true;
    }

    void RememberTurn()
    {
        _undo.Add(TakeSnapshot());
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
    }

    bool Undo()
    {
        // the newest snapshot belongs to the command that asks for the undo; the end-of-game question is no command
        if (_undo.Count < (_ending ? 1 : 2)) return false;
        if (!_ending) _undo.RemoveAt(_undo.Count - 1);
        Apply(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    /// <summary>Saved-game slot names of this game, newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(_savePath)
            ? new DirectoryInfo(_savePath).GetFiles($"{_gameId}_*.hugosav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    static string SafeName(string name) =>
        new(name.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());

    string? SlotFile(bool restore)
    {
        var prompt = restore ? OnRestorePrompt : OnSavePrompt;
        FlushText();
        string? name;
        if (prompt is not null)
        {
            name = prompt(ListSlots());
            if (name is null) return null;
        }
        else
        {
            name = PromptFileName();
            if (name.Length == 0) name = "autosave";
        }
        Directory.CreateDirectory(_savePath);
        return Path.Combine(_savePath, $"{_gameId}_{SafeName(name)}.hugosav");
    }

    static readonly byte[] SaveMagic = "SKALDHUGO1"u8.ToArray();

    bool Save()
    {
        try
        {
            if (SlotFile(restore: false) is not { } path) return false;
            var s = TakeSnapshot();
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(SaveMagic);
                w.Write(Encoding.Latin1.GetBytes(_img.Serial));
                w.Write(_img.Word(1));
                w.Write(s.Memory.Length);
                w.Write(s.Memory);
                foreach (var g in s.Globals) w.Write((short)g);
                w.Write(_words.Count);
                foreach (var (address, word) in _words) { w.Write(address); w.Write(word); }
            }
            File.WriteAllBytes(path, ms.ToArray());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Reads the whole file before it changes anything: a damaged or foreign file leaves the game as it is.</summary>
    bool Restore()
    {
        try
        {
            if (SlotFile(restore: true) is not { } path || !File.Exists(path)) return false;
            using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(path)), Encoding.UTF8);
            if (!r.ReadBytes(SaveMagic.Length).SequenceEqual(SaveMagic)) return false;
            if (Encoding.Latin1.GetString(r.ReadBytes(8)) != _img.Serial || r.ReadInt32() != _img.Word(1)) return false;
            int length = r.ReadInt32();
            if (length != _img.TextBank - _img.ObjectTable) return false;
            var memory = r.ReadBytes(length);
            if (memory.Length != length) return false;
            var globals = new int[HugoImage.Globals];
            for (int i = 0; i < globals.Length; i++) globals[i] = r.ReadInt16();
            int count = r.ReadInt32();
            var words = new Dictionary<int, string>();
            for (int i = 0; i < count && i < 0x10000; i++) words[r.ReadInt32()] = r.ReadString();
            Apply(new Snapshot(memory, globals));
            foreach (var (address, word) in words)
            {
                if (!_words.TryAdd(address, word)) continue;
                _wordAddress.TryAdd(word, address);
                _dictionaryEnd = Math.Max(_dictionaryEnd, address + 1 + word.Length);
            }
            _undo.Clear();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return false; }
    }
}
