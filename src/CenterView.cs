using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: one thing to know or to do, in the middle of a card: a picture or a
    // sign, a few words and at most three buttons. How an auto-clicker
    // clicks, a free side, a macro waiting to be recorded for a flow.
    internal sealed class CenterView : ThemedControl, IPlate, ICutCheck, IRefit
    {
        private readonly List<IconButton> _ways = new List<IconButton>();
        private string _sign = "", _under = "", _head = "", _body = "", _foot = "";
        private Bitmap _picture;      // the owner's
        private bool _live, _boxed = true, _tile, _warn;
        private int _bodyWidth = 380;
        private Rectangle _art, _headAt, _bodyAt, _footAt;

        internal CenterView()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
        }

        // With a paper of its own (inside a card); without: on the card itself.
        internal bool Boxed { get { return _boxed; } set { _boxed = value; Invalidate(); } }
        // The sign on a small square instead of the circle (a whole page of
        // it), in the colour of a warning when something went wrong.
        internal bool Tile { get { return _tile; } set { _tile = value; Lay(); Invalidate(); } }
        internal bool Warn { get { return _warn; } set { _warn = value; Invalidate(); } }
        internal int BodyWidth { get { return _bodyWidth; } set { _bodyWidth = value; Lay(); Invalidate(); } }

        // Its buttons, in order. The first takes them all in.
        internal void SetWays(params IconButton[] ways)
        {
            foreach (var b in _ways) Controls.Remove(b);
            _ways.Clear();
            foreach (var b in ways)
            {
                b.CaptionFont = Fonts.Control;
                b.AccessibleName = b.Caption;
                _ways.Add(b);
                Controls.Add(b);
                b.ApplyTheme(T);
            }
            Lay();
        }

        // `sign`: an icon in a circle ("" none; `live`: in red); `picture`:
        // instead of it, with `under` written on it.
        internal void Set(string sign, bool live, Bitmap picture, string under, string head, string body, string foot)
        {
            _sign = sign ?? "";
            _live = live;
            _picture = picture;
            _under = under ?? "";
            _head = head ?? "";
            _body = body ?? "";
            _foot = foot ?? "";
            AccessibleName = _head;
            AccessibleDescription = _body;
            Lay();
            Invalidate();
        }

        internal string HeadWords { get { return _head; } }
        internal string BodyWords { get { return _body; } }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        internal int HeightAt(int width) { return Column(width, 0, false) + S(28); }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int h = Column(Width, 0, false);
            Column(Width, Math.Max(S(10), (Height - h) / 2), true);
        }

        private int Column(int width, int y, bool place)
        {
            int top = y, room = Math.Max(S(120), width - S(32));
            if (_picture != null)
            {
                int w = Math.Min(room, S(420)), h = (int)Math.Round(w * (double)_picture.Height / Math.Max(1, _picture.Width));
                if (h > S(250)) { h = S(250); w = (int)Math.Round(h * (double)_picture.Width / Math.Max(1, _picture.Height)); }
                if (place) _art = new Rectangle((width - w) / 2, y, w, h);
                y += h + S(22);
            }
            else if (_sign.Length > 0)
            {
                int d = S(_tile ? 76 : 136);
                if (place) _art = new Rectangle((width - d) / 2, y, d, d);
                y += d + S(18);
            }
            else if (place) _art = Rectangle.Empty;
            int hh = _head.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_head, Fonts.Page, room) + S(2);
            if (place) _headAt = new Rectangle((width - room) / 2, y, room, hh);
            if (hh > 0) y += hh + S(12);
            int bw = Math.Min(room, S(_bodyWidth)), bh = _body.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_body, Fonts.Lead, bw) + S(2);
            if (place) _bodyAt = new Rectangle((width - bw) / 2, y, bw, bh);
            if (bh > 0) y += bh;
            if (_ways.Count > 0) y = Buttons(width, room, y + S(18), place);
            if (_foot.Length > 0)
            {
                int fh = Draw.MeasureWrappedHeight(_foot, Fonts.Small, room) + S(2);
                y += S(14);
                if (place) _footAt = new Rectangle((width - room) / 2, y, room, fh);
                y += fh;
            }
            return y - top;
        }

        // Side by side while they fit; else one under the other.
        private int Buttons(int width, int room, int y, bool place)
        {
            int gap = S(8), all = -gap, h = S(38);
            foreach (var b in _ways) all += WidthOf(b) + gap;
            if (all <= room)
            {
                int x = (width - all) / 2;
                foreach (var b in _ways)
                {
                    int w = WidthOf(b), bh = b.Hint.Length > 0 ? S(44) : h;
                    if (place) b.Bounds = new Rectangle(x, y, w, bh);
                    x += w + gap;
                    h = Math.Max(h, bh);
                }
                return y + h;
            }
            foreach (var b in _ways)
            {
                int w = Math.Min(room, WidthOf(b));
                if (place) b.Bounds = new Rectangle((width - w) / 2, y, w, h);
                y += h + gap;
            }
            return y - gap;
        }

        private static int WidthOf(IconButton b) { return b.WidthWithHint + 2; }

        public string CutReport()
        {
            int need = Width <= 0 ? 0 : Column(Width, 0, false);
            return need > Height ? "\"" + _head + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (_boxed)
            {
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, box, S(10), T.Input);
                Draw.StrokeRounded(g, box, S(10), T.Border, 1f);
            }
            if (_picture != null) PaintPicture(g);
            else if (_sign.Length > 0 && _tile)
            {
                Draw.FillRounded(g, _art, S(20), Theme.Blend(_boxed ? T.Input : T.Surface, _warn ? T.Warning : T.Accent, T.IsDark ? 0.17 : 0.13));
                int d = S(34);
                Icons.Paint(g, _sign, new Rectangle(_art.X + (_art.Width - d) / 2, _art.Y + (_art.Height - d) / 2, d, d), _warn ? T.WarningInk : T.AccentInk);
            }
            else if (_sign.Length > 0)
            {
                var tint = _live ? T.Danger : T.Accent;
                using (var halo = new SolidBrush(Color.FromArgb(T.IsDark ? 26 : 20, tint))) g.FillEllipse(halo, _art);
                var round = Rectangle.Inflate(_art, -S(14), -S(14));
                using (var b = new SolidBrush(Theme.Blend(_boxed ? T.Input : T.Surface, tint, T.IsDark ? 0.17 : 0.13))) g.FillEllipse(b, round);
                int d = S(46);
                Icons.Paint(g, _sign, new Rectangle(round.X + (round.Width - d) / 2, round.Y + (round.Height - d) / 2, d, d), _live ? T.DangerInk : T.AccentInk);
            }
            Draw.Text(g, _head, Fonts.Page, T.Text, _headAt, ContentAlignment.TopCenter, 0f, true);
            Draw.Text(g, _body, Fonts.Lead, T.TextSecondary, _bodyAt, ContentAlignment.TopCenter, 0f, true);
            if (_foot.Length > 0) Draw.Text(g, _foot, Fonts.Small, T.Muted, _footAt, ContentAlignment.TopCenter, 0f, true);
        }

        private void PaintPicture(Graphics g)
        {
            if (_art.Width < 4 || _art.Height < 4) return;
            using (var made = new Bitmap(_art.Width, _art.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var on = Graphics.FromImage(made))
                {
                    on.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    on.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    on.DrawImage(_picture, new Rectangle(0, 0, made.Width, made.Height));
                }
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                using (var brush = new TextureBrush(made, System.Drawing.Drawing2D.WrapMode.Clamp))
                using (var path = Draw.Rounded(_art, S(12)))
                {
                    brush.TranslateTransform(_art.X, _art.Y);
                    g.FillPath(brush, path);
                }
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Default;
            }
            if (_under.Length == 0) return;
            int w = Math.Min(_art.Width - S(16), Draw.MeasureText(_under, Fonts.Small, 0f).Width + S(18));
            var tag = new Rectangle(_art.X + S(8), _art.Bottom - S(30), w, S(22));
            Draw.FillRounded(g, tag, S(6), Color.FromArgb(205, 11, 16, 18));
            Draw.Text(g, _under, Fonts.Small, Color.FromArgb(225, 232, 230), new Rectangle(tag.X + S(9), tag.Y, tag.Width - S(12), tag.Height), ContentAlignment.MiddleLeft);
        }
    }

    // 3.6: the same with the whole card to itself and, over it while there is
    // still something to choose, the question and its answers.
    internal sealed class CenterCard : Card, ICutCheck, IRefit
    {
        internal readonly CenterView Center = new CenterView { Boxed = false, BodyWidth = 460 };
        internal readonly Segmented Where = new Segmented { Fill = true };
        private readonly string _ask;
        private bool _asks;
        private Rectangle _askAt;

        internal bool Syncing { get; private set; }    // set while the answer comes from the window

        internal CenterCard(string ask, params string[] answers)
        {
            Radius = 12;
            AccessibleRole = AccessibleRole.Grouping;
            _ask = ask;
            Where.AccessibleName = ask;
            Where.SetItems(answers);
            Where.Visible = false;
            Controls.Add(Where);
            Controls.Add(Center);
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        internal void Choose(bool asks, int answer)
        {
            Syncing = true;
            try { Where.SelectedIndex = answer; }
            finally { Syncing = false; }
            _asks = asks;
            Where.Visible = asks;
            Lay();
            Invalidate();
        }

        private int Over { get { return _asks ? S(16 + 34 + 6) : S(8); } }
        internal int HeightAt(int width) { return Over + Center.HeightAt(width - S(32)) + S(8); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int words = Draw.MeasureText(_ask, Fonts.Control, 0f).Width + S(4), seg = Math.Min(S(260), Math.Max(S(120), Width - S(32 + 12) - words)), x = (Width - words - S(12) - seg) / 2;
            _askAt = new Rectangle(x, S(16), words, S(34));
            Where.Bounds = new Rectangle(x + words + S(12), S(16), seg, S(34));
            Center.Bounds = new Rectangle(S(16), Over, Math.Max(1, Width - S(32)), Math.Max(1, Height - Over - S(8)));
        }

        public string CutReport() { return Width > 0 && Height > 0 && HeightAt(Width) > Height + 1 ? "o cartão precisa de " + HeightAt(Width) + " px de altura, tem " + Height : null; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_asks) Draw.Text(Prep(e), _ask, Fonts.Control, T.TextSecondary, _askAt, ContentAlignment.MiddleLeft);
        }
    }
}
