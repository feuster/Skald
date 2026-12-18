using Skald.CPU;
using Skald.IO;
using Skald.Memory;
using Skald.Objects;
using Skald.Text;
using Xunit;

namespace Skald.Tests;

public sealed class ExecutionLoopTests
{
    // ── Helpers ───────────────────────────────────────────────────────────

    private static (ExecutionLoop loop, MockIO io, MemoryManager mem) MakeLoop(params byte[] code) =>
        MakeLoopVersioned(version: 3, code);

    /// <summary>
    /// NOT an overload of <see cref="MakeLoop"/> on purpose (Bug #54 test
    /// authoring pitfall): a `MakeLoop(byte version, params byte[] code)`
    /// overload would silently steal EVERY existing `MakeLoop(0xNN, ...)`
    /// call site with 2+ byte arguments, since C# prefers a normal-form
    /// (non-expanded) parameter match over expanding `params byte[]` --
    /// the first opcode byte of dozens of pre-existing tests would then be
    /// misinterpreted as `version` instead of code, corrupting their story
    /// bytes. Distinct method name avoids the ambiguity entirely.
    /// </summary>
    private static (ExecutionLoop loop, MockIO io, MemoryManager mem) MakeLoopVersioned(byte version, params byte[] code)
    {
        var story = new byte[0x0400];
        story[0x00] = version;
        story[0x0E] = 0x03; story[0x0F] = 0x00;  // StaticMemBase = 0x0300
        story[0x0C] = 0x01; story[0x0D] = 0x00;  // GlobalsAddr = 0x0100
        story[0x0A] = 0x00; story[0x0B] = 0x50;  // ObjectTableAddr = 0x0050

        Array.Copy(code, 0, story, 0x0200, Math.Min(code.Length, story.Length - 0x0200));

        var mem  = MemoryManager.Load(story).Value!;
        var stk  = new ZStack();
        var io   = new MockIO();
        var text = new ZsciiEncoder(mem);
        var dict = new DictionaryParser(mem, text);
        var obj  = new ObjectTree(mem);
        var disp = new OpcodeDispatcher(mem, stk);
        var loop = new ExecutionLoop(mem, stk, disp, obj, text, dict, io, NullSoundPlayer.Instance);
        loop.PC  = 0x0200;
        return (loop, io, mem);
    }

    // ── 0OP ───────────────────────────────────────────────────────────────

