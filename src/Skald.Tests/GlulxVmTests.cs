using Skald.Glulx;
using Xunit;
using static Skald.Tests.GlulxImg;

namespace Skald.Tests;

/// <summary>Glulx VM on small synthetic images (assembler helper in GlulxTestSupport): every opcode group, call stubs, strings, save/undo.</summary>
public sealed class GlulxVmTests
{
    static GOp R(int i) => GOp.Ram((uint)(4 * i));
    static GOp C(int v) => GOp.C(v);
    static GlulxVm Run(GlulxImg img, GlulxTestHost? host = null)
    {
        var vm = new GlulxVm(img.Finish(), host ?? new GlulxTestHost());
        vm.Run();
        return vm;
    }
    static GlulxVm Prog(params byte[][] code) => Run(new GlulxImg().Start([.. code, Op(0x120)]));
    static uint Word(GlulxVm vm, int i) => vm.ReadWord(RamStart + 4 * (uint)i);

    // ---- integer math, moves, branches -----------------------------------------------------------------------

    [Fact]
    public void IntegerMath_FollowsSpecRounding()
    {
        var vm = Prog(
            Op(0x10, C(2), C(3), R(0)), Op(0x11, C(2), C(3), R(1)), Op(0x12, C(6), C(7), R(2)),
            Op(0x13, C(-11), C(2), R(3)), Op(0x14, C(-13), C(5), R(4)), Op(0x15, C(5), R(5)),
            Op(0x18, C(0xF0), C(0x3C), R(6)), Op(0x1C, C(1), C(33), R(7)), Op(0x1D, C(-8), C(1), R(8)),
            Op(0x1E, C(int.MinValue), C(31), R(9)), Op(0x1D, C(-8), C(40), R(10)), Op(0x1B, C(0), R(11)));
        Assert.Equal([5u, 0xFFFFFFFF, 42, unchecked((uint)-5), unchecked((uint)-3), unchecked((uint)-5), 0x30, 0, unchecked((uint)-4), 1, 0xFFFFFFFF, 0xFFFFFFFF],
            Enumerable.Range(0, 12).Select(i => Word(vm, i)).ToArray());
    }

    [Fact]
    public void Division_ByZeroAndOverflow_AreErrors()
    {
        Assert.Throws<GlulxException>(() => Prog(Op(0x13, C(1), C(0), R(0))));
        Assert.Throws<GlulxException>(() => Prog(Op(0x14, C(1), C(0), R(0))));
        Assert.Throws<GlulxException>(() => Prog(Op(0x13, C(int.MinValue), C(-1), R(0))));
        Assert.Throws<GlulxException>(() => Prog(Op(0x14, C(int.MinValue), C(-1), R(0))));
    }

    [Fact]
    public void Constants_SignExtend_StackPushAndPop()
    {
        var vm = Prog(Op(0x40, C(-1), R(0)), Op(0x40, C(200), R(1)), Op(0x40, C(70000), GOp.Sp), Op(0x40, GOp.Sp, R(2)),
            Op(0x40, C(5), GOp.Sp), Op(0x50, R(3)));
        Assert.Equal([0xFFFFFFFFu, 200u, 70000u, 1u], Enumerable.Range(0, 4).Select(i => Word(vm, i)));
    }

    static byte[] Taken1(uint op, int a, int idx)
    {
        var clear = Op(0x40, C(0), R(idx));
        return [.. Op(0x40, C(1), R(idx)), .. Op(op, C(a), Skip(clear.Length)), .. clear];
    }

    static byte[] Taken(uint op, int a, int b, int idx)
    {
        var clear = Op(0x40, C(0), R(idx));
        return [.. Op(0x40, C(1), R(idx)), .. Op(op, C(a), C(b), Skip(clear.Length)), .. clear];   // R = 1 when the branch was taken
    }

