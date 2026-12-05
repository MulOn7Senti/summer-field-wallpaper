using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Pigtail swing inside the single cupcake layer, using foliagesway in UV mode with a mask.
public static class Swing
{
    static byte[] Load(string path, out int w, out int h)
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

    static void Save(byte[] px, int w, int h, string path)
    {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
            bmp.UnlockBits(d);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    static bool InPoly(int[] poly, double x, double y)
    {
        bool c = false; int n = poly.Length / 2;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            double xi = poly[i * 2], yi = poly[i * 2 + 1], xj = poly[j * 2], yj = poly[j * 2 + 1];
            if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) c = !c;
        }
        return c;
    }

    // Mask for one pigtail: linear ramp from 0 at the hinge column to 1 at `tipX` (left pigtail: tipX < hingeX),
    // multiplied by a fade that reaches 0 at head pixels (anything opaque outside both pigtail polygons) over `fade` px.
    // Returns R8 bytes; also writes a preview PNG.
    public static byte[] Mask(string full, int[] polyL, int[] polyR, int hingeX, int tipX, double fade, string previewPng)
    {
        return Mask(full, polyL, polyR, hingeX, tipX, fade, fade, 100000, 100001, previewPng);
    }

    // fadeOut: head-distance fade used for pixels outside both pigtail shapes (the empty space the
    // pigtail swings into), so bigger swings don't drag copies of nearby head hair into view.
    // yFade0..yFade1: the mask also fades out going down between these rows.
    public static byte[] Mask(string full, int[] polyL, int[] polyR, int hingeX, int tipX, double fade, double fadeOut, int yFade0, int yFade1, string previewPng)
    {
        int w, h; byte[] p = Load(full, out w, out h);
        bool[] head = new bool[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (p[(y * w + x) * 4 + 3] < 8) continue;
                if (InPoly(polyL, x + 0.5, y + 0.5) || InPoly(polyR, x + 0.5, y + 0.5)) continue;
                head[y * w + x] = true;
            }
        int R = (int)Math.Ceiling(Math.Max(fade, fadeOut));
        byte[] m = new byte[w * h];
        byte[] prev = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                double ramp = (double)(x - hingeX) / (tipX - hingeX);
                ramp = Math.Max(0, Math.Min(1, ramp));
                double yv = y <= yFade0 ? 1 : y >= yFade1 ? 0 : 1 - (double)(y - yFade0) / (yFade1 - yFade0);
                ramp *= yv * yv * (3 - 2 * yv);
                double v = 0;
                if (ramp > 0)
                {
                    bool inside = InPoly(polyL, x + 0.5, y + 0.5) || InPoly(polyR, x + 0.5, y + 0.5);
                    double fd = inside ? fade : fadeOut;
                    double best = fd * fd;
                    for (int dy = -R; dy <= R; dy++)
                    {
                        int yy = y + dy; if (yy < 0 || yy >= h) continue;
                        for (int dx = -R; dx <= R; dx++)
                        {
                            int xx = x + dx; if (xx < 0 || xx >= w) continue;
                            if (!head[yy * w + xx]) continue;
                            double d2 = dx * dx + dy * dy; if (d2 < best) best = d2;
                        }
                    }
                    double t = Math.Sqrt(best) / fd;             // 0 at head, 1 at >= fd px away
                    v = t * t * (3 - 2 * t);                     // smoothstep
                }
                double mv = ramp * v;
                m[y * w + x] = (byte)Math.Round(mv * 255);
                int i = (y * w + x) * 4;
                byte a = p[i + 3];
                // preview: image darkened, mask in red
                prev[i] = (byte)(p[i] * a / 510); prev[i + 1] = (byte)(p[i + 1] * a / 510); prev[i + 2] = (byte)Math.Min(255, p[i + 2] * a / 510 + mv * 220); prev[i + 3] = 255;
            }
        if (previewPng != null) Save(prev, w, h, previewPng);
        return m;
    }

    // CPU version of foliagesway.frag, UV mode, phase 0, mask in R8 bytes. Applies one effect pass.
    // aspect = (W/H) * ratio; offset.x = (1/aspect) * amp * sum(sines), offset.y = aspect * amp * sum(csines) (in UV).
    public static void Apply(string inPng, byte[] mask, string outPng, double t, double speeduv, double strength, double ratio, double power)
    {
        int w, h; byte[] p = Load(inPng, out w, out h);
        double amp = strength * strength * 0.005;
        double aspect = (double)w / h * ratio;
        double[] fs = { 1, -0.16161616, 0.0083333, -0.00019841 };
        double[] fc = { -0.5, 0.041666666, -0.0013888889, 0.000024801587 };
        double ss = 0, sc = 0;
        for (int k = 0; k < 4; k++)
        {
            double a = Math.Sin(speeduv * t * fs[k]); ss += Math.Pow(Math.Abs(a), power) * Math.Sign(a);
            double b = Math.Sin(0.4 + speeduv * t * fc[k]); sc += Math.Pow(Math.Abs(b), power) * Math.Sign(b);
        }
        double ox = (1 / aspect) * amp * ss * w, oy = aspect * amp * sc * h;   // in pixels
        byte[] o = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                double mv = mask[y * w + x] / 255.0;
                double sx = x + 0.5 + ox * mv - 0.5, sy = y + 0.5 + oy * mv - 0.5;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy); double ax = sx - x0, ay = sy - y0;
                double pb = 0, pg = 0, pr = 0, pa = 0;
                for (int k = 0; k < 4; k++)
                {
                    int qx = Math.Max(0, Math.Min(w - 1, x0 + (k & 1))), qy = Math.Max(0, Math.Min(h - 1, y0 + (k >> 1)));
                    double wt = ((k & 1) == 1 ? ax : 1 - ax) * ((k >> 1) == 1 ? ay : 1 - ay);
                    int i = (qy * w + qx) * 4; double a = p[i + 3] / 255.0;
                    pb += wt * p[i] * a; pg += wt * p[i + 1] * a; pr += wt * p[i + 2] * a; pa += wt * a;
                }
                int j = (y * w + x) * 4;
                if (pa > 0) { o[j] = (byte)Math.Round(pb / pa); o[j + 1] = (byte)Math.Round(pg / pa); o[j + 2] = (byte)Math.Round(pr / pa); }
                o[j + 3] = (byte)Math.Round(pa * 255);
            }
        Save(o, w, h, outPng);
    }

    public static string Offsets(int w, int h, double t, double speeduv, double strength, double ratio)
    {
        double amp = strength * strength * 0.005, aspect = (double)w / h * ratio;
        double[] fs = { 1, -0.16161616, 0.0083333, -0.00019841 };
        double[] fc = { -0.5, 0.041666666, -0.0013888889, 0.000024801587 };
        double ss = 0, sc = 0;
        for (int k = 0; k < 4; k++) { ss += Math.Sin(speeduv * t * fs[k]); sc += Math.Sin(0.4 + speeduv * t * fc[k]); }
        return string.Format("x {0:0.0}px y {1:0.0}px at mask 1", (1 / aspect) * amp * ss * w, aspect * amp * sc * h);
    }
}
