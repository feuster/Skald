namespace Skald.Sound;

/// <summary>Pictures of any common format (JPEG, PNG, GIF, BMP) to RGBA, for TADS &lt;img&gt; resources.</summary>
public static class ImageDecoder
{
    /// <summary>RGBA pixels of the picture, or null when it cannot be decoded.</summary>
    public static PngDecoder.PngImage? Decode(byte[] data)
    {
        try
        {
            var img = StbImageSharp.ImageResult.FromMemory(data, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            return new PngDecoder.PngImage(img.Width, img.Height, img.Data);
        }
        catch { return null; }
    }

    /// <summary>Shrinks the picture to fit <paramref name="maxW"/> x <paramref name="maxH"/> (aspect kept, area average);
    /// a picture that fits is returned as it is.</summary>
    public static PngDecoder.PngImage Fit(PngDecoder.PngImage img, int maxW, int maxH)
    {
        var f = Math.Min(1.0, Math.Min(maxW / (double)img.Width, maxH / (double)img.Height));
        if (f >= 1.0) return img;
        int w = Math.Max(1, (int)(img.Width * f)), h = Math.Max(1, (int)(img.Height * f));
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            int y0 = y * img.Height / h, y1 = Math.Max(y0 + 1, (y + 1) * img.Height / h);
            for (var x = 0; x < w; x++)
            {
                int x0 = x * img.Width / w, x1 = Math.Max(x0 + 1, (x + 1) * img.Width / w);
                long r = 0, g = 0, b = 0, a = 0, n = 0;
                for (var sy = y0; sy < y1; sy++)
                    for (var sx = x0; sx < x1; sx++, n++)
                    {
                        var p = (sy * img.Width + sx) * 4;
                        r += img.Pixels[p]; g += img.Pixels[p + 1]; b += img.Pixels[p + 2]; a += img.Pixels[p + 3];
                    }
                var o = (y * w + x) * 4;
                px[o] = (byte)(r / n); px[o + 1] = (byte)(g / n); px[o + 2] = (byte)(b / n); px[o + 3] = (byte)(a / n);
            }
        }
        return new PngDecoder.PngImage(w, h, px);
    }

    /// <summary>The top-left <paramref name="maxW"/> x <paramref name="maxH"/> pixels (no scaling); a picture that fits is returned as it is.</summary>
    public static PngDecoder.PngImage Crop(PngDecoder.PngImage img, int maxW, int maxH)
    {
        int w = Math.Clamp(maxW, 1, img.Width), h = Math.Clamp(maxH, 1, img.Height);
        if (w == img.Width && h == img.Height) return img;
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++) Array.Copy(img.Pixels, y * img.Width * 4, px, y * w * 4, w * 4);
        return new PngDecoder.PngImage(w, h, px);
    }
}
