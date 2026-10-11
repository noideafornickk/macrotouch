using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    internal enum RowMark { None, Ok, Warn, Ring }

    // The marks of a rehearsal: ✓ conferida, ⚠ para ajustar, ○ não conferida.
    internal static class Marks
    {
        public static void Paint(Graphics g, Theme t, RowMark mark, Rectangle b)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (mark == RowMark.Ok)
            {
                using (var br = new SolidBrush(t.Success)) g.FillEllipse(br, b);
                using (var pen = new Pen(t.Background, Math.Max(1.5f, b.Width / 8f)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new[] { new PointF(b.X + b.Width * 0.28f, b.Y + b.Height * 0.52f), new PointF(b.X + b.Width * 0.44f, b.Y + b.Height * 0.68f), new PointF(b.X + b.Width * 0.72f, b.Y + b.Height * 0.36f) });
                }
            }
            else if (mark == RowMark.Warn)
            {
                var pts = new[] { new PointF(b.X + b.Width / 2f, b.Y), new PointF(b.Right, b.Bottom), new PointF(b.X, b.Bottom) };
                using (var br = new SolidBrush(t.Warning)) g.FillPolygon(br, pts);
                using (var pen = new Pen(t.Background, Math.Max(1.5f, b.Width / 8f)))
                {
                    g.DrawLine(pen, b.X + b.Width / 2f, b.Y + b.Height * 0.35f, b.X + b.Width / 2f, b.Y + b.Height * 0.66f);
                    g.DrawLine(pen, b.X + b.Width / 2f, b.Y + b.Height * 0.78f, b.X + b.Width / 2f, b.Y + b.Height * 0.84f);
                }
            }
            else if (mark == RowMark.Ring)
            {
                using (var pen = new Pen(t.Muted, 1.4f) { DashStyle = DashStyle.Dash })
                    g.DrawEllipse(pen, b.X + 1, b.Y + 1, b.Width - 2, b.Height - 2);
            }
            g.SmoothingMode = old;
        }
    }

    // "✓ 2 conferidas  ⚠ 1 para ajustar  ○ 1 não conferida · ensaio de hoje,
    // 14:32": the state of a flow's rehearsal, on one line.
    internal sealed class MarksLine : ThemedControl, ICutCheck
    {
        public int Ok, Warn, Ring;
        public string Note = "";         // after the counts, muted
        public string Empty = "";        // shown alone when there is nothing to count

        public MarksLine() { TabStop = false; }

        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        private List<KeyValuePair<RowMark, string>> Parts()
        {
            var parts = new List<KeyValuePair<RowMark, string>>();
            if (Ok > 0) parts.Add(new KeyValuePair<RowMark, string>(RowMark.Ok, Ok + (Ok == 1 ? " conferida" : " conferidas")));
            if (Warn > 0) parts.Add(new KeyValuePair<RowMark, string>(RowMark.Warn, Warn + " para ajustar"));
            if (Ring > 0) parts.Add(new KeyValuePair<RowMark, string>(RowMark.Ring, Ring + (Ring == 1 ? " não conferida" : " não conferidas")));
            return parts;
        }

        public int NeededWidth()
        {
            int w = 0;
            var parts = Parts();
            if (Ok == 0 && Warn == 0 && !string.IsNullOrEmpty(Empty))
                return S(20) + Draw.MeasureText(Empty, Fonts.Small, 0f).Width;
            foreach (var p in parts) w += S(18) + Draw.MeasureText(p.Value, Fonts.Small, 0f).Width + S(14);
            if (!string.IsNullOrEmpty(Note)) w += Draw.MeasureText(Note, Fonts.Small, 0f).Width;
            return w;
        }

        public string CutReport()
        {
            int need = NeededWidth();
            return need > Width + 1 ? "precisa de " + need + " px, tem " + Width : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int x = 0, d = S(13);
            int y = (Height - d) / 2;
            if (Ok == 0 && Warn == 0 && !string.IsNullOrEmpty(Empty))
            {
                Marks.Paint(g, T, RowMark.Ring, new Rectangle(x, y, d, d));
                Draw.Text(g, Empty, Fonts.Small, T.Muted, new Rectangle(x + S(20), 0, Math.Max(1, Width - x - S(20)), Height), ContentAlignment.MiddleLeft);
                return;
            }
            foreach (var p in Parts())
            {
                Marks.Paint(g, T, p.Key, new Rectangle(x, y, d, d));
                x += S(18);
                int w = Draw.MeasureText(p.Value, Fonts.Small, 0f).Width;
                Draw.Text(g, p.Value, Fonts.Small, T.Text, new Rectangle(x, 0, w + S(2), Height), ContentAlignment.MiddleLeft);
                x += w + S(14);
            }
            if (!string.IsNullOrEmpty(Note))
                Draw.Text(g, Note, Fonts.Small, T.Muted, new Rectangle(x, 0, Math.Max(1, Width - x), Height), ContentAlignment.MiddleLeft);
        }
    }
}
