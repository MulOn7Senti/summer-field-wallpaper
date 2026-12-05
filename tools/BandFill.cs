using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Replace the photo's own copy of the near grass with "more of the dark band behind it":
// every column is filled from the grass's top contour downward by ping-pong mirroring the
// P rows of photo just above that contour. Holes in the grass keep the real photo.
public static class BandFill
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
        // separable square dilation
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

    // photo: original photo; grass: near-grass cutout (same size); P: rows of band to mirror; yMin: never touch rows above this
    public static string Fill(string photo, string grass, string outPng, string maskPng, int P, int yMin)
    {
        int w, h, gw, gh;
        byte[] ph = Load(photo, out w, out h);
        byte[] gr = Load(grass, out gw, out gh);
        if (gw != w || gh != h) throw new Exception("size mismatch");
        var any = new bool[w * h];
        for (int i = 0; i < w * h; i++) any[i] = gr[i * 4 + 3] > 0;
        // drop thin isolated blades (opening), then grow a little past the feather
        var body = Dilate(Erode(any, w, h, 3), w, h, 5);
        var near = Dilate(any, w, h, 3);
        // top contour per column, then a running min so the fill always covers the contour of neighbours
        int[] top = new int[w];
        for (int x = 0; x < w; x++) { top[x] = h; for (int y = yMin; y < h; y++) if (body[y * w + x]) { top[x] = y; break; } }
        int[] ts = new int[w];
        for (int x = 0; x < w; x++) { int m = h; for (int k = -4; k <= 4; k++) { int xx = Math.Max(0, Math.Min(w - 1, x + k)); m = Math.Min(m, top[xx]); } ts[x] = m; }
        byte[] o = (byte[])ph.Clone();
        byte[] mk = new byte[w * h * 4];
        int filled = 0;
        for (int x = 0; x < w; x++)
        {
            int b = ts[x]; if (b >= h) continue;
            for (int y = b; y < h; y++)
            {
                if (!near[y * w + x] && y > b + 40) continue;      // a real hole deep in the grass: keep the photo
                int k = y - b, m = k % (2 * P);
                int sy = b - 1 - (m < P ? m : 2 * P - 1 - m);
                if (sy < 0) sy = 0;
                int i = (y * w + x) * 4, j = (sy * w + x) * 4;
                o[i] = ph[j]; o[i + 1] = ph[j + 1]; o[i + 2] = ph[j + 2]; o[i + 3] = 255;
                mk[i] = mk[i + 1] = mk[i + 2] = 255; mk[i + 3] = 255; filled++;
            }
        }
        for (int i = 0; i < w * h; i++) if (mk[i * 4 + 3] == 0) { mk[i * 4 + 3] = 255; }
        Save(o, w, h, outPng);
        if (maskPng != null) Save(mk, w, h, maskPng);
        int tmin = h, tmax = 0; for (int x = 0; x < w; x++) { if (ts[x] < tmin) tmin = ts[x]; if (ts[x] < h && ts[x] > tmax) tmax = ts[x]; }
        return string.Format("filled {0} px, contour rows {1}..{2}", filled, tmin, tmax);
    }
}
