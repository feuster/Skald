// xBRZ "scale by rules" upscaler, C# port of the reference implementation
// (https://sourceforge.net/projects/xbrz/, https://github.com/janisozaur/xbrz; local copy: docs/xbrz/).
// Original: Copyright (C) Zenju (zenju AT gmx DOT de), part of the HqMAME project,
// distributed under the GNU General Public License v3 (http://www.gnu.org/licenses/gpl-3.0).
// This port keeps the ARGB variant (scale factors 2..6) and the default ScalerCfg of the reference.
// Differences to the reference: single-threaded, whole image only (no slices), YCbCr distance is computed
// directly (same 2-step-quantised formula as the reference lookup table, but without the 64 MB buffer).

namespace Skald.Sound;

/// <summary>
/// xBRZ pixel-art upscaler (factor 2..6). Console-free and pure, so it is unit-testable.
/// Unlike <see cref="Scale2x"/> it blends (anti-aliases) edges, so the output may contain colours
/// that are not in the source image.
/// </summary>
public static class XBrz
{
    /// <summary>Tuning parameters; defaults are the reference values.</summary>
    public sealed class ScalerCfg
    {
        public double LuminanceWeight            { get; init; } = 1;
        public double EqualColorTolerance        { get; init; } = 30;
        public double DominantDirectionThreshold { get; init; } = 3.6;
        public double SteepDirectionThreshold    { get; init; } = 2.2;
    }

    /// <summary>Returns a (factor*w x factor*h) copy of <paramref name="src"/>; factor must be 2..6.</summary>
    public static PngDecoder.PngImage Apply(PngDecoder.PngImage src, int factor = 2, ScalerCfg? cfg = null)
    {
        ArgumentNullException.ThrowIfNull(src);
        if (factor < 2 || factor > 6) throw new ArgumentOutOfRangeException(nameof(factor), "xBRZ supports factors 2..6");
        int w = src.Width, h = src.Height;
        if (w == 0 || h == 0) return src;

        // RGBA bytes -> ARGB uint; fully transparent pixels are all "equal" (0).
        var s  = src.Pixels;
        var px = new uint[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            int o = i * 4;
            px[i] = s[o + 3] == 0 ? 0u
                  : (uint)(s[o + 3] << 24 | s[o] << 16 | s[o + 1] << 8 | s[o + 2]);
        }

        int tw = w * factor, th = h * factor;
        var trg = new uint[tw * th];
        new Engine(factor, cfg ?? new ScalerCfg()).Scale(px, trg, w, h);

        var dst = new byte[tw * th * 4];
        for (int i = 0; i < trg.Length; i++)
        {
            uint p = trg[i];
            int o = i * 4;
            dst[o]     = (byte)(p >> 16);
            dst[o + 1] = (byte)(p >> 8);
            dst[o + 2] = (byte)p;
            dst[o + 3] = (byte)(p >> 24);
        }
        return new PngDecoder.PngImage(tw, th, dst);
    }

    // ───────────────────────────── implementation ─────────────────────────────

    private const int BlendNone = 0, BlendNormal = 1, BlendDominant = 2;

    private struct Kernel4 { public uint A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P; }

    private struct BlendResult { public int F, G, J, K; }

