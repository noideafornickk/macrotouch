using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.5.15: a field that is a button (the macro a reaction runs, the one a
    // box runs): its icon, its name, what it has ("13 passos") and ⌄ when it
    // opens a list. A long name takes a second line instead of being cut
    // (what it has gives way first); the card asks HeightAt for its room.
    // 3.6: Sub: what it has, on a line of its own under the name.
    public class FieldButton : ThemedControl, ICutCheck
    {
        private string _icon = "", _caption = "", _hint = "", _sub = "";
        private bool _down;
        public bool MenuArrow;
        public bool GoesOn;           // 3.6: "›" in its place: it leads to another item
        public bool IconAccent;       // the icon in the accent's colour (where a reaction leads)
        private const int MaxLines = 2;

        public FieldButton()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(200, 30);
        }

        public string Icon { get { return _icon; } set { _icon = value ?? ""; Invalidate(); } }
        public string Caption { get { return _caption; } set { _caption = value ?? ""; Invalidate(); } }
        public string Hint { get { return _hint; } set { _hint = value ?? ""; Invalidate(); } }
        public string Sub { get { return _sub; } set { _sub = value ?? ""; Invalidate(); } }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        private int SubRoom { get { return _sub.Length > 0 ? S(16) : 0; } }
        private int Pad { get { return S(12); } }
        private int IconRoom { get { return _icon.Length > 0 ? S(16) + S(10) : 0; } }
        private int ArrowRoom { get { return MenuArrow || GoesOn ? S(12) + S(6) : 0; } }
        private int HintRoom { get { return _hint.Length > 0 ? Draw.MeasureText(_hint, Fonts.Small, 0f).Width + S(10) : 0; } }

        // The words' room at `width`, with or without what it has beside them.
        private int WordsRoom(int width, bool hint) { return Math.Max(S(20), width - Pad * 2 - IconRoom - ArrowRoom - (hint ? HintRoom : 0)); }
        private bool OneLine(int width, bool hint) { return Draw.MeasureText(_caption, Fonts.Control, 0f).Width + S(2) <= WordsRoom(width, hint); }

        // Its height at `width`: one line when the name fits (with its hint, or
        // without), else the lines the name needs (two at most).
        public int HeightAt(int width)
        {
            if (OneLine(width, true) || OneLine(width, false)) return _sub.Length > 0 ? S(44) : S(34);
            int h = Draw.MeasureWrappedHeight(_caption, Fonts.Control, WordsRoom(width, false));
            int line = Draw.MeasureText("Ag", Fonts.Control, 0f).Height;
            return Math.Min(S(16) + line * MaxLines, S(16) + h) + SubRoom;
        }

        public string CutReport()
        {
            if (_caption.Length == 0 || Width <= 0) return null;
            if (OneLine(Width, false)) return null;
            int need = Draw.MeasureWrappedHeight(_caption, Fonts.Control, WordsRoom(Width, false)) + S(14) + SubRoom;
            return need > Height + 1 ? "\"" + _caption + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var back = !Enabled ? Theme.Blend(T.Input, T.Surface, 0.5) : _down ? Theme.Darken(T.Input, 0.12) : T.Input;
            var fore = Enabled ? T.Text : Theme.Blend(T.Text, T.Background, 0.5);
            var soft = Theme.Blend(fore, back, 0.35);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, S(8), back);
            Draw.StrokeRounded(g, r, S(8), ShowsFocus ? Color.FromArgb(160, T.Accent) : Hover && Enabled ? Theme.Blend(T.Border, T.Text, 0.16) : T.Border, 1f);
            int x = Pad;
            if (_icon.Length > 0)
            {
                Icons.Paint(g, _icon, new Rectangle(x, (Height - S(16)) / 2, S(16), S(16)), _icon == Icons.Warning ? T.WarningInk : IconAccent && Enabled ? T.AccentInk : fore);
                x += IconRoom;
            }
            int right = Width - Pad;
            if (MenuArrow || GoesOn)
            {
                Icons.Paint(g, GoesOn ? Icons.Right : Icons.Chevron, new Rectangle(right - S(12) + S(2), (Height - S(12)) / 2 + (GoesOn ? 0 : S(1)), S(12), S(12)), soft);
                right -= ArrowRoom;
            }
            bool hint = _hint.Length > 0 && OneLine(Width, true);
            if (hint)
            {
                int hw = Draw.MeasureText(_hint, Fonts.Small, 0f).Width;
                Draw.Text(g, _hint, Fonts.Small, soft, new Rectangle(right - hw, 0, hw + S(2), Height), ContentAlignment.MiddleLeft);
                right -= HintRoom;
            }
            var words = new Rectangle(x, S(6), Math.Max(S(10), right - x), Height - S(12) - SubRoom);
            bool one = OneLine(Width, hint);
            if (one) Draw.Text(g, _caption, Fonts.Control, fore, SubRoom > 0 ? words : new Rectangle(x, 0, words.Width, Height), ContentAlignment.MiddleLeft);
            else Draw.Text(g, _caption, Fonts.Control, fore, words, ContentAlignment.MiddleLeft, 0f, true);
            if (SubRoom > 0) Draw.Text(g, _sub, Fonts.Small, soft, new Rectangle(x, words.Bottom - S(1), words.Width, SubRoom), ContentAlignment.MiddleLeft);
            base.OnPaint(e);
        }
    }
}
