using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // A picture shown whole inside its box (letterboxed), or a note when there
    // is none. For the cut a step or a reaction looks for.
    internal sealed class PictureBox2 : ThemedControl
    {
        private Bitmap _bmp;
        public string EmptyText = "Nenhuma imagem ainda";

        public PictureBox2() { TabStop = false; Size = new Size(180, 110); }

        public Bitmap Picture
        {
            get { return _bmp; }
            set { if (_bmp != null && _bmp != value) _bmp.Dispose(); _bmp = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, T.Input);
            if (_bmp != null)
            {
                double k = Math.Min((Width - 12) / (double)_bmp.Width, (Height - 12) / (double)_bmp.Height);
                k = Math.Min(k, 3.0);
                int w = Math.Max(1, (int)(_bmp.Width * k)), h = Math.Max(1, (int)(_bmp.Height * k));
                g.InterpolationMode = k >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_bmp, new Rectangle((Width - w) / 2, (Height - h) / 2, w, h));
            }
            else Draw.Text(g, EmptyText, Fonts.Small, T.Muted, r, ContentAlignment.MiddleCenter);
            Draw.StrokeRounded(g, r, 8, T.Border, 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; }
            base.Dispose(disposing);
        }
    }

    // "Procurar este botão" for one step: its picture, where to look, what to
    // do when it is not there. Works on a copy; Result is what OK keeps (null:
    // the step clicks where it was recorded, as before). 3.3.3: in blocks
    // (Botão, Onde procurar, Se não achar), as the reaction's window.
    internal sealed class StepFindForm : ChromeForm
    {
        private readonly int _stepNumber;
        private readonly CaptureFunc _capture;
        private readonly ViewFunc _view;
        private StepFind _find;
        private readonly PictureBox2 _pic = new PictureBox2();
        private readonly TextLabel _intro, _secButton, _secWhere, _secElse, _capWait, _capScore, _unitWait, _unitScore, _result;
        private readonly Divider _lineButton = new Divider(), _lineWhere = new Divider(), _lineElse = new Divider();
        private readonly Segmented _where = new Segmented { Stretch = true };
        private readonly Segmented _else = new Segmented { Stretch = true };
        private readonly Stepper _wait = new Stepper { Minimum = 0, Maximum = 60, Increment = 1 };
        private readonly Stepper _score = new Stepper { Minimum = StepFind.MinMinScore, Maximum = 99, Increment = 1 };
        private readonly IconButton _grab, _test, _remove, _cancel, _ok;
        private bool _syncing;

        public StepFind Result { get; private set; }

        public StepFindForm(Theme theme, Settings settings, int stepNumber, StepFind current, CaptureFunc capture, ViewFunc view)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _stepNumber = stepNumber;
            _capture = capture;
            _view = view;
            _find = current == null ? null : current.Clone();
            Text = "Procurar este botão";
            ShowInTaskbar = false;
            KeyPreview = true;
            Bar.Title = "Procurar este botão";
            Bar.Subtitle = "Passo " + stepNumber;
            Bar.Badge = Icons.Cursor;
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = false;
            ClientSize = new Size(Px(540), Px(452));

            _intro = Kit.Muted(this, "Antes de clicar, o passo procura o botão no jogo e clica onde ele estiver. " +
                                     "Serve para um botão que muda de lugar: grave o clique uma vez só e capture o botão.",
                               Fonts.Small, 0, 0, Px(508), Px(34), ContentAlignment.TopLeft);
            _secButton = Kit.Eyebrow(this, "Botão", 0, 0, 100);
            _secWhere = Kit.Eyebrow(this, "Onde procurar", 0, 0, 100);
            _secElse = Kit.Eyebrow(this, "Se não achar", 0, 0, 100);
            foreach (Control c in new Control[] { _lineButton, _lineWhere, _lineElse, _pic }) Controls.Add(c);
            _grab = Btn(Icons.Photo, "Capturar no jogo", 0, 0, Px(272), ButtonRole.Accent);
            _test = Btn(Icons.Eye, "Testar agora", 0, 0, Px(272), ButtonRole.Ghost);
            _remove = Btn(Icons.Trash, "Tirar a busca", 0, 0, Px(272), ButtonRole.DangerOutline);

            _where.SetItems("Na tela toda", "Perto de onde recortei");
            Controls.Add(_where);
            _else.SetItems("Pular o clique", "Clicar onde gravei", "Parar o macro");
            Controls.Add(_else);
            _capWait = Kit.Muted(this, "procurar por até", Fonts.Small, 0, 0, Px(160), Px(30), ContentAlignment.MiddleLeft);
            Controls.Add(_wait);
            _unitWait = Kit.Muted(this, "segundos", Fonts.Small, 0, 0, Px(90), Px(30), ContentAlignment.MiddleLeft);
            _capScore = Kit.Muted(this, "no mínimo", Fonts.Small, 0, 0, Px(120), Px(30), ContentAlignment.MiddleLeft);
            Controls.Add(_score);
            _unitScore = Kit.Muted(this, "%", Fonts.Small, 0, 0, Px(22), Px(30), ContentAlignment.MiddleLeft);

            _result = Kit.Muted(this, "", Fonts.Small, 0, 0, Px(300), Px(34), ContentAlignment.TopLeft);
            _result.Wrap = true;
            _cancel = Btn(Icons.Close, "Cancelar", 0, 0, Px(100), ButtonRole.Neutral);
            _ok = Btn(Icons.Check, "OK", 0, 0, Px(100), ButtonRole.Accent);

            _grab.Click += delegate { Grab(); };
            _test.Click += delegate { TestNow(); };
            _remove.Click += delegate { _find = null; Say("Sem busca: o passo clica onde foi gravado."); Sync(); };
            _where.SelectedIndexChanged += delegate { if (!_syncing && _find != null) _find.Where = _where.SelectedIndex == 1 ? "near" : "all"; };
            _else.SelectedIndexChanged += delegate { if (!_syncing && _find != null) _find.Else = _else.SelectedIndex == 1 ? "click" : _else.SelectedIndex == 2 ? "stop" : "skip"; };
            _wait.ValueChanged += delegate { if (!_syncing && _find != null) _find.WaitMs = _wait.Value * 1000; };
            _score.ValueChanged += delegate { if (!_syncing && _find != null) _find.MinScore = _score.Value; };
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _ok.Click += delegate { Result = _find; DialogResult = DialogResult.OK; Close(); };
            Bar.CloseClicked += delegate { DialogResult = DialogResult.Cancel; Close(); };

            // Tab as the window reads (the score sits with Onde procurar now).
            int tab = 0;
            foreach (Control c in new Control[] { _grab, _test, _remove, _where, _score, _else, _wait, _cancel, _ok }) c.TabIndex = tab++;

            ApplyChrome(theme, settings);
            Sync();
            FadeInOnShow();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        private IconButton Btn(string icon, string caption, int x, int y, int w, ButtonRole role)
        {
            var b = new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control, Bounds = new Rectangle(x, y, w, Px(34)) };
            Controls.Add(b);
            return b;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Say(string text) { _result.Text = text ?? ""; Relayout(); }

        // A block's title and its line to the right edge.
        private int Section(TextLabel eyebrow, Divider line, int x, int y, int w)
        {
            int tw = Draw.MeasureText(eyebrow.Text, eyebrow.Font, eyebrow.LetterSpacing).Width + Px(4);
            eyebrow.Bounds = new Rectangle(x, y, tw, Px(16));
            line.Bounds = new Rectangle(x + tw + Px(8), y + Px(8), Math.Max(1, w - tw - Px(8)), 1);
            return y + Px(22);
        }

        // Top to bottom; a long result grows the window instead of being cut.
        private void Relayout()
        {
            int pad = Px(16), inner = ClientSize.Width - pad * 2;
            int y = Bar.Bottom + Px(12);
            int h = Draw.MeasureWrappedHeight(_intro.Text, _intro.Font, inner) + Px(2);
            _intro.Bounds = new Rectangle(pad, y, inner, h);
            y += h + Px(10);

            y = Section(_secButton, _lineButton, pad, y, inner);
            int picW = Px(220), picH = Px(124);
            _pic.Bounds = new Rectangle(pad, y, picW, picH);
            int cx = pad + picW + Px(16), cw = inner - picW - Px(16);
            _grab.Bounds = new Rectangle(cx, y, cw, Px(34));
            _test.Bounds = new Rectangle(cx, y + Px(42), cw, Px(30));
            _remove.Bounds = new Rectangle(cx, y + Px(80), cw, Px(34));
            y += picH + Px(14);

            y = Section(_secWhere, _lineWhere, pad, y, inner);
            int scoreW = Px(96), minW = Draw.MeasureText(_capScore.Text, _capScore.Font, 0f).Width + Px(6), unitW = Px(22);
            _where.Bounds = new Rectangle(pad, y, inner - scoreW - minW - unitW - Px(22), Px(30));
            _capScore.Bounds = new Rectangle(_where.Right + Px(14), y, minW, Px(30));
            _score.Bounds = new Rectangle(_capScore.Right, y, scoreW, Px(30));
            _unitScore.Bounds = new Rectangle(_score.Right + Px(6), y, unitW, Px(30));
            y += Px(44);

            y = Section(_secElse, _lineElse, pad, y, inner);
            _else.Bounds = new Rectangle(pad, y, inner, Px(30));
            y += Px(38);
            int waitCapW = Draw.MeasureText(_capWait.Text, _capWait.Font, 0f).Width + Px(8);
            _capWait.Bounds = new Rectangle(pad, y, waitCapW, Px(30));
            _wait.Bounds = new Rectangle(_capWait.Right, y, scoreW, Px(30));
            _unitWait.Bounds = new Rectangle(_wait.Right + Px(6), y, Px(90), Px(30));
            y += Px(44);

            int bw = Px(100), textW = inner - bw * 2 - Px(8) - Px(12);
            h = string.IsNullOrEmpty(_result.Text) ? 0 : Draw.MeasureWrappedHeight(_result.Text, _result.Font, textW) + Px(2);
            _result.Visible = h > 0;
            _result.Bounds = new Rectangle(pad, y, textW, Math.Max(Px(16), h));
            int rowH = Math.Max(Px(34), h);
            _cancel.Bounds = new Rectangle(pad + inner - bw * 2 - Px(8), y + rowH - Px(34), bw, Px(34));
            _ok.Bounds = new Rectangle(pad + inner - bw, y + rowH - Px(34), bw, Px(34));
            y += rowH + pad;
            if (ClientSize.Height != y) ClientSize = new Size(ClientSize.Width, y);
            Kit.KeepOnScreen(this);
            Invalidate();
        }

        private void Sync()
        {
            _syncing = true;
            try
            {
                bool has = _find != null;
                Bitmap bmp = null;
                if (has)
                {
                    var px = Pixels.FromPngBase64(_find.Image, ImageFind.MaxSide);
                    if (px != null) bmp = px.ToBitmap();
                }
                _pic.Picture = bmp;
                _grab.Caption = has ? "Capturar de novo" : "Capturar no jogo";
                _grab.Role = has ? ButtonRole.Neutral : ButtonRole.Accent;
                _test.Enabled = has;
                _remove.Enabled = has;
                foreach (Control c in new Control[] { _where, _else, _wait, _score, _secWhere, _secElse, _capWait, _capScore, _unitWait, _unitScore })
                    c.Enabled = has;
                var f = _find ?? new StepFind();
                _where.SelectedIndex = f.Where == "near" ? 1 : 0;
                _else.SelectedIndex = f.Else == "click" ? 1 : f.Else == "stop" ? 2 : 0;
                _wait.Value = Math.Max(0, Math.Min(60, f.WaitMs / 1000));
                _score.Value = Math.Max(StepFind.MinMinScore, Math.Min(99, f.MinScore));
            }
            finally { _syncing = false; }
            Relayout();
        }

        private void Grab()
        {
            if (_capture == null) { Say("A captura não está disponível aqui."); return; }
            var req = new CaptureRequest
            {
                Title = "Capturar o botão · Passo " + _stepNumber,
                Owner = "Passo " + _stepNumber,
                Purpose = _find != null ? "o botão de novo, do jogo" : "o botão, do jogo",
                What = "o botão",
                Looker = "o passo",
                WantClicks = true,
                MaxClicks = 1,
                ClickInsideCut = true,
                NeedClicks = true
            };
            // The button of now: the one to wait for.
            if (_find != null)
                try { req.Current = Pixels.FromPngBase64(_find.Image, ImageFind.MaxSide); } catch { req.Current = null; }
            string why;
            var res = _capture(req, out why);
            if (res == null) { if (why != null) Say(why); return; }
            var cut = res.Frame.Crop(res.Cut);
            var click = res.Clicks.Count > 0 ? res.Clicks[0] : new Point(res.Cut.Left + res.Cut.Width / 2, res.Cut.Top + res.Cut.Height / 2);
            var keep = _find;
            _find = new StepFind
            {
                Image = cut.ToPngBase64(),
                X = res.Cut.X, Y = res.Cut.Y, W = res.Cut.Width, H = res.Cut.Height,
                RefW = res.Frame.Width, RefH = res.Frame.Height,
                ClickX = click.X - res.Cut.X, ClickY = click.Y - res.Cut.Y,
                Where = keep != null ? keep.Where : "all",
                Else = keep != null ? keep.Else : "skip",
                WaitMs = keep != null ? keep.WaitMs : 3000,
                MinScore = keep != null ? keep.MinScore : ImageFind.DefaultMinScore
            };
            string warn;
            _find = _find.Sanitized(out warn);
            Say(_find == null ? "Essa imagem não serve (" + warn + "). Capture de novo." : "Botão capturado. \"Testar agora\" confere se ele é achado na tela de agora.");
            Sync();
        }

        private void TestNow()
        {
            if (_find == null) return;
            string why = null;
            var view = _view != null ? _view(out why) : null;
            if (view == null) { Say(_view == null ? "Não dá para ver o jogo daqui." : why); return; }
            var find = _find.Clone();
            if (!(view is DesktopGameView))
            {
                // The emulator's picture comes over ADB (a few seconds at times):
                // off the window's thread, the window keeps answering.
                _test.Enabled = false;
                Say("Olhando a tela do jogo...");
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    Pixels p = null;
                    Point o = Point.Empty;
                    bool got;
                    try { got = view.Grab(out p, out o); } catch { got = false; }
                    try { BeginInvoke((Action)delegate { if (IsDisposed) return; _test.Enabled = _find != null; TestOn(find, got ? p : null, o); }); }
                    catch (InvalidOperationException) { }
                });
                return;
            }
            Pixels pic;
            Point origin;
            if (!CleanGrab.Grab(view, out pic, out origin)) pic = null;
            TestOn(find, pic, origin);
        }

        private void TestOn(StepFind find, Pixels pic, Point origin)
        {
            if (pic == null) { Say("Não consegui a imagem do jogo agora. Deixe-o aberto e visível."); return; }
            var needle = Pixels.FromPngBase64(find.Image, ImageFind.MaxSide);
            int score;
            var at = Player.LocateFind(find, needle, pic, null, out score);
            Say(at.HasValue
                ? "Achei na tela de agora, " + score + "% parecido. O clique iria no ponto " + (origin.X + at.Value.X) + ", " + (origin.Y + at.Value.Y) + " da tela."
                : "Não achei na tela de agora (o mais parecido ficou em " + score + "%; o mínimo é " + find.MinScore + "%). Deixe o botão aparecer e teste de novo.");
        }
    }
}
