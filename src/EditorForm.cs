using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // Step editor: a list of everything recorded, editable in place, with
    // "test this one" and "show me where it lands" so a step can be fixed
    // without re-recording the whole macro.
    public partial class EditorForm : ChromeForm
    {
        public bool Changed { get; private set; }
        // MainForm edits a clone and only commits it when this is true. Keeping
        // acceptance separate from Changed makes X, Escape and Cancel real
        // cancellation paths instead of accidental saves.
        public bool Accepted { get; private set; }
        // Where a step added by hand starts when there is no live picture to
        // centre it on (a window-relative macro edited with the game closed).
        public Rectangle NewStepArea { get; set; }
        // True when NewStepArea is the box around the steps (fixed positions,
        // game closed: no window to centre on), not the game's window. The
        // hint said "no meio do jogo" for it; with one step, the new one lands on it.
        public bool NewStepAmongSteps { get; set; }

        // Where every step must stay for the macro to be saved (the game
        // window); empty when the caller checks nothing. Checked before
        // Salvar closes the editor, so a point typed outside is pointed out
        // here instead of the whole edit being lost after the window closes.
        public Rectangle AllowedArea { get; set; }

        // The first step outside `area` (-1: none), with the caller's rule:
        // a step's point, and a drag's end too.
        internal static int FirstStepOutside(IList<Step> steps, Rectangle area)
        {
            if (area.IsEmpty || steps == null) return -1;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s == null || s.IsKey) continue;   // a key is never outside the game
                if (!area.Contains(s.X, s.Y)) return i;
                if (s.KindValue == StepKind.Swipe && !area.Contains(s.X2, s.Y2)) return i;
            }
            return -1;
        }

        private bool StepsInsideOrSay()
        {
            int bad = FirstStepOutside(_macro.Steps, AllowedArea);
            if (bad < 0) return true;
            list.SelectedIndex = bad;
            FillFields();
            if (_visualMode)
            {
                // The list and its hint are hidden while editing on the game,
                // and a point off the game cannot be dragged back: the reason
                // goes to the palette's own line and says the way out. The map
                // follows the new selection too: with "Só este" it kept showing
                // the old step while the palette counted the bad one.
                RefreshVisualOverlay();
                lblVisualHint.Text = "O passo " + (bad + 1) + " está fora do jogo. Use Voltar e ajuste X e Y dele antes de salvar.";
            }
            else lblHint.Text = "O passo " + (bad + 1) + " ficou fora da janela do jogo. Ajuste X e Y antes de salvar.";
            return false;
        }

        private readonly Macro _macro;
        private readonly IMacroInput _input;
        private readonly OverlayForm _overlay;
        private Theme _theme;
        private readonly Func<RenderSurface> _locate;
        private readonly Settings _settings;
        private readonly string _testUnavailableReason;
        private bool _closeConfirmed;   // the discard question was already answered for this close
        private bool _editorResourcesReleased;
        private readonly List<Control> _visualControls = new List<Control>();
        private readonly Dictionary<Control, bool> _normalVisibility = new Dictionary<Control, bool>();
        private Control _keyboardBeforeMap;   // where the keyboard goes back to when the map closes
        private bool _syncing;
        private bool _visualMode;
        private bool _visualAll = true;
        private bool _restoreTopMost;
        private Rectangle _editorBounds;
        private RenderSurface _visualSurface;
        private Form _steppedAside;   // the main window, out of the way while the map is up
        private bool _ownerHidden;    // hidden instead of cloaked (no cloaking on this system)
        private IDisposable _testRun;
        // MainForm owns both the global stop key and the live ADB target.
        // The success callback hands back a release action for that target.
        internal Action<Step, Func<bool>, Action<string, Action>> PrepareEmulatorTest;
        internal Action EndTestKeys;
        internal bool TestBusy { get; private set; }

        // "Mostrar" is a switch. While it is on, each step clicked in the
        // list puts its path on screen or takes it off: 1, 2 and 3 together,
        // or just 4 and 5. Kept by the steps themselves, so moving, adding
        // or removing steps does not scramble the choice.
        private bool _showMode;
        private readonly List<Step> _shown = new List<Step>();

        // Why the map cannot appear when the editor opened without the game
        // as it was recorded (set by the main window). "Not found" alone sent
        // people looking for a window that was open all along.
        public string OfflineReason;

        // Which macro is open here, as the main window names it (slot, name
        // and mode). With two slots the dialog looked the same for both, and
        // its refusals ("the game window is another size") were read against
        // the wrong game. Empty: the plain title, as with a single macro.
        private string _macroLabel = "";
        public string MacroLabel
        {
            get { return _macroLabel; }
            set
            {
                _macroLabel = value ?? "";
                Text = StepsTitle;
                if (!_visualMode) Bar.Title = StepsTitle;
            }
        }

        private string StepsTitle
        {
            get { return _macroLabel.Length > 0 ? "Passos · " + _macroLabel : "Passos do macro"; }
        }

        // Set by the main window when the editor opened without the game:
        // looks for it again, as it did when the editor opened. Null: found,
        // and the steps are now where the map needs them; otherwise why not.
        public Func<string> RetryOnline;

        // Set by the main window: a capture over this macro's game, and its
        // picture now ("Procurar este botão"). Null: not available.
        internal CaptureFunc CaptureGame;
        internal ViewFunc GameView;
        private int _testGeneration;
        private System.Windows.Forms.Timer _surfaceWatch;

        private StepList list;
        private TextLabel lblHint, lblTitle, lblKind, capX, capY, capX2, capY2, capDur, capDelay;
        private Segmented segKind;
        private Stepper stX, stY, stX2, stY2, stDur, stDelay;
        private IconButton btnTest, btnShow, btnUp, btnDown, btnDelete, btnAdd, btnShowAll, btnCancel, btnClose, btnFind;
        private IconButton btnVisualBack, btnVisualPrev, btnVisualNext, btnVisualAdd, btnVisualScope, btnVisualUndo, btnVisualCancel, btnVisualSave;
        private TextLabel lblVisualStep, lblVisualHint;
        private readonly Stack<UndoState> _undo = new Stack<UndoState>();
        private UndoState _dragUndo;   // taken when a marker is grabbed, kept if the drop is accepted
        private bool _undoing;
        // The arrows on the map: one Desfazer step for a run of presses on
        // the same marker (held, the key repeats 30 times a second), not one
        // per pixel.
        private bool _nudging;
        private int _nudgeIdx = -1;
        private UndoState _nudgeUndo;

        private sealed class UndoState
        {
            public readonly List<Step> Steps;
            public readonly int Selected;
            public UndoState(List<Step> steps, int selected) { Steps = steps; Selected = selected; }
        }

        public EditorForm(Macro macro, IMacroInput input, OverlayForm overlay, Theme theme, Settings settings,
                          Func<RenderSurface> locate, string testUnavailableReason = null)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _macro = macro;
            _input = input;
            _overlay = overlay;
            _theme = theme;
            _settings = settings;
            _locate = locate;
            _testUnavailableReason = testUnavailableReason;
            Build();
            ApplyChrome(theme, settings);
            list.Steps = _macro.Steps;
            list.Reload();
            if (_macro.Steps.Count > 0) list.SelectedIndex = 0;
            FillFields();
            if (_input == null && !string.IsNullOrEmpty(_testUnavailableReason))
                lblHint.Text = _testUnavailableReason;
            FadeInOnShow();
        }

        // ------------------------------------------------------------------

        // The editor is drawn in pixels at 100%. Every size and place goes
        // through here, so at 125% or 150% the boxes grow with the text: the
        // AutoScale that ChromeForm turns on runs while the window is still
        // empty and never reached these controls, and the columns, fields and
        // "Pausa depois (ms)" came out cut.
        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private void Build()
        {
            Text = "Passos do macro";
            ClientSize = new Size(Px(720), Px(610));
            ShowInTaskbar = false;
            KeyPreview = true;
            Bar.Title = "Passos do macro";
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = false;

            list = new StepList { Location = new Point(Px(16), Px(52)), Size = new Size(Px(436), Px(502)) };
            list.SelectionChanged += delegate
            {
                if (TestBusy) CancelTest(false);
                FillFields();
                if (_showMode && !_visualMode) ShowChosen();   // the selected one stands out on the map
            };
            list.RowClicked += delegate(int i) { ToggleShown(i); };
            list.RowShown = delegate(int i) { return _showMode && i >= 0 && i < _macro.Steps.Count && _shown.Contains(_macro.Steps[i]); };
            Controls.Add(list);
            lblHint = Kit.Muted(this, "Mostrar destaca os passos no mapa. O teste envia um toque ou uma tecla real ao emulador.",
                Fonts.Small, Px(16), Px(562), Px(436), Px(32), ContentAlignment.TopLeft);

            int x = Px(468), w = Px(236), x2 = Px(468 + 122), half = Px(114);
            lblTitle = Kit.Text(this, "Passo", Fonts.Heading, x, Px(50), Px(110), Px(26), ContentAlignment.MiddleLeft);
            lblKind = Kit.Eyebrow(this, "", Px(468 + 112), Px(57), Px(120));
            lblKind.Height = Px(14);

            segKind = new Segmented { Location = new Point(x, Px(84)), Size = new Size(w, Px(30)), Stretch = true };
            segKind.SetItems("Clique", "Arrastar", "Segurar");
            segKind.SelectedIndexChanged += delegate { ApplyFields(); };
            Controls.Add(segKind);

            capX = Kit.Muted(this, "X", Fonts.Small, x, Px(124), half, Px(14), ContentAlignment.MiddleLeft);
            capY = Kit.Muted(this, "Y", Fonts.Small, x2, Px(124), half, Px(14), ContentAlignment.MiddleLeft);
            // Desktop coordinates belong to the whole virtual screen. A monitor
            // placed to the left/above the primary one has negative coordinates,
            // and wide multi-monitor layouts can easily pass 4000 px. Keep the
            // full integer range here so merely opening the editor and changing
            // another field can never clamp an imported/recorded position.
            stX = Field(x, Px(140), int.MinValue, int.MaxValue, 1);
            stY = Field(x2, Px(140), int.MinValue, int.MaxValue, 1);
            capX2 = Kit.Muted(this, "X final", Fonts.Small, x, Px(180), half, Px(14), ContentAlignment.MiddleLeft);
            capY2 = Kit.Muted(this, "Y final", Fonts.Small, x2, Px(180), half, Px(14), ContentAlignment.MiddleLeft);
            stX2 = Field(x, Px(196), int.MinValue, int.MaxValue, 1);
            stY2 = Field(x2, Px(196), int.MinValue, int.MaxValue, 1);
            capDur = Kit.Muted(this, "Duração (ms)", Fonts.Small, x, Px(236), half, Px(14), ContentAlignment.MiddleLeft);
            capDelay = Kit.Muted(this, "Pausa depois (ms)", Fonts.Small, x2, Px(236), half, Px(14), ContentAlignment.MiddleLeft);
            stDur = Field(x, Px(252), 0, 60000, 100);
            stDelay = Field(x2, Px(252), 0, 3600000, 100);

            btnTest = Btn(Icons.Play, "Testar", x, Px(300), half, ButtonRole.Neutral);
            btnShow = Btn(Icons.Eye, "Mostrar", x2, Px(300), half, ButtonRole.Neutral);
            btnUp = Btn(Icons.Up, "", x, Px(340), Px(40), ButtonRole.Neutral);
            btnDown = Btn(Icons.Down, "", Px(468 + 48), Px(340), Px(40), ButtonRole.Neutral);
            btnDelete = Btn(Icons.Trash, "Remover", Px(468 + 96), Px(340), Px(140), ButtonRole.DangerOutline);
            btnAdd = Btn(Icons.Plus, "Adicionar clique", x, Px(380), w, ButtonRole.Neutral);
            btnShowAll = Btn(Icons.Pencil, "Editar na tela", x, Px(420), w, ButtonRole.Neutral);
            btnFind = Btn(Icons.Photo, "Procurar este botão...", x, Px(460), w, ButtonRole.Neutral);
            btnCancel = Btn(Icons.Close, "Cancelar", x, Px(560), half, ButtonRole.Neutral);
            btnClose = Btn(Icons.Save, "Salvar", x2, Px(560), half, ButtonRole.Accent);
            btnCancel.Height = Px(34);
            btnClose.Height = Px(34);
            btnUp.EveryClickCounts = true;
            btnDown.EveryClickCounts = true;
            BuildKeys();
            BuildEditorViewport();
            // The timeline follows the list: whatever repaints the list
            // (an edit, Desfazer, a drag on the map) repaints it too.
            list.Paint += delegate
            {
                if (timeline == null || !timeline.Visible) return;
                timeline.Selected = list.SelectedIndex;
                timeline.Invalidate();
            };

            BuildVisualPalette();

            btnTest.Click += delegate { TestSelected(); };
            // "Mostrar" is deliberately only a preview. Moving points is a
            // separate, explicit mode whose overlay blocks the game below.
            btnShow.Click += delegate
            {
                if (_showMode) StopShowing();
                else StartShowing();
            };
            btnShowAll.Click += delegate { EnterVisualMode(); };
            btnFind.Click += delegate { EditFind(); };
            // The markers went away (the game closed, a test took the map,
            // "Editar na tela" opened): "Mostrar" is off again.
            EventHandler onHidden = delegate
            {
                if (IsDisposed) return;
                if (_showMode) { _showMode = false; _shown.Clear(); list.Invalidate(); }
                SyncEyes();
            };
            // Markers dragged on screen write straight into the step; the
            // panel just follows, numbers included, while the drag goes on.
            Action<int> onMoved = delegate(int i)
            {
                if (IsDisposed) return;
                if (list.SelectedIndex != i) list.SelectedIndex = i;
                FillFields();
                list.Invalidate();
                UpdateVisualPalette();
            };
            // The state before a marker is grabbed becomes a Desfazer step only
            // when the drop is accepted. A click that only selects, or a drop
            // refused and put back, changes nothing; it used to leave a
            // Desfazer that did nothing but mark the macro as changed.
            Action<int> onMoveStarted = delegate(int i) { if (!IsDisposed) _dragUndo = Snapshot(); };
            Func<int, bool> onDropping = delegate(int i)
            {
                if (IsDisposed || !_visualMode) return false;
                RenderSurface current;
                string reason;
                if (!TryCurrentVisualSurface(out current, out reason))
                {
                    RejectVisualDrop(reason + " O ponto voltou à posição anterior.");
                    return false;
                }
                if (!SameSurface(_visualSurface, current))
                {
                    RejectVisualDrop("A janela do jogo mudou durante o arrasto. " +
                                     "O ponto voltou à posição anterior.");
                    return false;
                }
                return true;
            };
            Action<int> onDropped = delegate(int i)
            {
                if (IsDisposed || i < 0 || i >= _macro.Steps.Count) return;
                if (_dragUndo != null) { if (!_nudging) PushUndo(_dragUndo); _dragUndo = null; }
                var st = _macro.Steps[i];
                st.RetargetPath(st.X, st.Y);
                st.RetargetDrag(st.X2, st.Y2);
                Changed = true;
                list.Reload();
                list.SelectedIndex = i;
                lblHint.Text = "Passo " + (i + 1) + " movido para " + st.PositionLabel() + ".";
                if (_visualMode) lblVisualHint.Text = VisualHintDefault;
                UpdateVisualPalette();
            };
            Action<int> onSelected = delegate(int i)
            {
                if (IsDisposed || i < 0 || i >= _macro.Steps.Count) return;
                list.SelectedIndex = i;
                FillFields();
                UpdateVisualPalette();
            };
            _overlay.Hidden += onHidden;
            _overlay.StepMoved += onMoved;
            _overlay.StepMoveStarted += onMoveStarted;
            _overlay.StepDropping += onDropping;
            _overlay.StepDropped += onDropped;
            _overlay.StepSelected += onSelected;
            Action releaseResources = delegate
            {
                if (_editorResourcesReleased) return;
                _editorResourcesReleased = true;
                _visualMode = false;
                if (_surfaceWatch != null) { _surfaceWatch.Stop(); _surfaceWatch.Dispose(); _surfaceWatch = null; }
                _overlay.Hidden -= onHidden;
                _overlay.StepMoved -= onMoved;
                _overlay.StepMoveStarted -= onMoveStarted;
                _overlay.StepDropping -= onDropping;
                _overlay.StepDropped -= onDropped;
                _overlay.StepSelected -= onSelected;
                try { CancelTest(false); }
                finally
                {
                    try { if (!_overlay.IsDisposed) _overlay.HideOverlay(); }
                    finally { BringBackOwner(); }   // Dispose without Close must restore it too
                }
            };
            FormClosed += delegate { releaseResources(); };
            Disposed += delegate { releaseResources(); };
            btnUp.Click += delegate { MoveStep(-1); };
            btnDown.Click += delegate { MoveStep(1); };
            btnDelete.Click += delegate { DeleteSelected(); };
            btnAdd.Click += delegate { AddStep(); };
            btnCancel.Click += delegate { CancelAndClose(); };
            btnClose.Click += delegate { SaveAndClose(); };

            _surfaceWatch = new System.Windows.Forms.Timer();
            _surfaceWatch.Tick += delegate { ValidateVisualSurface(); };
        }

        private void BuildVisualPalette()
        {
            // Places and widths are set again by LayoutVisualPalette; the
            // heights (the buttons' and the hint line's) stay.
            btnVisualBack = VisualBtn("", "← Voltar", Px(12), Px(46), Px(80), ButtonRole.Neutral);
            btnVisualPrev = VisualBtn("", "‹", Px(100), Px(46), Px(38), ButtonRole.Neutral);
            lblVisualStep = Kit.Text(this, "Passo", Fonts.Control, Px(144), Px(46), Px(100), Px(34), ContentAlignment.MiddleCenter);
            btnVisualNext = VisualBtn("", "›", Px(250), Px(46), Px(38), ButtonRole.Neutral);
            btnVisualAdd = VisualBtn(Icons.Plus, "Adicionar clique", Px(296), Px(46), Px(150), ButtonRole.Neutral);
            btnVisualScope = VisualBtn(Icons.Eye, "Só este", Px(296), Px(46), Px(104), ButtonRole.Neutral);
            btnVisualUndo = VisualBtn(Icons.Chevron, "Desfazer", Px(408), Px(46), Px(76), ButtonRole.Neutral);
            btnVisualCancel = VisualBtn(Icons.Close, "Cancelar", Px(492), Px(46), Px(92), ButtonRole.DangerOutline);
            btnVisualSave = VisualBtn(Icons.Save, "Salvar", Px(592), Px(46), Px(96), ButtonRole.Accent);
            lblVisualHint = Kit.Muted(this, VisualHintDefault, Fonts.Small, Px(14), Px(86), Px(672), Px(20), ContentAlignment.MiddleLeft);

            _visualControls.Add(btnVisualBack);
            _visualControls.Add(btnVisualPrev);
            _visualControls.Add(lblVisualStep);
            _visualControls.Add(btnVisualNext);
            _visualControls.Add(btnVisualAdd);
            _visualControls.Add(btnVisualScope);
            _visualControls.Add(btnVisualUndo);
            _visualControls.Add(btnVisualCancel);
            _visualControls.Add(btnVisualSave);
            _visualControls.Add(lblVisualHint);
            foreach (var c in _visualControls) c.Visible = false;

            btnVisualBack.Click += delegate { ExitVisualMode("Mapa recolhido. As alterações continuam disponíveis até você salvar ou cancelar."); };
            btnVisualPrev.Click += delegate { SelectVisualStep(-1); };
            btnVisualNext.Click += delegate { SelectVisualStep(1); };
            // Same as in the list: a click right after the selected step, in
            // the middle of the game, ready to be dragged where it belongs.
            btnVisualAdd.Click += delegate
            {
                AddStep();
                lblVisualHint.Text = "Passo " + (list.SelectedIndex + 1) + " adicionado " + NewStepWhere + ". Arraste o número dele até onde ele deve clicar.";
            };
            btnVisualScope.Click += delegate
            {
                _visualAll = !_visualAll;
                RefreshVisualOverlay();
            };
            btnVisualUndo.Click += delegate { UndoLast(); };
            btnVisualCancel.Click += delegate { CancelAndClose(); };
            btnVisualSave.Click += delegate { SaveAndClose(); };
        }

        private const string VisualHintDefault = "Arraste um número ou use as setas. Cliques fora dos marcadores ficam bloqueados.";

        // The palette sits above the game, where width costs nothing: every
        // button gets the room its icon and whole caption need (the scope
        // button the longer of its two captions). Fixed widths cut "Voltar"
        // and "Desfazer" down to "Vol…" and "Desf…". One row when the screen
        // (`room` pixels wide) has it; otherwise the buttons from the scope
        // on go to a second row. Returns the width the palette needs.
        private int LayoutVisualPalette(int room)
        {
            // A thin strip: no margin or gap above 8 px.
            int gap = LogicalToDeviceUnits(8);
            int margin = LogicalToDeviceUnits(8);
            // At least three digits: steps added while the map is up must
            // still fit "Passo 120 de 130".
            int n = Math.Max(3, (_macro.Steps.Count + 1).ToString().Length);
            string widest = "Passo " + new string('8', n) + " de " + new string('8', n);
            var row = new List<KeyValuePair<Control, int>>
            {
                new KeyValuePair<Control, int>(btnVisualBack, btnVisualBack.WidthForIconAndCaption),
                new KeyValuePair<Control, int>(btnVisualPrev, Math.Max(btnVisualPrev.Width, btnVisualPrev.WidthForIconAndCaption)),
                new KeyValuePair<Control, int>(lblVisualStep, Math.Max(lblVisualStep.Width, Draw.MeasureText(widest, lblVisualStep.Font, 0f).Width + LogicalToDeviceUnits(12))),
                new KeyValuePair<Control, int>(btnVisualNext, Math.Max(btnVisualNext.Width, btnVisualNext.WidthForIconAndCaption)),
                new KeyValuePair<Control, int>(btnVisualAdd, btnVisualAdd.WidthForIconAndCaption),
                new KeyValuePair<Control, int>(btnVisualScope, Math.Max(IconButton.WidthFor(Icons.Eye, "Só este"), IconButton.WidthFor(Icons.Expand, "Mostrar todos"))),
                new KeyValuePair<Control, int>(btnVisualUndo, btnVisualUndo.WidthForIconAndCaption),
                new KeyValuePair<Control, int>(btnVisualCancel, btnVisualCancel.WidthForIconAndCaption),
                new KeyValuePair<Control, int>(btnVisualSave, btnVisualSave.WidthForIconAndCaption),
            };
            int total = margin * 2 - gap;
            foreach (var kv in row) total += kv.Value + gap;
            int split = total <= room ? row.Count : row.FindIndex(delegate(KeyValuePair<Control, int> kv) { return kv.Key == btnVisualScope; });
            int top = Bar.Bottom + margin, rowHeight = btnVisualBack.Height;
            int x = margin, y = top, right = 0;
            for (int k = 0; k < row.Count; k++)
            {
                if (k == split) { x = margin; y += rowHeight + gap; }
                var c = row[k].Key;
                c.SetBounds(x, y + (rowHeight - c.Height) / 2, row[k].Value, c.Height);
                x += row[k].Value + gap;
                right = Math.Max(right, c.Right);
            }
            lblVisualHint.SetBounds(margin, y + rowHeight + LogicalToDeviceUnits(4), right - margin, lblVisualHint.Height);
            return right + margin;
        }

        // The palette's height for the layout above: the hint line, then the
        // same 8 px as the sides.
        private int VisualPaletteHeight { get { return lblVisualHint.Bottom + LogicalToDeviceUnits(8); } }

        private IconButton VisualBtn(string glyph, string caption, int x, int y, int w, ButtonRole role)
        {
            var b = Btn(glyph, caption, x, y, w, role);
            b.Height = Px(34);
            return b;
        }

        private Stepper Field(int x, int y, int min, int max, int inc)
        {
            var s = new Stepper { Location = new Point(x, y), Size = new Size(Px(114), Px(30)), Minimum = min, Maximum = max, Increment = inc };
            s.ValueChanged += delegate { ApplyFields(); };
            Controls.Add(s);
            return s;
        }

        private IconButton Btn(string glyph, string caption, int x, int y, int w, ButtonRole role)
        {
            var b = new IconButton { Icon = glyph, Caption = caption, Location = new Point(x, y), Size = new Size(w, Px(32)), Role = role };
            Controls.Add(b);
            return b;
        }

        // ------------------------------------------------------------------

        private Step Selected
        {
            get { int i = list.SelectedIndex; return i >= 0 && i < _macro.Steps.Count ? _macro.Steps[i] : null; }
        }

        private void FillFields()
        {
            var s = Selected;
            _syncing = true;
            bool has = s != null;
            bool key = has && s.IsKey;
            SetKindItems(key);
            segKind.Enabled = has;
            stX.Enabled = stY.Enabled = stDelay.Enabled = has;
            lblTitle.Text = has ? "Passo " + (list.SelectedIndex + 1) : "Nenhum passo";
            lblKind.Text = !has ? "" : key ? "TECLA" : s.ActionLabel().ToUpperInvariant();
            // A key's "Segura por" can span the whole cycle; a click's hold, a minute.
            stDur.Maximum = key && s.KindValue != StepKind.Hold ? Macro.MaxDelayAfterMs : Macro.MaxStepDurationMs;
            if (has)
            {
                segKind.SelectedIndex = key ? (s.KindValue == StepKind.Tap ? 0 : 1) : s.Kind;
                stX.Value = s.X; stY.Value = s.Y;
                stX2.Value = s.X2; stY2.Value = s.Y2;
                stDur.Value = key ? HoldTimeOf(list.SelectedIndex) : s.DurationMs;
                stDelay.Value = s.DelayAfterMs;
                if (!key) segButton.SelectedIndex = s.IsRight ? 1 : 0;
            }
            bool swipe = has && !key && s.KindValue == StepKind.Swipe;
            bool timed = has && s.KindValue != StepKind.Tap;
            stX2.Enabled = stY2.Enabled = swipe;
            capX2.Enabled = capY2.Enabled = swipe;
            stDur.Enabled = timed;
            capDur.Enabled = timed;
            capDur.Text = key ? "Segura por (ms)" : "Duração (ms)";
            if (key) FillKeyPanel(s, list.SelectedIndex);
            _syncing = false;
            LayoutEditor();
            SyncTimeline();
            UpdateButtons();
        }

        internal const int MinHoldMs = 100;

        private bool TypingInAField()
        {
            foreach (var s in new[] { stX, stY, stX2, stY2, stDur, stDelay })
                if (s != null && s.Editing) return true;
            return false;
        }

        private void ApplyFields()
        {
            if (_syncing) return;
            var s = Selected;
            if (s == null) return;
            if (ApplyKeyFields(s)) return;

            RememberUndo();
            var kind = (StepKind)Math.Max(0, segKind.SelectedIndex);
            bool kindChanged = kind != s.KindValue;
            s.KindValue = kind;
            s.RetargetPath(stX.Value, stY.Value);   // bend the recorded approach to the new point
            s.RetargetDrag(stX2.Value, stY2.Value); // and the recorded drag to its edited endpoint
            s.X = stX.Value; s.Y = stY.Value;
            s.X2 = stX2.Value; s.Y2 = stY2.Value;
            s.DurationMs = stDur.Value;
            s.DelayAfterMs = stDelay.Value;

            if (kind == StepKind.Tap) { s.X2 = s.X; s.Y2 = s.Y; s.DurationMs = 0; }
            else if (kind == StepKind.Hold)
            {
                s.X2 = s.X; s.Y2 = s.Y;
                // Shorter than 100 ms a hold is a tap. Just turned into
                // Segurar, the step starts at 800 ms; typed shorter, it takes
                // the minimum and the field shows it (it used to keep showing
                // the typed number while the step held 800 ms).
                if (s.DurationMs < MinHoldMs)
                {
                    s.DurationMs = kindChanged ? 800 : MinHoldMs;
                    if (!kindChanged)
                    {
                        _syncing = true;
                        try { stDur.Value = s.DurationMs; }
                        finally { _syncing = false; }
                        lblHint.Text = "Segurar dura no mínimo " + MinHoldMs + " ms; menos que isso é um toque.";
                    }
                }
            }
            else if (kindChanged && s.DurationMs < 100) s.DurationMs = 300;
            // A drag has two ends and no one place to go: it does not look
            // for a button (the file would drop the search anyway).
            if (kind == StepKind.Swipe && s.HasFind)
            {
                s.Find = null;
                lblHint.Text = "Arrastar não procura botão: a busca deste passo foi tirada.";
            }

            Changed = true;
            list.Invalidate();
            if (kindChanged) FillFields();
            else lblKind.Text = s.ActionLabel().ToUpperInvariant();
            RefreshOverlayAfterMutation();
        }

        private void UpdateButtons()
        {
            int i = list.SelectedIndex;
            bool has = i >= 0;
            btnDelete.Enabled = has;
            btnUp.Enabled = i > 0;
            btnDown.Enabled = has && i < _macro.Steps.Count - 1;
            // A key has no point on the game: only clicks go on the map.
            btnShowAll.Enabled = _macro.Steps.Exists(delegate(Step k) { return k != null && !k.IsKey; });
            var s = Selected;
            btnTest.Enabled = !TestBusy && has && _input != null && s != null && (!s.IsKey || _input is IKeyInput);
            btnTest.Caption = _macro.IsDesktop ? "Testar" : s != null && s.HasFind ? "Ver busca" :
                s != null && s.IsKey ? "Testar tecla" : "Testar toque";
            btnTest.AccessibleName = _macro.IsDesktop ? "Testar" : s != null && s.HasFind
                ? "Conferir a busca sem tocar" : btnTest.Caption + " no emulador";
            bool canFind = s != null && !s.IsKey && s.KindValue != StepKind.Swipe;
            btnFind.Enabled = canFind;
            btnFind.Icon = s != null && s.HasFind ? Icons.Check : Icons.Photo;
            btnFind.Caption = s != null && s.HasFind ? "Procura o botão (ligado)" : "Procurar este botão...";
            SyncEyes();
        }

        // "Procurar este botão" for the selected step, in its own window.
        private void EditFind()
        {
            if (TestBusy) CancelTest(false);
            var s = Selected;
            if (s == null || s.KindValue == StepKind.Swipe) return;
            int number = list.SelectedIndex + 1;
            using (var f = new StepFindForm(_theme, _settings, number, s.Find, CaptureGame, GameView))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(Left + (Width - f.Width) / 2, Top + (Height - f.Height) / 2);
                if (f.ShowDialog(this) != DialogResult.OK) return;
                bool had = s.HasFind;
                if (!had && f.Result == null) return;
                RememberUndo();
                s.Find = f.Result;
                Changed = true;
                list.Invalidate();
                lblHint.Text = s.HasFind
                    ? "Passo " + number + ": antes de clicar, procura o botão e clica onde ele estiver."
                    : "Passo " + number + ": sem busca, clica onde foi gravado.";
                UpdateButtons();
            }
        }

        private void SyncEyes()
        {
            btnShow.Icon = _showMode ? Icons.EyeOff : Icons.Eye;
            btnShow.Caption = _showMode ? "Esconder" : "Mostrar";
            var chosen = Selected;
            btnShow.Enabled = (chosen != null && !chosen.IsKey) || _showMode;   // on, it can always be turned off
            btnShowAll.Icon = Icons.Pencil;
            btnShowAll.Caption = "Editar na tela";
        }

        // ------------------------------------------------------------------
        // "Mostrar" as a switch

        private void StartShowing()
        {
            TryGoOnline();   // the game may be back since the Passos opened
            RenderSurface surface;
            string why;
            if (!TryLocateSurface(out surface, out why))
            {
                lblHint.Text = why;
                SayWhyNotOnScreen("Mostrar", why);
                SyncEyes();
                return;
            }
            _showMode = true;
            _shown.Clear();
            var s = Selected;
            if (s != null) _shown.Add(s);
            ShowChosen();
            if (!_showMode) return;
            lblHint.Text = !SameScreenAsRecorded(surface)
                ? "Atenção: gravado em " + _macro.Resolution + ", a tela agora está em " + surface.ResolutionLabel + "."
                : "Mapa ligado: clique nos passos da lista para mostrar ou esconder cada um. \"Esconder\" desliga.";
        }

        // The screen the steps were recorded on is still there. For a macro of
        // fixed screen positions "the screen" is every monitor together, and a
        // monitor plugged in beside the one it was recorded on changes nothing
        // on it (WindowGeometry.RecordedScreenStillThere): "Editar na tela"
        // refused such a macro. Everything else (the emulator, a window)
        // compares sizes.
        private bool SameScreenAsRecorded(RenderSurface surface)
        {
            if (string.IsNullOrEmpty(_macro.Resolution) || surface.ResolutionLabel == _macro.Resolution) return true;
            bool fixedDesktop = _macro.IsDesktop && surface.Pid == 0 &&
                                _macro.CoordinateMode != "window" && _macro.CoordinateMode != "client";
            return fixedDesktop && WindowGeometry.RecordedScreenStillThere(_macro, SystemInformation.VirtualScreen, Screen.PrimaryScreen.Bounds);
        }

        private void StopShowing()
        {
            bool was = _showMode;
            _showMode = false;
            _shown.Clear();
            if (was && _overlay.Showing && !_overlay.Editing) _overlay.HideOverlay();
            list.Invalidate();
            SyncEyes();
        }

        private void ToggleShown(int i)
        {
            if (!_showMode || _visualMode || i < 0 || i >= _macro.Steps.Count) return;
            var s = _macro.Steps[i];
            if (!_shown.Remove(s)) _shown.Add(s);
            ShowChosen();
        }

        // Puts the chosen steps on screen, wherever they sit in the list now.
        private void ShowChosen()
        {
            if (!_showMode) return;
            RenderSurface surface;
            string why;
            if (!TryLocateSurface(out surface, out why))
            {
                StopShowing();
                lblHint.Text = why;
                return;
            }
            _shown.RemoveAll(delegate(Step s) { return !_macro.Steps.Contains(s); });
            var only = new List<int>();
            for (int i = 0; i < _macro.Steps.Count; i++)
                if (_shown.Contains(_macro.Steps[i])) only.Add(i);
            _overlay.ShowOnly(surface, _macro.Steps, only, list.SelectedIndex, _theme);
            list.Invalidate();
            SyncEyes();
        }

        private void MoveStep(int dir)
        {
            int i = list.SelectedIndex;
            int j = i + dir;
            if (i < 0 || j < 0 || j >= _macro.Steps.Count) return;
            if (MoveBreaksPair(i, j)) return;
            RememberUndo();
            var tmp = _macro.Steps[i];
            _macro.Steps[i] = _macro.Steps[j];
            _macro.Steps[j] = tmp;
            Changed = true;
            list.Reload();
            list.SelectedIndex = j;
            FillFields();
            RefreshOverlayAfterMutation();
        }

        private void DeleteSelected()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            if (DeletePair(i)) return;
            RememberUndo();
            _macro.Steps.RemoveAt(i);
            Changed = true;
            list.Reload();
            list.SelectedIndex = _macro.Steps.Count > 0 ? Math.Min(i, _macro.Steps.Count - 1) : -1;
            FillFields();
            RefreshOverlayAfterMutation();
        }

        private void AddStep()
        {
            RememberUndo();
            int w = 1280, h = 720;
            var parts = (_macro.Resolution ?? "").Split('x');
            if (parts.Length == 2)
            {
                int.TryParse(parts[0], out w);
                int.TryParse(parts[1], out h);
            }
            int x = w / 2, y = h / 2;
            if (!NewStepArea.IsEmpty)
            {
                x = NewStepArea.Left + NewStepArea.Width / 2;
                y = NewStepArea.Top + NewStepArea.Height / 2;
            }
            // "Mostrar" works only with a live, visible picture (the same test
            // Mostrar itself makes: a minimized BlueStacks refuses).
            RenderSurface surface;
            string ignored;
            bool live = TryLocateSurface(out surface, out ignored);
            // The live desktop is the whole screen for a macro tied to no
            // window; a bound macro keeps the area it was given above.
            if (live && surface.Pid == 0 && NewStepArea.IsEmpty)
            {
                x = surface.ScreenRect.Left + surface.ScreenRect.Width / 2;
                y = surface.ScreenRect.Top + surface.ScreenRect.Height / 2;
            }
            var s = new Step { KindValue = StepKind.Tap, X = x, Y = y, X2 = x, Y2 = y, DelayAfterMs = 1000 };
            int at = list.SelectedIndex >= 0 ? list.SelectedIndex + 1 : _macro.Steps.Count;
            _macro.Steps.Insert(at, s);
            Changed = true;
            list.Reload();
            list.SelectedIndex = at;
            FillFields();
            // Where it really went: the middle of the game for a macro tied to
            // one, of the emulator's screen, or of the screen. "Centro da
            // tela" was said for all three.
            lblHint.Text = "Passo adicionado " + NewStepWhere + (live
                ? ". Ajuste X e Y, ou use \"Mostrar\" para conferir onde cai."
                : ". Ajuste X e Y pelos números.");
            RefreshOverlayAfterMutation();
        }

        private string NewStepWhere
        {
            get
            {
                if (!NewStepArea.IsEmpty) return NewStepAmongSteps ? "junto dos passos que já existem" : "no meio do jogo";
                return _macro.IsDesktop ? "no centro da tela" : "no meio da tela do emulador";
            }
        }

        private void ShowOnScreen(int highlight, int ms) { ShowOnScreen(highlight, ms, false); }

        // Null when the points went on screen; otherwise why they did not
        // (also left in the hint line).
        private string ShowOnScreen(int highlight, int ms, bool editable)
        {
            RenderSurface surface;
            string reason;
            if (!TryLocateSurface(out surface, out reason)) { lblHint.Text = reason; return reason; }
            if (!SameScreenAsRecorded(surface))
                lblHint.Text = "Atenção: gravado em " + _macro.Resolution + ", a tela agora está em " + surface.ResolutionLabel + ".";
            _overlay.ShowSteps(surface, _macro.Steps, highlight, _theme, ms, editable);
            if (editable) lblHint.Text = "Arraste a bolinha na tela para mudar onde o passo cai. Os números acompanham.";
            return null;
        }

        // A button that needs the game on screen and cannot have it says so
        // out loud. The reason used to go to the hint line only, and the
        // button looked like it did nothing. The hint keeps the short
        // reason; the box also says what the editor needs to see the game
        // again when it opened without it.
        private void SayWhyNotOnScreen(string title, string reason)
        {
            lblHint.Text = reason;
            string message = !string.IsNullOrEmpty(OfflineReason) && reason == OfflineReason
                ? reason + (RetryOnline != null ? TryAgainToSeeTheGame : ReopenToSeeTheGame) : reason;
            using (var box = new ChoiceForm(_theme, _settings, title, message, new[] { "Entendi" },
                                            new[] { ButtonRole.Accent }, null, null))
            {
                box.PlaceOver(this);
                box.ShowDialog(this);
            }
        }

        internal const string ReopenToSeeTheGame = " Depois, feche os Passos e abra de novo.";
        internal const string TryAgainToSeeTheGame = " Depois, clique de novo.";

        // Mostrar and Editar na tela look for the game again when the editor
        // opened without it (minimized then, back now): found, it works
        // without closing and reopening the Passos.
        private void TryGoOnline()
        {
            if (string.IsNullOrEmpty(OfflineReason) || RetryOnline == null) return;
            string reason;
            try { reason = RetryOnline(); }
            catch { return; }
            if (reason != null) { OfflineReason = reason; return; }
            OfflineReason = null;
            FillFields();          // the numbers now say where the steps sit on the live window
            list.Invalidate();
        }

        // What Desfazer keeps goes where the steps went.
        internal void RemapUndo(Action<List<Step>> remap)
        {
            foreach (var state in _undo) remap(state.Steps);
        }

        internal static string GameGoneReason(bool desktop)
        {
            // The emulator's size is read in the background (never waited for
            // here): just opened, BlueStacks may be up and not have answered yet.
            return desktop
                ? "A janela do jogo fechou ou mudou de lugar ou de tamanho. Deixe-a como na gravação e abra os Passos de novo."
                : "O BlueStacks está fechado ou ainda não respondeu. Abra-o, espere um instante e clique de novo.";
        }

        internal static string MinimizedReason(bool desktop)
        {
            return desktop
                ? "A janela do jogo está minimizada. Restaure-a para ver os pontos na tela."
                : "O BlueStacks está minimizado. Restaure a janela dele para ver os pontos na tela.";
        }

        internal static string ResolutionChangedReason(string recorded, string now)
        {
            return "A tela mudou de " + recorded + " para " + now + ". Volte ao tamanho gravado antes de editar os pontos.";
        }

        private bool TryLocateSurface(out RenderSurface surface, out string reason)
        {
            surface = null;
            reason = "";
            try { surface = _locate == null ? null : _locate(); }
            catch { surface = null; }
            if (surface == null)
            {
                // The main window decides when the editor opens whether the
                // game is there as recorded, and keeps that answer until the
                // editor is opened again.
                reason = !string.IsNullOrEmpty(OfflineReason) ? OfflineReason : GameGoneReason(_macro.IsDesktop);
                return false;
            }
            if (surface.Minimized)
            {
                reason = MinimizedReason(_macro.IsDesktop);
                return false;
            }
            if (surface.ScreenRect.Width <= 0 || surface.ScreenRect.Height <= 0)
            {
                reason = "A área do jogo não está disponível para edição.";
                return false;
            }
            return true;
        }

        private void RefreshOverlayAfterMutation()
        {
            if (_showMode && !_visualMode) { ShowChosen(); return; }
            if (!_overlay.Showing) return;
            if (_visualMode) RefreshVisualOverlay();
            else
            {
                int selected = list.SelectedIndex;
                if (selected < 0 || selected >= _macro.Steps.Count) _overlay.HideOverlay();
                else _overlay.SetView(selected, selected);
            }
        }

        // ------------------------------------------------------------------
        // Full-screen visual editing

        internal void OpenVisualAtStep(int index)
        {
            if (_macro.Steps.Count == 0 || IsDisposed) return;
            list.SelectedIndex = Math.Max(0, Math.Min(_macro.Steps.Count - 1, index));
            EnterVisualMode();
        }

        private void EnterVisualMode()
        {
            if (_visualMode || _macro.Steps.Count == 0) return;

            TryGoOnline();   // as in Mostrar: the game may be back by now
            RenderSurface surface;
            string reason;
            if (!TryLocateSurface(out surface, out reason)) { SayWhyNotOnScreen("Editar na tela", reason); return; }
            if (!SameScreenAsRecorded(surface))
            {
                SayWhyNotOnScreen("Editar na tela", ResolutionChangedReason(_macro.Resolution, surface.ResolutionLabel));
                return;
            }

            CancelTest(false);
            StopShowing();
            _overlay.HideOverlay();
            if (list.SelectedIndex < 0) list.SelectedIndex = 0;
            _visualMode = true;
            _visualAll = true;
            _visualSurface = CopySurface(surface);
            _editorBounds = Bounds;
            _restoreTopMost = TopMost;

            // The keyboard goes to the palette, and back to where it was when
            // the map closes: the list was hidden under it with nothing visible
            // next in line, and it stayed on a hidden button, which took the keys.
            var kb = KeyboardFocus.Remembered(this);
            _keyboardBeforeMap = kb != null && !_visualControls.Contains(kb) ? kb : null;
            _normalVisibility.Clear();
            foreach (Control c in Controls)
            {
                if (c == Bar || _visualControls.Contains(c)) continue;
                _normalVisibility[c] = c.Visible;
                c.Visible = false;
            }
            foreach (var c in _visualControls) c.Visible = true;

            Bar.Title = "Editar na tela";
            Bar.ShowMinimize = false;
            lblVisualHint.Text = VisualHintDefault;
            int width = LayoutVisualPalette(Screen.FromRectangle(surface.ScreenRect).WorkingArea.Width);
            // The palette's controls were placed with Px (this monitor's
            // scale). Derive the compact size from their real bounds instead
            // of a fixed one that clipped the palette above 100% scaling.
            ClientSize = new Size(width, VisualPaletteHeight);
            PlaceVisualPalette(surface.ScreenRect);
            TopMost = true;
            RefreshBackground();
            UpdateRegion();
            UpdateVisualPalette();
            RefreshVisualOverlay();

            _surfaceWatch.Interval = surface.Pid == 0 ? 350 : 1500;
            _surfaceWatch.Start();
            StepOwnerAside();
            if (_keyboardBeforeMap != null) SelectNextControl(null, true, true, true, false);
        }

        // The main window stays above every other window (the "Ficar por
        // cima" setting) and covered part of the game whose points are being
        // moved. It steps aside while the map is up and comes back with the
        // list, or when the editor closes, however it closes.
        // It is cloaked, not hidden. A window that has been shrunk and grown
        // back (the strip while a macro runs) and is then hidden comes back
        // with parts of its first paint lost: those parts show whatever is
        // behind it, background and cards gone, until something repaints
        // them. Cloaked, it keeps its picture.
        // But a cloaked window takes the windows it owns into hiding with it,
        // and they stay hidden even after it comes back: this palette went
        // with the main window, and "Editar na tela" showed the map with no
        // way to save or leave. So the palette first gets an owner of its
        // own, and is handed back after the main window is uncloaked.
        private void StepOwnerAside()
        {
            var owner = Owner;
            if (owner == null || owner.IsDisposed || !owner.Visible || _steppedAside != null) return;
            _steppedAside = owner;
            if (_parking == null) _parking = new ParkingOwner();
            Native.SetOwnerWindow(Handle, _parking.Handle);
            _ownerHidden = !Native.TrySetCloaked(owner.Handle, true);
            if (_ownerHidden)
            {
                Native.SetOwnerWindow(Handle, owner.Handle);   // hiding does not take the palette along
                owner.Hide();
            }
        }

        private void BringBackOwner()
        {
            var owner = _steppedAside;
            _steppedAside = null;
            if (owner == null || owner.IsDisposed) return;
            if (_ownerHidden) { owner.Show(); return; }
            Native.TrySetCloaked(owner.Handle, false);
            if (!IsHandleCreated) return;
            Native.SetOwnerWindow(Handle, owner.Handle);   // above the main window again
            Native.TrySetCloaked(Handle, false);           // and never left behind in hiding
        }

        // Owns the palette while the main window is cloaked. Never shown; a
        // tool window, so nothing of it reaches the taskbar or Alt+Tab.
        private sealed class ParkingOwner : NativeWindow
        {
            public ParkingOwner()
            {
                CreateHandle(new CreateParams { Style = unchecked((int)0x80000000), ExStyle = Native.WS_EX_TOOLWINDOW });   // WS_POPUP
            }
        }

        private static ParkingOwner _parking;

        private void PlaceVisualPalette(Rectangle target)
        {
            var screen = Screen.FromRectangle(target);
            var work = screen.WorkingArea;
            int x = target.Left + (target.Width - Width) / 2;
            int y = target.Top + Px(12);
            x = Math.Max(work.Left, Math.Min(work.Right - Width, x));
            y = Math.Max(work.Top, Math.Min(work.Bottom - Height, y));
            Location = new Point(x, y);
        }

        private void SelectVisualStep(int direction)
        {
            if (!_visualMode || _macro.Steps.Count == 0) return;
            int current = Math.Max(0, list.SelectedIndex);
            int next = Math.Max(0, Math.Min(_macro.Steps.Count - 1, current + direction));
            list.SelectedIndex = next;
            FillFields();
            lblVisualHint.Text = VisualHintDefault;
            RefreshVisualOverlay();
        }

        private void UpdateVisualPalette()
        {
            if (!_visualMode) return;
            int i = list.SelectedIndex;
            bool has = i >= 0 && i < _macro.Steps.Count;
            lblVisualStep.Text = has ? "Passo " + (i + 1) + " de " + _macro.Steps.Count : "Nenhum passo";
            btnVisualPrev.Enabled = has && i > 0;
            btnVisualNext.Enabled = has && i < _macro.Steps.Count - 1;
            btnVisualScope.Enabled = has;
            btnVisualUndo.Enabled = _undo.Count > 0;
            btnVisualScope.Icon = _visualAll ? Icons.Eye : Icons.Expand;
            btnVisualScope.Caption = _visualAll ? "Só este" : "Mostrar todos";
        }

        private void RememberUndo()
        {
            if (_undoing) return;
            PushUndo(Snapshot());
        }

        private UndoState Snapshot()
        {
            var copy = new List<Step>(_macro.Steps.Count);
            foreach (var step in _macro.Steps) copy.Add(step == null ? null : step.Clone());
            return new UndoState(copy, list.SelectedIndex);
        }

        private void PushUndo(UndoState state)
        {
            _undo.Push(state);
            // Editing a very long session must not retain unbounded copies.
            if (_undo.Count > 50)
            {
                var recent = _undo.ToArray();
                _undo.Clear();
                for (int i = Math.Min(49, recent.Length - 1); i >= 0; i--) _undo.Push(recent[i]);
            }
            if (_visualMode) UpdateVisualPalette();
        }

        private void UndoLast()
        {
            if (_undo.Count == 0) return;
            var state = _undo.Pop();
            _undoing = true;
            try
            {
                // The restored steps are copies: "Mostrar" keeps showing the
                // same places in the list.
                var shownAt = new List<int>();
                for (int k = 0; k < _macro.Steps.Count; k++)
                    if (_shown.Contains(_macro.Steps[k])) shownAt.Add(k);
                _macro.Steps.Clear();
                foreach (var step in state.Steps) _macro.Steps.Add(step == null ? null : step.Clone());
                _shown.Clear();
                foreach (int k in shownAt) if (k < _macro.Steps.Count) _shown.Add(_macro.Steps[k]);
                list.Reload();
                list.SelectedIndex = _macro.Steps.Count == 0 ? -1 :
                    Math.Max(0, Math.Min(_macro.Steps.Count - 1, state.Selected));
                FillFields();
                Changed = true;
                // Said where it is seen: the palette's line while on the game.
                if (_visualMode) lblVisualHint.Text = "Última alteração desfeita.";
                else lblHint.Text = "Última alteração desfeita.";
                RefreshOverlayAfterMutation();
                UpdateVisualPalette();
            }
            finally { _undoing = false; }
        }

        private void RefreshVisualOverlay()
        {
            if (!_visualMode) return;
            if (_macro.Steps.Count == 0)
            {
                ExitVisualMode("Não há passos para editar na tela.");
                return;
            }
            int selected = list.SelectedIndex;
            if (selected < 0 || selected >= _macro.Steps.Count)
            {
                selected = 0;
                list.SelectedIndex = selected;
            }
            int highlight = _visualAll ? -1 : selected;
            _overlay.ShowSteps(_visualSurface, _macro.Steps, highlight, selected, _theme, 0, true);
            UpdateVisualPalette();
            KeepVisualPaletteAboveOverlay();
        }

        private void KeepVisualPaletteAboveOverlay()
        {
            if (!_visualMode || !IsHandleCreated) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            BringToFront();
        }

        private void ValidateVisualSurface()
        {
            if (!_visualMode) return;
            RenderSurface current;
            string reason;
            if (!TryCurrentVisualSurface(out current, out reason))
            {
                ExitVisualMode(reason + " O mapa foi fechado sem enviar cliques ao jogo.");
                return;
            }
            if (!SameSurface(_visualSurface, current))
            {
                ExitVisualMode("A janela do jogo mudou de posição, tamanho ou resolução. " +
                               "O mapa foi fechado para não salvar um ponto desalinhado.");
            }
            else KeepVisualPaletteAboveOverlay();
        }

        private bool TryCurrentVisualSurface(out RenderSurface current, out string reason)
        {
            current = null;
            reason = "";
            if (_visualSurface == null) { reason = "A área de edição não está mais disponível."; return false; }

            // Emulator.Locate asks ADB for the Android size and can wait for
            // command timeouts. During editing that size is already frozen;
            // only the native handles and their geometry can have changed.
            // Rebuilding the drawn rectangle from Win32 keeps the safety poll
            // responsive even if ADB is temporarily unhealthy.
            if (_visualSurface.Pid != 0)
            {
                IntPtr main = _visualSurface.MainHwnd;
                IntPtr render = _visualSurface.SurfaceHwnd;
                if (main == IntPtr.Zero || render == IntPtr.Zero ||
                    !Native.IsWindow(main) || !Native.IsWindow(render) ||
                    !Native.IsWindowVisible(main) || Native.IsIconic(main) ||
                    Native.ProcessIdOfWindow(main) != (uint)_visualSurface.Pid ||
                    Native.ProcessIdOfWindow(render) != (uint)_visualSurface.Pid)
                {
                    reason = "A janela do BlueStacks foi fechada, trocada ou minimizada.";
                    return false;
                }

                Native.RECT r;
                if (!Native.GetWindowRect(render, out r))
                {
                    reason = "Não foi possível conferir a área do BlueStacks.";
                    return false;
                }
                int width = r.Right - r.Left, height = r.Bottom - r.Top;
                if (width <= 0 || height <= 0 || _visualSurface.AndroidW <= 0 || _visualSurface.AndroidH <= 0)
                {
                    reason = "A área do BlueStacks deixou de ser válida.";
                    return false;
                }
                double scale = Math.Min((double)width / _visualSurface.AndroidW,
                                        (double)height / _visualSurface.AndroidH);
                current = CopySurface(_visualSurface);
                current.Scale = scale;
                current.Left = r.Left + (width - _visualSurface.AndroidW * scale) / 2.0;
                current.Top = r.Top + (height - _visualSurface.AndroidH * scale) / 2.0;
                return true;
            }

            // Desktop window mapping is already a cheap Win32-only locator
            // supplied by MainForm, and it also checks the recorded identity.
            return TryLocateSurface(out current, out reason);
        }

        private void RejectVisualDrop(string reason)
        {
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (_visualMode) ExitVisualMode(reason + " Revise a janela antes de salvar.");
                });
            }
            catch { }
        }

        private static RenderSurface CopySurface(RenderSurface s)
        {
            return new RenderSurface
            {
                Pid = s.Pid,
                MainHwnd = s.MainHwnd,
                SurfaceHwnd = s.SurfaceHwnd,
                Minimized = s.Minimized,
                Left = s.Left,
                Top = s.Top,
                Scale = s.Scale,
                AndroidW = s.AndroidW,
                AndroidH = s.AndroidH
            };
        }

        private static bool SameSurface(RenderSurface a, RenderSurface b)
        {
            if (a == null || b == null || b.Minimized) return false;
            if (a.Pid != b.Pid || a.AndroidW != b.AndroidW || a.AndroidH != b.AndroidH) return false;
            if (a.MainHwnd != IntPtr.Zero && b.MainHwnd != a.MainHwnd) return false;
            if (a.SurfaceHwnd != IntPtr.Zero && b.SurfaceHwnd != a.SurfaceHwnd) return false;
            return a.ScreenRect == b.ScreenRect;
        }

        private void ExitVisualMode(string message)
        {
            if (!_visualMode) return;
            _visualMode = false;
            _surfaceWatch.Stop();
            _overlay.HideOverlay();

            var kb = KeyboardFocus.Remembered(this);
            bool fromPalette = kb == null || _visualControls.Contains(kb);
            foreach (var c in _visualControls) c.Visible = false;
            foreach (var pair in _normalVisibility) pair.Key.Visible = pair.Value;
            _normalVisibility.Clear();

            Bar.Title = StepsTitle;
            Bar.ShowMinimize = false;
            Bounds = _editorBounds;
            TopMost = _restoreTopMost;
            RefreshBackground();
            UpdateRegion();
            FillFields();
            if (!string.IsNullOrEmpty(message)) lblHint.Text = message;
            if (fromPalette)
            {
                var back = _keyboardBeforeMap;
                if (back != null && !back.IsDisposed && back.CanSelect) back.Select();
                else SelectNextControl(null, true, true, true, false);
            }
            _keyboardBeforeMap = null;
            BringBackOwner();
            Activate();

            // Returning from a monitor with another DPI can make WinForms
            // apply a suggested rectangle based on the compact palette after
            // this assignment. Reassert the original editor rectangle once
            // that WM_DPICHANGED sequence has completed.
            Rectangle restore = _editorBounds;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (!IsDisposed && !_visualMode && Visible)
                    {
                        Bounds = restore;
                        LayoutEditor();
                        UpdateRegion();
                    }
                });
            }
            catch { }
        }

        private void SaveAndClose()
        {
            if (!StepsInsideOrSay() || !KeysSafeOrSay(_macro.Steps, true)) return;
            Accepted = true;
            _closeConfirmed = true;
            if (_visualMode) ExitVisualMode("");
            DialogResult = DialogResult.OK;
            Close();
        }

        // X, Esc and Cancelar are cancellation paths, but a change that is
        // about to be lost gets one question first. Until 2.9 the X saved;
        // silently discarding would punish that habit.
        internal static bool NeedsDiscardPrompt(bool changed, bool accepted)
        {
            return changed && !accepted;
        }

        private bool ConfirmDiscard()
        {
            if (!NeedsDiscardPrompt(Changed, Accepted)) return true;
            if (_visualMode) ExitVisualMode("");
            using (var ask = new ChoiceForm(_theme, _settings, "Descartar alterações?",
                       "Os passos foram alterados e ainda não estão salvos.",
                       new[] { "Voltar", "Descartar", "Salvar" },
                       new[] { ButtonRole.Ghost, ButtonRole.DangerOutline, ButtonRole.Accent }, null, null))
            {
                ask.PlaceOver(this);
                ask.ShowDialog(this);
                if (ask.Choice == 2)
                {
                    if (!StepsInsideOrSay() || !KeysSafeOrSay(_macro.Steps, true)) return false;   // stay open on the step to fix
                    Accepted = true;
                    return true;
                }
                return ask.Choice == 1;
            }
        }

        private void CancelAndClose()
        {
            if (!ConfirmDiscard()) return;
            _closeConfirmed = true;
            if (_visualMode) ExitVisualMode("");
            DialogResult = Accepted ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // A number being typed in a field: Esc and Ctrl+Z are its own (Esc
            // cancels the typing). They closed the whole editor and undid a step.
            if ((keyData == Keys.Escape || keyData == (Keys.Control | Keys.Z)) && TypingInAField())
                return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == (Keys.Control | Keys.Z))
            {
                UndoLast();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                CancelAndClose();
                return true;
            }
            // On the map the arrows move the selected point, 1 pixel a press
            // (Shift: 10), for the precision a drag cannot give. They moved
            // the focus between the palette's buttons.
            if (_visualMode && !TypingInAField())
            {
                var code = keyData & Keys.KeyCode;
                var mods = keyData & Keys.Modifiers;
                if ((code == Keys.Left || code == Keys.Right || code == Keys.Up || code == Keys.Down) &&
                    (mods == Keys.None || mods == Keys.Shift))
                {
                    int by = mods == Keys.Shift ? 10 : 1;
                    NudgeVisual(code == Keys.Left ? -by : code == Keys.Right ? by : 0,
                                code == Keys.Up ? -by : code == Keys.Down ? by : 0);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void NudgeVisual(int dx, int dy)
        {
            int i = list.SelectedIndex;
            if (!_visualMode || i < 0 || i >= _macro.Steps.Count) return;
            // The same run: this marker, and nothing else became a Desfazer
            // step since its first press.
            bool sameRun = _nudgeIdx == i && _nudgeUndo != null && _undo.Count > 0 && ReferenceEquals(_undo.Peek(), _nudgeUndo);
            if (_overlay.SelectedStep != i) _overlay.SelectStep(i);   // the marker the palette names
            _nudging = sameRun;
            bool moved;
            try { moved = _overlay.Nudge(dx, dy); }
            finally { _nudging = false; }
            if (!moved) return;
            if (!sameRun) { _nudgeIdx = i; _nudgeUndo = _undo.Count > 0 ? _undo.Peek() : null; }
            if (_visualMode)
                lblVisualHint.Text = "Passo " + (i + 1) + " em " + _macro.Steps[i].PositionLabel() + ". Shift + seta move 10 px.";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // X and Escape are cancellation paths. The separate Voltar button
            // is the only way to leave the map while keeping edits pending.
            if (_visualMode && e.CloseReason == CloseReason.UserClosing) Accepted = false;
            if (e.CloseReason == CloseReason.UserClosing && !_closeConfirmed && !ConfirmDiscard())
            {
                e.Cancel = true;
                return;
            }
            if (!Accepted && DialogResult != DialogResult.OK) DialogResult = DialogResult.Cancel;
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutEditor();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutEditor();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            if (IsDisposed) return;
            if (!_visualMode) { LayoutEditor(); return; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (!_visualMode || IsDisposed || _visualSurface == null) return;
                    // Texts measure differently at the new scale: lay out again.
                    int width = LayoutVisualPalette(Screen.FromRectangle(_visualSurface.ScreenRect).WorkingArea.Width);
                    ClientSize = new Size(width, VisualPaletteHeight);
                    PlaceVisualPalette(_visualSurface.ScreenRect);
                    KeepVisualPaletteAboveOverlay();
                });
            }
            catch { }
        }

        internal static string EmulatorTestProblem(Step step, string resolution, int width, int height)
        {
            if (step == null || step.HasFind) return "Confira a imagem em Testar agora, sem enviar um toque.";
            if (width <= 0 || height <= 0 || string.IsNullOrEmpty(resolution))
                return "Não consegui conferir a resolução do emulador e a da gravação.";
            string current = width + "x" + height;
            if (resolution != current) return "Gravado em " + resolution + ". O emulador está em " + current + ". Não enviei o teste.";
            if (FirstStepOutside(new[] { step }, new Rectangle(0, 0, width, height)) != -1)
                return "O passo fica fora da tela do emulador. Confira a posição antes de testar.";
            return null;
        }

        private void TestSelected()
        {
            var s = Selected;
            if (TestBusy || s == null || _input == null) return;
            if (s.HasFind)
            {
                // Player.TestStep sends the given location verbatim. A step
                // with a search must never be fired at its old coordinates.
                lblHint.Text = "Use Testar agora na busca. Ela verifica a imagem sem enviar um toque.";
                EditFind();
                return;
            }
            if (_input is AdbInput && PrepareEmulatorTest == null)
            {
                lblHint.Text = "Não consegui verificar o emulador e a tecla de parada. Teste bloqueado.";
                return;
            }
            CancelTest(false);
            int generation = Interlocked.Increment(ref _testGeneration);
            TestBusy = true;
            btnTest.Enabled = false;
            var snapshot = s.Clone();
            if (PrepareEmulatorTest == null) { SendTest(snapshot, generation, null); return; }
            lblHint.Text = "Conferindo a tela e a tecla de parada antes de enviar ao emulador…";
            Func<bool> current = delegate
            {
                return !IsDisposed && !_editorResourcesReleased && TestBusy && generation == _testGeneration;
            };
            PrepareEmulatorTest(snapshot, current, delegate(string error, Action release)
            {
                if (!current()) { if (release != null) release(); return; }
                if (!ReferenceEquals(Selected, s) || s.HasFind || s.Kind != snapshot.Kind || s.KeyVk != snapshot.KeyVk ||
                    s.KeyScan != snapshot.KeyScan || s.X != snapshot.X || s.Y != snapshot.Y ||
                    s.X2 != snapshot.X2 || s.Y2 != snapshot.Y2 || s.DurationMs != snapshot.DurationMs)
                    error = "O passo mudou. Confira os valores e teste novamente.";
                if (error != null)
                {
                    if (release != null) release();
                    EndTest();
                    lblHint.Text = error;
                    return;
                }
                try { SendTest(snapshot, generation, release); }
                catch (Exception ex)
                {
                    if (release != null) release();
                    EndTest();
                    lblHint.Text = "Não consegui iniciar o teste. " + ex.Message;
                }
            });
        }

        private void EndTest()
        {
            if (!TestBusy) return;
            TestBusy = false;
            if (EndTestKeys != null) EndTestKeys();
            if (!IsDisposed && !_editorResourcesReleased) UpdateButtons();
        }

        private void SendTest(Step s, int generation, Action release)
        {
            // The test takes the map for its one step; "Mostrar" goes off.
            if (_showMode) { _showMode = false; _shown.Clear(); list.Invalidate(); SyncEyes(); }
            bool key = s.IsKey;
            var test = s;
            if (key)
            {
                // A key is tested as it plays: a tap, or held for its time
                // (a "Segura" or a "Solta" for the time until the "Solta").
                test = s.Clone();
                int hold = HoldTimeOf(list.SelectedIndex);
                test.KindValue = hold > 0 ? StepKind.Hold : StepKind.Tap;
                test.DurationMs = hold;
                lblHint.Text = "Enviando " + KeyLook.NameOf(s) + (hold > 0 ? " por " + StepTimeline.Seconds(hold) : "") + "...";
            }
            else
            {
                ShowOnScreen(list.SelectedIndex, 2500);
                lblHint.Text = "Enviando " + s.ActionLabel().ToLower() + " em " + s.PositionLabel() + "...";
            }
            btnTest.Enabled = false;
            var run = Player.TestStep(test, _input, delegate(bool ok)
            {
                // The worker has released the keys at this point. Keep its
                // target pinned until then, including during cancellation.
                if (release != null) release();
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (generation != Interlocked.CompareExchange(ref _testGeneration, 0, 0)) return;
                        var finished = Interlocked.Exchange(ref _testRun, null);
                        if (finished != null) finished.Dispose();
                        EndTest();
                        var keys = _input as IKeyInput;
                        lblHint.Text = key
                            ? (ok ? "Tecla enviada. Veja se o jogo reagiu."
                                  : "Falhou: " + (keys != null && !string.IsNullOrEmpty(keys.KeyProblem) ? keys.KeyProblem : "a tecla não foi aceita") + ".")
                            : ok
                            ? "Toque enviado (" + _input.LastActionMs + " ms). Veja se o jogo reagiu no lugar certo."
                            : "Falhou: o emulador não respondeu ao ADB.";
                    });
                }
                catch { }
            });
            var previous = Interlocked.Exchange(ref _testRun, run);
            if (previous != null) previous.Dispose();
        }

        // The main window keeps the global recording hotkey registered while
        // this modal dialog is open. It calls here so that the same emergency
        // key can release a long test hold/swipe or an active visual drag
        // immediately.
        public void CancelTest()
        {
            if (_visualMode)
            {
                ExitVisualMode("Edição na tela interrompida pela tecla de emergência.");
                return;
            }
            CancelTest(true);
        }

        private void CancelTest(bool showMessage)
        {
            Interlocked.Increment(ref _testGeneration);
            var run = Interlocked.Exchange(ref _testRun, null);
            if (run != null) run.Dispose();
            EndTest();
            if (showMessage && !IsDisposed)
            {
                lblHint.Text = "Teste interrompido pela tecla de emergência.";
            }
        }
    }
}