    [Fact]
    public void Branches_SignedAndUnsignedComparisons()
    {
        var vm = Prog(Taken(0x26, -1, 1, 0), Taken(0x2A, -1, 1, 1), Taken(0x24, 4, 4, 2), Taken(0x25, 4, 4, 3), Taken(0x28, 3, -3, 4), Taken(0x2D, 3, -3, 5));
        Assert.Equal([1u, 0u, 1u, 0u, 1u, 1u], Enumerable.Range(0, 6).Select(i => Word(vm, i)));
    }

    [Fact]
    public void Branch_Offsets0And1_ReturnFromTheFunction()
    {
        var vm = Run(new GlulxImg().Start(Op(0x22, C(0), C(1)), Op(0x40, C(7), R(0)), Op(0x120)));   // jz 0 -> offset 1: return 1 from the start function
        Assert.True(vm.Halted);
        Assert.Equal(0u, Word(vm, 0));
    }

    [Fact]
    public void Jumpabs_GoesToAnAbsoluteAddress()
    {
        var target = Op(0x40, C(9), R(0));
        var img = new GlulxImg().Put(0x300, [.. target, .. Op(0x120)]);
        var vm = Run(img.Start(Op(0x104, C(0x300 - 0x40 + 0x40))));
        Assert.Equal(9u, Word(vm, 0));
    }

    // ---- calls, stack, catch ---------------------------------------------------------------------------------

    [Fact]
    public void Call_LocalArguments_FirstArgumentTopmost_ExtrasDroppedMissingZero()
    {
        var img = new GlulxImg()
            .Func(0x180, 0xC1, [(4, 2)], Op(0x11, GOp.Loc(0), GOp.Loc(4), GOp.Sp), Op(0x31, GOp.Sp))
            .Func(0x198, 0xC1, [(4, 2)], Op(0x31, GOp.Loc(4)))
            .Start(Op(0x40, C(3), GOp.Sp), Op(0x40, C(5), GOp.Sp), Op(0x30, C(0x180), C(2), R(0)),
                   Op(0x162, C(0x180), C(7), C(4), R(1)), Op(0x161, C(0x198), C(9), R(2)), Op(0x163, C(0x180), C(9), C(1), C(55), R(3)), Op(0x120));
        var vm = Run(img);
        Assert.Equal([2u, 3u, 0u, 8u], Enumerable.Range(0, 4).Select(i => Word(vm, i)));
        Assert.Equal(0u, vm.StackCount);
    }

    [Fact]
    public void Call_StackArguments_CountOnTop()
    {
        var img = new GlulxImg()
            .Func(0x190, 0xC0, [], Op(0x40, GOp.Sp, R(0)), Op(0x40, GOp.Sp, R(1)), Op(0x40, GOp.Sp, R(2)), Op(0x31, C(0)))
            .Start(Op(0x162, C(0x190), C(11), C(22), GOp.Discard), Op(0x120));
        var vm = Run(img);
        Assert.Equal([2u, 11u, 22u], Enumerable.Range(0, 3).Select(i => Word(vm, i)));
    }

    [Fact]
    public void Tailcall_ReturnsToTheCallersCaller_WithoutGrowingTheStack()
    {
        var img = new GlulxImg()
            .Func(0x180, 0xC1, [], Op(0x31, C(77)))
            .Func(0x1A0, 0xC1, [], Op(0x34, C(0x180), C(0)))
            .Start(Op(0x160, C(0x1A0), R(0)), Op(0x120));
        var vm = Run(img);
        Assert.Equal(77u, Word(vm, 0));
    }

    [Fact]
    public void CatchThrow_JumpsBackWithTheThrownValue()
    {
        var i2 = Op(0x40, C(1), R(2));
        var i2b = Op(0x23, C(1), Skip(Op(0x33, C(42), R(0)).Length));
        var vm = Prog(Op(0x32, R(0), Skip(i2.Length + i2b.Length)), i2, i2b, Op(0x33, C(42), R(0)));
        Assert.Equal(42u, Word(vm, 0));
        Assert.Equal(1u, Word(vm, 2));
    }

