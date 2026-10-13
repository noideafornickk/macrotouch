using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // The step table in the editor: owner-drawn so the header, the row
    // selection and the per-kind glyphs follow the theme. 3.5.18: the wide
    // Controle shows the same table read only ("O que ele faz"), in two
    // blocks side by side when it is wide, its columns stretched to the room.
    public class StepList : ThemedControl
    {
        public List<Step> Steps = new List<Step>();

        // Nothing is chosen with the mouse or the keys, and no row lights up
        // under the pointer: the table only shows what the macro does.
        public bool ReadOnly;

        // 1, or 2 blocks of rows side by side (rows go on in the second block
        // where the first ends). The editor keeps one.
        private int _columns = 1;
        public int Columns
        {
            get { return _columns; }
            set { int v = value >= 2 ? 2 : 1; if (v == _columns) return; _columns = v; ClampScroll(); Invalidate(); }
        }

        // The columns grow with a wide table instead of leaving it all to
        // the last one (the editor's table keeps its own widths).
        public bool Stretch;
        // Pixels at 100%, scaled to the screen: at 125% the text grew and the
        // columns did not ("1.000 ms", "PAUSA DEPOIS" came out cut).
        public int HeaderHeight { get { return S(30); } }
        public int RowHeight { get { return S(36); } }
        private int S(int v) { return Dp.Of(this, v); }

        private int _sel = -1;
        private int _scroll;
        private int _hover = -1;

        public event EventHandler SelectionChanged;

        // A row clicked with the mouse (the selection may not even change):
        // what "Mostrar" left on listens to. Keys only move the selection.
        public event Action<int> RowClicked;

        // Rows whose path is on screen get an eye at the end of the line.
        public Func<int, bool> RowShown;

        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
        private int PadX { get { return S(12); } }
        // 3.5.2: the left margin makes room for the bars that tie a key's
        // "Segura" to its "Solta" (one step right for each key held inside
        // another): the numbers never touch them. The deepest nesting of the
        // whole list, so the columns do not move as it scrolls.
        private const int MaxBracketDepth = 4;
        private int _depth;
        private bool _brackets;
        private int LeftPad { get { return _brackets ? S(16) + Math.Min(_depth, MaxBracketDepth) * S(3) : S(12); } }
        private int BracketX(int depth) { return S(4) + Math.Min(depth, MaxBracketDepth) * S(3); }
        // For the tests: where the numbers start, and where the bars and
        // their ticks end (the deepest ones).
        internal int NumberLeft { get { return LeftPad; } }
        internal int BracketsRight { get { return BracketX(_depth) + S(4); } }
        private int C1 { get { return S(30); } }
        // 3.4: room for "Segurar direito", and for a key's cap.
        private int C2 { get { return S(104); } }
        private int C3 { get { return S(118); } }
        private int C4 { get { return S(64); } }

        // Two blocks share the width, with a gap and a line down its middle.
        private int BlockGap { get { return S(16); } }
        private int BlockWidth { get { return _columns == 2 ? Math.Max(1, (Width - BlockGap) / 2) : Width; } }
        private int BlockLeft(int block) { return block * (BlockWidth + BlockGap); }

        // The columns of a block `w` wide: the editor's widths or, stretched,
        // grown with the block (the pause keeps a share of what is left).
        private void ColumnWidths(int w, out int c1, out int c2, out int c3, out int c4)
        {
            c1 = C1; c2 = C2; c3 = C3; c4 = C4;
            if (!Stretch) return;
            int extra = w - (LeftPad + c1 + c2 + c3 + c4 + S(110) + PadX);
            if (extra <= 0) return;
            c2 += Math.Min(S(96), extra * 30 / 100);
            c3 += Math.Min(S(150), extra * 40 / 100);
            c4 += Math.Min(S(40), extra * 10 / 100);
        }

        // For the tests: the widths a block of the current size gets.
        internal int[] ColumnWidthsForTests
        {
            get { int a, b, c, d; ColumnWidths(BlockWidth, out a, out b, out c, out d); return new[] { a, b, c, d }; }
        }

        public StepList()
        {
            TabStop = true;
            Cursor = Cursors.Default;
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                int v = value < 0 || value >= Steps.Count ? -1 : value;
                if (v == _sel) { Invalidate(); return; }
                _sel = v;
                EnsureVisible(v);
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
        }

        public void Reload()
        {
            if (_sel >= Steps.Count) _sel = Steps.Count - 1;
            ClampScroll();
            Invalidate();
        }

        // Whole rows a block shows, and the rows of every block together.
        private int VisibleRows { get { return Math.Max(1, (Height - HeaderHeight - 2) / RowHeight); } }
        private int PageRows { get { return VisibleRows * _columns; } }

        // For the tests: the first row on screen.
        internal int FirstVisibleRow { get { return _scroll; } }

        private void ClampScroll()
        {
            int max = Math.Max(0, Steps.Count - PageRows);
            _scroll = Math.Max(0, Math.Min(max, _scroll));
        }

        public void EnsureVisible(int i)
        {
            if (i < 0) return;
            if (i < _scroll) _scroll = i;
            else if (i >= _scroll + PageRows) _scroll = i - PageRows + 1;
            ClampScroll();
        }

        // The row under (x, y). One block also counts the row cut by its
        // bottom edge; two blocks show whole rows only.
        internal int RowAt(int x, int y)
        {
            int rel = y - HeaderHeight - 1;
            if (rel < 0) return -1;
            int r = rel / RowHeight;
            if (_columns == 2 && r >= VisibleRows) return -1;
            int block = _columns == 2 && x >= BlockLeft(1) - BlockGap / 2 ? 1 : 0;
            int i = _scroll + block * VisibleRows + r;
            return i < Steps.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = ReadOnly ? -1 : RowAt(e.X, e.Y);
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (ReadOnly) { base.OnMouseDown(e); return; }
            Focus();
            int h = RowAt(e.X, e.Y);
            if (h >= 0)
            {
                SelectedIndex = h;
                if (e.Button == MouseButtons.Left && RowClicked != null) RowClicked(h);
            }
            base.OnMouseDown(e);
        }
        private int _wheelRest;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int before = _scroll;
            _scroll -= Wheel.Notches(ref _wheelRest, e.Delta);
            ClampScroll();
            // Taken here only when the table moved: at either end the wheel
            // goes on to what scrolls around it (the wide Controle's page).
            if (_scroll != before) { Wheel.Handled(e); Invalidate(); }
            base.OnMouseWheel(e);
        }
        protected override bool IsInputKey(Keys k) { return !ReadOnly && (k == Keys.Up || k == Keys.Down) || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (ReadOnly) { base.OnKeyDown(e); return; }
            if (e.KeyCode == Keys.Up && _sel > 0) { SelectedIndex = _sel - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Down && _sel < Steps.Count - 1) { SelectedIndex = _sel + 1; e.Handled = true; }
            // Whole pages and the ends, as in any list.
            else if (e.KeyCode == Keys.PageUp && _sel > 0) { SelectedIndex = Math.Max(0, _sel - VisibleRows); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown && _sel < Steps.Count - 1) { SelectedIndex = Math.Min(Steps.Count - 1, Math.Max(0, _sel) + VisibleRows); e.Handled = true; }
            else if (e.KeyCode == Keys.Home && Steps.Count > 0 && _sel != 0) { SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End && Steps.Count > 0 && _sel != Steps.Count - 1) { SelectedIndex = Steps.Count - 1; e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnResize(EventArgs e) { ClampScroll(); base.OnResize(e); }

        private static string Ms(int v) { return v.ToString("N0", PtBr) + " ms"; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var outer = new Rectangle(0, 0, Width - 1, Height - 1);
            int radius = S(10);
            // On the main window (read only) the table is a card like the others,
            // glass over the window's backdrop; the editor keeps its solid table.
            if (ReadOnly) using (var fill = Draw.Rounded(outer, radius)) Draw.FillCard(g, this, fill, T.Surface);
            else Draw.FillRounded(g, outer, radius, T.Surface);

            using (var clip = Draw.Rounded(outer, radius))
            {
                g.SetClip(clip);

                var pair = Macro.Pairs(Steps);
                var depths = BracketDepths(pair);
                _depth = 0;
                foreach (var d in depths) _depth = Math.Max(_depth, d);
                _brackets = false;
                for (int k = 0; k < pair.Length; k++) if (pair[k] > k) _brackets = true;
                bool keys = Steps.Exists(delegate(Step k) { return k != null && k.IsKey; });
                long total;
                var at = Macro.StartTimes(Steps, out total);
                int bw = BlockWidth;
                int c1, c2, c3, c4;
                ColumnWidths(bw, out c1, out c2, out c3, out c4);

                // Each block: the header, its rows (the next block goes on
                // where this one ends) and the bars of the keys held in it.
                for (int block = 0; block < _columns; block++)
                {
                    int bx = BlockLeft(block);
                    PaintHeader(g, bx, bw, keys, c1, c2, c3, c4);
                    int first = _scroll + block * VisibleRows;
                    int last = _columns == 2 ? first + VisibleRows - 1 : int.MaxValue;
                    int y = HeaderHeight + 1;
                    for (int i = first; i < Steps.Count && i <= last && y < Height; i++)
                    {
                        PaintRow(g, i, bx, bw, y, pair, at, c1, c2, c3, c4);
                        y += RowHeight;
                    }
                    DrawBrackets(g, pair, depths, bx, first, _columns == 2 ? last : _scroll + VisibleRows);
                }
                if (_columns == 2)
                    using (var p = new Pen(T.Divider))
                    {
                        int mid = BlockLeft(1) - BlockGap / 2;
                        g.DrawLine(p, mid, 0, mid, Height);
                    }

                if (Steps.Count == 0)
                    Draw.Text(g, "Nenhum passo. Grave um macro ou adicione um clique.", Fonts.Body, T.Muted,
                        new Rectangle(0, HeaderHeight, Width, Height - HeaderHeight), ContentAlignment.MiddleCenter);

                // Scroll hint
                int page = PageRows;
                if (Steps.Count > page)
                {
                    int trackH = Height - HeaderHeight - S(8);
                    int thumbH = Math.Max(S(20), trackH * page / Steps.Count);
                    int maxScroll = Steps.Count - page;
                    int ty = HeaderHeight + S(4) + (trackH - thumbH) * _scroll / Math.Max(1, maxScroll);
                    Draw.FillRounded(g, new Rectangle(Width - S(6), ty, S(3), thumbH), 1, Color.FromArgb(120, T.Muted));
                }

                g.ResetClip();
            }
            Draw.StrokeRounded(g, outer, radius, ShowsFocus ? Color.FromArgb(140, T.Accent) : T.Border, 1f);
            base.OnPaint(e);
        }

        private void PaintHeader(Graphics g, int bx, int bw, bool keys, int c1, int c2, int c3, int c4)
        {
            int x = bx + LeftPad;
            Draw.Text(g, "#", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, c1, HeaderHeight), ContentAlignment.MiddleLeft); x += c1;
            Draw.Text(g, "AÇÃO", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, c2, HeaderHeight), ContentAlignment.MiddleLeft); x += c2;
            Draw.Text(g, keys ? "TECLA OU PONTO" : "POSIÇÃO", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, c3, HeaderHeight), ContentAlignment.MiddleLeft); x += c3;
            Draw.Text(g, "DURAÇÃO", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, c4, HeaderHeight), ContentAlignment.MiddleLeft); x += c4;
            Draw.Text(g, "PAUSA DEPOIS", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, bx + bw - x - PadX, HeaderHeight), ContentAlignment.MiddleLeft);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, bx, HeaderHeight, bx + bw, HeaderHeight);
        }

        private void PaintRow(Graphics g, int i, int bx, int bw, int y, int[] pair, long[] at, int c1, int c2, int c3, int c4)
        {
            var s = Steps[i];
            bool on = i == _sel;
            var row = new Rectangle(bx, y, bw, RowHeight);

            if (on)
            {
                using (var b = new SolidBrush(T.AccentSoft)) g.FillRectangle(b, row);
                Draw.FillRounded(g, new Rectangle(bx, y + S(8), S(3), RowHeight - S(16)), 2, T.Accent);
            }
            else if (i == _hover)
            {
                using (var b = new SolidBrush(Color.FromArgb(60, T.SurfaceHover))) g.FillRectangle(b, row);
            }

            var tc = on ? T.Text : T.TextSecondary;
            var mc = on ? T.Text : T.Muted;
            int x = bx + LeftPad;
            Draw.Text(g, (i + 1).ToString(), Fonts.Body, on ? T.Text : T.Muted, new Rectangle(x, y, c1, RowHeight), ContentAlignment.MiddleLeft); x += c1;

            if (s.IsKey) KeyLook.Glyph(g, s, x, y + RowHeight / 2, on ? T.Accent : T.Muted, Dp.U(this));
            else DrawKind(g, s.KindValue, x, y + RowHeight / 2, on ? T.Accent : T.Muted, Dp.U(this));
            Draw.Text(g, s.ActionLabel(), on ? Fonts.Control : Fonts.Body, T.Text, new Rectangle(x + S(20), y, c2 - S(20), RowHeight), ContentAlignment.MiddleLeft); x += c2;

            // A key: its cap. A step that looks for its button clicks
            // where the button is; the recorded point is only its fallback.
            if (s.IsKey) KeyLook.Cap(g, KeyLook.NameOf(s), Fonts.SmallBold, T, x, y + RowHeight / 2, Dp.U(this), null);
            else Draw.Text(g, s.HasFind ? "procura o botão" : s.PositionLabel(), Fonts.Body, s.HasFind ? T.Accent : T.Text,
                           new Rectangle(x, y, c3, RowHeight), ContentAlignment.MiddleLeft);
            x += c3;
            // A "Segura": the time until its "Solta", in the key's colour.
            string dur;
            Color durColor = mc;
            if (s.IsKey && s.KindValue == StepKind.Down)
            {
                dur = pair[i] >= 0 ? Ms((int)Math.Min(int.MaxValue, at[pair[i]] - at[i])) : "até o fim";
                durColor = KeyLook.ColorOf(s);
            }
            else if (s.IsKey && s.KindValue == StepKind.Hold) dur = Ms(s.DurationMs);
            else if (s.IsKey || s.KindValue == StepKind.Tap) dur = "—";
            else dur = Ms(s.DurationMs);
            Draw.Text(g, dur, Fonts.Body, durColor, new Rectangle(x, y, c4, RowHeight), ContentAlignment.MiddleLeft); x += c4;
            Draw.Text(g, Ms(s.DelayAfterMs), Fonts.Body, tc, new Rectangle(x, y, bx + bw - x - PadX, RowHeight), ContentAlignment.MiddleLeft);
            if (RowShown != null && RowShown(i))
            {
                int eye = S(16);
                Icons.Paint(g, Icons.Eye, new Rectangle(bx + bw - PadX - eye, y + (RowHeight - eye) / 2, eye, eye), T.Accent);
            }

            using (var p = new Pen(T.Divider)) g.DrawLine(p, bx, y + RowHeight - 1, bx + bw, y + RowHeight - 1);
        }

        // The bar in the key's colour that ties a "Segura" to its "Solta",
        // in the gutter left of the numbers; pairs inside pairs step right.
        private static int[] BracketDepths(int[] pair)
        {
            var depth = new int[pair.Length];
            var open = new List<int>();
            for (int i = 0; i < pair.Length; i++)
            {
                open.RemoveAll(delegate(int d) { return pair[d] < i; });
                if (pair[i] > i) { depth[i] = open.Count; open.Add(i); }
            }
            return depth;
        }

        // The bars of a block whose rows go from `first` to `lastShown`: a
        // pair that starts before the block or ends after it runs to its edge.
        private void DrawBrackets(Graphics g, int[] pair, int[] depth, int bx, int first, int lastShown)
        {
            float u = Dp.U(this);
            for (int i = 0; i < pair.Length; i++)
            {
                int j = pair[i];
                if (j <= i) continue;
                if (j < first || i > lastShown) continue;
                int x = bx + BracketX(depth[i]);
                int y0 = HeaderHeight + 1 + (i - first) * RowHeight + RowHeight / 2;
                int y1 = HeaderHeight + 1 + (j - first) * RowHeight + RowHeight / 2;
                using (var p = new Pen(KeyLook.ColorOf(Steps[i]), 2f * u))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLine(p, x, Math.Max(HeaderHeight + 2, y0), x, Math.Min(Height - 2, y1));
                    if (i >= first) g.DrawLine(p, x, y0, x + S(4), y0);
                    if (j <= lastShown) g.DrawLine(p, x, y1, x + S(4), y1);
                }
            }
        }

        // The glyph of each kind, drawn at `u` times its size at 100%.
        private static void DrawKind(Graphics g, StepKind kind, int x, int cy, Color c, float u)
        {
            Func<float, int> s = delegate(float v) { return (int)Math.Round(v * u); };
            switch (kind)
            {
                case StepKind.Swipe:
                    using (var p = new Pen(c, 1.6f * u))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, x + s(1), cy, x + s(12), cy);
                        g.DrawLine(p, x + s(8), cy - s(4), x + s(12), cy);
                        g.DrawLine(p, x + s(8), cy + s(4), x + s(12), cy);
                    }
                    break;
                case StepKind.Hold:
                    using (var p = new Pen(c, 1.5f * u)) g.DrawEllipse(p, x + s(1), cy - s(6), s(12), s(12));
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, x + s(5), cy - s(2), s(4), s(4));
                    break;
                default:
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, x + s(3), cy - s(4), s(8), s(8));
                    break;
            }
        }
    }
}
