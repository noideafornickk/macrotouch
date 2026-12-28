using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        // 3.6: the flow's places (null: not told), the one it lives in, its
        // name as the screens say it, and what its card warns of.
        public FlowPlaces Places;
        public string NodeId = "";
        public string Name = "";
        public bool Recovery;               // it lives on the way a stall opens
        public string Blocked;              // why the flow never gets there
        public string Twin = "";            // another reaction whose screen its picture knows too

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

        // Without the flow's places (a card on its own), its first stage.
        private static readonly Flow Alone = new Flow();
        public FlowPlaces PlacesNow { get { return Places ?? new FlowPlaces(Alone, Here); } }

        // "Etapa 2 · Colocar unidades"; without the flow's places, its name.
        public string TitleOf(string id, string name)
        {
            string s = Places == null ? "" : Places.Title(id);
            return s.Length > 0 ? s : name.Length > 0 ? name : id.Length == 0 ? "Etapa 1" : "Uma etapa de antes";
        }

        public ReactionPlace Clone()
        {
            var p = (ReactionPlace)MemberwiseClone();
            p.Backs = new List<KeyValuePair<string, string>>(Backs);
            return p;
        }
    }

    // 3.6: one way on after a reaction, under the verb it belongs to.
    internal sealed class ThenChoice
    {
        public string Key = "", Words = "";
        public int Verb;                    // 0 Fica, 1 Avança, 2 Volta, 3 Termina
    }

    // 3.3: the chosen reaction on the Fluxos page. 3.6: a sentence that says
    // all of it; the picture it waits for, how to change and try it; what it
    // does; and what comes after, in four verbs with the detail under them.
    // The rest (its name, its wait, where it looks) is under Mais opções; its
    // name, its place and its ⋯ are the panel's heading.
    internal sealed class ReactionCard : Card
    {
        internal static readonly string[] Verbs = { "Fica", "Avança", "Volta", "Termina" };
        internal const string LineEndCaption = "Usar no fim do caminho…";

        private readonly NoteBox _note = new NoteBox { Warn = true };
        private readonly PictureBox2 _badPic = new PictureBox2 { EmptyText = "" };
        private readonly RichLabel _say = new RichLabel { Font = Fonts.Body, Secondary = true };
        private readonly TextLabel _whenCap = Cap("Quando aparecer");
        private readonly NumberPills _which = new NumberPills();
        private readonly TextLabel _mark = new TextLabel { Font = Fonts.Small, TextAlign = ContentAlignment.MiddleRight, AutoColor = false };
        private readonly PreviewBox _preview = new PreviewBox();
        private string _previewFor;   // 3.5.2: the reaction whose picture is shown
        private readonly IconButton _image = new IconButton { Caption = "Trocar foto", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Middle = true };
        private readonly IconButton _score = new IconButton { Caption = "85% parecido", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, MenuArrow = true, Middle = true };
        private readonly IconButton _test = new IconButton { Caption = "Testar foto", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Middle = true };
        private readonly TextLabel _actCap = Cap("Fazer");
        private readonly Segmented _act = new Segmented { ItemPadding = 9, Fill = true, ArrowsMove = true };
        private readonly DetailLine _actLine = new DetailLine();
        private readonly TextLabel _thenCap = Cap("Depois");
        private readonly Segmented _then = new Segmented { ItemPadding = 9, Fill = true, ArrowsMove = true };
        private readonly FieldButton _to = new FieldButton { MenuArrow = true, IconAccent = true };
        private readonly DetailLine _toLine = new DetailLine();
        private readonly Divider _line = new Divider();
        private readonly MoreRow _advanced = new MoreRow { Caption = "Mais opções", Hint = "espera, alcance, se travar" };
        private ContextMenuStrip _menu;

        private bool _syncing, _hasRecording;
        private Reaction _r;
        private ReactionPlace _at;
        private List<ThenChoice> _choices = new List<ThenChoice>();
        private Action _noteDoes;
        private bool _noteOn, _sayOn = true, _toOn, _toLineOn, _actLineOn;   // Visible answers for the page too
        private Bitmap _badBmp;
        // The last "Testar foto" (until the reaction, or anything of it, changes).
        private string _triedFor = "", _tried = "", _lastTest = "";
        private Tone _triedTone;
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300 };

        internal enum Tone { Quiet, Good, Warn }

        public event Action PickClicked, LiveClicked, MoreClicked, AdvancedClicked, RemoveClicked;
        public event Action PointsClicked, LivePointsClicked;
        public event Action LineEndClicked;   // 3.5.5
        public event Action PreviewClicked, EditMacroClicked, RecoveryClicked;
        public event Action TestClicked, DropImageClicked, FirstClicked, ToggleClicked, PrepareClicked;   // 3.6
        public event Action<string> ActChosen, ThenChosen;
        public event Action<string> Told;          // 3.6: why a choice does not apply here
        public event Action<int> MinScoreChosen;   // 3.5.15

        public bool PreviewEnabled = true, PrepareShown, PrepareEnabled = true, PrepareSees, LineEndShown = true;
        // 3.5.15: what the page knows of the macro it runs ("13 passos").
        public string ActMacroSub = "";
        // 3.6: the height there is for it (0: any): the picture gives way
        // before the panel has to scroll; and the small window's picture, near the cut.
        public int Room;
        public bool Small
        {
            get { return _small; }
            set
            {
                if (_small == value) return;
                _small = _preview.Near = value;
                if (_r != null) FillActLine(_r);
                _preview.Invalidate();
            }
        }
        private bool _small;
        // The panel's ⋯, which opens this card's menu.
        public Control MoreAnchor;

        private static TextLabel Cap(string text) { return new TextLabel { Text = text, Font = Fonts.Eyebrow, Muted = true, Tag = "muted" }; }

        public ReactionCard()
        {
            ShowBorder = false;   // one surface with the panel (it was a card in a card)
            foreach (Control c in new Control[] { _note, _badPic, _say, _whenCap, _which, _mark, _preview, _image, _score, _test, _actCap, _act, _actLine, _thenCap, _then, _to, _toLine, _line, _advanced })
                Controls.Add(c);
            _act.AccessibleName = "O que fazer quando a foto aparecer";
            _then.AccessibleName = "O que vem depois dela";
            int tab = 0;
            foreach (Control c in new Control[] { _note, _which, _preview, _image, _score, _test, _act, _actLine, _then, _to, _advanced }) c.TabIndex = tab++;
            _act.SetItems("Clicar", "Rodar macro", "Só olhar");
            _then.SetItems(Verbs);
            _tips.SetToolTip(_act, "Clicar: nos pontos marcados na foto.\nRodar macro: um macro da Biblioteca, uma vez.\nSó olhar: não faz nada; o Depois ainda vale.");
            _tips.SetToolTip(_then, "Fica: continua na mesma etapa.\nAvança: vai para outro macro, ou espera a próxima tela.\nVolta: vai para um lugar anterior deste caminho.\nTermina: o fluxo acaba aqui.");
            _tips.SetToolTip(_image, "Escolher nas fotos da rodada, tirar uma do jogo agora, ou somar mais uma foto");
            _tips.SetToolTip(_test, "Procura esta foto no jogo agora, sem clicar");
            _note.Click += delegate { if (_noteDoes != null) _noteDoes(); };
            _which.Picked += delegate(int i) { ShowPicture(i); };
            _image.Click += delegate { OpenImageMenu(); };
            _score.Click += delegate { OpenScoreMenu(); };
            _test.Click += delegate { Raise(TestClicked); };
            _preview.Click += delegate
            {
                if (_r == null) return;
                if (!_r.HasImage) OpenImageMenu();
                else if (_r.Images.Count > 1) ShowPicture((_preview.ShownIndex + 1) % _r.Images.Count);
            };
            _advanced.Click += delegate { Raise(AdvancedClicked); };
            _actLine.First.Click += delegate { if (_r == null) return; if (_r.Act == "macro") Choose(ActChosen, "macro"); else OpenPointsMenu(); };
            _actLine.Second.Click += delegate { Raise(EditMacroClicked); };
            _act.SelectedIndexChanged += delegate { if (!_syncing) Choose(ActChosen, _act.SelectedIndex == 1 ? "macro" : _act.SelectedIndex == 2 ? "none" : "clicks"); };
            _act.OffClicked += delegate(int i) { Say(WhyNotAct()); };
            _then.SelectedIndexChanged += delegate { if (!_syncing) Choose(ThenChosen, FirstOf(_then.SelectedIndex)); };
            _then.OffClicked += delegate(int i) { Say(WhyNotThen(i)); };
            _to.Click += delegate { OpenToMenu(); };
        }

        private int P(int v) { return LogicalToDeviceUnits(v); }

        private static void Raise(Action a) { if (a != null) a(); }
        private static void Choose(Action<string> a, string what) { if (a != null && what != null) a(what); }
        private void Say(string text) { if (Told != null && text.Length > 0) Told(text); }

        // ---- for the tests ----
        internal Segmented ActControl { get { return _act; } }
        internal Segmented VerbControl { get { return _then; } }
        internal FieldButton ToControl { get { return _to; } }
        internal DetailLine ActLine { get { return _actLine; } }
        // 3.5.2: which picture the photo shows, of how many, and its tag; and
        // the one to show (after one more picture: the new one).
        internal int PreviewShown { get { return _preview.ShownIndex; } }
        internal int PreviewCount { get { return _preview.ImageCount; } }
        internal double PreviewAspect { get { return _preview.PictureAspect; } }
        internal string PreviewTag { get { return _preview.Tag2; } }
        internal Control PreviewControl { get { return _preview; } }
        // What each way on chooses ("continue", "switch", "back:<node>"...), its
        // words, and the one it has now.
        internal List<string> ThenValues { get { return _choices.ConvertAll(x => x.Key); } }
        internal List<string> ThenWords { get { return _choices.ConvertAll(x => x.Words); } }
        internal string ThenNow { get { return _r == null ? "" : KeyOf(_r, _at); } }
        internal void ChooseThen(string key) { Choose(ThenChosen, key); }
        internal string SayText { get { return _say.Text; } }
        internal string NoteText { get { return _noteOn ? _note.Text : ""; } }
        internal string MarkText { get { return _mark.Text; } }
        internal string ScoreCaption { get { return _score.Caption; } }
        internal PreviewBox Preview { get { return _preview; } }
        internal IconButton ImageButton { get { return _image; } }
        internal IconButton ScoreButton { get { return _score; } }
        internal Control MoreButton { get { return MoreAnchor; } }
        internal MoreRow AdvancedButton { get { return _advanced; } }
        internal string ActMacroCaption { get { return _actLine.Words; } }
        // The last menu this card opened (null: none yet).
        internal ContextMenuStrip MenuShown { get { return _menu; } }

        public void ShowPicture(int index)
        {
            if (_r == null) return;
            _preview.ShowAt(index);
            _which.Set(_r.Images.Count, _preview.ShownIndex);
        }

        // `photo`: the photo of the round it was cut from (null: none here).
        // `at`: where it lives. `compact` and `drawer` are kept for the callers
        // of before; the card is always the panel's whole one.
        public void Fill(Reaction r, ReactionPlace at, Pixels photo, int photoMs, bool hasRecording,
                         string lastRehearsal, bool compact, bool drawer)
        {
            _r = r;
            _at = at;
            _hasRecording = hasRecording;
            _lastTest = lastRehearsal ?? "";
            _syncing = true;
            try
            {
                if (_triedFor != TriedKey(r)) { _triedFor = _tried = ""; }
                bool several = r.Images.Count > 1;
                // What it does, in a sentence.
                _say.SetMarkup(Phrase(r, at));
                FillNote(r, at);
                // The picture, and how sure of it a test was.
                if (_previewFor != r.Id) { _preview.Shown = 0; _previewFor = r.Id; }

                _preview.Cursor = several || !r.HasImage ? Cursors.Hand : Cursors.Default;
                _preview.TabStop = !r.HasImage;
                _preview.AccessibleName = r.HasImage ? "A foto que ela procura" : "Escolher a foto: a tela que ela deve reconhecer";
                _preview.Set(r, photo, photoMs);
                _which.Set(r.Images.Count, _preview.ShownIndex);
                _image.Caption = several ? "Trocar esta" : "Trocar foto";
                _image.AccessibleName = _image.Caption + " da reação";
                _score.Caption = r.MinScore + "% parecido";
                _score.AccessibleName = "Quanto a tela precisa parecer com a foto: " + r.MinScore + "%";
                _tips.SetToolTip(_score, "Quanto a tela precisa parecer com a foto: mais alto, mais exigente (" + ImageFind.DefaultMinScore + "% é o padrão)");
                FillMark(r, several);
                // What it does.
                bool stall = r.StallAfterMinutes != 0;
                _act.SelectedIndex = r.Act == "macro" ? 1 : r.Act == "none" ? 2 : 0;
                _act.Off.Clear();
                if (stall) { _act.Off.Add(0); _act.Off.Add(1); } else if (at.Recovery) _act.Off.Add(1);
                _act.Invalidate();
                FillActLine(r);
                // What comes after.
                _choices = ThenChoices(r, at);
                int verb = VerbOf(r);
                _then.SelectedIndex = verb;
                _then.Off.Clear();
                for (int v = 0; v < Verbs.Length; v++) if (WhyNotThen(v).Length > 0) _then.Off.Add(v);
                _then.Invalidate();
                FillTo(r, verb);
                if (_badBmp != null) { _badBmp.Dispose(); _badBmp = null; }
                if (r.IsBad && !string.IsNullOrEmpty(r.BadImage))
                {
                    var bad = Pixels.FromPngBase64(r.BadImage, ImageFind.MaxSide);
                    if (bad != null) _badBmp = bad.ToBitmap();
                }
                _badPic.Picture = _badBmp;
                _tips.SetToolTip(_badPic, "O que ela viu no último teste, achando que era a tela dela");
            }
            finally { _syncing = false; }
            Relayout();
        }

        // ---- the sentence ----

        private static string Bold(string s) { return "**" + (s ?? "").Replace("*", "") + "**"; }
        private static string Lower(string s) { return s.Length == 0 ? s : char.ToLower(s[0]) + s.Substring(1); }
        private static string Upper(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }

        private static string NameOf(Reaction r, ReactionPlace at)
        {
            return at.Name.Length > 0 ? at.Name : !string.IsNullOrEmpty(r.Name) ? r.Name : "esta tela";
        }

        // All of it, with its name and what it does **marked**.
        internal static string Phrase(Reaction r, ReactionPlace at)
        {
            string name = Bold(NameOf(r, at));
            if (r.StallAfterMinutes > 0)
                return "Se nada novo aparecer por " + Bold(r.StallAfterMinutes + " min") + " e a tela for " + name + ", ele tenta voltar ao começo sozinho.";
            if (r.Act == "none" && r.Then == "continue" && r.ActDelayMs == 0)
                return "Quando " + name + " aparecer, " + Bold("nada muda") + ": ela não clica nem troca de etapa. Escolha o que fazer, ou outro Depois.";
            string after = FlowWords.After(r, at.NodeId, at.PlacesNow, at.HereWatch);
            if (FlowWords.Kind(r) == "wait" && at.NextReactions == 0) after = "Espera a próxima tela, que ainda falta mostrar.";
            return "Quando " + name + " aparecer, " + Bold(Lower(FlowWords.Does(r))) + ". " + after;
        }

        // The rehearsal's note starts with what the reaction was confused
        // with; the rest was about the rehearsal, which is over.
        private static string FirstSentence(string s)
        {
            int at = s.IndexOf(". ", StringComparison.Ordinal);
            return at < 0 ? s : s.Substring(0, at + 1);
        }

        private static string BadWords(Reaction r)
        {
            return FirstSentence(string.IsNullOrEmpty(r.CheckedNote) ? "No último teste ela reconheceu uma tela que não era a dela." : r.CheckedNote) +
                   " Marque um pedaço que só exista nesta tela.";
        }

        // What it does, in a sentence; what it lacks, or what went wrong, first.
        internal static string SayFor(Reaction r, string mainName) { return SayFor(r, mainName, true); }

        internal static string SayFor(Reaction r, string mainName, bool hasRecording)
        {
            return SayFor(r, ReactionPlace.InMain(mainName, 1, 1), hasRecording);
        }

        // 3.3.3: the way to fix what it lacks names the ways there are.
        internal static string SayFor(Reaction r, ReactionPlace at, bool hasRecording)
        {
            if (r.IsBad) return BadWords(r);
            string missing = FlowsPage.Missing(r);
            if (missing.Length > 0)
                return Upper(missing) + (!r.HasImage
                        ? (hasRecording ? ": escolha a tela nas fotos da rodada, ou tire uma do jogo." : ": tire uma do jogo, ou fotografe uma rodada.")
                    : r.Act == "clicks" ? (hasRecording ? ": marque o clique nas fotos da rodada, ou no jogo." : ": marque o clique no jogo.")
                    : ": escolha o macro que ela roda.");
            return Phrase(r, at).Replace("**", "")
                 + (r.Act == "clicks" && r.Where == "all" ? " Mesmo se a foto aparecer em outro lugar, o clique fica no ponto gravado." : "")
                 + (FlowWords.IsOff(r) ? " Está desligada: não age." : "");
        }

        // ---- what keeps it from acting, and the way to it ----

        private void FillNote(Reaction r, ReactionPlace at)
        {
            string text = "", way = "";
            Action does = null;
            Action next = delegate { Choose(ThenChosen, "switch"); };
            string lacks = FlowWords.Lacks(r);
            if (r.StallAfterMinutes < 0) { text = "Desligada com o Recuperar se travar: fica no mapa, sem agir."; way = "Ver"; does = delegate { Raise(RecoveryClicked); }; }
            else if (r.Off) { text = "Desligada: fica no mapa, sem agir."; way = "Ligar"; does = delegate { Raise(ToggleClicked); }; }
            else if (lacks == "Falta a foto") text = "Sem a foto, esta reação fica de fora. O resto do fluxo roda.";
            else if (lacks == "Falta marcar o clique") { text = "Falta marcar onde ela clica. Até lá, ela fica de fora."; way = "Marcar"; does = OpenPointsMenu; }
            else if (lacks == "Falta o macro") { text = "Falta dizer qual macro ela roda. Até lá, ela fica de fora."; way = "Escolher"; does = delegate { Choose(ActChosen, "macro"); }; }
            else if (lacks.Length > 0) { text = "Falta o macro que roda depois. Sem ele, o fluxo não começa."; way = "Escolher"; does = next; }
            else if (at.NextMissing) { text = "O macro " + at.NextName + ", que roda depois, não está mais na Biblioteca. Sem ele, o fluxo não começa."; way = "Escolher outro"; does = next; }
            else if (!string.IsNullOrEmpty(at.RecoveryProblem)) { text = at.RecoveryProblem; if (r.StallAfterMinutes > 0) { way = "Ver"; does = delegate { Raise(RecoveryClicked); }; } }
            else if (r.IsBad) { text = BadWords(r); way = "Marcar"; does = OpenImageMenu; }
            else if (!string.IsNullOrEmpty(at.Blocked)) text = at.Blocked;
            else if (at.Twin.Length > 0) { text = "Esta foto também reconhece a tela de " + at.Twin + ". Marque um pedaço que só exista nesta."; way = "Marcar"; does = OpenImageMenu; }
            _note.Text = text;
            _note.Way = way;
            _noteDoes = does;
            _noteOn = text.Length > 0;
        }

        // ---- the picture ----

        private static string TriedKey(Reaction r) { return r.Id + "|" + r.Signature(); }

        // The answer of "Testar foto", over the picture, until it changes.
        public void ShowTried(Reaction r, string words, Tone tone)
        {
            if (_r == null || r == null || _r.Id != r.Id) return;
            _triedFor = words.Length == 0 ? "" : TriedKey(r);
            _tried = words;
            _triedTone = tone;
            FillMark(_r, _r.Images.Count > 1);
            Relayout();
        }

        public bool TestEnabled { get { return _test.Enabled; } set { _test.Enabled = value; } }

        private void FillMark(Reaction r, bool several)
        {
            string words;
            var tone = Tone.Quiet;
            if (!r.HasImage) words = "";
            else if (_tried.Length > 0) { words = _tried; tone = _triedTone; }
            else if (several) words = "vale qualquer uma";
            else if (r.IsBad) { words = "viu errado no último teste"; tone = Tone.Warn; }
            else if (r.IsChecked) { words = "conferida no último teste"; tone = Tone.Good; }
            else words = "ainda não conferida";
            _mark.Text = words;
            _mark.Font = _tried.Length > 0 ? Fonts.SmallBold : Fonts.Small;
            _markTone = tone;
            _tips.SetToolTip(_mark, "Quem confere é o Testar, no alto: ele olha a tela com o jogo aberto e marca as fotos que reconheceu." +
                                    (_lastTest.Length == 0 ? "" : "\nÚltimo teste: " + _lastTest));
            PaintMark();
        }
        internal string MarkTip { get { return _tips.GetToolTip(_mark); } }
        private Tone _markTone;
        private void PaintMark() { _mark.ForeColor = _markTone == Tone.Good ? T.SuccessInk : _markTone == Tone.Warn ? T.WarningInk : T.Muted; }

        public override void ApplyTheme(Theme t) { base.ApplyTheme(t); PaintMark(); }

        // ---- what it does ----

        private void FillActLine(Reaction r)
        {
            _actLineOn = r.Act == "clicks" || r.Act == "macro";
            if (!_actLineOn) return;
            if (r.Act == "macro")
            {
                string name = FlowWords.MacroName(r.Macro);
                bool has = name.Length > 0;
                _actLine.Set(Icons.Play, false, has ? name + ", uma vez" : "Falta escolher o macro", !has, has ? "Mudar" : "Escolher", has ? (Small ? "Editar" : "Editar passos") : "");
                _actLine.First.AccessibleName = has ? "Mudar o macro que a reação roda: " + name : "Escolher o macro que a reação roda";
                _actLine.Second.AccessibleName = "Editar os passos deste macro";
                _tips.SetToolTip(_actLine, has && !string.IsNullOrEmpty(ActMacroSub) ? name + " · " + ActMacroSub : "");
                return;
            }
            int n = r.Clicks == null ? 0 : r.Clicks.Count;
            string words = n == 0 ? "Falta marcar o clique" : r.Where == "all" ? "Clica no ponto gravado, mesmo se a foto mudar de lugar"
                         : n > 1 ? n + " cliques, nos pontos marcados" : ReactionPhoto.ClicksOutside(r) ? "Um clique, fora do recorte" : "Um clique, dentro do recorte";
            _actLine.Set(Icons.Cursor, true, words, n == 0, n == 0 ? "Marcar" : "Mudar", "");
            _actLine.First.AccessibleName = (n == 0 ? "Marcar" : "Mudar") + " onde ela clica";
            _tips.SetToolTip(_actLine, "");
        }

        private string WhyNotAct()
        {
            if (_r == null) return "";
            return _r.StallAfterMinutes > 0 ? "Com Recuperar se travar ligado, ela só olha e espera. Desligue em Mais opções."
                 : _r.StallAfterMinutes < 0 ? "Ela foi ensinada para recuperar quando travar: só olha e espera. Para outra coisa, crie outra reação."
                 : "Durante a recuperação ele só olha e clica. Nenhum macro roda.";
        }

        // ---- what comes after ----

        internal static int VerbOf(Reaction r) { return r.Then == "switch" ? 1 : r.Then == "back" ? 2 : r.Then == "stop" ? 3 : 0; }

        // What is chosen now, as one of its ways on.
        internal static string KeyOf(Reaction r, ReactionPlace at)
        {
            return r.Then == "back" ? "back:" + (r.BackTo ?? "") : r.Then == "switch" && r.Next != null && at.NextWatch ? "watch" : r.Then;
        }

        // 3.5: every way on where it lives: the macro of its node, what was
        // running (one looked for in any stage), the macro it passes to, the
        // places it may go back to.
        internal static List<ThenChoice> ThenChoices(Reaction r, ReactionPlace at)
        {
            var list = new List<ThenChoice>();
            Action<int, string, string> add = delegate(int verb, string key, string words) { list.Add(new ThenChoice { Verb = verb, Key = key, Words = words }); };
            bool waits = at.HereWatch && !at.Global;
            add(0, "continue", at.Global ? "O que estava rodando continua" : waits ? "Continua esperando" : "O macro segue de onde parou");
            // No start over for one looked for in any stage: which macro? (A
            // file with it is refused as damaged: Flow.Damage.) Nor in a wait:
            // nothing runs there. One kept from a macro that became a wait is
            // shown as it is (and changeable).
            if (!at.Global && !at.HereWatch) add(0, "restart", "O macro volta ao primeiro passo");
            else if (waits && r.Then == "restart") add(0, "restart", "Recomeça a esperar");
            add(1, "watch", "Só esperar a próxima tela");
            bool on = r.Then == "switch" && r.Next != null && !at.NextWatch;
            add(1, "switch", !on ? "Rodar um macro…" : at.NextName.Length == 0 ? "Falta escolher o macro" : at.TitleOf(r.Next.Id ?? "", at.NextName));
            foreach (var b in at.Backs) add(2, "back:" + b.Key, at.TitleOf(b.Key, b.Value));
            add(3, "stop", "O fluxo termina aqui");
            return list;
        }

        // The same in one list, for a box: "Volta · Etapa 1 · Entrar e andar".
        internal static List<KeyValuePair<string, string>> ThenOptions(Reaction r, ReactionPlace at, out int chosen)
        {
            return ThenOptions(r, at, out chosen, false);
        }

        // `plain`: without the macros' names, for a box too narrow for them whole.
        internal static List<KeyValuePair<string, string>> ThenOptions(Reaction r, ReactionPlace at, out int chosen, bool plain)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var c in ThenChoices(r, at))
            {
                string words = c.Verb == 3 ? Verbs[3] : Verbs[c.Verb] + " · " + (plain && c.Key == "switch" && at.NextName.Length > 0 && !at.NextWatch ? "outra etapa"
                             : plain && c.Verb == 2 ? (at.Places == null ? "uma etapa de antes" : at.Places.Short(c.Key.Substring(5))) : Lower(c.Words));
                list.Add(new KeyValuePair<string, string>(c.Key, words));
            }
            string now = KeyOf(r, at);
            chosen = Math.Max(0, list.FindIndex(x => x.Key == now));
            return list;
        }

        // What comes after, in the few words of a line ("volta · etapa 1 · Farm").
        internal static string ThenShort(Reaction r, ReactionPlace at)
        {
            int chosen;
            var list = ThenOptions(r, at, out chosen);
            return Lower(list[chosen].Value);
        }

        // What a verb chooses when it is pressed.
        private string FirstOf(int verb)
        {
            if (verb == 1) return _at != null && _at.Recovery ? "watch" : "switch";
            var c = _choices.Find(x => x.Verb == verb);
            return c == null ? null : c.Key;
        }

        private string WhyNotThen(int verb)
        {
            if (_r == null || verb == VerbOf(_r)) return "";
            if (_r.StallAfterMinutes != 0) return WhyNotAct();
            if (verb == 2 && !_choices.Exists(c => c.Verb == 2))
                return "Não há etapa antes desta. Para recomeçar, use Fica e escolha que o macro volta ao primeiro passo.";
            return "";
        }

        private void FillTo(Reaction r, int verb)
        {
            string now = KeyOf(r, _at), icon = FlowWords.Glyph(r, false);
            var own = _choices.FindAll(c => c.Verb == verb);
            var it = own.Find(c => c.Key == now) ?? (own.Count > 0 ? own[0] : null);
            _toOn = verb != 3 && own.Count > 1 && r.StallAfterMinutes == 0;
            _toLineOn = verb != 3 && !_toOn && it != null;
            if (it == null) return;
            if (_toOn)
            {
                bool lacks = verb == 1 && now == "switch" && FlowWords.Lacks(r) == "Falta o macro seguinte";
                _to.Icon = lacks ? Icons.Warning : icon;
                _to.Caption = it.Words;
                _to.AccessibleName = Verbs[verb] + ": " + it.Words + ". Mudar";
                _tips.SetToolTip(_to, it.Words + "\nClique para mudar");   // the whole name: a very long one is cut in the field
            }
            else _toLine.Set(icon, false, it.Words, false, "", "");
        }

        // ---- the menus: what each button opens ----

        private ContextMenuStrip NewMenu()
        {
            if (_menu != null) _menu.Dispose();
            _menu = AppMenu.Create(T);
            return _menu;
        }

        // What the verb's detail can be.
        internal void OpenToMenu()
        {
            if (_r == null || !_toOn) return;
            var m = NewMenu();
            int verb = VerbOf(_r);
            string now = KeyOf(_r, _at);
            if (verb == 1)
            {
                bool macro = now == "switch";
                if (macro) AppMenu.Add(m, _choices.Find(c => c.Key == "switch").Words, Icons.Next, delegate { }, true, false, true).Name = "now";
                if (!_at.Recovery) AppMenu.Add(m, macro ? "Outro macro…" : "Rodar um macro…", Icons.Play, delegate { Choose(ThenChosen, "switch"); }).Name = "switch";
                AppMenu.Add(m, "Só esperar a próxima tela", Icons.Clock, delegate { if (macro) Choose(ThenChosen, "watch"); }, true, false, !macro).Name = "watch";
            }
            else
                foreach (var c in _choices.FindAll(x => x.Verb == verb))
                {
                    string key = c.Key;
                    AppMenu.Add(m, c.Words, key == "continue" ? Icons.Repeat : key == "restart" ? Icons.Restart : Icons.Undo,
                                delegate { if (key != now) Choose(ThenChosen, key); }, true, false, key == now).Name = key;
                }
            m.MinimumSize = new Size(_to.Width, 0);
            AppMenu.Show(m, _to, new Point(0, _to.Height + P(3)), T);
        }

        // Trocar foto: from the photos of the round (or a round photographed
        // first), of the game now, or one more (any of them makes it act).
        internal void OpenImageMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            bool several = _r.Images.Count > 1;
            AddSources(m, several ? "Trocar esta, nas fotos da rodada" : "Escolher nas fotos da rodada", several ? "Trocar esta por uma do jogo agora" : "Tirar uma foto do jogo agora", delegate { Raise(PickClicked); });
            if (_r.HasImage)
            {
                AppMenu.Separator(m);
                bool one = _at != null && _at.Recovery && _r.Act == "clicks", room = !one && _r.Images.Count < Flow.MaxImagesPerReaction;
                AppMenu.Add(m, room ? "Mais uma foto (vale qualquer uma)" : one ? "Na recuperação, cada clique usa uma foto só" : "Já tem " + Flow.MaxImagesPerReaction + " fotos",
                            Icons.Plus, delegate { Raise(MoreClicked); }, room).Name = "more";
                if (several) AppMenu.Add(m, "Tirar esta foto", Icons.Trash, delegate { Raise(DropImageClicked); }, true, true).Name = "dropimage";
            }
            Control by = _r.HasImage ? (Control)_image : _preview;
            AppMenu.Show(m, by, new Point(0, by == _image ? _image.Height + P(4) : _preview.Height / 2), T);
        }

        // Where it clicks: marked on the photo it was cut from, or in the game.
        internal void OpenPointsMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            AddSources(m, "Marcar nas fotos da rodada", "Marcar no jogo agora", delegate { Raise(PointsClicked); }, true);
            AppMenu.Show(m, _actLine, new Point(_actLine.First.Right - m.PreferredSize.Width, _actLine.Height), T);
        }

        private void AddSources(ContextMenuStrip m, string pick, string live, Action chosen, bool points = false)
        {
            if (_hasRecording) AppMenu.Add(m, pick, Icons.Film, chosen).Name = "pick";
            AppMenu.Add(m, live, Icons.Photo, delegate { Raise(points ? LivePointsClicked : LiveClicked); }).Name = "live";
            if (!_hasRecording) AppMenu.Add(m, "Fotografar uma rodada para escolher", Icons.Film, chosen).Name = "record";
        }

        internal static readonly int[] ScoreChoices = { 70, 80, 85, 90, 95 };

        // How alike: the usual values, and any other (kept when the menu closes).
        internal void OpenScoreMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            int now = _r.MinScore;
            string id = _r.Id;
            foreach (int v in ScoreChoices)
            {
                int value = v;
                string words = v + "%" + (v == 70 ? "  tolerante" : v == ImageFind.DefaultMinScore ? "  padrão" : v == 95 ? "  exigente" : "");
                AppMenu.Add(m, words, "", delegate { if (value != now && MinScoreChosen != null) MinScoreChosen(value); }, true, false, v == now).Name = "s" + v;
            }
            AppMenu.Separator(m);
            var other = new ScoreOther(T, now);
            var host = new ToolStripControlHost(other) { Name = "other", AutoSize = false, Size = other.Size, Margin = new Padding(2, 3, 2, 4) };
            m.Items.Add(host);
            m.Closed += delegate(object s, ToolStripDropDownClosedEventArgs e)
            {
                int v = other.Box.Value;
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked || v == now || _r == null || _r.Id != id || MinScoreChosen == null) return;
                // After the menu is gone: the page is filled again.
                if (IsHandleCreated) BeginInvoke((Action)delegate { if (_r != null && _r.Id == id) MinScoreChosen(v); });
                else MinScoreChosen(v);
            };
            AppMenu.Show(m, _score, new Point(_score.Width - m.PreferredSize.Width, _score.Height + P(4)), T);
        }

        // "Outro valor", at the foot of the values' menu.
        internal sealed class ScoreOther : ThemedControl
        {
            public readonly Stepper Box = new Stepper { Minimum = StepFind.MinMinScore, Maximum = 99, Increment = 1, Suffix = "%" };

            public ScoreOther(Theme t, int value)
            {
                TabStop = false;
                T = t;
                Box.ApplyTheme(t);
                Box.AccessibleName = "Outro valor";
                Box.Value = value;
                Controls.Add(Box);
                Size = new Size(LogicalToDeviceUnits(210), LogicalToDeviceUnits(34));
                BackColor = t.Surface;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                int w = LogicalToDeviceUnits(100), h = LogicalToDeviceUnits(30);
                Box.Bounds = new Rectangle(Width - w - LogicalToDeviceUnits(6), (Height - h) / 2, w, h);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Draw.Text(Prep(e), "Outro valor", Fonts.Body, T.Text, new Rectangle(LogicalToDeviceUnits(12), 0, Box.Left - LogicalToDeviceUnits(12), Height), ContentAlignment.MiddleLeft);
            }
        }

        // ⋯: what is done with the reaction itself.
        internal void OpenMoreMenu()
        {
            if (_r == null) return;
            var m = NewMenu();
            if (PreviewClicked != null) AppMenu.Add(m, "Prévia a partir daqui", Icons.Eye, delegate { Raise(PreviewClicked); }, PreviewEnabled, false, false, "Ctrl+P").Name = "previewstep";
            if (_at.Number > 1) AppMenu.Add(m, _at.Global ? "Olhar antes das outras gerais" : "Olhar antes das outras daqui", Icons.Up, delegate { Raise(FirstClicked); }).Name = "first";
            if (_r.Act == "macro" && !string.IsNullOrEmpty(_r.Macro)) AppMenu.Add(m, "Editar os passos do macro", Icons.Pencil, delegate { Raise(EditMacroClicked); }).Name = "editmacro";
            if (PrepareShown) AppMenu.Add(m, PrepareSees ? NodeCard.SeesWords : "Preparar o jogo para ela…", Icons.Photo, delegate { Raise(PrepareClicked); }, PrepareEnabled).Name = "prepare";
            if (_r.StallAfterMinutes == 0)
                AppMenu.Add(m, _r.Off ? "Ligar esta reação" : "Desligar esta reação", _r.Off ? Icons.Eye : Icons.EyeOff, delegate { Raise(ToggleClicked); }).Name = "toggle";
            if (LineEndShown && !_at.Recovery && _r.StallAfterMinutes == 0) AppMenu.Add(m, LineEndCaption, Icons.Import, delegate { Raise(LineEndClicked); }).Name = "lineend";
            AppMenu.Separator(m);
            AppMenu.Add(m, "Tirar esta reação…", Icons.Trash, delegate { Raise(RemoveClicked); }, true, true).Name = "remove";
            var by = MoreAnchor ?? this;
            AppMenu.Show(m, by, new Point(by.Width - m.PreferredSize.Width, by == this ? P(4) : by.Height + P(4)), T);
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
            int full = P(Small ? 88 : 150), all = Put(width, full, false);
            // Too tall for the panel: the picture is what gives way, down to a
            // strip that still shows the cut.
            int photo = Room > 0 && all > Room ? Math.Max(P(68), full - (all - Room)) : full;
            return place ? Put(width, photo, true) : photo == full ? all : Put(width, photo, false);
        }

        private int Put(int width, int photo, bool place)
        {
            int pad = P(16), inner = Math.Max(P(160), width - pad * 2), y = 0, gap = P(Small ? 9 : 14), near = P(6), bh = P(30);
            bool has = _r != null && _r.HasImage, several = has && _r.Images.Count > 1, bad = _badBmp != null;
            // In a small window what is wrong takes the sentence's place.
            _sayOn = !(Small && _noteOn);
            if (_noteOn)
            {
                int side = bad ? P(80) : 0, h = _note.HeightFor(inner - side);
                if (place)
                {
                    _note.Bounds = new Rectangle(pad, y, inner - side, h);
                    if (bad) _badPic.Bounds = new Rectangle(pad + inner - P(72), y, P(72), P(42));
                }
                y += Math.Max(h, bad ? P(42) : 0) + gap - P(2);
            }
            if (_sayOn)
            {
                int h = _say.HeightFor(inner);
                if (place) _say.Bounds = new Rectangle(pad, y, inner, h);
                y += h + gap - P(4);
            }
            // The picture it waits for: which one, and how sure of it a test was.
            int cap = Draw.MeasureText(_whenCap.Text, _whenCap.Font, 0f).Width + P(6), row = P(20);
            int pills = several ? _which.NaturalWidth : 0, words = Draw.MeasureText(_mark.Text ?? "", _mark.Font, 0f).Width + P(4);
            int markX = cap + (several ? pills + P(8) : P(8));
            bool marks = has && markX + words <= inner;
            if (place)
            {
                _whenCap.Bounds = new Rectangle(pad, y, Math.Min(cap, inner), row);
                if (several) _which.Bounds = new Rectangle(pad + cap + P(2), y, pills, row);
                _mark.Bounds = new Rectangle(pad + inner - words, y, words, row);
            }
            y += row;
            // (No room beside it: on a line of its own.)
            bool under = has && !marks && !several;
            if (under) { if (place) _mark.Bounds = new Rectangle(pad, y, inner, row); y += row; }
            if (place) _mark.TextAlign = under ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
            y += P(3);
            int ph = has ? photo : Math.Min(photo, P(104));
            if (place) _preview.Bounds = new Rectangle(pad, y, inner, ph);
            y += ph;
            if (has)
            {
                y += P(8);
                foreach (var b in new[] { _image, _score, _test }) b.Inset = P(inner >= P(300) ? 11 : 7);
                int iw = _image.NaturalWidth, sw = _score.NaturalWidth, tw = _test.NaturalWidth, spare = inner - near * 2 - iw - sw - tw;
                if (spare >= 0)
                {
                    if (place)
                    {
                        int share = spare / 4;
                        iw += spare - share * 2; sw += share; tw += share;
                        _image.Bounds = new Rectangle(pad, y, iw, bh);
                        _score.Bounds = new Rectangle(pad + iw + near, y, sw, bh);
                        _test.Bounds = new Rectangle(pad + iw + near + sw + near, y, tw, bh);
                    }
                }
                else
                {
                    int half = (inner - near) / 2;
                    if (place)
                    {
                        _image.Bounds = new Rectangle(pad, y, inner, bh);
                        _score.Bounds = new Rectangle(pad, y + bh + near, half, bh);
                        _test.Bounds = new Rectangle(pad + half + near, y + bh + near, inner - near - half, bh);
                    }
                    y += bh + near;
                }
                y += bh;
            }
            y += gap;
            // What it does, and with what.
            if (place) { _actCap.Bounds = new Rectangle(pad, y, inner, P(16)); FitAct(inner); _act.Bounds = new Rectangle(pad, y + P(16) + near, inner, P(34)); }
            y += P(16) + near + P(34);
            if (_actLineOn)
            {
                int h = _actLine.HeightAt(inner + P(DetailLine.Outset));
                if (place) _actLine.Bounds = new Rectangle(pad, y + P(5), inner + P(DetailLine.Outset), h);
                y += P(5) + h;
            }
            y += gap - (_actLineOn ? P(2) : 0);
            // What comes after, and where that is.
            if (place) { _thenCap.Bounds = new Rectangle(pad, y, inner, P(16)); _then.Bounds = new Rectangle(pad, y + P(16) + near, inner, P(34)); }
            y += P(16) + near + P(34);
            if (_toOn)
            {
                int h = Math.Max(P(36), _to.HeightAt(inner));
                if (place) _to.Bounds = new Rectangle(pad, y + near, inner, h);
                y += near + h;
            }
            else if (_toLineOn)
            {
                int h = _toLine.HeightAt(inner + P(DetailLine.Outset));
                if (place) _toLine.Bounds = new Rectangle(pad, y + P(5), inner + P(DetailLine.Outset), h);
                y += P(5) + h;
            }
            y += Small ? P(7) : P(13);
            if (!Small)
            {
                if (place) _line.Bounds = new Rectangle(pad, y, inner, 1);
                y += 1 + P(9);
            }
            int side2 = P(MoreRow.Outset);
            if (place)
            {
                _advanced.Bounds = new Rectangle(pad - side2, y, inner + side2 * 2, _advanced.HeightNow);
                Show(_note, _noteOn); Show(_badPic, _noteOn && bad); Show(_say, _sayOn);
                Show(_which, several); Show(_mark, has && (marks || under));
                Show(_image, has); Show(_score, has); Show(_test, has);
                Show(_actLine, _actLineOn); Show(_to, _toOn); Show(_toLine, _toLineOn); Show(_line, !Small);
            }
            return y + _advanced.HeightNow + P(8);
        }

        private static void Show(Control c, bool on) { if (c.Visible != on) c.Visible = on; }

        // The three ways whole: "Rodar macro" says "Macro" in a panel too
        // narrow for it (the line under it names it anyway).
        private void FitAct(int room)
        {
            _act.Items[1] = "Rodar macro";
            int w = P(8) + P(2) * Math.Max(0, _act.Items.Count - 1) + P(2);
            foreach (var it in _act.Items) w += Draw.MeasureText(it, Fonts.Control, 0f).Width + Dp.Of(_act, _act.ItemPadding) * 2;
            if (w > room) _act.Items[1] = "Macro";
            _act.Invalidate();
        }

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

        // The reaction's picture, as every small one of it is drawn
        // (ReactionPhoto), and where it came from. Without one, the way to
        // choose it.
        internal sealed class PreviewBox : ThemedControl
        {
            private Bitmap _whole, _piece;      // the screen it was cut from, and the cut
            private RectangleF _cut;
            private List<PointF> _clicks = new List<PointF>();
            private float _aspect;
            private string _tag = "";
            private bool _down;
            private Reaction _lastR;
            private Pixels _lastPhoto;
            private int _lastMs;

            // Brought near the cut (a small one), or the whole screen.
            public bool Near;
            // Only to be looked at: with no picture, says so and offers nothing.
            public bool Quiet;
            // 3.3.3: the tag of a picture shown alone, when the window knows
            // better ("tirada do jogo agora"); null: the usual one.
            internal string ForceTag;

            public PreviewBox() { SetStyle(ControlStyles.Selectable, true); TabStop = false; AccessibleRole = AccessibleRole.Graphic; }

            internal string Tag2 { get { return _tag; } }
            // 3.5.2: which of its pictures is shown (the first: 0), and how many.
            public int Shown;
            internal int ShownIndex { get; private set; }
            internal int ImageCount { get; private set; }
            internal bool FromRecording { get; private set; }
            // The shape of what is drawn (for the tests): the box's own with the
            // whole screen, the cut's with nothing else.
            internal double PictureAspect
            {
                get { return _whole != null ? Width / (double)Math.Max(1, Height) : _piece == null ? 0 : _piece.Width / (double)_piece.Height; }
            }

            public void ShowAt(int index)
            {
                Shown = index;
                if (_lastR != null) Set(_lastR, _lastPhoto, _lastMs);
            }

            private void Drop(ref Bitmap b) { if (b != null) { b.Dispose(); b = null; } }

            public void Set(Reaction r, Pixels photo, int photoMs)
            {
                bool samePhoto = ReferenceEquals(photo, _lastPhoto);
                _lastR = r;
                _lastPhoto = photo;
                _lastMs = photoMs;
                Drop(ref _piece);
                _tag = "";
                FromRecording = false;
                ImageCount = r.Images == null ? 0 : r.Images.Count;
                ShownIndex = ImageCount == 0 ? 0 : Math.Max(0, Math.Min(Shown, ImageCount - 1));
                var im = r.HasImage ? r.Images[ShownIndex] : null;
                _cut = ReactionPhoto.CutOf(im);
                _clicks = im == null ? new List<PointF>() : ReactionPhoto.ClicksOf(r);
                _aspect = im == null || im.RefH <= 0 ? 0 : im.RefW / (float)im.RefH;
                // The recording's photo is where the first picture was cut.
                FromRecording = im != null && ShownIndex == 0 && photo != null && photo.Width == im.RefW && photo.Height == im.RefH;
                if (!FromRecording || !samePhoto) Drop(ref _whole);
                if (FromRecording && _whole == null) _whole = Smaller(photo, LogicalToDeviceUnits(960));
                if (im != null)
                {
                    var px = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
                    if (px != null) _piece = px.ToBitmap();
                    // Cut from a round that is not here any more (replaced,
                    // deleted), or one picture more: only the cut was kept.
                    _tag = FromRecording ? MainForm.TakeClock(photoMs) + " da rodada" : ForceTag != null ? ForceTag
                         : string.IsNullOrEmpty(r.SourceRecording) && ShownIndex == 0 ? "tirada do jogo" : "só o recorte ficou guardado";
                }
                Invalidate();
            }

            // The screen at a size good for the panel: scaled at each paint, a
            // whole one was slow to draw.
            private static Bitmap Smaller(Pixels photo, int width)
            {
                var whole = photo.ToBitmap();
                if (whole.Width <= width) return whole;
                using (whole)
                {
                    var b = new Bitmap(width, Math.Max(1, (int)Math.Round(whole.Height * (double)width / whole.Width)), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(whole, new Rectangle(0, 0, b.Width, b.Height));
                    }
                    return b;
                }
            }

            private bool Missing { get { return _lastR != null && !_lastR.HasImage; } }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && Missing && !Quiet) { _down = true; Focus(); Invalidate(); }
                base.OnMouseDown(e);
            }
            protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (TabStop && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
                {
                    if (!KeyRepeat) OnClick(EventArgs.Empty);
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            private int S(int v) { return LogicalToDeviceUnits(v); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                float k = S(100) / 100f;
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                if (_whole == null && _piece == null) { PaintNone(g, box, k); return; }
                ReactionPhoto.Paint(g, T, new Rectangle(0, 0, Width, Height), S(9), k, _whole, _piece, _cut, _clicks, _aspect, Near, false, Height >= S(60));
                Draw.StrokeRounded(g, box, S(9), ShowsFocus ? Color.FromArgb(190, T.Accent) : T.Border, 1f);
                if (_tag.Length == 0 || Width < S(150)) return;
                var size = Draw.MeasureText(_tag, Fonts.Small, 0f);
                var tag = new Rectangle(S(6), Height - S(6) - S(18), size.Width + S(14), S(18));
                Draw.FillRounded(g, tag, S(5), Color.FromArgb(200, 11, 16, 18));
                Draw.Text(g, _tag, Fonts.Small, Color.White, tag, ContentAlignment.MiddleCenter);
            }

            private void PaintNone(Graphics g, Rectangle box, float k)
            {
                if (Quiet) { ReactionPhoto.PaintMissing(g, T, box, S(9), k, Fonts.Heading); return; }
                using (var path = Draw.Rounded(box, S(9)))
                {
                    using (var b = new SolidBrush(_down ? Theme.Darken(T.Input, 0.12) : Hover ? Theme.Blend(T.Input, T.Accent, 0.08) : T.Input)) g.FillPath(b, path);
                    using (var pen = new Pen(ShowsFocus || Hover ? T.AccentInk : Theme.Blend(T.Border, T.Text, 0.2), Math.Max(1f, 1.4f * k)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
                }
                int icon = S(22), y = Height / 2 - S(32);
                Icons.Paint(g, Icons.Photo, new Rectangle((Width - icon) / 2, y, icon, icon), T.AccentInk);
                Draw.Text(g, "Escolher a foto", Fonts.Control, T.Text, new Rectangle(0, y + icon + S(4), Width, S(20)), ContentAlignment.MiddleCenter);
                Draw.Text(g, "A tela que ela deve reconhecer", Fonts.Small, T.Muted, new Rectangle(0, y + icon + S(24), Width, S(18)), ContentAlignment.MiddleCenter);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { Drop(ref _whole); Drop(ref _piece); }
                base.Dispose(disposing);
            }
        }
    }

    // 3.5.2: a reaction as its card shows it, small: its picture (the photo
    // around the cut, when the recording is here), its name and where it is.
    // For the question that removes it (it showed an icon of a photo).
    internal sealed class ReactionSummary : ThemedControl
    {
        private readonly ReactionCard.PreviewBox _pic = new ReactionCard.PreviewBox { Near = true, Quiet = true };
        private readonly TextLabel _name = new TextLabel { Font = Fonts.Caption };
        private readonly TextLabel _where = new TextLabel { Font = Fonts.Small, Wrap = true, Muted = true };

        public ReactionSummary(Reaction r, Pixels photo, int photoMs, string name, string where)
        {
            TabStop = false;
            _pic.Set(r, photo, photoMs);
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
