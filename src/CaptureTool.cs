using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // What a capture is for.
    internal sealed class CaptureRequest
    {
        public string Title = "Capturar no jogo";
        public string What = "a tela";            // "o botão", "a tela da Recompensa"
        public Hotkey Key;                        // the record key: freezes the picture
        public bool WantClicks;                   // mark points to click
        public int MaxClicks = 1;
        public bool ClickInsideCut;               // a step's button: the click stays inside the cut
        public bool NeedClicks;                   // Salvar only with at least one click
        // Optional wording for a marked point that is NOT a gameplay click
        // (the camera beta's safe drag location). Existing captures keep their text.
        public string PointInstruction;
        public string PointExplanation;
        public string PointMissing;
        public string PointMarked;
        public Pixels Frozen;                     // already frozen: no waiting (rehearsal)
        public Rectangle StartCut = Rectangle.Empty;
        public List<Point> StartClicks;
        // The picture size StartCut and StartClicks were taken on; empty: the
        // frozen picture's own. Scaled to the picture that freezes.
        public Size StartRef = Size.Empty;
        // 3.3.3: whose picture it is and what for (the bar's title: "Reação 1"
        // · "imagem nova, do jogo"; empty: taken from Title), the picture it
        // has now (shown while the bar waits: the screen to wait for), who
        // looks for the cut ("a reação", "o passo"), and a capture of the
        // clicks alone (the cut stays as it is: the rehearsal's adjustment).
        public string Owner = "";
        public string Purpose = "";
        public Pixels Current;
        public string Looker = "a reação";
        public bool ClicksOnly;
        // 3.5.1: the reaction's own capture (from its card): the last step is
        // its Ação, as the card's: clicks, a macro or nothing. What it does
        // now, and the macros it may run (FlowsPage.ActMacros).
        public bool ChooseAct;
        // 3.5.2: "Gravar um macro novo" offered in the Ação's list.
        public bool OfferRecordNew;
        public string Act = "clicks";
        public string ActMacro = "";
        public List<LibraryEntry> Macros;
        // 3.5.19: the flow it is for: its macros open under it in the list.
        public string FlowPath = "";
    }

    internal sealed class CaptureResult
    {
        public Pixels Frame;                      // the game's whole drawable area at that moment
        public Rectangle Cut;                     // in Frame's pixels
        public List<Point> Clicks = new List<Point>();
        // 3.5.1: the Ação chosen ("clicks", "macro", "none"; empty: not asked) and its macro.
        public string Act = "";
        public string Macro = "";
        // 3.5.2: "Gravar um macro novo" chosen: the macro is recorded next.
        public bool RecordNew;
    }

    // What screens that capture are given by the main window: run a capture
    // over the right game, and get that game's picture (for "Testar agora").
    internal delegate CaptureResult CaptureFunc(CaptureRequest request, out string why);
    internal delegate IGameView ViewFunc(out string why);

    // One capture over the game: a bar waits for the record key (the game
    // goes on meanwhile), the picture freezes, the person cuts what
    // identifies the screen and, when asked, marks where to click. The
    // app's own windows step aside while it runs and are left out of every
    // screen capture.
    internal static class CaptureSession
    {
        public const int MinCut = 12;
        public const int MaxCut = 800;

        public static CaptureBar Active { get; private set; }

        // Null: cancelled. `hide`: windows to cloak while the game is shown.
        public static CaptureResult Run(Theme theme, Settings settings, CaptureRequest req, IGameView view,
                                        Func<Rectangle> area, IList<Form> hide)
        {
            var cloaked = new List<IntPtr>();
            CaptureBar bar = null;
            try
            {
                bar = new CaptureBar(theme, settings, req, view, area);
                Active = bar;
                // Only what shows now: a window cloaked already stays as it
                // was when the capture ends.
                if (hide != null)
                    foreach (var f in hide)
                        if (f != null && !f.IsDisposed && f.IsHandleCreated && f.Visible && !Native.IsCloaked(f.Handle) &&
                            Native.TrySetCloaked(f.Handle, true))
                            cloaked.Add(f.Handle);
                bar.ShowDialog(Parking.Owner);
                return bar.Result;
            }
            finally
            {
                foreach (var h in cloaked) Native.TrySetCloaked(h, false);
                Active = null;
                if (bar != null) bar.Dispose();
            }
        }

        // Why a cut cannot be saved (null: it can).
        internal static string CutProblem(Pixels frame, Rectangle cut)
        {
            if (frame == null) return "Ainda não há imagem.";
            if (cut.Width < MinCut || cut.Height < MinCut) return "Arraste em volta do que identifica a tela.";
            if (cut.Width > MaxCut || cut.Height > MaxCut ||
                (cut.Width > frame.Width * 0.7 && cut.Height > frame.Height * 0.7))
                return "Recorte grande demais: pegue só o que aparece de repente (um aviso, um botão).";
            var px = frame.Crop(cut);
            if (px == null || !ImageFind.HasDetail(px)) return "Esse pedaço é liso: pegue algo com texto ou desenho.";
            return null;
        }

        // The owner of the capture's windows (the bar and the frozen picture).
        internal static IWin32Window Owner { get { return Parking.Owner; } }

        // Owns the capture windows while the app's own are cloaked (a
        // cloaked owner hides what it owns). Never shown.
        private sealed class Parking : NativeWindow, IWin32Window
        {
            private static Parking _one;
            public static IWin32Window Owner { get { if (_one == null) _one = new Parking(); return _one; } }
            private Parking()
            {
                CreateHandle(new CreateParams { Style = unchecked((int)0x80000000), ExStyle = Native.WS_EX_TOOLWINDOW });
            }
        }
    }

    // The bar over the game (3.3.3, the recording's bar's look): whose picture
    // it is, the steps (Congelar › Recortar › Clicar), a small picture (the
    // one of now while it waits, then the cut being made, then the whole
    // picture with the clicks), what to do in big letters, whether the cut
    // serves, and the buttons of the step. The cut and the clicks are two
    // steps, as in the recording's window: a click on the picture while the
    // cut is made is no point to click.
    internal sealed class CaptureBar : ChromeForm
    {
        private const int HotkeyId = 0x7F40;
        private enum Stage { Wait, Cut, Clicks }

        private readonly CaptureRequest _req;
        private readonly IGameView _view;
        private readonly Func<Rectangle> _area;
        private readonly StepPills _steps = new StepPills();
        private readonly ThumbBox _thumb = new ThumbBox();
        private readonly TextLabel _head, _detail, _foot;
        private readonly VerdictChip _verdict = new VerdictChip();
        private readonly Divider _line = new Divider();
        private readonly IconButton _grab, _again, _undo, _backCut, _cancel, _next, _save;
        private FreezeView _freeze;
        private Stage _stage = Stage.Wait;
        private bool _hotkeyOn;
        private volatile bool _grabbing;
        private string _grabProblem;
        private Bitmap _small;                     // the frozen picture, small (for the thumbnail)
        private double _smallK = 1;
        // 3.5.1: the Ação step (ChooseAct): what the reaction does, and its macro.
        private readonly Segmented _actSeg = new Segmented { Fill = true };   // 3.5.2: as wide as the list
        // 3.5.2: "Gravar um macro novo", second in the list, and chosen.
        private bool _actRecordOffered, _actRecordNew;
        private int FirstMacroItem { get { return _actRecordOffered ? 2 : 1; } }
        private readonly MacroField _actDrop = new MacroField();   // 3.5.4: the list of Trocar
        private readonly List<LibraryEntry> _actMacros = new List<LibraryEntry>();
        private string _actNow = "clicks", _actFile = "";
        private bool _actSyncing;
        private int _listRoom;   // 3.5.4: the height the open list needs (0: closed)
        // What the step shows, as decided here (Visible answers for the window too).
        private bool _stepsWanted, _nextWanted, _saveWanted;

        public CaptureResult Result { get; private set; }

        public CaptureBar(Theme theme, Settings settings, CaptureRequest req, IGameView view, Func<Rectangle> area)
        {
            _req = req;
            _view = view;
            _area = area;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Text = req.Title;
            string owner = req.Owner, purpose = req.Purpose;
            if (string.IsNullOrEmpty(owner))
            {
                // "Capturar no jogo · Reação 1": the reaction is whose, the rest what for.
                int at = (req.Title ?? "").LastIndexOf(" · ", StringComparison.Ordinal);
                owner = at > 0 ? req.Title.Substring(at + 3) : req.Title ?? "";
                if (string.IsNullOrEmpty(purpose) && at > 0) purpose = req.Title.Substring(0, at).ToLowerInvariant();
            }
            Bar.Title = owner;
            Bar.Subtitle = purpose ?? "";
            Bar.Badge = Icons.Photo;
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = false;
            Bar.Controls.Add(_steps);
            _head = Label(Fonts.Caption, true, false);
            _detail = Label(Fonts.Small, true, true);
            _foot = Label(Fonts.Small, false, true);
            _foot.Text = "Esc ou Cancelar fecham sem mudar nada.";
            _grab = Btn(Icons.Freeze, "Congelar agora", ButtonRole.Accent);
            _again = Btn(Icons.Freeze, "Congelar de novo", ButtonRole.Ghost);
            _undo = Btn(Icons.Undo, "Desfazer", ButtonRole.Ghost);
            _backCut = Btn(Icons.Left, "Recorte", ButtonRole.Ghost);
            _cancel = Btn(null, "Cancelar", ButtonRole.Ghost);
            _next = Btn(Icons.Right, "Próximo", ButtonRole.Accent);
            _save = Btn(Icons.Save, "Salvar", ButtonRole.Accent);
            foreach (Control c in new Control[] { _thumb, _verdict, _line, _actSeg, _actDrop }) Controls.Add(c);
            if (req.ChooseAct)
            {
                _actNow = req.Act == "macro" || req.Act == "none" ? req.Act : "clicks";
                if (req.Macros != null) _actMacros.AddRange(req.Macros);
                int chosen = 0;
                for (int i = 0; i < _actMacros.Count; i++)
                {
                    if (_actNow == "macro" && string.Equals(FlowLibrary.MacroFileOf(_actMacros[i].Path), req.ActMacro ?? "", StringComparison.OrdinalIgnoreCase)) chosen = i + 1;
                }
                // One not in the list (gone, another kind): chosen again, never kept unseen.
                _actFile = chosen > 0 ? FlowLibrary.MacroFileOf(_actMacros[chosen - 1].Path) ?? "" : "";
                _actSeg.SetItems("Clicar", "Rodar macro", "Só olhar");   // 3.5.15: the card's words (I4)
                _actRecordOffered = req.OfferRecordNew;
                _actDrop.SetMacros(_actMacros, _actRecordOffered);
                _actDrop.FlowPath = req.FlowPath;
                // The bar is shorter than the list: it grows while the list is open.
                _actDrop.NeedsHeight += delegate(int h) { _listRoom = h; Relayout(); };
                _actDrop.ListClosed += delegate { if (_listRoom > 0) { _listRoom = 0; Relayout(); } };
                _actSyncing = true;
                _actSeg.SelectedIndex = _actNow == "macro" ? 1 : _actNow == "none" ? 2 : 0;
                _actDrop.SelectedIndex = chosen > 0 ? chosen - 1 + FirstMacroItem : 0;
                _actSyncing = false;
                _actSeg.SelectedIndexChanged += delegate
                {
                    if (_actSyncing) return;
                    _actNow = _actSeg.SelectedIndex == 1 ? "macro" : _actSeg.SelectedIndex == 2 ? "none" : "clicks";
                    if (_stage == Stage.Clicks) EnterStage(Stage.Clicks);
                    else Relayout();
                };
                _actDrop.SelectedIndexChanged += delegate
                {
                    if (_actSyncing) return;
                    _actRecordNew = _actRecordOffered && _actDrop.SelectedIndex == 1;
                    int k = _actDrop.SelectedIndex - FirstMacroItem;
                    _actFile = !_actRecordNew && k >= 0 && k < _actMacros.Count ? FlowLibrary.MacroFileOf(_actMacros[k].Path) ?? "" : "";
                    if (_stage == Stage.Clicks) EnterStage(Stage.Clicks);   // what is said follows the choice
                    else Relayout();
                };
            }
            _actSeg.Visible = _actDrop.Visible = false;
            _grab.Click += delegate { Freeze(); };
            _again.Click += delegate { Unfreeze(); };
            _undo.Click += delegate { if (_freeze != null) _freeze.Undo(); };
            _backCut.Click += delegate { BackToCut(); };
            _cancel.Click += delegate { Result = null; Close(); };
            _next.Click += delegate { Next(); };
            _save.Click += delegate { Save(); };
            Bar.CloseClicked += delegate { Result = null; Close(); };
            if (req.Current != null)
                try { _thumb.Picture = req.Current.ToBitmap(); } catch { _thumb.Picture = null; }
            ClientSize = new Size(Px(640), Px(170));
            ApplyChrome(theme, settings);
            Relayout();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private TextLabel Label(Font font, bool wrap, bool muted)
        {
            var l = new TextLabel { Font = font, Wrap = wrap, Muted = muted, TextAlign = wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft };
            if (muted) l.Tag = "muted";
            Controls.Add(l);
            return l;
        }

        private IconButton Btn(string icon, string caption, ButtonRole role)
        {
            var b = new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control };
            Controls.Add(b);
            return b;
        }

        // Not composited, like the rehearsal's bar: a bar of this kind (on
        // top, over the game) was seen repainting itself whole forever.
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle &= ~Native.WS_EX_COMPOSITED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.TryExcludeFromCapture(Handle);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
            // A picture handed in is frozen already: the key is not taken
            // (during a run it stays the app's way out of everything).
            if (_req.Key != null && _req.Key.IsBound && _req.Frozen == null)
                _hotkeyOn = Native.RegisterHotKey(Handle, HotkeyId, _req.Key.Modifiers | Native.MOD_NOREPEAT, (uint)_req.Key.Key);
            Relayout();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_hotkeyOn) { Native.UnregisterHotKey(Handle, HotkeyId); _hotkeyOn = false; }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                // Once to freeze; again, the way out that needs no window.
                if (_freeze == null) Freeze();
                else { Result = null; Close(); }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PlaceOverGame();
            if (_req.Frozen != null) ShowFrozen(_req.Frozen);
            else Relayout();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 3.5.4: the open list of macros has the keys (its Esc closes it).
            if (_actDrop.ListOpen) return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == Keys.Escape) { Result = null; Close(); return true; }
            if (keyData == (Keys.Control | Keys.Z) && _freeze != null) { _freeze.Undo(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private string KeyName { get { return _req.Key != null && _req.Key.IsBound ? _req.Key.Display() : "a tecla de gravar"; } }

        // ---- for the tests ----
        internal string StageName { get { return _stage.ToString(); } }
        internal string HintText { get { return (_head.Text + " | " + _detail.Text + " | " + _verdict.Say + " | " + (_foot.Visible ? _foot.Text : "")).Trim(); } }
        internal bool CanNext { get { return _nextWanted && _next.Enabled; } }
        internal bool CanSave { get { return _saveWanted && _save.Enabled; } }
        internal string CancelHint { get { return _cancel.Hint; } }
        internal string GrabCaption { get { return _grab.Caption; } }
        internal IList<string> StepsShown { get { return _stepsWanted ? _steps.Names : new List<string>(); } }
        internal int StepOn { get { return _steps.Current; } }
        internal bool ThumbHasPicture { get { return _thumb.Picture != null; } }

        // The picture now, off the window's thread (ADB can take seconds).
        public void Freeze()
        {
            if (_freeze != null || _grabbing) return;
            _grabbing = true;
            _grabProblem = null;
            _grab.Enabled = false;
            Relayout();
            var view = _view;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Pixels pic = null;
                try { Point origin; if (!view.Grab(out pic, out origin)) pic = null; }
                catch { pic = null; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _grabbing = false;
                        _grab.Enabled = true;
                        if (IsDisposed) return;
                        if (pic == null)
                        {
                            _grabProblem = "Não consegui a imagem do jogo. Deixe-o aberto e visível (não minimizado) e tente de novo.";
                            Relayout();
                            return;
                        }
                        ShowFrozen(pic);
                    });
                }
                catch { _grabbing = false; }
            });
        }

        private void ShowFrozen(Pixels pic)
        {
            Rectangle area = _area != null ? _area() : Rectangle.Empty;
            if (area.Width < 50 || area.Height < 50)
            {
                // The game's place is unknown now: show the picture centred.
                var wa = Screen.FromControl(this).WorkingArea;
                double k = Math.Min(1.0, Math.Min(wa.Width * 0.9 / pic.Width, wa.Height * 0.8 / pic.Height));
                int w = (int)(pic.Width * k), h = (int)(pic.Height * k);
                area = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
            }
            MakeSmall(pic);
            _freeze = new FreezeView(pic, _req, T);
            _freeze.Bounds = area;
            _freeze.Changed += delegate { Relayout(); DodgeCut(); };
            // Right after its own message (the picture goes with the bar).
            _freeze.CancelRequested += delegate
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)delegate { if (!IsDisposed) { Result = null; Close(); } });
            };
            // Not owned by this bar: an owned window always stays above its
            // owner, and the picture (the whole game; a maximized one, the whole
            // screen) hid the bar with Cancelar and Salvar for good.
            _freeze.Show(CaptureSession.Owner);
            Native.TryExcludeFromCapture(_freeze.Handle);
            if (!_req.StartCut.IsEmpty)
            {
                var cut = ScaleCut(_req.StartCut, pic.Size);
                // The cut of before, from a new picture of the game: kept beside
                // when another is made (a rehearsal's picture has none of before).
                if (_req.Frozen == null && !_req.ClicksOnly) _freeze.Reference = Rectangle.Intersect(cut, new Rectangle(Point.Empty, pic.Size));
                _freeze.Set(cut, ScaleClicks(_req.StartClicks, pic.Size));
            }
            EnterStage(_req.ClicksOnly && _req.WantClicks ? Stage.Clicks : Stage.Cut);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Activate();
            DodgeCut();
        }

        private void MakeSmall(Pixels pic)
        {
            if (_small != null) { _small.Dispose(); _small = null; }
            try
            {
                _smallK = Math.Min(1.0, 320.0 / Math.Max(1, pic.Width));
                using (var full = pic.ToBitmap())
                    _small = new Bitmap(full, new Size(Math.Max(1, (int)Math.Round(pic.Width * _smallK)), Math.Max(1, (int)Math.Round(pic.Height * _smallK))));
            }
            catch { _small = null; }
        }

        // A step begins: what the mouse does on the picture, and a fresh undo.
        private void EnterStage(Stage stage)
        {
            _stage = stage;
            if (_freeze != null)
            {
                bool clicks = stage == Stage.Clicks;
                if (clicks && _req.ClickInsideCut && !_freeze.Cut.IsEmpty &&
                    (_freeze.Clicks.Count == 0 || !_freeze.Cut.Contains(_freeze.Clicks[0])))
                    _freeze.Set(_freeze.Cut, new List<Point> { new Point(_freeze.Cut.Left + _freeze.Cut.Width / 2, _freeze.Cut.Top + _freeze.Cut.Height / 2) });
                // 3.5.1: with the Ação step, the picture takes clicks only while
                // it is Clicar; the ones marked stay faint for a way back.
                bool clickable = clicks && ActClicks;
                _freeze.Configure(!clicks && !_req.ClicksOnly, clickable, (!clicks && _req.WantClicks) || (clicks && !clickable));
            }
            Relayout();
        }

        // Próximo: from the cut to the clicks, with a cut that serves.
        internal void Next()
        {
            if (_freeze == null || _stage != Stage.Cut || !_req.WantClicks) return;
            if (CaptureSession.CutProblem(_freeze.Picture, _freeze.Cut) != null) { Relayout(); return; }
            EnterStage(Stage.Clicks);
        }

        // ← Recorte: back to the cut, the clicks kept.
        internal void BackToCut()
        {
            if (_freeze == null || _stage != Stage.Clicks || _req.ClicksOnly) return;
            EnterStage(Stage.Cut);
        }

        // The starting cut and clicks, from the picture they were taken on
        // (StartRef) to the one frozen now: the game may be another size.
        private Rectangle ScaleCut(Rectangle cut, Size to)
        {
            var from = _req.StartRef;
            if (from.Width <= 0 || from.Height <= 0 || from == to) return cut;
            double kx = to.Width / (double)from.Width, ky = to.Height / (double)from.Height;
            return Rectangle.FromLTRB((int)Math.Round(cut.Left * kx), (int)Math.Round(cut.Top * ky),
                                      (int)Math.Round(cut.Right * kx), (int)Math.Round(cut.Bottom * ky));
        }

        private List<Point> ScaleClicks(List<Point> clicks, Size to)
        {
            if (clicks == null) return null;
            var from = _req.StartRef;
            if (from.Width <= 0 || from.Height <= 0 || from == to) return new List<Point>(clicks);
            var list = new List<Point>();
            foreach (var p in clicks)
                list.Add(new Point(Math.Max(0, Math.Min(to.Width - 1, (int)Math.Round(p.X * to.Width / (double)from.Width))),
                                   Math.Max(0, Math.Min(to.Height - 1, (int)Math.Round(p.Y * to.Height / (double)from.Height)))));
            return list;
        }

        // Congelar de novo: the picture goes, the bar waits for the screen again.
        private void Unfreeze()
        {
            if (_freeze != null) { _freeze.Close(); _freeze.Dispose(); _freeze = null; }
            if (_req.Frozen != null) { Result = null; Close(); return; }
            _stage = Stage.Wait;
            if (_req.Current != null)
                try { _thumb.Picture = _req.Current.ToBitmap(); } catch { _thumb.Picture = null; }
            else _thumb.Picture = null;
            PlaceOverGame();
            Relayout();
        }

        private void Save()
        {
            if (_freeze == null) return;
            if (_stage == Stage.Cut && _req.WantClicks) return;   // the clicks come first (Próximo)
            if (Problem() != null) { Relayout(); return; }
            Result = new CaptureResult
            {
                Frame = _freeze.Picture,
                Cut = _freeze.Cut,
                Clicks = _req.WantClicks && ActClicks ? new List<Point>(_freeze.Clicks) : new List<Point>(),
                Act = _req.ChooseAct ? _actNow : "",
                Macro = _req.ChooseAct && _actNow == "macro" && !_actRecordNew ? _actFile : "",
                RecordNew = _req.ChooseAct && _actNow == "macro" && _actRecordNew
            };
            Close();
        }

        private LibraryEntry ChosenActMacro()
        {
            if (_actFile.Length == 0) return null;
            foreach (var m in _actMacros)
                if (string.Equals(FlowLibrary.MacroFileOf(m.Path), _actFile, StringComparison.OrdinalIgnoreCase)) return m;
            return null;
        }

        // Clicks count: always without the Ação step; with it, while it is Clicar.
        private bool ActClicks { get { return !_req.ChooseAct || _actNow == "clicks"; } }

        // For the tests.
        internal string ActNow { get { return _actNow; } }
        internal Segmented ActControl { get { return _actSeg; } }
        internal MacroField ActMacroControl { get { return _actDrop; } }
        internal bool ActRecordNew { get { return _actRecordNew; } }
        internal string SaveCaption { get { return _save.Caption; } }

        // Why the step cannot go on (null: it can).
        private string Problem()
        {
            if (_freeze == null) return "Ainda não há imagem.";
            if (!_req.ClicksOnly)
            {
                var p = CaptureSession.CutProblem(_freeze.Picture, _freeze.Cut);
                if (p != null) return p;
            }
            if (_stage == Stage.Clicks && _req.ChooseAct)
            {
                // 3.5.1: what it does, complete.
                if (_actNow == "macro" && _actFile.Length == 0 && !_actRecordNew)
                    return _actMacros.Count == 0 ? (_actRecordOffered ? "Não há na Biblioteca um macro do mesmo tipo do principal: escolha Gravar um macro novo, na lista."
                                                                      : "Não há na Biblioteca um macro do mesmo tipo do principal: escolha outra ação.")
                                                 : "Nenhum macro escolhido ainda.";
                if (_actNow == "clicks" && _freeze.Clicks.Count == 0)
                    return "Nenhum clique ainda: clique na imagem onde o fluxo deve clicar. Para não clicar, escolha Só olhar.";
                return null;
            }
            if (_stage == Stage.Clicks && _req.NeedClicks && _freeze.Clicks.Count == 0)
                return _req.PointMissing ?? "Nenhum clique ainda: clique na imagem onde o fluxo deve clicar.";
            return null;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_freeze != null) { _freeze.Close(); _freeze.Dispose(); _freeze = null; }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _small != null) { _small.Dispose(); _small = null; }
            base.Dispose(disposing);
        }

        private void PlaceOverGame()
        {
            var area = _area != null ? _area() : Rectangle.Empty;
            var screen = area.Width > 0 ? Screen.FromRectangle(area) : Screen.FromControl(this);
            var wa = screen.WorkingArea;
            int x = area.Width > 0 ? area.Left + (area.Width - Width) / 2 : wa.Left + (wa.Width - Width) / 2;
            int y = area.Width > 0 ? area.Top + Px(12) : wa.Top + Px(12);
            Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y)));
        }

        // Grown (a longer step, a verdict in two lines), the bar stays on the
        // screen: at the bottom edge it grew under the taskbar.
        private void KeepOnScreen()
        {
            if (!IsHandleCreated || !Visible) return;
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(wa.Right - Width, Left)), y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, Top));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        // The bar goes to the other edge when the cut falls under it.
        private void DodgeCut()
        {
            if (_freeze == null || _freeze.Cut.IsEmpty) return;
            var cut = _freeze.CutOnScreen;
            if (!cut.IntersectsWith(Bounds)) return;
            var area = _freeze.Bounds;
            var wa = Screen.FromRectangle(area).WorkingArea;
            bool atTop = Top < area.Top + area.Height / 2;
            int y = atTop ? area.Bottom - Height - Px(12) : area.Top + Px(12);
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y));
            Top = y;
        }

        // The texts, the picture and the buttons of the step, laid out.
        private void Relayout()
        {
            if (_head == null) return;   // the base constructor lays out before this one is done
            bool frozen = _freeze != null;
            if (!frozen && _stage != Stage.Wait) _stage = Stage.Wait;

            // The steps there are, and this one.
            var names = new List<string>();
            int on = 0;
            if (_req.Frozen == null) { names.Add("Congelar"); }
            if (!_req.ClicksOnly) { if (_stage == Stage.Cut) on = names.Count; names.Add("Recortar"); }
            if (_req.WantClicks) { if (_stage == Stage.Clicks) on = names.Count; names.Add(_req.ChooseAct ? "Ação" : "Clicar"); }
            if (_stage == Stage.Wait) on = 0;
            _steps.SetSteps(names, on);
            _stepsWanted = names.Count > 1;
            _steps.Visible = _stepsWanted;

            // What to do, and whether it serves.
            string problem = frozen ? Problem() : null;
            int n = frozen ? _freeze.Clicks.Count : 0;
            _verdict.Set(VerdictChip.Kind.None, "");
            if (_stage == Stage.Wait)
            {
                _head.Text = _grabbing ? "Congelando a imagem do jogo..." : "Deixe " + _req.What + " aparecer no jogo";
                _detail.Text = _grabbing ? "" : "O jogo segue normal. Quando aparecer, congele a imagem: você recorta com calma, sem o jogo mexer.";
                if (_grabProblem != null) _verdict.Set(VerdictChip.Kind.Warn, _grabProblem);
                _thumb.Tag2 = "a imagem de agora";
                _thumb.Cut = Rectangle.Empty;
                _thumb.Clicks.Clear();
            }
            else if (_stage == Stage.Cut)
            {
                _head.Text = _req.ClickInsideCut ? "Arraste em volta do botão" : "Arraste em volta do que só esta tela tem";
                _detail.Text = "Um texto, um ícone. Evite números e o que se mexe sozinho.";
                var cut = _freeze.Cut;
                if (!cut.IsEmpty)
                    _verdict.Set(problem == null ? VerdictChip.Kind.Ok : VerdictChip.Kind.Warn,
                                 problem ?? "Tem detalhe para achar. É o que " + _req.Looker + " vai procurar.");
                Pixels part = null;
                if (!cut.IsEmpty && cut.Width >= 2 && cut.Height >= 2) try { part = _freeze.Picture.Crop(cut); } catch { part = null; }
                if (part != null)
                {
                    try { _thumb.Picture = part.ToBitmap(); } catch { _thumb.Picture = null; }
                    _thumb.Tag2 = cut.Width + " × " + cut.Height;
                }
                else
                {
                    _thumb.Picture = _small != null ? new Bitmap(_small) : null;
                    _thumb.Tag2 = "arraste um recorte";
                }
                _thumb.Cut = Rectangle.Empty;
                _thumb.Clicks.Clear();
            }
            else if (_req.ChooseAct && _actNow != "clicks")
            {
                // 3.5.1: the Ação step, running a macro or nothing.
                var m = ChosenActMacro();
                if (_actNow == "macro")
                {
                    _head.Text = "Escolha o macro que a reação roda";
                    _detail.Text = "A lista tem os macros do mesmo tipo do principal, como a do cartão.";
                    _verdict.Set(problem == null ? VerdictChip.Kind.Ok : VerdictChip.Kind.Warn,
                                 problem ?? (_actRecordNew ? "Ao salvar, o app vai ao Controle gravar o macro novo. A reação só muda quando ele estiver gravado: se você desistir, ela fica como estava."
                                           : m != null ? "Roda o " + m.Name + " quando a tela aparecer." : "Macro escolhido."));
                }
                else
                {
                    _head.Text = "A reação não clica";
                    _detail.Text = "Quando a tela aparecer, o Depois decide se fica nesta caixa, passa para outra ou para o fluxo.";
                    _verdict.Set(problem == null ? VerdictChip.Kind.Ok : VerdictChip.Kind.Warn, problem ?? "Nada é clicado.");
                }
                _thumb.Picture = _small != null ? new Bitmap(_small) : null;
                var c = _freeze.Cut;
                _thumb.Cut = c.IsEmpty ? Rectangle.Empty
                           : new Rectangle((int)(c.X * _smallK), (int)(c.Y * _smallK), Math.Max(1, (int)(c.Width * _smallK)), Math.Max(1, (int)(c.Height * _smallK)));
                _thumb.Clicks.Clear();
                _thumb.Tag2 = _actNow == "macro" ? (_actRecordNew ? "grava um macro novo" : m != null ? "roda o " + m.Name : "falta o macro") : "sem clique";
            }
            else
            {
                _head.Text = _req.PointInstruction ?? (_req.ClickInsideCut ? "Clique onde o passo deve clicar, dentro do recorte" : "Clique onde o fluxo deve clicar, na ordem");
                _detail.Text = _req.PointExplanation ?? (_req.ClickInsideCut ? "O meio do botão já vem marcado. Clique em outro ponto do recorte para mudar."
                                                   : "Arraste o número para ajustar. Desfazer volta um passo de cada vez, até tirar os cliques.");
                if (n > 0) _verdict.Set(VerdictChip.Kind.Ok, _req.PointMarked ?? (n == 1 ? "1 clique marcado" : n + " cliques marcados"));
                else if (_req.NeedClicks) _verdict.Set(VerdictChip.Kind.Warn, _req.PointMissing ?? "Nenhum clique ainda: clique na imagem onde o fluxo deve clicar.");
                else if (_req.ChooseAct) _verdict.Set(VerdictChip.Kind.Warn, problem ?? "Nenhum clique ainda.");
                _thumb.Picture = _small != null ? new Bitmap(_small) : null;
                var c = _freeze.Cut;
                _thumb.Cut = _req.ClicksOnly || c.IsEmpty ? Rectangle.Empty
                           : new Rectangle((int)(c.X * _smallK), (int)(c.Y * _smallK), Math.Max(1, (int)(c.Width * _smallK)), Math.Max(1, (int)(c.Height * _smallK)));
                _thumb.Clicks.Clear();
                foreach (var p in _freeze.Clicks) _thumb.Clicks.Add(new Point((int)(p.X * _smallK), (int)(p.Y * _smallK)));
                _thumb.Tag2 = n == 1 ? "1 clique" : n + " cliques";
            }

            // The buttons of the step.
            _grab.Visible = _stage == Stage.Wait;
            _grab.Enabled = !_grabbing;
            _grab.Hint = _hotkeyOn ? KeyName : "";
            _foot.Visible = _stage == Stage.Wait;
            // A picture handed in cannot be taken again; the clicks keep the picture.
            _again.Visible = frozen && _req.Frozen == null && _stage == Stage.Cut;
            _undo.Visible = frozen;
            _undo.Enabled = frozen && _freeze.CanUndo;
            _backCut.Visible = _stage == Stage.Clicks && !_req.ClicksOnly;
            _cancel.Hint = frozen && _hotkeyOn ? KeyName : "";   // pressed again, the key cancels
            _cancel.Role = _cancel.Hint.Length > 0 ? ButtonRole.Neutral : ButtonRole.Ghost;   // a key beside it reads as its own
            _nextWanted = _stage == Stage.Cut && _req.WantClicks;
            _next.Visible = _nextWanted;
            _next.Enabled = _nextWanted && problem == null;
            _saveWanted = (_stage == Stage.Cut && !_req.WantClicks) || _stage == Stage.Clicks;
            _save.Visible = _saveWanted;
            _save.Enabled = _saveWanted && problem == null;

            // Where each thing goes. The bar widens when the buttons of the step
            // do not fit (a long key beside Cancelar ran over Desfazer).
            int pad = Px(12), gap = Px(6);
            var left = new List<IconButton>();
            foreach (var b in new[] { _again, _backCut, _undo }) if (b.Visible) left.Add(b);
            // 3.5.2: Salvar says that the macro is recorded next.
            _save.Caption = _req.ChooseAct && _actNow == "macro" && _actRecordNew ? "Salvar e gravar o macro" : "Salvar";
            var right = new List<IconButton> { _cancel };
            foreach (var b in new[] { _grab, _next, _save }) if (b.Visible) right.Add(b);
            Func<IconButton, int> widthOf = delegate(IconButton b)
            {
                int w = Math.Max(Px(84), b.WidthForIconAndCaption);
                if (!string.IsNullOrEmpty(b.Hint)) w += Draw.MeasureText(b.Hint, Fonts.Small, 0f).Width + Px(10);
                return w;
            };
            int leftW = 0, rightW = 0;
            foreach (var b in left) leftW += b.WidthForIconAndCaption + Px(2);
            foreach (var b in right) rightW += widthOf(b) + gap;
            if (_foot.Visible) leftW = Math.Max(leftW, Draw.MeasureText(_foot.Text, _foot.Font, 0f).Width + Px(8));
            int W = Math.Max(Px(640), pad * 2 - Px(4) + leftW + Px(12) + rightW);
            if (ClientSize.Width != W) ClientSize = new Size(W, ClientSize.Height);
            int stepsW = _stepsWanted ? _steps.NeedWidth : 0;
            int closeRoom = Px(6) + Px(32) + Px(8);
            _steps.Bounds = new Rectangle(Math.Max(Px(120), W - closeRoom - stepsW), (Bar.Height - Px(22)) / 2, Math.Max(1, stepsW), Px(22));
            Bar.ReserveRight = stepsW > 0 ? stepsW + Px(12) : 0;
            Bar.Invalidate();
            int top = Bar.Bottom + Px(10);
            int thumbW = Px(120), thumbH = Px(64);
            _thumb.Bounds = new Rectangle(pad, top, thumbW, thumbH);
            int x = _thumb.Right + Px(12), colW = Math.Max(Px(60), W - pad - x);
            int y = top;
            int hh = Draw.MeasureWrappedHeight(_head.Text, _head.Font, colW) + Px(2);
            _head.Bounds = new Rectangle(x, y, colW, hh);
            y += hh + Px(2);
            // 3.5.1: the Ação under what to do, and its macro when it runs one.
            bool acting = _req.ChooseAct && _stage == Stage.Clicks;
            _actSeg.Visible = acting;
            _actDrop.Visible = acting && _actNow == "macro";
            if (acting)
            {
                int aw = Math.Min(colW, Px(340));
                _actSeg.Bounds = new Rectangle(x, y + Px(2), aw, Px(30));   // 3.5.2: the list's width (Fill)
                y += Px(36);
                if (_actDrop.Visible)
                {
                    _actDrop.Bounds = new Rectangle(x, y, aw, Px(30));
                    y += Px(36);
                }
            }
            int dh = _detail.Text.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_detail.Text, _detail.Font, colW) + Px(2);
            _detail.Visible = dh > 0;
            _detail.Bounds = new Rectangle(x, y, colW, Math.Max(1, dh));
            if (dh > 0) y += dh + Px(4);
            int vh = _verdict.HeightFor(colW);
            _verdict.Visible = vh > 0;
            if (vh > 0)
            {
                _verdict.Bounds = new Rectangle(x, y, Math.Min(colW, _verdict.NeedWidth), vh);
                if (vh > Px(22)) _verdict.Width = colW;
                y += vh;
            }
            int bodyBottom = Math.Max(_thumb.Bottom, y) + Px(10);
            _line.Bounds = new Rectangle(0, bodyBottom, W, 1);
            int by = bodyBottom + Px(8), bh = Px(30);
            // Left: the step's own tools (or, while waiting, how to leave).
            int lx = pad - Px(4);
            foreach (var b in left)
            {
                int w = b.WidthForIconAndCaption;
                b.Bounds = new Rectangle(lx, by, w, bh);
                lx += w + Px(2);
            }
            // Right: Cancelar and the step's own way on.
            int rx = W - pad;
            for (int i = right.Count - 1; i >= 0; i--)
            {
                var b = right[i];
                int w = widthOf(b);
                rx -= w;
                b.Bounds = new Rectangle(rx, by, w, bh);
                rx -= gap;
            }
            if (_foot.Visible) _foot.Bounds = new Rectangle(pad, by, Math.Max(Px(20), rx - pad), bh);
            // Tab as they are read: (3.5.1) the Ação and its list, then the
            // tools on the left, then Cancelar and the way on.
            int tab = 0;
            _actSeg.TabIndex = tab++;
            _actDrop.TabIndex = tab++;
            foreach (var b in left) b.TabIndex = tab++;
            foreach (var b in right) b.TabIndex = tab++;
            int want = Math.Max(by + bh + Px(10), _listRoom);   // 3.5.4: the open list inside
            // A picker request is not permission to grow under the taskbar.
            // MacroField refits its rows to the resulting client area.
            int nonClient = Math.Max(0, Height - ClientSize.Height);
            want = Math.Min(want, Math.Max(1, Screen.FromControl(this).WorkingArea.Height - nonClient));
            if (ClientSize.Height != want) ClientSize = new Size(W, want);
            KeepOnScreen();
            Invalidate(true);
        }
    }

    // The frozen picture, over the game: cut a rectangle, mark clicks.
    internal sealed class FreezeView : Form
    {
        public readonly Pixels Picture;
        private readonly Bitmap _bmp;
        private readonly CaptureRequest _req;
        private readonly Theme _t;
        // The cut and the clicks, in the picture's pixels (shared with the
        // recording's photos): this window shows the picture over the whole
        // game and hands it the mouse.
        private readonly PictureMarks _marks = new PictureMarks();

        public event EventHandler Changed;
        // Esc or Alt+F4 while the keys are here: the whole capture ends (never
        // the picture alone, which left the bar waiting behind nothing).
        public event EventHandler CancelRequested;

        private const int WM_SYSCOMMAND = 0x0112, SC_CLOSE = 0xF060;

        public FreezeView(Pixels picture, CaptureRequest req, Theme theme)
        {
            Picture = picture;
            _bmp = picture.ToBitmap();
            _req = req;
            _t = theme;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // A managed TopMost setter can activate even a NOACTIVATE form.
            // Its native style below keeps Esc/Alt+F4 in the capture bar.
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
            StartPosition = FormStartPosition.Manual;
            _marks.Picture = picture.Size;
            _marks.AllowCut = true;
            _marks.AllowClicks = false;
            _marks.ClickInsideCut = req.ClickInsideCut;
            _marks.MaxClicks = req.MaxClicks;
            _marks.Changed += delegate { Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); };
        }

        // Never activated: a click on the picture neither takes the keys (Esc,
        // Alt+F4 stay with the bar) nor brings the picture above the bar.
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST; return cp; }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == WM_SYSCOMMAND && (m.WParam.ToInt64() & 0xFFF0) == SC_CLOSE)
            {
                if (CancelRequested != null) CancelRequested(this, EventArgs.Empty);
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (CancelRequested != null) CancelRequested(this, EventArgs.Empty); return true; }
            if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        public Rectangle Cut { get { return _marks.Cut; } }
        public List<Point> Clicks { get { return _marks.Clicks; } }
        public bool CanUndo { get { return _marks.CanUndo; } }
        internal bool AllowsCut { get { return _marks.AllowCut; } }
        internal bool AllowsClicks { get { return _marks.AllowClicks; } }
        internal bool ClicksDimmed { get { return _marks.FaintClicks; } }

        // The cut of before (a picture taken again): shown dashed when another is made.
        public Rectangle Reference { get { return _marks.Reference; } set { _marks.Reference = value; Invalidate(); } }

        // 3.3.3: what the mouse does in this step (the cut, or the clicks; the
        // clicks of the next step shown dimmed), with a fresh undo.
        public void Configure(bool cut, bool clicks, bool dimClicks)
        {
            _marks.AllowCut = cut;
            _marks.AllowClicks = clicks;
            _marks.FaintClicks = dimClicks;
            _marks.ShowCut = true;
            if (clicks) _marks.SeedUndoByClicks();
            else _marks.ForgetUndo();
            Invalidate();
        }

        // The marks see the picture where it is drawn now: the whole window.
        private PictureMarks Marks
        {
            get
            {
                _marks.View = ClientRectangle;
                _marks.HitRadius = LogicalToDeviceUnits(16);
                return _marks;
            }
        }

        // The tag "Imagem congelada" steps aside while the mouse is near it: it
        // covered the game's corner (a HUD, a button) where one may cut or click.
        private bool _pointerNearTag;
        internal bool FrozenTagShown { get { return !_pointerNearTag; } }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_pointerNearTag) { _pointerNearTag = false; Invalidate(); }
        }

        private void TrackTag(Point at)
        {
            var box = TagBox();
            bool near = Rectangle.Inflate(box, LogicalToDeviceUnits(24), LogicalToDeviceUnits(24)).Contains(at);
            if (near == _pointerNearTag) return;
            _pointerNearTag = near;
            Invalidate(Rectangle.Inflate(box, LogicalToDeviceUnits(4), LogicalToDeviceUnits(4)));
        }

        public Rectangle CutOnScreen
        {
            get
            {
                if (_marks.Cut.IsEmpty) return Rectangle.Empty;
                var r = Marks.ToView(_marks.Cut);
                r.Offset(Left, Top);
                return r;
            }
        }

        public void Set(Rectangle cut, List<Point> clicks) { Marks.Set(cut, clicks); }

        public void Undo() { Marks.Undo(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (Marks.Down(e.Location)) Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            TrackTag(e.Location);
            if (Marks.Move(e.Location)) Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_marks.Pressed) return;
            Capture = false;
            Marks.Up(e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var marks = Marks;
            double scale = ClientSize.Width / (double)Picture.Width;
            g.InterpolationMode = scale < 0.99 || scale > 1.01 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_bmp, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
            g.PixelOffsetMode = PixelOffsetMode.Default;
            var accent = _t != null ? _t.Accent : Color.FromArgb(76, 175, 130);
            Func<int, int> px = LogicalToDeviceUnits;
            if (marks.Cut.IsEmpty)
                using (var shade = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(shade, ClientRectangle);
            marks.PaintCut(g, accent, px);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = new Pen(accent, LogicalToDeviceUnits(3))) g.DrawRectangle(edge, 1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
            marks.PaintClicks(g, accent, _t != null ? _t.AccentText : Color.Black, px);
            PaintFrozenTag(g);
        }

        // "Imagem congelada · o jogo segue por trás", in the top corner: why
        // the game stands still on the screen.
        // Where the tag goes (worked out apart: the mouse checks it too).
        private Rectangle TagBox()
        {
            Func<int, int> px = LogicalToDeviceUnits;
            int icon = px(14), hw = Draw.MeasureText("Imagem congelada", Fonts.SmallBold, 0f).Width, rw = Draw.MeasureText("· o jogo segue por trás", Fonts.Small, 0f).Width;
            int w = px(10) + icon + px(7) + hw + px(6) + rw + px(12);
            return new Rectangle(px(14), px(12), Math.Min(w, Math.Max(px(40), ClientSize.Width - px(28))), px(28));
        }

        private void PaintFrozenTag(Graphics g)
        {
            Func<int, int> px = LogicalToDeviceUnits;
            const string head = "Imagem congelada", rest = "· o jogo segue por trás";
            int icon = px(14), hw = Draw.MeasureText(head, Fonts.SmallBold, 0f).Width, rw = Draw.MeasureText(rest, Fonts.Small, 0f).Width;
            int h = px(28);
            var pill = TagBox();
            if (_pointerNearTag) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Draw.FillRounded(g, pill, h / 2, Color.FromArgb(220, 10, 14, 16));
            Draw.StrokeRounded(g, pill, h / 2, Color.FromArgb(40, 255, 255, 255), 1f);
            int x = pill.Left + px(10);
            Icons.Paint(g, Icons.Freeze, new Rectangle(x, pill.Top + (h - icon) / 2, icon, icon), Color.FromArgb(159, 216, 255));
            x += icon + px(7);
            Draw.Text(g, head, Fonts.SmallBold, Color.White, new Rectangle(x, pill.Top, hw + px(2), h), ContentAlignment.MiddleLeft);
            x += hw + px(6);
            Draw.Text(g, rest, Fonts.Small, Color.FromArgb(185, 255, 255, 255), new Rectangle(x, pill.Top, Math.Max(1, pill.Right - x - px(8)), h), ContentAlignment.MiddleLeft);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _bmp.Dispose();
            base.Dispose(disposing);
        }
    }
}
