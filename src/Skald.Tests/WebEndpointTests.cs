using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// HTTP endpoints of the web mode (Program.cs, see README "Web endpoints"): starts the built Skald.Terminal
/// with --web on a free port and checks status codes and content types. Skips when the build output is missing.
/// </summary>
public sealed class WebEndpointTests
{
    private readonly ITestOutputHelper _out;
    public WebEndpointTests(ITestOutputHelper output) => _out = output;

    /// <summary>Skald.Terminal build output next to this test build (bin/&lt;config&gt;/net10.0/&lt;rid&gt;/Skald[.exe]).</summary>
    private static string? ServerExe()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Skald.Terminal"))) dir = dir.Parent;
        var bin = dir is null ? null : Path.Combine(dir.FullName, "Skald.Terminal", "bin");
        if (bin is null || !Directory.Exists(bin)) return null;
        var name = OperatingSystem.IsWindows() ? "Skald.exe" : "Skald";
        return Directory.GetFiles(bin, name, SearchOption.AllDirectories)
            .Where(f => File.Exists(Path.ChangeExtension(f, ".dll")))   // build output (dll beside the apphost)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    [Fact(Timeout = 120_000)]
    public async Task Web_Endpoints_AnswerAsDocumented()
    {
        if (ServerExe() is not { } exe) { _out.WriteLine("SKIP: no Skald.Terminal build"); return; }
        int port = FreePort();
        var psi = new ProcessStartInfo(exe, $"--web --port {port}")
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        psi.Environment["SKALD_WEB_TIMEOUT"] = "180";   // server ends itself even if this test host dies before the finally below
        psi.Environment["SKALD_WEB_BIND"] = "127.0.0.1"; // loopback only: no Windows firewall prompt after each new build
        using var p = Process.Start(psi)!;
        p.OutputDataReceived += (_, _) => { };
        p.ErrorDataReceived  += (_, _) => { };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        try
        {
            // no proxy for loopback: the Windows proxy lookup (WinHttpGetProxyForUrl) crashed the test host with 0xC0000005
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(15) };
            var sw = Stopwatch.StartNew();
            while (true)
            {
                try { if ((await http.GetAsync("/play")).IsSuccessStatusCode) break; } catch (HttpRequestException) { }
                Assert.False(p.HasExited, "server exited during start");
                Assert.True(sw.Elapsed.TotalSeconds < 60, "server did not start");
                await Task.Delay(250);
            }

            async Task<HttpResponseMessage> Get(string url, HttpStatusCode status, string? type = null)
            {
                var r = await http.GetAsync(url);
                Assert.True(status == r.StatusCode, $"{url}: {r.StatusCode}");
                if (type is not null) Assert.StartsWith(type, r.Content.Headers.ContentType?.MediaType);
                return r;
            }

            var root = await Get("/", HttpStatusCode.Redirect);
            Assert.Equal("/play", root.Headers.Location?.ToString());

            var play = await Get("/play", HttpStatusCode.OK, "text/html");
            Assert.Contains("no-store", play.Headers.CacheControl?.ToString());
            Assert.Contains("function loadStrings", await play.Content.ReadAsStringAsync());

            using (var s = JsonDocument.Parse(await (await Get("/strings?lang=de", HttpStatusCode.OK, "application/json")).Content.ReadAsStringAsync()))
                Assert.Equal(JsonValueKind.Object, s.RootElement.ValueKind);
            using (var a = JsonDocument.Parse(await (await Get("/about", HttpStatusCode.OK, "application/json")).Content.ReadAsStringAsync()))
                Assert.Contains(a.RootElement.EnumerateObject(), pr => pr.Value.ValueKind == JsonValueKind.String && pr.Value.GetString()!.Contains('.'));   // version x.y.z

            using var games = JsonDocument.Parse(await (await Get("/games", HttpStatusCode.OK, "application/json")).Content.ReadAsStringAsync());
            Assert.Equal(JsonValueKind.Array, games.RootElement.ValueKind);
            using (var sv = JsonDocument.Parse(await (await Get("/saves", HttpStatusCode.OK, "application/json")).Content.ReadAsStringAsync()))
                Assert.Equal(JsonValueKind.Array, sv.RootElement.ValueKind);
            Assert.Equal("[]", await (await Get("/saves/no-such-game-xyz", HttpStatusCode.OK)).Content.ReadAsStringAsync());

            await Get("/gameinfo?game=no-such-game-xyz", HttpStatusCode.NotFound);
            await Get("/gameinfo?game=..%2F..%2FSkald", HttpStatusCode.NotFound);   // outside GAME
            await Get("/cover?game=no-such-game-xyz", HttpStatusCode.NotFound);
            await Get("/banner.png", HttpStatusCode.OK, "image/png");
            await Get("/banner_animated.png", HttpStatusCode.OK, "image/png");
            await Get("/favicon.png", HttpStatusCode.OK, "image/png");
            await Get("/icon.png", HttpStatusCode.OK, "image/png");
            await Get("/ws", HttpStatusCode.BadRequest);                               // only WebSocket upgrades

            // first game of the library: /gameinfo answers with a title
            if (games.RootElement.GetArrayLength() > 0)
            {
                var id = Uri.EscapeDataString(games.RootElement[0].GetString()!);
                using var gi = JsonDocument.Parse(await (await Get($"/gameinfo?game={id}", HttpStatusCode.OK, "application/json")).Content.ReadAsStringAsync());
                Assert.False(string.IsNullOrEmpty(gi.RootElement.GetProperty("title").GetString()));
            }
        }
        finally
        {
            if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(5000); }
        }
    }
}
