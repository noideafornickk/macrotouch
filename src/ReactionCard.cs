using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5: where a reaction lives, for its card, its window and the map: the
    // macro that runs there, whether it is looked for in the whole flow, the
    // way from the main to it, where it may go back to, and what it passes to.
    internal sealed class ReactionPlace
    {
        public string Here = "";            // the main's name, or that of the macro of its node ("" none)
        public bool HereWatch;              // 3.5: it lives in a "Só olhar" (nothing runs there)
        public bool Global;                 // looked for in the whole flow
        public string Path = "";            // "Enel-Portal › Luta do boss": in a branch; "" in the main
        public int Number = 1, Count = 1;   // its place in its own list (the globals', the main's, a node's)
        // Where a "back" may go, the main first: (node id, "" the main; name).
        public List<KeyValuePair<string, string>> Backs = new List<KeyValuePair<string, string>>();
        public string NextName = "";        // the macro it passes to ("" none chosen)
        public bool NextWatch;              // it passes to "Só olhar"
        public bool NextMissing;            // the macro it passes to is not in the library
        public bool NextOnce;               // 3.5.15 (D1): the box it passes to runs once, then waits
        public int NextReactions = -1;      // -1: caller has not inspected the branch
        public string RecoveryProblem;
        public int Step;                    // 3.5.6: its number in the line of steps (0: not a step)

        // What a card says of a place it is not told about: the main's, 3.4's.
        public static ReactionPlace InMain(string mainName, int number, int count)
        {
            return new ReactionPlace { Here = mainName ?? "", Number = number, Count = count };
        }

        public string BackName(string id)
        {
            foreach (var b in Backs) if (b.Key == (id ?? "")) return b.Value;
            return "";
        }
    }

    // 3.3: the chosen reaction on the Fluxos page. 3.5.15: in the details
    // panel, in one column, as the panel reads: its state; the picture it
    // waits for (where it was cut), how to change it and how alike the screen
    // must be; what it does; what comes after, and all of that in a sentence;
    // Avançado and the rest (⋯) at its foot. Its name, its place and its order
    // are the panel's heading (the card said them again, and its arrows were
    // the heading's twins).
    internal sealed class ReactionCard : Card
    {
        private readonly StateChip _state = new StateChip();
        private readonly TextLabel _whenCap = new TextLabel { Text = "QUANDO APARECER", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly PreviewBox _preview = new PreviewBox();
        private string _previewFor;   // 3.5.2: the reaction whose picture is shown
        private readonly IconButton _image = new IconButton { Icon = Icons.Image, Caption = "Trocar a imagem", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, MenuArrow = true };
        private readonly IconButton _score = new IconButton { Caption = "Precisão", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, MenuArrow = true };
        private readonly TextLabel _actCap = new TextLabel { Text = "FAZER", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly Segmented _act = new Segmented { ItemPadding = 9, Fill = true };
        // 3.5.15: with Rodar macro, the macro itself: its name and steps (a
        // click opens the list to choose another), its steps edited beside it.
        private readonly FieldButton _actMacro = new FieldButton { Icon = Icons.Play, MenuArrow = true };
        private readonly IconButton _editMacro = new IconButton { Icon = Icons.Pencil, Role = ButtonRole.Ghost, AccessibleName = "Editar os passos do macro" };
        private readonly TextLabel _thenCap = new TextLabel { Text = "DEPOIS", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        // 3.5: a box: with the macro's name and the ways on and back, the
        // three buttons of before did not fit the four or five choices.
        private readonly Dropdown _then = new Dropdown();
        private List<KeyValuePair<string, string>> _thenOptions = new List<KeyValuePair<string, string>>();
        private readonly TextLabel _say = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly PictureBox2 _badPic = new PictureBox2 { EmptyText = "" };
        private readonly IconButton _advanced = new IconButton { Icon = Icons.Sliders, Caption = "Avançado", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _moreActions = new IconButton { Icon = Icons.More, Role = ButtonRole.Neutral, AccessibleName = "Mais ações da reação" };
        internal const string LineEndCaption = "Pôr no fim da linha…";
        private ContextMenuStrip _menu;

        private bool _syncing, _macroShown, _hasRecording;
        private Reaction _r;
        private ReactionPlace _at;          // 3.5.6: where it lives (the Depois' words are made again to fit)
        private string _actMacroName = "";  // 3.5.6: the macro "Rodar" names ("" none)
        private Bitmap _badBmp;
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300 };

        public event Action PickClicked, LiveClicked, MoreClicked, AdvancedClicked, RemoveClicked;
        public event Action LineEndClicked;   // 3.5.5
        public event Action PreviewClicked;
        public bool PreviewEnabled = true;
        public event Action EditMacroClicked, RecordMacroClicked;
        public event Action<string> ActChosen, ThenChosen;
        public event Action<int> MinScoreChosen;   // 3.5.15: Precisão, from its menu

        // 3.5.15: what the page knows of the macro it runs ("13 passos").
        public string ActMacroSub = "";

        public ReactionCard()
        {
            ShowBorder = false;   // one surface with the panel (it was a card in a card)
            foreach (Control c in new Control[] { _state, _whenCap, _preview, _image, _score, _actCap, _act, _actMacro, _editMacro, _thenCap, _then, _say, _badPic, _advanced, _moreActions })
                Controls.Add(c);
            _act.AccessibleName = "O que fazer quando a imagem aparecer";
            _then.AccessibleName = "Para onde o fluxo vai depois da reação";
            _image.AccessibleName = "Trocar a imagem da reação";
            int tab = 0;
            foreach (Control c in new Control[] { _image, _score, _act, _actMacro, _editMacro, _then, _advanced, _moreActions })
                c.TabIndex = tab++;
            _act.SetItems("Clicar", "Rodar macro", "Só olhar");
            _tips.SetToolTip(_act, "Clicar: nos pontos marcados na imagem. Rodar macro: um macro da Biblioteca. Só olhar: não faz nada (o Depois ainda vale).");
            _tips.SetToolTip(_image, "Escolher outra tela na gravação, capturar no jogo, ou somar mais uma imagem (qualquer uma faz a reação agir).");
            _tips.SetToolTip(_editMacro, "Editar os passos deste macro");
            _tips.SetToolTip(_advanced, "Nome, onde procurar, espera antes de agir e recuperação");
            _tips.SetToolTip(_moreActions, "Pôr no fim da linha, gravar um macro novo, remover");
            _image.Click += delegate { OpenImageMenu(); };
            _score.Click += delegate { OpenScoreMenu(); };
            _moreActions.Click += delegate { OpenMoreMenu(); };
            _preview.Click += delegate
            {
                if (_r == null) return;
                if (!_r.HasImage) OpenImageMenu();
                else if (_r.Images.Count > 1) _preview.ShowNext();
            };
            _advanced.Click += delegate { if (AdvancedClicked != null) AdvancedClicked(); };
            _actMacro.Click += delegate { if (ActChosen != null) ActChosen("macro"); };   // the list of macros again
            _editMacro.Click += delegate { if (EditMacroClicked != null) EditMacroClicked(); };
            _act.SelectedIndexChanged += delegate { if (!_syncing && ActChosen != null) ActChosen(_act.SelectedIndex == 1 ? "macro" : _act.SelectedIndex == 2 ? "none" : "clicks"); };
            _then.ArrowsOpen = true;   // each choice acts at once: never one per arrow
            _act.ArrowsMove = true;    // the same: "Rodar macro" opens its list
            _then.SelectedIndexChanged += delegate
            {
                int i = _then.SelectedIndex;
                if (!_syncing && ThenChosen != null && i >= 0 && i < _thenOptions.Count) ThenChosen(_thenOptions[i].Key);
            };
        }

        private int P(int v) { return LogicalToDeviceUnits(v); }

        // The card is always the panel's whole one (3.5.10 dropped the line of
        // a crowded flow and the drawer): kept for what reads them.
        public bool Compact { get { return false; } }
        internal bool IsDrawer { get { return false; } }
        internal Segmented ActControl { get { return _act; } }
        // 3.5.2: which picture the photo shows, of how many, and its tag; and
        // the one to show (after one more picture: the new one).
        internal int PreviewShown { get { return _preview.ShownIndex; } }
        internal int PreviewCount { get { return _preview.ImageCount; } }
        internal double PreviewAspect { get { return _preview.PictureAspect; } }
        internal string PreviewTag { get { return _preview.Tag2; } }
        internal Control PreviewControl { get { return _preview; } }
        public void ShowPicture(int index) { if (_r != null) _preview.ShowAt(index); }
        internal Dropdown ThenControl { get { return _then; } }
        // For the tests: what each option of Depois chooses ("continue", "switch", "back:<node>"...).
        internal List<string> ThenValues { get { return _thenOptions.ConvertAll(x => x.Key); } }
        internal string SayText { get { return _say.Text; } }
        internal string MarkText { get { return _state.Value; } }
        internal StateChip.Kinds MarkKind { get { return _state.Kind; } }
        internal string ScoreCaption { get { return _score.Caption; } }
        internal PreviewBox Preview { get { return _preview; } }
        internal IconButton ImageButton { get { return _image; } }
        internal IconButton ScoreButton { get { return _score; } }
        internal IconButton MoreButton { get { return _moreActions; } }
        internal IconButton AdvancedButton { get { return _advanced; } }
        internal FieldButton ActMacroButton { get { return _actMacro; } }
        internal bool ActMacroShown { get { return _macroShown; } }
        // The last menu this card opened (null: none yet).
        internal ContextMenuStrip MenuShown { get { return _menu; } }

        // `photo`: the recording's photo it was cut from (null: none here).
        // `at`: where it lives. `compact` and `drawer` are kept for the callers
        // of before; the card is always the panel's whole one.
        public void Fill(Reaction r, ReactionPlace at, Pixels photo, int photoMs, bool hasRecording,
                         string lastRehearsal, bool compact, bool drawer)
        {
            _r = r;
            _at = at;
            _hasRecording = hasRecording;
            _syncing = true;
            try
            {
                string missing = FlowsPage.Missing(r);
                if (r.Off) _state.Set("desligada: o fluxo não olha por ela", StateChip.Kinds.Muted);
                else if (r.IsBad) _state.Set("viu errado no ensaio" + (string.IsNullOrEmpty(lastRehearsal) ? "" : " de " + lastRehearsal), StateChip.Kinds.Warn);
                else if (missing.Length > 0) _state.Set(missing, StateChip.Kinds.Warn);
                else if (r.IsChecked) _state.Set("conferida no ensaio", StateChip.Kinds.Good);
                else _state.Set("ainda não ensaiada", StateChip.Kinds.Muted);
                _score.Caption = "Precisão " + r.MinScore + "%";
                _score.AccessibleName = "Precisão: " + r.MinScore + "%";
                _tips.SetToolTip(_score, "Quanto a tela precisa parecer com a imagem para a reação agir: mais alto, mais exigente (" + ImageFind.DefaultMinScore + "% é o padrão).");
                _act.SelectedIndex = r.Act == "macro" ? 1 : r.Act == "none" ? 2 : 0;
                _actMacroName = r.Act == "macro" && !string.IsNullOrEmpty(r.Macro) ? Path.GetFileNameWithoutExtension(r.Macro) : "";
                _macroShown = r.Act == "macro";
                _actMacro.Caption = _actMacroName.Length > 0 ? _actMacroName : "Escolher o macro";
                _actMacro.Hint = _actMacroName.Length > 0 ? ActMacroSub ?? "" : "";
                _actMacro.AccessibleName = _actMacroName.Length > 0 ? "Macro que a reação roda: " + _actMacroName + ". Trocar" : "Escolher o macro que a reação roda";
                _tips.SetToolTip(_actMacro, _actMacroName.Length > 0 ? "Trocar o macro que a reação roda" : "Escolher o macro que a reação roda");
                _editMacro.Enabled = _actMacroName.Length > 0;
                int chosen;
                _thenOptions = ThenOptions(r, at, out chosen);
                _then.SetItems(_thenOptions.ConvertAll(x => x.Value).ToArray());
                _then.SelectedIndex = chosen;
                _then.Invalidate();
                _say.Text = SayFor(r, at, hasRecording);
                if (!string.IsNullOrEmpty(at.RecoveryProblem)) _say.Text += "\nRecuperação · " + at.RecoveryProblem;
                _say.ForeColor = r.IsBad || missing.Length > 0 || !string.IsNullOrEmpty(at.RecoveryProblem) ? T.Warning : T.TextSecondary;
                // 3.5.2: another reaction starts on its first picture; a click on
                // the photo shows the next ("1 de 2" in its tag).
                if (_previewFor != r.Id) { _preview.Shown = 0; _previewFor = r.Id; }
                _preview.Cursor = r.Images.Count > 1 || !r.HasImage ? Cursors.Hand : Cursors.Default;
                _preview.Set(r, photo, photoMs);
                if (_badBmp != null) { _badBmp.Dispose(); _badBmp = null; }
                if (r.IsBad && !string.IsNullOrEmpty(r.BadImage))
                {
                    var bad = Pixels.FromPngBase64(r.BadImage, ImageFind.MaxSide);
                    if (bad != null) _badBmp = bad.ToBitmap();
                }
                _badPic.Picture = _badBmp;
                _tips.SetToolTip(_badPic, "O que ela viu no ensaio, achando que era a tela dela");
            }
            finally { _syncing = false; }
            Relayout();
        }

        // ---- the menus: what each button opens ----

        private ContextMenuStrip NewMenu()
        {
            if (_menu != null) _menu.Dispose();
            _menu = AppMenu.Create(T);
            return _menu;
        }

        private static void Raise(Action a) { if (a != null) a(); }

        // Trocar a imagem: from the recording (or a round recorded first), in
        // the game, or one more picture (any of them makes it act).
        internal void OpenImageMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            if (_hasRecording) AppMenu.Add(m, _r.Images.Count > 1 ? "Trocar esta, da gravação" : "Escolher na gravação", Icons.Film, delegate { Raise(PickClicked); }).Name = "pick";
            AppMenu.Add(m, _r.Images.Count > 1 ? "Trocar esta, no jogo" : "Capturar no jogo", Icons.Photo, delegate { Raise(LiveClicked); }).Name = "live";
            if (!_hasRecording) AppMenu.Add(m, "Gravar uma rodada para escolher", Icons.Record, delegate { Raise(PickClicked); }).Name = "record";
            AppMenu.Separator(m);
            bool room = _r.Images.Count < Flow.MaxImagesPerReaction;
            AppMenu.Add(m, room ? "Mais uma imagem (vale qualquer uma)" : "Já tem " + Flow.MaxImagesPerReaction + " imagens", Icons.Plus, delegate { Raise(MoreClicked); }, room).Name = "more";
            AppMenu.Show(m, _image, new Point(0, _image.Height + P(4)), T);
        }

        // The values Precisão offers (its own, when another, among them).
        internal static readonly int[] ScoreChoices = { 60, 70, 75, 80, 85, 90, 95 };

        internal void OpenScoreMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            int now = _r.MinScore;
            var values = new List<int>(ScoreChoices);
            if (!values.Contains(now) && now >= StepFind.MinMinScore && now <= 99) { values.Add(now); values.Sort(); }
            foreach (int v in values)
            {
                int value = v;
                string words = v + "%" + (v == ImageFind.DefaultMinScore ? " · padrão" : v == ScoreChoices[0] ? " · bem tolerante"
                             : v == ScoreChoices[ScoreChoices.Length - 1] ? " · bem exigente" : "");
                AppMenu.Add(m, words, "", delegate { if (value != now && MinScoreChosen != null) MinScoreChosen(value); }, true, false, v == now).Name = "s" + v;
            }
            AppMenu.Show(m, _score, new Point(_score.Width - m.PreferredSize.Width, _score.Height + P(4)), T);
        }

        // ⋯: what is done with the reaction itself.
        internal void OpenMoreMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            if (PreviewClicked != null) AppMenu.Add(m, "Prévia desta etapa", Icons.Film, delegate { Raise(PreviewClicked); }, PreviewEnabled).Name = "previewstep";
            AppMenu.Add(m, LineEndCaption, Icons.Copy, delegate { Raise(LineEndClicked); }).Name = "lineend";
            if (_r.Act == "macro") AppMenu.Add(m, "Gravar um macro novo para ela", Icons.Record, delegate { Raise(RecordMacroClicked); }).Name = "recordmacro";
            AppMenu.Separator(m);
            AppMenu.Add(m, "Remover a reação…", Icons.Trash, delegate { Raise(RemoveClicked); }, true, true).Name = "remove";
            AppMenu.Show(m, _moreActions, new Point(_moreActions.Width - m.PreferredSize.Width, _moreActions.Height + P(4)), T);
        }

        // The rehearsal's note starts with what the reaction was confused
        // with; the rest was about the rehearsal, which is over.
        private static string FirstSentence(string s)
        {
            int at = s.IndexOf(". ", StringComparison.Ordinal);
            return at < 0 ? s : s.Substring(0, at + 1);
        }

        // What it does, in a sentence; what it lacks, or what went wrong, first.
        internal static string SayFor(Reaction r, string mainName) { return SayFor(r, mainName, true); }

        internal static string SayFor(Reaction r, string mainName, bool hasRecording)
        {
            return SayFor(r, ReactionPlace.InMain(mainName, 1, 1), hasRecording);
        }

        // 3.5: what comes after, where it lives: the macro of its node, what
        // was running (one looked for in the whole flow), the macro it passes
        // to, the one it goes back to. The Depois' choices, with those names:
        // (what is chosen, its words), and which one it has now.
        internal static List<KeyValuePair<string, string>> ThenOptions(Reaction r, ReactionPlace at, out int chosen)
        {
            return ThenOptions(r, at, out chosen, false);
        }

        // 3.5.6: `plain`: the same choices without the macros' names ("Continua
        // o principal", "Volta ao macro de antes"), for a box too narrow for the
        // names whole (they were cut at 18 letters, "EVENTO FOGO - princi…").
        internal static List<KeyValuePair<string, string>> ThenOptions(Reaction r, ReactionPlace at, out int chosen, bool plain)
        {
            var list = new List<KeyValuePair<string, string>>();
            string here = at.Global ? "o que estava rodando" : at.Here.Length > 0 ? "o " + (!plain ? at.Here : at.Path.Length == 0 ? "principal" : "macro") : "";
            list.Add(new KeyValuePair<string, string>("continue", at.HereWatch && !at.Global ? "Continuar esperando"
                : here.Length > 0 ? "Continuar com " + here : "Continuar de onde parou"));
            // No "Recomeça" for one looked for everywhere: which macro? (A file
            // with it is refused as damaged: Flow.Damage.) Nor in a "Só olhar":
            // nothing runs there to start again.
            if (!at.Global && !at.HereWatch)
                list.Add(new KeyValuePair<string, string>("restart", here.Length > 0 ? "Recomeça " + here : "Do começo"));
            // One kept from a macro that became "Só olhar": shown as it is (and changeable).
            else if (at.HereWatch && !at.Global && r.Then == "restart")
                list.Add(new KeyValuePair<string, string>("restart", "Recomeça a esperar"));
            // 3.5.4: the flow waits for the next reaction (a branch where
            // nothing runs, with the reactions it waits for): its own line
            // (it was in Passa para's list, as "Só olhar").
            list.Add(new KeyValuePair<string, string>("watch", "Passa para uma espera ▶"));
            string next = r.Then == "switch" && r.Next != null && !at.NextWatch && at.NextName.Length > 0
                ? "Passa para o " + (plain ? "macro escolhido" : at.NextName) + " ▶" : "Passa para outro macro ▶";
            list.Add(new KeyValuePair<string, string>("switch", next));
            for (int i = 0; i < at.Backs.Count; i++)
            {
                var b = at.Backs[i];
                int far = at.Backs.Count - i;   // how many macros back (the main first in the list)
                string to = !plain ? "Volta ao " + b.Value : b.Key.Length == 0 ? "Volta ao principal" : far == 1 ? "Volta ao macro de antes" : "Volta " + far + " macros";
                list.Add(new KeyValuePair<string, string>("back:" + b.Key, to + " ↩"));
            }
            list.Add(new KeyValuePair<string, string>("stop", "Para o fluxo"));
            string now = r.Then == "back" ? "back:" + (r.BackTo ?? "") : r.Then == "switch" && r.Next != null && at.NextWatch ? "watch" : r.Then;
            chosen = Math.Max(0, list.FindIndex(x => x.Key == now));
            return list;
        }

        // What comes after, in the few words of a line ("depois passa para o Luta do boss").
        internal static string ThenShort(Reaction r, ReactionPlace at)
        {
            if (r.Then == "switch")
                return at.NextWatch ? "passa para uma espera" : at.NextName.Length > 0 ? "passa para o " + at.NextName : "passa para outro macro";
            if (r.Then == "back")
            {
                string to = at.BackName(r.BackTo);
                return to.Length > 0 ? "volta ao " + to : "volta";
            }
            // 3.5.1: the Depois's own words, with the macro's name ("continua o Enel-Portal").
            int ignored;
            foreach (var o in ThenOptions(r, at, out ignored))
                if (o.Key == r.Then) return o.Value.Length > 0 ? char.ToLowerInvariant(o.Value[0]) + o.Value.Substring(1) : o.Value;
            return FlowsPage.ThenLabel(r.Then);
        }

        // 3.3.3: the way to fix what it lacks names the menu there is (with no
        // recording there is no "Escolher na gravação").
        internal static string SayFor(Reaction r, ReactionPlace at, bool hasRecording)
        {
            string main = at.Global ? "o que estava rodando" : string.IsNullOrEmpty(at.Here) ? "o principal" : "o " + at.Here;
            if (r.IsBad)
                return FirstSentence(string.IsNullOrEmpty(r.CheckedNote) ? "No ensaio ela agiu numa tela que não era a dela." : r.CheckedNote) +
                       " Recorte uma parte que só esta tela tem e ensaie de novo.";
            string missing = FlowsPage.Missing(r);
            if (missing.Length > 0)
            {
                string how = !r.HasImage
                    ? (hasRecording ? ": em Trocar a imagem, escolha a tela na gravação (ou capture no jogo)." : ": em Trocar a imagem, capture a tela no jogo (ou grave uma rodada).")
                    : r.Act == "clicks" ? (hasRecording ? ": em Trocar a imagem, marque o clique na gravação (ou no jogo)." : ": em Trocar a imagem, marque o clique no jogo.")
                    : r.Act == "macro" ? ": escolha o macro logo abaixo de Rodar macro." : ".";
                return missing.Substring(0, 1).ToUpperInvariant() + missing.Substring(1) + how;
            }
            if (r.Act == "none" && r.Then == "continue" && r.ActDelayMs == 0)
                return "Só olha: não clica nem muda de caminho, e o fluxo continua como estava. Se esta reação devia fazer algo, escolha uma ação ou outro Depois."
                     + (r.Off ? " Está desligada: o fluxo não olha por ela." : "");
            string does = r.Act == "clicks" ? (r.Clicks.Count == 1 ? "Clica no ponto marcado" : "Clica nos " + r.Clicks.Count + " pontos marcados, na ordem")
                        : r.Act == "none" ? "Só olha, sem clicar"
                        : "Roda o " + Path.GetFileNameWithoutExtension(r.Macro);   // 3.5.3: no longer its keys
            // 3.5.3: its wait before it acts, first.
            if (r.ActDelayMs > 0)
                does = "Espera " + FlowsPage.WaitWords(r.ActDelayMs) + (r.Act == "none" ? " sem fazer nada"
                     : ", " + does.Substring(0, 1).ToLowerInvariant() + does.Substring(1));
            string then;
            if (r.Then == "switch")
                then = at.NextWatch ? at.NextReactions == 0
                            ? "passa para uma espera sem reação: se chegar lá, o fluxo fica parado."
                            : "passa para uma espera: nenhum macro roda até uma reação de lá tirar o fluxo dali."
                     : at.NextName.Length == 0 ? "passa para outro macro, que ainda falta escolher: clique nele, no mapa."
                     : at.NextMissing ? "passa para o " + at.NextName + ", que não está na Biblioteca: clique nele, no mapa, e escolha outro."
                     // 3.5.15 (D1): a box set to Uma vez does not repeat.
                     : at.NextOnce ? "passa para o " + at.NextName + ", que roda uma vez e espera uma reação dele."
                     : "passa para o " + at.NextName + ", que repete até uma reação dele tirar o fluxo de lá.";
            else if (r.Then == "back")
            {
                string to = at.BackName(r.BackTo);
                then = "volta ao " + (to.Length > 0 ? to : "macro de antes") + ", do primeiro passo.";
            }
            else if (r.Then == "stop") then = "o fluxo para.";
            else if (at.HereWatch && !at.Global) then = "o fluxo continua esperando.";
            else then = r.Then == "restart" ? main + " começa do começo." : main + " segue de onde parou.";
            return does + " e " + then + (r.Off ? " Está desligada: o fluxo não olha por ela." : "")
                + (r.Act == "clicks" && r.Where == "all" ? " Mesmo se a imagem aparecer em outro lugar, o clique fica no ponto gravado." : "");
        }

        // ---- layout: one column, the panel's width ----

        public void Relayout()
        {
            Height = Lay(Width, true);
            Invalidate(true);
        }

        // The height the whole card takes at `width` (what Relayout gives it),
        // for the page to know if it has the room.
        internal int FullHeightAt(int width) { return Lay(width, false); }

        private int Lay(int width, bool place)
        {
            int pad = P(10), inner = Math.Max(P(120), width - pad * 2), bh = P(30), y = P(4);
            _badPic.Visible = _badBmp != null;
            _actMacro.Visible = _editMacro.Visible = _macroShown;
            // Its state, as a chip.
            if (place) _state.Bounds = new Rectangle(pad, y, Math.Min(inner, _state.NaturalWidth), P(24));
            y += P(24) + P(14);
            // The picture it waits for, and the two ways to change how it is found.
            if (place) _whenCap.Bounds = new Rectangle(pad, y, inner, P(16));
            y += P(20);
            int ph = Math.Max(P(96), Math.Min(P(150), inner * 38 / 100));
            if (place) _preview.Bounds = new Rectangle(pad, y, inner, ph);
            y += ph + P(6);
            int sw = Math.Max(P(112), _score.NaturalWidth), iw = Math.Max(P(150), _image.NaturalWidth);
            bool side = iw + P(6) + sw <= inner;
            if (place)
            {
                if (side) { _score.Bounds = new Rectangle(pad + inner - sw, y, sw, bh); _image.Bounds = new Rectangle(pad, y, inner - sw - P(6), bh); }
                else { _image.Bounds = new Rectangle(pad, y, inner, bh); _score.Bounds = new Rectangle(pad, y + bh + P(6), Math.Min(inner, sw), bh); }
            }
            y += side ? bh : bh * 2 + P(6);
            y += P(18);
            // What it does (with Rodar macro, which one).
            if (place) _actCap.Bounds = new Rectangle(pad, y, inner, P(16));
            y += P(20);
            if (place) { FitAct(inner); _act.Bounds = new Rectangle(pad, y, inner, bh); }
            y += bh;
            if (_macroShown)
            {
                y += P(6);
                int mh = _actMacro.HeightAt(inner - P(36));
                if (place)
                {
                    _actMacro.Bounds = new Rectangle(pad, y, inner - P(36), mh);
                    _editMacro.Bounds = new Rectangle(pad + inner - P(32), y + (mh - bh) / 2, P(32), bh);
                }
                y += mh;
            }
            y += P(18);
            // What comes after, and all of it in one sentence.
            if (place) _thenCap.Bounds = new Rectangle(pad, y, inner, P(16));
            y += P(20);
            if (place) { FitThen(inner); _then.Bounds = new Rectangle(pad, y, inner, bh); }
            y += bh + P(8);
            int sayW = _badBmp != null ? inner - P(80) : inner;
            int sayH = Math.Max(P(18), Draw.MeasureWrappedHeight(_say.Text ?? "", _say.Font, sayW) + P(2));
            if (place)
            {
                _say.Bounds = new Rectangle(pad, y, sayW, sayH);
                if (_badBmp != null) _badPic.Bounds = new Rectangle(pad + inner - P(72), y, P(72), P(42));
            }
            y += Math.Max(sayH, _badBmp != null ? P(42) : 0) + P(16);
            // Its foot: Avançado, and the rest under ⋯.
            int aw = Math.Max(P(110), _advanced.NaturalWidth);
            if (place)
            {
                _advanced.Bounds = new Rectangle(pad, y, aw, bh);
                _moreActions.Bounds = new Rectangle(pad + inner - P(32), y, P(32), bh);
            }
            return y + bh + P(8);
        }

        // The three ways whole: "Rodar macro" says "Macro" in a panel too
        // narrow for it (the macro's row under it names it anyway).
        private void FitAct(int room)
        {
            bool was = _syncing;
            _syncing = true;
            try
            {
                _act.Items[1] = "Rodar macro";
                if (ActNeed() > room) _act.Items[1] = "Macro";
                _act.Invalidate();
            }
            finally { _syncing = was; }
        }

        private int ActNeed()
        {
            int w = P(8) + P(2) * Math.Max(0, _act.Items.Count - 1);
            foreach (var it in _act.Items) w += Draw.MeasureText(it, Fonts.Control, 0f).Width + Dp.Of(_act, _act.ItemPadding) * 2;
            return w + P(2);
        }

        // 3.5.6: the Depois' words to fit `room`: the macros' names whole when
        // they fit, the same choices in other words when not (never cut).
        private void FitThen(int room)
        {
            if (_r == null || _at == null) return;
            int chosen, plainChosen;
            var whole = ThenOptions(_r, _at, out chosen, false);
            var plain = ThenOptions(_r, _at, out plainChosen, true);
            var use = OptionsWidth(whole) <= room ? whole : plain;
            if (use == plain) chosen = plainChosen;
            if (_thenOptions.Count == use.Count && _thenOptions.TrueForAll(x => use.Exists(y => y.Key == x.Key && y.Value == x.Value))) return;
            bool was = _syncing;
            _syncing = true;
            try
            {
                _thenOptions = use;
                _then.SetItems(use.ConvertAll(x => x.Value).ToArray());
                _then.SelectedIndex = chosen;
                _then.Invalidate();
            }
            finally { _syncing = was; }
        }

        // The width a box with these choices needs (any one can be the one shown).
        private int OptionsWidth(List<KeyValuePair<string, string>> options)
        {
            int w = 0;
            foreach (var o in options) w = Math.Max(w, Draw.MeasureText(o.Value, Fonts.Body, 0f).Width);
            return w + Dp.Of(_then, 34) + P(6);
        }

        // For the tests.
        internal string ActMacroCaption { get { return _actMacro.Caption; } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_r != null) Relayout(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                if (_menu != null) _menu.Dispose();
                if (_badBmp != null) _badBmp.Dispose();
            }
            base.Dispose(disposing);
        }

        // 3.5.15: a state in a few words, as a chip: a dot of its colour and
        // the words ("conferida no ensaio", "falta a imagem").
        internal sealed class StateChip : ThemedControl
        {
            public enum Kinds { Muted, Good, Warn }
            private string _text = "";
            private Kinds _kind;

            public StateChip() { TabStop = false; }
            public string Value { get { return _text; } }
            public Kinds Kind { get { return _kind; } }
            public void Set(string text, Kinds kind) { _text = text ?? ""; _kind = kind; AccessibleName = _text; Invalidate(); }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            public int NaturalWidth { get { return S(10) + S(7) + S(7) + Draw.MeasureText(_text, Fonts.Small, 0f).Width + S(12); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                var dot = _kind == Kinds.Good ? T.Success : _kind == Kinds.Warn ? T.Warning : T.Muted;
                Draw.FillRounded(g, r, r.Height / 2, _kind == Kinds.Muted ? T.Input : Theme.Blend(T.Input, dot, 0.12));
                Draw.StrokeRounded(g, r, r.Height / 2, _kind == Kinds.Muted ? T.Border : Color.FromArgb(150, dot), 1f);
                var d = new Rectangle(S(10), (Height - S(7)) / 2, S(7), S(7));
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, d);
                Draw.Text(g, _text, Fonts.Small, _kind == Kinds.Warn ? T.Warning : T.TextSecondary,
                          new Rectangle(d.Right + S(7), 0, Math.Max(1, Width - d.Right - S(7) - S(6)), Height), ContentAlignment.MiddleLeft);
            }
        }

        // The reaction's picture where it was cut: the photo around the cut
        // and its clicks, the cut outlined (3.5.15: the rest of the photo
        // dimmed, so the eye goes to it), the clicks numbered, and when in
        // the recording. Cut live (no photo): the cut alone.
        internal sealed class PreviewBox : ThemedControl
        {
            private Bitmap _picture;
            private Rectangle _cut = Rectangle.Empty;       // in the picture's pixels
            private readonly List<Point> _clicks = new List<Point>();
            private string _tag = "";

            public PreviewBox() { TabStop = false; }

            internal string Tag2 { get { return _tag; } }
            // 3.5.2: which of its pictures is shown (the first: 0), and how many.
            public int Shown;
            internal int ShownIndex { get; private set; }
            internal int ImageCount { get; private set; }
            // The next of its pictures (the last goes back to the first).
            public void ShowNext()
            {
                if (_lastR == null || ImageCount < 2) return;
                ShowAt((ShownIndex + 1) % ImageCount);
            }

            public void ShowAt(int index)
            {
                Shown = index;
                if (_lastR != null) Set(_lastR, _lastPhoto, _lastMs);
            }
            internal bool FromRecording { get; private set; }
            // The shape of what is drawn (for the tests: the box's own shape once sized).
            internal double PictureAspect { get { return _picture == null ? 0 : _picture.Width / (double)_picture.Height; } }
            private Reaction _lastR;
            private Pixels _lastPhoto;
            private int _lastMs;

            // Cut at the box's shape: set before the box had its size (the
            // reaction's window fills it first), it came out square, small in
            // the middle of the box. It is cut again when the box gets its size.
            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                if (_lastR != null && Width > 0 && Height > 0) Set(_lastR, _lastPhoto, _lastMs);
            }
            // 3.3.3: the tag of a picture shown alone, when the window knows
            // better ("capturada no jogo · agora"); null: the usual one.
            internal string ForceTag;

            public void Set(Reaction r, Pixels photo, int photoMs)
            {
                _lastR = r;
                _lastPhoto = photo;
                _lastMs = photoMs;
                if (_picture != null) { _picture.Dispose(); _picture = null; }
                _clicks.Clear();
                _cut = Rectangle.Empty;
                _tag = "";
                FromRecording = false;
                ImageCount = r.Images == null ? 0 : r.Images.Count;
                ShownIndex = ImageCount == 0 ? 0 : Math.Max(0, Math.Min(Shown, ImageCount - 1));
                var im = r.HasImage ? r.Images[ShownIndex] : null;
                // The recording's photo is where the first picture was cut.
                if (im != null && ShownIndex == 0 && photo != null && photo.Width == im.RefW && photo.Height == im.RefH)
                {
                    // The part of the photo that shows the cut and the clicks, at the box's shape.
                    var cut = new Rectangle(im.X, im.Y, im.W, im.H);
                    var all = cut;
                    if (r.Act == "clicks" && r.ClickRefW == photo.Width && r.ClickRefH == photo.Height)
                        foreach (var c in r.Clicks) all = Rectangle.Union(all, new Rectangle(c.X - 24, c.Y - 24, 48, 48));
                    all.Inflate(40, 40);
                    double ar = Math.Max(1, Width) / (double)Math.Max(1, Height);
                    if (all.Width / (double)all.Height < ar) { int nw = (int)(all.Height * ar); all.X -= (nw - all.Width) / 2; all.Width = nw; }
                    else { int nh = (int)(all.Width / ar); all.Y -= (nh - all.Height) / 2; all.Height = nh; }
                    if (all.Width > photo.Width) { all.Width = photo.Width; all.Height = (int)(all.Width / ar); }
                    if (all.Height > photo.Height) { all.Height = photo.Height; all.Width = (int)(all.Height * ar); }
                    all.X = Math.Max(0, Math.Min(photo.Width - all.Width, all.X));
                    all.Y = Math.Max(0, Math.Min(photo.Height - all.Height, all.Y));
                    var part = photo.Crop(all);
                    if (part != null)
                    {
                        _picture = part.ToBitmap();
                        _cut = new Rectangle(cut.X - all.X, cut.Y - all.Y, cut.Width, cut.Height);
                        if (r.Act == "clicks" && r.ClickRefW == photo.Width && r.ClickRefH == photo.Height)
                            foreach (var c in r.Clicks) _clicks.Add(new Point(c.X - all.X, c.Y - all.Y));
                        _tag = MainForm.TakeClock(photoMs) + " na gravação";
                        FromRecording = true;
                    }
                }
                if (_picture == null && im != null)
                {
                    var px = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
                    if (px != null) { _picture = px.ToBitmap(); _cut = new Rectangle(0, 0, px.Width, px.Height); }
                    // Cut from a recording that is not here any more (replaced,
                    // deleted): not "captured in the game".
                    _tag = string.IsNullOrEmpty(r.SourceRecording) ? "capturada no jogo" : "de uma gravação anterior";
                    if (ForceTag != null) _tag = ForceTag;
                }
                // 3.5.2: several pictures: which one this is (the first also says where it came from).
                if (ImageCount > 1) _tag = ShownIndex == 0 ? _tag + " · 1 de " + ImageCount : "imagem " + (ShownIndex + 1) + " de " + ImageCount;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = Draw.Rounded(box, LogicalToDeviceUnits(8)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(11, 15, 16))) g.FillPath(b, path);
                    if (_picture != null)
                    {
                        var state = g.Save();
                        g.SetClip(path);
                        double k = Math.Min(Width / (double)_picture.Width, Height / (double)_picture.Height);
                        int w = (int)(_picture.Width * k), h = (int)(_picture.Height * k);
                        var dest = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(_picture, dest);
                        if (!_cut.IsEmpty && FromRecording)
                        {
                            var c = new Rectangle(dest.Left + (int)(_cut.X * k), dest.Top + (int)(_cut.Y * k), Math.Max(2, (int)(_cut.Width * k)), Math.Max(2, (int)(_cut.Height * k)));
                            // The photo around it dimmed: the cut is what the reaction waits for.
                            using (var around = new Region(dest))
                            {
                                around.Exclude(c);
                                using (var dim = new SolidBrush(Color.FromArgb(110, 6, 8, 16))) g.FillRegion(dim, around);
                            }
                            using (var pen = new Pen(T.Accent, LogicalToDeviceUnits(2))) g.DrawRectangle(pen, c);
                        }
                        int d = LogicalToDeviceUnits(16);
                        for (int i = 0; i < _clicks.Count; i++)
                        {
                            var p = new Point(dest.Left + (int)((_clicks[i].X + 0.5) * k), dest.Top + (int)((_clicks[i].Y + 0.5) * k));   // the middle of its pixel
                            var cr = new Rectangle(p.X - d / 2, p.Y - d / 2, d, d);
                            using (var fill = new SolidBrush(Color.FromArgb(220, T.Accent))) g.FillEllipse(fill, cr);
                            using (var ring = new Pen(Color.White, 1.5f)) g.DrawEllipse(ring, cr);
                            Draw.Text(g, (i + 1).ToString(), Fonts.SmallBold, T.AccentText, cr, ContentAlignment.MiddleCenter);
                        }
                        g.Restore(state);
                    }
                    else
                    {
                        // No picture yet: what is missing, and where the click on it leads.
                        int s = LogicalToDeviceUnits(22);
                        Icons.Paint(g, Icons.Image, new Rectangle((Width - s) / 2, Height / 2 - s - LogicalToDeviceUnits(2), s, s), Color.FromArgb(150, T.Muted));
                        Draw.Text(g, "sem imagem · clique para escolher", Fonts.Small, T.Muted,
                                  new Rectangle(0, Height / 2 + LogicalToDeviceUnits(2), Width, LogicalToDeviceUnits(18)), ContentAlignment.MiddleCenter);
                    }
                    using (var edge = new Pen(T.Border)) g.DrawPath(edge, path);
                }
                if (_tag.Length > 0)
                {
                    var size = Draw.MeasureText(_tag, Fonts.Small, 0f);
                    var tag = new Rectangle(LogicalToDeviceUnits(6), Height - size.Height - LogicalToDeviceUnits(8), size.Width + LogicalToDeviceUnits(10), size.Height + LogicalToDeviceUnits(2));
                    using (var path = Draw.Rounded(tag, LogicalToDeviceUnits(4)))
                    using (var b = new SolidBrush(Color.FromArgb(200, 10, 14, 16))) g.FillPath(b, path);
                    Draw.Text(g, _tag, Fonts.Small, Color.White, tag, ContentAlignment.MiddleCenter);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _picture != null) { _picture.Dispose(); _picture = null; }
                base.Dispose(disposing);
            }
        }
    }

    // 3.5.2: a reaction as its card shows it, small: its picture (the photo
    // around the cut, when the recording is here), its name and where it is.
    // For the question that removes it (it showed an icon of a photo).
    internal sealed class ReactionSummary : ThemedControl
    {
        private readonly ReactionCard.PreviewBox _pic = new ReactionCard.PreviewBox();
        private readonly TextLabel _name = new TextLabel { Font = Fonts.Caption };
        private readonly TextLabel _where = new TextLabel { Font = Fonts.Small, Wrap = true, Muted = true };
        private readonly Reaction _r;
        private readonly Pixels _photo;
        private readonly int _ms;

        public ReactionSummary(Reaction r, Pixels photo, int photoMs, string name, string where)
        {
            TabStop = false;
            _r = r;
            _photo = photo;
            _ms = photoMs;
            _name.Text = name ?? "";
            _where.Text = where ?? "";
            foreach (Control c in new Control[] { _pic, _name, _where }) Controls.Add(c);
        }

        private int P(int v) { return LogicalToDeviceUnits(v); }

        // For the tests.
        internal bool HasPicture { get { return _pic.PictureAspect > 0; } }
        internal string NameText { get { return _name.Text; } }
        internal string WhereText { get { return _where.Text; } }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width <= 0 || Height <= 0) return;
            int ph = Height, pw = Math.Min(Width / 2, ph * 16 / 9);
            _pic.Bounds = new Rectangle(0, 0, pw, ph);
            _pic.Set(_r, _photo, _ms);
            int x = pw + P(12), tw = Math.Max(P(20), Width - x);
            // 3.5.6: the name whole (on two lines when it needs them), not cut.
            bool wrap = Draw.MeasureText(_name.Text, _name.Font, 0f).Width + P(4) > tw;
            int nh = wrap ? Draw.MeasureWrappedHeight(_name.Text, _name.Font, tw) + P(2) : P(22);
            _name.Wrap = wrap;
            _name.TextAlign = wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
            _name.Bounds = new Rectangle(x, 0, tw, nh);
            _where.Bounds = new Rectangle(x, nh + P(2), tw, Math.Max(P(16), Height - nh - P(2)));
        }
    }
}
