using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Skald.Tads;

/// <summary>HTTPServer: a small HTTP/1.1 listener; each connection carries one request and is closed after the reply.</summary>
public sealed class T3HttpServerObj : T3Obj
{
    public TcpListener? Listener;
    public string Host = "localhost";
    public int Port;
    public long MaxUpload = long.MaxValue;
}

/// <summary>HTTPRequest: one request read from a connection; the reply goes back on <see cref="Conn"/>.</summary>
public sealed class T3HttpReqObj : T3Obj
{
    public int Server;
    public string Verb = "", Query = "", RequestLine = "";
    public readonly List<(string Name, string Value)> Headers = [];
    public byte[]? Body;
    public IPEndPoint? Client;
    public TcpClient? Conn;
    public readonly List<string> SetCookies = [];
    public bool Chunked;
}

/// <summary>tads-net function set, HTTPServer and HTTPRequest: the WebUI library serves its pages from the game and the
/// browser talks to it over HTTP. Like a local stand-alone reference interpreter: no launch host, no storage server,
/// no outgoing requests.</summary>
public sealed partial class T3Vm
{
    /// <summary>Address the game's HTTP servers listen on (loopback for a browser on this machine).</summary>
    public IPAddress NetBind { get; set; } = IPAddress.Loopback;

    /// <summary>connectWebUI(server, path): the host shows the page at http://&lt;host&gt;:port + path to the player.</summary>
    public Action<int, string>? OnConnectWebUI;
    /// <summary>True once the host's player is gone: getNetEvent then reports "UI closed" so the game ends.</summary>
    public Func<bool>? NetClosed;

    readonly BlockingCollection<T3HttpReqObj> _netQueue = [];

    Func<Val, int, Val>?[] NetSet() =>
    [
        (_, _) => ConnectWebUI(),                                  // connectWebUI
        (_, n) => GetNetEvent(n > 0 && NArg(0).T != T3Type.Nil ? IntOf(NArg(0)) : -1),   // getNetEvent
        (_, _) => NewStr("localhost"),                             // getHostName: localhost only, like net safety level "localhost"
        (_, _) => NewStr("127.0.0.1"),                             // getLocalIP
        (_, _) => Val.Nil,                                         // getNetStorageURL: no storage server
        (_, _) => Val.Nil,                                         // getLaunchHostAddr: stand-alone, not launched by a web server
        (_, _) => throw NewException("TadsNet.NetSafetyException"),   // sendNetRequest: outgoing requests not allowed
    ];

    Val ConnectWebUI()
    {
        if (Get(NArg(0)) is not T3HttpServerObj s) throw Fatal("connectWebUI: not an HTTPServer");
        OnConnectWebUI?.Invoke(s.Port, ToText(NArg(1)));
        return Val.Nil;
    }

    readonly List<T3HttpServerObj> _servers = [];

    /// <summary>Program over (also after a fatal error): no HTTP server of the game keeps its port.</summary>
    public void StopNet() { foreach (var s in _servers) Shutdown(s); _servers.Clear(); }

    /// <summary>new HTTPServer(hostname, port?, maxUploadSize?): listens on <see cref="NetBind"/>.</summary>
    internal Val NewHttpServer(List<Val> a)
    {
        var s = new T3HttpServerObj();
        if (a.Count > 0 && Str(a[0]) is { } host) s.Host = host;
        if (a.Count > 2 && a[2].T == T3Type.Int) s.MaxUpload = a[2].N;
        s.Listener = new TcpListener(NetBind, a.Count > 1 && a[1].T == T3Type.Int ? a[1].N : 0);
        s.Listener.Start();
        s.Port = ((IPEndPoint)s.Listener.LocalEndpoint).Port;
        _servers.Add(s);
        var v = NewObj(s);
        s.Meta = MetaIndex("http-server");
        _ = AcceptLoop(s, v.N);
        return v;
    }

