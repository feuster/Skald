// Skald.Level9 — GPL v2+ (see COPYING). Finding the game data in a file and loading it (level9.c).

namespace Skald.Level9;

public sealed partial class Level9Interpreter
{
    int scanmovewa5d0(int b, ref int pos) { int r = W(b + pos); pos += 2; return r; }

    int scangetaddr(int code, int b, ref int pos, int acode, ref int mask)
    {
        mask |= 0x20;
        if ((code & 0x20) != 0)
        {
            int diff = (sbyte)M[b + pos];   // getaddrshort
            pos++;
            return pos + diff - 1;
        }
        return acode + scanmovewa5d0(b, ref pos);
    }

    static void scangetcon(int code, ref int pos, ref int mask)
    {
        pos++;
        if ((code & 64) == 0) pos++;
        mask |= 0x40;
    }

    bool CheckCallDriverV4(int b, int pos)
    {
        // look back for an assignment from a variable to list9[0], which is used to specify the driver call
        for (int i = 0; i < 2; i++)
        {
            int x = pos - (i + 1) * 3;
            if (x < 0) continue;
            if (M[b + x] == 0x89 && M[b + x + 1] == 0x00)
            {
                int var = M[b + x + 2];
                for (int j = 0; j < 2; j++)   // look back for an assignment to the variable
                {
                    int y = x - (j + 1) * 3;
                    if (y < 0) continue;
                    if (M[b + y] == 0x48 && M[b + y + 2] == var)
                        return M[b + y + 1] is 0x0E or 0x20 or 0x22;   // a V4 driver call?
                }
            }
        }
        return false;
    }

    bool ValidateSequence(int b, byte[] image, int iPos, int acode, ref int size, int fsize, ref int min, ref int max,
        bool rts, ref bool jumpKill, bool checkDriver, ref bool driverV4)
    {
        bool finished = false, valid;
        jumpKill = false;
        if (iPos < 0 || iPos >= fsize) return false;
        int pos = iPos;
        if (pos < min) min = pos;
        if (image[pos] != 0) return true;   // hit valid code
        do
        {
            int code = M[b + pos];
            valid = true;
            if (image[pos] != 0) break;      // converged to found code
            image[pos++] = 2;
            if (pos > max) max = pos;
            int mask = 0x9f;
            if ((code & 0x80) != 0)
            {
                mask = 0xff;
                if ((code & 0x1f) > 0xa) valid = false;
                pos += 2;
            }
            else switch (code & 0x1f)
            {
                case 0:   // goto
                {
                    int val = scangetaddr(code, b, ref pos, acode, ref mask);
                    valid = ValidateSequence(b, image, val, acode, ref size, fsize, ref min, ref max, true, ref jumpKill, checkDriver, ref driverV4);
                    finished = true;
                    break;
                }
                case 1:   // intgosub
                {
                    int val = scangetaddr(code, b, ref pos, acode, ref mask);
                    valid = ValidateSequence(b, image, val, acode, ref size, fsize, ref min, ref max, true, ref jumpKill, checkDriver, ref driverV4);
                    break;
                }
                case 2: valid = rts; finished = true; break;   // intreturn
                case 3: case 4: pos++; break;                   // printnumber, messagev
                case 5: scangetcon(code, ref pos, ref mask); break;
                case 6:   // function
                    switch (M[b + pos++])
                    {
                        case 2: pos++; break;
                        case 1: if (checkDriver && CheckCallDriverV4(b, pos - 2)) driverV4 = true; break;
                        case 3: case 4: case 5: case 6: break;
                        case 250: while (M[b + pos++] != 0) { } break;   // printstr
                        default: valid = false; break;
                    }
                    break;
                case 7: pos += 4; break;   // input
                case 8: scangetcon(code, ref pos, ref mask); pos++; break;
                case 9: case 10: case 11: pos += 2; break;
                case 14: jumpKill = true; finished = true; break;   // jump
                case 15: pos += 4; break;   // exit
                case 16: case 17: case 18: case 19:
                {
                    pos += 2;
                    int val = scangetaddr(code, b, ref pos, acode, ref mask);
                    valid = ValidateSequence(b, image, val, acode, ref size, fsize, ref min, ref max, rts, ref jumpKill, checkDriver, ref driverV4);
                    break;
                }
                case 20: if (M[b + pos++] != 0) pos++; break;   // screen
                case 21: case 22: pos++; break;                 // cleartg, picture
                case 23: pos += 6; break;                       // getnextobject
                case 24: case 25: case 26: case 27:
                {
                    pos++;
                    scangetcon(code, ref pos, ref mask);
                    int val = scangetaddr(code, b, ref pos, acode, ref mask);
                    valid = ValidateSequence(b, image, val, acode, ref size, fsize, ref min, ref max, rts, ref jumpKill, checkDriver, ref driverV4);
                    break;
                }
                case 28: break;   // printinput
                default: valid = false; break;   // 12, 13, 29-31: illegal
            }
        } while (valid && !finished && pos < fsize);
        size += pos - iPos;
        return valid;
    }

