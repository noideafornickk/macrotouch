using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: what the Controle's panel shows of one slot, put together by the
    // main window from the slot and its macro.
    internal sealed class RunLook
    {
        // One of two sides: its name, what it is, and where it clicks, small.
        internal bool Half, Blank, CanClose;
        internal string Name = "", About = "", Missing = "";
        internal StepScene Scene;
        internal Bitmap Picture;
        internal string BlankHead = "", BlankWords = "";
        // How it stands.
        internal Color Light = Color.Gray;
        internal bool Pulse;
        internal string State = "", Note = "", NoteShort = "";   // NoteShort: when the note does not fit beside the state
        internal Color Ink = Color.Empty;       // the state's words (empty: the text's own)
        // What pressing it does, or what just happened. A refusal is a warning,
        // with up to two ways out.
        internal string Say = "", First = "", Second = "";
        internal bool Warns;
        internal string Press = "Rodar", PressIcon = Icons.Play, Key = "";
        internal bool Stops, CanPress = true;
        internal bool Quiet;                    // it only waits: pressing lets go
        // How it runs.
        internal bool Locked;                   // running, recording: nothing here changes now
        internal bool Modes = true, Auto, Flow;
        internal bool Bare;                     // nothing to set: only the mode, if anything (no macro of it yet; recording)
        internal int Mode, Speed = 1, Interval = 100;
        internal bool Timed, Seconds, Right, Risky;
        internal int Minutes = 30;
        internal bool Guides, GuideOn, HasPhoto;
        internal int GuideShows = 2;            // 0 picture, 1 steps, 2 both
        internal bool Keys, KeysOn;
        internal string KeysHint = "";
        internal string Foot = "";              // instead of "Mais opções", while it runs
        // The second page.
        internal string Game = "", GameWay = "", Hotkeys = "", File = "";
        internal bool CanCopy, CanExport, CanUnbind, CanLook;

        // Two alike have nothing to draw again.
        internal string Signature
        {
            get
            {
                return string.Join("|", new object[] {
                    Half, Blank, CanClose, Name, About, Missing, Scene == null ? 0 : RuntimeHelpers.GetHashCode(Scene), Picture == null ? 0 : RuntimeHelpers.GetHashCode(Picture),
                    BlankHead, BlankWords, Light.ToArgb(), Pulse, State, Note, NoteShort, Ink.ToArgb(), Say, First, Second, Warns, Press, PressIcon, Key, Stops, CanPress, Quiet,
                    Locked, Modes, Auto, Flow, Bare, Mode, Speed, Interval, Timed, Seconds, Right, Risky, Minutes, Guides, GuideOn, HasPhoto, GuideShows, Keys, KeysOn, KeysHint, Foot,
                    Game, GameWay, Hotkeys, File, CanCopy, CanExport, CanUnbind, CanLook });
            }
        }
    }

    // 3.6: how the macro runs, in one card: Rodar and what it will do on top,
    // the few choices people make under it, and the rest behind "Mais
    // opções". The same card for the only macro and for each of two sides.
    // Nothing is decided here: the main window wires the controls.
    internal sealed class RunPane : Card, ICutCheck, IRefit
    {
        internal readonly FlowTitle Title = new FlowTitle { What = "macro", Small = true };
        internal readonly IconButton Acts = new IconButton { Icon = Icons.More, Role = ButtonRole.Ghost, AccessibleName = "Mais ações deste lado" };
        internal readonly IconButton Shut = new IconButton { Icon = Icons.Close, Caption = "Fechar este lado", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Fechar este lado" };
        internal readonly StepPhoto Photo = new StepPhoto { Plain = true };
        internal readonly CenterView Empty = new CenterView { BodyWidth = 350 };
        internal readonly IconButton Choose = new IconButton { Icon = Icons.Folder, Caption = "Escolher da Biblioteca", Role = ButtonRole.Accent };
        internal readonly IconButton Record = new IconButton { Icon = Icons.Record, Caption = "Gravar um macro", Role = ButtonRole.Neutral };
        internal readonly PulseDot Light = new PulseDot();
        internal readonly PlayButton Play = new PlayButton { Icon = Icons.Play, Caption = "Rodar", CornerRadius = 11 };
        internal readonly NoteBox Warning = new NoteBox { Warn = true };
        internal readonly IconButton First = new IconButton { Role = ButtonRole.Accent, CaptionFont = Fonts.Control }, Second = new IconButton { Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        internal readonly Segmented Mode = Seg("Modo", "Emulador", "Tela do PC", "Autoclique");
        internal readonly Segmented Speed = Seg("Velocidade", "0,5x", "1x", "2x", "5x", "10x");
        internal readonly Segmented Until = Seg("Até quando", "Até eu parar", "Por um tempo");
        internal readonly Segmented Unit = Seg("Unidade do intervalo", "ms", "s");
        internal readonly Segmented Side = Seg("Botão do mouse", "Esquerdo", "Direito");
        internal readonly Segmented GuideShows = Seg("O que aparece por cima do jogo", "Foto", "Passos", "Ambos");
        internal readonly Stepper Minutes = new Stepper { Minimum = 1, Maximum = 100000, Suffix = " min", AccessibleName = "Minutos até terminar sozinho" };
        internal readonly Stepper Interval = new Stepper { Minimum = 10, Maximum = 600000, Increment = 10, AccessibleName = "Um clique a cada" };
        internal readonly ToggleSwitch GuideSwitch = new ToggleSwitch(), KeysSwitch = new ToggleSwitch();
        internal readonly SettingLine Guide, Keys;
        internal readonly IconButton Prepare = new IconButton { Caption = "Preparar já", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Preparar o jogo agora, sem rodar" };
        internal readonly MoreRow More = new MoreRow { Caption = "Mais opções" };
        // "Mais opções".
        internal readonly IconButton Back = new IconButton { Icon = Icons.Left, Role = ButtonRole.Ghost, AccessibleName = "Voltar" };
        internal readonly IconButton GameWay = Way("Trocar"), KeysWay = Way("Mudar"), OverlayWay = Way("Ajustar"), FolderWay = new IconButton { Icon = Icons.Folder, Role = ButtonRole.Neutral, AccessibleName = "Abrir a pasta dos macros" };
        internal readonly SettingLine GameRow, KeysRow, OverlayRow, FileRow;
        internal readonly IconButton Over = Act(Icons.Eye, "Ver os passos por cima do jogo"), Copy = Act(Icons.Copy, "Duplicar…"),
                                     Export = Act(Icons.Export, "Exportar…"), Unbind = Act(Icons.Info, "Tirar a proteção da janela…");

        private struct Words { public string Text; public Font Font; public int Tone; public Rectangle At; public ContentAlignment Align; public bool Wrap; }
        private readonly List<Words> _words = new List<Words>();
        private readonly List<Rectangle> _lines = new List<Rectangle>();
        private readonly HashSet<Control> _used = new HashSet<Control>();
        private Rectangle _clock, _risk, _info;   // the icons before some of the words
        private RunLook _look = new RunLook();
        private bool _more, _chosen;

        internal bool Syncing { get; private set; }    // set while the values come from the macro
        internal RunLook Shown { get { return _look; } }
        internal bool Chosen { get { return _chosen; } set { if (_chosen == value) return; _chosen = value; Invalidate(); } }

        private static Segmented Seg(string name, params string[] items)
        {
            var s = new Segmented { Fill = true, AccessibleName = name };
            s.SetItems(items);
            return s;
        }
        private static IconButton Way(string caption) { return new IconButton { Caption = caption, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Inset = 10, Middle = true, AccessibleName = caption }; }
        private static IconButton Act(string icon, string caption) { return new IconButton { Icon = icon, Caption = caption, Role = ButtonRole.Ghost, CaptionFont = Fonts.Body, Inset = 8, AccessibleName = caption }; }

        internal RunPane()
        {
            Radius = 12;
            AccessibleRole = AccessibleRole.Grouping;
            Guide = new SettingLine(GuideSwitch, 38, 22, "Preparar antes de rodar", "Você ajusta a câmera e confirma o início");
            Keys = new SettingLine(KeysSwitch, 38, 22, "Mostrar teclas e cliques sobre o jogo", "");
            GameRow = new SettingLine(GameWay, 72, 30, "Jogo", "");
            KeysRow = new SettingLine(KeysWay, 72, 30, "Teclas", "");
            OverlayRow = new SettingLine(OverlayWay, 72, 30, "Teclas e cliques sobre o jogo", "Tamanho e lugar, na página Janela.");
            FileRow = new SettingLine(FolderWay, 30, 30, "Arquivo", "");
            Empty.SetWays(Choose, Record);
            // From 5 on, by fives: half an hour is not twenty five presses away.
            Minutes.NextOf = delegate(int v, int way) { return way > 0 ? v < 5 ? v + 1 : (v / 5 + 1) * 5 : v <= 5 ? v - 1 : (v - 1) / 5 * 5; };
            foreach (Control c in new Control[] { Title, Acts, Shut, Photo, Empty, Light, Play, Warning, First, Second, Mode, Speed, Interval, Unit, Side, Until, Minutes,
                                                  Guide, GuideShows, Prepare, Keys, Back, GameRow, KeysRow, OverlayRow, FileRow, Over, Copy, Export, Unbind, More })
            {
                c.Visible = false;
                Controls.Add(c);
            }
            More.Click += delegate { Flip(true); };
            Back.Click += delegate { Flip(false); };
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // Its first page again: another macro, or one that started.
        internal void Reset() { if (_more) Flip(false); }
        internal bool OnMore { get { return _more; } }

        private void Flip(bool more)
        {
            if (_more == more) return;
            bool here = KeyboardFocus.IsIn(this);
            _more = more;
            Lay();
            if (here) (more ? (Control)Back : More).Select();
            if (Turned != null) Turned(this, EventArgs.Empty);
        }
        // Its other page may ask for another height.
        internal event EventHandler Turned;

        internal void Show(RunLook look)
        {
            _look = look;
            if (look.Locked || look.Blank || look.Bare) _more = false;
            Syncing = true;
            try
            {
                // (Its name and "⋯" say why they do nothing while it runs.)
                Title.FlowName = look.Name;
                Light.Color = look.Light;
                Light.Pulsing = look.Pulse;
                if (look.Half) Photo.Show(look.Scene, look.Picture, look.Missing);
                Play.Caption = look.Press;
                Play.Icon = look.PressIcon;
                Play.Role = look.Stops ? ButtonRole.Danger : look.Quiet ? ButtonRole.Neutral : ButtonRole.Accent;
                Play.Large = !look.Half;
                Play.Hint = look.Key.Length > 0 ? "tecla " + look.Key : "";
                Play.Enabled = look.CanPress;
                Play.AccessibleName = look.Press + (look.Key.Length > 0 ? ", tecla " + look.Key : "");
                Warning.Text = look.Warns ? look.Say : "";
                First.Caption = First.AccessibleName = look.First;
                Second.Caption = Second.AccessibleName = look.Second;
                Mode.SelectedIndex = look.Mode;
                Speed.SelectedIndex = look.Speed;
                Until.SelectedIndex = look.Timed ? 1 : 0;
                Minutes.Value = look.Minutes;
                Unit.SelectedIndex = look.Seconds ? 1 : 0;
                Interval.Increment = look.Seconds ? 1 : 10;
                Interval.Minimum = look.Seconds ? 1 : 10;
                Interval.Maximum = look.Seconds ? 600 : 600000;
                Interval.Value = look.Interval;
                Side.SelectedIndex = look.Right ? 1 : 0;
                GuideSwitch.Checked = look.GuideOn;
                GuideShows.Off.Clear();
                if (!look.HasPhoto) { GuideShows.Off.Add(0); GuideShows.Off.Add(2); }
                GuideShows.SelectedIndex = look.HasPhoto ? look.GuideShows : 1;
                GuideShows.Invalidate();
                KeysSwitch.Checked = look.KeysOn;
                Keys.Hint = look.KeysHint;
                GameRow.Hint = look.Game;
                GameWay.Caption = GameWay.AccessibleName = look.GameWay;
                GameWay.Visible = look.GameWay.Length > 0;
                KeysRow.Hint = look.Hotkeys;
                FileRow.Hint = look.File;
                More.Hint = look.Half && look.Guides ? "preparar, jogo, teclas, arquivo" : "jogo, teclas, arquivo";
                More.Enabled = !look.Locked;
                foreach (Control c in new Control[] { Mode, Speed, Until, Minutes, Unit, Interval, Side, Guide, GuideShows, Prepare, Keys }) c.Enabled = !look.Locked;
                Copy.Enabled = look.CanCopy;
                Export.Enabled = look.CanExport;
                Empty.Set("", false, null, "", look.BlankHead, look.BlankWords, "");
            }
            finally { Syncing = false; }
            AccessibleName = look.Half ? look.Blank ? look.Name + ", " + look.About : look.Name : "Como roda";
            Lay();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        // The height its page asks for at this width.
        internal int HeightAt(int width) { return Place(width, 0, false); }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            Place(Width, Height, true);
            // (What the window says over it comes and goes by itself.)
            foreach (Control c in Controls) if (!(c is PageNotice)) c.Visible = _used.Contains(c);
            Invalidate();
        }

        // Puts everything in place, top to bottom; `place` false: only the height.
        private int Place(int width, int height, bool place)
        {
            if (place)
            {
                _words.Clear();
                _lines.Clear();
                _used.Clear();
                _clock = _risk = _info = Rectangle.Empty;
            }
            Action<Control, int, int, int, int> put = delegate(Control c, int x, int y, int w, int h)
            {
                if (!place) return;
                c.Bounds = new Rectangle(x, y, w, h);
                _used.Add(c);
            };
            int pad = S(16), inner = Math.Max(S(120), width - pad * 2);
            if (_look.Blank) return Blank(width, height, pad, inner, place, put);
            return _more ? MorePage(pad, inner, place, put) : RunPage(height, pad, inner, place, put);
        }

        private void Say(string text, Font font, int tone, Rectangle at, ContentAlignment align, bool wrap, bool place)
        {
            if (place && !string.IsNullOrEmpty(text)) _words.Add(new Words { Text = text, Font = font, Tone = tone, At = at, Align = align, Wrap = wrap });
        }

        private int Head(int pad, int inner, bool place, Action<Control, int, int, int, int> put)
        {
            int y = S(12), side = _look.Blank ? 0 : S(30);
            if (_look.Blank && _look.CanClose) side = Shut.NaturalWidth;
            if (_look.Blank) Say(_look.Name, Fonts.Heading, 1, new Rectangle(pad, y, inner - side, S(24)), ContentAlignment.MiddleLeft, false, place);
            else put(Title, pad - S(4), y, Math.Min(inner - side, Title.NaturalWidth + S(2)), S(24));
            if (_look.Blank) { if (_look.CanClose) put(Shut, pad + inner - side, y, side, S(30)); }
            else put(Acts, pad + inner - side + S(4), y - S(2), side, side);
            Say(_look.About, Fonts.Small, 1, new Rectangle(pad, y + S(25), inner - side, S(17)), ContentAlignment.MiddleLeft, false, place);
            return y + S(25 + 17 + 10);
        }

        private int Blank(int width, int height, int pad, int inner, bool place, Action<Control, int, int, int, int> put)
        {
            int y = Head(pad, inner, place, put), need = Math.Max(S(210), Empty.HeightAt(inner));
            put(Empty, pad, y, inner, Math.Max(need, height - y - S(14)));
            return y + need + S(14);
        }

        // The photo of a side: as tall as its shape, and the first to give way.
        private const int PhotoLeast = 120;

        private int RunPage(int height, int pad, int inner, bool place, Action<Control, int, int, int, int> put)
        {
            int gap = S(_look.Half ? 10 : 13), y = S(16);
            if (_look.Half)
            {
                y = Head(pad, inner, place, put);
                int photo = S(PhotoLeast);
                if (place) photo = Math.Max(photo, Math.Min((int)Math.Round(inner * 0.516), photo + height - NeedFrom(pad, inner)));
                put(Photo, pad, y, inner, photo);
                y += photo + gap;
            }
            // How it stands.
            put(Light, pad - S(3), y + S(4), S(14), S(14));
            // The state whole; the note with what is left, or the short one, or none.
            int state = Draw.MeasureText(_look.State, Fonts.StatusLine, 0f).Width + S(3), left = inner - S(18), note = 0;
            foreach (string said in new[] { _look.Note, _look.NoteShort })
            {
                int w = said.Length == 0 ? 0 : Draw.MeasureText(said, Fonts.Small, 0f).Width + S(3);
                if (w == 0 || state + S(10) + w > left) continue;
                note = w;
                Say(said, Fonts.Small, 2, new Rectangle(pad + inner - note, y, note, S(22)), ContentAlignment.MiddleRight, false, place);
                break;
            }
            Say(_look.State, Fonts.StatusLine, 3, new Rectangle(pad + S(18), y, left - (note > 0 ? note + S(10) : 0), S(22)), ContentAlignment.MiddleLeft, false, place);
            y += S(22) + gap;
            put(Play, pad, y, inner, S(_look.Half ? 44 : 54));
            y += S(_look.Half ? 44 : 54) + S(8);
            y = Told(pad, inner, y, place, put);
            // How it runs.
            if (!_look.Half && (!_look.Bare || _look.Modes)) y = Line(pad, inner, y + gap, place) + gap; else y += gap;
            int half = (inner - S(12)) / 2;
            bool beside = _look.Half && half >= S(226) && !_look.Auto && !_look.Flow;
            if (!_look.Half && _look.Modes) y = Choice("Modo", "", Mode, pad, y, inner, place, put) + gap;
            if (_look.Bare)
            {
                if (_look.Foot.Length == 0) return y - gap + S(16);
            }
            else if (_look.Auto)
            {
                string pace = Pace(_look.Interval * (_look.Seconds ? 1000 : 1));
                Choice("Um clique a cada", pace, null, pad, y, inner, place, put);
                put(Interval, pad, y + S(22), inner - S(116), S(34));
                put(Unit, pad + inner - S(108), y + S(22), S(108), S(34));
                y += S(56) + gap;
                y = Choice("Botão do mouse", "", Side, pad, y, inner, place, put) + gap;
            }
            else
            {
                if (!_look.Flow)
                {
                    if (place && _look.Risky) _risk = new Rectangle(pad + Draw.MeasureText("Velocidade", Fonts.SmallBold, 0f).Width + S(8), y + S(1), S(14), S(14));
                    int end = Choice("Velocidade", "", Speed, pad, y, beside ? half : inner, place, put);
                    if (!beside) y = end + gap;
                }
                y = Choice("Até quando", "", Until, beside ? pad + inner - half : pad, y, beside ? half : inner, place, put);
                if (_look.Timed)
                {
                    y += S(6);
                    if (place) _clock = new Rectangle(pad, y + S(8), S(14), S(14));
                    Say("Termina sozinho depois de", Fonts.Small, 1, new Rectangle(pad + S(22), y, inner - S(22 + 108), S(30)), ContentAlignment.MiddleLeft, false, place);
                    put(Minutes, pad + inner - S(104), y, S(104), S(30));
                    y += S(30);
                }
                y += gap;
            }
            if (!_look.Half && !_look.Auto && !_look.Bare)
            {
                y = Line(pad, inner, y, place) + gap;
                y = Guided(pad, inner, y, place, put, gap);
            }
            if (!_look.Half && _look.Keys && !_look.Bare)
            {
                int kh = Math.Max(S(22), Keys.HeightAt(inner));
                put(Keys, pad, y, inner, kh);
                y += kh + gap;
            }
            // At its foot: the rest, or why it is not here now.
            int foot = _look.Foot.Length > 0 ? Draw.MeasureWrappedHeight(_look.Foot, Fonts.Small, inner - S(22)) + S(2) : S(34);
            int need = y - gap + S(10) + foot + S(_look.Foot.Length > 0 ? 16 : 10);
            int at = place ? Math.Max(y - gap + S(10), height - foot - S(_look.Foot.Length > 0 ? 16 : 10)) : 0;
            if (_look.Foot.Length > 0)
            {
                if (place) _info = new Rectangle(pad, at + S(1), S(14), S(14));
                Say(_look.Foot, Fonts.Small, 1, new Rectangle(pad + S(22), at, inner - S(22), foot), ContentAlignment.TopLeft, true, place);
            }
            else put(More, pad - S(MoreRow.Outset), at, inner + S(MoreRow.Outset) * 2, foot);
            return need;
        }
        private int NeedFrom(int pad, int inner) { return RunPage(0, pad, inner, false, delegate { }); }

        // What it says under the button: a sentence, or a warning and its ways out.
        private int Told(int pad, int inner, int y, bool place, Action<Control, int, int, int, int> put)
        {
            if (_look.Say.Length == 0) return y;
            if (!_look.Warns)
            {
                int h = Draw.MeasureWrappedHeight(_look.Say, Fonts.Small, inner) + S(1);
                Say(_look.Say, Fonts.Small, 1, new Rectangle(pad, y, inner, h), ContentAlignment.TopLeft, true, place);
                return y + h;
            }
            int wh = Warning.HeightFor(inner);
            put(Warning, pad, y, inner, wh);
            y += wh;
            if (_look.First.Length == 0) return y;
            int gap = S(8), fw = First.NaturalWidth + S(2), sw = _look.Second.Length == 0 ? 0 : Second.NaturalWidth + S(2);
            y += gap;
            put(First, pad, y, Math.Min(inner, fw), S(34));
            if (sw > 0)
            {
                bool beside = fw + gap + sw <= inner;
                if (!beside) y += S(34) + gap;
                put(Second, beside ? pad + fw + gap : pad, y, Math.Min(inner, sw), S(34));
            }
            return y + S(34);
        }

        private int Guided(int pad, int inner, int y, bool place, Action<Control, int, int, int, int> put, int gap)
        {
            if (!_look.Guides) return y;
            int gh = Guide.HeightAt(inner);
            put(Guide, pad, y, inner, gh);
            y += gh;
            if (_look.GuideOn)
            {
                int pw = Prepare.NaturalWidth;
                y += S(8);
                put(GuideShows, pad, y, inner - pw - S(6), S(34));
                put(Prepare, pad + inner - pw, y, pw, S(34));
                y += S(34);
            }
            return y + gap;
        }

        // A name, its options under it (null: the caller puts them), and a word on its right.
        private int Choice(string name, string beside, Control options, int x, int y, int w, bool place, Action<Control, int, int, int, int> put)
        {
            int bw = beside.Length == 0 ? 0 : Draw.MeasureText(beside, Fonts.Small, 0f).Width + S(3);
            Say(name, Fonts.SmallBold, _look.Locked ? 4 : 1, new Rectangle(x, y, w - bw, S(16)), ContentAlignment.MiddleLeft, false, place);
            if (bw > 0) Say(beside, Fonts.Small, _look.Locked ? 4 : 2, new Rectangle(x + w - bw, y, bw, S(16)), ContentAlignment.MiddleRight, false, place);
            if (options != null) put(options, x, y + S(22), w, S(34));
            return y + S(56);
        }

        private int Line(int x, int w, int y, bool place)
        {
            if (place) _lines.Add(new Rectangle(x, y, w, 1));
            return y + 1;
        }

        // "10 cliques por segundo".
        internal static string Pace(int ms)
        {
            if (ms <= 0) return "";
            if (ms == 1000) return "1 clique por segundo";
            double n = ms < 1000 ? 1000.0 / ms : 60000.0 / ms;
            string many = Math.Round(n, 1).ToString("0.#").Replace('.', ',');
            return many + (many == "1" ? " clique por " : " cliques por ") + (ms < 1000 ? "segundo" : "minuto");
        }

        private int MorePage(int pad, int inner, bool place, Action<Control, int, int, int, int> put)
        {
            int y = S(12), gap = S(13);
            put(Back, pad - S(8), y + S(4), S(28), S(28));
            Say(_look.Name, Fonts.Heading, 0, new Rectangle(pad + S(26), y, inner - S(26), S(22)), ContentAlignment.MiddleLeft, false, place);
            Say("Mais opções", Fonts.Small, 2, new Rectangle(pad + S(26), y + S(22), inner - S(26), S(17)), ContentAlignment.MiddleLeft, false, place);
            y += S(39) + gap;
            if (_look.Half && _look.Guides) { y = Guided(pad, inner, y, place, put, gap); y = Line(pad, inner, y, place) + gap; }
            foreach (var row in new[] { GameRow, KeysRow, Keys, OverlayRow, FileRow })
            {
                if (row == GameRow && _look.Game.Length == 0) continue;
                if ((row == OverlayRow || row == Keys) && !_look.Keys) continue;
                if (row == Keys && !_look.Half) continue;   // on the first page
                int h = Math.Max(S(row == Keys ? 22 : 34), row.HeightAt(inner));
                put(row, pad, y, inner, h);
                y += h + gap;
            }
            y = Line(pad, inner, y, place) + S(6);
            foreach (var act in new[] { Over, Copy, Export, Unbind })
            {
                if (act == Over && !_look.CanLook) continue;
                if (act == Unbind && !_look.CanUnbind) continue;
                put(act, pad - S(8), y, inner + S(16), S(34));
                y += S(34);
            }
            return y + S(12);
        }

        public string CutReport()
        {
            if (Width <= 0 || Height <= 0) return null;
            foreach (var w in _words)
            {
                if (!w.Wrap && Draw.MeasureText(w.Text, w.Font, 0f).Width > w.At.Width + 1 && w.Text != _look.Name && w.Text != _look.About) return "\"" + w.Text + "\" não cabe em " + w.At.Width + " px";
                if (w.Wrap && Draw.MeasureWrappedHeight(w.Text, w.Font, w.At.Width) > w.At.Height + 1) return "\"" + w.Text + "\" não cabe em " + w.At.Height + " px de altura";
            }
            int need = HeightAt(Width);
            return need > Height + 1 ? "o painel precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = Prep(e);
            // Of two sides, the one the record key works on.
            if (_look.Half && _chosen) Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), S(12), Color.FromArgb(150, T.Accent), 1.5f);
            using (var veil = new SolidBrush(Color.FromArgb(T.IsDark ? 24 : 32, T.Text))) foreach (var l in _lines) g.FillRectangle(veil, l);
            foreach (var w in _words)
            {
                var ink = w.Tone == 0 ? T.Text : w.Tone == 1 ? T.TextSecondary : w.Tone == 2 ? T.Muted
                        : w.Tone == 4 ? Theme.Blend(T.TextSecondary, T.Surface, 0.45) : _look.Ink.IsEmpty ? T.Text : _look.Ink;
                Draw.Text(g, w.Text, w.Font, ink, w.At, w.Align, 0f, w.Wrap);
            }
            if (!_clock.IsEmpty) Icons.Paint(g, Icons.Clock, _clock, T.TextSecondary);
            if (!_info.IsEmpty && _look.Foot.Length > 0) Icons.Paint(g, Icons.Info, _info, T.TextSecondary);
            if (!_risk.IsEmpty) Icons.Paint(g, Icons.Warning, _risk, T.WarningInk);
        }
    }
}
