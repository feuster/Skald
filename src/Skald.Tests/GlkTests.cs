using Skald.Glulx;
using Xunit;
using static Skald.Tests.GlulxImg;

namespace Skald.Tests;

/// <summary>Glk layer (GlkHost) on MockIO: programs are assembled with the test assembler and call Glk through the glk opcode.</summary>
public sealed class GlkTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "skald-glk-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static GOp C(int v) => GOp.C(v);
    static GOp R(int i) => GOp.Ram((uint)(4 * i));
    const uint Buf = 0x500;   // scratch RAM for buffers and structures

    /// <summary>glk opcode: pushes the arguments last first, stores the result in <paramref name="store"/>.</summary>
    static byte[] Glk(uint sel, GOp store, params GOp[] args) =>
        [.. args.Reverse().SelectMany(a => Op(0x40, a, GOp.Sp)), .. Op(0x130, C((int)sel), C(args.Length), store)];

    static byte[] Glk(uint sel) => Glk(sel, GOp.Discard);

    static byte[] Quit() => Glk(0x01);

    (GlulxVm Vm, GlkHost Host, MockIO Io) Run(GlulxImg img, MockIO? io = null)
    {
        io ??= new MockIO();
        var host = new GlkHost(io, _dir);
        var vm = new GlulxVm(img.Finish(), host);
        vm.Run();
        host.Flush();
        return (vm, host, io);
    }

    static GlulxImg Prog(params byte[][] code) => new GlulxImg().Start([Op(0x149, C(2), C(0)), .. code, Quit()]);

    static uint Word(GlulxVm vm, uint addr) => vm.ReadWord(addr);
    static uint Ram(GlulxVm vm, int i) => vm.ReadWord(GlulxImg.RamStart + 4 * (uint)i);
    static string Text(GlulxVm vm, uint addr, int n) => string.Concat(Enumerable.Range(0, n).Select(i => (char)vm.ReadByte(addr + (uint)i)));

    // ---- windows, output --------------------------------------------------------------------------------------

    [Fact]
    public void BufferWindow_PrintsText_AndGridWindowBecomesTheUpperWindow()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(1)),                         // main window
            Glk(0x23, R(1), R(0), C(0x12), C(1), C(4), C(2)),                      // grid above it, fixed size 1
            Glk(0x2F, GOp.Discard, R(1)), Glk(0x82, GOp.Discard, C(0x300)),        // set_window(grid), put_string
            Glk(0x2F, GOp.Discard, R(0)), Glk(0x82, GOp.Discard, C(0x310)),
            Glk(0x25, R(2), R(1), C((int)Buf), C((int)Buf + 4)))                   // get_size(grid)
            .Put(0x300, E0("Room")).Put(0x310, E0("Hello\nworld"));
        var (vm, _, io) = Run(img);
        Assert.Equal(1, io.SplitLines);
        Assert.Contains(io.ScreenRows, r => r.Row == 1 && string.Concat(r.Runs.Select(x => x.Text)).StartsWith("Room"));
        Assert.Contains("Hello", io.Output);
        Assert.Contains("world", io.Output);
        Assert.Equal(80u, Word(vm, Buf));
        Assert.Equal(1u, Word(vm, Buf + 4));
    }

    [Fact]
    public void Windows_TreeQueries_AndClose()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(7)),
            Glk(0x23, R(1), R(0), C(0x13), C(3), C(4), C(8)),                      // grid below, fixed 3 rows
            Glk(0x28, R(2), R(1)),                                                 // type
            Glk(0x29, R(3), R(1)),                                                 // parent (the pair)
            Glk(0x21, R(4), R(0)),                                                 // rock
            Glk(0x22, R(5)),                                                       // root
            Glk(0x30, R(6), R(1)),                                                 // sibling
            Glk(0x24, GOp.Discard, R(1), C(0)),                                    // close the grid
            Glk(0x22, R(7)));                                                      // root again
        var (vm, _, _) = Run(img);
        Assert.Equal(4u, Ram(vm, 2));
        Assert.NotEqual(0u, Ram(vm, 3));
        Assert.Equal(7u, Ram(vm, 4));
        Assert.Equal(Ram(vm, 3), Ram(vm, 5));            // the pair is the root
        Assert.Equal(Ram(vm, 0), Ram(vm, 6));            // sibling of the grid = the main window
        Assert.Equal(Ram(vm, 0), Ram(vm, 7));            // after closing, the main window is the root again
    }

    [Fact]
    public void GraphicsWindow_IsNotOffered()
    {
        var (vm, _, _) = Run(Prog(Glk(0x23, R(0), C(0), C(0), C(0), C(5), C(0)), Glk(0x04, R(1), C(6), C(0)), Glk(0x04, R(2), C(15), C(0))));
        Assert.Equal(0u, Ram(vm, 0));
        Assert.Equal(0u, Ram(vm, 1));      // gestalt graphics
        Assert.Equal(1u, Ram(vm, 2));      // gestalt unicode
    }

    [Fact]
    public void Unicode_PutCharUni_IsPrinted()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0x128, GOp.Discard, C(0x263A)), Glk(0x80, GOp.Discard, C('x')));
        var (_, _, io) = Run(img);
        Assert.StartsWith("☺x", io.Output);
    }

    [Fact]
    public void Unicode_CaseMapping_UsesFullMappingAndClipsToTheBuffer()
    {
        var img = Prog(
            Op(0x40, C(0xDF), GOp.Ram(0x100)), Op(0x40, C('a'), GOp.Ram(0x104)),   // "ßa" at RAM+0x100: the upper case of ß is "SS"
            Op(0x40, C(0xDF), GOp.Ram(0x140)), Op(0x40, C('a'), GOp.Ram(0x144)),
            Op(0x40, C('A'), GOp.Ram(0x180)), Op(0x40, C('B'), GOp.Ram(0x184)),
            Glk(0x121, R(0), C((int)GlulxImg.RamStart + 0x100), C(8), C(2)),
            Glk(0x121, R(1), C((int)GlulxImg.RamStart + 0x140), C(2), C(2)),
            Glk(0x120, R(2), C((int)GlulxImg.RamStart + 0x180), C(2), C(2)));
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 3, 2, 2 }, new[] { Ram(vm, 0), Ram(vm, 1), Ram(vm, 2) });
        Assert.Equal(new uint[] { 'S', 'S', 'A' }, Enumerable.Range(0, 3).Select(i => vm.ReadWord(GlulxImg.RamStart + 0x100 + 4 * (uint)i)).ToArray());
        Assert.Equal(new uint[] { 'S', 'S' }, Enumerable.Range(0, 2).Select(i => vm.ReadWord(GlulxImg.RamStart + 0x140 + 4 * (uint)i)).ToArray());
        Assert.Equal(new uint[] { 'a', 'b' }, Enumerable.Range(0, 2).Select(i => vm.ReadWord(GlulxImg.RamStart + 0x180 + 4 * (uint)i)).ToArray());
    }

    // ---- input ------------------------------------------------------------------------------------------------

    [Fact]
    public void LineInput_FillsTheBuffer_AndReturnsALineEvent()
    {
        var io = new MockIO();
        io.EnqueueLine("look");
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0xD0, GOp.Discard, R(0), C((int)Buf), C(32), C(0)),
            Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)));
        var (vm, _, _) = Run(img, io);
        Assert.Equal(3u, Word(vm, Buf + 0x40));                                    // evtype_LineInput
        Assert.Equal(Ram(vm, 0), Word(vm, Buf + 0x44));
        Assert.Equal(4u, Word(vm, Buf + 0x48));
        Assert.Equal("look", Text(vm, Buf, 4));
    }

    [Fact]
    public void LineInput_EventWrittenToTheStack_WhenTheReferenceIsMinusOne()
    {
        var io = new MockIO();
        io.EnqueueLine("hi");
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0xD0, GOp.Discard, R(0), C((int)Buf), C(32), C(0)),
            Glk(0xC0, GOp.Discard, C(-1)),
            Op(0x40, GOp.Sp, R(1)), Op(0x40, GOp.Sp, R(2)), Op(0x40, GOp.Sp, R(3)), Op(0x40, GOp.Sp, R(4)));
        var (vm, _, _) = Run(img, io);
        // the last field is pushed last, so it is popped first: value2, value1, window, type
        Assert.Equal(new uint[] { 0, 2, Ram(vm, 0), 3 }, new[] { Ram(vm, 1), Ram(vm, 2), Ram(vm, 3), Ram(vm, 4) });
    }

    [Fact]
    public void LineInput_Unicode_StoresWords()
    {
        var io = new MockIO();
        io.EnqueueLine("é☺");
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0x141, GOp.Discard, R(0), C((int)Buf), C(8), C(0)),
            Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)));
        var (vm, _, _) = Run(img, io);
        Assert.Equal(2u, Word(vm, Buf + 0x48));
        Assert.Equal(0xE9u, Word(vm, Buf));
        Assert.Equal(0x263Au, Word(vm, Buf + 4));
    }

    [Fact]
    public void CharInput_ReturnsCharactersAndSpecialKeys()
    {
        var io = new MockIO();
        io.EnqueueChar('x');
        io.EnqueueChar('\n');
        io.EnqueueChar((char)129);
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0xD2, GOp.Discard, R(0)), Glk(0xC0, GOp.Discard, C((int)Buf)), Op(0x40, GOp.Mem(Buf + 8), R(1)),
            Glk(0xD2, GOp.Discard, R(0)), Glk(0xC0, GOp.Discard, C((int)Buf)), Op(0x40, GOp.Mem(Buf + 8), R(2)),
            Glk(0xD2, GOp.Discard, R(0)), Glk(0xC0, GOp.Discard, C((int)Buf)), Op(0x40, GOp.Mem(Buf + 8), R(3)),
            Op(0x40, GOp.Mem(Buf), R(4)));
        var (vm, _, _) = Run(img, io);
        Assert.Equal(new uint[] { 'x', 0xFFFFFFFA, 0xFFFFFFFC, 2 }, new[] { Ram(vm, 1), Ram(vm, 2), Ram(vm, 3), Ram(vm, 4) });   // return and up keys, evtype_CharInput
    }

    [Fact]
    public void Select_WithoutAnyRequest_EndsTheProgram_AndInputEndedStopsLineInput()
    {
        var (vm, host, _) = Run(Prog(Glk(0xC0, GOp.Discard, C((int)Buf))));
        Assert.True(vm.Halted);
        Assert.False(host.EndedByInput);

        var io = new MockIO { EndWhenInputEmpty = true };
        var img = Prog(Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0xD0, GOp.Discard, R(0), C((int)Buf), C(8), C(0)), Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)));
        (_, host, _) = Run(img, io);
        Assert.True(host.EndedByInput);
    }

    [Fact]
    public void Timer_DeliversEventsWithoutInput_AndPollSeesNothingBeforeTheTime()
    {
        var img = Prog(Glk(0xD6, GOp.Discard, C(20)), Glk(0xC1, GOp.Discard, C((int)Buf)), Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)), Glk(0xD6, GOp.Discard, C(0)));
        var (vm, _, _) = Run(img);
        Assert.Equal(0u, Word(vm, Buf));                // poll right after setting the timer: nothing yet
        Assert.Equal(1u, Word(vm, Buf + 0x40));         // evtype_Timer
    }

    // ---- streams and files ------------------------------------------------------------------------------------

    [Fact]
    public void MemoryStream_WriteCountsEverything_ResultStructGoesToTheStackLastFieldTopmost()
    {
        var img = Prog(
            Glk(0x43, R(0), C((int)Buf), C(4), C(1), C(0)),                        // 4 byte buffer, write
            Glk(0x47, GOp.Discard, R(0)), Glk(0x82, GOp.Discard, C(0x300)), Glk(0x47, GOp.Discard, C(0)),
            Glk(0x44, GOp.Discard, R(0), C(-1)),                                   // stream_close with the result on the stack
            Op(0x40, GOp.Sp, R(1)), Op(0x40, GOp.Sp, R(2)))
            .Put(0x300, E0("abcdef"));
        var (vm, _, _) = Run(img);
        Assert.Equal("abcd", Text(vm, Buf, 4));
        Assert.Equal(0u, vm.ReadByte(Buf + 4));
        Assert.Equal(6u, Ram(vm, 1));                   // writecount: topmost
        Assert.Equal(0u, Ram(vm, 2));                   // readcount
    }

    [Fact]
    public void MemoryStream_ReadingLinesAndChars()
    {
        var img = Prog(
            Op(0x42, C('a'), GOp.Mem(Buf)), Op(0x42, C('b'), GOp.Mem(Buf + 1)), Op(0x42, C(10), GOp.Mem(Buf + 2)), Op(0x42, C('c'), GOp.Mem(Buf + 3)),
            Glk(0x43, R(0), C((int)Buf), C(4), C(2), C(0)),                        // read
            Glk(0x91, R(1), R(0), C((int)Buf + 0x20), C(16)),                      // get_line_stream: "ab\n"
            Glk(0x90, R(2), R(0)), Glk(0x90, R(3), R(0)),                          // 'c', then end of stream
            Glk(0x46, R(4), R(0)));
        var (vm, _, _) = Run(img);
        Assert.Equal(3u, Ram(vm, 1));
        Assert.Equal((uint)'c', Ram(vm, 2));
        Assert.Equal(0xFFFFFFFFu, Ram(vm, 3));
        Assert.Equal(4u, Ram(vm, 4));
        Assert.Equal(0u, vm.ReadByte(Buf + 0x23));      // terminated
    }

    [Fact]
    public void FileStream_WriteThenRead_NameCannotLeaveTheSaveDirectory()
    {
        var img = Prog(
            Glk(0x61, R(0), C(0x100), C(0x300), C(0)),                             // fileref_create_by_name(text data, "../evil")
            Glk(0x42, R(1), R(0), C(1), C(0)),                                     // write
            Glk(0x83, GOp.Discard, R(1), C(0x310)),
            Glk(0x44, GOp.Discard, R(1), C(0)),
            Glk(0x67, R(2), R(0)),                                                 // does_file_exist
            Glk(0x42, R(3), R(0), C(2), C(0)),                                     // read
            Glk(0x90, R(4), R(3)), Glk(0x44, GOp.Discard, R(3), C(0)),
            Glk(0x66, GOp.Discard, R(0)), Glk(0x67, R(5), R(0)))                   // delete_file, exists again
            .Put(0x300, E0("../evil")).Put(0x310, E0("hi"));
        var (vm, _, _) = Run(img);
        Assert.Equal(1u, Ram(vm, 2));
        Assert.Equal((uint)'h', Ram(vm, 4));
        Assert.Equal(0u, Ram(vm, 5));
        Assert.Empty(Directory.GetFiles(_dir));          // deleted again, and nothing was written outside
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "evil.glkdata")));
    }

    [Fact]
    public void FileStream_UnicodeText_RoundTripsAsUtf8()
    {
        var img = Prog(
            Glk(0x61, R(0), C(0x100), C(0x300), C(0)),
            Glk(0x138, R(1), R(0), C(1), C(0)),                                    // open_file_uni, write
            Glk(0x12B, GOp.Discard, R(1), C(0x263A)), Glk(0x44, GOp.Discard, R(1), C(0)),
            Glk(0x138, R(2), R(0), C(2), C(0)),
            Glk(0x130, R(3), R(2)), Glk(0x130, R(4), R(2)))
            .Put(0x300, E0("note"));
        var (vm, _, _) = Run(img);
        Assert.Equal(0x263Au, Ram(vm, 3));
        Assert.Equal(0xFFFFFFFFu, Ram(vm, 4));
        Assert.Equal(new byte[] { 0xE2, 0x98, 0xBA }, File.ReadAllBytes(Directory.GetFiles(_dir, "note*").Single()));
    }

    [Fact]
    public void Save_AndRestore_GoThroughAGlkFileStream()
    {
        // first pass: save (0), close the stream, reopen it for reading, restore; the restored run sees -1 from save and skips all that
        byte[][] afterSave = [Glk(0x44, GOp.Discard, R(1), C(0)), Glk(0x42, R(1), R(0), C(2), C(0)), Op(0x124, R(1), R(4))];
        var body = afterSave.SelectMany(x => x).ToArray();
        var img = Prog(
            Glk(0x61, R(0), C(1), C(0x300), C(0)),                                 // saved game file "game"
            Glk(0x42, R(1), R(0), C(1), C(0)),
            Op(0x123, R(1), R(2)),                                                 // 0 = saved, -1 = we are the restored game
            Op(0x24, R(2), C(-1), Skip(body.Length)),
            body)
            .Put(0x300, E0("game"));
        var (vm, _, _) = Run(img);
        Assert.Equal(0xFFFFFFFFu, Ram(vm, 2));           // execution continued after save with -1
        Assert.Single(Directory.GetFiles(_dir, "game.glksave"));
    }

    // ---- dates and gestalt ------------------------------------------------------------------------------------

    [Fact]
    public void Time_SimpleTimeToDate_AndBack_AreConsistent()
    {
        var img = Prog(
            Glk(0x16A, GOp.Discard, C(0), C(1), C((int)Buf)),                      // 1970-01-01 00:00:00 UTC
            Glk(0x16E, R(0), C((int)Buf), C(1)),                                   // date_to_simple_time_utc
            Glk(0x16C, GOp.Discard, C((int)Buf), C((int)Buf + 0x40)),              // date_to_time_utc
            Glk(0x161, R(1), C(1)));                                               // current_simple_time
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 1970, 1, 1, 4, 0, 0, 0, 0 }, Enumerable.Range(0, 8).Select(i => Word(vm, Buf + 4 * (uint)i)).ToArray());   // a Thursday
        Assert.Equal(0u, Ram(vm, 0));
        Assert.Equal(new uint[] { 0, 0, 0 }, new[] { Word(vm, Buf + 0x40), Word(vm, Buf + 0x44), Word(vm, Buf + 0x48) });
        Assert.InRange(Ram(vm, 1), 1_700_000_000u, 4_000_000_000u);
    }

    [Fact]
    public void Gestalt_AnswersLikeGlk076()
    {
        var img = Prog(
            Glk(0x04, R(0), C(0), C(0)), Glk(0x04, R(1), C(2), C('a')), Glk(0x04, R(2), C(3), C('a')), Glk(0x04, R(3), C(5), C(0)),
            Glk(0x04, R(4), C(8), C(0)), Glk(0x04, R(5), C(11), C(0)), Glk(0x04, R(6), C(20), C(0)));
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 0x706, 1, 2, 1, 0, 0, 1 }, Enumerable.Range(0, 7).Select(i => Ram(vm, i)).ToArray());
    }

    [Fact]
    public void UnsupportedGlkSelector_IsAnError() =>
        Assert.Throws<GlulxException>(() => Run(Prog(Glk(0x7777))));
}
