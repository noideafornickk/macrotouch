using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch
{
    // Draws numbered markers over the target picture so the user can see
    // where each step lands. Preview mode is click-through. Edit mode is
    // deliberately different: every pixel is solid, so a missed marker can
    // never become an accidental click in the game underneath.
    public class OverlayForm : Form
    {
        private RenderSurface _surface;
        private IList<Step> _steps;
        private int _highlight = -1;
        private int _selected = -1;
        private HashSet<int> _only;   // steps chosen one by one ("Mostrar" left on); null: by _highlight
        private Theme _theme = Theme.Preset("Escuro");
        private readonly Timer _autoHide = new Timer();
        private readonly InputShieldForm _shield = new InputShieldForm();
        // The preparation guide reuses the same marker renderer, in a purely
        // passive layer. Its photo owns lifetime and window identity checks.
        internal bool GuidePreview;
        internal bool GuideExcludedFromCapture { get; private set; }

        // The markers at the scale of the screen they are on (this window is
        // per-monitor aware): fixed pixels and a 10 pt font of the system's
        // scale left them small on a 150-200% screen.
        private float U { get { return Math.Max(1f, DeviceDpi / 96f); } }
        private int Px(float v) { return (int)Math.Round(v * U); }
        private Font _numberFont;
        private float _numberScale;
        private Font NumberFont
        {
            get
            {
                if (_numberFont == null || _numberScale != U)
                {
                    if (_numberFont != null) _numberFont.Dispose();
                    _numberScale = U;
                    _numberFont = new Font("Segoe UI", 13.333f * U, FontStyle.Bold, GraphicsUnit.Pixel);   // 10 pt at 100%
                }
                return _numberFont;
            }
        }
        internal int MarkerRadius(bool hot) { return Px(hot ? 20 : 15); }

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // Managed TopMost activates during CreateHandle/Show on Framework.
            // Keep the native topmost style without that setter.
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;
            _autoHide.Tick += delegate { HideOverlay(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // Which view is on screen: -1 = every step, otherwise that step's
        // index. Hidden fires whenever the markers go away, by timer or by
        // request, so buttons can drop their "showing" look.
        public int Highlight { get { return _highlight; } }
        public int SelectedStep { get { return _selected; } }
        public bool Showing { get { return Visible; } }
        public bool Editing { get { return _editable; } }
        public event EventHandler Hidden;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // Click-through is decided per pixel in WM_NCHITTEST below,
                // so the markers can be grabbed while the rest stays glass.
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                if (GuidePreview) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // --- dragging the markers ------------------------------------------

        // Raised with the step index while a marker is being dragged (the
        // step's coordinates already updated) and once when it is dropped.
        public event Action<int> StepMoved;
        public event Action<int> StepDropped;
        public event Action<int> StepSelected;
        public event Action<int> StepMoveStarted;
        public event Func<int, bool> StepDropping;

        private bool _editable;
        private int _dragIdx = -1;
        private int _dragHandle;      // 0 = the click point, 1 = a drag's end point
        private int _dragStartX, _dragStartY, _dragStartX2, _dragStartY2;
        private bool _endingDrag;

        private const int WM_CANCELMODE = 0x001F, WM_NCHITTEST = 0x0084, WM_MOUSEACTIVATE = 0x0021;
        private const int HTTRANSPARENT = -1, HTCLIENT = 1, MA_NOACTIVATE = 3;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CANCELMODE && _dragIdx >= 0)
            {
                EndDrag(false);
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            if (m.Msg == WM_NCHITTEST)
            {
                // Preview is glass. During editing the entire target is a
                // shield: an imprecise click is swallowed instead of being
                // delivered to the application underneath.
                int idx, handle;
                bool marker = _editable && _steps != null &&
                              HitHandle(PointToClient(new Point(unchecked((short)(long)m.LParam), unchecked((short)((long)m.LParam >> 16)))), out idx, out handle);
                m.Result = (IntPtr)(_editable || marker ? HTCLIENT : HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        private bool HitHandle(Point local, out int idx, out int handle)
        {
            idx = -1; handle = 0;
            if (_steps == null) return false;
            for (int i = _steps.Count - 1; i >= 0; i--)
            {
                if (!Drawn(i)) continue;
                var s = _steps[i];
                bool hot = Hot(i);
                int r = MarkerRadius(hot) + Px(5);
                var p1 = Local(ToDisplay(s.X, s.Y));
                if (Near(local, p1, r)) { idx = i; handle = 0; return true; }
                if (s.KindValue == StepKind.Swipe)
                {
                    var p2 = Local(ToDisplay(s.X2, s.Y2));
                    if (Near(local, p2, Px(12))) { idx = i; handle = 1; return true; }
                }
            }
            return false;
        }

        // The accent the markers are drawn with, never the see-through key.
        // A custom accent of magenta made markers and trails invisible, and
        // with nothing to grab the shield took every click. One a hair off
        // magenta blends into it at the trails' transparency (alpha 90 moves
        // a channel by a third of the difference), so the whole neighbourhood
        // gives way to a darker magenta that no blend brings back to the key.
        private Color Ink
        {
            get
            {
                var c = _theme.Accent;
                bool nearKey = c.R >= 253 && c.G <= 2 && c.B >= 253;
                return nearKey ? Color.FromArgb(c.A, 224, 0, 224) : c;
            }
        }

        // Which markers are on screen, and which one stands out.
        private bool Drawn(int i)
        {
            // A key has no point on the game: no marker.
            if (_steps != null && i >= 0 && i < _steps.Count && _steps[i] != null && _steps[i].IsKey) return false;
            return _only != null ? _only.Contains(i) : _highlight < 0 || i == _highlight;
        }

        private bool Hot(int i)
        {
            return i == (_only == null && _highlight >= 0 ? _highlight : _selected);
        }

        private static bool Near(Point a, Point b, int r)
        {
            int dx = a.X - b.X, dy = a.Y - b.Y;
            return dx * dx + dy * dy <= r * r;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int idx, handle;
            if (e.Button == MouseButtons.Left && _editable && HitHandle(e.Location, out idx, out handle))
            {
                SelectStep(idx);
                if (StepMoveStarted != null) StepMoveStarted(idx);
                _dragIdx = idx;
                _dragHandle = handle;
                var s = _steps[idx];
                _dragStartX = s.X; _dragStartY = s.Y;
                _dragStartX2 = s.X2; _dragStartY2 = s.Y2;
                _autoHide.Stop();
                Capture = true;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragIdx >= 0)
            {
                var screen = PointToScreen(e.Location);
                var bounds = _surface == null ? Rectangle.Empty : _surface.ScreenRect;
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    base.OnMouseMove(e);
                    return;
                }
                // Mouse capture keeps delivering coordinates even after the
                // cursor leaves the overlay. Clamp both desktop and emulator
                // edits to the last valid pixel of the target surface.
                screen.X = Math.Max(bounds.Left, Math.Min(bounds.Right - 1, screen.X));
                screen.Y = Math.Max(bounds.Top, Math.Min(bounds.Bottom - 1, screen.Y));
                int ax, ay;
                if (_surface.Pid == 0)
                {
                    ax = screen.X; ay = screen.Y;   // screen macros: pixels are pixels
                }
                else if (_surface.Scale <= 0 || _surface.AndroidW <= 0 || _surface.AndroidH <= 0)
                {
                    base.OnMouseMove(e);
                    return;
                }
                else
                {
                    ax = (int)Math.Round((screen.X - _surface.Left) / _surface.Scale);
                    ay = (int)Math.Round((screen.Y - _surface.Top) / _surface.Scale);
                    ax = Math.Max(0, Math.Min(_surface.AndroidW - 1, ax));
                    ay = Math.Max(0, Math.Min(_surface.AndroidH - 1, ay));
                }
                var s = _steps[_dragIdx];
                if (_dragHandle == 1) { s.X2 = ax; s.Y2 = ay; }
                else
                {
                    if (s.KindValue != StepKind.Swipe) { s.X2 = ax; s.Y2 = ay; }
                    s.X = ax; s.Y = ay;
                }
                Invalidate();
                if (StepMoved != null) StepMoved(_dragIdx);
            }
            else
            {
                int idx, handle;
                Cursor = _editable && HitHandle(e.Location, out idx, out handle) ? Cursors.SizeAll : Cursors.Default;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragIdx >= 0 && e.Button == MouseButtons.Left)
            {
                EndDrag(true);
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            // Capture can be stolen without a MouseUp (Alt+Tab, UAC or
            // another window). Never leave a half-finished drag armed.
            if (_dragIdx >= 0 && !Capture && !_endingDrag) EndDrag(false);
            base.OnMouseCaptureChanged(e);
        }

        private void EndDrag(bool commit)
        {
            int done = _dragIdx;
            if (done < 0)
            {
                if (Capture) Capture = false;
                return;
            }

            bool changed = false;
            if (_steps != null && done < _steps.Count)
            {
                var s = _steps[done];
                changed = s.X != _dragStartX || s.Y != _dragStartY ||
                          s.X2 != _dragStartX2 || s.Y2 != _dragStartY2;
            }

            bool allowCommit = commit && changed;
            if (allowCommit && StepDropping != null)
            {
                foreach (Func<int, bool> validate in StepDropping.GetInvocationList())
                {
                    try { if (!validate(done)) allowCommit = false; }
                    catch { allowCommit = false; }
                }
            }

            _dragIdx = -1;
            if (!allowCommit && changed && _steps != null && done < _steps.Count)
            {
                var s = _steps[done];
                s.X = _dragStartX; s.Y = _dragStartY;
                s.X2 = _dragStartX2; s.Y2 = _dragStartY2;
                Invalidate();
                if (StepMoved != null) StepMoved(done);
            }
            if (Capture)
            {
                _endingDrag = true;
                try { Capture = false; }
                finally { _endingDrag = false; }
            }
            if (allowCommit && StepDropped != null) StepDropped(done);
        }

        // The keyboard's drag: the selected marker's point moves `dx`, `dy`
        // (the surface's pixels: the screen's, or Android's on the emulator)
        // through the same events as a drag and drop, so the Desfazer, the
        // check that the game did not move and the list all follow. Returns
        // whether it moved (an edge stops it).
        public bool Nudge(int dx, int dy)
        {
            if (!_editable || !Visible || _steps == null || _surface == null || _dragIdx >= 0) return false;
            if (_selected < 0 || _selected >= _steps.Count || _steps[_selected] == null || _steps[_selected].IsKey) return false;
            var s = _steps[_selected];
            int nx = s.X + dx, ny = s.Y + dy;
            if (_surface.Pid == 0)
            {
                var b = _surface.ScreenRect;
                if (b.Width <= 0 || b.Height <= 0) return false;
                nx = Math.Max(b.Left, Math.Min(b.Right - 1, nx));
                ny = Math.Max(b.Top, Math.Min(b.Bottom - 1, ny));
            }
            else
            {
                if (_surface.AndroidW <= 0 || _surface.AndroidH <= 0) return false;
                nx = Math.Max(0, Math.Min(_surface.AndroidW - 1, nx));
                ny = Math.Max(0, Math.Min(_surface.AndroidH - 1, ny));
            }
            if (nx == s.X && ny == s.Y) return false;
            int idx = _selected;
            if (StepMoveStarted != null) StepMoveStarted(idx);
            _dragIdx = idx;
            _dragHandle = 0;
            _dragStartX = s.X; _dragStartY = s.Y;
            _dragStartX2 = s.X2; _dragStartY2 = s.Y2;
            if (s.KindValue != StepKind.Swipe) { s.X2 = nx; s.Y2 = ny; }
            s.X = nx; s.Y = ny;
            Invalidate();
            if (StepMoved != null) StepMoved(idx);
            EndDrag(true);
            return s.X == nx && s.Y == ny;
        }

        public void SelectStep(int index)
        {
            if (_steps == null || index < 0 || index >= _steps.Count) return;
            if (_selected == index) { Invalidate(); return; }
            _selected = index;
            Invalidate();
            if (StepSelected != null) StepSelected(index);
        }

        // `editable`: markers can be dragged and the overlay stays up until
        // asked to go (the editor's eye buttons); otherwise it is glass and
        // hides itself after `autoHideMs`.
        public void ShowSteps(RenderSurface surface, IList<Step> steps, int highlight, Theme theme, int autoHideMs, bool editable)
        {
            ShowSteps(surface, steps, highlight, highlight >= 0 ? highlight : 0, theme, autoHideMs, editable);
        }

        // `selected` is independent from `highlight`: highlight controls
        // whether one or every marker is visible, while selected controls the
        // emphasized marker in the all-steps view.
        public void ShowSteps(RenderSurface surface, IList<Step> steps, int highlight, int selected, Theme theme, int autoHideMs, bool editable)
        {
            _editable = editable;
            EndDrag(false);
            _selected = steps != null && selected >= 0 && selected < steps.Count ? selected : -1;
            ShowSteps(surface, steps, highlight, theme, autoHideMs);
        }

        public void ShowSteps(RenderSurface surface, IList<Step> steps, int highlight, Theme theme, int autoHideMs)
        {
            _only = null;
            Put(surface, steps, highlight, theme, autoHideMs);
        }

        // A preview of the steps in `only` (indices), each with its path: the
        // editor's "Mostrar" left on while steps are picked in the list.
        // Glass like any preview, and up until asked to go.
        public void ShowOnly(RenderSurface surface, IList<Step> steps, ICollection<int> only, int selected, Theme theme)
        {
            _editable = false;
            EndDrag(false);
            _selected = steps != null && selected >= 0 && selected < steps.Count ? selected : -1;
            _only = new HashSet<int>(only ?? new int[0]);
            Put(surface, steps, -1, theme, 0);
        }

        // The steps on screen when they were picked one by one; null otherwise.
        public ICollection<int> Only { get { return _only; } }

        private void Put(RenderSurface surface, IList<Step> steps, int highlight, Theme theme, int autoHideMs)
        {
            if (surface == null || surface.Minimized || surface.ScreenRect.Width <= 0 || surface.ScreenRect.Height <= 0)
            {
                HideOverlay();
                return;
            }
            _surface = surface;
            _steps = steps;
            _highlight = highlight;
            _theme = theme;
            Bounds = surface.ScreenRect;
            if (_editable)
            {
                // TransparencyKey pixels can be omitted from hit testing by
                // DWM before WM_NCHITTEST reaches us. A separate, almost
                // invisible layered window gives blank pixels a real input
                // target. It is placed below this marker window and above the
                // game, so misses are swallowed without hiding the picture.
                _shield.Cover(surface.ScreenRect);
                if (!_shield.Visible) _shield.Show();
                Native.SetWindowPos(_shield.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }
            else if (_shield.Visible) _shield.Hide();
            if (!Visible) Show();
            // The editor and the main window are topmost too, and a click on
            // them raises them above this one; every marker that fell behind
            // the editor then vanished. Put the markers back on top each time.
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Invalidate();

            _autoHide.Stop();
            if (autoHideMs > 0)
            {
                _autoHide.Interval = autoHideMs;
                _autoHide.Start();
            }
        }

        public void HideOverlay()
        {
            _autoHide.Stop();
            EndDrag(false);
            _editable = false;
            _only = null;
            if (_shield.Visible) _shield.Hide();
            if (!Visible) return;
            Hide();
            if (Hidden != null) Hidden(this, EventArgs.Empty);
        }

        public void RefreshSteps()
        {
            if (Visible) Invalidate();
        }

        public void SetView(int highlight, int selected)
        {
            if (_steps == null || _steps.Count == 0) { HideOverlay(); return; }
            _only = null;
            _highlight = highlight >= 0 && highlight < _steps.Count ? highlight : -1;
            _selected = selected >= 0 && selected < _steps.Count ? selected : -1;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible)
            {
                EndDrag(false);
                if (_shield.Visible) _shield.Hide();
            }
            base.OnVisibleChanged(e);
        }

        protected override void OnHandleCreated(System.EventArgs e)
        {
            base.OnHandleCreated(e);
            if (GuidePreview)
            {
                GuideExcludedFromCapture = VisualReferenceOverlay.Exclude(Handle);
                if (MacroTouch.Ui.ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
            }
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            // PerMonitorV2 may apply its suggested bounds after a form crosses
            // to a monitor with another scale. The overlay is coordinate
            // geometry, not layout: it must cover the RenderSurface exactly.
            if (_surface == null || IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed || _surface == null) return;
                    Bounds = _surface.ScreenRect;
                    if (_editable) _shield.Cover(_surface.ScreenRect);
                });
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _autoHide.Stop();
                _autoHide.Dispose();
                _shield.Dispose();
                if (_numberFont != null) { _numberFont.Dispose(); _numberFont = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_surface == null || _steps == null) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            for (int i = 0; i < _steps.Count; i++)
            {
                var s = _steps[i];
                bool hot = Hot(i);
                if (!Drawn(i)) continue;   // single-step view, or steps picked one by one

                var p1 = Local(ToDisplay(s.X, s.Y));

                // The travel the mouse recorded on its way here, and along a
                // drag, drawn faintly so the click markers stay on top.
                if (s.HasPath) DrawTrail(g, s.Path, Color.FromArgb(hot ? 150 : 90, Ink), 2f * U);
                if (s.HasDrag) DrawTrail(g, s.Drag, Color.FromArgb(hot ? 190 : 120, Ink), 3f * U);
                if (s.KindValue == StepKind.Swipe)
                {
                    var p2 = Local(ToDisplay(s.X2, s.Y2));
                    using (var pen = new Pen(Ink, (hot ? 4f : 3f) * U))
                    {
                        pen.EndCap = LineCap.ArrowAnchor;
                        g.DrawLine(pen, p1, p2);
                    }
                    DrawDot(g, p2, Px(7), Ink, false, 2f * U);
                }

                DrawMarker(g, p1, i + 1, hot, s.KindValue == StepKind.Hold);
            }
        }

        private void DrawTrail(Graphics g, System.Collections.Generic.List<int> pts, Color color, float width)
        {
            int n = pts.Count / 3;
            if (n < 2) return;
            var poly = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                var p = Local(ToDisplay(pts[i * 3], pts[i * 3 + 1]));
                poly[i] = new PointF(p.X, p.Y);
            }
            using (var pen = new Pen(color, width))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLines(pen, poly);
            }
        }

        private Point Local(Point screen)
        {
            return new Point(screen.X - Left, screen.Y - Top);
        }

        private Point ToDisplay(int x, int y)
        {
            // Desktop macro coordinates are already absolute screen pixels.
            // Adding the virtual-screen origin a second time broke monitors to
            // the left or above the primary display.
            return _surface != null && _surface.Pid == 0
                ? new Point(x, y)
                : Emulator.ToScreen(_surface, x, y);
        }

        private void DrawMarker(Graphics g, Point c, int number, bool hot, bool hold)
        {
            int r = MarkerRadius(hot);
            var fill = Color.FromArgb(hot ? 230 : 190, Ink);
            var ring = hot ? Color.White : Color.FromArgb(200, Color.White);

            using (var b = new SolidBrush(fill)) g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
            using (var p = new Pen(ring, (hot ? 3f : 2f) * U)) g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
            if (hold)
            {
                int o = Px(5);
                using (var p = new Pen(ring, 2f * U)) g.DrawEllipse(p, c.X - r - o, c.Y - r - o, (r + o) * 2, (r + o) * 2);
            }

            var text = number.ToString();
            var sz = TextRenderer.MeasureText(g, text, NumberFont, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, text, NumberFont, new Point(c.X - sz.Width / 2, c.Y - sz.Height / 2),
                _theme.AccentText, TextFormatFlags.NoPadding);
        }

        private static void DrawDot(Graphics g, Point c, int r, Color color, bool hollow, float ringWidth)
        {
            using (var b = new SolidBrush(Color.FromArgb(200, color)))
                g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
            using (var p = new Pen(Color.White, ringWidth))
                g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
        }

        // Kept separate from the colour-key marker form because transparent
        // pixels of a layered window are not a reliable input boundary on all
        // Windows 10/11 compositor configurations.
        private sealed class InputShieldForm : Form
        {
            private const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
            private Rectangle _desiredBounds;

            public InputShieldForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                // Native topmost keeps the shield above the game without
                // Form.TopMost stealing keyboard focus at handle creation.
                BackColor = Color.Black;
                Opacity = 0.01;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            public void Cover(Rectangle bounds)
            {
                _desiredBounds = bounds;
                Bounds = bounds;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
                base.WndProc(ref m);
            }

            protected override void OnDpiChanged(DpiChangedEventArgs e)
            {
                base.OnDpiChanged(e);
                if (_desiredBounds.IsEmpty || IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed && !_desiredBounds.IsEmpty) Bounds = _desiredBounds;
                    });
                }
                catch { }
            }
        }
    }
}
