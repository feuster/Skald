using System.Text;
using Skald.Tads;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

public class T3ImageTests
{
    readonly ITestOutputHelper _out;
    public T3ImageTests(ITestOutputHelper output) => _out = output;

    static byte[] U2(int v) => [(byte)v, (byte)(v >> 8)];
    static byte[] U4(uint v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)];

    static byte[] Block(string type, byte[] data, bool mandatory = true) =>
        [.. Encoding.ASCII.GetBytes(type), .. U4((uint)data.Length), .. U2(mandatory ? 1 : 0), .. data];

    static byte[] Header()
    {
        var h = new byte[T3Image.SignatureSize];
        "T3-image\r\n\x1a"u8.CopyTo(h);
        h[11] = 2;
        Encoding.ASCII.GetBytes("Sun Aug 01 17:05:20 1999").CopyTo(h, 45);
        return h;
    }

    static byte[] Image(params byte[][] blocks) => [.. Header(), .. blocks.SelectMany(b => b), .. Block("EOF ", [])];

    static byte[] Entp(uint code) => Block("ENTP", [.. U4(code), .. U2(10), .. U2(10), .. U2(6), .. U2(0), .. U2(0), .. U2(0), .. U2(4)]);
    static byte[] Mcld() => Block("MCLD", [.. U2(1), .. U2(2 + 1 + 11 + 4 + 4), 11, .. "tads-object"u8, .. U2(2), .. U2(2), .. U2(7), .. U2(9)]);
    static byte[] Fnsd() => Block("FNSD", [.. U2(2), 4, .. "t3vm"u8, 7, .. "tads-io"u8]);
    static byte[] Pool(int id, int pages, int size) => Block("CPDF", [.. U2(id), .. U4((uint)pages), .. U4((uint)size)]);
    static byte[] Page(int id, int index, byte mask, byte[] plain) =>
        Block("CPPG", [.. U2(id), .. U4((uint)index), mask, .. plain.Select(b => (byte)(b ^ mask))]);

    static T3Image LoadOk(byte[] data)
    {
        var r = T3Image.Load(data);
        Assert.True(r.IsOk, r.Error);
        return r.Value!;
    }

    [Fact]
    public void Load_MinimalImage_ParsesAllExecutionBlocks()
    {
        var img = LoadOk(Image(
            Entp(3), Mcld(), Fnsd(),
            Pool(1, 2, 4), Page(1, 1, 0x5A, [9, 8]), Page(1, 0, 0, [1, 2, 3, 4]),
            Pool(2, 1, 8), Page(2, 0, 0xFF, "Hi"u8.ToArray()),
            Block("OBJS", [.. U2(1), .. U2(0), .. U2(2), .. U4(42), .. U2(3), 7, 7, 7]),
            Block("SYMD", [.. U2(1), 5, .. U4(42), 7, .. "mainObj"u8]),
            Block("SINI", [.. U4(12), .. U4(100), .. U4(1), .. U4(42), .. U2(9)]),
            Block("SRCF", [1, 2, 3], mandatory: false)));

        Assert.Equal(2, img.FormatVersion);
        Assert.Equal("Sun Aug 01 17:05:20 1999", img.Timestamp);
        Assert.Equal(3u, img.Entry.CodeOffset);
        Assert.Equal(10, img.Entry.MethodHeaderSize);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 9, 8, 0, 0 }, img.CodePool);
        Assert.Equal((byte)'H', img.ConstPool[0]);
        Assert.Equal((byte)'i', img.ConstPool[1]);
        Assert.Equal("tads-object", Assert.Single(img.Metaclasses).Name);
        Assert.Equal(new ushort[] { 7, 9 }, img.Metaclasses[0].PropertyIds);
        Assert.Equal(new[] { "t3vm", "tads-io" }, img.FunctionSets);
        var obj = Assert.Single(img.Objects);
        Assert.Equal(42u, obj.Id);
        Assert.True(obj.Transient);
        Assert.Equal(new byte[] { 7, 7, 7 }, obj.Data);
        Assert.Equal(new T3Value(5, 42), img.Symbols["mainObj"]);
        Assert.Equal(100u, img.StaticCodeOffset);
        Assert.Equal((42u, (ushort)9), Assert.Single(img.StaticInitializers));
    }

    [Fact]
    public void Load_Resources_NamesAreUnmasked()
    {
        byte[] name = "pic.png"u8.ToArray().Select(b => (byte)(b ^ 0xFF)).ToArray();
        int toc = 2 + 9 + name.Length;
        var img = LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 1), Page(1, 0, 0, [0]),
            Block("MRES", [.. U2(1), .. U4((uint)toc), .. U4(3), (byte)name.Length, .. name, 0xAA, 0xBB, 0xCC])));
        Assert.Equal(new byte[] { 0xAA, 0xBB, 0xCC }, img.Resources["PIC.PNG"].ToArray());
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("version")]
    [InlineData("truncated")]
    [InlineData("unknownMandatory")]
    [InlineData("noEntp")]
    [InlineData("pageBeforeDef")]
    [InlineData("entryOutsideCode")]
    [InlineData("objectOverrun")]
    public void Load_MalformedImage_FailsWithoutThrowing(string kind)
    {
        byte[] good = Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 4), Page(1, 0, 0, [1]));
        byte[] bad = kind switch
        {
            "signature" => [.. good.Select((b, i) => i == 0 ? (byte)'X' : b)],
            "version" => [.. good.Select((b, i) => i == 11 ? (byte)3 : b)],
            "truncated" => good[..^5],
            "unknownMandatory" => Image(Block("XXXX", [1]), Entp(0), Mcld(), Fnsd()),
            "noEntp" => Image(Mcld(), Fnsd()),
            "pageBeforeDef" => Image(Entp(0), Mcld(), Fnsd(), Page(1, 0, 0, [1])),
            "entryOutsideCode" => Image(Entp(4), Mcld(), Fnsd(), Pool(1, 1, 4), Page(1, 0, 0, [1])),
            "objectOverrun" => Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 4), Page(1, 0, 0, [1]),
                Block("OBJS", [.. U2(1), .. U2(0), .. U2(0), .. U4(1), .. U2(50), 1])),
            _ => throw new ArgumentException(kind),
        };
        var r = T3Image.Load(bad);
        Assert.False(r.IsOk);
        _out.WriteLine($"{kind}: {r.Error}");
    }

    [Fact]
    public void Load_UnknownOptionalBlock_IsIgnored() =>
        LoadOk(Image(Block("XXXX", [1, 2], mandatory: false), Entp(0), Mcld(), Fnsd(), Pool(1, 1, 1), Page(1, 0, 0, [0])));

    internal static string? GameFile(string name)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "GAME", "TADS", name);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    [Theory]
    [InlineData("space.t3")]
    [InlineData("Get-Corn.t3")]
    [InlineData("Return to Ditch Day/ditch3.t3")]
    public void Load_RealGame_ParsesAndHasCoreDependencies(string game)
    {
        if (GameFile(game) is not { } path) { _out.WriteLine("SKIP"); return; }
        var r = T3Image.Load(path);
        Assert.True(r.IsOk, r.Error);
        var img = r.Value!;
        _out.WriteLine($"v{img.FormatVersion} {img.Timestamp} entry={img.Entry.CodeOffset} code={img.CodePool.Length} const={img.ConstPool.Length}");
        _out.WriteLine("metaclasses: " + string.Join(", ", img.Metaclasses.Select(m => m.Name)));
        _out.WriteLine("function sets: " + string.Join(", ", img.FunctionSets));
        _out.WriteLine($"objects={img.Objects.Count} symbols={img.Symbols.Count} sini={img.StaticInitializers.Count} resources={img.Resources.Count}");
        Assert.Contains(img.Metaclasses, m => m.Name.StartsWith("tads-object", StringComparison.Ordinal));
        Assert.Contains(img.FunctionSets, f => f.StartsWith("t3vm", StringComparison.Ordinal));
        Assert.NotEmpty(img.Objects);
        Assert.All(img.Objects, o => Assert.InRange(o.MetaclassIndex, 0, img.Metaclasses.Count - 1));
    }

    [Fact]
    public void Vm_RunsEntryPoint_AddsAndPrintsThroughIntrinsic()
    {
        // _main(args): PUSHINT8 2, PUSHINT8 3, ADD, BUILTIN_B argc=1 tadsSay (set 1 = tads-io), RETNIL
        byte[] code = [1, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0), 0x03, 2, 0x03, 3, 0x22, 0xB2, 1, 0, 0x51];
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code))));
        var text = new StringBuilder();
        vm.Output = s => text.Append(s);
        vm.Run(["test.t3"]);
        Assert.Equal("5", text.ToString());
    }

    [Fact]
    public void Vm_NamedArguments_AreFoundByCalleeAndDroppedAfterCall()
    {
        // _main(args): f(7, x: 42) -> NamedArgTab [x], print result; then print the stack top left over (must be the 9 pushed before)
        const int F = 40;
        byte[] main = [1, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0),
            0x03, 9,                                  // marker below the call
            0x03, 42, 0x03, 7,                        // named x = 42, then positional 7
            0x58, 1, .. U4(F),                        // CALL f, argc 1
            0x57, .. U2(7), .. U2(1), .. U2(4), .. U2(5), (byte)'x',   // NamedArgTab: 1 name, offsets 4..5
            0x8B, 0xB2, 1, 0,                         // GETR0, tadsSay
            0xB2, 1, 0,                               // tadsSay(marker): the named value must be gone
            0x51];
        // f(a): t3GetNamedArg('x') + t3GetNamedArg('y', 1)
        byte[] f = [1, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0),
            0x0C, .. U2(1), (byte)'x', 0xB1, 1, 10, 0x8B,
            0x03, 1, 0x0C, .. U2(1), (byte)'y', 0xB1, 2, 10, 0x8B,
            0x22, 0x50];
        Assert.Equal(F, main.Length);
        byte[] code = [.. main, .. f];
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code))));
        var text = new StringBuilder();
        vm.Output = s => text.Append(s + "|");
        vm.Run(["test.t3"]);
        Assert.Equal("43|9|", text.ToString());
    }

    [Fact]
    public void Vm_StackTrace_BuildsT3StackInfoForActiveFunction()
    {
        // _main: f(7, 8); obj2.result = R0.  f(a, b): return t3GetStackTrace(1).  T3StackInfo.construct(6 args): self.p100.. = args
        byte[] hdr(int p) => [(byte)p, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0)];
        const int F = 29, Ctor = F + 16;
        byte[] main = [.. hdr(1), 0x03, 8, 0x03, 7, 0x58, 2, .. U4(F), 0x8B, 0xE8, .. U4(2), .. U2(60), 0x51];
        byte[] f = [.. hdr(2), 0x02, 0xB1, 1, 9, 0x8B, 0x50];
        byte[] ctor = [.. hdr(6), .. Enumerable.Range(0, 6).SelectMany(i => new byte[] { 0x82, (byte)i, 0xE7, (byte)(100 + i), 0 }), 0x51];
        Assert.Equal(F, main.Length);
        Assert.Equal(Ctor, F + f.Length);
        byte[] code = [.. main, .. f, .. ctor];
        byte[] cls = [.. U2(0), .. U2(1), .. U2(1), .. U2(50), 11, .. U4(Ctor)];   // class with Constructor (prop 50) = code
        byte[] holder = [.. U2(0), .. U2(0), .. U2(0)];
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code),
            Block("OBJS", [.. U2(2), .. U2(0), .. U2(0), .. U4(1), .. U2(cls.Length), .. cls, .. U4(2), .. U2(holder.Length), .. holder]),
            Block("SYMD", [.. U2(2), 5, .. U4(1), 11, .. "T3StackInfo"u8, 6, .. U4(50), 11, .. "Constructor"u8]))));
        vm.Run(["test.t3"]);
        var result = ((T3TadsObj)vm.Get(Val.Obj(2))!).Props[60];
        var info = Assert.IsType<T3TadsObj>(vm.Get(result));
        Assert.Equal(new Val(T3Type.FuncPtr, F), info.Props[100]);   // function, no object/property/self
        Assert.Equal(Val.Nil, info.Props[101]);
        Assert.Equal(Val.Nil, info.Props[103]);
        Assert.Equal([Val.Int(7), Val.Int(8)], vm.Lst(info.Props[104]));
    }

    [Theory]
    [InlineData(true, true)]     // caught: handler stores the RuntimeError in obj2.p60
    [InlineData(true, false)]    // RuntimeError exported, no handler: stays fatal
    [InlineData(false, true)]    // no RuntimeError export: nothing can catch it
    public void Vm_RuntimeError_DivisionByZeroIsCatchable(bool exportRuntimeError, bool withHandler)
    {
        // _main: try { 1 / 0; } catch (RuntimeError e) { obj2.p60 = e; }
        byte[] code = [1, 0, .. U2(0), .. U2(8), .. U2(withHandler ? 23 : 0), .. U2(0),
            0x03, 1, 0x01, 0x2A, 0x51,                // @10: PUSHINT8 1, PUSH_0, DIV, RETNIL
            0xE8, .. U4(2), .. U2(60), 0x51,          // @15: handler: SETPROP obj2.p60 = exception, RETNIL
            .. U2(1), .. U2(10), .. U2(14), .. U4(1), .. U2(15)];   // @23: exception table, class = obj 1
        byte[] cls = [.. U2(0), .. U2(0), .. U2(1)];
        byte[] holder = [.. U2(0), .. U2(0), .. U2(0)];
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code),
            Block("OBJS", [.. U2(2), .. U2(0), .. U2(0), .. U4(1), .. U2(cls.Length), .. cls, .. U4(2), .. U2(holder.Length), .. holder]),
            exportRuntimeError ? Block("SYMD", [.. U2(2), 5, .. U4(1), 12, .. "RuntimeError"u8, 6, .. U4(70), 16, .. "exceptionMessage"u8])
                               : Block("SYMD", [.. U2(0)]))));
        if (!exportRuntimeError || !withHandler)
        {
            var ex = Assert.Throws<T3FatalException>(() => vm.Run(["test.t3"]));
            Assert.Equal(2008, ex.ErrNo);
            return;
        }
        vm.Run(["test.t3"]);
        var err = Assert.IsType<T3TadsObj>(vm.Get(((T3TadsObj)vm.Get(Val.Obj(2))!).Props[60]));
        Assert.Equal(new[] { 1 }, err.Supers);
        Assert.Equal("division by zero", vm.Str(err.Props[70]));
    }

    [Fact]
    public void Banners_StatusLineGridAndLayout()
    {
        var vm = EmptyVm();
        vm.ScreenSize = (30, 10);
        Val Io(int ix, params Val[] a) => vm.CallBuiltin("tads-io", ix, a);
        string Row(T3Cell[,] g, int r) => new([.. Enumerable.Range(0, g.GetLength(1)).Select(c => g[r, c].Ch)]);
        Assert.Equal(Val.Int(1), Io(10, Val.Int(33)));   // systemInfo(SysInfoBanners)

        // adv3 status line: text banner on top, advisory size, then size to contents
        var status = Io(19, Val.Nil, Val.Int(1), Val.Nil, Val.Int(1), Val.Int(0), Val.Nil, Val.Nil, Val.Int(0x21));
        Io(29, status, Val.Int(1), Val.Int(2), Val.True);                                       // bannerSetSize, advisory: ignored
        Io(22, status, vm.NewStr("<body bgcolor=statusbg text=statustext><b>Old  Library</b><tab align=right>0/"), vm.NewStr("3\n"));
        Io(24, status);                                                                          // bannerSizeToContents
        var (top, g) = vm.ComposeBanners();
        Assert.Equal(1, top);
        Assert.Equal("Old Library               0/3 ", Row(g, 0));                                 // spaces collapse, right part right-aligned
        Assert.Equal((T3Vm.ColorStatusText, T3Vm.ColorStatusBg, true), (g[0, 0].Fg, g[0, 0].Bg, g[0, 0].Bold));
        Assert.Equal(T3Vm.ColorStatusBg, g[0, 29].Bg);                                         // the screen colour fills the row

        // text grid below it: 25 % of the 9 rows left = 2 rows, cursor positioning and colours
        var grid = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(2), Val.Int(0), Val.Int(25), Val.Int(1), Val.Int(0));
        Io(26, grid, Val.Int(0xFF0000), Val.Int(T3Vm.ColorTransparent));                       // bannerSetTextColor red on transparent
        Io(25, grid, Val.Int(2), Val.Int(3));                                                   // bannerGoTo row 2, column 3 (1-based)
        Io(22, grid, vm.NewStr("<b>x"));                                                        // grid banners take text literally
        Io(27, grid, Val.Int(0x000080));                                                        // bannerSetScreenColor navy
        (top, g) = vm.ComposeBanners();
        Assert.Equal(3, top);
        Assert.Equal("  <b>x", Row(g, 2).TrimEnd());
        Assert.Equal((0xFF0000, 0x000080), (g[2, 2].Fg, g[2, 2].Bg));                           // transparent = the screen colour
        Assert.Equal([Val.Int(0), Val.Int(0), Val.Int(2), Val.Int(30), Val.Int(2), Val.Int(30)], vm.Lst(Io(28, grid)));   // bannerGetInfo

        // a left banner of the main window is not visible above it; a top banner inside it splits off its rows
        var left = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(1), Val.Int(2), Val.Int(5), Val.Int(2), Val.Int(0));
        Assert.Equal(3, vm.ComposeBanners().MainTop);
        Assert.Equal([Val.Int(2), Val.Int(0), Val.Int(7), Val.Int(5), Val.Int(7), Val.Int(5)], vm.Lst(Io(28, left)));
        Io(20, grid);                                                                           // bannerDelete
        Assert.Equal(1, vm.ComposeBanners().MainTop);
        Io(21, status);                                                                         // bannerClear
        Assert.Equal("", Row(vm.ComposeBanners().Cells, 0).Trim());
    }

    [Theory]
    [InlineData("a<b & c>d", 0, "a&lt;b &amp; c&gt;d")]
    [InlineData("a  b\nc\td", 0, "a  b\nc\td")]
    [InlineData("a  b\nc\td", 7, "a &nbsp;b<br>c<tab>d")]
    public void String_Htmlify(string s, int flags, string expected) => Assert.Equal(expected, T3Vm.Htmlify(s, flags));

    [Theory]
    [InlineData("Hello  <b>world</b>&amp;more ", "Hello  world&more")]   // like the reference: spaces kept, a trailing one dropped
    [InlineData("one<br>two<p>three", "one\ntwo\n\nthree")]
    [InlineData("<q>a <q>b</q></q>", "\"a 'b'\"")]
    [InlineData("\u000Fhello \u000EWORLD", "Hello wORLD")]
    [InlineData("x&#65;&nbsp;y", "xA y")]
    public void String_SpecialsToText(string s, string expected) => Assert.Equal(expected, T3Vm.SpecialsToText(s));

    [Theory]
    [InlineData("a\nb\u000Bc", "a<br>b<br><br>c")]                     // \n and \b become <br>
    [InlineData("<q>hi</q> <b>x</b>&amp;", "&ldquo;hi&rdquo; <b>x</b>&amp;")]   // tags and entities stay, <q> becomes entities
    [InlineData("a\u0015\u0015b", "a&nbsp; b")]                        // two quoted spaces don't combine
    [InlineData("<br height=0>x\tyy", "x&nbsp; yy")]                   // tab: &nbsp;s then a breakable space (reference formula)
    public void String_SpecialsToHtml(string s, string expected)
    {
        int flags = 0; var tag = "";
        Assert.Equal(expected, T3Vm.SpecialsTo(s, true, ref flags, ref tag));
    }

    [Fact]
    public void RandString_TemplatesLikeTheWebUiSessionKey()
    {
        const string tpl = "xxxxxxxx%-xxxx%-XX%-dd%-a%%A%-z.b";
        var rx = new System.Text.RegularExpressions.Regex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9A-F]{2}-[0-9]{2}-[a-z]%[A-Z]-[0-9a-zA-Z][ -~][\s\S]$");
        var a = T3Vm.RandString(tpl, null);
        Assert.Matches(rx, a);
        Assert.NotEqual(a, T3Vm.RandString(tpl, null));                                  // OS randomness: keys differ per run
        Assert.Equal(T3Vm.RandString(tpl, new Random(5)), T3Vm.RandString(tpl, new Random(5)));   // fixed seed: reproducible
    }

    [Fact]
    public void Net_QueryFormCookieAndContentTypeHelpers()
    {
        var (path, ps) = T3Vm.ParseQuery("/webui/inputLine?window=%2Fmain&txt=look+around&flag");
        Assert.Equal("/webui/inputLine", path);
        Assert.Equal([("window", "/main"), ("txt", "look around"), ("flag", "")], ps);
        Assert.Equal("/a b", T3Vm.ParseQuery("/a%20b").Path);

        Assert.Equal([("a", "1"), ("b", "x y")], T3Vm.ParseFormBody("application/x-www-form-urlencoded", "a=1&b=x+y"u8.ToArray()));
        var multi = "--B\r\nContent-Disposition: form-data; name=\"f\"\r\n\r\nhello\r\n--B\r\nContent-Disposition: form-data; name=\"g\"\r\n\r\nworld\r\n--B--\r\n";
        Assert.Equal([("f", "hello"), ("g", "world")], T3Vm.ParseFormBody("multipart/form-data; boundary=\"B\"", Encoding.UTF8.GetBytes(multi)));
        Assert.Null(T3Vm.ParseFormBody("application/json", "{}"u8.ToArray()));
        Assert.Null(T3Vm.ParseFormBody(null, []));

        var r = new T3HttpReqObj();
        r.Headers.Add(("Cookie", "TADS_session=abc; TADS_client=7"));
        r.Headers.Add(("cookie", "flag"));
        Assert.Equal([("TADS_session", "abc"), ("TADS_client", "7"), ("flag", "")], T3Vm.Cookies(r));

        Assert.Equal("text/html", T3Vm.TextType("  <!-- note --> <!DOCTYPE HTML PUBLIC x>"));
        Assert.Equal("text/html", T3Vm.TextType("<HTML>"));
        Assert.Equal("text/xml", T3Vm.TextType("<?xml version='1.0'?>"));
        Assert.Equal("text/plain", T3Vm.TextType("<!--x-->hello"));
        Assert.Equal("image/png", T3Vm.Sniff([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]));
        Assert.Equal("image/gif", T3Vm.Sniff("GIF89a......"u8.ToArray()));
        Assert.Equal("application/octet-stream", T3Vm.Sniff([1, 2, 3]));

        r.SetCookies.Add("TADS_client=7; path=/");
        var reply = Encoding.UTF8.GetString(T3Vm.Response("200 OK", "text/plain", "hi"u8.ToArray(), ["X-Test: 1"], r));
        Assert.Equal("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 2\r\nConnection: close\r\nX-Test: 1\r\nSet-Cookie: TADS_client=7; path=/\r\n\r\nhi", reply);
    }

    /// <summary>VM without a game, for calling the tads-net parts directly.</summary>
    static T3Vm BareVm()
    {
        byte[] code = [1, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0), 0x51];   // _main: RETNIL
        return new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code))));
    }

    /// <summary>HTTPRequest method <paramref name="ix"/> with arguments on the VM stack (first argument on top).</summary>
    static Val ReqCall(T3Vm vm, T3HttpReqObj r, int ix, params Val[] args)
    {
        for (var i = args.Length - 1; i >= 0; i--) vm.Push(args[i]);
        var v = vm.RequestMethod(ix, r, args.Length) ?? throw new InvalidOperationException($"method {ix}");
        foreach (var _ in args) vm.Pop();
        return v;
    }

    static async Task<string> RawHttp(int port, string request)
    {
        using var c = new System.Net.Sockets.TcpClient();
        await c.ConnectAsync(System.Net.IPAddress.Loopback, port);
        var s = c.GetStream();
        await s.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var rd = new StreamReader(s, Encoding.UTF8);
        return await rd.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(10));   // the server closes after its reply
    }

    [Fact]
    public async Task Net_HttpServer_RequestMethodsRepliesAndEvents()
    {
        var vm = BareVm();
        var srv = vm.NewHttpServer([vm.NewStr("myhost"), Val.Nil, Val.Int(10)]);
        var s = Assert.IsType<T3HttpServerObj>(vm.Get(srv));
        Assert.Equal("myhost", vm.Str(vm.ServerMethod(1, s)!.Value));
        Assert.Equal("127.0.0.1", vm.Str(vm.ServerMethod(2, s)!.Value));
        Assert.Equal(s.Port, vm.ServerMethod(3, s)!.Value.N);

        // nothing pending: timeout event [2]; the host gone: UI-closed event [4] (no game: events come as plain lists)
        Assert.Equal(2, vm.Seq(vm.GetNetEvent(50))![0].N);
        vm.NetClosed = () => true;
        Assert.Equal(4, vm.Seq(vm.GetNetEvent(5000))![0].N);
        vm.NetClosed = null;

        // POST with query, cookies and a form body
        var reply = RawHttp(s.Port, "POST /webui/inputLine?window=main&x=1 HTTP/1.1\r\nHost: h\r\nCookie: TADS_session=k1; c2=v2\r\n"
            + "Content-Type: application/x-www-form-urlencoded\r\nContent-Length: 8\r\n\r\ntxt=look");
        var ev = vm.Seq(vm.GetNetEvent(10000))!;
        Assert.Equal(1, ev[0].N);
        var r = Assert.IsType<T3HttpReqObj>(vm.Get(ev[1]));
        Assert.Equal("POST", vm.Str(ReqCall(vm, r, 1)));
        Assert.Equal("/webui/inputLine?window=main&x=1", vm.Str(ReqCall(vm, r, 2)));
        var q = Assert.IsType<T3TableObj>(vm.Get(ReqCall(vm, r, 3)));
        Assert.Equal("/webui/inputLine", vm.Str(q.Map[Val.Int(1)].Val));
        Assert.Equal("main", vm.Str(q.Map["window"].Val));
        Assert.Equal("1", vm.Str(ReqCall(vm, r, 4, vm.NewStr("x"))));
        Assert.Equal(Val.Nil, ReqCall(vm, r, 4, vm.NewStr("nope")));
        var h = Assert.IsType<T3TableObj>(vm.Get(ReqCall(vm, r, 5)));
        Assert.StartsWith("POST /webui/inputLine", vm.Str(h.Map[Val.Int(1)].Val));
        Assert.Equal("8", vm.Str(h.Map["content-length"].Val));
        Assert.Equal("v2", vm.Str(ReqCall(vm, r, 6, vm.NewStr("c2"))));
        Assert.Equal(2, Assert.IsType<T3TableObj>(vm.Get(ReqCall(vm, r, 7))).Map.Count);
        Assert.Equal("look", vm.Str(Assert.IsType<T3TableObj>(vm.Get(ReqCall(vm, r, 8))).Map["txt"].Val));
        Assert.IsType<T3FileObj>(vm.Get(ReqCall(vm, r, 9)));
        Assert.Equal("127.0.0.1", vm.Str(vm.Seq(ReqCall(vm, r, 10))![0]));
        ReqCall(vm, r, 11, vm.NewStr("TADS_client"), vm.NewStr("7"));
        ReqCall(vm, r, 12, vm.NewStr("<html>ok"), Val.Nil, Val.Int(201));
        var text = await reply;
        Assert.StartsWith("HTTP/1.1 201 Created\r\n", text);
        Assert.Contains("Content-Type: text/html; charset=utf-8\r\n", text);
        Assert.Contains("Set-Cookie: TADS_client=7\r\n", text);
        Assert.EndsWith("\r\n\r\n<html>ok", text);

        // chunked reply
        reply = RawHttp(s.Port, "GET /log HTTP/1.1\r\nHost: h\r\n\r\n");
        r = Assert.IsType<T3HttpReqObj>(vm.Get(vm.Seq(vm.GetNetEvent(10000))![1]));
        Assert.Equal(Val.Nil, ReqCall(vm, r, 9));   // no body
        ReqCall(vm, r, 13, vm.NewStr("text/plain"));
        ReqCall(vm, r, 14, vm.NewStr("ab"));
        ReqCall(vm, r, 15);
        text = await reply;
        Assert.Contains("Transfer-Encoding: chunked\r\n", text);
        Assert.EndsWith("\r\n\r\n2\r\nab\r\n0\r\n\r\n", text);

        // larger than maxUploadSize (10): answered 413 by the server itself, never queued
        text = await RawHttp(s.Port, "POST /up HTTP/1.1\r\nContent-Length: 100\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 413 ", text);
        Assert.Equal(2, vm.Seq(vm.GetNetEvent(50))![0].N);

        // program over: the port is free again
        vm.StopNet();
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, s.Port);
        probe.Start();
    }

    [Fact]
    public void String_SpecialsTo_StateCarriesAcrossCalls()
    {
        int flags = 0; var tag = "";
        // a tag and a pending space split over two calls convert like one string
        var a = T3Vm.SpecialsTo("one <b", true, ref flags, ref tag);
        var b = T3Vm.SpecialsTo(">two</b>", true, ref flags, ref tag);
        Assert.Equal("one <b>two</b>", a + b);
    }

    [Fact]
    public void CharacterSet_MethodsAndUseInByteArrayAndString()
    {
        var vm = EmptyVm();
        Val? M(Val cs, int ix, params Val[] a) => vm.CallIntrinsic("character-set", ix, cs, a);
        var latin1 = vm.NewObj(new T3CharsetObj("latin1"));
        Assert.Equal("latin1", vm.Str(M(latin1, 0)!.Value));                        // getName
        Assert.Equal(Val.True, M(latin1, 1));                                        // isMappingKnown
        Assert.Equal(Val.True, M(latin1, 2, vm.NewStr("café")));                // isMappable
        Assert.Equal(Val.Nil, M(latin1, 2, vm.NewStr("€")));                    // the euro sign is not in Latin-1
        Assert.Equal(Val.Nil, M(latin1, 3, Val.Int(0x20AC)));                        // isRoundTripMappable, character code
        var unknown = vm.NewObj(new T3CharsetObj("klingon"));
        Assert.Equal(Val.Nil, M(unknown, 1));
        Assert.Equal(Val.Nil, M(unknown, 2, vm.NewStr("a")));

        var utf8 = vm.NewObj(new T3CharsetObj("utf-8"));
        var bytes = vm.NewByteArray([vm.NewStr("é"), utf8]);
        Assert.Equal(new byte[] { 0xC3, 0xA9 }, bytes.B);
        Assert.Equal("é", vm.Str(vm.CallIntrinsic("bytearray", 4, vm.NewObj(bytes), [utf8])!.Value));   // mapToString
        var cp = vm.CallIntrinsic("string", 9, vm.NewStr("€"), [vm.NewStr("windows-1252")])!.Value;      // String.mapToByteArray
        Assert.Equal(new byte[] { 0x80 }, Assert.IsType<T3ByteObj>(vm.Get(cp)).B);
        // an unknown character set raises CharacterSet.UnknownCharSetException, which this image does not export
        Assert.Contains("UnknownCharSetException", Assert.Throws<T3FatalException>(() => vm.NewByteArray([vm.NewStr("a"), unknown])).Message);
    }

    [Fact]
    public void Vm_OperatorOverloading_CallsObjectOperatorMethods()
    {
        byte[] hdr(int p) => [(byte)p, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0)];
        byte[] say = [0xB2, 1, 0];
        byte[] obj = [0x07, .. U4(1)];
        byte[] main = [.. hdr(1),
            .. obj, 0x03, 3, 0x24, .. say,                    // obj * 3
            .. obj, 0x20, .. say,                             // -obj
            .. obj, 0x03, 5, 0xBA, .. say,                    // obj[5]
            0x03, 7, .. obj, 0x03, 2, 0xE4, .. say,           // obj[2] = 7 (result: new container value)
            0x51];
        byte[] mul = [.. hdr(1), 0x82, 0, 0x03, 10, 0x24, 0x50];   // operator *(x): x * 10
        byte[] neg = [.. hdr(0), 0x03, 99, 0x50];                  // operator negate: 99
        byte[] idx = [.. hdr(1), 0x82, 0, 0x02, 0x22, 0x50];       // operator [](i): i + 1
        byte[] set = [.. hdr(2), 0x82, 1, 0x50];                   // operator []=(i, v): v
        int m = main.Length, n = m + mul.Length, x = n + neg.Length, s = x + idx.Length;
        byte[] code = [.. main, .. mul, .. neg, .. idx, .. set];
        byte[] o = [.. U2(0), .. U2(4), .. U2(0), .. U2(70), 11, .. U4((uint)m), .. U2(71), 11, .. U4((uint)n),
                    .. U2(72), 11, .. U4((uint)x), .. U2(73), 11, .. U4((uint)s)];
        byte[] Sym(string name, int prop) => [6, .. U4((uint)prop), (byte)name.Length, .. Encoding.ASCII.GetBytes(name)];
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, code.Length), Page(1, 0, 0, code),
            Block("OBJS", [.. U2(1), .. U2(0), .. U2(0), .. U4(1), .. U2(o.Length), .. o]),
            Block("SYMD", [.. U2(4), .. Sym("operator *", 70), .. Sym("operator negate", 71), .. Sym("operator []", 72), .. Sym("operator []=", 73)]))));
        var text = new StringBuilder();
        vm.Output = t => text.Append(t + "|");
        vm.Run(["test.t3"]);
        Assert.Equal("30|99|6|7|", text.ToString());
    }

    [Fact]
    public void Vm_TadsObject_CreateInstanceOf_GetMethod_SetMethod()
    {
        // Objects: 1 = class A (Constructor 50 stores its argument in p80; method p60 returns 11), 2 = class B, 3 = result holder,
        // 4 = IntrinsicClass TadsObject (props 200..207 = method index 0..7).
        byte[] hdr(int p) => [(byte)p, 0, .. U2(0), .. U2(8), .. U2(0), .. U2(0)];
        byte[] main(int mA) => [.. hdr(1),
            0x07, .. U4(2), 0x06, .. U4(0), 0x67, 2, .. U4(4), .. U2(203), 0x8B, 0xE8, .. U4(3), .. U2(70),   // createInstanceOf([A, 5], B)
            0x0A, .. U2(60), 0x67, 1, .. U4(1), .. U2(206), 0x8B, 0xE8, .. U4(3), .. U2(71),                     // A.getMethod(&p60)
            0x0B, .. U4((uint)mA), 0x0A, .. U2(62), 0x67, 2, .. U4(2), .. U2(207),                               // B.setMethod(&p62, mA)
            0x66, .. U4(2), .. U2(62), 0x8B, 0xE8, .. U4(3), .. U2(72),                                           // B.p62()
            0x51];
        byte[] ctor = [.. hdr(1), 0x82, 0, 0xE7, .. U2(80), 0x51];
        byte[] mAcode = [.. hdr(0), 0x03, 11, 0x50];
        int m = main(0).Length, c = m, a = c + ctor.Length;
        byte[] code = [.. main(a), .. ctor, .. mAcode];
        byte[] cnst = [.. U2(2), 5, .. U4(1), 7, .. U4(5)];   // list [A, 5]
        byte[] clsA = [.. U2(0), .. U2(2), .. U2(1), .. U2(50), 11, .. U4((uint)c), .. U2(60), 11, .. U4((uint)a)];
        byte[] clsB = [.. U2(0), .. U2(0), .. U2(1)];
        byte[] holder = [.. U2(0), .. U2(0), .. U2(0)];
        byte[] Obj(int id, byte[] d) => [.. U4((uint)id), .. U2(d.Length), .. d];
        byte[] Meta(string n, int[] props) => [.. U2(2 + 1 + n.Length + 4 + 2 * props.Length), (byte)n.Length, .. Encoding.ASCII.GetBytes(n),
            .. U2(props.Length), .. U2(2), .. props.SelectMany(p => U2(p))];
        var vm = new T3Vm(LoadOk(Image(Entp(0),
            Block("MCLD", [.. U2(2), .. Meta("tads-object", [.. Enumerable.Range(200, 8)]), .. Meta("intrinsic-class", [])]), Fnsd(),
            Pool(1, 1, code.Length), Page(1, 0, 0, code), Pool(2, 1, cnst.Length), Page(2, 0, 0, cnst),
            Block("OBJS", [.. U2(3), .. U2(0), .. U2(0), .. Obj(1, clsA), .. Obj(2, clsB), .. Obj(3, holder)]),
            Block("OBJS", [.. U2(1), .. U2(1), .. U2(0), .. Obj(4, [.. U2(8), .. U2(0), .. U4(0)])]),
            Block("SYMD", [.. U2(1), 6, .. U4(50), 11, .. "Constructor"u8]))));
        vm.Run(["test.t3"]);
        var res = ((T3TadsObj)vm.Get(Val.Obj(3))!).Props;
        var made = Assert.IsType<T3TadsObj>(vm.Get(res[70]));
        Assert.Equal(new[] { 1, 2 }, made.Supers);                                 // both superclasses, A dominant
        Assert.Equal(Val.Int(5), made.Props[80]);                           // only A's constructor ran (list argument)
        Assert.Equal(new Val(T3Type.FuncPtr, a), res[71]);                  // getMethod: function pointer, not called
        Assert.Equal(Val.Int(11), res[72]);                                 // setMethod: B.p62 now runs mA
    }

    /// <summary>Diagnostic: runs a real game until the first feature the VM does not support yet (shows the next work item).</summary>
    [Theory]
    [InlineData("space.t3")]
    [InlineData("Get-Corn.t3")]
    [InlineData("According to Cain/cain.t3")]
    [InlineData("Return to Ditch Day/ditch3.t3")]
    public void Vm_RealGame_RunsUntilUnsupported(string game)
    {
        if (GameFile(game) is not { } path) { _out.WriteLine("SKIP"); return; }
        var vm = new T3Vm(T3Image.Load(path).Value!);
        vm.FileDir = Directory.CreateTempSubdirectory("skald-t3").FullName;   // never write into GAME
        var text = new StringBuilder();
        vm.Output = s => { text.Append(s); if (Environment.GetEnvironmentVariable("TADS_RAW_LOG") is { } lg) File.AppendAllText(lg, s); };
        var lines = new Queue<string>((Environment.GetEnvironmentVariable("TADS_LINES") ?? "look").Split(','));
        vm.Input = () =>
        {
            text.Append("[input]");
            var l = lines.TryDequeue(out var x) ? x : null;
            if (Environment.GetEnvironmentVariable("TADS_RAW_LOG") is { } lg) File.AppendAllText(lg, $"\n[> {l}]\n");   // which command caused what
            return l;
        };
        try { vm.Run([path]); _out.WriteLine("program ended"); }
        catch (T3FatalException ex) { _out.WriteLine("stopped: " + ex.Message); }
        _out.WriteLine($"steps={vm.Steps} output={text.Length} chars: {text.ToString()[^Math.Min(1500, text.Length)..]}");
        Assert.True(vm.Steps > 0);
    }

    /// <summary>
    /// Diagnostic: plays a TADS game headless through TadsMachine. Env TADS_GAME = path below GAME/TADS, TADS_CMDS = file with one
    /// command per line ('#' = comment), TADS_KEYS = keys for single-key prompts, TADS_OUT = transcript ("[> cmd]" marks each input),
    /// TADS_TIMEOUT = seconds (default 120; MockIO answers "" forever once the commands run out).
    /// </summary>
    [Fact]
    public async Task TadsMachine_Dump()
    {
        if (Environment.GetEnvironmentVariable("TADS_GAME") is not { } game || GameFile(game) is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO { EchoInput = true };
        if (Environment.GetEnvironmentVariable("TADS_CMDS") is { } cmds)
            foreach (var l in File.ReadAllLines(cmds)) if (!l.StartsWith('#')) io.EnqueueLine(l.Trim());
        foreach (var c in Environment.GetEnvironmentVariable("TADS_KEYS") ?? "") io.EnqueueChar(c);
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName) { OnSavePrompt = _ => "dump", OnRestorePrompt = s => s.FirstOrDefault() };
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);
        var secs = int.TryParse(Environment.GetEnvironmentVariable("TADS_TIMEOUT"), out var t) ? t : 120;
        var ended = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(secs))) == run;
        var result = !ended ? "timeout (commands used up?)" : await run is { IsOk: true } ? "ended" : "error: " + (await run).Error;
        var dump = $"{result}\nstatus: {string.Join(" / ", io.StatusHistory.TakeLast(3))}\n\n{io.Output}";
        if (Environment.GetEnvironmentVariable("TADS_OUT") is { Length: > 0 } outFile) File.WriteAllText(outFile, dump);
        _out.WriteLine(dump[..Math.Min(2000, dump.Length)]);
    }

    /// <summary>Space Shooter draws everything in banners: the composed banner area must show text after a few key events.
    /// Env TADS_KEYS (keys separated by ',', "_" = timeout) and TADS_OUT (file) dump every frame for diagnosis.</summary>
    [Fact]
    public void Vm_SpaceShooter_DrawsInBanners()
    {
        if (GameFile("space.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var vm = new T3Vm(T3Image.Load(path).Value!) { ScreenSize = (80, 30) };
        vm.FileDir = Directory.CreateTempSubdirectory("skald-t3").FullName;
        var keys = new Queue<string>((Environment.GetEnvironmentVariable("TADS_KEYS") ?? " ,_,_,_,\n,_,_,_,[right],_,_, ,_,_")
            .Split(',').Select(k => k == "_" ? "" : k));
        var dump = new StringBuilder();
        string Frame()
        {
            var (top, cells) = vm.ComposeBanners();
            var sb = new StringBuilder();
            for (var r = 0; r < top; r++)
            {
                for (var c = 0; c < cells.GetLength(1); c++) sb.Append(cells[r, c].Ch);
                sb.AppendLine("|");
            }
            var colours = cells.Cast<T3Cell>().Select(c => $"{c.Fg:X}/{c.Bg:X}").Distinct();
            return $"--- main window from row {top}, colours {string.Join(" ", colours)}\n{sb}";
        }
        vm.Output = s => dump.Append(s);
        vm.ReadKey = _ => { dump.AppendLine(Frame()); return keys.TryDequeue(out var k) ? k : null; };
        vm.Input = () => null;
        try { vm.Run([path]); }
        catch (T3FatalException ex) { dump.AppendLine("stopped: " + ex.Message); }
        if (Environment.GetEnvironmentVariable("TADS_OUT") is { Length: > 0 } outFile) File.WriteAllText(outFile, dump.ToString());
        var text = dump.ToString();
        _out.WriteLine(text[^Math.Min(6000, text.Length)..]);
        Assert.DoesNotContain("stopped:", text);
        Assert.Contains(text.Split('\n'), l => l.TrimEnd('\r').EndsWith('|') && l.Contains("Space_Shooter"));   // the program's window title
    }

    [Theory]
    [InlineData("<alpha>+%>", "hello world", "hello")]
    [InlineData("<^digit|space>+", "12ab cd", "ab")]
    [InlineData("%(x%)", "a(x)b", "(x)")]
    [InlineData("[]-^]+", "a]^-b", "]^-")]
    [InlineData("<langle>b<rangle>", "a<b>c", "<b>")]
    [InlineData("<nocase>ABC", "xabcx", "abc")]
    [InlineData("([`'\"](.*)", "say 'hi", "'hi")]   // Contentment: the open group closes at the end, like the reference
    [InlineData("a)b", "xa)bab", "ab")]              // a ')' without an open group is ignored
    public void Rex_TranslatesTadsSyntax(string tads, string subject, string expected)
    {
        var ic = false;
        var net = T3Vm.TranslateRex(tads, ref ic);
        var m = System.Text.RegularExpressions.Regex.Match(subject, net,
            ic ? System.Text.RegularExpressions.RegexOptions.IgnoreCase : 0);
        Assert.Equal(expected, m.Value);
    }

    /// <summary>The Elysium Enigma (adv3 of 2007): anonymous functions get themselves as self (old protocol), parse tree objects run
    /// their constructor, String.htmlify. Before, the game stopped at the start and every command with a possibly missing object
    /// ("enter x", "show her x") gave "[Runtime error: property ... of Nil]". Expected texts are QTads's answers.</summary>
    [Fact]
    public async Task TadsMachine_Elysium_ParserCommandsLikeTheReference()
    {
        if (GameFile("The Elysium Enigma/Elysium.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO();
        foreach (var l in new[] { "enter xyzzy", "enter shuttle", "type hello", "show her the shuttle", "quit", "y" }) io.EnqueueLine(l);
        io.EnqueueChar(' ');   // "press any other key to start"
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName);
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60))) == run, "Elysium did not end:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
        Assert.True((await run).IsOk, (await run).Error);
        var text = io.Output;
        Assert.DoesNotContain("Runtime error", text);
        Assert.Contains("You see no xyzzy here.", text);
        Assert.Contains("You’re already in the shuttle.", text);
        Assert.Contains("What do you want to type that on?", text);
        Assert.Contains("The pilot glances at the shuttle", text);
    }

    /// <summary>WebUI game: tads-net HTTP server serves the start page and answers the browser UI's requests.</summary>
    [Fact]
    public async Task TadsMachine_ElysiumWebUI_ServesItsPagesOverHttp()
    {
        if (GameFile("The Elysium Enigma/ElysiumWebUI.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO();
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName);
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);
        var ui = await Task.WhenAny(io.WebUi.Task, run, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(ui == io.WebUi.Task, "no connectWebUI: " + (run.IsCompleted ? (await run).Error : "timeout") + "\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
        var (port, page) = await io.WebUi.Task;
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false, CookieContainer = new() }) { BaseAddress = new($"http://localhost:{port}"), Timeout = TimeSpan.FromSeconds(30) };
        var start = await http.GetAsync(page);
        var html = await start.Content.ReadAsStringAsync();
        _out.WriteLine($"{page} -> {(int)start.StatusCode} {start.Content.Headers.ContentType}\n{html[..Math.Min(800, html.Length)]}");
        Assert.Equal(200, (int)start.StatusCode);
        Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("text/html", start.Content.Headers.ContentType?.ToString());
        var css = await http.GetAsync("/webuires/tads.css");
        Assert.Equal(200, (int)css.StatusCode);

        // the player closes the UI (web client gone): the game gets "UI closed", ends, and its port is free again
        io.InputEnded = true;
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))) == run, "WebUI game did not end after the UI closed");
        Assert.True((await run).IsOk, (await run).Error);
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
        probe.Start();
    }

    [Theory]
    [InlineData("Get-Corn.t3", "screen reader")]
    [InlineData("According to Cain/cain.t3", "THE PROVOST")]
    [InlineData("Return to Ditch Day/ditch3.t3", "Thanks for playing")]
    public async Task TadsMachine_PlaysThroughIzMachineIO_AsPlainText(string game, string expected)
    {
        if (GameFile(game) is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO();
        foreach (var l in new[] { "n", "y", "look", "inventory", "x me", "quit", "y", "q" }) io.EnqueueLine(l);
        foreach (var c in "ny     ") io.EnqueueChar(c);   // Cain (HTML class): music? no, graphics? yes, then "press any key"
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName);
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);   // MockIO answers "" forever once the lines run out: fail instead of hanging
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60))) == run, "TADS game did not end after quit:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
        var step = await run;
        var text = io.Output;
        _out.WriteLine(step.IsOk ? "ended" : step.Error);
        _out.WriteLine("status: " + string.Join(" / ", io.StatusHistory.TakeLast(3)));
        _out.WriteLine(text[^Math.Min(2500, text.Length)..]);
        Assert.Contains(expected, text);
        Assert.DoesNotContain("&ldquo;", text);
        Assert.DoesNotContain("<b>", text);
    }

    /// <summary>The first-character index finds exactly what a scan of all words finds, mappings on the first character included.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dictionary_IndexFindsTheSameAsAFullScan(bool caseSensitive)
    {
        var sc = new T3StrCompObj(4, caseSensitive, new() { ['æ'] = ("ae", 0x200, 0x100), ['ß'] = ("ss", 0x200, 0x100) });
        var dict = new T3DictObj();
        foreach (var w in new[] { "north", "North", "northern", "æther", "straße", "south", "s", "" }) dict.Words[w] = [(1, 2)];
        foreach (var input in new[] { "north", "NORTH", "nort", "aether", "Æther", "strasse", "STRASSE", "s", "x", "sout" })
        {
            var all = dict.Words.Keys.Where(w => sc.Match(input, w) != 0).OrderBy(w => w, StringComparer.Ordinal);
            var indexed = dict.Candidates(sc, input[0]).Where(w => sc.Match(input, w) != 0).OrderBy(w => w, StringComparer.Ordinal);
            Assert.Equal(all, indexed);
        }
        dict.Words["nadir"] = [(3, 4)];   // a word added later is found too
        Assert.Contains("nadir", dict.Candidates(sc, 'n'));
    }

    [Theory]
    [InlineData("north", "north", 1)]
    [InlineData("NORTH", "north", 3)]        // case folded
    [InlineData("nort", "northern", 5)]      // truncated (>= 4 chars)
    [InlineData("nor", "northern", 0)]       // too short for truncation
    [InlineData("northx", "north", 0)]
    [InlineData("strasse", "stra\u00DFe", 0x101)]   // mapping \u00DF -> "ss" adds its flags
    public void StringComparator_MatchesLikeTads(string input, string dict, int expected)
    {
        var sc = new T3StrCompObj(4, false, new() { ['\u00DF'] = ("ss", 0x200, 0x100) });
        Assert.Equal(expected, sc.Match(input, dict));
    }

    [Fact]
    public async Task TadsMachine_UndoSaveRestoreRestart()
    {
        if (GameFile("According to Cain/cain.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO();
        foreach (var l in new[] { "e", "undo", "look", "save", "e", "restore", "look", "restart", "y", "look", "quit", "y" }) io.EnqueueLine(l);
        foreach (var c in "ny    ny      ") io.EnqueueChar(c);   // the music/graphics questions come again after restart (spaces before them are skipped)
        var dir = Directory.CreateTempSubdirectory("skald-t3").FullName;
        var m = new TadsMachine(io, path, dir) { OnSavePrompt = _ => "slot 1", OnRestorePrompt = slots => slots[0] };
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60))) == run, "did not end:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
        var result = await run;
        _out.WriteLine(result.IsOk ? "ended" : result.Error);
        _out.WriteLine(string.Join(" / ", io.StatusHistory));
        _out.WriteLine(io.Output[^Math.Min(4000, io.Output.Length)..]);
        Assert.True(result.IsOk);
        Assert.Equal(["slot_1"], m.ListSlots());
        Assert.Contains("One turn undone", io.Output);
        Assert.Contains("Restored.", io.Output);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(io.Output, "THE PROVOST"));   // intro again after restart
    }

    [Fact]
    public void HtmlText_LinksColoursAndTables()
    {
        var sb = new StringBuilder();
        var io = new Moq.Mock<Skald.IO.IZMachineIO>();
        io.Setup(x => x.Print(Moq.It.IsAny<string>())).Callback<string>(s => sb.Append(s));
        io.Setup(x => x.PrintLink(Moq.It.IsAny<string>(), Moq.It.IsAny<string>())).Callback<string, string>((t, h) => sb.Append($"[{t}|{h}]"));
        io.Setup(x => x.PrintLine()).Callback(() => sb.Append('\n'));
        io.Setup(x => x.SetColor(Moq.It.IsAny<Skald.IO.ZColor>(), Moq.It.IsAny<Skald.IO.ZColor>()))
            .Callback<Skald.IO.ZColor, Skald.IO.ZColor>((f, _) => sb.Append($"{{{f.ToCss()}}}"));
        var html = new TadsMachine.HtmlText(io.Object, new TadsMachine(io.Object, "x.t3", Path.GetTempPath()));
        html.Write("Go <a plain href=\"east\">east</a>. <font color=red>Red</font> <font color=text>plain</font>"
            + "<table><tr><td>Name</td><td><b>Value</b></td></tr><tr><td>Long&nbsp;name</td><td>1</td></tr></table>after");
        html.Flush();
        var text = sb.ToString();
        Assert.Contains("Go [east|east].", text);
        Assert.Contains("{#FF0000}Red{inherit}", text);   // </font> restores the default colour
        Assert.Contains("{inherit}plain", text);          // parameterised colours (text, bgcolor, ...) = default
        Assert.Contains("Name       Value\nLong name  1\n", text);   // columns padded to the widest cell
        Assert.EndsWith("after", text);

        sb.Clear();   // "\n" at the start of a line adds nothing (reference: <BR HEIGHT=0>, runs of newlines collapse); \b is a blank line
        html.Write("\n<b>Room</b><br>\n\nText.\nNext\n\n\x0BPara");
        html.Flush();
        Assert.Equal("\nRoom\nText.\nNext\n\nPara", sb.ToString());
    }

    [Fact]
    public void HtmlText_ReplayWritesTheMainWindowAgainAfterErasing()
    {
        var sb = new StringBuilder();
        var io = new Moq.Mock<Skald.IO.IZMachineIO>();
        io.Setup(x => x.Print(Moq.It.IsAny<string>())).Callback<string>(s => sb.Append(s));
        io.Setup(x => x.PrintLine()).Callback(() => sb.Append('\n'));
        io.Setup(x => x.EraseWindow(0)).Callback(() => sb.Append("[erase]"));
        io.Setup(x => x.ScreenHeight).Returns(10);
        var html = new TadsMachine.HtmlText(io.Object, new TadsMachine(io.Object, "x.t3", Path.GetTempPath()));
        html.Write("Intro<br><b>Room</b><br>&gt; ");
        html.Flush();
        html.LogInput("look");   // the terminal echoed it
        html.Write("Text.<br>&gt; ");
        html.Flush();
        sb.Clear();
        html.Replay();
        Assert.Equal("[erase]Intro\nRoom\n> look\nText.\n> ", sb.ToString());

        for (var i = 0; i < 30; i++) html.Write($"Line {i}<br>");   // only about two screens are kept
        sb.Clear();
        html.Replay();
        Assert.StartsWith("[erase]Line 10\n", sb.ToString());
        Assert.EndsWith("Line 29\n", sb.ToString());

        html.ClearLog();   // the game cleared the screen: nothing to write again
        sb.Clear();
        html.Replay();
        Assert.Equal("", sb.ToString());
    }

    [Fact]
    public void Banners_SideBannerLayoutAndAutoVScroll()
    {
        var vm = EmptyVm();
        vm.ScreenSize = (30, 10);
        Val Io(int ix, params Val[] a) => vm.CallBuiltin("tads-io", ix, a);
        string Row(T3Cell[,] g, int r, int from, int n) => new([.. Enumerable.Range(from, n).Select(c => g[r, c].Ch)]);
        // left banner, 6 columns, auto-vscroll: 4 lines in 9 rows fit; a right banner of 3 columns
        var left = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(1), Val.Int(2), Val.Int(6), Val.Int(2), Val.Int(0x08));
        Io(22, left, vm.NewStr("one<br>two<br>three<br>four"));
        var right = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(2), Val.Int(3), Val.Int(3), Val.Int(2), Val.Int(0));
        Io(22, right, vm.NewStr("abc"));
        var f = vm.ComposeBanners();
        Assert.Equal((6, 0, 21, 10), (f.X, f.Y, f.W, f.H));              // main window between the banners
        Assert.Equal("one   ", Row(f.Cells, 0, 0, 6));
        Assert.Equal("four  ", Row(f.Cells, 3, 0, 6));
        Assert.Equal("abc", Row(f.Cells, 0, 27, 3));
        // a bottom banner of 2 rows with auto-vscroll shows its last rows (the line of the cursor included)
        var bottom = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(1), Val.Int(1), Val.Int(2), Val.Int(2), Val.Int(0x08));
        Io(22, bottom, vm.NewStr("l1<br>l2<br>l3"));
        f = vm.ComposeBanners();
        Assert.Equal((6, 0, 21, 8), (f.X, f.Y, f.W, f.H));
        Assert.Equal("l2", Row(f.Cells, 8, 6, 2));
        Assert.Equal("l3", Row(f.Cells, 9, 6, 2));
    }

    [Fact]
    public void Media_OggToWavAndJpegDecode()
    {
        if (GameFile("space.t3") is not { } space || GameFile("According to Cain/cain.t3") is not { } cain) { _out.WriteLine("SKIP"); return; }
        var ogg = T3Image.Load(space).Value!.Resources["sound/bang.ogg"].ToArray();
        var wav = Skald.Sound.LayeredSoundPlayer.ToWav(ogg)!;
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.True(BitConverter.ToInt32(wav, 24) > 0 && wav.Length > 1000);   // sample rate, some PCM data
        var len = Skald.Sound.LayeredSoundPlayer.Length(ogg)!.Value;
        Assert.Equal(len, Skald.Sound.LayeredSoundPlayer.Length(wav)!.Value, 1);   // Ogg and its WAV last as long
        Assert.True(len > 0);
        var img = T3Image.Load(cain).Value!;
        var jpg = img.Resources.First(r => r.Key.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)).Value.ToArray();
        var pic = Skald.Sound.ImageDecoder.Decode(jpg)!;
        Assert.True(pic.Width > 0 && pic.Height > 0 && pic.Pixels.Length == pic.Width * pic.Height * 4);
        var small = Skald.Sound.ImageDecoder.Fit(pic, 50, 50);
        Assert.True(small.Width <= 50 && small.Height <= 50);
        var tall = Skald.Sound.ImageDecoder.Fit(pic, int.MaxValue, pic.Height / 2);   // banner pictures: shrunk to the height ...
        Assert.Equal(pic.Height / 2, tall.Height);
        var cut = Skald.Sound.ImageDecoder.Crop(pic, 30, 20);                         // ... and cut off at the width
        Assert.Equal((30, 20), (cut.Width, cut.Height));
        Assert.Equal(pic.Pixels[((19 * pic.Width) + 29) * 4], cut.Pixels[((19 * 30) + 29) * 4]);
        Assert.Same(pic, Skald.Sound.ImageDecoder.Crop(pic, 100000, 100000));
    }

    [Fact]
    public async Task TadsMachine_Cain_SendsPicturesAndMusic()
    {
        if (GameFile("According to Cain/cain.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var io = new MockIO();
        foreach (var l in new[] { "look", "quit", "y", "q" }) io.EnqueueLine(l);
        foreach (var c in "yy     ") io.EnqueueChar(c);   // music? yes, graphics? yes
        var pictures = new List<string>();
        var sounds = new List<TadsSound>();
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName)
        {
            OnPicture = (_, name, center) => pictures.Add(center ? "centred " + name : name),
            OnSound = sounds.Add,
        };
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var run = Task.Run(m.Step);
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60))) == run, "did not end:\n" + io.Output[^Math.Min(1500, io.Output.Length)..]);
        _out.WriteLine(string.Join(", ", pictures));
        _out.WriteLine(string.Join(", ", sounds.Select(s => $"{s.Layer}:{s.Name}:{s.Repeats}")));
        Assert.Contains(pictures, p => p.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("centred rc/CoverArt_small.jpg", pictures);   // <center><img ...></center> before the music question
        Assert.Contains(sounds, s => s.Layer == "background" && s.Data is [(byte)'O', (byte)'g', (byte)'g', (byte)'S', ..]);
        Assert.Contains(sounds, s => s.Layer == "background" && s.FadeIn == 0.5 && s.FadeOut == 2.5);   // fadein=crossfade,0.5 fadeout=crossfade,2.50
        Assert.True(io.ErasedMain > 0);   // clearScreen between the intro pages clears the main window (QTads too)
    }

    [Fact]
    public void FadeEnvelope_FadesInBeforeEndAndOnStop()
    {
        var e = new Skald.Sound.FadeEnvelope(fadeIn: 0.5, fadeOut: 2, total: 10);
        Assert.Equal(0, e.Gain(0));
        Assert.Equal(0.5, e.Gain(0.25), 3);
        Assert.Equal(1, e.Gain(5));
        Assert.Equal(0.5, e.Gain(9), 3);          // last 2 s of the play
        e.StopAt(4, 1);
        Assert.Equal(0.5, e.Gain(4.5), 3);
        Assert.Equal(0, e.Gain(6));
        var loop = new Skald.Sound.FadeEnvelope(0, 2, -1);   // loops: no fade before an end
        Assert.Equal(1, loop.Gain(1000));
        loop.StopAt(1000, 0);
        Assert.Equal(0, loop.Gain(1000));
    }

    /// <summary>A picture in a banner above the main window goes to the host (row 1); its rows are left out of the text rows.</summary>
    [Fact]
    public void TadsMachine_TopBannerPicture_DrawnAndRowsLeftOut()
    {
        if (GameFile("According to Cain/cain.t3") is not { } path) { _out.WriteLine("SKIP"); return; }
        var pic = T3Image.Load(path).Value!.Resources.Keys.First(k => k.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));
        var io = new MockIO();
        var m = new TadsMachine(io, path, Directory.CreateTempSubdirectory("skald-t3").FullName);
        Assert.True(m.Boot(File.ReadAllBytes(path)).IsOk);
        var vm = m.Vm!;
        Val Io(int ix, params Val[] a) => vm.CallBuiltin("tads-io", ix, a);
        var picBanner = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(1), Val.Int(0), Val.Int(3), Val.Int(2), Val.Int(0));   // top, 3 rows
        Io(22, picBanner, vm.NewStr($"<img src='{pic}'>"));
        var status = Io(19, Val.Nil, Val.Int(2), Val.Nil, Val.Int(1), Val.Int(0), Val.Int(1), Val.Int(2), Val.Int(0));      // top, 1 row below it
        Io(22, status, vm.NewStr("Status"));
        m.RenderBanners();
        Assert.Equal((1, 1, 80, 3, pic), Assert.Single(io.CellPictures));
        Assert.DoesNotContain(io.ScreenRows, r => r.Row <= 3);
        Assert.Contains(io.ScreenRows, r => r.Row == 4 && string.Concat(r.Runs.Select(x => x.Text)).StartsWith("Status"));
    }

    static T3Vm EmptyVm() => new(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 1), Page(1, 0, 0, [0]))));

    [Fact]
    public void T3GetGlobalSymbols_TablesFromGsymAndMacr_NilWithout()
    {
        byte[] Sym(string n, int type, byte[] dat) => [.. U2(n.Length), .. U2(dat.Length), .. U2(type), .. Encoding.ASCII.GetBytes(n), .. dat];
        var gsym = Block("GSYM", [.. U4(4), .. Sym("main", 1, [.. U4(40)]), .. Sym("me", 2, [.. U4(7)]),
            .. Sym("desc", 3, [.. U2(12), 0]), .. Sym("lst", 4, [])], mandatory: false);   // type 4 (local) is skipped
        var macr = Block("MACR", [.. U4(1), .. U2(3), .. "SQR"u8, .. U2(0), .. U2(1), .. U2(1), (byte)'x', .. U4(5), .. "x * x"u8], mandatory: false);
        var vm = new T3Vm(LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 1), Page(1, 0, 0, [0]), gsym, macr)));
        var syms = Assert.IsType<T3TableObj>(vm.Get(vm.CallBuiltin("t3vm", 7)));
        Assert.Equal(3, syms.Map.Count);
        Assert.Equal(new Val(T3Type.FuncPtr, 40), syms.Map["main"].Val);
        Assert.Equal(Val.Obj(7), syms.Map["me"].Val);
        Assert.Equal(new Val(T3Type.Prop, 12), syms.Map["desc"].Val);
        var macros = Assert.IsType<T3TableObj>(vm.Get(vm.CallBuiltin("t3vm", 7, Val.Int(2))));
        var def = vm.Lst(macros.Map["SQR"].Val)!;
        Assert.Equal("x * x", vm.Str(def[0]));
        Assert.Equal(["x"], vm.Lst(def[1])!.Select(a => vm.Str(a)));
        Assert.Equal(Val.Nil, vm.CallBuiltin("t3vm", 7, Val.Int(3)));
        Assert.Equal(Val.Nil, EmptyVm().CallBuiltin("t3vm", 7));   // release build: no GSYM
    }

    [Fact]
    public void ByteArray_MethodsAndRawFileReadWriteBytes()
    {
        var vm = EmptyVm();
        vm.FileDir = Directory.CreateTempSubdirectory("skald-t3bytes").FullName;
        try
        {
            byte[] B(Val v) => Assert.IsType<T3ByteObj>(vm.Get(v)).B;
            Val? M(int ix, Val self, params Val[] a) => vm.CallIntrinsic("bytearray", ix, self, a);
            var arr = vm.NewObj(vm.NewByteArray([vm.NewStr("ABCDEF")]));
            Assert.Equal(Val.Int(6), M(0, arr));                                              // length
            Assert.Equal("CDE"u8.ToArray(), B(M(1, arr, Val.Int(3), Val.Int(3))!.Value));      // subarray
            M(3, arr, Val.Int(0x7A), Val.Int(5));                                              // fillValue from 5 to the end
            Assert.Equal("ABCDzz", vm.Str(M(4, arr, Val.Nil)!.Value));                         // mapToString (nil = codes 0-255)
            M(6, arr, Val.Int(1), Val.Int(0x111), Val.Int(0xBEEF));                            // writeInt UInt16BE
            Assert.Equal(new byte[] { 0xBE, 0xEF }, B(arr)[..2]);
            Assert.Equal(Val.Int(0xEFBE), M(5, arr, Val.Int(1), Val.Int(0x101)));               // readInt UInt16LE
            Assert.Equal(Val.Int(-16657), M(5, arr, Val.Int(1), Val.Int(0x011)));               // readInt Int16BE
            var copy = vm.NewObj(vm.NewByteArray([Val.Int(3)]));
            M(2, copy, arr, Val.Int(3), Val.Int(2), Val.Int(2));                               // copyFrom
            Assert.Equal(new byte[] { 0, (byte)'C', (byte)'D' }, B(copy));
            Assert.Equal("é"u8.ToArray(), vm.NewByteArray([vm.NewStr("é"), vm.NewStr("utf-8")]).B);
            Assert.Throws<T3FatalException>(() => M(1, arr, Val.Int(5), Val.Int(3)));          // range past the end

            Val? F(int ix, Val self, params Val[] a) => vm.CallIntrinsic("file", ix, self, a);
            var f = F(2, Val.Nil, vm.NewStr("data.bin"), Val.Int(4))!.Value;                  // openRawFile, read/write truncate
            F(9, f, arr);                                                                      // writeBytes: whole array
            F(9, f, copy, Val.Int(2), Val.Int(2));                                             // writeBytes: "CD"
            F(11, f, Val.Int(0));                                                              // setPos(0)
            var buf = vm.NewObj(vm.NewByteArray([Val.Int(10)]));
            Assert.Equal(Val.Int(8), F(8, f, buf));                                            // readBytes: only 8 bytes left
            Assert.Equal(new byte[] { 0xBE, 0xEF, (byte)'C', (byte)'D', (byte)'z', (byte)'z', (byte)'C', (byte)'D', 0, 0 }, B(buf));
            F(11, f, Val.Int(6));
            var tail = vm.NewObj(vm.NewByteArray([Val.Int(4)]));
            Assert.Equal(Val.Int(2), F(8, f, tail, Val.Int(3), Val.Int(2)));                   // readBytes into index 3..4
            Assert.Equal(new byte[] { 0, 0, (byte)'C', (byte)'D' }, B(tail));
            F(5, f);                                                                           // closeFile
        }
        finally { Directory.Delete(vm.FileDir, true); }
    }

    [Fact]
    public void PackBytes_UnpackBytes_ByteArrayAndFile()
    {
        var vm = EmptyVm();
        byte[] Pack(string fmt, params Val[] a) => Assert.IsType<T3ByteObj>(vm.Get(vm.CallIntrinsic("bytearray", 7, Val.Nil, [vm.NewStr(fmt), .. a])!.Value)).B;
        Val Unpack(byte[] b, string fmt) => vm.CallIntrinsic("bytearray", 8, vm.NewObj(new T3ByteObj(b)), [Val.Int(1), vm.NewStr(fmt)])!.Value;
        string Show(Val v) => vm.Seq(v) is { } l ? "[" + string.Join(",", l.Select(Show)) + "]"
            : vm.Str(v) is { } s ? "'" + s + "'" : vm.Get(v) is T3BigObj big ? big.V.ToString(System.Globalization.CultureInfo.InvariantCulture) + "b" : v.T == T3Type.Int ? v.N.ToString() : v.T.ToString();
        void RoundTrip(string fmt, byte[] expect, string values, params Val[] a)
        {
            Assert.Equal(expect, Pack(fmt, a));
            Assert.Equal(values, Show(Unpack(expect, fmt)));
        }

        RoundTrip("s> l< C", [0x12, 0x34, 0xFE, 0xFF, 0xFF, 0xFF, 0xFF], "[4660,-2,255]", Val.Int(0x1234), Val.Int(-2), Val.Int(255));
        RoundTrip("a5 A5", "ab\0\0\0cd   "u8.ToArray(), "['ab','cd']", vm.NewStr("ab"), vm.NewStr("cd"));   // NUL / space padding
        RoundTrip("H4 h4", [0x1A, 0x2B, 0xA1, 0xB2], "['1A2B','1A2B']", vm.NewStr("1a2b"), vm.NewStr("1A2B"));
        RoundTrip("C/a", "\u0005hello"u8.ToArray(), "['hello']", vm.NewStr("hello"));                    // prefix count
        RoundTrip("s*", [1, 0, 2, 0, 3, 0], "[1,2,3]", vm.NewList([Val.Int(1), Val.Int(2), Val.Int(3)]));
        RoundTrip("C/s", [2, 7, 0, 8, 0], "[7,8]", vm.NewList([Val.Int(7), Val.Int(8)]));
        RoundTrip("(C a3)2", "\u0001x\0\0\u0002y\0\0"u8.ToArray(), "[1,'x',2,'y']", Val.Int(1), vm.NewStr("x"), Val.Int(2), vm.NewStr("y"));
        RoundTrip("[C a1]", "\u0005z"u8.ToArray(), "[[5,'z']]", vm.NewList([Val.Int(5), vm.NewStr("z")]));
        RoundTrip("C/(C C)", [2, 1, 2, 3, 4], "[1,2,3,4]", Val.Int(1), Val.Int(2), Val.Int(3), Val.Int(4));   // group count patched in
        RoundTrip("k", [0x82, 0x2C], "[300]", Val.Int(300));                                                  // BER
        RoundTrip("a0", "hi\0"u8.ToArray(), "['hi']", vm.NewStr("hi"));
        RoundTrip("w>3", [0, 0x61, 0, 0x62, 0, 0], "['ab']", vm.NewStr("ab"));
        RoundTrip("L", [0x00, 0x28, 0x6B, 0xEE], "[4000000000b]", vm.NewStr("4000000000"));
        RoundTrip("L~ d", [5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xF8, 0x3F], "[5,1.5b]", Val.Int(5), vm.NewStr("1.5"));
        RoundTrip("\"AB\" {0d0a} C", "AB\r\n\u0007"u8.ToArray(), "[7]", Val.Int(7));
        Assert.Equal([1, 0, 0, 2], Pack("C x2 C", Val.Int(1), Val.Int(2)));
        Assert.Equal("[1,2,4]", Show(Unpack([1, 0, 0, 2], "C x2 C @?")));
        Assert.Equal([0x2C], Pack("C%", Val.Int(300)));                                                     // % masks
        Assert.Throws<T3FatalException>(() => Pack("C", Val.Int(300)));                                      // range error
        Assert.Throws<T3FatalException>(() => Pack("C", Val.Int(1), Val.Int(2)));                            // argument left over
        Assert.Equal(new byte[9] { 1, 0, 0, 0, 0, 0, 0, 0, 0 }, Pack("C q", Val.Int(1)));                   // missing argument = nil = 0
        Assert.Throws<T3FatalException>(() => Unpack([1], "C C"));                                           // reading past the end

        var arr = vm.NewObj(new T3ByteObj(new byte[4]));
        Assert.Equal(Val.Int(2), vm.CallIntrinsic("bytearray", 7, arr, [Val.Int(2), vm.NewStr("C C"), Val.Int(9), Val.Int(8)]));
        Assert.Equal(new byte[] { 0, 9, 8, 0 }, ((T3ByteObj)vm.Get(arr)!).B);
        Assert.Throws<T3FatalException>(() => vm.CallIntrinsic("bytearray", 7, arr, [Val.Int(4), vm.NewStr("s"), Val.Int(1)]));   // past the end

        vm.FileDir = Directory.CreateTempSubdirectory("skald-t3pack").FullName;
        try
        {
            Val? F(int ix, Val self, params Val[] a) => vm.CallIntrinsic("file", ix, self, a);
            var f = F(2, Val.Nil, vm.NewStr("pack.bin"), Val.Int(4))!.Value;                  // openRawFile, read/write truncate
            Assert.Equal(Val.Int(6), F(20, f, vm.NewStr("l> C/a"), Val.Int(1), vm.NewStr("x")));
            F(11, f, Val.Int(0));
            Assert.Equal("[1,'x']", Show(F(21, f, vm.NewStr("l> C/a"))!.Value));
            F(5, f);
        }
        finally { Directory.Delete(vm.FileDir, true); }
    }

    [Fact]
    public void InputDialog_TextMode_AnswersByShortcutLabelNumberOrDefault()
    {
        var vm = EmptyVm();
        var text = new StringBuilder();
        var lines = new Queue<string>(["maybe", "n", "", "res&tore", "t", "3"]);
        vm.Output = s => text.Append(s);
        vm.Input = () => lines.Dequeue();
        Val Dialog(Val buttons) => vm.CallBuiltin("tads-io", 7, Val.Int(3), vm.NewStr("Really?"), buttons, Val.Int(1), Val.Int(2));
        Assert.Equal(Val.Int(2), Dialog(Val.Int(3)));                          // "maybe" asks again, "n" = No
        Assert.Equal("Really? (Yes/No) Really? (Yes/No) ", text.ToString());
        Assert.Equal(Val.Int(1), Dialog(Val.Int(3)));                          // Enter = default
        var custom = vm.NewList([vm.NewStr("&Save"), vm.NewStr("Res&tore"), Val.Int(2)]);
        Assert.Equal(Val.Int(2), Dialog(custom));                              // "res&tore" is no label: asks again, "t" = Restore
        Assert.Equal(Val.Int(3), Dialog(custom));                              // number
    }

    [Fact]
    public void Resources_FromBundleAndGameFolder_OpenAsReadOnlyFiles()
    {
        var dir = Directory.CreateTempSubdirectory("skald-t3res").FullName;
        try
        {
            byte[] name = "intro.txt"u8.ToArray().Select(b => (byte)(b ^ 0xFF)).ToArray();
            var body = "Hello\r\nWorld\n"u8.ToArray();
            File.WriteAllBytes(Path.Combine(dir, "game.3r0"), [.. Header(),
                .. Block("MRES", [.. U2(1), .. U4((uint)(2 + 9 + name.Length)), .. U4((uint)body.Length), (byte)name.Length, .. name, .. body]),
                .. Block("EOF ", [])]);
            Directory.CreateDirectory(Path.Combine(dir, "doc"));
            File.WriteAllText(Path.Combine(dir, "doc", "notes.txt"), "loose file");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(dir)!, "outside.txt"), "x");
            var img = LoadOk(Image(Entp(0), Mcld(), Fnsd(), Pool(1, 1, 1), Page(1, 0, 0, [0])));
            Assert.True(img.LoadExternalResources(Path.Combine(dir, "game.t3")).IsOk);
            var vm = new T3Vm(img) { ResourceDir = dir };
            bool Exists(string n) => vm.CallBuiltin("tads-io", 13, vm.NewStr(n)).T == T3Type.True;
            Assert.True(Exists("INTRO.TXT"));
            Assert.True(Exists("doc/notes.txt"));
            Assert.False(Exists("../outside.txt"));   // never outside the game folder
            Assert.False(Exists("missing.txt"));

            var f = vm.CallIntrinsic("file", 13, Val.Nil, vm.NewStr("intro.txt"))!.Value;   // openTextResource
            Assert.Equal("Hello\n", vm.Str(vm.CallIntrinsic("file", 6, f)!.Value));
            Assert.Equal("World\n", vm.Str(vm.CallIntrinsic("file", 6, f)!.Value));
            Assert.Equal(Val.Nil, vm.CallIntrinsic("file", 6, f));
            var raw = vm.CallIntrinsic("file", 14, Val.Nil, vm.NewStr("doc/notes.txt"))!.Value;   // openRawResource
            Assert.Equal(Val.Int(10), vm.CallIntrinsic("file", 15, raw));   // getFileSize
        }
        finally { Directory.Delete(dir, true); File.Delete(Path.Combine(Path.GetDirectoryName(dir)!, "outside.txt")); }
    }

    [Fact]
    public void TadsGen_Sprintf_FormatsLikeC()
    {
        var vm = EmptyVm();
        Val Big(decimal d) => vm.NewObj(new T3BigObj(d));
        string Sprintf(string fmt, params Val[] a) => vm.Str(vm.CallBuiltin("tads-gen", 23, [vm.NewStr(fmt), .. a]))!;
        Assert.Equal("   42|ab |003.1|ff|010|1,234,567|XIV|%",
            Sprintf("%5d|%-3s|%05.1f|%x|%#o|%,d|%R|%%", Val.Int(42), vm.NewStr("ab"), Big(3.14m), Val.Int(255), Val.Int(8), Val.Int(1234567), Val.Int(14)));
        Assert.Equal("0.0001234 1.23457e+06 100000 1.235e+04",
            Sprintf("%g %g %g %.3e", Big(0.0001234m), Val.Int(1234567), Val.Int(100000), Big(12345.678m)));
        Assert.Equal("b a", Sprintf("%2$s %1$s", vm.NewStr("a"), vm.NewStr("b")));
    }

    [Theory]
    [InlineData("12abc", 10, "int 12")]
    [InlineData("-ff", 16, "int -255")]
    [InlineData("1.5e2x", 10, "dec 150")]
    [InlineData("3000000000", 10, "dec 3000000000")]
    [InlineData("zz", 10, "int 0")]
    public void TadsGen_ParseNumber(string s, int radix, string expected)
    {
        var r = T3Vm.ParseNumber(s, radix);
        Assert.Equal(expected, (r is int ? "int " : "dec ") + Convert.ToString(r, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TadsGen_ToIntegerAndMakeString()
    {
        var vm = EmptyVm();
        Assert.Equal(Val.Int(3), vm.CallBuiltin("tads-gen", 7, vm.NewStr("2.5")));           // BigNumber rounded half away from zero
        Assert.Equal(Val.Int(-10), vm.CallBuiltin("tads-gen", 7, vm.NewStr("-a"), Val.Int(16)));
        Assert.Equal("AAA", vm.Str(vm.CallBuiltin("tads-gen", 20, Val.Int(65), Val.Int(3))));
        Assert.Equal("abab", vm.Str(vm.CallBuiltin("tads-gen", 20, vm.NewStr("ab"), Val.Int(2))));
    }

    [Fact]
    public void BigNumber_Methods()
    {
        var vm = EmptyVm();
        Val Big(decimal d) => vm.NewObj(new T3BigObj(d));
        decimal Dec(Val? v) => Assert.IsType<T3BigObj>(vm.Get(v!.Value)).V;
        var x = Big(123.456m);
        Assert.Equal(Val.Int(6), vm.CallIntrinsic("bignumber", 2, x));                       // getPrecision
        Assert.Equal(123.5m, Dec(vm.CallIntrinsic("bignumber", 3, x, Val.Int(4))));          // setPrecision
        Assert.Equal(Val.Int(3), vm.CallIntrinsic("bignumber", 10, x));                      // getScale
        Assert.Equal(123.46m, Dec(vm.CallIntrinsic("bignumber", 6, x, Val.Int(2))));         // roundToDecimal
        var qr = vm.Lst(vm.CallIntrinsic("bignumber", 15, Big(7), Big(2))!.Value)!;          // divideBy
        Assert.Equal([3m, 1m], qr.Select(v => Dec(v)));
        Assert.Equal(1024m, Dec(vm.CallIntrinsic("bignumber", 28, Big(2), Val.Int(10))));    // raiseToPower
        Assert.Equal(3.142m, Dec(vm.CallIntrinsic("bignumber", 32, Val.Nil, Val.Int(4))));   // BigNumber.getPi(4)
        Assert.Equal("1,234.50", T3Vm.FormatBig(1234.5m, -1, 0x20, -1, 2, -1, " "));
        Assert.Equal("1.23e3", T3Vm.FormatBig(1234.5m, 3, 2, -1, -1, -1, " "));
        Assert.Equal("  -0.5", T3Vm.FormatBig(-0.5m, -1, 8, 3, -1, -1, " "));
    }

    [Fact]
    public void String_SpliceUrlHashAndFindAll()
    {
        var vm = EmptyVm();
        string S(Val? v) => vm.Str(v!.Value)!;
        var s = vm.NewStr("abcdef");
        Assert.Equal("aXYdef", S(vm.CallIntrinsic("string", 11, s, Val.Int(2), Val.Int(2), vm.NewStr("XY"))));   // splice
        Assert.Equal("abcd", S(vm.CallIntrinsic("string", 11, s, Val.Int(-2), Val.Int(5))));                      // negative index, length clipped
        Assert.Equal("ab7cdef", S(vm.CallIntrinsic("string", 11, s, Val.Int(3), Val.Int(0), Val.Int(7))));        // insert converts to text
        Assert.Equal("a+b%2Fc-_%C3%A4", S(vm.CallIntrinsic("string", 15, vm.NewStr("a b/c-_ä"))));               // urlEncode (UTF-8 bytes)
        Assert.Equal("a b/c ä%zz", S(vm.CallIntrinsic("string", 16, vm.NewStr("a+b%2Fc%20%C3%A4%zz"))));         // urlDecode, bad %xx kept
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", S(vm.CallIntrinsic("string", 17, vm.NewStr("abc"))));
        Assert.Equal("900150983cd24fb0d6963f7d28e17f72", S(vm.CallIntrinsic("string", 18, vm.NewStr("abc"))));
        var all = vm.Lst(vm.CallIntrinsic("string", 26, vm.NewStr("a1b22c333"), vm.NewObj(new T3RexObj("%d+")))!.Value)!;
        Assert.Equal(["1", "22", "333"], all.Select(v => S(v)));                                                   // findAll with a pattern
        Assert.Equal(2, vm.Lst(vm.CallIntrinsic("string", 26, vm.NewStr("xaxa"), vm.NewStr("a"))!.Value)!.Count);   // findAll with a string
    }

    [Fact]
    public void GrammarProd_AddDeleteClearAlts()
    {
        var vm = EmptyVm();
        var gram = vm.NewObj(new T3GramObj());
        var sub = vm.NewObj(new T3GramObj());
        var match = vm.NewObj(new T3TadsObj { Supers = [] });
        var tab = new T3TableObj();
        foreach (var (name, v) in new[] { ("singleDobj", sub), ("dobjMatch", new Val(T3Type.Prop, 300)), ("noun", new Val(T3Type.Prop, 301)) })
            tab.Map[name] = (vm.NewStr(name), v);
        var symtab = vm.NewObj(tab);
        var g = (T3GramObj)vm.Get(gram)!;

        vm.CallIntrinsic("grammar-production", 2, gram,
            vm.NewStr("('take' | 'get') singleDobj->dobjMatch | 'pick' 'up' <noun noun> [badness 50]"), match, Val.Nil, symtab);
        Assert.Equal(3, g.Alts.Count);
        Assert.Equal(["take", "get", "pick"], g.Alts.Select(a => a.Toks[0].Lit));
        var take = g.Alts[0].Toks[1];
        Assert.Equal((1, sub.N, (ushort)300), (take.Type, take.Prod, take.Prop));
        Assert.Equal(new ushort[] { 301, 301 }, g.Alts[2].Toks[2].Speech);
        Assert.Equal([0, 0, 50], g.Alts.Select(a => a.Badness));

        vm.CallIntrinsic("grammar-production", 3, gram, Val.Int(2));   // deleteAlt(2): 'get'
        Assert.Equal(["take", "pick"], g.Alts.Select(a => a.Toks[0].Lit));
        vm.CallIntrinsic("grammar-production", 4, gram);                // clearAlts
        Assert.Empty(g.Alts);
    }

    /// <summary>parseTokens returns its readings in the reference's order (adv3 settles equally ranked readings by it, e.g.
    /// Elysium's "enter xyzzy"): equal readings in the order the alternatives were declared; alternatives with badness only
    /// when nothing else matches, the lowest badness first and then no worse ones.</summary>
    [Fact]
    public void GrammarProd_ParseTokens_ReadingOrderLikeTheReference()
    {
        var vm = EmptyVm();
        var gram = vm.NewObj(new T3GramObj());
        var symtab = vm.NewObj(new T3TableObj());
        var procs = new Dictionary<int, string>();
        void Alt(string rule, string name)
        {
            var proc = vm.NewObj(new T3TadsObj { Supers = [] });
            procs[proc.N] = name;
            vm.CallIntrinsic("grammar-production", 2, gram, vm.NewStr(rule), proc, Val.Nil, symtab);
        }
        Alt("'a' 'b'", "ab");
        Alt("'a' *", "a*");
        Alt("'a' 'c' [badness 20]", "ac20");
        Alt("'a' * [badness 10]", "a*10");
        Alt("'x' * [badness 30]", "x*30");
        Alt("'x' 'y' [badness 40]", "xy40");

        List<string> Parse(params string[] words)
        {
            var toks = vm.NewList([.. words.Select(w => vm.NewList([vm.NewStr(w)]))]);
            var res = vm.Seq(vm.CallIntrinsic("grammar-production", 0, gram, toks, Val.Nil)!.Value)!;
            return [.. res.Select(r => procs[((T3TadsObj)vm.Get(r)!).Supers[0]])];
        }
        Assert.Equal(new[] { "ab", "a*" }, Parse("a", "b"));   // both without badness: declared order; the badness ones are never tried
        Assert.Equal(new[] { "a*" }, Parse("a", "c"));         // "a c" [badness 20] matches too, but a reading without badness exists
        Assert.Equal(new[] { "x*30" }, Parse("x", "y"));       // only badness readings: badness 30 first, then 40 is no longer tried
        Assert.Empty(Parse("b"));
    }
}
