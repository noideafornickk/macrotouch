using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // The rail on the left of the 3.0 window: the places (Controle,
    // Biblioteca, Fluxos), the settings topics and Ajuda, one icon each.
    //
    // Three ways of living, chosen in Janela > Barra lateral:
    // - "hover": 56 px of icons that open OVER the content, inside the
    //   window, once the mouse rests on them; they close when it leaves.
    //   Passing over on the way to the game does not open it, it never covers
    //   the game (a covered point stops a screen macro), and it does not open
    //   while a macro drives the mouse (CanOpen), since the macro's own
    //   pointer would pass over it;
    // - "pinned": always open, the window one rail wider to the left;
    // - "icons": never opens, the names in tooltips.
    public class RailBar : ThemedControl, ICutCheck
    {
        public class Entry
        {
            public string Key = "";
            public string Icon = "";
            public string Text = "";
            public bool Soon;          // "em breve"
            public bool Separator;
            public string Label = "";  // a separator's name, shown when open
        }

        public const int ClosedWidth = 56, OpenWidth = 208, HeaderHeight = 36;

        private readonly List<Entry> _entries = new List<Entry>();
        private string _mode = "hover";
        private string _selected = "";
        private bool _open;
        private bool _temporarilyCollapsed;
        private int _hover = -1;         // index into _entries, or FootIndex
        private const int FootIndex = -2;
        private int _navigationOffset, _wheelRest;
        private int _navigationHeight = -1, _navigationDpi = -1;
        private bool _scrollDragging;
        private int _scrollGrabY, _scrollGrabOffset;
        private readonly Timer _openTimer = new Timer { Interval = 200 };
        private readonly Timer _closeTimer = new Timer { Interval = 280 };
        private readonly ToolTip _tip = new ToolTip { InitialDelay = 250 };
        private string _tipText = "";

        public string Version = "";
        // False while a macro drives the real mouse: the rail stays shut.
        public Func<bool> CanOpen = delegate { return true; };
        // Whether the pointer is over the rail right now. The tests replace it:
        // they never move the real mouse.
        internal Func<bool> PointerInside;

        public event EventHandler<string> ItemClicked;
        public event EventHandler PinClicked;
        public event EventHandler OpenChanged;

        public RailBar()
        {
            // Reached with Tab like the rest of the window: ↑/↓ walk the items
            // and the foot, Enter or Space opens one. It was mouse only.
            TabStop = true;
            Cursor = Cursors.Default;
            PointerInside = delegate { return IsHandleCreated && RectangleToScreen(ClientRectangle).Contains(Control.MousePosition); };
            _openTimer.Tick += delegate { OpenTick(); };
            _closeTimer.Tick += delegate { CloseTick(); };
        }

        // The pointer rested: open, unless it left or a macro took the mouse
        // in the meantime.
        private void OpenTick()
        {
            _openTimer.Stop();
            if (_mode == "hover" && !_open && PointerInside() && CanOpen()) SetOpen(true);
        }

        private void CloseTick()
        {
            _closeTimer.Stop();
            if (_open && _mode == "hover" && !PointerInside()) SetOpen(false);
        }

        public void Add(string key, string icon, string text, bool soon)
        {
            _entries.Add(new Entry { Key = key, Icon = icon, Text = text, Soon = soon });
            Invalidate();
        }

        public void AddSeparator(string label)
        {
            _entries.Add(new Entry { Separator = true, Label = label ?? "" });
            Invalidate();
        }

        public IList<Entry> Entries { get { return _entries.AsReadOnly(); } }

        public string Mode
        {
            get { return _mode; }
            set
            {
                string v = value == "pinned" || value == "icons" ? value : "hover";
                if (v == _mode) return;
                _mode = v;
                _openTimer.Stop();
                _closeTimer.Stop();
                _open = false;
                Invalidate();
                if (OpenChanged != null) OpenChanged(this, EventArgs.Empty);
            }
        }

        public string Selected
        {
            get { return _selected; }
            set
            {
                string selected = value ?? "";
                if (_selected == selected) return;
                _selected = selected;
                RevealEntry(_entries.FindIndex(delegate(Entry en) { return !en.Separator && en.Key == _selected; }));
                Invalidate();
            }
        }

        public bool TemporarilyCollapsed
        {
            get { return _temporarilyCollapsed; }
            set
            {
                if (_temporarilyCollapsed == value) return;
                _temporarilyCollapsed = value;
                UpdateTip();
                Invalidate();
            }
        }

        // Open over the content (hover mode) right now.
        public bool IsOpen { get { return _open; } }

        // The names show: pinned, or open over the content.
        public bool Expanded { get { return _mode == "pinned" || (_mode == "hover" && _open); } }

        // Whether the open is still pending (the mouse arrived and has not
        // rested long enough yet).
        internal bool OpenPending { get { return _openTimer.Enabled; } }

        public void Collapse()
        {
            _openTimer.Stop();
            _closeTimer.Stop();
            if (_open) SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            Invalidate();
            if (OpenChanged != null) OpenChanged(this, EventArgs.Empty);
        }

        // While its edge slides (MainForm moves it), the rail stays laid out and
        // painted at the open width: the moving edge uncovers or covers the
        // names, nothing is squeezed into "Bibl…" on the way.
        private bool _sliding;
        internal bool Sliding { get { return _sliding; } set { if (_sliding == value) return; _sliding = value; Invalidate(); } }
        private int LayoutWidth { get { return _sliding ? Math.Max(Width, S(OpenWidth)) : Width; } }

        // Where the name starts. Over the content: exactly on the title bar's
        // own name (the bar sits at ClosedWidth and writes at 12). Pinned: after
        // the app's dot, the bar hiding its name.
        internal int TitleX { get { return _mode == "pinned" ? S(48) : S(ClosedWidth) + 12; } }

        // --- geometry -----------------------------------------------------

        private float U { get { return Dp.U(this); } }
        private int S(float v) { return (int)Math.Round(v * U); }

        private int FootHeight { get { return S(8 + 34 + 4 + 16 + 8); } }

        // The rectangle of every entry, top to bottom, for the current width.
        private Rectangle[] RawEntryRects()
        {
            var rects = new Rectangle[_entries.Count];
            int y = S(HeaderHeight + 8);
            int x = S(8), w = LayoutWidth - S(16);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (i > 0) y += S(2);
                var e = _entries[i];
                if (e.Separator)
                {
                    int h = S(e.Label.Length > 0 ? 18 : 9);
                    y += S(2);
                    rects[i] = new Rectangle(x, y, w, h);
                    y += h + S(2);
                }
                else
                {
                    rects[i] = new Rectangle(x, y, w, S(38));
                    y += S(38);
                }
            }
            return rects;
        }

        // The title and pin/version stay fixed. Only navigation scrolls on a
        // short/high-DPI monitor; row sizes and typography never shrink.
        private Rectangle NavigationArea
        {
            get
            {
                int top = S(HeaderHeight + 8);
                return new Rectangle(0, top, Width,
                    Math.Max(0, Height - FootHeight - S(4) - top));
            }
        }

        private int NavigationMaxOffset
        {
            get
            {
                var rects = RawEntryRects();
                return Math.Max(0, (rects.Length > 0 ? rects[rects.Length - 1].Bottom : 0) - NavigationArea.Bottom);
            }
        }

        internal int NavigationOffset
        {
            get { return _navigationOffset; }
            set
            {
                int offset = Math.Max(0, Math.Min(NavigationMaxOffset, value));
                if (offset == _navigationOffset) return;
                _navigationOffset = offset;
                _hover = -1;
                UpdateTip();
                Invalidate();
            }
        }

        private Rectangle[] EntryRects()
        {
            var rects = RawEntryRects();
            int offset = Math.Max(0, Math.Min(NavigationMaxOffset, _navigationOffset));
            for (int i = 0; i < rects.Length; i++) rects[i].Offset(0, -offset);
            return rects;
        }

        private void RevealEntry(int index)
        {
            if (index < 0 || index >= _entries.Count || NavigationArea.Height <= 0) return;
            var r = RawEntryRects()[index];
            var view = NavigationArea;
            if (r.Top - _navigationOffset < view.Top) NavigationOffset = r.Top - view.Top;
            else if (r.Bottom - _navigationOffset > view.Bottom) NavigationOffset = r.Bottom - view.Bottom;
        }

        private Rectangle NavigationScrollTrack
        {
            get
            {
                var view = NavigationArea;
                return new Rectangle(Width - S(6), view.Top, S(4), view.Height);
            }
        }

        private Rectangle NavigationScrollThumb
        {
            get
            {
                var track = NavigationScrollTrack;
                int total = Math.Max(1, track.Height + NavigationMaxOffset);
                int h = Math.Min(track.Height, Math.Max(S(24), track.Height * track.Height / total));
                int y = NavigationMaxOffset > 0 ? (track.Height - h) * _navigationOffset / NavigationMaxOffset : 0;
                return new Rectangle(track.X, track.Y + y, track.Width, h);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RefreshNavigationGeometry();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            RefreshNavigationGeometry();
        }

        private void RefreshNavigationGeometry()
        {
            int height = NavigationArea.Height, dpi = DeviceDpi;
            bool changed = height != _navigationHeight || dpi != _navigationDpi;
            _navigationHeight = height;
            _navigationDpi = dpi;
            NavigationOffset = _navigationOffset;
            // A hover tween changes only width: keep the person's scroll
            // position. A new vertical viewport or DPI must still reveal the
            // keyboard cursor (or selected page) after clamping the offset.
            if (!changed) return;
            if (Focused) RevealEntry(_cursor);
            else RevealEntry(_entries.FindIndex(delegate(Entry en) { return !en.Separator && en.Key == _selected; }));
        }

        // The height the rail needs to show every entry and its foot.
        public int NeededHeight
        {
            get
            {
                var rects = RawEntryRects();
                int bottom = rects.Length > 0 ? rects[rects.Length - 1].Bottom : S(HeaderHeight);
                return bottom + S(4) + FootHeight;
            }
        }

        private Rectangle FootButton()
        {
            return new Rectangle(S(8), Height - FootHeight + S(8), LayoutWidth - S(16), S(34));
        }

        private int HitTest(Point p)
        {
            if (_mode != "icons" && FootButton().Contains(p)) return FootIndex;
            if (!NavigationArea.Contains(p)) return -1;
            var rects = EntryRects();
            for (int i = 0; i < rects.Length; i++)
                if (!_entries[i].Separator && rects[i].Contains(p)) return i;
            return -1;
        }

        public string CutReport()
        {
            if (!Expanded) return null;
            var rects = EntryRects();
            for (int i = 0; i < rects.Length; i++)
            {
                var e = _entries[i];
                if (e.Separator) continue;
                int room = rects[i].Right - S(19 + 18 + 12) - (e.Soon ? SoonWidth() + S(12) : S(4));
                int need = Draw.MeasureText(e.Text, Fonts.NavBold, 0f).Width;
                if (need > room) return "item \"" + e.Text + "\" precisa de " + need + " px, tem " + room;
            }
            if (NavigationArea.Height < S(38)) return "a área de navegação não comporta um item inteiro";
            return null;
        }

        private int SoonWidth()
        {
            return Draw.MeasureText("EM BREVE", Fonts.Tiny, 0.6f).Width + S(12);
        }

        // --- mouse --------------------------------------------------------

        // Set by a click, cleared when the pointer leaves: the page that opens
        // grows the window under the pointer, and the small move that follows
        // opened the rail again over the page just chosen.
        private bool _clicked;

        protected override void OnMouseEnter(EventArgs e)
        {
            _closeTimer.Stop();
            if (_mode == "hover" && !_open && !_clicked && CanOpen()) { _openTimer.Stop(); _openTimer.Start(); }
            base.OnMouseEnter(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_scrollDragging)
            {
                var track = NavigationScrollTrack;
                int span = Math.Max(1, track.Height - NavigationScrollThumb.Height);
                NavigationOffset = _scrollGrabOffset + (e.Y - _scrollGrabY) * NavigationMaxOffset / span;
                base.OnMouseMove(e);
                return;
            }
            // Opens once the pointer RESTS: every move restarts the wait.
            if (_mode == "hover" && !_open && !_clicked && CanOpen()) { _openTimer.Stop(); _openTimer.Start(); }
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); UpdateTip(); }
            Cursor = h != -1 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _openTimer.Stop();
            _clicked = false;
            _hover = -1;
            UpdateTip();
            if (_open) { _closeTimer.Stop(); _closeTimer.Start(); }
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // A quick click lands before the rail opens and cancels the open.
            _openTimer.Stop();
            if (e.Button == MouseButtons.Left)
            {
                if (NavigationMaxOffset > 0 && NavigationScrollTrack.Contains(e.Location))
                {
                    var thumb = NavigationScrollThumb;
                    if (thumb.Contains(e.Location))
                    {
                        _scrollDragging = true;
                        _scrollGrabY = e.Y;
                        _scrollGrabOffset = NavigationOffset;
                        Capture = true;
                    }
                    else NavigationOffset += e.Y < thumb.Top ? -NavigationArea.Height : NavigationArea.Height;
                    base.OnMouseDown(e);
                    return;
                }
                if (e.Y < S(HeaderHeight))
                {
                    var f = FindForm();
                    var chrome = f as ChromeForm;
                    if (f != null && (chrome == null || chrome.CanDragWindow)) Native.BeginWindowDrag(f.Handle);
                    return;
                }
                int h = HitTest(e.Location);
                if (h == FootIndex) { if (PinClicked != null) PinClicked(this, EventArgs.Empty); }
                else if (h >= 0)
                {
                    string key = _entries[h].Key;
                    _clicked = true;
                    if (_mode == "hover") Collapse();
                    if (ItemClicked != null) ItemClicked(this, key);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _scrollDragging = false;
            if (Capture) Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            _scrollDragging = false;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (NavigationMaxOffset > 0)
            {
                _wheelRest += e.Delta * S(56);
                int move = _wheelRest / 120;
                _wheelRest -= move * 120;
                NavigationOffset -= move;
                Wheel.Handled(e);
            }
            base.OnMouseWheel(e);
        }

        // --- keyboard -----------------------------------------------------

        // Where the keyboard is: an entry's index, FootIndex for the foot's
        // button, or -1 before the rail first gets the focus.
        private int _cursor = -1;
        internal int KeyboardCursor { get { return _cursor; } }

        // The places the keyboard stops at, top to bottom.
        private List<int> Stops()
        {
            var list = new List<int>();
            for (int i = 0; i < _entries.Count; i++) if (!_entries[i].Separator) list.Add(i);
            if (_mode != "icons") list.Add(FootIndex);
            return list;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            // Starts on the page shown. The focus alone never opens the rail
            // over the content: the window gives it back to the rail after a
            // dialog or on start, and the names would cover the page for no
            // reason. The first arrow opens it (hover mode).
            _cursor = _entries.FindIndex(delegate(Entry en) { return !en.Separator && en.Key == _selected; });
            if (_cursor < 0) { var stops = Stops(); _cursor = stops.Count > 0 ? stops[0] : -1; }
            RevealEntry(_cursor);
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (_mode == "hover" && _open && !PointerInside()) SetOpen(false);
            base.OnLostFocus(e);
        }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || k == Keys.Enter || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var stops = Stops();
            int at = stops.IndexOf(_cursor);
            int to = at;
            if (e.KeyCode == Keys.Down) to = Math.Min(stops.Count - 1, at + 1);
            else if (e.KeyCode == Keys.Up) to = Math.Max(0, at - 1);
            else if (e.KeyCode == Keys.Home) to = 0;
            else if (e.KeyCode == Keys.End) to = stops.Count - 1;
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                if (!KeyRepeat && at >= 0) Activate(_cursor);
                base.OnKeyDown(e);
                return;
            }
            if (to != at && to >= 0 && stops.Count > 0)
            {
                _cursor = stops[to];
                RevealEntry(_cursor);
                if (_mode == "hover" && !_open && CanOpen()) SetOpen(true);
                Invalidate();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void Activate(int index)
        {
            if (index == FootIndex) { if (PinClicked != null) PinClicked(this, EventArgs.Empty); return; }
            if (index < 0 || index >= _entries.Count || _entries[index].Separator) return;
            string key = _entries[index].Key;
            if (_mode == "hover") Collapse();
            if (ItemClicked != null) ItemClicked(this, key);
        }

        // For the tests: the pointer arrives and rests, or leaves, or a click
        // lands on an entry or on the foot. They go through the same handlers
        // as the real mouse, so a test cannot pass on a copy of the logic.
        internal void SimulateEnter() { OnMouseEnter(EventArgs.Empty); }
        internal void SimulateLeave() { OnMouseLeave(EventArgs.Empty); }
        internal void SimulateClick(string key)
        {
            int i = _entries.FindIndex(delegate(Entry e) { return !e.Separator && e.Key == key; });
            if (i < 0) throw new ArgumentException("o trilho não tem a entrada " + key);
            RevealEntry(i);
            PressAt(EntryRects()[i]);
        }
        internal void SimulatePin() { PressAt(FootButton()); }
        internal void SimulateHover(string key)
        {
            int i = _entries.FindIndex(delegate(Entry e) { return !e.Separator && e.Key == key; });
            if (i < 0) throw new ArgumentException("o trilho não tem a entrada " + key);
            var r = EntryRects()[i];
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, r.X + r.Width / 2, r.Y + r.Height / 2, 0));
        }
        internal string TipShown { get { return _tip.GetToolTip(this); } }
        internal void SimulateMove() { OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, Width / 2, Height / 2, 0)); }
        private void PressAt(Rectangle r)
        {
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, r.X + r.Width / 2, r.Y + r.Height / 2, 0));
        }
        internal void FireOpenTimer() { if (_openTimer.Enabled) OpenTick(); }
        internal void FireCloseTimer() { if (_closeTimer.Enabled) CloseTick(); }

        private void UpdateTip()
        {
            string want = "";
            if (_hover == FootIndex)
                want = TemporarilyCollapsed
                    ? "Barra fixada, recolhida nesta largura para não cortar os controles. Abre ao passar o mouse. Clique para desafixar."
                    : _mode == "pinned" ? "Recolher: o trilho volta a abrir só ao passar o mouse" : "Manter o trilho aberto";
            else if (_mode == "icons" && _hover >= 0) want = _entries[_hover].Text + (_entries[_hover].Soon ? " (em breve)" : "");
            if (want == _tipText) return;
            _tipText = want;
            _tip.SetToolTip(this, want);
        }

        // --- paint --------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var form = FindForm() as ChromeForm;
            if (form != null && form.ArtBackground)
            {
                form.PaintGlass(g, this, null);
                using (var b = new SolidBrush(Color.FromArgb(214, T.TitleBar))) g.FillRectangle(b, ClientRectangle);
            }
            else using (var b = new SolidBrush(T.TitleBar)) g.FillRectangle(b, ClientRectangle);

            // The edge toward the content: from under the title row when the
            // rail sits beside it; the whole height when it lies over it.
            using (var p = new Pen(T.Divider))
                g.DrawLine(p, Width - 1, _open ? 0 : S(HeaderHeight), Width - 1, Height);
            if (_open)
                using (var p = new Pen(Color.FromArgb(60, 0, 0, 0))) g.DrawLine(p, Width - 2, 0, Width - 2, Height);

            bool names = Expanded || _sliding;

            // App identity, shared with the title bar (not a recording dot).
            int dot = S(20);
            int dx = S(18), dy = (S(HeaderHeight) - dot) / 2;
            AppBrand.Paint(g, new Rectangle(dx, dy, dot, dot));
            if (names)
            {
                // Over the content the name lies exactly on the title bar's own
                // (same font, colour and place), so opening and closing never
                // show it twice; pinned, the title bar hides its name.
                int tx = TitleX;
                Draw.Text(g, "MacroTouch", Fonts.Title, T.TextSecondary, new Rectangle(tx, 0, LayoutWidth - tx - S(8), S(HeaderHeight)), ContentAlignment.MiddleLeft);
            }

            var idle = Theme.Blend(T.Muted, T.Text, 0.25);
            var rects = EntryRects();
            var navState = g.Save();
            g.SetClip(NavigationArea);
            for (int i = 0; i < _entries.Count; i++)
            {
                var en = _entries[i];
                var r = rects[i];
                if (en.Separator)
                {
                    int cy = r.Y + r.Height / 2;
                    int lx = r.X + S(names ? 12 : 10);
                    using (var p = new Pen(T.Border)) g.DrawLine(p, lx, cy, r.Right - S(10), cy);
                    if (names && en.Label.Length > 0)
                    {
                        string lab = en.Label.ToUpperInvariant();
                        int lw = Draw.MeasureText(lab, Fonts.Tiny, 0.76f).Width;
                        using (var b = new SolidBrush(T.TitleBar)) g.FillRectangle(b, lx - S(1), r.Y, lw + S(9), r.Height);
                        Draw.Text(g, lab, Fonts.Tiny, T.Muted, new Rectangle(lx, r.Y, lw + S(4), r.Height), ContentAlignment.MiddleLeft, 0.76f, false);
                    }
                    continue;
                }
                bool on = en.Key == _selected;
                bool hov = i == _hover;
                var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
                if (on) Draw.FillRounded(g, box, S(9), T.Surface);
                else if (hov) Draw.FillRounded(g, box, S(9), Color.FromArgb(150, T.Surface));
                if (ShowsFocus && i == _cursor) Draw.StrokeRounded(g, box, S(9), Color.FromArgb(200, T.Accent), 1.5f);
                if (on) Draw.FillRounded(g, new Rectangle(r.X, r.Y + S(10), S(3), r.Height - S(20)), S(2), T.Accent);
                var col = on || hov ? T.Text : idle;
                int ic = S(18);
                int ix = r.X + S(11);
                Icons.Paint(g, en.Icon, new Rectangle(ix, r.Y + (r.Height - ic) / 2, ic, ic), col, on ? T.Surface : T.TitleBar);
                if (en.Soon && !names)
                {
                    int sd = S(6);
                    using (var b = new SolidBrush(T.Warning)) g.FillEllipse(b, r.X + S(20), r.Y + S(9), sd, sd);
                }
                if (names)
                {
                    int tx = ix + ic + S(12);
                    int right = r.Right - S(4);
                    if (en.Soon)
                    {
                        int sw = SoonWidth(), sh = S(18);
                        var sb = new Rectangle(r.Right - S(8) - sw, r.Y + (r.Height - sh) / 2, sw, sh);
                        Draw.StrokeRounded(g, sb, sh / 2, Color.FromArgb(110, T.Warning), 1f);
                        Draw.Text(g, "EM BREVE", Fonts.Tiny, T.Warning, sb, ContentAlignment.MiddleCenter, 0.6f, false);
                        right = sb.X - S(6);
                    }
                    Draw.Text(g, en.Text, on ? Fonts.NavBold : Fonts.Nav, col, new Rectangle(tx, r.Y, Math.Max(4, right - tx), r.Height), ContentAlignment.MiddleLeft);
                }
            }
            g.Restore(navState);
            if (NavigationMaxOffset > 0)
            {
                var track = NavigationScrollTrack;
                var thumb = NavigationScrollThumb;
                Draw.FillRounded(g, track, Math.Max(1, track.Width / 2), Color.FromArgb(65, T.Border));
                Draw.FillRounded(g, thumb, Math.Max(1, thumb.Width / 2), Theme.Blend(T.Border, T.Text, 0.2));
            }

            // The foot: pin (or unpin) and the version.
            int footTop = Height - FootHeight;
            using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, footTop, Width - 2, footTop);
            if (_mode != "icons")
            {
                var fb = FootButton();
                bool fh = _hover == FootIndex;
                if (fh) Draw.FillRounded(g, new Rectangle(fb.X, fb.Y, fb.Width - 1, fb.Height - 1), S(8), Color.FromArgb(150, T.Surface));
                if (ShowsFocus && _cursor == FootIndex)
                    Draw.StrokeRounded(g, new Rectangle(fb.X, fb.Y, fb.Width - 1, fb.Height - 1), S(8), Color.FromArgb(200, T.Accent), 1.5f);
                var fc = fh ? T.Text : T.Muted;
                int ic = S(16);
                bool pinned = _mode == "pinned" || TemporarilyCollapsed;
                Icons.Paint(g, pinned ? Icons.Left : Icons.Pin, new Rectangle(fb.X + S(12), fb.Y + (fb.Height - ic) / 2, ic, ic), fc);
                if (names)
                    Draw.Text(g, TemporarilyCollapsed ? "Desafixar" : pinned ? "Recolher" : "Manter aberta", Fonts.RailFoot, fc,
                        new Rectangle(fb.X + S(40), fb.Y, fb.Width - S(44), fb.Height), ContentAlignment.MiddleLeft);
                if (names && Version.Length > 0)
                    Draw.Text(g, "MacroTouch v" + Version, Fonts.Version, T.Muted,
                        new Rectangle(S(20), fb.Bottom + S(4), Width - S(28), S(16)), ContentAlignment.MiddleLeft);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _openTimer.Dispose();
                _closeTimer.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
