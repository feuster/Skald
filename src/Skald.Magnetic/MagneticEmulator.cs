// Skald.Magnetic — C# port of the Magnetic Scrolls interpreter core (Generic/emu.c, Magnetic 2.3.1).
//
// Original: Magnetic - Magnetic Scrolls Interpreter
//   Written by Niclas Karlsson, David Kinder, Stefan Meier and Paul David Doherty
//   Copyright (C) 1997-2023  Niclas Karlsson
//   https://github.com/DavidKinder/Magnetic
//
// This program is free software; you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation; either version 2 of the
// License, or (at your option) any later version. This program is distributed in the hope that it
// will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or
// FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License (COPYING in this folder).
//
// Port notes: C pointers become (array, offset) pairs; the 68000 registers live big-endian in one
// byte array (D0-D7 at 0, A0-A7 at 32), exactly as emu.c addresses them through read_l/write_l.
// Animations (Magnetic Windows) are ported like the default build: the picture under its own name, its
// frames composed over it step by step (AnimationSteps). Music extraction is ported, playback is up to the host.

namespace Skald.Magnetic;

/// <summary>Callbacks the emulator needs from the host (ms_* functions of emu.c).</summary>
public interface IMagneticHost
{
    void PutChar(byte c);
    void StatusChar(byte c);
    void Flush();
    /// <summary>Next input character; 0 = undo, 1 = abort the opcode.</summary>
    byte GetChar(bool translateUndo);
    void ShowPicture(uint c, byte mode);
    /// <summary>Returns true on success. <paramref name="name"/> is null for Magnetic Windows games.</summary>
    bool SaveFile(string? name, byte[] data);
    /// <summary>Returns the saved block or null.</summary>
    byte[]? LoadFile(string? name, int size);
    void PlayMusic(byte[]? midi, int tempo) { }
    void Fatal(string text);
}

/// <summary>Decoded picture: one palette index (0-15) per pixel, 16 Amiga colours (0x0RGB, 3 bits each).</summary>
public sealed record MagneticPicture(int Width, int Height, byte[] Pixels, ushort[] Palette);

public sealed class MagneticEmulator
{
    const int MaxPictureSize = 0xC800;
    const string UndoOk = "\n[Previous turn undone.]", UndoFail = "\n[You can't \"undo\" what hasn't been done!]";

    readonly IMagneticHost _host;

    // ── machine state ─────────────────────────────────────────────────────
    readonly byte[] _regs = new byte[64];           // D0-D7, A0-A7 (big-endian)
    readonly byte[] _tmparg = new byte[4];
    uint _iCount, _stringSize, _rseed, _pc, _arg1i, _memSize;
    ushort _properties, _flSub, _flTab, _flSize, _fpTab, _fpSize;
    byte _z, _n, _c, _v, _byte1, _byte2, _regnr, _admode, _opsize;
    byte[] _a1B = [], _a2B = []; int _a1O, _a2O;      // arg1 / arg2
    bool _isReversible, _running;
    byte _lastchar, _version, _quickFlag;
    bool _sd;
    byte[] _code = [], _restart = [], _strings = [], _string2 = [], _dict = [];
    byte[] _decB = []; int _decO;                      // decode_table
    uint _undoPc, _undoSize;
    readonly byte[][] _undo = [[], []];
    readonly uint[][] _undoRegs = [new uint[18], new uint[18]];
    readonly byte[] _undoStat = new byte[2];
    // char_out / write_string statics
    bool _big, _period, _pipe; uint _offsetBak; byte _maskBak;

    // ── graphics / sound / hints ──────────────────────────────────────────
    byte _gfxVer;
    byte[]? _gfx;                 // whole graphics file
    int _gfx2HdrOff, _gfx2HSize;  // MaP2 header (offset into _gfx)
    byte[]? _snd; int _sndHSize;
    readonly byte[] _gfxBuf = new byte[MaxPictureSize];
    List<Hint>? _hints;

    // ── animation (emu.c without NO_ANIMATION); offsets point into _gfx ──
    const int MaxPositions = 20, MaxAnims = 200, MaxFrames = 20;
    readonly record struct AnimFrame(int Data, int DataSize, int Width, int Height, int Mask);   // Mask -1 = none
    readonly List<AnimFrame> _animFrames = [];
    readonly List<(int X, int Y, int Number)>[] _posTable = Enumerable.Range(0, MaxPositions).Select(_ => new List<(int, int, int)>()).ToArray();
    readonly (int Flag, int Count)[] _animTable = new (int, int)[MaxPositions];
    int _posTableSize, _cmdTable, _cmdIndex = -1, _posTableIndex = -1, _posTableMax = -1, _nextTable = 1;   // next_table is never reset, as in emu.c
    string _gfx2Name = "";
    MagneticPicture? _animBase;

    sealed record Hint(int NodeType, List<string> Content, ushort[] Links, ushort Parent);

    public MagneticEmulator(IMagneticHost host) => _host = host;

    public bool IsRunning => _running;
    public bool IsMagneticWindows => _version == 4;
    public byte Version => _version;
    public bool HasGraphics => _gfxVer != 0;
    public void Stop() => _running = false;
    /// <summary>Called after every restart (host or the game's RESTART command).</summary>
    public Action? Restarted { get; set; }
    public void Seed(uint seed) => _rseed = seed;

    void Fatal(string text) { _host.Fatal(text); _running = false; }   // ms_fatal: report and stop

