// Skald.Scott — MIT. Clean-room ScottFree engine; the observed behaviour is listed in docs/Scott-Plan.md.

using System.Text;
using Skald.CPU;
using Skald.IO;

namespace Skald.Scott;

/// <summary>A Scott Adams (ScottFree .dat) game as a Skald machine. One <see cref="Step"/> is one command.</summary>
public sealed class ScottMachine : MachinePluginBase
{
    const int Go = 1, Get = 10, Drop = 18, LampItem = 9, DarkFlag = 15, LampOutFlag = 16, Unknown = -1;
    static readonly string[] ExitNames = ["North", "South", "East", "West", "Up", "Down"];
    static readonly Dictionary<string, int> DirectionKeys = new() { ["N"] = 1, ["S"] = 2, ["E"] = 3, ["W"] = 4, ["U"] = 5, ["D"] = 6 };

    readonly IZMachineIO _io;
    readonly string _savePath, _gameId;
    ScottDatabase _db = null!;
    Random _random = new();

    // state (all of it goes into a save file)
    int _room, _counter, _savedRoom, _light;
    int[] _items = [];
    readonly bool[] _flags = new bool[32];
    readonly int[] _counters = new int[16], _savedRooms = new int[16];

    string _noun = "", _view = "";
    bool _started, _ended, _viewDirty;

    /// <summary>Save: existing slot names in, chosen name out (null = cancel). Unset: slot "save".</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }
    /// <summary>Restore: existing slot names in, chosen name out (null = cancel). Unset: slot "save".</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    /// <summary>Roll of 0..99 for the chance lines (verb 0); tests fix it.</summary>
    public Func<int>? Roll { get; set; }

    /// <summary>The "wait 2 seconds" command; tests skip it.</summary>
    public Action Wait { get; set; } = () => Thread.Sleep(2000);

    public ScottMachine(IZMachineIO io, string storyPath, string savePath)
    {
        _io = io;
        _savePath = savePath;
        _gameId = Path.GetFileNameWithoutExtension(storyPath);
    }

    public override byte Version => 0;

    public override Result Boot(byte[] storyData)
    {
        var db = ScottDatabase.Load(storyData);
        if (!db.IsOk) return Result.Fail(db.Error);
        _db = db.Value!;
        if (ushort.TryParse(Environment.GetEnvironmentVariable("SKALD_RANDOM_SEED"), out var seed) && seed != 0) _random = new Random(seed);
        return Restart();
    }

    public override Result Restart()
    {
        _room = _db.StartRoom;
        _items = [.. _db.Items.Select(i => i.Location)];
        Array.Clear(_flags);
        Array.Clear(_counters);
        Array.Clear(_savedRooms);
        _counter = _savedRoom = 0;
        _light = _db.LightTime;
        _view = _noun = "";
        _started = _ended = false;
        return Result.Ok();
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Scott Adams games save through the game (SAVE/RESTORE)");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Scott Adams games save through the game (SAVE/RESTORE)");

    public override Result<bool> Step()
    {
        if (_ended) return Result<bool>.Ok(false);
        if (!_started)
        {
            _started = _viewDirty = true;
            Refresh();
            Automatic();
            Refresh();
            if (_ended) return Result<bool>.Ok(false);
        }
        _io.Print("\nTell me what to do ? ");
        var line = _io.ReadLineAsync(120).GetAwaiter().GetResult();
        if (!line.IsOk) { _ended = true; return Result<bool>.Ok(false); }
        // an empty line only asks again (the web restart button releases the waiting input with one)
        if (!string.IsNullOrWhiteSpace(line.Value) && Command(line.Value))
        {
            Lamp();
            Refresh();
            if (!_ended) Automatic();
        }
        Refresh();
        return Result<bool>.Ok(!_ended);
    }

    // ── commands ──────────────────────────────────────────────────────────

