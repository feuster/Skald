namespace Skald.Glulx;

/// <summary>A picture of the game's Blorb: the original bytes (PNG/JPEG) and the decoded RGBA pixels (straight alpha, top-down).</summary>
public sealed record GlkImage(byte[] Data, int Width, int Height, byte[] Rgba);

/// <summary>Glk graphics: graphics windows (an RGBA canvas per window) and images in text buffer windows.</summary>
public sealed partial class GlkHost
{
    /// <summary>Virtual pixel size of a character cell: graphics windows are laid out in cells, their pixel size is cells times this.</summary>
    public const int CellW = 10, CellH = 20;

    /// <summary>Picture resource by number (null = no such picture). Unset: no graphics (gestalt says so).</summary>
    public Func<uint, GlkImage?>? ImageSource { get; set; }

    /// <summary>A picture drawn into a text buffer window (the resource bytes), at the current text position. Unset: dropped.</summary>
    public Action<byte[]>? OnImage { get; set; }
    /// <summary>Like <see cref="OnImage"/> with the Glk image alignment (1 inline up, 2 down, 3 centre, 4 left margin, 5 right margin); used instead of it when set.</summary>
    public Action<byte[], int>? OnImageAligned { get; set; }
    /// <summary>The game ended the text flow around margin images (glk_window_flow_break).</summary>
    public Action? OnFlowBreak { get; set; }

    /// <summary>A graphics window changed: its pixels (RGBA, top-down), width and height, called by <see cref="Flush"/>. Unset: dropped.</summary>
    public Action<byte[], int, int, uint>? OnCanvas { get; set; }   // pixels, width, height, window id

    bool Graphics => ImageSource is not null && OnCanvas is not null;

    GlkImage? Image(uint n) => ImageSource?.Invoke(n);

    uint ImageInfo(uint image, uint wRef, uint hRef)
    {
        if (Image(image) is not { } img) return 0;
        Ref(wRef, (uint)img.Width);
        Ref(hRef, (uint)img.Height);
        return 1;
    }

    uint DrawImage(GlkWindow? w, uint image, int v1, int v2, int dw, int dh)
    {
        if (w is null || Image(image) is not { } img) return 0;
        if (dw <= 0) dw = img.Width;
        if (dh <= 0) dh = img.Height;
        if (w.Type == 5)
        {
            EnsureCanvas(w);
            Blit(w, img, v1, v2, dw, dh);
            w.CanvasDirty = true;
            return 1;
        }
        if (w.Type == 3 && w == MainWindow && OnImage is not null)
        {
            FlushMain();
            ShowMainPicture(img.Data, (int)v1);
            return 1;
        }
        return 0;
    }

    // glk_image_draw_scaled_ext rules (glk.h): width 1 orig / 2 fixed / 3 ratio, height 4 orig / 8 fixed / 12 aspect ratio
    uint DrawImageExt(GlkWindow? w, uint image, int v1, int v2, uint width, uint height, uint rule, uint maxWidth)
    {
        if (w is null || Image(image) is not { } img) return 0;
        var winW = w.Type == 5 ? w.W * CellW : Math.Max(1, w.W) * CellW;
        double dw = (rule & 3) switch { 2 => width, 3 => winW * width / 65536.0, _ => img.Width };
        double dh = (rule & 12) switch { 8 => height, 12 => dw * img.Height / img.Width * height / 65536.0, _ => dw * img.Height / img.Width };
        if (w.Type != 5 && maxWidth != 0 && dw > winW * maxWidth / 65536.0) { var f = winW * maxWidth / 65536.0 / dw; dw *= f; dh *= f; }
        return DrawImage(w, image, v1, v2, Math.Max(1, (int)dw), Math.Max(1, (int)dh));
    }

    void EnsureCanvas(GlkWindow w)
    {
        int pw = Math.Max(0, w.W * CellW), ph = Math.Max(0, w.H * CellH);
        if (w.PW == pw && w.PH == ph && w.Pix.Length == pw * ph * 4) return;
        w.PW = pw; w.PH = ph;
        w.Pix = new byte[pw * ph * 4];
        FillAll(w);
        w.CanvasDirty = true;
    }

    static void SetPixel(byte[] pix, int i, uint rgb, byte a = 255)
    {
        pix[i] = (byte)(rgb >> 16); pix[i + 1] = (byte)(rgb >> 8); pix[i + 2] = (byte)rgb; pix[i + 3] = a;
    }

    void FillAll(GlkWindow w)
    {
        for (var i = 0; i + 3 < w.Pix.Length; i += 4) SetPixel(w.Pix, i, w.Background);
    }

    void FillRect(GlkWindow? w, uint rgb, int left, int top, int width, int height)
    {
        if (w is not { Type: 5 }) return;
        EnsureCanvas(w);
        for (var y = Math.Max(0, top); y < Math.Min(w.PH, (long)top + height); y++)
            for (var x = Math.Max(0, left); x < Math.Min(w.PW, (long)left + width); x++) SetPixel(w.Pix, (y * w.PW + x) * 4, rgb);
        w.CanvasDirty = true;
    }

    void SetBackground(GlkWindow? w, uint rgb)
    {
        if (w is { Type: 5 }) w.Background = rgb & 0xFFFFFF;
    }

    /// <summary>Draws the picture scaled to dw x dh with its top-left corner at (x, y); bilinear sampling, alpha over the canvas.</summary>
    static void Blit(GlkWindow w, GlkImage img, int x0, int y0, int dw, int dh)
    {
        for (var dy = 0; dy < dh; dy++)
        {
            var y = y0 + dy;
            if (y < 0 || y >= w.PH) continue;
            var sy = Math.Clamp((dy + 0.5) * img.Height / dh - 0.5, 0, img.Height - 1);
            int ya = (int)sy, yb = Math.Min(img.Height - 1, ya + 1);
            var fy = sy - ya;
            for (var dx = 0; dx < dw; dx++)
            {
                var x = x0 + dx;
                if (x < 0 || x >= w.PW) continue;
                var sx = Math.Clamp((dx + 0.5) * img.Width / dw - 0.5, 0, img.Width - 1);
                int xa = (int)sx, xb = Math.Min(img.Width - 1, xa + 1);
                var fx = sx - xa;
                var o = (y * w.PW + x) * 4;
                double a = Sample(img, xa, xb, ya, yb, fx, fy, 3) / 255.0;
                for (var c = 0; c < 3; c++)
                    w.Pix[o + c] = (byte)Math.Round(Sample(img, xa, xb, ya, yb, fx, fy, c) * a + w.Pix[o + c] * (1 - a));
                w.Pix[o + 3] = 255;
            }
        }
    }

    static double Sample(GlkImage img, int xa, int xb, int ya, int yb, double fx, double fy, int c)
    {
        double P(int x, int y) => img.Rgba[(y * img.Width + x) * 4 + c];
        return (P(xa, ya) * (1 - fx) + P(xb, ya) * fx) * (1 - fy) + (P(xa, yb) * (1 - fx) + P(xb, yb) * fx) * fy;
    }

    void FlushCanvases()
    {
        foreach (var w in windows.Values.Where(w => w.Type == 5 && w.CanvasDirty).OrderBy(w => w.Id).ToList())
        {
            w.CanvasDirty = false;
            if (w.PW > 0 && w.PH > 0) OnCanvas?.Invoke(w.Pix, w.PW, w.PH, w.Id);
        }
    }
}