    [Fact]
    public void StackOps_RollSwapPeekCopy_MatchTheSpecExamples()
    {
        var pushes = Enumerable.Range(0, 9).Reverse().Select(i => Op(0x40, C(i), GOp.Sp)).ToArray();   // 8 7 ... 0 <top>
        var pops = Enumerable.Range(0, 9).Select(i => Op(0x40, GOp.Sp, R(i)));
        var vm = Prog([.. pushes, Op(0x53, C(5), C(1)), Op(0x50, R(9)), .. pops]);
        Assert.Equal([1u, 2, 3, 4, 0, 5, 6, 7, 8, 9], Enumerable.Range(0, 10).Select(i => Word(vm, i)));   // 8 7 6 5 0 4 3 2 1 <top>

        vm = Prog(Op(0x40, C(0), GOp.Sp), Op(0x40, C(1), GOp.Sp), Op(0x40, C(2), GOp.Sp), Op(0x54, C(3)), Op(0x50, R(0)),
                  Op(0x52), Op(0x51, C(0), R(1)), Op(0x51, C(1), R(2)));
        Assert.Equal([6u, 1u, 2u], Enumerable.Range(0, 3).Select(i => Word(vm, i)));
    }

    // ---- memory access ---------------------------------------------------------------------------------------

    [Fact]
    public void ByteShortAndBitAccess()
    {
        var vm = Prog(Op(0x42, C(0x1FF), R(2)), Op(0x41, C(0x12345), R(3)), Op(0x4A, C(0x408), C(0), R(0)),
                      Op(0x4F, C(0x418), C(-3), C(1)), Op(0x4B, C(0x418), C(-3), R(1)), Op(0x42, C(0x1FF), GOp.Sp), Op(0x40, GOp.Sp, R(7)),
                      Op(0x45, C(0xFF), R(8)), Op(0x44, C(0x8000), R(9)));
        Assert.Equal(0xFFu, Word(vm, 0));                       // aloadb: no sign extension
        Assert.Equal(1u, Word(vm, 1));                          // aloadbit with a negative bit number
        Assert.Equal(0xFF000000u, Word(vm, 2));                 // copyb wrote one byte
        Assert.Equal(0x23450000u, Word(vm, 3));                 // copys wrote two bytes
        Assert.Equal(0x20, vm.ReadByte(0x417));                 // bit 5 of the byte before 0x418
        Assert.Equal(0xFFu, Word(vm, 7));                       // copyb through the stack pushes a full 32-bit value
        Assert.Equal(0xFFFFFFFFu, Word(vm, 8));
        Assert.Equal(0xFFFF8000u, Word(vm, 9));
    }

    [Fact]
    public void WritingToRom_IsAnError() =>
        Assert.Throws<GlulxException>(() => Prog(Op(0x40, C(1), GOp.Mem(0x100))));

    [Fact]
    public void MemoryAndHeap_SetmemsizeMallocMfreeMcopy()
    {
        var vm = Prog(Op(0x178, C(100), R(0)), Op(0x102, R(1)), Op(0x103, C(0x1000), R(2)), Op(0x100, C(8), C(0), R(3)),
                      Op(0x179, GOp.Ram(0)), Op(0x102, R(4)), Op(0x103, C(0xD00), R(5)), Op(0x102, R(6)),
                      Op(0x4E, C(0x440), C(0), C(1)), Op(0x4E, C(0x440), C(1), C(2)), Op(0x4E, C(0x440), C(2), C(3)),
                      Op(0x171, C(3), C(0x440), C(0x441)), Op(0x4A, C(0x440), C(3), R(7)), Op(0x170, C(2), C(0x440)), Op(0x4A, C(0x440), C(1), R(8)));
        Assert.Equal(0xC00u, Word(vm, 0));       // heap starts at the old end of memory
        Assert.Equal(0xD00u, Word(vm, 1));       // map grown to a multiple of 256
        Assert.Equal(1u, Word(vm, 2));           // setmemsize fails while the heap is active
        Assert.Equal(0xC00u, Word(vm, 3));       // gestalt MAllocHeap
        Assert.Equal(0xC00u, Word(vm, 4));       // freeing the last block shrinks the map
        Assert.Equal(0u, Word(vm, 5));
        Assert.Equal(0xD00u, Word(vm, 6));
        Assert.Equal(3u, Word(vm, 7));           // overlapping copy behaves like memmove: bytes 1,2,3 -> 1 1 2 3
        Assert.Equal(0u, Word(vm, 8));           // mzero
    }

