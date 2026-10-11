using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Cross-fades one page into another. Child windows cannot blend over
    // their siblings, so the fader is an opaque overlay: it shows a snapshot
    // of the incoming page and lets the outgoing image fade out on top of
    // it, then steps aside. It covers the area before any page changes, so
    // the switch itself happens where nobody can see it, and a click in the
    // middle of a fade starts the next one from the blend on screen instead
    // of jumping back to a whole page. Anything that goes wrong falls back
    // to a plain switch.
    public class PageFader : Control
    {
        private Bitmap _from, _to;
        private double _t;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly Timer _timer = new Timer { Interval = 15 };
        public int DurationMs = 150;

        public PageFader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Visible = false;
            TabStop = false;
            _timer.Tick += delegate { Step(); };
        }

        public void Run(Control from, Control to)
        {
            if (from == to) return;
            _timer.Stop();
            _held = false;   // a fade takes the cover over, from what is on screen
            try
            {
                // The fade starts from what is on screen: the running blend,
                // or else the outgoing page.
                Bitmap start = Visible && _from != null ? Current()
                             : from != null && from.Visible ? Snap(from) : null;
                if (start == null) { Finish(); Swap(from, to); return; }
                SetImages(start, null);
                _t = 0;
                Bounds = to.Bounds;
                BringToFront();
                Visible = true;
                Invalidate();
                Update();
                Swap(from, to);
                SetImages(start, Snap(to));
                _clock.Reset();
                _clock.Start();
                _timer.Start();
            }
            catch
            {
                Finish();
                Swap(from, to);
            }
        }

        // Puts what `area` looks like now on screen in one step. After a
        // change that touched controls all over it, painting them one by one
        // (with an image background that takes a few frames) shows the old
        // and the new layout mixed. This renders the new one off screen,
        // shows it in a single paint, and hands the area back to the real
        // controls, which repaint the same pixels underneath. The fader must
        // be a sibling of `area`.
        public void Present(Control area)
        {
            if (_from != null || !area.IsHandleCreated || !area.Visible) return;   // a fade already covers it
            try
            {
                SetImages(Snap(area), null);
                _t = 0;
                // Nothing under the cover paints now; all of it repaints once
                // the cover steps aside.
                Native.RedrawWindow(area.Handle, IntPtr.Zero, IntPtr.Zero, Native.RDW_VALIDATE | Native.RDW_ALLCHILDREN);
                Bounds = area.Bounds;
                BringToFront();
                Visible = true;
                Invalidate();
                Update();
            }
            catch { }
            finally { Finish(); }
        }

        // A still picture held over `bounds` until Release: what lies right
        // of the rail while the rail slides (MainForm.SlideRail). The window's
        // left edge moves under it at every step, and a picture that only
        // moves is cheap to paint. A Present meanwhile finds the area covered.
        private bool _held;
        internal bool Holding { get { return _held; } }

        public void Hold(Bitmap picture, Rectangle bounds)
        {
            _timer.Stop();
            SetImages(picture, null);
            _t = 0;
            _held = true;
            Bounds = bounds;
            BringToFront();
            Visible = true;
            Invalidate();
        }

        public void MoveHeld(Point location)
        {
            if (_held && Location != location) Location = location;
        }

        public void Release()
        {
            if (!_held) return;
            Finish();
        }

        private static void Swap(Control from, Control to)
        {
            if (from != null) from.Visible = false;
            to.Visible = true;
        }

        private static Bitmap Snap(Control c)
        {
            var bmp = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
            try { c.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); }
            catch { bmp.Dispose(); throw; }
            return bmp;
        }

        // The frame on screen right now, as one image.
        private Bitmap Current()
        {
            var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (var g = Graphics.FromImage(bmp)) Render(g);
            return bmp;
        }

        private void SetImages(Bitmap from, Bitmap to)
        {
            if (_from != null && _from != from) _from.Dispose();
            if (_to != null && _to != to) _to.Dispose();
            _from = from;
            _to = to;
        }

        private void Step()
        {
            double k = _clock.Elapsed.TotalMilliseconds / DurationMs;
            if (k >= 1) { Finish(); return; }
            _t = k;
            Invalidate();
        }

        private void Finish()
        {
            _timer.Stop();
            _clock.Reset();
            _held = false;
            Visible = false;
            SetImages(null, null);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics); }

        private void Render(Graphics g)
        {
            if (_to != null) g.DrawImageUnscaled(_to, 0, 0);
            if (_from == null) return;
            double eased = 1 - (1 - _t) * (1 - _t);   // ease-out
            if (_to == null) g.DrawImageUnscaled(_from, 0, 0);   // covering, before the fade
            else Placeholder.DrawAlpha(g, _from, 0, 0, 1 - eased);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Finish(); _timer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