    /// <summary>Runs one typed line; false = it did not count as a turn.</summary>
    bool Command(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.Length > 0 ? words[0].ToUpperInvariant() : "";
        _noun = words.Length > 1 ? words[1] : "";

        if (words.Length == 1 && DirectionKeys.TryGetValue(first, out var key)) return Perform(Go, key);
        if (words.Length == 1 && first == "I") first = "INVENTORY";
        // a direction word in front moves, whatever follows it
        if (Index(_db.Nouns, first) is >= 1 and <= 6 and var direction) return Perform(Go, direction);

        // Skald's own RESTORE (the original loads only from the command line), even where a game verb like REST would match
        if (first == "RESTORE") { Restore(); return false; }
        // a bare SAVE too (the web button types it): some games only answer "Try: SAVE GAME"
        if (first == "SAVE" && words.Length == 1) { Save(); return false; }
        int verb = Index(_db.Verbs, first);
        if (verb == Unknown && first.Length > 0)
        {
            // the database has no word for it: SAVE and LOAD work anyway
            if (first is "SAVE") { Save(); return false; }
            if (first is "LOAD") { Restore(); return false; }
            _io.Print("You use word(s) I don't know! ");
            return false;
        }
        int noun = Index(_db.Nouns, _noun.ToUpperInvariant());
        return Perform(verb, noun);
    }

    /// <summary>Word number of a typed word, compared to the word length; a "*" word is a synonym of the one above.
    /// A missing word matches an empty place in the list, which many games have; without one it is unknown.</summary>
    int Index(string[] list, string typed)
    {
        var cut = Cut(typed);
        int word = 0;
        for (int i = 1; i < list.Length; i++)
        {
            var entry = list[i];
            if (!entry.StartsWith('*')) word = i;
            else entry = entry[1..];
            if (Cut(entry) == cut) return word;
        }
        return Unknown;
    }

    string Cut(string word) => word.Length > _db.WordLength ? word[.._db.WordLength] : word;

    bool Perform(int verb, int noun)
    {
        if (verb == Go && noun == Unknown) { _io.Print("Give me a direction too."); return true; }
        if (verb == Go && noun is >= 1 and <= 6) { Move(noun - 1); return true; }

        var all = _noun.Equals("ALL", StringComparison.OrdinalIgnoreCase);   // the whole word, not cut
        if (verb is Get or Drop && all) { if (verb == Get) GetAll(); else DropAll(); return true; }

        var (found, done) = verb > 0 ? Run(verb, noun) : (false, false);
        if (done) return true;
        if (verb == Get) GetOne(noun);
        else if (verb == Drop) DropOne(noun);
        else _io.Print(found ? "I can't do that yet. " : "I don't understand your command. ");
        return true;
    }

    void Move(int direction)
    {
        bool dark = IsDark;
        if (dark) _io.Print("Dangerous to move in the dark! ");
        int to = _db.Rooms[_room].Exits[direction];
        if (to > 0) _room = to;
        else if (dark) { _io.Print("I fell down and broke my neck."); _ended = true; }
        else _io.Print("I can't go in that direction. ");
    }

    void GetOne(int noun)
    {
        if (noun == Unknown) { _io.Print("What ? "); return; }
        if (CarriedCount >= _db.MaxCarry) { _io.Print("I've too much to carry. "); return; }
        int item = ItemFor(noun, _room);
        if (item < 0) { _io.Print("It's beyond my power to do that. "); return; }
        _items[item] = ScottDatabase.Carried;
        Refresh();
        _io.Print("O.K. ");
    }

    void DropOne(int noun)
    {
        if (noun == Unknown) { _io.Print("What ? "); return; }
        int item = ItemFor(noun, ScottDatabase.Carried);
        if (item < 0) { _io.Print("It's beyond my power to do that. "); return; }
        _items[item] = _room;
        Refresh();
        _io.Print("O.K. ");
    }

    int ItemFor(int noun, int location)
    {
        if (noun <= 0) return -1;
        // by the word, not its number: some games list a word twice
        var name = Cut(_db.Nouns[noun].TrimStart('*'));
        for (int i = 0; i < _items.Length; i++)
            if (_items[i] == location && _db.Items[i].AutoWord is { } w && Cut(w) == name) return i;
        return -1;
    }

    void GetAll()
    {
        if (IsDark) { _io.Print("It is dark.\n"); return; }
        bool any = false;
        for (int i = 0; i < _items.Length && !_ended; i++)
        {
            if (_items[i] != _room || _db.Items[i].AutoWord is not { } word || word.StartsWith('*')) continue;
            any = true;
            int noun = Index(_db.Nouns, word);
            // the item is taken even when an action line answered (as the original driver does)
            if (noun > 0) Run(Get, noun);
            if (CarriedCount >= _db.MaxCarry) { _io.Print("I've too much to carry. "); return; }
            _items[i] = ScottDatabase.Carried;
            _io.Print($"{_db.Items[i].Text}: O.K.\n");
        }
        if (!any) _io.Print("Nothing taken.");
    }

