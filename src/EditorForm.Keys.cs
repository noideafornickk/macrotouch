using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.4 in the editor: the timeline on top (a macro with keys), the key's
    // panel, the mouse button, "+ Tecla", and the rules of a "Segura" and its
    // "Solta" (removed together, never out of order, and "Segura por" moves
    // only the "Solta").
    public partial class EditorForm
    {
        private StepTimeline timeline;
        private Card keyCard, noteCard;
        private KeyCapView keyCap;
        private TextLabel lblKeyAny, lblKeyNote;
        private IconButton btnKeySwap, btnAddKey;
        private Segmented segButton;
        private bool _keyItems;          // segKind shows "Tocar / Segurar"
        private ScrollHost _editorViewport;
        private bool _layingOutEditor;
        // A fixed working area for deterministic DPI/layout tests. Production
        // always asks Windows for the monitor containing this editor.
        internal static Func<Rectangle> WorkingAreaForTests = null;

        // What the main window says about a key: "a tecla de gravar" for one
        // of the app's own (null: none). Set by the main window.
        public Func<int, uint, string> AppKeyRole;
        // Lets the app's global keys go while a key is being chosen (true),
        // and takes them back (false): registered, Windows swallows them
        // before the box sees them. Set by the main window.
        public Action<bool> FreeHotkeys;

        // A key cap, big: the key of the chosen step.
        private sealed class KeyCapView : ThemedControl
        {
            public string Key = "";
            public Color Edge = Color.Empty;
            public KeyCapView() { TabStop = false; Size = new Size(40, 40); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                var fill = Theme.Blend(T.Background, Color.Black, 0.25);
                Draw.FillRounded(g, r, Dp.Of(this, 7), fill);
                Draw.StrokeRounded(g, r, Dp.Of(this, 7), Edge.IsEmpty ? T.Border : Edge, 1.4f);
                Draw.Text(g, Key, Key.Length <= 2 ? Fonts.Caption : Fonts.Control, T.Text, r, ContentAlignment.MiddleCenter);
            }
        }

        private void BuildKeys()
        {
            timeline = new StepTimeline { Visible = false };
            timeline.StepClicked += delegate(int i)
            {
                if (i < 0 || i >= _macro.Steps.Count) return;
                list.SelectedIndex = i;
            };
            Controls.Add(timeline);

            keyCard = new Card { Visible = false };
            keyCap = new KeyCapView();
            lblKeyAny = new TextLabel { Text = "Qualquer tecla, menos as do app.", Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted" };
            btnKeySwap = new IconButton { Caption = "Trocar", CaptionFont = Fonts.Control, Role = ButtonRole.Neutral };
            keyCard.Controls.Add(keyCap);
            keyCard.Controls.Add(lblKeyAny);
            keyCard.Controls.Add(btnKeySwap);
            Controls.Add(keyCard);
            btnKeySwap.Click += delegate { SwapKey(); };

            noteCard = new Card { Visible = false };
            lblKeyNote = new TextLabel { Font = Fonts.Small, Wrap = true, Secondary = true, TextAlign = ContentAlignment.MiddleLeft };
            noteCard.Controls.Add(lblKeyNote);
            Controls.Add(noteCard);

            segButton = new Segmented { Stretch = true, Visible = false };
            segButton.SetItems("Botão esquerdo", "Botão direito");
            segButton.SelectedIndexChanged += delegate { ApplyButton(); };
            Controls.Add(segButton);

            // "+ Clique" and "+ Tecla", side by side.
            btnAdd.Caption = "Clique";
            btnAddKey = Btn(Icons.Plus, "Tecla", Px(468 + 122), Px(380), Px(114), ButtonRole.Neutral);
            btnAddKey.Click += delegate { AddKey(); };
        }

        // Only the normal editor scrolls. Its title and Save/Cancel stay put;
        // the on-screen editing palette remains a separate, compact layout.
        private void BuildEditorViewport()
        {
            _editorViewport = new ScrollHost();
            var move = new List<Control>();
            foreach (Control c in Controls)
                if (c != Bar && c != lblHint && c != btnCancel && c != btnClose) move.Add(c);
            foreach (var c in move) _editorViewport.Content.Controls.Add(c);
            Controls.Add(_editorViewport);
            Bar.BringToFront();
        }

        private Rectangle EditorWorkingArea()
        {
            return WorkingAreaForTests != null ? WorkingAreaForTests() : Screen.FromRectangle(Bounds).WorkingArea;
        }

        // Where everything goes: the timeline on top for a macro with keys,
        // and the panel of the chosen step (a key's card, or the mouse's).
        private void LayoutEditor()
        {
            if (_visualMode || timeline == null || _editorViewport == null || _layingOutEditor) return;
            _layingOutEditor = true;
            try
            {
            bool show = _macro.HasKeys;
            int dy = show ? Px(142) : 0;
            var area = EditorWorkingArea();
            var size = new Size(Px(720), Math.Min(Px(610) + dy, Math.Max(Px(160), area.Height)));
            if (ClientSize != size)
            {
                ClientSize = size;
                RefreshBackground();
                UpdateRegion();
            }
            var position = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, Left)),
                                     Math.Max(area.Top, Math.Min(area.Bottom - Height, Top)));
            if (Location != position) Location = position;
            _editorViewport.Bounds = new Rectangle(0, Px(40), ClientSize.Width, Math.Max(1, ClientSize.Height - Px(96)));
            // Sum the individually scaled bounds: at 125%, rounding 514 in
            // one go can be a pixel shorter than the list's Top + Height.
            _editorViewport.ContentHeight = Px(12) + dy + Px(502);
            // Placed whether shown or not: at another scale a hidden control
            // kept its size at 100%.
            timeline.Visible = show;
            timeline.Bounds = new Rectangle(Px(16), Px(10), Px(688), Px(132));

            list.Bounds = new Rectangle(Px(16), Px(12) + dy, Px(436), Px(502));
            lblHint.Bounds = new Rectangle(Px(16), ClientSize.Height - Px(48), Px(436), Px(32));

            var s = Selected;
            bool key = s != null && s.IsKey;
            int x = Px(468), w = Px(236), x2 = Px(468 + 122), half = Px(114);
            lblTitle.Top = Px(10) + dy;
            lblKind.Top = Px(17) + dy;
            segKind.Bounds = new Rectangle(x, Px(44) + dy, w, Px(30));
            int y = Px(84) + dy;

            keyCard.Visible = key;
            noteCard.Visible = key;
            bool mouseButton = !key && _macro.IsDesktop;
            segButton.Visible = mouseButton;
            foreach (Control c in new Control[] { capX, capY, stX, stY, capX2, capY2, stX2, stY2 }) c.Visible = !key;
            // The key's card and note, and the mouse button, placed whether
            // shown or not (the scale, as above).
            keyCard.Bounds = new Rectangle(x, y, w, Px(58));
            keyCap.Bounds = new Rectangle(Px(10), Px(9), Px(40), Px(40));
            btnKeySwap.Bounds = new Rectangle(w - Px(10) - Px(74), Px(13), Px(74), Px(32));
            lblKeyAny.Bounds = new Rectangle(Px(58), Px(6), btnKeySwap.Left - Px(64), Px(46));
            noteCard.Bounds = new Rectangle(x, y + Px(66), w, Px(60));
            lblKeyNote.Bounds = new Rectangle(Px(10), Px(4), w - Px(20), Px(52));
            segButton.Bounds = new Rectangle(x, y, w, Px(28));
            int coordinatesY = y + (mouseButton ? Px(36) : 0);
            capX.Bounds = new Rectangle(x, coordinatesY, half, Px(14));
            capY.Bounds = new Rectangle(x2, coordinatesY, half, Px(14));
            stX.Bounds = new Rectangle(x, coordinatesY + Px(16), half, Px(30));
            stY.Bounds = new Rectangle(x2, coordinatesY + Px(16), half, Px(30));
            capX2.Bounds = new Rectangle(x, coordinatesY + Px(56), half, Px(14));
            capY2.Bounds = new Rectangle(x2, coordinatesY + Px(56), half, Px(14));
            stX2.Bounds = new Rectangle(x, coordinatesY + Px(72), half, Px(30));
            stY2.Bounds = new Rectangle(x2, coordinatesY + Px(72), half, Px(30));
            y = key ? y + Px(134) : coordinatesY + Px(112);
            capDur.Bounds = new Rectangle(x, y, half, Px(14));
            capDelay.Bounds = new Rectangle(x2, y, half, Px(14));
            stDur.Bounds = new Rectangle(x, y + Px(16), half, Px(30));
            stDelay.Bounds = new Rectangle(x2, y + Px(16), half, Px(30));
            y += Px(64);
            btnTest.Bounds = new Rectangle(x, y, half, Px(32));
            btnShow.Bounds = new Rectangle(x2, y, half, Px(32));
            y += Px(40);
            btnUp.Bounds = new Rectangle(x, y, Px(40), Px(32));
            btnDown.Bounds = new Rectangle(Px(468 + 48), y, Px(40), Px(32));
            btnDelete.Bounds = new Rectangle(Px(468 + 96), y, Px(140), Px(32));
            y += Px(40);
            btnAdd.Bounds = new Rectangle(x, y, half, Px(32));
            btnAddKey.Bounds = new Rectangle(x2, y, half, Px(32));
            y += Px(40);
            btnShowAll.Bounds = new Rectangle(x, y, w, Px(32));
            y += Px(40);
            btnFind.Bounds = new Rectangle(x, y, w, Px(32));
            btnFind.Visible = !key;
            btnCancel.Bounds = new Rectangle(x, ClientSize.Height - Px(50), half, Px(34));
            btnClose.Bounds = new Rectangle(x2, ClientSize.Height - Px(50), half, Px(34));
            }
            finally { _layingOutEditor = false; }
        }

        private void SyncTimeline()
        {
            if (timeline == null) return;
            timeline.Steps = _macro.Steps;
            timeline.Selected = list.SelectedIndex;
            timeline.Invalidate();
        }

        // The segmented control of the kind: "Tocar / Segurar" for a key.
        private void SetKindItems(bool key)
        {
            if (key == _keyItems) return;
            _keyItems = key;
            if (key) segKind.SetItems("Tocar", "Segurar");
            else segKind.SetItems("Clique", "Arrastar", "Segurar");
        }

        // How long the key of step `i` stays down: its "Segurar", or from its
        // "Segura" to its "Solta" (0 for a tap).
        private int HoldTimeOf(int i)
        {
            if (i < 0 || i >= _macro.Steps.Count) return 0;
            var s = _macro.Steps[i];
            if (s == null || !s.IsKey) return 0;
            if (s.KindValue == StepKind.Hold) return s.DurationMs;
            if (s.KindValue != StepKind.Down && s.KindValue != StepKind.Up) return 0;
            var pair = Macro.Pairs(_macro.Steps);
            int down = s.KindValue == StepKind.Down ? i : pair[i], up = s.KindValue == StepKind.Up ? i : pair[i];
            if (down < 0 || up < 0) return 0;
            long total;
            var at = Macro.StartTimes(_macro.Steps, out total);
            return (int)Math.Min(int.MaxValue, Math.Max(0, at[up] - at[down]));
        }

        // The key's card and its note.
        private void FillKeyPanel(Step s, int i)
        {
            if (s == null || !s.IsKey) return;
            string name = KeyLook.NameOf(s);
            keyCap.Key = name;
            keyCap.Edge = KeyLook.ColorOf(s);
            keyCap.Invalidate();
            var pair = Macro.Pairs(_macro.Steps);
            string note;
            switch (s.KindValue)
            {
                case StepKind.Hold:
                    note = name + " fica apertada por " + StepTimeline.Seconds(s.DurationMs) + ", sem nada no meio.";
                    break;
                case StepKind.Down:
                    if (pair[i] < 0) note = name + " fica apertada até o fim do ciclo.";
                    else if (pair[i] == i + 1) note = name + " fica apertada até o passo " + (pair[i] + 1) + ", o \"Solta " + name + "\".";
                    else note = "Com " + name + " apertada: " + Span(i + 2, pair[i]) + ". Mudar o \"Segura por\" move só o passo " + (pair[i] + 1) + ", o \"Solta " + name + "\".";
                    break;
                case StepKind.Up:
                    note = pair[i] < 0 ? "Solta " + name + "." :
                           "Solta " + name + ", apertada desde o passo " + (pair[i] + 1) + ". Mudar o \"Segura por\" move este passo.";
                    break;
                default:
                    note = "Aperta e solta " + name + " de uma vez, como um clique de tecla.";
                    break;
            }
            lblKeyNote.Text = note;
        }

        private static string Span(int from, int to)
        {
            return from == to ? "passo " + from : "passos " + from + " a " + to;
        }

        // A key step's fields went into the step. True when handled here.
        private bool ApplyKeyFields(Step s)
        {
            if (s == null || !s.IsKey) return false;
            int i = list.SelectedIndex;
            RememberUndo();
            bool wantHold = segKind.SelectedIndex == 1;
            bool structural = false;
            s.DelayAfterMs = stDelay.Value;
            switch (s.KindValue)
            {
                case StepKind.Tap:
                    if (wantHold)
                    {
                        s.KindValue = StepKind.Hold;
                        s.DurationMs = 1000;
                        structural = true;
                    }
                    break;
                case StepKind.Hold:
                    if (!wantHold) { s.KindValue = StepKind.Tap; s.DurationMs = 0; structural = true; }
                    else
                    {
                        s.DurationMs = Math.Max(MinHoldMs, stDur.Value);
                        if (stDur.Value < MinHoldMs) lblHint.Text = "Segurar dura no mínimo " + MinHoldMs + " ms; menos que isso é um toque.";
                    }
                    break;
                default:
                    if (!wantHold) { PairToTap(i); structural = true; }
                    else SetPairHold(i, stDur.Value);
                    break;
            }
            Changed = true;
            list.Reload();
            if (structural) FillFields();
            else
            {
                // The field shows what the pair holds now (it may have been limited).
                _syncing = true;
                try { stDur.Value = HoldTimeOf(list.SelectedIndex); }
                finally { _syncing = false; }
                FillKeyPanel(Selected, list.SelectedIndex);
                SyncTimeline();
                list.Invalidate();
            }
            return true;
        }

        // "Segura por" of a pair: the pause just before the "Solta" takes the
        // difference, so only the "Solta" moves. It cannot go below zero: the
        // steps in between keep their time.
        private void SetPairHold(int i, int wanted)
        {
            var pair = Macro.Pairs(_macro.Steps);
            var s = _macro.Steps[i];
            int down = s.KindValue == StepKind.Down ? i : pair[i], up = s.KindValue == StepKind.Up ? i : pair[i];
            if (down < 0 || up < 0 || up - 1 < 0) return;
            int now = HoldTimeOf(down);
            var before = _macro.Steps[up - 1];
            long target = (long)before.DelayAfterMs + (wanted - now);
            if (target < 0)
            {
                lblHint.Text = "O que acontece com " + KeyLook.NameOf(s) + " apertada leva " + StepTimeline.Seconds(now - before.DelayAfterMs) +
                               ": segura por no mínimo isso. Para menos, tire passos do meio.";
                target = 0;
            }
            before.DelayAfterMs = (int)Math.Min(Macro.MaxDelayAfterMs, target);
        }

        // "Tocar" on a "Segura" or a "Solta": the pair becomes one tap where
        // the "Segura" was; the "Solta" goes, and its pause joins the step
        // before it, so what follows keeps its time.
        private void PairToTap(int i)
        {
            var pair = Macro.Pairs(_macro.Steps);
            var s = _macro.Steps[i];
            int down = s.KindValue == StepKind.Down ? i : pair[i], up = s.KindValue == StepKind.Up ? i : pair[i];
            if (down < 0)
            {
                s.KindValue = StepKind.Tap;
                return;
            }
            _macro.Steps[down].KindValue = StepKind.Tap;
            _macro.Steps[down].DurationMs = 0;
            if (up > down)
            {
                var gone = _macro.Steps[up];
                if (up - 1 >= 0) _macro.Steps[up - 1].DelayAfterMs = (int)Math.Min(Macro.MaxDelayAfterMs, (long)_macro.Steps[up - 1].DelayAfterMs + gone.DelayAfterMs);
                _macro.Steps.RemoveAt(up);
            }
            list.SelectedIndex = down;
        }

        private void ApplyButton()
        {
            if (_syncing) return;
            var s = Selected;
            if (s == null || s.IsKey) return;
            RememberUndo();
            s.Button = segButton.SelectedIndex == 1 ? "right" : null;
            Changed = true;
            list.Invalidate();
            lblKind.Text = s.ActionLabel().ToUpperInvariant();
            SyncTimeline();
        }

        // A "Segura" or a "Solta" is removed with its other half.
        private bool DeletePair(int i)
        {
            var s = i >= 0 && i < _macro.Steps.Count ? _macro.Steps[i] : null;
            if (s == null || !s.IsKey || (s.KindValue != StepKind.Down && s.KindValue != StepKind.Up)) return false;
            var pair = Macro.Pairs(_macro.Steps);
            int other = pair[i];
            RememberUndo();
            int first = other >= 0 ? Math.Min(i, other) : i, second = other >= 0 ? Math.Max(i, other) : -1;
            if (second >= 0) _macro.Steps.RemoveAt(second);
            _macro.Steps.RemoveAt(first);
            Changed = true;
            list.Reload();
            list.SelectedIndex = _macro.Steps.Count > 0 ? Math.Min(first, _macro.Steps.Count - 1) : -1;
            FillFields();
            lblHint.Text = other >= 0 ? "Saíram o \"Segura " + KeyLook.NameOf(s) + "\" e o \"Solta " + KeyLook.NameOf(s) + "\": um não fica sem o outro."
                                      : "Passo removido.";
            RefreshOverlayAfterMutation();
            return true;
        }

        // Validate the proposed sequence, not just a pair in isolation. A
        // second Down/Tap/Hold while that physical key is held would either
        // be dropped by sanitization or release the outer hold prematurely.
        internal static string KeySequenceProblem(IList<Step> steps, Func<int, uint, string> appKeyRole, out int bad)
        {
            bad = -1;
            var held = new List<Step>();
            var starts = new List<int>();
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s == null || !s.IsKey) continue;
                bad = i;
                int at = held.FindIndex(s.SameKey);
                string name = KeyLook.NameOf(s);
                if (s.KindValue == StepKind.Up)
                {
                    if (at < 0) return "O \"Solta " + name + "\" não pode vir antes do \"Segura " + name + "\". Ajuste o par antes de salvar.";
                    held.RemoveAt(at);
                    starts.RemoveAt(at);
                    continue;
                }
                if (at >= 0) return name + " já fica apertada desde o passo " + (starts[at] + 1) + ". Coloque este passo depois do \"Solta " + name + "\".";
                if (s.KindValue != StepKind.Down && s.KindValue != StepKind.Tap && s.KindValue != StepKind.Hold)
                    return "O tipo desta tecla não é válido. Troque ou remova o passo antes de salvar.";
                var actual = s.Clone();
                actual.KeyVk = KeyNames.EffectiveVk(s, IntPtr.Zero, false);
                if (actual.KeyVk == 0) return "Não consegui identificar a tecla do passo " + (i + 1) + ". Use Trocar para escolhê-la de novo.";
                uint mods = Player.ModifiersOf(held);
                if (KeyNames.IsWindows(actual.KeyVk) || Recorder.IsSystemCombo(actual.KeyVk, mods))
                    return "O passo " + (i + 1) + " formaria um atalho do Windows com as teclas já seguradas. A alteração não foi aplicada.";
                string role = appKeyRole == null ? null : appKeyRole(actual.KeyVk, mods);
                if (role != null) return "O passo " + (i + 1) + " formaria " + role + " do MacroTouch com as teclas já seguradas. A alteração não foi aplicada.";
                if (s.KindValue == StepKind.Down) { held.Add(actual); starts.Add(i); }
            }
            if (held.Count > 0)
            {
                bad = starts[0];
                return "Falta o \"Solta " + KeyLook.NameOf(held[0]) + "\" do passo " + (bad + 1) + ". Ajuste o par antes de salvar.";
            }
            bad = -1;
            return null;
        }

        private bool KeysSafeOrSay(IList<Step> steps, bool select)
        {
            int bad;
            string why = KeySequenceProblem(steps, AppKeyRole, out bad);
            if (why == null && steps.Count <= Macro.MaxStepCount) return true;
            if (why == null) why = "Este macro chegou ao limite de passos. Remova um passo antes de adicionar outro.";
            if (select && bad >= 0) { list.SelectedIndex = bad; FillFields(); }
            if (_visualMode) lblVisualHint.Text = why + " Use Voltar para ajustar os passos.";
            else lblHint.Text = why;
            return false;
        }

        // A move must leave all key lifetimes valid, including other pairs
        // of the same key and shortcuts composed with a held modifier.
        private bool MoveBreaksPair(int i, int j)
        {
            var proposed = new List<Step>(_macro.Steps);
            var s = proposed[i]; proposed[i] = proposed[j]; proposed[j] = s;
            return !KeysSafeOrSay(proposed, false);
        }

        // "+ Tecla": the key pressed in the little window, after the chosen
        // step, as a tap or held; with Shift, Ctrl or Alt held, each of them
        // as a "Segura" before it and a "Solta" after it.
        private void AddKey()
        {
            int at = list.SelectedIndex >= 0 ? list.SelectedIndex + 1 : _macro.Steps.Count;
            string where = list.SelectedIndex >= 0 ? "depois do passo " + (list.SelectedIndex + 1) : "no fim";
            KeyPickForm f;
            if (!PickKey("Adicionar tecla", where, false, out f)) return;
            using (f)
            {
                var added = new List<Step>();
                foreach (var m in f.Box.Mods)
                    added.Add(new Step { KeyVk = m[0], KeyScan = m[1], KeyName = KeyNames.Name(m[0], m[1]), KindValue = StepKind.Down });
                var key = new Step { KeyVk = f.Box.Vk, KeyScan = f.Box.Scan, KeyName = KeyNames.Name(f.Box.Vk, f.Box.Scan) };
                key.KindValue = f.Hold ? StepKind.Hold : StepKind.Tap;
                key.DurationMs = f.Hold ? Math.Max(MinHoldMs, f.HoldMs) : 0;
                added.Add(key);
                for (int k = f.Box.Mods.Count - 1; k >= 0; k--)
                {
                    var m = f.Box.Mods[k];
                    added.Add(new Step { KeyVk = m[0], KeyScan = m[1], KeyName = KeyNames.Name(m[0], m[1]), KindValue = StepKind.Up });
                }
                added[added.Count - 1].DelayAfterMs = 1000;
                var proposed = new List<Step>(_macro.Steps);
                proposed.InsertRange(at, added);
                if (!KeysSafeOrSay(proposed, false)) return;
                RememberUndo();
                _macro.Steps.InsertRange(at, added);
                Changed = true;
                list.Reload();
                list.SelectedIndex = at + f.Box.Mods.Count;
                FillFields();
                lblHint.Text = "Tecla " + f.Box.Combo + " adicionada " + where + ".";
                RefreshOverlayAfterMutation();
            }
        }

        // "Trocar": another key for the chosen step (and its other half).
        private void SwapKey()
        {
            var s = Selected;
            if (s == null || !s.IsKey) return;
            int i = list.SelectedIndex;
            KeyPickForm f;
            if (!PickKey("Trocar a tecla", "do passo " + (i + 1), true, out f)) return;
            using (f)
            {
                var pair = Macro.Pairs(_macro.Steps);
                string before = KeyLook.NameOf(s);
                var proposed = new List<Step>(_macro.Steps);
                foreach (int k in new[] { i, pair[i] })
                {
                    if (k < 0) continue;
                    var t = proposed[k] = _macro.Steps[k].Clone();
                    t.KeyVk = f.Box.Vk;
                    t.KeyScan = f.Box.Scan;
                    t.KeyName = KeyNames.Name(f.Box.Vk, f.Box.Scan);
                }
                if (!KeysSafeOrSay(proposed, false)) return;
                RememberUndo();
                foreach (int k in new[] { i, pair[i] })
                {
                    if (k < 0) continue;
                    var t = _macro.Steps[k];
                    t.KeyVk = proposed[k].KeyVk;
                    t.KeyScan = proposed[k].KeyScan;
                    t.KeyName = proposed[k].KeyName;
                }
                Changed = true;
                list.Reload();
                FillFields();
                lblHint.Text = "Passo " + (i + 1) + ": " + before + " virou " + KeyLook.NameOf(s) + ".";
            }
        }

        // For the tests: answers the key window instead of the person (null
        // in the app). Gets the window, sets its box, returns the answer.
        internal static Func<KeyPickForm, DialogResult> PickKeyForTests = null;

        private bool PickKey(string title, string subtitle, bool change, out KeyPickForm form)
        {
            form = new KeyPickForm(_theme, _settings, title, subtitle, change, AppKeyRole);
            try
            {
                form.PlaceOver(this);
                if (FreeHotkeys != null) try { FreeHotkeys(true); } catch { }
                try
                {
                    var answer = PickKeyForTests != null ? PickKeyForTests(form) : form.ShowDialog(this);
                    if (answer == DialogResult.OK && form.Box.Has && form.Refusal() == null) return true;
                }
                finally { if (FreeHotkeys != null) try { FreeHotkeys(false); } catch { } }
            }
            catch
            {
                form.Dispose();
                form = null;
                throw;
            }
            form.Dispose();
            form = null;
            return false;
        }
    }
}
