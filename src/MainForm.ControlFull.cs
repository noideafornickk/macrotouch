using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the wide Controle. A line with the macro's name and what is done
    // with it; under it what the macro does, on the left, and how it runs, on
    // the right. Two macros: a card for each. None: how to begin. Recording
    // for a flow: only that.
    //
    // The small window's own controls stay as they are, out of sight, and
    // these act through them: every check and every save is the same one.
    public partial class MainForm
    {
        internal enum FullView { Welcome, One, Two, ForFlow }

        private FlowTitle fullTitle;
        private TitleLine fullLine;
        private IconButton fullNew, fullTwo, fullMore, fullTest, fullMap, fullBack;
        private StepsView fullSteps;
        private FlowNow fullFlow;
        private CenterCard fullForFlow;
        private ControlWelcome fullWelcome;
        private readonly RunPane[] fullRun = new RunPane[2];
        private PageNotice fullNotice;
        private IconButton fullPickWindow, fullRecordHere, fullChooseHere, fullRecordFlow;
        private ContextMenuStrip _fullMenu;
        private Timer _fullNewsTimer;

        private const int FullPad = 16, FullHead = 74, FullGap = 10, FullTwoGap = 12, FullFoot = 12;
        private const int FullPane = 340, FullPaneMin = 320, FullLeftMin = 400;
        internal const int FullMainMin = FullLeftMin + FullGap + FullPaneMin;

        private FullView _fullView = FullView.Welcome;
        private bool _fullShown, _fullForce, _fullBusy;
        private bool _statusWarns;              // the window's last headline is a warning
        private readonly HashSet<Control> _fullOn = new HashSet<Control>();   // what is shown (Visible says no while the window is away)
        private int _fullHold;                  // several changes at once: drawn at the end of them
        private Size _fullArea = Size.Empty;    // the room it has
        private readonly string[] _fullLook = { "", "" };     // what each panel shows now
        private string _fullLeft = "", _fullLeftFile = "", _fullHeadOf = "";
        private bool _fromMode;                 // the slot is empty because Modo was changed: the panel stays
        private string _fromModeName = "";
        private string _fullSaid = "", _fullSeen = "";
        private readonly MacroPicture[] _fullPictures = { new MacroPicture(), new MacroPicture() };
        private readonly StepScene[] _fullScenes = new StepScene[2];
        private readonly string[] _fullDocs = { "", "" }, _fullFacts = { "", "" }, _fullFiles = { "", "" };
        private int _fullWays = -1;             // the buttons in the middle of the left card
        private Bitmap _fullStage;              // the screen a flow's new macro starts from
        private string _fullStageOf;

        // For the tests.
        internal FullView CurrentFullViewForTests { get { return CurrentFullView; } }

        private void Put(Control c, bool on)
        {
            if (on) _fullOn.Add(c); else _fullOn.Remove(c);
            c.Visible = on;
        }

        // The small window, or a page, takes its place: what it was saying is over.
        private void HideFull()
        {
            HideNotice();
            _fullSaid = "";
            _fullSeen = NewsKey;
            foreach (var c in FullParts) Put(c, false);
            _fullShown = false;
        }

        // What the list of macros opens under.
        private Control FullListAnchor
        {
            get
            {
                if (WideFull && _fullView == FullView.Two) return fullRun[_sel].Shown != null && fullRun[_sel].Shown.Blank ? (Control)fullRun[_sel].Choose : fullRun[_sel].Title;
                return _fullView == FullView.Welcome ? (Control)fullWelcome.Library : fullTitle;
            }
        }

        private static bool IsBlank(Slot s) { return s.Macro.IsEmpty && string.IsNullOrEmpty(s.Path); }

        private FullView CurrentFullView
        {
            get
            {
                if (_flowRecord != null && (HeldForFlow(_flowRecord.Loan.Index) || _flowRecord.Finishing)) return FullView.ForFlow;
                if (TwoSlots) return FullView.Two;
                return IsBlank(Sel) && !_recording && !_fromMode ? FullView.Welcome : FullView.One;
            }
        }

        // ---------------------------------------------------------------------------
        // Building

        private void BuildControlFull()
        {
            fullTitle = new FlowTitle { What = "macro" };
            fullLine = new TitleLine();
            fullNew = HeadButton(Icons.Plus, "Novo macro", ButtonRole.Ghost);
            fullTest = HeadButton(Icons.Flask, "Testar", ButtonRole.Neutral);
            fullTest.MenuArrow = true;
            fullMap = HeadButton(Icons.Map, "Ver no mapa", ButtonRole.Neutral);
            fullTwo = HeadButton(Icons.Plus, "Rodar outro junto", ButtonRole.Neutral);
            fullMore = HeadButton(Icons.More, "", ButtonRole.Neutral);
            fullMore.AccessibleName = "Mais ações";
            fullBack = HeadButton(Icons.Left, "Voltar ao fluxo", ButtonRole.Neutral);
            fullSteps = new StepsView(_tips);
            fullFlow = new FlowNow(_tips);
            fullForFlow = new CenterCard("Onde você joga?", "No emulador", "Na tela do PC");
            fullWelcome = new ControlWelcome();
            foreach (Control c in new Control[] { fullTitle, fullNew, fullTest, fullMap, fullTwo, fullMore, fullBack, fullLine, fullWelcome, fullSteps, fullFlow, fullForFlow }) pnlMain.Controls.Add(c);
            for (int k = 0; k < 2; k++)
            {
                fullRun[k] = new RunPane();
                pnlMain.Controls.Add(fullRun[k]);
                WireFullPane(k);
            }
            fullNotice = new PageNotice { Visible = false };
            foreach (var c in FullParts) c.Visible = false;
            picker.BringToFront();   // the list of macros stays over it all

            fullTitle.Click += delegate { OpenFullList(0, fullTitle); };
            fullNew.Click += delegate { OpenNewMenu(); };
            fullTest.Click += delegate { OpenSlotTestMenu(); };
            fullMap.Click += delegate { OpenSlotFlowOnMap(); };
            fullTwo.Click += delegate { AddSecondSlot(); };
            fullMore.Click += delegate { OpenSlotMenu(0, fullMore); };
            fullBack.Click += delegate { BackToFlow(); };
            fullNotice.Click += delegate { LetNoticeGo(); };
            _tips.SetToolTip(fullNew, "O macro de agora continua na Biblioteca");
            _tips.SetToolTip(fullTwo, "Um na tela do PC e outro no emulador, ao mesmo tempo");
            _tips.SetToolTip(fullMore, "Mais ações");
            _tips.SetToolTip(fullMap, "Abrir este fluxo na página Fluxos");
            _tips.SetToolTip(fullTest, "Ver o que ele reconhece antes de deixar sozinho");
            _tips.SetToolTip(fullBack, "Nada muda no fluxo");

            fullSteps.PhotoWay.Click += delegate { OpenPhotoMenu(); };
            fullSteps.Edit.Click += delegate { OpenEditor(); };
            fullSteps.Again.Click += delegate { RecordTileClicked(); };
            fullFlow.Look.Click += delegate { OpenRunningFlowDiagnostic(); };
            fullPickWindow = HeadButton(Icons.Window, "Trocar a janela", ButtonRole.Neutral);
            fullPickWindow.Click += delegate { StartPick(); };
            fullRecordHere = HeadButton(Icons.Record, "Gravar um macro", ButtonRole.Accent);
            fullRecordHere.Click += delegate { RecordTileClicked(); };
            fullChooseHere = HeadButton(Icons.Folder, "Escolher da Biblioteca", ButtonRole.Neutral);
            fullChooseHere.Click += delegate { OpenPicker(fullChooseHere, true); };

            fullRecordFlow = HeadButton(Icons.Record, "Gravar", ButtonRole.Accent);
            fullForFlow.Center.SetWays(fullRecordFlow);
            fullRecordFlow.CaptionFont = Fonts.Play;
            fullRecordFlow.Click += delegate
            {
                if (_recording) { StopRecording(); return; }
                if (_flowRecord != null && TakeSide(_flowRecord.Loan.Index)) RecordTileClicked();
            };
            fullForFlow.Where.SelectedIndexChanged += delegate
            {
                if (fullForFlow.Syncing || _flowRecord == null || !TakeSide(_flowRecord.Loan.Index)) return;
                segWhere.SelectedIndex = fullForFlow.Where.SelectedIndex;
                _fullLeft = "";
                RefreshFull();
            };

            fullWelcome.Record.Click += delegate { RecordTileClicked(); };
            fullWelcome.Auto.Click += delegate { MakeAutoClick(); };
            fullWelcome.Library.Click += delegate { OpenPicker(fullWelcome.Library, true); };
            fullWelcome.Import.Click += delegate { ImportHere(); };
            fullWelcome.Keys.Click += delegate { GoToPage("teclas"); };
            fullWelcome.Where.Click += delegate { segWhere.SelectedIndex = Desktop ? 0 : 1; };
            _tips.SetToolTip(fullWelcome.Where, "Muda onde a gravação acontece");
            _tips.SetToolTip(fullWelcome.Import, "Um arquivo .json (macro) ou .mtfluxo (fluxo)");

            // What was done goes by itself; a warning waits for a click.
            _fullNewsTimer = new Timer { Interval = 7000 };
            _fullNewsTimer.Tick += delegate { LetNoticeGo(); };
            Disposed += delegate
            {
                _fullNewsTimer.Dispose();
                foreach (var p in _fullPictures) p.Dispose();
                if (_fullStage != null) _fullStage.Dispose();
                if (_fullMenu != null) _fullMenu.Dispose();
                // (Not in the tree while another set of buttons is.)
                foreach (var b in new[] { fullPickWindow, fullRecordHere, fullChooseHere }) if (!b.IsDisposed) b.Dispose();
                if (!fullNotice.IsDisposed) fullNotice.Dispose();
            };
        }

        private static IconButton HeadButton(string icon, string caption, ButtonRole role)
        {
            return new IconButton { Icon = icon, Caption = caption, Role = role, CaptionFont = Fonts.Control, AccessibleName = caption };
        }

        private Control[] FullParts
        {
            get
            {
                return new Control[] { fullTitle, fullNew, fullTest, fullMap, fullTwo, fullMore, fullBack, fullLine, fullWelcome, fullSteps, fullFlow, fullForFlow, fullRun[0], fullRun[1] };
            }
        }

        // Each control of a panel does what the small window's own one does,
        // on this panel's side.
        private void WireFullPane(int k)
        {
            var p = fullRun[k];
            Action<Action> set = delegate(Action act)
            {
                if (p.Syncing) return;
                if (TakeSide(k)) act();
                // Refused or not: the panel shows what the macro has.
                _fullLook[k] = "";
                RefreshFull();
            };
            p.Play.Click += delegate { FullPlay(k); };
            p.Mode.SelectedIndexChanged += delegate { set(delegate { segWhere.SelectedIndex = p.Mode.SelectedIndex; }); };
            p.Speed.SelectedIndexChanged += delegate { set(delegate { segSpeed.SelectedIndex = p.Speed.SelectedIndex; }); };
            p.Until.SelectedIndexChanged += delegate { set(delegate { segLoop.SelectedIndex = p.Until.SelectedIndex; }); };
            p.Minutes.ValueChanged += delegate { set(delegate { stpLoop.Value = p.Minutes.Value; }); };
            p.Interval.ValueChanged += delegate { set(delegate { stpInterval.Value = p.Interval.Value; }); };
            p.Unit.SelectedIndexChanged += delegate { set(delegate { segUnit.SelectedIndex = p.Unit.SelectedIndex; }); };
            p.Side.SelectedIndexChanged += delegate { set(delegate { segButton.SelectedIndex = p.Side.SelectedIndex; }); };
            p.GuideSwitch.CheckedChanged += delegate { set(delegate { SetSelectedGuideBeforePlay(p.GuideSwitch.Checked); }); };
            p.GuideShows.SelectedIndexChanged += delegate { set(delegate { SetGuideShows(p.GuideShows.SelectedIndex); }); };
            p.KeysSwitch.CheckedChanged += delegate { set(delegate { SetSlotKeysOverlay(p.KeysSwitch.Checked); }); };
            p.Prepare.Click += delegate { if (TakeSide(k)) OpenSelectedPreparationGuide(); };
            p.Over.Click += delegate
            {
                if (!TakeSide(k)) return;
                if (CanPrepareMacro(_macro)) OpenSelectedPreparationGuide(); else EditSelectedVisualReference();
            };
            p.GameWay.Click += delegate { if (TakeSide(k)) StartPick(); };
            p.KeysWay.Click += delegate { GoToPage("teclas"); };
            p.OverlayWay.Click += delegate { ShowKeyboardSettings(); };
            p.FolderWay.Click += delegate { MacroLibrary.OpenFolder(); };
            p.Copy.Click += delegate { if (TakeSide(k)) SaveCopy(); };
            p.Export.Click += delegate { if (TakeSide(k)) ExportSelected(); };
            p.Unbind.Click += delegate { if (TakeSide(k)) UnbindSelected(); };
            p.Title.Click += delegate { OpenFullList(k, p.Title); };
            p.Acts.Click += delegate { OpenSlotMenu(k, p.Acts); };
            p.Shut.Click += delegate { if (TakeSide(k)) DropSecondSlot(); };
            p.Choose.Click += delegate { OpenFullList(k, p.Choose); };
            p.Record.Click += delegate { if (TakeSide(k)) RecordTileClicked(); };
            p.First.Click += delegate { LookForEmulatorAgain(k); };
            p.Second.Click += delegate { OpenFullList(k, _fullView == FullView.Two ? p.Title : fullTitle); };
            p.Turned += delegate { if (!_fullBusy) { _fullForce = true; RefreshFull(); } };
            _tips.SetToolTip(p.Mode, "Emulador: joga dentro de um emulador de celular, como o BlueStacks, e o seu mouse fica livre.\n" +
                                     "Tela do PC: usa o mouse e o teclado de verdade, na janela do jogo.\n" +
                                     "Autoclique: só repete um clique, sem gravar nada.");
            _tips.SetToolTip(p.Until, "Até eu parar: repete sem fim. Por um tempo: termina sozinho depois dos minutos escolhidos");
            _tips.SetToolTip(p.GuideSwitch, "Vale só para este macro. Rodar mostra a foto e os passos por cima do jogo; você confirma antes do primeiro passo");
            _tips.SetToolTip(p.GuideShows, "O que aparece por cima do jogo enquanto você ajusta a câmera");
            _tips.SetToolTip(p.Prepare, "Só preparar, sem rodar");
            _tips.SetToolTip(p.KeysSwitch, "Mostra na tela as teclas e os cliques que ele faz. Vale para todos");
            _tips.SetToolTip(p.Shut, "Volta a mostrar um só. Nada sai da Biblioteca");
            _tips.SetToolTip(p.FolderWay, "Abrir a pasta dos macros");
            _tips.SetToolTip(p.Unbind, "Avançado: ele passa a usar posições fixas da tela e pode clicar em qualquer janela");
            _tips.SetToolTip(p.Over, "Ver a foto e os passos por cima do jogo, sem rodar");
            _tips.SetToolTip(p.Acts, "Mais ações deste lado");
        }

        // ---------------------------------------------------------------------------
        // What the buttons do

        // The window's own controls work on the selected slot: this one first.
        private bool TakeSide(int k)
        {
            if (k != _sel && TwoSlots) SelectSlot(k);
            return _sel == k;
        }

        private void FullPlay(int k)
        {
            if (_recording) { if (k == _sel) StopRecording(); return; }
            // A Rodar waits for the emulator: pressed again, it is let go. A
            // Gravar that waits is let go by the same button.
            if (_recordProbe != 0 && _recordProbeSlot == k && _playProbe[k] == 0) { CancelProbes("Cancelado"); return; }
            TogglePlay(k);
        }

        // Another mode may leave the slot empty (no macro of that kind yet).
        // The panel stays where it was, so that the way back is there too:
        // the first page is for who has nothing here.
        private void ChangeMode(Action change)
        {
            bool had = !IsBlank(Sel) || _fromMode;
            string before = IsBlank(Sel) ? _fromModeName : MacroName(Sel);
            _fullHold++;
            try
            {
                change();
                _fromMode = had && !TwoSlots && IsBlank(Sel);
                _fromModeName = _fromMode ? before : "";
            }
            finally { _fullHold--; }
            RefreshFull();
        }

        private void SetGuideShows(int which)
        {
            _settings.GuideShows = which == 0 ? "photo" : which == 1 ? "steps" : "both";
            string error;
            if (!((IPageHost)this).SaveSettings(out error))
            {
                SetStatus("Não consegui salvar a escolha", _theme.Danger);
                lblInfo.Text = error.TrimEnd('.') + ". Ela vale até fechar o aplicativo.";
            }
        }

        private void OpenFullList(int k, Control by)
        {
            if (_recording) return;
            if (_slots[k].Running) { SayFull("Pare antes de trocar de macro."); return; }
            if (!TakeSide(k)) return;
            if (WideFull || _smallFirst) OpenPicker(by, true); else OpenPicker(btnSwap);
        }

        private ContextMenuStrip NewFullMenu()
        {
            picker.Close();
            if (_fullMenu != null) _fullMenu.Dispose();
            return _fullMenu = AppMenu.Create(_theme);
        }

        private void ShowFullMenu(ContextMenuStrip menu, Control by, bool fromRight)
        {
            AppMenu.Show(menu, by, new Point(fromRight ? by.Width - menu.PreferredSize.Width : 0, by.Height + Px(4)), _theme);
        }

        private void OpenNewMenu()
        {
            if (_recording) return;
            if (Sel.Running) { SayFull("Pare antes de gravar outro."); return; }
            var menu = NewFullMenu();
            AppMenu.Explained(menu, "Gravar um macro", Desktop ? "Você joga na tela do PC, ele guarda cliques e teclas." : "Você joga no BlueStacks, ele guarda os toques.", Icons.Record, RecordAnother).Name = "record";
            AppMenu.Explained(menu, "Criar um autoclique", "Repete um clique, sem gravar nada.", Icons.Cursor, MakeAutoClick).Name = "auto";
            AppMenu.Explained(menu, "Importar", "Um arquivo que alguém mandou.", Icons.Import, ImportHere).Name = "import";
            ShowFullMenu(menu, fullNew, false);
        }

        // Another macro, from the start. The one here stays until the new one
        // is saved: a take given up leaves everything as it was.
        private void RecordAnother()
        {
            if (_mode != Mode.Idle) return;
            if (IsBlank(Sel)) { BeginRecordFlow(); return; }
            if (RecordingBlocked()) return;
            if (!EnsureRecoveryCopy()) return;
            if (!EnsureSlotSaved(_sel)) return;
            _recordAsNew = _recordFresh = true;
            StartRecording();
            // Refused at once (nothing waits for the emulator): forgotten.
            if (!_recording && !Probing) _recordAsNew = _recordFresh = false;
        }

        // The macro here is what Modo comes back to, as when Modo itself goes
        // to Autoclique.
        private void MakeAutoClick()
        {
            if (_mode != Mode.Idle) return;
            string before = Sel.Path;
            bool recorded = !_macro.IsAutoClick;
            if (recorded) RememberSlotMacro(Sel);
            NewAutoClick();
            if (recorded && Sel.Macro.IsAutoClick) { Sel.Before = before; PersistSlots(); }
        }

        private void ImportHere()
        {
            if (_mode != Mode.Idle || DialogBlockedByRun()) return;
            string file = WithModal(delegate { return LibraryPage.AskImportFile(this); });
            if (file == null) return;
            string made, said;
            bool flow;
            if (!LibraryPage.TryImport(file, out made, out flow, out said)) { SayFull(said); return; }
            if (flow)
            {
                string why;
                if (LoadFlowIntoSelected(made, out why)) KeepChoiceIn(_sel);
                else if (why != null) said += " Ele está na página Fluxos: " + why;
            }
            else LoadIntoSelected(made);
            if (said.Length > 0) SayFull(said);
        }

        // "⋯": of the only macro (or flow), or of one of two sides. The small
        // window has the rest in the card already, and no "Novo macro".
        private void OpenSlotMenu(int k, Control by)
        {
            if (_recording) return;
            var s = _slots[k];
            bool two = TwoSlots, flow = s.HasFlow, auto = s.Macro.IsAutoClick;
            if (s.Running)
            {
                if (two) { SayFull("Pare este lado antes de mudar."); return; }
            }
            bool idle = !s.Running, sides = two && WideFull;
            var menu = NewFullMenu();
            Action<Action> on = delegate(Action act) { if (TakeSide(k)) act(); };
            if (!WideFull && !two)
            {
                if (!flow) AppMenu.Add(menu, IsBlank(s) ? "Gravar um macro" : "Gravar outro macro", Icons.Record, RecordAnother, idle).Name = "record";
                AppMenu.Add(menu, "Criar um autoclique", Icons.Cursor, MakeAutoClick, idle).Name = "auto";
                AppMenu.Add(menu, "Importar…", Icons.Import, ImportHere, idle).Name = "import";
                if (IsBlank(s)) { ShowFullMenu(menu, by, true); return; }
                AppMenu.Separator(menu);
            }
            if (sides) AppMenu.Add(menu, "Trocar de macro…", Icons.Swap, delegate { OpenFullList(k, fullRun[k].Title); }).Name = "swap";
            if (!flow) AppMenu.Add(menu, "Renomear", Icons.Pencil, delegate { RenameControlSlot(k); }, CanRenameControlSlot(k)).Name = "rename";
            if (sides && !flow && !auto)
            {
                AppMenu.Add(menu, "Editar passos", Icons.List, delegate { on(OpenEditor); }, s.Macro.Steps.Count > 0).Name = "edit";
                AppMenu.Add(menu, "Gravar de novo", Icons.Record, delegate { on(RecordTileClicked); }).Name = "again";
            }
            if (sides && flow) AppMenu.Add(menu, "Ver no mapa", Icons.Map, delegate { on(OpenSlotFlowOnMap); }).Name = "map";
            if (sides && auto) AppMenu.Add(menu, s.Macro.IsBound ? "Trocar a janela" : "Escolher a janela", Icons.Window, delegate { on(StartPick); }).Name = "window";
            if (WideFull && !two && flow) AppMenu.Add(menu, "Rodar outro junto", Icons.Plus, AddSecondSlot).Name = "two";
            bool saved = idle && !string.IsNullOrEmpty(s.Path) && s.Macro.HasContent;
            AppMenu.Add(menu, "Duplicar", Icons.Copy, delegate { on(SaveCopy); }, saved).Name = "copy";
            AppMenu.Add(menu, "Exportar…", Icons.Export, delegate { on(ExportSelected); }, saved).Name = "export";
            AppMenu.Separator(menu);
            AppMenu.Add(menu, "Tirar daqui", Icons.Trash, delegate { on(TakeOutOfSlot); }, idle, true).Name = "clear";
            ShowFullMenu(menu, by, true);
        }

        private void TakeOutOfSlot()
        {
            bool flow = Sel.HasFlow;
            ClearSelectedSlot();
            if (!IsBlank(Sel)) return;   // refused: said by who refused it
            SayFull("Saiu daqui. " + (flow ? "O fluxo continua em Fluxos" : "O macro continua na Biblioteca") + (TwoSlots ? ", e o outro lado segue igual." : "."));
        }

        private void OpenSlotTestMenu()
        {
            if (!Sel.HasFlow || Sel.Running || _recording) return;
            var menu = NewFullMenu();
            AppMenu.Explained(menu, "Eu jogo, ele observa", "Mostra o que reconheceria. Nada é clicado.", Icons.Eye, delegate { TestSlotFlow(false); }).Name = "watch";
            AppMenu.Explained(menu, "Ele joga e pergunta", "Joga de verdade. Na primeira vez de cada reação, pergunta por cima do jogo.", Icons.Play, delegate { TestSlotFlow(true); }).Name = "play";
            ShowFullMenu(menu, WideFull ? (Control)fullTest : btnRecord, WideFull);
        }

        private void TestSlotFlow(bool mainPlays)
        {
            if (!Sel.HasFlow) return;
            string why;
            if (!((IPageHost)this).Rehearse(Sel.FlowPath, out why, mainPlays) && why != null) SayFull("O teste não começou: " + why);
        }

        // The game's picture behind the steps.
        private void OpenPhotoMenu()
        {
            if (_mode != Mode.Idle || Sel.HasFlow || !SupportsVisualReference(_macro)) return;
            var menu = NewFullMenu();
            bool frames = MacroFrameRecording.Open(_macro) != null;
            if (frames) AppMenu.Add(menu, "Escolher nas fotos da gravação", Icons.Film, delegate { ChangeGamePicture(PictureFromRecording); }).Name = "frames";
            else AppMenu.Explained(menu, "Escolher nas fotos da gravação", RecordingPhotoHint(), Icons.Film, null, false).Name = "frames";
            AppMenu.Explained(menu, "Tirar uma foto do jogo agora", "Com o jogo aberto, do tamanho da gravação.", Icons.Photo, delegate { ChangeGamePicture(PictureFromGame); }).Name = "take";
            if (_macro.VisualReference != null)
            {
                AppMenu.Separator(menu);
                AppMenu.Add(menu, "Tirar a foto daqui", Icons.Trash, delegate { ChangeGamePicture(NoPicture); }, true, true).Name = "clear";
            }
            ShowFullMenu(menu, fullSteps.PhotoWay, true);
        }

        private string RecordingPhotoHint()
        {
            if (_frameSaves.Exists(job => SamePath(job.Path, _macroPath) && job.Source != null && !job.Source.SourceChanged(_macro)))
                return "Salvando as fotos. Abra de novo em instantes.";
            return string.IsNullOrEmpty(_macro.FrameRecordingId)
                ? "Não há fotos da gravação disponíveis."
                : "Não foi possível abrir as fotos desta gravação.";
        }

        // "Procurar de novo": the warning stays until the emulator answers.
        private void LookForEmulatorAgain(int k)
        {
            if (UsesMouse(_slots[k].Macro) || EmulatorBusy || _recording || Probing) return;
            if (_adb == null) _lastAdbSearch = DateTime.MinValue;
            _emuAsked = true;
            CheckEmulatorAsync();
            if (!_emuChecking) _emuAsked = false;
            RefreshFull();
        }

        private volatile bool _emuAsked;     // "Procurar de novo" was pressed, and nothing came yet

        // The emulator answered: what was refused for lack of it is over.
        private void EmulatorAnswered(bool there)
        {
            bool asked = _emuAsked;
            _emuAsked = false;
            if (!WideFull && !asked) return;
            if (there)
                for (int i = 0; i < 2; i++)
                {
                    var s = _slots[i];
                    if (s.Running || s.Macro.IsDesktop || s.Macro.IsAutoClick || !EmulatorTrouble(s.RefusedWhy)) continue;
                    bool stillAboutEmulator = EmulatorTrouble(s.Status);
                    s.RefusedWhy = s.RefusedDetail = s.RefusedCulprit = "";
                    if (stillAboutEmulator)
                    {
                        s.Status = "Pronto";
                        if (i == _sel) { SetStatus("Pronto", _theme.Text); lblInfo.Text = ""; }
                    }
                }
            else if (asked) SayFull("Ainda não encontrei o BlueStacks aberto.");
            RefreshSlots();
        }

        internal static bool EmulatorTrouble(string headline)
        {
            switch (headline ?? "")
            {
                case "BlueStacks fechado":
                case "BlueStacks minimizado":
                case "BlueStacks não encontrado":
                case "Emulador não responde": return true;
            }
            return Adb.IsDeviceProblem(headline);
        }

        // ---------------------------------------------------------------------------
        // What it says over the cards

        private void SayFull(string text)
        {
            _fullSaid = text ?? "";
            if (WideFull || _smallFirst) { RefreshFull(); return; }
            _fullSaid = "";
            if (!string.IsNullOrEmpty(text)) SaySmall(text);
        }

        private string NewsKey { get { return lblStatus.Text + "|" + lblInfo.Text; } }

        private void LetNoticeGo()
        {
            _fullNewsTimer.Stop();
            _fullSaid = "";
            _fullSeen = NewsKey;
            RefreshFull();
        }

        // What the window said last that is neither how a slot stands (the
        // panel says that) nor plain on the screen already.
        private static readonly HashSet<string> PlainHeads = new HashSet<string>
        {
            "", "Pronto", "Pronto para rodar", "Nada para rodar ainda", "Tela do PC", "Emulador", "Autoclique", "Escolha o segundo macro", "Novo macro", "Nada aqui agora", "Macro novo para o fluxo",
            "Vai preparar antes de rodar", "Vai rodar sem preparar", "Foto salva", "Rodando", "Parando tudo"
        };

        private string FullNews(FullView view, out bool warns)
        {
            warns = false;
            if (_recording) return "";
            string head = lblStatus.Text ?? "", info = lblInfo.Text ?? "";
            bool panel = view == FullView.One || view == FullView.Two;
            // SetStatus also writes Sel.Status for saves, imports and other
            // actions. Only the running, refusal and result rows repeat it.
            bool covered = PlainHeads.Contains(head) || NewsKey == _fullSeen ||
                (panel && (head == Sel.RefusedWhy || (Sel.Running && head == Sel.Status) ||
                (Sel.Ended && head == Sel.EndedStatus && info == Sel.EndedInfo) ||
                (EmulatorTrouble(head) && _adb == null && !UsesMouse(_macro) && !IsBlank(Sel))));
            if (_fullSaid.Length > 0 && (covered || !_statusWarns)) return _fullSaid;
            if (covered) return "";
            warns = _statusWarns;
            if (info.Length > 0 && (head == "Tudo parado" || info.StartsWith(head, StringComparison.Ordinal))) return info;
            char end = head[head.Length - 1];
            return head + (end == '.' || end == '!' || end == '?' || end == '…' ? "" : ".") + (info.Length > 0 ? " " + info : "");
        }

        private void FillNotice(FullView view)
        {
            bool warns;
            string text = FullNews(view, out warns);
            Control home = view == FullView.Welcome ? fullWelcome : view == FullView.ForFlow ? fullForFlow : view == FullView.Two ? fullRun[_sel]
                         : Sel.HasFlow ? (Control)fullFlow : fullSteps;
            if (text.Length == 0) { HideNotice(); return; }
            if (fullNotice.Parent != home) { home.Controls.Add(fullNotice); fullNotice.ApplyTheme(_theme); }
            bool another = fullNotice.Text != text;
            fullNotice.Good = !warns && !_fullSaid.StartsWith("Pare") && !_fullSaid.StartsWith("Não") && !_fullSaid.StartsWith("Ainda");
            fullNotice.Text = text;
            var size = fullNotice.SizeFor(Math.Min(Px(620), home.Width - Px(24)));
            fullNotice.Bounds = new Rectangle((home.Width - size.Width) / 2, Math.Max(Px(8), home.Height - Px(16) - size.Height), size.Width, size.Height);
            fullNotice.Visible = true;
            fullNotice.BringToFront();
            fullWelcome.Foot = home == fullWelcome ? home.Height - fullNotice.Top + Px(4) : 0;
            if (!another && !warns) return;
            _fullNewsTimer.Stop();
            if (!warns) _fullNewsTimer.Start();
        }

        private void HideNotice()
        {
            _fullNewsTimer.Stop();
            fullNotice.Visible = false;
            fullNotice.Text = "";
            fullWelcome.Foot = 0;
        }

        // ---------------------------------------------------------------------------
        // Drawing it

        // Called whenever anything it shows may have changed: nothing is drawn
        // again unless it did.
        private void RefreshFull()
        {
            if (fullTitle == null || OnPage || _compact || _fullHold > 0 || _fullBusy || _disposedOrClosing || (WideFull && _fullArea.IsEmpty)) return;
            _fullBusy = true;
            try { if (WideFull) DrawFull(); else DrawSmall(); }
            finally { _fullBusy = false; }
        }

        private void ForgetMode()
        {
            if (_fromMode && (!IsBlank(Sel) || TwoSlots)) { _fromMode = false; _fromModeName = ""; }
        }

        private void DrawFull()
        {
            ForgetMode();
            var view = CurrentFullView;
            bool another = !_fullShown || view != _fullView, moved = another || _fullForce;
            _fullForce = false;
            var focused = another ? KeyboardFocus.Remembered(this) : null;
            bool focusGoes = focused != null && _fullShown && pnlMain.Contains(focused);
            _fullView = view;
            for (int k = 0; k < 2; k++) ReadSlotDoc(k);
            moved |= FillFullHead(view, another);
            if (view == FullView.Welcome) FillWelcome();
            else if (view == FullView.ForFlow) moved |= FillForFlow(another);
            else
            {
                bool two = view == FullView.Two;
                for (int k = 0; k < (two ? 2 : 1); k++) moved |= FillPane(k, two, another);
                if (!two) moved |= FillFullLeft(another);
            }
            if (another) ShowFullParts(view);
            if (moved) ArrangeFull();
            FillNotice(view);
            _fullShown = true;
            if (another && focusGoes && !focused.CanSelect) FocusFull(view);
        }

        // What had the keyboard is gone with the view: it goes to what this
        // one is for.
        private void FocusFull(FullView view)
        {
            Control to = view == FullView.Welcome ? fullWelcome.Record : view == FullView.ForFlow ? fullRecordFlow
                       : fullRun[view == FullView.Two ? _sel : 0].Shown.Blank ? (Control)fullRun[_sel].Choose : fullRun[view == FullView.Two ? _sel : 0].Play;
            if (to.CanSelect) to.Select();
        }

        private void ShowFullParts(FullView view)
        {
            bool head = view != FullView.Welcome, two = view == FullView.Two, one = view == FullView.One;
            Put(fullTitle, head);
            Put(fullLine, head);
            if (!head) foreach (var b in new[] { fullNew, fullTest, fullMap, fullTwo, fullMore, fullBack }) Put(b, false);
            Put(fullWelcome, view == FullView.Welcome);
            Put(fullForFlow, view == FullView.ForFlow);
            Put(fullRun[0], one || two);
            Put(fullRun[1], two);
            if (!one) { Put(fullSteps, false); Put(fullFlow, false); }
        }

        // What a slot holds, to tell whether it has to be read again.
        private static string DocOf(Slot s)
        {
            var m = s.Macro;
            int n = m.Steps == null ? 0 : m.Steps.Count;
            return string.Join("|", new object[] { RuntimeHelpers.GetHashCode(m), m.Steps == null ? 0 : RuntimeHelpers.GetHashCode(m.Steps), n, m.Speed, n == 0 ? 0 : m.CycleMs(m.Speed),
                m.IntervalMs, m.Button, m.AppName, m.Target, m.CoordinateMode, m.Resolution, m.WindowWidth, m.WindowHeight,
                m.VisualReference == null ? 0 : RuntimeHelpers.GetHashCode(m.VisualReference), s.Path, s.HasFlow ? RuntimeHelpers.GetHashCode(s.Flow) : 0, s.Dirty });
        }

        private void ReadSlotDoc(int k)
        {
            var s = _slots[k];
            string doc = DocOf(s);
            if (doc == _fullDocs[k]) return;
            _fullDocs[k] = doc;
            _fullScenes[k] = new StepScene(s.Macro);
            _fullFacts[k] = FactsOf(s);
            _fullFiles[k] = FileWords(s);
        }

        // "Tela do PC · Roblox".
        private static string WhereRuns(Slot s)
        {
            var m = s.Macro;
            if (m.IsAutoClick) return "Autoclique · " + (m.IsBound ? m.AppName : "qualquer janela");
            string where = m.IsBound ? m.AppName : m.IsDesktop ? "" : "BlueStacks";
            return m.TargetLabel + (where.Length > 0 ? " · " + where : "");
        }

        // "Tela do PC · Roblox · 14 passos, 13 s".
        private static string FactsOf(Slot s)
        {
            var m = s.Macro;
            string at = WhereRuns(s);
            if (s.HasFlow)
            {
                int stages = new FlowPlaces(s.Flow, m.Name).Stages, n = s.Flow.AllReactions().Count;
                return "Fluxo · " + at + " · " + (stages == 1 ? "1 etapa" : stages + " etapas") + ", " + (n == 1 ? "1 reação" : n + " reações");
            }
            if (m.IsAutoClick) return (m.IsBound ? m.AppName : "Qualquer janela") + " · um clique a cada " + m.IntervalShort;
            return at + " · " + StepScene.Facts(m);
        }

        private static string FileWords(Slot s)
        {
            string path = s.HasFlow ? s.FlowPath : s.Path;
            if (string.IsNullOrEmpty(path)) return "Ainda não foi salvo.";
            string said = "";
            try
            {
                if (File.Exists(path))
                {
                    var at = File.GetLastWriteTime(path);
                    said = "Salvo " + (at.Date == DateTime.Today ? "hoje, " + at.ToString("HH:mm") : at.Date == DateTime.Today.AddDays(-1) ? "ontem, " + at.ToString("HH:mm") : "em " + at.ToString("dd/MM/yyyy")) + ".";
                }
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)) throw; }
            var m = s.Macro;
            if (s.HasFlow || m.IsAutoClick) return said;
            if (m.IsDesktop && (m.CoordinateMode == "client" || m.CoordinateMode == "window") && m.WindowWidth > 0) said += " Janela de " + m.WindowWidth + " × " + m.WindowHeight + ".";
            else if (!string.IsNullOrEmpty(m.Resolution)) said += " Tela de " + m.Resolution.Replace("x", " × ") + ".";
            return said.Trim();
        }

        private string KeyOf(int k)
        {
            int id = SlotPlayKeyId(k);
            var key = SlotPlayKey(k);
            return key != null && key.IsBound && _hotkeys != null && _hotkeys.IsOn(id) ? key.Display() : "";
        }

        private string StopKey
        {
            get
            {
                var key = _settings.RecordKey;
                return key != null && key.IsBound && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord) ? key.Display() : "";
            }
        }

        // ---- the line on top ----

        private bool FillFullHead(FullView view, bool another)
        {
            if (view == FullView.Welcome) return false;
            var s = Sel;
            string name, line;
            bool quiet = view != FullView.One, flow = view == FullView.One && s.HasFlow, busy = _recording || s.Running;
            if (view == FullView.Two)
            {
                name = "Dois ao mesmo tempo";
                line = "Um na tela do PC, outro no emulador. Cada um tem a sua tecla" + (StopKey.Length > 0 ? ", e " + StopKey + " interrompe os dois." : ".");
            }
            else if (view == FullView.ForFlow)
            {
                var t = _flowRecord.Target;
                name = "Macro novo para " + (string.IsNullOrEmpty(t.FlowName) ? "o fluxo" : t.FlowName);
                line = ForFlowWords(_flowRecord);
            }
            else if (IsBlank(s))
            {
                name = _recording ? "Macro novo" : "Nenhum macro aqui";
                line = (Desktop ? "Tela do PC" : "Emulador") + (_recording ? "" : " · escolha um macro ou grave um novo");
            }
            else
            {
                name = _recording && _recordAsNew && !_pickingApp ? "Macro novo" : MacroName(s);
                line = _recording && _recordAsNew && !_pickingApp ? MacroName(s) + " continua na Biblioteca." : _fullFacts[0] + (s.HasFlow || s.Macro.IsAutoClick ? "" : " por volta");
            }
            bool make = view == FullView.One && !flow, test = flow && !busy, back = view == FullView.ForFlow && !_recording && !_flowRecord.Finishing;
            string drawn = string.Join("|", new object[] { view, name, line, quiet, _recording, make, test, back, flow });
            if (drawn == _fullHeadOf && !another) return false;
            _fullHeadOf = drawn;
            fullTitle.What = flow ? "fluxo" : "macro";
            fullTitle.FlowName = name;
            fullTitle.Quiet = quiet || _recording;
            fullLine.Set(TitleLine.Tone.Plain, "", line, "", "");
            Put(fullNew, make);
            Put(fullTwo, make);
            fullNew.Enabled = fullTwo.Enabled = fullMore.Enabled = !_recording;
            Put(fullTest, test);
            Put(fullMap, test);
            Put(fullMore, view == FullView.One && !IsBlank(s));
            Put(fullBack, back);
            return true;
        }

        private void ArrangeFullHead(int w)
        {
            int pad = Px(FullPad), y = Px(14), h = Px(32), gap = Px(8), x = w - pad;
            foreach (var b in new[] { fullBack, fullMore, fullTwo, fullMap, fullTest })
            {
                if (!_fullOn.Contains(b)) continue;
                int bw = string.IsNullOrEmpty(b.Caption) ? Px(34) : b.NaturalWidth;
                b.Bounds = new Rectangle(x - bw, y, bw, h);
                x -= bw + gap;
            }
            // The name has what is left; "Novo macro" keeps only its sign
            // before the name is cut.
            fullNew.Caption = "Novo macro";
            bool make = _fullOn.Contains(fullNew);
            int room = x - pad + Px(4), nw = make ? fullNew.NaturalWidth : 0;
            if (make && fullTitle.NaturalWidth + Px(4) + nw > room) { fullNew.Caption = ""; nw = Px(30); }
            // (The name starts Px(4) inside its button.)
            int tw = Math.Max(Px(60), Math.Min(fullTitle.NaturalWidth, room - (nw > 0 ? nw + Px(4) : 0)));
            fullTitle.Bounds = new Rectangle(pad - Px(4), y, tw, fullTitle.NameHeight);
            if (make) fullNew.Bounds = new Rectangle(fullTitle.Right + Px(4), y, nw, fullTitle.NameHeight);
            fullLine.Bounds = new Rectangle(pad, y + h, w - pad * 2, Px(17));
            _tips.SetToolTip(fullTitle, !fullTitle.NameFits ? fullTitle.FlowName : fullTitle.Quiet ? "" : fullTitle.What == "fluxo" ? "Trocar por outro fluxo ou macro" : "Trocar de macro");
            _tips.SetToolTip(fullLine, fullLine.Cut ? fullLine.Words : "");
        }

        // ---- the pages ----

        private void FillWelcome()
        {
            var record = _settings.RecordKey;
            var play = _settings.PlayKey;
            string stop = StopKey, start = KeyOf(0);
            bool both = stop.Length > 0 && start.Length > 0 && record.Key == (int)Keys.Scroll && play.Key == (int)Keys.Pause && record.Modifiers == 0 && play.Modifiers == 0;
            fullWelcome.SetKeys(stop, start, both, Desktop);
            bool free = !Probing;
            fullWelcome.Record.Enabled = fullWelcome.Auto.Enabled = fullWelcome.Library.Enabled = fullWelcome.Import.Enabled = fullWelcome.Where.Enabled = free;
        }

        private bool FillPane(int k, bool half, bool another)
        {
            var look = LookOf(k, half);
            var p = fullRun[k];
            string drawn = look.Signature;
            bool chosen = half && k == _sel;
            p.Chosen = chosen;
            if (drawn == _fullLook[k] && !another) return false;
            // Another macro, or one that started: the first page.
            if (p.Shown.Name != look.Name || p.Shown.Locked != look.Locked) p.Reset();
            _fullLook[k] = drawn;
            p.Show(look);
            _tips.SetToolTip(p.Speed, look.Risky ? SpeedTip(_slots[k]) : "Encurta as pausas entre as ações. Uma tecla segurada fica no tempo gravado");
            _tips.SetToolTip(p.Light, half || look.Auto || look.Mode == 1 ? "" : _emuChipTip ?? "");
            _tips.SetToolTip(p.Title, p.Title.NameFits ? "Trocar de macro" : p.Title.FlowName);
            return true;
        }

        // The left card: the steps, where the flow is, or something in the middle.
        private bool FillFullLeft(bool another)
        {
            var s = Sel;
            var m = s.Macro;
            bool flow = s.HasFlow && !_recording;
            bool turned = _fullOn.Contains(fullFlow) != flow || _fullOn.Contains(fullSteps) == flow;
            if (turned) { Put(fullFlow, flow); Put(fullSteps, !flow); another = true; }
            if (flow)
            {
                fullFlow.Show(s.Flow, string.IsNullOrEmpty(m.Name) ? MacroName(s) : m.Name, StepScene.Facts(m) + " por volta", MomentOf(s));
                _fullLeft = "flow";
                return another;
            }
            string drawn;
            if (_recording || m.IsAutoClick || IsBlank(s))
            {
                string sign, head, body, foot = "";
                int ways = 0;
                bool live = false;
                if (_recording && _pickingApp)
                {
                    sign = Icons.Window;
                    head = "Clique na janela do jogo";
                    body = "Esse clique só escolhe onde o autoclique vai rodar." + (StopKey.Length > 0 ? " Ou aperte " + StopKey + " com ela na frente." : "");
                }
                else if (_recording)
                {
                    string main, sub, line;
                    bool warn;
                    RecordingTexts(out main, out sub, out line, out warn);
                    sign = Icons.Record;
                    live = true;
                    head = main == "Gravando" ? "Gravando · " + RecordClock(_recorder.ElapsedMs) : main;
                    body = line;
                    foot = _macro.HasContent && !_recordAsNew ? "Vai ficar no lugar de " + MacroName(s) + ". A versão de agora vai para a Lixeira." : "";
                }
                else if (m.IsAutoClick)
                {
                    sign = Icons.Cursor;
                    head = "Clica onde o mouse estiver";
                    body = "Um clique " + (m.RightButton ? "direito" : "esquerdo") + " a cada " + m.IntervalShort + (m.IsBound ? ", só com o " + m.AppName + " na frente" : ", na janela que estiver na frente") + ". O ponteiro não sai do lugar.";
                    ways = 1;
                    fullPickWindow.Caption = fullPickWindow.AccessibleName = m.IsBound ? "Trocar a janela" : "Escolher a janela";
                    fullPickWindow.Enabled = !s.Running && !Probing;
                }
                else
                {
                    sign = Desktop ? Icons.Monitor : Icons.Hand;
                    head = Desktop ? "Nenhum macro da tela do PC aqui" : "Nenhum macro do emulador aqui";
                    body = (_fromModeName.Length > 0 ? "“" + _fromModeName + "” continua na Biblioteca. " : "") + "Grave um agora ou escolha um que você já tem.";
                    ways = 2;
                    fullRecordHere.Enabled = fullChooseHere.Enabled = !Probing;
                }
                drawn = string.Join("|", new object[] { "middle", sign, live, head, body, foot, ways, fullPickWindow.Caption, fullPickWindow.Enabled, fullRecordHere.Enabled });
                if (drawn == _fullLeft && !another) return false;
                _fullLeft = drawn;
                if (_fullWays != ways)
                {
                    _fullWays = ways;
                    fullSteps.Center.SetWays(ways == 1 ? new[] { fullPickWindow } : ways == 2 ? new[] { fullRecordHere, fullChooseHere } : new IconButton[0]);
                }
                fullSteps.Center.Set(sign, live, null, "", head, body, foot);
                fullSteps.ShowCenter(_recording ? _pickingApp ? "Janela do jogo" : "Gravação" : null);
                return true;
            }
            bool photo = SupportsVisualReference(m), locked = s.Running || Probing;
            var picture = _fullPictures[0].Of(m);
            string missing = m.IsBound ? "Janela do " + m.AppName + ", sem foto" : m.IsDesktop ? "Tela do PC, sem foto" : "Janela do BlueStacks, sem foto";
            string file = s.Path + "|" + RuntimeHelpers.GetHashCode(m);
            drawn = string.Join("|", new object[] { "steps", _fullDocs[0], locked, photo, missing, picture == null ? 0 : RuntimeHelpers.GetHashCode(picture) });
            if (drawn == _fullLeft && !another) return false;
            _fullLeft = drawn;
            fullSteps.ShowSteps(m, file == _fullLeftFile, picture, photo, missing, locked);
            _fullLeftFile = file;
            return true;
        }

        // Where a run is, from what the player says it is looking at.
        private FlowNow.Moment MomentOf(Slot s)
        {
            var snap = s.Running ? s.Player.FlowDiagnostic : null;
            if (snap == null || !snap.Active) return null;
            var now = new FlowNow.Moment { NodeId = snap.NodeId ?? "", Phase = snap.Phase ?? "", ReactionId = snap.ReactionId ?? "", Recovering = s.Track != null && s.Track.InRecovery };
            foreach (var row in snap.Reactions) if (row.State != "out-of-scope" && row.State != "excluded") now.Watched.Add(row.Id);
            if (s.Track != null) foreach (var kv in s.Track.Counts) now.Counts[kv.Key] = kv.Value;
            return now;
        }

        // ---- recording for a flow ----

        // Where in the flow the new macro goes.
        private static string ForFlowPart(FlowRecordTarget t)
        {
            string from = string.IsNullOrEmpty(t.What) ? "a reação" : t.What;
            if (t.Part == "main") return "Vai ser o macro da etapa 1, o que roda primeiro.";
            if (t.Part == "act") return "Vai rodar quando aparecer " + from + ".";
            if (t.Part == "switch") return "Vai rodar na etapa que começa depois de " + from + ".";
            string number = "";
            try { var f = Flow.Load(t.FlowPath); if (f != null) number = new FlowPlaces(f, "").NumberOf(t.NodeId); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is ArgumentException)) throw; }
            return "Vai rodar na etapa" + (number.Length > 0 ? " " + number : "") + ", depois de " + from + ".";
        }

        private static string ForFlowWords(FlowRecord rec)
        {
            string held = !string.IsNullOrEmpty(rec.Loan.FlowBefore) ? rec.Loan.FlowBefore : rec.Loan.Path;
            return ForFlowPart(rec.Target) + (string.IsNullOrEmpty(held) ? "" : " " + Path.GetFileNameWithoutExtension(held) + " volta para cá, igual, quando você terminar.");
        }

        private bool FillForFlow(bool another)
        {
            var rec = _flowRecord;
            var t = rec.Target;
            bool choose = t.KindFromSlot && !_recording && !rec.Finishing;
            string head, body, foot = "", under = "", sign = Icons.Record;
            Bitmap picture = null;
            if (_recording)
            {
                string main, sub, line;
                bool warn;
                RecordingTexts(out main, out sub, out line, out warn);
                head = main == "Gravando" ? "Gravando · " + RecordClock(_recorder.ElapsedMs) : main;
                body = line;
            }
            else
            {
                picture = StagePicture(t);
                under = picture == null ? "" : t.Part == "act" ? "O jogo fica assim quando ele precisa responder" : "O jogo fica assim quando a etapa começa";
                head = picture == null ? "Deixe o jogo pronto e grave" : "Deixe o jogo nesta tela e grave";
                body = (t.Desktop ? "Clique em Gravar e depois no jogo: esse primeiro clique só escolhe a janela." : "Jogue no BlueStacks como sempre.") + " Ao parar, o fluxo abre de novo com o macro no lugar.";
                foot = "Voltar sem gravar não muda nada no fluxo.";
            }
            string key = StopKey;
            string drawn = string.Join("|", new object[] { "record", _recording, head, body, foot, under, picture == null ? 0 : RuntimeHelpers.GetHashCode(picture), choose, t.Desktop, key, Probing });
            if (drawn == _fullLeft && !another) return false;
            _fullLeft = drawn;
            fullRecordFlow.Caption = fullRecordFlow.AccessibleName = _recording ? "Parar gravação" : "Gravar";
            fullRecordFlow.Icon = _recording ? Icons.Stop : Icons.Record;
            fullRecordFlow.Role = _recording ? ButtonRole.Danger : ButtonRole.Accent;
            fullRecordFlow.Hint = key.Length > 0 ? "tecla " + key : "";
            fullRecordFlow.HintBox = true;
            fullRecordFlow.Enabled = !Probing && !rec.Finishing;
            fullForFlow.Choose(choose, t.Desktop ? 1 : 0);
            fullForFlow.Center.Set(sign, _recording, picture, under, head, body, foot);
            return true;
        }

        // The whole screen of the round the reaction was cut from, when it is
        // still kept: how the game stands when the new macro begins.
        private Bitmap StagePicture(FlowRecordTarget t)
        {
            string of = t.FlowPath + "|" + t.Part + "|" + t.NodeId + "|" + t.ReactionId;
            if (of == _fullStageOf) return _fullStage;
            _fullStageOf = of;
            if (_fullStage != null) { _fullStage.Dispose(); _fullStage = null; }
            if (t.Part == "main") return null;
            try
            {
                var f = Flow.Load(t.FlowPath);
                var r = f == null ? null : t.Part == "node" ? f.ReactionInto(t.NodeId) : f.FindReaction(t.ReactionId);
                if (r == null || string.IsNullOrEmpty(r.SourceRecording) || r.SourceMs < 0) return null;
                var kept = RoundRecordings.Open(r.SourceRecording);
                if (kept == null || kept.Shots.Count == 0) return null;
                _fullStage = kept.LoadThumb(kept.ShotAt(r.SourceMs));
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is ArgumentException || ex is OutOfMemoryException)) throw; }
            return _fullStage;
        }

        // ---- how it runs ----

        private RunLook LookOf(int k, bool half)
        {
            var s = _slots[k];
            var m = s.Macro;
            bool mine = k == _sel, flow = s.HasFlow, auto = m.IsAutoClick, blank = IsBlank(s), recording = _recording && mine, picking = recording && _pickingApp;
            bool mouse = auto || (half ? m.IsDesktop : Desktop);
            bool waits = _playProbe[k] != 0 || (_recordProbe != 0 && _recordProbeSlot == k);
            string key = KeyOf(k);
            var look = new RunLook { Half = half, Flow = flow, Auto = auto };
            if (half && blank && !recording && !waits)
            {
                var other = _slots[1 - k];
                look.Blank = true;
                look.CanClose = k == 1;
                look.Name = "Lado livre";
                look.About = (m.IsDesktop ? "Tela do PC" : "Emulador") + (key.Length > 0 ? " · tecla " + key : "");
                look.BlankHead = "O que roda deste lado?";
                look.BlankWords = IsBlank(other) ? (m.IsDesktop ? "Aqui entra um macro da tela do PC." : "Aqui entra um macro do emulador de celular, como o BlueStacks.")
                                : UsesMouse(other.Macro) ? "Aqui entra algo do emulador de celular, como o BlueStacks: dois não podem usar o mouse ao mesmo tempo."
                                : "Aqui entra um macro da tela do PC. O emulador já está do outro lado.";
                return look;
            }
            look.Name = blank || (recording && _recordAsNew && !picking) ? "Macro novo" : MacroName(s);
            look.About = blank ? (m.IsDesktop ? "Tela do PC" : "Emulador") : _fullFacts[k];
            look.Locked = s.Running || _recording || waits || (IsFlowSession(s) && Probing);
            look.Modes = !half && !flow;
            look.Bare = !half && blank;
            look.Mode = half ? ModeIndexFor(m, m.IsDesktop) : CurrentModeIndex;
            look.Speed = 1;
            for (int i = 0; i < Settings.Speeds.Length; i++) if (Math.Abs(Settings.Speeds[i] - m.Speed) < 0.01) look.Speed = i;
            look.Timed = m.LoopMode == "time";
            look.Minutes = Math.Max(1, m.MaxMinutes);
            look.Seconds = ReferenceEquals(_unitFor, m) ? _inSeconds : m.IntervalMs >= 1000 && m.IntervalMs % 1000 == 0;
            look.Interval = look.Seconds ? m.IntervalMs / 1000 : m.IntervalMs;
            look.Right = m.RightButton;
            look.Risky = SpeedTip(s) != null;
            look.Picture = _fullPictures[k].Of(m);
            look.Scene = half ? _fullScenes[k] : null;
            look.Missing = m.IsBound ? "Janela do " + m.AppName + ", sem foto" : m.IsDesktop || auto ? "Tela do PC, sem foto" : "Janela do BlueStacks, sem foto";
            look.HasPhoto = look.Picture != null;
            look.Guides = !flow && !blank && CanPrepareMacro(m);
            look.GuideOn = m.ShowGuideBeforePlay;
            look.GuideShows = _settings.GuideShows == "photo" ? 0 : _settings.GuideShows == "steps" ? 1 : 2;
            look.Keys = flow || !auto;
            look.KeysOn = flow ? _settings.KeysOverlayPlay : _settings.KeysOverlayMacro;
            look.Game = GameWords(s, out look.GameWay);
            look.Hotkeys = (key.Length > 0 ? key + ": rodar e parar." : "Nenhuma tecla para rodar.") + (StopKey.Length > 0 ? " " + StopKey + ": interromper tudo." : "");
            look.File = _fullFiles[k];
            bool saved = !string.IsNullOrEmpty(s.Path) && m.HasContent;
            look.CanCopy = m.HasContent && !look.Locked;
            look.CanExport = saved && !look.Locked;
            look.CanUnbind = saved && !flow && m.IsBound && !auto && (m.CoordinateMode == "client" || m.CoordinateMode == "window");
            look.CanLook = !flow && !blank && (SupportsVisualReference(m) || m.VisualReference != null);
            look.Light = _theme.Muted;
            look.Key = key;
            look.CanPress = m.HasContent && (mouse || _adb != null) && !_recording;

            string does = DoesWords(auto, mouse, half ? "" : key);
            string pages = "As outras páginas abrem quando ele parar." + (key.Length > 0 ? " Assim a tecla " + key + " vale sempre." : "");
            if (recording) RecordingLook(look, picking);
            else if (s.Running)
            {
                bool still = s.State == PlayerState.Paused || s.State == PlayerState.Countdown;
                look.Stops = true;
                look.CanPress = true;
                look.Press = "Parar";
                look.PressIcon = Icons.Stop;
                look.Light = still ? _theme.Warning : _theme.Success;
                look.Pulse = !still;
                look.State = s.Status;
                if (still) look.Ink = _theme.WarningInk;
                string time = StepScene.Lap((long)s.Elapsed.TotalMilliseconds);
                look.NoteShort = s.State == PlayerState.Countdown ? "" : time;
                look.Note = s.State == PlayerState.Countdown || flow ? look.NoteShort : Laps(s) + " · " + time;
                look.Say = RunSays(s, mine, does);
                if (!half) look.Foot = pages;
            }
            else if (waits)
            {
                look.State = "Procurando o BlueStacks";
                look.Pulse = true;
                look.Light = _theme.Warning;
                look.Say = "Esperando o BlueStacks responder.";
                look.Press = "Cancelar";
                look.PressIcon = Icons.Close;
                look.Quiet = look.CanPress = true;
            }
            else if (s.RefusedWhy.Length > 0) Trouble(look, s.RefusedWhy, s.RefusedDetail, !mouse && EmulatorTrouble(s.RefusedWhy));
            else if (s.EndedBadly && s.EndedStatus.Length > 0) Trouble(look, s.EndedStatus, s.EndedInfo, false);
            else if (!mouse && !blank && _adb == null) Trouble(look, "BlueStacks não encontrado", NoEmulatorWords, true);
            else
            {
                look.State = m.HasContent ? "Pronto para rodar" : "Nada para rodar ainda";
                look.Note = half || blank ? "" : ReadyNote(m, mouse);
                look.Say = blank ? "" : EndSays(s, does);
            }
            FitState(look, half);
            return look;
        }

        // What pressing Rodar does, and the way out.
        private static string DoesWords(bool auto, bool mouse, string key)
        {
            return (auto ? "Repete o clique onde o ponteiro estiver." : mouse ? "Usa o mouse de verdade." : "Toca dentro do BlueStacks; o mouse fica livre.") +
                   (key.Length > 0 ? " Para parar, aperte a tecla " + key + "." : "");
        }

        // While recording: what it waits for, or how long it has been.
        private void RecordingLook(RunLook look, bool picking)
        {
            look.Stops = true;
            look.CanPress = true;
            look.Bare = true;
            look.Modes = false;
            look.Pulse = true;
            look.Light = _theme.Danger;
            look.PressIcon = Icons.Stop;
            look.Foot = look.Half ? "" : "As outras páginas abrem quando a gravação terminar.";
            if (picking)
            {
                look.State = "Escolhendo a janela";
                look.Say = "Vale para o próximo clique.";
                look.Press = "Cancelar";
                look.PressIcon = Icons.Close;
                look.Key = "";
                return;
            }
            string main, sub, line;
            bool warn;
            RecordingTexts(out main, out sub, out line, out warn);
            look.State = main;
            look.Say = look.Half ? line : _recorder.HasStarted && _recorder.GameInFront ? "Jogue como sempre. A mesma tecla termina." : line;
            look.Note = _recorder.HasStarted ? RecordClock(_recorder.ElapsedMs) : "";
            if (main != "Gravando") look.Ink = _theme.WarningInk;
            look.Press = "Parar gravação";
            look.Key = StopKey;
            if (StopKey.Length == 0 && look.Say.StartsWith("Jogue")) look.Say = "Jogue como sempre.";
        }

        // Something in the way: what, why and, for the emulator, two ways out.
        private void Trouble(RunLook look, string head, string why, bool emulator)
        {
            look.State = head;
            look.Ink = _theme.WarningInk;
            look.Light = _theme.Warning;
            look.Say = string.IsNullOrEmpty(why) ? "" : why;
            look.Warns = look.Say.Length > 0;
            if (!emulator) return;
            if (head == "BlueStacks fechado")
            {
                look.State = "O BlueStacks não está aberto";
                look.Say = "Este macro foi gravado nele. Abra o BlueStacks e tente de novo; o macro continua aqui, sem mudança.";
                look.Warns = true;
            }
            look.First = _emuAsked ? "Procurando…" : "Procurar de novo";
            look.Second = "Escolher outro macro";
        }

        // A state too long for its line goes under the button, whole.
        private void FitState(RunLook look, bool half)
        {
            string whole = (look.State ?? "").TrimEnd('.');
            if (half || whole.Length == 0 || Draw.MeasureText(whole, Fonts.StatusLine, 0f).Width <= Px(FullPaneMin - 32 - 18 - 4)) return;
            // "Pausado: o Roblox saiu da frente": the first word stays.
            int cut = whole.IndexOf(": ");
            bool split = cut > 0 && cut < 28;
            string rest = split ? whole.Substring(cut + 2) : whole;
            look.State = split ? whole.Substring(0, cut) : look.Stops ? "Pausado" : "Atenção";
            look.Say = (char.ToUpper(rest[0]) + rest.Substring(1) + ". " + look.Say).Trim();
        }

        private static string Laps(Slot s)
        {
            int n = s.Cycles;
            return n + (s.Macro.IsAutoClick ? n == 1 ? " clique" : " cliques" : n == 1 ? " volta" : " voltas");
        }

        // Under the button while it runs: what was just said about the run,
        // what stands for the whole of it, or what it does.
        private string RunSays(Slot s, bool mine, string does)
        {
            if (mine && DateTime.UtcNow < _infoHeldUntil && lblInfo.Text.Length > 0 && lblInfo.Text != _runLineShown && lblStatus.Text == s.Status) return lblInfo.Text;
            var notes = new List<string>();
            foreach (string note in new[] { s.RunNote, s.WatchNote, _powerNote })
                if (!string.IsNullOrEmpty(note)) notes.Add(char.ToUpper(note[0]) + note.Substring(1) + (note.EndsWith(".") ? "" : "."));
            return notes.Count > 0 ? string.Join(" ", notes.ToArray()) : does;
        }

        // Stopped: how the last run went, once; then what pressing it does.
        private static string EndSays(Slot s, string does)
        {
            if (!s.Ended) return does;
            if (s.LastResult != null && !string.IsNullOrEmpty(s.LastResult.Said)) return s.LastResult.Said;
            return EndOf(s) + ", em " + StepScene.Lap((long)s.Elapsed.TotalMilliseconds) + ".";
        }

        // "Parou depois de 31 voltas", "O tempo acabou na primeira volta".
        private static string EndOf(Slot s)
        {
            string how = s.EndedStatus == "Parado" ? "Parou"
                       : s.EndedStatus.StartsWith("Concluído", StringComparison.Ordinal) ? (s.EndedStatus.EndsWith(" min", StringComparison.Ordinal) ? "O tempo acabou" : "Concluído") : s.EndedStatus;
            return how + (s.Cycles == 0 && !s.Macro.IsAutoClick ? " na primeira volta" : " depois de " + Laps(s));
        }

        private string ReadyNote(Macro m, bool mouse)
        {
            string app = m.IsBound ? Ellipsize(m.AppName, Fonts.Small, Px(96)) : "";
            if (mouse)
            {
                if (!m.IsBound) return m.IsAutoClick ? "em qualquer janela" : "na janela da frente";
                if (!_gameUp) return "o " + app + " está fechado";
                return (m.IsAutoClick ? "só na janela do " : "clica na janela do ") + app;
            }
            return _emuChipText == null || _emuAsked ? "procurando o BlueStacks" : _emuChipTone == 3 ? "BlueStacks aberto" : Ellipsize(_emuChipText, Fonts.Small, Px(150));
        }

        private static string GameWords(Slot s, out string way)
        {
            var m = s.Macro;
            way = "";
            if (m.IsAutoClick)
            {
                way = m.IsBound ? "Trocar" : "Escolher";
                return m.IsBound ? "Só clica com o " + m.AppName + " na frente." : "Clica na janela que estiver na frente.";
            }
            if (!m.IsDesktop) return "BlueStacks. Toca por dentro, onde quer que a janela dele esteja.";
            if (!m.IsBound) return "Nenhum: roda na janela que estiver na frente.";
            return m.AppName + (m.CoordinateMode == "client" || m.CoordinateMode == "window" ? ". Acompanha a janela dele." : ". Posições fixas: só acerta com a janela como na gravação.");
        }

        // ---------------------------------------------------------------------------
        // Layout

        // The room changed, or the window came back to it.
        private void LayoutControlFull(int viewW, int viewH)
        {
            _fullArea = new Size(viewW, viewH);
            _fullForce = true;
            RefreshFull();
        }

        private void ArrangeFull()
        {
            int w = Math.Max(1, _fullArea.Width), pad = Px(FullPad), top = Px(FullHead), foot = Px(FullFoot), inner = Math.Max(1, w - pad * 2), need;
            int pane = Math.Max(Px(FullPaneMin), Math.Min(Px(FullPane), inner - Px(FullGap + FullLeftMin))), left = Math.Max(1, inner - Px(FullGap) - pane), half = (inner - Px(FullTwoGap)) / 2;
            Control does = Sel.HasFlow && !_recording ? (Control)fullFlow : fullSteps;
            switch (_fullView)
            {
                case FullView.Welcome: need = pad + fullWelcome.HeightAt(inner) + pad; break;
                case FullView.ForFlow: need = top + fullForFlow.HeightAt(inner) + foot; break;
                case FullView.Two: need = top + Math.Max(fullRun[0].HeightAt(half), fullRun[1].HeightAt(inner - Px(FullTwoGap) - half)) + foot; break;
                default: need = top + Math.Max(does == fullFlow ? fullFlow.LeastHeight : fullSteps.HeightAt(left), fullRun[0].HeightAt(pane)) + foot; break;
            }
            // As tall as the view; what asks for more scrolls, whole.
            int h = Math.Max(_fullArea.Height, need), body = h - top - foot;
            pnlMain.Bounds = new Rectangle(0, 0, w, h);
            controlWorkspace.ContentHeight = h;
            if (_fullView == FullView.Welcome) { fullWelcome.Bounds = new Rectangle(pad, pad, inner, h - pad * 2); return; }
            ArrangeFullHead(w);
            if (_fullView == FullView.ForFlow) { fullForFlow.Bounds = new Rectangle(pad, top, inner, body); return; }
            if (_fullView == FullView.Two)
            {
                fullRun[0].Bounds = new Rectangle(pad, top, half, body);
                fullRun[1].Bounds = new Rectangle(pad + half + Px(FullTwoGap), top, inner - Px(FullTwoGap) - half, body);
                return;
            }
            does.Bounds = new Rectangle(pad, top, left, body);
            fullRun[0].Bounds = new Rectangle(pad + left + Px(FullGap), top, pane, body);
        }
    }
}
