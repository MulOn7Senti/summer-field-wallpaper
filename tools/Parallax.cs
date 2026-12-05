using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Parallax
{
    public static byte[] Load(string path, out int w, out int h)
    {
        using (var src = new Bitmap(path))
        using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) { g.DrawImageUnscaled(src, 0, 0); }
            w = bmp.Width; h = bmp.Height;
            var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++) Marshal.Copy(d.Scan0 + y * d.Stride, px, y * w * 4, w * 4);
            bmp.UnlockBits(d);
            return px;
        }
    }

    public static void Save(byte[] px, int w, int h, string path)
    {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
            bmp.UnlockBits(d);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    // Replace the photo wherever the foreground layer has any coverage (grown by `grow` px) with a smooth
    // push-pull fill from the surrounding uncovered photo, plus film grain measured from the uncovered pixels
    // just above the covered area. Result: the grass blades exist only in the foreground layer.
    public static string FillUnder(string photo, string fg, string outPng, string maskOut, int grow, int seed, int minAlpha)
    {
        return FillUnder(photo, fg, outPng, maskOut, grow, seed, minAlpha, 999);
    }

    // maxSrcLum: only photo pixels at or below this brightness feed the fill (keeps it shadow-dark).
    // The grown margin only replaces pixels the foreground covers at least a little (alpha > 0),
    // so nothing changes where the photo shows through fully at rest.
    public static string FillUnder(string photo, string fg, string outPng, string maskOut, int grow, int seed, int minAlpha, double maxSrcLum)
    {
        int w, h, fw, fh;
        byte[] p = Load(photo, out w, out h);
        byte[] f = Load(fg, out fw, out fh);
        if (w != fw || h != fh) throw new Exception("size mismatch");

        // unknown = solid fg pixels (alpha >= minAlpha), grown by a square of `grow`;
        // under half-transparent fg pixels the real photo stays, so the resting look is unchanged
        bool[] cov = new bool[w * h];
        for (int i = 0; i < w * h; i++) cov[i] = f[i * 4 + 3] >= minAlpha;
        bool[] tmp = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int run = -1;
            for (int x = 0; x < w; x++) { if (cov[y * w + x]) run = x; tmp[y * w + x] = run >= 0 && x - run <= grow; }
            run = -1;
            for (int x = w - 1; x >= 0; x--) { if (cov[y * w + x]) run = x; if (run >= 0 && run - x <= grow) tmp[y * w + x] = true; }
        }
        bool[] unk = new bool[w * h];
        for (int x = 0; x < w; x++)
        {
            int run = -1;
            for (int y = 0; y < h; y++) { if (tmp[y * w + x]) run = y; unk[y * w + x] = run >= 0 && y - run <= grow; }
            run = -1;
            for (int y = h - 1; y >= 0; y--) { if (tmp[y * w + x]) run = y; if (run >= 0 && run - y <= grow) unk[y * w + x] = true; }
        }
        for (int i = 0; i < w * h; i++) if (unk[i] && !cov[i] && f[i * 4 + 3] == 0) unk[i] = false;

        // grain: std-dev of (pixel - 5x5 box mean) over known pixels within 40 rows above the unknown area
        double sum = 0, sum2 = 0; long cnt = 0;
        for (int x = 2; x < w - 2; x += 2)
        {
            int top = -1;
            for (int y = 0; y < h; y++) if (unk[y * w + x]) { top = y; break; }
            if (top < 0) continue;
            for (int y = Math.Max(2, top - 40); y < top - 3; y++)
            {
                if (unk[y * w + x]) continue;
                double l = Lum(p, (y * w + x) * 4), m = 0;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) m += Lum(p, ((y + dy) * w + x + dx) * 4);
                double r = l - m / 25.0; sum += r; sum2 += r * r; cnt++;
            }
        }
        double sigma = cnt > 0 ? Math.Sqrt(Math.Max(0, sum2 / cnt - (sum / cnt) * (sum / cnt))) : 0;

        // push-pull fill on premultiplied (rgb * weight, weight)
        int levels = 0; int lw = w, lh = h;
        var W = new System.Collections.Generic.List<int[]>();
        var C = new System.Collections.Generic.List<double[]>();
        double[] c0 = new double[w * h * 4];
        int sources = 0;
        for (int i = 0; i < w * h; i++)
        {
            if (unk[i] || Lum(p, i * 4) > maxSrcLum) continue;
            c0[i * 4] = p[i * 4]; c0[i * 4 + 1] = p[i * 4 + 1]; c0[i * 4 + 2] = p[i * 4 + 2]; c0[i * 4 + 3] = 1; sources++;
        }
        C.Add(c0); W.Add(new int[] { w, h });
        while (lw > 1 || lh > 1)
        {
            int nw = Math.Max(1, (lw + 1) / 2), nh = Math.Max(1, (lh + 1) / 2);
            double[] prev = C[C.Count - 1]; double[] next = new double[nw * nh * 4];
            for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++)
                {
                    double a = 0, r = 0, g = 0, b = 0;
                    for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                        {
                            int sx = Math.Min(lw - 1, x * 2 + dx), sy = Math.Min(lh - 1, y * 2 + dy);
                            int i = (sy * lw + sx) * 4;
                            r += prev[i]; g += prev[i + 1]; b += prev[i + 2]; a += prev[i + 3];
                        }
                    int j = (y * nw + x) * 4;
                    if (a > 0) { next[j] = r / a; next[j + 1] = g / a; next[j + 2] = b / a; next[j + 3] = 1; }
                }
            C.Add(next); W.Add(new int[] { nw, nh }); lw = nw; lh = nh; levels++;
        }
        for (int l = C.Count - 2; l >= 0; l--)
        {
            int cw = W[l][0], ch = W[l][1], pw = W[l + 1][0], ph = W[l + 1][1];
            double[] cur = C[l], up = C[l + 1];
            for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
                {
                    int i = (y * cw + x) * 4;
                    if (cur[i + 3] >= 1) continue;
                    // bilinear from the coarser level
                    double fx = (x + 0.5) / 2 - 0.5, fy = (y + 0.5) / 2 - 0.5;
                    int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy); double ax = fx - x0, ay = fy - y0;
                    double r = 0, g = 0, b = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int sx = Math.Max(0, Math.Min(pw - 1, x0 + (k & 1))), sy = Math.Max(0, Math.Min(ph - 1, y0 + (k >> 1)));
                        double wt = ((k & 1) == 1 ? ax : 1 - ax) * ((k >> 1) == 1 ? ay : 1 - ay);
                        int j = (sy * pw + sx) * 4; r += up[j] * wt; g += up[j + 1] * wt; b += up[j + 2] * wt;
                    }
                    double a0 = cur[i + 3];
                    cur[i] = cur[i] * a0 + r * (1 - a0); cur[i + 1] = cur[i + 1] * a0 + g * (1 - a0); cur[i + 2] = cur[i + 2] * a0 + b * (1 - a0); cur[i + 3] = 1;
                }
        }

        var rnd = new Random(seed);
        byte[] o = (byte[])p.Clone();
        byte[] mk = new byte[w * h * 4];
        int filled = 0;
        for (int i = 0; i < w * h; i++)
        {
            mk[i * 4 + 3] = 255;
            if (!unk[i]) continue;
            double n = Gauss(rnd) * sigma;
            o[i * 4] = Clamp(c0[i * 4] + n); o[i * 4 + 1] = Clamp(c0[i * 4 + 1] + n); o[i * 4 + 2] = Clamp(c0[i * 4 + 2] + n); o[i * 4 + 3] = 255;
            mk[i * 4] = mk[i * 4 + 1] = mk[i * 4 + 2] = 255; filled++;
        }
        Save(o, w, h, outPng);
        if (maskOut != null) Save(mk, w, h, maskOut);
        return string.Format("filled {0} px ({1:0.0}% of the photo), grain sigma {2:0.00}", filled, 100.0 * filled / (w * h), sigma);
    }

    // Like FillUnder, but the covered area is filled by mirroring the photo just above it, column by column,
    // about a smoothed top line (min-filtered over +-radius columns, so the mirror axis sits above all tips nearby).
    // Keeps the real texture and darkness of the shadow band instead of a flat blurred average.
    public static string FillUnderMirror(string photo, string fg, string outPng, int grow, int minAlpha, int radius)
    {
        int w, h, fw, fh;
        byte[] p = Load(photo, out w, out h);
        byte[] f = Load(fg, out fw, out fh);
        if (w != fw || h != fh) throw new Exception("size mismatch");
        bool[] cov = new bool[w * h];
        for (int i = 0; i < w * h; i++) cov[i] = f[i * 4 + 3] >= minAlpha;
        bool[] tmp = new bool[w * h], unk = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int run = -1;
            for (int x = 0; x < w; x++) { if (cov[y * w + x]) run = x; tmp[y * w + x] = run >= 0 && x - run <= grow; }
            run = -1;
            for (int x = w - 1; x >= 0; x--) { if (cov[y * w + x]) run = x; if (run >= 0 && run - x <= grow) tmp[y * w + x] = true; }
        }
        for (int x = 0; x < w; x++)
        {
            int run = -1;
            for (int y = 0; y < h; y++) { if (tmp[y * w + x]) run = y; unk[y * w + x] = run >= 0 && y - run <= grow; }
            run = -1;
            for (int y = h - 1; y >= 0; y--) { if (tmp[y * w + x]) run = y; if (run >= 0 && run - y <= grow) unk[y * w + x] = true; }
        }
        int[] b = new int[w];
        for (int x = 0; x < w; x++) { b[x] = h; for (int y = 0; y < h; y++) if (unk[y * w + x]) { b[x] = y; break; } }
        int[] bs = new int[w];
        for (int x = 0; x < w; x++) { int m = h; for (int k = Math.Max(0, x - radius); k <= Math.Min(w - 1, x + radius); k++) m = Math.Min(m, b[k]); bs[x] = m; }
        byte[] o = (byte[])p.Clone();
        int filled = 0;
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                int i = y * w + x;
                if (!unk[i]) continue;
                int sy = 2 * bs[x] - 1 - y;
                if (sy < 0) sy = 0;
                // if the mirrored row lands on another covered pixel, keep stepping up
                while (sy > 0 && unk[sy * w + x]) sy--;
                Array.Copy(p, (sy * w + x) * 4, o, i * 4, 4);
                filled++;
            }
        // soften the column-to-column steps of the mirror a little (3-tap horizontal, filled pixels only)
        byte[] s = (byte[])o.Clone();
        for (int y = 0; y < h; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                if (!unk[i]) continue;
                for (int c = 0; c < 3; c++) s[i * 4 + c] = (byte)((o[(i - 1) * 4 + c] + 2 * o[i * 4 + c] + o[(i + 1) * 4 + c] + 2) / 4);
            }
        Save(s, w, h, outPng);
        return string.Format("mirror-filled {0} px ({1:0.0}% of the photo)", filled, 100.0 * filled / (w * h));
    }

    static double Lum(byte[] p, int i) { return (p[i] + p[i + 1] + p[i + 2]) / 3.0; }
    static byte Clamp(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }
    static double Gauss(Random r) { double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }

    static int Mirror(int v, int n) { while (v < 0 || v >= n) { if (v < 0) v = -v - 1; if (v >= n) v = 2 * n - v - 1; } return v; }

    // Mirror-pad an RGBA image by `pad` on every side.
    public static void MirrorPad(string src, string outPng, int pad)
    {
        int w, h; byte[] p = Load(src, out w, out h);
        int nw = w + 2 * pad, nh = h + 2 * pad; byte[] o = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
        {
            int sy = Mirror(y - pad, h);
            for (int x = 0; x < nw; x++) { int sx = Mirror(x - pad, w); Array.Copy(p, (sy * w + sx) * 4, o, (y * nw + x) * 4, 4); }
        }
        Save(o, nw, nh, outPng);
    }

    // Mirror-pad a grayscale mask (read from the red channel) and return the R8 bytes.
    public static byte[] MirrorPadR8(string src, int pad, out int nw, out int nh)
    {
        int w, h; byte[] p = Load(src, out w, out h);
        nw = w + 2 * pad; nh = h + 2 * pad; byte[] o = new byte[nw * nh];
        for (int y = 0; y < nh; y++)
        {
            int sy = Mirror(y - pad, h);
            for (int x = 0; x < nw; x++) { int sx = Mirror(x - pad, w); o[y * nw + x] = p[(sy * w + sx) * 4 + 2]; }
        }
        return o;
    }
}
