// Skald.Level9 — GPL v2+ (see COPYING). A-code execution, input and save/restore (level9.c).

namespace Skald.Level9;

public sealed partial class Level9Interpreter
{
    // ── operands ──────────────────────────────────────────────────────────
    int movewa5d0() { int r = W(codeptr); codeptr += 2; return r; }
    int getcon() => (code & 64) != 0 ? M[codeptr++] : movewa5d0();

    int getaddr()
    {
        if ((code & 0x20) != 0)
        {
            int diff = (sbyte)M[codeptr++];
            return codeptr + diff - 1;
        }
        return acodeptr + movewa5d0();
    }

    /// <summary>getvar: index into the variable table.</summary>
    int getvar() => M[codeptr++];

    void Goto()
    {
        int target = getaddr();
        if (target == codeptr - 2) Running = false;   // endless loop
        else codeptr = target;
    }

    void intgosub()
    {
        int newcodeptr = getaddr();
        if (stackptr == StackSize)
        {
            error("\rStack overflow error\r");
            Running = false;
            return;
        }
        stack[stackptr++] = (ushort)(codeptr - acodeptr);
        codeptr = newcodeptr;
    }

    void intreturn()
    {
        if (stackptr == 0)
        {
            error("\rStack underflow error\r");
            Running = false;
            return;
        }
        codeptr = acodeptr + stack[--stackptr];
    }

    void printnumber() => printdecimald0(vartable[getvar()]);

    void messagec()
    {
        if (L9GameType <= GameType.V2) printmessageV2(getcon());
        else printmessage(getcon());
    }

    void messagev()
    {
        if (L9GameType <= GameType.V2) printmessageV2(vartable[getvar()]);
        else printmessage(vartable[getvar()]);
    }

    // ── driver calls (list 9 holds the function and its parameters) ───────
    void driver(int d0, int a6)
    {
        switch (d0)
        {
            case 0x0c: SetW(a6, _rand.Next(0x8000)); break;   // randomnumber
            case 0x03:   // driverosrdch
                _host.Flush();
                M[a6] = Cheating ? (byte)'\r' : (byte)_host.ReadChar(20);
                break;
            case 0x19:   // lensdisplay
                printstring("\rLenslok code is ");
                printchar(M[a6]);
                printchar(M[a6 + 1]);
                printchar('\r');
                break;
            case 0x0e: M[a6] = 0; break;   // v4
            case 0x20: _host.ShowBitmap(M[a6 + 1], M[a6 + 3], M[a6 + 5]); break;
            case 0x22: M[a6] = 0; M[list9startptr + 2] = 0; break;   // checkfordisc
        }
    }

    void ramsave(int i)
    {
        var s = ramsavearea[i];
        for (int v = 0; v < 256; v++) { s[v * 2] = (byte)vartable[v]; s[v * 2 + 1] = (byte)(vartable[v] >> 8); }
        Array.Copy(M, 0, s, 512, ListAreaSize);
    }

    void ramload(int i)
    {
        var s = ramsavearea[i];
        for (int v = 0; v < 256; v++) vartable[v] = (ushort)(s[v * 2] | s[v * 2 + 1] << 8);
        Array.Copy(s, 512, M, 0, ListAreaSize);
    }

    void calldriver()
    {
        int a6 = list9startptr;
        int d0 = M[a6++];
        if (d0 is 0x16 or 0x17)
        {
            int d1 = M[a6];
            if (d1 > 0xfa) M[a6] = 1;
            else if (d1 + 1 >= RamSaveSlots) M[a6] = 0xff;
            else
            {
                M[a6] = 0;
                if (d0 == 0x16) ramsave(d1 + 1); else ramload(d1 + 1);
            }
            M[list9startptr] = M[a6];
        }
        else if (d0 == 0x0b)
        {
            string newName = LastGame;
            if (M[a6] == 0)
            {
                printstring("\rSearching for next sub-game file.\r");
                if (_host.GetGameFile(newName) is not { } next)
                {
                    printstring("\rFailed to load game.\r");
                    return;
                }
                newName = next;
            }
            else newName = SetFileNumber(newName, M[a6]);
            LoadGame2(newName, null);
        }
        else driver(d0, a6);
    }

