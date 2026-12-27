using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: what the macro does, in the Controle's wide card: where it clicks,
    // when, and the step chosen in words. Read only: "Editar passos" opens the
    // editor. An auto-clicker, a recording and the choice of a window have no
    // steps: the same card says what goes on instead.
    internal sealed class StepsView : Card, ICutCheck, IRefit
    {
        internal readonly IconButton PhotoWay = new IconButton { Icon = Icons.Photo, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, MenuArrow = true, Inset = 10 };
        internal readonly IconButton Edit = new IconButton { Icon = Icons.List, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Inset = 10, AccessibleName = "Editar passos" };
        internal readonly IconButton Again = new IconButton { Icon = Icons.Record, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Inset = 10, AccessibleName = "Gravar de novo" };
        internal readonly StepPhoto Photo = new StepPhoto();
        internal readonly StepBars Bars = new StepBars();
        internal readonly StepCard Step = new StepCard();
        internal readonly CenterView Center = new CenterView();
        private StepScene _scene;
        private int _at;
        private bool _center, _photoWay;
        private Rectangle _title;
        private const string Usual = "O que ele faz";
        private string _head = Usual;

        internal StepsView(ToolTip tips)
        {
            Radius = 12;
            AccessibleName = Usual;
            AccessibleRole = AccessibleRole.Grouping;
            Photo.Tips = Bars.Tips = tips;
            foreach (Control c in new Control[] { PhotoWay, Edit, Again, Photo, Bars, Step, Center }) Controls.Add(c);
            Photo.Picked += Choose;
            Bars.Picked += Choose;
            Step.Before.Click += delegate { Choose(_at - 1); };
            Step.After.Click += delegate { Choose(_at + 1); };
            tips.SetToolTip(PhotoWay, "A foto mostra em cima de quê ele clica");
            tips.SetToolTip(Edit, "Ver e mudar cada passo: lugar, tempo, tecla");
            tips.SetToolTip(Again, "Grava por cima deste. A versão de agora vai para a Lixeira");
            tips.SetToolTip(Step.Before, "Passo anterior");
            tips.SetToolTip(Step.After, "Próximo passo");
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        internal int At { get { return _at; } }
        internal StepScene Scene { get { return _scene; } }
        internal bool Centered { get { return _center; } }

        // The macro's steps. `keep`: the same macro as before, so the step
        // chosen stays. `canPhoto`: a picture can be put behind them.
        internal void ShowSteps(Macro m, bool keep, Bitmap photo, bool canPhoto, string missing, bool locked)
        {
            _center = false;
            _head = Usual;
            _scene = new StepScene(m);
            _photoWay = canPhoto;
            PhotoWay.AccessibleName = m.VisualReference != null ? "Foto do jogo" : "Pôr a foto do jogo";
            PhotoWay.Enabled = Edit.Enabled = Again.Enabled = !locked;
            Photo.Show(_scene, photo, photo != null ? "" : missing);
            int at = keep ? Math.Min(_at, _scene.Count - 1) : 0;
            _at = -1;
            Bars.Show(_scene, Math.Max(0, at));
            Choose(Math.Max(0, at));
            Lay();
            Invalidate();
        }

        // Something else in the middle (Center is filled by the caller).
        internal void ShowCenter(string head)
        {
            _center = true;
            _head = head ?? Usual;
            _scene = null;
            Lay();
            Invalidate();
        }

        // Past the last step comes the first: a lap.
        private void Choose(int i)
        {
            int n = _scene == null ? 0 : _scene.Count;
            if (n == 0) { _at = 0; Step.Show(_scene, 0); return; }
            i = (i % n + n) % n;
            if (i == _at) return;
            _at = i;
            Bars.Select(i);
            Photo.Select(i, Bars.From, Bars.To);
            Step.Show(_scene, i);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        // The least it asks for: the picture gives way first.
        internal int HeightAt(int width)
        {
            if (_center) return S(14 + 30 + 12 + 14) + Center.HeightAt(width - S(32));
            return S(14 + 30 + 12 + 160 + 12) + Bars.HeightNow + S(12) + Step.LeastHeight + S(14);
        }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int x = S(16), w = Math.Max(1, Width - S(32)), y = S(14);
            PhotoWay.Visible = !_center && _photoWay;
            Edit.Visible = Again.Visible = Photo.Visible = Bars.Visible = Step.Visible = !_center;
            Center.Visible = _center;
            int right = x + w, titleW = Draw.MeasureText(_head, Fonts.Caption, 0f).Width + S(4);
            if (!_center)
            {
                // The buttons lose their words, the picture's first, before the title.
                var all = _photoWay ? new[] { PhotoWay, Edit, Again } : new[] { Edit, Again };
                int[] order = _photoWay ? new[] { 0, 2, 1 } : new[] { 1, 0 };
                var widths = new int[all.Length];
                int need = titleW;
                for (int i = 0; i < all.Length; i++)
                {
                    all[i].Caption = all[i].AccessibleName;
                    widths[i] = all[i].NaturalWidth;
                    need += widths[i] + S(8);
                }
                foreach (int i in order)
                {
                    if (need <= w) break;
                    int bare = S(all[i].MenuArrow ? 50 : 34);
                    need -= widths[i] - bare;
                    widths[i] = bare;
                    all[i].Caption = "";
                }
                for (int i = all.Length - 1; i >= 0; i--)
                {
                    right -= widths[i];
                    all[i].Bounds = new Rectangle(right, y, widths[i], S(30));
                    right -= S(8);
                }
            }
            _title = new Rectangle(x, y, Math.Max(S(20), right - x), S(30));
            y += S(30 + 12);
            if (_center) { Center.Bounds = new Rectangle(x, y, w, Math.Max(1, Height - y - S(14))); return; }
            int bars = Bars.HeightNow, room = Height - y - S(12) - bars - S(12) - S(14);
            // The words' card a little taller where there is room; the rest is the picture's.
            int card = Math.Max(Step.LeastHeight, Math.Min(S(72), room - (int)(w * 0.516)));
            int photo = Math.Max(1, room - card);
            Photo.Bounds = new Rectangle(x, y, w, photo);
            y += photo + S(12);
            Bars.Bounds = new Rectangle(x, y, w, bars);
            y += bars + S(12);
            Step.Bounds = new Rectangle(x, y, w, card);
        }

        public string CutReport()
        {
            if (Width <= 0 || Height <= 0) return null;
            int need = Draw.MeasureText(_head, Fonts.Caption, 0f).Width;
            if (need > _title.Width) return "\"" + _head + "\" precisa de " + need + " px, tem " + _title.Width;
            return HeightAt(Width) > Height + 1 ? "os passos precisam de " + HeightAt(Width) + " px de altura, têm " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Draw.Text(Prep(e), _head, Fonts.Caption, T.Text, _title, ContentAlignment.MiddleLeft);
        }
    }
}
