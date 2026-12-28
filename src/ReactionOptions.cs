using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: what "Recuperar se travar" still needs, step by step, before the
    // run accepts it (Flow.RecoveryBranchProblem has the last word).
    internal sealed class RecoveryNeeds
    {
        public bool Fits;                  // it only looks, and waits for the next screen
        public readonly List<string> Ways = new List<string>();     // the screens closed on the way back
        public readonly List<string> Starts = new List<string>();   // the ones that tell it is back
        public bool SameScreen;            // the start's picture is the stuck one's
        public string Lacks = "";

        internal static RecoveryNeeds Of(Reaction r, Func<Reaction, string> nameOf)
        {
            var n = new RecoveryNeeds();
            var wait = r.Then == "switch" && r.Next != null && r.Next.IsWatch ? r.Next : null;
            n.Fits = r.Act == "none" && r.ActDelayMs == 0 && r.Where != "all" && !r.Everywhere && wait != null;
            if (!n.Fits) { n.Lacks = "ela precisa só olhar e esperar a próxima tela"; return n; }
            string wrong = "";
            bool stuck = false;
            var pending = new List<FlowNode> { wait };
            for (int i = 0; i < pending.Count && i < Flow.MaxNodes; i++)
            {
                bool leaves = false;
                foreach (var x in pending[i].Reactions)
                {
                    if (x == null || FlowWords.IsOff(x)) continue;
                    if (wrong.Length == 0 && Flow.RecoveryRule(x) != null) wrong = nameOf(x);
                    if (FlowScope.Leaves(x)) leaves = true;
                    if (x.Then != "back") n.Ways.Add(nameOf(x));
                    else if (string.IsNullOrEmpty(x.BackTo))
                    {
                        n.Starts.Add(nameOf(x));
                        foreach (var a in r.Images) foreach (var b in x.Images) if (Flow.SameCut(a, b)) n.SameScreen = true;
                    }
                    if (x.Then == "switch" && x.Next != null && x.Next.IsWatch) pending.Add(x.Next);
                }
                if (!leaves) stuck = true;
            }
            n.Lacks = !r.HasImage ? "falta a foto da tela em que ele trava" : wrong.Length > 0 ? wrong + " não serve para a recuperação"
                    : n.Starts.Count == 0 ? "falta mostrar a tela do começo" : n.SameScreen ? "a tela do começo é igual à tela presa"
                    : stuck ? "uma das esperas não tem saída" : "";
            if (n.Lacks.Length > 0) return n;
            var trial = FlowsPage.Clone(r);
            trial.Off = false;
            string problem = Flow.RecoveryBranchProblem(trial);
            if (problem != null) n.Lacks = char.ToLower(problem[0]) + problem.Substring(1).TrimEnd('.');
            return n;
        }
    }

    // 3.6: Mais opções of a reaction, in its panel: what is seldom changed. A
    // draft, kept until Aplicar; and its second page, Recuperar se travar,
    // whose steps are screens shown one by one.
    internal sealed class ReactionOptions : ThemedControl
    {
        private readonly ScrollHost _body = new ScrollHost();
        private readonly Foot _foot = new Foot();
        // Mais opções.
        private readonly TextField _name = new TextField { MaxLength = 60 };
        private readonly Stepper _delay = new Stepper { Minimum = 0, Maximum = Flow.MaxWaitMs, Increment = 500, Divisor = 1000, Decimals = 1, Suffix = " s" };
        private readonly ToggleSwitch _any = new ToggleSwitch(), _on = new ToggleSwitch();
        private readonly SettingLine _nameLine, _delayLine, _anyLine, _onLine;
        private readonly TextLabel _whereCap = new TextLabel { Text = "Onde procurar", Font = Fonts.Control };
        private readonly Segmented _where = new Segmented { Fill = true, ArrowsMove = true };
        private readonly TextLabel _whereHint = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly NoteBox _note = new NoteBox { Icon = Icons.Info };
        private readonly MoreRow _recover = new MoreRow { Caption = "Recuperar se travar", Sub = "Tenta voltar ao começo sozinho." };
        // Recuperar se travar.
        private readonly TextLabel _what = new TextLabel { Font = Fonts.Body, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly NoteBox _unfit = new NoteBox { Icon = Icons.Info };
        private readonly IconButton _suit = new IconButton { Caption = "Mudar para só olhar e esperar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly StepRow _stuck = new StepRow("A tela em que ele trava", null);
        private readonly StepRow _ways = new StepRow("O que fechar no caminho", "Mostrar");
        private readonly StepRow _start = new StepRow("A tela do começo", "Mostrar");
        private readonly Divider _line = new Divider();
        private readonly Stepper _after = new Stepper { Minimum = 1, Maximum = 120, Increment = 1, Suffix = " min" };
        private readonly Stepper _limit = new Stepper { Minimum = 1, Maximum = 30, Increment = 1, Suffix = " min" };
        private readonly Stepper _most = new Stepper { Minimum = 1, Maximum = 5, Increment = 1, Suffix = " vezes" };
        private readonly SettingLine _afterLine, _limitLine, _mostLine;

        private readonly Func<Reaction, string> _nameOf;
        private Reaction _before, _r;          // as saved, and the draft
        private ReactionPlace _at;
        private int _mostBefore = 2;
        private bool _syncing, _recovery, _desktop = true, _taken, _teaching;
        private int _minutesBefore, _limitBefore;
        private string _said = "";

        // The draft to save, and the flow's limit of recoveries (0: as it was).
        public event Action<Reaction, int> Accepted;
        public event Action<string> Told;
        public event Action Changed, PageChanged;                  // the draft; the page on show
        public event Action SuitClicked, WayClicked, StartClicked, OffClicked;

        public ReactionOptions(Reaction saved, ReactionPlace at, int most, bool desktop, Func<Reaction, string> nameOf, Func<string, MapRow> pictureOf)
        {
            _nameOf = nameOf ?? (x => x.Name);
            _desktop = desktop;
            _nameLine = new SettingLine(_name, 176, 32, "Nome", "");
            _delayLine = new SettingLine(_delay, 104, 30, "Espera antes de agir", "Conta depois de reconhecer.");
            _anyLine = new SettingLine(_any, 40, 20, "Vale em qualquer etapa", "Vai para o alto do mapa.");
            _onLine = new SettingLine(_on, 40, 20, "Ligada", "Desligada, fica no mapa sem agir.");
            _afterLine = new SettingLine(_after, 104, 30, "Tentar depois de", "Sem nenhuma reação nova.");
            _limitLine = new SettingLine(_limit, 104, 30, "Cada tentativa dura até", "");
            _mostLine = new SettingLine(_most, 104, 30, "Tentar no máximo", "Por rodada, somando todas as etapas.");
            _where.SetItems("Perto do recorte", "Na tela toda");
            _where.AccessibleName = "Onde procurar";
            _stuck.PictureOf = delegate { return pictureOf == null ? null : pictureOf(_before.Id); };
            foreach (var c in Page1) _body.Content.Controls.Add(c);
            foreach (var c in Page2) _body.Content.Controls.Add(c);
            Controls.Add(_body);
            Controls.Add(_foot);
            int tab = 0;
            foreach (var c in Page1) c.TabIndex = tab++;
            foreach (var c in Page2) c.TabIndex = tab++;
            Action<string> tell = delegate(string s) { if (Told != null) Told(s); };
            foreach (var l in new[] { _nameLine, _delayLine, _anyLine, _onLine, _afterLine, _limitLine, _mostLine }) l.Told += tell;
            _name.TextChanged += delegate { if (!_syncing) { _r.Name = Flow.Clean(_name.Text, 60); Touched(); } };
            _name.Accepted += delegate { if (HasChanges) Apply(); };
            _delay.ValueChanged += delegate { if (!_syncing) { _r.ActDelayMs = Flow.ClampWait(_delay.Value); Touched(); } };
            _where.SelectedIndexChanged += delegate { if (!_syncing) { _r.Where = _where.SelectedIndex == 1 ? "all" : "near"; Touched(); } };
            _where.OffClicked += delegate { tell("Na recuperação ele procura só perto do recorte."); };
            _any.CheckedChanged += delegate { if (!_syncing) { _r.Everywhere = _any.Checked; Touched(); } };
            _on.CheckedChanged += delegate { if (!_syncing) { _r.Off = !_on.Checked; Touched(); } };
            _recover.Click += delegate
            {
                if (_r.Everywhere) tell("Recuperar se travar vale para uma etapa. Desligue \"Vale em qualquer etapa\" antes.");
                else if (_at.Recovery) tell("Ela já faz parte de uma recuperação.");
                else if (!_desktop && _before.StallAfterMinutes == 0) tell("Recuperar se travar só funciona com o jogo em Tela do PC.");
                else Recovery = true;
            };
            _after.ValueChanged += delegate { if (!_syncing) { if (_before.StallAfterMinutes > 0) _r.StallAfterMinutes = _after.Value; Touched(); } };
            _limit.ValueChanged += delegate { if (!_syncing) { if (_before.StallAfterMinutes > 0) _r.RecoveryMaxMinutes = _limit.Value; Touched(); } };
            _most.ValueChanged += delegate { SayMost(); if (!_syncing) Touched(); };
            _suit.Click += delegate { Raise(SuitClicked); };
            _ways.Button.Click += delegate { Raise(WayClicked); };
            _start.Button.Click += delegate { Raise(StartClicked); };
            _foot.Cancel.Click += delegate { if (_recovery && OnNow && !HasChanges) Raise(OffClicked); else Discard(); };
            _foot.Apply.Click += delegate { if (_recovery) ApplyRecovery(); else Apply(); };
            Reset(saved, at, most);
        }

        private Control[] Page1 { get { return new Control[] { _nameLine, _delayLine, _whereCap, _where, _whereHint, _anyLine, _note, _onLine, _recover }; } }
        private Control[] Page2 { get { return new Control[] { _what, _unfit, _suit, _stuck, _ways, _start, _line, _afterLine, _limitLine, _mostLine }; } }

        private static void Raise(Action a) { if (a != null) a(); }
        private int P(int v) { return LogicalToDeviceUnits(v); }

        // ---- the draft ----

        public Reaction Working { get { return _r; } }
        public string ReactionId { get { return _before.Id; } }
        public Reaction Before { get { return _before; } }
        internal int OriginalMax { get { return _mostBefore; } }

        // Its second page.
        public bool Recovery
        {
            get { return _recovery; }
            set
            {
                if (_recovery == value) return;
                _recovery = value;
                _body.Offset = 0;
                Sync();
                Raise(PageChanged);
            }
        }

        private bool OnNow { get { return _before.StallAfterMinutes > 0 && !_before.Off; } }
        internal bool PendingRecovery { get { return _teaching || RecoveryChanged; } }
        internal bool NeedsActivation { get { return PendingRecovery && !OnNow; } }

        public bool HasChanges
        {
            get
            {
                return (_r.Name ?? "") != (_before.Name ?? "") || _r.ActDelayMs != _before.ActDelayMs || _r.Where != _before.Where || _r.Everywhere != _before.Everywhere ||
                       _r.Off != _before.Off || PendingRecovery;
            }
        }

        private bool RecoveryChanged
        {
            get { return _after.Value != _minutesBefore || _limit.Value != _limitBefore || _most.Value != _mostBefore; }
        }

        // Reloading a recording must not rebase a draft onto a different disk
        // version. Apply compares the entire original branch before writing.
        public void Reset(Reaction saved, ReactionPlace at, int most)
        {
            _at = at;
            if (_before != null && !_taken && HasChanges) { Sync(); return; }
            bool justDisabled = _before != null && OnNow && saved.StallAfterMinutes < 0;
            _taken = false;
            _teaching = false;
            _before = FlowsPage.Clone(saved);
            _r = FlowsPage.Clone(_before);
            _syncing = true;
            try
            {
                _name.Text = _r.Name ?? "";
                _minutesBefore = justDisabled ? _after.Value : saved.StallAfterMinutes > 0 ? saved.StallAfterMinutes : 10;
                _limitBefore = Math.Max(1, Math.Min(30, _before.RecoveryMaxMinutes));
                _mostBefore = Math.Max(1, Math.Min(5, most));
                _after.Value = _minutesBefore;
                _limit.Value = _limitBefore;
                _most.Value = _mostBefore;
            }
            finally { _syncing = false; }
            if (OnNow) { _r.StallAfterMinutes = _after.Value; _r.RecoveryMaxMinutes = _limit.Value; }
            Sync();
        }

        // Nothing taught here is a normal reaction, even temporarily.
        internal void PrepareRecovery()
        {
            var node = _r.Next ?? new FlowNode();
            node.Kind = "watch";
            node.Macro = "";
            node.ArriveMs = 0;
            node.Once = false;
            FlowsPage.WatchOnly(node);
            _r.Act = "none";
            _r.ActDelayMs = 0;
            _r.Where = "near";
            _r.Then = "switch";
            _r.BackTo = "";
            _r.Next = node;
            _teaching = true;
            Touched();
        }

        internal void AddScreen(Reaction screen)
        {
            _r.Next.Reactions.Add(screen);
            _teaching = true;
            Touched();
        }

        public void Discard()
        {
            _taken = true;   // nothing of the draft stays
            Reset(_before, _at, _mostBefore);
            Raise(Changed);
        }

        // Fields being typed in, taken in.
        public void CommitEdits()
        {
            _r.Name = Flow.Clean(_name.Text, 60);
            foreach (var s in new[] { _delay, _after, _limit, _most }) s.CommitEdit();
        }

        public void Apply()
        {
            CommitEdits();
            if (PendingRecovery)
            {
                Recovery = true;
                // Only the explicit Ligar button can turn an ordinary reaction into a recovery.
                if (OnNow) ApplyRecovery();
                return;
            }
            var made = FlowsPage.Clone(_r);
            made.Id = _before.Id;
            Settle(made, _before);
            Send(made, 0);
        }

        private void ApplyRecovery()
        {
            CommitEdits();
            var needs = RecoveryNeeds.Of(_r, _nameOf);
            if (needs.Lacks.Length > 0) { if (Told != null) Told(char.ToUpper(needs.Lacks[0]) + needs.Lacks.Substring(1) + "."); return; }
            if (OnNow && !HasChanges) return;
            var made = FlowsPage.Clone(_r);
            made.Id = _before.Id;
            Settle(made, _before);
            made.StallAfterMinutes = _after.Value;
            made.RecoveryMaxMinutes = _limit.Value;
            made.Off = false;
            Send(made, _most.Value != _mostBefore ? _most.Value : 0);
        }

        private void Send(Reaction made, int most)
        {
            string warn;
            made.Sanitize(out warn);
            _taken = true;   // saved: what is read again is the draft itself
            try { if (Accepted != null) Accepted(made, most); }
            finally { _taken = false; }
        }

        // What it can do after changes with where it lives: one of any stage
        // goes back only to the first, and never starts a macro over; one that
        // was of any stage and stays in the first starts it over instead of
        // going back to it. What changed, in words.
        internal static string Settle(Reaction r, Reaction before)
        {
            if (r.Everywhere == before.Everywhere) return "";
            if (r.Everywhere)
            {
                if (r.Then == "restart") { r.Then = "continue"; return "Depois passa a ser Fica: vale em várias etapas, não há um macro só para recomeçar."; }
                if (r.Then == "back" && !string.IsNullOrEmpty(r.BackTo)) { r.BackTo = ""; return "Passa a voltar para a etapa 1, que é a única volta possível de qualquer etapa."; }
                return "";
            }
            if (r.Then != "back") return "Passa a valer só na etapa 1.";
            r.Then = "restart";
            r.BackTo = "";
            return "Passa a valer só na etapa 1. Voltar para ela mesma vira Fica: o macro volta ao primeiro passo.";
        }

        // ---- what is on show ----

        private void Touched()
        {
            Sync();
            Raise(Changed);
        }

        private void SayMost() { _most.Suffix = _most.Value == 1 ? " vez" : " vezes"; }

        private void Sync()
        {
            if (_r == null) return;
            bool rescue = _at.Recovery || _before.StallAfterMinutes != 0 || PendingRecovery;
            _syncing = true;
            try
            {
                _delay.Value = _r.ActDelayMs;
                _where.SelectedIndex = _r.Where == "all" ? 1 : 0;
                _any.Checked = _r.Everywhere;
                _on.Checked = !_r.Off;
                SayMost();
            }
            finally { _syncing = false; }
            _delayLine.Locked = rescue && _r.ActDelayMs == 0 ? "Na recuperação ela age na hora, sem espera." : "";
            _where.Off.Clear();
            if (rescue && _r.Where != "all") _where.Off.Add(1);
            _where.Invalidate();
            _anyLine.Locked = rescue && !_r.Everywhere ? "Uma reação de recuperação vale só na etapa dela." : "";
            _onLine.Locked = _before.StallAfterMinutes != 0 || PendingRecovery ? "Configure em Recuperar se travar." : "";
            _whereHint.Text = _r.Where == "all" ? "O clique continua no ponto gravado: ele não vai atrás da foto." : "Se ela muda de lugar no jogo, use a tela toda.";
            _note.Text = Settle(FlowsPage.Clone(_r), _before);
            _recover.State = _r.Everywhere ? "Só numa etapa" : PendingRecovery ? "Rascunho" : OnNow ? "Após " + _before.StallAfterMinutes + " min" : "Desligado";
            // The second page.
            var needs = RecoveryNeeds.Of(_r, _nameOf);
            _what.Text = "Se nada novo aparecer por um tempo e a tela for esta, ele tenta voltar ao começo sozinho. Só com o jogo em Tela do PC.";
            _unfit.Text = !_desktop ? "Este fluxo joga num emulador: aqui a recuperação não funciona." : needs.Fits ? "" : "Para isso, a reação precisa só olhar e esperar a próxima tela. Hoje ela faz outra coisa.";
            _stuck.Set(_before.HasImage, _before.HasImage ? _nameOf(_before) : "Falta a foto dela.", "");
            _ways.Set(true, needs.Ways.Count > 0 ? Join(needs.Ways) : "Nenhuma. Se o jogo volta sozinho ao começo, não precisa.", needs.Ways.Count > 0 ? "Outra" : "Mostrar");
            _start.Set(needs.Starts.Count > 0 && !needs.SameScreen,
                       needs.Starts.Count == 0 ? "Falta mostrar. Sem ela, o fluxo não sabe que voltou." : needs.SameScreen ? Join(needs.Starts) + " é igual à tela em que ele trava." : Join(needs.Starts) + ". O fluxo recomeça, sem clicar.",
                       needs.Starts.Count == 0 ? "Mostrar" : "");
            _start.Button.Role = ButtonRole.Accent;
            _said = needs.Fits && needs.Lacks.Length > 0 ? (OnNow ? "Ligada, mas " + needs.Lacks : char.ToUpper(needs.Lacks[0]) + needs.Lacks.Substring(1)) + "." : "";
            bool ready = needs.Lacks.Length == 0 && _desktop;
            if (_recovery) _foot.Set(_said, false, HasChanges ? "Cancelar" : OnNow ? "Desligar" : "", needs.Fits && _desktop ? (OnNow ? "Aplicar" : "Ligar") : "", ready && (!OnNow || HasChanges));
            else _foot.Set(HasChanges ? "Ainda não salvo" : "", true, HasChanges ? "Cancelar" : "", NeedsActivation ? "Revisar" : HasChanges ? "Aplicar" : "", true);
            _fits = needs.Fits && _desktop;
            Lay();
        }
        private bool _fits;

        private static string Join(List<string> names)
        {
            if (names.Count == 1) return names[0];
            return string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " e " + names[names.Count - 1];
        }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int pad = P(16), foot = _foot.HeightAt(Width);
            _foot.Visible = foot > 0;
            _foot.Bounds = new Rectangle(0, Height - foot, Width, foot);
            _body.Bounds = new Rectangle(0, 0, Width, Math.Max(P(40), Height - foot));
            int w = Math.Max(P(160), Width - pad * 2), y = 0, gap = P(12);
            foreach (var c in Page1) c.Visible = !_recovery;
            foreach (var c in Page2) c.Visible = _recovery;
            if (!_recovery)
            {
                Action<SettingLine> row = delegate(SettingLine l) { int h = l.HeightAt(w); l.Bounds = new Rectangle(pad, y, w, h); y += h + gap; };
                row(_nameLine);
                row(_delayLine);
                _whereCap.Bounds = new Rectangle(pad, y, w, P(18));
                _where.Bounds = new Rectangle(pad, y + P(24), w, P(34));
                int hint = Draw.MeasureWrappedHeight(_whereHint.Text, _whereHint.Font, w) + P(2);
                _whereHint.Bounds = new Rectangle(pad, y + P(64), w, hint);
                y += P(64) + hint + gap;
                row(_anyLine);
                _note.Visible = _note.Text.Length > 0;
                if (_note.Visible) { int h = _note.HeightFor(w); _note.Bounds = new Rectangle(pad, y, w, h); y += h + gap; }
                row(_onLine);
                int o = P(MoreRow.Outset);
                _recover.Bounds = new Rectangle(pad - o, y - P(3), w + o * 2, _recover.HeightNow);
                y += _recover.HeightNow + P(10);
            }
            else
            {
                int h = Draw.MeasureWrappedHeight(_what.Text, _what.Font, w) + P(2);
                _what.Bounds = new Rectangle(pad, y, w, h);
                y += h + gap;
                _unfit.Visible = _unfit.Text.Length > 0;
                _suit.Visible = !_fits && _desktop;
                if (_unfit.Visible) { h = _unfit.HeightFor(w); _unfit.Bounds = new Rectangle(pad, y, w, h); y += h + gap; }
                if (_suit.Visible) { _suit.Bounds = new Rectangle(pad, y, w, P(34)); y += P(34) + gap; }
                foreach (var s in new[] { _stuck, _ways, _start })
                {
                    s.Visible = _fits;
                    if (!_fits) continue;
                    h = s.HeightAt(w);
                    s.Bounds = new Rectangle(pad, y, w, h);
                    y += h + P(11);
                }
                _line.Visible = _fits;
                if (_fits) { _line.Bounds = new Rectangle(pad, y + P(1), w, 1); y += P(14); }
                foreach (var l in new[] { _afterLine, _limitLine, _mostLine })
                {
                    l.Visible = _fits;
                    if (!_fits) continue;
                    h = l.HeightAt(w);
                    l.Bounds = new Rectangle(pad, y, w, h);
                    y += h + P(9);
                }
            }
            _body.ContentHeight = y;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_r != null) Lay(); }
        protected override void OnPaint(PaintEventArgs e) { Prep(e); }

        // ---- for the tests ----
        internal TextField NameField { get { return _name; } }
        internal Stepper WaitControl { get { return _delay; } }
        internal Segmented WhereControl { get { return _where; } }
        internal ToggleSwitch AnywhereControl { get { return _any; } }
        internal ToggleSwitch OnControl { get { return _on; } }
        internal MoreRow RecoverRow { get { return _recover; } }
        internal Stepper MinutesControl { get { return _after; } }
        internal Stepper LimitControl { get { return _limit; } }
        internal Stepper TimesControl { get { return _most; } }
        internal string NoteText { get { return _note.Text; } }
        internal string LacksText { get { return _said; } }
        internal string StartText { get { return _start.Words; } }
        internal IconButton ApplyButton { get { return _foot.Apply; } }
        internal IconButton CancelButton { get { return _foot.Cancel; } }
        internal IconButton StartButton { get { return _start.Button; } }
        internal IconButton WayButton { get { return _ways.Button; } }
        internal IconButton SuitButton { get { return _suit; } }

        // What waits to be saved, and the two ways out of it, always at hand.
        private sealed class Foot : ThemedControl
        {
            public readonly IconButton Cancel = new IconButton { Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 10, Middle = true };
            public readonly IconButton Apply = new IconButton { Role = ButtonRole.Accent, CaptionFont = Fonts.SmallBold, Inset = 14, Middle = true };
            private string _text = "";
            private bool _pencil;

            public Foot() { TabStop = false; Controls.Add(Cancel); Controls.Add(Apply); }

            private int S(int v) { return LogicalToDeviceUnits(v); }

            // A button without words is not there; with none of it, no foot.
            public void Set(string text, bool pencil, string cancel, string apply, bool ready)
            {
                _text = text;
                _pencil = pencil;
                AccessibleName = text;
                Cancel.Caption = cancel;
                Apply.Caption = apply;
                Cancel.Visible = cancel.Length > 0;
                Apply.Visible = apply.Length > 0;
                Apply.Enabled = ready;
                _cancel = cancel.Length > 0;
                _apply = apply.Length > 0;
                Lay();
                Invalidate();
            }
            private bool _cancel, _apply;   // Visible answers for the panel too

            private int ButtonsWidth { get { return (_cancel ? Cancel.NaturalWidth + S(8) : 0) + (_apply ? Apply.NaturalWidth : 0); } }
            private int Room(int width) { return Math.Max(S(60), width - S(32) - ButtonsWidth - S(10) - (_pencil ? S(21) : 0)); }

            public int HeightAt(int width)
            {
                if (!_cancel && !_apply && _text.Length == 0) return 0;
                return S(12) + Math.Max(S(30), _text.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_text, _pencil ? Fonts.SmallBold : Fonts.Small, Room(width)) + S(2)) + S(12);
            }

            private void Lay()
            {
                int x = Width - S(16), y = (Height - S(30)) / 2;
                if (_apply) { int w = Apply.NaturalWidth; x -= w; Apply.Bounds = new Rectangle(x, y, w, S(30)); x -= S(8); }
                if (_cancel) { int w = Cancel.NaturalWidth; x -= w; Cancel.Bounds = new Rectangle(x, y, w, S(30)); }
            }
            protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                using (var pen = new Pen(T.Divider)) g.DrawLine(pen, 0, 0, Width, 0);
                int x = S(16);
                if (_pencil && _text.Length > 0) { Icons.Paint(g, Icons.Pencil, new Rectangle(x, (Height - S(14)) / 2, S(14), S(14)), T.WarningInk); x += S(21); }
                Draw.Text(g, _text, _pencil ? Fonts.SmallBold : Fonts.Small, T.WarningInk, new Rectangle(x, 0, Room(Width), Height), ContentAlignment.MiddleLeft, 0f, true);
            }
        }

        // One of the screens a recovery needs: whether it is there, which one,
        // and the way to show it.
        private sealed class StepRow : ThemedControl
        {
            public readonly IconButton Button = new IconButton { Icon = Icons.Plus, Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 10, Middle = true };
            public Func<MapRow> PictureOf;
            private readonly string _title;
            private string _words = "";
            private bool _done, _button;

            public StepRow(string title, string button)
            {
                _title = title;
                TabStop = false;
                Button.Caption = button ?? "";
                Controls.Add(Button);
            }

            public string Words { get { return _words; } }

            public void Set(bool done, string words, string button)
            {
                _done = done;
                _words = words;
                _button = button.Length > 0;
                Button.Caption = button;
                Button.Visible = _button;
                Button.AccessibleName = button + ": " + _title.ToLower();
                AccessibleName = _title + (done ? "" : ", falta") + ": " + words;
                Lay();
                Invalidate();
            }

            private int S(int v) { return LogicalToDeviceUnits(v); }
            private int Side { get { return _button ? Button.NaturalWidth + S(10) : PictureOf != null ? S(72) + S(10) : 0; } }
            private int Room(int width) { return Math.Max(S(60), width - S(30) - Side); }

            public int HeightAt(int width)
            {
                return Math.Max(S(38), Draw.MeasureWrappedHeight(_title, Fonts.Control, Room(width)) + Draw.MeasureWrappedHeight(_words, Fonts.Small, Room(width)) + S(3));
            }

            private void Lay()
            {
                int w = Button.NaturalWidth;
                Button.Bounds = new Rectangle(Width - w, S(2), w, S(30));
            }
            protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var dot = new Rectangle(0, 0, S(20), S(20));
                var c = _done ? T.Success : T.Warning;
                using (var b = new SolidBrush(Theme.Blend(T.Surface, c, 0.2))) g.FillEllipse(b, dot);
                Icons.Paint(g, _done ? Icons.Check : Icons.Info, Rectangle.Inflate(dot, -S(4), -S(4)), _done ? T.SuccessInk : T.WarningInk);
                int room = Room(Width), h = Draw.MeasureWrappedHeight(_title, Fonts.Control, room) + S(1);
                Draw.Text(g, _title, Fonts.Control, _done ? T.Text : T.WarningInk, new Rectangle(S(30), 0, room, h), ContentAlignment.TopLeft, 0f, true);
                Draw.Text(g, _words, Fonts.Small, T.TextSecondary, new Rectangle(S(30), h + S(1), room, Math.Max(S(16), Height - h - S(1))), ContentAlignment.TopLeft, 0f, true);
                if (PictureOf == null) return;
                float k = S(100) / 100f;
                var box = new Rectangle(Width - S(72), 0, S(72), S(38));
                var row = PictureOf();
                if (row == null || (row.Thumb == null && row.Frame == null)) ReactionPhoto.PaintMissing(g, T, box, S(6), k, Fonts.Control);
                else ReactionPhoto.Paint(g, T, box, S(6), k, row.Frame, row.Thumb, row.Cut, null, row.Aspect, true, false);
            }
        }
    }
}
