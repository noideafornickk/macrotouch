using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        // The wide Controle is a layout of the existing controls, not another
        // page or another runner. A single scrollable surface keeps the core
        // and its configuration reachable on short / high-DPI screens.
        //
        // 3.5.18, the approved study "Controle ampliado": with room enough it
        // has a layout of its own. The slots side by side over the whole width;
        // the card with the game's faded picture at the top right and Rodar
        // with its tiles under it; under the card what the automation does
        // (its steps, read only, or how an auto-clicker clicks, or the ways to
        // fill an empty slot); the panel beside it or, put away, a short "Como
        // roda" inside the card. The same controls as the small window, laid
        // out otherwise. A narrower area keeps the 3.5.17 column.
        private ScrollHost controlWorkspace;
        private PageHeader controlHeader;
        private const int ControlWorkspaceMax = 810;
        private const int ControlWideCore = 440;
        private const int ControlWideDrawer = 320;
        private const int ControlWideGap = 18;

        private enum WideKind { None, Narrow, Full }
        internal enum WideContent { Empty, Steps, AutoClick }
        private WideKind _wideKind = WideKind.None;
        private bool WideFull { get { return _wideKind == WideKind.Full; } }

        // The full layout, in pixels at 100%.
        private const int FullPad = 24, FullTop = 20, FullGap = 16, FullBottom = 20;
        private const int FullSlotsH = 64, FullHeroH = 228, FullHeroPad = 22, FullColumnGap = 24;
        private const int FullPlayW = 300;           // Rodar and its tiles
        private const int FullTextMin = 300;         // the card's words, at least
        private const int FullSummaryW = 250;        // "Como roda" inside the card
        internal const int FullMainMin = FullHeroPad * 2 + FullTextMin + FullColumnGap + FullPlayW;
        private const int FullDrawer = 320, FullDrawerGap = 20, FullDrawerStackedW = 560, FullDrawerStackedH = 460;
        private const int FullTwoBlocks = 1016;      // the steps go in two blocks from this width
        private const int FullEmptyCardsH = 112;
        private int _heroTextW;
        private bool _arrangingWideSummary;

        // Under the card, in the full layout.
        private TextLabel lblWideCap;
        private LinkText lnkWideSteps;
        private StepList stepsView;
        private TextLabel lblWideFoot;
        private KvBlock kvAutoInterval, kvAutoButton, kvAutoWhere, kvAutoWindow;
        private ActionCard cardPickLibrary, cardRecordNew, cardNewAuto;
        // ... and in the card.
        private RunSummaryBox runSummary;
        private ChipLabel lblRecorded;

        private void BuildControlWorkspace()
        {
            controlWorkspace = new ScrollHost { Visible = false, TabStop = false };
            Controls.Add(controlWorkspace);
            controlHeader = new PageHeader
            {
                Title = "Controle",
                Subtitle = "Macros simples e autoclique."
            };
            controlWorkspace.Content.Controls.Add(controlHeader);

            lblWideCap = new TextLabel { Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            lnkWideSteps = new LinkText();
            stepsView = new StepList { ReadOnly = true, Stretch = true, TabStop = false };
            lblWideFoot = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", Ellipsis = true };
            kvAutoInterval = new KvBlock();
            kvAutoButton = new KvBlock();
            kvAutoWhere = new KvBlock();
            kvAutoWindow = new KvBlock();
            cardPickLibrary = new ActionCard { Icon = Icons.Folder, Caption = "Escolher da Biblioteca", Note = "Seus macros e fluxos salvos." };
            cardRecordNew = new ActionCard { Icon = Icons.Record, Caption = "Gravar um macro", DangerTone = true };
            cardNewAuto = new ActionCard { Icon = Icons.Cursor, Caption = "Criar um autoclique", Note = "Clica sozinho a cada intervalo, sem gravar nada." };
            foreach (var c in BelowCard) { c.Visible = false; pnlMain.Controls.Add(c); }
            picker.BringToFront();   // the list of Trocar stays over the whole core

            runSummary = new RunSummaryBox { Visible = false };
            lblRecorded = new ChipLabel { Visible = false };
            cardSel.Controls.Add(runSummary);
            cardSel.Controls.Add(lblRecorded);

            lnkWideSteps.Click += delegate { StepsTileClicked(); };
            cardPickLibrary.Click += delegate { OpenPicker(cardPickLibrary); };
            cardRecordNew.Click += delegate { RecordTileClicked(); };
            // Modo > Autoclique, with every check the panel's choice makes.
            cardNewAuto.Click += delegate { segWhere.SelectedIndex = 2; };
            runSummary.Open.Click += delegate { SetDrawer(true); };
            _tips.SetToolTip(runSummary.Open, "Abrir o painel Como rodar ao lado");
            _tips.SetToolTip(cardNewAuto, "O mesmo que escolher Autoclique em Modo, no painel Como rodar");
        }

        // What the full layout shows under the card (one kind at a time).
        private Control[] BelowCard
        {
            get
            {
                return new Control[] { lblWideCap, lnkWideSteps, stepsView, lblWideFoot, kvAutoInterval, kvAutoButton,
                                       kvAutoWhere, kvAutoWindow, cardPickLibrary, cardRecordNew, cardNewAuto };
            }
        }

        internal WideContent CurrentWideContent
        {
            get
            {
                var m = Sel.Macro;
                if (m.IsAutoClick) return WideContent.AutoClick;
                return m.IsEmpty && string.IsNullOrEmpty(Sel.Path) ? WideContent.Empty : WideContent.Steps;
            }
        }

        // What brings the panel back: the "Como roda" of the card, or the line
        // under it (the small window's, and the full layout's when the card
        // has no room for it).
        private Control DrawerOpener
        {
            get { return WideFull && runSummary.Visible ? (Control)runSummary.Open : btnSummary; }
        }

        private void LayoutControlWorkspace(Size size, int bodyH, int railCol, int top)
        {
            bool wideControl = WideNow && !OnPage;
            if (!wideControl)
            {
                // The small window retains its original coordinates and drawer
                // slide. Reparent only when the presentation actually changes.
                if (pnlMain.Parent != this) pnlMain.Parent = this;
                if (pnlDrawer.Parent != this) pnlDrawer.Parent = this;
                controlWorkspace.Visible = false;
                pnlDrawer.Floating = false;
                SetWideKind(WideKind.None);
                return;
            }

            var content = controlWorkspace.Content;
            if (pnlMain.Parent != content) pnlMain.Parent = content;
            if (pnlDrawer.Parent != content) pnlDrawer.Parent = content;
            controlWorkspace.Visible = true;
            pnlDrawer.Floating = true;

            int actualW = IsHandleCreated ? Math.Min(size.Width, ClientSize.Width) : size.Width;
            controlWorkspace.Bounds = new Rectangle(railCol, top,
                Math.Max(1, actualW - railCol), Math.Max(1, bodyH));
            int viewW = controlWorkspace.ClientSize.Width;
            bool full = viewW - Px(FullPad) * 2 >= Px(FullMainMin);
            SetWideKind(full ? WideKind.Full : WideKind.Narrow);
            if (full) { LayoutControlFull(viewW, controlWorkspace.ClientSize.Height); return; }

            int room = Math.Max(1, viewW - Px(32));
            bool columns = _drawerOpen && room >= Px(CoreW + ControlWideDrawer + ControlWideGap);
            int totalW = columns ? Math.Min(Px(ControlWorkspaceMax), room)
                                 : Math.Min(Px(ControlWideCore), room);
            int coreW = columns ? totalW - Px(ControlWideDrawer + ControlWideGap) : totalW;
            int x = (viewW - totalW) / 2;
            controlHeader.Bounds = new Rectangle(x + Px(12), Px(16), Math.Max(1, totalW - Px(24)), Px(50));
            int coreY = controlHeader.Bottom + Px(8);
            int coreH = CoreHeight - Px(TitleH);
            pnlMain.Bounds = new Rectangle(x, coreY, coreW, coreH);

            int bottom = pnlMain.Bottom;
            if (_drawerOpen)
            {
                int drawerY = columns ? coreY + Px(12) : pnlMain.Bottom + Px(12);
                int drawerH = coreH - Px(24);
                // Taller monitors give the existing drawer more useful room;
                // short monitors scroll the workspace instead of cutting it.
                if (columns)
                    drawerH = Math.Max(drawerH, controlWorkspace.ClientSize.Height - drawerY - Px(16));
                pnlDrawer.Bounds = new Rectangle(columns ? pnlMain.Right + Px(ControlWideGap) : x + Px(12),
                    drawerY, columns ? Px(ControlWideDrawer) : Math.Max(1, totalW - Px(24)), drawerH);
                bottom = Math.Max(bottom, pnlDrawer.Bottom);
            }
            controlWorkspace.ContentHeight = bottom + Px(16);
        }

        // The pieces the full layout draws otherwise: the slots as cards of
        // their own, the lower tiles, the picture starting higher, the info
        // line centred beside the tiles. All of it goes back for the others.
        private void SetWideKind(WideKind kind)
        {
            bool full = kind == WideKind.Full;
            bool changed = kind != _wideKind;
            _wideKind = kind;
            controlHeader.Visible = kind == WideKind.Narrow;
            Control slotsHome = full ? (Control)controlWorkspace.Content : pnlMain;
            if (cardSlots.Parent != slotsHome) cardSlots.Parent = slotsHome;
            cardSlots.Bare = full;
            lblSlotsCap.Visible = !full;
            slotRow0.CardStyle = full;
            slotRow1.CardStyle = full;
            btnAddSlot.CardStyle = full;
            foreach (var t in new[] { btnEditSteps, btnRecord, btnSwap }) t.Horizontal = full;
            cardSel.MarkTop = full ? -66 : -46;
            lblInfo.TextAlign = full ? ContentAlignment.MiddleLeft : ContentAlignment.TopLeft;
            if (!full)
            {
                foreach (var c in BelowCard) c.Visible = false;
                runSummary.Visible = false;
                lblRecorded.Visible = false;
            }
            if (!changed) return;
            RefreshSlots();   // a card's lines are not a row's
            RefreshWide();
            // The chip's words follow the room (ShowScreenChip).
            if (ChipIsScreen && !_recording && !_disposedOrClosing) ShowScreenChip();
        }

        private bool SummaryInCard(int mainW)
        {
            return !_drawerOpen && mainW - Px(FullHeroPad * 2) >= Px(FullTextMin + FullColumnGap + FullColumnGap + FullPlayW) + SummaryWidth;
        }

        private int SummaryWidth { get { return Math.Max(Px(FullSummaryW), runSummary.PreferredSummaryWidth); } }

        private bool SummaryLineShown(int mainW) { return !_drawerOpen && !SummaryInCard(mainW); }

        private void LayoutControlFull(int viewW, int viewH)
        {
            int pad = Px(FullPad), gap = Px(FullGap);
            int room = viewW - pad * 2;
            bool columns = _drawerOpen && room >= Px(FullMainMin + FullDrawerGap + FullDrawer);
            int mainW = columns ? room - Px(FullDrawerGap + FullDrawer) : room;
            cardSlots.Bounds = new Rectangle(pad, Px(FullTop), room, Px(FullSlotsH));
            int y0 = cardSlots.Bottom + gap;
            // The core fills the height of the view; below its least height
            // the page scrolls instead of squeezing the steps away.
            int mainH = Math.Max(MinCoreHeight(mainW), viewH - y0 - Px(FullBottom));
            pnlMain.Bounds = new Rectangle(pad, y0, mainW, mainH);
            int bottom = pnlMain.Bottom;
            if (_drawerOpen)
            {
                pnlDrawer.Bounds = columns
                    ? new Rectangle(pnlMain.Right + Px(FullDrawerGap), y0, Px(FullDrawer), mainH)
                    : new Rectangle(pad, pnlMain.Bottom + gap, Math.Min(room, Px(FullDrawerStackedW)), Px(FullDrawerStackedH));
                bottom = Math.Max(bottom, pnlDrawer.Bottom);
            }
            controlWorkspace.ContentHeight = bottom + Px(FullBottom);
        }

        // The card, the line under it when shown, and the least of what goes
        // under them: three rows of steps, an auto-clicker's four boxes, or
        // the three ways to fill an empty slot.
        private int MinCoreHeight(int mainW)
        {
            int h = Px(FullHeroH) + Px(FullGap);
            if (SummaryLineShown(mainW)) h += Px(44) + Px(FullGap);
            switch (CurrentWideContent)
            {
                case WideContent.Steps:
                    return h + Px(18 + 8) + stepsView.HeaderHeight + stepsView.RowHeight * 3 + Px(4) + Px(8 + 18);
                case WideContent.AutoClick:
                    return h + Px(18 + 8) + AutoBoxesHeight(mainW) + Px(8 + 18);
                default:
                    int cw = (mainW - Px(24)) / 3, ch = Px(FullEmptyCardsH);
                    foreach (var c in new[] { cardPickLibrary, cardRecordNew, cardNewAuto }) ch = Math.Max(ch, c.PreferredHeightFor(cw));
                    return h + ch;
            }
        }

        private int AutoBoxesHeight(int w)
        {
            int half = (w - Px(12)) / 2, other = w - half - Px(12);
            int h1 = Math.Max(kvAutoInterval.PreferredHeightFor(half), kvAutoButton.PreferredHeightFor(other));
            int h2 = Math.Max(kvAutoWhere.PreferredHeightFor(half), kvAutoWindow.PreferredHeightFor(other));
            return h1 + Px(12) + h2;
        }

        private void LayoutCoreFull()
        {
            int w = pnlMain.Width;
            LayoutSlotsStrip();
            cardSel.Bounds = new Rectangle(0, 0, w, Px(FullHeroH));
            LayoutHeroFull(w);
            int y = cardSel.Bottom + Px(FullGap);
            bool line = SummaryLineShown(w);
            btnSummary.Visible = line;
            if (line)
            {
                btnSummary.Bounds = new Rectangle(0, y, w, Px(44));
                y = btnSummary.Bottom + Px(FullGap);
            }
            LayoutBelowCard(y, w, Math.Max(0, pnlMain.Height - y));
        }

        // The two slots in halves; "+ 2ª vaga" takes the second half while
        // there is one slot.
        private void LayoutSlotsStrip()
        {
            int w = cardSlots.Width, h = cardSlots.Height, gap = Px(12);
            int half = (w - gap) / 2;
            bool two = TwoSlots;
            addDivider.Visible = false;
            slotRow0.Bounds = new Rectangle(0, 0, half, h);
            slotRow1.Visible = two;
            btnAddSlot.Visible = !two;
            var second = new Rectangle(half + gap, 0, w - half - gap, h);
            if (two) slotRow1.Bounds = second;
            else btnAddSlot.Bounds = second;
            RefreshSlotActions();
        }

        // The card in a grid: the words on the left (the eyebrow, the name, the
        // line under it; the state with its chips level with Rodar; the info
        // line level with the tiles), Rodar and its tiles at the bottom right
        // under the game's picture, and "Como roda" between them while the
        // panel is put away and the card is wide enough.
        private void LayoutHeroFull(int w)
        {
            int pad = Px(FullHeroPad), playW = Px(FullPlayW), gap = Px(FullColumnGap);
            bool summary = SummaryInCard(w);
            int playX = w - pad - playW;
            int summaryX = playX - gap - SummaryWidth;
            int textRight = (summary ? summaryX : playX) - gap;
            _heroTextW = Math.Max(Px(40), textRight - pad);
            lblSelCap.Bounds = new Rectangle(pad, Px(20), _heroTextW, Px(14));
            PlaceFlowTag();
            lblTitle.Bounds = new Rectangle(pad, Px(38), _heroTextW, Px(32));
            lblSub.Bounds = new Rectangle(pad, Px(74), _heroTextW, Px(18));
            btnPlay.Bounds = new Rectangle(playX, Px(100), playW, Px(56));
            LayoutHeroTilesFull();
            lblInfo.Bounds = new Rectangle(pad, Px(162), _heroTextW, Px(50));
            runSummary.Visible = summary;
            if (summary) runSummary.Bounds = new Rectangle(summaryX, Px(20), SummaryWidth, Px(FullHeroH - 40));
            LayoutStatusRowFull();
            bool titleCut = Draw.MeasureText(lblTitle.Text, lblTitle.Font, 0f).Width > lblTitle.Width;
            _tips.SetToolTip(lblTitle, titleCut ? lblTitle.Text : "");
        }

        // The tiles share Rodar's width by what their words need: a flow's
        // "Ver no mapa" or "Diagnóstico" is longer than "Passos", and equal
        // thirds cut it. The rest of the width goes to them in equal parts.
        private void LayoutHeroTilesFull()
        {
            int pad = Px(FullHeroPad), playW = Px(FullPlayW), gap = Px(8), y = Px(166), h = Px(42);
            var tiles = _macro.IsAutoClick ? new[] { btnEditSteps, btnSwap } : new[] { btnEditSteps, btnRecord, btnSwap };
            int room = playW - gap * (tiles.Length - 1), need = 0;
            var widths = new int[tiles.Length];
            for (int i = 0; i < tiles.Length; i++) { widths[i] = tiles[i].MinimumWidthForCaption; need += widths[i]; }
            if (need > room) for (int i = 0; i < tiles.Length; i++) widths[i] = room / tiles.Length;
            else for (int i = 0; i < tiles.Length; i++) widths[i] += (room - need) / tiles.Length;
            int x = cardSel.Width - pad - playW, right = x + playW;
            for (int i = 0; i < tiles.Length; i++)
            {
                int w = i == tiles.Length - 1 ? right - x : widths[i];
                tiles[i].Bounds = new Rectangle(x, y, w, h);
                x += w + gap;
            }
        }

        // The dot, the state, then the chip and "Gravado em", in a line level
        // with Rodar. As in the small window, the state's words win over the
        // chips: "Gravado em" goes first, then the chip.
        private void LayoutStatusRowFull()
        {
            int pad = Px(FullHeroPad), y = Px(117);
            int right = pad + _heroTextW;
            dotStatus.Bounds = new Rectangle(pad - Px(2), y + Px(4), Px(14), Px(14));
            int textX = pad + Px(20);
            int headW = Draw.MeasureText(lblStatus.Text ?? "", lblStatus.Font, 0f).Width + Px(2);
            lblStatus.Bounds = new Rectangle(textX, y, Math.Max(Px(40), Math.Min(headW, right - textX)), Px(22));
            int x = lblStatus.Right + Px(10);
            bool back = BackToFlowShown;
            btnBackToFlow.Visible = back;
            if (back)
                btnBackToFlow.Bounds = new Rectangle(x, y - Px(1), Math.Max(Px(40), Math.Min(btnBackToFlow.NaturalWidth, right - x)), Px(24));
            bool chip = !back && !string.IsNullOrEmpty(lblEmu.Text);
            int chipW = chip ? Math.Min(lblEmu.PreferredChipWidth, right - x) : 0;
            if (chipW < Px(84)) chip = false;
            lblEmu.Visible = chip;
            if (chip)
            {
                lblEmu.Bounds = new Rectangle(x, y - Px(1), chipW, Px(24));
                x = lblEmu.Right + Px(8);
            }
            int recW = lblRecorded.PreferredChipWidth;
            bool rec = !back && !string.IsNullOrEmpty(lblRecorded.Text) && x + recW <= right;
            lblRecorded.Visible = rec;
            if (rec) lblRecorded.Bounds = new Rectangle(x, y - Px(1), recW, Px(24));
        }

        // Under the card: the steps (with the link to edit them and a line of
        // facts under them), an auto-clicker's four boxes, or the three ways
        // to fill an empty slot.
        private void LayoutBelowCard(int y, int w, int h)
        {
            var kind = CurrentWideContent;
            foreach (var c in BelowCard) c.Visible = false;
            int capH = Px(18), capGap = Px(8), footH = Px(18), footGap = Px(8);
            if (kind == WideContent.Empty)
            {
                int g = Px(12), cw = (w - g * 2) / 3, ch = Px(FullEmptyCardsH);
                foreach (var c in new[] { cardPickLibrary, cardRecordNew, cardNewAuto }) ch = Math.Max(ch, c.PreferredHeightFor(cw));
                cardPickLibrary.Bounds = new Rectangle(0, y, cw, ch);
                cardRecordNew.Bounds = new Rectangle(cw + g, y, cw, ch);
                cardNewAuto.Bounds = new Rectangle((cw + g) * 2, y, w - (cw + g) * 2, ch);
                cardPickLibrary.Visible = cardRecordNew.Visible = cardNewAuto.Visible = true;
                return;
            }
            lblWideCap.Visible = true;
            lblWideFoot.Visible = true;
            if (kind == WideContent.Steps)
            {
                lnkWideSteps.Visible = true;
                int lw = lnkWideSteps.Width;
                lnkWideSteps.Location = new Point(w - lw - Px(2), y + (capH - lnkWideSteps.Height) / 2);
                lblWideCap.Bounds = new Rectangle(Px(2), y, Math.Max(Px(40), w - lw - Px(16)), capH);
                int listY = y + capH + capGap;
                int listH = Math.Max(stepsView.HeaderHeight + stepsView.RowHeight + Px(4), h - (listY - y) - footGap - footH);
                stepsView.Columns = w >= Px(FullTwoBlocks) ? 2 : 1;
                stepsView.Bounds = new Rectangle(0, listY, w, listH);
                stepsView.Visible = true;
                lblWideFoot.Bounds = new Rectangle(Px(2), stepsView.Bottom + footGap, w - Px(4), footH);
                return;
            }
            lblWideCap.Bounds = new Rectangle(Px(2), y, w - Px(4), capH);
            int gx = Px(12), half = (w - gx) / 2, other = w - half - gx;
            int gy = y + capH + capGap;
            int h1 = Math.Max(kvAutoInterval.PreferredHeightFor(half), kvAutoButton.PreferredHeightFor(other));
            kvAutoInterval.Bounds = new Rectangle(0, gy, half, h1);
            kvAutoButton.Bounds = new Rectangle(half + gx, gy, other, h1);
            int gy2 = gy + h1 + Px(12);
            int h2 = Math.Max(kvAutoWhere.PreferredHeightFor(half), kvAutoWindow.PreferredHeightFor(other));
            kvAutoWhere.Bounds = new Rectangle(0, gy2, half, h2);
            kvAutoWindow.Bounds = new Rectangle(half + gx, gy2, other, h2);
            foreach (var k in new[] { kvAutoInterval, kvAutoButton, kvAutoWhere, kvAutoWindow }) k.Visible = true;
            lblWideFoot.Bounds = new Rectangle(Px(2), gy2 + h2 + footGap, w - Px(4), footH);
        }

        // The words and the data of the full layout: the selected slot's
        // steps, an auto-clicker's four facts, the three ways to fill an empty
        // slot, the "Como roda" of the card and the size it was recorded at.
        private void RefreshWide()
        {
            if (stepsView == null) return;
            var m = Sel.Macro;
            bool blank = m.IsEmpty && string.IsNullOrEmpty(Sel.Path);
            lblRecorded.Text = !blank && !m.IsAutoClick && !string.IsNullOrEmpty(m.Resolution)
                ? "Gravado em " + m.Resolution.Replace('x', '×') : "";
            _tips.SetToolTip(lblRecorded, lblRecorded.Text.Length > 0 ? "A tela (ou o Android) tinha este tamanho quando o macro foi gravado." : "");
            var key = SlotPlayKey(_sel);
            string stopAll = _settings.RecordKey != null && _settings.RecordKey.IsBound ? _settings.RecordKey.Display() : "";

            switch (CurrentWideContent)
            {
                case WideContent.Steps:
                    stepsView.Steps = m.Steps;
                    stepsView.Reload();
                    lblWideCap.Text = "O QUE ELE FAZ";
                    lnkWideSteps.Text = Sel.HasFlow ? (Sel.Running ? "Abrir o diagnóstico" : "Ver no mapa") : "Editar em Passos";
                    int n = m.Steps.Count;
                    string foot = (n == 1 ? "1 passo" : n + " passos") + " · ciclo de " + FormatSeconds(m.CycleMs(m.Speed)) + " · só leitura";
                    if (!m.IsDesktop) foot += " · posições da tela do Android";
                    if (Sel.HasFlow)
                    {
                        int r = Sel.Flow.AllReactions().Count;
                        foot = "Fluxo: começa pelo " + m.Name + " · " + (r == 1 ? "1 reação" : r + " reações") + " · " + foot;
                    }
                    lblWideFoot.Text = foot;
                    break;
                case WideContent.AutoClick:
                    lblWideCap.Text = "COMO ELE CLICA";
                    Kv(kvAutoInterval, "Intervalo", m.IntervalShort, null, "entre um clique e o próximo");
                    Kv(kvAutoButton, "Botão", m.RightButton ? "Direito" : "Esquerdo", null, "o botão do mouse que ele repete");
                    Kv(kvAutoWhere, "Onde", "Onde o mouse estiver", null, "não move o mouse: clica onde o ponteiro está");
                    KvWindowOf(kvAutoWindow, m);
                    lblWideFoot.Text = "Para parar: " + (key != null && key.IsBound ? key.Display() + " para esta vaga" : "o botão Parar") +
                                       (stopAll.Length > 0 ? ", " + stopAll + " para tudo." : ".");
                    break;
                default:
                    cardRecordNew.Note = Desktop ? "Grava os cliques e as teclas na tela do PC." : "Grava os toques dentro do BlueStacks.";
                    break;
            }
            foreach (var k in new[] { kvAutoInterval, kvAutoButton, kvAutoWhere, kvAutoWindow }) k.Invalidate();
            _tips.SetToolTip(lblWideFoot, lblWideFoot.Text);
            cardRecordNew.Enabled = CanPressRecord;
            string why;
            cardNewAuto.Enabled = !Sel.Running && !_recording && CanSelectMode(_sel, 2, out why);
            cardPickLibrary.Enabled = !Sel.Running && !_recording;
            foreach (var c in new[] { cardPickLibrary, cardRecordNew, cardNewAuto }) c.Invalidate();
            bool hadSummaryLine = WideFull && SummaryLineShown(pnlMain.Width);
            RefreshRunSummary(key, stopAll);
            if (WideFull && !_arrangingWideSummary)
            {
                _arrangingWideSummary = true;
                try
                {
                    // A different slot's shortcut may move Como roda out of the
                    // card. Rebudget the page's height too, so its steps and the
                    // scroll range do not keep the previous, shorter layout.
                    if (hadSummaryLine != SummaryLineShown(pnlMain.Width))
                        LayoutControlFull(controlWorkspace.ClientSize.Width, controlWorkspace.ClientSize.Height);
                    LayoutCoreFull();
                }
                finally { _arrangingWideSummary = false; }
            }
        }

        // "Como roda" of the card: the panel's own names and icons, the
        // values the line under the small card shows, and the keys.
        private void RefreshRunSummary(Hotkey key, string stopAll)
        {
            var m = Sel.Macro;
            var parts = SummaryParts(m, Desktop);
            runSummary.Lines.Clear();
            Action<Card, string> line = delegate(Card row, string value)
            {
                runSummary.Lines.Add(new RunSummaryBox.Line { Icon = _rowIcon[row].Icon, Name = _rowCap[row].Text, Value = value });
            };
            line(rowMode, parts[0]);
            if (m.IsAutoClick)
            {
                line(rowInterval, m.IntervalShort);
                line(rowButton, m.RightButton ? "Direito" : "Esquerdo");
            }
            else
            {
                line(rowSpeed, parts[1]);
                line(rowLoop, parts[2]);
            }
            var keys = new List<string>();
            if (key != null && key.IsBound) keys.Add(key.Display());
            if (stopAll.Length > 0) keys.Add(stopAll);
            runSummary.Lines.Add(keys.Count > 0
                ? new RunSummaryBox.Line { Icon = Icons.Keyboard, Name = "Teclas", Keys = keys.ToArray() }
                : new RunSummaryBox.Line { Icon = Icons.Keyboard, Name = "Teclas", Value = "nenhuma" });
            runSummary.Invalidate();
        }
    }
}
