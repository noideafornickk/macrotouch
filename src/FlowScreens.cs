using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the screens a flow knows, for the Biblioteca: each reaction that
    // is ready and reachable, with where it lives and what it does in the
    // map's own words. The same picture under the same name counts once. The
    // pictures are read when they are drawn, and are its own.
    internal sealed class FlowScreens : IDisposable
    {
        internal sealed class Screen
        {
            public Reaction From;
            public string NodeId = "", Name = "", Line = "";
        }

        public readonly List<Screen> All = new List<Screen>();
        private readonly Flow _flow;
        private RoundRecording _round;
        private bool _looked;
        private readonly Dictionary<string, Bitmap> _pieces = new Dictionary<string, Bitmap>(), _frames = new Dictionary<string, Bitmap>();

        internal FlowScreens(Flow flow)
        {
            _flow = flow;
            if (flow == null) return;
            var places = new FlowPlaces(flow, FlowWords.MacroName(flow.Main));
            var seen = new Dictionary<string, HashSet<string>>();
            foreach (var r in flow.EnabledReactions())
            {
                if (!FlowScope.Ready(r)) continue;
                string name = flow.DisplayNameOf(r), png = r.Images[0].Png ?? "";
                HashSet<string> pictures;
                if (!seen.TryGetValue(name, out pictures)) seen.Add(name, pictures = new HashSet<string>());
                if (!pictures.Add(png)) continue;
                string at = flow.NodeOf(r.Id) ?? "";
                var place = r.Everywhere ? null : places.Of(at);
                string line = FlowWords.Line(r, place != null && place.Watch, places);
                All.Add(new Screen
                {
                    From = r, NodeId = at, Name = name,
                    Line = (place == null ? "Reação geral" : place.Watch ? "Numa espera" : "Etapa " + place.Number) + " · " +
                           (line.Length == 0 ? "" : char.ToLower(line[0]) + line.Substring(1))
                });
            }
        }

        // `plain`: the picture alone, without the mark of what it looks for
        // and the click.
        internal void Paint(Graphics g, Theme t, Rectangle box, float radius, float k, Screen s, bool plain)
        {
            var r = s.From;
            Bitmap piece, frame;
            if (!_pieces.TryGetValue(r.Id, out piece)) _pieces[r.Id] = piece = ReactionPhoto.PieceOf(r);
            if (!_frames.TryGetValue(r.Id, out frame)) _frames[r.Id] = frame = FrameOf(r);
            var im = r.Images[0];
            float aspect = im.RefW > 0 && im.RefH > 0 ? im.RefW / (float)im.RefH : 16f / 9f;
            ReactionPhoto.Paint(g, t, box, radius, k, frame, piece, ReactionPhoto.CutOf(im), ReactionPhoto.ClicksOf(r), aspect, true, plain);
        }

        // The whole screen the picture was cut from (null: not kept).
        private Bitmap FrameOf(Reaction r)
        {
            if (r.SourceMs < 0 || string.IsNullOrEmpty(_flow.Recording) || r.SourceRecording != _flow.Recording) return null;
            if (!_looked) { _looked = true; _round = RoundRecordings.Open(_flow.Recording); }
            if (_round == null || _round.Shots.Count == 0) return null;
            try { return _round.LoadThumb(_round.ShotAt(r.SourceMs)); } catch { return null; }
        }

        public void Dispose()
        {
            foreach (var b in _pieces.Values) if (b != null) b.Dispose();
            foreach (var b in _frames.Values) if (b != null) b.Dispose();
            _pieces.Clear();
            _frames.Clear();
        }
    }

    // 3.6: a flow's first screens, two to a row; past four, the last one says
    // how many more there are. One button: it opens the list of them all.
    internal sealed class ScreensPeek : ThemedControl
    {
        private const int Most = 4, TileH = 56, NameH = 16, Gap = 8;     // at 100%
        private FlowScreens _of;
        private int _over = -1;
        private bool _down;

        internal ScreensPeek()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private int Total { get { return _of == null ? 0 : _of.All.Count; } }
        private int Shown { get { return Math.Min(Most, Total); } }
        internal int HeightNow { get { int rows = (Shown + 1) / 2; return rows == 0 ? 0 : rows * S(TileH + 3 + NameH) + (rows - 1) * S(Gap); } }

        // The pictures stay the owner's (null: none on show).
        internal void Show(FlowScreens of)
        {
            _of = of;
            _over = -1;
            AccessibleName = "Ver as telas que ele reconhece";
            AccessibleDescription = of == null ? "" : string.Join(", ", of.All.ConvertAll(s => s.Name).ToArray());
            Invalidate();
        }

        private Rectangle TileAt(int i)
        {
            int w = (Width - S(Gap)) / 2;
            return new Rectangle(i % 2 * (w + S(Gap)), i / 2 * S(TileH + 3 + NameH + Gap), w, S(TileH + 3 + NameH));
        }

        private int HitAt(Point p)
        {
            for (int i = 0; i < Shown; i++) if (TileAt(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != _over) { _over = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _over = -1; _down = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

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
            float k = DeviceDpi / 96f;
            int round = S(6);
            for (int i = 0; i < Shown; i++)
            {
                var tile = TileAt(i);
                var pic = new Rectangle(tile.X, tile.Y, tile.Width, S(TileH));
                bool rest = i == Most - 1 && Total > Most;
                _of.Paint(g, T, pic, round, k, _of.All[i], true);
                if (rest)
                {
                    Draw.FillRounded(g, pic, round, Color.FromArgb(173, 9, 13, 15));
                    Draw.Text(g, "+" + (Total - Most + 1), Fonts.Heading, Color.White, pic, ContentAlignment.MiddleCenter);
                }
                if (i == _over) Draw.FillRounded(g, pic, round, Color.FromArgb(_down ? 12 : 28, 255, 255, 255));
                Draw.Text(g, rest ? "Ver todas" : _of.All[i].Name, Fonts.Small, i == _over ? T.Text : T.TextSecondary,
                          new Rectangle(tile.X, pic.Bottom + S(3), tile.Width, S(NameH)), ContentAlignment.MiddleLeft);
            }
            if (ShowsFocus && Shown > 0) Draw.StrokeRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), round, Color.FromArgb(200, T.Accent), 1.5f);
        }
    }

    // 3.6: one of a flow's screens in the whole list of them: its picture, its
    // name, where it lives and what it does. Clicked, the flow opens on it.
    internal sealed class ScreenRow : ThemedControl
    {
        private FlowScreens _of;
        private FlowScreens.Screen _screen;
        private bool _down;

        internal ScreenRow()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        internal FlowScreens.Screen Screen { get { return _screen; } }

        internal void Show(FlowScreens of, FlowScreens.Screen screen)
        {
            _of = of;
            _screen = screen;
            AccessibleName = screen == null ? "" : "Abrir o fluxo em " + screen.Name;
            AccessibleDescription = screen == null ? "" : screen.Line;
            Invalidate();
        }

        private int WordsRoom(int width) { return Math.Max(S(40), width - S(8 + 72 + 11) - S(11 + 14 + 9)); }
        private int LineHeight(int width) { return _screen == null ? S(16) : Math.Max(S(16), Draw.MeasureWrappedHeight(_screen.Line, Fonts.Small, WordsRoom(width))); }
        internal int HeightAt(int width) { return Math.Max(S(54), S(18) + LineHeight(width) + S(14)); }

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
            if (_screen == null) return;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, box, S(10), _down ? Theme.Darken(T.Raised, 0.12) : Hover ? T.SurfaceHover : T.Raised);
            Draw.StrokeRounded(g, box, S(10), ShowsFocus ? T.Accent : T.RaisedBorder, ShowsFocus ? 1.5f : 1f);
            var pic = new Rectangle(S(8), (Height - S(40)) / 2, S(72), S(40));
            _of.Paint(g, T, pic, S(6), DeviceDpi / 96f, _screen, false);
            int x = pic.Right + S(11), w = WordsRoom(Width), lh = LineHeight(Width), top = (Height - S(18) - lh) / 2;
            Draw.Text(g, _screen.Name, Fonts.Control, T.Text, new Rectangle(x, top, w, S(18)), ContentAlignment.MiddleLeft);
            Draw.Text(g, _screen.Line, Fonts.Small, T.TextSecondary, new Rectangle(x, top + S(18), w, lh + S(1)), ContentAlignment.TopLeft, 0f, true);
            Icons.Paint(g, Icons.Right, new Rectangle(Width - S(9 + 14), (Height - S(14)) / 2, S(14), S(14)), T.Muted);
        }
    }
}
