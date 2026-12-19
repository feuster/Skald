using System.Text;
using Skald.IO;

namespace Skald.Glulx;

/// <summary>
/// Glk (0.7.6) on top of <see cref="IZMachineIO"/>: the first text buffer window is the lower window, text grid windows are drawn into
/// the upper window (one block of rows), other buffer windows drop their output, graphics windows and sound channels are not offered
/// (the gestalt answers say so). Line/char input blocks in <c>glk_select</c>.
/// </summary>
public sealed partial class GlkHost : IGlkHost
{
    const uint Max = 0xFFFFFFFF;
    readonly IZMachineIO io;
    readonly string fileDir;
    uint nextId = 1;

    public GlkHost(IZMachineIO io, string fileDir)
    {
        this.io = io;
        this.fileDir = fileDir;
    }

    /// <summary>Called by <see cref="IGlkHost.Glk"/>: the VM that runs this host (needed for memory access).</summary>
    GlulxVm vm = null!;

    /// <summary>Diagnostics: every Glk call with its raw arguments.</summary>
    public Action<uint, uint[]>? Trace { get; set; }

    uint NewId() => nextId++;

    /// <summary>Writes an output reference: 0 = ignore, -1 = push on the stack, else store at the address.</summary>
    void Ref(uint r, uint v)
    {
        if (r == Max) vm.Push(v);
        else if (r != 0) vm.WriteWord(r, v);
    }

    /// <summary>Writes a structure of 32-bit fields: -1 pushes the fields (last field topmost), else they are stored from the address on.</summary>
    void RefStruct(uint r, params uint[] fields)
    {
        if (r == 0) return;
        for (var i = 0; i < fields.Length; i++) Ref(r == Max ? r : r + 4 * (uint)i, fields[i]);
    }

    static bool IsStackRef(uint r) => r == Max;

