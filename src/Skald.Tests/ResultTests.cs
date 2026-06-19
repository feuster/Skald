using Xunit;

namespace Skald.Tests;

public sealed class ResultTests
{
    [Fact]
    public void Ok_IsOk_True() =>
        Assert.True(Result.Ok().IsOk);

    [Fact]
    public void Fail_IsOk_False() =>
        Assert.False(Result.Fail("oops").IsOk);

    [Fact]
    public void Fail_HasErrorMessage() =>
        Assert.Equal("oops", Result.Fail("oops").Error);

    [Fact]
    public void Generic_Ok_Value() =>
        Assert.Equal(42, Result<int>.Ok(42).Value);

    [Fact]
    public void Generic_Map_TransformsValue()
    {
        var r = Result<int>.Ok(10).Map(x => x * 2);
        Assert.True(r.IsOk);
        Assert.Equal(20, r.Value);
    }

    [Fact]
    public void Generic_Map_PropagatesError()
    {
        var r = Result<int>.Fail("bad").Map(x => x * 2);
        Assert.False(r.IsOk);
        Assert.Equal("bad", r.Error);
    }

    [Fact]
    public void OrDefault_ReturnsValueWhenOk() =>
        Assert.Equal(5, Result<int>.Ok(5).OrDefault(99));

    [Fact]
    public void OrDefault_ReturnsFallbackWhenFail() =>
        Assert.Equal(99, Result<int>.Fail("x").OrDefault(99));

    [Fact]
    public void OnError_InvokedOnFailure()
    {
        var logged = new List<string>();
        Result.Fail("err").OnError(logged.Add);
        Assert.Contains("err", logged);
    }

    [Fact]
    public void OnError_NotInvokedOnSuccess()
    {
        var logged = new List<string>();
        Result.Ok().OnError(logged.Add);
        Assert.Empty(logged);
    }
}