    static byte calcchecksum(byte[] m, int p, int num) { byte d1 = 0; while (num-- != 0) d1 += m[p++]; return d1; }

    /// <summary>V3/V4 header search; sets L9GameType. Returns the offset of the header or -1.</summary>
    int Scan(int b, int fsize)
    {
        var chk = new byte[fsize + 1];
        var image = new byte[fsize + Pad];
        int maxSize = 0, offset = -1;
        for (int i = 1; i <= fsize; i++) chk[i] = (byte)(chk[i - 1] + M[b + i - 1]);
        for (int i = 0; i < fsize - 33; i++)
        {
            int num = W(b + i) + 1;
            if (num > 0x2000 && i + num <= fsize && chk[i + num] == chk[i])
            {
                int md = W(b + i + 0x2), ml = W(b + i + 0x4), dd = W(b + i + 0xa), dl = W(b + i + 0xc);
                if (ml > 0 && md > 0 && i + md + ml <= fsize && dd > 0 && dl > 0 && i + dd + dl * 4 <= fsize)
                {
                    int j, d0 = 0;
                    for (j = 0; j < 12; j++)   // v4 files may have acodeptr in 8000-9000
                    {
                        d0 = W(b + i + 0x12 + j * 2);
                        if (j != 11 && d0 >= 0x8000 && d0 < 0x9000) { if (d0 >= 0x8000 + ListAreaSize) break; }
                        else if (i + d0 > fsize) break;
                    }
                    if (j < 12) continue;   // list9 ptr must be in listarea, acode ptr in data
                    int l9 = W(b + i + 0x12 + 10 * 2);
                    if (l9 < 0x8000 || l9 >= 0x8000 + ListAreaSize) continue;
                    int size = 0, min = i + d0, max = i + d0;
                    bool jk = false, driverV4 = false;
                    if (ValidateSequence(b, image, i + d0, i + d0, ref size, fsize, ref min, ref max, false, ref jk, true, ref driverV4)
                        && size > maxSize && size > 100)
                    {
                        offset = i;
                        maxSize = size;
                        L9GameType = driverV4 ? GameType.V4 : GameType.V3;
                    }
                }
            }
        }
        return offset;
    }

    int ScanV2(int b, int fsize)
    {
        var chk = new byte[fsize + Pad];   // chk[i + 32] reads past the end for the last bytes (C: whatever follows)
        var image = new byte[fsize + Pad];
        int maxSize = 0, offset = -1;
        for (int i = 1; i <= fsize; i++) chk[i] = (byte)(chk[i - 1] + M[b + i - 1]);
        for (int i = 0; i < fsize - 28; i++)
        {
            int num = W(b + i + 28) + 1;
            if (i + num <= fsize && ((chk[i + num] - chk[i + 32]) & 0xff) == M[b + i + 0x1e])
            {
                int j, d0 = 0;
                for (j = 0; j < 14; j++)
                {
                    d0 = W(b + i + j * 2);
                    if (j != 13 && d0 >= 0x8000 && d0 < 0x9000) { if (d0 >= 0x8000 + ListAreaSize) break; }
                    else if (i + d0 > fsize) break;
                }
                if (j < 14) continue;
                int l9 = W(b + i + 6 + 9 * 2);
                if (l9 < 0x8000 || l9 >= 0x8000 + ListAreaSize) continue;
                int size = 0, min = i + d0, max = i + d0;
                bool jk = false, dummy = false;
                if (ValidateSequence(b, image, i + d0, i + d0, ref size, fsize, ref min, ref max, false, ref jk, false, ref dummy)
                    && size > maxSize && size > 100)
                {
                    offset = i;
                    maxSize = size;
                }
            }
        }
        return offset;
    }

