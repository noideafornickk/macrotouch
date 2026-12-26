using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.15: the map's overview ("geral"). The detailed map gives each level
    // a band of 800 design pixels: a line of seven boxes never fitted, and at
    // the 20% that tried nothing was legible (a box did not even show its
    // name). Here the boxes go from top to bottom (a fork's boxes side by
    // side), each with its name and badges in a size that reads; the reaction
    // that leads to a box is named on the line into it, with its picture; the
    // others (it continues, goes back, stops, starts over) are pills beside
    // their box. The rows, boxes and "new" rows are the detailed map's: hit
    // tests, the keyboard, Reveal and FocusOn work on these places unchanged.
    internal sealed partial class FlowMap
    {
        // Set by the page (Settings.FlowMapMode). Off: the detailed map, as before.
        public bool Overview;

        // 3.5.16 (D5): every box is as wide as the longest name needs at the
        // least zoom (its icon and badges with it), from the least to the most
        // here: up to the most, no name is cut at any zoom.
        private const int OvBoxMinW = 176, OvBoxMaxW = 300;
        private float _ovBoxW = OvBoxMinW;
        private const int OvBoxH = 36, OvPillH = 24, OvPillGap = 4, OvGapV = 40, OvGapH = 28, OvSideGap = 12;
        private const int OvLabelH = 24, OvLabelMaxW = 240, OvPillMaxW = 240, OvChipW = 176, OvChipH = 34, OvMargin = 16;
        // Below this, the overview's words stop shrinking (the detailed map's stop at 5 pt).
        private const float OvLeastPoints = 7.5f;
        internal const double OvMinZoom = 0.5;

        private sealed class OvBox
        {
            public string Id = "";                    // "" the main
            public MapNode Node;                      // null: the main
            public readonly List<OvBox> Kids = new List<OvBox>();
            public readonly List<int> KidRows = new List<int>();     // the row that leads to each kid
            public readonly List<int> Pills = new List<int>();       // rows that stay with this box
            public int NextRow = -1;                  // a row whose "+ Próximo passo" hangs under this box
            public bool LineEnd;                      // its "new" row makes the line's next step
            public bool Empty;                        // no reaction at all: nothing takes the flow from here
            public bool Stopped;                      // the last run stopped here ("parou aqui" over it)
            public List<string> GlobalsOn, GlobalsOff;  // 3.5.9: the whole flow's it looks for (or not)
            public bool HasTag;                       // ... said in its column, under its pills
            public int Level;
            public float SlotW;                       // the chip or tag under it (0: none)
            public float SubW, Left, X, Y;
        }

        private readonly Dictionary<string, RectangleF> _ovBox = new Dictionary<string, RectangleF>();
        private readonly Dictionary<string, RectangleF> _ovAdd = new Dictionary<string, RectangleF>();
        private readonly Dictionary<string, RectangleF> _ovEnd = new Dictionary<string, RectangleF>();
        private readonly Dictionary<string, RectangleF> _ovTag = new Dictionary<string, RectangleF>();
        private readonly Dictionary<string, string> _ovTagText = new Dictionary<string, string>();
        private RectangleF[] _ovRow = new RectangleF[0];
        private RectangleF[] _ovNext = new RectangleF[0];
        private bool[] _ovPill = new bool[0];
        private readonly List<KeyValuePair<int, PointF[]>> _ovLines = new List<KeyValuePair<int, PointF[]>>();
        private float _ovW, _ovH;
        // What the layout was made for (compared by reference and value).
        private List<MapRow> _ovFor;
        private string _ovKeyText;

        private string OvKey()
        {
            return (Selected ?? "") + "|" + (SelectedNode ?? "") + "|" + MainSelected + "|" + AddEnabled + "|" + MainNextStep + "|" +
                   MainRunStop + "|" + DeviceDpi + "|" + Draw.TextScale + "|" + Rows.Count + "|" + NoGlobalsTags + "|" +
                   string.Join(",", MainGlobalsOn.ToArray()) + "/" + string.Join(",", MainGlobalsOff.ToArray()) + "|" + _nodes.Count + "|" +
                   MainName + "|" + MainWait + "|" + MainOnce + "|" + MainMissing;
        }

        // A text's width in canvas units as painted at `k` (control pixels per
        // canvas unit): far out its words stay at OvLeastPoints, wider than 100%.
        private float OvTextW(string text, Font f, float k)
        {
            using (var font = OvFont(f, k)) return Draw.MeasureText(text ?? "", font, 0f).Width / k;
        }

        // The least zoom's k: the layout reserves what the words take there.
        private float OvKMin { get { return (float)(OvMinZoom * Dpi); } }

        // The zoom on screen (View's, without its lift over a card: that one
        // asks for a row's place, which asks for this).
        private float OvKNow()
        {
            double z = _z, ox, oy;
            if (!_own) AutoView(out z, out ox, out oy);
            return (float)(z * Dpi);
        }

        private float OvPillWidth(MapRow r, float k)
        {
            float w = 8 + 14 + 6 + OvTextW(PillWords(r), Fonts.SmallBold, k) + 10;
            return Math.Min(OvPillMaxW, Math.Max(64, w));
        }

        internal static string PillWords(MapRow r)
        {
            return r.Name + (r.Off ? " · desligada" : r.Missing.Length > 0 ? " · " + r.Missing : "");
        }

        private float OvLabelWidth(MapRow r, float k)
        {
            float w = 8 + (r.Thumb != null || r.Frame != null ? 30 + 6 : 0) + OvTextW(PillWords(r), Fonts.SmallBold, k) + 10;
            return Math.Min(OvLabelMaxW, Math.Max(60, w));
        }

        // A chip's width (Próximo passo, with its note): icon, words, padding.
        private float OvChipWidth(string text, string note, float k)
        {
            float words = Math.Max(OvTextW(text, Fonts.SmallBold, k), string.IsNullOrEmpty(note) ? 0 : OvTextW(note, Fonts.Small, k));
            return Math.Max(120, 10 + 14 + 6 + words + 10);
        }

        private float OvEndWidth(float k) { return 12 + 12 + 6 + OvTextW(EndWords, Fonts.SmallBold, k) + 10; }

        // 3.5.16 (D5): what a box takes for its name whole at `k` (canvas
        // units), laid out as PaintOvBox does: padding, its icon, the name,
        // its wait and its "1×" or repeat badge (each with its gap), padding,
        // and a little for the rounding to whole pixels.
        private float OvBoxNeed(MapNode n, float k)
        {
            bool main = n == null;
            bool missing = main ? MainMissing : n.Missing, watch = !main && n.Watch;
            bool once = main ? MainOnce : n.Loop.StartsWith("roda 1");
            string wait = main ? MainWait : n.Wait;
            float w = 10 + (main || watch ? 13 + 6 : 0) + OvTextW(main ? MainName : n.Name, Fonts.Control, k) + 10 + 4;
            if (!string.IsNullOrEmpty(wait)) w += 11 + 3 + OvBadgeTextW(wait, k) + 8 + 4;
            if (!watch && !missing) w += (once ? OvBadgeTextW("1×", k) + 10 : 18) + 4;
            return w;
        }

        // A badge's words with the room around them (canvas units).
        private float OvBadgeTextW(string text, float k) { return OvTextW(text, Fonts.SmallBold, k) + 3; }

        private float OvNeeds(OvBox b, float k)
        {
            float w = OvBoxNeed(b.Node, k);
            foreach (var kid in b.Kids) w = Math.Max(w, OvNeeds(kid, k));
            return w;
        }

        private void LayOverview()
        {
            LayTree();
            string key = OvKey();
            if (ReferenceEquals(_ovFor, Rows) && key == _ovKeyText) return;
            _ovFor = Rows;
            _ovKeyText = key;
            _ovWantK = -1;
            float kMin = OvKMin;
            _ovBox.Clear(); _ovAdd.Clear(); _ovEnd.Clear(); _ovLines.Clear(); _ovTag.Clear(); _ovTagText.Clear();
            _ovRow = new RectangleF[Rows.Count];
            _ovNext = new RectangleF[Rows.Count];
            _ovPill = new bool[Rows.Count];
            var root = OvBuild("", null, 0, new HashSet<string>(), kMin);
            _ovBoxW = Math.Min(OvBoxMaxW, Math.Max(OvBoxMinW, OvNeeds(root, kMin)));
            // One column of pills for every box: a line of boxes stays straight.
            // Nothing in it depends on what is chosen: a click never moves the drawing.
            float col = 0;
            for (int i = 0; i < Rows.Count; i++) if (_ovPill[i]) col = Math.Max(col, OvPillWidth(Rows[i], kMin));
            col = Math.Max(col, OvTagWidths(root, kMin));
            float own = _ovBoxW + (col > 0 ? OvSideGap + col : 0);
            OvMeasure(root, own);
            var levelH = new List<float>();
            var levelStop = new List<bool>();
            OvLevels(root, levelH, levelStop);
            var levelY = new List<float>();
            float y = OvMargin;
            for (int l = 0; l < levelH.Count; l++)
            {
                if (levelStop[l]) y += StopTagRoom;
                levelY.Add(y);
                y += levelH[l] + OvGapV;
            }
            float over = OvOverhang(root);
            OvPlace(root, OvMargin + over, own, levelY, kMin);
            float right = OvMargin + over + root.SubW;
            foreach (var r in _ovBox.Values) right = Math.Max(right, r.Right);
            foreach (var r in _ovAdd.Values) right = Math.Max(right, r.Right);
            foreach (var r in _ovEnd.Values) right = Math.Max(right, r.Right);
            foreach (var r in _ovRow) right = Math.Max(right, r.Right);
            foreach (var r in _ovNext) right = Math.Max(right, r.Right);
            _ovW = right + OvMargin;
            float bottom = OvMargin;
            foreach (var r in _ovBox.Values) bottom = Math.Max(bottom, r.Bottom);
            foreach (var r in _ovAdd.Values) bottom = Math.Max(bottom, r.Bottom);
            foreach (var r in _ovEnd.Values) bottom = Math.Max(bottom, r.Bottom);
            foreach (var r in _ovRow) bottom = Math.Max(bottom, r.Bottom);
            foreach (var r in _ovNext) bottom = Math.Max(bottom, r.Bottom);
            _ovH = bottom + OvMargin;
        }

        private OvBox OvBuild(string id, MapNode node, int level, HashSet<string> seen, float kMin)
        {
            var b = new OvBox { Id = id ?? "", Node = node, Level = level };
            b.Stopped = node == null ? MainRunStop : node.RunStop;
            b.GlobalsOn = node == null ? MainGlobalsOn : node.GlobalsOn;
            b.GlobalsOff = node == null ? MainGlobalsOff : node.GlobalsOff;
            b.HasTag = HasGlobalsTag(b.GlobalsOn, b.GlobalsOff) && !NoGlobalsTags;
            b.LineEnd = node == null ? MainNextStep > 0 : node.NextStep > 0;
            List<MapRow> rows;
            if (!_fans.TryGetValue(b.Id, out rows)) rows = new List<MapRow>();
            foreach (var r in rows)
            {
                int i = Rows.IndexOf(r);
                if (i < 0) continue;
                var n = r.Next;
                if (n != null && _nodes.Contains(n) && level + 1 < MaxLevels && seen.Add(n.Id ?? ""))
                {
                    b.KidRows.Add(i);
                    b.Kids.Add(OvBuild(n.Id ?? "", n, level + 1, seen, kMin));
                }
                else
                {
                    b.Pills.Add(i);
                    _ovPill[i] = true;
                    if (r.NextStep > 0 && b.NextRow < 0) b.NextRow = i;
                }
            }
            b.Empty = rows.Count == 0;
            if (b.NextRow >= 0 || b.LineEnd)
            {
                int n = b.NextRow >= 0 ? Rows[b.NextRow].NextStep : node == null ? MainNextStep : node.NextStep;
                b.SlotW = Math.Max(OvChipW, OvChipWidth(NextStepText(n), b.Empty ? WaitsWords : "", kMin));
            }
            else if (b.Empty) b.SlotW = OvEndWidth(kMin);
            return b;
        }

        internal const string EndWords = "fim das reações locais";
        internal const string WaitsWords = "sem reação local";

        // How far a chip under a box (wider than the box) reaches left of it.
        private float OvOverhang(OvBox b)
        {
            float over = b.Kids.Count == 0 && b.SlotW > _ovBoxW ? (b.SlotW - _ovBoxW) / 2f : 0;
            foreach (var k in b.Kids) over = Math.Max(over, OvOverhang(k));
            return over;
        }

        // The column a box's "também olha" asks (its words whole, as far as a pill may go).
        private float OvTagWidth(string text, float k) { return 2 + 11 + 4 + OvTextW(text, Fonts.Small, k) + 6; }

        private float OvTagWidths(OvBox b, float k)
        {
            float w = b.HasTag ? Math.Min(OvPillMaxW, OvTagWidth(GlobalsTagText(b.GlobalsOn, b.GlobalsOff, true), k)) : 0;
            foreach (var kid in b.Kids) w = Math.Max(w, OvTagWidths(kid, k));
            return w;
        }

        private void OvMeasure(OvBox b, float own)
        {
            float kids = 0;
            for (int i = 0; i < b.Kids.Count; i++) { OvMeasure(b.Kids[i], own); kids += b.Kids[i].SubW + (i > 0 ? OvGapH : 0); }
            if (b.SlotW > 0) kids += (b.Kids.Count > 0 ? OvGapH : 0) + b.SlotW;
            b.SubW = Math.Max(own, kids);
        }

        // The height each level needs: the box, or its pills beside it.
        private void OvLevels(OvBox b, List<float> levelH, List<bool> levelStop)
        {
            while (levelH.Count <= b.Level) { levelH.Add(OvBoxH); levelStop.Add(false); }
            int pills = b.Pills.Count + (b.HasTag ? 1 : 0);
            float stack = pills == 0 ? 0 : (OvBoxH - OvPillH) / 2f + pills * (OvPillH + OvPillGap) - OvPillGap;
            levelH[b.Level] = Math.Max(levelH[b.Level], Math.Max(OvBoxH, stack));
            if (b.Stopped) levelStop[b.Level] = true;
            foreach (var k in b.Kids) OvLevels(k, levelH, levelStop);
            // The chip or tag under it takes the next level's room.
            if (b.SlotW > 0)
            {
                while (levelH.Count <= b.Level + 1) { levelH.Add(OvBoxH); levelStop.Add(false); }
                levelH[b.Level + 1] = Math.Max(levelH[b.Level + 1], OvChipH);
            }
        }

        private void OvPlace(OvBox b, float left, float own, List<float> levelY, float kMin)
        {
            b.Left = left;
            b.X = left + (b.SubW - own) / 2f;
            b.Y = levelY[b.Level];
            var box = new RectangleF(b.X, b.Y, _ovBoxW, OvBoxH);
            _ovBox[b.Id] = box;
            // The pills beside it, then its tag.
            float px = box.Right + OvSideGap, py = box.Top + (OvBoxH - OvPillH) / 2f;
            foreach (int i in b.Pills)
            {
                _ovRow[i] = new RectangleF(px, py, OvPillWidth(Rows[i], kMin), OvPillH);
                py += OvPillH + OvPillGap;
            }
            if (b.HasTag)
            {
                // Its words whole when the column has them, else how many (as the detailed map does).
                float colW = own - _ovBoxW - OvSideGap;
                string text = GlobalsTagText(b.GlobalsOn, b.GlobalsOff, true);
                if (OvTagWidth(text, kMin) > colW) text = GlobalsTagText(b.GlobalsOn, b.GlobalsOff, false);
                _ovTag[b.Id] = new RectangleF(px, py, colW, OvPillH);
                _ovTagText[b.Id] = text;
            }
            // Where its side column ends (pills, "+ Reação", tag): the lines out
            // of it and their words go under that, never across it.
            float side = b.HasTag ? py + OvPillH : py > box.Top + (OvBoxH - OvPillH) / 2f ? py - OvPillGap : box.Bottom;
            float clear = Math.Max(box.Bottom, side);
            // The kids (and the chip or tag) side by side under it.
            float kids = 0;
            for (int i = 0; i < b.Kids.Count; i++) kids += b.Kids[i].SubW + (i > 0 ? OvGapH : 0);
            if (b.SlotW > 0) kids += (b.Kids.Count > 0 ? OvGapH : 0) + b.SlotW;
            float x = left + (b.SubW - kids) / 2f;
            var from = new PointF(box.Left + _ovBoxW / 2f, box.Bottom);
            for (int i = 0; i < b.Kids.Count; i++)
            {
                var k = b.Kids[i];
                OvPlace(k, x, own, levelY, kMin);
                var to = new PointF(k.X + _ovBoxW / 2f, k.Y);
                PointF[] line;
                float segTop;
                if (Math.Abs(from.X - to.X) < 0.5f) { line = new[] { from, to }; segTop = clear; }
                else
                {
                    float mid = clear + 12;
                    line = new[] { from, new PointF(from.X, mid), new PointF(to.X, mid), to };
                    segTop = mid;
                }
                int row = b.KidRows[i];
                _ovLines.Add(new KeyValuePair<int, PointF[]>(row, line));
                // Its words on the line into the box, as far as that box's room goes.
                float room = Math.Max(60, k.Left + k.SubW + OvGapH / 2f - (to.X + 8));
                float w = Math.Min(OvLabelWidth(Rows[row], kMin), room);
                float ly = (segTop + to.Y) / 2f - OvLabelH / 2f;
                if (k.Stopped) ly = Math.Min(ly, to.Y - StopTagRoom - OvLabelH - 2);
                _ovRow[row] = new RectangleF(to.X + 8, ly, w, OvLabelH);
                x += k.SubW + OvGapH;
            }
            if (b.SlotW > 0)
            {
                float sy = levelY.Count > b.Level + 1 ? levelY[b.Level + 1] : b.Y + OvBoxH + OvGapV;
                var slot = new RectangleF(b.Kids.Count == 0 ? box.Left + (_ovBoxW - b.SlotW) / 2f : x, sy, b.SlotW, OvChipH);
                var into = new PointF(slot.Left + slot.Width / 2f, slot.Top);
                var way = Math.Abs(from.X - into.X) < 0.5f ? new[] { from, into }
                        : new[] { from, new PointF(from.X, clear + 12), new PointF(into.X, clear + 12), into };
                if (b.NextRow >= 0) { _ovNext[b.NextRow] = slot; _ovLines.Add(new KeyValuePair<int, PointF[]>(-1, way)); }
                else if (b.LineEnd)
                {
                    _ovAdd[b.Id] = slot;
                    _ovLines.Add(new KeyValuePair<int, PointF[]>(-1, way));
                }
                else
                {
                    // 3.5.16: what is under a box comes out of it by a line, "fim" too.
                    _ovEnd[b.Id] = slot;
                    _ovLines.Add(new KeyValuePair<int, PointF[]>(OvEndLine, way));
                }
            }
        }

        // What each place with words wants at the zoom it is painted at
        // (canvas units), kept per zoom. Rows keep their left (beside their
        // box, or right of their line); chips stay centred in their slot.
        private float _ovWantK = -1;
        private float[] _ovRowWant = new float[0], _ovNextWant = new float[0];
        private readonly Dictionary<string, float> _ovAddWant = new Dictionary<string, float>();
        private float _ovEndWant;

        private void OvWantAt(float k)
        {
            if (Math.Abs(k - _ovWantK) < 0.0005f && _ovRowWant.Length == _ovRow.Length) return;
            _ovWantK = k;
            _ovRowWant = new float[_ovRow.Length];
            _ovNextWant = new float[_ovNext.Length];
            for (int i = 0; i < _ovRow.Length && i < Rows.Count; i++)
                if (!_ovRow[i].IsEmpty) _ovRowWant[i] = _ovPill[i] ? OvPillWidth(Rows[i], k) : OvLabelWidth(Rows[i], k);
            for (int i = 0; i < _ovNext.Length && i < Rows.Count; i++)
                if (!_ovNext[i].IsEmpty) _ovNextWant[i] = OvChipWidth(NextStepText(Rows[i].NextStep), "", k);
            _ovAddWant.Clear();
            foreach (var kv in _ovAdd)
            {
                var node = kv.Key.Length == 0 ? null : NodeById(kv.Key);
                _ovAddWant[kv.Key] = OvChipWidth(NextStepText(node == null ? MainNextStep : node.NextStep), OvWaits(kv.Key) ? WaitsWords : "", k);
            }
            _ovEndWant = OvEndWidth(k);
        }

        // A box with no reaction: its line's next step is where the flow waits.
        private bool OvWaits(string id) { List<MapRow> rows; return !_fans.TryGetValue(id ?? "", out rows) || rows.Count == 0; }

        private static RectangleF OvLeft(RectangleF slot, float want) { return new RectangleF(slot.X, slot.Y, Math.Min(slot.Width, Math.Max(1, want)), slot.Height); }
        private static RectangleF OvCentred(RectangleF slot, float want) { float w = Math.Min(slot.Width, Math.Max(1, want)); return new RectangleF(slot.X + (slot.Width - w) / 2f, slot.Y, w, slot.Height); }

        private RectangleF OvBoxRect(string id) { LayOverview(); RectangleF r; return _ovBox.TryGetValue(id ?? "", out r) ? r : RectangleF.Empty; }
        private RectangleF OvAddRect(string id)
        {
            LayOverview();
            RectangleF r;
            if (!_ovAdd.TryGetValue(id ?? "", out r)) return RectangleF.Empty;
            OvWantAt(OvKNow());
            float want = _ovAddWant.ContainsKey(id ?? "") ? _ovAddWant[id ?? ""] : r.Width;
            return OvCentred(r, want);
        }
        private RectangleF OvRowRect(int i)
        {
            LayOverview();
            if (i < 0 || i >= _ovRow.Length || _ovRow[i].IsEmpty) return RectangleF.Empty;
            OvWantAt(OvKNow());
            return OvLeft(_ovRow[i], _ovRowWant[i]);
        }
        private RectangleF OvNextRect(int i)
        {
            LayOverview();
            if (i < 0 || i >= _ovNext.Length || _ovNext[i].IsEmpty) return RectangleF.Empty;
            OvWantAt(OvKNow());
            return OvCentred(_ovNext[i], _ovNextWant[i]);
        }
        private RectangleF OvEndRect(string id)
        {
            LayOverview();
            RectangleF r;
            if (!_ovEnd.TryGetValue(id ?? "", out r)) return RectangleF.Empty;
            OvWantAt(OvKNow());
            return OvCentred(r, _ovEndWant);
        }

        // For the tests: the overview's places (design pixels) and what it says.
        internal RectangleF OverviewEndOnCanvas(string nodeId) { return OvEndRect(nodeId); }
        // For the tests (3.5.16): the boxes' width, what one needs at `zoom`
        // (null: the main), whether the last paint cut its name, the tip shown,
        // and the line into a box's "fim" chip (empty: none).
        internal float OverviewBoxWidth { get { LayOverview(); return _ovBoxW; } }
        internal float OverviewBoxNeed(string nodeId, double zoom) { LayOverview(); return OvBoxNeed(nodeId == null ? null : NodeById(nodeId), (float)(zoom * Dpi)); }
        internal bool OverviewNameCut(string hoverKey) { return _ovCut.ContainsKey(hoverKey ?? ""); }
        internal string OverviewTip { get { return _ovTipText; } }
        internal Point OverviewScreenOf(PointF p) { return Point.Round(ToScreen(p.X, p.Y)); }
        internal PointF[] OverviewEndLine(string nodeId)
        {
            LayOverview();
            RectangleF end;
            if (!_ovEnd.TryGetValue(nodeId ?? "", out end)) return new PointF[0];
            foreach (var kv in _ovLines)
                if (kv.Key == OvEndLine && Math.Abs(kv.Value[kv.Value.Length - 1].Y - end.Top) < 0.5f && Math.Abs(kv.Value[kv.Value.Length - 1].X - (end.Left + end.Width / 2f)) < 0.5f) return kv.Value;
            return new PointF[0];
        }
        // For the tests: what the words of row i take at `zoom` (canvas units), and its place there.
        internal float OverviewWordsWidth(int i, double zoom) { LayOverview(); float k = (float)(zoom * Dpi); return _ovPill.Length > i && _ovPill[i] ? OvPillWidth(Rows[i], k) : OvLabelWidth(Rows[i], k); }
        internal bool OverviewRowIsPill(int i) { LayOverview(); return i >= 0 && i < _ovPill.Length && _ovPill[i]; }
        internal Font OverviewFontAt(Font f, double zoom) { return OvFont(f, (float)(zoom * Dpi)); }

        private Font OvFont(Font f, float k)
        {
            return new Font(f.FontFamily, Math.Max(OvLeastPoints, f.SizeInPoints * k / (float)Dpi * Draw.TextScale), f.Style, GraphicsUnit.Point);
        }

        // ---- paint ----

        private void PaintOverview(Graphics g, Rectangle clip, float k)
        {
            LayOverview();
            // The lines first: under the boxes, the words and the pills.
            foreach (var kv in _ovLines)
            {
                var pts = new PointF[kv.Value.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToScreen(kv.Value[i].X, kv.Value[i].Y);
                bool on = kv.Key >= 0 && kv.Key < Rows.Count && _pathRows.Contains(Rows[kv.Key].Id);
                bool step = kv.Key == -1, end = kv.Key == OvEndLine;
                // 3.5.16: the line into "fim" in that chip's colour, as the step's is in its chip's.
                var color = on ? T.Accent : step ? Color.FromArgb(150, T.Accent) : end ? Color.FromArgb(150, T.Warning) : Theme.Blend(T.Border, T.Text, 0.3);
                using (var pen = new Pen(color, Math.Max(1f, (on ? 2.2f : 1.5f) * k)))
                {
                    if (step || end) pen.DashStyle = DashStyle.Dash;
                    pen.LineJoin = LineJoin.Round;
                    pen.CustomEndCap = new AdjustableArrowCap(4, 4);
                    g.DrawLines(pen, pts);
                }
            }
            PaintOvBox(g, "", null, k, clip);
            foreach (var n in _nodes) if (_ovBox.ContainsKey(n.Id ?? "")) PaintOvBox(g, n.Id ?? "", n, k, clip);
            for (int i = 0; i < Rows.Count; i++)
            {
                if (_ovRow[i].IsEmpty) continue;
                var r = ToScreen(OvRowRect(i));
                if (r.IntersectsWith(clip)) PaintOvRow(g, i, r, k);
            }
            foreach (var kv in _ovAdd)
            {
                var r = ToScreen(OvAddRect(kv.Key));
                if (!r.IntersectsWith(clip)) continue;
                string hot = kv.Key.Length == 0 ? "add" : "a:" + kv.Key;
                var node = kv.Key.Length == 0 ? null : NodeById(kv.Key);
                int n = node == null ? MainNextStep : node.NextStep;
                PaintOvChip(g, r, NextStepText(n), OvWaits(kv.Key) ? WaitsWords : "", _hover == hot, k);
            }
            for (int i = 0; i < _ovNext.Length; i++)
            {
                if (_ovNext[i].IsEmpty) continue;
                var r = ToScreen(OvNextRect(i));
                if (r.IntersectsWith(clip)) PaintOvChip(g, r, NextStepText(Rows[i].NextStep), "", _hover == "p:" + i, k);
            }
            foreach (var kv in _ovEnd)
            {
                var r = ToScreen(OvEndRect(kv.Key));
                if (r.IntersectsWith(clip)) PaintOvEnd(g, r, k);
            }
            foreach (var kv in _ovTag) PaintOvTag(g, kv.Key, ToScreen(kv.Value), k);
            OvTipUpdate();
        }

        // The key of the line into a "fim" chip (-1: into a step's chip).
        private const int OvEndLine = -2;

        // 3.5.16: a box's name cut at this zoom (longer than the widest box
        // holds), by the hover's key ("main", "n:<id>"): whole in a tip over it.
        private readonly Dictionary<string, string> _ovCut = new Dictionary<string, string>();
        private ToolTip _ovTip;
        private string _ovTipText = "";

        private void OvTipUpdate()
        {
            string text;
            if (!Overview || !_ovCut.TryGetValue(_hover ?? "", out text)) text = "";
            if (text == _ovTipText) return;
            _ovTipText = text;
            if (_ovTip == null) _ovTip = new ToolTip { InitialDelay = 400, AutoPopDelay = 15000 };
            _ovTip.SetToolTip(this, text);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _ovTip != null) { _ovTip.Dispose(); _ovTip = null; }
            base.Dispose(disposing);
        }

        private void PaintOvBox(Graphics g, string id, MapNode n, float k, Rectangle clip)
        {
            RectangleF canvas;
            if (!_ovBox.TryGetValue(id, out canvas)) return;
            var r = ToScreen(canvas);
            if (!r.IntersectsWith(clip)) return;
            bool main = n == null;
            string name = main ? MainName : n.Name;
            bool missing = main ? MainMissing : n.Missing, watch = !main && n.Watch;
            bool on = _pathNodes.Contains(id);
            bool hot = _hover == (main ? "main" : "n:" + n.Id);
            var rr = Rectangle.Round(r);
            int radius = Math.Max(2, (int)(9 * k));
            Draw.FillRounded(g, rr, radius, missing ? Theme.Blend(T.Surface, T.Accent, 0.12) : on ? Theme.Blend(T.Surface, T.Accent, 0.14) : hot ? T.SurfaceHover : T.Surface);
            using (var pen = new Pen(on ? T.Accent : missing || watch ? Color.FromArgb(200, T.Accent) : Theme.Blend(T.Border, T.Text, 0.22), Math.Max(1f, (on ? 2f : 1.2f) * k)))
            {
                if (missing || watch) pen.DashStyle = DashStyle.Dash;
                using (var path = Draw.Rounded(rr, radius)) g.DrawPath(pen, path);
            }
            float pad = 10 * k, x = r.Left + pad;
            if (main || watch)
            {
                float icon = 13 * k;
                Icons.Paint(g, main ? Icons.Play : Icons.Eye, Rectangle.Round(new RectangleF(x, r.Top + (r.Height - icon) / 2, icon, icon)), T.Accent);
                x += icon + 6 * k;
            }
            // Its badges at the end: "1×" or the repeat mark, and its wait.
            bool once = main ? MainOnce : n.Loop.StartsWith("roda 1");
            string wait = main ? MainWait : n.Wait;
            float right = r.Right - pad;
            using (var fs = OvFont(Fonts.SmallBold, k))
            {
                if (!string.IsNullOrEmpty(wait))
                {
                    float tw = OvBadgeTextW(wait, k) * k, icon = 11 * k, bw = icon + 3 * k + tw + 8 * k;
                    var badge = new RectangleF(right - bw, r.Top + (r.Height - 18 * k) / 2, bw, 18 * k);
                    if (badge.Left > x + 30 * k)
                    {
                        Draw.FillRounded(g, Rectangle.Round(badge), (int)(5 * k), T.Ghost);
                        Icons.Paint(g, Icons.Clock, Rectangle.Round(new RectangleF(badge.Left + 4 * k, badge.Top + (badge.Height - icon) / 2, icon, icon)), T.Accent);
                        Draw.Text(g, wait, fs, T.TextSecondary, Rectangle.Round(new RectangleF(badge.Left + 4 * k + icon + 3 * k, badge.Top, tw + 2, badge.Height)), ContentAlignment.MiddleLeft);
                        right = badge.Left - 4 * k;
                        _waitDrawn[name ?? ""] = wait;
                    }
                }
                if (!watch && !missing)
                {
                    string mark = once ? "1×" : "";
                    float bw = once ? OvBadgeTextW(mark, k) * k + 10 * k : 18 * k;
                    var badge = new RectangleF(right - bw, r.Top + (r.Height - 18 * k) / 2, bw, 18 * k);
                    if (badge.Left > x + 30 * k)
                    {
                        Draw.FillRounded(g, Rectangle.Round(badge), (int)(5 * k), T.Ghost);
                        if (once) Draw.Text(g, mark, fs, T.TextSecondary, Rectangle.Round(badge), ContentAlignment.MiddleCenter);
                        else Icons.Paint(g, Icons.Repeat, Rectangle.Round(RectangleF.Inflate(badge, -3 * k, -3 * k)), T.TextSecondary);
                        right = badge.Left - 4 * k;
                    }
                }
            }
            using (var fb = OvFont(Fonts.Control, k))
            {
                var room = Rectangle.Round(new RectangleF(x, r.Top, Math.Max(1, right - x), r.Height));
                Draw.Text(g, name, fb, missing ? T.Warning : T.Text, room, ContentAlignment.MiddleLeft);
                string key = main ? "main" : "n:" + n.Id;
                if (!string.IsNullOrEmpty(name) && Draw.MeasureText(name, fb, 0f).Width > room.Width + 1) _ovCut[key] = name;
                else _ovCut.Remove(key);
            }
            if (main ? MainRunStop : n.RunStop) PaintStopped(g, r, k, id);
        }

        private void PaintOvRow(Graphics g, int i, RectangleF r, float k)
        {
            var row = Rows[i];
            bool pill = _ovPill[i];
            bool on = _pathRows.Contains(row.Id), hot = _hover == "r:" + i;
            var rr = Rectangle.Round(r);
            int radius = (int)(r.Height / 2);
            var back = on ? Theme.Blend(T.Input, T.Accent, 0.24) : hot ? T.SurfaceHover : T.Input;
            Draw.FillRounded(g, rr, radius, back);
            var edge = on ? T.Accent : row.Global ? Color.FromArgb(170, T.Accent) : row.RunNext ? T.Warning : T.Border;
            using (var pen = new Pen(edge, Math.Max(1f, (on ? 1.8f : 1f) * k)))
            {
                if (row.Off) pen.DashStyle = DashStyle.Dash;
                using (var path = Draw.Rounded(rr, radius)) g.DrawPath(pen, path);
            }
            float x = r.Left + 8 * k, cy = r.Top + r.Height / 2;
            if (!pill && (row.Thumb != null || row.Frame != null))
            {
                // Show the actual cue. Placing a 30px cut in a miniaturized
                // 1366px window made it a single dot. Completo keeps its location.
                float fh = Math.Max(8f, r.Height - 8 * k), fw = Math.Min(30 * k, fh * Math.Max(0.6f, row.Aspect));
                var frame = new RectangleF(x, cy - fh / 2, fw, fh);
                if (row.Thumb == null) PaintFrame(g, row, frame, k);
                else
                {
                    var bounds = Rectangle.Round(frame);
                    var fit = ReferencePicture.Fit(row.Thumb.Size, bounds);
                    var state = g.Save();
                    using (var clip = Draw.Rounded(bounds, Math.Max(1, (int)(3 * k))))
                    {
                        g.SetClip(clip, CombineMode.Intersect);
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(row.Thumb, fit);
                    }
                    g.Restore(state);
                }
                x = frame.Right + 6 * k;
            }
            else if (pill)
            {
                float icon = 13 * k;
                string glyph = row.Global ? Icons.Flow : row.Stops ? Icons.Stop : row.Then.StartsWith("volta") ? Icons.Left : row.Then.StartsWith("recome") ? Icons.Undo : Icons.Repeat;
                var color = row.Stops ? T.Danger : row.Global ? T.Accent : T.Muted;
                Icons.Paint(g, glyph, Rectangle.Round(new RectangleF(x, cy - icon / 2, icon, icon)), color);
                x += icon + 6 * k;
            }
            float end = r.Right - 8 * k;
            if (row.Mark != RowMark.None)
            {
                float m = 12 * k;
                Marks.Paint(g, T, row.Mark, Rectangle.Round(new RectangleF(end - m, cy - m / 2, m, m)));
                end -= m + 4 * k;
            }
            var color2 = row.Off ? T.Muted : row.Missing.Length > 0 ? T.Warning : on ? T.Text : T.TextSecondary;
            using (var fb = OvFont(Fonts.SmallBold, k))
                Draw.Text(g, PillWords(row), fb, color2, Rectangle.Round(new RectangleF(x, r.Top, Math.Max(1, end - x), r.Height)), ContentAlignment.MiddleLeft);
            PaintRunMarks(g, row, r, k);
        }

        // 3.5.9 in the overview: which of the whole flow's it looks for, under its pills.
        private void PaintOvTag(Graphics g, string id, RectangleF r, float k)
        {
            string text;
            if (!_ovTagText.TryGetValue(id, out text)) return;
            List<string> on = id.Length == 0 ? MainGlobalsOn : null;
            if (id.Length > 0) { var n = NodeById(id); on = n == null ? null : n.GlobalsOn; }
            float icon = 11 * k, cy = r.Top + r.Height / 2;
            Icons.Paint(g, Icons.Flow, Rectangle.Round(new RectangleF(r.Left + 2 * k, cy - icon / 2, icon, icon)), T.Accent);
            using (var f = OvFont(Fonts.Small, k))
            {
                int left = (int)Math.Round(r.Left + 2 * k + icon + 4 * k);
                int tw = Math.Max(0, (int)Math.Floor(r.Right) - left);
                int th = (int)Math.Ceiling(Math.Max(r.Height, f.GetHeight(g))), ty = (int)Math.Round(cy - th / 2f);
                if (tw > 0)
                {
                    Draw.Text(g, text, f, on == null || on.Count == 0 ? T.Warning : T.Muted, new Rectangle(left, ty, tw, th), ContentAlignment.MiddleLeft);
                    _globalsWords[id] = new RectangleF(left, ty, Math.Min(tw, (int)Math.Ceiling(g.MeasureString(text, f).Width + 4 * k)), th);
                }
                _globalsRects[id] = RectangleF.FromLTRB(r.Left + 2 * k, r.Top, r.Right, r.Bottom);
            }
            _globalsDrawn[id] = text;
        }

        private void PaintOvChip(Graphics g, RectangleF r, string text, string note, bool hot, float k)
        {
            var rr = Rectangle.Round(r);
            int radius = Math.Max(2, (int)(9 * k));
            Draw.FillRounded(g, rr, radius, hot ? T.SurfaceHover : Theme.Blend(T.Surface, T.Accent, 0.1));
            using (var pen = new Pen(T.Accent, Math.Max(1f, 1.4f * k)) { DashStyle = DashStyle.Dash })
            using (var path = Draw.Rounded(rr, radius)) g.DrawPath(pen, path);
            float icon = 14 * k, x = r.Left + 10 * k;
            Icons.Paint(g, Icons.Plus, Rectangle.Round(new RectangleF(x, r.Top + (r.Height - icon) / 2, icon, icon)), T.Accent);
            x += icon + 6 * k;
            using (var fb = OvFont(Fonts.SmallBold, k))
            using (var fs = OvFont(Fonts.Small, k))
            {
                if (string.IsNullOrEmpty(note))
                    Draw.Text(g, text, fb, T.Accent, Rectangle.Round(new RectangleF(x, r.Top, r.Right - x - 6 * k, r.Height)), ContentAlignment.MiddleLeft);
                else
                {
                    Draw.Text(g, text, fb, T.Accent, Rectangle.Round(new RectangleF(x, r.Top + 2 * k, r.Right - x - 6 * k, r.Height / 2)), ContentAlignment.MiddleLeft);
                    Draw.Text(g, note, fs, T.Warning, Rectangle.Round(new RectangleF(x, r.Top + r.Height / 2 - 1 * k, r.Right - x - 6 * k, r.Height / 2)), ContentAlignment.MiddleLeft);
                }
            }
        }

        private void PaintOvEnd(Graphics g, RectangleF r, float k)
        {
            var rr = Rectangle.Round(r);
            int radius = (int)(r.Height / 2);
            Draw.FillRounded(g, rr, radius, Theme.Blend(T.Background, T.Warning, 0.08));
            using (var pen = new Pen(Color.FromArgb(170, T.Warning), Math.Max(1f, 1.2f * k)) { DashStyle = DashStyle.Dash })
            using (var path = Draw.Rounded(rr, radius)) g.DrawPath(pen, path);
            float icon = 12 * k, x = r.Left + 12 * k;
            Icons.Paint(g, Icons.Warning, Rectangle.Round(new RectangleF(x, r.Top + (r.Height - icon) / 2, icon, icon)), T.Warning);
            x += icon + 6 * k;
            using (var fb = OvFont(Fonts.SmallBold, k))
                Draw.Text(g, EndWords, fb, T.Warning, Rectangle.Round(new RectangleF(x, r.Top, r.Right - x - 8 * k, r.Height)), ContentAlignment.MiddleLeft);
        }
    }
}
