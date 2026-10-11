using System;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        // No native input. A tap is logged before the hook so a simulated
        // partial dispatch can fail afterwards without hiding that attempt.
        private sealed class Guard357Input : IMacroInput
        {
            private readonly List<Point> _taps = new List<Point>();
            public Func<int, int, Func<bool>, bool> OnTap;
            public List<Point> Taps { get { lock (_taps) return new List<Point>(_taps); } }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Tap(int x, int y, Func<bool> cancelled)
            {
                if (cancelled != null && cancelled()) return false;
                lock (_taps) _taps.Add(new Point(x, y));
                return OnTap == null || OnTap(x, y, cancelled);
            }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return Tap(x1, y1, cancelled); }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return Tap(x, y, cancelled); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return Tap(0, 0, cancelled); }
            public void Cancel() { }
        }

        private sealed class Guard357MaximumRandom : Random
        {
            public override int Next(int minValue, int maxValue) { return maxValue - 1; }
            public override double NextDouble() { return 0.5; }
        }
    }
}