    int ScanV1(int b, int fsize)
    {
        var image = new byte[fsize + Pad];
        int maxPos = -1, maxCount = 0;
        for (int i = 0; i < fsize; i++)
        {
            if ((M[b + i] == 0 && M[b + i + 1] == 6) || (M[b + i] == 32 && M[b + i + 1] == 4))
            {
                int size = 0, min = i, max = i;
                bool jk = false, dummy = false;
                if (ValidateSequence(b, image, i, i, ref size, fsize, ref min, ref max, false, ref jk, false, ref dummy)
                    && size > maxCount && size > 100 && size < 10000)
                {
                    maxCount = size;
                    maxPos = i;
                }
                for (int p = min; p <= max; p++) if (image[p] == 2) image[p] = 0;
            }
        }

        // V1 dictionary detection from L9Cut by Paul David Doherty
        int dictOff1 = 0;
        byte dictVal1 = 0xff, dictVal2 = 0xff;
        for (int i = 0; i < fsize - 20; i++)
            if (M[b + i] == 'A' && M[b + i + 1] == 'T' && M[b + i + 2] == 'T' && M[b + i + 3] == 'A' && M[b + i + 4] == 'C' && M[b + i + 5] == 0xcb)
            {
                dictOff1 = i;
                dictVal1 = M[b + i + 6];
                break;
            }
        for (int i = dictOff1; i < fsize - 20; i++)
            if (M[b + i] == 'B' && M[b + i + 1] == 'U' && M[b + i + 2] == 'N' && M[b + i + 3] == 'C' && M[b + i + 4] == 0xc8)
            {
                dictVal2 = M[b + i + 5];
                break;
            }
        L9V1Game = -1;
        if (dictVal1 != 0xff || dictVal2 != 0xff)
            for (int i = 0; i < L9V1Games.Length; i++)
                if (L9V1Games[i].DictVal1 == dictVal1 && L9V1Games[i].DictVal2 == dictVal2)
                {
                    L9V1Game = i;
                    dictdata = b + dictOff1 - L9V1Games[i].DictStart;
                }

        if (maxPos > 0)
        {
            acodeptr = b + maxPos;
            return 0;
        }
        return -1;
    }

    static int Rd(byte[] buf, int i) => (uint)i < (uint)buf.Length ? buf[i] : 0;

