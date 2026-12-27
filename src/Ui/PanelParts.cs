using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.6: the small parts of the flow's panel, shared by the reaction, the
    // stage, the flow's settings and the preview.

    // A few words that do something, in a line of text ("Mudar").
    public class LinkButton : ThemedControl
    {
        private string _caption = "";
        private bool _down;

        public LinkButton()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(48, 24);
        }

        public string Caption { get { return _caption; } set { _caption = value ?? ""; Invalidate(); } }
        // Its words start at its edge (it follows a line's text): no plate, underlined.
        public bool Flush;

        private int S(int v) { return LogicalToDeviceUnits(v); }
        public int NaturalWidth { get { return Draw.MeasureText(_caption, Fonts.SmallBold, 0f).Width + S(Flush ? 2 : 13); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            var ink = !Enabled ? Theme.Blend(T.Muted, T.Surface, 0.4) : Hover ? T.Text : T.AccentInk;
            if (Flush)
            {
                Draw.Text(g, _caption, Fonts.SmallBold, ink, new Rectangle(0, 0, Width, Height), ContentAlignment.MiddleLeft);
                if (Hover || ShowsFocus) using (var b = new SolidBrush(ShowsFocus ? T.Accent : ink)) g.FillRectangle(b, 0, Height - S(ShowsFocus ? 2 : 1), Width - S(2), S(ShowsFocus ? 2 : 1));
                return;
            }
            if (Hover || _down) Draw.FillRounded(g, box, S(6), _down ? Theme.Darken(T.Ghost, 0.08) : T.Ghost);
            if (ShowsFocus) Draw.StrokeRounded(g, box, S(6), Color.FromArgb(160, T.Accent), 1f);
            Draw.Text(g, _caption, Fonts.SmallBold, ink, box, ContentAlignment.MiddleCenter);
        }
    }

    // What is chosen above it, in one line: an icon, the words, and up to two
    // ways to change it. Long words take the lines they need.
    public class DetailLine : ThemedControl, ICutCheck, IRefit
    {
        public readonly LinkButton First = new LinkButton(), Second = new LinkButton();
        // How far it goes past its column, so that its buttons' words end there.
        public const int Outset = 6;
        private string _icon = "", _text = "";
        private bool _warn, _badge;

        public DetailLine()
        {
            TabStop = false;
            Controls.Add(First);
            Controls.Add(Second);
            Size = new Size(240, 24);
        }

        public string Words { get { return _text; } }

        // `badge`: the icon as the click is drawn on the photo.
        public void Set(string icon, bool badge, string text, bool warn, string first, string second)
        {
            _icon = icon ?? "";
            _badge = badge;
            _text = text ?? "";
            _warn = warn;
            AccessibleName = _text;
            First.Caption = first;
            Second.Caption = second;
            First.Visible = First.Caption.Length > 0;
            Second.Visible = Second.Caption.Length > 0;
            _first = First.Caption.Length > 0;
            _second = Second.Caption.Length > 0;
            Lay();
            Invalidate();
        }
        private bool _first, _second;   // Visible answers for the page too

        private int S(int v) { return LogicalToDeviceUnits(v); }
        private int IconRoom { get { return _icon.Length == 0 ? 0 : S(_badge ? 18 : 14) + S(8); } }

        private int WordsRoom(int width)
        {
            int ways = (_first ? First.NaturalWidth : 0) + (_second ? Second.NaturalWidth : 0);
            return Math.Max(S(40), width - IconRoom - (ways > 0 ? ways + S(2) : 0));
        }

        public int HeightAt(int width)
        {
            return Math.Max(S(24), Draw.MeasureWrappedHeight(_text, Fonts.Small, WordsRoom(width)) + S(6));
        }

        public string CutReport()
        {
            if (_text.Length == 0 || Width <= 0) return null;
            int need = HeightAt(Width);
            return need > Height + 1 ? "\"" + _text + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        private void Lay()
        {
            int x = Width, h = S(24), y = (Height - h) / 2;
            if (_second) { int w = Second.NaturalWidth; x -= w; Second.Bounds = new Rectangle(x, y, w, h); }
            if (_first) { int w = First.NaturalWidth; x -= w; First.Bounds = new Rectangle(x, y, w, h); }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (_icon.Length > 0)
            {
                if (_badge)
                {
                    var dot = new Rectangle(0, (Height - S(18)) / 2, S(18), S(18));
                    using (var b = new SolidBrush(T.AccentFill)) g.FillEllipse(b, dot);
                    Icons.Paint(g, _icon, Rectangle.Inflate(dot, -S(4), -S(4)), T.AccentText);
                }
                else Icons.Paint(g, _icon, new Rectangle(S(1), (Height - S(14)) / 2, S(14), S(14)), _warn ? T.WarningInk : T.TextSecondary);
            }
            Draw.Text(g, _text, Fonts.Small, _warn ? T.WarningInk : T.TextSecondary,
                      new Rectangle(IconRoom, 0, WordsRoom(Width), Height), ContentAlignment.MiddleLeft, 0f, true);
        }
    }

    // The pictures of a reaction, by number: which one is on show.
    public class NumberPills : ThemedControl
    {
        private int _count, _at, _over = -1;
        public event Action<int> Picked;

        public NumberPills()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTabList;
            Size = new Size(52, 20);
        }

        public int Count { get { return _count; } }
        public int At { get { return _at; } }

        public void Set(int count, int at)
        {
            _count = Math.Max(0, count);
            _at = Math.Max(0, Math.Min(_count - 1, at));
            AccessibleName = "Foto " + (_at + 1) + " de " + _count;
            Invalidate();
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        public int NaturalWidth { get { return _count == 0 ? 0 : _count * S(24) + (_count - 1) * S(4) + 1; } }
        private Rectangle Pill(int i) { return new Rectangle(i * (S(24) + S(4)), 0, S(24), Height - 1); }

        private int HitAt(Point p)
        {
            for (int i = 0; i < _count; i++) if (Pill(i).Contains(p)) return i;
            return -1;
        }

        private void Pick(int i) { if (i >= 0 && i < _count && i != _at && Picked != null) Picked(i); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != _over) { _over = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _over = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Focus(); Pick(HitAt(e.Location)); }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { Pick(_at + (e.KeyCode == Keys.Left ? -1 : 1)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            for (int i = 0; i < _count; i++)
            {
                var r = Pill(i);
                if (i == _at) Draw.FillRounded(g, r, S(6), T.Selected);
                else
                {
                    if (i == _over) Draw.FillRounded(g, r, S(6), T.Raised);
                    Draw.StrokeRounded(g, r, S(6), T.RaisedBorder, 1f);
                }
                if (i == _at && ShowsFocus) Draw.StrokeRounded(g, r, S(6), Color.FromArgb(190, T.Accent), 1.5f);
                Draw.Text(g, (i + 1).ToString(), Fonts.SmallBold, i == _at || i == _over ? T.Text : T.TextSecondary, r, ContentAlignment.MiddleCenter);
            }
        }
    }

    // A row that opens another part of the panel: its words, what is inside
    // it (or its state now, on the right) and "›".
    public class MoreRow : ThemedControl, ICutCheck
    {
        private string _icon = "", _caption = "", _hint = "", _sub = "", _state = "";
        private bool _down;

        public MoreRow()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(240, 32);
        }

        public string Icon { get { return _icon; } set { _icon = value ?? ""; Invalidate(); } }
        public string Caption { get { return _caption; } set { _caption = value ?? ""; Say(); } }
        public string Hint { get { return _hint; } set { _hint = value ?? ""; Say(); } }
        public string Sub { get { return _sub; } set { _sub = value ?? ""; Say(); } }
        public string State { get { return _state; } set { _state = value ?? ""; Say(); } }

        private void Say()
        {
            AccessibleName = _caption;
            AccessibleDescription = (_hint + " " + _sub + " " + _state).Trim();
            Invalidate();
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        // The words start at the panel's own margin: the pill under the mouse
        // goes past it on both sides.
        public const int Outset = 8;
        public int HeightNow { get { return _sub.Length > 0 ? S(42) : S(32); } }
        private int CaptionWidth { get { return Draw.MeasureText(_caption, Fonts.Control, 0f).Width; } }

        public string CutReport()
        {
            int need = S(Outset) * 2 + (_icon.Length > 0 ? S(23) : 0) + CaptionWidth + (_state.Length > 0 ? Draw.MeasureText(_state, Fonts.Small, 0f).Width + S(10) : 0) + S(20);
            return need > Width ? "\"" + _caption + "\" precisa de " + need + " px, tem " + Width : null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            if ((Hover || _down) && Enabled) Draw.FillRounded(g, box, S(8), _down ? Theme.Darken(T.Ghost, 0.08) : T.Ghost);
            if (ShowsFocus) Draw.StrokeRounded(g, box, S(8), Color.FromArgb(160, T.Accent), 1f);
            Color off = Theme.Blend(T.Muted, T.Surface, 0.4), ink = Enabled ? T.Text : off, second = Enabled ? T.TextSecondary : off, about = Enabled ? T.Muted : off;
            int x = S(Outset), right = Width - S(Outset);
            Icons.Paint(g, Icons.Right, new Rectangle(right - S(13), (Height - S(13)) / 2, S(13), S(13)), second);
            right -= S(20);
            if (_icon.Length > 0)
            {
                Icons.Paint(g, _icon, new Rectangle(x, (Height - S(15)) / 2, S(15), S(15)), second);
                x += S(23);
            }
            if (_state.Length > 0)
            {
                int w = Draw.MeasureText(_state, Fonts.Small, 0f).Width + S(2);
                Draw.Text(g, _state, Fonts.Small, second, new Rectangle(right - w, 0, w + S(2), Height), ContentAlignment.MiddleLeft);
                right -= w + S(10);
            }
            int room = Math.Max(S(20), right - x);
            if (_sub.Length > 0)
            {
                Draw.Text(g, _caption, Fonts.Control, ink, new Rectangle(x, S(3), room, S(19)), ContentAlignment.MiddleLeft);
                Draw.Text(g, _sub, Fonts.Small, about, new Rectangle(x, S(21), room, S(17)), ContentAlignment.MiddleLeft);
                return;
            }
            int cw = CaptionWidth;
            Draw.Text(g, _caption, Fonts.Control, ink, new Rectangle(x, 0, room, Height), ContentAlignment.MiddleLeft);
            // What is inside gives way first, whole.
            if (_hint.Length > 0 && cw + S(9) + Draw.MeasureText(_hint, Fonts.Small, 0f).Width <= room)
                Draw.Text(g, _hint, Fonts.Small, about, new Rectangle(x + cw + S(9), 0, room - cw - S(9), Height), ContentAlignment.MiddleLeft);
        }
    }

    // A setting in one line: what it is, a word about it under, and its
    // control on the right. Locked: the control does not answer here, and a
    // press on it says why.
    public class SettingLine : ThemedControl, ICutCheck, IRefit
    {
        public readonly Control Value;
        // The rest of it, in another place: right after the hint.
        public readonly LinkButton Way = new LinkButton { Visible = false };
        private bool _way;
        private readonly int _valueW, _valueH;
        private string _caption = "", _hint = "", _locked = "";
        public event Action<string> Told;

        public SettingLine(Control value, int width, int height, string caption, string hint)
        {
            Value = value;
            _valueW = width;
            _valueH = height;
            TabStop = false;
            Controls.Add(value);
            Controls.Add(Way);
            Caption = caption;
            Hint = hint;
        }

        // `words`: what its button says ("" none); `said`: the same, whole.
        public void SetWay(string words, string said)
        {
            _way = !string.IsNullOrEmpty(words);
            Way.Caption = words ?? "";
            Way.AccessibleName = said ?? "";
            Way.Visible = _way;
            Place();
        }

        public string Caption
        {
            get { return _caption; }
            set { _caption = value ?? ""; Value.AccessibleName = _caption; Invalidate(); }
        }
        public string Hint
        {
            get { return _hint; }
            set { _hint = value ?? ""; Value.AccessibleDescription = _hint; Invalidate(); }
        }
        public string Locked
        {
            get { return _locked; }
            set { _locked = value ?? ""; Value.Enabled = _locked.Length == 0; }
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        private int Room(int width) { return Math.Max(S(60), width - S(_valueW) - S(10)); }
        private int CaptionHeight(int width) { return Math.Max(S(18), Draw.MeasureWrappedHeight(_caption, Fonts.Control, Room(width))); }
        private int HintHeight(int width) { return _hint.Length == 0 ? 0 : Math.Max(S(16), Draw.MeasureWrappedHeight(_hint, Fonts.Small, Room(width))); }
        private int HintWidth { get { return _hint.Length == 0 ? 0 : Draw.MeasureText(_hint, Fonts.Small, 0f).Width; } }
        private bool WayBeside(int width) { return HintWidth + S(8) + Way.NaturalWidth <= Room(width); }
        private int WayHeight(int width) { return _way && !WayBeside(width) ? S(18) : 0; }
        public int HeightAt(int width) { return Math.Max(S(_valueH), CaptionHeight(width) + HintHeight(width) + WayHeight(width) + S(1)); }

        public string CutReport()
        {
            int need = Width <= 0 ? 0 : HeightAt(Width);
            return need > Height + 1 ? "\"" + _caption + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }
        public void Refit() { Place(); }

        private void Place()
        {
            Value.Bounds = new Rectangle(Width - S(_valueW), (Height - S(_valueH)) / 2, S(_valueW), S(_valueH));
            if (!_way) return;
            int ch = CaptionHeight(Width), hh = HintHeight(Width), wh = WayHeight(Width), y = (Height - ch - hh - wh) / 2 + ch;
            Way.Bounds = wh > 0 ? new Rectangle(0, y + hh, Way.NaturalWidth, S(18))
                                : new Rectangle(HintWidth + S(8), y - S(1), Way.NaturalWidth, S(18));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !ClientRectangle.Contains(e.Location)) return;
            var toggle = Value as ToggleSwitch;
            if (_locked.Length > 0) { if (Told != null && (toggle != null || Value.Bounds.Contains(e.Location))) Told(_locked); }
            else if (toggle != null) { toggle.Focus(); toggle.Checked = !toggle.Checked; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int room = Room(Width), ch = CaptionHeight(Width), hh = HintHeight(Width), y = (Height - ch - hh - WayHeight(Width)) / 2;
            Draw.Text(g, _caption, Fonts.Control, T.Text, new Rectangle(0, y, room, ch), hh > 0 ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft, 0f, true);
            if (hh > 0) Draw.Text(g, _hint, Fonts.Small, T.Muted, new Rectangle(0, y + ch, room, hh), ContentAlignment.TopLeft, 0f, true);
        }
    }
}