    public uint Glk(GlulxVm machine, uint sel, uint[] a)
    {
        vm = machine;
        Trace?.Invoke(sel, a);
        if (a.Length < 8) Array.Resize(ref a, 8);   // calls with fewer arguments read the rest as 0
        switch (sel)
        {
            case 0x01: Flush(); CloseAll(); vm.Halt(); return 0;                         // exit
            case 0x02: case 0x03: return 0;                                  // set_interrupt_handler, tick
            case 0x04: return Gestalt(a[0], a[1], 0, 0);
            case 0x05: return Gestalt(a[0], a[1], a[2], a[3]);

            case 0x20: return IterateWindow(a[0], a[1]);
            case 0x21: return Win(a[0])?.Rock ?? 0;
            case 0x22: return root?.Id ?? 0;
            case 0x23: return OpenWindow(a[0], a[1], a[2], a[3], a[4]);
            case 0x24: CloseWindow(a[0], a[1]); return 0;
            case 0x25: GetSize(a[0], a[1], a[2]); return 0;
            case 0x26: SetArrangement(a[0], a[1], a[2], a[3]); return 0;
            case 0x27: GetArrangement(a[0], a[1], a[2], a[3]); return 0;
            case 0x28: return Win(a[0])?.Type ?? 0;
            case 0x29: return Win(a[0])?.Parent?.Id ?? 0;
            case 0x2A: ClearWindow(Win(a[0])); return 0;
            case 0x2B: MoveCursor(Win(a[0]), a[1], a[2]); return 0;
            case 0x2C: return Win(a[0]) is { Type: not 1 } sw ? sw.Stream.Id : 0;   // a pair window has no stream
            case 0x2D: if (Win(a[0]) is { } ew) ew.Echo = Str(a[1]); return 0;
            case 0x2E: return Win(a[0])?.Echo?.Id ?? 0;
            case 0x2F: current = Win(a[0])?.Stream; return 0;
            case 0x30: return Sibling(Win(a[0]));

            case 0x40: return IterateStream(a[0], a[1]);
            case 0x41: return Str(a[0])?.Rock ?? 0;
            case 0x42: return OpenFileStream(a[0], a[1], a[2], false);
            case 0x43: return OpenMemory(a[0], a[1], a[2], a[3], false);
            case 0x44: CloseStream(Str(a[0]), a[1]); return 0;
            case 0x45: SetPosition(Str(a[0]), (int)a[1], a[2]); return 0;
            case 0x46: return GetPosition(Str(a[0]));
            case 0x47: current = Str(a[0]); return 0;
            case 0x48: return current?.Id ?? 0;
            case 0x49: return OpenResource(a[0], a[1], false);

            case 0x60: return NewFileRef(TempName(), a[0], a[1]);
            case 0x61: return FileRefByName(a[0], a[1], a[2]);
            case 0x62: return FileRefByPrompt(a[0], a[1], a[2]);
            case 0x63: refs.Remove(a[0]); return 0;
            case 0x64: return IterateRef(a[0], a[1]);
            case 0x65: return refs.GetValueOrDefault(a[0])?.Rock ?? 0;
            case 0x66: if (refs.GetValueOrDefault(a[0]) is { } df) TryDelete(df.Path); return 0;
            case 0x67: return refs.GetValueOrDefault(a[0]) is { } xf && File.Exists(xf.Path) ? 1u : 0u;
            case 0x68: return refs.GetValueOrDefault(a[0]) is { } cf ? NewFileRef(cf.Path, a[1], a[2]) : 0;

            case 0x80: Put(current, a[0] & 0xFF); return 0;
            case 0x81: Put(Str(a[0]), a[1] & 0xFF); return 0;
            case 0x82: PutString(current, a[0]); return 0;
            case 0x83: PutString(Str(a[0]), a[1]); return 0;
            case 0x84: PutBuffer(current, a[0], a[1], false); return 0;
            case 0x85: PutBuffer(Str(a[0]), a[1], a[2], false); return 0;
            case 0x86: if (current is { } cs) cs.Style = a[0]; return 0;
            case 0x87: if (Str(a[0]) is { } ss) ss.Style = a[1]; return 0;

            case 0x90: return GetChar(Str(a[0]), false);
            case 0x91: return GetLine(Str(a[0]), a[1], a[2], false);
            case 0x92: return GetBuffer(Str(a[0]), a[1], a[2], false);

            case 0xA0: return Lower(a[0] & 0xFF);
            case 0xA1: return Upper(a[0] & 0xFF);

            case 0xB0: StyleHint(a[0], a[1], a[2], a[3]); return 0;
            case 0xB1: hints.Remove((a[0], a[1], a[2])); return 0;
            case 0xB2: return DistinguishStyles(a[0], a[1], a[2]);
            case 0xB3: Ref(a[3], 0); return 0;                               // style_measure: no data

            case 0xC0: Select(a[0], false); return 0;
            case 0xC1: Select(a[0], true); return 0;
            case 0xD0: RequestLine(Win(a[0]), a[1], a[2], false); return 0;
            case 0xD1: CancelLine(Win(a[0]), a[1]); return 0;
            case 0xD2: RequestChar(Win(a[0]), false); return 0;
            case 0xD3: if (Win(a[0]) is { } cw) { cw.CharReq = false; } return 0;
            case 0xD4: if (Win(a[0]) is { Type: 4 or 5 } mw && io.MouseClickable) { mw.MouseReq = true; SyncMouse(); } return 0;   // grid and graphics windows are clickable
            case 0xD5: if (Win(a[0]) is { } mc) { mc.MouseReq = false; SyncMouse(); } return 0;
            case 0xD6: SetTimer(a[0]); return 0;

            case 0xE0: return ImageInfo(a[0], a[1], a[2]);
            case 0xE1: return DrawImage(Win(a[0]), a[1], (int)a[2], (int)a[3], 0, 0);
            case 0xE2: return DrawImage(Win(a[0]), a[1], (int)a[2], (int)a[3], (int)a[4], (int)a[5]);
            case 0xEC: return DrawImageExt(Win(a[0]), a[1], (int)a[2], (int)a[3], a[4], a[5], a[6], a[7]);
            case 0xE8: if (Win(a[0]) is { Type: 3 } fw && fw == MainWindow) MainFlowBreak(); return 0;   // ends the text flow around margin images (the web client)
            case 0xE9: if (Win(a[0]) is { Type: 5 } ew5) FillRect(ew5, ew5.Background, (int)a[1], (int)a[2], (int)a[3], (int)a[4]); return 0;
            case 0xEA: FillRect(Win(a[0]), a[1] & 0xFFFFFF, (int)a[2], (int)a[3], (int)a[4], (int)a[5]); return 0;
            case 0xEB: SetBackground(Win(a[0]), a[1]); return 0;
            case 0xF0: return IterateChannel(a[0], a[1]);
            case 0xF1: return Chan(a[0])?.Rock ?? 0;
            case 0xF2: return NewChannel(a[0], 0x10000);
            case 0xF3: DestroyChannel(a[0]); return 0;
            case 0xF4: return NewChannel(a[0], a[1]);
            case 0xF7:                                                       // play_multi: channels at a[0], sounds at a[2]
                { uint ok = 0; for (uint i = 0; i < a[1] && i < a[3]; i++) ok += PlaySound(Chan(vm.ReadWord(a[0] + 4 * i)), vm.ReadWord(a[2] + 4 * i), 1, a[4]); return ok; }
            case 0xF8: return PlaySound(Chan(a[0]), a[1], 1, 0);
            case 0xF9: return PlaySound(Chan(a[0]), a[1], a[2], a[3]);
            case 0xFA: if (Chan(a[0]) is { } sc) StopChannel(sc); return 0;
            case 0xFB: case 0xFD: SetChannelVolume(Chan(a[0]), a[1]); return 0;
            case 0xFC: return 0;                                             // sound_load_hint
            case 0xFE: if (Chan(a[0]) is { } pc) pc.Paused = true; return 0;
            case 0xFF: if (Chan(a[0]) is { } uc) { uc.Paused = false; if (uc.Sound != 0 && SoundSource?.Invoke(uc.Sound) is { } ud) OnSound?.Invoke(new GlkSoundCommand(uc.Id, uc.Sound, ud, 1, uc.Volume)); } return 0;
            case 0x100: if (current is { } cur) cur.Link = a[0]; return 0;
            case 0x101: if (Str(a[0]) is { } ls) ls.Link = a[1]; return 0;
            case 0x102: if (Win(a[0]) is { Type: 3 } lw) lw.LinkReq = true; return 0;
            case 0x103: if (Win(a[0]) is { } lc) lc.LinkReq = false; return 0;

            case 0x120: return CaseBuffer(a[0], a[1], a[2], 0);
            case 0x121: return CaseBuffer(a[0], a[1], a[2], 1);
            case 0x122: return CaseBuffer(a[0], a[1], a[2], a[3] != 0 ? 2u : 3u);
            case 0x123: return NormalizeBuffer(a[0], a[1], a[2], false);
            case 0x124: return NormalizeBuffer(a[0], a[1], a[2], true);

            case 0x128: Put(current, a[0]); return 0;
            case 0x129: PutString(current, a[0]); return 0;
            case 0x12A: PutBuffer(current, a[0], a[1], true); return 0;
            case 0x12B: Put(Str(a[0]), a[1]); return 0;
            case 0x12C: PutString(Str(a[0]), a[1]); return 0;
            case 0x12D: PutBuffer(Str(a[0]), a[1], a[2], true); return 0;
            case 0x130: return GetChar(Str(a[0]), true);
            case 0x131: return GetBuffer(Str(a[0]), a[1], a[2], true);
            case 0x132: return GetLine(Str(a[0]), a[1], a[2], true);
            case 0x138: return OpenFileStream(a[0], a[1], a[2], true);
            case 0x139: return OpenMemory(a[0], a[1], a[2], a[3], true);
            case 0x13A: return OpenResource(a[0], a[1], true);
            case 0x140: RequestChar(Win(a[0]), true); return 0;
            case 0x141: RequestLine(Win(a[0]), a[1], a[2], true); return 0;
            case 0x150: if (Win(a[0]) is { Type: 3 } ecw) ecw.NoEcho = a[1] == 0; return 0;   // echo of line input (off: the game prints the command)
            case 0x151: return 0;                                            // terminators of line input

            case >= 0x160 and <= 0x16F: return TimeCall(sel, a);
            default: throw new GlulxException($"Unsupported Glk function {sel:X}.");
        }
    }

