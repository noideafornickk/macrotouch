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
        private long _previousAt, _firstPress = -1, _lastPress = -1;
        private long _lastAfter = -NearMs;
        private long _activeUntil = ActiveMs, _slowUntil, _lastAttempt;
        private long _retrySecond = -1, _retriedSecond = -1, _regularSecond, _idleSecond = -1;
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
            if (_firstPress < 0) _firstPress = at;
            _lastPress = at;
            _after = true;
            _activeUntil = at + ActiveMs;
        }

        internal void Pause()
        {
            _previous = _spare = null;
            _firstPress = _lastPress = -1;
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
            // The regular tick has priority. During long waits keep just one
            // intermediate sample in case the next action follows a new cue.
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
                if (at > _activeUntil)
                {
                    if (second == _idleSecond || at - _lastAttempt < NearMs - Interval) return false;
                    _idleSecond = second;
                }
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
            if (_firstPress < 0) return;
            long age = _firstPress - _previousAt;
            _firstPress = -1;
            // A key followed immediately by a click may have only one frame
            // showing the selected unit. Never throttle that frame by time.
            if (_previous == null || age <= 0 || age > NearMs) return;
            if (_gallery.Offer(_previous, _previousAt, true))
                _previous = null;
        }

        // Both times bracket the actual screen read, on the active clock.
        // A request queued before a press may finish after it. Never use
        // such a picture as evidence for the instants next to that press.
        internal void Complete(Pixels picture, long began, long at, long cost)
        {
            bool crossed = _firstPress >= 0 && began <= _lastPress && at >= _firstPress;
            if (_firstPress >= 0 && at >= _firstPress) FlushBefore();
            if (cost > 100) _slowUntil = at + CooldownMs;
            bool fast = Fast(at);
            if (!fast) _previous = _spare = null;
            if (picture == null || at < began) return;
            long second = at / RoundRecorder.EveryMs;
            if (crossed)
            {
                // One replacement attempt for a missing regular shot, even
                // at the low rate. Repeated input cannot trigger a busy loop.
                if (second > _regularSecond && second != _retriedSecond) _retrySecond = second;
                return;
            }

            bool after = _after && began >= _lastPress + 60 && at - _lastPress <= NearMs;
            if (_after && at - _lastPress > NearMs) _after = false;
            bool kept = _gallery.Offer(picture, at, false);
            if (kept) _regularSecond = second;
            if (!kept && fast && after && at - _lastAfter >= NearMs &&
                at % RoundRecorder.EveryMs < RoundRecorder.EveryMs - Interval)
            {
                kept = _gallery.Offer(picture, at, true);
                if (kept) _lastAfter = at;
            }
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
