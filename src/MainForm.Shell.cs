using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // The 3.0 window, the approved redesign (study 12):
    //
    //   rail | title bar ("MacroTouch · page")                    | – ×
    //        | core: Automações, the selected automation, ⚙ line | drawer
    //
    // The rail on the left holds the places and the settings topics; a page
    // (Biblioteca, Fluxos, Teclas, Ao rodar, Se travar, Janela, Aparência,
    // Ajuda) takes the core's place and the window grows to the right. The
    // drawer "Como rodar · Detalhes" opens from the ⚙ line beside the core.
    // The core never moves on the screen: a pinned rail grows the window to
    // the left, pages and the drawer grow it to the right.
    //
    // Only this layer changed. The model, the player and the guards are those
    // of 2.9.16, reached through the same points (RefreshAll, RefreshSlots,
    // UpdateCompact, SetStatus, RefusePlay and the player's events).
    public partial class MainForm : IPageHost
    {
        // --- sizes of the design, in pixels at 100% ---------------------------
        private const int CoreW = 400, DrawerW = 400, PageW = 740, TitleH = 36, PageH = 618;

        // --- controls ------------------------------------------------------------
        private RailBar rail;
        private Panel pnlMain, pnlCompact, pnlPages;
        private DrawerPane pnlDrawer;
        private PageFader cover;   // puts a relayout on screen in one step
        private Card cardSlots;
        private TextLabel lblSlotsCap;
        private SlotRow slotRow0, slotRow1;
        private Divider addDivider;
        private IconButton btnClearSlot, btnDropSlot;
        private ActionCard btnAddSlot;   // a card of its own beside the first slot in the wide Controle
        private const string AddSlotNote = "Rodar duas automações ao mesmo tempo: uma no emulador e uma usando o mouse";
        private HeroCard cardSel;
        private TextLabel lblSelCap, lblTitle;
        private FlowTag tagFlow;   // 3.5.8: beside lblSelCap when the slot holds a flow
        // 3.5.8: the camera beta (3.6.0, paused) is not offered in this line.
        internal static readonly bool CameraBetaShown = false;
        private SubLine lblSub;
        private PulseDot dotStatus;
        private TextLabel lblStatus, lblInfo;
        private ChipLabel lblEmu;
        private PlayButton btnPlay;
        private TileButton btnEditSteps, btnRecord, btnSwap;
        private SummaryLine btnSummary;
        private MacroPicker picker;
        // drawer: Como rodar
        private TabStrip drawerTabs;
        private IconButton btnDrawerClose;
        private Divider drawerLine;
        private ScrollHost drawerRun, drawerDetails;
        private TextLabel lblDrTop;
        private Card runPanel;
        private Card rowMode, rowSpeed, rowLoop, rowInterval, rowButton;
        private readonly List<Divider> _runLines = new List<Divider>();
        private readonly Dictionary<Card, TextLabel> _rowDesc = new Dictionary<Card, TextLabel>();
        private readonly Dictionary<Card, IconView> _rowIcon = new Dictionary<Card, IconView>();
        private readonly Dictionary<Card, TextLabel> _rowCap = new Dictionary<Card, TextLabel>();
        private Segmented segSpeed, segLoop, segWhere, segUnit, segButton;
        private Stepper stpLoop, stpInterval;
        private TextLabel lblLoopUnit;
        private IconView lblSpeedWarn;
        private TipBox tipRun;
        private Card guidePreparation;
        private TextLabel lblGuideChoice, lblGuideHelp, lblGuidePhoto;
        private ToggleSwitch swGuideBeforePlay;
        private IconButton btnPrepareMacro, btnGuidePhoto;
        private bool _syncingGuideChoice, _showGuidePreparation;
        // drawer: Detalhes
        private KvBlock kvTarget, kvCoords, kvRecorded, kvFile, kvKeys;
        private LinkText lnkKeys;
        private TextLabel lblKeysCap, lblActionsCap, lblUnbindNote, lblDetailsEmpty;
        private TextLabel lblKbCap;            // 3.5.20: TECLADO NA TELA, under the slot's keys
        private KeysOverlayChoice kbChoice;
        private bool _syncingKb;
        private IconButton btnSaveCopy, btnExport, btnFolder, btnCamera, btnUnbind, btnVisualReference;
        // the strip (the shrunk window), as in 2.9
        private TextLabel lblCompactMain, lblCompactSub, lblCompact2Main, lblCompact2Sub, lblCompactKey, lblCompact2Key;
        private TextLabel lblCompactLine;   // 3.4: the line below, while recording
        private PulseDot dotCompact, dotCompact2;
        private ImageView imgCompact, imgCompact2;
        private IconButton btnCompactStop, btnCompactExpand, btnCompactStop2;
        // pages
        private LibraryPage pageLibrary;
        private FlowsPage pageFlows;
        private WindowPage pageWindow;
        private readonly Dictionary<string, PageBase> _pages = new Dictionary<string, PageBase>();

        private string _page = "controle";      // "controle", or the key of the page on screen
        private bool _drawerOpen;
        // Where the core sits on the screen (its left edge, the window's top).
        // Pages, the drawer and a pinned rail grow the window around it.
        private Point _anchor = new Point(int.MinValue, int.MinValue);
        private bool _placing;
        private bool _laidTwo, _laidAuto;       // what the core was last laid out for
        private WideContent _laidContent;       // 3.5.18: and what the wide Controle showed under the card

        private bool OnPage { get { return _page != "controle"; } }
        private readonly Dictionary<Control, string> _rowTips = new Dictionary<Control, string>();

        internal static readonly string[] SettingsKeys = { "teclas", "aorodar", "setravar", "janela", "aparencia" };

        // ---------------------------------------------------------------------------
        // Building

        private void BuildUi()
        {
            // Every size in this window is set at run time through Px(), so
            // WinForms must not scale the tree a second time.
            AutoScaleMode = AutoScaleMode.None;
            Text = "MacroTouch " + OtherCopies.MyVersion;   // taskbar and Alt+Tab say which version this is
            ClientSize = new Size(456, 549);
            ApplyWindowOpacity(_settings.Opacity / 100.0);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            _tips = new ToolTip();
            _drawerOpen = _settings.OpenMode == "full" || (_settings.OpenMode == "last" && _settings.DrawerOpen);

            Bar.Dock = DockStyle.None;
            Bar.ShowAppDot = false;
            Bar.Title = "MacroTouch";

            BuildRail();
            BuildCore();
            BuildDrawer();
            BuildControlWorkspace();
            BuildPages();
            BuildStrip();

            cover = new PageFader();
            Controls.Add(cover);
            cover.BringToFront();

            WireRunControls();

            _recorder.CountChanged += delegate(int n)
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke((Action)delegate { OnRecordCount(n); });
                else OnRecordCount(n);
            };
            WireRecorder();

            // Only the strip fades in under the mouse: the timer runs while it
            // is on screen (EnterCompact/ExitCompact), not 7 times a second
            // for the whole session.
            _hoverTimer = new Timer { Interval = 150 };
            _hoverTimer.Tick += delegate { HoverTick(); };

            // The free half of "is anything still happening?": compares the
            // screen with itself every few seconds. Costs nothing and needs no
            // network, so it is on by default.
            _watchTimer = new Timer { Interval = 20000 };
            _watchTimer.Tick += delegate { WatchTick(); };
            _watchTimer.Start();

            _emuTimer = new Timer { Interval = 6000 };
            _emuTimer.Tick += delegate
            {
                if (ChipIsScreen) { if (!_recording && !_disposedOrClosing) ShowScreenChip(); }
                else if (!EmulatorBusy && !_recording && !_dialogOpen && !OnPage) CheckEmulatorAsync();
            };
            _emuTimer.Start();

            // The run's clock on the info line and the strip, once a second
            // while something runs (only then): it used to move once per
            // cycle, and a cycle of minutes looked stuck.
            _clockTimer = new Timer { Interval = 1000 };
            _clockTimer.Tick += delegate { ClockTick(); };

            // The timers are not components of the form: without this they
            // kept ticking on a disposed window, and the hover timer of one
            // disposed in compact mode threw on every tick. The same goes for
            // what a close would release (a window disposed without closing,
            // as the tests do): the map, the mouse hook of a take, the
            // emulator's shell.
            Disposed += delegate
            {
                _disposedOrClosing = true;
                CloseVisualGuide();
                ReleaseKeepAwake();
                for (int i = 0; i < 2; i++) _slots[i].Player.Stop();
                for (int i = 0; i < 2; i++) _slots[i].Player.StopAndWait(3000);
                DisposeRoundTake();
                _hoverTimer.Dispose();
                _watchTimer.Dispose();
                _emuTimer.Dispose();
                _clockTimer.Dispose();
                _railTween.Dispose();
                _railSlide.Dispose();
                _windowTween.Dispose();
                _pickerTween.Dispose();
                if (_overlay != null) _overlay.Dispose();
                _recorder.Dispose();
                // 3.4: the strip's clock while recording, and the keyboard on
                // the screen (a window of its own: nothing else closes it).
                if (_recordClock != null) _recordClock.Dispose();
                if (_keysOverlay != null) _keysOverlay.Dispose();
                if (_tips != null) _tips.Dispose();
                if (_adb != null) _adb.Dispose();
            };

            Load += delegate { OnLoaded(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { OnClosingForm(e); };
        }

        private void BuildRail()
        {
            rail = new RailBar { Version = OtherCopies.MyVersion };
            rail.Add("controle", Icons.Control, "Controle", false);
            rail.Add("biblioteca", Icons.Folder, "Biblioteca", false);
            rail.Add("fluxos", Icons.Flow, "Fluxos", false);
            rail.AddSeparator("Configurações");
            rail.Add("teclas", Icons.Keyboard, "Teclas", false);
            rail.Add("aorodar", Icons.Sliders, "Ao rodar", false);
            rail.Add("setravar", Icons.Eye, "Se travar", false);
            rail.Add("janela", Icons.Window, "Janela", false);
            rail.Add("aparencia", Icons.Palette, "Aparência", false);
            rail.AddSeparator("");
            rail.Add("ajuda", Icons.Help, "Ajuda", false);
            rail.Mode = _settings.RailMode;
            rail.Selected = "controle";
            // A macro driving the real mouse would pass its own pointer over
            // the rail: it stays shut while one runs.
            rail.CanOpen = delegate { return !MouseMacroRunning && !_compact; };
            rail.ItemClicked += delegate(object s, string key) { GoToPage(key); };
            rail.PinClicked += delegate { TogglePin(); };
            rail.OpenChanged += delegate { PlaceRail(true); };
            // 3.5.16: □ on the bar (or a double click on it) on every page but Controle.
            Bar.MaximizeClicked += delegate { ToggleWideFromBar(); };
            Controls.Add(rail);
        }

        private bool MouseMacroRunning
        {
            get
            {
                for (int i = 0; i < 2; i++)
                    if (_slots[i].Running && UsesMouse(_slots[i].Macro)) return true;
                return false;
            }
        }

        private void BuildCore()
        {
            pnlMain = new ClearPanel();
            Controls.Add(pnlMain);

            // Automações: one line per slot, always (a single slot too), and
            // "+ 2ª vaga" under it.
            cardSlots = new Card();
            pnlMain.Controls.Add(cardSlots);
            lblSlotsCap = new TextLabel { Text = "AUTOMAÇÕES", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            cardSlots.Controls.Add(lblSlotsCap);
            btnClearSlot = new IconButton { Caption = "Remover", Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control, Visible = false };
            btnDropSlot = new IconButton { Caption = "Fechar 2ª vaga", Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control, Visible = false };
            cardSlots.Controls.Add(btnClearSlot);
            cardSlots.Controls.Add(btnDropSlot);
            slotRow0 = new SlotRow { Number = 1 };
            slotRow1 = new SlotRow { Number = 2, TopLine = true };
            cardSlots.Controls.Add(slotRow0);
            cardSlots.Controls.Add(slotRow1);
            addDivider = new Divider();
            cardSlots.Controls.Add(addDivider);
            btnAddSlot = new ActionCard
            {
                CardStyle = false, Centered = true, Dashed = true, Note = AddSlotNote,
                Icon = Icons.Plus, Caption = "2ª vaga", Role = ButtonRole.Ghost, CornerRadius = 0, CaptionFont = Fonts.Where
            };
            cardSlots.Controls.Add(btnAddSlot);
            btnClearSlot.BringToFront();
            btnDropSlot.BringToFront();
            slotRow0.Click += delegate { ClickSlot(0); };
            slotRow1.Click += delegate { ClickSlot(1); };
            slotRow0.RenameRequested += delegate { RenameControlSlot(0); };
            slotRow1.RenameRequested += delegate { RenameControlSlot(1); };
            btnAddSlot.Click += delegate { AddSecondSlot(); };
            btnClearSlot.Click += delegate { ClearSelectedSlot(); };
            btnDropSlot.Click += delegate { DropSecondSlot(); };
            _tips.SetToolTip(btnAddSlot, AddSlotNote);
            _tips.SetToolTip(btnClearSlot, "Remover desta vaga; o arquivo continua na Biblioteca");
            _tips.SetToolTip(btnDropSlot, "Fechar a segunda vaga vazia; os arquivos continuam na Biblioteca");

            // The selected automation: its name, where it runs, what it is
            // doing, Rodar, and Passos · Regravar · Trocar.
            cardSel = new HeroCard();
            pnlMain.Controls.Add(cardSel);
            lblSelCap = new TextLabel { Font = Fonts.Eyebrow, LetterSpacing = 0.6f, AutoColor = false };
            tagFlow = new FlowTag { Visible = false };
            lblTitle = new TextLabel { Font = Fonts.Hero, Ellipsis = true };
            lblSub = new SubLine();
            dotStatus = new PulseDot();
            lblStatus = new TextLabel { Text = "Pronto", Font = Fonts.StatusLine };
            lblInfo = new TextLabel { Font = Fonts.Info, Muted = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
            // Anything but the run's own line, written while the selected slot
            // runs, is held there a moment (ShowRunLine).
            lblInfo.TextChanged += delegate
            {
                if (_tips != null) _tips.SetToolTip(lblInfo, "");
                if (lblInfo.Text != _runLineShown && Sel.Running) _infoHeldUntil = DateTime.UtcNow.AddMilliseconds(InfoHoldMs);
            };
            lblEmu = new ChipLabel();
            // 3.5: while a macro is recorded for a flow, the way back to it.
            btnBackToFlow = new IconButton { Icon = Icons.Flow, Caption = "Voltar ao fluxo", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Visible = false };
            btnBackToFlow.Click += delegate { BackToFlow(); };
            btnPlay = new PlayButton { Icon = Icons.Play, Caption = "Rodar" };
            btnEditSteps = new TileButton { Icon = Icons.List, Caption = "Passos" };
            btnRecord = new TileButton { Icon = Icons.Record, Caption = "Regravar", Role = ButtonRole.DangerOutline };
            btnSwap = new TileButton { Icon = Icons.Swap, Caption = "Trocar" };
            foreach (Control c in new Control[] { lblSelCap, tagFlow, lblTitle, lblSub, dotStatus, lblStatus, lblInfo, lblEmu, btnBackToFlow, btnPlay, btnEditSteps, btnRecord, btnSwap })
                cardSel.Controls.Add(c);
            cardSel.Glow = btnPlay;
            btnPlay.Click += delegate { TogglePlay(); };
            btnRecord.Click += delegate { RecordTileClicked(); };
            btnEditSteps.Click += delegate { StepsTileClicked(); };
            btnSwap.Click += delegate { OpenPicker(); };
            _tips.SetToolTip(btnRecord, "A tecla de gravar também para tudo, com qualquer macro rodando");
            _tips.SetToolTip(btnSwap, "Trocar a automação desta vaga (a atual fica salva na Biblioteca)");

            // The line that opens the drawer beside the window.
            btnSummary = new SummaryLine();
            pnlMain.Controls.Add(btnSummary);
            btnSummary.Click += delegate { SetDrawer(!_drawerOpen); };

            picker = new MacroPicker { ReturnFocus = btnSwap };
            pnlMain.Controls.Add(picker);
            picker.BringToFront();
            // 3.5.19: a flow opened while the list still unrolls: it ends
            // unrolled first, then grows from there.
            picker.RowsChanging += delegate { _pickerTween.Finish(); };
            picker.Picked += delegate(object s, LibraryEntry entry)
            {
                if (!entry.IsFlow) { LoadIntoSelected(entry.Path); return; }
                string why;
                if (LoadFlowIntoSelected(entry.Path, out why)) KeepChoiceIn(_sel);
                else if (why != null)
                {
                    SetStatus("Fluxo não entrou na vaga", _theme.Warning);
                    lblInfo.Text = why;
                }
            };
            picker.ManageRequested += delegate { GoToPage("biblioteca"); };
            picker.AutoClickRequested += delegate { NewAutoClick(); };
            picker.NewMacroRequested += delegate { NewMacro(); };
        }

        // Gravar / Regravar / Ensaiar. The wide Controle's "Gravar um macro"
        // (an empty slot) does the same.
        private void RecordTileClicked()
        {
            if (_mode == Mode.Recording) StopRecording();
            // The tile only records. Stopping everything is the KEY's job
            // (ToggleRecord: the way out when the mouse is not yours); from
            // the tile, with the other slot running, that stopped its macro.
            // Here it says why it cannot record now (RecordingBlocked).
            // 3.5.8: a flow's tile is Ensaiar (its main is recorded on its map).
            else if (_mode == Mode.Idle && Sel.HasFlow) RehearseSlotFlow();
            else if (_mode == Mode.Idle && !_macro.IsAutoClick) BeginRecordFlow();
        }

        // Passos / Escolher janela / Ver no mapa / Diagnóstico. The wide
        // Controle's link over the steps ("Editar em Passos") does the same.
        private void StepsTileClicked()
        {
            if (_pickingApp) { StopRecording(); return; }
            if (Sel.HasFlow && Sel.Running) { OpenRunningFlowDiagnostic(); return; }
            if (Sel.HasFlow && _mode == Mode.Idle) { OpenSlotFlowOnMap(); return; }   // 3.5.8: Ver no mapa
            if (Sel.HasFlow) return;
            if (_macro.IsAutoClick) StartPick(); else OpenEditor();
        }

        // A line of Como rodar, as in the mock: the icon and the name, the
        // control beside them on the same line, a short line of help under
        // the control. The lines share one panel, a divider between them; the
        // longer explanation stays in the tooltip of the name.
        private Card DrawerRow(string icon, string caption, string tip, params Control[] ctls)
        {
            var row = new Card { InputStyle = true, Alpha = 0, ShowBorder = false, Radius = 0 };
            var ic = new IconView { Icon = icon };
            var cap = new TextLabel { Text = caption, Font = Fonts.Semi };
            var d = new TextLabel { Text = "", Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted", TextAlign = ContentAlignment.TopLeft };
            row.Controls.Add(ic);
            row.Controls.Add(cap);
            foreach (var c in ctls) row.Controls.Add(c);
            row.Controls.Add(d);
            _rowIcon[row] = ic;
            _rowCap[row] = cap;
            _rowDesc[row] = d;
            _tips.SetToolTip(cap, tip);
            runPanel.Controls.Add(row);
            return row;
        }

        // The help under each control says what the choice made means.
        private void RefreshRunTexts()
        {
            if (rowMode == null) return;
            var m = _macro;
            _rowDesc[rowMode].Text = m.IsAutoClick ? "Repete um botão onde o ponteiro estiver."
                                   : Desktop ? "Usa o mouse de verdade enquanto roda."
                                   : "Toques dentro do BlueStacks; o mouse fica livre.";
            _rowDesc[rowSpeed].Text = "Encurta as pausas e os trajetos entre os cliques.";
            _rowDesc[rowLoop].Text = m.LoopMode == "time" ? "Para sozinho depois dos minutos escolhidos."
                                                          : "Repete o ciclo até você apertar Parar.";
            _rowDesc[rowInterval].Text = "Tempo entre um clique e o próximo.";
            _rowDesc[rowButton].Text = "Qual botão do mouse o autoclique aperta.";
            if (pnlDrawer != null && pnlDrawer.Visible && drawerRun.Visible) LayoutRunView();
        }

        private void BuildDrawer()
        {
            pnlDrawer = new DrawerPane { Visible = false };
            Controls.Add(pnlDrawer);
            drawerTabs = new TabStrip();
            drawerTabs.Items.Add("Como rodar");
            drawerTabs.Items.Add("Detalhes");
            drawerTabs.SelectedIndex = _settings.DrawerTab == "details" ? 1 : 0;
            pnlDrawer.Controls.Add(drawerTabs);
            btnDrawerClose = new IconButton { Icon = Icons.Right, Role = ButtonRole.Ghost, CornerRadius = 6 };
            pnlDrawer.Controls.Add(btnDrawerClose);
            _tips.SetToolTip(btnDrawerClose, "Fechar a gaveta");
            drawerLine = new Divider();
            pnlDrawer.Controls.Add(drawerLine);
            drawerTabs.SelectedIndexChanged += delegate
            {
                _settings.DrawerTab = drawerTabs.SelectedIndex == 1 ? "details" : "run";
                _settings.Save();
                LayoutDrawer();
                PresentLayoutAtOnce();
            };
            btnDrawerClose.Click += delegate { SetDrawer(false); };

            // Como rodar
            drawerRun = new ScrollHost();
            pnlDrawer.Controls.Add(drawerRun);
            lblDrTop = new TextLabel { Font = Fonts.Capsule, Muted = true, Ellipsis = true };
            drawerRun.Content.Controls.Add(lblDrTop);
            runPanel = new Card { InputStyle = true, Radius = 10 };
            drawerRun.Content.Controls.Add(runPanel);

            segWhere = new Segmented { ItemPadding = 8 };
            segWhere.SetItems("Emulador", "Tela do PC", "Autoclique");
            segWhere.FitWidth();
            rowMode = DrawerRow(Icons.Monitor, "Modo",
                "Emulador: toques dentro do BlueStacks, mouse livre. Tela do PC: mouse real. Autoclique: repete um botão onde o ponteiro estiver.", segWhere);

            segSpeed = new Segmented { ItemPadding = 8 };
            segSpeed.SetItems("0,5x", "1x", "2x", "5x", "10x");
            segSpeed.FitWidth();
            lblSpeedWarn = new IconView { Icon = Icons.Warning, Visible = false };
            rowSpeed = DrawerRow(Icons.Speed, "Velocidade",
                "Encurta as pausas e os trajetos entre as ações. Tecla segurada, e o que acontece enquanto ela está apertada, fica no tempo gravado.", segSpeed, lblSpeedWarn);

            segLoop = new Segmented { ItemPadding = 8 };
            segLoop.SetItems("Até parar", "Tempo");
            segLoop.FitWidth();
            stpLoop = new Stepper { Minimum = 1, Maximum = 100000 };
            lblLoopUnit = new TextLabel { Text = "min", Font = Fonts.Small, Secondary = true };
            rowLoop = DrawerRow(Icons.Repeat, "Repetir",
                "Até parar repete o ciclo até você apertar Parar; Tempo encerra sozinho depois dos minutos escolhidos.", segLoop, stpLoop, lblLoopUnit);

            stpInterval = new Stepper { Minimum = 10, Maximum = 600000, Increment = 10 };
            // Milliseconds for a fast clicker, seconds for "once every 5 s":
            // the unit follows the value, so a macro saved in seconds comes
            // back reading in seconds.
            segUnit = new Segmented { ItemPadding = 8 };
            segUnit.SetItems("ms", "s");
            segUnit.FitWidth();
            rowInterval = DrawerRow(Icons.Speed, "Intervalo", "Tempo entre um clique e o próximo. De 10 ms a 600 s.", stpInterval, segUnit);

            segButton = new Segmented { ItemPadding = 8 };
            segButton.SetItems("Esquerdo", "Direito");
            segButton.FitWidth();
            rowButton = DrawerRow(Icons.Cursor, "Botão", "Qual botão do mouse o autoclique repete.", segButton);

            for (int i = 0; i < 4; i++)
            {
                var line = new Divider();
                runPanel.Controls.Add(line);
                _runLines.Add(line);
            }

            tipRun = new TipBox();
            drawerRun.Content.Controls.Add(tipRun);

            // Preparation is a property of the selected macro, next to how it
            // runs. The photo is optional; a steps-only guide remains useful.
            guidePreparation = new Card { InputStyle = true, Radius = 10, Visible = false };
            lblGuideChoice = new TextLabel { Text = "Mostrar guia antes de rodar", Font = Fonts.Semi,
                Wrap = true, TextAlign = ContentAlignment.TopLeft };
            lblGuideHelp = new TextLabel { Text = "Você ajusta a câmera e confirma o início.", Font = Fonts.Small,
                Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
            lblGuidePhoto = new TextLabel { Font = Fonts.Small, Muted = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
            swGuideBeforePlay = new ToggleSwitch { AccessibleName = "Mostrar guia antes de rodar" };
            btnPrepareMacro = new IconButton { Icon = Icons.Eye, Caption = "Preparar macro", CaptionFont = Fonts.Control };
            btnGuidePhoto = new IconButton { Icon = Icons.Photo, Caption = "Trocar foto", CaptionFont = Fonts.Control };
            foreach (Control c in new Control[] { lblGuideChoice, lblGuideHelp, lblGuidePhoto,
                swGuideBeforePlay, btnPrepareMacro, btnGuidePhoto }) guidePreparation.Controls.Add(c);
            drawerRun.Content.Controls.Add(guidePreparation);
            swGuideBeforePlay.CheckedChanged += delegate
            { if (!_syncingGuideChoice) SetSelectedGuideBeforePlay(swGuideBeforePlay.Checked); };
            btnPrepareMacro.Click += delegate { OpenSelectedPreparationGuide(); };
            btnGuidePhoto.Click += delegate { EditSelectedVisualReference(); };
            _tips.SetToolTip(swGuideBeforePlay, "Vale só para este macro. Rodar abre o guia; você confirma antes do primeiro passo.");
            _tips.SetToolTip(btnPrepareMacro, "Ver a imagem, os passos ou ambos sobre o jogo, sem executar o macro.");
            _tips.SetToolTip(btnGuidePhoto, "Guardar ou substituir a foto inteira usada para preparar este macro.");

            // Detalhes
            drawerDetails = new ScrollHost();
            pnlDrawer.Controls.Add(drawerDetails);
            var dc = drawerDetails.Content;
            lblDetailsEmpty = new TextLabel { Text = "Escolha um macro na vaga para ver os detalhes dele aqui.", Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted", TextAlign = ContentAlignment.TopLeft };
            kvTarget = new KvBlock();
            kvCoords = new KvBlock();
            kvRecorded = new KvBlock();
            kvFile = new KvBlock();
            lblKeysCap = new TextLabel { Text = "TECLAS DESTA VAGA", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            kvKeys = new KvBlock();
            lnkKeys = new LinkText { Text = "mudar em Teclas" };
            lblActionsCap = new TextLabel { Text = "AÇÕES", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            btnSaveCopy = new IconButton { Icon = Icons.Save, Caption = "Salvar cópia...", CaptionFont = Fonts.Control };
            btnExport = new IconButton { Icon = Icons.Export, Caption = "Exportar...", CaptionFont = Fonts.Control };   // 3.5.15 (I7)
            btnFolder = new IconButton { Icon = Icons.Folder, Caption = "Abrir pasta das automações", CaptionFont = Fonts.Control,
                AccessibleName = "Abrir pasta das automações" };
            btnCamera = new IconButton { Icon = Icons.Photo, Caption = "Ensinar câmera (beta)...", CaptionFont = Fonts.Control };
            btnVisualReference = new IconButton { Icon = Icons.Photo, Caption = "Enquadramento...", CaptionFont = Fonts.Control };
            btnUnbind = new IconButton { Icon = Icons.Warning, Caption = "Remover proteção da janela...", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
            lblUnbindNote = new TextLabel { Text = "Avançado. O macro passaria a usar posições absolutas e a clicar em qualquer janela.", Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted" };
            kvKeys.Controls.Add(lnkKeys);   // the link sits in the block it belongs to
            foreach (Control c in new Control[] { lblDetailsEmpty, kvTarget, kvCoords, kvRecorded, kvFile, lblActionsCap,
                                                  btnSaveCopy, btnExport, btnFolder, btnCamera, btnVisualReference, btnUnbind, lblUnbindNote })
                dc.Controls.Add(c);
            // The slot's key lives in Como rodar, under the settings: what starts
            // and stops this automation, and the way to change it, next to how
            // it runs (in Detalhes it made the tab scroll).
            drawerRun.Content.Controls.Add(lblKeysCap);
            drawerRun.Content.Controls.Add(kvKeys);
            lnkKeys.BringToFront();
            lnkKeys.Click += delegate { GoToPage("teclas"); };
            // 3.5.20: the keyboard on the screen for this slot's kind of run,
            // and the way to its size and place.
            lblKbCap = new TextLabel { Text = "TECLADO NA TELA", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            kbChoice = new KeysOverlayChoice();
            drawerRun.Content.Controls.Add(lblKbCap);
            drawerRun.Content.Controls.Add(kbChoice);
            kbChoice.Switch.CheckedChanged += delegate { if (!_syncingKb) SetSlotKeysOverlay(kbChoice.Switch.Checked); };
            kbChoice.Link.Click += delegate { ShowKeyboardSettings(); };
            btnSaveCopy.Click += delegate { SaveCopy(); };
            btnExport.Click += delegate { ExportSelected(); };
            btnFolder.Click += delegate { MacroLibrary.OpenFolder(); };
            btnCamera.Click += delegate { TeachCamera(); };
            btnVisualReference.Click += delegate {
                if (CanPrepareMacro(_macro)) OpenSelectedPreparationGuide();
                else EditSelectedVisualReference();
            };
            _tips.SetToolTip(btnVisualReference, "Veja a imagem, os passos ou ambos sobre o jogo para preparar o enquadramento.");
            _tips.SetToolTip(btnFolder, "Abrir pasta das automações");
            _tips.SetToolTip(btnCamera, "Ensinar ou reensinar a vista inicial antes de rodar este macro. Beta restrito a um mapa.");
            btnUnbind.Click += delegate { UnbindSelected(); };
            _tips.SetToolTip(btnUnbind, lblUnbindNote.Text);
        }

        private void BuildPages()
        {
            pnlPages = new ClearPanel { Visible = false };
            Controls.Add(pnlPages);
            pageLibrary = new LibraryPage(this);
            pageWindow = new WindowPage(this);
            pageFlows = new FlowsPage(this);
            foreach (var p in new PageBase[] { pageLibrary, pageFlows, new KeysPage(this), new PlaybackPage(this),
                                               new GuardPage(this), pageWindow, new LookPage(this), new HelpPage(this) })
            {
                p.Visible = false;
                _pages[p.Key] = p;
                pnlPages.Controls.Add(p);
            }
        }

        // The strip: shown while recording or playing, as in 2.9.
        private void BuildStrip()
        {
            pnlCompact = new ClearPanel { Dock = DockStyle.Fill, Visible = false };
            Controls.Add(pnlCompact);
            dotCompact = new PulseDot { Location = new Point(12, 15), Size = new Size(14, 14) };
            lblCompactMain = new TextLabel { Font = Fonts.Control, AutoSize = true, Location = new Point(32, 13) };
            lblCompactSub = new TextLabel { Font = Fonts.Body, AutoSize = true, Location = new Point(100, 13), Muted = true };
            btnCompactStop = new IconButton { Icon = Icons.Stop, Role = ButtonRole.Danger, Location = new Point(218, 7), Size = new Size(30, 30), CornerRadius = 8 };
            btnCompactExpand = new IconButton { Icon = Icons.Expand, Location = new Point(252, 7), Size = new Size(30, 30), CornerRadius = 8 };
            // Second line, used when two macros are loaded. Each line gets its
            // own stop button: with both running, freeing the mouse means
            // stopping only the screen one and leaving the emulator farming.
            dotCompact2 = new PulseDot { Location = new Point(12, 41), Size = new Size(14, 14), Visible = false };
            lblCompact2Main = new TextLabel { Font = Fonts.Control, AutoSize = true, Location = new Point(32, 39), Visible = false };
            lblCompact2Sub = new TextLabel { Font = Fonts.Body, AutoSize = true, Location = new Point(100, 39), Muted = true, Visible = false };
            btnCompactStop2 = new IconButton { Icon = Icons.Stop, Role = ButtonRole.Danger, Location = new Point(224, 37), Size = new Size(22, 22), CornerRadius = 6, Visible = false };
            // The key that stops each line, right beside its button: with two
            // macros running and the mouse busy, the key is the way out.
            lblCompactKey = new TextLabel { Font = Fonts.SmallBold, AutoSize = true, Secondary = true };
            lblCompact2Key = new TextLabel { Font = Fonts.SmallBold, AutoSize = true, Secondary = true, Visible = false };
            pnlCompact.Controls.Add(lblCompactKey);
            pnlCompact.Controls.Add(lblCompact2Key);
            imgCompact = new ImageView { Size = new Size(14, 14), Visible = false };
            imgCompact2 = new ImageView { Size = new Size(14, 14), Visible = false };
            pnlCompact.Controls.Add(imgCompact);
            pnlCompact.Controls.Add(imgCompact2);
            lblCompactLine = new TextLabel { Font = Fonts.Small, Wrap = true, Muted = true, Visible = false, TextAlign = ContentAlignment.TopLeft };
            pnlCompact.Controls.Add(lblCompactLine);
            pnlCompact.Controls.Add(dotCompact);
            pnlCompact.Controls.Add(lblCompactMain);
            pnlCompact.Controls.Add(lblCompactSub);
            pnlCompact.Controls.Add(dotCompact2);
            pnlCompact.Controls.Add(lblCompact2Main);
            pnlCompact.Controls.Add(lblCompact2Sub);
            pnlCompact.Controls.Add(btnCompactStop);
            pnlCompact.Controls.Add(btnCompactStop2);
            pnlCompact.Controls.Add(btnCompactExpand);
            btnCompactStop2.Click += delegate
            {
                if (_recording) { if (_sel == 1) StopRecording(); return; }
                TogglePlay(1);
            };
            btnCompactStop.Click += delegate
            {
                if (_recording) { if (_sel == 0 || !TwoSlots) StopRecording(); }
                else TogglePlay(CompactTwoRows ? 0 : _sel);
            };
            btnCompactExpand.Click += delegate { ExpandFromStrip(); };   // 3.5.8: on the result's page, when one waits
            _tips.SetToolTip(btnCompactStop, "Parar / rodar de novo");
            _tips.SetToolTip(btnCompactStop2, "Parar ou rodar a segunda automação");
            _tips.SetToolTip(btnCompactExpand, "Voltar à janela");
            MouseEventHandler drag = delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.BeginWindowDrag(Handle);
            };
            pnlCompact.MouseDown += drag;
            lblCompactMain.MouseDown += drag;
            lblCompactSub.MouseDown += drag;
            lblCompactLine.MouseDown += drag;
            InitializeCompactPreparation();
            dotCompact.MouseDown += drag;
            BuildFlowLines();   // 3.5.8
        }

        // Modo, Velocidade, Repetir, Intervalo and Botão: they act on the
        // SELECTED slot's automation and are saved with it at once.
        private void WireRunControls()
        {
            segSpeed.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                _macro.Speed = Settings.Speeds[Math.Max(0, Math.Min(Settings.Speeds.Length - 1, segSpeed.SelectedIndex))];
                _settings.Speed = _macro.Speed;   // the default a new recording starts with
                SaveSlot(_sel);
                RefreshSummary();
            };
            segLoop.SelectedIndexChanged += delegate { if (_syncing) return; SyncLoopFromUi(); SaveSlot(_sel); RefreshSummary(); LayoutDrawer(); };
            stpLoop.ValueChanged += delegate { if (_syncing) return; SyncLoopFromUi(); SaveSlot(_sel); RefreshSummary(); };
            stpInterval.ValueChanged += delegate
            {
                if (_syncing) return;
                _macro.IntervalMs = stpInterval.Value * (segUnit.SelectedIndex == 1 ? 1000 : 1);
                SaveSlot(_sel); RefreshSummary();
            };
            segUnit.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                _inSeconds = segUnit.SelectedIndex == 1;
                _unitFor = _macro;
                // Sub-second values have no place in seconds, so switching up
                // rounds to the nearest whole one (never to zero).
                if (_inSeconds)
                    _macro.IntervalMs = Math.Max(1000, (int)Math.Round(_macro.IntervalMs / 1000.0) * 1000);
                _syncing = true; ApplyIntervalUi(); _syncing = false;
                SaveSlot(_sel); RefreshSummary();
            };
            segButton.SelectedIndexChanged += delegate { if (_syncing) return; _macro.Button = segButton.SelectedIndex == 1 ? "right" : "left"; SaveSlot(_sel); RefreshSummary(); };
            segWhere.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                if (_cameraBusy)
                {
                    _syncing = true;
                    segWhere.SelectedIndex = CurrentModeIndex;
                    _syncing = false;
                    CameraNotice("Aguarde o ajuste", "Cancele o ajuste de câmera antes de mudar o modo.");
                    return;
                }
                CancelCamera(null);
                if (_recording || Sel.Running)
                {
                    _syncing = true;
                    segWhere.SelectedIndex = CurrentModeIndex;
                    _syncing = false;
                    SetStatus("Pare esta automação antes", _theme.Warning);
                    lblInfo.Text = "O modo não pode mudar enquanto esta vaga roda.";
                    return;
                }
                int requested = segWhere.SelectedIndex;
                if (requested == CurrentModeIndex) return;
                string modeConflict;
                // A flow without a main can choose the kind of its still-empty
                // new macro here; a flow with a main keeps that main's kind.
                if (HeldForFlow(_sel))
                {
                    string flowWhy;
                    if (!SwitchEmptyFlowRecordMode(requested, out flowWhy))
                    {
                        SetStatus("Modo do fluxo", _theme.Warning);
                        lblInfo.Text = flowWhy;
                    }
                }
                else if (!CanSelectMode(_sel, requested, out modeConflict))
                {
                    SetStatus("Modo incompatível", _theme.Warning);
                    lblInfo.Text = modeConflict;
                }
                else if (requested == 2)
                    EnterAutoClickMode();
                else
                {
                    string target = requested == 1 ? "desktop" : "emulator";
                    if (_macro.IsAutoClick)
                        LeaveAutoClickMode(target);
                    else
                        SwitchMacroMode(target);
                }
                // Failed saves/conflicts leave the model untouched. Reflect
                // the real state rather than leaving a selected, false mode.
                _syncing = true;
                segWhere.SelectedIndex = CurrentModeIndex;
                _syncing = false;
            };
        }

        // ---------------------------------------------------------------------------
        // Theme and refresh

        private void ApplyThemeAll()
        {
            _theme = Theme.Resolve(_settings);
            ApplyChrome(_theme, _settings);
            lblSpeedWarn.Color = _theme.Warning;
            lblSelCap.ForeColor = _theme.Accent;
            foreach (var ic in _rowIcon.Values) ic.Color = _theme.Accent;   // the mock's icons: large, in the accent
            SetStatus(_lastStatus, StatusColorFor(_mode, _playerState));
            UpdateCompact();
            RefreshHero();
        }

        private void RefreshAll()
        {
            _syncing = true;
            int idx = 1;
            for (int i = 0; i < Settings.Speeds.Length; i++) if (Math.Abs(Settings.Speeds[i] - _macro.Speed) < 0.01) idx = i;
            segSpeed.SelectedIndex = idx;
            segLoop.SelectedIndex = _macro.LoopMode == "time" ? 1 : 0;
            segWhere.SelectedIndex = CurrentModeIndex;
            PickIntervalUnit();
            ApplyIntervalUi();
            segButton.SelectedIndex = _macro.RightButton ? 1 : 0;
            SyncLoopToUi();
            _syncing = false;
            SyncLayout();   // one slot or two, and an auto-clicker, change the core's shape

            // 3.5.8: a flow's tile is Ensaiar: the record key does not start it.
            btnRecord.Hint = !Sel.HasFlow && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord) ? _settings.RecordKey.Display() : "";
            int playId = SlotPlayKeyId(_sel);
            btnPlay.Hint = _hotkeys != null && _hotkeys.IsOn(playId)
                ? SlotPlayKey(_sel).Display() : "";
            btnPlay.Caption = Sel.Running ? "Parar" : Sel.HasFlow ? "Rodar fluxo" : "Rodar";   // 3.5.8
            btnPlay.Icon = Sel.Running ? Icons.Stop : Icons.Play;
            btnPlay.Role = Sel.Running ? ButtonRole.Danger : ButtonRole.Accent;
            UpdateTargetUi(false);
            UpdateRunControls();
            RefreshSummary();
            RefreshSlots();
            RefreshSlotActions();
        }

        // The key that starts and stops slot `index`: a flow run from the
        // Fluxos page answers to the first key, whichever channel it runs on.
        private Hotkey SlotPlayKey(int index)
        {
            int id = SlotPlayKeyId(index);
            return id == HotkeyManager.IdPlay ? _settings.PlayKey : id == HotkeyManager.IdPlay2 ? _settings.PlayKey2 : null;
        }

        // 3.5: "Voltar ao fluxo" in the chip's place while a macro is recorded
        // for a flow in this slot (not during the take itself).
        private bool BackToFlowShown
        {
            get { return btnBackToFlow != null && !_recording && HeldForFlow(_sel) && !_flowRecord.Finishing; }
        }

        // These controls act on the SELECTED slot only. Locking them while the
        // other slot runs made it impossible to leave the emulator farming and
        // set up the second automation (2.7 allowed it). The one-mouse rule is
        // still enforced where a macro enters a slot (CanUseInSlot/CanSelectMode).
        private void UpdateRunControls()
        {
            bool enabled = !Sel.Running && !_recording && !(IsFlowSession(Sel) && Probing);
            segSpeed.Enabled = enabled;
            segLoop.Enabled = enabled;
            stpLoop.Enabled = enabled;
            stpInterval.Enabled = enabled;
            segUnit.Enabled = enabled;
            segButton.Enabled = enabled;
            segWhere.Enabled = enabled;
            btnSwap.Enabled = enabled;
            btnClearSlot.Enabled = enabled;
            btnDropSlot.Enabled = enabled && !_slots[1].Running;
            btnAddSlot.Enabled = !_recording;
            btnRecord.Enabled = CanPressRecord;
            // An independent flow swaps the channel descriptor after the
            // target UI was last refreshed (the Controle may have been empty).
            // Recompute access here as well as when the target changes.
            btnEditSteps.Enabled = CanOpenStepTile;
            bool saved = !string.IsNullOrEmpty(Sel.Path) && Sel.Macro.HasContent;
            btnSaveCopy.Enabled = _macro.HasContent && enabled;
            btnExport.Enabled = saved && enabled;
            btnUnbind.Enabled = saved && enabled;
            if (Sel.HasFlow) SyncKindUi(); // running: diagnostic; stopped: map
            RefreshTip();
            RefreshSlotActions();
        }

        // Switching target: buttons no longer depend on ADB in desktop mode,
        // the chip describes the screen instead of the emulator, and a
        // one-line reminder about the mouse appears the moment PC is chosen.
        // Gravar/Regravar: only the selected slot's own run locks it. With the
        // other slot running it stays clickable and says why it cannot record
        // now (RecordingBlocked), like the Regravar of 2.9; grayed by the other
        // slot, it stayed gray after that run ended, saying nothing.
        private bool CanPressRecord { get { return !Sel.Running && !_macro.IsAutoClick && (Desktop || _adb != null); } }
        private bool CanOpenStepTile { get { return _pickingApp || Sel.HasFlow || _macro.IsAutoClick || _macro.Steps.Count > 0; } }

        private void UpdateTargetUi(bool announce)
        {
            bool canEmu = _adb != null;
            btnRecord.Enabled = CanPressRecord;
            bool screen = ChipIsScreen;
            btnPlay.Enabled = _macro.HasContent && (screen || canEmu);
            btnEditSteps.Enabled = CanOpenStepTile;
            if (screen)
            {
                ShowScreenChip();
                if (announce)
                {
                    SetStatus("Tela do PC", _theme.Text);
                    lblInfo.Text = "Nesse modo o mouse fica ocupado enquanto o macro roda.";
                }
            }
            else
            {
                // The real answer arrives from a background check; without a
                // placeholder the chip would keep describing the screen after
                // switching to a slot that runs on the emulator. The last
                // answer, when there is one, is a better placeholder.
                if (_adb != null && _emuChipText != null) ShowEmuChip();
                else SetChip(_adb == null ? "ADB não encontrado" : "Emulador · verificando...", null, _theme.Muted,
                             _adb == null ? Adb.LastLocateReason ?? "" : "");
                if (announce)
                {
                    SetStatus("Emulador", _theme.Text);
                    lblInfo.Text = "Os cliques vão para dentro do BlueStacks; o mouse fica livre.";
                }
                CheckEmulatorAsync();
            }
        }

        // The chip of the screen mode: the game and whether it is open (for a
        // macro tied to one), or the screen. Asked again every 6 s (the
        // emulator's timer): it said "fechado" until something redrew the
        // window, with the game long open (or open with the game closed).
        private void ShowScreenChip()
        {
            var vs = SystemInformation.VirtualScreen;
            var m = Sel.Macro;
            string text, tip;
            Image icon = null;
            Color dot;
            if (m.IsBound)
            {
                bool up = AppIsRunning(m);
                text = m.AppName + " · " + (up ? vs.Width + "×" + vs.Height : "fechado");
                // 3.5.18: the wide card has the room to say what the tie does
                // (the screen's size stays in the tooltip).
                if (up && WideFull)
                    text = (!m.IsAutoClick && (m.CoordinateMode == "client" || m.CoordinateMode == "window") ? "Segue a janela do " : "Só no ") + m.AppName;
                tip = m.AppName + (up ? " aberto · tela de " + vs.Width + "×" + vs.Height : " fechado");
                icon = IconOf(m);
                dot = up ? Color.Empty : _theme.Warning;
            }
            else
            {
                text = "Tela do PC · " + vs.Width + "×" + vs.Height;
                tip = text + " · mouse de verdade";
                dot = _theme.TextSecondary;
            }
            // The icon counts too: a game's icon stored after the first look
            // never reached the chip (same text, same tooltip: nothing redone).
            if (lblEmu.Text == text && _tips.GetToolTip(lblEmu) == tip && lblEmu.Image == icon &&
                lblEmu.DotColor == (icon != null ? Color.Empty : dot)) return;
            SetChip(text, icon, dot, tip);
        }

        // The chip in the status line: the target's icon or a coloured dot,
        // a short text, and the whole description in the tooltip.
        private void SetChip(string text, Image icon, Color dot, string tip)
        {
            lblEmu.Text = text ?? "";
            lblEmu.Image = icon;
            lblEmu.DotColor = icon != null ? Color.Empty : dot;
            _tips.SetToolTip(lblEmu, string.IsNullOrEmpty(tip) ? lblEmu.Text : tip);
            lblEmu.Invalidate();
            LayoutStatusRow();
        }

        // The last answer of the emulator check. Shown again when the chip
        // comes back to the emulator: while an emulator macro runs no check
        // runs (the macro owns ADB), and a placeholder then stayed on
        // "verificando..." for the whole run. With ADB answering, the short
        // form goes in the chip and the screen size in its tooltip.
        private void ShowEmuChip()
        {
            Color dot = _emuChipTone == 0 ? _theme.Danger : _emuChipTone == 1 ? _theme.Muted
                      : _emuChipTone == 2 ? _theme.Warning : _theme.Success;
            string text = _emuChipText ?? "";
            string tip = string.IsNullOrEmpty(_emuChipTip) ? text : _emuChipTip;
            Image icon = null;
            if (_emuChipTone == 3)
            {
                icon = _adb != null ? MacroLibrary.IconFor("bluestacks", Emulator.PlayerExePath(_adb)) : null;
                // The size in the tooltip, and under it which instance is used
                // when several are open (that line was written over).
                tip = string.IsNullOrEmpty(_emuChipTip) ? text : text + "\n" + _emuChipTip;
                text = "BlueStacks · ADB ok";
            }
            SetChip(text, icon, dot, tip);
        }

        private void RefreshSummary()
        {
            RefreshRunTexts();
            RefreshHero();
            RefreshSummaryLine();
            RefreshDrawerTop();
            RefreshDetails();
            SyncKindUi();
            UpdateSpeedWarning();
            RefreshWide();   // 3.5.18: what the wide Controle shows under and in the card
        }

        // The card of the selected automation: which slot, its name, where it
        // runs and what it has, and the game's icon behind it all.
        private void RefreshHero()
        {
            if (cardSel == null) return;
            var m = Sel.Macro;
            bool blank = m.IsEmpty && string.IsNullOrEmpty(Sel.Path);
            lblSelCap.Text = ("Selecionada · vaga " + (_sel + 1)).ToUpperInvariant();
            lblSelCap.ForeColor = _theme.Accent;
            tagFlow.Visible = Sel.HasFlow && !blank;   // 3.5.8
            PlaceFlowTag();
            string mode = m.IsAutoClick ? "Autoclique" : Desktop ? "Tela do PC" : "Emulador";
            if (TwoSlots) mode = ModeLabel(m);
            lblTitle.Text = blank ? (m.IsAutoClick ? "Autoclique" : "Vaga vazia") : MacroName(Sel);
            bool titleCut = Draw.MeasureText(lblTitle.Text, lblTitle.Font, 0f).Width > lblTitle.Width;
            _tips.SetToolTip(lblTitle, titleCut ? lblTitle.Text : "");
            if (blank)
            {
                lblSub.Prefix = mode + " · escolha um macro ou grave um novo";
                lblSub.Suffix = "";
                lblSub.Icon = null;
            }
            else
            {
                string where = m.WhereLabel;
                bool sameAsMode = where == mode;
                lblSub.Prefix = mode + " · ";
                lblSub.Icon = null;   // the chip beside the status shows the game, with its icon and state
                // A flow: its main macro and how many reactions watch the screen.
                // 3.5.8: a flow: what it starts by, and how many reactions watch the screen.
                lblSub.Suffix = (sameAsMode ? "" : where + " · ") + (Sel.HasFlow
                    ? "começa pelo " + m.Name + " · " + (Sel.Flow.AllReactions().Count == 1 ? "1 reação" : Sel.Flow.AllReactions().Count + " reações")
                    : m.ContentLabel);
            }
            _tips.SetToolTip(lblSub, lblSub.FullText);
            lblSub.Invalidate();
            cardSel.Watermark = blank ? null : BigIconOf(m);
            UpdateStatusDot();
        }

        // The large picture behind the card: the game's own icon, or
        // BlueStacks' for an emulator macro. Nothing for an unbound one.
        private Image BigIconOf(Macro m)
        {
            if (m == null) return null;
            if (m.IsBound) return AppIcons.For(m.AppProcess, m.AppExe);
            if (!m.IsDesktop && !m.IsAutoClick && _adb != null) return AppIcons.For(Emulator.ProcessName + ".exe", Emulator.PlayerExePath(_adb));
            return null;
        }

        // The dot beside the status: green while it runs, amber while it
        // waits or after a refusal, red while recording, grey when stopped.
        private void UpdateStatusDot()
        {
            if (dotStatus == null) return;
            var s = Sel;
            Color c;
            bool pulse = false;
            if (_recording) { c = _theme.Danger; pulse = true; }
            else if (s.Running)
            {
                bool waiting = s.State == PlayerState.Paused || s.State == PlayerState.Countdown;
                c = waiting ? _theme.Warning : _theme.Success;
                pulse = !waiting;
            }
            else if (s.RefusedWhy.Length > 0) c = _theme.Warning;
            else c = _theme.Muted;
            dotStatus.Color = c;
            dotStatus.Pulsing = pulse;
        }

        // "⚙ Tela do PC · 2x · Até parar ›", or the auto-clicker's own.
        internal static string SummaryText(Macro m, bool desktop)
        {
            return string.Join(" · ", SummaryParts(m, desktop));
        }

        // How the automation runs, one word per choice: the mode, then speed
        // and repeat (a recording) or interval and button (an auto-clicker).
        // The line above and the wide card's "Como roda" both say these.
        internal static string[] SummaryParts(Macro m, bool desktop)
        {
            if (m.IsAutoClick)
                return new[] { "Autoclique", m.IntervalLabel, m.RightButton ? "direito" : "esquerdo" };
            string mode = m.HasContent ? m.TargetLabel : desktop ? "Tela do PC" : "Emulador";
            return new[] { mode, FormatSpeed(m.Speed), m.LoopMode == "time" ? m.MaxMinutes + " min" : "Até parar" };
        }

        private void RefreshSummaryLine()
        {
            btnSummary.Text = SummaryText(_macro, Desktop);
            btnSummary.Open = _drawerOpen;
            _tips.SetToolTip(btnSummary, _drawerOpen ? "Fechar a gaveta de configuração" : "Abrir a gaveta de configuração ao lado");
        }

        private void RefreshDrawerTop()
        {
            bool blank = _macro.IsEmpty && string.IsNullOrEmpty(_macroPath);
            lblDrTop.Text = "Vaga " + (_sel + 1) + (blank ? "" : " · " + MacroName(Sel));
        }

        private void RefreshTip()
        {
            if (tipRun == null) return;
            bool busy = Sel.Running || _recording;
            tipRun.Key = busy ? "" : _settings.RecordKey.Display();
            tipRun.Text = busy ? "Pare a vaga para alterar estas opções." : "para tudo na hora, mesmo com o mouse ocupado.";
            tipRun.Invalidate();
        }

        // Velocidade/Repetir for a recording; Intervalo/Botão for an
        // auto-clicker. The tiles under Rodar follow the same split.
        private void SyncKindUi()
        {
            bool auto = _macro.IsAutoClick;
            rowSpeed.Visible = !auto;
            rowLoop.Visible = !auto;
            rowInterval.Visible = auto;
            rowButton.Visible = auto;
            if (auto) lblSpeedWarn.Visible = false;
            stpLoop.Visible = !auto && _macro.LoopMode == "time";
            lblLoopUnit.Visible = !auto && _macro.LoopMode == "time";

            if (_pickingApp)
            {
                btnEditSteps.Caption = "Cancelar";
                btnEditSteps.Icon = Icons.Stop;
                btnEditSteps.Role = ButtonRole.DangerOutline;
            }
            else if (Sel.HasFlow)
            {
                // A running flow cannot enter its editable map. Its same tile
                // opens only the read-only observations instead.
                btnEditSteps.Caption = Sel.Running ? "Diagnóstico" : "Ver no mapa";
                btnEditSteps.Icon = Sel.Running ? Icons.Info : Icons.Map;
                btnEditSteps.Role = ButtonRole.Neutral;
            }
            else
            {
                btnEditSteps.Caption = auto ? (_macro.IsBound ? "Trocar janela" : "Escolher janela") : "Passos";
                btnEditSteps.Icon = auto ? Icons.Window : Icons.List;
                btnEditSteps.Role = ButtonRole.Neutral;
            }
            if (Sel.HasFlow && !_pickingApp) _tips.SetToolTip(btnEditSteps, Sel.Running
                ? "Diagnóstico somente leitura desta execução. Ao sair do jogo, um fluxo de PC pode aguardar o foco voltar; a tecla de emergência continua disponível."
                : "Abrir este fluxo na página Fluxos");
            else _tips.SetToolTip(btnEditSteps, auto
                ? (_macro.IsBound ? "Trocar a janela protegida deste autoclique" : "Opcional: restringir este autoclique a uma janela")
                : "Ver e editar os passos. Lá dentro, \"Editar na tela\" mostra os cliques sobre o jogo.");
            if (_mode == Mode.Idle && Sel.HasFlow)
            {
                // 3.5.8: a flow's tile rehearses it (its macros are recorded on its map).
                btnRecord.Caption = "Ensaiar";
                btnRecord.Icon = Icons.Eye;
                btnRecord.Role = ButtonRole.Neutral;
            }
            else if (_mode == Mode.Idle)
            {
                btnRecord.Caption = _macro.IsEmpty ? "Gravar" : "Regravar";
                btnRecord.Icon = Icons.Record;
                btnRecord.Role = ButtonRole.DangerOutline;
            }
            btnRecord.Visible = !auto;
            LayoutHeroTiles();
            LayoutDrawer();
        }

        // 3.5.20: the slot's kind of run says which of the keyboard's choices
        // its switch is: a flow's (run or rehearsed) or a macro's. An
        // auto-clicker has none: it never lights the keyboard.
        private bool KeysChoiceShown { get { return Sel.HasFlow || !Sel.Macro.IsAutoClick; } }

        private void SyncKeysChoice()
        {
            if (kbChoice == null) return;
            bool flow = Sel.HasFlow;
            lblKbCap.Visible = kbChoice.Visible = KeysChoiceShown;
            kbChoice.Title = flow ? "Mostrar teclado e mouse ao rodar fluxos" : "Mostrar teclado e mouse ao rodar macros";
            kbChoice.Note = flow ? "A vaga tem um fluxo: vale a escolha dos fluxos." : "Acende as teclas e os cliques. Vale para todos os macros.";
            _syncingKb = true;
            try { kbChoice.Switch.Checked = flow ? _settings.KeysOverlayPlay : _settings.KeysOverlayMacro; }
            finally { _syncingKb = false; }
        }

        private void SetSlotKeysOverlay(bool on)
        {
            if (Sel.HasFlow) _settings.KeysOverlayPlay = on;
            else _settings.KeysOverlayMacro = on;
            string error;
            if (!((IPageHost)this).SaveSettings(out error)) lblInfo.Text = "Não consegui salvar a escolha do teclado: " + error + ". Ela vale até fechar o app.";
            KeysOverlayChoiceChanged();
        }

        // 3.5.20: "tamanho e lugar em Janela": the Janela page, at its keyboard.
        internal void ShowKeyboardSettings()
        {
            GoToPage("janela");
            if (_page == "janela" && pageWindow != null) pageWindow.ShowKeyboard();
        }

        // ---------------------------------------------------------------------------
        // Detalhes

        private void RefreshDetails()
        {
            if (kvTarget == null) return;
            var m = Sel.Macro;
            bool blank = m.IsEmpty && string.IsNullOrEmpty(Sel.Path);
            var key = SlotPlayKey(_sel);
            if (!blank)
            {
                if (m.IsAutoClick)
                {
                    KvWindowOf(kvTarget, m);
                    Kv(kvCoords, "Intervalo", m.IntervalShort + " · " + m.ButtonLabel, null, "clica onde o mouse estiver");
                    kvRecorded.Visible = false;
                }
                else
                {
                    if (!m.IsDesktop)
                        Kv(kvTarget, "Destino", "BlueStacks (Android)", IconOf(m), "toques por ADB; o mouse fica livre");
                    else if (m.IsBound)
                        Kv(kvTarget, "Jogo vinculado", m.AppName, IconOf(m), "processo " + m.AppProcess + " · detectado na gravação");
                    else
                        Kv(kvTarget, "Jogo vinculado", "Nenhum", null, "roda na janela que estiver na frente ao apertar Rodar");
                    bool relative = m.CoordinateMode == "client" || m.CoordinateMode == "window";
                    if (!m.IsDesktop)
                        Kv(kvCoords, "Coordenadas", "Tela do Android", null, "não dependem de onde a janela do BlueStacks está");
                    else if (relative)
                        Kv(kvCoords, "Coordenadas", m.CoordinateMode == "client" ? "Relativas à área interna" : "Relativas à janela", null,
                           "janela gravada em " + m.WindowWidth + "×" + m.WindowHeight + " · segue a janela");
                    else
                        Kv(kvCoords, "Coordenadas", "Posições fixas", null, "macro antigo: só acerta com a janela como na gravação");
                    kvRecorded.Visible = true;
                    int n = m.Steps.Count;
                    Kv(kvRecorded, "Gravado em", string.IsNullOrEmpty(m.Resolution) ? "?" : m.Resolution.Replace('x', '×'), null,
                       "ciclo " + FormatSeconds(m.CycleMs(m.Speed)) + " · " + n + (n == 1 ? " passo" : " passos"));
                }
                string file = string.IsNullOrEmpty(Sel.Path) ? "ainda não salvo" : "Macros\\" + Path.GetFileName(Sel.Path);
                string saved = "";
                try { if (!string.IsNullOrEmpty(Sel.Path) && File.Exists(Sel.Path)) saved = "salvo " + File.GetLastWriteTime(Sel.Path).ToString("dd/MM/yyyy HH:mm"); }
                catch { }
                Kv(kvFile, "Arquivo", file, null, saved);
            }
            kvKeys.Caption = "";
            kvKeys.KeyChip = key != null && key.IsBound ? key.Display() : "nenhuma";
            kvKeys.Value = "rodar / parar";
            kvKeys.Note = "as teclas valem no app todo, mesmo com o jogo em foco:";
            SyncKeysChoice();
            bool bound = !blank && m.IsBound && !m.IsAutoClick && (m.CoordinateMode == "client" || m.CoordinateMode == "window");
            lblDetailsEmpty.Visible = blank;
            foreach (var c in new Control[] { kvTarget, kvCoords, kvFile })
                c.Visible = !blank;
            if (blank) kvRecorded.Visible = false;
            btnUnbind.Visible = bound;
            btnVisualReference.Visible = ((!blank && SupportsVisualReference(m)) || m.VisualReference != null) && !Sel.HasFlow;
            btnVisualReference.Enabled = RunningCount == 0 && !_recording && !Probing && !_cameraBusy;
            btnVisualReference.Caption = CanPrepareMacro(m) ? "Preparar macro" : "Ver referência...";
            btnVisualReference.AccessibleName = btnVisualReference.Caption;
            _showGuidePreparation = !blank && !Sel.HasFlow && CanPrepareMacro(m);
            guidePreparation.Visible = _showGuidePreparation;
            guidePreparation.Enabled = RunningCount == 0 && !_recording && !Probing && !_cameraBusy && !_disposedOrClosing;
            _syncingGuideChoice = true;
            try { swGuideBeforePlay.Checked = m.ShowGuideBeforePlay; }
            finally { _syncingGuideChoice = false; }
            bool hasPhoto = UsablePreparationPhoto(m) != null;
            lblGuidePhoto.Text = hasPhoto ? "Foto salva · imagem e passos disponíveis" : m.VisualReference == null
                ? "Sem foto salva · os passos continuam disponíveis" : "Foto indisponível · veja os passos ou troque a foto";
            btnGuidePhoto.Caption = m.VisualReference != null ? "Trocar foto" : "Guardar foto";
            btnGuidePhoto.AccessibleName = btnGuidePhoto.Caption;
            btnCamera.Visible = CameraBetaShown && !blank && m.IsDesktop && !m.IsAutoClick && m.IsBound &&
                                m.CoordinateMode == "client" && !Sel.HasFlow;
            if (btnCamera.Visible)
                btnCamera.Caption = m.Camera == null ? "Câmera (beta)..." : "Reensinar câmera...";
            lblUnbindNote.Visible = false;   // its text is the button's tooltip
            foreach (var k in new[] { kvTarget, kvCoords, kvRecorded, kvFile, kvKeys }) k.Invalidate();
            LayoutDetails();
            if (drawerRun != null && drawerRun.Visible && pnlDrawer.Visible) LayoutRunView();
        }

        // An auto-clicker's window: Detalhes and the wide Controle's "Como ele
        // clica" say it the same way.
        private void KvWindowOf(KvBlock k, Macro m)
        {
            Kv(k, "Janela", m.IsBound ? "Só roda no " + m.AppName : "Qualquer janela", IconOf(m),
               m.IsBound ? "vínculo opcional; \"Trocar janela\" troca" : "sem vínculo: clica na janela que estiver na frente");
        }

        private static void Kv(KvBlock k, string caption, string value, Image icon, string note)
        {
            k.Caption = caption;
            k.Value = value ?? "";
            k.ValueIcon = icon;
            k.Note = note ?? "";
            k.KeyChip = "";
        }

        // Detalhes' file actions follow the library they came from: nothing
        // running (their dialogs would sit over a window whose keys still
        // start macros), and the slot saved first, because they work on the
        // FILE: an export of an unsaved slot sent the old version, and removing
        // the protection reloaded the slot from disk over the unsaved take.
        private bool FileActionBlocked()
        {
            return string.IsNullOrEmpty(Sel.Path) || _mode != Mode.Idle || DialogBlockedByRun() || !EnsureSlotSaved(_sel);
        }

        private void ExportSelected()
        {
            if (FileActionBlocked()) return;
            string path = Sel.Path, name = MacroName(Sel);
            if (Sel.HasFlow)
            {
                // A flow goes out whole: the flow and the macros it uses.
                string flowPath = Sel.FlowPath;
                bool failed = false;
                string said = WithModal(delegate { return FlowsPage.ExportDialog(this, flowPath, name, out failed); });
                if (said != null) { SetStatus(failed ? "Não consegui exportar" : "Fluxo exportado", failed ? _theme.Danger : _theme.Text); lblInfo.Text = said; }
                return;
            }
            string error = WithModal(delegate { return LibraryPage.ExportDialog(this, path, name); });
            if (error != null) { SetStatus("Não consegui exportar", _theme.Danger); lblInfo.Text = error; }
        }

        private void UnbindSelected()
        {
            if (FileActionBlocked()) return;
            var m = Sel.Macro;
            string error = LibraryPage.Unbind(this, Sel.Path, m.IsAutoClick, string.IsNullOrEmpty(m.AppName) ? m.AppProcess : m.AppName);
            if (error == "") return;
            if (error != null) { SetStatus("Não consegui remover a proteção", _theme.Danger); lblInfo.Text = error; return; }
            RefreshAll();   // the card, the chip and Detalhes now describe an unbound macro
            SetStatus("Proteção removida", _theme.Warning);
            lblInfo.Text = "Este macro agora usa as posições absolutas gravadas e não acompanha mais a janela.";
        }

        // Esc closes the rail that opened over the content.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && rail != null && rail.IsOpen) { rail.Collapse(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------------------------------------------------------------------------
        // Layout

        // A pinned rail must not consume the minimum readable Controle width.
        // On a narrow wide window it behaves as hover without changing the
        // user's saved preference; the pinned presentation returns when it fits.
        private bool ControlRailFallback
        {
            get
            {
                return WideNow && !OnPage && _settings.RailMode == "pinned" &&
                    WorkArea.Width < Px(RailBar.OpenWidth + CoreW + 32);
            }
        }

        private string EffectiveRailMode { get { return ControlRailFallback ? "hover" : _settings.RailMode; } }
        private int RailCol { get { return Px(EffectiveRailMode == "pinned" ? RailBar.OpenWidth : RailBar.ClosedWidth); } }

        private int SlotsCardHeight { get { return TwoSlots ? 134 : 122; } }
        private const int HeroHeight = 293;
        private int CoreHeight { get { return Px(TitleH + 12 + SlotsCardHeight + 8 + HeroHeight + 8 + 44 + 12); } }

        private int PageHeight
        {
            get
            {
                int want = Px(PageH);
                try
                {
                    var wa = Screen.FromControl(this).WorkingArea;
                    want = Math.Min(want, wa.Height - Px(16));
                }
                catch { }
                int floor = Math.Max(CoreHeight, rail != null ? rail.NeededHeight : 0);
                return Math.Max(floor, want);
            }
        }

        // One window preference across every page, including Controle.
        // The execution strip is a separate presentation: it remains movable.
        private bool WideNow { get { return !_compact && _settings.FlowsWide; } }

        // Enlarged, the window stays put under the title bar (as a maximised one).
        public override bool CanDragWindow { get { return !WideNow; } }

        // □ on the bar: Fluxos keeps its map's view through it (as with ⤢).
        private void ToggleWideFromBar()
        {
            if (_compact) return;
            var flows = OnPage ? _pages[_page] as FlowsPage : null;
            if (flows != null) flows.SetWide(!_settings.FlowsWide);
            else ((IPageHost)this).SetFlowsWide(!_settings.FlowsWide);
        }

        // The work area of the monitor the window is on.
        internal Func<Rectangle> WorkAreaForTests = null;

        private Rectangle WorkArea
        {
            get
            {
                if (WorkAreaForTests != null) return WorkAreaForTests();
                try { return Screen.FromControl(this).WorkingArea; }
                catch { return new Rectangle(Left, Top, Width, Height); }
            }
        }

        private Size ShellSize
        {
            get
            {
                if (WideNow)
                {
                    var wa = WorkArea;
                    // Scrollable pages and the Controle workspace fit the
                    // actual work area, even with a short screen or high DPI.
                    return wa.Size;
                }
                int w = RailCol + Px(OnPage ? PageW : CoreW) + (!OnPage && _drawerOpen ? Px(DrawerW) : 0);
                if (OnPage)
                {
                    // Pages have responsive content; the Controle/drawer keep
                    // their existing geometry. High DPI must not put a page's
                    // right-hand controls past the monitor's working area.
                    try { w = Math.Min(w, Math.Max(1, Screen.FromControl(this).WorkingArea.Width - Px(16))); }
                    catch { }
                }
                return new Size(w, OnPage ? PageHeight : CoreHeight);
            }
        }

        // Shrunk to the strip, the window does not go dim under a window on
        // top of it (it is the strip over the game, not the window behind).
        protected override bool CanSmoke { get { return base.CanSmoke && !_compact; } }

        // The art is laid out for the window with the rail closed and the
        // drawer shut, and anchored to the content (its left edge is the title
        // bar's): opening the drawer or pinning the rail no longer scales the
        // picture again under the core or the page. It stretched as the drawer
        // opened, and the drawer's surface barely shows it anyway (3.4.4). One
        // canvas holds every width around the content (the rail pinned, the
        // drawer open); past the frame the picture goes on mirrored. The strip
        // has its own picture, over the whole strip.
        protected override ArtPlace ArtLayout()
        {
            if (_compact || rail == null) return base.ArtLayout();
            int closed = Px(RailBar.ClosedWidth), extra = Px(RailBar.OpenWidth) - closed;
            // During the rail slide ClientSize interpolates while RailCol
            // already names the final mode. Use the planned responsive width,
            // not that transient difference, so the backdrop never stretches.
            bool fullContent = OnPage || WideNow;
            int content = fullContent ? Math.Max(1, ShellSize.Width - RailCol) : Px(CoreW), drawer = fullContent ? 0 : Px(DrawerW);
            int h = ClientSize.Height;
            return new ArtPlace
            {
                Canvas = new Size(extra + closed + content + drawer, h),
                Frame = new Rectangle(extra, 0, closed + content, h),
                OffsetX = Bar.Left - extra - closed
            };
        }

        private Size CompactSize
        {
            get
            {
                var base0 = StripLayout.Base(CompactTwoRows);   // 3.5.20: the measures the Janela page's picture takes too
                var size = new Size(Px(base0.Width), Px(base0.Height));
                // Recording (3.4): wider, and a line below it.
                if (StripLineShown) size = new Size(Math.Max(size.Width, Px(StripLayout.RecordingWidth)), size.Height + Px(StripLineHeight));
                // 3.5.8: a flow's line (or two) under the rows, as tall as its words.
                // 3.5.9: each on one line: the strip keeps its width while they fit
                // and widens for a longer one, up to its widest (then they wrap).
                // A flow's row (its name, never cut) too.
                int rows = Math.Max(_rowNeed[0], CompactTwoRows ? _rowNeed[1] : 0);
                if (!AnyFlowLine && rows > size.Width) size = new Size(Math.Min(Px(MaxStripWidth), rows), size.Height);
                if (AnyFlowLine)
                {
                    int w = Math.Max(size.Width, Math.Min(Px(MaxStripWidth), Math.Max(rows, FlowLinesNaturalWidth())));
                    int top = Px(StripLayout.LinesTop(CompactTwoRows)) + (StripLineShown ? Px(StripLineHeight) : 0);
                    size = new Size(w, Math.Max(size.Height, top + FlowLinesHeight(w) + Px(4)));
                }
                return size;
            }
        }

        private const int StripLineHeight = StripLayout.RecordingLine;
        private bool StripLineShown { get { return _recording && !_pickingApp; } }
        // 3.5.9: the widest the strip goes for a flow's line (past it, its words wrap).
        internal const int MaxStripWidth = 560;

        // The strip changes size in place: a recording starts or ends in it.
        private bool _resizingCompact;   // 3.5.8: UpdateCompact asks for a resize; never from inside one

        private void ResizeCompact()
        {
            if (!_compact || _resizingCompact) return;
            _resizingCompact = true;
            try
            {
                ResizeCompactNow();
                // 3.5.9: the rows measured their words as it laid them out
                // (UpdateCompact): once more for them, inside it (never a loop).
                if (_compact && ClientSize != CompactSize) ResizeCompactNow();
            }
            finally { _resizingCompact = false; }
        }

        private void ResizeCompactNow()
        {
            var size = CompactSize;
            if (ClientSize == size) { UpdateCompact(); return; }
            var before = Bounds;
            ClientSize = size;
            CornerRadius = Px(StripLayout.Corner(CompactTwoRows, StripLineShown || AnyFlowLine));
            UpdateRegion();
            RefreshBackground();
            if (_settings.Corner == "stay")
            {
                // Kept where it was put, and whole on its screen.
                var wa = Screen.FromRectangle(before).WorkingArea;
                int x = Math.Max(wa.Left, Math.Min(before.Left, wa.Right - Width));
                int y = before.Top;
                if (before.Top + before.Height / 2 > wa.Top + wa.Height / 2) y = before.Bottom - Height;   // grows up from the bottom
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
                Location = new Point(x, y);
            }
            else PlaceInCorner();
            Invalidate(true);
            UpdateCompact();
            PlaceKeysOverlay();
        }

        // One slot or two, an auto-clicker or not: cheap enough to ask on
        // every refresh.
        private void SyncLayout()
        {
            if (_laidTwo != TwoSlots || _laidAuto != Sel.Macro.IsAutoClick || (WideFull && _laidContent != CurrentWideContent)) ApplyLayout();
        }

        // Lays the whole window out: its size and place around the anchored
        // core, the rail, the title bar, and whichever of core, page and
        // drawer is showing.
        private void ApplyLayout() { ApplyLayout(true); }

        // `place` false lays the content out for the shell's size and leaves
        // the window where it is: the drawer's slide moves the window after.
        private void ApplyLayout(bool place)
        {
            if (rail == null) return;
            _laidTwo = TwoSlots;
            _laidAuto = Sel.Macro.IsAutoClick;
            _laidContent = CurrentWideContent;
            if (_compact) return;   // the strip has its own layout; this runs again on the way back

            var size = ShellSize;
            if (place)
            {
                // Whatever was sliding stops where it is: this places it all anew.
                _windowTween.Stop();
                if (_railSlide.Running) { _railSlide.Stop(); EndRailSlide(); }
                EndSlide();
                PlaceWindow(size);
            }
            int railCol = RailCol;
            int top = Px(TitleH);
            // Windows can clamp a tall window at high DPI. On a page, layout
            // to the room we actually received, not the requested shell size.
            // The core/drawer slide still lays out its final requested size.
            int bodyH = ((OnPage || WideNow) && place && IsHandleCreated ? Math.Min(size.Height, ClientSize.Height) : size.Height) - top;

            rail.Mode = EffectiveRailMode;
            rail.TemporarilyCollapsed = ControlRailFallback;
            rail.Selected = _page;
            PlaceRail();

            Bar.Bounds = new Rectangle(railCol, 0, Math.Max(Px(120), size.Width - railCol), top);
            Bar.HideTitle = EffectiveRailMode == "pinned";
            Bar.Subtitle = PageSubtitle();
            Bar.ShowMaximize = true;
            Bar.Maximized = WideNow;
            Bar.Invalidate();

            pnlMain.Visible = !OnPage;
            pnlPages.Visible = OnPage;
            pnlMain.Bounds = new Rectangle(railCol, top, Px(CoreW), bodyH);
            int pageW = OnPage ? Math.Max(1, (place && IsHandleCreated ? Math.Min(size.Width, ClientSize.Width) : size.Width) - railCol) : Px(PageW);
            pnlPages.Bounds = new Rectangle(railCol, top, pageW, bodyH);
            bool drawer = !OnPage && _drawerOpen;
            pnlDrawer.Visible = drawer;
            pnlDrawer.Bounds = new Rectangle(railCol + Px(CoreW), top, Px(DrawerW), bodyH);

            LayoutControlWorkspace(size, bodyH, railCol, top);

            LayoutCore();
            if (drawer) LayoutDrawer();
            if (OnPage)
            {
                var page = _pages[_page];
                foreach (var p in _pages.Values) p.Visible = p == page;
                page.Bounds = new Rectangle(0, 0, pnlPages.Width, pnlPages.Height);
                page.Relayout();
            }
            picker.Close();
            PresentLayoutAtOnce();
        }

        // The window's bounds for `size`, the core kept where it is on the
        // screen. Near an edge the window moves in instead of leaving it.
        private void PlaceWindow(Size size)
        {
            // Minimised, the window keeps its size: it is laid out again the
            // moment it comes back (OnResize).
            if (IsHandleCreated && WindowState != FormWindowState.Normal) return;
            SetShellBounds(TargetBounds(size));
        }

        private Rectangle TargetBounds(Size size)
        {
            // Wide, the work area itself (the anchor stays: the way back).
            if (WideNow) { var area = WorkArea; return new Rectangle(area.Left, area.Top, size.Width, size.Height); }
            int left, top;
            if (_anchor.X == int.MinValue) { left = Left; top = Top; }
            else { left = _anchor.X - RailCol; top = _anchor.Y; }
            Rectangle wa;
            try { wa = Screen.FromRectangle(new Rectangle(left, top, size.Width, size.Height)).WorkingArea; }
            catch { wa = new Rectangle(left, top, size.Width, size.Height); }
            if (left + size.Width > wa.Right) left = wa.Right - size.Width;
            if (left < wa.Left) left = wa.Left;
            if (top + size.Height > wa.Bottom) top = wa.Bottom - size.Height;
            if (top < wa.Top) top = wa.Top;
            return new Rectangle(left, top, size.Width, size.Height);
        }

        private void SetShellBounds(Rectangle r)
        {
            _placing = true;
            try { Bounds = r; }
            finally { _placing = false; }
        }

        private readonly Tween _windowTween = new Tween();

        // The window moves to `to` in steps. The content is already where it
        // ends up (the drawer beside the core): the moving edge uncovers or
        // covers it, and only the title bar follows the width.
        private void SlideWindow(Rectangle to, Action done)
        {
            var from = Bounds;
            int railCol = RailCol;
            BeginSlide(new Size(Math.Max(from.Width, to.Width), Math.Max(from.Height, to.Height)));
            _windowTween.Start(Motion.OpenMs,
                delegate(double t)
                {
                    var r = new Rectangle(Motion.Lerp(from.X, to.X, t), Motion.Lerp(from.Y, to.Y, t),
                                          Motion.Lerp(from.Width, to.Width, t), Motion.Lerp(from.Height, to.Height, t));
                    SetShellBounds(r);
                    Bar.Width = Math.Max(Px(120), r.Width - railCol);
                    PaintNow();
                },
                delegate
                {
                    EndSlide();
                    if (done != null) done();
                });
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (rail == null || _placing || _compact || !IsHandleCreated || WindowState != FormWindowState.Normal) return;
            if (ClientSize != ShellSize) BeginInvoke((Action)ApplyLayout);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            // The person moved the window: the core's new place is the anchor.
            if (!_placing && !_compact && IsHandleCreated && WindowState == FormWindowState.Normal && rail != null)
                _anchor = new Point(Left + RailCol, Top);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);   // the text scale first (ChromeForm): the layout measures at it
            if (!_compact) ApplyLayout();
            else UpdateCompact();
        }

        // Closed: 56 px of icons. Open over the content: 208, on top of
        // everything else in the window. Pinned: 208, beside the content.
        private readonly Tween _railTween = new Tween();

        private void PlaceRail() { PlaceRail(false); }

        // Opening over the content (the mouse rested on it) and closing
        // again slide; every other placement is at once. Closing, the rail
        // stays in front of the content until its edge is back.
        private void PlaceRail(bool slide)
        {
            if (rail == null || _compact) return;
            _railTween.Stop();
            int target = Px(rail.Expanded ? RailBar.OpenWidth : RailBar.ClosedWidth);
            int h = ClientSize.Height, from = rail.Width;
            if (rail.IsOpen) rail.BringToFront();
            if (!slide || from == target || rail.Mode != "hover" || !Visible)
            {
                rail.Sliding = false;
                rail.Bounds = new Rectangle(0, 0, target, h);
                if (!rail.IsOpen) SendRailBack();
                rail.Invalidate();
                return;
            }
            rail.Sliding = true;
            _railTween.Start(rail.IsOpen ? Motion.OpenMs : Motion.CloseMs,
                delegate(double t) { rail.Bounds = new Rectangle(0, 0, Motion.Lerp(from, target, t), h); rail.Update(); },
                delegate
                {
                    rail.Sliding = false;
                    if (!rail.IsOpen) SendRailBack();
                    rail.Invalidate();
                });
        }

        // Whatever is still moving gets where it was going now: the window is
        // about to become the strip.
        private void FinishMotion()
        {
            _railTween.Finish();
            _railSlide.Finish();
            _windowTween.Finish();
            _pickerTween.Finish();
        }

        // Pinned, the window is one rail wider on the left and the core keeps
        // its place on the screen (TestPinnedRailKeepsCore). Changing to or
        // from it (the rail's pin, Janela > Barra lateral) jumped; now that
        // left edge slides, as the rail does when it opens over the content:
        // the rail grows or shrinks there while what lies right of it stays
        // still. As in the drawer's slide every step must be cheap, so that
        // part is one picture of its final layout, and the backdrop keeps its
        // place on the screen. The real controls take over at the end.
        private readonly Tween _railSlide = new Tween();

        // For the tests: each step of the slide (the window, the rail's width,
        // and where the content right of the rail starts on the screen).
        internal Action<Rectangle, int, int> RailSlideStepForTests = null;

        // The rail's mode was just changed in the settings.
        private void ApplyRailMode()
        {
            _railSlide.Finish();
            _railTween.Stop();
            int fromCol = Bar.Left;       // the column the window is laid out for now
            int fromRail = rail.Width;    // wider when it was open over the content
            rail.Collapse();
            int toCol = RailCol;
            if (fromCol == toCol || !Motion.Enabled || !Visible || !IsHandleCreated || _compact ||
                WindowState != FormWindowState.Normal)
            {
                ApplyLayout();
                return;
            }
            SlideRail(fromCol, fromRail, toCol);
        }

        private void SlideRail(int fromCol, int fromRail, int toCol)
        {
            var from = Bounds;
            var size = ShellSize;
            var to = TargetBounds(size);
            int top = Px(TitleH);
            int contentW = size.Width - toCol, contentH = size.Height - top;
            if (to.Height != from.Height || from.Width - fromCol != contentW) { ApplyLayout(); return; }

            // The final layout, the window still where it is (nothing paints
            // before the picture covers it: BeginSlide without its repaint).
            ApplyLayout(false);
            bool growing = to.Width > from.Width;
            BeginSlide(new Size(Math.Max(from.Width, to.Width), Math.Max(from.Height, to.Height)), false);
            Bitmap still = null;
            try { still = ContentPicture(toCol, top, contentW, contentH); }
            catch { if (still != null) still.Dispose(); still = null; }
            if (still == null) { EndSlide(); ApplyLayout(); return; }
            cover.Hold(still, new Rectangle(fromCol, top, contentW, contentH));
            Bar.HideTitle = true;   // the rail writes the name while it slides
            rail.Sliding = true;
            rail.BringToFront();
            int contentFrom = from.X + fromCol, contentTo = to.X + toCol;
            int h = from.Height;
            Action<double> step = delegate(double t)
            {
                int col = Motion.Lerp(fromCol, toCol, t);
                int x = Motion.Lerp(contentFrom, contentTo, t);
                var r = new Rectangle(x - col, Motion.Lerp(from.Y, to.Y, t), col + contentW, h);
                SetShellBounds(r);
                rail.Bounds = new Rectangle(0, 0, Math.Max(col, Motion.Lerp(fromRail, toCol, t)), h);
                Bar.Bounds = new Rectangle(col, 0, contentW, top);   // the backdrop is anchored here (ArtLayout)
                cover.MoveHeld(new Point(col, top));
                var probe = RailSlideStepForTests;
                if (probe != null) probe(r, rail.Width, r.X + col);
                PaintNow();
            };
            // The first frame is the dear one (the picture, the rail on top
            // and what lies under them paint for the first time: 40–70 ms).
            // Painted inside the slide's clock, the window stood still for it
            // and then covered half the way or more in one step; painted
            // first, as the drawer's BeginSlide does, the clock starts after.
            step(0);
            _railSlide.Start(growing ? Motion.OpenMs : Motion.CloseMs, step,
                delegate
                {
                    EndRailSlide();
                    ApplyLayout();
                });
        }

        // Every piece of the slide put away: the picture, the backdrop's
        // place, the rail's sliding look. The caller lays the window out after.
        private void EndRailSlide()
        {
            cover.Release();
            rail.Sliding = false;
            EndSlide();
        }

        // What lies right of the rail below the title bar, as it is laid out
        // now (its final layout): the core and the drawer, or the page. The
        // window still has its old size, so the frame behind them (the veil,
        // the border) is painted for the final one.
        private Bitmap ContentPicture(int x, int y, int w, int h)
        {
            var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h));
            PaintAs = new Size(x + w, y + h);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                    foreach (var part in new Control[] { controlWorkspace, pnlMain, pnlDrawer, pnlPages })
                    {
                        // In the wide Controle, the core and drawer are already
                        // in the workspace picture. Never draw them twice.
                        if (part.Parent != this || !part.Visible || part.Width <= 0 || part.Height <= 0) continue;
                        using (var one = new Bitmap(part.Width, part.Height))
                        {
                            part.DrawToBitmap(one, new Rectangle(0, 0, part.Width, part.Height));
                            g.DrawImageUnscaled(one, part.Left - x, part.Top - y);
                        }
                    }
                return bmp;
            }
            catch { bmp.Dispose(); throw; }
            finally { PaintAs = Size.Empty; }
        }

        private void SendRailBack()
        {
            rail.SendToBack();
            pnlCompact.SendToBack();
        }

        private void LayoutCore()
        {
            if (WideFull) { LayoutCoreFull(); return; }   // 3.5.18: MainForm.ControlWorkspace.cs
            btnSummary.Visible = true;
            int w = pnlMain.Width - Px(24), x = Px(12), y = Px(12);
            cardSlots.Bounds = new Rectangle(x, y, w, Px(SlotsCardHeight));
            LayoutSlotsCard(w);
            y = cardSlots.Bottom + Px(8);
            cardSel.Bounds = new Rectangle(x, y, w, Px(HeroHeight));
            LayoutHero(w);
            y = cardSel.Bottom + Px(8);
            btnSummary.Bounds = new Rectangle(x, y, w, Px(44));
        }

        private void LayoutSlotsCard(int w)
        {
            lblSlotsCap.Bounds = new Rectangle(Px(14), Px(13), Px(140), Px(14));
            int y0 = Px(38);
            slotRow0.Bounds = new Rectangle(Px(1), y0, w - Px(2), Px(46));
            bool two = TwoSlots;
            slotRow1.Visible = two;
            addDivider.Visible = !two;
            btnAddSlot.Visible = !two;
            if (two) slotRow1.Bounds = new Rectangle(Px(1), y0 + Px(46), w - Px(2), Px(46));
            else
            {
                addDivider.Bounds = new Rectangle(Px(1), y0 + Px(46), w - Px(2), 1);
                btnAddSlot.Bounds = new Rectangle(Px(1), y0 + Px(46) + 1, w - Px(2), Px(33));
            }
            RefreshSlotActions();
        }

        // 3.5.8: the FLUXO tag right after "SELECIONADA · VAGA 1".
        private void PlaceFlowTag()
        {
            if (tagFlow == null || lblSelCap == null || cardSel == null) return;
            int capW = Draw.MeasureText(lblSelCap.Text ?? "", lblSelCap.Font, lblSelCap.LetterSpacing).Width + Px(4);
            // The eyebrow ends where its words do while the tag is beside it.
            int inner = WideFull ? _heroTextW : cardSel.Width - Px(14) * 2;
            lblSelCap.Width = tagFlow.Visible ? Math.Min(inner, capW) : inner;
            if (!tagFlow.Visible) return;
            tagFlow.Bounds = new Rectangle(lblSelCap.Left + capW + Px(6), lblSelCap.Top - Px(2), tagFlow.NaturalWidth, Px(18));
        }

        // 3.5.8: the slot's flow on its page ("Ver no mapa").
        private void OpenSlotFlowOnMap()
        {
            if (!Sel.HasFlow) return;
            pageFlows.OpenOn(Sel.FlowPath, null, false);
            GoToPage("fluxos");
        }

        // 3.5.8: the slot's flow rehearsed ("Ensaiar"), as from its page.
        private void RehearseSlotFlow()
        {
            if (!Sel.HasFlow) return;
            string why;
            if (!((IPageHost)this).Rehearse(Sel.FlowPath, out why) && why != null)
            {
                SetStatus("O ensaio não começou", _theme.Warning);
                lblInfo.Text = why;
            }
        }

        private void LayoutHero(int w)
        {
            int pad = Px(14);
            int inner = w - pad * 2;
            lblSelCap.Bounds = new Rectangle(pad, Px(12), inner, Px(14));
            PlaceFlowTag();   // 3.5.8
            lblTitle.Bounds = new Rectangle(pad, Px(29), inner, Px(31));
            lblSub.Bounds = new Rectangle(pad, Px(62), inner, Px(18));
            LayoutStatusRow();
            btnPlay.Bounds = new Rectangle(pad, Px(156), inner, Px(50));
            LayoutHeroTiles();
        }

        // Dot, headline and the chip on one line; the explanation under it,
        // across the card. A long headline wins over the chip: the chip is
        // said again in its tooltip and in Detalhes, the headline nowhere else.
        private void LayoutStatusRow()
        {
            if (cardSel == null || lblStatus == null) return;
            if (WideFull) { LayoutStatusRowFull(); return; }
            int w = cardSel.Width, pad = Px(14), y = Px(90);
            int textX = Px(34);
            dotStatus.Bounds = new Rectangle(Px(12), y + Px(4), Px(14), Px(14));
            int headW = Draw.MeasureText(lblStatus.Text ?? "", lblStatus.Font, 0f).Width + Px(2);
            int chipW = Math.Min(lblEmu.PreferredChipWidth, Px(190));
            int roomBeside = w - pad - textX - Px(8);
            bool chip = !string.IsNullOrEmpty(lblEmu.Text);
            bool back = BackToFlowShown;
            if (btnBackToFlow != null) btnBackToFlow.Visible = back;
            if (back)
            {
                int bw = btnBackToFlow.NaturalWidth;
                btnBackToFlow.Bounds = new Rectangle(w - pad - bw, y - Px(1), bw, Px(24));
                chip = false;
            }
            if (chip && headW > roomBeside - chipW)
            {
                chipW = roomBeside - headW;
                if (chipW < Px(84)) chip = false;
            }
            lblEmu.Visible = chip;
            if (chip) lblEmu.Bounds = new Rectangle(w - pad - chipW, y - Px(1), chipW, Px(24));
            int headRight = back ? btnBackToFlow.Left - Px(8) : chip ? lblEmu.Left - Px(8) : w - pad;
            lblStatus.Bounds = new Rectangle(textX, y, Math.Max(Px(40), headRight - textX), Px(22));
            lblInfo.Bounds = new Rectangle(textX, y + Px(24), w - pad - textX, Px(36));
        }

        private void LayoutHeroTiles()
        {
            if (cardSel == null || btnSwap == null) return;
            if (WideFull) { LayoutHeroTilesFull(); return; }
            int pad = Px(14), gap = Px(8), y = Px(215), h = Px(66);
            int inner = cardSel.Width - pad * 2;
            if (_macro.IsAutoClick)
            {
                int tw = (inner - gap) / 2;
                btnEditSteps.Bounds = new Rectangle(pad, y, tw, h);
                btnSwap.Bounds = new Rectangle(pad + tw + gap, y, inner - tw - gap, h);
            }
            else
            {
                int tw = (inner - gap * 2) / 3;
                btnEditSteps.Bounds = new Rectangle(pad, y, tw, h);
                btnRecord.Bounds = new Rectangle(pad + tw + gap, y, tw, h);
                btnSwap.Bounds = new Rectangle(pad + (tw + gap) * 2, y, inner - (tw + gap) * 2, h);
            }
        }

        private void LayoutDrawer()
        {
            if (pnlDrawer == null || !pnlDrawer.Visible && !_drawerOpen) return;
            int w = pnlDrawer.Width, h = pnlDrawer.Height;
            if (w <= 0) return;
            drawerTabs.Bounds = new Rectangle(Px(10), Px(7), Px(220), Px(30));
            btnDrawerClose.Bounds = new Rectangle(w - Px(6) - Px(32), Px(9), Px(32), Px(26));
            drawerLine.Bounds = new Rectangle(0, Px(44), w, 1);
            bool details = drawerTabs.SelectedIndex == 1;
            drawerRun.Visible = !details;
            drawerDetails.Visible = details;
            var body = new Rectangle(0, Px(45), w, Math.Max(0, h - Px(45)));
            drawerRun.Bounds = body;
            drawerDetails.Bounds = body;
            if (details) LayoutDetails(); else LayoutRunView();
        }

        private void LayoutRunView()
        {
            int w = drawerRun.ClientSize.Width;
            int x = Px(12), inner = w - Px(24);
            int y = Px(10);
            lblDrTop.Bounds = new Rectangle(x, y, inner, Px(18));
            y = lblDrTop.Bottom + Px(8);
            // The names share a column, so the controls start at the same x;
            // measured over every line, shown or not, so switching to Autoclique
            // does not move the controls.
            int nameW = 0;
            foreach (var row in new[] { rowMode, rowSpeed, rowLoop, rowInterval, rowButton })
                nameW = Math.Max(nameW, Draw.MeasureText(_rowCap[row].Text, _rowCap[row].Font, 0f).Width);
            int colX = Px(14) + Px(20) + Px(10) + nameW + Px(12);
            int py = Px(2), lines = 0;
            foreach (var l in _runLines) l.Visible = false;
            foreach (var row in new[] { rowMode, rowSpeed, rowLoop, rowInterval, rowButton })
            {
                if (!row.Visible) continue;
                if (py > Px(2) && lines < _runLines.Count)
                {
                    _runLines[lines].Bounds = new Rectangle(Px(14), py, inner - Px(28), 1);
                    _runLines[lines].Visible = true;
                    _runLines[lines].BringToFront();
                    lines++;
                }
                py = LayoutDrawerRow(row, py, inner, colX, nameW);
            }
            runPanel.Bounds = new Rectangle(x, y, inner, py + Px(2));
            y = runPanel.Bottom + Px(10);
            if (_showGuidePreparation)
            {
                LayoutGuidePreparation(inner);
                guidePreparation.Location = new Point(x, y);
                y = guidePreparation.Bottom + Px(12);
            }
            lblKeysCap.Bounds = new Rectangle(x, y, inner, Px(14));
            y = lblKeysCap.Bottom + Px(6);
            int kh = kvKeys.PreferredHeightFor(inner) + Px(16);
            kvKeys.Bounds = new Rectangle(x, y, inner, kh);
            lnkKeys.Location = new Point(Px(10), kvKeys.Height - Px(7) - lnkKeys.Height);
            y = kvKeys.Bottom + Px(8);
            if (KeysChoiceShown)
            {
                lblKbCap.Bounds = new Rectangle(x, y + Px(2), inner, Px(14));
                y = lblKbCap.Bottom + Px(6);
                kbChoice.Bounds = new Rectangle(x, y, inner, kbChoice.PreferredHeightFor(inner));
                y = kbChoice.Bottom + Px(8);
            }
            int tipH = tipRun.PreferredHeightFor(inner);
            // The note sits at the bottom when there is room (like the design),
            // right after the rows when there is not.
            int tipY = Math.Max(y, drawerRun.ClientSize.Height - Px(12) - tipH);
            tipRun.Bounds = new Rectangle(x, tipY, inner, tipH);
            drawerRun.ContentHeight = tipRun.Bottom + Px(8);
        }

        private void LayoutGuidePreparation(int width)
        {
            int pad = Px(12), gap = Px(6), inner = Math.Max(Px(40), width - pad * 2);
            int switchW = Px(40), switchH = Px(20);
            int titleW = Math.Max(1, inner - switchW - Px(12));
            int titleH = Math.Max(switchH, Draw.MeasureWrappedHeight(lblGuideChoice.Text, lblGuideChoice.Font, titleW));
            lblGuideChoice.Bounds = new Rectangle(pad, pad, titleW, titleH);
            swGuideBeforePlay.Bounds = new Rectangle(width - pad - switchW, pad + (titleH - switchH) / 2, switchW, switchH);
            int y = lblGuideChoice.Bottom + gap;
            int helpH = Draw.MeasureWrappedHeight(lblGuideHelp.Text, lblGuideHelp.Font, inner);
            lblGuideHelp.Bounds = new Rectangle(pad, y, inner, helpH);
            y = lblGuideHelp.Bottom + Px(8);
            int photoH = Draw.MeasureWrappedHeight(lblGuidePhoto.Text, lblGuidePhoto.Font, inner);
            lblGuidePhoto.Bounds = new Rectangle(pad, y, inner, photoH);
            y = lblGuidePhoto.Bottom + Px(10);
            // At the narrowest drawer width the labels stay legible on their
            // own lines; no clipped text or off-card toggle at high DPI.
            bool stack = inner < Px(260);
            int buttonH = Px(32), half = (inner - gap) / 2;
            btnPrepareMacro.Bounds = new Rectangle(pad, y, stack ? inner : half, buttonH);
            btnGuidePhoto.Bounds = stack ? new Rectangle(pad, btnPrepareMacro.Bottom + gap, inner, buttonH)
                : new Rectangle(btnPrepareMacro.Right + gap, y, inner - half - gap, buttonH);
            guidePreparation.Size = new Size(width, btnGuidePhoto.Bottom + pad);
        }

        // One line of the panel at `y`: icon and name on the left, the control
        // from `colX` on the same line, the help under the control. Returns
        // the bottom of the line.
        private int LayoutDrawerRow(Card row, int y, int w, int colX, int nameW)
        {
            int top = Px(12), line = Px(30);
            _rowIcon[row].Bounds = new Rectangle(Px(14), top + (line - Px(20)) / 2, Px(20), Px(20));
            _rowCap[row].Bounds = new Rectangle(Px(44), top, nameW + Px(4), line);
            int controlsW = row == rowMode ? Px(DesignWidth(segWhere))
                : row == rowSpeed ? Px(DesignWidth(segSpeed) + (lblSpeedWarn.Visible ? 24 : 0))
                : row == rowLoop ? Px(DesignWidth(segLoop))
                : row == rowInterval ? Px(96 + 8 + DesignWidth(segUnit))
                : Px(DesignWidth(segButton));
            // The wide workspace has a narrower configuration card. Its
            // existing inputs move to their own line instead of being cut.
            bool stacked = w < colX + controlsW + Px(14);
            int cx = stacked ? Px(14) : colX;
            int cy = stacked ? top + line + Px(6) : top;
            int bottom = cy + line;
            if (row == rowMode) { segWhere.Bounds = new Rectangle(cx, cy, Px(DesignWidth(segWhere)), line); }
            else if (row == rowSpeed)
            {
                segSpeed.Bounds = new Rectangle(cx, cy, Px(DesignWidth(segSpeed)), line);
                lblSpeedWarn.Bounds = new Rectangle(segSpeed.Right + Px(8), cy + (line - Px(16)) / 2, Px(16), Px(16));
            }
            else if (row == rowLoop)
            {
                segLoop.Bounds = new Rectangle(cx, cy, Px(DesignWidth(segLoop)), line);
                // The minutes, when Tempo is chosen, on a line of their own
                // under the choice: beside it they do not fit the column.
                stpLoop.Bounds = new Rectangle(cx, bottom + Px(6), Px(88), line);
                lblLoopUnit.Bounds = new Rectangle(stpLoop.Right + Px(6), bottom + Px(6), Px(40), line);
                if (stpLoop.Visible) bottom = stpLoop.Bottom;
            }
            else if (row == rowInterval)
            {
                stpInterval.Bounds = new Rectangle(cx, cy, Px(96), line);
                segUnit.Bounds = new Rectangle(stpInterval.Right + Px(8), cy, Px(DesignWidth(segUnit)), line);
            }
            else if (row == rowButton) segButton.Bounds = new Rectangle(cx, cy, Px(DesignWidth(segButton)), line);
            var d = _rowDesc[row];
            int dw = w - cx - Px(14);
            int dy = bottom + Px(5);
            int dh = Draw.MeasureWrappedHeight(d.Text, d.Font, dw) + Px(2);
            d.Bounds = new Rectangle(cx, dy, dw, dh);
            row.Bounds = new Rectangle(0, y, w, dy + dh + Px(12));
            return row.Bottom;
        }

        // The width FitWidth measured, in design pixels: it was measured on the
        // screen, so it is already scaled and Px() would scale it twice (at
        // 150% the options ended a third of the way into a wider box).
        private readonly Dictionary<Control, int> _designW = new Dictionary<Control, int>();
        private int DesignWidth(Control c)
        {
            int v;
            if (!_designW.TryGetValue(c, out v)) { v = (int)Math.Round(c.Width * 96.0 / c.DeviceDpi); _designW[c] = v; }
            return v;
        }

        private void LayoutDetails()
        {
            if (drawerDetails == null || !drawerDetails.Visible) return;
            int w = drawerDetails.ClientSize.Width;
            int x = Px(12), inner = w - Px(24);
            int y = Px(10);
            if (lblDetailsEmpty.Visible)
            {
                lblDetailsEmpty.Bounds = new Rectangle(x, y, inner, Px(34));
                y = lblDetailsEmpty.Bottom + Px(10);
            }
            foreach (var k in new[] { kvTarget, kvCoords, kvRecorded, kvFile })
            {
                if (!k.Visible) continue;
                k.Bounds = new Rectangle(x, y, inner, k.PreferredHeightFor(inner));
                y = k.Bottom + Px(6);
            }
            y += Px(2);
            lblActionsCap.Bounds = new Rectangle(x, y, inner, Px(14));
            y = lblActionsCap.Bottom + Px(6);
            int half = (inner - Px(6)) / 2;
            btnSaveCopy.Bounds = new Rectangle(x, y, half, Px(32));
            btnExport.Bounds = new Rectangle(x + half + Px(6), y, inner - half - Px(6), Px(32));
            y = btnSaveCopy.Bottom + Px(6);
            // Decide the caption alongside the actual layout. RefreshDetails
            // can run with the drawer hidden, when Visible also reflects the
            // hidden ancestor rather than the button's own eligibility.
            btnFolder.Caption = btnCamera.Visible ? "Abrir pasta" : btnVisualReference.Visible ? "" : "Abrir pasta das automações";
            if (btnCamera.Visible)
            {
                btnFolder.Bounds = new Rectangle(x, y, half, Px(32));
                btnCamera.Bounds = new Rectangle(x + half + Px(6), y, inner - half - Px(6), Px(32));
            }
            else if (btnVisualReference.Visible)
            {
                btnVisualReference.Bounds = new Rectangle(x, y, inner - Px(38), Px(32));
                btnFolder.Bounds = new Rectangle(x + inner - Px(32), y, Px(32), Px(32));
            }
            else btnFolder.Bounds = new Rectangle(x, y, inner, Px(32));
            y = btnFolder.Bottom + Px(6);
            if (btnVisualReference.Visible && btnCamera.Visible)
            {
                btnVisualReference.Bounds = new Rectangle(x, y, inner, Px(34));
                y = btnVisualReference.Bottom + Px(6);
            }
            if (btnUnbind.Visible)
            {
                btnUnbind.Bounds = new Rectangle(x, y, inner, Px(32));
                y = btnUnbind.Bottom;
            }
            drawerDetails.ContentHeight = y + Px(8);
        }

        // A relayout moves, hides and shows controls all over the window, and
        // the texts change right after it. Painted control by control, the
        // screen would show the old and the new layout mixed for a frame or
        // two; once the whole change is done (the posted call runs before the
        // next paint) the new layout goes on screen in one step.
        private bool _presentPending;
        private void PresentLayoutAtOnce()
        {
            if (_presentPending || !IsHandleCreated || _compact) return;
            _presentPending = true;
            BeginInvoke((Action)delegate
            {
                _presentPending = false;
                if (IsDisposed || _compact) return;
                var area = OnPage ? pnlPages : WideNow ? (Control)controlWorkspace : pnlMain;
                if (area.Visible) cover.Present(area);
            });
        }

        // The header action beside "Automações": Remover (the selected slot's
        // file leaves the slot, not the library) or, for an empty second
        // slot, Fechar 2ª vaga. Never both, and never while it runs.
        private void RefreshSlotActions()
        {
            if (btnClearSlot == null || cardSlots == null) return;
            bool idle = _mode == Mode.Idle;   // the selected slot; the other one may be running
            bool occupied = _macro.HasContent || !string.IsNullOrEmpty(_macroPath);
            int action = SlotHeaderActionFor(TwoSlots, _sel, occupied, idle);
            btnClearSlot.Visible = action == 1;
            btnDropSlot.Visible = action == 2;
            // 3.5.18: the wide Controle has no header over the slots: the action
            // goes to the right end of the selected slot's own card, which
            // leaves it the room.
            Control home = cardSlots;
            if (WideFull) home = _sel == 1 && TwoSlots ? (Control)slotRow1 : slotRow0;
            int reserve = 0;
            foreach (var b in new[] { btnClearSlot, btnDropSlot })
            {
                if (b.Parent != home) { b.Parent = home; b.BringToFront(); }
                int bw = Math.Max(Px(70), b.MinimumWidthForCaption);
                if (home == cardSlots) b.Bounds = new Rectangle(cardSlots.Width - Px(8) - bw, Px(7), bw, Px(26));
                else
                {
                    b.Bounds = new Rectangle(home.Width - Px(10) - bw, (home.Height - Px(26)) / 2, bw, Px(26));
                    if ((b == btnClearSlot && action == 1) || (b == btnDropSlot && action == 2)) reserve = bw + Px(10);
                }
            }
            slotRow0.ReserveRight = home == slotRow0 ? reserve : 0;
            slotRow1.ReserveRight = home == slotRow1 ? reserve : 0;
            slotRow0.Invalidate();
            slotRow1.Invalidate();
        }

        private void RefreshSlots()
        {
            if (slotRow0 == null) return;
            for (int i = 0; i < 2; i++)
            {
                var row = i == 0 ? slotRow0 : slotRow1;
                var s = _slots[i];
                bool empty = s.Macro.IsEmpty && string.IsNullOrEmpty(s.Path);
                row.Selected = i == _sel;
                row.Empty = empty;
                row.MacroName = empty ? "Escolher macro..." : MacroName(s);
                row.Where = empty ? "" : s.HasFlow ? "fluxo · " + s.Macro.WhereLabel : s.Macro.WhereLabel;
                row.Icon = empty ? null : IconOf(s.Macro);
                if (row.CardStyle)
                {
                    // 3.5.18: the card's second line, "Tela do PC · [logo] Roblox",
                    // and the slot's key (the one Rodar shows for it).
                    string where = s.Macro.WhereLabel, mode = ModeLabel(s.Macro);
                    row.WherePrefix = empty ? "" : (s.HasFlow ? "Fluxo · " : "") + (mode != where ? mode + " · " : "");
                    row.Where = empty ? "Vaga vazia" : where;
                    var key = SlotPlayKey(i);
                    row.KeyText = key != null && key.IsBound ? key.Display() : "";
                }

                if (s.Running)
                {
                    bool waiting = s.State == PlayerState.Paused || s.State == PlayerState.Countdown;
                    row.DotColor = waiting ? _theme.Warning : _theme.Success;
                    row.Pulsing = !waiting;
                    row.StateColor = waiting ? _theme.Warning : _theme.Success;
                    row.State = waiting ? s.Status : Tally(s) + " · " + FormatClock(s.Elapsed);
                }
                else if (_recording && i == _sel)
                {
                    row.DotColor = _theme.Danger;
                    row.Pulsing = true;
                    row.StateColor = _theme.Danger;
                    row.State = "gravando";
                }
                else if (s.RefusedWhy.Length > 0)
                {
                    // Rodar was pressed and refused: the line says so instead
                    // of "parado", which looked like nothing had happened.
                    row.DotColor = _theme.Warning;
                    row.Pulsing = false;
                    row.StateColor = _theme.Warning;
                    row.State = s.RefusedWhy;
                }
                else
                {
                    row.DotColor = _theme.Muted;
                    row.Pulsing = false;
                    row.StateColor = Color.Empty;
                    row.State = empty ? "" : "parado";
                }
                row.CanRename = CanRenameControlSlot(i);
                // Set only when it changes: a running slot refreshes every tick.
                string tip = empty ? "Escolher a automação desta vaga" : MacroName(s) + (row.State.Length > 0 ? " · " + row.State : "");
                string had;
                if (!_rowTips.TryGetValue(row, out had) || had != tip) { _tips.SetToolTip(row, tip); _rowTips[row] = tip; }
                row.Invalidate();
            }
            UpdateStatusDot();
        }

        // The list floats over the window instead of pushing it taller, so
        // choosing a macro never changes the window's size.
        private void OpenPicker(Control anchor)
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            // The list is not a dialog: the hotkeys stay registered while it
            // is open. Only the slot it fills must be idle.
            if (_recording || OnPage) return;
            if (Sel.Running)
            {
                SetStatus("Pare esta automação antes", _theme.Warning);
                lblInfo.Text = "Troque o item desta vaga depois de pará-la; a outra vaga pode continuar rodando.";
                return;
            }
            var below = anchor.PointToScreen(new Point(anchor.Width, anchor.Height + 4));
            var at = pnlMain.PointToClient(below);
            if (at.Y < 4) at.Y = 4;

            // One list, one kind: the list shows what fits the mode in front of
            // the user, and the footer offers to create that same kind.
            string required = null, blocked = null, headline;
            bool offerNew = !_macro.IsAutoClick, offerAuto = _macro.IsAutoClick;
            if (TwoSlots)
            {
                var other = _slots[1 - _sel];
                bool otherOccupied = !string.IsNullOrEmpty(other.Path) || other.Macro.HasContent;
                if (otherOccupied)
                    blocked = other.Path;
                if (_macro.IsAutoClick)
                {
                    required = "autoclick";
                    offerNew = false;
                    offerAuto = !otherOccupied || !UsesMouse(other.Macro);
                    headline = "Autocliques para a " + (_sel + 1) + "ª vaga";
                }
                else
                {
                    required = otherOccupied && UsesMouse(other.Macro)
                        ? "emulator"
                        : (_macro.IsDesktop ? "desktop" : "emulator");
                    if (required != "emulator") required = "desktop";
                    offerAuto = false;
                    headline = required == "emulator" ? "Macros do emulador" : "Macros da tela do PC";
                }
            }
            else if (Sel.Macro.IsAutoClick)
            {
                required = "autoclick";
                offerNew = false;
                offerAuto = true;
                headline = "Autocliques";
            }
            else
            {
                required = Desktop ? "desktop" : "emulator";
                headline = Desktop ? "Macros da tela do PC" : "Macros do emulador";
            }
            // The flows follow the macros (never with an autoclick: a flow is
            // a macro that watches the screen). 3.5.19: each holds its macros,
            // shut (one with no main macro yet only holds them), and the list
            // goes by what went into a slot last.
            List<LibraryEntry> entries;
            string readError;
            if (!MacroLibrary.TryAll(out entries, out readError))
            {
                SetStatus("Biblioteca indisponível", _theme.Warning);
                lblInfo.Text = readError;
                return;
            }
            List<LibraryEntry> drafts = null;
            if (required != "autoclick")
            {
                var flows = FlowLibrary.AsGroups(out readError);
                if (!string.IsNullOrEmpty(readError))
                {
                    SetStatus("Somente macros disponíveis", _theme.Warning);
                    lblInfo.Text = readError;
                }
                entries.AddRange(flows.FindAll(FlowLibrary.Choosable));
                drafts = flows.FindAll(f => !FlowLibrary.Choosable(f));
            }
            picker.GroupFlows = drafts;
            picker.OpenFlow = null;
            picker.Recent = RecentForPicker();
            picker.Open(entries, required, Sel.HasFlow ? Sel.FlowPath : Sel.Path, blocked, headline, at, offerNew, offerAuto);

            // In the wide workspace the core may be partly scrolled away.
            // Fit to its VISIBLE intersection, not its logical content height.
            // Opening focuses the picker and can itself reveal/scroll it, so
            // measure this after Open() has run the real focus handlers.
            var visible = pnlMain.ClientRectangle;
            if (WideNow)
            {
                var coreScreen = pnlMain.RectangleToScreen(pnlMain.ClientRectangle);
                var viewScreen = controlWorkspace.RectangleToScreen(controlWorkspace.ClientRectangle);
                visible = pnlMain.RectangleToClient(Rectangle.Intersect(coreScreen, viewScreen));
            }
            int ceiling = visible.Top + Px(4);
            int maxBottom = visible.Bottom - Px(6);
            picker.FitHeight(Math.Max(1, maxBottom - ceiling));
            picker.Room = Rectangle.FromLTRB(visible.Left, ceiling, visible.Right, Math.Max(ceiling + 1, maxBottom));
            if (picker.Bottom > maxBottom)
            {
                var above = pnlMain.PointToClient(anchor.PointToScreen(new Point(0, -4)));
                int top = above.Y - picker.Height;
                if (top < ceiling) top = Math.Max(ceiling, maxBottom - picker.Height);
                picker.Top = top;
            }
            picker.Top = Math.Max(ceiling, Math.Min(picker.Top, maxBottom - picker.Height));
            picker.Left = Math.Max(visible.Left + Px(4), Math.Min(picker.Left, visible.Right - Px(4) - picker.Width));
            if (WideNow) controlWorkspace.Reveal(picker);
            // It unrolls from the button: downwards from its top edge, or
            // upwards from its bottom edge when it opened above the button.
            var final = picker.Bounds;
            bool up = final.Top < pnlMain.PointToClient(anchor.PointToScreen(Point.Empty)).Y;
            _pickerTween.Start(Motion.OpenMs,
                delegate(double t)
                {
                    int h = Math.Max(1, Motion.Lerp(Px(24), final.Height, t));
                    picker.Bounds = new Rectangle(final.X, up ? final.Bottom - h : final.Y, final.Width, h);
                    picker.Update();
                },
                null);
        }

        private readonly Tween _pickerTween = new Tween();

        // 3.5.19: the order Trocar lists by: what went into a slot last, first.
        private List<string> RecentForPicker()
        {
            var list = new List<string>(_settings.RecentMacros ?? new List<string>());
            foreach (var f in _settings.RecentFlows ?? new List<string>()) list.Add(Path.Combine(FlowLibrary.Dir, f));
            return list;
        }

        // ---------------------------------------------------------------------------
        // Navigation: rail, pages, drawer

        private void SetDrawer(bool open)
        {
            if (_drawerOpen == open && !OnPage) return;
            var focused = KeyboardFocus.Remembered(this);
            bool returnFocus = !open && focused != null && pnlDrawer.Contains(focused);
            _railSlide.Finish();   // one slide of the window at a time
            _drawerOpen = open;
            _settings.DrawerOpen = open;
            _settings.Save();
            if (OnPage) { GoToPage("controle"); return; }
            RefreshSummaryLine();
            btnSummary.Invalidate();
            if (WideNow || !Motion.Enabled || !Visible || !IsHandleCreated || WindowState != FormWindowState.Normal)
            {
                ApplyLayout();
                // 3.5.18: a wide area too narrow for the two columns puts the
                // panel under the core, out of view: it opens into view.
                if (open && WideNow && pnlDrawer.Top >= pnlMain.Bottom) controlWorkspace.Reveal(pnlDrawer);
                if (returnFocus && DrawerOpener.CanSelect) DrawerOpener.Select();
                return;
            }
            // Opening, the drawer is laid out beside the core first and the
            // edge of the window slides out over it; closing, the edge slides
            // back over it and the drawer is put away at the end.
            if (open)
            {
                ApplyLayout(false);
                SlideWindow(TargetBounds(ShellSize), null);
            }
            else SlideWindow(TargetBounds(ShellSize), delegate
            {
                ApplyLayout();
                if (returnFocus && DrawerOpener.CanSelect) DrawerOpener.Select();
            });
        }

        private void TogglePin()
        {
            _railSlide.Finish();   // a second click: from where the first one ends
            _settings.RailMode = _settings.RailMode == "pinned" ? "hover" : "pinned";
            _settings.Save();
            ApplyRailMode();
            if (pageWindow != null) pageWindow.SyncRail();
        }

        // A page takes the core's place. Like the dialogs they replaced, pages
        // open only with nothing running, and the global keys are released
        // while one is on screen: a key field can then see any key, a name can
        // be typed freely, and nothing starts behind a page.
        internal void GoToPage(string page)
        {
            if (page == null || (page != "controle" && !_pages.ContainsKey(page))) return;
            if (page == _page)
            {
                if (page == "controle") _flowStartContext = false;
                rail.Collapse();
                return;
            }
            if (OnPage && !_pages[_page].CanLeavePage()) return;
            if (page != "controle" && _cameraBusy) return;
            if (page != "controle") CancelCamera(null);
            picker.Close();
            if (page != "controle")
            {
                if (DialogBlockedByRun()) return;
                // The library works on the files, so the slots are saved first;
                // the other pages never touch a slot, as before 3.0.
                if ((page == "biblioteca" || page == "fluxos") && !EnsureAllSlotsSaved()) return;
            }
            bool wasControl = !OnPage;
            // Whether the keyboard is in the part that goes away (the core,
            // the drawer or the page on screen). Hidden under the focus, it
            // handed the focus to whatever came next in line, often the rail;
            // with the window behind (a key pressed in the game on a page),
            // the window gave it back to the hidden part: nothing.
            var focused = KeyboardFocus.Remembered(this);
            bool focusGoes = focused != null &&
                (pnlMain.Contains(focused) || pnlPages.Contains(focused) || pnlDrawer.Contains(focused));
            if (OnPage) _pages[_page].LeavePage();
            if (wasControl && page != "controle" && _hotkeys != null) _hotkeys.UnregisterAll();
            _page = page;
            if (page == "controle") _flowStartContext = false;
            else if (page == "fluxos") _flowStartContext = !string.IsNullOrEmpty(_settings.PreparedFlow);
            if (page == "controle")
            {
                RegisterHotkeys();
                // A flow in a slot may have changed on the Fluxos page (its
                // main macro, its repeat): the slot shows it as it is now.
                for (int i = 0; i < 2; i++)
                    if (_slots[i].HasFlow && !_slots[i].Running) RefreshSlotFlow(_slots[i]);
                RefreshAll();
            }
            else
            {
                if (page == "biblioteca") pageLibrary.OpenOn(Sel.Path);
                _pages[page].EnterPage();
            }
            ApplyLayout();
            if (OnPage) _pages[_page].Offset = 0;
            // It goes to the first control of what is on screen now.
            if (focusGoes) (OnPage ? (Control)_pages[_page] : pnlMain).SelectNextControl(null, true, true, true, false);
        }

        // ---------------------------------------------------------------------------
        // Compact strip

        private void EnterCompact()
        {
            if (_compact) return;
            FinishMotion();
            // A minimised window reports the off-screen slot Windows parks it
            // in as its bounds. Restoring it first keeps the strip visible,
            // without taking the front: a run started by its key in the game
            // gives this app the right to, and "WindowState = Normal" used
            // it, pulling the keyboard away from the game ("saiu da frente").
            if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
            else if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            _compact = true;
            // The keyboard goes into the strip, and back to where it was when
            // the window grows again. Every part under it was hidden with
            // nothing visible next in line: it stayed on a hidden control,
            // which took the keys, or with the window behind came back to nothing.
            var kb = KeyboardFocus.Remembered(this);
            _keyboardBeforeStrip = kb != null && !pnlCompact.Contains(kb) ? kb : null;
            if (_hoverTimer != null) _hoverTimer.Start();
            rail.Collapse();
            rail.Visible = false;
            Bar.Visible = false;
            controlWorkspace.Visible = false;
            pnlMain.Visible = false;
            pnlPages.Visible = false;
            pnlDrawer.Visible = false;
            pnlCompact.Visible = true;
            pnlCompact.BringToFront();
            cover.BringToFront();
            ClientSize = CompactSize;
            CornerRadius = Px(StripLayout.Corner(CompactTwoRows, StripLineShown || AnyFlowLine));
            UpdateRegion();
            RefreshBackground();
            PlaceInCorner();
            // On top without being activated (the TopMost setter activates the
            // window, see above). ExitCompact puts it back as the setting says.
            ApplyWindowOpacity(_settings.CompactOpacity / 100.0);
            Invalidate();
            if (_keyboardBeforeStrip != null) pnlCompact.SelectNextControl(null, true, true, true, false);
        }

        private void ExitCompact()
        {
            if (!_compact) return;
            _compact = false;
            HideCompactPreparation();
            var kb = KeyboardFocus.Remembered(this);
            bool fromStrip = kb == null || pnlCompact.Contains(kb);
            if (_hoverTimer != null) _hoverTimer.Stop();
            CornerRadius = 8;
            UpdateRegion();
            pnlCompact.Visible = false;
            pnlCompact.SendToBack();
            rail.Visible = true;
            Bar.Visible = true;
            ApplyLayout();
            RefreshBackground();
            ApplyWindowOpacity(_settings.Opacity / 100.0);
            dotCompact.Pulsing = false;
            Invalidate();
            if (fromStrip)
            {
                var back = _keyboardBeforeStrip;
                if (back != null && !back.IsDisposed && back.CanSelect) back.Select();
                else (OnPage ? (Control)_pages[_page] : pnlMain).SelectNextControl(null, true, true, true, false);
            }
            _keyboardBeforeStrip = null;
        }

        // ---------------------------------------------------------------------------
        // IPageHost

        Settings IPageHost.Settings { get { return _settings; } }
        Theme IPageHost.Theme { get { return _theme; } }
        bool IPageHost.TwoSlots { get { return TwoSlots; } }
        Form IPageHost.Window { get { return this; } }

        bool IPageHost.SaveSettings(out string error)
        {
            if (_settings.Save()) { error = null; return true; }
            error = Settings.LastSaveError ?? "falha ao gravar settings.json";
            return false;
        }

        void IPageHost.ApplyTheme()
        {
            ApplyThemeAll();
            if (OnPage) _pages[_page].Relayout();
            Invalidate(true);
        }

        void IPageHost.ApplyWindow() { ApplyWindowSettings(); }

        void IPageHost.ApplyRail()
        {
            ApplyRailMode();
        }

        // 3.5.15: ⤢ on the flow's map: the window takes the work area while
        // Fluxos is on screen, and gives it back on the way out (or on ⤡).
        // 3.5.16: □ on the bar the same, on every page but Controle.
        bool IPageHost.FlowsWide { get { return _settings.FlowsWide; } }

        void IPageHost.SetFlowsWide(bool wide)
        {
            if (_settings.FlowsWide == wide) return;
            _settings.FlowsWide = wide;
            _settings.Save();
            ApplyLayout();
        }

        // Whether `key` could be registered now. The app's own keys are
        // released while a page is on screen, so a trial tells the truth.
        bool IPageHost.CanRegister(Hotkey key)
        {
            if (key == null || !key.IsBound || !IsHandleCreated) return true;
            const int probeId = 0x7F31;
            bool ok = Native.RegisterHotKey(Handle, probeId, key.Modifiers | Native.MOD_NOREPEAT, (uint)key.Key);
            if (ok) Native.UnregisterHotKey(Handle, probeId);
            return ok;
        }

        int IPageHost.Ask(string title, string message, string[] buttons, ButtonRole[] roles)
        {
            return Ask(title, message, buttons, roles);
        }

        int IPageHost.Ask(ChoiceSpec spec) { return Ask(spec); }

        void IPageHost.GoTo(string page) { GoToPage(page); }
        void IPageHost.KeysOverlayChanged() { KeysOverlayChoiceChanged(); }
        void IPageHost.ShowKeyboardSettings() { ShowKeyboardSettings(); }
        StripSample IPageHost.StripSample() { return StripPreviewSample(); }

        string IPageHost.SlotPath(int index)
        {
            if (index < 0 || index > 1 || (index == 1 && !TwoSlots)) return "";
            return ControlChoice(index).Path ?? "";
        }

        void IPageHost.UseFromLibrary(string path)
        {
            GoToPage("controle");
            if (!OnPage) LoadIntoSelected(path);
        }

        // A file the library renamed (to), sent to Lixeira (to == null) or
        // changed in place (to == from). The slots and the modes' memories
        // follow at once.
        void IPageHost.LibraryMoved(string from, string to, Macro saved)
        { ApplyLibraryMove(from, to, saved); }

        private bool ApplyLibraryMove(string from, string to, Macro saved)
        {
            _settings.RecentMacroMoved(from, to);   // 3.5.19: Trocar's order keeps its place
            // MacroLibrary.Rename already moved the dependencies before
            // deleting the old name. A trashed macro stays named in flows,
            // so Restaurar brings those flows back as they were.
            // 3.5: what a slot waiting for a flow's new macro held before comes
            // back under the new name (or not at all, sent to the Lixeira).
            var rec = _flowRecord;
            if (rec != null)
            {
                var loan = rec.Loan;
                if (SamePath(loan.Path, from)) loan.Path = to ?? "";
                if (SamePath(loan.Before, from)) loan.Before = to ?? "";
                if (SamePath(loan.LastAuto, from)) loan.LastAuto = to ?? "";
                if (SamePath(loan.LastEmu, from)) loan.LastEmu = to ?? "";
                if (SamePath(loan.LastPc, from)) loan.LastPc = to ?? "";
            }
            for (int i = 0; i < 2; i++)
            {
                var s = _slots[i];
                if (SamePath(s.Before, from)) s.Before = to ?? "";
                if (SamePath(s.LastAuto, from)) s.LastAuto = to ?? "";
                if (SamePath(s.LastEmu, from)) s.LastEmu = to ?? "";
                if (SamePath(s.LastPc, from)) s.LastPc = to ?? "";
                if (!SamePath(s.Path, from)) continue;
                if (to != null && s.HasFlow)
                {
                    // A temporary lock after a rename must not lose the flow.
                    // RefreshSlotFlow checks both files again before playing.
                    if (LoadFlowInto(s, s.FlowPath) != null)
                    {
                        if (saved != null)
                        {
                            s.Flow.Retarget(Path.GetFileName(from), Path.GetFileName(to));
                            s.FlowMainPath = s.Path = to;
                            s.Macro = saved.Clone();
                            s.Macro.LoopMode = s.Flow.LoopMode;
                            s.Macro.MaxMinutes = s.Flow.MaxMinutes;
                            s.Dirty = false;
                        }
                        else { DropFlow(s); LoadInto(s, to); }
                    }
                    ResetSlotRuntime(s);
                    continue;
                }
                if (to == null)
                {
                    DropFlow(s);
                    PutBlankMacroInSlot(i, s.Macro.Target);
                    s.Before = "";
                    if (i == _sel)
                    {
                        SetStatus("Vaga vazia", _theme.Text);
                        lblInfo.Text = "A automação saiu da vaga e foi para a Lixeira.";
                    }
                }
                else
                {
                    if (saved != null) LoadSavedInto(s, to, saved.Clone());
                    else LoadInto(s, to);
                    ResetSlotRuntime(s);
                }
            }
            return PersistSlots();
        }

        private static bool SamePath(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
                   string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // ---------------------------------------------------------------------------
        // Ajuda > Trazer de outra versão

        void IPageHost.BringFromOtherVersion() { BringFromOtherVersion(); }

        // For the tests: the folder "chosen" in the folder dialog (null in the
        // app; "" is a dialog closed without choosing).
        internal static Func<string> PickFolderForTests = null;

        private const string BringTitle = "Trazer de outra versão";

        // The copy found (the most recently used one) or a folder chosen by
        // hand; then, when it has settings, whether they come too (they take
        // effect at the next start: this window saves its own when it closes).
        // The other copy is only read.
        private void BringFromOtherVersion()
        {
            var found = Importer.FindHere(Settings.Dir, null);
            Importer.Source source;
            if (found.Count == 0)
            {
                int c = Ask(BringTitle,
                    "Não achei outra cópia do MacroTouch neste PC (procurei nos atalhos do MacroTouch, em Documentos\\MacroTouch " +
                    "e nas pastas ao lado desta). Se ela está em outro lugar, escolha a pasta dela.",
                    new[] { "Cancelar", "Escolher pasta..." }, new[] { ButtonRole.Neutral, ButtonRole.Accent });
                if (c != 1) return;
                source = PickOtherVersion(null);
            }
            else
            {
                var sb = new System.Text.StringBuilder("Achei a " + found[0].Describe() + ".");
                if (found.Count > 1)
                {
                    sb.Append("\n\nTambém achei:");
                    for (int i = 1; i < found.Count && i <= 3; i++) sb.Append("\n• ").Append(found[i].Describe());
                    if (found.Count > 4) sb.Append("\n• e mais ").Append(found.Count - 4);
                }
                sb.Append("\n\nOs macros vêm como cópia: os que já existem aqui ficam como estão, e um diferente com o mesmo " +
                          "nome entra numerado. A outra cópia não muda.");
                int c = Ask(BringTitle, sb.ToString(), new[] { "Cancelar", "Outra pasta...", "Usar esta" },
                            new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent });
                if (c == 2) source = found[0];
                else if (c == 1) source = PickOtherVersion(found[0].Root);
                else return;
            }
            if (source == null) return;

            bool withSettings = false;
            if (source.HasSettings)
            {
                int c = Ask(BringTitle,
                    "Trazer também as configurações de lá (teclas, janela, aparência, vagas)? Elas substituem as desta versão " +
                    "na próxima vez que o MacroTouch abrir; as de agora ficam guardadas em " + Importer.BeforeImportName + ".",
                    new[] { "Cancelar", "Só os macros", "Macros e configurações" },
                    new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent });
                if (c < 1) return;
                withSettings = c == 2;
            }
            var r = Importer.Copy(source, Settings.Dir, withSettings, false);
            Ask(BringTitle, (r.HasProblems ? "Terminei, com problemas. " : "Pronto. ") + r.Summary() +
                " A outra cópia continua como estava.", new[] { "OK" }, new[] { ButtonRole.Accent });
        }

        private Importer.Source PickOtherVersion(string start)
        {
            string folder = PickFolderForTests != null ? PickFolderForTests() : WithModal(delegate
            {
                using (var dlg = new FolderBrowserDialog
                {
                    Description = "A pasta da outra versão do MacroTouch (a que tem o MacroTouch.exe e a pasta Macros).",
                    ShowNewFolderButton = false
                })
                {
                    if (!string.IsNullOrEmpty(start)) dlg.SelectedPath = start;
                    return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
                }
            });
            if (string.IsNullOrEmpty(folder)) return null;
            var s = Importer.SourceAt(folder, null, false);
            string here = System.IO.Path.GetFullPath(Settings.Dir).TrimEnd('\\');
            if (s != null && string.Equals(System.IO.Path.GetFullPath(s.Root).TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase))
            {
                Ask(BringTitle, "Essa é a pasta desta versão. Escolha a pasta da outra.", new[] { "OK" }, new[] { ButtonRole.Accent });
                return null;
            }
            if (s == null)
                Ask(BringTitle, "Essa pasta não tem macros nem configurações do MacroTouch: " + folder, new[] { "OK" }, new[] { ButtonRole.Accent });
            return s;
        }
    }

    // The drawer's own surface: a shade darker than the window, with its
    // edge toward the core.
    internal class DrawerPane : ThemedControl
    {
        public DrawerPane() { TabStop = false; }
        public bool Floating;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var form = FindForm() as ChromeForm;
            var tone = Theme.Blend(T.TitleBar, T.Background, 0.4);
            if (Floating)
            {
                var r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using (var path = Draw.Rounded(r, Dp.Of(this, 12)))
                {
                    if (form != null && form.ArtBackground) form.PaintGlass(g, this, path);
                    using (var b = new SolidBrush(form != null && form.ArtBackground ? Color.FromArgb(210, tone) : tone)) g.FillPath(b, path);
                    using (var p = new Pen(T.Border)) g.DrawPath(p, path);
                }
                base.OnPaint(e);
                return;
            }
            if (form != null && form.ArtBackground)
            {
                form.PaintGlass(g, this, null);
                using (var b = new SolidBrush(Color.FromArgb(190, tone))) g.FillRectangle(b, ClientRectangle);
            }
            else using (var b = new SolidBrush(tone)) g.FillRectangle(b, ClientRectangle);
            using (var p = new Pen(T.Divider)) g.DrawLine(p, 0, 0, 0, Height);
            base.OnPaint(e);
        }
    }
}
