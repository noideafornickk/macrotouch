using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: a flow in the Controle's wide card. Running: the place it is in,
    // the screens it looks for there, how many times it answered each one and
    // the way that leads there. Stopped: where it starts and the screens it
    // knows. Read only: the flow is changed on its page.
    internal sealed class FlowNow : Card, ICutCheck, IRefit
    {
        // Where a run is, from what the player says it is looking at.
        internal sealed class Moment
        {
            public string NodeId = "";
            public string Phase = "";              // the diagnostic's: "countdown", "running", "waiting", "reaction", "delay", "paused"
            public string ReactionId = "";         // the one being answered
            public bool Recovering;
            public readonly List<string> Watched = new List<string>();
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

            // The same as another: nothing to draw again.
            internal string Signature
            {
                get
                {
                    var parts = new List<string> { NodeId, Phase, ReactionId, Recovering ? "r" : "" };
                    parts.AddRange(Watched);
                    foreach (var kv in Counts) parts.Add(kv.Key + "=" + kv.Value);
                    return string.Join("|", parts.ToArray());
                }
            }
        }

        internal readonly IconButton Look = new IconButton { Icon = Icons.Info, Caption = "Diagnóstico", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Inset = 10, AccessibleName = "Diagnóstico da execução" };
        private readonly ScrollHost _host = new ScrollHost();
        private readonly ScreensGrid _grid;
        private Flow _flow;
        private RoundRecording _rec;
        private FlowPlaces _places = new FlowPlaces(null, "");
        private string _head = "", _number = "", _name = "", _line = "", _cap = "", _pathCap = "", _shown = "";
        private bool _live;
        // The way: a place (its number and name) or the screen between two.
        private readonly List<KeyValuePair<string, string>> _path = new List<KeyValuePair<string, string>>();
        private Rectangle _headAt, _box, _capAt, _pathAt;

        internal FlowNow(ToolTip tips)
        {
            Radius = 12;
            AccessibleRole = AccessibleRole.Grouping;
            _grid = new ScreensGrid(tips) { FrameOf = FrameOf };
            _host.Content.Controls.Add(_grid);
            Controls.Add(Look);
            Controls.Add(_host);
            tips.SetToolTip(Look, "Só para ler. A execução continua");
        }

        private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // For the tests.
        internal string HeadText { get { return _head; } }
        internal string PlaceText { get { return (_number.Length > 0 ? _number + " | " : "") + _name + " | " + _line; } }
        internal string ScreensText { get { return _cap; } }
        internal string PathText { get { return string.Join(" › ", _path.ConvertAll(x => (x.Key.Length > 0 ? x.Key + " " : "") + x.Value).ToArray()); } }
        internal ScreensGrid Screens { get { return _grid; } }

        // `flow`: as it runs (or as it is, stopped). `now`: null while stopped.
        internal void Show(Flow flow, string mainName, string mainWords, Moment now)
        {
            bool another = !ReferenceEquals(flow, _flow);
            string signature = mainName + "|" + mainWords + "|" + (now == null ? "" : now.Signature);
            if (!another && signature == _shown) return;
            _shown = signature;
            if (another)
            {
                _flow = flow;
                _rec = flow == null ? null : RoundRecordings.Open(flow.Recording);
                _grid.Forget();
            }
            _live = now != null;
            _places = new FlowPlaces(flow, mainName);
            string at = now == null ? "" : now.NodeId;
            var place = _places.Of(at) ?? _places.Of("");
            _number = place == null || place.Watch ? "" : place.Number;
            _name = place == null ? "" : place.Watch ? "Espera" : _places.NameOf(at);
            _head = _live ? "Onde ele está" : "O que ele faz";
            _line = _live ? Doing(place, now) : "O fluxo começa por este macro" + (mainWords.Length > 0 ? ": " + mainWords + "." : ".");
            var tiles = new List<ScreenTile>();
            if (flow != null)
                foreach (var r in flow.AllReactions())
                {
                    if (_live ? !now.Watched.Contains(r.Id) : FlowWords.IsOff(r)) continue;
                    string here = flow.NodeOf(r.Id) ?? "";
                    int count = 0;
                    if (_live) now.Counts.TryGetValue(r.Id, out count);
                    tiles.Add(new ScreenTile
                    {
                        Id = r.Id, From = r, Name = flow.DisplayNameOf(r), Count = count, Busy = _live && now.Phase == "reaction" && now.ReactionId == r.Id,
                        Words = FlowWords.LeftOut(r).Length > 0 ? FlowWords.LeftOut(r) + "." : FlowWords.Does(r) + ". " + FlowWords.After(r, _live ? at : here, _places)
                    });
                }
            if (_live) tiles.Sort((a, b) => now.Watched.IndexOf(a.Id).CompareTo(now.Watched.IndexOf(b.Id)));
            _cap = tiles.Count == 0 ? (_live ? "Nenhuma tela para olhar aqui" : "Ele ainda não reconhece nenhuma tela")
                 : _live ? "Olhando " + (tiles.Count == 1 ? "1 tela" : tiles.Count + " telas") : "Telas que ele reconhece";
            _grid.Set(tiles);
            Walk(at);
            AccessibleName = _head + ": " + (_number.Length > 0 ? "etapa " + _number + ", " : "") + _name + ". " + _line;
            AccessibleDescription = _pathCap + ": " + PathText;
            Look.Visible = _live;
            Lay();
            Invalidate();
        }

        // What it does there now.
        private string Doing(FlowPlace place, Moment now)
        {
            bool one = now.Watched.Count == 1;
            string any = one ? "a tela dela" : "uma destas telas";
            if (now.Phase == "countdown") return "Vai começar por aqui.";
            if (now.Phase == "reaction" && now.ReactionId.Length > 0 && _flow != null)
            {
                var r = _flow.FindReaction(now.ReactionId);
                if (r != null) return "Apareceu " + _flow.DisplayNameOf(r) + ": respondendo.";
            }
            if (now.Recovering) return "Recuperando: procura a saída que você ensinou.";
            if (place != null && place.Watch) return "Nada roda até " + any + " aparecer.";
            if (now.Phase == "waiting") return now.Watched.Count == 0 ? "Terminou o macro." : "Terminou o macro. Espera " + any + ".";
            bool once = _flow != null && (place == null || place.Node == null ? _flow.MainOnce : place.Node.Once);
            return (once ? "Roda uma vez" : "Fica repetindo") + (now.Watched.Count == 0 ? "." : " e olha " + (one ? "uma tela." : "estas telas."));
        }

        // The way to a place, from the start; stopped, the whole of it.
        private void Walk(string at)
        {
            _path.Clear();
            _pathCap = _live ? "Caminho até aqui" : "Caminho";
            if (_flow == null) return;
            var way = new List<FlowPlace>();
            if (_live)
            {
                for (var p = _places.Of(at); p != null && way.Count <= Flow.MaxDepth + 1; p = p.Via == null ? null : _places.Of(p.From ?? "")) way.Insert(0, p);
            }
            else
                foreach (var p in _places.All) { if (p.Anywhere || (way.Count > 0 && p.From != way[way.Count - 1].Id)) continue; way.Add(p); }
            foreach (var p in way)
            {
                if (p.Via != null) _path.Add(new KeyValuePair<string, string>("", _places.ViaName(p)));
                _path.Add(new KeyValuePair<string, string>(p.Number, p.Watch ? "Espera" : _places.NameOf(p.Id)));
            }
        }

        // The whole screen a reaction's picture was cut from (null: not kept).
        private Bitmap FrameOf(Reaction r)
        {
            if (_rec == null || r.SourceRecording != _rec.Id || r.SourceMs < 0 || _rec.Shots.Count == 0) return null;
            try { return _rec.LoadThumb(_rec.ShotAt(r.SourceMs)); } catch { return null; }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Lay(); }
        public void Refit() { Lay(); }

        internal int LeastHeight { get { return S(14 + 30 + 14 + 80 + 14 + 16 + 8 + 200 + 14 + 14 + 16 + 8 + 24 + 14); } }

        private void Lay()
        {
            if (Width <= 0 || Height <= 0) return;
            int x = S(16), w = Math.Max(1, Width - S(32)), y = S(14);
            int lw = Look.NaturalWidth + S(2);
            Look.Bounds = new Rectangle(x + w - lw, y, lw, S(30));
            _headAt = new Rectangle(x, y, w - (_live ? lw + S(8) : 0), S(30));
            y += S(30 + 14);
            int words = Draw.MeasureWrappedHeight(_line, Fonts.Body, w - S(40 + 50));
            _box = new Rectangle(x, y, w, Math.Max(S(80), S(17 + 25 + 17) + words));
            y += _box.Height + S(14);
            _capAt = new Rectangle(x, y, w, S(16));
            y += S(16);
            int foot = S(14 + 16 + 8 + 24 + 14);
            // (The badges stand over the cards' edge: the first row leaves them room.)
            _host.Bounds = new Rectangle(x, y, w + S(8), Math.Max(S(60), Height - y - foot));
            int gw = w;
            int need = _grid.HeightAt(gw);
            _grid.Bounds = new Rectangle(0, 0, gw, Math.Max(need, _host.Height));
            _host.ContentHeight = need;
            _pathAt = new Rectangle(x, Height - foot + S(14), w, S(16 + 8 + 24));
        }

        public string CutReport()
        {
            if (Width <= 0 || Height <= 0) return null;
            return Height < LeastHeight ? "o fluxo precisa de " + LeastHeight + " px de altura, tem " + Height : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = Prep(e);
            Draw.Text(g, _head, Fonts.Caption, T.Text, _headAt, ContentAlignment.MiddleLeft);
            var b = new Rectangle(_box.X + 1, _box.Y + 1, _box.Width - 3, _box.Height - 3);
            Draw.FillRounded(g, b, S(12), _live ? T.Picked : T.Box);
            Draw.StrokeRounded(g, b, S(12), _live ? T.Accent : T.RaisedBorder, _live ? 1.5f : 1f);
            var ball = new Rectangle(b.X + S(19), b.Y + (b.Height - S(34)) / 2, S(34), S(34));
            using (var f = new SolidBrush(_live ? T.AccentFill : T.Selected)) g.FillEllipse(f, ball);
            if (_number.Length > 0) Draw.Text(g, _number, Fonts.Heading, _live ? T.AccentText : T.Text, ball, ContentAlignment.MiddleCenter);
            else Icons.Paint(g, Icons.Clock, Rectangle.Inflate(ball, -S(9), -S(9)), _live ? T.AccentText : T.Text);
            int x = ball.Right + S(16), w = Math.Max(1, b.Right - S(16) - x);
            int words = Draw.MeasureWrappedHeight(_line, Fonts.Body, w), top = b.Y + (b.Height - S(25) - words) / 2;
            Draw.Text(g, _name, Fonts.Heading, T.Text, new Rectangle(x, top, w, S(25)), ContentAlignment.MiddleLeft);
            Draw.Text(g, _line, Fonts.Body, T.TextSecondary, new Rectangle(x, top + S(25), w, words + S(2)), ContentAlignment.TopLeft, 0f, true);
            Draw.Text(g, _cap, Fonts.SmallBold, T.TextSecondary, _capAt, ContentAlignment.MiddleLeft);
            PaintPath(g);
        }

        private void PaintPath(Graphics g)
        {
            using (var veil = new SolidBrush(Color.FromArgb(T.IsDark ? 24 : 32, T.Text))) g.FillRectangle(veil, _pathAt.X, _pathAt.Y - S(14), _pathAt.Width, 1);
            Draw.Text(g, _pathCap, Fonts.SmallBold, T.TextSecondary, new Rectangle(_pathAt.X, _pathAt.Y, _pathAt.Width, S(16)), ContentAlignment.MiddleLeft);
            // Too long for the line: its end counts more (where it is now).
            var widths = new List<int>();
            int all = 0;
            foreach (var p in _path)
            {
                int w = (p.Key.Length > 0 ? S(22 + 9) : 0) + Draw.MeasureText(p.Value, Fonts.Body, 0f).Width + S(2);
                widths.Add(w);
                all += w + (widths.Count > 1 ? S(9 + 13 + 9) : 0);
            }
            int from = 0, room = _pathAt.Width;
            bool cut = all > room;
            if (cut) room -= S(12 + 9 + 13 + 9);
            while (from < _path.Count - 1 && all > room) { all -= widths[from] + S(9 + 13 + 9); from++; }
            int x = _pathAt.X, y = _pathAt.Y + S(16 + 8);
            if (cut)
            {
                Draw.Text(g, "…", Fonts.Body, T.Muted, new Rectangle(x, y, S(14), S(24)), ContentAlignment.MiddleLeft);
                x += S(12 + 9);
                Icons.Paint(g, Icons.Right, new Rectangle(x, y + S(6), S(13), S(13)), T.Muted);
                x += S(13 + 9);
            }
            for (int i = from; i < _path.Count; i++)
            {
                if (i > from)
                {
                    x += S(9);
                    Icons.Paint(g, Icons.Right, new Rectangle(x, y + S(6), S(13), S(13)), T.Muted);
                    x += S(13 + 9);
                }
                int left = x;
                if (_path[i].Key.Length > 0)
                {
                    var ball = new Rectangle(x, y + S(1), S(22), S(22));
                    using (var f = new SolidBrush(T.Selected)) g.FillEllipse(f, ball);
                    Draw.Text(g, _path[i].Key, Fonts.SmallBold, T.Text, ball, ContentAlignment.MiddleCenter);
                    x += S(22 + 9);
                }
                Draw.Text(g, _path[i].Value, Fonts.Body, T.Text, new Rectangle(x, y, Math.Max(1, Math.Min(widths[i] - (x - left) + S(2), _pathAt.Right - x)), S(24)), ContentAlignment.MiddleLeft);
                x = left + widths[i];
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _grid.Forget();
            base.Dispose(disposing);
        }

        internal sealed class ScreenTile
        {
            public string Id = "", Name = "", Words = "";
            public Reaction From;
            public int Count;
            public bool Busy;
        }

        // The screens, two to a row where there is room. Only those in view are
        // read and drawn: a flow may have two hundred.
        internal sealed class ScreensGrid : ThemedControl
        {
            private readonly ToolTip _tips;
            private readonly Dictionary<string, Bitmap> _pieces = new Dictionary<string, Bitmap>(), _frames = new Dictionary<string, Bitmap>();
            private List<ScreenTile> _tiles = new List<ScreenTile>();
            private string _tip = "";
            internal Func<Reaction, Bitmap> FrameOf;

            internal ScreensGrid(ToolTip tips)
            {
                _tips = tips;
                TabStop = false;
                AccessibleRole = AccessibleRole.List;
            }

            internal IList<ScreenTile> Tiles { get { return _tiles.AsReadOnly(); } }

            internal void Set(List<ScreenTile> tiles)
            {
                _tiles = tiles;
                AccessibleName = "Telas";
                AccessibleDescription = string.Join(" ", tiles.ConvertAll(t => t.Name + (t.Count > 0 ? ", " + t.Count + (t.Count == 1 ? " resposta" : " respostas") : "") + ": " + t.Words).ToArray());
                Invalidate();
            }

            // Another flow, or none: its pictures go.
            internal void Forget()
            {
                foreach (var b in _pieces.Values) if (b != null) b.Dispose();
                foreach (var b in _frames.Values) if (b != null) b.Dispose();
                _pieces.Clear();
                _frames.Clear();
            }

            private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
            private int Columns(int width) { return width >= S(600) ? 2 : 1; }
            private const int Edge = 9, TileH = 92, Gap = 12;

            internal int HeightAt(int width)
            {
                int rows = (_tiles.Count + Columns(width) - 1) / Columns(width);
                return rows == 0 ? 0 : S(Edge) + rows * S(TileH) + (rows - 1) * S(Gap) + S(2);
            }

            private Rectangle BoxOf(int i)
            {
                int cols = Columns(Width), w = (Width - S(Gap) * (cols - 1)) / cols;
                return new Rectangle(i % cols * (w + S(Gap)), S(Edge) + i / cols * S(TileH + Gap), w, S(TileH));
            }

            private Rectangle BadgeOf(int i)
            {
                var box = BoxOf(i);
                int w = Math.Max(S(20), Draw.MeasureText(_tiles[i].Count + "×", Fonts.SmallBold, 0f).Width + S(12));
                return new Rectangle(box.Right - w - S(4), box.Y - S(8), w, S(18));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                string tip = "";
                for (int i = 0; i < _tiles.Count && tip.Length == 0; i++)
                    if (_tiles[i].Count > 0 && BadgeOf(i).Contains(e.Location)) tip = "Respostas até agora";
                if (tip != _tip) { _tip = tip; _tips.SetToolTip(this, tip); }
                base.OnMouseMove(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                for (int i = 0; i < _tiles.Count; i++)
                {
                    var box = BoxOf(i);
                    if (box.Bottom < e.ClipRectangle.Top - S(12) || box.Top > e.ClipRectangle.Bottom + S(12)) continue;
                    var t = _tiles[i];
                    var b = new Rectangle(box.X, box.Y, box.Width - 1, box.Height - 1);
                    Draw.FillRounded(g, b, S(10), t.Busy ? T.Picked : T.Box);
                    Draw.StrokeRounded(g, b, S(10), t.Busy ? T.Accent : T.RaisedBorder, 1f);
                    int pw = Math.Min(S(136), box.Width / 2);
                    var pic = new Rectangle(b.X + S(9), b.Y + S(9), pw, box.Height - S(18));
                    PaintPicture(g, t, pic);
                    int x = pic.Right + S(14), w = Math.Max(S(20), b.Right - S(12) - x);
                    int words = Math.Min(S(3 * 16 + 2), Draw.MeasureWrappedHeight(t.Words, Fonts.Small, w));
                    int top = b.Y + (b.Height - S(20) - words) / 2;
                    Draw.Text(g, t.Name, Fonts.Semi, T.Text, new Rectangle(x, top, w, S(20)), ContentAlignment.MiddleLeft);
                    Draw.Text(g, t.Words, Fonts.Small, T.TextSecondary, new Rectangle(x, top + S(20), w, words + S(1)), ContentAlignment.TopLeft, 0f, true);
                }
                for (int i = 0; i < _tiles.Count; i++)
                {
                    if (_tiles[i].Count == 0) continue;
                    var badge = BadgeOf(i);
                    if (!badge.IntersectsWith(e.ClipRectangle)) continue;
                    Draw.FillRounded(g, badge, badge.Height / 2, T.Success);
                    Draw.Text(g, _tiles[i].Count + "×", Fonts.SmallBold, Theme.On(T.Success), badge, ContentAlignment.MiddleCenter);
                }
            }

            private void PaintPicture(Graphics g, ScreenTile t, Rectangle at)
            {
                float k = DeviceDpi / 96f;
                var r = t.From;
                if (r == null || !r.HasImage) { ReactionPhoto.PaintMissing(g, T, at, S(7), k, Fonts.Heading); return; }
                Bitmap piece, frame;
                if (!_pieces.TryGetValue(r.Id, out piece)) _pieces[r.Id] = piece = ReactionPhoto.PieceOf(r);
                if (!_frames.TryGetValue(r.Id, out frame)) _frames[r.Id] = frame = FrameOf == null ? null : FrameOf(r);
                var im = r.Images[0];
                float aspect = im.RefW > 0 && im.RefH > 0 ? im.RefW / (float)im.RefH : 16f / 9f;
                ReactionPhoto.Paint(g, T, at, S(7), k, frame, piece, ReactionPhoto.CutOf(im), ReactionPhoto.ClicksOf(r), aspect, true, false);
            }
        }
    }
}
