using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the Controle with nothing in it: what the app does, how to start,
    // and the three things there are to do (record, check, run). The pictures
    // are only painted, of a game that does not exist.
    internal sealed class ControlWelcome : ThemedControl, IPlate, ICutCheck, IRefit
    {
        internal readonly IconButton Record = new IconButton { Icon = Icons.Record, Caption = "Gravar um macro", Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Inset = 18, AccessibleName = "Gravar um macro" };
        internal readonly IconButton Auto = new IconButton { Icon = Icons.Cursor, Caption = "Criar um autoclique", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Criar um autoclique" };
        internal readonly IconButton Library = Link(Icons.Folder, "Escolher da Biblioteca"), Import = Link(Icons.Import, "Abrir um macro que me mandaram"), Keys = Link(Icons.Keyboard, "");
        // Where the recording listens: the PC's screen, or a phone's emulator.
        internal readonly IconButton Where = Link(Icons.Monitor, "");
        private string _recordKey = "Scroll Lock", _playKey = "Pause";
        private bool _desktop = true;
        private const string Head = "Faça uma vez.\nEle repete.";
        private const string Body = "Jogue como sempre: o MacroTouch guarda os cliques e as teclas e depois faz igual, quantas vezes você quiser.";
        private Rectangle _head, _body;
        private readonly Rectangle[] _cards = new Rectangle[3];
        private bool _pictures;         // the cards have room for them
        private int _shown;             // how many cards are drawn

        private static IconButton Link(string icon, string caption) { return new IconButton { Icon = icon, Caption = caption, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, AccessibleName = caption }; }

        internal ControlWelcome()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Faça uma vez. Ele repete.";
            foreach (Control c in new Control[] { Record, Auto, Library, Import, Where, Keys }) Controls.Add(c);
            SetKeys("Scroll Lock", "Pause", true, true);
        }

        private string _drawn = "";

        // The keys as they are set now; `both`: neither was changed yet, so a
        // keyboard without them is asked about by name. `desktop`: it records
        // on the PC's screen.
        internal void SetKeys(string record, string play, bool both, bool desktop)
        {
            string drawn = record + "|" + play + "|" + both + "|" + desktop;
            if (drawn == _drawn) return;
            _drawn = drawn;
            _recordKey = record ?? "";
            _playKey = play ?? "";
            _desktop = desktop;
            Where.Caption = Where.AccessibleName = desktop ? "Meu jogo roda no emulador de celular" : "Meu jogo roda na tela do PC";
            Where.Icon = desktop ? Icons.Hand : Icons.Monitor;
            Keys.Caption = Keys.AccessibleName = both ? "Meu teclado não tem " + _recordKey + " ou " + _playKey : "Trocar as teclas";
            AccessibleDescription = Body + " 1, Grave: " + Words(0) + " 2, Confira: " + Words(1) + " 3, Rode: " + Words(2);
            Lay();
            Invalidate();
        }

        private string Words(int i)
        {
            string play = _desktop ? "jogue" : "jogue no BlueStacks";
            if (i == 0) return _recordKey.Length > 0 ? "Aperte " + _recordKey + ", " + play + " e aperte de novo." : "Aperte Gravar, " + play + " e pare quando acabar.";
            if (i == 1) return "Veja onde ele clica, passo a passo.";
            return _playKey.Length > 0 ? "Aperte " + _playKey + " para começar e para parar." : "Aperte Rodar para começar e para parar.";
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        // How much of its foot the notice covers: in a small window the words
        // and the links keep clear of it.
        private int _foot;
        internal int Foot { get { return _foot; } set { if (_foot == value) return; _foot = value; Lay(); } }

        // The words and buttons in a column `w` wide, at (x, y); the height
        // they take (`place` false: only that). `tight`: closer together.
        private int Column(int x, int y, int w, bool place, bool tight = false)
        {
            int top = y, h = Draw.MeasureWrappedHeight(Head, Fonts.Big, w) + S(2), row = S(tight ? 30 : 34);
            if (place) _head = new Rectangle(x, y, w, h);
            y += h + S(tight ? 8 : 16);
            h = Draw.MeasureWrappedHeight(Body, Fonts.Lead, w) + S(2);
            if (place) _body = new Rectangle(x, y, w, h);
            y += h + S(tight ? 10 : 18);
            int rw = Record.NaturalWidth + S(2), aw = Auto.NaturalWidth + S(2);
            bool beside = rw + S(8) + aw <= w;
            if (place) Record.Bounds = new Rectangle(x, y, Math.Min(w, rw), S(40));
            if (!beside) y += S(40 + 8);
            if (place) Auto.Bounds = new Rectangle(beside ? x + rw + S(8) : x, y, Math.Min(w, aw), S(40));
            y += S(tight ? 40 + 8 : 40 + 14);
            // (Their icons stand under the words' edge.)
            int inset = S(IconButton.SidePadding);
            foreach (var link in new[] { Library, Import, Where, Keys })
            {
                if (place) link.Bounds = new Rectangle(x - inset, y, Math.Min(w + inset, link.NaturalWidth + S(2)), row);
                y += row;
            }
            return y - top;
        }

        internal int HeightAt(int width) { return Column(0, 0, Math.Min(width - S(56), S(420)), false) + S(40); }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int edge = S(Width < S(900) ? 28 : 56), text = S(420), cardW = S(530), gap = S(64);
            _shown = 0;
            if (Width - edge * 2 >= S(340) + gap + S(400))
            {
                // Side by side, the pair in the middle, a little above it.
                int room = Width - edge * 2 - gap;
                text = Math.Min(text, Math.Max(S(340), room - cardW));
                cardW = Math.Min(cardW, room - text);
                int x = (Width - text - gap - cardW) / 2, h = Column(0, 0, text, false), ch = S(116), all = ch * 3 + S(14) * 2;
                int mid = Math.Max(Height / 2 - S(8), Math.Max(h, all) / 2 + S(16));
                Column(x, mid - h / 2, text, true);
                _pictures = true;
                _shown = 3;
                for (int i = 0; i < 3; i++) _cards[i] = new Rectangle(x + text + gap, mid - all / 2 + i * (ch + S(14)), cardW, ch);
            }
            else
            {
                int w = Math.Min(Width - edge * 2, S(520)), x = (Width - w) / 2, h = Column(0, 0, w, false), ch = S(44), all = ch * 3 + S(8) * 2;
                _pictures = false;
                bool three = h + S(22) + all + S(24) <= Height - _foot, tight = h + S(12) > Height - _foot;
                if (tight) h = Column(0, 0, w, false, true);
                int y = Math.Max(S(12), Math.Min(Height - _foot - h, (Height - h - (three ? S(22) + all : 0)) / 2));
                Column(x, y, w, true, tight);
                if (three)
                {
                    _shown = 3;
                    for (int i = 0; i < 3; i++) _cards[i] = new Rectangle(x, y + h + S(22) + i * (ch + S(8)), w, ch);
                }
            }
            Invalidate();
        }

        public string CutReport()
        {
            if (Width <= 0 || Height <= 0) return null;
            int need = Keys.Bottom + (_pictures ? S(8) : Math.Max(S(8), _foot));
            return need > Height ? "o começo do Controle precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, S(12), T.Surface);
            Draw.StrokeRounded(g, box, S(12), T.Border, 1f);
            Draw.Text(g, Head, Fonts.Big, T.Text, _head, ContentAlignment.TopLeft, 0f, true);
            Draw.Text(g, Body, Fonts.Lead, T.TextSecondary, _body, ContentAlignment.TopLeft, 0f, true);
            for (int i = 0; i < _shown; i++) PaintCard(g, i, _cards[i]);
        }

        private void PaintCard(Graphics g, int i, Rectangle r)
        {
            Draw.FillRounded(g, new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), S(12), T.Input);
            Draw.StrokeRounded(g, new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), S(12), T.Border, 1f);
            int x = r.X + S(14);
            if (_pictures)
            {
                var pic = new Rectangle(x, r.Y + (r.Height - S(88)) / 2, S(170), S(88));
                PaintScene(g, i, pic);
                x = pic.Right + S(18);
            }
            var ball = new Rectangle(x, r.Y + (r.Height - S(22)) / 2, S(22), S(22));
            using (var b = new SolidBrush(T.Selected)) g.FillEllipse(b, ball);
            Draw.Text(g, (i + 1).ToString(), Fonts.SmallBold, T.Text, ball, ContentAlignment.MiddleCenter);
            x = ball.Right + S(_pictures ? 18 : 12);
            int w = Math.Max(S(20), r.Right - S(14) - x), h = Draw.MeasureWrappedHeight(Words(i), Fonts.Small, w), top = r.Y + (r.Height - S(19) - h) / 2;
            Draw.Text(g, i == 0 ? "Grave" : i == 1 ? "Confira" : "Rode", Fonts.Name, T.Text, new Rectangle(x, top, w, S(19)), ContentAlignment.MiddleLeft);
            Draw.Text(g, Words(i), Fonts.Small, T.TextSecondary, new Rectangle(x, top + S(19), w, h + S(1)), ContentAlignment.TopLeft, 0f, true);
        }

        // Recording (0), where it clicks (1), running (2).
        private void PaintScene(Graphics g, int kind, Rectangle r)
        {
            using (var made = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var on = Graphics.FromImage(made))
                {
                    on.SmoothingMode = SmoothingMode.AntiAlias;
                    var all = new Rectangle(0, 0, r.Width, r.Height);
                    FlowWelcome.Field(on, all);
                    if (kind == 1)
                        using (var dim = new SolidBrush(Color.FromArgb(70, 8, 12, 14))) on.FillRectangle(dim, all);
                }
                var state = g.Save();
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var brush = new TextureBrush(made, WrapMode.Clamp))
                using (var path = Draw.Rounded(r, S(8)))
                {
                    brush.TranslateTransform(r.X, r.Y);
                    g.FillPath(brush, path);
                }
                g.Restore(state);
            }
            if (kind == 1)
            {
                var dots = new[] { new PointF(0.2f, 0.43f), new PointF(0.47f, 0.31f), new PointF(0.55f, 0.38f), new PointF(0.54f, 0.53f), new PointF(0.41f, 0.74f), new PointF(0.65f, 0.61f) };
                var at = Array.ConvertAll(dots, p => new PointF(r.X + p.X * r.Width, r.Y + p.Y * r.Height));
                using (var way = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1f, S(1))) { DashStyle = DashStyle.Dash }) g.DrawLines(way, at);
                float d = S(11);
                using (var pen = new Pen(Color.White, Math.Max(1.4f, 1.6f * DeviceDpi / 96f)))
                using (var b = new SolidBrush(T.AccentFill))
                    foreach (var p in at) { g.FillEllipse(b, p.X - d / 2, p.Y - d / 2, d, d); g.DrawEllipse(pen, p.X - d / 2, p.Y - d / 2, d, d); }
                return;
            }
            string words = kind == 0 ? "gravando 0:07" : "rodando · volta 12";
            int w = Draw.MeasureText(words, Fonts.SmallBold, 0f).Width + S(12 + 9 + 7 + 12 + 2), h = S(28);
            var pill = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            Draw.FillRounded(g, pill, h / 2, Color.FromArgb(230, 16, 24, 28));
            using (var b = new SolidBrush(kind == 0 ? Color.FromArgb(236, 108, 108) : Color.FromArgb(122, 222, 162))) g.FillEllipse(b, pill.X + S(12), pill.Y + (h - S(9)) / 2, S(9), S(9));
            Draw.Text(g, words, Fonts.SmallBold, Color.White, new Rectangle(pill.X + S(12 + 9 + 7), pill.Y, w - S(12 + 9 + 7), h), ContentAlignment.MiddleLeft);
        }
    }
}
