// Skald.Hugo — MIT. Text output, windows, input, files and media.

using System.Text;
using Skald.IO;

namespace Skald.Hugo;

public sealed partial class HugoMachine
{
    readonly StringBuilder _out = new();
    TextStyle _style;
    int _column, _mainColumn, _textTo, _textToLength;
    int _windows, _windowTop = 1, _windowLeft = 1, _windowBottom, _windowRight, _windowRow = 1;
    List<int> _lastWindow = [1];
    string _parse = "";
    StreamWriter? _transcript;
    BinaryReader? _fileIn;
    BinaryWriter? _fileOut;

    /// <summary>Picture bytes (JPEG/PNG) of a <c>picture</c> statement. Unset: the game sees no graphics.</summary>
    public Action<byte[]>? OnPicture { get; set; }
    /// <summary>Sound or music: data (null = stop), repeat, volume 0..100, true for music.</summary>
    public Action<byte[]?, bool, int, bool>? OnSound { get; set; }
    /// <summary>Plays a video clip (the whole file); false if the host cannot decode it.</summary>
    public Func<byte[], bool>? OnVideo { get; set; }

    // ── text ──────────────────────────────────────────────────────────────
    static readonly Dictionary<char, string> Accents = new()
    {
        ['`'] = "aàeèiìoòuùAÀEÈIÌOÒUÙ", ['´'] = "aáeéiíoóuúAÁEÉIÍOÓUÚyýYÝ", ['\''] = "aáeéiíoóuúAÁEÉIÍOÓUÚyýYÝ",
        ['~'] = "aãnñoõAÃNÑOÕ", ['^'] = "aâeêiîoôuûAÂEÊIÎOÔUÛ", [':'] = "aäeëiïoöuüAÄEËIÏOÖUÜyÿ", [','] = "cçCÇ",
    };

