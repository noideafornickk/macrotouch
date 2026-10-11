using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace MacroTouch
{
    // Per step of a screen macro: "when I come back to this point, does it look
    // like it looked the other times?"
    //
    // The macro itself is what makes this measurable — it returns to the same
    // point at the same moment of every cycle, so the samples are controlled
    // instead of random. Which means the app can work out BY ITSELF which
    // points are landmarks (a button on a steady panel) and which are not (a
    // spot over moving water, where clicking is the whole point). Nobody has
    // to know their macro is special: a point that never looks the same twice
    // is dropped and never accuses anything.
    public class StepAnchors
    {
        private const int Crop = 64;          // pixels around the click point
        private const int Cells = 8;          // the crop's fingerprint grid
        private const int MaxLooks = 4;       // more faces than this and it is not a landmark
        private const int MeasureCycles = 6;  // cycles spent only measuring how much the spot varies
        private const int SettleCycles = 5;   // cycles without a new face before a spot is trusted
        // A tolerance wider than this cannot tell one screen from another, so
        // the spot carries no information and is dropped instead of pretending.
        private const int MaxRadius = 22;
        public const int FailCyclesToAct = 3; // whole cycles with everything missing before acting

        private class Spot
        {
            public int X, Y;
            public readonly List<byte[]> Looks = new List<byte[]>();
            public readonly List<byte[]> Early = new List<byte[]>();
            public int Radius;
            public bool Volatile;
            public int NewLookAt;      // cycle of the most recent new face
            public int Missed;         // consecutive cycles not matching any face
            public bool MissedNow;
        }

        private readonly Spot[] _spots;
        private readonly object _sync = new object();
        private int _cycle;
        private int _failStreak;
        private int _sampledNow, _blackNow;   // this cycle: pictures taken, and of those, pure black
        private Point _blackAt;               // where the last black one was taken
        private int _blindStreak;

        public int FailStreak { get { lock (_sync) return _failStreak; } }   // consecutive cycles where every checkable spot missed
        public int Cycles { get { lock (_sync) return _cycle; } }
        // Consecutive cycles where every picture came back pure black: the
        // screen capture is refused for this game, and the guard sees nothing.
        public int BlindStreak { get { lock (_sync) return _blindStreak; } }

        // Where a sample comes from. Left null it photographs the screen; the
        // tests hand it made-up spots instead, which is the only way to check
        // the learning without a game in front of the machine.
        public Func<int, byte[]> Sampler;

        // Where step `i` lands on the screen right now, when that is not the
        // recorded X/Y (a macro that follows its window). Null means "cannot
        // say at the moment", and the sample is skipped rather than taken
        // from the wrong place.
        public Func<int, Point?> Locate;

        public StepAnchors(List<Step> steps)
        {
            if (steps == null) steps = new List<Step>();
            _spots = new Spot[steps.Count];
            // A key has no point on the screen: its spot is never looked at.
            for (int i = 0; i < steps.Count; i++)
                _spots[i] = new Spot { X = steps[i] == null ? 0 : steps[i].X, Y = steps[i] == null ? 0 : steps[i].Y,
                                       Volatile = steps[i] != null && steps[i].IsKey };
        }

        public int CheckableCount
        {
            get
            {
                lock (_sync)
                {
                    int n = 0;
                    foreach (var s in _spots) if (Checkable(s)) n++;
                    return n;
                }
            }
        }

        private bool Checkable(Spot s)
        {
            return !s.Volatile && s.Looks.Count > 0 && _cycle - s.NewLookAt >= SettleCycles;
        }

        // Called on the player's thread, just before the step is executed, so
        // the picture is of what the click is about to land on.
        public void Look(int index)
        {
            lock (_sync)
            {
                if (index < 0 || index >= _spots.Length) return;
                var s = _spots[index];
                if (s.Volatile) return;

                var at = new Point(s.X, s.Y);
                if (Locate != null)
                {
                    Point? now;
                    try { now = Locate(index); } catch { now = null; }
                    if (now == null) return;     // not mappable right now: says nothing
                    at = now.Value;
                }

                byte[] fp;
                if (Sampler != null) fp = Sampler(index);
                else
                {
                    var box = new Rectangle(at.X - Crop / 2, at.Y - Crop / 2, Crop, Crop);
                    using (var bmp = Snapshot.OfScreen(box))
                    {
                        if (bmp == null) return;     // off-screen or capture refused: says nothing
                        fp = Snapshot.Fingerprint(bmp, Cells, Cells);
                    }
                }
                if (fp == null) return;
                // Pure black is the capture refused (some games, in exclusive or
                // accelerated modes), not the game: it says nothing, and it
                // used to count every trusted spot as missing at once, which
                // is exactly "os pontos sumiram".
                _sampledNow++;
                if (Snapshot.IsBlack(fp)) { _blackNow++; _blackAt = at; return; }

                // Phase 1: just watch, and learn how restless this spot is.
                if (_cycle < MeasureCycles)
                {
                    s.Early.Add(fp);
                    if (_cycle == MeasureCycles - 1) Settle(s);
                    return;
                }

                int best = int.MaxValue;
                foreach (var look in s.Looks)
                {
                    int d = Snapshot.MeanDistance(look, fp);
                    if (d < best) best = d;
                }

                if (best <= s.Radius) { s.Missed = 0; s.MissedNow = false; return; }

                // A face nobody has seen before. While the spot is still learning,
                // that is just another face; once it is trusted, it is a miss.
                if (!Checkable(s) && s.Looks.Count < MaxLooks)
                {
                    s.Looks.Add(fp);
                    s.NewLookAt = _cycle;
                    s.Missed = 0; s.MissedNow = false;
                    return;
                }
                if (!Checkable(s)) { s.Volatile = true; return; }   // too many faces: not a landmark

                s.MissedNow = true;
                s.Missed++;
                // Once a point earned landmark status, a long run of misses is the
                // evidence the guard must report. Downgrading it here used to erase
                // that evidence before the UI timer had a chance to act on it.
            }
        }

        // Turns the first cycles into a tolerance. The measure is the SMALLEST
        // gap between any two samples, not the average: a spot that alternates
        // between two screens has huge average gaps but a small floor, and that
        // floor is its real noise. A spot that never repeats has no small gap
        // at all — its floor stays high, the tolerance would have to be wider
        // than the difference between two different screens, and it is dropped.
        private void Settle(Spot s)
        {
            if (s.Early.Count < 2) { s.Volatile = true; return; }
            int floor = 255;
            for (int i = 0; i < s.Early.Count; i++)
                for (int j = i + 1; j < s.Early.Count; j++)
                {
                    int d = Snapshot.MeanDistance(s.Early[i], s.Early[j]);
                    if (d < floor) floor = d;
                }
            int radius = Math.Max(8, (int)(floor * 2.5));
            if (radius > MaxRadius) { s.Volatile = true; s.Early.Clear(); return; }
            s.Radius = radius;
            s.Looks.Add(s.Early[s.Early.Count - 1]);
            s.NewLookAt = _cycle;
            s.Early.Clear();
        }

        public void EndCycle()
        {
            bool allBlack;
            Point at;
            lock (_sync) { allBlack = _sampledNow > 0 && _blackNow == _sampledNow; at = _blackAt; }
            // Every point black: blind only when the screen they are on is
            // black too. With a picture there, the points are black for real
            // (a dark game), and "Vigia sem imagem" was said, blinking as the
            // screen's own Vigia took it back every few seconds.
            bool realBlack = allBlack && WideSeesPicture(at);
            lock (_sync)
            {
                // A cycle only counts as a failure when EVERY trusted spot missed
                // at once — one spot alone is a variable spot, not a covered screen.
                int checkable = 0, missed = 0;
                foreach (var s in _spots)
                {
                    if (!Checkable(s)) continue;
                    checkable++;
                    if (s.MissedNow) missed++;
                }
                if (checkable > 0 && missed == checkable) _failStreak++;
                else _failStreak = 0;
                if (_sampledNow > 0 && _blackNow == _sampledNow && !realBlack) _blindStreak++;
                else if (_sampledNow > 0) _blindStreak = 0;
                _sampledNow = _blackNow = 0;

                foreach (var s in _spots) s.MissedNow = false;
                _cycle++;
            }
        }

        public void ClearStreak() { lock (_sync) _failStreak = 0; }

        // The whole screen a black point is on (the tests hand a made-up one).
        public Func<byte[]> WideSampler;

        private bool WideSeesPicture(Point at)
        {
            byte[] fp = null;
            try
            {
                if (WideSampler != null) fp = WideSampler();
                else if (Sampler == null)
                {
                    using (var bmp = Snapshot.OfScreen(Screen.FromPoint(at).Bounds)) fp = Snapshot.Fingerprint(bmp);
                }
            }
            catch { fp = null; }
            return fp != null && Snapshot.LooksLikeRealCapture(fp);
        }

        // What the log is about: everything except the cycle counter, so the
        // log can skip the ticks where nothing actually happened.
        public string Signature()
        {
            lock (_sync)
            {
                var sb = new StringBuilder();
                foreach (var s in _spots)
                {
                    sb.Append(s.Volatile ? 'X' : s.Looks.Count == 0 ? 'M' : Checkable(s) ? 'C' : 'A');
                    sb.Append(s.Looks.Count).Append(':').Append(s.Radius).Append(':').Append(s.Missed).Append('|');
                }
                sb.Append('f').Append(_failStreak);
                return sb.ToString();
            }
        }

        // One line per spot, for the log that decides whether any of this is
        // trustworthy enough to act on.
        public string Report()
        {
            lock (_sync)
            {
                int checkable = 0;
                foreach (var spot in _spots) if (Checkable(spot)) checkable++;
                var sb = new StringBuilder();
                sb.Append("ciclos=").Append(_cycle).Append("  conferiveis=").Append(checkable)
                  .Append("/").Append(_spots.Length).Append("  falhas seguidas=").Append(_failStreak).Append('\n');
                for (int i = 0; i < _spots.Length; i++)
                {
                    var s = _spots[i];
                    sb.Append("  passo ").Append(i + 1).Append(" (").Append(s.X).Append(',').Append(s.Y).Append(") ");
                    if (s.Volatile) sb.Append("instavel - nunca acusa");
                    else if (s.Looks.Count == 0) sb.Append("medindo");
                    else
                    {
                        sb.Append(Checkable(s) ? "conferindo" : "aprendendo");
                        sb.Append(" - caras=").Append(s.Looks.Count).Append(" tolerancia=").Append(s.Radius);
                        if (s.Missed > 0) sb.Append(" errando ha ").Append(s.Missed).Append(" ciclos");
                    }
                    sb.Append('\n');
                }
                return sb.ToString();
            }
        }
    }
}
