using Skald.Memory;

namespace Skald.Objects;

/// <summary>
/// Z-Machine object tree (Z-Machine Standard 1.1 §12).
///
/// v3:  max 255 objects, 32 attributes (4 bytes), 31 properties, 9-byte object entries
/// v4+: max 65535 objects, 48 attributes (6 bytes), 63 properties, 14-byte object entries
///
/// Object 0 is the null object — all operations on it return safe zero defaults.
/// </summary>
public sealed class ObjectTree
{
    private readonly MemoryManager _mem;
    private readonly int           _objTableAddr;
    private readonly bool          _isV3;

    private int AttrBytes    => _isV3 ? 4 : 6;
    private int EntrySize    => _isV3 ? 9 : 14;
    private int PropDefaults => _isV3 ? 31 : 63;

    private int ParentOffset  => AttrBytes;
    private int SiblingOffset => AttrBytes + (_isV3 ? 1 : 2);
    private int ChildOffset   => AttrBytes + (_isV3 ? 2 : 4);
    private int PropAddrOff   => AttrBytes + (_isV3 ? 3 : 6);

    public ObjectTree(MemoryManager mem)
    {
        _mem          = mem;
        _objTableAddr = mem.Header.ObjectTableAddr;
        _isV3         = mem.Header.Version <= 3;
    }

    // ── Object entry address ──────────────────────────────────────────────

    private int EntryAddr(int obj)
    {
        var defsSize = PropDefaults * 2;
        return _objTableAddr + defsSize + (obj - 1) * EntrySize;
    }

    // ── Tree links ────────────────────────────────────────────────────────

    public int GetParent(int obj)
    {
        if (obj == 0) return 0;
        return _isV3
            ? _mem.ReadByte(EntryAddr(obj) + ParentOffset).OrDefault(0)
            : _mem.ReadWord(EntryAddr(obj) + ParentOffset).OrDefault(0);
    }

    public int GetSibling(int obj)
    {
        if (obj == 0) return 0;
        return _isV3
            ? _mem.ReadByte(EntryAddr(obj) + SiblingOffset).OrDefault(0)
            : _mem.ReadWord(EntryAddr(obj) + SiblingOffset).OrDefault(0);
    }

    public int GetChild(int obj)
    {
        if (obj == 0) return 0;
        return _isV3
            ? _mem.ReadByte(EntryAddr(obj) + ChildOffset).OrDefault(0)
            : _mem.ReadWord(EntryAddr(obj) + ChildOffset).OrDefault(0);
    }

    private void SetParent(int obj, int val)
    {
        if (obj == 0) return;
        if (_isV3) _mem.WriteByte(EntryAddr(obj) + ParentOffset,  (byte)val);
        else       _mem.WriteWord(EntryAddr(obj) + ParentOffset, (ushort)val);
    }

    private void SetSibling(int obj, int val)
    {
        if (obj == 0) return;
        if (_isV3) _mem.WriteByte(EntryAddr(obj) + SiblingOffset,  (byte)val);
        else       _mem.WriteWord(EntryAddr(obj) + SiblingOffset, (ushort)val);
    }

    private void SetChild(int obj, int val)
    {
        if (obj == 0) return;
        if (_isV3) _mem.WriteByte(EntryAddr(obj) + ChildOffset,  (byte)val);
        else       _mem.WriteWord(EntryAddr(obj) + ChildOffset, (ushort)val);
    }

    // ── Attributes ────────────────────────────────────────────────────────

    public bool TestAttribute(int obj, int attr)
    {
        if (obj == 0) return false;
        return (_mem.ReadByte(EntryAddr(obj) + attr / 8).OrDefault(0) & (0x80 >> (attr % 8))) != 0;
    }

    public void SetAttribute(int obj, int attr)
    {
        if (obj == 0) return;
        var addr = EntryAddr(obj) + attr / 8;
        _mem.WriteByte(addr, (byte)(_mem.ReadByte(addr).OrDefault(0) | (0x80 >> (attr % 8))));
    }

    public void ClearAttribute(int obj, int attr)
    {
        if (obj == 0) return;
        var addr = EntryAddr(obj) + attr / 8;
        _mem.WriteByte(addr, (byte)(_mem.ReadByte(addr).OrDefault(0) & ~(0x80 >> (attr % 8))));
    }

    // ── Property table address ────────────────────────────────────────────

    /// <summary>Returns the byte address of the property table for obj, or 0.</summary>
    public int GetPropTableAddr(int obj)
    {
        if (obj == 0) return 0;
        return _mem.ReadWord(EntryAddr(obj) + PropAddrOff).OrDefault(0);
    }

    // ── Properties ────────────────────────────────────────────────────────

