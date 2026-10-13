using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.5.4: the box where a reaction's macro is chosen (the Avançado, and the
    // Ação step of the recording's window and of the capture). A click opens
    // the list of Trocar (the game's icon, the name, "Roblox · 36 passos ·
    // hoje"; "Gravar um macro novo" on top where a recording fits) inside its
    // window, not a menu of bare names. To the rest of the window it is the
    // Dropdown it was: its items are "(escolha o macro)", then "Gravar um macro
    // novo" when offered, then the macros in the order given.
    public class MacroField : Dropdown, ICutCheck
    {
        public const string NoneItem = "(escolha o macro)";
        public const string RecordItem = "Gravar um macro novo";

        private readonly MacroPicker _picker = new MacroPicker();
        private List<LibraryEntry> _entries = new List<LibraryEntry>();
        private bool _record;
        public string Headline = "Macro que a reação roda";
        // 3.5.19: the flow these windows are over: its macros open under it,
        // on top, and every other flow holds its own (shut).
        public string FlowPath;
        // A window shorter than the list (the bar over the game) grows while it
        // is open: it is asked for this height, and hears when it closes.
        public event Action<int> NeedsHeight;
        public event EventHandler ListClosed;

        public MacroField()
        {
            _picker.NewLabel = RecordItem;
            _picker.NewIcon = Icons.Record;
            _picker.ActionsOnTop = true;
            _picker.OfferManage = false;   // the Biblioteca is not reachable from these windows
            _picker.ReturnFocus = this;
            _picker.Picked += delegate(object s, LibraryEntry e)
            {
                int i = _entries.IndexOf(e);
                if (i >= 0) SelectedIndex = i + First;
            };
            _picker.NewMacroRequested += delegate { if (_record) SelectedIndex = 1; };
            _picker.Closed += delegate { if (ListClosed != null) ListClosed(this, EventArgs.Empty); };
        }

        private int Px(int v) { return Dp.Of(this, v); }
        private int First { get { return _record ? 2 : 1; } }

        // The macros it offers, and whether a new recording is one of the
        // choices. The choice goes back to none.
        public void SetMacros(List<LibraryEntry> macros, bool offerRecord)
        {
            _entries = new List<LibraryEntry>(macros ?? new List<LibraryEntry>());
            _record = offerRecord;
            var items = new List<string> { NoneItem };
            if (offerRecord) items.Add(RecordItem);
            foreach (var m in _entries) items.Add(m.Name);
            SetItems(items.ToArray());
        }

        public LibraryEntry Chosen
        {
            get { int k = SelectedIndex - First; return k >= 0 && k < _entries.Count ? _entries[k] : null; }
        }
        public bool RecordChosen { get { return _record && SelectedIndex == 1; } }

        // For the tests.
        internal MacroPicker Picker { get { return _picker; } }
        internal bool ListOpen { get { return _picker.Visible; } }
        internal void CloseList() { if (!_picker.IsDisposed) _picker.Close(); }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            _picker.ApplyTheme(t);   // it joins the window only when it opens
        }

        // The list, never the plain menu (the keyboard's Enter, Space, F4 and
        // Alt+↓ come here too).
        protected override void OnClick(EventArgs e)
        {
            Focus();
            OpenList();
        }

        internal void OpenList()
        {
            var chosen = Chosen;
            GroupUnder(_picker, FlowPath);
            Show(_picker, this, _entries, null, chosen != null ? chosen.Path : null, Headline, _record, NeedsHeight);
        }

        // 3.5.19: the lists over a flow group the macros under their flows,
        // this one open; with no flow (none saved yet), as before.
        internal static void GroupUnder(MacroPicker picker, string flowPath)
        {
            bool over = !string.IsNullOrEmpty(flowPath);
            picker.GroupFlows = over ? FlowLibrary.AsGroups() : null;
            picker.OpenFlow = over ? flowPath : null;
        }

        // `picker` opened under `anchor`, inside the anchor's window: under it,
        // else over it; a window that grows for it (`needsHeight`) is asked to.
        internal static void Show(MacroPicker picker, Control anchor, IList<LibraryEntry> entries, string kind, string currentPath,
                                  string headline, bool offerNew, Action<int> needsHeight)
        {
            var form = anchor.FindForm();
            if (form == null || !anchor.IsHandleCreated) return;
            Func<int, int> px = delegate(int v) { return Dp.Of(anchor, v); };
            if (picker.Parent != form) form.Controls.Add(picker);
            var box = form.PointToClient(anchor.PointToScreen(Point.Empty));
            picker.Open(entries, kind, currentPath, null, headline, new Point(box.X + px(300), box.Y + anchor.Height + px(4)), offerNew, false);
            int margin = px(8);
            if (needsHeight != null && picker.Bottom + margin > form.ClientSize.Height)
            {
                // A short capture bar may grow, but never past its monitor.
                // The owner can impose a tighter bound; use its actual client
                // area again afterwards rather than trusting the request.
                int nonClient = Math.Max(0, form.Height - form.ClientSize.Height);
                int ceiling = Screen.FromControl(form).WorkingArea.Height - nonClient;
                needsHeight(Math.Min(picker.Bottom + margin, Math.Max(1, ceiling)));
            }
            var room = Rectangle.Inflate(form.ClientRectangle, -margin, -margin);
            room.Intersect(form.RectangleToClient(Screen.FromControl(form).WorkingArea));
            if (room.Width < 1 || room.Height < 1) { picker.Close(); return; }
            picker.Room = room;
            picker.FitHeight(room.Height);
            picker.Width = Math.Min(picker.Width, room.Width);
            if (picker.Bottom > room.Bottom)
            {
                int above = box.Y - px(4) - picker.Height;
                picker.Top = above >= room.Top ? above : room.Top;
            }
            picker.Top = Math.Max(room.Top, picker.Top);
            picker.Left = Math.Max(room.Left, Math.Min(picker.Left, room.Right - picker.Width));
            picker.BringToFront();
        }

        // What always shows whole: "(escolha o macro)" and "Gravar um macro
        // novo". A macro's name may end in "…" here: the list shows it whole.
        public new string CutReport()
        {
            int room = Width - Px(34) - Px(22);
            foreach (var it in new[] { NoneItem, _record ? RecordItem : null })
            {
                if (it == null) continue;
                int need = Draw.MeasureText(it, Fonts.Body, 0f).Width;
                if (need > room) return "\"" + it + "\" precisa de " + need + " px, tem " + room;
            }
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, Hover ? T.Ghost : T.Input);
            Draw.StrokeRounded(g, r, 8, ShowsFocus || _picker.Visible ? Color.FromArgb(160, T.Accent) : T.Border, 1f);
            int x = Px(10), ic = Px(16);
            var chosen = Chosen;
            var icon = chosen != null ? chosen.Icon : null;
            var box = new Rectangle(x, (Height - ic) / 2, ic, ic);
            if (icon != null)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, box);
                x += ic + Px(6);
            }
            else if (RecordChosen)
            {
                Icons.Paint(g, Icons.Record, box, T.Muted);
                x += ic + Px(6);
            }
            var text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : "";
            Draw.Text(g, text, Fonts.Body, chosen == null && !RecordChosen ? T.TextSecondary : T.Text,
                      new Rectangle(x, 0, Width - x - Px(30), Height), ContentAlignment.MiddleLeft);
            Icons.Paint(g, Icons.Chevron, new Rectangle(Width - Px(24), Height / 2 - Px(7), Px(14), Px(14)), T.Muted);
        }

        protected override void Dispose(bool disposing)
        {
            // Show reparents this field's own list to the containing Form so
            // it floats above the other panels. Ownership stays with the field:
            // disposing a draft must also close/remove the list and its filter.
            // Dispose (rather than Close) does not call back into a dying owner.
            if (disposing && !_picker.IsDisposed)
            {
                _picker.ReturnFocus = null;
                _picker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
