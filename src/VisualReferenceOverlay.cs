using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public enum ReferenceGuideMode { Image, Steps, Both }
    internal enum ReferenceGuideDisposition { Show, Hide, Close }
    internal sealed class ReferenceGuideWindowState
    {
        internal bool Exists, Visible, Minimized, Foreground;
        internal uint ProcessId;
        internal Rectangle Client;
    }

    // Photo and markers have separate native layers: changing photo opacity
    // never fades step numbers. Both layers are passive. Only the small,
    // non-activating toolbar receives clicks; it cannot send game input.
    public sealed class VisualReferenceOverlay : Form
    {
        private readonly VisualReference _reference;
        private readonly List<Step> _steps = new List<Step>();
        private readonly Size _expectedSize;
        private Bitmap _image;
        private readonly IntPtr _target;
        private readonly uint _pid;
        private readonly Timer _follow = new Timer { Interval = 100 };
        private readonly ReferenceGuideBar _bar;
        private readonly OverlayForm _markers = new OverlayForm { GuidePreview = true };
        private readonly Theme _theme;
        private Form _lifetimeOwner;
        private bool _disposed, _suspended, _shownOnce;
        private int _opacityPercent = 30, _selected;
        private bool _all = true;
        private bool _markersDirty = true;
        private Rectangle _markersClient;
        private ReferenceGuideMode _mode;
        public bool ExcludedFromCapture { get { return _excluded && _bar.Excluded && (!_markers.Visible || _markers.GuideExcludedFromCapture); } }
        private bool _excluded;
        public string StopReason { get; private set; }
        public ReferenceGuideMode Mode { get { return _mode; } }
        public bool AllSteps { get { return _all; } }
        public int SelectedStep { get { return _selected; } }
        // These requests never execute input. The owning controller closes the
        // guide and validates the selected macro/window again before acting.
        public event Action StartRequested;
        public event Action<int> EditStepsRequested;
        public event Action ChangePhotoRequested;
        internal static Func<IntPtr, bool> ExcludeForTests = null;
        internal int ExtendedStyleForTests { get { return CreateParams.ExStyle; } }
        internal bool TimerEnabledForTests { get { return _follow.Enabled; } }
        internal bool ResourcesReleasedForTests { get { return _image == null && _bar.IsDisposed && _markers.IsDisposed; } }
        internal IList<Step> StepsForTests { get { return _steps.AsReadOnly(); } }
        internal ReferenceGuideBar BarForTests { get { return _bar; } }
        internal OverlayForm MarkersForTests { get { return _markers; } }

        internal VisualReferenceOverlay(VisualReference reference, IntPtr target, uint pid, Theme theme)
            : this(reference, null, target, pid, reference == null ? Size.Empty : new Size(reference.Width, reference.Height), theme, ReferenceGuideMode.Image) { }

        internal VisualReferenceOverlay(VisualReference reference, IList<Step> steps, IntPtr target, uint pid,
                                        Size expectedClientSize, Theme theme, ReferenceGuideMode initialMode)
        {
            if (expectedClientSize.Width <= 0 || expectedClientSize.Height <= 0) throw new ArgumentException("As dimensões gravadas do jogo não estão disponíveis.");
            if (reference != null)
            {
                string why = reference.InvalidReason();
                if (why != null) throw new InvalidDataException(why);
                if (expectedClientSize != new Size(reference.Width, reference.Height)) throw new InvalidDataException("A foto e os passos pertencem a tamanhos diferentes do jogo.");
                _reference = reference.Clone();
            }
            if (steps != null)
                foreach (var step in steps)
                {
                    if (step == null) throw new InvalidDataException("O macro contém um passo indisponível.");
                    _steps.Add(step.Clone());
                }
            if (_reference == null && _steps.Count == 0) throw new InvalidDataException("Não há imagem nem passos para mostrar.");
            _expectedSize = expectedClientSize; _target = target; _pid = pid;
            _theme = theme ?? Theme.Preset("Escuro");
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; BackColor = _theme.Background;
            ClientSize = expectedClientSize;
            _bar = new ReferenceGuideBar(_theme);
            _bar.ChangeOpacity += delegate(int delta) { SetOpacity(_opacityPercent + delta); };
            _bar.ChangeMode += delegate(ReferenceGuideMode mode) { SetMode(mode); };
            _bar.ChangeSelection += delegate(int direction) { SelectStep(_selected + direction); };
            _bar.ChangeScope += delegate { SetAllSteps(!_all); };
            _bar.Finished += delegate { StopReason = "Preparação fechada."; Close(); };
            _bar.StartRequested += delegate { var h = StartRequested; if (h != null) h(); };
            _bar.EditStepsRequested += delegate { var h = EditStepsRequested; if (h != null && _steps.Count > 0) h(_selected); };
            _bar.ChangePhotoRequested += delegate { var h = ChangePhotoRequested; if (h != null) h(); };
            _follow.Tick += delegate { RefreshTarget(); };
            _mode = CanShow(initialMode) ? initialMode : _steps.Count > 0 ? ReferenceGuideMode.Steps : ReferenceGuideMode.Image;
            _image = _reference == null ? null : _reference.Decode();
            SetOpacity(_opacityPercent); SyncBar();
        }

        public static VisualReferenceOverlay ShowGuide(Form owner, VisualReference reference, IntPtr hwnd)
        { return ShowGuide(owner, reference, hwnd, Theme.Preset("Escuro")); }
        public static VisualReferenceOverlay ShowGuide(Form owner, VisualReference reference, IntPtr hwnd, Theme theme)
        {
            if (reference == null) throw new InvalidDataException("Não há referência salva.");
            return ShowGuide(owner, reference, null, hwnd, new Size(reference.Width, reference.Height), theme, ReferenceGuideMode.Image);
        }

        // The caller supplies recorded client dimensions, never the current
        // size as a way of silently adapting saved coordinates.
        public static VisualReferenceOverlay ShowGuide(Form owner, VisualReference reference, IList<Step> steps,
                                                       IntPtr hwnd, Size expectedClientSize, Theme theme, ReferenceGuideMode initialMode)
        {
            if (owner == null || owner.IsDisposed) throw new InvalidOperationException("A janela do editor foi fechada.");
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) throw new InvalidOperationException("A janela do jogo não está disponível.");
            uint pid = Native.ProcessIdOfWindow(hwnd);
            if (pid == 0) throw new InvalidOperationException("Não foi possível confirmar o aplicativo do jogo.");
            if (reference != null)
            {
                string process = Path.GetFileName(Native.ExePathOfProcess(pid));
                if (!string.Equals(process, reference.AppProcess, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Esta referência pertence a outro aplicativo. Guarde uma referência para a janela atual.");
            }
            WindowGeometrySnapshot geometry;
            if (!WindowGeometry.TryCapture(hwnd, out geometry) || geometry.ClientBounds.Size != expectedClientSize)
                throw new InvalidOperationException("Deixe a área interna do jogo em " + expectedClientSize.Width + " × " + expectedClientSize.Height + " px. O visualizador mantém as posições gravadas.");
            VisualReferenceOverlay result = null;
            try
            {
                result = new VisualReferenceOverlay(reference, steps, hwnd, pid, expectedClientSize, theme, initialMode);
                result._lifetimeOwner = owner;
                owner.FormClosed += result.OwnerClosed; owner.Disposed += result.OwnerDisposed;
                result.Owner = owner; result._markers.Owner = result; result._bar.Owner = result;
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
        public void SetActions(bool offerStart, bool offerEditSteps, bool offerChangePhoto)
        {
            if (_disposed) return;
            _bar.SetActions(offerStart, offerEditSteps && _steps.Count > 0, offerChangePhoto);
            if (_shownOnce) RefreshTarget();
        }
        internal bool CanShow(ReferenceGuideMode mode)
        {
            return mode == ReferenceGuideMode.Image ? _reference != null : mode == ReferenceGuideMode.Steps ? _steps.Count > 0 :
                mode == ReferenceGuideMode.Both && _reference != null && _steps.Count > 0;
        }
        public bool SetMode(ReferenceGuideMode mode)
        {
            if (_disposed || !CanShow(mode)) return false;
            _mode = mode; _markersDirty = true; ApplyPhotoOpacity(); SyncBar();
            if (_shownOnce) RefreshTarget();
            Invalidate(); return true;
        }
        public void SetOpacity(int percentage)
        {
            if (_disposed) return;
            _opacityPercent = Math.Max(10, Math.Min(70, percentage)); ApplyPhotoOpacity(); SyncBar();
        }
        private void ApplyPhotoOpacity() { Opacity = _mode == ReferenceGuideMode.Steps ? 0 : _opacityPercent / 100.0; }
        public void SetAllSteps(bool all)
        {
            if (_disposed) return;
            _all = all; _markersDirty = true; SyncBar(); if (_shownOnce) RefreshTarget();
        }
        public void SelectStep(int index)
        {
            if (_disposed || _steps.Count == 0) return;
            _selected = Math.Max(0, Math.Min(_steps.Count - 1, index));
            _all = false; _markersDirty = true; SyncBar(); if (_shownOnce) RefreshTarget();
        }
        internal string StepSummary
        {
            get
            {
                if (_steps.Count == 0) return "Foto do jogo · deixe a câmera e a posição iguais às dela.";
                var step = _steps[_selected]; string action = step.ActionLabel();
                if (step.IsKey) action += " · " + (string.IsNullOrWhiteSpace(step.KeyName) ? KeyNames.Name(step.KeyVk, step.KeyScan) : step.KeyName) + " · sem ponto na tela";
                else
                {
                    if (step.KindValue == StepKind.Hold) action = "Segurar botão " + (step.IsRight ? "direito" : "esquerdo");
                    else if (step.KindValue == StepKind.Swipe) action = "Arrastar com botão " + (step.IsRight ? "direito" : "esquerdo");
                    else action = "Clique " + (step.IsRight ? "direito" : "esquerdo");
                    if (step.HasFind) action += " · a busca pode mudar o ponto";
                }
                return "Passo " + (_selected + 1) + " de " + _steps.Count + " · " + action;
            }
        }
        private void SyncBar()
        { if (_bar != null) _bar.SetState(_mode, _reference != null, _steps.Count, _selected, _all, _opacityPercent, StepSummary); }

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
            var disposition = Classify(state, _pid, _expectedSize, _shownOnce && !_suspended);
            if (disposition == ReferenceGuideDisposition.Close)
            {
                StopReason = !state.Exists || state.ProcessId != _pid ? "A janela do jogo foi encerrada ou trocada." :
                    !state.Foreground || !state.Visible || state.Minimized ? "O jogo saiu da frente. A preparação foi fechada." :
                    "O tamanho da janela mudou. Prepare de novo, com ela como na gravação.";
                Close(); return;
            }
            if (_suspended || disposition == ReferenceGuideDisposition.Hide) { HideGuide(); return; }
            Place(state.Client);
            if (_mode != ReferenceGuideMode.Image && _steps.Count > 0)
            {
                if (_markersDirty || !_markers.Visible || _markersClient != state.Client)
                {
                    var surface = new RenderSurface { Pid = (int)_pid, MainHwnd = _target, Left = state.Client.Left, Top = state.Client.Top,
                        Scale = 1.0, AndroidW = _expectedSize.Width, AndroidH = _expectedSize.Height };
                    _markers.ShowSteps(surface, _steps, _all ? -1 : _selected, _selected, _theme, 0, false);
                    _markersClient = state.Client; _markersDirty = false;
                }
            }
            else _markers.HideOverlay();
            _bar.PlaceNear(state.Client, Screen.FromRectangle(state.Client).WorkingArea);
            _shownOnce = true;
        }
        private void HideGuide()
        {
            _markers.HideOverlay(); if (Visible) Hide(); if (_bar.Visible) _bar.Hide();
        }
        private void Place(Rectangle client)
        {
            // Set the managed geometry before creating/showing the HWND. That
            // first Show must not restore the form's default 300 x 300 size.
            // The native placement afterwards preserves passive/topmost order.
            bool changed = Bounds != client || !Visible;
            if (Bounds != client) Bounds = client;
            if (!IsHandleCreated) CreateHandle();
            if (!Visible) { Show(); if (!_excluded) _excluded = Exclude(Handle); }
            if (changed) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, client.X, client.Y, client.Width, client.Height, Native.SWP_NOACTIVATE);
        }
        internal static bool Exclude(IntPtr handle) { return ExcludeForTests != null ? ExcludeForTests(handle) : Native.TryExcludeFromCapture(handle); }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        { get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST; return cp; } }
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
            if (_image == null || _mode == ReferenceGuideMode.Steps) return;
            // A full frame, at its recorded client size. Auxiliary points from
            // the old photo editor are not macro clicks and stay out of this
            // preparation view; only the real steps get numbered markers.
            e.Graphics.DrawImageUnscaled(_image, 0, 0);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true; _follow.Stop(); _follow.Dispose();
                if (_lifetimeOwner != null) { _lifetimeOwner.FormClosed -= OwnerClosed; _lifetimeOwner.Disposed -= OwnerDisposed; _lifetimeOwner = null; }
                if (_bar != null) _bar.Dispose(); _markers.Dispose();
                if (_image != null) { _image.Dispose(); _image = null; }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ReferenceGuideBar : Form
    {
        private readonly Theme _theme;
        private readonly TextLabel _label = new TextLabel { Font = Fonts.SmallBold, TextAlign = ContentAlignment.MiddleLeft };
        private readonly TextLabel _summary = new TextLabel { Font = Fonts.Small, Ellipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        // 3.6: the Controle's own words for the same choice: Foto, Passos, Ambos.
        private readonly IconButton _image = new IconButton { Caption = "Foto", Role = ButtonRole.Neutral };
        private readonly IconButton _steps = new IconButton { Caption = "Passos", Role = ButtonRole.Neutral };
        private readonly IconButton _both = new IconButton { Caption = "Ambos", Role = ButtonRole.Neutral };
        private readonly IconButton _less = new IconButton { Icon = Icons.Minus, Role = ButtonRole.Neutral };
        private readonly IconButton _more = new IconButton { Icon = Icons.Plus, Role = ButtonRole.Neutral };
        private readonly IconButton _previous = new IconButton { Caption = "‹", Role = ButtonRole.Neutral };
        private readonly IconButton _next = new IconButton { Caption = "›", Role = ButtonRole.Neutral };
        private readonly IconButton _scope = new IconButton { Caption = "Só este", Role = ButtonRole.Neutral };
        private readonly IconButton _close = new IconButton { Icon = Icons.Close, Caption = "Fechar", Role = ButtonRole.Neutral };
        private readonly IconButton _start = new IconButton { Icon = Icons.Play, Caption = "Iniciar macro", Role = ButtonRole.Accent };
        private readonly IconButton _edit = new IconButton { Icon = Icons.Pencil, Caption = "Editar passos", Role = ButtonRole.Neutral };
        private readonly IconButton _photo = new IconButton { Icon = Icons.Image, Caption = "Trocar foto", Role = ButtonRole.Neutral };
        private bool _offerStart, _offerEdit, _offerPhoto;
        internal event Action<int> ChangeOpacity, ChangeSelection;
        internal event Action<ReferenceGuideMode> ChangeMode;
        internal event Action ChangeScope, Finished;
        internal event Action StartRequested, EditStepsRequested, ChangePhotoRequested;
        internal bool Excluded { get; private set; }
        internal string SummaryForTests { get { return _summary.Text; } }
        internal ReferenceGuideBar(Theme theme)
        {
            _theme = theme; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true; BackColor = theme.Surface;
            foreach (Control c in new Control[] { _label, _summary, _image, _steps, _both, _less, _more, _previous, _next, _scope, _close, _start, _edit, _photo })
            { Controls.Add(c); var t = c as ThemedControl; if (t != null) t.ApplyTheme(theme); }
            foreach (var b in new[] { _image, _steps, _both, _less, _more, _previous, _next, _scope, _close, _start, _edit, _photo })
            { b.CaptionFont = Fonts.Control; b.AccessibleName = b.Caption; b.FocusOnMouseDown = false; b.TabStop = false; }
            _less.AccessibleName = "Diminuir a opacidade da foto"; _more.AccessibleName = "Aumentar a opacidade da foto";
            _previous.AccessibleName = "Mostrar passo anterior"; _next.AccessibleName = "Mostrar próximo passo";
            _close.AccessibleName = "Fechar visualizador e voltar ao aplicativo";
            _less.Click += delegate { var h = ChangeOpacity; if (h != null) h(-10); };
            _more.Click += delegate { var h = ChangeOpacity; if (h != null) h(10); };
            _previous.Click += delegate { var h = ChangeSelection; if (h != null) h(-1); };
            _next.Click += delegate { var h = ChangeSelection; if (h != null) h(1); };
            _image.Click += delegate { Choose(ReferenceGuideMode.Image); };
            _steps.Click += delegate { Choose(ReferenceGuideMode.Steps); };
            _both.Click += delegate { Choose(ReferenceGuideMode.Both); };
            _scope.Click += delegate { var h = ChangeScope; if (h != null) h(); };
            _close.Click += delegate { var h = Finished; if (h != null) h(); };
            _start.Click += delegate { var h = StartRequested; if (_offerStart && h != null) h(); };
            _edit.Click += delegate { var h = EditStepsRequested; if (_offerEdit && h != null) h(); };
            _photo.Click += delegate { var h = ChangePhotoRequested; if (_offerPhoto && h != null) h(); };
            SetActions(false, false, false);
        }
        private void Choose(ReferenceGuideMode mode) { var h = ChangeMode; if (h != null) h(mode); }
        internal void SetActions(bool offerStart, bool offerEdit, bool offerPhoto)
        {
            _offerStart = offerStart; _offerEdit = offerEdit; _offerPhoto = offerPhoto;
            _start.Visible = _start.Enabled = offerStart;
            _edit.Visible = _edit.Enabled = offerEdit;
            _photo.Visible = _photo.Enabled = offerPhoto;
            _close.Caption = offerStart ? "Cancelar" : "Fechar";
            _close.AccessibleName = offerStart ? "Cancelar preparação sem rodar o macro" : "Fechar visualizador";
            foreach (var button in new[] { _start, _edit, _photo })
                if (!ActionOffered(button)) button.Bounds = Rectangle.Empty;
        }
        private bool ActionOffered(IconButton button)
        { return ReferenceEquals(button, _start) ? _offerStart : ReferenceEquals(button, _edit) ? _offerEdit : _offerPhoto; }
        internal void SetState(ReferenceGuideMode mode, bool image, int count, int selected, bool all, int opacity, string summary)
        {
            _image.Enabled = image; _steps.Enabled = count > 0; _both.Enabled = image && count > 0;
            _image.Role = mode == ReferenceGuideMode.Image ? ButtonRole.Accent : ButtonRole.Neutral;
            _steps.Role = mode == ReferenceGuideMode.Steps ? ButtonRole.Accent : ButtonRole.Neutral;
            _both.Role = mode == ReferenceGuideMode.Both ? ButtonRole.Accent : ButtonRole.Neutral;
            bool picture = image && mode != ReferenceGuideMode.Steps;
            _label.Text = image ? "Opacidade da foto: " + opacity + "%" : "Sem foto salva";
            _photo.Caption = image ? "Trocar foto" : "Guardar foto"; _photo.AccessibleName = _photo.Caption;
            _less.Enabled = picture && opacity > 10; _more.Enabled = picture && opacity < 70;
            _scope.Caption = all ? "Só este passo" : "Todos os passos"; _scope.AccessibleName = all ? "Mostrar só o passo selecionado" : "Mostrar todos os passos";
            _scope.Enabled = count > 0 && mode != ReferenceGuideMode.Image;
            _previous.Enabled = selected > 0 && mode != ReferenceGuideMode.Image;
            _next.Enabled = selected + 1 < count && mode != ReferenceGuideMode.Image;
            _summary.Text = summary; _summary.AccessibleName = summary;
        }
        internal void SetPercentage(int value) { _label.Text = "Opacidade da foto: " + value + "%"; _less.Enabled = value > 10; _more.Enabled = value < 70; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        { get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST; return cp; } }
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
        internal void LayoutForGuide(int availableWidth, float dpi)
        {
            dpi = Math.Max(1f, dpi); Func<int, int> px = delegate(int n) { return (int)Math.Round(n * dpi); };
            int gap = px(6), bh = px(30), w = Math.Min(availableWidth, px(620)); bool narrow = w < px(580);
            bool actions = _offerStart || _offerEdit || _offerPhoto;
            int rows = (narrow ? 4 : 3) + (actions ? 1 : 0);
            int h = rows * bh + (rows + 1) * gap;
            Size = new Size(Math.Max(1, w), h);
            int x = gap, y = gap, closeWidth = px(96), modeWidth = Math.Max(1, Math.Min(px(86), (w - closeWidth - 6 * gap) / 3));
            foreach (var b in new[] { _image, _steps, _both }) { b.Bounds = new Rectangle(x, y, modeWidth, bh); x += modeWidth + gap; }
            _close.Bounds = new Rectangle(w - gap - closeWidth, y, closeWidth, bh);
            y += bh + gap;
            int button = px(30), opacityWidth = Math.Max(1, Math.Min(px(210), w - 2 * button - 4 * gap));
            _less.Bounds = new Rectangle(gap, y, button, bh); _label.Bounds = new Rectangle(_less.Right + gap, y, opacityWidth, bh);
            _more.Bounds = new Rectangle(_label.Right + gap, y, button, bh);
            x = narrow ? gap : _more.Right + px(18); if (narrow) y += bh + gap;
            _previous.Bounds = new Rectangle(x, y, button, bh); x += button + gap;
            _scope.Bounds = new Rectangle(x, y, px(144), bh); x += px(144) + gap;
            _next.Bounds = new Rectangle(x, y, button, bh); y += bh + gap;
            _summary.Bounds = new Rectangle(gap * 2, y, Math.Max(1, w - gap * 4), bh);
            y += bh + gap;
            if (actions)
            {
                int count = (_offerStart ? 1 : 0) + (_offerEdit ? 1 : 0) + (_offerPhoto ? 1 : 0);
                int actionWidth = Math.Max(1, (w - (count + 1) * gap) / count);
                x = gap;
                foreach (var action in new[] { _edit, _photo, _start })
                {
                    if (!ActionOffered(action)) { action.Bounds = Rectangle.Empty; continue; }
                    action.Bounds = new Rectangle(x, y, actionWidth, bh); x += actionWidth + gap;
                }
            }
            else foreach (var action in new[] { _start, _edit, _photo }) action.Bounds = Rectangle.Empty;
        }
        internal void PlaceNear(Rectangle client, Rectangle work)
        {
            LayoutForGuide(work.Width, Math.Max(1f, Native.DpiForRect(client) / 96f)); var r = Placement(client, work, Size);
            Bounds = r;
            if (!IsHandleCreated) CreateHandle();
            if (!Visible) { Show(); if (!Excluded) Excluded = VisualReferenceOverlay.Exclude(Handle); }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.X, r.Y, r.Width, r.Height, Native.SWP_NOACTIVATE);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); using (var p = new Pen(_theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
