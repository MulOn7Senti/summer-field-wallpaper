using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

public static class Cap
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static string List(string contains)
    {
        var sb = new StringBuilder();
        EnumWindows((h, l) =>
        {
            var t = new StringBuilder(256); GetWindowText(h, t, 256);
            if (t.Length > 0 && t.ToString().IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                RECT r; GetWindowRect(h, out r);
                sb.AppendFormat("{0} '{1}' vis={2} {3},{4}-{5},{6}\n", h, t, IsWindowVisible(h), r.L, r.T, r.R, r.B);
            }
            return true;
        }, IntPtr.Zero);
        return sb.ToString();
    }

    public static IntPtr Find(string contains)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            var t = new StringBuilder(256); GetWindowText(h, t, 256);
            if (IsWindowVisible(h) && t.ToString() == contains) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // PW_RENDERFULLCONTENT (2) captures DirectX content even when covered
    public static string Grab(IntPtr h, string outPng)
    {
        RECT r; GetClientRect(h, out r);
        int w = r.R - r.L, hh = r.B - r.T;
        using (var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr dc = g.GetHdc();
                bool ok = PrintWindow(h, dc, 3);   // client only + full content
                g.ReleaseHdc(dc);
                if (!ok) return "PrintWindow failed";
            }
            bmp.Save(outPng, ImageFormat.Png);
        }
        return w + "x" + hh;
    }
}
