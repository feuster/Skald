namespace Skald.Glulx;

public sealed partial class GlulxVm
{
    // ---- memory size and allocation heap (spec 2.8, 2.9) -------------------------------------------------------

    uint heapStart;                                  // 0 = heap inactive
    readonly List<(uint addr, uint len)> blocks = [];
    const uint MaxMemory = 1u << 30;

    static uint Round256(uint v) => (uint)(((ulong)v + 255) & ~255UL);

    uint SetMemSize(uint newSize)
    {
        if (heapStart != 0 || (newSize & 0xFF) != 0 || newSize < origEndMem || newSize > MaxMemory) return 1;
        Array.Resize(ref mem, (int)newSize);
        return 0;
    }

    uint Malloc(uint len)
    {
        if (len == 0 || len > MaxMemory) return 0;
        if (heapStart == 0) heapStart = (uint)mem.Length;
        // first fit between the extant blocks, else at the end of the last one (growing the memory map)
        blocks.Sort((a, b) => a.addr.CompareTo(b.addr));
        var addr = heapStart;
        foreach (var (a, l) in blocks)
        {
            if (a - addr >= len) break;
            addr = a + l;
        }
        if ((ulong)addr + len > MaxMemory) { if (blocks.Count == 0) heapStart = 0; return 0; }
        var end = addr + len;
        if (end > mem.Length) Array.Resize(ref mem, (int)Round256(end));
        blocks.Add((addr, len));
        return addr;
    }

    void Mfree(uint addr)
    {
        var i = blocks.FindIndex(b => b.addr == addr);
        if (i < 0) throw new GlulxException($"mfree of an address that is not an allocated block: {addr:X8}.");
        blocks.RemoveAt(i);
        if (blocks.Count == 0)
        {
            Array.Resize(ref mem, (int)heapStart);
            heapStart = 0;
        }
    }

    // ---- save, restore, undo -----------------------------------------------------------------------------------

    sealed record Snapshot(byte[] Ram, uint MemSize, byte[] Stack, uint HeapStart, (uint addr, uint len)[] Blocks);

    readonly List<Snapshot> undo = [];
    const int MaxUndo = 16;

    Snapshot Capture() => new(mem[(int)ramStart..], (uint)mem.Length, stack[..(int)sp], heapStart, [.. blocks]);

    void Apply(Snapshot s)
    {
        // the protected range keeps its current contents; the part beyond the current map (shrunk by setmemsize) counts as zeros
        byte[]? keep = null;
        if (protectLen > 0 && protectStart < mem.Length)
        {
            keep = new byte[protectLen];
            Array.Copy(mem, (long)protectStart, keep, 0, (long)Math.Min(protectLen, (ulong)(mem.Length - protectStart)));
        }
        else if (protectLen > 0) keep = new byte[protectLen];
        var n = (int)s.MemSize;
        if (mem.Length != n) Array.Resize(ref mem, n);
        Array.Copy(s.Ram, 0, mem, ramStart, s.Ram.Length);
        if (keep is not null && protectStart < mem.Length)
            Array.Copy(keep, 0, mem, (long)protectStart, (long)Math.Min((ulong)keep.Length, (ulong)(mem.Length - protectStart)));
        Array.Copy(s.Stack, stack, s.Stack.Length);
        sp = (uint)s.Stack.Length;
        heapStart = s.HeapStart;
        blocks.Clear(); blocks.AddRange(s.Blocks);
    }

    /// <summary>Common ending of restore/restoreundo: the stack ends with a call stub; pop it and store -1 where it says.</summary>
    void ResumeFromStub()
    {
        var (dt, da, spc, sfp) = PopStub();
        fp = sfp; LoadFrame(); pc = spc;
        StoreTo(dt, da, 0xFFFFFFFF);
    }

    uint SaveUndo()
    {
        PushStub(DT[0], DA[0], pc, fp);
        var snap = Capture();
        sp -= 16;
        undo.Add(snap);
        if (undo.Count > MaxUndo) undo.RemoveAt(0);
        return 0;
    }

    bool RestoreUndo()
    {
        if (undo.Count == 0) return false;
        var snap = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        Apply(snap);
        ResumeFromStub();
        return true;
    }

    // Quetzal-style save file (spec 1.8): IFhd = first 128 bytes of the game file, CMem = RAM XOR the original (run-length
    // coded) after the 4-byte memory size, MAll = heap, Stks = the stack with a call stub on top.

    uint SaveGame(uint stream)
    {
        PushStub(DT[1], DA[1], pc, fp);
        byte[] file;
        try { file = BuildSave(); }
        finally { sp -= 16; }
        return host.WriteSaveStream(stream, file) ? 0u : 1u;
    }

    bool RestoreGame(uint stream)
    {
        var data = host.ReadSaveStream(stream);
        if (data is null) return false;
        try
        {
            if (!ApplySave(data)) return false;
        }
        catch (Exception e) when (e is GlulxException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return false;
        }
        ResumeFromStub();
        return true;
    }

    byte OrigByte(uint a) => a < extStart && a < image.Length ? image[a] : (byte)0;

