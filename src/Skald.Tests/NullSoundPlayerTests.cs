using Skald.IO;
using Xunit;

namespace Skald.Tests;

public sealed class NullSoundPlayerTests
{
    private readonly ISoundPlayer _sut = NullSoundPlayer.Instance;

    [Fact]
    public void IsAvailable_False() =>
        Assert.False(_sut.IsAvailable);

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(255)]
    public void Play_AlwaysOk(int number) =>
        Assert.True(_sut.Play(number, 255, 1).IsOk);

    [Theory]
    [InlineData(0)] [InlineData(3)]
    public void Stop_AlwaysOk(int number) =>
        Assert.True(_sut.Stop(number).IsOk);

    [Fact]
    public void Prepare_AlwaysOk() =>
        Assert.True(_sut.Prepare(5).IsOk);

    [Fact]
    public void Dispose_DoesNotThrow()
    {
        var ex = Record.Exception(() => _sut.Dispose());
        Assert.Null(ex);
    }
}
