using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.4: keys in the recording, the strip that says what is going on, the
    // keyboard on the screen, and the computer kept awake while a macro runs.
    public partial class MainForm
    {
        // ------------------------------------------------------------------
        // The app's own keys

        // A key this app listens for, with exactly these modifiers held
        // (MOD_* flags): never recorded, never pressed by a macro. Only the
        // keys really registered count: F7 with one slot is the game's.
        internal bool IsAppKey(int vk, uint mods)
        {
            var s = _settings;
            if (s == null) return false;
            var hk = _hotkeys;
            return OwnKey(s.RecordKey, hk, HotkeyManager.IdRecord, vk, mods)
                || OwnKey(s.PlayKey, hk, HotkeyManager.IdPlay, vk, mods)
                || (TwoSlots && OwnKey(s.PlayKey2, hk, HotkeyManager.IdPlay2, vk, mods));
        }

        private static bool OwnKey(Hotkey key, HotkeyManager hk, int id, int vk, uint mods)
        {
            if (key == null || !key.IsBound || key.Key != vk) return false;
            const uint Mods = Native.MOD_ALT | Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_WIN;
            if ((key.Modifiers & Mods) != (mods & Mods)) return false;
            return hk == null || hk.IsOn(id);
        }

        // Which of the app's keys `vk` with `mods` is, in words, for the
        // editor ("a tecla de gravar"); null for none. The keys it would
        // register, whether or not a key window has them let go right now.
        internal string AppKeyRoleOf(int vk, uint mods)
        {
            var s = _settings;
            if (s == null) return null;
            if (OwnKey(s.RecordKey, null, HotkeyManager.IdRecord, vk, mods)) return "a tecla de gravar";
            if (OwnKey(s.PlayKey, null, HotkeyManager.IdPlay, vk, mods)) return "a tecla de rodar";
            if (TwoSlots && OwnKey(s.PlayKey2, null, HotkeyManager.IdPlay2, vk, mods)) return "a tecla de rodar o segundo macro";
            return null;
        }

        // The keys of the app that are live now, as the Teclas page writes them.
        private List<string> LiveAppKeys()
        {
            var list = new List<string>();
            var s = _settings;
            if (s == null) return list;
            if (OwnKeyLive(s.RecordKey, HotkeyManager.IdRecord)) list.Add(s.RecordKey.Display());
            if (OwnKeyLive(s.PlayKey, HotkeyManager.IdPlay)) list.Add(s.PlayKey.Display());
            if (TwoSlots && OwnKeyLive(s.PlayKey2, HotkeyManager.IdPlay2)) list.Add(s.PlayKey2.Display());
            return list;
        }

        private bool OwnKeyLive(Hotkey key, int id)
        {
            return key != null && key.IsBound && (_hotkeys == null || _hotkeys.IsOn(id));
        }

        // "Não entram: Shift + 6, Shift + S e F7 (teclas do app), a tecla
        // Windows e o Alt+Tab."
        internal string AppKeysLine()
        {
            var keys = LiveAppKeys();
            string own = keys.Count == 0 ? "" : JoinWithE(keys) + (keys.Count == 1 ? " (tecla do app), " : " (teclas do app), ");
            return "Não entram: " + own + "a tecla Windows e o Alt+Tab.";
        }

        internal static string JoinWithE(IList<string> items) { return KeyNames.JoinWithE(items); }

        // ------------------------------------------------------------------
        // The recording

        private string _recordGame = "";         // "Roblox", "BlueStacks": the game the take is on
        private string _recordNote;              // something that did not enter, said for a few seconds
        private int _recordNoteUntil;
        private Timer _recordClock;              // the strip's clock, while recording
        private bool _recordByKey;               // the record key started it (the game is the window in front)
        private string _recordInfoPrefix = "";   // "Vai substituir ..." for the first seconds
        private int _recordInfoPrefixUntil;

        private void WireRecorder()
        {
            _recorder.AppKeyFilter = IsAppKey;
            _recorder.StateChanged += delegate
            {
                if (IsDisposed || _mode != Mode.Recording) return;
                QueueRecordingReference();
                RememberRecordGame();
                RefreshRecordingLine();
                PlaceKeysOverlay();
            };
            _recorder.Noted += delegate(string text)
            {
                if (IsDisposed || _mode != Mode.Recording || _pickingApp) return;
                _recordNote = text;
                _recordNoteUntil = Environment.TickCount + 5000;
                RefreshRecordingLine();
            };
            _recorder.KeyLight += delegate(int vk, int scan, bool down)
            {
                var o = _keysOverlay;
                if (o == null || !o.Visible || _keysOverlayMode != "rec") return;
                if (down) o.Art.KeyDown(vk, scan, KeyNames.Name(vk, scan), 0, false);
                else o.Art.KeyUp(vk, scan, false);
                o.Changed();
            };
            _recorder.ButtonLight += delegate(bool right, bool down)
            {
                var o = _keysOverlay;
                if (o == null || !o.Visible || _keysOverlayMode != "rec") return;
                o.Art.Button(right, down);
                o.Changed();
            };
            _recordClock = new Timer { Interval = 250 };
            _recordClock.Tick += delegate
            {
                if (_mode != Mode.Recording || _pickingApp) { _recordClock.Stop(); return; }
                RefreshRecordingLine();
            };
            Disposed += delegate { CancelRecordingReferenceTimer(); DrainMacroFrames(); EndAdjustKeysOverlay(); if (_keysLiveTimer != null) _keysLiveTimer.Dispose(); };
        }

        // The game's name for the strip, once it is known.
        private void RememberRecordGame()
        {
            if (!Desktop) { _recordGame = "BlueStacks"; return; }
            var h = _recorder.GameWindow;
            if (h == IntPtr.Zero) { _recordGame = ""; return; }
            try
            {
                var exe = Native.ExePathOfProcess(Native.ProcessIdOfWindow(h));
                _recordGame = FriendlyAppName(Native.TitleOfWindow(h), exe);
            }
            catch { _recordGame = ""; }
            if (_recordGame == null) _recordGame = "";
        }

        // The recording starts: the clock of the strip, and the keyboard.
        private void BeginRecordingKeys()
        {
            _recordNote = null;
            RememberRecordGame();
            if (_recordClock != null) _recordClock.Start();
            SyncKeysOverlay();
        }

        private void EndRecordingKeys()
        {
            if (_recordClock != null) _recordClock.Stop();
            _recordNote = null;
            _recordByKey = false;
            SyncKeysOverlay();
        }

        // What the strip says while recording: the main words, the rest of the
        // line, and the line below (warn: in the warning colour).
        internal void RecordingTexts(out string main, out string sub, out string line, out bool warn)
        {
            warn = false;
            string game = _recordGame.Length > 0 ? _recordGame : (Desktop ? "jogo" : "BlueStacks");
            var key = _settings.RecordKey;
            bool keyLive = key != null && key.IsBound && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord);
            if (!_recorder.GameChosen)
            {
                main = "Clique no jogo";
                sub = "· para gravar nele";
                line = "Esse clique só escolhe o jogo e não entra no macro." +
                       (keyLive ? " Ou aperte " + key.Display() + " com o jogo na frente." : "");
                return;
            }
            if (_recorder.PreparingGame)
            {
                main = "Guardando a foto do jogo";
                sub = "· " + game;
                line = "Solte os botões e aguarde o sinal para começar os passos.";
                return;
            }
            if (!_recorder.HasStarted)
            {
                main = "Clique no " + game;
                sub = "· para gravar nele";
                line = "Esse clique só traz o " + game + " para a frente e não entra no macro.";
                return;
            }
            if (!_recorder.GameInFront)
            {
                main = "Pausado";
                sub = "· " + game + " saiu da frente";
                var released = _recorder.ReleasedAtPause;
                line = released.Count > 0
                    ? "Soltei " + JoinWithE(released) + ". A gravação espera o jogo voltar."
                    : "A gravação espera o jogo voltar. O tempo fora não conta.";
                warn = true;
                return;
            }
            int n = _recorder.Count;
            main = "Gravando";
            sub = "· " + game + " · " + RecordClock(_recorder.ElapsedMs) + " · " + n + (n == 1 ? " ação" : " ações");
            if (_recordNote != null && unchecked(Environment.TickCount - _recordNoteUntil) < 0)
            {
                line = _recordNote;
                warn = true;
            }
            else line = AppKeysLine();
        }

        // 3.6: the strip's line while recording: what to do now.
        private FlowLineText RecordingLine()
        {
            if (_pickingApp) return new FlowLineText("info", "Esse clique só escolhe onde ele roda", "");
            if (!_recorder.GameChosen) return new FlowLineText("info", "Esse clique só escolhe o jogo", "");
            if (_recorder.PreparingGame) return new FlowLineText("info", "Solte o mouse", "já vai começar");
            string game = _recordGame.Length > 0 ? _recordGame : (Desktop ? "jogo" : "BlueStacks");
            if (!_recorder.HasStarted) return new FlowLineText("info", "Esse clique só traz o jogo para a frente", "");
            if (!_recorder.GameInFront)
            {
                var released = _recorder.ReleasedAtPause;
                return new FlowLineText("info", "O " + game + " saiu da frente", (released.Count > 0 ? "soltei " + JoinWithE(released) + "; " : "") + "volte ao jogo", true);
            }
            if (_recordNote != null && unchecked(Environment.TickCount - _recordNoteUntil) < 0) return new FlowLineText("alert", _recordNote.TrimEnd('.'), "", true);
            var key = _settings.RecordKey;
            bool live = key != null && key.IsBound && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord);
            return new FlowLineText("cursor", "Jogue como sempre", live ? "a mesma tecla termina" : "o botão vermelho termina");
        }

        // 0:08, 1:05, 12:30.
        internal static string RecordClock(long ms)
        {
            long s = Math.Max(0, ms) / 1000;
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        private void RefreshRecordingLine()
        {
            if (_mode != Mode.Recording || _pickingApp) return;
            string main, sub, line;
            bool warn;
            RecordingTexts(out main, out sub, out line, out warn);
            SetStatus(main, main == "Gravando" ? _theme.Danger : _theme.Warning);
            string prefix = unchecked(Environment.TickCount - _recordInfoPrefixUntil) < 0 ? _recordInfoPrefix : "";
            lblInfo.Text = prefix + (main == "Gravando" ? sub.TrimStart('·', ' ') + ". " : "") + line;
            UpdateCompact();
        }

        // ------------------------------------------------------------------
        // The keyboard on the screen

        private KeysOverlay _keysOverlay;
        private string _keysOverlayMode = "";   // "" hidden, "rec", "play", "live", "adjust"
        private readonly int[] _keysPlayRunIds = { int.MinValue, int.MinValue };
        // Windows would not leave it out of the screen's pictures: then it
        // never shows while a macro runs, where a reaction, a button to look
        // for or the guard compares those pictures.
        private bool _keysOverlayInPhotos;
        private KeysAdjustHandle _keysAdjustHandle;
        private Timer _keysAdjustWait;
        private IntPtr _keysAdjustTarget;
        private bool _keysAdjusting;
        internal bool KeysOverlayAdjusting { get { return _keysAdjusting; } }
        internal static Func<IntPtr> AdjustWindowForTests = null;
        private Rectangle _keysAdjustStartBounds;
        private int _keysAdjustStartSize;
        private Timer _keysLiveTimer;
        private readonly Dictionary<int, int> _livePressed = new Dictionary<int, int>();
        private bool _liveLeft, _liveRight;

        // Shows, moves or hides the keyboard for what is going on now.
        private void SyncKeysOverlay()
        {
            if (IsDisposed || _disposedOrClosing) return;
            if (_keysAdjusting)
            {
                if (RunningCount > 0 || _recording) EndAdjustKeysOverlay();
                else return;
            }
            string want = "";
            if (_mode == Mode.Recording && !_pickingApp) { if (_settings.KeysOverlayRecord && !_keysOverlayInPhotos) want = "rec"; }
            else if (PersonPlayingFlow)
            {
                if (RunningCount > 0 && _settings.KeysOverlayRecord && !_keysOverlayInPhotos) want = "live";
            }
            else if (!_keysOverlayInPhotos && (ShowsKeys(0) || ShowsKeys(1))) want = "play";
            if (want.Length == 0)
            {
                StopLiveKeys();
                if (_keysOverlay != null) _keysOverlay.HideOverlay();
                _keysOverlayMode = "";
                return;
            }
            if (_keysOverlay == null || _keysOverlay.IsDisposed) _keysOverlay = new KeysOverlay();
            if (want != _keysOverlayMode)
            {
                _keysOverlay.Art.Clear();
                _keysOverlay.Art.Recording = want == "rec" || want == "live";
                _keysOverlayMode = want;
            }
            if (want == "play")
                for (int i = 0; i < _slots.Length; i++) SyncKeysProducer(i);
            if (want != "live" || LiveGameInFront()) PlaceKeysOverlay();
            else if (_keysOverlay != null) _keysOverlay.HideOverlay();
            if (want == "live" && _keysOverlayMode == "live") StartLiveKeys();
            else StopLiveKeys();
        }

        private bool PersonPlayingFlow
        {
            get { return (_activeTake != null && !_activeTake.MainPlays) || (_activeRehearsal != null && !_activeRehearsal.MainPlays); }
        }

        private IntPtr LiveGameWindow
        {
            get
            {
                int index = _activeTake != null && !_activeTake.MainPlays ? _activeTake.SlotIndex
                          : _activeRehearsal != null && !_activeRehearsal.MainPlays ? _activeRehearsal.SlotIndex : -1;
                return index >= 0 ? _slots[index].TargetWindow : IntPtr.Zero;
            }
        }

        private bool LiveGameInFront()
        {
            IntPtr target = LiveGameWindow;
            IntPtr front = Foreground();
            return target != IntPtr.Zero && front != IntPtr.Zero && Native.GetAncestor(front, Native.GA_ROOT) == target;
        }

        // 3.5.20: whether what runs in this slot lights the keyboard, from the
        // start of the run (a run of clicks only lights the mouse): a flow,
        // run or rehearsed, by "Ao rodar ou testar um fluxo"; a macro by "Ao
        // rodar um macro" (off unless asked for). An auto-clicker never: it
        // clicks by another way, which tells nothing.
        private bool ShowsKeys(int index)
        {
            var slot = _slots[index];
            if (!slot.Running || slot.Macro == null) return false;
            if (slot.HasFlow) return _settings.KeysOverlayPlay;
            if (slot.Macro.IsAutoClick) return false;
            return _settings.KeysOverlayMacro;
        }

        // A slot may stop or change execution while the other keeps the
        // overlay in play mode. A mode-only Clear would leave its keys behind.
        private void SyncKeysProducer(int index)
        {
            if (_keysOverlay == null || _keysOverlay.IsDisposed) return;
            if (!ShowsKeys(index) || _keysPlayRunIds[index] != _slots[index].RunId)
                if (_keysOverlay.Art.ClearProducer(index)) _keysOverlay.Changed();
            _keysPlayRunIds[index] = _slots[index].RunId;
        }

        // Where the keyboard goes: the corner or middle of the settings, on the
        // screen of the game, at that screen's scale. With the strip in the
        // same place, beside it: under it at the top, over it at the bottom.
        internal Rectangle KeysOverlayBounds(KeysArt art, Rectangle screen, Rectangle strip, string pos, int size)
        {
            int dpi = Native.DpiForRect(screen);
            art.Size = size / 100f;
            art.Dpi = dpi / 96f;
            var s = art.Measure();
            return pos == "stay" ? KeysArt.PlaceManual(screen, s, _settings.KeysOverlayX, _settings.KeysOverlayY)
                                 : KeysArt.PlaceOn(screen, s, pos, strip, dpi / 96f);
        }

        private void PlaceKeysOverlay()
        {
            var o = _keysOverlay;
            if (o == null || o.IsDisposed || _keysOverlayMode.Length == 0) return;
            Screen screen;
            var game = _keysOverlayMode == "adjust" ? _keysAdjustTarget
                     : _mode == Mode.Recording ? _recorder.GameWindow : IntPtr.Zero;
            if (game == IntPtr.Zero)
                for (int i = 0; i < 2 && game == IntPtr.Zero; i++)
                    if (_slots[i].Running) game = _slots[i].TargetWindow;
            if (game == IntPtr.Zero && !Desktop && _surface != null && _surface.MainHwnd != IntPtr.Zero) game = _surface.MainHwnd;
            try { screen = game != IntPtr.Zero ? Screen.FromHandle(game) : Screen.FromControl(this); }
            catch { screen = Screen.PrimaryScreen; }
            var strip = _compact && Visible ? Bounds : Rectangle.Empty;
            if (_keysOverlayMode == "adjust") strip = Rectangle.Empty;
            o.Opacity = Math.Max(30, Math.Min(100, _settings.KeysOverlayOpacity)) / 100.0;
            o.Place(KeysOverlayBounds(o.Art, screen.WorkingArea, strip, _settings.KeysOverlayPos, _settings.KeysOverlaySize));
            if (!o.Excluded)
            {
                _keysOverlayInPhotos = true;
                o.HideOverlay();
                _keysOverlayMode = "";
                if (_keysAdjusting) EndAdjustKeysOverlay();
            }
        }

        // The settings page opens this only while idle. It waits for the
        // person to bring the game forward, so a two-monitor setup does not
        // silently choose the MacroTouch window's monitor instead.
        internal bool BeginAdjustKeysOverlay(out string why)
        {
            why = null;
            if (_disposedOrClosing || IsDisposed || _recording || RunningCount != 0 || _pickingApp)
            {
                why = "Pare a gravação e os macros antes de ajustar o teclado.";
                return false;
            }
            if (_keysOverlayInPhotos)
            {
                why = "O Windows não permitiu deixar o teclado fora das fotos; o ajuste no jogo não fica disponível nesta sessão.";
                return false;
            }
            EndAdjustKeysOverlay();
            _keysAdjusting = true;
            if (pageWindow != null) pageWindow.SetKeyboardAdjusting(true);
            _keysAdjustTarget = IntPtr.Zero;
            _keysAdjustWait = new Timer { Interval = 200 };
            int until = unchecked(Environment.TickCount + 120000);
            _keysAdjustWait.Tick += delegate
            {
                if (unchecked(Environment.TickCount - until) >= 0 && _keysAdjustTarget == IntPtr.Zero)
                {
                    EndAdjustKeysOverlay();
                    KeyboardAdjustNotice("O ajuste terminou sem um jogo escolhido. Abra Ajustar no jogo de novo quando quiser.");
                    return;
                }
                WatchAdjustGame();
            };
            _keysAdjustWait.Start();
            return true;
        }

        private void KeyboardAdjustNotice(string message)
        {
            if (pageWindow != null) pageWindow.KeyboardAdjustmentFailed(message);
        }

        private void WatchAdjustGame()
        {
            if (!_keysAdjusting || IsDisposed || _disposedOrClosing || _recording || RunningCount != 0)
            {
                EndAdjustKeysOverlay();
                return;
            }
            IntPtr front = AdjustWindowForTests != null ? AdjustWindowForTests() : Native.GetForegroundWindow();
            IntPtr root = front == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(front, Native.GA_ROOT);
            if (_keysAdjustTarget == IntPtr.Zero)
            {
                if (root == IntPtr.Zero || !Native.IsWindowVisible(root) ||
                    (AdjustWindowForTests == null && Native.ProcessIdOfWindow(root) == Native.ProcessIdOfWindow(Handle))) return;
                _keysAdjustTarget = root;
                _keysOverlayMode = "adjust";
                if (_keysOverlay == null || _keysOverlay.IsDisposed) _keysOverlay = new KeysOverlay();
                _keysOverlay.Art.Clear();
                _keysOverlay.Art.Recording = true;
            }
            if (!Native.IsWindow(_keysAdjustTarget))
            {
                EndAdjustKeysOverlay();
                KeyboardAdjustNotice("O jogo escolhido fechou. Abra Ajustar no jogo novamente.");
                return;
            }
            if (root != _keysAdjustTarget)
            {
                if (_keysOverlay != null && !_keysOverlay.IsDisposed) _keysOverlay.HideOverlay();
                if (_keysAdjustHandle != null && !_keysAdjustHandle.IsDisposed) _keysAdjustHandle.Hide();
                return;
            }
            PlaceKeysOverlay();
            if (_keysOverlayMode != "adjust" || _keysOverlay == null || !_keysOverlay.Visible) return;
            if (_keysAdjustHandle == null || _keysAdjustHandle.IsDisposed)
            {
                _keysAdjustHandle = new KeysAdjustHandle();
                _keysAdjustHandle.DragStarted += delegate(bool resize)
                {
                    _keysAdjustStartBounds = _keysOverlay.Bounds;
                    _keysAdjustStartSize = _settings.KeysOverlaySize;
                };
                _keysAdjustHandle.Dragged += delegate(Point delta, bool resize) { AdjustKeysOverlayBy(delta, resize); };
                _keysAdjustHandle.DragFinished += delegate { SaveAdjustedKeysOverlay(); };
                _keysAdjustHandle.Finished += delegate { EndAdjustKeysOverlay(); };
            }
            var work = Screen.FromHandle(_keysAdjustTarget).WorkingArea;
            if (!_keysAdjustHandle.PlaceNear(_keysOverlay.Bounds, work))
            {
                EndAdjustKeysOverlay();
                KeyboardAdjustNotice("O Windows não permitiu esconder a alça das fotos. O teclado não será ajustado sobre o jogo.");
            }
        }

        private void AdjustKeysOverlayBy(Point delta, bool resize)
        {
            if (!_keysAdjusting || _keysAdjustTarget == IntPtr.Zero || _keysOverlay == null || _keysOverlay.IsDisposed) return;
            var work = Screen.FromHandle(_keysAdjustTarget).WorkingArea;
            if (resize)
            {
                double pxPerTen = Math.Max(12, _keysAdjustStartBounds.Width * 10.0 / Math.Max(1, _keysAdjustStartSize));
                _settings.KeysOverlaySize = Math.Max(60, Math.Min(160, _keysAdjustStartSize + (int)Math.Round(delta.X / pxPerTen) * 10));
                _keysOverlay.Art.Size = _settings.KeysOverlaySize / 100f;
                _keysOverlay.Art.Dpi = Native.DpiForRect(work) / 96f;
                var point = KeysArt.ManualFractions(work, _keysOverlay.Art.Measure(), _keysAdjustStartBounds.Location);
                _settings.KeysOverlayX = point.X;
                _settings.KeysOverlayY = point.Y;
            }
            else
            {
                var point = KeysArt.ManualFractions(work, _keysOverlay.Size,
                    new Point(_keysAdjustStartBounds.X + delta.X, _keysAdjustStartBounds.Y + delta.Y));
                _settings.KeysOverlayX = point.X;
                _settings.KeysOverlayY = point.Y;
            }
            _settings.KeysOverlayPos = "stay";
            PlaceKeysOverlay();
            if (_keysAdjustHandle != null && !_keysAdjustHandle.IsDisposed)
                _keysAdjustHandle.PlaceNear(_keysOverlay.Bounds, work);
        }

        private void SaveAdjustedKeysOverlay()
        {
            if (!_keysAdjusting) return;
            if (pageWindow != null) pageWindow.SyncKeyboardFromSettings();
            string error;
            if (!((IPageHost)this).SaveSettings(out error)) KeyboardAdjustNotice("Não consegui salvar a posição do teclado: " + error);
        }

        internal void EndAdjustKeysOverlay()
        {
            _keysAdjusting = false;
            if (!_disposedOrClosing && !IsDisposed && pageWindow != null && !pageWindow.IsDisposed)
                pageWindow.SetKeyboardAdjusting(false);
            _keysAdjustTarget = IntPtr.Zero;
            if (_keysAdjustWait != null) { _keysAdjustWait.Stop(); _keysAdjustWait.Dispose(); _keysAdjustWait = null; }
            if (_keysAdjustHandle != null) { _keysAdjustHandle.Hide(); _keysAdjustHandle.Dispose(); _keysAdjustHandle = null; }
            if (_keysOverlayMode == "adjust")
            {
                if (_keysOverlay != null && !_keysOverlay.IsDisposed) _keysOverlay.HideOverlay();
                _keysOverlayMode = "";
            }
        }

        // From a slot's player (on the UI thread): a key pressed or let go.
        // 3.5.20: only a slot whose run shows the keyboard lights it (with a
        // flow on one slot and a macro on the other, the macro's keys stay
        // out unless its own choice is on). While the person plays a round
        // the keyboard reads the keys itself (PollLiveKeys), these too.
        private void OnPlayKey(int index, Step key, bool down, bool pause)
        {
            if (key == null) return;
            var o = _keysOverlay;
            if (o == null || !o.Visible || _keysOverlayMode != "play") return;
            SyncKeysProducer(index);
            if (down && !ShowsKeys(index)) return;
            if (down) o.Art.KeyDown(index, key.KeyVk, key.KeyScan, string.IsNullOrEmpty(key.KeyName) ? KeyNames.Name(key.KeyVk, key.KeyScan) : key.KeyName,
                                    key.KindValue == StepKind.Down ? key.PlannedHoldMs : 0, pause);
            else o.Art.KeyUp(index, key.KeyVk, key.KeyScan, pause);
            o.Changed();
        }

        private void OnPlayButton(int index, bool right, bool down)
        {
            var o = _keysOverlay;
            if (o == null || !o.Visible || _keysOverlayMode != "play") return;
            SyncKeysProducer(index);
            if (down && !ShowsKeys(index)) return;
            o.Art.Button(index, right, down);
            o.Changed();
        }

        // 3.5.20: one of the keyboard's choices changed (Janela, the Controle's
        // Como rodar, the Fluxos page's): a run going on shows or hides it now.
        internal void KeysOverlayChoiceChanged() { SyncKeysOverlay(); }

        // In "você joga" no macro-recorder hook is installed: a slow UI
        // paint must never hold the game's input thread. Sampling is visual
        // only, while the chosen game is in front; a very short tap may not
        // light, but the input itself is never delayed by the overlay.
        internal static Func<int, short> LiveKeyStateForTests = null;
        private static readonly List<KeyValuePair<int, int>> LiveKeys = BuildLiveKeys();

        private static List<KeyValuePair<int, int>> BuildLiveKeys()
        {
            var keys = new List<KeyValuePair<int, int>>();
            var scans = new HashSet<int>();
            for (int vk = 8; vk < 255; vk++)
            {
                if (vk == KeyNames.VK_SHIFT || vk == KeyNames.VK_CONTROL || vk == KeyNames.VK_MENU) continue;
                int scan = KeyNames.ScanOf(vk);
                if (KeysArt.CapOf(vk, scan) < 0 || (scan != 0 && !scans.Add(scan))) continue;
                keys.Add(new KeyValuePair<int, int>(vk, scan));
            }
            return keys;
        }

        private void StartLiveKeys()
        {
            if (_keysLiveTimer == null)
            {
                _keysLiveTimer = new Timer { Interval = 30 };
                _keysLiveTimer.Tick += delegate { PollLiveKeys(); };
            }
            if (!_keysLiveTimer.Enabled) _keysLiveTimer.Start();
        }

        private void StopLiveKeys()
        {
            if (_keysLiveTimer != null) _keysLiveTimer.Stop();
            _livePressed.Clear();
            _liveLeft = _liveRight = false;
        }

        private void ReleaseLiveKeys()
        {
            var o = _keysOverlay;
            if (o == null || o.IsDisposed) { _livePressed.Clear(); _liveLeft = _liveRight = false; return; }
            bool changed = _livePressed.Count > 0 || _liveLeft || _liveRight;
            foreach (var key in _livePressed) o.Art.KeyUp(key.Key, key.Value, false);
            _livePressed.Clear();
            if (_liveLeft) o.Art.Button(false, false);
            if (_liveRight) o.Art.Button(true, false);
            _liveLeft = _liveRight = false;
            if (changed) o.Changed();
        }

        private void PollLiveKeys()
        {
            if (_keysOverlayMode != "live" || !PersonPlayingFlow || RunningCount == 0 || _disposedOrClosing)
            {
                SyncKeysOverlay();
                return;
            }
            if (!LiveGameInFront())
            {
                ReleaseLiveKeys();
                if (_keysOverlay != null) _keysOverlay.HideOverlay();
                return;
            }
            var o = _keysOverlay;
            if (o == null || o.IsDisposed) return;
            if (!o.Visible) PlaceKeysOverlay();
            if (!o.Visible || _keysOverlayMode != "live") return;
            var read = LiveKeyStateForTests;
            var now = new HashSet<int>();
            bool changed = false;
            foreach (var key in LiveKeys)
            {
                bool down = ((read != null ? read(key.Key) : Native.GetAsyncKeyState(key.Key)) & 0x8000) != 0;
                if (!down) continue;
                now.Add(key.Key);
                if (_livePressed.ContainsKey(key.Key)) continue;
                _livePressed[key.Key] = key.Value;
                o.Art.KeyDown(key.Key, key.Value, KeyNames.Name(key.Key, key.Value), 0, false);
                changed = true;
            }
            var released = new List<int>();
            foreach (var key in _livePressed) if (!now.Contains(key.Key)) released.Add(key.Key);
            foreach (int vk in released) { o.Art.KeyUp(vk, _livePressed[vk], false); _livePressed.Remove(vk); changed = true; }
            bool left = ((read != null ? read(0x01) : Native.GetAsyncKeyState(0x01)) & 0x8000) != 0;
            bool right = ((read != null ? read(0x02) : Native.GetAsyncKeyState(0x02)) & 0x8000) != 0;
            if (left != _liveLeft) { o.Art.Button(false, left); _liveLeft = left; changed = true; }
            if (right != _liveRight) { o.Art.Button(true, right); _liveRight = right; changed = true; }
            if (changed) o.Changed();
        }

        // ------------------------------------------------------------------
        // The computer stays awake while a macro runs (3.4). The screen may
        // still turn off: only sleep is held back, and only while something
        // runs. Windows takes the request back when the app closes.

        private bool _keptAwake;
        private string _powerNote = "";

        // For the tests: what Windows is asked (null in the app: Windows itself).
        internal static Func<uint, uint> SetExecutionStateForTests = null;

        private void SyncKeepAwake()
        {
            SetKeepAwake(RunningCount > 0 && !_disposedOrClosing);
            // A failed release must also be retried after the last slot stops.
            SyncClockTimer();
        }

        private void SetKeepAwake(bool want)
        {
            string oldNote = _powerNote;
            if (want == _keptAwake)
            {
                _powerNote = "";
                RefreshPowerNote(oldNote);
                return;
            }
            bool accepted = false;
            try
            {
                uint flags = want ? Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED : Native.ES_CONTINUOUS;
                uint previous = SetExecutionStateForTests != null
                    ? SetExecutionStateForTests(flags) : Native.SetThreadExecutionState(flags);
                accepted = previous != 0; // NULL is failure, not the previous "off" state.
            }
            catch { }
            if (accepted)
            {
                _keptAwake = want;
                _powerNote = "";
            }
            else _powerNote = want
                ? "Windows não confirmou manter o PC acordado; confira as opções de Energia."
                : "Windows não confirmou liberar o pedido de energia; tentando novamente.";
            RefreshPowerNote(oldNote);
        }

        private void RefreshPowerNote(string oldNote)
        {
            if (!_disposedOrClosing && oldNote != _powerNote)
            {
                if (RunningCount > 0 && Sel.Running) ShowRunLine(Sel);
                else if (_powerNote.Length > 0) lblInfo.Text = _powerNote;
                else if (lblInfo.Text == oldNote) lblInfo.Text = "Pedido de energia liberado.";
                UpdateCompact();
            }
        }

        // Dispose need not be preceded by Close. Both paths run on the form's
        // owning thread: Windows execution-state requests are thread-local.
        private void ReleaseKeepAwake()
        {
            for (int attempt = 0; attempt < 3 && _keptAwake; attempt++) SetKeepAwake(false);
            if (_keptAwake) System.Diagnostics.Trace.WriteLine(_powerNote);
        }
    }
}
