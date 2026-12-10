using System.Net.WebSockets;
using System.Reflection;
using Skald.Web;
using Xunit;

namespace Skald.Tests;

/// <summary>V6 web canvas: word wrap at the sentence space (ZSCII 11 = two spaces, Frotz drops the whole gap at a wrap).</summary>
public sealed class WebGraphicWrapTests
{
    private static List<string> Texts(WebGraphicIO io)
    {
        io.Print("\n");   // NewLine flushes the pending text run
        var ops = (List<string>)typeof(WebGraphicIO).GetField("_ops", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(io)!;
        return ops.Where(o => o.StartsWith("T\t")).Select(o => o.Split('\t')).Select(p => $"{p[1]}:{p[^1]}").ToList();
    }

    [Theory]
    [InlineData(0)]   // "end." fills the line: the first space wraps, the second must not start the next line
    [InlineData(1)]   // first space still fits: the second wraps
    public void SentenceSpaceAtWrap_NextLineStartsWithWord(int shorter)
    {
        using var ws = WebSocket.CreateFromStream(new MemoryStream(), isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
        var io = new WebGraphicIO(ws);
        io.SetTextStyle((Skald.IO.TextStyle)8);   // fixed pitch: every character is CellW wide, no client metrics needed
        io.Print(new string('a', io.ScreenWidth - 4 - shorter) + "end.  Next");
        var texts = Texts(io);
        Assert.Contains("0:Next", texts);
        Assert.DoesNotContain(texts, t => t.StartsWith("0: "));
    }
}
