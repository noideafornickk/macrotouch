using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch
{
    // A picture of the game taken from one of the app's own windows (the
    // "Testar agora" of a step or a reaction): that window, and every other
    // one of the app, is left out of the screen's pictures for the moment
    // of the grab. Over the game, it would be in the picture it tests.
    // Nothing moves or blinks on the screen. On the window's thread.
    internal static class CleanGrab
    {
        public static bool Grab(IGameView view, out Pixels picture, out Point origin)
        {
            picture = null;
            origin = Point.Empty;
            if (view == null) return false;
            var changed = new List<IntPtr>();
            foreach (Form f in Application.OpenForms)
            {
                if (f.IsDisposed || !f.IsHandleCreated || !f.Visible) continue;
                uint aff;
                if (Native.GetWindowDisplayAffinity(f.Handle, out aff) && aff == Native.WDA_EXCLUDEFROMCAPTURE) continue;
                if (Native.TrySetExcludedFromCapture(f.Handle, true)) changed.Add(f.Handle);
            }
            // The compositor draws a frame without them before the grab.
            if (changed.Count > 0) Native.TryDwmFlush();
            try { return view.Grab(out picture, out origin); }
            finally { foreach (var h in changed) Native.TrySetExcludedFromCapture(h, false); }
        }
    }

    // A PC game's picture: its client area, as it is on the screen now. The
    // app's own bars and outlines over it are left out by Windows itself
    // (Native.TryExcludeFromCapture); what else covers the game is in the
    // picture, exactly as a click there would find it.
    public sealed class DesktopGameView : IGameView
    {
        private readonly Func<IntPtr> _window;

        public DesktopGameView(Func<IntPtr> window)
        {
            if (window == null) throw new ArgumentNullException("window");
            _window = window;
        }

        public bool Grab(out Pixels picture, out Point origin)
        {
            picture = null;
            origin = Point.Empty;
            var hwnd = _window();
            WindowGeometrySnapshot g;
            if (hwnd == IntPtr.Zero || !WindowGeometry.TryCapture(hwnd, out g)) return false;
            var r = g.ClientBounds;
            if (!GrabClient(r, null, out picture)) return false;
            origin = r.Location;
            return true;
        }

        internal static bool GrabClient(Rectangle r, Pixels buffer, out Pixels picture)
        {
            picture = null;
            if (r.Width < ImageFind.MinSide || r.Height < ImageFind.MinSide) return false;
            using (var bmp = Snapshot.OfScreen(r))
            {
                if (bmp == null) return false;
                var p = Pixels.ReadBitmap(bmp, new Rectangle(Point.Empty, r.Size), buffer);
                if (p == null || IsBlack(p)) return false;   // a capture Windows refused
                picture = p;
            }
            return true;
        }

        internal static bool IsBlack(Pixels p)
        {
            // Sampled: a refused capture is black everywhere.
            int step = Math.Max(3, p.Bgr.Length / 3 / 4096) * 3;
            for (int i = 0; i < p.Bgr.Length; i += step)
                if (p.Bgr[i] > 2 || p.Bgr[i + 1] > 2 || p.Bgr[i + 2] > 2) return false;
            return true;
        }
    }

    // The emulator's picture: Android's own screen over ADB, which works with
    // the BlueStacks window covered or minimised. Slow (a few tenths of a
    // second), so flows look less often there.
    public sealed class EmulatorGameView : IGameView
    {
        private readonly Adb _adb;

        public EmulatorGameView(Adb adb) { _adb = adb; }

        // Unlike "wm size", this reports the current rotation. Fall back to
        // an actual picture on Android versions without this display field.
        internal bool TryLogicalSize(out Size size)
        {
            size = Size.Empty;
            int width, height;
            if (_adb == null || !_adb.TryGetRotatedSize(out width, out height)) return false;
            size = new Size(width, height);
            return true;
        }

        public bool Grab(out Pixels picture, out Point origin)
        {
            picture = null;
            origin = Point.Empty;
            if (_adb == null) return false;
            using (var bmp = Snapshot.OfEmulator(_adb))
            {
                if (bmp == null) return false;
                var p = Pixels.FromBitmap(bmp);
                if (p == null || DesktopGameView.IsBlack(p)) return false;
                picture = p;
            }
            return true;
        }
    }
}
