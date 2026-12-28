using System.Drawing;

namespace MacroTouch
{
    // UI thread only. At most one unpublished picture plus one buffer,
    // either spare or in flight. The writer owns every accepted picture.
    internal sealed class MacroFrameSampler
    {
        private const int NearMs = 550;
        private const int ActiveMs = 12000;
        private const int CooldownMs = 8000;
        private readonly MacroFrameRecording _gallery;
        private Pixels _previous, _spare;
        // The UI can receive several presses between dispatch and completion
        // of one grab. Keep their instants, never the keys or mouse positions.
        private readonly long[] _pending = new long[32];
        private int _count;
        private bool _overflow;
        private long _previousAt, _lastPress = -1;
        private long _activeUntil = ActiveMs, _slowUntil, _lastAttempt;
        private long _retrySecond = -1, _retriedSecond = -1, _regularSecond;
        private bool _after;

        internal MacroFrameSampler(MacroFrameRecording gallery, Size size)
        {
            _gallery = gallery;
            Interval = IntervalFor(size);
        }

        internal int Interval { get; private set; }

        internal static int IntervalFor(Size size)
        {
            long pixels = (long)size.Width * size.Height;
            if (pixels > 1920 * 1080) return RoundRecorder.EveryMs;
            return pixels <= 1100000 ? 160 : 250;
        }

        // Called from the input hook. No work on pixels, locks or I/O.
        internal void Press(long at)
        {
            if (_count < _pending.Length) _pending[_count++] = at;
            else
            {
                _pending[_count - 1] = at;
                _overflow = true;
            }
            _activeUntil = at + ActiveMs;
        }

        internal void Pause()
        {
            _previous = _spare = null;
            _count = 0;
            _overflow = false;
            _lastPress = -1;
            _retrySecond = -1;
            _after = false;
        }

        internal void Failed(long at)
        {
            Pause();
            _slowUntil = at + CooldownMs;
        }

        private bool Fast(long at)
        {
            return Interval < RoundRecorder.EveryMs && at >= _slowUntil && _gallery.CanSampleExtra;
        }

        internal bool ShouldCapture(long at)
        {
            bool fast = Fast(at);
            if (!fast) _previous = _spare = null;
            // A 160 ms timer can take seven ticks to reach the next second.
            // In idle mode refresh before the next tick would be too late,
            // even if this means a second intermediate read near a boundary.
            long second = at / RoundRecorder.EveryMs;
            bool regular = _lastAttempt / RoundRecorder.EveryMs < second;
            if (_retrySecond == second)
            {
                _retriedSecond = second;
                _retrySecond = -1;
            }
            else if (!regular)
            {
                if (!fast) return false;
                if (at > _activeUntil && at - _lastAttempt < NearMs - Interval) return false;
            }
            _lastAttempt = at;
            return true;
        }

        internal Pixels TakeBuffer()
        {
            var free = _spare;
            _spare = null;
            return free;
        }

        internal void FlushBefore()
        {
            ApplyPresses(0, _count);
            _count = 0;
            _overflow = false;
        }

        private void ApplyPresses(int first, int end)
        {
            if (first == end) return;
            long age = _pending[first] - _previousAt;
            _lastPress = _pending[end - 1];
            _after = true;
            // A key followed immediately by a click may have only one frame
            // showing the selected unit. Never throttle that frame by time.
            if (_previous == null || age <= 0 || age > NearMs) return;
            if (_gallery.Offer(_previous, _previousAt, true))
                _previous = null;
        }

        // Both times bracket the actual screen read, on the active clock.
        // A request queued before a press may finish after it. Never use
        // such a picture as evidence for the instants next to that press.
        internal void Complete(Pixels picture, long began, long at)
        {
            // Use the old buffer for presses up to the end of the grab, then
            // let the new image serve presses received after it. If we lost
            // any timestamps, conservatively reject this one grab.
            int split = 0;
            while (split < _count && _pending[split] <= at) split++;
            ApplyPresses(0, split);
            bool crossed = _overflow || _lastPress >= began;
            KeepPicture(picture, began, at, crossed);
            ApplyPresses(split, _count);
            // Throttle future attempts on a slow grab, independently of how
            // long its callback spent waiting in the UI message queue.
            if (at - began > 100) _slowUntil = at + CooldownMs;
            _count = 0;
            _overflow = false;
        }

        private void KeepPicture(Pixels picture, long began, long at, bool crossed)
        {
            bool fast = Fast(at);
            if (!fast) _previous = _spare = null;
            if (picture == null || at < began) return;
            long second = at / RoundRecorder.EveryMs;
            // A grab crossed by input and a regular picture refused by the
            // queue share one replacement attempt, even at the slow rate.
            bool kept = !crossed && _gallery.Offer(picture, at, false);
            if (kept) _regularSecond = second;
            else if (second > _regularSecond && second != _retriedSecond && _gallery.Accepting)
                _retrySecond = second;
            if (crossed) return;

            bool after = _after && began >= _lastPress + 60 && at - _lastPress <= NearMs;
            if (_after && at - _lastPress > NearMs) _after = false;
            // At most one consequence per input. Even near the end of the
            // second, offer it now: Stop may precede the next regular shot.
            // The writer reserves a queue slot for regular shots.
            if (!kept && fast && after)
                kept = _gallery.Offer(picture, at, true);
            if (after && kept) _after = false;
            // A regular or post-action photo can itself serve as the next
            // pre-action image. It is already in the gallery, never reuse it.
            if (!fast) return;
            _spare = _previous;
            _previous = kept ? null : picture;
            _previousAt = at;
        }
    }
}
