using System;
using System.Diagnostics;
using System.Drawing;

namespace MacroTouch
{
    // Describes how the drawable part of a desktop window changed. A resize is
    // only compatible when the aspect ratio is preserved; moving a window is
    // always represented separately from resizing it.
    public enum WindowGeometryChange
    {
        Invalid,
        Unchanged,
        Translation,
        ProportionalResize,
        IncompatibleResize
    }

    // An immutable sample. Timestamp is from Stopwatch, so elapsed-time checks
    // remain correct if the wall clock changes while a macro is running.
    public sealed class WindowGeometrySnapshot
    {
        public IntPtr Window { get; private set; }
        public Rectangle ClientBounds { get; private set; }
        public long Timestamp { get; private set; }

        public bool IsValid
        {
            get
            {
                return Window != IntPtr.Zero &&
                       ClientBounds.Width > 0 && ClientBounds.Height > 0 &&
                       Timestamp >= 0;
            }
        }

        public WindowGeometrySnapshot(IntPtr window, Rectangle clientBounds, long timestamp)
        {
            Window = window;
            ClientBounds = clientBounds;
            Timestamp = timestamp;
        }
    }

    // Result returned by WindowGeometryTracker after each sample. Stable means
    // the same handle and client rectangle were observed often and long enough
    // for callers to resume after a window move; it says nothing about focus.
    public sealed class WindowGeometryObservation
    {
        public WindowGeometrySnapshot Snapshot { get; private set; }
        public WindowGeometryChange Change { get; private set; }
        public int MatchingSamples { get; private set; }
        public TimeSpan StableFor { get; private set; }
        public bool IsStable { get; private set; }

        internal WindowGeometryObservation(WindowGeometrySnapshot snapshot,
            WindowGeometryChange change, int matchingSamples, TimeSpan stableFor, bool isStable)
        {
            Snapshot = snapshot;
            Change = change;
            MatchingSamples = matchingSamples;
            StableFor = stableFor;
            IsStable = isStable;
        }
    }

    // Stateful debounce for live geometry. It deliberately requires both a
    // sample count and a duration so two readings made in one callback cannot
    // make an actively dragged window look stable.
    public sealed class WindowGeometryTracker
    {
        private readonly int _requiredMatchingSamples;
        private readonly long _minimumStableTicks;
        private WindowGeometrySnapshot _latest;
        private long _stableSince;
        private int _matchingSamples;

        public WindowGeometryTracker(int requiredMatchingSamples, TimeSpan minimumStableTime)
        {
            if (requiredMatchingSamples < 1)
                throw new ArgumentOutOfRangeException("requiredMatchingSamples");
            if (minimumStableTime < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException("minimumStableTime");

            _requiredMatchingSamples = requiredMatchingSamples;
            _minimumStableTicks = WindowGeometry.ToStopwatchTicks(minimumStableTime);
        }

        public void Reset()
        {
            _latest = null;
            _stableSince = 0;
            _matchingSamples = 0;
        }

        public WindowGeometryObservation Observe(WindowGeometrySnapshot snapshot)
        {
            if (snapshot == null || !snapshot.IsValid)
            {
                Reset();
                return new WindowGeometryObservation(snapshot, WindowGeometryChange.Invalid,
                    0, TimeSpan.Zero, false);
            }

            WindowGeometryChange change = _latest == null
                ? WindowGeometryChange.Invalid
                : WindowGeometry.Classify(_latest, snapshot);

            bool matches = _latest != null && change == WindowGeometryChange.Unchanged;
            if (!matches)
            {
                _stableSince = snapshot.Timestamp;
                _matchingSamples = 1;
            }
            else
            {
                _matchingSamples++;
            }

            long elapsedTicks = snapshot.Timestamp >= _stableSince
                ? snapshot.Timestamp - _stableSince
                : 0;
            bool stable = _matchingSamples >= _requiredMatchingSamples &&
                          elapsedTicks >= _minimumStableTicks;
            var stableFor = WindowGeometry.FromStopwatchTicks(elapsedTicks);
            _latest = snapshot;

            return new WindowGeometryObservation(snapshot, change, _matchingSamples,
                stableFor, stable);
        }
    }

    public static class WindowGeometry
    {
        // One percent tolerates the one-pixel rounding that Windows can add
        // while a DPI-aware window crosses monitors, without accepting a real
        // aspect-ratio change such as 16:9 to 4:3.
        public const double DefaultAspectTolerance = 0.01;

