using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.4: what the keyboard and the mouse are doing, drawn on the screen.
    //
    // The whole ABNT2 keyboard (the function row, the block above the arrows,
    // the numeric keypad) and a mouse beside it. A key down is white; let go,
    // it fades back in 200 ms, so a 50 ms tap still shows. Above the keyboard,
    // one chip per key held: "W 3,2 s" while recording, "W 7,4 de 10,0 s"
    // while a macro holds it, "W solta · faltam 2,6 s" while a pause let it
    // go. 3.5.20: a key let go keeps a green border for a moment, which then
    // fades and thins away (a key pressed again before that stays marked);
    // up to 3.5.19 every key a running macro used was green the whole run.
    //
    // Drawn with crisp edges only: over the game the picture sits on a colour
    // key (see KeysOverlay), and an edge smoothed onto that colour would leave
    // a pink fringe.
    internal sealed class KeysArt
    {
        // One key of the drawing, in key units (1 = a letter key). Scan is the
        // key's scan code, with 0x100 for the extended ones (as the keyboard
        // hook reports it); the Pause key is known by its key code instead.
        internal struct Cap
        {
            public int Scan;
            public string Label;
            public float X, Y, W, H;
        }

        internal static readonly Cap[] Caps = BuildCaps();
        internal const float Width = 22.5f, Height = 6.3f;          // the keyboard, in key units
        internal const float MouseW = 2.7f, MouseH = 4.4f, Gap = 0.55f;
        internal static readonly int PauseCap = IndexOfScan(0x45);    // Pause (known by its key code)
        internal static readonly int EnterCap = IndexOfScan(0x1C);

        private static Cap[] BuildCaps()
        {
            var list = new List<Cap>();
            Action<float, object[]> row = delegate(float y, object[] items)
            {
                float x = 0;
                foreach (var it in items)
                {
                    if (it is float) { x += (float)it; continue; }
                    var k = (object[])it;
                    float w = k.Length > 2 ? (float)k[2] : 1f, h = k.Length > 3 ? (float)k[3] : 1f;
                    list.Add(new Cap { Scan = (int)k[0], Label = (string)k[1], X = x, Y = y, W = w, H = h });
                    x += w;
                }
            };
            Func<int, string, object[]> k1 = delegate(int scan, string label) { return new object[] { scan, label }; };
            Func<int, string, float, object[]> kw = delegate(int scan, string label, float w) { return new object[] { scan, label, w }; };

            row(0f, new object[] { k1(0x01, "Esc"), 1f, k1(0x3B, "F1"), k1(0x3C, "F2"), k1(0x3D, "F3"), k1(0x3E, "F4"), 0.5f,
                k1(0x3F, "F5"), k1(0x40, "F6"), k1(0x41, "F7"), k1(0x42, "F8"), 0.5f,
                k1(0x43, "F9"), k1(0x44, "F10"), k1(0x57, "F11"), k1(0x58, "F12"), 0.25f,
                k1(0x137, "PrtSc"), k1(0x46, "ScrLk"), k1(0x45, "Pause") });
            row(1.3f, new object[] { k1(0x29, "'"), k1(0x02, "1"), k1(0x03, "2"), k1(0x04, "3"), k1(0x05, "4"), k1(0x06, "5"),
                k1(0x07, "6"), k1(0x08, "7"), k1(0x09, "8"), k1(0x0A, "9"), k1(0x0B, "0"), k1(0x0C, "-"), k1(0x0D, "="),
                kw(0x0E, "⌫", 2f), 0.25f, k1(0x152, "Ins"), k1(0x147, "Home"), k1(0x149, "PgUp"), 0.25f,
                k1(0x145, "Num"), k1(0x135, "/"), k1(0x37, "*"), k1(0x4A, "-") });
            row(2.3f, new object[] { kw(0x0F, "Tab", 1.5f), k1(0x10, "Q"), k1(0x11, "W"), k1(0x12, "E"), k1(0x13, "R"), k1(0x14, "T"),
                k1(0x15, "Y"), k1(0x16, "U"), k1(0x17, "I"), k1(0x18, "O"), k1(0x19, "P"), k1(0x1A, "´"), k1(0x1B, "["), 1.5f, 0.25f,
                k1(0x153, "Del"), k1(0x14F, "End"), k1(0x151, "PgDn"), 0.25f,
                k1(0x47, "7"), k1(0x48, "8"), k1(0x49, "9"), k1(0x4E, "+") });
            row(3.3f, new object[] { kw(0x3A, "Caps", 1.75f), k1(0x1E, "A"), k1(0x1F, "S"), k1(0x20, "D"), k1(0x21, "F"), k1(0x22, "G"),
                k1(0x23, "H"), k1(0x24, "J"), k1(0x25, "K"), k1(0x26, "L"), k1(0x27, "Ç"), k1(0x28, "~"), k1(0x2B, "]"), 1.25f, 3.5f,
                k1(0x4B, "4"), k1(0x4C, "5"), k1(0x4D, "6"), k1(0x7E, ".") });
            row(4.3f, new object[] { kw(0x2A, "Shift", 1.25f), k1(0x56, "\\"), k1(0x2C, "Z"), k1(0x2D, "X"), k1(0x2E, "C"), k1(0x2F, "V"),
                k1(0x30, "B"), k1(0x31, "N"), k1(0x32, "M"), k1(0x33, ","), k1(0x34, "."), k1(0x35, ";"), k1(0x73, "/"),
                kw(0x36, "Shift", 1.75f), 1.25f, k1(0x148, "↑"), 1.25f,
                k1(0x4F, "1"), k1(0x50, "2"), k1(0x51, "3"), new object[] { 0x11C, "Ent", 1f, 2f } });
            row(5.3f, new object[] { kw(0x1D, "Ctrl", 1.25f), kw(0x15B, "Win", 1.25f), kw(0x38, "Alt", 1.25f), kw(0x39, "", 6.25f),
                kw(0x138, "AltGr", 1.25f), kw(0x15C, "Win", 1.25f), kw(0x15D, "Menu", 1.25f), kw(0x11D, "Ctrl", 1.25f), 0.25f,
                k1(0x14B, "←"), k1(0x150, "↓"), k1(0x14D, "→"), 0.25f, kw(0x52, "0", 2f), k1(0x53, ",") });
            // The tall Enter of ABNT2, over two rows (drawn as its own shape).
            list.Add(new Cap { Scan = 0x1C, Label = "Enter", X = 13.5f, Y = 2.3f, W = 1.5f, H = 2f });
            return list.ToArray();
        }

        private static int IndexOfScan(int scan)
        {
            for (int i = 0; i < Caps.Length; i++) if (Caps[i].Scan == scan) return i;
            return -1;
        }

        // The key of the drawing a key press lands on, or -1.
        internal static int CapOf(int vk, int scan)
        {
            if (vk == KeyNames.VK_PAUSE || vk == 0x03 /* VK_CANCEL: Ctrl+Pause */) return PauseCap;
            if (scan == 0x54) scan = 0x137;                // Alt+Print Screen
            if (scan == 0x136) scan = 0x36;                // a right Shift some keyboards mark as extended
            if (scan == 0x45 && vk == KeyNames.VK_NUMLOCK) scan = 0x145;
            if (scan == 0 && vk != 0) scan = KeyNames.ScanOf(vk);
            if (scan == 0) return -1;
            for (int i = 0; i < Caps.Length; i++)
                if (Caps[i].Scan == scan && i != PauseCap) return i;
            return -1;
        }

        // ---- state ----

        private class Held
        {
            public int Id, Cap, Producer;
            public string Label;
            public long PressedAt, Before;   // this press, and what earlier presses (before a pause) held
            public int PlannedMs;
            public bool Off;                 // let go for a pause
        }

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly bool[] _down = new bool[Caps.Length];
        private readonly long[] _upAt = new long[Caps.Length];
        private readonly List<Held> _held = new List<Held>();
        private readonly HashSet<int> _leftProducers = new HashSet<int>(), _rightProducers = new HashSet<int>();
        private bool _left, _right;
        private long _leftUp = long.MinValue / 2, _rightUp = long.MinValue / 2;
        internal const int FadeMs = 200, TapMs = 200;
        // 3.5.20: the green border after a release: whole for TrailHoldMs, then
        // fading back to the plain border (and thinning) over TrailOutMs.
        internal const int TrailHoldMs = 450, TrailOutMs = 400, TrailMs = TrailHoldMs + TrailOutMs;

        // The size setting (1 = 100%), and the screen's DPI over 96.
        public float Size = 1f;
        public float Dpi = 1f;
        private float Scale { get { return Size * Dpi; } }
        // Recording: chips say how long the key has been held. Playing: how
        // long of how long.
        public bool Recording;

        public KeysArt()
        {
            for (int i = 0; i < _upAt.Length; i++) _upAt[i] = long.MinValue / 2;
        }

        // For the tests: the clock (null: the real one).
        internal static Func<long> ClockForTests = null;

        internal long Now { get { return ClockForTests != null ? ClockForTests() : _clock.ElapsedMilliseconds; } }

        private static int IdOf(int vk, int scan) { return scan != 0 ? scan : 0x10000 | vk; }

        public void KeyDown(int vk, int scan, string label, int plannedMs, bool again)
        {
            KeyDown(-1, vk, scan, label, plannedMs, again);
        }

        // Recording/live input and the preview use producer -1. Playback
        // uses the slot index: one slot letting go must not release another.
        public void KeyDown(int producer, int vk, int scan, string label, int plannedMs, bool again)
        {
            int cap = CapOf(vk, scan);
            if (cap >= 0) _down[cap] = true;
            int id = IdOf(vk, scan);
            var h = _held.Find(delegate(Held x) { return x.Id == id && x.Producer == producer; });
            if (h != null && again && h.Off) { h.Off = false; h.PressedAt = Now; return; }
            if (h != null) _held.Remove(h);
            _held.Add(new Held { Id = id, Cap = cap, Producer = producer, Label = label, PressedAt = Now, PlannedMs = Math.Max(0, plannedMs) });
        }

        public void KeyUp(int vk, int scan, bool pause)
        {
            KeyUp(-1, vk, scan, pause);
        }

        public void KeyUp(int producer, int vk, int scan, bool pause)
        {
            int id = IdOf(vk, scan);
            var h = _held.Find(delegate(Held x) { return x.Id == id && x.Producer == producer; });
            if (h == null) return;
            if (pause && !h.Off && h.PlannedMs > 0) { h.Before += Now - h.PressedAt; h.Off = true; }
            else if (!pause || h.PlannedMs <= 0) _held.Remove(h);
            SyncCap(h.Cap);
        }

        public void Button(bool right, bool down)
        {
            Button(-1, right, down);
        }

        public void Button(int producer, bool right, bool down)
        {
            var owners = right ? _rightProducers : _leftProducers;
            if (down) owners.Add(producer); else owners.Remove(producer);
            SyncButtons();
        }

        private void SyncCap(int cap)
        {
            if (cap < 0) return;
            bool down = _held.Exists(delegate(Held h) { return h.Cap == cap && !h.Off; });
            if (_down[cap] && !down) _upAt[cap] = Now;
            _down[cap] = down;
        }

        private void SyncButtons()
        {
            bool left = _leftProducers.Count > 0, right = _rightProducers.Count > 0;
            if (_left && !left) _leftUp = Now;
            if (_right && !right) _rightUp = Now;
            _left = left; _right = right;
        }

        // Disabling/stopping a slot removes only its contribution, including
        // paused chips. Other slots keep their own held times and button state.
        public bool ClearProducer(int producer)
        {
            bool changed = _held.RemoveAll(delegate(Held h) { return h.Producer == producer; }) > 0;
            changed = _leftProducers.Remove(producer) || changed;
            changed = _rightProducers.Remove(producer) || changed;
            if (!changed) return false;
            for (int i = 0; i < _down.Length; i++) if (_down[i]) SyncCap(i);
            SyncButtons();
            return true;
        }

        public void Clear()
        {
            long now = Now;
            for (int i = 0; i < _down.Length; i++) if (_down[i]) { _down[i] = false; _upAt[i] = now; }
            if (_left) _leftUp = now;
            if (_right) _rightUp = now;
            _left = _right = false;
            _leftProducers.Clear(); _rightProducers.Clear();
            _held.Clear();
        }

        // Something is moving: a fade, a green border going, or a chip whose
        // clock runs.
        public bool Animating
        {
            get
            {
                long now = Now;
                for (int i = 0; i < _upAt.Length; i++) if (now - _upAt[i] < TrailMs) return true;
                if (now - _leftUp < TrailMs || now - _rightUp < TrailMs) return true;
                foreach (var h in _held) if (!h.Off) return true;
                return false;
            }
        }

        internal bool IsLit(int cap) { return cap >= 0 && cap < _down.Length && _down[cap]; }
        internal bool LeftLit { get { return _left; } }
        internal bool RightLit { get { return _right; } }

        // The border of a key or of a mouse button, as it is drawn now.
        internal struct Outline
        {
            public Color Color;
            public int Width;
        }

        // 3.5.20: white (and as wide as the green) while down; let go, green
        // whole for TrailHoldMs (the white fading into it), then back to the
        // plain border over TrailOutMs: the colour all the way, the width a
        // pixel at a time. Whole pixels only: the picture has crisp edges.
        private Outline Trail(long upAt, bool lit)
        {
            int full = Math.Max(2, (int)Math.Round(0.09f * U));
            if (lit) return new Outline { Color = Color.White, Width = full };
            long d = Now - upAt;
            if (d < 0 || d >= TrailMs) return new Outline { Color = Edge, Width = 1 };
            if (d < TrailHoldMs)
            {
                float t = Fade(upAt, false);
                return new Outline { Color = t > 0 ? Mix(TrailEdge, Color.White, t) : TrailEdge, Width = full };
            }
            float k = (d - TrailHoldMs) / (float)TrailOutMs;
            return new Outline { Color = Mix(TrailEdge, Edge, k), Width = Math.Max(1, full - (int)Math.Floor(k * full)) };
        }

        internal Outline CapOutline(int cap)
        {
            if (cap < 0 || cap >= _down.Length) return new Outline { Color = Edge, Width = 1 };
            return Trail(_upAt[cap], _down[cap]);
        }

        internal Outline ButtonOutline(bool right) { return right ? Trail(_rightUp, _right) : Trail(_leftUp, _left); }

        internal static Color PlainEdge { get { return Edge; } }
        internal static Color GreenEdge { get { return TrailEdge; } }

        // The chips as they read now (for the tests and the painting).
        internal List<string[]> Chips()
        {
            var list = new List<string[]>();
            long now = Now;
            foreach (var h in _held)
            {
                long held = h.Before + (h.Off ? 0 : now - h.PressedAt);
                if (h.Off)
                {
                    long left = Math.Max(0, h.PlannedMs - held);
                    list.Add(new[] { h.Label, "solta", " · faltam " + Seconds(left) + " s", "off" });
                    continue;
                }
                if (held < TapMs) continue;   // a tap flashes; it gets no chip
                if (!Recording && h.PlannedMs > 0)
                    list.Add(new[] { h.Label, Seconds(Math.Min(held, h.PlannedMs)), " de " + Seconds(h.PlannedMs) + " s", "" });
                else list.Add(new[] { h.Label, Seconds(held) + " s", "", "" });
            }
            return list;
        }

        internal static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        }

        // ---- size ----

        private float U { get { return 17f * Scale; } }
        public int ChipRow { get { return (int)Math.Round(Math.Max(18f, 23f * Size) * Dpi); } }
        private float FontPx { get { return Math.Max(10f, 11.5f * Size) * Dpi; } }

        // Where a keyboard of size `s` goes on `screen` (a working area): a
        // corner or the middle, top or bottom, 16 px in. With the strip there,
        // beside it: under it at the top, over it at the bottom.
        internal static Rectangle PlaceOn(Rectangle screen, Size s, string pos, Rectangle strip, float dpi)
        {
            int m = (int)Math.Round(16 * dpi);
            if (pos == null || pos.Length != 2) pos = "bl";
            int x = pos[1] == 'l' ? screen.Left + m : pos[1] == 'r' ? screen.Right - m - s.Width : screen.Left + (screen.Width - s.Width) / 2;
            int y = pos[0] == 't' ? screen.Top + m : screen.Bottom - m - s.Height;
            var r = new Rectangle(x, y, s.Width, s.Height);
            if (!strip.IsEmpty && Rectangle.Inflate(r, m / 2, m / 2).IntersectsWith(strip))
            {
                int gap = (int)Math.Round(8 * dpi);
                r.Y = pos[0] == 't' ? strip.Bottom + gap : strip.Top - gap - s.Height;
            }
            return r;
        }

        // "Onde eu deixar" survives a move to another monitor/resolution.
        // Fractions refer to the space left after the keyboard itself, not to
        // an absolute desktop pixel; neither axis can drift off screen.
        internal static Rectangle PlaceManual(Rectangle screen, Size size, int x, int y)
        {
            int freeX = Math.Max(0, screen.Width - size.Width);
            int freeY = Math.Max(0, screen.Height - size.Height);
            x = Math.Max(0, Math.Min(10000, x));
            y = Math.Max(0, Math.Min(10000, y));
            return new Rectangle(screen.Left + (int)Math.Round(freeX * x / 10000.0),
                                 screen.Top + (int)Math.Round(freeY * y / 10000.0), size.Width, size.Height);
        }

        internal static Point ManualFractions(Rectangle screen, Size size, Point location)
        {
            int freeX = Math.Max(0, screen.Width - size.Width);
            int freeY = Math.Max(0, screen.Height - size.Height);
            return new Point(freeX == 0 ? 0 : Math.Max(0, Math.Min(10000, (int)Math.Round((location.X - screen.Left) * 10000.0 / freeX))),
                             freeY == 0 ? 0 : Math.Max(0, Math.Min(10000, (int)Math.Round((location.Y - screen.Top) * 10000.0 / freeY))));
        }

        public Size Measure()
        {
            float w = Width * U + Gap * U + MouseW * U;
            float h = ChipRow + 6 * Scale + Height * U;
            return new Size((int)Math.Ceiling(w) + 1, (int)Math.Ceiling(h) + 1);
        }

        // ---- painting ----

        private static readonly Color Fill = Color.FromArgb(14, 19, 21);
        private static readonly Color Edge = Color.FromArgb(82, 85, 86);          // white at 28% over the fill
        private static readonly Color Label = Color.FromArgb(207, 208, 208);      // white at 80% over the fill
        private static readonly Color TrailEdge = Color.FromArgb(95, 211, 155);
        private static readonly Color LitText = Color.FromArgb(11, 15, 16);
        private static readonly Color Wheel = Color.FromArgb(122, 125, 126);
        private static readonly Color ChipFill = Color.FromArgb(8, 11, 12);
        private static readonly Color ChipRing = Color.FromArgb(47, 50, 51);
        private static readonly Color ChipSmall = Color.FromArgb(171, 172, 172);
        private static readonly Color OffRing = Color.FromArgb(143, 145, 145);

        private float Fade(long upAt, bool lit)
        {
            if (lit) return 1f;
            long d = Now - upAt;
            if (d >= FadeMs || d < 0) return 0f;
            return 1f - d / (float)FadeMs;
        }

        private static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public void Paint(Graphics g, Point origin)
        {
            var oldSmooth = g.SmoothingMode;
            var oldText = g.TextRenderingHint;
            var oldOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            try
            {
                float u = U;
                float top = origin.Y + ChipRow + 6 * Scale;
                PaintChips(g, origin);
                for (int i = 0; i < Caps.Length; i++) PaintCap(g, i, origin.X, top, u);
                float mx = origin.X + (Width + Gap) * u, my = top + (Height - MouseH) * u;
                PaintMouse(g, mx, my, u);
            }
            finally
            {
                g.SmoothingMode = oldSmooth;
                g.TextRenderingHint = oldText;
                g.PixelOffsetMode = oldOffset;
            }
        }

        private void PaintCap(Graphics g, int i, float ox, float oy, float u)
        {
            var c = Caps[i];
            float t = Fade(_upAt[i], _down[i]);
            var fill = Mix(Fill, Color.White, t);
            var rim = Trail(_upAt[i], _down[i]);
            var text = Mix(Label, LitText, t);
            GraphicsPath path;
            if (i == EnterCap)
            {
                // The ISO Enter: wide on the upper row, narrower below.
                path = new GraphicsPath();
                path.AddPolygon(new[]
                {
                    new PointF(ox + 13.55f * u, oy + 2.35f * u), new PointF(ox + 14.95f * u, oy + 2.35f * u),
                    new PointF(ox + 14.95f * u, oy + 4.25f * u), new PointF(ox + 13.8f * u, oy + 4.25f * u),
                    new PointF(ox + 13.8f * u, oy + 3.25f * u), new PointF(ox + 13.55f * u, oy + 3.25f * u)
                });
            }
            else
            {
                var r = Rectangle.Round(new RectangleF(ox + (c.X + 0.05f) * u, oy + (c.Y + 0.05f) * u, (c.W - 0.1f) * u, (c.H - 0.1f) * u));
                path = Draw.Rounded(r, Math.Max(1, (int)Math.Round(0.13f * u)));
            }
            using (path)
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(rim.Color, rim.Width)) g.DrawPath(p, path);
            }
            if (string.IsNullOrEmpty(c.Label)) return;
            float fs = c.Label.Length <= 1 ? 0.46f : c.Label.Length <= 2 ? 0.3f : c.Label.Length <= 3 ? 0.26f : 0.21f;
            if (i == EnterCap) fs = 0.22f;
            float px = Math.Max(5f, fs * u);
            RectangleF box = i == EnterCap
                ? new RectangleF(ox + 13.55f * u, oy + 2.35f * u, 1.4f * u, 0.9f * u)
                : new RectangleF(ox + (c.X + 0.05f) * u, oy + (c.Y + 0.05f) * u, (c.W - 0.1f) * u, (c.H - 0.1f) * u);
            var f = FontOf(px);
            using (var b = new SolidBrush(text))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                g.DrawString(c.Label, f, b, box, sf);
        }

        // Fonts by size: a paint draws over a hundred labels, 25 times a
        // second while a key fades.
        private readonly Dictionary<int, Font> _fonts = new Dictionary<int, Font>();

        private Font FontOf(float px)
        {
            int key = (int)Math.Round(px * 10);
            Font f;
            if (!_fonts.TryGetValue(key, out f))
            {
                if (_fonts.Count > 40) { foreach (var old in _fonts.Values) old.Dispose(); _fonts.Clear(); }
                f = new Font("Segoe UI Semibold", key / 10f, FontStyle.Regular, GraphicsUnit.Pixel);
                _fonts[key] = f;
            }
            return f;
        }

        private void PaintMouse(Graphics g, float x, float y, float u)
        {
            var body = Rectangle.Round(new RectangleF(x + 0.05f * u, y + 0.05f * u, 2.6f * u, 4.3f * u));
            using (var path = Draw.Rounded(body, (int)Math.Round(1.25f * u)))
            {
                using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
                var saved = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                float split = x + 1.35f * u, line = y + 1.6f * u;
                float tl = Fade(_leftUp, _left), tr = Fade(_rightUp, _right);
                if (tl > 0) using (var b = new SolidBrush(Mix(Fill, Color.White, tl))) g.FillRectangle(b, x, y, split - x, line - y);
                if (tr > 0) using (var b = new SolidBrush(Mix(Fill, Color.White, tr))) g.FillRectangle(b, split, y, x + 2.7f * u - split, line - y);
                using (var p = new Pen(Edge, 1f))
                {
                    g.DrawLine(p, x, line, x + 2.7f * u, line);
                    g.DrawLine(p, split, y, split, line);
                }
                g.Restore(saved);
                using (var p = new Pen(Edge, 1f)) g.DrawPath(p, path);
                // 3.5.20: a button's half has the keys' border: white while
                // down, then green for a moment.
                PaintButtonRim(g, path, ButtonOutline(false), body, false, split, line);
                PaintButtonRim(g, path, ButtonOutline(true), body, true, split, line);
            }
            var wheel = Rectangle.Round(new RectangleF(x + 1.2f * u, y + 0.42f * u, 0.3f * u, 0.7f * u));
            using (var wp = Draw.Rounded(wheel, Math.Max(1, (int)Math.Round(0.15f * u))))
            using (var b = new SolidBrush(Wheel)) g.FillPath(b, wp);
        }

        // The border of one button: the body's outline, the line under the
        // buttons and the split between them, kept to that button's side.
        private static void PaintButtonRim(Graphics g, GraphicsPath shape, Outline rim, Rectangle body, bool right, float split, float line)
        {
            if (rim.Width <= 1 && rim.Color == Edge) return;   // plain: drawn already
            float reach = rim.Width + 1;
            float left = right ? split : body.Left - reach, end = right ? body.Right + reach : split;
            var saved = g.Save();
            g.SetClip(new RectangleF(left, body.Top - reach, end - left, line - body.Top + reach + rim.Width / 2f), CombineMode.Intersect);
            using (var p = new Pen(rim.Color, rim.Width))
            {
                g.DrawPath(p, shape);
                g.DrawLine(p, right ? split : body.Left, line, right ? body.Right : split, line);
                g.DrawLine(p, split, body.Top, split, line);
            }
            g.Restore(saved);
        }

        private void PaintChips(Graphics g, Point origin)
        {
            var chips = Chips();
            if (chips.Count == 0) return;
            int h = ChipRow;
            float fs = FontPx;
            float limit = origin.X + Measure().Width;
            float x = origin.X;
            using (var big = new Font("Segoe UI Semibold", fs, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var bold = new Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", fs * 0.86f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces })
            {
                foreach (var chip in chips)
                {
                    bool off = chip[3] == "off";
                    float capW = g.MeasureString(chip[0], bold, 1000, sf).Width + 0.84f * fs;
                    float mainW = g.MeasureString(chip[1], big, 1000, sf).Width;
                    float smallW = chip[2].Length > 0 ? g.MeasureString(chip[2], small, 1000, sf).Width : 0;
                    float w = 0.3f * fs + capW + 0.45f * fs + mainW + smallW + 0.7f * fs;
                    if (x + w > limit) break;
                    var r = Rectangle.Round(new RectangleF(x, origin.Y, w, h));
                    using (var path = Draw.Rounded(r, Math.Max(2, h / 2)))
                    {
                        using (var b = new SolidBrush(ChipFill)) g.FillPath(b, path);
                        using (var p = new Pen(ChipRing, 1f)) g.DrawPath(p, path);
                    }
                    float capH = fs * 1.25f + 0.16f * fs;
                    var cap = Rectangle.Round(new RectangleF(x + 0.3f * fs, origin.Y + (h - capH) / 2f, capW, capH));
                    using (var path = Draw.Rounded(cap, Math.Max(1, (int)Math.Round(0.35f * fs))))
                    {
                        if (off) { using (var p = new Pen(OffRing, 1f)) g.DrawPath(p, path); }
                        else using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
                    }
                    using (var b = new SolidBrush(off ? Color.White : LitText))
                    using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                        g.DrawString(chip[0], bold, b, cap, center);
                    float tx = cap.Right + 0.45f * fs;
                    float ty = origin.Y + (h - big.GetHeight(g)) / 2f;
                    using (var b = new SolidBrush(Color.White)) g.DrawString(chip[1], big, b, tx, ty, sf);
                    if (smallW > 0)
                        using (var b = new SolidBrush(ChipSmall))
                            g.DrawString(chip[2], small, b, tx + mainW, origin.Y + (h - small.GetHeight(g)) / 2f + 0.5f, sf);
                    x += w + 5 * Math.Max(1f, Scale);
                }
            }
        }
    }

    // The Janela page's preview: a screen with a game, the strip in its
    // corner and the keyboard where it would go, at its size. Keys typed and
    // clicks made on it light up as they would over the game.
    internal sealed class KeysPreview : ThemedControl
    {
        private readonly KeysArt _art = new KeysArt { Recording = true };
        private readonly Timer _tick = new Timer { Interval = 40 };
        public int SizePercent = 100;
        public string Position = "bl";
        public int ManualX, ManualY = 10000;
        public int OpacityPercent = 86;
        public string Corner = "tr";
        public bool TwoSlots;   // 3.5.20: the strip has a line per slot (a taller strip)
        // The screen the preview stands for: a common working area.
        private static readonly Size ScreenRef = new Size(1920, 1040);

        // Kept between paints: the page repaints the preview at every step
        // of the wheel (some 12 ms a paint, drawn whole). The screen with its
        // game and the strip change only with the size, the corner, the theme
        // or the scale. The keyboard is kept while nothing on it moves (no
        // key held, no fade) and drawn afresh while something does.
        private Bitmap _backdrop, _keys;
        private string _backdropKey, _keysKey;
        private int _themeStamp, _artVersion;
        internal int BackdropRendersForTests, KeysRendersForTests;

        public KeysPreview()
        {
            TabStop = true;
            Size = new Size(480, 270);
            Cursor = Cursors.Hand;
            _tick.Tick += delegate
            {
                Invalidate();
                if (!_art.Animating) _tick.Stop();
            };
        }

        internal KeysArt Art { get { return _art; } }

        // After every change of what the keyboard shows (a key, a click, the
        // focus leaving): the kept keyboard is out of date.
        private void Animate()
        {
            _artVersion++;
            Invalidate();
            if (_art.Animating && !_tick.Enabled) _tick.Start();
        }

        public override void ApplyTheme(Theme t)
        {
            _themeStamp++;
            base.ApplyTheme(t);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData & Keys.KeyCode) != Keys.Tab;
        }

        // With the preview focused the keys are its own (Tab still leaves):
        // each lights on the keyboard, where it sits on a real one.
        protected override void WndProc(ref Message m)
        {
            int msg = m.Msg;
            if (msg == 0x0100 || msg == 0x0101 || msg == 0x0104 || msg == 0x0105)
            {
                int vk = (int)(long)m.WParam;
                if (vk != (int)Keys.Tab)
                {
                    long lp = (long)m.LParam;
                    int scan = (int)((lp >> 16) & 0xFF) | (((lp >> 24) & 1) != 0 ? 0x100 : 0);
                    bool down = msg == 0x0100 || msg == 0x0104;
                    if (!down) _art.KeyUp(vk, scan, false);
                    else if ((lp & 0x40000000L) == 0) _art.KeyDown(vk, scan, KeyNames.Name(vk, scan), 0, false);
                    Animate();
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Focused) Focus();
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) { _art.Button(e.Button == MouseButtons.Right, true); Animate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) { _art.Button(e.Button == MouseButtons.Right, false); Animate(); }
            base.OnMouseUp(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _art.Clear();
            Animate();
            base.OnLostFocus(e);
        }

        // The strip, mid-recording, in its corner (empty: it stays where the
        // person left it, so it is not drawn). 3.5.20: its real measures
        // (StripLayout), two lines tall with two slots; it was one slot's.
        internal Rectangle StripRect(float k)
        {
            if (Corner == "stay" || Corner == null || Corner.Length != 2) return Rectangle.Empty;
            var real = StripLayout.Recording(TwoSlots);
            var s = new Size(Math.Max(8, (int)Math.Round(real.Width * k)), Math.Max(4, (int)Math.Round(real.Height * k)));
            int m = (int)Math.Round(12 * k);
            int x = Corner[1] == 'l' ? m : Width - m - s.Width;
            int y = Corner[0] == 't' ? m : Height - m - s.Height;
            return new Rectangle(x, y, s.Width, s.Height);
        }

        // The screen with its game and the strip, inside the rounded frame
        // (transparent outside it).
        private void RenderBackdrop(Graphics g, Rectangle strip, float k)
        {
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var clip = Draw.Rounded(r, 10))
            {
                g.SetClip(clip);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Placeholder.Mesh(Width, Height), new Rectangle(0, 0, Width, Height));
                if (!strip.IsEmpty)
                {
                    int corner = Math.Max(2, (int)Math.Round(StripLayout.Corner(TwoSlots, true) * k));
                    Draw.FillRounded(g, strip, corner, T.Surface);
                    Draw.StrokeRounded(g, strip, corner, T.Border, 1f);
                    int d = Math.Max(3, (int)Math.Round(14 * k));
                    using (var b = new SolidBrush(T.Danger)) g.FillEllipse(b, strip.X + (int)Math.Round(12 * k), strip.Y + (int)Math.Round(15 * k), d, d);
                    Draw.FillRounded(g, new Rectangle(strip.X + (int)Math.Round(32 * k), strip.Y + (int)Math.Round(17 * k), (int)Math.Round(150 * k), Math.Max(2, (int)Math.Round(9 * k))), 1, T.Muted);
                }
                g.ResetClip();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (Width <= 0 || Height <= 0) return;
            float k = Width / (float)ScreenRef.Width;
            var strip = StripRect(k);
            string backdropKey = Width + "x" + Height + "|" + Corner + "|" + TwoSlots + "|" + _themeStamp + "|" + DeviceDpi;
            if (_backdrop == null || _backdropKey != backdropKey)
            {
                var fresh = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var bg = Graphics.FromImage(fresh))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    RenderBackdrop(bg, strip, k);
                }
                if (_backdrop != null) _backdrop.Dispose();
                _backdrop = fresh;
                _backdropKey = backdropKey;
                BackdropRendersForTests++;
            }
            g.DrawImageUnscaled(_backdrop, 0, 0);

            _art.Size = SizePercent / 100f;
            _art.Dpi = k;
            var size = _art.Measure();
            var place = Position == "stay"
                ? KeysArt.PlaceManual(new Rectangle(0, 0, Width, Height), size, ManualX, ManualY)
                : KeysArt.PlaceOn(new Rectangle(0, 0, Width, Height), size, Position, strip, k);
            bool moving = _art.Animating;
            string keysKey = SizePercent + "|" + Width + "|" + _artVersion + "|" + _themeStamp + "|" + DeviceDpi + "|" + Draw.TextScale.ToString("R");
            Bitmap keys;
            if (!moving && _keys != null && _keysKey == keysKey) keys = _keys;
            else
            {
                keys = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var kg = Graphics.FromImage(keys)) _art.Paint(kg, Point.Empty);
                KeysRendersForTests++;
                if (!moving)
                {
                    if (_keys != null) _keys.Dispose();
                    _keys = keys;
                    _keysKey = keysKey;
                }
            }
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            try
            {
                using (var clip = Draw.Rounded(r, 10))
                {
                    g.SetClip(clip);
                    Placeholder.DrawAlpha(g, keys, place.X, place.Y, OpacityPercent / 100.0);
                    g.ResetClip();
                }
            }
            finally { if (keys != _keys) keys.Dispose(); }
            Draw.StrokeRounded(g, r, 10, Focused ? T.Accent : T.Border, 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tick.Dispose();
                if (_backdrop != null) { _backdrop.Dispose(); _backdrop = null; }
                if (_keys != null) { _keys.Dispose(); _keys = null; }
            }
            base.Dispose(disposing);
        }
    }

    // The keyboard over the game. Its transparency is a colour key, not
    // per-pixel alpha: Windows refuses to leave a window drawn with
    // UpdateLayeredWindow out of captures (error 8), and accepts one with a
    // colour key; the photos of the reactions and the recordings of rounds
    // never see it. Clicks go through it, and it never takes the focus.
    internal sealed class KeysOverlay : Form
    {
        private static readonly Color Key = Color.FromArgb(254, 0, 253);
        public readonly KeysArt Art = new KeysArt();
        private readonly Timer _tick = new Timer { Interval = 40 };

        public bool Excluded { get; private set; }
        internal static Func<IntPtr, bool> ExcludeForTests = null;

        public KeysOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // Do not set Form.TopMost: Form.CreateHandle re-applies that
            // property through an activating SetWindowPos on .NET Framework.
            // The native topmost style/order is set with NOACTIVATE below.
            DoubleBuffered = true;
            BackColor = Key;
            TransparencyKey = Key;
            Opacity = 0.86;
            _tick.Tick += delegate
            {
                Invalidate();
                if (!Art.Animating) _tick.Stop();
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Excluded = ExcludeForTests != null ? ExcludeForTests(Handle) : Native.TryExcludeFromCapture(Handle);
            if (ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == 0x0084 /* WM_NCHITTEST */) { m.Result = (IntPtr)(-1) /* HTTRANSPARENT */; return; }
            // Its size is the app's to set (Place), at the DPI of where it goes.
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Key); }

        protected override void OnPaint(PaintEventArgs e) { Art.Paint(e.Graphics, Point.Empty); }

        // Where and how big, then on screen. `size` is the setting (60..160).
        public void Place(Rectangle bounds)
        {
            if (!IsHandleCreated) CreateHandle();
            bool show = !Visible;
            // Keep positioning non-activating too. Form.TopMost is deliberately
            // false; the native HWND is topmost without that activating setter.
            if (Bounds != bounds || show)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                                    Native.SWP_NOACTIVATE);
            if (show)
            {
                Show();
                // Only a window shown with its colour key set is left out of
                // captures on some systems: asked again once it shows.
                if (!Excluded) Excluded = ExcludeForTests != null ? ExcludeForTests(Handle) : Native.TryExcludeFromCapture(Handle);
            }
            Changed();
        }

        public void Changed()
        {
            if (IsDisposed) return;
            Invalidate();
            if (Art.Animating && !_tick.Enabled) _tick.Start();
        }

        public void HideOverlay()
        {
            _tick.Stop();
            Art.Clear();
            if (Visible) Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tick.Dispose();
            base.Dispose(disposing);
        }
    }

    // This small, separate window is the *only* part that accepts clicks.
    // It exists only while the user adjusts the keyboard before recording;
    // the keyboard itself remains click-through in every mode.
    internal sealed class KeysAdjustHandle : Form
    {
        private int _operation; // 1 move, 2 size
        private Point _start;
        public bool Excluded { get; private set; }
        internal static Func<IntPtr, bool> ExcludeForTests = null;
        public event Action<bool> DragStarted;
        public event Action<Point, bool> Dragged;
        public event Action DragFinished;
        public event Action Finished;

        public KeysAdjustHandle()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(25, 31, 34);
            DoubleBuffered = true;
            Size = new Size(128, 28);
            Cursor = Cursors.Hand;
        }

        private int MoveEdge { get { return (int)Math.Round(Width * 50.0 / 128); } }
        private int DoneEdge { get { return Width - (int)Math.Round(23.0 * Width / 128); } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Excluded = ExcludeForTests != null ? ExcludeForTests(Handle) : Native.TryExcludeFromCapture(Handle);
            if (ChromeForm.QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            using (var border = new Pen(Color.FromArgb(112, 126, 131))) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, "Mover", Font, new Rectangle(2, 2, MoveEdge - 2, Height - 4), Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, "Tamanho", Font, new Rectangle(MoveEdge, 2, DoneEdge - MoveEdge, Height - 4), Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, "×", Font, new Rectangle(DoneEdge, 2, Width - DoneEdge, Height - 4), Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.X >= DoneEdge) { var done = Finished; if (done != null) done(); return; }
            _operation = e.X < MoveEdge ? 1 : 2;
            _start = Cursor.Position;
            Capture = true;
            var start = DragStarted;
            if (start != null) start(_operation == 2);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_operation == 0) return;
            var move = Dragged;
            if (move != null)
            {
                Point at = Cursor.Position;
                move(new Point(at.X - _start.X, at.Y - _start.Y), _operation == 2);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || _operation == 0) return;
            _operation = 0;
            Capture = false;
            var end = DragFinished;
            if (end != null) end();
        }

        public bool PlaceNear(Rectangle keyboard, Rectangle work)
        {
            float scale = Math.Max(1f, Native.DpiForRect(work) / 96f);
            var wanted = new Size((int)Math.Round(128 * scale), (int)Math.Round(28 * scale));
            if (!IsHandleCreated) { Size = wanted; CreateHandle(); }
            int x = Math.Max(work.Left, Math.Min(work.Right - wanted.Width, keyboard.Right - wanted.Width));
            int y = keyboard.Top - wanted.Height - 3;
            if (y < work.Top) y = keyboard.Bottom + 3;
            y = Math.Max(work.Top, Math.Min(work.Bottom - wanted.Height, y));
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, wanted.Width, wanted.Height, Native.SWP_NOACTIVATE);
            if (!Visible)
            {
                Show();
                if (!Excluded) Excluded = ExcludeForTests != null ? ExcludeForTests(Handle) : Native.TryExcludeFromCapture(Handle);
            }
            return Excluded;
        }
    }
}
