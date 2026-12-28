using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Pieces of the 3.0 window (the approved redesign): the tiles under
    // Rodar, Rodar itself, the card with the game's icon behind it, the line
    // that opens the drawer, the target chip, the drawer's tabs and boxes,
    // and a scroll host for the pages. Every inner measure follows the
    // display scale, so they also look right at 125% and 150%.

    internal static class Dp
    {
        public static float U(Control c) { return c.DeviceDpi / 96f; }
        public static int Of(Control c, float v) { return (int)Math.Round(v * c.DeviceDpi / 96.0); }
    }

    // A control that draws text of its own and can say when a piece of it
    // does not fit. The layout test asks every control that knows how.
    public interface ICutCheck
    {
        string CutReport();   // null when everything shows whole
    }

    // One of the three buttons under Rodar: icon on top, caption below and,
    // optionally, a small line under the caption (the key that does the same).
    public class TileButton : IconButton
    {
        public TileButton()
        {
            Size = new Size(116, 66);
            CornerRadius = 10;
        }

        public override int MinimumWidthForCaption
        {
            get
            {
                if (string.IsNullOrEmpty(Caption)) return 0;
                int w = Draw.MeasureText(Caption, Fonts.Tile, 0f).Width;
                if (!string.IsNullOrEmpty(Hint)) w = Math.Max(w, Draw.MeasureText(Hint, Fonts.Tiny, 0f).Width);
                return w + Dp.Of(this, 12);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            Color back, fore, border;
            switch (Role)
            {
                case ButtonRole.Accent: back = T.AccentFill; fore = T.AccentText; border = Color.Empty; break;
                case ButtonRole.Success: back = T.Success; fore = Theme.On(T.Success); border = Color.Empty; break;
                case ButtonRole.Danger: back = T.DangerFill; fore = Color.White; border = Color.Empty; break;
                case ButtonRole.DangerOutline: back = T.Raised; fore = T.DangerInk; border = Color.FromArgb(140, T.Danger); break;
                default: back = T.Raised; fore = T.Text; border = T.RaisedBorder; break;
            }
            if (!Enabled)
            {
                back = Theme.Blend(back, T.Background, 0.55);
                fore = Theme.Blend(fore, T.Background, 0.5);
                if (border != Color.Empty) border = Color.FromArgb(border.A, Theme.Blend(border, T.Background, 0.5));
            }
            else if (Pressed) back = Theme.Darken(back, 0.12);
            else if (Hover) back = Role == ButtonRole.Neutral || Role == ButtonRole.DangerOutline ? (T.IsDark ? Theme.Lighten(back, 0.045) : T.SurfaceHover)
                                 : Role == ButtonRole.Accent ? T.AccentFillHover : Theme.Luminance(fore) > 0.5 ? Theme.Darken(back, 0.11) : Theme.Lighten(back, 0.11);

            int radius = (int)Math.Round(CornerRadius * u);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, rect, radius, back);
            if (border != Color.Empty) Draw.StrokeRounded(g, rect, radius, border, 1f);
            if (Focused && ShowFocusCues) Draw.StrokeRounded(g, rect, radius, Color.FromArgb(160, T.Accent), 1f);

            int ic = (int)Math.Round(18 * u);
            int top = (int)Math.Round((string.IsNullOrEmpty(Hint) ? 12 : 9) * u);
            Icons.Paint(g, Icon, new Rectangle((Width - ic) / 2, top, ic, ic), fore);
            int capY = top + ic + (int)Math.Round(3 * u);
            int capH = (int)Math.Round(18 * u);
            Draw.Text(g, Caption, Fonts.Tile, fore, new Rectangle(2, capY, Width - 4, capH), ContentAlignment.MiddleCenter);
            if (!string.IsNullOrEmpty(Hint))
                Draw.Text(g, Hint, Fonts.Tiny, Color.FromArgb(Enabled ? 190 : 150, fore),
                    new Rectangle(2, capY + capH - (int)Math.Round(3 * u), Width - 4, (int)Math.Round(13 * u)), ContentAlignment.MiddleCenter);
        }
    }

    // Rodar: the big accent button, with the key in a small box beside the
    // caption. Parar turns it red. Its glow is painted by the card under it.
    public class PlayButton : IconButton
    {
        public PlayButton()
        {
            Size = new Size(348, 50);
            CornerRadius = 12;
            Role = ButtonRole.Accent;
        }

        // 3.6: the wide Controle's, in larger letters.
        public bool Large { get; set; }
        private Font WordsFont { get { return Large ? Fonts.Page : Fonts.Play; } }

        public override int MinimumWidthForCaption
        {
            get
            {
                if (string.IsNullOrEmpty(Caption)) return 0;
                return Draw.MeasureText(Caption, WordsFont, 0f).Width + Dp.Of(this, 20 + 8 + 28);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            // (Neutral: a wait that this lets go of; it neither runs nor stops.)
            bool danger = Role == ButtonRole.Danger, quiet = Role == ButtonRole.Neutral;
            Color back = danger ? T.DangerFill : quiet ? T.Raised : T.AccentFill;
            Color fore = danger ? Color.White : quiet ? T.Text : T.AccentText;
            if (!Enabled)
            {
                back = Theme.Blend(back, T.Background, 0.55);
                fore = Theme.Blend(fore, T.Background, 0.5);
            }
            else if (Pressed) back = Theme.Darken(back, 0.12);
            else if (Hover) back = danger ? Theme.Darken(back, 0.11) : quiet ? T.SurfaceHover : T.AccentFillHover;

            int radius = (int)Math.Round(CornerRadius * u);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, rect, radius, back);   // 3.6: flat, as every other filled button
            if (quiet) Draw.StrokeRounded(g, rect, radius, T.RaisedBorder, 1f);
            if (Focused && ShowFocusCues) Draw.StrokeRounded(g, rect, radius, Color.FromArgb(200, T.Text), 1f);

            int ic = (int)Math.Round(20 * u);
            int gap = (int)Math.Round(10 * u);
            int capW = Draw.MeasureText(Caption, WordsFont, 0f).Width;
            int hintW = 0, hintGap = (int)Math.Round(12 * u);
            if (!string.IsNullOrEmpty(Hint)) hintW = Draw.MeasureText(Hint, Fonts.PlayHint, 0f).Width + (int)Math.Round(18 * u);
            int total = ic + gap + capW + (hintW > 0 ? hintGap + hintW : 0);
            if (total > Width - (int)Math.Round(24 * u)) { hintW = 0; total = ic + gap + capW; }
            int x = (Width - total) / 2;
            Icons.Paint(g, Icon, new Rectangle(x, (Height - ic) / 2, ic, ic), fore);
            x += ic + gap;
            Draw.Text(g, Caption, WordsFont, fore, new Rectangle(x, 0, capW + 4, Height), ContentAlignment.MiddleLeft);
            x += capW + hintGap;
            if (hintW > 0)
            {
                int hb = (int)Math.Round(24 * u);
                var box = new Rectangle(x, (Height - hb) / 2, hintW, hb);
                // 3.6: the key on a darker paper, its words in the button's full ink.
                Draw.FillRounded(g, box, (int)Math.Round(5 * u), Theme.Blend(back, Theme.Luminance(fore) > 0.5 ? Color.Black : Color.White, 0.24));
                Draw.Text(g, Hint, Fonts.PlayHint, fore, box, ContentAlignment.MiddleCenter);
            }
        }
    }

    // The card of the selected automation. Behind its content, the game's
    // own icon, large, grey and faded, running out past the top right edge;
    // under Rodar, a soft glow in the button's colour.
    public class HeroCard : Card
    {
        private Image _source;
        private Bitmap _mark;
        private string _markKey = "";
        public Control Glow;        // the control whose glow is painted under it

        private const int MarkTop = -46;   // above the card, in pixels at 100%

        public HeroCard() { Radius = 10; }

        public Image Watermark
        {
            get { return _source; }
            set
            {
                if (ReferenceEquals(value, _source)) return;
                _source = value;
                Invalidate();
            }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            _markKey = "";   // the tint follows the theme's text colour
        }

        private Bitmap MarkFor(int size)
        {
            if (_source == null || size <= 0) return null;
            string key = RuntimeHelpersKey(_source) + "|" + size + "|" + T.Text.ToArgb() + "|" + T.IsDark;
            if (_mark != null && key == _markKey) return _mark;
            if (_mark != null) { _mark.Dispose(); _mark = null; }
            _mark = BuildMark(_source, size, T.Text, T.IsDark ? 0.24 : 0.16);
            _markKey = key;
            return _mark;
        }

        private static string RuntimeHelpersKey(object o)
        {
            return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o).ToString();
        }

        // The icon as a silhouette in the text colour. Its own light and dark
        // parts survive as more or less opacity, and a radial fade (strongest
        // a little right of centre, gone at the far edge) keeps it from
        // reading as a stamp.
        internal static Bitmap BuildMark(Image source, int size, Color tint, double opacity)
        {
            var scaled = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, size, size));
            }
            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, size, size);
            var src = scaled.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dst = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = src.Stride;
                var inBytes = new byte[stride * size];
                var outBytes = new byte[dst.Stride * size];
                System.Runtime.InteropServices.Marshal.Copy(src.Scan0, inBytes, 0, inBytes.Length);
                double cx = size * 0.58, cy = size * 0.44;
                double far = Math.Sqrt(0.58 * 0.58 + 0.56 * 0.56) * size;
                double inner = 0.42 * far, outer = 0.74 * far;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int i = y * stride + x * 4;
                        int o = y * dst.Stride + x * 4;
                        double a = inBytes[i + 3] / 255.0;
                        if (a <= 0) continue;
                        double lum = (0.0722 * inBytes[i] + 0.7152 * inBytes[i + 1] + 0.2126 * inBytes[i + 2]) / 255.0;
                        double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        double mask = d <= inner ? 1 : d >= outer ? 0 : 1 - (d - inner) / (outer - inner);
                        double alpha = a * (0.45 + 0.55 * lum) * opacity * mask;
                        outBytes[o] = tint.B;
                        outBytes[o + 1] = tint.G;
                        outBytes[o + 2] = tint.R;
                        outBytes[o + 3] = (byte)Math.Max(0, Math.Min(255, Math.Round(alpha * 255)));
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(outBytes, 0, dst.Scan0, outBytes.Length);
            }
            finally
            {
                scaled.UnlockBits(src);
                result.UnlockBits(dst);
                scaled.Dispose();
            }
            return result;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Draw.Rounded(r, (int)Math.Round(Radius * u)))
            {
                var form = FindForm() as ChromeForm;
                if (form != null && form.ArtBackground) form.PaintGlass(g, this, path);
                using (var b = new SolidBrush(Color.FromArgb(Alpha, T.Surface))) g.FillPath(b, path);

                int size = (int)Math.Round(236 * u);
                var mark = MarkFor(size);
                if (mark != null)
                {
                    var state = g.Save();
                    g.SetClip(path);
                    g.DrawImage(mark, Width - size + (int)Math.Round(54 * u), (int)Math.Round(MarkTop * u), size, size);
                    g.Restore(state);
                }
                PaintGlow(g, u);
                using (var pen = new Pen(Color.FromArgb(Math.Min(255, Alpha + 40), T.Border))) g.DrawPath(pen, path);
            }
        }

        // A few widening, fading rounded rectangles under the button: the
        // browser's box-shadow, drawn by hand.
        private void PaintGlow(Graphics g, float u)
        {
            if (Glow == null || !Glow.Enabled || Glow.Parent != this) return;
            var b = Glow.Bounds;
            var btn = Glow as IconButton;
            Color c = btn != null && btn.Role == ButtonRole.Danger ? T.Danger : T.Accent;
            int steps = 7;
            for (int i = steps; i >= 1; i--)
            {
                int grow = (int)Math.Round(i * 2.2 * u);
                var rr = new Rectangle(b.X - grow + (int)Math.Round(2 * u), b.Y - grow + (int)Math.Round(8 * u),
                                       b.Width + grow * 2 - (int)Math.Round(4 * u), b.Height + grow * 2 - (int)Math.Round(8 * u));
                int alpha = (int)Math.Round(26.0 * (steps - i + 1) / steps);
                Draw.FillRounded(g, rr, (int)Math.Round((12 + i * 2) * u), Color.FromArgb(alpha, c));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _mark != null) { _mark.Dispose(); _mark = null; }
            base.Dispose(disposing);
        }
    }

    // "Roblox · 1366×768": a small capsule with the target's icon (or a
    // status dot) and a short text. The whole description lives in the
    // tooltip, so the capsule can end in "…" on purpose.
    public class ChipLabel : TextLabel
    {
        public Image Image;
        public Color DotColor = Color.Empty;

        public ChipLabel()
        {
            Font = Fonts.Chip;
            Size = new Size(140, 24);
            Ellipsis = true;   // the whole description is in the tooltip
        }

        public int PreferredChipWidth
        {
            get
            {
                float u = Dp.U(this);
                int lead = Image != null ? (int)Math.Round(14 * u) : DotColor != Color.Empty ? (int)Math.Round(8 * u) : 0;
                int textW = Draw.MeasureText(Text ?? "", Font, 0f).Width;
                return (int)Math.Round(9 * u) + lead + (lead > 0 ? (int)Math.Round(6 * u) : 0) + textW + (int)Math.Round(11 * u);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, Height / 2, T.Input);
            Draw.StrokeRounded(g, r, Height / 2, T.Border, 1f);
            int x = (int)Math.Round(9 * u);
            if (Image != null)
            {
                int ic = (int)Math.Round(14 * u);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Image, new Rectangle(x, (Height - ic) / 2, ic, ic));
                x += ic + (int)Math.Round(6 * u);
            }
            else if (DotColor != Color.Empty)
            {
                int d = (int)Math.Round(8 * u);
                using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, x, (Height - d) / 2, d, d);
                x += d + (int)Math.Round(6 * u);
            }
            Draw.Text(g, Text, Font, T.Muted, new Rectangle(x, 0, Math.Max(4, Width - x - (int)Math.Round(9 * u)), Height), ContentAlignment.MiddleLeft);
        }
    }

    // "Tela do PC · [icon] Roblox · 5 passos": the line under the macro's
    // name. The prefix, the game's icon and the rest; the rest gives way
    // with "…" and the whole text stays in the tooltip.
    public class SubLine : ThemedControl, ICutCheck
    {
        public string Prefix = "";
        public string Suffix = "";
        public Image Icon;
        public Font TextFont = Fonts.Info;

        public SubLine() { Size = new Size(300, 18); TabStop = false; }

        public string FullText { get { return Prefix + Suffix; } }

        private int NeedWidth()
        {
            float u = Dp.U(this);
            int w = Draw.MeasureText(Draw.KeepTrailingSpace(Prefix), TextFont, 0f).Width;
            if (Icon != null) w += (int)Math.Round(20 * u);
            w += Draw.MeasureText(Suffix, TextFont, 0f).Width;
            return w;
        }

        public string CutReport()
        {
            int need = NeedWidth();
            return need > Width + 1 ? "linha \"" + FullText + "\" precisa de " + need + " px, tem " + Width : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var c = T.Muted;
            int x = 0;
            string prefix = Draw.KeepTrailingSpace(Prefix);   // "Tela do PC · " keeps its last space
            int pw = Draw.MeasureText(prefix, TextFont, 0f).Width;
            Draw.Text(g, prefix, TextFont, c, new Rectangle(0, 0, pw + 2, Height), ContentAlignment.MiddleLeft);
            x += pw;
            if (Icon != null)
            {
                int ic = (int)Math.Round(16 * u);
                x += (int)Math.Round(2 * u);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Icon, new Rectangle(x, (Height - ic) / 2, ic, ic));
                x += ic + (int)Math.Round(2 * u);
            }
            Draw.Text(g, Suffix, TextFont, c, new Rectangle(x, 0, Math.Max(4, Width - x), Height), ContentAlignment.MiddleLeft);
        }
    }

    // "⚙ Tela do PC · 2x · Até parar  ›": the line under the card that
    // opens (and closes) the drawer beside the window.
    public class SummaryLine : Card, ICutCheck
    {
        private bool _open;
        public SummaryLine()
        {
            Cursor = Cursors.Hand;
            Size = new Size(376, 44);
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
        }

        public bool Open { get { return _open; } set { if (_open == value) return; _open = value; Invalidate(); } }

        public string CutReport()
        {
            float u = Dp.U(this);
            int room = Width - (int)Math.Round((12 + 16 + 10 + 10 + 16 + 12) * u);
            int need = Draw.MeasureText(Text ?? "", Fonts.Semi, 0f).Width;
            return need > room ? "resumo \"" + Text + "\" precisa de " + need + " px, tem " + room : null;
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Draw.Rounded(r, (int)Math.Round(Radius * u)))
            {
                var form = FindForm() as ChromeForm;
                if (form != null && form.ArtBackground) form.PaintGlass(g, this, path);
                using (var b = new SolidBrush(Color.FromArgb(Alpha, Hover ? T.SurfaceHover : T.Surface))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(Math.Min(255, Alpha + 40), ShowsFocus ? Theme.Blend(T.Border, T.Accent, 0.6) : T.Border))) g.DrawPath(pen, path);
            }
            int ic = (int)Math.Round(16 * u);
            int x = (int)Math.Round(12 * u);
            Icons.Paint(g, Icons.Gear, new Rectangle(x, (Height - ic) / 2, ic, ic), T.Muted);
            x += ic + (int)Math.Round(10 * u);
            int right = Width - (int)Math.Round(12 * u) - ic;
            Draw.Text(g, Text, Fonts.Semi, T.Text, new Rectangle(x, 0, Math.Max(4, right - x - (int)Math.Round(10 * u)), Height), ContentAlignment.MiddleLeft);
            Icons.Paint(g, _open ? Icons.Left : Icons.Right, new Rectangle(right, (Height - ic) / 2, ic, ic), T.Muted);
        }
    }

    // The drawer's two tabs (Como rodar · Detalhes), the way the redesign
    // draws them: plain words, the chosen one on a raised background.
    public class TabStrip : ThemedControl, ICutCheck
    {
        public readonly List<string> Items = new List<string>();
        private int _sel;
        private int _hoverIdx = -1;
        public event EventHandler SelectedIndexChanged;

        public TabStrip()
        {
            Size = new Size(200, 30);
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

        private Rectangle[] Cells()
        {
            float u = Dp.U(this);
            var cells = new Rectangle[Items.Count];
            int x = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                int w = Draw.MeasureText(Items[i], Fonts.Tab, 0f).Width + (int)Math.Round(20 * u);
                cells[i] = new Rectangle(x, 0, w, Height);
                x += w + (int)Math.Round(2 * u);
            }
            return cells;
        }

        public string CutReport()
        {
            var cells = Cells();
            if (cells.Length == 0) return null;
            int right = cells[cells.Length - 1].Right;
            return right > Width ? "as abas vão até " + right + " px numa largura de " + Width : null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            var cells = Cells();
            for (int i = 0; i < cells.Length; i++) if (cells[i].Contains(e.Location)) h = i;
            if (h != _hoverIdx) { _hoverIdx = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hoverIdx = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            var cells = Cells();
            for (int i = 0; i < cells.Length; i++) if (cells[i].Contains(e.Location)) { Focus(); SelectedIndex = i; }   // the focus first, as in Segmented
            base.OnMouseDown(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && _sel > 0) { SelectedIndex = _sel - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Right && _sel < Items.Count - 1) { SelectedIndex = _sel + 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Home && Items.Count > 0 && _sel != 0) { SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End && Items.Count > 0 && _sel != Items.Count - 1) { SelectedIndex = Items.Count - 1; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var cells = Cells();
            for (int i = 0; i < cells.Length; i++)
            {
                var c = cells[i];
                var box = new Rectangle(c.X, c.Y, c.Width - 1, c.Height - 1);
                if (i == _sel) Draw.FillRounded(g, box, (int)Math.Round(7 * u), T.Surface);
                else if (i == _hoverIdx) Draw.FillRounded(g, box, (int)Math.Round(7 * u), Color.FromArgb(120, T.Ghost));
                Draw.Text(g, Items[i], Fonts.Tab, i == _sel ? T.Text : T.Muted, c, ContentAlignment.MiddleCenter);
                if (i == _sel && ShowsFocus) Draw.StrokeRounded(g, box, (int)Math.Round(7 * u), Color.FromArgb(120, T.Accent), 1f);
            }
        }
    }

    // A note with the info icon: "[Scroll Lock] para tudo na hora, mesmo com
    // o mouse ocupado." The key, when there is one, sits in its own box at
    // the start of the sentence.
    public class TipBox : ThemedControl, ICutCheck
    {
        public string Key = "";

        public TipBox() { Size = new Size(316, 46); TabStop = false; }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        private Rectangle TextBox()
        {
            float u = Dp.U(this);
            int x = (int)Math.Round((10 + 16 + 10) * u);
            return new Rectangle(x, (int)Math.Round(6 * u), Width - x - (int)Math.Round(10 * u), Height - (int)Math.Round(12 * u));
        }

        private int KeyWidth()
        {
            return string.IsNullOrEmpty(Key) ? 0 : Draw.MeasureText(Key, Fonts.SmallBold, 0f).Width + Dp.Of(this, 12);
        }

        // The sentence split in two: the words that fit on the first line
        // beside the key's box, and the rest, which wraps under it.
        private void Split(int width, out string first, out string rest)
        {
            string text = Text ?? "";
            int kw = KeyWidth();
            if (kw == 0) { first = ""; rest = text; return; }
            int avail = width - kw - Dp.Of(this, 6);
            var words = text.Split(' ');
            string line = "";
            int i = 0;
            for (; i < words.Length; i++)
            {
                string cand = line.Length == 0 ? words[i] : line + " " + words[i];
                if (Draw.MeasureText(cand, Fonts.Capsule, 0f).Width > avail) break;
                line = cand;
            }
            first = line;
            rest = i < words.Length ? string.Join(" ", words, i, words.Length - i) : "";
        }

        private int LineHeight { get { return Draw.MeasureText("Ag", Fonts.Capsule, 0f).Height; } }

        private int TextHeight(int width)
        {
            string first, rest;
            Split(width, out first, out rest);
            int h = first.Length > 0 || KeyWidth() > 0 ? LineHeight : 0;
            if (rest.Length > 0) h += Draw.MeasureWrappedHeight(rest, Fonts.Capsule, width);
            return h;
        }

        public int PreferredHeightFor(int width)
        {
            float u = Dp.U(this);
            int x = (int)Math.Round((10 + 16 + 10) * u);
            int textW = width - x - (int)Math.Round(10 * u);
            return Math.Max((int)Math.Round(34 * u), TextHeight(textW) + (int)Math.Round(14 * u));
        }

        public string CutReport()
        {
            var box = TextBox();
            string first, rest;
            Split(box.Width, out first, out rest);
            int restH = box.Height - (first.Length > 0 || KeyWidth() > 0 ? LineHeight : 0);
            return rest.Length == 0 || Draw.FitsBox(rest, Fonts.Capsule, new Size(box.Width, Math.Max(1, restH)), true) ? null
                : "dica \"" + Text + "\" não cabe em " + box.Size;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, (int)Math.Round(9 * u), Color.FromArgb(178, T.Surface));
            Draw.StrokeRounded(g, r, (int)Math.Round(9 * u), T.Border, 1f);
            int ic = (int)Math.Round(16 * u);
            Icons.Paint(g, Icons.Info, new Rectangle((int)Math.Round(10 * u), (Height - ic) / 2, ic, ic), T.Muted);
            var box = TextBox();
            int lineH = LineHeight;
            int y = box.Y + Math.Max(0, (box.Height - TextHeight(box.Width)) / 2);
            string first, rest;
            Split(box.Width, out first, out rest);
            if (!string.IsNullOrEmpty(Key))
            {
                int kw = KeyWidth();
                int kh = lineH + (int)Math.Round(4 * u);
                var kb = new Rectangle(box.X, y + (lineH - kh) / 2, kw, kh);
                Draw.FillRounded(g, kb, (int)Math.Round(5 * u), T.Input);
                Draw.StrokeRounded(g, kb, (int)Math.Round(5 * u), T.Border, 1f);
                Draw.Text(g, Key, Fonts.SmallBold, T.Text, kb, ContentAlignment.MiddleCenter);
                int fx = kb.Right + (int)Math.Round(6 * u);
                Draw.Text(g, first, Fonts.Capsule, T.Muted, new Rectangle(fx, y, Math.Max(4, box.Right - fx), lineH), ContentAlignment.MiddleLeft);
                y += lineH;
            }
            if (rest.Length > 0)
                Draw.Text(g, rest, Fonts.Capsule, T.Muted, new Rectangle(box.X, y, box.Width, Math.Max(4, box.Bottom - y)), ContentAlignment.TopLeft, 0f, true);
        }
    }

    // One fact of the Detalhes tab: a small caption, the value in bold (with
    // the game's icon when there is one) and a muted note under it.
    public class KvBlock : Card, ICutCheck
    {
        public string Caption = "";
        public string Value = "";
        public string Note = "";
        public string KeyChip = "";     // shown as a key box before the value
        public Image ValueIcon;

        public KvBlock()
        {
            InputStyle = true;
            Radius = 8;
            Size = new Size(316, 60);
        }

        private int Pad { get { return Dp.Of(this, 10); } }

        public int PreferredHeightFor(int width)
        {
            float u = Dp.U(this);
            int h = (int)Math.Round(8 * u);
            if (Caption.Length > 0) h += (int)Math.Round(16 * u);
            if (Value.Length > 0 || KeyChip.Length > 0) h += (int)Math.Round(20 * u);
            if (Note.Length > 0) h += Draw.MeasureWrappedHeight(Note, Fonts.Capsule, width - Pad * 2) + (int)Math.Round(2 * u);
            return h + (int)Math.Round(8 * u);
        }

        public string CutReport()
        {
            float u = Dp.U(this);
            int room = Width - Pad * 2;
            int vw = Draw.MeasureText(Value, Fonts.SemiValue, 0f).Width + (ValueIcon != null ? (int)Math.Round(20 * u) : 0)
                     + (KeyChip.Length > 0 ? Draw.MeasureText(KeyChip, Fonts.SmallBold, 0f).Width + (int)Math.Round(18 * u) : 0);
            if (vw > room) return "valor \"" + Value + "\" precisa de " + vw + " px, tem " + room;
            if (Height < PreferredHeightFor(Width)) return "bloco \"" + Caption + "\" precisa de " + PreferredHeightFor(Width) + " px, tem " + Height;
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float u = Dp.U(this);
            int x = Pad, y = (int)Math.Round(8 * u), w = Width - Pad * 2;
            if (Caption.Length > 0)
            {
                Draw.Text(g, Caption, Fonts.Eyebrow, T.Muted, new Rectangle(x, y, w, (int)Math.Round(16 * u)), ContentAlignment.MiddleLeft);
                y += (int)Math.Round(16 * u);
            }
            if (Value.Length > 0 || KeyChip.Length > 0)
            {
                int lx = x;
                int lh = (int)Math.Round(20 * u);
                if (KeyChip.Length > 0)
                {
                    int kw = Draw.MeasureText(KeyChip, Fonts.SmallBold, 0f).Width + (int)Math.Round(12 * u);
                    var kb = new Rectangle(lx, y + (int)Math.Round(1 * u), kw, lh - (int)Math.Round(2 * u));
                    Draw.FillRounded(g, kb, (int)Math.Round(5 * u), T.Surface);
                    Draw.StrokeRounded(g, kb, (int)Math.Round(5 * u), T.Border, 1f);
                    Draw.Text(g, KeyChip, Fonts.SmallBold, T.Text, kb, ContentAlignment.MiddleCenter);
                    lx += kw + (int)Math.Round(6 * u);
                }
                if (ValueIcon != null)
                {
                    int ic = (int)Math.Round(14 * u);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(ValueIcon, new Rectangle(lx, y + (lh - ic) / 2, ic, ic));
                    lx += ic + (int)Math.Round(6 * u);
                }
                Draw.TextExact(g, Value, Fonts.SemiValue, T.Text, new Rectangle(lx, y, Math.Max(4, x + w - lx), lh), ContentAlignment.MiddleLeft);
                y += lh;
            }
            if (Note.Length > 0)
                Draw.Text(g, Note, Fonts.Capsule, T.Muted, new Rectangle(x, y, w, Math.Max(4, Height - y - (int)Math.Round(6 * u))), ContentAlignment.TopLeft, 0f, true);
        }
    }

    // The second side's place in the small window ("Rodar outro junto"): its
    // edge in dashes, the sign and the words in the middle.
    public class DashedButton : IconButton
    {
        private int U(float v) { return Dp.Of(this, v); }

        public override int MinimumWidthForCaption
        {
            get
            {
                if (string.IsNullOrEmpty(Caption)) return 0;
                return Draw.MeasureText(Caption, Fonts.Semi, 0f).Width + (string.IsNullOrEmpty(Icon) ? 0 : U(16 + 8)) + U(16) * 2 + 2;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            int radius = U(12);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color ink = Enabled ? T.TextSecondary : Theme.Blend(T.Muted, T.Background, 0.5);
            if (Enabled && (Hover || Pressed)) Draw.FillRounded(g, rect, radius, Color.FromArgb(Pressed ? 110 : 70, T.Ghost));
            using (var path = Draw.Rounded(rect, radius))
            using (var pen = new Pen(Theme.Blend(T.Border, T.Muted, Hover ? 0.55 : 0.3), 1f) { DashStyle = DashStyle.Dash })
                g.DrawPath(pen, path);
            if (Focused && ShowFocusCues) Draw.StrokeRounded(g, rect, radius, Color.FromArgb(160, T.Accent), 1f);

            int ic = string.IsNullOrEmpty(Icon) ? 0 : U(16);
            int capW = Draw.MeasureText(Caption, Fonts.Semi, 0f).Width;
            int x = (Width - (ic > 0 ? ic + U(8) : 0) - capW) / 2;
            if (ic > 0)
            {
                Icons.Paint(g, Icon, new Rectangle(x, (Height - ic) / 2, ic, ic), ink);
                x += ic + U(8);
            }
            Draw.Text(g, Caption, Fonts.Semi, ink, new Rectangle(x, 0, capW + 4, Height), ContentAlignment.MiddleLeft);
        }
    }

    // A word that acts like a link ("mudar em Teclas").
    public class LinkText : TextLabel
    {
        private static readonly Font LinkFont = new Font("Segoe UI", 9f, FontStyle.Underline);

        public LinkText()
        {
            Font = LinkFont;
            Cursor = Cursors.Hand;
            AutoSize = true;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
        }

        public override void ApplyTheme(Theme t)
        {
            T = t;
            base.ForeColor = t.Accent;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = Hover || ShowsFocus ? T.Text : T.AccentInk;
            Draw.Text(e.Graphics, Text, Font, c, ClientRectangle, TextAlign);
            // Reached with Tab, the link had no mark at all.
            if (ShowsFocus)
                using (var p = new Pen(Color.FromArgb(160, T.Accent)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    // The top of every page: the title, a line under it, and on the right
    // either "Vale na hora" (the settings pages have no Salvar) or nothing.
    public class PageHeader : ThemedControl, ICutCheck
    {
        public string Title = "";
        public string Subtitle = "";
        public bool Live;               // "Vale na hora"
        public string Badge = "";       // "em breve"

        public PageHeader() { Size = new Size(708, 50); TabStop = false; }

        private int LiveWidth()
        {
            return Live ? Draw.MeasureText("Vale na hora", Fonts.Small, 0f).Width + Dp.Of(this, 12) : 0;
        }

        public string CutReport()
        {
            float u = Dp.U(this);
            int titleW = Draw.MeasureText(Title, Fonts.Page, 0f).Width + (Badge.Length > 0 ? Draw.MeasureText(Badge, Fonts.Tiny, 0f).Width + (int)Math.Round(26 * u) : 0);
            if (titleW > Width) return "título \"" + Title + "\" precisa de " + titleW + " px, tem " + Width;
            int subW = Draw.MeasureText(Subtitle, Fonts.Info, 0f).Width;
            int room = Width - LiveWidth() - (int)Math.Round(8 * u);
            if (subW > room) return "subtítulo \"" + Subtitle + "\" precisa de " + subW + " px, tem " + room;
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            int titleH = (int)Math.Round(28 * u);
            int tw = Draw.MeasureText(Title, Fonts.Page, 0f).Width;
            // 3.5.15 (I14): on the window's photo, with a soft shadow.
            Draw.ArtShade(g, this, T, Title, Fonts.Page, new Rectangle(0, 0, tw + 4, titleH), ContentAlignment.MiddleLeft, 0f, false);
            Draw.Text(g, Title, Fonts.Page, T.Text, new Rectangle(0, 0, tw + 4, titleH), ContentAlignment.MiddleLeft);
            if (Badge.Length > 0)
            {
                string b = Badge;
                int bw = Draw.MeasureText(b, Fonts.Tiny, 0f).Width + (int)Math.Round(14 * u);
                int bh = (int)Math.Round(18 * u);
                var box = new Rectangle(tw + (int)Math.Round(10 * u), (titleH - bh) / 2, bw, bh);
                Draw.StrokeRounded(g, box, bh / 2, Color.FromArgb(110, T.Warning), 1f);
                Draw.Text(g, b, Fonts.Tiny, T.WarningInk, box, ContentAlignment.MiddleCenter);
            }
            int subY = titleH + (int)Math.Round(2 * u);
            Draw.ArtShade(g, this, T, Subtitle, Fonts.Info, new Rectangle(0, subY, Width - LiveWidth(), Height - subY), ContentAlignment.TopLeft, 0f, false);
            Draw.Text(g, Subtitle, Fonts.Info, T.Muted, new Rectangle(0, subY, Width - LiveWidth(), Height - subY), ContentAlignment.TopLeft);
            if (Live)
            {
                int lw = LiveWidth();
                int d = (int)Math.Round(6 * u);
                int ly = subY + (int)Math.Round(4 * u);
                using (var br = new SolidBrush(T.Success)) g.FillEllipse(br, Width - lw, ly + (int)Math.Round(4 * u), d, d);
                Draw.Text(g, "Vale na hora", Fonts.Small, T.Muted, new Rectangle(Width - lw + d + (int)Math.Round(6 * u), ly - (int)Math.Round(2 * u), lw, (int)Math.Round(18 * u)), ContentAlignment.MiddleLeft);
            }
        }
    }

    // A tall page in a window of fixed height: the content moves under a
    // thin bar with the wheel (or by dragging the bar).
    public class ScrollHost : ClearPanel
    {
        public readonly ClearPanel Content = new ClearPanel();
        private readonly ScrollBarThin _bar;
        private readonly HashSet<Control> _tracked = new HashSet<Control>();
        private int _offset;
        private int _contentHeight;

        public ScrollHost()
        {
            Content.Location = Point.Empty;
            Controls.Add(Content);
            _bar = new ScrollBarThin(this);
            Controls.Add(_bar);
            _bar.BringToFront();
            Track(Content);
        }

        // Tab walks the focus down a page taller than the view: the field
        // that gets it comes into view (it stayed below the edge).
        private void Track(Control c)
        {
            if (c == null || c.IsDisposed || !_tracked.Add(c)) return;
            c.ControlAdded += TrackedAdded;
            c.ControlRemoved += TrackedRemoved;
            c.Disposed += TrackedDisposed;
            if (c != Content) c.GotFocus += TrackedFocus;
            foreach (Control child in c.Controls) Track(child);
        }

        private void Untrack(Control c)
        {
            if (c == null || !_tracked.Remove(c)) return;
            c.ControlAdded -= TrackedAdded;
            c.ControlRemoved -= TrackedRemoved;
            c.Disposed -= TrackedDisposed;
            if (c != Content) c.GotFocus -= TrackedFocus;
            foreach (Control child in c.Controls) Untrack(child);
        }

        private void TrackedAdded(object sender, ControlEventArgs e) { Track(e.Control); }
        private void TrackedRemoved(object sender, ControlEventArgs e) { Untrack(e.Control); }
        private void TrackedDisposed(object sender, EventArgs e) { Untrack(sender as Control); }
        private void TrackedFocus(object sender, EventArgs e) { Reveal(sender as Control); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Untrack(Content);
            base.Dispose(disposing);
        }

        public int ContentHeight
        {
            get { return _contentHeight; }
            set { _contentHeight = Math.Max(0, value); Arrange(); }
        }

        public int MaxOffset { get { return Math.Max(0, _contentHeight - ClientSize.Height); } }

        public int Offset
        {
            get { return _offset; }
            set
            {
                int v = Math.Max(0, Math.Min(MaxOffset, value));
                if (v == _offset && Content.Top == -v) return;
                _offset = v;
                Content.Top = -v;
                _bar.Invalidate();
            }
        }

        private void Arrange()
        {
            Content.Size = new Size(ClientSize.Width, Math.Max(ClientSize.Height, _contentHeight));
            int w = Dp.Of(this, 6);
            _bar.Bounds = new Rectangle(ClientSize.Width - w - Dp.Of(this, 1), Dp.Of(this, 2), w, Math.Max(0, ClientSize.Height - Dp.Of(this, 4)));
            _bar.Visible = MaxOffset > 0;
            Offset = _offset;
            _bar.Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        // In proportion to the wheel: 56 px a notch, less for the small
        // steps of a precision touchpad (one full step each ran away).
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _wheelRest += e.Delta * Dp.Of(this, 56);
            int px = _wheelRest / 120;
            _wheelRest -= px * 120;
            Offset -= px;
            Wheel.Handled(e);
            base.OnMouseWheel(e);
        }
        private int _wheelRest;

        // Brings a control of the content into view (a field that gets a
        // message, the page opened on a given row).
        public void Reveal(Control c)
        {
            // A removed/reparented control no longer belongs to this view.
            // It must not move the old scrollbar if focus arrives late.
            if (c == null || c.IsDisposed || (c != Content && !Content.Contains(c))) return;
            int top = 0;
            for (var p = c; p != null && p != Content; p = p.Parent) top += p.Top;
            if (top < _offset) Offset = top - Dp.Of(this, 8);
            else if (top + c.Height > _offset + ClientSize.Height) Offset = top + c.Height - ClientSize.Height + Dp.Of(this, 8);
        }

        private sealed class ScrollBarThin : ThemedControl
        {
            private readonly ScrollHost _host;
            private bool _drag;
            private int _grabY, _grabOffset;

            public ScrollBarThin(ScrollHost host) { _host = host; TabStop = false; Visible = false; }

            private Rectangle Thumb()
            {
                int total = Math.Max(1, _host._contentHeight);
                int view = _host.ClientSize.Height;
                int h = Math.Max(Dp.Of(this, 24), Height * view / total);
                int span = Height - h;
                int y = _host.MaxOffset > 0 ? span * _host._offset / _host.MaxOffset : 0;
                return new Rectangle(0, y, Width, h);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
                var t = Thumb();
                if (t.Contains(e.Location)) { _drag = true; _grabY = e.Y; _grabOffset = _host._offset; }
                else _host.Offset += e.Y < t.Y ? -_host.ClientSize.Height : _host.ClientSize.Height;
                base.OnMouseDown(e);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (_drag)
                {
                    var t = Thumb();
                    int span = Math.Max(1, Height - t.Height);
                    _host.Offset = _grabOffset + (e.Y - _grabY) * _host.MaxOffset / span;
                }
                base.OnMouseMove(e);
            }
            protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
            // The mouse taken away mid-drag: no release comes (see the library's list).
            protected override void OnMouseCaptureChanged(EventArgs e) { _drag = false; Invalidate(); base.OnMouseCaptureChanged(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                if (_host.MaxOffset <= 0) return;
                var t = Thumb();
                Draw.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), Width / 2, Color.FromArgb(70, T.Border));
                Draw.FillRounded(g, new Rectangle(t.X, t.Y, t.Width - 1, t.Height - 1), Width / 2,
                    Hover || _drag ? Theme.Blend(T.Border, T.Text, 0.35) : Theme.Blend(T.Border, T.Text, 0.15));
            }
        }
    }
}
