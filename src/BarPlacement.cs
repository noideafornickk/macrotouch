using System;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch
{
    // Where a bar of the app goes while a flow runs on a game (the
    // rehearsal's, the recording's): over the game at the edge with fewer
    // clicks (only when Windows leaves the bar out of the pictures), or just
    // outside it. A click of the macro on a bar would not reach the game (the
    // run stops there), so the first place that covers none wins; failing
    // that, the one covering fewest. 3.5.4: the top first, unless the clicks
    // are mostly high (the foot of a game is where its buttons tend to be).
    internal static class BarPlacement
    {
        // `over`: the bar may lie over the game. `bottom`: the near edge is
        // the bottom one. `hot`: a part of the screen to leave in sight when
        // it can be (the picture a question is about). `covered`: how many
        // clicks the chosen place covers.
        public static Rectangle Choose(Size size, Rectangle game, Rectangle workArea, int margin, bool over, bool bottom,
                                       List<PointF> clicks, Rectangle hot, out int covered)
        {
            int w = size.Width, h = size.Height;
            var wa = workArea;
            int x = Math.Max(wa.Left, Math.Min(wa.Right - w, game.Left + (game.Width - w) / 2));
            var inNear = new Rectangle(x, bottom ? game.Bottom - h - margin : game.Top + margin, w, h);
            var inFar = new Rectangle(x, bottom ? game.Top + margin : game.Bottom - h - margin, w, h);
            var below = new Rectangle(x, game.Bottom + margin, w, h);
            var above = new Rectangle(x, game.Top - h - margin, w, h);
            // 3.5.4: outside too, the near edge first (it was always below).
            var outNear = bottom ? below : above;
            var outFar = bottom ? above : below;
            var places = over ? new[] { inNear, inFar, outNear, outFar } : new[] { outNear, outFar, inNear, inFar };
            Rectangle best = Rectangle.Empty;
            int bestScore = int.MaxValue;
            covered = 0;
            foreach (var p in places)
            {
                if (p.Top < wa.Top || p.Bottom > wa.Bottom) continue;
                int c = Covered(p, game, clicks);
                int score = c * 10 + (!hot.IsEmpty && hot.IntersectsWith(p) ? 5 : 0);
                if (score < bestScore) { best = p; bestScore = score; covered = c; }
                if (score == 0) break;
            }
            if (best.IsEmpty) best = new Rectangle(x, Math.Max(wa.Top, Math.Min(wa.Bottom - h, inNear.Y)), w, h);
            return best;
        }

        public static int Covered(Rectangle bar, Rectangle game, List<PointF> clicks)
        {
            int n = 0;
            if (clicks == null) return 0;
            foreach (var p in clicks)
                if (bar.Contains(game.Left + (int)(p.X * game.Width), game.Top + (int)(p.Y * game.Height))) n++;
            return n;
        }

        // With the game's place unknown: the middle of the top of the screen.
        public static Point Unknown(Size size, Rectangle workArea, int margin)
        {
            return new Point(workArea.Left + (workArea.Width - size.Width) / 2, workArea.Top + margin);
        }

        // True when the main macro clicks more in the upper third of the
        // game than in the lower one: the bar goes to the bottom then. 3.5.4:
        // the top otherwise, a macro with no clicks too (keys only).
        public static bool ClicksMostlyHigh(Macro main)
        {
            int low = 0, high = 0;
            int top, height;
            if (main.IsDesktop) { top = main.WindowTop; height = main.WindowHeight; }
            else
            {
                top = 0;
                height = 0;
                var parts = (main.Resolution ?? "").Split('x');
                int hh;
                if (parts.Length == 2 && int.TryParse(parts[1], out hh)) height = hh;
            }
            if (height <= 0) return false;
            foreach (var s in main.Steps)
            {
                if (s == null || s.IsKey) continue;
                double y = (s.Y - top) / (double)height;
                if (y > 2.0 / 3) low++;
                else if (y < 1.0 / 3) high++;
            }
            return high > low;
        }

        // Where the clicks are, as fractions of the game's area: the main
        // macro's steps and the reactions' clicks (a macro's own answer is
        // not known here; its game is the same). PC only.
        public static List<PointF> ClickFractions(Macro main, Flow flow)
        {
            var list = new List<PointF>();
            if (main == null || !main.IsDesktop || main.WindowWidth <= 0 || main.WindowHeight <= 0) return list;
            foreach (var s in main.Steps)
                if (s != null && !s.IsKey)
                    list.Add(new PointF((s.X - main.WindowLeft) / (float)main.WindowWidth, (s.Y - main.WindowTop) / (float)main.WindowHeight));
            foreach (var r in flow.AllReactions())
                if (r.Act == "clicks" && r.ClickRefW > 0 && r.ClickRefH > 0)
                    foreach (var c in r.Clicks) list.Add(new PointF(c.X / (float)r.ClickRefW, c.Y / (float)r.ClickRefH));
            // 3.5: a macro a reaction passes to repeats as the main one does.
            foreach (var node in flow.AllNodes())
            {
                if (node.Kind != "macro" || string.IsNullOrEmpty(node.Macro)) continue;
                Macro m = null;
                try { var path = FlowLibrary.MacroPath(node.Macro); if (path != null) m = Macro.Load(path); } catch { m = null; }
                if (m == null || !m.IsDesktop || m.WindowWidth <= 0 || m.WindowHeight <= 0) continue;
                foreach (var s in m.Steps)
                    if (s != null && !s.IsKey)
                        list.Add(new PointF((s.X - m.WindowLeft) / (float)m.WindowWidth, (s.Y - m.WindowTop) / (float)m.WindowHeight));
            }
            return list;
        }
    }
}
