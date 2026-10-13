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

        private static Color ColorOf(Theme t, FlowLineText text)
        {
            if (text.Warn) return t.Warning;
            switch (text.Kind)
            {
                case "play": case "ok": return t.Success;
                case "eye": case "bolt": return t.Accent;
                case "clock": case "pause": case "redo": case "alert": return t.Warning;
                default: return t.Muted;
            }
        }

        private const string Sep = " · ";

        // 3.5.20: the measures and the painting below take the scale as a
        // function (design pixels to the device's), so the Janela page's
        // picture of the strip draws this same line (WindowPreview).

        // Where the words go: past the number and the icon.
        private static int TextLeftOf(int slot, Func<int, int> px) { return (slot > 0 ? px(21) : 0) + px(20); }

        private static int BoldWidthOf(FlowLineText text) { return Draw.MeasureText(text.Bold, Fonts.SmallBold, 0f).Width; }

        // 3.5.9: the whole line on one line: the number, the icon, the bold
        // words and " · the rest".
        internal static int NaturalWidthOf(FlowLineText text, int slot, Func<int, int> px)
        {
            int w = TextLeftOf(slot, px) + BoldWidthOf(text);
            if (text.Rest.Length > 0) w += Draw.MeasureText(Sep + text.Rest, Fonts.Small, 0f).Width;
            return w + px(2);
        }

        private static int LineHeight { get { return Math.Max(Draw.MeasureText("Ág", Fonts.SmallBold, 0f).Height, Draw.MeasureText("Ág", Fonts.Small, 0f).Height); } }

        // The height the words need at this width: the top rule and its gap,
        // the line, the gap below (past the widest, the rest under the bold words).
        internal static int HeightOf(FlowLineText text, int slot, int width, Func<int, int> px)
        {
            if (NaturalWidthOf(text, slot, px) <= width) return px(5) + LineHeight + px(5);
            int w = Math.Max(px(40), width - TextLeftOf(slot, px));
            int h = px(5) + Draw.MeasureWrappedHeight(text.Bold, Fonts.SmallBold, w);
            if (text.Rest.Length > 0) h += px(1) + Draw.MeasureWrappedHeight(text.Rest, Fonts.Small, w);
            return h + px(5);
        }

        internal static void PaintLine(Graphics g, Theme t, FlowLineText text, int slot, Rectangle area, Func<int, int> px)
        {
            using (var p = new Pen(Color.FromArgb(28, t.Text))) g.DrawLine(p, area.Left, area.Top, area.Right, area.Top);
            int y = area.Top + px(5), x = area.Left, lh = LineHeight;
            if (slot > 0)
            {
                var circle = new Rectangle(area.Left, y + (lh - px(15)) / 2, px(15), px(15));
                using (var p = new Pen(t.Muted)) g.DrawEllipse(p, circle);
                Draw.Text(g, slot.ToString(), Fonts.Tiny, t.TextSecondary, circle, ContentAlignment.MiddleCenter);
                x = area.Left + px(21);
            }
            var color = ColorOf(t, text);
            Icons.Paint(g, IconOf(text.Kind), new Rectangle(x, y + (lh - px(13)) / 2, px(13), px(13)), color);
            int tx = area.Left + TextLeftOf(slot, px), w = Math.Max(px(40), area.Right - tx);
            if (NaturalWidthOf(text, slot, px) <= area.Width)
            {
                // 3.5.9: one line, "<b>bold</b> · the rest".
                int bw = BoldWidthOf(text);
                Draw.Text(g, text.Bold, Fonts.SmallBold, text.Warn ? t.Warning : t.Text, new Rectangle(tx, y, bw + px(2), lh), ContentAlignment.MiddleLeft);
                if (text.Rest.Length > 0)
                    Draw.Text(g, Sep + text.Rest, Fonts.Small, text.Warn ? t.Warning : t.TextSecondary, new Rectangle(tx + bw, y, Math.Max(1, area.Right - tx - bw), lh), ContentAlignment.MiddleLeft);
                return;
            }
            int bh = Draw.MeasureWrappedHeight(text.Bold, Fonts.SmallBold, w);
            Draw.Text(g, text.Bold, Fonts.SmallBold, text.Warn ? t.Warning : t.Text, new Rectangle(tx, y, w, bh + px(2)), ContentAlignment.TopLeft, 0f, true);
            if (text.Rest.Length > 0)
            {
                int rh = Draw.MeasureWrappedHeight(text.Rest, Fonts.Small, w);
                Draw.Text(g, text.Rest, Fonts.Small, text.Warn ? t.Warning : t.TextSecondary, new Rectangle(tx, y + bh + px(1), w, rh + px(2)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        public int NaturalWidth { get { return NaturalWidthOf(_text, _slot, Px); } }

        internal bool OneLineAt(int width) { return NaturalWidth <= width; }

        public int HeightFor(int width) { return HeightOf(_text, _slot, width, Px); }

        public string CutReport()
        {
            int need = HeightFor(Width);
            return Height < need ? "precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            PaintLine(g, T, _text, _slot, new Rectangle(0, 0, Width, Height), Px);
        }
    }
}
