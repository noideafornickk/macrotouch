using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch
{
    public enum PlayerState { Idle, Countdown, Running, Paused, Stopped }

    // Where a step goes. The emulator route delivers it inside Android over
    // ADB (window may be covered); the desktop route drives the real mouse,
    // the way TinyTask does (game must be in front).
    public interface IMacroInput
    {
        bool Tap(int x, int y, Func<bool> cancelled);
        bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled);
        bool Hold(int x, int y, int durationMs, Func<bool> cancelled);
        int LastActionMs { get; }

        // The pieces a recorded mouse path is replayed with. Only the real
        // mouse has them; the emulator route ignores travel altogether.
        bool SupportsPath { get; }
        bool Move(int x, int y);
        bool Press();
        bool Release();

        // One click wherever the pointer is right now, for the auto-clicker.
        // Only the real mouse has a "where the pointer is".
        bool ClickHere(bool rightButton, Func<bool> cancelled);

        // Called from Player.Stop as well as from the worker. It must be safe
        // from another thread and, most importantly, must release a pressed
        // real mouse button before returning.
        void Cancel();
    }

    // Extra information exposed by inputs that ultimately drive the Windows
    // pointer. Player uses it to turn a rejected coordinate/covered target
    // into a hard, explanatory stop instead of retrying a dangerous action.
    public interface IDesktopMacroInput
    {
        bool TargetBlocked { get; }
        // A jittered point pulled back inside the area its step was validated
        // in, in the coordinates the caller uses.
        Point KeepJitterInside(Point basePoint, Point jittered);
        // While a real button is held, the physical pointer must remain at the
        // last point the macro approved. A person/device moving it aborts the
        // gesture instead of redirecting it inside the same window.
        bool PointerSafe { get; }
    }

    // A dynamically mapped input stores steps in the recorded window's
    // coordinate space. Glide needs to convert the physical cursor back to
    // that space before interpolating; otherwise it would mix two coordinate
    // systems while a window is moved or resized.
    public interface ILogicalCoordinateInput
    {
        bool TryScreenToLogical(Point screenPoint, out Point logicalPoint);
    }

    // The game's drawable area as a picture: a PC game's client area, or the
    // Android screen. Steps that look for their button use it, and so do
    // flows, which look for whole screens.
    public interface IGameView
    {
        // The picture now, and where its pixel (0,0) is on the screen (0,0 for
        // Android, whose picture is the screen itself). False: no picture now
        // (window gone or minimised, capture refused).
        bool Grab(out Pixels picture, out Point origin);
    }

    // Keys (3.4), pressed and released one at a time, so several can be held
    // together (W with D) with clicks in between. An input that cannot press
    // keys does not implement it, and a macro with keys stops there with a
    // message instead of skipping them.
    public interface IKeyInput
    {
        // False: refused (the game is not in front, the emulator has no
        // keyboard); KeyProblem says why.
        bool KeyDown(Step key);
        bool KeyUp(Step key);
        // Releases every key this input pressed and did not release. Safe
        // from any thread, like IMacroInput.Cancel.
        void ReleaseKeys();
        string KeyProblem { get; }
    }

    // Optional capabilities: old/custom inputs remain source compatible.
    // Cleanup is bounded and is called on the playback worker, never by Stop.
    public interface IKeyCleanupInput
    {
        bool HasPendingKeys { get; }
        bool ReleasePendingKeys();
    }

    public interface IKeyIdentityInput
    {
        int EffectiveKeyVk(Step key);
    }

    // A click, hold or drag with the right mouse button (3.4). The emulator
    // has none: Android has no right button.
    public interface IButtonInput
    {
        bool Tap(int x, int y, bool right, Func<bool> cancelled);
        bool Hold(int x, int y, int durationMs, bool right, Func<bool> cancelled);
        bool Swipe(int x1, int y1, int x2, int y2, int durationMs, bool right, Func<bool> cancelled);
    }

    public class AdbInput : IMacroInput, IKeyInput, IKeyCleanupInput, IKeyIdentityInput
    {
        private readonly Adb _adb;
        private volatile bool _keysCancelled;
        private int _maxX = int.MaxValue, _maxY = int.MaxValue;
        public AdbInput(Adb adb) { _adb = adb; }

        internal void SetBounds(int width, int height)
        {
            if (width > 0) _maxX = width - 1;
            if (height > 0) _maxY = height - 1;
        }

        private void Clamp(ref int x, ref int y)
        {
            x = Math.Max(0, Math.Min(_maxX, x));
            y = Math.Max(0, Math.Min(_maxY, y));
        }

        // Adb.Run is synchronous. Put it on a helper thread so a deadline can
        // close the long-lived shell immediately instead of waiting for a long
        // Android swipe/hold to finish.
        private bool RunCancelable(Func<int, bool> action, Func<bool> cancelled)
        {
            int requestGeneration = _adb.CancellationGeneration;
            if (cancelled != null && cancelled()) return false;
            if (cancelled == null) return action(requestGeneration);

            bool result = false;
            var t = new Thread(delegate()
            {
                try
                {
                    if (cancelled() || requestGeneration != _adb.CancellationGeneration) return;
                    result = action(requestGeneration);
                }
                catch { result = false; }
            });
            t.IsBackground = true;
            t.Name = "MacroTouch.AdbInput";
            t.Start();
            while (!t.Join(20))
            {
                if (!cancelled()) continue;
                try { _adb.CloseShell(); } catch { }
                // Killing/closing the shell wakes Adb.Run. A short bounded
                // join prevents the next run from racing that old command.
                t.Join(1000);
                return false;
            }
            return !cancelled() && result;
        }

        public bool Tap(int x, int y, Func<bool> cancelled)
        {
            Clamp(ref x, ref y);
            int tx = x, ty = y;
            return RunCancelable(delegate(int generation) { return _adb.Tap(tx, ty, generation); }, cancelled);
        }
        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled)
        {
            Clamp(ref x1, ref y1); Clamp(ref x2, ref y2);
            int ax = x1, ay = y1, bx = x2, by = y2, ms = durationMs;
            return RunCancelable(delegate(int generation) { return _adb.Swipe(ax, ay, bx, by, ms, generation); }, cancelled);
        }
        public bool Hold(int x, int y, int durationMs, Func<bool> cancelled)
        {
            Clamp(ref x, ref y);
            int tx = x, ty = y, ms = durationMs;
            return RunCancelable(delegate(int generation) { return _adb.Swipe(tx, ty, tx, ty, ms, generation); }, cancelled);
        }
        public int LastActionMs { get { return _adb.LastActionMs; } }
        public bool SupportsPath { get { return false; } }
        public bool Move(int x, int y) { return true; }
        public bool Press() { return true; }
        public bool Release() { return true; }
        public bool ClickHere(bool rightButton, Func<bool> cancelled) { return false; }
        public void Cancel()
        {
            // Stop is also called on the UI thread. Signal the key operation
            // without waiting for its transport lock; the worker releases its
            // owned keys before publishing completion.
            _keysCancelled = true;
            _adb.CancelKeyWait();
            try { _adb.CloseShell(); } catch { }
        }

        // Keys go straight into Android's keyboard, through a shell of their
        // own: they need no window in front, and a tap that takes a second
        // never delays a key's release (Adb.SendKey).
        public bool KeyDown(Step key) { return !_keysCancelled && _adb.SendKey(key, true, delegate { return _keysCancelled; }); }
        public bool KeyUp(Step key) { return !_keysCancelled && _adb.SendKey(key, false); }
        public void ReleaseKeys() { try { _adb.ReleaseKeys(); } catch { } }
        public string KeyProblem { get { return _adb.KeyProblem; } }
        public bool HasPendingKeys { get { return _adb.HasPendingKeys; } }
        public bool ReleasePendingKeys() { return _adb.ReleasePendingKeys(); }
        public int EffectiveKeyVk(Step key) { return KeyNames.EffectiveVk(key, IntPtr.Zero, true); }
        internal Adb KeyOwner { get { return _adb; } }

        // A fresh input on the same emulator, with the same screen bounds and
        // not cancelled: Cancel is for good (a stopped run presses nothing
        // more), and each editor test ends with one (Player.TestStep).
        internal AdbInput ForOneTest()
        {
            var copy = new AdbInput(_adb);
            copy._maxX = _maxX;
            copy._maxY = _maxY;
            return copy;
        }
    }

    // Real mouse through SendInput. Coordinates are screen pixels; they are
    // normalised to the 0..65535 grid Windows uses for absolute moves across
    // the whole virtual desktop, so a second monitor works too.
    public class DesktopInput : IMacroInput, IDesktopMacroInput, IKeyInput, IButtonInput, IKeyCleanupInput, IKeyIdentityInput
    {
        public int LastActionMs { get; private set; }
        private readonly object _buttonGate = new object();
        private readonly object _boundsGate = new object();
        private bool _leftDown, _rightDown;
        private Rectangle _bounds;
        private bool _hasBounds;
        private IntPtr _targetWindow;
        private Point _expectedCursor;
        private bool _hasExpectedCursor;
        // SendInput's absolute grid (0..65535 over the virtual desktop) can
        // land one pixel off after the round trip; two absorbs that on any
        // monitor layout while a hand bumping the mouse still moves further.
        private const int CursorTolerancePx = 2;

        public bool TargetBlocked { get; private set; }
        public bool ButtonDown
        {
            get { lock (_buttonGate) return _leftDown || _rightDown; }
        }

        // Tests stand in for Windows here: a test run never sends real input,
        // the cursor is where the test says, and so is the window under a
        // point. Always null in the app.
        internal static Func<uint, int, int, bool> SendForTests = null;
        internal static Func<Point> CursorForTests = null;
        internal static Func<Point, IntPtr> WindowAtForTests = null;

        // Screen macros tied to a window can constrain every coordinate-based
        // action to that window. Rectangle.Empty removes the constraint. The
        // auto-clicker's ClickHere intentionally does not use these bounds.
        public void SetBounds(Rectangle bounds)
        {
            lock (_boundsGate)
            {
                _hasBounds = bounds.Width > 0 && bounds.Height > 0;
                _bounds = _hasBounds ? bounds : Rectangle.Empty;
            }
        }

        // The rectangle prevents an out-of-range coordinate, while the HWND
        // prevents a topmost/overlay window from receiving the click. The
        // target can be filled later for an old unbound macro, once the user
        // puts the intended window in front.
        public void SetTargetWindow(IntPtr window)
        {
            lock (_boundsGate) _targetWindow = window;
        }

        private bool TargetOwnsPoint(int x, int y)
        {
            IntPtr expected;
            lock (_boundsGate) expected = _targetWindow;
            if (expected == IntPtr.Zero) return true;
            var at = WindowAtForTests;
            var under = at != null ? at(new Point(x, y)) : Native.WindowFromPoint(new Native.POINT { X = x, Y = y });
            if (under == IntPtr.Zero) return false;
            var root = Native.GetAncestor(under, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = under;
            return root == expected;
        }

        private bool TargetOwnsCursor()
        {
            Native.POINT point;
            return Native.GetCursorPos(out point) && TargetOwnsPoint(point.X, point.Y);
        }

        private void ExpectCursor(int x, int y)
        {
            lock (_boundsGate)
            {
                _expectedCursor = new Point(x, y);
                _hasExpectedCursor = true;
            }
        }

        private void ForgetExpectedCursor()
        {
            lock (_boundsGate) _hasExpectedCursor = false;
        }

        private bool CursorMatchesExpected()
        {
            Point expected;
            Rectangle bounds;
            bool hasExpected, hasBounds;
            lock (_boundsGate)
            {
                expected = _expectedCursor;
                hasExpected = _hasExpectedCursor;
                bounds = _bounds;
                hasBounds = _hasBounds;
            }
            if (!hasExpected) return false;

            Native.POINT actual;
            var stand = CursorForTests;
            if (stand != null) { var p = stand(); actual = new Native.POINT { X = p.X, Y = p.Y }; }
            else if (!Native.GetCursorPos(out actual)) return false;
            if (!SameApprovedPoint(expected, new Point(actual.X, actual.Y))) return false;
            if (hasBounds && !bounds.Contains(actual.X, actual.Y)) return false;
            return TargetOwnsPoint(actual.X, actual.Y);
        }

        internal static bool SameApprovedPoint(Point expected, Point actual)
        {
            return Math.Abs((long)actual.X - expected.X) <= CursorTolerancePx &&
                   Math.Abs((long)actual.Y - expected.Y) <= CursorTolerancePx;
        }

        public bool PointerSafe
        {
            get
            {
                if (!ButtonDown) return true;
                bool safe = CursorMatchesExpected();
                if (!safe) TargetBlocked = true;
                return safe;
            }
        }

        private static bool Send(uint flags, int dx, int dy)
        {
            var stand = SendForTests;
            if (stand != null) return stand(flags, dx, dy);
            var input = new Native.INPUT[1];
            input[0].type = Native.INPUT_MOUSE;
            input[0].mi.dx = dx;
            input[0].mi.dy = dy;
            input[0].mi.dwFlags = flags;
            return Native.SendInput(1, input, Marshal.SizeOf(typeof(Native.INPUT))) == 1;
        }

        public static bool MoveTo(int x, int y)
        {
            var vs = SystemInformation.VirtualScreen;
            x = Math.Max(vs.Left, Math.Min(vs.Right - 1, x));
            y = Math.Max(vs.Top, Math.Min(vs.Bottom - 1, y));
            int nx = (int)Math.Round((x - vs.Left) * 65535.0 / Math.Max(1, vs.Width - 1));
            int ny = (int)Math.Round((y - vs.Top) * 65535.0 / Math.Max(1, vs.Height - 1));
            return Send(Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK, nx, ny);
        }

        private bool MoveWithinBounds(int x, int y)
        {
            // Never overwrite evidence of physical interference by snapping a
            // pressed pointer back onto the recorded path. Release and stop.
            if (ButtonDown && !CursorMatchesExpected())
            {
                TargetBlocked = true;
                return false;
            }
            var vs = SystemInformation.VirtualScreen;
            long left = vs.Left, top = vs.Top, right = (long)vs.Left + vs.Width, bottom = (long)vs.Top + vs.Height;
            Rectangle bounds;
            bool hasBounds;
            lock (_boundsGate)
            {
                bounds = _bounds;
                hasBounds = _hasBounds;
            }
            if (hasBounds)
            {
                left = Math.Max(left, (long)bounds.Left);
                top = Math.Max(top, (long)bounds.Top);
                right = Math.Min(right, (long)bounds.Left + bounds.Width);
                bottom = Math.Min(bottom, (long)bounds.Top + bounds.Height);
            }
            if (right <= left || bottom <= top) return false;
            // Never turn an invalid step into a valid edge click. In a game,
            // that silent clamp could move a harmless action onto a destructive
            // button. Mapping and jitter must prove the requested point fits.
            if ((long)x < left || (long)x >= right || (long)y < top || (long)y >= bottom)
            {
                TargetBlocked = true;
                return false;
            }
            if (!TargetOwnsPoint(x, y)) { TargetBlocked = true; return false; }
            if (!MoveTo(x, y)) return false;
            ExpectCursor(x, y);
            return true;
        }

        private bool SetButton(bool right, bool down)
        {
            lock (_buttonGate)
            {
                bool state = right ? _rightDown : _leftDown;
                if (state == down) return true;
                uint flag = right
                    ? (down ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_RIGHTUP)
                    : (down ? Native.MOUSEEVENTF_LEFTDOWN : Native.MOUSEEVENTF_LEFTUP);
                if (!Send(flag, 0, 0)) return false;
                if (right) _rightDown = down; else _leftDown = down;
                return true;
            }
        }

        private static bool Cancelled(Func<bool> cancelled)
        {
            return cancelled != null && cancelled();
        }

        private static bool Wait(int ms, Func<bool> cancelled)
        {
            int waited = 0;
            while (waited < ms)
            {
                if (Cancelled(cancelled)) return false;
                int chunk = Math.Min(10, ms - waited);
                Thread.Sleep(chunk);
                waited += chunk;
            }
            return !Cancelled(cancelled);
        }

        private bool WaitAtExpected(int ms, Func<bool> cancelled)
        {
            int waited = 0;
            while (waited < ms)
            {
                if (Cancelled(cancelled)) return false;
                if (!CursorMatchesExpected()) { TargetBlocked = true; return false; }
                int chunk = Math.Min(10, ms - waited);
                Thread.Sleep(chunk);
                waited += chunk;
            }
            if (Cancelled(cancelled)) return false;
            if (!CursorMatchesExpected()) { TargetBlocked = true; return false; }
            return true;
        }

        // A length the person chose (Segurar), measured on the clock. The
        // waits above count the 10 ms slices they ask for, and Windows sleeps
        // each slice for a whole tick (15.6 ms): a 1 s hold lasted 1.57 s.
        // They stay as they are on purpose: the taps games already register
        // are the ones they make.
        private bool HoldAtExpected(int ms, Func<bool> cancelled)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < ms)
            {
                if (Cancelled(cancelled)) return false;
                if (!CursorMatchesExpected()) { TargetBlocked = true; return false; }
                Thread.Sleep((int)Math.Max(1, Math.Min(10, ms - clock.ElapsedMilliseconds)));
            }
            if (Cancelled(cancelled)) return false;
            if (!CursorMatchesExpected()) { TargetBlocked = true; return false; }
            return true;
        }

        private bool PressExpected(bool right)
        {
            if (!CursorMatchesExpected()) { TargetBlocked = true; return false; }
            return SetButton(right, true);
        }

        private bool ReleaseExpected(bool right)
        {
            bool safe = !ButtonDown || CursorMatchesExpected();
            if (!safe) TargetBlocked = true;
            bool released = SetButton(right, false);
            ForgetExpectedCursor();
            return safe && released;
        }

        // Before a press, the pointer only has to BE at the point when the
        // button goes down. Checking it during the 25 ms settle stopped runs
        // over the SendInput round trip and over games that nudge the cursor
        // once; one re-positioning is allowed, then the press point decides.
        private bool SettleAt(int x, int y, Func<bool> cancelled)
        {
            if (!Wait(25, cancelled)) return false;
            if (CursorMatchesExpected()) return true;
            if (!MoveWithinBounds(x, y) || !Wait(15, cancelled)) return false;
            if (CursorMatchesExpected()) return true;
            TargetBlocked = true;
            return false;
        }

        public bool Tap(int x, int y, Func<bool> cancelled) { return Tap(x, y, false, cancelled); }

        public bool Tap(int x, int y, bool right, Func<bool> cancelled)
        {
            TargetBlocked = false;
            var sw = Stopwatch.StartNew();
            bool down = false, ok = false;
            try
            {
                if (Cancelled(cancelled) || !MoveWithinBounds(x, y) || !SettleAt(x, y, cancelled)) return false;
                if (Cancelled(cancelled) || !PressExpected(right)) return false;
                down = true;
                if (!WaitAtExpected(45, cancelled)) return false;
                ok = true;
            }
            finally
            {
                if (down && !ReleaseExpected(right)) ok = false;
                LastActionMs = (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds);
            }
            return ok && !Cancelled(cancelled);
        }

        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled)
        {
            return Swipe(x1, y1, x2, y2, durationMs, false, cancelled);
        }

        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, bool right, Func<bool> cancelled)
        {
            TargetBlocked = false;
            var sw = Stopwatch.StartNew();
            bool down = false, ok = false;
            try
            {
                if (Cancelled(cancelled) || !MoveWithinBounds(x1, y1) || !SettleAt(x1, y1, cancelled)) return false;
                if (Cancelled(cancelled) || !PressExpected(right)) return false;
                down = true;
                durationMs = Math.Max(50, durationMs);
                var motion = Stopwatch.StartNew();
                while (motion.ElapsedMilliseconds < durationMs)
                {
                    if (Cancelled(cancelled)) return false;
                    long left = durationMs - motion.ElapsedMilliseconds;
                    if (!WaitAtExpected((int)Math.Min(16, left), cancelled)) return false;
                    double u = Math.Min(1.0, motion.ElapsedMilliseconds / (double)durationMs);
                    int x = (int)Math.Round(x1 + ((long)x2 - x1) * u);
                    int y = (int)Math.Round(y1 + ((long)y2 - y1) * u);
                    if (!MoveWithinBounds(x, y)) return false;
                }
                if (Cancelled(cancelled) || !MoveWithinBounds(x2, y2)) return false;
                ok = true;
            }
            finally
            {
                if (down && !ReleaseExpected(right)) ok = false;
                LastActionMs = (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds);
            }
            return ok && !Cancelled(cancelled);
        }

        public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return Hold(x, y, durationMs, false, cancelled); }

        public bool Hold(int x, int y, int durationMs, bool right, Func<bool> cancelled)
        {
            TargetBlocked = false;
            var sw = Stopwatch.StartNew();
            bool down = false, ok = false;
            try
            {
                if (Cancelled(cancelled) || !MoveWithinBounds(x, y) || !SettleAt(x, y, cancelled)) return false;
                if (Cancelled(cancelled) || !PressExpected(right)) return false;
                down = true;
                if (!HoldAtExpected(Math.Max(50, durationMs), cancelled)) return false;
                ok = true;
            }
            finally
            {
                if (down && !ReleaseExpected(right)) ok = false;
                LastActionMs = (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds);
            }
            return ok && !Cancelled(cancelled);
        }

        // ---- keys (3.4) ----

        private readonly object _keyGate = new object();
        private readonly List<Step> _keysDown = new List<Step>();
        public string KeyProblem { get; private set; }

        // Tests stand in for Windows here, as with the mouse.
        internal static Func<Step, bool, bool> SendKeyForTests = null;
        internal static Func<IntPtr> ForegroundForTests = null;

        // A key goes to the window in front, whatever is under the pointer:
        // it is only pressed with the game's window there. Released always.
        public bool KeyDown(Step key)
        {
            KeyProblem = null;
            if (key == null || !key.IsKey) return false;
            if (!TargetInFront())
            {
                KeyProblem = "o jogo não está na frente";
                TargetBlocked = true;
                return false;
            }
            lock (_keyGate)
            {
                if (_keysDown.Exists(key.SameKey)) return true;
                if (!SendKey(key, false)) { KeyProblem = "o Windows recusou a tecla"; return false; }
                _keysDown.Add(key);
                return true;
            }
        }

        public bool KeyUp(Step key)
        {
            if (key == null || !key.IsKey) return false;
            lock (_keyGate)
            {
                int at = _keysDown.FindIndex(key.SameKey);
                if (at < 0) return true;
                bool sent;
                try { sent = SendKey(_keysDown[at], true); }
                catch { sent = false; }
                if (!sent) { KeyProblem = "o Windows não confirmou a soltura da tecla"; return false; }
                _keysDown.RemoveAt(at);
                KeyProblem = null;
                return true;
            }
        }

        public void ReleaseKeys()
        {
            ReleasePendingKeys();
        }

        public bool HasPendingKeys { get { lock (_keyGate) return _keysDown.Count != 0; } }

        public bool ReleasePendingKeys()
        {
            lock (_keyGate)
            {
                // Failed ups remain owned. Do not release arbitrary keyboard
                // state, or retry forever after the person takes over.
                var keys = new List<Step>(_keysDown);
                for (int i = keys.Count - 1; i >= 0; i--) KeyUp(keys[i]);
                return _keysDown.Count == 0;
            }
        }

        public int EffectiveKeyVk(Step key)
        {
            IntPtr target;
            lock (_boundsGate) target = _targetWindow;
            return KeyNames.EffectiveVk(key, target, false);
        }

        private bool TargetInFront()
        {
            IntPtr expected;
            lock (_boundsGate) expected = _targetWindow;
            if (expected == IntPtr.Zero) return false;
            var stand = ForegroundForTests;
            var fg = stand != null ? stand() : Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var root = Native.GetAncestor(fg, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = fg;
            return root == expected;
        }

        // By scan code, the way a keyboard does it, which is what games read.
        // Pause and Print Screen have no single scan code and go by their
        // virtual-key code.
        internal static bool SendKey(Step key, bool up)
        {
            var stand = SendKeyForTests;
            if (stand != null) return stand(key, up);
            var input = new Native.KEYINPUT[1];
            input[0].type = Native.INPUT_KEYBOARD;
            bool extended = (key.KeyScan & 0x100) != 0;
            bool byVk = key.KeyVk == KeyNames.VK_PAUSE || key.KeyVk == KeyNames.VK_SNAPSHOT || (key.KeyScan & 0xFF) == 0;
            input[0].u.ki.wScan = (ushort)(key.KeyScan & 0xFF);
            input[0].u.ki.wVk = byVk ? (ushort)key.KeyVk : (ushort)0;
            input[0].u.ki.dwFlags = (byVk ? 0 : Native.KEYEVENTF_SCANCODE) |
                                    (extended ? Native.KEYEVENTF_EXTENDEDKEY : 0) |
                                    (up ? Native.KEYEVENTF_KEYUP : 0);
            return Native.SendKeyInput(1, input, Marshal.SizeOf(typeof(Native.KEYINPUT))) == 1;
        }

        public bool SupportsPath { get { return true; } }

        // Travel with the button up clicks nothing, so it may cross anything:
        // the app's own compact strip, a notification, the taskbar. Requiring
        // the game under every travel point ended runs whenever the recorded
        // path crossed the strip. The press that follows is checked in full.
        // With the button down (a drag) every point stays strictly checked.
        public bool Move(int x, int y)
        {
            TargetBlocked = false;
            if (ButtonDown) return MoveWithinBounds(x, y);
            var vs = SystemInformation.VirtualScreen;
            if (vs.Width <= 0 || vs.Height <= 0) return false;
            Point to;
            bool onScreen = TravelPoint(vs, x, y, out to);
            if (!MoveTo(to.X, to.Y)) return false;
            // A point off the screen is pulled to its edge only so the travel
            // can go on; nothing was recorded there, so nothing is expected
            // there either, and a press that follows is refused as before.
            if (onScreen) ExpectCursor(to.X, to.Y);
            else ForgetExpectedCursor();
            return true;
        }

        // Where a released-button move actually goes: the point itself, or
        // pulled onto the virtual screen (false) when it lies off it.
        internal static bool TravelPoint(Rectangle screen, int x, int y, out Point to)
        {
            to = new Point(Math.Max(screen.Left, Math.Min(screen.Right - 1, x)),
                           Math.Max(screen.Top, Math.Min(screen.Bottom - 1, y)));
            return to.X == x && to.Y == y;
        }
        public bool Press()
        {
            return PressExpected(false);
        }
        public bool Release() { return ReleaseExpected(false); }

        // The auto-clicker clicks wherever the pointer is, so the pointer is
        // EXPECTED to move while it runs (that is how it is aimed). Only the
        // window under the pointer at press time matters; the "mouse moved
        // during the press" rule of recorded steps made it stop the moment the
        // user touched the mouse.
        public bool ClickHere(bool rightButton, Func<bool> cancelled)
        {
            TargetBlocked = false;
            var sw = Stopwatch.StartNew();
            bool down = false, ok = false;
            try
            {
                if (Cancelled(cancelled)) return false;
                Native.POINT point;
                if (!Native.GetCursorPos(out point) || !TargetOwnsPoint(point.X, point.Y))
                { TargetBlocked = true; return false; }
                if (!SetButton(rightButton, true)) return false;
                down = true;
                if (!Wait(20, cancelled)) return false;
                ok = true;
            }
            finally
            {
                if (down && !SetButton(rightButton, false)) ok = false;
                ForgetExpectedCursor();
                LastActionMs = (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds);
            }
            return ok && !Cancelled(cancelled);
        }

        // Where a jittered point may land: inside the same rectangle the
        // un-jittered step was validated against. Jitter is a few pixels of
        // variation, not a new target, so it is pulled back instead of
        // letting a step near the window edge end the run.
        public Point KeepJitterInside(Point basePoint, Point jittered)
        {
            Rectangle area;
            bool has;
            lock (_boundsGate) { area = _bounds; has = _hasBounds; }
            if (!has) area = SystemInformation.VirtualScreen;
            return ClampJitter(area, basePoint, jittered);
        }

        internal static Point ClampJitter(Rectangle area, Point basePoint, Point jittered)
        {
            if (area.Width <= 0 || area.Height <= 0 || !area.Contains(basePoint)) return basePoint;
            return new Point(Math.Max(area.Left, Math.Min(area.Right - 1, jittered.X)),
                             Math.Max(area.Top, Math.Min(area.Bottom - 1, jittered.Y)));
        }

        public void Cancel()
        {
            // Retry both releases even if one SendInput call fails.
            SetButton(false, false);
            SetButton(true, false);
            ForgetExpectedCursor();
            ReleaseKeys();
        }
    }

    // Maps every coordinate at the last possible boundary. The Player keeps
    // its private step copy in the original window coordinate system, while
    // MainForm updates CurrentBounds only after the target geometry has been
    // observed stable. This also maps recorded paths and editor-created steps.
    public sealed class WindowMappedInput : IMacroInput, IDesktopMacroInput, ILogicalCoordinateInput, IKeyInput, IButtonInput, IKeyCleanupInput, IKeyIdentityInput
    {
        private readonly DesktopInput _inner;
        private readonly Rectangle _recordedBounds;
        private readonly object _gate = new object();
        private Rectangle _currentBounds;
        private bool _mappingBlocked;

        public WindowMappedInput(DesktopInput inner, Rectangle recordedBounds, Rectangle currentBounds)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (!WindowGeometry.ValidBounds(recordedBounds) ||
                !WindowGeometry.CanMap(WindowGeometry.Classify(recordedBounds, currentBounds)))
                throw new ArgumentException("Retangulos de janela incompativeis.");
            _inner = inner;
            _recordedBounds = recordedBounds;
            _currentBounds = currentBounds;
            _inner.SetBounds(currentBounds);
        }

        public bool SetCurrentBounds(Rectangle bounds)
        {
            if (!WindowGeometry.CanMap(WindowGeometry.Classify(_recordedBounds, bounds))) return false;
            lock (_gate) _currentBounds = bounds;
            _inner.SetBounds(bounds);
            return true;
        }

        public Rectangle CurrentBounds { get { lock (_gate) return _currentBounds; } }

        // Where a recorded point is on the screen right now. Read-only: it
        // never marks the mapping as blocked, so watchers can ask freely.
        public bool TryMapPoint(Point recorded, out Point current)
        {
            Rectangle now;
            lock (_gate) now = _currentBounds;
            return WindowGeometry.TryMapPoint(_recordedBounds, now, recorded, out current);
        }

        private bool TryMap(int x, int y, out Point mapped)
        {
            Rectangle current;
            lock (_gate) current = _currentBounds;
            bool ok = WindowGeometry.TryMapPoint(_recordedBounds, current, new Point(x, y), out mapped);
            if (!ok) _mappingBlocked = true;
            return ok;
        }

        private bool TryMapPair(int x1, int y1, int x2, int y2, out Point a, out Point b)
        {
            a = Point.Empty;
            b = Point.Empty;
            Rectangle current;
            lock (_gate) current = _currentBounds;
            bool ok = WindowGeometry.TryMapPoint(_recordedBounds, current, new Point(x1, y1), out a) &&
                      WindowGeometry.TryMapPoint(_recordedBounds, current, new Point(x2, y2), out b);
            if (!ok) _mappingBlocked = true;
            return ok;
        }

        private void BeginAction() { _mappingBlocked = false; }

        public bool Tap(int x, int y, Func<bool> cancelled)
        {
            BeginAction(); Point p;
            return TryMap(x, y, out p) && _inner.Tap(p.X, p.Y, cancelled);
        }

        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled)
        {
            BeginAction(); Point a, b;
            return TryMapPair(x1, y1, x2, y2, out a, out b) &&
                   _inner.Swipe(a.X, a.Y, b.X, b.Y, durationMs, cancelled);
        }

        public bool Hold(int x, int y, int durationMs, Func<bool> cancelled)
        {
            BeginAction(); Point p;
            return TryMap(x, y, out p) && _inner.Hold(p.X, p.Y, durationMs, cancelled);
        }

        public int LastActionMs { get { return _inner.LastActionMs; } }
        public bool SupportsPath { get { return _inner.SupportsPath; } }

        public bool Move(int x, int y)
        {
            BeginAction(); Point p;
            return TryMap(x, y, out p) && _inner.Move(p.X, p.Y);
        }

        public bool Press() { return _inner.Press(); }
        public bool Release() { return _inner.Release(); }
        public bool ClickHere(bool rightButton, Func<bool> cancelled)
        {
            BeginAction();
            return _inner.ClickHere(rightButton, cancelled);
        }
        public void Cancel() { _inner.Cancel(); }

        public bool Tap(int x, int y, bool right, Func<bool> cancelled)
        {
            BeginAction(); Point p;
            return TryMap(x, y, out p) && _inner.Tap(p.X, p.Y, right, cancelled);
        }

        public bool Hold(int x, int y, int durationMs, bool right, Func<bool> cancelled)
        {
            BeginAction(); Point p;
            return TryMap(x, y, out p) && _inner.Hold(p.X, p.Y, durationMs, right, cancelled);
        }

        public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, bool right, Func<bool> cancelled)
        {
            BeginAction(); Point a, b;
            return TryMapPair(x1, y1, x2, y2, out a, out b) &&
                   _inner.Swipe(a.X, a.Y, b.X, b.Y, durationMs, right, cancelled);
        }

        // Keys have no coordinates: nothing to map.
        public bool KeyDown(Step key) { BeginAction(); return _inner.KeyDown(key); }
        public bool KeyUp(Step key) { return _inner.KeyUp(key); }
        public void ReleaseKeys() { _inner.ReleaseKeys(); }
        public string KeyProblem { get { return _inner.KeyProblem; } }
        public bool HasPendingKeys { get { return _inner.HasPendingKeys; } }
        public bool ReleasePendingKeys() { return _inner.ReleasePendingKeys(); }
        public int EffectiveKeyVk(Step key) { return _inner.EffectiveKeyVk(key); }

        // Steps are in recorded-window coordinates here; the same rectangle
        // that every step had to fit is where their jitter must stay.
        public Point KeepJitterInside(Point basePoint, Point jittered)
        {
            return DesktopInput.ClampJitter(_recordedBounds, basePoint, jittered);
        }

        public bool TargetBlocked { get { return _mappingBlocked || _inner.TargetBlocked; } }
        public bool ButtonDown { get { return _inner.ButtonDown; } }
        public bool PointerSafe { get { return _inner.PointerSafe; } }

        public bool TryScreenToLogical(Point screenPoint, out Point logicalPoint)
        {
            Rectangle current;
            lock (_gate) current = _currentBounds;
            return WindowGeometry.TryMapPointBack(_recordedBounds, current, screenPoint, out logicalPoint);
        }
    }

    // Runs a macro on a worker thread. Events are raised on that thread; the
    // UI marshals them. The thread plays a private copy of the steps, so the
    // editor can change the macro while it runs without tripping it.
    public partial class Player
    {
        public event Action<PlayerState, string> StateChanged;
        public event Action<int, TimeSpan> Progress;
        public event Action<string> Finished;

        private Thread _thread;
        private volatile bool _stop;
        private readonly Random _rng = new Random();
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private volatile IMacroInput _activeInput;
        private volatile Stopwatch _runClock;
        private long _deadlineMs = -1;

        public bool IsRunning { get { return _thread != null && _thread.IsAlive; } }
        public int CyclesDone { get; private set; }
        // How long this run has gone (the same clock as the time limit),
        // readable at any moment: the window's clock ticks with it instead of
        // jumping once per cycle, which for a cycle of minutes looked stuck.
        public TimeSpan RunElapsed { get { var c = _runClock; return c == null ? TimeSpan.Zero : c.Elapsed; } }

        // Optional: watches what each step lands on, for screen macros. Set
        // before Start; the loop only calls it, never interprets it.
        public StepAnchors Anchors;
        public int AvgActionMs { get; private set; }

        // Optional: the game's picture, for steps that look for their button
        // (and for flows). Set before Start.
        public IGameView View;

        // Something worth a line while the run goes on ("Passo 5: não achei o
        // botão; pulei o clique"). Raised on the worker thread.
        public event Action<string> Notice;

        private void Say(string text)
        {
            var n = Notice;
            if (n != null) try { n(text); } catch { }
        }

        // Decoded pictures of this run, by the StepFind they belong to (each
        // run plays private copies of the steps, so the objects are its own),
        // and each one at the window's current scale.
        private readonly Dictionary<StepFind, Pixels> _needles = new Dictionary<StepFind, Pixels>();
        private readonly Dictionary<Pixels, KeyValuePair<Size, Pixels>> _scaledNeedles = new Dictionary<Pixels, KeyValuePair<Size, Pixels>>();

        internal Pixels NeedleOf(StepFind find)
        {
            Pixels p;
            lock (_needles)
            {
                if (_needles.TryGetValue(find, out p)) return p;
                p = Pixels.FromPngBase64(find.Image, ImageFind.MaxSide);
                if (p != null && (p.Width != find.W || p.Height != find.H)) p = p.Resize(find.W, find.H);
                _needles[find] = p;
                return p;
            }
        }

        // Where a step's click goes in `view` (its pixels), or null when the
        // picture is not there. Pure: the part of a step's search a test can
        // ask directly. `score`: the best likeness seen (0..100).
        internal static Point? LocateFind(StepFind find, Pixels needle, Pixels view, Func<Pixels, int, int, Pixels> scaled, out int score)
        {
            bool usable;
            return LocateFind(find, needle, view, scaled, out score, out usable);
        }

        private static Point? LocateFind(StepFind find, Pixels needle, Pixels view, Func<Pixels, int, int, Pixels> scaled, out int score, out bool usable)
        {
            score = 0;
            usable = false;
            if (find == null || needle == null || view == null || find.RefW <= 0 || find.RefH <= 0) return null;
            // The window may have been resized since the cut, never reshaped.
            var hit = ImageFind.Look(view, needle, new Rectangle(find.X, find.Y, find.W, find.H),
                                     new Size(find.RefW, find.RefH), find.Where == "near", find.MinScore, scaled);
            usable = !hit.Unusable;
            score = hit.Score;
            if (!hit.Found) return null;
            double s = view.Width / (double)find.RefW;
            var m = hit.Match;
            int cx = m.X + (int)Math.Round(find.ClickX * s), cy = m.Y + (int)Math.Round(find.ClickY * s);
            cx = Math.Max(m.X, Math.Min(m.Right - 1, cx));
            cy = Math.Max(m.Y, Math.Min(m.Bottom - 1, cy));
            return new Point(cx, cy);
        }

        // One scale per picture at a time: the window keeps its size for long
        // stretches, so the last one is nearly always the one asked for.
        private Pixels ScaledNeedle(Pixels needle, int w, int h)
        {
            lock (_scaledNeedles)
            {
                KeyValuePair<Size, Pixels> kv;
                if (_scaledNeedles.TryGetValue(needle, out kv) && kv.Key.Width == w && kv.Key.Height == h) return kv.Value;
                var p = needle.Resize(w, h);
                _scaledNeedles[needle] = new KeyValuePair<Size, Pixels>(new Size(w, h), p);
                return p;
            }
        }

        // The step to play for `st` this time. An ordinary step is itself. A
        // step with a picture: a copy at the picture's place when found;
        // not found, the step itself ("click": where recorded), null ("skip":
        // no action, the pause still runs) or `failure` set ("stop").
        // A yielded or unreadable search is never "not found". A flow owns
        // its retries, so it can release held keys and observe all reactions.
        private Step ResolveFind(Step st, int idx, IMacroInput input, out string failure,
                                 Func<bool> checkpoint, out bool yielded, out bool unreadable, FlowRun flow = null)
        {
            failure = null;
            yielded = unreadable = false;
            if (st == null || !st.HasFind) return st;
            int score;
            var where = FindTarget(st, input, out score, checkpoint, out yielded, out unreadable, flow);
            if (CancelRequested || yielded) return null;
            if (unreadable)
            {
                if (flow != null) return null;
                string problem = "Passo " + (idx + 1) + ": não consegui conferir a imagem do botão";
                if (st.Find.Else == "skip") Say(problem + "; pulei o clique.");
                else failure = problem + ". Parei sem clicar.";
                return null;
            }
            if (where.HasValue)
            {
                var run = st.Clone();
                run.Find = null;
                run.Path = null;   // the recorded approach leads to the old place
                run.X = run.X2 = where.Value.X;
                run.Y = run.Y2 = where.Value.Y;
                return run;
            }
            string why = "Passo " + (idx + 1) + ": não achei o botão" +
                         (score > 0 ? " (o mais parecido ficou em " + score + "%, o mínimo é " + st.Find.MinScore + "%)" : "");
            if (st.Find.Else == "stop") { failure = why + "."; return null; }
            if (st.Find.Else == "click") { Say(why + "; vou usar o ponto gravado."); return st; }
            Say(why + "; pulei o clique.");
            return null;
        }

        // Where a step with a picture clicks this time, in the input's own
        // coordinates, looking for up to Find.WaitMs. Null: not found (or no
        // picture to look at); `score` says how close the best try came.
        private Point? FindTarget(Step st, IMacroInput input, out int score,
                                  Func<bool> checkpoint, out bool yielded, out bool unreadable, FlowRun flow)
        {
            score = 0;
            yielded = false;
            unreadable = true;
            var find = st.Find;
            if (View == null || find == null) return null;
            var needle = NeedleOf(find);
            if (needle == null) return null;
            var clock = Stopwatch.StartNew();
            while (!CancelRequested)
            {
                if (checkpoint != null && checkpoint()) { yielded = true; return null; }
                Pixels picture;
                Point origin;
                unreadable = !GrabGame(flow, out picture, out origin);
                if (unreadable && flow != null) return null;
                if (checkpoint != null && checkpoint()) { yielded = true; return null; }
                if (!unreadable)
                {
                    int tryScore;
                    bool usable;
                    var hit = LocateFind(find, needle, picture, ScaledNeedle, out tryScore, out usable);
                    if (!usable) { unreadable = true; return null; }
                    if (checkpoint != null && checkpoint()) { yielded = true; return null; }
                    score = Math.Max(score, tryScore);
                    if (hit.HasValue)
                    {
                        var onScreen = new Point(origin.X + hit.Value.X, origin.Y + hit.Value.Y);
                        var mapped = input as ILogicalCoordinateInput;
                        if (mapped == null) return onScreen;
                        Point logical;
                        if (mapped.TryScreenToLogical(onScreen, out logical)) return logical;
                        unreadable = true;
                        return null;
                    }
                }
                if (clock.ElapsedMilliseconds >= find.WaitMs) return null;
                if (checkpoint == null)
                {
                    if (SleepUnlessStopped(250)) return null;
                }
                else
                {
                    // A long button search remains a flow wait, not one
                    // indivisible mouse action. Keep reactions responsive.
                    var wait = Stopwatch.StartNew();
                    while (wait.ElapsedMilliseconds < 250 && !CancelRequested)
                    {
                        if (checkpoint()) { yielded = true; return null; }
                        if (SleepUnlessStopped((int)Math.Max(1, Math.Min(25, 250 - wait.ElapsedMilliseconds)))) return null;
                    }
                }
            }
            return null;
        }

        // The health check of the current (or last) run, as the caller gave
        // it. Read-only; lets a test ask the app's own rule directly.
        public Func<bool> Health { get; private set; }

        // healthy: is the target still there (emulator alive / game in front)?
        // recovered: called once when it comes back. healthIntervalMs: how
        // often to ask; 0 = before every step (cheap checks only).
        public void Start(Macro macro, Settings settings, IMacroInput input,
                          Func<bool> healthy, Action recovered, string pausedMessage, int healthIntervalMs)
        {
            if (IsRunning) return;
            Health = healthy;
            _stop = false;
            _stopEvent.Reset();
            _runClock = null;
            Interlocked.Exchange(ref _deadlineMs, -1);
            _activeInput = input;
            CyclesDone = 0;
            AvgActionMs = 0;
            ClearRunCaches();

            var steps = new List<Step>();
            foreach (var s in macro.Steps) steps.Add(s.Clone());
            steps = RunSteps(steps);

            var adbInput = input as AdbInput;
            int boundW, boundH;
            if (adbInput != null && TryParseResolution(macro.Resolution, out boundW, out boundH))
                adbInput.SetBounds(boundW, boundH);

            if (macro.IsAutoClick)
            {
                int interval = macro.IntervalMs;
                bool right = macro.RightButton;
                _thread = new Thread(delegate() { AutoLoop(interval, right, settings, input, healthy, recovered, pausedMessage); });
            }
            else
                _thread = new Thread(delegate() { Loop(steps, settings, input, healthy, recovered, pausedMessage, healthIntervalMs); });
            _thread.IsBackground = true;
            _thread.Name = "MacroTouch.Player";
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
            _stopEvent.Set();
            var input = _activeInput;
            if (input != null)
                try { input.Cancel(); } catch { }
        }

        public bool StopAndWait(int timeoutMs)
        {
            Stop();
            var thread = _thread;
            if (thread == null || !thread.IsAlive) return true;
            if (Thread.CurrentThread == thread) return false;
            return thread.Join(Math.Max(0, timeoutMs));
        }

        // Used by the window-relative desktop route: transform a private macro
        // clone before passing it to Start. Paths and drag curves must move with
        // their endpoints or playback would bend back to the old window.
        public static void TransformCoordinates(List<Step> steps, Func<int, int, Point> map)
        {
            if (steps == null || map == null) return;
            foreach (var step in steps)
            {
                if (step == null || step.IsKey) continue;   // a key has no point
                var a = map(step.X, step.Y);
                var b = map(step.X2, step.Y2);
                step.X = a.X; step.Y = a.Y;
                step.X2 = b.X; step.Y2 = b.Y;
                TransformPoints(step.Path, map);
                TransformPoints(step.Drag, map);
            }
        }

        private static void TransformPoints(List<int> points, Func<int, int, Point> map)
        {
            if (points == null) return;
            for (int i = 0; i + 1 < points.Count; i += 3)
            {
                var p = map(points[i], points[i + 1]);
                points[i] = p.X; points[i + 1] = p.Y;
            }
        }

        private static bool TryParseResolution(string text, out int width, out int height)
        {
            width = 0; height = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.ToLowerInvariant().Split('x');
            return parts.Length == 2 && int.TryParse(parts[0], out width) &&
                   int.TryParse(parts[1], out height) && width > 0 && height > 0;
        }

        // The status line and the compact strip show a short headline; the
        // sentence that explains it goes to the info line. Keeping the pair in
        // one place means the two can never drift apart.
        // `step` is 1-based; the number is what lets someone find a stray
        // click in Passos. The detail must fit the two-line info text.
        public static string DescribeDesktopFailure(bool targetBlocked, int step, out string detail)
        {
            string where = step > 0 ? "Passo " + step + ": o" : "O";
            if (targetBlocked)
            {
                detail = where + " ponto saiu da janela, foi coberto por outra janela ou o mouse foi mexido durante a ação.";
                return "Parado: alvo mudou";
            }
            detail = where + " Windows recusou o comando do mouse. Feche o que estiver bloqueando a entrada e rode de novo.";
            return "Erro no mouse";
        }

        // Set beside a short `reason` when there is more to say; null otherwise.
        public string LastDetail { get; private set; }

        private void Loop(List<Step> steps, Settings s, IMacroInput input,
                          Func<bool> healthy, Action recovered, string pausedMessage, int healthIntervalMs)
        {
            string reason = "Parado";
            LastDetail = null;
            try
            {
                for (int i = s.CountdownSec; i > 0 && !_stop; i--)
                {
                    Emit(PlayerState.Countdown, "Começa em " + i + "...");
                    if (SleepUnlessStopped(1000)) break;
                }
                if (_stop) { Finish("Parado"); return; }

                Emit(PlayerState.Running, "Rodando");
                BeginRunClock(s);
                BeginHeld(input);
                var clock = _runClock;
                long lastHealth = -healthIntervalMs;
                long actionTotal = 0;
                int actionCount = 0;
                bool fatal = false;

                // Recorded travel is replayed only on the real mouse, only
                // when the recording has it, and only if the user kept it on.
                bool follow = s.FollowPath && input.SupportsPath && AnyPath(steps);
                int jx, jy;
                RollJitter(s, out jx, out jy);
                Func<bool> pathHealth = s.Watchdog ? healthy : null;
                if (pathHealth != null && !EnsureHealthy(pathHealth, recovered, pausedMessage))
                {
                    Finish(CancelReason(s));
                    return;
                }
                if (follow && steps.Count > 0 && steps[0].HasPath)
                {
                    var motion = WalkPath(input, steps[0].Path, s.Speed, jx, jy, -1,
                                          pathHealth, recovered, pausedMessage);
                    // A leg that cannot be drawn is skipped (see the loop).
                    if (motion == MotionResult.Cancelled)
                    {
                        Finish(CancelReason(s));
                        return;
                    }
                }
                lastHealth = clock.ElapsedMilliseconds;

                while (!CancelRequested)
                {
                    if (steps.Count == 0) { reason = "Nada para rodar"; break; }
                    if (s.LoopMode == "count" && CyclesDone >= s.LoopCount)
                    {
                        reason = CyclesDoneText(CyclesDone);
                        break;
                    }
                    for (int idx = 0; idx < steps.Count; idx++)
                    {
                        var st = steps[idx];
                        if (CancelRequested) break;

                        // Watchdog: a target that went away must pause us, not
                        // leave us clicking into the void (or into another window).
                        if (s.Watchdog && healthy != null && clock.ElapsedMilliseconds - lastHealth >= healthIntervalMs)
                        {
                            lastHealth = clock.ElapsedMilliseconds;
                            if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                        }
                        if (CancelRequested) break;

                        var watch = Anchors;
                        if (watch != null && !st.IsKey) watch.Look(st.Source);   // before the click: what is under it now

                        // A step that looks for its button clicks where the
                        // button is now; not found, it does what it was told.
                        string findFailure;
                        bool searchYielded, unreadable;
                        Func<bool> searchCheck = delegate
                        {
                            if (CancelRequested) return true;
                            // As often as the caller allows, like the steps: the
                            // desktop's check is cheap (every call), the
                            // emulator's starts an adb.exe (every 10 s).
                            if (!s.Watchdog || healthy == null || clock.ElapsedMilliseconds - lastHealth < healthIntervalMs) return false;
                            lastHealth = clock.ElapsedMilliseconds;
                            try { return !healthy(); } catch { return true; }
                        };
                        var runStep = ResolveFind(st, st.Source, input, out findFailure, searchCheck, out searchYielded, out unreadable);
                        if (CancelRequested) break;
                        if (searchYielded)
                        {
                            // A lost target is not a failed match. Release any
                            // held keys and restart the unexecuted search with
                            // a new picture/budget, even after a brief loss.
                            ReleaseHeldForPause();
                            if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                            RepressHeldAfterPause();
                            lastHealth = clock.ElapsedMilliseconds;
                            idx--;
                            continue;
                        }
                        if (findFailure != null)
                        {
                            reason = unreadable ? "Parado: busca sem imagem válida" : "Parado: botão não encontrado";
                            LastDetail = findFailure;
                            fatal = true;
                            break;
                        }
                        int dispatchMs = 0;
                        if (runStep != null)
                        {
                        bool actionHealthLost = false;
                        Func<bool> actionCancelled = IsCancelled;
                        // Desktop focus checks are cheap (MainForm passes a
                        // zero interval). Poll them while a button is down so
                        // an Alt-Tab cannot carry a hold/drag into another app.
                        if (s.Watchdog && healthy != null && healthIntervalMs == 0)
                        {
                            actionCancelled = delegate
                            {
                                if (CancelRequested) return true;
                                bool fine;
                                try { fine = healthy(); }
                                catch { fine = false; }
                                if (!fine) actionHealthLost = true;
                                return !fine;
                            };
                        }
                        long beforeDispatch = clock.ElapsedMilliseconds;
                        bool ok = Execute(runStep, s, input, jx, jy, actionCancelled);
                        dispatchMs = EmulatorOverhead(input, runStep, clock.ElapsedMilliseconds - beforeDispatch);
                        if (CancelRequested) break;
                        if (actionHealthLost)
                        {
                            // Execute has already released the button. Wait
                            // off-target, then replay this interrupted step in
                            // full rather than continuing a partial gesture.
                            if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                            lastHealth = clock.ElapsedMilliseconds;
                            idx--;
                            continue;
                        }
                        if (ok)
                        {
                            if (!st.IsKey)
                            {
                                actionTotal += input.LastActionMs;
                                actionCount++;
                                AvgActionMs = (int)(actionTotal / actionCount);
                            }
                        }
                        else if (st.IsKey)
                        {
                            // A key refused because the game just left the
                            // front waits for it, then presses again; any
                            // other refusal stops with its reason.
                            bool fine = true;
                            if (s.Watchdog && healthy != null) { try { fine = healthy(); } catch { fine = false; } }
                            if (!fine)
                            {
                                if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                                lastHealth = clock.ElapsedMilliseconds;
                                idx--;
                                continue;
                            }
                            reason = KeyNotPressedHeadline;
                            LastDetail = "Passo " + (st.Source + 1) + ": " + st.KeyName + " não foi apertada (" + (_keyFailure ?? "sem motivo") + ").";
                            fatal = true;
                            break;
                        }
                        else
                        {
                            var desktop = input as IDesktopMacroInput;
                            if (desktop != null)
                            {
                                string detail;
                                reason = DescribeDesktopFailure(desktop.TargetBlocked, st.Source + 1, out detail);
                                LastDetail = detail;
                                fatal = true;
                                break;
                            }
                            reason = UncertainTouch;
                            LastDetail = TouchFailure(null, st.Source);
                            fatal = true;
                            break;
                        }
                        }

                        // With a key held the pause keeps its recorded time.
                        bool exact = _held.Count > 0;
                        int delay = exact ? st.DelayAfterMs : JitterDelay(ScaleDelay(st.DelayAfterMs, s.Speed), s.JitterPercent, 0);
                        if (!exact && idx + 1 < steps.Count) delay = Math.Max(0, delay - dispatchMs);

                        // The pause is where the mouse travels to the next
                        // step. A recorded approach is replayed inside it; the
                        // way back to the first step of the next cycle, or a
                        // step added by hand, gets a smooth straight glide.
                        // A key has no place for the mouse to go.
                        var next = steps[(idx + 1) % steps.Count];
                        RollJitter(s, out jx, out jy);
                        bool finalCycle = idx + 1 == steps.Count && s.LoopMode == "count" && CyclesDone + 1 >= s.LoopCount;
                        if (follow && !next.IsKey && !finalCycle)
                        {
                            bool wrap = idx == steps.Count - 1;
                            var motion = !wrap && next.HasPath
                                ? WalkPath(input, next.Path, exact ? 1.0 : s.Speed, jx, jy, delay,
                                           pathHealth, recovered, pausedMessage)
                                : GlideJit(input, next.X, next.Y, jx, jy, delay,
                                        pathHealth, recovered, pausedMessage);
                            // Travel between steps is only the look of the
                            // motion: a leg that cannot be drawn is skipped,
                            // and the next step moves to its own point and
                            // checks it in full, as every step does.
                            if (motion == MotionResult.Cancelled) break;
                        }
                        else if (s.Watchdog && healthy != null)
                        {
                            if (SleepHeld(delay, healthy, recovered, pausedMessage, healthIntervalMs, clock, ref lastHealth)) break;
                        }
                        else if (SleepUnlessStopped(delay)) break;
                    }
                    if (CancelRequested || fatal) break;

                    // Nothing stays pressed from one cycle into the next.
                    ReleaseAllHeld();
                    CyclesDone++;
                    // Read once: the window clears it when the slot stops, and
                    // between a check and a second read it went null.
                    var anchors = Anchors;
                    if (anchors != null) anchors.EndCycle();
                    if (Progress != null) Progress(CyclesDone, clock.Elapsed);
                }
                if (!_stop && DeadlineReached) reason = TimeReason(s);
            }
            catch (KeyPlaybackException ex)
            {
                reason = ex.Headline;
                LastDetail = ex.Message;
            }
            catch (Exception ex)
            {
                reason = "Erro inesperado";
                LastDetail = ex.Message;
            }
            Finish(reason);
        }

        // The auto-clicker: a click wherever the pointer is, every `interval`
        // ms, for as long as the repeat rule allows. CyclesDone counts clicks.
        // The watchdog is asked before every click, so leaving the game's
        // window pauses it at once instead of clicking into whatever came up.
        private void AutoLoop(int interval, bool right, Settings s, IMacroInput input,
                              Func<bool> healthy, Action recovered, string pausedMessage)
        {
            string reason = "Parado";
            LastDetail = null;
            try
            {
                for (int i = s.CountdownSec; i > 0 && !_stop; i--)
                {
                    Emit(PlayerState.Countdown, "Começa em " + i + "...");
                    if (SleepUnlessStopped(1000)) break;
                }
                if (_stop) { Finish("Parado"); return; }

                Emit(PlayerState.Running, "Rodando");
                BeginRunClock(s);
                var clock = _runClock;
                long lastReport = 0;
                BeginHeld(input);
                interval = Math.Max(10, interval);

                while (!CancelRequested)
                {
                    if (s.Watchdog && healthy != null && !EnsureHealthy(healthy, recovered, pausedMessage)) break;
                    if (CancelRequested) break;

                    long clickStarted = clock.ElapsedMilliseconds;
                    bool clickHealthLost = false;
                    Func<bool> clickCancelled = IsCancelled;
                    if (s.Watchdog && healthy != null)
                    {
                        clickCancelled = delegate
                        {
                            if (CancelRequested) return true;
                            bool fine;
                            try { fine = healthy(); }
                            catch { fine = false; }
                            if (!fine) clickHealthLost = true;
                            return !fine;
                        };
                    }
                    if (!input.ClickHere(right, clickCancelled))
                    {
                        if (clickHealthLost && !CancelRequested)
                        {
                            if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                            continue; // no click counted; retry only on the right window
                        }
                        if (CancelRequested) break;
                        var desktop = input as IDesktopMacroInput;
                        if (desktop != null && desktop.TargetBlocked)
                        {
                            // The pointer was over another window at that
                            // instant (the user is aiming, or passed over a
                            // notification). Nothing was clicked; skip this
                            // one and keep the rhythm instead of ending a run
                            // the user is actively steering.
                            if (SleepUnlessStopped(Math.Max(10, interval))) break;
                            continue;
                        }
                        reason = "Erro ao enviar clique";
                        break;
                    }
                    CyclesDone++;
                    // A report per click would flood the window at 20 a second.
                    if (clock.ElapsedMilliseconds - lastReport >= 500)
                    {
                        lastReport = clock.ElapsedMilliseconds;
                        if (Progress != null) Progress(CyclesDone, clock.Elapsed);
                    }

                    // Interval is down-to-down cadence, not an extra pause
                    // after the 20 ms click itself.
                    int delay = JitterDelay(interval, s.JitterPercent, 5);
                    long actionMs = clock.ElapsedMilliseconds - clickStarted;
                    delay = (int)Math.Max(0, delay - Math.Min(int.MaxValue, actionMs));
                    if (SleepUnlessStopped(delay)) break;
                }
                if (!_stop && DeadlineReached) reason = TimeReason(s);
            }
            catch (KeyPlaybackException ex)
            {
                reason = ex.Headline;
                LastDetail = ex.Message;
            }
            catch (Exception ex)
            {
                reason = "Erro inesperado";
                LastDetail = ex.Message;
            }
            Finish(reason);
        }

        // A step's point plus its jitter, kept inside the area the step itself
        // is valid in. Only the real-mouse inputs have such an area; ADB
        // clamps to the Android screen on its own.
        private static Point Jit(IMacroInput input, int x, int y, int jx, int jy)
        {
            var p = new Point(x + jx, y + jy);
            if (jx == 0 && jy == 0) return p;
            var desktop = input as IDesktopMacroInput;
            return desktop == null ? p : desktop.KeepJitterInside(new Point(x, y), p);
        }

        private static bool MoveJit(IMacroInput input, int x, int y, int jx, int jy)
        {
            var p = Jit(input, x, y, jx, jy);
            return input.Move(p.X, p.Y);
        }

        private MotionResult GlideJit(IMacroInput input, int x, int y, int jx, int jy, int budgetMs,
                                      Func<bool> healthy, Action recovered, string pausedMessage)
        {
            var p = Jit(input, x, y, jx, jy);
            return Glide(input, p.X, p.Y, budgetMs, healthy, recovered, pausedMessage);
        }

        private void RollJitter(Settings s, out int jx, out int jy)
        {
            jx = 0; jy = 0;
            int radius = Math.Max(0, Math.Min(30, s.JitterPx));
            if (radius > 0)
            {
                jx = _rng.Next(-radius, radius + 1);
                jy = _rng.Next(-radius, radius + 1);
            }
        }

        private const string UncertainTouch = "Parado: toque não confirmado no emulador";
        private static string TouchFailure(string name, int source)
        {
            return (string.IsNullOrEmpty(name) ? "" : name + " · ") + "Passo " + (source + 1) +
                ". O comando pode ter chegado. Confira o jogo antes de reiniciar. Não repeti o toque.";
        }

        // The emulator's transport time is already part of the elapsed
        // interval. Only consume the excess over the modeled action, never
        // the explicit final wait or a later step's budget.
        private static int EmulatorOverhead(IMacroInput input, Step step, long elapsed)
        {
            return input is AdbInput ? ClampWait(elapsed - step.ActionMs()) : 0;
        }

        private static int ScaleDelay(int delayMs, double speed)
        {
            if (delayMs <= 0) return 0;
            double value = delayMs / Math.Max(0.1, speed);
            if (value >= int.MaxValue) return int.MaxValue;
            return (int)Math.Round(value);
        }

        private int JitterDelay(int delay, int percent, int minimum)
        {
            if (delay <= 0) return minimum;
            percent = Math.Max(0, Math.Min(50, percent));
            if (percent == 0) return Math.Max(minimum, delay);
            double span = delay * (percent / 100.0);
            long varied = (long)Math.Round(delay + (_rng.NextDouble() * 2.0 - 1.0) * span);
            if (varied < minimum) return minimum;
            if (varied > int.MaxValue) return int.MaxValue;
            return (int)varied;
        }

        private static bool AnyPath(List<Step> steps)
        {
            foreach (var st in steps) if (st.HasPath || st.HasDrag) return true;
            return false;
        }

        // Replays a recorded stretch of travel, its timing divided by the
        // speed, and squeezed further if the pause it has to fit in is
        // shorter (jitter can shrink the pause). The click's jitter is folded
        // into the last third so the cursor still arrives where it clicks.
        private enum MotionResult { Done, Cancelled, Failed }

        private bool WaitTravelUntil(Stopwatch clock, long due, ref long pausedMs,
                                     Func<bool> healthy, Action recovered, string message)
        {
            while (!CancelRequested)
            {
                bool fine = true;
                if (healthy != null) { try { fine = healthy(); } catch { fine = false; } }
                if (!fine)
                {
                    long at = clock.ElapsedMilliseconds;
                    ReleaseHeldForPause();
                    if (!EnsureHealthy(healthy, recovered, message)) return false;
                    RepressHeldAfterPause();
                    pausedMs += clock.ElapsedMilliseconds - at;
                }
                long left = due - (clock.ElapsedMilliseconds - pausedMs);
                if (left <= 0) return true;
                if (SleepUnlessStopped((int)Math.Min(25, left))) return false;
            }
            return false;
        }

        private MotionResult WalkPath(IMacroInput input, List<int> path, double speed, int jx, int jy, int budgetMs,
                                      Func<bool> healthy, Action recovered, string pausedMessage)
        {
            int n = path.Count / 3;
            if (n == 0) return CancelRequested ? MotionResult.Cancelled : MotionResult.Done;
            int total = Math.Max(1, path[(n - 1) * 3 + 2]);
            double scale = 1.0 / Math.Max(0.1, speed);
            if (budgetMs >= 0 && total * scale > budgetMs) scale = budgetMs / (double)total;
            int tailFrom = (int)(total * 0.7);
            var sw = Stopwatch.StartNew();
            long pausedMs = 0;
            for (int i = 0; i < n; i++)
            {
                if (CancelRequested) return MotionResult.Cancelled;
                int t = path[i * 3 + 2];
                long due = (long)Math.Round(t * scale);
                if (!WaitTravelUntil(sw, due, ref pausedMs, healthy, recovered, pausedMessage)) return MotionResult.Cancelled;
                double f = t <= tailFrom || total == tailFrom ? 0.0 : (t - tailFrom) / (double)(total - tailFrom);
                if (!MoveJit(input, path[i * 3], path[i * 3 + 1], (int)Math.Round(jx * f), (int)Math.Round(jy * f)))
                    return budgetMs < 0 || WaitTravelUntil(sw, budgetMs, ref pausedMs, healthy, recovered, pausedMessage)
                        ? MotionResult.Failed : MotionResult.Cancelled;
            }
            if (budgetMs >= 0)
            {
                if (!WaitTravelUntil(sw, budgetMs, ref pausedMs, healthy, recovered, pausedMessage)) return MotionResult.Cancelled;
            }
            return CancelRequested ? MotionResult.Cancelled : MotionResult.Done;
        }

        // A straight, eased move from wherever the cursor is, used where no
        // travel was recorded. Takes at most the pause available.
        private MotionResult Glide(IMacroInput input, int tx, int ty, int budgetMs,
                                   Func<bool> healthy, Action recovered, string pausedMessage)
        {
            var from = Cursor.Position;
            var mappedInput = input as ILogicalCoordinateInput;
            if (mappedInput != null)
            {
                // A pointer outside the window (on the taskbar, on this app's
                // strip) has no window coordinates. That is not a failure: the
                // glide simply starts at its target, and the step that follows
                // moves there and checks its own point as always.
                Point logical;
                from = mappedInput.TryScreenToLogical(from, out logical) ? logical : new Point(tx, ty);
            }
            double dx = (long)tx - from.X, dy = (long)ty - from.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int dur = (int)Math.Min(Math.Max(0, budgetMs), Math.Max(120, dist * 0.6));
            var sw = Stopwatch.StartNew();
            long pausedMs = 0;
            if (dist >= 2)
            {
                int frames = Math.Max(4, dur / 8);
                for (int i = 1; i <= frames; i++)
                {
                    if (CancelRequested) return MotionResult.Cancelled;
                    double u = i / (double)frames;
                    double e = u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2;   // ease in-out
                    long due = (long)Math.Round(dur * u);
                    if (!WaitTravelUntil(sw, due, ref pausedMs, healthy, recovered, pausedMessage)) return MotionResult.Cancelled;
                    if (!input.Move(from.X + (int)Math.Round(dx * e), from.Y + (int)Math.Round(dy * e)))
                        return WaitTravelUntil(sw, budgetMs, ref pausedMs, healthy, recovered, pausedMessage)
                            ? MotionResult.Failed : MotionResult.Cancelled;
                }
            }
            if (!WaitTravelUntil(sw, budgetMs, ref pausedMs, healthy, recovered, pausedMessage)) return MotionResult.Cancelled;
            return CancelRequested ? MotionResult.Cancelled : MotionResult.Done;
        }

        private bool Execute(Step st, Settings s, IMacroInput input, int jx, int jy,
                             Func<bool> actionCancelled)
        {
            return Execute(st, s, input, jx, jy, actionCancelled, s.Speed);
        }

        private bool Execute(Step st, Settings s, IMacroInput input, int jx, int jy,
                             Func<bool> actionCancelled, double speed)
        {
            if (st.IsKey) return ExecuteKey(st, input, actionCancelled);
            bool right = st.IsRight;
            RaiseButton(right, true);
            try { return ExecuteMouse(st, s, input, jx, jy, actionCancelled, _held.Count > 0 ? 1.0 : speed); }
            finally { RaiseButton(right, false); }
        }

        private bool ExecuteMouse(Step st, Settings s, IMacroInput input, int jx, int jy,
                                  Func<bool> actionCancelled, double speed)
        {
            // The right button: only the real mouse has one. The emulator's
            // macros never carry it (Macro.Sanitized).
            var buttons = st.IsRight ? input as IButtonInput : null;
            if (buttons != null)
            {
                switch (st.KindValue)
                {
                    case StepKind.Swipe:
                        {
                            var a = Jit(input, st.X, st.Y, jx, jy);
                            var b = Jit(input, st.X2, st.Y2, jx, jy);
                            return buttons.Swipe(a.X, a.Y, b.X, b.Y, Math.Max(50, st.DurationMs), true, actionCancelled);
                        }
                    case StepKind.Hold:
                        { var h = Jit(input, st.X, st.Y, jx, jy); return buttons.Hold(h.X, h.Y, Math.Max(50, st.DurationMs), true, actionCancelled); }
                    default:
                        { var t = Jit(input, st.X, st.Y, jx, jy); return buttons.Tap(t.X, t.Y, true, actionCancelled); }
                }
            }
            switch (st.KindValue)
            {
                case StepKind.Swipe:
                    if (s.FollowPath && input.SupportsPath && st.HasDrag)
                    {
                        // The drag follows the curve the hand drew, its pace
                        // divided by the speed like everything else.
                        if (ActionInterrupted(actionCancelled) || !MoveJit(input, st.X, st.Y, jx, jy)) return false;
                        if (SleepDuringAction(20, actionCancelled, input) || !input.Press()) return false;
                        bool pressed = true, ok = false;
                        // Drag timestamps are measured from button-down. Do not
                        // charge the approach/settling delay to the gesture;
                        // that was especially visible at slow playback speeds.
                        var sw = Stopwatch.StartNew();
                        var drag = st.Drag;
                        int n = drag.Count / 3;
                        double scale = 1.0 / Math.Max(0.1, speed);
                        try
                        {
                            for (int i = 0; i < n; i++)
                            {
                                if (ActionInterrupted(actionCancelled)) return false;
                                long due = (long)Math.Round(drag[i * 3 + 2] * scale);
                                long wait = due - sw.ElapsedMilliseconds;
                                if (wait > 0 && SleepDuringAction(ClampWait(wait), actionCancelled, input)) return false;
                                if (!MoveJit(input, drag[i * 3], drag[i * 3 + 1], jx, jy)) return false;
                            }
                            // Never jump to the recorded endpoint after a stop;
                            // release exactly where cancellation caught us.
                            if (ActionInterrupted(actionCancelled) || !MoveJit(input, st.X2, st.Y2, jx, jy)) return false;
                            ok = true;
                        }
                        finally
                        {
                            if (pressed && !input.Release()) ok = false;
                        }
                        return ok && !ActionInterrupted(actionCancelled);
                    }
                    {
                        var a = Jit(input, st.X, st.Y, jx, jy);
                        var b = Jit(input, st.X2, st.Y2, jx, jy);
                        return input.Swipe(a.X, a.Y, b.X, b.Y, Math.Max(50, st.DurationMs), actionCancelled);
                    }
                case StepKind.Hold:
                    { var h = Jit(input, st.X, st.Y, jx, jy); return input.Hold(h.X, h.Y, Math.Max(50, st.DurationMs), actionCancelled); }
                default:
                    { var t = Jit(input, st.X, st.Y, jx, jy); return input.Tap(t.X, t.Y, actionCancelled); }
            }
        }

        private bool ActionInterrupted(Func<bool> interrupted)
        {
            return CancelRequested || (interrupted != null && interrupted());
        }

        private bool SleepDuringAction(int ms, Func<bool> interrupted)
        {
            return SleepDuringAction(ms, interrupted, null);
        }

        private bool SleepDuringAction(int ms, Func<bool> interrupted, IMacroInput input)
        {
            if (ms <= 0) return ActionInterrupted(interrupted) || PointerInterrupted(input);
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < ms)
            {
                if (ActionInterrupted(interrupted) || PointerInterrupted(input)) return true;
                int chunk = (int)Math.Min(10, ms - wait.ElapsedMilliseconds);
                if (_stopEvent.WaitOne(Math.Max(1, chunk))) return true;
            }
            return ActionInterrupted(interrupted) || PointerInterrupted(input);
        }

        private static bool PointerInterrupted(IMacroInput input)
        {
            var desktop = input as IDesktopMacroInput;
            return desktop != null && !desktop.PointerSafe;
        }

        private sealed class TestStepCancellation : IDisposable
        {
            private readonly IMacroInput _input;
            private int _cancelled;
            private int _finished;

            public TestStepCancellation(IMacroInput input) { _input = input; }
            public bool IsCancelled() { return Interlocked.CompareExchange(ref _cancelled, 0, 0) != 0; }
            public void Complete() { Interlocked.Exchange(ref _finished, 1); }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _cancelled, 1) != 0) return;
                if (Interlocked.CompareExchange(ref _finished, 0, 0) == 0 && _input != null)
                    try { _input.Cancel(); } catch { }
            }
        }

        // Fires one step now, off the UI thread, for the editor's "test"
        // button. The returned handle must be disposed when the dialog closes
        // (and may be disposed by an emergency stop) to interrupt a long hold
        // or swipe and release any pressed button.
        public static IDisposable TestStep(Step st, IMacroInput input, Action<bool> done)
        {
            // The editor keeps one input for all its tests, and this test
            // cancels its input as it ends: on the emulator that is for good,
            // and only the first test could press a key. Each test runs on a
            // copy of its own; the Adb behind it is the same.
            var emulator = input as AdbInput;
            if (emulator != null) input = emulator.ForOneTest();
            var cancellation = new TestStepCancellation(input);
            var t = new Thread(delegate()
            {
                bool ok = false;
                try
                {
                    var buttons = st.IsRight ? input as IButtonInput : null;
                    if (st.IsKey)
                    {
                        // A key tested: a tap, or held for its time (a
                        // "Segura" is tested by the editor as a "Segurar").
                        var keys = input as IKeyInput;
                        if (keys != null && keys.KeyDown(st))
                        {
                            int hold = st.KindValue == StepKind.Hold ? Math.Max(50, st.DurationMs) : Step.KeyTapMs;
                            var clock = Stopwatch.StartNew();
                            while (clock.ElapsedMilliseconds < hold && !cancellation.IsCancelled()) Thread.Sleep(5);
                            ok = keys.KeyUp(st) && !cancellation.IsCancelled();
                        }
                    }
                    else if (buttons != null)
                    {
                        switch (st.KindValue)
                        {
                            case StepKind.Swipe: ok = buttons.Swipe(st.X, st.Y, st.X2, st.Y2, Math.Max(50, st.DurationMs), true, cancellation.IsCancelled); break;
                            case StepKind.Hold: ok = buttons.Hold(st.X, st.Y, Math.Max(50, st.DurationMs), true, cancellation.IsCancelled); break;
                            default: ok = buttons.Tap(st.X, st.Y, true, cancellation.IsCancelled); break;
                        }
                    }
                    else switch (st.KindValue)
                    {
                        case StepKind.Swipe: ok = input.Swipe(st.X, st.Y, st.X2, st.Y2, Math.Max(50, st.DurationMs), cancellation.IsCancelled); break;
                        case StepKind.Hold: ok = input.Hold(st.X, st.Y, Math.Max(50, st.DurationMs), cancellation.IsCancelled); break;
                        default: ok = input.Tap(st.X, st.Y, cancellation.IsCancelled); break;
                    }
                }
                catch { ok = false; }
                finally
                {
                    // Input actions already release in finally, but SendInput
                    // itself can refuse that mouse-up. One unconditional retry
                    // here is the final safety net before Dispose starts treating
                    // this test as completed.
                    try { input.Cancel(); } catch { }
                    var keyCleanup = input as IKeyCleanupInput;
                    if (keyCleanup != null)
                    {
                        try { if (!keyCleanup.ReleasePendingKeys()) ok = false; }
                        catch { ok = false; }
                    }
                    cancellation.Complete();
                }
                if (done != null) done(ok);
            });
            t.IsBackground = true;
            t.Start();
            return cancellation;
        }

        private void BeginRunClock(Settings s)
        {
            _runClock = Stopwatch.StartNew();
            long deadline = s.LoopMode == "time" ? Math.Max(0L, (long)s.MaxMinutes * 60000L) : -1L;
            Interlocked.Exchange(ref _deadlineMs, deadline);
        }

        private bool DeadlineReached
        {
            get
            {
                var clock = _runClock;
                long deadline = Interlocked.Read(ref _deadlineMs);
                return deadline >= 0 && clock != null && clock.ElapsedMilliseconds >= deadline;
            }
        }

        private bool CancelRequested { get { return _stop || DeadlineReached; } }
        private bool IsCancelled() { return CancelRequested; }

        private static int ClampWait(long ms)
        {
            if (ms <= 0) return 0;
            return ms >= int.MaxValue ? int.MaxValue : (int)ms;
        }

        private string TimeReason(Settings s) { return "Concluído: " + s.MaxMinutes + " min"; }
        // 3.5.15 (D3): "Concluído: 1 ciclo" (it said "1 ciclo(s)").
        internal static string CyclesDoneText(int n) { return "Concluído: " + (n == 1 ? "1 ciclo" : n + " ciclos"); }

        private string CancelReason(Settings s) { return !_stop && DeadlineReached ? TimeReason(s) : "Parado"; }

        private bool EnsureHealthy(Func<bool> healthy, Action recovered, string message, bool resumeKeys = true)
        {
            if (healthy == null || healthy()) return !CancelRequested;
            // A key held while the game is away would press into whatever
            // took its place; it is let go, and pressed again on the way back.
            ReleaseHeldForPause();
            if (WaitUntil(healthy, message)) return false;
            if (recovered != null) recovered();
            if (resumeKeys) RepressHeldAfterPause();
            Emit(PlayerState.Running, "Rodando");
            return !CancelRequested;
        }

        // Optional: the exact reason of the current pause, which the caller's
        // health check writes. When it changes during the pause, Paused is
        // announced again, so the headline follows the cause instead of
        // keeping the first one ("BlueStacks fechado" while it is starting).
        public Func<string> PauseDetail;

        // True when stop/deadline was requested during the wait.
        private bool WaitUntil(Func<bool> healthy, string message)
        {
            Emit(PlayerState.Paused, message);
            var detail = PauseDetail;
            string shown = detail != null ? detail() : null;
            while (!CancelRequested)
            {
                if (SleepUnlessStopped(700)) return true;
                if (healthy()) return false;
                if (detail == null) continue;
                string now = detail();
                if (now != shown)
                {
                    shown = now;
                    Emit(PlayerState.Paused, message);
                }
            }
            return true;
        }

        // True when stop or the run deadline was reached during the wait.
        private bool SleepUnlessStopped(int ms)
        {
            if (ms <= 0) return CancelRequested;
            var waitClock = Stopwatch.StartNew();
            while (waitClock.ElapsedMilliseconds < ms)
            {
                if (CancelRequested) return true;
                long left = ms - waitClock.ElapsedMilliseconds;
                int chunk = (int)Math.Min(100, left);

                var run = _runClock;
                long deadline = Interlocked.Read(ref _deadlineMs);
                if (deadline >= 0 && run != null)
                {
                    long runLeft = deadline - run.ElapsedMilliseconds;
                    if (runLeft <= 0) return true;
                    chunk = (int)Math.Min(chunk, Math.Max(1L, runLeft));
                }
                if (_stopEvent.WaitOne(Math.Max(1, chunk))) return true;
            }
            return CancelRequested;
        }

        private void Emit(PlayerState state, string message)
        {
            if (StateChanged != null) StateChanged(state, message);
        }

        private void Finish(string reason)
        {
            var current = Thread.CurrentThread;
            // A cancelled Android operation must not spend a fresh 3 s for
            // each key. One final, total-budget cleanup pass follows below.
            foreach (var keys in _keyInputs)
            {
                var adb = keys as AdbInput;
                if (adb != null) adb.Cancel();
            }
            // Bounded release attempts on every input this run used. A
            // backend refusal remains pending and is reported explicitly.
            bool androidHeld = _heldInput is AdbInput;
            try { if (!androidHeld) ReleaseAllHeld(); }
            catch (Exception ex) { reason = ReleaseFailedHeadline; LastDetail = ex.Message; }
            bool pending = false;
            var adbCleanup = new Dictionary<Adb, bool>();
            foreach (var keys in _keyInputs)
            {
                var cleanup = keys as IKeyCleanupInput;
                try
                {
                    if (cleanup != null)
                    {
                        bool released;
                        var adb = keys as AdbInput;
                        if (adb == null || !adbCleanup.TryGetValue(adb.KeyOwner, out released))
                        {
                            released = cleanup.ReleasePendingKeys() && !cleanup.HasPendingKeys;
                            if (adb != null) adbCleanup[adb.KeyOwner] = released;
                        }
                        if (!released) pending = true;
                        else if (androidHeld && object.ReferenceEquals(keys, _heldInput))
                        {
                            if (!_heldReleased) foreach (var key in _held) RaiseKey(key, false, false);
                            _held.Clear(); _heldReleased = false;
                        }
                    }
                    else keys.ReleaseKeys();
                }
                catch { pending = true; }
            }
            if (pending)
            {
                reason = ReleasePendingHeadline;
                LastDetail = (LastDetail == null ? "" : LastDetail + " ") +
                    "A limpeza automática terminou sem confirmar todas as solturas. Confira as teclas no jogo antes de continuar; não haverá tentativas indefinidas.";
            }
            else if (_releaseRefused != null)
            {
                // The refusal stopped the run and the cleanup above released
                // the key after all: both are said, the stop and its outcome.
                LastDetail = (LastDetail == null ? "" : LastDetail + " ") +
                    "Na nova tentativa, " + _releaseRefused + " foi solta.";
            }
            // Said once: a next run stopped before its first step (in the
            // countdown) must not repeat it.
            _releaseRefused = null;
            var input = _activeInput;
            _activeInput = null;
            // Last-resort cleanup for exceptional exits: no run is allowed
            // to leave a real mouse button held down.
            if (input != null)
                try { input.Cancel(); } catch { }

            // Publish completion only after this run no longer owns Player.
            // A Finished subscriber is then free to start again immediately;
            // the old worker cannot reject that start or later clear the new
            // run's thread/clock and leave a phantom Running slot.
            _runClock = null;
            Interlocked.Exchange(ref _deadlineMs, -1);
            Interlocked.CompareExchange(ref _thread, null, current);
            Emit(PlayerState.Stopped, reason);
            if (Finished != null) Finished(reason);
        }
    }
}
