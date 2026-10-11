using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.8: the Controle's card says its slot holds a flow.
    internal sealed class FlowTag : ThemedControl
    {
        public const string Words = "FLUXO";
        public FlowTag() { TabStop = false; }
        private int Px(int v) { return LogicalToDeviceUnits(v); }
        public int NaturalWidth { get { return Px(6) + Px(10) + Px(4) + Draw.MeasureText(Words, Fonts.Eyebrow, 0.6f).Width + Px(8); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, Px(5), Color.FromArgb(36, T.Accent));
            Draw.StrokeRounded(g, r, Px(5), T.Accent, 1f);
            var ic = new Rectangle(Px(6), (Height - Px(10)) / 2, Px(10), Px(10));
            Icons.Paint(g, Icons.Flow, ic, T.Accent);
            Draw.Text(g, Words, Fonts.Eyebrow, T.Accent, new Rectangle(ic.Right + Px(4), 0, Math.Max(1, Width - ic.Right - Px(4)), Height), ContentAlignment.MiddleLeft, 0.6f, false);
        }
    }

    // 3.5.8: how the flow's last run ended, on its page: what it was doing
    // when it stopped ("Parou esperando o passo 3"), what it did (the time,
    // the steps, the extras), and the way along the line (the boxes passed,
    // the one it stopped in, the step it waited for). Closed with ✕; the map
    // keeps the same marks until then. Every word wraps; nothing is cut.
    internal sealed class FlowResultBanner : ThemedControl, ICutCheck
    {
        private FlowRunResult _r;
        private readonly IconButton _close = new IconButton { Icon = Icons.Close, Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control };
        public event Action CloseClicked;

        public FlowResultBanner()
        {
            TabStop = false;
            Controls.Add(_close);
            _close.AccessibleName = "Fechar o resumo";
            _close.Click += delegate { if (CloseClicked != null) CloseClicked(); };
            Visible = false;
        }

        public FlowRunResult Result
        {
            get { return _r; }
            set { _r = value; Arrange(); Invalidate(); }
        }

        internal IconButton CloseButton { get { return _close; } }
        internal string TitleText { get { return _r == null ? "" : _r.Title; } }
        internal string DetailText { get { return _r == null ? "" : _r.Detail; } }
        // The way, as said: "inicio ✓ → Passo 1 ✓ → posicionamento 1 ● → Passo 2 …".
        internal string CrumbsText
        {
            get
            {
                if (_r == null) return "";
                var parts = new List<string>();
                foreach (var c in _r.Crumbs) parts.Add(c.Label + (c.State == "done" ? " ✓" : c.State == "stop" ? " ●" : " …"));
                return string.Join(" → ", parts.ToArray());
            }
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }
        private int TextLeft { get { return Px(12) + Px(30) + Px(11); } }
        private int TextWidth(int w) { return Math.Max(Px(60), w - TextLeft - Px(40)); }

        private int CrumbWidth(FlowCrumb c)
        {
            return Px(8) + Px(11) + Px(5) + Draw.MeasureText(c.Label, CrumbFont(c), 0f).Width + Px(8);
        }

        private static Font CrumbFont(FlowCrumb c) { return c.State == "stop" ? Fonts.SmallBold : Fonts.Small; }

        // Where each crumb goes (and each arrow before it), from the top of the crumbs.
        private List<Rectangle> CrumbRects(int width, out List<Point> arrows, out int height)
        {
            var rects = new List<Rectangle>();
            arrows = new List<Point>();
            height = 0;
            if (_r == null || _r.Crumbs.Count == 0) return rects;
            int x = 0, y = 0, h = Px(22), arrow = Px(18);
            for (int i = 0; i < _r.Crumbs.Count; i++)
            {
                int cw = CrumbWidth(_r.Crumbs[i]);
                int need = (i > 0 ? arrow : 0) + cw;
                if (i > 0 && x + need > width) { x = 0; y += h + Px(4); need = cw; }
                else if (i > 0) { arrows.Add(new Point(x, y)); x += arrow; }
                rects.Add(new Rectangle(x, y, Math.Min(cw, width), h));
                x += cw;
            }
            height = y + h;
            return rects;
        }

        public int HeightFor(int width)
        {
            if (_r == null) return 0;
            int tw = TextWidth(width);
            int h = Px(10) + Draw.MeasureWrappedHeight(_r.Title, Fonts.Control, tw) + Px(2);
            h += Draw.MeasureWrappedHeight(_r.Detail, Fonts.Small, tw);
            List<Point> arrows;
            int ch;
            CrumbRects(tw, out arrows, out ch);
            if (ch > 0) h += Px(8) + ch;
            return Math.Max(Px(52), h + Px(10));
        }

        public string CutReport()
        {
            int need = HeightFor(Width);
            return Height < need ? "precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

        private void Arrange()
        {
            _close.Bounds = new Rectangle(Width - Px(8) - Px(28), Px(8), Px(28), Px(28));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, Px(10), T.Surface);
            Draw.StrokeRounded(g, box, Px(10), T.Border, 1f);
            if (_r == null) return;
            var tint = T.Warning;
            var icon = new Rectangle(Px(12), Px(10), Px(30), Px(30));
            Draw.FillRounded(g, icon, Px(8), Color.FromArgb(30, tint));
            Icons.Paint(g, _r.Problem ? Icons.Warning : Icons.Stop, Rectangle.Inflate(icon, -Px(8), -Px(8)), tint);
            int x = TextLeft, tw = TextWidth(Width), y = Px(10);
            int th = Draw.MeasureWrappedHeight(_r.Title, Fonts.Control, tw);
            Draw.Text(g, _r.Title, Fonts.Control, _r.Problem ? T.Warning : T.Text, new Rectangle(x, y, tw, th + Px(2)), ContentAlignment.TopLeft, 0f, true);
            y += th + Px(2);
            int dh = Draw.MeasureWrappedHeight(_r.Detail, Fonts.Small, tw);
            Draw.Text(g, _r.Detail, Fonts.Small, T.TextSecondary, new Rectangle(x, y, tw, dh + Px(2)), ContentAlignment.TopLeft, 0f, true);
            y += dh + Px(8);
            List<Point> arrows;
            int ch;
            var rects = CrumbRects(tw, out arrows, out ch);
            foreach (var a in arrows)
                Draw.Text(g, "→", Fonts.Small, T.Muted, new Rectangle(x + a.X, y + a.Y, Px(18), Px(22)), ContentAlignment.MiddleCenter);
            for (int i = 0; i < rects.Count; i++)
            {
                var c = _r.Crumbs[i];
                var r = rects[i];
                r.Offset(x, y);
                bool stop = c.State == "stop", next = c.State == "next";
                Draw.FillRounded(g, r, r.Height / 2, stop ? Color.FromArgb(28, T.Warning) : T.Input);
                using (var pen = new Pen(stop ? T.Warning : T.Border))
                {
                    if (next) pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                    using (var path = Draw.Rounded(r, r.Height / 2)) g.DrawPath(pen, path);
                }
                var ic = new Rectangle(r.Left + Px(8), r.Top + (r.Height - Px(11)) / 2, Px(11), Px(11));
                Icons.Paint(g, stop ? Icons.Stop : next ? Icons.Eye : Icons.Check, ic, stop ? T.Warning : next ? T.Muted : T.Success);
                var tr = new Rectangle(ic.Right + Px(5), r.Top, r.Right - ic.Right - Px(5) - Px(4), r.Height);
                Draw.Text(g, c.Label, CrumbFont(c), stop ? T.Text : next ? T.Muted : T.TextSecondary, tr, ContentAlignment.MiddleLeft);
            }
        }
    }
}
