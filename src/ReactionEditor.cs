using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // One reaction: its picture (from a photo of the recording or captured
    // over the game), where it is looked for, what is done and what comes
    // after. Works on a copy; Result is what OK keeps. 3.3.3: in blocks
    // (Imagem, Onde procurar, O que faz), with the two ways to change the
    // picture of the reaction's card, the picture where it came from, and
    // what changed and is not saved yet. Laid out top to bottom: a long
    // note grows the window instead of being cut.
    internal sealed class ReactionEditor : ClearPanel
    {
        private readonly Reaction _r;
        private readonly CaptureFunc _capture;
        private readonly ViewFunc _view;
        private readonly ReactionFormExtras _extras;
        private readonly List<LibraryEntry> _macros;
        private readonly bool _wasChecked;
        private readonly FlowNode _hadNext;       // the branch it had when the window opened
        private readonly TextField _txtName = new TextField { Placeholder = "Nome da reação", MaxLength = 60 };
        private readonly ToggleSwitch _on = new ToggleSwitch();
        private readonly ReactionCard.PreviewBox _preview = new ReactionCard.PreviewBox();
        private readonly NoteBox _changed = new NoteBox();
        private readonly TextLabel _capName, _capOn, _secImage, _secWhere, _secDo, _capMin, _unitScore, _capDo, _capMacro, _capThen, _images, _say, _mark, _result;
        // 3.5: Vale no fluxo todo, by Ligada (both say when it is looked for).
        private readonly TextLabel _capEverywhere;
        private readonly ToggleSwitch _everywhere = new ToggleSwitch();
        private List<KeyValuePair<string, string>> _thenOptions = new List<KeyValuePair<string, string>>();
        private readonly int _number;
        private readonly Divider _lineImage = new Divider(), _lineWhere = new Divider(), _lineDo = new Divider();
        // 3.5.15 (D7): the foot's own line: the body that scrolls ends there, the
        // mark and the answer start under it (the mark was glued to the cut body).
        private readonly Divider _footLine = new Divider();
        private readonly Segmented _where = new Segmented { Stretch = true };
        private readonly Stepper _score = new Stepper { Minimum = StepFind.MinMinScore, Maximum = 99, Increment = 1 };
        private readonly Segmented _do = new Segmented { Stretch = true };
        private readonly MacroField _macro = new MacroField();   // 3.5.4: the list of Trocar
        // 3.5.4: Depois' "Passa para outro macro ▶" opens the list of Trocar too.
        private readonly MacroPicker _thenPicker = new MacroPicker { ActionsOnTop = true, OfferManage = false };
        private readonly Dropdown _then = new Dropdown();
        // 3.5.3: its wait before it acts (0,5 s steps; 0: at once), and the
        // middle of the window, which scrolls when the screen is short.
        private readonly Stepper _wait = new Stepper { Minimum = 0, Maximum = Flow.MaxWaitMs, Increment = 500, Divisor = 1000, Decimals = 1, Suffix = " s" };
        private readonly TextLabel _capWait, _waitHint;
        private readonly Stepper _stall = new Stepper { Minimum = 0, Maximum = 120, Increment = 1, Suffix = " min" };
        private readonly Stepper _recoverLimit = new Stepper { Minimum = 1, Maximum = 30, Increment = 1, Suffix = " min" };
        private readonly TextLabel _capStall, _stallHint, _capRecoverLimit, _recoverHint;
        private readonly ScrollHost _body = new ScrollHost();
        private readonly IconButton _recognitionFold = new IconButton { Icon = Icons.Chevron, Caption = "Reconhecimento", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly IconButton _recoveryFold = new IconButton { Icon = Icons.Chevron, Caption = "Recuperação", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private bool _recognitionOpen, _recoveryOpen;
        private readonly IconButton _pick, _grab, _test, _onlyFirst, _cancel, _ok;
        // 3.5.2: its pictures one by one (several: any of them makes it act).
        private readonly IconButton _imgPrev, _imgNext;
        private readonly TextLabel _imgAt;
        private int _shown;
        private Pixels _photo;                    // the photo the picture was cut from (null: the cut alone)
        private int _photoMs = -1;
        private string _changeNote = "";          // what changed, said until OK or Cancelar
        private bool _imageChanged, _syncing;

        public Reaction Result { get; private set; }

        public ReactionEditor(Theme theme, Settings settings, int number, Reaction current, List<LibraryEntry> macros,
                            CaptureFunc capture, ViewFunc view)
            : this(theme, settings, number, current, macros, capture, view, null) { }

        public ReactionEditor(Theme theme, Settings settings, int number, Reaction current, List<LibraryEntry> macros,
                            CaptureFunc capture, ViewFunc view, ReactionFormExtras extras)
        {
            T = theme;
            _r = FlowsPage.Clone(current ?? new Reaction());
            _number = number;
            _wasChecked = _r.IsChecked;
            _capture = capture;
            _view = view;
            _extras = extras ?? new ReactionFormExtras();
            _macros = macros ?? new List<LibraryEntry>();
            _hadNext = _r.Next;
            Size = new Size(Px(580), Px(640));

            _capName = Label("Nome", false);
            _capOn = Label("Ligada", false);
            _secImage = Kit.Eyebrow(this, "Imagem", 0, 0, 100);
            _secWhere = Kit.Eyebrow(this, "Onde procurar", 0, 0, 100);
            _secDo = Kit.Eyebrow(this, "O que faz", 0, 0, 100);
            _capMin = Label("no mínimo", false);
            _unitScore = Label("%", false);
            _capDo = Label("Faz", false);   // 3.5.15: the card's word (FAZ, DEPOIS), beside its three ways
            _capMacro = Label("Macro", false);   // 3.4.5: the list had no name of its own, as Ação and Depois have
            _capThen = Label("Depois", false);
            _capWait = Label("Espera", false);
            _waitHint = Label("Depois de ver a tela, antes de agir (0 s: na hora).", true);
            _capStall = Label("Se travar", false);
            _stallHint = Label("0 desliga. Após este tempo sem nova reação visual, só esta imagem pode abrir a recuperação (10 min sugeridos; PC).", true);
            _capRecoverLimit = Label("Limite", false);
            _recoverHint = Label("A recuperação para se não reconhecer o lobby neste tempo; no máximo 2 cliques por tela ensinada.", true);
            _capEverywhere = Label("Vale no fluxo todo", false);
            _images = Label("", true);
            _say = Label("", true);
            _say.Muted = false;
            _say.Secondary = true;
            _say.Tag = null;
            _mark = Label("", false);
            _result = Label("", true);
            foreach (Control c in new Control[] { _txtName, _on, _preview, _changed, _lineImage, _lineWhere, _lineDo, _where, _score, _do, _macro, _wait, _then, _everywhere, _stall, _recoverLimit, _footLine }) Controls.Add(c);
            // 3.5.15: Aplicar is the one accent of the editor.
            _pick = Btn(Icons.Film, "Escolher na gravação", ButtonRole.Neutral);
            _grab = Btn(Icons.Photo, "Capturar no jogo", ButtonRole.Neutral);
            _test = Btn(Icons.Eye, "Testar agora", ButtonRole.Ghost);
            _onlyFirst = Btn(Icons.Close, "Remover esta imagem", ButtonRole.Ghost);   // 3.5.2: was "Deixar só a primeira imagem"
            _imgPrev = Btn(Icons.Left, "", ButtonRole.Ghost);
            _imgNext = Btn(Icons.Right, "", ButtonRole.Ghost);
            _imgAt = Label("", false);
            _imgAt.TextAlign = ContentAlignment.MiddleCenter;
            _cancel = Btn(Icons.Close, "Cancelar", ButtonRole.Neutral);
            _ok = Btn(Icons.Check, "Aplicar", ButtonRole.Accent);
            _where.SetItems("Perto do recorte", "Na tela toda");
            _do.SetItems("Clicar", "Rodar macro", "Só olhar");

            _macro.SetMacros(_macros, false);
            _macro.FlowPath = _extras.FlowPath;   // 3.5.19: this flow's macros open under it

            // The photo it was cut from, when the flow's recording has it.
            if (_extras.Photo != null && _r.HasImage && !string.IsNullOrEmpty(_r.SourceRecording) && _r.SourceMs >= 0)
                try { _photo = _extras.Photo(_r); } catch { _photo = null; }
            if (_photo != null) _photoMs = _r.SourceMs;

            _pick.Click += delegate { Pick(); };
            _grab.Click += delegate { Grab(); };
            _test.Click += delegate { TestNow(); };
            _onlyFirst.Click += delegate { RemoveShownImage(); };
            _imgPrev.Click += delegate { if (_r.Images.Count > 1) { _shown = (_shown + _r.Images.Count - 1) % _r.Images.Count; Sync(); } };
            _imgNext.Click += delegate { if (_r.Images.Count > 1) { _shown = (_shown + 1) % _r.Images.Count; Sync(); } };
            _txtName.TextChanged += delegate { if (!_syncing) _r.Name = Flow.Clean(_txtName.Text, 60); };
            _on.CheckedChanged += delegate { if (!_syncing) { _r.Off = !_on.Checked; Sync(); } };
            _where.SelectedIndexChanged += delegate { if (!_syncing) { _r.Where = _where.SelectedIndex == 1 ? "all" : "near"; Sync(); } };
            _score.ValueChanged += delegate { if (!_syncing) { _r.MinScore = _score.Value; SyncMark(); } };
            _wait.ValueChanged += delegate { if (!_syncing) { _r.ActDelayMs = Flow.ClampWait(_wait.Value); Sync(); } };
            _stall.ValueChanged += delegate
            {
                if (_syncing) return;
                int before = _r.StallAfterMinutes;
                if (_stall.Value == 0 && before != 0)
                {
                    // Keep the taught branch, but never turn it into an
                    // immediate ordinary reaction by clearing the timer.
                    _r.StallAfterMinutes = -1;
                    _r.Off = true;
                }
                else if (_stall.Value > 0)
                {
                    _r.StallAfterMinutes = _stall.Value;
                    if (before == -1) _r.Off = false;
                }
                Sync();
            };
            _recoverLimit.ValueChanged += delegate { if (!_syncing) { _r.RecoveryMaxMinutes = _recoverLimit.Value; SyncMark(); } };
            _do.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                _r.Act = _do.SelectedIndex == 1 ? "macro" : _do.SelectedIndex == 2 ? "none" : "clicks";
                Sync();
            };
            _macro.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                int k = _macro.SelectedIndex - 1;
                _r.Macro = k >= 0 && k < _macros.Count ? (FlowLibrary.MacroFileOf(_macros[k].Path) ?? "") : "";
                Sync();
            };
            _thenPicker.Picked += delegate(object s, LibraryEntry e)
            {
                string file = FlowLibrary.MacroFileOf(e.Path) ?? "";
                if (file.Length == 0) return;
                var node = _r.Next ?? _hadNext ?? new FlowNode();
                node.Kind = "macro";
                node.Macro = file;
                _r.Then = "switch";
                _r.BackTo = "";
                _r.Next = node;
                Sync();
            };
            _thenPicker.Closed += delegate { if (!IsDisposed) Sync(); };   // none chosen: the Depois as it was
            _then.SelectedIndexChanged += delegate
            {
                int i = _then.SelectedIndex;
                if (_syncing || i < 0 || i >= _thenOptions.Count) return;
                string v = _thenOptions[i].Key;
                if (v == "switch:pick") { OpenThenList(); return; }   // nothing changes until one is chosen
                _r.BackTo = "";
                if (v.StartsWith("back:")) { _r.Then = "back"; _r.BackTo = v.Substring(5); _r.Next = null; }
                else if (v.StartsWith("switch:"))
                {
                    // Passa para: the branch it had comes back (its reactions
                    // too), with this macro; none, a new one.
                    string what = v.Substring(7);
                    var node = _r.Next ?? _hadNext ?? new FlowNode();
                    node.Kind = what == "watch" ? "watch" : "macro";
                    node.Macro = what == "watch" ? "" : what;
                    _r.Then = "switch";
                    _r.Next = node;
                }
                else { _r.Then = v; _r.Next = null; }
                Sync();
            };
            _everywhere.CheckedChanged += delegate
            {
                if (_syncing) return;
                _r.Everywhere = _everywhere.Checked;
                // What it can do after changes with where it lives: one looked
                // for everywhere goes back only to the main, and never "recomeça".
                if (_r.Then == "back" && _r.Everywhere) _r.BackTo = "";
                else if ((_r.Then == "back" && !PlaceNow().Backs.Exists(b => b.Key == (_r.BackTo ?? ""))) || (_r.Everywhere && _r.Then == "restart"))
                {
                    _r.Then = "continue";
                    _r.BackTo = "";
                }
                Sync();
            };
            _cancel.Click += delegate { if (Cancelled != null) Cancelled(); };
            _ok.Click += delegate { Accept(); };

            // Tab as the window reads: the name, the picture's buttons, then the blocks.
            int tab = 0;
            foreach (Control c in new Control[] { _txtName, _on, _everywhere, _pick, _grab, _test, _onlyFirst, _imgPrev, _imgNext, _where, _score, _do, _macro, _wait, _then, _stall, _recoverLimit })
                c.TabIndex = tab++;
            // 3.5.3: all but the answer's line into the body (in its own order).
            foreach (Control c in new Control[] { _capName, _capOn, _capEverywhere, _txtName, _on, _everywhere, _secImage, _lineImage, _preview, _pick, _grab, _test,
                                                  _changed, _images, _onlyFirst, _imgPrev, _imgNext, _imgAt, _secWhere, _lineWhere, _where, _capMin, _score, _unitScore,
                                                  _secDo, _lineDo, _capDo, _do, _capMacro, _macro, _capWait, _wait, _waitHint, _capThen, _then,
                                                  _capStall, _stall, _stallHint, _capRecoverLimit, _recoverLimit, _recoverHint, _say, _result })
                _body.Content.Controls.Add(c);
            Controls.Add(_body);
            Controls.Add(_thenPicker);   // 3.5.4: hidden until Passa para outro macro (and disposed with the window)
            _body.TabIndex = 0;
            _cancel.TabIndex = 1;
            _ok.TabIndex = 2;
            _body.Content.Controls.Add(_recognitionFold);
            _body.Content.Controls.Add(_recoveryFold);
            _recognitionFold.Click += delegate { _recognitionOpen = !_recognitionOpen; Relayout(); };
            _recoveryFold.Click += delegate { _recoveryOpen = !_recoveryOpen; Relayout(); };

            theme.Apply(this);
            Sync();
            _original = Signature(_r);
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private readonly Theme T;
        private string _original;
        private bool _layoutBusy;
        public event Action<Reaction> Accepted;
        public event Action Cancelled;
        public event Action ContentSizeChanged;
        internal int WantedHeight { get; private set; }
        internal bool BodyScrolls { get { return _body.MaxOffset > 0; } }
        internal ScrollHost Body { get { return _body; } }
        internal Stepper WaitControl { get { return _wait; } }
        internal bool HasChanges { get { return Signature(_r) != _original; } }
        internal void Apply() { Accept(); }
        internal void RevealRecognition() { _recognitionOpen = true; Relayout(); _body.Reveal(_recognitionFold); }
        // By value (JsonCanon): as text, the same reaction could read as changed.
        private static string Signature(Reaction r) { return JsonCanon.Of(new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 }, r); }
        internal void CommitEdits() { _ok.Focus(); }
        // These lists are owned here but float on the Form. Close them before
        // hiding an ancestor: effective VisibleChanged notifications alone do
        // not reliably describe a popup which was reparented out of this tree.
        internal void ClosePickers()
        {
            if (_thenPicker != null && !_thenPicker.IsDisposed) _thenPicker.Close();
            if (_macro != null) _macro.CloseList();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_capName != null) Relayout(); }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Disposing || IsDisposed) return;
            if (!Visible) ClosePickers();
            else if (_capName != null) Relayout();
        }
        internal double PreviewAspect { get { return _preview.PictureAspect; } }
        internal Size PreviewSize { get { return _preview.Size; } }

        private TextLabel Label(string text, bool wrap)
        {
            var l = Kit.Muted(this, text, Fonts.Small, 0, 0, Px(100), Px(16), wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft);
            l.Wrap = wrap;
            return l;
        }

        private IconButton Btn(string icon, string caption, ButtonRole role)
        {
            var b = new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control };
            Controls.Add(b);
            return b;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 3.5.4: the open list of macros has the keys (its Esc closes it).
            if (_macro.ListOpen || _thenPicker.Visible) return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == Keys.Escape && !_txtName.Focused) { if (Cancelled != null) Cancelled(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---- for the tests ----
        internal string PreviewTag { get { return _preview.Tag2; } }
        internal bool PreviewFromRecording { get { return _preview.FromRecording; } }
        internal string ChangeNote { get { return _changeNote; } }
        internal string MarkText { get { return _mark.Text; } }
        internal string SayText { get { return _say.Text; } }
        internal bool PickShown { get { return _extras.HasRecording; } }

        private void Say(string text) { _result.Text = text ?? ""; Relayout(); }

        private int Wrapped(TextLabel l, int w) { return string.IsNullOrEmpty(l.Text) ? 0 : Draw.MeasureWrappedHeight(l.Text, l.Font, w) + Px(2); }

        // A block's title and its line to the right edge.
        private int Section(TextLabel eyebrow, Divider line, int x, int y, int w)
        {
            int tw = Draw.MeasureText(eyebrow.Text, eyebrow.Font, eyebrow.LetterSpacing).Width + Px(4);
            eyebrow.Bounds = new Rectangle(x, y, tw, Px(16));
            line.Bounds = new Rectangle(x + tw + Px(8), y + Px(8), Math.Max(1, w - tw - Px(8)), 1);
            return y + Px(22);
        }

        private void Relayout()
        {
            if (_layoutBusy || _capName == null || ClientSize.Width <= 0) return;
            _layoutBusy = true;
            try
            {
            if (ClientSize.Width < Px(480)) { LayoutNarrow(); return; }
            bool previousSync = _syncing;
            _syncing = true;
            try
            {
                _where.SetItems("Perto do recorte", "Na tela toda"); _where.SelectedIndex = _r.Where == "all" ? 1 : 0;
                int clicksNow = _r.Clicks == null ? 0 : _r.Clicks.Count;
                _do.SetItems(_r.Act == "clicks" && clicksNow > 0 ? "Clicar em " + clicksNow + (clicksNow == 1 ? " ponto" : " pontos") : "Clicar", "Rodar macro", "Só olhar");
                _do.SelectedIndex = _r.Act == "macro" ? 1 : _r.Act == "none" ? 2 : 0;
            }
            finally { _syncing = previousSync; }
            _recognitionFold.Visible = _recoveryFold.Visible = false;
            foreach (Control c in new Control[] { _secWhere, _lineWhere, _where, _capMin, _score, _unitScore, _capStall, _stall, _stallHint }) c.Visible = true;
            _capRecoverLimit.Visible = _recoverLimit.Visible = _recoverHint.Visible = _r.StallAfterMinutes > 0;
            _mark.Wrap = false;
            int pad = Px(16), inner = Math.Max(Px(160), ClientSize.Width - pad * 2);
            int y = Px(12);   // 3.5.3: inside the body

            // Ligada and (3.5) Vale no fluxo todo, each over its switch, by the name.
            int onW = Px(76), evW = Draw.MeasureText(_capEverywhere.Text, _capEverywhere.Font, 0f).Width + Px(8);
            int nameW = inner - onW - evW - Px(16);
            _capEverywhere.Wrap = false;
            _capEverywhere.TextAlign = ContentAlignment.MiddleRight;
            _capName.Bounds = new Rectangle(pad, y, nameW, Px(16));
            _capOn.Bounds = new Rectangle(pad + inner - evW - onW, y, onW, Px(16));
            _capEverywhere.Bounds = new Rectangle(pad + inner - evW, y, evW, Px(16));
            y += Px(18);
            _txtName.Bounds = new Rectangle(pad, y, nameW, Px(32));
            _on.Bounds = new Rectangle(_capOn.Left, y + Px(4), Px(48), Px(24));
            _everywhere.Bounds = new Rectangle(pad + inner - Px(48), y + Px(4), Px(48), Px(24));
            y += Px(44);

            // The picture, and the ways to change it.
            y = Section(_secImage, _lineImage, pad, y, inner);
            int picW = Px(236), picH = Px(132);
            _preview.Bounds = new Rectangle(pad, y, picW, picH);
            int cx = pad + picW + Px(16), cw = inner - picW - Px(16);
            int cy = y;
            bool rec = _extras.HasRecording;
            if (rec) { _pick.Bounds = new Rectangle(cx, cy, cw, Px(34)); cy += Px(40); }
            _grab.Bounds = new Rectangle(cx, cy, cw, Px(34)); cy += Px(40);
            _test.Bounds = new Rectangle(cx, cy, cw, Px(30)); cy += Px(36);
            int nh = _changeNote.Length > 0 ? _changed.HeightFor(cw) : 0;
            if (nh > 0) { _changed.Bounds = new Rectangle(cx, cy, cw, nh); cy += nh + Px(6); }
            int h = nh > 0 ? 0 : Wrapped(_images, cw);
            _images.Visible = h > 0;
            _images.Bounds = new Rectangle(cx, cy, cw, Math.Max(Px(16), h));
            if (h > 0) cy += h + Px(4);
            if (_r.Images.Count > 1) { _onlyFirst.Bounds = new Rectangle(cx, cy, cw, Px(30)); cy += Px(34); }
            int picBottom = y + picH;
            if (_r.Images.Count > 1)
            {
                // 3.5.2: ‹ Imagem 2 de 3 ›, under the picture.
                int ay = picBottom + Px(6), aw = Px(34);
                _imgPrev.Bounds = new Rectangle(pad, ay, aw, Px(28));
                _imgNext.Bounds = new Rectangle(pad + picW - aw, ay, aw, Px(28));
                _imgAt.Bounds = new Rectangle(_imgPrev.Right + Px(4), ay, _imgNext.Left - Px(4) - _imgPrev.Right - Px(4), Px(28));
                picBottom = ay + Px(28);
            }
            y = Math.Max(picBottom, cy) + Px(14);

            // Where it is looked for, and how alike.
            y = Section(_secWhere, _lineWhere, pad, y, inner);
            int scoreW = Px(100), minW = Draw.MeasureText(_capMin.Text, _capMin.Font, 0f).Width + Px(6), unitW = Px(22);
            int whereW = inner - scoreW - minW - unitW - Px(22);
            _where.Bounds = new Rectangle(pad, y, whereW, Px(30));
            _capMin.Bounds = new Rectangle(_where.Right + Px(14), y, minW, Px(30));
            _score.Bounds = new Rectangle(_capMin.Right, y, scoreW, Px(30));
            _unitScore.Bounds = new Rectangle(_score.Right + Px(6), y, unitW, Px(30));
            y += Px(44);

            // What it does, and what comes after.
            y = Section(_secDo, _lineDo, pad, y, inner);
            int capW = Px(52);
            _capDo.Bounds = new Rectangle(pad, y, capW, Px(30));
            _do.Bounds = new Rectangle(pad + capW, y, inner - capW, Px(30));
            y += Px(36);
            if (_r.Act == "macro")
            {
                _capMacro.Bounds = new Rectangle(pad, y, capW, Px(32));
                _macro.Bounds = new Rectangle(pad + capW, y, inner - capW, Px(32));
                y += Px(38);
            }
            // 3.5.3: its wait before it acts, the hint beside the box.
            {
                int boxW = Px(104), hx = pad + capW + boxW + Px(10), hw = pad + inner - hx;
                int hh = Math.Max(Px(16), Wrapped(_waitHint, hw));
                _capWait.Bounds = new Rectangle(pad, y, capW, Px(30));
                _wait.Bounds = new Rectangle(pad + capW, y, boxW, Px(30));
                _waitHint.Bounds = new Rectangle(hx, y + Math.Max(0, (Px(30) - hh) / 2), hw, hh);
                y += Math.Max(Px(30), hh) + Px(6);
            }
            _capThen.Bounds = new Rectangle(pad, y, capW, Px(30));
            _then.Bounds = new Rectangle(pad + capW, y, inner - capW, Px(30));
            RefitThen();   // 3.5.6: the names whole, or the same choices in other words
            y += Px(38);
            // The opt-in progress guard belongs to this stage's known image,
            // not to a timer that clicks blindly. A recovery is taught in the
            // watch branch reached by this reaction.
            {
                int boxW = Px(104), hx = pad + capW + boxW + Px(10), hw = pad + inner - hx;
                int hh = Math.Max(Px(16), Wrapped(_stallHint, hw));
                _capStall.Bounds = new Rectangle(pad, y, capW, Px(30));
                _stall.Bounds = new Rectangle(pad + capW, y, boxW, Px(30));
                _stallHint.Bounds = new Rectangle(hx, y, hw, hh);
                y += Math.Max(Px(30), hh) + Px(6);
                if (_r.StallAfterMinutes > 0)
                {
                    hh = Math.Max(Px(16), Wrapped(_recoverHint, hw));
                    _capRecoverLimit.Bounds = new Rectangle(pad, y, capW, Px(30));
                    _recoverLimit.Bounds = new Rectangle(pad + capW, y, boxW, Px(30));
                    _recoverHint.Bounds = new Rectangle(hx, y, hw, hh);
                    y += Math.Max(Px(30), hh) + Px(6);
                }
            }
            h = Wrapped(_say, inner);
            _say.Bounds = new Rectangle(pad, y, inner, Math.Max(Px(16), h));
            y += Math.Max(Px(16), h) + Px(10);

            // What a test found, then the mark and the answer.
            h = Wrapped(_result, inner);
            _result.Visible = h > 0;
            _result.Bounds = new Rectangle(pad, y, inner, Math.Max(Px(16), h));
            if (h > 0) y += h + Px(8);
            // 3.5.3: the body as tall as what it holds, or as the screen
            // allows (then it scrolls); the answer's line always under it.
            int top = 0, footer = Px(10) + Px(34) + pad;
            int bodyH = Math.Min(y, Math.Max(Px(32), ClientSize.Height - top - footer));
            _body.Bounds = new Rectangle(0, top, ClientSize.Width, bodyH);
            _body.ContentHeight = y;
            _footLine.Bounds = new Rectangle(pad, top + bodyH, inner, 1);
            int fy = top + bodyH + Px(10);
            int bw = Px(100);
            int markW = inner - bw * 2 - Px(8) - Px(12);
            _mark.Bounds = new Rectangle(pad, fy, Math.Max(Px(20), markW), Px(34));
            _cancel.Bounds = new Rectangle(pad + inner - bw * 2 - Px(8), fy, bw, Px(34));
            _ok.Bounds = new Rectangle(pad + inner - bw, fy, bw, Px(34));
            int wanted = y + footer;
            if (wanted != WantedHeight) { WantedHeight = wanted; if (ContentSizeChanged != null) ContentSizeChanged(); }
            Invalidate();
            }
            finally { _layoutBusy = false; }
        }

        // The inspector uses a true one-column editor, not a resized dialog.
        // The same controls and validation are used by both hosts.
        private void LayoutNarrow()
        {
            int pad = Px(12), w = Math.Max(Px(160), ClientSize.Width - pad * 2 - Px(6)), y = Px(10);
            _capName.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
            _txtName.Bounds = new Rectangle(pad, y, w, Px(32)); y += Px(40);
            int half = (w - Px(8)) / 2;
            _capEverywhere.Wrap = true;
            _capEverywhere.TextAlign = ContentAlignment.MiddleRight;
            int stateCaptionH = Math.Max(Px(18), Wrapped(_capEverywhere, half));
            _capOn.Bounds = new Rectangle(pad, y, half, stateCaptionH);
            _capEverywhere.Bounds = new Rectangle(pad + w - half, y, half, stateCaptionH); y += stateCaptionH + Px(2);
            _on.Bounds = new Rectangle(pad, y, Px(48), Px(24));
            _everywhere.Bounds = new Rectangle(pad + w - Px(48), y, Px(48), Px(24)); y += Px(34);
            y = Section(_secImage, _lineImage, pad, y, w);
            int ph = Math.Max(Px(100), Math.Min(Px(160), w * 9 / 16));
            _preview.Bounds = new Rectangle(pad, y, w, ph); y += ph + Px(6);
            if (_r.Images.Count > 1)
            {
                _imgPrev.Bounds = new Rectangle(pad, y, Px(32), Px(28));
                _imgNext.Bounds = new Rectangle(pad + w - Px(32), y, Px(32), Px(28));
                _imgAt.Bounds = new Rectangle(_imgPrev.Right + Px(4), y, w - Px(72), Px(28)); y += Px(34);
            }
            foreach (var button in new[] { _pick, _grab, _test, _onlyFirst })
                if (button.Visible) { button.Bounds = new Rectangle(pad, y, w, Px(32)); y += Px(38); }
            int h = _changeNote.Length > 0 ? _changed.HeightFor(w) : 0;
            _changed.Bounds = new Rectangle(pad, y, w, h); if (h > 0) y += h + Px(6);
            h = h == 0 ? Wrapped(_images, w) : 0;
            _images.Visible = h > 0; _images.Bounds = new Rectangle(pad, y, w, h); if (h > 0) y += h + Px(8);
            bool wasSyncing = _syncing;
            _syncing = true;
            try
            {
                _where.SetItems("Perto", "Tela toda"); _where.SelectedIndex = _r.Where == "all" ? 1 : 0;
                _do.SetItems("Clicar", "Macro", "Só olhar"); _do.SelectedIndex = _r.Act == "macro" ? 1 : _r.Act == "none" ? 2 : 0;
            }
            finally { _syncing = wasSyncing; }
            _recognitionFold.Visible = true; _recognitionFold.Bounds = new Rectangle(pad, y, w, Px(32)); y += Px(38);
            _recognitionFold.Icon = _recognitionOpen ? Icons.Up : Icons.Chevron;
            foreach (Control c in new Control[] { _secWhere, _lineWhere }) c.Visible = false;
            foreach (Control c in new Control[] { _where, _capMin, _score, _unitScore }) c.Visible = _recognitionOpen;
            if (_recognitionOpen)
            {
                _where.Bounds = new Rectangle(pad, y, w, Px(30)); y += Px(36);
                int mw = Math.Min(Px(100), Draw.MeasureText(_capMin.Text, _capMin.Font, 0f).Width + Px(8));
                _capMin.Bounds = new Rectangle(pad, y, mw, Px(30));
                _score.Bounds = new Rectangle(pad + mw, y, Px(100), Px(30));
                _unitScore.Bounds = new Rectangle(_score.Right + Px(4), y, Px(22), Px(30)); y += Px(40);
            }
            y = Section(_secDo, _lineDo, pad, y, w);
            _capDo.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
            _do.Bounds = new Rectangle(pad, y, w, Px(30)); y += Px(38);
            if (_r.Act == "macro")
            {
                _capMacro.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
                _macro.Bounds = new Rectangle(pad, y, w, Px(32)); y += Px(40);
            }
            _capWait.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
            _wait.Bounds = new Rectangle(pad, y, Px(110), Px(30)); y += Px(34);
            h = Wrapped(_waitHint, w); _waitHint.Bounds = new Rectangle(pad, y, w, h); y += h + Px(10);
            _capThen.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
            _then.Bounds = new Rectangle(pad, y, w, Px(30)); RefitThen(); y += Px(40);
            _recoveryFold.Visible = true; _recoveryFold.Bounds = new Rectangle(pad, y, w, Px(32)); y += Px(38);
            _recoveryFold.Icon = _recoveryOpen ? Icons.Up : Icons.Chevron;
            foreach (Control c in new Control[] { _capStall, _stall, _stallHint }) c.Visible = _recoveryOpen;
            _capRecoverLimit.Visible = _recoverLimit.Visible = _recoverHint.Visible = _recoveryOpen && _r.StallAfterMinutes > 0;
            if (_recoveryOpen)
            {
                _capStall.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
                _stall.Bounds = new Rectangle(pad, y, Px(110), Px(30)); y += Px(34);
                h = Wrapped(_stallHint, w); _stallHint.Bounds = new Rectangle(pad, y, w, h); y += h + Px(10);
                if (_r.StallAfterMinutes > 0)
                {
                    _capRecoverLimit.Bounds = new Rectangle(pad, y, w, Px(18)); y += Px(20);
                    _recoverLimit.Bounds = new Rectangle(pad, y, Px(110), Px(30)); y += Px(34);
                    h = Wrapped(_recoverHint, w); _recoverHint.Bounds = new Rectangle(pad, y, w, h); y += h + Px(10);
                }
            }
            h = Wrapped(_say, w); _say.Bounds = new Rectangle(pad, y, w, h); y += h + Px(8);
            h = Wrapped(_result, w); _result.Visible = h > 0; _result.Bounds = new Rectangle(pad, y, w, h); if (h > 0) y += h + Px(8);
            _mark.Wrap = true;
            int mh = Math.Max(Px(18), Wrapped(_mark, w)), footer = Px(10) + mh + Px(44) + pad;
            int bodyH = Math.Max(Px(32), ClientSize.Height - footer);
            _body.Bounds = new Rectangle(0, 0, ClientSize.Width, bodyH); _body.ContentHeight = y;
            _footLine.Bounds = new Rectangle(pad, bodyH, w, 1);
            _mark.Bounds = new Rectangle(pad, bodyH + Px(10), w, mh);
            int bw = (w - Px(8)) / 2;
            _cancel.Bounds = new Rectangle(pad, _mark.Bottom + Px(4), bw, Px(32));
            _ok.Bounds = new Rectangle(_cancel.Right + Px(8), _cancel.Top, bw, Px(32));
            int wanted = y + footer;
            if (wanted != WantedHeight) { WantedHeight = wanted; if (ContentSizeChanged != null) ContentSizeChanged(); }
            Invalidate();
        }

        private void Sync()
        {
            _syncing = true;
            try
            {
                if (_txtName.Text != _r.Name) _txtName.Text = _r.Name;
                _on.Checked = !_r.Off;
                bool has = _r.HasImage, rec = _extras.HasRecording;
                _shown = _r.Images.Count == 0 ? 0 : Math.Max(0, Math.Min(_shown, _r.Images.Count - 1));
                _preview.Shown = _shown;
                _preview.Set(_r, _photo, _photoMs);
                bool several = _r.Images.Count > 1;
                _imgPrev.Visible = _imgNext.Visible = _imgAt.Visible = several;
                _imgAt.Text = several ? "Imagem " + (_shown + 1) + " de " + _r.Images.Count : "";
                _grab.Caption = several ? "Trocar esta, no jogo" : "Capturar no jogo";
                _pick.Caption = several ? "Trocar esta, da gravação" : "Escolher na gravação";
                _pick.Visible = rec;
                _grab.Role = ButtonRole.Neutral;   // 3.5.15: Aplicar is the one accent
                _test.Enabled = has;
                bool clicks = _r.Act == "clicks";
                _images.Text = _r.Images.Count > 1 ? "Tem " + _r.Images.Count + " imagens: vale qualquer uma. Trocar esta (no jogo ou da gravação) e Remover esta mudam só a que está à mostra."
                             : !rec ? "Este fluxo não tem gravação. Com uma, você escolhe a imagem nas fotos, com calma: Gravar uma rodada, na página."
                             : !has ? "Escolha a tela numa foto da gravação, com calma, ou capture do jogo agora."
                             : clicks ? "As duas trocam a imagem. O recorte e o clique de agora vêm junto, para você ajustar."
                             : "As duas trocam a imagem. O recorte de agora vem junto, para você ajustar.";
                _changed.Text = _changeNote;
                _changed.Visible = _changeNote.Length > 0;
                _onlyFirst.Visible = _r.Images.Count > 1;
                _where.SelectedIndex = _r.Where == "all" ? 1 : 0;
                _score.Value = Math.Max(StepFind.MinMinScore, Math.Min(99, _r.MinScore));
                _wait.Value = Math.Max(0, Math.Min(Flow.MaxWaitMs, _r.ActDelayMs));
                _stall.Value = Math.Max(0, Math.Min(120, _r.StallAfterMinutes));
                // A flow imported from a PC must still allow turning its
                // recovery off after the principal was changed to emulador.
                _stall.Enabled = true;
                bool recovering = _r.StallAfterMinutes > 0;
                _capRecoverLimit.Visible = _recoverLimit.Visible = _recoverHint.Visible = recovering;
                _recoverLimit.Value = Math.Max(1, Math.Min(30, _r.RecoveryMaxMinutes));
                int n = _r.Clicks == null ? 0 : _r.Clicks.Count;
                _do.Items[0] = clicks && n > 0 ? (n == 1 ? "Clicar em 1 ponto" : "Clicar em " + n + " pontos") : "Clicar";
                _do.SelectedIndex = _r.Act == "macro" ? 1 : _r.Act == "none" ? 2 : 0;
                _do.Invalidate();
                _macro.Visible = _capMacro.Visible = _r.Act == "macro";
                int chosen = 0;
                for (int i = 0; i < _macros.Count; i++)
                    if (string.Equals(FlowLibrary.MacroFileOf(_macros[i].Path), _r.Macro, StringComparison.OrdinalIgnoreCase)) chosen = i + 1;
                _macro.SelectedIndex = chosen;
                // 3.5: Depois' choices where it lives now, Passa para, Vale no fluxo todo.
                var place = PlaceNow();
                int then;
                _thenOptions = ThenOptionsHere(place, out then, ThenPlain(place));
                _then.SetItems(_thenOptions.ConvertAll(x => x.Value).ToArray());
                _then.SelectedIndex = then;
                _then.Invalidate();
                _everywhere.Checked = _r.Everywhere;
                _say.Text = ReactionCard.SayFor(_r, place, _extras.HasRecording)
                          + (_r.Everywhere ? " Vale no fluxo todo: é olhada em todos os macros do fluxo, antes das reações deles (menos na ramificação que ela mesma abre)." : "")
                          + (recovering ? " Recuperação: ensine nesta espera uma imagem para cada clique permitido e outra imagem do lobby para voltar ao principal sem clicar. Se nada reconhecer, o fluxo para." : "");
                _say.ForeColor = _r.IsBad || FlowsPage.Missing(_r).Length > 0 ? T.Warning : T.TextSecondary;
                SyncMark();
            }
            finally { _syncing = false; }
            Relayout();
        }

        // 3.5: where it lives with Vale no fluxo todo as it is now: as the
        // page said (unchanged), among the globals (turned on), or the main's
        // own (turned off); and the macro it passes to, as chosen here.
        private ReactionPlace PlaceNow()
        {
            var p = _extras.Place ?? ReactionPlace.InMain(_extras.MainName, _number, _number);
            ReactionPlace q = p;
            if (_r.Everywhere != p.Global)
            {
                q = new ReactionPlace { Here = _extras.MainName ?? "", Global = _r.Everywhere, Number = p.Number, Count = p.Count };
                if (_r.Everywhere) q.Backs.Add(new KeyValuePair<string, string>("", string.IsNullOrEmpty(_extras.MainName) ? "principal" : _extras.MainName));
            }
            else
            {
                q = new ReactionPlace { Here = p.Here, HereWatch = p.HereWatch, Global = p.Global, Path = p.Path, Number = p.Number, Count = p.Count };
                q.Backs.AddRange(p.Backs);
            }
            var n = _r.Next;
            if (n != null)
            {
                q.NextWatch = n.IsWatch;
                q.NextName = n.IsWatch || string.IsNullOrEmpty(n.Macro) ? "" : System.IO.Path.GetFileNameWithoutExtension(n.Macro);
                var path = q.NextName.Length > 0 ? FlowLibrary.MacroPath(n.Macro) : null;
                q.NextMissing = q.NextName.Length > 0 && (path == null || !System.IO.File.Exists(path));
                q.NextOnce = !n.IsWatch && n.Once;
                q.NextReactions = p.NextReactions < 0 ? n.Reactions.FindAll(x => !x.Off && x.StallAfterMinutes >= 0 && x.IsReady).Count : p.NextReactions;
            }
            return q;
        }

        // The window's Depois: the card's. 3.5.4: the macro it passes to on a
        // line of its own, and "Passa para outro macro ▶", which opens the list
        // of Trocar (it listed each macro by its name); what the file has (none
        // chosen, gone) is shown as it is.
        private List<KeyValuePair<string, string>> ThenOptionsHere(ReactionPlace place, out int chosen)
        {
            return ThenOptionsHere(place, out chosen, false);
        }

        // 3.5.6: `plain`: the same choices without the macros' names, when the
        // box has no room for them whole (they were cut at 18 letters).
        private List<KeyValuePair<string, string>> ThenOptionsHere(ReactionPlace place, out int chosen, bool plain)
        {
            int ignored;
            var list = new List<KeyValuePair<string, string>>();
            var node = _r.Then == "switch" ? _r.Next : null;
            foreach (var o in ReactionCard.ThenOptions(_r, place, out ignored, plain))
            {
                // 3.5.4: "Espera a próxima reação", on its own line as on the card.
                if (o.Key == "watch") { list.Add(new KeyValuePair<string, string>("switch:watch", o.Value)); continue; }
                if (o.Key != "switch") { list.Add(o); continue; }
                if (node != null && !node.IsWatch)
                    list.Add(new KeyValuePair<string, string>("switch:" + (node.Macro ?? ""), string.IsNullOrEmpty(node.Macro) ? "Passa para outro macro (a escolher) ▶"
                             : "Passa para o " + (plain ? "macro escolhido" : System.IO.Path.GetFileNameWithoutExtension(node.Macro)) + " ▶"));
                list.Add(new KeyValuePair<string, string>("switch:pick", "Passa para outro macro ▶"));
            }
            string now = _r.Then == "back" ? "back:" + (_r.BackTo ?? "")
                       : node != null ? "switch:" + (node.IsWatch ? "watch" : node.Macro ?? "") : _r.Then;
            chosen = Math.Max(0, list.FindIndex(x => string.Equals(x.Key, now, StringComparison.OrdinalIgnoreCase)));
            return list;
        }

        // 3.5.6: whether the Depois has no room for the macros' names whole
        // (its box: the row's width; before the first layout, the names).
        private bool ThenPlain(ReactionPlace place)
        {
            if (_then.Width <= 0) return false;
            int ignored, w = 0;
            foreach (var o in ThenOptionsHere(place, out ignored, false)) w = Math.Max(w, Draw.MeasureText(o.Value, Fonts.Body, 0f).Width);
            return w + Dp.Of(_then, 34) > _then.Width;
        }

        // After the box took its width: the choices again when their words change.
        private void RefitThen()
        {
            if (_r == null || _thenOptions == null || _thenOptions.Count == 0) return;
            var place = PlaceNow();
            int then;
            var want = ThenOptionsHere(place, out then, ThenPlain(place));
            if (want.Count == _thenOptions.Count && want.TrueForAll(x => _thenOptions.Exists(y => y.Key == x.Key && y.Value == x.Value))) return;
            int keep = _then.SelectedIndex;
            string key = keep >= 0 && keep < _thenOptions.Count ? _thenOptions[keep].Key : null;
            bool was = _syncing;
            _syncing = true;
            try
            {
                _thenOptions = want;
                _then.SetItems(want.ConvertAll(x => x.Value).ToArray());
                int at = key == null ? -1 : want.FindIndex(x => x.Key == key);
                _then.SelectedIndex = at >= 0 ? at : then;
                _then.Invalidate();
            }
            finally { _syncing = was; }
        }

        // For the tests: what each option of Depois chooses.
        internal List<string> ThenValues { get { return _thenOptions.ConvertAll(x => x.Key); } }
        internal MacroPicker ThenPicker { get { return _thenPicker; } }

        // 3.5.4: which macro it passes to, in the list of Trocar (the main's
        // kind, as Passa para on the card); none chosen, the Depois is as it was.
        private void OpenThenList()
        {
            var node = _r.Then == "switch" ? _r.Next : null;
            _thenPicker.ApplyTheme(T);
            _thenPicker.ReturnFocus = _then;
            MacroField.GroupUnder(_thenPicker, _extras.FlowPath);
            string kind = _extras.MainKind == "desktop" || _extras.MainKind == "emulator" ? _extras.MainKind : "recording";
            MacroField.Show(_thenPicker, _then, _macros, kind, node != null && !node.IsWatch ? FlowLibrary.MacroPath(node.Macro) : null,
                            "Passa para qual macro", false, null);
        }

        // Whether a rehearsal vouches for it as it is now.
        private void SyncMark()
        {
            if (_r.IsChecked) { _mark.Text = "✓ conferida no último ensaio"; _mark.ForeColor = T.Success; }
            else if (_r.IsBad) { _mark.Text = "⚠ viu errado no último ensaio"; _mark.ForeColor = T.Warning; }
            else if (_wasChecked) { _mark.Text = _imageChanged ? "⚠ a imagem mudou: ensaie de novo" : "⚠ mudou desde o ensaio: ensaie de novo"; _mark.ForeColor = T.Warning; }
            else if (_r.Off) { _mark.Text = "desligada: o fluxo não olha por ela"; _mark.ForeColor = T.Muted; }
            else { _mark.Text = "ainda não ensaiada"; _mark.ForeColor = T.Muted; }
        }

        private string NameNow { get { return string.IsNullOrEmpty(_r.Name) ? "reação" : _r.Name; } }

        // What changed in the picture, in words (and that nothing is saved yet).
        private string Changed(string from)
        {
            var im = _r.Images[0];
            int n = _r.Act == "clicks" && _r.Clicks != null ? _r.Clicks.Count : 0;
            string clicks = _r.Act == "clicks" ? (n == 1 ? " e 1 clique" : " e " + n + " cliques") : _r.Act == "none" ? ", só olhando (sem clique)" : "";
            return "Imagem nova, " + from + ": recorte " + im.W + " × " + im.H + clicks + ". Nada foi gravado ainda: Aplicar guarda, Cancelar desfaz.";
        }

        // "Capturar no jogo": a new picture of the game now (and the clicks for
        // a reaction that clicks), with the cut and the clicks of before to adjust.
        private void Grab()
        {
            if (_capture == null) { Say("A captura não está disponível aqui."); return; }
            if (_r.Images.Count > 1) { GrabShown(); return; }   // 3.5.2
            bool clicks = _r.Act == "clicks";
            string name = NameNow;
            var req = new CaptureRequest
            {
                Title = "Capturar no jogo · " + name,
                Owner = name,
                Purpose = "imagem nova, do jogo",
                What = "a tela de " + name,
                Looker = "a reação",
                WantClicks = clicks,
                MaxClicks = Flow.MaxClicks,
                ClickInsideCut = false,
                NeedClicks = clicks
            };
            // The cut and the clicks there were, to adjust instead of redoing,
            // and the picture of now, to know which screen to wait for.
            if (_r.HasImage)
            {
                var im = _r.Images[0];
                req.StartCut = new Rectangle(im.X, im.Y, im.W, im.H);
                req.StartRef = new Size(im.RefW, im.RefH);
                try { req.Current = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide); } catch { req.Current = null; }
                if (clicks && _r.Clicks.Count > 0 && _r.ClickRefW == im.RefW && _r.ClickRefH == im.RefH)
                {
                    req.StartClicks = new List<Point>();
                    foreach (var c in _r.Clicks) req.StartClicks.Add(new Point(c.X, c.Y));
                }
            }
            string why;
            var res = _capture(req, out why);
            if (res == null) { if (why != null) Say(why); return; }
            string warn;
            var image = ImageFrom(res.Frame, res.Cut, out warn);
            if (image == null) { Say(warn); return; }
            _r.Images = new List<ReactionImage> { image };
            // Taken in the game now: from no photo of the recording (it said
            // "foto de 1:14" and the card drew the new cut on that old photo).
            _r.SourceRecording = "";
            _r.SourceMs = -1;
            _photo = null;
            _photoMs = -1;
            if (clicks)
            {
                _r.Clicks = new List<ReactionClick>();
                foreach (var p in res.Clicks) _r.Clicks.Add(new ReactionClick { X = p.X, Y = p.Y, DelayAfterMs = 800 });
                _r.ClickRefW = res.Frame.Width;
                _r.ClickRefH = res.Frame.Height;
            }
            _imageChanged = true;
            _preview.ForceTag = "capturada no jogo · agora";
            _changeNote = Changed("do jogo, agora");
            Say("");
            Sync();
        }

        // 3.5.2: "Trocar esta, no jogo": a new picture in place of the one shown
        // (the others and what the reaction does stay).
        private void GrabShown()
        {
            int k = _shown;
            string name = NameNow;
            var im = _r.Images[k];
            var req = new CaptureRequest
            {
                Title = "Trocar a imagem " + (k + 1) + " · " + name,
                Owner = name,
                Purpose = "a imagem " + (k + 1) + " de " + _r.Images.Count + ", do jogo",
                What = "a tela de " + name,
                Looker = "a reação",
                WantClicks = false,
                StartCut = new Rectangle(im.X, im.Y, im.W, im.H),
                StartRef = new Size(im.RefW, im.RefH)
            };
            try { req.Current = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide); } catch { req.Current = null; }
            string why;
            var res = _capture(req, out why);
            if (res == null) { if (why != null) Say(why); return; }
            string warn;
            var image = ImageFrom(res.Frame, res.Cut, out warn);
            if (image == null) { Say(warn); return; }
            _r.Images[k] = image;
            if (k == 0)
            {
                // The recording's photo was the first picture's.
                _r.SourceRecording = "";
                _r.SourceMs = -1;
                _photo = null;
                _photoMs = -1;
            }
            _imageChanged = true;
            Say("A imagem " + (k + 1) + " foi trocada por uma do jogo, agora. As outras continuam.");
            Sync();
        }

        // 3.5.2: "Remover esta imagem": the one shown goes (one always stays).
        private void RemoveShownImage()
        {
            if (_r.Images.Count < 2) return;
            int k = Math.Max(0, Math.Min(_shown, _r.Images.Count - 1));
            _r.Images.RemoveAt(k);
            if (k == 0)
            {
                // The recording's photo was the first picture's: not the new first's.
                _r.SourceRecording = "";
                _r.SourceMs = -1;
                _photo = null;
                _photoMs = -1;
            }
            _shown = Math.Min(k, _r.Images.Count - 1);
            _imageChanged = true;
            Say(_r.Images.Count == 1 ? "A imagem " + (k + 1) + " saiu: fica uma." : "A imagem " + (k + 1) + " saiu: ficam " + _r.Images.Count + ".");
            Sync();
        }

        // For the tests.
        internal int ShownImage { get { return _shown; } }
        internal string ImageAtText { get { return _imgAt.Text; } }
        internal string GrabCaption { get { return _grab.Caption; } }
        internal string PickCaption { get { return _pick.Caption; } }
        internal Reaction Working { get { return _r; } }

        // "Escolher na gravação": the recording opens where the picture came
        // from, with its cut and clicks; what is chosen there comes back here.
        private void Pick()
        {
            if (_extras.Pick == null) { Say("A gravação não está disponível aqui."); return; }
            string why;
            ReactionPick got;
            // 3.5.2: of several pictures, the recording gets only the one on show,
            // and what comes back takes its place (the others stay).
            int k = _r.Images.Count > 1 ? _shown : -1;
            var working = FlowsPage.Clone(_r);
            if (k >= 0) working.Images = new List<ReactionImage> { _r.Images[k] };
            try { got = _extras.Pick(working, FindForm() != null ? (IWin32Window)FindForm() : this, out why); }
            catch (Exception ex) { got = null; why = "Não consegui abrir a gravação: " + ex.Message; }
            if (got == null || got.Image == null) { if (why != null) Say(why); return; }
            bool one = FlowsPage.PutImage(_r, got.Image, k);
            // 3.5.1: what it does, as chosen in the recording's second step
            // (the Ação there); one that did not say: clicks marked make it
            // click, none and it only looks (a macro stays a macro).
            string act = got.Act == "clicks" || got.Act == "macro" || got.Act == "none" ? got.Act
                       : got.Clicks.Count > 0 ? "clicks" : _r.Act == "macro" ? "macro" : "none";
            if (act == "clicks")
            {
                _r.Act = "clicks";
                _r.Clicks = new List<ReactionClick>(got.Clicks);
                _r.ClickRefW = got.ClickRefW;
                _r.ClickRefH = got.ClickRefH;
            }
            else
            {
                _r.Act = act;
                if (act == "macro" && !string.IsNullOrEmpty(got.Macro)) _r.Macro = got.Macro;
                _r.Clicks = new List<ReactionClick>();
            }
            if (!one || k == 0)   // the recording's photo is the first picture's
            {
                _r.SourceRecording = got.SourceRecording ?? "";
                _r.SourceMs = got.SourceMs;
                _photo = got.Photo;
                _photoMs = got.SourceMs;
            }
            _imageChanged = true;
            _preview.ForceTag = null;
            _changeNote = one ? "A imagem " + (k + 1) + " foi trocada pela da foto de " + MainForm.TakeClock(got.SourceMs) + " da gravação. As outras continuam. Nada foi gravado ainda: Aplicar guarda, Cancelar desfaz."
                              : Changed("da foto de " + MainForm.TakeClock(got.SourceMs) + " da gravação");
            Say("");
            Sync();
        }

        // A reaction's picture cut out of a frame of the game; null with why not.
        internal static ReactionImage ImageFrom(Pixels frame, Rectangle cut, out string why)
        {
            // Only what is on the picture (a cut kept from a bigger photo of the
            // same recording): the picture and its place say the same.
            if (frame != null) cut = Rectangle.Intersect(cut, new Rectangle(0, 0, frame.Width, frame.Height));
            why = CaptureSession.CutProblem(frame, cut);
            if (why != null) return null;
            var px = frame.Crop(cut);
            var image = new ReactionImage
            {
                Png = px.ToPngBase64(),
                X = cut.X, Y = cut.Y, W = cut.Width, H = cut.Height,
                RefW = frame.Width, RefH = frame.Height
            };
            if (!image.Valid()) { why = "Essa imagem não serve. Capture de novo com um recorte menor."; return null; }
            return image;
        }

        private void TestNow()
        {
            if (!_r.HasImage) return;
            string why = null;
            var view = _view != null ? _view(out why) : null;
            if (view == null) { Say(_view == null ? "Não dá para ver o jogo daqui." : why); return; }
            var tested = FlowsPage.Clone(_r);
            Pixels pic;
            Point origin;
            if (!(view is DesktopGameView))
            {
                // The emulator's picture comes over ADB (a few seconds at times):
                // off the window's thread, the window keeps answering.
                _test.Enabled = false;
                Say("Olhando a tela do jogo...");
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    Pixels p = null;
                    Point o = Point.Empty;
                    bool got;
                    try { got = view.Grab(out p, out o); } catch { got = false; }
                    try { BeginInvoke((Action)delegate { if (IsDisposed) return; _test.Enabled = true; TestOn(tested, got ? p : null); }); }
                    catch (InvalidOperationException) { }
                });
                return;
            }
            if (!CleanGrab.Grab(view, out pic, out origin)) pic = null;
            TestOn(tested, pic);
        }

        private void TestOn(Reaction r, Pixels pic)
        {
            if (pic == null) { Say("Não consegui a imagem do jogo agora. Deixe-o aberto e visível."); return; }
            var look = Player.LookFor(FlowRunReaction.LookOnly(r), pic, null);
            if (look.Unusable) { Say("Não foi possível comparar nesta janela. Confira o formato e a escala ou capture o recorte novamente."); return; }
            Say((look.Found
                ? "Imagem encontrada · " + look.Score + "% de semelhança. Este teste só compara a imagem. A etapa, a prioridade e as esperas determinam quando a reação pode agir." +
                  (r.Off ? " Esta reação está desligada." : "") +
                  (r.Act == "clicks" && r.Where == "all" ? " O clique permanece no ponto gravado." : "")
                : "Não achei na tela de agora (o mais parecido ficou em " + look.Score + "%; o mínimo é " + r.MinScore + "%). " +
                  "Deixe a tela aparecer e teste de novo.") +
                (look.Partial ? " Algumas imagens não puderam ser comparadas nesta janela." : ""));
        }

        private void Accept()
        {
            CommitEdits();
            _r.Name = Flow.Clean(_txtName.Text, 60);
            if (_r.StallAfterMinutes == -1) _r.Off = true;
            if (_r.StallAfterMinutes > 0 && _extras.MainKind == "emulator")
            { Say("A recuperação por progresso é apenas para Tela do PC nesta versão."); return; }
            if (_r.StallAfterMinutes > 0 && (_r.Everywhere || _r.Act != "none" || _r.Then != "switch" || _r.Next == null || !_r.Next.IsWatch))
            {
                Say("Para usar Se travar: deixe esta reação nesta caixa (não no fluxo todo), escolha Faz: Só olhar e Depois: Passa para uma espera. Então ensine as imagens de recuperação nessa espera.");
                return;
            }
            string warn;
            _r.Sanitize(out warn);
            Result = _r;
            if (Accepted != null) Accepted(FlowsPage.Clone(Result));
        }

        protected override void Dispose(bool disposing)
        {
            // This draft owns Depois's picker even after MacroField.Show has
            // reparented it to the Form. The Form may outlive this editor.
            // Dispose closes/removes the picker and its message filter without
            // firing Closed/Sync on an editor that is being discarded.
            if (disposing && !_thenPicker.IsDisposed)
            {
                _thenPicker.ReturnFocus = null;
                _thenPicker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

