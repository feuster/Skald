// Skald.Hugo — MIT. The engine's part of parsing and the game loop (The Hugo Book, "The Parser", "The Game Loop").

namespace Skald.Hugo;

public sealed partial class HugoMachine
{
    enum SlotKind { Words, Object, XObject, Held, NotHeld, Multi, MultiHeld, MultiNotHeld, Anything, Number, Parent, Attribute, Word, Text, Specific, Routine }

    sealed record Slot(SlotKind Kind, int Value = 0, int[]? Words = null)
    {
        public bool IsMulti => Kind is SlotKind.Multi or SlotKind.MultiHeld or SlotKind.MultiNotHeld;
    }

    sealed record GrammarLine(List<Slot> Slots, int Routine);
    sealed record Verb(bool Extra, List<int> Words, int DynamicObject, List<GrammarLine> Lines);

    /// <summary>A parse error: number for ParseError, the offending words for parse$.</summary>
    sealed class Complaint(int number, string text = "", int obj = 0) : Exception
    {
        public int Number => number;
        public string Text => text;
        public int Object => obj;
    }

    /// <summary>The command cannot go on, and everything is said already.</summary>
    sealed class Abandon : Exception;

    readonly int[] _word = new int[MaxWords + 2];
    readonly List<(int Type, int First, int Second)> _special = [];
    List<Verb>? _verbs;
    List<string> _pending = [];      // words of the input line that still wait (several commands on one line)
    string _quoted = "";

    void LoadSpecialWords()
    {
        _special.Clear();
        int count = _img.Word(_img.Special), at = _img.Special + 2;
        for (int i = 0; i < count && at + 5 <= _mem.Length; i++, at += 5)
            _special.Add((_mem[at], Word(at + 1), Word(at + 3)));
    }

    int InputWord(int i) => i >= 0 && i < _word.Length ? _word[i] : 0;
    void SetInputWord(int i, int v) { if (i >= 0 && i < _word.Length) _word[i] = v & 0xFFFF; }

