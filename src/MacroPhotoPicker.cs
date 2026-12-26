using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // A photo chooser, not another reaction editor. Only the accepted image
    // leaves this window; navigating or cancelling never changes the macro.
    internal sealed class MacroPhotoPicker : ChromeForm
    {
        private readonly Macro _macro;
        private readonly RoundRecording _recording;
        private readonly TextLabel _title = new TextLabel { Text = "Escolher foto da gravação", Font = Fonts.Heading, Ellipsis = true };
        private readonly TextLabel _notice = new TextLabel {
            Text = "Escolha a vista que ajuda a preparar o início do macro. Uma foto depois de andar ou girar a câmera pode mostrar outra etapa; escolher a foto não muda os passos nem o ponto de início.",
            Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly ReferencePicture _picture = new ReferencePicture { ReadOnly = true };
        private readonly MacroPhotoStrip _strip;
        private readonly Slider _timeline = new Slider { Minimum = 0, Value = 0 };
        private readonly TextLabel _position = new TextLabel { Font = Fonts.SmallBold, Ellipsis = true, TextAlign = ContentAlignment.MiddleCenter };
        private readonly TextLabel _status = new TextLabel { Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly IconButton _previous = new IconButton { Caption = "‹ Anterior", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _next = new IconButton { Caption = "Próxima ›", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _cancel = new IconButton { Caption = "Cancelar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _use = new IconButton { Icon = Icons.Image, Caption = "Usar esta foto", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private bool _ready, _layout, _syncing, _accepted;
        private int _selected = -1;
        private VisualReference _current;

        public VisualReference Result { get; private set; }

        internal MacroPhotoPicker(Theme theme, Settings settings, Macro macro, RoundRecording recording)
        {
            _macro = macro == null ? null : macro.Clone(); _recording = recording;
            _strip = new MacroPhotoStrip(LoadReference, TimeAt);
            Text = "Escolher foto da gravação";
            Bar.Title = "MacroTouch"; Bar.Subtitle = "Foto da gravação"; Bar.ShowAppDot = true;
            Frosted = true; SmokesOwner = true; AllowMinimize = false; ShowInTaskbar = false;
            _picture.AccessibleName = "Foto inteira selecionada na gravação";
            _timeline.AccessibleName = "Momento da gravação";
            _position.AccessibleName = "Foto e momento selecionados";
            _strip.AccessibleName = "Miniaturas da gravação";
            foreach (var b in new[] { _previous, _next, _cancel, _use }) b.AccessibleName = b.Caption;
            _previous.AccessibleName = "Foto anterior"; _next.AccessibleName = "Próxima foto";
            foreach (Control c in new Control[] { _title, _notice, _picture, _strip, _timeline, _position, _status, _previous, _next, _cancel, _use }) Controls.Add(c);
            _timeline.Maximum = Math.Max(0, Count - 1);
            _timeline.ValueChanged += delegate { if (!_syncing) SelectFrame(_timeline.Value); };
            _previous.Click += delegate { SelectFrame(_selected - 1); };
            _next.Click += delegate { SelectFrame(_selected + 1); };
            _strip.Selected += delegate(int index) { SelectFrame(index); };
            _cancel.Click += delegate { Close(); };
            _use.Click += delegate { UseSelected(); };
            ApplyChrome(theme ?? Theme.Preset("Escuro"), settings);
            _ready = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Px(900), Math.Max(1, area.Width - Px(32))), Math.Min(Px(710), Math.Max(1, area.Height - Px(32))));
            MinimumSize = new Size(Math.Min(Px(590), ClientSize.Width), Math.Min(Px(520), ClientSize.Height));
            StartPosition = FormStartPosition.CenterParent; DialogPlacement.Track(this);
            SelectFrame(0);
        }

        private int Px(int value) { return LogicalToDeviceUnits(value); }
        private int Count { get { return _recording == null || _recording.Shots == null ? 0 : _recording.Shots.Count; } }
        private int TimeAt(int index) { return index >= 0 && index < Count ? _recording.Shots[index].T : 0; }
        internal static string TimeLabel(int atMs)
        {
            atMs = Math.Max(0, atMs);
            return (atMs / 60000).ToString("00") + ":" + (atMs / 1000 % 60).ToString("00");
        }
        private VisualReference LoadReference(int index)
        { return MacroFrameRecording.CreateReference(_macro, _recording, index); }

        internal void SelectFrame(int index)
        {
            _current = null;
            if (Count == 0)
            {
                _selected = -1; _picture.ReplaceImage(null, null);
                _position.Text = "Nenhuma foto disponível";
                _position.AccessibleName = _position.Text;
                _status.Text = "Não há imagens desta gravação neste PC. Você pode cancelar e usar Capturar foto atual.";
                _previous.Enabled = _next.Enabled = _timeline.Enabled = _use.Enabled = false;
                _strip.SetRange(0, -1); return;
            }
            _selected = Math.Max(0, Math.Min(Count - 1, index));
            _position.Text = "Foto " + (_selected + 1) + " de " + Count + " · " + TimeLabel(TimeAt(_selected));
            _position.AccessibleName = _position.Text;
            _timeline.AccessibleName = "Momento da gravação · " + TimeLabel(TimeAt(_selected));
            _previous.Enabled = _selected > 0; _next.Enabled = _selected + 1 < Count; _timeline.Enabled = Count > 1;
            _syncing = true; try { _timeline.Value = _selected; } finally { _syncing = false; }
            Bitmap bitmap = null;
            try
            {
                var reference = LoadReference(_selected);
                if (reference == null) throw new InvalidOperationException("Esta foto não está disponível.");
                bitmap = reference.Decode();
                _current = reference;
                _picture.ReplaceImage(bitmap, reference); bitmap = null;
                _status.Text = reference.Width + " × " + reference.Height + " px · a foto inteira será copiada para o macro ao salvar.";
            }
            catch (Exception ex)
            {
                _picture.ReplaceImage(null, null);
                _status.Text = "Não foi possível abrir esta foto: " + ex.Message + " Escolha outra ou cancele.";
            }
            finally { if (bitmap != null) bitmap.Dispose(); }
            _use.Enabled = _current != null;
            _strip.SetRange(Count, _selected);
        }

        internal bool UseSelected()
        {
            if (_selected < 0 || _current == null) return false;
            try
            {
                // Reopen at acceptance: cleanup or an outside change may have
                // removed/replaced a file since the preview was displayed.
                var selected = LoadReference(_selected);
                if (selected == null) throw new InvalidOperationException("A foto não está mais disponível.");
                if (!VisualReferenceForm.Equivalent(_current, selected))
                    throw new InvalidOperationException("A foto mudou desde a prévia. Selecione-a novamente para conferir.");
                Result = selected.Clone(); _accepted = true;
                DialogResult = DialogResult.OK; Close(); return true;
            }
            catch (Exception ex)
            {
                Result = null; _current = null; _use.Enabled = false;
                _status.Text = "Não foi possível usar esta foto: " + ex.Message + " A referência anterior foi preservada.";
                return false;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_accepted) { Result = null; DialogResult = DialogResult.Cancel; }
            base.OnFormClosing(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_ready || _layout) return;
            _layout = true;
            try
            {
                int pad = Px(18), gap = Px(8), w = Math.Max(1, ClientSize.Width - 2 * pad), bh = Px(32);
                bool shortWindow = ClientSize.Height < Px(500);
                bool compactHeader = ClientSize.Height < Px(360);
                bool showThumbnails = ClientSize.Height >= Px(420);
                int y = Bar.Bottom + Px(12);
                _title.Visible = !compactHeader;
                if (compactHeader) _title.Bounds = Rectangle.Empty;
                else { _title.Bounds = new Rectangle(pad, y, w, Px(28)); y += Px(34); }
                _notice.Text = shortWindow
                    ? "A foto não muda o início do macro. Escolha a vista anterior aos primeiros passos."
                    : "Escolha a vista que ajuda a preparar o início do macro. Uma foto depois de andar ou girar a câmera pode mostrar outra etapa; escolher a foto não muda os passos nem o ponto de início.";
                int nh = Draw.MeasureWrappedHeight(_notice.Text, _notice.Font, w) + Px(3);
                _notice.Bounds = new Rectangle(pad, y, w, nh); y += nh + gap;
                int foot = ClientSize.Height - pad - bh;
                _use.Bounds = new Rectangle(ClientSize.Width - pad - Px(148), foot, Px(148), bh);
                _cancel.Bounds = new Rectangle(_use.Left - gap - Px(112), foot, Px(112), bh);
                int statusHeight = Px(shortWindow ? 28 : 44);
                _status.Bounds = new Rectangle(pad, foot - statusHeight - gap, w, statusHeight);
                int navY = _status.Top - bh - gap;
                _previous.Bounds = new Rectangle(pad, navY, Px(112), bh);
                _next.Bounds = new Rectangle(ClientSize.Width - pad - Px(112), navY, Px(112), bh);
                _position.Bounds = new Rectangle(_previous.Right + gap, navY, Math.Max(1, _next.Left - _previous.Right - 2 * gap), bh);
                _timeline.Bounds = new Rectangle(pad, navY - Px(22) - gap, w, Px(22));
                int stripH = Px(84);
                _strip.Visible = showThumbnails;
                _strip.Bounds = showThumbnails ? new Rectangle(pad, _timeline.Top - stripH - gap, w, stripH) : Rectangle.Empty;
                int pictureBottom = (showThumbnails ? _strip.Top : _timeline.Top) - gap;
                _picture.Bounds = new Rectangle(pad, y, w, Math.Max(1, pictureBottom - y));
            }
            finally { _layout = false; }
        }

        internal int SelectedForTests { get { return _selected; } }
        internal bool CanUseForTests { get { return _use.Enabled; } }
        internal ReferencePicture PictureForTests { get { return _picture; } }
    }

    // At most five decoded thumbnails are retained. This is independent of
    // the number or duration of the recording's frames.
    internal sealed class MacroPhotoStrip : ThemedControl
    {
        private readonly Func<int, VisualReference> _load;
        private readonly Func<int, int> _time;
        private readonly Dictionary<int, Bitmap> _thumbs = new Dictionary<int, Bitmap>();
        private int _count, _selected = -1, _first = -1, _last = -1;
        internal event Action<int> Selected;
        internal MacroPhotoStrip(Func<int, VisualReference> load, Func<int, int> time)
        { _load = load; _time = time; Cursor = Cursors.Hand; TabStop = true; }

        private int VisibleCount { get { return Math.Max(1, Math.Min(5, Width / Math.Max(1, Dp.Of(this, 105)))); } }
        internal void SetRange(int count, int selected)
        {
            _count = Math.Max(0, count); _selected = selected;
            int number = Math.Min(_count, VisibleCount);
            int first = Math.Max(0, Math.Min(Math.Max(0, _count - number), selected - number / 2));
            int last = first + number - 1;
            if (first != _first || last != _last)
            {
                ClearThumbs(); _first = first; _last = last;
                for (int i = first; i <= last; i++)
                {
                    try
                    {
                        var reference = _load(i);
                        if (reference == null) continue;
                        using (var photo = reference.Decode())
                        {
                            var thumb = new Bitmap(160, 90);
                            using (var g = Graphics.FromImage(thumb))
                            {
                                g.Clear(T.Surface);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.DrawImage(photo, ReferencePicture.Fit(photo.Size, new Rectangle(0, 0, thumb.Width, thumb.Height)));
                            }
                            _thumbs.Add(i, thumb);
                        }
                    }
                    catch { }
                }
            }
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); SetRange(_count, _selected); }
        private Rectangle Cell(int index)
        {
            int number = Math.Max(1, _last - _first + 1), gap = Dp.Of(this, 6), width = Math.Max(1, (Width - gap * (number - 1)) / number);
            return new Rectangle((index - _first) * (width + gap), 0, width, Height);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            for (int i = _first; i <= _last && i >= 0; i++)
                if (Cell(i).Contains(e.Location)) { var h = Selected; if (h != null) h(i); return; }
        }
        protected override bool IsInputKey(Keys keyData)
        { return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int next = e.KeyCode == Keys.Left ? _selected - 1 : e.KeyCode == Keys.Right ? _selected + 1 : -1;
            if (next >= 0 && next < _count) { var h = Selected; if (h != null) h(next); e.Handled = true; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            for (int i = _first; i <= _last && i >= 0; i++)
            {
                var cell = Cell(i); int labelH = Dp.Of(this, 19);
                Draw.FillRounded(g, cell, 6, T.Surface);
                Bitmap thumb;
                if (_thumbs.TryGetValue(i, out thumb))
                {
                    var photoArea = Rectangle.Inflate(new Rectangle(cell.Left, cell.Top, cell.Width, Math.Max(1, cell.Height - labelH)), -3, -3);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(thumb, ReferencePicture.Fit(thumb.Size, photoArea));
                }
                Draw.Text(g, MacroPhotoPicker.TimeLabel(_time(i)), Fonts.Small, T.TextSecondary,
                    new Rectangle(cell.Left, cell.Bottom - labelH, cell.Width, labelH), ContentAlignment.MiddleCenter);
                Draw.StrokeRounded(g, new Rectangle(cell.X, cell.Y, cell.Width - 1, cell.Height - 1), 6,
                    i == _selected ? T.Accent : T.Border, i == _selected ? 2f : 1f);
            }
        }
        private void ClearThumbs() { foreach (var thumb in _thumbs.Values) thumb.Dispose(); _thumbs.Clear(); }
        protected override void Dispose(bool disposing) { if (disposing) ClearThumbs(); base.Dispose(disposing); }
        internal int CachedForTests { get { return _thumbs.Count; } }
    }
}
