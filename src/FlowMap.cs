using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // One reaction as the map shows it.
    internal sealed class MapRow
    {
        public string Id = "";
        public int Number;
        public string Name = "";
        public Bitmap Thumb;            // its picture, the cut (not owned)
        // 3.3.1: the whole screen it was cut from (the recording's small photo,
        // not owned; null: the cut alone, at its place), where the cut is on
        // it (fractions of the screen), the screen's shape, and whence it came.
        public Bitmap Frame;
        public RectangleF Cut = new RectangleF(0, 0, 1, 1);
        public float Aspect = 16f / 9f;
        public string From = "";        // "foto de 1:14", "capturada no jogo"
        public string Act = "";         // "1 clique", "rodar Luta do boss", "nada"
        public string Then = "";        // "continua o Enel-Portal", "volta ao Enel-Portal ↩", "para o fluxo" (3.5.1: the card's words)
        public bool Stops;
        public RowMark Mark;            // Ok: conferida · Warn: viu errado (as in the rehearsal)
        public bool Off;                // switched off: drawn dim
        public string Missing = "";     // what it still lacks ("" when nothing)
        // 3.5: the tree. The macro it lives under ("" the main one), whether it
        // is looked for in the whole flow (drawn first in the main one's fan),
        // and the macro it passes to, drawn in front of it with its own
        // reactions (null: it does not pass on).
        public string Node = "";
        public bool Global;
        public MapNode Next;
        // 3.5.8: the last run (until its result on the page is closed): this
        // step acted, how many times this one acted, the step it waited for.
        public bool RunDone;
        public int RunCount;
        public bool RunNext;
        // 3.5.5: its number in the line of steps (0: not a step), and the one
        // the next step gets when "+ Próximo passo" is drawn in front of it (0: not).
        public int Step;
        public int NextStep;
        // 3.6: the standing map's words (FlowWords): what it does and where it
        // goes, the same in one word, their sign, and all of it for a screen
        // reader. What it warns of ("" nothing); where it clicks (fractions of
        // the screen); the place it goes back to (null: none); whether the flow
        // stays where it is after it; whether the flow never gets to it.
        public string Line = "", Brief = "", Glyph = Icons.Repeat, Speech = "", Alert = "";
        public List<PointF> Clicks = new List<PointF>();
        public string BackTo;
        public bool Stays, Unreached;
        // Where the map put it (design pixels), as last laid out.
        internal float Top;
        internal int Depth;
    }

    // 3.5: a macro a reaction passes to, drawn as the main one is.
    internal sealed class MapNode
    {
        public string Id = "";
        public string Name = "";
        public string Sub = "";          // "macro · 12 passos", "falta escolher o macro"
        public string Loop = "";         // "repete até sair daqui", "espera, nada roda"
        public string Wait = "";         // 3.5.3: its "espera ao chegar" ("5 s"; "" none)
        public bool Missing;             // no macro chosen (or gone): drawn as a place to choose it
        public bool Watch;               // "Só olhar": drawn dashed
        public string AddText = "Nova reação";
        public bool AddEnabled = true;
        // 3.5.5: its "new" row is where the line ends (the number the next step gets; 0: not).
        public int NextStep;
        public string AddNote = "";   // under its words ("grave uma rodada primeiro")
        public bool RunStop;             // 3.5.8: the last run stopped here
        // 3.5.9: the reactions of the whole flow it also looks for, and the ones it leaves out.
        public List<string> GlobalsOn = new List<string>(), GlobalsOff = new List<string>();
        // 3.6: the standing map's: its number ("2A"; "" a wait), what runs
        // there in a line, what a wait says, all of it for a screen reader;
        // whether it is on a recovery's way (nothing new leaves it), and
        // whether the flow never gets here.
        public string Number = "", Line = "", Words = "Espera uma tela", Speech = "";
        public bool Rescue, Blocked;
        // Where the map put it and its "new" row (design pixels), as last laid out.
        internal float Top, AddTop;
        internal int Depth;
    }

    // 3.3: the flow as a map: the main macro in the middle, on the left, and
    // the reactions fanning out of it in their order (the top one wins), each
    // with what it does and what comes after. 3.5: a reaction that passes to
    // another macro has that macro in front of it, drawn as the main one, with
    // its own reactions fanning out further right: the canvas is a band of
    // 800 design pixels per level (3.5.10: 860, before compacting its bands;
    // 3.5.1: 760, before what comes after said
    // the macro's name). The view fits it, centred, and the wheel
    // zooms where the mouse is (20% to 200%), a drag moves it, Ajustar
    // centres it again. The page never scrolls: the map takes the room there
    // is. By keyboard: ↑ and ↓ walk the macros, the reactions (chosen as soon
    // as the keyboard is on one, as in the list of before) and the "new" rows,
    // in the order drawn; Home and End go to the ends; Enter or Space act
    // there; + and − zoom, 0 is Ajustar. 3.3.1: a squared grid under it all,
    // as a board's, that goes with the zoom and the drag (how near it is, and
    // where); the cards all of one size, apart, each with the whole screen and
    // its cut marked.
    internal sealed partial class FlowMap : ThemedControl, IPlate
    {
        public const int CanvasW = 800;    // one level's band, leaving room for both action and destination
        private const int Top0 = 14, NodeW = 184, NodeH = 64, NodeX = 14, BranchX = 240, CardW = 232;
        // 3.5.9: the room of a box's lines of text (design pixels).
        internal const int BoxTextRoom = NodeW - 24;
        // The grid: a square of GridStep design pixels, a stronger line every GridMajor.
        internal const int GridStep = 20, GridMajor = 5;
        // 3.5: down to 20% by hand (it was 60%), a flow of many levels seen whole.
        private const double MinZoom = 0.2, MaxZoom = 2.0;
        private double LeastZoom { get { return Overview ? OvMinZoom : MinZoom; } }
        private const int MaxLevels = 64;  // a guard only: the file allows 20

        public string MainName = "";
        public string MainSub = "";      // "primeiro macro · 18 passos"
        public bool MainOnce;            // 3.5.8: the main runs once (the heading says so)
        public string MainLoop = "";     // "repete até parar"
        public string MainWait = "";     // 3.5.3: the main's "espera ao chegar" ("5 s"; "" none)
        public bool MainMissing;         // none chosen (or gone): drawn as a place to choose it
        public List<MapRow> Rows = new List<MapRow>();   // every reaction, in the order drawn
        public string Selected;
        public string SelectedNode;      // 3.5: the macro whose card is open (null: none)
        public bool MainSelected;        // 3.5.2: the main's card is open
        public bool Dense;
        public string AddText = "";      // "Nova reação da gravação"
        public string AddNote = "";      // "gravação de 4:00 · 25/09 06:10"
        public bool AddEnabled = true;
        public int MainNextStep;         // 3.5.5: the main's "new" row is where the line ends
        public bool MainRunStop;         // 3.5.8: the last run stopped in the main
        // 3.5.9: as a box's GlobalsOn/GlobalsOff, for the main.
        public List<string> MainGlobalsOn = new List<string>(), MainGlobalsOff = new List<string>();
        // 3.5.8: what the page puts over the heading after "O fluxo" (the
        // recording): its width; the heading's sentence shows only past it, whole.
        public int HeadReserve;
        // 3.5.15: the page puts its own chips at the heading's start (no "O
        // fluxo" then) and a button at its end: the zoom moves left of it.
        public bool HeadTitle = true;
        public int HeadRight;
        // 3.5.15: a narrow map keeps a compact zoom ("Ajustar" as its icon).
        public bool ZoomCompact;
        internal int ZoomWidth { get { return ZoomCompact ? Px(128) : Px(186); } }

        // How much of the map's foot a card covers (the card of a reaction
        // opened over the map): the chosen reaction is drawn above it.
        public int CoveredBelow;

        public event Action<string> RowClicked;      // a click: chosen, and its card opened
        public event Action<string> RowSelected;     // the keyboard on it: chosen
        public event Action<string> BoxSelected;     // navigation, without activating the box
        public event Action MainClicked;
        public event Action AddClicked;
        public event Action<string> NodeClicked;     // 3.5: a macro a reaction passes to
        public event Action<string> NodeAddClicked;  // 3.5: that macro's "new" row
        public event Action<string> NextStepClicked; // 3.5.5: "+ Próximo passo" in front of that reaction

        // The person's view (zoom and where); null: the automatic one.
        private bool _own;
        private double _z = 1, _ox, _oy;
        private bool _pressed, _dragging;
        private Point _down;
        private double _dox, _doy;
        // What the mouse is over: "main", "add", "r:<row>", "n:<node>",
        // "a:<node>" (its new row); "" nothing.
        private string _hover = "";
        private int _wheelRest;
        // The keyboard: "" on the chosen reaction (or, none chosen, the macro
        // whose card is open), else "main", "add", "n:<node>" or "a:<node>".
        private string _keyAt = "";

        public FlowMap()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Mapa do fluxo";
            AccessibleDescription = "Use as setas para percorrer, Enter para abrir ou Ctrl+L para listar todas as etapas.";
        }

        // Reuse the same path in both renderers. The selected item retains
        // its own ring, separate from the line going through its ancestors.
        private readonly HashSet<string> _pathRows = new HashSet<string>();
        private readonly HashSet<string> _pathNodes = new HashSet<string>();

        private void TraceSelection()
        {
            _pathRows.Clear();
            _pathNodes.Clear();
            if (MainSelected) { _pathNodes.Add(""); return; }
            var row = Selected == null ? null : Rows.Find(r => r.Id == Selected);
            if (row != null && row.Next != null) _pathNodes.Add(row.Next.Id);
            if (row == null && !string.IsNullOrEmpty(SelectedNode))
            {
                _pathNodes.Add(SelectedNode);
                row = Rows.Find(r => r.Next != null && r.Next.Id == SelectedNode);
            }
            while (row != null && _pathRows.Add(row.Id))
            {
                string origin = row.Node ?? "";
                _pathNodes.Add(origin);
                if (origin.Length == 0) break;
                row = Rows.Find(r => r.Next != null && r.Next.Id == origin);
            }
        }

        internal static string RowLabel(MapRow row)
        {
            string state = row.Off ? "desligada" : !string.IsNullOrEmpty(row.Missing) ? row.Missing : row.Global ? "geral" : "";
            return (row.Step > 0 ? "Etapa " + row.Step : "Reação") + " · " + row.Name
                + (state.Length == 0 ? "" : " · " + state);
        }

        internal void AnnounceSelection(bool syncCursor)
        {
            if (syncCursor) _keyAt = "";
            string item = KeyNow;
            string label = "Início · " + MainName;
            int index;
            if (Overview) label = StandSpeech(item);
            else if (item == "add") label = AddText;
            else if (item.StartsWith("r:") && int.TryParse(item.Substring(2), out index) && index >= 0 && index < Rows.Count)
            {
                var row = Rows[index];
                label = RowLabel(row) + " · " + row.Act + " · " + row.Then;
            }
            else if (item.StartsWith("p:") && int.TryParse(item.Substring(2), out index) && index >= 0 && index < Rows.Count)
                label = NextStepText(Rows[index].NextStep);
            else if (item.StartsWith("a:") || item.StartsWith("n:"))
            {
                var n = NodeById(item.Substring(2));
                if (n != null) label = item.StartsWith("a:") ? n.AddText + " · " + n.Name : n.Name + " · " + n.Sub + " · " + n.Loop;
            }
            string name = "Mapa do fluxo · " + label;
            if (AccessibleName == name) return;
            AccessibleName = name;
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            AnnounceSelection(false);
        }

        private int Px(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private double Dpi { get { return DeviceDpi / 96.0; } }
        // A card and the room between two (52 and 16; 44 and 10 with many).
        internal int RowH { get { return Dense ? 52 : 64; } }
        internal int PillH { get { return Dense ? 44 : 52; } }
        // Creation is secondary to the real reactions: a shorter, independently
        // measured row prevents one empty placeholder per branch accumulating
        // a full reaction's height down a long line of steps.
        internal int AddRowH { get { return Dense ? 44 : 48; } }
        internal int AddPillH { get { return Dense ? 36 : 40; } }
        // 3.6: the standing map has no heading: its buttons are at its foot.
        private int HeadH { get { return Overview ? 0 : Px(30); } }
        private int FootH { get { return Overview ? Px(FootRoom) : 0; } }

        // ---- the tree, laid out (design pixels) ----

        private Dictionary<string, List<MapRow>> _fans = new Dictionary<string, List<MapRow>>();
        private readonly List<MapNode> _nodes = new List<MapNode>();
        private float _mainTop, _mainAddTop, _fanH;
        private int _levels = 1;
        // The layout is kept while what it comes from is the same: the list,
        // each row, the macro it lives under and the one it passes to, and
        // Dense (compared by reference: nothing is guessed).
        private List<MapRow> _laidList;
        private MapRow[] _laidRows = new MapRow[0];
        private string[] _laidNode = new string[0];
        private MapNode[] _laidNext = new MapNode[0];
        private string[] _laidNextId = new string[0];
        private bool _laidDense;

        private bool LaidOut()
        {
            if (!ReferenceEquals(_laidList, Rows) || _laidDense != Dense || _laidRows.Length != Rows.Count) return false;
            for (int i = 0; i < Rows.Count; i++)
            {
                var r = Rows[i];
                if (!ReferenceEquals(r, _laidRows[i]) || !ReferenceEquals(r.Node, _laidNode[i]) || !ReferenceEquals(r.Next, _laidNext[i])) return false;
                if (r.Next != null && !ReferenceEquals(r.Next.Id, _laidNextId[i])) return false;
            }
            return true;
        }

        // Each row takes a row's height, or the height of the macro it passes
        // to with that macro's own reactions; a macro sits in the middle of its
        // fan, as the main one does, and a row in the middle of its height.
        // With no branch every place is the 3.3's.
        private void LayTree()
        {
            if (LaidOut()) return;
            _fans = new Dictionary<string, List<MapRow>>();
            foreach (var r in Rows)
            {
                string key = r.Node ?? "";
                List<MapRow> list;
                if (!_fans.TryGetValue(key, out list)) _fans[key] = list = new List<MapRow>();
                list.Add(r);
            }
            _nodes.Clear();
            _levels = 1;
            _fanH = LayoutFan("", 0, Top0, out _mainAddTop, new HashSet<string>());
            // 3.5.9: the main's tag under it, as a box's (and its "parou aqui" over it).
            float mainAbove = MainRunStop ? StopTagRoom : 0;
            float mainTall = mainAbove + NodeH + (HasGlobalsTag(MainGlobalsOn, MainGlobalsOff) ? GlobalsTagRoom : 0);
            if (_fanH < mainTall) _fanH = mainTall;
            _mainTop = Top0 + Math.Max(0, (_fanH - mainTall) / 2f) + mainAbove;
            _laidList = Rows;
            _laidDense = Dense;
            _laidRows = Rows.ToArray();
            _laidNode = new string[Rows.Count];
            _laidNext = new MapNode[Rows.Count];
            _laidNextId = new string[Rows.Count];
            for (int i = 0; i < Rows.Count; i++)
            {
                _laidNode[i] = Rows[i].Node;
                _laidNext[i] = Rows[i].Next;
                _laidNextId[i] = Rows[i].Next != null ? Rows[i].Next.Id : null;
            }
        }

        private float LayoutFan(string nodeId, int depth, float top, out float addTop, HashSet<string> seen)
        {
            if (depth + 1 > _levels) _levels = depth + 1;
            List<MapRow> rows;
            if (!_fans.TryGetValue(nodeId, out rows)) rows = new List<MapRow>();
            float y = top;
            foreach (var r in rows)
            {
                float band = RowH;
                var n = r.Next;
                if (n != null && depth + 1 < MaxLevels && seen.Add(n.Id ?? ""))
                {
                    float childAdd;
                    float fan = LayoutFan(n.Id ?? "", depth + 1, y, out childAdd, seen);
                    // A macro with no reaction yet is taller than its one row
                    // when the rows are dense: that row goes in its middle.
                    // 3.5.9: with its tag of the whole flow's reactions, room for it under the box;
                    // stopped there, room over it for its "parou aqui" (the box above has its tag).
                    float above = n.RunStop ? StopTagRoom : 0;
                    float tall = above + NodeH + (HasGlobalsTag(n.GlobalsOn, n.GlobalsOff) ? GlobalsTagRoom : 0);
                    band = Math.Max(RowH, Math.Max(fan, tall));
                    n.Depth = depth + 1;
                    n.AddTop = childAdd + (band - fan) / 2f;
                    n.Top = y + (band - tall) / 2f + above;
                    _nodes.Add(n);
                }
                r.Depth = depth;
                r.Top = y + (band - RowH) / 2f + (RowH - PillH) / 2f;
                if (r.NextStep > 0 && depth + 2 > _levels) _levels = depth + 2;   // 3.5.5
                y += band;
            }
            addTop = y + (AddRowH - AddPillH) / 2f;
            y += AddRowH;
            return y - top;
        }

        public int CanvasH { get { LayTree(); return Overview ? (int)Math.Ceiling(PlanNow.H) : (int)Math.Ceiling(Top0 * 2 + _fanH); } }
        // A full band is necessary for a fan's action/destination legends;
        // an empty last macro needs only its box and creation row. Do not
        // reserve an invisible final half-column just to fit the viewport.
        public int CanvasWidth
        {
            get
            {
                LayTree();
                if (Overview) return (int)Math.Ceiling(PlanNow.W);
                bool lastHasRows = Rows.Exists(r => r.Depth == _levels - 1);
                int tail = lastHasRows ? CanvasW : BranchX + CardW + Top0;
                return (_levels - 1) * CanvasW + tail;
            }
        }

        // The view that fits the canvas, never bigger than 100%, centred.
        private void AutoView(out double z, out double ox, out double oy)
        {
            double aw = ClientSize.Width, ah = ClientSize.Height - HeadH;
            int cw = CanvasWidth, ch = CanvasH;
            z = Math.Min(1.0, Math.Min((aw - Px(8)) / (cw * Dpi), (ah - Px(8)) / (ch * Dpi)));
            z = Math.Max(0.2, z);
            // Fitted: centred. Too big even at the floor: from its start (the
            // main macro on the left, the globals on top); the rest by dragging.
            double w = cw * Dpi * z, h = ch * Dpi * z;
            ox = w <= aw ? (aw - w) / 2 : Px(4);
            oy = HeadH + (h <= ah ? (ah - h) / 2 : Px(4));
        }

        private void View(out double z, out double ox, out double oy)
        {
            if (Overview)
            {
                bool far;
                StandView(out z, out ox, out oy, out far);
                return;
            }
            if (_own) { z = _z; ox = _ox; oy = _oy; }
            else AutoView(out z, out ox, out oy);
            if (CoveredBelow <= 0) return;
            // The chosen macro, or the chosen reaction, above the card.
            RectangleF item;
            var node = string.IsNullOrEmpty(SelectedNode) ? null : NodeById(SelectedNode);
            if (node != null) item = NodeRectOf(node);
            else
            {
                int i = Rows.FindIndex(r => r.Id == Selected);
                if (i < 0) return;
                item = BranchRect(i);
            }
            double top = oy + item.Top * z * Dpi, bottom = oy + item.Bottom * z * Dpi;
            double bandTop = HeadH + Px(6), bandBottom = ClientSize.Height - CoveredBelow - Px(6);
            if (bottom > bandBottom) oy -= bottom - bandBottom;
            else if (top < bandTop) oy += bandTop - top;
        }

        public int ZoomPercent
        {
            get
            {
                if (Overview) return (int)Math.Round(RealZoom * 100);
                double z, ox, oy;
                View(out z, out ox, out oy);
                return (int)Math.Round(z * 100);
            }
        }
        public bool OwnView { get { return _own; } }

        // A layout changes the available room, not the person's view of the
        // flow. Keep the actual displayed zoom and the world point at the
        // centre of the map's body (the fixed heading is not part of it).
        // In particular, copying _z/_ox/_oy alone would lose an automatic
        // view: those fields are not what AutoView is displaying.
        public sealed class Viewport
        {
            internal readonly double Zoom, CenterX, CenterY;
            // 3.6: which drawing the point is on (the standing map's).
            internal bool Far, Narrow, Automatic;
            internal Viewport(double zoom, double centerX, double centerY)
            { Zoom = zoom; CenterX = centerX; CenterY = centerY; }
        }

        public Viewport CaptureViewport()
        {
            double z, ox, oy;
            View(out z, out ox, out oy);
            double cx = ClientSize.Width / 2.0;
            double cy = HeadH + Math.Max(0, ClientSize.Height - HeadH) / 2.0;
            var view = new Viewport(z, (cx - ox) / (z * Dpi), (cy - oy) / (z * Dpi));
            if (Overview) { view.Far = SeenFromFar; view.Narrow = NarrowNow; view.Automatic = !_own; }
            return view;
        }

        // Call after applying the new bounds. A restored view becomes the
        // person's view, so subsequent painting cannot silently fit it again;
        // Ajustar remains the explicit way back to the automatic view.
        public void RestoreViewport(Viewport viewport)
        {
            if (viewport == null) throw new ArgumentNullException("viewport");
            // 3.6: one column where there were two, or the other way: that
            // point is nowhere in this drawing.
            if (Overview && viewport.Narrow != NarrowNow) { Fit(); return; }
            _far = viewport.Far;
            _z = viewport.Zoom;
            _ox = ClientSize.Width / 2.0 - viewport.CenterX * _z * Dpi;
            _oy = HeadH + Math.Max(0, ClientSize.Height - HeadH) / 2.0 - viewport.CenterY * _z * Dpi;
            _own = true;
            Invalidate();
        }

        // Ajustar: back to the automatic view (a flow opened, or the button).
        public void Fit() { _own = false; Invalidate(); }

        internal void RevealNode(string nodeId)
        {
            LayTree();
            if (string.IsNullOrEmpty(nodeId) || NodeById(nodeId) == null) return;
            RevealWithSource("n:" + nodeId);
            Invalidate();
        }

        // 3.6: what is chosen, brought into view (nothing moves if it shows).
        internal void RevealChosen()
        {
            int i = Selected == null ? -1 : Rows.FindIndex(r => r.Id == Selected);
            string item = i >= 0 ? "r:" + i : !string.IsNullOrEmpty(SelectedNode) ? "n:" + SelectedNode : MainSelected ? "main" : "";
            if (item.Length == 0) return;
            Reveal(RectOf(item));
            Invalidate();
        }

        // 3.6: where the preview is, with the screens it looks for there: what
        // of them is out of the map comes in, the place itself last (it wins).
        internal void RevealWalk()
        {
            if (Walk == null) return;
            _keyAt = "";
            if (Walk.At != null)
            {
                var place = RectOf(Walk.At.Length == 0 ? "main" : "n:" + Walk.At);
                var all = place;
                for (int i = 0; i < Rows.Count; i++)
                    if (!Rows[i].Global && (Rows[i].Node ?? "") == Walk.At) all = RectangleF.Union(all, RectOf("r:" + i));
                Reveal(all);
                Reveal(place);
            }
            AnnounceSelection(false);
            Invalidate();
        }

        // 3.5.8: the view on a box ("" the main) at `zoom`: a third from the
        // left (its fan shows after it), in the middle of the height.
        public void FocusOn(string nodeId, double zoom)
        {
            LayTree();
            var n = string.IsNullOrEmpty(nodeId) ? null : NodeById(nodeId);
            if (!string.IsNullOrEmpty(nodeId) && n == null) return;
            if (Overview) { StandFocus("b:" + (nodeId ?? ""), zoom); return; }
            var box = n == null ? NodeRect : NodeRectOf(n);
            double z = Math.Max(LeastZoom, Math.Min(MaxZoom, zoom));
            double cx = box.Left + box.Width / 2.0, cy = box.Top + box.Height / 2.0;
            _z = z;
            _ox = ClientSize.Width * 0.3 - cx * z * Dpi;
            _oy = HeadH + (ClientSize.Height - HeadH) / 2.0 - cy * z * Dpi;
            _own = true;
            Invalidate();
        }

        // A refusal names a reaction, not the macro it lives under. Reveal
        // that card explicitly even when the person has panned far away.
        // This changes only the view: selecting/editing remains the page's job.
        public void FocusOnReaction(string reactionId, double zoom)
        {
            if (string.IsNullOrEmpty(reactionId) || double.IsNaN(zoom)) return;
            int i = Rows.FindIndex(r => r.Id == reactionId);
            if (i < 0) return;
            if (Overview) { StandFocus("r:" + i, zoom); return; }
            var box = BranchRect(i);
            double z = Math.Max(LeastZoom, Math.Min(MaxZoom, zoom));
            double cx = box.Left + box.Width / 2.0, cy = box.Top + box.Height / 2.0;
            _z = z;
            _ox = ClientSize.Width / 2.0 - cx * z * Dpi;
            _oy = HeadH + (ClientSize.Height - HeadH) / 2.0 - cy * z * Dpi;
            _own = true;
            Invalidate();
        }

        // Zoom by `factor`, keeping the point under `at` (control pixels) where it is.
        public void ZoomAt(Point at, double factor)
        {
            if (Overview) { StandZoom(at, factor); return; }
            double z, ox, oy;
            View(out z, out ox, out oy);
            // The whole map fitted in little room may be under the floor: from
            // there, zooming out keeps it (it never jumps in), zooming in goes up.
            double lo = Math.Min(LeastZoom, z), hi = Math.Max(MaxZoom, z);
            double z2 = Math.Max(lo, Math.Min(hi, Math.Round(z * factor * 100) / 100));
            double cx = (at.X - ox) / (z * Dpi), cy = (at.Y - oy) / (z * Dpi);
            _z = z2;
            _ox = at.X - cx * z2 * Dpi;
            _oy = at.Y - cy * z2 * Dpi;
            _own = true;
            Invalidate();
        }

        private PointF ToScreen(double x, double y)
        {
            double z, ox, oy;
            View(out z, out ox, out oy);
            return new PointF((float)(ox + x * z * Dpi), (float)(oy + y * z * Dpi));
        }

        private RectangleF ToScreen(RectangleF r)
        {
            var a = ToScreen(r.Left, r.Top);
            var b = ToScreen(r.Right, r.Bottom);
            return RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y);
        }

        // ---- where things are (canvas design pixels) ----

        // 3.5.15: in the overview each place is its own (FlowMap.Overview.cs).
        private RectangleF NodeRect { get { LayTree(); return Overview ? OvBoxRect("") : new RectangleF(NodeX, _mainTop, NodeW, NodeH); } }

        private RectangleF NodeRectOf(MapNode n) { return Overview ? OvBoxRect(n.Id) : new RectangleF(NodeX + n.Depth * CanvasW, n.Top, NodeW, NodeH); }

        private RectangleF BranchRect(int i)
        {
            LayTree();
            if (Overview) return OvRowRect(i);
            var r = Rows[i];
            return new RectangleF(BranchX + r.Depth * CanvasW, r.Top, CardW, PillH);
        }

        // The "new" cards: the size of the others. (The overview shows the
        // chosen box's only, and where the line ends its "+ Próximo passo".)
        private RectangleF AddRect { get { LayTree(); return Overview ? OvAddRect("") : new RectangleF(BranchX, _mainAddTop, CardW, AddPillH); } }
        private RectangleF AddRectOf(MapNode n) { return Overview ? OvAddRect(n.Id) : new RectangleF(BranchX + n.Depth * CanvasW, n.AddTop, CardW, AddPillH); }
        // 3.5.5: "+ Próximo passo" in front of row `i` (where a macro it passed to would be).
        private RectangleF NextStepRect(int i) { LayTree(); if (Overview) return OvNextRect(i); var r = Rows[i]; return new RectangleF(NodeX + (r.Depth + 1) * CanvasW, r.Top, NodeW, PillH); }
        private bool HasNextStep(int i) { return i >= 0 && i < Rows.Count && (Overview ? !OvNextRect(i).IsEmpty : Rows[i].NextStep > 0); }

        // A macro a reaction passes to, as laid out (null: not on the map).
        private MapNode NodeById(string id)
        {
            LayTree();
            foreach (var n in _nodes) if (n.Id == id) return n;
            return null;
        }

        private RectangleF RectOf(string key)
        {
            if (key == "main") return NodeRect;
            if (key == "add") return AddRect;
            int i;
            if (key.StartsWith("r:") && int.TryParse(key.Substring(2), out i) && i >= 0 && i < Rows.Count) return BranchRect(i);
            var n = key.Length > 2 ? NodeById(key.Substring(2)) : null;
            if (n != null && key.StartsWith("n:")) return NodeRectOf(n);
            if (n != null && key.StartsWith("a:")) return AddRectOf(n);
            if (key == "any") return Overview ? OvAnyRect : RectangleF.Empty;   // 3.6
            if (key.StartsWith("s:")) return Overview ? OvStageRect(key.Substring(2)) : RectangleF.Empty;
            if (key.StartsWith("p:") && int.TryParse(key.Substring(2), out i) && HasNextStep(i)) return NextStepRect(i);
            return RectangleF.Empty;
        }

        // The zoom's buttons, top right (control pixels), left of what the page puts at the end.
        private Rectangle ZoomBox { get { return new Rectangle(ClientSize.Width - Px(4) - ZoomWidth - HeadRight, Px(2), ZoomWidth, Px(24)); } }
        private Rectangle MinusRect { get { var b = ZoomBox; return new Rectangle(b.Left, b.Top, Px(26), b.Height); } }
        private Rectangle PercentRect { get { var b = ZoomBox; return new Rectangle(b.Left + Px(26), b.Top, ZoomCompact ? Px(44) : Px(50), b.Height); } }
        private Rectangle PlusRect { get { var b = ZoomBox; return new Rectangle(b.Left + (ZoomCompact ? Px(70) : Px(76)), b.Top, Px(26), b.Height); } }
        private Rectangle FitRect { get { var b = ZoomBox; return ZoomCompact ? new Rectangle(b.Left + Px(98), b.Top, Px(30), b.Height) : new Rectangle(b.Left + Px(106), b.Top, Px(80), b.Height); } }

        private string HitItem(Point p)
        {
            if (Overview) return StandHit(p);
            if (p.Y < HeadH) return "";
            if (ToScreen(NodeRect).Contains(p)) return "main";
            for (int i = 0; i < Rows.Count; i++) if (ToScreen(BranchRect(i)).Contains(p)) return "r:" + i;
            for (int i = 0; i < Rows.Count; i++) if (HasNextStep(i) && ToScreen(NextStepRect(i)).Contains(p)) return "p:" + i;
            if (AddEnabled && ToScreen(AddRect).Contains(p)) return "add";
            LayTree();
            foreach (var n in _nodes)
            {
                if (ToScreen(NodeRectOf(n)).Contains(p)) return "n:" + n.Id;
                if (n.AddEnabled && ToScreen(AddRectOf(n)).Contains(p)) return "a:" + n.Id;
            }
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (!Focused) Focus();          // the keyboard goes on from what was clicked
            if (Overview)
            {
                if (PressButton(e.Location)) return;
            }
            else
            {
                if (MinusRect.Contains(e.Location)) { ZoomAt(new Point(ClientSize.Width / 2, HeadH + (ClientSize.Height - HeadH) / 2), 1 / 1.15); return; }
                if (PlusRect.Contains(e.Location)) { ZoomAt(new Point(ClientSize.Width / 2, HeadH + (ClientSize.Height - HeadH) / 2), 1.15); return; }
                if (FitRect.Contains(e.Location)) { Fit(); return; }
            }
            _pressed = true;
            _dragging = false;
            _down = e.Location;
            double z;
            View(out z, out _dox, out _doy);
            if (Overview) _far = SeenFromFar;
            _z = z;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed)
            {
                int dx = e.X - _down.X, dy = e.Y - _down.Y;
                if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < Px(4)) return;
                _dragging = true;
                _own = true;
                _ox = _dox + dx;
                _oy = _doy + dy;
                Cursor = Cursors.SizeAll;
                Invalidate();
                return;
            }
            string h = HitItem(e.Location), b = Overview ? ButtonAt(e.Location) : "";
            if (b == "percent") b = "";
            Cursor = h.Length > 0 || b.Length > 0 ? Cursors.Hand : Cursors.Default;
            if (h != _hover || b != _hotButton) { _hover = h; _hotButton = b; Invalidate(); OvTipUpdate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = ""; _hotButton = ""; Invalidate(); OvTipUpdate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_pressed) return;
            _pressed = false;
            Capture = false;
            Cursor = Cursors.Default;
            if (_dragging) { _dragging = false; return; }
            string h = HitItem(e.Location);
            if (h.Length > 0) _keyAt = h.StartsWith("r:") && Walk == null ? "" : h;
            Act(h);
            AnnounceSelection(false);
            if (Overview)
            {
                // 3.6: choosing does not move the map; only what is partly out
                // of it comes in. On the map itself, nothing is chosen.
                if (h.Length == 0) { if (EmptyClicked != null) EmptyClicked(); }
                else if (Walk == null && (h.StartsWith("r:") || h.StartsWith("n:") || h == "main")) { Reveal(RectOf(h)); Invalidate(); }
                return;
            }
            // 3.5.3: what was clicked comes into view, as by the keyboard, with
            // where it comes from (the whole line of a reaction; for a macro a
            // reaction passes to, that reaction's card).
            if (h.Length > 0 && h != "add" && !h.StartsWith("a:")) { RevealWithSource(h); Invalidate(); }
        }

        // The item first, then as much of where it comes from as fits.
        private void RevealWithSource(string item)
        {
            var r = RectOf(item);
            if (r.IsEmpty) return;
            if (Overview) { Reveal(r); return; }
            var whole = r;
            int i;
            if (item.StartsWith("r:") && int.TryParse(item.Substring(2), out i) && i >= 0 && i < Rows.Count)
            {
                float end = RowRight(i);
                if (end > r.Right) whole = RectangleF.FromLTRB(r.Left, r.Top, end, r.Bottom);
            }
            else if (item.StartsWith("n:"))
            {
                int from = Rows.FindIndex(x => x.Next != null && x.Next.Id == item.Substring(2));
                if (from >= 0) whole = RectangleF.Union(BranchRect(from), r);
            }
            Reveal(whole);
            Reveal(r);
        }

        private void Act(string item)
        {
            int i;
            if (item.StartsWith("r:") && int.TryParse(item.Substring(2), out i) && i >= 0 && i < Rows.Count)
            {
                if (RowClicked != null) RowClicked(Rows[i].Id);
            }
            else if (item == "main") { if (MainClicked != null) MainClicked(); }
            // (3.6: the standing map lets the page say why no other one fits.)
            else if (item == "add") { if ((AddEnabled || Overview) && AddClicked != null) AddClicked(); }
            else if (item == "any") { if (GlobalAddClicked != null) GlobalAddClicked(); }
            else if (item.StartsWith("s:")) { if (NextStageClicked != null) NextStageClicked(item.Substring(2)); }
            else if (item.StartsWith("n:")) { if (NodeClicked != null) NodeClicked(item.Substring(2)); }
            else if (item.StartsWith("a:"))
            {
                var n = NodeById(item.Substring(2));
                if (n != null && (n.AddEnabled || Overview) && NodeAddClicked != null) NodeAddClicked(n.Id);
            }
            else if (item.StartsWith("p:") && int.TryParse(item.Substring(2), out i) && HasNextStep(i))
            {
                if (NextStepClicked != null) NextStepClicked(Rows[i].Id);
            }
        }

        // Where the keyboard stops, in the order drawn: the main macro, then
        // each of its reactions (one that passes on: then the macro it passes
        // to, that macro's reactions and its new row), the main's new row last.
        private List<string> Stops()
        {
            LayTree();
            if (Overview) return StandStops();
            var stops = new List<string> { "main" };
            AddStops("", stops, new HashSet<string>());
            if (AddEnabled) stops.Add("add");
            return stops;
        }

        private void AddStops(string nodeId, List<string> stops, HashSet<string> seen)
        {
            List<MapRow> rows;
            if (!_fans.TryGetValue(nodeId, out rows)) return;
            foreach (var r in rows)
            {
                stops.Add("r:" + Rows.IndexOf(r));
                if (r.NextStep > 0 && HasNextStep(Rows.IndexOf(r))) stops.Add("p:" + Rows.IndexOf(r));   // 3.5.5
                var n = r.Next;
                if (n == null || !_nodes.Contains(n) || !seen.Add(n.Id ?? "")) continue;
                stops.Add("n:" + n.Id);
                AddStops(n.Id ?? "", stops, seen);
                if (n.AddEnabled) stops.Add("a:" + n.Id);
            }
        }

        // Where the keyboard is, as a stop.
        private string KeyNow
        {
            get
            {
                if (Walk != null)
                {
                    // 3.6: in the preview, one of the screens it looks for (or a place it went by).
                    var stops = Stops();
                    return stops.Contains(_keyAt) ? _keyAt : stops.Count > 0 ? stops[0] : "main";
                }
                if (Overview && _keyAt.Length > 0 && !RectOf(_keyAt).IsEmpty) return _keyAt;   // 3.6
                if (_keyAt == "add" && AddEnabled && !Overview) return "add";
                if (_keyAt == "main") return "main";
                if (_keyAt.StartsWith("n:") && NodeById(_keyAt.Substring(2)) != null) return _keyAt;
                if (_keyAt.StartsWith("a:"))
                {
                    var n = NodeById(_keyAt.Substring(2));
                    if (n != null && n.AddEnabled) return _keyAt;
                }
                int p;
                if (_keyAt.StartsWith("p:") && int.TryParse(_keyAt.Substring(2), out p) && HasNextStep(p)) return _keyAt;
                int i = Rows.FindIndex(r => r.Id == Selected);
                if (i >= 0) return "r:" + i;
                if (!string.IsNullOrEmpty(SelectedNode) && NodeById(SelectedNode) != null) return "n:" + SelectedNode;
                return "main";
            }
        }

        // Where the keyboard is: -1 the main macro, a row, -2 the main's new
        // row, -3 a macro a reaction passes to or its new row (KeyboardItem).
        internal int KeyboardCursor
        {
            get
            {
                string k = KeyNow;
                int i;
                if (k == "main") return -1;
                if (k == "add") return -2;
                if (k.StartsWith("r:") && int.TryParse(k.Substring(2), out i)) return i;
                return -3;
            }
        }

        // For the tests: the keyboard's stop ("main", "add", "r:2", "n:<id>", "a:<id>").
        internal string KeyboardItem { get { return KeyNow; } }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || k == Keys.Enter || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var stops = Stops();
            string now = KeyNow;
            int at = Math.Max(0, stops.IndexOf(now)), to = at;
            if (e.KeyCode == Keys.Down) to = Math.Min(stops.Count - 1, at + 1);
            else if (e.KeyCode == Keys.Up) to = Math.Max(0, at - 1);
            else if (e.KeyCode == Keys.Home) to = 0;
            else if (e.KeyCode == Keys.End) to = stops.Count - 1;
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Act(now); }
            else if (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add) { e.Handled = true; ZoomAt(Middle, 1.15); }
            else if (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract) { e.Handled = true; ZoomAt(Middle, 1 / 1.15); }
            else if (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0) { e.Handled = true; if (Overview) ShowAll(); else Fit(); }
            if (to != at && to >= 0 && to < stops.Count)
            {
                e.Handled = true;
                string item = stops[to];
                _keyAt = item.StartsWith("r:") && Walk == null ? "" : item;
                int i;
                if (Walk != null) { }   // 3.6: the arrows only go to it: Enter follows it
                else if (item.StartsWith("r:") && int.TryParse(item.Substring(2), out i) && RowSelected != null) RowSelected(Rows[i].Id);
                else if ((item == "main" || item.StartsWith("n:")) && BoxSelected != null)
                    BoxSelected(item == "main" ? "" : item.Substring(2));
                RevealWithSource(KeyNow);
                Invalidate();
            }
            if (e.Handled) AnnounceSelection(false);
            base.OnKeyDown(e);
        }

        private Point Middle { get { return Overview ? StandMiddle : new Point(ClientSize.Width / 2, HeadH + (ClientSize.Height - HeadH) / 2); } }

        // Zoomed in, the item the keyboard went to is brought into view (the
        // automatic view shows the whole map).
        private void Reveal(RectangleF item)
        {
            if (item.IsEmpty) return;
            if (!_own)
            {
                // The automatic view shows the whole map, unless even 20% is too
                // big (then it starts from the main macro): taken as the
                // person's own view, it moves to the item.
                double z, ox, oy;
                View(out z, out ox, out oy);
                if (CanvasWidth * Dpi * z <= ClientSize.Width && CanvasH * Dpi * z <= ClientSize.Height - HeadH - FootH) return;
                if (Overview) _far = SeenFromFar;
                _z = z; _ox = ox; _oy = oy; _own = true;
            }
            var r = ToScreen(item);
            // (3.6: a chosen one has a ring and maybe a tag over it.)
            int edge = Px(Overview ? 14 : 4);
            // (In one column the button that goes up is over that corner, where the tags are.)
            float top = HeadH + (Overview && NarrowNow && item.Top > 40 ? Px(52) : edge), bottom = ClientSize.Height - CoveredBelow - Math.Max(FootH, Px(4)), left = edge, right = ClientSize.Width - edge;
            if (r.Bottom > bottom) _oy -= r.Bottom - bottom;
            else if (r.Top < top) _oy += top - r.Top;
            if (r.Right > right) _ox -= Math.Min(r.Right - right, r.Left - left);
            else if (r.Left < left) _ox += left - r.Left;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Wheel.Handled(e);   // the page never scrolls: the wheel is the map's
            int notches = Wheel.Notches(ref _wheelRest, e.Delta);
            if (notches == 0) return;
            ZoomAt(e.Location, Math.Pow(1.12, notches));
        }

        // For the tests: a click where that item is drawn now.
        private static Point Center(RectangleF r) { return new Point((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2)); }
        internal Point CenterOfRow(int i) { return Center(ToScreen(BranchRect(i))); }
        internal Point CenterOfMain { get { return Center(ToScreen(NodeRect)); } }
        internal Point CenterOfAdd { get { return Center(ToScreen(AddRect)); } }
        internal Point CenterOfNode(string id) { var n = NodeById(id); return n == null ? Point.Empty : Center(ToScreen(NodeRectOf(n))); }
        internal Point CenterOfNodeAdd(string id) { var n = NodeById(id); return n == null ? Point.Empty : Center(ToScreen(AddRectOf(n))); }
        internal Point CenterOfNextStep(int i) { return HasNextStep(i) ? Center(ToScreen(NextStepRect(i))) : Point.Empty; }
        internal RectangleF NextStepOnScreen(int i) { return HasNextStep(i) ? ToScreen(NextStepRect(i)) : RectangleF.Empty; }
        internal RectangleF MainOnScreen { get { return ToScreen(NodeRect); } }
        internal RectangleF RowOnScreen(int i) { return ToScreen(BranchRect(i)); }
        internal RectangleF AddOnScreen { get { return ToScreen(AddRect); } }
        internal RectangleF NodeOnScreen(string id) { var n = NodeById(id); return n == null ? RectangleF.Empty : ToScreen(NodeRectOf(n)); }
        internal RectangleF NodeAddOnScreen(string id) { var n = NodeById(id); return n == null ? RectangleF.Empty : ToScreen(AddRectOf(n)); }
        // Design pixels, for the tests of the layout.
        internal RectangleF MainOnCanvas { get { return NodeRect; } }
        internal RectangleF KeyboardOnScreen { get { var at = RectOf(KeyNow); return at.IsEmpty ? RectangleF.Empty : ToScreen(at); } }
        internal RectangleF RowOnCanvas(int i) { return BranchRect(i); }
        internal RectangleF NodeOnCanvas(string id) { var n = NodeById(id); return n == null ? RectangleF.Empty : NodeRectOf(n); }
        internal RectangleF NodeAddOnCanvas(string id) { var n = NodeById(id); return n == null ? RectangleF.Empty : AddRectOf(n); }
        internal Point CenterOfFit { get { var r = FitRect; return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); } }

        // ---- paint ----

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            LayTree();
            if (Overview) { PaintStand(g); return; }   // 3.6
            _runMarks.Clear();      // 3.5.8: what this paint marks, for the tests
            _globalsDrawn.Clear();  // 3.5.9
            _globalsRects.Clear();
            _globalsWords.Clear();
            _stoppedDrawn = null;
            _stopTagRect = RectangleF.Empty;
            var box = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            Draw.FillRounded(g, box, Px(10), Theme.Blend(T.Surface, T.Background, 0.55));
            Draw.StrokeRounded(g, box, Px(10), T.Border, 1f);
            // The heading and the zoom.
            if (HeadTitle) Draw.Text(g, "O fluxo", Fonts.Control, T.Text, new Rectangle(Px(12), Px(4), Px(60), Px(22)), ContentAlignment.MiddleLeft);
            // 3.5.8: past what the page put there, and only whole (never cut).
            int headX = (HeadTitle ? Px(70) : Px(8)) + (HeadReserve > 0 ? HeadReserve + Px(10) : 0), headW = ZoomBox.Left - Px(8) - headX;
            _headDrawn = headW > 0 && Draw.MeasureText(HeadText, Fonts.Small, 0f).Width <= headW;
            if (_headDrawn) Draw.Text(g, HeadText, Fonts.Small, T.Muted, new Rectangle(headX, Px(4), headW, Px(22)), ContentAlignment.MiddleLeft);
            PaintZoom(g);

            var clip = new Rectangle(1, HeadH, ClientSize.Width - 2, ClientSize.Height - HeadH - 1);
            _waitDrawn.Clear();
            var state = g.Save();
            // Inside the box's rounded corners too: the grid showed past them.
            using (var inside = Draw.Rounded(box, Px(10))) g.SetClip(inside);
            g.SetClip(clip, CombineMode.Intersect);
            double z, ox, oy;
            View(out z, out ox, out oy);
            float k = (float)(z * Dpi);
            PaintGrid(g, clip, z * Dpi, ox, oy);
            TraceSelection();
            // The branches: from each macro's right side to each of its
            // reactions and to its new row.
            PaintFan(g, NodeRect, "", AddRect, k, clip);
            foreach (var n in _nodes) PaintFan(g, NodeRectOf(n), n.Id ?? "", AddRectOf(n), k, clip);
            PaintNode(g, k);
            foreach (var n in _nodes) if (ToScreen(NodeRectOf(n)).IntersectsWith(clip)) PaintChildNode(g, n, k);
            // Every row is laid out (where its parts end is kept), and only what
            // shows is drawn: a flow of many levels stays light.
            var columns = FanColumns(g, k);
            for (int i = 0; i < Rows.Count; i++) PaintRow(g, i, k, clip, columns);
            PaintGlobalsCaption(g, k, clip);
            PaintAdd(g, AddRect, AddText, AddNote, AddEnabled, _hover == "add", k, MainNextStep > 0);
            foreach (var n in _nodes)
                if (ToScreen(AddRectOf(n)).IntersectsWith(clip)) PaintAdd(g, AddRectOf(n), n.AddText, n.AddNote, n.AddEnabled, _hover == "a:" + n.Id, k, n.NextStep > 0);
            for (int i = 0; i < Rows.Count; i++) if (HasNextStep(i)) PaintNextStep(g, i, k, clip);
            if (Selected != null || !string.IsNullOrEmpty(SelectedNode) || MainSelected)
            {
                int index = Rows.FindIndex(row => row.Id == Selected);
                RectangleF active = index >= 0 ? BranchRect(index) : RectOf(MainSelected ? "main" : "n:" + SelectedNode);
                if (!active.IsEmpty)
                {
                    var r = ToScreen(active);
                    float height = Math.Max(4, Math.Min(r.Height * .6f, Px(22)));
                    Draw.FillRounded(g, Rectangle.Round(new RectangleF(r.Left - Px(3), r.Top + (r.Height - height) / 2, Px(5), height)), Px(2), T.Accent);
                }
            }
            if (ShowsFocus)
            {
                var at = RectOf(KeyNow);
                if (!at.IsEmpty)
                {
                    var ring = Rectangle.Round(ToScreen(at));
                    ring.Inflate(Px(3), Px(3));
                    Draw.StrokeRounded(g, ring, Px(10), Color.FromArgb(200, T.Accent), 1.5f);
                }
            }
            g.Restore(state);
        }

        // 3.5: the heading says the order the run looks in; with globals, that
        // they come first, wherever the flow is.
        internal string HeadText
        {
            get
            {
                return Rows.Exists(r => r.Global && !r.Off)
                    ? "prioridade entre reações elegíveis · gerais antes das locais, de cima para baixo"
                    : (MainOnce ? "a etapa 1 roda uma vez" : "a etapa 1 se repete") +
                      " · a primeira reação elegível tem prioridade";
            }
        }

        // 3.5: the globals' group, "Em todo o fluxo", named over its first row.
        internal RectangleF GlobalsCaptionOnCanvas
        {
            get
            {
                int i = Rows.FindIndex(r => r.Global);
                if (i < 0) return RectangleF.Empty;
                var br = BranchRect(i);
                return new RectangleF(br.Left + 4, br.Top - 16, br.Width - 8, 14);
            }
        }

        private void PaintGlobalsCaption(Graphics g, float k, Rectangle clip)
        {
            var at = GlobalsCaptionOnCanvas;
            if (at.IsEmpty) return;
            var r = ToScreen(at);
            if (!r.IntersectsWith(clip)) return;
            using (var f = Scaled(Fonts.SmallBold, k))
                Draw.Text(g, "Em todo o fluxo", f, T.Accent, Rectangle.Round(r), ContentAlignment.BottomLeft);
        }

        private void PaintFan(Graphics g, RectangleF node, string nodeId, RectangleF add, float k, Rectangle clip)
        {
            var a = ToScreen(node.Right, node.Top + node.Height / 2);
            List<MapRow> rows;
            if (!_fans.TryGetValue(nodeId, out rows)) rows = new List<MapRow>();
            for (int i = 0; i <= rows.Count; i++)
            {
                bool isAdd = i == rows.Count;
                var target = isAdd ? add : BranchRect(Rows.IndexOf(rows[i]));
                var b = ToScreen(target.Left, target.Top + target.Height / 2);
                var bounds = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
                if (!bounds.IntersectsWith(clip)) continue;
                bool on = !isAdd && _pathRows.Contains(rows[i].Id);
                using (var pen = new Pen(isAdd ? Color.FromArgb(90, T.Muted) : on ? T.Accent : Theme.Blend(T.Border, T.Text, 0.25), Math.Max(1f, (on ? 2f : 1.4f) * k)))
                {
                    if (isAdd) pen.DashStyle = DashStyle.Dash;
                    g.DrawBezier(pen, a, new PointF(a.X + 26 * k, a.Y), new PointF(b.X - 26 * k, b.Y), b);
                }
            }
        }

        // The board's squares, fixed to the canvas: a zoom makes them bigger
        // or smaller, a drag moves them. `k`: control pixels per design pixel.
        // The thin lines fade out when their squares get small; the strong
        // ones (every GridMajor) stay.
        internal Color GridMinor(double k)
        {
            double step = GridStep * k;
            // (3.6: lighter under the standing map, whose lines go up and down too.)
            int alpha = (int)Math.Round((Overview ? 6 : 14) * Math.Max(0, Math.Min(1, (step - 7) / 7.0)));
            return Color.FromArgb(alpha, T.Text);
        }

        internal Color GridMajorColor { get { return Color.FromArgb(Overview ? 10 : 26, T.Text); } }

        private void PaintGrid(Graphics g, Rectangle clip, double k, double ox, double oy)
        {
            double step = GridStep * k;
            if (step < 2) return;
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            var minor = GridMinor(k);
            using (var thin = new Pen(minor))
            using (var strong = new Pen(GridMajorColor))
            {
                int i0 = (int)Math.Floor((clip.Left - ox) / step), i1 = (int)Math.Ceiling((clip.Right - ox) / step);
                for (int i = i0; i <= i1; i++)
                {
                    bool major = ((i % GridMajor) + GridMajor) % GridMajor == 0;
                    if (!major && minor.A == 0) continue;
                    int x = (int)Math.Round(ox + i * step);
                    g.DrawLine(major ? strong : thin, x, clip.Top, x, clip.Bottom);
                }
                int j0 = (int)Math.Floor((clip.Top - oy) / step), j1 = (int)Math.Ceiling((clip.Bottom - oy) / step);
                for (int j = j0; j <= j1; j++)
                {
                    bool major = ((j % GridMajor) + GridMajor) % GridMajor == 0;
                    if (!major && minor.A == 0) continue;
                    int y = (int)Math.Round(oy + j * step);
                    g.DrawLine(major ? strong : thin, clip.Left, y, clip.Right, y);
                }
            }
            g.SmoothingMode = smooth;
        }

        // For the tests: where the grid's lines are now (control pixels), and its square.
        internal double GridSquare { get { double z, ox, oy; View(out z, out ox, out oy); return GridStep * (Overview ? RealZoom : z) * Dpi; } }
        internal PointF GridOrigin { get { double z, ox, oy; View(out z, out ox, out oy); return new PointF((float)ox, (float)oy); } }

        private void PaintZoom(Graphics g)
        {
            var b = ZoomBox;
            Draw.FillRounded(g, b, Px(6), T.Input);
            Draw.StrokeRounded(g, b, Px(6), T.Border, 1f);
            Draw.Text(g, "−", Fonts.Control, T.Text, MinusRect, ContentAlignment.MiddleCenter);
            Draw.Text(g, ZoomPercent + "%", Fonts.Small, T.TextSecondary, PercentRect, ContentAlignment.MiddleCenter);
            Draw.Text(g, "+", Fonts.Control, T.Text, PlusRect, ContentAlignment.MiddleCenter);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, FitRect.Left, b.Top + Px(4), FitRect.Left, b.Bottom - Px(4));
            if (!ZoomCompact) Draw.Text(g, "Ajustar", Fonts.Small, _own ? T.Accent : T.TextSecondary, FitRect, ContentAlignment.MiddleCenter);
            else
            {
                var f = FitRect;
                int side = Px(14);
                Icons.Paint(g, Icons.Fit, new Rectangle(f.Left + (f.Width - side) / 2, f.Top + (f.Height - side) / 2, side, side), _own ? T.Accent : T.TextSecondary);
            }
        }

        // The zoom's size of an app font, at the window's scale (Draw.TextScale:
        // on a monitor of another scale the boxes follow the window, and so
        // must the text).
        private Font Scaled(Font f, float k)
        {
            return new Font(f.FontFamily, Math.Max(5f, f.SizeInPoints * k / (float)Dpi * Draw.TextScale), f.Style, GraphicsUnit.Point);
        }

        // For the tests: that font at a zoom.
        internal Font FontAt(Font f, double zoom) { return Scaled(f, (float)(zoom * Dpi)); }

        private void PaintNode(Graphics g, float k)
        {
            PaintMacro(g, ToScreen(NodeRect), MainName, MainSub, MainLoop, MainWait, MainMissing, false, _hover == "main", _pathNodes.Contains(""), k);
            if (MainRunStop) PaintStopped(g, ToScreen(NodeRect), k, "");
            PaintGlobalsTag(g, ToScreen(NodeRect), k, "", MainGlobalsOn, MainGlobalsOff);   // 3.5.9
        }

        // 3.5: a macro a reaction passes to, drawn as the main one; with its
        // card open it is marked as a chosen reaction is.
        private void PaintChildNode(Graphics g, MapNode n, float k)
        {
            PaintMacro(g, ToScreen(NodeRectOf(n)), n.Name, n.Sub, n.Loop, n.Wait, n.Missing, n.Watch, _hover == "n:" + n.Id, _pathNodes.Contains(n.Id), k);
            if (n.RunStop) PaintStopped(g, ToScreen(NodeRectOf(n)), k, n.Id);
            PaintGlobalsTag(g, ToScreen(NodeRectOf(n)), k, n.Id ?? "", n.GlobalsOn, n.GlobalsOff);   // 3.5.9
        }

        // 3.5.8: where the last run stopped: the box ringed, and said above it.
        private void PaintStopped(Graphics g, RectangleF r, float k, string id)
        {
            var rr = Rectangle.Round(r);
            int grow = (int)Math.Max(2, 3 * k);
            Draw.StrokeRounded(g, Rectangle.Inflate(rr, grow, grow), (int)(12 * k), Color.FromArgb(70, T.Warning), Math.Max(2f, 3f * k));
            Draw.StrokeRounded(g, rr, (int)(10 * k), T.Warning, Math.Max(1.4f, 2f * k));
            _stopTagRect = PaintTag(g, "parou aqui", r.Left, r.Top, k, T.Warning, true);
            _stoppedDrawn = id ?? "";
        }

        // A small tag over the top left of a box or a card (`solid`: filled); where.
        private Rectangle PaintTag(Graphics g, string text, float x, float top, float k, Color color, bool solid)
        {
            using (var f = Scaled(Fonts.SmallBold, k))
            {
                var size = g.MeasureString(text, f);
                float h = Math.Max(12f, 17 * k), w = size.Width + 10 * k;
                var tag = Rectangle.Round(new RectangleF(x, top - h - 4 * k, w, h));
                if (solid) Draw.FillRounded(g, tag, (int)(5 * k), color);
                else
                {
                    Draw.FillRounded(g, tag, (int)(5 * k), T.Background);
                    Draw.StrokeRounded(g, tag, (int)(5 * k), color, 1f);
                }
                Draw.Text(g, text, f, solid ? Theme.Blend(color, Color.Black, 0.85) : color, tag, ContentAlignment.MiddleCenter);
                return tag;
            }
        }

        // 3.5.9: the room under a box for its tag (design pixels).
        private const int GlobalsTagRoom = 24;
        // 3.5.9: the room over a stopped box for its "parou aqui" (17 tall, 4 off it).
        private const int StopTagRoom = 24;

        private static bool HasGlobalsTag(List<string> on, List<string> off)
        {
            return (on != null && on.Count > 0) || (off != null && off.Count > 0);
        }

        // 3.5.9: the words under a box: the names when they fit beside the box
        // (as far as its fan), else how many. Never cut at a zoom that reads.
        internal static string GlobalsTagText(List<string> on, List<string> off, bool full)
        {
            on = on ?? new List<string>();
            off = off ?? new List<string>();
            if (full)
                return (on.Count > 0 ? "também olha: " + string.Join(", ", on.ToArray()) : "não olha as de todo o fluxo") +
                       (off.Count > 0 && on.Count > 0 ? " · sem " + string.Join(", ", off.ToArray()) : "");
            string offWords = off.Count == 0 ? "" : off.Count == 1 ? "1 desligada" : off.Count + " desligadas";
            if (on.Count == 0) return "não olha as " + off.Count + " de todo o fluxo";
            return "também olha: " + on.Count + " de todo o fluxo" + (offWords.Length > 0 ? " · " + offWords : "");
        }

        private void PaintGlobalsTag(Graphics g, RectangleF box, float k, string id, List<string> on, List<string> off)
        {
            if (!HasGlobalsTag(on, off) || NoGlobalsTags) return;
            // The choice in the design's pixels: the same at any zoom.
            float room = BranchX - NodeX - 12;
            string text = GlobalsTagText(on, off, true);
            // (Measured at the window's scale: back to the design's pixels.)
            if (Draw.MeasureText(text, Fonts.Small, 0f).Width / Dpi + 18 > room) text = GlobalsTagText(on, off, false);
            using (var f = Scaled(Fonts.Small, k))
            {
                float icon = 11 * k, h = 16 * k, y = box.Bottom + 5 * k;
                Icons.Paint(g, Icons.Flow, Rectangle.Round(new RectangleF(box.Left + 2 * k, y + (h - icon) / 2, icon, icon)), T.Accent);
                // Never past its column: far out the words stop shrinking at
                // their least size (Scaled), and there they end in "…", as the
                // map's other words do.
                // Far out, too, the words are taller than their row: a box
                // shorter than a line shows none when it must end in "…".
                int left = (int)Math.Round(box.Left + 2 * k + icon + 4 * k), end = (int)Math.Floor(box.Left + room * k);
                int tw = Math.Min((int)Math.Ceiling(g.MeasureString(text, f).Width + 4 * k), end - left);
                int th = (int)Math.Ceiling(Math.Max(h, f.GetHeight(g))), ty = (int)Math.Round(y + h / 2 - th / 2f);
                if (tw > 0)
                {
                    Draw.Text(g, text, f, (on == null || on.Count == 0) ? T.Warning : T.Muted,
                              new Rectangle(left, ty, tw, th), ContentAlignment.MiddleLeft);
                    _globalsWords[id ?? ""] = new RectangleF(left, ty, tw, th);
                }
                else _globalsWords.Remove(id ?? "");
                // (Its row as laid out; the words may stand taller, far out.)
                _globalsRects[id ?? ""] = RectangleF.FromLTRB(box.Left + 2 * k, y, left + Math.Max(0, tw), y + h);
            }
            _globalsDrawn[id ?? ""] = text;
        }

        // For the tests: the box the last paint marked as where the run
        // stopped ("" the main; null: none), and what it marked on each row.
        private string _stoppedDrawn;
        private bool _headDrawn;
        private readonly Dictionary<string, string> _runMarks = new Dictionary<string, string>();
        internal string StoppedDrawn { get { return _stoppedDrawn; } }
        // 3.5.9: where the last paint put its "parou aqui" (empty: none).
        private RectangleF _stopTagRect;
        internal RectangleF StopTagOnScreen { get { return _stopTagRect; } }
        internal bool HeadSentenceDrawn { get { return _headDrawn; } }
        internal string RunMarkOf(string rowId) { string m; return _runMarks.TryGetValue(rowId ?? "", out m) ? m : ""; }
        // 3.5.9: what the last paint said under a box ("" the main; "": nothing).
        private readonly Dictionary<string, string> _globalsDrawn = new Dictionary<string, string>();
        internal string GlobalsTagOf(string nodeId) { string m; return _globalsDrawn.TryGetValue(nodeId ?? "", out m) ? m : ""; }
        private readonly Dictionary<string, RectangleF> _globalsRects = new Dictionary<string, RectangleF>();
        internal RectangleF GlobalsTagRect(string nodeId) { RectangleF r; return _globalsRects.TryGetValue(nodeId ?? "", out r) ? r : RectangleF.Empty; }
        // ... and the box of its words (empty: none drawn).
        private readonly Dictionary<string, RectangleF> _globalsWords = new Dictionary<string, RectangleF>();
        internal RectangleF GlobalsWordsRect(string nodeId) { RectangleF r; return _globalsWords.TryGetValue(nodeId ?? "", out r) ? r : RectangleF.Empty; }
        // For the tests: the map drawn without those tags (what is under them).
        internal bool NoGlobalsTags { get; set; }

        private void PaintMacro(Graphics g, RectangleF r, string name, string sub, string loop, string wait, bool missing, bool watch, bool hot, bool on, float k)
        {
            var rr = Rectangle.Round(r);
            // Solid over the grid (a see-through tint showed the lines through it).
            Draw.FillRounded(g, rr, (int)(10 * k), missing ? Theme.Blend(T.Surface, T.Accent, 0.14) : on ? Theme.Blend(T.Surface, T.Accent, 0.12) : hot ? T.SurfaceHover : T.Surface);
            using (var pen = new Pen(on || missing ? T.Accent : Theme.Blend(T.Border, T.Text, .28), Math.Max(1f, (on ? 2.4f : 1.4f) * k)))
            {
                if (missing || watch) pen.DashStyle = DashStyle.Dash;
                using (var path = Draw.Rounded(rr, (int)(10 * k))) g.DrawPath(pen, path);
            }
            using (var f1 = Scaled(Fonts.Control, k))
            using (var f2 = Scaled(Fonts.Small, k))
            {
                float pad = 12 * k, line = 16 * k;
                Draw.Text(g, name, f1, T.Text, Rectangle.Round(new RectangleF(r.Left + pad, r.Top + 8 * k, r.Width - pad * 2, line)), ContentAlignment.MiddleLeft);
                Draw.Text(g, sub, f2, T.Muted, Rectangle.Round(new RectangleF(r.Left + pad, r.Top + 25 * k, r.Width - pad * 2, line)), ContentAlignment.MiddleLeft);
                // 3.5.3: its wait at the end of the line, a clock and the seconds;
                // what repeats takes the rest.
                float waitW = 0;
                if (!string.IsNullOrEmpty(wait))
                {
                    float tw = g.MeasureString(wait, f2).Width, icon = 11 * k;
                    waitW = icon + 3 * k + tw;
                    float wx = r.Right - pad - waitW, wy = r.Top + 40 * k;
                    Icons.Paint(g, Icons.Clock, Rectangle.Round(new RectangleF(wx, wy + (line - icon) / 2, icon, icon)), T.Accent);
                    Draw.Text(g, wait, f2, T.Accent, Rectangle.Round(new RectangleF(wx + icon + 3 * k, wy, tw + 2, line)), ContentAlignment.MiddleLeft);
                    _waitDrawn[name ?? ""] = wait;
                }
                Draw.Text(g, loop, f2, T.Muted, Rectangle.Round(new RectangleF(r.Left + pad, r.Top + 40 * k, Math.Max(0, r.Width - pad * 2 - (waitW > 0 ? waitW + 6 * k : 0)), line)), ContentAlignment.MiddleLeft);
            }
        }

        // 3.5.1: the pills of each macro's fan in two columns of one width each
        // (the widest text of the fan, as far as the room goes; a longer one
        // ends in "…"): they line up as a table instead of ending where each
        // text does. By the fan's macro: { what it does, what comes after }.
        private Dictionary<string, float[]> FanColumns(Graphics g, float k)
        {
            var acc = new Dictionary<string, float[]>();   // act, then, room, mark
            using (var fs = Scaled(Fonts.Small, k))
                for (int i = 0; i < Rows.Count; i++)
                {
                    var row = Rows[i];
                    string key = row.Node ?? "";
                    float[] a;
                    if (!acc.TryGetValue(key, out a)) acc[key] = a = new float[] { 0, 0, float.MaxValue, 0 };
                    string act = row.Missing.Length > 0 ? row.Missing : row.Act;
                    a[0] = Math.Max(a[0], PillWidth(g, act, fs, k));
                    if (row.Mark != RowMark.None) a[3] = 1;
                    if (row.Next != null && _nodes.Contains(row.Next)) continue;   // it draws its line, not what comes after
                    a[1] = Math.Max(a[1], PillWidth(g, row.Then, fs, k));
                    var br = ToScreen(BranchRect(i));
                    a[2] = Math.Min(a[2], ToScreen((row.Depth + 1) * CanvasW - 2, 0).X - (br.Right + 8 * k));
                }
            var columns = new Dictionary<string, float[]>();
            foreach (var kv in acc)
            {
                var a = kv.Value;
                if (a[2] == float.MaxValue) { columns[kv.Key] = new[] { a[0], 0f }; continue; }   // only rows that pass on
                // The room of the two pills: what is left past the arrows and the mark.
                // (1 px kept: the pills never end right on the edge, where a
                // float's last digit would take what comes after, or the mark.)
                float avail = a[2] - 20 * k - 4 * k - 20 * k - 4 * k - (a[3] > 0 ? 20 * k : 0) - 1f;
                float act = a[0], then = a[1];
                if (act + then > avail)
                {
                    // The route is the map's important answer. Keep a normal
                    // destination whole and shorten a named action first;
                    // when both names are genuinely long, share the room.
                    if (a[1] <= avail * 0.75f)
                    {
                        then = Math.Max(0, Math.Min(a[1], avail - 28 * k));
                        act = Math.Max(0, Math.Min(a[0], avail - then));
                    }
                    else
                    {
                        act = Math.Min(a[0], Math.Max(avail / 2, avail - a[1]));
                        then = Math.Max(0, Math.Min(a[1], avail - act));
                    }
                }
                columns[kv.Key] = new[] { act, then };
            }
            return columns;
        }

        private void PaintRow(Graphics g, int i, float k, Rectangle clip, Dictionary<string, float[]> columns)
        {
            var row = Rows[i];
            var br = ToScreen(BranchRect(i));
            var rr = Rectangle.Round(br);
            bool on = _pathRows.Contains(row.Id), hot = _hover == "r:" + i;
            // 3.5.3: the card, and what goes after it (to the end of its band),
            // each drawn when it shows: with the card gone past the left edge,
            // what it does and what comes after still showed nothing.
            bool passesHere = row.Next != null && _nodes.Contains(row.Next);
            float bandEnd = passesHere ? ToScreen(NodeRectOf(row.Next)).Left : ToScreen((row.Depth + 1) * CanvasW - 2, 0).X;
            bool cardShows = br.IntersectsWith(clip);
            bool shows = cardShows || RectangleF.FromLTRB(br.Left, br.Top, Math.Max(br.Right, bandEnd), br.Bottom).IntersectsWith(clip);
            if (cardShows)
            {
                Draw.FillRounded(g, rr, (int)(10 * k), on ? Theme.Blend(T.Surface, T.Accent, 0.12) : hot ? T.SurfaceHover : T.Surface);
                using (var pen = new Pen(row.RunNext ? T.Warning : on ? T.Accent : T.Border, (on || row.RunNext ? 1.6f : 1f) * k))
                using (var path = Draw.Rounded(rr, (int)(10 * k))) g.DrawPath(pen, path);
                PaintRunMarks(g, row, br, k);   // 3.5.8
            }
            var textColor = row.Off ? T.Muted : T.Text;
            using (var fb = Scaled(Fonts.SmallBold, k))
            using (var fs = Scaled(Fonts.Small, k))
            {
                // number, the screen with the cut, name and whence it came
                float cx = br.Left + 8 * k, cy = br.Top + br.Height / 2;
                if (cardShows)
                {
                    float d = 20 * k;
                    var circle = new RectangleF(cx, cy - d / 2, d, d);
                    // 3.5.5: a step of the line has its number there, in the accent colour.
                    bool step = row.Step > 0;
                    using (var b = new SolidBrush(on || step ? T.Accent : T.Ghost)) g.FillEllipse(b, circle);
                    Draw.Text(g, (step ? row.Step : row.Number).ToString(), fb, on || step ? T.AccentText : T.TextSecondary, Rectangle.Round(circle), ContentAlignment.MiddleCenter);
                    float tx = circle.Right + 8 * k;
                    if (row.Thumb != null || row.Frame != null)
                    {
                        var frame = FrameRect(row, tx, cy, k);
                        PaintFrame(g, row, frame, k);
                        tx = frame.Right + 8 * k;
                    }
                    string name = row.Name + (row.Off ? " · desligada" : "");
                    float nameRoom = br.Right - tx - 6 * k;
                    // 3.5: one looked for in the whole flow says so, under its name.
                    string from = row.Global ? (row.From.Length > 0 ? "em qualquer etapa · " + row.From : "em qualquer etapa") : row.From;
                    if (from.Length > 0)
                    {
                        Draw.Text(g, name, fb, textColor, Rectangle.Round(new RectangleF(tx, cy - 16 * k, nameRoom, 16 * k)), ContentAlignment.BottomLeft);
                        Draw.Text(g, from, fs, row.Global ? T.Accent : T.Muted, Rectangle.Round(new RectangleF(tx, cy + 1 * k, nameRoom, 15 * k)), ContentAlignment.TopLeft);
                    }
                    else Draw.Text(g, name, fb, textColor, Rectangle.Round(new RectangleF(tx, br.Top, nameRoom, br.Height)), ContentAlignment.MiddleLeft);
                }
                // → what it does → what comes after, and its mark, all inside
                // its level's band: what it does gives way (a long macro name
                // ends in "…"). Zoomed far out the text stops shrinking (5 pt)
                // while the map does: then what it does goes, and after it what
                // comes after; the mark stays while it fits. 3.5: one that
                // passes on draws, instead of what comes after, a line to the
                // macro in front of it (which begins the next band).
                bool passes = row.Next != null && _nodes.Contains(row.Next);
                float limit = passes ? ToScreen(NodeX + (row.Depth + 1) * CanvasW - 24, 0).X : ToScreen((row.Depth + 1) * CanvasW - 2, 0).X;
                float x = br.Right + 8 * k;
                string act = row.Missing.Length > 0 ? row.Missing : row.Act;
                float markW = row.Mark != RowMark.None ? 20 * k : 0;
                // 3.5.1: the fan's columns (none that serve, zoomed far out: each
                // pill its own text's width, as before).
                float actCol = 0, thenCol = 0;
                float[] col;
                if (columns != null && columns.TryGetValue(row.Node ?? "", out col) && col[0] >= 28 * k && (passes || col[1] >= 28 * k))
                {
                    actCol = col[0];
                    thenCol = passes ? 0 : col[1];
                }
                string then = thenCol > 0 ? FitText(g, row.Then, fs, thenCol - 16 * k) : row.Then;
                float thenW = passes ? 0 : 20 * k + (thenCol > 0 ? thenCol : PillWidth(g, then, fs, k)) + 4 * k;
                float room = limit - x - 20 * k - thenW - markW;
                float actRoom = actCol > 0 ? Math.Min(actCol, room - 4 * k) : room - 4 * k;
                act = FitText(g, act, fs, actRoom - 16 * k);
                float actW = actCol > 0 ? actRoom : PillWidth(g, act, fs, k);
                // `end`: the right edge of all that is drawn (what the tests read).
                float end = br.Right;
                string parts = "";
                while (_actPills.Count < Rows.Count) _actPills.Add(RectangleF.Empty);
                while (_thenPills.Count < Rows.Count) _thenPills.Add(RectangleF.Empty);
                while (_thenDrawn.Count < Rows.Count) _thenDrawn.Add("");
                _actPills[i] = _thenPills[i] = RectangleF.Empty;
                _thenDrawn[i] = "";
                // (Half a pixel of slack: a column that takes just the room left
                // must not lose what comes after to a float's last digit.)
                if (actW + 4 * k <= room + 0.5f && (actCol == 0 || actW >= 28 * k))
                {
                    if (shows)
                    {
                        x = Arrow(g, x, cy, k, fs);
                        float at = x;
                        x = Pill(g, act, x, cy, k, fs, row.Missing.Length > 0 ? T.Warning : T.TextSecondary, false, actCol > 0 ? actW : 0);
                        _actPills[i] = new RectangleF(at, cy - 11 * k, x - 4 * k - at, 22 * k);
                    }
                    else x += 20 * k + actW + 4 * k;
                    end = x - 4 * k;
                    parts += "act ";
                }
                if (passes)
                {
                    if (row.Mark != RowMark.None && x + markW <= limit)
                    {
                        if (shows) Marks.Paint(g, T, row.Mark, Rectangle.Round(new RectangleF(x + 6 * k, cy - 7 * k, 14 * k, 14 * k)));
                        end = Math.Max(end, x + 20 * k);
                        parts += "mark ";
                    }
                    var target = ToScreen(NodeRectOf(row.Next));
                    var from = new PointF(end + 4 * k, cy);
                    var to = new PointF(target.Left, target.Top + target.Height / 2);
                    var bounds = RectangleF.FromLTRB(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y) - 4, Math.Max(from.X, to.X) + 1, Math.Max(from.Y, to.Y) + 4);
                    if (to.X > from.X && bounds.IntersectsWith(clip))
                        using (var pen = new Pen(on ? T.Accent : Theme.Blend(T.Border, T.Text, 0.35), Math.Max(1f, (on ? 2f : 1.5f) * k)))
                        {
                            pen.CustomEndCap = new AdjustableArrowCap(4, 4);
                            g.DrawLine(pen, from, to);
                        }
                    parts += "next";
                }
                else
                {
                    if (x + thenW + markW <= limit + 0.5f)
                    {
                        if (shows)
                        {
                            x = Arrow(g, x, cy, k, fs);
                            float at = x;
                            x = Pill(g, then, x, cy, k, fs, row.Stops ? T.Danger : T.TextSecondary, row.Stops, thenCol);
                            _thenPills[i] = new RectangleF(at, cy - 11 * k, x - 4 * k - at, 22 * k);
                            _thenDrawn[i] = then;
                        }
                        else x += thenW;
                        end = x - 4 * k;
                        parts += "then ";
                    }
                    else x = br.Right + 4 * k;
                    if (row.Mark != RowMark.None && x + markW <= limit)
                    {
                        if (shows) Marks.Paint(g, T, row.Mark, Rectangle.Round(new RectangleF(x + 6 * k, cy - 7 * k, 14 * k, 14 * k)));
                        end = Math.Max(end, x + 20 * k);
                        parts += "mark";
                    }
                }
                while (_rowRight.Count < Rows.Count) _rowRight.Add(0f);
                while (_rowParts.Count < Rows.Count) _rowParts.Add("");
                _rowParts[i] = parts.Trim();
                double z, ox, oy;
                View(out z, out ox, out oy);
                _rowRight[i] = (float)((end - ox) / (z * Dpi));
            }
        }

        // 3.5.8: the last run on a reaction's card: the step it waited for
        // (said above it), a step that acted (a check), how many times one
        // that is not a step acted ("agiu 2×").
        private void PaintRunMarks(Graphics g, MapRow row, RectangleF br, float k)
        {
            var marks = new List<string>();
            if (row.RunNext) { PaintTag(g, "esperava este", br.Left, br.Top, k, T.Warning, false); marks.Add("next"); }
            float d = Math.Max(10f, 16 * k);
            if (row.RunDone)
            {
                var c = new RectangleF(br.Right - d * 0.6f, br.Top - d * 0.4f, d, d);
                using (var b = new SolidBrush(T.Success)) g.FillEllipse(b, c);
                Icons.Paint(g, Icons.Check, Rectangle.Round(RectangleF.Inflate(c, -d * 0.2f, -d * 0.2f)), Theme.Blend(T.Success, Color.Black, 0.8));
                marks.Add("done");
            }
            else if (row.RunCount > 0)
            {
                string text = "agiu " + row.RunCount + "×";
                using (var f = Scaled(Fonts.SmallBold, k))
                {
                    float w = g.MeasureString(text, f).Width + 10 * k;
                    var pill = Rectangle.Round(new RectangleF(br.Right - w * 0.7f, br.Top - d * 0.45f, w, d));
                    Draw.FillRounded(g, pill, (int)(d / 2), T.Accent);
                    Draw.Text(g, text, f, T.AccentText, pill, ContentAlignment.MiddleCenter);
                }
                marks.Add(text);
            }
            if (marks.Count > 0) _runMarks[row.Id ?? ""] = string.Join(" ", marks.ToArray());
        }

        // 3.5.1, for the tests: each row's two pills as last drawn (the
        // window's pixels; empty: not drawn), and the words drawn in the second.
        private readonly List<RectangleF> _actPills = new List<RectangleF>(), _thenPills = new List<RectangleF>();
        // 3.5.3: for the tests, the wait each macro's box drew (by its name).
        private readonly Dictionary<string, string> _waitDrawn = new Dictionary<string, string>();
        internal string WaitDrawn(string macroName) { string w; return _waitDrawn.TryGetValue(macroName ?? "", out w) ? w : ""; }
        private readonly List<string> _thenDrawn = new List<string>();
        internal RectangleF ActPillAt(int i) { return i < _actPills.Count ? _actPills[i] : RectangleF.Empty; }
        internal RectangleF ThenPillAt(int i) { return i < _thenPills.Count ? _thenPills[i] : RectangleF.Empty; }
        internal string ThenDrawnAt(int i) { return i < _thenDrawn.Count ? _thenDrawn[i] : ""; }

        // Where each row's last part ends, in the canvas's pixels (as last drawn).
        private readonly List<float> _rowRight = new List<float>();
        internal float RowRight(int i) { if (Overview) return OvRowRect(i).Right; return i < _rowRight.Count ? _rowRight[i] : 0f; }

        // What each row drew after its card ("act then mark"; one that passes
        // on, "act mark next"), as last drawn.
        private readonly List<string> _rowParts = new List<string>();
        internal string RowParts(int i) { return i < _rowParts.Count ? _rowParts[i] : ""; }

        private static float PillWidth(Graphics g, string text, Font f, float k)
        {
            return g.MeasureString(text, f).Width + 16 * k;
        }

        // `text`, or as much of it as fits in `width` with "…".
        private static string FitText(Graphics g, string text, Font f, float width)
        {
            if (string.IsNullOrEmpty(text) || g.MeasureString(text, f).Width <= width) return text;
            // The longest cut that fits, found by halves (one measure per
            // character, on every row of every paint, weighed on a big map).
            string best = text.Substring(0, 1) + "…";
            int lo = 2, hi = text.Length - 1;
            while (lo <= hi)
            {
                int n = (lo + hi) / 2;
                string cut = text.Substring(0, n).TrimEnd() + "…";
                if (g.MeasureString(cut, f).Width <= width) { best = cut; lo = n + 1; }
                else hi = n - 1;
            }
            return best;
        }

        private float Arrow(Graphics g, float x, float cy, float k, Font f)
        {
            Draw.Text(g, "→", f, T.Muted, Rectangle.Round(new RectangleF(x, cy - 9 * k, 16 * k, 18 * k)), ContentAlignment.MiddleCenter);
            return x + 20 * k;
        }

        // `width`: the column's (3.5.1), 0 for the text's own.
        private float Pill(Graphics g, string text, float x, float cy, float k, Font f, Color color, bool strong, float width = 0)
        {
            var size = g.MeasureString(text, f);
            float w = width > 0 ? width : size.Width + 16 * k, h = 22 * k;
            var r = Rectangle.Round(new RectangleF(x, cy - h / 2, w, h));
            // Solid over the grid: the red tint alone let its lines through.
            if (strong) Draw.FillRounded(g, r, (int)(h / 2), T.Surface);
            Draw.FillRounded(g, r, (int)(h / 2), strong ? Color.FromArgb(30, T.Danger) : T.Input);
            Draw.StrokeRounded(g, r, (int)(h / 2), strong ? Color.FromArgb(120, T.Danger) : T.Border, 1f);
            Draw.Text(g, text, f, color, r, ContentAlignment.MiddleCenter);
            return x + w + 4 * k;
        }

        // The mini screen of a reaction: as tall as the card lets it, as wide
        // as the screen's shape asks (a long one no wider than 72).
        private RectangleF FrameRect(MapRow row, float x, float cy, float k)
        {
            float h = (Dense ? 27 : 34) * k;
            float w = Math.Max(12 * k, Math.Min(72 * k, h * Math.Max(0.3f, row.Aspect)));
            return new RectangleF(x, cy - h / 2, w, h);
        }

        internal RectangleF FrameOnScreen(int i)
        {
            var br = ToScreen(BranchRect(i));
            double z, ox, oy;
            View(out z, out ox, out oy);
            float k = (float)(z * Dpi);
            return FrameRect(Rows[i], br.Left + 8 * k + 20 * k + 8 * k, br.Top + br.Height / 2, k);
        }

        // The whole screen the reaction was cut from, its outside dimmed and the
        // cut outlined; with no photo of it, the cut alone at its place.
        private void PaintFrame(Graphics g, MapRow row, RectangleF r, float k)
        {
            var rr = Rectangle.Round(r);
            var c = new RectangleF(r.Left + row.Cut.Left * r.Width, r.Top + row.Cut.Top * r.Height, row.Cut.Width * r.Width, row.Cut.Height * r.Height);
            using (var path = Draw.Rounded(rr, Math.Max(1, (int)(4 * k))))
            {
                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(11, 15, 16))) g.FillRectangle(b, rr);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                if (row.Frame != null)
                {
                    g.DrawImage(row.Frame, r);
                    using (var outside = new Region(r))
                    using (var dim = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                    {
                        outside.Exclude(c);
                        g.FillRegion(dim, outside);
                    }
                }
                else if (row.Thumb != null) g.DrawImage(row.Thumb, c);
                g.Restore(state);
                using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255))) g.DrawPath(pen, path);
            }
            using (var pen = new Pen(T.Accent, Math.Max(1f, 1.5f * k)))
                g.DrawRectangle(pen, c.X, c.Y, Math.Max(2f, c.Width), Math.Max(2f, c.Height));
        }

        // 3.5.5: "+ Próximo passo (N)" in front of the last step (which it would
        // make wait for it), a dashed line from what comes after that step.
        private void PaintNextStep(Graphics g, int i, float k, Rectangle clip)
        {
            var row = Rows[i];
            var target = ToScreen(NextStepRect(i));
            var br = ToScreen(BranchRect(i));
            float from = i < _thenPills.Count && !_thenPills[i].IsEmpty ? _thenPills[i].Right : br.Right;
            float cy = br.Top + br.Height / 2;
            var line = RectangleF.FromLTRB(from, cy - 2, target.Left, cy + 2);
            if (target.Left > from + 4 * k && line.IntersectsWith(clip))
                using (var pen = new Pen(Color.FromArgb(150, T.Accent), Math.Max(1f, 1.4f * k)) { DashStyle = DashStyle.Dash })
                    g.DrawLine(pen, from + 4 * k, cy, target.Left - 2 * k, cy);
            if (!target.IntersectsWith(clip)) return;
            PaintAdd(g, NextStepRect(i), NextStepText(row.NextStep), "espera a próxima tela", true, _hover == "p:" + i, k, true);
        }

        internal static string NextStepText(int n) { return n <= 1 ? "Primeiro passo" : "Próximo passo (" + n + ")"; }

        private void PaintAdd(Graphics g, RectangleF canvas, string text, string note, bool enabled, bool hot, float k)
        {
            PaintAdd(g, canvas, text, note, enabled, hot, k, false);
        }

        // `strong` (3.5.5): where the line ends: filled, its border whole.
        private void PaintAdd(Graphics g, RectangleF canvas, string text, string note, bool enabled, bool hot, float k, bool strong)
        {
            var ar = ToScreen(canvas);
            var rr = Rectangle.Round(ar);
            var mapBack = Theme.Blend(T.Surface, T.Background, 0.55);
            Draw.FillRounded(g, rr, (int)(10 * k), hot && enabled ? T.SurfaceHover : Theme.Blend(mapBack, T.Accent, !enabled ? 0 : strong ? 0.2 : 0.05));
            using (var pen = new Pen(enabled ? T.Accent : T.Muted, (strong && enabled ? 1.8f : 1.2f) * k) { DashStyle = strong && enabled ? DashStyle.Solid : DashStyle.Dash })
            using (var path = Draw.Rounded(rr, (int)(10 * k))) g.DrawPath(pen, path);
            using (var fb = Scaled(Fonts.SmallBold, k))
            using (var fs = Scaled(Fonts.Small, k))
            {
                float cy = ar.Top + ar.Height / 2;
                var color = enabled ? T.Accent : T.Muted;
                float d = 20 * k;
                var circle = new RectangleF(ar.Left + 8 * k, cy - d / 2, d, d);
                // 3.5.5: where the line ends, the + is filled (the way on).
                bool solid = strong && enabled;
                if (solid) using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, circle);
                else using (var pen = new Pen(color, Math.Max(1f, 1.5f * k))) g.DrawEllipse(pen, circle);
                Icons.Paint(g, Icons.Plus, Rectangle.Round(new RectangleF(circle.Left + 4 * k, circle.Top + 4 * k, 12 * k, 12 * k)), solid ? T.AccentText : color);
                float tx = circle.Right + 8 * k, room = ar.Right - tx - 6 * k;
                // The recording it comes from, under the words, inside the card.
                if (!string.IsNullOrEmpty(note))
                {
                    Draw.Text(g, text, fb, color, Rectangle.Round(new RectangleF(tx, cy - 16 * k, room, 16 * k)), ContentAlignment.BottomLeft);
                    Draw.Text(g, note, fs, T.Muted, Rectangle.Round(new RectangleF(tx, cy + 1 * k, room, 15 * k)), ContentAlignment.TopLeft);
                }
                else Draw.Text(g, text, fb, color, Rectangle.Round(new RectangleF(tx, ar.Top, room, ar.Height)), ContentAlignment.MiddleLeft);
            }
        }
    }
}