    List<Verb> Grammar()
    {
        if (_verbs is not null) return _verbs;
        _verbs = [];
        int at = 0x40;
        while (at < _img.ObjectTable && _mem[at] is 0x2C or 0x2D)
        {
            var extra = _mem[at] == 0x2D;
            int n = _mem[at + 1], dynamic = 0;
            at += 2;
            var words = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int w = Word(at);
                at += 2;
                if (w == 0xFFFF) { dynamic = Word(at + 1); at += 3; }   // verb word is <object>.noun
                else words.Add(w);
            }
            var lines = new List<GrammarLine>();
            while (at < _img.ObjectTable && _mem[at] == TStar)
            {
                int end = at + 1 + _mem[at + 1];
                if (end <= at + 2 || end > _img.ObjectTable) throw new HugoError("damaged grammar table");
                lines.Add(new(Slots(at + 2, end - 3), Word(end - 2)));
                at = end;
            }
            if (at < _img.ObjectTable && _mem[at] == 0xFF) at++;
            _verbs.Add(new(extra, words, dynamic, lines));
        }
        return _verbs;
    }

    List<Slot> Slots(int at, int end)
    {
        var slots = new List<Slot>();
        while (at < end)
        {
            byte t = _mem[at++];
            switch (t)
            {
                case 0x46:
                {
                    var words = new List<int> { Word(at) };
                    at += 2;
                    while (at < end && _mem[at] == TSlash) { words.Add(Word(at + 2)); at += 4; }
                    slots.Add(new(SlotKind.Words, Words: [.. words]));
                    break;
                }
                case 0x66: slots.Add(new(SlotKind.Object)); break;
                case 0x67: slots.Add(new(SlotKind.XObject)); break;
                case 0x2E: slots.Add(new(SlotKind.Held)); break;
                case 0x2F: slots.Add(new(SlotKind.Multi)); break;
                case 0x30: slots.Add(new(SlotKind.MultiHeld)); break;
                case 0x32: slots.Add(new(SlotKind.Anything)); break;
                case 0x34: slots.Add(new(SlotKind.Number)); break;
                case 0x3C: slots.Add(new(SlotKind.Parent)); break;
                case 0x4E: slots.Add(new(SlotKind.NotHeld)); break;
                case 0x4F: slots.Add(new(SlotKind.MultiNotHeld)); break;
                case 0x52: slots.Add(new(SlotKind.Word)); break;
                case 0x68: slots.Add(new(SlotKind.Text)); break;
                case 0x4A: slots.Add(new(SlotKind.Specific, Word(at))); at += 2; break;
                case 0x44: slots.Add(new(SlotKind.Attribute, _mem[at++])); break;
                case TOpen:
                {
                    var routine = _mem[at] == TRoutine;
                    slots.Add(new(routine ? SlotKind.Routine : SlotKind.Specific, Word(at + 1)));
                    at += 4;
                    break;
                }
                default: throw new HugoError($"unknown grammar token ${t:X2}");
            }
        }
        return slots;
    }

    // ── the game loop ─────────────────────────────────────────────────────
    void RunMain()
    {
        if (_img.Main != 0) Call(_img.Main);
        CheckEnd();
    }

    bool _ending;   // inside EndGame

    /// <returns>Whether the game had ended and went on: the turn that ended it is over then.</returns>
    bool CheckEnd()
    {
        var ended = false;
        for (int i = 0; i < 4 && _globals[GEndFlag] != 0; i++)
        {
            int flag = _globals[GEndFlag];
            _globals[GEndFlag] = 0;
            _pending = [];
            _restored = false;
            _ending = true;
            var again = _img.EndGame != 0 && Call(_img.EndGame, flag) != 0;
            _ending = false;
            if (!again) throw new HugoQuit();
            ended = true;
            // an undone or restored game goes on where it was; only a restarted one begins with Main
            if (!_restored) { RestartInGame(); if (_img.Main != 0) Call(_img.Main); }
            _restored = false;
        }
        return ended;
    }

    public int Turns { get; private set; }

    void Turn()
    {
        _budget = TurnBudget;
        if (_pending.Count == 0) PromptForCommand();
        if (_pending.Count == 0) return;
        Turns++;
        RememberTurn();
        try
        {
            var (ran, extra) = Command();
            CloseWindows();
            if (!CheckEnd() && ran && !extra) RunMain();
        }
        catch (Complaint c)
        {
            _pending = [];
            Report(c);
        }
        catch (Abandon) { _pending = []; }
        catch (NewCommand) { }   // the answer to a question was a new command
        CloseWindows();
    }

    void PromptForCommand()
    {
        SetStyle(IO.TextStyle.Roman);
        if (_column > 0) NewLine();
        NewLine();   // a blank line before each prompt, as the Hugo engine does
        Emit(WordText(_globals[GPrompt] & 0xFFFF));
        _pending = Split(ReadLine());
        if (_pending.Count == 0) Report(new Complaint(0));
    }

    /// <summary>Words of an input line; "" separates commands, "\"" stands for the quoted text.</summary>
    List<string> Split(string line)
    {
        var words = new List<string>();
        var punctuation = _special.Where(s => s.Type == 3).SelectMany(s => WordText(s.First)).ToHashSet();
        _quoted = "";
        var current = new System.Text.StringBuilder();
        void End()
        {
            if (current.Length > 0) words.Add(current.ToString());
            current.Clear();
        }
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                End();
                int close = line.IndexOf('"', i + 1);
                _quoted = line[(i + 1)..(close < 0 ? line.Length : close)];
                words.Add("\"");
                i = close < 0 ? line.Length : close;
            }
            else if (char.IsWhiteSpace(c) || c is '!' or '?') End();
            else if (c == '.') { End(); words.Add(""); }
            else if (c == ',') { End(); words.Add(_wordAddress.ContainsKey("~and") ? "~and" : ","); }
            else if (punctuation.Contains(c)) { End(); words.Add(c.ToString()); }
            else current.Append(char.ToLowerInvariant(c));
        }
        End();
        words = Specials(words);
        while (words.Count > 0 && words[0].Length == 0) words.RemoveAt(0);
        if (words.Count > MaxWords) words.RemoveRange(MaxWords, words.Count - MaxWords);
        return words;
    }

    List<string> Specials(List<string> words)
    {
        foreach (var (type, first, second) in _special)
        {
            string a = WordText(first), b = WordText(second);
            if (a.Length == 0) continue;
            if (type == 1) words.RemoveAll(w => w == a);
            else if (type == 0) { for (int i = 0; i < words.Count; i++) if (words[i] == a) words[i] = b; }
            else if (type == 2)
                for (int i = 0; i + 1 < words.Count; i++)
                    if (words[i] == a && words[i + 1] == b) { words[i] = a + b; words.RemoveAt(i + 1); }
        }
        return words;
    }

    /// <summary>Fills word[] from the pending words, lets the game's Parse routine change it, returns the first command.</summary>
    List<int> PrepareWords()
    {
        Array.Clear(_word, 1, _word.Length - 1);
        for (int i = 0; i < _pending.Count; i++)
        {
            var w = _pending[i];
            if (w.Length == 0 || w == "\"") continue;
            if (_wordAddress.TryGetValue(w, out var address)) _word[i + 1] = address;
            else if (Number(w) is { } n) _word[i + 1] = AddWord(n.ToString());
            else { _parse = w; throw new Complaint(1, w); }
        }
        _globals[GWords] = _pending.Count;
        _parse = _quoted;
        var quotedAt = _pending.IndexOf("\"");
        if (_img.Parse != 0) Call(_img.Parse);

        // the game may have rewritten word[] and words
        int count = Math.Clamp(_globals[GWords], 0, MaxWords);
        var words = new List<string>();
        for (int i = 1; i <= count; i++) words.Add(i - 1 == quotedAt && _word[i] == 0 ? "\"" : WordText(_word[i]));
        _pending = Specials(words);
        while (_pending.Count > 0 && _pending[0].Length == 0) _pending.RemoveAt(0);

        int end = _pending.IndexOf("");
        var command = new List<int>();
        foreach (var w in end < 0 ? _pending : _pending.GetRange(0, end))
            command.Add(w == "\"" ? -1 : _wordAddress.GetValueOrDefault(w));
        _pending = end < 0 ? [] : _pending.GetRange(end + 1, _pending.Count - end - 1);
        while (_pending.Count > 0 && _pending[0].Length == 0) _pending.RemoveAt(0);

        // word[] shows the current command to the game
        Array.Clear(_word, 1, _word.Length - 1);
        for (int i = 0; i < command.Count && i < MaxWords; i++) _word[i + 1] = Math.Max(0, command[i]);
        for (int i = 0; i < _pending.Count && command.Count + 1 + i < MaxWords; i++)
            _word[command.Count + 2 + i] = _wordAddress.GetValueOrDefault(_pending[i]);
        _globals[GWords] = Math.Min(MaxWords, command.Count + (_pending.Count > 0 ? _pending.Count + 1 : 0));
        return command;
    }

    static int? Number(string w)
    {
        if (int.TryParse(w, out var n) && n is >= -32768 and <= 32767) return n;
        var parts = w.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m) && h is >= 0 and < 24 && m is >= 0 and < 60
            ? h * 60 + m : null;
    }

    bool IsVerbWord(Verb v, int word) =>
        v.DynamicObject != 0 ? ObjectWords(v.DynamicObject, PNoun).Contains(word) : v.Words.Contains(word);

    /// <summary>Executes the next command. Returns whether it ran and whether its verb was an xverb.</summary>
    (bool Ran, bool Extra) Command()
    {
        var command = PrepareWords();
        if (command.Count == 0) return (false, false);
        if (_img.FindObject != 0) Call(_img.FindObject, 0, 0);
        _globals[GActor] = _globals[GPlayer];

        int verbAt = 0, character = 0;
        var verbs = Grammar().Where(v => IsVerbWord(v, command[0])).ToList();
        if (verbs.Count == 0)   // "Bob, get the ball": the command is for a character
        {
            for (int i = 0; i < command.Count; i++)
                if (Grammar().Any(v => IsVerbWord(v, command[i]))) { verbAt = i; break; }
            var name = command.Take(verbAt == 0 ? command.Count : verbAt).Where(w => WordText(w) != "~and").ToList();
            if (name.Count == 0 || !AllObjectWords(name)) throw new Complaint(2, WordText(command[0]));
            character = Choose(name, new Slot(SlotKind.Object), _globals[GLocation]);
            if (verbAt == 0)   // nothing but a name: the game answers that too ("Bob is listening.")
            {
                _globals[GVerbRoutine] = _globals[GXObject] = 0;
                _globals[GActor] = character;
                _globals[GObject] = (short)character;
                return (SpeakTo(character), false);
            }
            verbs = Grammar().Where(v => IsVerbWord(v, command[verbAt])).ToList();
        }
        var rest = command.GetRange(verbAt + 1, command.Count - verbAt - 1);
        var verbText = WordText(command[verbAt]);

        (Verb Verb, GrammarLine Line, List<List<int>> Phrases)? fallback = null;
        foreach (var verb in verbs)
        {
            // "unlock <object>" comes before "unlock <object> with <held>": a line that swallows "with" into a name waits
            var prepositions = verb.Lines.SelectMany(l => l.Slots).Where(s => s.Kind == SlotKind.Words).SelectMany(s => s.Words!).ToHashSet();
            foreach (var line in verb.Lines)
            {
                if (Match(line, rest, verbText) is not { } phrases) continue;
                if (line.Slots.Zip(phrases).Any(p => p.First.Kind is not (SlotKind.Words or SlotKind.Word) && p.Second.Any(prepositions.Contains)))
                {
                    fallback ??= (verb, line, phrases);
                    continue;
                }
                return (Execute(verb, line, phrases, character, verbText), verb.Extra);
            }
        }
        if (fallback is { } f) return (Execute(f.Verb, f.Line, f.Phrases, character, verbText), f.Verb.Extra);
        var unknown = rest.FirstOrDefault(w => w > 0 && !AllObjectWords([w]));
        throw new Complaint(rest.Count == 0 ? 13 : 6, unknown > 0 ? WordText(unknown) : verbText);
    }

    /// <summary>Splits the words after the verb over the slots of a grammar line; null if they do not fit.</summary>
    List<List<int>>? Match(GrammarLine line, List<int> words, string verbText)
    {
        var phrases = new List<List<int>>();
        int at = 0;
        var firstObject = true;
        for (int s = 0; s < line.Slots.Count; s++)
        {
            var slot = line.Slots[s];
            if (at >= words.Count) return null;
            switch (slot.Kind)
            {
                case SlotKind.Words:
                    if (!slot.Words!.Contains(words[at])) return null;
                    phrases.Add([words[at++]]);
                    break;
                case SlotKind.Number:
                    if (words[at] <= 0 || Number(WordText(words[at])) is null) return null;
                    phrases.Add([words[at++]]);
                    break;
                case SlotKind.Text:
                    if (words[at] != -1) return null;
                    phrases.Add([words[at++]]);
                    break;
                case SlotKind.Word:
                    phrases.Add([words[at++]]);
                    break;
                default:
                {
                    var stop = s + 1 < line.Slots.Count && line.Slots[s + 1].Kind == SlotKind.Words ? line.Slots[s + 1].Words : null;
                    var phrase = new List<int>();
                    while (at < words.Count && words[at] > 0 && !(phrase.Count > 0 && stop?.Contains(words[at]) == true))
                        phrase.Add(words[at++]);
                    if (phrase.Count == 0 || stop?.Contains(phrase[0]) == true) return null;
                    // a word no object has: in the first object the line does not fit, later ones are "not seen" (reference engine)
                    if (firstObject && phrase.Any(w => !WordText(w).StartsWith('~') && !AllObjectWords([w]))) return null;
                    firstObject = false;
                    // "all" in a single-object slot ends the search at once, whatever follows in the line (reference engine)
                    if (!slot.IsMulti && phrase.Any(w => WordText(w) == "~all")) throw new Complaint(3, verbText);
                    phrases.Add(phrase);
                    break;
                }
            }
        }
        return at == words.Count ? phrases : null;
    }

    IEnumerable<int> ObjectWords(int o, int property)
    {
        if (PropertyEntry(o, property) is not { } e) yield break;
        if (e.IsRoutine) { yield return RunPropertyRoutine(o, e, false) & 0xFFFF; yield break; }
        for (int i = 0; i < e.Length; i++) yield return e.Word(i);
    }

    bool Names(int o, List<int> words)
    {
        var mine = ObjectWords(o, PNoun).Concat(ObjectWords(o, PAdjective)).ToHashSet();
        return words.All(mine.Contains);
    }

    bool AllObjectWords(List<int> words)
    {
        for (int o = 1; o < _img.ObjectCount; o++) if (Names(o, words)) return true;
        return false;
    }

    int Available(int o, int location)
    {
        if (_img.FindObject != 0) return Call(_img.FindObject, o, location);
        for (int p = o, n = 0; p != 0 && n <= _img.ObjectCount; p = Parent(p), n++)
            if (location == 0 || p == location || p == _globals[GPlayer]) return 1;
        return 0;
    }

    bool Held(int o) => Parent(o) == _globals[GPlayer];

    bool Fits(int o, Slot slot) => slot.Kind switch
    {
        SlotKind.Held or SlotKind.MultiHeld => Held(o),
        SlotKind.NotHeld or SlotKind.MultiNotHeld => !Held(o),
        SlotKind.Attribute => HasAttribute(o, slot.Value),
        SlotKind.Specific => o == slot.Value,
        _ => true,
    };

    string Phrase(List<int> words) => string.Join(' ', words.Select(WordText));

    /// <summary>The one object the words mean, asking the player when several fit.</summary>
    int Choose(List<int> words, Slot slot, int domain)
    {
        var named = Enumerable.Range(1, _img.ObjectCount - 1).Where(o => Names(o, words)).ToList();
        if (named.Count == 0) throw new Complaint(5, Phrase(words));
        var found = slot.Kind == SlotKind.Anything ? named.Where(o => Available(o, 0) != 0).ToList() : named.Where(o => Available(o, domain) != 0).ToList();
        if (found.Count == 0) throw new Complaint(slot.Kind == SlotKind.Parent ? 14 : 11, Phrase(words), named[0]);

        // prefer what the grammar asks for, then objects for which the last word is a noun
        if (found.Where(o => Fits(o, slot)).ToList() is { Count: > 0 } fitting) found = fitting;
        if (found.Where(o => ObjectWords(o, PNoun).Contains(words[^1])).ToList() is { Count: > 0 } nouns) found = nouns;
        if (found.Count == 1) return found[0];

        // identical objects need no question
        string Signature(int o) => string.Join(' ', ObjectWords(o, PAdjective).Concat(ObjectWords(o, PNoun)).Order());
        if (found.Select(Signature).Distinct().Count() == 1) return found[0];

        _parse = Phrase(words);
        if (_img.ParseError == 0 || Call(_img.ParseError, 8, 0) == 0)
        {
            Emit($"Which {_parse} do you mean, ");
            for (int i = 0; i < found.Count; i++)
            {
                if (i > 0) Emit(i == found.Count - 1 ? " or " : ", ");
                if (PropertyEntry(found[i], PArticle) is not null) Emit("the ");
                Emit(WordText(PropertyEntry(found[i], PName)?.Word(0) ?? 0));
            }
            Emit("?");
            NewLine();
        }
        Emit(WordText(_globals[GPrompt] & 0xFFFF));
        var answer = Split(ReadLine());
        var more = answer.Select(w => _wordAddress.GetValueOrDefault(w)).ToList();
        if (answer.Count > 0 && more.All(w => w > 0) && found.Where(o => Names(o, more)).ToList() is { Count: 1 } one) return one[0];
        _pending = answer;   // not an answer: a new command
        throw new NewCommand();
    }

    sealed class NewCommand : Exception;

    /// <summary>Everything inside <paramref name="parent"/>, parents first; the player's belongings are not part of a place.</summary>
    IEnumerable<int> Contents(int parent, int depth = 0) =>
        depth > 32 ? [] : Children(parent).SelectMany(c => (c == _globals[GPlayer] ? [] : Contents(c, depth + 1)).Prepend(c));

    /// <summary>The objects of a multi slot: lists with "and", "all" and "except".</summary>
    List<int> ChooseMany(List<int> words, Slot slot, int domain, string verbText)
    {
        var result = new List<int>();
        var excluding = false;
        var part = new List<int>();
        void Add()
        {
            if (part.Count == 0) return;
            var text = WordText(part[0]);
            List<int> objects;
            if (text is "~all" or "~any")
            {
                // "all held" is what is carried directly; else everything inside (things on a table too), FindObject decides
                var candidates = slot.Kind == SlotKind.MultiHeld ? Children(_globals[GPlayer])
                    : _img.FindObject != 0 ? Contents(domain) : Children(domain);
                objects = [];
                foreach (var o in candidates)   // what lies in or on a listed object goes with it and is left out
                    if (o != _globals[GPlayer] && !objects.Contains(Parent(o)) && !(slot.Kind == SlotKind.Multi && Held(o)) && Fits(o, slot) && Available(o, domain) == 1)
                        objects.Add(o);
            }
            else objects = [Choose(part, slot, domain)];
            if (excluding) result.RemoveAll(objects.Contains);
            else result.AddRange(objects.Where(o => !result.Contains(o)));
            part = [];
        }
        foreach (var w in words)
        {
            var text = WordText(w);
            if (text == "~and") Add();
            else if (text == "~except") { Add(); excluding = true; }
            else
            {
                if (part.Count == 1 && WordText(part[0]) is "~all" or "~any") Add();
                part.Add(w);
            }
        }
        Add();
        if (result.Count == 0) throw new Complaint(9, verbText);
        return result;
    }

    bool SpeakTo(int character) => _img.SpeakTo != 0 && Call(_img.SpeakTo, character) != 0;

    /// <returns>Whether an action succeeded: only then does a turn pass (Main runs).</returns>
    bool Execute(Verb verb, GrammarLine line, List<List<int>> phrases, int character, string verbText)
    {
        _parse = _quoted;
        _globals[GVerbRoutine] = (short)line.Routine;
        _globals[GObject] = _globals[GXObject] = 0;
        var objects = new List<int>();
        int queueFlag = 0;

        // "... from <parent>": the parent limits where the other objects are looked for, so it comes first
        int domain = _globals[GLocation];
        var parentAt = line.Slots.FindIndex(s => s.Kind == SlotKind.Parent);
        if (parentAt >= 0)
        {
            domain = Choose(phrases[parentAt], line.Slots[parentAt], domain);
            _globals[GXObject] = domain;
        }

        // a later object that does not exist is reported before the first one is looked at ("put all in ghost")
        var objectPhrases = line.Slots.Zip(phrases).Where(p => p.First.Kind is not (SlotKind.Words or SlotKind.Word or SlotKind.Text or SlotKind.Number)).Skip(1);
        foreach (var (slot, words) in objectPhrases)
            if (!slot.IsMulti && words.All(w => !WordText(w).StartsWith('~')) && !AllObjectWords(words)) throw new Complaint(5, Phrase(words));

        var first = true;
        for (int i = 0; i < line.Slots.Count; i++)
        {
            var slot = line.Slots[i];
            var words = phrases[i];
            if (slot.Kind is SlotKind.Words or SlotKind.Word or SlotKind.Parent or SlotKind.Text) continue;
            if (slot.Kind == SlotKind.Number)
            {
                int n = Number(WordText(words[0])) ?? 0;
                if (first) { objects.Add(n); _globals[GObject] = n; }
                else _globals[GXObject] = n;
                first = false;
                queueFlag = -1;
                continue;
            }
            var chosen = slot.IsMulti ? ChooseMany(words, slot, domain, verbText) : null;
            if (chosen is null)
            {
                if (words.Any(w => WordText(w) is "~and" or "~all")) throw new Complaint(3, verbText);
                chosen = [Choose(words, slot, domain)];
            }
            foreach (var o in chosen)
            {
                if (Fits(o, slot) && slot.Kind != SlotKind.Routine) continue;
                if (slot.Kind == SlotKind.Routine)
                {
                    if (Call((slot.Value & 0xFFFF) * _img.Scale, o) == 0) throw new Abandon();
                    continue;
                }
                var name = WordText(PropertyEntry(o, PName)?.Word(0) ?? 0);
                throw new Complaint(slot.Kind is SlotKind.Held or SlotKind.MultiHeld ? 15 : 12, name, o);
            }
            if (first && slot.Kind != SlotKind.XObject) { objects = chosen; _globals[GObject] = chosen[0]; first = false; }
            else _globals[GXObject] = chosen[0];
        }

        int xobject = _globals[GXObject];
        if (character != 0)
        {
            _globals[GActor] = character;
            _globals[GObject] = objects.Count > 0 ? objects[0] : 0;
            return SpeakTo(character);
        }
        if (objects.Count <= 1) return Perform(line.Routine, objects.Count == 0 ? 0 : objects[0], xobject, queueFlag, verb.Extra);
        var any = false;
        for (int i = 0; i < objects.Count && _globals[GEndFlag] == 0; i++)
        {
            if (_img.Perform == 0)   // before v2.5 the engine names each object; later the game's Perform routine does
            {
                Emit(PropertyEntry(objects[i], PName) is { } name ? WordText(name.Word(0)) : "");
                Emit(":  ");
            }
            any |= Perform(line.Routine, objects[i], xobject, i + 1, verb.Extra);
        }
        return any;
    }

    bool Perform(int routine, int obj, int xobject, int queue, bool extra)
    {
        _globals[GObject] = (short)obj;
        _globals[GXObject] = (short)xobject;
        _globals[GVerbRoutine] = (short)routine;
        int result;
        if (_img.Perform != 0) result = Call(_img.Perform, (short)routine, obj, xobject, queue, extra ? 1 : 0);
        else
        {
            var handled = queue >= 0 && new[] { _globals[GPlayer], _globals[GLocation], xobject, obj }
                .Any(o => o > 0 && PropertyEntry(o, PBefore) is not null && GetProperty(o, PBefore) != 0);
            result = handled ? 1 : Call(routine * _img.Scale);
        }
        if (result == 0) _pending = [];   // a failed action ends the rest of the line
        return result != 0;
    }

    // ── events ────────────────────────────────────────────────────────────
    void RunEvents()
    {
        int count = _img.Word(_img.EventTable);
        for (int i = 0; i < count; i++)
        {
            int at = _img.EventTable + 2 + 4 * i, obj = Word(at), routine = Word(at + 2);
            if (obj != 0 && !InEventScope(obj)) continue;
            int self = _globals[GSelf];
            _globals[GSelf] = (short)obj;
            try { Call(routine * _img.Scale); }
            finally { _globals[GSelf] = self; }
        }
    }

    bool InEventScope(int obj)
    {
        int room = _globals[GPlayer];
        for (int n = 0; Parent(room) != 0 && n <= _img.ObjectCount; n++) room = Parent(room);
        for (int p = obj, n = 0; p != 0 && n <= _img.ObjectCount; p = Parent(p), n++)
            if (p == room || p == _globals[GLocation]) return true;
        // activated daemons and fuses have no parent, only in_scope = player: the game's FindObject knows that
        return obj == _globals[GLocation] || (_img.FindObject != 0 && Call(_img.FindObject, obj, _globals[GLocation]) != 0);
    }

    void InputStatement()
    {
        var words = Split(ReadLine());
        Array.Clear(_word, 1, _word.Length - 1);
        for (int i = 0; i < words.Count; i++)
        {
            if (words[i] == "\"") continue;
            if (_wordAddress.TryGetValue(words[i], out var a)) _word[i + 1] = a;
            else if (Number(words[i]) is { } n) _word[i + 1] = AddWord(n.ToString());
            else _parse = words[i];
        }
        _globals[GWords] = words.Count;
        if (_quoted.Length > 0) _parse = _quoted;
    }

    // ── parser errors ─────────────────────────────────────────────────────
    static readonly string[] Errors =
    [
        "What?", "You can't use the word \"{0}\".", "Better start with a verb.", "You can't {0} multiple objects.",
        "Can't do that.", "You haven't seen any \"{0}\", nor are you likely to in the near future even if such a thing exists.",
        "That doesn't make any sense.", "You can't use multiple objects like that.", "Which {0} do you mean?",
        "Nothing to {0}.", "You haven't seen anything like that.", "You don't see that.", "You can't do that with the {0}.",
        "You'll have to be a little more specific.", "You don't see that there.", "You don't have that.",
        "You'll have to make a mistake first.", "You can only correct one word at a time.",
    ];

    void Report(Complaint c)
    {
        _parse = c.Text;
        if (_img.ParseError != 0 && Call(_img.ParseError, c.Number, c.Object) != 0) return;
        Emit(string.Format(Errors[Math.Clamp(c.Number, 0, Errors.Length - 1)], c.Text));
        NewLine();
    }
}
