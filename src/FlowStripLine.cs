using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.8: the strip's line under a row: what goes on or what to do, in
    // bold ("Etapa 2 · Colocar unidades"), then the rest ("terminou; olha 4
    // telas"), with its icon; with two rows, whose it is (3.6: a macro's and a
    // recording's too, StripWords).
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
                case "clock": return Icons.Clock;
                case "redo": return Icons.Repeat;
                case "cursor": return Icons.Cursor;
                case "alert": return Icons.Warning;
                default: return Icons.Info;
            }
        }

        // 3.5.20: the measures and the painting below take the scale as a
        // function (design pixels to the device's), so the Janela page's
        // picture of the strip draws this same line (WindowPreview).

        // Where the words go: past the number and the icon.
        private static int TextLeftOf(int slot, Func<int, int> px) { return (slot > 0 ? px(21) : 0) + px(20); }

        // Between the bold words and the rest.
        private const int Gap = 7;

        private static int BoldWidthOf(FlowLineText text) { return Draw.MeasureText(text.Bold, Fonts.SmallBold, 0f).Width; }

        // 3.5.9: the whole line on one line: the number, the icon, the bold
        // words and the rest.
        internal static int NaturalWidthOf(FlowLineText text, int slot, Func<int, int> px)
        {
            int w = TextLeftOf(slot, px) + BoldWidthOf(text);
            if (text.Rest.Length > 0) w += px(Gap) + Draw.MeasureText(text.Rest, Fonts.Small, 0f).Width;
            return w + px(2);
        }

        // The height the words need at this width: one line, or (past the
        // widest) the rest under the bold words.
        internal static int HeightOf(FlowLineText text, int slot, int width, Func<int, int> px)
        {
            if (NaturalWidthOf(text, slot, px) <= width) return px(StripLayout.LineHeight);
            int w = Math.Max(px(40), width - TextLeftOf(slot, px));
            int h = px(6) + Draw.MeasureWrappedHeight(text.Bold, Fonts.SmallBold, w);
            if (text.Rest.Length > 0) h += px(1) + Draw.MeasureWrappedHeight(text.Rest, Fonts.Small, w);
            return h + px(6);
        }

        internal static void PaintLine(Graphics g, Theme t, FlowLineText text, int slot, Rectangle area, Func<int, int> px)
        {
            using (var p = new Pen(Color.FromArgb(28, t.Text))) g.DrawLine(p, area.Left, area.Top, area.Right, area.Top);
            bool one = NaturalWidthOf(text, slot, px) <= area.Width;
            Color bold = text.Warn ? t.WarningInk : t.Text, rest = text.Warn ? t.WarningInk : t.TextSecondary;
            int tx = area.Left + TextLeftOf(slot, px), w = Math.Max(px(40), area.Right - tx), y = area.Top + px(6);
            int first = one ? px(StripLayout.LineHeight) - px(12) : Draw.MeasureText("Ág", Fonts.SmallBold, 0f).Height;
            int x = area.Left;
            if (slot > 0)
            {
                var circle = new Rectangle(x, y + (first - px(15)) / 2, px(15), px(15));
                using (var p = new Pen(t.Muted)) g.DrawEllipse(p, circle);
                Draw.Text(g, slot.ToString(), Fonts.Tiny, t.TextSecondary, circle, ContentAlignment.MiddleCenter);
                x += px(21);
            }
            Icons.Paint(g, IconOf(text.Kind), new Rectangle(x, y + (first - px(14)) / 2, px(14), px(14)), rest);
            if (one)
            {
                int bw = BoldWidthOf(text), rx = tx + bw + px(Gap);
                Draw.Text(g, text.Bold, Fonts.SmallBold, bold, new Rectangle(tx, area.Top, bw + px(2), area.Height), ContentAlignment.MiddleLeft);
                if (text.Rest.Length > 0)
                    Draw.Text(g, text.Rest, Fonts.Small, rest, new Rectangle(rx, area.Top, Math.Max(1, area.Right - rx), area.Height), ContentAlignment.MiddleLeft);
                return;
            }
            int bh = Draw.MeasureWrappedHeight(text.Bold, Fonts.SmallBold, w);
            Draw.Text(g, text.Bold, Fonts.SmallBold, bold, new Rectangle(tx, y, w, bh + px(2)), ContentAlignment.TopLeft, 0f, true);
            if (text.Rest.Length > 0)
            {
                int rh = Draw.MeasureWrappedHeight(text.Rest, Fonts.Small, w);
                Draw.Text(g, text.Rest, Fonts.Small, rest, new Rectangle(tx, y + bh + px(1), w, rh + px(2)), ContentAlignment.TopLeft, 0f, true);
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
