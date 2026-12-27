using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm : ChromeForm
    {
        private enum Mode { Idle, Recording, Playing }

        // One loaded macro and everything that belongs to it. Two of these run
        // side by side: the emulator one sends taps into Android and the
        // screen one drives the real mouse, so they never fight over anything.
        private class Slot
        {
            public Macro Macro = new Macro();
            public string Path = "";
            public readonly Player Player;
            public Slot() : this(null) { }
            public Slot(Player player) { Player = player ?? new Player(); }
            public PlayerState State = PlayerState.Idle;
            public bool Running;
            public bool Used;              // the second slot exists only once asked for
            public int Cycles;
            public TimeSpan Elapsed;
            public string Status = "Pronto";
            public string Before = "";     // the macro here before Modo went to Autoclique
            public string LastAuto = "";   // the auto-clicker this slot used last
            // The three modes behave like tabs: each remembers the last item
            // this slot held, so leaving and coming back finds it again.
            public string LastEmu = "";
            public string LastPc = "";
            public readonly FreezeWatch Freeze = new FreezeWatch();
            public StepAnchors Anchors;    // screen macros only, while running
            public int FreezeRecoverTries, AnchorRecoverTries;
            public int AnchorRecoverCycle = -1;
            public bool FreezeRecovering, AnchorRecovering;
            public int RunId;              // invalidates screenshots queued by an older run
            public bool Dirty;             // a failed save must remain visible and retryable
            public IntPtr TargetWindow;     // exact desktop window selected for this run
            public string LogSig = "";     // last state written to the log
            public DateTime LogAt;
            public string PauseWhy = "";    // the precise cause of the current pause (health check), shown instead of the generic one
            // Why Rodar did not start this macro. The main window can be
            // hidden behind the strip, so the refusal has to survive where the
            // person is looking: the slot's own line.
            public string RefusedWhy = "";
            public string StopReason = "";  // set when WE stop it, so the reason survives the player's own
            // 3.5.8: the reaction a refused flow stopped at ("": none known),
            // and what the refusal said in full (the strip's line of a flow says it).
            public string RefusedCulprit = "";
            public string RefusedDetail = "";
            // 3.6: a run ended here and nothing ran since; whether something
            // stopped it, and what.
            public bool Ended, EndedBadly;
            public string EndedStatus = "", EndedInfo = "";
            // 3.5.8: a flow's run followed (the strip's line), and how the
            // last one ended (the line after it, while the strip stays).
            public FlowRunTrack Track;
            public FlowRunResult LastResult;
            public string StopInfo = "";
            // The Vigia about itself, this run: pictures in a row that came
            // back black, whether the screen capture showed a stale frame (the
            // game's window is photographed instead), a second opinion on its
            // way, and what the info line says about it.
            public int BlindShots;
            public bool PhotoByWindow;
            public bool FreezeConfirming;
            public string WatchNote = "";
            // Said on the info line for the whole run, beside the count (the
            // save before it failed, fixed positions).
            public string RunNote = "";
            public string NodeNote = "";    // 3.5: where the flow is, out of its main ("no Luta do boss")
            public Adb Pinned;              // an emulator run: the ADB kept on its instance until it ends
            // A flow here: its main macro is Macro and Path (Macro carries the
            // flow's repeat, which the drawer shows and changes); the flow
            // rides along for as long as Path is still that macro.
            public Flow Flow;
            public string FlowPath = "";
            public string FlowMainPath = "";
            public bool HasFlow
            {
                get
                {
                    return Flow != null && FlowMainPath.Length > 0 &&
                           string.Equals(Path, FlowMainPath, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        private Settings _settings;
        private Theme _theme;
        private Adb _adb;
        private readonly Slot[] _slots = { new Slot(), new Slot() };
        private int _sel;
        private readonly Recorder _recorder = new Recorder();
        private HotkeyManager _hotkeys;
        private OverlayForm _overlay;
        private RenderSurface _surface;
        private bool _recording;
        private bool _dialogOpen;
        private EditorForm _editorDialog;
        private volatile bool _editorTestPinned;
        private bool _compact;
        private Control _keyboardBeforeStrip;   // where the keyboard goes back to when the strip grows into the window
        private bool _syncing;
        private volatile bool _emuChecking;   // also cleared by the check's worker when its answer cannot be queued

        private Slot Sel { get { return _slots[_sel]; } }
        private bool TwoSlots { get { return _slots[1].Used; } }
        private int RunningCount { get { return (_slots[0].Running ? 1 : 0) + (_slots[1].Running ? 1 : 0); } }

        // An emulator macro is using ADB right now. A PC macro or an
        // auto-clicker running in the other slot does not stop the emulator
        // status from being checked (it used to stay on "verificando...").
        private bool EmulatorBusy
        {
            get
            {
                for (int i = 0; i < 2; i++)
                {
                    var m = _slots[i].Macro;
                    if (_slots[i].Running && !m.IsDesktop && !m.IsAutoClick) return true;
                }
                return false;
            }
        }

        // The old single-macro fields now name whatever the selected slot
        // holds, so the code that was written for one macro keeps working.
        private Macro _macro { get { return Sel.Macro; } set { Sel.Macro = value; } }
        private string _macroPath { get { return Sel.Path; } set { Sel.Path = value; } }
        private PlayerState _playerState { get { return Sel.State; } set { Sel.State = value; } }
        private int _cycles { get { return Sel.Cycles; } set { Sel.Cycles = value; } }
        private TimeSpan _elapsed { get { return Sel.Elapsed; } set { Sel.Elapsed = value; } }
        private string _lastStatus { get { return Sel.Status; } set { Sel.Status = value; } }
        private Mode _mode
        {
            get { return _recording ? Mode.Recording : (Sel.Running ? Mode.Playing : Mode.Idle); }
        }

        // The window's controls are declared and laid out in MainForm.Shell.cs.
        private bool _inSeconds;      // the unit the user is editing in
        private Macro _unitFor;       // which macro that choice belongs to
        private bool _pickingApp;      // the recorder is on for one click: choosing an auto-clicker's window
        private bool _recordAsNew;     // this take becomes a new macro instead of replacing the slot's
        private string _newName;       // what that new macro is called (numbered after the old one)
        private bool _recordFresh;     // 3.6: with _recordAsNew: another macro altogether, named when it is saved
        private Macro _retryNewFor;    // "Gravar de novo" after Novo macro must not re-record the restored item
        private string _askValue = "";
        private Timer _hoverTimer, _emuTimer, _watchTimer, _clockTimer;
        private bool _watchBusy;
        private string _startupWarning;
        private bool _closingPrepared;
        private ToolTip _tips;
        private volatile bool _disposedOrClosing;

        public MainForm()
        {
            bool firstRun = !File.Exists(Settings.FilePath);
            _settings = Settings.Load();
            _theme = Theme.Resolve(_settings);
            var adbPath = Adb.Locate();
            if (adbPath != null) _adb = new Adb(adbPath);

            // Without BlueStacks the emulator mode has nothing to drive, and
            // a brand new user would meet two dead buttons. Start on the
            // screen instead; the choice is still theirs to change.
            if (firstRun && _adb == null) { _settings.Target = "desktop"; _settings.Save(); }

            BuildUi();
            WirePlayer();
            ApplyThemeAll();
            LoadInitialMacro();
            ApplyLayout();
            RefreshAll();
        }

        // With one automation the Modo control decides; with two, each item
        // carries its own destination and the control disappears.
        private bool Desktop
        {
            get { return TwoSlots || IsFlowSession(Sel) ? Sel.Macro.IsDesktop : _settings.Target == "desktop"; }
        }

        // The UI presents three peer modes even though settings intentionally
        // stores only the two coordinate destinations. Autoclick remains a
        // Kind on its own saved automation; it is never written as a Target.
        internal static int ModeIndexFor(Macro macro, bool desktopContext)
        {
            return macro != null && macro.IsAutoClick ? 2 : (desktopContext ? 1 : 0);
        }

        // Which of the three modes a macro belongs to, named as the Modo
        // control names them. WhereLabel answers with the game's name for a
        // bound macro, which does not tell an emulator macro from a screen one.
        internal static string ModeLabel(Macro macro)
        {
            if (macro == null) return "";
            return macro.IsAutoClick ? "Autoclique" : macro.TargetLabel;
        }

        internal static bool MacroMatchesTarget(Macro macro, string target)
        {
            return macro != null && !macro.IsAutoClick &&
                   (target == "desktop" || target == "emulator") && macro.Target == target;
        }

        // 0 = no destructive header action, 1 = detach the selected file,
        // 2 = close an already-empty second slot. Kept pure so the safety
        // distinction is regression-tested without brittle UI automation.
        internal static int SlotHeaderActionFor(bool twoSlots, int selected, bool occupied, bool idle)
        {
            if (!idle) return 0;
            if (occupied) return 1;
            return twoSlots && selected == 1 ? 2 : 0;
        }

        internal static bool ModeCanShareWith(int requestedMode, Macro other, bool otherOccupied)
        {
            if (requestedMode < 0 || requestedMode > 2) return false;
            if (!otherOccupied || other == null) return true;
            bool requestedUsesMouse = requestedMode != 0;
            bool otherUsesMouse = other.IsDesktop || other.IsAutoClick;
            return requestedUsesMouse != otherUsesMouse;
        }

        private bool CanSelectMode(int index, int requestedMode, out string reason)
        {
            reason = null;
            if (!TwoSlots) return true;
            var other = _slots[1 - index];
            bool occupied = other.Macro.HasContent || !string.IsNullOrEmpty(other.Path) || HeldForFlow(1 - index);
            if (ModeCanShareWith(requestedMode, other.Macro, occupied)) return true;
            reason = requestedMode == 0
                ? "O outro lado já usa o emulador. Aqui, escolha Tela do PC ou Autoclique."
                : "O outro lado já usa o mouse. Aqui, escolha Emulador.";
            return false;
        }

        private int CurrentModeIndex { get { return ModeIndexFor(_macro, Desktop); } }

        // The status chip describes the screen for a screen macro and for an
        // auto-clicker (which always lives on the real mouse).
        private bool ChipIsScreen { get { return Desktop || Sel.Macro.IsAutoClick; } }

        // While shrunk, the strip shows its own banner if one was chosen.
        protected override string BackgroundImageFor()
        {
            if (_compact && _settings != null && !string.IsNullOrEmpty(_settings.CompactImagePath) && File.Exists(_settings.CompactImagePath))
                return _settings.CompactImagePath;
            return base.BackgroundImageFor();
        }

        // ------------------------------------------------------------------
        // Layout

        private int Px(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
        // 3.5.20: a rectangle of design pixels (StripLayout) in the window's, moved right by `dx`.
        private Rectangle PxRect(Rectangle r, int dx) { return new Rectangle(Px(r.X) + dx, Px(r.Y), Px(r.Width), Px(r.Height)); }

        // ------------------------------------------------------------------
        // Theme / settings application

        private void ApplyWindowSettings()
        {
            if (_compact) return;
            ApplyWindowOpacity(_settings.Opacity / 100.0);
        }

        private void SyncLoopToUi()
        {
            bool time = segLoop.SelectedIndex == 1;
            stpLoop.Visible = time;
            lblLoopUnit.Visible = time;
            if (time) { stpLoop.Value = _macro.MaxMinutes; lblLoopUnit.Text = "min"; }
        }

        private void SyncLoopFromUi()
        {
            // Turned on just now: the minutes are the macro's own, not the ones
            // the stepper last showed (another macro's).
            bool had = _macro.LoopMode == "time", time = segLoop.SelectedIndex == 1;
            _macro.LoopMode = time ? "time" : "infinite";
            if (time && had) _macro.MaxMinutes = stpLoop.Value;
            _syncing = true;
            SyncLoopToUi();
            _syncing = false;
        }

        // Modo = Autoclique: the slot gets its auto-clicker (the one it used
        // last, or a new one), and the macro that was here waits in Before.
        // Settings stay put: Intervalo, Botão and the game are chosen in the
        // window, and Rodar is what starts it.
        private void SwitchMacroMode(string requestedTarget)
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            if (_mode != Mode.Idle || _macro.IsAutoClick) return;
            requestedTarget = requestedTarget == "desktop" ? "desktop" : "emulator";
            if (!EnsureSlotSaved(_sel)) return;
            RememberSlotMacro(Sel);   // what leaves the slot now is what its mode comes back to

            bool occupied = _macro.HasContent || !string.IsNullOrEmpty(_macroPath);
            bool incompatibleLoaded = occupied && _macro.Target != requestedTarget;
            string previousName = incompatibleLoaded ? MacroName(Sel) : "";
            if (incompatibleLoaded)
            {
                // Changing mode is navigation, never coordinate conversion.
                // The old file remains in the library and this slot becomes a
                // clean recording/selection context for the requested mode.
                PutBlankMacroInSlot(_sel, requestedTarget);
                Sel.Before = "";
                _newName = null;
            }
            else if (_macro.IsEmpty && string.IsNullOrEmpty(_macroPath))
                _macro.Target = requestedTarget;

            // The last macro of the requested mode comes back on its own, the
            // way switching to Autoclique brings back the last auto-clicker.
            string recalledName = null;
            if (_macro.IsEmpty && string.IsNullOrEmpty(_macroPath))
            {
                string recallPath;
                var recalled = TryRecallForTarget(_sel, requestedTarget, out recallPath);
                if (recalled != null)
                {
                    Sel.Macro = recalled;
                    Sel.Path = recallPath;
                    Sel.Dirty = false;
                    ResetSlotRuntime(Sel);
                    recalledName = MacroName(Sel);
                }
            }

            if (!TwoSlots) _settings.Target = requestedTarget;
            bool persisted = PersistSlots();
            RefreshAll();
            if (!persisted) return;
            UpdateTargetUi(true);
            if (ShowRecovery()) return;
            if (recalledName != null)
                lblInfo.Text = "“" + ShortName(recalledName) + "” está de volta.";
            else if (incompatibleLoaded)
                lblInfo.Text = "“" + ShortName(previousName) + "” continua na Biblioteca.";
        }

        private void EnterAutoClickMode()
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            if (_mode != Mode.Idle || _macro.IsAutoClick) return;
            if (!EnsureSlotSaved(_sel)) return;
            RememberSlotMacro(Sel);
            picker.Close();
            var oldMacro = Sel.Macro;
            var oldPath = Sel.Path;
            var oldBefore = Sel.Before;
            var oldLastAuto = Sel.LastAuto;
            Macro candidate = null;
            string candidatePath = Sel.LastAuto;
            try { candidate = Macro.Load(candidatePath); } catch { candidate = null; }
            try
            {
                if (candidate == null || !candidate.IsAutoClick)
                {
                    candidate = Macro.NewAutoClick();
                    string preliminaryConflict;
                    if (!CanUseInSlot(_sel, candidate, "", out preliminaryConflict))
                        throw new InvalidOperationException(preliminaryConflict);
                    candidatePath = MacroLibrary.Save(candidate, MacroLibrary.Suggest(candidate));
                }
                string conflict;
                if (!CanUseInSlot(_sel, candidate, candidatePath, out conflict))
                    throw new InvalidOperationException(conflict);
                Sel.Before = oldPath;
                Sel.LastAuto = candidatePath;
                Sel.Macro = candidate;
                Sel.Path = candidatePath;
                ResetSlotRuntime(Sel);
            }
            catch (Exception ex)
            {
                Sel.Macro = oldMacro; Sel.Path = oldPath; Sel.Before = oldBefore; Sel.LastAuto = oldLastAuto;
                _syncing = true; segWhere.SelectedIndex = CurrentModeIndex; _syncing = false;
                SetStatus("Não consegui abrir o autoclique", _theme.Danger);
                lblInfo.Text = ex.Message;
                return;
            }
            bool persisted = PersistSlots();
            RefreshAll();
            if (persisted && !ShowRecovery())
            {
                SetStatus("Pronto", _theme.Text);
                lblInfo.Text = "";
            }
        }

        // Back to Emulador / Tela do PC: the macro that was here comes back.
        private void LeaveAutoClickMode(string requestedTarget)
        {
            if (_mode != Mode.Idle || !_macro.IsAutoClick) return;
            requestedTarget = requestedTarget == "desktop" ? "desktop" : "emulator";
            if (!EnsureSlotSaved(_sel)) return;
            var autoMacro = Sel.Macro;
            var autoPath = Sel.Path;
            // The last macro of that mode first; the older "what was here
            // before Autoclique" memory only as a fallback.
            string before;
            Macro candidate = TryRecallForTarget(_sel, requestedTarget, out before);
            if (candidate == null)
            {
                before = Sel.Before;
                if (!string.IsNullOrEmpty(before))
                {
                    try { candidate = Macro.Load(before); } catch { candidate = null; }
                    if (!MacroMatchesTarget(candidate, requestedTarget)) candidate = null;
                }
                string conflict;
                if (candidate != null && !CanUseInSlot(_sel, candidate, before, out conflict)) candidate = null;
            }
            if (candidate == null)
            {
                candidate = new Macro { Target = requestedTarget, Speed = autoMacro.Speed,
                    LoopMode = autoMacro.LoopMode, MaxMinutes = autoMacro.MaxMinutes };
                before = "";
            }
            Sel.LastAuto = autoPath;
            Sel.Before = "";
            Sel.Macro = candidate;
            Sel.Path = before;
            ResetSlotRuntime(Sel);
            if (!TwoSlots) _settings.Target = requestedTarget;
            bool persisted = PersistSlots();
            RefreshAll();
            if (!persisted) return;
            UpdateTargetUi(true);
            if (ShowRecovery()) return;
            if (Sel.Macro.HasContent) lblInfo.Text = "\"" + ShortName(MacroName(Sel)) + "\" de volta · " + Sel.Macro.ContentLabel;
        }

        // The stepper counts in whichever unit reads better for the value it
        // holds; the macro always stores milliseconds.
        // The unit is guessed from the value only when a different macro shows
        // up. After that it is the user's choice: deriving it on every refresh
        // made "s" impossible to leave, because a round value guessed "s" again
        // the instant "ms" was clicked.
        private void PickIntervalUnit()
        {
            if (ReferenceEquals(_unitFor, _macro)) return;
            _unitFor = _macro;
            _inSeconds = _macro.IntervalMs >= 1000 && _macro.IntervalMs % 1000 == 0;
        }

        private void ApplyIntervalUi()
        {
            bool sec = _inSeconds;
            segUnit.SelectedIndex = sec ? 1 : 0;
            if (sec)
            {
                stpInterval.Maximum = 600; stpInterval.Minimum = 1; stpInterval.Increment = 1;
                stpInterval.Value = _macro.IntervalMs / 1000;
            }
            else
            {
                stpInterval.Maximum = 600000; stpInterval.Minimum = 10; stpInterval.Increment = 10;
                stpInterval.Value = _macro.IntervalMs;
            }
        }

        // Speed only shortens the pauses; a tap still costs what the target
        // charges (~200 ms on the emulator, ~80 ms on the desktop). Past the
        // point where the shortest pause drops under that, a higher setting
        // changes nothing but the number.
        private void UpdateSpeedWarning()
        {
            string tip = SpeedTip(Sel);
            lblSpeedWarn.Visible = tip != null;
            if (tip != null) _tips.SetToolTip(lblSpeedWarn, tip);
        }

        // Null: the speed a slot asks for is one its macro can keep.
        private static string SpeedTip(Slot slot)
        {
            var m = slot.Macro;
            if (m.IsAutoClick || m.Steps.Count == 0 || m.Speed <= 1.0) return null;
            int took = slot.Player.AvgActionMs, floor = Math.Max(m.IsDesktop ? 80 : 150, took > 0 ? took : (m.IsDesktop ? 90 : 200));
            int minDelay = int.MaxValue;
            // Only the pauses the speed shortens: with a key held, a pause keeps its time.
            var exact = m.ExactPauses();
            for (int i = 0; i < m.Steps.Count; i++) if (!exact[i]) minDelay = Math.Min(minDelay, m.Steps[i].DelayAfterMs);
            if (minDelay == int.MaxValue) return null;

            double useful = Math.Max(0.5, minDelay / (double)floor);
            return m.Speed <= useful + 0.05 ? null
                 : "Acima de ~" + FormatSpeed(Math.Round(useful, 1)) + " as pausas ficam menores que um toque (~" + floor + " ms).\nO ritmo real não acompanha; o número sobe, a velocidade não.";
        }

        // ------------------------------------------------------------------
        // Lifecycle

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowZOrder();
            SyncTextScale();
            _hotkeys = new HotkeyManager(Handle);
            RegisterHotkeys();
            // The constructor's RefreshAll ran before the keys existed, so the
            // Gravar/Rodar buttons opened without their key names.
            if (btnRecord != null) RefreshAll();
            if (_frontHook == IntPtr.Zero)
            {
                if (_frontChanged == null)
                    _frontChanged = delegate(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time) { Emulator.NoteForeground(hwnd); };
                _frontHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                                                    _frontChanged, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_hotkeys != null) _hotkeys.UnregisterAll();
            if (_frontHook != IntPtr.Zero) { Native.UnhookWinEvent(_frontHook); _frontHook = IntPtr.Zero; }
            base.OnHandleDestroyed(e);
        }

        // Which BlueStacks window the person went to last (Emulator.LastActivePid),
        // told by Windows each time another window comes to the front. The
        // delegate handed to Windows lives as long as the hook.
        private Native.WinEventProc _frontChanged;
        private IntPtr _frontHook;

        protected override void WndProc(ref Message m)
        {
            // Windows asked to end the session and then did not (another
            // program said no). The app had got ready to go (a take ended with
            // its window hidden, what it used let go of): it shows again, never
            // left without a window, and says to open it again.
            if (m.Msg == 0x0016 /* WM_ENDSESSION */ && m.WParam == IntPtr.Zero && _closingPrepared && !IsDisposed)
            {
                if (!Visible) Show();
                SetStatus("O Windows não desligou", _theme.Warning);
                lblInfo.Text = "O MacroTouch já tinha se preparado para fechar: feche e abra de novo para voltar a usar.";
            }
            if (m.Msg == Native.WM_ACTIVATEAPP)
            {
                OnAppActivation(m.WParam != IntPtr.Zero);
                SyncCaptureExclusion();   // a change that could not be asked (minimized, hidden) is asked now
            }
            int id;
            if (HotkeyManager.TryRead(ref m, out id))
            {
                // The emergency key is never suppressed while a player owns
                // the mouse, even if a modal somehow happens to be open.
                // A rehearsal takes the first press ("deixou passar": the
                // mouse stops); pressed again, or while it asks, it stops all.
                // 3.5.1: before any of that, one waiting for its go starts.
                if (id == HotkeyManager.IdRecord && GoByKeyPressed()) return;
                if (id == HotkeyManager.IdRecord && RunningCount > 0 && RehearsalTakesRecordKey()) return;
                if (id == HotkeyManager.IdRecord && RunningCount > 0)
                {
                    StopAll();
                    return;
                }
                if (id == HotkeyManager.IdRecord && _editorDialog != null)
                {
                    _editorDialog.CancelTest();
                    return;
                }
                // The recording's window open: nothing starts behind it, and
                // the key says so there (3.3.1).
                if (KeyWithViewerOpen(id)) return;
                // Nothing starts behind a question.
                if (_flowSession != null && id == HotkeyManager.IdPlay) { TogglePlay(_flowSessionIndex); return; }
                if (_dialogOpen) return;
                if (FlowTakesPlayKey(id)) return;
                // A recording asked on a page: the window is hidden where it
                // was asked and comes back there. The key of its slot stops it
                // (Parar); the other slot's does nothing meanwhile.
                if (OnPage && Taking)
                {
                    var take = _activeTake ?? _pendingTake;
                    int slotKey = id == HotkeyManager.IdPlay ? 0 : id == HotkeyManager.IdPlay2 ? 1 : -1;
                    if (slotKey == take.SlotIndex) TogglePlay(slotKey);
                    return;
                }
                // On a page the keys only work with the app away from the
                // front: the person pressed one in the game. The app goes back
                // to Controle, where a run is shown and stopped, and acts there
                // (pages stay free of anything running).
                if (OnPage)
                {
                    GoToPage("controle");
                    if (OnPage) return;
                }
                if (id == HotkeyManager.IdRecord)
                {
                    // Pressed in the game: that window is the one recorded (3.4).
                    _recordByKey = true;
                    try { ToggleRecord(); }
                    finally { _recordByKey = false; }
                }
                else if (id == HotkeyManager.IdPlay) TogglePlay(0);
                else if (id == HotkeyManager.IdPlay2) TogglePlay(1);
                return;
            }
            base.WndProc(ref m);
        }

        // On a page the global keys are released, so a key field sees any key
        // and a name can be typed. The person leaving the app for the game
        // gets them back: a page left open silently killed Rodar and the
        // emergency key. Back in the app, on a page, they are released again.
        // Not with a question or a file dialog up: that waits for an answer,
        // and nothing starts behind it.
        private void OnAppActivation(bool active)
        {
            if (!OnPage || _hotkeys == null || IsDisposed || !IsHandleCreated) return;
            if (_editorDialog != null && _editorDialog.TestBusy) return;
            if (active && RunningCount == 0) _hotkeys.UnregisterAll();
            // The recording's window is no question: in the game, its keys are
            // heard, to say there why they do not act (KeyWithViewerOpen).
            else if ((!_dialogOpen && Native.IsWindowEnabled(Handle)) || _openViewer != null) RegisterHotkeys();
        }

        private bool RegisterHotkeys()
        {
            if (_hotkeys == null) return false;
            var err = _hotkeys.Register(_settings.RecordKey, _settings.PlayKey, TwoSlots ? _settings.PlayKey2 : null);
            bool unavailable = _settings.PlayKey != null && _settings.PlayKey.IsBound && !_hotkeys.IsOn(HotkeyManager.IdPlay);
            if (_flowPlayKeyUnavailable != unavailable)
            {
                _flowPlayKeyUnavailable = unavailable;
                RefreshShortcutContext();
            }
            if (err != null)
            {
                SetStatus("Tecla em uso", _theme.Warning);
                lblInfo.Text = err + ". Troque na página Teclas.";
                return false;
            }
            return true;
        }

        private void OnLoaded()
        {
            // The window opens where it was closed. What is remembered is the
            // core's place: the window grows around it (rail, drawer, pages).
            var start = new Point(Screen.PrimaryScreen.WorkingArea.Left + Px(40), Screen.PrimaryScreen.WorkingArea.Top + Px(40));
            if (!(_settings.WindowX == -1 && _settings.WindowY == -1))
            {
                // Checked by the core's corner: with the rail pinned near the
                // left edge the window's own corner is off the screen (it was
                // pushed in when laid out), and the place was thrown away.
                var p = new Point(_settings.WindowX, _settings.WindowY);
                var core = new Point(p.X + RailCol, p.Y);
                foreach (var scr in Screen.AllScreens)
                    if (scr.WorkingArea.Contains(core)) { start = p; break; }
            }
            _anchor = new Point(start.X + RailCol, start.Y);
            ApplyLayout();
            // Losing every preference must never be something the app does
            // quietly. If the file could not be read, say it on the first screen.
            CleanRecordingsLater();
            if (!string.IsNullOrEmpty(Settings.LoadWarning))
            {
                // "Reiniciadas" only when the preferences were really lost; a
                // dropped path or two is a warning about those paths.
                // "Não lidas" when the file is intact and only this session
                // runs on the defaults (nothing is written over it).
                SetStatus(Settings.WriteBlocked ? "Configurações não lidas"
                          : Settings.LoadWasReset ? "Configurações reiniciadas" : "Aviso nas configurações", _theme.Warning);
                lblInfo.Text = Settings.LoadWarning;
            }
            else if (!string.IsNullOrEmpty(_startupWarning))
            {
                SetStatus("O segundo macro saiu daqui", _theme.Warning);
                lblInfo.Text = _startupWarning;
            }
            bool startupIssue = !string.IsNullOrEmpty(Settings.LoadWarning) || !string.IsNullOrEmpty(_startupWarning) || ShowRecovery();
            // Copied from an older copy at this start (or settings brought
            // from Ajuda coming into use): what came, said once. With a
            // warning already on the info line, in a box of its own: behind the
            // warning it was never shown, "Cópia incompleta" and its failures
            // included (a setting brought with a path outside Macros, say).
            if (!string.IsNullOrEmpty(Importer.StartupNote))
            {
                string note = Importer.StartupNote;
                bool problem = Importer.StartupNoteIsProblem;
                string title = problem ? "Cópia incompleta" : "Trazido da outra versão";
                Importer.StartupNote = null;
                if (startupIssue)
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed) Ask(title, note, new[] { "OK" }, new[] { ButtonRole.Accent });
                    });
                else
                {
                    SetStatus(title, problem ? _theme.Warning : _theme.Text);
                    lblInfo.Text = note;
                }
            }
            else if (!startupIssue && _adb == null && !Desktop)
            {
                SetStatus("BlueStacks não encontrado", _theme.Danger);
                lblInfo.Text = Adb.LastLocateReason ?? "O BlueStacks está instalado? Ou use o modo Tela do PC.";
            }
            if (!Desktop) CheckEmulatorAsync();

            // Debug aid: `MacroTouch.exe --open settings[:N]|editor|compact`
            // opens a screen straight away so it can be inspected without clicking.
            var args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length - 1; i++)
            {
                if (args[i] != "--open") continue;
                var what = args[i + 1];
                BeginInvoke((Action)delegate
                {
                    if (what.StartsWith("settings"))
                    {
                        int pg;
                        if (!(what.Length > 9 && int.TryParse(what.Substring(9), out pg))) pg = 0;
                        GoToPage(SettingsKeys[Math.Max(0, Math.Min(SettingsKeys.Length - 1, pg))]);
                    }
                    else if (what.StartsWith("page:")) GoToPage(what.Substring(5));
                    else if (what == "drawer") SetDrawer(true);
                    else if (what == "editor") OpenEditor();
                    else if (what == "autoclick")
                    {
                        var m = Macro.NewAutoClick();
                        m.AppName = "Roblox"; m.AppProcess = "robloxplayerbeta.exe";
                        Sel.Macro = m;
                        Sel.Path = "";
                        RefreshAll();
                        lblInfo.Text = "Autoclique · " + m.IntervalLabel + " · " + m.AppName;
                    }
                    else if (what == "compact")
                    {
                        Sel.Running = true;
                        _playerState = PlayerState.Running;
                        _cycles = 50;
                        _elapsed = TimeSpan.FromMinutes(12.5);
                        EnterCompact();
                        UpdateCompact();
                    }
                });
            }
        }

        // True while the window closes because Windows is shutting down (or the
        // Task Manager ends the app): no question goes up (Ask). Saving a new
        // take on the way out asked for its name, and the shutdown waited
        // for an answer nobody would give.
        private bool _leaving;

        private void OnClosingForm(FormClosingEventArgs e)
        {
            if (_closingPrepared) return;
            bool leaving = e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing;
            _leaving = leaving;
            try { PrepareClosing(e, leaving); }
            finally { _leaving = false; }
        }

        private void PrepareClosing(FormClosingEventArgs e, bool leaving)
        {
            if (!leaving && OnPage && !_pages[_page].CanLeavePage()) { e.Cancel = true; return; }
            if (!leaving && _stepDraft != null && !ResolveStepDraft()) { e.Cancel = true; return; }
            CancelCamera("Fechando");
            // The calibration worker may be between RMB-down and its finally.
            // Let that release finish before the process can leave.
            bool cameraFinished = true;
            try
            {
                if (_cameraTask != null && !_cameraTask.IsCompleted)
                    cameraFinished = _cameraTask.Wait(3000);
            }
            catch (AggregateException) { cameraFinished = true; } // failed worker is already stopped
            if (!cameraFinished && !leaving)
            {
                e.Cancel = true;
                SetStatus("Câmera terminando", _theme.Warning);
                lblInfo.Text = "Aguarde a soltura segura do mouse e feche novamente.";
                return;
            }
            // Windows shutting down (or the Task Manager) is never held up by
            // the app: no question waits for an answer nobody will give, and a
            // take being recorded is saved on the way out instead of cancelling.
            // Closing while the hook is recording used to throw the returned
            // take away. Finish through the normal save/rename flow first;
            // the user's close request can then be repeated with no data loss.
            if (_recording)
            {
                if (!leaving)
                {
                    e.Cancel = true;
                    StopRecording();
                    return;
                }
                StopRecording();
            }
            bool saved = true;
            string saveError = null;
            try
            {
                for (int i = 0; i < 2; i++) _slots[i].Player.Stop();
                for (int i = 0; i < 2; i++)
                    if (!_slots[i].Player.StopAndWait(3000)) saved = false;
                // A round being recorded keeps what it has, with its flow.
                if (_activeTake != null) { var take = _activeTake; _activeTake = null; take.EndOnClose(); }

                for (int i = 0; i < 2; i++)
                    if (_slots[i].Dirty && !SaveSlot(i))
                    {
                        saved = false;
                        saveError = "Há alteração de macro que ainda não foi gravada.";
                    }
                // Where the window opens next time: around the core, wherever
                // a page, the drawer or the strip had moved it meanwhile.
                var loc = _anchor.X != int.MinValue ? new Point(_anchor.X - RailCol, _anchor.Y) : Location;
                _settings.WindowX = loc.X;
                _settings.WindowY = loc.Y;
                if (OnPage) _pages[_page].LeavePage();
                // A session on the defaults that stand in for an unread
                // settings.json never writes over it, by design, and said so
                // when it opened. Asking about it at every close, with "Não" as
                // the default, kept the app open and held up the Windows shutdown.
                if (!Settings.WriteBlocked && !_settings.Save())
                {
                    saved = false;
                    saveError = Settings.LastSaveError ?? "Não consegui salvar settings.json.";
                }

                if (!saved && !leaving)
                {
                    var answer = ClosingPrompt(
                        (saveError ?? "Nem todas as tarefas terminaram com segurança.") +
                        "\n\nFechar mesmo assim pode perder a alteração ainda aberta. Deseja fechar?");
                    if (answer != DialogResult.Yes)
                    {
                        e.Cancel = true;
                        return;
                    }
                }

                // The slot a recording or a rehearsal borrowed goes back as it was
                // (their players stopped above; their ends are never told now).
                // Only here, once the app does close: kept open ("Não" above, a
                // player still finishing), the loan waits for that run's end.
                DrainMacroFrames();
                ReturnLoan(true);
                ReturnFlowSession(true);
                // 3.5: and the one lent to a macro recorded for a flow.
                var record = _flowRecord;
                bool held = record != null && HeldForFlow(record.Loan.Index) && !record.Fresh.HasContent;
                _flowRecord = null;
                if (held) GiveBack(record.Loan, true);
                _closingPrepared = true;
                _disposedOrClosing = true;
                if (_overlay != null) _overlay.HideOverlay();
                if (_keysOverlay != null) _keysOverlay.HideOverlay();
                ReleaseKeepAwake();
                _recorder.Dispose();
                if (_adb != null) _adb.Dispose();
            }
            catch (Exception ex)
            {
                if (leaving) { _closingPrepared = true; return; }
                var answer = ClosingPrompt(
                    "Não consegui encerrar tudo com segurança: " + ex.Message +
                    "\n\nDeseja fechar mesmo assim?");
                if (answer != DialogResult.Yes) e.Cancel = true;
                else _closingPrepared = true;
            }
        }

        // For the tests: answers the closing question instead of the Windows
        // box (null in the app).
        internal static Func<string, DialogResult> ClosingPromptForTests = null;

        private DialogResult ClosingPrompt(string message)
        {
            if (ClosingPromptForTests != null) return ClosingPromptForTests(message);
            bool wasDialogOpen = _dialogOpen;
            _dialogOpen = true;
            try
            {
                return MessageBox.Show(this, message, "MacroTouch — confirmação",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            }
            finally { _dialogOpen = wasDialogOpen; }
        }

        private OverlayForm Overlay
        {
            get { if (_overlay == null) _overlay = new OverlayForm(); return _overlay; }
        }

        // ------------------------------------------------------------------
        // Recording

        private void ToggleRecord()
        {
            if (CancelManualPreparation()) return;
            if (CancelCamera("Cancelado pela tecla de emergência")) return;
            if (_mode == Mode.Recording)
            {
                // Choosing an auto-clicker's window: the key takes the window
                // in front, the game the person went to (the keyboard's way to
                // choose). With this app in front nothing is taken: it cancels,
                // as it always did.
                if (_pickingApp) _recorder.TakeForeground();
                StopRecording();
                return;
            }
            // The way out when the mouse is not yours. A screen macro drags the
            // cursor away from every button, so the only escape is a key — and
            // guessing which slot's key stops it is exactly how someone ends up
            // reaching for alt+F4. This one is always registered, works whatever
            // is running, and had nothing else to do while a macro plays.
            // Presses waiting for BlueStacks are let go by it too.
            if (RunningCount > 0) { StopAll(); return; }
            if (CancelProbes("Cancelado")) return;
            if (CurrentFullView == FullView.ForFlow)
            {
                if (_flowRecord.Finishing || !TakeSide(_flowRecord.Loan.Index)) return;
                BeginRecordFlow();
                return;
            }
            if (ReferenceEquals(_retryNewFor, _macro)) { RecordAnother(); return; }
            if (_macro.IsAutoClick)
            {
                SetStatus("Autoclique", _theme.Text);
                lblInfo.Text = "Aqui não há o que gravar: Rodar liga e desliga os cliques.";
                return;
            }
            BeginRecordFlow();
        }

        private void StopAll()
        {
            CloseVisualGuide();
            CancelCamera("Cancelado pela tecla de emergência");
            for (int i = 0; i < 2; i++) if (_slots[i].Running) _slots[i].Player.Stop();
            // A Rodar still waiting for BlueStacks would start after the stop.
            for (int i = 0; i < 2; i++)
            {
                if (_playProbe[i] == 0) continue;
                _playProbe[i] = 0;
                _playProbeMacro[i] = null;
                LetGoOfPageAsk(i);   // 3.5.8
                _slots[i].Status = "Cancelado";
            }
            _recordProbe = 0;
            _recordProbeMacro = null;
            _pendingRehearsal = null;   // a rehearsal asked for is let go too: the next Rodar is ordinary
            _pendingTake = null;        // and a recording asked for
            SyncPageWait();
            ReturnLoan(false);          // (a slot lent to them, and nothing running there: back now)
            ReturnFlowSession(false);
            _stoppingAll = RunningCount > 0;
            SetStatus("Parando tudo", _theme.Warning);
            lblInfo.Text = "Tudo parado pela tecla " + _settings.RecordKey.Display() + ".";
        }

        // "Parando tudo" until the last player is done. Only the selected
        // slot rewrote the headline when it finished, so stopping the other
        // one left "Parando tudo" on screen for good.
        private bool _stoppingAll;

        // "Aperte Gravar (Scroll Lock) e jogue como sempre."
        private string PressRecord(bool again)
        {
            string key = StopKey;
            return "Aperte Gravar" + (key.Length > 0 ? " (" + key + ")" : "") + (again ? " para gravar de novo." : " e jogue como sempre.");
        }

        // The recorder listens to the real mouse; with a screen macro running
        // it would write down the macro's own movements.
        private bool RecordingBlocked()
        {
            if (_cameraBusy)
            {
                SetStatus("Câmera em ajuste", _theme.Warning);
                lblInfo.Text = "Espere o ajuste terminar ou cancele pela tecla de emergência antes de gravar.";
                return true;
            }
            CancelCamera(null);
            if (ProbingBlocks()) return true;
            if (RunningCount == 0) return !ResolveStepDraft();
            SetStatus("Pare o macro antes", _theme.Warning);
            lblInfo.Text = "Gravar com um macro rodando misturaria os movimentos dele com os seus.";
            return true;
        }

        // Recording over a macro that has something in it is confirmed, not
        // silent; the way to record ANOTHER one is "Novo macro" in the list,
        // which is where people look before pressing the scary button.
        // An auto-clicker is never re-recorded, so its take is always new.
        private void BeginRecordFlow()
        {
            if (RecordingBlocked()) return;
            if (!EnsureRecoveryCopy()) return;
            if (!EnsureSlotSaved(_sel)) return;
            _recordAsNew = _recordFresh = false;
            if (_macro.IsAutoClick) _recordAsNew = true;
            else if (_macro.HasContent && !string.IsNullOrEmpty(_macroPath))
            {
                // The headline names the mode too: with two slots, the name
                // alone did not say which of the two was about to be
                // overwritten by the take that follows.
                int c = Ask(new ChoiceSpec
                {
                    Context = "Controle",
                    Title = "Gravar por cima deste?",
                    ObjectName = MacroName(Sel) + " · " + ModeLabel(_macro),
                    ObjectIcon = Icons.Play,
                    Message = "A versão de agora vai para a **Lixeira**. Para ficar com as duas, cancele e use **Duplicar** antes.",
                    Buttons = new[] { "Cancelar", "Gravar por cima" },
                    Roles = new[] { ButtonRole.Ghost, ButtonRole.Danger },
                    ButtonIcons = new[] { "", Icons.Record },
                    Icon = Icons.Warning
                });
                if (c < 1) return;
            }
            StartRecording();
        }

        // From the list: an empty slot ready for Gravar. The macro that was
        // here is not touched; it stays in the Biblioteca to come back to.
        private void NewMacro()
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            if (_mode != Mode.Idle) return;
            if (!EnsureSlotSaved(_sel)) return;
            var old = _macro;
            PutBlankMacroInSlot(_sel, TwoSlots ? (old.IsDesktop ? "desktop" : "emulator") : _settings.Target);
            _newName = null;
            bool persisted = PersistSlots();
            RefreshAll();
            if (persisted)
            {
                SetStatus("Novo macro", _theme.Text);
                lblInfo.Text = PressRecord(false) + (old.HasContent ? " \"" + ShortName(old.Name) + "\" continua na Biblioteca." : "");
            }
        }

        // Leaves the saved file in the library and turns the selected card
        // into a genuine empty state. This is navigation, not deletion.
        private void ClearSelectedSlot()
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            if (_mode != Mode.Idle) return;   // this slot running or recording; the other slot may run
            if (!EnsureSlotSaved(_sel)) return;
            var old = _macro;
            // Remover means "not here": the mode it belonged to forgets it,
            // so switching away and back stays empty. An auto-clicker is the
            // exception, because Autoclique always needs one to show.
            if (old.IsAutoClick) { if (!string.IsNullOrEmpty(Sel.Path)) Sel.LastAuto = Sel.Path; }
            else ForgetForTarget(Sel, old.IsDesktop ? "desktop" : "emulator");
            string target = _settings.Target;
            if (TwoSlots)
            {
                var other = _slots[1 - _sel].Macro;
                target = UsesMouse(other) ? "emulator" : "desktop";
            }
            PutBlankMacroInSlot(_sel, target);
            Sel.Before = "";
            _newName = null;
            bool persisted = PersistSlots();
            RefreshAll();
            if (persisted)
            {
                SetStatus("Nada aqui agora", _theme.Text);
                lblInfo.Text = "O macro continua na Biblioteca.";
            }
        }

        private void PutBlankMacroInSlot(int index, string target)
        {
            var slot = _slots[index];
            var old = slot.Macro ?? new Macro();
            slot.Macro = new Macro
            {
                Target = target == "desktop" ? "desktop" : "emulator",
                Speed = old.Speed,
                LoopMode = old.LoopMode,
                MaxMinutes = old.MaxMinutes
            };
            slot.Path = "";
            slot.Dirty = false;
            DropFlow(slot);   // an empty slot holds no flow either
            ResetSlotRuntime(slot);
        }

        private static void ResetSlotRuntime(Slot slot)
        {
            slot.Cycles = 0;
            slot.Elapsed = TimeSpan.Zero;
            slot.Status = "Pronto";
            slot.Running = false;
            slot.State = PlayerState.Idle;
            slot.RunId++;
            slot.TargetWindow = IntPtr.Zero;
            slot.Anchors = null;
            slot.Freeze.Reset();
            slot.FreezeRecoverTries = slot.AnchorRecoverTries = 0;
            slot.AnchorRecoverCycle = -1;
            slot.FreezeRecovering = slot.AnchorRecovering = false;
            slot.LogSig = "";
            slot.LogAt = DateTime.MinValue;
            slot.StopReason = slot.StopInfo = "";
            slot.PauseWhy = "";
            slot.RefusedWhy = slot.RefusedDetail = slot.RefusedCulprit = "";
            slot.Ended = slot.EndedBadly = false;
            slot.EndedStatus = slot.EndedInfo = "";
        }

        // Right after a NEW macro is recorded: it is saved already; this
        // only gives it a name worth finding later. Enter keeps the default.
        // False only when the rename failed; the status then says so.
        // 3.5.4: `again`: "Gravar de novo" chosen (this take is not wanted).
        // For the tests: an exception right after a flow's take is saved.
        internal static Action TakeSavedForTests = null;
        // For the tests: between a rename and the reload of the renamed file.
        internal static Action<string> AfterRenameForTests = null;

        private bool AskNameForNew(out bool again)
        {
            again = false;
            if (string.IsNullOrEmpty(_macroPath)) return true;
            var current = MacroName(Sel);
            int c = Ask(new ChoiceSpec
            {
                Title = "Macro gravado e salvo",
                Message = "Já está na Biblioteca. Dê um nome para achar depois. Não ficou bom? **Gravar de novo** manda este para a Lixeira.",
                Buttons = new[] { "Gravar de novo", "Depois", "Salvar nome" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Ghost, ButtonRole.Accent },
                ButtonIcons = new[] { Icons.Record, "", "" },
                TextValue = current,
                Placeholder = "Nome do macro"
            });
            if (c == 0) { again = true; return true; }
            var wanted = _askValue.Trim();
            if (c != 2 || wanted.Length == 0 || wanted == current) return true;
            try
            {
                Macro saved;
                var to = MacroLibrary.Rename(_macroPath, wanted, out saved);
                if (AfterRenameForTests != null) AfterRenameForTests(to);
                LoadSavedInto(Sel, to, saved);
                PersistSlots();
                return true;
            }
            catch (Exception ex)
            {
                SetStatus("Macro salvo", _theme.Warning);
                lblInfo.Text = "O conteúdo foi salvo, mas não consegui trocar o nome: " + ex.Message;
                return false;
            }
        }

        // 3.5.4: "Gravar de novo" in the name's question. The take is saved already:
        // it goes to the Lixeira, and the slot is as it was before it (empty,
        // or the macro it was not written over), ready for Gravar or the key.
        // A flow's new macro keeps waiting for its take: nothing is tied.
        // 3.6: `flowBefore`: a flow was here, and the take was another macro.
        private void Retake(string pathBefore, FlowRecord forFlow, bool desktop, string flowBefore, bool another)
        {
            var s = Sel;
            string made = s.Path ?? "";
            string name = ShortName(Path.GetFileNameWithoutExtension(made));
            bool trashed = made.Length > 0 && MacroLibrary.Trash(made);
            bool waits = forFlow != null && ReferenceEquals(_flowRecord, forFlow);
            bool missing = false;
            if (waits)
            {
                // An empty macro in the lent slot again: the wait goes on.
                PutBlankMacroInSlot(_sel, forFlow.Target.Desktop ? "desktop" : "emulator");
                forFlow.Fresh = s.Macro;
                forFlow.Finishing = false;
            }
            else if (flowBefore != null || (pathBefore.Length > 0 && !SamePath(pathBefore, made)))
            {
                bool back = flowBefore != null ? LoadFlowInto(s, flowBefore) == null : LoadInto(s, pathBefore);
                if (back) ResetSlotRuntime(s);
                else
                {
                    missing = true;
                    PutBlankMacroInSlot(_sel, desktop ? "desktop" : "emulator");
                }
            }
            else PutBlankMacroInSlot(_sel, desktop ? "desktop" : "emulator");
            // What the slots remember of it goes with it (as for any macro
            // sent to the Lixeira).
            if (trashed)
                foreach (var x in _slots)
                {
                    if (SamePath(x.LastPc, made)) x.LastPc = "";
                    if (SamePath(x.LastEmu, made)) x.LastEmu = "";
                    if (SamePath(x.LastAuto, made)) x.LastAuto = "";
                    if (SamePath(x.Before, made)) x.Before = "";
                }
            bool persisted = PersistSlots();
            RefreshAll();
            UpdateCompact();
            if (!persisted) return;
            string gone = trashed ? "A gravação foi para a Lixeira." : "Não consegui mandar \"" + name + "\" para a Lixeira: ele continua na Biblioteca.";
            if (waits)
            {
                SayFlowRecordWaits(forFlow);
                lblInfo.Text = gone + " " + lblInfo.Text;
            }
            else
            {
                SetStatus(trashed ? "Gravação descartada" : "Gravação mantida", missing || !trashed ? _theme.Warning : _theme.Text);
                _retryNewFor = another && !IsBlank(s) ? s.Macro : null;
                lblInfo.Text = gone + (missing ? " Não consegui reabrir o item anterior." : "") +
                    (_retryNewFor != null ? " Use Gravar um macro na Biblioteca" + (StopKey.Length > 0 ? " ou " + StopKey : "") + " para gravar outro sem substituir este." : " " + PressRecord(true));
            }
        }

        // Ties an auto-clicker to a window: the recorder is switched on for
        // one click, and whatever program that click lands on is the one.
        private void StartPick()
        {
            if (_mode != Mode.Idle || !_macro.IsAutoClick || RecordingBlocked()) return;
            if (!EnsureRecoveryCopy()) return;
            if (!EnsureSlotSaved(_sel)) return;
            _surface = RenderSurface.Desktop();
            if (!_recorder.StartDesktop())
            {
                SetStatus("Não consegui capturar o mouse", _theme.Danger);
                return;
            }
            _pickingApp = true;
            _recording = true;
            UpdateRunControls();
            SetStatus("Clique no jogo", _theme.Warning);
            bool keyLive = _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord) && _settings.RecordKey != null && _settings.RecordKey.IsBound;
            lblInfo.Text = "Um clique na janela onde o autoclique vai rodar" +
                (keyLive ? ", ou " + _settings.RecordKey.Display() + " com ela na frente." : ".");
            btnPlay.Enabled = false;
            SyncKindUi();   // the window tile becomes "Cancelar"
            RefreshSlots();
            if (_settings.CompactOnPlay) EnterCompact();
            UpdateCompact();
        }

        private void FinishPick()
        {
            _pickingApp = false;
            var app = _recorder.DominantApp();
            string ownExe = Path.GetFileName(Application.ExecutablePath);
            bool bound = app != null && app.Exe.Length > 0 &&
                         !string.Equals(Path.GetFileName(app.Exe), ownExe, StringComparison.OrdinalIgnoreCase);
            if (!bound)
            {
                // Cancelled, or the click fell on this window: nothing changes.
                SetStatus("Pronto", _theme.Text);
                lblInfo.Text = "";
            }
            else
            {
                _macro.AppProcess = Path.GetFileName(app.Exe).ToLowerInvariant();
                _macro.AppExe = app.Exe;
                _macro.AppName = FriendlyAppName(app.Title, app.Exe);
                MacroLibrary.StoreIcon(_macro.AppProcess, app.Exe);
                bool saved = AutoSave();
                if (saved)
                {
                    // A fresh auto-clicker takes the game's name once it has one.
                    if (GenericAutoName(_macro.Name) && !string.IsNullOrEmpty(_macroPath))
                    {
                        try
                        {
                            NameAutoAfterGame();
                        }
                        catch (Exception ex)
                        {
                            SetStatus("Autoclique salvo", _theme.Warning);
                            lblInfo.Text = "Foi salvo, mas não consegui renomear: " + ex.Message;
                            saved = false;
                        }
                    }
                    if (saved)
                    {
                        SetStatus("Pronto", _theme.Text);
                        lblInfo.Text = "";
                    }
                }
            }
            RefreshAll();   // bound, saved and maybe renamed: Detalhes and the header follow
            UpdateCompact();
            // The window shrank to leave the game visible for the click; the
            // settings live in the big window, so it comes back on its own.
            if (_compact) ExitCompact();
        }

        // "Autoclique", "Autoclique 2": the name it got before knowing its game.
        // The auto-clicker in the slot takes the game's name ("Autoclique Roblox").
        // Keep the saved file's name and source together, even under a lock.
        private void NameAutoAfterGame()
        {
            Macro saved;
            var renamedTo = MacroLibrary.Rename(_macroPath, "Autoclique " + _macro.AppName, out saved);
            if (AfterRenameForTests != null) AfterRenameForTests(renamedTo);
            LoadSavedInto(Sel, renamedTo, saved);
            PersistSlots();
        }

        private static bool GenericAutoName(string name)
        {
            if (name == "Autoclique") return true;
            if (name == null || !name.StartsWith("Autoclique ")) return false;
            foreach (var ch in name.Substring(11)) if (!char.IsDigit(ch)) return false;
            return name.Length > 11;
        }

        // From the picker's footer: an auto-clicker in this slot, saved at
        // once, then the window it belongs to.
        private void NewAutoClick()
        {
            if (_cameraBusy) return;
            CancelCamera(null);
            if (_mode != Mode.Idle) return;
            if (!EnsureSlotSaved(_sel)) return;
            var m = Macro.NewAutoClick();
            string conflict;
            if (!CanUseInSlot(_sel, m, "", out conflict))
            {
                SetStatus("Os dois não rodam juntos", _theme.Warning);
                lblInfo.Text = conflict;
                return;
            }
            Sel.Macro = m;
            Sel.Path = "";
            ResetSlotRuntime(Sel);
            _newName = null;
            bool saved = AutoSave();
            bool persisted = PersistSlots();
            RefreshAll();
            if (saved && persisted)
            {
                SetStatus("Pronto", _theme.Text);
                lblInfo.Text = "";
            }
        }

        // A snapshot of the selected macro under another name; the slot
        // keeps what it has. The way to keep a version before changing it.
        private void SaveCopy()
        {
            if (_mode != Mode.Idle) return;
            // Nothing running, as before 3.0: the name is typed with the keys
            // released, and a key of the other slot's macro cannot fire there.
            if (DialogBlockedByRun()) return;
            if (_macro.IsEmpty)
            {
                SetStatus("Nada para duplicar", _theme.Warning);
                lblInfo.Text = "Grave um macro primeiro.";
                return;
            }
            // A flow in the slot: the copy is of the flow (the same macros),
            // on the Fluxos page; a copy of its main macro alone, named after
            // the flow, said the wrong thing.
            bool flow = Sel.HasFlow;
            bool recovered = !flow && _macro.IsRecovered;
            string suggested;
            try
            {
                string stem = MacroName(Sel) + " cópia";
                suggested = flow ? FlowLibrary.UniqueName(stem, null) : MacroLibrary.UniqueName(stem, null);
            }
            catch (Exception ex)
            {
                SetStatus("Não consegui salvar a cópia", _theme.Danger);
                lblInfo.Text = ex.Message;
                return;
            }
            int c = Ask(new ChoiceSpec
            {
                Context = "Controle",
                Title = flow ? "Duplicar este fluxo?" : recovered ? "Guardar uma cópia do backup?" : "Duplicar este macro?",
                ObjectName = MacroName(Sel),
                ObjectIcon = flow ? Icons.Flow : Icons.Play,
                Message = flow ? "A cópia fica em **Fluxos**, com o nome abaixo, e usa os mesmos macros. Este continua igual."
                               : recovered ? "Este é o backup do macro. A cópia entra no lugar dele e fica na **Biblioteca**. O backup continua intacto."
                               : "A cópia fica na **Biblioteca**, com o nome abaixo. Este continua igual.",
                Buttons = new[] { "Cancelar", "Duplicar" },
                Roles = new[] { ButtonRole.Ghost, ButtonRole.Accent },
                ButtonIcons = new[] { "", Icons.Copy },
                Icon = Icons.Copy,
                TextValue = suggested,
                Placeholder = "Nome da cópia"
            });
            if (c != 1) return;
            if (flow)
            {
                try
                {
                    var f = Flow.Load(Sel.FlowPath);
                    if (f == null) throw new IOException("O fluxo do Controle não pôde ser lido.");
                    var name = _askValue.Trim().Length == 0 ? suggested : _askValue;
                    var made = FlowLibrary.Save(f, name);
                    SetStatus("Cópia salva", _theme.Text);
                    lblInfo.Text = "\"" + ShortName(Path.GetFileNameWithoutExtension(made)) + "\" está em Fluxos.";
                }
                catch (Exception ex)
                {
                    SetStatus("Não consegui salvar a cópia", _theme.Danger);
                    lblInfo.Text = ex.Message;
                }
                return;
            }
            try
            {
                var name = _askValue.Trim().Length == 0 ? suggested : _askValue;
                var copy = _macro.Clone();
                var made = recovered ? MacroLibrary.SaveRecovered(copy, name, Sel.Path) : MacroLibrary.Save(copy, name);
                if (Sel.Dirty || recovered)
                {
                    // When the original path is unwritable, the copy is not
                    // merely a snapshot: make that complete file the active
                    // macro so navigation is no longer trapped behind the
                    // failed save and the in-memory changes remain protected.
                    LoadSavedInto(Sel, made, copy);
                    bool persisted = PersistSlots();
                    RefreshAll();   // the card, the slot line and Detalhes name the copy now
                    if (!persisted) return;
                    SetStatus("Alteração preservada", _theme.Text);
                    lblInfo.Text = "A cópia \"" + ShortName(Path.GetFileNameWithoutExtension(made)) + "\" agora está aqui.";
                }
                else
                {
                    SetStatus("Cópia salva", _theme.Text);
                    lblInfo.Text = "\"" + ShortName(Path.GetFileNameWithoutExtension(made)) + "\" está na Biblioteca.";
                }
            }
            catch (Exception ex)
            {
                SetStatus("Não consegui salvar", _theme.Danger);
                lblInfo.Text = ex.Message;
            }
        }

        private int Ask(string title, string message, string[] buttons, ButtonRole[] roles)
        {
            return Ask(title, message, buttons, roles, null, null);
        }

        private int Ask(string title, string message, string[] buttons, ButtonRole[] roles, string text, string placeholder)
        {
            return Ask(new ChoiceSpec { Title = title, Message = message, Buttons = buttons, Roles = roles, TextValue = text, Placeholder = placeholder });
        }

        // A question in the app's own chrome. Hotkeys are ignored while it
        // is up; what was typed, if anything, lands in _askValue.
        private int Ask(ChoiceSpec spec)
        {
            string text = spec.TextValue;
            // Windows shutting down: nothing is asked; the answer is the one
            // of a box closed without choosing.
            if (_leaving) { _askValue = ""; return -1; }
            picker.Close();
            _dialogOpen = true;
            // A registered hotkey is swallowed by Windows everywhere. With a
            // name to type and nothing running, release them so a key such as
            // a letter or Space can be typed; they come back right after.
            bool freeKeys = text != null && RunningCount == 0 && !_recording && _hotkeys != null;
            if (freeKeys) _hotkeys.UnregisterAll();
            try
            {
                using (var f = new ChoiceForm(_theme, _settings, spec))
                {
                    f.PlaceOver(this);
                    f.ShowDialog(this);
                    _askValue = f.Value ?? "";
                    return f.Choice;
                }
            }
            catch (Exception ex)
            {
                _askValue = "";
                SetStatus("Não consegui abrir", _theme.Danger);
                lblInfo.Text = ex.Message;
                return -1;
            }
            finally
            {
                _dialogOpen = false;
                // On a page the keys stay released until it closes.
                if (freeKeys && !OnPage) RegisterHotkeys();
            }
        }

        // A dialog of Windows' own (saving a file) over the main window keeps
        // the rules of Ask: the keys are ignored while it is up and, with
        // nothing running, released so a name can be typed in it.
        private T WithModal<T>(Func<T> show)
        {
            if (_leaving) return default(T);   // as Ask: nothing goes up while Windows shuts down
            picker.Close();
            _dialogOpen = true;
            bool freeKeys = RunningCount == 0 && !_recording && _hotkeys != null;
            if (freeKeys) _hotkeys.UnregisterAll();
            try { return show(); }
            finally
            {
                _dialogOpen = false;
                if (freeKeys && !OnPage) RegisterHotkeys();
            }
        }

        private void StartRecording() { StartRecording(null); }

        // `probe`: BlueStacks' answer, read off the window's thread (null: not
        // asked yet; for an emulator recording, asking comes first).
        private void StartRecording(EmuProbe probe)
        {
            CloseVisualGuide();
            if (_cameraBusy) { CancelCamera("Calibração cancelada"); return; }
            CancelCamera("Nova gravação");
            // The list fills the selected slot, the one about to record: a
            // pick made after this would land on a slot that is busy.
            picker.Close();
            if (RecordingBlocked()) return;
            // The keyboard's temporary adjustment controls must be gone
            // before the recorder installs hooks or accepts the first input.
            EndAdjustKeysOverlay();
            ResetRecordingReference();
            _recorder.PrepareGameBeforeRecording = Desktop && _settings.ReferenceOnRecord;
            bool ok;
            if (Desktop)
            {
                _surface = RenderSurface.Desktop();
                // 3.4: a recording is of one game window. Started by its key
                // in the game, that window; from here, the first click chooses.
                IntPtr front = !_recordByKey ? IntPtr.Zero
                             : Recorder.ForegroundForTests != null ? Recorder.ForegroundForTests() : Native.GetForegroundWindow();
                ok = _recorder.StartDesktop(front, true);
            }
            else
            {
                if (probe == null) { BeginRecordProbe(); return; }
                if (probe.Adb == null || _adb == null)
                {
                    SetStatus("BlueStacks não encontrado", _theme.Warning);
                    lblInfo.Text = (Adb.LastLocateReason ?? AdbMissingInfo) +
                                   (HeldForFlow(_sel) && !_flowRecord.Target.KindFromSlot
                                       ? " Este fluxo é do emulador; instale ou conserte o BlueStacks antes de gravar."
                                       : " Ou troque para Tela do PC.");
                    return;
                }
                _surface = probe.Surface;
                if (_surface == null)
                {
                    // Closed, or open without a usable ADB: each gets its own
                    // instruction instead of one guess covering both.
                    if (!probe.Running)
                    {
                        SetStatus("BlueStacks fechado", _theme.Warning);
                        lblInfo.Text = HeldForFlow(_sel) && !_flowRecord.Target.KindFromSlot
                            ? "Abra o BlueStacks e o jogo para gravar este macro do fluxo."
                            : "Abra o BlueStacks e o jogo, ou troque para Tela do PC.";
                    }
                    else
                    {
                        SetStatus(probe.Problem ?? "Emulador não responde", _theme.Warning);
                        lblInfo.Text = probe.Error ?? "O BlueStacks não respondeu. Tente de novo em alguns segundos.";
                    }
                    return;
                }
                if (_surface.Minimized)
                {
                    SetStatus("BlueStacks minimizado", _theme.Warning);
                    lblInfo.Text = "Restaure a janela do emulador para gravar.";
                    return;
                }
                ok = _recorder.Start(_surface, true);
            }
            if (!ok)
            {
                SetStatus("Não consegui capturar o mouse e o teclado", _theme.Danger);
                return;
            }

            _recording = true;
            UpdateRunControls();
            _cycles = 0;                 // a new recording retires the last run's tally
            _elapsed = TimeSpan.Zero;
            Sel.Ended = Sel.EndedBadly = false;
            Sel.EndedStatus = Sel.EndedInfo = "";
            // 3.5.8: and how a flow's last run ended (the strip and the window's way back).
            foreach (var s in _slots) if (!s.Running) s.LastResult = null;
            _lastFlowSession = null;
            _lastFlowSessionIndex = -1;
            _flowStartContext = false;
            _resultPending = false;
            // Says out loud which macro is about to be replaced: with two
            // loaded, pressing the key on the wrong one is an easy mistake.
            bool over = _macro.HasContent && !_recordAsNew;
            _recordInfoPrefix = over ? "Vai substituir \"" + ShortName(MacroName(Sel)) + "\". " : _recordAsNew ? "Novo macro. " : "";
            _recordInfoPrefixUntil = Environment.TickCount + 6000;
            btnRecord.Caption = "Parar gravação";
            btnRecord.Icon = Icons.Stop;
            btnRecord.Role = ButtonRole.Danger;
            btnPlay.Enabled = false;
            if (_settings.CompactOnPlay) EnterCompact();
            ResizeCompact();
            BeginRecordingKeys();
            QueueRecordingReference();
            RefreshRecordingLine();
        }

        private void OnRecordCount(int n)
        {
            if (_mode != Mode.Recording) return;
            if (_pickingApp) { if (n >= 1) StopRecording(); return; }   // one click is all it takes
            RefreshRecordingLine();
        }

        // A failed save of a separate recording never leaves a dirty take
        // attached to the previous macro. Prefer a portable recovery file;
        // when even that is impossible the same draft guard as Passos applies.
        private void KeepUnsavedTake(Macro take, string reason)
        {
            if (string.IsNullOrEmpty(take.Name)) take.Name = "Nova gravação";
            try
            {
                bool library;
                string path = MacroLibrary.SaveStepDraft(take, out library);
                SetStatus("Gravação guardada à parte", _theme.Warning);
                lblInfo.Text = (library ? "Cópia na Biblioteca: " + Path.GetFileNameWithoutExtension(path)
                    : "Para recuperar a gravação, importe este rascunho na Biblioteca: " + path) + ". " + reason;
            }
            catch (Exception)
            {
                _stepDraft = take;
                SetStatus("Gravação ainda não salva", _theme.Danger);
                lblInfo.Text = "A gravação está na memória. Ao gravar de novo ou sair, escolha Salvar cópia. " + reason;
            }
        }

        private void StopRecording()
        {
            CancelRecordingReferenceTimer();
            // Keep the mode that actually produced this take. Re-record-as-new
            // replaces Sel.Macro below, whose constructor defaults to emulator;
            // consulting Desktop after that would mislabel real screen pixels.
            bool recordedDesktop = Desktop;
            var steps = _recorder.Stop();
            var recordedApp = recordedDesktop ? _recorder.DominantApp() : null;
            _recording = false;
            EndRecordingKeys();
            ResizeCompact();
            UpdateRunControls();
            // Stays compact on purpose, like the end of a run: the strip can
            // start the macro again and the arrow goes back to the window.
            btnRecord.Caption = "Gravar";
            btnRecord.Icon = Icons.Record;
            btnRecord.Role = ButtonRole.DangerOutline;
            btnPlay.Enabled = true;

            if (_pickingApp) { AbandonMacroFrames(); FinishPick(); return; }

            // A desktop take keeps what landed in the game's window, in one
            // coordinate system (Recorder.KeepOnWindow): a click on the taskbar,
            // on another program or window, or on the title bar is left out, and
            // clicks made while the window sat elsewhere are moved onto the same
            // area. Nothing goes in silence: the note says how many were left out.
            int ignoredClicks = 0;
            if (recordedDesktop && recordedApp != null && _recorder.MostlyOnProgram(recordedApp.CandidateExe))
            {
                Rectangle area;
                bool hasArea;
                steps = _recorder.KeepOnWindow(recordedApp.CandidateExe, recordedApp.WindowHandle,
                                               out area, out hasArea, out ignoredClicks);
                recordedApp.Exe = recordedApp.CandidateExe;
                recordedApp.HasClientRect = hasArea;
                if (hasArea)
                {
                    recordedApp.ClientLeft = area.Left;
                    recordedApp.ClientTop = area.Top;
                    recordedApp.ClientWidth = area.Width;
                    recordedApp.ClientHeight = area.Height;
                }
            }

            // A take is never thrown away whole. 2.7 saved every recording;
            // 2.8 discarded it for one click on the taskbar or a window moved.
            // Each click carries the window's area at that moment, so the
            // state of the window when recording stops no longer matters.
            string takeApp = recordedDesktop && recordedApp != null
                ? Ellipsize(FriendlyAppName(recordedApp.Title, recordedApp.Exe), lblInfo.Font, Px(110)) : "";
            string takeNote = IgnoredClicksNote(ignoredClicks, takeApp);

            if (steps.Count == 0)
            {
                AbandonMacroFrames();
                _recordAsNew = _recordFresh = false;
                bool timingProblem = !string.IsNullOrEmpty(_recorder.BuildProblem);
                SetStatus(timingProblem ? "Gravação não salva" : "Nada gravado", _theme.Warning);
                lblInfo.Text = timingProblem ? _recorder.BuildProblem + " O macro anterior foi preservado."
                             : !recordedDesktop ? "Nenhum clique ou tecla no emulador."
                             : ignoredClicks > 0 ? AllClicksIgnoredInfo(ignoredClicks, takeApp)
                             : "Nenhum clique ou tecla no jogo.";
                if (timingProblem && _tips != null) _tips.SetToolTip(lblInfo, lblInfo.Text);
            }
            else
            {
                // 3.5.4: what "Gravar de novo" gives the slot back (held before the take).
                string pathBefore = Sel.Path ?? "";
                string flowBefore = Sel.HasFlow ? Sel.FlowPath : null;
                // 3.5: a take into the slot lent for a flow's new macro (known
                // now: a new name after the save puts another object there).
                var forFlow = HeldForFlow(_sel) ? _flowRecord : null;
                // A macro that flows use: the take goes to all of them, or
                // becomes a copy (a flow in this slot moves to the copy).
                string copyOfName = null, flowToMove = null;
                bool keepSelection = false;
                string protectReason = null;
                if (!_recordAsNew && _macro.HasContent && !string.IsNullOrEmpty(_macroPath))
                {
                    string choice = "cancel";
                    try
                    {
                        _macro.CheckSource(_macroPath);
                        choice = AskSharedSave(Sel, "Nova gravação");
                        _macro.CheckSource(_macroPath);
                    }
                    catch (Exception ex) { choice = "cancel"; protectReason = ex.Message; }
                    if (choice != "both")
                    {
                        copyOfName = Path.GetFileNameWithoutExtension(_macroPath);
                        if (choice == "cancel") keepSelection = true;
                        else if (Sel.HasFlow) flowToMove = Sel.FlowPath;
                        _recordAsNew = true;
                    }
                }
                // A new take stays separate until its own file is durable.
                // Never overwrite the only good copy when its backup failed.
                bool another = _recordFresh;
                bool savedAsNewBecauseBackupFailed = !_recordAsNew && _macro.HasContent &&
                    !string.IsNullOrEmpty(_macroPath) && !MacroLibrary.BackupCopy(_macroPath);
                bool separate = _recordAsNew || savedAsNewBecauseBackupFailed;
                var take = !separate ? _macro : another ? new Macro() :
                    new Macro { Speed = _macro.Speed, LoopMode = _macro.LoopMode, MaxMinutes = _macro.MaxMinutes };
                _recordAsNew = _recordFresh = false;
                take.Steps = steps;
                // A new take may start from another camera pose. Never carry an
                // earlier reference/calibration across a re-recording.
                take.Camera = null;
                take.VisualReference = null;
                take.FrameRecordingId = "";
                take.Resolution = _surface.ResolutionLabel;
                take.Target = recordedDesktop ? "desktop" : "emulator";
                take.CoordinateMode = "screen";
                take.WindowLeft = take.WindowTop = take.WindowWidth = take.WindowHeight = 0;
                // Attach the program the clicks landed on, so this macro only
                // ever runs there. The name is the window title trimmed of the
                // usual decoration; the icon is kept in the library.
                take.AppName = ""; take.AppProcess = ""; take.AppExe = "";
                if (recordedDesktop)
                {
                    var app = recordedApp;
                    if (app != null && app.Exe.Length > 0)
                    {
                        take.AppProcess = Path.GetFileName(app.Exe).ToLowerInvariant();
                        take.AppExe = app.Exe;
                        take.AppName = FriendlyAppName(app.Title, app.Exe);
                        MacroLibrary.StoreIcon(take.AppProcess, app.Exe);
                        var clientBounds = new Rectangle(app.ClientLeft, app.ClientTop,
                            app.ClientWidth, app.ClientHeight);
                        if (app.HasClientRect && StepsFitRectangle(steps, clientBounds))
                        {
                            // New recordings use the drawable client area. It
                            // excludes Win10/11 title bars and invisible resize
                            // borders, so the same game pixels remain aligned.
                            take.CoordinateMode = "client";
                            take.WindowLeft = clientBounds.Left;
                            take.WindowTop = clientBounds.Top;
                            take.WindowWidth = clientBounds.Width;
                            take.WindowHeight = clientBounds.Height;
                            RemoveUnsafeTracePoints(steps, clientBounds);
                        }
                        else if (app.HasWindowRect && app.WindowWidth > 0 && app.WindowHeight > 0 &&
                                 StepsFitRectangle(steps, new Rectangle(app.WindowLeft, app.WindowTop,
                                     app.WindowWidth, app.WindowHeight)))
                        {
                            // Compatibility fallback for unusual windows whose
                            // client area cannot be queried. Existing "window"
                            // files keep this exact outer-frame interpretation.
                            take.CoordinateMode = "window";
                            take.WindowLeft = app.WindowLeft;
                            take.WindowTop = app.WindowTop;
                            take.WindowWidth = app.WindowWidth;
                            take.WindowHeight = app.WindowHeight;
                        }
                    }
                }
                take.VisualReference = RecordingReferenceFor(take, _recordingReference);
                if (take.VisualReference == null) AbandonMacroFrames();
                if (_recordingReference != null && take.VisualReference == null)
                    takeNote += " A foto inicial não foi anexada porque o vínculo ou o tamanho do jogo mudou; guarde uma nova referência.";
                bool fresh = (separate || string.IsNullOrEmpty(_macroPath)) && copyOfName == null;
                if (separate)
                {
                    _newName = null;
                    string name = savedAsNewBecauseBackupFailed ? MacroName(Sel) + " nova gravação"
                        : another || _macro.IsAutoClick ? null : copyOfName ?? MacroName(Sel);
                    string made;
                    try { made = MacroLibrary.Save(take, name ?? MacroLibrary.Suggest(take)); }
                    catch (Exception ex)
                    {
                        AbandonMacroFrames();
                        KeepUnsavedTake(take, ex.Message);
                        RefreshAll();
                        UpdateCompact();
                        return;
                    }
                    if (keepSelection || flowToMove != null)
                    {
                        // Do not detach the old selection to attempt a relink.
                        // A failed or declined change leaves both items intact.
                        FinishMacroFrames(take, made);
                        if (keepSelection)
                        {
                            SetStatus("Gravação guardada à parte", _theme.Warning);
                            lblInfo.Text = "Cópia na Biblioteca: " + Path.GetFileNameWithoutExtension(made) +
                                ". O macro daqui e os fluxos não mudaram." + (protectReason == null ? "" : " " + protectReason);
                        }
                        else if (MoveFlowToCopy(Sel, flowToMove, made) && PersistSlots())
                        {
                            SetStatus("Pronto", _theme.Text);
                            lblInfo.Text = SavedTakeInfo(ShortName(MacroName(Sel)), _macro.ContentLabel, false, takeNote);
                        }
                        RefreshAll();
                        UpdateCompact();
                        return;
                    }
                    RememberSlotMacro(Sel);
                    DropFlow(Sel);
                    Sel.Macro = take;
                    Sel.Path = made;
                    Sel.Dirty = false;
                    ResetSlotRuntime(Sel);
                }
                if (forFlow != null) { _newName = forFlow.Name; forFlow.Finishing = true; }
                try
                {
                    bool saved = separate ? PersistSlots() : AutoSave();
                    // The steps and embedded photo are durable before the
                    // optional gallery. A new name can still move this file.
                    if (!Sel.Dirty && (!fresh || !saved)) FinishMacroFrames(_macro, _macroPath);
                    if (forFlow != null && TakeSavedForTests != null) TakeSavedForTests();
                    // 3.5: a take for a flow that was not saved stays in the slot,
                    // unsaved; one saved (only the settings failed) goes on.
                    if (!saved && forFlow != null && (Sel.Dirty || string.IsNullOrEmpty(Sel.Path)))
                    {
                        DropFlowTake(forFlow);
                        forFlow = null;
                    }
                    if (!saved && forFlow == null)
                    {
                        RefreshAll();
                        UpdateCompact();
                        return;
                    }
                    SetStatus(savedAsNewBecauseBackupFailed ? "Salvo como novo" : "Pronto",
                              savedAsNewBecauseBackupFailed ? _theme.Warning : _theme.Text);
                    lblInfo.Text = steps.Count + (steps.Count == 1 ? " passo gravado" : " passos gravados") + " · " + _macro.TargetLabel;
                    RefreshAll();
                    UpdateCompact();
                    // A failed rename has already put its own explanation there.
                    bool again = false;
                    bool renameFailed = fresh && !AskNameForNew(out again);
                    if (again)
                    {
                        AbandonMacroFrames();
                        Retake(pathBefore, forFlow, recordedDesktop, flowBefore, another);
                        return;
                    }
                    if (fresh) FinishMacroFrames(_macro, _macroPath);
                    if (!renameFailed)
                    {
                        // Clicks left out of the take are more news than the
                        // library's name for it, so they win the two lines.
                        lblInfo.Text = SavedTakeInfo(ShortName(MacroName(Sel)), _macro.ContentLabel,
                                                     savedAsNewBecauseBackupFailed, takeNote);
                    }
                    // 3.5: a macro recorded for a flow goes to its part of the
                    // flow now, with the name it was given, and the slot and the
                    // Fluxos page come back (a refused name is said there too).
                    if (forFlow != null && ReferenceEquals(_flowRecord, forFlow))
                    {
                        UpdateCompact();
                        FinishFlowRecord(forFlow, renameFailed ? lblInfo.Text : null);
                        return;
                    }
                }
                finally
                {
                    AbandonMacroFrames();
                    // 3.5: whatever happened on the way (an exception), the wait
                    // for a flow's macro never stays "finishing": it ends, with
                    // the take kept in the slot and the flow as it was.
                    if (forFlow != null && forFlow.Finishing) DropFlowTake(forFlow, false);
                }
            }
            // All of it: the take can have filled an empty slot, which turns on
            // Detalhes' actions and the header's Remover (the partial refresh
            // left them as they were before the take).
            RefreshAll();   // the chip follows the program just recorded on
            UpdateCompact();
        }

        // ------------------------------------------------------------------
        // Playback

        private void WirePlayer()
        {
            for (int i = 0; i < _slots.Length; i++) WireSlot(i);
        }

        // Each slot reports on itself. The big cards only follow the selected
        // one; the rows and the strip always show both.
        private void WireSlot(int index)
        {
            var player = _slots[index].Player;
            // 3.4: a macro never presses the app's own keys, and the keyboard
            // on the screen shows what it presses.
            player.AppKeyFilter = IsAppKey;
            player.KeyChanged += delegate(Step key, bool down, bool pause) { SafeInvoke(delegate { OnPlayKey(index, key, down, pause); }); };
            player.ButtonChanged += delegate(bool right, bool down) { SafeInvoke(delegate { OnPlayButton(index, right, down); }); };
            player.PauseDetail = delegate { return _slots[index].PauseWhy; };
            // "Passo 5: não achei o botão; pulei o clique." The info line
            // holds it a few seconds over the run's own line.
            player.Notice += delegate(string text)
            {
                var slot = _slots[index];
                SafeInvoke(delegate
                {
                    if (slot == Sel && slot.Running) lblInfo.Text = text;
                    LogLine(slot, text);
                });
            };
            player.StateChanged += delegate(PlayerState st, string msg)
            {
                var slot = _slots[index];
                // Read now, on the player's thread, right after the health
                // check that caused the pause wrote it.
                string why = st == PlayerState.Paused ? slot.PauseWhy : "";
                SafeInvoke(delegate
                {
                    slot.State = st;
                    slot.Status = !string.IsNullOrEmpty(why) ? why : msg;
                    msg = slot.Status;
                    if (slot == Sel) SetStatus(msg, StatusColorFor(Mode.Playing, st));
                    RefreshSlots();
                    UpdateCompact();
                });
            };
            player.Progress += delegate(int cycles, TimeSpan elapsed)
            {
                var slot = _slots[index];
                SafeInvoke(delegate
                {
                    slot.Cycles = cycles;
                    slot.Elapsed = elapsed;
                    if (slot == Sel)
                    {
                        ShowRunLine(slot);
                        UpdateSpeedWarning();
                    }
                    RefreshSlots();
                    UpdateCompact();
                });
            };
            player.Finished += delegate(string reason)
            {
                var slot = _slots[index];
                SafeInvoke(delegate
                {
                    slot.Running = false;
                    slot.State = PlayerState.Idle;
                    slot.RunId++;
                    if (slot.Pinned != null) { slot.Pinned.Unpin(); slot.Pinned = null; }
                    slot.Freeze.Reset();
                    slot.FreezeRecoverTries = slot.AnchorRecoverTries = 0;
                    slot.FreezeRecovering = slot.AnchorRecovering = false;
                    slot.AnchorRecoverCycle = -1;
                    if (slot.Anchors != null) { LogAnchors(slot, "fim da rodada"); slot.Anchors = null; }
                    slot.Player.Anchors = null;
                    // A stop the app itself decided on says why; the player's
                    // own "Parado" would otherwise erase the explanation.
                    string mine = slot.StopReason, mineInfo = slot.StopInfo;
                    slot.StopReason = ""; slot.StopInfo = "";
                    slot.Status = mine.Length > 0 ? mine : reason;
                    // The player's headline is short on purpose; what happened
                    // in full lives in its detail, which belongs on the info line.
                    string detail = slot.Player.LastDetail ?? "";
                    slot.Ended = true;
                    slot.EndedStatus = slot.Status;
                    slot.EndedBadly = mine.Length > 0 || detail.Length > 0;
                    slot.EndedInfo = mineInfo.Length > 0 ? mineInfo : detail;
                    // Stays compact on purpose: the strip offers "run again" and
                    // "back to the window", so a pause does not cost the layout.
                    if (slot == Sel)
                    {
                        btnPlay.Caption = slot.HasFlow ? "Rodar fluxo" : "Rodar";   // 3.5.8
                        btnPlay.Icon = Icons.Play;
                        btnPlay.Role = ButtonRole.Accent;
                        SetStatus(slot.Status, mine.Length > 0 || detail.Length > 0 ? _theme.Warning : _theme.Text);
                        lblInfo.Text = mineInfo.Length > 0 ? mineInfo : detail;   // ("": the card says how it went)
                    }
                    if (_stoppingAll && RunningCount == 0)
                    {
                        _stoppingAll = false;
                        if (slot != Sel) SetStatus("Tudo parado", _theme.Text);
                    }
                    SyncClockTimer();
                    RefreshSlots();
                    UpdateRunControls();
                    UpdateCompact();
                    SyncCaptureExclusion();
                    SyncKeysOverlay();
                    SyncKeepAwake();
                    OnFlowRunFinished(slot, slot.Status, slot.HasFlow, mineInfo.Length > 0 ? mineInfo : detail);
                });
            };
            // 3.5: the macro the flow went to (or back to), on the run line.
            player.FlowNodeChanged += delegate(FlowRunNode n)
            {
                var slot = _slots[index];
                SafeInvoke(delegate
                {
                    if (!slot.Running) return;
                    slot.NodeNote = NodeWords(n);
                    if (slot.Track != null) { slot.Track.Node(n, Environment.TickCount); UpdateCompact(); }   // 3.5.8
                    if (slot == Sel) ShowRunLine(slot);
                });
            };
            // 3.5.8: what runs now in a flow (its box's macro, an answer, or nothing).
            player.FlowStack += delegate(int top, int[] under)
            {
                var slot = _slots[index];
                SafeInvoke(delegate
                {
                    if (!slot.Running || slot.Track == null) return;
                    slot.Track.Stack(top);
                    UpdateCompact();
                });
            };
            player.FlowDetected += delegate(FlowRunReaction r)
            {
                var slot = _slots[index];
                int generation = slot.RunId;
                SafeInvoke(delegate
                {
                    if (!slot.Running || slot.Track == null || slot.RunId != generation) return;
                    slot.Track.Detected(r);
                    UpdateCompact();
                });
            };
            // A flow's reaction acted: said on the info line and in the day's log
            // (a rehearsal says it on its own bar).
            player.FlowActed += delegate(FlowRunReaction r, string what)
            {
                if (what != "fez") return;
                var slot = _slots[index];
                int generation = slot.RunId;
                SafeInvoke(delegate
                {
                    if (slot.RunId != generation) return;
                    if (_activeRehearsal != null && _activeRehearsal.SlotIndex == Array.IndexOf(_slots, slot)) return;
                    if (slot.Track != null && slot.Running) { slot.Track.Acted(r, Environment.TickCount); UpdateCompact(); }   // 3.5.8
                    string text = RunName(r) + " apareceu: " + (string.IsNullOrEmpty(r.DoSay) ? "agiu" : r.DoSay) + ThenWords(r, slot.Macro != null ? slot.Macro.Name : "");
                    if (slot == Sel && slot.Running) lblInfo.Text = text;
                    LogLine(slot, text);
                });
            };
        }

        // 3.5: where a flow is, for the run line: nothing in its main.
        internal static string NodeWords(FlowRunNode n)
        {
            if (n == null || (n.Parent == null && n.Id.Length == 0)) return "";
            return n.Watch ? "esperando a próxima tela" : "no " + n.Name;
        }

        // 3.5: a reaction as the info line and the log name it: with the
        // macro of its branch ("Luta do boss · Derrota").
        internal static string RunName(FlowRunReaction r)
        {
            return (string.IsNullOrEmpty(r.NodeName) ? "" : r.NodeName + " · ") + r.Name;
        }

        // What came after it, in the few words of the info line, with the
        // macro's name; one that counts in any stage goes on with whatever ran.
        internal static string ThenWords(FlowRunReaction r, string mainName)
        {
            if (string.IsNullOrEmpty(mainName)) mainName = "a etapa 1";
            if (r.Then == "switch" && r.Next != null) return r.Next.Watch ? " · espera a próxima tela" : " · vai para " + r.Next.Name;
            if (r.Then == "back") return " · volta para " + (r.BackTo != null ? r.BackTo.Name : mainName);
            if (r.Then == "stop") return " · o fluxo termina";
            string here = r.Everywhere ? "o que estava rodando" : !string.IsNullOrEmpty(r.NodeName) ? r.NodeName : mainName;
            if (r.Then == "restart") return " · " + here + " volta ao primeiro passo";
            return r.InWatch && !r.Everywhere ? " · continua esperando" : " · " + here + " segue de onde parou";
        }

        private void SafeInvoke(Action a)
        {
            TryPost(a);
        }

        // Queues `a` on the UI thread; false when that is impossible (no
        // handle yet, or the window is gone), so a caller holding a flag for
        // the answer can let it go.
        private bool TryPost(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return false;
            try { BeginInvoke(a); return true; }
            catch { return false; }
        }

        private void TogglePlay() { TogglePlay(_sel); }

        private void TogglePlay(int index)
        {
            if (_flowSession == null && index == DisplayedFlowChannel)
            {
                RunDisplayedFlow(StripSlot(index).FlowPath);
                return;
            }
            var slot = _slots[index];
            if (slot.Running) { slot.Player.Stop(); return; }
            // Pressed again while it waits for BlueStacks: it is let go.
            if (_playProbe[index] != 0)
            {
                _playProbe[index] = 0;
                _playProbeMacro[index] = null;
                DropPendingRehearsal(index);
                LetGoOfPageAsk(index);   // 3.5.8: asked from the page, let go too
                slot.Status = "Rodar cancelado";
                if (index == _sel) { SetStatus("Rodar cancelado", _theme.Text); lblInfo.Text = "Nada foi iniciado."; }
                RefreshSlots();
                UpdateRunControls();
                UpdateCompact();
                ReturnLoan(false);
                ReturnFlowSession(false);
                return;
            }
            if (_recording) return;
            // A key that starts a macro brings the window with it. Without
            // this, pressing the first slot's key while the second one runs
            // starts the wrong macro in silence, and the press looks ignored.
            if (index != _sel && TwoSlots) SelectSlot(index);
            StartPlaying(index);
        }

        private void StartPlaying() { StartPlaying(_sel); }

        private void StartPlaying(int index) { StartPlaying(index, false, null); }

        private void StartPlaying(int index, bool shapeAdjusted) { StartPlaying(index, shapeAdjusted, null); }

        // A refusal of Rodar, said where the person is looking. The status
        // card only exists in the main window, and that window is hidden
        // behind the strip while a macro runs: without this, pressing the key
        // or the play button looked like nothing happened at all.
        private void RefusePlay(Slot slot, bool mine, string headline, string detail) { RefusePlay(slot, mine, headline, detail, ""); }

        // 3.5.8: `culprit`: the reaction the refusal is about (the Fluxos page shows it).
        private void RefusePlay(Slot slot, bool mine, string headline, string detail, string culprit)
        {
            slot.RefusedWhy = headline;
            slot.RefusedCulprit = culprit ?? "";
            slot.RefusedDetail = detail ?? "";
            slot.Ended = slot.EndedBadly = false;
            // 3.5.8: the refusal wins the strip: how the last run ended leaves its line
            // (and the window, back from the strip, opens where the refusal is said).
            if (slot.LastResult != null) { slot.LastResult = null; _resultPending = false; }
            slot.Status = headline;
            if (mine)
            {
                SetStatus(headline, _theme.Warning);
                lblInfo.Text = detail;
                // A recording asked on the Fluxos page is refused there (3.3.1).
                if (_page == "fluxos") pageFlows.Notice(headline + ": " + detail, false);
            }
            RefreshSlots();
            UpdateCompact();
            // A slot lent to a recording or a rehearsal that did not start comes back.
            ReturnLoan(false);
            // 3.5.8: asked from the Fluxos page: said there.
            RefusedFromPage(slot, headline, detail, culprit);
            ReturnFlowSession(false);
        }

        // Playback is per slot: the counters, the input channel and the
        // watchdog all belong to that macro, so the two never touch.
        // `shapeAdjusted`: this is the second try, after the game's window was
        // put back into the recorded shape, so the offer is not repeated.
        // `probe`: BlueStacks' answer for an emulator macro, read off the
        // window's thread (null: not asked yet; asking comes first).
        private void StartPlaying(int index, bool shapeAdjusted, EmuProbe probe)
        {
            if (_cameraBusy)
            {
                CancelCamera("Ajuste de câmera cancelado");
                return;
            }
            // Started by a key, the list stayed open over a slot that was
            // running (the other slot's key also selects its slot): a pick
            // then swapped the macro under the player.
            picker.Close();
            var slot = _slots[index];
            bool mine = index == _sel;
            var macro = slot.Macro;
            if (slot.Running || _recording) return;
            if (_editorTestPinned && !macro.IsDesktop && !macro.IsAutoClick)
            {
                RefusePlay(slot, mine, "Teste em andamento", "Aguarde a liberação do emulador e tente novamente.");
                return;
            }
            // A flow in the slot runs as a flow (its main macro is "macro").
            if (slot.HasFlow) { StartFlow(index, shapeAdjusted, probe); return; }
            if (macro.IsRecovered) { RefusePlay(slot, mine, "Macro recuperado", Macro.RecoveryHint); return; }

            try { macro.CheckSource(slot.Path); }
            catch (Exception ex)
            {
                RefusePlay(slot, mine, "Confira o macro", ex.Message);
                return;
            }
            // The play key and the guide's button confirm the same overlay.
            // Close it before requesting a new camera capture.
            if (_preparation != null) { ManualGuideBeforePlay(index, macro); return; }
            if (macro.Camera != null && !CameraBeforePlay(index, macro)) return;

            if (macro.IsEmpty)
            {
                RefusePlay(slot, mine, "Grave algo antes", "Ou abra um macro salvo.");
                return;
            }
            string slotConflict;
            if (!CanUseInSlot(index, macro, slot.Path, out slotConflict))
            {
                RefusePlay(slot, mine, "Os dois não rodam juntos", slotConflict);
                return;
            }
            if (!TwoSlots && !macro.IsAutoClick && macro.IsDesktop != Desktop)
            {
                RefusePlay(slot, mine, "Macro de outro modo",
                    "Este macro é do " + macro.TargetLabel + ". Troque em \"Modo\" ou grave de novo.");
                return;
            }
            bool desktop = macro.IsDesktop;
            if (desktop && macro.HasKeys && !macro.IsBound)
            {
                RefusePlay(slot, mine, "Teclas precisam de uma janela",
                    "Vincule o macro ao jogo antes de rodar teclas. A janela em foco não é uma autorização.");
                return;
            }
            if (!ManualGuideBeforePlay(index, macro)) return;
            Macro playbackMacro = macro;
            Rectangle lockedTargetRect = Rectangle.Empty;
            WindowMappedInput mappedWindowInput = null;
            slot.TargetWindow = IntPtr.Zero;

            IMacroInput input;
            Func<bool> healthy;
            Action recovered = null;
            string pausedMessage;
            int healthInterval;
            string runInstance = null;   // the emulator instance, when several are open
            Adb pinned = null;           // an emulator run keeps the instance its probe aimed at
            int pinPort = 0, pinPid = 0;

            if (desktop)
            {
                var desktopInput = new DesktopInput();
                // A screen macro can take the pointer away from every button.
                // Do not start it unless the one global key that always stops
                // all mouse owners is actually registered with Windows.
                if (_hotkeys == null || !_hotkeys.IsOn(HotkeyManager.IdRecord))
                {
                    RefusePlay(slot, mine, "Tecla de emergência indisponível",
                        "Escolha uma tecla de Gravar livre em Configurações antes de controlar o mouse.");
                    return;
                }
                var vs = SystemInformation.VirtualScreen;
                var now = vs.Width + "x" + vs.Height;
                // Legacy recordings use absolute desktop pixels and therefore
                // still need the layout they were recorded on (a monitor
                // plugged in beside it changes nothing on it). New recordings
                // are relative to the captured game window and can be mapped
                // safely on another monitor/resolution (including Win10/11
                // machines with different scaling).
                if (!macro.IsAutoClick && macro.CoordinateMode != "window" && macro.CoordinateMode != "client" &&
                    !WindowGeometry.RecordedScreenStillThere(macro, vs, Screen.PrimaryScreen.Bounds))
                {
                    RefusePlay(slot, mine, "Tela mudou", ScreenChangedInfo(macro.Resolution, now));
                    return;
                }

                if (!macro.IsBound && !macro.IsAutoClick &&
                    (macro.CoordinateMode == "window" || macro.CoordinateMode == "client"))
                {
                    RefusePlay(slot, mine, "Macro sem janela",
                        "Este macro perdeu a ligação com a janela do jogo. Grave de novo para ele voltar a seguir a janela.");
                    return;
                }

                if (macro.IsBound)
                {
                    // Tied to a program: it runs only while that program's
                    // window is in front. Nothing else ever counts as "fine",
                    // not even this app, so a stray alt-tab cannot let the
                    // macro loose on the wrong window.
                    if (!AppIsRunning(macro))
                    {
                        RefusePlay(slot, mine, "Abra o " + macro.AppName,
                            "Este macro só roda no " + macro.AppName + ", e ele não está aberto.");
                        return;
                    }
                    IntPtr targetWindow;
                    Rectangle targetRectangle;
                    if (!TryResolveTargetWindow(macro, out targetWindow, out targetRectangle))
                    {
                        RefusePlay(slot, mine, "Escolha a janela do jogo",
                            "Há mais de uma janela possível. Deixe o jogo na frente e use a tecla de rodar.");
                        return;
                    }
                    slot.TargetWindow = targetWindow;
                    // The health check reads its own copy: loading another macro into
                    // this slot resets slot.TargetWindow while this run winds down,
                    // and a check racing that saw "window closed" on the new one.
                    IntPtr runWindow = targetWindow;
                    desktopInput.SetTargetWindow(targetWindow);
                    lockedTargetRect = targetRectangle;
                    bool relativeWindow = !macro.IsAutoClick &&
                        (macro.CoordinateMode == "window" || macro.CoordinateMode == "client");
                    Rectangle recordedWindowRect = Rectangle.Empty;
                    Rectangle acceptedWindowRect = Rectangle.Empty;
                    Rectangle pendingWindowRect = Rectangle.Empty;
                    int pendingWindowSamples = 0;
                    long pendingWindowSince = 0;
                    bool changedWhilePressed = false;
                    if (relativeWindow)
                    {
                        if (!TryCoordinateRectangle(targetWindow, macro.CoordinateMode, out lockedTargetRect))
                        {
                            RefusePlay(slot, mine, "Janela indisponível",
                                "Não consegui medir a área segura da janela. Restaure o jogo e tente novamente.");
                            return;
                        }
                        recordedWindowRect = new Rectangle(macro.WindowLeft, macro.WindowTop,
                            macro.WindowWidth, macro.WindowHeight);
                        var geometry = WindowGeometry.Classify(recordedWindowRect, lockedTargetRect);
                        if (!StepsFitRectangle(macro.Steps, recordedWindowRect))
                        {
                            RefusePlay(slot, mine, "Passo fora da janela gravada",
                                "Algum passo está fora da área gravada. Corrija em Editar passos ou grave de novo.");
                            return;
                        }
                        if (!WindowGeometry.CanMap(geometry))
                        {
                            // The app knows the shape this macro needs and can
                            // give it back to the game's window, which is the
                            // whole point of recording relative to it. Asking
                            // the person for a size they never saw was not an
                            // instruction anybody could follow.
                            if (!shapeAdjusted && mine &&
                                OfferToFitWindow(macro, targetWindow, recordedWindowRect, lockedTargetRect))
                            {
                                StartPlaying(index, true);
                                return;
                            }
                            RefusePlay(slot, mine, "Janela noutra forma",
                                "Gravado com a janela em " + recordedWindowRect.Width + "×" + recordedWindowRect.Height +
                                "; agora ela está " + lockedTargetRect.Width + "×" + lockedTargetRect.Height +
                                ". Deixe a janela nessa forma ou grave de novo.");
                            return;
                        }
                        playbackMacro = macro.Clone();
                        RemoveUnsafeTracePoints(playbackMacro.Steps, recordedWindowRect);
                        mappedWindowInput = new WindowMappedInput(desktopInput, recordedWindowRect, lockedTargetRect);
                        acceptedWindowRect = lockedTargetRect;
                    }
                    else if (!macro.IsAutoClick && !MacroFitsRectangle(macro, lockedTargetRect))
                    {
                        // Also a fresh take kept with fixed positions, so the
                        // headline does not call it "old".
                        RefusePlay(slot, mine, "Pontos fora da janela", FixedPointsOutsideInfo);
                        return;
                    }
                    else if (!macro.IsAutoClick)
                    {
                        // Older bound recordings could include the approach
                        // from outside the game. Keep their clicks working,
                        // but never drive that out-of-window trace.
                        playbackMacro = macro.Clone();
                        RemoveUnsafeTracePoints(playbackMacro.Steps, lockedTargetRect);
                    }
                    healthy = delegate
                    {
                        // The window this run started on is gone (closed, the
                        // game restarted). Stop and say so. Moving on to
                        // another window of the same program by itself
                        // resumed clicks nobody asked for: a second Roblox
                        // played by hand, another game with the same
                        // Game.exe, a Chrome opened hours later. Waiting for
                        // the old handle, as before, paused forever.
                        if (TargetGone(runWindow, Native.IsWindow))
                        {
                            StopForGoneTarget(slot, desktopInput);
                            return false;
                        }
                        // Every "no" says why, so the pause headline tells the
                        // truth instead of "left the front" for every cause.
                        var fg = Native.GetForegroundWindow();
                        if (fg == IntPtr.Zero) { slot.PauseWhy = "Pausado: " + macro.AppName + " saiu da frente"; return false; }
                        var root = Native.GetAncestor(fg, Native.GA_ROOT);
                        if (root == IntPtr.Zero) root = fg;
                        if (!WindowMatches(macro, root)) { slot.PauseWhy = "Pausado: " + macro.AppName + " saiu da frente"; return false; }
                        if (root != runWindow) { slot.PauseWhy = "Pausado: outra janela do " + macro.AppName; return false; }
                        if (relativeWindow)
                        {
                            if (changedWhilePressed) return false;
                            Rectangle current;
                            if (!TryCoordinateRectangle(root, macro.CoordinateMode, out current)) { slot.PauseWhy = "Pausado: " + macro.AppName + " minimizado"; return false; }
                            if (!WindowGeometry.CanMap(WindowGeometry.Classify(recordedWindowRect, current))) { slot.PauseWhy = "Pausado: proporção mudou"; return false; }
                            if (current == acceptedWindowRect)
                            {
                                pendingWindowRect = Rectangle.Empty;
                                pendingWindowSamples = 0;
                            }
                            else
                            {
                                // A move between actions pauses briefly and is
                                // adopted only once stable. During a press we
                                // release and stop so a half-finished click or
                                // drag is never replayed automatically.
                                if (desktopInput.ButtonDown)
                                {
                                    changedWhilePressed = true;
                                    slot.StopReason = "Janela mudou durante a ação";
                                    slot.StopInfo = "Soltei o mouse e parei para não repetir um clique ou arrasto pela metade. Confira a janela e rode novamente.";
                                    desktopInput.Cancel();
                                    slot.Player.Stop();
                                    return false;
                                }
                                long nowTicks = Stopwatch.GetTimestamp();
                                slot.PauseWhy = "Pausado: janela se ajustando";
                                if (current != pendingWindowRect)
                                {
                                    pendingWindowRect = current;
                                    pendingWindowSamples = 1;
                                    pendingWindowSince = nowTicks;
                                    return false;
                                }
                                pendingWindowSamples++;
                                double stableMs = (nowTicks - pendingWindowSince) * 1000.0 / Stopwatch.Frequency;
                                if (pendingWindowSamples < 2 || stableMs < 150.0) return false;
                                if (mappedWindowInput == null || !mappedWindowInput.SetCurrentBounds(current)) return false;
                                bool resized = current.Size != acceptedWindowRect.Size;
                                acceptedWindowRect = current;
                                lockedTargetRect = current;
                                pendingWindowRect = Rectangle.Empty;
                                pendingWindowSamples = 0;
                                // A move keeps what the anchors learned; a
                                // resize changes the pixels under every point.
                                if (resized) RelearnAnchors(slot, playbackMacro, mappedWindowInput);
                            }
                        }
                        else if (!macro.IsAutoClick)
                        {
                            // Older recordings use fixed screen positions: the
                            // window must be where it was when this run began.
                            Rectangle current;
                            if (!TryWindowRectangle(root, out current) || current != lockedTargetRect)
                            { slot.PauseWhy = "Pausado: janela fora do lugar"; return false; }
                        }
                        // A bound auto-clicker clicks at the current pointer,
                        // not at a recorded coordinate. Foreground alone is
                        // insufficient: the pointer can be over another app
                        // on a second monitor. Require the exact target under
                        // it before every click.
                        if (macro.IsAutoClick && !PointerIsOverWindow(runWindow))
                        { slot.PauseWhy = "Pausado: mouse fora do " + macro.AppName; return false; }
                        slot.PauseWhy = "";
                        return true;
                    };
                    // Short: this is the status headline and the strip's title.
                    pausedMessage = "Pausado: " + macro.AppName + (!macro.IsAutoClick
                        ? " saiu da frente"
                        : " não está na frente");
                }
                else
                {
                    // Older macros with no program attached: the window in
                    // front when playback starts is the target; if it is this
                    // app (Rodar was clicked), the first click decides.
                    uint own = (uint)Process.GetCurrentProcess().Id;
                    IntPtr target = Native.GetForegroundWindow();
                    if (target != IntPtr.Zero && Native.ProcessIdOfWindow(target) == own) target = IntPtr.Zero;
                    if (target != IntPtr.Zero)
                    {
                        var initialRoot = Native.GetAncestor(target, Native.GA_ROOT);
                        if (initialRoot != IntPtr.Zero) target = initialRoot;
                        slot.TargetWindow = target;
                        desktopInput.SetTargetWindow(target);
                    }
                    healthy = UnboundHealth(own, target, macro.IsAutoClick,
                        Native.GetForegroundWindow, PointerIsOverWindow,
                        delegate(IntPtr adopted) { slot.TargetWindow = adopted; desktopInput.SetTargetWindow(adopted); },
                        delegate(string why) { slot.PauseWhy = why; },
                        delegate { StopForGoneTarget(slot, desktopInput); });
                    pausedMessage = "Pausado: jogo saiu da frente";
                }
                if (!lockedTargetRect.IsEmpty && !macro.IsAutoClick && mappedWindowInput == null)
                    desktopInput.SetBounds(lockedTargetRect);
                input = mappedWindowInput != null ? (IMacroInput)mappedWindowInput : desktopInput;
                healthInterval = 0;
            }
            else
            {
                // A step outside the Android screen used to be pulled to its
                // edge by AdbInput.Clamp and tapped there, at a point nobody
                // chose (a number typed in Passos, an edited file). The run
                // refuses and names the step instead; no ADB is needed to know.
                int outside = FirstStepOutsideScreen(macro);
                // 3.0: the emulator's refusals go through RefusePlay like the
                // screen ones, so they also reach the slot line and the strip.
                if (outside >= 0)
                {
                    RefusePlay(slot, mine, "Passo fora da tela",
                        "O passo " + (outside + 1) + " fica fora da tela do emulador (" + macro.Resolution +
                        "). Corrija em Editar passos ou grave de novo.");
                    return;
                }
                // BlueStacks is asked off the window's thread; the press comes
                // back here with the answer. (The periodic status check may be
                // talking to ADB meanwhile: Adb serialises its own commands,
                // so the worker simply waits its turn.)
                if (probe == null) { BeginPlayProbe(index, macro); return; }
                if (probe.Adb == null || _adb == null)
                {
                    RefusePlay(slot, mine, "BlueStacks não encontrado", Adb.LastLocateReason ?? AdbMissingInfo);
                    return;
                }
                int w = probe.W, h = probe.H;
                if (!probe.SizeOk)
                {
                    RefusePlay(slot, mine, !probe.Running ? "BlueStacks fechado" : (probe.Problem ?? "Emulador não responde"),
                        !probe.Running ? "Abra o BlueStacks e o jogo antes de rodar."
                              : (probe.Error ?? "O BlueStacks não respondeu. Tente de novo em alguns segundos."));
                    return;
                }
                var now = w + "x" + h;
                if (!string.IsNullOrEmpty(macro.Resolution) && now != macro.Resolution)
                {
                    RefusePlay(slot, mine, "Tela mudou", "Gravado em " + macro.Resolution + ", agora " + now + ". Gire o jogo ou grave de novo.");
                    return;
                }
                var adb = _adb;
                runInstance = probe.Instance;
                pinned = adb;
                pinPort = probe.Aimed ? probe.AimPort : adb.AimPort;
                pinPid = probe.Aimed ? probe.AimPid : adb.AimPid;
                healthy = delegate
                {
                    if (!Emulator.IsRunning()) { slot.PauseWhy = "Pausado: BlueStacks fechado"; return false; }
                    if (!adb.HasDevice())
                    {
                        slot.PauseWhy = EmulatorPauseWhy(adb);
                        return false;
                    }
                    slot.PauseWhy = "";
                    return true;
                };
                recovered = delegate { adb.CloseShell(); };
                input = new AdbInput(adb);
                pausedMessage = "Pausado: emulador não responde";
                healthInterval = 10000;
            }

            if (mine) SyncLoopFromUi();
            // Saving the speed/repeat just chosen is best effort. A disk that
            // refuses the write must not stop the macro from running what is
            // on screen (2.7 ran regardless); SaveSlot already says it failed
            // and the slot stays marked for a retry.
            bool savedBeforeRun = (!slot.Dirty && !string.IsNullOrEmpty(slot.Path)) || SaveSlot(index);
            // Watching what each step lands on only makes sense for a recorded
            // macro on the real screen: an auto-clicker has no steps, and the
            // emulator's pictures come over adb, far too slow for every step.
            slot.Anchors = desktop && !playbackMacro.IsAutoClick && playbackMacro.Steps.Count > 0
                && _settings.GuardWatch && _settings.AnchorWatch
                ? MakeAnchors(playbackMacro, mappedWindowInput) : null;
            slot.Player.Anchors = slot.Anchors;
            // An old fixed-position macro runs while its points fall inside the
            // window, even when the window has moved and the clicks now land on
            // something else. Said while it runs (it used to go with the first
            // cycle's count).
            // With several BlueStacks open: which one it runs in (the one in front).
            MarkRunStarted(slot, mine, !savedBeforeRun ? "a última alteração não foi salva no disco"
                         : UsesFixedPositions(macro) ? "posições fixas: janela como na gravação"
                         : !string.IsNullOrEmpty(runInstance) ? "em " + runInstance : "");
            if (pinned != null) { pinned.Pin(pinPort, pinPid); slot.Pinned = pinned; }
            // Steps that look for their button need the game's picture: the
            // window this run is on (read each time: an unbound macro adopts
            // its window later), or Android's own screen.
            slot.Player.View = !playbackMacro.HasFinds ? null
                : desktop ? (IGameView)new DesktopGameView(delegate { return slot.TargetWindow; })
                : new EmulatorGameView(pinned ?? _adb);
            slot.Player.Start(playbackMacro, SettingsFor(macro), input, healthy, recovered, pausedMessage, healthInterval);
        }

        // A fixed-position macro whose desktop is not the one it was recorded
        // on. "A tela" is every monitor together, which nobody reads that way:
        // the refusal says so, and what brings the macro back.
        internal static string ScreenChangedInfo(string recorded, string now)
        {
            return "Gravado com a tela em " + recorded + "; agora a área de todos os monitores juntos é " + now +
                   ". Deixe a tela como na gravação ou grave de novo.";
        }

        // The identity of a bound game is the NAME of its process. The full
        // path kept in AppExe only feeds the icon: games such as Roblox put
        // every update in a new versioned folder and delete the old one, so a
        // macro pinned to the path stopped running the week after it was
        // recorded, with the game open in front of the user.
        internal static bool AppIsRunning(Macro macro)
        {
            if (macro == null || string.IsNullOrEmpty(macro.AppProcess)) return false;
            try
            {
                var ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(macro.AppProcess));
                bool any = ps.Length > 0;
                foreach (var p in ps) p.Dispose();
                return any;
            }
            catch { return false; }
        }

        // The note for clicks the take left out (see Recorder.KeepOnWindow).
        // It names the program the macro was tied to, so a take tied to the
        // wrong one (more clicks on Discord than on the game) shows at once.
        // The first step of an emulator macro outside its recorded Android
        // screen (-1: none, or no resolution to check against). A drag's end
        // counts too.
        internal static int FirstStepOutsideScreen(Macro macro)
        {
            if (macro == null || string.IsNullOrEmpty(macro.Resolution)) return -1;
            var parts = macro.Resolution.ToLowerInvariant().Split('x');
            int w, h;
            if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h) || w <= 0 || h <= 0)
                return -1;
            var screen = new Rectangle(0, 0, w, h);
            for (int i = 0; i < macro.Steps.Count; i++)
            {
                var s = macro.Steps[i];
                if (s == null || s.IsKey) continue;   // a key has no point
                if (!screen.Contains(s.X, s.Y)) return i;
                if (s.KindValue == StepKind.Swipe && !screen.Contains(s.X2, s.Y2)) return i;
            }
            return -1;
        }

        // "Área" covers every way out: another program or window, the title
        // bar or border, a window of other proportions.
        internal static string IgnoredClicksNote(int ignoredClicks, string appName)
        {
            if (ignoredClicks <= 0) return "";
            return ignoredClicks == 1
                ? "1 clique fora da área do " + appName + " foi ignorado."
                : ignoredClicks + " cliques fora da área do " + appName + " foram ignorados.";
        }

        // A take whose every click was left out says so, instead of "Nenhum
        // clique registrado" beside a count nobody sees.
        internal static string AllClicksIgnoredInfo(int ignoredClicks, string appName)
        {
            return (ignoredClicks == 1 ? "O clique caiu" : "Os " + ignoredClicks + " cliques caíram") +
                   " fora da área do " + appName + " (barra de título, outra janela ou outro programa).";
        }

        // The info line after a take is saved. Clicks left out are more news
        // than the library's name for it, so they win the two lines; with a
        // failed backup that news comes first and the name gives way.
        internal static string SavedTakeInfo(string name, string content, bool backupFailed, string note)
        {
            if (backupFailed)
                return note.Length > 0
                    ? "O anterior ficou intacto (o backup falhou). " + note
                    : "\"" + name + "\" salvo como novo: o anterior ficou intacto porque o backup falhou.";
            return note.Length > 0
                ? "\"" + name + "\" · " + content + ". " + note
                : "\"" + name + "\" salvo na Biblioteca · " + content + ".";
        }

        // No trusted HD-Adb: BlueStacks missing, or present but failing the
        // signature check. "Instale o BlueStacks" was wrong for the second.
        internal const string AdbMissingInfo =
            "Não achei um BlueStacks 5 confiável. Abra-o uma vez ou reinstale-o e tente de novo.";

        // Says what is known: some point falls outside the window as it is
        // now. That the window moved is only one way to get there (a step
        // added by hand is another).
        internal const string FixedPointsOutsideInfo =
            "Este macro usa posições fixas, e algum ponto cai fora da janela do jogo agora. Deixe-a como na gravação ou grave de novo.";

        // A recording from before window-relative coordinates (no
        // CoordinateMode, or "screen"): its points are screen pixels. It still
        // starts, and while every point falls inside the window it also runs -
        // clicking whatever moved into those pixels. Nothing in the app said
        // so, and "it starts but does nothing" was the result.
        internal const string FixedPositionsInfo =
            "Macro antigo, de posições fixas: só acerta com a janela como na gravação. Grave de novo para ele seguir a janela.";

        internal static bool UsesFixedPositions(Macro macro)
        {
            return macro != null && !macro.IsAutoClick && macro.IsDesktop && macro.Steps.Count > 0 &&
                   macro.CoordinateMode != "window" && macro.CoordinateMode != "client";
        }

        // Why the editor opened without the live window. "Not open" was said
        // also for a game that was only minimized, had two windows or none
        // visible (in the tray, closing).
        //
        // The size one carries BOTH sizes: "go back to the size of the
        // recording" was an instruction nobody could follow, because the app
        // was the only one that knew that size.
        internal static string EditorOtherSizeReason(Size recorded, Size now)
        {
            return "Gravado com a janela em " + recorded.Width + "×" + recorded.Height +
                   "; agora ela está " + now.Width + "×" + now.Height +
                   ". Edite pelos números, ou devolva esse tamanho à janela e clique de novo.";
        }

        // Same size, but a step lies outside the window as recorded (typed by
        // hand, or kept from an older take). Saying "another size" for this
        // sent people resizing a window that was already right.
        internal const string EditorStepOutsideRecordedReason =
            "Algum passo está fora da janela gravada: edite pelos números. Corrigido o passo, os pontos voltam a aparecer na tela.";
        internal const string EditorMovedReason =
            "A janela do jogo não está onde foi gravada: edite pelos números. Para ver os pontos na tela, deixe a janela como na gravação.";

        internal static string EditorOfflineReason(bool gameRunning)
        {
            return gameRunning
                ? "O jogo está aberto, mas sem uma janela única visível: edite pelos números. Para ver os pontos, deixe só uma, visível."
                : "O jogo não está aberto: edite pelos números. Para ver os pontos na tela, abra o jogo.";
        }

        // The rectangle the steps' own points span (empty with no steps). A
        // tap or hold has one point; only a drag's end counts as a second.
        internal static Rectangle StepsBounds(System.Collections.Generic.IEnumerable<Step> steps)
        {
            var points = new System.Collections.Generic.List<Point>();
            foreach (var s in steps)
            {
                if (s == null || s.IsKey) continue;
                points.Add(new Point(s.X, s.Y));
                if (s.KindValue == StepKind.Swipe) points.Add(new Point(s.X2, s.Y2));
            }
            if (points.Count == 0) return Rectangle.Empty;
            int left = points[0].X, top = points[0].Y, right = left, bottom = top;
            foreach (var p in points)
            {
                left = Math.Min(left, p.X); top = Math.Min(top, p.Y);
                right = Math.Max(right, p.X); bottom = Math.Max(bottom, p.Y);
            }
            return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        // Anchors photograph the screen where the click lands NOW. For a
        // window-relative macro that is the mapped point, not the recorded
        // one, so the sampler asks the same mapping the input uses. A move
        // keeps the fingerprints valid; a (proportional) resize changes what
        // the 64×64 crop contains, so learning starts over.
        private static StepAnchors MakeAnchors(Macro playback, WindowMappedInput mapped)
        {
            var anchors = new StepAnchors(playback.Steps);
            if (mapped != null)
            {
                var steps = playback.Steps;
                anchors.Locate = delegate(int i)
                {
                    if (i < 0 || i >= steps.Count || steps[i] == null) return null;
                    Point now;
                    return mapped.TryMapPoint(new Point(steps[i].X, steps[i].Y), out now) ? now : (Point?)null;
                };
            }
            return anchors;
        }

        private static void RelearnAnchors(Slot slot, Macro playback, WindowMappedInput mapped)
        {
            if (slot.Anchors == null) return;
            var fresh = MakeAnchors(playback, mapped);
            slot.Anchors = fresh;
            slot.Player.Anchors = fresh;
        }

        private static bool SafeLocalExecutable(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return false;
            if (path.StartsWith("\\\\", StringComparison.Ordinal) ||
                path.StartsWith("\\\\?\\", StringComparison.Ordinal) ||
                path.StartsWith("\\\\.\\", StringComparison.Ordinal)) return false;
            try { return File.Exists(Path.GetFullPath(path)); }
            catch { return false; }
        }

        internal static bool WindowMatches(Macro macro, IntPtr window)
        {
            if (macro == null || !macro.IsBound || window == IntPtr.Zero) return false;
            try
            {
                // Same rule as AppIsRunning: the process name identifies the
                // game; the recorded path is not required to still exist.
                string actual = Native.ExePathOfProcess(Native.ProcessIdOfWindow(window));
                if (string.IsNullOrEmpty(actual)) return false;
                return string.Equals(Path.GetFileName(actual), macro.AppProcess, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool TryWindowRectangle(IntPtr window, out Rectangle rectangle)
        {
            rectangle = Rectangle.Empty;
            Native.RECT native;
            if (window == IntPtr.Zero || !Native.IsWindow(window) || !Native.GetWindowRect(window, out native)) return false;
            var value = Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
            if (value.Width < 100 || value.Height < 100) return false;
            rectangle = value;
            return true;
        }

        private static bool TryCoordinateRectangle(IntPtr window, string coordinateMode, out Rectangle rectangle)
        {
            rectangle = Rectangle.Empty;
            if (coordinateMode == "client")
            {
                WindowGeometrySnapshot snapshot;
                if (!WindowGeometry.TryCapture(window, out snapshot)) return false;
                rectangle = snapshot.ClientBounds;
                return rectangle.Width >= 1 && rectangle.Height >= 1;
            }
            return TryWindowRectangle(window, out rectangle);
        }

        // Offers to give the game's window the shape this macro was recorded
        // with, and does it. True: the window now maps and the caller can
        // start. Recording relative to the window exists exactly so the app
        // can do this; asking the person for a size they never saw was not an
        // instruction anybody could follow.
        private bool OfferToFitWindow(Macro macro, IntPtr window, Rectangle recorded, Rectangle current)
        {
            Size chrome;
            Rectangle wanted;
            if (!TryPlanWindowFit(window, macro.CoordinateMode, recorded.Size, out wanted, out chrome)) return false;
            var client = new Size(wanted.Width - chrome.Width, wanted.Height - chrome.Height);
            string game = string.IsNullOrEmpty(macro.AppName) ? "jogo" : macro.AppName;
            int choice = Ask("Ajustar a janela do " + game + "?",
                "Este macro foi gravado com a janela em " + recorded.Width + "×" + recorded.Height +
                ", e ela está em " + current.Width + "×" + current.Height + ". Posso deixá-la em " +
                client.Width + "×" + client.Height + ", que tem a mesma forma, e rodar em seguida.",
                new[] { "Cancelar", "Ajustar e rodar" },
                new[] { ButtonRole.Ghost, ButtonRole.Accent });
            if (choice < 1) return false;
            string why = FitWindowToShape(window, macro.CoordinateMode, recorded);
            if (why == null) return true;
            SetStatus("Não consegui ajustar a janela", _theme.Warning);
            lblInfo.Text = why;
            return false;
        }

        // The window rectangle that would give the client area the recorded
        // shape, on the monitor the window is on. Restoring a maximized window
        // changes its borders, so the plan is made from the window as it will
        // be: restored. False when there is nothing sensible to offer.
        private static bool TryPlanWindowFit(IntPtr window, string coordinateMode, Size recorded,
                                             out Rectangle wanted, out Size chrome)
        {
            wanted = Rectangle.Empty;
            chrome = Size.Empty;
            if (window == IntPtr.Zero || !Native.IsWindow(window) || Native.IsIconic(window)) return false;
            Rectangle outer, client;
            if (!TryWindowRectangle(window, out outer) || !TryCoordinateRectangle(window, coordinateMode, out client))
                return false;
            // A maximized window's frame is wider than the restored one's;
            // taking the chrome from it would aim a few pixels off. There is
            // no way to read the restored frame without restoring, so use the
            // system metrics for a resizable window with a title bar.
            chrome = Native.IsZoomed(window)
                ? new Size(Math.Max(0, SystemInformation.FrameBorderSize.Width * 2),
                           Math.Max(0, SystemInformation.FrameBorderSize.Height * 2 + SystemInformation.CaptionHeight))
                : new Size(Math.Max(0, outer.Width - client.Width), Math.Max(0, outer.Height - client.Height));
            var work = Screen.FromHandle(window).WorkingArea;
            return WindowGeometry.TryFitRecordedShape(recorded, chrome, work, out wanted) &&
                   wanted.Size != outer.Size;
        }

        // Restores the window if needed, resizes it, waits for the game to
        // settle and checks the result. Null when the shape is back.
        private static string FitWindowToShape(IntPtr window, string coordinateMode, Rectangle recorded)
        {
            if (window == IntPtr.Zero || !Native.IsWindow(window)) return "A janela do jogo não está mais aberta.";
            if (Native.IsZoomed(window))
            {
                Native.ShowWindow(window, Native.SW_RESTORE);
                SettleWindow(window, 600);
            }
            Size chrome;
            Rectangle wanted;
            if (!TryPlanWindowFit(window, coordinateMode, recorded.Size, out wanted, out chrome))
            {
                Rectangle now;
                if (TryCoordinateRectangle(window, coordinateMode, out now) &&
                    WindowGeometry.CanMap(WindowGeometry.Classify(recorded, now))) return null;   // já ficou certa
                return "Essa forma de janela não cabe nesta tela.";
            }
            if (!Native.SetWindowPos(window, IntPtr.Zero, wanted.Left, wanted.Top, wanted.Width, wanted.Height,
                                     Native.SWP_NOZORDER | Native.SWP_NOACTIVATE))
                return "O Windows não deixou redimensionar a janela do jogo.";
            SettleWindow(window, 1200);
            Rectangle after;
            if (!TryCoordinateRectangle(window, coordinateMode, out after))
                return "Não consegui medir a janela depois de ajustar.";
            if (!WindowGeometry.CanMap(WindowGeometry.Classify(recorded, after)))
                return "A janela ficou em " + after.Width + "×" + after.Height +
                       ", que ainda não tem a forma da gravação. O jogo pode estar impondo o próprio tamanho.";
            return null;
        }

        // Waits until the window stops moving, or the time is up. A game
        // reacts to a resize on its own schedule, and reading it too early
        // measures the size it is leaving behind.
        private static void SettleWindow(IntPtr window, int millis)
        {
            var clock = Stopwatch.StartNew();
            Rectangle last = Rectangle.Empty;
            int stable = 0;
            while (clock.ElapsedMilliseconds < millis)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(60);
                Rectangle now;
                if (!TryWindowRectangle(window, out now)) return;
                if (now == last) { if (++stable >= 3) return; }
                else { stable = 0; last = now; }
            }
        }

        private static bool TryResolveTargetWindow(Macro macro, out IntPtr window, out Rectangle rectangle)
        {
            window = IntPtr.Zero;
            rectangle = Rectangle.Empty;

            // The foreground window is unambiguous and wins, which also lets a
            // user with two instances select the right one using the hotkey.
            var fg = Foreground();
            if (fg != IntPtr.Zero)
            {
                var root = Native.GetAncestor(fg, Native.GA_ROOT);
                if (root == IntPtr.Zero) root = fg;
                if (WindowMatches(macro, root) && TryWindowRectangle(root, out rectangle))
                {
                    window = root;
                    return true;
                }
            }

            // MainWindowHandle is only one window per process and misses games
            // with launchers/secondary top-level windows. Enumerate the real
            // visible top-level set. Multiple candidates are never guessed.
            var candidates = new System.Collections.Generic.List<IntPtr>();
            var rectangles = new System.Collections.Generic.List<Rectangle>();
            Native.EnumWindowsProc callback = delegate(IntPtr handle, IntPtr ignored)
            {
                try
                {
                    Rectangle value;
                    if (Native.IsWindowVisible(handle) && !Native.IsIconic(handle) &&
                        WindowMatches(macro, handle) && TryWindowRectangle(handle, out value))
                    {
                        candidates.Add(handle);
                        rectangles.Add(value);
                    }
                }
                catch { }
                return true;
            };
            try { Native.EnumWindows(callback, IntPtr.Zero); }
            catch { }
            GC.KeepAlive(callback);

            if (candidates.Count == 1)
            {
                window = candidates[0];
                rectangle = rectangles[0];
                return true;
            }

            // If exactly one of several windows still occupies the rectangle
            // captured with this macro, that identity is unambiguous.
            // Compare like with like: a "client" recording stored the inner
            // drawable area, which never equals an outer window rectangle.
            int exact = -1;
            if (macro.WindowWidth > 0 && macro.WindowHeight > 0)
            {
                var recorded = new Rectangle(macro.WindowLeft, macro.WindowTop, macro.WindowWidth, macro.WindowHeight);
                string mode = macro.CoordinateMode == "client" ? "client" : "window";
                for (int i = 0; i < candidates.Count; i++)
                {
                    Rectangle same;
                    if (!TryCoordinateRectangle(candidates[i], mode, out same) || same != recorded) continue;
                    if (exact >= 0) return false;
                    exact = i;
                }
            }
            if (exact < 0) return false;
            window = candidates[exact];
            rectangle = rectangles[exact];
            return true;
        }

        private static Point MapWindowPoint(Macro macro, Rectangle target, int x, int y)
        {
            if (macro == null || macro.WindowWidth <= 0 || macro.WindowHeight <= 0 || target.IsEmpty)
                return new Point(x, y);
            var recorded = new Rectangle(macro.WindowLeft, macro.WindowTop,
                macro.WindowWidth, macro.WindowHeight);
            Point mapped;
            return WindowGeometry.TryMapPoint(recorded, target, new Point(x, y), out mapped)
                ? mapped : Point.Empty;
        }

        // A point moved by (dx, dy), held at the ends of the integer range the
        // editor's number fields allow instead of wrapping around.
        internal static Point Shifted(int x, int y, int dx, int dy)
        {
            return new Point((int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (long)x + dx)),
                             (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (long)y + dy)));
        }

        private static Point MapBackToRecordedWindow(Macro macro, Rectangle target, int x, int y)
        {
            if (macro == null || macro.WindowWidth <= 0 || macro.WindowHeight <= 0 || target.IsEmpty)
                return new Point(x, y);
            var recorded = new Rectangle(macro.WindowLeft, macro.WindowTop,
                macro.WindowWidth, macro.WindowHeight);
            Point mapped;
            return WindowGeometry.TryMapPointBack(recorded, target, new Point(x, y), out mapped)
                ? mapped : Point.Empty;
        }

        // Unlike the generic playback helper, the editor canonicalizes unused
        // endpoints. Mapping a Tap's meaningless X2/Y2 can otherwise turn an
        // out-of-range sentinel into (0,0), which later becomes a surprising
        // endpoint when the user changes that step to Arrastar.
        private static void TransformEditorCoordinates(System.Collections.Generic.IEnumerable<Step> steps,
            Func<int, int, Point> map)
        {
            if (steps == null || map == null) return;
            foreach (var step in steps)
            {
                if (step == null || step.IsKey) continue;
                var start = map(step.X, step.Y);
                step.X = start.X; step.Y = start.Y;
                if (step.KindValue == StepKind.Swipe)
                {
                    var finish = map(step.X2, step.Y2);
                    step.X2 = finish.X; step.Y2 = finish.Y;
                }
                else
                {
                    step.X2 = step.X; step.Y2 = step.Y;
                }
                TransformEditorTrace(step.Path, map);
                TransformEditorTrace(step.Drag, map);
            }
        }

        private static void TransformEditorTrace(System.Collections.Generic.List<int> points,
            Func<int, int, Point> map)
        {
            if (points == null) return;
            for (int i = 0; i + 1 < points.Count; i += 3)
            {
                var point = map(points[i], points[i + 1]);
                points[i] = point.X; points[i + 1] = point.Y;
            }
        }

        private static bool MacroFitsRectangle(Macro macro, Rectangle target)
        {
            return macro != null && StepsFitRectangle(macro.Steps, target);
        }

        private static bool StepsFitRectangle(System.Collections.Generic.IEnumerable<Step> steps, Rectangle target)
        {
            if (steps == null || target.IsEmpty) return false;
            foreach (var step in steps)
            {
                if (step != null && step.IsKey) continue;   // a key fits any window
                if (step == null || !target.Contains(step.X, step.Y)) return false;
                if (step.KindValue == StepKind.Swipe && !target.Contains(step.X2, step.Y2)) return false;
            }
            return true;
        }

        private static bool TraceFitsRectangle(System.Collections.Generic.List<int> trace, Rectangle target)
        {
            if (trace == null) return true;
            for (int i = 0; i + 1 < trace.Count; i += 3)
                if (!target.Contains(trace[i], trace[i + 1])) return false;
            return true;
        }

        private static void RemoveUnsafeTracePoints(System.Collections.Generic.IEnumerable<Step> steps, Rectangle target)
        {
            if (steps == null) return;
            foreach (var step in steps)
            {
                if (step == null) continue;
                if (!TraceFitsRectangle(step.Path, target)) step.Path = null;
                if (!TraceFitsRectangle(step.Drag, target)) step.Drag = null;
            }
        }

        private static bool ForegroundMatches(Macro macro, IntPtr expectedWindow)
        {
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var root = Native.GetAncestor(fg, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = fg;
            return (expectedWindow == IntPtr.Zero || root == expectedWindow) && WindowMatches(macro, root);
        }

        internal static bool TargetGone(IntPtr target, Func<IntPtr, bool> isWindow)
        {
            return target == IntPtr.Zero || !isWindow(target);
        }

        internal const string TargetGoneReason = "Parado: janela do jogo fechou";
        internal const string TargetGoneInfo =
            "A janela em que o macro rodava fechou. Abra o jogo e rode de novo: ele não passa sozinho para outra janela.";

        // Called from the player's thread, inside its health check.
        private static void StopForGoneTarget(Slot slot, DesktopInput input)
        {
            slot.StopReason = TargetGoneReason;
            slot.StopInfo = TargetGoneInfo;
            slot.PauseWhy = TargetGoneReason;   // the pause announced on the way out says the same
            input.Cancel();
            slot.Player.Stop();
        }

        // The pause headline for an emulator that stopped answering. The
        // problem's own pause text, not "Pausado: " + its status headline,
        // which does not fit one line ("Pausado: ADB desligado no Blue…").
        internal static string EmulatorPauseWhy(Adb adb)
        {
            return adb.DeviceProblemPause ?? "Pausado: emulador não responde";
        }

        // Health of a macro with no program attached: the window in front
        // when it started (or, from Rodar, the first one to come to the
        // front) is its target, and when that window is gone the run stops
        // (`gone`) instead of pausing forever. Only the foreground and pointer
        // queries are passed in, so the rule can be tested with a window of
        // its own. Every "no" leaves the reason empty (the generic "left the
        // front" headline) except the pointer one: the game is in front then.
        internal static Func<bool> UnboundHealth(uint own, IntPtr initialTarget, bool autoClick,
                                                 Func<IntPtr> foreground, Func<IntPtr, bool> pointerOver,
                                                 Action<IntPtr> adopt, Action<string> setWhy, Action gone)
        {
            IntPtr target = initialTarget;
            return delegate
            {
                setWhy("");
                if (target != IntPtr.Zero && !Native.IsWindow(target))
                {
                    gone();
                    return false;
                }
                var fg = foreground();
                if (fg == IntPtr.Zero) return false;
                var root = Native.GetAncestor(fg, Native.GA_ROOT);
                if (root == IntPtr.Zero) root = fg;
                if (Native.ProcessIdOfWindow(root) == own) return false;
                if (target == IntPtr.Zero)
                {
                    target = root;
                    adopt(root);
                }
                if (root != target) return false;
                if (autoClick && !pointerOver(target))
                {
                    setWhy("Pausado: mouse fora da janela");
                    return false;
                }
                return true;
            };
        }

        private static bool PointerIsOverWindow(IntPtr expectedRoot)
        {
            if (expectedRoot == IntPtr.Zero) return false;
            Native.POINT point;
            if (!Native.GetCursorPos(out point)) return false;
            var under = Native.WindowFromPoint(point);
            if (under == IntPtr.Zero) return false;
            var root = Native.GetAncestor(under, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = under;
            return root == expectedRoot;
        }

        // The player reads speed and repeat from a Settings object; each macro
        // carries its own now, so it gets a copy with those three swapped in.
        private Settings SettingsFor(Macro m)
        {
            var ser = new JavaScriptSerializer();
            var s = ser.Deserialize<Settings>(ser.Serialize(_settings));
            s.Speed = m.Speed;
            s.LoopMode = m.LoopMode;
            s.MaxMinutes = m.MaxMinutes;
            // A macro explicitly bound to a desktop program must never click
            // through another foreground window, even if the optional general
            // watchdog was disabled. The binding is a safety boundary.
            if (m.IsDesktop) s.Watchdog = true;
            return s;
        }

        // ------------------------------------------------------------------
        // Compact strip

        private void PlaceInCorner()
        {
            if (_settings.Corner == "stay") return;
            var wa = Screen.FromControl(this).WorkingArea;
            int m = Px(12);
            int x = _settings.Corner == "tl" || _settings.Corner == "bl" ? wa.Left + m : wa.Right - Width - m;
            int y = _settings.Corner == "tl" || _settings.Corner == "tr" ? wa.Top + m : wa.Bottom - Height - m;
            Location = new Point(x, y);
        }

        private void HoverTick()
        {
            if (!_compact || (_visualGuide != null && !_visualGuide.IsDisposed)) return;
            bool inside = Bounds.Contains(Cursor.Position);
            double target = inside ? 1.0 : _settings.CompactOpacity / 100.0;
            if (Math.Abs(Opacity - target) > 0.01) ApplyWindowOpacity(target);
        }

        private bool CompactTwoRows { get { return TwoSlots || DisplayedFlowChannel == 1; } }

        // With two macros the strip grows a second line, and each line gets
        // its own stop button. Freeing the mouse then means stopping the
        // screen macro alone, with the emulator one left farming.
        private void LayoutCompactStrip()
        {
            HideCompactPreparation();
            bool two = CompactTwoRows;
            dotCompact2.Visible = two;
            lblCompact2Main.Visible = two;
            lblCompact2Sub.Visible = two;
            lblCompact2Key.Visible = two;
            btnCompactStop2.Visible = two;

            // The buttons keep to the right end: the strip is wider while
            // recording (3.4), for the game, the clock and the actions.
            // 3.5.20: the measures are StripLayout's (the Janela page's
            // picture of the strip takes them too).
            int extra = ClientSize.Width - Px(StripLayout.Base(two).Width);
            if (extra < 0 || !_compact) extra = 0;
            bool alone = StripAlone;
            dotCompact.Bounds = PxRect(StripLayout.Dot(two, 0), 0);
            btnCompactStop.Bounds = PxRect(StripLayout.Stop(two, 0, alone), extra);
            btnCompactStop.CornerRadius = StripLayout.StopRadius(two);
            btnCompactExpand.Bounds = PxRect(StripLayout.Expand(two), extra);
            btnCompactExpand.Visible = !alone;
            lblCompactMain.Left = Px(StripLayout.TextLeft(two));
            if (two)
            {
                dotCompact2.Bounds = PxRect(StripLayout.Dot(true, 1), 0);
                btnCompactStop2.Bounds = PxRect(StripLayout.Stop(true, 1, alone), extra);
                lblCompact2Main.Left = Px(StripLayout.TextLeft(true));
            }
            LayoutFlowLines();   // 3.5.8: the lines under the rows
            // Whatever a label does, the buttons and the keys beside them are
            // painted on top: the stop button is the way out when the mouse
            // is busy, and no text may ever cover it.
            btnCompactStop.BringToFront();
            btnCompactStop2.BringToFront();
            btnCompactExpand.BringToFront();
            lblCompactKey.BringToFront();
            lblCompact2Key.BringToFront();
        }

        private void UpdateCompact()
        {
            if (!_compact) return;
            // 3.5.8: a flow's line came, went or changed its height: the strip
            // follows (never from inside a resize: it calls this when done).
            if (!_resizingCompact && ClientSize != CompactSize) { ResizeCompact(); return; }
            LayoutCompactStrip();
            bool two = CompactTwoRows;

            FillCompactLine(two ? StripSlot(0) : StripSlot(_sel), two ? 0 : _sel, two,
                            dotCompact, lblCompactMain, lblCompactSub, lblCompactKey, imgCompact, btnCompactStop, Px(StripLayout.Middle(two, 0)));
            if (two)
                FillCompactLine(StripSlot(1), 1, true,
                                dotCompact2, lblCompact2Main, lblCompact2Sub, lblCompact2Key, imgCompact2, btnCompactStop2, Px(StripLayout.Middle(true, 1)));
            else imgCompact2.Visible = false;

            btnCompactExpand.Enabled = !_recording;
            // 3.5.9: the rows just said how wide their words are: the strip follows.
            if (!_resizingCompact && ClientSize != CompactSize) ResizeCompact();
        }

        private void FillCompactLine(Slot slot, int index, bool two, PulseDot dot, TextLabel main,
                                     TextLabel sub, TextLabel key, ImageView icon, IconButton stop, int centerY)
        {
            bool recordingHere = _recording && index == _sel;
            var hk = recordingHere ? _settings.RecordKey : SlotPlayKey(index);
            int hkId = recordingHere ? HotkeyManager.IdRecord : SlotPlayKeyId(index);
            bool live = _hotkeys != null && _hotkeys.IsOn(hkId);
            key.Text = live && hk != null && hk.IsBound ? hk.Display() : "";
            // With two rows, the second half of one is "[logo] Roblox"; `app`
            // carries that name and gets its own icon and trimming.
            string head, tail = "", app = null, act = "Parar", glyph = Icons.Stop;
            string spare = null;  // what the second half says when it does not fit
            bool whole = false;   // 3.5.9: the row says a name: never cut, the strip widens for it
            bool pulse = false, can = true;
            Color light = _theme.Warning;
            var role = ButtonRole.Danger;
            if (recordingHere)
            {
                string rest, line;
                bool warn;
                RecordingTexts(out head, out rest, out line, out warn);
                if (_pickingApp) { head = "Clique na janela"; act = "Cancelar"; }
                else
                {
                    act = "Parar a gravação";
                    if (_recorder.GameChosen && _recorder.HasStarted && !_recorder.PreparingGame)
                    {
                        int n = _recorder.Count;
                        spare = "· " + RecordClock(_recorder.ElapsedMs);
                        tail = spare + " · " + n + (n == 1 ? " ação" : " ações");
                    }
                }
                if (head == "Gravando") light = _theme.Danger;
                pulse = true;
            }
            else if (slot.Running && slot.State == PlayerState.Countdown)
            {
                head = StripWords.Count(slot.Status);
                if (two) app = slot.Macro.WhereLabel;
                glyph = Icons.Close;
                role = ButtonRole.Neutral;
                act = "Cancelar";
            }
            else if (slot.Running)
            {
                // 3.6: its name and its time, a macro's as a flow's; why it is
                // paused or where the flow is goes on its line.
                if (slot.State != PlayerState.Paused) { light = _theme.Success; pulse = true; }
                string clock = "· " + FormatClock(slot.Elapsed);
                head = slot.Track != null ? slot.Track.FlowName : MacroName(slot);
                if (two) { head += " " + clock; app = slot.Macro.WhereLabel; } else tail = clock;
                whole = true;
            }
            else
            {
                var ended = slot.LastResult;
                bool empty = slot.Macro.IsEmpty && ended == null, refused = slot.RefusedWhy.Length > 0;
                if (!refused && !slot.EndedBadly && (ended == null || !ended.Problem)) light = _theme.Muted;
                head = ended != null ? ended.FlowName : !empty ? MacroName(slot) : two ? "Lado livre" : "Nada para rodar";
                whole = !empty;
                if (two) { if (!empty) app = slot.Macro.WhereLabel; }
                else if (!empty)
                    tail = "· " + (refused ? "não rodou" : ended != null ? FlowRunTrack.Spent(ended.Elapsed) : slot.Ended ? FlowRunTrack.Spent(slot.Elapsed) : "pronto");
                glyph = Icons.Play;
                role = ButtonRole.Accent;
                can = slot.Macro.HasContent;
                act = slot.Ended || ended != null ? "Rodar de novo" : "Rodar";
            }

            // The compact strip is the default while running. A power failure
            // must not be confined to the main window hidden behind it.
            bool powerWarning = !recordingHere && _powerNote.Length > 0 && (slot.Running || RunningCount == 0);
            if (powerWarning)
            {
                light = _theme.Warning;
                pulse = whole = false;
                head = slot.Running ? "PC pode suspender" : "Energia: liberação pendente";
                tail = "";
                app = null;
            }
            dot.Color = light;
            dot.Pulsing = pulse;
            main.Text = head;
            sub.Text = tail;
            stop.Icon = glyph;
            stop.Role = role;
            stop.Enabled = can;
            if (stop.AccessibleName != act)
            {
                stop.AccessibleName = act;
                _tips.SetToolTip(stop, act);
            }

            key.Top = centerY - key.Height / 2;
            key.Left = stop.Left - key.Width - Px(StripLayout.KeyGap);
            // Control.Visible answers for the whole ancestry, so reading it
            // back here would depend on the window being shown. The decision
            // is local: there is a key to draw, or there is not.
            bool showKey = key.Text.Length > 0;
            key.Visible = showKey;
            int limit = PlaceCompactPreparation(slot, index, two, key, stop, centerY) - Px(StripLayout.WordsGap);
            main.Top = centerY - main.Height / 2;

            // The headline is measured against the same limit as everything
            // else on the line: a long stop reason or macro name ends in an
            // ellipsis before the key, never under the buttons. The full text
            // stays reachable as a tooltip.
            string headline = main.Text ?? "";
            int reserve = app != null ? Px(StripLayout.AppReserve) : 0;   // room for "· [logo] Roblox" after a name
            // 3.5.9: a name is never cut: what its row's words take, for the strip's width
            // (CompactSize). Only then: a recording's row changes every second, and the strip must not.
            _rowNeed[index] = whole ? RowNeed(slot, main, headline, sub, app, icon, limit) : 0;
            // AutoSize adds two pixels to whatever it measures, so the target
            // is two pixels short of the room; the loop then guarantees it.
            int mainRoom = Math.Max(Px(24), limit - reserve - main.Left);
            if (main.Right > limit - reserve)
            {
                main.Text = Ellipsize(headline, main.Font, mainRoom - 2);
                while (main.Right > limit - reserve && main.Text.Length > 1)
                    main.Text = Ellipsize(main.Text.TrimEnd('…', ' '), main.Font, main.Width - Px(8));
            }
            string tip = powerWarning ? _powerNote : (main.Text != headline ? headline : "") +
                         (slot.Running && slot.Track == null && !recordingHere && slot.Cycles > 0 ? (main.Text != headline ? ". " : "") + Laps(slot) : "");
            if (_tips.GetToolTip(main) != tip) _tips.SetToolTip(main, tip);

            if (app != null)
            {
                // "Coleta diária · 04:31 · [logo] Roblox", trimmed to what
                // fits before the key: some programs have long names.
                main.Text += " ·";
                icon.Image = IconOf(slot.Macro);
                bool showIcon = icon.Image != null;   // local: Control.Visible answers for the ancestry
                icon.Visible = showIcon;
                icon.Left = main.Right + Px(4);
                icon.Top = centerY - icon.Height / 2;
                int subLeft = (showIcon ? icon.Right : main.Right) + Px(4);
                int room = limit - subLeft;
                sub.Text = room > Px(24) ? Ellipsize(app, sub.Font, room) : "";
                sub.Left = subLeft;
                sub.Top = centerY - sub.Height / 2;
                sub.Visible = sub.Text.Length > 0;
                return;
            }

            icon.Visible = false;
            sub.Top = centerY - sub.Height / 2;
            sub.Left = main.Right + Px(2);
            // What does not fit stays out: it never runs under the key and the
            // buttons (3.6: the shorter one first, when there is one).
            if (sub.Right >= limit && spare != null) sub.Text = spare;
            sub.Visible = sub.Text.Length > 0 && sub.Right < limit;
        }

        // 3.5.20: the strip as the Janela page pictures it: these slots as
        // FillCompactLine says them, the first one mid-run (a flow with the
        // line its run begins with), the second one waiting, and the keys
        // that run them (bound: on a page the app's keys are let go).
        internal StripSample StripPreviewSample()
        {
            var sample = new StripSample { Two = TwoSlots };
            for (int i = 0; i < (sample.Two ? 2 : 1); i++)
            {
                var slot = _slots[i];
                var row = sample.Rows[i];
                var key = i == 1 ? _settings.PlayKey2 : _settings.PlayKey;
                row.Key = key != null && key.IsBound ? key.Display() : "";
                bool empty = slot.Macro == null || slot.Macro.IsEmpty;
                if (i == 0)
                {
                    row.Running = true;
                    FlowRunTrack track = slot.HasFlow ? new FlowRunTrack(slot.Flow, slot.FlowPath, slot.Macro.Name, 0) : null;
                    string head = track != null ? track.FlowName : empty ? "Meu macro" : MacroName(slot);
                    row.FlowName = true;
                    if (sample.Two)
                    {
                        row.Main = head + " · 00:41";
                        if (!empty) { row.App = slot.Macro.WhereLabel ?? ""; row.Icon = IconOf(slot.Macro); }
                    }
                    else
                    {
                        row.Main = head;
                        row.Sub = "· 00:41";
                    }
                    if (track != null) sample.Line = track.Line(Environment.TickCount);
                }
                else
                {
                    row.Main = empty ? "Lado livre" : MacroName(slot);
                    row.FlowName = !empty;
                    if (!empty) { row.App = slot.Macro.WhereLabel ?? ""; row.Icon = IconOf(slot.Macro); }
                    row.Enabled = !empty && slot.Macro.HasContent;
                }
            }
            return sample;
        }

        // A macro name quoted inside a sentence on the info line. Names can be
        // long; the sentence has two lines, so the name is what gives way.
        private string ShortName(string name)
        {
            return Ellipsize(name ?? "", lblInfo.Font, Px(160));
        }

        private static string Ellipsize(string s, Font f, int maxWidth)
        {
            if (Draw.MeasureText(s, f, 0f).Width <= maxWidth) return s;
            while (s.Length > 1 && Draw.MeasureText(s.TrimEnd() + "…", f, 0f).Width > maxWidth)
                s = s.Substring(0, s.Length - 1);
            return s.TrimEnd() + "…";
        }

        // ------------------------------------------------------------------
        // Status chip (emulator or screen)

        // ------------------------------------------------------------------
        // Frozen screen

        // A macro that keeps clicking behind an error dialog leaves the screen
        // exactly as it was. Nobody is watching at 4am, so the app looks: it
        // photographs the game every few seconds and, if nothing at all has
        // moved for the chosen number of minutes, stops the macro and says so.
        private void WatchTick()
        {
            if (_settings == null || _recording || !_settings.GuardWatch) return;
            AnchorTick();
            if (_settings.FrozenMinutes <= 0 || _watchBusy) return;
            if (RunningCount == 0)
            {
                _slots[0].Freeze.Reset();
                _slots[1].Freeze.Reset();
                return;
            }

            // One sample every tenth of the limit, between 20s and a minute: a
            // ten-minute rule does not need a photograph every twenty seconds,
            // and inside the emulator each photograph is real work for Android.
            int want = Math.Max(20000, Math.Min(60000, _settings.FrozenMinutes * 6000));
            if (_watchTimer.Interval != want) _watchTimer.Interval = want;

            // Everything the capture needs is read here, on the UI thread; the
            // background one only touches its own copies.
            var jobs = new System.Collections.Generic.List<int>();
            var runIds = new int[2];
            var emulator = new bool[2];
            var byWindow = new bool[2];
            var process = new string[2];
            for (int i = 0; i < 2; i++)
            {
                if (!_slots[i].Running) { _slots[i].Freeze.Reset(); continue; }
                // A macro the watchdog already paused is not clicking, so a
                // still screen says nothing about it.
                if (_slots[i].State == PlayerState.Paused || _slots[i].State == PlayerState.Countdown)
                { _slots[i].Freeze.Reset(); continue; }
                var m = _slots[i].Macro;
                jobs.Add(i);
                runIds[i] = _slots[i].RunId;
                emulator[i] = !m.IsDesktop && !m.IsAutoClick;
                byWindow[i] = _slots[i].PhotoByWindow;
                process[i] = m.IsBound ? m.AppProcess : "";
            }
            if (jobs.Count == 0) return;

            var adb = _adb;
            var mine = Bounds;
            _watchBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var shots = new byte[2][];
                var blind = new bool[2];
                foreach (var i in jobs) shots[i] = Photograph(emulator[i], process[i], adb, mine, byWindow[i], i, out blind[i]);
                SafeInvoke(delegate { _watchBusy = false; ApplyFreeze(jobs, runIds, shots, blind); });
            });
        }

        // For the tests: the Vigia's pictures, by slot (null in the app). The
        // flag says the picture is the game's window (the second opinion).
        internal static Func<int, bool, byte[]> PhotoForTests = null;

        // The fingerprint of what the Vigia sees, or null. `blind`: a picture
        // was taken and came back black or of a single colour (the capture was
        // refused), which says nothing about the game but is worth telling.
        private static byte[] Photograph(bool emulator, string process, Adb adb, Rectangle mine, bool byWindow, int slot, out bool blind)
        {
            blind = false;
            byte[] fp;
            if (PhotoForTests != null) fp = PhotoForTests(slot, byWindow);
            else if (emulator)
            {
                using (var shot = Snapshot.OfEmulator(adb))
                    fp = Snapshot.Fingerprint(shot);
            }
            else
            {
                IntPtr window;
                var area = Snapshot.GameRect(process, out window);
                bool refused = false;
                // A game that stopped answering is photographed on the screen:
                // its own picture waits for it (the worker hung with it), and
                // the screen shows it standing still, which is the answer.
                var bmp = byWindow && !Snapshot.IsHung(window) ? Snapshot.OfWindow(window, area, out refused) : Snapshot.OfScreen(area);
                using (bmp)
                {
                    // The window's own picture refused (black): as blind as a
                    // black screen, and said so (it went quiet).
                    if (bmp == null) { blind = refused; return null; }
                    Snapshot.Mask(bmp, area, mine);   // our own window counts cycles; it is not the game moving
                    fp = Snapshot.Fingerprint(bmp);
                }
            }
            if (fp == null) return null;
            if (Snapshot.LooksLikeRealCapture(fp)) return fp;
            blind = true;
            return null;
        }

        // Black pictures in a row before the Vigia says it cannot see the game.
        internal const int BlindShotsToTell = 3;
        internal const string BlindNote = "Vigia sem imagem do jogo (a captura vem preta)";
        internal const string WindowPhotoNote = "Vigia olhando a janela do jogo (a captura da tela estava parada)";

        private void ApplyFreeze(System.Collections.Generic.List<int> jobs, int[] runIds, byte[][] shots, bool[] blind)
        {
            foreach (var i in jobs)
            {
                var slot = _slots[i];
                if (!slot.Running || slot.RunId != runIds[i]) continue;
                // The screenshot ran on a worker. Focus may have been lost
                // while it was being captured, so do not let an old frame
                // advance (or trigger) the guard after the player has paused.
                if (slot.State == PlayerState.Paused || slot.State == PlayerState.Countdown)
                {
                    slot.Freeze.Reset();
                    continue;
                }
                // A capture refused (black) says nothing about the game, and
                // the guard used to go blind without a word: after a few in a
                // row, the info line says so.
                if (blind != null && blind[i]) { if (++slot.BlindShots >= BlindShotsToTell) SetWatchNote(slot, BlindNote); }
                else if (shots[i] != null) { slot.BlindShots = 0; if (slot.WatchNote == BlindNote) SetWatchNote(slot, ""); }
                var limit = LimitFor(slot.Macro);
                var still = slot.Freeze.Feed(shots[i]);
                if (slot.FreezeRecovering && slot.Freeze.LastMoved)
                {
                    slot.FreezeRecoverTries = 0;
                    slot.FreezeRecovering = false;
                }
                if (still < limit || slot.FreezeConfirming) continue;
                // Same answer as the other watcher: try the key if asked, then stop.
                if (TryRecover(slot, ref slot.FreezeRecoverTries)) { slot.FreezeRecovering = true; continue; }
                // Some games leave the screen capture on an old frame while they
                // keep moving: a second picture, of the game's window itself,
                // decides before a healthy macro is stopped. (The emulator's
                // pictures come from inside Android and need none.)
                bool desktop = slot.Macro.IsDesktop || slot.Macro.IsAutoClick;
                if (desktop && !slot.PhotoByWindow) { ConfirmFreeze(i, slot.RunId, limit); continue; }
                StopForFreeze(slot, limit);
            }
        }

        private void StopForFreeze(Slot slot, TimeSpan limit)
        {
            int mins = (int)Math.Round(limit.TotalMinutes);
            slot.StopReason = "Tela parada";
            slot.StopInfo = "Nada mudou na tela por " + mins +
                            " min, então parei o macro em vez de clicar no vazio." + RecoverRefusedNote(_settings, TwoSlots);
            slot.Player.Stop();
        }

        // The second opinion: the game's window, photographed as the compositor
        // has it. Moved since the still frame: the screen capture was stale, and
        // from now on this run's Vigia photographs the window. Still too (or no
        // picture at all): the screen really stopped.
        private void ConfirmFreeze(int index, int runId, TimeSpan limit)
        {
            var slot = _slots[index];
            slot.FreezeConfirming = true;
            var m = slot.Macro;
            string process = m.IsBound ? m.AppProcess : "";
            var mine = Bounds;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool blind;
                var second = Photograph(false, process, null, mine, true, index, out blind);
                SafeInvoke(delegate
                {
                    if (!ReferenceEquals(_slots[index], slot) || !slot.Running || slot.RunId != runId) return;
                    slot.FreezeConfirming = false;
                    if (second != null && slot.Freeze.MovedFrom(second))
                    {
                        slot.PhotoByWindow = true;
                        slot.Freeze.Reset();
                        SetWatchNote(slot, WindowPhotoNote);
                        return;
                    }
                    if (slot.State == PlayerState.Paused || slot.State == PlayerState.Countdown) return;
                    StopForFreeze(slot, limit);
                });
            });
        }

        // What the Vigia has to say about itself during the run, on the info
        // line beside the count (and in its log).
        private void SetWatchNote(Slot slot, string note)
        {
            if (slot.WatchNote == note) return;
            slot.WatchNote = note;
            if (slot == Sel && slot.Running) ShowRunLine(slot);
        }

        // The run's clock moves every second while something runs; the timer
        // is on only then.
        private void SyncClockTimer()
        {
            if (_clockTimer == null) return;
            bool want = (RunningCount > 0 || (_keptAwake && _powerNote.Length > 0)) && !_disposedOrClosing;
            if (want && !_clockTimer.Enabled) _clockTimer.Start();
            else if (!want && _clockTimer.Enabled) _clockTimer.Stop();
        }

        private void ClockTick()
        {
            SyncKeepAwake();
            if (RunningCount == 0) { SyncClockTimer(); return; }
            for (int i = 0; i < 2; i++)
            {
                var slot = _slots[i];
                if (!slot.Running) continue;
                var now = slot.Player.RunElapsed;
                if (now > slot.Elapsed) slot.Elapsed = now;
                if (slot == Sel) ShowRunLine(slot);
            }
            UpdateCompact();
        }

        // The run's line on the info line, unless something else was said
        // there a moment ago (a refusal, a warning about the slot that runs):
        // that stays a few seconds. The clock rewrote the line every second
        // and such a message went before it could be read.
        internal const int InfoHoldMs = 6000;
        private DateTime _infoHeldUntil = DateTime.MinValue;
        private string _runLineShown;

        private void ShowRunLine(Slot slot)
        {
            if (DateTime.UtcNow < _infoHeldUntil && lblInfo.Text != _runLineShown) return;
            _runLineShown = RunLine(slot);
            lblInfo.Text = _runLineShown;
        }

        // "12 voltas", "Primeira volta", "340 cliques".
        private static string RunLaps(Slot s) { return s.Cycles == 0 && !s.Macro.IsAutoClick ? "Primeira volta" : Laps(s); }

        // "12 voltas · 04:31", what the run has to say (fixed positions, a
        // save that failed) and what the Vigia says about itself.
        private string RunLine(Slot slot)
        {
            string observation = slot.Track == null ? null : slot.Player.FlowObservation;
            if (slot.State != PlayerState.Paused && slot.State != PlayerState.Countdown && !string.IsNullOrEmpty(observation))
                return observation + " · " + FormatClock(slot.Elapsed);
            return RunLaps(slot) + " · " + FormatClock(slot.Elapsed) +
                   (string.IsNullOrEmpty(slot.NodeNote) ? "" : " · " + slot.NodeNote) +
                   (string.IsNullOrEmpty(slot.RunNote) ? "" : " · " + slot.RunNote) +
                   (string.IsNullOrEmpty(slot.WatchNote) ? "" : " · " + slot.WatchNote) +
                   (string.IsNullOrEmpty(_powerNote) ? "" : " · " + _powerNote);
        }

        // ------------------------------------------------------------------
        // Step anchors

        // Reads what the step watcher has been collecting on the player's
        // thread. In mode 1 it only writes the log — the numbers have to earn
        // the right to act before mode 2 is worth switching on.
        private void AnchorTick()
        {
            for (int i = 0; i < 2; i++)
            {
                var slot = _slots[i];
                var w = slot.Anchors;
                if (w == null || !slot.Running) continue;
                if (slot.State == PlayerState.Paused || slot.State == PlayerState.Countdown) continue;
                // Every picture black: the capture is refused for this game and
                // "os pontos sumiram" cannot see anything; said on the info line.
                if (w.BlindStreak >= BlindShotsToTell) SetWatchNote(slot, BlindNote);
                else if (w.BlindStreak == 0 && slot.BlindShots < BlindShotsToTell && slot.WatchNote == BlindNote) SetWatchNote(slot, "");
                if (w.Cycles < 8) continue;                    // still measuring
                LogAnchors(slot, null);
                if (w.FailStreak < StepAnchors.FailCyclesToAct)
                {
                    if (slot.AnchorRecovering && w.FailStreak == 0)
                    {
                        slot.AnchorRecoverTries = 0;
                        slot.AnchorRecovering = false;
                        slot.AnchorRecoverCycle = -1;
                    }
                    continue;
                }

                // A UI timer can tick several times while the player is still
                // inside the same cycle. Never spend both retries (or stop) on
                // one unchanged observation; wait for a fresh completed cycle.
                if (slot.AnchorRecovering && w.Cycles <= slot.AnchorRecoverCycle) continue;

                // Everything the macro aims at vanished at once.
                if (TryRecover(slot, ref slot.AnchorRecoverTries))
                {
                    slot.AnchorRecovering = true;
                    slot.AnchorRecoverCycle = w.Cycles;
                    LogAnchors(slot, "tentativa " + slot.AnchorRecoverTries + ": mandando " + _settings.RecoverHotkey.Display());
                    continue;
                }
                LogAnchors(slot, slot.AnchorRecoverTries > 0
                    ? "desisti: os pontos nao voltaram depois de " + slot.AnchorRecoverTries + " tentativas"
                    : "os pontos do macro sumiram todos de uma vez");
                slot.StopReason = "Os pontos sumiram";
                slot.StopInfo = "O que o macro mira não está mais na tela. Parei para não clicar às cegas." +
                                RecoverRefusedNote(_settings, TwoSlots);
                slot.Anchors = null;
                slot.Player.Anchors = null;
                slot.Player.Stop();
            }
        }

        // The key press the Vigia sends to the game, as SendKeys writes it;
        // null for none. Never one of the app's own keys (a setting from before
        // they were told apart): that press works the app, not the game, and
        // the Gravar key stopped every macro. Not trying stops the stuck one,
        // saying why (RecoverRefusedNote).
        internal static string RecoverKeyToSend(Settings s, bool twoSlots)
        {
            if (s.GlobalKeyOf(s.RecoverHotkey, twoSlots) != null) return null;
            return Hotkey.ToSendKeys(s.RecoverHotkey);
        }

        // Added to a Vigia stop when "tentar a tecla" was chosen and the key
        // was not sent because it is one of the app's own; "" otherwise.
        internal static string RecoverRefusedNote(Settings s, bool twoSlots)
        {
            if (s.GuardAction != 1) return "";
            string mine = s.GlobalKeyOf(s.RecoverHotkey, twoSlots);
            return mine == null ? "" : " Não tentei a tecla " + s.RecoverHotkey.Display() + ": ela é a de " + mine +
                                       " do MacroTouch. Escolha outra em Se travar.";
        }

        // The one thing both watchers do when they decide the macro is stuck.
        // Pressing a key types into the user's own game, so it only happens
        // when they asked for it — and never towards the emulator, whose
        // window may be minimised, where the key would land on something else.
        private bool TryRecover(Slot slot, ref int tries)
        {
            if (_settings.GuardAction != 1 || tries >= 2) return false;
            // A guarded flow has its own image-gated recovery. The legacy
            // generic hotkey must never race it or type into an unknown scene.
            if (slot.HasFlow && slot.Flow.ActiveGuardUsed) return false;
            var m = slot.Macro;
            if (!slot.Running || slot.State != PlayerState.Running || !m.IsBound) return false;
            if (!ForegroundMatches(m, slot.TargetWindow)) return false;
            var send = RecoverKeyToSend(_settings, TwoSlots);
            if (send == null) return false;
            try
            {
                SendKeys.SendWait(send);
                tries++;
                return true;
            }
            catch { return false; }
        }

        // The log records what happened, not that time passed: a tick where
        // nothing changed writes nothing, and a quiet hour leaves one heartbeat
        // instead of a hundred blocks. Nobody should have to prune this by hand.
        private void LogAnchors(Slot slot, string note)
        {
            var w = slot.Anchors;
            if (w == null) return;
            var sig = w.Signature();
            var now = DateTime.Now;
            if (note == null && sig == slot.LogSig && (now - slot.LogAt).TotalMinutes < 15) return;
            slot.LogSig = sig;
            slot.LogAt = now;
            try
            {
                var dir = MacroLibrary.WatchDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, MacroLibrary.Sanitize(MacroName(slot)) + " " +
                                             DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
                var text = DateTime.Now.ToString("HH:mm:ss") + "  " + (note ?? "") + "\n" + w.Report() + "\n";
                File.AppendAllText(file, text, new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        // The setting is a floor, not a verdict: a macro whose own cycle is
        // long leaves the screen still on purpose, so it gets at least three
        // whole cycles to show something before being accused of anything.
        private TimeSpan LimitFor(Macro m)
        {
            var limit = TimeSpan.FromMinutes(_settings.FrozenMinutes);
            var cycles = TimeSpan.FromMilliseconds(3.0 * m.CycleMs(m.Speed));
            if (cycles > limit) limit = cycles;
            if (limit > TimeSpan.FromHours(2)) limit = TimeSpan.FromHours(2);
            return limit;
        }

        // BlueStacks installed, repaired or first found after this app opened:
        // look again (at most every 20 s) instead of saying "ADB não
        // encontrado" until a restart.
        private DateTime _lastAdbSearch = DateTime.MinValue;

        // For the tests: stands in for Adb.Locate (null in the app).
        internal static Func<string> AdbLocateForTests = null;

        // Finds and opens BlueStacks' ADB. Off the window's thread only: the
        // signature checks behind it can take seconds.
        private static Adb FindAdb()
        {
            var path = AdbLocateForTests != null ? AdbLocateForTests() : Adb.Locate();
            if (path == null) return null;
            try { return new Adb(path); }
            catch { return null; }
        }

        // An ADB found by a worker becomes the window's, unless one is already
        // there (then the extra one is closed).
        private void AdoptAdb(Adb found)
        {
            if (found == null || found == _adb) return;
            if (_adb == null && !_disposedOrClosing) { _adb = found; RefreshAll(); }
            else found.Dispose();
        }

        // ------------------------------------------------------------------
        // Waiting for the emulator off the window's thread
        //
        // Rodar and Gravar of an emulator macro need BlueStacks' answer (its
        // ADB, whether it runs, the Android size), which can take up to the
        // commands' time limits: a slow or stuck ADB froze the whole window
        // for seconds, and with it the emergency key of a screen macro running
        // in the other slot. The question now goes to a worker; the press
        // waits as "Conectando ao BlueStacks" and is then done again from the
        // start with the answer, so everything checked before the wait is
        // checked again after it. Each press has a token: an answer nobody
        // waits for any more (pressed again, the emergency key, another macro
        // in the slot, another mode) is dropped. The editor (Passos) does not
        // wait at all: see OpenEditor.

        internal sealed class EmuProbe
        {
            public Adb Adb;                  // the ADB asked (found now if there was none)
            public bool Running;             // BlueStacks' player is open
            public RenderSurface Surface;    // where the Android picture is (Gravar)
            public bool SizeOk;
            public int W, H;                 // the Android screen
            public string Problem, Error;    // why not, in the ADB's terms
            public string Instance;          // with several open, the one chosen (the one in front)
            public bool Aimed;               // the instance was chosen again by this probe
            public int AimPort, AimPid;      // ...this one (a run pins it)
            public int SizePid;              // the player W x H was read for (0: not known)
        }

        // For the tests: answers in place of BlueStacks (on the worker, like
        // the real one; null in the app). The flag: the surface is wanted.
        internal static Func<bool, EmuProbe> EmuProbeForTests = null;
        // For the tests: told, for each probe, whether it may choose the
        // instance again (false while something runs on the emulator).
        internal static Action<bool> ProbeAimForTests = null;

        private int _probeToken;
        private readonly int[] _playProbe = new int[2];        // per slot: the Rodar waiting (0: none)
        private readonly Macro[] _playProbeMacro = new Macro[2];
        private int _recordProbe;                              // the Gravar waiting
        private int _recordProbeSlot;
        private Macro _recordProbeMacro;

        private bool Probing { get { return _playProbe[0] != 0 || _playProbe[1] != 0 || _recordProbe != 0; } }

        // The Android size last read off the window's thread (Empty: none),
        // and the player it was read for. The editor maps its points with it
        // instead of asking ADB each time, on that player's window.
        private Size _emuSize = Size.Empty;
        private int _emuSizePid;
        private bool _emuSizeReading;

        private void RunEmuProbe(bool withSurface, Action<EmuProbe> done)
        {
            var adb = _adb;
            // The instance is chosen again only with nothing running on the
            // emulator: a run keeps the one it started on.
            bool mayAim = !EmulatorBusy;
            if (ProbeAimForTests != null) ProbeAimForTests(mayAim);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var probe = new EmuProbe();
                try
                {
                    if (EmuProbeForTests != null) probe = EmuProbeForTests(withSurface) ?? new EmuProbe();
                    else
                    {
                        probe.Adb = adb ?? FindAdb();
                        probe.Running = Emulator.IsRunning();
                        if (probe.Adb != null && probe.Running)
                        {
                            if (mayAim)
                            {
                                probe.Instance = Emulator.Aim(probe.Adb, out probe.AimPort, out probe.AimPid);
                                probe.Aimed = true;
                            }
                            if (withSurface)
                            {
                                probe.Surface = Emulator.Locate(probe.Adb);
                                probe.SizeOk = probe.Surface != null && !probe.Surface.Minimized;
                                if (probe.SizeOk) { probe.W = probe.Surface.AndroidW; probe.H = probe.Surface.AndroidH; probe.SizePid = probe.Surface.Pid; }
                            }
                            else probe.SizeOk = probe.Adb.TryGetScreenSizeOf(out probe.W, out probe.H, out probe.SizePid);
                            probe.Problem = probe.Adb.DeviceProblem;
                            probe.Error = probe.Adb.LastError;
                        }
                    }
                }
                catch { }
                var answer = probe;
                if (!TryPost(delegate
                    {
                        AdoptAdb(answer.Adb);
                        if (answer.SizeOk) { _emuSize = new Size(answer.W, answer.H); _emuSizePid = answer.SizePid; }
                        if (!_disposedOrClosing) done(answer);
                    }))
                    if (answer.Adb != null && answer.Adb != adb) answer.Adb.Dispose();
            });
        }

        // The size again, in the background, for the editor's next look.
        private void RequestEmuSize()
        {
            if (_emuSizeReading || _adb == null || _disposedOrClosing) return;
            _emuSizeReading = true;
            RunEmuProbe(false, delegate(EmuProbe probe)
            {
                _emuSizeReading = false;
                if (!probe.SizeOk) _emuSize = Size.Empty;
            });
        }

        // The press is waiting: said on the slot, and in the window when it is
        // the selected one, with the way to cancel.
        private void ShowWaiting(int index, string again)
        {
            var slot = _slots[index];
            slot.Status = "Conectando ao BlueStacks";
            if (index == _sel)
            {
                SetStatus("Conectando ao BlueStacks", _theme.Muted);
                lblInfo.Text = "Esperando o BlueStacks responder. " + again;
            }
            RefreshSlots();
            UpdateRunControls();
            UpdateCompact();
        }

        // Every press still waiting for the emulator is let go; its answer,
        // when it comes, is dropped. True when there was one.
        private bool CancelProbes(string why)
        {
            if (!Probing) return false;
            for (int i = 0; i < 2; i++)
            {
                if (_playProbe[i] == 0) continue;
                _playProbe[i] = 0;
                _playProbeMacro[i] = null;
                DropPendingRehearsal(i);
                LetGoOfPageAsk(i);   // 3.5.8
                _slots[i].Status = why;
            }
            if (_recordProbe != 0)
            {
                _recordProbe = 0;
                _recordProbeMacro = null;
                _recordAsNew = _recordFresh = false;
                _slots[_recordProbeSlot].Status = why;
            }
            SetStatus(why, _theme.Text);
            lblInfo.Text = "Nada foi iniciado.";
            RefreshSlots();
            UpdateRunControls();
            UpdateCompact();
            ReturnLoan(false);
            ReturnFlowSession(false);
            return true;
        }

        private void BeginPlayProbe(int index, Macro macro)
        {
            int token = ++_probeToken;
            _playProbe[index] = token;
            _playProbeMacro[index] = macro;
            ShowWaiting(index, "Aperte Rodar de novo para cancelar.");
            RunEmuProbe(false, delegate(EmuProbe probe)
            {
                if (_playProbe[index] != token) return;
                var asked = _playProbeMacro[index];
                _playProbe[index] = 0;
                _playProbeMacro[index] = null;
                // Another macro in the slot now: the press was for the other one.
                if (_slots[index].Macro != asked) { DropPendingRehearsal(index); LetGoOfPageAsk(index); _slots[index].Status = "Pronto"; RefreshSlots(); UpdateRunControls(); ReturnLoan(false); ReturnFlowSession(false); return; }
                StartPlaying(index, false, probe);
                LetGoOfPageAsk(index);   // 3.5.8: used by the start or its refusal (or by nothing: let go)
                LetGoOfWaiting(index);
                // This response was consumed. A concurrent refusal before
                // StartFlow (recording/camera work, for example) has no
                // Finished event to release the independent descriptor.
                // Never clear a running/newly probed session or its studies.
                if (IsFlowSession(_slots[index]) && !_slots[index].Running && _playProbe[index] == 0)
                    DropPendingRehearsal(index);
                ReturnFlowSession(false);
            });
        }

        // The answer came and nothing started, nor said why (a recording under
        // way, say): the slot does not stay on "Conectando ao BlueStacks".
        private void LetGoOfWaiting(int index)
        {
            var slot = _slots[index];
            if (slot.Running || _recording && index == _sel || slot.Status != "Conectando ao BlueStacks") return;
            slot.Status = "Pronto";
            RefreshSlots();
            UpdateRunControls();
            UpdateCompact();
        }

        private void BeginRecordProbe()
        {
            int token = ++_probeToken;
            _recordProbe = token;
            _recordProbeSlot = _sel;
            _recordProbeMacro = _macro;
            ShowWaiting(_sel, StopKey.Length > 0 ? StopKey + " cancela." : "Use Cancelar para interromper.");
            RunEmuProbe(true, delegate(EmuProbe probe)
            {
                if (_recordProbe != token) return;
                _recordProbe = 0;
                int slot = _recordProbeSlot;
                var asked = _recordProbeMacro;
                _recordProbeMacro = null;
                // Another slot, macro or mode now: that press was for something else.
                if (_sel != slot || _macro != asked || Desktop)
                {
                    _recordAsNew = _recordFresh = false;
                    _slots[slot].Status = "Pronto";
                    RefreshSlots();
                    UpdateRunControls();
                    return;
                }
                StartRecording(probe);
                if (!_recording) _recordAsNew = _recordFresh = false;
                LetGoOfWaiting(slot);
            });
        }

        private void CheckEmulatorAsync()
        {
            if (_disposedOrClosing) return;
            // Before the window has a handle the answer cannot be delivered,
            // and the flag stayed set for the whole session: the chip said
            // "verificando..." forever (and, up to 2.9.2, Rodar refused). The
            // RefreshAll in OnHandleCreated comes back here in time.
            if (!IsHandleCreated) return;
            // An explicit retry belongs to the emulator panel even when the
            // other (PC) panel still has the keyboard and owns the chip.
            if (_emuChecking || (ChipIsScreen && !_emuAsked) || EmulatorBusy || _recording || Probing) return;
            // Looking for an ADB not found before, at most every 20 s, is done
            // by the worker too.
            bool search = _adb == null && (DateTime.UtcNow - _lastAdbSearch).TotalSeconds >= 20;
            if (search) _lastAdbSearch = DateTime.UtcNow;
            _emuChecking = true;
            var adb = _adb;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool running = false, dev = false;
                int w = 0, h = 0, sizePid = 0;
                string problem = null, detail = null, which = null;
                Adb found = null;
                try
                {
                    if (_disposedOrClosing) return;
                    if (adb == null && search) adb = found = FindAdb();
                    running = Emulator.IsRunning();
                    if (running && adb != null)
                    {
                        if (_disposedOrClosing) return;
                        // Nothing runs on the emulator here (checked above):
                        // with several open, the one in front is the one.
                        which = Emulator.Aim(adb);
                        dev = adb.HasDevice();
                        if (dev && !_disposedOrClosing) adb.TryGetScreenSizeOf(out w, out h, out sizePid);
                        else
                        {
                            problem = adb.DeviceProblem;
                            // The ADB server's own words, when it failed, under the explanation.
                            detail = adb.LastError + (string.IsNullOrEmpty(adb.ServerDetail) ? "" : "\n" + adb.ServerDetail);
                        }
                    }
                }
                catch { }
                // Whatever happens, the flag comes down: in the answer, or
                // here when the answer could not even be queued.
                if (!TryPost(delegate
                    {
                        try
                        {
                            AdoptAdb(found);
                            _emuSize = running && dev && w > 0 && h > 0 ? new Size(w, h) : Size.Empty;
                            _emuSizePid = sizePid;
                            if (!_disposedOrClosing && (!ChipIsScreen || _emuAsked)) ApplyEmuStatus(running, dev, w, h, problem, detail, which);
                        }
                        finally { _emuChecking = false; }
                        if (!_disposedOrClosing) EmulatorAnswered(running && dev);
                    }))
                {
                    _emuAsked = _emuChecking = false;
                    if (found != null) found.Dispose();
                }
            });
        }

        // The chip says what is actually wrong. "ADB desligado" used to be the
        // answer to every missing device, which sent people to a setting that
        // was already on when the real cause was elsewhere.
        private void ApplyEmuStatus(bool running, bool device, int w, int h, string problem, string detail)
        {
            ApplyEmuStatus(running, device, w, h, problem, detail, null);
        }

        // `which`: with several instances open, the one in front, the one used.
        private void ApplyEmuStatus(bool running, bool device, int w, int h, string problem, string detail, string which)
        {
            string tip = "";
            string text;
            int tone;   // 0 danger, 1 muted, 2 warning, 3 success
            if (_adb == null) { tone = 0; text = "BlueStacks não encontrado"; tip = Adb.LastLocateReason ?? ""; }
            else if (!running) { tone = 1; text = "BlueStacks fechado"; }
            else if (!device)
            {
                tone = 2;
                text = string.IsNullOrEmpty(problem) ? "Aguardando o BlueStacks" : problem;
                tip = detail ?? "";
            }
            else
            {
                tone = 3;
                text = w > 0 ? "BlueStacks aberto · tela de " + w + "×" + h : "BlueStacks aberto";
                if (!string.IsNullOrEmpty(which))
                    tip = "Mais de uma instância aberta: rodar e gravar usam a da frente, \"" + which + "\". " +
                          "Traga para a frente a que você quer antes de apertar.";
            }
            _emuChipText = text;
            _emuChipTone = tone;
            _emuChipTip = tip;
            if (!ChipIsScreen) ShowEmuChip();
        }

        // The last answer of the emulator check. Shown again when the chip
        // comes back to the emulator: while an emulator macro runs no check
        // runs (the macro owns ADB), and a placeholder then stayed on
        // "verificando..." for the whole run.
        private string _emuChipText, _emuChipTip;
        private int _emuChipTone;

        // ------------------------------------------------------------------
        // Files, editor, settings

        private void LoadInitialMacro()
        {
            MacroLibrary.Ensure();
            MacroLibrary.SweepWatchLogs();

            // First run of this version: the one loose macro becomes the first
            // named macro in the library, carrying the app-wide speed and
            // repeat that used to live in the settings.
            // Not with defaults that stand in for a settings.json that could
            // not be read: its Migrated25 is unknown, and each start copied the
            // old macro into the library once more.
            if (!_settings.Migrated25 && !Settings.WriteBlocked)
            {
                var old = string.IsNullOrEmpty(_settings.LastMacroPath)
                    ? Settings.DefaultMacroPath : _settings.LastMacroPath;
                bool migrationReady = true;
                string migrationError = null;
                try
                {
                    // Do not guard this with File.Exists: Macro.Load can
                    // recover a complete .recovery.bak if a crash happened
                    // between compatibility-fallback renames.
                    var m = Macro.Load(old);
                    bool sourceExists = File.Exists(old);
                    if (m == null && !string.Equals(Path.GetFullPath(old), Path.GetFullPath(Settings.DefaultMacroPath),
                                                     StringComparison.OrdinalIgnoreCase))
                    {
                        var fallback = Macro.Load(Settings.DefaultMacroPath);
                        if (fallback != null || File.Exists(Settings.DefaultMacroPath))
                        {
                            old = Settings.DefaultMacroPath;
                            m = fallback;
                            sourceExists = File.Exists(old);
                        }
                    }
                    if (sourceExists && m == null)
                        throw new InvalidDataException("O macro antigo não pôde ser lido.");
                    if (m != null && m.HasContent)
                    {
                        m.Speed = _settings.Speed;
                        m.LoopMode = _settings.LoopMode;
                        m.MaxMinutes = _settings.MaxMinutes;
                        _settings.Slot1Path = MacroLibrary.Save(m, MacroLibrary.Suggest(m));
                    }
                }
                catch (Exception ex)
                {
                    migrationReady = false;
                    migrationError = ex.Message;
                }
                if (migrationReady)
                {
                    _settings.Migrated25 = true;
                    if (!_settings.Save())
                    {
                        _settings.Migrated25 = false;
                        migrationError = Settings.LastSaveError ?? "Não consegui salvar settings.json.";
                    }
                }
                if (!string.IsNullOrEmpty(migrationError))
                    _startupWarning = "O macro antigo foi preservado, mas ainda não consegui concluir a migração: " + migrationError;
            }

            LoadInto(_slots[0], _settings.Slot1Path);
            LoadStoredFlow(_slots[0], _settings.Slot1Flow);
            _slots[0].Before = _settings.Slot1Before ?? ""; _slots[0].LastAuto = _settings.Slot1Auto ?? "";
            _slots[1].Before = _settings.Slot2Before ?? ""; _slots[1].LastAuto = _settings.Slot2Auto ?? "";
            _slots[0].LastEmu = _settings.Slot1Emu ?? ""; _slots[0].LastPc = _settings.Slot1Pc ?? "";
            _slots[1].LastEmu = _settings.Slot2Emu ?? ""; _slots[1].LastPc = _settings.Slot2Pc ?? "";
            ValidateStoredReferences(_slots[0]);
            ValidateStoredReferences(_slots[1]);
            if (_settings.TwoSlots)
            {
                _slots[1].Used = true;
                LoadInto(_slots[1], _settings.Slot2Path);
                LoadStoredFlow(_slots[1], _settings.Slot2Flow);
                if (_slots[1].Macro.IsEmpty && string.IsNullOrEmpty(_slots[1].Path))
                    _slots[1].Macro.Target = _slots[0].Macro.IsDesktop ? "emulator" : "desktop";
            }
            OrientEmptyOtherSlot(0, _slots[0].Macro);
            OrientEmptyOtherSlot(1, _slots[1].Macro);
            _sel = _settings.SelectedSlot == 1 && TwoSlots ? 1 : 0;

            if (TwoSlots)
            {
                string conflict;
                if (!CanUseInSlot(1, _slots[1].Macro, _slots[1].Path, out conflict))
                {
                    PutBlankMacroInSlot(1, UsesMouse(_slots[0].Macro) ? "emulator" : "desktop");
                    _sel = 0;
                    _startupWarning = conflict + " Ele continua na Biblioteca; só saiu do Controle.";
                    PersistSlots();
                }
            }

            FollowFlowKind();

            // The name and the steps are right above, in the card; the line
            // under the status is for news and help.
            var cur = Sel.Macro;
            lblInfo.Text = "";
        }

        private static bool LoadInto(Slot slot, string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                // Macro.Load can use a complete recovery backup left by an
                // interrupted atomic fallback even when the primary path is
                // temporarily absent, so never pre-filter with File.Exists.
                var m = Macro.Load(path);
                if (m == null || m.IsEmpty) return false;
                if (string.IsNullOrEmpty(m.Name)) m.Name = Path.GetFileNameWithoutExtension(path);
                DropFlow(slot);
                slot.Macro = m;
                slot.Path = path;
                slot.Dirty = false;
                return true;
            }
            catch { return false; }
        }

        // Hidden type-switch references are conveniences, never authority.
        // A stale/wrong-type path is forgotten without touching its file.
        private static void ValidateStoredReferences(Slot slot)
        {
            if (!string.IsNullOrEmpty(slot.Before))
            {
                Macro m = null;
                try { m = Macro.Load(slot.Before); } catch { }
                if (m == null || m.IsAutoClick) slot.Before = "";
            }
            if (!string.IsNullOrEmpty(slot.LastAuto))
            {
                Macro m = null;
                try { m = Macro.Load(slot.LastAuto); } catch { }
                if (m == null || !m.IsAutoClick) slot.LastAuto = "";
            }
            if (!string.IsNullOrEmpty(slot.LastEmu))
            {
                Macro m = null;
                try { m = Macro.Load(slot.LastEmu); } catch { }
                if (m == null || m.IsEmpty || !MacroMatchesTarget(m, "emulator")) slot.LastEmu = "";
            }
            if (!string.IsNullOrEmpty(slot.LastPc))
            {
                Macro m = null;
                try { m = Macro.Load(slot.LastPc); } catch { }
                if (m == null || m.IsEmpty || !MacroMatchesTarget(m, "desktop")) slot.LastPc = "";
            }
        }

        // Each mode remembers the last saved item the slot held. Called before
        // a slot changes content and again when the slots are persisted.
        private static void RememberSlotMacro(Slot slot)
        {
            if (slot == null || string.IsNullOrEmpty(slot.Path) || !slot.Macro.HasContent) return;
            if (slot.Macro.IsAutoClick) slot.LastAuto = slot.Path;
            else if (slot.Macro.IsDesktop) slot.LastPc = slot.Path;
            else slot.LastEmu = slot.Path;
        }

        private static void ForgetForTarget(Slot slot, string target)
        {
            if (target == "desktop") slot.LastPc = ""; else slot.LastEmu = "";
        }

        // The remembered macro for `target`, if it still exists, still is of
        // that mode and may share the slots with the other one. A stale
        // memory is forgotten here, never trusted.
        private Macro TryRecallForTarget(int index, string target, out string path)
        {
            var slot = _slots[index];
            path = target == "desktop" ? slot.LastPc : slot.LastEmu;
            if (string.IsNullOrEmpty(path)) return null;
            Macro m = null;
            try { m = Macro.Load(path); } catch { m = null; }
            string conflict;
            if (m == null || m.IsEmpty || !MacroMatchesTarget(m, target) || !CanUseInSlot(index, m, path, out conflict))
            {
                ForgetForTarget(slot, target);
                path = "";
                return null;
            }
            if (string.IsNullOrEmpty(m.Name)) m.Name = Path.GetFileNameWithoutExtension(path);
            return m;
        }

        // "Palworld  " or "Roblox - Google Chrome" become "Palworld", "Roblox".
        // Falls back to the executable's own description, then its file name.
        private static string FriendlyAppName(string title, string exe)
        {
            var t = (title ?? "").Trim();
            foreach (var sep in new[] { " - ", " – ", " — ", " | " })
            {
                int i = t.LastIndexOf(sep, StringComparison.Ordinal);
                if (i > 0) { t = t.Substring(0, i).Trim(); break; }
            }
            if (t.Length > 0 && t.Length <= 40) return t;
            try
            {
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(info.FileDescription)) return info.FileDescription.Trim();
            }
            catch { }
            return Path.GetFileNameWithoutExtension(exe);
        }

        private static string MacroName(Slot s)
        {
            if (s.HasFlow && !string.IsNullOrEmpty(s.Flow.Name)) return s.Flow.Name;
            if (!string.IsNullOrEmpty(s.Macro.Name)) return s.Macro.Name;
            if (!string.IsNullOrEmpty(s.Path)) return Path.GetFileNameWithoutExtension(s.Path);
            return "Sem nome";
        }

        // The steps dialog's title: the macro's name and mode, and the slot
        // too when there are two (that is the number on the key that runs it).
        internal static string EditorTitleFor(string name, string mode, int index, bool twoSlots)
        {
            string title = (name ?? "") + (string.IsNullOrEmpty(mode) ? "" : " · " + mode);
            return twoSlots ? "lado " + (index + 1) + " · " + title : title;
        }

        // A fresh recording lands in the library under a name straight away.
        // A macro with no name is a macro that gets lost.
        private bool AutoSave() { return AutoSave(Sel); }

        // Saves THAT slot, not whichever one is selected when the save
        // happens. The steps editor holds the macro it opened; asking the
        // selection again at the end is how an edit ends up written over the
        // other slot's file.
        private bool AutoSave(Slot slot)
        {
            slot.Dirty = true;
            // The name given for this save only: one that fails (or does not
            // name a file) never passes it on to the next.
            string newName = _newName;
            _newName = null;
            try
            {
                if (slot.HasFlow) SaveFlowSlot(slot);
                else if (string.IsNullOrEmpty(slot.Path))
                    slot.Path = MacroLibrary.Save(slot.Macro, newName ?? MacroLibrary.Suggest(slot.Macro));
                else
                    MacroLibrary.SaveOver(slot.Macro, slot.Path);
                slot.Dirty = false;
                if (!PersistSlots()) return false;
                return true;
            }
            catch (Exception ex)
            {
                SetStatus("Não consegui salvar", _theme.Danger);
                lblInfo.Text = ex.Message + " A alteração continua aberta; tente salvar uma cópia antes de fechar.";
                return false;
            }
        }

        private bool PersistSlots()
        {
            // 3.5: the slot waiting for a flow's new macro got something else
            // (the person's choice): that stays, and the wait is over.
            if (_flowRecord != null && !_flowRecord.Finishing && !HeldForFlow(_flowRecord.Loan.Index)) _flowRecord = null;
            var choice1 = ControlChoice(0);
            var choice2 = ControlChoice(1);
            if (_flowSession == null)
            {
                OrientEmptyOtherSlot(0, choice1.Macro);
                OrientEmptyOtherSlot(1, choice2.Macro);
            }
            string wasPath1 = _settings.Slot1Path, wasFlow1 = _settings.Slot1Flow;
            string wasPath2 = _settings.Slot2Path, wasFlow2 = _settings.Slot2Flow;
            RememberSlotMacro(choice1);
            RememberSlotMacro(choice2);
            _settings.Slot1Path = choice1.Path;
            _settings.Slot2Path = choice2.Path;
            _settings.Slot1Flow = choice1.HasFlow ? Path.GetFileName(choice1.FlowPath) : "";
            _settings.Slot2Flow = choice2.Used && choice2.HasFlow ? Path.GetFileName(choice2.FlowPath) : "";
            _settings.Slot1Before = choice1.Before; _settings.Slot2Before = choice2.Before;
            _settings.Slot1Auto = choice1.LastAuto; _settings.Slot2Auto = choice2.LastAuto;
            _settings.Slot1Emu = choice1.LastEmu; _settings.Slot2Emu = choice2.LastEmu;
            _settings.Slot1Pc = choice1.LastPc; _settings.Slot2Pc = choice2.LastPc;
            _settings.TwoSlots = choice2.Used;
            _settings.SelectedSlot = _flowSession != null ? _selectionBeforeFlow : _sel;
            _settings.LastMacroPath = choice1.Path;
            // A slot lent to a recording or a rehearsal is saved as it was before
            // the loan: the app dying meanwhile opens with what the person had
            // (it opened with the flow there for good).
            var loan = _loan ?? (_flowRecord != null ? _flowRecord.Loan : null);
            string liveTarget = _settings.Target;
            if (loan != null)
            {
                string flowBefore = loan.FlowBefore.Length > 0 ? Path.GetFileName(loan.FlowBefore) : "";
                if (loan.Index == 0)
                {
                    _settings.Slot1Path = loan.Path; _settings.Slot1Flow = flowBefore; _settings.Slot1Before = loan.Before;
                    _settings.Slot1Auto = loan.LastAuto; _settings.Slot1Emu = loan.LastEmu; _settings.Slot1Pc = loan.LastPc;
                    _settings.LastMacroPath = loan.Path;
                }
                else
                {
                    _settings.Slot2Path = loan.Path; _settings.Slot2Flow = TwoSlots ? flowBefore : ""; _settings.Slot2Before = loan.Before;
                    _settings.Slot2Auto = loan.LastAuto; _settings.Slot2Emu = loan.LastEmu; _settings.Slot2Pc = loan.LastPc;
                }
                if (!TwoSlots && loan.SettingsTarget.Length > 0) _settings.Target = loan.SettingsTarget;
            }
            // 3.5.19: a slot saved with something else than before got it now
            // (Trocar, the Biblioteca, a recording kept, a mode's memory): it
            // goes first in Trocar, the chosen slot's last so it leads. A lent
            // slot is saved as it was, so a rehearsal or a flow's take is not one.
            int other = _settings.SelectedSlot == 1 ? 0 : 1;
            foreach (int i in new[] { other, 1 - other })
            {
                if (i == 0) NoteSlotUse(wasPath1, wasFlow1, _settings.Slot1Path, _settings.Slot1Flow);
                else if (_settings.TwoSlots) NoteSlotUse(wasPath2, wasFlow2, _settings.Slot2Path, _settings.Slot2Flow);
            }
            bool written;
            try { written = _settings.Save(); }
            finally { _settings.Target = liveTarget; }   // the run keeps the one it has
            if (written) return true;
            SetStatus("Não consegui salvar", _theme.Danger);
            lblInfo.Text = (Settings.LastSaveError ?? "Falha ao gravar settings.json") +
                           ". Os macros continuam na biblioteca, mas esta seleção pode não voltar na próxima abertura.";
            return false;
        }

        // A flow counts by its file; a macro alone, by its path (the same
        // macro that was the slot's flow's main is a new use, now alone).
        private void NoteSlotUse(string wasPath, string wasFlow, string path, string flow)
        {
            if (!string.IsNullOrEmpty(flow))
            {
                if (!string.Equals(flow, wasFlow ?? "", StringComparison.OrdinalIgnoreCase)) _settings.NoteFlowUse(flow);
            }
            else if (!string.IsNullOrEmpty(path) && (!SamePath(path, wasPath) || !string.IsNullOrEmpty(wasFlow)))
                _settings.NoteMacroUse(path);
        }

        private void OrientEmptyOtherSlot(int filledIndex, Macro content)
        {
            if (!TwoSlots || content == null || filledIndex < 0 || filledIndex > 1) return;
            // 3.5: a slot waiting for a flow's new macro counts with its kind.
            if (!content.HasContent && !HeldForFlow(filledIndex)) return;
            int otherIndex = 1 - filledIndex;
            var other = _slots[otherIndex];
            if (HeldForFlow(otherIndex)) return;   // 3.5: its kind is the flow's
            if (other.Macro.IsEmpty && string.IsNullOrEmpty(other.Path))
                other.Macro.Target = UsesMouse(content) ? "emulator" : "desktop";
        }

        private bool SaveSlot(int index)
        {
            var slot = _slots[index];
            slot.Dirty = true;
            try
            {
                if (slot.HasFlow) SaveFlowSlot(slot);
                else if (string.IsNullOrEmpty(slot.Path) && slot.Macro.HasContent)
                    slot.Path = MacroLibrary.Save(slot.Macro, MacroLibrary.Suggest(slot.Macro));
                else if (!string.IsNullOrEmpty(slot.Path)) MacroLibrary.SaveOver(slot.Macro, slot.Path);
                slot.Dirty = false;
            }
            catch (Exception ex)
            {
                if (slot == Sel)
                {
                    SetStatus("Não consegui salvar", _theme.Danger);
                    lblInfo.Text = ex.Message + " A alteração continua aberta.";
                }
                return false;
            }
            return PersistSlots();
        }

        // A failed save belongs to the macro currently in that slot. Never
        // overwrite the object/path while Dirty is true: retry first and keep
        // the user on it if storage is still unavailable. "Duplicar" can
        // move the live changes to a fresh writable file.
        private bool EnsureSlotSaved(int index)
        {
            var slot = _slots[index];
            if (!slot.Dirty) return true;
            if (SaveSlot(index)) return true;
            SetStatus("Alteração ainda não salva", _theme.Danger);
            lblInfo.Text = "O macro " + (TwoSlots ? "do lado " + (index + 1) : "daqui") + " não foi trocado. Libere o disco ou o arquivo, ou use Duplicar.";
            return false;
        }

        private bool EnsureAllSlotsSaved()
        {
            for (int i = 0; i < 2; i++)
                if ((i == 0 || _slots[i].Used) && !EnsureSlotSaved(i)) return false;
            return true;
        }

        // ------------------------------------------------------------------
        // Slots

        // Clicking a row picks that macro; clicking an empty one goes straight
        // to the list, because "Escolher macro..." has to do what it says.
        private void ClickSlot(int index)
        {
            if (_recording) return;
            SelectSlot(index);
            var s = _slots[index];
            if (s.Macro.IsEmpty && string.IsNullOrEmpty(s.Path)) OpenPicker(btnSwap);
        }

        // The game's icon for a screen macro; the emulator's own for the rest.
        private Image IconOf(Macro m)
        {
            if (m.IsBound) return MacroLibrary.IconFor(m.AppProcess, m.AppExe);
            if (!m.IsDesktop && _adb != null) return MacroLibrary.IconFor("bluestacks", Emulator.PlayerExePath(_adb));
            return null;
        }

        private void SelectSlot(int index)
        {
            if (index < 0 || index > 1 || index == _sel || _recording) return;
            CancelCamera("Outro lado escolhido");
            if (index == 1 && !TwoSlots) return;
            _retryNewFor = null;
            _sel = index;
            picker.Close();
            bool persisted = PersistSlots();
            RefreshAll();
            if (persisted && !ShowRecovery())
            {
                SetStatus(Sel.Status, StatusColorFor(_mode, Sel.State));
                lblInfo.Text = Sel.Macro.IsEmpty ? "Escolha um macro ou grave um novo." : "";
            }
        }

        private void AddSecondSlot()
        {
            if (_cameraBusy) { CameraNotice("Aguarde o ajuste", "Cancele o ajuste de câmera antes de abrir outro lado."); return; }
            CancelCamera(null);
            if (TwoSlots || _recording) return;   // slot 1 may keep running while slot 2 is set up
            _slots[1].Used = true;
            PutBlankMacroInSlot(1, UsesMouse(_slots[0].Macro) ? "emulator" : "desktop");
            _sel = 1;
            ApplyLayout();
            bool persisted = PersistSlots();
            bool hotkeysReady = RegisterHotkeys();
            RefreshAll();
            if (persisted && hotkeysReady && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdPlay2))
            {
                SetStatus("Escolha o segundo macro", _theme.Text);
                lblInfo.Text = _slots[1].Macro.IsDesktop
                    ? "Aqui só entra um macro da tela do PC."
                    : "Aqui só entra um macro do emulador.";
                // (The wide Controle asks it on the new side itself.)
                if (!WideFull) OpenPicker(btnSwap);
            }
            else if (!hotkeysReady || _hotkeys == null || !_hotkeys.IsOn(HotkeyManager.IdPlay2))
            {
                SetStatus("Tecla do lado 2 em uso", _theme.Warning);
                lblInfo.Text = "Escolha outra na página Teclas para rodar o segundo macro sem o mouse.";
            }
        }

        private void DropSecondSlot()
        {
            // This destructive structural action is only offered for the
            // selected, already-empty second slot. Do not rely on visibility
            // alone: a queued click must never remove another slot.
            if (!TwoSlots || _sel != 1 || _slots[1].Macro.HasContent ||
                !string.IsNullOrEmpty(_slots[1].Path)) return;
            if (_slots[1].Running) return;   // an empty slot cannot run; kept as a guard
            if (!EnsureSlotSaved(1)) return;
            // 3.5: waiting for a flow's new macro, it goes back first; what it
            // had then stays, and so does the slot.
            if (GiveUpFlowRecord(1) && (_slots[1].Macro.HasContent || !string.IsNullOrEmpty(_slots[1].Path)))
            {
                SetStatus("Macro novo deixado de lado", _theme.Text);
                lblInfo.Text = "Nada mudou no fluxo, e o lado 2 voltou ao que tinha.";
                return;
            }
            _slots[1].Used = false;
            PutBlankMacroInSlot(1, "emulator");
            _slots[1].Before = "";
            _slots[1].LastAuto = "";
            _slots[1].LastEmu = "";
            _slots[1].LastPc = "";
            _sel = 0;
            _settings.Target = _slots[0].Macro.IsDesktop ? "desktop" : "emulator";
            ApplyLayout();
            PersistSlots();
            RegisterHotkeys();
            RefreshAll();
        }

        // The list floats over the window instead of pushing it taller, so
        // choosing a macro never changes the window's size.
        private void OpenPicker() { OpenPicker(btnSwap); }

        private bool DialogBlockedByRun()
        {
            if (_cameraBusy)
            {
                SetStatus("Ajuste de câmera em andamento", _theme.Warning);
                lblInfo.Text = "Use a tecla de emergência para cancelar antes de abrir outra função.";
                return true;
            }
            if (_recording) return true;
            if (ProbingBlocks()) return true;
            if (RunningCount == 0) return false;
            SetStatus("Pare os macros antes", _theme.Warning);
            lblInfo.Text = "Enquanto um macro roda, a tecla que para tudo precisa ficar livre.";
            return true;
        }

        // A Rodar or Gravar waiting for BlueStacks' answer starts when it
        // comes: behind a question or the Passos opened meanwhile (the
        // editor's Testar then mixed its taps with the run), or not at all
        // after a Gravar begun in between (the slot stayed on "Conectando").
        // Nothing else starts until it comes, or the press is cancelled.
        private bool ProbingBlocks()
        {
            if (!Probing) return false;
            SetStatus("Conectando ao BlueStacks", _theme.Muted);
            lblInfo.Text = "Espere o BlueStacks responder, ou cancele com " + _settings.RecordKey.Display() + ".";
            return true;
        }

        private static bool UsesMouse(Macro macro)
        {
            return macro != null && (macro.IsDesktop || macro.IsAutoClick);
        }

        // The picker filters the list for convenience, but this is the actual
        // invariant. Every route into a slot and every playback start passes
        // here, including the library dialog and hand-edited settings.json.
        private bool CanUseInSlot(int index, Macro candidate, string path, out string reason)
        {
            reason = null;
            if (!TwoSlots || candidate == null) return true;
            int otherIndex = 1 - index;
            var other = _slots[otherIndex];
            if ((otherIndex == 1 && !other.Used) || (other.Macro.IsEmpty && string.IsNullOrEmpty(other.Path) && !HeldForFlow(otherIndex))) return true;

            if (!string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(other.Path))
            {
                try
                {
                    if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(other.Path), StringComparison.OrdinalIgnoreCase))
                    {
                        reason = "Este já está do outro lado. Escolha outro, ou duplique este.";
                        return false;
                    }
                }
                catch { }
            }

            // A truly blank, unsaved slot is just a place to record into. A
            // loaded empty file, however, still has an identity and target;
            // letting it bypass the checks could put one file in both slots
            // and later overwrite it from either side.
            if (candidate.IsEmpty && string.IsNullOrEmpty(path)) return true;

            if (UsesMouse(candidate) == UsesMouse(other.Macro))
            {
                reason = UsesMouse(candidate)
                    ? "Só um dos dois pode usar o mouse. O outro precisa ser do emulador."
                    : "Só um dos dois pode usar o emulador. O outro precisa ser da tela do PC.";
                return false;
            }
            return true;
        }

        private void LoadIntoSelected(string path)
        {
            if (_flowSession != null && !_flowSession.Running && Probing) CancelProbes("Rodar cancelado");
            if (_cameraBusy) return;
            CancelCamera(null);
            // The rule of the list and of Remover: only an idle slot changes
            // what it holds. Loading into a slot that records or plays wrote
            // over the take, or marked the slot idle with its player still
            // winding down.
            if (_mode != Mode.Idle)
            {
                picker.Close();
                SetStatus("Pare antes de trocar", _theme.Warning);
                lblInfo.Text = "";
                return;
            }
            try
            {
                if (!EnsureSlotSaved(_sel)) return;
                var m = Macro.Load(path);
                if (m == null) throw new Exception("Não é um arquivo de macro.");
                if (m.IsEmpty) throw new Exception("Este macro não tem passos que dê para usar.");
                if (string.IsNullOrEmpty(m.Name)) m.Name = Path.GetFileNameWithoutExtension(path);
                string conflict;
                if (!CanUseInSlot(_sel, m, path, out conflict)) throw new Exception(conflict);
                if (_macro.IsAutoClick && !m.IsAutoClick && !string.IsNullOrEmpty(Sel.Path))
                    Sel.LastAuto = Sel.Path;
                else if (!_macro.IsAutoClick && m.IsAutoClick)
                    Sel.Before = Sel.Path;
                DropFlow(Sel);
                Sel.Macro = m;
                Sel.Path = path;
                Sel.Dirty = false;
                ResetSlotRuntime(Sel);
                if (!TwoSlots && !m.IsAutoClick) _settings.Target = m.Target;
                bool persisted = PersistSlots();
                if (persisted && !ShowRecovery())
                {
                    bool fixedPositions = UsesFixedPositions(m);
                    SetStatus(m.HadUnsafeInput ? "Macro ajustado" : fixedPositions ? "Posições fixas" : "Pronto",
                              m.HadUnsafeInput || fixedPositions ? _theme.Warning : _theme.Text);
                    lblInfo.Text = m.HadUnsafeInput && !string.IsNullOrEmpty(m.ValidationWarning)
                        ? m.ValidationWarning
                        : fixedPositions ? FixedPositionsInfo : "";
                }
                RefreshAll();
            }
            catch (Exception ex)
            {
                SetStatus("Não consegui abrir", _theme.Danger);
                lblInfo.Text = ex.Message;
            }
        }

        // An emulator macro's editor opens at once and never waits for ADB:
        // it maps its points with the Android size read in the background
        // (asked here, as it opens, and again at each look).
        private void OpenEditor() { OpenEditor(-1); }

        private void OpenEditor(int visualStep)
        {
            if (DialogBlockedByRun()) return;
            if (_stepDraft != null) { ResolveStepDraft(); return; }
            CancelCamera(null);
            if (!EnsureRecoveryCopy()) return;
            if (_macro.IsAutoClick) { StartPick(); return; }   // nothing to edit but its window
            // The slot this editor belongs to, captured once: everything
            // below (including the save at the end) acts on it, never on
            // "whichever slot is selected by then".
            Slot editorSlot = Sel;
            string editorPath = editorSlot.Path;
            Macro editorSource = editorSlot.Macro;
            string memoryBefore = VisualMacroFingerprint(editorSource), diskBefore = null;
            try
            {
                if (!string.IsNullOrEmpty(editorPath))
                {
                    editorSource.CheckSource(editorPath);
                    var disk = Macro.Load(editorPath);
                    if (disk == null) throw new IOException("O arquivo do macro não está disponível.");
                    diskBefore = VisualMacroFingerprint(disk);
                }
            }
            catch (Exception ex) { SetStatus("Não consegui abrir", _theme.Danger); lblInfo.Text = ex.Message; return; }
            Action verifyEditorSource = delegate
            {
                if (!ReferenceEquals(editorSlot.Macro, editorSource) || !string.Equals(editorSlot.Path, editorPath, StringComparison.OrdinalIgnoreCase) ||
                    VisualMacroFingerprint(editorSlot.Macro) != memoryBefore)
                    throw new IOException("O macro mudou enquanto os passos estavam abertos. Abra novamente; nada foi sobrescrito.");
                if (!string.IsNullOrEmpty(editorPath))
                {
                    var disk = Macro.Load(editorPath);
                    if (disk == null || VisualMacroFingerprint(disk) != diskBefore)
                        throw new IOException("O arquivo mudou fora do aplicativo. Nada foi sobrescrito.");
                }
            };
            EditSteps(editorSlot.Macro, EditorTitleFor(MacroName(editorSlot), ModeLabel(editorSlot.Macro), _sel, TwoSlots),
                delegate(Macro source, System.Collections.Generic.List<Step> steps)
                {
                    verifyEditorSource();
                    // A macro that flows use: in all of them too, or a copy?
                    string saveChoice = AskSharedSave(editorSlot, "Salvar os passos");
                    if (saveChoice == "cancel")
                    {
                        SetStatus("Edição cancelada", _theme.Text);
                        lblInfo.Text = "Os passos e os fluxos continuam como estavam.";
                        return;
                    }
                    verifyEditorSource();
                    if (saveChoice == "copy") SaveEditAsCopy(editorSlot, steps);
                    else
                    {
                        source.Steps = steps;
                        if (AutoSave(editorSlot)) SetStatus("Passos atualizados", _theme.Text);
                    }
                },
                delegate(string headline, string why) { SetStatus(headline, _theme.Danger); lblInfo.Text = why; }, visualStep);
        }

        private void SetUpEditorTest(EditorForm editor, AdbInput input, string resolution)
        {
            var adb = _adb;
            editor.EndTestKeys = delegate
            {
                if (OnPage && _hotkeys != null && RunningCount == 0) _hotkeys.UnregisterAll();
            };
            editor.PrepareEmulatorTest = delegate(Step step, Func<bool> current, Action<string, Action> done)
            {
                if (RunningCount != 0 || Probing || _recording || adb == null || adb.Pinned || _editorTestPinned)
                { done("Aguarde o fim das outras ações antes de testar no emulador.", null); return; }
                if (OnPage && _hotkeys != null) _hotkeys.Register(_settings.RecordKey, null, null);
                if (_hotkeys == null || !_hotkeys.IsOn(HotkeyManager.IdRecord))
                { done("A tecla de parada não está disponível. Confira a página Teclas.", null); return; }
                RunEmuProbe(true, delegate(EmuProbe probe)
                {
                    if (!current()) return;
                    if (RunningCount != 0 || Probing || _recording || !ReferenceEquals(_editorDialog, editor) ||
                        !editor.ContainsFocus || _hotkeys == null || !_hotkeys.IsOn(HotkeyManager.IdRecord))
                    { done("O editor perdeu o foco ou a tecla de parada. Tente novamente.", null); return; }
                    if (probe == null || !probe.Running || !probe.Aimed || !probe.SizeOk || probe.Surface == null ||
                        probe.Surface.Minimized || probe.AimPid <= 0 || probe.SizePid != probe.AimPid || probe.AimPort <= 0 ||
                        !ReferenceEquals(probe.Adb, adb) || !ReferenceEquals(_adb, adb) || adb.Pinned ||
                        adb.AimPid != probe.AimPid || adb.AimPort != probe.AimPort ||
                        !Native.IsWindow(probe.Surface.MainHwnd) || Native.IsIconic(probe.Surface.MainHwnd) ||
                        Native.ProcessIdOfWindow(probe.Surface.MainHwnd) != probe.AimPid)
                    { done("Não consegui confirmar a janela e o tamanho do emulador. Abra o BlueStacks e tente novamente.", null); return; }
                    string problem = EditorForm.EmulatorTestProblem(step, resolution, probe.W, probe.H);
                    if (problem != null) { done(problem, null); return; }
                    input.SetBounds(probe.W, probe.H);
                    adb.Pin(probe.AimPort, probe.AimPid);
                    _editorTestPinned = true;
                    done(null, delegate { adb.Unpin(); _editorTestPinned = false; });
                });
            };
        }

        // A failed save must not replace a newer slot/file or lose the work.
        // Only retain steps after they are back in the recorded coordinates.
        // Both editors resolve the same draft before accepting more edits.
        private Macro _stepDraft;

        private bool ResolveStepDraft()
        {
            var draft = _stepDraft;
            if (draft == null) return true;
            int choice = Ask("Passos pendentes",
                "Os passos de “" + draft.Name + "” ainda estão na memória. Salve uma cópia para continuar de onde parou. O original e os fluxos serão preservados.",
                new[] { "Voltar", "Descartar", "Salvar cópia" },
                new[] { ButtonRole.Ghost, ButtonRole.DangerOutline, ButtonRole.Accent });
            if (choice == 1) { _stepDraft = null; return true; }
            if (choice != 2) return false;
            try
            {
                bool inLibrary;
                string path = MacroLibrary.SaveStepDraft(draft, out inLibrary);
                _stepDraft = null;
                if (!inLibrary)
                {
                    Ask("Cópia salva em Rascunhos", "A Biblioteca estava indisponível. Para retomar, importe o arquivo pela Biblioteca.\n\n" + path,
                        new[] { "OK" }, new[] { ButtonRole.Neutral });
                    return true;
                }
                string text = "Cópia na Biblioteca: " + Path.GetFileNameWithoutExtension(path);
                if (_page == "fluxos") pageFlows.Notice(text, true);
                else if (_page == "biblioteca") { pageLibrary.ShowAgain(path); pageLibrary.Notice(text, true); }
                else { SetStatus("Cópia salva", _theme.Text); lblInfo.Text = text; }
                return true;
            }
            catch (Exception ex)
            {
                Ask("Não consegui salvar a cópia", ex.Message + " O rascunho continua aberto. Tente de novo em Passos.",
                    new[] { "OK" }, new[] { ButtonRole.Neutral });
                return false;
            }
        }

        // 3.5: a slot's macro (OpenEditor) or a flow's macro file (FlowMacros).
        private void EditSteps(Macro sourceMacro, string title, Action<Macro, System.Collections.Generic.List<Step>> save, Action<string, string> fail, int visualStep = -1)
        {
            if (!sourceMacro.IsDesktop) RequestEmuSize();
            _dialogOpen = true;
            bool editorClosed = false;   // a failure after this is the save's, not the opening's
            try
            {
                bool desktopMacro = sourceMacro.IsDesktop;
                // Every editing path is transactional. The live macro remains
                // untouched until the explicit Salvar action is accepted.
                Macro editMacro = sourceMacro.Clone();
                Rectangle editRectangle = Rectangle.Empty;
                IntPtr editWindow = IntPtr.Zero;
                bool windowMapped = desktopMacro &&
                    (sourceMacro.CoordinateMode == "window" || sourceMacro.CoordinateMode == "client");
                bool boundAbsolute = desktopMacro && sourceMacro.IsBound && !windowMapped;
                var recorded = new Rectangle(sourceMacro.WindowLeft, sourceMacro.WindowTop,
                    sourceMacro.WindowWidth, sourceMacro.WindowHeight);
                // Without the game (closed, other size, elsewhere) the steps
                // are still editable by their numbers, as in 2.7; only the map
                // over the screen needs the live window. Refusing to open the
                // list at all made a closed game block every correction.
                string offline = null;
                Func<int, int, Point> toLive = delegate(int x, int y) { return MapWindowPoint(sourceMacro, editRectangle, x, y); };

                // Finds the game as it was recorded. Null: found, and window-
                // relative steps moved onto the live window (as `toLive` maps
                // them); otherwise why not. Runs when the editor opens, and
                // again from Mostrar / Editar na tela when it opened without
                // the game (minimized then, back now).
                Func<string> findGame = delegate
                {
                    IntPtr window;
                    Rectangle rect = Rectangle.Empty;
                    if (windowMapped)
                    {
                        Rectangle ignoredOuter;
                        bool resolved = TryResolveTargetWindow(sourceMacro, out window, out ignoredOuter) &&
                                        TryCoordinateRectangle(window, sourceMacro.CoordinateMode, out rect);
                        var geometry = resolved ? WindowGeometry.Classify(recorded, rect) : WindowGeometryChange.Invalid;
                        // Playback may scale a proportional window. Editing on
                        // the map is stricter: a scale round-trip can shift
                        // untouched pixels by one, so the map needs the recorded
                        // size (translation is exact and therefore safe).
                        if (!resolved) return EditorOfflineReason(AppIsRunning(sourceMacro));
                        // Each refusal says the thing that is actually wrong:
                        // the window's size, or a step outside the recording.
                        if (geometry != WindowGeometryChange.Unchanged &&
                            geometry != WindowGeometryChange.Translation)
                            return EditorOtherSizeReason(recorded.Size, rect.Size);
                        if (!StepsFitRectangle(editMacro.Steps, recorded)) return EditorStepOutsideRecordedReason;
                        editWindow = window;
                        editRectangle = rect;
                        RemoveUnsafeTracePoints(editMacro.Steps, recorded);
                        TransformEditorCoordinates(editMacro.Steps, toLive);
                        editMacro.Resolution = editRectangle.Width + "x" + editRectangle.Height;
                        return null;
                    }
                    if (boundAbsolute)
                    {
                        if (!TryResolveTargetWindow(sourceMacro, out window, out rect))
                            return EditorOfflineReason(AppIsRunning(sourceMacro));
                        if (!StepsFitRectangle(editMacro.Steps, rect)) return EditorMovedReason;
                        editWindow = window;
                        editRectangle = rect;
                    }
                    return null;
                };
                offline = findGame();

                // A modal editor necessarily owns the foreground. Sending the
                // real mouse from it cannot preserve the same focus guarantees
                // as playback, so desktop steps can be shown/dragged but are
                // not fired from this dialog.
                IMacroInput input = desktopMacro ? null : (_adb != null ? new AdbInput(_adb) : null);
                Func<RenderSurface> locate = delegate
                {
                    if (offline != null) return null;
                    if (windowMapped)
                    {
                        Rectangle current;
                        if (!TryCoordinateRectangle(editWindow, sourceMacro.CoordinateMode, out current) || current != editRectangle ||
                            !WindowMatches(sourceMacro, editWindow)) return null;
                        return RenderSurface.Desktop(editRectangle);
                    }
                    if (boundAbsolute)
                    {
                        Rectangle current;
                        if (!TryWindowRectangle(editWindow, out current) || current != editRectangle ||
                            !WindowMatches(sourceMacro, editWindow)) return null;
                    }
                    if (desktopMacro) return RenderSurface.Desktop();
                    // The Android size read before the editor opened, kept up
                    // to date in the background: ADB is never waited for here.
                    RequestEmuSize();
                    return _adb == null || _emuSize.IsEmpty ? null : Emulator.Locate(_adb, _emuSize.Width, _emuSize.Height, _emuSizePid);
                };
                string noTest = offline ?? (desktopMacro
                    ? "Na tela do PC, use Mostrar para conferir com segurança; Testar fica desativado no editor."
                    : null);
                using (var f = new EditorForm(editMacro, input, Overlay, _theme, _settings, locate, noTest))
                {
                    if (input is AdbInput) SetUpEditorTest(f, (AdbInput)input, editMacro.Resolution);
                    // Say whose steps these are. With two slots the same
                    // dialog opens for either macro, and its refusals name
                    // "the game", which is a different game in each slot.
                    f.MacroLabel = title;
                    // 3.4: the app's own keys never go into a macro; while a key
                    // is chosen they are let go, so the box sees them.
                    f.AppKeyRole = AppKeyRoleOf;
                    f.FreeHotkeys = delegate(bool free)
                    {
                        if (_hotkeys == null) return;
                        if (free && f.TestBusy) f.CancelTest();
                        if (free) _hotkeys.UnregisterAll();
                        else if (!OnPage) RegisterHotkeys();
                    };
                    // "Procurar este botão": captures over this macro's game.
                    f.CaptureGame = delegate(CaptureRequest r, out string why) { return RunCapture(r, sourceMacro, null, out why); };
                    f.GameView = delegate(out string why) { return GameViewFor(sourceMacro, out why); };
                    // A step added by hand starts inside the game, whatever the
                    // editor can see: in the window as it is (online), in the
                    // recorded window, or among the existing steps (fixed
                    // positions have no recorded window). The whole desktop, or
                    // the middle of the resolution, put it outside, and Salvar
                    // then threw every edit away.
                    if (windowMapped) f.NewStepArea = offline == null ? editRectangle : recorded;
                    else if (boundAbsolute) f.NewStepArea = offline == null ? editRectangle : StepsBounds(editMacro.Steps);
                    f.NewStepAmongSteps = boundAbsolute && offline != null;
                    // The same rectangle Salvar is checked against below, so a
                    // step typed outside is pointed out in the editor instead.
                    if (windowMapped) f.AllowedArea = offline == null ? editRectangle : recorded;
                    else if (boundAbsolute && offline == null) f.AllowedArea = editRectangle;
                    // Mostrar and Editar na tela explain with the real cause.
                    f.OfflineReason = offline;
                    // ...and first look for the game again: found now, it is
                    // as if it had been there all along. The steps (and what
                    // Desfazer keeps) move onto the live window, new steps
                    // and Salvar use it, and Salvar maps the steps back.
                    f.RetryOnline = delegate
                    {
                        if (offline == null) return null;
                        string again = findGame();
                        if (again != null) { offline = again; return again; }
                        offline = null;
                        if (windowMapped)
                        {
                            // What Desfazer keeps was never checked against the
                            // recorded window: a number typed outside it and then
                            // corrected. `toLive` refuses such a point (it came
                            // back as 0,0); the window only moved, so every
                            // point moves by the same amount.
                            int dx = editRectangle.Left - recorded.Left, dy = editRectangle.Top - recorded.Top;
                            f.RemapUndo(delegate(System.Collections.Generic.List<Step> steps)
                            {
                                RemoveUnsafeTracePoints(steps, recorded);
                                TransformEditorCoordinates(steps, delegate(int x, int y) { return Shifted(x, y, dx, dy); });
                            });
                        }
                        f.NewStepArea = editRectangle;
                        f.NewStepAmongSteps = false;
                        f.AllowedArea = editRectangle;
                        return null;
                    };
                    PlaceDialog(f);
                    _editorDialog = f;
                    if (visualStep >= 0) f.Shown += delegate { f.BeginInvoke((Action)delegate { if (!f.IsDisposed) f.OpenVisualAtStep(visualStep); }); };
                    f.ShowDialog(this);
                    editorClosed = true;
                    if (f.Accepted && f.Changed)
                    {
                        if (windowMapped && offline == null)
                        {
                            if (!StepsFitRectangle(editMacro.Steps, editRectangle))
                                throw new InvalidOperationException("Um passo ficou fora da área segura da janela. As alterações não foram salvas.");
                            RemoveUnsafeTracePoints(editMacro.Steps, editRectangle);
                            TransformEditorCoordinates(editMacro.Steps,
                                delegate(int x, int y) { return MapBackToRecordedWindow(sourceMacro, editRectangle, x, y); });
                        }
                        else if (windowMapped)
                        {
                            // Edited in the recorded window's own numbers.
                            if (!StepsFitRectangle(editMacro.Steps, recorded))
                                throw new InvalidOperationException("Um passo ficou fora da área gravada da janela. As alterações não foram salvas.");
                            RemoveUnsafeTracePoints(editMacro.Steps, recorded);
                        }
                        else if (boundAbsolute && offline == null)
                        {
                            if (!StepsFitRectangle(editMacro.Steps, editRectangle))
                                throw new InvalidOperationException("Um passo ficou fora da janela vinculada. As alterações não foram salvas.");
                            RemoveUnsafeTracePoints(editMacro.Steps, editRectangle);
                        }
                        editMacro.Resolution = sourceMacro.Resolution;
                        try { save(sourceMacro, editMacro.Steps); }
                        catch (Exception ex)
                        {
                            _stepDraft = editMacro;
                            fail("Passos não salvos", ex.Message + " Rascunho em memória. Abra Passos para salvar uma cópia.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Refused after Salvar ("Um passo ficou fora..."), the headline
                // said the editor had not opened.
                fail(editorClosed ? "Passos não salvos" : "Não consegui abrir", ex.Message);
            }
            finally
            {
                _editorDialog = null;
                _dialogOpen = false;
                RefreshSummary();
            }
        }

        // ------------------------------------------------------------------
        // Helpers

        // Centres a dialog on this window but keeps it on screen: a small main
        // window near the edge would otherwise push half the dialog off it.
        private void PlaceDialog(Form f)
        {
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Left + (Width - f.Width) / 2, y = Top + (Height - f.Height) / 2;
            x = Math.Max(wa.Left, Math.Min(wa.Right - f.Width, x));
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - f.Height, y));
            f.Location = new Point(x, y);
        }

        private void SetStatus(string text, Color color)
        {
            bool repeated = text == _lastStatus;
            if (!repeated) _retryNewFor = null;
            _lastStatus = text;
            _statusWarns = color == _theme.Warning || color == _theme.Danger;
            if (_statusWarns) _fullSaid = "";
            _fullSeen = "";      // 3.6: refused again in the same words, it is said again
            lblStatus.Text = text == "Pronto" ? ReadyWords : text;
            lblStatus.ForeColor = color;
            LayoutStatusRow();   // a long headline takes the chip's room
            UpdateStatusDot();
            if (_compact && _mode == Mode.Idle) UpdateCompact();
            // Setting the same info text again will not raise TextChanged.
            if (repeated && _statusWarns && _mode == Mode.Idle) RefreshFull();
        }

        private Color StatusColorFor(Mode mode, PlayerState st)
        {
            if (mode == Mode.Recording) return _theme.Danger;
            if (mode == Mode.Playing)
            {
                if (st == PlayerState.Paused || st == PlayerState.Countdown) return _theme.Warning;
                return _theme.Success;
            }
            return _theme.Text;
        }

        private static string FormatSpeed(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 0.01) return ((int)Math.Round(v)) + "x";
            return v.ToString("0.#").Replace('.', ',') + "x";
        }

        private static string FormatClock(TimeSpan t)
        {
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }
    }
}
