using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // App identity only. Game icons and semantic badges/status indicators are
    // deliberately not routed here. Both paint surfaces share decoded and
    // size-specific images; no filesystem access or PNG decode during repaint.
    internal static class AppBrand
    {
        internal const string ResourceName = "MacroTouch.Brand.Logo.png";
        private static readonly object Gate = new object();
        private static readonly Dictionary<int, Bitmap> Sizes = new Dictionary<int, Bitmap>();
        private static Bitmap _source;

        static AppBrand()
        {
            Application.ApplicationExit += delegate { Release(); };
            AppDomain.CurrentDomain.ProcessExit += delegate { Release(); };
        }

        internal static void Paint(Graphics g, Rectangle bounds)
        {
            if (g == null || bounds.Width <= 0 || bounds.Height <= 0) return;
            int side = Math.Min(bounds.Width, bounds.Height);
            lock (Gate)
            {
                var logo = SizeOf(Math.Min(512, side));
                var dest = new Rectangle(bounds.X + (bounds.Width - side) / 2,
                    bounds.Y + (bounds.Height - side) / 2, side, side);
                if (logo.Size == dest.Size) g.DrawImageUnscaled(logo, dest.Location);
                else g.DrawImage(logo, dest);
            }
        }

        private static Bitmap SizeOf(int side)
        {
            Bitmap cached;
            if (Sizes.TryGetValue(side, out cached)) return cached;
            if (_source == null)
            {
                using (var stream = typeof(AppBrand).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (stream == null) throw new InvalidOperationException("Recurso da marca MacroTouch ausente.");
                    using (var loaded = Image.FromStream(stream)) _source = new Bitmap(loaded);
                }
            }
            // Moving between many monitor scales must not grow a process-wide
            // image cache without bounds. Each image is only used under Gate.
            if (Sizes.Count >= 16)
            {
                foreach (var image in Sizes.Values) image.Dispose();
                Sizes.Clear();
            }
            cached = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(cached))
            using (var edges = new ImageAttributes())
            {
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(_source, new Rectangle(0, 0, side, side), 0, 0,
                    _source.Width, _source.Height, GraphicsUnit.Pixel, edges);
            }
            Sizes.Add(side, cached);
            return cached;
        }

        internal static void Release()
        {
            lock (Gate)
            {
                foreach (var image in Sizes.Values) image.Dispose();
                Sizes.Clear();
                if (_source != null) { _source.Dispose(); _source = null; }
            }
        }

        internal static int CachedSizeCountForTests { get { lock (Gate) return Sizes.Count; } }
    }
}
