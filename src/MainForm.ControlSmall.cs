using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        // 3.6: the small window's Controle. One macro has the whole card: what
        // it does at a glance, Rodar, and what can be done with it. The two
        // lines over the card are for two at once; with nothing here yet, the
        // first page of the wide Controle takes the whole window.
        private StepsGlance glance;
        private IconButton btnSlotMore;
        private TextLabel lblHow;          // in lblInfo's place while it says nothing: what Rodar does
        private bool _smallFirst;          // the first page is on
        private string _glanceDrawn = "", _heroDrawn = "";

        private void BuildControlSmall()
        {
            glance = new StepsGlance();
            btnSlotMore = HeadButton(Icons.More, "", ButtonRole.Neutral);
            btnSlotMore.AccessibleName = "Mais ações";
            btnSlotMore.Click += delegate { OpenSlotMenu(_sel, btnSlotMore); };
            _tips.SetToolTip(btnSlotMore, "Mais ações");
            lblHow = new TextLabel { Font = Fonts.Info, Muted = true, Wrap = true, TextAlign = ContentAlignment.TopLeft, Visible = false };
            foreach (Control c in new Control[] { glance, btnSlotMore, lblHow }) cardSel.Controls.Add(c);
        }

        // Called by RefreshFull whenever something it shows may have changed.
        private void DrawSmall()
        {
            ForgetMode();
            _fullView = CurrentFullView;
            bool first = _fullView == FullView.Welcome;
            if (first != _smallFirst)
            {
                var focused = KeyboardFocus.Remembered(this);
                bool goes = focused != null && pnlMain.Contains(focused);
                _smallFirst = first;
                _fullSaid = "";
                _fullSeen = NewsKey;
                LayoutCore();
                if (goes && !focused.CanSelect)
                {
                    Control to = first ? fullWelcome.Record : btnPlay.CanSelect ? (Control)btnPlay : btnSwap;
                    if (to.CanSelect) to.Select();
                }
            }
            if (first) { FillWelcome(); FillNotice(FullView.Welcome); return; }
            if (fullNotice.Text.Length > 0) HideNotice();
            if (Sel.Status == "Pronto" && lblStatus.Text != ReadyWords) { lblStatus.Text = ReadyWords; LayoutStatusRow(); }
            FillHero();
            FillGlance();
            string says = lblInfo.Text.Length == 0 ? SmallSays() : "";
            if (lblHow.Text != says) { lblHow.Text = says; _tips.SetToolTip(lblHow, says == Adb.LastLocateReason ? says : ""); }
            lblHow.Visible = says.Length > 0;
            lblInfo.Visible = says.Length == 0;
            btnSlotMore.Enabled = !_recording && !Sel.Running;
        }

        // How the headline says that nothing is going on. Without BlueStacks
        // Rodar is off: ready it is not.
        private string ReadyWords
        {
            get { return !Sel.Macro.HasContent ? "Nada para rodar ainda" : NoEmulatorFor(Sel.Macro) ? "BlueStacks não encontrado" : "Pronto para rodar"; }
        }

        private bool NoEmulatorFor(Macro m) { return _adb == null && !UsesMouse(m); }

        // Why there is no BlueStacks to play in, or what to do about it.
        private static string NoEmulatorWords
        {
            get { return Adb.LastLocateReason ?? "Ele toca dentro do BlueStacks. Instale ou abra o BlueStacks e tente de novo."; }
        }

        // The name and where it runs.
        private void FillHero()
        {
            var s = Sel;
            var m = s.Macro;
            ReadSlotDoc(_sel);
            bool two = TwoSlots, blank = IsBlank(s), fresh = _recording && _recordAsNew && !_pickingApp;
            string name = fresh || (blank && (_recording || HeldForFlow(_sel))) ? "Macro novo" : !blank ? MacroName(s) : m.IsAutoClick ? "Autoclique" : two ? "Lado livre" : "Nenhum macro aqui";
            string where = blank ? (m.IsAutoClick ? "Autoclique" : Desktop ? "Tela do PC" : "Emulador") + (two && !_recording ? " · escolha um macro ou grave um novo" : "")
                         : two || s.HasFlow ? _fullFacts[_sel] : WhereRuns(s);
            string side = two ? "Lado " + (_sel + 1) : "";
            string drawn = name + "|" + where + "|" + side + "|" + lblTitle.Width;
            if (drawn == _heroDrawn) return;
            _heroDrawn = drawn;
            lblSelCap.Text = side;
            lblTitle.Text = name;
            lblSub.Prefix = where;
            lblSub.Suffix = "";
            lblSub.Icon = null;
            lblSub.Invalidate();
            _tips.SetToolTip(lblTitle, Draw.MeasureText(name, lblTitle.Font, 0f).Width > lblTitle.Width ? name : "");
            _tips.SetToolTip(lblSub, lblSub.CutReport() != null ? where : "");
        }

        // What it does: the picture with its clicks, or what goes on instead.
        private void FillGlance()
        {
            if (TwoSlots) return;
            var s = Sel;
            var m = s.Macro;
            StepScene scene = null;
            Bitmap picture = null;
            string sign = "", head, body = "";
            if (_recording)
            {
                sign = _pickingApp ? Icons.Window : Icons.Record;
                head = _pickingApp ? "Clique na janela do jogo" : "Jogue como sempre";
                body = _pickingApp ? "Esse clique só escolhe onde o autoclique vai rodar." : !_macro.HasContent ? "Ele guarda os cliques, as teclas e as pausas."
                     : _recordAsNew ? MacroName(s) + " continua na Biblioteca." : "Vai ficar no lugar de " + MacroName(s) + ". A versão de agora vai para a Lixeira.";
            }
            else if (IsBlank(s) && HeldForFlow(_sel))
            {
                sign = Icons.Flow;
                head = "Para " + (string.IsNullOrEmpty(_flowRecord.Target.FlowName) ? "o fluxo" : _flowRecord.Target.FlowName);
                body = ForFlowPart(_flowRecord.Target);
            }
            else if (IsBlank(s))
            {
                sign = Desktop ? Icons.Monitor : Icons.Hand;
                head = "Grave um ou escolha um que você já tem";
                body = Desktop ? "Na tela do PC ele usa o mouse de verdade." : "No emulador ele toca dentro do BlueStacks e o mouse fica livre.";
            }
            else if (s.Running && s.Track != null)
            {
                // Where the flow is, in the strip's words.
                var at = s.Track.Line(Environment.TickCount);
                sign = Icons.Flow;
                head = at.Bold;
                body = at.Rest.Length > 0 ? char.ToUpper(at.Rest[0]) + at.Rest.Substring(1) : "";
            }
            else if (m.IsAutoClick)
            {
                sign = Icons.Cursor;
                head = "Um clique a cada " + m.IntervalShort;
                body = "Com o " + m.ButtonLabel + ", onde o mouse estiver" + (m.IsBound ? ", só com o " + m.AppName + " na frente." : ", na janela que estiver na frente.");
            }
            else
            {
                scene = _fullScenes[_sel];
                picture = _fullPictures[_sel].Of(m);
                head = s.HasFlow ? "Começa por " + m.Name : StepScene.Facts(m) + " por volta";
                body = !s.HasFlow ? scene.Sorts() : s.Flow.MainOnce ? "Ele roda uma vez; depois o fluxo olha a tela e decide." : "Ele repete enquanto o fluxo olha a tela e decide.";
            }
            string drawn = string.Join("|", new object[] { sign, head, body, _recording, scene == null ? "" : _fullDocs[_sel], picture == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(picture) });
            if (drawn == _glanceDrawn) return;
            _glanceDrawn = drawn;
            glance.Show(scene, picture, sign, _recording && !_pickingApp, head, body);
            _tips.SetToolTip(glance, glance.Cut ? head + ". " + body : "");
        }

        // Under the headline while the window has nothing of its own to say:
        // why it was refused, how the last run went, what Rodar does.
        private string SmallSays()
        {
            var s = Sel;
            if (_recording || IsBlank(s)) return "";
            if (s.RefusedWhy.Length > 0) return s.RefusedDetail ?? "";
            if (s.EndedBadly && !s.Running) return s.EndedInfo ?? "";
            if (!s.Running && NoEmulatorFor(s.Macro)) return NoEmulatorWords;
            string key = KeyOf(_sel), does = DoesWords(s.Macro.IsAutoClick, UsesMouse(s.Macro), key);
            return s.Running ? RunSays(s, true, does) : EndSays(s, does);
        }

        // What was done, or why not, in the card's headline and the words
        // under it.
        private void SaySmall(string text)
        {
            int cut = text.IndexOf(". ");
            string head = (cut > 0 ? text.Substring(0, cut) : text).TrimEnd('.');
            bool fits = Draw.MeasureText(head, lblStatus.Font, 0f).Width <= cardSel.Width - Px(34 + 14 + 8);
            SetStatus(fits ? head : "Atenção", _theme.Text);
            lblInfo.Text = fits ? (cut > 0 ? text.Substring(cut + 2) : "") : text;
        }

        // ---------------------------------------------------------------------------
        // Layout

        private int SlotsCardHeight { get { return 134; } }
        // The card alone also has the glance, and no side to tell.
        private const int HeroHeight = 293, HeroAlone = 373, AddLine = 42;
        private int HeroDrop { get { return TwoSlots ? 0 : Px(HeroAlone - HeroHeight); } }
        private int CoreHeight { get { return Px(TitleH + 12 + (TwoSlots ? SlotsCardHeight + 8 + HeroHeight : HeroAlone + 8 + AddLine) + 8 + 44 + 12); } }

        private void LayoutCore()
        {
            if (WideFull) return;   // MainForm.ControlFull.cs has its own
            bool two = TwoSlots, first = _smallFirst;
            cardSlots.Visible = two;
            cardSel.Visible = btnSummary.Visible = !first;
            btnAddSlot.Visible = !two && !first;
            Put(fullWelcome, first);
            int w = pnlMain.Width - Px(24), x = Px(12), y = Px(12);
            if (first) fullWelcome.Bounds = new Rectangle(x, y, w, Math.Max(1, pnlMain.Height - y - Px(12)));
            else
            {
                if (two)
                {
                    cardSlots.Bounds = new Rectangle(x, y, w, Px(SlotsCardHeight));
                    LayoutSlotsCard(w);
                    y = cardSlots.Bottom + Px(8);
                }
                cardSel.Bounds = new Rectangle(x, y, w, Px(two ? HeroHeight : HeroAlone));
                LayoutHero(w);
                y = cardSel.Bottom + Px(8);
                if (!two)
                {
                    btnAddSlot.Bounds = new Rectangle(x, y, w, Px(AddLine));
                    y = btnAddSlot.Bottom + Px(8);
                }
                btnSummary.Bounds = new Rectangle(x, y, w, Px(44));
            }
            RefreshFull();
        }

        private void LayoutSlotsCard(int w)
        {
            lblSlotsCap.Bounds = new Rectangle(Px(14), Px(12), Px(180), Px(16));
            int y = Px(40);
            slotRow0.Bounds = new Rectangle(Px(1), y, w - Px(2), Px(46));
            slotRow1.Bounds = new Rectangle(Px(1), y + Px(46), w - Px(2), Px(46));
            RefreshSlotActions();
        }

        private void LayoutHero(int w)
        {
            int pad = Px(14), inner = w - pad * 2, more = Px(30), top = Px(TwoSlots ? 29 : 12);
            lblSelCap.Visible = TwoSlots;
            lblSelCap.Bounds = new Rectangle(pad, Px(12), inner, Px(16));
            btnSlotMore.Bounds = new Rectangle(w - pad - more, top, more, more);
            lblTitle.Bounds = new Rectangle(pad, top, inner - more - Px(8), Px(31));
            lblSub.Bounds = new Rectangle(pad, top + Px(33), inner, Px(18));
            glance.Visible = !TwoSlots;
            glance.Bounds = new Rectangle(pad, Px(74), inner, Px(StepsGlance.High));
            LayoutStatusRow();
            btnPlay.Bounds = new Rectangle(pad, Px(156) + HeroDrop, inner, Px(50));
            LayoutHeroTiles();
        }
    }
}
