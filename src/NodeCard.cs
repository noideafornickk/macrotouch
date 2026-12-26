using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5: the card of a macro a reaction passes to, on the Fluxos page in
    // place of the reaction's (a click on the macro, on the map): what it
    // runs, how (again and again until a reaction takes the flow away, or
    // once), its wait on arriving, what happens there, and what is done with
    // it. 3.5.15: in the details panel, in one column; its name and where it
    // is are the panel's heading. The macro is a field (its steps beside its
    // name; ⌄ swaps it, ✎ edits it); the rest of its actions are menus.
    // 3.5.9: a reaction of the whole flow, and whether a box looks for it.
    internal sealed class GlobalHere
    {
        public string Id = "", Name = "";
        public bool On = true;
    }

    internal sealed class NodeCard : Card
    {
        private readonly TextLabel _macroCap = new TextLabel { Text = "MACRO", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly FieldButton _macro = new FieldButton { Icon = Icons.Play, MenuArrow = true };
        private readonly IconButton _edit = new IconButton { Icon = Icons.Pencil, Role = ButtonRole.Ghost, AccessibleName = "Editar os passos do macro" };
        private readonly TextLabel _say = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        // 3.5.5: how its macro runs: again and again until a reaction takes the
        // flow away, or once, then only its reactions are waited for.
        private readonly TextLabel _onceCap = new TextLabel { Text = "COMO RODA", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly Segmented _once = new Segmented { ArrowsMove = true, Fill = true };
        private bool _onceShown, _syncingOnce;
        // Its arrival wait, in seconds (0,5 s steps; 0: none). This is not
        // the initial countdown: Player.EnterNode applies it after a reaction.
        private readonly TextLabel _waitCap = new TextLabel { Text = "ESPERA AO ENTRAR", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly Stepper _wait = new Stepper { Minimum = 0, Maximum = Flow.MaxWaitMs, Increment = 500, Divisor = 1000, Decimals = 1, Suffix = " s" };
        private readonly TextLabel _waitHint = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.MiddleLeft };
        private string _waitTip = "";
        private bool _waitShown, _syncingWait;
        // 3.5.9: the reactions of the whole flow, each with its switch (off:
        // "não olhar neste passo", said beside its name); none: nothing shown.
        private readonly TextLabel _globCap = new TextLabel { Text = "TAMBÉM OLHA", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        internal const string OffWords = " · não olha aqui";
        private sealed class GlobalItem { public string Id, Title; public ToggleSwitch Toggle; public TextLabel Name; }
        private readonly List<GlobalItem> _globals = new List<GlobalItem>();
        private bool _syncingGlobals;
        private readonly IconButton _add = new IconButton { Icon = Icons.Plus, Caption = "Nova reação", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, MenuArrow = true };
        private readonly IconButton _moreActions = new IconButton { Icon = Icons.More, Role = ButtonRole.Neutral, AccessibleName = "Mais ações da caixa" };
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300 };
        private ContextMenuStrip _menu;

        public event Action SwapClicked, EditClicked, RecordClicked, WatchClicked, AddClicked, RemoveClicked;
        public event Action PreviewClicked;
        public bool PreviewEnabled = true;
        public event Action AddLiveClicked;     // 3.5.15: Nova reação › Capturar no jogo
        public event Action<int> WaitChanged;   // 3.5.3: the wait, in ms, as the person set it
        public event Action<bool> OnceChanged;  // 3.5.5: true: "Uma vez"
        public event Action<string, bool> GlobalToggled;   // 3.5.9: its id; looked for here
        // Its own state: Visible answers for the page too (false while the card is hidden).
        private bool _watchShown = true;
        // 3.5.2: the main's card: no "Só olhar", no removing it.
        private bool _forMain, _removeShown = true, _canAdd = true, _watch, _hasMacro;
        private string _addWhy = "", _kind = "";

        // 3.5.15: what the page knows of the macro that runs here (its name,
        // "13 passos · Roblox"), and whether the flow has a recording to cut
        // the new reaction from.
        public string MacroName = "", MacroSub = "";
        public bool HasRecording;

        public NodeCard()
        {
            ShowBorder = false;   // one surface with the panel (it was a card in a card)
            foreach (Control c in new Control[] { _macroCap, _macro, _edit, _say, _onceCap, _once, _waitCap, _wait, _waitHint, _globCap, _add, _moreActions }) Controls.Add(c);
            _globCap.Visible = false;
            _once.SetItems("Repete", "Uma vez");
            _once.AccessibleName = "Como o macro roda";
            _tips.SetToolTip(_once, "Repete: roda de novo e de novo, até uma reação tirar o fluxo daqui.\nUma vez: roda os passos uma vez; depois só espera uma reação tirar o fluxo daqui.");
            _tips.SetToolTip(_edit, "Editar os passos deste macro");
            _tips.SetToolTip(_moreActions, "Gravar um macro novo, só esperar aqui, remover");
            _once.SelectedIndexChanged += delegate
            {
                SayOnce();
                if (!_syncingOnce && OnceChanged != null) OnceChanged(_once.SelectedIndex == 1);
            };
            // Tab as the card reads: the macro, how it runs, the wait, then the foot.
            int tab = 0;
            foreach (Control c in new Control[] { _macro, _edit, _once, _wait, _add, _moreActions }) c.TabIndex = tab++;
            _wait.ValueChanged += delegate
            {
                if (_syncingWait) return;
                int v = Flow.ClampWait(_wait.Value);   // what the flow keeps (tenths of a second)
                if (v != _wait.Value) { _syncingWait = true; try { _wait.Value = v; } finally { _syncingWait = false; } }
                if (WaitChanged != null) WaitChanged(v);
            };
            _macro.Click += delegate { if (SwapClicked != null) SwapClicked(); };
            _edit.Click += delegate { if (EditClicked != null) EditClicked(); };
            _add.Click += delegate { OpenAddMenu(); };
            _moreActions.Click += delegate { OpenMoreMenu(); };
        }

        private int P(int v) { return LogicalToDeviceUnits(v); }

        // For the tests.
        internal string KindText { get { return _kind; } }
        internal string SayText { get { return _say.Text; } }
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
        internal IconButton AddButton { get { return _add; } }
        internal IconButton MoreButton { get { return _moreActions; } }
        internal ContextMenuStrip MenuShown { get { return _menu; } }
        internal const string RepeatWords = "roda de novo e de novo, até uma reação tirar o fluxo daqui";
        internal const string OnceWords = "roda os passos uma vez; depois só espera uma reação tirar o fluxo daqui";
        // 3.5.9: what the card lists of the whole flow ("Desconectou=sim, Carta=não").
        internal string GlobalsText
        {
            get
            {
                var parts = new List<string>();
                foreach (var g in _globals) parts.Add(g.Title + "=" + (g.Toggle.Checked ? "sim" : "não"));
                return string.Join(", ", parts.ToArray());
            }
        }
        internal ToggleSwitch GlobalToggleFor(string id) { var g = _globals.Find(x => x.Id == id); return g == null ? null : g.Toggle; }
        internal bool GlobalsShown { get { return _globals.Count > 0; } }

        // 3.5.9: the reactions of the whole flow this box can look for, each
        // with whether it does (the switch says it back as a change).
        public void ShowGlobals(List<GlobalHere> items)
        {
            items = items ?? new List<GlobalHere>();
            // The same reactions: each told its state in place (the switch just
            // pressed stays, with the keyboard on it; never told back as a change).
            bool same = items.Count == _globals.Count && items.Count > 0;
            for (int i = 0; same && i < items.Count; i++) same = items[i].Id == _globals[i].Id;
            if (same)
            {
                _syncingGlobals = true;
                try
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var g = _globals[i];
                        g.Title = items[i].Name;
                        g.Toggle.Checked = items[i].On;
                        g.Toggle.AccessibleName = "Olhar " + items[i].Name + " neste passo";
                        g.Name.Text = items[i].On ? items[i].Name : items[i].Name + OffWords;
                        g.Name.ForeColor = items[i].On ? T.Text : T.Muted;
                    }
                }
                finally { _syncingGlobals = false; }
                Relayout();
                return;
            }
            foreach (var old in _globals)
            {
                Controls.Remove(old.Toggle);
                Controls.Remove(old.Name);
                old.Toggle.Dispose();
                old.Name.Dispose();
            }
            _globals.Clear();
            foreach (var it in items)
            {
                var toggle = new ToggleSwitch { Checked = it.On, AccessibleName = "Olhar " + it.Name + " neste passo" };
                var name = new TextLabel { Font = Fonts.Small, Text = it.On ? it.Name : it.Name + OffWords, TextAlign = ContentAlignment.MiddleLeft, AutoColor = false };
                // 3.5.15: made after the card took its theme (ThemedControl starts with "Escuro").
                toggle.ApplyTheme(T);
                name.ApplyTheme(T);
                name.ForeColor = it.On ? T.Text : T.Muted;
                string id = it.Id;
                toggle.CheckedChanged += delegate { if (!_syncingGlobals && GlobalToggled != null) GlobalToggled(id, toggle.Checked); };
                Controls.Add(toggle);
                Controls.Add(name);
                _globals.Add(new GlobalItem { Id = id, Title = it.Name, Toggle = toggle, Name = name });
            }
            _globCap.Visible = _globals.Count > 0;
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
            _waitCap.Visible = _wait.Visible = _waitHint.Visible = shown;
            _waitCap.Text = forMain ? "ESPERA AO VOLTAR" : "ESPERA AO ENTRAR";
            _waitHint.Text = forMain ? "Antes do 1º passo, quando uma reação volta ou recomeça aqui." : "Antes do 1º passo, quando uma reação traz o fluxo para cá.";
            _waitTip = forMain ? "Antes do primeiro passo, ao voltar ou recomeçar por uma reação. Não muda a contagem do início."
                               : "Quando uma reação traz o fluxo para este macro, espera antes do primeiro passo. Não espera entre os ciclos.";
            _wait.AccessibleName = forMain ? "Espera ao voltar ou reiniciar" : "Espera ao entrar por reação";
            _wait.AccessibleDescription = _waitTip;
            _tips.SetToolTip(_wait, _waitTip);
            _tips.SetToolTip(_waitHint, _waitTip);
            _waitHint.ForeColor = T.Muted;
            _syncingWait = true;
            try { _wait.Value = Math.Max(0, Math.Min(Flow.MaxWaitMs, ms)); }
            finally { _syncingWait = false; }
        }

        // The macro's field: its name and steps, or what is missing there.
        private void ShowMacro(string fallbackName, bool missing)
        {
            string name = string.IsNullOrEmpty(MacroName) ? fallbackName ?? "" : MacroName;
            _macroCap.Text = _forMain ? "MACRO PRINCIPAL" : _watch ? "AQUI" : "MACRO";
            if (_watch)
            {
                _macro.Icon = Icons.Eye;
                _macro.Caption = "Só espera (nenhum macro)";
                _macro.Hint = "";
                _macro.AccessibleName = "Nenhum macro roda aqui. Escolher um macro";
                _tips.SetToolTip(_macro, "Nada roda aqui: o fluxo espera uma reação. Escolher um macro para rodar aqui");
            }
            else if (!_hasMacro)
            {
                _macro.Icon = missing ? Icons.Warning : Icons.Play;
                _macro.Caption = missing && name.Length > 0 && _kind.Contains("Biblioteca") ? "Escolher outro macro" : "Escolher o macro";
                _macro.Hint = _kind;
                _macro.AccessibleName = _macro.Caption + (_kind.Length > 0 ? " (" + _kind + ")" : "");
                _tips.SetToolTip(_macro, _kind.Length > 0 ? _kind : "Escolher o macro que roda aqui");
            }
            else
            {
                _macro.Icon = Icons.Play;
                _macro.Caption = name;
                _macro.Hint = MacroSub ?? "";
                _macro.AccessibleName = "Macro: " + name + (string.IsNullOrEmpty(MacroSub) ? "" : ", " + MacroSub) + ". Trocar";
                _tips.SetToolTip(_macro, "Trocar o macro que roda aqui");
            }
            _edit.Visible = !_watch;
            _edit.Enabled = _hasMacro;
        }

        // `path`: "Enel-Portal › Luta do boss" (the panel's heading says it;
        // the card names the last). `kind`: "macro · 12 passos", "falta escolher o macro"...
        // (`missing`: said as a warning). `say`: what happens there. `canAdd`: a
        // reaction of its own fits (12 at a time, with the globals); `addWhy` when not.
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy)
        {
            Fill(path, kind, missing, say, warn, watch, hasMacro, canAdd, addWhy, 0);
        }

        // 3.5.3: `waitMs`: its "espera ao chegar" (a "Só olhar" has none).
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy, int waitMs)
        {
            Fill(path, kind, missing, say, warn, watch, hasMacro, canAdd, addWhy, waitMs, false);
        }

        // 3.5.5: `ranOnce`: its macro runs once and waits (a "Só olhar" has none to run).
        public void Fill(string path, string kind, bool missing, string say, bool warn, bool watch, bool hasMacro, bool canAdd, string addWhy, int waitMs, bool ranOnce)
        {
            _forMain = false;
            _watch = watch;
            _hasMacro = hasMacro;
            _kind = kind ?? "";
            ShowOnce(!watch, ranOnce);
            ShowWait(!watch, waitMs, false);
            _removeShown = true;
            _watchShown = !watch;
            string last = path ?? "";
            int cut = last.LastIndexOf(" › ", StringComparison.Ordinal);
            if (cut >= 0) last = last.Substring(cut + 3);
            ShowMacro(last, missing);
            _say.Text = say;
            _say.ForeColor = warn ? T.Warning : T.TextSecondary;
            ShowAdd(canAdd, addWhy);
            Relayout();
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
            _forMain = true;
            _watch = false;
            _hasMacro = hasMacro;
            _kind = kind ?? "";
            ShowOnce(true, ranOnce);
            ShowWait(true, waitMs, true);
            _watchShown = false;
            _removeShown = false;
            ShowMacro(name, missing);
            _say.Text = say;
            _say.ForeColor = warn ? T.Warning : T.TextSecondary;
            ShowAdd(canAdd, addWhy);
            Relayout();
        }

        private void ShowAdd(bool canAdd, string addWhy)
        {
            _canAdd = canAdd;
            _addWhy = addWhy ?? "";
            _add.Caption = "Nova reação";
            _add.AccessibleName = canAdd ? (_watch ? "Nova reação para esperar aqui" : "Nova reação para este macro") : "Nova reação: " + _addWhy;
            _tips.SetToolTip(_add, canAdd ? (_watch ? "Uma reação que tira o fluxo desta espera" : "Uma reação que age enquanto este macro roda") : _addWhy);
        }

        // ---- the menus ----

        private ContextMenuStrip NewMenu()
        {
            if (_menu != null) _menu.Dispose();
            _menu = AppMenu.Create(T);
            return _menu;
        }

        private static void Raise(Action a) { if (a != null) a(); }

        // Nova reação: cut from the recording (or a round recorded first), or
        // captured in the game; when none fits here, why (and nothing else).
        internal void OpenAddMenu()
        {
            var m = NewMenu();
            if (!_canAdd) AppMenu.Add(m, _addWhy.Length > 0 ? _addWhy : "Não cabe outra reação aqui", Icons.Info, delegate { }, false).Name = "full";
            else PopulateAddMenu(m, HasRecording, delegate { Raise(AddClicked); }, delegate { Raise(AddLiveClicked); });
            AppMenu.Show(m, _add, new Point(0, _add.Height + P(4)), T);
        }

        internal static void PopulateAddMenu(ContextMenuStrip menu, bool recording, Action open, Action live)
        {
            if (recording) AppMenu.Add(menu, "Escolher na gravação", Icons.Film, open).Name = "pick";
            AppMenu.Add(menu, "Capturar no jogo", Icons.Photo, live).Name = "live";
            if (!recording) AppMenu.Add(menu, "Gravar uma rodada para escolher", Icons.Record, open).Name = "record";
        }

        // ⋯: what is done with the box itself.
        internal void OpenMoreMenu()
        {
            var m = NewMenu();
            if (PreviewClicked != null) AppMenu.Add(m, "Prévia desta etapa", Icons.Film, delegate { Raise(PreviewClicked); }, PreviewEnabled).Name = "previewstep";
            AppMenu.Add(m, _forMain ? "Gravar um macro principal novo" : "Gravar um macro novo para cá", Icons.Record, delegate { Raise(RecordClicked); }).Name = "record";
            if (_watchShown) AppMenu.Add(m, "Esperar a próxima reação", Icons.Eye, delegate { Raise(WatchClicked); }).Name = "watch";
            if (_removeShown)
            {
                AppMenu.Separator(m);
                AppMenu.Add(m, "Remover a caixa…", Icons.Trash, delegate { Raise(RemoveClicked); }, true, true).Name = "remove";
            }
            AppMenu.Show(m, _moreActions, new Point(_moreActions.Width - m.PreferredSize.Width, _moreActions.Height + P(4)), T);
        }

        // ---- layout: one column, the panel's width ----

        private int Lay(int width, bool place)
        {
            int pad = P(10), bh = P(30), y = P(4);
            int inner = Math.Max(P(120), width - pad * 2);
            // The macro, as a field.
            if (place) _macroCap.Bounds = new Rectangle(pad, y, inner, P(16));
            y += P(20);
            int ew = _watch ? 0 : P(36), mh = _macro.HeightAt(inner - ew);
            if (place)
            {
                _macro.Bounds = new Rectangle(pad, y, inner - ew, mh);
                if (!_watch) _edit.Bounds = new Rectangle(pad + inner - P(32), y + (mh - bh) / 2, P(32), bh);
            }
            y += mh + P(18);
            if (_onceShown)
            {
                // 3.5.5: how it runs (the long words in its tooltip).
                if (place)
                {
                    _onceCap.Bounds = new Rectangle(pad, y, inner, P(16));
                    _once.Bounds = new Rectangle(pad, y + P(20), Math.Min(inner, P(240)), bh);
                }
                y += P(20) + bh + P(18);
            }
            if (_waitShown)
            {
                int boxW = P(104);
                int hx = pad + boxW + P(10), hw = Math.Max(P(60), pad + inner - hx);
                // Beside the box when its words fit there in one line; else under
                // it, the whole width (3.5.3).
                bool beside = Draw.MeasureText(_waitHint.Text ?? "", _waitHint.Font, 0f).Width <= hw;
                int hh = Math.Max(P(16), Draw.MeasureWrappedHeight(_waitHint.Text ?? "", _waitHint.Font, beside ? hw : inner) + P(2));
                if (place)
                {
                    _waitCap.Bounds = new Rectangle(pad, y, inner, P(16));
                    _wait.Bounds = new Rectangle(pad, y + P(20), boxW, bh);
                    _waitHint.Bounds = beside ? new Rectangle(hx, y + P(20) + Math.Max(0, (bh - hh) / 2), hw, hh)
                                              : new Rectangle(pad, y + P(20) + bh + P(6), inner, hh);
                }
                y += P(20) + (beside ? Math.Max(bh, hh) : bh + P(6) + hh) + P(18);
            }
            int sayH = Math.Max(P(18), Draw.MeasureWrappedHeight(_say.Text ?? "", _say.Font, inner) + P(2));
            if (place) _say.Bounds = new Rectangle(pad, y, inner, sayH);
            y += sayH + P(14);
            if (_globals.Count > 0)
            {
                // 3.5.9: "Também olha" and the reactions of the whole flow under
                // it, as they fit; a name too long for a line wraps (never cut).
                if (place) _globCap.Bounds = new Rectangle(pad, y, inner, P(16));
                y += P(22);
                int rowH = P(26), lineH = rowH, tw = P(40), avail = Math.Max(P(60), inner - tw - P(6));
                int gx = pad;
                foreach (var g in _globals)
                {
                    int nw = Draw.MeasureText(g.Name.Text ?? "", g.Name.Font, 0f).Width + P(6);
                    int nh = rowH;
                    if (nw > avail) { nw = avail; nh = Math.Max(rowH, Draw.MeasureWrappedHeight(g.Name.Text ?? "", g.Name.Font, avail) + P(4)); }
                    int iw = tw + P(6) + nw;
                    if (gx > pad && gx + iw > pad + inner) { gx = pad; y += lineH + P(4); lineH = rowH; }
                    if (place)
                    {
                        g.Name.Wrap = nh > rowH;
                        g.Toggle.Bounds = new Rectangle(gx, y + (Math.Min(nh, rowH) - P(22)) / 2, tw, P(22));
                        g.Name.Bounds = new Rectangle(gx + tw + P(6), y, nw, nh);
                    }
                    lineH = Math.Max(lineH, nh);
                    gx += iw + P(14);
                }
                y += lineH + P(16);
            }
            // Its foot: a new reaction here, and the rest under ⋯.
            if (place)
            {
                _add.Bounds = new Rectangle(pad, y, Math.Max(P(140), _add.NaturalWidth), bh);
                _moreActions.Bounds = new Rectangle(pad + inner - P(32), y, P(32), bh);
            }
            return y + bh + P(8);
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
    }
}
