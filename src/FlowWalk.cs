using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: one of the screens the preview waits for.
    internal sealed class WalkScreen
    {
        public string Id = "", Name = "";
        public string Words = "";          // what comes of it, whole
        public string Warn = "";           // something to know before following it
        public string Lacks = "";          // why it cannot be followed ("" it can)
    }

    // 3.6: the preview in the panel: the screen that just appeared, where the
    // flow is, and the screens it looks for there, each saying what comes of
    // it. A click on one is that screen appearing. Nothing here runs.
    internal sealed class WalkCard : ThemedControl
    {
        private readonly List<WalkRow> _rows = new List<WalkRow>();
        private readonly TextLabel _cap = new TextLabel { Text = "E se aparecer…", Font = Fonts.Eyebrow, Muted = true, Tag = "muted" };
        private readonly TextLabel _foot = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private string _said = "", _saidWords = "", _number = "", _name = "", _line = "";
        private bool _waits, _warn;
        private Rectangle _saidBox, _hereBox;

        public Func<string, MapRow> PictureOf;
        public event Action<string> Picked;      // its id
        public event Action<string> Refused;     // the id of one that cannot be followed

        public WalkCard()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            Controls.Add(_cap);
            Controls.Add(_foot);
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }

        // The screen that appeared ("" none yet) and what came of it.
        public void SetSaid(string name, string words) { _said = name ?? ""; _saidWords = words ?? ""; }

        // Where the flow is: its number ("" a wait), its name and what it does there.
        public void SetHere(string number, bool waits, string name, string line, bool warn)
        {
            _number = number ?? "";
            _waits = waits;
            _name = name ?? "";
            _line = line ?? "";
            _warn = warn;
        }

        public void SetScreens(IList<WalkScreen> screens, string foot)
        {
            while (_rows.Count > screens.Count)
            {
                var gone = _rows[_rows.Count - 1];
                _rows.RemoveAt(_rows.Count - 1);
                Controls.Remove(gone);
                gone.Dispose();
            }
            while (_rows.Count < screens.Count)
            {
                var row = new WalkRow(this);
                row.ApplyTheme(T);
                row.Chosen += delegate(WalkScreen s)
                {
                    if (s.Lacks.Length > 0) { if (Refused != null) Refused(s.Id); }
                    else if (Picked != null) Picked(s.Id);
                };
                _rows.Add(row);
                Controls.Add(row);
            }
            for (int i = 0; i < screens.Count; i++) { _rows[i].TabIndex = i; _rows[i].Set(screens[i]); }
            _cap.Visible = screens.Count > 0;
            _foot.Text = foot ?? "";
            AccessibleName = (_said.Length > 0 ? "Apareceu " + _said + ". " + _saidWords + " " : "") + "Está em: " + _name + ". " + _line;
            Invalidate();
        }

        // For the tests.
        internal string SaidText { get { return _said.Length == 0 ? "" : "Apareceu " + _said + " | " + _saidWords; } }
        internal string HereText { get { return (_number.Length > 0 ? _number + " | " : "") + _name + " | " + _line; } }
        internal string FootText { get { return _foot.Text; } }
        internal IList<WalkRow> Screens { get { return _rows.AsReadOnly(); } }

        public int HeightAt(int width) { return Lay(width, false); }
        public void Relayout() { Height = Lay(Width, true); Invalidate(true); }

        private int Lay(int width, bool place)
        {
            int pad = S(16), inner = Math.Max(S(160), width - pad * 2), y = 0;
            if (_said.Length > 0)
            {
                int h = S(9) + S(18) + Draw.MeasureWrappedHeight(_saidWords, Fonts.Small, inner - S(48)) + S(11);
                if (place) _saidBox = new Rectangle(pad, y, inner, h);
                y += h + S(8);
            }
            else if (place) _saidBox = Rectangle.Empty;
            int line = Draw.MeasureWrappedHeight(_line, Fonts.Small, inner - S(57)), here = Math.Max(S(56), S(10) + S(19) + line + S(11));
            if (place) _hereBox = new Rectangle(pad, y, inner, here);
            y += here + S(12);
            if (_rows.Count > 0)
            {
                if (place) _cap.Bounds = new Rectangle(pad, y, inner, S(16));
                y += S(16) + S(8);
                foreach (var row in _rows)
                {
                    int h = row.HeightAt(inner);
                    if (place) row.Bounds = new Rectangle(pad, y, inner, h);
                    y += h + S(8);
                }
            }
            if (_foot.Text.Length > 0)
            {
                int h = Draw.MeasureWrappedHeight(_foot.Text, Fonts.Small, inner) + S(2);
                if (place) _foot.Bounds = new Rectangle(pad, y, inner, h);
                y += h + S(8);
            }
            else if (place) _foot.Bounds = Rectangle.Empty;
            return y;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (!_saidBox.IsEmpty)
            {
                var b = new Rectangle(_saidBox.X, _saidBox.Y, _saidBox.Width - 1, _saidBox.Height - 1);
                Draw.FillRounded(g, b, S(10), Theme.Blend(T.Input, T.Success, 0.05));
                Draw.StrokeRounded(g, b, S(10), T.RaisedBorder, 1f);
                Icons.Paint(g, Icons.Check, new Rectangle(b.X + S(12), b.Y + S(11), S(14), S(14)), T.SuccessInk);
                int x = b.X + S(36), w = b.Width - S(48);
                Draw.Text(g, "Apareceu " + _said, Fonts.Semi, T.Text, new Rectangle(x, b.Y + S(9), w, S(18)), ContentAlignment.MiddleLeft);
                Draw.Text(g, _saidWords, Fonts.Small, T.TextSecondary, new Rectangle(x, b.Y + S(27), w, b.Height - S(29)), ContentAlignment.TopLeft, 0f, true);
            }
            if (!_hereBox.IsEmpty)
            {
                var b = new Rectangle(_hereBox.X + 1, _hereBox.Y + 1, _hereBox.Width - 3, _hereBox.Height - 3);
                Draw.FillRounded(g, b, S(10), T.Picked);
                Draw.StrokeRounded(g, b, S(10), T.Accent, Math.Max(1.5f, 1.5f * S(100) / 100f));
                var ball = new Rectangle(b.X + S(11), b.Y + (b.Height - S(22)) / 2, S(22), S(22));
                if (_number.Length > 0)
                {
                    using (var f = new SolidBrush(T.AccentFill)) g.FillEllipse(f, ball);
                    Draw.Text(g, _number, Fonts.SmallBold, T.AccentText, ball, ContentAlignment.MiddleCenter);
                }
                else Icons.Paint(g, _waits ? Icons.Clock : Icons.Stop, Rectangle.Inflate(ball, -S(2), -S(2)), T.Text);
                int x = b.X + S(44), w = b.Width - S(54);
                Draw.Text(g, _name, Fonts.Name, T.Text, new Rectangle(x, b.Y + S(9), w, S(19)), ContentAlignment.MiddleLeft);
                Draw.Text(g, _line, Fonts.Small, _warn ? T.WarningInk : T.TextSecondary, new Rectangle(x, b.Y + S(28), w, b.Height - S(30)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // One of them: its picture, its name and what comes of it.
        internal sealed class WalkRow : ThemedControl
        {
            private readonly WalkCard _card;
            private WalkScreen _s = new WalkScreen();
            private bool _down;
            public event Action<WalkScreen> Chosen;

            public WalkRow(WalkCard card)
            {
                _card = card;
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                AccessibleRole = AccessibleRole.PushButton;
            }

            internal WalkScreen Screen { get { return _s; } }

            public void Set(WalkScreen s)
            {
                _s = s;
                Cursor = s.Lacks.Length == 0 ? Cursors.Hand : Cursors.Default;
                AccessibleName = "Se aparecer " + s.Name + ": " + (s.Lacks.Length > 0 ? s.Lacks : s.Words) + (s.Warn.Length > 0 ? " " + s.Warn : "");
                Invalidate();
            }

            private int S(int v) { return LogicalToDeviceUnits(v); }
            private int WordsX { get { return S(83); } }
            private int WordsRoom(int width) { return Math.Max(S(60), width - WordsX - S(32)); }

            public int HeightAt(int width)
            {
                int w = WordsRoom(width);
                int h = S(5) + S(18) + Draw.MeasureWrappedHeight(_s.Lacks.Length > 0 ? _s.Lacks : _s.Words, Fonts.Small, w) +
                        (_s.Warn.Length > 0 ? Draw.MeasureWrappedHeight(_s.Warn, Fonts.Small, w) + S(1) : 0) + S(6);
                return Math.Max(S(54), h);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
                base.OnMouseDown(e);
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool was = _down;
                _down = false;
                Invalidate();
                base.OnMouseUp(e);
                if (was && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location) && Chosen != null) Chosen(_s);
            }
            protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                {
                    if (!KeyRepeat && Chosen != null) Chosen(_s);
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                bool can = _s.Lacks.Length == 0;
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                if (can) Draw.FillRounded(g, box, S(10), _down ? Theme.Darken(T.Ghost, 0.08) : Hover ? T.SurfaceHover : T.Raised);
                Draw.StrokeRounded(g, box, S(10), ShowsFocus ? Color.FromArgb(190, T.Accent) : T.RaisedBorder, 1f);
                var pic = new Rectangle(S(8), (Height - S(40)) / 2, S(64), S(40));
                float k = S(100) / 100f;
                var row = _card.PictureOf == null ? null : _card.PictureOf(_s.Id);
                if (row == null || (row.Thumb == null && row.Frame == null)) ReactionPhoto.PaintMissing(g, T, pic, S(6), k, Fonts.Control);
                else ReactionPhoto.Paint(g, T, pic, S(6), k, row.Frame, row.Thumb, row.Cut, row.Clicks, row.Aspect, true, false);
                int x = WordsX, w = WordsRoom(Width), y = S(5);
                Draw.Text(g, _s.Name, Fonts.Semi, T.Text, new Rectangle(x, y, w, S(18)), ContentAlignment.MiddleLeft);
                y += S(18);
                string words = can ? _s.Words : _s.Lacks;
                int h = Draw.MeasureWrappedHeight(words, Fonts.Small, w);
                Draw.Text(g, words, Fonts.Small, can ? T.TextSecondary : T.WarningInk, new Rectangle(x, y, w, h + S(2)), ContentAlignment.TopLeft, 0f, true);
                y += h + S(1);
                if (_s.Warn.Length > 0) Draw.Text(g, _s.Warn, Fonts.Small, T.WarningInk, new Rectangle(x, y, w, Height - y), ContentAlignment.TopLeft, 0f, true);
                if (can) Icons.Paint(g, Icons.Right, new Rectangle(Width - S(24), (Height - S(14)) / 2, S(14), S(14)), Hover ? T.Text : T.Muted);
            }
        }
    }

    // 3.6: a long list of lines to read (a macro's steps), each as tall as its
    // words need: only what shows is painted, so its length does not matter.
    internal sealed class LinesView : ThemedControl
    {
        private readonly List<string> _lines = new List<string>();
        private int[] _tops = { 0 };       // where each one starts, and the end of the last
        private int _laid = -1;            // the width they were measured for
        private int _top, _rest, _grab = -1, _grabTop;

        public LinesView()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }

        internal IList<string> Lines { get { return _lines.AsReadOnly(); } }

        public void Show(IEnumerable<string> lines)
        {
            _lines.Clear();
            _lines.AddRange(lines);
            _top = _rest = 0;
            _laid = -1;
            Invalidate();
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        private int RowH { get { return S(26); } }
        private int TextWidth { get { return Math.Max(S(40), Width - S(32)); } }
        private int All { get { LayLines(); return _tops[_lines.Count]; } }
        private int Most { get { return Math.Max(0, All - Height); } }

        private void LayLines()
        {
            int w = TextWidth;
            if (_laid == w) return;
            _laid = w;
            _tops = new int[_lines.Count + 1];
            for (int i = 0; i < _lines.Count; i++)
            {
                bool fits = Draw.MeasureText(_lines[i], Fonts.Small, 0f).Width <= w;
                _tops[i + 1] = _tops[i] + (fits ? RowH : Draw.MeasureWrappedHeight(_lines[i], Fonts.Small, w) + S(9));
            }
        }

        // The line at that height of the list.
        private int LineAt(int y)
        {
            int at = Array.BinarySearch(_tops, y);
            return Math.Max(0, Math.Min(_lines.Count - 1, at >= 0 ? at : ~at - 1));
        }

        private void Go(int top)
        {
            int v = Math.Max(0, Math.Min(Most, top));
            if (v == _top) return;
            _top = v;
            Invalidate();
        }

        private Rectangle Thumb
        {
            get
            {
                if (Most == 0 || Height < S(40)) return Rectangle.Empty;
                int h = Math.Max(S(24), (int)((long)Height * Height / All));
                return new Rectangle(Width - S(7), (int)((long)(Height - h) * _top / Most), S(5), h);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Go(_top); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _rest += e.Delta * S(56);
            int px = _rest / 120;
            _rest -= px * 120;
            Go(_top - px);
            Wheel.Handled(e);
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                var t = Thumb;
                if (!t.IsEmpty && e.X >= Width - S(12))
                {
                    if (e.Y >= t.Top && e.Y <= t.Bottom) { _grab = e.Y; _grabTop = _top; }
                    else Go(_top + (e.Y < t.Top ? -Height : Height));
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_grab >= 0) { int span = Math.Max(1, Height - Thumb.Height); Go(_grabTop + (int)((long)(e.Y - _grab) * Most / span)); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _grab = -1; base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { _grab = -1; base.OnMouseCaptureChanged(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode) { case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End: return true; }
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int page = Math.Max(RowH, Height - RowH), to = _top;
            if (e.KeyCode == Keys.Down) to += RowH; else if (e.KeyCode == Keys.Up) to -= RowH;
            else if (e.KeyCode == Keys.PageDown) to += page; else if (e.KeyCode == Keys.PageUp) to -= page;
            else if (e.KeyCode == Keys.Home) to = 0; else if (e.KeyCode == Keys.End) to = Most;
            else { base.OnKeyDown(e); return; }
            Go(to);
            e.Handled = true;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int pad = S(16), w = TextWidth;
            LayLines();
            for (int i = LineAt(_top); i < _lines.Count; i++)
            {
                int y = _tops[i] - _top, h = _tops[i + 1] - _tops[i];
                if (y >= Height) break;
                Draw.Text(g, _lines[i], Fonts.Small, T.TextSecondary, new Rectangle(pad, y, w, h), ContentAlignment.MiddleLeft, 0f, h > RowH);
            }
            var t = Thumb;
            if (!t.IsEmpty) Draw.FillRounded(g, t, S(2), Theme.Blend(T.Border, T.Text, _grab >= 0 || Hover ? 0.35 : 0.15));
            if (ShowsFocus) Draw.StrokeRounded(g, new Rectangle(S(4), 0, Width - S(9), Height - 1), S(6), Color.FromArgb(120, T.Accent), 1f);
        }
    }
}
