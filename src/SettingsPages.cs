using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // The five settings topics, each a page of the rail (they were the tabs
    // of a dialog with Salvar and Cancelar up to 2.9). Every change is saved
    // the moment it is made. The checks Salvar used to make (a repeated key,
    // a key Windows or another program holds, the Vigia with no detector,
    // the key sent into the game) now happen on the field: a refused change
    // is put back, the previous value keeps working, and the reason shows
    // right under the card.
    internal abstract class SettingsPage : PageBase
    {
        protected readonly NoticeLabel Notice = new NoticeLabel();
        protected bool Syncing;
        private readonly Timer _saveTimer = new Timer { Interval = 400 };

        protected Settings S { get { return Host.Settings; } }

        protected SettingsPage(IPageHost host, string key, string title, string subtitle)
            : base(host, key, title, subtitle, true)
        {
            Content.Controls.Add(Notice);
            _saveTimer.Tick += delegate { _saveTimer.Stop(); SaveNow(); };
        }

        // The page's content: max 660 wide, like the approved design.
        // The whole width: capped at 660, the cards left a margin on the right
        // four times the one on the left.
        protected int CardWidth { get { return Inner; } }
        // 3.5.16: enlarged, the settings stay a form's width, centred.
        protected override int MaxContent { get { return 760; } }

        protected void Say(string message)
        {
            Notice.Text = message ?? "";
            Notice.Visible = !string.IsNullOrEmpty(message);
            Relayout();
            if (Notice.Visible) Reveal(Notice);
        }

        // Saves now; a slider saves once it stops moving (see Changed).
        protected bool SaveNow()
        {
            _saveTimer.Stop();
            string error;
            if (Host.SaveSettings(out error)) return true;
            Say("Não consegui salvar as configurações: " + (error ?? "erro desconhecido") + ". A mudança vale até fechar o app.");
            return false;
        }

        protected void Changed(bool soon)
        {
            if (soon) { _saveTimer.Stop(); _saveTimer.Start(); }
            else SaveNow();
        }

        public override void LeavePage()
        {
            if (_saveTimer.Enabled) SaveNow();
        }

        public override void EnterPage()
        {
            Syncing = true;
            try { Load(); }
            finally { Syncing = false; }
            Say(OpeningNote());
        }

        protected abstract void Load();

        // What the page has to say as it opens, about the settings as they
        // are (null: nothing).
        protected virtual string OpeningNote() { return null; }

        // Places the notice under `after`, returns the next free y.
        protected int PlaceNotice(int y)
        {
            if (!Notice.Visible) return y;
            int w = CardWidth - P(8);
            int h = Draw.MeasureWrappedHeight(Notice.Text, Notice.Font, w) + P(2);
            Notice.Bounds = new Rectangle(PadX + P(4), y + P(8), w, h);
            return Notice.Bottom;
        }

        protected int PlaceHeader()
        {
            Header.Bounds = new Rectangle(PadX, P(14), CardWidth, P(50));
            return Header.Bottom + P(10);
        }

        protected TextLabel Foot(string text)
        {
            var l = new TextLabel { Text = text, Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted", Halo = true };   // on the photo (3.5.15, I14)
            Content.Controls.Add(l);
            return l;
        }

        protected int PlaceFoot(TextLabel l, int y)
        {
            int w = CardWidth - P(8);
            int h = Draw.MeasureWrappedHeight(l.Text, l.Font, w) + P(2);
            l.Bounds = new Rectangle(PadX + P(4), y + P(10), w, h);
            return l.Bottom;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _saveTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    // --- Teclas -------------------------------------------------------------

    internal class KeysPage : SettingsPage
    {
        private readonly RowCard _card = new RowCard();
        private readonly HotkeyCapture _record = new HotkeyCapture();
        private readonly HotkeyCapture _play = new HotkeyCapture();
        private readonly HotkeyCapture _play2 = new HotkeyCapture();
        private readonly TextLabel _foot;

        public KeysPage(IPageHost host) : base(host, "teclas", "Teclas", "Atalhos globais: funcionam mesmo com o jogo em foco.")
        {
            Content.Controls.Add(_card);
            _card.Add("Gravar / parar gravação", "Aperte uma vez para começar, outra para parar", _record, 160, 32);
            _card.Add("Rodar / parar a 1ª automação", "Começa a repetir; aperte de novo para parar", _play, 160, 32);
            _card.Add("Rodar / parar a 2ª automação", "Só funciona quando existe uma segunda vaga", _play2, 160, 32);
            _foot = Foot("Clique no campo e pressione a tecla que quiser. Uma combinação (Ctrl + F8) evita disparo sem querer, bom contra gato no teclado. Backspace apaga.\n\n" +
                         "Com qualquer macro rodando, a tecla de GRAVAR para TUDO: é a saída quando o mouse está ocupado pelo macro e você não alcança nenhum botão.\n\n" +
                         "A tecla nova vale assim que você a escolhe. Com esta página na frente as teclas descansam, para você poder escolher; " +
                         "no jogo elas funcionam. Se ela repetir outra ação ou estiver reservada pelo Windows, o aviso aparece aqui e a anterior continua valendo.");
            _record.ValueChanged += delegate { OnKey(_record); };
            _play.ValueChanged += delegate { OnKey(_play); };
            _play2.ValueChanged += delegate { OnKey(_play2); };
        }

        protected override void Load()
        {
            _record.Value = Copy(S.RecordKey);
            _play.Value = Copy(S.PlayKey);
            _play2.Value = Copy(S.PlayKey2);
        }

        private static Hotkey Copy(Hotkey h) { return h == null ? new Hotkey() : new Hotkey { Modifiers = h.Modifiers, Key = h.Key }; }

        private static bool Same(Hotkey a, Hotkey b) { return a != null && b != null && a.IsBound && b.IsBound && a.SameAs(b); }

        // Null when `candidate` may take the place of the field's key.
        internal static string Problem(Settings s, bool twoSlots, int which, Hotkey candidate, Func<Hotkey, bool> canRegister)
        {
            Hotkey record = which == 0 ? candidate : s.RecordKey;
            Hotkey play = which == 1 ? candidate : s.PlayKey;
            Hotkey play2 = which == 2 ? candidate : s.PlayKey2;
            if (which == 0 && (candidate == null || !candidate.IsBound))
                return "A tecla de gravar também é a parada de emergência dos macros que controlam o mouse, e não pode ficar vazia.";
            // Only the pairs the new key is part of: an old clash between
            // two other keys (F8 twice, set with one slot, then a second
            // slot opened) refused a change to a third one, naming the clash.
            if (which != 2 && Same(record, play))
                return "Gravar e rodar a 1ª automação ficariam com a mesma tecla. Escolha teclas diferentes para cada ação.";
            // The second key only counts with a second slot (it is not
            // registered otherwise), as before.
            if (twoSlots && which != 1 && Same(record, play2))
                return "Gravar e rodar a 2ª automação ficariam com a mesma tecla. A tecla de emergência precisa ser diferente.";
            if (twoSlots && which != 0 && Same(play, play2))
                return "As duas automações ficariam com a mesma tecla de rodar. Escolha uma tecla diferente para cada vaga.";
            // The key the Vigia sends to the game (Se travar) would work the
            // app itself if it were also one of its global keys.
            if (candidate != null && candidate.IsBound && s.GuardAction == 1 && s.RecoverHotkey != null && s.RecoverHotkey.IsBound &&
                s.RecoverHotkey.SameAs(candidate))
                return "Essa é a tecla que o Vigia envia ao jogo (página Se travar): presa ao MacroTouch, ela acionaria o próprio app. Escolha outra.";
            if (candidate != null && candidate.IsBound && (which != 2 || twoSlots) && !canRegister(candidate))
                return "A tecla " + candidate.Display() + " já está reservada pelo Windows ou por outro programa.";
            return null;
        }

        private void OnKey(HotkeyCapture field)
        {
            if (Syncing) return;
            int which = field == _record ? 0 : field == _play ? 1 : 2;
            Hotkey before = which == 0 ? S.RecordKey : which == 1 ? S.PlayKey : S.PlayKey2;
            var candidate = Copy(field.Value);
            string problem = Problem(S, Host.TwoSlots, which, candidate, Host.CanRegister);
            if (problem != null)
            {
                Syncing = true; field.Value = Copy(before); Syncing = false;
                field.Stay();
                Say(problem + " A anterior (" + (before != null ? before.Display() : "nenhuma") + ") continua valendo.");
                return;
            }
            // Keys people type or play with, and the shortcuts of Windows and of
            // most programs: taken, they stop working everywhere while the app
            // is open. The app says so and lets the person decide.
            string title = null, warning = null;
            if (Hotkey.TakesTypingKey(candidate))
            {
                title = "Tecla de digitação";
                // With Shift it is the capital letter or the symbol that can no
                // longer be typed: "sozinha" would describe another key.
                string subject = candidate.Modifiers == 0 ? "A tecla " + candidate.Display() + " sozinha"
                                                          : "A combinação " + candidate.Display();
                warning = subject + " fica presa ao MacroTouch em todos os programas " +
                          "enquanto ele estiver aberto: não dá para digitá-la (nem no chat do jogo) nem usá-la no jogo. " +
                          "Prefira F1 a F12, Pause ou Scroll Lock.";
            }
            else
            {
                string use = Hotkey.SystemUse(candidate);
                if (use != null)
                {
                    title = "Atalho em uso";
                    warning = use + " Presa ao MacroTouch, a combinação para de funcionar em todos os programas enquanto ele " +
                              "estiver aberto. Prefira F1 a F12, Pause ou Scroll Lock.";
                }
            }
            if (warning != null)
            {
                int c = Host.Ask(title, warning,
                    new[] { "Trocar a tecla", "Usar mesmo assim" }, new[] { ButtonRole.Accent, ButtonRole.Ghost });
                if (c != 1)
                {
                    Syncing = true; field.Value = Copy(before); Syncing = false;
                    field.Stay();
                    Say(null);
                    field.Focus();
                    field.StartCapture();   // "Trocar a tecla": the next key pressed is the new one
                    return;
                }
            }
            if (which == 0) S.RecordKey = candidate;
            else if (which == 1) S.PlayKey = candidate;
            else S.PlayKey2 = candidate;
            if (SaveNow()) Say(null);
        }

        protected override int Arrange()
        {
            int y = PlaceHeader();
            _card.Location = new Point(PadX, y);
            y += _card.Arrange(CardWidth);
            y = PlaceNotice(y);
            y = PlaceFoot(_foot, y);
            return y + P(16);
        }
    }

    // --- Ao rodar -------------------------------------------------------------

    internal class PlaybackPage : SettingsPage
    {
        private static readonly int[] Countdowns = { 0, 3, 5, 10 };
        private readonly RowCard _card = new RowCard();
        private readonly Dropdown _countdown = new Dropdown();
        private readonly Stepper _jitterPx = new Stepper { Minimum = 0, Maximum = 30 };
        private readonly Stepper _jitterPct = new Stepper { Minimum = 0, Maximum = 50 };
        private readonly ToggleSwitch _path = new ToggleSwitch();
        private readonly TextLabel _foot;
        // 3.3: the flows' recordings (Gravar uma rodada).
        private readonly TextLabel _recHead;
        private readonly RowCard _recs = new RowCard();
        private readonly Segmented _keep = new Segmented { ItemPadding = 10 };
        private readonly TextLabel _maxValue = new TextLabel { Font = Fonts.Body, TextAlign = ContentAlignment.MiddleRight, Text = "20 minutos" };
        private readonly ClearPanel _stored = new ClearPanel();
        private readonly TextLabel _storedSize = new TextLabel { Font = Fonts.Body, TextAlign = ContentAlignment.MiddleRight };
        private readonly IconButton _openDir = new IconButton { Icon = Icons.Folder, Caption = "Abrir a pasta", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _deleteAll = new IconButton { Icon = Icons.Trash, Caption = "Apagar todas", Role = ButtonRole.DangerOutline, CaptionFont = Fonts.Control };
        private readonly SettingRow _storedRow;
        private readonly TextLabel _recFoot;

        public PlaybackPage(IPageHost host) : base(host, "aorodar", "Ao rodar", "Como o macro se comporta enquanto repete.")
        {
            Content.Controls.Add(_card);
            _countdown.SetItems("Desligada", "3 segundos", "5 segundos", "10 segundos");
            _card.Add("Contagem regressiva", "Tempo pra trocar de janela antes de começar", _countdown, 150, 30);
            _card.Add("Variar a posição (px)", "Cada clique cai até tantos pixels ao lado do ponto gravado", _jitterPx, 96, 30);
            _card.Add("Variar o tempo (%)", "Cada pausa estica ou encurta até essa porcentagem", _jitterPct, 96, 30);
            _card.Add("Mover o mouse pelo caminho gravado", "Só na tela do PC. Desligado, o cursor pula direto para cada ponto", _path, 40, 20);
            _foot = Foot("As variações tiram a regularidade de robô dos cliques. Não são garantia contra detecção; removem só os padrões mais óbvios.");
            _countdown.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.CountdownSec = Countdowns[Math.Max(0, Math.Min(Countdowns.Length - 1, _countdown.SelectedIndex))];
                Changed(false);
            };
            _jitterPx.ValueChanged += delegate { if (Syncing) return; S.JitterPx = _jitterPx.Value; Changed(true); };
            _jitterPct.ValueChanged += delegate { if (Syncing) return; S.JitterPercent = _jitterPct.Value; Changed(true); };
            _path.CheckedChanged += delegate { if (Syncing) return; S.FollowPath = _path.Checked; Changed(false); };

            _recHead = new TextLabel { Text = "GRAVAÇÕES", Font = Fonts.Eyebrow, Muted = true, Tag = "muted", Halo = true };
            Content.Controls.Add(_recHead);
            Content.Controls.Add(_recs);
            _keep.SetItems("7 dias", "30 dias", "Nunca");
            _keep.FitWidth();   // its own width (a row keeps a fitted one)
            _recs.Add("Apagar gravações sem uso há", "Vale para gravações de macros e fluxos que você não abriu nesse período.", _keep, 230, 30);
            _recs.Add("Duração máxima de uma gravação", "Até 1 foto por segundo, só da janela do jogo; a gravação para sozinha aí. Numa janela de 1366×728, cerca de 180 MB.", _maxValue, 96, 30);
            _stored.Controls.Add(_storedSize);
            _stored.Controls.Add(_openDir);
            _stored.Controls.Add(_deleteAll);
            _storedRow = _recs.Add("Guardadas agora", "Nenhuma gravação guardada.", _stored, 360, 32);
            _recFoot = Foot("Apagar remove as gravações de macros e fluxos. Fotos de referência já escolhidas e imagens das reações continuam salvas.");
            _keep.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.RecordingKeepDays = _keep.SelectedIndex == 1 ? 30 : _keep.SelectedIndex == 2 ? 0 : 7;
                Changed(false);
            };
            _openDir.Click += delegate { RoundRecordings.OpenFolder(); };
            _deleteAll.Click += delegate { DeleteAllRecordings(); };
        }

        protected override void Load()
        {
            _countdown.SelectedIndex = Math.Max(0, Array.IndexOf(Countdowns, S.CountdownSec));
            _jitterPx.Value = Math.Min(30, Math.Max(0, S.JitterPx));
            _jitterPct.Value = Math.Min(50, Math.Max(0, S.JitterPercent));
            _path.Checked = S.FollowPath;
            _keep.SelectedIndex = S.RecordingKeepDays == 30 ? 1 : S.RecordingKeepDays == 0 ? 2 : 0;
            ShowStored();
        }

        // What the recordings take now, and whose they are.
        private void ShowStored()
        {
            int count;
            long bytes;
            _storedRow.Desc.Text = RoundRecordings.Summary(out count, out bytes);
            _storedSize.Text = bytes < 0 ? "—" : RoundRecorder.SizeText(bytes);
            _deleteAll.Enabled = count > 0;
            Relayout();
        }

        private void DeleteAllRecordings()
        {
            int count;
            long bytes;
            RoundRecordings.Summary(out count, out bytes);
            if (count <= 0) { ShowStored(); return; }
            int c = Host.Ask(new ChoiceSpec
            {
                Context = "Gravações",
                Title = "Apagar todas as gravações?",
                Message = (count == 1 ? "A gravação" : "As " + count + " gravações") +
                          (bytes < 0 ? "" : " (" + RoundRecorder.SizeText(bytes) + ")") +
                          (count == 1 ? " será apagada" : " serão apagadas") + " **sem Lixeira**. " +
                          "Isso inclui as fotos das gravações de macros e fluxos. As reações continuam com suas imagens e as fotos de referência já escolhidas ficam salvas.",
                Buttons = new[] { "Cancelar", "Apagar todas" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                ButtonIcons = new[] { "", Icons.Trash }
            });
            if (c != 1) return;
            int gone = RoundRecordings.DeleteAll(null);
            string problem = RoundRecordings.LastError;
            ShowStored();
            int left;
            long rest;
            RoundRecordings.Summary(out left, out rest);
            Say(left == 0 && problem == null ? (gone == 1 ? "1 gravação apagada." : gone + " gravações apagadas.")
                : "Apaguei " + gone + ". " + (left > 0 ? "Ainda há " + left + " na pasta. " : "Não consegui confirmar a exclusão completa. ") +
                  "Feche arquivos em uso e tente novamente." + (problem == null ? "" : " " + problem));
        }

        protected override int Arrange()
        {
            int y = PlaceHeader();
            _card.Location = new Point(PadX, y);
            y += _card.Arrange(CardWidth);
            y = PlaceNotice(y);
            y = PlaceFoot(_foot, y);
            _recHead.Bounds = new Rectangle(PadX + P(4), y + P(18), CardWidth - P(8), P(16));
            y = _recHead.Bottom + P(8);
            _recs.Location = new Point(PadX, y);
            y += _recs.Arrange(CardWidth);
            // The size and the two buttons, inside the row's box.
            int bw = _openDir.NaturalWidth, dw = _deleteAll.NaturalWidth, gap = P(6);   // in their own font: the size keeps its room
            _deleteAll.Bounds = new Rectangle(_stored.Width - dw, 0, dw, _stored.Height);
            _openDir.Bounds = new Rectangle(_deleteAll.Left - gap - bw, 0, bw, _stored.Height);
            _storedSize.Bounds = new Rectangle(0, 0, Math.Max(P(20), _openDir.Left - gap), _stored.Height);
            y = PlaceFoot(_recFoot, y);
            return y + P(16);
        }
    }

    // --- Se travar ------------------------------------------------------------

    internal class GuardPage : SettingsPage
    {
        private readonly TextLabel _intro;
        private readonly RowCard _card = new RowCard();
        private readonly RowCard _detail = new RowCard();
        private readonly ToggleSwitch _watchdog = new ToggleSwitch();
        private readonly ToggleSwitch _guard = new ToggleSwitch();
        private readonly Stepper _frozen = new Stepper { Minimum = 0, Maximum = 120 };
        private readonly ToggleSwitch _anchor = new ToggleSwitch();
        private readonly Dropdown _action = new Dropdown();
        private readonly HotkeyCapture _recover = new HotkeyCapture { EscapeCancels = false, DeleteClears = false, TabMovesFocus = false };

        public GuardPage(IPageHost host) : base(host, "setravar", "Se travar", "O que acontece quando o alvo some ou o macro trava.")
        {
            _intro = Foot("A proteção do alvo é obrigatória na Tela do PC. O Vigia abaixo usa dois detectores opcionais para perceber travamentos; nenhum deles clica em nada.");
            Content.Controls.Add(_card);
            Content.Controls.Add(_detail);
            _card.Add("Pausar se o alvo ficar indisponível", "Na Tela do PC fica sempre ligado: pausa se a janela fechar, sair da frente ou não puder ser confirmada", _watchdog, 40, 20);
            _card.Add("Perceber que o macro travou", "Desligado, o macro roda até você mandar parar", _guard, 40, 20);
            _detail.Add("Perceber que a tela parou (min)", "Olha a tela inteira; vale no emulador. 0 desliga", _frozen, 96, 30);
            _detail.Add("Perceber que os pontos sumiram", "Olha embaixo de cada clique e aprende sozinho. Só na tela do PC", _anchor, 40, 20);
            _action.SetItems("Parar o macro", "Tentar a tecla, depois parar");
            _detail.Add("Quando isso acontecer", "A tecla é digitada dentro do jogo, então é escolha sua", _action, 200, 30);
            _detail.Add("Tecla a tentar", "A que fecha o que abriu no seu jogo", _recover, 160, 32);

            _watchdog.CheckedChanged += delegate { if (Syncing) return; S.Watchdog = _watchdog.Checked; Changed(false); };
            _guard.CheckedChanged += delegate { if (!Syncing) OnGuard(); };
            _frozen.ValueChanged += delegate { if (!Syncing) OnFrozen(); };
            _anchor.CheckedChanged += delegate { if (!Syncing) OnAnchor(); };
            _action.SelectedIndexChanged += delegate { if (!Syncing) OnAction(); };
            _recover.ValueChanged += delegate { if (!Syncing) OnRecover(); };
        }

        protected override void Load()
        {
            _watchdog.Checked = S.Watchdog;
            _guard.Checked = S.GuardWatch;
            _frozen.Value = S.FrozenMinutes;
            _anchor.Checked = S.AnchorWatch;
            _action.SelectedIndex = S.GuardAction;
            _recover.Value = S.RecoverHotkey ?? new Hotkey();
            SyncGuardUi();
        }

        // A key kept from before that is one of the app's own is never sent
        // (MainForm.RecoverKeyToSend); said on opening, nothing changed by itself.
        protected override string OpeningNote()
        {
            string mine = S.GuardWatch && S.GuardAction == 1 ? S.GlobalKeyOf(S.RecoverHotkey, Host.TwoSlots) : null;
            return mine == null ? null
                : "A tecla " + S.RecoverHotkey.Display() + " é a de " + mine + " do MacroTouch: o Vigia não a envia ao jogo " +
                  "(ela acionaria o próprio app). Escolha outra em \"Tecla a tentar\".";
        }

        private void SyncGuardUi()
        {
            _detail.Visible = _guard.Checked;
            _recover.Enabled = _action.SelectedIndex == 1;
            Relayout();
        }

        private void Put(Action a) { Syncing = true; try { a(); } finally { Syncing = false; } }

        // The Vigia needs at least one of its two detectors: turned on with
        // both off, "a tela parou" comes back at its usual 10 minutes.
        private void OnGuard()
        {
            S.GuardWatch = _guard.Checked;
            string note = null;
            if (S.GuardWatch && S.FrozenMinutes <= 0 && !S.AnchorWatch)
            {
                S.FrozenMinutes = 10;
                Put(delegate { _frozen.Value = 10; });
                note = "Liguei \"a tela parou\" em 10 min: o Vigia precisa de pelo menos um detector.";
            }
            // A key kept from before (2.9 checked it only on Salvar with the
            // Vigia on) may be one the game cannot receive.
            if (S.GuardWatch)
            {
                string key = UsableRecoverKey();
                if (key != null) note = note == null ? key : note + " " + key;
            }
            SyncGuardUi();
            if (SaveNow()) Say(note);
        }

        private const string LastDetector = "Com o Vigia ligado, pelo menos um detector fica ligado. Para não vigiar nada, desligue \"Perceber que o macro travou\".";

        private void OnFrozen()
        {
            if (S.GuardWatch && _frozen.Value <= 0 && !S.AnchorWatch)
            {
                int back = Math.Max(1, S.FrozenMinutes);
                Put(delegate { _frozen.Value = back; });
                Say(LastDetector);
                return;
            }
            S.FrozenMinutes = _frozen.Value;
            Say(null);
            Changed(true);
        }

        private void OnAnchor()
        {
            if (S.GuardWatch && !_anchor.Checked && S.FrozenMinutes <= 0)
            {
                Put(delegate { _anchor.Checked = true; });
                Say(LastDetector);
                return;
            }
            S.AnchorWatch = _anchor.Checked;
            if (SaveNow()) Say(null);
        }

        private void OnAction()
        {
            S.GuardAction = _action.SelectedIndex;
            string note = UsableRecoverKey();
            SyncGuardUi();
            if (SaveNow()) Say(note);
        }

        // With "tentar a tecla", the key has to be one the game can receive:
        // an empty one, or one kept from before that cannot be sent, becomes
        // Escape, and the note says so. Null when nothing changed.
        private string UsableRecoverKey()
        {
            if (S.GuardAction != 1) return null;
            string mine = S.GlobalKeyOf(S.RecoverHotkey, Host.TwoSlots);
            if (RecoverProblem(S.RecoverHotkey, 1) == null && mine == null) return null;
            bool had = S.RecoverHotkey != null && S.RecoverHotkey.IsBound;
            string before = had ? S.RecoverHotkey.Display() : null;
            string why = mine != null ? "A tecla " + before + " é a de " + mine + " do MacroTouch: enviada ao jogo, ela acionaria o próprio app. "
                       : had ? "A tecla " + before + " não pode ser enviada ao jogo. " : "";
            // Escape is the stand-in only when it is not one of the app's own
            // keys as well (chosen with "Usar mesmo assim"): then it would never
            // be sent either, and the note promised it.
            var escape = new Hotkey(0, Keys.Escape);
            string escapeMine = S.GlobalKeyOf(escape, Host.TwoSlots);
            if (escapeMine != null)
                return why + "Escape, que eu usaria no lugar, é a tecla de " + escapeMine + " do MacroTouch: até você " +
                       "escolher outra aqui, o Vigia só para o macro.";
            S.RecoverHotkey = escape;
            Put(delegate { _recover.Value = new Hotkey(0, Keys.Escape); });
            return why + "Vou tentar Escape. Se o seu jogo fecha as janelas com outra tecla, troque aqui.";
        }

        internal static string RecoverProblem(Hotkey key, int action)
        {
            if (key == null || !key.IsBound)
                return action == 1 ? "A ação escolhida usa esta tecla. Para não usar tecla nenhuma, escolha \"Parar o macro\"." : null;
            if ((key.Modifiers & Native.MOD_WIN) != 0 || Hotkey.ToSendKeys(key) == null)
                return "Essa tecla não pode ser enviada ao jogo. Use Esc, Tab, Enter, setas, letras, números ou F1–F12.";
            return null;
        }

        private void OnRecover()
        {
            var key = _recover.Value;
            string problem = RecoverProblem(key, S.GuardAction);
            string mine = S.GlobalKeyOf(key, Host.TwoSlots);
            if (problem == null && mine != null)
                problem = "Essa é a tecla de " + mine + " do MacroTouch: enviada ao jogo, ela acionaria o próprio app. Escolha outra.";
            if (problem != null)
            {
                var before = S.RecoverHotkey ?? new Hotkey();
                Put(delegate { _recover.Value = new Hotkey { Modifiers = before.Modifiers, Key = before.Key }; });
                _recover.Stay();
                Say(problem + " A anterior (" + before.Display() + ") continua valendo.");
                return;
            }
            S.RecoverHotkey = new Hotkey { Modifiers = key.Modifiers, Key = key.Key };
            if (SaveNow()) Say(null);
        }

        protected override int Arrange()
        {
            int y = PlaceHeader();
            y = PlaceFoot(_intro, y - P(10)) + P(10);
            _card.Location = new Point(PadX, y);
            y += _card.Arrange(CardWidth);
            if (_detail.Visible)
            {
                y += P(12);
                _detail.Location = new Point(PadX, y);
                y += _detail.Arrange(CardWidth);
            }
            y = PlaceNotice(y);
            return y + P(16);
        }
    }

    // --- Janela ---------------------------------------------------------------

    internal class WindowPage : SettingsPage
    {
        private static int Design(Control c) { return (int)Math.Round(c.Width * 96.0 / c.DeviceDpi); }

        private static readonly string[] CornerKeys = { "stay", "tl", "tr", "bl", "br" };
        private static readonly string[] CornerNames = { "Onde estiver", "Superior esquerdo", "Superior direito", "Inferior esquerdo", "Inferior direito" };
        private static readonly string[] RailKeys = { "hover", "pinned", "icons" };
        private static readonly string[] OpenKeys = { "last", "compact", "full" };

        private readonly RowCard _card = new RowCard();
        private readonly Segmented _rail = new Segmented { ItemPadding = 9 };
        private readonly Segmented _open = new Segmented { ItemPadding = 9 };
        private readonly ToggleSwitch _top = new ToggleSwitch();
        private readonly ToggleSwitch _compact = new ToggleSwitch();
        private readonly ToggleSwitch _referenceOnRecord = new ToggleSwitch();
        private readonly SliderBox _opacity = new SliderBox();
        private readonly SliderBox _compactOpacity = new SliderBox();
        private readonly Dropdown _corner = new Dropdown();
        private readonly WindowPreview _preview = new WindowPreview();
        private readonly TextLabel _previewCap;
        private readonly IconButton _pillImage = new IconButton { Icon = Icons.Photo, Caption = "Imagem quando encolhida...", CaptionFont = Fonts.Control };
        private readonly IconButton _pillRemove = new IconButton { Caption = "Remover", CaptionFont = Fonts.Control };

        // 3.4: the keyboard on the screen.
        internal static readonly string[] KeysPosNames = { "Superior esquerdo", "Superior central", "Superior direito", "Inferior esquerdo", "Inferior central", "Inferior direito", "Onde eu deixar" };
        private readonly TextLabel _keysHead;
        private readonly RowCard _keysCard = new RowCard();
        private readonly ToggleSwitch _keysRecord = new ToggleSwitch();
        private readonly ToggleSwitch _keysPlay = new ToggleSwitch();     // 3.5.20: flows (run or rehearsed)
        private readonly ToggleSwitch _keysMacro = new ToggleSwitch();    // 3.5.20: a macro of the Controle
        private readonly SliderBox _keysSize = new SliderBox();
        private readonly SliderBox _keysOpacity = new SliderBox();
        private readonly Dropdown _keysPos = new Dropdown();
        private readonly IconButton _keysAdjust = new IconButton { Icon = Icons.Pencil, Caption = "Ajustar no jogo", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly TextLabel _keysFoot, _keysPreviewCap, _keysPreviewHint, _keysPreviewNote;
        private readonly KeysPreview _keysPreview = new KeysPreview();
        // The preview and what it says, in a card as wide as the others: the
        // picture alone stopped at two thirds of the page (3.4.3).
        private readonly Card _keysStage = new Card();

        public WindowPage(IPageHost host) : base(host, "janela", "Janela", "Onde e como a janela do MacroTouch fica.")
        {
            Content.Controls.Add(_card);
            _rail.SetItems("Ao passar o mouse", "Sempre aberta", "Só ícones");
            _rail.FitWidth();
            _open.SetItems("Como deixei", "Recolhido", "Aberto");
            _open.FitWidth();
            // Rows take design pixels; FitWidth measured screen pixels.
            _card.Add("Barra lateral", "Os nomes da barra da esquerda aparecem ao passar o mouse, ficam sempre à vista, ou nunca (só ícones, com dica)", _rail, Design(_rail), 30);
            _card.Add("Painel do Controle ao abrir", "Lembra, recolhe ou abre Como rodar / Detalhes; não muda o tamanho da janela", _open, Design(_open), 30);
            _card.Add("Ficar por cima das outras janelas", "Opcional na janela principal; a pílula continua por cima do jogo", _top, 40, 20);
            _card.Add("Encolher enquanto roda ou grava", "Fica pequena no canto da tela, só com o essencial", _compact, 40, 20);
            _card.Add("Guardar imagens ao gravar", "Só no PC. Aguarde o sinal para gravar; depois escolha uma foto da gravação como referência", _referenceOnRecord, 40, 20);
            _card.Add("Transparência", "Quanto dá pra ver do que está atrás da janela", _opacity, 206, 30);
            _card.Add("Transparência quando encolhida", "Volta ao normal quando o mouse passa por cima", _compactOpacity, 206, 30);
            _corner.SetItems(CornerNames);
            _card.Add("Canto da tela", "Onde a janela encolhida fica", _corner, 166, 30);
            Content.Controls.Add(_preview);
            _previewCap = new TextLabel { Text = "Prévia por cima do jogo", Font = Fonts.Small, Muted = true, Tag = "muted", Halo = true };
            Content.Controls.Add(_previewCap);
            Content.Controls.Add(_pillImage);
            Content.Controls.Add(_pillRemove);

            _rail.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.RailMode = RailKeys[Math.Max(0, Math.Min(2, _rail.SelectedIndex))];
                // The durable save can take longer than the whole slide. Do
                // it before starting its clock, as the rail's pin does.
                // A failed save still applies this session's setting and
                // leaves SaveNow's warning visible.
                Changed(false);
                Host.ApplyRail();
            };
            _open.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.OpenMode = OpenKeys[Math.Max(0, Math.Min(2, _open.SelectedIndex))];
                Changed(false);
            };
            _top.CheckedChanged += delegate { if (Syncing) return; S.AlwaysOnTop = _top.Checked; Host.ApplyWindow(); Changed(false); };
            _compact.CheckedChanged += delegate { if (Syncing) return; S.CompactOnPlay = _compact.Checked; Changed(false); };
            _referenceOnRecord.CheckedChanged += delegate { if (Syncing) return; S.ReferenceOnRecord = _referenceOnRecord.Checked; Changed(false); };
            _opacity.Slider.ValueChanged += delegate
            {
                _opacity.Value.Text = _opacity.Slider.Value + "%";
                _preview.WindowOpacity = (100 - _opacity.Slider.Value) / 100.0;
                _preview.Invalidate();
                if (Syncing) return;
                S.Opacity = 100 - _opacity.Slider.Value;
                Host.ApplyWindow();
                Changed(true);
            };
            _compactOpacity.Slider.ValueChanged += delegate
            {
                _compactOpacity.Value.Text = _compactOpacity.Slider.Value + "%";
                _preview.CompactOpacity = (100 - _compactOpacity.Slider.Value) / 100.0;
                _preview.Invalidate();
                if (Syncing) return;
                S.CompactOpacity = 100 - _compactOpacity.Slider.Value;
                Changed(true);
            };
            _corner.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.Corner = CornerKeys[Math.Max(0, Math.Min(CornerKeys.Length - 1, _corner.SelectedIndex))];
                SyncKeysCorner();
                Changed(false);
            };
            _pillImage.Click += delegate { PickPillImage(); };
            _pillRemove.Click += delegate { S.CompactImagePath = ""; SyncImage(); Host.ApplyTheme(); Changed(false); };

            _keysHead = new TextLabel { Text = "TECLADO NA TELA", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted", Halo = true };
            Content.Controls.Add(_keysHead);
            Content.Controls.Add(_keysCard);
            _keysSize.Slider.Minimum = 6;
            _keysSize.Slider.Maximum = 16;
            _keysOpacity.Slider.Minimum = 0;
            _keysOpacity.Slider.Maximum = 70;
            _keysPos.SetItems(KeysPosNames);
            _keysCard.Add("Ao gravar", "As teclas e os botões do mouse acendem enquanto você grava (e quando você joga numa rodada)", _keysRecord, 40, 20);
            _keysCard.Add("Ao rodar ou ensaiar um fluxo", "Acendem enquanto o fluxo e os macros das reações apertam e clicam", _keysPlay, 40, 20);
            _keysCard.Add("Ao rodar um macro", "Acendem as teclas e os cliques do macro, mesmo num macro só de cliques", _keysMacro, 40, 20);
            _keysCard.Add("Tamanho", "Um só para o teclado e o mouse", _keysSize, 206, 30);
            _keysCard.Add("Transparência do teclado", "Só o teclado sobre o jogo; não altera a janela do app", _keysOpacity, 206, 30);
            _keysCard.Add("Lugar na tela", "Os dois ficam juntos. No canto da faixa, ficam ao lado dela", _keysPos, 166, 30);
            _keysFoot = Foot("Ajuste antes de gravar. Ao gravar, o teclado deixa os cliques passarem e não aparece nas fotos; se o Windows não permitir excluí-lo, ele não aparece.");
            _keysPreviewCap = new TextLabel { Text = "Prévia por cima do jogo", Font = Fonts.Body };
            _keysPreviewHint = new TextLabel { Text = "Aperte teclas e clique nela.", Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted" };
            _keysPreviewNote = new TextLabel { Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted" };
            _keysStage.Controls.Add(_keysPreview);
            _keysStage.Controls.Add(_keysPreviewCap);
            _keysStage.Controls.Add(_keysPreviewHint);
            _keysStage.Controls.Add(_keysPreviewNote);
            Content.Controls.Add(_keysStage);
            Content.Controls.Add(_keysAdjust);
            _keysRecord.CheckedChanged += delegate { if (Syncing) return; S.KeysOverlayRecord = _keysRecord.Checked; Changed(false); };
            _keysPlay.CheckedChanged += delegate { if (Syncing) return; S.KeysOverlayPlay = _keysPlay.Checked; Changed(false); };
            _keysMacro.CheckedChanged += delegate { if (Syncing) return; S.KeysOverlayMacro = _keysMacro.Checked; Changed(false); };
            _keysSize.Slider.ValueChanged += delegate
            {
                _keysSize.Value.Text = (_keysSize.Slider.Value * 10) + "%";
                _keysPreview.SizePercent = _keysSize.Slider.Value * 10;
                _keysPreview.Invalidate();
                if (Syncing) return;
                S.KeysOverlaySize = _keysSize.Slider.Value * 10;
                Changed(true);
            };
            _keysOpacity.Slider.ValueChanged += delegate
            {
                _keysOpacity.Value.Text = _keysOpacity.Slider.Value + "%";
                _keysPreview.OpacityPercent = 100 - _keysOpacity.Slider.Value;
                _keysPreview.Invalidate();
                if (Syncing) return;
                S.KeysOverlayOpacity = _keysPreview.OpacityPercent;
                Changed(true);
            };
            _keysPos.SelectedIndexChanged += delegate
            {
                _keysPreview.Position = _keysPos.SelectedIndex == 6 ? "stay" : Settings.KeysOverlayPositions[Math.Max(0, Math.Min(5, _keysPos.SelectedIndex))];
                _keysPreview.Invalidate();
                if (Syncing) return;
                S.KeysOverlayPos = _keysPreview.Position;
                Changed(false);
            };
            _keysAdjust.Click += delegate
            {
                var main = Host.Window as MainForm;
                if (main == null) return;
                if (main.KeysOverlayAdjusting)
                {
                    main.EndAdjustKeysOverlay();
                    Say("Ajuste concluído. O teclado aparecerá no lugar salvo quando você gravar ou rodar.");
                    return;
                }
                string why;
                if (!main.BeginAdjustKeysOverlay(out why)) Say(why);
                else Say("Clique no jogo para posicionar o teclado. Mover arrasta; Tamanho muda a escala; × conclui. Tudo isso desaparece antes de gravar.");
            };
        }

        protected override void Load()
        {
            _rail.SelectedIndex = Math.Max(0, Array.IndexOf(RailKeys, S.RailMode));
            _open.SelectedIndex = Math.Max(0, Array.IndexOf(OpenKeys, S.OpenMode));
            _top.Checked = S.AlwaysOnTop;
            _compact.Checked = S.CompactOnPlay;
            _referenceOnRecord.Checked = S.ReferenceOnRecord;
            _opacity.Slider.Value = Math.Min(70, Math.Max(0, 100 - S.Opacity));
            _opacity.Value.Text = _opacity.Slider.Value + "%";
            _compactOpacity.Slider.Value = Math.Min(70, Math.Max(0, 100 - S.CompactOpacity));
            _compactOpacity.Value.Text = _compactOpacity.Slider.Value + "%";
            _corner.SelectedIndex = Math.Max(0, Array.IndexOf(CornerKeys, S.Corner));
            _preview.WindowOpacity = (100 - _opacity.Slider.Value) / 100.0;
            _preview.CompactOpacity = (100 - _compactOpacity.Slider.Value) / 100.0;
            _preview.Sample = Host.StripSample();   // 3.5.20: the person's slots and keys
            SyncImage();
            _keysRecord.Checked = S.KeysOverlayRecord;
            _keysPlay.Checked = S.KeysOverlayPlay;
            _keysMacro.Checked = S.KeysOverlayMacro;
            _keysSize.Slider.Value = Math.Max(6, Math.Min(16, S.KeysOverlaySize / 10));
            _keysSize.Value.Text = (_keysSize.Slider.Value * 10) + "%";
            _keysPreview.SizePercent = _keysSize.Slider.Value * 10;
            _keysOpacity.Slider.Value = Math.Max(0, Math.Min(70, 100 - S.KeysOverlayOpacity));
            _keysOpacity.Value.Text = _keysOpacity.Slider.Value + "%";
            _keysPreview.OpacityPercent = 100 - _keysOpacity.Slider.Value;
            _keysPos.SelectedIndex = S.KeysOverlayPos == "stay" ? 6 : Math.Max(0, Array.IndexOf(Settings.KeysOverlayPositions, S.KeysOverlayPos));
            _keysPreview.Position = S.KeysOverlayPos;
            _keysPreview.ManualX = S.KeysOverlayX;
            _keysPreview.ManualY = S.KeysOverlayY;
            _keysAdjust.Caption = (Host.Window as MainForm) != null && ((MainForm)Host.Window).KeysOverlayAdjusting
                ? "Concluir ajuste" : "Ajustar no jogo";
            _keysPreview.TwoSlots = Host.TwoSlots;   // 3.5.20: the strip beside it as tall as the real one
            SyncKeysCorner();
        }

        internal void SetKeyboardAdjusting(bool value)
        {
            if (IsDisposed) return;
            _keysAdjust.Caption = value ? "Concluir ajuste" : "Ajustar no jogo";
            Relayout();
        }

        internal void SyncKeyboardFromSettings()
        {
            if (IsDisposed) return;
            Syncing = true;
            try
            {
                _keysSize.Slider.Value = S.KeysOverlaySize / 10;
                _keysSize.Value.Text = S.KeysOverlaySize + "%";
                _keysPreview.SizePercent = S.KeysOverlaySize;
                _keysPos.SelectedIndex = S.KeysOverlayPos == "stay" ? 6 : Math.Max(0, Array.IndexOf(Settings.KeysOverlayPositions, S.KeysOverlayPos));
                _keysPreview.Position = S.KeysOverlayPos;
                _keysPreview.ManualX = S.KeysOverlayX;
                _keysPreview.ManualY = S.KeysOverlayY;
                _keysPreview.Invalidate();
            }
            finally { Syncing = false; }
        }

        internal void KeyboardAdjustmentFailed(string message)
        {
            if (!IsDisposed) Say(message);
        }

        // 3.5.20: opened from "tamanho e lugar em Janela" (Controle, Fluxos):
        // the page scrolled to its keyboard, the section's title at the top.
        internal void ShowKeyboard()
        {
            if (IsDisposed) return;
            Relayout();
            Offset = _keysHead.Top - P(10);
        }

        internal int KeyboardTopForTests { get { return _keysHead.Top; } }

        // The strip's corner, in the preview and in its line.
        private void SyncKeysCorner()
        {
            _keysPreview.Corner = S.Corner;
            int c = Math.Max(0, Array.IndexOf(CornerKeys, S.Corner));
            _keysPreviewNote.Text = S.Corner == "stay" ? "A faixa fica onde você a deixar."
                                                      : "A faixa fica no Canto da tela: " + CornerNames[c] + ".";
            _keysPreview.Invalidate();
            // The note wraps in the card's text column: its lines may change.
            Relayout();
        }

        // The rail mode can also change from the rail's own pin button.
        public void SyncRail()
        {
            Syncing = true;
            try { _rail.SelectedIndex = Math.Max(0, Array.IndexOf(RailKeys, S.RailMode)); }
            finally { Syncing = false; }
        }

        private void SyncImage()
        {
            _preview.Sync(S);
            _pillRemove.Enabled = !string.IsNullOrEmpty(S.CompactImagePath) && File.Exists(S.CompactImagePath);
        }

        private void PickPillImage()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Escolher imagem para a janela encolhida";
                dlg.Filter = "Imagens compatíveis (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos (*.*)|*.*";
                if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
                string error;
                if (!LookPage.CanLoadImage(dlg.FileName, out error)) { Say(error); return; }
                S.CompactImagePath = dlg.FileName;
                SyncImage();
                Host.ApplyTheme();
                Changed(false);
                Say(null);
            }
        }

        protected override int Arrange()
        {
            int y = PlaceHeader();
            _card.Location = new Point(PadX, y);
            y += _card.Arrange(CardWidth);
            y = PlaceNotice(y);
            _preview.Bounds = new Rectangle(PadX, y + P(8), CardWidth, _preview.PreferredHeight);
            y = _preview.Bottom + P(6);
            int bw = Math.Max(P(236), _pillImage.MinimumWidthForCaption + P(26));
            int rw = Math.Max(P(92), _pillRemove.MinimumWidthForCaption);
            _pillRemove.Bounds = new Rectangle(PadX + CardWidth - rw, y, rw, P(26));
            _pillImage.Bounds = new Rectangle(_pillRemove.Left - P(6) - bw, y, bw, P(26));
            _previewCap.Bounds = new Rectangle(PadX, y, Math.Max(P(40), _pillImage.Left - PadX - P(8)), P(26));
            y += P(26) + P(22);
            _keysHead.Bounds = new Rectangle(PadX + P(2), y, CardWidth - P(2), P(16));
            y = _keysHead.Bottom + P(8);
            _keysCard.Location = new Point(PadX, y);
            y += _keysCard.Arrange(CardWidth);
            y = PlaceFoot(_keysFoot, y);
            // The preview on the left, at most 480 wide in 16:9 (a screen);
            // its title, how to use it and where the strip sits on the right.
            int pad = P(12), gap = P(16);
            int pw = Math.Max(P(160), Math.Min(P(480), CardWidth - pad * 2 - gap - P(150)));
            int ph = (int)Math.Round(pw * 9 / 16.0);
            int textX = pad + pw + gap;
            int textW = Math.Max(P(40), CardWidth - textX - pad);
            _keysPreview.Bounds = new Rectangle(pad, pad, pw, ph);
            int ty = pad + P(2);
            _keysPreviewCap.Bounds = new Rectangle(textX, ty, textW, P(20));
            ty = _keysPreviewCap.Bottom + P(6);
            int hintH = Draw.MeasureWrappedHeight(_keysPreviewHint.Text, _keysPreviewHint.Font, textW) + P(2);
            _keysPreviewHint.Bounds = new Rectangle(textX, ty, textW, hintH);
            ty = _keysPreviewHint.Bottom + P(8);
            int noteH = Draw.MeasureWrappedHeight(_keysPreviewNote.Text, _keysPreviewNote.Font, textW) + P(2);
            _keysPreviewNote.Bounds = new Rectangle(textX, ty, textW, noteH);
            // As tall as the preview, or as the text if it ever wraps longer.
            int stageH = Math.Max(_keysPreview.Bottom, _keysPreviewNote.Bottom) + pad;
            _keysStage.Bounds = new Rectangle(PadX, y + P(12), CardWidth, stageH);
            int adjustW = Math.Max(P(155), _keysAdjust.NaturalWidth + P(8));
            _keysAdjust.Bounds = new Rectangle(PadX + CardWidth - adjustW, _keysStage.Bottom + P(9), adjustW, P(30));
            return _keysAdjust.Bottom + P(16);
        }
    }

    // --- Aparência --------------------------------------------------------------

    internal class LookPage : SettingsPage
    {
        private static readonly string[] AccentPalette = { "#60A5FA", "#4CAF82", "#FF9500", "#A78BFA", "#F472B6", "#F05252" };

        private readonly Card _styles = new Card();
        private readonly Card _accent = new Card();
        private readonly Card _bg = new Card();
        private readonly TextLabel _stylesCap, _accentCap, _bgCap;
        private readonly ThemeTile[] _tiles;
        private readonly Swatch[] _swatches;
        private readonly Swatch _custom = new Swatch { Dashed = true };
        private readonly Segmented _mode = new Segmented();
        private readonly IconButton _bgColor = new IconButton { Icon = Icons.Palette, Caption = "Escolher cor...", CaptionFont = Fonts.Control };
        // Samples of the colour chosen next to them, not buttons: out of the Tab order.
        private readonly Swatch _bgSwatch = new Swatch { TabStop = false };
        private readonly IconButton _bgReset = new IconButton { Caption = "Voltar ao padrão", CaptionFont = Fonts.Control };
        private readonly IconButton _grad2 = new IconButton { Icon = Icons.Palette, Caption = "Segunda cor...", CaptionFont = Fonts.Control };
        private readonly Swatch _grad2Swatch = new Swatch { TabStop = false };
        private readonly TextLabel _gradHint;
        private readonly Thumb _thumb = new Thumb();
        private readonly TextLabel _imageName, _imageHint;
        private readonly IconButton _pickImage = new IconButton { Icon = Icons.Photo, Caption = "Escolher imagem...", CaptionFont = Fonts.Control };
        private readonly IconButton _removeImage = new IconButton { Caption = "Remover", CaptionFont = Fonts.Control };
        private readonly TextLabel _dimCap, _dimVal;
        private readonly Slider _dim = new Slider { Minimum = 0, Maximum = 100 };

        public LookPage(IPageHost host) : base(host, "aparencia", "Aparência", "Estilo, cor principal e fundo do app.")
        {
            Content.Controls.Add(_styles);
            Content.Controls.Add(_accent);
            Content.Controls.Add(_bg);
            _stylesCap = Kit.Eyebrow(_styles, "Estilos prontos", 16, 14, 200);
            _tiles = new ThemeTile[Theme.PresetNames.Length];
            for (int i = 0; i < _tiles.Length; i++)
            {
                int idx = i;
                var tile = new ThemeTile(Theme.Preset(Theme.PresetNames[i]));
                tile.Click += delegate
                {
                    S.ThemeName = Theme.PresetNames[idx];
                    S.AccentHex = "";
                    S.BackgroundHex = "";
                    Restyle();
                };
                _styles.Controls.Add(tile);
                _tiles[i] = tile;
            }

            _accentCap = Kit.Eyebrow(_accent, "Cor principal", 16, 23, 110);
            _swatches = new Swatch[AccentPalette.Length];
            for (int i = 0; i < AccentPalette.Length; i++)
            {
                Color c; Theme.TryParseHex(AccentPalette[i], out c);
                var hex = AccentPalette[i];
                var sw = new Swatch { Color = c };
                sw.Click += delegate { S.AccentHex = hex; Restyle(); };
                _accent.Controls.Add(sw);
                _swatches[i] = sw;
            }
            _custom.Click += delegate { PickColor(delegate(Color c) { S.AccentHex = Theme.ToHex(c); }); };
            _accent.Controls.Add(_custom);

            _bgCap = Kit.Eyebrow(_bg, "Fundo", 16, 19, 110);
            _mode.SetItems("Cor", "Degradê", "Imagem");
            _mode.FitWidth();
            _bg.Controls.Add(_mode);
            _mode.SelectedIndexChanged += delegate
            {
                if (Syncing) return;
                S.BackgroundMode = _mode.SelectedIndex == 1 ? "gradient" : _mode.SelectedIndex == 2 ? "image" : "color";
                Restyle();
            };
            _bg.Controls.Add(_bgColor);
            _bg.Controls.Add(_bgSwatch);
            _bg.Controls.Add(_bgReset);
            _bgColor.Click += delegate { PickColor(delegate(Color c) { S.BackgroundHex = Theme.ToHex(c); }); };
            _bgReset.Click += delegate { S.BackgroundHex = ""; Restyle(); };
            _bg.Controls.Add(_grad2);
            _bg.Controls.Add(_grad2Swatch);
            _gradHint = Kit.Muted(_bg, "A primeira cor é o fundo do estilo; o degradê vai dela até esta.", Fonts.Small, 0, 0, 250, 30, ContentAlignment.MiddleLeft);
            _grad2.Click += delegate { PickColor(delegate(Color c) { S.GradientHex2 = Theme.ToHex(c); }); };
            _bg.Controls.Add(_thumb);
            _imageName = Kit.Text(_bg, "Nenhuma imagem", Fonts.Body, 0, 0, 320, 18, ContentAlignment.MiddleLeft);
            _imageHint = Kit.Muted(_bg, "Qualquer imagem que já esteja no computador", Fonts.Small, 0, 0, 320, 16, ContentAlignment.MiddleLeft);
            _bg.Controls.Add(_pickImage);
            _bg.Controls.Add(_removeImage);
            _pickImage.Click += delegate { PickImage(); };
            _removeImage.Click += delegate { S.BackgroundImagePath = ""; Restyle(); };
            _dimCap = Kit.Muted(_bg, "Escurecer fundo", Fonts.Body, 0, 0, 110, 30, ContentAlignment.MiddleLeft);
            _dimVal = Kit.Muted(_bg, "60%", Fonts.Small, 0, 0, 60, 30, ContentAlignment.MiddleRight);
            _bg.Controls.Add(_dim);
            _dim.ValueChanged += delegate
            {
                _dimVal.Text = _dim.Value + "%";
                if (Syncing) return;
                S.BackgroundDim = _dim.Value;
                Host.Window.Invalidate(true);   // the veil is painted live; no re-render needed
                Changed(true);
            };
        }

        protected override void Load()
        {
            _dim.Value = S.BackgroundDim;
            _dimVal.Text = _dim.Value + "%";
            Mark();
        }

        // Applies the choice to the whole window at once, and saves it.
        private void Restyle()
        {
            Host.ApplyTheme();
            Syncing = true;
            try { Mark(); }
            finally { Syncing = false; }
            Relayout();
            Changed(false);
        }

        private void Mark()
        {
            var t = Host.Theme;
            for (int i = 0; i < _tiles.Length; i++)
                _tiles[i].Selected = Theme.PresetNames[i] == S.ThemeName && string.IsNullOrEmpty(S.BackgroundHex);
            bool custom = true;
            for (int i = 0; i < _swatches.Length; i++)
            {
                Color c; Theme.TryParseHex(AccentPalette[i], out c);
                bool on = c.ToArgb() == t.Accent.ToArgb();
                _swatches[i].Selected = on;
                if (on) custom = false;
            }
            _custom.Selected = custom;
            _custom.Color = t.Accent;
            _mode.SelectedIndex = S.BackgroundMode == "gradient" ? 1 : S.BackgroundMode == "image" ? 2 : 0;
            _bgSwatch.Color = t.Background;
            Color g2;
            _grad2Swatch.Color = Theme.TryParseHex(S.GradientHex2, out g2) ? g2 : Theme.Blend(t.Accent, t.Background, 0.55);
            bool hasImage = !string.IsNullOrEmpty(S.BackgroundImagePath) && File.Exists(S.BackgroundImagePath);
            _thumb.Path = hasImage ? S.BackgroundImagePath : "";
            _imageName.Text = hasImage ? Path.GetFileName(S.BackgroundImagePath) : "Nenhuma imagem";
            _removeImage.Enabled = hasImage;
        }

        private void PickColor(Action<Color> apply)
        {
            using (var dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.Color = Host.Theme.Accent;
                if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
                apply(dlg.Color);
                Restyle();
            }
        }

        private void PickImage()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Escolher imagem de fundo";
                dlg.Filter = "Imagens compatíveis (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos (*.*)|*.*";
                if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
                string error;
                if (!CanLoadImage(dlg.FileName, out error)) { Say(error); return; }
                S.BackgroundImagePath = dlg.FileName;
                S.BackgroundMode = "image";
                Restyle();
                Say(null);
            }
        }

        internal static bool CanLoadImage(string path, out string error)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var image = Image.FromStream(stream, true, true))
                {
                    // Force GDI+ to inspect the image while the stream is open.
                    if (image.Width <= 0 || image.Height <= 0) throw new InvalidDataException("A imagem não tem tamanho válido.");
                }
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = "Não consegui abrir esse arquivo como PNG, JPG, BMP ou GIF. " + ex.Message;
                return false;
            }
        }

        protected override int Arrange()
        {
            int w = CardWidth;
            int y = PlaceHeader();

            // Estilos prontos: four tiles in a row.
            _styles.Bounds = new Rectangle(PadX, y, w, P(132));
            _stylesCap.Bounds = new Rectangle(P(16), P(14), P(200), P(14));
            // The four share the card's width (capped at 150 they left a gap on
            // the right once the cards took the page's whole width).
            int tileW = (w - P(32) - P(30)) / 4;
            for (int i = 0; i < _tiles.Length; i++)
                _tiles[i].Bounds = new Rectangle(P(16) + i * (tileW + P(10)), P(36), tileW, (int)Math.Round(tileW * 82.0 / 104.0));
            _styles.Height = _tiles[0].Bottom + P(14);
            y = _styles.Bottom + P(10);

            // Cor principal: the swatches beside the caption.
            _accent.Bounds = new Rectangle(PadX, y, w, P(60));
            _accentCap.Bounds = new Rectangle(P(16), P(23), P(110), P(14));
            for (int i = 0; i < _swatches.Length; i++) _swatches[i].Bounds = new Rectangle(P(132) + i * P(36), P(13), P(34), P(34));
            _custom.Bounds = new Rectangle(P(132) + _swatches.Length * P(36), P(13), P(34), P(34));
            y = _accent.Bottom + P(10);

            // Fundo: the mode, then what that mode needs.
            _bg.Bounds = new Rectangle(PadX, y, w, P(178));
            _bgCap.Bounds = new Rectangle(P(16), P(19), P(110), P(14));
            _mode.Location = new Point(P(136), P(12));
            _mode.Height = P(30);
            string m = S.BackgroundMode;
            bool color = m == "color", grad = m == "gradient", img = m == "image";
            _bgColor.Visible = color; _bgSwatch.Visible = color; _bgReset.Visible = color;
            _grad2.Visible = grad; _grad2Swatch.Visible = grad; _gradHint.Visible = grad;
            _thumb.Visible = img; _imageName.Visible = img; _imageHint.Visible = img; _pickImage.Visible = img; _removeImage.Visible = img;
            int zy = P(52);
            _bgColor.Bounds = new Rectangle(P(16), zy + P(4), P(170), P(30));
            _bgSwatch.Bounds = new Rectangle(P(16 + 176), zy + P(2), P(34), P(34));
            _bgReset.Bounds = new Rectangle(P(16 + 222), zy + P(4), Math.Max(P(160), _bgReset.MinimumWidthForCaption), P(30));
            _grad2.Bounds = new Rectangle(P(16), zy + P(4), P(160), P(30));
            _grad2Swatch.Bounds = new Rectangle(P(16 + 166), zy + P(2), P(34), P(34));
            _gradHint.Bounds = new Rectangle(P(16 + 212), zy + P(4), w - P(16 + 212 + 16), P(30));
            _gradHint.Wrap = true;
            _thumb.Bounds = new Rectangle(P(16), zy, P(120), P(66));
            _imageName.Bounds = new Rectangle(P(16 + 134), zy + P(2), w - P(16 + 134 + 16), P(18));
            _imageHint.Bounds = new Rectangle(P(16 + 134), zy + P(20), w - P(16 + 134 + 16), P(16));
            _pickImage.Bounds = new Rectangle(P(16 + 134), zy + P(38), P(202), P(28));
            _removeImage.Bounds = new Rectangle(P(16 + 134 + 210), zy + P(38), P(92), P(28));
            // The veil also darkens the strip's banner, so its slider stays
            // reachable when only that picture is set.
            bool hasPill = !string.IsNullOrEmpty(S.CompactImagePath) && File.Exists(S.CompactImagePath);
            bool showDim = !color || hasPill;
            _dimCap.Visible = showDim; _dim.Visible = showDim; _dimVal.Visible = showDim;
            int dy = zy + (img ? P(78) : P(44));
            _dimCap.Bounds = new Rectangle(P(16), dy, P(110), P(30));
            // The slider runs to the value, and the value sits at the card's edge.
            _dimVal.Bounds = new Rectangle(w - P(16) - P(60), dy, P(60), P(30));
            _dim.Bounds = new Rectangle(P(16 + 120), dy + P(5), _dimVal.Left - P(12) - P(16 + 120), P(20));
            _bg.Height = (showDim ? _dimCap.Bottom : (img ? zy + P(66) : zy + P(36))) + P(16);
            y = _bg.Bottom;
            y = PlaceNotice(y);
            return y + P(16);
        }
    }

    // --- pieces the settings pages share ------------------------------------------

    internal class ThemeTile : ThemedControl
    {
        private readonly Theme _preset;
        private bool _selected;
        public ThemeTile(Theme preset)
        {
            _preset = preset;
            Size = new Size(104, 82);
            Cursor = Cursors.Hand;
        }
        public bool Selected { get { return _selected; } set { _selected = value; Invalidate(); } }
        // Reached with Tab, Enter or Space chooses it, as the click does (once
        // per press: KeyRepeat).
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            // Drawn relative to the control so it still fits when Windows
            // scales the app for a 125% or 150% display. u == 1 at 104 px.
            float u = Width / 104f;
            int P = (int)Math.Round(10 * u), rad = (int)Math.Round(8 * u);
            var r = new Rectangle(0, 0, Width - 1, (int)Math.Round(58 * u));
            Draw.FillRounded(g, r, rad, _preset.Background);
            Draw.StrokeRounded(g, r, rad, _selected ? T.Accent : _preset.Border, _selected ? 2f : 1f);
            if (ShowsFocus) Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), rad, Color.FromArgb(160, T.Accent), 1f);
            Draw.FillRounded(g, new Rectangle(P, P, Width - 1 - P * 2, (int)Math.Round(8 * u)), (int)Math.Round(4 * u), _preset.Surface);
            Draw.FillRounded(g, new Rectangle(P, (int)Math.Round(24 * u), (int)Math.Round(14 * u), (int)Math.Round(8 * u)), (int)Math.Round(4 * u), _preset.Accent);
            Draw.Text(g, _preset.Name, _selected ? Fonts.SmallBold : Fonts.Small, _selected ? T.Text : T.TextSecondary,
                new Rectangle(0, (int)Math.Round(62 * u), Width, Height - (int)Math.Round(62 * u)), ContentAlignment.MiddleCenter);
        }
    }

    internal class Swatch : ThemedControl
    {
        public Color Color = Color.Gray;
        public bool Dashed;
        private bool _selected;
        public Swatch() { Size = new Size(34, 34); Cursor = Cursors.Hand; }
        public bool Selected { get { return _selected; } set { _selected = value; Invalidate(); } }
        // Reached with Tab, Enter or Space chooses it, as the click does (once
        // per press: KeyRepeat; held, the colour dialog opened again).
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            // 26 px disc with 4 px of room for the rings, like the mockup's
            // two box-shadows (2 px card colour, 2 px accent), relative to the
            // control so display scaling keeps the rings concentric.
            float u = Width / 34f;
            var disc = new RectangleF(4f * u, 4f * u, 26f * u, 26f * u);
            if (ShowsFocus)
                using (var p = new Pen(Color.FromArgb(160, T.Text), 1f) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (Dashed && !_selected)
            {
                using (var p = new Pen(T.Muted, 1.5f * u) { DashStyle = DashStyle.Dash }) g.DrawEllipse(p, 4.75f * u, 4.75f * u, 24.5f * u, 24.5f * u);
                using (var p = new Pen(T.Muted, 1.6f * u))
                {
                    g.DrawLine(p, 17f * u, 12f * u, 17f * u, 22f * u);
                    g.DrawLine(p, 12f * u, 17f * u, 22f * u, 17f * u);
                }
                return;
            }
            using (var b = new SolidBrush(Color)) g.FillEllipse(b, disc);
            if (_selected)
            {
                using (var p = new Pen(T.Surface, 2f * u)) g.DrawEllipse(p, 3f * u, 3f * u, 28f * u, 28f * u);
                using (var p = new Pen(T.Accent, 2f * u)) g.DrawEllipse(p, 1f * u, 1f * u, 32f * u, 32f * u);
            }
            else if (Hover) using (var p = new Pen(Color.FromArgb(120, T.Text), 1.5f * u)) g.DrawEllipse(p, 4.75f * u, 4.75f * u, 24.5f * u, 24.5f * u);
        }
    }

    // The Janela page's "how it will look": the window and the shrunk strip
    // drawn at their transparency over a stand-in for the game, with the
    // same backdrop, veil and banner the real ones get. 3.5.20: the strip is
    // the person's (a line per slot, their keys, a flow's line), placed and
    // drawn as the real one (StripScene); the picture grows to hold it.
    internal class WindowPreview : ThemedControl
    {
        public double WindowOpacity = 1, CompactOpacity = 0.7;
        private Settings _s;
        private Image _bg, _pill;
        private string _bgPath = "", _pillPath = "";
        private StripSample _sample = DefaultSample();

        // The whole picture, rendered once and kept. Scaling the pictures (the
        // background and the strip's image, photos of 1–2 MP) took about
        // 20 ms a paint, and the page repaints the preview at every step of
        // the wheel: scrolling stuttered over it. Made again only when what it
        // shows changes: the settings (Sync), the transparencies, the size,
        // the theme or the scale.
        private Bitmap _cache;
        private string _cacheKey;
        private int _stamp;
        internal int RendersForTests;

        public WindowPreview() { TabStop = false; Size = new Size(476, 88); }

        // A strip of one slot, mid-run: before the page asks the window for its own.
        private static StripSample DefaultSample()
        {
            var s = new StripSample();
            s.Rows[0].Main = "12 ciclos";
            s.Rows[0].Sub = "· 00:41";
            s.Rows[0].Running = true;
            return s;
        }

        // The slots the strip shows (null: the default).
        public StripSample Sample
        {
            get { return _sample; }
            set { _sample = value ?? DefaultSample(); _stamp++; Invalidate(); }
        }

        private int Px(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        internal StripScene Scene() { return StripScene.Of(_sample, Px); }

        // Fit only the picture, never the real strip. At narrow widths or
        // high DPI a long flow name can make the strip wider than this card.
        internal Rectangle PillBounds(Size sceneSize)
        {
            int pad = Math.Min(Px(14), Math.Max(0, (Width - 1) / 2));
            int roomW = Math.Max(1, Width - pad * 2), roomH = Math.Max(1, Height - Px(12));
            double scale = Math.Min(1.0, Math.Min(roomW / (double)Math.Max(1, sceneSize.Width), roomH / (double)Math.Max(1, sceneSize.Height)));
            int w = Math.Max(1, (int)Math.Floor(sceneSize.Width * scale));
            int h = Math.Max(1, (int)Math.Floor(sceneSize.Height * scale));
            return new Rectangle(Width - pad - w, (Height - h) / 2, w, h);
        }

        // As tall as the strip needs, with the margin around it (88 at least, as before).
        public int PreferredHeight { get { return Math.Max(Px(88), Scene().Size.Height + Px(22)); } }

        public void Sync(Settings s)
        {
            _s = s;
            string wantBg = s.BackgroundMode == "image" ? s.BackgroundImagePath : "";
            string wantPill = string.IsNullOrEmpty(s.CompactImagePath) ? wantBg : s.CompactImagePath;
            Load(ref _bg, ref _bgPath, wantBg);
            Load(ref _pill, ref _pillPath, wantPill);
            _stamp++;
            Invalidate();
        }

        public override void ApplyTheme(Theme t)
        {
            _stamp++;
            base.ApplyTheme(t);
        }

        private static void Load(ref Image img, ref string loaded, string want)
        {
            want = want ?? "";
            if (want == loaded) return;
            if (img != null) { img.Dispose(); img = null; }
            loaded = want;
            if (want.Length == 0 || !File.Exists(want)) return;
            try { img = Image.FromStream(new MemoryStream(File.ReadAllBytes(want))); } catch { img = null; }
        }

        private string CacheKey()
        {
            return Width + "x" + Height + "|" + WindowOpacity.ToString("R") + "|" + CompactOpacity.ToString("R") + "|" +
                   DeviceDpi + "|" + Draw.TextScale.ToString("R") + "|" + _stamp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            string key = CacheKey();
            if (_cache == null || _cacheKey != key)
            {
                // Transparent where the rounded corners leave the page.
                var fresh = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(fresh))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Render(g);
                }
                if (_cache != null) _cache.Dispose();
                _cache = fresh;
                _cacheKey = key;
                RendersForTests++;
            }
            e.Graphics.DrawImageUnscaled(_cache, 0, 0);
        }

        // The picture itself, as it was painted straight on the page.
        internal void Render(Graphics g)
        {
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var clip = Draw.Rounded(r, 10))
            {
                g.SetClip(clip);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Placeholder.Mesh(Width, Height), new Rectangle(0, 0, Width, Height));
                g.ResetClip();
            }
            Draw.StrokeRounded(g, r, 10, T.Border, 1f);
            if (_s == null) return;
            var scene = Scene();
            // The window beside the strip, where there is room for both (a
            // flow's long line can take the strip to 560).
            if (Width >= scene.Size.Width + Px(14) * 3 + Px(76))
                using (var win = RenderWindow(76, 72))
                using (var scaled = new Bitmap(win, Px(76), Px(72)))
                    Placeholder.DrawAlpha(g, scaled, Px(14), (Height - scaled.Height) / 2, WindowOpacity);
            var pillBounds = PillBounds(scene.Size);
            using (var pill = RenderPill(scene))
            {
                if (pillBounds.Size == pill.Size)
                    Placeholder.DrawAlpha(g, pill, pillBounds.X, pillBounds.Y, CompactOpacity);
                else
                    using (var scaled = new Bitmap(pillBounds.Width, pillBounds.Height, PixelFormat.Format32bppPArgb))
                    {
                        using (var sg = Graphics.FromImage(scaled))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.DrawImage(pill, new Rectangle(Point.Empty, scaled.Size));
                        }
                        Placeholder.DrawAlpha(g, scaled, pillBounds.X, pillBounds.Y, CompactOpacity);
                    }
            }
        }

        private bool Art(Image img) { return img != null || _s.BackgroundMode == "gradient"; }

        private void Backplate(Graphics g, Rectangle all, GraphicsPath shape, Image img)
        {
            g.SetClip(shape);
            ChromeForm.PaintArt(g, all, T, _s, img);
            if (Art(img))
            {
                var v = ChromeForm.VeilFor(T, _s);
                if (v.A > 0) using (var b = new SolidBrush(v)) g.FillRectangle(b, all);
            }
            g.ResetClip();
        }

        // A stylised 3.0 window: the rail, the title bar, the slots card and
        // the card with the big button.
        private Bitmap RenderWindow(int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var all = new Rectangle(0, 0, w, h);
                var r = new Rectangle(0, 0, w - 1, h - 1);
                using (var shape = Draw.Rounded(r, 6))
                {
                    Backplate(g, all, shape, _bg);
                    int a = Art(_bg) ? 184 : 255;
                    g.SetClip(shape);
                    using (var b = new SolidBrush(Color.FromArgb(Art(_bg) ? 200 : 255, T.TitleBar)))
                    {
                        g.FillRectangle(b, 0, 0, w, 10);
                        g.FillRectangle(b, 0, 0, 12, h);
                    }
                    g.ResetClip();
                    using (var b = new SolidBrush(Color.FromArgb(255, 0, 0))) g.FillEllipse(b, 4f, 3f, 4f, 4f);
                    Draw.FillRounded(g, new Rectangle(16, 14, w - 21, 16), 3, Color.FromArgb(a, T.Surface));
                    Draw.FillRounded(g, new Rectangle(16, 34, w - 21, 32), 4, Color.FromArgb(a, T.Surface));
                    Draw.FillRounded(g, new Rectangle(20, 38, 22, 3), 1, T.Muted);
                    Draw.FillRounded(g, new Rectangle(20, 45, w - 29, 7), 2, T.Accent);
                    Draw.FillRounded(g, new Rectangle(20, 55, w - 29, 6), 2, T.Border);
                    Draw.StrokeRounded(g, r, 6, T.Border, 1f);
                }
            }
            return bmp;
        }

        // The shrunk strip at its real size, mid-run: the window's corners,
        // its picture and veil, then the strip's own pieces (StripScene).
        private Bitmap RenderPill(StripScene scene)
        {
            int w = Math.Max(1, scene.Size.Width), h = Math.Max(1, scene.Size.Height);
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var all = new Rectangle(0, 0, w, h);
                var r = new Rectangle(0, 0, w - 1, h - 1);
                using (var shape = Draw.Rounded(r, scene.Corner))
                {
                    Backplate(g, all, shape, _pill);
                    Draw.StrokeRounded(g, r, scene.Corner, T.Border, 1f);
                }
                scene.Paint(g, T, Px);
            }
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_bg != null) _bg.Dispose();
                if (_pill != null) _pill.Dispose();
                if (_cache != null) { _cache.Dispose(); _cache = null; }
            }
            base.Dispose(disposing);
        }
    }

    internal class Thumb : ThemedControl
    {
        private string _path = "";
        private Image _img;

        // Scaled once and kept, as the Janela page's previews: the person's
        // photo (1–2 MP) scaled at every paint took about 8 ms, at every step
        // of the wheel over the Aparência page. Made again when the picture,
        // the size, the theme or the scale changes.
        private Bitmap _cache;
        private string _cacheKey;
        private int _stamp;
        internal int RendersForTests;

        // A picture, not a button: out of the Tab order (it was a stop where
        // no key did anything).
        public Thumb() { TabStop = false; }

        public string Path
        {
            get { return _path; }
            set
            {
                if (value == _path) return;
                _path = value ?? "";
                if (_img != null) { _img.Dispose(); _img = null; }
                try { if (_path.Length > 0) _img = Image.FromStream(new MemoryStream(File.ReadAllBytes(_path))); } catch { _img = null; }
                _stamp++;
                Invalidate();
            }
        }

        public override void ApplyTheme(Theme t)
        {
            _stamp++;
            base.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            string key = Width + "x" + Height + "|" + DeviceDpi + "|" + _stamp;
            if (_cache == null || _cacheKey != key)
            {
                // Transparent where the rounded corners leave the page.
                var fresh = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(fresh))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Render(g);
                }
                if (_cache != null) _cache.Dispose();
                _cache = fresh;
                _cacheKey = key;
                RendersForTests++;
            }
            e.Graphics.DrawImageUnscaled(_cache, 0, 0);
        }

        // The picture itself, as it was painted straight on the page.
        private void Render(Graphics g)
        {
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var clip = Draw.Rounded(r, 8))
            {
                g.SetClip(clip);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (_img != null)
                {
                    double s = Math.Max(Width / (double)_img.Width, Height / (double)_img.Height);
                    int w = (int)Math.Ceiling(_img.Width * s), h = (int)Math.Ceiling(_img.Height * s);
                    g.DrawImage(_img, (Width - w) / 2, (Height - h) / 2, w, h);
                }
                else g.DrawImage(Placeholder.Mesh(Width, Height), new Rectangle(0, 0, Width, Height));
                g.ResetClip();
            }
            Draw.StrokeRounded(g, r, 8, T.Border, 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_img != null) _img.Dispose();
                if (_cache != null) { _cache.Dispose(); _cache = null; }
            }
            base.Dispose(disposing);
        }
    }
}