    /// <summary>Prints a string of the game: resolves the backslash sequences (Book I, "More Formatting Sequences").</summary>
    void Emit(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { PrintCharacter(c); continue; }
            char n = s[++i];
            switch (n)
            {
                case 'n': NewLine(); break;
                case '_': PrintCharacter(' '); break;
                case 'B': SetStyle(_style | TextStyle.Bold); break;
                case 'b': SetStyle(_style & ~TextStyle.Bold); break;
                case 'I' or 'U': SetStyle(_style | TextStyle.Italic); break;   // no underline in the host: italics
                case 'i' or 'u': SetStyle(_style & ~TextStyle.Italic); break;
                case 'P' or 'p': break;   // proportional font
                case '<': PrintCharacter('«'); break;
                case '>': PrintCharacter('»'); break;
                case '!': PrintCharacter('¡'); break;
                case '?': PrintCharacter('¿'); break;
                case 'c': PrintCharacter('¢'); break;
                case 'L': PrintCharacter('£'); break;
                case 'Y': PrintCharacter('¥'); break;
                case 'a' or 'A' when i + 1 < s.Length && s[i + 1] is 'e' or 'E':
                    PrintCharacter(n == 'a' ? 'æ' : 'Æ'); i++; break;
                case '#' when i + 3 < s.Length && int.TryParse(s.AsSpan(i + 1, 3), out var code):
                    PrintCharacter(code); i += 3; break;
                default:
                    if (Accents.TryGetValue(n, out var map) && i + 1 < s.Length)
                    {
                        int at = map.IndexOf(s[i + 1]);
                        if (at >= 0 && at % 2 == 0) { PrintCharacter(map[at + 1]); i++; break; }
                    }
                    PrintCharacter(n);
                    break;
            }
        }
    }

    void PrintCharacter(int code)
    {
        char c = (char)code;
        if (c == '\n') { NewLine(); return; }
        if (c < 32) return;
        if (_textTo != 0) { ArraySet(_textTo + 1 + _textToLength++, c); return; }
        _out.Append(c);
        _column++;
        if (_out.Length >= 200) FlushText();
    }

    void NewLine()
    {
        if (_textTo != 0) { ArraySet(_textTo + 1 + _textToLength++, '\n'); return; }
        FlushText();
        if (_windows > 0) _io.SetCursor(++_windowRow, _windowLeft);
        else
        {
            _io.PrintLine();
            if (_mainRow > 0) _mainRow++;
        }
        _column = 0;
    }

    void FlushText()
    {
        if (_out.Length == 0) return;
        _io.Print(_out.ToString());
        _out.Clear();
    }

    void SetStyle(TextStyle style)
    {
        if (style == _style || _textTo != 0) return;
        FlushText();
        _io.SetTextStyle(_style = style);
    }

    void TextTo(int array)
    {
        if (array == 0 && _textTo != 0) ArraySet(_textTo + 1 + _textToLength, 0);
        _textTo = array & 0xFFFF;
        _textToLength = 0;
    }

    void PrintStatement()
    {
        bool newline = true, capital = false, number = false, hex = false;
        while (!Accept(TEol))
        {
            if (Accept(TSemicolon)) { newline = false; continue; }
            newline = true;
            switch (Peek())
            {
                case 0x5B:
                {
                    int length = StringLength(_pc);
                    Emit(_img.Text(_pc + 1 + _img.LengthBytes, length));
                    _pc += 1 + _img.LengthBytes + length;
                    break;
                }
                case 0x54: _pc++; Emit(_parse); break;
                case 0x60: _pc++; Emit(_img.Serial); break;
                case 0x31: _pc++; if (_column > 0) NewLine(); newline = false; break;
                case 0x35: _pc++; capital = true; break;
                case 0x34: _pc++; number = true; break;
                case 0x65: _pc++; hex = true; break;
                case 0x3B:
                {
                    _pc++;
                    int column = Math.Min(Expression(), LineLength);
                    while (_column < column) PrintCharacter(' ');
                    break;
                }
                default:
                {
                    int v = Expression();
                    string text = hex ? ((ushort)v).ToString("X") : number ? v.ToString() : WordText(v & 0xFFFF);
                    if (capital && text.Length > 0) text = char.ToUpperInvariant(text[0]) + text[1..];
                    Emit(text);
                    capital = number = hex = false;
                    break;
                }
            }
        }
        if (newline) NewLine();
        else FlushText();
    }

    void PrintTextBank()
    {
        _pc++;
        int at = _img.TextBank + (_mem[_pc] << 16 | _mem[_pc + 2] << 8 | _mem[_pc + 1]);
        _pc += 3;
        var newline = !Accept(TSemicolon);
        Accept(TEol);
        Emit(_img.Text(at + 2, Word(at)));
        if (newline) NewLine();
        else FlushText();
    }

    // ── colours and windows ───────────────────────────────────────────────
    static readonly string[] Palette =
    [
        "#000000", "#0000a0", "#00a000", "#00a0a0", "#a00000", "#a000a0", "#a05000", "#c0c0c0",
        "#606060", "#5050ff", "#50ff50", "#50ffff", "#ff5050", "#ff50ff", "#ffff50", "#ffffff",
    ];

    static ZColor HugoColor(int c) => c switch
    {
        >= 0 and < 16 => ZColor.FromHex(Palette[c]),
        18 => ZColor.FromHex(Palette[0]),      // status line
        19 => ZColor.FromHex(Palette[7]),
        _ => ZColor.Default,
    };

    ZColor _foreground = ZColor.Default, _background = ZColor.Default;

    void ColorStatement()
    {
        var a = Arguments();
        if (a.Count == 0) return;
        FlushText();
        _foreground = HugoColor(a[0]);
        if (a.Count > 1) _background = HugoColor(a[1]);
        _io.SetColor(_foreground, _background);
    }

    int LineLength => _windows > 0 && _windowRight > 0 ? _windowRight - _windowLeft + 1 : _io.ScreenWidth;

    int _lowestWindow, _mainRow;

    /// <summary>"window 0": forgets the windows drawn so far; the main text gets the whole screen again.</summary>
    void ResetWindows()
    {
        CloseWindows();
        _io.SplitWindow(_lowestWindow = 0);
    }

    void OpenWindow(List<int> args)
    {
        if (args.Count == 0) args = _lastWindow;
        _lastWindow = args;
        FlushText();
        if (_windows++ == 0) _mainColumn = _column;
        (_windowLeft, _windowTop, _windowRight, _windowBottom) = args.Count >= 4
            ? (Math.Max(1, args[0]), Math.Max(1, args[1]), args[2], args[3])
            : (1, 1, _io.ScreenWidth, args[0]);
        _windowBottom = Math.Clamp(_windowBottom, 1, Math.Max(1, _io.ScreenHeight - 2));
        _windowRight = Math.Clamp(_windowRight, _windowLeft, _io.ScreenWidth);
        // Like the reference engine, all rows down to the lowest window drawn since the last "window 0" stay put;
        // the main text runs below them.
        _io.SplitWindow(_lowestWindow = Math.Max(_lowestWindow, _windowBottom));
        _io.SetWindow(1);
        _io.SetCursor(_windowRow = _windowTop, _windowLeft);
        _column = 0;
        SetOldLineLength();
    }

    /// <summary>Before v2.3 the engine global that later became system_status holds the width of the current window.</summary>
    void SetOldLineLength()
    {
        if (_img.Version < 23) _globals[GSystemStatus] = (short)LineLength;
    }

    bool _growing;

    /// <summary>"window" without arguments (before v2.4): from the top of the screen down to the row the block reaches.</summary>
    void OpenGrowingWindow()
    {
        var last = _lastWindow;
        _lowestWindow = 0;
        OpenWindow([Math.Max(1, _io.ScreenHeight - 2)]);
        _lastWindow = last;
        _growing = true;
    }

    void CloseWindow()
    {
        FlushText();
        if (_windows == 0 || --_windows > 0) return;
        if (_growing)
        {
            _growing = false;
            _windowBottom = Math.Max(1, _column > 0 ? _windowRow : _windowRow - 1);
            _io.SplitWindow(_lowestWindow = _windowBottom);
        }
        _io.SetWindow(0);
        _column = _mainColumn;
        SetOldLineLength();
    }

    void CloseWindows()
    {
        while (_windows > 0) CloseWindow();
    }

    void Locate(List<int> at)
    {
        if (at.Count == 0) return;
        FlushText();
        int column = Math.Clamp(at[0], 1, LineLength);
        if (_windows > 0)
        {
            if (at.Count > 1) _windowRow = _windowTop + Math.Max(1, at[1]) - 1;
            _io.SetCursor(_windowRow, _windowLeft + column - 1);
            _column = column - 1;
        }
        // a row in the main window counts from below the upper window (menus); only known while nothing has scrolled since "cls"
        else if (at.Count > 1 && _mainRow > 0 && _mainRow <= _io.ScreenHeight - _lowestWindow)
        {
            _mainRow = Math.Clamp(at[1], 1, Math.Max(1, _io.ScreenHeight - _lowestWindow));
            _io.SetCursor(_lowestWindow + _mainRow, column);
            _column = column - 1;
        }
        else
            while (_column < column - 1) PrintCharacter(' ');   // otherwise the main window only moves forward
    }

    void ClearWindow()
    {
        _out.Clear();
        if (_windows == 0) { _io.EraseWindow(0); _mainRow = 1; }
        else if (_windowLeft == 1 && _windowTop == 1 && _windowRight >= _io.ScreenWidth && _windowBottom >= _lowestWindow) _io.EraseWindow(1);
        else   // a window beside or below others: only its own rectangle, so their pictures and text stay
            for (int row = _windowTop; row <= _windowBottom; row++)
            {
                _io.SetCursor(row, _windowLeft);
                _io.Print(new string(' ', _windowRight - _windowLeft + 1));
            }
        _column = 0;
        if (_windows > 0) _io.SetCursor(_windowRow = _windowTop, _windowLeft);
    }

    int DisplayValue(int property) => property switch
    {
        1 => _io.ScreenWidth,
        2 => _io.ScreenHeight,
        3 => LineLength,
        4 => _windows > 0 ? _windowBottom - _windowTop + 1 : _io.ScreenHeight,
        5 => _column + 1,
        6 => _windows > 0 ? _windowRow - _windowTop + 1 : _io.ScreenHeight,
        7 => OnPicture is null ? 0 : 1,
        9 => OnVideo is null ? 0 : 1,   // display.hasvideo
        _ => 0,
    };

    void SetTitle(int value) { }

    // ── input ─────────────────────────────────────────────────────────────
    string ReadLine()
    {
        FlushText();
        _budget = TurnBudget;
        if (_io.InputEnded) throw new HugoQuit();
        var r = _io.ReadLineAsync(255).GetAwaiter().GetResult();
        if (!r.IsOk) throw new HugoQuit();
        _column = 0;
        return r.Value!;
    }

    int ReadKey()
    {
        FlushText();
        _budget = TurnBudget;
        if (_io.InputEnded) throw new HugoQuit();
        var r = _io.ReadCharAsync(0).GetAwaiter().GetResult();
        if (!r.IsOk) throw new HugoQuit();
        return r.Value == '\n' ? 13 : r.Value;
    }

    void Pause() => _word[0] = ReadKey();

    string PromptFileName()
    {
        Emit("Filename: ");
        return ReadLine().Trim();
    }

    int SystemCall(int function)
    {
        _globals[GSystemStatus] = 0;
        switch (function)
        {
            case 21: _random = new Random(_seed ?? 1); return 1;
            case 22: _random = _seed is { } s ? new Random(s) : new Random(); return 1;
            case 31 or 32: FlushText(); Thread.Sleep(function == 31 ? 1000 : 10); return 1;
            case 41: var r = _restored; _restored = false; return r ? 1 : 0;
            case 51: _parse = DateTime.Now.ToString("MM-dd-yyyy HH:mm:ss"); return 1;
            case 61: return 0;
            case 11:   // the key that is waiting, else 0
                FlushText();
                _budget = TurnBudget;
                if (_io.InputEnded) throw new HugoQuit();
                var key = _io.ReadCharAsync(10).GetAwaiter().GetResult();
                return !key.IsOk ? 0 : key.Value == '\n' ? 13 : key.Value;
            default: _globals[GSystemStatus] = -1; return 0;
        }
    }

    // ── strings and the dictionary ────────────────────────────────────────
    string ArrayText(int array, int max)
    {
        var s = new StringBuilder();
        for (int i = 0; i < max && ArrayGet((array & 0xFFFF) + 1 + i) is var c && c != 0; i++) s.Append((char)c);
        return s.ToString();
    }

    string StringSource() => Accept(0x54) ? _parse : WordText(Expression() & 0xFFFF);

    int StringFunction()
    {
        Expect(TOpen);
        int array = Expression() & 0xFFFF;
        Expect(TComma);
        var text = StringSource();
        int max = Accept(TComma) ? Expression() : 1024;
        Expect(TClose);
        int n = Math.Clamp(text.Length, 0, Math.Max(0, max));
        for (int i = 0; i < n; i++) ArraySet(array + 1 + i, text[i]);
        ArraySet(array + 1 + n, 0);
        return n;
    }

    int DictFunction()
    {
        Expect(TOpen);
        var parse = Accept(0x54);
        int array = parse ? 0 : Expression();
        Expect(TComma);
        int max = Math.Clamp(Expression(), 0, 255);
        Expect(TClose);
        var text = parse ? _parse[..Math.Min(max, _parse.Length)] : ArrayText(array, max);
        return AddWord(text);
    }

    // ── files ─────────────────────────────────────────────────────────────
    bool OpenGameFile(string name, bool write)
    {
        CloseGameFile();
        var safe = SafeName(name);
        if (safe.Length == 0) return false;
        var path = Path.Combine(_savePath, $"{_gameId}_{safe}.hugodat");
        try
        {
            if (write) { Directory.CreateDirectory(_savePath); _fileOut = new BinaryWriter(File.Create(path)); }
            else
            {
                if (!File.Exists(path)) return false;
                _fileIn = new BinaryReader(File.OpenRead(path));
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    void CloseGameFile()
    {
        _fileOut?.Dispose();
        _fileIn?.Dispose();
        _fileOut = null;
        _fileIn = null;
    }

    void WriteValue(int v)
    {
        if (_fileOut is { } f && f.BaseStream.Length < 1 << 20) f.Write((short)v);
    }

    int ReadValue() => _fileIn is { } f && f.BaseStream.Position + 2 <= f.BaseStream.Length ? f.ReadInt16() : 0;

    bool ScriptOn()
    {
        if (_transcript is not null) return true;
        try
        {
            Directory.CreateDirectory(_savePath);
            _transcript = File.AppendText(Path.Combine(_savePath, $"{_gameId}_transcript.txt"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        _io.SetTranscript(_transcript);
        return true;
    }

    bool ScriptOff()
    {
        if (_transcript is null) return false;
        CloseTranscript();
        return true;
    }

    void CloseTranscript()
    {
        if (_transcript is null) return;
        FlushText();
        _io.SetTranscript(null);
        _transcript.Dispose();
        _transcript = null;
    }

    /// <summary>Draws a picture into a window: data and its character rectangle (1-based, inclusive).</summary>
    public Action<byte[], int, int, int, int>? OnWindowPicture { get; set; }

    /// <summary>Hugo draws into the current window.</summary>
    void ShowPicture(byte[] data)
    {
        if (_windows == 0) { OnPicture?.Invoke(data); return; }
        OnWindowPicture?.Invoke(data, _windowLeft, _windowTop, _windowRight, _windowBottom);
        _io.SetCursor(_windowRow, _windowLeft + _column);
    }

    // ── pictures, sound, music ────────────────────────────────────────────
    void Media(byte token, bool repeat, List<int> args)
    {
        if (token == 0x7A || args.Count == 0) return;   // addcontext
        if (token is 0x77 or 0x78 && args[0] == 0) { OnSound?.Invoke(null, false, 0, token == 0x78); return; }
        var names = args.Select(a => WordText(a & 0xFFFF)).ToList();
        var data = names.Count > 1 ? HugoResources.Load(_storyPath, names[0], names[1]) : HugoResources.Load(_storyPath, null, names[0]);
        _globals[GSystemStatus] = data is null ? -1 : 0;
        if (data is null) return;
        FlushText();
        if (token == 0x7B)
        {
            // the host plays what it can decode; loop, background and volume do not matter for the silent clips
            if (OnVideo?.Invoke(data) == true) return;
            _globals[GSystemStatus] = -1;
            Emit("[Video is not supported]");
            NewLine();
        }
        else if (token == 0x75) ShowPicture(data);
        else OnSound?.Invoke(data, repeat, args.Count > 2 ? Math.Clamp(args[2], 0, 100) : 100, token == 0x78);
    }
}
