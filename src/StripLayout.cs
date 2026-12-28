using System;
using System.Drawing;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.20: the strip's measures, in design pixels (96 dpi). The strip
    // itself (MainForm.LayoutCompactStrip, FillCompactLine, CompactSize) and
    // its picture on the Janela page (StripScene, in WindowPreview) both take
    // them from here: the picture had stayed as the strip was in 3.4 (one
    // line, no key, round ends) while the strip grew a key, a second line and
    // a flow's line.
    internal static class StripLayout
    {
        // The strip with one slot, or with two (a line each), before it widens.
        public static Size Base(bool two) { return two ? new Size(356, 70) : new Size(290, 44); }

        // Where a line's words start.
        public static int TextLeft(bool two) { return two ? 34 : 32; }

        public static Rectangle Dot(bool two, int row)
        {
            return two ? new Rectangle(14, row == 0 ? 16 : 42, 14, 14) : new Rectangle(12, 15, 14, 14);
        }

        // The middle of a line: its words and its key are centred on it.
        public static int Middle(bool two, int row) { return two ? (row == 0 ? 24 : 50) : 22; }

        // A line's button (stop, or run again), before the strip widens.
        // 3.6: `alone`: without the way back to the window it takes its end.
        public static Rectangle Stop(bool two, int row, bool alone = false)
        {
            var r = two ? new Rectangle(284, row == 0 ? 13 : 39, 22, 22) : new Rectangle(218, 7, 30, 30);
            if (alone) r.X = Expand(two).Right - r.Width;
            return r;
        }

        public static int StopRadius(bool two) { return two ? 6 : 8; }

        public static Rectangle Expand(bool two) { return two ? new Rectangle(314, 20, 30, 30) : new Rectangle(252, 7, 30, 30); }

        public const int ExpandRadius = 8;

        // The key's words end this far before the line's button; the line's
        // words end this far before the key (or the button, without a key).
        public const int KeyGap = 5, WordsGap = 6;

        // The preparation shortcut sits immediately before the key, so the
        // key/play/expand positions remain familiar and unchanged.
        public const int PreparationGap = 5;
        public static Rectangle Preparation(bool two, int beforeX, int middle, Func<int, int> px)
        {
            int side = px(two ? 22 : 26);
            return new Rectangle(beforeX - px(PreparationGap) - side, middle - side / 2, side, side);
        }

        // Room kept after a name for "· [logo] Roblox" (two slots).
        public const int AppReserve = 46;

        // The lines under the rows (3.6: from the dot's edge, a macro's too):
        // their top, their right margin, how tall one is, what is under them.
        public static int LinesTop(bool two) { return two ? 70 : 44; }
        public static int LinesLeft(bool two) { return Dot(two, 0).X; }

        public const int LinesRight = 12, LineHeight = 28, LinesFoot = 2;

        // The window's corners: round ends with one line, less round with
        // two, softer with a line under the rows (or a recording's).
        public static int Corner(bool two, bool lines) { return lines ? 14 : two ? 18 : 22; }

        // While recording (3.4): this wide, for the clock and the actions
        // (they change all the time: the strip does not follow them), with a
        // line under the rows for what to do or what did not enter.
        public const int RecordingWidth = 330;

        public static Size Recording(bool two)
        {
            return new Size(Math.Max(Base(two).Width, RecordingWidth), LinesTop(two) + LineHeight + LinesFoot);
        }
    }

    // 3.5.20: what the Janela page's picture of the strip shows: what the
    // person has on the Controle as the strip says it, the first one mid-run,
    // the second one waiting, the keys that run them and a flow's line.
    internal sealed class StripSample
    {
        public bool Two;
        public readonly StripSampleRow[] Rows = { new StripSampleRow(), new StripSampleRow() };
        public FlowLineText Line;      // under the rows, the first slot's (null: none)
    }

    internal sealed class StripSampleRow
    {
        public string Main = "", Sub = "", App = "", Key = "";
        public Image Icon;             // the game's logo, before App
        public bool Running;           // a green dot and the stop button; else a grey dot and Rodar
        public bool Enabled = true;    // Rodar (nothing to run: dimmed)
        public bool FlowName;          // its words are a name: never cut, the strip widens
        public bool Preparation = false; // stopped PC macro: eye beside the play key
    }

    // 3.5.20: the strip of a sample, placed as MainForm places the real one
    // (the same measures, the same order of giving way: a name before the
    // key, the game's name before the name), and drawn with the real one's
    // pieces (the dot's glow, the buttons' colours, the flow line's own
    // drawing). Device pixels: `px` turns design pixels into them.
    internal sealed class StripScene
    {
        public bool Two;
        public Size Size;
        public int Corner;
        public readonly Rectangle[] Dots = new Rectangle[2], Stops = new Rectangle[2], Keys = new Rectangle[2],
                                    Mains = new Rectangle[2], Subs = new Rectangle[2], Logos = new Rectangle[2], Preparations = new Rectangle[2];
        public readonly string[] MainTexts = { "", "" }, SubTexts = { "", "" };
        public Rectangle Expand;
        public Rectangle Line;         // empty: no line
        public int LineSlot;
        private StripSample _sample;

        // A label sized as the strip's (TextLabel with AutoSize).
        private static Size LabelSize(string text, Font f)
        {
            var s = Draw.MeasureText(text ?? "", f, 0f);
            return new Size(s.Width + 2, Math.Max(s.Height, f.Height));
        }

        private static string Ellipsize(string s, Font f, int maxWidth)
        {
            if (Draw.MeasureText(s, f, 0f).Width <= maxWidth) return s;
            while (s.Length > 1 && Draw.MeasureText(s.TrimEnd() + "…", f, 0f).Width > maxWidth)
                s = s.Substring(0, s.Length - 1);
            return s.TrimEnd() + "…";
        }

        // What the strip keeps to the right of a line's words: its button,
        // its key and their gaps (MainForm: ClientSize.Width - limit).
        private static int RightOfWords(StripSample s, int row, Func<int, int> px)
        {
            var stop = StripLayout.Stop(s.Two, row);
            int keyW = s.Rows[row].Key.Length > 0 ? LabelSize(s.Rows[row].Key, Fonts.SmallBold).Width + px(StripLayout.KeyGap) : 0;
            int guideW = s.Rows[row].Preparation && !s.Rows[row].Running
                ? px(s.Two ? 22 : 26) + px(StripLayout.PreparationGap) : 0;
            return px(StripLayout.Base(s.Two).Width) - px(stop.X) + keyW + guideW + px(StripLayout.WordsGap);
        }

        // A name whole on its line (MainForm.RowNeed).
        private static int RowNeed(StripSample s, int row, Func<int, int> px)
        {
            var r = s.Rows[row];
            int w = px(StripLayout.TextLeft(s.Two)) + Draw.MeasureText(r.Main, Fonts.Control, 0f).Width + px(4);
            if (r.App.Length > 0)
                w += Draw.MeasureText(" ·", Fonts.Control, 0f).Width + px(4) + (r.Icon != null ? px(14) + px(4) : 0) + Draw.MeasureText(r.App, Fonts.Body, 0f).Width + px(2);
            else if (r.Sub.Length > 0) w += px(2) + Draw.MeasureText(r.Sub, Fonts.Body, 0f).Width + px(2);
            return w + RightOfWords(s, row, px);
        }

        public static StripScene Of(StripSample s, Func<int, int> px)
        {
            var sc = new StripScene { Two = s.Two, _sample = s };
            bool two = s.Two;
            int rows = two ? 2 : 1;
            var size = StripLayout.Base(two);
            int w = px(size.Width), h = px(size.Height), most = px(MainForm.MaxStripWidth);
            int need = 0;
            for (int i = 0; i < rows; i++) if (s.Rows[i].FlowName) need = Math.Max(need, RowNeed(s, i, px));
            int left = px(StripLayout.TextLeft(two));
            if (s.Line == null && need > w) w = Math.Min(most, need);
            if (s.Line != null)
            {
                int lineX = px(StripLayout.LinesLeft(two));
                sc.LineSlot = two ? 1 : 0;
                int natural = lineX + px(StripLayout.LinesRight) + FlowStripLine.NaturalWidthOf(s.Line, sc.LineSlot, px);
                w = Math.Max(w, Math.Min(most, Math.Max(need, natural)));
                int lineW = w - lineX - px(StripLayout.LinesRight);
                int lineH = FlowStripLine.HeightOf(s.Line, sc.LineSlot, lineW, px);
                int top = px(StripLayout.LinesTop(two));
                h = Math.Max(h, top + lineH + px(StripLayout.LinesFoot));
                sc.Line = new Rectangle(lineX, top, lineW, lineH);
            }
            sc.Size = new Size(w, h);
            sc.Corner = px(StripLayout.Corner(two, s.Line != null));
            int extra = Math.Max(0, w - px(size.Width));
            var ex = StripLayout.Expand(two);
            sc.Expand = new Rectangle(px(ex.X) + extra, px(ex.Y), px(ex.Width), px(ex.Height));
            for (int i = 0; i < rows; i++)
            {
                var r = s.Rows[i];
                var d = StripLayout.Dot(two, i);
                sc.Dots[i] = new Rectangle(px(d.X), px(d.Y), px(d.Width), px(d.Height));
                var st = StripLayout.Stop(two, i);
                var stop = sc.Stops[i] = new Rectangle(px(st.X) + extra, px(st.Y), px(st.Width), px(st.Height));
                int middle = px(StripLayout.Middle(two, i));
                var keySize = LabelSize(r.Key, Fonts.SmallBold);
                sc.Keys[i] = r.Key.Length > 0 ? new Rectangle(stop.Left - keySize.Width - px(StripLayout.KeyGap), middle - keySize.Height / 2, keySize.Width, keySize.Height) : Rectangle.Empty;
                int before = r.Key.Length > 0 ? sc.Keys[i].Left : stop.Left;
                if (r.Preparation && !r.Running)
                {
                    sc.Preparations[i] = StripLayout.Preparation(two, before, middle, px);
                    before = sc.Preparations[i].Left;
                }
                int limit = before - px(StripLayout.WordsGap);
                // The name gives way before the key, never under it (FillCompactLine).
                int reserve = r.App.Length > 0 ? px(StripLayout.AppReserve) : 0;
                string main = r.Main;
                var mainSize = LabelSize(main, Fonts.Control);
                if (left + mainSize.Width > limit - reserve)
                {
                    main = Ellipsize(r.Main, Fonts.Control, Math.Max(px(24), limit - reserve - left) - 2);
                    mainSize = LabelSize(main, Fonts.Control);
                    while (left + mainSize.Width > limit - reserve && main.Length > 1)
                    {
                        main = Ellipsize(main.TrimEnd('…', ' '), Fonts.Control, mainSize.Width - px(8));
                        mainSize = LabelSize(main, Fonts.Control);
                    }
                }
                string sub = r.Sub;
                if (r.App.Length > 0)
                {
                    main += " ·";
                    mainSize = LabelSize(main, Fonts.Control);
                    int after = left + mainSize.Width;
                    if (r.Icon != null)
                    {
                        sc.Logos[i] = new Rectangle(after + px(4), middle - px(14) / 2, px(14), px(14));
                        after = sc.Logos[i].Right;
                    }
                    int subLeft = after + px(4), room = limit - subLeft;
                    sub = room > px(24) ? Ellipsize(r.App, Fonts.Body, room) : "";
                    var subSize = LabelSize(sub, Fonts.Body);
                    sc.Subs[i] = new Rectangle(subLeft, middle - subSize.Height / 2, subSize.Width, subSize.Height);
                }
                else
                {
                    var subSize = LabelSize(sub, Fonts.Body);
                    sc.Subs[i] = new Rectangle(left + mainSize.Width + px(2), middle - subSize.Height / 2, subSize.Width, subSize.Height);
                    if (sub.Length == 0 || sc.Subs[i].Right >= limit) sub = "";
                }
                sc.Mains[i] = new Rectangle(left, middle - mainSize.Height / 2, mainSize.Width, mainSize.Height);
                sc.MainTexts[i] = main;
                sc.SubTexts[i] = sub;
            }
            return sc;
        }

        // The pieces over the strip's backplate (painted by the caller, with
        // the strip's picture and veil): dots, words, keys, buttons, the line.
        public void Paint(Graphics g, Theme t, Func<int, int> px)
        {
            int rows = Two ? 2 : 1;
            for (int i = 0; i < rows; i++)
            {
                var r = _sample.Rows[i];
                // The dot mid-breath while it runs (PulseDot), plain while it waits.
                PulseDot.PaintDot(g, Dots[i], r.Running ? t.Success : t.Muted, r.Running ? 0.525 : 0.22);
                Draw.Text(g, MainTexts[i], Fonts.Control, t.Text, Mains[i], ContentAlignment.MiddleLeft);
                if (!Logos[i].IsEmpty && r.Icon != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(r.Icon, Logos[i]);
                }
                if (SubTexts[i].Length > 0) Draw.Text(g, SubTexts[i], Fonts.Body, t.Muted, Subs[i], ContentAlignment.MiddleLeft);
                if (r.Key.Length > 0) Draw.Text(g, r.Key, Fonts.SmallBold, t.TextSecondary, Keys[i], ContentAlignment.MiddleLeft);
                if (!Preparations[i].IsEmpty)
                    PaintButton(g, t, Preparations[i], 6, t.Surface, t.Text, Icons.Eye, true, t.Border);
                if (r.Running) PaintButton(g, t, Stops[i], StripLayout.StopRadius(Two), t.Danger, Color.White, Icons.Stop, true);
                else PaintButton(g, t, Stops[i], StripLayout.StopRadius(Two), t.Accent, t.AccentText, Icons.Play, r.Enabled);
            }
            PaintButton(g, t, Expand, StripLayout.ExpandRadius, t.Surface, t.Text, Icons.Expand, true, t.Border);
            if (!Line.IsEmpty) FlowStripLine.PaintLine(g, t, _sample.Line, LineSlot, Line, px);
        }

        // A strip button at rest (IconButton): its colour, its 16 px icon.
        private static void PaintButton(Graphics g, Theme t, Rectangle area, int radius, Color back, Color fore, string icon, bool enabled, Color border = default(Color))
        {
            if (!enabled)
            {
                back = Theme.Blend(back, t.Background, 0.55);
                fore = Theme.Blend(fore, t.Background, 0.5);
                if (border != Color.Empty) border = Theme.Blend(border, t.Background, 0.5);
            }
            var rect = new Rectangle(area.X, area.Y, area.Width - 1, area.Height - 1);
            Draw.FillRounded(g, rect, radius, back);
            if (border != Color.Empty) Draw.StrokeRounded(g, rect, radius, border, 1f);
            Icons.Paint(g, icon, new Rectangle(area.X + (area.Width - 16) / 2, area.Y + (area.Height - 16) / 2, 16, 16), fore);
        }
    }
}