    [Fact]
    public void Gestalt_ReportsSupport()
    {
        var vm = Prog(Op(0x100, C(0), C(0), R(0)), Op(0x100, C(4), C(2), R(1)), Op(0x100, C(4), C(20), R(2)), Op(0x100, C(5), C(0), R(3)),
                      Op(0x100, C(11), C(0), R(4)), Op(0x100, C(13), C(0), R(5)), Op(0x100, C(77), C(0), R(6)));
        Assert.Equal([0x00030103u, 1u, 0u, 1u, 1u, 1u, 0u], Enumerable.Range(0, 7).Select(i => Word(vm, i)));
    }

    [Fact]
    public void Searches_Linear_Binary_Linked()
    {
        var img = new GlulxImg().Put(0x300, [0, 0, 0, 5, 0, 0, 0, 50, 0, 0, 0, 9, 0, 0, 0, 90, 0, 0, 0, 12, 0, 0, 0, 120, 0, 0, 0, 0, 0, 0, 0, 1])
            .Put(0x340, [0, 0, 0, 7, 0, 0, 3, 0x48, 0, 0, 0, 8, 0, 0, 0, 0]);
        var vm = Run(img.Start(
            Op(0x150, C(9), C(4), C(0x300), C(8), C(3), C(0), C(0), R(0)),
            Op(0x150, C(9), C(4), C(0x300), C(8), C(3), C(0), C(4), R(1)),
            Op(0x150, C(77), C(4), C(0x300), C(8), C(3), C(0), C(0), R(2)),
            Op(0x151, C(12), C(4), C(0x300), C(8), C(3), C(0), C(0), R(3)),
            Op(0x151, C(6), C(4), C(0x300), C(8), C(3), C(0), C(4), R(4)),
            Op(0x152, C(8), C(4), C(0x340), C(0), C(4), C(0), R(5)),
            Op(0x150, C(7), C(4), C(0x300), C(8), C(-1), C(0), C(2), R(6)),
            Op(0x150, C(0), C(4), C(0x300), C(8), C(-1), C(0), C(2), R(7)),
            Op(0x120)));
        Assert.Equal([0x308u, 1u, 0u, 0x310u, 0xFFFFFFFFu, 0x348u, 0u, 0x318u], Enumerable.Range(0, 8).Select(i => Word(vm, i)));
    }

    // ---- output ----------------------------------------------------------------------------------------------

    [Fact]
    public void Output_NullGlkAndUnicode()
    {
        var host = new GlulxTestHost();
        var img = new GlulxImg().Put(0x200, E0("Hello")).Put(0x220, E2("é☺"))
            .Start(Op(0x70, C(65)), Op(0x149, C(2), C(0)), Op(0x70, C(0x141)), Op(0x71, C(-45)), Op(0x72, C(0x200)), Op(0x72, C(0x220)), Op(0x73, C(0x263A)), Op(0x120));
        Run(img, host);
        Assert.Equal("A-45Helloé☺☺", host.Out.ToString());   // the first streamchar went to the null system
    }

    [Fact]
    public void IoSystem_UnknownModesFallBackToNull_GetiosysReports()
    {
        var vm = Prog(Op(0x149, C(20), C(5)), Op(0x148, R(0), R(1)), Op(0x149, C(1), C(0x180)), Op(0x148, R(2), R(3)));
        Assert.Equal([0u, 0u, 1u, 0x180u], Enumerable.Range(0, 4).Select(i => Word(vm, i)));
    }

