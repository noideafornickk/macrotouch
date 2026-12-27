using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.6: the parts of the flow's page around the map: the line under the
    // title, the tools at the map's foot, what the page says over the map, and
    // two rows of the flow's settings.

    // How it stands now, in a sentence under the title. Always in the same
    // place: nothing under it moves when it changes. With one way to act on it
    // and, when it can go, its ✕, right after the words.
    public class TitleLine : ThemedControl, IRefit
    {
        public enum Tone { Plain, Ended, Refused, Live }

        public readonly LinkButton Way = new LinkButton { Visible = false };
        public readonly IconButton Dismiss = new IconButton { Icon = Icons.Close, Role = ButtonRole.Ghost, CornerRadius = 5, Visible = false };
        private Tone _tone;
        private string _icon = "", _words = "";
        private bool _way, _close;

        public TitleLine()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            Controls.Add(Way);
            Controls.Add(Dismiss);
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        public string Words { get { return _words; } }
        public Tone Now { get { return _tone; } }
        internal bool WayShown { get { return _way; } }
        internal bool CloseShown { get { return _close; } }

        // `way`: what its button says ("" none); `close`: what the ✕ does ("" none).
        public void Set(Tone tone, string icon, string words, string way, string close)
        {
            bool said = _words != (words ?? "");
            _tone = tone;
            _icon = icon ?? "";
            _words = words ?? "";
            _way = !string.IsNullOrEmpty(way);
            _close = !string.IsNullOrEmpty(close);
            Way.Caption = way ?? "";
            Way.AccessibleName = way ?? "";
            Dismiss.AccessibleName = close ?? "";
            AccessibleName = _words;
            Way.Visible = _way;
            Dismiss.Visible = _close;
            Place();
            Invalidate();
            if (said && IsHandleCreated) AccessibilityNotifyClients(tone == Tone.Plain ? AccessibleEvents.NameChange : AccessibleEvents.SystemAlert, -1);
        }

        private Font WordsFont { get { return _tone == Tone.Plain ? Fonts.Small : Fonts.SmallBold; } }
        private int IconRoom { get { return _icon.Length == 0 ? 0 : S(14) + S(7); } }
        private int WordsWidth { get { return Draw.MeasureText(_words, WordsFont, 0f).Width + S(2); } }
        private int EndRoom { get { return (_way ? Way.NaturalWidth + S(4) : 0) + (_close ? S(20) + S(4) : 0); } }
        private int WordsRoom { get { return Math.Max(0, Width - IconRoom - EndRoom); } }
        // Whether the sentence ends in "…" here: the page says it whole elsewhere.
        internal bool Cut { get { return WordsWidth > WordsRoom; } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }
        public void Refit() { Place(); }

        private void Place()
        {
            int x = IconRoom + Math.Min(WordsWidth, WordsRoom) + S(4);
            if (_way) { Way.Bounds = new Rectangle(x, 0, Way.NaturalWidth, Height); x = Way.Right + S(4); }
            if (_close) Dismiss.Bounds = new Rectangle(x, 0, S(20), Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var ink = _tone == Tone.Refused ? T.WarningInk : _tone == Tone.Live ? T.SuccessInk : _tone == Tone.Ended ? T.Text : T.TextSecondary;
            if (_icon.Length > 0)
            {
                var r = new Rectangle(0, (Height - S(14)) / 2, S(14), S(14));
                if (Draw.OnPhoto(this)) Icons.Paint(g, _icon, Draw.ShadeAt(this, r), Draw.ShadeOf(T));
                Icons.Paint(g, _icon, r, ink);
            }
            var box = new Rectangle(IconRoom, 0, WordsRoom, Height);
            Draw.ArtShade(g, this, T, _words, WordsFont, box, ContentAlignment.MiddleLeft, 0f, false);
            Draw.Text(g, _words, WordsFont, ink, box, ContentAlignment.MiddleLeft);
        }
    }

    // A few tools side by side, floating over what they act on.
    public class ToolGroup : ThemedControl, IPlate
    {
        public readonly List<int> Dividers = new List<int>();   // where a line parts two of them

        public ToolGroup() { TabStop = false; AccessibleRole = AccessibleRole.ToolBar; }

        internal static Color PaperOf(Theme t) { return Theme.Blend(t.Surface, t.Text, 0.025); }

        private int S(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, S(10), PaperOf(T));
            Draw.StrokeRounded(g, box, S(10), T.RaisedBorder, 1f);
            using (var pen = new Pen(T.RaisedBorder))
                foreach (int x in Dividers) g.DrawLine(pen, x, S(9), x, Height - S(9));
        }
    }

    // What the page says, over the map: until it is about something else, or a
    // click sends it away. The theme's colours turned over, so that it never
    // passes for a part of the drawing.
    public class PageNotice : ThemedControl, ICutCheck
    {
        private bool _good;

        public PageNotice()
        {
            TabStop = false;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Alert;
        }

        public bool Good { get { return _good; } set { _good = value; Invalidate(); } }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        private Color Back { get { return Theme.Blend(T.Text, T.Background, 0.04); } }
        private int Around { get { return S(14) + S(15) + S(9) + S(10) + S(12) + S(12); } }

        // As narrow as its words, at most `most`; longer, it takes more lines.
        public Size SizeFor(int most)
        {
            int natural = Draw.MeasureText(Text ?? "", Fonts.Control, 0f).Width + S(2);
            int w = Math.Min(Math.Max(S(140), most), natural + Around);
            return new Size(w, S(9) + Math.Max(S(18), Draw.MeasureWrappedHeight(Text ?? "", Fonts.Control, w - Around)) + S(9));
        }

        public string CutReport()
        {
            if (Width <= 0 || string.IsNullOrEmpty(Text)) return null;
            int need = S(18) + Draw.MeasureWrappedHeight(Text, Fonts.Control, Width - Around);
            return need > Height + 1 ? "\"" + Text + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AccessibleName = Text;
            Invalidate();
            if (IsHandleCreated && !string.IsNullOrEmpty(Text)) AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            var back = Back;
            var ink = T.Background;
            Draw.FillRounded(g, box, S(10), back);
            Draw.StrokeRounded(g, box, S(10), Color.FromArgb(90, T.Background), 1f);
            int side = S(15);
            Icons.Paint(g, _good ? Icons.Check : Icons.Info, new Rectangle(S(14), (Height - side) / 2, side, side),
                        Theme.Apart(_good ? T.Success : T.Accent, back, 4.5));
            var words = new Rectangle(S(14) + side + S(9), 0, Width - Around, Height);
            Draw.Text(g, Text, Fonts.Control, ink, words, ContentAlignment.MiddleLeft, 0f, true);
            Icons.Paint(g, Icons.Close, new Rectangle(Width - S(12) - S(12), (Height - S(12)) / 2, S(12), S(12)),
                        Hover ? ink : Theme.Blend(ink, back, 0.35));
        }
    }

    // "Tecla que roda e para": the key it has, and the way to change it.
    public class KeyLine : ThemedControl, ICutCheck, IRefit
    {
        public readonly LinkButton Change = new LinkButton { Caption = "Mudar", AccessibleName = "Mudar a tecla que roda e para" };
        private string _key = "";

        public KeyLine() { TabStop = false; Controls.Add(Change); }

        private const string Words = "Tecla que roda e para";
        private int S(int v) { return LogicalToDeviceUnits(v); }
        public string Key
        {
            get { return _key; }
            set
            {
                _key = value ?? "";
                Change.Caption = _key.Length == 0 ? "Escolher" : "Mudar";
                AccessibleName = Words + ": " + KeyWords;
                Place();
                Invalidate();
            }
        }
        private string KeyWords { get { return _key.Length == 0 ? "nenhuma" : _key; } }
        private int KeyWidth { get { return Draw.MeasureText(KeyWords, Fonts.SmallBold, 0f).Width + S(16); } }
        private int Room { get { return Math.Max(S(60), Width - Change.NaturalWidth - S(4) - KeyWidth - S(10)); } }
        public int HeightAt(int width)
        {
            int room = Math.Max(S(60), width - Change.NaturalWidth - S(4) - KeyWidth - S(10));
            return Math.Max(S(26), Draw.MeasureWrappedHeight(Words, Fonts.Control, room) + S(2));
        }

        public string CutReport()
        {
            int need = Width <= 0 ? 0 : HeightAt(Width);
            return need > Height + 1 ? "\"" + Words + "\" precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }
        public void Refit() { Place(); }
        private void Place() { Change.Bounds = new Rectangle(Width - Change.NaturalWidth, (Height - S(24)) / 2, Change.NaturalWidth, S(24)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            Draw.Text(g, Words, Fonts.Control, T.Text, new Rectangle(0, 0, Room, Height), ContentAlignment.MiddleLeft, 0f, true);
            var pill = new Rectangle(Width - Change.NaturalWidth - S(4) - KeyWidth, (Height - S(20)) / 2, KeyWidth - 1, S(20));
            Draw.FillRounded(g, pill, S(5), T.Selected);
            Draw.Text(g, KeyWords, Fonts.SmallBold, _key.Length == 0 ? T.Muted : T.Text, pill, ContentAlignment.MiddleCenter);
        }
    }

    // A handful of a round's photos, side by side: a click opens them all. The
    // pictures are its own.
    public class ThumbStrip : ThemedControl
    {
        public const int Most = 5;
        private readonly List<Bitmap> _pics = new List<Bitmap>();
        private bool _down;

        public ThumbStrip()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        private int S(int v) { return LogicalToDeviceUnits(v); }
        public int Count { get { return _pics.Count; } }

        public void Show(IEnumerable<Bitmap> pictures)
        {
            Clear();
            if (pictures != null) foreach (var p in pictures) if (p != null) _pics.Add(p);
            Invalidate();
        }

        private void Clear()
        {
            foreach (var p in _pics) p.Dispose();
            _pics.Clear();
        }

        protected override void Dispose(bool disposing) { if (disposing) Clear(); base.Dispose(disposing); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; base.OnMouseUp(e); }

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
            int n = Math.Max(1, _pics.Count), gap = S(4), radius = S(5);
            float w = (Width - gap * (Most - 1)) / (float)Most;
            for (int i = 0; i < _pics.Count; i++)
            {
                var r = Rectangle.Round(new RectangleF(i * (w + gap), 0, w - 1, Height - 1));
                var pic = _pics[i];
                using (var path = Draw.Rounded(r, radius))
                using (var brush = new TextureBrush(pic, WrapMode.Clamp))
                {
                    // Covered whole, from its middle.
                    float k = Math.Max(r.Width / (float)pic.Width, r.Height / (float)pic.Height);
                    brush.TranslateTransform(r.Left + (r.Width - pic.Width * k) / 2f, r.Top + (r.Height - pic.Height * k) / 2f);
                    brush.ScaleTransform(k, k);
                    var before = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.FillPath(brush, path);
                    g.InterpolationMode = before;
                }
                if (Hover && !_down) Draw.FillRounded(g, r, radius, Color.FromArgb(26, 255, 255, 255));
                Draw.StrokeRounded(g, r, radius, T.RaisedBorder, 1f);
            }
            if (ShowsFocus && n > 0) Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), radius, Color.FromArgb(200, T.Accent), 1f);
        }
    }
}
