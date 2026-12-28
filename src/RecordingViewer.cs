using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.3: a recorded round, in a normal window, at the person's pace: the
    // photo of the second chosen, the whole round in a strip, the moments
    // where the screen changed abruptly, and the reactions built on it (a
    // cut, then the clicks, which may be on a later photo). Nothing here
    // touches the game: it may even be closed.
    internal sealed class RecordingViewer : ChromeForm
    {
        private enum Mode { Browse, Cut, Clicks, Test }

        // One colour per reaction in the test (the strip's rows, the boxes).
        internal static readonly Color[] Palette =
        {
            Color.FromArgb(76, 175, 130), Color.FromArgb(91, 155, 213), Color.FromArgb(224, 160, 64), Color.FromArgb(198, 120, 221),
            Color.FromArgb(224, 108, 117), Color.FromArgb(86, 182, 194), Color.FromArgb(209, 154, 102), Color.FromArgb(152, 195, 121),
            Color.FromArgb(97, 175, 239), Color.FromArgb(229, 192, 123), Color.FromArgb(190, 80, 70), Color.FromArgb(171, 178, 191)
        };

        private readonly RoundRecording _rec;
        private readonly string _flowPath;
        private readonly string _editId;          // "Escolher na gravação" of this reaction ("": a new one)
        // 3.3.3: "Escolher na gravação" from the reaction's own window: this copy of
        // it is what is cut again, and what is chosen goes back to that window
        // (Picked) instead of into the flow: its OK keeps it, its Cancelar not.
        private readonly Reaction _working;
        // 3.6: making one, the window asks one thing at a time, over the photo;
        // `_guide`: the page asked for a new reaction, so it opens on the photo
        // to use and closes once that reaction is saved. `_stage`: it is for
        // the next stage (its screen is only looked at: the macro comes next).
        internal const string NewTarget = "!", StageTarget = "&";
        // Of a reaction that is there: where it clicks, or one more photo.
        internal const string PointsTarget = "points", MoreTarget = "more";
        private bool _guide, _stage, _points, _more;
        private bool _straight;                   // it opened on the clicks: no step before them
        private readonly TextLabel _ask, _askNote, _stripCap;
        private readonly GuideStep _stepPhoto = new GuideStep { Number = 1, Title = "Escolha a foto", Words = "Nas fotos da rodada, clique na que mostra a tela." };
        private readonly GuideStep _stepCut = new GuideStep { Number = 2, Title = "Marque o que importa", Words = "Arraste na foto. Ele procura só o que está dentro do retângulo." };
        private readonly GuideStep _stepName = new GuideStep { Number = 3, Title = "Dê um nome" };
        private readonly IconButton _live;
        private string _said = "";                // why it could not be saved, until something changes
        private string _placeWords = "";
        private bool _verdictOn, _undoOn, _nameOn, _actOn, _actListOn, _liveOn;   // Visible answers for the window too
        private readonly NoteBox _from = new NoteBox { Icon = Icons.Info };
        private bool _fromWanted;
        private readonly Theme _theme;
        private Flow _flow;
        private int _shot;
        private Mode _mode = Mode.Browse;
        private bool _playing;
        private readonly System.Windows.Forms.Timer _play = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly System.Windows.Forms.Timer _debounce = new System.Windows.Forms.Timer { Interval = 220 };
        private readonly PictureMarks _marks = new PictureMarks();
        private int _cutShot = -1;                // the second the cut was taken from (Próximo)
        private Pixels _cutFrame;
        private Rectangle _cutRect;
        private string _verdictWarn;              // why Próximo is off ("" while it counts; null: ready)
        private volatile int _gen;                // invalidate on editing, not after the debounce
        private volatile bool _closed;
        private int _searchShot = -1;
        private Rectangle _searchCut;
        private int _done, _total;
        private bool _counting;
        private RecordingSearch _cutSearch;
        private RecordingSearch _testSearch;
        private readonly List<Reaction> _tested = new List<Reaction>();
        private readonly List<string> _testRows = new List<string>();
        private int _framePixelsShot = -1;
        private bool _built;                      // the constructor is done (the base one lays out before)
        // 3.5.5: the flow's line of steps, and where a new reaction goes (the
        // choice at the top of the side). 3.5.6: `_place` is StepTarget (the
        // line's next step), GlobalPlace (a reaction extra in the whole flow),
        // "" (the main) or a box's id.
        internal const string LineTarget = "+";   // TargetNode's prefix: the line's end, when that stops no macro
        internal const string StepTarget = "#";   // TargetNode's prefix: the line's next step, asked for
        internal const string GlobalPlace = "*";
        // 3.6: right after a reaction that has nothing after it yet (its id
        // follows; the page checked it): any one, not only the line's last.
        internal const string AfterTarget = "@";
        private string _after = "";
        // 3.6: a screen of a recovery, in the wait whose id follows: one to
        // close on the way (looked for, and clicked once), or the one that says
        // the flow is back at its start (only looked at). The window closes
        // once it is saved.
        internal const string WayTarget = "~", StartTarget = "^";
        private string _teach = "";
        private Func<Reaction, string> _teachScreen;

        internal void UseTeachingDraft(Flow draft, Func<Reaction, string> accept)
        {
            _flow = draft;
            _line = draft.Line(true);
            _teachScreen = accept;
        }
        private FlowLine _line;
        private string _place = "", _asked = "";
        private readonly TextLabel _targetCap;
        private readonly PlaceList _places = new PlaceList();
        private readonly SavedBanner _saved = new SavedBanner();
        private string _autoName = "";            // the name StartCut put in (replaced when the place changes)
        private string _savedSay;                 // "Passo 3 salvo...": said until the next one starts
        private Pixels _framePixels;
        internal Action<Action> SearchPostForTests = null; // deterministic delivery of worker callbacks, never input

        // Decoded photos by file (a few, the ones around), small copies by file (all).
        private readonly Dictionary<int, Bitmap> _photos = new Dictionary<int, Bitmap>();
        private readonly List<int> _photoOrder = new List<int>();
        private readonly Dictionary<int, Bitmap> _thumbs = new Dictionary<int, Bitmap>();

        private readonly PhotoView _frame = new PhotoView();
        private readonly RoundStrip _strip = new RoundStrip();
        private readonly IconButton _btnPlay, _btnBack, _btnFwd;
        private readonly TextLabel _time, _hint;
        private readonly TextLabel _head, _say, _note;
        private readonly TextField _name = new TextField { MaxLength = 60, Placeholder = "Nome da reação" };
        // 3.5.1: what the reaction does, as on its card: clicks marked on the
        // photo, a macro, or nothing (it only looks).
        private readonly Segmented _act = new Segmented { Fill = true };   // 3.5.2: as wide as the list under it
        private readonly MacroField _actMacro = new MacroField();   // 3.5.4: the list of Trocar
        private readonly List<LibraryEntry> _actMacros;
        private string _actNow = "clicks", _actFile = "";
        private string _actProblem;
        private bool _actSyncing;
        // 3.5.2: "Gravar um macro novo", second in the list (not from the
        // reaction's window, which has to close first), and chosen.
        private readonly bool _actRecordOffered;
        private readonly int _editImage;          // 3.5.2: of several pictures, the one replaced (-1: all)
        private int _replaced = -1;
        private bool _actRecordNew;
        private int FirstMacroItem { get { return _actRecordOffered ? 2 : 1; } }
        private readonly VerdictBox _verdict = new VerdictBox();
        private readonly MomentList _moments = new MomentList();
        private readonly ResultList _results = new ResultList();
        private readonly IconButton _create, _test, _undo, _cancel, _next, _backCut, _save, _toBrowse, _again, _close;
        private readonly EndBanner _banner = new EndBanner();
        private readonly System.Windows.Forms.Timer _toastTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        private MainForm.TakeEnd _end;
        private bool _kept;

        // What was saved (the Fluxos page shows it): null when nothing was.
        public string SavedReactionId { get; private set; }

        // What was chosen for the reaction's window (null: nothing, or not asked).
        public ReactionPick Picked { get; private set; }

        // "Fotografar outra rodada" closed the window (3.3.1): the sheet comes next.
        public bool RerecordRequested { get; private set; }

        // 3.6: "Tirar uma foto agora" closed it: the game's screen, for the same place.
        public bool LiveRequested { get; private set; }

        // A recording that stopped by itself while the flow had a good one:
        // this keeps it in the flow's place (null when done, else why not).
        public Func<string> KeepPending;

        // 3.5: the branch a new reaction made here goes to ("" the main), as
        // chosen on the Fluxos page (set once the window is made: the side says it).
        // 3.5.5: LineTarget + a node: on the line's end when the line has one
        // (else in that node); the getter answers the node.
        public string TargetNode
        {
            get { return _targetNode; }
            set { SetTarget(value, null); }
        }
        internal void SetTarget(string target, string expectedAfter)
        {
            string v = target ?? "";
            if (_editId.Length > 0)
            {
                _points = v == PointsTarget;
                _more = v == MoreTarget;
                if (_points || _more) { var r = EditingReaction(); if (r != null) BeginEdit(r); }
                return;
            }
            _stage = v.StartsWith(StageTarget, StringComparison.Ordinal);
            _guide = _stage || v.StartsWith(NewTarget, StringComparison.Ordinal);
            if (_guide) v = v.Substring(1);
            _teach = v.StartsWith(WayTarget, StringComparison.Ordinal) ? WayTarget : v.StartsWith(StartTarget, StringComparison.Ordinal) ? StartTarget : "";
            v = v.Substring(_teach.Length);
            _asked = v.StartsWith(StepTarget, StringComparison.Ordinal) ? StepTarget
                   : v.StartsWith(LineTarget, StringComparison.Ordinal) ? LineTarget
                   : v.StartsWith(AfterTarget, StringComparison.Ordinal) ? AfterTarget : "";
            _targetNode = v.Substring(_asked.Length);
            _after = "";
            if (_asked == AfterTarget)
            {
                _after = _targetNode;
                _targetNode = _flow == null ? "" : _flow.NodeOf(_after) ?? "";
            }
            _place = DefaultPlace(expectedAfter);
            if (!_built) return;
            FillTargets();
            ShowSide();
            // (One that stopped by itself says why first.)
            if (_guide && !BannerWanted) StartCut();
        }
        private string _targetNode = "";

        // 3.5.5: a new reaction is the line's next step (chosen, and the line has an end).
        internal bool OnLine { get { return _place == StepTarget && _line != null && _line.Open && _editId.Length == 0 && _working == null; } }

        // 3.5.6: a new reaction is extra, looked for in the whole flow.
        internal bool IsGlobal { get { return _place == GlobalPlace && _editId.Length == 0 && _working == null; } }

        // 3.6: a new reaction comes right after `_after`.
        internal bool IsAfter { get { return _place == AfterTarget && _editId.Length == 0 && _working == null; } }

        // The box a new reaction goes into, when it is none of these ("" the main).
        private string PlaceNode { get { return _place == StepTarget || _place == GlobalPlace || _place == AfterTarget ? "" : _place; } }

        // Where a new one goes before any choice: the line's next step when it
        // was asked for, or preferred and it stops no macro (a flow whose main
        // has one reaction that continues it is not a line: the main would stop
        // after it); else the box chosen on the page, or the main.
        private string DefaultPlace(string expectedAfter = null)
        {
            bool open = _line != null && _line.Open;
            if (_asked == StepTarget)
            {
                // A first recording may have taken minutes. A new line ending
                // elsewhere is not the step requested on the map.
                if (!open) return null;
                string after = _line.EndAfter == null ? "" : _line.EndAfter.Id;
                if (expectedAfter != null && expectedAfter != after) return null;
                string end = _line.EndNode ?? _flow.NodeOf(_line.EndAfter.Id);
                return (end ?? "") == _targetNode ? StepTarget : null;
            }
            if (_asked == AfterTarget) return _flow != null && FlowsPage.OpenEnded(_flow.FindReaction(_after)) ? AfterTarget : null;
            if (_asked == LineTarget)
            {
                if (open && !FlowsPage.LineEndStopsMacro(_flow, _line)) return StepTarget;
                if (_flow != null && FlowScope.BlockedPath(_flow, _targetNode) != null) return null;
            }
            // A box that is gone stays chosen: the side says so (it never falls
            // into the main without a word).
            return _targetNode;
        }

        // How many new reactions were saved here (the window stays open after each).
        public int SavedCount { get; private set; }
        public bool PhotoAdded { get { return _more && SavedReactionId != null; } }   // 3.6

        // For the tests.
        internal PlaceList PlacesControl { get { return _places; } }
        internal string Place { get { return _place; } }
        internal SavedBanner SavedControl { get { return _saved; } }
        internal bool SavedShown { get { return SavedWanted; } }
        internal string CloseCaption { get { return _close.Caption; } }
        internal bool CloseShown { get { return _mode == Mode.Browse && !SavedWanted; } }
        internal string CreateCaption { get { return _create.Caption; } }
        internal string NoteText { get { return _note.Text; } }
        internal string SavedSay { get { return _savedSay ?? ""; } }
        internal List<StripPin> PinsForTests { get { return _strip.Pins; } }
        internal List<Rectangle> StepPinRectsForTests { get { return _strip.StepPinRects(); } }

        // How the recording shown here ended, when it just did (null: opened
        // later, from the page): one that stopped by itself says why.
        public MainForm.TakeEnd End
        {
            get { return _end; }
            set { _end = value; _kept = false; if (_built) { FillBanner(); ShowSide(); } }
        }

        internal bool Pending { get { return _end != null && _end.Pending && !_kept; } }
        internal string RecordingId { get { return _rec.Id; } }
        internal bool AgainShown { get { return _mode == Mode.Browse && !BannerWanted; } }
        internal bool KeepShown { get { return BannerWanted && _banner.ShowKeep; } }
        // What the side shows, as the window decides it (Visible answers for
        // the window too, and a test's window is never shown).
        private bool BannerWanted { get { return _mode == Mode.Browse && _end != null && _end.Problem; } }
        internal string BannerText { get { return BannerWanted ? _banner.Head + " | " + _banner.Body + " | " + _banner.Keep : ""; } }
        internal string AskText { get { return Making ? _ask.Text + " | " + _askNote.Text : ""; } }
        internal string NextCaption { get { return _next.Caption; } }
        internal bool NameAsked { get { return _nameOn; } }
        internal bool ActAsked { get { return _actOn; } }
        internal bool LiveShown { get { return _liveOn; } }
        internal void AskLive() { LiveRequested = true; Close(); }
        internal string ToastText { get { return _frame.Toast ?? ""; } }

        public RecordingViewer(Theme theme, Settings settings, RoundRecording rec, string flowPath, string editReactionId, int startMs)
            : this(theme, settings, rec, flowPath, editReactionId, startMs, null) { }

        public RecordingViewer(Theme theme, Settings settings, RoundRecording rec, string flowPath, string editReactionId, int startMs, Reaction working)
            : this(theme, settings, rec, flowPath, editReactionId, startMs, working, -1) { }

        // 3.5.2: `editImage`: of a reaction with several pictures, the one the
        // new cut replaces (the others stay).
        public RecordingViewer(Theme theme, Settings settings, RoundRecording rec, string flowPath, string editReactionId, int startMs, Reaction working, int editImage)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _theme = theme;
            _working = working;
            _editImage = editImage;
            if (working != null) editReactionId = working.Id;
            _rec = rec;
            _flowPath = flowPath;
            _editId = editReactionId ?? "";
            try { _flow = Flow.Load(flowPath); } catch { _flow = null; }
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            Text = "Fotos da rodada · " + FlowName;
            Bar.Title = "Fotos da rodada · " + FlowName;
            Bar.Subtitle = Subtitle();
            Bar.ShowMinimize = true;
            Bar.ShowAppDot = false;
            Bar.Badge = Icons.Flow;   // the flow's, as its sheet and its bar

            _btnPlay = SmallBtn(Icons.Play, "Tocar");
            _btnBack = SmallBtn(Icons.Left, "Uma foto antes (←)");
            _btnFwd = SmallBtn(Icons.Right, "Uma foto depois (→)");
            _time = Label(Fonts.Small, false);
            _time.Muted = false;
            _hint = Label(Fonts.Small, false);
            _ask = Label(Fonts.Heading, false);
            _ask.Muted = false;
            _ask.Ellipsis = true;
            _askNote = Label(Fonts.Body, false);
            _askNote.Muted = false;
            _askNote.Secondary = true;
            _askNote.Ellipsis = true;
            _stripCap = Label(Fonts.Body, false);
            _stripCap.Muted = false;
            _stripCap.Secondary = true;
            _stripCap.Text = "Fotos da rodada";
            _head = Label(Fonts.Eyebrow, false);
            _say = Label(Fonts.Control, true);
            _say.Muted = false;
            _note = Label(Fonts.Small, true);
            _targetCap = Label(Fonts.Eyebrow, false);
            _targetCap.Text = "Onde a reação nova entra";
            _create = Btn(Icons.Plus, "Criar reação com esta tela", ButtonRole.Accent);
            _test = Btn(Icons.Flask, "Testar as reações nestas fotos", ButtonRole.Neutral);
            _undo = Btn(Icons.Undo, "Desfazer", ButtonRole.Ghost);
            _cancel = Btn(null, "Cancelar", ButtonRole.Ghost);
            _next = Btn(null, "Usar esta tela", ButtonRole.Accent);
            _live = Btn(Icons.Photo, "Tirar uma foto agora", ButtonRole.Neutral);
            _backCut = Btn(Icons.Left, "Voltar", ButtonRole.Neutral);
            _save = Btn(null, "Salvar", ButtonRole.Accent);
            _toBrowse = Btn(null, "Voltar às fotos", ButtonRole.Neutral);
            _again = Btn(Icons.Record, "Fotografar outra rodada", ButtonRole.Ghost);
            // The way out of the recording itself (3.4.4): the ✕ in the corner
            // and Esc did it, but nothing on the side said so, and opened by
            // mistake it looked as if a reaction had to be made to leave. (To
            // cut a reaction again it opens on the cut, which has Cancelar.)
            _close = Btn(null, "Fechar", ButtonRole.Neutral);
            // 3.5.6: from the page, it goes back to the flow (from the reaction's
            // window, to that window: it closes).
            if (working == null) _close.Caption = "Voltar ao fluxo";
            foreach (Control c in new Control[] { _frame, _strip, _stepPhoto, _stepCut, _stepName, _name, _act, _actMacro, _verdict, _moments, _results, _banner, _from, _places, _saved }) Controls.Add(c);
            _name.AccessibleName = "Nome da reação";
            _act.AccessibleName = "O que ele faz";
            _places.Chosen += delegate
            {
                string key = _places.SelectedKey;
                if (key == null || key == _place) return;
                _place = key;
                _stage = false;   // elsewhere than where the next stage was asked for
                _savedSay = null;
                ShowSide();
            };
            _next.Middle = _save.Middle = _live.Middle = _backCut.Middle = _cancel.Middle = true;
            _saved.MoreClicked += delegate { StartCut(); };
            _saved.BackClicked += delegate { Back(); };
            if (working != null) _save.Caption = "Usar esta foto";

            // What it does: the reaction's own (a new one clicks, as before);
            // the macros are the card's, of the main's kind.
            var basis = working ?? (_flow != null && _editId.Length > 0 ? _flow.FindReaction(_editId) : null);
            if (basis != null && (basis.Act == "macro" || basis.Act == "none")) _actNow = basis.Act;
            _actMacros = FlowsPage.ActMacros(_flow != null ? _flow.Main : "");
            int chosen = 0;
            for (int i = 0; i < _actMacros.Count; i++)
            {
                if (basis != null && basis.Act == "macro" &&
                    string.Equals(FlowLibrary.MacroFileOf(_actMacros[i].Path), basis.Macro ?? "", StringComparison.OrdinalIgnoreCase)) chosen = i + 1;
            }
            // One not in the list (gone, another kind): chosen again, never kept unseen.
            _actFile = chosen > 0 ? FlowLibrary.MacroFileOf(_actMacros[chosen - 1].Path) ?? "" : "";
            _act.SetItems("Clicar", "Rodar macro", "Só olhar");   // 3.5.15: the card's words (I4)
            _actRecordOffered = working == null;
            _actMacro.SetMacros(_actMacros, _actRecordOffered);
            _actMacro.FlowPath = _flowPath;   // 3.5.19: this flow's macros open under it
            _actSyncing = true;
            _act.SelectedIndex = _actNow == "macro" ? 1 : _actNow == "none" ? 2 : 0;
            _actMacro.SelectedIndex = chosen > 0 ? chosen - 1 + FirstMacroItem : 0;
            _actSyncing = false;
            _act.SelectedIndexChanged += delegate
            {
                if (_actSyncing) return;
                _said = "";
                _actNow = _act.SelectedIndex == 1 ? "macro" : _act.SelectedIndex == 2 ? "none" : "clicks";
                ApplyAct();
                ShowSide();
            };
            _actMacro.SelectedIndexChanged += delegate
            {
                if (_actSyncing) return;
                _said = "";
                _actRecordNew = _actRecordOffered && _actMacro.SelectedIndex == 1;
                int k = _actMacro.SelectedIndex - FirstMacroItem;
                _actFile = !_actRecordNew && k >= 0 && k < _actMacros.Count ? FlowLibrary.MacroFileOf(_actMacros[k].Path) ?? "" : "";
                CheckActMacro(_flow);
                ShowSide();
            };
            _again.Click += delegate { Rerecord(); };
            _banner.AgainClicked += delegate { Rerecord(); };
            _banner.KeepClicked += delegate { Keep(); };
            _toastTimer.Tick += delegate { _toastTimer.Stop(); _frame.Toast = null; _frame.Invalidate(); };

            _frame.Marks = _marks;
            _marks.Changed += delegate { MarksChanged(); };
            _frame.MarksMoving += delegate
            {
                if (_mode == Mode.Cut) { InvalidateSearch(); ShowSide(); }
            };
            _marks.Picture = Size.Empty;
            _strip.Rec = rec;
            _strip.ThumbOf = Thumb;
            _strip.Seek += delegate(int shot) { StopPlaying(); GoTo(shot); };
            _moments.Rec = rec;
            _moments.ThumbOf = Thumb;
            _moments.Seek += delegate(int shot) { StopPlaying(); GoTo(shot); };
            _btnPlay.Click += delegate { TogglePlay(); };
            _btnBack.Click += delegate { StopPlaying(); GoTo(_shot - 1); };
            _btnFwd.Click += delegate { StopPlaying(); GoTo(_shot + 1); };
            _create.Click += delegate { StartCut(); };
            _test.Click += delegate { StartTest(); };
            _undo.Click += delegate { _marks.Undo(); };
            _cancel.Click += delegate { Back(); };
            _next.Click += delegate { Next(); };
            _live.Click += delegate { AskLive(); };
            _backCut.Click += delegate { BackToCut(); };
            _save.Click += delegate { Save(); };
            _toBrowse.Click += delegate { Back(); };
            _close.Click += delegate { Back(); };   // from the recording: closes, as the ✕
            _name.TextChanged += delegate { if (_mode == Mode.Clicks) ShowSide(); };
            _play.Tick += delegate { if (_shot >= _rec.Shots.Count - 1) StopPlaying(); else GoTo(_shot + 1); };
            _debounce.Tick += delegate { _debounce.Stop(); Recount(); };

            // The biggest window the screen takes, up to the drawn size.
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Px(1120), wa.Width - Px(16)), h = Math.Min(Px(648), wa.Height - Px(16));
            ClientSize = new Size(w, h);
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            ApplyChrome(theme, settings);

            _line = _flow == null ? null : _flow.Line(true);
            _place = DefaultPlace();
            _strip.Pins = Pins();
            _built = true;
            FillTargets();
            LayoutAll();
            Reaction editing = EditingReaction();
            if (editing != null && editing.SourceRecording == rec.Id && editing.SourceMs >= 0) startMs = editing.SourceMs;
            _shot = Math.Max(0, rec.ShotAt(Math.Max(0, startMs)));
            // 3.5.2: choosing the photo does not cut; the cut starts in "Criar
            // reação com esta tela" (a drag here was dropped there, and cut twice).
            _marks.AllowCut = false;
            ShowShot();
            if (editing != null) BeginEdit(editing);
            else ShowSide();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        // ---- the end of a recording, "Fotografar outra rodada", the app's keys (3.3.1) ----

        // Closes the window: the app opens the sheet of the flow again.
        internal void Rerecord()
        {
            RerecordRequested = true;
            Close();
        }

        // "Ficar com estas": this recording takes the flow's place (the one
        // before is deleted then).
        internal void Keep()
        {
            if (!Pending || KeepPending == null) return;
            var err = KeepPending();
            if (err != null)
            {
                _banner.Keep = "Não consegui pôr estas fotos no fluxo: " + err;
                LayoutSide();
                return;
            }
            _kept = true;
            FillBanner();
            ShowSide();
        }

        private void FillBanner()
        {
            var e = _end;
            if (e == null || !e.Problem) return;
            _banner.Head = "Parou sozinha em " + MainForm.TakeClock(_rec.DurationMs);
            _banner.Body = !string.IsNullOrEmpty(e.Detail) ? e.Detail : Explain(e.Reason);
            _banner.Keep = e.Pending
                ? (_kept ? "Você ficou com estas fotos; as de antes saíram do fluxo." : "As fotos de antes (" + e.BeforeText + ") continuam no fluxo até você escolher.")
                : "";
            _banner.ShowKeep = e.Pending && !_kept;
        }

        // What an end in the recording's words means, when the run said nothing more.
        private static string Explain(string reason)
        {
            if (reason == "Parado: alvo mudou") return "Um clique não chegou ao jogo: o mouse mexeu durante o clique, ou outra janela estava na frente do ponto.";
            return "Terminou: " + (reason ?? "") + ".";
        }

        // A key of the app pressed with this window open: said over the photo
        // for a few seconds (nothing starts behind this window).
        internal void SayKeyBlocked(string text)
        {
            _frame.Toast = text;
            _frame.Invalidate();
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private string FlowName
        {
            get
            {
                if (_flow != null && !string.IsNullOrEmpty(_flow.Name)) return _flow.Name;
                return string.IsNullOrEmpty(_rec.FlowName) ? "Fluxo" : _rec.FlowName;
            }
        }

        // "25/09 06:10 · 4:00 · 240 fotos, 1 por segundo · o Enel-Portal jogou"
        private string Subtitle()
        {
            string when = "";
            DateTime t;
            if (RoundRecording.TryParseTime(_rec.Started, out t)) when = t.ToString("dd/MM HH:mm") + " · ";
            string who = _rec.WhoPlays == "person" ? "você jogou" : "o " + (string.IsNullOrEmpty(_rec.MainName) ? "macro" : _rec.MainName) + " jogou";
            return when + MainForm.TakeClock(_rec.DurationMs) + " · " + (_rec.Shots.Count == 1 ? "1 foto" : _rec.Shots.Count + " fotos") +
                   ", 1 por segundo · " + who;
        }

        private TextLabel Label(Font font, bool wrap)
        {
            var l = new TextLabel { Font = font, Muted = true, Wrap = wrap, Tag = "muted", TextAlign = wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft };
            Controls.Add(l);
            return l;
        }

        private IconButton Btn(string icon, string caption, ButtonRole role)
        {
            var b = new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control };
            Controls.Add(b);
            return b;
        }

        private IconButton SmallBtn(string icon, string tip)
        {
            var b = new IconButton { Icon = icon, Caption = "", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            b.AccessibleName = tip;
            Controls.Add(b);
            return b;
        }

        // ---- the photos ----------------------------------------------------------

        private Bitmap Photo(int shot)
        {
            if (shot < 0 || shot >= _rec.Shots.Count) return null;
            int f = _rec.Shots[shot].F;
            Bitmap b;
            if (_photos.TryGetValue(f, out b)) return b;
            b = _rec.LoadPhoto(shot);
            if (b == null) return null;
            _photos[f] = b;
            _photoOrder.Add(f);
            while (_photoOrder.Count > 12)
            {
                int old = _photoOrder[0];
                _photoOrder.RemoveAt(0);
                Bitmap gone;
                if (_photos.TryGetValue(old, out gone) && old != f) { _photos.Remove(old); gone.Dispose(); }
            }
            return b;
        }

        private Bitmap Thumb(int shot)
        {
            if (shot < 0 || shot >= _rec.Shots.Count) return null;
            int f = _rec.Shots[shot].F;
            Bitmap b;
            if (_thumbs.TryGetValue(f, out b)) return b;
            b = _rec.LoadThumb(shot);
            _thumbs[f] = b;   // null too: a missing copy is not read again
            return b;
        }

        // The photo on the screen, as pixels (for the cut).
        private Pixels FramePixels()
        {
            if (_framePixelsShot == _shot && _framePixels != null) return _framePixels;
            var b = Photo(_shot);
            _framePixels = b == null ? null : Pixels.FromBitmap(b);
            _framePixelsShot = _shot;
            return _framePixels;
        }

        internal int Shot { get { return _shot; } }
        internal PictureMarks MarksForTests { get { return _marks; } }
        internal string ModeName { get { return _mode.ToString(); } }

        internal void GoTo(int shot)
        {
            if (_rec.Shots.Count == 0) return;
            shot = Math.Max(0, Math.Min(_rec.Shots.Count - 1, shot));
            if (shot == _shot && _frame.Photo != null) return;
            if (_mode == Mode.Cut) InvalidateSearch();
            _shot = shot;
            _said = "";
            ShowShot();
            if (_mode == Mode.Cut) { ShowSide(); _debounce.Start(); }
            else if (_mode == Mode.Clicks || _mode == Mode.Test || _mode == Mode.Browse) ShowSide();
        }

        private void ShowShot()
        {
            var photo = Photo(_shot);
            _frame.Photo = photo;
            var s = _rec.Shots.Count > 0 ? _rec.Shots[_shot] : null;
            var sizeBefore = _frame.PhotoSize;
            _frame.PhotoSize = s == null ? Size.Empty : new Size(s.W, s.H);
            _marks.Picture = _frame.PhotoSize;
            if (_mode == Mode.Clicks)
            {
                // Clicks are marked in the size of the photo that was cut: a
                // photo of another size (the window changed) takes none.
                bool same = _cutFrame != null && _frame.PhotoSize == _cutFrame.Size;
                _marks.AllowClicks = same;
                _marks.ShowCut = _shot == _cutShot;
            }
            _frame.Badge = s == null ? "" : MainForm.TakeClock(s.T) + " · foto " + (_shot + 1) + " de " + _rec.Shots.Count;
            _frame.Missing = photo == null && s != null;
            _frame.Hits = _mode == Mode.Test ? HitsAt(_shot) : null;
            _frame.Invalidate();
            _strip.Current = _shot;
            _strip.Invalidate();
            _moments.Current = _shot;
            _moments.Invalidate();
            _time.Text = Making ? ShotWords(_shot) : (s == null ? "0:00" : MainForm.TakeClock(s.T)) + " / " + MainForm.TakeClock(_rec.DurationMs);
            // While one is made, the frame is the photo's own size.
            if (_built && Making && sizeBefore != _frame.PhotoSize) LayoutAll();
        }

        // "foto 12 de 42 · 0:20"
        private string ShotWords(int shot)
        {
            if (shot < 0 || shot >= _rec.Shots.Count) return "";
            return "foto " + (shot + 1) + " de " + _rec.Shots.Count + " · " + MainForm.TakeClock(_rec.Shots[shot].T);
        }

        internal void TogglePlay()
        {
            if (_playing) { StopPlaying(); return; }
            if (_shot >= _rec.Shots.Count - 1) GoTo(0);
            _playing = true;
            _btnPlay.Icon = Icons.Pause;
            _btnPlay.AccessibleName = "Pausar";
            _play.Start();
        }

        private void StopPlaying()
        {
            if (!_playing) return;
            _playing = false;
            _play.Stop();
            _btnPlay.Icon = Icons.Play;
            _btnPlay.AccessibleName = "Tocar";
        }

        // ---- the modes -------------------------------------------------------------

        // 3.6: a reaction being made (or its photo, or where it clicks, changed).
        private bool Making { get { return _mode == Mode.Cut || _mode == Mode.Clicks; } }

        // During a recovery no macro runs: one click for each screen, and
        // nothing else to choose.
        private bool OneClick
        {
            get
            {
                if (_teach.Length > 0) return true;
                if (_flow == null) return false;
                if (_editId.Length > 0) return FlowScope.InRecovery(_flow, _flow.NodeOf(_editId));
                return !OnLine && !IsGlobal && !IsAfter && FlowScope.InRecovery(_flow, PlaceNode);
            }
        }

        // Another photo for one that does not click: nothing else of it changes.
        private bool PhotoOnly
        {
            get
            {
                var r = _working != null ? null : EditingReaction();
                return r != null && !_points && (_more || r.Act != "clicks");
            }
        }

        // What this screen asks, over the photo, and what the answer is for.
        private void Ask()
        {
            var r = EditingReaction();
            string name = Flow.Clean(_name.Text, 60), when = name.Length == 0 || name == _autoName ? "essa tela" : name;
            if (_mode == Mode.Clicks)
            {
                _ask.Text = _teach == WayTarget ? "Onde ele clica para fechar " + when + "?"
                          : ActFixed ? "Onde ele clica quando " + when + " aparecer?"
                          : "O que ele faz quando " + when + " aparecer?";
                _askNote.Text = _teach == WayTarget ? "Um clique por tela, até voltar ao começo" : _placeWords;
                return;
            }
            if (r != null)
            {
                string shown = _flow != null ? _flow.DisplayNameOf(r) : r.Name;
                int n = r.Images.Count;
                if (_points && n > 0)
                {
                    _ask.Text = "Marcar o clique de " + shown;
                    _askNote.Text = "Mostre a tela de novo e marque o clique. A foto da reação não muda.";
                    return;
                }
                _ask.Text = _more ? "Mais uma foto para " + shown : n == 0 ? "Qual tela " + shown + " deve reconhecer?" : "Trocar a foto de " + shown;
                _askNote.Text = _more ? "Vale qualquer uma delas"
                              : n > 1 ? (_editImage >= 0 ? "Foto " + (_editImage + 1) + " de " + n + ": as outras continuam" : "A foto nova toma o lugar das " + n + " que ela tem")
                              : r.Act == "clicks" ? "Depois você confere onde ele clica" : "Só a foto e o recorte mudam";
                return;
            }
            _ask.Text = _teach == WayTarget ? "Qual tela ele precisa fechar?" : _teach == StartTarget ? "Qual é a tela do começo?" : "Qual tela ele deve reconhecer?";
            _askNote.Text = _teach == WayTarget ? "Um clique por tela, até voltar ao começo"
                          : _teach == StartTarget ? "Quando ela aparecer, o fluxo recomeça, sem clicar"
                          : _stage ? "Quando ela aparecer, o fluxo passa para outro macro"
                          : _placeWords;
        }

        // It clicks, and that is not in question here.
        private bool ActFixed { get { return _points || OneClick; } }

        // "Para a etapa 2 · Colocar unidades": the place, as the map names it.
        private string PlaceWords()
        {
            if (_flow == null || TargetGone) return "";
            var r = EditingReaction();
            if (r != null ? r.Everywhere : IsGlobal) return "Vale em qualquer etapa";
            var after = r != null ? null : IsAfter ? _flow.FindReaction(_after) : OnLine && _line.Steps.Count > 0 ? _line.Steps[_line.Steps.Count - 1] : null;
            if (after != null) return "Para vir depois de " + _flow.DisplayNameOf(after);
            string at = new FlowPlaces(_flow, FlowWords.MacroName(_flow.Main)).Title(r != null ? _flow.NodeOf(r.Id) ?? "" : PlaceNode);
            return at.Length == 0 ? "" : (r != null ? "Na " : "Para a ") + char.ToLowerInvariant(at[0]) + at.Substring(1);
        }

        // Its place in the flow (an unnamed one is "Reação N" by it); -1: a new one.
        // 3.5: its place in its own list (the globals', the main's, a branch's).
        private int EditingIndex()
        {
            if (_editId.Length == 0 || _flow == null) return -1;
            var r = _flow.FindReaction(_editId);
            return r == null ? -1 : _flow.NumberOf(r) - 1;
        }

        // 3.5: where a new reaction goes (the branch chosen on the page), and
        // the list it joins there. Null: that branch is not in the flow any more.
        private List<Reaction> TargetList(Flow f)
        {
            if (f == null || _place == null) return null;
            return string.IsNullOrEmpty(PlaceNode) ? f.Reactions : f.ReactionsOf(PlaceNode);
        }

        // No other fits there: 12 are looked for at once (a branch's with the globals).
        private bool TargetFull(Flow f)
        {
            if (OnLine) return FlowsPage.CannotAddAtLineEnd(f) != null;   // 3.5.5
            if (IsGlobal) return FlowsPage.CannotAddGlobal(f) != null;   // 3.5.6
            if (IsAfter) return FlowsPage.CannotFollow(f, _after) != null;   // 3.6
            var list = TargetList(f);
            if (list == null) return true;
            if (FlowsPage.TotalFull(f)) return true;   // 3.5: 200 in the whole flow
            int globals = string.IsNullOrEmpty(PlaceNode) ? 0 : f.Reactions.FindAll(x => x.Everywhere).Count;
            return list.Count + globals >= Flow.MaxReactions;
        }

        // 3.5.15 (D3): the count of photos said in its singular when one.
        internal static string NearlyAlwaysText(int total)
        {
            return (total == 1 ? "Este pedaço aparece na única foto da rodada" : "Este pedaço aparece em quase todas as " + total + " fotos da rodada") +
                   ": a reação agiria o tempo todo. Recorte o que só aparece nesta tela.";
        }

        internal static string PassedText(int shots)
        {
            return (shots == 1 ? "Cada reação passou pela única foto." : "Cada reação passou pelas " + shots + " fotos.") +
                   " As marcas na tira mostram onde ela agiria; o tracejado é quase: parecido, mas abaixo do mínimo.";
        }

        // The number a new one gets there ("Reação N").
        private int NewNumber()
        {
            if (OnLine) return _line.Steps.Count + 1;   // 3.5.5
            if (IsGlobal) return _flow == null ? 1 : _flow.Reactions.FindAll(x => x.Everywhere).Count + 1;   // 3.5.6
            if (IsAfter) return 1;   // the first of its place
            var list = TargetList(_flow);
            if (list == null) return 1;
            return (string.IsNullOrEmpty(PlaceNode) ? list.FindAll(x => !x.Everywhere).Count : list.Count) + 1;
        }

        // 3.5.6: the places a new reaction can go, each with what it means:
        // the line's next step (when it has an end), a reaction extra in the
        // whole flow, and the box chosen on the page (or the main).
        private void FillTargets()
        {
            var places = new List<PlaceList.Place>();
            if (_flow != null && _teach.Length > 0)
            {
                var wait = _flow.FindNode(_targetNode);
                if (wait != null) places.Add(BoxPlace(wait));   // nowhere else
            }
            else if (_flow != null)
            {
                bool lineOpen = _line != null && _line.Open;
                var follows = _after.Length == 0 ? null : _flow.FindReaction(_after);
                if (follows != null)
                    places.Add(new PlaceList.Place
                    {
                        Key = AfterTarget, Icon = Icons.Next, Title = "Depois de " + _flow.DisplayNameOf(follows),
                        Detail = "O fluxo espera esta tela depois que a de " + _flow.DisplayNameOf(follows) + " sair."
                    });
                // (Right after the last one and at the end of the way: one place.)
                if (lineOpen && (follows == null || _line.Steps.Count == 0 || _line.Steps[_line.Steps.Count - 1] != follows)) places.Add(StepPlace());
                places.Add(new PlaceList.Place
                {
                    Key = GlobalPlace, Icon = Icons.Flow, Title = "Em qualquer etapa",
                    Detail = "Se esta tela aparecer a qualquer hora, ela age e o fluxo segue de onde estava."
                });
                var node = _targetNode.Length == 0 ? null : _flow.FindNode(_targetNode);
                // The box where the line ends is the next step (above).
                if (node != null && !(lineOpen && _line.EndNode == node.Id)) places.Add(BoxPlace(node));
                else if (node == null && !(lineOpen && _line.EndNode == "")) places.Add(MainPlace());
            }
            if (!places.Exists(x => x.Key == _place) && !TargetGone) _place = places.Count > 0 ? places[0].Key : "";
            _places.SetPlaces(places, _place);
        }

        // The step in the box `nodeId` ("" the main): its number (0: none).
        private int StepIn(string nodeId)
        {
            if (_line == null) return 0;
            for (int i = 0; i < _line.Steps.Count; i++)
                if ((_flow.NodeOf(_line.Steps[i].Id) ?? "") == (nodeId ?? "")) return i + 1;
            return 0;
        }

        private PlaceList.Place StepPlace()
        {
            var last = _line.Steps.Count == 0 ? null : _line.Steps[_line.Steps.Count - 1];
            var place = new PlaceList.Place { Key = StepTarget, Icon = Icons.Right, Title = last == null ? "Na etapa 1" : "Depois de " + _flow.DisplayNameOf(last) };
            if (last == null) place.Detail = "O fluxo olha por esta tela desde o começo.";
            // Its last one continues a macro: that macro would stop there.
            else if (FlowsPage.LineEndStopsMacro(_flow, _line)) place.Detail = "O macro da etapa não continua depois dela: o fluxo passa a esperar esta tela.";
            else place.Detail = "O fluxo espera esta tela depois que a de " + _flow.DisplayNameOf(last) + " sair.";
            return place;
        }

        // The reaction the way leaves that box by, as its places name it.
        private string BesideWords(string nodeId)
        {
            int k = StepIn(nodeId);
            return k == 0 ? "" : "Olhada junto de " + _flow.DisplayNameOf(_line.Steps[k - 1]) + ", só enquanto o fluxo está ali.";
        }

        private PlaceList.Place BoxPlace(FlowNode node)
        {
            string beside = BesideWords(node.Id);
            return new PlaceList.Place
            {
                Key = node.Id, Icon = Icons.Eye,
                Title = node.IsWatch ? "Só nesta espera" : string.IsNullOrEmpty(node.Macro) ? "Só nesta etapa" : "Só na etapa do " + FlowsPage.NodeName(node),
                Detail = beside.Length > 0 ? beside : "Olhada só enquanto o fluxo está ali, junto das reações de lá."
            };
        }

        private PlaceList.Place MainPlace()
        {
            string beside = BesideWords("");
            return new PlaceList.Place
            {
                Key = "", Icon = Icons.Play, Title = "Só na etapa 1",
                Detail = beside.Length > 0 ? beside : "Olhada enquanto o fluxo está nela, junto das outras de lá (a de cima vence)."
            };
        }

        private bool TargetsShown { get { return _mode == Mode.Browse && _flow != null && _editId.Length == 0 && _working == null && _places.Count > 1; } }

        // 3.5.6: after a new one is saved, until the next one starts.
        private bool SavedWanted { get { return _mode == Mode.Browse && _savedSay != null && _editId.Length == 0 && _working == null; } }

        // A pin on the strip for each reaction cut from this recording: its
        // step's number when it is one, a dot when not.
        private List<StripPin> Pins()
        {
            var pins = new List<StripPin>();
            if (_flow == null) return pins;
            foreach (var r in _flow.AllReactions())
                if (r.SourceRecording == _rec.Id && r.SourceMs >= 0)
                    pins.Add(new StripPin { Ms = r.SourceMs, Step = _line == null ? 0 : _line.NumberOf(r) });
            return pins;
        }

        // Opened from the reaction's window (what is chosen goes back to it).
        internal bool ForReactionWindow { get { return _working != null; } }
        internal bool MatchesPhoto(Flow before) { return ReactionPhoto.SameEdit(before, _flow, _editId); }
        internal string FromText { get { return _fromWanted ? _from.Text : ""; } }

        private Reaction EditingReaction()
        {
            if (_working != null) return _working;
            if (_editId.Length == 0 || _flow == null) return null;
            return _flow.FindReaction(_editId);
        }

        private int ReadyReactions()
        {
            int n = 0;
            if (_flow != null) foreach (var r in _flow.AllReactions()) if (!r.Off && r.HasImage) n++;
            return n;
        }

        internal void StartCut()
        {
            if (_flow == null || (_editId.Length == 0 && TargetFull(_flow))) return;
            StopPlaying();
            _mode = Mode.Cut;
            _said = "";
            _placeWords = PlaceWords();
            _marks.MaxClicks = OneClick ? 1 : Flow.MaxClicks;
            _marks.AllowCut = true;
            _marks.AllowClicks = false;
            _marks.FaintClicks = false;
            _marks.ShowCut = true;
            _marks.ForgetUndo();
            _marks.Reference = Rectangle.Empty;
            _marks.Set(Rectangle.Empty, null);
            _cutShot = -1;
            _cutFrame = null;
            // Its place's number ("Reação 4"), past any name another reaction
            // of the flow already has (S1).
            if (_name.Text.Length == 0 || _name.Text == _autoName)
                _name.Text = _autoName = FlowsPage.NewReactionName(_flow, "Reação ", NewNumber());
            _savedSay = null;
            _verdictWarn = "Arraste na foto em volta do que só aparece nessa tela: um título, um aviso, um botão.";
            _frame.Cutting = true;
            ShowShot();
            ShowSide();
            FocusPhotos();
        }

        // The keyboard on the photos (← and →), not in the name.
        private void FocusPhotos() { if (_btnFwd.CanSelect) ActiveControl = _btnFwd; }

        // "Escolher na gravação": the reaction's own cut and clicks, where it was cut.
        private void BeginEdit(Reaction r)
        {
            // Its own name, or the one the page shows for it (StartCut put
            // "Reação N+1" in the field of an unnamed one).
            int at = EditingIndex();
            // An unnamed one (an old file) gets a fresh default, unique in the flow (3.5.16, S1).
            _name.Text = string.IsNullOrEmpty(r.Name) ? FlowsPage.NewReactionName(_flow, "Reação ", at >= 0 ? at + 1 : NewNumber()) : r.Name;
            StartCut();
            var s = _rec.Shots[_shot];
            if (r.Images.Count > 0 && !_more)
            {
                var im = r.Images[_editImage > 0 && _editImage < r.Images.Count ? _editImage : 0];   // 3.5.2: the one it replaces
                double kx = s.W / (double)Math.Max(1, im.RefW), ky = s.H / (double)Math.Max(1, im.RefH);
                var cut = Rectangle.FromLTRB((int)Math.Round(im.X * kx), (int)Math.Round(im.Y * ky),
                                             (int)Math.Round((im.X + im.W) * kx), (int)Math.Round((im.Y + im.H) * ky));
                _marks.Set(cut, ReactionPhoto.PointsOn(r, new Size(s.W, s.H)));
                _marks.ForgetUndo();
                _marks.Reference = cut;   // a new cut leaves it dashed beside
                // 3.6: only where it clicks, and this is the very photo it was
                // cut from: straight to the clicks.
                if (_points && r.Act == "clicks" && _editImage <= 0 && r.SourceRecording == _rec.Id && r.SourceMs >= 0 && _rec.ShotAt(r.SourceMs) == _shot)
                {
                    var frame = FramePixels();
                    if (frame != null && CaptureSession.CutProblem(frame, _marks.Cut) == null) { _straight = true; ToClicks(); }
                }
            }
        }

        private void MarksChanged()
        {
            _said = "";
            if (_mode == Mode.Cut)
            {
                InvalidateSearch();
                ShowSide();
                _debounce.Start();
            }
            else if (_mode == Mode.Clicks) ShowSide();
            _frame.Invalidate();
        }

        private void InvalidateSearch()
        {
            _gen++;
            _debounce.Stop();
            _cutSearch = null;
            _verdictWarn = "";
            _counting = false;
            _done = 0;
        }

        private bool CurrentSearch(int gen, Mode mode)
        {
            return !_closed && !IsDisposed && gen == _gen && _mode == mode
                && (mode != Mode.Cut || (_shot == _searchShot && _marks.Cut == _searchCut && !_marks.Pressed));
        }

        // Whether the cut can be used, then in how many photos it shows up
        // (off the window's thread; a newer cut makes an older count moot).
        internal void Recount()
        {
            if (_closed || IsDisposed || _mode != Mode.Cut) return;
            InvalidateSearch();
            int gen = _gen;
            var cut = _marks.Cut;
            _searchShot = _shot;
            _searchCut = cut;
            var frame = FramePixels();
            if (cut.IsEmpty)
            {
                _verdictWarn = "Arraste na foto em volta do que só aparece nessa tela: um título, um aviso, um botão.";
                _counting = false;
                ShowSide();
                return;
            }
            string problem = frame == null ? "Esta foto não pôde ser lida." : CaptureSession.CutProblem(frame, cut);
            if (problem != null) { _verdictWarn = problem; _counting = false; ShowSide(); return; }
            var needle = frame.Crop(cut);
            var probe = new FlowRunReaction
            {
                Name = "recorte",
                NearOnly = true,
                MinScore = ImageFind.DefaultMinScore,
                Images = new List<FlowRunImage> { new FlowRunImage { Needle = needle, Cut = cut, Ref = frame.Size } }
            };
            _counting = true;
            _done = 0;
            _total = _rec.Photos;
            _verdictWarn = "";
            ShowSide();
            var rec = _rec;
            ThreadPool.QueueUserWorkItem(delegate
            {
                RecordingSearch found = null;
                try
                {
                    found = RecordingSearch.Run(rec, new List<FlowRunReaction> { probe }, delegate { return _closed || gen != _gen; },
                        delegate(int n, int of) { if (n % 20 == 0) Post(delegate { if (CurrentSearch(gen, Mode.Cut)) { _done = n; ShowSide(); } }); });
                }
                catch { found = null; }
                Post(delegate
                {
                    if (!CurrentSearch(gen, Mode.Cut)) return;
                    _counting = false;
                    _cutSearch = found;
                    if (found == null || found.Cancelled) { _verdictWarn = "Não consegui contar nas fotos."; ShowSide(); return; }
                    int seconds = found.Seconds(0), total = _rec.Shots.Count;
                    _verdictWarn = RecordingSearch.NearlyAlways(seconds, total)
                        ? NearlyAlwaysText(total)
                        : null;
                    ShowSide();
                });
            });
        }

        private void Post(Action a)
        {
            if (_closed || IsDisposed || !IsHandleCreated) return;
            Action guarded = delegate { if (!_closed && !IsDisposed) a(); };
            var queue = SearchPostForTests;
            if (queue != null) { queue(guarded); return; }
            try { BeginInvoke(guarded); } catch (InvalidOperationException) { }
        }

        internal bool Counting { get { return _counting; } }
        internal bool CanNext { get { return CurrentSearch(_gen, Mode.Cut) && !_counting && _verdictWarn == null && _cutSearch != null; } }
        internal string VerdictText { get { return _verdict.Text; } }
        internal string SayText { get { return _say.Text; } }
        internal bool SayDropped { get; private set; }   // the hint left out: no room
        internal bool TargetDropped { get; private set; }   // 3.5.5: where a new one goes, left out too
        internal int ReplacedImage { get { return _replaced; } }   // 3.5.2: of several pictures, the one saved over (-1: none)

        internal void Next()
        {
            if (!CanNext) return;
            // The screen of the start and the one a stage comes after are only
            // looked at, and another photo changes nothing else: saved here.
            bool done = _teach == StartTarget || _stage || PhotoOnly;
            if (!done) { ToClicks(); return; }
            _cutShot = _shot;
            _cutFrame = FramePixels();
            _cutRect = _marks.Cut;
            _mode = Mode.Clicks;
            string act = _actNow;
            if (!PhotoOnly) _actNow = "none";
            if (Save() == null) return;
            string said = _said;
            _actNow = act;
            BackToCut();
            Say(said);   // not saved: said on the same screen
        }

        // From the photo and its cut to what the reaction does.
        private void ToClicks()
        {
            _cutShot = _shot;
            _cutFrame = FramePixels();
            _cutRect = _marks.Cut;
            InvalidateSearch();
            _mode = Mode.Clicks;
            _said = "";
            if (ActFixed) _actNow = "clicks";
            _marks.AllowCut = false;
            ApplyAct();
            _marks.ClickInsideCut = false;
            // Desfazer takes the clicks back, the ones of before too; never the cut.
            _marks.SeedUndoByClicks();
            _frame.Cutting = false;
            ShowShot();
            ShowSide();
            FocusPhotos();
        }

        private void BackToCut()
        {
            if (_mode != Mode.Clicks) return;
            _mode = Mode.Cut;
            _said = "";
            if (_cutShot >= 0 && _cutShot != _shot) { _shot = _cutShot; }
            _marks.AllowCut = true;
            _marks.AllowClicks = false;
            _marks.FaintClicks = false;
            _marks.ShowCut = true;
            _marks.ForgetUndo();   // the clicks' steps are not undone from the cut
            _frame.Cutting = true;
            ShowShot();
            Recount();
        }

        // 3.5.1: the photo takes clicks only while the Ação is Clicar; the ones
        // marked stay (faint), for a way back to it.
        private void ApplyAct()
        {
            CheckActMacro(_flow);
            bool clicking = _mode == Mode.Clicks && _actNow == "clicks";
            _marks.AllowClicks = clicking;
            _marks.FaintClicks = _mode == Mode.Clicks && !clicking;
            _frame.Invalidate();
        }

        private LibraryEntry ChosenActMacro()
        {
            foreach (var m in _actMacros)
                if (string.Equals(FlowLibrary.MacroFileOf(m.Path), _actFile, StringComparison.OrdinalIgnoreCase)) return _actFile.Length > 0 ? m : null;
            return null;
        }

        // Check a selection on the actual file, not the entry's cached
        // metadata. Never reload files on paint or while moving the mouse.
        private void CheckActMacro(Flow flow)
        {
            _actProblem = _actNow != "macro" || _actRecordNew || _actFile.Length == 0 ? null
                : flow == null ? "Não consegui ler o fluxo."
                : FlowsPage.CheckActMacro(flow.Main, _actFile);
        }

        // Whether what it does is complete: clicks marked, a macro chosen, or nothing.
        private bool ActReady
        {
            get { return _actNow == "macro" ? (_actFile.Length > 0 && _actProblem == null) || _actRecordNew : _actNow == "none" || _marks.Clicks.Count > 0; }
        }

        // For the tests.
        internal string ActNow { get { return _actNow; } }
        internal Segmented ActControl { get { return _act; } }
        internal MacroField ActMacroControl { get { return _actMacro; } }
        internal bool CanSave { get { return _mode == Mode.Clicks && _save.Enabled; } }
        internal bool ActRecordNew { get { return _actRecordNew; } }
        internal string SaveCaption { get { return _save.Caption; } }
        // 3.5.2: the reaction whose macro is recorded once the window closes.
        internal MacroForReaction RecordMacroFor { get; private set; }
        internal IList<string> StepNames { get { return new[] { _stepPhoto.Title, _stepCut.Title, _stepName.Title }; } }

        // Esc, Cancelar: to the photos of the round; from there, or when the
        // page asked for this one reaction, the window closes.
        internal void Back()
        {
            if (_mode == Mode.Browse) { Close(); return; }
            InvalidateSearch();
            _mode = Mode.Browse;
            _frame.Cutting = false;
            _marks.AllowCut = false;
            _marks.AllowClicks = false;
            _marks.Set(Rectangle.Empty, null);
            _marks.ForgetUndo();
            if (_editId.Length > 0 || (_guide && !BannerWanted)) { Close(); return; }
            ShowShot();
            ShowSide();
        }

        // The reaction goes into the flow (read again: the page may have
        // changed it meanwhile), with where in the recording it came from.
        internal string Save()
        {
            if (_mode != Mode.Clicks || _cutFrame == null) return "nada para salvar";
            bool photoOnly = PhotoOnly;   // 3.6: what it does stays as it is
            Flow f = null;
            if (!photoOnly && _actNow == "macro" && !_actRecordNew && _actFile.Length > 0)
            {
                try { f = Flow.Load(_flowPath); }
                catch (Exception ex) { Say("Não consegui ler o fluxo: " + ex.Message); return ex.Message; }
                CheckActMacro(f);
                if (_actProblem != null) { ShowSide(); return _actProblem; }
            }
            // 3.5.1: what it does, complete (Salvar is off until it is).
            if (!photoOnly && !ActReady) { ShowSide(); return "ação incompleta"; }
            bool keepPhoto = _points && _working == null && EditingReaction() != null && EditingReaction().HasImage;
            string why;
            ReactionImage image = null;
            if (!keepPhoto)
            {
                image = ReactionForm.ImageFrom(_cutFrame, _cutRect, out why);
                if (image == null) { Say(why); return why; }
            }
            if (_working != null)
            {
                // Back to the reaction's window: nothing is written here.
                var pick = new ReactionPick { Image = image, SourceRecording = _rec.Id, SourceMs = _rec.Shots[_cutShot].T, Photo = _cutFrame,
                                              ClickRefW = _cutFrame.Width, ClickRefH = _cutFrame.Height,
                                              Act = _actNow, Macro = _actNow == "macro" ? _actFile : "" };
                if (_actNow == "clicks") pick.Clicks = ReactionPhoto.ClicksAt(_working, _marks.Clicks);
                Picked = pick;
                Close();
                return null;
            }
            string name = Flow.Clean(_name.Text, 60);
            // 3.5.16 (S1): a new one is never saved without a name: its default,
            // unique in the flow (one edited keeps its own, below).
            if (name.Length == 0 && _editId.Length == 0) name = FlowsPage.NewReactionName(_flow, "Reação ", NewNumber());
            bool recordMacro = !photoOnly && _actNow == "macro" && _actRecordNew;
            // A reaction made on a recording that stopped by itself keeps it:
            // it goes into the flow's place first (the reaction says where it came from).
            // Teaching only needs the crop. Replacing a previous recording
            // is a separate, explicit choice in the interrupted-round banner.
            if (Pending && _teach.Length == 0)
            {
                string kept = KeepPending != null ? KeepPending() : "sem como guardar as fotos";
                if (kept != null) { Say("Não consegui pôr estas fotos no fluxo: " + kept); return kept; }
                _kept = true;
                FillBanner();
                f = null; // linking changed the flow on disk
            }
            if (_teach.Length > 0)
            {
                if (_teachScreen == null) { Say("Abra a recuperação outra vez para ensinar esta tela."); return "edição encerrada"; }
                f = _flow;
            }
            try { if (f == null) f = Flow.Load(_flowPath); }
            catch (Exception ex) { Say("Não consegui ler o fluxo: " + ex.Message); return ex.Message; }
            if (f == null) { Say("Não consegui ler o fluxo."); return "fluxo ilegível"; }
            Reaction r;
            bool one = false;   // 3.5.2: one picture of several replaced
            if (_editId.Length > 0)
            {
                r = f.FindReaction(_editId);
                if (r == null) { Say("Essa reação não está mais no fluxo."); return "reação sumiu"; }
                if (!MatchesPhoto(f) || _editImage >= r.Images.Count)
                {
                    Say(ReactionPhoto.Changed);
                    return ReactionPhoto.Changed;
                }
                // An old one with no name, edited with the field emptied: a name of its own.
                if (name.Length == 0 && string.IsNullOrWhiteSpace(r.Name)) name = FlowsPage.NewReactionName(f, "Reação ", f.NumberOf(r));
                if (recordMacro)
                {
                    // 3.5.2: nothing of it changes until its new macro exists.
                    RecordMacroFor = new MacroForReaction
                    {
                        Expected = FlowRecordTarget.ReactionBinding(_flow, _flow.FindReaction(_editId)),
                        ReactionId = r.Id,
                        Pending = new ReactionChange
                        {
                            Images = new List<ReactionImage> { image },
                            Name = name.Length > 0 ? name : null,
                            SourceRecording = _rec.Id,
                            SourceMs = _rec.Shots[_cutShot].T,
                            ImageIndex = _editImage
                        }
                    };
                    Close();
                    return null;
                }
                if (_more)
                {
                    if (r.Images.Count >= Flow.MaxImagesPerReaction)
                    {
                        Say(_flow.DisplayNameOf(r) + " já tem " + Flow.MaxImagesPerReaction + " fotos, o máximo. Troque ou tire uma delas.");
                        return "cheia";
                    }
                    r.Images.Add(image);
                }
                else if (!keepPhoto) one = FlowsPage.PutImage(r, image, _editImage);   // 3.5.2: of several, the one on show
                r.ClearCheck();
            }
            else
            {
                r = new Reaction { Where = "near", MinScore = ImageFind.DefaultMinScore, Then = "continue" };
                r.Images.Add(image);
                if (OnLine)
                {
                    if (!FlowsPage.SameRoute(_line, f.Line(true)))
                    {
                        Say("O fluxo mudou. Abra as fotos de novo e escolha onde criar a reação.");
                        return "linha alterada";
                    }
                    string lineWhy = FlowsPage.CannotAddAtLineEnd(f);
                    if (lineWhy != null) { Say(lineWhy); return "cheio"; }
                    if (!f.AddAtLineEnd(r)) { Say("O caminho do fluxo não tem mais um fim só (ele mudou na página)."); return "linha sem fim"; }
                }
                else if (IsAfter)
                {
                    string afterWhy = FlowsPage.PutAfter(f, _after, r);
                    if (afterWhy != null) { Say(afterWhy); return "caminho alterado"; }
                }
                else
                {
                    // 3.5: into the branch chosen on the page (the main's list when none).
                    var list = TargetList(f);
                    if (list == null) { Say("A etapa escolhida na página não está mais no fluxo."); return "etapa sumiu"; }
                    if (TargetFull(f)) { Say(FullText()); return "cheio"; }
                    if (IsGlobal) { r.Everywhere = true; list.Add(r); }   // 3.5.6: a reaction extra, in the whole flow
                    else if (_teach.Length == 0) f.AddBeside(PlaceNode, r);
                }
            }
            if (!keepPhoto && name.Length > 0) r.Name = name;
            if (_teach == StartTarget) { r.Then = "back"; r.BackTo = ""; }
            // 3.5.1: what it does, as chosen in the step (the clicks only when it clicks).
            if (photoOnly) { }
            else if (_actNow == "clicks")
            {
                r.Clicks = ReactionPhoto.ClicksAt(r, _marks.Clicks);
                r.Act = "clicks";
                r.ClickRefW = _cutFrame.Width;
                r.ClickRefH = _cutFrame.Height;
                if (keepPhoto)
                {
                    why = ReactionPhoto.PointsProblem(r, _editImage, FlowPreviewSession.ResolveLocalMacro(f.Main));
                    if (why != null) { Say(why); return why; }
                }
            }
            else
            {
                r.Act = _actNow;
                if (_actNow == "macro") r.Macro = recordMacro ? "" : _actFile;   // 3.5.2: its macro comes next
                r.Clicks = new List<ReactionClick>();
            }
            if (!Pending && !_more && !keepPhoto && (!one || _editImage == 0))   // the recording's photo is the first picture's
            {
                r.SourceRecording = _rec.Id;
                r.SourceMs = _rec.Shots[_cutShot].T;
            }
            if (_teach.Length > 0)
            {
                string refused = _teachScreen(r);
                if (refused != null) { Say(refused); return refused; }
                Close();
                return null;
            }
            try { FlowLibrary.SaveOver(f, _flowPath); }
            catch (Exception ex) { Say("Não consegui salvar o fluxo: " + ex.Message); return ex.Message; }
            SavedReactionId = r.Id;
            if (one) _replaced = _editImage;
            if (recordMacro) RecordMacroFor = new MacroForReaction
            {
                ReactionId = r.Id, NewReaction = true, Expected = FlowRecordTarget.ReactionBinding(f, r)
            };
            // 3.5.5: a new one (not one cut again, nor one whose macro is
            // recorded next): the window stays, for the next step. 3.6: unless
            // the page asked for this one: it goes back there, chosen.
            if (_editId.Length > 0 || recordMacro || _guide) { Close(); return null; }
            SavedCount++;
            // A saved reaction is already on disk. The exit now completes this
            // visit; it must not read like Cancelar or discarding the work.
            _close.Caption = "Concluir";
            _close.Icon = Icons.Check;
            _close.Role = ButtonRole.Success;
            AfterNewSaved(f, "Reação salva" + (name.Length > 0 ? " (" + name + ")" : ""));
            return null;
        }

        // Back to the recording, with the flow as saved: the line, the pins and
        // the place of the next one as they are now.
        private void AfterNewSaved(Flow f, string what)
        {
            _flow = f;
            _line = f.Line(true);
            InvalidateSearch();
            _mode = Mode.Browse;
            _frame.Cutting = false;
            _marks.AllowCut = false;
            _marks.AllowClicks = false;
            _marks.FaintClicks = false;
            _marks.Set(Rectangle.Empty, null);
            _marks.ForgetUndo();
            _cutFrame = null;
            _cutShot = -1;
            _name.Text = "";
            _autoName = "";
            _actSyncing = true;
            try { _actNow = "clicks"; _act.SelectedIndex = 0; _actRecordNew = false; }
            finally { _actSyncing = false; }
            _strip.Pins = Pins();
            if (_place == AfterTarget && FlowsPage.OpenEnded(f.FindReaction(SavedReactionId))) _after = SavedReactionId;   // the next one, after this one
            FillTargets();
            bool more = !TargetFull(f);
            // 3.5.6: said in a box with the way on and the way back to the flow.
            _savedSay = what;
            _saved.Head = what;
            _saved.Body = !more ? FullText() + " Conclua para voltar ao fluxo."
                        : OnLine ? "Ande na tira até a próxima tela e crie outra, ou conclua."
                        : "Ande na tira até outra tela e crie mais uma, ou conclua.";
            _saved.MoreCaption = "Criar outra";
            _saved.ShowMore = more;
            ShowShot();
            ShowSide();
        }

        private void Say(string text) { _said = text ?? ""; ShowSide(); }

        // The branch chosen on the page is no longer in the flow.
        private bool TargetGone { get { return _place == null || (IsAfter && !FlowsPage.OpenEnded(_flow == null ? null : _flow.FindReaction(_after))) || (!OnLine && !IsGlobal && !string.IsNullOrEmpty(PlaceNode) && (_flow == null || _flow.FindNode(PlaceNode) == null)); } }

        // Why no other reaction fits where the new ones go.
        private string FullText()
        {
            if (_place == null) return "O destino mudou. Escolha onde criar a reação.";
            if (OnLine) return FlowsPage.CannotAddAtLineEnd(_flow) ?? "";   // 3.5.5
            if (IsGlobal) return FlowsPage.CannotAddGlobal(_flow) ?? "";   // 3.5.6
            if (IsAfter) return FlowsPage.CannotFollow(_flow, _after) ?? "";   // 3.6
            if (FlowsPage.TotalFull(_flow)) return "O fluxo já tem " + Flow.MaxAllReactions + " reações, o máximo de um fluxo.";
            if (string.IsNullOrEmpty(PlaceNode)) return "O fluxo já tem " + Flow.MaxReactions + " reações na etapa 1, o máximo.";
            var n = _flow == null ? null : _flow.FindNode(PlaceNode);
            if (n == null) return "Essa etapa não está mais no fluxo. Escolha onde criar a reação.";
            return FlowsPage.NodeSaid(n) + " já tem " + Flow.MaxReactions + " reações, contando as que valem em qualquer etapa: o máximo.";
        }

        // 3.5: whether two reactions are looked for at the same time (the same
        // list, or a global where the other one lives): only those can clash.
        private bool WatchedTogether(Reaction a, Reaction b)
        {
            string na = _flow.NodeOf(a.Id) ?? "", nb = _flow.NodeOf(b.Id) ?? "";
            if (a.Everywhere && b.Everywhere) return true;
            if (a.Everywhere) return GlobalIn(a, nb);
            if (b.Everywhere) return GlobalIn(b, na);
            return na == nb;
        }

        // A global is looked for in a node unless the node is in its own branch.
        private bool GlobalIn(Reaction g, string nodeId)
        {
            if (g.Next == null || string.IsNullOrEmpty(nodeId)) return true;
            var way = _flow.NodesBefore(nodeId);
            way.Add(nodeId);
            return !way.Contains(g.Next.Id);
        }

        // A reaction named as the test's rows say it: with its branch's macro.
        private string TestName(Reaction r)
        {
            string node = _flow.NodeOf(r.Id);
            return (string.IsNullOrEmpty(node) ? "" : FlowsPage.NodeName(_flow.FindNode(node)) + " · ") + ShownName(r);
        }

        // 3.5.16 (S1): a reaction of the file as the map says it (an old unnamed one too).
        private string ShownName(Reaction r) { return _flow != null ? _flow.DisplayNameOf(r) : r.Name ?? ""; }

        // ---- "Testar as reações nestas fotos" -------------------------------------------

        internal void StartTest()
        {
            if (_flow == null || ReadyReactions() == 0) return;
            StopPlaying();
            InvalidateSearch();
            _mode = Mode.Test;
            _marks.AllowCut = false;
            _marks.AllowClicks = false;
            int gen = _gen;
            _tested.Clear();
            var probes = new List<FlowRunReaction>();
            // 3.5: every node's, in the page's order (the globals first).
            var all = FlowsPage.MapOrder(_flow);
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (r.Off || !r.HasImage) continue;
                _tested.Add(r);
                var p = FlowRunReaction.LookOnly(r);
                p.Index = probes.Count;
                probes.Add(p);
            }
            _testSearch = null;
            _counting = true;
            _done = 0;
            _total = _rec.Photos;
            _frame.Cutting = false;
            ShowShot();
            ShowSide();
            var rec = _rec;
            ThreadPool.QueueUserWorkItem(delegate
            {
                RecordingSearch found = null;
                try
                {
                    found = RecordingSearch.Run(rec, probes, delegate { return _closed || gen != _gen; },
                        delegate(int n, int of) { if (n % 20 == 0) Post(delegate { if (CurrentSearch(gen, Mode.Test)) { _done = n; ShowSide(); } }); });
                }
                catch { found = null; }
                Post(delegate
                {
                    if (!CurrentSearch(gen, Mode.Test)) return;
                    _counting = false;
                    _testSearch = found != null && !found.Cancelled ? found : null;
                    BuildTestRows();
                    ShowShot();
                    ShowSide();
                });
            });
        }

        internal List<string> TestRows { get { return new List<string>(_testRows); } }

        private void BuildTestRows()
        {
            _testRows.Clear();
            var rows = new List<ResultRow>();
            var s = _testSearch;
            if (s == null) { _results.Rows = rows; return; }
            var lanes = new List<StripLane>();
            for (int i = 0; i < _tested.Count; i++)
            {
                var r = _tested[i];
                var acts = s.Acts(i);
                var near = s.Near(i, r.MinScore);
                int low, high;
                s.Range(i, out low, out high);
                var parts = new List<string>();
                bool unsearchable = s.NeverSearchable(i);
                parts.Add(unsearchable ? "não dá para procurar nestas fotos: a imagem foi recortada numa janela de outra forma"
                        : acts.Count == 0 ? "não apareceu nas fotos"
                        : "agiria " + (acts.Count == 1 ? "1 vez" : acts.Count + " vezes") + " (" + (low == high ? high + "%" : low + "% a " + high + "%") + ")");
                if (near.Count > 0)
                {
                    int best = 0;
                    foreach (var k in near) best = Math.Max(best, s.At(i, k).Score);
                    parts.Add("quase agiu em " + (near.Count == 1 ? "1 foto" : near.Count + " fotos") + " (" + best + "%, abaixo do mínimo de " + r.MinScore + "%)");
                }
                bool conflict = false;
                for (int j = 0; j < i; j++)
                {
                    // 3.5: only with one looked for at the same time. The run
                    // looks at the globals first: one below a branch's reaction
                    // (in the branch of another global) wins over it.
                    if (!WatchedTogether(_tested[j], r)) continue;
                    int both = s.Together(j, i);
                    if (both == 0) continue;
                    conflict = true;
                    bool upperWins = !(r.Everywhere && !_tested[j].Everywhere);
                    parts.Add("aparece junto com " + TestName(_tested[j]) + " em " + (both == 1 ? "1 foto" : both + " fotos") +
                              (upperWins ? "; a de cima vence" : "; esta vence: as que valem em qualquer etapa são olhadas antes"));
                }
                // Almost acting, or seen with another: to check, even when it never acted.
                string status = unsearchable ? "não dá" : near.Count > 0 || conflict ? "confira" : acts.Count == 0 ? "não apareceu" : "certo";
                var color = Palette[i % Palette.Length];
                rows.Add(new ResultRow { Color = color, Name = TestName(r), Detail = string.Join(" · ", parts.ToArray()), Status = status });
                _testRows.Add(TestName(r) + ": " + string.Join(" · ", parts.ToArray()) + " [" + status + "]");
                var lane = new StripLane { Color = color };
                foreach (var sp in s.Spans(i)) lane.On.Add(new KeyValuePair<int, int>(sp.Key, sp.Value));
                foreach (var k in near) lane.Near.Add(k);
                lanes.Add(lane);
            }
            _results.Rows = rows;
            _strip.Lanes = lanes;
        }

        private List<HitBox> HitsAt(int shot)
        {
            var hits = new List<HitBox>();
            var s = _testSearch;
            if (s == null) return hits;
            for (int i = 0; i < _tested.Count; i++)
            {
                var l = s.At(i, shot);
                var r = _tested[i];
                if (l.Match.IsEmpty) continue;
                if (l.Found) hits.Add(new HitBox { Area = l.Match, Color = Palette[i % Palette.Length], Label = ShownName(r) + " · " + l.Score + "%" });
                else if (!l.Unusable && l.Score >= r.MinScore - 10)
                    hits.Add(new HitBox { Area = l.Match, Color = _theme.Warning, Near = true, Label = ShownName(r) + " · " + l.Score + "% (abaixo de " + r.MinScore + "%: não age)" });
            }
            return hits;
        }

        // ---- the side ----------------------------------------------------------------------

        private bool _wasMaking;

        private void ShowSide()
        {
            bool browse = _mode == Mode.Browse, cut = _mode == Mode.Cut, clicks = _mode == Mode.Clicks, test = _mode == Mode.Test;
            _moments.Visible = browse;
            bool saved = SavedWanted;   // 3.5.6: its box has the way on and back
            _saved.Visible = saved;
            _create.Visible = browse && !saved;
            _test.Visible = browse;
            // How it ended, when it stopped by itself (it has its own "Fotografar outra rodada").
            _banner.Visible = BannerWanted;
            _again.Visible = AgainShown;
            _close.Visible = browse && !saved;
            var edited = Making ? EditingReaction() : null;
            // 3.6: one question at a time: the photo and its cut, then what it does.
            _ask.Visible = _askNote.Visible = _stripCap.Visible = Making;
            if (Making) Ask();
            _stepPhoto.Visible = _stepCut.Visible = cut;
            // Only a new one is named here.
            _nameOn = cut && edited == null;
            _stepName.Visible = _name.Visible = _nameOn;
            _btnPlay.Visible = !Making;
            _hint.Text = !Making ? "clique na tira para ir a qualquer ponto · ← e → andam uma foto"
                       : _rec.Moments.Count > 0 ? "▲ onde a tela mudou muito" : "";
            _strip.PlainFoot = Making;
            _frame.Plain = Making;
            string about = Making ? "" : Subtitle();
            if (Bar.Subtitle != about) { Bar.Subtitle = about; Bar.Invalidate(); }
            _fromWanted = edited != null && _working != null;
            _from.Visible = _fromWanted;
            if (_fromWanted)
                _from.Text = "Imagem da " + (_flow != null ? _flow.DisplayNameOf(edited) : edited.Name) + ". Cancelar volta para ela sem mudar nada.";
            _undoOn = Making && _marks.CanUndo;
            _undo.Visible = _undoOn;
            // Cancelar in every step of making a reaction: from the clicks the
            // only way out was Salvar (or back to the cut, to find it there).
            _cancel.Visible = Making;
            _next.Visible = cut;
            _liveOn = cut && !Pending && (edited == null ? _guide : _more);
            _live.Visible = _liveOn;
            _backCut.Visible = clicks && !_straight;
            _save.Visible = clicks;
            _actOn = clicks && !ActFixed;
            _act.Visible = _actOn;
            _actListOn = _actOn && _actNow == "macro";
            _actMacro.Visible = _actListOn;
            _save.Enabled = !clicks || ActReady;
            if (_working == null) _save.Caption = clicks && _actNow == "macro" && _actRecordNew ? "Salvar e gravar o macro" : "Salvar";   // 3.5.2
            _results.Visible = test && !_counting;
            _toBrowse.Visible = test;
            _frame.Hits = test ? HitsAt(_shot) : null;
            _strip.ShowLanes = test && _testSearch != null;
            if (browse)
            {
                _head.Text = "Momentos em que a tela mudou muito";
                bool full = _flow != null && _editId.Length == 0 && TargetFull(_flow);
                // 3.5.2: here the photo is only chosen (the cut comes after).
                // 3.5.5: the line's next step says its number.
                _create.Caption = _teach.Length > 0 ? "Usar esta tela" : "Criar reação com esta tela";
                _say.Text = _flow == null || full || saved ? "" : "Escolha a foto na tira e aperte " + _create.Caption + ": o recorte vem depois.";
                _create.Enabled = _flow != null && !full;
                _test.Enabled = ReadyReactions() > 0;
                // 3.5.6: where it goes is said by the places (with what each means).
                _note.Text = _flow == null ? "O fluxo destas fotos não pôde ser lido: dá para olhar, não para criar reações."
                           : full ? FullText() + (OnLine || IsGlobal || IsAfter || TargetGone ? "" : " Apague uma na página do fluxo para criar outra.")
                           : _rec.Moments.Count == 0 ? "Nenhum momento: a tela não mudou de repente nestas fotos. Ande pela tira."
                           : "O app só marca onde a tela mudou de repente de uma foto para a seguinte. O que aconteceu ali, você vê na foto.";
            }
            else if (cut)
            {
                _head.Text = _say.Text = "";   // the steps say it
                bool marked = !_marks.Cut.IsEmpty;
                if (_counting) _verdict.Set(VerdictBox.Kind.Wait, "Contando em quantas fotos ele aparece" + (_total > 0 ? ": " + _done + " de " + _total + "..." : "..."));
                else if (_verdictWarn == null && _cutSearch != null)
                {
                    // Few photos tell little (NearlyAlways asks for 20): in all of
                    // them, it is said, and left to the person.
                    int seen = _cutSearch.Seconds(0), shots = _rec.Shots.Count;
                    bool all = seen >= shots && shots > 1;
                    _verdict.Set(all ? VerdictBox.Kind.Hint : VerdictBox.Kind.Ok, "Aparece em " + seen + " das " + shots + " fotos: " +
                                 (all ? "confira se é só dessa tela." : _cutSearch.SpansText(0, 3) + "."));
                }
                else if (string.IsNullOrEmpty(_verdictWarn)) _verdict.Set(VerdictBox.Kind.Wait, "Solte o mouse para eu contar em quantas fotos ele aparece.");
                else _verdict.Set(marked ? VerdictBox.Kind.Warn : VerdictBox.Kind.Hint, _verdictWarn);
                _verdictOn = marked || _marks.Pressed;
                bool ready = CanNext;
                _next.Enabled = ready;
                _next.Caption = _points ? "Marcar o clique" : _stage ? "Usar e escolher o macro" : edited != null ? "Usar esta foto" : "Usar esta tela";
                _stepPhoto.State = marked ? GuideStep.Done : GuideStep.Now;
                _stepCut.State = ready ? GuideStep.Done : marked ? GuideStep.Now : GuideStep.Later;
                _stepName.State = ready ? GuideStep.Now : GuideStep.Later;
                _note.Text = _said;
            }
            else if (clicks)
            {
                // 3.5.1: the reaction's Ação, as on its card.
                _head.Text = "";
                _verdictOn = true;
                if (_actNow == "macro")
                {
                    var m = ChosenActMacro();
                    _say.Text = "";
                    // 3.5.2: its macro recorded next, and what stays if that is given up.
                    if (_actRecordNew)
                        _verdict.Set(VerdictBox.Kind.Ok, _editId.Length > 0
                            ? "Ao salvar, o app vai ao Controle gravar o macro novo. A reação só muda quando ele estiver gravado: se você desistir, ela fica como estava."
                            : "Ao salvar, a reação entra no fluxo e o app vai ao Controle gravar o macro dela. Se você desistir, ela fica sem macro.");
                    else if (_actProblem != null) _verdict.Set(VerdictBox.Kind.Warn, _actProblem);
                    else if (m != null) _verdict.Set(VerdictBox.Kind.Ok, "Roda o " + m.Name + " uma vez, quando ela aparecer.");
                    else if (_actMacros.Count == 0) _verdict.Set(VerdictBox.Kind.Warn, _actRecordOffered
                        ? "Não há na Biblioteca um macro que sirva neste fluxo: escolha Gravar um macro novo, na lista."
                        : "Não há na Biblioteca um macro que sirva neste fluxo. Escolha outra ação, ou grave um macro pelo painel da reação depois de salvar.");
                    else _verdict.Set(VerdictBox.Kind.Hint, "Nenhum macro escolhido ainda.");
                }
                else if (_actNow == "none")
                {
                    _say.Text = "";
                    _verdict.Set(VerdictBox.Kind.Ok, "Nada é clicado. No fluxo, você escolhe o que vem depois dela: ficar na etapa, avançar, voltar ou terminar.");
                }
                else
                {
                    _say.Text = "Clique na foto onde ele deve clicar.";
                    int n = _marks.Clicks.Count;
                    bool sameSize = _cutFrame != null && _frame.PhotoSize == _cutFrame.Size;
                    if (!sameSize) _verdict.Set(VerdictBox.Kind.Warn, "Esta foto tem outro tamanho (a janela mudou): marque os cliques numa foto do tamanho da do recorte.");
                    else if (n == 0) _verdict.Set(VerdictBox.Kind.Hint, "Nenhum clique ainda." + (_shot == _cutShot ? " O botão pode aparecer umas fotos depois: ande na tira." : "") +
                                                  (_actOn ? " Para não clicar, escolha Só olhar." : ""));
                    else
                    {
                        bool top = n >= _marks.MaxClicks;
                        _verdict.Set(VerdictBox.Kind.Ok, (n == 1 ? "1 clique marcado" : n + " cliques marcados" + (top ? ", o máximo" : "")) +
                                     ". Arraste o número para ajustar" + (top ? "." : ", ou clique em outro ponto para mais um."));
                    }
                }
                _note.Text = _said;
            }
            else
            {
                _head.Text = "Testar as reações nestas fotos";
                _say.Text = "";
                if (_counting) _verdict.Set(VerdictBox.Kind.Wait, "Procurando cada reação nas fotos: " + _done + " de " + _total + "...");
                _note.Text = _counting ? ""
                           : _testSearch == null ? "Não consegui procurar as reações nestas fotos."
                           : PassedText(_rec.Shots.Count);
            }
            if (!Making) _verdictOn = test && _counting;
            else if (_said.Length > 0) { _verdict.Set(VerdictBox.Kind.Warn, _said); _verdictOn = true; }
            _verdict.Visible = _verdictOn;
            if (_wasMaking == Making) { LayoutSide(); return; }
            // The question over the photo comes and goes with it.
            _wasMaking = Making;
            ShowShot();
            LayoutAll();
        }

        // ---- layout ---------------------------------------------------------------------------

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutAll();
        }

        private void LayoutAll()
        {
            if (!_built) return;
            int pad = Px(14), W = ClientSize.Width, H = ClientSize.Height;
            int top = Bar.Bottom + pad;
            int sideW = Px(260);
            if (Making) { LayoutPhoto(pad, top, W - pad * 2 - Px(18) - sideW, H - pad); LayoutSide(); return; }
            int timeH = Px(30) + Px(8) + Px(46) + Px(4) + Px(14) + Px(2) + Px(30);
            int frameW = W - pad * 3 - sideW;
            int frameH = H - top - pad - timeH - Px(10);
            _frame.Bounds = new Rectangle(pad, top, Math.Max(Px(200), frameW), Math.Max(Px(120), frameH));
            _sideX = _frame.Right + pad;
            _sideY = _frame.Top;
            int ty = _frame.Bottom + Px(10);
            int b = Px(30);
            _btnPlay.Bounds = new Rectangle(pad, ty, b, b);
            _btnBack.Bounds = new Rectangle(_btnPlay.Right + Px(6), ty, b, b);
            _btnFwd.Bounds = new Rectangle(_btnBack.Right + Px(6), ty, b, b);
            _time.TextAlign = ContentAlignment.MiddleLeft;
            _time.Bounds = new Rectangle(_btnFwd.Right + Px(10), ty, Px(96), b);
            int hintW = Draw.MeasureText(_hint.Text, _hint.Font, 0f).Width + Px(4);
            _hint.Bounds = new Rectangle(_frame.Right - hintW, ty, hintW, b);
            _hint.Visible = _hint.Left > _time.Right + Px(8);
            _strip.Bounds = new Rectangle(pad, ty + b + Px(8), _frame.Width, Px(46) + Px(4) + Px(14) + Px(2) + Px(30));
            _strip.StripHeight = Px(46);
            LayoutSide();
        }
        private int _sideX, _sideY;   // where the side begins

        // 3.6: while one is made: the question, the photo at its own shape,
        // and the round's photos in a row under it.
        private void LayoutPhoto(int pad, int top, int room, int bottom)
        {
            int wide = ClientSize.Width - pad * 2;
            _ask.Bounds = new Rectangle(pad, top - Px(2), wide, Px(23));
            _askNote.Bounds = new Rectangle(pad, _ask.Bottom, wide, Px(19));
            top = _askNote.Bottom + Px(10);
            bool marks = _rec.Moments.Count > 0;
            int row = Px(28), strip = Px(46) + (marks ? Px(14) : 0);
            int tall = Math.Max(Px(120), bottom - top - Px(8) - row - Px(6) - strip);
            room = Math.Max(Px(200), room);
            var s = _frame.PhotoSize;
            int fw = room, fh = tall;
            if (s.Width > 0 && s.Height > 0)
            {
                double k = Math.Min(room / (double)s.Width, tall / (double)s.Height);
                fw = Math.Max(1, (int)Math.Round(s.Width * k));
                fh = Math.Max(1, (int)Math.Round(s.Height * k));
            }
            _frame.Bounds = new Rectangle(pad + (room - fw) / 2, top, fw, fh);
            _sideX = pad + room + Px(18);
            _sideY = top;
            // The row right under the photo, whatever its shape.
            int y = top + fh + Px(8), right = pad + room, sq = Px(28);
            _btnFwd.Bounds = new Rectangle(right - sq, y, sq, row);
            _btnBack.Bounds = new Rectangle(_btnFwd.Left - Px(4) - sq, y, sq, row);
            // As wide as the last photo's words: nothing moves while one walks them.
            int tw = Draw.MeasureText(ShotWords(_rec.Shots.Count - 1), _time.Font, 0f).Width + Px(10);
            _time.TextAlign = ContentAlignment.MiddleRight;
            _time.Bounds = new Rectangle(_btnBack.Left - Px(8) - tw, y, tw, row);
            int cw = Draw.MeasureText(_stripCap.Text, _stripCap.Font, 0f).Width + Px(4);
            _stripCap.Bounds = new Rectangle(pad, y, cw, row);
            int hw = Draw.MeasureText(_hint.Text, _hint.Font, 0f).Width + Px(4);
            _hint.Bounds = new Rectangle(_stripCap.Right + Px(14), y, hw, row);
            _hint.Visible = _hint.Text.Length > 0 && _hint.Right + Px(10) < _time.Left;
            _strip.StripHeight = Px(46);
            _strip.Bounds = new Rectangle(pad, y + row + Px(6), room, strip);
        }

        private void LayoutSide() { LayoutSide(false, false); }

        // 3.5.2: the hint line (_say) is the first thing to go when the side is
        // short (a banner, a tall scale): the note and the moments list stay whole.
        // 3.5.5: then the choice of where a new one goes (the note still says it).
        private void LayoutSide(bool noSay, bool noTarget)
        {
            if (!_built) return;
            int pad = Px(14), W = ClientSize.Width, H = ClientSize.Height;
            int x = _sideX, w = W - pad - x;
            int y = _sideY, bottom = H - pad;
            int gap = Px(10);
            _targetCap.Visible = _places.Visible = TargetsShown && !noTarget;
            if (Making) { LayoutMaking(x, y, w, bottom); return; }
            if (BannerWanted)
            {
                int h = _banner.HeightFor(w);
                _banner.Bounds = new Rectangle(x, y, w, h);
                y += h + gap;
            }
            if (SavedWanted)
            {
                int sh = _saved.HeightFor(w);
                _saved.Bounds = new Rectangle(x, y, w, sh);
                y += sh + gap;
            }
            bool targets = TargetsShown && !noTarget;
            if (targets)
            {
                _targetCap.Bounds = new Rectangle(x, y, w, Px(16));
                y += Px(18);
                int ph = _places.HeightFor(w);
                _places.Bounds = new Rectangle(x, y, w, ph);
                y += ph + gap;
            }
            if (_head.Text.Length > 0) { _head.Bounds = new Rectangle(x, y, w, Px(16)); y += Px(16) + Px(6); _head.Visible = true; }
            else _head.Visible = false;
            if (_say.Text.Length > 0 && !noSay)
            {
                int h = Draw.MeasureWrappedHeight(_say.Text, _say.Font, w) + Px(2);
                _say.Bounds = new Rectangle(x, y, w, h);
                _say.Visible = true;
                y += h + gap;
            }
            else _say.Visible = false;
            if (_verdictOn)
            {
                _verdict.Width = w;
                int h = _verdict.HeightFor(w);
                _verdict.Bounds = new Rectangle(x, y, w, h);
                y += h + gap;
            }
            // The buttons at the bottom, from the bottom up.
            int bh = Px(32);
            int by = bottom - bh;
            if (_mode == Mode.Browse && SavedWanted)
            {
                // 3.5.6: the saved box has the next one and the way back.
                if (AgainShown) { _again.Bounds = new Rectangle(x, by, w, bh); by -= bh + Px(6); }
                _test.Bounds = new Rectangle(x, by, w, bh);
                by = _test.Top;
            }
            else if (_mode == Mode.Browse)
            {
                // The way out at the very bottom; "Fotografar outra rodada" beside it
                // when both fit, above it when not.
                int half = (w - Px(6)) / 2;
                bool pair = AgainShown && _again.MinimumWidthForCaption <= half && _close.MinimumWidthForCaption <= half;
                if (pair)
                {
                    _again.Bounds = new Rectangle(x, by, half, bh);
                    _close.Bounds = new Rectangle(x + w - half, by, half, bh);
                    by -= bh + Px(6);
                }
                else
                {
                    _close.Bounds = new Rectangle(x, by, w, bh);
                    by -= bh + Px(6);
                    if (AgainShown) { _again.Bounds = new Rectangle(x, by, w, bh); by -= bh + Px(6); }
                }
                _test.Bounds = new Rectangle(x, by, w, bh);
                _create.Bounds = new Rectangle(x, by - bh - Px(6), w, bh);
                by = _create.Top;
            }
            else
            {
                _toBrowse.Bounds = new Rectangle(x, by, w, bh);
            }
            Tabs();
            int listBottom = (_mode == Mode.Browse ? by : _toBrowse.Top) - gap;
            if (_note.Text.Length > 0)
            {
                int h = Math.Min(Draw.MeasureWrappedHeight(_note.Text, _note.Font, w) + Px(2), Math.Max(Px(16), listBottom - y));
                if (_mode == Mode.Browse)
                {
                    // Under the moments, just above the buttons.
                    _note.Bounds = new Rectangle(x, listBottom - h, w, h);
                    listBottom = _note.Top - gap;
                }
                else { _note.Bounds = new Rectangle(x, y, w, h); y += h + gap; }
                _note.Visible = true;
            }
            else _note.Visible = false;
            bool listShown = _mode == Mode.Browse || _mode == Mode.Test;   // by the mode: Visible answers for the form too
            if (listShown && listBottom - y < Px(40))
            {
                if (!noSay && _say.Visible) { LayoutSide(true, false); return; }
                if (!noTarget && targets) { LayoutSide(true, true); return; }
            }
            SayDropped = noSay && _say.Text.Length > 0;
            TargetDropped = noTarget && TargetsShown;
            if (_moments.Visible) _moments.Bounds = new Rectangle(x, y, w, Math.Max(Px(40), listBottom - y));
            if (_results.Visible) _results.Bounds = new Rectangle(x, y, w, Math.Max(Px(40), listBottom - y));
            Invalidate(true);
        }

        // Tab as the side reads (3.3.3): what is asked, from the top, then the
        // way on and the quieter ones under it.
        private void Tabs()
        {
            int tab = 90;
            foreach (Control c in new Control[] { _saved, _places, _act, _actMacro, _undo, _name, _create, _test, _again, _close, _next, _save, _live, _backCut, _cancel, _toBrowse }) c.TabIndex = tab++;
        }

        // 3.6: the side while one is made: the numbered steps, or what it does,
        // from the top; at the foot one way on, and the others under it.
        private void LayoutMaking(int x, int y, int w, int bottom)
        {
            int gap = Px(14), near = Px(8), inner = Px(GuideStep.Indent), top = y;
            _head.Visible = _note.Visible = false;   // (what could not be done is in the box)
            // The foot, from the bottom up.
            int by = bottom, bh = Px(32);
            if (_mode == Mode.Clicks && !_straight)
            {
                int half = (w - Px(6)) / 2;
                by -= bh;
                _backCut.Bounds = new Rectangle(x, by, half, bh);
                _cancel.Bounds = new Rectangle(x + w - half, by, half, bh);
            }
            else { by -= bh; _cancel.Bounds = new Rectangle(x, by, w, bh); }
            by -= Px(8);
            if (_liveOn) { by -= Px(34); _live.Bounds = new Rectangle(x, by, w, Px(34)); by -= Px(8); }
            by -= Px(38);
            (_mode == Mode.Cut ? _next : _save).Bounds = new Rectangle(x, by, w, Px(38));
            // A small screen at a big scale: what is done keeps only its title.
            _stepPhoto.Brief = _stepCut.Brief = false;
            if (LayoutAsked(x, top, w, gap, near, inner) > by - near)
            {
                _stepPhoto.Brief = true;
                if (LayoutAsked(x, top, w, gap, near, inner) > by - near) { _stepCut.Brief = true; LayoutAsked(x, top, w, gap, near, inner); }
            }
            Tabs();
            SayDropped = TargetDropped = false;
            // Nothing moved: what changed paints itself (a cut being dragged
            // comes here at each move of the mouse).
            int laid = 17;
            foreach (Control c in Controls) laid = unchecked(laid * 31 + c.Bounds.GetHashCode() * (c.Visible ? 3 : 1));
            if (laid == _laid) return;
            _laid = laid;
            Invalidate(true);
        }
        private int _laid;

        // What is asked, from the top; where it ends.
        private int LayoutAsked(int x, int y, int w, int gap, int near, int inner)
        {
            if (_fromWanted) { int fh = _from.HeightFor(w); _from.Bounds = new Rectangle(x, y, w, fh); y += fh + gap; }
            int tx = x, tw = w;   // the count and Desfazer: under the words of the step they are about
            if (_mode == Mode.Cut)
            {
                tx = x + inner;
                tw = w - inner;
                foreach (var s in new[] { _stepPhoto, _stepCut })
                {
                    int h = s.HeightFor(w);
                    s.Bounds = new Rectangle(x, y, w, h);
                    y += h + gap;
                }
                y -= gap - near;
            }
            else
            {
                if (_actOn) { _act.Bounds = new Rectangle(x, y, w, Px(34)); y += Px(34) + gap; }
                if (_actListOn) { _actMacro.Bounds = new Rectangle(x, y, w, Px(34)); y += Px(34) + gap; }
            }
            _say.Visible = _say.Text.Length > 0;
            if (_say.Visible)
            {
                int h = Draw.MeasureWrappedHeight(_say.Text, _say.Font, w) + Px(2);
                _say.Bounds = new Rectangle(x, y, w, h);
                y += h + near;
            }
            if (_verdictOn)
            {
                int h = _verdict.HeightFor(tw);
                _verdict.Bounds = new Rectangle(tx, y, tw, h);
                y += h + near;
            }
            if (_undoOn)
            {
                // (Its icon under the words' edge.)
                int uw = Math.Min(tw, _undo.WidthForIconAndCaption);
                _undo.Bounds = new Rectangle(tx, y, uw, Px(28));
                y += Px(28) + near;
            }
            if (_nameOn)
            {
                y += gap - near;
                int h = _stepName.HeightFor(w);
                _stepName.Bounds = new Rectangle(x, y, w, h);
                y += h + Px(2);
                _name.Bounds = new Rectangle(x + inner, y, w - inner, Px(32));
                y += Px(32) + near;
            }
            return y - near;
        }

        // ---- keys ---------------------------------------------------------------------------------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 3.5.4: the open list of macros has the keys (its Esc closes it).
            if (_actMacro.ListOpen) return base.ProcessCmdKey(ref msg, keyData);
            bool typing = _name.ContainsFocus;
            if (keyData == Keys.Escape) { Back(); return true; }
            if (typing && keyData == Keys.Enter && _mode == Mode.Cut) { Next(); return true; }   // the name is the last thing asked
            if (!typing)
            {
                if (keyData == Keys.Left) { StopPlaying(); GoTo(_shot - 1); return true; }
                if (keyData == Keys.Right) { StopPlaying(); GoTo(_shot + 1); return true; }
                if (keyData == Keys.Home) { StopPlaying(); GoTo(0); return true; }
                if (keyData == Keys.End) { StopPlaying(); GoTo(_rec.Shots.Count - 1); return true; }
                if (keyData == Keys.Space && !Making) { TogglePlay(); return true; }   // (making one, the button in focus takes it)
                if (keyData == (Keys.Control | Keys.Z) && (_mode == Mode.Cut || _mode == Mode.Clicks)) { _marks.Undo(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Making) FocusPhotos();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            InvalidateSearch();
            _play.Stop();
            _debounce.Stop();
            _toastTimer.Stop();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _gen++;
                _counting = false;
                _cutSearch = null;
                _play.Dispose();
                _debounce.Dispose();
                _toastTimer.Dispose();
                foreach (var b in _photos.Values) b.Dispose();
                _photos.Clear();
                foreach (var b in _thumbs.Values) if (b != null) b.Dispose();
                _thumbs.Clear();
            }
            base.Dispose(disposing);
        }

        // ================================================================================================
        // The parts drawn by hand

        internal sealed class HitBox
        {
            public Rectangle Area;       // photo pixels
            public Color Color;
            public string Label = "";
            public bool Near;
        }

        // The photo, as big as it fits, with the marks and the boxes over it.
        internal sealed class PhotoView : ThemedControl
        {
            public event Action MarksMoving;
            public Bitmap Photo;
            public Size PhotoSize;
            public PictureMarks Marks;
            public string Badge = "";
            public bool Missing;
            public bool Cutting;
            // 3.6: the photo alone, at its own shape, with round corners (no tag over it).
            private bool _plain;
            public bool Plain
            {
                get { return _plain; }
                set { if (_plain == value) return; _plain = value; BackColor = value ? Color.Transparent : Color.Black; Invalidate(); }
            }
            public List<HitBox> Hits;
            public string Toast;         // a note over the photo's foot, for a few seconds (a key pressed)
            // 3.3.3: the badge steps aside while the mouse is near it: it covered
            // the photo's corner, where one may cut or click.
            private bool _pointerNearBadge;
            internal bool BadgeShown { get { return Badge.Length > 0 && !_pointerNearBadge && !Plain; } }

            private Rectangle BadgeBox()
            {
                var size = Draw.MeasureText(Badge, Fonts.Small, 0f);
                return new Rectangle(LogicalToDeviceUnits(10), LogicalToDeviceUnits(10), size.Width + LogicalToDeviceUnits(40), LogicalToDeviceUnits(26));
            }

            private void TrackBadge(Point at)
            {
                bool near = Badge.Length > 0 && Rectangle.Inflate(BadgeBox(), LogicalToDeviceUnits(24), LogicalToDeviceUnits(24)).Contains(at);
                if (near == _pointerNearBadge) return;
                _pointerNearBadge = near;
                Invalidate(Rectangle.Inflate(BadgeBox(), LogicalToDeviceUnits(4), LogicalToDeviceUnits(4)));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (_pointerNearBadge) { _pointerNearBadge = false; Invalidate(); }
            }

            public PhotoView()
            {
                BackColor = Color.Black;
                TabStop = false;
            }

            // The photo at the size it is shown, made once: a cut dragged over
            // it paints it again at each move of the mouse.
            private Bitmap _made, _madeOf;
            private bool _madePlain;

            private Bitmap Made(Size size)
            {
                if (_made != null && ReferenceEquals(_madeOf, Photo) && _made.Size == size && _madePlain == _plain) return _made;
                Forget();
                _made = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                _madeOf = Photo;
                _madePlain = _plain;
                using (var g = Graphics.FromImage(_made))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    var box = new Rectangle(Point.Empty, size);
                    if (!_plain) { g.DrawImage(Photo, box); return _made; }
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new TextureBrush(Photo, WrapMode.Clamp))
                    using (var path = Corners(box))
                    {
                        brush.ScaleTransform(size.Width / (float)Photo.Width, size.Height / (float)Photo.Height);
                        g.FillPath(brush, path);
                    }
                }
                return _made;
            }

            private GraphicsPath Corners(Rectangle box) { return Draw.Rounded(box, LogicalToDeviceUnits(8)); }

            private void Forget()
            {
                if (_made != null) _made.Dispose();
                _made = _madeOf = null;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Forget();
                base.Dispose(disposing);
            }

            public Rectangle PhotoRect
            {
                get
                {
                    if (PhotoSize.Width < 1 || PhotoSize.Height < 1) return Rectangle.Empty;
                    double k = Math.Min(ClientSize.Width / (double)PhotoSize.Width, ClientSize.Height / (double)PhotoSize.Height);
                    int w = (int)Math.Round(PhotoSize.Width * k), h = (int)Math.Round(PhotoSize.Height * k);
                    return new Rectangle((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
                }
            }

            private PictureMarks Ready()
            {
                if (Marks == null) return null;
                Marks.Picture = PhotoSize;
                Marks.View = PhotoRect;
                Marks.HitRadius = LogicalToDeviceUnits(16);
                return Marks;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                var m = Ready();
                if (m != null && (m.AllowCut || m.AllowClicks) && m.Down(e.Location)) Capture = true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                TrackBadge(e.Location);
                var m = Ready();
                Cursor = m != null && (m.AllowCut || m.AllowClicks) && PhotoRect.Contains(e.Location) ? Cursors.Cross : Cursors.Default;
                if (m != null && m.Move(e.Location))
                {
                    if (MarksMoving != null) MarksMoving();
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                var m = Ready();
                if (m == null || !m.Pressed) return;
                Capture = false;
                m.Up(e.Location);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                if (!_plain) g.Clear(Color.Black);
                var r = PhotoRect;
                if (Photo != null && r.Width > 0 && r.Height > 0)
                {
                    // Its very pixels, whatever the resolution written in either.
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(Made(r.Size), r);
                    g.PixelOffsetMode = PixelOffsetMode.Default;
                    g.InterpolationMode = InterpolationMode.Default;
                }
                else if (Missing)
                {
                    if (_plain) Draw.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), LogicalToDeviceUnits(8), Color.Black);
                    Draw.Text(g, "Esta foto não pôde ser lida.", Fonts.Body, Color.White, ClientRectangle, ContentAlignment.MiddleCenter);
                }
                Func<int, int> px = LogicalToDeviceUnits;
                var m = Ready();
                if (m != null && (Cutting || m.Clicks.Count > 0 || !m.Cut.IsEmpty))
                {
                    var state = g.Save();
                    if (_plain) using (var path = Corners(r.IsEmpty ? ClientRectangle : r)) g.SetClip(path);
                    m.Sized = !_plain;
                    m.PaintCut(g, _plain ? Theme.Lighten(T.Accent, 0.35) : T.Accent, px);
                    m.PaintClicks(g, T.Accent, T.AccentText, px);
                    g.Restore(state);
                }
                if (Hits != null && m != null)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    foreach (var h in Hits)
                    {
                        var box = m.ToView(h.Area);
                        using (var pen = new Pen(h.Color, px(2)))
                        {
                            if (h.Near) pen.DashStyle = DashStyle.Dash;
                            g.DrawRectangle(pen, box);
                        }
                        var size = Draw.MeasureText(h.Label, Fonts.SmallBold, 0f);
                        var tag = new Rectangle(box.Left, Math.Max(0, box.Top - size.Height - px(4)), size.Width + px(10), size.Height + px(2));
                        using (var bg = new SolidBrush(h.Color)) g.FillRectangle(bg, tag);
                        Draw.Text(g, h.Label, Fonts.SmallBold, Color.FromArgb(11, 15, 16), tag, ContentAlignment.MiddleCenter);
                    }
                }
                if (BadgeShown)
                {
                    var pill = BadgeBox();
                    int h = pill.Height, w = pill.Width;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = Draw.Rounded(pill, h / 2))
                    using (var bg = new SolidBrush(Color.FromArgb(220, 10, 14, 16)))
                        g.FillPath(bg, path);
                    Icons.Paint(g, Icons.Film, new Rectangle(pill.Left + px(9), pill.Top + (h - px(14)) / 2, px(14), px(14)), Color.White);
                    Draw.Text(g, Badge, Fonts.Small, Color.White, new Rectangle(pill.Left + px(27), pill.Top, w - px(30), h), ContentAlignment.MiddleLeft);
                }
                if (!string.IsNullOrEmpty(Toast))
                {
                    int boxW = Math.Max(px(120), Math.Min(ClientSize.Width - px(40), px(560)));
                    int textW = boxW - px(46);
                    int th = Draw.MeasureWrappedHeight(Toast, Fonts.Small, textW) + px(2);
                    int h = th + px(16);
                    var box = new Rectangle((ClientSize.Width - boxW) / 2, ClientSize.Height - h - px(14), boxW, h);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Draw.FillRounded(g, box, px(9), Color.FromArgb(238, 10, 14, 16));
                    Draw.StrokeRounded(g, box, px(9), Color.FromArgb(150, T.Warning), 1f);
                    Icons.Paint(g, Icons.Warning, new Rectangle(box.Left + px(12), box.Top + (h - px(15)) / 2, px(15), px(15)), T.Warning);
                    Draw.Text(g, Toast, Fonts.Small, Color.White, new Rectangle(box.Left + px(36), box.Top + px(8), textW, th), ContentAlignment.TopLeft, 0f, true);
                }
            }
        }

        // How a recording that just ended by itself ended: why, what happened
        // to the one before, and what to do (3.3.1).
        internal sealed class EndBanner : ThemedControl, ICutCheck
        {
            public string CutReport()
            {
                int iw = Inner(Width);
                if (!Draw.FitsBox(Head, Fonts.Control, new Size(Math.Max(Px(10), iw - Px(22)), Px(20)), false)) return "\"" + Head + "\" não cabe";
                return Height < HeightFor(Width) ? "precisa de " + HeightFor(Width) + " px de altura, tem " + Height : null;
            }

            public string Head = "", Body = "", Keep = "";
            private bool _showKeep;
            private readonly IconButton _again = new IconButton { Icon = Icons.Record, Caption = "Fotografar outra rodada", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
            private readonly IconButton _keep = new IconButton { Caption = "Ficar com estas", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            public event Action AgainClicked, KeepClicked;

            public EndBanner()
            {
                TabStop = false;   // its buttons take the focus, not the banner
                Controls.Add(_again);
                Controls.Add(_keep);
                _keep.Visible = false;
                _again.Click += delegate { if (AgainClicked != null) AgainClicked(); };
                _keep.Click += delegate { if (KeepClicked != null) KeepClicked(); };
                Visible = false;
            }

            public bool ShowKeep
            {
                get { return _showKeep; }
                set { _showKeep = value; _keep.Visible = value; Arrange(); Invalidate(); }
            }

            internal IconButton AgainButton { get { return _again; } }
            internal IconButton KeepButton { get { return _keep; } }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int Inner(int w) { return Math.Max(Px(20), w - Px(22)); }
            private int AgainW { get { return Math.Max(Px(120), _again.NaturalWidth + Px(4)); } }
            private int KeepW { get { return Math.Max(Px(100), _keep.NaturalWidth + Px(4)); } }
            // Side by side when both fit; the one under the other otherwise.
            private bool Stacked(int w) { return _showKeep && AgainW + Px(6) + KeepW > Inner(w); }

            public int HeightFor(int w)
            {
                int iw = Inner(w), bh = Px(28);
                int h = Px(10) + Px(20) + Px(4) + Draw.MeasureWrappedHeight(Body, Fonts.Small, iw) + Px(4);
                if (Keep.Length > 0) h += Draw.MeasureWrappedHeight(Keep, Fonts.Small, iw) + Px(4);
                h += Px(4) + bh + (Stacked(w) ? Px(6) + bh : 0) + Px(10);
                return h;
            }

            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

            private void Arrange()
            {
                int bh = Px(28), x = Px(11), iw = Inner(Width);
                int bottom = Height - Px(10);
                if (Stacked(Width))
                {
                    _keep.Bounds = new Rectangle(x, bottom - bh, iw, bh);
                    _again.Bounds = new Rectangle(x, bottom - bh * 2 - Px(6), iw, bh);
                    return;
                }
                _again.Bounds = new Rectangle(x, bottom - bh, Math.Min(AgainW, iw), bh);
                _keep.Bounds = new Rectangle(_again.Right + Px(6), bottom - bh, Math.Max(Px(20), Math.Min(KeepW, x + iw - _again.Right - Px(6))), bh);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, box, Px(9), Theme.Blend(T.Surface, T.Warning, 0.08));
                Draw.StrokeRounded(g, box, Px(9), Color.FromArgb(130, T.Warning), 1f);
                int x = Px(11), y = Px(10), iw = Inner(Width);
                Icons.Paint(g, Icons.Warning, new Rectangle(x, y + Px(2), Px(16), Px(16)), T.Warning);
                Draw.Text(g, Head, Fonts.Control, T.Warning, new Rectangle(x + Px(22), y, Math.Max(Px(10), iw - Px(22)), Px(20)), ContentAlignment.MiddleLeft);
                y += Px(20) + Px(4);
                int bodyH = Draw.MeasureWrappedHeight(Body, Fonts.Small, iw);
                Draw.Text(g, Body, Fonts.Small, T.TextSecondary, new Rectangle(x, y, iw, bodyH + Px(2)), ContentAlignment.TopLeft, 0f, true);
                y += bodyH + Px(4);
                if (Keep.Length > 0)
                {
                    int keepH = Draw.MeasureWrappedHeight(Keep, Fonts.Small, iw);
                    Draw.Text(g, Keep, Fonts.Small, T.Muted, new Rectangle(x, y, iw, keepH + Px(2)), ContentAlignment.TopLeft, 0f, true);
                }
            }
        }

        // 3.5.6: where a new reaction goes: each place a row with what it means,
        // always in sight (the words wrap, never cut: the box of 3.5.5 cut the
        // longer ones); a click, or ↑ and ↓, chooses.
        internal sealed class PlaceList : ThemedControl, ICutCheck
        {
            internal sealed class Place
            {
                public string Key = "", Title = "", Detail = "", Icon = "";
            }

            private readonly List<Place> _items = new List<Place>();
            private int _sel = -1, _hover = -1;
            public event Action Chosen;

            public PlaceList() { TabStop = true; Cursor = Cursors.Hand; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }

            public void SetPlaces(List<Place> items, string selectedKey)
            {
                _items.Clear();
                _items.AddRange(items);
                _sel = _items.FindIndex(x => x.Key == selectedKey);   // none: a box that is gone
                _hover = -1;
                Invalidate();
            }

            public string SelectedKey { get { return _sel >= 0 && _sel < _items.Count ? _items[_sel].Key : null; } }
            internal int Count { get { return _items.Count; } }
            internal List<Place> Items { get { return new List<Place>(_items); } }
            internal int SelectedIndex { get { return _sel; } }

            private int TextW(int width) { return Math.Max(Px(40), width - Px(46)); }

            private int RowH(Place p, int width)
            {
                int tw = TextW(width);
                return Px(7) + Draw.MeasureWrappedHeight(p.Title, Fonts.Control, tw) + Px(2) + Draw.MeasureWrappedHeight(p.Detail, Fonts.Small, tw) + Px(8);
            }

            public int HeightFor(int width)
            {
                int h = 0;
                for (int i = 0; i < _items.Count; i++) h += RowH(_items[i], width) + (i > 0 ? Px(4) : 0);
                return h;
            }

            internal Rectangle RowRect(int i)
            {
                int y = 0;
                for (int k = 0; k < i; k++) y += RowH(_items[k], Width) + Px(4);
                return new Rectangle(0, y, Width, i >= 0 && i < _items.Count ? RowH(_items[i], Width) : 0);
            }

            private int At(Point p)
            {
                for (int i = 0; i < _items.Count; i++) if (RowRect(i).Contains(p)) return i;
                return -1;
            }

            // Its words wrap: cut only when the side did not give it its height.
            public string CutReport()
            {
                int need = HeightFor(Width);
                return Height < need ? "precisa de " + need + " px de altura, tem " + Height : null;
            }

            private void Choose(int i)
            {
                if (i < 0 || i >= _items.Count || i == _sel) return;
                _sel = i;
                Invalidate();
                if (Chosen != null) Chosen();
            }

            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != -1) { _hover = -1; Invalidate(); } }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                Focus();
                Choose(At(e.Location));
            }

            protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Up) { Choose(_sel - 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Choose(_sel + 1); e.Handled = true; }
                base.OnKeyDown(e);
            }

            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                for (int i = 0; i < _items.Count; i++)
                {
                    var it = _items[i];
                    var r = RowRect(i);
                    var box = new Rectangle(0, r.Top, Width - 1, r.Height - 1);
                    bool on = i == _sel;
                    var back = on ? Theme.Blend(T.Input, T.Accent, 0.16) : i == _hover ? T.SurfaceHover : T.Input;
                    Draw.FillRounded(g, box, Px(8), back);
                    Draw.StrokeRounded(g, box, Px(8), on ? (Focused ? T.Accent : Color.FromArgb(200, T.Accent)) : T.Border, on ? 1.5f : 1f);
                    var dot = new Rectangle(Px(10), r.Top + Px(7), Px(22), Px(22));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(on ? T.AccentFill : T.Ghost)) g.FillEllipse(b, dot);
                    if (it.Icon.Length > 0) Icons.Paint(g, it.Icon, Rectangle.Inflate(dot, -Px(4), -Px(4)), on ? T.AccentText : T.TextSecondary);
                    int tx = Px(40), tw = TextW(Width);
                    int th = Draw.MeasureWrappedHeight(it.Title, Fonts.Control, tw);
                    Draw.Text(g, it.Title, Fonts.Control, T.Text, new Rectangle(tx, r.Top + Px(7), tw, th + Px(2)), ContentAlignment.TopLeft, 0f, true);
                    int dh = Draw.MeasureWrappedHeight(it.Detail, Fonts.Small, tw);
                    Draw.Text(g, it.Detail, Fonts.Small, T.TextSecondary, new Rectangle(tx, r.Top + Px(7) + th + Px(2), tw, dh + Px(2)), ContentAlignment.TopLeft, 0f, true);
                }
            }
        }

        // 3.5.6: a new reaction saved: what it was, and the way on (the next one)
        // or back to the flow. After each save the window stays, and with only
        // "Criar o passo 4" in sight it looked like a loop with no way out.
        internal sealed class SavedBanner : ThemedControl, ICutCheck
        {
            public string Head = "", Body = "";
            private bool _showMore = true;
            private readonly IconButton _more = new IconButton { Icon = Icons.Plus, Caption = "Criar outra", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            private readonly IconButton _back = new IconButton { Icon = Icons.Check, Caption = "Concluir", Role = ButtonRole.Success, CaptionFont = Fonts.Control };
            public event Action MoreClicked, BackClicked;

            public SavedBanner()
            {
                TabStop = false;   // its buttons take the focus
                Controls.Add(_more);
                Controls.Add(_back);
                _more.Click += delegate { if (MoreClicked != null) MoreClicked(); };
                _back.Click += delegate { if (BackClicked != null) BackClicked(); };
                Visible = false;
            }

            public string MoreCaption { get { return _more.Caption; } set { _more.Caption = value ?? ""; Arrange(); Invalidate(); } }
            public bool ShowMore { get { return _showMore; } set { _showMore = value; _more.Visible = value; Arrange(); Invalidate(); } }
            internal IconButton MoreButton { get { return _more; } }
            internal IconButton BackButton { get { return _back; } }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int Inner(int w) { return Math.Max(Px(20), w - Px(22)); }
            private int MoreW { get { return Math.Max(Px(100), _more.NaturalWidth + Px(4)); } }
            private int BackW { get { return Math.Max(Px(100), _back.NaturalWidth + Px(4)); } }
            // Side by side when both fit; the one under the other otherwise.
            private bool Stacked(int w) { return _showMore && MoreW + Px(6) + BackW > Inner(w); }

            public int HeightFor(int w)
            {
                int iw = Inner(w), bh = Px(28);
                int h = Px(10) + Draw.MeasureWrappedHeight(Head, Fonts.Control, Math.Max(Px(10), iw - Px(22))) + Px(4);
                h += Draw.MeasureWrappedHeight(Body, Fonts.Small, iw) + Px(4);
                h += Px(6) + bh + (Stacked(w) ? Px(6) + bh : 0) + Px(10);
                return h;
            }

            public string CutReport()
            {
                int need = HeightFor(Width);
                return Height < need ? "precisa de " + need + " px de altura, tem " + Height : null;
            }

            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

            private void Arrange()
            {
                int bh = Px(28), x = Px(11), iw = Inner(Width), bottom = Height - Px(10);
                if (!_showMore) { _back.Bounds = new Rectangle(x, bottom - bh, iw, bh); return; }
                if (Stacked(Width))
                {
                    _back.Bounds = new Rectangle(x, bottom - bh, iw, bh);
                    _more.Bounds = new Rectangle(x, bottom - bh * 2 - Px(6), iw, bh);
                    return;
                }
                int half = (iw - Px(6)) / 2;
                _more.Bounds = new Rectangle(x, bottom - bh, half, bh);
                _back.Bounds = new Rectangle(x + iw - half, bottom - bh, half, bh);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, box, Px(9), Theme.Blend(T.Surface, T.Success, 0.08));
                Draw.StrokeRounded(g, box, Px(9), Color.FromArgb(130, T.Success), 1f);
                int x = Px(11), y = Px(10), iw = Inner(Width);
                Icons.Paint(g, Icons.Check, new Rectangle(x, y + Px(2), Px(16), Px(16)), T.Success);
                int hh = Draw.MeasureWrappedHeight(Head, Fonts.Control, Math.Max(Px(10), iw - Px(22)));
                Draw.Text(g, Head, Fonts.Control, T.Success, new Rectangle(x + Px(22), y, Math.Max(Px(10), iw - Px(22)), hh + Px(2)), ContentAlignment.TopLeft, 0f, true);
                y += hh + Px(4);
                int bodyH = Draw.MeasureWrappedHeight(Body, Fonts.Small, iw);
                Draw.Text(g, Body, Fonts.Small, T.TextSecondary, new Rectangle(x, y, iw, bodyH + Px(2)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // 3.5.5: a reaction cut from the recording, where it was cut (its step's
        // number, or 0: not a step).
        internal sealed class StripPin
        {
            public int Ms;
            public int Step;
        }

        internal sealed class StripLane
        {
            public Color Color;
            public List<KeyValuePair<int, int>> On = new List<KeyValuePair<int, int>>();   // spans of shots
            public List<int> Near = new List<int>();
        }

        // The whole round: small photos side by side, where it is now, the
        // moments under it and, in a test, a row per reaction.
        internal sealed class RoundStrip : ThemedControl
        {
            public RoundRecording Rec;
            public Func<int, Bitmap> ThumbOf;
            public int Current;
            public int StripHeight = 46;
            public bool ShowLanes;
            public List<StripLane> Lanes = new List<StripLane>();
            public List<StripPin> Pins = new List<StripPin>();   // 3.5.5
            public bool PlainFoot;   // 3.6: without the reactions cut from it
            public event Action<int> Seek;
            private bool _dragging;

            public RoundStrip() { TabStop = false; Cursor = Cursors.Hand; }

            // 3.6: every photo takes the same room, in their order: by the clock,
            // a screen that stood still was the same photo all along the strip.
            private int Shots { get { return Rec == null ? 0 : Rec.Shots.Count; } }

            // How many small photos are drawn, and the width they take: all of
            // them when they fit, never wider than their own shape.
            private int Slots(out int span)
            {
                int w = Math.Max(1, ClientSize.Width), n = Shots;
                span = w;
                if (n == 0) return 0;
                var s = Rec.Shots[Math.Max(0, Math.Min(n - 1, Current))];
                int whole = LogicalToDeviceUnits(3) + (int)Math.Round(StripHeight * (s.W / (double)Math.Max(1, s.H)));
                int slots = Math.Max(1, Math.Min(n, w / LogicalToDeviceUnits(52)));
                span = Math.Min(w, slots * Math.Max(LogicalToDeviceUnits(24), whole));
                return slots;
            }

            private int EdgeOf(int shot) { int span; Slots(out span); return (int)Math.Round(shot / (double)Math.Max(1, Shots) * span); }

            private int XOf(int ms) { return (EdgeOf(Rec.ShotAt(ms)) + EdgeOf(Rec.ShotAt(ms) + 1)) / 2; }

            private int ShotAtX(int x)
            {
                if (Shots == 0) return 0;
                int span;
                Slots(out span);
                return Math.Max(0, Math.Min(Shots - 1, (int)(x * (double)Shots / span)));
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                _dragging = true;
                Capture = true;
                if (Seek != null) Seek(ShotAtX(e.X));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_dragging && Seek != null) Seek(ShotAtX(e.X));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _dragging = false;
                Capture = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                if (Rec == null || Rec.Shots.Count == 0) return;
                int W = ClientSize.Width, sh = StripHeight;
                int n = Shots, now = Math.Max(0, Math.Min(n - 1, Current)), span;
                int slots = Slots(out span), gap = LogicalToDeviceUnits(3), round = LogicalToDeviceUnits(5);
                int nowAt = Math.Min(slots - 1, (int)((now + 0.5) * slots / n));
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle ring = Rectangle.Empty;
                for (int i = 0; i < slots; i++)
                {
                    int x0 = i * span / slots, x1 = (i + 1) * span / slots - gap;
                    var box = new Rectangle(x0, 0, Math.Max(2, x1 - x0), sh);
                    // The one on the screen, where it is; the middle one of each of the others.
                    var thumb = ThumbOf != null ? ThumbOf(i == nowAt ? now : Math.Min(n - 1, (int)((i + 0.5) * n / slots))) : null;
                    if (i == nowAt) ring = box;
                    using (var path = Draw.Rounded(box, round))
                    {
                        if (thumb == null) { using (var none = new SolidBrush(Color.FromArgb(11, 15, 16))) g.FillPath(none, path); continue; }
                        // It covers its room, from its middle.
                        float k = Math.Max(box.Width / (float)thumb.Width, box.Height / (float)thumb.Height);
                        using (var brush = new TextureBrush(thumb, WrapMode.Clamp))
                        {
                            brush.TranslateTransform(box.Left + (box.Width - thumb.Width * k) / 2f, box.Top + (box.Height - thumb.Height * k) / 2f);
                            brush.ScaleTransform(k, k);
                            g.FillPath(brush, path);
                        }
                        if (i != nowAt) using (var veil = new SolidBrush(Color.FromArgb(50, 9, 13, 15))) g.FillPath(veil, path);
                    }
                }
                g.PixelOffsetMode = PixelOffsetMode.Default;
                // Where it is now; the line says which, of the many of one small photo.
                float thick = LogicalToDeviceUnits(2);
                if (n > slots) using (var head = new Pen(T.Accent, thick)) { int cx = (EdgeOf(now) + EdgeOf(now + 1)) / 2; g.DrawLine(head, cx, 0, cx, sh); }
                Draw.StrokeRounded(g, new Rectangle(ring.X, ring.Y, ring.Width - 1, ring.Height - 1), round, Theme.Lighten(T.Accent, 0.12), thick);
                // The moments: a small triangle under the strip.
                int my = sh + LogicalToDeviceUnits(4), mh = LogicalToDeviceUnits(8), mw = LogicalToDeviceUnits(5);
                using (var tri = new SolidBrush(T.TextSecondary))
                    foreach (var m in Rec.Moments)
                    {
                        int x = XOf(m.T);
                        g.FillPolygon(tri, new[] { new Point(x, my), new Point(x - mw, my + mh), new Point(x + mw, my + mh) });
                    }
                if (!ShowLanes || Lanes == null || Lanes.Count == 0) { if (!PlainFoot) PaintPins(g, sh); return; }
                int ly = sh + LogicalToDeviceUnits(20), lanesH = ClientSize.Height - ly;
                int rowH = Math.Max(2, Math.Min(LogicalToDeviceUnits(7), lanesH / Math.Max(1, Lanes.Count)));
                int barH = Math.Max(2, rowH - LogicalToDeviceUnits(2));
                for (int i = 0; i < Lanes.Count; i++)
                {
                    int y = ly + i * rowH;
                    using (var track = new SolidBrush(Color.FromArgb(12, 255, 255, 255))) g.FillRectangle(track, 0, y, W, barH);
                    using (var on = new SolidBrush(Lanes[i].Color))
                        foreach (var sp in Lanes[i].On)
                        {
                            int x0 = EdgeOf(sp.Key);
                            g.FillRectangle(on, x0, y, Math.Max(LogicalToDeviceUnits(4), EdgeOf(sp.Value + 1) - x0), barH);
                        }
                    using (var near = new Pen(T.Warning, 1.5f) { DashStyle = DashStyle.Dash })
                        foreach (var k in Lanes[i].Near)
                        {
                            int x0 = EdgeOf(k);
                            g.DrawRectangle(near, x0, y, Math.Max(LogicalToDeviceUnits(5), EdgeOf(k + 1) - x0), barH);
                        }
                }
            }

            // 3.5.5: under the moments, where each reaction was cut: a step's
            // number in the accent colour, a dot for the others.
            private void PaintPins(Graphics g, int sh)
            {
                if (Pins == null || Pins.Count == 0) return;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int d = LogicalToDeviceUnits(16), dot = LogicalToDeviceUnits(7);
                int cy = sh + LogicalToDeviceUnits(20) + d / 2;
                foreach (var pin in Pins)
                {
                    if (pin.Step > 0) continue;
                    int x = XOf(pin.Ms);
                    using (var b = new SolidBrush(T.TextSecondary)) g.FillEllipse(b, x - dot / 2, cy - dot / 2, dot, dot);
                }
                var order = new List<StripPin>();
                var rects = StepRects(sh, order);
                for (int i = 0; i < rects.Count; i++)
                {
                    using (var b = new SolidBrush(T.AccentFill)) g.FillEllipse(b, rects[i]);
                    Draw.Text(g, order[i].Step.ToString(), Fonts.SmallBold, T.AccentText, rects[i], ContentAlignment.MiddleCenter);
                }
            }

            // 3.5.6: the numbered pins, in the order of the round, each where it
            // was cut; two cut in the same second side by side (the later one
            // covered the other), and all inside the strip.
            private List<Rectangle> StepRects(int sh, List<StripPin> order)
            {
                var steps = Pins == null ? new List<StripPin>() : Pins.FindAll(x => x.Step > 0);
                steps.Sort((a, b) => a.Ms != b.Ms ? a.Ms.CompareTo(b.Ms) : a.Step.CompareTo(b.Step));
                order.AddRange(steps);
                int d = LogicalToDeviceUnits(16), gap = LogicalToDeviceUnits(2), W = ClientSize.Width;
                int cy = sh + LogicalToDeviceUnits(20) + d / 2;
                var xs = new int[steps.Count];
                for (int i = 0; i < steps.Count; i++)
                {
                    int want = Math.Max(d / 2, Math.Min(W - d / 2 - 1, XOf(steps[i].Ms)));
                    if (i > 0 && want < xs[i - 1] + d + gap) want = xs[i - 1] + d + gap;
                    xs[i] = want;
                }
                // Pushed past the end: back from the right edge.
                for (int i = steps.Count - 1; i >= 0; i--)
                {
                    int most = i == steps.Count - 1 ? W - d / 2 - 1 : xs[i + 1] - d - gap;
                    if (xs[i] > most) xs[i] = most;
                }
                var rects = new List<Rectangle>();
                foreach (var x in xs) rects.Add(new Rectangle(x - d / 2, cy - d / 2, d, d));
                return rects;
            }

            // For the tests: where the numbered pins are drawn.
            internal List<Rectangle> StepPinRects() { return StepRects(StripHeight, new List<StripPin>()); }
        }

        // The moments: where the screen changed abruptly; a click goes there.
        internal sealed class MomentList : ThemedControl
        {
            public RoundRecording Rec;
            public Func<int, Bitmap> ThumbOf;
            public int Current;
            public event Action<int> Seek;
            private int _offset, _hover = -1;

            public MomentList() { TabStop = false; }

            private int RowH { get { return LogicalToDeviceUnits(40); } }

            private int At(Point p)
            {
                if (Rec == null) return -1;
                int i = (p.Y + _offset) / RowH;
                return i >= 0 && i < Rec.Moments.Count ? i : -1;
            }

            protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                int i = At(e.Location);
                if (i >= 0 && Seek != null) Seek(Rec.Moments[i].Shot);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (Rec == null) return;
                int max = Math.Max(0, Rec.Moments.Count * RowH - ClientSize.Height);
                _offset = Math.Max(0, Math.Min(max, _offset - Math.Sign(e.Delta) * RowH));
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                if (Rec == null) return;
                int rowH = RowH, pad = LogicalToDeviceUnits(6);
                // The moment the photo on the screen belongs to (the last one before it).
                int on = -1;
                for (int i = 0; i < Rec.Moments.Count; i++) if (Rec.Moments[i].Shot <= Current) on = i;
                for (int i = 0; i < Rec.Moments.Count; i++)
                {
                    int y = i * rowH - _offset;
                    if (y + rowH < 0 || y > ClientSize.Height) continue;
                    var row = new Rectangle(0, y, ClientSize.Width - 1, rowH - LogicalToDeviceUnits(4));
                    if (i == on || i == _hover)
                    {
                        using (var path = Draw.Rounded(row, LogicalToDeviceUnits(8)))
                        {
                            using (var bg = new SolidBrush(T.Surface)) g.FillPath(bg, path);
                            using (var edge = new Pen(i == on ? T.Accent : T.Border)) g.DrawPath(edge, path);
                        }
                    }
                    var m = Rec.Moments[i];
                    var thumb = ThumbOf != null ? ThumbOf(m.Shot) : null;
                    var tr = new Rectangle(row.Left + pad, row.Top + (row.Height - LogicalToDeviceUnits(30)) / 2, LogicalToDeviceUnits(56), LogicalToDeviceUnits(30));
                    if (thumb != null) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(thumb, tr); }
                    int tx = tr.Right + LogicalToDeviceUnits(9);
                    Draw.Text(g, MainForm.TakeClock(m.T), Fonts.SmallBold, T.Text, new Rectangle(tx, row.Top + LogicalToDeviceUnits(3), row.Right - tx, row.Height / 2), ContentAlignment.MiddleLeft);
                    Draw.Text(g, "foto " + (m.Shot + 1), Fonts.Small, T.Muted, new Rectangle(tx, row.Top + row.Height / 2, row.Right - tx, row.Height / 2 - LogicalToDeviceUnits(3)), ContentAlignment.MiddleLeft);
                }
            }
        }

        internal sealed class ResultRow
        {
            public Color Color;
            public string Name = "", Detail = "", Status = "";
        }

        // The test's summary: a row per reaction.
        internal sealed class ResultList : ThemedControl
        {
            private List<ResultRow> _rows = new List<ResultRow>();
            public List<ResultRow> Rows { get { return _rows; } set { _rows = value ?? new List<ResultRow>(); _first = 0; Invalidate(); } }
            private int _first, _hiddenBelow, _wheelRest;   // the first row shown (the wheel moves it), and how many did not fit

            public ResultList() { TabStop = false; }

            // For the tests: the rows past the foot, the first one shown.
            internal int HiddenBelow { get { return _hiddenBelow; } }
            internal int FirstShown { get { return _first; } }

            internal void ScrollBy(int rows)
            {
                _first = Math.Max(0, Math.Min(Math.Max(0, _rows.Count - 1), _first + rows));
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                Wheel.Handled(e);
                int notches = Wheel.Notches(ref _wheelRest, e.Delta);
                if (notches != 0) ScrollBy(-notches);
            }

            private int RowHeight(ResultRow r, out int textX, out int textW, out int statusW, out int detailH)
            {
                int pad = LogicalToDeviceUnits(9);
                statusW = Draw.MeasureText(r.Status, Fonts.SmallBold, 0f).Width + LogicalToDeviceUnits(4);
                textX = pad + LogicalToDeviceUnits(18);
                textW = ClientSize.Width - textX - statusW - pad * 2;
                detailH = Draw.MeasureWrappedHeight(r.Detail, Fonts.Small, Math.Max(10, textW));
                return LogicalToDeviceUnits(22) + detailH + pad;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int y = 0, pad = LogicalToDeviceUnits(9), gap = LogicalToDeviceUnits(6);
                // All from the first shown fit, and none above: no line under them.
                int tx, tw, sw, dh, need = 0;
                for (int k = _first; k < _rows.Count; k++) need += RowHeight(_rows[k], out tx, out tw, out sw, out dh) + gap;
                int foot = _first == 0 && need - gap <= ClientSize.Height ? 0 : LogicalToDeviceUnits(20);
                _hiddenBelow = 0;
                for (int k = _first; k < _rows.Count; k++)
                {
                    var r = _rows[k];
                    int textX, textW, statusW, detailH;
                    int h = RowHeight(r, out textX, out textW, out statusW, out detailH);
                    if (y + h > ClientSize.Height - foot) { _hiddenBelow = _rows.Count - k; break; }
                    var box = new Rectangle(0, y, ClientSize.Width - 1, h);
                    using (var path = Draw.Rounded(box, LogicalToDeviceUnits(8)))
                    {
                        using (var bg = new SolidBrush(T.Surface)) g.FillPath(bg, path);
                        using (var edge = new Pen(T.Border)) g.DrawPath(edge, path);
                    }
                    using (var dot = new SolidBrush(r.Color)) g.FillRectangle(dot, pad, y + pad + LogicalToDeviceUnits(3), LogicalToDeviceUnits(10), LogicalToDeviceUnits(10));
                    Draw.Text(g, r.Name, Fonts.SmallBold, T.Text, new Rectangle(textX, y + pad - LogicalToDeviceUnits(2), textW, LogicalToDeviceUnits(18)), ContentAlignment.MiddleLeft);
                    Draw.Text(g, r.Detail, Fonts.Small, T.Muted, new Rectangle(textX, y + pad + LogicalToDeviceUnits(17), textW, detailH), ContentAlignment.TopLeft, 0f, true);
                    var statusColor = r.Status == "certo" ? T.Success : r.Status == "confira" ? T.Warning : T.Muted;
                    Draw.Text(g, r.Status, Fonts.SmallBold, statusColor, new Rectangle(ClientSize.Width - pad - statusW, y + pad - LogicalToDeviceUnits(2), statusW, LogicalToDeviceUnits(18)), ContentAlignment.MiddleRight);
                    y += h + gap;
                }
                if (foot > 0)
                {
                    var parts = new List<string>();
                    if (_hiddenBelow > 0) parts.Add(_hiddenBelow == 1 ? "mais 1 reação abaixo" : "mais " + _hiddenBelow + " reações abaixo");
                    if (_first > 0) parts.Add(_first == 1 ? "1 acima" : _first + " acima");
                    parts.Add("role com a roda do mouse");
                    Draw.Text(g, string.Join(" · ", parts.ToArray()), Fonts.Small, T.Muted, new Rectangle(0, ClientSize.Height - foot, ClientSize.Width, foot), ContentAlignment.MiddleCenter);
                }
            }
        }

        // 3.6: one thing to do, numbered: the one to do now is lit, the ones
        // done are checked.
        internal sealed class GuideStep : ThemedControl, ICutCheck
        {
            public const int Later = 0, Now = 1, Done = 2;
            public const int Indent = 32;   // from its edge to its words
            public int Number = 1;
            public string Title = "", Words = "";
            private int _state;
            private bool _brief;            // only its title: there is no room for its words

            public bool Brief { get { return _brief; } set { if (_brief == value) return; _brief = value; Invalidate(); } }
            private bool Spoken { get { return Words.Length > 0 && !_brief; } }

            public GuideStep() { TabStop = false; AccessibleRole = AccessibleRole.StaticText; }

            public int State
            {
                get { return _state; }
                set
                {
                    if (_state == value) return;
                    _state = value;
                    AccessibleName = Number + ". " + Title + (value == Done ? " (feito)" : "");
                    Invalidate();
                }
            }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int WordsWidth(int width) { return Math.Max(Px(40), width - Px(Indent)); }

            public int HeightFor(int width)
            {
                int tw = WordsWidth(width);
                int h = Px(2) + Draw.MeasureWrappedHeight(Title, Fonts.Semi, tw);
                if (Spoken) h += Px(1) + Draw.MeasureWrappedHeight(Words, Fonts.Body, tw);
                return Math.Max(Px(22), h + Px(2));
            }

            public string CutReport()
            {
                int need = HeightFor(Width);
                return Height < need ? "o passo " + Number + " precisa de " + need + " px de altura, tem " + Height : null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var ball = new Rectangle(0, 0, Px(22), Px(22));
                using (var b = new SolidBrush(_state == Now ? T.AccentFill : T.Selected)) g.FillEllipse(b, ball);
                if (_state == Done) Icons.Paint(g, Icons.Check, Rectangle.Inflate(ball, -Px(5), -Px(5)), T.SuccessInk);
                else Draw.Text(g, Number.ToString(), Fonts.SmallBold, _state == Now ? T.AccentText : T.Text, ball, ContentAlignment.MiddleCenter);
                int x = Px(Indent), tw = WordsWidth(Width), y = Px(2);
                int th = Draw.MeasureWrappedHeight(Title, Fonts.Semi, tw);
                Draw.Text(g, Title, Fonts.Semi, T.Text, new Rectangle(x, y, tw, th + Px(1)), ContentAlignment.TopLeft, 0f, true);
                if (!Spoken) return;
                y += th + Px(1);
                Draw.Text(g, Words, Fonts.Body, T.TextSecondary, new Rectangle(x, y, tw, Height - y), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // What is known now: an icon and a sentence, in a box.
        internal sealed class VerdictBox : ThemedControl
        {
            public enum Kind { Ok, Warn, Hint, Wait }
            private Kind _kind = Kind.Hint;
            private string _text = "";

            public VerdictBox() { TabStop = false; }

            public override string Text { get { return _text; } set { _text = value ?? ""; Invalidate(); } }

            public void Set(Kind kind, string text) { _kind = kind; _text = text ?? ""; Invalidate(); }

            public int HeightFor(int width)
            {
                int pad = LogicalToDeviceUnits(9), icon = LogicalToDeviceUnits(16);
                return Draw.MeasureWrappedHeight(_text, Fonts.Small, Math.Max(10, width - pad * 3 - icon)) + pad * 2 + LogicalToDeviceUnits(2);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int pad = LogicalToDeviceUnits(9), icon = LogicalToDeviceUnits(16);
                var box = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                using (var path = Draw.Rounded(box, LogicalToDeviceUnits(8)))
                {
                    using (var bg = new SolidBrush(T.Input)) g.FillPath(bg, path);
                    using (var edge = new Pen(T.Divider)) g.DrawPath(edge, path);
                }
                string name = _kind == Kind.Ok ? Icons.Check : _kind == Kind.Warn ? Icons.Warning : _kind == Kind.Wait ? Icons.Photo : Icons.Info;
                var color = _kind == Kind.Ok ? T.Success : _kind == Kind.Warn ? T.Warning : T.Muted;
                Icons.Paint(g, name, new Rectangle(pad, pad, icon, icon), color);
                Draw.Text(g, _text, Fonts.Small, T.TextSecondary, new Rectangle(pad * 2 + icon, pad, ClientSize.Width - pad * 3 - icon, ClientSize.Height - pad * 2), ContentAlignment.TopLeft, 0f, true);
            }
        }
    }
}
