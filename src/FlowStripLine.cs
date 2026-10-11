using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.8: the strip's line under a slot that runs a flow: what the run is
    // doing ("Esperando o passo 2"), in bold, then the rest ("· o
    // posicionamento 1 terminou"), with its icon; with two slots, which slot.
    // 3.5.9: on one line (the strip widens for it, FlowLinesNaturalWidth);
    // only past the strip's widest the rest goes under the bold words.
    // Nothing is cut.
    internal sealed class FlowStripLine : ThemedControl, ICutCheck
    {
        private FlowLineText _text = new FlowLineText("", "", "");
        private int _slot;   // 0: one slot only (no number)

        public FlowStripLine() { TabStop = false; }

        public FlowLineText Value
        {
            get { return _text; }
            set { _text = value ?? new FlowLineText("", "", ""); Invalidate(); }
        }

        // The slot's number, shown when there are two (0: none).
        public int SlotNumber { get { return _slot; } set { _slot = value; Invalidate(); } }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        // Where the words go: past the number and the icon.
        private int TextLeft { get { return (_slot > 0 ? Px(21) : 0) + Px(20); } }

        public static string IconOf(string kind)
        {
            switch (kind)
            {
                case "play": return Icons.Play;
                case "eye": return Icons.Eye;
                case "ok": return Icons.Check;
                case "bolt": return Icons.Cursor;
                case "clock": return Icons.Clock;
                case "pause": return Icons.Pause;
                case "redo": return Icons.Repeat;
                case "stop": return Icons.Stop;
                case "alert": return Icons.Warning;
                default: return "";
            }
        }

        private Color ColorOf(string kind)
        {
            if (_text.Warn) return T.Warning;
            switch (kind)
            {
                case "play": case "ok": return T.Success;
                case "eye": case "bolt": return T.Accent;
                case "clock": case "pause": case "redo": case "alert": return T.Warning;
                default: return T.Muted;
            }
        }

        private const string Sep = " · ";

        private int BoldWidth { get { return Draw.MeasureText(_text.Bold, Fonts.SmallBold, 0f).Width; } }

        // 3.5.9: the whole line on one line: the number, the icon, the bold
        // words and " · the rest".
        public int NaturalWidth
        {
            get
            {
                int w = TextLeft + BoldWidth;
                if (_text.Rest.Length > 0) w += Draw.MeasureText(Sep + _text.Rest, Fonts.Small, 0f).Width;
                return w + Px(2);
            }
        }

        internal bool OneLineAt(int width) { return NaturalWidth <= width; }

        private int LineH { get { return Math.Max(Draw.MeasureText("Ág", Fonts.SmallBold, 0f).Height, Draw.MeasureText("Ág", Fonts.Small, 0f).Height); } }

        // The height the words need at this width: the top rule and its gap,
        // the line, the gap below (past the widest, the rest under the bold words).
        public int HeightFor(int width)
        {
            if (OneLineAt(width)) return Px(5) + LineH + Px(5);
            int w = Math.Max(Px(40), width - TextLeft);
            int h = Px(5) + Draw.MeasureWrappedHeight(_text.Bold, Fonts.SmallBold, w);
            if (_text.Rest.Length > 0) h += Px(1) + Draw.MeasureWrappedHeight(_text.Rest, Fonts.Small, w);
            return h + Px(5);
        }

        public string CutReport()
        {
            int need = HeightFor(Width);
            return Height < need ? "precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            using (var p = new Pen(Color.FromArgb(28, T.Text))) g.DrawLine(p, 0, 0, Width, 0);
            int y = Px(5), x = 0, lh = LineH;
            if (_slot > 0)
            {
                var circle = new Rectangle(0, y + (lh - Px(15)) / 2, Px(15), Px(15));
                using (var p = new Pen(T.Muted)) g.DrawEllipse(p, circle);
                Draw.Text(g, _slot.ToString(), Fonts.Tiny, T.TextSecondary, circle, ContentAlignment.MiddleCenter);
                x = Px(21);
            }
            var color = ColorOf(_text.Kind);
            Icons.Paint(g, IconOf(_text.Kind), new Rectangle(x, y + (lh - Px(13)) / 2, Px(13), Px(13)), color);
            int tx = TextLeft, w = Math.Max(Px(40), Width - tx);
            if (OneLineAt(Width))
            {
                // 3.5.9: one line, "<b>bold</b> · the rest".
                int bw = BoldWidth;
                Draw.Text(g, _text.Bold, Fonts.SmallBold, _text.Warn ? T.Warning : T.Text, new Rectangle(tx, y, bw + Px(2), lh), ContentAlignment.MiddleLeft);
                if (_text.Rest.Length > 0)
                    Draw.Text(g, Sep + _text.Rest, Fonts.Small, _text.Warn ? T.Warning : T.TextSecondary, new Rectangle(tx + bw, y, Math.Max(1, Width - tx - bw), lh), ContentAlignment.MiddleLeft);
                return;
            }
            int bh = Draw.MeasureWrappedHeight(_text.Bold, Fonts.SmallBold, w);
            Draw.Text(g, _text.Bold, Fonts.SmallBold, _text.Warn ? T.Warning : T.Text, new Rectangle(tx, y, w, bh + Px(2)), ContentAlignment.TopLeft, 0f, true);
            if (_text.Rest.Length > 0)
            {
                int rh = Draw.MeasureWrappedHeight(_text.Rest, Fonts.Small, w);
                Draw.Text(g, _text.Rest, Fonts.Small, _text.Warn ? T.Warning : T.TextSecondary, new Rectangle(tx, y + bh + Px(1), w, rh + Px(2)), ContentAlignment.TopLeft, 0f, true);
            }
        }
    }
}