    byte[] BuildSave()
    {
        var o = new MemoryStream();
        void Chunk(string id, byte[] body)
        {
            o.Write(System.Text.Encoding.ASCII.GetBytes(id));
            Be32(o, (uint)body.Length);
            o.Write(body);
            if ((body.Length & 1) != 0) o.WriteByte(0);
        }
        var ihdr = new byte[128];
        Array.Copy(image, ihdr, Math.Min(128, image.Length));
        Chunk("IFhd", ihdr);

        var cm = new MemoryStream();
        Be32(cm, (uint)mem.Length);
        uint zeros = 0;
        for (var a = ramStart; a < mem.Length; a++)
        {
            var x = (byte)(mem[a] ^ OrigByte(a));
            if (x == 0) { zeros++; continue; }
            FlushZeros(cm, ref zeros);
            cm.WriteByte(x);
        }
        // trailing zero runs are left out (the reader keeps the original there)
        Chunk("CMem", cm.ToArray());

        var heap = new MemoryStream();
        if (heapStart != 0)
        {
            Be32(heap, heapStart); Be32(heap, (uint)blocks.Count);
            foreach (var (a, l) in blocks) { Be32(heap, a); Be32(heap, l); }
        }
        else { Be32(heap, 0); Be32(heap, 0); }
        Chunk("MAll", heap.ToArray());
        Chunk("Stks", stack[..(int)sp]);

        var body = o.ToArray();
        var f = new MemoryStream();
        f.Write("FORM"u8);
        Be32(f, (uint)body.Length + 4);
        f.Write("IFZS"u8);
        f.Write(body);
        return f.ToArray();
    }

    static void FlushZeros(Stream s, ref uint zeros)
    {
        while (zeros > 0)
        {
            var n = Math.Min(zeros, 256u);
            s.WriteByte(0); s.WriteByte((byte)(n - 1));
            zeros -= n;
        }
    }

    static void Be32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }

    bool ApplySave(byte[] d)
    {
        if (d.Length < 12 || !d.AsSpan(0, 4).SequenceEqual("FORM"u8) || !d.AsSpan(8, 4).SequenceEqual("IFZS"u8)) return false;
        byte[]? ifhd = null, cmem = null, umem = null, mall = null, stks = null;
        for (var p = 12; p + 8 <= d.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(d, p, 4);
            var len = (int)((uint)d[p + 4] << 24 | (uint)d[p + 5] << 16 | (uint)d[p + 6] << 8 | d[p + 7]);
            if (len < 0 || p + 8 + len > d.Length) return false;
            var body = d[(p + 8)..(p + 8 + len)];
            switch (id) { case "IFhd": ifhd = body; break; case "CMem": cmem = body; break; case "UMem": umem = body; break; case "MAll": mall = body; break; case "Stks": stks = body; break; }
            p += 8 + len + (len & 1);
        }
        if (ifhd is null || stks is null || (cmem is null && umem is null)) return false;
        var expect = new byte[128];
        Array.Copy(image, expect, Math.Min(128, image.Length));
        if (ifhd.Length != 128 || !ifhd.AsSpan().SequenceEqual(expect)) return false;
        if (stks.Length > stack.Length || (stks.Length & 3) != 0) return false;

        var src = cmem ?? umem!;
        if (src.Length < 4) return false;
        var memSize = (uint)src[0] << 24 | (uint)src[1] << 16 | (uint)src[2] << 8 | src[3];
        if (memSize < origEndMem || memSize > MaxMemory || (memSize & 0xFF) != 0) return false;
        var ram = new byte[memSize - ramStart];
        for (var i = 0u; i < ram.Length; i++) ram[i] = OrigByte(ramStart + i);
        if (cmem is not null)
        {
            var q = 0u;
            for (var i = 4; i < cmem.Length; i++)
            {
                if (cmem[i] == 0)
                {
                    if (++i >= cmem.Length) return false;
                    q += (uint)cmem[i] + 1;
                }
                else
                {
                    if (q >= ram.Length) return false;
                    ram[q++] ^= cmem[i];
                }
            }
        }
        else
        {
            if (src.Length - 4 != ram.Length) return false;
            Array.Copy(src, 4, ram, 0, ram.Length);
        }

        uint hs = 0; var bl = new List<(uint, uint)>();
        if (mall is { Length: >= 8 })
        {
            hs = (uint)mall[0] << 24 | (uint)mall[1] << 16 | (uint)mall[2] << 8 | mall[3];
            var cnt = (uint)mall[4] << 24 | (uint)mall[5] << 16 | (uint)mall[6] << 8 | mall[7];
            if (mall.Length < 8 + 8 * cnt) return false;
            for (var i = 0u; i < cnt; i++)
            {
                var o = (int)(8 + 8 * i);
                bl.Add(((uint)mall[o] << 24 | (uint)mall[o + 1] << 16 | (uint)mall[o + 2] << 8 | mall[o + 3],
                        (uint)mall[o + 4] << 24 | (uint)mall[o + 5] << 16 | (uint)mall[o + 6] << 8 | mall[o + 7]));
            }
        }
        Apply(new Snapshot(ram, memSize, stks, hs, [.. bl]));
        return true;
    }
}
