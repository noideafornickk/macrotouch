using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MacroTouch.Ui
{
    // The mockup's icon set, redrawn as GDI+ paths on the same 16-unit grid
    // (1.5 px stroke, round caps and joins), so the app and the design share
    // one line weight instead of borrowing a system icon font.
    public static class Icons
    {
        public const string Folder = "folder";
        public const string Save = "save";
        public const string Gear = "gear";
        public const string Minus = "minus";
        public const string Close = "close";
        public const string Record = "record";
        public const string Play = "play";
        public const string Stop = "stop";
        public const string Pencil = "pencil";
        public const string Eye = "eye";
        public const string Trash = "trash";
        public const string Up = "up";
        public const string Down = "down";
        public const string Plus = "plus";
        public const string Check = "check";
        public const string Keyboard = "keyboard";
        public const string Sliders = "sliders";
        public const string Window = "window";
        public const string Palette = "palette";
        public const string Photo = "photo";
        public const string Warning = "warning";
        public const string Chevron = "chevron";
        public const string Expand = "expand";
        public const string EyeOff = "eyeoff";
        // The rail, the drawer and the tiles of the redesign (3.0).
        public const string List = "list";
        public const string Swap = "swap";
        public const string Help = "help";
        public const string Pin = "pin";
        public const string Left = "left";
        public const string Right = "right";
        public const string Info = "info";
        public const string Flow = "flow";
        public const string Control = "control";
        public const string Monitor = "monitor";
        public const string Speed = "speed";
        public const string Repeat = "repeat";
        public const string Cursor = "cursor";
        // 3.3: the recording's window.
        public const string Pause = "pause";
        public const string Undo = "undo";
        public const string Film = "film";
        // 3.3.1: the sheet of a recorded round (who plays, what it takes).
        public const string Hand = "hand";
        public const string Clock = "clock";
        public const string Disk = "disk";
        public const string Camera = "camera";
        // 3.3.3: the capture freezes the picture; a copy (the questions).
        public const string Freeze = "freeze";
        public const string Copy = "copy";
        public const string TrayIn = "trayin";   // 3.5.8: put into (the slot)
        public const string Map = "map";         // 3.5.8: the flow's map
        // 3.5.15: the flow page's header and menus.
        public const string Redo = "redo";       // Undo, mirrored (it was a ">" that read as "next")
        public const string Export = "export";   // out of the tray (a floppy read as "Salvar")
        public const string More = "more";       // ⋯: the rest of a thing's actions
        public const string PanelRight = "panelright";   // fold the details panel
        public const string Shrink = "shrink";   // Expand's way back
        public const string Image = "image";     // a reaction's picture: a frame and its cut
        public const string Fit = "fit";         // the map's Ajustar, compact: the view's four corners
        // 3.5.16: the title bar's □ (the window enlarged) and its way back.
        public const string Maximize = "maximize";
        public const string Restore = "restore";
        public const string Import = "import";    // a page with an arrow coming in (the tray is "put in the slot")
        // 3.6: the flow's map: on to the next stage, again from the first step; testing in the game.
        public const string Next = "next";
        public const string Restart = "restart";
        public const string Flask = "flask";

        public static void Paint(Graphics g, string name, Rectangle bounds, Color color)
        {
            Paint(g, name, bounds, color, Color.Empty);
        }

        // `knockout` is the colour behind the icon, used where the design
        // punches a hole (the slider knobs, the palette notch).
        public static void Paint(Graphics g, string name, Rectangle bounds, Color color, Color knockout)
        {
            if (string.IsNullOrEmpty(name) || bounds.Width <= 0 || bounds.Height <= 0) return;
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float s = Math.Min(bounds.Width, bounds.Height) / 16f;
            g.TranslateTransform(bounds.X + (bounds.Width - 16f * s) / 2f, bounds.Y + (bounds.Height - 16f * s) / 2f);
            g.ScaleTransform(s, s);

            using (var pen = new Pen(color, 1.5f))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case Folder: DrawFolder(g, pen); break;
                    case Save: DrawSave(g, pen); break;
                    case Gear: DrawGear(g, pen); break;
                    case Minus: g.DrawLine(pen, 3.5f, 8f, 12.5f, 8f); break;
                    case Close: g.DrawLine(pen, 4f, 4f, 12f, 12f); g.DrawLine(pen, 12f, 4f, 4f, 12f); break;
                    case Record: g.FillEllipse(brush, 3.5f, 3.5f, 9f, 9f); break;
                    case Play: g.FillPolygon(brush, new[] { new PointF(5f, 3.5f), new PointF(5f, 12.5f), new PointF(12.5f, 8f) }); break;
                    case Stop: FillRounded(g, brush, 3.5f, 3.5f, 9f, 9f, 1.5f); break;
                    case Pencil: g.DrawPolygon(pen, new[] { new PointF(11.3f, 2.7f), new PointF(13.3f, 4.7f), new PointF(5f, 13f), new PointF(3f, 13f), new PointF(3f, 11f) }); break;
                    case Eye: DrawEye(g, pen); break;
                    case EyeOff: DrawEye(g, pen); g.DrawLine(pen, 3f, 13.5f, 13f, 2.5f); break;   // the eye, crossed out
                    case Trash: DrawTrash(g, pen); break;
                    case Up: g.DrawLines(pen, new[] { new PointF(4f, 10f), new PointF(8f, 6f), new PointF(12f, 10f) }); break;
                    case Down: g.DrawLines(pen, new[] { new PointF(4f, 6f), new PointF(8f, 10f), new PointF(12f, 6f) }); break;
                    case Chevron: pen.Width = 1.75f; g.DrawLines(pen, new[] { new PointF(4f, 6f), new PointF(8f, 10f), new PointF(12f, 6f) }); break;
                    case Expand:
                        g.DrawLines(pen, new[] { new PointF(9.5f, 2.5f), new PointF(13.5f, 2.5f), new PointF(13.5f, 6.5f) });
                        g.DrawLine(pen, 13.5f, 2.5f, 9f, 7f);
                        g.DrawLines(pen, new[] { new PointF(2.5f, 9.5f), new PointF(2.5f, 13.5f), new PointF(6.5f, 13.5f) });
                        g.DrawLine(pen, 2.5f, 13.5f, 7f, 9f);
                        break;
                    case Plus: g.DrawLine(pen, 8f, 3.5f, 8f, 12.5f); g.DrawLine(pen, 3.5f, 8f, 12.5f, 8f); break;
                    case Check: pen.Width = 1.75f; g.DrawLines(pen, new[] { new PointF(3f, 8.5f), new PointF(6f, 11.5f), new PointF(13f, 4.5f) }); break;
                    case Keyboard: DrawKeyboard(g, pen); break;
                    case Sliders: DrawSliders(g, pen, knockout); break;
                    case Window: DrawRounded(g, pen, 2f, 3f, 12f, 10f, 1.5f); g.DrawLine(pen, 2f, 6.2f, 14f, 6.2f); break;
                    case Palette: DrawPalette(g, pen, brush, knockout); break;
                    case Photo: DrawPhoto(g, pen, brush); break;
                    case Warning: DrawWarning(g, pen, brush); break;
                    case List:
                        g.DrawLine(pen, 6f, 4f, 14f, 4f); g.DrawLine(pen, 6f, 8f, 14f, 8f); g.DrawLine(pen, 6f, 12f, 14f, 12f);
                        g.FillEllipse(brush, 1.8f, 3f, 2f, 2f); g.FillEllipse(brush, 1.8f, 7f, 2f, 2f); g.FillEllipse(brush, 1.8f, 11f, 2f, 2f);
                        break;
                    case Swap:
                        g.DrawLines(pen, new[] { new PointF(2.5f, 5.5f), new PointF(11.5f, 5.5f), new PointF(9f, 3f) });
                        g.DrawLines(pen, new[] { new PointF(13.5f, 10.5f), new PointF(4.5f, 10.5f), new PointF(7f, 13f) });
                        break;
                    case Help: DrawHelp(g, pen, brush); break;
                    case Pin:
                        g.DrawPolygon(pen, new[] { new PointF(6f, 2.5f), new PointF(10f, 2.5f), new PointF(9.4f, 6.7f), new PointF(11.5f, 8.7f),
                                                   new PointF(11.5f, 10f), new PointF(4.5f, 10f), new PointF(4.5f, 8.7f), new PointF(6.6f, 6.7f) });
                        g.DrawLine(pen, 8f, 10f, 8f, 13.5f);
                        break;
                    case Left: g.DrawLines(pen, new[] { new PointF(10f, 3.5f), new PointF(5.5f, 8f), new PointF(10f, 12.5f) }); break;
                    case Right: g.DrawLines(pen, new[] { new PointF(6f, 3.5f), new PointF(10.5f, 8f), new PointF(6f, 12.5f) }); break;
                    case Info:
                        g.DrawEllipse(pen, 1.7f, 1.7f, 12.6f, 12.6f);
                        g.DrawLine(pen, 8f, 7f, 8f, 11.5f);
                        g.FillEllipse(brush, 7.3f, 4.1f, 1.4f, 1.4f);
                        break;
                    case Flow: DrawFlow(g, pen); break;
                    case Control: g.FillPolygon(brush, new[] { new PointF(4f, 2.8f), new PointF(4f, 13.2f), new PointF(13f, 8f) }); break;
                    case Monitor:
                        DrawRounded(g, pen, 1.5f, 2.5f, 13f, 8.5f, 1.2f);
                        g.DrawLine(pen, 6f, 13.5f, 10f, 13.5f);
                        g.DrawLine(pen, 8f, 11f, 8f, 13.5f);
                        break;
                    case Speed: DrawSpeed(g, pen, brush); break;
                    case Repeat: DrawRepeat(g, pen); break;
                    case Cursor: g.FillPolygon(brush, new[] { new PointF(3.5f, 2.5f), new PointF(12.5f, 7f), new PointF(8.5f, 8f), new PointF(7.5f, 12f) }); break;
                    case Pause: FillRounded(g, brush, 4f, 3.5f, 3f, 9f, 1f); FillRounded(g, brush, 9f, 3.5f, 3f, 9f, 1f); break;
                    case Undo:
                        g.DrawLines(pen, new[] { new PointF(6f, 3.5f), new PointF(3.5f, 6f), new PointF(6f, 8.5f) });
                        g.DrawLine(pen, 3.5f, 6f, 9.5f, 6f);
                        g.DrawArc(pen, 6f, 6f, 7f, 7f, -90f, 180f);
                        g.DrawLine(pen, 9.5f, 13f, 6f, 13f);
                        break;
                    case Film:
                        DrawRounded(g, pen, 2.5f, 3f, 11f, 10f, 1.2f);
                        g.DrawLine(pen, 5.5f, 3f, 5.5f, 13f);
                        g.DrawLine(pen, 10.5f, 3f, 10.5f, 13f);
                        break;
                    case Hand: DrawHand(g, pen); break;
                    case Clock:
                        g.DrawEllipse(pen, 1.8f, 1.8f, 12.4f, 12.4f);
                        g.DrawLines(pen, new[] { new PointF(8f, 4.6f), new PointF(8f, 8f), new PointF(10.4f, 9.5f) });
                        break;
                    case Disk:
                        DrawRounded(g, pen, 2f, 3.5f, 12f, 9f, 1.5f);
                        g.DrawLine(pen, 2f, 9.3f, 14f, 9.3f);
                        g.FillEllipse(brush, 10.8f, 10.3f, 1.2f, 1.2f);
                        break;
                    case Camera:
                        g.DrawPolygon(pen, new[] { new PointF(2f, 5.5f), new PointF(4.5f, 5.5f), new PointF(6f, 3.5f), new PointF(10f, 3.5f),
                                                   new PointF(11.5f, 5.5f), new PointF(14f, 5.5f), new PointF(14f, 12.5f), new PointF(2f, 12.5f) });
                        g.DrawEllipse(pen, 5.7f, 6.7f, 4.6f, 4.6f);
                        break;
                    case Freeze:
                        g.DrawLine(pen, 8f, 1.8f, 8f, 14.2f);
                        g.DrawLine(pen, 2.6f, 4.9f, 13.4f, 11.1f);
                        g.DrawLine(pen, 2.6f, 11.1f, 13.4f, 4.9f);
                        g.DrawLines(pen, new[] { new PointF(6.3f, 2.9f), new PointF(8f, 4.4f), new PointF(9.7f, 2.9f) });
                        g.DrawLines(pen, new[] { new PointF(6.3f, 13.1f), new PointF(8f, 11.6f), new PointF(9.7f, 13.1f) });
                        break;
                    case TrayIn:
                        g.DrawLines(pen, new[] { new PointF(2.5f, 9.5f), new PointF(2.5f, 13f), new PointF(13.5f, 13f), new PointF(13.5f, 9.5f) });
                        g.DrawLine(pen, 8f, 2.5f, 8f, 9.5f);
                        g.DrawLines(pen, new[] { new PointF(5f, 6.5f), new PointF(8f, 9.5f), new PointF(11f, 6.5f) });
                        break;
                    case Map:
                        g.DrawPolygon(pen, new[] { new PointF(2f, 4f), new PointF(6f, 2.5f), new PointF(10f, 4f), new PointF(14f, 2.5f),
                                                   new PointF(14f, 12f), new PointF(10f, 13.5f), new PointF(6f, 12f), new PointF(2f, 13.5f) });
                        g.DrawLine(pen, 6f, 2.5f, 6f, 12f);
                        g.DrawLine(pen, 10f, 4f, 10f, 13.5f);
                        break;
                    case Copy:
                        DrawRounded(g, pen, 5f, 5f, 8.5f, 8.5f, 1.5f);
                        g.DrawLines(pen, new[] { new PointF(11f, 5f), new PointF(11f, 3.5f), new PointF(10f, 2.5f), new PointF(3.5f, 2.5f),
                                                 new PointF(2.5f, 3.5f), new PointF(2.5f, 10f), new PointF(3.5f, 11f), new PointF(5f, 11f) });
                        break;
                    case Redo:
                        g.DrawLines(pen, new[] { new PointF(10f, 3.5f), new PointF(12.5f, 6f), new PointF(10f, 8.5f) });
                        g.DrawLine(pen, 12.5f, 6f, 6.5f, 6f);
                        g.DrawArc(pen, 3f, 6f, 7f, 7f, 90f, 180f);
                        g.DrawLine(pen, 6.5f, 13f, 10f, 13f);
                        break;
                    case Export:
                        g.DrawLines(pen, new[] { new PointF(2.5f, 9.5f), new PointF(2.5f, 13f), new PointF(13.5f, 13f), new PointF(13.5f, 9.5f) });
                        g.DrawLine(pen, 8f, 9.5f, 8f, 2.5f);
                        g.DrawLines(pen, new[] { new PointF(5f, 5.5f), new PointF(8f, 2.5f), new PointF(11f, 5.5f) });
                        break;
                    case More:
                        g.FillEllipse(brush, 2.4f, 6.9f, 2.2f, 2.2f);
                        g.FillEllipse(brush, 6.9f, 6.9f, 2.2f, 2.2f);
                        g.FillEllipse(brush, 11.4f, 6.9f, 2.2f, 2.2f);
                        break;
                    case PanelRight:
                        DrawRounded(g, pen, 2f, 2.5f, 12f, 11f, 1.5f);
                        g.DrawLine(pen, 10f, 2.5f, 10f, 13.5f);
                        g.DrawLines(pen, new[] { new PointF(5.5f, 6f), new PointF(7.5f, 8f), new PointF(5.5f, 10f) });
                        break;
                    case Shrink:
                        g.DrawLines(pen, new[] { new PointF(13.5f, 6.5f), new PointF(9.5f, 6.5f), new PointF(9.5f, 2.5f) });
                        g.DrawLine(pen, 9.5f, 6.5f, 14f, 2f);
                        g.DrawLines(pen, new[] { new PointF(2.5f, 9.5f), new PointF(6.5f, 9.5f), new PointF(6.5f, 13.5f) });
                        g.DrawLine(pen, 6.5f, 9.5f, 2f, 14f);
                        break;
                    case Image:
                        DrawRounded(g, pen, 1.8f, 3f, 12.4f, 10f, 1.5f);
                        DrawRounded(g, pen, 6.5f, 6.2f, 4.5f, 3.6f, 0.8f);
                        break;
                    case Maximize: DrawRounded(g, pen, 4f, 4f, 8f, 8f, 1f); break;
                    case Import:
                        g.DrawLines(pen, new[] { new PointF(6f, 5.5f), new PointF(6f, 2.5f), new PointF(10.5f, 2.5f), new PointF(13.5f, 5.5f),
                                                 new PointF(13.5f, 13.5f), new PointF(6f, 13.5f), new PointF(6f, 10.5f) });
                        g.DrawLine(pen, 1.5f, 8f, 9.5f, 8f);
                        g.DrawLines(pen, new[] { new PointF(7f, 5.5f), new PointF(9.5f, 8f), new PointF(7f, 10.5f) });
                        break;
                    case Next:
                        g.DrawLine(pen, 8f, 2.8f, 8f, 12.4f);
                        g.DrawLines(pen, new[] { new PointF(4.2f, 8.8f), new PointF(8f, 12.6f), new PointF(11.8f, 8.8f) });
                        break;
                    case Restart:
                        g.DrawArc(pen, 3f, 3f, 10f, 10f, 0f, 312f);
                        g.DrawLines(pen, new[] { new PointF(13f, 2.6f), new PointF(13f, 5.4f), new PointF(10.2f, 5.4f) });
                        break;
                    case Flask:
                        g.DrawLine(pen, 6f, 2.5f, 10f, 2.5f);
                        g.DrawLine(pen, 5.3f, 10f, 10.7f, 10f);
                        using (var p = new GraphicsPath())
                        {
                            p.AddLine(7f, 2.5f, 7f, 6.4f);
                            p.AddLine(7f, 6.4f, 3.6f, 12.4f);
                            p.AddBezier(3.6f, 12.4f, 3.2f, 13.2f, 3.7f, 14f, 4.6f, 14f);
                            p.AddLine(4.6f, 14f, 11.4f, 14f);
                            p.AddBezier(11.4f, 14f, 12.3f, 14f, 12.8f, 13.2f, 12.4f, 12.4f);
                            p.AddLine(12.4f, 12.4f, 9f, 6.4f);
                            p.AddLine(9f, 6.4f, 9f, 2.5f);
                            g.DrawPath(pen, p);
                        }
                        break;
                    case Restore:
                        DrawRounded(g, pen, 3.5f, 5.5f, 7f, 7f, 1f);
                        g.DrawLines(pen, new[] { new PointF(5.5f, 5.5f), new PointF(5.5f, 3.5f), new PointF(12.5f, 3.5f), new PointF(12.5f, 10.5f), new PointF(10.5f, 10.5f) });
                        break;
                    case Fit:
                        g.DrawLines(pen, new[] { new PointF(2.5f, 6f), new PointF(2.5f, 2.5f), new PointF(6f, 2.5f) });
                        g.DrawLines(pen, new[] { new PointF(10f, 2.5f), new PointF(13.5f, 2.5f), new PointF(13.5f, 6f) });
                        g.DrawLines(pen, new[] { new PointF(13.5f, 10f), new PointF(13.5f, 13.5f), new PointF(10f, 13.5f) });
                        g.DrawLines(pen, new[] { new PointF(6f, 13.5f), new PointF(2.5f, 13.5f), new PointF(2.5f, 10f) });
                        DrawRounded(g, pen, 5.5f, 6f, 5f, 4f, 0.8f);
                        break;
                }
            }
            g.Restore(state);
        }

        private static void DrawFolder(Graphics g, Pen pen)
        {
            using (var p = new GraphicsPath())
            {
                p.AddLine(2f, 12.5f, 2f, 4.5f);
                p.AddArc(2f, 3f, 3f, 3f, 180f, 90f);
                p.AddLine(3.5f, 3f, 6f, 3f);
                p.AddLine(6f, 3f, 7.5f, 4.5f);
                p.AddLine(7.5f, 4.5f, 12.5f, 4.5f);
                p.AddArc(11f, 4.5f, 3f, 3f, 270f, 90f);
                p.AddLine(14f, 6f, 14f, 12.5f);
                p.AddArc(11f, 11f, 3f, 3f, 0f, 90f);
                p.AddLine(12.5f, 14f, 3.5f, 14f);
                p.AddArc(2f, 11f, 3f, 3f, 90f, 90f);
                p.CloseFigure();
                g.DrawPath(pen, p);
            }
        }

        private static void DrawSave(Graphics g, Pen pen)
        {
            g.DrawPolygon(pen, new[] { new PointF(3f, 3f), new PointF(11f, 3f), new PointF(13f, 5f), new PointF(13f, 13f), new PointF(3f, 13f) });
            g.DrawLines(pen, new[] { new PointF(5.5f, 3f), new PointF(5.5f, 6.5f), new PointF(10.5f, 6.5f), new PointF(10.5f, 3f) });
            g.DrawLines(pen, new[] { new PointF(5.5f, 13f), new PointF(5.5f, 9.5f), new PointF(10.5f, 9.5f), new PointF(10.5f, 13f) });
        }

        // A cog with eight teeth. The earlier "circle plus spokes" read as a
        // sun, which is not what a settings button should look like.
        private static void DrawGear(Graphics g, Pen pen)
        {
            var pts = new System.Collections.Generic.List<PointF>();
            const int teeth = 8;
            const float cx = 8f, cy = 8f, rOut = 7.2f, rIn = 5.3f;
            for (int k = 0; k < teeth; k++)
            {
                double a = k * Math.PI * 2 / teeth;
                pts.Add(Polar(cx, cy, rIn, a - 0.25));
                pts.Add(Polar(cx, cy, rOut, a - 0.13));
                pts.Add(Polar(cx, cy, rOut, a + 0.13));
                pts.Add(Polar(cx, cy, rIn, a + 0.25));
            }
            g.DrawPolygon(pen, pts.ToArray());
            g.DrawEllipse(pen, cx - 2.1f, cy - 2.1f, 4.2f, 4.2f);
        }

        private static PointF Polar(float cx, float cy, float r, double a)
        {
            return new PointF(cx + (float)(r * Math.Cos(a)), cy + (float)(r * Math.Sin(a)));
        }


        private static void DrawEye(Graphics g, Pen pen)
        {
            using (var p = new GraphicsPath())
            {
                p.AddBezier(1.5f, 8f, 4f, 3.5f, 12f, 3.5f, 14.5f, 8f);
                p.AddBezier(14.5f, 8f, 12f, 12.5f, 4f, 12.5f, 1.5f, 8f);
                g.DrawPath(pen, p);
            }
            g.DrawEllipse(pen, 6f, 6f, 4f, 4f);
        }

        private static void DrawTrash(Graphics g, Pen pen)
        {
            g.DrawLine(pen, 3f, 4.5f, 13f, 4.5f);
            g.DrawLines(pen, new[] { new PointF(6.5f, 4.5f), new PointF(6.5f, 3f), new PointF(9.5f, 3f), new PointF(9.5f, 4.5f) });
            g.DrawLines(pen, new[] { new PointF(4.5f, 4.5f), new PointF(5.2f, 13f), new PointF(10.8f, 13f), new PointF(11.5f, 4.5f) });
        }

        private static void DrawKeyboard(Graphics g, Pen pen)
        {
            DrawRounded(g, pen, 1.5f, 4f, 13f, 8f, 1.5f);
            g.DrawLine(pen, 4f, 7f, 5f, 7f);
            g.DrawLine(pen, 6.5f, 7f, 7.5f, 7f);
            g.DrawLine(pen, 9f, 7f, 10f, 7f);
            g.DrawLine(pen, 11.5f, 7f, 12.5f, 7f);
            g.DrawLine(pen, 5f, 9.5f, 11f, 9.5f);
        }

        private static void DrawSliders(Graphics g, Pen pen, Color knockout)
        {
            g.DrawLine(pen, 2f, 4.5f, 14f, 4.5f);
            g.DrawLine(pen, 2f, 8f, 14f, 8f);
            g.DrawLine(pen, 2f, 11.5f, 14f, 11.5f);
            Knob(g, pen, knockout, 5.5f, 4.5f);
            Knob(g, pen, knockout, 10.5f, 8f);
            Knob(g, pen, knockout, 7f, 11.5f);
        }

        private static void Knob(Graphics g, Pen pen, Color knockout, float cx, float cy)
        {
            if (knockout != Color.Empty)
                using (var b = new SolidBrush(knockout)) g.FillEllipse(b, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
            g.DrawEllipse(pen, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
        }

        private static void DrawPalette(Graphics g, Pen pen, Brush brush, Color knockout)
        {
            using (var p = new GraphicsPath())
            {
                p.AddArc(1.5f, 1.5f, 13f, 13f, 270f, -180f);         // top, round the left, to the bottom
                p.AddLine(8f, 14.5f, 9.6f, 13.2f);
                p.AddLine(9.6f, 13.2f, 9f, 11.5f);
                p.AddLine(9f, 11.5f, 10.2f, 10.4f);
                p.AddLine(10.2f, 10.4f, 11.5f, 10.4f);
                p.AddArc(1.5f, 1.5f, 13f, 13f, 18f, -108f);          // from the notch back to the top
                g.DrawPath(pen, p);
            }
            g.FillEllipse(brush, 4f, 6.5f, 2f, 2f);
            g.FillEllipse(brush, 6.5f, 3.7f, 2f, 2f);
            g.FillEllipse(brush, 10f, 5f, 2f, 2f);
        }

        private static void DrawPhoto(Graphics g, Pen pen, Brush brush)
        {
            DrawRounded(g, pen, 2f, 3f, 12f, 10f, 1.5f);
            g.FillEllipse(brush, 4.3f, 5.3f, 2.4f, 2.4f);
            g.DrawLines(pen, new[] { new PointF(2.5f, 12f), new PointF(6f, 8.5f), new PointF(8.5f, 11f), new PointF(10.5f, 9f), new PointF(13.5f, 12f) });
        }

        private static void DrawWarning(Graphics g, Pen pen, Brush brush)
        {
            g.DrawPolygon(pen, new[] { new PointF(8f, 2.2f), new PointF(14.5f, 13.5f), new PointF(1.5f, 13.5f) });
            g.DrawLine(pen, 8f, 6.5f, 8f, 9.5f);
            g.FillEllipse(brush, 7.2f, 10.9f, 1.6f, 1.6f);
        }

        // A question mark in a ring: the arc of the hook (radius 2 around
        // 8,6.2), the drop to the dot, and the dot.
        private static void DrawHelp(Graphics g, Pen pen, Brush brush)
        {
            g.DrawEllipse(pen, 1.7f, 1.7f, 12.6f, 12.6f);
            using (var p = new GraphicsPath())
            {
                p.AddArc(6f, 4.2f, 4f, 4f, 179f, 247f);
                p.AddBezier(8.8f, 8f, 8.2f, 8.3f, 8f, 8.7f, 8f, 9.3f);
                g.DrawPath(pen, p);
            }
            g.FillEllipse(brush, 7.4f, 11f, 1.2f, 1.2f);
        }

        // An open hand, palm facing: three fingers up and the thumb out to the
        // side ("Eu jogo": the person's own hand on the game).
        private static void DrawHand(Graphics g, Pen pen)
        {
            using (var p = new GraphicsPath())
            {
                p.AddLine(5.5f, 8.5f, 5.5f, 3.6f);
                p.AddArc(5.5f, 2.5f, 2.2f, 2.2f, 180f, 180f);
                p.AddLine(7.7f, 3.6f, 7.7f, 7.5f);
                p.StartFigure();
                p.AddLine(7.7f, 7.2f, 7.7f, 2.8f);
                p.AddArc(7.7f, 1.7f, 2.2f, 2.2f, 180f, 180f);
                p.AddLine(9.9f, 2.8f, 9.9f, 7.4f);
                p.StartFigure();
                p.AddLine(9.9f, 7.4f, 9.9f, 4.2f);
                p.AddArc(9.9f, 3.1f, 2.2f, 2.2f, 180f, 180f);
                p.AddLine(12.1f, 4.2f, 12.1f, 9.2f);
                p.AddBezier(12.1f, 9.2f, 12.1f, 12f, 10.4f, 14f, 7.8f, 14f);
                p.AddBezier(7.8f, 14f, 6.1f, 14f, 5f, 13.2f, 4.2f, 11.9f);
                p.AddLine(4.2f, 11.9f, 2.6f, 9.5f);
                p.AddBezier(2.6f, 9.5f, 2.1f, 8.8f, 2.6f, 7.9f, 3.4f, 8f);
                p.AddBezier(3.4f, 8f, 3.9f, 8f, 4.3f, 8.3f, 4.6f, 8.7f);
                p.AddLine(4.6f, 8.7f, 5.5f, 9.8f);
                g.DrawPath(pen, p);
            }
        }

        // Three nodes, one on the left forking into two on the right.
        private static void DrawFlow(Graphics g, Pen pen)
        {
            g.DrawEllipse(pen, 1.8f, 6.3f, 3.4f, 3.4f);
            g.DrawEllipse(pen, 10.8f, 2.3f, 3.4f, 3.4f);
            g.DrawEllipse(pen, 10.8f, 10.3f, 3.4f, 3.4f);
            g.DrawBezier(pen, 5.2f, 8f, 8.2f, 8f, 8.2f, 4f, 10.8f, 4f);
            g.DrawBezier(pen, 5.2f, 8f, 8.2f, 8f, 8.2f, 12f, 10.8f, 12f);
        }

        // A gauge: the dial (radius 6 around 8,9.1), the needle and its hub.
        private static void DrawSpeed(Graphics g, Pen pen, Brush brush)
        {
            using (var p = new GraphicsPath())
            {
                p.AddArc(2f, 3.1f, 12f, 12f, 156.4f, 227.2f);
                g.DrawPath(pen, p);
            }
            g.DrawLine(pen, 8f, 11.5f, 11f, 7f);
            g.FillEllipse(brush, 7f, 10.5f, 2f, 2f);
        }

        // Two rounded arrows chasing each other.
        private static void DrawRepeat(Graphics g, Pen pen)
        {
            using (var p = new GraphicsPath())
            {
                p.AddLine(3f, 6.5f, 3f, 5f);
                p.AddArc(3f, 3.5f, 3f, 3f, 180f, 90f);
                p.AddLine(4.5f, 3.5f, 12f, 3.5f);
                p.AddLine(12f, 3.5f, 10f, 1.5f);
                g.DrawPath(pen, p);
            }
            using (var p = new GraphicsPath())
            {
                p.AddLine(13f, 9.5f, 13f, 11f);
                p.AddArc(10f, 9.5f, 3f, 3f, 0f, 90f);
                p.AddLine(11.5f, 12.5f, 4f, 12.5f);
                p.AddLine(4f, 12.5f, 6f, 14.5f);
                g.DrawPath(pen, p);
            }
        }

        private static void DrawRounded(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (var p = RoundedPath(x, y, w, h, r)) g.DrawPath(pen, p);
        }

        private static void FillRounded(Graphics g, Brush b, float x, float y, float w, float h, float r)
        {
            using (var p = RoundedPath(x, y, w, h, r)) g.FillPath(b, p);
        }

        private static GraphicsPath RoundedPath(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180f, 90f);
            p.AddArc(x + w - d, y, d, d, 270f, 90f);
            p.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            p.AddArc(x, y + h - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
    }
}
