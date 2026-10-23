using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal enum ReferenceGuideDisposition { Show, Hide, Close }

    internal sealed class ReferenceGuideWindowState
    {
        internal bool Exists, Visible, Minimized, Foreground;
        internal uint ProcessId;
        internal Rectangle Client;
    }

    // The picture is passive in every state. The separate, non-activating
    // toolbar is the only surface that accepts clicks; neither owns hooks or
    // synthesizes any game input. One UI timer follows the bound HWND/PID.
    public sealed class VisualReferenceOverlay : Form
    {
        private readonly VisualReference _reference;
        private Bitmap _image;
        private readonly IntPtr _target;
        private readonly uint _pid;
        private readonly Timer _follow = new Timer { Interval = 100 };
        private readonly ReferenceGuideBar _bar;
        private readonly Theme _theme;
        private Form _lifetimeOwner;
        private bool _disposed, _suspended, _shownOnce;
        private int _opacityPercent = 30;
        public bool ExcludedFromCapture { get { return _excluded && _bar.Excluded; } }
        private bool _excluded;
        public string StopReason { get; private set; }
        internal static Func<IntPtr, bool> ExcludeForTests = null;
        internal int ExtendedStyleForTests { get { return CreateParams.ExStyle; } }
        internal bool TimerEnabledForTests { get { return _follow.Enabled; } }
        internal bool ResourcesReleasedForTests { get { return _image == null && _bar.IsDisposed; } }

        internal VisualReferenceOverlay(VisualReference reference, IntPtr target, uint pid, Theme theme)
        {
            if (reference == null) throw new ArgumentNullException("reference");
            string why = reference.InvalidReason();
            if (why != null) throw new InvalidDataException(why);
            _reference = reference.Clone(); _target = target; _pid = pid;
            _theme = theme ?? Theme.Preset("Escuro");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true;
            BackColor = _theme.Background; Opacity = _opacityPercent / 100.0;
            _image = _reference.Decode();
            _bar = new ReferenceGuideBar(_theme);
            _bar.ChangeOpacity += delegate(int delta) { SetOpacity(_opacityPercent + delta); };
            _bar.Finished += delegate { StopReason = "Guia fechado."; Close(); };
            _follow.Tick += delegate { RefreshTarget(); };
            SetOpacity(_opacityPercent);
        }

        public static VisualReferenceOverlay ShowGuide(Form owner, VisualReference reference, IntPtr hwnd)
        { return ShowGuide(owner, reference, hwnd, Theme.Preset("Escuro")); }

        public static VisualReferenceOverlay ShowGuide(Form owner, VisualReference reference, IntPtr hwnd, Theme theme)
        {
            if (owner == null || owner.IsDisposed) throw new InvalidOperationException("A janela do editor foi fechada.");
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) throw new InvalidOperationException("A janela do jogo não está disponível.");
            uint pid = Native.ProcessIdOfWindow(hwnd);
            if (pid == 0) throw new InvalidOperationException("Não foi possível confirmar o aplicativo do jogo.");
            string process = Path.GetFileName(Native.ExePathOfProcess(pid));
            if (reference == null || !string.Equals(process, reference.AppProcess, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Esta referência pertence a outro aplicativo. Guarde uma referência para a janela atual.");
            WindowGeometrySnapshot geometry;
            if (!WindowGeometry.TryCapture(hwnd, out geometry) || geometry.ClientBounds.Size != new Size(reference.Width, reference.Height))
                throw new InvalidOperationException("O jogo deve ter a mesma área interna da referência (" + reference.Width + " × " + reference.Height + " px). Ajuste a janela ou guarde outra referência.");
            VisualReferenceOverlay result = null;
            try
            {
                result = new VisualReferenceOverlay(reference, hwnd, pid, theme);
                result._lifetimeOwner = owner;
                owner.FormClosed += result.OwnerClosed;
                owner.Disposed += result.OwnerDisposed;
                result.Owner = owner;
                result._bar.Owner = result;
                // First positioning does not require that focus already returned
                // from the editor. The guide waits hidden until the game is front.
                result.RefreshTarget();
                if (!result.IsDisposed) result._follow.Start();
                return result;
            }
            catch { if (result != null) result.Dispose(); throw; }
        }

        private void OwnerClosed(object sender, FormClosedEventArgs e) { if (!IsDisposed) Close(); }
        private void OwnerDisposed(object sender, EventArgs e) { if (!IsDisposed) Close(); }

        public void SuspendGuide(bool suspended)
        {
            if (_disposed) return;
            _suspended = suspended;
            if (suspended) HideGuide(); else RefreshTarget();
        }

        public void SetOpacity(int percentage)
        {
            if (_disposed) return;
            _opacityPercent = Math.Max(10, Math.Min(70, percentage));
            Opacity = _opacityPercent / 100.0;
            _bar.SetPercentage(_opacityPercent);
        }

        internal static ReferenceGuideDisposition Classify(ReferenceGuideWindowState state, uint expectedPid, Size expectedSize, bool shownOnce)
        {
            if (state == null || !state.Exists || expectedPid == 0 || state.ProcessId != expectedPid) return ReferenceGuideDisposition.Close;
            if (!state.Visible || state.Minimized) return shownOnce ? ReferenceGuideDisposition.Close : ReferenceGuideDisposition.Hide;
            if (state.Client.Size != expectedSize) return ReferenceGuideDisposition.Close;
            return state.Foreground ? ReferenceGuideDisposition.Show : shownOnce ? ReferenceGuideDisposition.Close : ReferenceGuideDisposition.Hide;
        }

        private ReferenceGuideWindowState ReadTarget()
        {
            var state = new ReferenceGuideWindowState { Exists = Native.IsWindow(_target) };
            if (!state.Exists) return state;
            state.ProcessId = Native.ProcessIdOfWindow(_target);
            state.Visible = Native.IsWindowVisible(_target); state.Minimized = Native.IsIconic(_target);
            state.Foreground = Native.GetForegroundWindow() == _target;
            WindowGeometrySnapshot geometry;
            if (WindowGeometry.TryCapture(_target, out geometry)) state.Client = geometry.ClientBounds;
            return state;
        }

        private void RefreshTarget()
        {
            if (_disposed || IsDisposed) return;
            if (_lifetimeOwner != null && _lifetimeOwner.IsDisposed) { Close(); return; }
            var state = ReadTarget();
            var disposition = Classify(state, _pid, new Size(_reference.Width, _reference.Height), _shownOnce && !_suspended);
            if (disposition == ReferenceGuideDisposition.Close)
            {
                StopReason = !state.Exists || state.ProcessId != _pid ? "A janela do jogo foi encerrada ou trocada." :
                    !state.Foreground || !state.Visible || state.Minimized ? "O jogo saiu do foco. O guia foi fechado." :
                    "O tamanho da janela mudou. Abra o guia novamente com as dimensões da referência.";
                Close(); return;
            }
            if (_suspended || disposition == ReferenceGuideDisposition.Hide) { HideGuide(); return; }
            Place(state.Client);
            _bar.PlaceNear(state.Client, Screen.FromRectangle(state.Client).WorkingArea);
            _shownOnce = true;
        }

        private void HideGuide()
        {
            if (Visible) Hide();
            if (_bar.Visible) _bar.Hide();
        }

        private void Place(Rectangle client)
        {
            if (!IsHandleCreated) CreateHandle();
            if (Bounds != client || !Visible)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, client.X, client.Y, client.Width, client.Height, Native.SWP_NOACTIVATE);
            if (!Visible)
            {
                Show();
                if (!_excluded) _excluded = Exclude(Handle);
            }
        }

        internal static bool Exclude(IntPtr handle) { return ExcludeForTests != null ? ExcludeForTests(handle) : Native.TryExcludeFromCapture(handle); }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); _excluded = Exclude(Handle);
            if (ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; }
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (_image == null) return;
            var g = e.Graphics; g.DrawImageUnscaled(_image, 0, 0); g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < _reference.Points.Count; i++)
            {
                var point = _reference.Points[i]; int r = 9;
                using (var bg = new SolidBrush(_theme.Background)) g.FillEllipse(bg, point.X - r, point.Y - r, r * 2, r * 2);
                using (var pen = new Pen(_theme.Accent, 2))
                {
                    g.DrawEllipse(pen, point.X - r, point.Y - r, r * 2, r * 2);
                    g.DrawLine(pen, point.X - 14, point.Y, point.X + 14, point.Y);
                    g.DrawLine(pen, point.X, point.Y - 14, point.X, point.Y + 14);
                }
                var label = new Rectangle(Math.Max(0, Math.Min(Width - 180, point.X + 15)), Math.Max(0, Math.Min(Height - 22, point.Y - 11)), 180, 22);
                Draw.Text(g, (i + 1) + ". " + point.Name, Fonts.SmallBold, _theme.Text, label, ContentAlignment.MiddleLeft);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true; _follow.Stop(); _follow.Dispose();
                if (_lifetimeOwner != null) { _lifetimeOwner.FormClosed -= OwnerClosed; _lifetimeOwner.Disposed -= OwnerDisposed; _lifetimeOwner = null; }
                if (_bar != null) _bar.Dispose();
                if (_image != null) { _image.Dispose(); _image = null; }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ReferenceGuideBar : Form
    {
        private readonly Theme _theme;
        private readonly TextLabel _label = new TextLabel { Font = Fonts.SmallBold, TextAlign = ContentAlignment.MiddleLeft };
        private readonly IconButton _less = new IconButton { Icon = Icons.Minus, Role = ButtonRole.Neutral };
        private readonly IconButton _more = new IconButton { Icon = Icons.Plus, Role = ButtonRole.Neutral };
        private readonly IconButton _close = new IconButton { Icon = Icons.Close, Caption = "Fechar guia", Role = ButtonRole.Neutral };
        internal event Action<int> ChangeOpacity;
        internal event Action Finished;
        internal bool Excluded { get; private set; }
        internal ReferenceGuideBar(Theme theme)
        {
            _theme = theme; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true; BackColor = theme.Surface;
            foreach (Control c in new Control[] { _label, _less, _more, _close }) { Controls.Add(c); var t = c as ThemedControl; if (t != null) t.ApplyTheme(theme); }
            _less.CaptionFont = _more.CaptionFont = _close.CaptionFont = Fonts.Control;
            _less.AccessibleName = "Diminuir a opacidade da referência"; _more.AccessibleName = "Aumentar a opacidade da referência";
            _close.AccessibleName = "Fechar guia e voltar ao editor";
            _less.Click += delegate { var h = ChangeOpacity; if (h != null) h(-10); };
            _more.Click += delegate { var h = ChangeOpacity; if (h != null) h(10); };
            _close.Click += delegate { var h = Finished; if (h != null) h(); };
        }
        internal void SetPercentage(int value) { _label.Text = "Referência · " + value + "%"; _less.Enabled = value > 10; _more.Enabled = value < 70; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); Excluded = VisualReferenceOverlay.Exclude(Handle);
            if (ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }
        internal static Rectangle Placement(Rectangle client, Rectangle work, Size size)
        {
            int x = Math.Max(work.Left, Math.Min(work.Right - size.Width, client.Right - size.Width));
            int y = client.Top - size.Height - 4;
            if (y < work.Top) y = client.Bottom + 4;
            if (y + size.Height > work.Bottom) y = Math.Max(work.Top, client.Top + 4);
            return new Rectangle(x, Math.Max(work.Top, y), size.Width, size.Height);
        }
        internal void PlaceNear(Rectangle client, Rectangle work)
        {
            float dpi = Math.Max(1f, Native.DpiForRect(client) / 96f);
            int h = (int)Math.Round(38 * dpi), gap = (int)Math.Round(4 * dpi), button = (int)Math.Round(30 * dpi), close = (int)Math.Round(132 * dpi);
            int w = Math.Min(work.Width, (int)Math.Round(370 * dpi));
            var r = Placement(client, work, new Size(w, h));
            if (!IsHandleCreated) CreateHandle();
            if (Bounds != r || !Visible) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.X, r.Y, r.Width, r.Height, Native.SWP_NOACTIVATE);
            _close.Bounds = new Rectangle(w - gap - close, gap, close, h - 2 * gap);
            _more.Bounds = new Rectangle(_close.Left - gap - button, gap, button, h - 2 * gap);
            _less.Bounds = new Rectangle(_more.Left - gap - button, gap, button, h - 2 * gap);
            _label.Bounds = new Rectangle(gap * 2, gap, Math.Max(1, _less.Left - gap * 3), h - 2 * gap);
            if (!Visible) { Show(); if (!Excluded) Excluded = VisualReferenceOverlay.Exclude(Handle); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(_theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