    static GlulxImg CompressedImage()
    {
        // tree: root -0-> 'H' | -1-> branch(-0-> end | -1-> function 0x190); the string 'H' <call> end = bits 0,1,1,1,0 = 0x0E
        return new GlulxImg()
            .Put(0x300, [0, 0, 0, 0x3F, 0, 0, 0, 5, 0, 0, 0x03, 0x10])
            .Put(0x310, [0, 0, 0, 3, 0x20, 0, 0, 3, 0x30]).Put(0x320, [2, (byte)'H'])
            .Put(0x330, [0, 0, 0, 3, 0x40, 0, 0, 3, 0x50]).Put(0x340, [1]).Put(0x350, [8, 0, 0, 1, 0x90])
            .SetDecodeTable(0x300).Put(0x200, [0xE1, 0x0E])
            .Func(0x190, 0xC1, [], Op(0x70, C('!')), Op(0x31, C(0)));
    }

    [Fact]
    public void CompressedString_WithIndirectFunctionNode_GlkSystem()
    {
        var host = new GlulxTestHost();
        Run(CompressedImage().Start(Op(0x149, C(2), C(0)), Op(0x72, C(0x200)), Op(0x72, C(0x200)), Op(0x120)), host);
        Assert.Equal("H!H!", host.Out.ToString());
    }

    [Fact]
    public void FilterIoSystem_CallsTheRockFunctionPerCharacter_AlsoInsideStringsAndFunctions()
    {
        // filter at 0x1B0 (local 0 = character, local 1 = index): stores the character at 0x460+index, then counts at 0x450
        var img = CompressedImage().Put(0x240, E0("ab")).Put(0x250, E2("c"))
            .Func(0x1B0, 0xC1, [(4, 2)], Op(0x40, GOp.Mem(0x450), GOp.Loc(4)), Op(0x4E, C(0x460), GOp.Loc(4), GOp.Loc(0)),
                  Op(0x10, GOp.Loc(4), C(1), GOp.Mem(0x450)), Op(0x31, C(0)))
            .Start(Op(0x149, C(1), C(0x1B0)), Op(0x72, C(0x200)), Op(0x72, C(0x240)), Op(0x71, C(42)), Op(0x72, C(0x250)), Op(0x70, C(0x7A)), Op(0x120));
        var vm = Run(img);
        Assert.Equal(8u, vm.ReadWord(0x450));
        Assert.Equal("H!ab42cz", new string(Enumerable.Range(0, 8).Select(i => (char)vm.ReadByte(0x460 + (uint)i)).ToArray()));
        Assert.Equal(0u, vm.StackCount);
    }

    [Fact]
    public void FilterFunction_CanSwitchTheIoSystem_AndTheCallerContinuesInGlkMode()
    {
        var host = new GlulxTestHost();
        var img = new GlulxImg()
            .Func(0x1A0, 0xC1, [(4, 1)], Op(0x149, C(2), C(0)), Op(0x70, C('<')), Op(0x70, GOp.Loc(0)), Op(0x70, C('>')), Op(0x31, C(1)))
            .Func(0x1C0, 0xC1, [], Op(0x70, C('#')), Op(0x70, C('.')), Op(0x31, C(0)))
            .Start(Op(0x149, C(1), C(0x1A0)), Op(0x30, C(0x1C0), C(0), GOp.Discard), Op(0x70, C('!')), Op(0x120));
        Run(img, host);
        Assert.Equal("<#>.!", host.Out.ToString());
    }

