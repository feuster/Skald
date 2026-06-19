using Skald.Memory;
using Skald.Objects;
using Xunit;

namespace Skald.Tests;

public sealed class ObjectTreeTests
{
    // ── Story builder ─────────────────────────────────────────────────────
    // v3 object table layout:
    //   PropDefaults: 31 × 2 = 62 bytes
    //   Object entry (9 bytes): attrs(4) + parent(1) + sibling(1) + child(1) + propAddr(2)
    // We place the object table at 0x0100, property tables at 0x0200+

    private static MemoryManager MakeV3Story(Action<byte[]> setup)
    {
        var story = new byte[0x0400];
        story[0x00] = 3;
        story[0x0E] = 0x03; story[0x0F] = 0x00;  // StaticMemBase = 0x0300
        story[0x0A] = 0x01; story[0x0B] = 0x00;  // ObjectTableAddr = 0x0100
        setup(story);
        return MemoryManager.Load(story).Value!;
    }

    // Object table: 31×2 prop defaults + entries
    private const int PropDefaultsSize = 62;   // 31 × 2
    private const int ObjTableBase     = 0x0100;
    private const int EntryBase        = ObjTableBase + PropDefaultsSize;  // 0x013E
    private const int EntrySize        = 9;

    // Byte offsets within a v3 entry (after attrs)
    private const int ParentOff  = 4;
    private const int SiblingOff = 5;
    private const int ChildOff   = 6;
    private const int PropAddrOff = 7;

    private static void SetObj(byte[] story, int obj,
        byte parent, byte sibling, byte child,
        byte attr0 = 0, byte attr1 = 0, byte attr2 = 0, byte attr3 = 0,
        ushort propAddr = 0)
    {
        var addr = EntryBase + (obj - 1) * EntrySize;
        story[addr + 0] = attr0; story[addr + 1] = attr1;
        story[addr + 2] = attr2; story[addr + 3] = attr3;
        story[addr + ParentOff]  = parent;
        story[addr + SiblingOff] = sibling;
        story[addr + ChildOff]   = child;
        story[addr + PropAddrOff]     = (byte)(propAddr >> 8);
        story[addr + PropAddrOff + 1] = (byte)(propAddr & 0xFF);
    }

    // ── Tree navigation ───────────────────────────────────────────────────

    [Fact]
    public void GetParent_ReturnsCorrectObject()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);  // room
            SetObj(s, 2, parent: 1, sibling: 0, child: 0);  // item in room
        });
        var tree = new ObjectTree(mem);
        Assert.Equal(1, tree.GetParent(2));
    }

    [Fact]
    public void GetChild_ReturnsFirstChild()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);
            SetObj(s, 2, parent: 1, sibling: 3, child: 0);
            SetObj(s, 3, parent: 1, sibling: 0, child: 0);
        });
        var tree = new ObjectTree(mem);
        Assert.Equal(2, tree.GetChild(1));
    }

    [Fact]
    public void GetSibling_ReturnsNextSibling()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);
            SetObj(s, 2, parent: 1, sibling: 3, child: 0);
            SetObj(s, 3, parent: 1, sibling: 0, child: 0);
        });
        var tree = new ObjectTree(mem);
        Assert.Equal(3, tree.GetSibling(2));
    }

    [Fact]
    public void Object0_AllOpsReturnZeroOrFalse()
    {
        var mem  = MakeV3Story(_ => {});
        var tree = new ObjectTree(mem);
        Assert.Equal(0, tree.GetParent(0));
        Assert.Equal(0, tree.GetChild(0));
        Assert.Equal(0, tree.GetSibling(0));
        Assert.False(tree.TestAttribute(0, 5));
    }

    // ── Attributes ────────────────────────────────────────────────────────

    [Fact]
    public void TestAttribute_Bit0_HighBytFirst()
    {
        // attr 0 = bit 7 of byte 0
        var mem = MakeV3Story(s => SetObj(s, 1, 0, 0, 0, attr0: 0x80));
        var tree = new ObjectTree(mem);
        Assert.True(tree.TestAttribute(1, 0));
        Assert.False(tree.TestAttribute(1, 1));
    }

    [Fact]
    public void SetAttribute_ThenTest()
    {
        var mem  = MakeV3Story(s => SetObj(s, 1, 0, 0, 0));
        var tree = new ObjectTree(mem);
        tree.SetAttribute(1, 10);
        Assert.True(tree.TestAttribute(1, 10));
    }

    [Fact]
    public void ClearAttribute_RemovesBit()
    {
        var mem  = MakeV3Story(s => SetObj(s, 1, 0, 0, 0, attr0: 0xFF));
        var tree = new ObjectTree(mem);
        tree.ClearAttribute(1, 0);
        Assert.False(tree.TestAttribute(1, 0));
        Assert.True(tree.TestAttribute(1, 1));   // other bits intact
    }

    // ── InsertObject / RemoveObject ───────────────────────────────────────

    [Fact]
    public void InsertObject_BecomesFirstChild()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);
            SetObj(s, 2, parent: 1, sibling: 0, child: 0);
            SetObj(s, 3, parent: 0, sibling: 0, child: 0);  // will be inserted
        });
        var tree = new ObjectTree(mem);
        tree.InsertObject(3, 1);
        Assert.Equal(1, tree.GetParent(3));
        Assert.Equal(3, tree.GetChild(1));         // 3 is now first child
        Assert.Equal(2, tree.GetSibling(3));       // old first child is sibling
    }

    [Fact]
    public void RemoveObject_DetachesFromParent()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);
            SetObj(s, 2, parent: 1, sibling: 0, child: 0);
        });
        var tree = new ObjectTree(mem);
        tree.RemoveObject(2);
        Assert.Equal(0, tree.GetParent(2));
        Assert.Equal(0, tree.GetChild(1));   // parent's child link cleared
    }

    [Fact]
    public void RemoveObject_MiddleSibling_SiblingChainIntact()
    {
        var mem = MakeV3Story(s => {
            SetObj(s, 1, parent: 0, sibling: 0, child: 2);
            SetObj(s, 2, parent: 1, sibling: 3, child: 0);
            SetObj(s, 3, parent: 1, sibling: 0, child: 0);
        });
        var tree = new ObjectTree(mem);
        tree.RemoveObject(2);   // remove first child
        Assert.Equal(3, tree.GetChild(1));   // 3 becomes first child
    }

    // ── Property defaults ─────────────────────────────────────────────────

    [Fact]
    public void GetProperty_NoProperty_ReturnsDefault()
    {
        // Set property default 5 = 0x1234
        var mem = MakeV3Story(s => {
            // Property defaults at ObjTableBase; prop 5 is at offset (5-1)*2 = 8
            s[ObjTableBase + 8] = 0x12; s[ObjTableBase + 9] = 0x34;
            // Object 1 with a property table that has no property 5
            // Place a minimal prop table at 0x0200: name_len=0, no properties, terminator=0
            s[0x0200] = 0x00;  // name length = 0 words
            s[0x0201] = 0x00;  // terminator
            SetObj(s, 1, 0, 0, 0, propAddr: 0x0200);
        });
        var tree = new ObjectTree(mem);
        Assert.Equal(0x1234, tree.GetProperty(1, 5));
    }
}