    async Task AcceptLoop(T3HttpServerObj s, int id)
    {
        while (s.Listener is { } l)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(); }
            catch { return; }   // shut down
            _ = Task.Run(() => ReadRequest(c, s, id));
        }
    }

    /// <summary>Reads the request line, headers and a Content-Length body, then queues the request for getNetEvent.</summary>
    void ReadRequest(TcpClient c, T3HttpServerObj s, int id)
    {
        try
        {
            var st = c.GetStream();
            var head = new List<byte>();
            while (head.Count < 65536)
            {
                var b = st.ReadByte();
                if (b < 0) { c.Dispose(); return; }
                head.Add((byte)b);
                if (head.Count >= 4 && head[^1] == '\n' && head[^2] == '\r' && head[^3] == '\n' && head[^4] == '\r') break;
            }
            var lines = Encoding.Latin1.GetString(head.ToArray()).Split("\r\n");
            var parts = lines[0].Split(' ');
            if (parts.Length < 2) { c.Dispose(); return; }
            var r = new T3HttpReqObj { Server = id, Verb = parts[0], Query = parts[1], RequestLine = lines[0], Conn = c, Client = c.Client.RemoteEndPoint as IPEndPoint };
            foreach (var line in lines.Skip(1))
                if (line.IndexOf(':') is var k and > 0) r.Headers.Add((line[..k].Trim(), line[(k + 1)..].Trim()));
            if (Header(r, "content-length") is { } cl && long.TryParse(cl, out var len) && len > 0)
            {
                if (len > s.MaxUpload) { Write(r, Response("413 Request Entity Too Large", "text/html", StatusPage(413), [])); return; }
                r.Body = new byte[len];
                st.ReadExactly(r.Body);
            }
            _netQueue.Add(r);
        }
        catch (Exception) { c.Dispose(); }   // the client went away while sending
    }

    static string? Header(T3HttpReqObj r, string name) => r.Headers.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>getNetEvent(timeout ms): NetRequestEvent for the next request, NetTimeoutEvent when the time runs out.</summary>
    internal Val GetNetEvent(int timeout)
    {
        OnBannerFlush?.Invoke();
        // wait in slices so a closed host (web client gone) is noticed: like closing the reference's UI window
        T3HttpReqObj? r;
        var until = timeout < 0 ? long.MaxValue : Environment.TickCount64 + timeout;
        while (!_netQueue.TryTake(out r, (int)Math.Clamp(until - Environment.TickCount64, 0, 500)))
        {
            if (NetClosed?.Invoke() == true) return NetEvent("TadsNet.NetEvent", Val.Int(4));   // NetEvUIClose
            if (Environment.TickCount64 >= until) return NetEvent("TadsNet.NetTimeoutEvent", Val.Int(2));   // NetEvTimeout
        }
        var v = NewObj(r);
        r.Meta = MetaIndex("http-request");
        return NetEvent("TadsNet.NetRequestEvent", Val.Int(1), v);   // NetEvRequest
    }

    /// <summary>Instance of the exported NetEvent subclass (falling back on NetEvent, then on a plain list) with the arguments.</summary>
    Val NetEvent(string cls, params Val[] args)
    {
        if (!_img.Symbols.TryGetValue(cls, out var c) || c.Type != (byte)T3Type.Obj)
            if (!_img.Symbols.TryGetValue("TadsNet.NetEvent", out c) || c.Type != (byte)T3Type.Obj) return NewList([.. args]);
        for (var i = args.Length - 1; i >= 0; i--) Push(args[i]);
        Push(Val.Obj((int)c.Raw));
        New(_metaObject, args.Length + 1);
        return _r0;
    }

    internal Val? ServerMethod(int ix, T3HttpServerObj s) => ix switch
    {
        0 => Shutdown(s),
        1 => NewStr(s.Host),                                       // getAddress
        2 => NewStr(NetBind.Equals(IPAddress.Any) ? "0.0.0.0" : NetBind.ToString()),   // getIPAddress
        3 => Val.Int(s.Port),                                      // getPortNum
        _ => null,
    };

    static Val Shutdown(T3HttpServerObj s) { s.Listener?.Stop(); s.Listener = null; return Val.True; }

    internal Val? RequestMethod(int ix, T3HttpReqObj r, int argc)
    {
        switch (ix)
        {
            case 0: return Val.Obj(r.Server);                      // getServer
            case 1: return NewStr(r.Verb);                         // getVerb
            case 2: return NewStr(r.Query);                        // getQuery
            case 3:                                                // parseQuery
            {
                var t = new T3TableObj();
                var (path, ps) = ParseQuery(r.Query);
                var one = Val.Int(1); t.Map[Key(one)] = (one, NewStr(path));
                foreach (var (k, v) in ps) { var kv = NewStr(k); t.Map[k] = (kv, NewStr(v)); }
                return NewObj(t);
            }
            case 4: { var name = ToText(NArg(0)); var p = ParseQuery(r.Query).Params.FirstOrDefault(e => e.Name == name); return p.Name is null ? Val.Nil : NewStr(p.Value); }
            case 5:                                                // getHeaders: [1] = request line
            {
                var t = new T3TableObj();
                var one = Val.Int(1); t.Map[Key(one)] = (one, NewStr(r.RequestLine));
                foreach (var (k, v) in r.Headers) { var key = k.ToLowerInvariant(); t.Map[key] = (NewStr(key), NewStr(v)); }
                return NewObj(t);
            }
            case 6: { var name = ToText(NArg(0)); return Cookies(r).FirstOrDefault(e => e.Name == name) is { Name: not null } ck ? NewStr(ck.Value) : Val.Nil; }
            case 7: { var t = new T3TableObj(); foreach (var (k, v) in Cookies(r)) t.Map[k] = (NewStr(k), NewStr(v)); return NewObj(t); }
            case 8: return FormFields(r);
            case 9:                                                // getBody: read-only File, text mode for text types
            {
                if (r.Body is null) return Val.Nil;
                var text = (Header(r, "content-type") ?? "").StartsWith("text/", StringComparison.OrdinalIgnoreCase);
                var f = new T3FileObj(new MemoryStream(r.Body, writable: false), text ? 1 : 3);
                var fv = NewObj(f); f.Meta = MetaIndex("file");
                return fv;
            }
            case 10: return NewList([NewStr(r.Client?.Address.ToString() ?? ""), Val.Int(r.Client?.Port ?? 0)]);   // getClientAddress
            case 11: r.SetCookies.Add($"{ToText(NArg(0))}={ToText(NArg(1))}"); return Val.Nil;   // setCookie
            case 12: SendReply(r, argc, async: false); return Val.Nil;
            case 13:                                               // startChunkedReply(contentType, status?, headers?)
            {
                var head = Head(Status(argc > 1 ? NArg(1) : Val.Nil, 200), ToText(NArg(0)), null, HeaderList(argc > 2 ? NArg(2) : Val.Nil), r, "Transfer-Encoding: chunked");
                r.Chunked = true;
                Write(r, head, close: false);
                return Val.Nil;
            }
            case 14:                                               // sendReplyChunk(body)
            {
                var b = Bytes(NArg(0)).Data;
                if (b.Length > 0) Write(r, [.. Encoding.ASCII.GetBytes($"{b.Length:X}\r\n"), .. b, .. "\r\n"u8], close: false);
                return Val.Nil;
            }
            case 15:                                               // endChunkedReply(headers?)
            {
                var trailer = string.Concat(HeaderList(argc > 0 ? NArg(0) : Val.Nil).Select(h => h + "\r\n"));
                Write(r, Encoding.ASCII.GetBytes("0\r\n" + trailer + "\r\n"));
                return Val.Nil;
            }
            case 16: SendReply(r, argc, async: true); return Val.Nil;
            default: return null;
        }
    }

    /// <summary>sendReply / sendReplyAsync(body, contentType?, status?, headers?). shortcut: the async reply posts no
    /// NetReplyDoneEvent (the WebUI library ignores it); add it when a game waits for one.</summary>
    void SendReply(T3HttpReqObj r, int argc, bool async)
    {
        var body = NArg(0);
        var (data, sniffed) = body.T == T3Type.Int ? (StatusPage(body.N), "text/html") : body.T == T3Type.Nil ? ([], null) : Bytes(body);
        var type = body.T == T3Type.Int || argc < 2 || NArg(1).T == T3Type.Nil ? sniffed : ToText(NArg(1));
        if (type is not null && body.T != T3Type.Int && (Str(body) is not null || Get(body) is T3StrBufObj) && !type.Contains("charset", StringComparison.OrdinalIgnoreCase))
            type += "; charset=utf-8";
        var status = Status(argc > 2 ? NArg(2) : Val.Nil, body.T == T3Type.Int ? body.N : 200);
        var reply = Response(status, type, data, HeaderList(argc > 3 ? NArg(3) : Val.Nil), r);
        if (async) _ = Task.Run(() => { try { Write(r, reply); } catch (T3ThrowException) { } });
        else Write(r, reply);
    }

    /// <summary>Body bytes and the default MIME type: strings as UTF-8 text, ByteArray and Files by their first bytes.</summary>
    (byte[] Data, string? Type) Bytes(Val v)
    {
        if ((Str(v) ?? (Get(v) as T3StrBufObj)?.B.ToString()) is { } s) return (Encoding.UTF8.GetBytes(s), TextType(s));
        if (Get(v) is T3ByteObj ba) return ([.. ba.B], Sniff(ba.B));
        if (Get(v) is T3FileObj { S: { } st } f)
        {
            var ms = new MemoryStream();
            st.Position = 0; st.CopyTo(ms);   // the whole file, whatever the seek position; ends at end of file like the reference
            var d = ms.ToArray();
            return (d, f.Mode == 1 ? TextType(Encoding.UTF8.GetString(d, 0, Math.Min(d.Length, 512))) + "; charset=utf-8" : Sniff(d));
        }
        throw Fatal($"HTTPRequest reply body {Describe(v)} not supported");
    }

    /// <summary>Text bodies: HTML or XML by their start (after white space and &lt;!-- comments --&gt;), else plain text.</summary>
    internal static string TextType(string s)
    {
        var t = s.TrimStart();
        while (t.StartsWith("<!--", StringComparison.Ordinal) && t.IndexOf("-->", StringComparison.Ordinal) is var e and >= 0) t = t[(e + 3)..].TrimStart();
        return t.StartsWith("<html", StringComparison.OrdinalIgnoreCase) || System.Text.RegularExpressions.Regex.IsMatch(t, @"^<!doctype\s+html\s", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "text/html"
            : t.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ? "text/xml" : "text/plain";
    }

    internal static string Sniff(byte[] b) =>
        b.AsSpan().StartsWith((byte[])[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : b.AsSpan().StartsWith((byte[])[0x89, (byte)'P', (byte)'N', (byte)'G']) ? "image/png"
        : b.AsSpan().StartsWith("GIF87a"u8) || b.AsSpan().StartsWith("GIF89a"u8) ? "image/gif"
        : b.AsSpan().StartsWith("ID3"u8) || b.AsSpan().StartsWith((byte[])[0xFF, 0xFB]) ? "audio/mpeg"
        : b.AsSpan().StartsWith("OggS"u8) ? "application/ogg"
        : b.AsSpan().StartsWith("MThd"u8) ? "audio/midi"
        : "application/octet-stream";

    string Status(Val v, int def) => Str(v) is { } s ? s : $"{(v.T == T3Type.Int ? v.N : def)} {Reason(v.T == T3Type.Int ? v.N : def)}";

    static string Reason(int code) => code switch
    {
        200 => "OK", 201 => "Created", 204 => "No Content", 301 => "Moved Permanently", 302 => "Found", 304 => "Not Modified",
        400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed",
        406 => "Not Acceptable", 413 => "Request Entity Too Large", 500 => "Internal Server Error", 501 => "Not Implemented",
        503 => "Service Unavailable", _ => "Status",
    };

    static byte[] StatusPage(int code) => Encoding.UTF8.GetBytes($"<html><title>{code} {Reason(code)}</title><body><h1>{code} {Reason(code)}</h1></body></html>");

    List<string> HeaderList(Val v) => v.T == T3Type.Nil ? [] : [.. (Seq(v) ?? []).Select(ToText)];

    static byte[] Head(string status, string? type, long? length, List<string> headers, T3HttpReqObj? r, string? extra = null)
    {
        var h = new StringBuilder($"HTTP/1.1 {status}\r\n");
        if (type is not null) h.Append($"Content-Type: {type}\r\n");
        if (length is { } n) h.Append($"Content-Length: {n}\r\n");
        if (extra is not null) h.Append(extra).Append("\r\n");
        h.Append("Connection: close\r\n");
        foreach (var x in headers) h.Append(x).Append("\r\n");
        foreach (var c in r?.SetCookies ?? []) h.Append($"Set-Cookie: {c}\r\n");
        return Encoding.UTF8.GetBytes(h.Append("\r\n").ToString());
    }

    internal static byte[] Response(string status, string? type, byte[] body, List<string> headers, T3HttpReqObj? r = null) =>
        [.. Head(status, type, body.Length, headers, r), .. body];

    /// <summary>Writes to the client; a closed connection becomes SocketDisconnectException, which the WebUI library catches.</summary>
    void Write(T3HttpReqObj r, byte[] data, bool close = true)
    {
        if (r.Conn is not { } c) return;   // already answered
        try { c.GetStream().Write(data); }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            r.Conn = null; c.Dispose();
            throw NewException("TadsNet.SocketDisconnectException");
        }
        if (close) { r.Conn = null; c.Dispose(); }
    }

    internal static (string Path, List<(string Name, string Value)> Params) ParseQuery(string q)
    {
        var k = q.IndexOf('?');
        var path = Uri.UnescapeDataString(k < 0 ? q : q[..k]);
        return (path, k < 0 ? [] : ParseForm(q[(k + 1)..]));
    }

    static List<(string Name, string Value)> ParseForm(string s) =>
        [.. s.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.IndexOf('=') is var e and >= 0
            ? (Unescape(p[..e]), Unescape(p[(e + 1)..])) : (Unescape(p), ""))];

    static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));

    internal static IEnumerable<(string Name, string Value)> Cookies(T3HttpReqObj r) =>
        r.Headers.Where(h => h.Name.Equals("cookie", StringComparison.OrdinalIgnoreCase))
            .SelectMany(h => h.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(p => p.IndexOf('=') is var e and >= 0 ? (p[..e], p[(e + 1)..]) : (p, ""));

    /// <summary>getFormFields: url-encoded or multipart form bodies, nil for anything else. shortcut: uploaded files arrive as
    /// strings, not FileUpload objects; add those when a game takes uploads (WebUI file dialogs).</summary>
    Val FormFields(T3HttpReqObj r)
    {
        if (r.Body is null || ParseFormBody(Header(r, "content-type"), r.Body) is not { } fields) return Val.Nil;
        var t = new T3TableObj();
        foreach (var (k, v) in fields) t.Map[k] = (NewStr(k), NewStr(v));
        return NewObj(t);
    }

    /// <summary>Fields of a url-encoded or multipart form body; null for any other content type.</summary>
    internal static List<(string Name, string Value)>? ParseFormBody(string? type, byte[] body)
    {
        type ??= "";
        if (type.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
            return ParseForm(Encoding.UTF8.GetString(body));
        if (!type.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) || type.Split("boundary=") is not [_, var bnd]) return null;
        List<(string Name, string Value)> fields = [];
        foreach (var part in Encoding.UTF8.GetString(body).Split("--" + bnd.Trim('"')))
        {
            var sep = part.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (sep < 0) continue;
            var name = System.Text.RegularExpressions.Regex.Match(part[..sep], "name=\"([^\"]*)\"").Groups[1].Value;
            var value = part[(sep + 4)..];
            fields.Add((name, value.EndsWith("\r\n", StringComparison.Ordinal) ? value[..^2] : value));
        }
        return fields;
    }
}