    private (int addr, int len) FindProp(int obj, int propNum)
    {
        if (obj == 0) return (0, 0);

        var ptr = GetPropTableAddr(obj);
        if (ptr == 0) return (0, 0);

        // Skip short name
        var nameLen = _mem.ReadByte(ptr).OrDefault(0);
        ptr += 1 + nameLen * 2;

        while (true)
        {
            var sizeByte = _mem.ReadByte(ptr).OrDefault(0);
            if (sizeByte == 0) return (0, 0);

            int num, len;
            if (_isV3)
            {
                num = sizeByte & 0x1F;
                len = (sizeByte >> 5) + 1;
                ptr++;
            }
            else if ((sizeByte & 0x80) != 0)
            {
                num = sizeByte & 0x3F;
                var b2 = _mem.ReadByte(ptr + 1).OrDefault(0);
                len = b2 & 0x3F;
                if (len == 0) len = 64;
                ptr += 2;
            }
            else
            {
                num = sizeByte & 0x3F;
                len = (sizeByte & 0x40) != 0 ? 2 : 1;
                ptr++;
            }

            if (num == propNum) return (ptr, len);
            if (num < propNum)  return (0, 0);   // properties stored descending
            ptr += len;
        }
    }

    public ushort GetProperty(int obj, int propNum)
    {
        if (obj == 0) return 0;
        var (addr, len) = FindProp(obj, propNum);
        if (addr == 0)
            return _mem.ReadWord(_objTableAddr + (propNum - 1) * 2).OrDefault(0);
        return len == 1
            ? _mem.ReadByte(addr).OrDefault(0)
            : _mem.ReadWord(addr).OrDefault(0);
    }

    public int GetPropertyAddr(int obj, int propNum)
    {
        if (obj == 0) return 0;
        return FindProp(obj, propNum).addr;
    }

    public int GetPropertyLen(int propDataAddr)
    {
        if (propDataAddr == 0) return 0;
        var sizeByte = _mem.ReadByte(propDataAddr - 1).OrDefault(0);
        if (_isV3) return (sizeByte >> 5) + 1;
        if ((sizeByte & 0x80) != 0)
        {
            var len = sizeByte & 0x3F;
            return len == 0 ? 64 : len;
        }
        return (sizeByte & 0x40) != 0 ? 2 : 1;
    }

    public int GetNextProperty(int obj, int propNum)
    {
        if (obj == 0) return 0;
        var ptr = GetPropTableAddr(obj);
        if (ptr == 0) return 0;

        var nameLen = _mem.ReadByte(ptr).OrDefault(0);
        ptr += 1 + nameLen * 2;

        while (true)
        {
            var sizeByte = _mem.ReadByte(ptr).OrDefault(0);
            if (sizeByte == 0) return 0;

            int num, len;
            if (_isV3)
            {
                num = sizeByte & 0x1F;
                len = (sizeByte >> 5) + 1;
                ptr++;
            }
            else if ((sizeByte & 0x80) != 0)
            {
                num = sizeByte & 0x3F;
                var b2 = _mem.ReadByte(ptr + 1).OrDefault(0);
                len = b2 & 0x3F;
                if (len == 0) len = 64;
                ptr += 2;
            }
            else
            {
                num = sizeByte & 0x3F;
                len = (sizeByte & 0x40) != 0 ? 2 : 1;
                ptr++;
            }

            if (propNum == 0) return num;
            if (num == propNum)
            {
                ptr += len;
                var next = _mem.ReadByte(ptr).OrDefault(0);
                if (next == 0) return 0;
                return _isV3 ? next & 0x1F : next & 0x3F;
            }
            if (num < propNum) return 0;
            ptr += len;
        }
    }

    public Result SetProperty(int obj, int propNum, ushort value)
    {
        if (obj == 0) return Result.Fail("SetProperty: object 0 is the null object.");
        var (addr, len) = FindProp(obj, propNum);
        if (addr == 0) return Result.Fail($"SetProperty: object {obj} has no property {propNum}.");
        return len == 1 ? _mem.WriteByte(addr, (byte)value) : _mem.WriteWord(addr, value);
    }

    // ── Tree manipulation ─────────────────────────────────────────────────

    public void RemoveObject(int obj)
    {
        if (obj == 0) return;
        var parent = GetParent(obj);
        if (parent == 0) return;

        var child = GetChild(parent);
        if (child == obj)
        {
            SetChild(parent, GetSibling(obj));
        }
        else
        {
            var prev = child;
            while (prev != 0 && GetSibling(prev) != obj)
                prev = GetSibling(prev);
            if (prev != 0) SetSibling(prev, GetSibling(obj));
        }

        SetParent(obj, 0);
        SetSibling(obj, 0);
    }

    public void InsertObject(int obj, int dest)
    {
        if (obj == 0) return;
        RemoveObject(obj);
        SetParent(obj, dest);
        SetSibling(obj, GetChild(dest));
        SetChild(dest, obj);
    }
}
