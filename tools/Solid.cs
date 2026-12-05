using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// 1) Make the near-grass cutout solid inside: see-through pockets that are enclosed by grass and lie
//    well below its top edge get the photo's own pixels at full opacity (no change at rest, but
//    parallax can't show the background through them any more). Pockets near the top edge are left.
// 2) Under the grass, fill the background with a mirror image of the strip just above one smooth
//    line that runs along the grass's top edge, so whatever parallax uncovers there reads as more
//    field / dark band behind the grass, continuous from column to column.
public static class Solid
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

    static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var t = new bool[w * h]; var o = new bool[w * h];
        for (int y = 0; y < h; y++) { int last = -100000; for (int x = 0; x < w; x++) { if (m[y * w + x]) last = x; t[y * w + x] = x - last <= r; } last = 100000; for (int x = w - 1; x >= 0; x--) { if (m[y * w + x]) last = x; if (last - x <= r) t[y * w + x] = true; } }
        for (int x = 0; x < w; x++) { int last = -100000; for (int y = 0; y < h; y++) { if (t[y * w + x]) last = y; o[y * w + x] = y - last <= r; } last = 100000; for (int y = h - 1; y >= 0; y--) { if (t[y * w + x]) last = y; if (last - y <= r) o[y * w + x] = true; } }
        return o;
    }

    static bool[] Erode(bool[] m, int w, int h, int r)
    {
        var inv = new bool[w * h]; for (int i = 0; i < inv.Length; i++) inv[i] = !m[i];
        var d = Dilate(inv, w, h, r); for (int i = 0; i < d.Length; i++) d[i] = !d[i];
        return d;
    }

    public static string Build(string photo, string grass, string grassOut, string photoOut, string debugOut,
                               int gap, int P, int yMin, int win, int keepTop, int rampTop, int rampLen)
    {
        int w, h, gw, gh;
        byte[] ph = Load(photo, out w, out h);
        byte[] gr = Load(grass, out gw, out gh);
        if (gw != w || gh != h) throw new Exception("size mismatch");
        int N = w * h;

        // the cutout has a straight synthetic feather at ~row 968 where it runs through plain field;
        // stretch every edge in rows [rampTop, rampTop+rampLen) into a long smooth fade. Safe at rest:
        // the photo under anything that isn't fully opaque stays the original.
        for (int y = Math.Max(0, rampTop); y < Math.Min(h, rampTop + rampLen); y++)
        {
            double t = (double)(y - rampTop) / rampLen; double s = t * t * (3 - 2 * t);
            for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; gr[i + 3] = (byte)Math.Round(gr[i + 3] * s); }
        }

        // smooth line along the grass's top edge (thin isolated blades ignored), never below the edge
        var any = new bool[N];
        for (int i = 0; i < N; i++) any[i] = gr[i * 4 + 3] >= 128;
        var opened = Dilate(Erode(any, w, h, 3), w, h, 3);
        int[] f = new int[w];
        for (int x = 0; x < w; x++) { f[x] = h; for (int y = yMin; y < h; y++) if (opened[y * w + x]) { f[x] = y; break; } }
        int[] mn = new int[w];
        for (int x = 0; x < w; x++) { int m = h; for (int k = -win; k <= win; k++) m = Math.Min(m, f[Math.Max(0, Math.Min(w - 1, x + k))]); mn[x] = m; }
        double[] axis = new double[w];
        for (int x = 0; x < w; x++) { double s = 0; for (int k = -win; k <= win; k++) s += mn[Math.Max(0, Math.Min(w - 1, x + k))]; axis[x] = s / (2 * win + 1); }

        // --- 1) pockets: see-through pixels not reachable from the top through gaps wider than 2*gap+1
        var open = new bool[N];
        for (int i = 0; i < N; i++) open[i] = gr[i * 4 + 3] < 128;
        var core = Erode(open, w, h, gap);
        var reached = new bool[N];
        var q = new Queue<int>();
        for (int x = 0; x < w; x++) if (core[x]) { reached[x] = true; q.Enqueue(x); }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % w, y = i / w;
            if (x > 0 && core[i - 1] && !reached[i - 1]) { reached[i - 1] = true; q.Enqueue(i - 1); }
            if (x < w - 1 && core[i + 1] && !reached[i + 1]) { reached[i + 1] = true; q.Enqueue(i + 1); }
            if (y > 0 && core[i - w] && !reached[i - w]) { reached[i - w] = true; q.Enqueue(i - w); }
            if (y < h - 1 && core[i + w] && !reached[i + w]) { reached[i + w] = true; q.Enqueue(i + w); }
        }
        var outside = Dilate(reached, w, h, gap + 1);
        for (int i = 0; i < N; i++) outside[i] = outside[i] && open[i] || reached[i];
        var rim = Dilate(outside, w, h, 2);
        var holes = new bool[N];
        for (int i = 0; i < N; i++) { int x = i % w, y = i / w; holes[i] = open[i] && !outside[i] && y > axis[x] + keepTop; }
        var holesRim = Dilate(holes, w, h, 2);
        byte[] g2 = (byte[])gr.Clone();
        int solidified = 0;
        for (int i = 0; i < N; i++)
        {
            int x = i % w, y = i / w;
            if (gr[i * 4 + 3] == 255 || y <= axis[x] + keepTop) continue;
            if (!(holes[i] || (holesRim[i] && !rim[i]))) continue;
            g2[i * 4] = ph[i * 4]; g2[i * 4 + 1] = ph[i * 4 + 1]; g2[i * 4 + 2] = ph[i * 4 + 2]; g2[i * 4 + 3] = 255;
            solidified++;
        }
        Save(g2, w, h, grassOut);

        // --- 2) background under the grass: mirror of the strip above the smooth line
        // only under fully opaque grass, so the picture at rest is exactly the original
        var fill = new bool[N];
        for (int i = 0; i < N; i++) fill[i] = g2[i * 4 + 3] == 255;
        // horizontal distance from each fill pixel to the nearest non-fill pixel in its row
        int[] dl = new int[N], dr = new int[N];
        for (int y = 0; y < h; y++)
        {
            int last = -100000; for (int x = 0; x < w; x++) { if (!fill[y * w + x]) last = x; dl[y * w + x] = x - last; }
            last = 100000; for (int x = w - 1; x >= 0; x--) { if (!fill[y * w + x]) last = x; dr[y * w + x] = last - x; }
        }
        byte[] o = (byte[])ph.Clone();
        int filled = 0;
        double[] cv = new double[3], ch = new double[3];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                if (!fill[y * w + x] || axis[x] >= h) continue;
                // vertical: mirror of the strip above the smooth line along the grass top
                double a = axis[x];
                double dv = Math.Abs(y - a);
                double m = dv % (2 * P);
                double sy = a - 1 - (m < P ? m : 2 * P - 1 - m);
                int y0 = (int)Math.Floor(sy); double t = sy - y0;
                int ya = Math.Max(0, Math.Min(h - 1, y0)), yb = Math.Max(0, Math.Min(h - 1, y0 + 1));
                for (int c = 0; c < 3; c++) cv[c] = ph[(ya * w + x) * 4 + c] * (1 - t) + ph[(yb * w + x) * 4 + c] * t;
                // sideways: mirror of what is beside the grass (for steep sides of bushes)
                int d = Math.Min(dl[y * w + x], dr[y * w + x]);
                double wv = 1.0 / Math.Pow(dv + 1, 4), wh = 0;
                if (d < 1000)
                {
                    int k = d - 1, mm = k % (2 * P), off = mm < P ? mm : 2 * P - 1 - mm;
                    int sx = dl[y * w + x] <= dr[y * w + x] ? (x - dl[y * w + x]) - off : (x + dr[y * w + x]) + off;
                    sx = Math.Max(0, Math.Min(w - 1, sx));
                    for (int c = 0; c < 3; c++) ch[c] = ph[(y * w + sx) * 4 + c];
                    wh = 1.0 / Math.Pow(d + 1, 4);
                }
                for (int c = 0; c < 3; c++) o[i + c] = (byte)Math.Round((cv[c] * wv + ch[c] * wh) / (wv + wh));
                o[i + 3] = 255; filled++;
            }
        Save(o, w, h, photoOut);
        if (debugOut != null)
        {
            byte[] dbg = new byte[N * 4];
            for (int i = 0; i < N; i++)
            {
                int x = i % w, y = i / w;
                bool s = gr[i * 4 + 3] < 255 && g2[i * 4 + 3] == 255;
                bool line = Math.Abs(y - axis[x]) < 1.5;
                dbg[i * 4] = (byte)(line ? 255 : ph[i * 4] / 3); dbg[i * 4 + 1] = (byte)(line ? 255 : ph[i * 4 + 1] / 3); dbg[i * 4 + 2] = (byte)(s || line ? 255 : ph[i * 4 + 2] / 3); dbg[i * 4 + 3] = 255;
            }
            Save(dbg, w, h, debugOut);
        }
        return string.Format("solidified {0} px, background filled {1} px", solidified, filled);
    }
}