    [Fact]
    public void FilterFunction_SwitchingIoSystemInsideStreamnum_PrintsTheRestInTheNewMode()
    {
        var host = new GlulxTestHost();
        var img = new GlulxImg()
            .Func(0x1A0, 0xC1, [(4, 1)], Op(0x149, C(2), C(0)), Op(0x70, C('<')), Op(0x70, GOp.Loc(0)), Op(0x70, C('>')), Op(0x31, C(1)))
            .Start(Op(0x149, C(1), C(0x1A0)), Op(0x71, C(123)), Op(0x70, C('!')), Op(0x120));
        Run(img, host);
        Assert.Equal("<1>23!", host.Out.ToString());
    }

    // ---- floating point --------------------------------------------------------------------------------------

    [Fact]
    public void Float_Conversion_Arithmetic_Comparison_Fmod()
    {
        var vm = Prog(Op(0x190, C(3), R(0)), Op(0x1A0, C(0x3F800000), C(0x40000000), R(1)), Op(0x191, C(unchecked((int)0xC02CCCCD)), R(2)),
                      Op(0x192, C(0x40200000), R(3)), Op(0x1A4, C(0x40F00000), C(0x40000000), R(4), R(5)),
                      Taken(0x1C2, 0x3F800000, 0x40000000, 6), Taken1(0x1C8, 0x7FC00000, 7), Taken1(0x1C9, unchecked((int)0xFF800000), 8),
                      Op(0x1A3, C(0x3F800000), C(0), R(9)));
        Assert.Equal(0x40400000u, Word(vm, 0));
        Assert.Equal(0x40400000u, Word(vm, 1));
        Assert.Equal(unchecked((uint)-2), Word(vm, 2));
        Assert.Equal(3u, Word(vm, 3));                      // 2.5 rounds away from zero
        Assert.Equal(0x3FC00000u, Word(vm, 4));             // 7.5 mod 2 = 1.5
        Assert.Equal(0x40400000u, Word(vm, 5));             // quotient 3
        Assert.Equal(new uint[] {1u, 1u, 1u, 0x7F800000u}, new[] { Word(vm, 6), Word(vm, 7), Word(vm, 8), Word(vm, 9) });   // 1/0 = +Inf
    }

    [Fact]
    public void Double_OperandsReadHighFirst_ResultsWriteLowFirst()
    {
        var vm = Prog(Op(0x200, C(1), R(0), R(1)), Op(0x210, R(1), R(0), R(1), R(0), R(2), R(3)), Op(0x201, R(3), R(2), R(4)),
                      Op(0x203, C(0x40400000), R(5), R(6)), Op(0x204, R(6), R(5), R(7)));
        Assert.Equal(new uint[] {0u, 0x3FF00000u}, new[] { Word(vm, 0), Word(vm, 1) });   // 1.0 = 3FF00000:00000000
        Assert.Equal(new uint[] {0u, 0x40000000u, 2u}, new[] { Word(vm, 2), Word(vm, 3), Word(vm, 4) });
        Assert.Equal(0x40400000u, Word(vm, 7));
    }

    // ---- state: glk, save/restore, undo, restart, protect, random, verify ------------------------------------

    [Fact]
    public void GlkOpcode_PopsTheArgumentsAndStoresTheHostResult()
    {
        var host = new GlulxTestHost { OnGlk = (_, _, a) => a[0] + a[1] };
        Run(new GlulxImg().Start(Op(0x40, C(20), GOp.Sp), Op(0x40, C(10), GOp.Sp), Op(0x130, C(0x40), C(2), R(0)), Op(0x120)), host);
        var (sel, args) = Assert.Single(host.Calls);
        Assert.Equal(0x40u, sel);
        Assert.Equal(new uint[] { 10, 20 }, args);
    }

