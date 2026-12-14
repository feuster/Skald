namespace Skald.Sound;

/// <summary>Volume envelope of a TADS sound (&lt;sound fadein/fadeout&gt;): fade in at the start, fade out before the end of the
/// last repetition, and fade out when stopped. Times in seconds; <paramref name="total"/> &lt; 0 = loops until stopped.</summary>
public sealed class FadeEnvelope(double fadeIn, double fadeOut, double total)
{
    double _stopAt = -1, _stopLen;

    public double FadeOut => fadeOut;

    /// <summary>Fades out over <paramref name="seconds"/> from play time <paramref name="at"/> (0 = silent at once).</summary>
    public void StopAt(double at, double seconds) { _stopLen = seconds; _stopAt = at; }

    /// <summary>Gain 0..1 at play time <paramref name="t"/>.</summary>
    public double Gain(double t)
    {
        var g = fadeIn > 0 ? Math.Min(1, t / fadeIn) : 1;
        if (total >= 0 && fadeOut > 0) g = Math.Min(g, Math.Clamp((total - t) / fadeOut, 0, 1));
        if (_stopAt >= 0) g = Math.Min(g, _stopLen > 0 ? Math.Clamp(1 - (t - _stopAt) / _stopLen, 0, 1) : 0);
        return Math.Max(0, g);
    }
}
