namespace Skald.Tads;

/// <summary>A &lt;sound&gt; tag for <see cref="TadsSoundQueue"/>: the sound to play (<see cref="Sound"/>), its SEQUENCE
/// (replace, random, cycle), INTERRUPT, and whether FADEIN/FADEOUT were given as "crossfade,seconds".</summary>
internal sealed record QueuedSound(TadsSound Sound, string Sequence = "replace", bool Interrupt = false, bool CrossIn = false, bool CrossOut = false);

/// <summary>
/// HTML TADS sound layers: within a layer sounds are queued and play one after another; INTERRUPT and CANCEL cut the current
/// one short (with the fade-out of the new tag). After a sound, SEQUENCE=CYCLE puts it back at the end of the queue,
/// SEQUENCE=RANDOM keeps it for a random replay when the queue is empty, SEQUENCE=REPLACE (default) drops it; a REPLACE
/// sound removes the sounds queued before it when it starts. Crossfades start the next sound while the current one fades.
/// The host only gets play and stop commands (<see cref="TadsSound"/>; Data null = stop that layer, fading over FadeOut).
/// shortcut: the end of a sound is computed from its length, not reported by the host (decoding delays shift it slightly);
/// sounds of unknown length (MIDI) are replaced by the next one at once; RANDOM=percent and remaining REPEAT counts are ignored.
/// </summary>
internal sealed class TadsSoundQueue(Action<TadsSound> host, Func<byte[], double?> length, Func<double> clock, Random? random = null)
{
    sealed class Entry(QueuedSound q, int seq, double len)
    {
        public readonly QueuedSound Q = q;
        public readonly int Seq = seq;
        public readonly double Len = len;   // one pass in seconds; < 0 = unknown
        public double End => Q.Sound.Repeats == 0 || Len < 0 ? double.PositiveInfinity : Len * Q.Sound.Repeats;
    }

    sealed class Layer
    {
        public Entry? Cur;
        public double Start, Free;          // Free: a cancel's fade-out ends (the next sound waits for it)
        public readonly List<Entry> Queue = [], Pool = [];
    }

    readonly object _lock = new();
    readonly Dictionary<string, Layer> _layers = [];
    readonly Random _random = random ?? new Random();
    int _seq;

    /// <summary>True while a layer plays or waits: the host should call <see cref="Tick"/> regularly.</summary>
    public bool Busy { get { lock (_lock) return _layers.Values.Any(l => l.Cur is not null || l.Queue.Count > 0); } }

    public void Add(QueuedSound q)
    {
        lock (_lock)
        {
            var name = q.Sound.Layer ?? "foreground";
            var layer = _layers.TryGetValue(name, out var l) ? l : _layers[name] = new Layer();
            var e = new Entry(q, ++_seq, q.Sound.Data is { } d ? length(d) ?? -1 : -1);
            if (layer.Cur is { } cur && (q.Interrupt || cur.Len < 0))
            {
                host(new TadsSound(name, "", null, 0, 0, FadeOut: q.CrossIn ? q.Sound.FadeIn : 0));
                layer.Cur = null;
                Start(name, layer, e);
                return;
            }
            layer.Queue.Add(e);
            TickLayer(name, layer);
        }
    }

    /// <summary>CANCEL (layer null = all): stops the current sound, fading over <paramref name="fadeOut"/> seconds, and empties
    /// the queue; without crossfade the next sound waits until the fade-out is over.</summary>
    public void Cancel(string? layer, double fadeOut, bool cross)
    {
        lock (_lock)
        {
            foreach (var (name, l) in _layers.Where(p => layer is null || p.Key == layer))
            {
                if (l.Cur is not null) { host(new TadsSound(name, "", null, 0, 0, FadeOut: fadeOut)); l.Free = cross ? 0 : clock() + fadeOut; }
                l.Cur = null;
                l.Queue.Clear();
                l.Pool.Clear();
            }
        }
    }

    /// <summary>Starts the next sound of each layer whose current one is over (or fading out with a crossfade).</summary>
    public void Tick()
    {
        lock (_lock) foreach (var (name, l) in _layers) TickLayer(name, l);
    }

    void TickLayer(string name, Layer l)
    {
        var now = clock();
        if (now < l.Free) return;
        if (l.Cur is { } cur)
        {
            var next = l.Queue.FirstOrDefault();
            var again = next is not null || l.Pool.Count > 0 || cur.Q.Sequence != "replace";   // something follows
            // overlap: the current sound's crossfade-out, or the next one's crossfade-in (the current one then fades as long)
            var overlap = !again ? 0 : cur.Q.CrossOut ? cur.Q.Sound.FadeOut : (next ?? cur).Q.CrossIn ? (next ?? cur).Q.Sound.FadeIn : 0;
            if (now < l.Start + cur.End - overlap) return;
            l.Cur = null;
            if (cur.Q.Sequence == "cycle") l.Queue.Add(cur);
            else if (cur.Q.Sequence == "random") l.Pool.Add(cur);
            if (overlap > 0 && !cur.Q.CrossOut && now < l.Start + cur.End)
                host(new TadsSound(name, "", null, 0, 0, FadeOut: overlap));   // crossfade-in: the current sound fades out meanwhile
        }
        Entry? e = null;
        if (l.Queue.Count > 0) { e = l.Queue[0]; l.Queue.RemoveAt(0); }
        else if (l.Pool.Count > 0) { e = l.Pool[_random.Next(l.Pool.Count)]; l.Pool.Remove(e); }
        if (e is not null) Start(name, l, e);
    }

    void Start(string name, Layer l, Entry e)
    {
        if (e.Q.Sequence == "replace") { l.Queue.RemoveAll(x => x.Seq < e.Seq); l.Pool.RemoveAll(x => x.Seq < e.Seq); }
        l.Cur = e;
        l.Start = clock();
        host(e.Q.Sound with { Layer = name });
    }
}
