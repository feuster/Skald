using Skald;
using Skald.IO;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

[Collection(nameof(ZorkZeroWalkthroughTests))]
public sealed class SherlockSoundTests(ITestOutputHelper output)
{
    private sealed class Recorder : ISoundPlayer
    {
        public readonly List<(int n, int vol, int rep)> Played = [];
        public bool IsTlhMode { get; set; }
        public bool IsAvailable => true;
        public Result Play(int n, int vol, int rep) { Played.Add((n, vol, rep)); return Result.Ok(); }
        public Result Stop(int n) => Result.Ok();
        public Result Prepare(int n) => Result.Ok();
        public void Dispose() { }
    }

    [Fact]
    public void Sherlock_WaitUntil6_PlaysChimes()
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "GAME", "Sherlock.z5"))) return;
        var t = new SherlockWalkthroughTests(output);
        var rec = new Recorder();
        var (tr, err) = t.Play(["wait until 6", "!", "!", "!"], rec);
        output.WriteLine($"err={err} played={string.Join(" ", rec.Played)}");
        Assert.Contains((17, 3, 6), rec.Played);   // six chimes at volume 3 of 8 (Standard §9: 1..8, not 0..255)
    }
}
