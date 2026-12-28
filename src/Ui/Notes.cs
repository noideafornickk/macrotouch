using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.3.3: small parts of the capture bar and of the reaction's window.

    // A verdict in one line: a pill tinted by its kind, with its icon.
    public class VerdictChip : ThemedControl
    {
        public enum Kind { None, Ok, Warn }
        private Kind _kind;
        private string _text = "";

        public VerdictChip() { TabStop = false; Height = 22; }

        public Kind State { get { return _kind; } }
        public string Say { get { return _text; } }

        public void Set(Kind kind, string text)
        {
            text = text ?? "";
            if (_kind == kind && _text == text) return;
            _kind = kind;
            _text = text;
            Invalidate();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private int TextX { get { return Px(9) + Px(12) + Px(6); } }

        // The width the whole text takes on one line (it is laid out at most that wide).
        public int NeedWidth
        {
            get { return _text.Length == 0 ? 0 : TextX + Draw.MeasureText(_text, Fonts.SmallBold, 0f).Width + Px(12); }
        }

        // One line when it fits in `width`, else the lines it wraps into.
        public int HeightFor(int width)
        {
            if (_kind == Kind.None || _text.Length == 0) return 0;
            if (NeedWidth <= width) return Px(22);
            return Draw.MeasureWrappedHeight(_text, Fonts.SmallBold, Math.Max(1, width - TextX - Px(12))) + Px(8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_kind == Kind.None || _text.Length == 0) return;
            var g = Prep(e);
            var c = _kind == Kind.Ok ? T.Success : T.Warning;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            int r = Math.Min(box.Height / 2, Px(11));
            Draw.FillRounded(g, box, r, Color.FromArgb(26, c));
            Draw.StrokeRounded(g, box, r, Color.FromArgb(90, c), 1f);
            int icon = Px(12), x = Px(9);
            bool one = Height <= Px(24);
            Icons.Paint(g, _kind == Kind.Ok ? Icons.Check : Icons.Warning, new Rectangle(x, one ? (Height - icon) / 2 : Px(5), icon, icon), c);
            x = TextX;
            if (one) Draw.Text(g, _text, Fonts.SmallBold, c, new Rectangle(x, 0, Width - x - Px(6), Height), ContentAlignment.MiddleLeft);
            else Draw.Text(g, _text, Fonts.SmallBold, c, new Rectangle(x, Px(4), Width - x - Px(8), Height - Px(6)), ContentAlignment.TopLeft, 0f, true);
        }
    }

    // A note in a tinted box, with its icon: what changed and is not saved
    // yet (the reaction's window), or a warning.
    public class NoteBox : ThemedControl
    {
        public bool Warn;
        public string Icon = Icons.Check;   // a warning always has its own
        // 3.6: what to do about it, as the last words of the note ("Escolher").
        // The whole note is then a button.
        private string _way = "";
        private bool _down;

        public NoteBox() { TabStop = false; }

        public string Way
        {
            get { return _way; }
            set
            {
                _way = value ?? "";
                bool on = _way.Length > 0;
                SetStyle(ControlStyles.Selectable, on);
                TabStop = on;
                Cursor = on ? Cursors.Hand : Cursors.Default;
                AccessibleRole = on ? AccessibleRole.PushButton : AccessibleRole.StaticText;
                Say();
                Invalidate();
            }
        }

        private void Say() { AccessibleName = _way.Length > 0 ? (Text ?? "") + " " + _way : Text; }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnTextChanged(EventArgs e) { Say(); Invalidate(); base.OnTextChanged(e); }

        private int WordsWidth(int width) { return Math.Max(1, width - Px(10) - Px(14) - Px(8) - Px(10)); }

        // How tall it is at `width` with its text.
        public int HeightFor(int width)
        {
            if (string.IsNullOrEmpty(Text)) return 0;
            if (_way.Length > 0) return LayWords(null, Point.Empty, WordsWidth(width)) + Px(15);
            return Draw.MeasureWrappedHeight(Text, Fonts.Small, WordsWidth(width)) + Px(14);
        }

        // The words of the note, then the ones of its button, line by line
        // (painted when `g` is given). The height they take.
        private int LayWords(Graphics g, Point from, int width)
        {
            int line = Draw.MeasureText("Ág", Fonts.Small, 0f).Height + Px(1);
            int space = Draw.MeasureText("a a", Fonts.Small, 0f).Width - Draw.MeasureText("aa", Fonts.Small, 0f).Width;
            int x = 0, y = 0;
            var ink = T.WarningInk;
            for (int part = 0; part < 2; part++)
            {
                bool way = part == 1;
                var f = way ? Fonts.SmallBold : Fonts.Small;
                // The button's words stay together.
                foreach (var word in way ? new[] { _way } : (Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int w = Draw.MeasureText(word, f, 0f).Width;
                    if (x > 0 && x + space + w > width) { x = 0; y += line; }
                    else if (x > 0) x += space;
                    if (g != null)
                    {
                        var at = new Rectangle(from.X + x, from.Y + y, w + Px(4), line);
                        Draw.Text(g, word, f, way && Hover ? T.Text : ink, at, ContentAlignment.TopLeft);
                        if (way)
                            using (var pen = new Pen(Color.FromArgb(way && Hover ? 220 : 150, Hover ? T.Text : ink)))
                                g.DrawLine(pen, at.X, at.Bottom - Px(1), at.X + w, at.Bottom - Px(1));
                    }
                    x += w;
                }
            }
            return y + line;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _way.Length > 0) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_way.Length > 0 && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(Text)) return;
            var g = Prep(e);
            var c = Warn ? T.Warning : T.Accent;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Warn)
            {
                // 3.6: a warning says it by its own colour, without a frame.
                Draw.FillRounded(g, box, Px(9), Theme.Blend(T.Surface, T.Warning, _down ? 0.16 : Hover && _way.Length > 0 ? 0.14 : 0.10));
                if (ShowsFocus) Draw.StrokeRounded(g, box, Px(9), Color.FromArgb(190, T.Warning), 1.5f);
                Icons.Paint(g, Icons.Warning, new Rectangle(Px(10), Px(8), Px(14), Px(14)), T.WarningInk);
                var at = new Point(Px(10) + Px(14) + Px(8), Px(7));
                if (_way.Length > 0) LayWords(g, at, WordsWidth(Width));
                else Draw.Text(g, Text, Fonts.Small, T.WarningInk, new Rectangle(at.X, at.Y, WordsWidth(Width), Height - Px(12)), ContentAlignment.TopLeft, 0f, true);
                return;
            }
            Draw.FillRounded(g, box, Px(8), Color.FromArgb(20, c));
            Draw.StrokeRounded(g, box, Px(8), Color.FromArgb(110, c), 1f);
            int icon = Px(14), x = Px(10);
            Icons.Paint(g, Icon, new Rectangle(x, Px(8), icon, icon), c);
            x += icon + Px(8);
            Draw.Text(g, Text, Fonts.Small, T.TextSecondary, new Rectangle(x, Px(7), Width - x - Px(10), Height - Px(12)), ContentAlignment.TopLeft, 0f, true);
        }
    }

    // The steps of a capture, numbered, the current one marked and the done
    // ones checked (Congelar › Recortar › Clicar).
    public class StepPills : ThemedControl
    {
        private readonly List<string> _names = new List<string>();
        private int _current;

        public StepPills() { TabStop = false; Height = 22; }

        public void SetSteps(IList<string> names, int current)
        {
            _names.Clear();
            if (names != null) _names.AddRange(names);
            _current = current;
            Invalidate();
        }

        public int Current { get { return _current; } }
        public IList<string> Names { get { return _names.AsReadOnly(); } }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private int PillWidth(int i)
        {
            var f = i == _current ? Fonts.Tab : Fonts.Chip;
            return Px(3) + Px(16) + Px(5) + Draw.MeasureText(_names[i], f, 0f).Width + Px(8);
        }

        public int NeedWidth
        {
            get
            {
                int w = 0;
                for (int i = 0; i < _names.Count; i++) w += PillWidth(i) + (i > 0 ? Px(18) : 0);
                return w;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int x = 0, h = Height;
            for (int i = 0; i < _names.Count; i++)
            {
                if (i > 0)
                {
                    int s = Px(10);
                    Icons.Paint(g, Icons.Right, new Rectangle(x + (Px(18) - s) / 2, (h - s) / 2, s, s), Theme.Blend(T.Muted, T.TitleBar, 0.4));
                    x += Px(18);
                }
                int w = PillWidth(i);
                bool on = i == _current, done = i < _current;
                var pill = new Rectangle(x, 0, w - 1, h - 1);
                if (on)
                {
                    Draw.FillRounded(g, pill, h / 2, Color.FromArgb(30, T.Accent));
                    Draw.StrokeRounded(g, pill, h / 2, Color.FromArgb(140, T.Accent), 1f);
                }
                int d = Px(16);
                var dot = new Rectangle(x + Px(3), (h - d) / 2, d, d);
                using (var b = new SolidBrush(on ? T.AccentFill : done ? Color.FromArgb(56, T.Accent) : T.Surface)) g.FillEllipse(b, dot);
                if (done) Icons.Paint(g, Icons.Check, Rectangle.Inflate(dot, -Px(3), -Px(3)), T.Accent);
                else Draw.Text(g, (i + 1).ToString(), Fonts.Tiny, on ? T.AccentText : T.TextSecondary, dot, ContentAlignment.MiddleCenter);
                int tx = dot.Right + Px(5);
                Draw.Text(g, _names[i], on ? Fonts.Tab : Fonts.Chip, on ? T.Text : done ? T.TextSecondary : T.Muted,
                          new Rectangle(tx, 0, x + w - tx, h), ContentAlignment.MiddleLeft);
                x += w;
            }
        }
    }

    // A paragraph with **marked** words in bold (the questions, 3.3.3). Text
    // is the paragraph without the marks: what the tests and the layout
    // check read.
    public class RichLabel : TextLabel
    {
        private sealed class Piece { public string Word; public bool Bold; public bool Space; public bool Break; }
        private readonly List<Piece> _pieces = new List<Piece>();

        public RichLabel() { Wrap = true; TextAlign = ContentAlignment.TopLeft; }

        public void SetMarkup(string markup)
        {
            _pieces.Clear();
            var plain = new System.Text.StringBuilder();
            bool bold = false;
            string s = markup ?? "";
            var word = new System.Text.StringBuilder();
            Action flush = delegate { if (word.Length > 0) { _pieces.Add(new Piece { Word = word.ToString(), Bold = bold }); word.Length = 0; } };
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '*' && i + 1 < s.Length && s[i + 1] == '*') { flush(); bold = !bold; i++; continue; }
                if (s[i] == '\r') continue;
                plain.Append(s[i]);
                // 3.6: a number and what it counts stay on one line ("2 s").
                bool counted = s[i] == ' ' && i > 0 && char.IsDigit(s[i - 1]) && i + 1 < s.Length && char.IsLetter(s[i + 1]);
                if (s[i] == ' ' && !counted) { flush(); _pieces.Add(new Piece { Space = true }); }
                else if (s[i] == '\n') { flush(); _pieces.Add(new Piece { Break = true }); }
                else word.Append(s[i]);
            }
            flush();
            Text = plain.ToString();
            Invalidate();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private int LineHeight { get { return Draw.MeasureText("Ág", Fonts.Body, 0f).Height + Px(3); } }

        // How tall it is at `width` (never less than the plain paragraph).
        public int HeightFor(int width)
        {
            int rich = LayWords(width, null);
            int plain = Draw.MeasureWrappedHeight(Text, Fonts.Body, width) + Px(2);
            return Math.Max(rich, plain);
        }

        // The lines the paragraph takes at `width` (for the tests).
        internal int LinesFor(int width) { return LayWords(width, null) / Math.Max(1, LineHeight); }

        // Lays the words out left to right, wrapping, a line break where the
        // text has one, and a word wider than the line broken where it must;
        // paints them when `g` is given.
        private int LayWords(int width, Graphics g)
        {
            if (_pieces.Count == 0) return 0;
            int lineH = LineHeight;
            int space = Draw.MeasureText("a a", Fonts.Body, 0f).Width - Draw.MeasureText("aa", Fonts.Body, 0f).Width;
            int x = 0, y = 0;
            bool pending = false;
            foreach (var p in _pieces)
            {
                if (p.Space) { pending = true; continue; }
                if (p.Break) { y += lineH; x = 0; pending = false; continue; }
                var f = p.Bold ? Fonts.BodyBold : Fonts.Body;
                string rest = p.Word;
                while (rest.Length > 0)
                {
                    string part = rest;
                    int w = Draw.MeasureText(part, f, 0f).Width;
                    int sx = x + (pending && x > 0 ? space : 0);
                    if (sx + w > width && x > 0) { y += lineH; sx = 0; }
                    if (sx + w > width)
                    {
                        // Longer than a whole line (a path): as much as fits, the rest below.
                        int n = 1;
                        while (n < part.Length && Draw.MeasureText(part.Substring(0, n + 1), f, 0f).Width <= width - sx) n++;
                        part = part.Substring(0, n);
                        w = Draw.MeasureText(part, f, 0f).Width;
                    }
                    if (g != null)
                        Draw.Text(g, part, f, p.Bold ? T.Text : ForeColor, new Rectangle(sx, y, w + Px(6), lineH), ContentAlignment.TopLeft);
                    x = sx + w;
                    pending = false;
                    rest = rest.Substring(part.Length);
                    if (rest.Length > 0) { y += lineH; x = 0; }
                }
            }
            return y + lineH;
        }

        protected override void OnPaint(PaintEventArgs e) { LayWords(Width, e.Graphics); }
    }

    // What a question is about, apart from its text: an icon of its kind and
    // its name ("Novo fluxo"), in a small rounded box.
    public class ObjectChip : TextLabel
    {
        public string Icon = "";
        public ObjectChip() { Height = 28; Font = Fonts.Control; }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private int TextLeft { get { return Px(8) + (Icon.Length > 0 ? Px(15) + Px(7) : 0); } }

        public int NeedWidth
        {
            get { return TextLeft + Draw.MeasureText(Text ?? "", Fonts.Control, 0f).Width + Px(14); }
        }

        // One line when the name fits in `width`; a long one wraps (it was cut with "…").
        public int HeightFor(int width)
        {
            if (NeedWidth <= width) return Px(28);
            return Draw.MeasureWrappedHeight(Text ?? "", Fonts.Control, Math.Max(1, width - TextLeft - Px(10))) + Px(12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, Px(8), T.Surface);
            Draw.StrokeRounded(g, box, Px(8), T.Border, 1f);
            bool one = Height <= Px(30);
            int x = Px(8);
            if (Icon.Length > 0)
            {
                int s = Px(15);
                Icons.Paint(g, Icon, new Rectangle(x, one ? (Height - s) / 2 : Px(6), s, s), T.Accent);
                x += s + Px(7);
            }
            if (one) Draw.Text(g, Text, Fonts.Control, T.Text, new Rectangle(x, 0, Math.Max(1, Width - x - Px(8)), Height), ContentAlignment.MiddleLeft);
            else Draw.Text(g, Text, Fonts.Control, T.Text, new Rectangle(x, Px(5), Math.Max(1, Width - x - Px(8)), Height - Px(8)), ContentAlignment.TopLeft, 0f, true);
        }
    }

    // The question's icon in a tinted square: red when something goes or
    // is lost, the accent otherwise.
    public class IconBadge : ThemedControl
    {
        public string Icon = "";
        public bool Danger;
        public IconBadge() { TabStop = false; Size = new Size(40, 40); }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var c = Danger ? Color.FromArgb(255, 123, 114) : T.Accent;
            var tint = Danger ? T.Danger : T.Accent;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, Px(11), Color.FromArgb(44, tint));
            int s = Px(20);
            Icons.Paint(g, Icon, new Rectangle((Width - s) / 2, (Height - s) / 2, s, s), c);
        }
    }

    // A picture in a small rounded box: the one of now, the cut being made, or
    // the whole picture with the cut and the clicks on it; a tag at the bottom.
    public class ThumbBox : ThemedControl
    {
        private Bitmap _picture;
        public Rectangle Cut = Rectangle.Empty;          // on the picture, outlined
        public readonly List<Point> Clicks = new List<Point>();   // on the picture, numbered dots
        public string Tag2 = "";
        public string EmptyText = "sem imagem ainda";

        public ThumbBox() { TabStop = false; }

        // The box owns the picture from here (the one before is disposed).
        public Bitmap Picture
        {
            get { return _picture; }
            set
            {
                if (ReferenceEquals(_picture, value)) return;
                if (_picture != null) _picture.Dispose();
                _picture = value;
                Invalidate();
            }
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Draw.Rounded(box, Px(7)))
            {
                using (var b = new SolidBrush(Color.FromArgb(11, 15, 16))) g.FillPath(b, path);
                if (_picture != null)
                {
                    var state = g.Save();
                    g.SetClip(path);
                    double k = Math.Min(Width / (double)_picture.Width, Height / (double)_picture.Height);
                    int w = Math.Max(1, (int)Math.Round(_picture.Width * k)), h = Math.Max(1, (int)Math.Round(_picture.Height * k));
                    var dest = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(_picture, dest);
                    g.PixelOffsetMode = PixelOffsetMode.Default;
                    if (!Cut.IsEmpty)
                    {
                        var c = new Rectangle(dest.Left + (int)(Cut.X * k), dest.Top + (int)(Cut.Y * k), Math.Max(2, (int)(Cut.Width * k)), Math.Max(2, (int)(Cut.Height * k)));
                        using (var pen = new Pen(T.Accent, Math.Max(1f, Px(3) / 2f))) g.DrawRectangle(pen, c);
                    }
                    int d = Px(12);
                    for (int i = 0; i < Clicks.Count; i++)
                    {
                        var p = new Point(dest.Left + (int)((Clicks[i].X + 0.5) * k), dest.Top + (int)((Clicks[i].Y + 0.5) * k));
                        var cr = new Rectangle(p.X - d / 2, p.Y - d / 2, d, d);
                        using (var fill = new SolidBrush(T.AccentFill)) g.FillEllipse(fill, cr);
                        using (var ring = new Pen(Color.White, 1f)) g.DrawEllipse(ring, cr);
                    }
                    g.Restore(state);
                }
                else
                {
                    int icon = Px(18);
                    Icons.Paint(g, Icons.Photo, new Rectangle((Width - icon) / 2, (Height - icon) / 2 - Px(6), icon, icon), T.Muted);
                    Draw.Text(g, EmptyText, Fonts.Small, T.Muted, new Rectangle(0, Height / 2 + Px(4), Width, Px(16)), ContentAlignment.MiddleCenter);
                }
                using (var pen = new Pen(T.Border)) g.DrawPath(pen, path);
            }
            if (!string.IsNullOrEmpty(Tag2) && _picture != null)
            {
                var ts = Draw.MeasureText(Tag2, Fonts.Small, 0f);
                var pill = new Rectangle(Px(4), Height - ts.Height - Px(4), Math.Min(Width - Px(8), ts.Width + Px(8)), ts.Height);
                using (var b = new SolidBrush(Color.FromArgb(185, 0, 0, 0))) g.FillRectangle(b, pill);
                Draw.Text(g, Tag2, Fonts.Small, Color.White, pill, ContentAlignment.MiddleCenter);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _picture != null) { _picture.Dispose(); _picture = null; }
            base.Dispose(disposing);
        }
    }
}
