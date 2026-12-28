using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.3: the bar of a recorded round. Small, on top, never activated, left
    // out of the screen's pictures (it is never in a photo). The app's window
    // is hidden meanwhile: this bar is all of the app on the screen, so it
    // says whose round it is (the flow, 3.3.1), shows the last photo taken
    // (the proof the game is being photographed), how long it has gone
    // against the 20 minutes, and has Parar with the record key.
    internal sealed class TakeBar : ChromeForm
    {
        private readonly PulseDot _dot = new PulseDot();
        private readonly TextLabel _head, _detail, _note;
        private readonly ShotBox _shot = new ShotBox();
        private readonly LimitBar _limit = new LimitBar();
        private readonly TextLabel _limitText;
        private readonly IconButton _stop;
        private readonly Theme _t;
        private readonly string _stopKey;
        private bool _closing, _noteWarn;

        public event Action StopClicked;
        public event Action HeightChanged;
        public bool Excluded { get; private set; }
        // Dragged by its top bar (a move the person made, not the app's):
        // from then on it stays where it was put.
        public bool UserPlaced { get; private set; }

        public TakeBar(Theme theme, Settings settings, string flowName, string stopKey)
        {
            _t = theme;
            _stopKey = stopKey ?? "";
            ShowInTaskbar = false;
            // Native TOPMOST below; Form.TopMost can activate during Show.
            Text = "Fotografar uma rodada · " + flowName;
            Bar.Title = flowName;
            Bar.Subtitle = "fotografando uma rodada";
            Bar.Badge = Icons.Flow;
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = false;
            _head = Label(Fonts.Heading, false);
            _head.Muted = false;
            _detail = Label(Fonts.Small, false);
            _detail.Ellipsis = true;
            _note = Label(Fonts.Small, true);
            _limitText = Label(Fonts.Small, false);
            _limitText.Text = RoundRecorder.MaxMinutes + ":00";
            _stop = new IconButton { Icon = Icons.Stop, Caption = "Parar", Role = ButtonRole.DangerOutline, CaptionFont = Fonts.Control, Hint = stopKey ?? "" };
            _stop.AccessibleDescription = string.IsNullOrEmpty(_stopKey) ? "Parar de fotografar" : "Parar de fotografar; também pode apertar " + _stopKey;
            Controls.Add(_stop);
            Controls.Add(_dot);
            Controls.Add(_shot);
            Controls.Add(_limit);
            _stop.Click += delegate { if (StopClicked != null) StopClicked(); };
            Bar.CloseClicked += delegate { if (StopClicked != null) StopClicked(); };
            ClientSize = new Size(Px(450), Px(92));
            ApplyChrome(theme, settings);
            Relayout();
        }

        // The close button only asks to stop; the recording closes the bar.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_closing) { e.Cancel = true; if (StopClicked != null) StopClicked(); return; }
            base.OnFormClosing(e);
        }

        public void CloseForGood() { _closing = true; Close(); }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        private TextLabel Label(Font font, bool wrap)
        {
            var l = new TextLabel { Font = font, Muted = true, Wrap = wrap, Tag = "muted", TextAlign = wrap ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft };
            Controls.Add(l);
            return l;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                // Not composited: on top and composited, a window of this kind
                // repainted itself whole without end (the rehearsal's bar).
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

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            if (m.Msg == 0x0232 /* WM_EXITSIZEMOVE */) UserPlaced = true;
            base.WndProc(ref m);
        }

        public string Head { get { return _head.Text; } }
        public string Detail { get { return _detail.Text; } }
        public string Status { get { return _note.Text; } }
        public bool StopEnabled { get { return _stop.Enabled; } }
        public string StopCaption { get { return _stop.Caption; } }
        public string StopHint { get { return _stop.Hint; } }
        public int Countdown { get { return _shot.Count; } }
        public string WaitKey { get { return _shot.Key; } }

        // The key waited for shows whole, inside its box (and the letters used).
        internal bool KeyShownWhole(out float points, out bool lines)
        {
            points = 0f;
            lines = false;
            if (_shot.Key == null) return true;
            Font font;
            Rectangle text;
            var cap = _shot.KeyCap(out font, out lines, out text);
            points = font.SizeInPoints;
            return new Rectangle(Point.Empty, _shot.Size).Contains(cap) && cap.Contains(text) &&
                   Draw.FitsBox(_shot.Key, font, text.Size, lines);
        }
        public bool HasPhoto { get { return _shot.Photo != null; } }
        public double Progress { get { return _limit.Fraction; } }

        // `live`: photos are being taken (the dot breathes, red); otherwise
        // it waits (the countdown, a pause, the end). `note`: a line under
        // it all (why it waits, where the bar is), null for none; `warn`
        // paints it in the warning colour.
        public void SetState(string head, string detail, string note, bool warn, bool live, bool canStop)
        {
            bool changed = _head.Text != (head ?? "") || _detail.Text != (detail ?? "") || _note.Text != (note ?? "") || _noteWarn != warn;
            _head.Text = head ?? "";
            _detail.Text = detail ?? "";
            _note.Text = note ?? "";
            _noteWarn = warn;
            _note.ForeColor = warn ? _t.Warning : _t.Muted;
            _note.Muted = !warn;
            _dot.Color = live ? _t.Danger : _t.Warning;
            if (_dot.Pulsing != live) _dot.Pulsing = live;
            _stop.Enabled = canStop;
            if (changed) Relayout();
        }

        public void SetCountdown(int seconds) { SetCountdown(seconds, null); }

        // Before the first click: the seconds left, in place of the photo, and
        // Parar says what it does then (nothing was recorded yet). 3.5.1: or
        // the key waited for to start it, as a key; that key does not stop
        // then, so Cancelar goes without it beside.
        public void SetCountdown(int seconds, string key)
        {
            seconds = Math.Max(0, seconds);
            string caption = seconds > 0 || key != null ? "Cancelar" : "Parar";
            string hint = key != null ? "" : _stopKey;
            if (_shot.Count == seconds && _shot.Key == key && _stop.Caption == caption && _stop.Hint == hint) return;
            _shot.Count = seconds;
            _shot.Key = key;
            _stop.Caption = caption;
            _stop.Hint = hint;
            _shot.Invalidate();
            Relayout();
        }

        // How far it went towards the limit (0 to 1); below 0, not shown.
        public void SetProgress(double fraction)
        {
            fraction = fraction < 0 ? -1 : Math.Min(1, fraction);
            if (Math.Abs(_limit.Fraction - fraction) < 0.0005) return;
            bool visibility = (_limit.Fraction < 0) != (fraction < 0);
            _limit.Fraction = fraction;
            _limit.Invalidate();
            if (visibility) Relayout();
        }

        // The last photo taken (the bar owns it from here).
        public void SetPhoto(Bitmap photo)
        {
            var old = _shot.Photo;
            _shot.Photo = photo;
            if (old != null && old != photo) old.Dispose();
            _shot.Invalidate();
        }

        public void Relayout()
        {
            if (IsDisposed) return;
            int pad = Px(8), W = ClientSize.Width;
            int top = Bar.Bottom + pad;
            // A little more room than a strict 25% scale: the longest custom
            // hotkey still needs to fit whole in the pre-recording key cap.
            int shotW = Px(96), shotH = Px(52);
            _shot.Bounds = new Rectangle(pad, top, shotW, shotH);
            int stopW = _stop.WidthForIconAndCaption;
            if (!string.IsNullOrEmpty(_stop.Hint)) stopW += Draw.MeasureText(_stop.Hint, Fonts.Small, 0f).Width + 10;
            stopW = Math.Max(Px(90), stopW);
            int headLeft = _shot.Right + Px(8) + Px(8) + Px(6);
            int headNeed = Draw.MeasureText(_head.Text, _head.Font, 0f).Width + Px(4);
            // The shortcut gives way before the live heading. The full key is
            // still available through Hint/accessible description, and the
            // button itself keeps its complete caption at every supported DPI.
            stopW = Math.Min(stopW, Math.Max(_stop.MinimumWidthForCaption,
                W - pad - Px(8) - headLeft - headNeed));
            int bh = Px(30);
            _stop.Bounds = new Rectangle(W - pad - stopW, top + (shotH - bh) / 2, stopW, bh);
            int x = _shot.Right + Px(8), right = _stop.Left - Px(8);
            int rowH = Px(22);
            int d = Px(8);
            _dot.Bounds = new Rectangle(x, top + (rowH - d) / 2 + Px(1), d, d);
            int hx = _dot.Right + Px(6);
            int headW = Math.Min(Math.Max(Px(40), right - hx), Draw.MeasureText(_head.Text, _head.Font, 0f).Width + Px(4));
            _head.Bounds = new Rectangle(hx, top, headW, rowH);
            bool limit = _limit.Fraction >= 0;
            int lw = Draw.MeasureText(_limitText.Text, _limitText.Font, 0f).Width + Px(4);
            int barX = _head.Right + Px(7), barW = right - lw - Px(6) - barX;
            bool inlineLimit = limit && barW >= Px(30);
            _limit.Visible = _limitText.Visible = limit;
            if (inlineLimit)
            {
                _limit.Bounds = new Rectangle(barX, top + (rowH - Px(6)) / 2 + Px(1), barW, Px(6));
                _limitText.Bounds = new Rectangle(right - lw, top, lw, rowH);
            }
            else if (limit)
            {
                // At compact width a long stop shortcut and the heading leave
                // no room for the progress bar beside the heading. Keep it
                // visible below the detail instead of silently dropping it.
                _limit.Bounds = new Rectangle(x, top + shotH - Px(6), Math.Max(Px(30), right - x - lw - Px(7)), Px(6));
                _limitText.Bounds = new Rectangle(right - lw, top + shotH - Px(17), lw, Px(17));
            }
            _detail.Bounds = new Rectangle(x, top + rowH + Px(2),
                Math.Max(Px(20), right - x - (limit && !inlineLimit ? lw + Px(7) : 0)), Px(18));
            int y = top + shotH + pad;
            int noteW = W - pad * 2;
            int nh = _note.Text.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_note.Text, _note.Font, noteW) + Px(2);
            _note.Visible = nh > 0;
            _note.Bounds = new Rectangle(pad, y - Px(2), noteW, Math.Max(1, nh));
            if (nh > 0) y += nh + Px(4);
            if (ClientSize.Height != y)
            {
                ClientSize = new Size(W, y);
                if (HeightChanged != null) HeightChanged();
            }
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _shot.Photo != null) { _shot.Photo.Dispose(); _shot.Photo = null; }
            base.Dispose(disposing);
        }

        // The last photo (or the seconds left before the first one).
        internal sealed class ShotBox : ThemedControl
        {
            public Bitmap Photo;
            public int Count;
            public string Key;           // 3.5.1: the key that starts it, waited for

            public ShotBox() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }

            // The letters of the key, largest first: "Scroll Lock", the default
            // key, does not fit the box at the largest; a long combination
            // ("Ctrl + Shift + Alt + F10") goes on more than one line.
            private static readonly Font[] KeyFonts = { Fonts.Status, Fonts.Heading, Fonts.Caption, Fonts.Control };
            private static readonly Font[] KeyFontsWrapped = { Fonts.Control, Fonts.Eyebrow };

            // Where the key is drawn (`text`: its letters' box) and in which
            // letters: the largest that show it whole.
            internal Rectangle KeyCap(out Font font, out bool wrap, out Rectangle text)
            {
                int maxW = Math.Max(1, Width - Px(8)), maxH = Math.Max(1, Height - Px(4));
                int capH = Math.Min(maxH, Px(40)), side = Px(6);
                foreach (var f in KeyFonts)
                {
                    var ts = Draw.MeasureText(Key, f, 0f);
                    if (ts.Width + side * 2 > maxW || ts.Height > capH) continue;
                    font = f;
                    wrap = false;
                    int kw = Math.Min(maxW, Math.Max(Px(48), ts.Width + Px(22)));
                    var cap = new Rectangle((Width - kw) / 2, (Height - capH) / 2, kw, capH);
                    text = Rectangle.Inflate(cap, -side, 0);
                    return cap;
                }
                font = KeyFontsWrapped[KeyFontsWrapped.Length - 1];
                foreach (var f in KeyFontsWrapped)
                    if (Draw.MeasureWrappedHeight(Key, f, maxW - side * 2) + Px(6) <= maxH) { font = f; break; }
                wrap = true;
                int kh = Math.Min(maxH, Math.Max(capH, Draw.MeasureWrappedHeight(Key, font, maxW - side * 2) + Px(6)));
                var box = new Rectangle((Width - maxW) / 2, (Height - kh) / 2, maxW, kh);
                text = Rectangle.Inflate(box, -side, -Px(3));
                return box;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                if (Key != null)
                {
                    // The key to press, drawn as a key.
                    Font font;
                    bool wrap;
                    Rectangle text;
                    var cap = KeyCap(out font, out wrap, out text);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = Draw.Rounded(cap, Px(7)))
                    {
                        using (var b = new SolidBrush(T.Surface)) g.FillPath(b, path);
                        using (var p = new Pen(T.Accent, Px(2))) g.DrawPath(p, path);
                    }
                    Draw.Text(g, Key, font, T.Text, text, ContentAlignment.MiddleCenter, 0f, wrap);
                    return;
                }
                if (Count > 0)
                {
                    int d = Math.Min(Width, Height) - Px(4);
                    var ring = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = new Pen(T.Warning, Px(3))) g.DrawEllipse(p, ring);
                    Draw.Text(g, Count.ToString(), Fonts.Status, T.Warning, ring, ContentAlignment.MiddleCenter);
                    return;
                }
                using (var path = Draw.Rounded(box, Px(6)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(11, 15, 16))) g.FillPath(b, path);
                    if (Photo != null)
                    {
                        var state = g.Save();
                        g.SetClip(path);
                        double k = Math.Min(Width / (double)Photo.Width, Height / (double)Photo.Height);
                        int w = (int)Math.Round(Photo.Width * k), h = (int)Math.Round(Photo.Height * k);
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(Photo, new Rectangle((Width - w) / 2, (Height - h) / 2, w, h));
                        g.Restore(state);
                        var tag = "última foto";
                        var ts = Draw.MeasureText(tag, Fonts.Small, 0f);
                        var pill = new Rectangle(Px(4), Height - ts.Height - Px(4), ts.Width + Px(8), ts.Height);
                        using (var b = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(b, pill);
                        Draw.Text(g, tag, Fonts.Small, Color.White, pill, ContentAlignment.MiddleCenter);
                    }
                    else
                        Icons.Paint(g, Icons.Camera, new Rectangle((Width - Px(18)) / 2, (Height - Px(18)) / 2, Px(18), Px(18)), T.Muted);
                    using (var pen = new Pen(T.Border)) g.DrawPath(pen, path);
                }
            }
        }

        // Where it is between the start and the 20 minutes.
        internal sealed class LimitBar : ThemedControl
        {
            public double Fraction = -1;

            public LimitBar() { TabStop = false; }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                int r = Height / 2;
                Draw.FillRounded(g, box, r, T.Input);
                Draw.StrokeRounded(g, box, r, T.Divider, 1f);
                if (Fraction <= 0) return;
                int w = Math.Max(Height, (int)Math.Round((Width - 1) * Fraction));
                Draw.FillRounded(g, new Rectangle(0, 0, w, Height - 1), r, T.Danger);
            }
        }
    }
}
