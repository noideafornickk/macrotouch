using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Owner-drawn control kit. Stock WinForms controls carry the Windows 7
    // look (white dropdown arrows, square check boxes, grey trackbars) that
    // no theme can reach; these draw themselves from the Theme tokens.

    // 3.6: six sizes for the whole app (12, 13, 14, 16, 20 and 28 px, in
    // points), nothing under 12 px but on the map seen from afar. Bold only
    // for names and titles; what is pressed or read as a label is Semibold.
    public static class Fonts
    {
        private const string Face = "Segoe UI", Half = "Segoe UI Semibold";
        private const float Px12 = 9f, Px13 = 9.75f, Px14 = 10.5f, Px16 = 12f, Px20 = 15f, Px28 = 21f;

        public static readonly Font Body = new Font(Face, Px13);
        public static readonly Font BodyBold = new Font(Half, Px13);   // 3.3.3: the questions' **marked** words
        public static readonly Font Small = new Font(Face, Px12);
        public static readonly Font SmallBold = new Font(Half, Px12);
        public static readonly Font Eyebrow = new Font(Half, Px12);
        public static readonly Font Control = new Font(Half, Px13);
        public static readonly Font Caption = new Font(Half, Px14);
        public static readonly Font Title = new Font(Face, Px13, FontStyle.Bold);
        public static readonly Font Status = new Font(Face, Px20, FontStyle.Bold);
        public static readonly Font Heading = new Font(Face, Px16, FontStyle.Bold);
        public static readonly Font PageTitle = new Font(Face, Px20, FontStyle.Bold);
        public static readonly Font Glyph = new Font("Segoe MDL2 Assets", 11f);
        public static readonly Font GlyphSmall = new Font("Segoe MDL2 Assets", 9f);
        public static readonly Font Dot = new Font(Face, Px14);
        public static readonly Font Nav = new Font(Face, Px13);
        public static readonly Font NavBold = new Font(Half, Px13);
        public static readonly Font RailFoot = new Font(Face, Px13);
        public static readonly Font Tiny = new Font(Half, Px12);
        public static readonly Font Version = new Font(Face, Px12);
        public static readonly Font Hero = new Font(Face, Px20, FontStyle.Bold);
        public static readonly Font Page = new Font(Face, Px20, FontStyle.Bold);
        public static readonly Font Play = new Font(Face, Px16, FontStyle.Bold);
        public static readonly Font PlayHint = new Font(Half, Px12);
        public static readonly Font Tile = new Font(Half, Px13);
        public static readonly Font StatusLine = new Font(Half, Px14);
        public static readonly Font Info = new Font(Face, Px12);
        public static readonly Font Semi = new Font(Half, Px13);
        public static readonly Font SemiValue = new Font(Half, Px13);
        public static readonly Font Chip = new Font(Face, Px12);
        public static readonly Font Capsule = new Font(Face, Px12);
        public static readonly Font SlotName = new Font(Face, Px13, FontStyle.Bold);
        public static readonly Font Where = new Font(Face, Px12);
        public static readonly Font Tab = new Font(Half, Px13);
        // Names on the map and in lists; the count before a recording.
        public static readonly Font Name = new Font(Face, Px14, FontStyle.Bold);
        public static readonly Font Big = new Font(Face, Px28, FontStyle.Bold);
        // The paragraph of a page that has nothing yet.
        public static readonly Font Lead = new Font(Face, Px14);

        // The app's own fonts (these and the glyph ones): the ones Draw puts
        // in the window's scale. A control's Font is WinForms' to rescale.
        internal static HashSet<Font> All()
        {
            // By the instance: Font equals by value, and a control's own font
            // of the same family and size passed for one of these.
            var set = new HashSet<Font>(new ByInstance());
            foreach (var type in new[] { typeof(Fonts), typeof(MacroTouch.Glyph) })
                foreach (var f in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                    if (f.FieldType == typeof(Font)) set.Add((Font)f.GetValue(null));
            return set;
        }

        private static HashSet<Font> _own;

        internal static bool IsOwn(Font f)
        {
            if (f == null) return false;
            if (_own == null) _own = All();
            return _own.Contains(f);
        }

        internal sealed class ByInstance : IEqualityComparer<Font>
        {
            public bool Equals(Font a, Font b) { return ReferenceEquals(a, b); }
            public int GetHashCode(Font f) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(f); }
        }
    }

    // Text goes through GDI+ with grayscale anti-aliasing: it matches the
    // lighter weight the design was drawn in, and it can space letters,
    // which the classic GDI path cannot.
    public static class Draw
    {
        private static readonly Bitmap MeasureSurface = new Bitmap(1, 1);
        private static readonly Graphics MeasureGraphics = Graphics.FromImage(MeasureSurface);

        // Text in the window's scale, not the system's. A point size becomes
        // pixels at the scale Windows had when the app started; on a monitor
        // of another scale, or with the scale changed while the app runs, the
        // boxes (Px, DeviceDpi) followed the window and the app's own fonts did
        // not (seen live: 100% text in 125% boxes; the other way, text cut).
        // TextScale = window DPI / system DPI, set by the main window; the
        // app's fonts are drawn and measured at it, alike. A control's Font,
        // which WinForms rescales on its own, is left as it is.
        private static float _textScale = 1f;
        private static readonly Dictionary<Font, Font> ScaledFonts = new Dictionary<Font, Font>(new Fonts.ByInstance());
        private static HashSet<Font> _ownFonts;

        public static float TextScale
        {
            get { return _textScale; }
            set
            {
                float v = value <= 0f || Math.Abs(value - 1f) < 0.01f ? 1f : value;
                lock (ScaledFonts)
                {
                    if (Math.Abs(v - _textScale) < 0.001f) return;
                    _textScale = v;
                    foreach (var f in ScaledFonts.Values) f.Dispose();
                    ScaledFonts.Clear();
                }
            }
        }

        // The scale Windows turns points into pixels at, for this whole run.
        public static float SystemDpi { get { lock (MeasureGraphics) return MeasureGraphics.DpiX; } }

        internal static Font Scaled(Font f)
        {
            if (f == null) return f;
            lock (ScaledFonts)
            {
                if (_textScale == 1f) return f;
                if (_ownFonts == null) _ownFonts = Fonts.All();
                if (!_ownFonts.Contains(f)) return f;
                Font s;
                if (!ScaledFonts.TryGetValue(f, out s))
                {
                    s = new Font(f.FontFamily, f.SizeInPoints * _textScale, f.Style, GraphicsUnit.Point);
                    ScaledFonts[f] = s;
                }
                return s;
            }
        }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0 || r.Width <= 0 || r.Height <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            // Clamp instead of giving up: a 20 px toggle asking for a 10 px radius
            // on a 19 px path must still come out as a pill, not a box.
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static StringAlignment H(ContentAlignment a)
        {
            switch (a)
            {
                case ContentAlignment.TopCenter: case ContentAlignment.MiddleCenter: case ContentAlignment.BottomCenter: return StringAlignment.Center;
                case ContentAlignment.TopRight: case ContentAlignment.MiddleRight: case ContentAlignment.BottomRight: return StringAlignment.Far;
                default: return StringAlignment.Near;
            }
        }

        private static StringAlignment V(ContentAlignment a)
        {
            switch (a)
            {
                case ContentAlignment.MiddleLeft: case ContentAlignment.MiddleCenter: case ContentAlignment.MiddleRight: return StringAlignment.Center;
                case ContentAlignment.BottomLeft: case ContentAlignment.BottomCenter: case ContentAlignment.BottomRight: return StringAlignment.Far;
                default: return StringAlignment.Near;
            }
        }

        private static StringFormat Format(ContentAlignment a, bool wrap)
        {
            var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = H(a);
            sf.LineAlignment = V(a);
            sf.Trimming = StringTrimming.EllipsisCharacter;
            // LineLimit keeps whole lines only, which is what makes the
            // trimming above visible: a text longer than its box ends in an
            // ellipsis instead of having its last line sliced horizontally.
            if (wrap) sf.FormatFlags |= StringFormatFlags.LineLimit;
            else
            {
                // One line is drawn whole even in a box a little lower than it:
                // with the limit, a box one pixel short showed nothing at all.
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                sf.FormatFlags &= ~StringFormatFlags.LineLimit;
            }
            return sf;
        }

        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, ContentAlignment a)
        {
            Text(g, s, f, c, r, a, 0f, false);
        }

        // 3.5.15 (I14): whether `c` is painted over the window's photo itself:
        // the window shows one and no card, note or side pane is under `c`.
        public static bool OnPhoto(Control c)
        {
            var form = c == null ? null : c.FindForm() as ChromeForm;
            if (form == null || !form.ArtBackground) return false;
            for (var p = c.Parent; p != null && p != form; p = p.Parent)
                if (p is Card || p is NoteBox || p is SidePane || p is IPlate) return false;
            return true;
        }

        // The shadow under words or an icon on the photo: dark under light
        // ones, light under dark ones, a pixel down and right.
        public static Color ShadeOf(Theme t) { return t.IsDark ? Color.FromArgb(170, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255); }
        public static Rectangle ShadeAt(Control c, Rectangle r) { int d = Math.Max(1, Dp.Of(c, 1)); r.Offset(d, d); return r; }

        // Words straight on the photo: their shadow first, so they read
        // whatever is behind.
        public static void ArtShade(Graphics g, Control c, Theme t, string s, Font f, Rectangle r, ContentAlignment a, float spacing, bool wrap)
        {
            if (string.IsNullOrEmpty(s) || t == null || !OnPhoto(c)) return;
            Text(g, s, f, ShadeOf(t), ShadeAt(c, r), a, spacing, wrap);
        }

        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, ContentAlignment a, float spacing, bool wrap)
        {
            if (string.IsNullOrEmpty(s)) return;
            f = Scaled(f);
            // 3.6: without grid-fitting. With it, the tight typographic spacing
            // set letters against each other ("semensaio", "EmEntrar"); what
            // measures a text below goes the same way, or boxes and words part.
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(c))
            {
                if (spacing <= 0f)
                {
                    using (var sf = Format(a, wrap)) g.DrawString(s, f, b, (RectangleF)r, sf);
                    return;
                }

                // Letter-spaced: lay the characters out by hand.
                var widths = new float[s.Length];
                float total = 0f;
                using (var sf = Format(ContentAlignment.TopLeft, false))
                {
                    sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;   // a lone space would measure as zero
                    for (int i = 0; i < s.Length; i++)
                    {
                        widths[i] = g.MeasureString(s[i].ToString(), f, PointF.Empty, sf).Width;
                        total += widths[i] + (i < s.Length - 1 ? spacing : 0f);
                    }
                    float lineH = f.GetHeight(g);
                    float x = H(a) == StringAlignment.Near ? r.X : H(a) == StringAlignment.Center ? r.X + (r.Width - total) / 2f : r.Right - total;
                    float y = V(a) == StringAlignment.Near ? r.Y : V(a) == StringAlignment.Center ? r.Y + (r.Height - lineH) / 2f : r.Bottom - lineH;
                    for (int i = 0; i < s.Length; i++)
                    {
                        g.DrawString(s[i].ToString(), f, b, new PointF(x, y), sf);
                        x += widths[i] + spacing;
                    }
                }
            }
        }

        // For file names and anything where a dropped character changes the
        // meaning: leaves the surface's own text setting as it was.
        public static void TextExact(Graphics g, string s, Font f, Color c, Rectangle r, ContentAlignment a)
        {
            if (string.IsNullOrEmpty(s)) return;
            f = Scaled(f);
            var hint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            try
            {
                using (var b = new SolidBrush(c))
                using (var sf = Format(a, false))
                    g.DrawString(s, f, b, (RectangleF)r, sf);
            }
            finally { g.TextRenderingHint = hint; }
        }

        public static Size Measure(Graphics g, string s, Font f)
        {
            return MeasureText(s, f, 0f);
        }

        // A text that ends in spaces ("Tela do PC · ") keeps them when it is
        // measured and drawn: the typographic format drops trailing spaces,
        // and what came after touched the dot at 125% (3.5.18).
        public static string KeepTrailingSpace(string s)
        {
            if (string.IsNullOrEmpty(s) || s[s.Length - 1] != ' ') return s;
            int end = s.Length;
            while (end > 0 && s[end - 1] == ' ') end--;
            return s.Substring(0, end) + new string(' ', s.Length - end);
        }

        // The fill of a card: the window's backdrop as glass under the surface
        // colour when the window shows one, as Card paints itself (3.5.18: the
        // slots' cards, the empty slot's choices and the steps' table).
        public static void FillCard(Graphics g, Control c, GraphicsPath path, Color fill)
        {
            var form = c.FindForm() as ChromeForm;
            int alpha = 255;
            if (form != null && form.ArtBackground) { form.PaintGlass(g, c, path); alpha = form.CardAlpha; }
            using (var b = new SolidBrush(Color.FromArgb(alpha, fill))) g.FillPath(b, path);
        }

        public static Size MeasureText(string s, Font f, float spacing)
        {
            f = Scaled(f);
            if (string.IsNullOrEmpty(s)) return new Size(0, f.Height);
            lock (MeasureGraphics)
            {
                MeasureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (var sf = Format(ContentAlignment.TopLeft, false))
                {
                    var sz = MeasureGraphics.MeasureString(s, f, int.MaxValue, sf);
                    int w = (int)Math.Ceiling(sz.Width + (spacing > 0f ? spacing * Math.Max(0, s.Length - 1) : 0f));
                    return new Size(w, (int)Math.Ceiling(sz.Height));
                }
            }
        }

        // How tall a wrapped paragraph really is at a given width. Without this
        // a label gets a guessed height and the text is quietly cut — which is
        // exactly how a dialog ended up asking half a question.
        public static int MeasureWrappedHeight(string s, Font f, int width)
        {
            f = Scaled(f);
            if (string.IsNullOrEmpty(s) || width <= 0) return f.Height;
            lock (MeasureGraphics)
            {
                MeasureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (var sf = Format(ContentAlignment.TopLeft, true))
                    return (int)Math.Ceiling(MeasureGraphics.MeasureString(s, f, width, sf).Height);
            }
        }

        // Whether the whole text shows in a box drawn by Text(): same format,
        // so a text that fails here is one the user would see cut with "…".
        internal static bool FitsBox(string s, Font f, Size box, bool wrap)
        {
            if (string.IsNullOrEmpty(s)) return true;
            f = Scaled(f);
            lock (MeasureGraphics)
            {
                MeasureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (var sf = Format(ContentAlignment.TopLeft, wrap))
                {
                    int chars, lines;
                    MeasureGraphics.MeasureString(s, f, new SizeF(box.Width, box.Height), sf, out chars, out lines);
                    return chars >= s.Length;
                }
            }
        }

        public static void FillRounded(Graphics g, Rectangle r, int radius, Color fill)
        {
            using (var p = Rounded(r, radius))
            using (var b = new SolidBrush(fill))
                g.FillPath(b, p);
        }

        public static void StrokeRounded(Graphics g, Rectangle r, int radius, Color stroke, float width)
        {
            using (var p = Rounded(r, radius))
            using (var pen = new Pen(stroke, width))
                g.DrawPath(pen, p);
        }
    }

    public abstract class ThemedControl : Control, IThemed
    {
        protected Theme T = Theme.Preset("Escuro");
        protected bool Hover;

        protected ThemedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public virtual void ApplyTheme(Theme t)
        {
            T = t;
            foreach (Control c in Controls)
            {
                var th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
                else if (c is Label) { c.BackColor = Color.Transparent; c.ForeColor = t.Text; }
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }

        // Where the keyboard is, shown only while the keyboard is in use
        // (Windows' own rule: a click shows no ring, Tab does). Every control
        // repaints when it gains or loses the focus, or when that rule turns:
        // some drew the ring late, or kept one after Tab had moved on.
        protected bool ShowsFocus { get { return Focused && ShowFocusCues; } }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnChangeUICues(UICuesEventArgs e) { Invalidate(); base.OnChangeUICues(e); }

        // True while OnKeyDown handles a key that was already down: Windows
        // repeats a held key (bit 30 of the message). Enter and Space act on
        // the press, not on every repeat: held, a switch flipped and saved
        // itself over and over, a menu or a colour opened again, and a key
        // field captured the very key that armed it.
        protected bool KeyRepeat { get; private set; }
        internal static bool IsRepeat(ref Message m) { return ((long)m.LParam & 0x40000000L) != 0; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0100 /* WM_KEYDOWN */ || m.Msg == 0x0104 /* WM_SYSKEYDOWN */) KeyRepeat = IsRepeat(ref m);
            if (m.Msg != 0x02E2 /* WM_DPICHANGED_BEFOREPARENT */) { base.WndProc(ref m); return; }
            _dpiCopying = true;
            try { base.WndProc(ref m); }
            finally { _dpiCopying = false; }
            RefontForDpi();
        }

        // The app font set on this control (Fonts.*). At a change of DPI,
        // WinForms swaps a control's own font for a copy scaled from the DPI
        // it had before (PerMonitorV2). A window made at another DPI than the
        // system's (opened after the display's scale changed with the app
        // open, or on a monitor of another scale) got it wrong at the next
        // change: seen live, a question opened at 125% had its text at 0.8x
        // once the scale went back to 100%. The copy is made again from the app
        // font, at this control's DPI over the system's: right whatever DPI
        // the window was made at, and its own (the app's text scale follows
        // the window in use, which may be another one).
        private Font _appFont;
        private bool _dpiCopying;

        public override Font Font
        {
            get { return base.Font; }
            set
            {
                if (!_dpiCopying) _appFont = Fonts.IsOwn(value) ? value : null;
                base.Font = value;
            }
        }

        internal void RefontForDpi()
        {
            if (_appFont == null || ReferenceEquals(base.Font, _appFont)) return;
            float system = Draw.SystemDpi;
            if (system <= 0) return;
            _dpiCopying = true;
            try { base.Font = new Font(_appFont.FontFamily, _appFont.SizeInPoints * DeviceDpi / system, _appFont.Style, GraphicsUnit.Point); }
            finally { _dpiCopying = false; }
        }

        // WinForms repaints a user-painted control on the spot (Invalidate
        // and Update) when Enabled changes. The window is composited, so that
        // Update paints the whole window as it stands at that instant: in the
        // middle of a bigger change (a mode switch enables and disables some
        // controls while it moves others) the screen shows the half-done
        // layout for a frame or two. Here the repaint waits for the regular
        // paint, together with everything else.
        protected override void OnEnabledChanged(EventArgs e)
        {
            SetStyle(ControlStyles.UserPaint, false);   // base skips its Invalidate + Update
            try { base.OnEnabledChanged(e); }
            finally { SetStyle(ControlStyles.UserPaint, true); }
            Invalidate();
        }

        protected static Graphics Prep(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            return e.Graphics;
        }
    }

    // ------------------------------------------------------------------

    // Label replacement: GDI+ text, optional letter spacing, and a colour
    // role (text / secondary / muted) that follows the theme unless the
    // caller sets ForeColor explicitly.
    public class TextLabel : ThemedControl
    {
        private ContentAlignment _align = ContentAlignment.MiddleLeft;
        private float _spacing;
        private bool _auto;
        public bool Muted;
        public bool Secondary;
        public bool Wrap;
        public bool AutoColor = true;
        // The text may end in "…" on purpose (a macro's name in a title line,
        // with the whole name in a tooltip). The layout test lets it through.
        public bool Ellipsis;
        // Straight on the window's photo (no card under it): a soft shadow
        // keeps it legible whatever the photo (3.5.15, I14).
        public bool Halo;

        public TextLabel()
        {
            TabStop = false;
            Size = new Size(100, 20);
        }

        public ContentAlignment TextAlign { get { return _align; } set { _align = value; Invalidate(); } }
        public float LetterSpacing { get { return _spacing; } set { _spacing = value; Fit(); Invalidate(); } }

        public override bool AutoSize
        {
            get { return _auto; }
            set { _auto = value; Fit(); }
        }

        public override Color ForeColor
        {
            get { return base.ForeColor; }
            set { AutoColor = false; base.ForeColor = value; }
        }

        protected override void OnTextChanged(EventArgs e) { Fit(); Invalidate(); base.OnTextChanged(e); }
        protected override void OnFontChanged(EventArgs e) { Fit(); base.OnFontChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        private void Fit()
        {
            if (!_auto) return;
            var s = Draw.MeasureText(Text ?? "", Font, _spacing);
            Size = new Size(s.Width + 2, Math.Max(s.Height, Font.Height));
        }

        public override void ApplyTheme(Theme t)
        {
            T = t;
            if (AutoColor) base.ForeColor = Muted ? t.Muted : Secondary ? t.TextSecondary : t.Text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = Enabled ? ForeColor : Theme.Blend(ForeColor, T.Background, 0.5);
            if (AutoColor && Muted && Enabled && Draw.OnPhoto(this)) c = T.TextSecondary;
            if (Halo) Draw.ArtShade(e.Graphics, this, T, Text, Font, ClientRectangle, _align, _spacing, Wrap);
            Draw.Text(e.Graphics, Text, Font, c, ClientRectangle, _align, _spacing, Wrap);
        }
    }

    public class IconView : ThemedControl
    {
        public string Icon = "";
        private Color _color = Color.Gray;
        public bool AutoColor = true;

        public IconView() { Size = new Size(16, 16); TabStop = false; }

        public Color Color { get { return _color; } set { _color = value; AutoColor = false; Invalidate(); } }

        public override void ApplyTheme(Theme t)
        {
            T = t;
            if (AutoColor) _color = t.Muted;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = Enabled ? _color : Theme.Blend(_color, T.Background, 0.5);
            Icons.Paint(e.Graphics, Icon, ClientRectangle, c);
        }
    }

    public class Card : ThemedControl
    {
        public int Radius = 10;
        public int Alpha = 255;
        public bool ShowBorder = true;
        public bool InputStyle;     // paint with the input colour instead of the surface
        // Draws nothing of its own, only holds its place in the layout (3.5.18:
        // the slots' card in the wide Controle, where every slot is a card).
        public bool Bare;

        public Card() { TabStop = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Bare) { base.OnPaint(e); return; }
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Draw.Rounded(r, Radius))
            {
                var form = FindForm() as ChromeForm;
                if (form != null && form.ArtBackground && !InputStyle) form.PaintGlass(g, this, path);
                using (var b = new SolidBrush(Color.FromArgb(Alpha, InputStyle ? T.Input : T.Surface))) g.FillPath(b, path);
                if (ShowBorder)
                    using (var pen = new Pen(Color.FromArgb(Math.Min(255, Alpha + 40), T.Border))) g.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    // A side pane painted in the title-bar tone (settings navigation).
    public class SidePane : ThemedControl
    {
        public SidePane() { TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var form = FindForm() as ChromeForm;
            if (form != null && form.ArtBackground)
            {
                form.PaintGlass(g, this, null);
                using (var b = new SolidBrush(Color.FromArgb(200, T.TitleBar))) g.FillRectangle(b, ClientRectangle);
            }
            else using (var b = new SolidBrush(T.TitleBar)) g.FillRectangle(b, ClientRectangle);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            base.OnPaint(e);
        }
    }

    // A see-through container (settings pages, the main window's layouts).
    // A plain Panel paints its background when Windows erases it: straight
    // to the screen, outside the window's composited buffer, fill first and
    // backdrop after. Whenever part of one is uncovered (a page switch, a
    // button hidden, the page fader stepping aside) the screen can show that
    // half-done paint for a frame: a dark block, or the picture without its
    // veil. This one paints only in WM_PAINT, through the buffer.
    public class ClearPanel : Panel
    {
        public ClearPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
    }

    public class Divider : ThemedControl
    {
        public Divider() { Height = 1; TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            // 3.6: a veil of the text's colour: seen on any paper (on glass, a
            // tone of the card's vanished).
            using (var b = new SolidBrush(Color.FromArgb(T.IsDark ? 24 : 32, T.Text))) e.Graphics.FillRectangle(b, ClientRectangle);
        }
    }

    // A status dot that can breathe while something runs.
    public class PulseDot : ThemedControl
    {
        private Color _color = Color.Gray;
        private bool _pulsing;
        private readonly Timer _timer = new Timer();
        private double _phase;

        public PulseDot()
        {
            Size = new Size(14, 14);
            TabStop = false;
            // A slow breath (one every ~4 s): 10 frames a second are smooth,
            // and each frame repaints the glass under the dot while a macro
            // runs. With Windows' animations off it glows without breathing.
            _timer.Interval = 100;
            _timer.Tick += delegate { _phase += 0.16; if (_phase > Math.PI * 2) _phase -= Math.PI * 2; Invalidate(); };
        }

        public Color Color { get { return _color; } set { _color = value; Invalidate(); } }
        public bool Pulsing
        {
            get { return _pulsing; }
            set { _pulsing = value; if (value && Motion.Enabled) _timer.Start(); else _timer.Stop(); Invalidate(); }
        }

        internal bool Breathing { get { return _timer.Enabled; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            PaintDot(g, new Rectangle(0, 0, Width, Height), _color, _pulsing ? 0.35 + 0.35 * (0.5 + 0.5 * Math.Sin(_phase)) : 0.22);
        }

        // 3.5.20: the dot and its glow (0..1), also for the Janela page's
        // picture of the strip.
        internal static void PaintDot(Graphics g, Rectangle area, Color color, double glow)
        {
            int cx = area.Left + area.Width / 2, cy = area.Top + area.Height / 2;
            int r = Math.Max(3, Math.Min(area.Width, area.Height) / 2 - 3);
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * glow), color)))
                g.FillEllipse(b, cx - r - 3, cy - r - 3, (r + 3) * 2, (r + 3) * 2);
            using (var b = new SolidBrush(color))
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------

    public class ToggleSwitch : ThemedControl
    {
        private bool _checked;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            Size = new Size(40, 20);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }   // the focus first, as in Segmented
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (!KeyRepeat) Checked = !Checked;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var track = new Rectangle(0, 0, Width - 1, Height - 1);
            var tc = _checked ? T.AccentFill : T.IsDark ? Theme.Lighten(T.Surface, 0.14) : T.Ghost;
            if (Hover) tc = _checked ? T.AccentFillHover : T.IsDark ? Theme.Lighten(tc, 0.08) : Theme.Darken(tc, 0.05);
            if (!Enabled) tc = Theme.Blend(tc, T.Surface, 0.55);
            Draw.FillRounded(g, track, Height / 2, tc);
            if (ShowsFocus) Draw.StrokeRounded(g, track, Height / 2, _checked ? T.Text : T.Accent, 1.5f);
            else if (!_checked) Draw.StrokeRounded(g, track, Height / 2, T.Border, 1f);
            int k = Height - 6;
            int kx = _checked ? Width - k - 4 : 3;
            using (var b = new SolidBrush(_checked ? T.AccentText : T.TextSecondary))
                g.FillEllipse(b, kx, 3, k, k);
            base.OnPaint(e);
        }
    }

    public class Slider : ThemedControl
    {
        private int _min, _max = 100, _val = 50;
        private bool _drag;
        public event EventHandler ValueChanged;

        public Slider()
        {
            Size = new Size(160, 20);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; Invalidate(); } }
        public int Value
        {
            get { return _val; }
            set
            {
                var v = Math.Max(_min, Math.Min(_max, value));
                if (v == _val) return;
                _val = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        // Track inset and knob follow the control's height, so the slider
        // keeps its proportions when Windows scales the app for the display.
        private int Pad { get { return Math.Max(4, (int)Math.Round(Height * 0.5)); } }

        private void SetFromX(int x)
        {
            double t = (x - Pad) / (double)Math.Max(1, Width - Pad * 2);
            Value = _min + (int)Math.Round(t * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _drag = true; Focus(); SetFromX(e.X); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
        // The mouse taken away mid-drag (Alt+Tab): no release comes, and the
        // value followed the pointer with no button pressed.
        protected override void OnMouseCaptureChanged(EventArgs e) { _drag = false; base.OnMouseCaptureChanged(e); }
        // Only with the focus: rolling a page over it scrolled the page AND
        // changed the value (saved at once on the settings pages).
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Focused) { base.OnMouseWheel(e); return; }
            int notches = Wheel.Notches(ref _wheelRest, e.Delta);
            if (notches != 0) Value += notches;
            Wheel.Handled(e);
            base.OnMouseWheel(e);
        }
        private int _wheelRest;
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Arrows by one, Page Up/Down by a tenth of the range, Home/End
            // to the ends (the ranges run 0–70 and 0–100 in steps of one).
            int page = Math.Max(1, (_max - _min) / 10);
            if (e.KeyCode == Keys.Left) { Value -= 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Value += 1; e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Value -= page; e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Value += page; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Value = _min; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Value = _max; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int cy = Height / 2;
            int x0 = Pad, x1 = Width - Pad;
            float u = Height / 20f;   // 1 at the design size
            int half = (int)Math.Round(2 * u), knob = (int)Math.Round(8 * u), dot = (int)Math.Round(5 * u);
            double t = _max > _min ? (_val - _min) / (double)(_max - _min) : 0;
            int fx = x0 + (int)Math.Round((x1 - x0) * t);
            Draw.FillRounded(g, new Rectangle(x0, cy - half, x1 - x0, half * 2), half, T.Border);
            if (fx > x0) Draw.FillRounded(g, new Rectangle(x0, cy - half, fx - x0, half * 2), half, T.Accent);
            using (var b = new SolidBrush(T.Surface)) g.FillEllipse(b, fx - knob, cy - knob, knob * 2, knob * 2);
            using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, fx - dot, cy - dot, dot * 2, dot * 2);
            // After a click too, not only with the keyboard: focused, the
            // slider takes the mouse wheel instead of the page, and the ring
            // is what says so.
            if (Focused) using (var p = new Pen(Color.FromArgb(120, T.Accent))) g.DrawEllipse(p, fx - knob, cy - knob, knob * 2, knob * 2);
            base.OnPaint(e);
        }
    }

    // Where a window's keyboard is: the control that has it or, with the
    // window behind another, the one it goes back to when the window comes
    // to the front again (WinForms keeps it as the ActiveControl). A part
    // hidden under it only hands it on with the window in front, and only to
    // the next control in line; behind, it came back to nothing. Select()
    // moves it either way and never takes the focus from another window.
    public static class KeyboardFocus
    {
        public static Control Remembered(Form form)
        {
            Control c = form != null ? form.ActiveControl : null;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            return c;
        }

        // True when the keyboard is in `part`, or goes back there.
        public static bool IsIn(Control part)
        {
            if (part == null) return false;
            if (part.ContainsFocus) return true;
            var c = Remembered(part.FindForm());
            return c != null && (c == part || part.Contains(c));
        }
    }

    // The wheel in whole notches: a precision touchpad sends many small
    // deltas (a notch is 120), and one step per message ran away with it.
    internal static class Wheel
    {
        public static int Notches(ref int rest, int delta)
        {
            rest += delta;
            int n = rest / 120;
            rest -= n * 120;
            return n;
        }

        public static void Handled(MouseEventArgs e)
        {
            var h = e as HandledMouseEventArgs;
            if (h != null) h.Handled = true;
        }
    }

    // A control sized to its text once, when built: sized again when the
    // app's text scale changes (Draw.TextScale), or its text would be cut.
    public interface IRefit
    {
        void Refit();
    }

    public class Segmented : ThemedControl, ICutCheck, IRefit
    {
        public readonly List<string> Items = new List<string>();
        public bool Stretch;
        // 3.5.2: the whole width, each option its own text's width and the
        // room left shared among them (Stretch gives each the same share,
        // and cut a long option to make a short one as wide).
        public bool Fill;
        public int ItemPadding = 10;
        // 3.5: ←/→ (Home, End) move a cursor over the options, outlined, and
        // Enter or Space chooses the one under it: for a set whose choice acts
        // at once (a step onto an option that opens a list opened it, and
        // closing it put the choice back: the arrows never got past it).
        public bool ArrowsMove;
        private int _cursor = -1;
        internal int KeyboardCursor { get { return _cursor; } }   // for the tests
        private int _sel;
        private int _hoverIdx = -1;
        private Rectangle[] _cells = new Rectangle[0];
        public event EventHandler SelectedIndexChanged;
        // 3.6: options that do not apply now, shown dim. Chosen, they say why
        // (OffClicked) instead of changing anything.
        public readonly HashSet<int> Off = new HashSet<int>();
        public event Action<int> OffClicked;

        public Segmented()
        {
            Height = 30;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                if (value == _sel) return;
                _sel = value;
                _cursor = -1;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void SetItems(params string[] items)
        {
            Items.Clear();
            Items.AddRange(items);
            if (_sel >= Items.Count) _sel = 0;
            if (_cursor >= Items.Count) _cursor = -1;
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _cursor = -1;
            Invalidate();
            base.OnLostFocus(e);
        }

        private int S(int v) { return Dp.Of(this, v); }

        private bool _fitted;

        public void FitWidth()
        {
            _fitted = true;
            int w = S(8) + S(2) * Math.Max(0, Items.Count - 1);
            foreach (var it in Items) w += Draw.MeasureText(it, Fonts.Control, 0f).Width + S(ItemPadding) * 2;
            Width = w + S(2);
        }

        public void Refit() { if (_fitted) FitWidth(); }

        // For the tests: where the last option ends.
        internal int OptionsRight { get { var c = LayoutCells(); return c.Length == 0 ? 0 : c[c.Length - 1].Right; } }

        // Sized to its own options (FitWidth): its width is its own to keep.
        public bool Fitted { get { return _fitted; } }

        private Rectangle[] LayoutCells()
        {
            int n = Items.Count;
            var cells = new Rectangle[n];
            int x = S(4);
            int h = Height - S(8);
            if (Stretch)
            {
                int inner = Width - S(8) - S(2) * Math.Max(0, n - 1);
                int cw = inner / Math.Max(1, n);
                for (int i = 0; i < n; i++) { cells[i] = new Rectangle(x, S(4), cw, h); x += cw + S(2); }
            }
            else if (Fill)
            {
                var natural = new int[n];
                int sum = 0;
                for (int i = 0; i < n; i++) { natural[i] = Draw.MeasureText(Items[i], Fonts.Control, 0f).Width + S(ItemPadding) * 2; sum += natural[i]; }
                int inner = Width - S(8) - S(2) * Math.Max(0, n - 1);
                int extra = Math.Max(0, inner - sum), share = n > 0 ? extra / n : 0, rest = n > 0 ? extra - share * n : 0;
                for (int i = 0; i < n; i++)
                {
                    int cw = natural[i] + share + (i == n - 1 ? rest : 0);
                    cells[i] = new Rectangle(x, S(4), cw, h);
                    x += cw + S(2);
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int cw = Draw.MeasureText(Items[i], Fonts.Control, 0f).Width + S(ItemPadding) * 2;
                    cells[i] = new Rectangle(x, S(4), cw, h);
                    x += cw + S(2);
                }
            }
            return cells;
        }

        // For the layout test: an option cut, or a band left empty past the
        // options (what a width scaled twice looks like).
        public string CutReport()
        {
            if (Items.Count == 0 || Width <= 0) return null;
            var cells = LayoutCells();
            int edge = Width - S(4);
            int right = cells[cells.Length - 1].Right;
            if (right > edge + 1) return "as opções vão até " + right + " px numa caixa de " + Width;
            if (!Stretch && !Fill && edge - right > S(12)) return "sobra uma faixa vazia de " + (edge - right) + " px depois das opções";
            if (Stretch || Fill)
                for (int i = 0; i < cells.Length; i++)
                {
                    int need = Draw.MeasureText(Items[i], Fonts.Control, 0f).Width;
                    if (need > cells[i].Width) return "\"" + Items[i] + "\" precisa de " + need + " px, tem " + cells[i].Width;
                }
            return null;
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _cells.Length; i++) if (_cells[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h != _hoverIdx) { _hoverIdx = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hoverIdx = -1; base.OnMouseLeave(e); }
        // The focus first, then the choice: where the choice sends the focus,
        // it stays. The other way round took it back, and "Rodar um macro" on
        // a reaction's card closed its list of macros as it opened (3.4.5).
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            int h = HitTest(e.Location);
            if (h >= 0) { Focus(); Choose(h); }
            base.OnMouseDown(e);
        }
        private void Choose(int i)
        {
            if (!Off.Contains(i)) { SelectedIndex = i; return; }
            if (OffClicked != null) OffClicked(i);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || (ArrowsMove && k == Keys.Enter) || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (ArrowsMove && Items.Count > 0)
            {
                int at = _cursor >= 0 ? _cursor : _sel, to = at;
                if (e.KeyCode == Keys.Left) to = Math.Max(0, at - 1);
                else if (e.KeyCode == Keys.Right) to = Math.Min(Items.Count - 1, at + 1);
                else if (e.KeyCode == Keys.Home) to = 0;
                else if (e.KeyCode == Keys.End) to = Items.Count - 1;
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                {
                    if (!KeyRepeat && at != _sel) Choose(at);
                    e.Handled = true;
                }
                if (to != at) { _cursor = to == _sel ? -1 : to; Invalidate(); e.Handled = true; }
                base.OnKeyDown(e);
                return;
            }
            if (e.KeyCode == Keys.Left && _sel > 0) { Choose(_sel - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right && _sel < Items.Count - 1) { Choose(_sel + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Home && Items.Count > 0 && _sel != 0) { Choose(0); e.Handled = true; }
            else if (e.KeyCode == Keys.End && Items.Count > 0 && _sel != Items.Count - 1) { Choose(Items.Count - 1); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, T.Input);
            Draw.StrokeRounded(g, r, 8, T.Border, 1f);
            _cells = LayoutCells();
            for (int i = 0; i < _cells.Length; i++)
            {
                var c = _cells[i];
                if (i == _sel)
                {
                    // 3.6: a quiet pill; the accent is the main button's.
                    Draw.FillRounded(g, c, S(6), Enabled ? T.Selected : Theme.Blend(T.Selected, T.Surface, 0.5));
                    Draw.Text(g, Items[i], Fonts.Control, Enabled ? T.Text : T.Muted, c, ContentAlignment.MiddleCenter);
                }
                else
                {
                    bool off = Off.Contains(i);
                    if (i == _hoverIdx && !off) Draw.FillRounded(g, c, S(6), T.Raised);
                    Draw.Text(g, Items[i], Fonts.Control, !Enabled || off ? Theme.Blend(T.Muted, T.Input, 0.45) : i == _hoverIdx ? T.Text : T.TextSecondary, c, ContentAlignment.MiddleCenter);
                }
            }
            if (ShowsFocus) Draw.StrokeRounded(g, r, 8, Color.FromArgb(140, T.Accent), 1f);
            // The option the arrows are on (Enter chooses it).
            if (_cursor >= 0 && _cursor < _cells.Length && Focused)
                Draw.StrokeRounded(g, _cells[_cursor], 5, T.Accent, 1.5f);
            base.OnPaint(e);
        }
    }

    public class Stepper : ThemedControl, ICutCheck
    {
        private int _min, _max = 100000, _inc = 1, _val;
        private int _zone = -1;
        private TextBox _edit;
        public event EventHandler ValueChanged;

        public Stepper()
        {
            Size = new Size(96, 30);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Minimum { get { return _min; } set { _min = value; Value = _val; } }
        public int Maximum { get { return _max; } set { _max = value; Value = _val; } }
        public int Increment { get { return _inc; } set { _inc = Math.Max(1, value); } }
        // 3.5.3: the value shown divided by Divisor, with up to Decimals places
        // and Suffix after it ("2,5 s" for 2500, Divisor 1000, Decimals 1, " s");
        // typed the same way ("2,5", "2.5" or "2,5 s").
        private int _scale = 1, _decimals;
        private string _suffix = "";
        public int Divisor { get { return _scale; } set { _scale = Math.Max(1, value); Invalidate(); } }
        public int Decimals { get { return _decimals; } set { _decimals = Math.Max(0, Math.Min(3, value)); Invalidate(); } }
        public string Suffix { get { return _suffix; } set { _suffix = value ?? ""; Invalidate(); } }
        // 3.6: what − and + go to from a value (way: -1 or 1), when it is not
        // one Increment away.
        public Func<int, int, int> NextOf;
        private bool Scaled { get { return _scale > 1 || _decimals > 0 || _suffix.Length > 0; } }
        public int Value
        {
            get { return _val; }
            set
            {
                var v = Math.Max(_min, Math.Min(_max, value));
                if (v == _val) { Invalidate(); return; }
                _val = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        // Saturating arithmetic matters for coordinate fields, which accept
        // the complete Int32 range so imported and multi-monitor positions are
        // never silently clamped. Plain `Value += 1` wraps at Int32.MaxValue.
        private void Adjust(int delta)
        {
            if (NextOf != null && delta != 0)
            {
                int v = _val;
                for (int left = Math.Max(1, Math.Abs(delta) / _inc); left > 0; left--) v = Math.Max(_min, Math.Min(_max, NextOf(v, Math.Sign(delta))));
                Value = v;
                return;
            }
            long next = (long)_val + delta;
            if (next < _min) next = _min;
            if (next > _max) next = _max;
            Value = (int)next;
        }

        private int Side { get { return Dp.Of(this, 26); } }

        private string Shown { get { return Scaled ? Number + _suffix : _val.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")); } }

        // The scaled number, in pt-BR ("2,5"; a whole one without ",0").
        private string Number
        {
            get
            {
                var br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
                decimal v = Math.Round((decimal)_val / _scale, _decimals);   // rounded first: 2,96 is "3"
                return v == decimal.Truncate(v) ? v.ToString("N0", br) : v.ToString("N" + _decimals, br);
            }
        }

        // For the tests: the value as the box shows it.
        internal string ShownText { get { return Shown; } }

        // What was typed, as a value (null: not a number).
        internal int? Parse(string text)
        {
            string t = (text ?? "").Trim();
            if (!Scaled)
            {
                int v;
                return int.TryParse(t.Replace(".", ""), out v) ? v : (int?)null;
            }
            string unit = _suffix.Trim();
            if (unit.Length > 0 && t.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - unit.Length).Trim();
            decimal d;
            if (!decimal.TryParse(t.Replace(",", "."), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out d)) return null;
            decimal scaled = Math.Round(d * _scale);
            if (scaled > int.MaxValue) return int.MaxValue;
            if (scaled < int.MinValue) return int.MinValue;
            return (int)scaled;
        }

        public string CutReport()
        {
            int need = Draw.MeasureText(Shown, Fonts.Control, 0f).Width, room = Width - Side * 2;
            return need > room ? "o valor " + Shown + " precisa de " + need + " px, tem " + room : null;
        }

        private int ZoneAt(int x)
        {
            if (x < Side) return 0;
            if (x >= Width - Side) return 2;
            return 1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.X);
            if (z != _zone) { _zone = z; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _zone = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int z = ZoneAt(e.X);
            // The focus first, as in Segmented; a number being typed is kept
            // first, and − and + count from it.
            if (z == 0) { Focus(); Adjust(-_inc); }
            else if (z == 2) { Focus(); Adjust(_inc); }
            else BeginEdit();
            base.OnMouseDown(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Focused) { base.OnMouseWheel(e); return; }   // the page scrolls instead
            int notches = Wheel.Notches(ref _wheelRest, e.Delta);
            if (notches != 0) Adjust(notches * _inc);
            Wheel.Handled(e);
            base.OnMouseWheel(e);
        }
        private int _wheelRest;
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { Adjust(_inc); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Adjust(-_inc); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Adjust(_inc * 10); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Adjust(-_inc * 10); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2) { if (!KeyRepeat) BeginEdit(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // A number being typed in the box: Esc and Ctrl+Z are the box's then.
        public bool Editing { get { return _edit != null && _edit.Visible && _edit.ContainsFocus; } }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        internal void BeginEdit()
        {
            if (_edit == null)
            {
                _edit = new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Font = Fonts.Control, Visible = false };
                _edit.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Enter) { EndEdit(true, true); e.Handled = true; e.SuppressKeyPress = true; }
                    else if (e.KeyCode == Keys.Escape) { EndEdit(false, true); e.Handled = true; e.SuppressKeyPress = true; }
                };
                _edit.LostFocus += delegate { if (_edit.Visible && !_ending) EndEdit(true, false); };
                Controls.Add(_edit);
            }
            // A theme change restyles every text box (border and surface);
            // this one is part of the stepper and keeps the stepper's look.
            _edit.BorderStyle = BorderStyle.None;
            _edit.BackColor = T.Input;
            _edit.ForeColor = T.Text;
            int eh = _edit.PreferredHeight;
            _edit.Bounds = new Rectangle(Side, (Height - eh) / 2, Width - Side * 2, eh);
            _edit.Text = Scaled ? Number : _val.ToString();
            _edit.Visible = true;
            _edit.Focus();
            _edit.SelectAll();
        }

        // Enter keeps the number, Esc throws it away, and the keyboard stays
        // on the stepper. The box was hidden under the keyboard: WinForms
        // handed it to the next control in line, and the box, losing it,
        // committed what Esc was meant to throw away. Left some other way (a
        // click, Tab, another window) the number is kept and the keyboard
        // stays where it went; with the window behind, the window gives it
        // back to the stepper (it gave it to the hidden box: nothing).
        private bool _ending;

        // What is being typed, taken as the value.
        public void CommitEdit() { if (_edit != null) EndEdit(true, false); }

        private void EndEdit(bool keep, bool byKey)
        {
            if (_edit == null || !_edit.Visible || _ending) return;
            _ending = true;
            try
            {
                var v = keep ? Parse(_edit.Text) : null;
                if (v.HasValue) Value = v.Value;
                if (byKey) Select();
                _edit.Visible = false;
            }
            finally { _ending = false; }
            Invalidate();
            // Told after the focus has landed: during the losing, the window
            // still remembers the box even when a click is taking it elsewhere.
            if (!byKey && IsHandleCreated)
            {
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        var f = FindForm();
                        if (!IsDisposed && f != null && !f.ContainsFocus && KeyboardFocus.Remembered(f) == _edit && CanSelect) Select();
                    });
                }
                catch (InvalidOperationException) { }   // the window is going away
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            var textColor = Enabled ? T.Text : Theme.Blend(T.Muted, T.Background, 0.4);
            var signColor = Enabled ? T.TextSecondary : Theme.Blend(T.Muted, T.Background, 0.6);
            Draw.FillRounded(g, r, 8, Enabled ? T.Input : Theme.Blend(T.Input, T.Surface, 0.5));
            // After a click too (see Slider): focused, the wheel changes the number.
            Draw.StrokeRounded(g, r, 8, Focused ? Color.FromArgb(160, T.Accent) : Color.FromArgb(Enabled ? 255 : 120, T.Border), 1f);
            int cy = Height / 2;
            using (var p = new Pen(_zone == 0 && Enabled ? T.Text : signColor, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                int m = Dp.Of(this, 9);
                g.DrawLine(p, m, cy, Side - m, cy);
            }
            using (var p = new Pen(_zone == 2 && Enabled ? T.Text : signColor, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                int x0 = Width - Side, m = Dp.Of(this, 9);
                g.DrawLine(p, x0 + m, cy, x0 + Side - m, cy);
                g.DrawLine(p, x0 + Side / 2, cy - (Side / 2 - m), x0 + Side / 2, cy + (Side / 2 - m));
            }
            if (_edit == null || !_edit.Visible)
                Draw.Text(g, Shown, Fonts.Control, textColor, new Rectangle(Side, 0, Width - Side * 2, Height), ContentAlignment.MiddleCenter);
            base.OnPaint(e);
        }
    }

    public class Dropdown : ThemedControl, ICutCheck
    {
        public readonly List<string> Items = new List<string>();
        private int _sel;
        private ContextMenuStrip _menu;   // the last one shown; replaced, never piled up
        public event EventHandler SelectedIndexChanged;
        // 3.5: ↑/↓ on the closed box open the list, the current choice lit,
        // instead of moving it: for a box whose choice acts at once (each step
        // would act).
        public bool ArrowsOpen;

        public Dropdown()
        {
            Size = new Size(160, 30);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                if (value == _sel) return;
                _sel = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void SetItems(params string[] items)
        {
            Items.Clear();
            Items.AddRange(items);
            if (_sel >= Items.Count) _sel = 0;
            Invalidate();
        }

        private int S(int v) { return Dp.Of(this, v); }

        // Any option can be the chosen one, so every one has to fit.
        public string CutReport()
        {
            int room = Width - S(34);
            foreach (var it in Items)
            {
                int need = Draw.MeasureText(it, Fonts.Body, 0f).Width;
                if (need > room) return "\"" + it + "\" precisa de " + need + " px, tem " + room;
            }
            return null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _menu != null) { _menu.Dispose(); _menu = null; }
            base.Dispose(disposing);
        }

        protected override void OnClick(EventArgs e)
        {
            Focus();
            if (_menu != null) _menu.Dispose();
            // 3.5.15: the app's own menu look (AppMenu), the current choice checked.
            var menu = _menu = AppMenu.Create(T);
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i;
                AppMenu.Add(menu, Items[i], "", delegate { SelectedIndex = idx; }, true, false, i == _sel);
            }
            // The menu's own edge past its rows, while the options size it.
            int edge = menu.Items.Count > 0 ? Math.Max(0, menu.Width - menu.Items[0].Bounds.Right) : 0;
            menu.MinimumSize = new Size(Width, 0);
            // Windows 11's menus are rounded, with its border: this one too,
            // in the theme's border colour (AppMenu.Show). Windows 10 is left as it was.
            AppMenu.Show(menu, this, new Point(0, Height + 2), T);
            FillRows(menu, edge);
            // The arrows start from the current choice.
            if (_sel >= 0 && _sel < menu.Items.Count) menu.Items[_sel].Select();
            base.OnClick(e);
        }

        // Widened to the box, the menu kept its rows as wide as the longest
        // option, and the highlight under the mouse stopped there, half-way
        // across (3.4.5). Each row now reaches as far as when the options size
        // the menu: its edge. Done once it is open, at the size its screen gave it.
        private static void FillRows(ContextMenuStrip menu, int edge)
        {
            foreach (ToolStripItem it in menu.Items)
            {
                int w = menu.Width - edge - it.Bounds.Left;
                if (w <= it.Width) continue;
                int h = it.Height;
                it.AutoSize = false;
                it.Size = new Size(w, h);
            }
        }

        // The keyboard opens the list (Enter, Space, F4, Alt+↓) or moves the
        // choice with it closed (↑/↓), as a Windows combo box does. It used to
        // open on a click only: three settings could not be changed without a mouse.
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            else if (ArrowsOpen && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                if (!KeyRepeat) OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up && _sel > 0) { SelectedIndex = _sel - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Down && _sel < Items.Count - 1) { SelectedIndex = _sel + 1; e.Handled = true; }
            base.OnKeyDown(e);
        }

        internal bool MenuOpen { get { return _menu != null && _menu.Visible; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, Hover ? T.Ghost : T.Input);
            Draw.StrokeRounded(g, r, 8, ShowsFocus ? Color.FromArgb(160, T.Accent) : T.Border, 1f);
            var text = _sel >= 0 && _sel < Items.Count ? Items[_sel] : "";
            Draw.Text(g, text, Fonts.Body, T.Text, new Rectangle(S(10), 0, Width - S(34), Height), ContentAlignment.MiddleLeft);
            Icons.Paint(g, Icons.Chevron, new Rectangle(Width - S(24), Height / 2 - S(7), S(14), S(14)), T.Muted);
            base.OnPaint(e);
        }
    }

    internal class MenuColors : ProfessionalColorTable
    {
        private readonly Theme _t;
        public MenuColors(Theme t) { _t = t; }
        public override Color MenuItemSelected { get { return _t.SurfaceHover; } }
        public override Color MenuItemBorder { get { return _t.SurfaceHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return _t.SurfaceHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return _t.SurfaceHover; } }
        public override Color MenuItemPressedGradientBegin { get { return _t.SurfaceHover; } }
        public override Color MenuItemPressedGradientEnd { get { return _t.SurfaceHover; } }
        public override Color MenuBorder { get { return _t.Border; } }
        public override Color ToolStripDropDownBackground { get { return _t.Surface; } }
        public override Color ImageMarginGradientBegin { get { return _t.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return _t.Surface; } }
        public override Color ImageMarginGradientEnd { get { return _t.Surface; } }
        public override Color SeparatorDark { get { return _t.Border; } }
        public override Color SeparatorLight { get { return _t.Border; } }
    }

    public class NavList : ThemedControl
    {
        private class Item { public string Icon; public string Text; }
        private readonly List<Item> _items = new List<Item>();
        private int _sel;
        private int _hover = -1;
        public int ItemHeight = 36;
        public int Gap = 4;
        public event EventHandler SelectedIndexChanged;

        public NavList()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public void Add(string icon, string text)
        {
            _items.Add(new Item { Icon = icon, Text = text });
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                if (value == _sel) return;
                _sel = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        private Rectangle RectOf(int i) { return new Rectangle(0, i * (ItemHeight + Gap), Width, ItemHeight); }
        private int HitTest(Point p) { for (int i = 0; i < _items.Count; i++) if (RectOf(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = HitTest(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            int h = HitTest(e.Location);
            if (h >= 0) { Focus(); SelectedIndex = h; }   // the focus first, as in Segmented
            base.OnMouseDown(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up && _sel > 0) { SelectedIndex = _sel - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Down && _sel < _items.Count - 1) { SelectedIndex = _sel + 1; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var idle = Theme.Blend(T.Muted, T.Text, 0.25);
            for (int i = 0; i < _items.Count; i++)
            {
                var r = RectOf(i);
                bool on = i == _sel;
                if (on)
                {
                    Draw.FillRounded(g, new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), 8, T.Surface);
                    Draw.FillRounded(g, new Rectangle(r.X, r.Y + 9, 3, r.Height - 18), 2, T.Accent);
                }
                else if (i == _hover)
                {
                    Draw.FillRounded(g, new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), 8, Color.FromArgb(120, T.Surface));
                }
                var col = on ? T.Text : idle;
                Icons.Paint(g, _items[i].Icon, new Rectangle(r.X + 12, r.Y + (r.Height - 16) / 2, 16, 16), col, on ? T.Surface : T.TitleBar);
                Draw.Text(g, _items[i].Text, on ? Fonts.Control : Fonts.Body, col, new Rectangle(r.X + 38, r.Y, r.Width - 46, r.Height), ContentAlignment.MiddleLeft);
            }
            base.OnPaint(e);
        }
    }

    // Replaces the Windows title bar on a borderless form: app mark, title,
    // tool buttons, minimize and close, and drag anywhere on it.
    // 3.5.16: a control that paints its own plate under its children (what
    // is on it is not on the window's photo; Card, NoteBox and SidePane too).
    internal interface IPlate { }

    public class TitleBar : ThemedControl, IPlate
    {
        public string Title = "";
        public bool ShowAppDot = true;
        // 3.0: the page on screen, after the name ("MacroTouch · Teclas").
        // With the rail pinned open, the rail already carries the name.
        public string Subtitle = "";
        public bool HideTitle;
        // 3.3.1: an icon in a tinted square in the app dot's place, saying
        // whose window it is (the flow's: its sheet, its recording's bar and window).
        public string Badge = "";
        // 3.3.3: room kept on the right besides the buttons (screen pixels),
        // for what a window puts there (the capture's steps).
        public int ReserveRight;
        private bool _showMinimize = true;
        private readonly List<IconButton> _tools = new List<IconButton>();
        private readonly IconButton _min;
        private readonly IconButton _close;
        // 3.5.16: □ between _ and X, where the window asks for it (the main
        // window's pages); its two squares while the window is enlarged.
        private readonly IconButton _max;
        private bool _showMaximize, _maximized;
        private int _sepX = -1, _buttonsLeft = -1;

        public event EventHandler MinimizeClicked;
        public event EventHandler CloseClicked;
        public event EventHandler MaximizeClicked;

        // Pixels at 100%, scaled to the screen: the dialogs' bars stayed 36 px
        // tall at 125% and 150% (the main window sets its bar's height itself).
        public TitleBar()
        {
            Height = Dp.Of(this, 36);
            Dock = DockStyle.Top;
            TabStop = false;
            _close = MakeButton(Icons.Close);
            _close.Click += delegate { if (CloseClicked != null) CloseClicked(this, EventArgs.Empty); };
            _min = MakeButton(Icons.Minus);
            _min.Click += delegate { if (MinimizeClicked != null) MinimizeClicked(this, EventArgs.Empty); };
            _max = MakeButton(Icons.Maximize);
            _max.AccessibleName = "Maximizar";
            _max.Visible = false;
            _max.Click += delegate { RaiseMaximize(); };
            Controls.Add(_close);
            Controls.Add(_max);
            Controls.Add(_min);
        }

        public bool ShowMaximize
        {
            get { return _showMaximize; }
            set { if (_showMaximize == value) return; _showMaximize = value; PerformLayout(); Invalidate(); }
        }

        // The window enlarged: □ shows the way back (and says so).
        public bool Maximized
        {
            get { return _maximized; }
            set
            {
                if (_maximized == value) return;
                _maximized = value;
                _max.Icon = value ? Icons.Restore : Icons.Maximize;
                _max.AccessibleName = value ? "Restaurar o tamanho" : "Maximizar";
            }
        }

        private void RaiseMaximize() { if (_showMaximize && MaximizeClicked != null) MaximizeClicked(this, EventArgs.Empty); }

        public bool ShowMinimize
        {
            get { return _showMinimize; }
            set { _showMinimize = value; PerformLayout(); Invalidate(); }
        }

        private static IconButton MakeButton(string icon)
        {
            var b = new IconButton { Icon = icon, Role = ButtonRole.Ghost, CornerRadius = 6 };
            b.Size = new Size(Dp.Of(b, 32), Dp.Of(b, 26));
            b.TabStop = false;
            return b;
        }

        public void AddTool(IconButton b)
        {
            b.Role = ButtonRole.Ghost;
            b.Size = new Size(Dp.Of(b, 32), Dp.Of(b, 26));
            b.CornerRadius = 6;
            b.TabStop = false;
            _tools.Add(b);
            Controls.Add(b);
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_close == null || _min == null) return;   // Height is set before the buttons exist
            int bw = _close.Width;
            int y = (Height - _close.Height) / 2;
            int x = Width - Dp.Of(this, 6);
            _close.Location = new Point(x - bw, y);
            x -= bw + Dp.Of(this, 2);
            _max.Visible = _showMaximize;
            if (_showMaximize) { _max.Location = new Point(x - bw, y); x -= bw + Dp.Of(this, 2); }
            _min.Visible = _showMinimize;
            if (_showMinimize) { _min.Location = new Point(x - bw, y); x -= bw; }
            _buttonsLeft = x;
            if (_tools.Count > 0)
            {
                _sepX = x - Dp.Of(this, 7);
                x -= Dp.Of(this, 14);
                for (int i = _tools.Count - 1; i >= 0; i--)
                {
                    _tools[i].Location = new Point(x - _tools[i].Width, y);
                    x -= _tools[i].Width + Dp.Of(this, 2);
                }
            }
            else _sepX = -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                // 3.5.16: a double click on the bar is □, as on any window's;
                // enlarged, the window stays put (as a maximised one does).
                if (e.Clicks >= 2) RaiseMaximize();
                else
                {
                    var f = FindForm();
                    var chrome = f as ChromeForm;
                    if (f != null && (chrome == null || chrome.CanDragWindow)) Native.BeginWindowDrag(f.Handle);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var form = FindForm() as ChromeForm;
            if (form != null && form.ArtBackground)
            {
                form.PaintGlass(g, this, null);
                using (var b = new SolidBrush(Color.FromArgb(210, T.TitleBar))) g.FillRectangle(b, ClientRectangle);
            }
            else using (var b = new SolidBrush(T.TitleBar)) g.FillRectangle(b, ClientRectangle);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);

            int x = Dp.Of(this, 12);
            // The room kept for the buttons on the right (□ and the tools too).
            int buttons = Math.Max(Dp.Of(this, 120), _buttonsLeft > 0 ? Width - _buttonsLeft + Dp.Of(this, 8) : 0) + ReserveRight;
            if (!string.IsNullOrEmpty(Badge))
            {
                int side = Dp.Of(this, 20), cy = Height / 2;
                var box = new Rectangle(x - Dp.Of(this, 2), cy - side / 2, side, side);
                Draw.FillRounded(g, box, Dp.Of(this, 6), Color.FromArgb(46, T.Accent));
                int icon = Dp.Of(this, 13);
                Icons.Paint(g, Badge, new Rectangle(box.Left + (side - icon) / 2, box.Top + (side - icon) / 2, icon, icon), T.Accent);
                x += Dp.Of(this, 24);
            }
            else if (ShowAppDot)
            {
                int cy = Height / 2, dot = Dp.Of(this, 20);
                AppBrand.Paint(g, new Rectangle(x - Dp.Of(this, 2), cy - dot / 2, dot, dot));
                x += Dp.Of(this, 24);
            }
            string title = HideTitle ? "" : Title ?? "";
            if (string.IsNullOrEmpty(Subtitle))
                Draw.Text(g, title, Fonts.Title, T.TextSecondary, new Rectangle(x, 0, Width - x - buttons, Height), ContentAlignment.MiddleLeft);
            else
            {
                // A long title ends in "…" before the buttons (it ran under them),
                // and the subtitle goes when no room is left for it.
                int room = Math.Max(0, Width - x - buttons - Dp.Of(this, 4));
                int tw = title.Length > 0 ? Math.Min(Draw.MeasureText(title, Fonts.Title, 0f).Width, room) : 0;
                if (tw > 0) Draw.Text(g, title, Fonts.Title, T.TextSecondary, new Rectangle(x, 0, tw + Dp.Of(this, 4), Height), ContentAlignment.MiddleLeft);
                int sx = x + (tw > 0 ? tw + Dp.Of(this, 6) : 0);
                if (Width - sx - buttons >= Dp.Of(this, 24))
                    Draw.Text(g, (tw > 0 ? "· " : "") + Subtitle, Fonts.Capsule, T.Muted, new Rectangle(sx, 0, Width - sx - buttons, Height), ContentAlignment.MiddleLeft);
            }
            int half = Dp.Of(this, 8);
            if (_sepX > 0)
                using (var p = new Pen(T.Border)) g.DrawLine(p, _sepX, Height / 2 - half, _sepX, Height / 2 + half);
            base.OnPaint(e);
        }
    }

    // Small factories for the labels every screen uses.
    public static class Kit
    {
        public static TextLabel Eyebrow(Control parent, string text, int x, int y, int w)
        {
            var l = new TextLabel { Text = text, Font = Fonts.Eyebrow, Location = new Point(x, y), Size = new Size(w, 16), Muted = true, Tag = "muted" };
            parent.Controls.Add(l);
            return l;
        }

        public static TextLabel Text(Control parent, string text, Font font, int x, int y, int w, int h, ContentAlignment align)
        {
            var l = new TextLabel { Text = text, Font = font, Location = new Point(x, y), Size = new Size(w, h), TextAlign = align, Wrap = h >= 30 };
            parent.Controls.Add(l);
            return l;
        }

        public static TextLabel Muted(Control parent, string text, Font font, int x, int y, int w, int h, ContentAlignment align)
        {
            var l = Text(parent, text, font, x, y, w, h, align);
            l.Muted = true;
            l.Tag = "muted";
            return l;
        }

        public static TextLabel Secondary(Control parent, string text, Font font, int x, int y, int w, int h, ContentAlignment align)
        {
            var l = Text(parent, text, font, x, y, w, h, align);
            l.Secondary = true;
            return l;
        }

        // 3.3.3: a window that grew (a note, a longer text) stays on its screen:
        // at the bottom edge it went on under the taskbar.
        public static void KeepOnScreen(Form f)
        {
            if (f == null || !f.IsHandleCreated || !f.Visible) return;
            var wa = Screen.FromControl(f).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(wa.Right - f.Width, f.Left)), y = Math.Max(wa.Top, Math.Min(wa.Bottom - f.Height, f.Top));
            if (x != f.Left || y != f.Top) f.Location = new Point(x, y);
        }

        // Re-applies the colour role to every themed label in a tree.
        public static void Retint(Control root, Theme t)
        {
            foreach (Control c in root.Controls)
            {
                var tl = c as TextLabel;
                if (tl != null) tl.ApplyTheme(t);
                var l = c as Label;
                if (l != null && (string)l.Tag == "muted") l.ForeColor = t.Muted;
                if (c.Controls.Count > 0) Retint(c, t);
            }
        }
    }
}
