using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the page with no flow yet: what a flow is, how to start one and,
    // beside it, a finished one as the map draws it. The example is only
    // painted: nothing there answers a click.
    internal sealed class FlowWelcome : ThemedControl, IPlate
    {
        public readonly TextLabel Head = new TextLabel { Font = Fonts.Big, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        public readonly TextLabel Body = new TextLabel { Font = Fonts.Lead, Wrap = true, Secondary = true, TextAlign = ContentAlignment.TopLeft };
        public readonly IconButton First = new IconButton { Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Inset = 18 };
        public readonly IconButton Record = new IconButton { Icon = Icons.Record, Caption = "Gravar um macro", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        public readonly IconButton Import = new IconButton { Icon = Icons.Import, Caption = "Abrir um fluxo que me mandaram", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };

        private const int ExampleW = 580, ExampleH = 316, ExampleTop = 26;   // the frame, and its title over it
        private bool _example = true, _failed;
        private Rectangle _frame;

        public FlowWelcome()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            foreach (Control c in new Control[] { Head, Body, First, Record, Import }) Controls.Add(c);
        }

        // `macros`: whether the Library has one to start with; `error`: the
        // flows could not be read (null: there is none yet).
        public void Set(bool macros, string error)
        {
            _failed = error != null;
            Head.Text = _failed ? "Não consegui abrir seus fluxos" : "Um fluxo olha a tela e decide sozinho";
            Body.Text = _failed ? error : "Você escolhe o que roda e mostra as telas que importam. Quando uma delas aparece, ele clica, troca de macro ou recomeça.";
            First.Icon = _failed || macros ? "" : Icons.Record;
            First.Caption = _failed ? "Tentar novamente" : macros ? "Escolher o primeiro macro" : "Gravar o primeiro macro";
            Record.Visible = _records = !_failed && macros;
            Import.Visible = !_failed;
            AccessibleDescription = _failed ? "" : "Um exemplo de fluxo pronto: Entrar e andar roda uma vez; quando a barra do chefe aparece, o fluxo avança para Colocar unidades; quando a tela de vitória aparece, ele clica e volta à etapa 1.";
        }
        private bool _records;

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // The words and buttons in a column `w` wide, at (x, y); returns the
        // height they take (`place` false: only that).
        private int Column(int x, int y, int w, int headW, bool place)
        {
            int top = y;
            Action<Control, int, int, int> put = delegate(Control c, int left, int width, int height)
            {
                if (place) c.Bounds = new Rectangle(x + left, y, width, height);
            };
            int h = Draw.MeasureWrappedHeight(Head.Text, Head.Font, headW) + S(2);
            put(Head, 0, headW, h);
            y += h + S(14);
            h = Draw.MeasureWrappedHeight(Body.Text, Body.Font, w) + S(2);
            put(Body, 0, w, h);
            y += h + S(18);
            int bh = S(40), fw = First.NaturalWidth + S(2), rw = _records ? Record.NaturalWidth + S(2) : 0;
            bool beside = fw + S(8) + rw <= w;
            put(First, 0, Math.Min(w, fw), bh);
            if (_records)
            {
                if (!beside) y += bh + S(8);
                put(Record, beside ? fw + S(8) : 0, Math.Min(w, rw), bh);
            }
            int used = fw + (_records ? S(8) + rw : 0), iw = Import.NaturalWidth + S(2);
            if (!_failed && beside && used + S(8) + iw <= w) put(Import, used + S(8), iw, bh);
            else if (!_failed)
            {
                y += bh + S(12);
                bh = S(34);
                // (Its icon starts under the words' edge.)
                put(Import, -S(IconButton.SidePadding), Math.Min(w + S(IconButton.SidePadding), iw), bh);
            }
            return y + bh - top;
        }

        // Lays it out in `room`; returns the height it asks for.
        public int Arrange(Rectangle room)
        {
            int edge = S(room.Width < S(760) ? 28 : 56), most = S(384), ex = S(ExampleW), ew = room.Width - edge * 2;
            int gap = S(48), text = Math.Min(most, ew - gap - ex), h;
            bool beside = !_failed && text >= S(320);
            if (beside)
            {
                // The pair in the middle, a little above it.
                gap = Math.Min(S(76), ew - ex - text);
                int x = (room.Width - text - gap - ex) / 2, mid = room.Height / 2 - S(12);
                h = Column(0, 0, text, Math.Min(text, S(330)), false);
                int tall = Math.Max(h, S(ExampleH + ExampleTop));
                mid = Math.Max(mid, tall / 2 + S(16));
                Bounds = new Rectangle(room.X, room.Y, room.Width, Math.Max(room.Height, tall + S(32)));
                Column(x, mid - h / 2, text, Math.Min(text, S(330)), true);
                _frame = new Rectangle(x + text + gap, mid - S(ExampleH + ExampleTop) / 2 + S(ExampleTop), ex, S(ExampleH));
                _example = true;
            }
            else
            {
                int w = Math.Min(ew, S(660)), x = (room.Width - w) / 2;
                h = Column(0, 0, w, w, false);
                int example = S(18 + ExampleTop + ExampleH);
                // In a small window the example comes only where it fits whole.
                _example = !_failed && ew >= ex && h + example + S(28) <= room.Height;
                int all = h + (_example ? example : 0);
                Bounds = new Rectangle(room.X, room.Y, room.Width, Math.Max(room.Height, all + S(28)));
                int y = Math.Max(S(14), (Height - all) / 2);
                Column(x, y, w, w, true);
                _frame = new Rectangle(x, y + h + S(18 + ExampleTop), ex, S(ExampleH));
            }
            Invalidate();
            return Height;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            var paper = FlowMap.PaperOf(T);
            Draw.FillRounded(g, box, S(12), paper);
            var state = g.Save();
            using (var inside = Draw.Rounded(box, S(12)))
            using (var pen = new Pen(Color.FromArgb(T.IsDark ? 9 : 14, T.Text)))
            {
                g.SetClip(inside, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.None;
                int step = Math.Max(4, S(20));
                for (int x = step; x < Width; x += step) g.DrawLine(pen, x, 0, x, Height);
                for (int y = step; y < Height; y += step) g.DrawLine(pen, 0, y, Width, y);
            }
            g.Restore(state);
            Draw.StrokeRounded(g, box, S(12), T.RaisedBorder, 1f);
            if (_example) PaintExample(g, paper);
        }

        // ---- the example ----

        private void PaintExample(Graphics g, Color paper)
        {
            Draw.Text(g, "Um exemplo de fluxo pronto", Fonts.Body, T.Muted, new Rectangle(_frame.X + S(15), _frame.Y - S(ExampleTop), _frame.Width, S(18)), ContentAlignment.MiddleLeft);
            Draw.FillRounded(g, _frame, S(14), Theme.Blend(paper, T.TitleBar, 0.35));
            Draw.StrokeRounded(g, _frame, S(14), T.RaisedBorder, 1f);
            using (var pen = new Pen(Theme.Apart(Theme.Blend(paper, T.Text, 0.36), paper, 3.6), Math.Max(1f, 1.6f * DeviceDpi / 96f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(pen, At(141, 84), At(141, 98));
                g.DrawLine(pen, At(141, 162), At(141, 184));
                g.DrawLines(pen, new[] { At(136, 179), At(141, 184.5), At(146, 179) });
                g.DrawLine(pen, At(268, 213), At(310, 213));
            }
            Stage(g, 14, 30, "1", "Entrar e andar", "6 passos · uma vez");
            Reaction(g, 14, 98, 0, "Barra do chefe", Icons.Next, "Só olha e avança");
            Stage(g, 14, 186, "2", "Colocar unidades", "9 passos · uma vez");
            Reaction(g, 310, 181, 1, "Vitória", Icons.Undo, "Clica e volta à etapa 1");
            Legend(g, 291, 39, "Comece por um macro", "Os cliques que você gravou.");
            Legend(g, 291, 111, "Mostre a tela que importa", "Um pedaço da foto do jogo basta.");
            Legend(g, 15, 257, "Diga o que roda depois", "Para baixo, o fluxo avança.");
            Legend(g, 311, 257, "E como ele reage", "Para o lado: clica e fica, ou volta.");
        }

        private Point At(double x, double y) { return new Point(_frame.X + S(x), _frame.Y + S(y)); }
        private Rectangle Box(double x, double y, double w, double h) { return new Rectangle(_frame.X + S(x), _frame.Y + S(y), S(w), S(h)); }

        private void Legend(Graphics g, int x, int y, string head, string words)
        {
            Draw.Text(g, head, Fonts.Semi, T.Text, Box(x, y, 262, 18), ContentAlignment.MiddleLeft);
            Draw.Text(g, words, Fonts.Small, T.TextSecondary, Box(x, y + 18, 262, 17), ContentAlignment.MiddleLeft);
        }

        private void Stage(Graphics g, int x, int y, string number, string name, string words)
        {
            var r = Box(x, y, 254, 54);
            Draw.FillRounded(g, r, S(10), T.Box);
            Draw.StrokeRounded(g, r, S(10), T.RaisedBorder, 1f);
            var ball = Box(x + 12, y + 16, 22, 22);
            using (var b = new SolidBrush(T.Selected)) g.FillEllipse(b, ball);
            Draw.Text(g, number, Fonts.SmallBold, T.Text, ball, ContentAlignment.MiddleCenter);
            Draw.Text(g, name, Fonts.Name, T.Text, Box(x + 45, y + 9, 200, 19), ContentAlignment.MiddleLeft);
            Draw.Text(g, words, Fonts.Small, T.TextSecondary, Box(x + 45, y + 28, 200, 17), ContentAlignment.MiddleLeft);
        }

        private void Reaction(Graphics g, int x, int y, int scene, string name, string glyph, string words)
        {
            var r = Box(x, y, 254, 64);
            Draw.FillRounded(g, r, S(10), T.Surface);
            Draw.StrokeRounded(g, r, S(10), T.RaisedBorder, 1f);
            Scene(g, Box(x + 7, y + 8, 88, 48), scene);
            Draw.Text(g, name, Fonts.Semi, T.Text, Box(x + 106, y + 14, 142, 18), ContentAlignment.MiddleLeft);
            Icons.Paint(g, glyph, Box(x + 106, y + 34.5, 13, 13), T.Muted);
            Draw.Text(g, words, Fonts.Small, T.TextSecondary, Box(x + 124, y + 33, 126, 17), ContentAlignment.MiddleLeft);
        }

        // The made-up game: a field and a road (the caller clips its corners).
        internal static void Field(Graphics g, Rectangle r)
        {
            float k = r.Width / 88f;
            Func<float, float, float, float, RectangleF> at = delegate(float x, float y, float w, float h) { return new RectangleF(r.X + x * k, r.Y + y * k, w * k, h * k); };
            using (var sky = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(70, 112, 168), Color.FromArgb(150, 184, 210), 90f)) g.FillRectangle(sky, r);
            using (var hill = new SolidBrush(Color.FromArgb(86, 128, 104)))
            {
                g.FillEllipse(hill, at(-18, 24, 62, 30));
                g.FillEllipse(hill, at(34, 22, 76, 34));
            }
            using (var grass = new SolidBrush(Color.FromArgb(66, 106, 72))) g.FillRectangle(grass, at(0, 33, 88, 16));
            using (var road = new SolidBrush(Color.FromArgb(128, 98, 74)))
                g.FillPolygon(road, new[] { at(38, 33, 0, 0).Location, at(50, 33, 0, 0).Location, at(62, 49, 0, 0).Location, at(26, 49, 0, 0).Location });
        }

        // A game's screen, made up: a field with the boss' bar on top (0), the
        // window of a won round over it (1), and the piece a reaction looks for.
        private void Scene(Graphics g, Rectangle r, int kind)
        {
            var state = g.Save();
            using (var edge = Draw.Rounded(r, S(6))) g.SetClip(edge, CombineMode.Intersect);
            float k = r.Width / 88f;
            Func<float, float, float, float, RectangleF> at = delegate(float x, float y, float w, float h) { return new RectangleF(r.X + x * k, r.Y + y * k, w * k, h * k); };
            Action<Color, RectangleF> fill = delegate(Color c, RectangleF a) { using (var b = new SolidBrush(c)) g.FillRectangle(b, a); };
            Field(g, r);
            RectangleF cut;
            if (kind == 0)
            {
                fill(Color.FromArgb(40, 18, 22), at(12, 5, 64, 6));
                fill(Color.FromArgb(214, 62, 66), at(13, 6, 50, 4));
                cut = at(9, 2, 70, 11);
            }
            else
            {
                fill(Color.FromArgb(120, 8, 12, 18), new RectangleF(r.X, r.Y, r.Width, r.Height));
                fill(Color.FromArgb(28, 34, 48), at(14, 4, 60, 41));
                fill(Color.FromArgb(188, 138, 34), at(26, 33, 36, 8));
                using (var f = new Font("Segoe UI", 6.4f * k, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(Color.FromArgb(246, 214, 122)))
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString("VITÓRIA!", f, b, at(14, 7, 60, 14), mid);
                cut = at(20, 6, 48, 16);
            }
            using (var pen = new Pen(Theme.Lighten(T.Accent, 0.35), Math.Max(1.4f, 1.6f * k))) g.DrawRectangle(pen, cut.X, cut.Y, cut.Width, cut.Height);
            g.Restore(state);
        }
    }
}
