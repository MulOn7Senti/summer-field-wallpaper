using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Under the solid near grass, replace the photo with a blurred copy of the photo's own pixels
// from that same region (normalised blur, so no colour leaks in from the far field above).
// When parallax uncovers a strip of it, it reads as soft out-of-focus grass, not a dark hole
// and not a sharp double of the grass edge.
public static class SoftFill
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

    static void Box(float[] a, int w, int h, int r)
    {
        var t = new float[a.Length];
        for (int y = 0; y < h; y++)
        {
            double s = 0;
            for (int x = -r; x < w + r; x++)
            {
                if (x + r < w && x + r >= 0) { s += a[y * w + x + r]; }
                if (x - r - 1 >= 0 && x - r - 1 < w) { s -= a[y * w + x - r - 1]; }
                if (x >= 0 && x < w) t[y * w + x] = (float)(s / (2 * r + 1));
            }
        }
        for (int x = 0; x < w; x++)
        {
            double s = 0;
            for (int y = -r; y < h + r; y++)
            {
                if (y + r < h && y + r >= 0) { s += t[(y + r) * w + x]; }
                if (y - r - 1 >= 0 && y - r - 1 < h) { s -= t[(y - r - 1) * w + x]; }
                if (y >= 0 && y < h) a[y * w + x] = (float)(s / (2 * r + 1));
            }
        }
    }

    // region = grass alpha >= minAlpha, grown by `grow` px (same rule as before, so the photo is untouched
    // wherever the grass is see-through). radius = box radius (3 passes ~ gaussian sigma ~ radius).
    public static string Fill(string photo, string grass, string outPng, int minAlpha, int grow, int radius, double gain, int seed)
    {
        int w, h, gw, gh;
        byte[] ph = Load(photo, out w, out h);
        byte[] gr = Load(grass, out gw, out gh);
        if (gw != w || gh != h) throw new Exception("size mismatch");
        var region = new bool[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (gr[(y * w + x) * 4 + 3] < minAlpha) continue;
                for (int dy = -grow; dy <= grow; dy++) for (int dx = -grow; dx <= grow; dx++)
                    {
                        int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        if (gr[(yy * w + xx) * 4 + 3] > 0) region[yy * w + xx] = true;
                    }
            }
        var m = new float[w * h]; var c = new float[3][];
        for (int k = 0; k < 3; k++) c[k] = new float[w * h];
        for (int i = 0; i < w * h; i++) if (region[i]) { m[i] = 1; for (int k = 0; k < 3; k++) c[k][i] = ph[i * 4 + k]; }
        for (int pass = 0; pass < 3; pass++) { Box(m, w, h, radius); for (int k = 0; k < 3; k++) Box(c[k], w, h, radius); }
        var rnd = new Random(seed);
        byte[] o = (byte[])ph.Clone();
        int n = 0;
        for (int i = 0; i < w * h; i++)
        {
            if (!region[i]) continue;
            double g = (rnd.NextDouble() - 0.5) * 6;   // light grain so it isn't plastic-smooth
            for (int k = 0; k < 3; k++) o[i * 4 + k] = (byte)Math.Max(0, Math.Min(255, c[k][i] / Math.Max(1e-4, m[i]) * gain + g));
            o[i * 4 + 3] = 255; n++;
        }
        Save(o, w, h, outPng);
        return "filled " + n + " px";
    }
}
