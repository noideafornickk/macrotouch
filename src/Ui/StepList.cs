using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // The step table in the editor: owner-drawn so the header, the row
    // selection and the per-kind glyphs follow the theme.
    public class StepList : ThemedControl
    {
        public List<Step> Steps = new List<Step>();
        // Pixels at 100%, scaled to the screen: at 125% the text grew and the
        // columns did not ("1.000 ms", "Pausa depois" came out cut).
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

        private int VisibleRows { get { return Math.Max(1, (Height - HeaderHeight - 2) / RowHeight); } }

        private void ClampScroll()
        {
            int max = Math.Max(0, Steps.Count - VisibleRows);
            _scroll = Math.Max(0, Math.Min(max, _scroll));
        }

        public void EnsureVisible(int i)
        {
            if (i < 0) return;
            if (i < _scroll) _scroll = i;
            else if (i >= _scroll + VisibleRows) _scroll = i - VisibleRows + 1;
            ClampScroll();
        }

        private int RowAt(int y)
        {
            int rel = y - HeaderHeight - 1;
            if (rel < 0) return -1;
            int i = _scroll + rel / RowHeight;
            return i < Steps.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = RowAt(e.Y);
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int h = RowAt(e.Y);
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
            // Taken here only when the table moved.
            if (_scroll != before) { Wheel.Handled(e); Invalidate(); }
            base.OnMouseWheel(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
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
            Draw.FillRounded(g, outer, radius, T.Surface);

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
                PaintHeader(g, keys);
                int y = HeaderHeight + 1;
                for (int i = _scroll; i < Steps.Count && y < Height; i++)
                {
                    PaintRow(g, i, y, pair, at);
                    y += RowHeight;
                }
                DrawBrackets(g, pair, depths);

                if (Steps.Count == 0)
                    Draw.Text(g, "Nenhum passo. Grave um macro ou adicione um clique.", Fonts.Body, T.Muted,
                        new Rectangle(0, HeaderHeight, Width, Height - HeaderHeight), ContentAlignment.MiddleCenter);

                // Scroll hint
                int page = VisibleRows;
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

        private void PaintHeader(Graphics g, bool keys)
        {
            int x = LeftPad;
            Draw.Text(g, "#", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, C1, HeaderHeight), ContentAlignment.MiddleLeft); x += C1;
            Draw.Text(g, "Ação", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, C2, HeaderHeight), ContentAlignment.MiddleLeft); x += C2;
            Draw.Text(g, keys ? "Tecla ou ponto" : "Posição", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, C3, HeaderHeight), ContentAlignment.MiddleLeft); x += C3;
            Draw.Text(g, "Duração", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, C4, HeaderHeight), ContentAlignment.MiddleLeft); x += C4;
            Draw.Text(g, "Pausa depois", Fonts.Eyebrow, T.Muted, new Rectangle(x, 0, Width - x - PadX, HeaderHeight), ContentAlignment.MiddleLeft);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, HeaderHeight, Width, HeaderHeight);
        }

        private void PaintRow(Graphics g, int i, int y, int[] pair, long[] at)
        {
            var s = Steps[i];
            bool on = i == _sel;
            var row = new Rectangle(0, y, Width, RowHeight);

            if (on)
            {
                using (var b = new SolidBrush(T.AccentSoft)) g.FillRectangle(b, row);
                Draw.FillRounded(g, new Rectangle(0, y + S(8), S(3), RowHeight - S(16)), 2, T.Accent);
            }
            else if (i == _hover)
            {
                using (var b = new SolidBrush(Color.FromArgb(60, T.SurfaceHover))) g.FillRectangle(b, row);
            }

            var tc = on ? T.Text : T.TextSecondary;
            var mc = on ? T.Text : T.Muted;
            int x = LeftPad;
            Draw.Text(g, (i + 1).ToString(), Fonts.Body, on ? T.Text : T.Muted, new Rectangle(x, y, C1, RowHeight), ContentAlignment.MiddleLeft); x += C1;

            if (s.IsKey) KeyLook.Glyph(g, s, x, y + RowHeight / 2, on ? T.Accent : T.Muted, Dp.U(this));
            else DrawKind(g, s.KindValue, x, y + RowHeight / 2, on ? T.Accent : T.Muted, Dp.U(this));
            Draw.Text(g, s.ActionLabel(), on ? Fonts.Control : Fonts.Body, T.Text, new Rectangle(x + S(20), y, C2 - S(20), RowHeight), ContentAlignment.MiddleLeft); x += C2;

            // A key: its cap. A step that looks for its button clicks
            // where the button is; the recorded point is only its fallback.
            if (s.IsKey) KeyLook.Cap(g, KeyLook.NameOf(s), Fonts.SmallBold, T, x, y + RowHeight / 2, Dp.U(this), null);
            else Draw.Text(g, s.HasFind ? "procura o botão" : s.PositionLabel(), Fonts.Body, s.HasFind ? T.AccentInk : T.Text,
                           new Rectangle(x, y, C3, RowHeight), ContentAlignment.MiddleLeft);
            x += C3;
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
            Draw.Text(g, dur, Fonts.Body, durColor, new Rectangle(x, y, C4, RowHeight), ContentAlignment.MiddleLeft); x += C4;
            Draw.Text(g, Ms(s.DelayAfterMs), Fonts.Body, tc, new Rectangle(x, y, Width - x - PadX, RowHeight), ContentAlignment.MiddleLeft);
            if (RowShown != null && RowShown(i))
            {
                int eye = S(16);
                Icons.Paint(g, Icons.Eye, new Rectangle(Width - PadX - eye, y + (RowHeight - eye) / 2, eye, eye), T.Accent);
            }

            using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, y + RowHeight - 1, Width, y + RowHeight - 1);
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

        // A pair that starts before the rows on screen or ends after them runs to the edge.
        private void DrawBrackets(Graphics g, int[] pair, int[] depth)
        {
            float u = Dp.U(this);
            int first = _scroll, lastShown = _scroll + VisibleRows;
            for (int i = 0; i < pair.Length; i++)
            {
                int j = pair[i];
                if (j <= i) continue;
                if (j < first || i > lastShown) continue;
                int x = BracketX(depth[i]);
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
