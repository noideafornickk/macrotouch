using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MacroTouch.Ui
{
    // How keys look in the editor (3.4): each key its own colour, the same in
    // the timeline, in the bar that ties a "Segura" to its "Solta", and on its
    // cap; and the cap itself, a small key with the name on it.
    public static class KeyLook
    {
        private static readonly Dictionary<int, Color> Known = new Dictionary<int, Color>
        {
            { 'W', Color.FromArgb(0x4C, 0xAF, 0x82) }, { 'D', Color.FromArgb(0x5A, 0xB0, 0xF0) },
            { '1', Color.FromArgb(0xF0, 0xBE, 0x3C) }, { 'E', Color.FromArgb(0xB0, 0x8C, 0xF0) },
            { 'A', Color.FromArgb(0xF0, 0x7A, 0x8A) }, { 'S', Color.FromArgb(0x7E, 0xD6, 0xD0) },
            { 0x20, Color.FromArgb(0xE0, 0xA0, 0x60) }
        };

        private static readonly Color[] Palette =
        {
            Color.FromArgb(0xA0, 0xB4, 0xFF), Color.FromArgb(0xF0, 0xA0, 0xD0), Color.FromArgb(0xC8, 0xE0, 0x7A),
            Color.FromArgb(0xFF, 0xB3, 0x6B), Color.FromArgb(0x7E, 0xD6, 0xD0), Color.FromArgb(0xF0, 0x7A, 0x8A)
        };

        public static Color ColorOf(Step key)
        {
            if (key == null) return Palette[0];
            Color c;
            if (Known.TryGetValue(key.KeyVk, out c)) return c;
            uint h = 0;
            foreach (var ch in (key.KeyVk + ":" + key.KeyScan)) h = unchecked(h * 31 + ch);
            return Palette[h % (uint)Palette.Length];
        }

        public static string NameOf(Step key)
        {
            if (key == null) return "";
            return string.IsNullOrEmpty(key.KeyName) ? KeyNames.Name(key.KeyVk, key.KeyScan) : key.KeyName;
        }

        // The width a cap of `text` takes at font `f`.
        public static int CapWidth(string text, Font f, float u)
        {
            return Math.Max((int)Math.Round(20 * u), Draw.MeasureText(text ?? "", f, 0f).Width + (int)Math.Round(12 * u));
        }

        // A key cap: `text` on a small dark key, left-aligned at `x`, centred on `cy`.
        public static Rectangle Cap(Graphics g, string text, Font f, Theme t, int x, int cy, float u, Color? edge)
        {
            int w = CapWidth(text, f, u), h = (int)Math.Round(20 * u);
            var r = new Rectangle(x, cy - h / 2, w, h);
            var fill = Theme.Blend(t.Background, Color.Black, 0.25);
            Draw.FillRounded(g, r, (int)Math.Round(4 * u), fill);
            Draw.StrokeRounded(g, r, (int)Math.Round(4 * u), edge ?? t.Border, 1f);
            Draw.Text(g, text ?? "", f, t.Text, r, ContentAlignment.MiddleCenter);
            return r;
        }

        // The glyph of a key step: a key; with an arrow down ("Segura") or up
        // ("Solta").
        public static void Glyph(Graphics g, Step s, int x, int cy, Color c, float u)
        {
            Func<float, int> p = delegate(float v) { return (int)Math.Round(v * u); };
            var box = new Rectangle(x + p(1), cy - p(6), p(12), p(12));
            using (var pen = new Pen(c, 1.4f * u))
            using (var path = Draw.Rounded(box, p(3)))
            {
                g.DrawPath(pen, path);
                if (s.KindValue == StepKind.Down || s.KindValue == StepKind.Up)
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    int mx = box.Left + box.Width / 2;
                    bool down = s.KindValue == StepKind.Down;
                    int top = box.Top + p(3), bottom = box.Bottom - p(3);
                    g.DrawLine(pen, mx, top, mx, bottom);
                    int tip = down ? bottom : top, back = down ? bottom - p(3) : top + p(3);
                    g.DrawLine(pen, mx - p(3), back, mx, tip);
                    g.DrawLine(pen, mx + p(3), back, mx, tip);
                }
                else if (s.KindValue == StepKind.Hold)
                    using (var b = new SolidBrush(c)) g.FillRectangle(b, box.Left + p(3), box.Top + p(3), box.Width - p(6), box.Height - p(6));
            }
        }
    }
}
