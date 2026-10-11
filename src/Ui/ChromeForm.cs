using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Borderless window with its own dark title bar, a drop shadow, rounded
    // corners (DWM on Windows 11, a window region elsewhere), and a
    // background that can be a flat colour, a gradient or the user's image
    // dimmed for legibility. Cards ask it for a blurred slice of that
    // backdrop to paint their frosted look.
    public class ChromeForm : Form
    {
        protected Theme T = Theme.Preset("Escuro");
        protected Settings S;
        public readonly TitleBar Bar = new TitleBar();
        protected int CornerRadius = 8;

        private static bool IsWin11 { get { return Native.IsWindows11; } }

        private Image _bgImage;
        // The backdrops made, by canvas and frame (see ArtLayout; the
        // background, and the same blurred for glass surfaces): the window goes
        // back and forth between a few layouts (the core, a page, the strip),
        // and each one is a scaled picture and a blur. The least used goes past three.
        private sealed class Made { public Size Size; public Rectangle Frame; public Bitmap Plain, Blurred; }
        private readonly List<Made> _made = new List<Made>();
        private string _bgLoadedPath = "";
        private Timer _fade;

        // Off-screen renders (the build checks) skip the opening fade.
        public static bool NoFade;

        // Test runs turn this on: their windows open without taking the
        // foreground from whatever the person has in front (a game with a
        // macro running on it, say), and their questions stay off the screen.
        internal static bool QuietForTests = false;

        // A modal tool with no taskbar button must not disappear into an
        // independently minimized state. Opt-in: the main window and viewers
        // keep their previous behavior unless they explicitly disable it.
        private bool _allowMinimize = true;
        public bool AllowMinimize
        {
            get { return _allowMinimize; }
            set
            {
                // Restore before changing native styles. For a hidden form,
                // WindowState is initially only managed state; UpdateStyles
                // would otherwise materialize its pending WS_MINIMIZE and a
                // later WM_SIZE would overwrite the attempted restoration.
                if (!value && WindowState == FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Normal;
                    // A form minimized while visible and subsequently hidden
                    // already has an iconic HWND. WinForms does not restore
                    // hidden HWNDs through WindowState; recreate that handle
                    // in the normal state without showing/activating it.
                    if (!Visible && IsHandleCreated && Native.IsIconic(Handle)) RecreateHandle();
                }
                _allowMinimize = value;
                Bar.ShowMinimize = value;
                MinimizeBox = value;
                if (IsHandleCreated) UpdateStyles();
            }
        }

        // 3.5.16: whether the title bar (and the rail's head) may move the
        // window: an enlarged one stays put, as a maximised window does.
        public virtual bool CanDragWindow { get { return true; } }

        protected override bool ShowWithoutActivation
        {
            get { return QuietForTests || base.ShowWithoutActivation; }
        }

        public ChromeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Fonts.Body;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.Manual;
            BackColor = T.Background;

            Bar.CloseClicked += delegate { Close(); };
            Bar.MinimizeClicked += delegate { if (AllowMinimize) WindowState = FormWindowState.Minimized; };
            Controls.Add(Bar);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                cp.Style |= Native.WS_SYSMENU;
                if (AllowMinimize) cp.Style |= Native.WS_MINIMIZEBOX;
                else cp.Style &= ~Native.WS_MINIMIZEBOX;
                // Every label and card is its own child window with a
                // see-through background; without this each one repaints on
                // its own schedule and the window assembles itself in
                // patches. Composited, Windows paints the whole tree into one
                // buffer and shows it in a single step.
                cp.ExStyle |= Native.WS_EX_COMPOSITED;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // Hiding the custom button alone leaves Alt+Space and native
            // system commands able to minimize an owned modal window.
            if (!AllowMinimize && m.Msg == 0x0112 /* WM_SYSCOMMAND */ &&
                (m.WParam.ToInt64() & 0xFFF0) == 0xF020 /* SC_MINIMIZE */)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.TryRoundCorners(Handle);
            UpdateRegion();
            MatchRealDpi();
        }

        // A window made on a screen of another scale than the one the app
        // started at (the scale changed with the app open, or another monitor):
        // WinForms kept the window at the app's first DPI, while its controls,
        // each made at the real one, measured at that one (seen live: the
        // Passos opened after the scale went to 125% lost the last column of
        // their list). Told the real DPI the way Windows tells a change, the
        // window scales itself as any window moved to that screen does.
        private void MatchRealDpi()
        {
            int real = Native.DpiForWindow(Handle);
            if (real <= 0 || real == DeviceDpi || DeviceDpi <= 0) return;
            Native.RECT r;
            if (!Native.GetWindowRect(Handle, out r)) return;
            var suggested = new Native.RECT
            {
                Left = r.Left, Top = r.Top,
                Right = r.Left + (int)Math.Round((r.Right - r.Left) * (double)real / DeviceDpi),
                Bottom = r.Top + (int)Math.Round((r.Bottom - r.Top) * (double)real / DeviceDpi)
            };
            IntPtr p = System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.RECT)));
            try
            {
                System.Runtime.InteropServices.Marshal.StructureToPtr(suggested, p, false);
                Native.SendMessage(Handle, Native.WM_DPICHANGED, (IntPtr)((real << 16) | real), p);
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(p); }
        }

        // The app's fonts in the scale of the window in use (Draw.TextScale:
        // its DPI over the system's). The Passos' palette goes to the game's
        // monitor; on one of another scale its text was drawn at the main
        // window's scale while its boxes followed its own. Only a window of
        // another scale changes anything (one monitor, or monitors alike: the
        // same scale every time).
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            SyncTextScale();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            SyncTextScale();   // before the window's own layout: its texts measure at the new scale
        }

        protected void SyncTextScale()
        {
            float system = Draw.SystemDpi;
            float before = Draw.TextScale;
            Draw.TextScale = system > 0 ? DeviceDpi / system : 1f;
            // Whatever was sized to its text when built is sized again (the
            // options of Como rodar came out cut at the new scale).
            if (Draw.TextScale != before) { Refit(this); Invalidate(true); }
        }

        private static void Refit(Control root)
        {
            var r = root as IRefit;
            if (r != null) r.Refit();
            foreach (Control c in root.Controls) Refit(c);
        }

        // Windows 11 rounds the frame itself (and keeps its shadow); older
        // Windows gets a clipped region instead.
        protected void UpdateRegion()
        {
            if (!IsHandleCreated) return;
            ApplyWin11Frame();
            if (IsWin11 && CornerRadius <= 8) { Region = null; return; }
            using (var p = Draw.Rounded(new Rectangle(0, 0, Width, Height), CornerRadius)) Region = new Region(p);
        }

        // What Windows 11 draws around the window. Rounded by it (no region):
        // its 1 px border in the theme's border colour, which stands for the
        // app's own (it drew its grey over the app's square line). Shaped by a
        // region (the strip's pill): nothing of its own, the region is the
        // shape. Windows 10 has neither, and is left as it was.
        private bool _dwmBorder;
        internal bool DwmDrawsBorder { get { return _dwmBorder; } }

        protected void ApplyWin11Frame()
        {
            if (!IsHandleCreated || !IsWin11) { _dwmBorder = false; return; }
            if (CornerRadius <= 8)
            {
                Native.TrySetCorners(Handle, Native.DWMWCP_ROUND);
                _dwmBorder = Native.TrySetBorderColor(Handle, T.Border);
            }
            else
            {
                Native.TrySetCorners(Handle, Native.DWMWCP_DONOTROUND);
                Native.TrySetBorderColor(Handle, Color.Empty);
                _dwmBorder = false;
            }
        }

        public bool ArtBackground
        {
            get { return S != null && (S.BackgroundMode != "color" || !string.IsNullOrEmpty(BackgroundImageFor())); }
        }

        // Which picture (if any) the backdrop shows right now. The main
        // window swaps in the strip's own banner while it is shrunk.
        protected virtual string BackgroundImageFor()
        {
            return S != null && S.BackgroundMode == "image" ? S.BackgroundImagePath : "";
        }

        // Fades the window in over its first frames instead of letting the
        // eye watch it get painted. Call before the form is shown.
        protected void FadeInOnShow()
        {
            // Windows' "Mostrar animações" off: the window just appears. (A test
            // run keeps the fade even with its motion off: its windows start
            // transparent and the tests catch them there, off the screen.)
            if (NoFade || (!Motion.Enabled && !QuietForTests)) return;
            double target = Opacity;
            Opacity = 0;
            Shown += delegate
            {
                Update();
                var t0 = DateTime.Now;
                _fade = new Timer { Interval = 15 };
                _fade.Tick += delegate
                {
                    double k = (DateTime.Now - t0).TotalMilliseconds / 160.0;
                    if (k >= 1 || IsDisposed)
                    {
                        if (!IsDisposed) Opacity = target;
                        _fade.Stop(); _fade.Dispose(); _fade = null;
                        return;
                    }
                    Opacity = target * (1 - (1 - k) * (1 - k));
                };
                _fade.Start();
            };
        }

        public int CardAlpha { get { return ArtBackground ? 184 : 255; } }

        public virtual void ApplyChrome(Theme t, Settings s)
        {
            T = t;
            S = s;
            LoadBackground();
            InvalidateBackdrop();
            t.Apply(this);
            BackColor = t.Background;
            ApplyCardAlpha(this);
            Kit.Retint(this, t);
            ApplyWin11Frame();   // Windows 11's border in the new border colour
            Invalidate(true);
        }

        private void ApplyCardAlpha(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var card = c as Card;
                if (card != null && !card.InputStyle) card.Alpha = CardAlpha;
                if (c.Controls.Count > 0) ApplyCardAlpha(c);
            }
        }

        // Re-reads the picture and rebuilds the cached backdrop: for when the
        // window changes shape (the shrunk strip has its own banner).
        protected void RefreshBackground()
        {
            LoadBackground();
            InvalidateBackdrop();
            ApplyCardAlpha(this);
            Invalidate(true);
        }

        private void LoadBackground()
        {
            var want = BackgroundImageFor() ?? "";
            if (want == _bgLoadedPath) return;
            if (_bgImage != null) { _bgImage.Dispose(); _bgImage = null; }
            _bgLoadedPath = want;
            if (string.IsNullOrEmpty(want) || !File.Exists(want)) return;
            try
            {
                // Read through memory so the file is not locked while the app runs.
                var bytes = File.ReadAllBytes(want);
                _bgImage = Image.FromStream(new MemoryStream(bytes));
            }
            catch { _bgImage = null; }
        }

        private void InvalidateBackdrop()
        {
            foreach (var m in _made)
            {
                if (m.Plain != null) m.Plain.Dispose();
                if (m.Blurred != null) m.Blurred.Dispose();
            }
            _made.Clear();
        }

        private Made MadeFor(Size size, Rectangle frame)
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i].Size == size && _made[i].Frame == frame)
                {
                    var hit = _made[i];
                    _made.RemoveAt(i);
                    _made.Add(hit);   // most recently used last
                    return hit;
                }
            var m = new Made { Size = size, Frame = frame };
            _made.Add(m);
            while (_made.Count > 3)
            {
                var old = _made[0];
                _made.RemoveAt(0);
                if (old.Plain != null) old.Plain.Dispose();
                if (old.Blurred != null) old.Blurred.Dispose();
            }
            return m;
        }

        private Size BackdropSize { get { return _slideSize.IsEmpty ? ClientSize : _slideSize; } }

        // Where the art (the picture or the gradient) is laid out, and where
        // that sits in the window. By default over the whole window, the size
        // it has (or the larger one of a slide). A window with parts that come
        // and go and barely show the art (the main window's drawer and pinned
        // rail) lays it out for the window without them, anchored to what
        // stays put: opening or pinning them no longer scales the picture again
        // under the rest (3.4.4). Past the frame the picture goes on mirrored.
        protected struct ArtPlace
        {
            public Size Canvas;       // the backdrop's size
            public Rectangle Frame;   // what the art is laid out for, in the canvas
            public int OffsetX;       // where the canvas's left edge is in the window
        }

        protected virtual ArtPlace ArtLayout()
        {
            var size = BackdropSize;
            return new ArtPlace { Canvas = size, Frame = new Rectangle(Point.Empty, size), OffsetX = 0 };
        }

        internal int ArtOffsetForTests { get { return ArtLayout().OffsetX; } }
        internal Rectangle ArtFrameForTests { get { return ArtLayout().Frame; } }
        internal Size ArtCanvasForTests { get { return ArtLayout().Canvas; } }

        private static bool SameArt(ArtPlace a, ArtPlace b) { return a.Canvas == b.Canvas && a.Frame == b.Frame; }

        protected override void OnResize(EventArgs e)
        {
            // The backdrop follows the size by itself (MadeFor); the rounded
            // region waits for the end of a slide.
            if (_slideSize.IsEmpty) UpdateRegion();
            base.OnResize(e);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        // While the window slides (the drawer opening or closing), every step
        // has to be cheap. A new size used to mean the picture scaled and
        // blurred again (some 40 ms a step with an image background) and a new
        // rounded region, which repaints the whole window. So during the slide
        // the backdrop stays the one made for the larger of the two sizes, and
        // the corners are square until the end.
        private Size _slideSize = Size.Empty;

        // The expensive part (a backdrop not made yet, the repaint with it)
        // happens here, before the caller starts the clock of the slide.
        public void BeginSlide(Size largest) { BeginSlide(largest, true); }

        // `repaint` false: the caller covers the window first and paints the
        // first step itself (the rail's slide, whose final layout is already
        // in place under the old bounds: painted now, it would show for a frame).
        public void BeginSlide(Size largest, bool repaint)
        {
            bool first = _slideSize.IsEmpty;
            var before = ArtLayout();
            _slideSize = largest;
            bool changed = false;
            if (first && IsHandleCreated && !(IsWin11 && CornerRadius <= 8) && (largest.Width > Width || largest.Height > Height))
            {
                // The rounded shape of the larger size, set without a repaint:
                // what it adds is still outside the window. (Setting Region
                // repainted the whole window before the first step.)
                using (var p = Draw.Rounded(new Rectangle(0, 0, largest.Width, largest.Height), CornerRadius))
                using (var r = new Region(p))
                using (var g = CreateGraphics())
                {
                    var h = r.GetHrgn(g);
                    if (SetWindowRgn(Handle, h, false) == 0) DeleteObject(h);   // on success Windows owns it
                }
            }
            if (!SameArt(before, ArtLayout()) && ArtBackground) { var ready = BackdropBlur; changed = true; }
            if (changed && repaint && IsHandleCreated)
            {
                Invalidate(true);
                RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0100 | 0x0080);   // RDW_UPDATENOW | RDW_ALLCHILDREN
            }
        }

        // Paints what a step uncovered right away, inside the step, instead
        // of on the next turn of the message loop: the strip the window just
        // grew stays unpainted (black) for as short a time as possible.
        public void PaintNow()
        {
            if (IsHandleCreated) RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0100 | 0x0080);   // RDW_UPDATENOW | RDW_ALLCHILDREN
        }

        public void EndSlide()
        {
            if (_slideSize.IsEmpty) return;
            var before = ArtLayout();
            _slideSize = Size.Empty;
            if (!SameArt(before, ArtLayout()) && ArtBackground) Invalidate(true);
            UpdateRegion();
        }

        // The window size the frame (the veil, the border) is painted for:
        // the window's own, except while a picture of the final layout is
        // taken before the window has that size (MainForm.ContentPicture).
        // Painted for the old size, the part past the old edge had no veil
        // and the old edge's border crossed the content.
        private Size _paintAs;
        public Size PaintAs
        {
            get { return _paintAs; }
            set { _paintAs = value; }
        }

        private Size FrameSize { get { return _paintAs.IsEmpty ? ClientSize : _paintAs; } }

        // Windows that open over another one (a question, the round's sheet,
        // a reaction...) show the art as frosted glass: the same picture,
        // blurred hard and darker, so their text sits on a calm surface. The
        // sharp picture right behind the text made them hard to read (3.4.4).
        protected bool Frosted;
        internal bool FrostedForTests { get { return Frosted; } }

        // Renders the art background once per layout: gradient or cover-scaled
        // image (frosted, in the windows over another), then the darkening veil.
        private Bitmap Backdrop
        {
            get
            {
                if (!ArtBackground) return null;
                var place = ArtLayout();
                if (place.Canvas.Width <= 0 || place.Canvas.Height <= 0) return null;
                var m = MadeFor(place.Canvas, place.Frame);
                if (m.Plain == null)
                {
                    // Premultiplied: what the double buffers are, so drawing a
                    // piece of it under a control is a copy, not a conversion.
                    var bmp = new Bitmap(place.Canvas.Width, place.Canvas.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(bmp))
                        PaintArt(g, new Rectangle(Point.Empty, place.Canvas), place.Frame, T, S, _bgImage);
                    if (Frosted)
                    {
                        var soft = FrostedOf(bmp);
                        bmp.Dispose();
                        bmp = soft;
                    }
                    m.Plain = bmp;
                }
                return m.Plain;
            }
        }

        // Blurred at a quarter of the size and scaled back: a blur that wide
        // at full size costs a lot, and the smaller one comes out smoother.
        private static Bitmap FrostedOf(Bitmap sharp)
        {
            int w = Math.Max(1, sharp.Width / 4), h = Math.Max(1, sharp.Height / 4);
            using (var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(sharp, new Rectangle(0, 0, w, h));
                }
                using (var once = Blur.Box(small, 7))
                using (var twice = Blur.Box(once, 7))
                using (var edges = new System.Drawing.Imaging.ImageAttributes())
                {
                    edges.SetWrapMode(WrapMode.TileFlipXY);   // no dark rim from outside the picture
                    var soft = new Bitmap(sharp.Width, sharp.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(soft))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(twice, new Rectangle(0, 0, soft.Width, soft.Height), 0, 0, twice.Width, twice.Height, GraphicsUnit.Pixel, edges);
                    }
                    return soft;
                }
            }
        }

        // The art background itself: a picture scaled to cover the area, or
        // the gradient, over the theme colour. Shared with the settings
        // preview so it shows exactly what the window will.
        public static void PaintArt(Graphics g, Rectangle all, Theme t, Settings s, Image img)
        {
            PaintArt(g, all, all, t, s, img);
        }

        // `frame`: what the art is laid out for, inside `all`. Past it the
        // picture (or the gradient) goes on mirrored: a wider window shows
        // more of the same picture instead of the picture scaled again.
        public static void PaintArt(Graphics g, Rectangle all, Rectangle frame, Theme t, Settings s, Image img)
        {
            using (var b = new SolidBrush(t.Background)) g.FillRectangle(b, all);
            if (img != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                double scale = Math.Max(frame.Width / (double)img.Width, frame.Height / (double)img.Height);
                int w = (int)Math.Ceiling(img.Width * scale), h = (int)Math.Ceiling(img.Height * scale);
                int x = frame.X + (frame.Width - w) / 2, y = frame.Y + (frame.Height - h) / 2;
                var picture = new Rectangle(x, y, w, h);
                // The picture itself, painted as it always was: the same pixels
                // where the window has always shown it.
                g.DrawImage(img, x, y, w, h);
                if (picture.Contains(all)) return;
                // Past it, the picture mirrored: scaled once, then as a tile.
                using (var scaled = new Bitmap(Math.Max(1, w), Math.Max(1, h), System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (var sg = Graphics.FromImage(scaled))
                    using (var edges = new System.Drawing.Imaging.ImageAttributes())
                    {
                        edges.SetWrapMode(WrapMode.TileFlipXY);   // clean edges where the mirror starts
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.DrawImage(img, new Rectangle(0, 0, scaled.Width, scaled.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, edges);
                    }
                    using (var tile = new TextureBrush(scaled, WrapMode.TileFlipXY))
                    {
                        tile.TranslateTransform(x, y);
                        var state = g.Save();
                        try
                        {
                            g.SetClip(picture, CombineMode.Exclude);
                            g.FillRectangle(tile, all);
                        }
                        finally { g.Restore(state); }
                    }
                }
            }
            else if (s != null && s.BackgroundMode == "gradient")
            {
                Color c2;
                if (!Theme.TryParseHex(s.GradientHex2, out c2)) c2 = Theme.Blend(t.Accent, t.Background, 0.55);
                using (var lg = new LinearGradientBrush(frame, t.Background, c2, 35f))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, all);
                }
            }
        }

        public static Color VeilFor(Theme t, Settings s)
        {
            int dim = s == null ? 0 : Math.Max(0, Math.Min(100, s.BackgroundDim));
            return Color.FromArgb(255 * dim / 100, t.IsDark ? Color.Black : Color.White);
        }

        private Bitmap BackdropBlur
        {
            get
            {
                var src = Backdrop;
                if (src == null) return null;
                var place = ArtLayout();
                var m = MadeFor(place.Canvas, place.Frame);
                if (m.Blurred == null)
                {
                    using (var blurred = Blur.Box(src, 14))
                    {
                        var p = new Bitmap(blurred.Width, blurred.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(p)) g.DrawImageUnscaled(blurred, 0, 0);
                        m.Blurred = p;
                    }
                }
                return m.Blurred;
            }
        }

        // The darkening veil is painted live, not baked into the cached
        // backdrop, so dragging its slider only repaints a fill. A frosted
        // window darkens (or lightens) at least this much, whatever the slider.
        private const int FrostedVeilDark = 150, FrostedVeilLight = 140;
        private Color Veil
        {
            get
            {
                var v = VeilFor(T, S);
                int least = !Frosted ? 0 : T.IsDark ? FrostedVeilDark : FrostedVeilLight;
                return v.A >= least ? v : Color.FromArgb(least, v.R, v.G, v.B);
            }
        }

        // Paints the blurred backdrop under a control (form-relative), so a
        // translucent card reads as frosted glass instead of a flat tint.
        public void PaintGlass(Graphics g, Control c, GraphicsPath clip)
        {
            var src = BackdropBlur;
            if (src == null) return;
            var origin = c.PointToScreen(Point.Empty);
            var mine = PointToScreen(Point.Empty);
            var srcRect = new Rectangle(origin.X - mine.X - ArtLayout().OffsetX, origin.Y - mine.Y, c.Width, c.Height);
            // Graphics.Clip returns a disposable Region. Saving the graphics
            // state restores the clip without allocating/leaking one on every
            // card repaint (which eventually exhausts the GDI handle quota).
            var state = g.Save();
            try
            {
                if (clip != null) g.SetClip(clip);
                var dst = new Rectangle(0, 0, c.Width, c.Height);
                // A control past the backdrop (a window bigger than its
                // canvas) has the theme's colour there, as the window has.
                var inside = Rectangle.Intersect(srcRect, new Rectangle(Point.Empty, src.Size));
                if (inside != srcRect) using (var b = new SolidBrush(T.Background)) g.FillRectangle(b, dst);
                if (!inside.IsEmpty)
                    g.DrawImage(src, new Rectangle(inside.X - srcRect.X, inside.Y - srcRect.Y, inside.Width, inside.Height), inside, GraphicsUnit.Pixel);
                var veil = Veil;
                if (veil.A > 0) using (var b = new SolidBrush(veil)) g.FillRectangle(b, dst);
            }
            finally { g.Restore(state); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            var all = Rectangle.Union(ClientRectangle, new Rectangle(Point.Empty, FrameSize));
            using (var b = new SolidBrush(T.Background)) g.FillRectangle(b, all);
            var bd = Backdrop;
            if (bd != null)
            {
                g.DrawImageUnscaled(bd, ArtLayout().OffsetX, 0);
                var veil = Veil;
                if (veil.A > 0) using (var b = new SolidBrush(veil)) g.FillRectangle(b, all);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var frame = FrameSize;
            var r = new Rectangle(0, 0, frame.Width - 1, frame.Height - 1);
            if (_dwmBorder) return;   // Windows 11 draws it, rounded, in the same colour
            if (IsWin11 && CornerRadius <= 8) using (var p = new Pen(T.Border)) e.Graphics.DrawRectangle(p, r);
            else Draw.StrokeRounded(e.Graphics, r, CornerRadius, T.Border, 1f);
        }

        // ---- the window behind, while one of its own is open over it ----
        //
        // A question, the round's sheet, a reaction, the recording...: while
        // one is open over its window, that window goes dim and blurred, and
        // what is on top is clearly what counts, as Windows 11 shows its
        // dialogs (3.4.4). The window on top is modal, so the one behind cannot
        // be used meanwhile: a picture of it, taken as the one on top opens,
        // stands in for it until the last one on top closes.
        protected bool SmokesOwner;
        private ChromeForm _smoked;   // the window behind that this one dimmed
        private SmokeLayer _smoke;
        private int _smokeCount;

        internal bool SmokedForTests { get { return _smoke != null; } }
        internal Bitmap SmokePictureForTests { get { return _smoke == null ? null : _smoke.Picture; } }

        // Whether this window can go dim now (the main window: not as the strip).
        protected virtual bool CanSmoke
        {
            get { return IsHandleCreated && Visible && WindowState == FormWindowState.Normal && ClientSize.Width > 0 && ClientSize.Height > 0; }
        }

        internal void Smoke(bool on)
        {
            if (!on)
            {
                if (_smokeCount == 0) return;
                if (--_smokeCount > 0 || _smoke == null) return;
                var layer = _smoke;
                _smoke = null;
                Controls.Remove(layer);
                layer.Dispose();
                return;
            }
            // One picture for all the windows on top at once.
            if (_smokeCount++ > 0 || !CanSmoke) return;
            Bitmap sharp = null;
            try
            {
                sharp = new Bitmap(ClientSize.Width, ClientSize.Height);
                DrawToBitmap(sharp, new Rectangle(Point.Empty, ClientSize));
                _smoke = new SmokeLayer(sharp, SmokeOf(sharp, T), ClientSize);
                sharp = null;   // the layer has it
                Controls.Add(_smoke);
                _smoke.BringToFront();
                _smoke.Start();
            }
            catch
            {
                if (sharp != null) sharp.Dispose();
                if (_smoke != null) { Controls.Remove(_smoke); _smoke.Dispose(); _smoke = null; }
            }
        }

        // Blurred at half the size and darkened (lightened in a light theme
        // would wash it out: darkened in both, less in the light one).
        private static Bitmap SmokeOf(Bitmap sharp, Theme t)
        {
            int w = Math.Max(1, sharp.Width / 2), h = Math.Max(1, sharp.Height / 2);
            using (var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(sharp, new Rectangle(0, 0, w, h));
                }
                using (var blurred = Blur.Box(small, 3))
                using (var edges = new System.Drawing.Imaging.ImageAttributes())
                {
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    var smoke = new Bitmap(sharp.Width, sharp.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(smoke))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(blurred, new Rectangle(0, 0, smoke.Width, smoke.Height), 0, 0, blurred.Width, blurred.Height, GraphicsUnit.Pixel, edges);
                        using (var b = new SolidBrush(Color.FromArgb(t.IsDark ? SmokeDark : SmokeLight, 0, 0, 0)))
                            g.FillRectangle(b, 0, 0, smoke.Width, smoke.Height);
                    }
                    return smoke;
                }
            }
        }

        internal const int SmokeDark = 115, SmokeLight = 80;

        // A window of its own over another one: dims that one while it is open.
        protected override void OnShown(EventArgs e)
        {
            if (SmokesOwner && _smoked == null)
            {
                // ShowDialog(window) and Show(window) set it (every one of these
                // windows opens with its owner given).
                var owner = Owner as ChromeForm;
                if (owner != null && owner != this && !owner.IsDisposed)
                {
                    _smoked = owner;
                    owner.Smoke(true);   // before this one fades in over it
                }
            }
            base.OnShown(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Unsmoke();
            base.OnFormClosed(e);
        }

        private void Unsmoke()
        {
            var owner = _smoked;
            _smoked = null;
            if (owner != null && !owner.IsDisposed) owner.Smoke(false);
        }

        // The picture of the window behind, fading from sharp to dim.
        private sealed class SmokeLayer : Control
        {
            private readonly Bitmap _sharp, _dim;
            private readonly System.Diagnostics.Stopwatch _clock = new System.Diagnostics.Stopwatch();
            private readonly Timer _timer = new Timer { Interval = 15 };
            private double _t = 1;
            private const double FadeMs = 150;

            public SmokeLayer(Bitmap sharp, Bitmap dim, Size size)
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                TabStop = false;
                _sharp = sharp;
                _dim = dim;
                Bounds = new Rectangle(Point.Empty, size);
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                _timer.Tick += delegate
                {
                    _t = Math.Min(1, _clock.Elapsed.TotalMilliseconds / FadeMs);
                    if (_t >= 1) _timer.Stop();
                    Invalidate();
                };
            }

            internal Bitmap Picture { get { return _dim; } }

            public void Start()
            {
                if (!Motion.Enabled) { _t = 1; Invalidate(); return; }
                _t = 0;
                _clock.Restart();
                _timer.Start();
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                // The window grew under it (a scale changed meanwhile): the part
                // the picture does not reach is dark as well.
                if (Width > _dim.Width || Height > _dim.Height)
                    using (var b = new SolidBrush(Color.FromArgb(24, 24, 24)))
                    {
                        g.FillRectangle(b, _dim.Width, 0, Math.Max(0, Width - _dim.Width), Height);
                        g.FillRectangle(b, 0, _dim.Height, Width, Math.Max(0, Height - _dim.Height));
                    }
                if (_t >= 1) { g.DrawImageUnscaled(_dim, 0, 0); return; }
                g.DrawImageUnscaled(_sharp, 0, 0);
                Placeholder.DrawAlpha(g, _dim, 0, 0, 1 - (1 - _t) * (1 - _t));   // ease-out
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _timer.Stop();
                    _timer.Dispose();
                    _sharp.Dispose();
                    _dim.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Unsmoke();   // closed without FormClosed (disposed straight away)
                if (_smoke != null) { Controls.Remove(_smoke); _smoke.Dispose(); _smoke = null; }
                if (_fade != null) { _fade.Stop(); _fade.Dispose(); _fade = null; }
                InvalidateBackdrop();
                if (_bgImage != null) { _bgImage.Dispose(); _bgImage = null; }
            }
            base.Dispose(disposing);
        }
    }
}
