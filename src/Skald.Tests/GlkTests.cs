using Skald.IO;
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

    // graphics: a 2x2 picture (red, green / blue, white) as picture 1; canvases and inline pictures are collected here
    readonly List<(byte[] Pix, int W, int H)> _canvases = [];
    readonly List<byte[]> _inline = [];
    readonly List<int> _aligned = [];
    int _flowBreaks;
    bool _alignedHost;
    bool _graphics;
    readonly List<GlkSoundCommand> _sounds = [];
    bool _sound;
    Action<uint, uint[]>? _trace;

    (GlulxVm Vm, GlkHost Host, MockIO Io) Run(GlulxImg img, MockIO? io = null)
    {
        io ??= new MockIO();
        var host = new GlkHost(io, _dir) { Trace = _trace };
        if (_sound)
        {
            host.SoundSource = n => n == 3 ? [1, 2, 3] : null;
            host.OnSound = _sounds.Add;
            host.SoundLength = _ => 0.01;
        }
        if (_graphics)
        {
            byte[] rgba = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255];
            host.ImageSource = n => n == 1 ? new GlkImage([1, 2, 3], 2, 2, rgba) : null;
            host.OnCanvas = (p, w, h, _) => _canvases.Add(((byte[])p.Clone(), w, h));
            host.OnImage = d => _inline.Add(d);
            if (_alignedHost) { host.OnImageAligned = (d, a) => _aligned.Add(a); host.OnFlowBreak = () => _flowBreaks++; }
        }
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
    public void Graphics_AreNotOffered_WithoutAnImageSource()
    {
        var (vm, _, _) = Run(Prog(Glk(0x04, R(0), C(6), C(0)), Glk(0x04, R(1), C(7), C(5)), Glk(0x23, R(2), C(0), C(0), C(0), C(5), C(0)), Glk(0xE0, R(3), C(1), C((int)Buf), C((int)Buf + 4))));
        Assert.Equal(new uint[] { 0, 0, 0, 0 }, new[] { Ram(vm, 0), Ram(vm, 1), Ram(vm, 2), Ram(vm, 3) });
    }

    [Fact]
    public void MarginImages_ReachAHostThatCanFloatThem_WithTheirAlignment_AndTheFlowBreak()
    {
        _graphics = true; _alignedHost = true;
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0xE1, R(1), R(0), C(1), C(4), C(0)),                       // picture 1, imagealign_MarginLeft
            Glk(0xE1, R(2), R(0), C(1), C(5), C(0)),                       // imagealign_MarginRight
            Glk(0xE8, GOp.Discard, R(0)));                                  // flow break
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 1, 1 }, new[] { Ram(vm, 1), Ram(vm, 2) });
        Assert.Equal(new[] { 4, 5 }, _aligned);
        Assert.Empty(_inline);                                              // the aligned callback replaces the plain one
        Assert.Equal(1, _flowBreaks);
    }

    [Fact]
    public void GraphicsWindow_FillRectAndImages_AreDrawnOnTheCanvas()
    {
        _graphics = true;
        var img = Prog(
            Glk(0x04, R(0), C(6), C(0)), Glk(0x04, R(1), C(7), C(5)), Glk(0x04, R(2), C(7), C(3)),
            Glk(0x23, R(3), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(3)),                  // main text window first
            Glk(0x23, R(4), R(3), C(0x12), C(40), C(5), C(9)),                                             // graphics window above: 40 pixels = 2 cells high
            Glk(0x25, GOp.Discard, R(4), C((int)Buf), C((int)Buf + 4)),                                    // size in pixels
            Glk(0xEB, GOp.Discard, R(4), C(0x0000FF)),                                                     // background blue
            Glk(0x2A, GOp.Discard, R(4)),                                                                  // clear
            Glk(0xEA, GOp.Discard, R(4), C(0xFF0000), C(0), C(0), C(10), C(10)),                           // red square
            Glk(0xE2, R(5), R(4), C(1), C(20), C(0), C(20), C(20)),                                        // picture scaled to 20x20 at x=20
            Glk(0xE0, R(6), C(1), C((int)Buf + 8), C((int)Buf + 12)),
            Glk(0xE0, R(7), C(2), C((int)Buf + 16), C((int)Buf + 20)),                                     // no such picture
            Glk(0xE1, R(8), R(3), C(1), C(0), C(0)),                                                       // picture inline in the text window
            Glk(0xE1, R(9), R(4), C(2), C(0), C(0)));                                                      // no such picture
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 1, 1, 1 }, new[] { Ram(vm, 0), Ram(vm, 1), Ram(vm, 2) });
        Assert.Equal(new uint[] { GlkHost.CellW * 80, GlkHost.CellH * 2 }, new[] { Word(vm, Buf), Word(vm, Buf + 4) });   // 80 columns wide, 2 rows
        Assert.Equal(new uint[] { 1, 0, 1, 0 }, new[] { Ram(vm, 5), Ram(vm, 7), Ram(vm, 8), Ram(vm, 9) });
        Assert.Equal(new uint[] { 2, 2 }, new[] { Word(vm, Buf + 8), Word(vm, Buf + 12) });
        Assert.Single(_inline);
        var (pix, w, h) = _canvases.Last();
        Assert.Equal((GlkHost.CellW * 80, GlkHost.CellH * 2), (w, h));
        byte[] At(int x, int y) => pix[((y * w + x) * 4)..((y * w + x) * 4 + 3)];
        Assert.Equal(new byte[] { 255, 0, 0 }, At(5, 5));        // filled square
        Assert.Equal(new byte[] { 0, 0, 255 }, At(15, 5));       // background
        Assert.Equal(new byte[] { 255, 0, 0 }, At(21, 1));       // top-left of the picture: red
        Assert.Equal(new byte[] { 255, 255, 255 }, At(38, 18));  // bottom-right: white
    }

    [Fact]
    public void StyleHints_TextAndBackColour_ReachTheHost()
    {
        var img = Prog(
            Glk(0xB0, GOp.Discard, C(3), C(9), C(7), C(0x339933)),        // User1: green text (hints come before the window: they only reach windows opened afterwards)
            Glk(0xB0, GOp.Discard, C(3), C(9), C(8), C(0x000011)),        // and a dark background
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0x80, GOp.Discard, C('a')), Glk(0x86, GOp.Discard, C(9)), Glk(0x80, GOp.Discard, C('b')),
            Glk(0x86, GOp.Discard, C(0)), Glk(0x80, GOp.Discard, C('c')),
            Glk(0xB2, R(1), C(3), C(0), C(9)));                           // distinguish_styles(Normal, User1)
        var (vm, _, io) = Run(img);
        Assert.Equal(new[] { ("a", ZColor.Default), ("b", ZColor.FromHex("#339933")), ("c", ZColor.Default) }, io.ColouredRuns.Select(r => (r.Text, r.Fg)).ToArray());
        Assert.Equal(ZColor.FromHex("#000011"), io.ColouredRuns[1].Bg);
        Assert.Equal(1u, Ram(vm, 1));
    }

    [Fact]
    public void StyleHints_SetAfterTheWindowOpened_DoNotChangeIt()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0xB0, GOp.Discard, C(3), C(0), C(7), C(0x000000)),        // Normal: black on white, but only for later windows (as in Gargoyle)
            Glk(0xB0, GOp.Discard, C(3), C(0), C(8), C(0xFFFFFF)),
            Glk(0x80, GOp.Discard, C('a')));
        var (_, _, io) = Run(img);
        Assert.Equal(new[] { ("a", ZColor.Default) }, io.ColouredRuns.Select(r => (r.Text, r.Fg)).ToArray());
        Assert.Equal(ZColor.Default, io.ColouredRuns[0].Bg);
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
        Assert.Equal(new uint[] { 3, 3, 2 }, new[] { Ram(vm, 0), Ram(vm, 1), Ram(vm, 2) });   // a result that does not fit is clipped, but its true length is returned (Glk spec)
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

    [Fact]
    public void SoundChannels_PlayStopAndNotifyAfterTheLastRepeat()
    {
        _sound = true;
        var img = Prog(
            Glk(0x04, R(0), C(21), C(0)),                                // gestalt Sound2
            Glk(0xF2, R(1), C(5)),                                       // channel with rock 5
            Glk(0xF9, R(2), R(1), C(3), C(2), C(7)),                     // sound 3, two repeats, notify 7
            Glk(0xC0, GOp.Discard, C((int)Buf)),                         // waits for the notification (2 x 10 ms)
            Glk(0xF1, R(3), R(1)),
            Glk(0xF8, R(4), R(1), C(9)),                                 // no such sound
            Glk(0xF8, R(5), R(1), C(3)),
            Glk(0xFA, GOp.Discard, R(1)),
            Glk(0xF3, GOp.Discard, R(1)));
        var (vm, _, _) = Run(img);
        Assert.Equal(new uint[] { 1, 1, 5, 0, 1 }, new[] { Ram(vm, 0), Ram(vm, 2), Ram(vm, 3), Ram(vm, 4), Ram(vm, 5) });
        Assert.Equal(new uint[] { 7, 0, 3, 7 }, new[] { Word(vm, Buf), Word(vm, Buf + 4), Word(vm, Buf + 8), Word(vm, Buf + 12) });   // evtype_SoundNotify, no window, sound 3, notify 7
        Assert.Equal(new (bool Play, int Repeats)[] { (true, 2), (false, 1), (true, 1), (false, 1) }, _sounds.Select(c => (c.Data is not null, c.Repeats)).ToArray());
    }

    [Fact]
    public void GridWindowBelowAndBesideTheMainWindow_IsDrawnAtItsPlace_WhenTheHostKeepsMargins()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),                         // main window
            Glk(0x23, R(1), R(0), C(0x13), C(2), C(4), C(2)),                      // grid below it, fixed size 2
            Glk(0x23, R(2), R(0), C(0x10), C(6), C(4), C(3)),                      // grid left of the main window, 6 columns
            Glk(0x2F, GOp.Discard, R(1)), Glk(0x82, GOp.Discard, C(0x300)),
            Glk(0x2F, GOp.Discard, R(2)), Glk(0x82, GOp.Discard, C(0x310)),
            Glk(0x2F, GOp.Discard, R(0)), Glk(0x80, GOp.Discard, C('m')))
            .Put(0x300, E0("Foot")).Put(0x310, E0("Side"));
        var (_, _, io) = Run(img, new MockIO { MarginsSupported = true });
        Assert.Equal((6, 0, 2), io.Margins);
        Assert.Equal(0, io.SplitLines);                                                   // nothing above the main window
        string Row(ScreenRow r) => string.Concat(r.Runs.Select(x => x.Text));
        Assert.Contains(io.ScreenRows, r => r.Row == 23 && r.Col == 1 && Row(r).StartsWith("Foot"));   // the below grid spans the full width, rows 23-24
        Assert.Contains(io.ScreenRows, r => r.Row == 1 && r.Col == 1 && Row(r).StartsWith("Side"));
    }

    [Fact]
    public void MarginsChangingLater_WriteTheMainTextAgain_OnlyWhereWrittenTextStays()
    {
        GlulxImg Make() => Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0x2F, GOp.Discard, R(0)), Glk(0x80, GOp.Discard, C('m')),                // text first ...
            Glk(0x23, R(1), R(0), C(0x10), C(6), C(4), C(3)),                           // ... then a grid left of the main window
            Glk(0x2F, GOp.Discard, R(0)), Glk(0x80, GOp.Discard, C('n')));
        var (_, _, keep) = Run(Make(), new MockIO { MarginsSupported = true, MarginsKeepWrittenText = true });
        Assert.Equal(1, keep.ErasedMain);
        Assert.Contains("mn", keep.Output);                                                // the old text is back after the erase
        var (_, _, web) = Run(Make(), new MockIO { MarginsSupported = true });
        Assert.Equal(0, web.ErasedMain);
    }

    [Fact]
    public void LineInput_TellsTheHostWhetherTheGameEchoesItself()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0xD0, GOp.Discard, R(0), C((int)Buf + 0x40), C(32), C(0)), Glk(0xC0, GOp.Discard, C((int)Buf)),      // normal echo
            Glk(0x150, GOp.Discard, R(0), C(0)),                                                                    // set_echo_line_event off
            Glk(0xD0, GOp.Discard, R(0), C((int)Buf + 0x40), C(32), C(0)), Glk(0xC0, GOp.Discard, C((int)Buf)));
        var io = new MockIO();
        io.EnqueueLine("a"); io.EnqueueLine("b");
        Run(img, io);
        Assert.Equal(new[] { true, false }, io.Echo);
    }

    [Fact]
    public void GraphicsWindowBesideTheMainWindow_DoesNotNarrowTheText()
    {
        _graphics = true;
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0x23, R(1), R(0), C(0x10), C(200), C(5), C(9)));           // graphics window left of the text (Counterfeit Monkey's map)
        var (_, _, io) = Run(img, new MockIO { MarginsSupported = true });
        Assert.Null(io.Margins);                                            // the map is a picture before the prompt, the text keeps the full width
    }

    [Fact]
    public void GridWindowBelow_StacksAtTheTop_WhenTheHostHasNoMargins()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)),
            Glk(0x23, R(1), R(0), C(0x13), C(2), C(4), C(2)),
            Glk(0x2F, GOp.Discard, R(1)), Glk(0x82, GOp.Discard, C(0x300)))
            .Put(0x300, E0("Foot"));
        var (_, _, io) = Run(img);
        Assert.Equal(2, io.SplitLines);
        Assert.Contains(io.ScreenRows, r => r.Row == 1 && string.Concat(r.Runs.Select(x => x.Text)).StartsWith("Foot"));
    }

    [Fact]
    public void SecondTextBufferWindow_IsDrawnInTheUpperBlock_AndScrolls()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),                // main text window
            Glk(0x23, R(1), R(0), C(0x12), C(2), C(3), C(1)),                                           // a second buffer window, 2 rows above
            Glk(0x2C, R(2), R(1)), Glk(0x47, GOp.Discard, R(2)),
            Glk(0x80, GOp.Discard, C('a')), Glk(0x80, GOp.Discard, C('\n')), Glk(0x80, GOp.Discard, C('b')),
            Glk(0x80, GOp.Discard, C('\n')), Glk(0x80, GOp.Discard, C('c')),                            // a scrolls out of the 2 rows
            Glk(0x2F, GOp.Discard, R(0)), Glk(0x80, GOp.Discard, C('m')));
        var (_, _, io) = Run(img);
        Assert.Contains("b", io.PrintedLines.Select(l => l.Trim()));
        Assert.Contains("c", io.PrintedLines.Select(l => l.Trim()));
        Assert.DoesNotContain("a", io.PrintedLines.Select(l => l.Trim()));
        Assert.Contains("m", io.PrintedLines.Select(l => l.Trim()));
    }

    [Fact]
    public void Hyperlinks_AreOfferedOnlyWhenClickable_AndAClickIsAnEventWhileLineInputStays()
    {
        var img = Prog(
            Glk(0x04, R(0), C(11), C(0)),                                // gestalt Hyperlinks
            Glk(0x23, R(1), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(1)),
            Glk(0x100, GOp.Discard, C(5)),
            Glk(0x80, GOp.Discard, C('g')), Glk(0x100, GOp.Discard, C(0)), Glk(0x80, GOp.Discard, C('!')),
            Glk(0x102, GOp.Discard, R(1)), Glk(0xD0, GOp.Discard, R(1), C((int)Buf + 0x80), C(32), C(0)),
            Glk(0xC0, GOp.Discard, C((int)Buf)),                         // the click
            Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)));                 // then the typed line
        var io = new MockIO { LinksClickable = true };
        io.EnqueueLine("glk-link:5"); io.EnqueueLine("look");
        var (vm, _, _) = Run(img, io);
        Assert.Equal(1u, Ram(vm, 0));
        Assert.Equal(new uint[] { 8, 1, 5 }, new[] { Word(vm, Buf), Word(vm, Buf + 4), Word(vm, Buf + 8) });     // evtype_Hyperlink, the window, the link value
        Assert.Equal(3u, Word(vm, Buf + 0x40));                                                                      // evtype_LineInput
        Assert.Equal(new[] { ("g", "glk-link:5") }, io.Links.ToArray());
    }

    [Fact]
    public void MouseInput_IsOfferedOnlyWhenClickable_AndAClickInAGridWindowIsAnEvent()
    {
        var img = Prog(
            Glk(0x04, R(0), C(4), C(4)),                                  // gestalt MouseInput for text grids
            Glk(0x23, R(1), C(0), C(0), C(0), C(3), C(0)),                // main window
            Glk(0x23, R(2), R(1), C(0x12), C(3), C(4), C(0)),             // grid above, 3 rows
            Glk(0xD4, GOp.Discard, R(2)),                                 // request_mouse_event
            Glk(0xC0, GOp.Discard, C((int)Buf)));                         // waits for the click
        var io = new MockIO { MouseClickable = true };
        io.EnqueueLine("glk-mouse:5:3");                                  // below the grid: nobody there, read again
        io.EnqueueLine("glk-mouse:2:7");
        var (vm, _, _) = Run(img, io);
        Assert.Equal(1u, Ram(vm, 0));
        Assert.Equal(new uint[] { 4, Ram(vm, 2), 6, 1 }, new[] { Word(vm, Buf), Word(vm, Buf + 4), Word(vm, Buf + 8), Word(vm, Buf + 12) });   // evtype_MouseInput, the grid, x 6, y 1
        Assert.False(io.MouseOn);                                         // the request is used up
        var (vm2, _, _) = Run(img, new MockIO());
        Assert.Equal(0u, Ram(vm2, 0));                                    // a host without clicks: not offered
    }

    [Fact]
    public void MouseInput_ClickInAGraphicsWindow_IsAPixelEvent_AlsoWhileAKeyIsAsked()
    {
        _graphics = true;
        var img = Prog(
            Glk(0x04, R(0), C(4), C(5)),                                  // gestalt MouseInput for graphics windows
            Glk(0x23, R(1), C(0), C(0), C(0), C(3), C(0)),                // main window
            Glk(0x23, R(2), R(1), C(0x12), C(40), C(5), C(0)),            // graphics window above, 40 px high
            Glk(0xD4, GOp.Discard, R(2)),
            Glk(0xD2, GOp.Discard, R(1)),                                 // request_char_event: the click arrives instead of a key
            Glk(0xC0, GOp.Discard, C((int)Buf)));
        var io = new MockIO { MouseClickable = true };
        for (var id = 1; id <= 6; id++) { io.EnqueueChar('\uFFFE'); io.Clicks.Enqueue($"glk-mouse:gfx:{id}:5:7"); }   // the wrong windows are read again
        io.EnqueueChar('\uFFFE'); io.Clicks.Enqueue("glk-mouse:gfx:2:5:99");   // never reached when one id above hit
        var (vm, _, _) = Run(img, io);
        Assert.Equal(1u, Ram(vm, 0));
        Assert.Equal(new uint[] { 4, Ram(vm, 2), 5, 7 }, new[] { Word(vm, Buf), Word(vm, Buf + 4), Word(vm, Buf + 8), Word(vm, Buf + 12) });
    }

    [Theory]
    [InlineData("0;3;1M", "glk-mouse:1:3")]     // left button pressed at column 3, row 1
    [InlineData("0;3;1m", null)]                 // released
    [InlineData("35;3;1M", null)]                // motion (32 + 3)
    [InlineData("64;3;1M", null)]                // wheel
    [InlineData("2;3;1M", null)]                 // right button
    public void SgrMouseReport_OnlyAPressOfTheLeftButtonIsAClick(string report, string? click) => Assert.Equal(click, Skald.Terminal.TerminalIO.ParseSgrMouse(report));

    [Fact]
    public void Timer_DuringLineInput_FiresAndKeepsTheLineRequest()
    {
        var img = Prog(
            Glk(0x23, R(0), C(0), C(0), C(0), C(3), C(0)), Glk(0x2F, GOp.Discard, R(0)),
            Glk(0xD0, GOp.Discard, R(0), C((int)Buf + 0x80), C(32), C(0)),
            Glk(0xD6, GOp.Discard, C(1)),
            Glk(0xC0, GOp.Discard, C((int)Buf)),                        // the host read returns empty and the timer is due: timer event
            Glk(0xD6, GOp.Discard, C(0)),
            Glk(0xC0, GOp.Discard, C((int)Buf + 0x40)));                // the pending line request is still there: the typed line arrives
        var io = new MockIO();
        io.EnqueueLine("");
        _trace = (sel, _) => { if (sel == 0xC0) Thread.Sleep(10); };   // the 1 ms timer is due when the host read returns
        var (vm, _, _) = Run(img, io);
        Assert.Equal(1u, Word(vm, Buf));                                // evtype_Timer
        Assert.Equal(3u, Word(vm, Buf + 0x40));                         // evtype_LineInput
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
