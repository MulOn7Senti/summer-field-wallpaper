using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Seam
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

    // Put solid original pixels back on the head inside columns [x0, x1), so the
    // pigtail (drawn on top) overlaps the head there instead of butting against it.
    // Only pixels with original alpha >= minAlpha come back, so soft outline pixels
    // are never doubled. Returns how many pixels were restored.
    public static int Underlay(string main, string orig, string outPng, int x0, int x1, int minAlpha)
    {
        int w, h, w2, h2;
        byte[] m = Load(main, out w, out h);
        byte[] o = Load(orig, out w2, out h2);
        if (w != w2 || h != h2) throw new Exception("size mismatch");
        int n = 0;
        for (int y = 0; y < h; y++)
            for (int x = Math.Max(0, x0); x < Math.Min(w, x1); x++)
            {
                int i = (y * w + x) * 4;
                if (o[i + 3] >= minAlpha && m[i + 3] < o[i + 3])
                {
                    m[i] = o[i]; m[i + 1] = o[i + 1]; m[i + 2] = o[i + 2]; m[i + 3] = o[i + 3];
                    n++;
                }
            }
        Save(m, w, h, outPng);
        return n;
    }

    // Render layers like a GPU would: each layer is a quad at (x + fx, y + fy), drawn only where a
    // pixel center falls inside it, sampled bilinearly (premultiplied, clamp to edge), blended "over"
    // a flat background. Returns the image; used to look for seams between layers.
    public static void RenderFrac(string[] layers, int[] xs, int[] ys, double fx, double fy, int W, int H, int bgR, int bgG, int bgB, string outPng)
    {
        double[] acc = new double[W * H * 3];
        for (int i = 0; i < W * H; i++) { acc[i * 3] = bgB; acc[i * 3 + 1] = bgG; acc[i * 3 + 2] = bgR; }
        for (int l = 0; l < layers.Length; l++)
        {
            int w, h; byte[] t = Load(layers[l], out w, out h);
            double ox = xs[l] + fx, oy = ys[l] + fy;
            for (int Y = 0; Y < H; Y++)
                for (int X = 0; X < W; X++)
                {
                    double u = X + 0.5 - ox, v = Y + 0.5 - oy;
                    if (u < 0 || v < 0 || u >= w || v >= h) continue;
                    double su = u - 0.5, sv = v - 0.5;
                    int x0 = (int)Math.Floor(su), y0 = (int)Math.Floor(sv);
                    double ax = su - x0, ay = sv - y0;
                    double pb = 0, pg = 0, pr = 0, pa = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int sx = x0 + (k & 1), sy = y0 + (k >> 1);
                        sx = Math.Max(0, Math.Min(w - 1, sx)); sy = Math.Max(0, Math.Min(h - 1, sy));
                        double wt = ((k & 1) == 1 ? ax : 1 - ax) * ((k >> 1) == 1 ? ay : 1 - ay);
                        int i = (sy * w + sx) * 4; double a = t[i + 3] / 255.0;
                        pb += wt * t[i] * a; pg += wt * t[i + 1] * a; pr += wt * t[i + 2] * a; pa += wt * a;
                    }
                    int j = (Y * W + X) * 3;
                    acc[j] = pb + acc[j] * (1 - pa); acc[j + 1] = pg + acc[j + 1] * (1 - pa); acc[j + 2] = pr + acc[j + 2] * (1 - pa);
                }
        }
        byte[] o = new byte[W * H * 4];
        for (int i = 0; i < W * H; i++)
        {
            o[i * 4] = (byte)Math.Round(Math.Min(255, acc[i * 3])); o[i * 4 + 1] = (byte)Math.Round(Math.Min(255, acc[i * 3 + 1]));
            o[i * 4 + 2] = (byte)Math.Round(Math.Min(255, acc[i * 3 + 2])); o[i * 4 + 3] = 255;
        }
        Save(o, W, H, outPng);
    }

    // Pixels whose summed RGB difference is above tol, with a bounding box.
    public static string Diff(string a, string b, int tol)
    {
        int w, h, w2, h2; byte[] p = Load(a, out w, out h); byte[] q = Load(b, out w2, out h2);
        int n = 0, mx = 0, bx0 = int.MaxValue, by0 = int.MaxValue, bx1 = -1, by1 = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            int d = Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]);
            if (d > mx) mx = d;
            if (d > tol) { n++; bx0 = Math.Min(bx0, x); by0 = Math.Min(by0, y); bx1 = Math.Max(bx1, x); by1 = Math.Max(by1, y); }
        }
        return n == 0 ? string.Format("0 px (max diff {0})", mx) : string.Format("{0} px, max diff {1}, box x {2}-{3} y {4}-{5}", n, mx, bx0, bx1, by0, by1);
    }

    public static string DiffList(string a, string b, int tol, int max)
    {
        int w, h, w2, h2; byte[] p = Load(a, out w, out h); byte[] q = Load(b, out w2, out h2);
        var sb = new System.Text.StringBuilder(); int n = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            int d = Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]);
            if (d > tol && n++ < max) sb.AppendFormat("({0},{1}) d{2} lum {3:0}/{4:0}  ", x, y, d, (p[i] + p[i + 1] + p[i + 2]) / 3.0, (q[i] + q[i + 1] + q[i + 2]) / 3.0);
        }
        return sb.ToString();
    }

    // Average brightness per column over rows [y0, y1), for columns [x0, x1).
    public static string ColumnProfile(string png, int x0, int x1, int y0, int y1)
    {
        int w, h; byte[] p = Load(png, out w, out h);
        var sb = new System.Text.StringBuilder();
        for (int x = x0; x < x1; x++)
        {
            double s = 0; for (int y = y0; y < y1; y++) { int i = (y * w + x) * 4; s += (p[i] + p[i + 1] + p[i + 2]) / 3.0; }
            sb.AppendFormat("{0}:{1:0} ", x, s / (y1 - y0));
        }
        return sb.ToString();
    }

    // Same as Underlay but limited to rows [y0, y1).
    public static int UnderlayRect(string main, string orig, string outPng, int x0, int x1, int y0, int y1, int minAlpha)
    {
        int w, h, w2, h2;
        byte[] m = Load(main, out w, out h);
        byte[] o = Load(orig, out w2, out h2);
        int n = 0;
        for (int y = Math.Max(0, y0); y < Math.Min(h, y1); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(w, x1); x++)
            {
                int i = (y * w + x) * 4;
                if (o[i + 3] >= minAlpha && m[i + 3] < o[i + 3]) { m[i] = o[i]; m[i + 1] = o[i + 1]; m[i + 2] = o[i + 2]; m[i + 3] = o[i + 3]; n++; }
            }
        Save(m, w, h, outPng);
        return n;
    }

    // Widen a cut piece past its hinge edge by feather.Length columns copied from the original
    // (rows [yFrom, yTo) in original coords), alpha scaled by feather[k] (k = 0 next to the piece).
    // right = true extends the right edge; otherwise the left edge (the piece's x origin moves left).
    public static void ExtendPiece(string piece, string orig, string outPng, int pieceRx, int pieceRy, bool right, int yFrom, int yTo, double[] feather)
    {
        ExtendPiece(piece, orig, outPng, pieceRx, pieceRy, right, yFrom, yTo, feather, 0);
    }

    // minAlpha > 0: only solid original pixels go into the overlap, so soft outline pixels (which the
    // head still draws itself) are never drawn twice
    public static void ExtendPiece(string piece, string orig, string outPng, int pieceRx, int pieceRy, bool right, int yFrom, int yTo, double[] feather, int minAlpha)
    {
        int pw, ph, ow, oh;
        byte[] p = Load(piece, out pw, out ph);
        byte[] o = Load(orig, out ow, out oh);
        int e = feather.Length, nw = pw + e;
        byte[] n = new byte[nw * ph * 4];
        int shift = right ? 0 : e;
        for (int y = 0; y < ph; y++) Array.Copy(p, y * pw * 4, n, (y * nw + shift) * 4, pw * 4);
        for (int k = 0; k < e; k++)
        {
            int nx = right ? pw + k : e - 1 - k;
            int ox = right ? pieceRx + pw + k : pieceRx - 1 - k;
            if (ox < 0 || ox >= ow) continue;
            for (int y = 0; y < ph; y++)
            {
                int oy = pieceRy + y;
                if (oy < yFrom || oy >= yTo || oy < 0 || oy >= oh) continue;
                int si = (oy * ow + ox) * 4, di = (y * nw + nx) * 4;
                if (o[si + 3] < minAlpha) continue;
                n[di] = o[si]; n[di + 1] = o[si + 1]; n[di + 2] = o[si + 2];
                n[di + 3] = (byte)Math.Round(o[si + 3] * feather[k]);
            }
        }
        Save(n, nw, ph, outPng);
    }

    // Count places where a solid piece pixel touches a solid head pixel (a butt joint
    // through opaque hair), ignoring columns [skipX0, skipX1). Reports a bounding box.
    public static string SolidJoints(string main, string piece, int px0, int py0, int skipX0, int skipX1, int minAlpha)
    {
        int w, h, pw, ph;
        byte[] m = Load(main, out w, out h);
        byte[] p = Load(piece, out pw, out ph);
        int n = 0, bx0 = int.MaxValue, by0 = int.MaxValue, bx1 = -1, by1 = -1;
        int[] dx = { 1, -1, 0, 0 }; int[] dy = { 0, 0, 1, -1 };
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
            {
                if (p[(y * pw + x) * 4 + 3] < minAlpha) continue;
                int gx = x + px0, gy = y + py0;
                if (gx >= skipX0 && gx < skipX1) continue;
                for (int k = 0; k < 4; k++)
                {
                    int nx = gx + dx[k], ny = gy + dy[k];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    if (m[(ny * w + nx) * 4 + 3] >= minAlpha)
                    {
                        n++;
                        bx0 = Math.Min(bx0, gx); by0 = Math.Min(by0, gy); bx1 = Math.Max(bx1, gx); by1 = Math.Max(by1, gy);
                        break;
                    }
                }
            }
        return n == 0 ? "0" : string.Format("{0} px in box x {1}-{2}, y {3}-{4}", n, bx0, bx1, by0, by1);
    }
}
