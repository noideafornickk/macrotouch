using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // The list that drops out of "Trocar". It floats over the window instead
    // of pushing it taller, so choosing a macro never changes the window's
    // size. Macros that cannot go in the slot being filled are shown greyed
    // with the reason, which teaches the one-per-target rule without an error
    // message.
    public class MacroPicker : ThemedControl
    {
        private class Row
        {
            public LibraryEntry Entry;
            public bool Enabled;
            public string Sub;
            // 3.5.19: a flow holds its macros (Parts, shown under it while
            // Open); each part knows its flow (Group). A Heading only holds
            // them: the flow itself is not one to choose in that list.
            public Row Group;
            public List<Row> Parts;
            public bool Open;
            public bool Heading;
            public string Tag = "";   // "principal": the flow's own main macro
        }

        public const int MaxRows = 5;
        private int _rowLimit = MaxRows;

        // Design pixels scaled for the display, like the rest of the window:
        // this control is sized at runtime, after WinForms did its own pass.
        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private int RowHeight { get { return S(44); } }

        private readonly List<Row> _top = new List<Row>();    // the list, flows shut
        private readonly List<Row> _rows = new List<Row>();   // as shown: an open flow's parts under it
        private string _headline = "";
        private string _hint = "";
        private string _currentPath = "";
        private int _hover = -1;
        private bool _hoverToggle;    // the pointer on a flow's › (opens), not on the flow (chooses)
        private int _scroll;          // first visible row
        private bool _hoverManage;
        private bool _hoverAuto;
        private bool _hoverNew;
        private bool _offerAuto;      // "Novo autoclique..." shows only where an auto-clicker fits
        private bool _offerNew;       // "Novo macro" shows only where a recording fits
        private string _empty = "";
        private int _openedY;         // where it was asked to open: above that, it grows upwards

        // 3.3: the same list chooses a flow on the Fluxos page (every row can
        // be opened there, even one without a main macro), the main macro and
        // the macro a reaction runs. Trocar keeps the defaults.
        public const string DefaultNewLabel = "Novo macro (o atual fica salvo)";
        public const string DefaultManageLabel = "Biblioteca de automações...";
        public string NewLabel = DefaultNewLabel;
        public string NewIcon = Icons.Record;
        public string ManageLabel = DefaultManageLabel;
        // 3.5: the second footer line, "Novo autoclique" by default; the flow's
        // "Passa para outro macro" makes it "Só olhar (nenhum macro)".
        public const string DefaultAutoLabel = "Novo autoclique";
        public string AutoLabel = DefaultAutoLabel;
        public string AutoIcon = Icons.Plus;
        public string ManageIcon = Icons.Folder;
        // 3.5: the two action lines on top, under the heading (the flow's
        // "Passa para": "Gravar um macro novo" and "Só olhar" first); the
        // Biblioteca stays at the foot.
        public bool ActionsOnTop;
        // 3.5.4: the Biblioteca's line at the foot (off in the windows over a
        // flow, which cannot go there).
        public bool OfferManage = true;
        public bool EveryRowUsable;
        public Func<LibraryEntry, string> SubOf;
        // 3.5.19: flows that hold their macros here without being chosen
        // here: every flow in the lists over a flow (none is chosen there),
        // and in Trocar the ones with no main macro yet. The flows among
        // Open's entries hold theirs too and are still chosen; one in both
        // counts once. Kept until changed.
        public IList<LibraryEntry> GroupFlows;
        // The flow shown open and on top: the one being edited (null: all shut).
        public string OpenFlow;
        // Paths put in a slot, newest first: the list's order (null: the
        // newest file first, as before).
        public IList<string> Recent;
        // Where the list may grow when a flow opens, in the parent's
        // coordinates: the part of it on screen (empty: the parent's client
        // area, for a list inside a window). Each Open clears it.
        internal Rectangle Room { get; set; }

        public event EventHandler<LibraryEntry> Picked;
        public event EventHandler ManageRequested;
        public event EventHandler AutoClickRequested;
        public event EventHandler NewMacroRequested;
        // Before a flow opens or shuts and the list changes height: whoever
        // is still unrolling it finishes first.
        public event EventHandler RowsChanging;

        private OutsideClick _watch;

        public MacroPicker()
        {
            SetStyle(ControlStyles.Selectable, true);   // so the wheel reaches it
            Visible = false;
            TabStop = false;
        }

        // A click anywhere else closes the list, the way a menu behaves.
        private class OutsideClick : IMessageFilter
        {
            private readonly MacroPicker _owner;
            public OutsideClick(MacroPicker owner) { _owner = owner; }

            public bool PreFilterMessage(ref Message m)
            {
                const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204,
                          WM_MBUTTONDOWN = 0x0207, WM_NCLBUTTONDOWN = 0x00A1;
                if (m.Msg != WM_LBUTTONDOWN && m.Msg != WM_RBUTTONDOWN &&
                    m.Msg != WM_MBUTTONDOWN && m.Msg != WM_NCLBUTTONDOWN) return false;
                if (_owner.IsHandleCreated && _owner.Visible &&
                    !_owner.RectangleToScreen(_owner.ClientRectangle).Contains(MousePosition))
                    _owner.Close();
                return false;   // only watching, never swallowing the click
            }
        }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Escape || k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End ||
                   k == Keys.Enter || k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        }

        // The keyboard walks the list and the footer: ↑/↓, Home/End, PgUp/PgDn
        // (rows that cannot go in the slot are skipped), Enter or Space
        // chooses, Esc closes. It was mouse only once open. 3.5.19: → opens a
        // flow's macros, ← shuts them (from one of them: back to its flow),
        // as in the Biblioteca.
        private const int NewItem = -10, AutoItem = -11, ManageItem = -12;
        private int _cursor = -1;
        private bool _keyboard;          // the cursor is shown once a key moved it
        // For the tests: the row's macro name, or "novo", "autoclique",
        // "biblioteca" for the footer, or "" before the first key.
        internal string KeyboardItem
        {
            get
            {
                if (_cursor == NewItem) return "novo";
                if (_cursor == AutoItem) return "autoclique";
                if (_cursor == ManageItem) return "biblioteca";
                return _cursor >= 0 && _cursor < _rows.Count ? _rows[_cursor].Entry.Name : "";
            }
        }
        internal int FirstVisibleRow { get { return _scroll; } }
        internal int KeyboardCursor { get { return _cursor; } }   // a row, or below 0 for the footer
        private bool CursorShown(int item) { return _keyboard && Focused && _cursor == item; }

        // A flow with macros of its own in this list: it opens.
        private static bool Expands(Row row) { return row.Parts != null && row.Parts.Count > 0; }

        private List<int> Stops()
        {
            var list = new List<int>();
            if (ActionsOnTop)
            {
                if (_offerNew) list.Add(NewItem);
                if (_offerAuto) list.Add(AutoItem);
            }
            // A flow that cannot be chosen still opens: the keyboard stops there.
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Enabled || Expands(_rows[i])) list.Add(i);
            if (!ActionsOnTop)
            {
                if (_offerNew) list.Add(NewItem);
                if (_offerAuto) list.Add(AutoItem);
            }
            if (OfferManage) list.Add(ManageItem);
            return list;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; base.OnKeyDown(e); return; }
            var stops = Stops();
            int at = stops.IndexOf(_cursor), to = at;
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Left)
            {
                var row = at >= 0 && _cursor >= 0 && _cursor < _rows.Count ? _rows[_cursor] : null;
                if (row != null && e.KeyCode == Keys.Right && Expands(row) && !row.Open) Toggle(row);
                else if (row != null && e.KeyCode == Keys.Left && row.Group != null) MoveCursor(_rows.IndexOf(row.Group));
                else if (row != null && e.KeyCode == Keys.Left && Expands(row) && row.Open) Toggle(row);
                e.Handled = true;
                base.OnKeyDown(e);
                return;
            }
            if (e.KeyCode == Keys.Down) to = at < 0 ? 0 : Math.Min(stops.Count - 1, at + 1);
            else if (e.KeyCode == Keys.Up) to = at < 0 ? 0 : Math.Max(0, at - 1);
            else if (e.KeyCode == Keys.Home) to = 0;
            else if (e.KeyCode == Keys.End) to = stops.Count - 1;
            else if (e.KeyCode == Keys.PageDown) to = at < 0 ? 0 : Math.Min(stops.Count - 1, at + _rowLimit);
            else if (e.KeyCode == Keys.PageUp) to = at < 0 ? 0 : Math.Max(0, at - _rowLimit);
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                if (!KeyRepeat && at >= 0) Choose(_cursor);
                base.OnKeyDown(e);
                return;
            }
            if (to != at && to >= 0 && to < stops.Count)
            {
                MoveCursor(stops[to]);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void MoveCursor(int item)
        {
            _cursor = item;
            _keyboard = true;
            if (_cursor >= 0) EnsureVisible(_cursor);
            Invalidate();
        }

        private void EnsureVisible(int i)
        {
            if (i < 0 || i >= _rows.Count) return;
            if (i < _scroll) _scroll = i;
            else if (i >= _scroll + _rowLimit) _scroll = i - _rowLimit + 1;
            _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, _rows.Count - _rowLimit)));
        }

        private void Choose(int item)
        {
            if (item == ManageItem) { Close(); if (ManageRequested != null) ManageRequested(this, EventArgs.Empty); return; }
            if (item == NewItem) { Close(); if (NewMacroRequested != null) NewMacroRequested(this, EventArgs.Empty); return; }
            if (item == AutoItem) { Close(); if (AutoClickRequested != null) AutoClickRequested(this, EventArgs.Empty); return; }
            if (item < 0 || item >= _rows.Count) return;
            var row = _rows[item];
            // A flow that cannot be chosen here opens or shuts instead.
            if (!row.Enabled) { if (Expands(row)) Toggle(row); return; }
            var entry = row.Entry;
            Close();
            if (Picked != null) Picked(this, entry);
        }

        // Where the focus goes back when the list closes (the button that
        // opened it), for whoever opened it with the keyboard.
        public Control ReturnFocus;

        // Tab took the focus to another control of the window: the list
        // closes, the way a drop-down does, instead of staying open under
        // the keyboard's new place. Switching to another window keeps it,
        // as before (the check runs once the focus has landed).
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    var f = FindForm();
                    if (!IsDisposed && Visible && !ContainsFocus && f != null && f.ContainsFocus) Close();
                });
            }
            catch (InvalidOperationException) { }   // the window is going away
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _watch != null) { Application.RemoveMessageFilter(_watch); _watch = null; }
            base.Dispose(disposing);
        }

        private int HeaderHeight { get { return S(string.IsNullOrEmpty(_hint) ? 30 : 62); } }
        // Footer: "Novo macro" and "Novo autoclique" (each only where it fits),
        // then "Gerenciar macros".
        private int ActionsHeight { get { return (_offerNew ? S(30) : 0) + (_offerAuto ? S(30) : 0); } }
        private int FooterHeight { get { return (OfferManage ? S(41) : 0) + (ActionsOnTop ? 0 : ActionsHeight); } }
        // Where the list begins: under the heading, and the actions when on top.
        private int ListTop { get { return HeaderHeight + (ActionsOnTop && ActionsHeight > 0 ? ActionsHeight + S(6) : 0); } }
        private int VisibleRows { get { return Math.Min(_rowLimit, Math.Max(1, _rows.Count)); } }
        private int ListHeight { get { return VisibleRows * RowHeight; } }
        private bool Scrolls { get { return _rows.Count > _rowLimit; } }
        // Everything but the rows: heading, actions, footer and margins.
        private int FixedHeight { get { return ListTop + 1 + FooterHeight + S(12); } }

        // Short viewports reduce the number of rows, not clip the footer or
        // its actions. Painting, wheel and keyboard all share this capacity.
        internal void FitHeight(int available)
        {
            int fixedHeight = FixedHeight;
            _rowLimit = Math.Max(1, Math.Min(MaxRows, (available - fixedHeight) / RowHeight));
            _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, _rows.Count - _rowLimit)));
            if (_cursor >= 0 && _cursor < _rows.Count)
                _scroll = _cursor < _scroll ? _cursor : _cursor >= _scroll + _rowLimit ? _cursor - _rowLimit + 1 : _scroll;
            Height = fixedHeight + ListHeight;
            Invalidate();
        }

        // Which macros belong in the slot being filled: "emulator" (recordings
        // on the emulator), "desktop" (recordings on the screen), "autoclick",
        // "mouse" (anything that drives the real mouse), or null for no rule.
        private static bool Fits(LibraryEntry e, string kind)
        {
            if (string.IsNullOrEmpty(kind)) return true;
            switch (kind)
            {
                case "autoclick": return e.IsAutoClick;
                case "mouse": return e.IsAutoClick || e.IsDesktop;
                case "desktop": return !e.IsAutoClick && e.IsDesktop;
                case "recording": return !e.IsAutoClick && !e.IsFlow;
                default: return !e.IsAutoClick && !e.IsDesktop;
            }
        }

        // `blockedPath` is the macro already loaded in the other slot.
        internal Func<LibraryEntry, string> EntryUnavailable;

        public void Open(IList<LibraryEntry> all, string requiredKind, string currentPath, string blockedPath,
                         string headline, Point topRight, bool offerNewMacro, bool offerAutoClick)
        {
            _rows.Clear();
            _top.Clear();
            _headline = headline ?? "";
            _currentPath = currentPath ?? "";
            _hover = -1;
            _hoverToggle = false;
            _scroll = 0;
            _cursor = -1;
            _keyboard = false;
            _hoverManage = false;
            _hoverAuto = false;
            _hoverNew = false;
            _offerAuto = offerAutoClick;
            _offerNew = offerNewMacro;
            _openedY = topRight.Y;
            Room = Rectangle.Empty;
            // One list, one kind: mixing the three modes was what made the
            // list feel disorganised.
            _empty = requiredKind == "autoclick" ? "Nenhum autoclique salvo ainda."
                   : requiredKind == "emulator" ? "Nenhum macro do emulador ainda."
                   : requiredKind == "desktop" || requiredKind == "mouse" ? "Nenhum macro da tela do PC ainda."
                   : "Nenhuma automação salva ainda.";

            var listed = new List<Row>();
            foreach (var e in all)
            {
                // A flow is blocked by its main macro: that file is what runs.
                bool blocked = Same(e.IsFlow ? e.FlowMain : e.Path, blockedPath);
                if (!Fits(e, requiredKind) && !blocked) continue;
                var row = new Row { Entry = e, Enabled = true, Sub = SubOf != null ? SubOf(e) : e.Summary() };
                if (EveryRowUsable) { }
                else if (!e.Usable)
                {
                    row.Enabled = false;
                    row.Sub = e.Broken ? e.Summary()
                            : e.IsFlow ? "fluxo · falta o macro principal (página Fluxos)"
                            : e.IsAutoClick ? "autoclique inválido · configure novamente"
                            : "sem passos · não pode ser usado";
                }
                else if (blocked)
                {
                    row.Enabled = false;
                    row.Sub = e.WhereLabel + (e.IsFlow ? " · o macro principal já está na outra vaga" : " · já está na outra vaga");
                }
                if (row.Enabled && EntryUnavailable != null)
                {
                    string reason = EntryUnavailable(e);
                    if (!string.IsNullOrEmpty(reason)) { row.Enabled = false; row.Sub = reason; }
                }
                listed.Add(row);
            }
            Organise(listed);
            Flatten();

            // The hint only earns its space where the rule is not obvious: in
            // the second slot, where the other macro decides what fits here.
            _hint = "";
            if (!string.IsNullOrEmpty(blockedPath))
                _hint = requiredKind == "emulator"
                    ? "A outra vaga usa o mouse do PC, então aqui só entram macros do emulador."
                    : "A outra vaga usa o emulador, então aqui só entram automações da tela do PC.";

            Width = S(300);
            _rowLimit = MaxRows;
            Height = FixedHeight + (_rows.Count == 0 ? RowHeight : ListHeight);
            Location = new Point(Math.Max(S(6), topRight.X - Width), topRight.Y);
            Visible = true;
            BringToFront();
            // Once, however many times the list opens: reopened while open, the
            // filter was added a second time and one copy stayed after Close.
            if (_watch == null) _watch = new OutsideClick(this);
            else Application.RemoveMessageFilter(_watch);
            Application.AddMessageFilter(_watch);
            Focus();
            Invalidate();
        }

        // 3.5.19: as in the Biblioteca, a flow holds its macros. Each macro a
        // flow of this list uses goes under it (in the flow's own order, the
        // main first), the others stay on top; nothing is hidden, under a
        // shut flow is one click away. On top as well: the one chosen now
        // (unless under the flow already open) and one the Biblioteca was
        // told to show in Macros too. A macro is known as the flow's by its
        // use, not by being recorded there: older macros were never marked.
        private void Organise(List<Row> listed)
        {
            var byFile = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            var groups = new List<Row>();
            foreach (var row in listed)
            {
                if (row.Entry.IsFlow) { groups.Add(row); continue; }
                string file = FileOf(row.Entry.Path);
                if (file.Length > 0 && !byFile.ContainsKey(file)) byFile[file] = row;
            }
            if (GroupFlows != null)
                foreach (var f in GroupFlows)
                    if (f != null && f.IsFlow && !f.Broken && !groups.Exists(g => Same(g.Entry.Path, f.Path)))
                        groups.Add(new Row { Entry = f, Heading = true });

            var held = new HashSet<Row>();
            Row open = null;
            foreach (var g in groups)
            {
                g.Parts = new List<Row>();
                string main = FileOf(g.Entry.FlowMain);
                if (g.Entry.FlowMacros != null)
                    foreach (var file in g.Entry.FlowMacros)
                    {
                        Row m;
                        if (string.IsNullOrEmpty(file) || !byFile.TryGetValue(file, out m) || g.Parts.Exists(p => p.Entry == m.Entry)) continue;
                        g.Parts.Add(new Row
                        {
                            Entry = m.Entry, Enabled = m.Enabled, Sub = m.Sub, Group = g,
                            Tag = string.Equals(file, main, StringComparison.OrdinalIgnoreCase) ? "principal" : ""
                        });
                        held.Add(m);
                    }
                if (g.Heading && g.Parts.Count == 0) continue;   // nothing of it here
                if (Expands(g) && (g.Heading || (g.Enabled && SubOf == null))) g.Sub = GroupSub(g);
                if (Expands(g) && open == null && Same(g.Entry.Path, OpenFlow)) { g.Open = true; open = g; }
                _top.Add(g);
            }
            foreach (var row in listed)
            {
                if (row.Entry.IsFlow) continue;
                bool chosen = Same(row.Entry.Path, _currentPath) && (open == null || !open.Parts.Exists(p => p.Entry == row.Entry));
                bool shownInMacros = !string.IsNullOrEmpty(row.Entry.OriginFlowPath) && row.Entry.VisibleInMacros;
                if (!held.Contains(row) || chosen || shownInMacros) _top.Add(row);
            }

            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (Recent != null)
                for (int i = 0; i < Recent.Count; i++)
                    if (!string.IsNullOrEmpty(Recent[i]) && !rank.ContainsKey(Recent[i])) rank[Recent[i]] = i;
            _top.Sort(delegate(Row a, Row b)
            {
                // Usable ones (and the flows that only open) first; the greyed
                // ones stay visible underneath so the rule is legible instead
                // of the list looking empty.
                bool la = a.Enabled || a.Heading, lb = b.Enabled || b.Heading;
                if (la != lb) return la ? -1 : 1;
                // What the slot has now, then the flow open from the start.
                bool ca = a.Enabled && Same(a.Entry.Path, _currentPath), cb = b.Enabled && Same(b.Entry.Path, _currentPath);
                if (ca != cb) return ca ? -1 : 1;
                if (a.Open != b.Open) return a.Open ? -1 : 1;
                // The flows come after the macros, together.
                if (a.Entry.IsFlow != b.Entry.IsFlow) return a.Entry.IsFlow ? 1 : -1;
                // 3.5.19: what went into a slot last, then the newest file.
                int ra = RankOf(rank, a.Entry), rb = RankOf(rank, b.Entry);
                if (ra != rb) return ra.CompareTo(rb);
                int saved = b.Entry.Saved.CompareTo(a.Entry.Saved);
                return saved != 0 ? saved : string.Compare(a.Entry.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int RankOf(Dictionary<string, int> rank, LibraryEntry e)
        {
            int at;
            return rank.TryGetValue(e.Path ?? "", out at) ? at : int.MaxValue;
        }

        private static string FileOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return System.IO.Path.GetFileName(path); }
            catch (ArgumentException) { return ""; }
        }

        // "Roblox · fluxo · 8 macros · ontem": what a flow holds in this list
        // (one with no main macro yet says so: that is why it only opens).
        private string GroupSub(Row g)
        {
            var e = g.Entry;
            int n = g.Parts.Count;
            bool editing = Same(e.Path, OpenFlow);
            string what = editing ? "este fluxo" : string.IsNullOrEmpty(e.FlowMain) ? "fluxo sem principal" : "fluxo";
            return (string.IsNullOrEmpty(e.Target) ? "" : e.WhereLabel + " · ") + what + " · " +
                   n + (n == 1 ? " macro" : " macros") + (editing ? "" : " · " + e.WhenLabel());
        }

        // The rows as shown: each open flow's macros right under it.
        private void Flatten()
        {
            _rows.Clear();
            foreach (var row in _top)
            {
                _rows.Add(row);
                if (row.Open && Expands(row)) _rows.AddRange(row.Parts);
            }
        }

        // 3.5.19: › opens a flow's macros under it, ⌄ shuts them. The list
        // grows (or shrinks) with them, the edge it opened from staying put,
        // and the flow's macros come into view as far as they fit.
        private void Toggle(Row row)
        {
            if (!Expands(row)) return;
            if (RowsChanging != null) RowsChanging(this, EventArgs.Empty);
            var keep = _cursor >= 0 && _cursor < _rows.Count ? _rows[_cursor] : null;
            row.Open = !row.Open;
            // Shut while the cursor was on one of its macros: back to the flow.
            if (!row.Open && keep != null && keep.Group == row) keep = row;
            Flatten();
            if (keep != null) _cursor = _rows.IndexOf(keep);
            Regrow();
            int at = _rows.IndexOf(row);
            if (row.Open) EnsureVisible(at + row.Parts.Count);
            EnsureVisible(at);
            if (IsHandleCreated) HoverAt(PointToClient(MousePosition));
            Invalidate();
        }

        // As tall as its rows now (up to its row limit), inside its room: it
        // grows down from under its button, up from over it.
        private void Regrow()
        {
            var room = RoomNow();
            int fixedHeight = FixedHeight;
            _rowLimit = Math.Max(1, Math.Min(_rowLimit, (room.Height - fixedHeight) / RowHeight));
            int height = fixedHeight + (_rows.Count == 0 ? RowHeight : ListHeight);
            if (height == Height) return;
            bool up = Top < _openedY;
            int bottom = Bottom;
            Height = height;
            if (up) Top = bottom - height;
            if (Bottom > room.Bottom) Top = room.Bottom - height;
            if (Top < room.Top) Top = room.Top;
        }

        // Unset, the parent's client area with the 8 px the lists inside a
        // window keep from its edges (MacroField.Show).
        private Rectangle RoomNow()
        {
            if (!Room.IsEmpty) return Room;
            var p = Parent;
            if (p == null) return Bounds;
            return new Rectangle(S(8), S(8), Math.Max(1, p.ClientSize.Width - S(16)), Math.Max(1, p.ClientSize.Height - S(16)));
        }

        public void Close()
        {
            if (!Visible) return;
            // Hidden while it had the focus, WinForms hands the focus to the
            // next control in line, somewhere else in the window. Closed with
            // the window behind (a key pressed in the game), the window gave
            // it back to the hidden list: nothing. It goes back to Trocar.
            bool hadFocus = KeyboardFocus.IsIn(this);
            Visible = false;
            if (_watch != null) Application.RemoveMessageFilter(_watch);
            if (hadFocus && ReturnFocus != null && ReturnFocus.CanSelect) ReturnFocus.Select();
            if (Closed != null) Closed(this, EventArgs.Empty);
        }

        public event EventHandler Closed;

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
                   string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // --- for the tests ---------------------------------------------------

        // The rows as shown, top to bottom: a flow that opens says › (shut)
        // or ⌄ (open) after its name; its macros come indented by two spaces,
        // the main one with "[principal]"; a row that cannot be chosen ends
        // in " (cinza)".
        internal List<string> ShownForTests
        {
            get
            {
                var list = new List<string>();
                foreach (var r in _rows)
                    list.Add((r.Group != null ? "  " : "") + r.Entry.Name + (Expands(r) ? (r.Open ? " ⌄" : " ›") : "") +
                             (r.Tag.Length > 0 ? " [" + r.Tag + "]" : "") + (r.Enabled || r.Heading ? "" : " (cinza)"));
                return list;
            }
        }

        // The second line of row `index` as shown.
        internal string SubForTests(int index) { return index >= 0 && index < _rows.Count ? _rows[index].Sub : null; }

        // Where a click opens or shuts the flow named so (empty: not on screen).
        internal Rectangle ToggleZoneForTests(string flowName)
        {
            for (int i = 0; i < _rows.Count; i++)
                if (Expands(_rows[i]) && _rows[i].Entry.Name == flowName) return ToggleZone(i);
            return Rectangle.Empty;
        }

        // The whole row named so, as on screen (a flow's macro: `part`).
        internal Rectangle RowBoundsForTests(string name, bool part)
        {
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].Entry.Name == name && (_rows[i].Group != null) == part) return RowRect(i);
            return Rectangle.Empty;
        }

        // --- interaction ---------------------------------------------------

        private Rectangle ListRect
        {
            get { return new Rectangle(0, ListTop, Width, _rows.Count == 0 ? RowHeight : ListHeight); }
        }

        private int ListWidth { get { return Scrolls ? Width - S(10) : Width; } }

        // Row `i` on screen (empty when scrolled away).
        private Rectangle RowRect(int i)
        {
            int k = i - _scroll;
            if (i < 0 || i >= _rows.Count || k < 0 || k >= VisibleRows) return Rectangle.Empty;
            return new Rectangle(0, ListTop + k * RowHeight, ListWidth, RowHeight);
        }

        // The end of a flow's row: › there opens it; the rest of the row
        // chooses the flow, where it can be chosen.
        private Rectangle ToggleZone(int i)
        {
            var r = RowRect(i);
            return r.IsEmpty || !Expands(_rows[i]) ? Rectangle.Empty : new Rectangle(r.Right - S(40), r.Top, S(40), r.Height);
        }

        // The footer, top to bottom: "Novo macro", "Novo autoclique" (when
        // offered), "Gerenciar macros". The new-macro entry is the answer to
        // "how do I record another one without losing this one".
        private int FooterTop { get { return Height - S(6) - FooterHeight; } }

        private Rectangle NewRect
        {
            get { return _offerNew ? new Rectangle(0, ActionsOnTop ? HeaderHeight : FooterTop, Width, S(30)) : Rectangle.Empty; }
        }

        private Rectangle AutoRect
        {
            get { return _offerAuto ? new Rectangle(0, (ActionsOnTop ? HeaderHeight : FooterTop) + (_offerNew ? S(30) : 0), Width, S(30)) : Rectangle.Empty; }
        }

        private Rectangle ManageRect
        {
            get { return OfferManage ? new Rectangle(0, Height - S(6) - S(41), Width, S(41)) : Rectangle.Empty; }
        }

        private int RowAt(Point p)
        {
            var list = ListRect;
            if (!list.Contains(p) || _rows.Count == 0) return -1;
            int i = _scroll + (p.Y - list.Top) / RowHeight;
            return i >= 0 && i < _rows.Count ? i : -1;
        }

        // The row under the pointer, and whether it is on that row's ›.
        private void HoverAt(Point p)
        {
            _hover = RowAt(p);
            _hoverToggle = _hover >= 0 && ToggleZone(_hover).Contains(p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int was = _hover;
            bool wasToggle = _hoverToggle;
            HoverAt(e.Location);
            bool m = ManageRect.Contains(e.Location);
            bool a = AutoRect.Contains(e.Location);
            bool nw = NewRect.Contains(e.Location);
            if (_hover != was || _hoverToggle != wasToggle || m != _hoverManage || a != _hoverAuto || nw != _hoverNew)
            { _hoverManage = m; _hoverAuto = a; _hoverNew = nw; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1; _hoverToggle = false; _hoverManage = false; _hoverAuto = false; _hoverNew = false; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // These rows are primary actions, not context-menu commands.
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            if (ManageRect.Contains(e.Location))
            {
                Close();
                if (ManageRequested != null) ManageRequested(this, EventArgs.Empty);
                return;
            }
            if (NewRect.Contains(e.Location))
            {
                Close();
                if (NewMacroRequested != null) NewMacroRequested(this, EventArgs.Empty);
                return;
            }
            if (AutoRect.Contains(e.Location))
            {
                Close();
                if (AutoClickRequested != null) AutoClickRequested(this, EventArgs.Empty);
                return;
            }
            int i = RowAt(e.Location);
            if (i >= 0)
            {
                var row = _rows[i];
                // A flow's ›, or a flow that cannot be chosen here: it opens or shuts.
                if (Expands(row) && (!row.Enabled || ToggleZone(i).Contains(e.Location))) Toggle(row);
                else if (row.Enabled)
                {
                    var entry = row.Entry;
                    Close();
                    if (Picked != null) Picked(this, entry);
                }
            }
            base.OnMouseDown(e);
        }

        private int _wheelRest;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Scrolls) return;
            int max = _rows.Count - _rowLimit;
            _scroll = Math.Max(0, Math.Min(max, _scroll - Wheel.Notches(ref _wheelRest, e.Delta)));
            HoverAt(PointToClient(MousePosition));
            Invalidate();
        }

        // --- paint ---------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var all = new Rectangle(0, 0, Width - 1, Height - 1);
            var back = Theme.Blend(T.Surface, T.Background, 0.35);
            Draw.FillRounded(g, all, 10, back);
            Draw.StrokeRounded(g, all, 10, Theme.Blend(T.Border, T.Text, 0.15), 1f);

            int pad = S(12);
            Draw.Text(g, _headline.ToUpperInvariant(), Fonts.Eyebrow, T.Muted,
                new Rectangle(pad, S(8), Width - pad * 2, S(14)), ContentAlignment.MiddleLeft, 0.6f, false);
            if (!string.IsNullOrEmpty(_hint))
                Draw.Text(g, _hint, Fonts.Small, T.Muted,
                    new Rectangle(pad, S(23), Width - pad * 2, S(38)), ContentAlignment.TopLeft, 0f, true);

            if (_rows.Count == 0)
            {
                Draw.Text(g, _empty, Fonts.Body, T.Muted,
                    new Rectangle(pad, ListTop, Width - pad * 2, RowHeight), ContentAlignment.MiddleLeft, 0f, true);
            }
            else
            {
                for (int k = 0; k < VisibleRows; k++)
                {
                    int i = _scroll + k;
                    if (i >= _rows.Count) break;
                    PaintRow(g, i, RowRect(i), pad);
                }

                if (Scrolls)
                {
                    var track = new Rectangle(Width - S(8), ListTop + S(4), S(4), ListHeight - S(8));
                    Draw.FillRounded(g, track, 2, Theme.Blend(T.Background, T.Surface, 0.5));
                    int thumbH = Math.Max(S(20), track.Height * _rowLimit / _rows.Count);
                    int span = track.Height - thumbH;
                    int y = track.Top + (int)Math.Round(span * (_scroll / (double)Math.Max(1, _rows.Count - _rowLimit)));
                    Draw.FillRounded(g, new Rectangle(track.X, y, track.Width, thumbH), 2, Theme.Blend(T.Border, T.Text, 0.15));
                }
            }

            int divY = ListTop + (_rows.Count == 0 ? RowHeight : ListHeight) + S(5);
            using (var p = new Pen(T.Divider))
            {
                if (FooterHeight > 0) g.DrawLine(p, S(8), divY, Width - S(8), divY);
                // The actions on top are parted from the list too.
                if (ActionsOnTop && ActionsHeight > 0) g.DrawLine(p, S(8), ListTop - S(3), Width - S(8), ListTop - S(3));
            }

            int ic = S(16);
            if (_offerNew)
            {
                var nr = NewRect;
                if (_hoverNew) using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, new Rectangle(S(4), nr.Top + S(2), Width - S(8), nr.Height - S(4)));
                if (CursorShown(NewItem)) Draw.StrokeRounded(g, new Rectangle(S(4), nr.Top + S(2), Width - S(9), nr.Height - S(5)), S(6), Color.FromArgb(200, T.Accent), 1.5f);
                Icons.Paint(g, NewIcon, new Rectangle(pad, nr.Top + (nr.Height - ic) / 2, ic, ic), T.Muted);
                Draw.Text(g, NewLabel, Fonts.Body, T.TextSecondary,
                    new Rectangle(S(36), nr.Top, Width - S(48), nr.Height), ContentAlignment.MiddleLeft);
            }
            if (_offerAuto)
            {
                var ar = AutoRect;
                if (_hoverAuto) using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, new Rectangle(S(4), ar.Top + S(2), Width - S(8), ar.Height - S(4)));
                if (CursorShown(AutoItem)) Draw.StrokeRounded(g, new Rectangle(S(4), ar.Top + S(2), Width - S(9), ar.Height - S(5)), S(6), Color.FromArgb(200, T.Accent), 1.5f);
                Icons.Paint(g, AutoIcon, new Rectangle(pad, ar.Top + (ar.Height - ic) / 2, ic, ic), T.Muted);
                Draw.Text(g, AutoLabel, Fonts.Body, T.TextSecondary,
                    new Rectangle(S(36), ar.Top, Width - S(48), ar.Height), ContentAlignment.MiddleLeft);
            }

            if (OfferManage)
            {
                var mr = ManageRect;
                if (_hoverManage) using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, new Rectangle(S(4), mr.Top + S(3), Width - S(8), mr.Height - S(8)));
                if (CursorShown(ManageItem)) Draw.StrokeRounded(g, new Rectangle(S(4), mr.Top + S(3), Width - S(9), mr.Height - S(9)), S(6), Color.FromArgb(200, T.Accent), 1.5f);
                Icons.Paint(g, ManageIcon, new Rectangle(pad, mr.Top + (mr.Height - ic) / 2 - S(2), ic, ic), T.Muted);
                Draw.Text(g, ManageLabel, Fonts.Body, T.TextSecondary,
                    new Rectangle(S(36), mr.Top, Width - S(48), mr.Height - S(5)), ContentAlignment.MiddleLeft);
            }

            base.OnPaint(e);
        }

        private void PaintRow(Graphics g, int i, Rectangle r, int pad)
        {
            var row = _rows[i];
            bool part = row.Group != null, opens = Expands(row);
            // 3.5.19: a flow's macros on a shade of their own under it, a
            // thread from the flow down to each, as in the Biblioteca.
            if (part) using (var b = new SolidBrush(Color.FromArgb(T.IsDark ? 46 : 14, 0, 0, 0))) g.FillRectangle(b, r);
            if (row.Enabled && Same(row.Entry.Path, _currentPath))
                using (var b = new SolidBrush(Color.FromArgb(34, T.Accent))) g.FillRectangle(b, r);
            else if ((row.Enabled || opens) && i == _hover && !_hoverToggle)
                using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, r);
            if (CursorShown(i))
                Draw.StrokeRounded(g, new Rectangle(S(3), r.Top + S(2), r.Width - S(7), r.Height - S(5)), S(6), Color.FromArgb(200, T.Accent), 1.5f);

            int x = pad;
            if (part)
            {
                int thread = S(18), mid = r.Top + r.Height / 2;
                x = S(32);
                bool last = i + 1 >= _rows.Count || _rows[i + 1].Group != row.Group;
                using (var p = new Pen(Theme.Blend(T.Border, T.Text, 0.15)))
                {
                    g.DrawLine(p, thread, r.Top, thread, last ? mid : r.Bottom);
                    g.DrawLine(p, thread, mid, x - S(6), mid);
                }
            }
            int right = r.Right - pad;
            if (opens)
            {
                // › shut, ⌄ open, at its end; the pointer on it lights it alone.
                var zone = new Rectangle(r.Right - S(36), r.Top + S(7), S(30), r.Height - S(14));
                if (i == _hover && _hoverToggle) Draw.FillRounded(g, zone, S(6), T.SurfaceHover);
                int c = S(14);
                Icons.Paint(g, row.Open ? Icons.Down : Icons.Right, new Rectangle(zone.X + (zone.Width - c) / 2, zone.Y + (zone.Height - c) / 2, c, c),
                            i == _hover && _hoverToggle ? T.Text : T.Muted);
                right = zone.Left - S(4);
            }
            int nameRight = right;
            if (row.Tag.Length > 0)
            {
                int tagW = Draw.MeasureText(row.Tag, Fonts.Small, 0f).Width + S(14);
                var tb = new Rectangle(right - tagW, r.Top + S(4), tagW, S(18));
                Draw.StrokeRounded(g, tb, tb.Height / 2, T.Border, 1f);
                Draw.Text(g, row.Tag, Fonts.Small, T.Muted, tb, ContentAlignment.MiddleCenter);
                nameRight = tb.Left - S(6);
            }

            bool lit = row.Enabled || row.Heading;
            var nameColor = lit ? T.Text : Theme.Blend(T.Muted, T.Background, 0.35);
            var subColor = lit ? T.Muted : Theme.Blend(T.Muted, T.Background, 0.5);
            Draw.Text(g, row.Entry.Name, Fonts.Control, nameColor,
                new Rectangle(x, r.Top + S(5), Math.Max(1, nameRight - x), S(16)), ContentAlignment.MiddleLeft);
            // The game's icon opens the second line, right before its name.
            int sx = x;
            var icon = row.Entry.Icon;
            if (icon != null)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                var box = new Rectangle(x, r.Top + S(23), S(14), S(14));
                if (!lit)
                {
                    using (var ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        var cm = new System.Drawing.Imaging.ColorMatrix(); cm.Matrix33 = 0.4f;
                        ia.SetColorMatrix(cm);
                        g.DrawImage(icon, box, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else g.DrawImage(icon, box);
                sx = x + S(18);
            }
            Draw.Text(g, row.Sub ?? "", Fonts.Small, subColor,
                new Rectangle(sx, r.Top + S(22), Math.Max(1, right - sx), S(15)), ContentAlignment.MiddleLeft);
        }
    }
}