        // Where to put the whole window so that its CLIENT area takes the
        // recorded shape at the largest size that still fits the work area,
        // centred in it. `chrome` is how much wider and taller the window is
        // than its client area (border and title bar); the client size that
        // results is `windowBounds.Size - chrome`. False when the shape does
        // not fit at a usable size.
        public static bool TryFitRecordedShape(Size recorded, Size chrome, Rectangle workArea,
            out Rectangle windowBounds)
        {
            windowBounds = Rectangle.Empty;
            if (recorded.Width <= 0 || recorded.Height <= 0) return false;
            if (chrome.Width < 0 || chrome.Height < 0) return false;
            int roomWidth = workArea.Width - chrome.Width;
            int roomHeight = workArea.Height - chrome.Height;
            if (roomWidth < MinimumClientSide || roomHeight < MinimumClientSide) return false;

            double scale = Math.Min((double)roomWidth / recorded.Width, (double)roomHeight / recorded.Height);
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0) return false;
            int width = (int)Math.Floor(recorded.Width * scale);
            int height = (int)Math.Floor(recorded.Height * scale);
            if (width < MinimumClientSide || height < MinimumClientSide) return false;

            // Flooring each side independently can tip the ratio past the
            // tolerance on narrow shapes; give the rounding back to the side
            // that lost it, checking rather than assuming.
            if (!HasCompatibleAspectRatio(new Rectangle(Point.Empty, recorded), new Rectangle(0, 0, width, height)))
            {
                int byWidth = (int)Math.Round(width * (double)recorded.Height / recorded.Width);
                int byHeight = (int)Math.Round(height * (double)recorded.Width / recorded.Height);
                if (byWidth >= MinimumClientSide && byWidth <= roomHeight &&
                    HasCompatibleAspectRatio(new Rectangle(Point.Empty, recorded), new Rectangle(0, 0, width, byWidth)))
                    height = byWidth;
                else if (byHeight >= MinimumClientSide && byHeight <= roomWidth &&
                         HasCompatibleAspectRatio(new Rectangle(Point.Empty, recorded), new Rectangle(0, 0, byHeight, height)))
                    width = byHeight;
                else return false;
            }

            int left = workArea.Left + (workArea.Width - chrome.Width - width) / 2;
            int top = workArea.Top + (workArea.Height - chrome.Height - height) / 2;
            windowBounds = new Rectangle(left, top, width + chrome.Width, height + chrome.Height);
            return true;
        }

        // Below this a window is not a game window any more; the same floor
        // TryWindowRectangle uses to reject garbage rectangles.
        public const int MinimumClientSide = 100;

        // Captures the client rectangle in physical virtual-screen pixels.
        // MacroTouch is PerMonitorV2-aware, so ClientToScreen is not subject to
        // the coordinate virtualization applied to DPI-unaware processes.
        public static bool TryCapture(IntPtr window, out WindowGeometrySnapshot snapshot)
        {
            snapshot = null;
            if (window == IntPtr.Zero || !Native.IsWindow(window) || Native.IsIconic(window))
                return false;

            Native.RECT client;
            if (!Native.GetClientRect(window, out client)) return false;

            var topLeft = new Native.POINT { X = client.Left, Y = client.Top };
            var bottomRight = new Native.POINT { X = client.Right, Y = client.Bottom };
            if (!Native.ClientToScreen(window, ref topLeft) ||
                !Native.ClientToScreen(window, ref bottomRight)) return false;
            if (bottomRight.X <= topLeft.X || bottomRight.Y <= topLeft.Y) return false;

            Rectangle bounds;
            try
            {
                bounds = Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            }
            catch (OverflowException)
            {
                return false;
            }
            if (bounds.Width <= 0 || bounds.Height <= 0) return false;

            snapshot = new WindowGeometrySnapshot(window, bounds, Stopwatch.GetTimestamp());
            return true;
        }

        public static WindowGeometryChange Classify(WindowGeometrySnapshot before,
            WindowGeometrySnapshot after)
        {
            return Classify(before, after, DefaultAspectTolerance);
        }

        public static WindowGeometryChange Classify(WindowGeometrySnapshot before,
            WindowGeometrySnapshot after, double aspectTolerance)
        {
            if (before == null || after == null || !before.IsValid || !after.IsValid ||
                before.Window != after.Window) return WindowGeometryChange.Invalid;
            return Classify(before.ClientBounds, after.ClientBounds, aspectTolerance);
        }

        public static WindowGeometryChange Classify(Rectangle before, Rectangle after)
        {
            return Classify(before, after, DefaultAspectTolerance);
        }

        public static WindowGeometryChange Classify(Rectangle before, Rectangle after,
            double aspectTolerance)
        {
            if (!ValidBounds(before) || !ValidBounds(after) ||
                double.IsNaN(aspectTolerance) || double.IsInfinity(aspectTolerance) ||
                aspectTolerance < 0.0 || aspectTolerance >= 1.0)
                return WindowGeometryChange.Invalid;

            if (before == after) return WindowGeometryChange.Unchanged;
            if (before.Size == after.Size) return WindowGeometryChange.Translation;
            return HasCompatibleAspectRatio(before, after, aspectTolerance)
                ? WindowGeometryChange.ProportionalResize
                : WindowGeometryChange.IncompatibleResize;
        }

        public static bool HasCompatibleAspectRatio(Rectangle before, Rectangle after)
        {
            return HasCompatibleAspectRatio(before, after, DefaultAspectTolerance);
        }

