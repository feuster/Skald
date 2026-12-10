using System.Diagnostics;
using Skald.Web;
using Xunit;

namespace Skald.Tests;

/// <summary>The browser client script must at least parse: one syntax error disables the whole page (game list, carousel, input).</summary>
public sealed class WebClientScriptTests
{
    [Fact]
    public void ClientScript_HasNoSyntaxError()
    {
        var page = ClientHtml.Page;
        int s = page.IndexOf("<script>", StringComparison.Ordinal), e = page.LastIndexOf("</script>", StringComparison.Ordinal);
        Assert.True(s >= 0 && e > s);
        var js = Path.Combine(Path.GetTempPath(), $"skald-client-{Guid.NewGuid():N}.js");
        File.WriteAllText(js, page[(s + 8)..e]);
        try
        {
            Process? p;
            try { p = Process.Start(new ProcessStartInfo("node", ["--check", js]) { RedirectStandardError = true, UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { return; }   // shortcut: Node.js not installed -> only the structural checks below run
            using var _ = p;
            if (!p!.WaitForExit(30_000)) { p.Kill(entireProcessTree: true); Assert.Fail("node --check did not finish within 30 s"); }
            Assert.True(p.ExitCode == 0, p.StandardError.ReadToEnd());
        }
        finally { File.Delete(js); }
    }

    [Theory]
    [InlineData("id=\"car-track\"")]      // game carousel
    [InlineData("id=\"library-btn\"")]    // back to the carousel while a game runs
    [InlineData("skald.lastGame")]        // remembered selection
    [InlineData("/icon.png")]             // card picture fallback
    public void ClientPage_ContainsCarouselParts(string part) => Assert.Contains(part, ClientHtml.Page);
}