    // ---- gestalt ---------------------------------------------------------------------------------------------

    uint Gestalt(uint sel, uint val, uint arr, uint arrLen)
    {
        switch (sel)
        {
            case 0: return 0x00000706;                                        // Glk 0.7.6
            case 1: return val is >= 32 and < 127 or >= 160 and < 0x110000 || KeyCode(val) ? 1u : 0;     // char input
            case 2: return val is >= 32 and < 127 or >= 160 and < 0x110000 ? 1u : 0;                     // line input
            case 3:                                                           // char output
                if (val == '\n' || val is >= 32 and < 127 or >= 160 and < 0x110000) { if (arr != 0 && arr != Max && arrLen > 0) vm.WriteWord(arr, 1); return 2; }
                if (arr != 0 && arr != Max && arrLen > 0) vm.WriteWord(arr, 1);
                return 0;
            case 4: return io.MouseClickable && (val == 4 || val == 5 && Graphics) ? 1u : 0;   // mouse input: grid and graphics windows in the web client
            case 5: return 1;                                                 // timer
            case 6: return Graphics ? 1u : 0;                                 // graphics
            case 7 or 24: return Graphics && val is 3 or 5 ? 1u : 0;          // images (and scaled images) in text buffer and graphics windows
            case 14: return Graphics ? 1u : 0;                                // image transparency
            case 11: return io.LinksClickable ? 1u : 0;                       // hyperlinks (clickable in the web client)
            case 12: return io.LinksClickable && val == 3 ? 1u : 0;           // hyperlink input in text buffer windows
            case 8 or 9 or 10 or 13 or 21: return SoundOn ? 1u : 0;           // sound, volume, notify, music (MOD/song), sound2
            case 15: return 1;                                                // unicode
            case 16: return 1;                                                // unicode normalisation (decompose/normalize)
            case 17: return 1;                                                // line input echo
            case 20: return 1;                                                // date and time
            case 22: return 1;                                                // resource streams
            default: return 0;                                                // mouse, sound, hyperlinks, ...
        }
    }