    void DropAll()
    {
        bool any = false;
        for (int i = 0; i < _items.Length && !_ended; i++)
        {
            if (_items[i] != ScottDatabase.Carried || _db.Items[i].AutoWord is not { } word || word.StartsWith('*')) continue;
            any = true;
            int noun = Index(_db.Nouns, word);
            if (noun > 0) Run(Drop, noun);
            _items[i] = _room;
            _io.Print($"{_db.Items[i].Text}: O.K.\n");
        }
        if (!any) _io.Print("Nothing dropped.\n");
    }

    // ── action table ──────────────────────────────────────────────────────

    void Automatic()
    {
        var actions = _db.Actions;
        for (int i = 0; i < actions.Length && !_ended; i++)
        {
            // verb 0: the noun is a chance in percent; "0 0" lines only continue another line
            if (actions[i].Verb != 0 || actions[i].Noun == 0 || (Roll?.Invoke() ?? _random.Next(100)) >= actions[i].Noun) continue;
            if (Conditions(actions[i])) Execute(i);
        }
    }

    /// <summary>The first line for this verb and noun whose conditions hold.</summary>
    (bool Found, bool Done) Run(int verb, int noun)
    {
        bool found = false;
        var actions = _db.Actions;
        for (int i = 0; i < actions.Length; i++)
        {
            var a = actions[i];
            if (a.Verb != verb || (a.Noun != 0 && a.Noun != noun)) continue;
            found = true;
            if (!Conditions(a)) continue;
            Execute(i);
            return (true, true);
        }
        return (found, false);
    }

    int Item(int i) => i >= 0 && i < _items.Length ? _items[i] : 0;
    bool Flag(int f) => f >= 0 && f < _flags.Length && _flags[f];
    void SetFlag(int f, bool on) { if (f >= 0 && f < _flags.Length) _flags[f] = on; }
    bool Here(int item) => Item(item) == _room || Item(item) == ScottDatabase.Carried;
    int CarriedCount => _items.Count(l => l == ScottDatabase.Carried);
    bool IsDark => Flag(DarkFlag) && !Here(LampItem);

