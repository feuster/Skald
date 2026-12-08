using Skald.CPU;
using Xunit;

namespace Skald.Tests;

public sealed class ZStackTests
{
    // ── Evaluation stack ──────────────────────────────────────────────────

    [Fact]
    public void Push_Then_Pop_ReturnsValue()
    {
        var s = new ZStack();
        s.Push(0xABCD);
        Assert.Equal(0xABCD, s.Pop());
    }

    [Fact]
    public void Pop_EmptyStack_Throws()
    {
        var s = new ZStack();
        Assert.Throws<InvalidOperationException>(() => s.Pop());
    }

    [Fact]
    public void Peek_DoesNotRemoveValue()
    {
        var s = new ZStack();
        s.Push(42);
        Assert.Equal(42, s.Peek());
        Assert.Equal(1, s.EvalDepth);
    }

    [Fact]
    public void EvalDepth_TracksCorrectly()
    {
        var s = new ZStack();
        Assert.Equal(0, s.EvalDepth);
        s.Push(1); s.Push(2);
        Assert.Equal(2, s.EvalDepth);
        s.Pop();
        Assert.Equal(1, s.EvalDepth);
    }

    [Fact]
    public void Push_Overflow_Throws()
    {
        var s = new ZStack();
        Assert.Throws<InvalidOperationException>(() =>
        {
            for (var i = 0; i < 1025; i++) s.Push(0);
        });
    }

    // ── Call frames ───────────────────────────────────────────────────────

    [Fact]
    public void PushFrame_Then_PopFrame_RestoresEvalStack()
    {
        var s = new ZStack();
        s.Push(0x1111);           // eval value before call
        s.PushFrame(0xDEAD, 0x05, 2, 3);
        s.Push(0x2222);           // eval value inside call
        var frame = s.PopFrame();

        Assert.Equal(0xDEAD, frame.ReturnPC);
        Assert.Equal(0x05,   frame.StoreVariable);
        Assert.Equal(2,      frame.ArgumentCount);
        Assert.Equal(3,      frame.Locals.Length);
        // Eval stack should be back to 1 (the pre-call value)
        Assert.Equal(1, s.EvalDepth);
        Assert.Equal(0x1111, s.Pop());
    }

    [Fact]
    public void HasFrames_FalseWhenEmpty()
    {
        Assert.False(new ZStack().HasFrames);
    }

    [Fact]
    public void HasFrames_TrueAfterPush()
    {
        var s = new ZStack();
        s.PushFrame(0, 0, 0, 0);
        Assert.True(s.HasFrames);
    }

    [Fact]
    public void GetLocal_SetLocal_RoundTrip()
    {
        var s = new ZStack();
        s.PushFrame(0, 0, 0, 5);
        s.SetLocal(3, 0xBEEF);
        Assert.Equal(0xBEEF, s.GetLocal(3));
    }

    [Fact]
    public void GetLocal_OutOfRange_Throws()
    {
        var s = new ZStack();
        s.PushFrame(0, 0, 0, 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetLocal(3));
    }

    [Fact]
    public void Reset_ClearsEvalAndFrames()
    {
        var s = new ZStack();
        s.Push(1); s.Push(2);
        s.PushFrame(100, 1, 1, 2);
        s.Reset();
        Assert.Equal(0, s.EvalDepth);
        Assert.Equal(0, s.FrameDepth);
        Assert.False(s.HasFrames);
    }

    [Fact]
    public void NestedFrames_DepthTracked()
    {
        var s = new ZStack();
        s.PushFrame(0x100, 1, 0, 0);
        s.PushFrame(0x200, 2, 0, 0);
        Assert.Equal(2, s.FrameDepth);
        s.PopFrame();
        Assert.Equal(1, s.FrameDepth);
    }

    [Fact]
    public void PopFrame_EmptyStack_Throws()
    {
        var s = new ZStack();
        Assert.Throws<InvalidOperationException>(() => s.PopFrame());
    }

    [Fact]
    public void CurrentFrame_NoFrame_Throws()
    {
        var s = new ZStack();
        Assert.Throws<InvalidOperationException>(() => _ = s.CurrentFrame.ReturnPC);
    }

    [Fact]
    public void SerialiseFrames_EmptyStack_ReturnsEmpty()
    {
        Assert.Empty(new ZStack().SerialiseFrames());
    }

    [Fact]
    public void SerialiseDeserialise_RoundTrip_SingleFrame()
    {
        var s = new ZStack();
        s.PushFrame(0xABCDEF, 0x03, 2, 3);
        s.SetLocal(1, 0x0011);
        s.SetLocal(2, 0x0022);
        s.SetLocal(3, 0x0033);
        s.Push(0xBEEF);   // eval value inside frame

        var bytes = s.SerialiseFrames();

        var s2 = new ZStack();
        var r  = s2.DeserialiseFrames(bytes);
        Assert.True(r.IsOk);

        Assert.Equal(1, s2.FrameDepth);
        Assert.Equal(0xABCDEF, s2.CurrentFrame.ReturnPC);
        Assert.Equal(0x03,     s2.CurrentFrame.StoreVariable);
        Assert.Equal(2,        s2.CurrentFrame.ArgumentCount);
        Assert.Equal(0x0011,   s2.GetLocal(1));
        Assert.Equal(0x0022,   s2.GetLocal(2));
        Assert.Equal(0x0033,   s2.GetLocal(3));
        Assert.Equal(1,        s2.EvalDepth);
        Assert.Equal(0xBEEF,   s2.Pop());
    }