    [Fact]
    public void Op_Quit_ReturnsFalse()
    {
        var (loop, _, _) = MakeLoop(0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.False(r.Value);
    }

    [Fact]
    public void Op_Nop_ThenQuit()
    {
        var (loop, _, _) = MakeLoop(0xB4, 0xBA);
        Assert.True(loop.Step().Value);
        Assert.False(loop.Step().Value);
    }

    [Fact]
    public void Op_NewLine_PrintsNewline()
    {
        var (loop, io, _) = MakeLoop(0xBB, 0xBA);
        loop.Step(); loop.Step();
        Assert.Contains("\n", io.Output);
    }

    // ── 1OP ───────────────────────────────────────────────────────────────

    [Fact]
    public void Op_Jump_SkipsToTarget()
    {
        // SHORT 1OP jump (opcode 0x0C): 0x8C, large-const 0x0003
        // PC after decode = 0x0203; jump(3) → PC += 3-2 = +1 → 0x0204
        // 0x0203 = nop, 0x0204 = quit
        var (loop, _, _) = MakeLoop(0x8C, 0x00, 0x03, 0xB4, 0xBA);
        loop.Step();  // jump
        Assert.False(loop.Step().Value);  // quit at 0x0204
    }

    [Fact]
    public void Op_Inc_IncrementsGlobal()
    {
        // storew GlobalsAddr(0x0100) 0 10  — set global 0 = 10
        // inc variable 0x10 (global 0)
        // quit
        // storew: VAR 0xE1, type=0x03 (3 large consts)
        // inc: SHORT 1OP opcode 5, small-const type → 0b10_01_0101 = 0x95
        var (loop, _, mem) = MakeLoop(
            0xE1, 0x03, 0x01, 0x00, 0x00, 0x00, 0x00, 0x0A,  // storew 0x0100 0 10
            0x95, 0x10,                                         // inc global 0
            0xBA);
        loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(11, mem.ReadWord(0x0100).OrDefault(0));
    }

    // ── 2OP arithmetic (LONG, both small const) ───────────────────────────
    // LONG form: bit7=0, bit6=0(sc), bit5=0(sc), bits4-0=opcode → opcode byte = opcode#

    [Fact]
    public void Op_Add_StoresResult()
    {
        var (loop, _, mem) = MakeLoop(0x14, 10, 32, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(42, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Sub_StoresResult()
    {
        var (loop, _, mem) = MakeLoop(0x15, 50, 8, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(42, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Mul_StoresResult()
    {
        var (loop, _, mem) = MakeLoop(0x16, 6, 7, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(42, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_And_StoresBitmask()
    {
        var (loop, _, mem) = MakeLoop(0x09, 0xFF, 0x0F, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(0x0F, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Or_StoresResult()
    {
        var (loop, _, mem) = MakeLoop(0x08, 0x0F, 0x30, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(0x3F, mem.ReadWord(0x0100).OrDefault(0));
    }

    // ── VAR opcodes ───────────────────────────────────────────────────────
    // VAR type byte: bits 7-6, 5-4, 3-2, 1-0 = types of ops 1-4
    // 01=small const, 10=variable, 11=omitted
    // 1 small const, rest omitted:  01_11_11_11 = 0x7F
    // 1 variable, rest omitted:     10_11_11_11 = 0xBF
    // 3 large consts, rest omitted: 00_00_00_11 = 0x03

    [Fact]
    public void Op_Push_Pop_RoundTrip()
    {
        // push 99 (small const), then pull to global 0
        var (loop, _, mem) = MakeLoop(
            0xE8, 0x7F, 99,       // push small const 99
            0xE9, 0x7F, 0x10,     // pull (small const 0x10 = global 0)
            0xBA);
        loop.Step(); loop.Step(); loop.Step();
        Assert.Equal(99, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Pull_V8_IsTheV5Form_NoStoreByte()
    {
        // V8 = V5 with bigger stories: "pull (variable)"; reading a V6 store byte here misaligned Inform 7 .z8 games
        var (loop, _, mem) = MakeLoopVersioned(8,
            0xE8, 0x7F, 99,       // push 99
            0xE9, 0x7F, 0x10,     // pull -> global 0 (no store byte)
            0xE8, 0x7F, 7,        // push 7: must be decoded as the next instruction
            0xE9, 0x7F, 0x11,     // pull -> global 1
            0xBA);
        for (int i = 0; i < 4; i++) Assert.True(loop.Step().IsOk);
        Assert.Equal(99, mem.ReadWord(0x0100).OrDefault(0));
        Assert.Equal(7, mem.ReadWord(0x0102).OrDefault(0));
    }

    [Fact]
    public void Op_Pull_V6_DefaultStack_ConsumesTrailingStoreByte()
    {
        // Bug #54: v6's "pull stack -> (result)" (Standard 1.1 §15) is a STORE
        // opcode with a trailing store byte, unlike v1-5's "pull (variable)"
        // where the single operand IS the destination variable and there is
        // no store byte. Before the fix, v6 always ran the v1-5 branch,
        // leaving PC one byte short of the true next instruction -- every
        // subsequent decode in the routine then read garbage. This test
        // fails at Step 3 (never reaches the quit opcode) if that
        // misalignment regresses.
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xE8, 0x7F, 77,          // push small const 77
            0xE9, 0x7F, 0x00, 0x10,  // pull stack=0 (default) -> Global 0
            0xBA);                   // quit
        Assert.True(loop.Step().IsOk); // push
        var pull = loop.Step();
        Assert.True(pull.IsOk);
        Assert.Equal(77, mem.ReadWord(0x0100).OrDefault(0));
        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value); // reached the REAL quit opcode, PC was aligned
    }

    [Fact]
    public void Op_Pull_V6_UserStack_PopsMostRecentAndDecrementsCount()
    {
        // Non-zero stack operand = a v6 user-defined stack table (Z-Machine
        // Standard 1.1 §6.9.3): a SINGLE header word holding the number of
        // SPARE (still-free) slots -- starting at the table's capacity and
        // decreasing as values are pushed -- followed by that many free
        // words, then the pushed values with the most-recently-pushed one
        // immediately after the free region (i.e. at word[spare+1]).
        //
        // Bug #58: earlier code assumed a TWO-word header (count, capacity)
        // with values starting at word2, which doesn't match the spec and
        // made every push into a freshly-zeroed table report "stack full"
        // immediately (0 used >= 0 "capacity") -- this broke ZorkZero's
        // parser for every ordinary verb. See Op_PushStack (EXT 0x18) for
        // the full writeup.
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xE9, 0x3F, 0x01, 0x80, 0x10, // pull stack=0x0180 (large const) -> Global 0
            0xBA);
        mem.WriteWord(0x0180, 3);   // spare = 3 free words remain (word1..word3)
        mem.WriteWord(0x0182, 0);   // free word 1 (unused)
        mem.WriteWord(0x0184, 0);   // free word 2 (unused)
        mem.WriteWord(0x0186, 0);   // free word 3 (unused)
        mem.WriteWord(0x0188, 22);  // word[spare+1] -- top / most recently pushed
        mem.WriteWord(0x018A, 11);  // word[spare+2] -- older value

        var pull = loop.Step();
        Assert.True(pull.IsOk);
        Assert.Equal(22, mem.ReadWord(0x0100).OrDefault(0));
        Assert.Equal(4, mem.ReadWord(0x0180).OrDefault(0));  // spare grew back to 4
        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    [Fact]
    public void Op_PushStack_V6_WithRoomRemaining_WritesValueAndBranchesTrue()
    {
        // Bug #59 (found via direct comparison against Frotz's src/common/variable.c
        // z_push_stack): the branch condition must reflect the SPARE COUNT AFTER
        // decrementing, not simply "did a write happen". With capacity 2 and one
        // free slot remaining after this push (spare 2 -> 1, still nonzero), the
        // branch must be taken.
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xBE, 0x18, 0x0F, 0x00, 0x63, 0x01, 0x50, 0xC3, // push_stack #99 #0x0150 [branch true, skip nop]
            0xB4,  // nop -- only reached if branch is (incorrectly) NOT taken
            0xBA); // quit
        mem.WriteWord(0x0150, 2); // spare = 2 (room for 2 more pushes)

        var push = loop.Step();
        Assert.True(push.IsOk);
        Assert.Equal(99, mem.ReadWord(0x0154).OrDefault(0));  // value written at word[spare]=word[2]
        Assert.Equal(1, mem.ReadWord(0x0150).OrDefault(0));   // spare decremented 2 -> 1

        // If the branch was correctly taken, the very next instruction is `quit`
        // (Value=false, game ends). If the old bug (always-true-on-write, but here
        // it would actually still be correct...) -- more importantly, if branch
        // logic regresses to "never branch"/wrong offset, this next step would hit
        // the nop instead and NOT end the game yet.
        var next = loop.Step();
        Assert.True(next.IsOk);
        Assert.False(next.Value);
    }

    [Fact]
    public void Op_PushStack_V6_UsingLastFreeSlot_WritesValueButBranchesFalse()
    {
        // Bug #59 continued: per Frotz, using the LAST remaining free slot
        // (spare 1 -> 0) still WRITES the value successfully, but the branch is
        // NOT taken (resulting spare count is 0). The previous implementation
        // always branched true whenever a write occurred, which is what let
        // ZorkZero's parser believe its scratch stacks had more headroom than
        // they actually did -- the root cause of ordinary verbs like "look"
        // failing with "[Sorry, but that sentence is too complicated.]".
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xBE, 0x18, 0x0F, 0x00, 0x2A, 0x01, 0x50, 0xC3, // push_stack #42 #0x0150 [branch true, skip nop]
            0xB4,  // nop -- reached because branch is correctly NOT taken here
            0xBA); // quit
        mem.WriteWord(0x0150, 1); // spare = 1 (this push uses the LAST free slot)

        var push = loop.Step();
        Assert.True(push.IsOk);
        Assert.Equal(42, mem.ReadWord(0x0152).OrDefault(0));  // value IS written despite branch being false
        Assert.Equal(0, mem.ReadWord(0x0150).OrDefault(0));   // spare decremented 1 -> 0

        // Branch NOT taken -> falls through to the nop (game still running).
        var afterNop = loop.Step();
        Assert.True(afterNop.IsOk);
        Assert.True(afterNop.Value); // still running -- did NOT jump straight to quit

        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    [Fact]
    public void Op_PopStack_V6_DiscardingItems_IncreasesSpareCount()
    {
        // Bug #59 continued: EXT 0x15 pop_stack discards `count` items from a v6
        // user stack by INCREASING the spare/free-slot count by that many (Frotz:
        // `size += zargs[0]`) -- freeing room back up. The previous implementation
        // SUBTRACTED count instead, consuming capacity on every discard instead of
        // freeing it -- exactly backwards, and the primary reason ZorkZero's
        // per-word parser scratch stacks filled up roughly twice as fast as the
        // original compiler intended while scanning candidate syntax rules for an
        // ordinary single-word command like "look".
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xBE, 0x15, 0x0F, 0x00, 0x03, 0x01, 0x50, // pop_stack #3 #0x0150 (discard 3 items)
            0xBA); // quit
        mem.WriteWord(0x0150, 5); // spare = 5 before discarding

        var pop = loop.Step();
        Assert.True(pop.IsOk);
        Assert.Equal(8, mem.ReadWord(0x0150).OrDefault(0)); // 5 + 3 = 8, NOT 5 - 3 = 2

        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    [Fact]
    public void Op_Pull_V6_OmittedOperand_DefaultsToGameStack()
    {
        // Bug #57: the "stack" operand can be OMITTED entirely (0 operands),
        // not just given as 0 -- "otherwise it is the game's stack" covers
        // BOTH cases. The original v6 fix (Bug #54) indexed ops[0] directly
        // and crashed with an uncaught IndexOutOfRangeException the moment a
        // real game used the zero-operand form (confirmed live on Zork
        // Zero's "dive" handler, and independently re-derived via a from-
        // scratch disassembly + Python simulation of the exact story bytes
        // -- see CLAUDE.md Bug #57).
        var (loop, _, mem) = MakeLoopVersioned(version: 6,
            0xE8, 0x7F, 55,   // push small const 55
            0xE9, 0xFF, 0x10, // pull, ZERO operands (type byte 0xFF = all 4 slots omitted), store->Global0
            0xBA);
        Assert.True(loop.Step().IsOk); // push
        var pull = loop.Step();
        Assert.True(pull.IsOk);
        Assert.Equal(55, mem.ReadWord(0x0100).OrDefault(0)); // popped the default game stack
        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value); // PC correctly aligned despite the 0-operand form
    }

    [Fact]
    public void Op_Pop_V5Plus_IsCatch_ConsumesStoreByteAndStoresFrameDepth()
    {
        // Bug #56: 0OP:9 means "pop" in v1-4 but "catch -> (result)" in v5+ --
        // the SAME class of version-conditional-opcode trap as Bug #54's
        // "pull". 0xB9 = short form, Op0 class, opcode 9. At the top level
        // (no routine entered yet) FrameDepth is 0.
        var (loop, _, mem) = MakeLoopVersioned(version: 5,
            0xB9, 0x10,  // catch -> Global 0
            0xBA);       // quit -- only reached if the store byte was consumed
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.Equal(0, mem.ReadWord(0x0100).OrDefault(99));
        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    [Fact]
    public void Op_Pop_V1To4_StillDiscardsStackTop_NoStoreByteConsumed()
    {
        // Regression guard: the v5+ "catch" fix must not affect v1-4 "pop",
        // which has NO store byte at all -- quit must be reached immediately
        // after pop, at the very next byte.
        var (loop, _, _) = MakeLoop(
            0xE8, 0x7F, 42,  // push small const 42
            0xB9,            // pop (v1-4: discard stack top, no store byte)
            0xBA);           // quit
        Assert.True(loop.Step().IsOk); // push
        var pop = loop.Step();
        Assert.True(pop.IsOk);
        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    [Fact]
    public void Op_PrintNum_OutputsNumber()
    {
        // print_num small const 42
        var (loop, io, _) = MakeLoop(0xE6, 0x7F, 42, 0xBA);
        loop.Step(); loop.Step();
        Assert.Contains("42", io.Output);
    }

    [Fact]
    public void Op_Random_InRange()
    {
        // random small const 10, store global 0
        var (loop, _, mem) = MakeLoop(0xE7, 0x7F, 10, 0x10, 0xBA);
        loop.Step(); loop.Step();
        var result = mem.ReadWord(0x0100).OrDefault(0);
        Assert.InRange(result, (ushort)1, (ushort)10);
    }

    // ── Memory ────────────────────────────────────────────────────────────

    [Fact]
    public void Op_Storew_WritesWord()
    {
        // storew 0x0150 0 42  (3 large consts)
        var (loop, _, mem) = MakeLoop(
            0xE1, 0x03,
            0x01, 0x50,  // addr = 0x0150
            0x00, 0x00,  // index = 0
            0x00, 0x2A,  // value = 42
            0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(42, mem.ReadWord(0x0150).OrDefault(0));
    }

    [Fact]
    public void Op_Storeb_WritesByte()
    {
        // storeb 0x0150 0 0x42  (3 large consts)
        var (loop, _, mem) = MakeLoop(
            0xE2, 0x03,
            0x01, 0x50,
            0x00, 0x00,
            0x00, 0x42,
            0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(0x42, mem.ReadByte(0x0150).OrDefault(0));
    }

    [Fact]
    public void Op_SetTrueColour_Decodes15BitRgb_MinusOneIsDefault()
    {
        // EXT set_true_colour (0xBE 0x0D): fg = 0x001F (pure red), bg = -1 (default)
        var (loop, io, _) = MakeLoopVersioned(5, 0xBE, 0x0D, 0x0F, 0x00, 0x1F, 0xFF, 0xFF, 0xBA);
        loop.Step();
        Assert.Equal(Skald.IO.ZColor.FromHex("#FF0000"), io.LastFg);
        Assert.Equal(Skald.IO.ZColor.Default, io.LastBg);
    }

    [Fact]
    public void Op_LogShift_Left()
    {
        // EXT log_shift: 0xBE 0x02, type=0x0F (2 large consts), 0x0001, 0x0003, store
        var (loop, _, mem) = MakeLoop(
            0xBE, 0x02, 0x0F,
            0x00, 0x01,   // number = 1
            0x00, 0x03,   // places = 3 (left shift)
            0x10,         // store global 0
            0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(8, mem.ReadWord(0x0100).OrDefault(0));  // 1 << 3 = 8
    }

    [Fact]
    public void Op_ArtShift_Right_PreservesSign()
    {
        // EXT art_shift: 0xBE 0x03, number=-8 (0xFFF8), places=-1 (0xFFFF)
        var (loop, _, mem) = MakeLoop(
            0xBE, 0x03, 0x0F,
            0xFF, 0xF8,   // number = -8 (signed)
            0xFF, 0xFF,   // places = -1 (right shift 1)
            0x10,
            0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(0xFFFC, mem.ReadWord(0x0100).OrDefault(0));  // -8 >> 1 = -4
    }

    [Fact]
    public void Op_Gestalt_ReturnsCapabilities()
    {
        // EXT gestalt (0x1D per Z-Machine Standard 1.2 proposal): selector 2 (UndoAvailable) -> 1
        var (loop, _, mem) = MakeLoop(
            0xBE, 0x1D, 0x7F, 0x02,   // gestalt selector=2 (small const)
            0x10,
            0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(1, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Div_StoresResult()
    {
        // 42 / 6 = 7
        var (loop, _, mem) = MakeLoop(0x17, 42, 6, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(7, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Mod_StoresResult()
    {
        // 43 % 6 = 1
        var (loop, _, mem) = MakeLoop(0x18, 43, 6, 0x10, 0xBA);
        loop.Step(); loop.Step();
        Assert.Equal(1, mem.ReadWord(0x0100).OrDefault(0));
    }

    [Fact]
    public void Op_Div_ByZero_ReturnsFail()
    {
        var (loop, _, _) = MakeLoop(0x17, 10, 0, 0x10, 0xBA);
        var r = loop.Step();
        Assert.False(r.IsOk);
        Assert.Contains("zero", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    // ── set_colour (Bug #34: true-colour "inherit" sentinel crashed the renderer) ────────
    // VAR-encoded 2OP set_colour: opcode byte 0xDB (0xC0 | 0x1B), type byte 0x0F
    // (2 large-const operands), so 16-bit values like 0xFFFF can be expressed.

    [Fact]
    public void Op_SetColour_InheritValue_FallsBackToDefault()
    {
        // fg=2 (black), bg=0xFFFF (-1 = "the colour it would have inherited")
        var (loop, io, _) = MakeLoop(
            0xDB, 0x0F,
            0x00, 0x02,
            0xFF, 0xFF,
            0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.Equal(ZColor.Default, io.LastBg);
    }

    [Fact]
    public void Op_SetColour_ZeroValue_FallsBackToDefault()
    {
        // fg=0 ("stays the same as it currently is")
        var (loop, io, _) = MakeLoop(
            0xDB, 0x0F,
            0x00, 0x00,
            0x00, 0x01,
            0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.Equal(ZColor.Default, io.LastFg);
    }

    [Fact]
    public void Op_SetColour_TrueColourValue_DecodesToHex()
    {
        // raw=31 (0x001F): r5=31,g5=0,b5=0 -> pure red, decodes to #FF0000
        var (loop, io, _) = MakeLoop(
            0xDB, 0x0F,
            0x00, 0x1F,
            0x00, 0x01,
            0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.Equal("#FF0000", io.LastFg.Hex);
    }

    [Fact]
    public void Op_SetColour_NamedColour_PassesThrough()
    {
        var (loop, io, _) = MakeLoop(
            0xDB, 0x0F,
            0x00, 0x03,   // fg = 3 (red)
            0x00, 0x01,
            0xBA);
        loop.Step();
        Assert.Equal((byte)3, io.LastFg.Index);
    }

    // ── set_cursor (Bug #39: negative column was passed through as a huge
    // unsigned value instead of being interpreted as signed 16-bit) ──────────

    [Fact]
    public void Op_SetCursor_NegativeColumn_PassedAsSignedValue()
    {
        // VAR-class set_cursor (0xEF = 0xC0 | 0x20 | 0x0F: VAR-class flag set,
        // opcode number 0x0F), 2 large-const operands (type byte 0x0F):
        // row=2, col=0xFFF7 (-9 as signed 16-bit).
        var (loop, io, _) = MakeLoop(
            0xEF, 0x0F,
            0x00, 0x02,
            0xFF, 0xF7,
            0xBA);
        var r = loop.Step();
        Assert.True(r.IsOk);
        Assert.Equal(2, io.LastCursorRow);
        Assert.Equal(-9, io.LastCursorCol);
    }

    [Fact]
    public void Op_SetCursor_PositiveColumn_Unaffected()
    {
        var (loop, io, _) = MakeLoop(
            0xEF, 0x0F,
            0x00, 0x01,
            0x00, 0x05,
            0xBA);
        loop.Step();
        Assert.Equal(1, io.LastCursorRow);
        Assert.Equal(5, io.LastCursorCol);
    }

    // ── draw_picture / erase_picture (Bug #40: omitted y/x defaulted to 1
    // instead of 0, so every "draw at current position" call — used for
    // every inline icon Zork Zero draws into the scrolling window 0 — was
    // wrongly treated as an explicit request for the window's absolute
    // top-left corner) ────────────────────────────────────────────────────────

    [Fact]
    public void Op_DrawPicture_OmittedYX_DefaultToZero()
    {
        // EXT draw_picture, 1 operand only (picNum), type byte 0x7F
        // (small-const, omitted, omitted, omitted).
        var (loop, io, _) = MakeLoop(0xBE, 0x05, 0x7F, 0x05, 0xBA);
        loop.Step();
        Assert.Equal(5, io.LastPicNum);
        Assert.Equal(0, io.LastPicX);
        Assert.Equal(0, io.LastPicY);
    }

    [Fact]
    public void Op_DrawPicture_ExplicitYX_PassedThrough()
    {
        // EXT draw_picture, 3 small-const operands: picNum=5, y=10, x=20.
        // Type byte 0x57 (small,small,small,omitted).
        var (loop, io, _) = MakeLoop(0xBE, 0x05, 0x57, 0x05, 0x0A, 0x14, 0xBA);
        loop.Step();
        Assert.Equal(10, io.LastPicY);
        Assert.Equal(20, io.LastPicX);
    }

    [Fact]
    public void Op_ErasePicture_OmittedYX_DefaultToZero()
    {
        // EXT erase_picture, 1 operand only (picNum).
        var (loop, io, _) = MakeLoop(0xBE, 0x07, 0x7F, 0x05, 0xBA);
        loop.Step();
        Assert.Equal(0, io.LastEraseX);
        Assert.Equal(0, io.LastEraseY);
    }

    [Fact]
    public void UnknownOpcode_WithRuntimeErrorDelegate_Continues()
    {
        // LONG 2OP opcode 0x1D is not in the dispatch table (2OP opcodes are only
        // defined up to 28/0x1C "throw" -- 0x1C used to serve this test's purpose
        // until Bug #56 implemented it for real, see CLAUDE.md).
        // Layout: 0x1D, operand1=0, operand2=0, then quit 0xBA
        var (loop, _, _) = MakeLoop(0x1D, 0x00, 0x00, 0xBA);
        var logged = new List<string>();
        loop.OnRuntimeError = msg => { logged.Add(msg); return Result.Ok(); };
        var r1 = loop.Step();   // unknown opcode — should continue
        Assert.True(r1.IsOk);
        Assert.True(r1.Value);  // not quit, just skipped
        var r2 = loop.Step();   // quit
        Assert.True(r2.IsOk);
        Assert.False(r2.Value); // @quit
        Assert.Single(logged);  // error was logged exactly once
    }

    // ── Call / Return (existing) ──────────────────────────────────────────

    [Fact]
    public void EnterRoutine_ReturnPC_IsAfterCallOpcode()
    {
        // Routine at 0x0280 (packed addr 0x0140 for v3 factor=2)
        //   byte 0: 0 locals
        //   byte 1: rtrue (0xB0)
        // Call at 0x0200:
        //   VAR call (0xE0), type=0x3F (1 large const = packed addr), store=global 0
        //   quit at 0x0205

        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;
        story[0x0C] = 0x01; story[0x0D] = 0x00;

        story[0x0280] = 0x00;   // 0 locals
        story[0x0281] = 0xB0;   // rtrue

        // type byte 0x3F = 00_11_11_11 → 1 large const operand
        story[0x0200] = 0xE0;   // VAR call
        story[0x0201] = 0x3F;   // 1 large const
        story[0x0202] = 0x01; story[0x0203] = 0x40;  // packed 0x0140 → 0x0280
        story[0x0204] = 0x10;   // store → global 0
        story[0x0205] = 0xBA;   // quit

        var mem  = MemoryManager.Load(story).Value!;
        var stk  = new ZStack();
        var io   = new MockIO();
        var text = new ZsciiEncoder(mem);
        var dict = new DictionaryParser(mem, text);
        var obj  = new ObjectTree(mem);
        var disp = new OpcodeDispatcher(mem, stk);
        var loop = new ExecutionLoop(mem, stk, disp, obj, text, dict, io, NullSoundPlayer.Instance);
        loop.PC  = 0x0200;

        var r1 = loop.Step();
        Assert.True(r1.IsOk && r1.Value);
        Assert.Equal(0x0281, loop.PC);   // inside routine (past 0-local header)

        var r2 = loop.Step();
        Assert.True(r2.IsOk && r2.Value);
        Assert.Equal(0x0205, loop.PC);   // returned to quit
        Assert.Equal(1, mem.ReadWord(0x0100).OrDefault(0));  // rtrue stored

        Assert.False(loop.Step().Value);  // quit
    }

    [Fact]
    public void Op_Throw_UnwindsPastNestedCall_ReturnsValueFromTargetFrame()
    {
        // Bug #56: @throw (2OP:28, v5+) was entirely unmapped -- any game
        // actually using catch/throw for a non-local exit would hit
        // "Unknown opcode" the moment @throw executed. This exercises the
        // full catch/throw pair's INTENDED use across two nesting levels:
        //
        //   Main  calls R1 (FrameDepth becomes 1), stores R1's "result" in Global 0.
        //   R1    calls R2 (FrameDepth becomes 2), nominally storing in Global 2.
        //         If R2 returns normally instead of throwing, R1 falls through
        //         to a "sentinel" instruction (store Global0=77, rtrue) that
        //         proves the throw was NOT correctly short-circuited.
        //   R2    executes "throw 99 1" -- unwinds back past R1's OWN call to
        //         R2 (target depth 1 = R1's frame), then performs an ordinary
        //         return of 99 AS IF R1 itself had returned it -- skipping
        //         R1's sentinel instruction entirely and resuming directly in
        //         Main, right after "call R1".
        //
        // Expected: Global 0 == 99 (thrown value, not R1's 77 sentinel), and
        // quit is reached immediately after -- proving R1's remaining code
        // never ran.
        var story = new byte[0x0400];
        story[0x00] = 5;                           // v5 (catch/throw exist)
        story[0x0E] = 0x03; story[0x0F] = 0x00;    // StaticMemBase = 0x0300
        story[0x0C] = 0x01; story[0x0D] = 0x00;    // GlobalsAddr   = 0x0100

        // Main @ 0x0200: call R1 (packed 0x00A0 = 0x0280/4) -> Global 0; quit.
        story[0x0200] = 0xE0; story[0x0201] = 0x3F;
        story[0x0202] = 0x00; story[0x0203] = 0xA0;
        story[0x0204] = 0x10;
        story[0x0205] = 0xBA;

        // R1 @ 0x0280: 0 locals; call R2 (packed 0x00B0 = 0x02C0/4) -> Global 2
        // (nominal -- never actually written if throw works); sentinel
        // (store Global0=77; rtrue) only reached on throw FAILURE.
        story[0x0280] = 0x00;
        story[0x0281] = 0xE0; story[0x0282] = 0x3F;
        story[0x0283] = 0x00; story[0x0284] = 0xB0;
        story[0x0285] = 0x12;
        story[0x0286] = 0x0D; story[0x0287] = 0x10; story[0x0288] = 77; // store Global0=77
        story[0x0289] = 0xB0;                                           // rtrue

        // R2 @ 0x02C0: 0 locals; throw 99 1 (unwind to R1's depth, return 99).
        story[0x02C0] = 0x00;
        story[0x02C1] = 0x1C; story[0x02C2] = 99; story[0x02C3] = 1;

        var mem  = MemoryManager.Load(story).Value!;
        var stk  = new ZStack();
        var io   = new MockIO();
        var text = new ZsciiEncoder(mem);
        var dict = new DictionaryParser(mem, text);
        var obj  = new ObjectTree(mem);
        var disp = new OpcodeDispatcher(mem, stk);
        var loop = new ExecutionLoop(mem, stk, disp, obj, text, dict, io, NullSoundPlayer.Instance);
        loop.PC  = 0x0200;

        Assert.True(loop.Step().Value); // Main: call R1
        Assert.Equal(0x0281, loop.PC);
        Assert.True(loop.Step().Value); // R1: call R2
        Assert.Equal(0x02C1, loop.PC);
        Assert.True(loop.Step().Value); // R2: throw 99 1

        Assert.Equal(0x0205, loop.PC);                       // resumed right after "call R1" in Main
        Assert.Equal(99, mem.ReadWord(0x0100).OrDefault(0)); // thrown value, not R1's 77 sentinel

        var quit = loop.Step();
        Assert.True(quit.IsOk);
        Assert.False(quit.Value);
    }

    // ── print_table / get_cursor (Z-Machine Standard §15) ──────────────────

    /// <summary>print_table "abcdef" width 2 height 3 at 0x0290; code at 0x0200.</summary>
    private static byte[] PrintTableStory()
    {
        var code = new byte[0x96];
        new byte[] { 0xFE, 0x17, 0x02, 0x90, 0x02, 0x03, 0xBA }.CopyTo(code, 0);   // print_table 0x0290 2 3; quit
        "abcdef"u8.ToArray().CopyTo(code, 0x90);
        return code;
    }

    [Fact]
    public void Op_PrintTable_RowsStartInTheFirstRowsColumn()
    {
        var (loop, io, _) = MakeLoopVersioned(5, PrintTableStory());
        io.Cursor = (3, 7);
        Assert.True(loop.Step().IsOk);
        Assert.Equal((5, 7), (io.LastCursorRow, io.LastCursorCol));   // rows 2 and 3 at (4,7) and (5,7)
        Assert.Equal("abcdef", io.Output.Replace("\n", ""));
    }

    [Fact]
    public void Op_PrintTable_UnknownCursor_UsesNewLines()
    {
        var (loop, io, _) = MakeLoopVersioned(5, PrintTableStory());
        Assert.True(loop.Step().IsOk);
        Assert.Equal(0, io.LastCursorRow);                              // no positioning without a known cursor
        Assert.Equal("ab\ncd\nef", io.Output);
    }

    [Fact]
    public void Op_GetCursor_V5_UsesCharacterCursor()
    {
        var (loop, io, mem) = MakeLoopVersioned(5, 0xF0, 0x3F, 0x02, 0x80, 0xBA);   // get_cursor 0x0280; quit
        io.Cursor = (4, 12);
        Assert.True(loop.Step().IsOk);
        Assert.Equal((4, 12), ((int)mem.ReadWord(0x0280).Value, (int)mem.ReadWord(0x0282).Value));
    }

    // ── Coverage gaps: encode_text, print_unicode, check_unicode, output_stream 2, read_mouse ──

    [Fact]
    public void Op_EncodeText_V5_WritesThreeWordDictionaryEntry()
    {
        // encode_text 0x0250 5 0 0x0260 ("hello"): V4+ dictionary words are 9 Z-chars = 3 words (Standard 15, encode_text)
        var (loop, _, mem) = MakeLoopVersioned(5, 0xFC, 0x00, 0x02, 0x50, 0x00, 0x05, 0x00, 0x00, 0x02, 0x60, 0xBA);
        for (var i = 0; i < 5; i++) mem.WriteByte(0x0250 + i, (byte)"hello"[i]);
        Assert.True(loop.Step().IsOk);
        var expected = new ZsciiEncoder(mem).EncodeForDictionary("hello", 9);
        Assert.Equal(3, expected.Length);
        for (var i = 0; i < 3; i++) Assert.Equal(expected[i], mem.ReadWord(0x0260 + i * 2).Value);
    }

    [Theory]
    [InlineData(0x00E4, "\u00e4")]   // ä
    [InlineData(0xD800, "?")]         // lone surrogate cannot be printed
    public void Op_PrintUnicode_PrintsCodePoint(int codePoint, string expected)
    {
        var (loop, io, _) = MakeLoopVersioned(5, 0xBE, 0x0B, 0x3F, (byte)(codePoint >> 8), (byte)codePoint, 0xBA);
        Assert.True(loop.Step().IsOk);
        Assert.Equal(expected, io.Output);
    }

    [Theory]
    [InlineData(0x0041, 3)]   // ASCII: printable and typeable
    [InlineData(0x00E4, 1)]   // printable only
    [InlineData(0xD800, 0)]   // surrogate: neither
    public void Op_CheckUnicode_StoresFlags(int codePoint, int expected)
    {
        var (loop, _, mem) = MakeLoopVersioned(5, 0xBE, 0x0C, 0x3F, (byte)(codePoint >> 8), (byte)codePoint, 0x10, 0xBA);   // -> global 0x10
        Assert.True(loop.Step().IsOk);
        Assert.Equal(expected, mem.ReadWord(0x0100).Value);
    }

    [Fact]
    public void Op_OutputStream_Transcript_TogglesFlags2Bit0()
    {
        // output_stream 2; output_stream -2
        var (loop, _, mem) = MakeLoopVersioned(5, 0xF3, 0x7F, 0x02, 0xF3, 0x3F, 0xFF, 0xFE, 0xBA);
        var toggles = new List<bool>();
        loop.OnTranscriptToggle = on => toggles.Add(on);
        Assert.True(loop.Step().IsOk);
        Assert.Equal(1, mem.ReadWord(0x10).Value & 1);
        Assert.True(loop.Step().IsOk);
        Assert.Equal(0, mem.ReadWord(0x10).Value & 1);
        Assert.Equal([true, false], toggles);
    }

    [Fact]
    public void Op_ReadMouse_V6_WritesZeros()
    {
        var (loop, _, mem) = MakeLoopVersioned(6, 0xBE, 0x16, 0x3F, 0x02, 0x70, 0xBA);   // read_mouse 0x0270
        for (var i = 0; i < 8; i += 2) mem.WriteWord(0x0270 + i, 0xFFFF);
        Assert.True(loop.Step().IsOk);
        for (var i = 0; i < 8; i += 2) Assert.Equal(0, mem.ReadWord(0x0270 + i).Value);
    }

    [Theory]
    [InlineData("$", "╲")]                                // Beyond Zork map: diagonal exit
    [InlineData("D8A", "▗▄▖")]                  // room drawn as quarter/half blocks (was "D8A" on screen)
    [InlineData(":6=-", "▐█▌┤")]
    [InlineData("?7B", "▝▀▘")]
    [InlineData("/'0", "┌─┐")]                  // Journey frame stays as before
    [InlineData("OSW", " ▌█")]                       // Beyond Zork attribute bars stay as before
    [InlineData("ab", "ab")]                                   // runes stay letters
    public void GraphicsFont_BeyondZorkMapAndJourneyFrame_MapToUnicode(string font3, string expected)
    {
        var map = typeof(ExecutionLoop).GetMethod("MapGraphicsFont", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Assert.Equal(expected, (string)map.Invoke(null, [font3])!);
    }
}
