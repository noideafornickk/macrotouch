using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // Records clicks on the Windows side with a low-level mouse hook, and
    // (3.4) keys with a low-level keyboard hook.
    //
    // Why not inside Android: BlueStacks injects mouse clicks straight into
    // Android's input layer, bypassing /dev/input, so `getevent` never sees
    // them (verified: capturing every input device during play yielded only
    // the device headers). The hook gives exact down/up positions and times,
    // which is also what tells a tap from a drag from a hold.
    //
    // 3.4, the game first. A key says nothing about the window it went to,
    // so a recording belongs to one game window, chosen before anything
    // counts: the window in front when the recording starts (the record key
    // pressed in the game), or else the first window clicked, and that click
    // only chooses it. From then on only what happens with that window in
    // front is recorded: its clicks and the keys pressed on it. When it
    // leaves the front the keys held are released there and the recording
    // waits, its clock stopped, until it comes back; the click that brings it
    // back is not recorded either. The app's own keys, the Windows key and
    // Alt+Tab never enter.
    public class Recorder : IDisposable
    {
        private class Capture
        {
            public int X, Y, X2, Y2;
            public long DownMs, UpMs;
            public List<int> Path;    // travel before the press (screen only)
            public List<int> Drag;    // travel while held
            public uint Pid, ReleasePid;   // screen only: the programs under the press and the release (0 = unknown)
            // Screen only: the top-level window under the press and its
            // drawable area at that moment. Each take carries its own, so a
            // window moved between two clicks cannot mix coordinate systems.
            public IntPtr Root;
            public System.Drawing.Rectangle Client;
            public bool HasClient;
            public bool IsDrag;   // set when the take was moved onto another area: its kind as it was made
            public bool Right;    // 3.4: the right button
        }

        // A key pressed on the game (3.4).
        private class KeyCapture
        {
            public int Vk, Scan;
            public string Name;
            public long DownMs, UpMs;
        }

        // Mouse travel, screen macros only. The hook reports hundreds of
        // positions a second; a point is kept when enough time or distance
        // has passed, and the straight stretches are thinned afterwards, so
        // the gesture survives and the file stays small.
        private readonly List<int> _travel = new List<int>();   // x, y, t triples
        private long _travelBaseMs;                              // t is measured from here
        private int _lastKeptX = int.MinValue, _lastKeptY;
        private long _lastKeptMs;
        private List<int> _pendingPath;
        private const int SampleMs = 8;
        private const int SamplePx = 3;
        private const int MaxPoints = 900;

        private void Travel(Native.POINT pt, long now)
        {
            if (!_desktop) return;
            if (_lastKeptX != int.MinValue)
            {
                double dx = (double)pt.X - _lastKeptX, dy = (double)pt.Y - _lastKeptY;
                if (now - _lastKeptMs < SampleMs && dx * dx + dy * dy < SamplePx * SamplePx) return;
            }
            _travel.Add(pt.X); _travel.Add(pt.Y); _travel.Add((int)(now - _travelBaseMs));
            _lastKeptX = pt.X; _lastKeptY = pt.Y; _lastKeptMs = now;
        }

        private List<int> TakeTravel(long newBaseMs)
        {
            var pts = Compact(_travel);
            _travel.Clear();
            _travelBaseMs = newBaseMs;
            _lastKeptX = int.MinValue;
            return pts.Count >= 3 ? pts : null;
        }

        // Drops points that sit on the line between their neighbours, then
        // thins evenly if a long idle wander still left too many.
        private static List<int> Compact(List<int> src)
        {
            int n = src.Count / 3;
            if (n < 3) return new List<int>(src);
            var keep = new List<int>(src.Count);
            keep.Add(src[0]); keep.Add(src[1]); keep.Add(src[2]);
            int ax = src[0], ay = src[1], at = src[2];
            for (int i = 1; i < n - 1; i++)
            {
                int bx = src[i * 3], by = src[i * 3 + 1], bt = src[i * 3 + 2];
                int cx = src[(i + 1) * 3], cy = src[(i + 1) * 3 + 1];
                double vx = (double)cx - ax, vy = (double)cy - ay;
                double len = Math.Sqrt(vx * vx + vy * vy);
                double bax = (double)bx - ax, bay = (double)by - ay;
                double dist = len < 0.5 ? Math.Sqrt(bax * bax + bay * bay)
                                        : Math.Abs(vx * ((double)ay - by) - ((double)ax - bx) * vy) / len;
                // Keep a point when it bends the line, and never let a kept
                // segment grow long in space or time: a curve thinned to a
                // handful of points would replay as a polygon.
                double run = Math.Sqrt(bax * bax + bay * bay);
                if (dist >= 0.8 || run >= 12 || bt - at >= 40)
                {
                    keep.Add(bx); keep.Add(by); keep.Add(bt);
                    ax = bx; ay = by; at = bt;
                }
            }
            keep.Add(src[(n - 1) * 3]); keep.Add(src[(n - 1) * 3 + 1]); keep.Add(src[(n - 1) * 3 + 2]);
            int kept = keep.Count / 3;
            if (kept <= MaxPoints) return keep;
            var thin = new List<int>(MaxPoints * 3);
            for (int i = 0; i < kept; i++)
                if (i == 0 || i == kept - 1 || (long)i * MaxPoints / kept != (long)(i - 1) * MaxPoints / kept)
                { thin.Add(keep[i * 3]); thin.Add(keep[i * 3 + 1]); thin.Add(keep[i * 3 + 2]); }
            return thin;
        }

        public const int SwipeThresholdPx = 12;   // Android pixels
        public const int HoldThresholdMs = 450;
        // A key down for less than this is a tap, played like a click; longer,
        // it is held for the time it was (3.4).
        public const int KeyTapThresholdMs = 200;

        // Actions so far (clicks and keys), on the hooks' thread.
        public event Action<int> CountChanged;
        // 3.4: the game was chosen, left the front or came back.
        public event Action StateChanged;
        // 3.4: something that did not enter, in words ("Shift+S é uma tecla do
        // MacroTouch: não entrou"). Each kind is said once per recording.
        public event Action<string> Noted;
        // 3.4, for the on-screen keyboard: a key or button pressed or released
        // on the game (nothing is shown for other windows).
        public event Action<int, int, bool> KeyLight;       // vk, scan, down
        public event Action<bool, bool> ButtonLight;        // right, down

        // Optional gallery only. The hook emits an active-clock time, never
        // pixels or a key code. The final Build filters out stray inputs.
        internal event Action<long> FrameAction;
        internal event Action FrameStopping;
        internal MacroFrameTiming FrameTiming { get; private set; }

        private void MarkFrameAction(long at)
        {
            var mark = FrameAction;
            if (mark != null) try { mark(at); } catch { }
        }

        // The app's own keys (vk, MOD_* held): never recorded. Set by the app.
        public Func<int, uint, bool> AppKeyFilter;

        private RenderSurface _surface;
        private IntPtr _hook = IntPtr.Zero, _keyHook = IntPtr.Zero;
        private Native.LowLevelMouseProc _proc, _keyProc;   // kept alive for the GC
        private Stopwatch _clock;
        private readonly List<Capture> _captures = new List<Capture>();
        private readonly List<KeyCapture> _keys = new List<KeyCapture>();
        private readonly Dictionary<int, KeyCapture> _keysDown = new Dictionary<int, KeyCapture>();
        private readonly HashSet<int> _physical = new HashSet<int>();   // every key down now, recorded or not
        private readonly HashSet<int> _unrecorded = new HashSet<int>(); // down now and left out (app keys, Windows)
        private readonly HashSet<string> _said = new HashSet<string>();
        private bool _haveDown, _haveRightDown;
        private int _downAx, _downAy, _rightAx, _rightAy;
        private long _downMs, _rightMs;
        private uint _downPid, _rightPid;
        private IntPtr _downRoot, _rightRoot;
        private System.Drawing.Rectangle _downClient, _rightClient;
        private bool _downHasClient, _rightHasClient;
        private List<int> _rightPath;
        private uint _ownPid;
        private bool _desktop;

        // 3.4: the game window and whether it is in front now.
        private IntPtr _gameRoot = IntPtr.Zero;
        private uint _gamePid;
        private bool _active;
        private long _pausedMs, _pauseStartedMs;
        private long? _stoppedAtMs;
        private bool _chooseFirst;
        private System.Windows.Forms.Timer _frontTimer;

        public bool IsRecording { get { return _hook != IntPtr.Zero; } }
        public int Count { get { return _captures.Count + _keys.Count + _keysDown.Count; } }
        public int Clicks { get { return _captures.Count; } }
        public bool GameChosen { get { return _gameRoot != IntPtr.Zero; } }
        public bool GameInFront { get { return _active; } }
        // The game has been in front at least once since the start: before
        // that, the recording has not begun (a pause comes only after).
        public bool HasStarted { get { return _started || !_chooseFirst; } }
        private bool _started;
        // Opt-in preparation of an initial picture. The window-selection hook
        // only announces the target; the UI captures later, outside the hook.
        // No actions or elapsed recording time enter before that preparation.
        public bool PrepareGameBeforeRecording { get; set; }
        private bool _preparingGame;
        public bool PreparingGame { get { return _preparingGame && IsRecording; } }
        // A take whose exact key timing cannot fit around indivisible mouse
        // actions is kept raw, but must not replace the person's old macro.
        // Cleared by Start and by each Build (KeepOnWindow can remove a clash).
        public string BuildProblem { get; private set; }
        public IntPtr GameWindow { get { return _gameRoot; } }
        // Recording time: the clock without the time the game was away.
        public long ElapsedMs { get { return Now(); } }

        // Take a snapshot on the UI thread. The worker shares the input
        // clock, not mutable Recorder state. A pause invalidates its grab.
        internal Func<long> FrameClock()
        {
            var clock = _clock;
            var read = ClockForTests;
            long paused = _pausedMs;
            return delegate { return Math.Max(0, (read == null ? clock.ElapsedMilliseconds : read()) - paused); };
        }

        // Desktop mode: every click anywhere on screen counts, in screen pixels.
        public bool StartDesktop()
        {
            return StartDesktop(IntPtr.Zero, false);
        }

        // 3.4: `game` is the window in front when the recording started, or
        // zero (the first click chooses it). `chooseFirst`: that click only
        // chooses; false for the auto-clicker's window pick, whose click is
        // the whole point.
        public bool StartDesktop(IntPtr game, bool chooseFirst)
        {
            _desktop = true;
            return Start(null, game, chooseFirst);
        }

        public bool Start(RenderSurface surface)
        {
            return Start(surface, IntPtr.Zero, false);
        }

        public bool Start(RenderSurface surface, bool chooseFirst)
        {
            return Start(surface, IntPtr.Zero, chooseFirst);
        }

        private bool Start(RenderSurface surface, IntPtr game, bool chooseFirst)
        {
            if (IsRecording) return true;
            if (surface != null) _desktop = false;
            _surface = surface;
            BuildProblem = null;
            _captures.Clear();
            _keys.Clear();
            _keysDown.Clear();
            _physical.Clear();
            _unrecorded.Clear();
            _said.Clear();
            _releasedAtPause.Clear();
            _apps.Clear();
            _haveDown = false;
            _haveRightDown = false;
            _travel.Clear();
            _travelBaseMs = 0;
            _lastKeptX = int.MinValue;
            _clock = Stopwatch.StartNew();
            _stoppedAtMs = null;
            FrameTiming = null;
            _preparingGame = false;
            _pausedMs = 0;
            _chooseFirst = chooseFirst;
            _proc = HookProc;

            using (var cur = Process.GetCurrentProcess())
            {
                _ownPid = (uint)cur.Id;
                using (var mod = cur.MainModule)
                    _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(mod.ModuleName), 0);
            }
            if (_hook == IntPtr.Zero) return false;

            // Without "choose first" (the auto-clicker's pick, the recordings
            // of before 3.4) there is no game to wait for: everything counts.
            _gameRoot = IntPtr.Zero;
            _gamePid = 0;
            _active = !chooseFirst;
            _pauseStartedMs = 0;
            if (chooseFirst)
            {
                if (!_desktop && surface != null) ChooseGame(RootOf(surface.MainHwnd), (uint)surface.Pid, false);
                else if (game != IntPtr.Zero) ChooseGame(RootOf(game), PidOf(game), false);
                _active = _gameRoot != IntPtr.Zero && ForegroundRoot() == _gameRoot;
                _started = _active && !_preparingGame;
                if (!_active) _pauseStartedMs = RawMs();
                // Keys already down (the record key itself, a Shift held) were
                // pressed before the recording: their repeats are no press,
                // and their release says nothing.
                for (int vk = 1; vk < 255; vk++)
                    if (!IsMouseButton(vk) && IsDown(vk)) { _physical.Add(vk); _unrecorded.Add(vk); }
                _keyProc = KeyHookProc;
                if (KeyHookForTests == null)
                {
                    using (var cur = Process.GetCurrentProcess())
                    using (var mod = cur.MainModule)
                        _keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyProc, Native.GetModuleHandle(mod.ModuleName), 0);
                    if (_keyHook == IntPtr.Zero) { StopHooks(); return false; }
                }
                // Keys only with the game in front: asked 20 times a second.
                _frontTimer = new System.Windows.Forms.Timer { Interval = 50 };
                _frontTimer.Tick += delegate { try { CheckFront(); } catch { } };
                _frontTimer.Start();
            }
            return true;
        }

        // For the tests: which keys are down (null: the real keyboard), and
        // the keyboard hook left out without failing the start.
        internal static Func<int, bool> KeyIsDownForTests = null;
        internal static object KeyHookForTests = null;

        private static bool IsDown(int vk)
        {
            if (KeyIsDownForTests != null) return KeyIsDownForTests(vk);
            return (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static bool IsMouseButton(int vk)
        {
            return vk == 0x01 || vk == 0x02 || vk == 0x04 || vk == 0x05 || vk == 0x06;
        }

        public List<Step> Stop()
        {
            // Freeze the active recording clock before unhooking or saving.
            // KeepOnWindow may rebuild this take later, after a dialog or disk
            // operation: that time must never be appended to its final pause.
            if (!_stoppedAtMs.HasValue) _stoppedAtMs = Now();
            StopHooks();
            // Keys still down when recording stops are released there.
            long now = Now();
            foreach (var k in _keysDown.Values) { k.UpMs = Math.Max(k.DownMs, now); _keys.Add(k); }
            _keysDown.Clear();
            return Build();
        }

        private void StopHooks()
        {
            var stop = FrameStopping;
            if (stop != null) try { stop(); } catch { }
            if (_hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
            if (_keyHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
            }
            if (_frontTimer != null)
            {
                _frontTimer.Stop();
                _frontTimer.Dispose();
                _frontTimer = null;
            }
        }

        // The recording's clock: frozen while the game is away.
        private long Now()
        {
            if (_stoppedAtMs.HasValue) return _stoppedAtMs.Value;
            if (_preparingGame) return 0;
            if (_clock == null) return 0;
            long raw = !_active && _chooseFirst ? _pauseStartedMs : RawMs();
            return Math.Max(0, raw - _pausedMs);
        }

        private static IntPtr RootOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return IntPtr.Zero;
            var root = Native.GetAncestor(h, Native.GA_ROOT);
            return root == IntPtr.Zero ? h : root;
        }

        internal static Func<IntPtr> ForegroundForTests = null;
        // For the tests: the program behind a window, and the clock (null: the
        // real ones).
        internal static Func<IntPtr, uint> PidForTests = null;
        internal static Func<long> ClockForTests = null;

        private static uint PidOf(IntPtr h)
        {
            return PidForTests != null ? PidForTests(h) : Native.ProcessIdOfWindow(h);
        }

        private long RawMs()
        {
            return ClockForTests != null ? ClockForTests() : _clock.ElapsedMilliseconds;
        }

        private IntPtr ForegroundRoot()
        {
            var h = ForegroundForTests != null ? ForegroundForTests() : Native.GetForegroundWindow();
            return RootOf(h);
        }

        private void ChooseGame(IntPtr root, uint pid, bool announce)
        {
            if (root == IntPtr.Zero || pid == 0 || pid == _ownPid) return;
            _gameRoot = root;
            _gamePid = pid;
            if (_desktop && _chooseFirst && PrepareGameBeforeRecording)
            {
                _preparingGame = true;
                _started = false;
            }
            // A recording of keys only has no click to name its game by.
            if (_desktop) Tally(root, pid);
            if (announce) RaiseState();
        }

        // Called on the UI thread after the photograph, never by a hook. The
        // first game choice was deliberately not an action; any physical key
        // already held at this boundary belongs to preparation, not the take.
        public bool CompleteGamePreparation()
        {
            if (!PreparingGame || _stoppedAtMs.HasValue || _gameRoot == IntPtr.Zero ||
                ForegroundRoot() != _gameRoot || PidOf(_gameRoot) != _gamePid)
                return false;
            _pausedMs = RawMs();
            _pauseStartedMs = _pausedMs;
            _preparingGame = false;
            _active = true; _started = true;
            _haveDown = _haveRightDown = false;
            _travel.Clear(); _pendingPath = _rightPath = null;
            _travelBaseMs = 0; _lastKeptX = int.MinValue;
            _physical.Clear(); _unrecorded.Clear();
            for (int vk = 1; vk < 255; vk++)
                if (!IsMouseButton(vk) && IsDown(vk)) { _physical.Add(vk); _unrecorded.Add(vk); }
            RaiseState();
            return true;
        }

        // The keys released there when the game last left the front ("W", "D").
        public List<string> ReleasedAtPause { get { return new List<string>(_releasedAtPause); } }
        private readonly List<string> _releasedAtPause = new List<string>();

        // Asked 20 times a second while recording (and by the tests).
        internal void CheckFront()
        {
            if (!IsRecording || !_chooseFirst) return;
            if (_preparingGame) return;
            // A release the hook never saw (a key held into a UAC prompt)
            // would leave that key taken for a repeat for good.
            var gone = new List<int>();
            foreach (var vk in _physical) if (!IsDown(vk)) gone.Add(vk);
            foreach (var vk in gone) KeyUp(vk);

            bool front = _gameRoot != IntPtr.Zero && ForegroundRoot() == _gameRoot;
            if (front == _active) return;
            long raw = RawMs();
            if (front)
            {
                _pausedMs += raw - _pauseStartedMs;
                _active = true;
                _started = true;
                // The mouse wandered while away: the next click's approach
                // starts here (its times stay counted from the last click).
                _travel.Clear();
                _lastKeptX = int.MinValue;
            }
            else
            {
                // Freeze before releasing held keys. A second clock read could
                // otherwise put the releases past Stop when stopped while away.
                _pauseStartedMs = raw;
                _active = false;
                long now = Now();
                _releasedAtPause.Clear();
                var held = new List<KeyCapture>(_keysDown.Values);
                _keysDown.Clear();
                foreach (var k in held)
                {
                    k.UpMs = Math.Max(k.DownMs, now);
                    _keys.Add(k);
                    _releasedAtPause.Add(k.Name);
                    var light = KeyLight;
                    if (light != null) try { light(k.Vk, k.Scan, false); } catch { }
                }
                if (CountChanged != null) CountChanged(Count);
            }
            RaiseState();
        }

        private void RaiseState()
        {
            var e = StateChanged;
            if (e != null) try { e(); } catch { }
        }

        private void Note(string kind, string text)
        {
            if (kind != "soltou" && !_said.Add(kind)) return;
            var e = Noted;
            if (e != null) try { e(text); } catch { }
        }

        // Which program the clicks landed on, so a screen macro can be tied
        // to its game without the user typing anything. Majority wins; the
        // desktop itself never counts.
        private class AppTally
        {
            public int Clicks;
            public string Exe = "";
            public readonly Dictionary<IntPtr, RootTally> Roots = new Dictionary<IntPtr, RootTally>();
        }
        private class RootTally
        {
            public int Clicks;
            public string Title = "";
            public Native.RECT Rect;
            public bool HasRect;
            public System.Drawing.Rectangle ClientRect;
            public bool HasClientRect;
        }
        private readonly Dictionary<uint, AppTally> _apps = new Dictionary<uint, AppTally>();

        // The window in front counts as a click on it: the record key pressed
        // in the game while an auto-clicker's window is being chosen, for
        // whoever does not click. This app's own windows never count, as with
        // a click, so the key pressed here still only cancels.
        public bool TakeForeground()
        {
            if (!IsRecording || !_desktop) return false;
            var h = ForegroundForTests != null ? ForegroundForTests() : Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            var pid = PidOf(h);
            if (pid == 0 || pid == _ownPid) return false;
            Tally(h, pid);
            return true;
        }

        private void Tally(IntPtr h, uint pid)
        {
            // A drag released over this app's own compact strip is not a
            // click in another program.
            if (pid == _ownPid) return;
            AppTally t;
            if (!_apps.TryGetValue(pid, out t))
            {
                t = new AppTally { Exe = Native.ExePathOfProcess(pid) };
                _apps[pid] = t;
            }
            t.Clicks++;
            var root = Native.GetAncestor(h, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = h;
            RootTally window;
            if (!t.Roots.TryGetValue(root, out window))
            {
                window = new RootTally();
                t.Roots[root] = window;
            }
            window.Clicks++;
            var title = Native.TitleOfWindow(root);
            if (title.Length > 0) window.Title = title;
            Native.RECT rect;
            if (Native.GetWindowRect(root, out rect))
            {
                if (!window.HasRect)
                {
                    window.Rect = rect;
                    window.HasRect = true;
                }
            }
            WindowGeometrySnapshot client;
            if (WindowGeometry.TryCapture(root, out client))
            {
                if (!window.HasClientRect)
                {
                    window.ClientRect = client.ClientBounds;
                    window.HasClientRect = true;
                }
            }
        }

        public class RecordedApp
        {
            // Exe is empty when the clicks landed on more than one program:
            // binding to CandidateExe is the caller's decision, made together
            // with leaving the other clicks out (Recorder.KeepOnWindow).
            public string Exe = "";
            public string Title = "";
            public string CandidateExe = "";
            public bool HasWindowRect;
            public bool HasClientRect;
            public IntPtr WindowHandle;
            public int WindowLeft, WindowTop, WindowWidth, WindowHeight;
            public int ClientLeft, ClientTop, ClientWidth, ClientHeight;
        }

        public RecordedApp DominantApp()
        {
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidateClicks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in _apps)
            {
                var t = pair.Value;
                var name = System.IO.Path.GetFileName(t.Exe).ToLowerInvariant();
                if (name.Length == 0)
                {
                    targets.Add("pid:" + pair.Key);
                    continue;
                }
                if (name == "dwm.exe") continue;
                // Explorer is not a bindable app, but a desktop click mixed
                // with game clicks still means this was not a one-app macro.
                var key = t.Exe.ToLowerInvariant();
                targets.Add(key);
                if (name == "explorer.exe") continue;
                int clicks;
                candidateClicks.TryGetValue(key, out clicks);
                candidateClicks[key] = clicks + t.Clicks;
            }
            string bestKey = null;
            int bestClicks = -1;
            foreach (var pair in candidateClicks)
                if (pair.Value > bestClicks) { bestKey = pair.Key; bestClicks = pair.Value; }
            if (bestKey == null) return null;

            AppTally best = null;
            RootTally bestWindow = null;
            IntPtr bestWindowHandle = IntPtr.Zero;
            foreach (var pair in _apps)
            {
                var t = pair.Value;
                if (!string.Equals(t.Exe, bestKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (best == null || t.Clicks > best.Clicks) best = t;
                foreach (var root in t.Roots)
                {
                    if (bestWindow == null || root.Value.Clicks > bestWindow.Clicks)
                    {
                        bestWindow = root.Value;
                        bestWindowHandle = root.Key;
                    }
                }
            }
            if (best == null) return null;
            bool mixed = targets.Count > 1;
            var app = new RecordedApp
            {
                Exe = mixed ? "" : best.Exe,
                CandidateExe = best.Exe,
                Title = bestWindow == null ? "" : bestWindow.Title,
                HasWindowRect = bestWindow != null && bestWindow.HasRect,
                HasClientRect = bestWindow != null && bestWindow.HasClientRect,
                WindowHandle = bestWindowHandle
            };
            if (bestWindow != null && bestWindow.HasRect)
            {
                app.WindowLeft = bestWindow.Rect.Left;
                app.WindowTop = bestWindow.Rect.Top;
                app.WindowWidth = Math.Max(0, bestWindow.Rect.Right - bestWindow.Rect.Left);
                app.WindowHeight = Math.Max(0, bestWindow.Rect.Bottom - bestWindow.Rect.Top);
            }
            if (bestWindow != null && bestWindow.HasClientRect)
            {
                app.ClientLeft = bestWindow.ClientRect.Left;
                app.ClientTop = bestWindow.ClientRect.Top;
                app.ClientWidth = bestWindow.ClientRect.Width;
                app.ClientHeight = bestWindow.ClientRect.Height;
            }
            return app;
        }

        // A take that did not land wholly on `exe`: pressed on another
        // program, or pressed there and released over another one (the
        // release over this app's own strip does not count, see Tally).
        private bool IsStray(Capture c, string exe)
        {
            if (!OnProgram(c.Pid, exe)) return true;
            return c.ReleasePid != 0 && c.ReleasePid != _ownPid && !OnProgram(c.ReleasePid, exe);
        }

        private bool OnProgram(uint pid, string exe)
        {
            AppTally t;
            return _apps.TryGetValue(pid, out t) && t.Exe.Length > 0 &&
                   string.Equals(t.Exe, exe, StringComparison.OrdinalIgnoreCase);
        }

        // Whether the take is about `exe` at all: at least as many presses on it
        // as on things no macro can be tied to (the desktop and taskbar, a
        // window whose program cannot be read). A desktop automation with one
        // click on a notification was tied to that notification's program and
        // lost every other click; such a take stays whole and unbound.
        public bool MostlyOnProgram(string exe)
        {
            int on = 0, unbindable = 0;
            foreach (var c in _captures)
            {
                if (OnProgram(c.Pid, exe)) { on++; continue; }
                AppTally t;
                string name = _apps.TryGetValue(c.Pid, out t) ? System.IO.Path.GetFileName(t.Exe).ToLowerInvariant() : "";
                if (name.Length == 0 || name == "explorer.exe" || name == "dwm.exe") unbindable++;
            }
            return on >= unbindable;
        }

        // Keeps the takes that landed in `window` of program `exe`, wholly
        // inside the window's drawable area as it was at that press, and puts
        // them all in one area: the one most takes were pressed in. A take
        // made while the window sat elsewhere is moved (or scaled, same
        // proportions) onto it, so a window dragged in the middle of a
        // recording no longer leaves half the clicks off by the distance it
        // moved. Left out, and counted in `dropped`: clicks on another program
        // or another window (the taskbar, a second Roblox), on the title bar
        // or border (dragging the window itself), and takes in a window of
        // other proportions. Replaying any of those would stop the run or
        // click the game at a point nobody chose. The time of a left-out take
        // stays in the pause before the next step, so the rhythm is kept.
        // Keys were only ever recorded on the game: all of them stay.
        public List<Step> KeepOnWindow(string exe, IntPtr window, out System.Drawing.Rectangle area,
                                       out bool hasArea, out int dropped)
        {
            int before = _captures.Count;
            _captures.RemoveAll(delegate(Capture c)
            {
                return IsStray(c, exe) || (window != IntPtr.Zero && c.Root != window);
            });

            var counts = new Dictionary<System.Drawing.Rectangle, int>();
            area = System.Drawing.Rectangle.Empty;
            int most = 0;
            foreach (var c in _captures)
            {
                if (!c.HasClient) continue;
                int n;
                counts.TryGetValue(c.Client, out n);
                counts[c.Client] = ++n;
                if (n >= most) { most = n; area = c.Client; }   // a tie goes to the later area
            }
            // A recording of keys only: the game's area when it was chosen.
            if (most == 0 && _gameRoot != IntPtr.Zero)
            {
                foreach (var t in _apps.Values)
                {
                    RootTally w;
                    if (t.Roots.TryGetValue(_gameRoot, out w) && w.HasClientRect) { area = w.ClientRect; most = 1; }
                }
            }
            hasArea = most > 0;
            if (hasArea)
            {
                var reference = area;
                _captures.RemoveAll(delegate(Capture c) { return !c.HasClient || !MapOnto(c, reference); });
            }
            dropped = before - _captures.Count;
            return Build();
        }

        // Moves a take from the area it was pressed in onto `reference`.
        // False when it does not belong there: pressed outside its own area,
        // a drag released outside it, or an area of other proportions.
        private static bool MapOnto(Capture c, System.Drawing.Rectangle reference)
        {
            var from = c.Client;
            if (!from.Contains(c.X, c.Y)) return false;
            double dx = (double)c.X2 - c.X, dy = (double)c.Y2 - c.Y;
            bool drag = dx * dx + dy * dy >= SwipeThresholdPx * SwipeThresholdPx;
            if (drag && !from.Contains(c.X2, c.Y2)) return false;
            // The kind is decided here, in the pixels it was made in. Scaled
            // onto a bigger area a 9 px slip became a 13 px drag, and onto a
            // smaller one a short drag became a tap.
            c.IsDrag = drag;
            if (!drag) { c.X2 = c.X; c.Y2 = c.Y; c.Drag = null; }
            if (from == reference) return true;
            if (!WindowGeometry.CanMap(WindowGeometry.Classify(from, reference))) return false;
            System.Drawing.Point a, b;
            if (!WindowGeometry.TryMapPoint(from, reference, new System.Drawing.Point(c.X, c.Y), out a) ||
                !WindowGeometry.TryMapPoint(from, reference, new System.Drawing.Point(c.X2, c.Y2), out b)) return false;
            c.X = a.X; c.Y = a.Y; c.X2 = b.X; c.Y2 = b.Y;
            c.Path = MapTrace(c.Path, from, reference);
            c.Drag = MapTrace(c.Drag, from, reference);
            return true;
        }

        // Trace points inside `from` moved onto `to`; the others (an approach
        // from outside the window) are dropped, as playback never drives them.
        private static List<int> MapTrace(List<int> trace, System.Drawing.Rectangle from, System.Drawing.Rectangle to)
        {
            if (trace == null) return null;
            var mapped = new List<int>(trace.Count);
            for (int i = 0; i + 2 < trace.Count; i += 3)
            {
                System.Drawing.Point p;
                if (!WindowGeometry.TryMapPoint(from, to, new System.Drawing.Point(trace[i], trace[i + 1]), out p)) continue;
                mapped.Add(p.X); mapped.Add(p.Y); mapped.Add(trace[i + 2]);
            }
            return mapped.Count >= 3 ? mapped : null;
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONUP ||
                    msg == Native.WM_RBUTTONDOWN || msg == Native.WM_RBUTTONUP)
                {
                    var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    try { Handle(msg, info.pt); } catch { }
                }
                else if (msg == Native.WM_MOUSEMOVE && _desktop && !_preparingGame && (_active || !_chooseFirst))
                {
                    // With the game away the mouse is the person's: its travel
                    // is no approach to any click.
                    var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    try { Travel(info.pt, Now()); } catch { }
                }
            }
            return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        // For the tests: a click as the hook would report it.
        internal void Click(int msg, Native.POINT pt) { Handle(msg, pt); }

        private void Handle(int msg, Native.POINT pt)
        {
            if (_preparingGame) return;
            bool right = msg == Native.WM_RBUTTONDOWN || msg == Native.WM_RBUTTONUP;
            bool down = msg == Native.WM_LBUTTONDOWN || msg == Native.WM_RBUTTONDOWN;
            long now = Now();

            if (down)
            {
                if (right) _haveRightDown = false; else _haveDown = false;
                var h = WindowAt(pt);
                if (h == IntPtr.Zero) return;

                // Clicks on this app's own windows (sitting on top) never count.
                // Emulator mode also ignores everything outside the emulator.
                var pid = PidOf(h);
                if (pid == _ownPid) return;
                if (_chooseFirst)
                {
                    var root = RootOf(h);
                    if (_gameRoot == IntPtr.Zero)
                    {
                        // The first click chooses the game; it is not a step.
                        // Never the desktop or the taskbar, and in emulator
                        // mode only the emulator.
                        if (_desktop ? IsShellWindow(root) : pid != (uint)_surface.Pid) return;
                        ChooseGame(root, pid, true);
                        return;
                    }
                    bool onGame = _desktop ? root == _gameRoot : pid == _gamePid;
                    if (!onGame) return;
                    // Clicked while the game was away: that click brings it
                    // back, and only that.
                    if (!_active || ForegroundRoot() != _gameRoot) return;
                    if (right && !_desktop)
                    {
                        Note("direito-emulador", "No emulador o botão direito não entra: o Android não tem esse botão.");
                        return;
                    }
                }
                else if (right) return;   // before 3.4, and the pick: the left button only

                int ax, ay;
                if (_desktop)
                {
                    ax = pt.X; ay = pt.Y;
                    if (!_chooseFirst) Tally(h, pid);
                    var root = RootOf(h);
                    WindowGeometrySnapshot client;
                    bool hasClient = WindowGeometry.TryCapture(root, out client);
                    if (right)
                    {
                        _rightRoot = root;
                        _rightHasClient = hasClient;
                        _rightClient = hasClient ? client.ClientBounds : System.Drawing.Rectangle.Empty;
                    }
                    else
                    {
                        _downRoot = root;
                        _downHasClient = hasClient;
                        _downClient = hasClient ? client.ClientBounds : System.Drawing.Rectangle.Empty;
                    }
                }
                else
                {
                    if (pid != (uint)_surface.Pid) return;
                    if (!Emulator.ToAndroid(_surface, pt.X, pt.Y, out ax, out ay)) return;
                }

                if (FrameAction != null && _chooseFirst && _desktop && !right && _downHasClient && _downClient.Contains(ax, ay))
                    MarkFrameAction(now);
                if (_chooseFirst) RaiseButton(right, true);
                if (right)
                {
                    _haveRightDown = true;
                    _rightAx = ax; _rightAy = ay; _rightMs = now; _rightPid = pid;
                    if (_desktop) { Travel(pt, now); _rightPath = TakeTravel(now); }
                    return;
                }
                _haveDown = true;
                _downAx = ax;
                _downAy = ay;
                _downMs = now;
                _downPid = pid;
                // Travel so far was the approach; from here on it is the drag.
                if (_desktop) { Travel(pt, now); _pendingPath = TakeTravel(now); }
                return;
            }

            if (right ? !_haveRightDown : !_haveDown) return;
            if (right) _haveRightDown = false; else _haveDown = false;
            if (_chooseFirst) RaiseButton(right, false);
            List<int> drag = null;
            uint releasePid = 0;
            if (_desktop)
            {
                Travel(pt, now);
                drag = TakeTravel(now);
                // A drag can start in the game and be released over another
                // program. Count both ends: that gesture is then a click
                // outside the game, never silently bound to the window it left.
                var releaseWindow = WindowAt(pt);
                if (releaseWindow != IntPtr.Zero)
                {
                    releasePid = PidOf(releaseWindow);
                    if (!_chooseFirst) Tally(releaseWindow, releasePid);
                }
            }

            int x0 = right ? _rightAx : _downAx, y0 = right ? _rightAy : _downAy;
            int ux, uy;
            if (_desktop) { ux = pt.X; uy = pt.Y; }
            else if (!Emulator.ToAndroid(_surface, pt.X, pt.Y, out ux, out uy))
            {
                // Released outside the picture: keep it as a plain tap where
                // it was pressed rather than inventing a drag off-screen.
                ux = x0;
                uy = y0;
            }

            if (right)
            {
                // Dragging with the right button turns the camera in Roblox:
                // not recorded for now (the camera is the person's).
                double dx = (double)ux - x0, dy = (double)uy - y0;
                if (dx * dx + dy * dy >= SwipeThresholdPx * SwipeThresholdPx)
                {
                    Note("arrasto-direito", "Arrastar com o botão direito (girar a câmera) ainda não entra.");
                    _rightPath = null;
                    return;
                }
                _captures.Add(new Capture { X = x0, Y = y0, X2 = x0, Y2 = y0, DownMs = _rightMs, UpMs = now,
                                            Path = _rightPath, Pid = _rightPid, ReleasePid = releasePid,
                                            Root = _rightRoot, Client = _rightClient, HasClient = _rightHasClient, Right = true });
                _rightPath = null;
            }
            else
            {
                _captures.Add(new Capture { X = _downAx, Y = _downAy, X2 = ux, Y2 = uy, DownMs = _downMs, UpMs = now,
                                            Path = _pendingPath, Drag = drag, Pid = _downPid, ReleasePid = releasePid,
                                            Root = _downRoot, Client = _downClient, HasClient = _downHasClient });
                _pendingPath = null;
            }
            if (CountChanged != null) CountChanged(Count);
        }

        internal static Func<Native.POINT, IntPtr> WindowAtForTests = null;

        private static IntPtr WindowAt(Native.POINT pt)
        {
            return WindowAtForTests != null ? WindowAtForTests(pt) : Native.WindowFromPoint(pt);
        }

        // The desktop and the taskbar are never a game to choose.
        private static bool IsShellWindow(IntPtr root)
        {
            if (WindowAtForTests != null) return false;
            var sb = new System.Text.StringBuilder(64);
            Native.GetClassName(root, sb, sb.Capacity);
            var cls = sb.ToString();
            return cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
        }

        private void RaiseButton(bool right, bool down)
        {
            var e = ButtonLight;
            if (e != null) try { e(right, down); } catch { }
        }

        // ---- keys (3.4) ----

        private IntPtr KeyHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                var info = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                // A key sent by a program (this one's playback, another tool)
                // is not the person's.
                if ((info.flags & Native.LLKHF_INJECTED) == 0)
                {
                    int scan = (int)(info.scanCode & 0xFF) | ((info.flags & Native.LLKHF_EXTENDED) != 0 ? 0x100 : 0);
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    try { if (down) KeyDown((int)info.vkCode, scan); else if (up) KeyUp((int)info.vkCode); } catch { }
                }
            }
            return Native.CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        private uint ModifiersDown(int except)
        {
            uint mods = 0;
            foreach (var vk in _physical)
            {
                if (vk == except) continue;
                if (KeyNames.IsShift(vk)) mods |= Native.MOD_SHIFT;
                else if (KeyNames.IsControl(vk)) mods |= Native.MOD_CONTROL;
                else if (KeyNames.IsAlt(vk)) mods |= Native.MOD_ALT;
                else if (KeyNames.IsWindows(vk)) mods |= Native.MOD_WIN;
            }
            return mods;
        }

        // The modifiers held now leave the recording: they were part of a
        // combination that does not enter (an app key, Alt+Tab).
        private void DropModifiersDown()
        {
            var drop = new List<int>();
            foreach (var pair in _keysDown) if (KeyNames.IsModifier(pair.Key)) drop.Add(pair.Key);
            foreach (var vk in drop) { _keysDown.Remove(vk); _unrecorded.Add(vk); }
        }

        internal void KeyDown(int vk, int scan)
        {
            if (vk <= 0 || vk > 254 || IsMouseButton(vk)) return;
            if (!_physical.Add(vk)) return;   // the keyboard's own repeat
            if (_preparingGame) { _unrecorded.Add(vk); return; }
            uint mods = ModifiersDown(vk);
            bool leftOut = false;
            var filter = AppKeyFilter;
            bool appKey = false;
            if (filter != null) { try { appKey = filter(vk, mods); } catch { appKey = false; } }
            if (appKey)
            {
                Note("app:" + vk + ":" + mods, Combo(vk, scan, mods) + " é uma tecla do MacroTouch: não entrou.");
                DropModifiersDown();
                leftOut = true;
            }
            else if (KeyNames.IsWindows(vk) || (mods & Native.MOD_WIN) != 0)
            {
                Note("windows", "A tecla Windows não entra na gravação.");
                DropModifiersDown();
                leftOut = true;
            }
            else if (IsSystemCombo(vk, mods))
            {
                Note("sistema", Combo(vk, scan, mods) + " é do Windows: não entrou.");
                DropModifiersDown();
                leftOut = true;
            }
            if (leftOut) { _unrecorded.Add(vk); return; }
            if (!_active || _gameRoot == IntPtr.Zero) return;
            if (ForegroundRoot() != _gameRoot) return;   // this key went to another window
            if (scan == 0) scan = KeyNames.ScanOf(vk);
            var k = new KeyCapture { Vk = vk, Scan = scan, Name = KeyNames.Name(vk, scan), DownMs = Now() };
            _keysDown[vk] = k;
            if (FrameAction != null && !KeyNames.IsModifier(vk)) MarkFrameAction(k.DownMs);
            var light = KeyLight;
            if (light != null) try { light(vk, scan, true); } catch { }
            if (CountChanged != null) CountChanged(Count);
        }

        internal void KeyUp(int vk)
        {
            _physical.Remove(vk);
            _unrecorded.Remove(vk);
            KeyCapture k;
            if (!_keysDown.TryGetValue(vk, out k)) return;
            _keysDown.Remove(vk);
            k.UpMs = Math.Max(k.DownMs, Now());
            _keys.Add(k);
            var light = KeyLight;
            if (light != null) try { light(vk, k.Scan, false); } catch { }
            if (CountChanged != null) CountChanged(Count);
        }

        // "Shift + S", written as the Teclas page writes the app's keys.
        private static string Combo(int vk, int scan, uint mods)
        {
            var sb = new System.Text.StringBuilder();
            if ((mods & Native.MOD_CONTROL) != 0) sb.Append("Ctrl + ");
            if ((mods & Native.MOD_SHIFT) != 0) sb.Append("Shift + ");
            if ((mods & Native.MOD_ALT) != 0) sb.Append("Alt + ");
            if ((mods & Native.MOD_WIN) != 0) sb.Append("Win + ");
            sb.Append(KeyNames.Name(vk, scan));
            return sb.ToString();
        }

        // Combinations that belong to Windows, never to the game.
        internal static bool IsSystemCombo(int vk, uint mods)
        {
            bool alt = (mods & Native.MOD_ALT) != 0, ctrl = (mods & Native.MOD_CONTROL) != 0;
            if (alt && (vk == KeyNames.VK_TAB || vk == KeyNames.VK_ESCAPE || vk == KeyNames.VK_F4)) return true;
            if (ctrl && vk == KeyNames.VK_ESCAPE) return true;
            return false;
        }

        // ---- the steps ----

        // One thing that happened, in the order it goes into the macro.
        private class Event
        {
            public long T;        // when it starts
            public long End;      // when the next one may start (its pause counts from here)
            public long MouseUp;  // physical release, even when a tap overlaps a key
            public Step Step;
            public bool Mouse;
            public int Order;
            public bool ZeroKeyUp;
        }

        private class RecordingBlock
        {
            public long Start, End;
            public readonly List<KeyCapture> Keys = new List<KeyCapture>();
            public readonly List<Event> Events = new List<Event>();
            public bool ExactKeys;
        }

        // Turns raw press/release pairs and keys into steps. The pause after a
        // step is the real quiet gap from its end to the next thing. The last
        // step keeps the quiet gap up to Stop, including an intentional wait
        // with the game in front. No interval is guessed from earlier actions.
        //
        // An isolated key under 200 ms is a tap. Overlapping keys, however
        // short, use Down/Up: a modifier must still be held for its action.
        // Connected overlapping keys form one block, with its inner clicks.
        // If a prior mouse hold blocks it, the whole block moves just enough
        // to fit; later blocks keep their original time wherever there is room.
        // Inside a block no key time may move independently. A mouse action
        // covering a key edge has no exact representation in this format:
        // report it and keep the raw take, instead of lengthening a walk.
        private List<Step> Build()
        {
            BuildProblem = null;
            FrameTiming = null;
            var blocks = new List<RecordingBlock>();
            var orderedKeys = new List<KeyCapture>(_keys);
            orderedKeys.Sort(delegate(KeyCapture a, KeyCapture b)
            {
                int c = a.DownMs.CompareTo(b.DownMs);
                return c != 0 ? c : b.UpMs.CompareTo(a.UpMs);
            });
            RecordingBlock keyBlock = null;
            foreach (var k in orderedKeys)
            {
                // Merely touching intervals are not concurrent: Up goes before
                // Down at that time. Equal starts of real holds do overlap.
                if (keyBlock == null || k.DownMs >= keyBlock.End)
                {
                    keyBlock = new RecordingBlock { Start = k.DownMs, End = Math.Max(k.DownMs, k.UpMs) };
                    blocks.Add(keyBlock);
                }
                else keyBlock.End = Math.Max(keyBlock.End, k.UpMs);
                keyBlock.Keys.Add(k);
            }

            int order = 0;
            foreach (var c in _captures)
            {
                var s = new Step { X = c.X, Y = c.Y, X2 = c.X2, Y2 = c.Y2, Path = c.Path, Button = c.Right ? "right" : null };
                double dx = (double)c.X2 - c.X, dy = (double)c.Y2 - c.Y;
                int dist = (int)Math.Min(int.MaxValue, Math.Sqrt(dx * dx + dy * dy));
                long heldRaw = Math.Max(0, c.UpMs - c.DownMs);
                int held = (int)Math.Min(Macro.MaxStepDurationMs, heldRaw);

                if (!c.Right && (dist >= SwipeThresholdPx || c.IsDrag))
                {
                    s.KindValue = StepKind.Swipe;
                    s.DurationMs = Math.Max(100, held);
                    s.Drag = c.Drag;   // the curve the drag actually followed
                }
                else if (held >= HoldThresholdMs)
                {
                    s.KindValue = StepKind.Hold;
                    s.X2 = c.X; s.Y2 = c.Y;
                    s.DurationMs = held;
                }
                else
                {
                    s.KindValue = StepKind.Tap;
                    s.X2 = c.X; s.Y2 = c.Y;
                    s.DurationMs = 0;
                }
                RecordingBlock owner = null;
                foreach (var block in blocks)
                    if (block.Keys.Count > 0 && c.DownMs >= block.Start && c.DownMs < block.End) { owner = block; break; }
                if (owner == null)
                {
                    owner = new RecordingBlock { Start = c.DownMs, End = c.UpMs };
                    blocks.Add(owner);
                }
                // A tap consumes no playback time. Subtracting its physical
                // button-down duration would shorten the key held around it.
                long end = owner.Keys.Count > 0 ? c.DownMs + s.ActionMs() : c.UpMs;
                owner.Events.Add(new Event { T = c.DownMs, End = end, MouseUp = c.UpMs, Step = s, Mouse = true, Order = order++ });
            }

            foreach (var block in blocks)
            {
                bool simultaneous = block.Keys.Count > 1 || block.Events.Count > 0;
                block.ExactKeys = simultaneous;
                foreach (var k in block.Keys)
                {
                    long d = Math.Max(0, k.UpMs - k.DownMs);
                    var key = new Step { KeyVk = k.Vk, KeyScan = k.Scan, KeyName = k.Name };
                    if (!simultaneous && d < KeyTapThresholdMs)
                    {
                        key.KindValue = StepKind.Tap;
                        block.Events.Add(new Event { T = k.DownMs, End = k.UpMs, Step = key, Order = order++ });
                        continue;
                    }
                    if (!simultaneous && d <= Macro.MaxStepDurationMs)
                    {
                        key.KindValue = StepKind.Hold;
                        key.DurationMs = (int)d;
                        block.Events.Add(new Event { T = k.DownMs, End = k.UpMs, Step = key, Order = order++ });
                        continue;
                    }
                    block.ExactKeys = true;
                    key.KindValue = StepKind.Down;
                    block.Events.Add(new Event { T = k.DownMs, End = k.DownMs, Step = key, Order = order++ });
                    var release = new Step { KeyVk = k.Vk, KeyScan = k.Scan, KeyName = k.Name, Kind = (int)StepKind.Up };
                    block.Events.Add(new Event { T = k.UpMs, End = k.UpMs, Step = release, Order = order++, ZeroKeyUp = d == 0 });
                }
                block.Events.Sort(CompareEvents);
            }

            blocks.Sort(delegate(RecordingBlock a, RecordingBlock b)
            {
                int c = a.Start.CompareTo(b.Start);
                return c != 0 ? c : CompareEvents(a.Events[0], b.Events[0]);
            });

            var events = new List<Event>();
            // Preserve physical times in final step order, before shifting
            // blocks or rounding playback delays. KeepOnWindow rebuilds this.
            var timing = FrameAction != null && _stoppedAtMs.HasValue
                ? MacroFrameTiming.Begin(order, _stoppedAtMs.Value) : null;
            Event previous = null;
            foreach (var block in blocks)
            {
                var first = block.Events[0];
                long shift = previous == null ? 0 : Math.Max(0, EarliestAfter(previous, first) - block.Start);
                foreach (var e in block.Events)
                {
                    long at = e.T + shift;
                    long earliest = previous == null ? at : EarliestAfter(previous, e);
                    if (at < earliest && block.ExactKeys && e.Step.IsKey)
                    {
                        BuildProblem = "Uma tecla começa ou termina durante um clique segurado ou arrasto. " +
                            "Não montei o macro: isso mudaria o tempo da tecla. Os registros desta gravação foram mantidos; " +
                            "grave as teclas fora desse clique longo.";
                        return new List<Step>();
                    }
                    long moved = Math.Max(at, earliest) - e.T;
                    if (timing != null) timing.Add(e.T, e.Mouse ? e.MouseUp : e.End);
                    e.T += moved;
                    e.End += moved;
                    events.Add(e);
                    previous = e;
                }
            }

            var steps = new List<Step>(events.Count);
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (i < events.Count - 1)
                {
                    var next = events[i + 1];
                    long gap = next.T - EndBefore(e, next);
                    // Between two clicks the pause keeps its 50 ms floor, as
                    // before 3.4; around a key it is what it was ("Solta D",
                    // 30 ms, "Solta W").
                    e.Step.DelayAfterMs = e.Mouse && next.Mouse ? ClampDelay(gap) : ClampKeyDelay(gap);
                }
                steps.Add(e.Step);
            }

            if (steps.Count > 0)
            {
                // Event times include any shifts needed to serialize held
                // actions. Such shifts consume available quiet time instead
                // of extending the final wait. A raw Build without Stop has
                // no recorded endpoint and therefore invents no trailing gap.
                long lastEnd = events[events.Count - 1].End;
                long stoppedAt = _stoppedAtMs ?? lastEnd;
                steps[steps.Count - 1].DelayAfterMs = ClampKeyDelay(stoppedAt - lastEnd);
                if (timing != null && timing.Bind(steps)) FrameTiming = timing;
            }
            return steps;
        }

        private static int Rank(Event e)
        {
            if (e.Step.IsKey && e.Step.KindValue == StepKind.Up) return e.ZeroKeyUp ? 3 : 0;
            // A key pressed at the very same millisecond as a click must be
            // down for that click. Modifiers precede ordinary keys in a tie.
            if (e.Step.IsKey && e.Step.KindValue == StepKind.Down) return KeyNames.IsModifier(e.Step.KeyVk) ? 1 : 2;
            return e.Step.IsKey ? 3 : 4;
        }

        private static int CompareEvents(Event a, Event b)
        {
            int c = a.T.CompareTo(b.T);
            if (c == 0) c = Rank(a).CompareTo(Rank(b));
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        }

        private static long EndBefore(Event e, Event next)
        {
            // Keep the old release-to-press quiet gap between plain mouse
            // clicks and before an isolated key tap (whose 50 ms duration is
            // approximate too). A held key needs the actual playback end.
            return e.Mouse && next.Step.IsKey && next.Step.KindValue != StepKind.Tap ? e.T + e.Step.ActionMs() : e.End;
        }

        private static long EarliestAfter(Event e, Event next)
        {
            return EndBefore(e, next) + (e.Mouse && next.Mouse ? 50 : 0);
        }

        private static int ClampDelay(long milliseconds)
        {
            return (int)Math.Max(50L, Math.Min((long)Macro.MaxDelayAfterMs, milliseconds));
        }

        private static int ClampKeyDelay(long milliseconds)
        {
            return (int)Math.Max(0L, Math.Min((long)Macro.MaxDelayAfterMs, milliseconds));
        }

        public void Dispose()
        {
            StopHooks();
        }
    }
}
