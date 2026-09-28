using Skald.Sound;
using Xunit;

namespace Skald.Tests;

/// <summary>
/// Tests for ImageCompositor.Over — the alpha-compositing fix for Bug #45
/// (multi-layer half-block picture rendering, e.g. Zork Zero's 9-layer
/// compass icon). See ImageCompositor's doc comment for the full background.
/// </summary>
public class ImageCompositorTests
{
    private static PngDecoder.PngImage Solid(int w, int h, byte r, byte g, byte b, byte a)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = a;
        }
        return new PngDecoder.PngImage(w, h, px);
    }

    [Fact]
    public void Over_OpaqueSrcOverOpaqueDst_SrcWins()
    {
        var dst = Solid(2, 2, 10, 10, 10, 255);
        var src = Solid(2, 2, 200, 50, 50, 255);

        var result = ImageCompositor.Over(src, dst);

        var (r, g, b, a) = result.GetPixel(0, 0);
        Assert.Equal(200, r);
        Assert.Equal(50, g);
        Assert.Equal(50, b);
        Assert.Equal(255, a);
    }

    [Fact]
    public void Over_FullyTransparentSrc_DstShowsThrough()
    {
        // Regression for the exact symptom in Bug #45: a fully transparent
        // layer drawn on top must NOT erase what's already in the buffer.
        var dst = Solid(2, 2, 200, 50, 50, 255);
        var src = Solid(2, 2, 0, 0, 0, 0);

        var result = ImageCompositor.Over(src, dst);

        var (r, g, b, a) = result.GetPixel(0, 0);
        Assert.Equal(200, r);
        Assert.Equal(50, g);
        Assert.Equal(50, b);
        Assert.Equal(255, a);
    }

    [Fact]
    public void Over_BothFullyTransparent_ResultFullyTransparent()
    {
        var dst = Solid(2, 2, 0, 0, 0, 0);
        var src = Solid(2, 2, 0, 0, 0, 0);

        var result = ImageCompositor.Over(src, dst);

        var (_, _, _, a) = result.GetPixel(0, 0);
        Assert.Equal(0, a);
    }

    [Fact]
    public void Over_NineLayersEachOneOpaqueCell_AllNineCellsSurviveInFinalComposite()
    {
        // This is the actual Bug #45 scenario: 9 layers, each contributing a
        // DIFFERENT single opaque pixel (a "star point") on an otherwise
        // fully-transparent 3x3 canvas, all drawn at the same position in
        // sequence. Before the fix, a naive "just render each layer alone"
        // approach would only ever show the LAST layer's single pixel —
        // here we verify that composing them one by one via Over() preserves
        // every single earlier contribution, not just the most recent one.
        var width = 3; var height = 3;
        var buffer = Solid(width, height, 0, 0, 0, 0); // start fully transparent

        var layerColours = new (int x, int y, byte r, byte g, byte b)[]
        {
            (0, 0, 255, 0, 0),
            (1, 0, 0, 255, 0),
            (2, 0, 0, 0, 255),
            (0, 1, 255, 255, 0),
            (1, 1, 255, 0, 255),
            (2, 1, 0, 255, 255),
            (0, 2, 128, 128, 128),
            (1, 2, 64, 64, 64),
            (2, 2, 200, 100, 50),
        };

        foreach (var (lx, ly, r, g, b) in layerColours)
        {
            var px = new byte[width * height * 4]; // fully transparent except one pixel
            var off = (ly * width + lx) * 4;
            px[off] = r; px[off + 1] = g; px[off + 2] = b; px[off + 3] = 255;
            var layer = new PngDecoder.PngImage(width, height, px);
            buffer = ImageCompositor.Over(layer, buffer);
        }

        foreach (var (lx, ly, r, g, b) in layerColours)
        {
            var (ar, ag, ab, aa) = buffer.GetPixel(lx, ly);
            Assert.Equal(r, ar);
            Assert.Equal(g, ag);
            Assert.Equal(b, ab);
            Assert.Equal(255, aa);
        }
    }

    [Fact]
    public void Over_SizeMismatch_Throws()
    {
        var dst = Solid(2, 2, 0, 0, 0, 0);
        var src = Solid(3, 3, 0, 0, 0, 0);

        Assert.Throws<ArgumentException>(() => ImageCompositor.Over(src, dst));
    }

    // ── OverAt (Bug #52) ──────────────────────────────────────────────

    private static void AssertPixel((byte r, byte g, byte b, byte a) expected, (byte r, byte g, byte b, byte a) actual)
    {
        Assert.Equal(expected.r, actual.r);
        Assert.Equal(expected.g, actual.g);
        Assert.Equal(expected.b, actual.b);
        Assert.Equal(expected.a, actual.a);
    }

    [Fact]
    public void OverAt_ZeroOffset_MatchesOver()
    {
        var dst = Solid(2, 2, 10, 10, 10, 255);
        var src = Solid(2, 2, 200, 50, 50, 255);

        var viaOver   = ImageCompositor.Over(src, dst);
        var viaOverAt = ImageCompositor.OverAt(src, dst, 0, 0);

        for (var y = 0; y < 2; y++)
        for (var x = 0; x < 2; x++)
            AssertPixel(viaOver.GetPixel(x, y), viaOverAt.GetPixel(x, y));
    }

    [Fact]
    public void OverAt_PositiveOffset_PlacesSrcAtOffsetAndLeavesRestOfDstUntouched()
    {
        // 4x4 dst, 2x2 opaque src placed at (2,1) -- should land in the
        // bottom-right-ish region, everywhere else must stay as dst was.
        var dst = Solid(4, 4, 1, 2, 3, 255);
        var src = Solid(2, 2, 200, 100, 50, 255);

        var result = ImageCompositor.OverAt(src, dst, 2, 1);

        // Inside src's footprint: src colour.
        AssertPixel((200, 100, 50, 255), result.GetPixel(2, 1));
        AssertPixel((200, 100, 50, 255), result.GetPixel(3, 2));
        // Outside src's footprint: untouched dst colour.
        AssertPixel((1, 2, 3, 255), result.GetPixel(0, 0));
        AssertPixel((1, 2, 3, 255), result.GetPixel(0, 3));
    }

    [Fact]
    public void OverAt_NegativeOffset_ClipsPartiallyOffCanvas()
    {
        // src's top-left row/col fall OFF the negative edge of dst -- only
        // the visible bottom-right 1x1 sliver of a 2x2 src should apply.
        var dst = Solid(2, 2, 9, 9, 9, 255);
        var src = Solid(2, 2, 200, 0, 0, 255);

        var result = ImageCompositor.OverAt(src, dst, -1, -1);

        AssertPixel((200, 0, 0, 255), result.GetPixel(0, 0)); // src's bottom-right pixel
        AssertPixel((9, 9, 9, 255), result.GetPixel(1, 1));   // outside src entirely
    }

    [Fact]
    public void OverAt_TransparentSrcPixel_DstShowsThrough()
    {
        var dst = Solid(2, 2, 200, 50, 50, 255);
        var src = Solid(2, 2, 0, 0, 0, 0);

        var result = ImageCompositor.OverAt(src, dst, 0, 0);

        AssertPixel((200, 50, 50, 255), result.GetPixel(0, 0));
    }

    // ── ComposeOverlapping (Bug #52: cross-window compositing) ─────────

    [Fact]
    public void ComposeOverlapping_NoOtherWindow_ReturnsTriggerUnchanged()
    {
        var trigger = new ImageCompositor.WindowLayer(0, 5, 5, Solid(2, 2, 1, 2, 3, 255), Seq: 1);
        var layers = new[] { trigger };

        var (image, col, row) = ImageCompositor.ComposeOverlapping(layers, triggerWindow: 0, triggerCol: 5, triggerRow: 5, cellPixelWidth: 2, cellPixelHeight: 2);

        Assert.Same(trigger.Image, image);
        Assert.Equal(5, col);
        Assert.Equal(5, row);
    }

    [Fact]
    public void ComposeOverlapping_NonOverlappingWindow_ReturnsTriggerUnchanged()
    {
        // Window 1 sits at cell (0,0), 1x1 cell (2x2px) -- window 7 is far
        // away at cell (10,10) and should not affect window 1's own render.
        var win1 = new ImageCompositor.WindowLayer(1, 0, 0, Solid(2, 2, 1, 2, 3, 255), Seq: 1);
        var win7 = new ImageCompositor.WindowLayer(7, 10, 10, Solid(2, 2, 9, 9, 9, 255), Seq: 2);

        var (image, col, row) = ImageCompositor.ComposeOverlapping(
            new[] { win1, win7 }, triggerWindow: 1, triggerCol: 0, triggerRow: 0, cellPixelWidth: 2, cellPixelHeight: 2);

        Assert.Same(win1.Image, image);
        Assert.Equal(0, col);
        Assert.Equal(0, row);
    }

    [Fact]
    public void ComposeOverlapping_SamePositionSameSize_EquivalentToOver()
    {
        // Reproduces the ORIGINAL Bug #52 scenario in miniature: two windows
        // (e.g. the compass in window 1 and a same-sized picture in window 0)
        // anchored at the IDENTICAL cell position.
        var dst = Solid(2, 2, 10, 10, 10, 255);
        var src = Solid(2, 2, 200, 50, 50, 255);
        var winA = new ImageCompositor.WindowLayer(1, 0, 0, dst, Seq: 1);
        var winB = new ImageCompositor.WindowLayer(0, 0, 0, src, Seq: 2);

        var (image, col, row) = ImageCompositor.ComposeOverlapping(
            new[] { winA, winB }, triggerWindow: 0, triggerCol: 0, triggerRow: 0, cellPixelWidth: 2, cellPixelHeight: 2);

        var expected = ImageCompositor.Over(src, dst); // later Seq (winB) drawn on top
        Assert.Equal(0, col);
        Assert.Equal(0, row);
        for (var y = 0; y < 2; y++)
        for (var x = 0; x < 2; x++)
            AssertPixel(expected.GetPixel(x, y), image.GetPixel(x, y));
    }

    [Fact]
    public void ComposeOverlapping_OverlappingDifferentPositions_CompositesAtRelativeOffset()
    {
        // Window A: 2x2 cells (4x4px) at cell (0,0).
        // Window B: 2x2 cells (4x4px) at cell (1,1) -- overlaps A's
        // bottom-right quadrant. Union should span cells (0,0) to (3,3).
        var imgA = Solid(4, 4, 100, 0, 0, 255);
        var imgB = Solid(4, 4, 0, 100, 0, 255);
        var winA = new ImageCompositor.WindowLayer(7, 0, 0, imgA, Seq: 1);
        var winB = new ImageCompositor.WindowLayer(1, 1, 1, imgB, Seq: 2);

        var (image, col, row) = ImageCompositor.ComposeOverlapping(
            new[] { winA, winB }, triggerWindow: 1, triggerCol: 1, triggerRow: 1, cellPixelWidth: 2, cellPixelHeight: 2);

        Assert.Equal(0, col);
        Assert.Equal(0, row);
        Assert.Equal(6, image.Width);  // union spans cells 0..3 (3 cells) * 2px
        Assert.Equal(6, image.Height);
        // Top-left corner: only A (opaque), B doesn't reach here.
        AssertPixel((100, 0, 0, 255), image.GetPixel(0, 0));
        // A position (0,0)px..(3,3)px; B offset by cell(1,1)*2px = (2,2)px,
        // spanning (2,2)px..(5,5)px. At (5,5) only B covers (outside A).
        AssertPixel((0, 100, 0, 255), image.GetPixel(5, 5));
    }

    [Fact]
    public void ComposeOverlapping_ZOrderBySeq_HigherSeqRendersOnTop()
    {
        var older = new ImageCompositor.WindowLayer(1, 0, 0, Solid(2, 2, 100, 0, 0, 255), Seq: 1);
        var newer = new ImageCompositor.WindowLayer(0, 0, 0, Solid(2, 2, 0, 100, 0, 255), Seq: 2);

        // Trigger = the OLDER window's own update -- Z-order must still be
        // decided by Seq, not by which window happens to be the trigger.
        var (image, _, _) = ImageCompositor.ComposeOverlapping(
            new[] { older, newer }, triggerWindow: 1, triggerCol: 0, triggerRow: 0, cellPixelWidth: 2, cellPixelHeight: 2);

        AssertPixel((0, 100, 0, 255), image.GetPixel(0, 0)); // newer (higher Seq) wins
    }

    // ── Bug #78: a single window number can now hold SEVERAL concurrent regions ──

    [Fact]
    public void ComposeOverlapping_SameWindowTwoRegions_TriggerIdentifiedByPositionNotWindowAlone()
    {
        // Regression for Bug #78: before the fix, ComposeOverlapping picked
        // its trigger via layers.First(l => l.WindowNumber == triggerWindow)
        // -- correct only as long as each window contributes at most ONE
        // layer. Here window 7 contributes TWO non-overlapping regions (e.g.
        // Zork Zero's banner at cell (0,0) and a pillar at cell (20,0)), and
        // triggerWindow=7 alone is now ambiguous -- (triggerCol,triggerRow)
        // must disambiguate which of the two is actually being redrawn.
        var win7Banner = new ImageCompositor.WindowLayer(7, 0, 0, Solid(2, 2, 10, 10, 10, 255), Seq: 1);
        var win7Pillar  = new ImageCompositor.WindowLayer(7, 20, 0, Solid(2, 2, 20, 20, 20, 255), Seq: 2);
        var layers = new[] { win7Banner, win7Pillar };

        var (bannerResult, bannerCol, _) = ImageCompositor.ComposeOverlapping(
            layers, triggerWindow: 7, triggerCol: 0, triggerRow: 0, cellPixelWidth: 2, cellPixelHeight: 2);
        var (pillarResult, pillarCol, _) = ImageCompositor.ComposeOverlapping(
            layers, triggerWindow: 7, triggerCol: 20, triggerRow: 0, cellPixelWidth: 2, cellPixelHeight: 2);

        Assert.Same(win7Banner.Image, bannerResult);
        Assert.Equal(0, bannerCol);
        Assert.Same(win7Pillar.Image, pillarResult);
        Assert.Equal(20, pillarCol);
    }

    [Fact]
    public void ComposeOverlapping_BanquetHallCompassScenario_MergesOverlappingBannerButNotDistantPillar()
    {
        // End-to-end regression for the actual Bug #78 finding (CLAUDE.md
        // 0.3, R2-2): window 7 holds a wide banner PLUS a pillar far to its
        // right (both non-overlapping, coexisting regions of the SAME
        // window -- exactly Zork Zero's banner+pillars). Window 1's compass
        // sits within the banner's span but nowhere near the pillar. The
        // compass render must pick up the banner (so its baked-in artwork
        // shows through the compass's mostly-transparent overlay, per the
        // CLAUDE.md 0.4 ground-truth composite) but must NOT be affected by
        // the unrelated, non-overlapping pillar.
        var banner = new ImageCompositor.WindowLayer(7, 0, 0, Solid(20, 2, 150, 100, 50, 255), Seq: 1);
        var pillar = new ImageCompositor.WindowLayer(7, 40, 0, Solid(2, 10, 200, 0, 0, 255), Seq: 2);
        var compassLayer = Solid(2, 2, 0, 200, 200, 255); // e.g. a cyan accent pixel
        var compass = new ImageCompositor.WindowLayer(1, 5, 0, compassLayer, Seq: 3);

        var (image, col, row) = ImageCompositor.ComposeOverlapping(
            new[] { banner, pillar, compass }, triggerWindow: 1, triggerCol: 5, triggerRow: 0,
            cellPixelWidth: 2, cellPixelHeight: 2);

        // Merged with the banner (not returned unchanged) -- union starts at
        // the banner's own origin (0,0), not the compass's (5,0), and the
        // pillar (cell 40, far outside both) contributed nothing.
        Assert.Equal(0, col);
        Assert.Equal(0, row);
        Assert.NotSame(compassLayer, image);
        // Inside the compass footprint (cell 5 -> px 10..11): compass colour on top.
        AssertPixel((0, 200, 200, 255), image.GetPixel(10, 0));
        // Elsewhere within the banner's span but outside the compass: banner colour survives.
        AssertPixel((150, 100, 50, 255), image.GetPixel(0, 0));
    }

    [Fact]
    public void ComposeOverlapping_IncludesTransitivelyOverlappingLayers()
    {
        // trigger (col 18) overlaps only the banner; the compass (col 5) overlaps the banner but not the trigger.
        static Skald.Sound.PngDecoder.PngImage Solid(int w, int h, byte r)
        { var p = new byte[w * h * 4]; for (var i = 0; i < w * h; i++) { p[i * 4] = r; p[i * 4 + 3] = 255; } return new(w, h, p); }
        var layers = new[]
        {
            new Skald.Sound.ImageCompositor.WindowLayer(7, 0, 0, Solid(160, 8, 10), 1),
            new Skald.Sound.ImageCompositor.WindowLayer(1, 5, 0, Solid(32, 8, 20), 2),
            new Skald.Sound.ImageCompositor.WindowLayer(1, 18, 0, Solid(8, 8, 30), 3),
        };
        var (img, col, _) = Skald.Sound.ImageCompositor.ComposeOverlapping(layers, 1, 18, 0, 8, 8);
        Assert.Equal(0, col);
        Assert.Equal(20, img.GetPixel(5 * 8 + 1, 0).r);
    }}
