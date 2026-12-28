using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch
{
    // The cut and the clicks marked on a picture, in the picture's own
    // pixels, with undo. The capture's frozen picture and a recording's photo
    // are marked the same way: the control that shows the picture says where
    // it is drawn (View), hands over the mouse, and has the marks painted
    // over it.
    internal sealed class PictureMarks
    {
        public Size Picture;
        public Rectangle View;              // where the picture is drawn, in the control's pixels
        public bool AllowCut = true;        // a drag draws the cut (or moves it, from inside it)
        public bool AllowClicks;            // a click marks a point; a point can be dragged
        public bool ClickInsideCut;         // one point, kept inside the cut (a step's button)
        public int MaxClicks = Flow.MaxClicks;
        public int HitRadius = 16;          // how near a point a press grabs it (control pixels)
        public bool ShowCut = true;         // the cut is drawn (a photo other than the cut's shows only the clicks)
        // 3.3.3: the cut there was before (a picture taken again), in the
        // picture's pixels: while the cut is being made, a new one leaves it
        // dashed beside, and the size says which of the two is marked.
        public Rectangle Reference = Rectangle.Empty;
        public bool Sized = true;           // the size in pixels beside it (3.6: not on the photos of a round)
        public bool FaintClicks;            // the points are shown, dimmed (they are the next step's)

        private Rectangle _cut = Rectangle.Empty;
        private readonly List<Point> _clicks = new List<Point>();
        private readonly Stack<KeyValuePair<Rectangle, List<Point>>> _undo = new Stack<KeyValuePair<Rectangle, List<Point>>>();
        private Point _down;
        private bool _pressed, _dragging, _moveCut;
        private int _dragClick = -1;
        private Rectangle _cutAtDown;

        // After a change the person made (a release of the mouse, Undo) or Set.
        public event EventHandler Changed;

        public Rectangle Cut { get { return _cut; } }
        public List<Point> Clicks { get { return _clicks; } }
        public bool CanUndo { get { return _undo.Count > 0; } }
        public bool Pressed { get { return _pressed; } }

        public void Set(Rectangle cut, List<Point> clicks)
        {
            _cut = Rectangle.Intersect(cut, new Rectangle(Point.Empty, Picture));
            _clicks.Clear();
            if (clicks != null) _clicks.AddRange(clicks);
            Raise();
        }

        // What is marked now can be undone back to (a mode that begins).
        public void Remember() { _undo.Push(new KeyValuePair<Rectangle, List<Point>>(_cut, new List<Point>(_clicks))); }

        public void ForgetUndo() { _undo.Clear(); }

        // 3.3.3: a step of clicks that begins with clicks (the ones of before):
        // Desfazer takes them back one by one, the last first, like the ones
        // marked now (it could not: they came with Set, which keeps no undo).
        public void SeedUndoByClicks()
        {
            _undo.Clear();
            for (int k = 0; k < _clicks.Count; k++)
                _undo.Push(new KeyValuePair<Rectangle, List<Point>>(_cut, _clicks.GetRange(0, k)));
        }

        public void Undo()
        {
            if (_undo.Count == 0) return;
            var s = _undo.Pop();
            _cut = s.Key;
            _clicks.Clear();
            _clicks.AddRange(s.Value);
            Raise();
        }

        private void Raise() { if (Changed != null) Changed(this, EventArgs.Empty); }

        private double ScaleX { get { return View.Width / (double)Math.Max(1, Picture.Width); } }
        private double ScaleY { get { return View.Height / (double)Math.Max(1, Picture.Height); } }

        // A pixel of the picture on the view: its middle, so a mark drawn there
        // is on it and a click there comes back as that very pixel (drawn
        // smaller than itself, the view pixel it falls in). In whole numbers:
        // no rounding can move it to the pixel beside.
        public Point ToView(Point p)
        {
            return new Point(View.Left + Middle(p.X, View.Width, Picture.Width), View.Top + Middle(p.Y, View.Height, Picture.Height));
        }

        // Pixel p of `picture` pixels drawn over `view` pixels takes the view
        // pixels from ceil(p·view/picture) to ceil((p+1)·view/picture) − 1.
        private static int Middle(int p, int view, int picture)
        {
            long v = Math.Max(1, view), n = Math.Max(1, picture);
            long first = (p * v + n - 1) / n, last = ((p + 1) * v + n - 1) / n - 1;
            return (int)(last >= first ? (first + last) / 2 : p * v / n);
        }

        // A rectangle of the picture on the view, by its edges.
        public Rectangle ToView(Rectangle r)
        {
            int left = View.Left + (int)Math.Round(r.Left * ScaleX), top = View.Top + (int)Math.Round(r.Top * ScaleY);
            int right = View.Left + (int)Math.Round(r.Right * ScaleX), bottom = View.Top + (int)Math.Round(r.Bottom * ScaleY);
            return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
        }

        // The picture's pixel under a point of the view (in whole numbers, as
        // ToView; outside the picture, its nearest edge).
        public Point ToPicture(Point v)
        {
            return new Point(Under(v.X - View.Left, View.Width, Picture.Width), Under(v.Y - View.Top, View.Height, Picture.Height));
        }

        private static int Under(int offset, int view, int picture)
        {
            if (offset <= 0 || picture < 1) return 0;
            long p = offset * (long)picture / Math.Max(1, view);
            return (int)Math.Min(picture - 1, p);
        }

        private int HitClick(Point view)
        {
            for (int i = _clicks.Count - 1; i >= 0; i--)
            {
                var c = ToView(_clicks[i]);
                if (Math.Abs(c.X - view.X) <= HitRadius && Math.Abs(c.Y - view.Y) <= HitRadius) return i;
            }
            return -1;
        }

        // The left button went down at `at` (control pixels). False: not on the picture.
        public bool Down(Point at)
        {
            if (Picture.Width < 1 || Picture.Height < 1 || !View.Contains(at)) return false;
            _down = at;
            _pressed = true;
            _dragging = false;
            _dragClick = AllowClicks ? HitClick(at) : -1;
            var p = ToPicture(at);
            _moveCut = AllowCut && _dragClick < 0 && !_cut.IsEmpty && _cut.Contains(p) && !(AllowClicks && ClickInsideCut);
            _cutAtDown = _cut;
            return true;
        }

        // True when the marks moved (paint again).
        public bool Move(Point at)
        {
            if (!_pressed) return false;
            if (!_dragging && Math.Abs(at.X - _down.X) + Math.Abs(at.Y - _down.Y) < 5) return false;
            // A drag that marks nothing (clicks only, not from a point): it is
            // no click either when the button goes up.
            bool idle = _dragClick < 0 && !AllowCut;
            if (!_dragging)
            {
                _dragging = true;
                if (!idle) Remember();
            }
            if (idle) return false;
            var a = ToPicture(_down);
            var b = ToPicture(at);
            if (_dragClick >= 0)
            {
                var np = b;
                if (ClickInsideCut && !_cut.IsEmpty)
                    np = new Point(Math.Max(_cut.Left, Math.Min(_cut.Right - 1, np.X)), Math.Max(_cut.Top, Math.Min(_cut.Bottom - 1, np.Y)));
                _clicks[_dragClick] = np;
            }
            else if (_moveCut)
            {
                int dx = b.X - a.X, dy = b.Y - a.Y;
                int nx = Math.Max(0, Math.Min(Picture.Width - _cutAtDown.Width, _cutAtDown.X + dx));
                int ny = Math.Max(0, Math.Min(Picture.Height - _cutAtDown.Height, _cutAtDown.Y + dy));
                int mx = nx - _cut.X, my = ny - _cut.Y;
                _cut = new Rectangle(nx, ny, _cutAtDown.Width, _cutAtDown.Height);
                if (ClickInsideCut) for (int i = 0; i < _clicks.Count; i++) _clicks[i] = new Point(_clicks[i].X + mx, _clicks[i].Y + my);
            }
            else
            {
                _cut = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
                if (AllowClicks && ClickInsideCut)
                {
                    _clicks.Clear();
                    _clicks.Add(new Point(_cut.Left + _cut.Width / 2, _cut.Top + _cut.Height / 2));
                }
            }
            return true;
        }

        // The button went up. True when something was pressed (paint again).
        public bool Up(Point at)
        {
            if (!_pressed) return false;
            _pressed = false;
            if (!_dragging)
            {
                // A click, not a drag: marks a point.
                var p = ToPicture(at);
                if (AllowClicks && _dragClick < 0)
                {
                    if (ClickInsideCut)
                    {
                        if (!_cut.IsEmpty && _cut.Contains(p)) { Remember(); _clicks.Clear(); _clicks.Add(p); }
                    }
                    else if (_clicks.Count < MaxClicks) { Remember(); _clicks.Add(p); }
                }
            }
            _dragging = false;
            _dragClick = -1;
            Raise();
            return true;
        }

        // The marks over the picture: outside the cut darkened, the cut's
        // edge and size, and the points numbered in their order.
        public void Paint(Graphics g, Color accent, Color accentText, Func<int, int> px)
        {
            PaintCut(g, accent, px);
            PaintClicks(g, accent, accentText, px);
        }

        public void PaintCut(Graphics g, Color accent, Func<int, int> px)
        {
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (ShowCut && !_cut.IsEmpty)
            {
                var r = ToView(_cut);
                using (var dim = new Region(View))
                using (var shade = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                {
                    dim.Exclude(r);
                    g.FillRegion(shade, dim);
                }
                using (var pen = new Pen(accent, px(2))) g.DrawRectangle(pen, r);
                string size = Sized ? _cut.Width + " × " + _cut.Height : "";
                bool before = AllowCut && !Reference.IsEmpty;
                if (before) size = (_cut == Reference ? "recorte de antes" : "recorte novo") + (Sized ? " · " + size : "");
                if (size.Length > 0) Tag(g, size, r.Left, Math.Min(View.Bottom - 2, r.Bottom + 4));
                if (before && _cut != Reference)
                {
                    var o = ToView(Reference);
                    using (var dash = new Pen(Color.FromArgb(200, 255, 255, 255), px(2)) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(dash, o);
                    Tag(g, "o de antes", o.Left, Math.Min(View.Bottom - 2, o.Bottom + 4));
                }
            }
            g.SmoothingMode = smooth;
        }

        // A small dark tag with white text, its top-left at (x, y), kept in the view.
        private void Tag(Graphics g, string text, int x, int y)
        {
            using (var f = SizeFont())
            using (var bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
            {
                var sz = TextRenderer.MeasureText(text, f);
                var tr = new Rectangle(Math.Max(View.Left, Math.Min(View.Right - sz.Width - 6, x)), Math.Min(y, View.Bottom - sz.Height - 2), sz.Width + 6, sz.Height);
                g.FillRectangle(bg, tr);
                TextRenderer.DrawText(g, text, f, tr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        // At the window's scale (Draw.TextScale), as the app's own fonts: on a
        // monitor of another scale the circles follow the window, so must the text.
        internal static Font SizeFont() { return new Font("Segoe UI", 8.5f * Ui.Draw.TextScale); }
        internal static Font NumberFont() { return new Font("Segoe UI", 9.5f * Ui.Draw.TextScale, FontStyle.Bold); }

        public void PaintClicks(Graphics g, Color accent, Color accentText, Func<int, int> px)
        {
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = px(14);
            int a = FaintClicks ? 90 : 220, ra = FaintClicks ? 110 : 230;
            using (var fill = new SolidBrush(Color.FromArgb(a, accent)))
            using (var ring = new Pen(Color.FromArgb(ra, 255, 255, 255), px(2)))
            using (var font = NumberFont())
            using (var faintText = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
            using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (int i = 0; i < _clicks.Count; i++)
                {
                    var c = ToView(_clicks[i]);
                    var cr = new Rectangle(c.X - radius, c.Y - radius, radius * 2, radius * 2);
                    g.FillEllipse(fill, cr);
                    g.DrawEllipse(ring, cr);
                    // Dimmed, through GDI+ (the GDI text of TextRenderer has no transparency).
                    if (FaintClicks) g.DrawString((i + 1).ToString(), font, faintText, cr, middle);
                    else TextRenderer.DrawText(g, (i + 1).ToString(), font, cr, accentText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            g.SmoothingMode = smooth;
        }
    }
}
