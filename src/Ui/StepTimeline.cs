using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.4: the top of the editor for a macro with keys. One lane per key and
    // one for the mouse, over one cycle as recorded: a bar is the time a key
    // stays down, a tick a key tapped, a dot a click. The step chosen in the
    // list is outlined; clicking a mark chooses its step.
    public class StepTimeline : ThemedControl
    {
        public List<Step> Steps = new List<Step>();
        public int Selected = -1;
        public event Action<int> StepClicked;

        private class Mark
        {
            public int Step;
            public RectangleF Box;
            public bool Dot;
            public Color Color;
        }

        private readonly List<Mark> _marks = new List<Mark>();
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public StepTimeline()
        {
            TabStop = false;
            Size = new Size(688, 132);
        }

        private int S(float v) { return Dp.Of(this, v); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                var box = RectangleF.Inflate(_marks[i].Box, S(3), S(3));
                if (!box.Contains(e.Location)) continue;
                if (StepClicked != null) StepClicked(_marks[i].Step);
                return;
            }
        }

        internal static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.0", PtBr) + " s";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var outer = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, outer, S(10), T.Surface);
            Draw.StrokeRounded(g, outer, S(10), T.Border, 1f);
            _marks.Clear();

            long total;
            var at = Macro.StartTimes(Steps, out total);
            var pair = Macro.Pairs(Steps);
            // The lanes: the keys in the order they first appear, then the mouse.
            var lanes = new List<Step>();
            foreach (var s in Steps)
                if (s != null && s.IsKey && !lanes.Exists(s.SameKey)) lanes.Add(s);

            int top = S(30), left = S(58), right = Width - S(16);
            int laneH = S(18);
            int lanesH = (lanes.Count + 1) * laneH;
            int maxLanes = Math.Max(1, (Height - top - S(28)) / laneH);
            if (lanes.Count + 1 > maxLanes) laneH = Math.Max(S(9), (Height - top - S(28)) / (lanes.Count + 1));
            lanesH = (lanes.Count + 1) * laneH;

            Icons.Paint(g, Icons.Clock, new Rectangle(S(12), S(9), S(14), S(14)), T.Muted);
            Draw.Text(g, "LINHA DO TEMPO", Fonts.Eyebrow, T.Muted, new Rectangle(S(30), S(6), S(200), S(20)), ContentAlignment.MiddleLeft, 0.6f, false);
            string cap = "um ciclo, " + Seconds(total) + " · a barra é o tempo que a tecla fica apertada";
            Draw.Text(g, cap, Fonts.Small, T.Muted, new Rectangle(S(200), S(6), Width - S(214), S(20)), ContentAlignment.MiddleRight);

            float span = Math.Max(1, total);
            Func<long, float> X = delegate(long t) { return left + (right - left) * (t / span); };

            // The grid and the seconds under it.
            long step = NiceStep(total);
            using (var grid = new Pen(Color.FromArgb(60, T.Border)))
            {
                for (long t = 0; t <= total; t += step)
                {
                    float x = X(t);
                    g.DrawLine(grid, x, top - S(2), x, top + lanesH);
                    string label = (t / 1000.0).ToString(step % 1000 == 0 ? "0" : "0.#", PtBr) + " s";
                    Draw.Text(g, label, Fonts.Small, T.Muted, new Rectangle((int)x - S(30), top + lanesH + S(2), S(60), S(16)), ContentAlignment.MiddleCenter);
                }
                for (int l = 0; l <= lanes.Count; l++)
                    g.DrawLine(grid, left, top + l * laneH + laneH / 2f, right, top + l * laneH + laneH / 2f);
            }

            // The lane names: the keys' caps, and "Mouse".
            for (int l = 0; l < lanes.Count; l++)
                KeyLook.Cap(g, KeyLook.NameOf(lanes[l]), Fonts.SmallBold, T, S(12), top + l * laneH + laneH / 2, Math.Min(u, laneH / (float)S(20) * u), KeyLook.ColorOf(lanes[l]));
            int mouseY = top + lanes.Count * laneH + laneH / 2;
            Draw.Text(g, "Mouse", Fonts.Small, T.Muted, new Rectangle(S(12), mouseY - S(8), left - S(14), S(16)), ContentAlignment.MiddleLeft);

            // The marks.
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                if (s == null || s.KindValue == StepKind.Up) continue;
                if (s.IsKey)
                {
                    int l = lanes.FindIndex(s.SameKey);
                    float cy = top + l * laneH + laneH / 2f;
                    long start = at[i], end;
                    if (s.KindValue == StepKind.Down) end = pair[i] >= 0 ? at[pair[i]] : total;
                    else if (s.KindValue == StepKind.Hold) end = start + Math.Max(0, s.DurationMs);
                    else end = start;
                    float x0 = X(start), x1 = Math.Max(X(end), x0 + S(4));
                    float h = Math.Max(S(4), laneH * 0.55f);
                    var box = new RectangleF(x0, cy - h / 2, x1 - x0, h);
                    _marks.Add(new Mark { Step = i, Box = box, Color = KeyLook.ColorOf(s) });
                    if (pair[i] >= 0) _marks.Add(new Mark { Step = pair[i], Box = new RectangleF(x1 - S(3), cy - h / 2, S(6), h), Color = KeyLook.ColorOf(s) });
                }
                else
                {
                    float cx = X(at[i]);
                    bool timed = s.KindValue != StepKind.Tap;
                    if (timed)
                    {
                        float x1 = Math.Max(X(at[i] + Math.Max(0, s.DurationMs)), cx + S(4));
                        float h = Math.Max(S(4), laneH * 0.45f);
                        _marks.Add(new Mark { Step = i, Box = new RectangleF(cx, mouseY - h / 2, x1 - cx, h), Color = T.Text });
                    }
                    else
                    {
                        float d = Math.Max(S(6), laneH * 0.6f);
                        _marks.Add(new Mark { Step = i, Box = new RectangleF(cx - d / 2, mouseY - d / 2, d, d), Dot = true, Color = s.IsRight ? T.Warning : T.Text });
                    }
                }
            }
            foreach (var m in _marks)
            {
                var r = Rectangle.Round(m.Box);
                bool chosen = m.Step == Selected || (Selected >= 0 && Selected < pair.Length && pair[Selected] == m.Step && m.Box.Width > S(8));
                if (m.Dot)
                {
                    using (var b = new SolidBrush(m.Color)) g.FillEllipse(b, r);
                    if (chosen) using (var p = new Pen(T.Accent, 2f * u)) g.DrawEllipse(p, Rectangle.Inflate(r, S(2), S(2)));
                    continue;
                }
                Draw.FillRounded(g, r, Math.Max(1, r.Height / 3), m.Color);
                if (chosen) Draw.StrokeRounded(g, Rectangle.Inflate(r, S(2), S(2)), Math.Max(2, r.Height / 2), T.Text, 1.6f * u);
            }
            base.OnPaint(e);
        }

        // A round step between the grid lines: about six of them per cycle.
        private static long NiceStep(long total)
        {
            long[] steps = { 250, 500, 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000, 600000 };
            foreach (var s in steps) if (total / s <= 7) return s;
            return Math.Max(1, total / 6);
        }
    }
}
