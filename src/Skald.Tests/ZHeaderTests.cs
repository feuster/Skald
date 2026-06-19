using Skald.Memory;
using Xunit;

namespace Skald.Tests;

public sealed class ZHeaderTests
{
    // Minimal valid v3 header (64 zero bytes with version set)
    private static byte[] MakeHeader(byte version = 3, ushort staticBase = 0x0100)
    {
        var data = new byte[64];
        data[0x00] = version;
        data[0x0E] = (byte)(staticBase >> 8);
        data[0x0F] = (byte)(staticBase & 0xFF);
        return data;
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(8)]
    public void Parse_SupportedVersions_Succeeds(byte version)
    {
        var data = new byte[256];
        data[0x00] = version;
        var r = ZHeader.Parse(data);
        Assert.True(r.IsOk);
        Assert.Equal(version, r.Value!.Version);
    }

    [Fact]
    public void Parse_Version7_Fails()
    {
        var data = new byte[64];
        data[0x00] = 7;
        var r = ZHeader.Parse(data);
        Assert.False(r.IsOk);
        Assert.Contains("7", r.Error);
    }

    [Fact]
    public void Parse_TooShort_Fails()
    {
        var r = ZHeader.Parse(new byte[32]);
        Assert.False(r.IsOk);
        Assert.Contains("short", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_UnknownVersion_Fails()
    {
        var data = new byte[64];
        data[0x00] = 9;
        var r = ZHeader.Parse(data);
        Assert.False(r.IsOk);
    }

    [Fact]
    public void StaticMemBase_ParsedCorrectly()
    {
        var data = MakeHeader(staticBase: 0x1234);
        // Pad to minimum story size
        Array.Resize(ref data, 256);
        var r = ZHeader.Parse(data);
        Assert.True(r.IsOk);
        Assert.Equal(0x1234, r.Value!.StaticMemBase);
    }

    [Fact]
    public void TranscriptOn_Bit0_Flags2()
    {
        var data = new byte[256];
        data[0x00] = 3;
        data[0x10] = 0x00;
        data[0x11] = 0x01; // Flags2 bit 0
        var r = ZHeader.Parse(data);
        Assert.True(r.IsOk);
        Assert.True(r.Value!.TranscriptOn);
    }

    [Fact]
    public void GameWantsSampledSound_Bit7_Flags2()
    {
        var data = new byte[256];
        data[0x00] = 3;
        data[0x10] = 0x00;
        data[0x11] = 0x80; // Flags2 bit 7
        var r = ZHeader.Parse(data);
        Assert.True(r.IsOk);
        Assert.True(r.Value!.GameWantsSampledSound);
    }

    [Fact]
    public void SerialNumber_ParsedAsAscii()
    {
        var data = new byte[256];
        data[0x00] = 3;
        var serial = "880101"u8.ToArray();
        serial.CopyTo(data, 0x12);
        var r = ZHeader.Parse(data);
        Assert.True(r.IsOk);
        Assert.Equal("880101", r.Value!.SerialNumber);
    }
}
