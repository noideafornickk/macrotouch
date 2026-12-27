using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public enum ButtonRole { Neutral, Accent, Danger, Ghost, DangerOutline, Success }

    // A flat, rounded button with a vector icon, a caption and an optional
    // hint on the right (used for the hotkey name). Owner-drawn so it can mix
    // an icon with two text styles, and painted over whatever is behind it.
    public class IconButton : ThemedControl
    {
        // Passive game toolbars keep foreground on the target. Ordinary app
        // buttons retain keyboard focus behavior by default.
        public bool FocusOnMouseDown = true;
        private string _icon = "";
        private string _glyph = "";
        private string _caption = "";
        private string _hint = "";
        private ButtonRole _role = ButtonRole.Neutral;
        private bool _down;

        public int CornerRadius = 8;
        public const int SidePadding = 14;   // left and right inset of icon, caption and hint
        // 3.6: its own inset, and its words in the middle: buttons side by side
        // that share a line.
        public int Inset = SidePadding;
        public bool Middle;
        // The caption's font. The 3.0 window has quieter buttons (the
        // "Rodar outro junto" row, the header actions) that use a smaller one.
        public Font CaptionFont = Fonts.Caption;

        public IconButton()
        {
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Size = new Size(140, 40);
            TabStop = true;
        }

        // Every click counts, however fast (the editor's ↑/↓, which move a step
        // one place per click): the second of two quick clicks was taken for a
        // double click and lost. Not for the rest: a double click on Rodar
        // would start and stop at once.
        public bool EveryClickCounts
        {
            get { return !GetStyle(ControlStyles.StandardDoubleClick); }
            set { SetStyle(ControlStyles.StandardDoubleClick, !value); }
        }

        public string Icon { get { return _icon; } set { _icon = value ?? ""; Invalidate(); } }
        public string Glyph { get { return _glyph; } set { _glyph = value ?? ""; Invalidate(); } }
        public string Caption { get { return _caption; } set { _caption = value ?? ""; Invalidate(); } }
        public string Hint { get { return _hint; } set { _hint = value ?? ""; Invalidate(); } }
        // 3.6: the hint in a small box, as a key ("tecla Pause").
        private bool _hintBox;
        public bool HintBox { get { return _hintBox; } set { _hintBox = value; Invalidate(); } }
        private Font HintFont { get { return _hintBox ? Fonts.SmallBold : Fonts.Small; } }
        private int HintPad { get { return _hintBox ? 7 : 0; } }
        // 3.5.15: a button that opens a menu says so with a chevron at its end.
        private bool _menuArrow;
        public bool MenuArrow { get { return _menuArrow; } set { _menuArrow = value; Invalidate(); } }
        private const int ArrowW = 12, ArrowGap = 6;
        private int ArrowRoom { get { return _menuArrow ? ArrowW + ArrowGap : 0; } }
        public ButtonRole Role { get { return _role; } set { _role = value; Invalidate(); } }
        protected bool Pressed { get { return _down; } }
        // 3.6: a neutral button standing for what is on show now ("Ajustes"
        // with the flow's settings in the panel).
        private bool _on;
        public bool On { get { return _on; } set { if (_on == value) return; _on = value; Invalidate(); } }

        protected override void OnMouseLeave(EventArgs e) { _down = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; if (FocusOnMouseDown) Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // A key still held from before this button had the focus arrives
            // as repeats only (KeyRepeat). Enter or Space chosen in a key field
            // and held a moment answered "Usar mesmo assim" of the question
            // that followed, unread.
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

            Color back, fore, border;
            bool paintBack = true;
            switch (_role)
            {
                case ButtonRole.Accent: back = T.AccentFill; fore = T.AccentText; border = Color.Empty; break;
                case ButtonRole.Success: back = T.Success; fore = Theme.On(T.Success); border = Color.Empty; break;
                case ButtonRole.Danger: back = T.DangerFill; fore = Color.White; border = Color.Empty; break;
                case ButtonRole.Ghost: back = T.Ghost; fore = T.TextSecondary; border = Color.Empty; paintBack = Hover || _down; break;
                case ButtonRole.DangerOutline: back = T.Raised; fore = T.DangerInk; border = Color.FromArgb(140, T.Danger); break;
                default: back = _on ? T.Selected : T.Raised; fore = T.Text; border = _on ? Color.Empty : T.RaisedBorder; break;
            }

            if (!Enabled)
            {
                back = Theme.Blend(back, T.Background, 0.55);
                fore = Theme.Blend(fore, T.Background, 0.5);
                if (border != Color.Empty) border = Theme.Blend(border, T.Background, 0.5);
            }
            else if (_down) back = Theme.Darken(back, 0.12);
            else if (Hover)
            {
                // Filled buttons go away from the words on them, never towards.
                if (_role == ButtonRole.Neutral || _role == ButtonRole.DangerOutline) back = T.IsDark ? Theme.Lighten(back, 0.045) : T.SurfaceHover;
                else if (_role == ButtonRole.Accent) back = T.AccentFillHover;
                else if (_role != ButtonRole.Ghost) back = Theme.Luminance(fore) > 0.5 ? Theme.Darken(back, 0.11) : Theme.Lighten(back, 0.11);
            }
            if (_role == ButtonRole.Ghost && (Hover || (Focused && ShowFocusCues))) fore = T.Text;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            // 3.5.16 (I14): an icon alone straight on the window's photo, on a
            // plate of its own (a shadow did not carry a thin icon on a bright photo).
            bool bare = _role == ButtonRole.Ghost && !paintBack && string.IsNullOrEmpty(_caption) && Draw.OnPhoto(this);
            if (bare)
            {
                Draw.FillRounded(g, rect, CornerRadius, Color.FromArgb(205, T.Surface));
                Draw.StrokeRounded(g, rect, CornerRadius, Color.FromArgb(150, T.Border), 1f);
            }
            if (paintBack) Draw.FillRounded(g, rect, CornerRadius, back);
            if (border != Color.Empty) Draw.StrokeRounded(g, rect, CornerRadius, border, 1f);
            if (Focused && ShowFocusCues)
            {
                // Seen on every role: around a filled accent button the accent
                // ring vanished, and a ghost button had only a brighter text.
                if (_role == ButtonRole.Accent || _role == ButtonRole.Danger || _role == ButtonRole.Success)
                    Draw.StrokeRounded(g, new Rectangle(2, 2, Width - 5, Height - 5), Math.Max(2, CornerRadius - 2), Color.FromArgb(210, fore), 1f);
                else
                    Draw.StrokeRounded(g, rect, CornerRadius, Color.FromArgb(160, T.Accent), 1f);
            }

            var hintColor = Theme.Blend(fore, back, _role == ButtonRole.Ghost ? 0f : 0.35f);
            // 3.5.15 (I14): a ghost button straight on the window's photo: its words
            // and icon with a soft shadow (grey on a bright photo did not read).
            bool onPhoto = _role == ButtonRole.Ghost && !paintBack && !bare && Draw.OnPhoto(this);
            bool hasCaption = !string.IsNullOrEmpty(_caption);
            int x = Inset, slack = 0;

            // The caption is never the part that gives way. When icon, caption
            // and hint do not fit together, the hint goes first, then the
            // icon, and only then is the text ellipsized (last resort).
            bool showIcon = !string.IsNullOrEmpty(_icon) || !string.IsNullOrEmpty(_glyph);
            bool showHint = !string.IsNullOrEmpty(_hint);
            var glyphFont = hasCaption ? MacroTouch.Glyph.Font : Fonts.Glyph;
            if (hasCaption)
            {
                int iconW = !string.IsNullOrEmpty(_icon) ? 16 + 10
                          : !string.IsNullOrEmpty(_glyph) ? Draw.Measure(g, _glyph, glyphFont).Width + 10 : 0;
                int hintW = showHint ? Draw.Measure(g, _hint, HintFont).Width + HintPad * 2 + 10 : 0;
                int captionW = Draw.Measure(g, _caption, CaptionFont).Width;
                Arrange(Width - Inset * 2 - ArrowRoom, captionW, iconW, hintW, out showIcon, out showHint);
                if (Middle && !showHint) slack = Math.Max(0, (Width - Inset * 2 - ArrowRoom - captionW - (showIcon ? iconW : 0)) / 2);
                x += slack;
            }

            if (showIcon && !string.IsNullOrEmpty(_icon))
            {
                int ix = hasCaption ? x : (Width - 16 - ArrowRoom) / 2;
                // Removal has a consistent visual cue without turning the
                // whole caption, hover or button into a destructive action.
                // A filled Danger button keeps its white icon: red on that
                // red surface would disappear. Disabled icons stay subdued.
                Color iconFore = fore;
                // 3.6: the same for recording, on the buttons that are not filled.
                if ((_icon == Icons.Trash && _role != ButtonRole.Danger) || (_icon == Icons.Record && (_role == ButtonRole.Neutral || _role == ButtonRole.Ghost)))
                    iconFore = Enabled ? T.Danger : Theme.Blend(T.Danger, T.Background, 0.5);
                if (onPhoto) Icons.Paint(g, _icon, Draw.ShadeAt(this, new Rectangle(ix, (Height - 16) / 2, 16, 16)), Draw.ShadeOf(T));
                Icons.Paint(g, _icon, new Rectangle(ix, (Height - 16) / 2, 16, 16), iconFore);
                x += 16 + 10;
            }
            else if (showIcon && !string.IsNullOrEmpty(_glyph))
            {
                var gs = Draw.Measure(g, _glyph, glyphFont);
                int gx = hasCaption ? x : (Width - gs.Width) / 2;
                Draw.Text(g, _glyph, glyphFont, fore, new Rectangle(gx, 0, gs.Width + 2, Height), ContentAlignment.MiddleLeft);
                x += gs.Width + 10;
            }
            if (hasCaption)
            {
                int right = Width - Inset - ArrowRoom;
                if (showHint) right -= Draw.Measure(g, _hint, HintFont).Width + HintPad * 2 + 10;
                if (onPhoto) Draw.ArtShade(g, this, T, _caption, CaptionFont, new Rectangle(x, 0, Math.Max(10, right - x), Height), ContentAlignment.MiddleLeft, 0f, false);
                Draw.Text(g, _caption, CaptionFont, fore, new Rectangle(x, 0, Math.Max(10, right - x), Height), ContentAlignment.MiddleLeft);
            }
            if (showHint)
            {
                var hs = Draw.Measure(g, _hint, HintFont);
                int hx = Width - hs.Width - HintPad - Inset - ArrowRoom;
                if (_hintBox)
                {
                    int bh = Math.Min(Height - 8, hs.Height + 4);
                    Draw.FillRounded(g, new Rectangle(hx - HintPad, (Height - bh) / 2, hs.Width + HintPad * 2, bh), 5, Color.FromArgb(56, 0, 0, 0));
                }
                Draw.Text(g, _hint, HintFont, _hintBox ? fore : hintColor, new Rectangle(hx, 0, hs.Width + 2, Height), ContentAlignment.MiddleLeft);
            }
            if (_menuArrow)
                Icons.Paint(g, Icons.Chevron, new Rectangle(Width - Inset - slack + 2 - ArrowW, (Height - ArrowW) / 2 + 1, ArrowW, ArrowW), hasCaption ? hintColor : fore);
            base.OnPaint(e);
        }

        // Pure so it can be regression-tested without painting. `room` is the
        // width left after both side paddings; the widths already include the
        // 10 px gap each part keeps from the caption. Two pixels of slack
        // absorb the rounding between measuring and drawing.
        internal static void Arrange(int room, int captionW, int iconW, int hintW, out bool showIcon, out bool showHint)
        {
            showIcon = iconW > 0;
            showHint = hintW > 0;
            if (captionW + iconW + hintW + 2 <= room) return;
            showHint = false;
            if (captionW + iconW + 2 <= room) return;
            showIcon = false;
        }

        // How much the caption really has: the width a layout must give this
        // button so its text is complete even after the hint and the icon gave
        // way. Layout tests compare Width against this.
        public virtual int MinimumWidthForCaption
        {
            get
            {
                if (string.IsNullOrEmpty(_caption)) return 0;   // icon-only: nothing to cut
                return Draw.MeasureText(_caption, CaptionFont, 0f).Width + Inset * 2 + 2 + ArrowRoom;
            }
        }

        // The width at which nothing gives way: the icon and the whole
        // caption, side by side (no hint). For layouts with room to spare.
        public static int WidthFor(string icon, string caption)
        {
            int w = SidePadding * 2 + 2;
            if (!string.IsNullOrEmpty(caption)) w += Draw.MeasureText(caption, Fonts.Caption, 0f).Width;
            if (!string.IsNullOrEmpty(icon)) w += 16 + (string.IsNullOrEmpty(caption) ? 0 : 10);
            return w;
        }

        // The width this button asks in its own caption font
        // (WidthForIconAndCaption measures the caption in Fonts.Caption, bigger
        // than the Fonts.Control most buttons use): the icon, its gap and the
        // whole caption. For rows with no room to spare.
        public int NaturalWidth { get { return MinimumWidthForCaption + (string.IsNullOrEmpty(_icon) ? 0 : 16 + 10); } }

        // The same, with its hint.
        public int WidthWithHint { get { return NaturalWidth + (_hint.Length == 0 ? 0 : Draw.MeasureText(_hint, HintFont, 0f).Width + HintPad * 2 + 10); } }

        public int WidthForIconAndCaption
        {
            get
            {
                // As OnPaint decides: the drawn icon first, else the glyph.
                if (!string.IsNullOrEmpty(_icon) || string.IsNullOrEmpty(_glyph)) return WidthFor(_icon, _caption);
                bool captioned = !string.IsNullOrEmpty(_caption);
                var font = captioned ? MacroTouch.Glyph.Font : Fonts.Glyph;
                return WidthFor(null, _caption) + Draw.MeasureText(_glyph, font, 0f).Width + (captioned ? 10 : 0);
            }
        }
    }
}
