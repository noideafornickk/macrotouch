using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // One line of the "Automações" card: the slot's number, which macro is in
    // it, where it runs, and what it is doing right now, in a small capsule
    // on the right. Clicking it selects the slot; the card below then acts on
    // that macro.
    public class SlotRow : ThemedControl
    {
        // A slow breath (one every ~4.7 s): 10 frames a second are smooth, and
        // each one repaints the row's glass while a macro runs. With Windows'
        // animations off the row glows without breathing.
        private readonly Timer _timer = new Timer { Interval = 100 };
        private double _phase;
        private bool _pulsing;
        private bool _selected;
        private bool _canRename, _arrangingRename;
        private readonly IconButton _rename = new IconButton {
            Icon = Icons.Pencil, Role = ButtonRole.Ghost, AccessibleName = "Renomear macro",
            AccessibleRole = AccessibleRole.PushButton, TabStop = true };
        private readonly ToolTip _renameTip = new ToolTip();
        public event Action RenameRequested;

        public int Number = 1;
        public string MacroName = "";
        public string Where = "";
        public string State = "";
        public Color StateColor = Color.Empty;   // Empty means the muted tone
        public Color DotColor = Color.Gray;
        public bool Empty;                       // no macro loaded yet
        public Image Icon;                       // the game's own icon, when known
        public bool TopLine;                     // a divider above (every row but the first)

        public SlotRow()
        {
            Height = 46;
            Cursor = Cursors.Hand;
            // Reached with Tab: Enter or Space does what a click does. It was
            // mouse only, so the second slot could not be chosen by keyboard.
            TabStop = true;
            Controls.Add(_rename);
            _rename.Visible = false;
            _renameTip.SetToolTip(_rename, "Renomear macro");
            _rename.Click += delegate {
                if (!_canRename || Empty || !Enabled || !_rename.Enabled) return;
                var rename = RenameRequested; if (rename != null) rename();
            };
            _timer.Tick += delegate { _phase += 0.08 * 100 / 60; if (_phase > Math.PI * 2) _phase -= Math.PI * 2; Invalidate(); };
        }

        // The host decides whether the file can be renamed (idle, real macro,
        // no flow). Re-evaluate even if the flag stays true: names and state
        // are public fields updated by the existing slot-refresh path.
        public bool CanRename
        {
            get { return _canRename; }
            set { _canRename = value; ArrangeRename(); Invalidate(); }
        }

        internal IconButton RenameButtonForTests { get { return _rename; } }
        internal Rectangle RenameNameBoundsForTests { get { return NameBounds(); } }
        private int RenameRoom { get { return _canRename && !Empty ? S(28) : 0; } }

        private Rectangle NameBounds()
        {
            bool cut;
            var cap = CapsuleBounds(out cut);
            int x = S(12 + 22 + 10);
            int limit = (cap.IsEmpty ? Width - S(12) - S(10) - S(6) : cap.X) - S(8);
            int room = Math.Max(0, limit - x - RenameRoom);
            int text = Draw.MeasureText(MacroName, Empty ? Fonts.Where : Fonts.SlotName, 0f).Width;
            return new Rectangle(x, 0, Math.Min(text + S(4), room), Height);
        }

        private void ArrangeRename()
        {
            if (_arrangingRename || _rename == null) return;
            _arrangingRename = true;
            try
            {
                var name = NameBounds();
                bool show = _canRename && !Empty && name.Width >= S(8);
                _rename.Visible = show; _rename.Enabled = show && Enabled;
                if (show)
                {
                    int size = Math.Min(S(24), Math.Max(1, Height - S(4)));
                    _rename.Bounds = new Rectangle(name.Right + S(2), name.Top + (name.Height - size) / 2, size, size);
                    if (Controls.GetChildIndex(_rename) != 0) _rename.BringToFront();
                }
            }
            finally { _arrangingRename = false; }
        }

        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); ArrangeRename(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); ArrangeRename(); }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        public bool Pulsing
        {
            get { return _pulsing; }
            set { if (_pulsing == value) return; _pulsing = value; if (value && Motion.Enabled) _timer.Start(); else _timer.Stop(); Invalidate(); }
        }

        internal bool Breathing { get { return _timer.Enabled; } }

        // Once per press (KeyRepeat): held, it clicked the row over and over.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }

        private int S(float v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // Where the state capsule ends up and how wide it is, given the
        // name. The name keeps its room; the capsule shrinks and ends in "…".
        internal Rectangle CapsuleBounds(out bool nameCut)
        {
            nameCut = false;
            int right = Width - S(12) - S(10) - S(6);
            int nameX = S(12 + 22 + 10);
            int nameW = Draw.MeasureText(MacroName, Empty ? Fonts.Where : Fonts.SlotName, 0f).Width + RenameRoom;
            int whereW = WhereWidth();
            int minCap = string.IsNullOrEmpty(State) ? 0 : S(44);
            int room = right - nameX - (minCap > 0 ? minCap + S(8) : 0);
            if (nameW + whereW > room) nameCut = nameW > room;
            if (string.IsNullOrEmpty(State)) return Rectangle.Empty;
            int used = nameX + Math.Min(room, nameW + whereW) + S(8);
            int want = Draw.MeasureText(State, Fonts.Capsule, 0f).Width + S(7 + 8 + 6 + 9);
            int w = Math.Max(minCap, Math.Min(want, right - used));
            int h = S(24);
            return new Rectangle(right - w, (Height - h) / 2, w, h);
        }

        private int WhereWidth()
        {
            if (string.IsNullOrEmpty(Where)) return 0;
            int w = S(8) + Draw.MeasureText("·", Fonts.Where, 0f).Width + S(5);
            if (Icon != null) w += S(16 + 5);
            return w + Draw.MeasureText(Where, Fonts.Where, 0f).Width;
        }

        // The state in its capsule: the dot (breathing while it runs) and the words.
        private void PaintCapsule(Graphics g, Rectangle cap, int cy)
        {
            var box = new Rectangle(cap.X, cap.Y, cap.Width - 1, cap.Height - 1);
            Draw.FillRounded(g, box, cap.Height / 2, T.Input);
            Draw.StrokeRounded(g, box, cap.Height / 2, T.Border, 1f);
            int d = S(8);
            int dx = cap.X + S(7), dy = cy - d / 2;
            if (_pulsing)
            {
                double glow = 0.35 + 0.35 * (0.5 + 0.5 * Math.Sin(_phase));
                int halo = S(3);
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * glow), DotColor)))
                    g.FillEllipse(b, dx - halo, dy - halo, d + halo * 2, d + halo * 2);
            }
            using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, dx, dy, d, d);
            var c = StateColor == Color.Empty ? T.Muted : StateColor;
            int tx = dx + d + S(6);
            Draw.Text(g, State, Fonts.Capsule, c, new Rectangle(tx, cap.Y, Math.Max(4, cap.Right - S(9) - tx), cap.Height), ContentAlignment.MiddleLeft);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ArrangeRename();
            var g = Prep(e);
            if (_selected)
            {
                using (var b = new SolidBrush(T.SurfaceHover)) g.FillRectangle(b, 0, 0, Width, Height);
                using (var b = new SolidBrush(T.Accent)) g.FillRectangle(b, 0, S(7), S(3), Height - S(14));
            }
            else if (Hover)
                using (var b = new SolidBrush(Color.FromArgb(100, T.SurfaceHover))) g.FillRectangle(b, 0, 0, Width, Height);
            if (TopLine)
                using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, 0, Width, 0);

            int cy = Height / 2;

            // The slot's number in a ring; the chosen one in the accent colour.
            int n = S(22);
            var ring = new Rectangle(S(12), cy - n / 2, n - 1, n - 1);
            using (var p = new Pen(_selected ? T.Accent : T.Border)) g.DrawEllipse(p, ring);
            Draw.Text(g, Number.ToString(), Fonts.SmallBold, _selected ? T.AccentInk : T.Muted, new Rectangle(ring.X, ring.Y, n, n), ContentAlignment.MiddleCenter);

            bool nameCut;
            var cap = CapsuleBounds(out nameCut);
            int x = S(12 + 22 + 10);
            int limit = (cap.IsEmpty ? Width - S(12) - S(10) - S(6) : cap.X) - S(8);

            var nameFont = Empty ? Fonts.Where : Fonts.SlotName;
            int nameW = Draw.MeasureText(MacroName, nameFont, 0f).Width;
            int nameRoom = Math.Max(S(20), limit - x - RenameRoom);
            var nameBounds = NameBounds();
            Draw.Text(g, MacroName, nameFont, Empty ? T.Muted : T.Text, nameBounds, ContentAlignment.MiddleLeft);
            x = RenameRoom > 0 ? _rename.Right + S(8) : x + Math.Min(nameW, nameRoom) + S(8);

            // "· [logo] Roblox": the game's icon sits right beside its name.
            if (!string.IsNullOrEmpty(Where) && x + S(30) < limit)
            {
                int dotW = Draw.MeasureText("·", Fonts.Where, 0f).Width;
                Draw.Text(g, "·", Fonts.Where, T.Muted, new Rectangle(x, 0, dotW + 4, Height), ContentAlignment.MiddleLeft);
                x += dotW + S(5);
                if (Icon != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    int ic = S(16);
                    g.DrawImage(Icon, new Rectangle(x, cy - ic / 2, ic, ic));
                    x += ic + S(5);
                }
                Draw.Text(g, Where, Fonts.Where, T.Muted, new Rectangle(x, 0, Math.Max(4, limit - x), Height), ContentAlignment.MiddleLeft);
            }

            if (!cap.IsEmpty) PaintCapsule(g, cap, cy);

            // The "›" that says the line leads somewhere.
            Draw.Text(g, "›", Fonts.Nav, T.Muted, new Rectangle(Width - S(12) - S(10), 0, S(12), Height), ContentAlignment.MiddleCenter);
            if (ShowsFocus) Draw.StrokeRounded(g, new Rectangle(S(2), S(2), Width - S(4) - 1, Height - S(4) - 1), S(6), Color.FromArgb(160, T.Accent), 1f);
            base.OnPaint(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _renameTip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