    // Input kernel 3x3 index order: a b c / d e f / g h i
    private static readonly int[][] RotMap =
    {
        new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 },   // 0
        new[] { 6, 3, 0, 7, 4, 1, 8, 5, 2 },   // 90
        new[] { 8, 7, 6, 5, 4, 3, 2, 1, 0 },   // 180
        new[] { 2, 5, 8, 1, 4, 7, 0, 3, 6 },   // 270
    };

    private sealed class Engine
    {
        private readonly int _scale;
        private readonly ScalerCfg _cfg;
        private uint[] _trg = Array.Empty<uint>();
        private int _trgW;
        private int _outBase, _rot;
        private readonly uint[] _k3 = new uint[9];

        public Engine(int scale, ScalerCfg cfg) { _scale = scale; _cfg = cfg; }

        // ── colour helpers ────────────────────────────────────────────────

        private static double DistYCbCr(uint p1, uint p2)
        {
            int rd = (int)((p1 >> 16) & 0xff) - (int)((p2 >> 16) & 0xff);
            int gd = (int)((p1 >> 8)  & 0xff) - (int)((p2 >> 8)  & 0xff);
            int bd = (int)(p1 & 0xff)         - (int)(p2 & 0xff);
            // same precision reduction as the reference lookup table (differences quantised to steps of 2)
            rd = (rd + 255) / 2 * 2 - 255;
            gd = (gd + 255) / 2 * 2 - 255;
            bd = (bd + 255) / 2 * 2 - 255;

            const double kb = 0.0593, kr = 0.2627, kg = 1 - kb - kr;   // ITU-R BT.2020
            const double scaleB = 0.5 / (1 - kb), scaleR = 0.5 / (1 - kr);
            double y  = kr * rd + kg * gd + kb * bd;
            double cb = scaleB * (bd - y);
            double cr = scaleR * (rd - y);
            return (float)Math.Sqrt(y * y + cb * cb + cr * cr);        // reference stores float
        }

        private static double Dist(uint p1, uint p2)
        {
            double a1 = (p1 >> 24) / 255.0, a2 = (p2 >> 24) / 255.0;
            double d = DistYCbCr(p1, p2);
            return a1 < a2 ? a1 * d + 255 * (a2 - a1) : a2 * d + 255 * (a1 - a2);
        }

        private bool Eq(uint p1, uint p2) => Dist(p1, p2) < _cfg.EqualColorTolerance;

        /// <summary>Intermediate colour of two ARGB colours (no alpha blending); front weight M/N.</summary>
        private static uint Gradient(uint front, uint back, int m, int n)
        {
            int wf = (int)(front >> 24) * m;
            int wb = (int)(back >> 24) * (n - m);
            int ws = wf + wb;
            if (ws == 0) return 0;
            int Calc(int cf, int cb) => (cf * wf + cb * wb) / ws;
            return (uint)(((byte)(ws / n)) << 24
                        | ((byte)Calc((int)((front >> 16) & 0xff), (int)((back >> 16) & 0xff))) << 16
                        | ((byte)Calc((int)((front >> 8)  & 0xff), (int)((back >> 8)  & 0xff))) << 8
                        | ((byte)Calc((int)(front & 0xff),         (int)(back & 0xff))));
        }

        // ── output matrix (rotation aware) ────────────────────────────────

        private int Idx(int i, int j)
        {
            int n = _scale;
            for (int r = 0; r < _rot; r++) { int io = n - 1 - j; int jo = i; i = io; j = jo; }
            return _outBase + j + i * _trgW;
        }

        private void G(int i, int j, uint col, int m, int n)
        {
            int ix = Idx(i, j);
            _trg[ix] = Gradient(col, _trg[ix], m, n);
        }

        private void Set(int i, int j, uint col) => _trg[Idx(i, j)] = col;

        // ── scalers (reference: Scaler2x..Scaler6x) ───────────────────────

        private void BlendLineShallow(uint c)
        {
            int S = _scale;
            switch (S)
            {
                case 2: G(S - 1, 0, c, 1, 4); G(S - 1, 1, c, 3, 4); break;
                case 3:
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4);
                    G(S - 1, 1, c, 3, 4); Set(S - 1, 2, c); break;
                case 4:
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4);
                    G(S - 1, 1, c, 3, 4); G(S - 2, 3, c, 3, 4);
                    Set(S - 1, 2, c); Set(S - 1, 3, c); break;
                case 5:
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4); G(S - 3, 4, c, 1, 4);
                    G(S - 1, 1, c, 3, 4); G(S - 2, 3, c, 3, 4);
                    Set(S - 1, 2, c); Set(S - 1, 3, c); Set(S - 1, 4, c); Set(S - 2, 4, c); break;
                case 6:
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4); G(S - 3, 4, c, 1, 4);
                    G(S - 1, 1, c, 3, 4); G(S - 2, 3, c, 3, 4); G(S - 3, 5, c, 3, 4);
                    Set(S - 1, 2, c); Set(S - 1, 3, c); Set(S - 1, 4, c); Set(S - 1, 5, c);
                    Set(S - 2, 4, c); Set(S - 2, 5, c); break;
            }
        }

        private void BlendLineSteep(uint c)
        {
            int S = _scale;
            switch (S)
            {
                case 2: G(0, S - 1, c, 1, 4); G(1, S - 1, c, 3, 4); break;
                case 3:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4);
                    G(1, S - 1, c, 3, 4); Set(2, S - 1, c); break;
                case 4:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4);
                    G(1, S - 1, c, 3, 4); G(3, S - 2, c, 3, 4);
                    Set(2, S - 1, c); Set(3, S - 1, c); break;
                case 5:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4); G(4, S - 3, c, 1, 4);
                    G(1, S - 1, c, 3, 4); G(3, S - 2, c, 3, 4);
                    Set(2, S - 1, c); Set(3, S - 1, c); Set(4, S - 1, c); Set(4, S - 2, c); break;
                case 6:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4); G(4, S - 3, c, 1, 4);
                    G(1, S - 1, c, 3, 4); G(3, S - 2, c, 3, 4); G(5, S - 3, c, 3, 4);
                    Set(2, S - 1, c); Set(3, S - 1, c); Set(4, S - 1, c); Set(5, S - 1, c);
                    Set(4, S - 2, c); Set(5, S - 2, c); break;
            }
        }

        private void BlendLineSteepAndShallow(uint c)
        {
            int S = _scale;
            switch (S)
            {
                case 2: G(1, 0, c, 1, 4); G(0, 1, c, 1, 4); G(1, 1, c, 5, 6); break;
                case 3:
                    G(2, 0, c, 1, 4); G(0, 2, c, 1, 4); G(2, 1, c, 3, 4); G(1, 2, c, 3, 4); Set(2, 2, c); break;
                case 4:
                    G(3, 1, c, 3, 4); G(1, 3, c, 3, 4); G(3, 0, c, 1, 4); G(0, 3, c, 1, 4);
                    G(2, 2, c, 1, 3);
                    Set(3, 3, c); Set(3, 2, c); Set(2, 3, c); break;
                case 5:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4); G(1, S - 1, c, 3, 4);
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4); G(S - 1, 1, c, 3, 4);
                    G(3, 3, c, 2, 3);
                    Set(2, S - 1, c); Set(3, S - 1, c); Set(4, S - 1, c);
                    Set(S - 1, 2, c); Set(S - 1, 3, c); break;
                case 6:
                    G(0, S - 1, c, 1, 4); G(2, S - 2, c, 1, 4); G(1, S - 1, c, 3, 4); G(3, S - 2, c, 3, 4);
                    G(S - 1, 0, c, 1, 4); G(S - 2, 2, c, 1, 4); G(S - 1, 1, c, 3, 4); G(S - 2, 3, c, 3, 4);
                    Set(2, S - 1, c); Set(3, S - 1, c); Set(4, S - 1, c); Set(5, S - 1, c);
                    Set(4, S - 2, c); Set(5, S - 2, c);
                    Set(S - 1, 2, c); Set(S - 1, 3, c); break;
            }
        }

        private void BlendLineDiagonal(uint c)
        {
            int S = _scale;
            switch (S)
            {
                case 2: G(1, 1, c, 1, 2); break;
                case 3: G(1, 2, c, 1, 8); G(2, 1, c, 1, 8); G(2, 2, c, 7, 8); break;
                case 4:
                    G(S - 1, S / 2, c, 1, 2); G(S - 2, S / 2 + 1, c, 1, 2); Set(S - 1, S - 1, c); break;
                case 5:
                    G(S - 1, S / 2, c, 1, 8); G(S - 2, S / 2 + 1, c, 1, 8); G(S - 3, S / 2 + 2, c, 1, 8);
                    G(4, 3, c, 7, 8); G(3, 4, c, 7, 8); Set(4, 4, c); break;
                case 6:
                    G(S - 1, S / 2, c, 1, 2); G(S - 2, S / 2 + 1, c, 1, 2); G(S - 3, S / 2 + 2, c, 1, 2);
                    Set(S - 2, S - 1, c); Set(S - 1, S - 1, c); Set(S - 1, S - 2, c); break;
            }
        }

        private void BlendCorner(uint c)
        {
            switch (_scale)   // models a round corner
            {
                case 2: G(1, 1, c, 21, 100); break;
                case 3: G(2, 2, c, 45, 100); break;
                case 4: G(3, 3, c, 68, 100); G(3, 2, c, 9, 100); G(2, 3, c, 9, 100); break;
                case 5: G(4, 4, c, 86, 100); G(4, 3, c, 23, 100); G(3, 4, c, 23, 100); break;
                case 6:
                    G(5, 5, c, 97, 100); G(4, 5, c, 42, 100); G(5, 4, c, 42, 100);
                    G(5, 3, c, 6, 100); G(3, 5, c, 6, 100); break;
            }
        }

        // ── preprocessing: detect blend direction of the four corners of F ──

        private BlendResult PreProcessCorners(in Kernel4 k)
        {
            var r = new BlendResult();
            if ((k.F == k.G && k.J == k.K) || (k.F == k.J && k.G == k.K)) return r;

            const int weight = 4;
            double jg = Dist(k.I, k.F) + Dist(k.F, k.C) + Dist(k.N, k.K) + Dist(k.K, k.H) + weight * Dist(k.J, k.G);
            double fk = Dist(k.E, k.J) + Dist(k.J, k.O) + Dist(k.B, k.G) + Dist(k.G, k.L) + weight * Dist(k.F, k.K);

            if (jg < fk)
            {
                bool dominant = _cfg.DominantDirectionThreshold * jg < fk;
                if (k.F != k.G && k.F != k.J) r.F = dominant ? BlendDominant : BlendNormal;
                if (k.K != k.J && k.K != k.G) r.K = dominant ? BlendDominant : BlendNormal;
            }
            else if (fk < jg)
            {
                bool dominant = _cfg.DominantDirectionThreshold * fk < jg;
                if (k.J != k.F && k.J != k.K) r.J = dominant ? BlendDominant : BlendNormal;
                if (k.G != k.F && k.G != k.K) r.G = dominant ? BlendDominant : BlendNormal;
            }
            return r;
        }

        // blend info: four 2-bit values packed into a byte
        private static int TopL(byte b)    => b & 3;
        private static int TopR(byte b)    => (b >> 2) & 3;
        private static int BottomR(byte b) => (b >> 4) & 3;
        private static int BottomL(byte b) => (b >> 6) & 3;
        private static void SetTopL(ref byte b, int t)    => b |= (byte)t;
        private static void SetTopR(ref byte b, int t)    => b |= (byte)(t << 2);
        private static void SetBottomR(ref byte b, int t) => b |= (byte)(t << 4);
        private static void SetBottomL(ref byte b, int t) => b |= (byte)(t << 6);

        private static byte RotateBlendInfo(byte b, int rot) => rot switch
        {
            1 => (byte)(((b << 2) | (b >> 6)) & 0xff),
            2 => (byte)(((b << 4) | (b >> 4)) & 0xff),
            3 => (byte)(((b << 6) | (b >> 2)) & 0xff),
            _ => b,
        };

        private void BlendPixel(int rot, byte blendInfo)
        {
            byte blend = RotateBlendInfo(blendInfo, rot);
            if (BottomR(blend) < BlendNormal) return;

            var m = RotMap[rot];
            uint b = _k3[m[1]], c = _k3[m[2]], d = _k3[m[3]], e = _k3[m[4]], f = _k3[m[5]],
                 g = _k3[m[6]], h = _k3[m[7]], i = _k3[m[8]];

            bool doLineBlend;
            if (BottomR(blend) >= BlendDominant) doLineBlend = true;
            else if (TopR(blend) != BlendNone && !Eq(e, g)) doLineBlend = false;      // double blending only for 90° corners
            else if (BottomL(blend) != BlendNone && !Eq(e, c)) doLineBlend = false;
            else if (!Eq(e, i) && Eq(g, h) && Eq(h, i) && Eq(i, f) && Eq(f, c)) doLineBlend = false;   // L-shape: corner only
            else doLineBlend = true;

            uint px = Dist(e, f) <= Dist(e, h) ? f : h;   // most similar colour

            _rot = rot;
            if (doLineBlend)
            {
                double fg = Dist(f, g), hc = Dist(h, c);
                bool shallow = _cfg.SteepDirectionThreshold * fg <= hc && e != g && d != g;
                bool steep   = _cfg.SteepDirectionThreshold * hc <= fg && e != c && b != c;

                if (shallow) { if (steep) BlendLineSteepAndShallow(px); else BlendLineShallow(px); }
                else         { if (steep) BlendLineSteep(px);           else BlendLineDiagonal(px); }
            }
            else BlendCorner(px);
        }

        // ── main loop ─────────────────────────────────────────────────────

        public void Scale(uint[] src, uint[] trg, int w, int h)
        {
            _trg = trg;
            _trgW = w * _scale;
            var pre = new byte[w];   // per-column corner blend info carried to the next row

            for (int y = 0; y < h; y++)
            {
                int outIdx = _scale * y * _trgW;
                int sm1 = w * Math.Max(y - 1, 0), s0 = w * y,
                    sp1 = w * Math.Min(y + 1, h - 1), sp2 = w * Math.Min(y + 2, h - 1);
                byte blendXy1 = 0;

                for (int x = 0; x < w; x++, outIdx += _scale)
                {
                    int xm1 = Math.Max(x - 1, 0), xp1 = Math.Min(x + 1, w - 1), xp2 = Math.Min(x + 2, w - 1);

                    var k = new Kernel4
                    {
                        A = src[sm1 + xm1], B = src[sm1 + x], C = src[sm1 + xp1], D = src[sm1 + xp2],
                        E = src[s0  + xm1], F = src[s0  + x], G = src[s0  + xp1], H = src[s0  + xp2],
                        I = src[sp1 + xm1], J = src[sp1 + x], K = src[sp1 + xp1], L = src[sp1 + xp2],
                        M = src[sp2 + xm1], N = src[sp2 + x], O = src[sp2 + xp1], P = src[sp2 + xp2],
                    };

                    byte blendXy;
                    {
                        var res = PreProcessCorners(in k);
                        blendXy = pre[x];
                        SetBottomR(ref blendXy, res.F);          // all four corners of (x,y) known now

                        SetTopR(ref blendXy1, res.J);            // 2nd known corner of (x,y+1)
                        pre[x] = blendXy1;                       // for use on the next row

                        blendXy1 = 0;
                        SetTopL(ref blendXy1, res.K);            // 1st known corner of (x+1,y+1)

                        if (x + 1 < w) SetBottomL(ref pre[x + 1], res.G);   // 3rd known corner of (x+1,y)
                    }

                    // fill scale x scale block with the source colour
                    for (int by = 0; by < _scale; by++)
                    {
                        int row = outIdx + by * _trgW;
                        for (int bx = 0; bx < _scale; bx++) trg[row + bx] = k.F;
                    }

                    if (blendXy != 0)
                    {
                        _k3[0] = k.A; _k3[1] = k.B; _k3[2] = k.C;
                        _k3[3] = k.E; _k3[4] = k.F; _k3[5] = k.G;
                        _k3[6] = k.I; _k3[7] = k.J; _k3[8] = k.K;

                        _outBase = outIdx;
                        for (int rot = 0; rot < 4; rot++) BlendPixel(rot, blendXy);
                    }
                }
            }
        }
    }
}
