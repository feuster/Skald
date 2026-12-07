using SharpScaler;
using SharpScaler.Hqx;
using SharpScaler.Xbrz;

namespace Skald.Sound;

/// <summary>One selectable pixel-art scaler (a SharpScaler algorithm family) for pictures.</summary>
public sealed record PictureScalerInfo(string Id, string DisplayName, string[] ScalerIds);

/// <summary>
/// Pixel-art upscaling of game pictures with the SharpScaler library (https://github.com/feuster/SharpScaler),
/// shared by the terminal (Sixel) and the web (canvas) renderer. A family such as "xbrz" maps to the SharpScaler
/// scalers xbrz2x..xbrz6x; <see cref="Apply"/> picks the factor that fits the target size. Console-free and pure.
/// </summary>
public static class PictureScaler
{
    /// <summary>Config/CLI id for "no scaler".</summary>
    public const string Off = "off";

    private const int MaxAnyFactor = 4;     // depixel supports any factor but is slow: cap it
    private const double MinRatio = 1.5;    // below this the target is too close to native size to be worth a pass

    /// <summary>All selectable scaler families (without "off"), in menu order.</summary>
    public static IReadOnlyList<PictureScalerInfo> Families { get; } = new[]
    {
        new PictureScalerInfo("scale2x", "Scale2x",       new[] { "scale2x", "scale3x", "scale4x" }),
        new PictureScalerInfo("mmpx",    "MMPX",          new[] { "mmpx", "mmpx4x" }),
        new PictureScalerInfo("scalefx", "ScaleFX",       new[] { "scalefx", "scalefx9x" }),
        new PictureScalerInfo("depixel", "Depixelizing",  new[] { "depixel" }),
        new PictureScalerInfo("hqx",     "hqx",           new[] { "hq2x", "hq3x", "hq4x" }),
        new PictureScalerInfo("xbrz",    "xBRZ",          new[] { "xbrz2x", "xbrz3x", "xbrz4x", "xbrz5x", "xbrz6x" }),
    };

    private static readonly Lazy<AlgorithmRegistry> Registry = new(() =>
        XbrzScalers.Register(HqxScalers.Register(AlgorithmRegistry.CreateDefault())));

    /// <summary>Returns the canonical family id for a config/CLI value, or <see cref="Off"/> if null, empty, "off" or unknown.</summary>
    public static string Normalize(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return Off;
        var f = Families.FirstOrDefault(x => x.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase));
        return f?.Id ?? Off;
    }

    /// <summary>Display name of a family id ("off" and unknown ids return the id itself).</summary>
    public static string DisplayName(string? id)
        => Families.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? Off;

    /// <summary>
    /// Upscales <paramref name="img"/> towards <paramref name="targetW"/> x <paramref name="targetH"/> with the family
    /// <paramref name="id"/>. One pass with the largest supported integer factor not above the target ratio (or, if the
    /// family has none that small, its smallest factor up to the next integer); the caller resizes the remainder.
    /// Returns <paramref name="img"/> itself when the scaler is off or no pass is worthwhile.
    /// </summary>
    public static PngDecoder.PngImage Apply(PngDecoder.PngImage img, string? id, int targetW, int targetH)
    {
        var family = Families.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (family is null || img.Width < 1 || img.Height < 1) return img;
        var ratio = Math.Min(targetW / (double)img.Width, targetH / (double)img.Height);
        if (ratio < MinRatio) return img;
        var pick = Pick(family, ratio);
        if (pick is null) return img;
        var (scaler, factor) = pick.Value;

        var src = new Rgba32[img.Width * img.Height];
        for (int i = 0, p = 0; i < src.Length; i++, p += 4)
            src[i] = new Rgba32(img.Pixels[p], img.Pixels[p + 1], img.Pixels[p + 2], img.Pixels[p + 3]);
        var res = scaler.Scale(new PixelImage(img.Width, img.Height, src), factor);

        var px = new byte[res.Width * res.Height * 4];
        var span = res.AsReadOnlySpan();
        for (int i = 0, p = 0; i < span.Length; i++, p += 4)
        { px[p] = span[i].R; px[p + 1] = span[i].G; px[p + 2] = span[i].B; px[p + 3] = span[i].A; }
        return new PngDecoder.PngImage(res.Width, res.Height, px);
    }

    private static (IScaler Scaler, int Factor)? Pick(PictureScalerInfo family, double ratio)
    {
        var scalers = family.ScalerIds.Select(Registry.Value.GetScaler).ToArray();
        int floor = Math.Min((int)Math.Floor(ratio), 16), ceil = Math.Min((int)Math.Ceiling(ratio), 16);
        for (var f = floor; f >= 2; f--)
        {
            if (f > MaxAnyFactor && scalers.Length == 1) continue;   // "any factor" scaler: capped
            var s = scalers.FirstOrDefault(x => x.SupportsFactor(f));
            if (s is not null) return (s, f);
        }
        for (var f = 2; f <= ceil; f++)
        {
            var s = scalers.FirstOrDefault(x => x.SupportsFactor(f));
            if (s is not null) return (s, f);
        }
        return null;
    }
}
