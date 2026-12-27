using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: a reaction's picture in a small frame, the same way everywhere (the
    // map, the lists, the preview, the Controle, the Biblioteca): brought near
    // the cut, and pulled back as much as it takes for the cut and the click
    // to show whole. Without the whole screen, the cut alone in its place.
    internal static class ReactionPhoto
    {
        internal const string Changed = "A reação ou a rodada mudou. Abra a foto de novo. Nada foi sobrescrito.";

        // The index of a photo only has meaning within its original ordered set.
        // Unrelated edits elsewhere in the flow can safely stay.
        internal static bool SameEdit(Flow before, Flow now, string id)
        {
            if (before == null || now == null || before.Recording != now.Recording) return false;
            var r = before.FindReaction(id);
            return r != null && FlowRecordTarget.ReactionBinding(before, r) == FlowRecordTarget.ReactionBinding(now, now.FindReaction(id));
        }

        // The point editor only knows positions. Waits belong to the steps in
        // order, including a legacy zero. Only a new step gets the default.
        internal static List<ReactionClick> ClicksAt(Reaction r, IList<Point> points)
        {
            var list = new List<ReactionClick>();
            foreach (var p in points)
            {
                int i = list.Count;
                int wait = r.Act == "clicks" && r.Clicks != null && i < r.Clicks.Count ? r.Clicks[i].DelayAfterMs : 800;
                list.Add(new ReactionClick { X = p.X, Y = p.Y, DelayAfterMs = wait });
            }
            return list;
        }

        internal static List<Point> PointsOn(Reaction r, Size frame)
        {
            var points = new List<Point>();
            if (r.Act != "clicks" || r.Clicks == null) return points;
            var from = new Rectangle(0, 0, r.ClickRefW, r.ClickRefH);
            var to = new Rectangle(Point.Empty, frame);
            foreach (var c in r.Clicks)
            {
                Point p;
                if (!WindowGeometry.TryMapPoint(from, to, new Point(c.X, c.Y), out p)) { points.Clear(); break; }
                points.Add(p);
            }
            return points;
        }

        internal static string PointsProblem(Reaction r, int image, Macro main)
        {
            var im = r.Images[Math.Max(0, image)];
            if (!WindowGeometry.HasCompatibleAspectRatio(new Rectangle(0, 0, im.RefW, im.RefH), new Rectangle(0, 0, r.ClickRefW, r.ClickRefH)))
                return "O formato desta tela difere da foto da reação. Marque os cliques em uma tela de mesma proporção.";
            return MainForm.SavedReactionProblem(r, main);
        }

        // Where the whole picture goes in a frame of w × h (same units).
        internal static RectangleF Place(RectangleF cut, IList<PointF> clicks, float aspect, float w, float h, bool near)
        {
            if (aspect <= 0) aspect = 16f / 9f;
            // A frame too small for a dot does not make room for the click.
            bool counts = clicks != null && clicks.Count > 0 && w > 60;
            float x0 = cut.Left, y0 = cut.Top, x1 = cut.Right, y1 = cut.Bottom;
            float px0 = 0, py0 = 0, px1 = 0, py1 = 0;
            if (counts)
            {
                px0 = px1 = clicks[0].X;
                py0 = py1 = clicks[0].Y;
                foreach (var c in clicks)
                {
                    px0 = Math.Min(px0, c.X); px1 = Math.Max(px1, c.X);
                    py0 = Math.Min(py0, c.Y); py1 = Math.Max(py1, c.Y);
                }
                x0 = Math.Min(x0, px0); x1 = Math.Max(x1, px1);
                y0 = Math.Min(y0, py0 - 0.03f); y1 = Math.Max(y1, py1 + 0.03f);
            }
            float room = near ? 5 : 13;
            float iw = Math.Max(w, h * aspect);
            if (near)
                iw = Math.Max(iw, Math.Min(3.2f * w, Math.Min(0.78f * w / Math.Max(0.01f, x1 - x0), 0.8f * h / Math.Max(0.01f, y1 - y0) * aspect)));
            Func<float, float[]> acrossX = f => counts
                ? new[] { Math.Min(cut.Left * f - 2, px0 * f - room), Math.Max(cut.Right * f + 2, px1 * f + room) }
                : new[] { cut.Left * f - 2, cut.Right * f + 2 };
            Func<float, float[]> acrossY = f => counts
                ? new[] { Math.Min(cut.Top * f - 2, py0 * f - room), Math.Max(cut.Bottom * f + 2, py1 * f + room) }
                : new[] { cut.Top * f - 2, cut.Bottom * f + 2 };
            while (iw > w / 2)
            {
                var a = acrossX(iw);
                var b = acrossY(iw / aspect);
                if (a[1] - a[0] <= w && b[1] - b[0] <= h) break;
                iw -= Math.Max(1f, w / 60f);
            }
            float ih = iw / aspect;
            return new RectangleF(Shift(acrossX(iw), iw, w), Shift(acrossY(ih), ih, h), iw, ih);
        }

        // One axis: what counts in the middle, with no empty edge if the
        // picture is bigger than the frame.
        private static float Shift(float[] part, float size, float room)
        {
            float q = size < room ? (room - size) / 2f : Math.Min(0, Math.Max(room - size, room / 2f - (part[0] + part[1]) / 2f));
            return Math.Max(-part[0], Math.Min(room - part[1], q));
        }

        // `whole`: the screen it was cut from (null: gone). `piece`: the cut
        // (null: none). `k`: device pixels per unit of the frame. `plain`: the
        // picture alone, without the cut's edge and the click (a pill's).
        // `large`: the clicks as the panel shows them, the size of a finger,
        // numbered when there are several.
        internal static void Paint(Graphics g, Theme t, Rectangle box, float radius, float k, Bitmap whole, Bitmap piece,
                                   RectangleF cut, IList<PointF> clicks, float aspect, bool near, bool plain, bool large = false)
        {
            if (box.Width < 2 || box.Height < 2) return;
            // Made apart and put in as a brush: a clip has no smooth corners.
            using (var made = new Bitmap(box.Width, box.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var on = Graphics.FromImage(made)) PaintWhole(on, t, new Rectangle(0, 0, box.Width, box.Height), k, whole, piece, cut, clicks, aspect, near, plain, large);
                var state = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var brush = new TextureBrush(made, WrapMode.Clamp))
                using (var path = Draw.Rounded(box, Math.Max(1, (int)Math.Round(radius))))
                {
                    brush.TranslateTransform(box.Left, box.Top);
                    g.FillPath(brush, path);
                }
                g.Restore(state);
            }
        }

        private static void PaintWhole(Graphics g, Theme t, Rectangle box, float k, Bitmap whole, Bitmap piece,
                                       RectangleF cut, IList<PointF> clicks, float aspect, bool near, bool plain, bool large)
        {
            g.Clear(Color.FromArgb(14, 19, 21));
            if (whole == null && piece == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float w = box.Width / k, h = box.Height / k;
            var at = Place(cut, plain ? null : clicks, aspect, w, h, near);
            var pic = new RectangleF(at.X * k, at.Y * k, at.Width * k, at.Height * k);
            var mark = new RectangleF(pic.Left + cut.X * pic.Width, pic.Top + cut.Y * pic.Height, Math.Max(2, cut.Width * pic.Width), Math.Max(2, cut.Height * pic.Height));
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (whole != null) g.DrawImage(whole, pic);
            else PaintSquares(g, box, 14 * k);
            // The cut itself is sharper than the small photo it came from.
            if (piece != null) g.DrawImage(piece, mark);
            if (plain) return;
            if (whole != null)
                using (var around = new Region(box))
                {
                    around.Exclude(mark);
                    using (var dim = new SolidBrush(Color.FromArgb(107, 9, 13, 15))) g.FillRegion(dim, around);
                }
            using (var pen = new Pen(Theme.Lighten(t.Accent, 0.22), Math.Max(1f, 1.5f * k))) g.DrawRectangle(pen, mark.X, mark.Y, mark.Width, mark.Height);
            if (clicks == null) return;
            for (int i = 0; i < clicks.Count; i++)
            {
                var c = clicks[i];
                float d = (large ? 21 : 8) * k;
                var dot = new RectangleF(pic.Left + c.X * pic.Width - d / 2, pic.Top + c.Y * pic.Height - d / 2, d, d);
                using (var b = new SolidBrush(t.AccentFill)) g.FillEllipse(b, dot);
                using (var pen = new Pen(Color.White, Math.Max(1f, 1.5f * k))) g.DrawEllipse(pen, dot);
                if (!large) continue;
                var inside = Rectangle.Round(dot);
                if (clicks.Count > 1) Draw.Text(g, (i + 1).ToString(), Fonts.SmallBold, t.AccentText, inside, ContentAlignment.MiddleCenter);
                else Icons.Paint(g, Icons.Cursor, Rectangle.Inflate(inside, -(int)(5 * k), -(int)(5 * k)), t.AccentText);
            }
        }

        // Squares behind a cut whose screen is not kept.
        internal static void PaintSquares(Graphics g, Rectangle box, float step)
        {
            if (step < 3) return;
            using (var pen = new Pen(Color.FromArgb(14, 255, 255, 255)))
            {
                for (float x = box.Left + step; x < box.Right; x += step) g.DrawLine(pen, x, box.Top, x, box.Bottom);
                for (float y = box.Top + step; y < box.Bottom; y += step) g.DrawLine(pen, box.Left, y, box.Right, y);
            }
        }

        // No picture yet: the frame drawn as a place to fill.
        internal static void PaintMissing(Graphics g, Theme t, Rectangle box, float radius, float k, Font mark)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Draw.Rounded(box, Math.Max(1, (int)Math.Round(radius))))
            {
                using (var b = new SolidBrush(Theme.Blend(t.Input, t.Background, 0.3))) g.FillPath(b, path);
                using (var pen = new Pen(Theme.Blend(t.Input, t.Warning, 0.62), Math.Max(1f, 1.4f * k)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
            }
            Draw.Text(g, "?", mark, t.WarningInk, box, ContentAlignment.MiddleCenter);
            g.Restore(state);
        }

        // Where it clicks, as fractions of the screen the clicks were marked on.
        internal static List<PointF> ClicksOf(Reaction r)
        {
            var list = new List<PointF>();
            if (r == null || r.Act != "clicks" || r.Clicks == null || r.ClickRefW <= 0 || r.ClickRefH <= 0) return list;
            foreach (var c in r.Clicks) list.Add(new PointF((c.X + 0.5f) / r.ClickRefW, (c.Y + 0.5f) / r.ClickRefH));
            return list;
        }

        // The cut itself, read from what the flow keeps (null: unreadable).
        internal static Bitmap PieceOf(Reaction r, int index = 0)
        {
            if (r == null || !r.HasImage || index < 0 || index >= r.Images.Count) return null;
            var px = Pixels.FromPngBase64(r.Images[index].Png, ImageFind.MaxSide);
            return px == null ? null : px.ToBitmap();
        }

        internal static RectangleF CutOf(ReactionImage im)
        {
            if (im == null || im.RefW <= 0 || im.RefH <= 0) return new RectangleF(0, 0, 1, 1);
            return new RectangleF(im.X / (float)im.RefW, im.Y / (float)im.RefH, im.W / (float)im.RefW, im.H / (float)im.RefH);
        }

        // The click does not need to be on what it looks for: it knows the
        // screen by the title and presses the button.
        internal static bool ClicksOutside(Reaction r)
        {
            if (r == null || !r.HasImage) return false;
            var cut = CutOf(r.Images[0]);
            return ClicksOf(r).Exists(p => !cut.Contains(p));
        }
    }
}
