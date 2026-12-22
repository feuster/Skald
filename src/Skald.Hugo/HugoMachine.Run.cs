// Skald.Hugo — MIT. Code execution: statements and expressions (token values: The Hugo Book, chapter 15 and appendix H).

namespace Skald.Hugo;

public sealed partial class HugoMachine
{
    // tokens
    const byte TOpen = 0x01, TClose = 0x02, TDot = 0x03, TEquals = 0x05, TMinus = 0x06, TPlus = 0x07, TStar = 0x08,
        TSlash = 0x09, TPipe = 0x0A, TSemicolon = 0x0B, TBrace = 0x0C, TEndBrace = 0x0D, TLeft = 0x0E, TRight = 0x0F,
        TPound = 0x10, TTilde = 0x11, TGreaterEq = 0x12, TLessEq = 0x13, TNotEq = 0x14, TAmp = 0x15, TGreater = 0x16,
        TLess = 0x17, TIf = 0x18, TComma = 0x19, TElse = 0x1A, TElseIf = 0x1B, TWhile = 0x1C, TDo = 0x1D,
        TSelect = 0x1E, TCase = 0x1F, TFor = 0x20, TReturn = 0x21, TBreak = 0x22, TAnd = 0x23, TOr = 0x24,
        TJump = 0x25, TRun = 0x26, TIs = 0x27, TNot = 0x28, TEol = 0x4C, TRoutine = 0x48;

    const int MaxDepth = 250, TurnBudget = 20_000_000;

    int _pc, _depth, _budget = TurnBudget;
    int[] _locals = new int[16];

    enum Block { Condition, Loop, DoLoop, Window, File }
    readonly record struct Frame(Block Kind, int Start, int End);

    byte Peek(int offset = 0) => _mem[_pc + offset];

    void Expect(byte token)
    {
        if (Peek() != token) throw new HugoError($"damaged code at ${_pc:X6} (expected ${token:X2}, found ${Peek():X2})");
        _pc++;
    }

    bool Accept(byte token)
    {
        if (Peek() != token) return false;
        _pc++;
        return true;
    }

    int Fetch()
    {
        int v = Word(_pc);
        _pc += 2;
        return v;
    }

    int Align(int address) => (address + _img.Scale - 1) / _img.Scale * _img.Scale;

