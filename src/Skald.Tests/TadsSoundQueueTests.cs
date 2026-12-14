using System.Globalization;
using Skald.Tads;
using Xunit;

namespace Skald.Tests;

/// <summary>HTML TADS sound layers (TadsSoundQueue) with a fake clock: queueing, SEQUENCE, INTERRUPT, CANCEL and crossfades.</summary>
public sealed class TadsSoundQueueTests
{
    double _now;
    readonly List<string> _log = [];
    readonly TadsSoundQueue _q;

    public TadsSoundQueueTests() =>
        _q = new TadsSoundQueue(
            s => _log.Add(s.Data is null ? $"stop {s.Layer} {s.FadeOut.ToString(CultureInfo.InvariantCulture)}" : $"play {s.Layer} {s.Name}"),
            d => d.Length == 0 ? null : d.Length, () => _now);   // test data: length in seconds = byte count, empty = unknown

    static QueuedSound S(string name, int seconds, string layer = "background", string sequence = "replace", bool interrupt = false,
        int repeats = 1, double fadeIn = 0, double fadeOut = 0, bool crossIn = false, bool crossOut = false) =>
        new(new TadsSound(layer, name, new byte[seconds], repeats, 100, fadeIn, fadeOut), sequence, interrupt, crossIn, crossOut);

    void At(double t) { _now = t; _q.Tick(); }

    [Fact]
    public void SoundsInALayerPlayOneAfterAnother()
    {
        _q.Add(S("a", 10, repeats: 2));
        _q.Add(S("b", 5));
        _q.Add(S("fx", 1, layer: "foreground"));   // other layers play at once
        At(19.9);
        Assert.Equal(["play background a", "play foreground fx"], _log);
        At(20);
        Assert.Equal("play background b", _log[^1]);
        At(30);
        Assert.Equal(3, _log.Count);
        Assert.False(_q.Busy);
    }

    [Fact]
    public void Cycle_PlaysAgainUntilAReplaceSoundStarts()
    {
        _q.Add(S("music", 10, sequence: "cycle"));
        At(10); At(20);
        Assert.Equal(["play background music", "play background music", "play background music"], _log);
        _q.Add(S("other", 5));   // queued; when it starts, the cycling sound queued before it is dropped
        At(30); At(35); At(50);
        Assert.Equal(["play background music", "play background music", "play background music", "play background other"], _log);
    }

    [Fact]
    public void Random_ReplaysFromThePoolWhenTheQueueIsEmpty()
    {
        _q.Add(S("r1", 10, sequence: "random"));
        At(10);
        Assert.Equal(["play background r1", "play background r1"], _log);
    }

    [Fact]
    public void Interrupt_StopsTheCurrentSoundAtOnce_WithCrossfadeItFades()
    {
        _q.Add(S("a", 10));
        _q.Add(S("b", 10, interrupt: true));
        _q.Add(S("c", 10, interrupt: true, fadeIn: 2, crossIn: true));
        Assert.Equal(["play background a", "stop background 0", "play background b", "stop background 2", "play background c"], _log);
    }

    [Fact]
    public void Cancel_FadesOut_NextSoundWaitsForTheFade()
    {
        _q.Add(S("a", 10));
        _q.Add(S("queued", 10));
        _q.Cancel("background", 1.5, cross: false);
        _q.Add(S("b", 10));
        At(1.4);
        Assert.Equal(["play background a", "stop background 1.5"], _log);   // the queue was emptied
        At(1.5);
        Assert.Equal("play background b", _log[^1]);
    }

    [Fact]
    public void Crossfades_StartTheNextSoundEarly()
    {
        _q.Add(S("a", 10, fadeOut: 2, crossOut: true));
        _q.Add(S("b", 10, fadeIn: 3, crossIn: true));
        At(7.9);
        Assert.Single(_log);
        At(8);   // a's crossfade-out
        Assert.Equal("play background b", _log[^1]);
        _q.Add(S("c", 10, fadeIn: 3, crossIn: true));
        At(14.9);
        Assert.Equal(2, _log.Count);
        At(15);  // c's crossfade-in: b fades out meanwhile
        Assert.Equal(["stop background 3", "play background c"], _log[^2..]);
    }

    [Fact]
    public void UnknownLength_IsReplacedByTheNextSound()
    {
        _q.Add(S("midi", 0));
        _q.Add(S("b", 10));
        Assert.Equal(["play background midi", "stop background 0", "play background b"], _log);
    }
}