    /// <summary>Finds the line-drawing subroutines in <paramref name="buf"/>[<paramref name="start"/>, +<paramref name="testsize"/>).</summary>
    static bool findsubs(byte[] buf, int start, int testsize, out int picdata, out int picsize)
    {
        picdata = -1; picsize = 0;
        if (testsize < 16) return false;
        // Each subroutine starts with a header nn | nl | ll (number 0x000-0x7ff, length 0x004-0x3ff) and ends with 0xff.
        // Search for the header of the second subroutine (0xff | nn | nl | ll), then walk the length fields.
        for (int i = 4; i < testsize - 4; i++)
        {
            int picptr = start + i;
            if (Rd(buf, picptr - 1) != 0xff || (Rd(buf, picptr) & 0x80) != 0 || (Rd(buf, picptr + 1) & 0x0c) != 0 || Rd(buf, picptr + 2) < 4)
                continue;
            int count = 0, startptr = picptr, length;
            while (true)
            {
                length = ((Rd(buf, picptr + 1) & 0x0f) << 8) + Rd(buf, picptr + 2);
                if (length > 0x3ff || picptr + length + 4 > start + testsize) break;
                picptr += length;
                if (Rd(buf, picptr - 1) != 0xff) { picptr -= length; break; }
                if ((Rd(buf, picptr) & 0x80) != 0 || (Rd(buf, picptr + 1) & 0x0c) != 0 || Rd(buf, picptr + 2) < 4) break;
                count++;
            }
            if (count > 10)
            {
                int tmpptr = startptr;
                for (int j = 4; j < 0x3ff; j++)   // search for the start of the first subroutine
                {
                    tmpptr = startptr - j;
                    if (Rd(buf, tmpptr) == 0xff || tmpptr < start) break;
                    length = ((Rd(buf, tmpptr + 1) & 0x0f) << 8) + Rd(buf, tmpptr + 2);
                    if (tmpptr + length == startptr) { startptr = tmpptr; break; }
                }
                if (Rd(buf, tmpptr) != 0xff)
                {
                    picdata = startptr;
                    picsize = picptr - startptr;
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Scanning recurses deeply (one level per branch): run it with a large stack.</summary>
    static T WithBigStack<T>(Func<T> f)
    {
        T result = default!;
        Exception? error = null;
        var t = new Thread(() => { try { result = f(); } catch (Exception e) { error = e; } }, 16 * 1024 * 1024);
        t.Start();
        t.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        return result;
    }

    sealed class NoHost : ILevel9Host
    {
        public void PrintChar(char c) { }
        public void Flush() { }
        public string? Input() => null;
        public char ReadChar(int millis) => '\0';
        public bool SaveFile(byte[] data) => false;
        public byte[]? LoadFile() => null;
    }

    /// <summary>Level 9 game data somewhere in <paramref name="data"/>, found like the loader does (V1 only for the
    /// known V1 games): its A-code version 1-4, or null. Used to find games in files taken from disk images.</summary>
    public static int? FindGame(byte[] data)
    {
        if (data.Length < 256) return null;
        var l9 = new Level9Interpreter(new NoHost()) { M = new byte[FileBase + data.Length + Pad] };
        data.CopyTo(l9.M, FileBase);
        bool found = WithBigStack(() =>
        {
            l9.L9GameType = GameType.V3;   // Scan sets V3 or V4
            if (l9.Scan(FileBase, data.Length) >= 0) return true;
            l9.L9GameType = GameType.V2;
            if (l9.ScanV2(FileBase, data.Length) >= 0) return true;
            l9.L9GameType = GameType.V1;
            return l9.ScanV1(FileBase, data.Length) >= 0 && l9.L9V1Game >= 0;
        });
        return found ? (int)l9.L9GameType + 1 : null;
    }

    bool intinitialise(string filename, string? picname)
    {
        pictureFile = null;
        picBuf = null;
        picturedata = -1;
        picturesize = 0;
        gfxa5 = -1;

        byte[] data;
        try { data = File.ReadAllBytes(filename); }
        catch { error($"\rUnable to load: {filename}\r"); return false; }
        if (data.Length < 256)
        {
            error("\rFile is too small to contain a Level 9 game\r");
            return false;
        }
        var nm = new byte[FileBase + data.Length + Pad];
        Array.Copy(M, nm, ListRegion);   // the list area survives loading the next part
        data.CopyTo(nm, FileBase);
        M = nm;
        fileSize = data.Length;

        if (picname is not null && File.Exists(picname))
        {
            try { pictureFile = File.ReadAllBytes(picname); } catch { pictureFile = null; }
        }
        screencalled = 0;
        l9textmode = 0;

        int offset = WithBigStack(() =>
        {
            int o = Scan(FileBase, fileSize);
            if (o >= 0) return o;
            L9GameType = GameType.V2;
            o = ScanV2(FileBase, fileSize);
            if (o >= 0) return o;
            L9GameType = GameType.V1;
            return ScanV1(FileBase, fileSize);
        });
        if (offset < 0)
        {
            error($"\rUnable to locate valid Level 9 game in file: {Path.GetFileName(filename)}\r");
            return false;
        }

        startdata = FileBase + offset;
        fileSize -= offset;

        if (L9GameType == GameType.V1)
        {
            if (L9V1Game < 0)
            {
                error("\rWhat appears to be V1 game data was found, but the game was not recognised.\rEither this is an unknown V1 game file or, more likely, it is corrupted.\r");
                return false;
            }
            for (int i = 0; i < 5; i++)
            {
                int off = L9V1Games[L9V1Game].Ptrs[i];
                L9Pointers[i + 2] = off < 0 ? acodeptr + off : off;   // list area starts at index 0
            }
            absdatablock = acodeptr - L9V1Games[L9V1Game].AbsData;
        }
        else
        {
            int hdoffset = L9GameType == GameType.V2 ? 4 : 0x12;
            for (int i = 0; i < 12; i++)
            {
                int d0 = W(startdata + hdoffset + i * 2);
                L9Pointers[i] = i != 11 && d0 >= 0x8000 && d0 <= 0x9000 ? d0 - 0x8000 : startdata + d0;
            }
            absdatablock = L9Pointers[0];
            dictdata = L9Pointers[1];
            list2ptr = L9Pointers[3];
            list3ptr = L9Pointers[4];
            list9startptr = L9Pointers[10];
            acodeptr = L9Pointers[11];
        }

        switch (L9GameType)
        {
            case GameType.V1:
                startmd = acodeptr + L9V1Games[L9V1Game].MsgStart;
                startmdV2 = startmd + L9V1Games[L9V1Game].MsgLen;
                if (analyseV1(out var a1) && a1 > 2 && a1 < 10) L9MsgType = MsgType.V1;
                else
                {
                    error($"\rUnable to identify V1 message table in file: {Path.GetFileName(filename)}\r");
                    return false;
                }
                break;
            case GameType.V2:
                startmd = startdata + W(startdata);
                startmdV2 = startdata + W(startdata + 0x2);
                if (analyseV2(out var a2) && a2 > 2 && a2 < 10) L9MsgType = MsgType.V2;
                else if (analyseV1(out var b1) && b1 > 2 && b1 < 10) L9MsgType = MsgType.V1;
                else
                {
                    error($"\rUnable to identify V2 message table in file: {Path.GetFileName(filename)}\r");
                    return false;
                }
                break;
            default:   // V3, V4
                startmd = startdata + W(startdata + 0x2);
                endmd = startmd + W(startdata + 0x4);
                defdict = startdata + W(startdata + 6);
                endwdp5 = defdict + 5 + W(startdata + 0x8);
                dictdata = startdata + W(startdata + 0x0a);
                dictdatalen = W(startdata + 0x0c);
                wordtable = startdata + W(startdata + 0xe);
                break;
        }

        // line-drawn pictures: the picture file, else look in the game data
        if (pictureFile is not null)
        {
            if (findsubs(pictureFile, 0, pictureFile.Length, out var pd, out var ps)) { picBuf = pictureFile; picturedata = pd; picturesize = ps; }
        }
        else if (findsubs(M, startdata, fileSize, out var pd, out var ps) || findsubs(M, FileBase, startdata - FileBase, out pd, out ps))
        {
            picBuf = M;
            picturedata = pd;
            picturesize = ps;
        }

        Array.Clear(FirstLine);
        FirstLinePos = 0;
        return true;
    }

    /// <summary>LoadGame2: loads a (next) game file without clearing the work space.</summary>
    bool LoadGame2(string filename, string? picname)
    {
        Running = false;
        ibuffptr = -1;
        if (!intinitialise(filename, picname)) return false;
        codeptr = acodeptr;
        randomseed = constseed > 0 ? constseed : (ushort)DateTime.UtcNow.Ticks;
        LastGame = filename;
        return Running = true;
    }

    /// <summary>Loads a game file (any file holding Level 9 game data, e.g. a Spectrum snapshot) and an optional line-drawn picture file.</summary>
    public bool LoadGame(string filename, string? picname = null)
    {
        bool ret = LoadGame2(filename, picname);
        showtitle = 1;
        clearworkspace();
        stackptr = 0;
        Array.Clear(M, 0, ListAreaSize);
        return ret;
    }

    /// <summary>Fixed random seed (like #seed); 0 = from the clock at the next load.</summary>
    public void Seed(ushort seed) => randomseed = constseed = seed;

    /// <summary>True when the file holds Level 9 game data the interpreter can run.</summary>
    public static bool IsLevel9Game(string path)
    {
        try { return new Level9Interpreter(new NullHost()).LoadGame(path); }
        catch { return false; }
    }

    sealed class NullHost : ILevel9Host
    {
        public void PrintChar(char c) { }
        public void Flush() { }
        public string? Input() => null;
        public char ReadChar(int millis) => '\0';
        public bool SaveFile(byte[] data) => false;
        public byte[]? LoadFile() => null;
    }
}
