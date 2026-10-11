using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MacroTouch.Ui
{
    // The mockup's stand-in picture: three soft colour blobs. Painted at
    // double size, blurred, then scaled down with a high-quality filter so
    // it reads as smooth rather than pixelated. Shared by the image thumb
    // and the window preview, so the cache is keyed by size.
    public static class Placeholder
    {
        private static readonly Dictionary<long, Bitmap> Cache = new Dictionary<long, Bitmap>();

        public static Bitmap Mesh(int w, int h)
        {
            long key = ((long)w << 32) | (uint)h;
            Bitmap bmp;
            if (Cache.TryGetValue(key, out bmp)) return bmp;

            int W = w * 2, H = h * 2;
            var raw = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(raw))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new SolidBrush(Color.FromArgb(30, 27, 75))) g.FillRectangle(bg, 0, 0, W, H);
                Blob(g, W * 0.18f, H * 0.18f, W * 0.60f, Color.FromArgb(124, 58, 237));
                Blob(g, W * 0.82f, H * 0.28f, W * 0.62f, Color.FromArgb(6, 182, 212));
                Blob(g, W * 0.50f, H * 0.95f, W * 0.66f, Color.FromArgb(245, 158, 11));
            }
            bmp = Blur.Box(raw, Math.Max(6, W / 10));
            raw.Dispose();
            // A few sizes are ever asked for (the thumb, the preview, each at
            // the screen's scale); past that the old ones go, instead of the
            // cache growing for the whole session. Their callers only paint
            // with them, so a later call makes a fresh one.
            if (Cache.Count >= 8)
            {
                foreach (var old in Cache.Values) old.Dispose();
                Cache.Clear();
            }
            Cache[key] = bmp;
            return bmp;
        }

        private static void Blob(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                using (var pb = new PathGradientBrush(p))
                {
                    pb.CenterPoint = new PointF(cx, cy);
                    pb.CenterColor = c;
                    pb.SurroundColors = new[] { Color.FromArgb(0, c) };
                    g.FillPath(pb, p);
                }
            }
        }

        // Draws a bitmap with a uniform opacity, the way a translucent
        // window looks over whatever is behind it.
        public static void DrawAlpha(Graphics g, Image img, int x, int y, double alpha)
        {
            alpha = Math.Max(0, Math.Min(1, alpha));
            using (var attrs = new ImageAttributes())
            {
                var m = new ColorMatrix();
                m.Matrix33 = (float)alpha;
                attrs.SetColorMatrix(m, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(img, new Rectangle(x, y, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attrs);
            }
        }
    }
}
