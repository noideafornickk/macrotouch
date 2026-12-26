using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // An advisory document editor. Its working copy and bitmaps are private;
    // Cancel never modifies a macro or a shared flow occurrence.
    public sealed class VisualReferenceForm : ChromeForm
    {
        private readonly Func<VisualReference> _capture;
        private readonly Action<VisualReference> _showGuide;
        private readonly VisualReference _initial;
        private VisualReference _working;
        private readonly TextLabel _title = new TextLabel { Font = Fonts.Heading, Ellipsis = true };
        private readonly TextLabel _notice = new TextLabel { Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _help = new TextLabel { Font = Fonts.Small, Muted = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _status = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly ScrollHost _body = new ScrollHost();
        private readonly ReferencePicture _picture = new ReferencePicture();
        private readonly Card _pointCard = new Card();
        private readonly Dropdown _points = new Dropdown();
        private readonly TextField _name = new TextField { MaxLength = VisualReference.MaxNameLength, Placeholder = "Nome do ponto" };
        private readonly TextLabel _pointLabel = new TextLabel { Text = "PONTOS DE REFERÊNCIA", Font = Fonts.Eyebrow, Muted = true };
        private readonly TextLabel _xLabel = new TextLabel { Text = "X", Font = Fonts.Small, Muted = true };
        private readonly TextLabel _yLabel = new TextLabel { Text = "Y", Font = Fonts.Small, Muted = true };
        private readonly Stepper _x = new Stepper { Minimum = 0 }, _y = new Stepper { Minimum = 0 };
        private readonly IconButton _add = new IconButton { Icon = Icons.Plus, Caption = "Novo ponto", Role = ButtonRole.Neutral };
        private readonly IconButton _removePoint = new IconButton { Icon = Icons.Trash, Caption = "Remover ponto", Role = ButtonRole.DangerOutline };
        private readonly IconButton _captureButton = new IconButton { Icon = Icons.Image, Caption = "Guardar referência", Role = ButtonRole.Accent };
        private readonly IconButton _chooseRecording = new IconButton { Icon = Icons.Image, Caption = "Escolher na gravação", Role = ButtonRole.Accent };
        private readonly TextLabel _recordingNote = new TextLabel { Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly IconButton _guide = new IconButton { Icon = Icons.Eye, Caption = "Ver no jogo", Role = ButtonRole.Neutral };
        private readonly IconButton _compare = new IconButton { Icon = Icons.Image, Caption = "Comparar com o jogo", Role = ButtonRole.Neutral };
        private readonly IconButton _remove = new IconButton { Icon = Icons.Trash, Caption = "Remover referência", Role = ButtonRole.DangerOutline };
        private readonly IconButton _cancel = new IconButton { Caption = "Cancelar", Role = ButtonRole.Neutral };
        private readonly IconButton _save = new IconButton { Caption = "Salvar", Role = ButtonRole.Accent };
        private bool _ready, _layout, _updating, _accepted, _discardConfirmed;
        private Action<VisualReference> _compareRequested;
        private Func<VisualReference> _chooseFromRecording;
        private readonly List<Step> _guideSteps = new List<Step>();
        private bool _simplePhotoMode;
        // The Control's optional photo manager is deliberately separate from
        // the passive game guide. Flow occurrences retain their existing editor.
        public bool SimplePhotoMode
        {
            get { return _simplePhotoMode; }
            set
            {
                if (_simplePhotoMode == value) return;
                _simplePhotoMode = value;
                Text = value ? "Foto do macro" : "Enquadramento";
                Bar.Subtitle = Text;
                _notice.Text = value
                    ? "Escolha uma foto da gravação para lembrar o enquadramento. Você também pode capturar a tela atual; a troca só é guardada ao salvar."
                    : "Veja a imagem, os passos ou ambos sobre o jogo para preparar a câmera manualmente. O visualizador deixa o mouse passar e não executa o macro.";
                _picture.ReadOnly = value;
                _picture.AccessibleName = value ? "Foto inteira do macro" : "Foto de referência e pontos nomeados";
                RefreshAvailability(); PerformLayout();
            }
        }
        public bool ShowGuideOnOpen { get; set; }
        public Func<VisualReference> ChooseFromRecording
        {
            get { return _chooseFromRecording; }
            set { _chooseFromRecording = value; RefreshAvailability(); PerformLayout(); }
        }
        public IList<Step> GuideSteps
        {
            get { return _guideSteps.AsReadOnly(); }
            set
            {
                _guideSteps.Clear();
                if (value != null) foreach (var step in value) if (step != null) _guideSteps.Add(step.Clone());
                RefreshAvailability();
            }
        }

        public VisualReference Result { get; private set; }
        public bool Changed { get; private set; }
        public Action<VisualReference> CompareRequested
        {
            get { return _compareRequested; }
            set { _compareRequested = value; RefreshAvailability(); }
        }

        public VisualReferenceForm(VisualReference initial, Func<VisualReference> capture,
                                   Action<VisualReference> showGuide, string contextLabel)
            : this(Theme.Preset("Escuro"), null, initial, capture, showGuide, contextLabel) { }

        public VisualReferenceForm(Theme theme, Settings settings, VisualReference initial,
                                   Func<VisualReference> capture, Action<VisualReference> showGuide, string contextLabel)
        {
            _initial = initial == null ? null : initial.Clone();
            _capture = capture; _showGuide = showGuide;
            Text = "Enquadramento";
            Bar.Title = "MacroTouch"; Bar.Subtitle = "Enquadramento"; Bar.ShowAppDot = true;
            Frosted = true; SmokesOwner = true; AllowMinimize = false;
            ShowInTaskbar = false; KeyPreview = true;
            _title.Text = string.IsNullOrWhiteSpace(contextLabel) ? "Referência visual" : contextLabel;
            _notice.Text = "Veja a imagem, os passos ou ambos sobre o jogo para preparar a câmera manualmente. O visualizador deixa o mouse passar e não executa o macro.";
            _help.Text = "Clique na foto para marcar um ponto; clique em um marcador para selecioná-lo. Os pontos são lembretes visuais e não alteram os cliques do macro.";
            foreach (Control c in new Control[] { _title, _notice, _body, _status, _cancel, _save }) Controls.Add(c);
            foreach (Control c in new Control[] { _chooseRecording, _recordingNote, _captureButton, _guide, _compare, _remove, _picture, _help, _pointCard }) _body.Content.Controls.Add(c);
            foreach (Control c in new Control[] { _pointLabel, _points, _name, _xLabel, _x, _yLabel, _y, _add, _removePoint }) _pointCard.Controls.Add(c);
            foreach (var b in new[] { _chooseRecording, _captureButton, _guide, _compare, _remove, _add, _removePoint, _cancel, _save })
            {
                b.CaptionFont = Fonts.Control;
                b.AccessibleName = b.Caption;
            }
            _picture.AccessibleName = "Foto de referência e pontos nomeados";
            _points.AccessibleName = "Selecionar ponto da referência";
            _name.AccessibleName = "Nome do ponto selecionado";
            _x.AccessibleName = "Posição horizontal do ponto em pixels";
            _y.AccessibleName = "Posição vertical do ponto em pixels";
            _captureButton.Click += delegate { CaptureReference(); };
            _chooseRecording.Click += delegate { ChooseRecordingReference(); };
            _guide.Click += delegate { ShowGuideForCurrent(); };
            _compare.Click += delegate { InvokeReferenceAction(_compareRequested); };
            _remove.Click += delegate { if (ConfirmRemove()) ReplaceReference(null); };
            _add.Click += delegate { if (_working != null) AddPoint(new Point(_working.Width / 2, _working.Height / 2)); };
            _removePoint.Click += delegate { RemoveSelectedPoint(); };
            _points.SelectedIndexChanged += delegate { if (!_updating) ShowSelectedPoint(); };
            _name.TextChanged += delegate { RenameSelectedPoint(_name.Text); };
            _x.ValueChanged += delegate { MoveSelectedPoint(); };
            _y.ValueChanged += delegate { MoveSelectedPoint(); };
            _picture.Picked += delegate(Point at, int selected) { if (selected >= 0) SelectPoint(selected); else AddPoint(at); };
            _cancel.Click += delegate { Close(); };
            _save.Click += delegate { SaveReference(); };
            ApplyChrome(theme ?? Theme.Preset("Escuro"), settings);
            _ready = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Px(880), Math.Max(1, area.Width - Px(32))), Math.Min(Px(720), Math.Max(1, area.Height - Px(32))));
            MinimumSize = new Size(Math.Min(Px(580), ClientSize.Width), Math.Min(Px(460), ClientSize.Height));
            StartPosition = FormStartPosition.CenterParent; DialogPlacement.Track(this);
            ReplaceReference(initial);
            Shown += delegate
            {
                RefreshAvailability(); PerformLayout();
                if (!SimplePhotoMode && ShowGuideOnOpen && _guide.Enabled)
                    BeginInvoke((Action)delegate { if (!IsDisposed) ShowGuideForCurrent(); });
            };
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }
        private void Say(string text) { _status.Text = text ?? ""; }

        private void CaptureReference()
        {
            if (_capture == null) return;
            try
            {
                var fresh = _capture();
                if (fresh == null) return;
                string why = fresh.InvalidReason();
                if (why != null) { Say(why); return; }
                ReplaceReference(fresh);
                Say(SimplePhotoMode ? "Foto capturada. Salve para usar esta imagem; Cancelar preserva a anterior."
                    : "Referência capturada. Salve para manter esta imagem; Cancelar preserva a anterior.");
            }
            catch (Exception ex) { Say("Não foi possível capturar: " + ex.Message); }
        }

        private void ChooseRecordingReference()
        {
            if (!SimplePhotoMode || _chooseFromRecording == null) return;
            try
            {
                var selected = _chooseFromRecording();
                if (selected == null) return;
                string why = selected.InvalidReason();
                if (why != null) { Say("Não foi possível usar a foto: " + why); return; }
                ReplaceReference(selected);
                Say("Foto escolhida · " + selected.Label + ". Salve para usá-la; Cancelar preserva a anterior.");
            }
            catch (Exception ex) { Say("Não foi possível escolher a foto: " + ex.Message); }
        }

        private void InvokeReferenceAction(Action<VisualReference> action)
        {
            if (SimplePhotoMode) return;
            if (_working == null || action == null) return;
            string why = _working.InvalidReason();
            if (why != null) { Say(why); return; }
            try { action(_working.Clone()); }
            catch (Exception ex) { Say(ex.Message); }
        }

        internal void ShowGuideForCurrent()
        {
            if (SimplePhotoMode || _showGuide == null) return;
            var reference = _working != null && _working.InvalidReason() == null ? _working.Clone() : null;
            if (reference == null && _guideSteps.Count == 0) { Say("Guarde uma foto ou escolha um macro com passos para visualizar."); return; }
            try { _showGuide(reference); }
            catch (Exception ex) { Say("Não foi possível abrir o visualizador: " + ex.Message); }
        }

        internal void ReplaceReference(VisualReference value)
        {
            var copy = value == null ? null : value.Clone();
            Bitmap image = null;
            string why = copy == null ? null : copy.InvalidReason();
            if (copy != null && why == null)
            {
                try { image = copy.Decode(); }
                catch (Exception ex) { why = "Não foi possível abrir a referência: " + ex.Message; }
            }
            _working = copy;
            _picture.ReplaceImage(image, copy);
            Say(why ?? (copy == null ? "Guarde uma foto do jogo no enquadramento desejado." : copy.Width + " × " + copy.Height + " px · use a mesma posição do personagem e o mesmo zoom."));
            RefreshPoints(0); RefreshAvailability(); PerformLayout();
        }

        private void RefreshAvailability()
        {
            bool valid = _working != null && _working.InvalidReason() == null;
            _chooseRecording.Visible = _recordingNote.Visible = SimplePhotoMode;
            _chooseRecording.Enabled = SimplePhotoMode && _chooseFromRecording != null;
            _recordingNote.Text = _chooseFromRecording == null
                ? "Não há imagens desta gravação neste PC. Nas novas gravações, ative Guardar imagens ao gravar em Janela."
                : "A gravação fica neste PC. A foto escolhida será guardada no próprio macro ao salvar.";
            _guide.Visible = _compare.Visible = _help.Visible = _pointCard.Visible = !SimplePhotoMode;
            _captureButton.Caption = SimplePhotoMode ? "Capturar foto atual" : _working == null ? "Guardar referência" : "Substituir referência";
            _captureButton.Role = SimplePhotoMode ? ButtonRole.Neutral : ButtonRole.Accent;
            _captureButton.AccessibleName = _captureButton.Caption;
            _remove.Caption = SimplePhotoMode ? "Remover foto" : "Remover referência";
            _remove.AccessibleName = _remove.Caption;
            _captureButton.Enabled = _capture != null;
            _guide.Enabled = !SimplePhotoMode && (valid || _guideSteps.Count > 0) && _showGuide != null;
            _compare.Enabled = !SimplePhotoMode && valid && _compareRequested != null;
            _remove.Enabled = _working != null;
            _add.Enabled = valid && _working.Points.Count < VisualReference.MaxPoints;
            _save.Enabled = _working == null || valid;
        }

        internal void AddPoint(Point location)
        {
            if (SimplePhotoMode) return;
            if (_working == null || _working.InvalidReason() != null) return;
            if (_working.Points.Count >= VisualReference.MaxPoints) { Say("Esta referência já tem 32 pontos. Remova um antes de adicionar outro."); return; }
            if (location.X < 0 || location.Y < 0 || location.X >= _working.Width || location.Y >= _working.Height) return;
            _working.Points.Add(new VisualReferencePoint { Id = Guid.NewGuid().ToString("N"), Name = "Ponto " + (_working.Points.Count + 1), X = location.X, Y = location.Y });
            RefreshPoints(_working.Points.Count - 1); RefreshAvailability();
        }

        internal void SelectPoint(int index)
        {
            if (_working == null || index < 0 || index >= _working.Points.Count) return;
            _points.SelectedIndex = index; ShowSelectedPoint();
        }

        private void RefreshPoints(int selected)
        {
            _updating = true;
            var labels = new List<string>();
            if (_working != null && _working.InvalidReason() == null)
                for (int i = 0; i < Math.Min(VisualReference.MaxPoints, _working.Points.Count); i++) labels.Add(_working.Points[i].Name);
            _points.SetItems(labels.Count == 0 ? new[] { "Nenhum ponto marcado" } : labels.ToArray());
            _points.SelectedIndex = labels.Count == 0 ? 0 : Math.Max(0, Math.Min(selected, labels.Count - 1));
            _updating = false; ShowSelectedPoint();
        }

        private VisualReferencePoint SelectedPoint
        {
            get { int i = _points.SelectedIndex; return _working != null && _working.Points != null && i >= 0 && i < _working.Points.Count ? _working.Points[i] : null; }
        }

        private void ShowSelectedPoint()
        {
            _updating = true;
            var p = _working != null && _working.InvalidReason() == null ? SelectedPoint : null;
            _points.Enabled = _name.Enabled = _x.Enabled = _y.Enabled = _removePoint.Enabled = p != null;
            _name.Text = p == null ? "" : p.Name;
            _x.Maximum = p == null ? 0 : _working.Width - 1;
            _y.Maximum = p == null ? 0 : _working.Height - 1;
            _x.Value = p == null ? 0 : p.X; _y.Value = p == null ? 0 : p.Y;
            _picture.Selected = p == null ? -1 : _points.SelectedIndex; _picture.Invalidate();
            _updating = false;
        }

        internal void RenameSelectedPoint(string name)
        {
            if (SimplePhotoMode || _updating || SelectedPoint == null) return;
            string value = (name ?? "").Trim();
            if (value.Length == 0) return; // typing an empty draft does not destroy the last meaningful label
            if (value.Length > VisualReference.MaxNameLength) value = value.Substring(0, VisualReference.MaxNameLength);
            SelectedPoint.Name = value;
            _points.Items[_points.SelectedIndex] = value; _points.Invalidate(); _picture.Invalidate();
        }

        private void MoveSelectedPoint()
        {
            if (SimplePhotoMode || _updating || SelectedPoint == null) return;
            SelectedPoint.X = _x.Value; SelectedPoint.Y = _y.Value; _picture.Invalidate();
        }

        internal void RemoveSelectedPoint()
        {
            if (SimplePhotoMode || SelectedPoint == null) return;
            int at = _points.SelectedIndex; _working.Points.RemoveAt(at);
            RefreshPoints(at); RefreshAvailability();
        }

        private bool ConfirmRemove()
        {
            if (_working == null) return false;
            string title = SimplePhotoMode ? "Remover foto?" : "Remover referência?";
            string description = SimplePhotoMode ? "A foto deste macro será removida ao salvar. Os passos continuam disponíveis no guia."
                : "A foto e os pontos desta referência serão removidos ao salvar. Os passos do macro não mudam.";
            using (var ask = new ChoiceForm(T, S, title, description, new[] { "Cancelar", "Remover" }, new[] { ButtonRole.Neutral, ButtonRole.DangerOutline }, null, null))
            { ask.PlaceOver(this); ask.ShowDialog(this); return ask.Choice == 1; }
        }

        internal bool SaveReference()
        {
            if (!SimplePhotoMode && SelectedPoint != null && _name.Enabled && string.IsNullOrWhiteSpace(_name.Text))
            { Say("Dê um nome ao ponto selecionado antes de salvar."); _name.Focus(); return false; }
            string why = _working == null ? null : _working.InvalidReason();
            if (why != null) { Say(why); return false; }
            Result = _working == null ? null : _working.Clone();
            Changed = !Equivalent(_initial, Result); _accepted = true;
            DialogResult = DialogResult.OK; Close(); return true;
        }

        internal static bool Equivalent(VisualReference a, VisualReference b)
        {
            if (a == null || b == null) return a == b;
            if (a.Version != b.Version || a.Label != b.Label || a.ImageJpeg != b.ImageJpeg || a.Width != b.Width || a.Height != b.Height || a.AppProcess != b.AppProcess) return false;
            if (a.Points == null || b.Points == null) return a.Points == b.Points;
            if (a.Points.Count != b.Points.Count) return false;
            for (int i = 0; i < a.Points.Count; i++)
            {
                var x = a.Points[i]; var y = b.Points[i];
                if (x == null || y == null) { if (x != y) return false; }
                else if (x.Id != y.Id || x.Name != y.Name || x.X != y.X || x.Y != y.Y) return false;
            }
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_accepted && !_discardConfirmed && e.CloseReason == CloseReason.UserClosing && !Equivalent(_initial, _working))
            {
                using (var ask = new ChoiceForm(T, S, "Descartar alterações?", "A referência foi alterada e ainda não está salva.", new[] { "Continuar editando", "Descartar" }, new[] { ButtonRole.Neutral, ButtonRole.DangerOutline }, null, null))
                { ask.PlaceOver(this); ask.ShowDialog(this); e.Cancel = ask.Choice != 1; _discardConfirmed = !e.Cancel; }
            }
            if (!e.Cancel && !_accepted) { Result = null; Changed = false; DialogResult = DialogResult.Cancel; }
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
                int p = Px(18), gap = Px(8), w = Math.Max(1, ClientSize.Width - 2 * p), y = Bar.Bottom + Px(12);
                _title.Bounds = new Rectangle(p, y, w, Px(28)); y += Px(32);
                int nh = Draw.MeasureWrappedHeight(_notice.Text, _notice.Font, w) + Px(3);
                _notice.Bounds = new Rectangle(p, y, w, nh); y += nh + gap;
                int foot = ClientSize.Height - p - Px(32);
                _save.Bounds = new Rectangle(ClientSize.Width - p - Px(112), foot, Px(112), Px(32));
                _cancel.Bounds = new Rectangle(_save.Left - gap - Px(112), foot, Px(112), Px(32));
                _status.Bounds = new Rectangle(p, foot - Px(48), w, Px(42));
                _body.Bounds = new Rectangle(p, y, w, Math.Max(1, _status.Top - gap - y));
                int iw = Math.Max(1, _body.Content.ClientSize.Width - Px(10)), half = Math.Max(1, (iw - gap) / 2), bh = Px(32);
                if (SimplePhotoMode)
                {
                    _chooseRecording.Bounds = new Rectangle(0, 0, iw, bh);
                    int noteHeight = Draw.MeasureWrappedHeight(_recordingNote.Text, _recordingNote.Font, iw) + Px(3);
                    _recordingNote.Bounds = new Rectangle(0, _chooseRecording.Bottom + gap, iw, noteHeight);
                    _captureButton.Bounds = new Rectangle(0, _recordingNote.Bottom + gap, iw, bh);
                    _remove.Bounds = new Rectangle(0, _captureButton.Bottom + gap, iw, bh);
                    int photoTop = _remove.Bottom + gap;
                    int naturalHeight = _working != null && _working.Width > 0 && _working.Height > 0
                        ? (int)Math.Round((double)iw * _working.Height / _working.Width) : (int)Math.Round(iw * 0.52);
                    int pictureHeight = Math.Max(Px(150), Math.Min(Px(420), naturalHeight));
                    _picture.Bounds = new Rectangle(0, photoTop, iw, pictureHeight);
                    _body.ContentHeight = _picture.Bottom + Px(2);
                    return;
                }
                _captureButton.Bounds = new Rectangle(0, 0, half, bh); _guide.Bounds = new Rectangle(half + gap, 0, iw - half - gap, bh);
                _compare.Bounds = new Rectangle(0, bh + gap, half, bh); _remove.Bounds = new Rectangle(half + gap, bh + gap, iw - half - gap, bh);
                int py = 2 * (bh + gap);
                int ph = Math.Max(Px(150), Math.Min(Px(340), (int)Math.Round(iw * 0.52)));
                _picture.Bounds = new Rectangle(0, py, iw, ph);
                int hh = Draw.MeasureWrappedHeight(_help.Text, _help.Font, iw) + Px(4);
                _help.Bounds = new Rectangle(0, _picture.Bottom + gap, iw, hh);
                _pointCard.Bounds = new Rectangle(0, _help.Bottom + gap, iw, Px(166));
                int inside = Math.Max(1, iw - 2 * Px(12)), two = Math.Max(1, (inside - gap) / 2), cy = Px(12);
                _pointLabel.Bounds = new Rectangle(Px(12), cy, inside, Px(18)); cy += Px(24);
                _points.Bounds = new Rectangle(Px(12), cy, two, bh); _name.Bounds = new Rectangle(_points.Right + gap, cy, inside - two - gap, bh); cy += bh + gap;
                int cw = Math.Max(Px(68), (inside - 2 * Px(22) - gap) / 2);
                _xLabel.Bounds = new Rectangle(Px(12), cy, Px(22), bh); _x.Bounds = new Rectangle(_xLabel.Right, cy, cw, bh);
                _yLabel.Bounds = new Rectangle(_x.Right + gap, cy, Px(22), bh); _y.Bounds = new Rectangle(_yLabel.Right, cy, cw, bh); cy += bh + gap;
                _add.Bounds = new Rectangle(Px(12), cy, two, bh); _removePoint.Bounds = new Rectangle(_add.Right + gap, cy, inside - two - gap, bh);
                _pointCard.Height = _removePoint.Bottom + Px(12);
                _body.ContentHeight = _pointCard.Bottom + Px(2);
            }
            finally { _layout = false; }
        }

        internal VisualReference WorkingForTests { get { return _working; } }
        internal Control PictureForTests { get { return _picture; } }
        internal Control PointCardForTests { get { return _pointCard; } }
        internal bool PictureDisposedForTests { get { return _picture.ImageReleased; } }
    }

    internal sealed class ReferencePicture : ThemedControl
    {
        private Bitmap _image;
        private VisualReference _reference;
        private bool _readOnly;
        internal bool ReadOnly
        {
            get { return _readOnly; }
            set { if (_readOnly == value) return; _readOnly = value; Cursor = value ? Cursors.Default : Cursors.Cross; Invalidate(); }
        }
        internal int Selected = -1;
        internal event Action<Point, int> Picked;
        internal bool ImageReleased { get { return _image == null; } }

        internal ReferencePicture() { TabStop = false; Cursor = Cursors.Cross; }
        internal void ReplaceImage(Bitmap image, VisualReference reference)
        {
            var previous = _image; _image = image; _reference = reference;
            if (previous != null) previous.Dispose();
            Invalidate();
        }

        internal static Rectangle Fit(Size image, Rectangle available)
        {
            if (image.Width <= 0 || image.Height <= 0 || available.Width <= 0 || available.Height <= 0) return Rectangle.Empty;
            double k = Math.Min((double)available.Width / image.Width, (double)available.Height / image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * k)), h = Math.Max(1, (int)Math.Round(image.Height * k));
            return new Rectangle(available.Left + (available.Width - w) / 2, available.Top + (available.Height - h) / 2, w, h);
        }

        private Rectangle ImageRect { get { return _image == null ? Rectangle.Empty : Fit(_image.Size, Rectangle.Inflate(ClientRectangle, -4, -4)); } }
        internal static bool MapPoint(Point at, Rectangle imageRect, Size original, out Point point)
        {
            point = Point.Empty;
            if (!imageRect.Contains(at) || original.Width <= 0 || original.Height <= 0) return false;
            point = new Point(Math.Min(original.Width - 1, (int)((long)(at.X - imageRect.Left) * original.Width / imageRect.Width)), Math.Min(original.Height - 1, (int)((long)(at.Y - imageRect.Top) * original.Height / imageRect.Height)));
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (ReadOnly || e.Button != MouseButtons.Left || _image == null || _reference == null) return;
            Point at; var r = ImageRect;
            if (!MapPoint(e.Location, r, _image.Size, out at)) return;
            int selected = -1; double nearest = Dp.Of(this, 12) * Dp.Of(this, 12);
            if (_reference.Points != null) for (int i = 0; i < _reference.Points.Count; i++)
            {
                var p = _reference.Points[i]; if (p == null) continue;
                double dx = e.X - (r.Left + p.X * (double)r.Width / _image.Width), dy = e.Y - (r.Top + p.Y * (double)r.Height / _image.Height), distance = dx * dx + dy * dy;
                if (distance <= nearest) { nearest = distance; selected = i; }
            }
            var handler = Picked; if (handler != null) handler(at, selected);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e); Draw.FillRounded(g, ClientRectangle, 8, T.Surface);
            if (_image == null) { Draw.Text(g, "Nenhuma referência guardada\r\nPrepare a vista desejada e capture o jogo.", Fonts.Body, T.Muted, Rectangle.Inflate(ClientRectangle, -20, -20), ContentAlignment.MiddleCenter); return; }
            var r = ImageRect; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(_image, r);
            if (!ReadOnly && _reference != null && _reference.Points != null)
                for (int i = 0; i < _reference.Points.Count; i++)
                {
                    var p = _reference.Points[i]; if (p == null) continue;
                    int x = r.Left + (int)Math.Round(p.X * (double)r.Width / _image.Width), y = r.Top + (int)Math.Round(p.Y * (double)r.Height / _image.Height), radius = Dp.Of(this, i == Selected ? 10 : 8);
                    using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, x - radius, y - radius, 2 * radius, 2 * radius);
                    using (var pen = new Pen(Color.White, Dp.Of(this, 2))) g.DrawEllipse(pen, x - radius, y - radius, 2 * radius, 2 * radius);
                    Draw.Text(g, (i + 1).ToString(), Fonts.SmallBold, T.Background, new Rectangle(x - radius, y - radius, 2 * radius, 2 * radius), ContentAlignment.MiddleCenter);
                }
            Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), 8, T.Border, 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _image != null) { _image.Dispose(); _image = null; }
            base.Dispose(disposing);
        }
    }
}
