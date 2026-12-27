using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: a reaction a stage looks for (or would: `On`), as its list says it:
    // one of its own, or one that counts in any stage, with its switch here.
    internal sealed class StageLook
    {
        public string Id = "", Name = "", Line = "";
        public bool Global;
        public bool On = true;             // looked for in this stage (a global's switch)
        public string Locked = "";         // why the switch does not answer here ("" it does)
        public bool Alert;                 // the line says something it lacks
        public bool CanRise;               // there is another before it, of its kind
    }

    // 3.5: the card of a macro a reaction passes to, on the Fluxos page in
    // place of the reaction's: what it runs, how (again and again until a
    // reaction takes the flow away, or once), its wait on arriving, and what
    // is done with it. 3.6: and what it looks for, in the order it looks, each
    // with its picture; its name, its place and its ⋯ are the panel's heading.
    internal sealed class NodeCard : Card
    {
        private readonly NoteBox _note = new NoteBox { Warn = true };
        private readonly RichLabel _say = new RichLabel { Font = Fonts.Body, Secondary = true };
        private readonly TextLabel _macroCap = Cap("Macro");
        private readonly FieldButton _macro = new FieldButton { MenuArrow = true };
        private readonly IconButton _edit = new IconButton { Caption = "Editar", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 11, Middle = true, AccessibleName = "Editar os passos deste macro" };
        // 3.5.5: how its macro runs: again and again until a reaction takes the
        // flow away, or once, then only its reactions are waited for.
        private readonly TextLabel _onceCap = Cap("Como roda");
        private readonly Segmented _once = new Segmented { ArrowsMove = true, Fill = true, ItemPadding = 9 };
        private bool _onceShown, _syncingOnce;
        // Its arrival wait, in seconds (0,5 s steps; 0: none). This is not
        // the initial countdown: Player.EnterNode applies it after a reaction.
        private readonly TextLabel _waitCap = Cap("Espera ao entrar");
        private readonly Stepper _wait = new Stepper { Minimum = 0, Maximum = Flow.MaxWaitMs, Increment = 500, Divisor = 1000, Decimals = 1, Suffix = " s" };
        private string _waitTip = "";
        private bool _waitShown, _syncingWait;
        private readonly TextLabel _looksCap = Cap("Olha nesta ordem");
        private readonly List<LookRow> _looks = new List<LookRow>();
        private readonly Invite _invite = new Invite();
        private readonly IconButton _add = new IconButton { Icon = Icons.Plus, Caption = "Nova reação", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 9, Middle = true };
        private readonly IconButton _next = new IconButton { Icon = Icons.Plus, Caption = "Próxima etapa", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 9, Middle = true };
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300 };
        private ContextMenuStrip _menu;

        public event Action SwapClicked, EditClicked, RecordClicked, WatchClicked, AddClicked, RemoveClicked;
        public event Action PreviewClicked, PrepareClicked, NextStageClicked;   // 3.6: the last two
        public bool PreviewEnabled = true, PrepareShown, PrepareEnabled = true, PrepareSees;
        internal const string SeesWords = "Ver a foto do jogo guardada…";   // no new one can be taken: only to see it, or take it out

        public event Action<int> WaitChanged;   // 3.5.3: the wait, in ms, as the person set it
        public event Action<bool> OnceChanged;  // 3.5.5: true: "Uma vez"
        public event Action<string, bool> GlobalToggled;   // 3.5.9: its id; looked for here
        public event Action<string> LookClicked, LookRaised, Told;   // 3.6: its id; its id; why something does not answer
        // Its own state: Visible answers for the page too (false while the card is hidden).
        private bool _watchShown = true;
        // 3.5.2: the main's card: no "Só esperar", no removing it.
        private bool _forMain, _removeShown = true, _canAdd = true, _watch, _hasMacro, _noteOn, _ownLooks;
        private string _addWhy = "", _kind = "";

        // 3.5.15: what the page knows of the macro that runs here (its name,
        // "13 passos · 7 s").
        public string MacroName = "", MacroSub = "";
        // 3.6: the reaction that leads here ("" the flow starts here); on the
        // way a stall opens; the panel's ⋯; and where a reaction's picture is.
        public string ViaName = "";
        public bool Recovery;
        public Control MoreAnchor;
        public Func<string, MapRow> PictureOf;

        private static TextLabel Cap(string text) { return new TextLabel { Text = text, Font = Fonts.Eyebrow, Muted = true, Tag = "muted" }; }

        public NodeCard()
        {
            ShowBorder = false;   // one surface with the panel (it was a card in a card)
            foreach (Control c in new Control[] { _note, _say, _macroCap, _macro, _edit, _onceCap, _once, _waitCap, _wait, _looksCap, _invite, _add, _next }) Controls.Add(c);
            _once.SetItems("Repete", "Uma vez");
            _once.AccessibleName = "Como o macro roda";
            _tips.SetToolTip(_once, "Repete: roda de novo e de novo, até uma reação tirar o fluxo daqui.\nUma vez: roda os passos uma vez; depois só espera uma reação tirar o fluxo daqui.");
            _tips.SetToolTip(_edit, "Editar os passos deste macro");
            _tips.SetToolTip(_next, "Quando uma tela aparecer, passa para outro macro");
            _next.AccessibleName = "Próxima etapa: quando uma tela aparecer, passa para outro macro";
            _once.SelectedIndexChanged += delegate
            {
                SayOnce();
                if (!_syncingOnce && OnceChanged != null) OnceChanged(_once.SelectedIndex == 1);
            };
            _wait.ValueChanged += delegate
            {
                if (_syncingWait) return;
                int v = Flow.ClampWait(_wait.Value);   // what the flow keeps (tenths of a second)
                if (v != _wait.Value) { _syncingWait = true; try { _wait.Value = v; } finally { _syncingWait = false; } }
                if (WaitChanged != null) WaitChanged(v);
            };
            _note.Click += delegate { if (_note.Way.Length > 0) Raise(SwapClicked); };
            _macro.Click += delegate { Raise(SwapClicked); };
            _edit.Click += delegate { Raise(EditClicked); };
            _invite.Button.Click += delegate { AskToAdd(); };
            _add.Click += delegate { AskToAdd(); };
            _next.Click += delegate
            {
                if (Recovery) { if (Told != null) Told("Durante a recuperação nenhum macro roda: use Nova reação."); }
                else if (!_canAdd) { if (Told != null) Told(_addWhy); }
                else Raise(NextStageClicked);
            };
            Order();
        }

        // Tab as the card reads: the macro, how it runs, the wait, what it
        // looks for, then its foot.
        private void Order()
        {
            int tab = 0;
            foreach (Control c in new Control[] { _note, _macro, _edit, _once, _wait }) c.TabIndex = tab++;
            foreach (var l in _looks) l.TabIndex = tab++;
            foreach (Control c in new Control[] { _invite, _add, _next }) c.TabIndex = tab++;
        }

        private int P(int v) { return LogicalToDeviceUnits(v); }

        // For the tests.
        internal string KindText { get { return _kind; } }
        internal string SayText { get { return _say.Text; } }
        internal string NoteText { get { return _noteOn ? _note.Text : ""; } }
        internal bool ForMain { get { return _forMain; } }
        internal bool WatchShown { get { return _watchShown; } }
        internal bool RemoveShown { get { return _removeShown; } }
        internal string AddCaption { get { return _canAdd ? _add.Caption : _addWhy; } }
        internal bool CanAdd { get { return _canAdd; } }
        internal bool WaitShown { get { return _waitShown; } }
        internal Stepper WaitControl { get { return _wait; } }
        internal string WaitCaption { get { return _waitCap.Text; } }
        internal string WaitHint { get { return _waitTip; } }
        internal bool OnceShown { get { return _onceShown; } }
        internal Segmented OnceControl { get { return _once; } }
        internal string OnceHint { get { return _once.SelectedIndex == 1 ? OnceWords : RepeatWords; } }
        internal FieldButton MacroButton { get { return _macro; } }
        internal IconButton AddButton { get { return _ownLooks ? _add : _invite.Button; } }
        internal Control MoreButton { get { return MoreAnchor; } }
        internal ContextMenuStrip MenuShown { get { return _menu; } }
        internal const string RepeatWords = "roda de novo e de novo, até uma reação tirar o fluxo daqui";
        internal const string OnceWords = "roda os passos uma vez; depois só espera uma reação tirar o fluxo daqui";
        // 3.5.9: what the card lists of the whole flow ("Desconectou=sim, Carta=não").
        internal string GlobalsText
        {
            get
            {
                var parts = new List<string>();
                foreach (var g in _looks) if (g.Look.Global) parts.Add(g.Look.Name + "=" + (g.Toggle.Checked ? "sim" : "não"));
                return string.Join(", ", parts.ToArray());
            }
        }
        // 3.6: the whole list, in order: "Vitória: Clica e volta à etapa 1".
        internal string LooksText { get { return string.Join(" | ", _looks.ConvertAll(l => l.Look.Name + ": " + l.Look.Line).ToArray()); } }
        internal LookRow LookFor(string id) { return _looks.Find(x => x.Look.Id == id); }
        internal ToggleSwitch GlobalToggleFor(string id) { var g = _looks.Find(x => x.Look.Global && x.Look.Id == id); return g == null ? null : g.Toggle; }
        internal bool GlobalsShown { get { return _looks.Exists(x => x.Look.Global); } }

        // 3.5.9, 3.6: what this stage looks for, in the order it looks.
        public void ShowLooks(List<StageLook> items)
        {
            items = items ?? new List<StageLook>();
            // The same reactions: each told its state in place (the switch just
            // pressed stays, with the keyboard on it; never told back as a change).
            bool same = items.Count == _looks.Count;
            for (int i = 0; same && i < items.Count; i++) same = items[i].Id == _looks[i].Look.Id && items[i].Global == _looks[i].Look.Global;
            if (!same)
            {
                string kept = null;
                foreach (var old in _looks) if (old.ContainsFocus) kept = old.Look.Id;
                foreach (var old in _looks) { Controls.Remove(old); old.Dispose(); }
                _looks.Clear();
                foreach (var it in items)
                {
                    var row = new LookRow(this) { PictureOf = id => PictureOf == null ? null : PictureOf(id) };
                    row.ApplyTheme(T);   // made after the card took its theme (ThemedControl starts with "Escuro")
                    row.Chosen += delegate(string id) { if (LookClicked != null) LookClicked(id); };
                    row.Raised += delegate(string id) { if (LookRaised != null) LookRaised(id); };
                    row.Toggled += delegate(string id, bool on) { if (GlobalToggled != null) GlobalToggled(id, on); };
                    row.Told += delegate(string why) { if (Told != null) Told(why); };
                    Controls.Add(row);
                    _looks.Add(row);
                }
                Order();
                // One moved up: the keyboard goes with it.
                for (int i = 0; i < items.Count; i++) { _looks[i].Set(items[i]); if (items[i].Id == kept) _looks[i].Focus(); }
            }
            else for (int i = 0; i < items.Count; i++) _looks[i].Set(items[i]);
            _ownLooks = items.Exists(x => !x.Global);
            _looksCap.Text = items.Count > 1 ? "Olha nesta ordem" : "O que ele olha aqui";
            Relayout();
        }

        // 3.5.5: how it runs, shown (never told back as a change).
        private void ShowOnce(bool shown, bool ranOnce)
        {
            _onceShown = shown;
            _once.Visible = _onceCap.Visible = shown;
            _syncingOnce = true;
            try { _once.SelectedIndex = ranOnce ? 1 : 0; }
            finally { _syncingOnce = false; }
            SayOnce();
        }

        private void SayOnce()
        {
            _once.AccessibleDescription = _once.SelectedIndex == 1 ? OnceWords : RepeatWords;
        }

        // 3.5.3: the wait shown (never told back as a change).
        private void ShowWait(bool shown, int ms, bool forMain)
        {
            _waitShown = shown;
            _waitCap.Visible = _wait.Visible = shown;
            _waitCap.Text = forMain ? "Espera ao voltar" : "Espera ao entrar";
            _waitTip = forMain ? "Conta quando o fluxo volta para cá, antes do primeiro passo. A primeira vez começa na hora."
                               : "Conta quando ele chega aqui, antes do primeiro passo. Não conta de novo a cada repetição.";
            _wait.AccessibleName = _waitCap.Text;
            _wait.AccessibleDescription = _waitTip;
            _tips.SetToolTip(_wait, _waitTip);
            _tips.SetToolTip(_waitCap, _waitTip);
            _syncingWait = true;
            try { _wait.Value = Math.Max(0, Math.Min(Flow.MaxWaitMs, ms)); }
            finally { _syncingWait = false; }
        }

        // The macro's field: its name and steps, or what is missing there.
        private void ShowMacro(string fallbackName, bool missing)
        {
            string name = string.IsNullOrEmpty(MacroName) ? fallbackName ?? "" : MacroName;
            bool gone = missing && name.Length > 0 && _kind.Contains("Biblioteca");
            _macro.Icon = _watch || _hasMacro ? "" : Icons.Warning;
            _macro.Caption = _watch ? "Nenhum, só esperar" : _hasMacro ? name : gone ? name : "Escolher o macro";
            _macro.Sub = _watch ? "Nada roda enquanto espera" : _hasMacro ? (string.IsNullOrEmpty(MacroSub) ? "" : MacroSub) : gone ? "Não está mais na Biblioteca" : "O que roda nesta etapa";
            _macro.AccessibleName = _watch ? "Nenhum macro roda aqui. Escolher um macro" : _hasMacro ? "Macro: " + name + (string.IsNullOrEmpty(MacroSub) ? "" : ", " + MacroSub) + ". Trocar"
                                  : gone ? name + ", que não está mais na Biblioteca. Escolher outro macro" : "Escolher o macro que roda nesta etapa";
            _tips.SetToolTip(_macro, _watch ? "Escolher um macro para rodar aqui" : _hasMacro ? "Trocar o macro que roda aqui" : "Escolher o macro que roda aqui");
            _edit.Visible = _hasMacro;
        }

        // What happens here, in a sentence.
        internal static string PhraseOf(bool watch, bool hasMacro, bool ranOnce, string via)
        {
            return watch ? "**Nada roda aqui.** Ele só espera uma destas telas."
                 : !hasMacro ? "Escolha o que roda quando " + (via.Length > 0 ? "**" + via.Replace("*", "") + "** aparecer." : "o fluxo começar.")
                 : ranOnce ? "**Roda uma vez**, sempre olhando a tela, e depois espera." : "**Fica repetindo** e olhando a tela, até uma reação mudar de etapa.";
        }

        // `path`: "Enel-Portal › Luta do boss" (the panel's heading says it;
        // the card names the last). `kind`: "macro · 12 passos", "falta escolher o macro"...
        // (`missing`: said as a warning). `say`: what is wrong there (`warn`), or
        // what else there is to know. `canAdd`: a reaction of its own fits (12
        // at a time, with the globals); `addWhy` when not.
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy)
        {
            Fill(path, kind, missing, say, warn, watch, hasMacro, canAdd, addWhy, 0);
        }

        // 3.5.3: `waitMs`: its "espera ao chegar" (a wait has none).
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy, int waitMs)
        {
            Fill(path, kind, missing, say, warn, watch, hasMacro, canAdd, addWhy, waitMs, false);
        }

        // 3.5.5: `ranOnce`: its macro runs once and waits (a wait has none to run).
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy, int waitMs, bool ranOnce)
        {
            string last = path ?? "";
            int cut = last.LastIndexOf(" › ", StringComparison.Ordinal);
            if (cut >= 0) last = last.Substring(cut + 3);
            FillAll(false, last, kind, missing, say, warn, watch, hasMacro, canAdd, addWhy, waitMs, ranOnce);
        }

        // 3.5.2: the main's card. `name`: its macro; `kind`: "macro principal ·
        // 5 passos · Roblox" (or what is wrong, `missing`); `canAdd`/`addWhy` as
        // a branch's.
        public void FillMain(string name, string kind, bool missing, string say, bool warn, bool hasMacro, bool canAdd, string addWhy)
        {
            FillMain(name, kind, missing, say, warn, hasMacro, canAdd, addWhy, 0);
        }

        public void FillMain(string name, string kind, bool missing, string say, bool warn, bool hasMacro, bool canAdd, string addWhy, int waitMs)
        {
            FillMain(name, kind, missing, say, warn, hasMacro, canAdd, addWhy, waitMs, false);
        }

        public void FillMain(string name, string kind, bool missing, string say, bool warn, bool hasMacro, bool canAdd, string addWhy, int waitMs, bool ranOnce)
        {
            FillAll(true, name, kind, missing, say, warn, false, hasMacro, canAdd, addWhy, waitMs, ranOnce);
        }

        private void FillAll(bool main, string name, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy, int waitMs, bool ranOnce)
        {
            _forMain = main;
            _watch = watch;
            _hasMacro = hasMacro;
            _kind = kind ?? "";
            ShowOnce(hasMacro, ranOnce);
            ShowWait(hasMacro, waitMs, main);
            _watchShown = !main && !watch;
            _removeShown = !main;
            ShowMacro(name, missing);
            _noteOn = warn && !string.IsNullOrEmpty(say);
            _note.Text = _noteOn ? say : "";
            _note.Way = _noteOn && missing ? (MacroName.Length > 0 ? "Escolher outro" : "Escolher") : "";
            _say.SetMarkup(PhraseOf(watch, hasMacro || (missing && MacroName.Length > 0), ranOnce, ViaName) + (warn || string.IsNullOrEmpty(say) ? "" : " " + say));
            _canAdd = canAdd;
            _addWhy = addWhy ?? "";
            _add.AccessibleName = canAdd ? "Nova reação nesta " + (_watch ? "espera" : "etapa") : "Nova reação: " + _addWhy;
            _tips.SetToolTip(_add, canAdd ? "Mostrar uma tela do jogo e dizer o que fazer quando ela aparecer" : _addWhy);
            Relayout();
        }

        // ---- the menus ----

        private ContextMenuStrip NewMenu()
        {
            if (_menu != null) _menu.Dispose();
            _menu = AppMenu.Create(T);
            return _menu;
        }

        private static void Raise(Action a) { if (a != null) a(); }

        // Nova reação; when none fits here, why.
        private void AskToAdd()
        {
            if (_canAdd) Raise(AddClicked);
            else if (Told != null) Told(_addWhy.Length > 0 ? _addWhy : "Não cabe outra reação aqui.");
        }

        // ⋯: what is done with the stage itself.
        internal void OpenMoreMenu()
        {
            var m = NewMenu();
            if (PreviewClicked != null) AppMenu.Add(m, "Prévia a partir daqui", Icons.Eye, delegate { Raise(PreviewClicked); }, PreviewEnabled, false, false, "Ctrl+P").Name = "previewstep";
            if (_hasMacro) AppMenu.Add(m, "Editar os passos do macro", Icons.Pencil, delegate { Raise(EditClicked); }).Name = "editmacro";
            if (PrepareShown) AppMenu.Add(m, PrepareSees ? SeesWords : "Preparar o jogo para ele…", Icons.Photo, delegate { Raise(PrepareClicked); }, PrepareEnabled).Name = "prepare";
            AppMenu.Add(m, "Gravar um macro novo para cá", Icons.Record, delegate { Raise(RecordClicked); }).Name = "record";
            if (_watchShown) AppMenu.Add(m, "Só esperar, sem rodar macro", Icons.Clock, delegate { Raise(WatchClicked); }).Name = "watch";
            if (_removeShown)
            {
                AppMenu.Separator(m);
                AppMenu.Add(m, _watch ? "Tirar esta espera…" : "Tirar esta etapa…", Icons.Trash, delegate { Raise(RemoveClicked); }, true, true).Name = "remove";
            }
            var by = MoreAnchor ?? this;
            AppMenu.Show(m, by, new Point(by.Width - m.PreferredSize.Width, by == this ? P(4) : by.Height + P(4)), T);
        }

        // ---- layout: one column, the panel's width ----

        private int Lay(int width, bool place)
        {
            int pad = P(16), inner = Math.Max(P(160), width - pad * 2), y = 0, gap = P(14), near = P(6);
            if (_noteOn)
            {
                int h = _note.HeightFor(inner);
                if (place) _note.Bounds = new Rectangle(pad, y, inner, h);
                y += h + P(12);
            }
            int sayH = _say.HeightFor(inner);
            if (place) _say.Bounds = new Rectangle(pad, y, inner, sayH);
            y += sayH + P(10);
            // The macro, as a field, and its steps.
            if (place) _macroCap.Bounds = new Rectangle(pad, y, inner, P(16));
            y += P(16) + near;
            int ew = _hasMacro ? _edit.NaturalWidth + near : 0, mh = _macro.HeightAt(inner - ew);
            if (place)
            {
                _macro.Bounds = new Rectangle(pad, y, inner - ew, mh);
                if (ew > 0) _edit.Bounds = new Rectangle(pad + inner - ew + near, y, ew - near, mh);
            }
            y += mh + gap;
            if (_onceShown || _waitShown)
            {
                // 3.5.5: how it runs (the long words in its tooltip), and beside
                // it the wait on arriving; one under the other when they do not fit.
                int boxW = Math.Max(P(112), Draw.MeasureText(_waitCap.Text, _waitCap.Font, 0f).Width + P(4)), need = 0;
                foreach (var it in _once.Items) need += Draw.MeasureText(it, Fonts.Control, 0f).Width + P(20);
                bool beside = _onceShown && _waitShown && inner - boxW - P(10) >= need + P(12);
                int ow = beside ? inner - boxW - P(10) : inner;
                if (_onceShown && place)
                {
                    _onceCap.Bounds = new Rectangle(pad, y, ow, P(16));
                    _once.Bounds = new Rectangle(pad, y + P(16) + near, ow, P(34));
                }
                if (_onceShown && !beside) y += P(16) + near + P(34) + gap;
                if (_waitShown && place)
                {
                    int wx = beside ? pad + ow + P(10) : pad;
                    _waitCap.Bounds = new Rectangle(wx, y, boxW, P(16));
                    _wait.Bounds = new Rectangle(wx, y + P(16) + near, boxW, P(34));
                }
                if (_waitShown || beside) y += P(16) + near + P(34) + gap;
            }
            // What it looks for.
            bool any = _looks.Count > 0;
            if (any)
            {
                if (place) _looksCap.Bounds = new Rectangle(pad, y, inner, P(16));
                y += P(16) + P(4);
                foreach (var l in _looks)
                {
                    if (place) l.Bounds = new Rectangle(pad - P(LookRow.Outset), y, inner + P(LookRow.Outset) * 2, P(42));
                    y += P(42);
                }
                y += P(8);
            }
            if (_ownLooks)
            {
                int half = (inner - near) / 2;
                bool side = Math.Max(_add.NaturalWidth, _next.NaturalWidth) <= half;
                if (place)
                {
                    _add.Bounds = new Rectangle(pad, y, side ? half : inner, P(30));
                    _next.Bounds = side ? new Rectangle(pad + inner - half, y, half, P(30)) : new Rectangle(pad, y + P(36), inner, P(30));
                }
                y += side ? P(30) : P(66);
            }
            else
            {
                int h = _invite.HeightAt(inner);
                if (place) _invite.Bounds = new Rectangle(pad, y, inner, h);
                y += h;
            }
            if (place)
            {
                _note.Visible = _noteOn;
                _looksCap.Visible = any;
                _add.Visible = _next.Visible = _ownLooks;
                _invite.Visible = !_ownLooks;
            }
            return y + P(12);
        }

        // The height it takes at `width` (the page gives it that room).
        internal int HeightAt(int width) { return Lay(width, false); }

        public void Relayout()
        {
            Height = Lay(Width, true);
            Invalidate(true);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(Width, true); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                if (_menu != null) _menu.Dispose();
            }
            base.Dispose(disposing);
        }

        // Nothing of its own to look for yet: what the next thing to do is.
        private sealed class Invite : ThemedControl
        {
            private const string Head = "Agora mostre uma tela do jogo", Words = "Quando ela aparecer, ele clica, troca de macro ou recomeça.";
            public readonly IconButton Button = new IconButton { Icon = Icons.Plus, Caption = "Nova reação", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 11 };

            public Invite() { TabStop = false; Controls.Add(Button); AccessibleName = Head + ". " + Words; }

            private int S(int v) { return LogicalToDeviceUnits(v); }
            private int HeadHeight(int width) { return Draw.MeasureWrappedHeight(Head, Fonts.Control, width - S(28)) + S(1); }
            private int WordsHeight(int width) { return Draw.MeasureWrappedHeight(Words, Fonts.Small, width - S(28)) + S(2); }
            public int HeightAt(int width) { return S(12) + HeadHeight(width) + S(2) + WordsHeight(width) + S(8) + S(30) + S(12); }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                Button.Bounds = new Rectangle(S(14), Height - S(42), Math.Min(Width - S(28), Button.NaturalWidth), S(30));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, r, S(10), Theme.Blend(T.Surface, T.Accent, 0.12));
                Draw.StrokeRounded(g, r, S(10), Theme.Blend(T.Surface, T.Accent, 0.42), 1f);
                int h = HeadHeight(Width);
                Draw.Text(g, Head, Fonts.Control, T.Text, new Rectangle(S(14), S(12), Width - S(28), h), ContentAlignment.TopLeft, 0f, true);
                Draw.Text(g, Words, Fonts.Small, T.TextSecondary, new Rectangle(S(14), S(12) + h + S(2), Width - S(28), WordsHeight(Width)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // One it looks for: its picture, its name, what it does; ↑ looks for
        // it before; and, for one of any stage, whether it is looked for here.
        internal sealed class LookRow : ThemedControl
        {
            public const int Outset = 6;      // the pill under the mouse goes past the words
            public StageLook Look = new StageLook();
            public Func<string, MapRow> PictureOf;
            public readonly ToggleSwitch Toggle = new ToggleSwitch { Visible = false };
            public readonly IconButton Up = new IconButton { Icon = Icons.Up, Role = ButtonRole.Ghost, EveryClickCounts = true, Visible = false };
            public event Action<string> Chosen, Raised, Told;
            public event Action<string, bool> Toggled;
            private bool _syncing, _down;
            private readonly NodeCard _card;

            public LookRow(NodeCard card)
            {
                _card = card;
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.PushButton;
                Controls.Add(Up);
                Controls.Add(Toggle);
                Up.Click += delegate { if (Raised != null) Raised(Look.Id); };
                Toggle.CheckedChanged += delegate { if (!_syncing && Toggled != null) Toggled(Look.Id, Toggle.Checked); };
            }

            public void Set(StageLook look)
            {
                Look = look;
                _syncing = true;
                try { Toggle.Checked = look.On; }
                finally { _syncing = false; }
                Toggle.Enabled = look.Locked.Length == 0;
                Toggle.AccessibleName = "Olhar " + look.Name + " nesta etapa";
                Up.AccessibleName = "Olhar " + look.Name + " antes (sobe na ordem)";
                AccessibleName = look.Name + ": " + look.Line;
                _card._tips.SetToolTip(Up, look.Global ? "Olhar antes (sobe na ordem, em qualquer etapa)" : "Olhar antes (sobe na ordem)");
                _card._tips.SetToolTip(Toggle, "Olhar nesta etapa");
                bool cut = Draw.MeasureText(look.Name, Fonts.Control, 0f).Width > WordsRoom || Draw.MeasureText(look.Line, Fonts.Small, 0f).Width > WordsRoom;
                _card._tips.SetToolTip(this, cut ? look.Name + "\n" + look.Line : "");
                if (Up.Visible != look.CanRise) Up.Visible = look.CanRise;
                if (Toggle.Visible != look.Global) Toggle.Visible = look.Global;
                Lay();
                Invalidate();
            }

            private int S(int v) { return LogicalToDeviceUnits(v); }
            private int WordsX { get { return S(Outset) + S(58) + S(10); } }
            private int WordsRoom { get { return Math.Max(S(30), Width - WordsX - S(Outset) - (Look.Global ? S(46) : 0) - (Look.CanRise ? S(34) : 0)); } }

            private void Lay()
            {
                int x = Width - S(Outset);
                if (Look.Global) { x -= S(36); Toggle.Bounds = new Rectangle(x, (Height - S(20)) / 2, S(36), S(20)); x -= S(10); }
                if (Look.CanRise) { x -= S(28); Up.Bounds = new Rectangle(x, (Height - S(28)) / 2, S(28), S(28)); }
            }
            protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }

            // A press on a switch that does not answer reaches the row: it says why.
            private bool OnLocked(Point p) { return Look.Global && Look.Locked.Length > 0 && Toggle.Bounds.Contains(p); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !OnLocked(e.Location)) { _down = true; Focus(); Invalidate(); }
                base.OnMouseDown(e);
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool was = _down;
                _down = false;
                Invalidate();
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left || !ClientRectangle.Contains(e.Location)) return;
                if (OnLocked(e.Location)) { if (Told != null) Told(Look.Locked); }
                else if (was && Chosen != null) Chosen(Look.Id);
            }
            protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                {
                    if (!KeyRepeat && Chosen != null) Chosen(Look.Id);
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                float k = S(100) / 100f;
                var box = new Rectangle(0, S(1), Width - 1, Height - S(2) - 1);
                if (Hover || _down) Draw.FillRounded(g, box, S(8), _down ? Theme.Darken(T.Ghost, 0.08) : T.Ghost);
                if (ShowsFocus) Draw.StrokeRounded(g, box, S(8), Color.FromArgb(160, T.Accent), 1f);
                var pic = new Rectangle(S(Outset), (Height - S(30)) / 2, S(58), S(30));
                var row = PictureOf == null ? null : PictureOf(Look.Id);
                if (row == null || (row.Thumb == null && row.Frame == null)) ReactionPhoto.PaintMissing(g, T, pic, S(6), k, Fonts.Control);
                else ReactionPhoto.Paint(g, T, pic, S(6), k, row.Frame, row.Thumb, row.Cut, null, row.Aspect, true, false);
                bool dim = !Look.On;
                Draw.Text(g, Look.Name, Fonts.Control, dim ? T.Muted : T.Text, new Rectangle(WordsX, S(3), WordsRoom, S(19)), ContentAlignment.MiddleLeft);
                Draw.Text(g, Look.Line, Fonts.Small, Look.Alert ? T.WarningInk : T.Muted, new Rectangle(WordsX, S(21), WordsRoom, S(17)), ContentAlignment.MiddleLeft);
            }
        }
    }
}
