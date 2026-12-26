using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // --- what the rehearsal's windows show ------------------------------------------

    internal sealed class Chip
    {
        public int Number;              // 0: the main macro's chip
        public string Text = "";
        public RowMark Mark;
        public bool Active;             // what runs now, or the one asking
        public bool Dim;                // switched off for the rest of the rehearsal
    }

    internal sealed class MissedItem
    {
        public int Index;               // the reaction's place in the run
        public int Number;
        public string Name = "";
        public int Score;
        public int Min;
        public bool Found;
        public bool Unusable;
    }

    // One box drawn over the game, in the view's pixels.
    internal sealed class OverlayBox
    {
        public Rectangle Area;          // where it looks (dashed)
        public Rectangle Match;         // where it found its picture (solid); empty: nothing
        public string Label = "";
        public bool Hot;                // the one asking, or the one chosen
        public bool Dim;
    }

    internal sealed class OverlayScene
    {
        public Rectangle Screen;        // where the view is on the screen
        public Size View;               // the view's own size (Android's may be larger)
        public List<OverlayBox> Boxes = new List<OverlayBox>();
        public List<Point> Clicks = new List<Point>();    // in the view's pixels, numbered in order
        public Pixels Frozen;           // "deixou passar": the picture looked at, shown still
    }

    // --- the outlines over the game ------------------------------------------------

    // A window over the game's area that the mouse passes through (layered
    // and transparent to clicks), left out of every screen capture: it must
    // never be in the picture the flow compares. Its transparency is a colour
    // key, not per-pixel alpha: Windows refuses to leave a window drawn with
    // UpdateLayeredWindow out of captures (seen: error 8), and accepts one
    // with a colour key. Nothing is antialiased onto the key colour (it would
    // leave a pink fringe): lines are crisp, text sits on solid chips.
    internal sealed class RehearsalOverlay : Form
    {
        private static readonly Color Key = Color.FromArgb(254, 0, 253);
        private readonly Theme _t;
        private OverlayScene _scene;
        private string _drawn = "";

        public bool Excluded { get; private set; }

        // What the last Render was given (for the tests).
        internal OverlayScene LastScene { get; private set; }

        public RehearsalOverlay(Theme theme)
        {
            _t = theme;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // Native TOPMOST below; Form.TopMost can activate during Show.
            DoubleBuffered = true;
            BackColor = Key;
            TransparencyKey = Key;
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

        // Tests keep it (and every window of the rehearsal) off the screen.
        internal static bool KeepOffScreen { get { return ChromeForm.QuietForTests; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Excluded = Native.TryExcludeFromCapture(Handle);
            if (KeepOffScreen) Native.TrySetCloaked(Handle, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }

        private static string Signature(OverlayScene s)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(s.Screen).Append(s.View).Append(s.Frozen != null ? s.Frozen.GetHashCode() : 0);
            foreach (var b in s.Boxes) sb.Append('|').Append(b.Area).Append(b.Match).Append(b.Label).Append(b.Hot).Append(b.Dim);
            foreach (var c in s.Clicks) sb.Append(';').Append(c);
            return sb.ToString();
        }

        public void Render(OverlayScene s)
        {
            LastScene = s;
            if (s == null || s.Screen.Width < 16 || s.Screen.Height < 16 || s.View.Width <= 0 || s.View.Height <= 0) { Clear(); return; }
            var sig = Signature(s);
            if (sig == _drawn && Visible) return;
            _drawn = sig;
            _scene = s;
            if (!IsHandleCreated) CreateHandle();
            bool show = !Visible;
            if (Bounds != s.Screen || show)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, s.Screen.X, s.Screen.Y, s.Screen.Width, s.Screen.Height,
                                    Native.SWP_NOACTIVATE);
            if (show)
            {
                Show();
                // Only a window shown with its colour key set is left out of
                // captures on some systems: asked again once it shows.
                if (!Excluded) Excluded = Native.TryExcludeFromCapture(Handle);
            }
            Invalidate();
        }

        public void Clear()
        {
            _drawn = "";
            _scene = null;
            if (Visible) Visible = false;
        }

        private int U(float v) { return (int)Math.Round(v * Math.Max(1f, DeviceDpi / 96f)); }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Key); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var s = _scene;
            if (s == null) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            double kx = ClientSize.Width / (double)s.View.Width, ky = ClientSize.Height / (double)s.View.Height;
            Func<Rectangle, Rectangle> map = delegate(Rectangle r)
            {
                return Rectangle.FromLTRB((int)Math.Round(r.Left * kx), (int)Math.Round(r.Top * ky),
                                          (int)Math.Round(r.Right * kx), (int)Math.Round(r.Bottom * ky));
            };
            float px = Math.Max(1f, DeviceDpi / 96f);
            using (var font = new Font("Segoe UI", 11.5f * px, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                if (s.Frozen != null)
                {
                    using (var still = s.Frozen.ToBitmap())
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(still, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                    }
                    using (var edge = new Pen(_t.Accent, U(3))) g.DrawRectangle(edge, U(1), U(1), ClientSize.Width - U(3), ClientSize.Height - U(3));
                    Chip(g, font, "Imagem congelada · o jogo continua por trás", new Point(ClientSize.Width / 2, U(12)), true, Color.FromArgb(24, 30, 34), Color.White);
                }
                foreach (var b in s.Boxes)
                {
                    var area = map(b.Area);
                    Color line = b.Dim ? Color.FromArgb(150, 150, 150) : b.Hot ? _t.Accent : Color.White;
                    if (!b.Area.IsEmpty)
                    {
                        using (var shade = new Pen(Color.FromArgb(20, 20, 20), 1f)) g.DrawRectangle(shade, Rectangle.Inflate(area, 1, 1));
                        using (var pen = new Pen(line, U(b.Hot ? 2 : 1.5f)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, area);
                    }
                    if (!b.Match.IsEmpty)
                    {
                        var m = map(b.Match);
                        using (var shade = new Pen(Color.FromArgb(20, 20, 20), 1f)) g.DrawRectangle(shade, Rectangle.Inflate(m, U(2), U(2)));
                        using (var pen = new Pen(_t.Accent, U(b.Hot ? 3 : 2))) g.DrawRectangle(pen, m);
                    }
                    if (string.IsNullOrEmpty(b.Label)) continue;
                    var anchor = !b.Match.IsEmpty ? map(b.Match) : area;
                    Color back = b.Hot ? _t.Accent : b.Dim ? Color.FromArgb(70, 74, 78) : Color.FromArgb(24, 30, 34);
                    Color fore = b.Hot ? _t.AccentText : b.Dim ? Color.FromArgb(200, 200, 200) : Color.White;
                    Chip(g, font, b.Label, new Point(anchor.Left, anchor.Top), false, back, fore);
                }
                int r = U(13);
                for (int i = 0; i < s.Clicks.Count; i++)
                {
                    var p = s.Clicks[i];
                    var cp = new Point((int)Math.Round(p.X * kx), (int)Math.Round(p.Y * ky));
                    var circle = new Rectangle(cp.X - r, cp.Y - r, r * 2, r * 2);
                    using (var ring = new SolidBrush(Color.White)) g.FillEllipse(ring, Rectangle.Inflate(circle, U(2), U(2)));
                    using (var fill = new SolidBrush(_t.Accent)) g.FillEllipse(fill, circle);
                    TextRenderer.DrawText(g, (i + 1).ToString(), font, circle, _t.AccentText, _t.Accent,
                                          TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
        }

        // Text on a solid chip: above `at` (a box's top-left), or centred on
        // it (`centred`). The text is drawn onto the chip's colour, never
        // onto the key.
        private void Chip(Graphics g, Font font, string text, Point at, bool centred, Color back, Color fore)
        {
            var size = TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding);
            int w = size.Width + U(12), h = size.Height + U(6);
            var r = centred ? new Rectangle(at.X - w / 2, at.Y, w, h) : new Rectangle(at.X, Math.Max(0, at.Y - h - U(4)), w, h);
            r.X = Math.Max(0, Math.Min(ClientSize.Width - w, r.X));
            using (var b = new SolidBrush(back)) g.FillRectangle(b, r);
            TextRenderer.DrawText(g, text, font, r, fore, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // --- the chips: what runs and how each reaction is doing ------------------------

    internal sealed class ChipStrip : ThemedControl
    {
        public List<Chip> Chips = new List<Chip>();

        public ChipStrip() { TabStop = false; }

        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        private int ChipWidth(Chip c)
        {
            int w = S(12) + Draw.MeasureText(c.Text, Fonts.Small, 0f).Width + S(12);
            if (c.Number > 0) w += S(22);
            if (c.Mark != RowMark.None) w += S(18);
            return w;
        }

        public int HeightFor(int width)
        {
            int x = 0, rows = 1;
            foreach (var c in Chips)
            {
                int w = ChipWidth(c);
                if (x > 0 && x + w > width) { rows++; x = 0; }
                x += w + S(6);
            }
            return rows * S(30) - S(4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int x = 0, y = 0;
            foreach (var c in Chips)
            {
                int w = ChipWidth(c);
                if (x > 0 && x + w > Width) { x = 0; y += S(30); }
                var r = new Rectangle(x, y, w, S(26));
                Color fill = c.Active ? T.Accent : Color.FromArgb(c.Dim ? 60 : 150, T.Input);
                Draw.FillRounded(g, r, r.Height / 2, fill);
                Draw.StrokeRounded(g, r, r.Height / 2, c.Active ? T.Accent : T.Border, 1f);
                Color text = c.Active ? T.AccentText : c.Dim ? T.Muted : T.Text;
                int tx = r.X + S(10);
                if (c.Number > 0)
                {
                    var nb = new Rectangle(tx - S(4), r.Y + S(3), S(20), S(20));
                    using (var pen = new Pen(c.Active ? T.AccentText : T.Border)) g.DrawEllipse(pen, nb);
                    Draw.Text(g, c.Number.ToString(), Fonts.SmallBold, text, nb, ContentAlignment.MiddleCenter);
                    tx += S(22);
                }
                int tw = Draw.MeasureText(c.Text, Fonts.Small, 0f).Width + S(2);
                Draw.Text(g, c.Text, Fonts.Small, text, new Rectangle(tx, r.Y, tw, r.Height), ContentAlignment.MiddleLeft);
                if (c.Mark != RowMark.None)
                    Marks.Paint(g, T, c.Mark, new Rectangle(tx + tw + S(4), r.Y + S(6), S(14), S(14)));
                x += w + S(6);
            }
        }
    }

    // --- "O que ele deixou passar?": how much each reaction saw in the picture --------

    internal sealed class MissedList : ThemedControl
    {
        public List<MissedItem> Items = new List<MissedItem>();
        private int _sel = -1, _hover = -1;
        public event EventHandler SelectionChanged;

        public MissedList() { TabStop = false; }

        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private int Cols { get { return Items.Count > 3 ? 2 : 1; } }
        private int RowH { get { return S(36); } }

        public int HeightFor() { return Math.Max(1, (Items.Count + Cols - 1) / Cols) * (RowH + S(6)) - S(6); }

        public int SelectedIndex
        {
            get { return _sel; }
            set { if (value == _sel) return; _sel = value; Invalidate(); if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }
        }

        private Rectangle CellOf(int i)
        {
            int cols = Cols, gap = S(8);
            int w = (Width - gap * (cols - 1)) / cols;
            return new Rectangle((i % cols) * (w + gap), (i / cols) * (RowH + S(6)), w, RowH);
        }

        private int At(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (CellOf(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            int i = At(e.Location);
            if (i >= 0) SelectedIndex = i;
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                var r = CellOf(i);
                bool sel = i == _sel;
                Draw.FillRounded(g, r, S(8), sel ? Color.FromArgb(40, T.Accent) : i == _hover ? T.Ghost : Color.FromArgb(150, T.Input));
                Draw.StrokeRounded(g, r, S(8), sel ? T.Accent : T.Border, 1f);
                var nb = new Rectangle(r.X + S(8), r.Y + (r.Height - S(20)) / 2, S(20), S(20));
                using (var pen = new Pen(sel ? T.Accent : T.Border)) g.DrawEllipse(pen, nb);
                Draw.Text(g, it.Number.ToString(), Fonts.SmallBold, sel ? T.Accent : T.Muted, nb, ContentAlignment.MiddleCenter);
                int pctW = S(40), barW = Math.Max(S(40), Math.Min(S(110), r.Width / 3));
                int nameW = r.Width - S(36) - barW - pctW - S(16);
                Draw.Text(g, it.Name, Fonts.Control, T.Text, new Rectangle(nb.Right + S(8), r.Y, Math.Max(1, nameW), r.Height), ContentAlignment.MiddleLeft);
                var bar = new Rectangle(r.Right - pctW - S(8) - barW, r.Y + r.Height / 2 - S(3), barW, S(6));
                if (it.Unusable)
                {
                    Draw.Text(g, "Sem comparação", Fonts.Small, T.Warning,
                        new Rectangle(bar.X, r.Y, barW + pctW, r.Height), ContentAlignment.MiddleRight);
                    continue;
                }
                Draw.FillRounded(g, bar, S(3), T.Border);
                int fillW = (int)Math.Round(barW * Math.Max(0, Math.Min(100, it.Score)) / 100.0);
                if (fillW > 0) Draw.FillRounded(g, new Rectangle(bar.X, bar.Y, Math.Max(S(6), fillW), bar.Height), S(3), it.Found ? T.Success : T.Warning);
                int mx = bar.X + (int)Math.Round(barW * it.Min / 100.0);
                using (var pen = new Pen(T.Text, 1.5f)) g.DrawLine(pen, mx, bar.Y - S(4), mx, bar.Bottom + S(4));
                Draw.Text(g, it.Score + "%", Fonts.SmallBold, it.Found ? T.Success : sel ? T.Warning : T.Muted,
                          new Rectangle(r.Right - pctW - S(6), r.Y, pctW, r.Height), ContentAlignment.MiddleRight);
            }
        }
    }

    // --- the bar over the game -------------------------------------------------------

    // The rehearsal's bar: the score of the rehearsal, "Deixou passar",
    // Parar, the question when a reaction shows up for the first time, and
    // what runs. A click on it never takes the game's place in front (the
    // run would pause); Enter and Esc answer from the game while it asks.
    internal sealed class RehearsalBar : ChromeForm
    {
        private const int IdEnter = 0x7F50, IdEsc = 0x7F51;
        private readonly TextLabel _score, _askHead, _askText, _askNote, _missHead, _missNote, _status;
        private readonly IconButton _miss, _stop, _go, _adjust, _deny, _add, _recapture, _mistake;
        private readonly ChipStrip _chips = new ChipStrip();
        private readonly MissedList _missed = new MissedList();
        private readonly Divider _line1 = new Divider(), _line2 = new Divider();
        private bool _asking, _missing, _keysOn, _canAdjust;

        public event Action MissClicked, StopClicked, GoClicked, AdjustClicked, DenyClicked, AddClicked, RecaptureClicked, MistakeClicked;
        public event Action HeightChanged;

        public bool Asking { get { return _asking; } }
        public bool Missing { get { return _missing; } }
        public bool Excluded { get; private set; }
        public int MissedSelection { get { return _missed.SelectedIndex; } }
        public event EventHandler MissedSelectionChanged;

        public RehearsalBar(Theme theme, Settings settings, string flowName, string missKey, string stopKey)
        {
            ShowInTaskbar = false;
            // Native TOPMOST below; Form.TopMost can activate during Show.
            Bar.Title = "Ensaiar no jogo · " + flowName;
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = true;
            _score = Label(Fonts.Small, false);
            _askHead = Label(Fonts.Control, false);
            _askText = Label(Fonts.Body, true);
            _askNote = Label(Fonts.Small, true);
            _missHead = Label(Fonts.Control, true);
            _missNote = Label(Fonts.Small, true);
            _status = Label(Fonts.Small, true);
            _askText.Muted = false;
            _askHead.Muted = false;
            _missHead.Muted = false;
            _miss = Btn(Icons.Photo, "Deixou passar", ButtonRole.Neutral, missKey);
            _stop = Btn(Icons.Stop, "Parar", ButtonRole.DangerOutline, stopKey);
            _go = Btn(Icons.Check, "Certo, pode fazer", ButtonRole.Accent, "Enter");
            _adjust = Btn(Icons.Cursor, "Ajustar o clique", ButtonRole.Neutral, "");
            _deny = Btn(Icons.Close, "Não é isso", ButtonRole.DangerOutline, "Esc");
            _add = Btn(Icons.Plus, "Esta também é ...", ButtonRole.Accent, "Enter");
            _recapture = Btn(Icons.Photo, "Capturar de novo", ButtonRole.Neutral, "");
            _mistake = Btn(Icons.Close, "Foi engano", ButtonRole.Ghost, "Esc");
            Controls.Add(_chips);
            Controls.Add(_missed);
            Controls.Add(_line1);
            Controls.Add(_line2);
            _miss.Click += delegate { if (MissClicked != null) MissClicked(); };
            _stop.Click += delegate { if (StopClicked != null) StopClicked(); };
            _go.Click += delegate { if (GoClicked != null) GoClicked(); };
            _adjust.Click += delegate { if (AdjustClicked != null) AdjustClicked(); };
            _deny.Click += delegate { if (DenyClicked != null) DenyClicked(); };
            _add.Click += delegate { if (AddClicked != null) AddClicked(); };
            _recapture.Click += delegate { if (RecaptureClicked != null) RecaptureClicked(); };
            _mistake.Click += delegate { if (MistakeClicked != null) MistakeClicked(); };
            _missed.SelectionChanged += delegate { if (MissedSelectionChanged != null) MissedSelectionChanged(this, EventArgs.Empty); };
            Bar.CloseClicked += delegate { if (StopClicked != null) StopClicked(); };
            ClientSize = new Size(Px(700), Px(160));
            ApplyChrome(theme, settings);
            Relayout();
        }

        // The close button only asks to stop; the session closes the bar.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_closing) { e.Cancel = true; if (StopClicked != null) StopClicked(); return; }
            base.OnFormClosing(e);
        }

        private bool _closing;
        public void CloseForGood() { _closing = true; Close(); }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private TextLabel Label(Font font, bool wrap)
        {
            var l = new TextLabel { Font = font, Muted = true, Wrap = wrap, Tag = "muted", TextAlign = wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft };
            Controls.Add(l);
            return l;
        }

        private IconButton Btn(string icon, string caption, ButtonRole role, string hint)
        {
            var b = new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control, Hint = hint ?? "" };
            Controls.Add(b);
            return b;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                // Not composited: seen in a rehearsal, the bar was repainted
                // whole (frame included) over and over, and the window's
                // thread did nothing else. Small as it is, it paints itself
                // control by control.
                cp.ExStyle &= ~Native.WS_EX_COMPOSITED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Excluded = Native.TryExcludeFromCapture(Handle);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            SetKeys(false);
            base.OnHandleDestroyed(e);
        }

        // Dragged by its top bar (a move the person made, not the app's):
        // from then on the session leaves it where it was put.
        public bool UserPlaced { get; private set; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == 0x0232 /* WM_EXITSIZEMOVE */) UserPlaced = true;
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == IdEnter) { if (_asking) { if (GoClicked != null) GoClicked(); } else if (_missing && _add.Enabled) { if (AddClicked != null) AddClicked(); } return; }
                if (id == IdEsc) { if (_asking) { if (DenyClicked != null) DenyClicked(); } else if (_missing) { if (MistakeClicked != null) MistakeClicked(); } return; }
            }
            base.WndProc(ref m);
        }

        // Enter and Esc belong to the bar only while it asks something.
        private void SetKeys(bool on)
        {
            if (on && _keysHeld) return;
            if (on == _keysOn || !IsHandleCreated) return;
            if (on)
            {
                bool a = Native.RegisterHotKey(Handle, IdEnter, Native.MOD_NOREPEAT, (uint)Keys.Enter);
                bool b = Native.RegisterHotKey(Handle, IdEsc, Native.MOD_NOREPEAT, (uint)Keys.Escape);
                _keysOn = a || b;
                if (!a) _go.Hint = "";
                if (!b) _deny.Hint = "";
            }
            else
            {
                Native.UnregisterHotKey(Handle, IdEnter);
                Native.UnregisterHotKey(Handle, IdEsc);
                _keysOn = false;
            }
        }

        // While a capture of the rehearsal is open, Enter and Esc are the
        // capture's: held here, Esc would answer "não é isso" instead of
        // cancelling it, and Enter would answer before the new clicks.
        private bool _keysHeld;
        public bool KeysOn { get { return _keysOn; } }
        public void HoldKeys() { _keysHeld = true; SetKeys(false); }
        public void ReleaseKeys() { _keysHeld = false; SetKeys(_asking || _missing); }

        public void SetScore(int ok, int bad, int total)
        {
            _score.Text = ok + " de " + total + (total == 1 ? " conferida" : " conferidas") + (bad > 0 ? " · " + bad + " para ajustar" : "");
            Relayout();
        }

        public void SetChips(List<Chip> chips) { _chips.Chips = chips; _chips.Invalidate(); Relayout(); }

        public void SetStatus(string text) { _status.Text = text ?? ""; Relayout(); }

        public void ShowAsk(string head, string text, string note, bool canAdjust, string goCaption, bool recoveryClick = false)
        {
            _missing = false;
            _asking = true;
            _askHead.Text = head;
            _askText.Text = text;
            _askNote.Text = note;
            _go.Caption = goCaption;
            _canAdjust = canAdjust;
            _adjust.Caption = recoveryClick ? "Reposicionar clique" : "Ajustar o clique";
            SetKeys(true);
            Relayout();
        }

        public void HideAsk() { _asking = false; if (!_missing) SetKeys(false); Relayout(); }

        public void ShowMissedWaiting()
        {
            _asking = false;
            _missing = true;
            _missHead.Text = "Olhando a imagem do jogo...";
            _missNote.Text = "";
            _missed.Items = new List<MissedItem>();
            _add.Enabled = false;
            _recapture.Enabled = false;
            SetKeys(true);
            Relayout();
        }

        public void ShowMissed(string head, List<MissedItem> items, int selected, string note)
        {
            _missing = true;
            _missHead.Text = head;
            _missed.Items = items;
            _missed.SelectedIndex = selected;
            _missNote.Text = note ?? "";
            _add.Enabled = items.Count > 0 && selected >= 0;
            _recapture.Enabled = items.Count > 0 && selected >= 0;
            Relayout();
        }

        public void SetAddCaption(string caption, bool replace = false, bool denied = false,
                                  bool unavailable = false, bool partial = false)
        {
            _add.Caption = caption;
            _recapture.Enabled = _missed.SelectedIndex >= 0 && !denied;
            _add.Enabled = _recapture.Enabled && !unavailable;
            _missNote.Text = denied ? "Você desligou esta reação até o fim do ensaio. Ajuste o recorte na página do fluxo."
                : unavailable ? "Recorte incompatível. Use Capturar de novo para escolher a área manualmente."
                : replace ? "A recuperação usa uma imagem por clique. Substituir muda o recorte e mantém o ponto do clique."
                : partial ? "Alguns recortes não puderam ser comparados. A semelhança considera os demais."
                : "A marca indica o mínimo de semelhança. Ao adicionar outra imagem, confirme a reação novamente.";
            Relayout();
        }
        internal string AddCaption { get { return _add.Caption; } }   // for the tests

        public void HideMissed() { _missing = false; if (!_asking) SetKeys(false); Relayout(); }

        // Room for the icon, the caption and the key beside it.
        private int Wide(IconButton b, int min)
        {
            int w = b.WidthForIconAndCaption;
            if (!string.IsNullOrEmpty(b.Hint)) w += Draw.MeasureText(b.Hint, Fonts.Small, 0f).Width + 10;
            return Math.Max(Px(min), w);
        }

        public void Relayout()
        {
            if (IsDisposed) return;
            int pad = Px(12), W = ClientSize.Width, inner = W - pad * 2;
            int y = Bar.Bottom + Px(6);
            int bh = Px(32), gap = Px(8);
            int stopW = Wide(_stop, 96);
            int missW = Wide(_miss, 130);
            _stop.Bounds = new Rectangle(W - pad - stopW, y, stopW, bh);
            _miss.Bounds = new Rectangle(_stop.Left - gap - missW, y, missW, bh);
            _score.Bounds = new Rectangle(pad, y, Math.Max(Px(40), _miss.Left - gap - pad), bh);
            y += bh + Px(8);

            bool ask = _asking, miss = _missing && !_asking;
            foreach (Control c in new Control[] { _askHead, _askText, _askNote, _go, _deny }) c.Visible = ask;
            _adjust.Visible = ask && _canAdjust;
            foreach (Control c in new Control[] { _missHead, _missed, _missNote, _add, _recapture, _mistake }) c.Visible = miss;
            _line1.Visible = ask || miss;
            if (ask || miss)
            {
                _line1.Bounds = new Rectangle(pad, y, inner, 1);
                y += Px(8);
            }
            if (ask)
            {
                _askHead.Bounds = new Rectangle(pad, y, inner, Px(20));
                y += Px(22);
                int h = Draw.MeasureWrappedHeight(_askText.Text, _askText.Font, inner) + Px(2);
                _askText.Bounds = new Rectangle(pad, y, inner, h);
                y += h + Px(6);
                int x = pad;
                foreach (var b in new[] { _go, _adjust, _deny })
                {
                    if (b == _adjust && !_canAdjust) continue;
                    int w = Wide(b, 110);
                    b.Bounds = new Rectangle(x, y, w, bh);
                    x += w + gap;
                }
                y += bh + Px(4);
                h = Draw.MeasureWrappedHeight(_askNote.Text, _askNote.Font, inner) + Px(2);
                _askNote.Bounds = new Rectangle(pad, y, inner, h);
                y += h + Px(8);
            }
            if (miss)
            {
                int h = Draw.MeasureWrappedHeight(_missHead.Text, _missHead.Font, inner) + Px(2);
                _missHead.Bounds = new Rectangle(pad, y, inner, h);
                y += h + Px(6);
                if (_missed.Items.Count > 0)
                {
                    _missed.Bounds = new Rectangle(pad, y, inner, _missed.HeightFor());
                    y += _missed.Height + Px(6);
                }
                else _missed.Visible = false;
                h = string.IsNullOrEmpty(_missNote.Text) ? 0 : Draw.MeasureWrappedHeight(_missNote.Text, _missNote.Font, inner) + Px(2);
                _missNote.Visible = h > 0;
                _missNote.Bounds = new Rectangle(pad, y, inner, Math.Max(1, h));
                if (h > 0) y += h + Px(6);
                // 3.5.6: "Esta também é <reação>" with the whole name (60 letters at
                // most fit the bar); the buttons on another line when they do not
                // fit side by side.
                int x = pad;
                foreach (var b in new[] { _add, _recapture, _mistake })
                {
                    int w = Wide(b, 110);
                    if (x > pad && x + w > pad + inner) { x = pad; y += bh + Px(6); }
                    b.Bounds = new Rectangle(x, y, w, bh);
                    x += w + gap;
                }
                y += bh + Px(8);
            }
            _line2.Bounds = new Rectangle(pad, y, inner, 1);
            y += Px(8);
            int ch = _chips.HeightFor(inner);
            _chips.Bounds = new Rectangle(pad, y, inner, ch);
            y += ch + Px(6);
            int sh = string.IsNullOrEmpty(_status.Text) ? 0 : Draw.MeasureWrappedHeight(_status.Text, _status.Font, inner) + Px(2);
            _status.Visible = sh > 0;
            _status.Bounds = new Rectangle(pad, y, inner, Math.Max(1, sh));
            if (sh > 0) y += sh;
            y += Px(10);
            if (ClientSize.Height != y)
            {
                ClientSize = new Size(W, y);
                if (HeightChanged != null) HeightChanged();
            }
            Invalidate(true);
        }
    }

    // --- the result -------------------------------------------------------------------

    internal sealed class RehearsalRow
    {
        public string Id = "";
        public int Number;              // its place in its own list, as the map numbers it
        public int Order;               // its place on the map (the order within a mark)
        public string Name = "";
        public RowMark Mark;            // Ok: conferida · Warn: viu errado · Ring: não apareceu
        public string Detail = "";
    }

    // What the rehearsal found, the problems first, and what to do next:
    // rehearse again, back to the flow, or run it for real.
    internal sealed class RehearsalResultForm : ChromeForm
    {
        private readonly List<IconButton> _adjust = new List<IconButton>();
        public string Choice { get; private set; }    // "again" | "back" | "run" | "adjust:<id>" | null

        public RehearsalResultForm(Theme theme, Settings settings, string flowName, string summary, List<RehearsalRow> rows, string warning)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            ShowInTaskbar = false;
            TopMost = !QuietForTests;
            KeyPreview = true;
            Text = "Resultado do ensaio";
            Bar.Title = "Resultado do ensaio";
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = true;
            int W = Px(560), pad = Px(18), inner = W - pad * 2;
            ClientSize = new Size(W, Px(400));
            int y = Px(48);
            var head = Kit.Text(this, flowName, Fonts.Heading, pad, y, inner, Px(24), ContentAlignment.MiddleLeft);
            head.Ellipsis = true;
            y += Px(26);
            int sh = Draw.MeasureWrappedHeight(summary, Fonts.Small, inner) + Px(2);
            var sum = Kit.Muted(this, summary, Fonts.Small, pad, y, inner, sh, ContentAlignment.TopLeft);
            sum.Wrap = true;
            y += sh + Px(6);
            int ok = 0, bad = 0, ring = 0;
            foreach (var r in rows) { if (r.Mark == RowMark.Ok) ok++; else if (r.Mark == RowMark.Warn) bad++; else ring++; }
            var marks = new MarksLine { Ok = ok, Warn = bad, Ring = ring };
            marks.Bounds = new Rectangle(pad, y, inner, Px(20));
            Controls.Add(marks);
            y += Px(28);

            // At most a screen's worth of rows: the rest is said in a line.
            var wa = Screen.PrimaryScreen.WorkingArea;
            int room = (int)(wa.Height * 0.8) - Px(200);
            int shown = 0;
            foreach (var r in rows)
            {
                bool warn = r.Mark == RowMark.Warn;
                int btnW = warn ? Px(110) : 0;
                int textW = inner - Px(56) - (warn ? btnW + Px(10) : 0);
                int dh = Draw.MeasureWrappedHeight(r.Detail, Fonts.Small, textW) + Px(2);
                int ch = Math.Max(Px(52), Px(12) + Px(20) + dh + Px(10));
                if (y + ch > Px(48) + room && shown > 0)
                {
                    Kit.Muted(this, "E mais " + (rows.Count - shown) + " na página do fluxo.", Fonts.Small, pad, y, inner, Px(18), ContentAlignment.MiddleLeft);
                    y += Px(24);
                    break;
                }
                var card = new Card { Bounds = new Rectangle(pad, y, inner, ch) };
                Controls.Add(card);
                var nb = Kit.Muted(card, r.Number.ToString(), Fonts.SmallBold, Px(12), (ch - Px(20)) / 2, Px(20), Px(20), ContentAlignment.MiddleCenter);
                nb.Tag = "muted";
                var name = Kit.Text(card, r.Name, Fonts.Control, Px(40), Px(10), Math.Min(textW, Draw.MeasureText(r.Name, Fonts.Control, 0f).Width + Px(4)), Px(20), ContentAlignment.MiddleLeft);
                name.Ellipsis = true;
                var status = new MarksLabel { Mark = r.Mark, Text = r.Mark == RowMark.Ok ? "Conferida" : r.Mark == RowMark.Warn ? "Viu errado" : "Não apareceu" };
                status.Bounds = new Rectangle(name.Right + Px(8), Px(10), Math.Max(Px(20), textW - (name.Right - Px(40)) - Px(8)), Px(20));
                card.Controls.Add(status);
                var detail = Kit.Muted(card, r.Detail, Fonts.Small, Px(40), Px(32), textW, dh, ContentAlignment.TopLeft);
                detail.Wrap = true;
                if (warn)
                {
                    var b = new IconButton { Icon = Icons.Photo, Caption = "Ajustar", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
                    b.Bounds = new Rectangle(inner - Px(12) - btnW, (ch - Px(32)) / 2, btnW, Px(32));
                    string id = r.Id;
                    b.Click += delegate { Choice = "adjust:" + id; DialogResult = DialogResult.OK; Close(); };
                    card.Controls.Add(b);
                    _adjust.Add(b);
                }
                y += ch + Px(6);
                shown++;
            }
            if (!string.IsNullOrEmpty(warning))
            {
                int wh = Draw.MeasureWrappedHeight(warning, Fonts.Small, inner) + Px(2);
                var w = Kit.Text(this, warning, Fonts.Small, pad, y + Px(4), inner, wh, ContentAlignment.TopLeft);
                w.Wrap = true;
                w.ForeColor = theme.Warning;
                y += wh + Px(10);
            }
            y += Px(6);
            var again = new IconButton { Icon = Icons.Eye, Caption = "Ensaiar de novo", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            var back = new IconButton { Icon = Icons.Flow, Caption = "Voltar ao fluxo", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            var run = new IconButton { Icon = Icons.Play, Caption = "Rodar de verdade", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
            int x = W - pad;
            foreach (var b in new[] { run, back, again })
            {
                int bw = Math.Max(Px(120), b.WidthForIconAndCaption);
                x -= bw;
                b.Bounds = new Rectangle(x, y, bw, Px(34));
                x -= Px(8);
                Controls.Add(b);
            }
            again.Click += delegate { Choice = "again"; DialogResult = DialogResult.OK; Close(); };
            back.Click += delegate { Choice = "back"; DialogResult = DialogResult.OK; Close(); };
            run.Click += delegate { Choice = "run"; DialogResult = DialogResult.OK; Close(); };
            ClientSize = new Size(W, y + Px(34) + pad);
            ApplyChrome(theme, settings);
            FadeInOnShow();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Choice = null; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // A mark and a word: "✓ Conferida", "⚠ Viu errado", "○ Não apareceu".
    internal sealed class MarksLabel : ThemedControl, ICutCheck
    {
        public RowMark Mark;

        public MarksLabel() { TabStop = false; }

        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        public string CutReport()
        {
            int need = S(18) + Draw.MeasureText(Text ?? "", Fonts.SmallBold, 0f).Width;
            return need > Width + 1 ? "precisa de " + need + " px, tem " + Width : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int d = S(13);
            Marks.Paint(g, T, Mark, new Rectangle(0, (Height - d) / 2, d, d));
            var c = Mark == RowMark.Ok ? T.Success : Mark == RowMark.Warn ? T.Warning : T.Muted;
            Draw.Text(g, Text ?? "", Fonts.SmallBold, c, new Rectangle(S(18), 0, Math.Max(1, Width - S(18)), Height), ContentAlignment.MiddleLeft);
        }
    }
}
