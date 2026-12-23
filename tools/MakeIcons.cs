using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

class MakeIcons
{
    static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static byte[] MakeDib(int S, string glyph, bool latin, bool dark)
    {
        using (Bitmap bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Rectangle full = new Rectangle(0, 0, S, S);
            using (GraphicsPath gp = RoundRect(full, (int)Math.Round(S * 0.24)))
            using (SolidBrush bg = new SolidBrush(dark ? Color.FromArgb(255, 38, 38, 41) : Color.FromArgb(255, 246, 246, 246)))
            {
                g.FillPath(bg, gp);
            }
            float px = (latin ? 0.64f : 0.60f) * S;
            using (Font f = new Font(latin ? "Segoe UI" : "Microsoft YaHei UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush br = new SolidBrush(dark ? Color.FromArgb(255, 250, 250, 250) : Color.FromArgb(255, 25, 25, 25)))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                float dy = latin ? 0f : (float)-Math.Max(0.5, S * 0.015);
                g.DrawString(glyph, f, br, new RectangleF(0, dy, S, S), sf);
            }
            BitmapData bd = bmp.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] xor = new byte[S * S * 4];
                int stride = bd.Stride;
                byte[] row = new byte[Math.Abs(stride)];
                for (int y = 0; y < S; y++)
                {
                    Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * stride), row, 0, Math.Abs(stride));
                    // DIB is bottom-up; pixel format in memory is BGRA already
                    Array.Copy(row, 0, xor, (S - 1 - y) * S * 4, S * 4);
                }
                int andStride = ((S + 31) / 32) * 4;
                byte[] andMask = new byte[andStride * S];
                byte[] header = new byte[40];
                BitConverter.GetBytes(40).CopyTo(header, 0);
                BitConverter.GetBytes(S).CopyTo(header, 4);
                BitConverter.GetBytes(S * 2).CopyTo(header, 8);
                BitConverter.GetBytes((short)1).CopyTo(header, 12);
                BitConverter.GetBytes((short)32).CopyTo(header, 14);
                BitConverter.GetBytes(0).CopyTo(header, 16);
                BitConverter.GetBytes(xor.Length + andMask.Length).CopyTo(header, 20);
                byte[] img = new byte[header.Length + xor.Length + andMask.Length];
                Buffer.BlockCopy(header, 0, img, 0, 40);
                Buffer.BlockCopy(xor, 0, img, 40, xor.Length);
                Buffer.BlockCopy(andMask, 0, img, 40 + xor.Length, andMask.Length);
                return img;
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }
    }

    static void WriteIcon(string path, string glyph, bool latin, bool dark)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64 };
        List<byte[]> imgs = new List<byte[]>();
        foreach (int S in sizes) imgs.Add(MakeDib(S, glyph, latin, dark));
        using (BinaryWriter bw = new BinaryWriter(File.Create(path)))
        {
            bw.Write((short)0);
            bw.Write((short)1);
            bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int S = sizes[i];
                bw.Write((byte)(S >= 256 ? 0 : S));
                bw.Write((byte)(S >= 256 ? 0 : S));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(imgs[i].Length);
                bw.Write(offset);
                offset += imgs[i].Length;
            }
            foreach (byte[] img in imgs) bw.Write(img);
        }
    }

    static void Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rime", "icons");
        Directory.CreateDirectory(dir);
        WriteIcon(Path.Combine(dir, "ime_zh.ico"), "\u4e2d", false, true);
        WriteIcon(Path.Combine(dir, "ime_en.ico"), "A", true, true);
        Console.WriteLine("written to " + dir);
    }
}
