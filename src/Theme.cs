using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch
{
    public class Theme
    {
        public string Name;
        public Color Background;
        public Color Surface;       // panels, inputs
        public Color SurfaceHover;
        public Color Border;
        public Color Text;
        public Color Muted;
        public Color Accent;
        public Color AccentText;
        public Color Danger;
        public Color Success;
        public Color Warning;
        public bool IsDark;

        // Derived tokens: computed from the base palette so custom colours
        // stay coherent without asking the user for eight more values.
        public Color TitleBar { get { return IsDark ? Darken(Background, 0.22) : Darken(Background, 0.04); } }
        public Color Input { get { return IsDark ? Darken(Background, 0.02) : Darken(Surface, 0.04); } }
        public Color Divider { get { return Blend(Surface, Border, 0.5); } }
        public Color AccentSoft { get { return Color.FromArgb(36, Accent); } }
        public Color TextSecondary { get { return Blend(Text, Muted, 0.35); } }
        public Color Ghost { get { return IsDark ? Lighten(Surface, 0.08) : Darken(Surface, 0.06); } }

        // 3.6: the accent as a fill, moved away from the words on it until
        // they read (4.5:1 and a little over). The accent itself stays for
        // lines, rings and icons.
        public Color AccentFill { get { return Cached(ref _fill, Accent, AccentText, 4.8); } }
        public Color AccentFillHover { get { return Luminance(AccentText) > 0.5 ? Darken(AccentFill, 0.13) : Lighten(AccentFill, 0.13); } }
        // The accent as words on a card.
        public Color AccentInk { get { return Cached(ref _ink, Accent, Surface, IsDark ? 6.8 : 4.8); } }
        public Color DangerFill { get { return Cached(ref _danger, Danger, Color.White, 4.8); } }
        public Color DangerInk { get { return Cached(ref _dangerInk, Danger, Surface, 5.4); } }
        public Color WarningInk { get { return Cached(ref _warningInk, Warning, Surface, 5.4); } }
        public Color SuccessInk { get { return Cached(ref _successInk, Success, Surface, 5.4); } }
        // A button at rest, the option chosen in a set, the item picked, a box.
        public Color Raised { get { return IsDark ? Lighten(Surface, 0.035) : Surface; } }
        public Color RaisedBorder { get { return IsDark ? Lighten(Border, 0.03) : Darken(Border, 0.04); } }
        public Color Selected { get { return IsDark ? Blend(Lighten(Surface, 0.10), Accent, 0.09) : Blend(Darken(Surface, 0.09), Accent, 0.09); } }
        public Color Picked { get { return Blend(Surface, Accent, IsDark ? 0.10 : 0.09); } }
        public Color Box { get { return IsDark ? Lighten(Surface, 0.05) : Surface; } }

        private struct Pair { public int A, B; public bool Has; public Color Value; }
        private Pair _fill, _ink, _danger, _dangerInk, _warningInk, _successInk;

        private static Color Cached(ref Pair p, Color c, Color other, double want)
        {
            int a = c.ToArgb(), b = other.ToArgb();
            if (!p.Has || p.A != a || p.B != b) p = new Pair { A = a, B = b, Has = true, Value = Apart(c, other, want) };
            return p.Value;
        }

        // WCAG's contrast between two opaque colours (1 to 21).
        public static double Contrast(Color a, Color b)
        {
            double x = Relative(a), y = Relative(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Relative(Color c) { return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B); }
        private static double Channel(int v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }

        // `c` moved away from `other`, a little at a time, until they contrast
        // enough (or no further is possible).
        internal static Color Apart(Color c, Color other, double want)
        {
            bool lighter = Relative(other) < 0.18;
            for (int i = 0; i < 60 && Contrast(c, other) < want; i++) c = lighter ? Lighten(c, 0.025) : Darken(c, 0.025);
            return c;
        }

        // Words on a fill of any colour: white or near-black, the one that reads best.
        public static Color On(Color back)
        {
            var dark = Color.FromArgb(14, 24, 22);
            return Contrast(Color.White, back) >= Contrast(dark, back) ? Color.White : dark;
        }

        public static readonly string[] PresetNames = { "Escuro", "Claro", "Meia-noite", "Grafite" };

        public static Theme Preset(string name)
        {
            switch (name)
            {
                case "Claro":
                    return new Theme
                    {
                        Name = name, IsDark = false,
                        Background = Color.FromArgb(246, 246, 248),
                        Surface = Color.FromArgb(255, 255, 255),
                        SurfaceHover = Color.FromArgb(236, 236, 240),
                        Border = Color.FromArgb(220, 220, 226),
                        Text = Color.FromArgb(28, 28, 32),
                        Muted = Color.FromArgb(110, 110, 120),
                        Accent = Color.FromArgb(0, 120, 212),
                        AccentText = Color.White,
                        Danger = Color.FromArgb(214, 68, 68),
                        Success = Color.FromArgb(34, 150, 96),
                        Warning = Color.FromArgb(196, 140, 20)
                    };
                case "Meia-noite":
                    return new Theme
                    {
                        Name = name, IsDark = true,
                        Background = Color.FromArgb(14, 18, 30),
                        Surface = Color.FromArgb(24, 30, 48),
                        SurfaceHover = Color.FromArgb(34, 42, 64),
                        Border = Color.FromArgb(44, 52, 76),
                        Text = Color.FromArgb(226, 232, 245),
                        Muted = Color.FromArgb(130, 140, 165),
                        Accent = Color.FromArgb(96, 165, 250),
                        AccentText = Color.FromArgb(10, 14, 24),
                        Danger = Color.FromArgb(240, 82, 82),
                        Success = Color.FromArgb(74, 222, 128),
                        Warning = Color.FromArgb(250, 204, 21)
                    };
                case "Grafite":
                    return new Theme
                    {
                        Name = name, IsDark = true,
                        Background = Color.FromArgb(36, 36, 36),
                        Surface = Color.FromArgb(48, 48, 48),
                        SurfaceHover = Color.FromArgb(60, 60, 60),
                        Border = Color.FromArgb(72, 72, 72),
                        Text = Color.FromArgb(235, 235, 235),
                        Muted = Color.FromArgb(150, 150, 150),
                        Accent = Color.FromArgb(255, 149, 0),
                        AccentText = Color.FromArgb(30, 20, 0),
                        Danger = Color.FromArgb(235, 80, 80),
                        Success = Color.FromArgb(90, 200, 120),
                        Warning = Color.FromArgb(240, 190, 40)
                    };
                default:
                    // 3.0: a cooler dark (#141A1D), from the approved redesign.
                    return new Theme
                    {
                        Name = "Escuro", IsDark = true,
                        Background = Color.FromArgb(20, 26, 29),
                        Surface = Color.FromArgb(28, 36, 39),
                        SurfaceHover = Color.FromArgb(38, 48, 47),
                        Border = Color.FromArgb(46, 58, 61),
                        Text = Color.FromArgb(232, 237, 235),
                        Muted = Color.FromArgb(142, 155, 152),
                        Accent = Color.FromArgb(76, 175, 130),
                        AccentText = Color.FromArgb(12, 24, 18),
                        Danger = Color.FromArgb(214, 68, 68),
                        Success = Color.FromArgb(120, 220, 160),
                        Warning = Color.FromArgb(240, 190, 60)
                    };
            }
        }

        // Preset plus the user's overrides. A custom background re-derives the
        // panel and text colours from its brightness, so a light background
        // never ends up with light text on it.
        public static Theme Resolve(Settings s)
        {
            var t = Preset(s.ThemeName);
            Color c;
            if (TryParseHex(s.BackgroundHex, out c))
            {
                t.Background = c;
                t.IsDark = Luminance(c) < 0.45;
                t.Surface = t.IsDark ? Lighten(c, 0.08) : Darken(c, 0.04);
                t.SurfaceHover = t.IsDark ? Lighten(c, 0.14) : Darken(c, 0.09);
                t.Border = t.IsDark ? Lighten(c, 0.20) : Darken(c, 0.14);
                t.Text = t.IsDark ? Color.FromArgb(232, 232, 236) : Color.FromArgb(28, 28, 32);
                t.Muted = t.IsDark ? Color.FromArgb(150, 150, 160) : Color.FromArgb(105, 105, 115);
            }
            if (TryParseHex(s.AccentHex, out c))
            {
                t.Accent = c;
                t.AccentText = Luminance(c) < 0.5 ? Color.White : Color.FromArgb(20, 20, 24);
            }
            return t;
        }

        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static bool TryParseHex(string hex, out Color c)
        {
            c = Color.Empty;
            if (string.IsNullOrEmpty(hex)) return false;
            try
            {
                var h = hex.TrimStart('#');
                if (h.Length != 6) return false;
                c = Color.FromArgb(
                    Convert.ToInt32(h.Substring(0, 2), 16),
                    Convert.ToInt32(h.Substring(2, 2), 16),
                    Convert.ToInt32(h.Substring(4, 2), 16));
                return true;
            }
            catch { return false; }
        }

        public static double Luminance(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        public static Color Lighten(Color c, double amount) { return Blend(c, Color.White, amount); }
        public static Color Darken(Color c, double amount) { return Blend(c, Color.Black, amount); }

        public static Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // Paints every stock control in a tree. Custom controls pick the
        // theme up through IThemed instead.
        public void Apply(Control root)
        {
            ApplyTo(root);
            foreach (Control c in root.Controls) Apply(c);
        }

        private void ApplyTo(Control c)
        {
            var themed = c as IThemed;
            if (themed != null) { themed.ApplyTheme(this); return; }

            if (c is Form) { c.BackColor = Background; c.ForeColor = Text; return; }

            if (c is Button)
            {
                var b = (Button)c;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = Border;
                b.FlatAppearance.MouseOverBackColor = SurfaceHover;
                b.BackColor = Surface;
                b.ForeColor = Text;
                return;
            }
            if (c is TextBox || c is NumericUpDown || c is ComboBox || c is ListView || c is ListBox)
            {
                c.BackColor = Surface;
                c.ForeColor = Text;
                var tb = c as TextBox; if (tb != null) tb.BorderStyle = BorderStyle.FixedSingle;
                var nu = c as NumericUpDown; if (nu != null) nu.BorderStyle = BorderStyle.FixedSingle;
                var cb = c as ComboBox; if (cb != null) cb.FlatStyle = FlatStyle.Flat;
                var lv = c as ListView; if (lv != null) lv.BorderStyle = BorderStyle.FixedSingle;
                return;
            }
            if (c is CheckBox || c is RadioButton || c is Label || c is GroupBox)
            {
                c.BackColor = Color.Transparent;
                c.ForeColor = Text;
                return;
            }
            if (c is Panel || c is TabPage || c is FlowLayoutPanel || c is TableLayoutPanel)
            {
                // Transparent panels stay transparent so a background image shows through.
                if (c.BackColor != Color.Transparent) c.BackColor = Background;
                c.ForeColor = Text;
                return;
            }
            c.ForeColor = Text;
        }
    }

    public interface IThemed
    {
        void ApplyTheme(Theme t);
    }

    // Segoe MDL2 Assets glyphs, built from code points so the source stays
    // pure ASCII whatever encoding the compiler assumes.
    public static class Glyph
    {
        public static readonly Font Font = new Font("Segoe MDL2 Assets", 12f);
        public static readonly Font FontLarge = new Font("Segoe MDL2 Assets", 15f);

        private static string G(int codePoint) { return ((char)codePoint).ToString(); }

        public static readonly string Record   = G(0xE7C8);
        public static readonly string Play     = G(0xE768);
        public static readonly string Stop     = G(0xE71A);
        public static readonly string Pause    = G(0xE769);
        public static readonly string Settings = G(0xE713);
        public static readonly string Edit     = G(0xE70F);
        public static readonly string Save     = G(0xE74E);
        public static readonly string Open     = G(0xE8E5);
        public static readonly string Repeat   = G(0xE8EE);
        public static readonly string Delete   = G(0xE74D);
        public static readonly string Up       = G(0xE74A);
        public static readonly string Down     = G(0xE74B);
        public static readonly string Eye      = G(0xE7B3);
        public static readonly string Clock    = G(0xE823);
        public static readonly string Check    = G(0xE73E);
        public static readonly string Close    = G(0xE711);
        public static readonly string Add      = G(0xE710);
        public static readonly string Warning  = G(0xE7BA);
        public static readonly string Info     = G(0xE946);
        public static readonly string Pin      = G(0xE718);
        public static readonly string Back     = G(0xE72B);
        public static readonly string Circle   = G(0xEA3A);
        public static readonly string Dot      = G(0x25CF);   // filled circle, any font
        public static readonly string Minimize = G(0xE921);
        public static readonly string ChromeClose = G(0xE8BB);
        public static readonly string Remove   = G(0xE738);
        public static readonly string Folder   = G(0xE8B7);
        public static readonly string Photo    = G(0xE91B);
        public static readonly string Color    = G(0xE790);
        public static readonly string Keyboard = G(0xE765);
        public static readonly string Equalizer = G(0xE9E9);
        public static readonly string Window   = G(0xE8A7);
    }
}
