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
        }

        public const int MaxRows = 5;
        private int _rowLimit = MaxRows;

        // Design pixels scaled for the display, like the rest of the window:
        // this control is sized at runtime, after WinForms did its own pass.
        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        private int RowHeight { get { return S(44); } }

        private readonly List<Row> _rows = new List<Row>();
        private string _headline = "";
        private string _hint = "";
        private string _currentPath = "";
        private int _hover = -1;
        private int _scroll;          // first visible row
        private bool _hoverManage;
        private bool _hoverAuto;
        private bool _hoverNew;
        private bool _offerAuto;      // "Novo autoclique..." shows only where an auto-clicker fits
        private bool _offerNew;       // "Novo macro" shows only where a recording fits
        private string _empty = "";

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

        public event EventHandler<LibraryEntry> Picked;
        public event EventHandler ManageRequested;
        public event EventHandler AutoClickRequested;
        public event EventHandler NewMacroRequested;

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
                   k == Keys.Enter || base.IsInputKey(k);
        }

        // The keyboard walks the list and the footer: ↑/↓, Home/End, PgUp/PgDn
        // (rows that cannot go in the slot are skipped), Enter or Space
        // chooses, Esc closes. It was mouse only once open.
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

        private List<int> Stops()
        {
            var list = new List<int>();
            if (ActionsOnTop)
            {
                if (_offerNew) list.Add(NewItem);
                if (_offerAuto) list.Add(AutoItem);
            }
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Enabled) list.Add(i);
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
                _cursor = stops[to];
                _keyboard = true;
                if (_cursor >= 0)
                {
                    if (_cursor < _scroll) _scroll = _cursor;
                    else if (_cursor >= _scroll + _rowLimit) _scroll = _cursor - _rowLimit + 1;
                }
                Invalidate();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void Choose(int item)
        {
            if (item == ManageItem) { Close(); if (ManageRequested != null) ManageRequested(this, EventArgs.Empty); return; }
            if (item == NewItem) { Close(); if (NewMacroRequested != null) NewMacroRequested(this, EventArgs.Empty); return; }
            if (item == AutoItem) { Close(); if (AutoClickRequested != null) AutoClickRequested(this, EventArgs.Empty); return; }
            if (item < 0 || item >= _rows.Count || !_rows[item].Enabled) return;
            var entry = _rows[item].Entry;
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

        // Short viewports reduce the number of rows, not clip the footer or
        // its actions. Painting, wheel and keyboard all share this capacity.
        internal void FitHeight(int available)
        {
            int fixedHeight = ListTop + 1 + FooterHeight + S(12);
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
        public void Open(IList<LibraryEntry> all, string requiredKind, string currentPath, string blockedPath,
                         string headline, Point topRight, bool offerNewMacro, bool offerAutoClick)
        {
            _rows.Clear();
            _headline = headline ?? "";
            _currentPath = currentPath ?? "";
            _hover = -1;
            _scroll = 0;
            _cursor = -1;
            _keyboard = false;
            _hoverManage = false;
            _hoverAuto = false;
            _hoverNew = false;
            _offerAuto = offerAutoClick;
            _offerNew = offerNewMacro;
            // One list, one kind: mixing the three modes was what made the
            // list feel disorganised.
            _empty = requiredKind == "autoclick" ? "Nenhum autoclique salvo ainda."
                   : requiredKind == "emulator" ? "Nenhum macro do emulador ainda."
                   : requiredKind == "desktop" || requiredKind == "mouse" ? "Nenhum macro da tela do PC ainda."
                   : "Nenhuma automação salva ainda.";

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
                _rows.Add(row);
            }

            // Usable ones first; the greyed ones stay visible underneath so the
            // rule is legible instead of the list looking empty. The flows come
            // after the macros, together.
            _rows.Sort(delegate(Row a, Row b)
            {
                if (a.Enabled != b.Enabled) return a.Enabled ? -1 : 1;
                if (a.Entry.IsFlow != b.Entry.IsFlow) return a.Entry.IsFlow ? 1 : -1;
                return b.Entry.Saved.CompareTo(a.Entry.Saved);
            });

            // The hint only earns its space where the rule is not obvious: in
            // the second slot, where the other macro decides what fits here.
            _hint = "";
            if (!string.IsNullOrEmpty(blockedPath))
                _hint = requiredKind == "emulator"
                    ? "A outra vaga usa o mouse do PC, então aqui só entram macros do emulador."
                    : "A outra vaga usa o emulador, então aqui só entram automações da tela do PC.";

            Width = S(300);
            _rowLimit = MaxRows;
            Height = ListTop + (_rows.Count == 0 ? RowHeight : ListHeight) + 1 + FooterHeight + S(12);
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

        // --- interaction ---------------------------------------------------

        private Rectangle ListRect
        {
            get { return new Rectangle(0, ListTop, Width, _rows.Count == 0 ? RowHeight : ListHeight); }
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = RowAt(e.Location);
            bool m = ManageRect.Contains(e.Location);
            bool a = AutoRect.Contains(e.Location);
            bool nw = NewRect.Contains(e.Location);
            if (h != _hover || m != _hoverManage || a != _hoverAuto || nw != _hoverNew)
            { _hover = h; _hoverManage = m; _hoverAuto = a; _hoverNew = nw; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1; _hoverManage = false; _hoverAuto = false; _hoverNew = false; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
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
            if (i >= 0 && _rows[i].Enabled)
            {
                var entry = _rows[i].Entry;
                Close();
                if (Picked != null) Picked(this, entry);
            }
            base.OnMouseDown(e);
        }

        private int _wheelRest;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Scrolls) return;
            int max = _rows.Count - _rowLimit;
            _scroll = Math.Max(0, Math.Min(max, _scroll - Wheel.Notches(ref _wheelRest, e.Delta)));
            _hover = RowAt(PointToClient(MousePosition));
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
                int top = ListTop;
                int listW = Scrolls ? Width - S(10) : Width;
                for (int k = 0; k < VisibleRows; k++)
                {
                    int i = _scroll + k;
                    if (i >= _rows.Count) break;
                    var row = _rows[i];
                    var r = new Rectangle(0, top + k * RowHeight, listW, RowHeight);

                    if (row.Enabled && Same(row.Entry.Path, _currentPath))
                        using (var b = new SolidBrush(Color.FromArgb(34, T.Accent))) g.FillRectangle(b, r);
                    else if (row.Enabled && i == _hover)
                        using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, r);
                    if (CursorShown(i))
                        Draw.StrokeRounded(g, new Rectangle(S(3), r.Top + S(2), listW - S(7), r.Height - S(5)), S(6), Color.FromArgb(200, T.Accent), 1.5f);

                    var nameColor = row.Enabled ? T.Text : Theme.Blend(T.Muted, T.Background, 0.35);
                    var subColor = row.Enabled ? T.Muted : Theme.Blend(T.Muted, T.Background, 0.5);
                    Draw.Text(g, row.Entry.Name, Fonts.Control, nameColor,
                        new Rectangle(pad, r.Top + S(5), listW - pad * 2, S(16)), ContentAlignment.MiddleLeft);
                    // The game's icon opens the second line, right before its name.
                    int sx = pad;
                    var icon = row.Entry.Icon;
                    if (icon != null)
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        var box = new Rectangle(pad, r.Top + S(23), S(14), S(14));
                        if (!row.Enabled)
                        {
                            using (var ia = new System.Drawing.Imaging.ImageAttributes())
                            {
                                var cm = new System.Drawing.Imaging.ColorMatrix(); cm.Matrix33 = 0.4f;
                                ia.SetColorMatrix(cm);
                                g.DrawImage(icon, box, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, ia);
                            }
                        }
                        else g.DrawImage(icon, box);
                        sx = S(30);
                    }
                    Draw.Text(g, row.Sub, Fonts.Small, subColor,
                        new Rectangle(sx, r.Top + S(22), listW - sx - pad, S(15)), ContentAlignment.MiddleLeft);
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
    }
}
