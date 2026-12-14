using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Skald.IO;
using Skald.Web;
using Xunit;

namespace Skald.Tests;

/// <summary>TADS banners in the browser: pictures above the main text travel with the upper-window message.</summary>
public sealed class WebBannerTests
{
    /// <summary>Text payloads of the server frames written to the stream (unmasked, single frame each).</summary>
    static List<JsonElement> Messages(byte[] b)
    {
        var res = new List<JsonElement>();
        for (var i = 0; i + 2 <= b.Length;)
        {
            long len = b[i + 1] & 0x7F; var at = i + 2;
            if (len == 126) { len = b[at] << 8 | b[at + 1]; at += 2; }
            else if (len == 127) { len = 0; for (var k = 0; k < 8; k++) len = len << 8 | b[at + k]; at += 8; }
            if ((b[i] & 0x0F) == 1) res.Add(JsonDocument.Parse(Encoding.UTF8.GetString(b, at, (int)len)).RootElement.Clone());
            i = at + (int)len;
        }
        return res;
    }

    [Fact]
    public void UpperWindowPicture_SentWithPositionAndDataUrlOnlyOnce()
    {
        var stream = new MemoryStream();
        using var ws = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
        var io = new WebSocketIO(ws);
        io.SplitWindow(4);
        var png = PngDecoderTests.BuildIndexedPng(1, 1, 8, [0], [((byte)255, (byte)0, (byte)0)]);
        ScreenRow Status() => new(4, 1, [new ScreenRun("Status", ZColor.Default, ZColor.Default, TextStyle.Roman)]);
        for (var frame = 0; frame < 2; frame++)
        {
            io.DrawCellPicture(1, 1, 80, 3, png, "pic.png");
            io.DrawScreenRows([Status()]);
        }
        io.DrawScreenRows([Status()]);   // a frame without the picture removes it
        var upper = Messages(stream.ToArray()).Where(m => m.GetProperty("type").GetString() == "upper-window").ToList();
        Assert.Equal(3, upper.Count);
        var p = upper[0].GetProperty("pictures")[0];
        Assert.Equal((0, 0, 80, 3, "pic.png"), (p.GetProperty("row").GetInt32(), p.GetProperty("col").GetInt32(),
            p.GetProperty("cols").GetInt32(), p.GetProperty("rows").GetInt32(), p.GetProperty("name").GetString()));
        Assert.StartsWith("data:image/png", p.GetProperty("image").GetString());
        Assert.Equal(JsonValueKind.Null, upper[1].GetProperty("pictures")[0].GetProperty("image").ValueKind);
        Assert.Equal(JsonValueKind.Null, upper[2].GetProperty("pictures").ValueKind);
    }
}