        public static bool HasCompatibleAspectRatio(Rectangle before, Rectangle after,
            double tolerance)
        {
            if (!ValidBounds(before) || !ValidBounds(after) ||
                double.IsNaN(tolerance) || double.IsInfinity(tolerance) ||
                tolerance < 0.0 || tolerance >= 1.0) return false;

            // Cross multiplication avoids division by height and makes the
            // comparison symmetrical whichever rectangle is considered first.
            double left = (double)before.Width * after.Height;
            double right = (double)after.Width * before.Height;
            return Math.Abs(left - right) / Math.Max(left, right) <= tolerance;
        }

        public static bool CanMap(WindowGeometryChange change)
        {
            return change == WindowGeometryChange.Unchanged ||
                   change == WindowGeometryChange.Translation ||
                   change == WindowGeometryChange.ProportionalResize;
        }

        // A macro of fixed screen positions keeps the size of the whole
        // desktop (every monitor together) it was recorded on. The same size
        // now: still there. Otherwise the most common change is a monitor or
        // a TV plugged in beside the one it was recorded on, which moves
        // nothing on it: recorded on one monitor (the desktop was just the
        // primary), that primary monitor is unchanged and every point lies on
        // it. Playing and "Editar na tela" refused such a macro, "Tela mudou".
        public static bool RecordedScreenStillThere(Macro macro, Rectangle desktopNow, Rectangle primaryNow)
        {
            if (macro == null || string.IsNullOrEmpty(macro.Resolution)) return true;
            if (macro.Resolution == desktopNow.Width + "x" + desktopNow.Height) return true;
            var parts = macro.Resolution.ToLowerInvariant().Split('x');
            int w, h;
            if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h)) return false;
            if (primaryNow.Left != 0 || primaryNow.Top != 0 || primaryNow.Width != w || primaryNow.Height != h) return false;
            foreach (var s in macro.Steps)
            {
                if (s == null || s.IsKey) continue;
                if (!primaryNow.Contains(s.X, s.Y)) return false;
                if (s.KindValue == StepKind.Swipe && !primaryNow.Contains(s.X2, s.Y2)) return false;
                foreach (var trace in new[] { s.Path, s.Drag })
                    if (trace != null)
                        for (int i = 0; i + 1 < trace.Count; i += 3)
                            if (!primaryNow.Contains(trace[i], trace[i + 1])) return false;
            }
            return true;
        }

        // Maps a recorded physical client point into the current client area.
        // Out-of-range input is rejected, never clamped: a bad step must stop
        // at the safety boundary rather than become a valid-looking edge click.
        public static bool TryMapPoint(Rectangle recordedBounds, Rectangle currentBounds,
            Point recordedPoint, out Point currentPoint)
        {
            currentPoint = Point.Empty;
            if (!CanMap(Classify(recordedBounds, currentBounds)) ||
                !recordedBounds.Contains(recordedPoint)) return false;

            int localX = recordedPoint.X - recordedBounds.Left;
            int localY = recordedPoint.Y - recordedBounds.Top;
            int mappedX;
            int mappedY;
            try
            {
                // Floor maps every valid half-open source pixel to a valid
                // half-open destination pixel and preserves pure translations
                // exactly. It therefore needs no corrective clamp afterward.
                mappedX = checked(currentBounds.Left +
                    (int)((long)localX * currentBounds.Width / recordedBounds.Width));
                mappedY = checked(currentBounds.Top +
                    (int)((long)localY * currentBounds.Height / recordedBounds.Height));
            }
            catch (OverflowException)
            {
                return false;
            }

            currentPoint = new Point(mappedX, mappedY);
            if (!currentBounds.Contains(currentPoint))
            {
                currentPoint = Point.Empty;
                return false;
            }
            return true;
        }

        public static bool TryMapPoint(WindowGeometrySnapshot recorded,
            WindowGeometrySnapshot current, Point recordedPoint, out Point currentPoint)
        {
            currentPoint = Point.Empty;
            var change = Classify(recorded, current);
            return CanMap(change) && TryMapPoint(recorded.ClientBounds,
                current.ClientBounds, recordedPoint, out currentPoint);
        }

        // The editor uses the same checked mapping in reverse before saving a
        // point back into the coordinate space stored in the macro.
        public static bool TryMapPointBack(Rectangle recordedBounds, Rectangle currentBounds,
            Point currentPoint, out Point recordedPoint)
        {
            return TryMapPoint(currentBounds, recordedBounds, currentPoint, out recordedPoint);
        }

        internal static bool ValidBounds(Rectangle bounds)
        {
            return bounds.Width > 0 && bounds.Height > 0;
        }

        internal static long ToStopwatchTicks(TimeSpan value)
        {
            if (value <= TimeSpan.Zero) return 0;
            double ticks = value.TotalSeconds * Stopwatch.Frequency;
            return ticks >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(ticks);
        }

        internal static TimeSpan FromStopwatchTicks(long value)
        {
            if (value <= 0) return TimeSpan.Zero;
            return TimeSpan.FromSeconds(value / (double)Stopwatch.Frequency);
        }
    }
}
