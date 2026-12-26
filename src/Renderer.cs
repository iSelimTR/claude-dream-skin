using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ClaudeDreamSkin
{
    internal sealed class Look
    {
        public double Brightness, ImageOpacity, Blur, Sidebar, Chat, SidebarWidth, ShiftX;
        public static Look From(Store s)
        {
            return new Look
            {
                Brightness = s.Get("brightness") / 100.0, ImageOpacity = s.Get("imageOpacity") / 100.0, Blur = s.Get("blur"),
                Sidebar = s.Get("sidebarOpacity") / 100.0, Chat = s.Get("chatOpacity") / 100.0, SidebarWidth = s.Get("sidebarWidth"), ShiftX = s.Get("shiftX") / 100.0
            };
        }
    }

    internal static class Renderer
    {
        public static Bitmap LoadImage(string path)
        {
            // 从内存解码，避免锁住主题文件。
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var img = Image.FromStream(ms))
            {
                if (img.Width > 12000 || img.Height > 12000) throw new InvalidDataException("图片边长超过 12000 像素");
                if (img.PropertyIdList.Contains(0x112))
                {
                    int o = img.GetPropertyItem(0x112).Value[0];
                    if (o == 3) img.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    else if (o == 6) img.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    else if (o == 8) img.RotateFlip(RotateFlipType.Rotate270FlipNone);
                }
                double k = Math.Min(1.0, 3840.0 / Math.Max(img.Width, img.Height));
                var b = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(b)) { g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(img, new Rectangle(0, 0, b.Width, b.Height)); }
                return b;
            }
        }

        static Bitmap Cover(Bitmap src, Theme t, double targetX, int w, int h)
        {
            double k = Math.Max((double)w / src.Width, (double)h / src.Height), iw = src.Width * k, ih = src.Height * k;
            // 把人物焦点放到目标位置，再夹到边界内，任何比例都不露边。
            double x = Math.Max(w - iw, Math.Min(0, targetX * w - t.FocusX * iw)), y = Math.Max(h - ih, Math.Min(0, t.TargetY * h - t.FocusY * ih));
            return Scaled(src, w, h, new RectangleF((float)x, (float)y, (float)iw, (float)ih));
        }
        static Bitmap Scaled(Bitmap src, int w, int h, RectangleF dst)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, new[] { new PointF(dst.X, dst.Y), new PointF(dst.Right, dst.Y), new PointF(dst.X, dst.Bottom) }, new RectangleF(0, 0, src.Width, src.Height), GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        static int[] Lock(Bitmap b)
        {
            var px = new int[b.Width * b.Height]; var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(d.Scan0, px, 0, px.Length); b.UnlockBits(d); return px;
        }
        static void Put(Bitmap b, int[] px, PixelFormat f)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, f); Marshal.Copy(px, 0, d.Scan0, px.Length); b.UnlockBits(d);
        }

        static void Box(int[] a, int[] o, int w, int h, int r)
        {
            // 横向盒式模糊并转置，调用两次得到完整二维模糊。
            Parallel.For(0, h, y =>
            {
                int n = 2 * r + 1, sr = 0, sg = 0, sb = 0, row = y * w;
                for (int i = -r; i <= r; i++) { int p = a[row + Math.Max(0, Math.Min(w - 1, i))]; sr += (p >> 16) & 255; sg += (p >> 8) & 255; sb += p & 255; }
                for (int x = 0; x < w; x++)
                {
                    o[x * h + y] = (255 << 24) | (((sr + r) / n) << 16) | (((sg + r) / n) << 8) | ((sb + r) / n);
                    int p = a[row + Math.Min(w - 1, x + r + 1)], q = a[row + Math.Max(0, x - r)];
                    sr += ((p >> 16) & 255) - ((q >> 16) & 255); sg += ((p >> 8) & 255) - ((q >> 8) & 255); sb += (p & 255) - (q & 255);
                }
            });
        }
        static Bitmap Blur(Bitmap src, double radius)
        {
            int f = radius >= 12 ? 8 : radius >= 4 ? 4 : 2, w = Math.Max(2, src.Width / f), h = Math.Max(2, src.Height / f);
            using (var small = Scaled(src, w, h, new RectangleF(0, 0, w, h)))
            {
                int[] a = Lock(small), b = new int[a.Length]; int r = Math.Max(1, (int)Math.Round(radius / f));
                for (int i = 0; i < 3; i++) { Box(a, b, w, h, r); Box(b, a, h, w, r); }
                Put(small, a, PixelFormat.Format32bppArgb);
                return Scaled(small, src.Width, src.Height, new RectangleF(0, 0, src.Width, src.Height));
            }
        }

        static double Smooth(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

        // 输出为预乘 Alpha 位图；rim 是四周淡金描边的宽度，最大化时为 0。
        public static Bitmap Render(Bitmap src, Theme t, Look k, int w, int h, float dpi, int rim, float corner)
        {
            int[] clear, frost;
            using (var cover = Cover(src, t, k.ShiftX, w, h))
            {
                using (var fr = Blur(cover, 30 * dpi)) frost = Lock(fr);
                if (k.Blur >= 1) using (var bl = Blur(cover, k.Blur * dpi)) clear = Lock(bl); else clear = Lock(cover);
            }
            // 窄窗口里 Claude 通常会收起侧边栏，此时不再单独画侧边栏区域。
            double side0 = w / dpi < 760 ? 0 : k.SidebarWidth;
            double sw = side0 * dpi, feather = 14 * dpi, content = Math.Max(1, w - sw);
            int br = t.Base.R, bg = t.Base.G, bb = t.Base.B;
            // 每列的混合系数只和 x 有关，预先算好。
            var mix = new double[w]; var veil = new double[w];
            for (int x = 0; x < w; x++)
            {
                double side = side0 < 1 ? 0 : 1 - Smooth((x - sw + feather) / (2 * feather));
                double u = Smooth(((x - sw) / content - .35) / .65);
                mix[x] = side; veil[x] = side * k.Sidebar + (1 - side) * k.Chat * (1 - .55 * u);
            }
            Parallel.For(0, h, y =>
            {
                double floor = .18 * Smooth(((double)y / h - .72) / .28) * k.Chat * 2; // 底部稍压暗，托住输入框
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, c = clear[i], f = frost[i]; double m = mix[x];
                    double v = Math.Min(1, veil[x] + (1 - m) * floor), keep = (1 - v) * k.ImageOpacity;
                    double r = (((c >> 16) & 255) * (1 - m) + ((f >> 16) & 255) * m) * k.Brightness;
                    double g = (((c >> 8) & 255) * (1 - m) + ((f >> 8) & 255) * m) * k.Brightness;
                    double b = ((c & 255) * (1 - m) + (f & 255) * m) * k.Brightness;
                    clear[i] = (255 << 24) | (To(br + (Math.Min(255, r) - br) * keep) << 16) | (To(bg + (Math.Min(255, g) - bg) * keep) << 8) | To(bb + (Math.Min(255, b) - bb) * keep);
                }
            });
            var o = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            if (rim == 0) { Put(o, clear, PixelFormat.Format32bppPArgb); return o; }
            using (var body = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                Put(body, clear, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(o)) using (var tb = new TextureBrush(body)) using (var edge = new SolidBrush(Color.FromArgb(120, t.Accent)))
                using (var outer = Round(0, 0, w, h, corner + rim)) using (var inner = Round(rim, rim, w - 2 * rim, h - 2 * rim, corner))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.FillPath(edge, outer); g.FillPath(tb, inner);
                }
            }
            return o;
        }
        static int To(double v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + .5); }
        public static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath(); float d = Math.Max(1, Math.Min(Math.Min(w, h), 2 * r));
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
    }
}
