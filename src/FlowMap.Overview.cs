using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: a walk through the flow without the game (the preview), on the map.
    internal sealed class MapWalk
    {
        public string At = "";                                         // the place it is in (null: it ended)
        public readonly HashSet<string> Can = new HashSet<string>();   // the reactions looked for there
        public readonly HashSet<string> Rows = new HashSet<string>();  // the way so far
        public readonly HashSet<string> Boxes = new HashSet<string>();
    }

    // 3.6: the flow's map, standing: down the flow goes on, sideways it
    // reacts. Under a stage, the reaction that leads to the next one; beside
    // it, the ones that stay, go back or end; a way that forks opens another
    // column. On top, the reactions that count in any stage: they are looked
    // for first. One drawing at two distances, chosen by the zoom: near, a
    // card with its picture, what it does and where it goes; far, a pill with
    // a small picture, the name and where it goes. A narrow map is one column.
    // (3.5.15's overview grew into this one; the map of before is the classic.)
    // The rows, the boxes and their keys are the classic map's: hit tests, the
    // keyboard, Reveal and FocusOn work on these places unchanged.
    internal sealed partial class FlowMap
    {
        // Set by the page. Off: the classic map.
        public bool Overview;

        // The first stage, in the words of the page (the others: MapNode).
        public string MainNumber = "1", MainLine = "", MainSpeech = "";
        public bool MainBlocked { get; set; }
        // Not null: the preview is walking on the map (nothing can be added).
        public MapWalk Walk;

        public event Action GlobalAddClicked;            // the "+" of the ones that count in any stage
        public event Action<string> NextStageClicked;    // "Próxima etapa" under a place ("" the first stage)
        public event Action EmptyClicked;                // the map itself, with nothing under the mouse

        // The zoom as the person sees it: 100% is the card at its size. Far out
        // the drawing is another, bigger for its zoom, so names still read.
        internal const double FarScale = 0.8;
        // The change of drawing has slack, or it would flicker at the limit.
        internal const double LeaveNear = 0.78, EnterNear = 0.84;
        // Opening: near if all of it fits from here on; the far drawing never
        // opens below FarOpen (its words read), Ver tudo goes down to the least.
        private const double OpenNear = 0.86, FarOpen = 0.88;
        internal const double OvMinZoom = 0.36, OvMaxZoom = 1.6;
        private const int NarrowBelow = 560;
        // The room at the foot for the two groups of buttons.
        internal const int FootRoom = 50;
        private const int IndentStep = 28, IndentMost = 84;

        private bool _far;      // the person's view: the far drawing

        // ---- the plan: where everything goes (design pixels) ----

        // A place to add something: a small "+", or a button when it is the
        // time for it (its stage is chosen, or nothing else says what to do).
        private sealed class Invite
        {
            public RectangleF Small, Full;
            public bool Open;
            public bool Inside;     // far: in the stage's own box
        }

        // A line of the map: the one into row `Row`, or into an invite (`New`).
        private sealed class Way
        {
            public int Row = -1;
            public bool New;
            public readonly GraphicsPath Path = new GraphicsPath();
        }

        private sealed class Plan : IDisposable
        {
            public float W, H;
            public readonly Dictionary<string, RectangleF> Box = new Dictionary<string, RectangleF>();   // "" the first stage; stages and waits
            public readonly HashSet<string> Clock = new HashSet<string>();                              // the waits drawn as a clock alone
            public RectangleF[] Row = new RectangleF[0];
            public Invite[] After = new Invite[0];                                                      // the next stage, after a row that stays
            public readonly Dictionary<string, Invite> Add = new Dictionary<string, Invite>();
            public readonly Dictionary<string, Invite> Stage = new Dictionary<string, Invite>();
            public Invite Any;
            public readonly List<Way> Ways = new List<Way>();
            public readonly List<KeyValuePair<PointF, string>> Words = new List<KeyValuePair<PointF, string>>();
            public readonly List<PointF> Or = new List<PointF>();
            public void Dispose() { foreach (var w in Ways) w.Path.Dispose(); }
        }

        private sealed class PlanMaker
        {
            private readonly FlowMap _m;
            private readonly bool _near, _narrow;
            private readonly Plan _p = new Plan();
            private readonly float _boxW, _boxH, _rowH, _gap, _sideW;
            private readonly Dictionary<MapRow, int> _at = new Dictionary<MapRow, int>();
            private readonly HashSet<string> _seen = new HashSet<string>();

            public PlanMaker(FlowMap map, bool far, bool narrow)
            {
                _m = map;
                _near = !far;
                _narrow = narrow;
                _boxW = _near ? (narrow ? 344 : 252) : (narrow ? 300 : 240);
                _boxH = _near ? 52 : 38;
                _rowH = _near ? 62 : 30;
                _gap = _near ? 44 : 26;
                _sideW = _near ? 252 : 232;
            }

            // A place's own reactions: the one under it, the ones that open a
            // column, the ones that stay beside it.
            private struct Parts { public int Count, Down; public List<int> Opens, Side; }

            private bool Leads(int i) { var n = _m.Rows[i].Next; return n != null && _m._nodes.Contains(n); }

            private Parts Of(string id, bool watch)
            {
                var own = new List<int>();
                List<MapRow> rows;
                if (_m._fans.TryGetValue(id, out rows))
                    foreach (var r in rows) if (!(id.Length == 0 && r.Global)) own.Add(_at[r]);
                int down = FlowPlaces.Down(own.Count, watch, i => Leads(own[i]));
                var parts = new Parts { Count = own.Count, Down = down < 0 ? -1 : own[down], Opens = new List<int>(), Side = new List<int>() };
                foreach (int i in own) if (i != parts.Down) (Leads(i) ? parts.Opens : parts.Side).Add(i);
                return parts;
            }

            private RectangleF Grow(RectangleF r)
            {
                _p.W = Math.Max(_p.W, r.Right);
                _p.H = Math.Max(_p.H, r.Bottom);
                return r;
            }

            private float PutBox(string id, float x, float y, float w, float h) { _p.Box[id] = Grow(new RectangleF(x, y, w, h)); return y + h; }
            private float PutRow(int i, float x, float y, float w) { _p.Row[i] = Grow(new RectangleF(x, y, w, _rowH)); return y + _rowH; }
            private float PutClock(string id, float x, float y, float side) { _p.Clock.Add(id); return PutBox(id, x, y, side, side); }

            // Far out the "+" is in the stage's own box: it takes no room.
            private void AddInside(string id, float x, float y, float w, float h)
            {
                if (!_near) _p.Add[id] = new Invite { Inside = true, Small = new RectangleF(x + w - 29, y + (h - 22) / 2, 22, 22) };
            }

            private float PutAdd(string id, float x, float y)
            {
                _p.Add[id] = new Invite { Small = new RectangleF(x, y + 2, 26, 26), Full = Grow(new RectangleF(x, y, 136, 30)) };
                return y + 30;
            }

            // The room is the button's, open or not: choosing never moves the map.
            private Invite StageInvite(float cx, float y, float x, float w, bool open)
            {
                if (!_near) return new Invite { Small = Grow(new RectangleF(cx - 11, y, 22, 22)) };
                return new Invite { Small = new RectangleF(cx - 13, y + 5, 26, 26), Full = Grow(new RectangleF(x, y, w, 36)), Open = open };
            }

            // ---- lines ----

            private GraphicsPath Line(int row, bool isNew)
            {
                var w = new Way { Row = row, New = isNew };
                _p.Ways.Add(w);
                return w.Path;
            }

            private void Drop(int row, bool isNew, float x, float a, float b) { if (b > a) Line(row, isNew).AddLine(x, a, x, b); }

            private void Fall(int row, float x, float a, float b)
            {
                var p = Line(row, false);
                if (b - 3 > a) p.AddLine(x, a, x, b - 3);
                TipDown(p, x, b - 3);
            }

            // Down and then right, round at the corner.
            private void Elbow(int row, bool isNew, float x, float a, float y, float to, float round)
            {
                var p = Line(row, isNew);
                if (round <= 0 || y - a <= round)
                {
                    p.AddLines(new[] { new PointF(x, a), new PointF(x, y), new PointF(to, y) });
                    return;
                }
                p.AddLine(x, a, x, y - round);
                Corner(p, x, y - round, x, y, x + round, y);
                p.AddLine(x + round, y, to, y);
            }

            // From a stage's side to what is beside it.
            private void Beside(int row, bool isNew, float from, float a, float y, float x)
            {
                float to = x + _boxW + _gap;
                var p = Line(row, isNew);
                if (Math.Abs(y - a) < 1) { p.AddLine(from, a, to, a); return; }
                if (_near)
                {
                    // A wait is narrower than its column: the curve starts past
                    // the column, clear of the invite under it.
                    float bend = Math.Max(from, x + _boxW);
                    if (from < bend) p.AddLine(from, a, bend, a);
                    p.AddBezier(bend, a, bend + 30, a, to - 30, y, to, y);
                    return;
                }
                float mid = x + _boxW + _gap / 2;
                p.AddLine(from, a, mid, a);
                p.AddLine(mid, a, mid, y - 6);
                Corner(p, mid, y - 6, mid, y, mid + 6, y);
                p.AddLine(mid + 6, y, to, y);
            }

            public Plan Make()
            {
                for (int i = 0; i < _m.Rows.Count; i++) if (!_at.ContainsKey(_m.Rows[i])) _at[_m.Rows[i]] = i;
                _p.Row = new RectangleF[_m.Rows.Count];
                _p.After = new Invite[_m.Rows.Count];
                var alone = new List<int>();
                var ways = new List<int>();
                for (int i = 0; i < _m.Rows.Count; i++)
                    if (_m.Rows[i].Global && string.IsNullOrEmpty(_m.Rows[i].Node)) (Leads(i) ? ways : alone).Add(i);
                int own = Of("", false).Count;
                // With no reaction at all, the map shows only what matters then:
                // a screen to look for and the next stage.
                bool fresh = alone.Count + ways.Count + own == 0;
                float y0 = 0;
                if (alone.Count > 0) _p.Words.Add(new KeyValuePair<PointF, string>(new PointF(0, _near ? 5 : 6), AnyWords));
                if (fresh || (alone.Count == 0 && ways.Count > 0)) y0 = 0;
                else if (_near)
                {
                    _p.Any = new Invite { Small = new RectangleF(116, 0, 26, 26), Full = alone.Count == 0 ? Grow(new RectangleF(0, 0, 210, 30)) : RectangleF.Empty, Open = alone.Count == 0 };
                    for (int i = 0; i < alone.Count; i++)
                        PutRow(alone[i], _narrow ? 0 : (i % 2) * (_boxW + _gap), 34 + (_narrow ? i : i / 2) * (_rowH + 8), _boxW);
                    y0 = (alone.Count > 0 ? 34 + (_narrow ? alone.Count : (alone.Count + 1) / 2) * (_rowH + 8) - 8 : 30) + (_narrow ? 18 : 22);
                }
                else
                {
                    int per = _narrow ? 1 : 2;
                    float left = _narrow ? 0 : 112, top = _narrow ? 26 : 0, wide = _narrow ? _boxW : 238;
                    for (int i = 0; i < alone.Count; i++) PutRow(alone[i], left + (i % per) * 246, top + (i / per) * 36, wide);
                    int last = alone.Count - 1;
                    var plus = last < 0 ? new RectangleF(0, 0, 22, 22)
                             : _narrow ? new RectangleF(118, 0, 22, 22)
                             : new RectangleF(left + (last % per) * 246 + wide + 6, top + (last / per) * 36 + 4, 22, 22);
                    _p.Any = new Invite { Small = Grow(plus) };
                    if (last < 0) _p.Words.Add(new KeyValuePair<PointF, string>(new PointF(30, 3), AnyWords));
                    y0 = (last >= 0 ? top + ((last / per) + 1) * 36 : 28) + 10;
                }
                float foot = Place("", null, 0, y0, true);
                // The ones that count in any stage and open a way of their own
                // have a column each (a narrow map: under everything).
                for (int i = 0; i < ways.Count; i++)
                {
                    float x = _narrow ? 0 : _p.W + _gap + (_near ? 6 : 8), y = _narrow ? foot + 50 : _near ? 34 : 26;
                    _p.Words.Add(new KeyValuePair<PointF, string>(new PointF(x, y - (_near ? 29 : 20)), alone.Count > 0 ? "Também em qualquer etapa" : AnyWords));
                    if (_p.Any == null) _p.Any = new Invite { Small = _near ? new RectangleF(x + 116, y - 34, 26, 26) : new RectangleF(x + 118, y - 23, 22, 22) };
                    float end = PutRow(ways[i], x, y, _boxW), next = end + (_near ? 26 : 14);
                    Fall(ways[i], _narrow ? x + 14 : x + (_near ? _boxW / 2 : 26), end, next);
                    var n = _m.Rows[ways[i]].Next;
                    foot = Math.Max(foot, Place(n.Id ?? "", n, x, next, _narrow));
                }
                return _p;
            }

            // A place and all that comes after it; where it ends.
            private float Place(string id, MapNode n, float x, float y, bool first)
            {
                if (!_seen.Add(id)) return y;
                return _narrow ? Column(id, n, x, y, first) : Wide(id, n, x, y, first);
            }

            // How far above its box what is beside a place starts.
            private float Above(MapNode n)
            {
                if (!n.Watch) return _near ? 5 : -5;
                return Of(n.Id ?? "", true).Count == 1 ? 0 : _near ? 17 : 2;
            }

            private float Wide(string id, MapNode n, float x, float y, bool first)
            {
                bool watch = n != null && n.Watch, rescue = n != null && n.Rescue;
                var q = Of(id, watch);
                // A wait for one screen is a clock: that screen is the way itself.
                bool one = watch && q.Count == 1;
                float cx = _near ? x + _boxW / 2 : x + 26, side = x + _boxW + _gap;
                float pillW = _near ? 188 : 150, pillH = _near ? 28 : 26;
                float bottom, a, from;
                if (!watch)
                {
                    bottom = PutBox(id, x, y, _boxW, _boxH);
                    AddInside(id, x, y, _boxW, _boxH);
                    a = y + _boxH / 2;
                    from = x + _boxW;
                }
                else if (one)
                {
                    // Far out it goes beside the screen it waits for.
                    bottom = _near ? PutClock(id, cx - 11, y, 22) : y;
                    if (!_near) PutClock(id, cx - 10, y + 11, 20);
                    a = y;
                    from = cx;
                }
                else
                {
                    float left = _near ? cx - pillW / 2 : x;
                    bottom = PutBox(id, left, y, pillW, pillH);
                    AddInside(id, left, y, pillW, pillH);
                    a = y + pillH / 2;
                    from = left + pillW;
                }
                float c = a - _rowH / 2, low = bottom;
                int beside = 0;
                foreach (int i in q.Side)
                {
                    Beside(i, false, from, a, c + _rowH / 2, x);
                    low = PutRow(i, side, c, _sideW);
                    c = low + (_near ? 8 : 6);
                    beside++;
                }
                if (_near && !one)
                {
                    if (beside == 0) c = a - 15;
                    Beside(-1, true, from, a, c + 15, x);
                    low = Math.Max(low, PutAdd(id, side, c));
                    c = low + 14;
                    beside++;
                }
                foreach (int i in q.Opens)
                {
                    Beside(i, false, from, a, c + _rowH / 2, x);
                    // Two ways out of the same place: one or the other, never both.
                    if ((q.Down >= 0 && Leads(q.Down)) || q.Opens[0] != i) _p.Or.Add(new PointF(side - (_near ? 18 : 13), c + _rowH / 2));
                    float end = PutRow(i, side, c, _near ? _boxW : _sideW), next = end + (_near ? 26 : 14);
                    Fall(i, side + (_near ? _boxW / 2 : 26), end, next);
                    var to = _m.Rows[i].Next;
                    low = Math.Max(next, Place(to.Id ?? "", to, side, next, false));
                    c = low + (_near ? 18 : 12);
                    beside++;
                }
                if (q.Down >= 0)
                {
                    var r = _m.Rows[q.Down];
                    float s = bottom + (_near ? 16 : 6);
                    float end = PutRow(q.Down, _near ? x : x + 40, s, _near ? _boxW : _boxW - 40);
                    float mid = s + _rowH / 2, start = one && !_near ? mid : bottom;
                    bool leads = Leads(q.Down);
                    if (_near) Drop(q.Down, false, cx, bottom, s);
                    else if (one) Elbow(q.Down, false, cx, bottom, mid, x + 40, 0);
                    else if (!leads) Elbow(q.Down, false, cx, bottom, mid, x + 40, 6);
                    if (leads)
                    {
                        float next = Math.Max(end + (_near ? 26 : 7), beside > 0 ? low + (_near ? 12 : 9) + Above(r.Next) : 0);
                        if (_near) Fall(q.Down, cx, end, next);
                        else if (r.Next.Watch && Of(r.Next.Id ?? "", true).Count == 1) Drop(q.Down, false, cx, start, next);
                        else Fall(q.Down, cx, start, next);
                        return Math.Max(low, Place(r.Next.Id ?? "", r.Next, x, next, first));
                    }
                    if (!r.Stays || rescue) return Math.Max(low, end);
                    float at = end + (_near ? 16 : 10);
                    Drop(-1, true, cx, _near ? end : start, at);
                    _p.After[q.Down] = StageInvite(cx, at, x, _boxW, first);
                    return Math.Max(low, at + (_near ? 36 : 22));
                }
                if (rescue) return Math.Max(low, bottom);
                float below = bottom + (_near ? 16 : 10);
                Drop(-1, true, cx, bottom, below);
                _p.Stage[id] = StageInvite(cx, below, x, _boxW, first);
                return Math.Max(low, below + (_near ? 36 : 22));
            }

            // A narrow map: one column, what reacts moved in. It stops at three
            // levels, so a card never gets too narrow.
            private float Column(string id, MapNode n, float x, float y, bool first)
            {
                bool watch = n != null && n.Watch, rescue = n != null && n.Rescue;
                var q = Of(id, watch);
                bool one = watch && q.Count == 1;
                float w = _boxW - x, tx = x + 14, deeper = Math.Min(x + IndentStep, IndentMost);
                float foot = !watch ? PutBox(id, x, y, w, _boxH) : one ? PutClock(id, tx - 11, y, 22) : PutBox(id, x, y, _near ? 196 : 150, _near ? 28 : 26);
                if (!one) AddInside(id, x, y, watch ? 150 : w, foot - y);
                float end = foot;
                foreach (int i in q.Side)
                {
                    float c = end + 10;
                    Elbow(i, false, tx, foot, c + _rowH / 2, x + IndentStep, 8);
                    end = PutRow(i, x + IndentStep, c, w - IndentStep);
                }
                if (!one && _near)
                {
                    float c = end + 10;
                    Elbow(-1, true, tx, foot, c + 15, x + IndentStep, 8);
                    end = PutAdd(id, x + IndentStep, c);
                }
                foreach (int i in q.Opens)
                {
                    float c = end + 10;
                    Elbow(i, false, tx, foot, c + _rowH / 2, x + IndentStep, 8);
                    if ((q.Down >= 0 && Leads(q.Down)) || q.Opens[0] != i) _p.Or.Add(new PointF(tx + 1, c + _rowH / 2));
                    float low = PutRow(i, x + IndentStep, c, w - IndentStep);
                    Fall(i, x + 42, low, low + 24);
                    var to = _m.Rows[i].Next;
                    end = Math.Max(low + 24, Place(to.Id ?? "", to, deeper, low + 24, false));
                }
                if (q.Down >= 0)
                {
                    var r = _m.Rows[q.Down];
                    float c = end + 14;
                    Drop(q.Down, false, tx, foot, c);
                    end = PutRow(q.Down, x, c, w);
                    if (Leads(q.Down))
                    {
                        Fall(q.Down, tx, end, end + 24);
                        return Math.Max(end + 24, Place(r.Next.Id ?? "", r.Next, x, end + 24, first));
                    }
                    if (!r.Stays || rescue) return end;
                    Drop(-1, true, tx, end, end + 14);
                    _p.After[q.Down] = StageInvite(tx, end + 14, x, w, first);
                    return end + 14 + (_near ? 36 : 22);
                }
                if (rescue) return end;
                Drop(-1, true, tx, foot, end + 14);
                _p.Stage[id] = StageInvite(tx, end + 14, x, w, first);
                return end + 14 + (_near ? 36 : 22);
            }
        }

        internal const string AnyWords = "Em qualquer etapa";

        private static void TipDown(GraphicsPath p, float x, float y)
        {
            p.StartFigure();
            p.AddLines(new[] { new PointF(x - 4.5f, y - 5.5f), new PointF(x, y), new PointF(x + 4.5f, y - 5.5f) });
        }

        // A round corner: from (x0, y0) by (cx, cy) to (x1, y1).
        private static void Corner(GraphicsPath p, float x0, float y0, float cx, float cy, float x1, float y1)
        {
            p.AddBezier(x0, y0, x0 + (cx - x0) * 2 / 3, y0 + (cy - y0) * 2 / 3, x1 + (cx - x1) * 2 / 3, y1 + (cy - y1) * 2 / 3, x1, y1);
        }

        // Kept while what it was made from is the same (one for each distance
        // and width; the choice is not in it: choosing never moves the map).
        private readonly Plan[] _plans = new Plan[4];
        private List<MapRow> _planRows;
        private int _planKey;

        private int PlanKey()
        {
            int h = Rows.Count * 397 ^ _nodes.Count;
            unchecked
            {
                foreach (var r in Rows) h = h * 31 + (r.Global ? 1 : 0) + (r.Stays ? 2 : 0) + (r.Next == null ? 4 : 0);
                foreach (var n in _nodes) h = h * 31 + (n.Watch ? 1 : 0) + (n.Rescue ? 2 : 0);
            }
            return h;
        }

        private Plan PlanOf(bool far, bool narrow)
        {
            LayTree();
            int key = PlanKey();
            if (!ReferenceEquals(_planRows, Rows) || key != _planKey || !ReferenceEquals(_planFans, _fans))
            {
                DropPlans();
                _planRows = Rows;
                _planKey = key;
                _planFans = _fans;
            }
            int i = (far ? 1 : 0) + (narrow ? 2 : 0);
            return _plans[i] ?? (_plans[i] = new PlanMaker(this, far, narrow).Make());
        }

        private Dictionary<string, List<MapRow>> _planFans;   // made anew with each layout of the tree

        private void DropPlans()
        {
            for (int i = 0; i < _plans.Length; i++)
            {
                if (_plans[i] != null) _plans[i].Dispose();
                _plans[i] = null;
            }
        }

        // ---- the view ----

        private bool NarrowNow { get { return ClientSize.Width / Dpi < NarrowBelow; } }

        // What is on screen: the drawing, its zoom (of its own pixels) and where.
        private void StandView(out double z, out double ox, out double oy, out bool far)
        {
            if (_own) { z = _z; ox = _ox; oy = _oy; far = _far; return; }
            double vw = ClientSize.Width / Dpi, vh = ClientSize.Height / Dpi - FootRoom;
            bool narrow = NarrowNow;
            var plan = PlanOf(false, narrow);
            far = false;
            z = Math.Min(1, Math.Min((vw - 28) / Math.Max(1, plan.W), (vh - 20) / Math.Max(1, plan.H)));
            if (narrow) z = Math.Min(1, (vw - 28) / Math.Max(1, plan.W));
            else if (z < OpenNear)
            {
                far = true;
                plan = PlanOf(true, false);
                z = Math.Max(FarOpen, Math.Min(1, Math.Min((vw - 28) / Math.Max(1, plan.W), (vh - 16) / Math.Max(1, plan.H))));
            }
            z = Math.Max(0.2, z);
            var chosen = ChosenIn(plan);
            double y = Math.Max(12, Math.Min(26, (vh - plan.H * z) / 2)), x = (vw - plan.W * z) / 2;
            if (!chosen.IsEmpty && plan.H * z > vh)
            {
                // A little under the start is the start: its heading is not cut.
                double up = vh * 0.62 - chosen.Bottom * z;
                if (y - up > 48 || y + chosen.Bottom * z > vh - 8) y = Math.Max(vh - 8 - plan.H * z, Math.Min(y, up));
            }
            if (x < 14)
                x = chosen.IsEmpty ? 14 : Math.Min(14, Math.Max(vw - 14 - plan.W * z, vw / 2 - (chosen.Left + chosen.Width / 2) * z));
            ox = x * Dpi;
            oy = y * Dpi;
        }

        private RectangleF ChosenIn(Plan plan)
        {
            RectangleF r;
            if (Walk != null) return Walk.At != null && plan.Box.TryGetValue(Walk.At, out r) ? r : RectangleF.Empty;
            int i = Selected == null ? -1 : Rows.FindIndex(x => x.Id == Selected);
            if (i >= 0 && i < plan.Row.Length) return plan.Row[i];
            if (!string.IsNullOrEmpty(SelectedNode) && plan.Box.TryGetValue(SelectedNode, out r)) return r;
            return MainSelected && plan.Box.TryGetValue("", out r) ? r : RectangleF.Empty;
        }

        private Plan PlanNow
        {
            get
            {
                double z, ox, oy;
                bool far;
                StandView(out z, out ox, out oy, out far);
                return PlanOf(far, NarrowNow);
            }
        }

        // For the tests: which drawing is on screen, and whether it is one column.
        internal bool SeenFromFar { get { double z, ox, oy; bool far; StandView(out z, out ox, out oy, out far); return far; } }
        internal bool OneColumn { get { return NarrowNow; } }

        private double RealZoom
        {
            get
            {
                double z, ox, oy;
                bool far;
                StandView(out z, out ox, out oy, out far);
                return far ? z * FarScale : z;
            }
        }

        private void Own(double z, double ox, double oy, bool far)
        {
            _z = z;
            _ox = ox;
            _oy = oy;
            _far = far;
            _own = true;
            Invalidate();
        }

        // Ver tudo: the whole flow, however small it gets.
        public void ShowAll()
        {
            if (!Overview) { Fit(); return; }
            double vw = ClientSize.Width / Dpi, vh = ClientSize.Height / Dpi - FootRoom;
            bool narrow = NarrowNow;
            var plan = PlanOf(false, narrow);
            double z = Math.Min(1, Math.Min((vw - 28) / Math.Max(1, plan.W), (vh - 20) / Math.Max(1, plan.H)));
            bool far = z < LeaveNear;
            if (far)
            {
                plan = PlanOf(true, narrow);
                z = Math.Max(OvMinZoom / FarScale, Math.Min(1, Math.Min((vw - 28) / Math.Max(1, plan.W), (vh - 16) / Math.Max(1, plan.H))));
            }
            Own(z, (vw - plan.W * z) / 2 * Dpi, Math.Max(12, Math.Min(26, (vh - plan.H * z) / 2)) * Dpi, far);
        }

        private void StandZoom(Point at, double factor)
        {
            double z, ox, oy;
            bool far;
            StandView(out z, out ox, out oy, out far);
            double real = far ? z * FarScale : z;
            double to = Math.Round(real * factor * 100) / 100;
            to = Math.Max(Math.Min(OvMinZoom, real), Math.Min(Math.Max(OvMaxZoom, real), to));
            bool far2 = far ? to <= EnterNear : to < LeaveNear;
            double z2 = far2 ? to / FarScale : to;
            double cx = (at.X - ox) / (z * Dpi), cy = (at.Y - oy) / (z * Dpi), dx = 0, dy = 0;
            if (far2 != far)
            {
                // Another drawing: what is nearest to the mouse stays under it.
                string item = NearestItem(PlanOf(far, NarrowNow), cx, cy);
                var was = ItemIn(PlanOf(far, NarrowNow), item);
                var now = ItemIn(PlanOf(far2, NarrowNow), item);
                if (!was.IsEmpty && !now.IsEmpty)
                {
                    // Where on it the mouse was, as a part of its size.
                    dx = (cx - was.Left) / Math.Max(1, was.Width);
                    dy = (cy - was.Top) / Math.Max(1, was.Height);
                    dx = Math.Max(0, Math.Min(1, dx));
                    dy = Math.Max(0, Math.Min(1, dy));
                    double farX = cx - (was.Left + dx * was.Width), farY = cy - (was.Top + dy * was.Height);
                    cx = now.Left + dx * now.Width + farX;
                    cy = now.Top + dy * now.Height + farY;
                }
            }
            Own(z2, at.X - cx * z2 * Dpi, at.Y - cy * z2 * Dpi, far2);
        }

        private static string NearestItem(Plan plan, double x, double y)
        {
            string best = "";
            double least = double.MaxValue;
            Action<string, RectangleF> look = (key, r) =>
            {
                if (r.IsEmpty) return;
                double dx = Math.Max(0, Math.Max(r.Left - x, x - r.Right)), dy = Math.Max(0, Math.Max(r.Top - y, y - r.Bottom));
                double d = dx * dx + dy * dy;
                if (d < least) { least = d; best = key; }
            };
            foreach (var kv in plan.Box) look("b:" + kv.Key, kv.Value);
            for (int i = 0; i < plan.Row.Length; i++) look("r:" + i, plan.Row[i]);
            return best;
        }

        private static RectangleF ItemIn(Plan plan, string key)
        {
            RectangleF r;
            int i;
            if (key.StartsWith("b:")) return plan.Box.TryGetValue(key.Substring(2), out r) ? r : RectangleF.Empty;
            return key.StartsWith("r:") && int.TryParse(key.Substring(2), out i) && i < plan.Row.Length ? plan.Row[i] : RectangleF.Empty;
        }

        // The view on a place, at a zoom of the person's (100%: the card at its size).
        private void StandFocus(string key, double zoom)
        {
            zoom = Math.Max(OvMinZoom, Math.Min(OvMaxZoom, zoom));
            bool far = !NarrowNow && zoom < LeaveNear;
            var r = ItemIn(PlanOf(far, NarrowNow), key);
            if (r.IsEmpty) return;
            double z = far ? zoom / FarScale : zoom, h = ClientSize.Height - Px(FootRoom);
            Own(z, ClientSize.Width / 2.0 - (r.Left + r.Width / 2.0) * z * Dpi, h * 0.42 - (r.Top + r.Height / 2.0) * z * Dpi, far);
        }

        // ---- where things are (the classic map's keys, in this drawing) ----

        private RectangleF OvBoxRect(string id) { RectangleF r; return PlanNow.Box.TryGetValue(id ?? "", out r) ? r : RectangleF.Empty; }
        private RectangleF OvRowRect(int i) { var p = PlanNow; return i >= 0 && i < p.Row.Length ? p.Row[i] : RectangleF.Empty; }

        // Whether a place's "Nova reação" shows as a button: it, or one of its
        // reactions, is chosen.
        private bool AddOpen(string id)
        {
            var row = Selected == null ? null : Rows.Find(r => r.Id == Selected);
            if (row != null) return !row.Global && (row.Node ?? "") == id;
            return id.Length == 0 ? MainSelected : SelectedNode == id;
        }

        private bool StageOpen(string id) { return Selected == null && (id.Length == 0 ? MainSelected : SelectedNode == id); }

        private RectangleF InviteRect(Invite v, bool open)
        {
            if (v == null || Walk != null) return RectangleF.Empty;
            return (v.Open || open) && !v.Full.IsEmpty ? v.Full : v.Small;
        }

        private RectangleF OvAddRect(string id)
        {
            Invite v;
            return PlanNow.Add.TryGetValue(id ?? "", out v) ? InviteRect(v, AddOpen(id ?? "")) : RectangleF.Empty;
        }

        private RectangleF OvStageRect(string id)
        {
            Invite v;
            return PlanNow.Stage.TryGetValue(id ?? "", out v) ? InviteRect(v, StageOpen(id ?? "")) : RectangleF.Empty;
        }

        private RectangleF OvNextRect(int i)
        {
            var p = PlanNow;
            return i >= 0 && i < p.After.Length && p.After[i] != null ? InviteRect(p.After[i], Rows[i].Id == Selected) : RectangleF.Empty;
        }

        private RectangleF OvAnyRect { get { return InviteRect(PlanNow.Any, false); } }

        private string StandHit(Point p)
        {
            if (ButtonAt(p).Length > 0) return "";
            double z, ox, oy;
            bool far;
            StandView(out z, out ox, out oy, out far);
            var plan = PlanOf(far, NarrowNow);
            double k = z * Dpi;
            var at = new PointF((float)((p.X - ox) / k), (float)((p.Y - oy) / k));
            if (Walk == null)
            {
                // The "+" inside a box wins over the box; a small one has some room around.
                if (Near(InviteRect(plan.Any, false), at)) return "any";
                foreach (var kv in plan.Add) if (Near(InviteRect(kv.Value, AddOpen(kv.Key)), at)) return kv.Key.Length == 0 ? "add" : "a:" + kv.Key;
                foreach (var kv in plan.Stage) if (Near(InviteRect(kv.Value, StageOpen(kv.Key)), at)) return "s:" + kv.Key;
                for (int i = 0; i < plan.After.Length; i++) if (plan.After[i] != null && Near(InviteRect(plan.After[i], Rows[i].Id == Selected), at)) return "p:" + i;
            }
            for (int i = 0; i < plan.Row.Length; i++) if (plan.Row[i].Contains(at)) return "r:" + i;
            foreach (var kv in plan.Box) if (Near(kv.Value, at)) return kv.Key.Length == 0 ? "main" : "n:" + kv.Key;
            return "";
        }

        private static bool Near(RectangleF r, PointF at)
        {
            if (r.IsEmpty) return false;
            if (r.Width < 30) r.Inflate(3, 3);
            return r.Contains(at);
        }

        // The keyboard's way, as the map is read: the ones on top, then each
        // place with what is beside it and what comes after it.
        private List<string> StandStops()
        {
            var stops = new List<string>();
            var plan = PlanNow;
            if (Walk != null)
            {
                for (int i = 0; i < Rows.Count; i++) if (Walk.Can.Contains(Rows[i].Id)) stops.Add("r:" + i);
                foreach (var kv in plan.Box) if (Walk.Boxes.Contains(kv.Key)) stops.Add(kv.Key.Length == 0 ? "main" : "n:" + kv.Key);
                return stops;
            }
            var ways = new List<int>();
            for (int i = 0; i < Rows.Count; i++)
                if (Rows[i].Global && string.IsNullOrEmpty(Rows[i].Node))
                    if (Rows[i].Next != null && _nodes.Contains(Rows[i].Next)) ways.Add(i); else stops.Add("r:" + i);
            if (plan.Any != null) stops.Add("any");
            var seen = new HashSet<string>();
            StandStops("", false, plan, stops, seen);
            foreach (int i in ways)
            {
                stops.Add("r:" + i);
                StandStops(Rows[i].Next.Id ?? "", Rows[i].Next.Watch, plan, stops, seen);
            }
            return stops;
        }

        private void StandStops(string id, bool watch, Plan plan, List<string> stops, HashSet<string> seen)
        {
            if (!seen.Add(id)) return;
            stops.Add(id.Length == 0 ? "main" : "n:" + id);
            List<MapRow> rows;
            var own = new List<int>();
            if (_fans.TryGetValue(id, out rows))
                foreach (var r in rows) if (!(id.Length == 0 && r.Global)) own.Add(Rows.IndexOf(r));
            Func<int, bool> leads = i => Rows[own[i]].Next != null && _nodes.Contains(Rows[own[i]].Next);
            int down = FlowPlaces.Down(own.Count, watch, leads);
            for (int i = 0; i < own.Count; i++) if (i != down && !leads(i)) stops.Add("r:" + own[i]);
            if (plan.Add.ContainsKey(id)) stops.Add(id.Length == 0 ? "add" : "a:" + id);
            for (int i = 0; i < own.Count; i++)
                if (i != down && leads(i))
                {
                    stops.Add("r:" + own[i]);
                    StandStops(Rows[own[i]].Next.Id ?? "", Rows[own[i]].Next.Watch, plan, stops, seen);
                }
            if (down >= 0)
            {
                stops.Add("r:" + own[down]);
                if (leads(down)) StandStops(Rows[own[down]].Next.Id ?? "", Rows[own[down]].Next.Watch, plan, stops, seen);
                else if (plan.After[own[down]] != null) stops.Add("p:" + own[down]);
            }
            else if (plan.Stage.ContainsKey(id)) stops.Add("s:" + id);
        }

        // What a screen reader says of an item of this drawing.
        private string StandSpeech(string item)
        {
            int i;
            if (item == "any") return "Nova reação que vale em qualquer etapa";
            if (item == "main") return MainSpeech.Length > 0 ? MainSpeech : "Etapa " + MainNumber + ", " + MainName;
            if (item.StartsWith("n:")) { var n = NodeById(item.Substring(2)); return n == null ? "" : n.Speech.Length > 0 ? n.Speech : n.Name; }
            if (item == "add" || item.StartsWith("a:")) return "Nova reação em " + PlaceSaid(item == "add" ? "" : item.Substring(2));
            if (item.StartsWith("s:")) return "Próxima etapa, depois de " + PlaceSaid(item.Substring(2));
            if (item.StartsWith("p:") && int.TryParse(item.Substring(2), out i) && i < Rows.Count) return "Próxima etapa, depois de " + Rows[i].Name;
            if (item.StartsWith("r:") && int.TryParse(item.Substring(2), out i) && i < Rows.Count)
                return (Rows[i].Speech.Length > 0 ? Rows[i].Speech : RowLabel(Rows[i])) + (Rows[i].RunCount > 0 ? " Respondeu " + Rows[i].RunCount + (Rows[i].RunCount == 1 ? " vez" : " vezes") + " na última rodada." : "");
            return "";
        }

        private string PlaceSaid(string id)
        {
            if (id.Length == 0) return "etapa " + MainNumber + ", " + MainName;
            var n = NodeById(id);
            return n == null ? "" : n.Watch ? "uma espera" : "etapa " + n.Number + ", " + n.Name;
        }

        // ---- the buttons drawn on the map (control pixels) ----

        // −, the zoom, + and Ver tudo, at the foot on the right.
        internal Rectangle ZoomGroup
        {
            get
            {
                int w = Px(3 + 30 + 40 + 30 + 7 + 3) + FitWidth + GroupExtra;
                return new Rectangle(ClientSize.Width - Px(10) - w, ClientSize.Height - Px(10) - Px(34), w, Px(34));
            }
        }

        // Room at the group's end for a button of the page's (control pixels).
        public int GroupExtra;

        private int FitWidth { get { return ZoomCompact ? Px(30) : Px(8 + 15 + 7 + 8) + Draw.MeasureText(FitWords, Fonts.SmallBold, 0f).Width; } }
        internal const string FitWords = "Ver tudo";

        private Rectangle StandButton(string name)
        {
            var b = ZoomGroup;
            int y = b.Top + Px(3), h = b.Height - Px(6);
            switch (name)
            {
                case "minus": return new Rectangle(b.Left + Px(3), y, Px(30), h);
                case "percent": return new Rectangle(b.Left + Px(33), y, Px(40), h);
                case "plus": return new Rectangle(b.Left + Px(73), y, Px(30), h);
                case "fit": return new Rectangle(b.Right - Px(3) - GroupExtra - FitWidth, y, FitWidth, h);
                case "up": return new Rectangle(ClientSize.Width - Px(10) - Px(34), Px(10), Px(34), Px(28));
                case "down": return new Rectangle(ClientSize.Width - Px(10) - Px(34), b.Top - Px(10) - Px(28), Px(34), Px(28));
            }
            return Rectangle.Empty;
        }

        // Whether there is more of the flow over or under what shows.
        private bool MoreOver(bool above)
        {
            double z, ox, oy;
            bool far;
            StandView(out z, out ox, out oy, out far);
            var plan = PlanOf(far, NarrowNow);
            return above ? oy < -Px(6) : oy + plan.H * z * Dpi > ClientSize.Height - Px(40);
        }

        private string _hotButton = "";

        private string ButtonAt(Point p)
        {
            foreach (var name in new[] { "minus", "plus", "fit" }) if (StandButton(name).Contains(p)) return name;
            if (ZoomGroup.Contains(p)) return "percent";
            if (StandButton("up").Contains(p) && MoreOver(true)) return "up";
            if (StandButton("down").Contains(p) && MoreOver(false)) return "down";
            return "";
        }

        private bool PressButton(Point p)
        {
            string name = ButtonAt(p);
            if (name.Length == 0) return false;
            if (name == "minus") StandZoom(StandMiddle, 1 / 1.2);
            else if (name == "plus") StandZoom(StandMiddle, 1.2);
            else if (name == "fit") ShowAll();
            else if (name == "up" || name == "down") Browse(name == "down" ? 1 : -1);
            return true;
        }

        private Point StandMiddle { get { return new Point(ClientSize.Width / 2, (ClientSize.Height - Px(FootRoom)) / 2); } }

        // About half a map up or down, never past the ends.
        private void Browse(int way)
        {
            double z, ox, oy;
            bool far;
            StandView(out z, out ox, out oy, out far);
            double h = ClientSize.Height, tall = PlanOf(far, NarrowNow).H * z * Dpi;
            double y = way < 0 ? Math.Min(Px(24), oy + h * 0.55) : Math.Max(h - Px(64) - tall, oy - h * 0.55);
            Own(z, ox, y, far);
        }

        // ---- the name whole, or what an alert says, in a tip ----

        private readonly Dictionary<string, string> _ovCut = new Dictionary<string, string>();
        private ToolTip _ovTip;
        private string _ovTipText = "";

        private void OvTipUpdate()
        {
            string text = "";
            if (Overview)
            {
                int i;
                string cut;
                if (!_ovCut.TryGetValue(_hover ?? "", out cut)) cut = "";
                if (_hover == "any") text = "Nova reação que vale em qualquer etapa";
                else if (_hover == "add" || _hover.StartsWith("a:")) text = "Nova reação aqui";
                else if (_hover.StartsWith("s:") || _hover.StartsWith("p:")) text = "Próxima etapa";
                else if (_hover.StartsWith("r:") && int.TryParse(_hover.Substring(2), out i) && i < Rows.Count)
                {
                    var row = Rows[i];
                    text = row.RunCount > 0 ? "Respondeu " + row.RunCount + (row.RunCount == 1 ? " vez" : " vezes") + ". Confira no jogo se o clique valeu."
                         : row.Alert.Length > 0 ? row.Alert : cut;
                    if (cut.Length > 0 && text != cut) text = cut + "\n" + text;
                }
                else if (_hover.StartsWith("n:")) { var n = NodeById(_hover.Substring(2)); text = n != null && n.Watch ? "Espera: nada roda até uma tela aparecer" : cut; }
                else text = cut;
                if (_hover.Length == 0) text = _hotButton == "minus" ? "Afastar" : _hotButton == "plus" ? "Aproximar" : _hotButton == "fit" ? "Ver o fluxo todo"
                                             : _hotButton == "up" ? "Ver o que está acima" : _hotButton == "down" ? "Ver o que está abaixo" : "";
            }
            if (text == _ovTipText) return;
            _ovTipText = text;
            if (_ovTip == null) _ovTip = new ToolTip { InitialDelay = 400, AutoPopDelay = 15000 };
            _ovTip.SetToolTip(this, text);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_ovTip != null) { _ovTip.Dispose(); _ovTip = null; }
                DropPlans();
                DropPictures();
            }
            base.Dispose(disposing);
        }

        // For the tests.
        internal string OverviewTip { get { return _ovTipText; } }
        internal bool OverviewNameCut(string hoverKey) { return _ovCut.ContainsKey(hoverKey ?? ""); }
        internal RectangleF StageInviteOnScreen(string nodeId) { var r = OvStageRect(nodeId); return r.IsEmpty ? RectangleF.Empty : ToScreen(r); }
        internal RectangleF AnyInviteOnScreen { get { var r = OvAnyRect; return r.IsEmpty ? RectangleF.Empty : ToScreen(r); } }
        internal Rectangle StandButtonForTests(string name) { return StandButton(name); }
        internal string ItemAt(Point p) { return HitItem(p); }

        // ---- paint ----

        // The map's own colour: the panel's surface, a little back.
        private Color MapBack { get { return PaperOf(T); } }
        internal static Color PaperOf(Theme t) { return Theme.Blend(t.Surface, t.Background, 0.55); }

        // One paint: where the drawing is on the control and its fonts.
        private sealed class Pass : IDisposable
        {
            public Graphics G;
            public Theme T;
            public Plan Plan;
            public bool Far, Narrow;
            public float K;
            public double Ox, Oy;
            public Rectangle Clip;
            public Color Back, Line, Faint;
            private readonly double _dpi;
            private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();

            public Pass(double dpi) { _dpi = dpi; }

            public RectangleF At(RectangleF r) { return new RectangleF((float)(Ox + r.X * K), (float)(Oy + r.Y * K), r.Width * K, r.Height * K); }

            // `points`: in the design's pixels, 0 for the font's own.
            public Font Font(Font f, float pixels = 0)
            {
                float size = (pixels > 0 ? pixels * 0.75f : f.SizeInPoints) * K / (float)_dpi * Draw.TextScale;
                string key = f.Name + "|" + (int)f.Style + "|" + size.ToString("0.00");
                Font made;
                if (!_fonts.TryGetValue(key, out made)) _fonts[key] = made = new Font(f.FontFamily, Math.Max(4f, size), f.Style, GraphicsUnit.Point);
                return made;
            }

            public void Dispose() { foreach (var f in _fonts.Values) f.Dispose(); }
        }

        private void PaintStand(Graphics g)
        {
            var box = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            var back = MapBack;
            Draw.FillRounded(g, box, Px(12), back);
            _runMarks.Clear();
            _waitDrawn.Clear();
            _ovCut.Clear();
            _stoppedDrawn = null;
            _stopTagRect = RectangleF.Empty;
            double z, ox, oy;
            bool far;
            StandView(out z, out ox, out oy, out far);
            var state = g.Save();
            using (var inside = Draw.Rounded(box, Px(12))) g.SetClip(inside, CombineMode.Intersect);
            PaintGrid(g, box, (far ? z * FarScale : z) * Dpi, ox, oy);
            TraceSelection();
            using (var p = new Pass(Dpi)
            {
                G = g, T = T, Plan = PlanOf(far, NarrowNow), Far = far, Narrow = NarrowNow, K = (float)(z * Dpi), Ox = ox, Oy = oy, Clip = box, Back = back,
                Line = Theme.Apart(Theme.Blend(back, T.Text, 0.36), back, 3.6), Faint = Theme.Blend(back, T.Text, 0.24)
            })
            {
                PaintWays(p);
                string returns = PaintReturn(p);
                foreach (var w in p.Plan.Words)
                {
                    var r = p.At(new RectangleF(w.Key.X, w.Key.Y, 240, 18));
                    if (r.IntersectsWith(box)) Draw.Text(g, w.Value, p.Font(Fonts.SmallBold), T.TextSecondary, Rectangle.Round(r), ContentAlignment.MiddleLeft);
                }
                PaintStage(p, "", null, returns);
                foreach (var n in _nodes) PaintStage(p, n.Id ?? "", n, returns);
                for (int i = 0; i < Rows.Count; i++) if (far) PaintPill(p, i); else PaintCard(p, i);
                PaintInvites(p);
                PaintOrs(p);
                if (ShowsFocus)
                {
                    var at = RectOf(KeyNow);
                    if (!at.IsEmpty)
                    {
                        var ring = Rectangle.Round(p.At(at));
                        ring.Inflate(Px(4), Px(4));
                        Draw.StrokeRounded(g, ring, Math.Min(Px(13), ring.Height / 2), T.AccentInk, 1.5f);
                    }
                }
            }
            PaintStandButtons(g);
            g.Restore(state);
            Draw.StrokeRounded(g, box, Px(12), T.Border, 1f);
            OvTipUpdate();
        }

        private void PaintWays(Pass p)
        {
            using (var at = new Matrix(p.K, 0, 0, p.K, (float)p.Ox, (float)p.Oy))
                // The lit ones last: over the others where they share a line.
                for (int turn = 0; turn < 3; turn++)
                {
                    if (turn == 1 && Walk != null) continue;   // nothing can be added in the preview
                    var color = turn == 2 ? T.Accent : turn == 1 ? p.Faint : p.Line;
                    using (var pen = new Pen(color, Math.Max(1f, (turn == 2 ? 2.4f : turn == 1 ? 1.4f : 1.6f) * p.K)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        if (turn == 1) { pen.DashPattern = new[] { 2.8f, 3.6f }; pen.StartCap = pen.EndCap = LineCap.Flat; }
                        foreach (var w in p.Plan.Ways)
                        {
                            bool on = !w.New && (Walk != null ? Walk.Rows : _pathRows).Contains(Rows[w.Row].Id);
                            if ((w.New ? 1 : on ? 2 : 0) != turn) continue;
                            using (var path = (GraphicsPath)w.Path.Clone())
                            {
                                path.Transform(at);
                                var b = path.GetBounds();
                                b.Inflate(4, 4);
                                if (b.IntersectsWith(p.Clip)) p.G.DrawPath(pen, path);
                            }
                        }
                    }
                }
        }

        // Where the chosen reaction goes back to: a dotted line around what is
        // between them. The place's id (null: it does not go back).
        private string PaintReturn(Pass p)
        {
            if (Walk != null || Selected == null) return null;
            int i = Rows.FindIndex(r => r.Id == Selected);
            if (i < 0 || Rows[i].BackTo == null) return null;
            RectangleF to;
            if (!p.Plan.Box.TryGetValue(Rows[i].BackTo, out to)) return null;
            var from = p.Plan.Row[i];
            float top = Math.Min(from.Top, to.Top) - 14, low = Math.Max(from.Bottom, to.Top) + 4, x = 0;
            Action<RectangleF> pass = r => { if (!r.IsEmpty && r.Top < low && r.Bottom > top) x = Math.Max(x, r.Right); };
            foreach (var r in p.Plan.Box.Values) pass(r);
            foreach (var r in p.Plan.Row) pass(r);
            foreach (var kv in p.Plan.Add) pass(InviteRect(kv.Value, AddOpen(kv.Key)));
            x += p.Narrow ? 9 : 16;
            float y1 = from.Top + from.Height / 2, y2 = to.Top - 11, end = to.Right - (p.Far ? 14 : 34);
            float way = y2 < y1 ? -1 : 1, c = Math.Min(8, Math.Abs(y2 - y1) / 2);
            using (var path = new GraphicsPath())
            using (var at = new Matrix(p.K, 0, 0, p.K, (float)p.Ox, (float)p.Oy))
            using (var pen = new Pen(T.Accent, Math.Max(1f, 1.8f * p.K)) { DashStyle = DashStyle.Custom, DashPattern = new[] { 0.1f, 2.6f }, DashCap = DashCap.Round, LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var solid = new Pen(T.Accent, Math.Max(1f, 1.8f * p.K)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                path.AddLine(from.Right, y1, x - c, y1);
                Corner(path, x - c, y1, x, y1, x, y1 + way * c);
                path.AddLine(x, y1 + way * c, x, y2 - way * c);
                Corner(path, x, y2 - way * c, x, y2, x - c, y2);
                path.AddLine(x - c, y2, end + 8, y2);
                Corner(path, end + 8, y2, end, y2, end, y2 + 8);
                path.Transform(at);
                p.G.DrawPath(pen, path);
                using (var tip = new GraphicsPath())
                {
                    TipDown(tip, end, y2 + 9);
                    tip.Transform(at);
                    p.G.DrawPath(solid, tip);
                }
            }
            return Rows[i].BackTo;
        }

        private static void Ring(Graphics g, Rectangle r, int radius, Color color, float width)
        {
            r.Inflate(1, 1);
            Draw.StrokeRounded(g, r, radius + 1, color, width);
        }

        // Fainter, as if seen through the map: over what was drawn, the map's colour.
        private static void Fade(Pass p, Rectangle r, int radius, double keep)
        {
            r.Inflate(1, 1);
            Draw.FillRounded(p.G, r, radius + 1, Color.FromArgb((int)(255 * (1 - keep)), p.Back));
        }

        private void PaintStage(Pass p, string id, MapNode n, string returns)
        {
            RectangleF canvas;
            if (!p.Plan.Box.TryGetValue(id, out canvas)) return;
            var r = p.At(canvas);
            var seen = r;
            seen.Inflate(12 * p.K, 14 * p.K);
            if (!seen.IntersectsWith(p.Clip)) return;
            var g = p.G;
            float k = p.K;
            bool main = n == null, watch = !main && n.Watch;
            bool chosen = Walk == null && Selected == null && (main ? MainSelected : SelectedNode == id), at = Walk != null && Walk.At == id;
            bool stopped = Walk == null && (main ? MainRunStop : n.RunStop), hot = _hover == (main ? "main" : "n:" + id);
            bool missing = main ? MainMissing : n.Missing;
            string name = main ? MainName : n.Name;
            var rr = Rectangle.Round(r);
            int radius = watch ? rr.Height / 2 : Math.Max(2, (int)(10 * k));
            var fill = chosen || at ? T.Picked : watch ? (hot ? T.SurfaceHover : p.Back) : hot ? Theme.Blend(T.Box, T.Text, 0.05) : T.Box;
            Draw.FillRounded(g, rr, radius, fill);
            if (!chosen && !at && !stopped)
                Draw.StrokeRounded(g, rr, radius, missing ? Theme.Blend(p.Back, T.Warning, 0.62) : watch ? p.Faint : T.RaisedBorder, Math.Max(1f, (missing ? 1.5f : 1f) * k));
            if (watch)
            {
                bool alone = p.Plan.Clock.Contains(id);
                float icon = 13 * k;
                var ink = chosen || at || hot ? T.Text : T.TextSecondary;
                float ix = alone ? r.Left + (r.Width - icon) / 2 : r.Left + 10 * k;
                Icons.Paint(g, Icons.Clock, Rectangle.Round(new RectangleF(ix, r.Top + (r.Height - icon) / 2, icon, icon)), ink);
                if (!alone)
                    Draw.Text(g, p.Far ? "Espera" : n.Words, p.Font(Fonts.SmallBold), ink, Rectangle.Round(new RectangleF(ix + icon + 7 * k, r.Top, r.Right - ix - icon - 15 * k, r.Height)), ContentAlignment.MiddleLeft);
            }
            else
            {
                float d = 22 * k, x = r.Left + 12 * k, cy = r.Top + r.Height / 2;
                var ball = new RectangleF(x, cy - d / 2, d, d);
                bool lit = chosen || at;
                using (var b = new SolidBrush(lit ? T.AccentFill : T.Selected)) g.FillEllipse(b, ball);
                string number = main ? MainNumber : n.Number;
                Draw.Text(g, number, p.Font(Fonts.SmallBold, number.Length > 2 ? 10f : 12f), lit ? T.AccentText : T.Text, Rectangle.Round(ball), ContentAlignment.MiddleCenter);
                x += d + 11 * k;
                float end = r.Right - (p.Far && Walk == null ? 35 * k : 12 * k);
                int fewer = main ? MainGlobalsOff.Count : n.GlobalsOff.Count;
                if (fewer > 0)
                {
                    // It does not look for all of the ones that count in any stage.
                    var f = p.Font(Fonts.Small);
                    float w = Draw.MeasureText("−" + fewer, f, 0f).Width + 2;
                    Draw.Text(g, "−" + fewer, f, T.TextSecondary, Rectangle.Round(new RectangleF(end - w, r.Top, w + 1, r.Height)), ContentAlignment.MiddleRight);
                    end -= w + 6 * k;
                }
                string line = p.Far ? "" : main ? MainLine : n.Line;
                float top = line.Length == 0 ? cy - 9.5f * k : cy - 17.5f * k;
                var fn = p.Font(Fonts.Name);
                var room = Rectangle.Round(new RectangleF(x, top, Math.Max(1, end - x), 19 * k));
                Draw.Text(g, name, fn, missing ? T.WarningInk : T.Text, room, ContentAlignment.MiddleLeft);
                if (!string.IsNullOrEmpty(name) && Draw.MeasureText(name, fn, 0f).Width > room.Width + 1) _ovCut[main ? "main" : "n:" + id] = name;
                if (line.Length > 0) Draw.Text(g, line, p.Font(Fonts.Small), missing ? T.WarningInk : T.TextSecondary, Rectangle.Round(new RectangleF(x, top + 19 * k, Math.Max(1, end - x), 16 * k)), ContentAlignment.MiddleLeft);
            }
            if (Walk != null ? !Walk.Boxes.Contains(id) && !at : main ? MainBlocked : n.Blocked) Fade(p, rr, radius, Walk != null ? 0.38 : 0.5);
            if (chosen || at) Ring(g, rr, radius, T.Accent, Math.Max(1.6f, 2f * k));
            else if (stopped) Ring(g, rr, radius, T.TextSecondary, Math.Max(1.6f, 2f * k));
            string tag = stopped ? "parou aqui" : at ? "está aqui" : returns == id ? "volta para cá" : "";
            if (tag.Length > 0)
            {
                var f = p.Font(Fonts.SmallBold);
                float w = Draw.MeasureText(tag, f, 0f).Width + 14 * k, h = 19 * k;
                // Over the box's corner; a clock has it beside.
                var where = Rectangle.Round(watch ? new RectangleF(r.Right + 6 * k, r.Top + (r.Height - h) / 2, w, h) : new RectangleF(r.Right - 10 * k - w, r.Top - 10 * k, w, h));
                var paper = stopped ? T.TextSecondary : at ? T.AccentFill : Theme.Blend(T.Surface, T.Accent, 0.12);
                Draw.FillRounded(g, where, Math.Max(2, (int)(5 * k)), paper);
                if (!stopped && !at) Draw.StrokeRounded(g, where, Math.Max(2, (int)(5 * k)), T.Accent, 1f);
                Draw.Text(g, tag, f, stopped ? Theme.On(paper) : at ? T.AccentText : T.AccentInk, where, ContentAlignment.MiddleCenter);
                if (stopped) { _stopTagRect = where; _stoppedDrawn = id; }
            }
        }

        // How much of a row shows: whole, half (off, or never reached), or
        // barely (not looked for where the preview is).
        private double Shown(MapRow row)
        {
            if (Walk != null) return Walk.Can.Contains(row.Id) || Walk.Rows.Contains(row.Id) ? 1 : 0.38;
            return row.Off || row.Unreached ? 0.5 : 1;
        }

        private void PaintCard(Pass p, int i)
        {
            if (i >= p.Plan.Row.Length || p.Plan.Row[i].IsEmpty) return;
            var row = Rows[i];
            var r = p.At(p.Plan.Row[i]);
            var seen = r;
            seen.Inflate(10 * p.K, 10 * p.K);
            if (!seen.IntersectsWith(p.Clip)) return;
            var g = p.G;
            float k = p.K, cy = r.Top + r.Height / 2;
            bool chosen = Walk == null && row.Id == Selected, missing = row.Missing.Length > 0;
            bool hot = _hover == "r:" + i && (Walk == null || Walk.Can.Contains(row.Id));
            var rr = Rectangle.Round(r);
            int radius = Math.Max(2, (int)(10 * k));
            Draw.FillRounded(g, rr, radius, chosen ? T.Picked : hot ? T.SurfaceHover : T.Surface);
            if (!chosen) Draw.StrokeRounded(g, rr, radius, missing ? Theme.Blend(p.Back, T.Warning, 0.62) : T.RaisedBorder, Math.Max(1f, (missing ? 1.5f : 1f) * k));
            PaintPicture(p, row, Rectangle.Round(new RectangleF(r.Left + 7 * k, cy - 24 * k, 88 * k, 48 * k)), 6 * k, false);
            float x = r.Left + 105 * k, end = r.Right - 4 * k;
            bool count = row.RunCount > 0 && Walk == null;
            if (row.Alert.Length > 0 && Walk == null && !count)
            {
                float a = 14 * k;
                Icons.Paint(g, Icons.Info, Rectangle.Round(new RectangleF(end - a - 3 * k, cy - a / 2, a, a)), T.WarningInk);
                end -= a + 8 * k;
            }
            var fn = p.Font(Fonts.Semi);
            var room = Rectangle.Round(new RectangleF(x, cy - 18 * k, Math.Max(1, end - x), 18 * k));
            Draw.Text(g, row.Name, fn, T.Text, room, ContentAlignment.MiddleLeft);
            if (Draw.MeasureText(row.Name, fn, 0f).Width > room.Width + 1) _ovCut["r:" + i] = row.Name;
            float icon = 13 * k;
            var ink = missing ? T.WarningInk : T.TextSecondary;
            Icons.Paint(g, row.Glyph, Rectangle.Round(new RectangleF(x, cy + 2.5f * k, icon, icon)), missing ? T.WarningInk : T.Muted);
            Draw.Text(g, row.Line, p.Font(Fonts.Small), ink, Rectangle.Round(new RectangleF(x + icon + 5 * k, cy + 1 * k, Math.Max(1, end - x - icon - 5 * k), 17 * k)), ContentAlignment.MiddleLeft);
            double shown = Shown(row);
            if (shown < 1) Fade(p, rr, radius, shown);
            if (chosen) Ring(g, rr, radius, T.Accent, Math.Max(1.6f, 2f * k));
            if (count)
            {
                var f = p.Font(Fonts.SmallBold);
                string text = row.RunCount + "×";
                float w = Math.Max(20 * k, Draw.MeasureText(text, f, 0f).Width + 12 * k), h = 18 * k;
                var where = Rectangle.Round(new RectangleF(r.Right + 7 * k - w, r.Top - 8 * k, w, h));
                Draw.FillRounded(g, where, where.Height / 2, T.Success);
                Draw.Text(g, text, f, Theme.On(T.Success), where, ContentAlignment.MiddleCenter);
                _runMarks[row.Id] = text;
            }
        }

        private void PaintPill(Pass p, int i)
        {
            if (i >= p.Plan.Row.Length || p.Plan.Row[i].IsEmpty) return;
            var row = Rows[i];
            var r = p.At(p.Plan.Row[i]);
            if (!r.IntersectsWith(p.Clip)) return;
            var g = p.G;
            float k = p.K, cy = r.Top + r.Height / 2;
            bool chosen = Walk == null && row.Id == Selected, missing = row.Missing.Length > 0;
            bool hot = _hover == "r:" + i && (Walk == null || Walk.Can.Contains(row.Id));
            var rr = Rectangle.Round(r);
            int radius = rr.Height / 2;
            Draw.FillRounded(g, rr, radius, chosen ? T.Picked : hot ? T.SurfaceHover : T.Surface);
            if (!chosen) Draw.StrokeRounded(g, rr, radius, missing ? Theme.Blend(p.Back, T.Warning, 0.62) : T.RaisedBorder, Math.Max(1f, (missing ? 1.5f : 1f) * k));
            PaintPicture(p, row, Rectangle.Round(new RectangleF(r.Left + 4 * k, cy - 11 * k, 44 * k, 22 * k)), 11 * k, true);
            float x = r.Left + 56 * k, end = r.Right - 12 * k;
            var fn = p.Font(Fonts.Semi, 12.5f);
            var fs = p.Font(Fonts.Small);
            float need = Draw.MeasureText(row.Name, fn, 0f).Width;
            // Where it goes, in words if the name leaves them the room; its sign always.
            float icon = 12 * k;
            string count = row.RunCount > 0 && Walk == null ? row.RunCount + "×" : "";
            string brief = count.Length > 0 ? "" : row.Brief;
            float briefW = brief.Length == 0 ? 0 : Draw.MeasureText(brief, fs, 0f).Width + 4 * k;
            if (briefW > 0 && x + need + 8 * k + icon + briefW > end) { brief = ""; briefW = 0; }
            float sign = end - icon - briefW;
            Icons.Paint(g, row.Glyph, Rectangle.Round(new RectangleF(sign, cy - icon / 2, icon, icon)), missing ? T.WarningInk : T.Muted);
            if (brief.Length > 0) Draw.Text(g, brief, fs, T.TextSecondary, Rectangle.Round(new RectangleF(sign + icon + 4 * k, r.Top, briefW + 2, r.Height)), ContentAlignment.MiddleLeft);
            end = sign - 8 * k;
            if (count.Length > 0)
            {
                var f = p.Font(Fonts.SmallBold);
                float w = Math.Max(18 * k, Draw.MeasureText(count, f, 0f).Width + 10 * k), h = 18 * k;
                var where = Rectangle.Round(new RectangleF(end - w, cy - h / 2, w, h));
                Draw.FillRounded(g, where, where.Height / 2, T.Success);
                Draw.Text(g, count, f, Theme.On(T.Success), where, ContentAlignment.MiddleCenter);
                _runMarks[row.Id] = count;
                end -= w + 6 * k;
            }
            else if (row.Alert.Length > 0 && Walk == null)
            {
                float a = 13 * k;
                Icons.Paint(g, Icons.Info, Rectangle.Round(new RectangleF(end - a, cy - a / 2, a, a)), T.WarningInk);
                end -= a + 6 * k;
            }
            var room = Rectangle.Round(new RectangleF(x, r.Top, Math.Max(1, end - x), r.Height));
            Draw.Text(g, row.Name, fn, T.Text, room, ContentAlignment.MiddleLeft);
            if (need > room.Width + 1) _ovCut["r:" + i] = row.Name;
            double shown = Shown(row);
            if (shown < 1) Fade(p, rr, radius, shown);
            if (chosen) Ring(g, rr, radius, T.Accent, Math.Max(1.6f, 2f * k));
        }

        // The reactions' small pictures, made once at each size: a drag only
        // moves them.
        private readonly Dictionary<string, Bitmap> _pictures = new Dictionary<string, Bitmap>();
        private List<MapRow> _picturesOf;
        private float _picturesK;
        private Theme _picturesT;      // the marks on them are in its colours

        private void DropPictures()
        {
            foreach (var b in _pictures.Values) b.Dispose();
            _pictures.Clear();
        }

        private void PaintPicture(Pass p, MapRow row, Rectangle at, float radius, bool plain)
        {
            if (row.Thumb == null && row.Frame == null)
            {
                ReactionPhoto.PaintMissing(p.G, T, at, radius, p.K, p.Font(Fonts.SmallBold, plain ? 12f : 15f));
                return;
            }
            if (!ReferenceEquals(_picturesOf, Rows) || !ReferenceEquals(_picturesT, T) || Math.Abs(_picturesK - p.K) > 0.0005f)
            {
                DropPictures();
                _picturesOf = Rows;
                _picturesK = p.K;
                _picturesT = T;
            }
            string key = row.Id + "|" + at.Width + "x" + at.Height;
            Bitmap b;
            if (!_pictures.TryGetValue(key, out b))
            {
                b = new Bitmap(Math.Max(1, at.Width + 1), Math.Max(1, at.Height + 1), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                    ReactionPhoto.Paint(g, T, new Rectangle(0, 0, at.Width, at.Height), radius, p.K, row.Frame, row.Thumb, row.Cut, row.Clicks, row.Aspect, true, plain);
                _pictures[key] = b;
            }
            p.G.DrawImageUnscaled(b, at.Location);
        }

        private void PaintInvites(Pass p)
        {
            if (Walk != null) return;
            PaintInvite(p, p.Plan.Any, false, "any", "Reação em qualquer etapa");
            foreach (var kv in p.Plan.Add) PaintInvite(p, kv.Value, AddOpen(kv.Key), kv.Key.Length == 0 ? "add" : "a:" + kv.Key, "Nova reação");
            foreach (var kv in p.Plan.Stage) PaintInvite(p, kv.Value, StageOpen(kv.Key), "s:" + kv.Key, "Próxima etapa");
            for (int i = 0; i < p.Plan.After.Length; i++) PaintInvite(p, p.Plan.After[i], Rows[i].Id == Selected, "p:" + i, "Próxima etapa");
        }

        private void PaintInvite(Pass p, Invite v, bool open, string key, string words)
        {
            var canvas = InviteRect(v, open);
            if (canvas.IsEmpty) return;
            var r = p.At(canvas);
            if (!r.IntersectsWith(p.Clip)) return;
            float k = p.K, icon = 14 * k;
            var rr = Rectangle.Round(r);
            bool hot = _hover == key, full = canvas.Width > 40;
            int radius = full ? Math.Max(2, (int)(10 * k)) : rr.Height / 2;
            var fill = v.Inside ? Theme.Blend(T.Box, T.Accent, hot ? 0.2 : 0.06) : hot ? Theme.Blend(p.Back, T.Accent, 0.16) : p.Back;
            Draw.FillRounded(p.G, rr, radius, fill);
            Draw.StrokeRounded(p.G, rr, radius, Theme.Blend(v.Inside ? T.Box : p.Back, T.Accent, 0.42), Math.Max(1f, k));
            if (!full)
            {
                Icons.Paint(p.G, Icons.Plus, Rectangle.Round(new RectangleF(r.Left + (r.Width - icon) / 2, r.Top + (r.Height - icon) / 2, icon, icon)), T.AccentInk);
                return;
            }
            var f = p.Font(Fonts.Semi, 12.5f);
            float w = Draw.MeasureText(words, f, 0f).Width, x = r.Left + (r.Width - icon - 7 * k - w) / 2;
            Icons.Paint(p.G, Icons.Plus, Rectangle.Round(new RectangleF(x, r.Top + (r.Height - icon) / 2, icon, icon)), T.AccentInk);
            Draw.Text(p.G, words, f, T.AccentInk, Rectangle.Round(new RectangleF(x + icon + 7 * k, r.Top, w + 3, r.Height)), ContentAlignment.MiddleLeft);
        }

        private void PaintOrs(Pass p)
        {
            if (p.Plan.Or.Count == 0) return;
            var f = p.Font(Fonts.SmallBold);
            float w = Draw.MeasureText("ou", f, 0f).Width + 9 * p.K, h = 17 * p.K;
            foreach (var o in p.Plan.Or)
            {
                var c = p.At(new RectangleF(o.X, o.Y, 0, 0));
                var r = Rectangle.Round(new RectangleF(c.X - w / 2, c.Y - h / 2, w, h));
                if (!r.IntersectsWith(p.Clip)) continue;
                Draw.FillRounded(p.G, r, Math.Max(2, (int)(6 * p.K)), p.Back);
                Draw.StrokeRounded(p.G, r, Math.Max(2, (int)(6 * p.K)), p.Line, 1f);
                Draw.Text(p.G, "ou", f, T.Text, r, ContentAlignment.MiddleCenter);
            }
        }

        private void PaintStandButtons(Graphics g)
        {
            var b = ZoomGroup;
            var paper = ToolGroup.PaperOf(T);
            Draw.FillRounded(g, b, Px(10), paper);
            Draw.StrokeRounded(g, b, Px(10), T.RaisedBorder, 1f);
            foreach (var name in new[] { "minus", "plus", "fit" })
                if (_hotButton == name) Draw.FillRounded(g, StandButton(name), Px(7), T.SurfaceHover);
            int side = Px(14);
            Action<string, string> icon = (name, glyph) =>
            {
                var r = StandButton(name);
                Icons.Paint(g, glyph, new Rectangle(r.Left + (r.Width - side) / 2, r.Top + (r.Height - side) / 2, side, side), T.Text);
            };
            icon("minus", Icons.Minus);
            icon("plus", Icons.Plus);
            Draw.Text(g, ZoomPercent + "%", Fonts.Small, T.TextSecondary, StandButton("percent"), ContentAlignment.MiddleCenter);
            var fit = StandButton("fit");
            using (var pen = new Pen(T.RaisedBorder))
            {
                g.DrawLine(pen, fit.Left - Px(4), b.Top + Px(9), fit.Left - Px(4), b.Bottom - Px(9));
                if (GroupExtra > 0) g.DrawLine(pen, fit.Right + Px(3), b.Top + Px(9), fit.Right + Px(3), b.Bottom - Px(9));
            }
            if (ZoomCompact) icon("fit", Icons.Fit);
            else
            {
                int i = Px(15);
                Icons.Paint(g, Icons.Fit, new Rectangle(fit.Left + Px(8), fit.Top + (fit.Height - i) / 2, i, i), T.Text);
                Draw.Text(g, FitWords, Fonts.SmallBold, T.Text, new Rectangle(fit.Left + Px(8) + i + Px(7), fit.Top, fit.Width - Px(8) - i - Px(7), fit.Height), ContentAlignment.MiddleLeft);
            }
            foreach (var name in new[] { "up", "down" })
            {
                if (!MoreOver(name == "up")) continue;
                var r = StandButton(name);
                Draw.FillRounded(g, r, Px(9), _hotButton == name ? T.SurfaceHover : paper);
                Draw.StrokeRounded(g, r, Px(9), T.RaisedBorder, 1f);
                icon(name, name == "up" ? Icons.Up : Icons.Down);
            }
        }
    }
}
