using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: what it does, at a glance, in the small window's card: the game's
    // picture with the places it clicks (or a sign, when it has none to
    // show) and a few words beside it.
    internal sealed class StepsGlance : ThemedControl, ICutCheck, IRefit
    {
        internal const int High = 84;      // at 100%
        private readonly StepPhoto _photo = new StepPhoto { Plain = true };
        private string _sign = "", _head = "", _body = "";
        private bool _live;

        internal StepsGlance()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            Controls.Add(_photo);
        }

        internal string HeadWords { get { return _head; } }
        internal string BodyWords { get { return _body; } }

        // `scene` null: `sign` in the picture's place (`live`: in red).
        internal void Show(StepScene scene, Bitmap photo, string sign, bool live, string head, string body)
        {
            _sign = scene == null ? sign ?? "" : "";
            _live = live;
            _head = head ?? "";
            _body = body ?? "";
            if (scene != null) _photo.Show(scene, photo, "");
            _photo.Visible = scene != null;
            AccessibleName = _head + (_body.Length > 0 ? ". " + _body : "");
            Invalidate();
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        private Rectangle Art { get { return new Rectangle(0, 0, S(148), Height); } }
        private Rectangle Words { get { int x = S(148 + 14); return new Rectangle(x, 0, Math.Max(S(40), Width - x), Height); } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); _photo.Bounds = Art; }
        public void Refit() { _photo.Bounds = Art; }

        private int HeadHeight { get { return Draw.MeasureWrappedHeight(_head, Fonts.Semi, Words.Width) + S(1); } }
        private int BodyHeight { get { return _body.Length == 0 ? 0 : S(3) + Draw.MeasureWrappedHeight(_body, Fonts.Small, Words.Width) + S(1); } }

        // The words take more than its height: all of them go to a tooltip.
        internal bool Cut { get { return Width > 0 && Height > 0 && HeadHeight + BodyHeight > Height; } }
        public string CutReport() { return Cut ? "\"" + _head + " · " + _body + "\" precisa de " + (HeadHeight + BodyHeight) + " px de altura, tem " + Height : null; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (_sign.Length > 0)
            {
                var a = Art;
                var box = new Rectangle(a.X, a.Y, a.Width - 1, a.Height - 1);
                Draw.FillRounded(g, box, S(10), T.Input);
                Draw.StrokeRounded(g, box, S(10), T.Border, 1f);
                int d = S(54), i = S(26);
                var round = new Rectangle(a.X + (a.Width - d) / 2, a.Y + (a.Height - d) / 2, d, d);
                using (var b = new SolidBrush(Theme.Blend(T.Input, _live ? T.Danger : T.Accent, T.IsDark ? 0.17 : 0.13))) g.FillEllipse(b, round);
                Icons.Paint(g, _sign, new Rectangle(round.X + (d - i) / 2, round.Y + (d - i) / 2, i, i), _live ? T.DangerInk : T.AccentInk);
            }
            var w = Words;
            int head = Math.Min(HeadHeight, Height), body = Math.Min(BodyHeight, Height - head), y = (Height - head - body) / 2;
            Draw.Text(g, _head, Fonts.Semi, T.Text, new Rectangle(w.X, y, w.Width, head), ContentAlignment.TopLeft, 0f, true);
            if (body > S(12)) Draw.Text(g, _body, Fonts.Small, T.TextSecondary, new Rectangle(w.X, y + head + S(3), w.Width, body - S(3)), ContentAlignment.TopLeft, 0f, true);
        }
    }
}
