using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the game's picture with the places a macro clicks on it: the step
    // chosen large, the ones of the stretch on show numbered, the others as
    // specks. Without a picture, squares the shape of the window.
    internal sealed class StepPhoto : ThemedControl
    {
        private StepScene _scene;
        private Bitmap _photo;            // the owner's: never disposed here
        private string _missing = "";
        private int _at = -1, _from, _to, _over = -1;
        private bool _plain;
        private Bitmap _back;             // the picture and the specks, made once
        private bool _stale = true;

        internal event Action<int> Picked;
        internal ToolTip Tips;

        internal StepPhoto()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
        }

        // Only the places, small and without numbers, and nothing to choose
        // (a side of the Controle with two macros).
        internal bool Plain { get { return _plain; } set { if (_plain == value) return; _plain = value; _stale = true; Invalidate(); } }
        internal bool SaysAlways;         // what it says is there with a picture too (the Biblioteca)
        private string _sign = "";
        // An icon in the middle, for what has no steps to show (an auto-clicker).
        internal string Sign { get { return _sign; } set { _sign = value ?? ""; Invalidate(); } }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // `missing`: what the frame says without a picture.
        internal void Show(StepScene scene, Bitmap photo, string missing)
        {
            _scene = scene;
            _photo = photo;
            _missing = missing ?? "";
            _over = -1;
            _stale = true;
            Invalidate();
        }

        internal void Select(int at, int from, int to)
        {
            if (_at == at && _from == from && _to == to) return;
            _at = at;
            _from = from;
            _to = to;
            Invalidate();
        }

        public override void ApplyTheme(Theme t) { _stale = true; base.ApplyTheme(t); }
        protected override void OnResize(EventArgs e) { _stale = true; base.OnResize(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _back != null) { _back.Dispose(); _back = null; }
            base.Dispose(disposing);
        }

        // The game's area inside the frame, whole and in its own shape.
        private RectangleF Area()
        {
            float aspect = _photo != null ? _photo.Width / (float)Math.Max(1, _photo.Height) : _scene == null ? 16f / 9f : _scene.Aspect;
            float w = Width, h = Height;
            if (w / Math.Max(1, h) > aspect) w = h * aspect; else h = w / aspect;
            // As good as the whole frame: no hair lines at its sides.
            if (Width - w < S(6) && Height - h < S(6)) { w = Width; h = Height; }
            return new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
        }

        private PointF At(PointF fraction)
        {
            var a = Area();
            return new PointF(a.X + fraction.X * a.Width, a.Y + fraction.Y * a.Height);
        }

        private int RadiusOf(int i) { return i == _at ? S(16) : S(i >= 99 ? 12 : 10); }

        // The dot under the pointer: the chosen one is on top of the others.
        private int HitAt(Point p)
        {
            if (_scene == null || _plain) return -1;
            Func<int, bool> on = delegate(int i)
            {
                if (!_scene.HasPlace(i)) return false;
                var c = At(_scene.PlaceOf(i));
                float r = RadiusOf(i) + S(2), dx = p.X - c.X, dy = p.Y - c.Y;
                return dx * dx + dy * dy <= r * r;
            };
            if (on(_at)) return _at;
            for (int i = Math.Min(_to, _scene.Count) - 1; i >= _from; i--) if (i != _at && on(i)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != _over)
            {
                _over = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                if (Tips != null) Tips.SetToolTip(this, h < 0 ? "" : "Passo " + (h + 1) + ": " + _scene.Name(h));
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _over = -1; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = e.Button == MouseButtons.Left ? HitAt(e.Location) : -1;
            if (h >= 0 && Picked != null) Picked(h);
            base.OnMouseDown(e);
        }

        private void MakeBack()
        {
            if (_back != null) _back.Dispose();
            _back = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _stale = false;
            using (var g = Graphics.FromImage(_back))
            {
                g.Clear(_photo != null ? Color.FromArgb(11, 15, 17) : Color.FromArgb(18, 24, 27));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var area = Area();
                if (_photo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    using (var whole = new System.Drawing.Imaging.ImageAttributes())
                    {
                        whole.SetWrapMode(WrapMode.TileFlipXY);   // no pale edge
                        g.DrawImage(_photo, Rectangle.Round(area), 0, 0, _photo.Width, _photo.Height, GraphicsUnit.Pixel, whole);
                    }
                    // Darker, so that the dots come before the game.
                    using (var dim = new SolidBrush(Color.FromArgb(72, 0, 0, 0))) g.FillRectangle(dim, area);
                }
                else
                {
                    ReactionPhoto.PaintSquares(g, new Rectangle(0, 0, Width, Height), S(32));
                    if (area.Width < Width - 1 || area.Height < Height - 1)
                        using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255))) g.DrawRectangle(pen, area.X, area.Y, area.Width - 1, area.Height - 1);
                }
                if (_scene == null || (!_plain && _scene.Count <= StepBars.Shown)) return;
                // A macro of thousands of steps would paint the picture white.
                int n = _scene.Count, veil = n <= 200 ? 102 : Math.Max(26, 102 * 200 / n);
                float r = S(3);
                if (_plain) return;
                using (var b = new SolidBrush(Color.FromArgb(veil, 255, 255, 255)))
                    for (int i = 0; i < n; i++)
                    {
                        if (!_scene.HasPlace(i)) continue;
                        var c = At(_scene.PlaceOf(i));
                        g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
                    }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (Width < 4 || Height < 4) return;
            if (_stale || _back == null || _back.Width != Width || _back.Height != Height) MakeBack();
            var box = new Rectangle(0, 0, Width, Height);
            int round = S(10);
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var brush = new TextureBrush(_back, WrapMode.Clamp))
            using (var path = Draw.Rounded(box, round)) g.FillPath(brush, path);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            if (_photo == null) Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), round, Color.FromArgb(52, 67, 74), 1f);
            if (_scene != null)
            {
                if (_plain) PaintPlain(g);
                else PaintSteps(g);
            }
            if (_sign.Length > 0) Icons.Paint(g, _sign, new Rectangle((Width - S(40)) / 2, (Height - S(40)) / 2, S(40), S(40)), T.IsDark ? T.AccentInk : Color.FromArgb(213, 221, 219));
            if ((_photo == null || SaysAlways) && _missing.Length > 0)
            {
                int w = Draw.MeasureText(_missing, Fonts.Small, 0f).Width + S(16);
                var tag = new Rectangle(S(6), Height - S(26), Math.Min(w, Width - S(12)), S(20));
                Draw.FillRounded(g, tag, S(5), Color.FromArgb(200, 11, 16, 18));
                Draw.Text(g, _missing, Fonts.Small, Color.FromArgb(213, 221, 219), new Rectangle(tag.X + S(8), tag.Y, tag.Width - S(12), tag.Height), ContentAlignment.MiddleLeft);
            }
        }

        private void PaintPlain(Graphics g)
        {
            // Past a few dozen, rings on rings: smaller, without them.
            bool rings = _scene.Count <= 60;
            float r = S(rings ? 5 : 3);
            using (var b = new SolidBrush(rings ? Color.FromArgb(230, 16, 24, 28) : Color.FromArgb(120, 255, 255, 255)))
            using (var pen = new Pen(Color.White, Math.Max(1f, 1.5f * DeviceDpi / 96f)))
                for (int i = 0; i < _scene.Count; i++)
                {
                    if (!_scene.HasPlace(i)) continue;
                    var c = At(_scene.PlaceOf(i));
                    g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
                    if (rings) g.DrawEllipse(pen, c.X - r, c.Y - r, r * 2, r * 2);
                }
        }

        private void PaintSteps(Graphics g)
        {
            if (_at < 0 || _at >= _scene.Count) return;
            float u = DeviceDpi / 96f;
            bool placed = _scene.HasPlace(_at);
            int before = _scene.NextPlace(_at, -1), after = _scene.NextPlace(_at, 1);
            if (placed)
                using (var pen = new Pen(Color.FromArgb(153, 255, 255, 255), 1.6f * u) { DashPattern = new[] { 1.9f, 3.1f } })
                {
                    var c = At(_scene.PlaceOf(_at));
                    if (before >= 0) g.DrawLine(pen, At(_scene.PlaceOf(before)), c);
                    if (after >= 0) g.DrawLine(pen, c, At(_scene.PlaceOf(after)));
                }
            for (int i = _from; i < _to && i < _scene.Count; i++)
                if (i != _at && _scene.HasPlace(i)) PaintDot(g, i, !placed || i == before || i == after ? 1f : i == _over ? 1f : 0.6f);
            if (!placed) { PaintKey(g); return; }
            if (_scene.Drags(_at)) PaintDrag(g, At(_scene.PlaceOf(_at)), At(_scene.DropOf(_at)), u);
            PaintDot(g, _at, 1f);
        }

        private void PaintDot(Graphics g, int i, float seen)
        {
            float u = DeviceDpi / 96f, r = RadiusOf(i);
            bool on = i == _at;
            var c = At(_scene.PlaceOf(i));
            var sort = _scene.SortOf(i);
            Func<Color, Color> through = delegate(Color x) { return Color.FromArgb((int)(x.A * seen), x); };
            var dot = new RectangleF(c.X - r, c.Y - r, r * 2, r * 2);
            var fill = on ? StepTone.Fill(T, sort) : i == _over ? Color.FromArgb(240, 52, 69, 74) : Color.FromArgb(230, 16, 24, 28);
            if (on && _scene.Holds(i))
                using (var halo = new SolidBrush(Color.FromArgb(68, 255, 255, 255))) g.FillEllipse(halo, RectangleF.Inflate(dot, 8 * u, 8 * u));
            using (var b = new SolidBrush(through(fill)))
            using (var pen = new Pen(through(Color.White), (on ? 2.5f : 1.5f) * u))
            {
                // One that looks for a picture is square: it may click elsewhere.
                if (sort == StepSort.Look)
                    using (var path = Draw.Rounded(Rectangle.Round(dot), S(6))) { g.FillPath(b, path); g.DrawPath(pen, path); }
                else { g.FillEllipse(b, dot); g.DrawEllipse(pen, dot); }
            }
            Draw.Text(g, (i + 1).ToString(), on ? Fonts.Caption : Fonts.SmallBold, through(on ? StepTone.On(T, sort) : Color.White),
                      Rectangle.Round(new RectangleF(c.X - r - S(4), c.Y - r, r * 2 + S(8), r * 2)), ContentAlignment.MiddleCenter);
        }

        private static void PaintDrag(Graphics g, PointF a, PointF b, float u)
        {
            double way = Math.Atan2(b.Y - a.Y, b.X - a.X);
            Func<double, PointF> wing = delegate(double turn) { return new PointF(b.X - (float)(13 * u * Math.Cos(way + turn)), b.Y - (float)(13 * u * Math.Sin(way + turn))); };
            using (var pen = new Pen(Color.White, 3 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(pen, a, b);
                g.DrawLines(pen, new[] { wing(0.5), b, wing(-0.5) });
            }
        }

        // A key has no place on the picture: it shows as a key, in the middle.
        private void PaintKey(Graphics g)
        {
            var s = _scene.Steps[_at];
            if (s == null) return;
            string name = KeyLook.NameOf(s), under = s.KindValue == StepKind.Up ? "solta" : s.KindValue == StepKind.Tap ? "" : "segura";
            int w = Math.Max(S(46), Draw.MeasureText(name, Fonts.Page, 0f).Width + S(26)), h = S(under.Length > 0 ? 60 : 44);
            if (under.Length > 0) w = Math.Max(w, Draw.MeasureText(under, Fonts.SmallBold, 0f).Width + S(22));
            var r = new Rectangle((Width - w) / 2, Height - Math.Min(S(52), Height / 5) - h, w, h);
            Draw.FillRounded(g, new Rectangle(r.X - S(1), r.Y + S(5), r.Width + S(2), r.Height + S(1)), S(10), Color.FromArgb(190, 20, 12, 44));
            Draw.FillRounded(g, r, S(9), StepTone.Fill(T, StepSort.Key));
            Draw.StrokeRounded(g, r, S(9), Color.White, 2f * DeviceDpi / 96f);
            if (under.Length == 0) { Draw.Text(g, name, Fonts.Page, Color.White, r, ContentAlignment.MiddleCenter); return; }
            Draw.Text(g, name, Fonts.Page, Color.White, new Rectangle(r.X, r.Y + S(6), r.Width, S(28)), ContentAlignment.MiddleCenter);
            Draw.Text(g, under, Fonts.SmallBold, Color.White, new Rectangle(r.X, r.Y + S(35), r.Width, S(17)), ContentAlignment.MiddleCenter);
        }
    }

    // 3.6: a macro's steps one after the other, each as wide as the time it
    // takes; a long macro shows a stretch, and a ruler under it the whole of
    // it. The keyboard walks it: ← →, Home, End, Page Up and Page Down.
    internal sealed class StepBars : ThemedControl, ICutCheck, IRefit
    {
        internal const int Shown = 14;
        private StepScene _scene;
        private int _at, _over = -1;
        private bool _ruling;
        private RectangleF[] _boxes = new RectangleF[0];
        private RectangleF _rest;        // the wait at the end of the lap (empty: too short to show)
        private int _from, _to;

        internal event Action<int> Picked;
        internal ToolTip Tips;

        internal StepBars()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Slider;
        }

        internal int From { get { return _from; } }
        internal int To { get { return _to; } }
        internal bool Long { get { return _scene != null && _scene.Count > Shown; } }
        internal bool RestShown { get { return !_rest.IsEmpty; } }
        // Where a step's bar is (empty: not in the stretch on show).
        internal Rectangle BoxOf(int i) { return i < _from || i >= _to ? Rectangle.Empty : Rectangle.Round(_boxes[i - _from]); }
        internal string StartWords { get { return _scene == null || _scene.Count == 0 ? "" : StepScene.Time(_scene.Starts[_from]); } }
        internal string EndWords
        {
            get
            {
                if (_scene == null || _scene.Count == 0) return "";
                double speed = _scene.Of.Speed;
                return StepScene.Time(_scene.EndOf(_to - 1)) + (Long ? " de " + StepScene.Time(_scene.Total) : "") +
                       (Math.Abs(speed - 1) < 0.01 ? "" : ", em " + speed.ToString("0.#").Replace('.', ',') + "x");
            }
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private int RulerTop { get { return S(34 + 6); } }
        private int WordsTop { get { return S(34 + 6) + (Long ? S(12 + 6) : 0); } }
        internal int HeightNow { get { return WordsTop + S(17); } }

        internal void Show(StepScene scene, int at)
        {
            _scene = scene;
            _over = -1;
            Select(at);
        }

        internal void Select(int at)
        {
            int n = _scene == null ? 0 : _scene.Count;
            _at = Math.Max(0, Math.Min(n - 1, at));
            _from = n > Shown ? Math.Min(n - Shown, _at / Shown * Shown) : 0;
            _to = Math.Min(n, _from + Shown);
            Lay();
            AccessibleName = n == 0 ? "Linha do tempo vazia" : "Linha do tempo: " + _scene.Name(_at) + ", " + _scene.Line(_at);
            if (IsHandleCreated && Focused) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        // Each bar in proportion to its time, none under what a number asks.
        private void Lay()
        {
            _rest = RectangleF.Empty;
            int n = _to - _from;
            if (_scene == null || n <= 0 || Width <= 0) { _boxes = new RectangleF[0]; return; }
            float gap = S(3), room = Width;
            var took = new double[n];
            for (int i = 0; i < n; i++) took[i] = Math.Max(1, _scene.Took(_from + i));
            if (_to == _scene.Count && _scene.Waits[_to - 1] > 800)
            {
                // Two fifths of a second stay with the step, as after any other.
                took[n - 1] = Math.Max(1, took[n - 1] - (_scene.Waits[_to - 1] - 400));
                _rest = new RectangleF(Width - S(58), 0, S(58), S(34));
                room -= S(58) + gap;
            }
            room = Math.Max(n, room - gap * (n - 1));
            double least = Math.Min(S(26), room / n);
            var w = new double[n];
            double left = room, time = 0;
            foreach (var x in took) time += x;
            for (bool again = true; again; )
            {
                again = false;
                double before = left, all = time;
                for (int i = 0; i < n; i++)
                    if (w[i] == 0 && took[i] / all * before < least)
                    {
                        w[i] = least;
                        left -= least;
                        time -= took[i];
                        again = true;
                    }
            }
            _boxes = new RectangleF[n];
            float at = 0;
            for (int i = 0; i < n; i++)
            {
                if (w[i] == 0) w[i] = time <= 0 ? least : took[i] / time * left;
                _boxes[i] = new RectangleF(at, 0, (float)w[i], S(34));
                at += (float)w[i] + gap;
            }
        }

        private int HitAt(Point p)
        {
            for (int i = 0; i < _boxes.Length; i++) if (_boxes[i].Contains(p.X, p.Y)) return _from + i;
            return -1;
        }
        private bool OnRuler(Point p) { return Long && p.Y >= RulerTop - S(3) && p.Y < RulerTop + S(15); }

        private void Pick(int i)
        {
            if (_scene != null && i >= 0 && i < _scene.Count && i != _at && Picked != null) Picked(i);
        }

        private void PickOnRuler(int x)
        {
            Pick(_scene.StepAt((long)(Math.Max(0, Math.Min(1, x / (double)Math.Max(1, Width))) * _scene.Total)));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_ruling) PickOnRuler(e.X);
            bool rest = _rest.Contains(e.X, e.Y);
            int h = OnRuler(e.Location) ? -2 : rest ? -3 : HitAt(e.Location);
            if (h != _over)
            {
                _over = h;
                Cursor = h >= 0 || h == -2 ? Cursors.Hand : Cursors.Default;
                if (Tips != null)
                    Tips.SetToolTip(this, h >= 0 ? "Passo " + (h + 1) + ": " + _scene.Name(h) : h == -2 ? "O macro inteiro. Clique para ir a outro trecho"
                                        : h == -3 ? "Espera no fim da volta, antes de começar outra" : "");
                Invalidate();
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _over = -1; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _scene != null)
            {
                Focus();
                if (OnRuler(e.Location)) { _ruling = true; PickOnRuler(e.X); }
                else Pick(HitAt(e.Location));
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _ruling = false; base.OnMouseUp(e); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = _scene == null ? 0 : _scene.Count, to = -1;
            if (n > 0)
                switch (e.KeyCode)
                {
                    case Keys.Left: to = Math.Max(0, _at - 1); break;
                    case Keys.Right: to = Math.Min(n - 1, _at + 1); break;
                    case Keys.Home: to = 0; break;
                    case Keys.End: to = n - 1; break;
                    case Keys.PageUp: to = Math.Max(0, _at - Shown); break;
                    case Keys.PageDown: to = Math.Min(n - 1, _at + Shown); break;
                }
            if (to >= 0) { Pick(to); e.Handled = true; }
            base.OnKeyDown(e);
        }

        public string CutReport()
        {
            return Width > 0 && Height > 0 && Height < HeightNow - 1 ? "a linha do tempo precisa de " + HeightNow + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (_scene == null || _scene.Count == 0) return;
            for (int i = 0; i < _boxes.Length; i++) PaintBar(g, _from + i, _boxes[i]);
            if (!_rest.IsEmpty)
            {
                var r = Rectangle.Round(_rest);
                PaintHatch(g, r, S(7), S(5), Theme.Blend(T.Surface, T.Text, 0.055), Theme.Blend(T.Surface, T.Text, 0.015));
                Draw.Text(g, StepScene.Time(_scene.Waits[_scene.Count - 1]), Fonts.Small, T.TextSecondary, r, ContentAlignment.MiddleCenter);
            }
            if (Long) PaintRuler(g);
            PaintWords(g);
        }

        private void PaintBar(Graphics g, int i, RectangleF at)
        {
            var sort = _scene.SortOf(i);
            bool on = i == _at;
            var r = Rectangle.Round(at);
            var fill = on ? StepTone.Fill(T, sort) : StepTone.Rest(T, sort);
            if (i == _over && !on) fill = Theme.Blend(fill, T.Text, 0.10);
            var ink = on ? StepTone.On(T, sort) : StepTone.Ink(T, sort);
            Draw.FillRounded(g, r, S(7), fill);
            if (on && ShowsFocus) Draw.StrokeRounded(g, new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), S(7), T.Text, 1.5f);
            string words = (i + 1).ToString();
            if (sort == StepSort.Key)
            {
                // The key itself, when its name fits the bar.
                string key = KeyLook.NameOf(_scene.Steps[i]);
                int w = Math.Max(S(18), Draw.MeasureText(key, Fonts.SmallBold, 0f).Width + S(8));
                if (key.Length > 0 && w <= r.Width - S(4))
                {
                    var cap = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - S(20)) / 2, w, S(19));
                    Draw.StrokeRounded(g, cap, S(4), on ? Color.White : Theme.Blend(fill, ink, 0.55), 1f);
                    Draw.Text(g, key, Fonts.SmallBold, ink, cap, ContentAlignment.MiddleCenter);
                    return;
                }
            }
            Draw.Text(g, words, Fonts.SmallBold, ink, new Rectangle(r.X - S(3), r.Y, r.Width + S(6), r.Height), ContentAlignment.MiddleCenter);
        }

        // Slanted stripes: nothing happens here but time.
        internal static void PaintHatch(Graphics g, Rectangle r, int radius, int step, Color a, Color b)
        {
            var state = g.Save();
            using (var path = Draw.Rounded(r, radius))
            {
                using (var under = new SolidBrush(b)) g.FillPath(under, path);
                g.SetClip(path, CombineMode.Intersect);
                using (var pen = new Pen(a, step))
                    for (int x = r.X - r.Height; x < r.Right + r.Height; x += (int)Math.Max(4, step * 2.83f)) g.DrawLine(pen, x, r.Bottom + step, x + r.Height + step * 2, r.Top - step);
            }
            g.Restore(state);
        }

        private void PaintRuler(Graphics g)
        {
            var r = new Rectangle(0, RulerTop, Width - 1, S(12));
            Draw.FillRounded(g, r, S(6), T.Input);
            double all = Math.Max(1, _scene.Total);
            using (var pen = new Pen(Color.FromArgb(140, T.Accent), Math.Max(1f, 1.5f * DeviceDpi / 96f)))
            {
                float last = -9;
                for (int i = 0; i < _scene.Count; i++)
                {
                    float x = (float)(_scene.Starts[i] / all * Width);
                    if (x - last < 1.6f) continue;   // steps closer than a line are one line
                    g.DrawLine(pen, x, r.Top + S(3), x, r.Top + S(9));
                    last = x;
                }
            }
            float x0 = (float)(_scene.Starts[_from] / all * Width), w = Math.Max(S(14), (float)((_scene.EndOf(_to - 1) - _scene.Starts[_from]) / all * Width));
            var window = Rectangle.Round(new RectangleF(Math.Min(x0, Width - w - 1), r.Top, w, r.Height - 1));
            Draw.FillRounded(g, window, S(6), Color.FromArgb(68, T.Accent));
            Draw.StrokeRounded(g, window, S(6), T.Accent, 1.5f);
        }

        private void PaintWords(Graphics g)
        {
            var row = new Rectangle(0, WordsTop, Width, S(17));
            Draw.Text(g, StartWords, Fonts.Small, T.Muted, row, ContentAlignment.MiddleLeft);
            Draw.Text(g, EndWords, Fonts.Small, T.Muted, row, ContentAlignment.MiddleRight);
            // What the colours are, only when there is more than one.
            var names = new List<string>();
            var tones = new List<int>();
            bool[] has = new bool[3];
            for (int i = 0; i < _scene.Count; i++) has[(int)_scene.SortOf(i)] = true;
            if (has[0]) { names.Add(_scene.Touch ? "toque" : "clique"); tones.Add(0); }
            if (has[1]) { names.Add("tecla"); tones.Add(1); }
            if (has[2]) { names.Add("imagem"); tones.Add(2); }
            if (!_rest.IsEmpty) { names.Add("espera"); tones.Add(3); }
            if (names.Count < 2) return;
            int total = -S(14);
            foreach (var n in names) total += S(9) + S(6) + Draw.MeasureText(n, Fonts.Small, 0f).Width + S(14);
            int start = Draw.MeasureText(StartWords, Fonts.Small, 0f).Width + S(10), end = Width - Draw.MeasureText(EndWords, Fonts.Small, 0f).Width - S(10);
            if (end - start < total) return;
            int x = Math.Max(start, Math.Min(end - total, (Width - total) / 2));
            for (int i = 0; i < names.Count; i++)
            {
                var mark = new Rectangle(x, row.Y + (row.Height - S(9)) / 2, S(9), S(9));
                if (tones[i] == 3) PaintHatch(g, mark, S(2), S(2), T.Muted, T.Surface);
                else if (tones[i] == 0) using (var b = new SolidBrush(StepTone.Ink(T, StepSort.Click))) g.FillEllipse(b, mark);
                else Draw.FillRounded(g, mark, S(2), StepTone.Ink(T, (StepSort)tones[i]));
                x += S(15);
                int w = Draw.MeasureText(names[i], Fonts.Small, 0f).Width;
                Draw.Text(g, names[i], Fonts.Small, T.Muted, new Rectangle(x, row.Y, w + S(3), row.Height), ContentAlignment.MiddleLeft);
                x += w + S(14);
            }
        }
    }

    // 3.6: the step chosen, in words, with the way to the ones beside it
    // (past the last one, the first: a lap).
    internal sealed class StepCard : ThemedControl, ICutCheck
    {
        internal readonly IconButton Before = new IconButton { Icon = Icons.Left, Role = ButtonRole.Ghost, CornerRadius = 7, AccessibleName = "Passo anterior" };
        internal readonly IconButton After = new IconButton { Icon = Icons.Right, Role = ButtonRole.Ghost, CornerRadius = 7, AccessibleName = "Próximo passo" };
        private StepScene _scene;
        private int _at;

        internal StepCard()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            Before.EveryClickCounts = After.EveryClickCounts = true;
            Controls.Add(Before);
            Controls.Add(After);
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        internal int LeastHeight { get { return S(52); } }

        internal void Show(StepScene scene, int at)
        {
            _scene = scene;
            _at = at;
            bool any = scene != null && scene.Count > 0;
            Before.Enabled = After.Enabled = any && scene.Count > 1;
            AccessibleName = any ? scene.Name(at) + ". " + scene.Line(at) : "";
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int d = S(28), y = (Height - d) / 2;
            Before.Bounds = new Rectangle(S(10), y, d, d);
            After.Bounds = new Rectangle(Width - S(10) - d, y, d, d);
        }

        private string Number { get { return (_at + 1).ToString(); } }
        private int NumberWidth { get { return Math.Max(S(22), Draw.MeasureText(Number, Fonts.SmallBold, 0f).Width + S(12)); } }
        private int WordsLeft { get { return Before.Right + S(10) + NumberWidth + S(12); } }

        public string CutReport()
        {
            if (_scene == null || _scene.Count == 0 || Width <= 0) return null;
            int room = After.Left - S(10) - WordsLeft;
            foreach (var x in new[] { _scene.Name(_at), _scene.Line(_at) })
            {
                int need = Draw.MeasureText(x, x == _scene.Name(_at) ? Fonts.Caption : Fonts.Small, 0f).Width;
                if (need > room) return "\"" + x + "\" precisa de " + need + " px, tem " + room;
            }
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, S(10), T.Input);
            Draw.StrokeRounded(g, box, S(10), T.Border, 1f);
            if (_scene == null || _scene.Count == 0) return;
            var sort = _scene.SortOf(_at);
            var pill = new Rectangle(Before.Right + S(10), (Height - S(22)) / 2, NumberWidth, S(22));
            Draw.FillRounded(g, pill, S(11), StepTone.Fill(T, sort));
            Draw.Text(g, Number, Fonts.SmallBold, StepTone.On(T, sort), pill, ContentAlignment.MiddleCenter);
            int x = WordsLeft, room = Math.Max(S(20), After.Left - S(10) - x), y = (Height - S(37)) / 2;
            Draw.Text(g, _scene.Name(_at), Fonts.Caption, T.Text, new Rectangle(x, y, room, S(20)), ContentAlignment.MiddleLeft);
            Draw.Text(g, _scene.Line(_at), Fonts.Small, T.Muted, new Rectangle(x, y + S(20), room, S(17)), ContentAlignment.MiddleLeft);
        }
    }
}