    [Fact]
    public void SaveRestore_RoundTripThroughTheHostStream()
    {
        var restoreBlock = Op(0x40, C(5), R(3));
        var tail = Op(0x124, C(7), R(4));
        var host = new GlulxTestHost();
        var vm = Run(new GlulxImg().Start(Op(0x123, C(7), R(1)), Op(0x24, R(1), C(-1), Skip(restoreBlock.Length + tail.Length)), restoreBlock, tail, Op(0x40, C(9), R(5)), Op(0x120)), host);
        Assert.Equal(0xFFFFFFFFu, Word(vm, 1));   // continues after save with -1
        Assert.Equal(0u, Word(vm, 3));            // RAM is back to the saved state
        Assert.Equal(9u, Word(vm, 5));
        Assert.StartsWith("FORM", System.Text.Encoding.ASCII.GetString(host.Streams[7], 0, 4));
    }

    [Fact]
    public void Restore_FromAnUnknownOrForeignStream_Fails()
    {
        var host = new GlulxTestHost();
        host.Streams[8] = "FORM\0\0\0\x04IFZS"u8.ToArray();
        var vm = Run(new GlulxImg().Start(Op(0x124, C(99), R(0)), Op(0x124, C(8), R(1)), Op(0x120)), host);
        Assert.Equal(new uint[] {1u, 1u}, new[] { Word(vm, 0), Word(vm, 1) });
    }

    [Fact]
    public void SaveUndo_RestoreUndo_AndHasundo()
    {
        var block = Op(0x40, C(5), R(3));
        var vm = Prog(Op(0x128, R(0)), Op(0x125, R(1)), Op(0x24, R(1), C(-1), Skip(block.Length + Op(0x126, R(4)).Length)), block, Op(0x126, R(4)), Op(0x128, R(5)));
        Assert.Equal(1u, Word(vm, 0));            // no undo state yet
        Assert.Equal(0xFFFFFFFFu, Word(vm, 1));
        Assert.Equal(0u, Word(vm, 3));
        Assert.Equal(1u, Word(vm, 5));            // the state was consumed
    }

    [Fact]
    public void Restart_ResetsMemory_ExceptTheProtectedRange()
    {
        var block = Op(0x40, C(1), R(0));
        var vm = Prog(Op(0x127, C(0x400), C(4)), Op(0x23, R(0), Skip(block.Length + Op(0x122).Length)), block, Op(0x122), Op(0x40, C(1), R(1)));
        Assert.Equal(1u, Word(vm, 0));
        Assert.Equal(1u, Word(vm, 1));
    }

    [Fact]
    public void Random_IsDeterministicAfterSetrandom()
    {
        uint One() => Word(Prog(Op(0x111, C(5)), Op(0x110, C(1000), R(0))), 0);
        Assert.Equal(One(), One());
        var vm = Prog(Op(0x111, C(5)), Op(0x110, C(-10), R(0)), Op(0x110, C(1), R(1)));
        Assert.InRange((int)Word(vm, 0), -9, 0);
        Assert.Equal(0u, Word(vm, 1));
    }

    [Fact]
    public void Verify_ChecksTheImageChecksum()
    {
        var good = new GlulxImg().Start(Op(0x121, R(0)), Op(0x120)).Finish();
        var vm = new GlulxVm(good, new GlulxTestHost()); vm.Run();
        Assert.Equal(0u, Word(vm, 0));
        var bad = (byte[])good.Clone();
        bad[0x300] ^= 0xFF;
        vm = new GlulxVm(bad, new GlulxTestHost()); vm.Run();
        Assert.Equal(1u, Word(vm, 0));
    }

    [Fact]
    public void Loading_RejectsBadMagicOrVersion_UnknownOpcodeIsFatal()
    {
        var img = new GlulxImg().Start(Op(0x120)).Finish();
        var bad = (byte[])img.Clone(); bad[0] = (byte)'X';
        Assert.Throws<GlulxException>(() => new GlulxVm(bad, new GlulxTestHost()));
        var future = (byte[])img.Clone(); future[5] = 4;
        Assert.Throws<GlulxException>(() => new GlulxVm(future, new GlulxTestHost()));
        Assert.True(GlulxVm.IsAcceptedImage(img));
        Assert.Throws<GlulxException>(() => Run(new GlulxImg().Start(Op(0x7F))));
    }
}
