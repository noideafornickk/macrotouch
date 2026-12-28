using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // A picture as plain bytes: three per pixel (blue, green, red), row after
    // row, no padding. Bitmaps are locked once and copied here, so matching
    // never touches GDI+ (which is slow per pixel and not thread-safe).
    public sealed class Pixels
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Bgr;

        public Pixels(int width, int height)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException("width");
            Width = width;
            Height = height;
            Bgr = new byte[checked(width * height * 3)];
        }

        private Pixels(int width, int height, byte[] bgr)
        {
            Width = width;
            Height = height;
            Bgr = bgr;
        }

        public Size Size { get { return new Size(Width, Height); } }

        public static Pixels FromBitmap(Bitmap bmp)
        {
            if (bmp == null) return null;
            return FromBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        }

        // `area` in the bitmap's pixels; clipped to it. Null when nothing is left.
        public static Pixels FromBitmap(Bitmap bmp, Rectangle area)
        {
            return ReadBitmap(bmp, area, null);
        }

        // Only an exclusive, unpublished buffer can be reused by the caller.
        internal static Pixels ReadBitmap(Bitmap bmp, Rectangle area, Pixels buffer)
        {
            if (bmp == null) return null;
            area = Rectangle.Intersect(area, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (area.Width < 1 || area.Height < 1) return null;
            var p = buffer != null && buffer.Size == area.Size ? buffer : new Pixels(area.Width, area.Height);
            BitmapData data = null;
            try
            {
                data = bmp.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                int row = area.Width * 3;
                if (data.Stride == row) Marshal.Copy(data.Scan0, p.Bgr, 0, p.Bgr.Length);
                else for (int y = 0; y < area.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), p.Bgr, y * row, row);
            }
            finally
            {
                if (data != null) bmp.UnlockBits(data);
            }
            return p;
        }

        public Bitmap ToBitmap()
        {
            var bmp = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
            BitmapData data = null;
            try
            {
                data = bmp.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                int row = Width * 3;
                var line = new byte[Math.Abs(data.Stride)];
                for (int y = 0; y < Height; y++)
                {
                    Buffer.BlockCopy(Bgr, y * row, line, 0, row);
                    Marshal.Copy(line, 0, IntPtr.Add(data.Scan0, y * data.Stride), row);
                }
            }
            finally
            {
                if (data != null) bmp.UnlockBits(data);
            }
            return bmp;
        }

        // Clipped to the picture; null when nothing is left.
        public Pixels Crop(Rectangle r)
        {
            r = Rectangle.Intersect(r, new Rectangle(0, 0, Width, Height));
            if (r.Width < 1 || r.Height < 1) return null;
            var p = new Pixels(r.Width, r.Height);
            int row = r.Width * 3;
            for (int y = 0; y < r.Height; y++)
                Buffer.BlockCopy(Bgr, ((r.Top + y) * Width + r.Left) * 3, p.Bgr, y * row, row);
            return p;
        }

        // Bilinear, for the modest size changes of a resized game window.
        public Pixels Resize(int width, int height)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException("width");
            if (width == Width && height == Height) return new Pixels(Width, Height, (byte[])Bgr.Clone());
            // Shrinking a lot by bilinear skips pixels: average blocks first.
            var src = this;
            while (src.Width >= width * 2 && src.Height >= height * 2) src = src.Shrink(2);
            var p = new Pixels(width, height);
            double sx = (double)src.Width / width, sy = (double)src.Height / height;
            for (int y = 0; y < height; y++)
            {
                double fy = (y + 0.5) * sy - 0.5;
                int y0 = (int)Math.Floor(fy);
                double wy = fy - y0;
                int ya = Math.Max(0, Math.Min(src.Height - 1, y0));
                int yb = Math.Max(0, Math.Min(src.Height - 1, y0 + 1));
                for (int x = 0; x < width; x++)
                {
                    double fx = (x + 0.5) * sx - 0.5;
                    int x0 = (int)Math.Floor(fx);
                    double wx = fx - x0;
                    int xa = Math.Max(0, Math.Min(src.Width - 1, x0));
                    int xb = Math.Max(0, Math.Min(src.Width - 1, x0 + 1));
                    int o = (y * width + x) * 3;
                    for (int c = 0; c < 3; c++)
                    {
                        double top = src.Bgr[(ya * src.Width + xa) * 3 + c] * (1 - wx) + src.Bgr[(ya * src.Width + xb) * 3 + c] * wx;
                        double bot = src.Bgr[(yb * src.Width + xa) * 3 + c] * (1 - wx) + src.Bgr[(yb * src.Width + xb) * 3 + c] * wx;
                        p.Bgr[o + c] = (byte)Math.Max(0, Math.Min(255, Math.Round(top * (1 - wy) + bot * wy)));
                    }
                }
            }
            return p;
        }

        // Average of each f×f block (the last partial row/column is dropped).
        public Pixels Shrink(int f)
        {
            if (f <= 1) return this;
            int w = Width / f, h = Height / f;
            if (w < 1 || h < 1) return null;
            var p = new Pixels(w, h);
            int area = f * f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int b = 0, g = 0, r = 0;
                    for (int j = 0; j < f; j++)
                    {
                        int o = ((y * f + j) * Width + x * f) * 3;
                        for (int i = 0; i < f; i++, o += 3) { b += Bgr[o]; g += Bgr[o + 1]; r += Bgr[o + 2]; }
                    }
                    int d = (y * w + x) * 3;
                    p.Bgr[d] = (byte)(b / area); p.Bgr[d + 1] = (byte)(g / area); p.Bgr[d + 2] = (byte)(r / area);
                }
            return p;
        }

        // Brightness per pixel, the same weights as Snapshot.Fingerprint.
        public byte[] Gray()
        {
            var g = new byte[Width * Height];
            for (int i = 0, o = 0; i < g.Length; i++, o += 3)
                g[i] = (byte)((Bgr[o + 2] * 30 + Bgr[o + 1] * 59 + Bgr[o] * 11) / 100);
            return g;
        }

        public string ToPngBase64()
        {
            using (var bmp = ToBitmap())
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        // Null for anything that is not a picture within the limits.
        public static Pixels FromPngBase64(string text, int maxSide)
        {
            if (string.IsNullOrEmpty(text) || text.Length > ImageFind.MaxImageBase64) return null;
            try
            {
                var bytes = Convert.FromBase64String(text);
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms, false, false))
                {
                    if (img.Width < 1 || img.Height < 1 || img.Width > maxSide || img.Height > maxSide) return null;
                    using (var bmp = new Bitmap(img))
                        return FromBitmap(bmp);
                }
            }
            catch { return null; }
        }
    }

    // Where a found picture is and how sure the match is (0..100).
    public struct FindResult
    {
        public bool Found;
        public Point At;      // top-left of the match, in the searched picture's pixels
        public int Score;
    }

    // A picture looked for in the game's picture: whether it is there, how
    // alike, where it matched and where it was looked for (view pixels).
    public struct LookResult
    {
        public bool Found;
        public int Score;
        public Rectangle Match;
        public Rectangle Area;
        public bool Unusable;   // the game's area changed shape since the cut: cannot compare
        public bool Partial;    // at least one alternative compared and another could not be read
    }

    // "Where is this button?", answered by comparing pixels: no model, no
    // network, milliseconds per search. The score is the correlation of the
    // two pictures (colour channels together), so a darker or brighter copy of
    // the same thing still scores high while a different thing of the same
    // size scores low. A golden reward and a purple one score low too: the
    // channels do not rise and fall together.
    public static class ImageFind
    {
        public const int DefaultMinScore = 85;
        public const int MinSide = 8;            // a smaller cut carries nothing to recognise
        public const int MaxSide = 1600;         // more than a screen is not a cut
        public const int MaxImageBase64 = 4 * 1024 * 1024;
        // Below this spread of brightness (standard deviation, 0..255) a cut is
        // one flat colour: it matches every flat patch of that colour.
        public const double MinDetail = 6.0;

        // How much the brightness varies inside a picture (0..~128).
        public static double Detail(Pixels p)
        {
            if (p == null) return 0;
            var g = p.Gray();
            double sum = 0, sq = 0;
            foreach (var v in g) { sum += v; sq += (double)v * v; }
            double n = g.Length, mean = sum / n;
            return Math.Sqrt(Math.Max(0, sq / n - mean * mean));
        }

        public static bool HasDetail(Pixels p) { return Detail(p) >= MinDetail; }

        // The score of `needle` placed with its top-left at `at` in `hay`
        // (0 when it does not fit there).
        public static int ScoreAt(Pixels hay, Point at, Pixels needle)
        {
            if (hay == null || needle == null) return 0;
            if (at.X < 0 || at.Y < 0 || at.X + needle.Width > hay.Width || at.Y + needle.Height > hay.Height) return 0;
            return ToScore(ColorNcc(hay, at.X, at.Y, needle));
        }

        // The best place for `needle` inside `area` of `hay` (both in hay's
        // pixels). Found = the best score reached `minScore`.
        public static FindResult Best(Pixels hay, Rectangle area, Pixels needle, int minScore)
        {
            var none = new FindResult();
            if (hay == null || needle == null || !HasDetail(needle)) return none;
            area = Rectangle.Intersect(area, new Rectangle(0, 0, hay.Width, hay.Height));
            if (area.Width < needle.Width || area.Height < needle.Height) return none;

            // Colour participates in both elections. Picking by brightness
            // first can discard the real button behind arbitrarily many
            // differently coloured copies with the same brightness pattern.
            var hayArea = hay.Crop(area);
            int f = CoarseFactor(hayArea.Width, hayArea.Height, needle.Width, needle.Height);
            var candidates = new List<Point>();
            if (f > 1)
            {
                var smallHay = hayArea.Shrink(f);
                var smallNeedle = needle.Shrink(f);
                if (smallHay != null && smallNeedle != null &&
                    smallHay.Width >= smallNeedle.Width && smallHay.Height >= smallNeedle.Height)
                {
                    foreach (var c in TopPlaces(smallHay, smallNeedle, 6))
                        candidates.Add(new Point(c.X * f, c.Y * f));
                }
                if (candidates.Count == 0) f = 1;
            }

            Point best = Point.Empty;
            double bestNcc = double.NegativeInfinity;
            if (f == 1)
            {
                var top = TopPlaces(hayArea, needle, 1);
                if (top.Count == 0) return none;
                best = top[0];
            }
            else
            {
                int reach = f + 1;
                foreach (var c in candidates)
                {
                    int x0 = Math.Max(0, c.X - reach), x1 = Math.Min(hayArea.Width - needle.Width, c.X + reach);
                    int y0 = Math.Max(0, c.Y - reach), y1 = Math.Min(hayArea.Height - needle.Height, c.Y + reach);
                    if (x1 < x0 || y1 < y0) continue;
                    // Local integral sums avoid recomputing the variance of
                    // every overlapping full-colour patch during refinement.
                    var local = hayArea.Crop(new Rectangle(x0, y0, x1 - x0 + needle.Width, y1 - y0 + needle.Height));
                    var top = TopPlaces(local, needle, 1);
                    if (top.Count == 0) continue;
                    var at = new Point(x0 + top[0].X, y0 + top[0].Y);
                    double v = ColorNcc(hayArea, at.X, at.Y, needle);
                    if (v > bestNcc) { bestNcc = v; best = at; }
                    if (bestNcc >= 1.0 - 1e-12) break; // no later candidate can improve an exact match
                }
                if (bestNcc == double.NegativeInfinity) return none;
            }

            int score = ToScore(ColorNcc(hayArea, best.X, best.Y, needle));
            return new FindResult
            {
                Found = score >= minScore,
                At = new Point(area.Left + best.X, area.Top + best.Y),
                Score = score
            };
        }

        // A cut made on the game's area of size `refSize` at `cut`, looked for
        // in `view` (the same area now, maybe resized): the cut is scaled with
        // the area, and "near" looks around where it was cut (half its size,
        // at least 24 px, on every side). `scaler` resizes (and may cache).
        public static LookResult Look(Pixels view, Pixels needle, Rectangle cut, Size refSize, bool near, int minScore,
                                      Func<Pixels, int, int, Pixels> scaler)
        {
            var r = new LookResult();
            if (view == null || needle == null || refSize.Width <= 0 || refSize.Height <= 0) { r.Unusable = true; return r; }
            if (!WindowGeometry.HasCompatibleAspectRatio(new Rectangle(Point.Empty, refSize), new Rectangle(0, 0, view.Width, view.Height)))
            { r.Unusable = true; return r; }
            double s = view.Width / (double)refSize.Width;
            int w = Math.Max(1, (int)Math.Round(cut.Width * s)), h = Math.Max(1, (int)Math.Round(cut.Height * s));
            var n = w == needle.Width && h == needle.Height ? needle : (scaler != null ? scaler(needle, w, h) : needle.Resize(w, h));
            var whole = new Rectangle(0, 0, view.Width, view.Height);
            var area = whole;
            if (near)
            {
                int mx = Math.Max(24, cut.Width / 2), my = Math.Max(24, cut.Height / 2);
                area = Rectangle.Intersect(whole, Rectangle.FromLTRB(
                    (int)Math.Floor((cut.Left - mx) * s), (int)Math.Floor((cut.Top - my) * s),
                    (int)Math.Ceiling((cut.Right + mx) * s), (int)Math.Ceiling((cut.Bottom + my) * s)));
            }
            r.Area = area;
            if (n == null) { r.Unusable = true; return r; }
            var hit = Best(view, area, n, minScore);
            r.Found = hit.Found;
            r.Score = hit.Score;
            r.Match = new Rectangle(hit.At, new Size(w, h));
            return r;
        }

        private static int ToScore(double ncc)
        {
            if (double.IsNaN(ncc) || ncc <= 0) return 0;
            return (int)Math.Round(Math.Min(1.0, ncc) * 100);
        }

        // As much shrinking as the needle stands while keeping some detail;
        // then, when a whole-window search is still too much work, a little
        // more, down to a needle of 5×4 at the coarse size.
        internal static int CoarseFactor(int areaW, int areaH, int w, int h)
        {
            int f = 1;
            while (f < 8 && w / (f * 2) >= 10 && h / (f * 2) >= 6) f *= 2;
            while (f < 8 && CoarseCost(areaW, areaH, w, h, f) > CoarseBudget && w / (f * 2) >= 5 && h / (f * 2) >= 4) f *= 2;
            return f;
        }

        private const double CoarseBudget = 40e6;

        internal static double CoarseCost(int areaW, int areaH, int w, int h, int f)
        {
            double nw = Math.Max(1, w / f), nh = Math.Max(1, h / f);
            double px = Math.Max(1, areaW / f - nw + 1), py = Math.Max(1, areaH / f - nh + 1);
            return px * py * nw * nh * 3; // three colour channels, within the same work budget
        }

        private sealed class NeedleStats
        {
            public readonly double[] Centered;
            public readonly double Norm;
            public NeedleStats(byte[] g)
            {
                double mean = 0;
                foreach (var v in g) mean += v;
                mean /= g.Length;
                Centered = new double[g.Length];
                double sq = 0;
                for (int i = 0; i < g.Length; i++) { Centered[i] = g[i] - mean; sq += Centered[i] * Centered[i]; }
                Norm = Math.Sqrt(sq);
            }
        }

        // The `count` best places by colour correlation, spread apart (a
        // runner-up right beside the best one is the same place).
        private static List<Point> TopPlaces(Pixels hay, Pixels needle, int count)
        {
            var result = new List<Point>();
            int hayW = hay.Width, hayH = hay.Height, w = needle.Width, h = needle.Height;
            int nx = hayW - w + 1, ny = hayH - h + 1;
            if (nx < 1 || ny < 1) return result;
            var st = new NeedleStats(needle.Bgr);
            if (st.Norm <= 0) return result;

            // Integral images of the picture and of its square, for the
            // spread of every window in O(1).
            var s1 = new double[(hayW + 1) * (hayH + 1)];
            var s2 = new double[(hayW + 1) * (hayH + 1)];
            for (int y = 0; y < hayH; y++)
            {
                double r1 = 0, r2 = 0;
                for (int x = 0; x < hayW; x++)
                {
                    int o = (y * hayW + x) * 3;
                    double bgr0 = hay.Bgr[o], bgr1 = hay.Bgr[o + 1], bgr2 = hay.Bgr[o + 2];
                    r1 += bgr0 + bgr1 + bgr2;
                    r2 += bgr0 * bgr0 + bgr1 * bgr1 + bgr2 * bgr2;
                    s1[(y + 1) * (hayW + 1) + x + 1] = s1[y * (hayW + 1) + x + 1] + r1;
                    s2[(y + 1) * (hayW + 1) + x + 1] = s2[y * (hayW + 1) + x + 1] + r2;
                }
            }
            double n = w * h * 3;
            var scores = new double[nx * ny];
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    int a = y * (hayW + 1) + x, b = a + w, c = (y + h) * (hayW + 1) + x, d = c + w;
                    double sum = s1[d] - s1[b] - s1[c] + s1[a];
                    double sq = s2[d] - s2[b] - s2[c] + s2[a];
                    double var = sq - sum * sum / n;
                    if (var <= 1e-6) { scores[y * nx + x] = -1; continue; }
                    double dot = 0;
                    int k = 0;
                    for (int j = 0; j < h; j++)
                    {
                        int o = ((y + j) * hayW + x) * 3;
                        for (int i = 0; i < w * 3; i++, o++, k++) dot += hay.Bgr[o] * st.Centered[k];
                    }
                    scores[y * nx + x] = dot / (Math.Sqrt(var) * st.Norm);
                }

            // The best, then the best of what is not right beside it, and so on.
            int gapX = Math.Max(1, w / 2), gapY = Math.Max(1, h / 2);
            while (result.Count < count)
            {
                int at = -1;
                double top = -1;
                for (int i = 0; i < scores.Length; i++)
                    if (scores[i] > top) { top = scores[i]; at = i; }
                if (at < 0) break;
                int x = at % nx, y = at / nx;
                result.Add(new Point(x, y));
                for (int yy = Math.Max(0, y - gapY + 1); yy <= Math.Min(ny - 1, y + gapY - 1); yy++)
                    for (int xx = Math.Max(0, x - gapX + 1); xx <= Math.Min(nx - 1, x + gapX - 1); xx++)
                        scores[yy * nx + xx] = -2;
            }
            return result;
        }

        // Correlation over the three channels together, centred on one mean
        // for all of them, so colour differences count and not only shapes.
        private static double ColorNcc(Pixels hay, int x, int y, Pixels needle)
        {
            int w = needle.Width, h = needle.Height;
            double nMean = 0, hMean = 0;
            for (int j = 0; j < h; j++)
            {
                int ho = ((y + j) * hay.Width + x) * 3, no = j * w * 3;
                for (int i = 0; i < w * 3; i++) { nMean += needle.Bgr[no + i]; hMean += hay.Bgr[ho + i]; }
            }
            double n = w * h * 3;
            nMean /= n; hMean /= n;
            double dot = 0, nn = 0, hh = 0;
            for (int j = 0; j < h; j++)
            {
                int ho = ((y + j) * hay.Width + x) * 3, no = j * w * 3;
                for (int i = 0; i < w * 3; i++)
                {
                    double a = needle.Bgr[no + i] - nMean, b = hay.Bgr[ho + i] - hMean;
                    dot += a * b; nn += a * a; hh += b * b;
                }
            }
            if (nn <= 1e-9 || hh <= 1e-9) return 0;
            return dot / Math.Sqrt(nn * hh);
        }
    }
}
