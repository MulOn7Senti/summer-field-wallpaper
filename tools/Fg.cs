using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Builds a "foreground" cutout (everything that is not sky) from the wallpaper photo.
public static class Fg
{
    public static byte[] LoadBgra(string path, out int w, out int h, out int stride)
    {
        using (var src = new Bitmap(path))
        using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, src.Width, src.Height);
            w = bmp.Width; h = bmp.Height;
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            stride = bd.Stride;
            var px = new byte[stride * h];
            Marshal.Copy(bd.Scan0, px, 0, px.Length);
            bmp.UnlockBits(bd);
            return px;
        }
    }

    public static void SaveBgra(byte[] px, int w, int h, int stride, string path)
    {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, bd.Scan0, px.Length);
            bmp.UnlockBits(bd);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    // Sky = bright, not-yellow pixels flood-filled from the top edge. Everything else is foreground.
    // Edges get a soft alpha from brightness so the cutout blends cleanly over whatever is behind it.
    public static string BuildForeground(string photo, string outPng, string maskDebug,
        int seedLum, int softHi, int softLo, int band)
    {
        int w, h, s;
        var px = LoadBgra(photo, out w, out h, out s);
        int n = w * h;
        var lum = new int[n];
        var seed = new bool[n];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4, i = y * w + x;
                int b = px[o], g = px[o + 1], r = px[o + 2];
                lum[i] = (299 * r + 587 * g + 114 * b) / 1000;
                seed[i] = lum[i] >= seedLum && b * 2 >= g;
            }
        // flood fill sky from the top row (4-connected)
        var sky = new bool[n];
        var q = new Queue<int>();
        for (int x = 0; x < w; x++) if (seed[x]) { sky[x] = true; q.Enqueue(x); }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % w, y = i / w;
            if (x > 0 && seed[i - 1] && !sky[i - 1]) { sky[i - 1] = true; q.Enqueue(i - 1); }
            if (x < w - 1 && seed[i + 1] && !sky[i + 1]) { sky[i + 1] = true; q.Enqueue(i + 1); }
            if (y > 0 && seed[i - w] && !sky[i - w]) { sky[i - w] = true; q.Enqueue(i - w); }
            if (y < h - 1 && seed[i + w] && !sky[i + w]) { sky[i + w] = true; q.Enqueue(i + w); }
        }
        // boundary pixels: sky next to non-sky
        var edge = new bool[n];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x; bool v = sky[i];
                if ((x > 0 && sky[i - 1] != v) || (x < w - 1 && sky[i + 1] != v) ||
                    (y > 0 && sky[i - w] != v) || (y < h - 1 && sky[i + w] != v)) edge[i] = true;
            }
        // separable dilation of the edge mask by `band` pixels
        var tmp = new bool[n]; var near = new bool[n];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool f = false;
                for (int d = -band; d <= band && !f; d++) { int xx = x + d; if (xx >= 0 && xx < w && edge[y * w + xx]) f = true; }
                tmp[y * w + x] = f;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool f = false;
                for (int d = -band; d <= band && !f; d++) { int yy = y + d; if (yy >= 0 && yy < h && tmp[yy * w + x]) f = true; }
                near[y * w + x] = f;
            }
        var outPx = new byte[px.Length];
        var dbg = new byte[px.Length];
        int opaque = 0, partial = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4, i = y * w + x;
                int a;
                if (near[i])
                {
                    double t = (double)(softHi - lum[i]) / (softHi - softLo);
                    a = (int)Math.Round(255 * Math.Max(0, Math.Min(1, t)));
                    if (!sky[i]) a = Math.Max(a, 40);   // never fully drop a real foreground pixel
                }
                else a = sky[i] ? 0 : 255;
                if (a == 255) opaque++; else if (a > 0) partial++;
                outPx[o] = px[o]; outPx[o + 1] = px[o + 1]; outPx[o + 2] = px[o + 2]; outPx[o + 3] = (byte)a;
                dbg[o] = (byte)a; dbg[o + 1] = (byte)a; dbg[o + 2] = (byte)a; dbg[o + 3] = 255;
            }
        // De-fringe: semi-transparent edge pixels still contain sky color, which shows as a light
        // halo over whatever is placed behind. Give them the average color of solid foreground nearby.
        const int R = 3;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4;
                int a = outPx[o + 3];
                if (a == 0 || a == 255) continue;
                long sb = 0, sg = 0, sr = 0; int c = 0;
                for (int dy = -R; dy <= R; dy++)
                {
                    int yy = y + dy; if (yy < 0 || yy >= h) continue;
                    for (int dx = -R; dx <= R; dx++)
                    {
                        int xx = x + dx; if (xx < 0 || xx >= w) continue;
                        int j = yy * w + xx;
                        if (sky[j] || lum[j] >= softLo) continue;
                        int oo = yy * s + xx * 4;
                        sb += px[oo]; sg += px[oo + 1]; sr += px[oo + 2]; c++;
                    }
                }
                if (c > 0) { outPx[o] = (byte)(sb / c); outPx[o + 1] = (byte)(sg / c); outPx[o + 2] = (byte)(sr / c); }
            }
        SaveBgra(outPx, w, h, s, outPng);
        SaveBgra(dbg, w, h, s, maskDebug);
        return string.Format("{0}x{1}: opaque {2:P1}, soft edge {3:P1}, transparent {4:P1}",
            w, h, (double)opaque / n, (double)partial / n, (double)(n - opaque - partial) / n);
    }

    // Second pass: below `fieldTop`, keep only the sunlit NEAR grass (and blade tips poking up from it),
    // so an image placed in the dark grass band appears to stand in the field behind the near grass.
    //  - yb(x): top of the near-grass mass = first row (from yStart) where >= 60% of the next `win`
    //    rows are lit (lum > litT); median-smoothed over +-smooth px.
    //  - below yb+ramp: solid. Between yb-tipH and yb+ramp: luminance key (lit blades opaque,
    //    dark gaps transparent), blended with a ramp into the solid part. Above: transparent.
    public static string ApplyNearGrass(string fgIn, string photo, string outPng, string maskDebug,
        int fieldTop, int yStart, int litT, int win, int smooth, int tipH, int ramp, int keyLo, int keyHi)
    {
        return ApplyNearGrass(fgIn, photo, outPng, maskDebug, fieldTop, yStart, litT, win, smooth, tipH, ramp, keyLo, keyHi, 0, false);
    }

    // tipFloor: the blade-tip zone never starts above this row (keeps the far golden band behind).
    // connectedTips: drop tip pixels that are not part of a blade attached to the grass mass.
    public static string ApplyNearGrass(string fgIn, string photo, string outPng, string maskDebug,
        int fieldTop, int yStart, int litT, int win, int smooth, int tipH, int ramp, int keyLo, int keyHi, int tipFloor, bool connectedTips)
    {
        int w, h, s, w2, h2, s2;
        var fg = LoadBgra(fgIn, out w, out h, out s);
        var px = LoadBgra(photo, out w2, out h2, out s2);
        var lum = new int[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4;
                lum[y * w + x] = (299 * px[o + 2] + 587 * px[o + 1] + 114 * px[o]) / 1000;
            }
        var raw = new int[w];
        for (int x = 0; x < w; x++)
        {
            raw[x] = h - 1;
            int lit = 0;
            for (int y = yStart; y < Math.Min(h, yStart + win); y++) if (lum[y * w + x] > litT) lit++;
            for (int y = yStart; y + win < h; y++)
            {
                if (lit * 10 >= win * 6) { raw[x] = y; break; }
                if (lum[y * w + x] > litT) lit--;
                if (lum[(y + win) * w + x] > litT) lit++;
            }
        }
        var yb = new int[w];
        var buf = new List<int>();
        for (int x = 0; x < w; x++)
        {
            buf.Clear();
            for (int d = -smooth; d <= smooth; d++) { int xx = x + d; if (xx >= 0 && xx < w) buf.Add(raw[xx]); }
            buf.Sort();
            yb[x] = buf[buf.Count / 2];
        }
        var partial = new bool[w * h];
        for (int y = fieldTop; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, o = y * s + x * 4, top = yb[x];
                int tipTop = Math.Max(top - tipH, tipFloor);
                double a;
                if (y >= top + ramp) a = 1;
                else if (y >= tipTop)
                {
                    double key = Math.Max(0, Math.Min(1, (double)(lum[i] - keyLo) / (keyHi - keyLo)));
                    key *= Math.Max(0, Math.Min(1, (y - tipTop) / 30.0));   // fade the very top of the tip zone
                    double rmp = Math.Max(0, Math.Min(1, (double)(y - top) / ramp));
                    a = Math.Max(key, rmp);
                }
                else a = 0;
                int ai = (int)Math.Round(a * 255);
                fg[o] = px[o]; fg[o + 1] = px[o + 1]; fg[o + 2] = px[o + 2]; fg[o + 3] = (byte)ai;
                if (ai > 0 && ai < 255) partial[i] = true;
            }
        // Keep only blade pixels that grow out of the grass mass: flood fill (8-connected) upward from
        // solid-ish pixels at/below yb through tip pixels with alpha >= 110. Floating specks are dropped;
        // pixels touching a kept blade keep their soft alpha (anti-aliasing).
        if (connectedTips)
        {
            var keep = new bool[w * h];
            var q = new Queue<int>();
            for (int y = fieldTop; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (y >= yb[x] && fg[y * s + x * 4 + 3] >= 110) { keep[i] = true; q.Enqueue(i); }
                }
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || xx >= w || yy < fieldTop || yy >= h) continue;
                        int j = yy * w + xx;
                        if (keep[j] || fg[yy * s + xx * 4 + 3] < 110) continue;
                        keep[j] = true; q.Enqueue(j);
                    }
            }
            int dropped = 0;
            for (int y = fieldTop; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, o = y * s + x * 4;
                    if (y >= yb[x] || keep[i] || fg[o + 3] == 0) continue;
                    bool nearKept = false;
                    for (int dy = -1; dy <= 1 && !nearKept; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= 0 && xx < w && yy >= fieldTop && yy < h && keep[yy * w + xx]) { nearKept = true; break; }
                        }
                    if (!nearKept) { fg[o + 3] = 0; partial[i] = false; dropped++; }
                }
            Console.WriteLine("dropped floating tip pixels: " + dropped);
        }
        // de-fringe partial blade pixels with the color of nearby clearly-lit grass
        var outPx = (byte[])fg.Clone();
        const int R = 2;
        for (int y = fieldTop; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x; if (!partial[i]) continue;
                long sb = 0, sg = 0, sr = 0; int c = 0;
                for (int dy = -R; dy <= R; dy++)
                {
                    int yy = y + dy; if (yy < 0 || yy >= h) continue;
                    for (int dx = -R; dx <= R; dx++)
                    {
                        int xx = x + dx; if (xx < 0 || xx >= w) continue;
                        if (lum[yy * w + xx] < keyHi) continue;
                        int oo = yy * s + xx * 4;
                        sb += px[oo]; sg += px[oo + 1]; sr += px[oo + 2]; c++;
                    }
                }
                int o = y * s + x * 4;
                if (c > 0) { outPx[o] = (byte)(sb / c); outPx[o + 1] = (byte)(sg / c); outPx[o + 2] = (byte)(sr / c); }
            }
        SaveBgra(outPx, w, h, s, outPng);
        var dbg = new byte[outPx.Length];
        for (int k = 0; k < outPx.Length; k += 4) { byte a = outPx[k + 3]; dbg[k] = a; dbg[k + 1] = a; dbg[k + 2] = a; dbg[k + 3] = 255; }
        // draw yb in red on the debug mask
        for (int x = 0; x < w; x++) { int o = yb[x] * s + x * 4; dbg[o] = 0; dbg[o + 1] = 0; dbg[o + 2] = 255; }
        SaveBgra(dbg, w, h, s, maskDebug);
        return string.Format("near-grass top yb: min {0}, max {1}; at x=1450..2050: {2} {3} {4} {5} {6}",
            Min(yb), Max(yb), yb[1450], yb[1600], yb[1750], yb[1900], yb[2050]);
    }

    static int Min(int[] a) { int m = int.MaxValue; foreach (int v in a) if (v < m) m = v; return m; }
    static int Max(int[] a) { int m = int.MinValue; foreach (int v in a) if (v > m) m = v; return m; }

    // Draws `text` in the given font/color, cropped tight with padding. Returns "w h".
    public static string MakeTextPng(string text, string fontName, float emSize, int argb, string outPng, int pad)
    {
        using (var path = new System.Drawing.Drawing2D.GraphicsPath())
        using (var ff = new FontFamily(fontName))
        {
            path.AddString(text, ff, (int)FontStyle.Regular, emSize, new PointF(0, 0), StringFormat.GenericTypographic);
            var bb = path.GetBounds();
            int w = (int)Math.Ceiling(bb.Width) + pad * 2, h = (int)Math.Ceiling(bb.Height) + pad * 2;
            using (var m = new System.Drawing.Drawing2D.Matrix()) { m.Translate(pad - bb.X, pad - bb.Y); path.Transform(m); }
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            using (var br = new SolidBrush(Color.FromArgb(argb)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.FillPath(br, path);
                bmp.Save(outPng, ImageFormat.Png);
            }
            return w + " " + h;
        }
    }

    // Crops an RGBA image to its visible (alpha > 8) bounds, scales it to targetW with high-quality
    // premultiplied resampling, adds `pad` transparent pixels. Returns "w h".
    public static string ScaleToPng(string src, string outPng, int targetW, int pad)
    {
        using (var b = new Bitmap(src))
        {
            int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
            var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[bd.Stride * b.Height];
            Marshal.Copy(bd.Scan0, px, 0, px.Length);
            int st = bd.Stride;
            b.UnlockBits(bd);
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (px[y * st + x * 4 + 3] > 8)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            int tw = targetW, th = (int)Math.Round((double)ch * targetW / cw);
            using (var dst = new Bitmap(tw + pad * 2, th + pad * 2, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(dst))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.DrawImage(b, new Rectangle(pad, pad, tw, th), minX, minY, cw, ch, GraphicsUnit.Pixel, ia);
                dst.Save(outPng, ImageFormat.Png);
            }
            return string.Format("{0} {1} (cropped from {2}x{3} at {4},{5})", tw + pad * 2, th + pad * 2, cw, ch, minX, minY);
        }
    }

    // Relights a flat sticker so it sits in the sunset scene: exposure + warm tint + slight desaturation,
    // darker toward the bottom (in the grass) and away from the light, a warm rim on edges facing the
    // light (lightX/lightY = direction toward the sun in image coords), and fine monochrome grain.
    public static void Grade(string src, string outPng, double exposure, double tintR, double tintG, double tintB,
        double desat, double bottomDark, double sideDark, double lightX, double lightY,
        int rimR, int rimG, int rimB, double rimStrength, int rimDist, int grain)
    {
        int w, h, s;
        var px = LoadBgra(src, out w, out h, out s);
        var outPx = (byte[])px.Clone();
        double ll = Math.Sqrt(lightX * lightX + lightY * lightY); lightX /= ll; lightY /= ll;
        // visible bounds for the gradients
        int minY = h, maxY = 0, minX = w, maxX = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (px[y * s + x * 4 + 3] > 8) { if (y < minY) minY = y; if (y > maxY) maxY = y; if (x < minX) minX = x; if (x > maxX) maxX = x; }
        var rnd = new Random(12345);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4;
                int a = px[o + 3]; if (a == 0) continue;
                double b = px[o] / 255.0, g = px[o + 1] / 255.0, r = px[o + 2] / 255.0;
                double l = 0.299 * r + 0.587 * g + 0.114 * b;
                r = r + (l - r) * desat; g = g + (l - g) * desat; b = b + (l - b) * desat;
                double ty = (double)(y - minY) / Math.Max(1, maxY - minY);          // 0 top .. 1 bottom
                double tx = (double)(x - minX) / Math.Max(1, maxX - minX);          // 0 left .. 1 right
                // position along the light direction: 0 = side facing the sun, 1 = far side
                double tl = 0.5 - 0.5 * ((tx - 0.5) * lightX + (ty - 0.5) * lightY) * 1.4;
                tl = Math.Max(0, Math.Min(1, tl));
                double shade = exposure * (1 - bottomDark * ty * ty) * (1 - sideDark * tl);
                r *= shade * tintR; g *= shade * tintG; b *= shade * tintB;
                // rim: how much transparent space lies toward the light from this pixel
                double rim = 0; int samples = 0;
                for (int d = 2; d <= rimDist; d += 2)
                {
                    int sx = (int)Math.Round(x + lightX * d), sy = (int)Math.Round(y + lightY * d);
                    double sa = (sx < 0 || sy < 0 || sx >= w || sy >= h) ? 0 : px[sy * s + sx * 4 + 3] / 255.0;
                    rim += (1 - sa) * (1.0 - (double)d / (rimDist + 2)); samples++;
                }
                rim = rim / samples * 2.0 * rimStrength * (1 - 0.8 * ty);
                r += rimR / 255.0 * rim; g += rimG / 255.0 * rim; b += rimB / 255.0 * rim;
                double n = (rnd.NextDouble() - 0.5) * 2 * grain / 255.0;
                r += n; g += n; b += n;
                outPx[o + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(r * 255)));
                outPx[o + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(g * 255)));
                outPx[o] = (byte)Math.Max(0, Math.Min(255, Math.Round(b * 255)));
            }
        SaveBgra(outPx, w, h, s, outPng);
    }

    // Hair sway mask for the cupcake sticker. Static = face (cream pixels, holes filled so eyes/mouth are
    // included) plus everything below the face (the wrapper). Weight grows with horizontal distance from
    // the face (pigtails/ribbons = 1, crown = base), is faded near the face edge so it never warps,
    // and extends `reach` px beyond the hair outline so tips can swing outward.
    public static string BuildHairMask(string flat, string maskOut, string debugOut, byte[][] rawOut,
        double baseW, int reach, int faceFade)
    {
        int w, h, s;
        var px = LoadBgra(flat, out w, out h, out s);
        int n = w * h;
        var cream = new bool[n]; var opaque = new bool[n];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * s + x * 4, i = y * w + x;
                int b = px[o], g = px[o + 1], r = px[o + 2], a = px[o + 3];
                opaque[i] = a > 40;
                cream[i] = a > 200 && r > 200 && g >= r * 0.88 && b <= g * 0.95 && b > 120;
            }
        // largest connected cream component = face
        var comp = new int[n]; int best = -1, bestSize = 0, label = 0;
        var q = new Queue<int>();
        for (int i0 = 0; i0 < n; i0++)
        {
            if (!cream[i0] || comp[i0] != 0) continue;
            label++; int size = 0; comp[i0] = label; q.Enqueue(i0);
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w; size++;
                if (x > 0 && cream[i - 1] && comp[i - 1] == 0) { comp[i - 1] = label; q.Enqueue(i - 1); }
                if (x < w - 1 && cream[i + 1] && comp[i + 1] == 0) { comp[i + 1] = label; q.Enqueue(i + 1); }
                if (y > 0 && cream[i - w] && comp[i - w] == 0) { comp[i - w] = label; q.Enqueue(i - w); }
                if (y < h - 1 && cream[i + w] && comp[i + w] == 0) { comp[i + w] = label; q.Enqueue(i + w); }
            }
            if (size > bestSize) { bestSize = size; best = label; }
        }
        var face = new bool[n];
        for (int i = 0; i < n; i++) face[i] = comp[i] == best;
        // fill holes: anything not reachable from the border without crossing face pixels is face
        var outside = new bool[n];
        for (int x = 0; x < w; x++) { if (!face[x]) { outside[x] = true; q.Enqueue(x); } int j = (h - 1) * w + x; if (!face[j]) { outside[j] = true; q.Enqueue(j); } }
        for (int y = 0; y < h; y++) { int j = y * w; if (!face[j]) { outside[j] = true; q.Enqueue(j); } j = y * w + w - 1; if (!face[j]) { outside[j] = true; q.Enqueue(j); } }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % w, y = i / w;
            if (x > 0 && !face[i - 1] && !outside[i - 1]) { outside[i - 1] = true; q.Enqueue(i - 1); }
            if (x < w - 1 && !face[i + 1] && !outside[i + 1]) { outside[i + 1] = true; q.Enqueue(i + 1); }
            if (y > 0 && !face[i - w] && !outside[i - w]) { outside[i - w] = true; q.Enqueue(i - w); }
            if (y < h - 1 && !face[i + w] && !outside[i + w]) { outside[i + w] = true; q.Enqueue(i + w); }
        }
        int fMinX = w, fMaxX = 0, fMinY = h, fMaxY = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!outside[i]) { face[i] = true; if (x < fMinX) fMinX = x; if (x > fMaxX) fMaxX = x; if (y < fMinY) fMinY = y; if (y > fMaxY) fMaxY = y; }
            }
        double fcx = (fMinX + fMaxX) / 2.0, fhw = (fMaxX - fMinX) / 2.0;
        int wrapperTop = fMaxY - 6;
        // static region = face + wrapper rows
        var stat = new bool[n];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = y * w + x; stat[i] = face[i] || (y >= wrapperTop && opaque[i]) || y >= fMaxY + 4; }
        // chamfer distances: to static region (dS) and to hair pixels (dH)
        var dS = Chamfer(stat, w, h);
        var hair = new bool[n];
        for (int i = 0; i < n; i++) hair[i] = opaque[i] && !stat[i];
        var dH = Chamfer(hair, w, h);
        var mask = new byte[n];
        var dbg = new byte[px.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, o = y * s + x * 4;
                double m = 0;
                if (!stat[i] && dH[i] <= reach)
                {
                    double lat = (Math.Abs(x - fcx) - fhw * 0.85) / (fhw * 0.9);
                    lat = Math.Max(0, Math.Min(1, lat)); lat = lat * lat * (3 - 2 * lat);
                    m = Math.Max(baseW, lat);
                    m *= Math.Max(0, Math.Min(1, dS[i] / (double)faceFade));            // never warp the face edge
                    if (!hair[i]) m *= Math.Max(0, 1 - dH[i] / (double)(reach + 1)) * 0.5 + 0.5; // halo outside hair
                }
                mask[i] = (byte)Math.Round(255 * m);
                // debug: cupcake with mask in red, static region tinted blue
                byte pb = px[o], pg = px[o + 1], pr = px[o + 2]; int pa = px[o + 3];
                double fb = (pb * pa + 40 * (255 - pa)) / 255.0, fgc = (pg * pa + 40 * (255 - pa)) / 255.0, fr = (pr * pa + 40 * (255 - pa)) / 255.0;
                double mm = mask[i] / 255.0;
                fr = fr * (1 - mm * 0.8) + 255 * mm * 0.8; fgc = fgc * (1 - mm * 0.8); fb = fb * (1 - mm * 0.8);
                if (stat[i]) { fb = fb * 0.6 + 255 * 0.4; }
                dbg[o] = (byte)fb; dbg[o + 1] = (byte)fgc; dbg[o + 2] = (byte)Math.Min(255, fr); dbg[o + 3] = 255;
            }
        rawOut[0] = mask;
        var mp = new byte[px.Length];
        for (int i = 0; i < n; i++) { int o = (i / w) * s + (i % w) * 4; mp[o] = mp[o + 1] = mp[o + 2] = mask[i]; mp[o + 3] = 255; }
        SaveBgra(mp, w, h, s, maskOut);
        SaveBgra(dbg, w, h, s, debugOut);
        return string.Format("{0}x{1} face bbox x {2}-{3} y {4}-{5}, wrapperTop {6}", w, h, fMinX, fMaxX, fMinY, fMaxY, wrapperTop);
    }

    static int[] Chamfer(bool[] src, int w, int h)
    {
        const int INF = 1 << 28;
        var d = new int[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = src[i] ? 0 : INF;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x, v = d[i];
                if (x > 0) v = Math.Min(v, d[i - 1] + 3);
                if (y > 0) { v = Math.Min(v, d[i - w] + 3); if (x > 0) v = Math.Min(v, d[i - w - 1] + 4); if (x < w - 1) v = Math.Min(v, d[i - w + 1] + 4); }
                d[i] = v;
            }
        for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x, v = d[i];
                if (x < w - 1) v = Math.Min(v, d[i + 1] + 3);
                if (y < h - 1) { v = Math.Min(v, d[i + w] + 3); if (x < w - 1) v = Math.Min(v, d[i + w + 1] + 4); if (x > 0) v = Math.Min(v, d[i + w - 1] + 4); }
                d[i] = v;
            }
        for (int i = 0; i < d.Length; i++) d[i] = d[i] / 3;
        return d;
    }

    // CPU re-implementation of foliagesway.frag (UV mode, noise.g ~ 0.5) to preview one frame.
    public static void SimulateSway(string layer, byte[] mask, string outPng, double t,
        double speed, double strength, double phaseK, double power, double ratio)
    {
        int w, h, s;
        var px = LoadBgra(layer, out w, out h, out s);
        var o2 = new byte[px.Length];
        double aspect = (double)w / h * ratio;
        double nz = 1.0 / aspect, nw = aspect;
        double amp0 = strength * strength * 0.005;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double u = (x + 0.5) / w, v = (y + 0.5) / h;
                double amp = amp0 * mask[y * w + x] / 255.0;
                double ph = (0.5 * Math.PI * 2 + u * 10 + v * 5) * phaseK;
                double[] k1 = { 1, -0.16161616, 0.0083333, -0.00019841 };
                double[] k2 = { -0.5, 0.041666666, -0.0013888889, 0.000024801587 };
                double sx = 0, sy = 0;
                for (int k = 0; k < 4; k++)
                {
                    double a = Math.Sin(ph + speed * t * k1[k]); sx += Math.Pow(Math.Abs(a), power) * Math.Sign(a);
                    double c = Math.Sin(0.4 + ph + speed * t * k2[k]); sy += Math.Pow(Math.Abs(c), power) * Math.Sign(c);
                }
                double su = u + nz * sx * amp, sv = v + nw * sy * amp;
                int xx = (int)Math.Floor(su * w), yy = (int)Math.Floor(sv * h);
                int o = y * s + x * 4;
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) { o2[o + 3] = 0; continue; }
                int so = yy * s + xx * 4;
                o2[o] = px[so]; o2[o + 1] = px[so + 1]; o2[o + 2] = px[so + 2]; o2[o + 3] = px[so + 3];
            }
        SaveBgra(o2, w, h, s, outPng);
    }

    // photo, then layer PNG at top-left (lx, ly) in image coords, then the foreground cutout on top.
    public static void Composite(string photo, string layer, int lx, int ly, string fg, string outPng)
    {
        using (var bmp = new Bitmap(photo))
        using (var canvas = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(canvas))
        using (var l = new Bitmap(layer))
        using (var f = new Bitmap(fg))
        {
            g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
            g.DrawImage(l, lx, ly, l.Width, l.Height);
            g.DrawImage(f, 0, 0, f.Width, f.Height);
            canvas.Save(outPng, ImageFormat.Png);
        }
    }

    // Cuts a polygon region out of `src` into its own image (cropped to rect rx,ry,rw,rh) and writes
    // the remainder (src minus polygon) to `restOut`. polygon = flat list x0,y0,x1,y1,... in src coords.
    public static void CutPiece(string src, string restOut, string pieceOut, int[] poly, int rx, int ry, int rw, int rh)
    {
        int w, h, s;
        var px = LoadBgra(src, out w, out h, out s);
        var inside = new bool[w * h];
        using (var m = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(m))
            {
                g.Clear(Color.Black);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                var pts = new Point[poly.Length / 2];
                for (int k = 0; k < pts.Length; k++) pts[k] = new Point(poly[2 * k], poly[2 * k + 1]);
                g.FillPolygon(Brushes.White, pts);
            }
            var bd = m.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var mp = new byte[bd.Stride * h];
            Marshal.Copy(bd.Scan0, mp, 0, mp.Length);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) inside[y * w + x] = mp[y * bd.Stride + x * 4] > 128;
            m.UnlockBits(bd);
        }
        var rest = (byte[])px.Clone();
        int ps = rw * 4;
        var piece = new byte[ps * rh];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!inside[y * w + x]) continue;
                int o = y * s + x * 4;
                int px2 = x - rx, py2 = y - ry;
                if (px2 >= 0 && py2 >= 0 && px2 < rw && py2 < rh)
                {
                    int po = py2 * ps + px2 * 4;
                    piece[po] = px[o]; piece[po + 1] = px[o + 1]; piece[po + 2] = px[o + 2]; piece[po + 3] = px[o + 3];
                    rest[o + 3] = 0;
                }
            }
        SaveBgra(rest, w, h, s, restOut);
        SaveBgra(piece, rw, rh, ps, pieceOut);
    }

    // CPU version of foliagesway vertex mode on a single quad: moving corners get weight 1, fixed 0;
    // displacement is linear across the quad (it is an affine shear). hingeRight: fixed edge is x = w.
    public static void SimulateHinge(string piece, string outPng, double t, double speed, double strength,
        double phase, double dirX, double dirY, bool hingeRight)
    {
        int w, h, s;
        var px = LoadBgra(piece, out w, out h, out s);
        var o2 = new byte[px.Length];
        double[] k1 = { 1, -0.16161616, 0.0083333, -0.00019841 };
        double[] k2 = { -0.5, 0.041666666, -0.0013888889, 0.000024801587 };
        double sx = 0, sy = 0;
        for (int k = 0; k < 4; k++) { sx += Math.Sin(phase + speed * t * k1[k]); sy += Math.Sin(0.4 + phase + speed * t * k2[k]); }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double u = (x + 0.5) / w;
                double wt = hingeRight ? 1 - u : u;
                double dx = sx * strength * 100 * wt * dirX, dy = -sy * strength * 100 * wt * dirY; // scene y is up
                int xx = (int)Math.Round(x - dx), yy = (int)Math.Round(y - dy);
                int o = y * s + x * 4;
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                int so = yy * s + xx * 4;
                o2[o] = px[so]; o2[o + 1] = px[so + 1]; o2[o + 2] = px[so + 2]; o2[o + 3] = px[so + 3];
            }
        SaveBgra(o2, w, h, s, outPng);
    }

    // Draws `over` onto `baseImg` at (x, y) and saves to outPng (alpha-composited).
    public static void Overlay(string baseImg, string over, int x, int y, string outPng)
    {
        using (var b = new Bitmap(baseImg))
        using (var c = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(c))
        using (var o = new Bitmap(over))
        {
            g.DrawImage(b, 0, 0, b.Width, b.Height);
            g.DrawImage(o, x, y, o.Width, o.Height);
            c.Save(outPng, ImageFormat.Png);
        }
    }

    // Upscaled copy of an RGBA image on a checker background with a labeled grid every `step` px.
    public static void GridView(string src, string outPng, int step, int zoom)
    {
        using (var b = new Bitmap(src))
        using (var c = new Bitmap(b.Width * zoom, b.Height * zoom, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(c))
        using (var f = new Font("Segoe UI", 9))
        {
            for (int y = 0; y < c.Height; y += 16) for (int x = 0; x < c.Width; x += 16)
                    using (var br = new SolidBrush(((x + y) / 16) % 2 == 0 ? Color.FromArgb(70, 90, 70) : Color.FromArgb(55, 75, 55)))
                        g.FillRectangle(br, x, y, 16, 16);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.DrawImage(b, 0, 0, c.Width, c.Height);
            using (var p = new Pen(Color.FromArgb(160, 0, 255, 255)))
            {
                for (int x = 0; x < b.Width; x += step) { g.DrawLine(p, x * zoom, 0, x * zoom, c.Height); g.DrawString(x.ToString(), f, Brushes.Yellow, x * zoom + 2, 2); }
                for (int y = 0; y < b.Height; y += step) { g.DrawLine(p, 0, y * zoom, c.Width, y * zoom); g.DrawString(y.ToString(), f, Brushes.Yellow, 2, y * zoom + 2); }
            }
            c.Save(outPng, ImageFormat.Png);
        }
    }

    public static void Crop(string src, int x, int y, int w, int h, string outPng)
    {
        using (var b = new Bitmap(src))
        using (var c = b.Clone(new Rectangle(x, y, w, h), PixelFormat.Format32bppArgb))
            c.Save(outPng, ImageFormat.Png);
    }

    public static string Sample(string path, int[] xs, int y0, int y1, int step)
    {
        int w, h, s;
        var px = LoadBgra(path, out w, out h, out s);
        var sb = new StringBuilder();
        sb.Append("y    ");
        foreach (int x in xs) sb.Append(string.Format("| x={0,-14}", x));
        sb.AppendLine();
        for (int y = y0; y <= y1; y += step)
        {
            sb.Append(string.Format("{0,-5}", y));
            foreach (int x in xs)
            {
                int o = y * s + x * 4;
                int b = px[o], g = px[o + 1], r = px[o + 2];
                int lum = (299 * r + 587 * g + 114 * b) / 1000;
                sb.Append(string.Format("| {0,3},{1,3},{2,3} L{3,-3}", r, g, b, lum));
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
