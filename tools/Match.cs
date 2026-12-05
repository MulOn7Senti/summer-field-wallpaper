using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Match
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

    // Find where a (scaled) template sits in a screenshot. Only template pixels with alpha >= 250 count,
    // and only rows [ty0, ty1) of the template (to skip swinging parts). Searches scales s0..s1 and
    // positions in [sx0, sx1) x [sy0, sy1) of the screenshot. Returns "scale x y meanAbsDiff".
    public static bool zncc = true;

    public static string Find(string shot, string tmpl, double s0, double s1, double sStep, int sx0, int sx1, int sy0, int sy1, int ty0, int ty1)
    {
        int W, H, tw, th;
        byte[] S = Load(shot, out W, out H);
        byte[] T = Load(tmpl, out tw, out th);
        double best = double.MaxValue; string res = "";
        for (double s = s0; s <= s1 + 1e-9; s += sStep)
        {
            int nw = (int)Math.Round(tw * s), nh = (int)Math.Round(th * s);
            // resample template (premultiplied bilinear) to scale s
            double[] r = new double[nw * nh * 4];
            for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++)
                {
                    double u = (x + 0.5) / s - 0.5, v = (y + 0.5) / s - 0.5;
                    int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v); double ax = u - x0, ay = v - y0;
                    double pb = 0, pg = 0, pr = 0, pa = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int qx = Math.Max(0, Math.Min(tw - 1, x0 + (k & 1))), qy = Math.Max(0, Math.Min(th - 1, y0 + (k >> 1)));
                        double wt = ((k & 1) == 1 ? ax : 1 - ax) * ((k >> 1) == 1 ? ay : 1 - ay);
                        int i = (qy * tw + qx) * 4; double a = T[i + 3] / 255.0;
                        pb += wt * T[i] * a; pg += wt * T[i + 1] * a; pr += wt * T[i + 2] * a; pa += wt * a;
                    }
                    int j = (y * nw + x) * 4;
                    if (pa > 0) { r[j] = pb / pa; r[j + 1] = pg / pa; r[j + 2] = pr / pa; } r[j + 3] = pa;
                }
            int ry0 = (int)(ty0 * s), ry1 = Math.Min(nh, (int)(ty1 * s));
            for (int oy = sy0; oy < sy1; oy++) for (int ox = sx0; ox < sx1; ox++)
                {
                    double sum = 0; int n = 0;
                    for (int y = ry0; y < ry1; y += 2)
                    {
                        int Y = oy + y; if (Y < 0 || Y >= H) continue;
                        for (int x = 0; x < nw; x += 2)
                        {
                            int j = (y * nw + x) * 4; if (r[j + 3] < 0.98) continue;
                            int X = ox + x; if (X < 0 || X >= W) continue;
                            int i = (Y * W + X) * 4;
                            sum += Math.Abs(S[i] - r[j]) + Math.Abs(S[i + 1] - r[j + 1]) + Math.Abs(S[i + 2] - r[j + 2]); n++;
                        }
                    }
                    if (n > 50 && zncc)
                    {
                        // zero-mean normalized cross-correlation on luminance (robust to brightness/contrast)
                        double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0; int c = 0;
                        for (int y = ry0; y < ry1; y += 2)
                        {
                            int Y = oy + y; if (Y < 0 || Y >= H) continue;
                            for (int x = 0; x < nw; x += 2)
                            {
                                int j = (y * nw + x) * 4; if (r[j + 3] < 0.98) continue;
                                int X = ox + x; if (X < 0 || X >= W) continue;
                                int i = (Y * W + X) * 4;
                                double a = (S[i] + S[i + 1] + S[i + 2]) / 3.0, b = (r[j] + r[j + 1] + r[j + 2]) / 3.0;
                                sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b; c++;
                            }
                        }
                        double cov = sab / c - (sa / c) * (sb / c), va = saa / c - (sa / c) * (sa / c), vb = sbb / c - (sb / c) * (sb / c);
                        double z = cov / Math.Sqrt(Math.Max(1e-9, va * vb));
                        if (-z < best) { best = -z; res = string.Format("{0:0.000} {1} {2} zncc {3:0.000}", s, ox, oy, z); }
                    }
                    else if (n > 50) { double m = sum / n; if (m < best) { best = m; res = string.Format("{0:0.000} {1} {2} {3:0.0}", s, ox, oy, m); } }
                }
        }
        return res;
    }
}