    /// <summary>Runs the routine at a byte address and returns its value.</summary>
    int Call(int address, params ReadOnlySpan<int> arguments)
    {
        if (address <= 0 || address >= _img.ObjectTable) return 0;
        if (++_depth > MaxDepth || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new HugoError("routines call each other too deeply");
        int pc = _pc;
        var locals = _locals;
        _locals = new int[16];
        for (int i = 0; i < arguments.Length && i < 16; i++) _locals[i] = arguments[i];
        _pc = address;
        try { return Run(); }
        catch (HugoError e) when (Environment.GetEnvironmentVariable("HUGO_TRACE") is not null) { Console.Error.WriteLine($"  in ${address:X6} at ${_pc:X6}: {e.Message}"); throw; }
        finally
        {
            _pc = pc;
            _locals = locals;
            _depth--;
        }
    }

    int Run()
    {
        var blocks = new List<Frame>();
        var matched = false;            // the last if/elseif/case took its branch
        bool headers = false, answered = false;   // complex property: usage headers seen / one of them applied
        Frame? lastDo = null;

        void Leave(Frame f)
        {
            if (f.Kind == Block.Window) CloseWindow();
            if (f.Kind == Block.File) CloseGameFile();
        }

        while (true)
        {
            if (--_budget < 0) throw new HugoError("the game runs in an endless loop");
            int start = _pc;
            byte t = Peek();
            switch (t)
            {
                case 0x00 or TBrace or TEol or 0x76: _pc++; break;   // padding, label
                case 0x49: _pc += 3 + Peek(2); break;                // debugger data: 45, length, name
                case TEndBrace:
                    _pc++;
                    if (blocks.Count > 0)
                    {
                        var f = blocks[^1];
                        blocks.RemoveAt(blocks.Count - 1);
                        if (f.Kind == Block.Condition) matched = true;
                        if (f.Kind == Block.DoLoop) lastDo = f;
                        Leave(f);
                    }
                    else if (Peek() != TReturn) return 1;            // end of a routine assigned at run time
                    break;
                case TIf or TElseIf or TCase or TElse:
                {
                    _pc++;
                    int end = _pc + Word(_pc);
                    _pc += 2;
                    if (t == TIf) matched = false;
                    else if (matched) { _pc = end; break; }
                    if (t == TElse || Condition()) blocks.Add(new(Block.Condition, start, end));
                    else { _pc = end; matched = false; }
                    break;
                }
                case TSelect: _pc++; matched = false; break;
                case TWhile or TFor:
                {
                    _pc++;
                    int skip = Fetch();
                    if (t == TWhile && skip == 0)   // the "while" after a do block
                    {
                        if (Condition() && lastDo is { } d) { blocks.Add(d); _pc = d.Start; }
                        break;
                    }
                    int end = start + 1 + skip;
                    if (Condition()) blocks.Add(new(Block.Loop, start, end));
                    else _pc = end;
                    break;
                }
                case TDo:
                {
                    _pc++;
                    int end = _pc + Word(_pc);
                    _pc = Align(_pc + 2);
                    blocks.Add(new(Block.DoLoop, _pc, end));
                    break;
                }
                case TBreak:
                {
                    _pc++;
                    while (blocks.Count > 0)
                    {
                        var f = blocks[^1];
                        blocks.RemoveAt(blocks.Count - 1);
                        Leave(f);
                        if (f.Kind is Block.Loop or Block.DoLoop) { _pc = f.End; break; }
                    }
                    matched = false;
                    break;
                }
                case TReturn:
                {
                    _pc++;
                    int value = Peek() == TEol ? 0 : Expression();
                    while (blocks.Count > 0) { Leave(blocks[^1]); blocks.RemoveAt(blocks.Count - 1); }
                    return headers && !answered ? 0 : value;
                }
                case TJump:
                {
                    _pc++;
                    int target = Word(_pc) * _img.Scale;
                    while (blocks.Count > 0 && (target < blocks[^1].Start || target >= blocks[^1].End))
                    {
                        Leave(blocks[^1]);
                        blocks.RemoveAt(blocks.Count - 1);
                    }
                    _pc = target;
                    break;
                }
                case TRun: _pc++; Postfix().Get(); break;
                case 0x33: _pc++; PrintStatement(); break;
                case 0x36: _pc++; Accept(0x3B); TextTo(Expression()); break;
                case 0x38 or 0x74: _pc++; ColorStatement(); break;
                case 0x39: _pc++; Move(Expression(), 0); break;
                case 0x3A:
                {
                    _pc++;
                    int o = Expression();
                    Accept(0x3B);
                    Move(o, Expression());
                    break;
                }
                case 0x47: PrintTextBank(); break;
                case 0x50:
                {
                    _pc++;
                    var args = _img.Version < 23 ? [] : Arguments();   // before v2.3 just the token, then the block
                    if (args.Count == 0 && _img.Version < 24) { OpenGrowingWindow(); blocks.Add(new(Block.Window, start, _img.ObjectTable)); }
                    else if (args.Count == 1 && args[0] == 0) ResetWindows();
                    else { OpenWindow(args); blocks.Add(new(Block.Window, start, _img.ObjectTable)); }
                    break;
                }
                case 0x53: _pc++; Locate(Arguments()); break;
                case 0x57: _pc++; Pause(); break;
                case 0x58: _pc++; RunEvents(); break;
                case 0x5E: throw new HugoQuit();
                case 0x5F: _pc++; InputStatement(); break;
                case 0x61: _pc++; ClearWindow(); break;
                case 0x6A: _pc++; foreach (var c in Arguments()) PrintCharacter(c); break;
                case 0x6F or 0x70:
                {
                    _pc++;
                    int skip = _pc;
                    _pc += 2;
                    var name = WordText(Expression());
                    Accept(TEol);
                    if (OpenGameFile(name, write: t == 0x6F)) blocks.Add(new(Block.File, start, _img.ObjectTable));
                    else SkipBlock(skip);
                    break;
                }
                case 0x71: _pc++; foreach (var v in Arguments()) WriteValue(v); break;
                case 0x75 or 0x77 or 0x78 or 0x7A or 0x7B:
                {
                    _pc++;
                    var repeat = Accept(0x79);
                    Media(t, repeat, Arguments());
                    break;
                }
                default:
                    Statement(blocks, start, ref headers, ref answered);
                    break;
            }
        }
    }

    /// <summary>Skips a block that is not run (a file that cannot be opened) up to its closing brace.</summary>
    void SkipBlock(int skipOperand)
    {
        for (int depth = 0; _pc < _img.ObjectTable; )
        {
            byte t = Peek();
            _pc += t switch
            {
                0x45 or 0x43 or 0x44 => 2,
                0x46 or 0x48 or 0x4A or 0x4B or 0x59 => 3,
                0x47 => 4,
                0x5B => 1 + _img.LengthBytes + StringLength(_pc),
                TIf or TElse or TElseIf or TWhile or TDo or TCase or TFor or TJump => 3,
                _ => 1,
            };
            if (t is TIf or TElse or TElseIf or TCase or TFor or TDo || t == TWhile && Word(_pc - 2) != 0) depth++;
            if (t == TEndBrace && depth-- == 0) return;
        }
        _pc = skipOperand + Word(skipOperand);
    }

    /// <summary>Length of the string whose token is at <paramref name="at"/>.</summary>
    int StringLength(int at) => _img.LengthBytes == 2 ? Word(at + 1) : _mem[at + 1];

    bool Condition()
    {
        var v = Peek() == TEol || Expression() != 0;
        Accept(TEol);
        return v;
    }

    List<int> Arguments()
    {
        var args = new List<int>();
        while (Peek() != TEol)
        {
            args.Add(Expression());
            if (!Accept(TComma)) break;
        }
        Accept(TEol);
        return args;
    }

    /// <summary>A statement that begins with a value: assignment, call, or the usage header of a before/after block.</summary>
    void Statement(List<Frame> blocks, int start, ref bool headers, ref bool answered)
    {
        if (Peek() is TPlus or TMinus && Peek(1) == Peek())   // ++x, --x on its own
        {
            Unary();
            return;
        }
        var target = Postfix(statement: true);
        switch (Peek())
        {
            case TEquals:
                _pc++;
                if (Peek() == TEol && target.Kind == RefKind.Property)   // obj.prop = { ...a new routine... }
                {
                    _pc++;
                    int operand = _pc, routine = Align(_pc + 2);
                    _pc = operand + Word(operand);
                    if (PropertyEntry(target.A, target.B) is { } e) { e.Mark(routine: true); e.Set(0, routine / _img.Scale); }
                    return;
                }
                target.Set(Expression());
                // a list fills the following elements of an array or a property
                for (int n = 1; Accept(TComma); n++)
                    (target.Kind == RefKind.Element ? target with { A = target.A + n } : target with { C = target.C + n }).Set(Expression());
                break;
            case TIs:
            {
                _pc++;
                int obj = target.Get();
                do
                {
                    var on = !Accept(TNot);
                    SetAttribute(obj, Postfix(statement: true).Get(), on);
                }
                while (Accept(TComma));
                break;
            }
            case TRoutine or TJump when IsUsageHeader():
            {
                int value = target.Get(), count = 0;
                var verb = false;
                while (Accept(TRoutine))
                {
                    count++;
                    verb |= Fetch() == (_globals[GVerbRoutine] & 0xFFFF);
                    Accept(TComma);
                }
                Expect(TJump);
                int next = Word(_pc) * _img.Scale;
                _pc += 2;
                headers = true;
                if (value == _globals[GSelf] && (count == 0 || verb)) { answered = true; blocks.Add(new(Block.Condition, start, next)); }
                else _pc = next;
                break;
            }
            default:
                if (_pc == start) throw new HugoError($"unknown instruction ${Peek():X2} at ${_pc:X6}");
                break;
        }
    }

    /// <summary>"value verbroutine... jump": a usage header of before/after. A routine call that simply follows
    /// another call (no end-of-line between them) has arguments or no jump.</summary>
    bool IsUsageHeader()
    {
        int at = _pc;
        while (_mem[at] == TRoutine) at += _mem[at + 3] == TComma ? 4 : 3;
        return _mem[at] == TJump;
    }

    // ── expressions ───────────────────────────────────────────────────────
    enum RefKind { Value, Variable, Element, Property, Word }

    readonly record struct Ref(HugoMachine M, RefKind Kind, int A, int B = 0, int C = 1, bool Borrow = false)
    {
        public int Get() => Kind switch
        {
            RefKind.Variable => A >= 240 ? M._locals[A - 240] : M._globals[A],
            RefKind.Element  => M.ArrayGet(A),
            RefKind.Property => M.GetProperty(A, B, C, Borrow),
            RefKind.Word     => M.InputWord(A),
            _                => A,
        };

        public void Set(int v)
        {
            v = (short)v;
            switch (Kind)
            {
                case RefKind.Variable: if (A >= 240) M._locals[A - 240] = v; else M._globals[A] = v; break;
                case RefKind.Element:  M.ArraySet(A, v); break;
                case RefKind.Property: M.SetProperty(A, B, C, v); break;
                case RefKind.Word:     M.SetInputWord(A, v); break;
            }
        }
    }

    Ref Value(int v) => new(this, RefKind.Value, (short)v);

    int Expression()
    {
        int left = Negation();
        while (Peek() is TAnd or TOr)
        {
            var and = _mem[_pc++] == TAnd;
            int right = Negation();
            left = (and ? left != 0 && right != 0 : left != 0 || right != 0) ? 1 : 0;
        }
        return left;
    }

    int Negation() => Accept(TNot) ? (Negation() == 0 ? 1 : 0) : Comparison();

    int Comparison()
    {
        int left = Bits();
        while (true)
        {
            byte t = Peek();
            if (t == 0x56 || t == TNot && Peek(1) == 0x56)   // [not] in
            {
                _pc += t == TNot ? 2 : 1;
                int parent = Bits();
                left = (Parent(left) == parent) == (t != TNot) ? 1 : 0;
                continue;
            }
            if (t is not (TEquals or TNotEq or TGreater or TLess or TGreaterEq or TLessEq)) return left;
            _pc++;
            int right = Bits();
            left = (t switch
            {
                TEquals => left == right, TNotEq => left != right, TGreater => left > right,
                TLess => left < right, TGreaterEq => left >= right, _ => left <= right,
            }) ? 1 : 0;
        }
    }

    int Bits()
    {
        int left = Sum();
        while (Peek() is TAmp or TPipe)
        {
            var and = _mem[_pc++] == TAmp;
            int right = Sum();
            left = (short)(and ? left & right : left | right);
        }
        return left;
    }

    int Sum()
    {
        int left = Product();
        while (Peek() is TPlus or TMinus)
        {
            var plus = _mem[_pc++] == TPlus;
            int right = Product();
            left = (short)(plus ? left + right : left - right);
        }
        return left;
    }

    int Product()
    {
        int left = Unary();
        while (Peek() is TStar or TSlash)
        {
            var times = _mem[_pc++] == TStar;
            int right = Unary();
            left = (short)(times ? left * right : right == 0 ? 0 : left / right);
        }
        return left;
    }

    int Unary()
    {
        switch (Peek())
        {
            case TMinus when Peek(1) != TMinus: _pc++; return (short)-Unary();
            case TTilde: _pc++; return (short)~Unary();
            case TPlus or TMinus when Peek(1) == Peek():   // ++x, --x
            {
                int step = _mem[_pc] == TPlus ? 1 : -1;
                _pc += 2;
                var r = Postfix();
                r.Set(r.Get() + step);
                return r.Get();
            }
            case TAmp:
            {
                _pc++;
                if (Accept(TRoutine)) return (short)Fetch();
                var r = Postfix();
                return r.Kind == RefKind.Property && PropertyEntry(r.A, r.B) is { IsRoutine: true } e ? (short)e.Word(0) : 0;
            }
            default: return Postfix().Get();
        }
    }

    /// <summary>A value with its property accesses and suffixes (++, +=, is).</summary>
    Ref Postfix(bool statement = false)
    {
        var r = Primary();
        while (Accept(TDot))
        {
            var borrow = Accept(TDot);
            int obj = r.Get();
            if (Accept(TPound)) { r = Value(PropertyLength(obj, Primary().Get())); continue; }
            int property = Primary().Get();
            int element = Accept(TPound) ? Unary() : 1;
            r = new(this, RefKind.Property, obj, property, element, borrow);
        }
        byte t = Peek(), u = Peek(1);
        if (t is TPlus or TMinus && u == t)   // x++, x--
        {
            _pc += 2;
            int old = r.Get();
            r.Set(old + (t == TPlus ? 1 : -1));
            return Value(old);
        }
        if (t is TPlus or TMinus or TStar or TSlash or TAmp or TPipe && u == TEquals)
        {
            _pc += 2;
            int a = r.Get(), b = Expression();
            r.Set(t switch
            {
                TPlus => a + b, TMinus => a - b, TStar => a * b, TSlash => b == 0 ? 0 : a / b,
                TAmp => a & b, _ => a | b,
            });
            return Value(r.Get());
        }
        if (t == TIs && !statement)
        {
            _pc++;
            var wanted = !Accept(TNot);
            return Value(HasAttribute(r.Get(), Primary().Get()) == wanted ? 1 : 0);
        }
        return r;
    }

    int Parenthesized()
    {
        Expect(TOpen);
        int v = Expression();
        Expect(TClose);
        return v;
    }

    int[] CallArguments()
    {
        if (!Accept(TOpen)) return [];
        var args = new List<int>();
        while (!Accept(TClose))
        {
            args.Add(Expression());
            if (!Accept(TComma)) { Expect(TClose); break; }
        }
        return [.. args];
    }

    Ref Primary()
    {
        byte t = _mem[_pc++];
        switch (t)
        {
            case TOpen:
            {
                int v = Expression();
                Expect(TClose);
                return Value(v);
            }
            case 0x45:
            {
                int n = _mem[_pc++];
                return new(this, RefKind.Variable, n);
            }
            case 0x43 or 0x44: return Value(_mem[_pc++]);
            case 0x46 or 0x4A or 0x4B: return Value(Fetch());
            case 0x29: return Value(1);
            case 0x2A: return Value(0);
            case TRoutine:
            {
                int address = Fetch() * _img.Scale;
                return Value(Call(address, CallArguments()));
            }
            case 0x5A:   // call <value>(...)
            {
                int address = (Unary() & 0xFFFF) * _img.Scale;
                return Value(Call(address, CallArguments()));
            }
            case 0x59:
            {
                int array = Fetch();
                if (!Accept(TLeft)) return Value(array);
                if (Accept(TRight)) return Value(ArrayGet(array));   // length
                int i = Expression();
                Expect(TRight);
                return new(this, RefKind.Element, array + 1 + i);
            }
            case 0x69:   // array <value>[...]
            {
                if (Peek() == 0x59) return Primary();
                int array = Primary().Get() & 0xFFFF;
                if (!Accept(TLeft)) return Value(array);
                if (Accept(TRight)) return Value(ArrayGet(array));
                int i = Expression();
                Expect(TRight);
                return new(this, RefKind.Element, array + 1 + i);
            }
            case 0x52:
            {
                Expect(TLeft);
                if (Accept(TRight)) return Value(_globals[GWords]);
                int i = Expression();
                Expect(TRight);
                return new(this, RefKind.Word, i);
            }
            case 0x51:
            {
                int n = Parenthesized();
                return Value(n > 0 ? _random.Next(1, n + 1) : 0);
            }
            case 0x3C: return Value(Parent(Parenthesized()));
            case 0x3D or 0x41: return Value(Sibling(Parenthesized()));
            case 0x3E or 0x40: return Value(Child(Parenthesized()));
            case 0x3F: return Value(Youngest(Parenthesized()));
            case 0x42: return Value(Elder(Parenthesized()));
            case 0x55: return Value(Children(Parenthesized()).Count());
            case 0x68: return Value(StringFunction());
            case 0x6C: return Value(DictFunction());
            case 0x4D: return Value(SystemCall(Peek() == TOpen ? Parenthesized() : Primary().Get()));
            case 0x54 or 0x60: return Value(0);
            case 0x5C: return Value(Save() ? 1 : 0);
            case 0x5D: return Value(Restore() ? 1 : 0);
            case 0x62: return Value(ScriptOn() ? 1 : 0);
            case 0x63: return Value(ScriptOff() ? 1 : 0);
            case 0x64: return Value(RestartInGame() ? 1 : 0);
            case 0x6B: return Value(Undo() ? 1 : 0);
            case 0x6D or 0x6E or 0x73: return Value(0);   // command recording and playback: not supported
            case 0x72: return Value(ReadValue());
            default:
                _pc--;
                throw new HugoError($"unknown value ${t:X2} at ${_pc:X6}");
        }
    }

    bool RestartInGame()
    {
        ResetState();
        _restored = true;
        if (_img.Init != 0) Call(_img.Init);
        return true;
    }
}
