using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace MacroTouch
{
    // "Is anything still happening?", answered without a model and without the
    // network. A macro that farms for hours leaves a screen that keeps moving;
    // a macro clicking behind an error dialog leaves a screen that does not.
    // Comparing two pictures of the same place catches that, and costs nothing.
    public static class Snapshot
    {
        // The picture is reduced to this grid before anything is compared: a
        // cell is ~40x40 real pixels, so a mouse cursor, a blinking caret or a
        // clock ticking cannot pass for movement, and the comparison is a few
        // hundred bytes instead of a few megabytes.
        public const int Cols = 32;
        public const int Rows = 18;

        public static byte[] Fingerprint(Bitmap bmp) { return Fingerprint(bmp, Cols, Rows); }

        public static byte[] Fingerprint(Bitmap bmp, int cols, int rows)
        {
            if (bmp == null) return null;
            try
            {
                using (var small = new Bitmap(cols, rows, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(bmp, new Rectangle(0, 0, cols, rows));
                    }
                    var fp = new byte[cols * rows];
                    int i = 0;
                    for (int y = 0; y < rows; y++)
                        for (int x = 0; x < cols; x++)
                        {
                            var c = small.GetPixel(x, y);
                            fp[i++] = (byte)((c.R * 30 + c.G * 59 + c.B * 11) / 100);
                        }
                    return fp;
                }
            }
            catch { return null; }
        }

        // Average brightness gap between two fingerprints, 0..255. Used on the
        // small crops, where "how different" matters more than "how many cells".
        public static int MeanDistance(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length) return 255;
            int total = 0;
            for (int i = 0; i < a.Length; i++) total += Math.Abs(a[i] - b[i]);
            return total / a.Length;
        }

        // The share of cells (0..1) that changed by more than `tolerance`
        // brightness levels. Two fingerprints of different sizes, or a missing
        // one, count as "completely different" so nothing is ever mistaken for
        // a still screen.
        public static double Difference(byte[] a, byte[] b, int tolerance)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length) return 1.0;
            int moved = 0;
            for (int i = 0; i < a.Length; i++)
                if (Math.Abs(a[i] - b[i]) > tolerance) moved++;
            return moved / (double)a.Length;
        }

        // Some accelerated or exclusive-mode games make CopyFromScreen return
        // a solid black (or otherwise single-colour) bitmap. Treating that as a
        // real, frozen game would stop a healthy macro, so the guard ignores it.
        public static bool LooksLikeRealCapture(byte[] fp)
        {
            if (fp == null || fp.Length == 0) return false;
            byte min = 255, max = 0;
            foreach (var value in fp)
            {
                if (value < min) min = value;
                if (value > max) max = value;
            }
            return max > 2 && max != min;
        }

        // Pure black: what a capture Windows refused looks like. A small crop
        // of one colour can be real (a plain panel); black to the last level is
        // the picture missing, not the game.
        public static bool IsBlack(byte[] fp)
        {
            if (fp == null || fp.Length == 0) return false;
            foreach (var value in fp) if (value > 2) return false;
            return true;
        }

        // The window's own picture, as the compositor has it (PrintWindow,
        // full content), cut to `area` (screen coordinates) so it lines up
        // with a capture of the screen. Some games leave the screen capture
        // stuck on an old frame while they keep moving; this is the second
        // opinion before the guard calls such a game frozen. Null: refused.
        public static Bitmap OfWindow(IntPtr window, Rectangle area)
        {
            bool refused;
            return OfWindow(window, area, out refused);
        }

        // `refused`: the window was there and its picture came back black or
        // not at all (said as "sem imagem"); a window missing is not that.
        // A window that stopped answering is not asked at all: PrintWindow
        // waits for it to paint, and the Vigia's worker waited with it, for as
        // long as the game hung (a hung game is the Vigia's very case).
        public static Bitmap OfWindow(IntPtr window, Rectangle area, out bool refused)
        {
            refused = false;
            if (window == IntPtr.Zero || area.Width < 16 || area.Height < 16) return null;
            if (IsHung(window)) return null;
            Native.RECT r;
            if (!Native.GetWindowRect(window, out r)) return null;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 16 || h < 16) return null;
            // The compositor's picture first (it has what DirectX draws); black,
            // the window's own painting (WM_PRINT), which ordinary windows answer.
            foreach (var flags in new[] { Native.PW_RENDERFULLCONTENT, 0u })
            {
                var cut = PrintWindowCut(window, area, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), flags);
                if (cut == null) continue;
                if (!IsBlack(Fingerprint(cut, 8, 8))) return cut;
                cut.Dispose();
            }
            refused = true;
            return null;
        }

        public static bool IsHung(IntPtr window)
        {
            if (window == IntPtr.Zero) return false;
            if (HungForTests != null) return HungForTests(window);
            try { return Native.IsHungAppWindow(window); }
            catch { return false; }
        }

        // For the tests: whether a window is hung (null in the app).
        internal static Func<IntPtr, bool> HungForTests = null;

        private static Bitmap PrintWindowCut(IntPtr window, Rectangle area, Rectangle bounds, uint flags)
        {
            Bitmap whole = null;
            try
            {
                whole = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(whole))
                {
                    var dc = g.GetHdc();
                    bool ok;
                    try { ok = Native.PrintWindow(window, dc, flags); }
                    finally { g.ReleaseHdc(dc); }
                    if (!ok) { whole.Dispose(); return null; }
                }
                var cut = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(cut))
                    g.DrawImage(whole, new Rectangle(0, 0, area.Width, area.Height),
                                new Rectangle(area.Left - bounds.Left, area.Top - bounds.Top, area.Width, area.Height), GraphicsUnit.Pixel);
                whole.Dispose();
                return cut;
            }
            catch
            {
                if (whole != null) whole.Dispose();
                return null;
            }
        }

        public static Bitmap OfScreen(Rectangle r)
        {
            if (r.Width < 16 || r.Height < 16) return null;
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
                return bmp;
            }
            catch
            {
                if (bmp != null) bmp.Dispose();
                return null;
            }
        }

        // Inside the emulator, through adb: works with the BlueStacks window
        // minimised or covered, which is the whole point of that mode.
        public static Bitmap OfEmulator(Adb adb)
        {
            if (adb == null) return null;
            var png = adb.ExecBytes("exec-out screencap -p", 8000);
            if (png == null || png.Length < 128) return null;
            try
            {
                using (var ms = new MemoryStream(png))
                using (var raw = new Bitmap(ms))
                    return new Bitmap(raw);   // detached from the stream, which closes here
            }
            catch { return null; }
        }

        // Paints over a rectangle of the capture. Used to hide our own window:
        // the compact strip counts cycles and a clock, and would make every
        // screen look alive.
        public static void Mask(Bitmap bmp, Rectangle capture, Rectangle hide)
        {
            if (bmp == null) return;
            var hit = Rectangle.Intersect(capture, hide);
            if (hit.Width <= 0 || hit.Height <= 0) return;
            hit.Offset(-capture.Left, -capture.Top);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                using (var b = new SolidBrush(Color.Black))
                    g.FillRectangle(b, hit);
            }
            catch { }
        }

        // What to photograph for a screen macro: the game's own window while it
        // is in front (no taskbar, no clock), otherwise the whole screen.
        public static Rectangle GameRect(string process)
        {
            IntPtr window;
            return GameRect(process, out window);
        }

        // The same, with the window photographed (zero: the whole screen).
        public static Rectangle GameRect(string process, out IntPtr window)
        {
            window = IntPtr.Zero;
            try
            {
                var fg = ForegroundForTests != null ? ForegroundForTests() : Native.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    bool mine = string.IsNullOrEmpty(process) ||
                        string.Equals(System.IO.Path.GetFileName(Native.ExePathOfProcess(Native.ProcessIdOfWindow(fg))),
                                      process, StringComparison.OrdinalIgnoreCase);
                    // The game's own area (its client): the window's rectangle
                    // has Windows' invisible resize borders (in a picture of the
                    // screen, whatever is behind them; in the window's own
                    // picture, black) and the title bar, and the second opinion
                    // saw a still game there as moved.
                    WindowGeometrySnapshot g;
                    if (mine && WindowGeometry.TryCapture(fg, out g))
                    {
                        var box = g.ClientBounds;
                        var screen = Screen.FromRectangle(box).Bounds;
                        box = Rectangle.Intersect(box, screen);
                        if (box.Width >= 200 && box.Height >= 150) { window = fg; return box; }
                    }
                }
            }
            catch { }
            return Screen.PrimaryScreen.Bounds;
        }

        // For the tests: the window in front (null in the app).
        internal static Func<IntPtr> ForegroundForTests = null;
    }

    // Counts how long a picture has stood still. It compares against the last
    // picture that actually MOVED, not against the previous sample, so a screen
    // creeping a little at a time still adds up to movement instead of being
    // read as frozen forever.
    public class FreezeWatch
    {
        public int Tolerance = 6;          // brightness levels a cell may drift and still count as still
        public double MovedShare = 0.02;   // share of cells that must move for the screen to count as alive

        private byte[] _anchor;
        private long _since;
        private bool _captureGap;
        public bool LastMoved { get; private set; }

        // Injectable for deterministic regression tests. Production uses the
        // monotonic Stopwatch clock, which cannot jump when Windows adjusts its
        // date/time.
        public Func<long> ClockTicks;
        public long TickFrequency = Stopwatch.Frequency;

        public void Reset()
        {
            _anchor = null;
            _since = 0;
            _captureGap = false;
            LastMoved = false;
        }

        public TimeSpan Feed(byte[] fp)
        {
            // A capture that failed proves nothing in either direction: it must
            // not accuse the screen of being frozen. Mark the gap so time during
            // which we could not see the screen is never counted as still time.
            if (fp == null)
            {
                _captureGap = true;
                LastMoved = false;
                return TimeSpan.Zero;
            }

            long now = ClockTicks != null ? ClockTicks() : Stopwatch.GetTimestamp();
            long frequency = Math.Max(1, TickFrequency);
            bool hadAnchor = _anchor != null;
            if (!hadAnchor || Snapshot.Difference(_anchor, fp, Tolerance) >= MovedShare)
            {
                _anchor = (byte[])fp.Clone();
                _since = now;
                _captureGap = false;
                LastMoved = hadAnchor;
                return TimeSpan.Zero;
            }
            LastMoved = false;

            // The first good frame after a failed capture restarts observation:
            // an outage of twenty minutes is not twenty observed frozen minutes.
            if (_captureGap || now < _since)
            {
                _since = now;
                _captureGap = false;
                return TimeSpan.Zero;
            }

            return TimeSpan.FromSeconds((now - _since) / (double)frequency);
        }

        // Whether `fp` (another picture of the same area) shows the screen
        // moved since the still frame being counted: the second opinion.
        public bool MovedFrom(byte[] fp)
        {
            if (fp == null) return false;
            return _anchor == null || Snapshot.Difference(_anchor, fp, Tolerance) >= MovedShare;
        }
    }
}
