using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // What opens and closes slides instead of jumping: the rail over the
    // content, the drawer beside the core, the list of Trocar. Short, and
    // slowing down at the end. Off when Windows' own animations are off
    // ("Mostrar animações no Windows"), and in the tests, which want each
    // state at once (the tests of the motion itself turn it back on).
    public static class Motion
    {
        // What Windows says, read again when a setting changes: turning the
        // animations off with the app open used to take a restart. A test run
        // sets its own value, which then stays.
        private static bool _windows = WindowsAnimates();
        private static bool? _fixed;
        public static bool Enabled
        {
            get { return _fixed ?? _windows; }
            set { _fixed = value; }
        }

        static Motion()
        {
            try { Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate { Refresh(); }; }
            catch { }
        }

        internal static void Refresh() { _windows = WindowsAnimates(); }

        public const int OpenMs = 170, CloseMs = 140;

        // For the tests: what "Windows says" (null in the app). A test cannot
        // flip the real setting, which is the whole PC's.
        internal static Func<bool> WindowsForTests = null;

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(int action, int param, ref bool value, int ini);

        private static bool WindowsAnimates()
        {
            if (WindowsForTests != null) return WindowsForTests();
            try
            {
                bool on = true;
                // SPI_GETCLIENTAREAANIMATION: Windows 8 and later.
                if (SystemParametersInfo(0x1042, 0, ref on, 0)) return on;
            }
            catch { }
            return true;
        }

        // 0..1 in, 0..1 out: fast at first, easing into the end.
        public static double Ease(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return 1 - Math.Pow(1 - t, 3);
        }

        public static int Lerp(int from, int to, double t) { return from + (int)Math.Round((to - from) * t); }
    }

    // One movement at a time: Start replaces a movement still on its way
    // (from wherever it had got to; the caller reads that position), Stop
    // abandons it where it is, Finish jumps to its end.
    public sealed class Tween : IDisposable
    {
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Stopwatch _clock = new Stopwatch();
        private int _ms;
        private Action<double> _step;
        private Action _done;

        public Tween() { _timer.Tick += delegate { Tick(); }; }

        public bool Running { get { return _step != null; } }

        public void Start(int ms, Action<double> step, Action done)
        {
            Stop();
            if (!Motion.Enabled || ms <= 0)
            {
                step(1);
                if (done != null) done();
                return;
            }
            _ms = ms;
            _step = step;
            _done = done;
            _clock.Restart();
            step(0);
            _timer.Start();
        }

        private void Tick()
        {
            if (_step == null) { _timer.Stop(); return; }
            double t = _clock.Elapsed.TotalMilliseconds / _ms;
            if (t >= 1) { Finish(); return; }
            _step(Motion.Ease(t));
        }

        public void Finish()
        {
            _timer.Stop();
            var step = _step;
            var done = _done;
            _step = null;
            _done = null;
            if (step != null) step(1);
            if (done != null) done();
        }

        public void Stop()
        {
            _timer.Stop();
            _step = null;
            _done = null;
        }

        public void Dispose() { Stop(); _timer.Dispose(); }
    }
}
