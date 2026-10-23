using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // Two immutable photos, manual correspondences and diagnostic projections.
    // Closing this tool returns no execution authorization or changed macro.
    public sealed class ReferenceComparisonForm : ChromeForm
    {
        private readonly VisualReference _reference;
        private Bitmap _referenceImage, _currentImage;
        private readonly List<ReferencePair> _pairs = new List<ReferencePair>();
        private readonly List<ReferenceTarget> _targets = new List<ReferenceTarget>();
        private readonly List<Action> _undoActions = new List<Action>();
        private ReferencePosition? _pending;
        private bool _pendingReserved;
        private int _selectedTarget;
        private ReferenceProjectionResult _result;
        private bool _ready, _layingOut;

        private readonly TextLabel _title = new TextLabel { Font = Fonts.Heading, Text = "Comparar enquadramento", Ellipsis = true };
        private readonly TextLabel _notice = new TextLabel { Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft,
            Text = "Ensaio local em duas fotos. Use cantos do mesmo piso; evite personagem, efeitos, HUD e outros níveis. Nada é enviado ao jogo." };
        private readonly Segmented _mode = new Segmented { Fill = true };
        private readonly TextLabel _limitCaption = new TextLabel { Font = Fonts.Small, Muted = true, Text = "Limite do ensaio" };
        private readonly Stepper _limit = new Stepper { Minimum = 1, Maximum = 1000, Value = 30, Divisor = 10, Decimals = 1, Suffix = " px" };
        private readonly IconButton _measure = new IconButton { Caption = "Medir nas fotos", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly TextLabel _instruction = new TextLabel { Font = Fonts.Body, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly ScrollHost _body = new ScrollHost();
        private readonly TextLabel _referenceCaption = new TextLabel { Font = Fonts.Caption, Text = "Referência guardada", Ellipsis = true };
        private readonly TextLabel _currentCaption = new TextLabel { Font = Fonts.Caption, Text = "Foto atual · não é vídeo", Ellipsis = true };
        private readonly PhotoPanel _left = new PhotoPanel();
        private readonly PhotoPanel _right = new PhotoPanel();
        private readonly Card _reportCard = new Card();
        private readonly TextLabel _report = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly IconButton _undo = new IconButton { Caption = "Desfazer marca", Icon = Icons.Undo, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _reset = new IconButton { Caption = "Limpar marcas", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly IconButton _close = new IconButton { Caption = "Fechar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300, AutoPopDelay = 20000 };

        public ReferenceComparisonForm(VisualReference reference, Bitmap current)
            : this(Theme.Preset("Escuro"), null, reference, current) { }

        public ReferenceComparisonForm(Theme theme, Settings settings, VisualReference reference, Bitmap current)
        {
            if (reference == null) throw new ArgumentNullException("reference");
            if (current == null) throw new ArgumentNullException("current");
            // Validate before cloning either image. The ordinary capture path
            // also bounds this, but a direct caller must not allocate a second
            // oversized bitmap only to have Measure reject it later.
            if (!CurrentImageAllowed(current.Size)) throw new ArgumentException("A foto atual ultrapassa os limites da referência visual.", "current");
            string invalid = reference.InvalidReason();
            if (!string.IsNullOrEmpty(invalid)) throw new ArgumentException(invalid, "reference");
            _reference = reference.Clone();
            _referenceImage = _reference.Decode();
            try { _currentImage = new Bitmap(current); }
            catch { _referenceImage.Dispose(); _referenceImage = null; throw; }
            if (_reference.Points != null)
                foreach (var point in _reference.Points)
                    _targets.Add(new ReferenceTarget { Id = point.Id, Name = point.Name, Reference = new ReferencePosition(point.X, point.Y) });
            Text = "Comparar enquadramento";
            Bar.Title = "MacroTouch"; Bar.Subtitle = Text; Bar.ShowAppDot = true;
            Frosted = true; SmokesOwner = true; AllowMinimize = false;
            ShowInTaskbar = false; KeyPreview = true;
            _mode.SetItems("Ajuste", "Reserva", "Alvos");
            _left.Photo = _referenceImage; _right.Photo = _currentImage;
            foreach (var c in new Control[] { _title, _body, _undo, _reset, _close }) Controls.Add(c);
            foreach (var c in new Control[] { _notice, _mode, _limitCaption, _limit, _measure, _instruction, _referenceCaption, _currentCaption, _left, _right, _reportCard }) _body.Content.Controls.Add(c);
            _reportCard.Controls.Add(_report);
            _left.Marked += MarkReference; _right.Marked += MarkCurrent;
            _mode.SelectedIndexChanged += delegate { _pending = null; ClearResult(); RefreshView(); };
            _limit.ValueChanged += delegate { ClearResult(); RefreshView(); };
            _measure.Click += delegate { MeasurePhotos(); };
            _undo.Click += delegate { UndoMark(); };
            _reset.Click += delegate { ResetMarks(); };
            _close.Click += delegate { Close(); };
            foreach (var button in new[] { _measure, _undo, _reset, _close })
                button.AccessibleName = button.Caption;
            _left.AccessibleName = "Foto de referência; clique para marcar, ou use as setas e Enter";
            _right.AccessibleName = "Foto atual; clique no correspondente, ou use as setas e Enter";
            _mode.AccessibleName = "Tipo da marca: ajuste do modelo, reserva independente ou alvo nomeado";
            _limit.AccessibleName = "Limite diagnóstico em pixels; não é margem de clique";
            _tips.SetToolTip(_mode, "Ajuste: participa do cálculo. Reserva: só verifica o resultado. Alvos: mede um ponto nomeado sem ajustar o modelo.");
            _tips.SetToolTip(_limit, "Limite escolhido para este ensaio. Mudar o limite não comprova segurança de colocação.");
            _tips.SetToolTip(_left, "Tab, setas e Enter também marcam. Shift + seta move 10 pixels da foto. Clique fora da foto não marca.");
            _tips.SetToolTip(_right, "Os números ligam as mesmas posições nas duas fotos. A = ajuste; R = reserva; T = alvo.");
            ApplyChrome(theme ?? Theme.Preset("Escuro"), settings);
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Px(1120), area.Width - Px(24)), Math.Min(Px(760), area.Height - Px(24)));
            MinimumSize = new Size(Math.Min(Px(620), ClientSize.Width), Math.Min(Px(460), ClientSize.Height));
            StartPosition = FormStartPosition.CenterParent;
            DialogPlacement.Track(this);
            _ready = true;
            RefreshView();
        }

        private int Px(int value) { return LogicalToDeviceUnits(value); }
        internal static bool CurrentImageAllowed(Size size)
        {
            return size.Width > 1 && size.Height > 1 && size.Width <= VisualReference.MaxSide && size.Height <= VisualReference.MaxSide &&
                   (long)size.Width * size.Height <= VisualReference.MaxPixels;
        }
        internal ReferenceProjectionResult Result { get { return _result; } }
        internal IList<ReferencePair> Pairs { get { return _pairs.AsReadOnly(); } }

        private void ClearResult() { _result = null; }

        private void MarkReference(ReferencePosition point)
        {
            if (_mode.SelectedIndex == 2)
            {
                if (_targets.Count == 0) return;
                int nearest = 0; double best = double.MaxValue;
                for (int i = 0; i < _targets.Count; i++)
                {
                    double x = _targets[i].Reference.X - point.X, y = _targets[i].Reference.Y - point.Y;
                    double distance = x * x + y * y;
                    if (distance < best) { best = distance; nearest = i; }
                }
                _selectedTarget = nearest;
                RefreshView();
                return;
            }
            if (_pairs.Count >= ReferenceProjection.MaximumPairs) return;
            _pending = point;
            _pendingReserved = _mode.SelectedIndex == 1;
            ClearResult();
            RefreshView();
            _right.Focus();
        }

        private void MarkCurrent(ReferencePosition point)
        {
            if (_mode.SelectedIndex == 2)
            {
                if (_targets.Count == 0) return;
                var target = _targets[_selectedTarget];
                var before = target.Observed;
                _undoActions.Add(delegate { target.Observed = before; });
                target.Observed = point;
                ClearResult(); RefreshView(); return;
            }
            if (!_pending.HasValue) return;
            var pair = new ReferencePair { Reference = _pending.Value, Current = point, Reserved = _pendingReserved };
            _pairs.Add(pair);
            _undoActions.Add(delegate { _pairs.Remove(pair); });
            _pending = null;
            ClearResult(); RefreshView();
            _left.Focus();
        }

        private void UndoMark()
        {
            if (_pending.HasValue) _pending = null;
            else if (_undoActions.Count > 0)
            {
                var action = _undoActions[_undoActions.Count - 1];
                _undoActions.RemoveAt(_undoActions.Count - 1); action();
            }
            ClearResult(); RefreshView();
        }

        private void ResetMarks()
        {
            _pending = null; _pairs.Clear(); _undoActions.Clear();
            foreach (var target in _targets) target.Observed = null;
            ClearResult(); RefreshView();
        }

        private void MeasurePhotos()
        {
            if (_pending.HasValue) return;
            _result = ReferenceProjection.Measure(_referenceImage.Size, _currentImage.Size, _pairs, _targets, _limit.Value / 10.0);
            RefreshView();
            _body.Reveal(_reportCard);
        }

        private void RefreshView()
        {
            int adjustments = 0, reserves = 0;
            _left.Marks.Clear(); _right.Marks.Clear();
            foreach (var pair in _pairs)
            {
                pair.Name = pair.Reserved ? "R" + (++reserves) : "A" + (++adjustments);
                _left.Marks.Add(new PhotoMark(pair.Reference, pair.Name, pair.Reserved ? 1 : 0));
                _right.Marks.Add(new PhotoMark(pair.Current, pair.Name, pair.Reserved ? 1 : 0));
            }
            if (_pending.HasValue) _left.Marks.Add(new PhotoMark(_pending.Value, "…", _pendingReserved ? 1 : 0));
            for (int i = 0; i < _targets.Count; i++)
            {
                var target = _targets[i];
                _left.Marks.Add(new PhotoMark(target.Reference, "T" + (i + 1), 2) { Selected = _mode.SelectedIndex == 2 && i == _selectedTarget });
                if (target.Observed.HasValue) _right.Marks.Add(new PhotoMark(target.Observed.Value, "T" + (i + 1), 2));
            }
            if (_result != null)
            {
                foreach (var error in _result.ReservedErrors)
                    if (error.Covered) _right.Marks.Add(new PhotoMark(error.Projected, error.Name + "′", 3) { Observed = error.Observed });
                for (int i = 0; i < _result.Targets.Count; i++)
                    if (_result.Targets[i].Covered)
                        _right.Marks.Add(new PhotoMark(_result.Targets[i].Projected, "T" + (i + 1) + "′", 3)
                            { Observed = _targets[i].Observed });
            }
            _left.Invalidate(); _right.Invalidate();
            if (_mode.SelectedIndex == 2)
                _instruction.Text = _targets.Count == 0 ? "Esta referência ainda não tem pontos nomeados. Volte ao enquadramento para adicioná-los."
                    : "Alvo T" + (_selectedTarget + 1) + ": " + _targets[_selectedTarget].Name + ". Marque seu destino verdadeiro na foto atual. Para escolher outro alvo, clique perto dele na referência.";
            else if (_pending.HasValue)
                _instruction.Text = "Agora marque o mesmo canto na foto atual (à direita). Desfazer cancela esta marca.";
            else
                _instruction.Text = (_mode.SelectedIndex == 0 ? "Ajuste" : "Reserva independente") +
                    ": marque um canto na referência e depois o mesmo canto na foto atual. " + adjustments + " ajustes · " + reserves + " reservas.";
            _undo.Enabled = _pending.HasValue || _undoActions.Count > 0;
            _reset.Enabled = _undo.Enabled;
            _measure.Enabled = !_pending.HasValue && adjustments >= 4 && reserves >= 2;
            _report.Text = ReportText(adjustments, reserves);
            PerformLayout();
        }

        private string ReportText(int adjustments, int reserves)
        {
            if (_result == null)
                return "COMO LER O ENSAIO\r\n" +
                    "Ajuste: pelo menos 4 pares (preferencialmente 6), distribuídos ao redor dos alvos. Reserva: pelo menos 2 outros pares, que não participam do cálculo.\r\n" +
                    "Escolha as reservas antes de medir. Use novas fotos/partidas para uma validação independente; remarcar até encaixar a mesma foto não é validação.\r\n" +
                    "Alvos nomeados são projetados só dentro da área do ajuste. Em Alvos, marque também a posição verdadeira para ver seu erro. O limite do ensaio não autoriza cliques.";
            var text = new StringBuilder();
            text.Append(_result.State == ReferenceProjectionState.Measured ? "MEDIÇÃO DISPONÍVEL" :
                _result.State == ReferenceProjectionState.Mismatch ? "DIVERGÊNCIA NAS MARCAS" : "AINDA NÃO VERIFICADO");
            text.Append("\r\n").Append(_result.Reason).Append("\r\n");
            foreach (var e in _result.FitErrors) text.Append(e.Name).Append(" · erro de ajuste ").Append(Pixels(e.ErrorPixels)).Append(" px\r\n");
            foreach (var e in _result.ReservedErrors)
                text.Append(e.Name).Append(" · erro reservado ").Append(Pixels(e.ErrorPixels)).Append(" px")
                    .Append(e.Covered ? "" : " · fora da cobertura").Append("\r\n");
            for (int i = 0; i < _result.Targets.Count; i++)
            {
                var target = _result.Targets[i];
                text.Append("T").Append(i + 1).Append(" · ").Append(target.Name).Append(": ");
                if (!target.Covered) text.Append("fora da cobertura; projeção recusada.");
                else if (target.HasObservedError) text.Append("erro observado ").Append(Pixels(target.ObservedErrorPixels)).Append(" px; margem de colocação não medida.");
                else text.Append("projetado; erro do alvo ainda não medido. Marque seu destino em Alvos.");
                text.Append("\r\n");
            }
            text.Append("Cruzes com ′ são projeções, não posições certificadas. Nenhum resultado desta tela libera execução.");
            return text.ToString();
        }

        private static string Pixels(double value) { return value.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_ready || _layingOut) return;
            _layingOut = true;
            try
            {
                int pad = Px(18), gap = Px(12), inner = Math.Max(1, ClientSize.Width - pad * 2), y = Bar.Bottom + Px(10);
                _title.Bounds = new Rectangle(pad, y, inner, Px(28)); y = _title.Bottom + Px(8);
                int foot = ClientSize.Height - pad - Px(34);
                _undo.Bounds = new Rectangle(pad, foot, Px(156), Px(34));
                _reset.Bounds = new Rectangle(_undo.Right + Px(8), foot, Px(130), Px(34));
                _close.Bounds = new Rectangle(ClientSize.Width - pad - Px(100), foot, Px(100), Px(34));
                // Keep only title and closing actions fixed. At 200% on a
                // 1366 x 768 screen, the explanatory header alone previously
                // consumed the viewport, leaving the photos a 1px scroll area.
                _body.Bounds = new Rectangle(pad, y, inner, Math.Max(1, foot - y - gap));
                int available = Math.Max(1, inner - Px(10));
                y = 0;
                int noticeH = Math.Max(Px(32), Draw.MeasureWrappedHeight(_notice.Text, _notice.Font, available));
                _notice.Bounds = new Rectangle(0, y, available, noticeH); y = _notice.Bottom + Px(10);
                bool narrow = available < Px(800);
                int modeW = narrow ? available : Px(320);
                _mode.Bounds = new Rectangle(0, y, modeW, Px(32));
                int tx = narrow ? 0 : _mode.Right + gap;
                if (narrow) y += Px(40);
                _limitCaption.Bounds = new Rectangle(tx, y, Px(112), Px(32));
                _limit.Bounds = new Rectangle(_limitCaption.Right + Px(4), y, Px(104), Px(32));
                _measure.Bounds = new Rectangle(available - Px(146), y, Px(146), Px(32));
                y += Px(40);
                int instructionH = Math.Max(Px(38), Draw.MeasureWrappedHeight(_instruction.Text, _instruction.Font, available));
                _instruction.Bounds = new Rectangle(0, y, available, instructionH); y = _instruction.Bottom + Px(8);
                bool stacked = available < Px(560);
                int photoW = stacked ? available : (available - gap) / 2;
                int photoH = Math.Max(Px(150), Math.Min(Px(300), (int)Math.Round(photoW * .57)));
                _referenceCaption.Bounds = new Rectangle(0, y, photoW, Px(24));
                _left.Bounds = new Rectangle(0, y + Px(28), photoW, photoH);
                int rx = stacked ? 0 : photoW + gap;
                int ry = stacked ? _left.Bottom + gap : y;
                _currentCaption.Bounds = new Rectangle(rx, ry, photoW, Px(24));
                _right.Bounds = new Rectangle(rx, ry + Px(28), photoW, photoH);
                int reportY = Math.Max(_left.Bottom, _right.Bottom) + gap;
                int textW = Math.Max(1, available - Px(28));
                int reportH = Draw.MeasureWrappedHeight(_report.Text, _report.Font, textW) + Px(28);
                _reportCard.Bounds = new Rectangle(0, reportY, available, reportH);
                _report.Bounds = new Rectangle(Px(14), Px(14), textW, Math.Max(1, reportH - Px(28)));
                _body.ContentHeight = _reportCard.Bottom + Px(6);
            }
            finally { _layingOut = false; }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (_pending.HasValue) UndoMark(); else Close(); return true; }
            if (keyData == (Keys.Control | Keys.Z)) { UndoMark(); return true; }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                _left.Photo = null; _right.Photo = null;
                if (_referenceImage != null) { _referenceImage.Dispose(); _referenceImage = null; }
                if (_currentImage != null) { _currentImage.Dispose(); _currentImage = null; }
            }
            base.Dispose(disposing);
        }

        private sealed class PhotoMark
        {
            public ReferencePosition Position;
            public string Label;
            public int Kind;
            public bool Selected;
            public ReferencePosition? Observed;
            public PhotoMark(ReferencePosition position, string label, int kind) { Position = position; Label = label; Kind = kind; }
        }

        private sealed class PhotoPanel : ThemedControl
        {
            public Bitmap Photo;
            public readonly List<PhotoMark> Marks = new List<PhotoMark>();
            public event Action<ReferencePosition> Marked;
            private ReferencePosition _cursor;
            private bool _cursorSet;
            public PhotoPanel() { TabStop = true; Cursor = Cursors.Cross; AccessibleRole = AccessibleRole.Graphic; }
            private RectangleF ImageRect()
            {
                return Photo == null ? RectangleF.Empty : ReferencePhotoCoordinates.Fit(Photo.Size, ClientSize);
            }
            private PointF Display(ReferencePosition p, RectangleF r)
            { return ReferencePhotoCoordinates.ToViewport(p, Photo.Size, r); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || Photo == null) return;
                var r = ImageRect();
                if (!ReferencePhotoCoordinates.TryFromViewport(e.Location, Photo.Size, r, out _cursor)) return;
                _cursorSet = true; Focus(); Invalidate();
                if (Marked != null) Marked(_cursor);
            }
            protected override bool IsInputKey(Keys keyData)
            { var key = keyData & Keys.KeyCode; return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (Photo == null) return;
                if (!_cursorSet) { _cursor = new ReferencePosition((Photo.Width - 1) / 2.0, (Photo.Height - 1) / 2.0); _cursorSet = true; }
                int delta = e.Shift ? 10 : 1;
                if (e.KeyCode == Keys.Left) _cursor.X -= delta;
                else if (e.KeyCode == Keys.Right) _cursor.X += delta;
                else if (e.KeyCode == Keys.Up) _cursor.Y -= delta;
                else if (e.KeyCode == Keys.Down) _cursor.Y += delta;
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { if (!KeyRepeat && Marked != null) Marked(_cursor); }
                else return;
                _cursor.X = Math.Max(0, Math.Min(Photo.Width - 1, _cursor.X)); _cursor.Y = Math.Max(0, Math.Min(Photo.Height - 1, _cursor.Y));
                e.Handled = true; e.SuppressKeyPress = true; Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                using (var brush = new SolidBrush(T.Input)) g.FillRectangle(brush, ClientRectangle);
                var rect = ImageRect();
                if (Photo == null || rect.IsEmpty) return;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Photo, rect);
                foreach (var mark in Marks)
                {
                    var p = Display(mark.Position, rect);
                    Color color = mark.Kind == 0 ? T.Accent : mark.Kind == 1 ? T.Warning : mark.Kind == 2 ? T.Text : T.Danger;
                    float radius = Dp.Of(this, mark.Selected ? 8 : 5);
                    using (var dark = new Pen(Color.FromArgb(220, T.Background), Dp.Of(this, 4))) g.DrawEllipse(dark, p.X - radius, p.Y - radius, radius * 2, radius * 2);
                    using (var pen = new Pen(color, Dp.Of(this, 2)))
                    {
                        if (mark.Kind == 3) { g.DrawLine(pen, p.X - radius, p.Y, p.X + radius, p.Y); g.DrawLine(pen, p.X, p.Y - radius, p.X, p.Y + radius); }
                        else g.DrawEllipse(pen, p.X - radius, p.Y - radius, radius * 2, radius * 2);
                        if (mark.Observed.HasValue) { var to = Display(mark.Observed.Value, rect); g.DrawLine(pen, p, to); }
                    }
                    var size = Draw.MeasureText(mark.Label, Fonts.Small, 0f);
                    float labelX = Math.Max(2, Math.Min(Width - size.Width - 3, p.X + radius + 3));
                    float labelY = Math.Max(2, Math.Min(Height - size.Height - 3, p.Y - size.Height / 2));
                    using (var background = new SolidBrush(Color.FromArgb(225, T.Background))) g.FillRectangle(background, labelX, labelY, size.Width, size.Height);
                    Draw.Text(g, mark.Label, Fonts.Small, color,
                        new Rectangle((int)labelX, (int)labelY, size.Width, size.Height), ContentAlignment.MiddleLeft);
                }
                if (Focused && _cursorSet)
                {
                    var p = Display(_cursor, rect);
                    using (var pen = new Pen(T.Warning, Dp.Of(this, 1)))
                    { g.DrawLine(pen, p.X - 9, p.Y, p.X + 9, p.Y); g.DrawLine(pen, p.X, p.Y - 9, p.X, p.Y + 9); }
                }
                using (var border = new Pen(ShowsFocus ? T.Accent : T.Border, Dp.Of(this, 1))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