    [Fact]
    public void SerialiseDeserialise_RoundTrip_NestedFrames()
    {
        var s = new ZStack();
        s.PushFrame(0x001000, 0x01, 1, 1);
        s.SetLocal(1, 0xAAAA);
        s.Push(0x1111);

        s.PushFrame(0x002000, 0x02, 0, 2);
        s.SetLocal(1, 0xBBBB);
        s.SetLocal(2, 0xCCCC);
        s.Push(0x2222);
        s.Push(0x3333);

        var bytes = s.SerialiseFrames();

        var s2 = new ZStack();
        Assert.True(s2.DeserialiseFrames(bytes).IsOk);
        Assert.Equal(2, s2.FrameDepth);

        // Pop top frame — its eval values (0x2222, 0x3333) are discarded
        var f2 = s2.PopFrame();
        Assert.Equal(0x002000, f2.ReturnPC);
        Assert.Equal(1, s2.EvalDepth);   // only outer frame's eval value (0x1111) remains
        s2.Pop();

        // Pop outer frame
        Assert.Equal(1, s2.FrameDepth);
        Assert.Equal(0xAAAA, s2.GetLocal(1));
    }

    [Fact]
    public void Serialise_UsesQuetzalFrameLayout()
    {
        // Quetzal 1.4 §4.4: flags bits 0-3 = locals, bit 4 = discard; byte 6 = mask of supplied arguments
        var s = new ZStack();
        s.PushFrame(0x012345, 0x07, 2, 3);
        s.PushFrame(0x020000, 0xFF, 1, 0);   // call_vn: discard result
        var b = s.SerialiseFrames();
        Assert.Equal(new byte[] { 0x01, 0x23, 0x45, 0x03, 0x07, 0x03, 0x00, 0x00 }, b[..8]);
        Assert.Equal(new byte[] { 0x02, 0x00, 0x00, 0x10, 0x00, 0x01, 0x00, 0x00 }, b[14..22]);
        Assert.Equal(22, b.Length);
    }

    [Fact]
    public void SerialiseDeserialise_DummyFrame_KeepsEvalOutsideRoutines()
    {
        // V1-5: values pushed outside any routine live in a leading all-zero frame (Quetzal 1.4 §4.11)
        var s = new ZStack();
        s.Push(0x1234);
        s.PushFrame(0x001000, 0x01, 0, 1);
        s.Push(0x5678);
        var b = s.SerialiseFrames(dummyFrame: true);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0x00, 0x01, 0x12, 0x34 }, b[..10]);

        var s2 = new ZStack();
        Assert.True(s2.DeserialiseFrames(b, dummyFrame: true).IsOk);
        Assert.Equal(1, s2.FrameDepth);
        Assert.Equal(0x5678, s2.Pop());
        s2.PopFrame();
        Assert.Equal(0x1234, s2.Pop());
    }

    [Fact]
    public void Deserialise_LegacySkaldLayout_StillLoads()
    {
        // Saves written before the fix: flags nibble = arg count, byte 6 = local count, no dummy frame
        var legacy = new byte[]
        {
            0x00, 0x10, 0x00,   // returnPC
            0x01,               // legacy: 1 argument
            0x03,               // store variable
            0x02,               // legacy: 2 locals (as Quetzal arg mask 0b10 invalid -> fallback)
            0x00, 0x00,
            0xAA, 0xAA, 0xBB, 0xBB,
        };
        var s = new ZStack();
        Assert.True(s.DeserialiseFrames(legacy, dummyFrame: true).IsOk);
        Assert.Equal(1, s.CurrentFrame.ArgumentCount);
        Assert.Equal(0xAAAA, s.GetLocal(1));
        Assert.Equal(0xBBBB, s.GetLocal(2));
    }

    [Fact]
    public void Deserialise_FrameValidator_RejectsImplausibleFrames()
    {
        var s = new ZStack();
        s.PushFrame(0x001000, 0x01, 0, 0);
        var b = s.SerialiseFrames();
        Assert.False(new ZStack().DeserialiseFrames(b, frameValid: (pc, sv) => false).IsOk);
        Assert.True(new ZStack().DeserialiseFrames(b, frameValid: (pc, sv) => pc == 0x001000 && sv == 0x01).IsOk);
    }

    [Fact]
    public void Deserialise_EmptyBytes_EmptyStack()
    {
        var s = new ZStack();
        var r = s.DeserialiseFrames(Array.Empty<byte>());
        Assert.True(r.IsOk);
        Assert.Equal(0, s.FrameDepth);
    }

    [Fact]
    public void Deserialise_DiscardFlag_SetsStoreVarToFF()
    {
        var s = new ZStack();
        // Build a minimal Stks frame manually with discard bit set
        var stks = new byte[]
        {
            0x00, 0x10, 0x00,   // returnPC = 0x001000
            0x10,               // flags: bit4=discard, argCount=0
            0x05,               // storeVar (should be overridden to 0xFF)
            0x00,               // localCount = 0
            0x00, 0x00,         // evalCount = 0
        };
        var r = s.DeserialiseFrames(stks);
        Assert.True(r.IsOk);
        Assert.Equal(0xFF, s.CurrentFrame.StoreVariable);
    }
}
