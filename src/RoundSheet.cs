using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // What the sheet says: whose round it is, who may play, what it takes.
    internal sealed class SheetInfo
    {
        public string Title = "Fotografar uma rodada";
        public string FlowName = "";
        public string Ask = "";           // what is asked of it: "quem joga enquanto ele tira as fotos?"
        public string StartCaption = "Começar";
        public string MainTitle = "O macro joga";
        public string MainText = "";
        public string MeText = "";
        public bool MainChosen = true;    // which card is chosen when it opens
        public bool? Only = null;         // 3.6: chosen before the sheet (true: the macro plays): only that card
        public readonly List<string[]> Facts = new List<string[]>();   // { icon, title, text }
        public string MainNote = "";      // how it starts, with the main macro chosen
        public string MainNoteIcon = Icons.Clock;
        public string MeNote = "";        // with "Eu jogo" chosen
        public string MeNoteIcon = Icons.Hand;
        public string Replace = null;     // the recording this one takes the place of (null: none)
        public string StopText = "Para parar: Parar, na faixa, ou";
        public string StopKey = "";

        public void Fact(string icon, string title, string text) { Facts.Add(new[] { icon, title, text }); }
    }

    // 3.3.1: "Fotografar uma rodada" (and "Testar no jogo") as a sheet of the
    // flow, in place of the app's plain question. 3.6: the question first, its
    // two answers, what it takes in a line each, how it starts and how it
    // stops. Choice: -1 closed, 1 "Eu jogo", 2 the main macro plays (the
    // buttons of the question it replaced).
    internal sealed class RoundSheet : ChromeForm
    {
        public int Choice = -1;
        private readonly SheetInfo _info;
        private readonly TextLabel _head, _ask;
        private readonly SheetOption _main = new SheetOption(), _me = new SheetOption();
        private readonly List<SheetFact> _facts = new List<SheetFact>();
        private readonly NoteBox _replace = new NoteBox { Warn = true };
        private readonly DetailLine _note = new DetailLine();
        private readonly SheetFoot _foot = new SheetFoot();
        private readonly IconButton _cancel, _start;
        private string _noteText = "";

        public RoundSheet(Theme theme, Settings settings, SheetInfo info)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _info = info;
            Text = info.Title + " · " + info.FlowName;
            Bar.Title = "MacroTouch";
            Bar.Subtitle = "Fluxos" + (info.FlowName.Length > 0 ? " · " + info.FlowName : "");
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = true;
            ShowInTaskbar = false;
            TopMost = !QuietForTests;    // it can come up with a game in front
            KeyPreview = true;

            _head = new TextLabel { Text = info.Title, Font = Fonts.Heading, Wrap = true, TextAlign = ContentAlignment.TopLeft };
            _ask = new TextLabel { Text = (info.FlowName.Length > 0 ? info.FlowName + ": " : "") + info.Ask, Font = Fonts.Body, Wrap = true, Secondary = true, TextAlign = ContentAlignment.TopLeft };
            _me.Icon = Icons.Hand;
            _me.Title = "Eu jogo";
            _me.Body = info.MeText;
            _main.Icon = Icons.Play;
            _main.Title = info.MainTitle;
            _main.Body = info.MainText;
            foreach (var f in info.Facts) _facts.Add(new SheetFact { Icon = f[0], Title = f[1], Body = f[2] });
            _replace.Text = info.Replace ?? "";
            _foot.Words = info.StopText;
            _foot.Key = info.StopKey;
            _cancel = new IconButton { Caption = "Cancelar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Middle = true };
            _start = new IconButton { Caption = info.StartCaption, Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Middle = true };

            Controls.Add(_head);
            Controls.Add(_ask);
            Controls.Add(_me);
            Controls.Add(_main);
            foreach (var f in _facts) Controls.Add(f);
            Controls.Add(_replace);
            Controls.Add(_note);
            Controls.Add(_foot);
            Controls.Add(_cancel);
            Controls.Add(_start);
            _me.TabIndex = 0;
            _main.TabIndex = 1;
            _cancel.TabIndex = 2;
            _start.TabIndex = 3;

            _main.Picked += delegate { Choose(true); };
            _me.Picked += delegate { Choose(false); };
            if (!info.Only.HasValue) { _main.Other = _me; _me.Other = _main; }
            _main.Alone = _me.Alone = info.Only.HasValue;
            _cancel.Click += delegate { Pick(-1); };
            _start.Click += delegate { Pick(_main.Checked ? 2 : 1); };

            Choose(info.Only ?? info.MainChosen);
            _main.Visible = info.Only != false;
            _me.Visible = info.Only != true;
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
            _noteText = mainPlays ? _info.MainNote : _info.MeNote;
            _note.Set(mainPlays ? _info.MainNoteIcon : _info.MeNoteIcon, false, _noteText, false, "", "");
            _note.Visible = _noteText.Length > 0;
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
            int pad = Px(18), inner = W - pad * 2, gap = Px(14);
            int y = Bar.Bottom + Px(16);
            int headH = Math.Max(Px(22), Draw.MeasureWrappedHeight(_head.Text, _head.Font, inner) + Px(2));
            _head.Bounds = new Rectangle(pad, y, inner, headH);
            y += headH + Px(2);
            int askH = Draw.MeasureWrappedHeight(_ask.Text, _ask.Font, inner) + Px(2);
            _ask.Bounds = new Rectangle(pad, y, inner, askH);
            y += askH + gap;
            if (_info.Only.HasValue)
            {
                var one = _info.Only.Value ? _main : _me;
                one.Bounds = new Rectangle(pad, y, inner, one.HeightFor(inner));
                y = one.Bottom + gap;
            }
            else
            {
                int apart = Px(12), ow = (inner - apart) / 2;
                int oh = Math.Max(_main.HeightFor(ow), _me.HeightFor(ow));
                _me.Bounds = new Rectangle(pad, y, ow, oh);
                _main.Bounds = new Rectangle(pad + ow + apart, y, inner - ow - apart, oh);
                y += oh + gap;
            }
            if (_facts.Count > 0)
            {
                int apart = Px(12), fw = (inner - apart * (_facts.Count - 1)) / _facts.Count, fh = 0;
                foreach (var f in _facts) fh = Math.Max(fh, f.HeightFor(fw));
                for (int i = 0; i < _facts.Count; i++) _facts[i].Bounds = new Rectangle(pad + i * (fw + apart), y, fw, fh);
                y += fh + gap;
            }
            // Read from the text, not from Visible: before the sheet is shown,
            // Visible answers false for every part of it.
            bool replaces = _replace.Text.Length > 0;
            _replace.Visible = replaces;
            if (replaces)
            {
                int rh = _replace.HeightFor(inner);
                _replace.Bounds = new Rectangle(pad, y, inner, rh);
                y += rh + Px(10);
            }
            int noteH = 0;
            string shown = _noteText;
            foreach (bool main in new[] { true, false })
            {
                string text = main ? _info.MainNote : _info.MeNote;
                if (string.IsNullOrEmpty(text) || (_info.Only.HasValue && _info.Only.Value != main)) continue;
                _note.Set(main ? _info.MainNoteIcon : _info.MeNoteIcon, false, text, false, "", "");
                noteH = Math.Max(noteH, _note.HeightAt(inner));
            }
            if (noteH > 0)
            {
                _note.Bounds = new Rectangle(pad, y, inner, noteH);
                y += noteH;
                _note.Set(_main.Checked ? _info.MainNoteIcon : _info.MeNoteIcon, false, shown, false, "", "");
            }
            // The foot: how it stops, and the buttons. The words go beside the
            // buttons when they fit whole, else on a row of their own.
            y += Px(14);
            int bh = Px(34);
            int startW = Math.Max(Px(112), _start.NaturalWidth + Px(4)), cancelW = Math.Max(Px(96), _cancel.NaturalWidth + Px(4));
            int cancelLeft = W - pad - startW - Px(8) - cancelW;
            if (_foot.NeedWidth <= cancelLeft - Px(10) - pad) _foot.Bounds = new Rectangle(pad, y, cancelLeft - Px(10) - pad, bh);
            else
            {
                _foot.Bounds = new Rectangle(pad, y, inner, Px(24));
                y += Px(24) + Px(8);
            }
            _start.Bounds = new Rectangle(W - pad - startW, y, startW, bh);
            _cancel.Bounds = new Rectangle(_start.Left - Px(8) - cancelW, y, cancelW, bh);
            return y + bh + pad;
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
        internal string AskText { get { return _ask.Text; } }
        internal string NoteText { get { return _noteText; } }

        // Everything the sheet says, in reading order.
        internal string[] TextsForTests
        {
            get
            {
                var all = new List<string> { Text, _head.Text, _ask.Text };
                if (_info.Only != true) { all.Add(_me.Title); all.Add(_me.Body); }
                if (_info.Only != false) { all.Add(_main.Title); all.Add(_main.Body); }
                foreach (var f in _facts) { all.Add(f.Title); all.Add(f.Body); }
                if (_replace.Text.Length > 0) all.Add(_replace.Text);
                if (_info.Only != false) all.Add(_info.MainNote);
                if (_info.Only != true) all.Add(_info.MeNote);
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

        // One of the two answers to "quem joga?": its icon, its name and what it
        // means. The chosen one is lit.
        internal sealed class SheetOption : ThemedControl, ICutCheck
        {
            public string Icon = "", Title = "", Body = "";
            public SheetOption Other;
            private bool _alone, _checked;
            public event EventHandler Picked;

            public SheetOption()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.RadioButton;
            }

            // 3.6: chosen before: it only says what it is.
            public bool Alone
            {
                get { return _alone; }
                set { _alone = value; Cursor = value ? Cursors.Default : Cursors.Hand; AccessibleRole = value ? AccessibleRole.StaticText : AccessibleRole.RadioButton; Invalidate(); }
            }

            public bool Checked
            {
                get { return _checked; }
                set
                {
                    _checked = value;
                    AccessibleName = Title + (value && !_alone ? " (escolhido)" : "");
                    AccessibleDescription = Body;
                    Invalidate();
                }
            }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int WordsWidth(int width) { return Math.Max(Px(20), width - Px(14) * 2); }

            public int HeightFor(int width)
            {
                int textH = Body.Length == 0 ? 0 : Px(5) + Draw.MeasureWrappedHeight(Body, Fonts.Body, WordsWidth(width)) + Px(2);
                return Px(13) + Px(20) + textH + Px(12);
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

            public string CutReport()
            {
                int w = WordsWidth(Width) - Px(16) - Px(9);
                if (!Draw.FitsBox(Title, Fonts.Name, new Size(w, Px(20)), false)) return "o título \"" + Title + "\" não cabe em " + w + " px";
                int need = HeightFor(Width);
                return need > Height ? "o texto de \"" + Title + "\" precisa de " + need + " px de altura, tem " + Height : null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                bool lit = _checked && !_alone;
                Draw.FillRounded(g, box, Px(9), lit ? T.Picked : Hover && !_alone ? T.SurfaceHover : T.Raised);
                Draw.StrokeRounded(g, box, Px(9), lit ? T.Accent : T.RaisedBorder, lit ? 1.6f : 1f);
                if (ShowsFocus && !_alone) Draw.StrokeRounded(g, new Rectangle(3, 3, Width - 7, Height - 7), Px(7), Color.FromArgb(160, T.Accent), 1f);
                int x = Px(14), y = Px(13), w = WordsWidth(Width);
                Icons.Paint(g, Icon, new Rectangle(x, y + Px(2), Px(16), Px(16)), lit || _alone ? T.AccentInk : T.TextSecondary);
                Draw.Text(g, Title, Fonts.Name, T.Text, new Rectangle(x + Px(16) + Px(9), y, Math.Max(Px(10), w - Px(25)), Px(20)), ContentAlignment.MiddleLeft);
                y += Px(20) + Px(5);
                if (Body.Length > 0)
                    Draw.Text(g, Body, Fonts.Body, T.TextSecondary, new Rectangle(x, y, w, Math.Max(Px(10), Height - y)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // One thing it takes or does: an icon, a line, and a note under it.
        internal sealed class SheetFact : ThemedControl, ICutCheck
        {
            public string Icon = "", Title = "", Body = "";

            public SheetFact() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int WordsWidth(int width) { return Math.Max(Px(20), width - Px(23)); }

            public int HeightFor(int width)
            {
                int w = WordsWidth(width);
                return Draw.MeasureWrappedHeight(Title, Fonts.Semi, w) + Px(1) + (Body.Length == 0 ? 0 : Draw.MeasureWrappedHeight(Body, Fonts.Small, w)) + Px(2);
            }

            public string CutReport()
            {
                int need = HeightFor(Width);
                return need > Height ? "\"" + Title + "\" precisa de " + need + " px de altura, tem " + Height : null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int x = Px(23), w = WordsWidth(Width);
                Icons.Paint(g, Icon, new Rectangle(0, Px(1), Px(15), Px(15)), T.AccentInk);
                int titleH = Draw.MeasureWrappedHeight(Title, Fonts.Semi, w);
                Draw.Text(g, Title, Fonts.Semi, T.Text, new Rectangle(x, 0, w, titleH + Px(1)), ContentAlignment.TopLeft, 0f, true);
                if (Body.Length == 0) return;
                int y = titleH + Px(1);
                Draw.Text(g, Body, Fonts.Small, T.TextSecondary, new Rectangle(x, y, w, Math.Max(Px(10), Height - y)), ContentAlignment.TopLeft, 0f, true);
            }
        }

        // How it stops: the words, and the key in its chip.
        internal sealed class SheetFoot : ThemedControl, ICutCheck
        {
            public string Words = "", Key = "";

            public SheetFoot() { TabStop = false; }

            private int Px(int v) { return LogicalToDeviceUnits(v); }
            private int KeyWidth { get { return Key.Length == 0 ? 0 : Draw.MeasureText(Key, Fonts.SmallBold, 0f).Width + Px(12); } }

            public int NeedWidth
            {
                get
                {
                    int keyW = KeyWidth;
                    return Draw.MeasureText(Words, Fonts.Small, 0f).Width + Px(2) + (keyW > 0 ? Px(6) + keyW : 0);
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
                int cy = Height / 2, keyW = KeyWidth;
                int textW = Math.Min(Draw.MeasureText(Words, Fonts.Small, 0f).Width + Px(2), Math.Max(Px(10), Width - (keyW > 0 ? keyW + Px(6) : 0)));
                Draw.Text(g, Words, Fonts.Small, T.TextSecondary, new Rectangle(0, cy - Px(10), textW, Px(20)), ContentAlignment.MiddleLeft);
                if (keyW == 0) return;
                var chip = new Rectangle(textW + Px(6), cy - Px(10), keyW - 1, Px(20));
                Draw.FillRounded(g, chip, Px(5), T.Selected);
                Draw.Text(g, Key, Fonts.SmallBold, T.Text, chip, ContentAlignment.MiddleCenter);
            }
        }
    }
}
