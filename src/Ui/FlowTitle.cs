using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.5.15: the Fluxos page's title is the flow itself: its name, big, with
    // the chevron that opens the list of flows (what the flow is goes on its
    // own line under it, so what sits beside the name never shares its place).
    // It replaces the page's own title and the selector beside it, which said
    // the same name twice.
    public class FlowTitle : ThemedControl
    {
        private string _name = "";
        private bool _down;

        public FlowTitle()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(240, 28);
        }

        public string FlowName { get { return _name; } set { _name = value ?? ""; AccessibleName = "Trocar de fluxo: " + _name; Invalidate(); } }
        // Its height (renaming puts its box over the name).
        public int NameHeight { get { return Dp.Of(this, 28); } }

        private int S(int v) { return Dp.Of(this, v); }

        // The width the whole name and its chevron ask (the layout gives at most this).
        public int NaturalWidth { get { return S(4) * 2 + Draw.MeasureText(_name, Fonts.Page, 0f).Width + S(6) + S(16) + S(4); } }

        // Whether the whole name shows (else it ends in "…", whole in its tooltip).
        public bool NameFits { get { return Draw.MeasureText(_name, Fonts.Page, 0f).Width + S(8) + S(16) + S(6) <= Width; } }

        // Where the name's pill ends (what sits beside the name goes after it).
        public int NamePillWidth { get { return Math.Min(Width - 1, S(4) * 2 + Draw.MeasureText(_name, Fonts.Page, 0f).Width + S(6) + S(16) + S(4)); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int pad = S(4), nameH = NameHeight;
            // The name and its chevron: a quiet pill under them on hover (it is a button).
            int nameW = Draw.MeasureText(_name, Fonts.Page, 0f).Width;
            int chevron = S(16);
            int pillW = Math.Min(Width - 1, pad * 2 + nameW + S(6) + chevron + pad);
            var pill = new Rectangle(0, 0, pillW, nameH);
            if (Hover || _down) Draw.FillRounded(g, pill, S(8), _down ? T.SurfaceHover : Theme.Blend(T.Ghost, T.Background, 0.25));
            if (ShowsFocus) Draw.StrokeRounded(g, pill, S(8), Color.FromArgb(160, T.Accent), 1f);
            int textRoom = Math.Max(S(20), pillW - pad * 2 - S(6) - chevron);
            if (!Hover && !_down) Draw.ArtShade(g, this, T, _name, Fonts.Page, new Rectangle(pad, 0, textRoom, nameH), ContentAlignment.MiddleLeft, 0f, false);   // on the photo (I14)
            Draw.Text(g, _name, Fonts.Page, Enabled ? T.Text : T.Muted, new Rectangle(pad, 0, textRoom, nameH), ContentAlignment.MiddleLeft);
            int cx = pad + Math.Min(nameW, textRoom) + S(6);
            Icons.Paint(g, Icons.Chevron, new Rectangle(cx, (nameH - chevron) / 2 + S(1), chevron, chevron), Hover ? T.Text : T.Muted);
        }
    }

    // 3.5.15: the edge between the map and the details panel: dragged, the
    // panel gets wider or narrower (the page keeps the width).
    public class PaneGrip : ThemedControl
    {
        private bool _dragging;
        private int _startX, _startWidth;
        public int PaneWidth;                      // the panel's width when the drag began (control pixels)
        public event Action<int> Dragged;          // the width the drag asks now (control pixels)
        public event Action Released;

        public PaneGrip()
        {
            Cursor = Cursors.SizeWE;
            TabStop = false;
            Size = new Size(8, 100);
            AccessibleName = "Largura do painel de detalhes";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _startX = Cursor.Position.X;
                _startWidth = PaneWidth;
                Capture = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && Dragged != null) Dragged(_startWidth - (Cursor.Position.X - _startX));
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
                if (Released != null) Released();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Hover && !_dragging) return;
            var g = Prep(e);
            int w = Math.Max(2, Width / 4), x = (Width - w) / 2;
            Draw.FillRounded(g, new Rectangle(x, Height / 2 - Dp.Of(this, 18), w, Dp.Of(this, 36)), w / 2, Color.FromArgb(_dragging ? 200 : 130, T.Accent));
        }
    }
}