    /// <summary>os_set_filenumber: replaces the last digit of the file name (gamedat1.dat -> gamedat2.dat).</summary>
    static string SetFileNumber(string path, int n)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileName(path).ToCharArray();
        for (int i = name.Length - 1; i >= 0; i--)
            if (char.IsAsciiDigit(name[i])) { name[i] = (char)('0' + n); break; }
        return Path.Combine(dir, new string(name));
    }

    void L9Random()
    {
        randomseed = (ushort)((((randomseed << 8) + 0x0a - randomseed) << 2) + randomseed + 1);
        vartable[getvar()] = (ushort)(randomseed & 0xff);
    }

    // ── save / restore ────────────────────────────────────────────────────
    byte[] SaveState(int savedCode)
    {
        var b = new byte[SaveSize];
        BitConverter.TryWriteBytes(b.AsSpan(0), L9Id);
        void U16(int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        U16(4, savedCode); U16(6, stackptr); U16(8, ListAreaSize); U16(10, StackSize); U16(12, FilenameSize); U16(14, 0);
        for (int v = 0; v < 256; v++) U16(16 + v * 2, vartable[v]);
        Array.Copy(M, 0, b, 16 + 512, ListAreaSize);
        for (int s = 0; s < StackSize; s++) U16(16 + 512 + ListAreaSize + s * 2, stack[s]);
        var fn = System.Text.Encoding.ASCII.GetBytes(Path.GetFileName(LastGame));
        Array.Copy(fn, 0, b, SaveSize - FilenameSize, Math.Min(fn.Length, FilenameSize - 1));
        ushort sum = 0;
        foreach (var x in b) sum += x;
        U16(14, sum);
        return b;
    }

    void save()
    {
        printstring(_host.SaveFile(SaveState(codeptr - acodeptr)) ? "\rGame saved.\r" : "\rUnable to save game.\r");
    }

    bool CheckFile(byte[] gs)
    {
        if (gs.Length != SaveSize || BitConverter.ToUInt32(gs, 0) != L9Id) return false;
        ushort sum = (ushort)(gs[14] | gs[15] << 8);
        gs[14] = gs[15] = 0;
        foreach (var x in gs) sum -= x;
        if (sum != 0) return false;
        char c = 'Y';
        var name = CString(gs, SaveSize - FilenameSize);
        if (!string.Equals(name, Path.GetFileName(LastGame), StringComparison.OrdinalIgnoreCase))
        {
            printstring("\rWarning: game path name does not match, you may be about to load this position file into the wrong story file.\r");
            printstring("Are you sure you want to restore? (Y/N)");
            _host.Flush();
            c = '\0';
            while (c is not ('y' or 'Y' or 'n' or 'N'))
            {
                c = _host.ReadChar(20);
                if (!Running) return false;
            }
        }
        return c is 'y' or 'Y';
    }

    void LoadWorkspace(byte[] gs, bool full)
    {
        int U16(int o) => gs[o] | gs[o + 1] << 8;
        for (int v = 0; v < 256; v++) vartable[v] = (ushort)U16(16 + v * 2);
        Array.Copy(gs, 16 + 512, M, 0, ListAreaSize);
        if (!full) return;
        for (int s = 0; s < StackSize; s++) stack[s] = (ushort)U16(16 + 512 + ListAreaSize + s * 2);
        stackptr = U16(6);
        codeptr = acodeptr + U16(4);
    }

    /// <summary>Old 8-bit position file: variables (512 bytes) and the first part of the list area.</summary>
    void LoadV1File(byte[] gs)
    {
        Array.Clear(M, 0, ListAreaSize);
        for (int v = 0; v < 256; v++) vartable[v] = (ushort)(gs[v * 2] | gs[v * 2 + 1] << 8);
        Array.Copy(gs, 512, M, 0, V1FileSize - 512);
    }

    void DoRestore(bool full)
    {
        if (_host.LoadFile() is { } gs)
        {
            if (gs.Length == V1FileSize)
            {
                printstring("\rGame restored.\r");
                LoadV1File(gs);
            }
            else if (CheckFile(gs))
            {
                printstring("\rGame restored.\r");
                LoadWorkspace(gs, full);
            }
            else printstring("\rSorry, unrecognised format. Unable to restore\r");
        }
        else printstring("\rUnable to restore game.\r");
    }

    void NormalRestore()
    {
        if (Cheating)
        {
            Cheating = false;   // not really an error
            error($"\rWord is: {CString(ibuff, 0)}\r");
        }
        DoRestore(full: false);
    }

    void restore() => DoRestore(full: true);

    // ── script playback (#play) ───────────────────────────────────────────
    void playback()
    {
        scriptfile?.Dispose();
        scriptfile = _host.OpenScriptFile();
        printstring(scriptfile is not null ? "\rPlaying back input from script file.\r" : "\rUnable to play back script file.\r");
    }

    bool scriptinput()
    {
        while (scriptfile is not null)
        {
            var line = scriptfile.ReadLine();
            if (line is null)
            {
                scriptfile.Dispose();
                scriptfile = null;
                continue;
            }
            SetIbuff(line);
            for (int p = 0; ibuff[p] != 0; p++)
            {
                if (ibuff[p] is (byte)'\n' or (byte)'\r' or (byte)'[' or (byte)';') { ibuff[p] = 0; break; }
                if (ibuff[p] == '#' && !(p == 0 && CString(ibuff, 0).StartsWith("#seed ", StringComparison.OrdinalIgnoreCase))) { ibuff[p] = 0; break; }
            }
            if (ibuff[0] != 0)
            {
                printstring(CString(ibuff, 0));
                lastchar = lastactualchar = '.';
                return true;
            }
        }
        return false;
    }

    void clearworkspace() => Array.Clear(vartable);

    void ilins(int d0)
    {
        error($"\rIllegal instruction: {d0}\r");
        Running = false;
    }

    void function()
    {
        int d0 = M[codeptr++];
        switch (d0)
        {
            case 1:
                if (L9GameType == GameType.V1) StopGame();
                else calldriver();
                break;
            case 2: L9Random(); break;
            case 3: save(); break;
            case 4: NormalRestore(); break;
            case 5: clearworkspace(); break;
            case 6: stackptr = 0; break;
            case 250:
                printstring(CString(M, codeptr));
                while (M[codeptr++] != 0) { }
                break;
            default: ilins(d0); break;
        }
    }

    // ── v3/v4 input ───────────────────────────────────────────────────────
    void findmsgequiv(int d7)
    {
        int d4 = -1, d0, a2 = startmd;
        do
        {
            d4++;
            if (a2 > endmd) return;
            d0 = M[a2];
            if ((d0 & 0x80) != 0)
            {
                a2++;
                d4 += d0 & 0x7f;
            }
            else if ((d0 & 0x40) != 0)
            {
                int d6 = getmdlength(ref a2);
                while (true)
                {
                    if (d6 == 0) break;
                    int d1 = M[a2++];
                    d6--;
                    if ((d1 & 0x80) != 0)
                    {
                        if (d1 < 0x90) { a2++; d6--; }
                        else
                        {
                            d0 = (d1 << 8) + M[a2++];
                            d6--;
                            if (d7 == (d0 & 0xfff))
                            {
                                d0 = ((d0 << 1) & 0xe000) | d4;
                                M[list9ptr + 1] = (byte)d0;
                                M[list9ptr] = (byte)(d0 >> 8);
                                list9ptr += 2;
                                if (list9ptr >= list9startptr + 0x20) return;
                            }
                        }
                    }
                }
            }
            else { int len = getmdlength(ref a2); a2 += len; }   // C: a2 advanced over the length bytes first
        } while (true);
    }

    bool unpackword()
    {
        if (unpackd3 == 0x1b) return true;
        int a3 = unpackd3 & 3;
        while (true)
        {
            int d0 = getdictionarycode();
            if (dictptr >= endwdp5) return true;
            if (d0 >= 0x1b)
            {
                threechars[a3] = 0;
                unpackd3 = d0;
                return false;
            }
            threechars[a3++] = (byte)getdictionary(d0);
        }
    }

    bool initunpack(int ptr)
    {
        initdict(ptr);
        unpackd3 = 0x1c;
        return unpackword();
    }

    static int partword(int c)
    {
        c = ToLower(c);
        if (c is 0x27 or 0x2d) return 0;
        if (c < 0x30) return 1;
        if (c < 0x3a) return 0;
        if (c < 0x61) return 1;
        if (c < 0x7b) return 0;
        return 1;
    }

    int readdecimal()
    {
        int v = 0;
        for (int i = 0; obuff[i] is >= (byte)'0' and <= (byte)'9'; i++) v = unchecked(v * 10 + obuff[i] - '0');
        return v;
    }

    void checknumber()
    {
        if (obuff[0] is >= 0x30 and < 0x3a)
        {
            int n = readdecimal();
            if (L9GameType == GameType.V4)
            {
                M[list9ptr] = 1;
                SetW(list9ptr + 1, n);
                SetW(list9ptr + 3, 0);
            }
            else
            {
                SetW(list9ptr, n);
                SetW(list9ptr + 2, n >> 16);
                SetW(list9ptr + 4, 0);
            }
        }
        else
        {
            SetW(list9ptr, 0x8000);
            SetW(list9ptr + 2, 0);
        }
    }

    void NextCheat()
    {
        RestoreCheatWorkspace();
        if (!(L9GameType <= GameType.V2 ? GetWordV2(CheatWord++) : GetWordV3(CheatWord++)))
        {
            Cheating = false;
            printstring("\rCheat failed.\r");
            ibuff[0] = 0;
        }
    }

    void RestoreCheatWorkspace()
    {
        var w = CheatWorkspace;
        w.vars.CopyTo(vartable, 0);
        Array.Copy(w.list, M, ListAreaSize);
        w.stack.CopyTo(stack, 0);
        stackptr = w.sp;
        codeptr = acodeptr + w.code;
    }

    void StartCheat()
    {
        Cheating = true;
        CheatWord = 0;
        CheatWorkspace = ((ushort[])vartable.Clone(), M[..ListAreaSize], (ushort[])stack.Clone(), stackptr, codeptr - acodeptr);
        NextCheat();
    }

    /// <summary>Word <paramref name="word"/> of a v3/v4 dictionary into ibuff.</summary>
    bool GetWordV3(int word)
    {
        int subdict = 0;
        initunpack(startdata + W(dictdata));
        unpackword();
        while (word-- != 0)
        {
            if (unpackword())
            {
                if (++subdict == dictdatalen) return false;
                initunpack(startdata + W(dictdata + (subdict << 2)));
                word++;   // force unpack again
            }
        }
        int n = Strlen(threechars);
        for (int i = 0; i < n; i++) ibuff[i] = (byte)(threechars[i] & 0x7f);
        ibuff[n] = 0;
        return true;
    }

    bool CheckHash()
    {
        var s = CString(ibuff, 0);
        bool Is(string cmd) => string.Equals(s, cmd, StringComparison.OrdinalIgnoreCase);
        bool Starts(string cmd) => s.StartsWith(cmd, StringComparison.OrdinalIgnoreCase);
        if (Is("#cheat")) StartCheat();
        else if (Is("#save")) { save(); return true; }
        else if (Is("#restore")) { restore(); return true; }
        else if (Is("#quit"))
        {
            StopGame();
            printstring("\rGame Terminated\r");
            return true;
        }
        else if (Is("#dictionary"))
        {
            CheatWord = 0;
            printstring("\r");
            while (L9GameType <= GameType.V2 ? GetWordV2(CheatWord++) : GetWordV3(CheatWord++))
            {
                error(CString(ibuff, 0) + " ");
                if (_host.StopList() || !Running) break;
            }
            printstring("\r");
            return true;
        }
        else if (Starts("#picture "))
        {
            if (int.TryParse(s[9..].Trim(), out var pic))
            {
                if (L9GameType == GameType.V4) _host.ShowBitmap(pic, 0, 0);
                else show_picture(pic);
            }
            lastactualchar = 0;
            printchar('\r');
            return true;
        }
        else if (Starts("#seed "))
        {
            if (int.TryParse(s[6..].Trim(), out var seed)) randomseed = constseed = (ushort)seed;
            lastactualchar = 0;
            printchar('\r');
            return true;
        }
        else if (Is("#play"))
        {
            playback();
            return true;
        }
        return false;
    }

    bool IsInputChar(int c)
    {
        if (c is '-' or '\'') return true;
        if (L9GameType >= GameType.V3 && c is '.' or ',') return true;
        return IsAlnum(c);
    }

    /// <summary>Reads a line (script, else the host); false = no line, input runs again next time.</summary>
    bool ReadInputLine()
    {
        _host.Flush();
        lastchar = lastactualchar = '.';
        if (!scriptinput())
        {
            if (_host.Input() is not { } line) return false;
            SetIbuff(line);
        }
        if (CheckHash()) return false;
        for (int p = 0; ibuff[p] != 0; p++)   // check for invalid chars
            if (!IsInputChar(ibuff[p])) ibuff[p] = (byte)' ';
        _host.PrintChar((char)(lastactualchar = '\r'));   // force CR but prevent others
        return true;
    }

    bool corruptinginput()
    {
        int d0, d1, d2, abrevword;
        list9ptr = list9startptr;
        if (ibuffptr < 0)
        {
            if (Cheating) NextCheat();
            else if (!ReadInputLine()) return false;
            ibuffptr = 0;
        }

        int a2 = 0, a6 = ibuffptr;
        while (true)
        {
            d0 = ibuff[a6++];
            if (d0 == 0)
            {
                ibuffptr = -1;
                SetW(list9ptr, 0);
                return true;
            }
            if (partword(d0) == 0) break;
            if (d0 != 0x20)
            {
                ibuffptr = a6;
                SetW(list9ptr, 0);
                SetW(list9ptr + 2, 0);
                M[list9ptr + 1] = (byte)d0;
                obuff[a2] = 0x20;
                return true;
            }
        }

        a6--;
        do
        {
            d0 = ibuff[a6++];
            if (partword(d0) == 1) break;
            obuff[a2++] = (byte)ToLower(d0);
        } while (a2 < 0x1f);
        obuff[a2] = 0x20;
        a6--;
        ibuffptr = a6;
        abrevword = -1;
        list9ptr = list9startptr;

        int a0 = dictdata, w;
        d2 = dictdatalen;
        d0 = obuff[0] - 0x61;
        if (d0 < 0)
        {
            w = defdict;
            d1 = 0;
        }
        else
        {
            d1 = 0x67;
            if (d0 < 0x1a)
            {
                d1 = d0 << 2;
                d0 = obuff[1];
                if (d0 != 0x20) d1 += ((d0 - 0x61) >> 3) & 3;
            }
            if (d1 >= d2)
            {
                checknumber();
                return true;
            }
            a0 += d1 << 2;
            w = startdata + W(a0);
            d1 = W(a0 + 2);
        }

        initunpack(w);
        d1--;
        do
        {
            d1++;
            if (unpackword())
            {
                if (abrevword == -1) break;   // ip22
                d0 = abrevword;
            }
            else
            {
                int a1 = 0, ao = 0, d6 = -1;
                do
                {
                    d6++;
                    d0 = ToLower(threechars[a1++] & 0x7f);
                    d2 = obuff[ao++];
                } while (d0 == d2);
                if (d2 != 0x20)
                {
                    if (abrevword == -1) continue;
                    d0 = -1;
                }
                else if (d0 == 0) d0 = d1;
                else if (abrevword != -1) break;
                else if (d6 >= 4) d0 = d1;
                else
                {
                    abrevword = d1;
                    continue;
                }
            }
            findmsgequiv(d1);   // ip18b
            abrevword = -1;
            if (list9ptr != list9startptr)
            {
                SetW(list9ptr, 0);
                return true;
            }
        } while (true);
        checknumber();
        return true;
    }

    // ── v1/v2 input ───────────────────────────────────────────────────────
    static bool IsDictionaryChar(int c) =>
        c is '?' or '-' or '\'' or '/' or '!' or '.' or ',' or >= 'A' and <= 'Z' or >= '0' and <= '9';

    bool GetWordV2(int word)
    {
        int ptr = dictdata, x;
        while (word-- != 0)
        {
            do { x = M[ptr++]; } while (x > 0 && x < 0x7f);
            if (x == 0) return false;   // no more words
            ptr++;
        }
        int b = 0;
        do
        {
            x = M[ptr++];
            if (!IsDictionaryChar(x & 0x7f)) return false;
            ibuff[b++] = (byte)(x & 0x7f);
        } while (x > 0 && x < 0x7f);
        ibuff[b] = 0;
        return true;
    }

    bool inputV2(out int wordcount)
    {
        wordcount = 0;
        if (Cheating) NextCheat();
        else if (!ReadInputLine()) return false;

        int end = Strlen(ibuff);   // add space onto end
        ibuff[end] = 32;
        ibuff[end + 1] = 0;

        int ip = 0, op = 0, list0 = dictdata, a, x;
        while (ibuff[ip] == 32) ++ip;
        int ptr = ip;
        do
        {
            while (ibuff[ptr] == 32) ++ptr;
            if (ibuff[ptr] == 0) break;
            wordcount++;
            do { a = ibuff[++ptr]; } while (a != 32 && a != 0);
        } while (ibuff[ptr] > 0);

        while (true)
        {
            ptr = ip;
            while (ibuff[ip] == 32) ++ip;
            while (true)
            {
                a = ibuff[ip];
                x = M[list0++];
                if (a == 32) break;
                if (a == 0)
                {
                    obuff[op++] = 0;
                    return true;
                }
                ++ip;
                if (!IsDictionaryChar(x & 0x7f)) x = 0;
                if (ToLower(x & 0x7f) != ToLower(a))
                {
                    while (x > 0 && x < 0x7f) x = M[list0++];
                    if (x == 0)
                    {
                        do
                        {
                            a = ibuff[ip++];
                            if (a == 0)
                            {
                                obuff[op] = 0;
                                return true;
                            }
                        } while (a != 32);
                        while (ibuff[ip] == 32) ++ip;
                        list0 = dictdata;
                        ptr = ip;
                    }
                    else
                    {
                        list0++;
                        ip = ptr;
                    }
                }
                else if (x >= 0x7f) break;
            }
            a = ibuff[ip];
            if (a != 32)
            {
                ip = ptr;
                list0 += 2;
                continue;
            }
            --list0;
            while (M[list0++] < 0x7e) { }
            if (op < obuff.Length - 1) obuff[op++] = M[list0];
            while (ibuff[ip] == 32) ++ip;
            list0 = dictdata;
        }
    }

    void input()
    {
        if (L9GameType == GameType.V3 && FirstPicture >= 0)
        {
            show_picture(FirstPicture);
            FirstPicture = -1;
        }
        // when no line was read the instruction runs again next time (save/restore out of line, #commands)
        codeptr--;
        if (L9GameType <= GameType.V2)
        {
            if (inputV2(out var wordcount))
            {
                codeptr++;
                vartable[getvar()] = obuff[0];
                vartable[getvar()] = obuff[1];
                vartable[getvar()] = obuff[2];
                vartable[getvar()] = (ushort)wordcount;
            }
        }
        else if (corruptinginput()) codeptr += 5;
    }

    void varcon() { int d6 = getcon(); vartable[getvar()] = (ushort)d6; }
    void varvar() { var d6 = vartable[getvar()]; vartable[getvar()] = d6; }
    void _add() { var d0 = vartable[getvar()]; vartable[getvar()] += d0; }
    void _sub() { var d0 = vartable[getvar()]; vartable[getvar()] -= d0; }

    void jump()
    {
        int d0 = W(codeptr);
        codeptr += 2;
        int a0 = acodeptr + ((d0 + (vartable[getvar()] << 1)) & 0xffff);
        codeptr = acodeptr + W(a0);
    }

    void exit1(out byte d4, out byte d5, byte d6, byte d7)
    {
        int a0 = absdatablock;
        byte d1 = d7, d0;
        d4 = d5 = 0;
        bool notfn4 = false;
        if (--d1 != 0)
        {
            do
            {
                d0 = M[a0];
                if (L9GameType == GameType.V4 && d0 == 0 && M[a0 + 1] == 0) { notfn4 = true; break; }
                a0 += 2;
            } while ((d0 & 0x80) == 0 || --d1 != 0);
        }
        if (!notfn4)
        {
            do
            {
                d4 = M[a0++];
                if ((d4 & 0xf) == d6)
                {
                    d5 = M[a0];
                    return;
                }
                a0++;
            } while ((d4 & 0x80) == 0);
        }
        // The Price of Magik calls this with a value greater than the table (a game bug): 0xff then
        d6 = d6 < exitreversaltable.Length ? exitreversaltable[d6] : (byte)0xff;
        a0 = absdatablock;
        d5 = 1;
        do
        {
            d4 = M[a0++];
            if ((d4 & 0x10) == 0 || (d4 & 0xf) != d6) a0++;
            else if (M[a0++] == d7) return;
            if ((d4 & 0x80) != 0) d5++;
        } while (d4 != 0);
        d5 = 0;
    }

    void Exit()
    {
        byte d7 = (byte)vartable[getvar()];
        byte d6 = (byte)vartable[getvar()];
        exit1(out var d4, out var d5, d6, d7);
        vartable[getvar()] = (ushort)((d4 & 0x70) >> 4);
        vartable[getvar()] = d5;
    }

    void IfVT(Func<ushort, ushort, bool> cond)
    {
        var d0 = vartable[getvar()];
        var d1 = vartable[getvar()];
        int a0 = getaddr();
        if (cond(d0, d1)) codeptr = a0;
    }

    void IfCT(Func<ushort, int, bool> cond)
    {
        var d0 = vartable[getvar()];
        int d1 = getcon();
        int a0 = getaddr();
        if (cond(d0, d1)) codeptr = a0;
    }

    // ── getnextobject ─────────────────────────────────────────────────────
    void initgetobj()
    {
        numobjectfound = 0;
        @object = 0;
        Array.Clear(gnoscratch);
    }

    void getnextobject()
    {
        int d2 = vartable[getvar()];
        int hisearchposvar = getvar(), searchposvar = getvar();
        int d3 = vartable[hisearchposvar], d4 = vartable[searchposvar];
        do
        {
            if ((d3 | d4) == 0)
            {
                gnosp = 128;   // initgetobjsp
                searchdepth = 0;
                initgetobj();
                break;
            }
            if (numobjectfound == 0) inithisearchpos = d3;
            do
            {
                if (d4 == M[list2ptr + ++@object])
                {
                    int d6 = M[list3ptr + @object] & 0x1f;
                    if (d6 != d3)
                    {
                        if (d6 == 0 || d3 == 0) continue;
                        if (d3 != 0x1f)
                        {
                            gnoscratch[d6] = (byte)d6;
                            continue;
                        }
                        d3 = d6;
                    }
                    numobjectfound++;   // gnofound
                    gnostack[--gnosp] = (ushort)@object;
                    gnostack[--gnosp] = 0x1f;
                    vartable[hisearchposvar] = (ushort)d3;
                    vartable[searchposvar] = (ushort)d4;
                    vartable[getvar()] = (ushort)@object;
                    vartable[getvar()] = (ushort)numobjectfound;
                    vartable[getvar()] = (ushort)searchdepth;
                    return;
                }
            } while (@object <= d2);

            if (inithisearchpos == 0x1f)
            {
                gnoscratch[d3] = 0;
                d3 = 0;
                do
                {
                    if (gnoscratch[d3] != 0)
                    {
                        gnostack[--gnosp] = (ushort)d4;
                        gnostack[--gnosp] = (ushort)d3;
                    }
                } while (++d3 < 0x1f);
            }
            if (gnosp != 128)   // gnonewlevel
            {
                d3 = gnostack[gnosp++];
                d4 = gnostack[gnosp++];
            }
            else d3 = d4 = 0;
            numobjectfound = 0;
            if (d3 == 0x1f) searchdepth++;
            initgetobj();
        } while (d4 != 0);

        vartable[hisearchposvar] = 0;   // gnofinish
        vartable[searchposvar] = 0;
        vartable[getvar()] = (ushort)(@object = 0);
        vartable[getvar()] = (ushort)numobjectfound;
        vartable[getvar()] = (ushort)searchdepth;
    }

    void printinput()
    {
        for (int p = 0; obuff[p] != ' ' && p < obuff.Length - 1; p++) printchar(obuff[p]);
    }

    void listhandler()
    {
        if ((code & 0x1f) > 0xa)
        {
            error($"\rillegal list access {code & 0x1f}\r");
            Running = false;
            return;
        }
        int a4 = L9Pointers[(1 + code) & 0x1f];   // C: L9Pointers[1+code&0x1f]
        int min, max;
        if (a4 >= 0 && a4 < ListAreaSize) { min = 0; max = ListAreaSize; }
        else { min = startdata; max = startdata + fileSize; }

        if (code >= 0xe0)   // listvv
        {
            a4 += vartable[getvar()];
            var val = vartable[getvar()];
            if (a4 >= min && a4 < max) M[a4] = (byte)val;
        }
        else if (code >= 0xc0)   // listv1c
        {
            a4 += M[codeptr++];
            int var = getvar();
            vartable[var] = a4 >= min && a4 < max ? M[a4] : (ushort)0;
        }
        else if (code >= 0xa0)   // listv1v
        {
            a4 += vartable[getvar()];
            int var = getvar();
            vartable[var] = a4 >= min && a4 < max ? M[a4] : (ushort)0;
        }
        else
        {
            a4 += M[codeptr++];
            var val = vartable[getvar()];
            if (a4 >= min && a4 < max) M[a4] = (byte)val;
        }
    }

    void executeinstruction()
    {
        if ((code & 0x80) != 0) { listhandler(); return; }
        switch (code & 0x1f)
        {
            case 0: Goto(); break;
            case 1: intgosub(); break;
            case 2: intreturn(); break;
            case 3: printnumber(); break;
            case 4: messagev(); break;
            case 5: messagec(); break;
            case 6: function(); break;
            case 7: input(); break;
            case 8: varcon(); break;
            case 9: varvar(); break;
            case 10: _add(); break;
            case 11: _sub(); break;
            case 14: jump(); break;
            case 15: Exit(); break;
            case 16: IfVT((a, b) => a == b); break;
            case 17: IfVT((a, b) => a != b); break;
            case 18: IfVT((a, b) => a < b); break;
            case 19: IfVT((a, b) => a > b); break;
            case 20: _screen(); break;
            case 21: cleartg(); break;
            case 22: show_picture(vartable[getvar()]); break;
            case 23: getnextobject(); break;
            case 24: IfCT((a, b) => a == b); break;
            case 25: IfCT((a, b) => a != b); break;
            case 26: IfCT((a, b) => a < b); break;
            case 27: IfCT((a, b) => a > b); break;
            case 28: printinput(); break;
            default: ilins(code & 0x1f); break;   // 12, 13, 29-31
        }
    }

    /// <summary>StopGame: RunGame returns false from now on.</summary>
    public void StopGame() => Running = false;

    /// <summary>Runs one A-code instruction; false when the game has stopped.</summary>
    public bool RunGame()
    {
        try
        {
            code = M[codeptr++];
            executeinstruction();
        }
        catch (IndexOutOfRangeException e)
        {
            error("\rLevel 9 interpreter error: access outside the game data\r");
            if (Environment.GetEnvironmentVariable("SKALD_L9_DEBUG") == "1") error(e.StackTrace?.Replace('\n', '\r') + "\r");
            Running = false;
        }
        return Running;
    }

    /// <summary>RestoreGame: restores a position file directly (e.g. from the command line).</summary>
    public void RestoreGame(byte[] data)
    {
        if (data.Length == V1FileSize)
        {
            printstring("\rGame restored.\r");
            LoadV1File(data);
        }
        else if (CheckFile(data))
        {
            printstring("\rGame restored.\r");
            LoadWorkspace(data, full: true);
        }
        else printstring("\rSorry, unrecognised format. Unable to restore\r");
    }
}