    // ── helpers ───────────────────────────────────────────────────────────
    static uint RL(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
    static ushort RW(byte[] b, int o) => (ushort)(b[o] << 8 | b[o + 1]);
    static void WL(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
    static void WW(byte[] b, int o, ushort v) { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }
    static uint RL2(byte[] b, int o) => (uint)(b[o + 1] << 24 | b[o] << 16 | b[o + 3] << 8 | b[o + 2]);
    static ushort RW2(byte[] b, int o) => (ushort)(b[o + 1] << 8 | b[o]);

    int Eff(uint ptr)
    {
        if (_version < 4 && _memSize == 0x10000) return (int)(ptr & 0xffff);
        if (ptr >= _memSize) { Fatal("Outside memory experience"); return 0; }
        return (int)ptr;
    }

    uint RandEmu() { _rseed = 1103515245u * _rseed + 12345u; return _rseed & 0x7fffffff; }

    static int RegAlign(int off, int size) => size == 1 ? off + 2 : size == 0 ? off + 3 : off;

    uint ReadReg(int i, int s)
    {
        if (i > 15) { Fatal("invalid register in read_reg"); return 0; }
        int p = i * 4;
        return s switch { 0 => _regs[p + 3], 1 => RW(_regs, p + 2), _ => RL(_regs, p) };
    }

    void WriteReg(int i, int s, uint val)
    {
        if (i > 15) { Fatal("invalid register in write_reg"); return; }
        int p = i * 4;
        switch (s)
        {
            case 0: _regs[p + 3] = (byte)val; break;
            case 1: WW(_regs, p + 2, (ushort)val); break;
            default: WL(_regs, p, val); break;
        }
    }

    // ── loading ───────────────────────────────────────────────────────────
    /// <summary>ms_init: loads the story (.mag) plus optional graphics, hint and music files. False = not a Magnetic Scrolls story.</summary>
    public bool Init(byte[] mag, byte[]? gfx = null, byte[]? hnt = null, byte[]? snd = null)
    {
        _running = false;
        if (mag.Length < 42 || RL(mag, 0) != 0x4d615363 || RL(mag, 8) != 42) return false;   // MaSc
        _undoStat[0] = _undoStat[1] = 0;
        Seed((uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        FreeMem();
        _version = mag[13];
        uint codeSize = RL(mag, 14), string2Size = RL(mag, 22), dictSize = RL(mag, 26);
        _stringSize = RL(mag, 18);
        _undoSize = RL(mag, 34);
        _undoPc = RL(mag, 38);
        _memSize = _version < 4 && codeSize < 65536 ? 65536 : codeSize;
        if (_undoSize == 0) _undoSize = 8;
        _sd = dictSize != 0;
        long need = 42L + codeSize + _stringSize + string2Size + dictSize;
        if (mag.Length < need || _undoSize > _memSize) return false;

        _code = new byte[_memSize];
        int p = 42;
        Array.Copy(mag, p, _code, 0, codeSize); p += (int)codeSize;
        _restart = _code[..(int)_undoSize];
        // string + string3 of emu.c are one contiguous bank here (offsets >= MAX_STRING_SIZE simply continue)
        _strings = mag[p..(p + (int)_stringSize)]; p += (int)_stringSize;
        _string2 = mag[p..(p + (int)string2Size)]; p += (int)string2Size;
        _dict = _sd ? mag[p..(p + (int)dictSize)] : [];
        _undo[0] = new byte[_undoSize]; _undo[1] = new byte[_undoSize];
        uint dec = RL(mag, 30);
        if (dec >= _stringSize) { _decB = _string2; _decO = (int)(dec - _stringSize); }
        else { _decB = _strings; _decO = (int)dec; }

        ResetCpu();

        if (_version == 4)
        {
            if (hnt is not null) _hints = LoadHints(hnt);
            if (snd is not null && snd.Length >= 8 && RL(snd, 0) == 0x4D615364) { _snd = snd; _sndHSize = RW(snd, 4); }   // MaSd
        }
        if (gfx is not null && gfx.Length >= 8)
        {
            if (_version < 4 && RL(gfx, 0) == 0x4D615069) { _gfx = gfx; _gfxVer = 1; }               // MaPi
            else if (_version == 4 && RL(gfx, 0) == 0x4D615032)                                       // MaP2
            { _gfx = gfx; _gfxVer = 2; _gfx2HSize = RW(gfx, 4); _gfx2HdrOff = 6; }
        }
        return true;
    }

    /// <summary>ms_init(0,...): fast restart from the in-memory copy.</summary>
    public bool Restart()
    {
        _running = false;
        if (_restart.Length == 0) return false;
        Array.Copy(_restart, _code, _undoSize);
        _undoStat[0] = _undoStat[1] = 0;
        _host.ShowPicture(0, 0);
        ResetCpu();
        Restarted?.Invoke();
        return true;
    }

    void ResetCpu()
    {
        Array.Clear(_regs);
        WriteReg(8 + 7, 2, 0xfffe);   // stack pointer, -2 due to MS-DOS segments
        _pc = 0;
        _z = _n = _c = _v = 0;
        _iCount = 0;
        _running = true;
    }

    void FreeMem()
    {
        _gfx = null; _gfxVer = 0; _gfx2HSize = 0;
        _snd = null; _sndHSize = 0;
        _hints = null;
        _lastchar = 0;
    }

    static List<Hint>? LoadHints(byte[] h)
    {
        if (h.Length < 6 || RL(h, 0) != 0x4D614874) return null;   // MaHt
        var list = new List<Hint>();
        int p = 4;
        int blk = RW2(h, p); p += 2;
        for (int i = 0; i < blk; i++)
        {
            int el = RW2(h, p); int type = RW2(h, p + 2); p += 4;
            var content = new List<string>();
            for (int j = 0; j < el; j++)
            {
                int size = RW2(h, p); p += 2;
                content.Add(System.Text.Encoding.Latin1.GetString(h, p, Math.Max(0, size - 1)).TrimEnd('\0'));
                p += size;
            }
            var links = new ushort[el];
            if (type == 1) for (int j = 0; j < el; j++) { links[j] = RW2(h, p); p += 2; }
            ushort parent = RW2(h, p); p += 2;
            list.Add(new Hint(type, content, links, parent));
        }
        return list;
    }

    // ── pictures ──────────────────────────────────────────────────────────
    /// <summary>ms_extract: decodes picture <paramref name="c"/> (number for old games, code offset of the name for Magnetic Windows).</summary>
    public MagneticPicture? Extract(uint c) => _gfxVer switch
    {
        1 => Extract1((byte)c),
        2 => Extract2(CString(_code, (int)c)),
        _ => null,
    };

    /// <summary>Stable key of picture <paramref name="c"/>: its name (Magnetic Windows) or number.</summary>
    public string PictureKey(uint c) => _gfxVer == 2 ? CString(_code, (int)c) : ((byte)c).ToString();

    MagneticPicture? Extract1(byte pic)
    {
        var g = _gfx!;
        if (8 + 4 * pic + 4 > g.Length) return null;
        int buf = (int)RL(g, 8 + 4 * pic);
        if (buf <= 0 || buf + 0x42 > g.Length) return null;
        var pal = new ushort[16];
        for (int i = 0; i < 16; i++) pal[i] = RW(g, buf + 0x1c + 2 * i);
        int w = (ushort)(RW(g, buf + 4) - RW(g, buf + 2));
        int h = RW(g, buf + 6);
        if (w * h > MaxPictureSize) { Fatal("picture too large"); return null; }
        int tablesize = RW(g, buf + 0x3c);
        int dt = buf + 0x42;
        int data = dt + tablesize * 2 + 2;
        int upsize = h * w;
        int j = 0, count = 0, bit = 7; byte val = 0;
        for (int i = 0; i < upsize; i++, count--)
        {
            if (count == 0)
            {
                count = tablesize;
                while (count < 0x80)
                {
                    count = (g[data + j] & (1 << bit)) != 0 ? g[dt + 2 * count] : g[dt + 2 * count + 1];
                    if (bit == 0) j++;
                    bit = bit != 0 ? bit - 1 : 7;
                }
                count &= 0x7f;
                if (count >= 0x10) count -= 0x10;
                else { val = (byte)count; count = 1; }
            }
            _gfxBuf[i] = val;
        }
        for (j = w; j < upsize; j++) _gfxBuf[j] ^= _gfxBuf[j - w];
        for (; h > 0 && IsBlank(h - 1, w); h--) ;          // trim blank lines at the bottom ...
        int top = 0;
        for (; h > 0 && IsBlank(top, w); h--, top++) ;     // ... and at the top
        return new MagneticPicture(w, h, _gfxBuf[(top * w)..(top * w + w * h)], pal);
    }

    bool IsBlank(int line, int width)
    {
        for (int i = line * width; i < (line + 1) * width; i++) if (_gfxBuf[i] != 0) return false;
        return true;
    }

    int FindNameInHeader(string name, bool upper)
    {
        var g = _gfx!;
        var key = name.Length > 6 ? name[..6] : name;
        if (upper) key = key.ToUpperInvariant();
        for (int pos = 0; pos < _gfx2HSize; pos += 16)
        {
            bool ok = true;
            for (int i = 0; i < 6 && ok; i++)
            {
                byte hc = g[_gfx2HdrOff + pos + i];
                byte kc = i < key.Length ? (byte)key[i] : (byte)0;
                if (hc != kc) ok = false;
                else if (hc == 0) break;   // strncmp stops at the terminator
            }
            if (ok) return pos;
        }
        return -1;
    }

    MagneticPicture? Extract2(string name)
    {
        var g = _gfx!;
        _gfx2Name = name;
        _posTableSize = 0;
        _animBase = null;
        int pos = FindNameInHeader(name, false);   // the picture under its own name, as an animation build does
        if (pos < 0) pos = FindNameInHeader(name, true);
        if (pos < 0) return null;
        int off = (int)RL(g, _gfx2HdrOff + pos + 8);
        if (off == 0 || off + 48 > g.Length) return null;
        var pal = new ushort[16];
        for (int i = 0; i < 16; i++) pal[i] = RW2(g, off + 4 + 2 * i);
        int dataSize = (int)RL2(g, off + 38);
        int w = RW2(g, off + 42), h = RW2(g, off + 44);
        if (h == 0 || w * h > MaxPictureSize) { Fatal("picture too large"); return null; }
        var pic = new MagneticPicture(w, h, Planar(off + 48, w, h, dataSize / h), pal);
        try { ReadAnimation(off + 48 + dataSize); }
        catch (IndexOutOfRangeException) { _posTableSize = 0; }   // truncated animation data: show the picture without it
        if (_posTableSize > 0) _animBase = pic;
        return pic;
    }

    /// <summary>extract_frame: 4 bit planes, <paramref name="wbytes"/> bytes per line, one plane after the other.</summary>
    byte[] Planar(int data, int w, int h, int wbytes)
    {
        var g = _gfx!;
        int planeStep = wbytes / 4;
        var px = new byte[w * h];
        Span<int> v = stackalloc int[4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if ((x & 7) == 0)
                    for (int i = 0; i < 4; i++) v[i] = g[data + y * wbytes + x / 8 + planeStep * i];
                int bx = 7 - (x & 7);
                px[y * w + x] = (byte)(((v[0] >> bx) & 1) | ((v[1] >> bx) & 1) << 1 | ((v[2] >> bx) & 1) << 2 | ((v[3] >> bx) & 1) << 3);
            }
        return px;
    }

    /// <summary>The animation part of ms_extract2: frames (with masks), position tables and the command table after the picture.</summary>
    void ReadAnimation(int anim)
    {
        var g = _gfx!;
        if (g[anim] == 0xD0 && g[anim + 1] == 0x5E) return;   // no animation
        int cur = anim + 6, frameCount = RW2(g, anim + 2);
        if (frameCount > MaxAnims) { Fatal("animation frame array too short"); return; }
        _animFrames.Clear();
        for (int i = 0; i < frameCount; i++)
        {
            int size = (int)RL2(g, cur), fw = RW2(g, cur + 4), fh = RW2(g, cur + 6), data = cur + 10, mask = -1;
            cur += size + 12;
            if (RW2(g, cur - 2) == fw && RW2(g, cur) == fh) { mask = cur + 4; cur += RW2(g, cur + 2) + 6; }
            _animFrames.Add(new AnimFrame(data, size, fw, fh, mask));
        }
        int tables = RW2(g, cur - 2);
        if (tables > MaxPositions) { Fatal("animation position array too short"); return; }
        for (int i = 0; i < tables; i++)
        {
            int count = RW2(g, cur + 2);
            cur += 4;
            if (count > MaxAnims) { Fatal("animation position array too short"); return; }
            _posTable[i].Clear();
            for (int j = 0; j < count; j++, cur += 8)
                _posTable[i].Add(((short)RW2(g, cur), (short)RW2(g, cur + 2), (short)(RW2(g, cur + 4) - 1)));
        }
        _cmdTable = cur + 2;   // after the command count
        Array.Fill(_animTable, (-1, -1));
        _cmdIndex = 0;
        _posTableIndex = _posTableMax = -1;
        _posTableSize = tables;
    }

    /// <summary>ms_animate: the frames (position + frame number) of the next step, null when the animation has ended.</summary>
    List<(int X, int Y, int Number)>? Animate()
    {
        if (_posTableSize == 0 || _cmdIndex < 0) return null;
        var g = _gfx!;
        while (true)
        {
            if (_posTableMax >= 0 && _posTableIndex < _posTableMax)
            {
                var step = new List<(int, int, int)>();
                for (int i = 0; i < _posTableSize; i++)
                {
                    if (_animTable[i].Flag <= -1) continue;
                    if (step.Count >= MaxFrames) { Fatal("returned animation array too short"); return null; }
                    if (_animTable[i].Flag >= _posTable[i].Count) { _animTable[i].Flag = -1; continue; }   // guard: table shorter than the command says
                    step.Add(_posTable[i][_animTable[i].Flag]);
                    if (_animTable[i].Flag < _posTable[i].Count - 1) _animTable[i].Flag++;
                    if (_animTable[i].Count > 0) _animTable[i].Count--;
                    else _animTable[i].Flag = -1;
                }
                _posTableIndex++;
                if (step.Count > 0) return step;
            }
            byte command = g[_cmdTable + _cmdIndex++];
            _posTableMax = _posTableIndex = -1;
            switch (command)
            {
                case 0x00: _cmdIndex = -1; return null;
                case 0x01:
                {
                    int t = g[_cmdTable + _cmdIndex++];
                    if (t - 1 is < 0 or >= MaxPositions) { Fatal("animation table too short"); return null; }
                    _animTable[t - 1].Flag = g[_cmdTable + _cmdIndex++] - 1;
                    _animTable[t - 1].Count = g[_cmdTable + _cmdIndex++] - 1;
                    if (_gfx2Name == "catter")   // workaround for the Wonderland "catter" animation (v4_id is always 0)
                    {
                        if (_cmdIndex == 96) _animTable[t - 1].Count = 9;
                        if (_cmdIndex is 108 or 156) _animTable[t - 1].Flag = -1;
                    }
                    break;
                }
                case 0x02:
                    _posTableMax = g[_cmdTable + _cmdIndex++];
                    _posTableIndex = 0;
                    break;
                case 0x03: _cmdIndex = -1; return null;      // stop (the repeat branch needs v4_id != 0, which emu.c never sets)
                case 0x04: _cmdIndex += 3; return null;      // unknown command, not parsed
                case 0x05:
                {
                    int t = _nextTable++;
                    _cmdIndex++;
                    if (t - 1 >= MaxPositions) { Fatal("animation table too short"); return null; }
                    _animTable[t - 1] = (0, g[_cmdTable + _cmdIndex]);
                    _posTableMax = g[_cmdTable + _cmdIndex];
                    _posTableIndex = 0;
                    _cmdIndex += 2;
                    break;
                }
                default: Fatal("unknown animation command"); _cmdIndex = -1; return null;
            }
        }
    }

    /// <summary>
    /// The animation of the picture last extracted, as whole pictures: one per ms_animate step (the reference shows one
    /// every 100 ms), each the picture with that step's frames over it. Empty when the picture is not animated.
    /// </summary>
    public IReadOnlyList<MagneticPicture> AnimationSteps()
    {
        var steps = new List<MagneticPicture>();
        if (_animBase is not { } bas) return steps;
        var g = _gfx!;
        var decoded = new Dictionary<int, byte[]>();
        try
        {
            for (int n = 0; n < 1000 && Animate() is { } step; n++)   // shortcut: at most 1000 steps (100 s), real animations are far shorter
            {
                var px = (byte[])bas.Pixels.Clone();
                foreach (var (x, y, number) in step)
                {
                    if (number < 0 || number >= _animFrames.Count) continue;
                    var f = _animFrames[number];
                    if (f.Height == 0) continue;
                    if (!decoded.TryGetValue(number, out var fp)) decoded[number] = fp = Planar(f.Data, f.Width, f.Height, f.DataSize / f.Height);
                    int maskBytes = (f.Width + 15) / 16 * 2;   // mask lines are padded to 16 pixels, MSB first, set bit = transparent
                    for (int fy = 0; fy < f.Height; fy++)
                        for (int fx = 0; fx < f.Width; fx++)
                        {
                            int px2 = x + fx, py = y + fy;
                            if (px2 < 0 || py < 0 || px2 >= bas.Width || py >= bas.Height) continue;
                            if (f.Mask >= 0 && (g[f.Mask + fy * maskBytes + fx / 8] >> (7 - (fx & 7)) & 1) != 0) continue;
                            px[py * bas.Width + px2] = fp[fy * f.Width + fx];
                        }
                }
                steps.Add(bas with { Pixels = px });
            }
        }
        catch (IndexOutOfRangeException) { }   // truncated animation data: keep the steps so far
        _animBase = null;
        return steps;
    }

    static string CString(byte[] b, int o)
    {
        int e = o;
        while (e < b.Length && b[e] != 0) e++;
        return System.Text.Encoding.Latin1.GetString(b, o, e - o);
    }

    byte[]? SoundExtract(string name, out int tempo)
    {
        tempo = 0;
        var s = _snd!;
        for (int pos = 0; pos < _sndHSize; pos += 18)
        {
            if (CString(s, 6 + pos) != name) continue;
            tempo = RW(s, 6 + pos + 8);
            int off = (int)RL(s, 6 + pos + 10), len = (int)RL(s, 6 + pos + 14);
            return off != 0 && off + len <= s.Length ? s[off..(off + len)] : null;
        }
        return null;
    }

    // ── undo ──────────────────────────────────────────────────────────────
    void SaveUndo()
    {
        (_undo[0], _undo[1]) = (_undo[1], _undo[0]);
        (_undoRegs[0], _undoRegs[1]) = (_undoRegs[1], _undoRegs[0]);
        Array.Copy(_code, _undo[1], _undoSize);
        for (int i = 0; i < 16; i++) _undoRegs[1][i] = ReadReg(i, 2);
        _undoRegs[1][16] = _iCount;
        _undoRegs[1][17] = _pc;   // status flags intentionally omitted
        _undoStat[0] = _undoStat[1];
        _undoStat[1] = 1;
    }

    bool Undo()
    {
        _host.Flush();
        if (_undoStat[0] == 0) return false;
        _undoStat[0] = _undoStat[1] = 0;
        Array.Copy(_undo[0], _code, _undoSize);
        for (int i = 0; i < 16; i++) WriteReg(i, 2, _undoRegs[0][i]);
        _iCount = _undoRegs[0][16];
        _pc = _undoRegs[0][17];
        return true;
    }

    // ── text output ───────────────────────────────────────────────────────
    void CharOut(byte c)
    {
        if (c == 0xff) { _big = true; return; }
        c &= 0x7f;
        if (ReadReg(3, 0) != 0)
        {
            if (c == 0x5f || c == 0x40) c = 0x20;
            if (c >= 'a' && c <= 'z') c &= 0xdf;
            if (_version < 4) _host.StatusChar(c);
            return;
        }
        if (c == 0x5e) c = 0x0a;
        if (c == 0x40)
        {
            if (ReadReg(2, 0) != 0) return;
            c = 0x73;
        }
        if (_version < 3 && c == 0x7e) { _lastchar = 0x7e; c = 0x0a; }
        if ((c > 0x40 && c < 0x5b) || (c > 0x60 && c < 0x7b))
        {
            if (_big) { c &= 0xdf; _big = false; }
            if (_period) CharOut(0x20);
        }
        _period = false;
        if (_version >= 4 && c == 0x20 && _lastchar == 0x0a) return;
        if (c == 0x2e || c == 0x3f || c == 0x21 || c == 0x0a) _big = true;
        else if (c == 0x22) _big = false;
        if ((c == 0x20 || c == 0x0a) && c == _lastchar) return;
        if (_version < 3)
        {
            if (_pipe) { _pipe = false; return; }
            if (c == 0x7c) { _pipe = true; return; }
        }
        else if (c == 0x7e)
        {
            c = 0x0a;
            if (_lastchar != 0x0a) CharOut(0x0a);
        }
        _lastchar = c;
        if (c == 0x5f) c = 0x20;
        if (c is 0x2e or 0x2c or 0x3b or 0x3a or 0x21 or 0x3f) _period = true;
        _host.PutChar(c);
    }

    void OutputText(string s) { foreach (var ch in s) _host.PutChar((byte)ch); }

    void WriteString()
    {
        uint offset; byte mask, c;
        if (_c == 0)
        {
            ushort ptr = (ushort)ReadReg(0, 1);
            if (ptr == 0) offset = 0;
            else
            {
                offset = RW(_decB, _decO + 0x100 + 2 * ptr);
                ushort lim = RW(_decB, _decO + 0x100);
                if (lim != 0 && ptr >= lim) offset += _stringSize;
            }
            mask = 1;
        }
        else { offset = _offsetBak; mask = _maskBak; }
        do
        {
            c = 0;
            while (c < 0x80)
            {
                byte b = offset >= _stringSize ? _string2[offset - _stringSize] : _strings[offset];
                c = (b & mask) != 0 ? _decB[_decO + 0x80 + c] : _decB[_decO + c];
                mask <<= 1;
                if (mask == 0) { mask = 1; offset++; }
            }
            c &= 0x7f;
            if (c != 0 && (c != 0x40 || _lastchar != 0x20)) CharOut(c);
        }
        while (c != 0 && (c != 0x40 || _lastchar != 0x20));
        _c = (byte)(c != 0 ? 0xff : 0);
        if (c != 0) { _offsetBak = offset; _maskBak = mask; }
    }

    // ── addressing ────────────────────────────────────────────────────────
    void SetInfo(byte b) { _regnr = (byte)(b & 7); _admode = (byte)((b >> 3) & 7); _opsize = (byte)(b >> 6); }

    void ReadWord() { int e = Eff(_pc); _byte1 = _code[e]; _byte2 = _code[e + 1]; _pc += 2; }

    void SetArg1()
    {
        _isReversible = true;
        switch (_admode)
        {
            case 0: _a1B = _regs; _a1O = RegAlign(_regnr * 4, _opsize); _isReversible = false; break;         // Dx
            case 1: _a1B = _regs; _a1O = RegAlign(32 + _regnr * 4, _opsize); _isReversible = false; break;    // Ax
            case 2: _arg1i = ReadReg(8 + _regnr, 2); break;                                                     // (Ax)
            case 3: _arg1i = ReadReg(8 + _regnr, 2); WriteReg(8 + _regnr, 2, ReadReg(8 + _regnr, 2) + (1u << _opsize)); break;   // (Ax)+
            case 4: WriteReg(8 + _regnr, 2, ReadReg(8 + _regnr, 2) - (1u << _opsize)); _arg1i = ReadReg(8 + _regnr, 2); break;   // -(Ax)
            case 5:                                                                                             // offset.w(Ax)
            {
                short i = (short)RW(_code, Eff(_pc));
                _arg1i = (uint)(ReadReg(8 + _regnr, 2) + i);
                _pc += 2;
                break;
            }
            case 6:                                                                                             // offset.b(Ax, Dx/Ax)
            {
                byte t1 = _byte1, t2 = _byte2;
                ReadWord();
                _arg1i = (uint)(ReadReg(_regnr + 8, 2) + (sbyte)_byte2);
                if ((_byte1 & 0x08) != 0) _arg1i += ReadReg(_byte1 >> 4, 2);
                else _arg1i = (uint)(_arg1i + (short)ReadReg(_byte1 >> 4, 1));
                _byte1 = t1; _byte2 = t2;
                break;
            }
            case 7:
                switch (_regnr)
                {
                    case 0: _arg1i = RW(_code, Eff(_pc)); _pc += 2; break;                        // $xxxx.W
                    case 1: _arg1i = RL(_code, Eff(_pc)); _pc += 4; break;                        // $xxxx
                    case 2: _arg1i = (uint)((short)RW(_code, Eff(_pc)) + _pc); _pc += 2; break;   // $xxxx(PC)
                    case 3:                                                                          // $xx(PC,A/Dx)
                    {
                        byte l1c = _code[Eff(_pc)];
                        _arg1i = (l1c & 0x08) != 0 ? _pc + ReadReg(l1c >> 4, 2) : (uint)(_pc + (short)ReadReg(l1c >> 4, 1));
                        l1c = _code[Eff(_pc) + 1];
                        _pc += 2;
                        _arg1i = (uint)(_arg1i + (sbyte)l1c);
                        break;
                    }
                    case 4:                                                                          // #$xxxx
                        _arg1i = _pc;
                        if (_opsize == 0) _arg1i += 1;
                        _pc += 2;
                        if (_opsize == 2) _pc += 2;
                        break;
                }
                break;
        }
        if (_isReversible) { _a1B = _code; _a1O = Eff(_arg1i); }
    }

    void SetArg2NoSize(bool useDx, byte b) { _a2B = _regs; _a2O = (useDx ? 0 : 32) + ((b & 0x0e) << 1); }
    void SetArg2(bool useDx, byte b) { SetArg2NoSize(useDx, b); _a2O = RegAlign(_a2O, _opsize); }
    void SwapArgs() { (_a1B, _a2B) = (_a2B, _a1B); (_a1O, _a2O) = (_a2O, _a1O); }

    void Push(uint v) { WriteReg(15, 2, ReadReg(15, 2) - 4); WL(_code, Eff(ReadReg(15, 2)), v); }
    uint Pop() { uint v = RL(_code, Eff(ReadReg(15, 2))); WriteReg(15, 2, ReadReg(15, 2) + 4); return v; }

    void GetArg()
    {
        SetInfo(_byte2);
        _a2B = _code; _a2O = Eff(_pc);
        _pc += 2;
        if (_opsize == 2) _pc += 2;
        if (_opsize == 0) _a2O += 1;
        SetArg1();
    }

    void SetFlags()
    {
        _z = _n = 0;
        switch (_opsize)
        {
            case 0:
                if (_a1B[_a1O] > 127) _n = 0xff;
                if (_a1B[_a1O] == 0) _z = 0xff;
                break;
            case 1:
            {
                ushort i = RW(_a1B, _a1O);
                if (i == 0) _z = 0xff;
                if ((i >> 15) > 0) _n = 0xff;
                break;
            }
            case 2:
            {
                uint j = RL(_a1B, _a1O);
                if (j == 0) _z = 0xff;
                if ((j >> 31) > 0) _n = 0xff;
                break;
            }
        }
    }

    int Condition(byte b) => (b & 0x0f) switch
    {
        0 => 0xff,
        1 => 0,
        2 => (_z | _c) ^ 0xff,
        3 => _z | _c,
        4 => _c ^ 0xff,
        5 => _c,
        6 => _z ^ 0xff,
        7 => _z,
        8 => _v ^ 0xff,
        9 => _v,
        10 or 12 => _n ^ 0xff,
        11 or 13 => _n,
        14 => (_z | _n) ^ 0xff,
        _ => _z | _n,
    };

    void Branch(byte b)
    {
        if (b == 0) _pc = (uint)(_pc + (short)RW(_code, Eff(_pc)));
        else _pc = (uint)(_pc + (sbyte)b);
    }

    // ── ALU ───────────────────────────────────────────────────────────────
    void DoAdd(bool adda)
    {
        if (adda)
        {
            if (_opsize == 0) WL(_a1B, _a1O, (uint)(RL(_a1B, _a1O) + (sbyte)_a2B[_a2O]));
            if (_opsize == 1) WL(_a1B, _a1O, (uint)(RL(_a1B, _a1O) + (short)RW(_a2B, _a2O)));
            if (_opsize == 2) WL(_a1B, _a1O, RL(_a1B, _a1O) + RL(_a2B, _a2O));
            return;
        }
        _c = 0;
        if (_opsize == 0)
        {
            _a1B[_a1O] += _a2B[_a2O];
            if (_a2B[_a2O] > _a1B[_a1O]) _c = 0xff;
        }
        if (_opsize == 1)
        {
            WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) + RW(_a2B, _a2O)));
            if (RW(_a2B, _a2O) > RW(_a1B, _a1O)) _c = 0xff;
        }
        if (_opsize == 2)
        {
            WL(_a1B, _a1O, RL(_a1B, _a1O) + RL(_a2B, _a2O));
            if (RL(_a2B, _a2O) > RL(_a1B, _a1O)) _c = 0xff;
        }
        if (_version < 3 || _quickFlag == 0) { _v = 0; SetFlags(); }   // Corruption onwards
    }

    void DoSub(bool suba)
    {
        if (suba)
        {
            if (_opsize == 0) WL(_a1B, _a1O, (uint)(RL(_a1B, _a1O) - (sbyte)_a2B[_a2O]));
            if (_opsize == 1) WL(_a1B, _a1O, (uint)(RL(_a1B, _a1O) - (short)RW(_a2B, _a2O)));
            if (_opsize == 2) WL(_a1B, _a1O, RL(_a1B, _a1O) - RL(_a2B, _a2O));
            return;
        }
        _c = 0;
        if (_opsize == 0)
        {
            if (_a2B[_a2O] > _a1B[_a1O]) _c = 0xff;
            _a1B[_a1O] -= _a2B[_a2O];
        }
        if (_opsize == 1)
        {
            if (RW(_a2B, _a2O) > RW(_a1B, _a1O)) _c = 0xff;
            WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) - RW(_a2B, _a2O)));
        }
        if (_opsize == 2)
        {
            if (RL(_a2B, _a2O) > RL(_a1B, _a1O)) _c = 0xff;
            WL(_a1B, _a1O, RL(_a1B, _a1O) - RL(_a2B, _a2O));
        }
        if (_version < 3 || _quickFlag == 0) { _v = 0; SetFlags(); }
    }

    void DoLogic(int op)   // 0 = eor, 1 = and, 2 = or
    {
        uint Apply(uint a, uint b) => op == 0 ? a ^ b : op == 1 ? a & b : a | b;
        if (_opsize == 0) _a1B[_a1O] = (byte)Apply(_a1B[_a1O], _a2B[_a2O]);
        if (_opsize == 1) WW(_a1B, _a1O, (ushort)Apply(RW(_a1B, _a1O), RW(_a2B, _a2O)));
        if (_opsize == 2) WL(_a1B, _a1O, Apply(RL(_a1B, _a1O), RL(_a2B, _a2O)));
        _c = _v = 0;
        SetFlags();
    }
    void DoEor() => DoLogic(0);
    void DoAnd() => DoLogic(1);
    void DoOr() => DoLogic(2);

    void DoCmp()
    {
        var tb = _a1B; int to = _a1O;
        _tmparg[0] = _a1B[_a1O];
        if (_opsize != 0) _tmparg[1] = _a1B[_a1O + 1];
        if (_opsize == 2) { _tmparg[2] = _a1B[_a1O + 2]; _tmparg[3] = _a1B[_a1O + 3]; }
        _a1B = _tmparg; _a1O = 0;
        _quickFlag = 0;
        DoSub(false);
        _a1B = tb; _a1O = to;
    }

    void DoMove()
    {
        if (_opsize == 0) _a1B[_a1O] = _a2B[_a2O];
        if (_opsize == 1) WW(_a1B, _a1O, RW(_a2B, _a2O));
        if (_opsize == 2) WL(_a1B, _a1O, RL(_a2B, _a2O));
        if (_version < 2 || _admode != 1) { _c = _v = 0; SetFlags(); }   // Jinxter: no flags if destination Ax
    }

    byte DoBtst(byte a)
    {
        a &= (byte)(_admode != 0 ? 0x7 : 0x1f);
        while (_admode == 0 && a >= 8) { a -= 8; _a1O -= 1; }
        _z = (_a1B[_a1O] & (1 << a)) == 0 ? (byte)0xff : (byte)0;
        return a;
    }

    void DoBop(byte b, byte a)
    {
        b &= 0xc0;
        a = DoBtst(a);
        if (b == 0x40) _a1B[_a1O] ^= (byte)(1 << a);                  // bchg
        if (b == 0x80) _a1B[_a1O] &= (byte)((1 << a) ^ 0xff);         // bclr
        if (b == 0xc0) _a1B[_a1O] |= (byte)(1 << a);                  // bset
    }

    void CheckBtst()
    {
        SetInfo((byte)(_byte2 & 0x3f));
        SetArg1();
        SetArg2(true, _byte1);
        DoBop(_byte2, _a2B[_a2O]);
    }

    void CheckLea()
    {
        if ((_byte2 & 0xc0) == 0xc0)
        {
            SetInfo(_byte2);
            _opsize = 2;
            SetArg1();
            SetArg2(false, _byte1);
            WW(_a2B, _a2O, 0);
            if (_isReversible) WL(_a2B, _a2O, _arg1i);
            else Fatal("illegal addressing mode for LEA");
        }
        else Fatal("unimplemented instruction CHK");
    }

    void CheckMovem()
    {
        SetInfo((byte)(_byte2 - 0x40));
        ReadWord();
        for (int i = 0; i < 8; i++)
            if ((_byte2 & (1 << i)) != 0)
            {
                SetArg1();
                if (_opsize == 2) WL(_a1B, _a1O, ReadReg(15 - i, 2));
                if (_opsize == 1) WW(_a1B, _a1O, (ushort)ReadReg(15 - i, 1));
            }
        for (int i = 0; i < 8; i++)
            if ((_byte1 & (1 << i)) != 0)
            {
                SetArg1();
                if (_opsize == 2) WL(_a1B, _a1O, ReadReg(7 - i, 2));
                if (_opsize == 1) WW(_a1B, _a1O, (ushort)ReadReg(7 - i, 1));
            }
    }

    void CheckMovem2()
    {
        SetInfo((byte)(_byte2 - 0x40));
        ReadWord();
        for (int i = 0; i < 8; i++)
            if ((_byte2 & (1 << i)) != 0)
            {
                SetArg1();
                if (_opsize == 2) WriteReg(i, 2, RL(_a1B, _a1O));
                if (_opsize == 1) WriteReg(i, 1, RW(_a1B, _a1O));
            }
        for (int i = 0; i < 8; i++)
            if ((_byte1 & (1 << i)) != 0)
            {
                SetArg1();
                if (_opsize == 2) WriteReg(8 + i, 2, RL(_a1B, _a1O));
                if (_opsize == 1) WriteReg(8 + i, 1, RW(_a1B, _a1O));
            }
    }

    // ── dictionary / object helpers ───────────────────────────────────────
    byte Mem(uint addr) => _code[Eff(addr)];
    byte DictOrMem(uint addr) => _sd ? _dict[addr] : Mem(addr);

    void DictLookup()
    {
        ushort dtab, doff, output, outputBak, bank, word, output2, tmp16, i, objAdj, adjlist, adjlistBak;
        byte c, c2, c3, flag, matchlen, longest, flag2;
        bool restart = false, accept = false;

        dtab = (ushort)ReadReg(8 + 5, 1);
        output = (ushort)ReadReg(8 + 2, 1);
        WriteReg(8 + 5, 1, ReadReg(8 + 6, 1));
        doff = (ushort)ReadReg(8 + 3, 1);
        adjlist = (ushort)ReadReg(8 + 0, 1);

        bank = (ushort)ReadReg(6, 0);
        flag = 0; word = 0; matchlen = 0; longest = 0;
        WriteReg(0, 1, 0);   // apostroph

        while ((c = DictOrMem(doff)) != 0x81)
        {
            if (c >= 0x80)
            {
                if (c == 0x82)
                {
                    flag = matchlen = 0;
                    word = 0;
                    WriteReg(8 + 6, 1, ReadReg(8 + 5, 1));
                    bank++;
                    doff++;
                    continue;
                }
                c3 = c;
                c &= 0x5f;
                c2 = (byte)(Mem(ReadReg(8 + 6, 1)) & 0x5f);
                if (c2 == c)
                {
                    WriteReg(8 + 6, 1, ReadReg(8 + 6, 1) + 1);
                    c = Mem(ReadReg(8 + 6, 1));
                    if (c == 0 || c == 0x20 || c == 0x27 || (_version == 0 && matchlen > 6))
                    {
                        if (c == 0x27)
                        {
                            WriteReg(8 + 6, 1, ReadReg(8 + 6, 1) + 1);
                            WriteReg(0, 1, 0x200u + Mem(ReadReg(8 + 6, 1)));
                        }
                        if (_version < 4 || c3 != 0xa0) accept = true;
                    }
                    else restart = true;
                }
                else if (_version == 0 && matchlen > 6 && c2 == 0) accept = true;
                else restart = true;
            }
            else
            {
                c &= 0x5f;
                c2 = (byte)(Mem(ReadReg(8 + 6, 1)) & 0x5f);
                if ((c2 == c && c != 0) || (_version != 0 && c2 == 0 && c == 0x5f))
                {
                    if (_version != 0 && c2 == 0 && c == 0x5f) flag = 0x80;
                    matchlen++;
                    WriteReg(8 + 6, 1, ReadReg(8 + 6, 1) + 1);
                    doff++;
                }
                else if (_version == 0 && matchlen > 6 && c2 == 0) accept = true;
                else restart = true;
            }
            if (accept)
            {
                uint a2 = ReadReg(8 + 2, 1);
                _code[Eff(a2)] = _version != 0 ? flag : (byte)0;
                _code[Eff(a2) + 1] = (byte)bank;
                WW(_code, Eff(a2 + 2), word);
                WriteReg(8 + 2, 1, a2 + 4);
                if (matchlen >= longest) longest = matchlen;
                restart = true;
                accept = false;
            }
            if (restart)
            {
                WriteReg(8 + 6, 1, ReadReg(8 + 5, 1));
                flag = matchlen = 0;
                word++;
                if (_sd) while (_dict[doff++] < 0x80) ;
                else while (Mem(doff++) < 0x80) ;
                restart = false;
            }
        }
        WW(_code, Eff(ReadReg(8 + 2, 1)), 0xffff);

        if (_version != 0)
        {
            outputBak = output;   // check synonyms
            while ((c = _code[Eff(output) + 1]) != 0xff)
            {
                if (c == 0x0b)
                {
                    tmp16 = _sd ? RW(_dict, dtab + RW(_code, Eff((uint)(output + 2))) * 2)
                                : RW(_code, Eff((uint)(dtab + RW(_code, Eff((uint)(output + 2))) * 2)));
                    _code[Eff(output) + 1] = (byte)(tmp16 & 0x1f);
                    WW(_code, Eff((uint)(output + 2)), (ushort)(tmp16 >> 5));
                }
                output += 4;
            }
            output = outputBak;
        }

        WriteReg(1, 1, 0);
        flag2 = 0;
        outputBak = output;
        output2 = output;
        while ((bank = _code[Eff(output2) + 1]) != 0xff)
        {
            objAdj = (ushort)ReadReg(8 + 1, 1);
            WriteReg(1, 0, 0);
            flag = _code[Eff(output2)];
            word = RW(_code, Eff((uint)(output2 + 2)));
            output2 += 4;
            if (RW(_code, Eff(objAdj)) != 0 && bank == 6)
            {
                if ((i = word) != 0)
                {
                    do { while (Mem(adjlist++) != 0) ; }
                    while (--i > 0);
                }
                adjlistBak = adjlist;
                do
                {
                    adjlist = adjlistBak;
                    c2 = _code[Eff(objAdj) + 1];
                    if ((tmp16 = RW(_code, Eff(objAdj))) != 0)
                    {
                        objAdj += 2;
                        while ((c = Mem(adjlist++)) != 0 && c - 3 != c2) ;
                        if (c - 3 != c2) WriteReg(1, 0, 1);   // invalid adjective
                    }
                }
                while (tmp16 != 0 && ReadReg(1, 0) == 0);
                adjlist = (ushort)ReadReg(8 + 0, 1);
            }
            if (ReadReg(1, 0) == 0)
            {
                flag2 |= flag;
                _code[Eff(output)] = flag2;
                _code[Eff(output) + 1] = (byte)bank;
                WW(_code, Eff((uint)(output + 2)), word);
                output += 4;
            }
        }
        WriteReg(8 + 2, 1, output);
        output = outputBak;

        if ((flag2 & 0x80) != 0)
        {
            tmp16 = output;
            output -= 4;
            do { output += 4; c = _code[Eff(output)]; }
            while ((c & 0x80) == 0);
            WL(_code, Eff(tmp16), RL(_code, Eff(output)) & 0x7fffffff);
            WriteReg(8 + 2, 2, (uint)(tmp16 + 4));
            if (longest > 1) WriteReg(8 + 5, 1, ReadReg(8 + 5, 1) + longest - 2u);
        }
        WriteReg(8 + 6, 1, ReadReg(8 + 5, 1) + 1);
    }

    void DoFindprop()
    {
        ushort tmp;
        if (_version > 2 && (ReadReg(0, 1) & 0x3fff) > _fpSize)
        {
            tmp = (ushort)(((_fpSize - (ReadReg(0, 1) & 0x3fff)) ^ 0xffff) << 1);
            tmp += _fpTab;
            tmp = RW(_code, Eff(tmp));
        }
        else
        {
            if (_version < 2) WriteReg(0, 2, ReadReg(0, 2) & 0x7fff);
            else WriteReg(0, 1, ReadReg(0, 1) & 0x7fff);
            tmp = (ushort)ReadReg(0, 1);
        }
        tmp &= 0x3fff;
        WriteReg(8 + 0, 2, (uint)(tmp * 14 + _properties));
    }

    // ── hints (text fallback of emu.c) ────────────────────────────────────
    int HintInput()
    {
        OutputText(">>");
        _host.Flush();
        byte c1;
        do c1 = _host.GetChar(false); while (c1 == '\n');
        if (c1 == 1) return -1;
        byte c2 = _host.GetChar(false);
        if (c2 == 1) return -1;
        for (byte c3 = c2; c3 != '\n';) { c3 = _host.GetChar(false); if (c3 == 1) return -1; }
        _host.PutChar((byte)'\n');
        if (c1 >= '0' && c1 <= '9')
        {
            int n = c1 - '0';
            if (c2 >= '0' && c2 <= '9') n = n * 10 + c2 - '0';
            return n;
        }
        return char.ToLowerInvariant((char)c1) switch { 'e' => -2, 'n' => -3, 'p' => -4, _ => 0 };
    }

    bool ShowHintsText(int index)   // true = end hints
    {
        var hint = _hints![index];
        int i = 0;
        while (true)
        {
            if (hint.NodeType == 1)
            {
                OutputText("Hint categories:\n");
                for (int k = 0; k < hint.Content.Count; k++) OutputText($"{k + 1}. {hint.Content[k]}\n");
                OutputText("Enter hint category number, ");
                if (hint.Parent != 0xffff) OutputText("P for the parent hint menu, ");
                OutputText("or E to end hints.\n");
                int input = HintInput();
                if (input is -1 or -2) return true;
                if (input == -4 && hint.Parent != 0xffff) return false;
                if (input > 0 && input <= hint.Content.Count && ShowHintsText(hint.Links[input - 1])) return true;
            }
            else
            {
                if (i >= hint.Content.Count) return false;
                OutputText($"{i + 1}. {hint.Content[i]}");
                if (i == hint.Content.Count - 1) { OutputText("\nNo more hints.\n"); return false; }
                OutputText("\nEnter N for the next hint, P for the parent hint menu, or E to end hints.\n");
                int input = HintInput();
                if (input is -1 or -2) return true;
                if (input == -3) i++;
                if (input == -4) return false;
            }
        }
    }

    // ── LINE A: interpreter services ──────────────────────────────────────
    void DoLineA()
    {
        byte l1c; ushort ptr, ptr2, tmp16; uint tmp32;

        if (_byte2 < 0xdd || (_version < 4 && _byte2 < 0xe4) || (_version < 2 && _byte2 < 0xed))
        {
            _host.Flush();
            RandEmu();
            l1c = _host.GetChar(true);   // 0 means UNDO
            if (l1c == 1) return;
            if (l1c != 0) WriteReg(1, 2, l1c);
            else
            {
                bool ok = Undo();
                OutputText(ok ? UndoOk : UndoFail);
                if (!ok) WriteReg(1, 2, '\n');
            }
            return;
        }
        switch (_byte2 - 0xdd)
        {
            case 0: break;                          // A0DD
            case 1: WriteReg(1, 0, 1); break;       // A0DE
            case 2:                                 // A0DF
            {
                uint a1 = ReadReg(9, 2);
                switch (_code[a1 + 2])
                {
                    case 7: _host.ShowPicture(a1 + 3, 2); break;   // picture
                    case 10:                                        // open window
                        switch (_code[a1 + 3])
                        {
                            case 4: if (_hints is not null) ShowHintsText(0); else OutputText("[Hints are not available.]\n"); break;
                            case 0: case 1: case 2: case 3: OutputText("[This function is not supported.]\n"); break;
                        }
                        break;
                    case 13:                                        // music
                        if (_code[a1 + 3] == 0) _host.PlayMusic(null, 0);
                        else if (_snd is not null && SoundExtract(CString(_code, (int)a1 + 3), out int tempo) is { } midi)
                            _host.PlayMusic(midi, tempo);
                        break;
                }
                break;
            }
            case 3: break;                          // A0E0
            case 4:                                 // A0E1 read line to (A1), status in D1
            {
                _host.Flush();
                RandEmu();
                tmp32 = ReadReg(8 + 1, 2);
                int str = Eff(tmp32);
                tmp16 = 0;
                do
                {
                    l1c = _host.GetChar(true);
                    if (l1c == 0)
                    {
                        if (Undo()) { OutputText(UndoOk); _host.PutChar((byte)'\n'); return; }
                        OutputText(UndoFail);
                        tmp16 = 0;
                        _code[str + tmp16++] = (byte)'\n';
                        l1c = (byte)'\n';
                        OutputText("\n>");
                    }
                    else
                    {
                        if (l1c == 1) return;
                        _code[str + tmp16++] = l1c;
                    }
                }
                while (l1c != '\n' && tmp16 < 256);
                WriteReg(8 + 1, 2, tmp32 + tmp16 - 1);
                WriteReg(1, 1, tmp16 != 256 && tmp16 != 1 ? 0u : 1u);
                break;
            }
            case 5: break;                          // A0E2
            case 6:                                 // A0E3 windows on/off
                if (ReadReg(1, 2) == 0 && (_version < 4 || ReadReg(6, 2) == 0)) _host.ShowPicture(0, 0);
                break;
            case 7: WriteReg(8 + 7, 1, ReadReg(8 + 7, 1) + 4); _pc = Pop(); break;   // A0E4
            case 8:                                                                   // A0E5 / A0E6
            case 9: _pc = Pop(); _z = _byte2 == 0xe5 ? (byte)0xff : (byte)0; break;
            case 10: _z = 0xff; break;              // A0E7
            case 11: _z = 0; break;                 // A0E8
            case 12:                                // A0E9
                ptr = (ushort)ReadReg(8 + 0, 1);
                ptr2 = (ushort)ReadReg(8 + 1, 1);
                do { l1c = _dict[ptr2++]; _code[Eff(ptr++)] = l1c; }
                while ((l1c & 0x80) == 0);
                WriteReg(8 + 0, 1, ptr);
                WriteReg(8 + 1, 1, ptr2);
                break;
            case 13:                                // A0EA write dictionary word
                ptr = (ushort)ReadReg(8 + 1, 1);
                tmp32 = ReadReg(3, 0);
                WriteReg(3, 0, ReadReg(1, 0));
                do { l1c = _dict[ptr++]; CharOut(l1c); }
                while (l1c < 0x80);
                WriteReg(8 + 1, 1, ptr);
                WriteReg(3, 0, tmp32);
                break;
            case 14: _dict[ReadReg(8 + 1, 1)] = (byte)ReadReg(1, 0); break;   // A0EB
            case 15: WriteReg(1, 0, _dict[ReadReg(8 + 1, 1)]); break;         // A0EC
            case 16: _running = false; break;                                  // A0ED
            case 17: if (!Restart()) _running = false; break;                  // A0EE restart
            case 18: break;                                                    // A0EF printer
            case 19: _host.ShowPicture(ReadReg(0, 0), (byte)ReadReg(1, 0)); break;   // A0F0
            case 20:                                // A0F1 nth string
                ptr = (ushort)ReadReg(8 + 1, 1);
                tmp32 = ReadReg(0, 1);
                while (tmp32-- > 0) while (Mem(ptr++) != 0) ;
                WriteReg(8 + 1, 1, ptr);
                break;
            case 21:                                // A0F2
                _c = 0;
                WriteReg(0, 1, ReadReg(2, 1));
                DoFindprop();
                ptr = (ushort)ReadReg(8 + 0, 1);
                while (ReadReg(2, 1) > 0)
                {
                    if ((RW(_code, Eff((uint)(ptr + 12))) & 0x3fff) != 0) { _c = 0xff; break; }
                    if (ReadReg(2, 1) == (ReadReg(4, 1) & 0x7fff)) { _c = 0xff; break; }
                    ptr -= 0x0e;
                    WriteReg(2, 1, ReadReg(2, 1) - 1);
                }
                break;
            case 22: CharOut((byte)ReadReg(1, 0)); break;   // A0F3
            case 23:                                // A0F4 save
            {
                string? name = _version < 4 ? CString(_code, Eff(ReadReg(8 + 0, 1))) : null;
                int start = Eff(ReadReg(8 + 1, 1)), size = (ushort)ReadReg(1, 1);
                WriteReg(7, 0, _host.SaveFile(name, _code[start..Math.Min(_code.Length, start + size)]) ? 0u : 1u);
                break;
            }
            case 24:                                // A0F5 load
            {
                string? name = _version < 4 ? CString(_code, Eff(ReadReg(8 + 0, 1))) : null;
                int start = Eff(ReadReg(8 + 1, 1)), size = (ushort)ReadReg(1, 1);
                var data = _host.LoadFile(name, size);
                if (data is not null && data.Length == size && start + size <= _code.Length) { Array.Copy(data, 0, _code, start, size); WriteReg(7, 0, 0); }
                else WriteReg(7, 0, 1);
                break;
            }
            case 25:                                // A0F6 D1 = random(0..D1-1)
                l1c = (byte)ReadReg(1, 0);
                WriteReg(1, 1, RandEmu() % (l1c != 0 ? l1c : 1u));
                break;
            case 26:                                // A0F7 D0 = random(0..255)
                tmp16 = (ushort)RandEmu();
                WriteReg(0, 0, (uint)(tmp16 + (tmp16 >> 8)));
                break;
            case 27: WriteString(); break;          // A0F8
            case 28:                                // A0F9 Z,D0 = get_inventory_item(D0)
                _z = 0;
                ptr = (ushort)ReadReg(0, 1);
                do
                {
                    WriteReg(0, 1, ptr);
                    while (true)
                    {
                        DoFindprop();
                        ptr2 = (ushort)ReadReg(8 + 0, 1);
                        if ((_code[Eff(ptr2) + 5] & 1) != 0) break;
                        l1c = _code[Eff(ptr2) + 6];
                        tmp16 = RW(_code, Eff((uint)(ptr2 + 8)));
                        if (l1c == 0) { if (tmp16 == 0) _z = 0xff; break; }
                        if ((l1c & 0xcc) != 0) break;
                        if (tmp16 == 0) { _z = 0xff; break; }
                        WriteReg(0, 1, tmp16);
                    }
                    ptr--;
                }
                while (_z == 0 && ptr != 0);
                WriteReg(0, 1, (uint)(ptr + 1));
                break;
            case 29:                                // A0FA
            {
                ptr = (ushort)ReadReg(8, 1);
                bool found;
                do
                {
                    found = ReadReg(5, 0) != 0
                        ? (uint)(RW(_code, Eff(ptr)) & 0x3fff) == ReadReg(2, 1)
                        : _code[Eff(ptr)] == ReadReg(2, 0);
                    if (ReadReg(3, 1) == ReadReg(4, 1)) { _c = 0; WriteReg(8, 1, ptr); }
                    else
                    {
                        WriteReg(3, 1, ReadReg(3, 1) + 1);
                        ptr += 0x0e;
                        if (found) { _c = 0xff; WriteReg(8, 1, ptr); }
                    }
                }
                while (!found && ReadReg(3, 1) != ReadReg(4, 1));
                break;
            }
            case 30:                                // A0FB
                ptr = (ushort)ReadReg(8 + 1, 1);
                do
                {
                    if (_sd) while (_dict[ptr++] < 0x80) ;
                    else while (Mem(ptr++) < 0x80) ;
                    WriteReg(2, 1, ReadReg(2, 1) - 1);
                }
                while (ReadReg(2, 1) != 0);
                WriteReg(8 + 1, 1, ptr);
                break;
            case 31:                                // A0FC
                ptr = (ushort)ReadReg(8 + 0, 1);
                ptr2 = (ushort)ReadReg(8 + 1, 1);
                do
                {
                    if (_sd) while (_dict[ptr++] < 0x80) ;
                    else while (Mem(ptr++) < 0x80) ;
                    while (Mem(ptr2++) != 0) ;
                    WriteReg(0, 1, ReadReg(0, 1) - 1);
                }
                while (ReadReg(0, 1) != 0);
                WriteReg(8 + 0, 1, ptr);
                WriteReg(8 + 1, 1, ptr2);
                break;
            case 32:                                // A0FD set properties pointer
                _properties = (ushort)ReadReg(8 + 0, 1);
                if (_version > 0) _flSub = (ushort)ReadReg(8 + 3, 1);
                if (_version > 1) { _flTab = (ushort)ReadReg(8 + 5, 1); _flSize = (ushort)(ReadReg(7, 1) + 1); }
                if (_version > 2) { _fpTab = (ushort)ReadReg(8 + 6, 1); _fpSize = (ushort)ReadReg(6, 1); }
                break;
            case 33: DoFindprop(); break;           // A0FE
            case 34: DictLookup(); break;           // A0FF
        }
    }

    // ── main loop ─────────────────────────────────────────────────────────
    /// <summary>ms_rungame: emulates one instruction. Returns false once the game has stopped.</summary>
    public bool Step()
    {
        if (!_running) return false;
        if (_pc == _undoPc) SaveUndo();
        _iCount++;
        ReadWord();
        byte l1c; ushort ptr; uint tmp32;
        switch (_byte1 >> 1)
        {
            // 00-0F
            case 0x00:
                if (_byte1 == 0x00)
                {
                    if (_byte2 is 0x3c or 0x7c)
                    {
                        ReadWord();   // OR immediate to CCR
                        if ((_byte2 & 1) != 0) _c = 0xff;
                        if ((_byte2 & 2) != 0) _v = 0xff;
                        if ((_byte2 & 4) != 0) _z = 0xff;
                        if ((_byte2 & 8) != 0) _n = 0xff;
                    }
                    else { GetArg(); DoOr(); }
                }
                else CheckBtst();
                break;
            case 0x01:
                if (_byte1 == 0x02)
                {
                    if (_byte2 is 0x3c or 0x7c)
                    {
                        ReadWord();   // AND immediate to CCR
                        if ((_byte2 & 1) == 0) _c = 0;
                        if ((_byte2 & 2) == 0) _v = 0;
                        if ((_byte2 & 4) == 0) _z = 0;
                        if ((_byte2 & 8) == 0) _n = 0;
                    }
                    else { GetArg(); DoAnd(); }
                }
                else CheckBtst();
                break;
            case 0x02:
                if (_byte1 == 0x04) { GetArg(); DoSub(false); }
                else CheckBtst();
                break;
            case 0x03:
                if (_byte1 == 0x06) { GetArg(); DoAdd(false); }
                else CheckBtst();
                break;
            case 0x04:
                if (_byte1 == 0x08)
                {
                    SetInfo((byte)(_byte2 & 0x3f));   // bit operations (immediate)
                    l1c = _code[Eff(_pc) + 1];
                    _pc += 2;
                    SetArg1();
                    DoBop(_byte2, l1c);
                }
                else CheckBtst();
                break;
            case 0x05:
                if (_byte1 == 0x0a)
                {
                    if (_byte2 is 0x3c or 0x7c)
                    {
                        ReadWord();   // EOR immediate to CCR
                        if ((_byte2 & 1) != 0) _c ^= 0xff;
                        if ((_byte2 & 2) != 0) _v ^= 0xff;
                        if ((_byte2 & 4) != 0) _z ^= 0xff;
                        if ((_byte2 & 8) != 0) _n ^= 0xff;
                    }
                    else { GetArg(); DoEor(); }
                }
                else CheckBtst();
                break;
            case 0x06:
                if (_byte1 == 0x0c) { GetArg(); DoCmp(); }
                else CheckBtst();
                break;
            case 0x07: CheckBtst(); break;

            // 10-3F MOVE.B / MOVE.L / MOVE.W
            case >= 0x08 and <= 0x1f:
            {
                int sizeBits = (_byte1 >> 1) switch { <= 0x0f => 0x00, <= 0x17 => 0x80, _ => 0x40 };
                SetInfo((byte)((_byte2 & 0x3f) | sizeBits));
                SetArg1();
                SwapArgs();
                l1c = (byte)((_byte1 >> 1 & 0x07) | (_byte2 >> 3 & 0x18) | (_byte1 << 5 & 0x20));
                SetInfo((byte)(l1c | sizeBits));
                SetArg1();
                DoMove();
                break;
            }

            // 40-4F various
            case 0x20:
                if (_byte1 == 0x40) Fatal("unimplemented instructions NEGX and MOVE SR,xx");
                else CheckLea();
                break;
            case 0x21:
                if (_byte1 == 0x42)
                {
                    if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instruction MOVE CCR,xx");
                    else
                    {
                        SetInfo(_byte2);   // CLR
                        SetArg1();
                        if (_opsize == 0) _a1B[_a1O] = 0;
                        if (_opsize == 1) WW(_a1B, _a1O, 0);
                        if (_opsize == 2) WL(_a1B, _a1O, 0);
                        _n = _c = 0;
                        _z = 0xff;
                    }
                }
                else CheckLea();
                break;
            case 0x22:
                if (_byte1 == 0x44)
                {
                    if ((_byte2 & 0xc0) == 0xc0)
                    {
                        _z = _n = _c = _v = 0;   // MOVE to CCR
                        SetInfo((byte)(_byte2 & 0x7f));
                        SetArg1();
                        _byte2 = _a1B[_a1O + 1];
                        if ((_byte2 & 1) != 0) _c = 0xff;
                        if ((_byte2 & 2) != 0) _v = 0xff;
                        if ((_byte2 & 4) != 0) _z = 0xff;
                        if ((_byte2 & 8) != 0) _n = 0xff;
                    }
                    else
                    {
                        SetInfo(_byte2);   // NEG
                        SetArg1();
                        _c = 0xff;
                        if (_opsize == 0) { _a1B[_a1O] = (byte)-_a1B[_a1O]; _c = _a1B[_a1O] != 0 ? (byte)0xff : (byte)0; }
                        if (_opsize == 1) { WW(_a1B, _a1O, (ushort)-RW(_a1B, _a1O)); _c = RW(_a1B, _a1O) != 0 ? (byte)0xff : (byte)0; }
                        if (_opsize == 2) { WL(_a1B, _a1O, 0u - RL(_a1B, _a1O)); _c = RL(_a1B, _a1O) != 0 ? (byte)0xff : (byte)0; }
                        _v = 0;
                        SetFlags();
                    }
                }
                else CheckLea();
                break;
            case 0x23:
                if (_byte1 == 0x46)
                {
                    if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instruction MOVE xx,SR");
                    else
                    {
                        SetInfo(_byte2);   // NOT
                        SetArg1();
                        _tmparg[0] = _tmparg[1] = _tmparg[2] = _tmparg[3] = 0xff;
                        _a2B = _tmparg; _a2O = 0;
                        DoEor();
                    }
                }
                else CheckLea();
                break;
            case 0x24:
                if (_byte1 == 0x48)
                {
                    if ((_byte2 & 0xf8) == 0x40)
                    {
                        _opsize = 2; _admode = 0; _regnr = (byte)(_byte2 & 7);   // SWAP
                        SetArg1();
                        tmp32 = RW(_a1B, _a1O);
                        WW(_a1B, _a1O, RW(_a1B, _a1O + 2));
                        WW(_a1B, _a1O + 2, (ushort)tmp32);
                        SetFlags();
                    }
                    else if ((_byte2 & 0xf8) == 0x80)
                    {
                        _opsize = 1; _admode = 0; _regnr = (byte)(_byte2 & 7);   // EXT.W
                        SetArg1();
                        _a1B[_a1O] = _a1B[_a1O + 1] > 0x7f ? (byte)0xff : (byte)0;
                        SetFlags();
                    }
                    else if ((_byte2 & 0xf8) == 0xc0)
                    {
                        _opsize = 2; _admode = 0; _regnr = (byte)(_byte2 & 7);   // EXT.L
                        SetArg1();
                        WW(_a1B, _a1O, RW(_a1B, _a1O + 2) > 0x7fff ? (ushort)0xffff : (ushort)0);
                        SetFlags();
                    }
                    else if ((_byte2 & 0xc0) == 0x40)
                    {
                        SetInfo((byte)((_byte2 & 0x3f) | 0x80));   // PEA
                        SetArg1();
                        if (_isReversible) Push(_arg1i);
                        else Fatal("illegal addressing mode for PEA");
                    }
                    else CheckMovem();
                }
                else CheckLea();
                break;
            case 0x25:
                if (_byte1 == 0x4a)
                {
                    if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instruction TAS");
                    else { SetInfo(_byte2); SetArg1(); _c = _v = 0; SetFlags(); }   // TST
                }
                else CheckLea();
                break;
            case 0x26:
                if (_byte1 == 0x4c) CheckMovem2();
                else CheckLea();
                break;
            case 0x27:
                if (_byte1 == 0x4e)
                {
                    if (_byte2 == 0x75) _pc = Pop();          // RTS
                    else if (_byte2 == 0x71) { }              // NOP
                    else if ((_byte2 & 0xc0) == 0xc0)
                    {
                        SetInfo((byte)(_byte2 | 0xc0));       // JMP
                        SetArg1();
                        if (_isReversible) _pc = _arg1i;
                        else Fatal("illegal addressing mode for JMP");
                    }
                    else if ((_byte2 & 0xc0) == 0x80)
                    {
                        SetInfo((byte)(_byte2 | 0xc0));       // JSR
                        SetArg1();
                        Push(_pc);
                        if (_isReversible) _pc = _arg1i;
                        else Fatal("illegal addressing mode for JSR");
                    }
                    else Fatal("unimplemented instructions 0x4EXX");
                }
                else CheckLea();
                break;

            // 50-5F ADDQ/SUBQ/Scc/DBcc
            case >= 0x28 and <= 0x2f:
                if ((_byte2 & 0xc0) == 0xc0)
                {
                    SetInfo((byte)(_byte2 & 0x3f));
                    SetArg1();
                    if (_admode == 1)
                    {
                        if (Condition(_byte1) == 0)   // DBcc
                        {
                            _a1O = _a1O - 32 - 1;     // address register byte -> low word of Dx
                            WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) - 1));
                            if (RW(_a1B, _a1O) != 0xffff) Branch(0);
                            else _pc += 2;
                        }
                        else _pc += 2;
                    }
                    else _a1B[_a1O] = Condition(_byte1) != 0 ? (byte)0xff : (byte)0;   // Scc
                }
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    _quickFlag = _admode == 1 ? (byte)0xff : (byte)0;
                    l1c = (byte)(_byte1 >> 1 & 7);
                    _tmparg[0] = _tmparg[1] = _tmparg[2] = 0;
                    _tmparg[3] = l1c != 0 ? l1c : (byte)8;
                    _a2B = _tmparg; _a2O = RegAlign(0, _opsize);
                    if ((_byte1 & 1) == 1) DoSub(false);   // SUBQ
                    else DoAdd(false);                     // ADDQ
                }
                break;

            // 60-6F Bcc
            case 0x30:
                if (_byte1 == 0x61) Push(_byte2 == 0 ? _pc + 2 : _pc);   // BSR
                if (_byte1 == 0x60 && _byte2 == 0xfe) { _host.Flush(); _running = false; }   // infinite loop - exit
                Branch(_byte2);
                break;
            case >= 0x31 and <= 0x37:
                if (Condition(_byte1) == 0) { if (_byte2 == 0) _pc += 2; }
                else Branch(_byte2);
                break;

            // 70-7F MOVEQ
            case >= 0x38 and <= 0x3f:
            {
                int o = (_byte1 >> 1 & 7) * 4;
                byte fill = _byte2 > 127 ? (byte)0xff : (byte)0;
                _regs[o] = _regs[o + 1] = _regs[o + 2] = fill;
                _n = fill;
                _regs[o + 3] = _byte2;
                _z = _byte2 != 0 ? (byte)0 : (byte)0xff;
                break;
            }

            // 80-8F OR
            case >= 0x40 and <= 0x47:
                if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instructions DIVS and DIVU");
                else if ((_byte2 & 0xf0) == 0 && (_byte1 & 1) != 0) Fatal("unimplemented instruction SBCD");
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    if ((_byte1 & 1) == 0) SwapArgs();
                    DoOr();
                }
                break;

            // 90-9F SUB
            case >= 0x48 and <= 0x4f:
                _quickFlag = 0;
                if ((_byte2 & 0xc0) == 0xc0)
                {
                    SetInfo((byte)((_byte1 & 1) == 1 ? _byte2 & 0xbf : _byte2 & 0x7f));
                    SetArg1();
                    SetArg2NoSize(false, _byte1);
                    SwapArgs();
                    DoSub(true);
                }
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    if ((_byte1 & 1) == 0) SwapArgs();
                    DoSub(false);
                }
                break;

            // A0-AF LINE A
            case 0x50: case 0x56: case 0x57: DoLineA(); break;
            case 0x51: _pc = Pop(); break;                                         // RTS
            case 0x52: Push(_byte2 == 0 ? _pc + 2 : _pc); Branch(_byte2); break;   // BSR
            case 0x53:
                if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instructions LINE_A #$6C0-#$6FF");
                else { SetInfo(_byte2); SetArg1(); _c = _v = 0; SetFlags(); }   // TST
                break;
            case 0x54: CheckMovem(); break;
            case 0x55: CheckMovem2(); break;

            // B0-BF CMP / EOR
            case >= 0x58 and <= 0x5f:
                if ((_byte2 & 0xc0) == 0xc0)
                {
                    SetInfo((byte)((_byte1 & 1) == 1 ? _byte2 & 0xbf : _byte2 & 0x7f));
                    SetArg1();
                    SetArg2(false, _byte1);
                    SwapArgs();
                    DoCmp();
                }
                else if ((_byte1 & 1) == 0)
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    SwapArgs();
                    DoCmp();
                }
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    DoEor();
                }
                break;

            // C0-CF EXG, AND
            case >= 0x60 and <= 0x67:
                if ((_byte1 & 1) == 0)
                {
                    if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instruction MULU");
                    else
                    {
                        SetInfo(_byte2);
                        SetArg1();
                        SetArg2(true, _byte1);
                        SwapArgs();
                        DoAnd();
                    }
                }
                else if ((_byte2 & 0xf8) is 0x40 or 0x48 or 0x88)
                {
                    _opsize = 2;   // EXG Dx,Dx / Ax,Ax / Dx,Ax
                    bool srcDx = (_byte2 & 0xf8) == 0x40, dstDx = (_byte2 & 0xf8) != 0x48;
                    SetArg2(srcDx, (byte)(_byte2 << 1));
                    SwapArgs();
                    SetArg2(dstDx, _byte1);
                    tmp32 = RL(_a1B, _a1O);
                    WL(_a1B, _a1O, RL(_a2B, _a2O));
                    WL(_a2B, _a2O, tmp32);
                }
                else if ((_byte2 & 0xc0) == 0xc0) Fatal("unimplemented instruction MULS");
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    DoAnd();
                }
                break;

            // D0-DF ADD
            case >= 0x68 and <= 0x6f:
                _quickFlag = 0;
                if ((_byte2 & 0xc0) == 0xc0)
                {
                    SetInfo((byte)((_byte1 & 1) == 1 ? _byte2 & 0xbf : _byte2 & 0x7f));
                    SetArg1();
                    SetArg2NoSize(false, _byte1);
                    SwapArgs();
                    DoAdd(true);
                }
                else
                {
                    SetInfo(_byte2);
                    SetArg1();
                    SetArg2(true, _byte1);
                    if ((_byte1 & 1) == 0) SwapArgs();
                    DoAdd(false);
                }
                break;

            // E0-EF LSR ASL ROR ROL
            case >= 0x70 and <= 0x77:
            {
                byte type;
                if ((_byte2 & 0xc0) == 0xc0)
                {
                    SetInfo((byte)(_byte2 & 0xbf));   // OP Dx
                    SetArg1();
                    l1c = 1;
                    type = (byte)((_byte1 >> 1) & 3);
                }
                else
                {
                    SetInfo((byte)(_byte2 & 0xc7));
                    SetArg1();
                    if ((_byte2 & 0x20) == 0) { l1c = (byte)((_byte1 >> 1) & 7); if (l1c == 0) l1c = 8; }
                    else l1c = (byte)ReadReg(_byte1 >> 1 & 7, 0);
                    type = (byte)((_byte2 >> 3) & 3);
                }
                _byte2 = type;
                bool rot = type == 3;
                if ((_byte1 & 1) == 0)
                {
                    while (l1c-- > 0)   // right
                    {
                        if (_opsize == 0)
                        {
                            _c = (_a1B[_a1O] & 1) != 0 ? (byte)0xff : (byte)0;
                            _a1B[_a1O] >>= 1;
                            if (_c != 0 && rot) _a1B[_a1O] |= 0x80;
                        }
                        if (_opsize == 1)
                        {
                            _c = (RW(_a1B, _a1O) & 1) != 0 ? (byte)0xff : (byte)0;
                            WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) >> 1));
                            if (_c != 0 && rot) WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) | 0x8000));
                        }
                        if (_opsize == 2)
                        {
                            _c = (RL(_a1B, _a1O) & 1) != 0 ? (byte)0xff : (byte)0;
                            WL(_a1B, _a1O, RL(_a1B, _a1O) >> 1);
                            if (_c != 0 && rot) WL(_a1B, _a1O, RL(_a1B, _a1O) | 0x80000000);
                        }
                    }
                }
                else
                {
                    while (l1c-- > 0)   // left
                    {
                        if (_opsize == 0)
                        {
                            _c = (_a1B[_a1O] & 0x80) != 0 ? (byte)0xff : (byte)0;
                            _a1B[_a1O] <<= 1;
                            if (_c != 0 && rot) _a1B[_a1O] |= 1;
                        }
                        if (_opsize == 1)
                        {
                            _c = (RW(_a1B, _a1O) & 0x8000) != 0 ? (byte)0xff : (byte)0;
                            WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) << 1));
                            if (_c != 0 && rot) WW(_a1B, _a1O, (ushort)(RW(_a1B, _a1O) | 1));
                        }
                        if (_opsize == 2)
                        {
                            _c = (RL(_a1B, _a1O) & 0x80000000) != 0 ? (byte)0xff : (byte)0;
                            WL(_a1B, _a1O, RL(_a1B, _a1O) << 1);
                            if (_c != 0 && rot) WL(_a1B, _a1O, RL(_a1B, _a1O) | 1);
                        }
                    }
                }
                SetFlags();
                break;
            }

            // F0-FF LINE F
            case >= 0x78 and <= 0x7f:
                if (_version == 0) CharOut((byte)ReadReg(1, 0));   // hardcoded jump
                else if (_version == 1) { Push(_pc); _pc = _flSub; }
                else
                {
                    ptr = (ushort)((_byte1 & 7) << 8 | _byte2);
                    if (ptr >= _flSize)
                    {
                        if ((_byte1 & 8) == 0) Push(_pc);
                        ptr = (ushort)(_byte1 << 8 | _byte2 | 0x0800);
                        ptr = (ushort)(_flTab + 2 * (ushort)(ptr ^ 0xffff));
                        _pc = (uint)(ptr + (short)RW(_code, Eff(ptr)));
                    }
                    else { Push(_pc); _pc = _flSub; }
                }
                break;

            default:
                Fatal("Constants aren't and variables don't");
                break;
        }
        return _running;
    }
}