    bool Conditions(ScottAction action)
    {
        foreach (var (code, v) in action.Conditions)
        {
            bool ok = code switch
            {
                0 => true,
                1 => Item(v) == ScottDatabase.Carried,
                2 => Item(v) == _room,
                3 => Here(v),
                4 => _room == v,
                5 => Item(v) != _room,
                6 => Item(v) != ScottDatabase.Carried,
                7 => _room != v,
                8 => Flag(v),
                9 => !Flag(v),
                10 => CarriedCount > 0,
                11 => CarriedCount == 0,
                12 => !Here(v),
                13 => Item(v) != 0,
                14 => Item(v) == 0,
                15 => _counter <= v,
                16 => _counter > v,
                17 => v < _items.Length && _items[v] == _db.Items[v].Location,
                18 => v < _items.Length && _items[v] != _db.Items[v].Location,
                19 => _counter == v,
                _ => false,
            };
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>Runs a line and, after a "continue" command, the following "0 0" lines whose conditions hold.</summary>
    void Execute(int line)
    {
        bool more = Commands(_db.Actions[line]);
        for (int i = line + 1; more && !_ended && i < _db.Actions.Length && _db.Actions[i] is { Verb: 0, Noun: 0 } next; i++)
            if (Conditions(next)) Commands(next);
    }

    bool Commands(ScottAction action)
    {
        // the values of "parameter" conditions (code 0) feed the commands of the line, in order
        var parameters = new Queue<int>(action.Conditions.Where(c => c.Code == 0).Select(c => c.Value));
        int P() => parameters.Count > 0 ? parameters.Dequeue() : 0;
        void Place(int item, int location) { if (item >= 0 && item < _items.Length) _items[item] = location; }
        int RoomOr(int r) => r >= 0 && r < _db.Rooms.Length ? r : 0;
        bool more = false;

        foreach (var c in action.Commands)
        {
            if (_ended) break;
            if (c is >= 1 and <= 51 or >= 102) { Message(c < 52 ? c : c - 50); continue; }
            switch (c)
            {
                case 52:
                    int taken = P();
                    if (CarriedCount >= _db.MaxCarry) _io.Print("I've too much to carry! ");
                    else Place(taken, ScottDatabase.Carried);
                    break;
                case 53: Place(P(), _room); break;
                case 54: _room = RoomOr(P()); break;
                case 55 or 59: Place(P(), 0); break;
                case 56: _flags[DarkFlag] = true; break;
                case 57: _flags[DarkFlag] = false; break;
                case 58: SetFlag(P(), true); break;
                case 60: SetFlag(P(), false); break;
                case 61:
                    _io.Print("I am dead.\n");
                    _flags[DarkFlag] = false;
                    _room = _db.Rooms.Length - 1;
                    break;
                case 62: { int item = P(); Place(item, RoomOr(P())); break; }
                case 63: GameOver(); break;
                case 64 or 76: _viewDirty = true; break;
                case 65: Score(); break;
                case 66: Inventory(); break;
                case 67: _flags[0] = true; break;
                case 68: _flags[0] = false; break;
                case 69:
                    _light = _db.LightTime;
                    _flags[LampOutFlag] = false;
                    Place(LampItem, ScottDatabase.Carried);
                    break;
                case 70: _io.EraseWindow(0); _viewDirty = true; break;
                case 71: Save(); break;
                case 72:
                    int a = P(), b = P(), at = Item(a);
                    Place(a, Item(b));
                    Place(b, at);
                    break;
                case 73: more = true; break;
                case 74: Place(P(), ScottDatabase.Carried); break;
                case 75: { int item = P(); Place(item, Item(P())); break; }
                case 77: if (_counter >= 0) _counter--; break;
                case 78: _io.Print($"{_counter} "); break;
                case 79: _counter = P(); break;
                case 80: (_room, _savedRoom) = (RoomOr(_savedRoom), _room); break;
                case 81:
                    int n = P();
                    if (n >= 0 && n < _counters.Length) (_counter, _counters[n]) = (_counters[n], _counter);
                    break;
                case 82: _counter += P(); break;
                case 83: _counter = Math.Max(-1, _counter - P()); break;
                case 84: _io.Print(_noun); break;
                case 85: _io.Print(_noun + "\n"); break;
                case 86: _io.Print("\n"); break;
                case 87:
                    int s = P();
                    if (s >= 0 && s < _savedRooms.Length) (_room, _savedRooms[s]) = (RoomOr(_savedRooms[s]), _room);
                    break;
                case 88: Refresh(); Wait(); break;
                // 89: draws a picture in the SAGA versions; Skald shows text only
            }
            Refresh();
        }
        return more;
    }

    void Message(int n)
    {
        if (n < _db.Messages.Length) _io.Print(_db.Messages[n] + "\n");
    }

    void GameOver()
    {
        _io.Print("The game is now over.\n");
        _ended = true;
    }

    void Score()
    {
        int stored = Enumerable.Range(0, _items.Length).Count(i => _items[i] == _db.TreasureRoom && _db.Items[i].Text.StartsWith('*'));
        int rating = _db.Treasures > 0 ? stored * 100 / _db.Treasures : 0;
        _io.Print($"I've stored {stored}  treasures.  On a scale of 0 to 100, that rates {rating} .\n");
        if (_db.Treasures > 0 && stored == _db.Treasures) { _io.Print("Well done.\n"); GameOver(); }
    }

    void Inventory()
    {
        var carried = _db.Items.Where((_, i) => _items[i] == ScottDatabase.Carried).Select(i => i.Text).ToList();
        _io.Print("I'm carrying:\n" + (carried.Count == 0 ? "Nothing" : string.Join(" - ", carried)) + ".\n");
    }

    void Lamp()
    {
        if (Item(LampItem) == 0 || _light == -1 || _db.Items.Length <= LampItem) return;
        _light--;
        if (_light < 1)
        {
            _flags[LampOutFlag] = true;
            if (Here(LampItem)) _io.Print("Your light has run out. ");
        }
        else if (_light < 25 && _light % 5 == 0 && Here(LampItem)) _io.Print("Your light is growing dim. ");
    }

    // ── room view (the upper window) ──────────────────────────────────────

    string View()
    {
        if (IsDark) return "I can't see. It is too dark!\n";
        var room = _db.Rooms[_room];
        var text = new StringBuilder(room.Description.StartsWith('*') ? room.Description[1..] : "I'm in a " + room.Description);
        var exits = ExitNames.Where((_, i) => room.Exits[i] > 0).ToList();
        text.Append("\n\nObvious exits: ").Append(exits.Count == 0 ? "none" : string.Join(", ", exits)).Append(".\n");
        var here = _db.Items.Where((_, i) => _items[i] == _room).Select(i => i.Text).ToList();
        if (here.Count > 0) text.Append("\nI can also see: ").AppendJoin(" - ", here).Append('\n');
        return text.ToString();
    }

    /// <summary>Lines no longer than the screen; breaks at spaces.</summary>
    static IEnumerable<string> Wrap(string text, int width)
    {
        foreach (var paragraph in text.TrimEnd('\n').Split('\n'))
        {
            var rest = paragraph;
            while (rest.Length > width)
            {
                int cut = rest.LastIndexOf(' ', width);
                if (cut <= 0) cut = width;
                yield return rest[..cut];
                rest = rest[cut..].TrimStart();
            }
            yield return rest;
        }
    }

    void Refresh()
    {
        var view = View();
        if (view == _view && !_viewDirty) return;
        _view = view;
        _viewDirty = false;
        int width = Math.Max(20, _io.ScreenWidth - 1);
        var lines = Wrap(view, width).ToList();
        lines.Add(new string('-', width));
        if (lines.Count > _io.ScreenHeight - 3) lines = lines[..Math.Max(1, _io.ScreenHeight - 3)];
        _io.SplitWindow(lines.Count);
        _io.SetWindow(1);
        _io.EraseWindow(1);
        for (int i = 0; i < lines.Count; i++) { _io.SetCursor(i + 1, 1); _io.Print(lines[i]); }
        _io.SetWindow(0);
    }

    // ── save and restore (SAVE\<game>_<slot>.scsav) ───────────────────────

    List<string> Slots() => Directory.Exists(_savePath)
        ? [.. Directory.GetFiles(_savePath, $"{_gameId}_*.scsav").Select(f => Path.GetFileNameWithoutExtension(f)[(_gameId.Length + 1)..])]
        : [];

    string? SlotFile(Func<IReadOnlyList<string>, string?>? prompt)
    {
        var slot = prompt is null ? "save" : prompt(Slots());
        return string.IsNullOrWhiteSpace(slot) || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            ? null : Path.Combine(_savePath, $"{_gameId}_{slot}.scsav");
    }

    void Save()
    {
        if (SlotFile(OnSavePrompt) is not { } file) { _io.Print("Not saved.\n"); return; }
        int[][] state = [[_items.Length, _room, _counter, _savedRoom, _light], _items, [.. _flags.Select(f => f ? 1 : 0)], _counters, _savedRooms];
        try
        {
            Directory.CreateDirectory(_savePath);
            File.WriteAllLines(file, state.Select(row => string.Join(' ', row)));
            _io.Print("Saved.\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _io.Print($"Not saved: {ex.Message}\n"); }
    }

    void Restore()
    {
        if (SlotFile(OnRestorePrompt) is not { } file) { _io.Print("Not restored.\n"); return; }
        try
        {
            var state = File.ReadAllLines(file).Select(l => l.Split(' ').Select(int.Parse).ToArray()).ToArray();
            // the whole file is checked before anything changes
            if (state.Length != 5 || state[0].Length != 5 || state[0][0] != _items.Length || state[1].Length != _items.Length
                || state[2].Length != _flags.Length || state[3].Length != _counters.Length || state[4].Length != _savedRooms.Length
                || state[0][1] < 0 || state[0][1] >= _db.Rooms.Length
                || state[1].Any(l => l < ScottDatabase.Carried))
                throw new FormatException("the file does not belong to this game");
            (_room, _counter, _savedRoom, _light) = (state[0][1], state[0][2], state[0][3], state[0][4]);
            _items = state[1];
            for (int i = 0; i < _flags.Length; i++) _flags[i] = state[2][i] != 0;
            state[3].CopyTo(_counters, 0);
            state[4].CopyTo(_savedRooms, 0);
            _viewDirty = true;
            _io.Print("Restored.\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            _io.Print($"Not restored: {ex.Message}\n");
        }
    }
}