    // special keys are returned by char input only: gestalt_CharInput says yes for those we map
    static bool KeyCode(uint v) => v is >= 0xFFFFFFF7;

    // ---- text styles -----------------------------------------------------------------------------------------

    readonly Dictionary<(uint wintype, uint style, uint hint), int> hints = [];

    void StyleHint(uint wintype, uint style, uint hint, uint val)
    {
        if (hint is 4 or 5 or 6 or 7 or 8 or 9) hints[(wintype, style, hint)] = (int)val;
    }

    /// <summary>Glk style number of a window type to the text attributes the host has.</summary>
    TextStyle Look(uint wintype, uint style, Dictionary<(uint wintype, uint style, uint hint), int>? h = null)
    {
        h ??= hints;
        var t = style switch
        {
            1 or 6 or 7 => TextStyle.Italic,                                  // emphasized, note, block quote
            2 => TextStyle.Fixed,                                             // preformatted
            3 or 4 => TextStyle.Bold,                                         // header, subheader
            5 => TextStyle.Bold | TextStyle.Reverse,                          // alert
            8 => TextStyle.Bold,                                              // input
            _ => TextStyle.Roman,
        };
        if (h.TryGetValue((wintype, style, 4), out var weight)) t = weight > 0 ? t | TextStyle.Bold : t & ~TextStyle.Bold;
        if (h.TryGetValue((wintype, style, 5), out var oblique)) t = oblique != 0 ? t | TextStyle.Italic : t & ~TextStyle.Italic;
        if (h.TryGetValue((wintype, style, 6), out var prop)) t = prop == 0 ? t | TextStyle.Fixed : t & ~TextStyle.Fixed;
        if (h.TryGetValue((wintype, style, 9), out var rev)) t = rev != 0 ? t | TextStyle.Reverse : t & ~TextStyle.Reverse;
        return t;
    }

    /// <summary>Text and background colour hints (TextColor 7, BackColor 8, 0xRRGGBB) of a style; Default when the game set none.</summary>
    (ZColor Fg, ZColor Bg) Colours(uint wintype, uint style, Dictionary<(uint wintype, uint style, uint hint), int>? h = null)
    {
        h ??= hints;
        static ZColor Rgb(int v) => ZColor.FromHex($"#{v & 0xFFFFFF:x6}");
        return (h.TryGetValue((wintype, style, 7), out var fg) ? Rgb(fg) : ZColor.Default,
                h.TryGetValue((wintype, style, 8), out var bg) ? Rgb(bg) : ZColor.Default);
    }

    uint DistinguishStyles(uint wintype, uint s1, uint s2) =>
        Look(wintype, s1) != Look(wintype, s2) || Colours(wintype, s1) != Colours(wintype, s2) ? 1u : 0;

    // ---- character helpers -----------------------------------------------------------------------------------

    static uint Lower(uint c) => c is >= 'A' and <= 'Z' or >= 0xC0 and <= 0xDE and not 0xD7 ? c + 32 : c;
    static uint Upper(uint c) => c is >= 'a' and <= 'z' or >= 0xE0 and <= 0xFE and not 0xF7 ? c - 32 : c;

    static string RuneText(uint ch) => ch is > 0x10FFFF or (>= 0xD800 and <= 0xDFFF) ? "?" : char.ConvertFromUtf32((int)ch);

    /// <summary>The string object at <paramref name="addr"/> (E0 unencoded, E2 Unicode) as code points.</summary>
    List<uint> StringAt(uint addr)
    {
        var s = new List<uint>();
        var type = vm.ReadByte(addr);
        if (type == 0xE0) for (var p = addr + 1; vm.ReadByte(p) != 0; p++) s.Add(vm.ReadByte(p));
        else if (type == 0xE2) for (var p = addr + 4; vm.ReadWord(p) != 0; p += 4) s.Add(vm.ReadWord(p));
        else throw new GlulxException($"Glk string argument at {addr:X} is not an unencoded string.");
        return s;
    }
}
