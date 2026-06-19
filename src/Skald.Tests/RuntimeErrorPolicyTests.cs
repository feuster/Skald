using Skald.Config;
using Xunit;

namespace Skald.Tests;

public sealed class RuntimeErrorPolicyTests
{
    [Fact]
    public void None_AlwaysSucceeds()
    {
        var log = new List<string>();
        var p = new RuntimeErrorPolicy(ErrorLevel.None, log.Add);
        Assert.True(p.Handle("x").IsOk);
        Assert.Empty(log);
    }

    [Fact]
    public void Fatal_ReturnsFail()
    {
        var p = new RuntimeErrorPolicy(ErrorLevel.Fatal, _ => { });
        Assert.False(p.Handle("fatal error").IsOk);
    }

    [Fact]
    public void Once_LogsFirstErrorOnly()
    {
        var log = new List<string>();
        var p = new RuntimeErrorPolicy(ErrorLevel.Once, log.Add);
        p.Handle("first");
        p.Handle("second");
        Assert.Single(log);
        Assert.Equal("first", log[0]);
    }

    [Fact]
    public void All_LogsEveryError()
    {
        var log = new List<string>();
        var p = new RuntimeErrorPolicy(ErrorLevel.All, log.Add);
        p.Handle("a");
        p.Handle("b");
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void Once_StillReturnsOk_AfterFirstError()
    {
        var p = new RuntimeErrorPolicy(ErrorLevel.Once, _ => { });
        p.Handle("first");
        Assert.True(p.Handle("second").IsOk);
    }
}
