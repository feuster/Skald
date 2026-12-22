// Skald.Scott — MIT. Loader for the ScottFree (TRS-80 text) database format.

using System.Text;

namespace Skald.Scott;

/// <summary>One action line: vocabulary (150*verb+noun), five conditions (code, value) and four commands.</summary>
public sealed record ScottAction(int Verb, int Noun, (int Code, int Value)[] Conditions, int[] Commands);

public sealed record ScottRoom(int[] Exits, string Description);

/// <summary>An item: shown text, the word for automatic GET/DROP (null = none) and its start location.</summary>
public sealed record ScottItem(string Text, string? AutoWord, int Location);

public sealed class ScottDatabase
{
    /// <summary>Location of carried items (the files use -1 or 255).</summary>
    public const int Carried = -1;
    const int MaxCount = 4000;

    public required ScottAction[] Actions { get; init; }
    public required string[] Verbs { get; init; }
    public required string[] Nouns { get; init; }
    public required ScottRoom[] Rooms { get; init; }
    public required string[] Messages { get; init; }
    public required ScottItem[] Items { get; init; }
    public int MaxCarry { get; init; }
    public int StartRoom { get; init; }
    public int Treasures { get; init; }
    public int WordLength { get; init; }
    public int LightTime { get; init; }
    public int TreasureRoom { get; init; }

    public static Result<ScottDatabase> Load(byte[] data)
    {
        var r = new Reader(Encoding.Latin1.GetString(data));
        try
        {
            r.Number();                                           // unknown
            int items = r.Count(), actions = r.Count(), words = r.Count(), rooms = r.Count();
            int carry = r.Number(), start = r.Number(), treasures = r.Number(), wordLength = r.Number(), light = r.Number();
            int messages = r.Count(), treasureRoom = r.Number();
            if (start < 0 || start >= rooms || treasureRoom < 0 || treasureRoom >= rooms || wordLength is < 1 or > 16)
                return Result<ScottDatabase>.Fail("Not a Scott Adams database (header out of range)");

            var actionList = new ScottAction[actions];
            for (int i = 0; i < actions; i++)
            {
                int vocab = r.Number();
                var conditions = new (int, int)[5];
                for (int c = 0; c < 5; c++) { int v = r.Number(); conditions[c] = (v % 20, v / 20); }
                int a = r.Number(), b = r.Number();
                actionList[i] = new(vocab / 150, vocab % 150, conditions, [a / 150, a % 150, b / 150, b % 150]);
            }
            var verbs = new string[words];
            var nouns = new string[words];
            for (int i = 0; i < words; i++) { verbs[i] = r.Text().ToUpperInvariant(); nouns[i] = r.Text().ToUpperInvariant(); }
            var roomList = new ScottRoom[rooms];
            for (int i = 0; i < rooms; i++)
            {
                var exits = new int[6];
                for (int e = 0; e < 6; e++) { int to = r.Number(); exits[e] = to >= 0 && to < rooms ? to : 0; }
                roomList[i] = new(exits, r.Text());
            }
            var messageList = new string[messages];
            for (int i = 0; i < messages; i++) messageList[i] = r.Text();
            var itemList = new ScottItem[items];
            for (int i = 0; i < items; i++)
            {
                var text = r.Text();
                string? word = null;
                int slash = text.IndexOf('/');
                if (slash >= 0)
                {
                    word = text[(slash + 1)..].TrimEnd('/').ToUpperInvariant();
                    text = text[..slash];
                }
                int at = r.Number();
                if (at == 255) at = Carried;
                // a room number past the last one stays: the item is "in game", but nowhere the player can go
                itemList[i] = new(text, string.IsNullOrEmpty(word) ? null : word, at >= Carried ? at : 0);
            }
            // the action comments and the version numbers that follow are not needed
            return Result<ScottDatabase>.Ok(new ScottDatabase
            {
                Actions = actionList, Verbs = verbs, Nouns = nouns, Rooms = roomList, Messages = messageList, Items = itemList,
                MaxCarry = carry, StartRoom = start, Treasures = treasures, WordLength = wordLength, LightTime = light, TreasureRoom = treasureRoom,
            });
        }
        catch (FormatException ex) { return Result<ScottDatabase>.Fail($"Damaged Scott Adams database: {ex.Message}"); }
    }

    /// <summary>Numbers and quoted strings, separated by white space. A backquote in a string stands for a quote.</summary>
    sealed class Reader(string s)
    {
        int _at;

        void Skip()
        {
            while (_at < s.Length && (char.IsWhiteSpace(s[_at]) || s[_at] == '\0')) _at++;
            if (_at >= s.Length) throw new FormatException("unexpected end of file");
        }

        public int Number()
        {
            Skip();
            int start = _at;
            if (s[_at] == '-') _at++;
            while (_at < s.Length && char.IsAsciiDigit(s[_at])) _at++;
            return int.TryParse(s.AsSpan(start, _at - start), out var v) ? v : throw new FormatException($"number expected at position {start}");
        }

        /// <summary>The header gives the last index of each list.</summary>
        public int Count()
        {
            int last = Number();
            return last >= 0 && last < MaxCount ? last + 1 : throw new FormatException($"count {last} out of range");
        }

        public string Text()
        {
            Skip();
            if (s[_at] != '"') throw new FormatException($"text expected at position {_at}");
            int end = s.IndexOf('"', _at + 1);
            if (end < 0) throw new FormatException("unterminated text");
            var text = s[(_at + 1)..end].Replace("\r", "").Replace('`', '"');
            _at = end + 1;
            return text;
        }
    }
}
