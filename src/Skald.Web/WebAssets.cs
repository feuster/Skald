namespace Skald.Web;

/// <summary>Embedded branding images (generated from assets\ by assets\make-assets.py).</summary>
public static class WebAssets
{
    public static byte[] Banner  { get; } = Load("Skald.banner.png");
    public static byte[] BannerAnimated { get; } = Load("Skald.banner_animated.png");   // APNG above the carousel
    public static byte[] Favicon { get; } = Load("Skald.favicon.png");
    public static byte[] Icon    { get; } = Load("Skald.icon.png");   // carousel card without a title picture

    private static byte[] Load(string name)
    {
        using var s = typeof(WebAssets).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource {name} missing");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
