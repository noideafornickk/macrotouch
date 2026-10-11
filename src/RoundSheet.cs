using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // What the sheet says: whose round it is, who may play, what it takes.
    internal sealed class SheetInfo
    {
        public string Title = "Gravar uma rodada";
        public string StartCaption = "Começar a gravar";
        public string StartIcon = Icons.Record;
        public string FlowName = "";
        public string FlowSub = "";       // "Tela do PC · Roblox · principal: Enel-Portal"
        public string Tag = "";           // "a gravação fica com este fluxo"
        public string Lead = "";
        public string MainTitle = "";     // "O Enel-Portal joga"
        public string MainText = "";
        public string MeText = "";
        public bool MainChosen = true;    // which card is chosen when it opens
        public readonly List<string[]> Facts = new List<string[]>();   // { icon, title, text }
        public string MainNote = "";      // under the facts, with the main macro chosen
        public string MainNoteIcon = Icons.Clock;
        public string MeNote = "";        // with "Eu jogo" chosen
        public string MeNoteIcon = Icons.Hand;
        public string Replace = null;     // the recording this one takes the place of (null: none)
        public string StopText = "Para parar: Parar, na faixa, ou";
        public string StopKey = "";

        public void Fact(string icon, string title, string text) { Facts.Add(new[] { icon, title, text }); }
    }

    // 3.3.1: "Gravar uma rodada" (and "Ensaiar no jogo") as a sheet of the
    // flow, in place of the app's plain question: whose round it is, who plays
    // (two cards), what it takes (four facts, said once, here), how it starts
    // and how it stops. Choice: -1 closed, 1 "Eu jogo", 2 the main macro
    // plays (the buttons of the question it replaced).
    internal sealed class RoundSheet : ChromeForm
    {
        public int Choice = -1;
        private readonly SheetInfo _info;
        private readonly FlowBadge _flow = new FlowBadge();
        private readonly TextLabel _lead, _who;
        private readonly SheetOption _main = new SheetOption(), _me = new SheetOption();
        private readonly List<SheetFact> _facts = new List<SheetFact>();
        private readonly SheetNote _note = new SheetNote(), _replace = new SheetNote();
        private readonly SheetFoot _foot = new SheetFoot();
        private readonly Divider _footLine = new Divider();
        private readonly IconButton _cancel, _start;

        public RoundSheet(Theme theme, Settings settings, SheetInfo info)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _info = info;
            Text = info.Title + " · " + info.FlowName;
            Bar.Title = info.Title;
            Bar.Badge = Icons.Flow;
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = false;
            ShowInTaskbar = false;
            TopMost = !QuietForTests;    // it can come up with a game in front
            KeyPreview = true;

            _flow.Title = info.FlowName;
            _flow.Sub = info.FlowSub;
            _flow.Chip = info.Tag;
            _lead = new TextLabel { Text = info.Lead, Font = Fonts.Body, Wrap = true, Secondary = true, TextAlign = ContentAlignment.TopLeft };
            _who = new TextLabel { Text = "QUEM JOGA?", Font = Fonts.Eyebrow, Muted = true, Tag = "muted", LetterSpacing = 0.6f };
            _main.Icon = Icons.Play;
            _main.Title = info.MainTitle;
            _main.Badge = "recomendado";
            _main.Body = info.MainText;
            _me.Icon = Icons.Hand;
            _me.Title = "Eu jogo";
            _me.Body = info.MeText;
            foreach (var f in info.Facts)
            {
                var fact = new SheetFact { Icon = f[0], Title = f[1], Body = f[2] };
                _facts.Add(fact);
            }
            _replace.Warn = true;
            _replace.Icon = Icons.Film;
            _replace.Body = info.Replace ?? "";
            _foot.Words = info.StopText;
            _foot.Key = info.StopKey;
            _cancel = new IconButton { Caption = "Cancelar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
            _start = new IconButton { Icon = info.StartIcon, Caption = info.StartCaption, Role = ButtonRole.Accent, CaptionFont = Fonts.Control };

            Controls.Add(_flow);
            Controls.Add(_lead);
            Controls.Add(_who);
            Controls.Add(_main);
            Controls.Add(_me);
            foreach (var f in _facts) Controls.Add(f);
            Controls.Add(_note);
            Controls.Add(_replace);
            Controls.Add(_footLine);
            Controls.Add(_foot);
            Controls.Add(_cancel);
            Controls.Add(_start);
            _main.TabIndex = 0;
            _me.TabIndex = 1;
            _cancel.TabIndex = 2;
            _start.TabIndex = 3;

            _main.Picked += delegate { Choose(true); };
            _me.Picked += delegate { Choose(false); };
            _main.Other = _me;
            _me.Other = _main;
            _cancel.Click += delegate { Pick(-1); };
            _start.Click += delegate { Pick(_main.Checked ? 2 : 1); };

            Choose(info.MainChosen);
            ClientSize = new Size(Px(580), Px(400));
            ApplyChrome(theme, settings);
            Arrange();
            // It opens on the card chosen: Enter and Space there choose, they
            // never start (a key held from before would start unread).
            ActiveControl = _main.Checked ? (Control)_main : _me;
            FadeInOnShow();
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        private void Choose(bool mainPlays)
        {
            _main.Checked = mainPlays;
            _me.Checked = !mainPlays;
            _note.Icon = mainPlays ? _info.MainNoteIcon : _info.MeNoteIcon;
            _note.Body = mainPlays ? _info.MainNote : _info.MeNote;
            _note.Visible = _note.Body.Length > 0;
            _note.Invalidate();
        }

        private void Pick(int choice)
        {
            Choice = choice;
            DialogResult = choice >= 0 ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Pick(-1); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // Laid out once, at the size of its texts (the note of either card
        // takes the same room: choosing never moves the buttons). Taller than
        // the screen (a big scale, a long name), it gets wider until it fits:
        // the screen cut its foot, with the buttons.
        private void Arrange()
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int room = wa.Height - Px(24), W = 0, h = 0;
            foreach (int w in new[] { 580, 680, 800, 940 })
            {
                W = Math.Min(Px(w), Math.Max(Px(580), wa.Width - Px(24)));
                h = ArrangeAt(W);
                if (h <= room) break;
            }
            ClientSize = new Size(W, h);
        }

        // Every part placed for a sheet `W` wide; its height.
        private int ArrangeAt(int W)
        {
            int pad = Px(16), inner = W - pad * 2, gap = Px(10);
            int y = Bar.Bottom + Px(14);
            int flowH = _flow.HeightFor(inner);
            _flow.Bounds = new Rectangle(pad, y, inner, flowH);
            y += flowH + gap;
            int leadH = _lead.Text.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_lead.Text, _lead.Font, inner) + Px(2);
            _lead.Bounds = new Rectangle(pad, y, inner, Math.Max(1, leadH));
            _lead.Visible = leadH > 0;
            if (leadH > 0) y += leadH + gap;
            _who.Bounds = new Rectangle(pad, y, inner, Px(16));
            y += Px(16) + Px(4);
            int ow = (inner - Px(8)) / 2;
            int oh = Math.Max(_main.HeightFor(ow), _me.HeightFor(ow));
            _main.Bounds = new Rectangle(pad, y, ow, oh);
            _me.Bounds = new Rectangle(pad + ow + Px(8), y, inner - ow - Px(8), oh);
            y += oh + gap;
            if (_facts.Count > 0)
            {
                int fg = Px(6), fw = (inner - fg * (_facts.Count - 1)) / _facts.Count, fh = 0;
                foreach (var f in _facts) fh = Math.Max(fh, f.HeightFor(fw));
                for (int i = 0; i < _facts.Count; i++)
                    _facts[i].Bounds = new Rectangle(pad + i * (fw + fg), y, i == _facts.Count - 1 ? inner - i * (fw + fg) : fw, fh);
                y += fh + gap;
            }
            int noteH = 0;
            foreach (var text in new[] { _info.MainNote, _info.MeNote })
                if (!string.IsNullOrEmpty(text)) noteH = Math.Max(noteH, _note.HeightFor(inner, text));
            if (noteH > 0) { _note.Bounds = new Rectangle(pad, y, inner, noteH); y += noteH + gap; }
            // Read from the text, not from Visible: before the sheet is shown,
            // Visible answers false for every part of it.
            bool replaces = _replace.Body.Length > 0;
            _replace.Visible = replaces;
            if (replaces)
            {
                int rh = _replace.HeightFor(inner, _replace.Body);
                _replace.Bounds = new Rectangle(pad, y, inner, rh);
                y += rh + gap;
            }
            // The foot: a line across, how it stops, and the buttons. The words
            // go beside the buttons when they fit whole, else on a row of their own.
            _footLine.Bounds = new Rectangle(0, y, W, 1);
            y += 1;
            int bh = Px(34), rowH = Px(59);
            int startW = Math.Max(Px(120), _start.NaturalWidth + Px(4)), cancelW = Math.Max(Px(96), _cancel.NaturalWidth + Px(4));
            int cancelLeft = W - pad - startW - Px(8) - cancelW;
            int footTop = y;
            if (_foot.NeedWidth <= cancelLeft - Px(10)) _foot.Bounds = new Rectangle(0, y, cancelLeft - Px(10), rowH);
            else
            {
                _foot.Bounds = new Rectangle(0, y, W, Px(34));
                footTop = y + Px(34) - Px(12);
            }
            int by = footTop + (rowH - bh) / 2 + Px(1);
            _start.Bounds = new Rectangle(W - pad - startW, by, startW, bh);
            _cancel.Bounds = new Rectangle(_start.Left - Px(8) - cancelW, by, cancelW, bh);
            return footTop + rowH;
        }

        // Centred over the app's window (or on the screen, the window hidden), kept on screen.
        public void PlaceOver(Form owner)
        {
            var wa = owner != null && owner.Visible ? Screen.FromControl(owner).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            int x = owner != null && owner.Visible ? owner.Left + (owner.Width - Width) / 2 : wa.Left + (wa.Width - Width) / 2;
            int y = owner != null && owner.Visible ? owner.Top + (owner.Height - Height) / 2 : wa.Top + (wa.Height - Height) / 2;
            x = Math.Max(wa.Left, Math.Min(wa.Right - Width, x));
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y));
            Location = new Point(x, y);
        }

        // ---- for the tests ----

        internal bool MainChosen { get { return _main.Checked; } }
        internal string FlowTitle { get { return _flow.Title; } }
        internal string NoteText { get { return _note.Body; } }

        // Everything the sheet says, in reading order.
        internal string[] TextsForTests
        {
            get
            {
                var all = new List<string> { Text, _flow.Title, _flow.Sub, _flow.Chip, _lead.Text, _who.Text,
                                             _main.Title + " " + _main.Badge, _main.Body, _me.Title, _me.Body };
                foreach (var f in _facts) { all.Add(f.Title); all.Add(f.Body); }
                all.Add(_info.MainNote);
                all.Add(_info.MeNote);
                if (_replace.Body.Length > 0) all.Add(_replace.Body);
                all.Add(_foot.Words + " " + _foot.Key);
                all.Add(_cancel.Caption);
                all.Add(_start.Caption);
                return all.ToArray();
            }
        }

        // As a person answers: a card by its title and then the start, or Cancelar.
        internal void AnswerForTests(string answer)
        {
            if (answer == null || answer == _cancel.Caption) { Pick(-1); return; }
            if (answer == _me.Title) Choose(false);
            else if (answer == _main.Title) Choose(true);
            else { Pick(-1); return; }
            Pick(_main.Checked ? 2 : 1);
        }

        // ============================================================================
        // The parts, drawn by hand

        // The flow the sheet is about: its icon, its name, where it plays, and a tag.
        // A name too long for one line takes two (it was cut with "…").
        internal sealed class FlowBadge : ThemedControl, ICutCheck
        {
            public string Title = "", Sub = "", Chip = "";

            public FlowBadge() { TabStop = false; }   // shown, never focused

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int TextLeft { get { return Px(10) + Px(34) + Px(10); } }
            private int ChipWidth { get { return Chip.Length == 0 ? 0 : Draw.MeasureText(Chip, Fonts.Small, 0f).Width + Px(18); } }
            private int TitleWidth { get { return Draw.MeasureText(Title, Fonts.Heading, 0f).Width; } }

            // The tag only beside a whole name on one line: a long name keeps its room.
            private bool ChipFor(int width) { return Chip.Length > 0 && TextLeft + TitleWidth + Px(10) + ChipWidth + Px(10) <= width; }
            internal bool ChipShown { get { return ChipFor(Width); } }
            private int TextWidth(int width) { return Math.Max(Px(20), width - Px(10) - (ChipFor(width) ? ChipWidth + Px(10) : 0) - TextLeft); }
            private bool TwoLines(int width) { return TitleWidth > TextWidth(width); }
            private int TitleHeight(int width) { return TwoLines(width) ? Draw.MeasureWrappedHeight(Title, Fonts.Heading, TextWidth(width)) : Px(22); }

            public int HeightFor(int width) { return Math.Max(Px(54), Px(8) + TitleHeight(width) + Px(2) + Px(18) + Px(8)); }

            public string CutReport()
            {
                int w = TextWidth(Width), th = TitleHeight(Width);
                if (Px(8) + th + Px(2) + Px(18) + Px(8) > Height + 1) return "o nome \"" + Title + "\" precisa de " + HeightFor(Width) + " px de altura, tem " + Height;
                if (!Draw.FitsBox(Title, Fonts.Heading, new Size(w, th), TwoLines(Width))) return "o nome \"" + Title + "\" não cabe em " + w + " px";
                return null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, box, Px(9), T.Surface);
                Draw.StrokeRounded(g, box, Px(9), T.Border, 1f);
                int side = Px(34), x = Px(10), cy = Height / 2;
                var icon = new Rectangle(x, cy - side / 2, side, side);
                Draw.FillRounded(g, icon, Px(9), Color.FromArgb(40, T.Accent));
                Icons.Paint(g, Icons.Flow, new Rectangle(icon.Left + Px(8), icon.Top + Px(8), side - Px(16), side - Px(16)), T.Accent);
                int tx = TextLeft, w = TextWidth(Width), right = Width - Px(10);
                if (ChipShown)
                {
                    var ts = Draw.MeasureText(Chip, Fonts.Small, 0f);
                    int tw = ts.Width + Px(18), th = Px(20);
                    var pill = new Rectangle(right - tw, cy - th / 2, tw, th);
                    Draw.StrokeRounded(g, pill, th / 2, Color.FromArgb(140, T.Accent), 1f);
                    Draw.Text(g, Chip, Fonts.Small, T.Accent, pill, ContentAlignment.MiddleCenter);
                }
                // The name and the line under it, centred together.
                int titleH = TitleHeight(Width), top = Math.Max(Px(6), (Height - (titleH + Px(2) + Px(18))) / 2);
                Draw.Text(g, Title, Fonts.Heading, T.Text, new Rectangle(tx, top, w, titleH), ContentAlignment.BottomLeft, 0f, TwoLines(Width));
                Draw.Text(g, Sub, Fonts.Small, T.Muted, new Rectangle(tx, top + titleH + Px(2), w, Px(18)), ContentAlignment.TopLeft);
            }
        }

        // One of the two answers to "quem joga?": its icon, what it means, and a mark.
        internal sealed class SheetOption : ThemedControl, ICutCheck
        {
            public string Icon = "", Title = "", Badge = "", Body = "";
            public SheetOption Other;
            private bool _checked;
            public event EventHandler Picked;

            public SheetOption()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                Cursor = Cursors.Hand;
            }

            public bool Checked { get { return _checked; } set { if (_checked == value) return; _checked = value; Invalidate(); } }

            private int Px(int v) { return LogicalToDeviceUnits(v); }

            private int TextLeft { get { return Px(12) + Px(28) + Px(10); } }
            private int TextRight(int width) { return width - Px(12) - Px(16) - Px(8); }

            public int HeightFor(int width)
            {
                int w = Math.Max(Px(20), TextRight(width) - TextLeft);
                int textH = Body.Length == 0 ? 0 : Draw.MeasureWrappedHeight(Body, Fonts.Small, w) + Px(2);
                return Math.Max(Px(56), Px(11) + Px(18) + Px(3) + textH + Px(11));
            }

            protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                Focus();
                Pick();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !KeyRepeat) { Pick(); e.Handled = true; }
                else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
                {
                    // A group of two: the arrows go to the other card and choose it.
                    if (Other != null) { Other.Focus(); Other.Pick(); }
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            internal void Pick() { if (Picked != null) Picked(this, EventArgs.Empty); }

            // "recomendado" beside the title only when it fits whole.
            private bool BadgeFits(int tx, int right, int titleW)
            {
                return Badge.Length > 0 && tx + titleW + Px(6) + Draw.MeasureText(Badge, Fonts.Eyebrow, 0f).Width + Px(2) <= right;
            }

            public string CutReport()
            {
                int tx = TextLeft, right = TextRight(Width), w = Math.Max(Px(10), right - tx);
                if (!Draw.FitsBox(Title, Fonts.Control, new Size(w, Px(18)), false)) return "o título \"" + Title + "\" não cabe em " + w + " px";
                int bodyH = Height - Px(11) - Px(21) - Px(6);
                if (Body.Length > 0 && !Draw.FitsBox(Body, Fonts.Small, new Size(w, Math.Max(1, bodyH)), true)) return "o texto de \"" + Title + "\" não cabe";
                return null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                var back = _checked ? Theme.Blend(T.Surface, T.Accent, 0.09) : Hover ? T.SurfaceHover : T.Surface;
                Draw.FillRounded(g, box, Px(10), back);
                Draw.StrokeRounded(g, box, Px(10), _checked ? T.Accent : T.Border, _checked ? 1.6f : 1f);
                if (ShowsFocus) Draw.StrokeRounded(g, new Rectangle(2, 2, Width - 5, Height - 5), Px(8), Color.FromArgb(160, T.Accent), 1f);
                int x = Px(12), top = Px(11);
                var icon = new Rectangle(x, top, Px(28), Px(28));
                Draw.FillRounded(g, icon, Px(8), _checked ? T.Accent : T.Input);
                Icons.Paint(g, Icon, new Rectangle(icon.Left + Px(6), icon.Top + Px(6), Px(16), Px(16)), _checked ? T.AccentText : T.TextSecondary);
                int tx = TextLeft, right = TextRight(Width);
                var ts = Draw.MeasureText(Title, Fonts.Control, 0f);
                Draw.Text(g, Title, Fonts.Control, T.Text, new Rectangle(tx, top, Math.Max(Px(10), right - tx), Px(18)), ContentAlignment.MiddleLeft);
                if (BadgeFits(tx, right, ts.Width))
                    Draw.Text(g, Badge, Fonts.Eyebrow, T.Accent, new Rectangle(tx + ts.Width + Px(6), top, Math.Max(Px(10), right - tx - ts.Width - Px(6)), Px(18)), ContentAlignment.MiddleLeft);
                if (Body.Length > 0)
                    Draw.Text(g, Body, Fonts.Small, T.Muted, new Rectangle(tx, top + Px(21), Math.Max(Px(10), right - tx), Height - top - Px(21) - Px(6)), ContentAlignment.TopLeft, 0f, true);
                // The mark: a ring, filled when chosen.
                int d = Px(16);
                var ring = new Rectangle(Width - Px(12) - d, top + Px(1), d, d);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (_checked)
                {
                    using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, ring);
                    int inner = Px(6);
                    using (var b = new SolidBrush(back)) g.FillEllipse(b, ring.Left + (d - inner) / 2, ring.Top + (d - inner) / 2, inner, inner);
                }
                else using (var p = new Pen(T.Muted, 1.5f)) g.DrawEllipse(p, ring);
            }
        }

        // One thing the recording takes or does: an icon, a line, a note.
        internal sealed class SheetFact : ThemedControl, ICutCheck
        {
            public string Icon = "", Title = "", Body = "";

            public SheetFact() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }

            public int HeightFor(int width)
            {
                int w = Math.Max(Px(20), width - Px(18));
                int titleH = Draw.MeasureWrappedHeight(Title, Fonts.SmallBold, w);
                int textH = Body.Length == 0 ? 0 : Draw.MeasureWrappedHeight(Body, Fonts.Small, w);
                return Px(9) + Px(15) + Px(5) + titleH + Px(1) + textH + Px(9);
            }

            public string CutReport()
            {
                int w = Math.Max(Px(20), Width - Px(18)), y = Px(9) + Px(15) + Px(5);
                int titleH = Draw.MeasureWrappedHeight(Title, Fonts.SmallBold, w);
                if (y + titleH > Height) return "\"" + Title + "\" não cabe";
                int left = Height - (y + titleH + Px(1)) - Px(4);
                if (Body.Length > 0 && !Draw.FitsBox(Body, Fonts.Small, new Size(w, Math.Max(1, left)), true)) return "\"" + Body + "\" não cabe";
                return null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, box, Px(9), T.Input);
                Draw.StrokeRounded(g, box, Px(9), T.Divider, 1f);
                int x = Px(9), y = Px(9), w = Math.Max(Px(20), Width - Px(18));
                Icons.Paint(g, Icon, new Rectangle(x, y, Px(15), Px(15)), T.Accent);
                y += Px(15) + Px(5);
                int titleH = Draw.MeasureWrappedHeight(Title, Fonts.SmallBold, w);
                Draw.Text(g, Title, Fonts.SmallBold, T.Text, new Rectangle(x, y, w, titleH + Px(1)), ContentAlignment.TopLeft, 0f, true);
                y += titleH + Px(1);
                if (Body.Length > 0)
                    Draw.Text(g, Body, Fonts.Small, T.Muted, new Rectangle(x, y, w, Math.Max(Px(10), Height - y - Px(4))), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // A line with an icon (how it starts), or a box (what it replaces).
        internal sealed class SheetNote : ThemedControl, ICutCheck
        {
            public string Icon = "", Body = "";
            public bool Warn;

            public SheetNote() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int Inset { get { return Warn ? Px(10) : 0; } }

            public int HeightFor(int width, string text)
            {
                int w = Math.Max(Px(20), width - Inset * 2 - Px(23));
                return Draw.MeasureWrappedHeight(text, Fonts.Small, w) + Px(2) + (Warn ? Px(16) : 0);
            }

            public string CutReport()
            {
                if (Body.Length == 0) return null;
                int y = Warn ? Px(8) : 0, tx = Inset + Px(23);
                var box = new Size(Math.Max(Px(10), Width - tx - Inset), Math.Max(Px(10), Height - y - (Warn ? Px(6) : 0)));
                return Draw.FitsBox(Body, Fonts.Small, box, true) ? null : "\"" + Body + "\" não cabe em " + box;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                if (Warn)
                {
                    var box = new Rectangle(0, 0, Width - 1, Height - 1);
                    Draw.FillRounded(g, box, Px(9), Color.FromArgb(18, T.Warning));
                    Draw.StrokeRounded(g, box, Px(9), Color.FromArgb(110, T.Warning), 1f);
                }
                int x = Inset, y = Warn ? Px(8) : 0;
                Icons.Paint(g, Icon, new Rectangle(x, y + Px(1), Px(15), Px(15)), Warn ? T.Warning : T.Muted);
                int tx = x + Px(23);
                Draw.Text(g, Body, Fonts.Small, T.TextSecondary, new Rectangle(tx, y, Math.Max(Px(10), Width - tx - Inset), Math.Max(Px(10), Height - y - (Warn ? Px(6) : 0))), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // The foot: how it stops (the key in its chip). The line above it and
        // the buttons are the sheet's.
        internal sealed class SheetFoot : ThemedControl, ICutCheck
        {
            public string Words = "", Key = "";

            public SheetFoot() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }

            private int KeyWidth { get { return Key.Length == 0 ? 0 : Draw.MeasureText(Key, Fonts.SmallBold, 0f).Width + Px(12); } }

            // From its left edge: the margin, the words and the key.
            public int NeedWidth
            {
                get
                {
                    int keyW = KeyWidth;
                    return Px(16) + Draw.MeasureText(Words, Fonts.Small, 0f).Width + Px(2) + (keyW > 0 ? Px(6) + keyW : 0);
                }
            }

            public string CutReport()
            {
                int need = NeedWidth;
                return need > Width ? "\"" + Words + " " + Key + "\" precisa de " + need + " px, tem " + Width : null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int x = Px(16), cy = Height / 2, room = Math.Max(Px(20), Width - x);
                var ts = Draw.MeasureText(Words, Fonts.Small, 0f);
                int keyW = KeyWidth;
                int textW = Math.Min(ts.Width + Px(2), Math.Max(Px(10), room - (keyW > 0 ? keyW + Px(6) : 0)));
                Draw.Text(g, Words, Fonts.Small, T.Muted, new Rectangle(x, cy - Px(10), textW, Px(20)), ContentAlignment.MiddleLeft);
                if (keyW == 0) return;
                var chip = new Rectangle(x + textW + Px(6), cy - Px(10), keyW, Px(20));
                Draw.FillRounded(g, chip, Px(5), T.Input);
                Draw.StrokeRounded(g, chip, Px(5), T.Border, 1f);
                Draw.Text(g, Key, Fonts.SmallBold, T.Text, chip, ContentAlignment.MiddleCenter);
            }
        }
    }
}
