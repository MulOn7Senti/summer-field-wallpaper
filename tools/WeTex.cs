using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Minimal Wallpaper Engine .tex reader/writer (TEXV0005 / TEXI0001 / TEXB000x).
public static class WeTex
{
    static string ReadMagic(BinaryReader r)
    {
        var sb = new StringBuilder();
        byte b;
        while ((b = r.ReadByte()) != 0) sb.Append((char)b);
        return sb.ToString();
    }

    // Returns a description and writes the first mipmap of the first image to outPath
    // (raw embedded file for JPEG/PNG, or a PNG for raw R8/RGBA8888 data).
    public static string ExtractMip0(string texPath, string outPath)
    {
        using (var r = new BinaryReader(File.OpenRead(texPath)))
        {
            string v = ReadMagic(r), i = ReadMagic(r);
            int format = r.ReadInt32(), flags = r.ReadInt32();
            int texW = r.ReadInt32(), texH = r.ReadInt32(), imgW = r.ReadInt32(), imgH = r.ReadInt32();
            uint unk = r.ReadUInt32();
            string b = ReadMagic(r);
            int ver = b[b.Length - 1] - '0';
            int imageCount = r.ReadInt32();
            int fif = -1, mp4 = 0;
            if (ver >= 3) fif = r.ReadInt32();
            if (ver >= 4) mp4 = r.ReadInt32();
            int mipCount = r.ReadInt32();
            int w = r.ReadInt32(), h = r.ReadInt32();
            int lz4 = 0, dsize = 0;
            if (ver >= 2) { lz4 = r.ReadInt32(); dsize = r.ReadInt32(); }
            int count = r.ReadInt32();
            byte[] data = r.ReadBytes(count);
            if (lz4 != 0) data = Lz4Block(data, dsize);
            string desc = string.Format("{0}/{1}/{2} format={3} flags={4} tex={5}x{6} img={7}x{8} unk={9:x8} images={10} fif={11} mips={12} mip0={13}x{14} lz4={15}",
                v, i, b, format, flags, texW, texH, imgW, imgH, unk, imageCount, fif, mipCount, w, h, lz4);
            if (fif != -1) { File.WriteAllBytes(outPath, data); return desc; }
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                var px = new byte[bd.Stride * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int o = y * bd.Stride + x * 4;
                        if (format == 9) { byte g = data[y * w + x]; px[o] = g; px[o + 1] = g; px[o + 2] = g; px[o + 3] = 255; }
                        else if (format == 8) { byte g = data[(y * w + x) * 2]; px[o] = g; px[o + 1] = g; px[o + 2] = g; px[o + 3] = 255; }
                        else { int s = (y * w + x) * 4; px[o] = data[s + 2]; px[o + 1] = data[s + 1]; px[o + 2] = data[s]; px[o + 3] = data[s + 3]; }
                    }
                Marshal.Copy(px, 0, bd.Scan0, px.Length);
                bmp.UnlockBits(bd);
                bmp.Save(outPath, ImageFormat.Png);
            }
            return desc;
        }
    }

    static byte[] Lz4Block(byte[] src, int dstSize)
    {
        var dst = new byte[dstSize];
        int si = 0, di = 0;
        while (si < src.Length)
        {
            int token = src[si++];
            int lit = token >> 4;
            if (lit == 15) { int add; do { add = src[si++]; lit += add; } while (add == 255); }
            Buffer.BlockCopy(src, si, dst, di, lit); si += lit; di += lit;
            if (si >= src.Length) break;
            int off = src[si] | (src[si + 1] << 8); si += 2;
            int ml = token & 15;
            if (ml == 15) { int add; do { add = src[si++]; ml += add; } while (add == 255); }
            ml += 4;
            int from = di - off;
            for (int k = 0; k < ml; k++) dst[di++] = dst[from + k];
        }
        return dst;
    }

    // Writes a .tex the same way the Wallpaper Engine editor does for an imported PNG:
    // RGBA8888, ClampUVs, one image, one mip, PNG embedded (FreeImage format 13).
    public static void WritePngTex(string pngPath, string texPath)
    {
        byte[] png = File.ReadAllBytes(pngPath);
        int w, h; uint avg;
        using (var bmp = new Bitmap(pngPath))
        {
            w = bmp.Width; h = bmp.Height;
            avg = AverageColor(bmp);
        }
        using (var wr = new BinaryWriter(File.Create(texPath)))
        {
            wr.Write(Encoding.ASCII.GetBytes("TEXV0005\0"));
            wr.Write(Encoding.ASCII.GetBytes("TEXI0001\0"));
            wr.Write(0);          // format RGBA8888
            wr.Write(2);          // flags: ClampUVs
            wr.Write(w); wr.Write(h); wr.Write(w); wr.Write(h);
            wr.Write(avg);
            wr.Write(Encoding.ASCII.GetBytes("TEXB0004\0"));
            wr.Write(1);          // image count
            wr.Write(13);         // FreeImage format: PNG
            wr.Write(0);          // not mp4
            wr.Write(1);          // mip count
            wr.Write(w); wr.Write(h);
            wr.Write(0); wr.Write(0); // not lz4
            wr.Write(png.Length);
            wr.Write(png);
        }
    }

    // Writes a single-channel (R8) mask .tex like the editor's painted masks: format 9, flags 2,
    // TEXB0004, raw (FreeImage -1), one mip, LZ4 block. The LZ4 block is literal-only (valid LZ4).
    public static void WriteR8Tex(byte[] data, int w, int h, string texPath)
    {
        if (data.Length != w * h) throw new ArgumentException("mask size mismatch");
        var lz = new MemoryStream();
        int len = data.Length;
        lz.WriteByte(0xF0);                       // token: 15+ literals, no match
        int rest = len - 15;
        while (rest >= 255) { lz.WriteByte(255); rest -= 255; }
        lz.WriteByte((byte)rest);
        lz.Write(data, 0, len);
        byte[] block = lz.ToArray();
        if (!Equal(Lz4Block(block, len), data)) throw new Exception("lz4 self-check failed");
        using (var wr = new BinaryWriter(File.Create(texPath)))
        {
            wr.Write(Encoding.ASCII.GetBytes("TEXV0005\0"));
            wr.Write(Encoding.ASCII.GetBytes("TEXI0001\0"));
            wr.Write(9);          // format R8
            wr.Write(2);          // flags: ClampUVs
            wr.Write(w); wr.Write(h); wr.Write(w); wr.Write(h);
            wr.Write(0xff000000u);
            wr.Write(Encoding.ASCII.GetBytes("TEXB0004\0"));
            wr.Write(1);          // image count
            wr.Write(-1);         // raw, no FreeImage container
            wr.Write(0);          // not mp4
            wr.Write(1);          // mip count
            wr.Write(w); wr.Write(h);
            wr.Write(1);          // lz4 compressed
            wr.Write(len);        // decompressed size
            wr.Write(block.Length);
            wr.Write(block);
        }
    }

    static bool Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static uint AverageColor(Bitmap bmp)
    {
        var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new byte[bd.Stride * bmp.Height];
        Marshal.Copy(bd.Scan0, px, 0, px.Length);
        bmp.UnlockBits(bd);
        double r = 0, g = 0, b = 0, a = 0;
        for (int o = 0; o < px.Length; o += 4)
        {
            double al = px[o + 3] / 255.0;
            b += px[o] * al; g += px[o + 1] * al; r += px[o + 2] * al; a += al;
        }
        if (a <= 0) return 0xff000000;
        uint R = (uint)(r / a), G = (uint)(g / a), B = (uint)(b / a);
        return R | (G << 8) | (B << 16) | 0xff000000u;
    }
}
